using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;

namespace WolMultiplayer
{
    // Marks a static class as a self-contained feature. It may declare any of these static
    // methods (private is fine); each is found by name and called on the main thread:
    //   void Init(ConfigFile cfg)         Plugin.Awake: bind config, Pump.Add, NetManager.Handle.
    //                                     Do not touch gameplay types here (their static
    //                                     initializers need game data that is not loaded yet).
    //   void Patch(Harmony h)             before the first connection, with the other deferred patches: at the
    //                                     title screen, a few features each frame, or when somebody connects
    //   IEnumerable<Action> PatchParts(Harmony h)   after Patch or instead of it, for very many patches: each part may
    //                                     have a frame of its own. All of them go under the feature's name.
    //   void OnSessionEnd()               after NetManager.Disconnect ended a session, and once more when the title screen is there (SessionActive ends): it has to bear being called twice
    //   void OnSceneLoaded(string scene)  every scene load, both roles, also outside a session
    //   void OnLayoutAgain()              host: the game threw the rooms of this floor away and builds them anew, without a scene load. What was told of the first ones is void
    //   void ForgetGone()                 every scene load once the patches are there: let go of wizards, shots and casts that went with
    //                                     the old scene (Unity's null). A static that names one keeps it in memory with all that hangs on it.
    //                                     Not OnSceneLoaded: that also comes before the game's data is there.
    //   void OnPeerJoined(int slot)       host
    //   void OnPeerLeft(int slot)         host; not raised when the whole session ends
    //   void OnPlaceFreed(int slot)       both: whoever had this place does not come back, and the next one there is somebody else. Empty here
    //                                     what belongs to a player and not to a wizard. The numbers of a place's inputs go on (InputStreams.Before),
    //                                     so what is kept by those needs nothing.
    //   void OnWelcome(int ownSlot)       guest
    // The peer and welcome events are raised at pump order 700. Messages that arrived in the same
    // frame were already delivered at 650, so clear per-session state in OnSessionEnd (and
    // per-slot state in OnPeerLeft), not in OnWelcome / OnPeerJoined.
    // A DEBUG-only feature wraps its whole file in #if DEBUG.
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class ModFeatureAttribute : Attribute { }

    internal static class ModFeatures
    {
        // The delegate is made on first use, not at discovery: making it can compile the method,
        // and compiling code that reads statics of a gameplay type runs that type's initializer,
        // which fails for good before the game's data is loaded.
        private sealed class Hook<T> where T : class
        {
            private readonly MethodInfo _method;
            private T? _call;

            public Hook(MethodInfo method) { _method = method; }
            public string Feature => _method.DeclaringType.Name;
            public T Call => _call ??= (T)(object)Delegate.CreateDelegate(typeof(T), _method);
        }

        private static readonly List<Hook<Action<ConfigFile>>> _init = new List<Hook<Action<ConfigFile>>>();
        private static readonly List<Hook<Action<Harmony>>> _patch = new List<Hook<Action<Harmony>>>();
        private static readonly List<Hook<Func<Harmony, IEnumerable<Action>>>> _patchParts = new List<Hook<Func<Harmony, IEnumerable<Action>>>>();
        private static readonly List<Hook<Action>> _sessionEnd = new List<Hook<Action>>();
        private static readonly List<Hook<Action<string>>> _sceneLoaded = new List<Hook<Action<string>>>();
        private static readonly List<Hook<Action>> _layoutAgain = new List<Hook<Action>>();
        private static readonly List<Hook<Action>> _forgetGone = new List<Hook<Action>>();
        private static readonly List<Hook<Action<int>>> _peerJoined = new List<Hook<Action<int>>>();
        private static readonly List<Hook<Action<int>>> _peerLeft = new List<Hook<Action<int>>>();
        private static readonly List<Hook<Action<int>>> _placeFreed = new List<Hook<Action<int>>>();
        private static readonly List<Hook<Action<int>>> _welcome = new List<Hook<Action<int>>>();

        private static readonly List<string> _names = new List<string>(); // in the order they were found

