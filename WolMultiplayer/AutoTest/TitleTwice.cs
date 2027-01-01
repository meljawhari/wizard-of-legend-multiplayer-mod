#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The statics of the mod at the title screen before a session and after it (SessionResidue). For a scenario that ends at the title screen:
    // LooksBefore before it hosts or joins, Watch in every frame, Judge when it is back.
    // Twice before the session, as the patches come in while the game hosts or dials already: what they fill in for good is in the second look,
    // what hosting and dialling change in the first.
    internal sealed class TitleTwice
    {
        private const float RestSec = 3f; // at the title screen: what the old scene and the goodbye still do is over

        private Dictionary<string, string>? _before, _patched;
        private float _fromTime, _fromReal, _fromFixed, _restsSince = -1f;
        private int _fromFrame;

        private static bool AtTitle => SceneManager.GetActiveScene().name == "TitleScreen" && !LoadingScreen.loading;
        private static bool PatchesAreIn => (bool)AccessTools.Field(typeof(Plugin), "_patched").GetValue(null);

        /// <summary>False: not yet, the title screen is not there.</summary>
        internal bool LooksBefore()
        {
            if (_before != null) return true;
            // Not by the name of the scene: the first title screen still has that of the one before.
            if (!TitleScreenPatch.IsQuiet || LoadingScreen.loading || NetManager.State != ConnectionState.Idle) return false;
            _fromTime = Time.time;
            _fromReal = Time.unscaledTime;
            _fromFixed = Time.fixedTime;
            _fromFrame = Time.frameCount;
            // A later session of the same start: the patches are in already, so one look has all.
            bool again = PatchesAreIn;
            _before = SessionResidue.Memory(typeof(Plugin).Assembly, again ? null : (Func<Type, bool>)HasBegun, NameOf);
            if (again) _patched = _before;
            return true;
        }

        internal void Watch()
        {
            if (_before != null && _patched == null && PatchesAreIn) _patched = SessionResidue.Memory(typeof(Plugin).Assembly, null, NameOf);
        }

        /// <summary>False: not yet.</summary>
        internal bool Judge(IScenarioHost host, float now, string leg = "")
        {
            if (!AtTitle || NetManager.State != ConnectionState.Idle)
            {
                _restsSince = -1f;
                return false;
            }
            if (_restsSince < 0f) _restsSince = now;
            if (now - _restsSince < RestSec) return false;
            if (_before == null || _patched == null)
            {
                host.Fail("nothing-left-behind" + leg, $"proves nothing: looked before the session: {_before != null}, with the patches: {_patched != null}");
                return true;
            }
            var over = new[]
            {
                new SessionResidue.Span { From = _fromTime, To = Time.time }, new SessionResidue.Span { From = _fromReal, To = Time.unscaledTime },
                new SessionResidue.Span { From = _fromFixed, To = Time.fixedTime }, new SessionResidue.Span { From = _fromFrame, To = Time.frameCount },
            };
            var after = SessionResidue.Memory(typeof(Plugin).Assembly, null, NameOf, over);
            var left = SessionResidue.Of(after, _before, _patched);
            if (!ReferenceEquals(_before, _patched)) left.RemoveAll(one => IsClean(one.Substring(0, one.IndexOf(':')), after));
            if (NetThread.Alive != "none") left.Add($"NetThread._alive: none -> {NetThread.Alive}"); // the first looks are taken while one runs
            foreach (string one in left) Plugin.Log.LogInfo($"[AUTOTEST] note left behind: {one}");
            host.None("nothing-left-behind" + leg, left.Count, after.Count, "statics of the mod are as the session left them" +
                (left.Count == 0 ? "" : ": " + string.Join(", ", left.Select(one => one.Substring(0, one.IndexOf(':'))).ToArray())));
            return true;
        }

        private bool IsClean(string name, Dictionary<string, string> after) => !_before!.ContainsKey(name) && after.TryGetValue(name, out string now) && SessionResidue.IsBlank(now);

        // Before the patches some classes must not start: they ask the game for data (AGENTS, "Deferred-patch trap"). These have nothing to start, or have.
        private static bool HasBegun(Type type) => type.TypeInitializer == null || type == typeof(NetManager)
            || type.IsDefined(typeof(ModFeatureAttribute), false) && AccessTools.DeclaredMethod(type, "Init") != null;

        // An object that is gone is as good as none: what it still holds in memory is for HeldMemory.
        private static string? NameOf(object one) => !(one is UnityEngine.Object thing) ? null : thing == null ? "none" : one.GetType().Name;
    }
}
#endif
