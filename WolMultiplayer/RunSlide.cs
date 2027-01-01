using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // After two seconds of running a wizard gets fast, and a fast one slides on when its player lets go. Each screen has its own
    // clock for that. A player who let go within a frame of the two seconds slid on one screen and stopped on the other: the own
    // wizard was a unit ahead of the host's and was drawn back (spectate-3p of 2026-12-27, 43.7 s: 1.99 s there, 2.00 s here).
    // Now the input says whether the own wizard had got fast (AimOptions.FastRun), and the copies do as it did.
    // Getting fast also shows a burst of air, with a sound. A copy gets fast when its player's own did, not by its own clock, or
    // the burst would be on one screen only if the player let go in between.
    [ModFeature]
    internal static class RunSlide
    {
        private static float[] _since = new float[NetManager.MaxSlots]; // when the present run of each wizard began here

        private static readonly System.Reflection.FieldInfo Fast = AccessTools.Field(typeof(Player.RunState), "moveSpeedApplied"),
                                                            Clock = AccessTools.Field(typeof(Player.RunState), "speedupStopwatchID");

        private static void Patch(Harmony h)
        {
            var run = typeof(Player.RunState);
            h.Patch(AccessTools.DeclaredMethod(run, "OnEnter"), postfix: new HarmonyMethod(typeof(RunSlide), nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(run, "Update"), prefix: new HarmonyMethod(typeof(RunSlide), nameof(BeforeUpdate)));
        }

        private static void OnSessionEnd()
        {
            _since = new float[NetManager.MaxSlots];
            _ownFast = false;
#if DEBUG
            _stops = new float[NetManager.MaxSlots];
            _dueOf = new float[NetManager.MaxSlots];
            _due = new float[NetManager.MaxSlots];
#endif
        }

        internal static bool IsFast(Player.RunState run) => (bool)Fast.GetValue(run);
        internal static int ClockOf(Player.RunState run) => (int)Clock.GetValue(run); // to getting fast; for run-slide

        private static bool _ownFast;

        /// <summary>Whether the own wizard got fast in its present run, or in the last one if it does not run now.</summary>
        internal static bool OwnIsFast(Player own)
        {
            // The game forgets it only when the next run begins.
            if (own.fsm != null && own.fsm.currentState is Player.RunState run) _ownFast = IsFast(run);
            return _ownFast;
        }

        private static void Begins(Player.RunState __instance)
        {
            int slot = __instance.parent.playerID;
            if (slot >= 0 && slot < _since.Length) _since[slot] = Time.time;
        }

        private static void BeforeUpdate(Player.RunState __instance)
        {
            if (!NetManager.SessionActive) return;
            var wizard = __instance.parent;
            int slot = wizard.playerID;
            if (slot < 0 || slot >= _since.Length || slot == NetManager.OwnSlot || wizard.inputDevice == null) return;
            bool here = IsFast(__instance), told = (NetManager.RemoteInputs[slot].Options & AimOptions.FastRun) != 0;
            float ran = Time.time - _since[slot], needed = wizard.runSpeedupStat.CurrentValue;
#if DEBUG
            if (_dueOf[slot] != _since[slot] && SlideRule.IsNear(ran, needed))
            {
                _dueOf[slot] = _since[slot];
                _due[slot] = here ? 0f : Time.time + ChaosStopwatch.GetRemainingTime(ClockOf(__instance));
            }
#endif
            if (wizard.inputDevice.GetMoveVector() != Vector2.zero)
            {
                if (!(SlideRule.FastIn(here, ran, needed, told) is float left)) return;
                int clock = ClockOf(__instance);
                if (left <= 0f) ChaosStopwatch.Stop(clock); // which is how the game's clocks run out
                else ChaosStopwatch.ReduceTimeRemaining(clock, ChaosStopwatch.GetRemainingTime(clock) - left);
                return;
            }
            bool slides = SlideRule.Slides(here, ran, needed, told);
#if DEBUG
            if (_stops[slot] != _since[slot])
            {
                _stops[slot] = _since[slot];
                bool alone = _dueOf[slot] == _since[slot] ? Time.time >= _due[slot] : here;
                if (slides != alone) Corrected[slot]++;
            }
#endif
            if (slides == here) return;
            Fast.SetValue(__instance, slides); // the end of the run takes the speed away in either case
            if (slides) ShowBurst(wizard);
        }

        // As Player.RunState does. Its player let go right after getting fast, so this one never ran fast here.
        private static void ShowBurst(Player wizard)
        {
            Vector2 way = wizard.movement.moveVector;
            PoolManager.GetPoolItem<DashAirBurst>().Burst(wizard.attackOriginTrans.position, way, true);
            SoundManager.PlayWithDistAndSPR("RunSpeed", wizard.transform.position, 1f);
        }

#if DEBUG
        private static float[] _stops = new float[NetManager.MaxSlots];
        private static float[] _dueOf = new float[NetManager.MaxSlots], _due = new float[NetManager.MaxSlots]; // when this screen's clock alone would make it fast
        internal static readonly int[] Corrected = new int[NetManager.MaxSlots]; // for run-slide
#endif
    }
}