        private const BindingFlags Hooks = BindingFlags.Static | BindingFlags.Public |
                                           BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // Once, from Plugin.Awake.
        internal static void DiscoverAndInit(ConfigFile cfg)
        {
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(ModFeatures).Assembly))
            {
                if (!type.IsDefined(typeof(ModFeatureAttribute), false))
                {
                    // Without the attribute nothing would call it, and nothing else would tell.
                    foreach (string hook in new[] { "Patch", "PatchParts" })
                        if (type.GetMethod(hook, Hooks, null, new[] { typeof(Harmony) }, null) != null)
                            Plugin.Log.LogError($"[Feature] {type.Name} has a {hook} method but no [ModFeature].");
                    continue;
                }
                _names.Add(type.Name);
                Bind(type, "Init", _init);
                Bind(type, "Patch", _patch);
                Bind(type, "PatchParts", _patchParts);
                Bind(type, "OnSessionEnd", _sessionEnd);
                Bind(type, "OnSceneLoaded", _sceneLoaded);
                Bind(type, "OnLayoutAgain", _layoutAgain);
                Bind(type, "ForgetGone", _forgetGone);
                Bind(type, "OnPeerJoined", _peerJoined);
                Bind(type, "OnPeerLeft", _peerLeft);
                Bind(type, "OnPlaceFreed", _placeFreed);
                Bind(type, "OnWelcome", _welcome);
            }
            Plugin.Log.LogInfo($"[Feature] {_names.Count} found: {string.Join(", ", _names.ToArray())}");
            Raise("Init", _init, cfg);
        }

        // Each feature's Patch goes through the same guarded path as the built-in deferred patches.
        // part: the same without a line in the log for each one that worked.
        internal static void ApplyPatches(Harmony harmony, Action<string, Action> addDeferred, Action<string, Action> addPart)
        {
            foreach (string name in _names)
            {
                var whole = _patch.Find(hook => hook.Feature == name);
                if (whole != null) addDeferred(name, () => whole.Call(harmony));
                var parts = _patchParts.Find(hook => hook.Feature == name);
                if (parts == null) continue;
                int number = 0;
                foreach (var part in parts.Call(harmony)) addPart($"{name} {++number}", part);
            }
        }

        internal static void RaiseSessionEnd() => Raise("OnSessionEnd", _sessionEnd);
        internal static void RaiseLayoutAgain() => Raise("OnLayoutAgain", _layoutAgain);
        internal static void RaiseForgetGone() => Raise("ForgetGone", _forgetGone);

        /// <summary>One feature only, from 0. False: there are no more.</summary>
        internal static bool RaiseForgetGone(int nth)
        {
            if (nth >= _forgetGone.Count) return false;
            Raise("ForgetGone", _forgetGone.GetRange(nth, 1));
            return true;
        }

        /// <summary>Whose part that is.</summary>
        internal static string ForgetsGone(int nth) => nth < _forgetGone.Count ? _forgetGone[nth].Feature : "";

        private static void Raise(string name, List<Hook<Action>> hooks)
        {
            foreach (var hook in hooks)
            {
                try { hook.Call(); }
                catch (Exception e) { LogFault(hook.Feature, name, e); }
            }
        }

        internal static void RaiseSceneLoaded(string scene) => Raise("OnSceneLoaded", _sceneLoaded, scene);
        internal static void RaisePeerJoined(int slot) => Raise("OnPeerJoined", _peerJoined, slot);
        internal static void RaisePeerLeft(int slot) => Raise("OnPeerLeft", _peerLeft, slot);
        internal static void RaisePlaceFreed(int slot) => Raise("OnPlaceFreed", _placeFreed, slot);
        internal static void RaiseWelcome(int ownSlot) => Raise("OnWelcome", _welcome, ownSlot);

        private static void Raise<T>(string name, List<Hook<Action<T>>> hooks, T arg)
        {
            foreach (var hook in hooks)
            {
                try { hook.Call(arg); }
                catch (Exception e) { LogFault(hook.Feature, name, e); }
            }
        }

        private static void Bind<T>(Type type, string name, List<Hook<T>> hooks) where T : class
        {
            var method = type.GetMethod(name, Hooks);
            if (method == null) return;
            if (!SignatureMatches(method, typeof(T).GetMethod("Invoke")))
            {
                Plugin.Log.LogError($"[Feature] {type.Name}.{name} has the wrong signature; ignored.");
                return;
            }
            hooks.Add(new Hook<T>(method));
        }

        private static bool SignatureMatches(MethodInfo method, MethodInfo wanted)
        {
            var have = method.GetParameters();
            var want = wanted.GetParameters();
            if (method.ReturnType != wanted.ReturnType || have.Length != want.Length) return false;
            for (int i = 0; i < have.Length; i++)
                if (have[i].ParameterType != want[i].ParameterType) return false;
            return true;
        }

        private static void LogFault(string feature, string hook, Exception e) =>
            Plugin.Log.LogError($"[Feature] {feature}.{hook} failed: {e}");
    }
}
