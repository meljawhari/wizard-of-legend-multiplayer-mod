#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    // Test builds: once a minute the recording says what stays in memory, apart for the mod, the tools for tests, and the game:
    //   heldMod, heldTools, heldGame   things in static lists; then the lists that grew most since the recording began
    // When a run of ten minutes or more is through, the log says whose the memory is (TellWhose): "[AUTOTEST] note held".
    //   collections                    garbage collections since the game began; then the memory in use (MB)
    [ModFeature]
    internal static class HeldMemory
    {
        /// <summary>A playthrough sets it: at its end no list of the mod may name a wizard of an earlier floor (TellWhose).</summary>
        internal static bool Judges;

        // The wizards since the last scene. One of them that is gone, because its player left, may still be named.
        private static readonly List<WeakReference> _ofThisScene = new List<WeakReference>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(994, "wizards of this scene", SeeWizards);

        private static void OnSceneLoaded(string scene) => _ofThisScene.Clear();

        // Apart, as code that reads the game's statics must not be compiled before its data is there.
        private static void SeeWizards()
        {
            if (Judges && NetManager.SessionActive) NoteWizards();
        }

        private static void NoteWizards()
        {
            var wizards = GameController.playerScripts;
            for (int slot = 0; wizards != null && slot < wizards.Length; slot++)
                if (wizards[slot] != null && !IsOfThisScene(wizards[slot])) _ofThisScene.Add(new WeakReference(wizards[slot]));
        }

        private static bool IsOfThisScene(object wizard)
        {
            foreach (var one in _ofThisScene) if (ReferenceEquals(one.Target, wizard)) return true;
            return false;
        }

        private const float EverySec = 60f;

        // The game's lists that nothing or little empties. Only these: to look at any class of the game would start those that need its data.
        private static readonly string[] OfTheGame =
        {
            "Attack:attackHistory", "Health:atkObjIDDict", "HealStoreItem:healItemList", "Seeker:targetDict", "TextManager:uiTextRefDict",
            "LevelGenerator:levelGeneratedEventHandlers", "GameController:enemies", "Headgear:_equippedHeadgearList",
        };

        private static float _next;
        private static HeldThings? _mod, _tools, _game;

        private static HeldThings? _modAll, _toolsAll, _gameAll; // of Lists: without a recording Stop comes in every frame

        internal static void Stop() => _mod = _tools = _game = null;

        internal static void Look()
        {
            if (Time.unscaledTime < _next || LoadingScreen.loading || !GameController.inGameScene) return;
            _next = Time.unscaledTime + EverySec;
            Begin(ref _mod, ref _tools, ref _game);
            Tell("heldMod", _mod!);
            Tell("heldTools", _tools!);
            Tell("heldGame", _game!);
            SyncRecorder.Feel("collections", GC.CollectionCount(0), RecordWriter.Int((int)(GC.GetTotalMemory(false) >> 20)));
        }

        /// <summary>The same in words, for a test without the recorder. What grew is counted from the first call on.</summary>
        internal static string Lists()
        {
            Begin(ref _modAll, ref _toolsAll, ref _gameAll);
            string Of(string name, HeldThings of) { int all = of.Look(out string grew, 4); return $"{name} {all}{(grew == "" ? "" : ": " + grew)}"; }
            return string.Join("; ", new[] { Of("mod", _modAll!), Of("tools", _toolsAll!), Of("game", _gameAll!) });
        }

        /// <summary>How many entries of each static list of the mod, of our tools and of the game name something that the game has destroyed.</summary>
        internal static Dictionary<string, int> Gone()
        {
            Begin(ref _modAll, ref _toolsAll, ref _gameAll);
            var all = new Dictionary<string, int>();
            Of("mod ", _modAll!);
            Of("tools ", _toolsAll!);
            Of("game ", _gameAll!);
            return all;

            void Of(string whose, HeldThings lists)
            {
                foreach (var one in lists.Gone(IsGone)) all[whose + one.Key] = one.Value;
            }
        }

        // One of the engine's own classes is an empty shell by then: the lines and texts of a closed window.
        private static bool IsGone(object thing) => thing is UnityEngine.Object it && it == null && thing.GetType().Namespace?.StartsWith("UnityEngine", StringComparison.Ordinal) != true;

        private static Dictionary<string, List<WeakReference>>[]? _then;

        /// <summary>Notes what the lists hold that is gone. Kept says later what of that they still hold.</summary>
        internal static void RememberGone()
        {
            Begin(ref _modAll, ref _toolsAll, ref _gameAll);
            _then = new[] { _modAll!, _toolsAll!, _gameAll! }.Select(lists => lists.Remember(IsGone)).ToArray();
        }

        /// <summary>By list, "mod Type.list": how many entries, and of which kinds.</summary>
        /// <param name="keptBodies">gets by list how many entries name a wizard, an enemy or a helper</param>
        internal static Dictionary<string, KeyValuePair<int, string>> Kept(Dictionary<string, int> keptBodies)
        {
            var all = new Dictionary<string, KeyValuePair<int, string>>();
            if (_then == null) return all;
            Begin(ref _modAll, ref _toolsAll, ref _gameAll);
            string[] whose = { "mod ", "tools ", "game " };
            var lists = new[] { _modAll!, _toolsAll!, _gameAll! };
            for (int i = 0; i < lists.Length; i++)
            {
                var bodies = new Dictionary<string, int>();
                foreach (var one in lists[i].StillThere(_then[i], IsGone, one => one is Entity, bodies)) all[whose[i] + one.Key] = one.Value;
                foreach (var one in bodies) keptBodies[whose[i] + one.Key] = one.Value;
            }
            _then = null;
            return all;
        }

        private static void Begin(ref HeldThings? mod, ref HeldThings? tools, ref HeldThings? game)
        {
            if (mod == null)
            {
                var own = AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly).ToLookup(ForTests);
                mod = new HeldThings(HeldThings.ListsOf(own[false]));
                tools = new HeldThings(HeldThings.ListsOf(own[true].Where(type => !type.FullName!.Contains("Proof")))); // a scenario begins only when it is asked for
                game = new HeldThings(OfTheGame.Select(name => AccessTools.Field(AccessTools.TypeByName(name.Split(':')[0]), name.Split(':')[1]))
                    .Where(field => field != null && field.IsStatic));
            }
        }

        private const int WalkMs = 8000, RootsTold = 25;
        private const float LongRunSec = 600f;

        /// <summary>Once, when a long run is through: whose the memory is. First the static lists with what they hold, then the objects of the
        /// scene by their class. A list that holds many destroyed objects keeps what the game has done with. The game stands still for up to eight seconds.</summary>
        /// <returns>Lists of the mod that name a wizard of an earlier floor, "" = none; null = not looked at.</returns>
        internal static string? TellWhose()
        {
            if (Time.realtimeSinceStartup < LongRunSec) return null;
            long collectedFrom = GC.GetTotalMemory(false), used = GC.GetTotalMemory(true);
            var walk = new HeldWalk(KindOf, WalkMs);
            WalkAll(walk);
            var shares = walk.Shares.ToList();
            Plugin.Log.LogInfo($"[AUTOTEST] note held: {used >> 20} MB in use after a collection ({collectedFrom >> 20} before), {shares.Sum(s => s.Bytes) >> 20} MB found" +
                $"{(walk.CutShort ? " until the time was up" : "")}: mod {Sum("mod ")}, tools {Sum("tools ")}, game's statics {Sum("game ")}, scene {Sum("scene ")} KB");
            foreach (var share in shares.OrderByDescending(s => s.Bytes).Take(RootsTold))
                Plugin.Log.LogInfo($"[AUTOTEST] note held by {share.Root}: {share.Bytes >> 10} KB, {share.Objects} objects, {share.Dead} destroyed ones{Names(share)}");
            foreach (var share in shares.Where(s => s.Dead > 0).OrderByDescending(s => s.Dead).Take(RootsTold))
                Plugin.Log.LogInfo($"[AUTOTEST] note destroyed but held by {share.Root}: {share.Dead}{Names(share)}, {share.Bytes >> 10} KB");

            TellTexts();
            return Judges ? OldWizards() : null;

            long Sum(string whose) => shares.Where(s => s.Root.StartsWith(whose, StringComparison.Ordinal)).Sum(s => s.Bytes) >> 10;
            string Names(HeldWalk.Share share) => share.Dead == 0 ? "" : " (" + string.Join(", ", share.DeadTypes.OrderByDescending(t => t.Value).Take(4)
                .Select(t => t.Key + " " + t.Value).ToArray()) + ")";
        }

        private static void WalkAll(HeldWalk walk) => EachRoot((root, held, live) => walk.From(root, held, live));

        /// <summary>For a test: all roots, to go from a thing back to each that holds it. Then Step until it is through.</summary>
        /// <param name="leaveOut">What belongs to the test itself.</param>
        internal static HeldGraph Graph(Func<object, bool> leaveOut)
        {
            var graph = new HeldGraph(KindOf, leaveOut);
            EachRoot(graph.Root);
            return graph;
        }

        private static void EachRoot(Action<string, object?, bool> tell)
        {
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly).Where(t => !t.ContainsGenericParameters && !t.FullName!.Contains("Proof")))
                foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.IsLiteral && !field.FieldType.IsPrimitive) From((ForTests(type) ? "tools " : "mod ") + type.Name + "." + field.Name, field);
            foreach (string name in OfTheGame.Concat(new[] { "Level:tileGrid", "RunData:prdDict", "LootManager:completeItemDict", "Outfit:outfitDict", "Outfit:outfitList", "PortalManager:portDict", "PoolManager:pools", "UseMobiusIgnition:markerList" })) // in a session all of these have begun
            {
                var field = AccessTools.Field(AccessTools.TypeByName(name.Split(':')[0]), name.Split(':')[1]);
                if (field != null && field.IsStatic) From("game " + name.Replace(':', '.'), field);
            }
            // All other statics of the game that can be read without starting a class: it has nothing to start, or something of it is there.
            var there = Resources.FindObjectsOfTypeAll<MonoBehaviour>().Where(one => one != null).ToList();
            var begun = new HashSet<Type>();
            foreach (var type in there.Select(one => one.GetType()).Distinct())
                for (Type? t = type; t != null && begun.Add(t); t = t.BaseType) { }
            // With the pools: each GenericPool<...> is a class of its own that the list of the game's classes does not have.
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(GameController).Assembly).Where(t => !t.ContainsGenericParameters && (t.TypeInitializer == null || begun.Contains(t)))
                .Concat(begun.Where(t => t.IsGenericType && !t.ContainsGenericParameters)))
                foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.IsLiteral && !field.FieldType.IsPrimitive) From("game " + (type.IsGenericType ? type.ToString() : type.Name) + "." + field.Name, field);
            foreach (var one in there)
                tell("scene " + one.GetType().Name, one, true);
            foreach (var one in Resources.FindObjectsOfTypeAll<ScriptableObject>())
                if (one != null) tell("asset " + one.GetType().Name, one, true);

            // The class of a feature that is off may not be able to begin here.
            void From(string root, FieldInfo field)
            {
                object? held;
                try { held = field.GetValue(null); }
                catch (Exception) { return; }
                tell(root, held, false);
            }
        }

        private static HeldWalk.Census? _before;
        private static long _usedBefore, _foundBefore;

        /// <summary>For a test: the first time it only counts; then it says what there is more of than at the time before, by who holds it and by class.
        /// "Not found" is what is in use and hangs on nothing that was looked at. If that grows, nobody keeps it by a name: the collector takes numbers for addresses.</summary>
        internal static void Compare(string when)
        {
            long used = GC.GetTotalMemory(true);
            var walk = new HeldWalk(KindOf, WalkMs);
            WalkAll(walk);
            var now = walk.Count();
            long found = now.Roots.Values.Sum(one => one[1]);
            string cut = walk.CutShort ? ", the time was up" : "";
            Plugin.Log.LogInfo($"[AUTOTEST] note compare {when}: {used >> 10} KB in use, {found >> 10} KB found{cut}, {(used - found) >> 10} KB not found" +
                (_before == null ? "" : $"; since the time before {(used - _usedBefore) >> 10}, {(found - _foundBefore) >> 10} and {(used - found - _usedBefore + _foundBefore) >> 10} KB more"));
            if (_before != null)
            {
                foreach (string one in HeldWalk.Census.More(_before.Roots, now.Roots, 20)) Plugin.Log.LogInfo($"[AUTOTEST] note more held by {one}");
                foreach (string one in HeldWalk.Census.More(_before.Classes, now.Classes, 30)) Plugin.Log.LogInfo($"[AUTOTEST] note more of class {one}");
            }
            _before = now;
            _usedBefore = used;
            _foundBefore = found;
        }

        // Of each floor its grid, its rooms, and all that lived on it, by class. Named weakly, so this keeps none of them.
        private static readonly Dictionary<string, List<WeakReference>> _ofFloors = new Dictionary<string, List<WeakReference>>();

        internal static void RememberFloor()
        {
            void Add(object? one)
            {
                if (one == null) return;
                if (!_ofFloors.TryGetValue(one.GetType().Name, out var all)) _ofFloors[one.GetType().Name] = all = new List<WeakReference>();
                all.Add(new WeakReference(one));
            }
            Add(Level.tileGrid);
            foreach (var one in Resources.FindObjectsOfTypeAll<Entity>()) if (one.gameObject.scene.IsValid()) Add(one);
            foreach (var one in UnityEngine.Object.FindObjectsOfType<Room>()) Add(one);
        }

        /// <summary>On a new floor, after a collection: which things of earlier floors are still in memory though the game has destroyed them.</summary>
        internal static string OfEarlierFloors()
        {
            var left = new List<string>();
            int gone = 0, all = 0;
            foreach (var kind in _ofFloors)
            {
                int kept = kind.Value.Select(one => one.Target).Count(one => one != null && (one is UnityEngine.Object thing ? thing == null : !ReferenceEquals(one, Level.tileGrid)));
                all += kind.Value.Count;
                gone += kept;
                if (kept > 0) left.Add($"{kind.Key} {kept} of {kind.Value.Count}");
            }
            return $"{gone} of {all} things of earlier floors still there{(left.Count == 0 ? "" : ": " + string.Join(", ", left.OrderBy(name => name, StringComparer.Ordinal).ToArray()))}";
        }

        // What two lists name counts above for the first only, so here each is looked at alone. A wizard has some 120 objects and 3 MB with it.
        private static string? OldWizards()
        {
            var found = new List<string>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly).Where(t => !t.ContainsGenericParameters && !ForTests(t)))
                foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.IsLiteral || field.FieldType.IsPrimitive || field.FieldType == typeof(string)) continue;
                    if (watch.ElapsedMilliseconds >= WalkMs)
                    {
                        Plugin.Log.LogInfo($"[AUTOTEST] note old wizards: not all lists were looked at, the time was up at {type.Name}");
                        return found.Count == 0 ? null : string.Join(", ", found.ToArray()); // "none" would be more than it knows
                    }
                    object? held;
                    try { held = field.GetValue(null); }
                    catch (Exception) { continue; }
                    int old = 0;
                    var walk = new HeldWalk(one =>
                    {
                        var kind = KindOf(one);
                        if (kind == HeldWalk.Kind.Dead && one is Player && !IsOfThisScene(one)) old++;
                        return kind;
                    }, WalkMs - (int)watch.ElapsedMilliseconds);
                    walk.From("", held);
                    if (old > 0) found.Add($"{type.Name}.{field.Name} ({old})");
                }
            Plugin.Log.LogInfo($"[AUTOTEST] note old wizards: looked for in {watch.ElapsedMilliseconds} ms");
            return watch.ElapsedMilliseconds >= WalkMs && found.Count == 0 ? null : string.Join(", ", found.ToArray());
        }

        // By which names the game knows the texts that are gone: that tells who made them.
        internal static void TellTexts()
        {
            var texts = (System.Collections.IDictionary)AccessTools.Field(typeof(TextManager), "uiTextRefDict").GetValue(null);
            var gone = new Dictionary<string, int>();
            foreach (System.Collections.DictionaryEntry one in texts)
            {
                if (one.Key is UnityEngine.Object text && text != null) continue;
                string name = AccessTools.Field(one.Value.GetType(), "key").GetValue(one.Value) as string ?? "";
                gone.TryGetValue(name, out int before);
                gone[name] = before + 1;
            }
            Plugin.Log.LogInfo($"[AUTOTEST] note texts gone but held by the game: {gone.Values.Sum()} of {texts.Count}: " +
                string.Join(", ", gone.OrderByDescending(t => t.Value).Take(40).Select(t => $"'{t.Key}' {t.Value}").ToArray()));
        }

        private static HeldWalk.Kind KindOf(object one) => !(one is UnityEngine.Object thing) ? HeldWalk.Kind.Plain : thing == null ? HeldWalk.Kind.Dead : HeldWalk.Kind.Live;

        // The recorder counts as the mod: a player with "Problem Recorder" on has it too (PatchCheck, Held.cs).
        private static bool ForTests(Type type) => type.Namespace != null && type.Namespace.EndsWith(".AutoTest");

        private static void Tell(string name, HeldThings of)
        {
            int all = of.Look(out string grew);
            SyncRecorder.Feel(name, all, grew);
        }
    }
}
#endif
