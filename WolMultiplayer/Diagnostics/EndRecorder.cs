using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// When a shot, a helper, a warning or a strike is really gone, and where it was last (record "went"). "back" and "gone" say only that the mod
    /// took something back. A shot that the game had destroyed before the host's word came has neither, and one that stayed all the same has one.
    /// </summary>
    internal static class EndRecorder
    {
        private struct Shown
        {
            public string Key;
            public Component It;
            public Vector2 At;
            public string Name;
        }

        private static readonly List<Shown> _shown = new List<Shown>();

        internal static void Clear()
        {
            _shown.Clear();
            _made.Clear();
        }

        // What a step of a test made on this screen alone, and why: until that one use of it is over.
        private static readonly Dictionary<Projectile, string> _made = new Dictionary<Projectile, string>();

        /// <summary>See SyncRecorder.MadeHere. The strike is written down as the shot is made, the shot itself only at its Start.</summary>
        internal static void MadeHere(Projectile shot, string why)
        {
            _made[shot] = why;
            foreach (var one in _shown) Says(one);
        }

        private static void Says(Shown one)
        {
            if (_made.Count == 0 || one.It == null) return;
            var shot = one.It as Projectile ?? one.It.GetComponentInParent<Projectile>();
            if (shot != null && _made.TryGetValue(shot, out string why)) SyncRecorder.Made(one.Key, one.Name, why);
        }

        /// <param name="key">The kind and number of its record: "p12" of prj, "a7" of atk, "mWaterMinionPlayer1.3" of min, "w4" of warn.</param>
        /// <param name="name">As its record has it.</param>
        internal static void Watch(string key, Component it, string name = "")
        {
            // The game uses many of them again: what it was before is over.
            for (int i = _shown.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_shown[i].It, it)) End(i);
            var shown = new Shown { Key = key, It = it, At = it.transform.position, Name = name };
            _shown.Add(shown);
            Says(shown);
        }

        /// <summary>A swing of the wizard's own body: it is over with the wizard's state, which is recorded itself.</summary>
        internal static void OfTheBody(string key, Vector2 at) => SyncRecorder.Went(key, at);

        /// <summary>Once per frame, after the game.</summary>
        internal static void Tick()
        {
            for (int i = _shown.Count - 1; i >= 0; i--)
            {
                var one = _shown[i];
                if (one.It == null || !one.It.gameObject.activeInHierarchy || HasGoneOut(one.It) || HasLanded(one.It) || one.It is TargetLine line && !TurnRecorder.IsShown(line))
                {
                    End(i);
                    continue;
                }
                one.At = one.It.transform.position;
                _shown[i] = one;
            }
        }

        private static readonly AccessTools.FieldRef<WindBall, bool> BallIsOut = AccessTools.FieldRefAccess<WindBall, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<VacuumFlame, bool> FlameIsOut = AccessTools.FieldRefAccess<VacuumFlame, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<FlameBuster, bool> BusterIsOut = AccessTools.FieldRefAccess<FlameBuster, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<ChaosEraser, bool> EraserIsOut = AccessTools.FieldRefAccess<ChaosEraser, bool>("resetQueued");

        // These, taken back, stop all their effects and touch nothing any more, and the game keeps what is left of them for a second (refused-sweep-air
        // 2026-12-28_10-13-25, 220.2 s: gone after 0.03 s, and called still there after 1 s). Their strikes go with them: a strike that is written down is
        // the attack within the shot (refused-sweep-fire 2026-12-28_11-27-35, 194.0, 272.6 and 277.6 s).
        // A Chaos Eraser stands still and closes (refused-sweep-chaos 2026-12-28_22-31-04, 95.8 and 100.7 s: three times "until 101.8 s").
        private static bool HasGoneOut(Component it) => (it as Projectile ?? it.GetComponentInParent<Projectile>()) is { } shot && ShotTakeBack.IsEnding(shot)
            && (shot is WindBall ball ? BallIsOut(ball) : shot is VacuumFlame flame ? FlameIsOut(flame) : shot is ChaosEraser eraser ? EraserIsOut(eraser) : shot is FlameBuster buster && BusterIsOut(buster));

        // A wizard that leaps is thrown itself, and its body stays when the flight is over. The flight was written as over only when the next one began, so a refused
        // leap that had been taken back after 0.05 s was called still there after 2 s (refused-sweep-air 2026-12-29_02-32-23, 150.1 s).
        private static bool HasLanded(Component it) => it is ThrownItem { throwComplete: true } && it.GetComponent<Player>() != null;

        private static void End(int i)
        {
            SyncRecorder.Went(_shown[i].Key, _shown[i].At);
            // The game uses many shots again, and the next use is not the test's.
            if (_made.Count > 0 && _shown[i].It is Projectile shot) _made.Remove(shot);
            _shown.RemoveAt(i);
        }
    }
}
