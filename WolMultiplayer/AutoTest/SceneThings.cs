#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The one way for a test to look for things in the scene; PatchCheck names a test that searches by itself. FindObjectsOfType goes through all
    /// there is: up to some 10 ms on a big floor, and a wait that asks in every frame then takes half of the game's time (run-restore, floor-places
    /// and helpers ran at 12 to 39 frames a second for it and were taken for a busy computer). So a kind that is asked for often is noted:
    /// each thing as it wakes up. The kinds below are from the start, any other one by itself after some frames.
    /// </summary>
    [ModFeature]
    internal static class SceneThings
    {
        private static readonly Type[] Kinds =
            { typeof(StoreItem), typeof(OverheadPrompt), typeof(EnemyHealthBar), typeof(BossRoomEventHandler), typeof(SurvivalRoom), typeof(ExitPortal),
              typeof(Npc), typeof(NextLevelLoader), typeof(MuseumPlacard), typeof(TreasureChest), typeof(ItemDrop), typeof(Dove),
              typeof(EndingRoomEventHandler), typeof(Credits), typeof(Epilogue) };

        private static readonly Dictionary<Type, List<MonoBehaviour>> _things = new Dictionary<Type, List<MonoBehaviour>>();
        private static readonly HashSet<Type> _searched = new HashSet<Type>();   // whose things from before the patch are noted
        private static readonly HashSet<MethodInfo> _begins = new HashSet<MethodInfo>();
        private static readonly Asked _asked = new Asked();
        private static readonly Dictionary<Type, Queue<MethodInfo>> _coming = new Dictionary<Type, Queue<MethodInfo>>(); // to be patched before a kind is noted
        private static Harmony? _harmony; // set when all of Kinds are noted
        private static int _patchedFrame;

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (Type each in Kinds)
            {
                Type kind = each;
                yield return () =>
                {
                    // Its own, the one it inherits, or, for a sign, which has none, the start of the next frame.
                    foreach (Type type in kind.Assembly.GetTypes().Where(kind.IsAssignableFrom))
                        NoteFrom(h, Declared(type, "Awake") ?? Declared(type, "Start") ?? throw new MissingMethodException(type.Name, "Awake"));
                };
            }
            // (PatchCheck lists the patches without any scenario.)
            // What this test looks for all the time. Noted only as it asks, it would be searched for some 20 times first, and each of those pictures is long.
            var ofThisTest = new List<Type>();
            foreach (string name in SpellSweepPlan.LookedForBy(Plugin.AutoTestScenario?.Value.Trim() ?? ""))
            {
                Type kind = typeof(GameController).Assembly.GetType(name) ?? throw new TypeLoadException("the game has no " + name);
                var begins = BeginsOf(kind);
                if (begins.Count == 0) continue; // searched for as before
                ofThisTest.Add(kind);
                foreach (MethodInfo each in begins)
                {
                    MethodInfo begin = each;
                    yield return () => NoteFrom(h, begin);
                }
            }
            // Last: until all are noted it is searched for.
            yield return () =>
            {
                foreach (Type kind in Kinds.Concat(ofThisTest)) _things[kind] = new List<MonoBehaviour>();
                _harmony = h;
            };
            // What was there before: looked for here, not at the first question in play.
            foreach (Type each in ofThisTest)
            {
                Type kind = each;
                yield return () => Noted(kind).Count();
            }
        }

        private static void NoteFrom(Harmony h, MethodInfo begin)
        {
            if (_begins.Add(begin)) h.Patch(begin, postfix: new HarmonyMethod(typeof(SceneThings), nameof(Note)));
        }

        private static MethodInfo? Declared(Type? type, string name)
        {
            for (; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                if (AccessTools.DeclaredMethod(type, name) is MethodInfo own) return own;
            return null;
        }

        private static void Note(MonoBehaviour __instance)
        {
            foreach (var kind in _things)
                if (kind.Key.IsInstanceOfType(__instance) && !kind.Value.Contains(__instance)) kind.Value.Add(__instance);
        }

        // A kind that nobody asks for would be kept for good.
        private static void OnSceneLoaded(string scene)
        {
            foreach (var kind in _things.Values) kind.RemoveAll(one => one == null);
        }

        /// <summary>As FindObjectsOfType: those that are switched on.</summary>
        internal static T[] All<T>() where T : Component => IsNoted(typeof(T)) ? Noted(typeof(T)).Cast<T>().ToArray() : Object.FindObjectsOfType<T>();

        /// <summary>For a kind that is known only as the test runs.</summary>
        internal static Component[] All(Type kind) => IsNoted(kind) ? Noted(kind).Cast<Component>().ToArray() : Object.FindObjectsOfType(kind).Cast<Component>().ToArray();

        /// <summary>As FindObjectOfType, so it is null when there is none.</summary>
        internal static T One<T>() where T : Component => IsNoted(typeof(T)) ? (Noted(typeof(T)).FirstOrDefault() as T)! : Object.FindObjectOfType<T>();

        internal static Component? One(Type kind) => IsNoted(kind) ? Noted(kind).FirstOrDefault() : (Component?)Object.FindObjectOfType(kind);

        /// <summary>For the end of a run: the kinds that were searched for in many frames and could not be noted. "" = none.</summary>
        internal static string SearchedOften => _asked.Often;

        /// <summary>Those of them that a test had to search for in the whole scene, though they could have been noted before it began.</summary>
        internal static string[] SearchedInVain(IEnumerable<string> names) => _byHand.Where(kind => names.Contains(kind.Name) && BeginsOf(kind).Count > 0).Select(kind => kind.Name).ToArray();

        private static readonly HashSet<Type> _byHand = new HashSet<Type>();

        private static bool IsNoted(Type kind)
        {
            if (_things.ContainsKey(kind)) return true;
            _byHand.Add(kind);
            if (!_asked.In(kind.Name, Time.frameCount) || _harmony == null) return false; // the patches come in while the title screen is up
            if (!_coming.TryGetValue(kind, out var left)) _coming[kind] = left = BeginsOf(kind);
            // One a frame: a patch takes some milliseconds, and the kind of all enemies needs dozens.
            if (left.Count > 0 && _patchedFrame != Time.frameCount)
            {
                _patchedFrame = Time.frameCount;
                NoteFrom(_harmony, left.Dequeue());
                if (left.Count == 0)
                {
                    _things[kind] = new List<MonoBehaviour>();
                    _asked.Forget(kind.Name);
                    return true;
                }
            }
            return false;
        }

        // None if a thing of the kind could come without a word: one of Unity's own, or one without Awake. That is searched for as before.
        private static Queue<MethodInfo> BeginsOf(Type kind)
        {
            var all = new HashSet<MethodInfo>();
            if (kind.Assembly != typeof(GameController).Assembly) return new Queue<MethodInfo>();
            foreach (Type type in kind.Assembly.GetTypes().Where(type => kind.IsAssignableFrom(type) && !type.IsAbstract))
            {
                if (type.ContainsGenericParameters || !(Declared(type, "Awake") is MethodInfo begin) || begin.DeclaringType!.IsGenericType) return new Queue<MethodInfo>();
                all.Add(begin);
            }
            return new Queue<MethodInfo>(all);
        }

        private static IEnumerable<MonoBehaviour> Noted(Type kind)
        {
            var all = _things[kind];
            // Also those that are switched off now, and not the prefabs.
            if (_searched.Add(kind))
                foreach (MonoBehaviour there in Resources.FindObjectsOfTypeAll(kind))
                    if (there.gameObject.scene.IsValid() && !all.Contains(there)) all.Add(there);
            all.RemoveAll(one => one == null);
            return all.Where(one => one.gameObject.activeInHierarchy);
        }

        /// <summary>
        /// What a real search finds and the notes of the kinds asked for so far do not have, or the other way round; "" = the same.
        /// One look at all scripts, so not for every frame.
        /// </summary>
        internal static string UnlikeASearch()
        {
            var found = new HashSet<MonoBehaviour>(Object.FindObjectsOfType<MonoBehaviour>().Where(one => _searched.Any(kind => kind.IsInstanceOfType(one))));
            var noted = new HashSet<MonoBehaviour>(_searched.SelectMany(kind => _things[kind]).Where(one => one != null && one.gameObject.activeInHierarchy));
            return string.Join(", ", found.Where(one => !noted.Contains(one)).Select(one => "not noted: " + one.name)
                .Concat(noted.Where(one => !found.Contains(one)).Select(one => "not found: " + one.name)).Take(5).ToArray());
        }
    }
}
#endif
