using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A volley fires every 0.1 s until its charges are gone, or until a dash or the signature cuts it short. That press comes at
    // the same moment for every screen, but the shots do not: each has its own clock for them, and a signature of anybody
    // freezes the game for a third of a second, on each screen at another moment of the volley. So the player saw an arrow fly
    // that the host never fired, and it hit nobody (relics-1 and relics-6 of 2026-12-27: 7 of 40 volleys).
    // Now the press says how many shots that volley had fired on its player's own screen (InputState.Casts), and before the
    // wizard sees the press here, the missing ones are fired at once. Waiting for them would not do: not during a freeze.
    // The other way round, a copy that is ahead fired an arrow that its player never did (relics-10 of 2026-12-27, 64.8 s: the
    // host's frame had stood still for 60 ms). So a shot that is due here waits until the player's own screen has told of it, HoldSec at most.
    // The word also says which way the shot went, so a copy that fires without it can fire another way (playthrough-air
    // 2026-12-27, 265.3 s: one FireArc of three on the third player's screen).
    [ModFeature]
    internal static class VolleyShots
    {
        private static VolleyCount[] _counts = NewCounts();

        private static VolleyCount[] NewCounts()
        {
            var all = new VolleyCount[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new VolleyCount();
            return all;
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(VolleyShots), name);
            var volley = typeof(Player.ProjectileChainAttackState);
            h.Patch(AccessTools.DeclaredMethod(volley, nameof(Player.ProjectileChainAttackState.OnEnter)), prefix: Own(nameof(Unsaid)), postfix: Own(nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(volley, nameof(Player.ProjectileChainAttackState.OnExit)), prefix: Own(nameof(Ends)));
            h.Patch(AccessTools.DeclaredMethod(volley, nameof(Player.ProjectileChainAttackState.HandleHoldButton)), prefix: Own(nameof(BeforeShot)), postfix: Own(nameof(AfterShot)));
            h.Patch(AccessTools.DeclaredMethod(volley, nameof(Player.ProjectileChainAttackState.StartAttack)), prefix: Own(nameof(Starting)), postfix: Own(nameof(Started)));
        }

        // The word leaves its player's game a frame after the shot and may go through the host: a frame or two more than the press
        // that began the volley, and as much later as its player's game stuttered since. A press that cuts the volley says how many shots there were, and ends the wait for those.
        private const float HoldSec = AwaitWord.WaitSec;
        private static readonly float[] _dueSince = new float[NetManager.MaxSlots]; // time of the game: in a slow motion its player's game is slow too. 0 = no shot waits

        private static void OnSessionEnd()
        {
            _counts = NewCounts();
            System.Array.Clear(_dueSince, 0, _dueSince.Length);
        }

        private static bool WaitsForPlayer(Player.ProjectileChainAttackState volley)
        {
            int slot = volley.parent.playerID;
            if (!NetManager.SessionActive || CountOf(volley) is not VolleyCount count || !NetManager.AwaitsShot(slot, count.Fired + 1)) return false;
            if (_dueSince[slot] == 0f) _dueSince[slot] = Time.time;
            return Time.time - _dueSince[slot] < HoldSec;
        }

        private static VolleyCount? CountOf(Player.ProjectileChainAttackState volley)
        {
            int slot = volley.parent.playerID;
            return slot >= 0 && slot < _counts.Length ? _counts[slot] : null;
        }

        private static void Begins(Player.ProjectileChainAttackState __instance)
        {
            CountOf(__instance)?.Begins();
            Undue(__instance);
            if (__instance.parent.playerID == NetManager.OwnSlot) OwnBeganWith = 0;
        }

        // Before it begins: one that begins from a held button names its way as it does (SwingWays), until its first shot.
        private static void Unsaid(Player.ProjectileChainAttackState __instance)
        {
            if (__instance.parent.playerID == NetManager.OwnSlot) OwnShot = 0;
        }

        /// <summary>How many shots the own wizard's volley started to fire, 0 = it has not started (SkillCharges.OwnCastCount).</summary>
        internal static int OwnBeganWith { get; private set; }

        private static void Starting(Player.ProjectileChainAttackState __instance, out bool __state) => __state = __instance.attackStarted;

        private static void Started(Player.ProjectileChainAttackState __instance, bool __state)
        {
            if (__state || !__instance.attackStarted) return;
            // From here the number of shots stands.
            if (__instance.parent.playerID == NetManager.OwnSlot) OwnBeganWith = __instance.cooldownRef.chargeCount;
#if DEBUG
            if (NetManager.SessionActive)
                Diagnostics.SyncRecorder.Feel("volleyShots", __instance.parent.playerID, __instance.skillID, __instance.cooldownRef.chargeCount);
#endif
        }

        /// <summary>The last shot of the own wizard's volley and which way it went, for the other screens (ToldShots).</summary>
        internal static byte OwnShot { get; private set; }
        internal static uint OwnShotMore { get; private set; }
        internal static Vector2 OwnWay { get; private set; }
        /// <summary>With the name of a swing: how close the pointer was as it began, and whether there was no aim (PressLook.OfTheCast).</summary>
        internal static byte OwnNear { get; private set; }

        /// <summary>The own wizard casts something that is held and beats (HeldBeats). No volley runs at the same time.</summary>
        internal static void TellBeats(byte word) => OwnShot = word;

        /// <summary>The own wizard swings its basic arcana (SwingWays). name: 0 = without one the others cannot tell which swing it is.</summary>
        internal static void TellSwing(ulong name, Vector2 way, byte near)
        {
            if (name == 0 || way == Vector2.zero) return;
            OwnShot = (byte)name;
            OwnShotMore = (uint)(name >> 8);
            OwnWay = way;
            OwnNear = near;
        }

        /// <summary>
        /// The own wizard begins a cast. The word of a step ends here: Hammer Throw has one step only, so without this the word of its next throw was the same as that
        /// of the last one, nobody took it for news, and the others threw 0.15 s later the way that they had themselves (step-ways 2026-12-29_03-31-33). Other words
        /// stay: the press that cuts a swing short still needs its name (CutCasts.Owes).
        /// </summary>
        internal static void CastBegins()
        {
            if (ToldShots.IsStep(OwnShot)) OwnShot = 0;
        }

        /// <summary>The own wizard's signature takes its aim for one more step (StepWays).</summary>
        internal static void TellStep(int step, Vector2 way)
        {
            if (way == Vector2.zero) return;
            OwnShot = ToldShots.WordOfStep(step);
            OwnWay = way;
        }

        /// <summary>The own wizard's held arcana goes off this way (HeldWays). One that charges says its beats in the same byte, and keeps that word.</summary>
        internal static void TellRelease(int step, Vector2 way)
        {
            if (way == Vector2.zero) return;
            if ((OwnShot & OwnBeats.Mark) == 0) TellStep(step, way);
            else OwnWay = way;
        }

        private static void TellShot(Player.ProjectileChainAttackState volley)
        {
            if (volley.parent.playerID != NetManager.OwnSlot || volley.inputVector == Vector2.zero) return;
            OwnShot = WireFit.Byte("shots of a volley", ShotsOf(NetManager.OwnSlot), OwnBeats.Mark - 1);
            OwnWay = volley.inputVector;
        }

        /// <summary>The number of the shot that this wizard's volley fires next with the aim of that moment, 0 = none.</summary>
        internal static int NextShot(int slot) =>
            RunningOf(slot) is Player.ProjectileChainAttackState volley && volley.updateInput && volley.attackStarted && !volley.firstAnim
                ? _counts[slot].Fired + 1 : 0;
        private static void Ends(Player.ProjectileChainAttackState __instance) => CountOf(__instance)?.Ends(Time.frameCount);

        private static bool IsDue(Player.ProjectileChainAttackState volley) =>
            volley.attackStarted && ChaosStopwatch.GetRemainingCharges(volley.shotStopwatchID) > 0;

        private enum Next { None, First, Due }

        // The first shot goes off in the call that also starts the clock.
        private static bool BeforeShot(Player.ProjectileChainAttackState __instance, out Next __state)
        {
            __state = __instance.firstAnim ? Next.First : IsDue(__instance) ? Next.Due : Next.None;
            if (__state != Next.Due || !WaitsForPlayer(__instance)) return true;
            // The clock of the volley runs on, so the next shot is not late. The rest of the method: a dash cuts the volley short.
            __state = Next.None;
            __instance.CancelToDash(false);
#if DEBUG
            Held[__instance.parent.playerID]++;
#endif
            return false;
        }

        private static void Undue(Player.ProjectileChainAttackState volley)
        {
            int slot = volley.parent.playerID;
            if (slot >= 0 && slot < _dueSince.Length) _dueSince[slot] = 0f;
        }

        private static void AfterShot(Player.ProjectileChainAttackState __instance, Next __state)
        {
            if (__state == Next.None || (__state == Next.First && __instance.firstAnim)) return;
            CountOf(__instance)?.Fires(Time.frameCount);
            Undue(__instance);
            TellShot(__instance);
#if DEBUG
            int slot = __instance.parent.playerID;
            if (slot < 0 || slot >= Total.Length) return;
            int number = _counts[slot].Fired;
            if (slot != NetManager.OwnSlot && NetManager.SessionActive && __instance.updateInput && number > 1 && !NetManager.ShotTold(slot, number))
                ThrottledLog.Info("shot-untold", $"[Volley] slot {slot}: shot {number} of {__instance.skillID} fired without its player's word of it (newest word: shot {NetManager.NewestShotTold(slot)}); it goes where the input says.");
            Ways[slot] = unchecked(Ways[slot] * 31 + (__instance.inputVector.y > 0f ? 2 : 1));
            Total[slot]++;
            if (__instance.inputVector.y > 0f) Upwards[slot]++;
#endif
        }

#if DEBUG
        internal static readonly int[] Total = new int[NetManager.MaxSlots]; // for volley-edge
        internal static readonly int[] Upwards = new int[NetManager.MaxSlots];
        internal static readonly long[] Ways = new long[NetManager.MaxSlots]; // which way each arrow flew, in order
        internal static readonly int[] Held = new int[NetManager.MaxSlots]; // frames in which a due shot waited for its player's screen
        internal static int FiredBy(int slot) => _counts[slot].Fired;
#endif

        private static Player.ProjectileChainAttackState? RunningOf(int slot)
        {
            var players = GameController.playerScripts;
            var wizard = players != null && slot >= 0 && slot < players.Length ? players[slot] : null;
            return wizard != null && wizard.fsm != null && _counts[slot].Runs ? wizard.fsm.currentState as Player.ProjectileChainAttackState : null;
        }

        private static int ShotsOf(int slot) => slot >= 0 && slot < _counts.Length ? _counts[slot].CutBy(Time.frameCount) : 0;

        /// <summary>Own wizard: how many shots the volley had fired that the press of this frame cuts short. Of a cast that works in steps, how many (StepShots).
        /// Of one that strikes at its end, one more than its strikes (LandingsOwed). Of any other 1 if it had done its work (CutCasts). 0 = there is none.</summary>
        internal static int CutByPress(int slot)
        {
            int shots = ShotsOf(slot);
            if (shots == 0) shots = StepShots.CutByPress(slot);
            if (shots == 0) shots = LandingsOwed.SaidByPress(slot);
            return shots > 0 ? shots : CutCasts.HadActed() ? 1 : 0;
        }

        /// <summary>The volley of this wizard runs here and has fired fewer shots than that on its player's own screen, and has one left.</summary>
        internal static bool Owes(int slot, int firedThere) =>
            !IsAboutToFreeze(slot) && (RunningOf(slot) is Player.ProjectileChainAttackState volley
                ? _counts[slot].Fired < firedThere && (!volley.attackStarted || volley.cooldownRef.chargeCount > 0)
                : StepShots.Owes(slot, firedThere) ?? LandingsOwed.Owes(slot, firedThere) | CutCasts.Owes(slot) != null);

        // Ice begins only in the wizard's next frame, but the blow that brings it has told already how much its cast had made. What was made after that was the host's alone: a Wind Ball in the
        // hand was thrown so on the host, and every other screen had taken it out at the word of the blow (moments-random 2026-12-30_06-42-42, 92.6 s).
        private static bool IsAboutToFreeze(int slot)
        {
            var players = GameController.playerScripts;
            var wizard = players != null && slot >= 0 && slot < players.Length ? players[slot] : null;
            return wizard != null && wizard.fsm != null && StunnedInput.IceWins(wizard.fsm.queuedState);
        }

        /// <summary>Guest: fires the volley of this arcana at once while it is behind the host's. A shot can be several projectiles.</summary>
        internal static bool FireOwed(int slot, int skill, System.Func<bool> isBehind)
        {
            if (!(RunningOf(slot) is Player.ProjectileChainAttackState volley) || !ReferenceEquals(volley.parent.assignedSkills[skill], volley)) return false;
            bool fired = false;
            while (volley.cooldownRef.chargeCount > 0 && isBehind())
            {
                volley.cooldownRef.chargeCount--;
                // As HandleHoldButton: each shot after the first is made with the other hand, and only asking for the name of its picture changes hands. A Fire
                // Arc bends to the side of the hand: such a shot flew 71 degrees beside the host's (playthrough-loop 2026-12-28_13-56-09, 2109.7 s).
                // Before that the game asks for the aim anew, and so does this: the shot flew the way of the one before it, to the right instead of to the left (roles 2027-01-01_01-20-35, 32.8 s).
                // The word of its way, or else the newest aim of its player (NetManager.AimOf).
                if (volley.firstAnim) volley.firstAnim = false;
                else if (volley.updateInput)
                {
                    if (volley.GetInputVector(false, true, false) != Vector2.zero) volley.inputVector = volley.GetInputVector(true, true, false);
                    _ = volley.OnHoldAnimStr;
                }
                volley.FireChainProjectile();
                _counts[slot].Fires(Time.frameCount);
                fired = true;
            }
            return fired;
        }

        /// <summary>The next shot of this wizard's volley goes off in the next frame, frozen or not.</summary>
        internal static bool FireNow(int slot)
        {
            if (IsAboutToFreeze(slot)) return false;
            if (!(RunningOf(slot) is Player.ProjectileChainAttackState volley))
            {
                if (StepShots.MakeOwed(slot)) return false;
                // The first work of a hammer is to swing it: one that swings already would begin anew, and flew 1.7 units beside the host's (landing-cut 2026-12-31_02-58-06, 51.6 s).
                if (!(CutCasts.Owes(slot) is Player.SkillState cast) || cast is Player.UseHammerThrow) return LandingsOwed.StrikeNow(slot);
                CutCasts.ActNow(slot); // a leap takes off, and lands in the next frame
                return false;
            }
            if (!volley.attackStarted || IsDue(volley)) return false;
            ChaosStopwatch.Stop(volley.shotStopwatchID);
            volley.shotStopwatchID = ChaosStopwatch.Begin(0f, true, volley.shotDelay, volley.cooldownRef.chargeCount, 0);
            ThrottledLog.Info("shot-owed", $"[InputRelay] slot {slot}: {volley.skillID} had fired once more on its player's own screen; fired here too, before the next cast");
            return false;
        }
    }
}
