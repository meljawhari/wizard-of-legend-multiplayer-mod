using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Action = System.Action;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The Chaos Ball takes three more needles every 0.1 s, and once it is full it shoots three every 0.1 s until the button is let go.
    // A release beside such a beat came before it on one screen and after it on the other: in both casts of spells-chaos of
    // 2026-12-27 that did so, three needles flew on one screen only, and with one beat less while it charges the ball is
    // not a full one. Now the player's own screen counts the beats (HeldBeats), and the copies do as many.
    // The other six that charge get one charge more every 0.2 s, or all at once in their first cast (ArcanaMemory), and go off as strongly as they are charged. On one
    // guest a friend's first Vacuum Flame charged slowly and got only three of its five charges: 8 strikes and an ordinary burst instead of 10 and the big one
    // (moments-random-versus 2026-12-29_17-00-15, 78.0 s). Each picture that holds the ball takes one of them in, and that guest's own
    // signature had slowed its game before the friend's copy held it, so few were left until the release. So all seven are counted; tools/PatchCheck/Charging.cs finds one that is not.
    // The Shock Nova strikes once more for each charge, one every 0.25 s, and harder with all of them. It holds no ball and has an AddCharge of its own, so nobody had counted it.
    [ModFeature]
    internal static class BallNeedles
    {
        private static OwnBeats _own;
        private static readonly ToldBeats[] _told = new ToldBeats[NetManager.MaxSlots];
#if DEBUG
        internal static readonly int[] Total = new int[NetManager.MaxSlots]; // beats of each wizard on this screen; for held-casts
        internal static readonly int[] Volleys = new int[NetManager.MaxSlots]; // of those, the ones that shot
        internal static int MadeUp;
#endif
        private static bool _owing; // a beat that the own clock did not ask for

        // What gives the ball in the hand one more charge.
        private static readonly System.Type[] Charging =
        {
            typeof(Player.UseChaosBall), typeof(Player.UseVacuumFlame), typeof(Player.UseWindBall), typeof(Player.UseWaterBall), typeof(Player.UseExplodingBoulder),
            typeof(Player.ShootChargedArrowState), typeof(Player.ShootBallLightningState)
        };

        private static readonly System.Reflection.MethodInfo Charge = AccessTools.DeclaredMethod(typeof(Player.ProjectileChargeAttackState), "AddProjectileCharge"),
                                                             Shoot = AccessTools.DeclaredMethod(typeof(Player.UseChaosBall), "PlayChargeEffects"),
                                                             ChargeNova = AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "AddCharge");
        internal static readonly AccessTools.FieldRef<Player.UseShockNova, ShockNova> NovaOf = AccessTools.FieldRefAccess<Player.UseShockNova, ShockNova>("currentSN");

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(BallNeedles), name);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileChargeAttackState), "OnEnter"), prefix: Own(nameof(Begins)));
            foreach (var arcana in Charging) yield return () => h.Patch(AccessTools.DeclaredMethod(arcana, "AddProjectileCharge"), prefix: Own(nameof(MayCharge)));
            yield return () => h.Patch(Shoot, prefix: Own(nameof(MayShoot)), postfix: Own(nameof(HasShot)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileHoldAttackState), "Update"), postfix: Own(nameof(CatchUp)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "OnEnter"), prefix: Own(nameof(Begins)));
            yield return () => h.Patch(ChargeNova, prefix: Own(nameof(MayChargeNova)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "HandleHoldButton"), postfix: Own(nameof(CatchUpNova)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "ExecuteSkill"), prefix: Own(nameof(CatchUpNova))); // it goes off in there
        }

        private static void OnSessionEnd() => System.Array.Clear(_told, 0, _told.Length);

        private static int SlotOf(Player.SkillState ball)
        {
            int slot = ball.parent.playerID;
            return NetManager.SessionActive && slot >= 0 && slot < _told.Length ? slot : -1;
        }

        private static void Begins(Player.SkillState __instance)
        {
            int slot = SlotOf(__instance);
            if (slot < 0) return;
            if (slot != NetManager.OwnSlot)
            {
                _told[slot].Begins(NetManager.RemoteInputs[slot].Shot, NetManager.RemoteInputs[slot].Balls);
                return;
            }
            _own.Begins();
            VolleyShots.TellBeats(_own.Word);
        }

        private static int Charges(Player.ProjectileChargeAttackState ball) => ball.isUltimate ? 0 : ball.maxCharge - ball.minCharge; // beats until it is full

        // A beat is due by the clock of this screen, or owed. Counts it if it takes place. A clock that still charges when the first shot is told, or that is through before the
        // last charge is told, asks for the wrong kind: it only says that one is due, and CatchUp does the right one in the same frame. Else the word for a shot was used up
        // on a ball that was full, and three needles were missing (held-casts-versus 2026-12-29_22-25-47, 53.0 s).
        private static bool Beat(Player.SkillState ball, bool shoots, int charges)
        {
            int slot = SlotOf(ball);
            if (slot < 0) return true;
            if (slot == NetManager.OwnSlot)
            {
                _own.Beats();
#if DEBUG
                Total[slot]++;
#endif
                VolleyShots.TellBeats(_own.Word);
                return true;
            }
            _told[slot].Hear(NetManager.RemoteInputs[slot].Shot, NetManager.RemoteInputs[slot].Balls);
            if (!_owing)
            {
                _told[slot].Due();
                if (!_told[slot].MayBeat || !_told[slot].IsNext(shoots, charges)) return false;
            }
            _told[slot].Beat();
#if DEBUG
            Total[slot]++;
            if (_owing) MadeUp++;
#endif
            return true;
        }

        /// <summary>Another's copy: this arcana charges, and what its player's own screen has said so far does not fill it. The Chaos Ball shoots on when it is full.</summary>
        internal static bool MayGetMore(Player.SkillState arcana, int slot)
        {
            if (arcana is Player.UseShockNova nova) return !nova.isUltimate && TakesMore(NovaOf(nova));
            if (!(arcana is Player.ProjectileChargeAttackState ball) || System.Array.IndexOf(Charging, ball.GetType()) < 0) return false;
            _told[slot].Hear(NetManager.RemoteInputs[slot].Shot, NetManager.RemoteInputs[slot].Balls);
            return ball is Player.UseChaosBall || _told[slot].Told < Charges(ball);
        }

        private static bool MayCharge(Player.ProjectileChargeAttackState __instance) => Beat(__instance, false, Charges(__instance));

        // A full one, and the four of the signature, take no more: the game asks on, and it changes nothing.
        private static bool TakesMore(ShockNova? nova) => nova != null && nova.currentCharge < nova.maxCharge;

        private static bool MayChargeNova(Player.UseShockNova __instance) => __instance.isUltimate || !TakesMore(NovaOf(__instance)) || Beat(__instance, false, int.MaxValue); // it only charges

        private static void CatchUpNova(Player.UseShockNova __instance)
        {
            int slot = SlotOf(__instance);
            if (slot < 0 || slot == NetManager.OwnSlot || __instance.isUltimate) return;
            _told[slot].Hear(NetManager.RemoteInputs[slot].Shot, NetManager.RemoteInputs[slot].Balls);
            while ((NetManager.IsHost ? _told[slot].Owes : _told[slot].IsBehind) && TakesMore(NovaOf(__instance)))
            {
                int before = _told[slot].Beats;
                _owing = true;
                try { ChargeNova.Invoke(__instance, null); }
                finally { _owing = false; }
                if (_told[slot].Beats == before) return;
                ThrottledLog.Info("beat-owed", $"[Shots] P{slot}: charge {before + 1} of {__instance.skillID}, as on its player's own screen");
            }
        }

        // While it charges this only makes a sound.
        private static bool MayShoot(Player.UseChaosBall __instance, out bool __state)
        {
            __state = __instance.holdReleased;
            if (!__instance.fullyCharged) return true;
            if (!Beat(__instance, true, Charges(__instance))) return false;
#if DEBUG
            if (SlotOf(__instance) >= 0) Volleys[SlotOf(__instance)]++;
#endif
            return true;
        }

        private static void HasShot(Player.UseChaosBall __instance, bool __state)
        {
            int slot = SlotOf(__instance);
            if (slot < 0 || __state || !__instance.holdReleased) return;
            // This beat was the last one that it can be held for.
            if (slot != NetManager.OwnSlot) __instance.holdReleased = _told[slot].MayLetGo;
            else
            {
                _own.LetsGo();
                VolleyShots.TellBeats(_own.Word);
            }
        }

        private static void CatchUp(Player.ProjectileHoldAttackState __instance)
        {
            if (!(__instance is Player.ProjectileChargeAttackState ball)) return;
            int slot = SlotOf(ball);
            if (slot < 0 || slot == NetManager.OwnSlot || !ReferenceEquals(ball.parent.fsm.currentState, ball) || ball.currentProjectile == null) return;
            _told[slot].Hear(NetManager.RemoteInputs[slot].Shot, NetManager.RemoteInputs[slot].Balls);
            while (NetManager.IsHost ? _told[slot].Owes : _told[slot].IsBehind)
            {
                int before = _told[slot].Beats;
                bool full = ball.fullyCharged;
                bool shoots = before >= Charges(ball);
                if (shoots && !(ball is Player.UseChaosBall)) break; // full: only the Chaos Ball goes on after that
                _owing = true;
                try
                {
                    if (shoots) ball.fullyCharged = true;
                    (shoots ? Shoot : Charge).Invoke(ball, null);
                }
                finally
                {
                    _owing = false;
                    ball.fullyCharged = full;
                }
                if (_told[slot].Beats == before) break; // another patch kept it from going off
                ThrottledLog.Info("beat-owed", $"[Shots] P{slot}: beat {before + 1} of {ball.skillID}, as on its player's own screen (one every {ball.calcChargeTime:0.##} s here)");
            }
            // Full by what its player's screen said, before the clock here is: as ProjectileChargeAttackState.HandleHoldButton goes on then. A Water Ball sounded as if it were still
            // being charged, and its loop never began (held-casts 2026-12-29_20-09-17, 61.2 s). The Chaos Ball shoots by the beats that are told.
            if (!(ball is Player.UseChaosBall) && !ball.fullyCharged && ball.holdStarted && _told[slot].Beats >= ball.maxCharge - ball.minCharge)
            {
                ball.fullyCharged = true;
                ball.postStopwatchID = ChaosStopwatch.Begin(ball.calcChargeTime, false, 0f, 0, 0);
            }
            if (_told[slot].LetGo && ball.holdStarted) ball.holdReleased = true;
        }
    }
}
