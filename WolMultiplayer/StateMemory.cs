using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some attacks come in parts, and each part is the same state again. The state counts them at its end, or when it
    // hits, and begins the next part by that. A guest leaves a state when the host does, often a moment before its own
    // copy has counted, and from then on it showed the parts the wrong way round: the earth rogue's way back began
    // with the pause and the waves of its way out, four units from where the host's hit. So the host says with every
    // state which part it is, and the copy begins that one. These are all states of enemies and bosses that read in
    // OnEnter what an earlier use has left; the last boss's lunge asks for the state before it, which is right here too.
    internal static class StateMemory
    {
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthDashState, bool> WayOut =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthDashState, bool>("primaryDash");
        private static readonly AccessTools.FieldRef<EarthRogue.EarthRogueEarthDashState, Vector2> DashedFrom =
            AccessTools.FieldRefAccess<EarthRogue.EarthRogueEarthDashState, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherStrafeState, int> Strafes =
            AccessTools.FieldRefAccess<SuperArcher.SuperArcherStrafeState, int>("strafeCounter");
        private static readonly AccessTools.FieldRef<SuperBlob.SuperBlobAttackState, int> Jumps =
            AccessTools.FieldRefAccess<SuperBlob.SuperBlobAttackState, int>("attackComboCount");
        private static readonly AccessTools.FieldRef<SuperKnight.SuperKnightLungeState, bool> LungesAgain =
            AccessTools.FieldRefAccess<SuperKnight.SuperKnightLungeState, bool>("repeatLunge");
        private static readonly AccessTools.FieldRef<SuperMage.SuperMageQuickShotState, int> Shots =
            AccessTools.FieldRefAccess<SuperMage.SuperMageQuickShotState, int>("repeatCounter");
        // Every rogue strikes with one hand and then with the other. A second stroke that a blow ended in the frame in which it began no guest heard of, and
        // from then on it struck with the wrong hand until it fell (playthrough-loop 2026-12-28_07-58-39, 895.7 and 1358.8 s).
        private static readonly AccessTools.FieldRef<Rogue.RogueAttackState, bool> OtherHand =
            AccessTools.FieldRefAccess<Rogue.RogueAttackState, bool>("queueDoubleAttack");
        private const int ShotsBeforeTheLast = 1; // SuperMageQuickShotState.repeatCountMax

        /// <summary>Host, before the state begins: is this the later part?</summary>
        internal static bool IsLaterPart(IState next)
        {
            switch (next)
            {
                case EarthRogue.EarthRogueEarthDashState dash: return !WayOut(dash);
                case SuperArcher.SuperArcherStrafeState strafe: return Strafes(strafe) > 0;
                case SuperBlob.SuperBlobAttackState jump: return Jumps(jump) > 0;
                case SuperKnight.SuperKnightLungeState lunge: return LungesAgain(lunge);
                case SuperMage.SuperMageQuickShotState shot: return Shots(shot) >= ShotsBeforeTheLast;
                case Rogue.RogueAttackState stroke: return OtherHand(stroke);
                case Seeker.SeekerIdleState idle: return SeekerSync.HasLeapt(idle.parent);
                default: return false;
            }
        }

        /// <summary>Guest, before the state begins. goal: where the host's dash goes.</summary>
        internal static void Prepare(IState? next, bool laterPart, Vector2 goal, ref AttackParts parts)
        {
            switch (next)
            {
                case EarthRogue.EarthRogueEarthDashState dash:
                    WayOut(dash) = !laterPart;
                    if (laterPart) DashedFrom(dash) = goal;
                    break;
                case SuperArcher.SuperArcherStrafeState strafe: Strafes(strafe) = Part(Strafes(strafe), laterPart); break;
                case SuperBlob.SuperBlobAttackState jump: Jumps(jump) = parts.Begins(laterPart, Jumps(jump)); break;
                case SuperKnight.SuperKnightLungeState lunge: LungesAgain(lunge) = laterPart; break;
                case Rogue.RogueAttackState stroke: OtherHand(stroke) = laterPart; break;
                case SuperMage.SuperMageQuickShotState shot: Shots(shot) = laterPart ? ShotsBeforeTheLast : 0; break;
            }
        }

        /// <summary>Host, before the state begins: where a dash goes. The way back is only looked up as it begins.</summary>
        internal static Vector2 Goal(Enemy.DashState dash, Vector2 destination) =>
            dash is EarthRogue.EarthRogueEarthDashState back && !WayOut(back) ? DashedFrom(back) : destination;

        private static int Part(int own, bool laterPart) => laterPart ? Mathf.Max(own, 1) : 0;
    }

    // A lancer that a blow ends after its take-off has raised its dust there and lands all the same (OnExit): with a crater,
    // a ring of dust and the sound of it. A guest hears of the blow sooner than it began the leap, so its copy can still be
    // winding up (enemies-thunder 2026-12-27_18-16-03, 80.6 s). So the host says that it had jumped, as for an attack that
    // had come off, and the copy takes off before the blow.
    internal static class LancerJump
    {
        private static readonly AccessTools.FieldRef<Lancer.LancerLeapAttackState, bool> HasJumped =
            AccessTools.FieldRefAccess<Lancer.LancerLeapAttackState, bool>("hasJumped");

        internal static bool Jumped(Lancer.LancerLeapAttackState leap) => HasJumped(leap);

        // In the air it strikes or, a thunder lancer, throws its javelin, and that comes down and hurts after its death too. A copy that is
        // too far behind for the death to wait (LateAttack) died before it had thrown, and a guest was hurt for 35 by nothing (ground-aims 2026-12-27_19-21-58,
        // 79.4 s). So the death says that it was made (EnemyDeath.AttackSteps), and the copy makes it before it dies.
        private static readonly AccessTools.FieldRef<Lancer.LancerLeapAttackState, bool> Made =
            AccessTools.FieldRefAccess<Lancer.LancerLeapAttackState, bool>("attackCreated");

        // An earth lancer lands and lets three spikes come up, 0.15 s apart. It was killed after the second; the death told of the strike alone, and
        // the guest's copy died before its own second (playthrough-hard 2026-12-28_06-41-42, 290.1 s).
        private static readonly AccessTools.FieldRef<EarthLancer.EarthLancerSpearSpikeState, bool> SpikesBegun =
            AccessTools.FieldRefAccess<EarthLancer.EarthLancerSpearSpikeState, bool>("spikeStarted");
        private static readonly AccessTools.FieldRef<EarthLancer.EarthLancerSpearSpikeState, int> Spikes =
            AccessTools.FieldRefAccess<EarthLancer.EarthLancerSpearSpikeState, int>("spikeCount");
        private static readonly AccessTools.FieldRef<EarthLancer.EarthLancerSpearSpikeState, int> SpikeClock =
            AccessTools.FieldRefAccess<EarthLancer.EarthLancerSpearSpikeState, int>("spikeStopwatchID");

        private static readonly AccessTools.FieldRef<Lancer.LancerLeapAttackState, bool> HasLanded =
            AccessTools.FieldRefAccess<Lancer.LancerLeapAttackState, bool>("hasLanded");
        private static readonly AccessTools.FieldRef<Lancer.LancerLeapAttackState, ChaosQuickStopwatch> LandingPause =
            AccessTools.FieldRefAccess<Lancer.LancerLeapAttackState, ChaosQuickStopwatch>("landingStopwatch");

        /// <summary>
        /// Its next Update lets a spike come up. The first one comes in the call that starts their clock (ExitTransition), so there is no clock to ask yet: a copy
        /// did not wait for that place and took its own (ground-aims 2026-12-28_21-01-28, 152.8 and 195.3 s).
        /// </summary>
        internal static bool SpikeIsDue(EarthLancer.EarthLancerSpearSpikeState spear) =>
            SpikesBegun(spear) ? ChaosStopwatch.GetRemainingCharges(SpikeClock(spear)) > 0 : HasLanded(spear) && !LandingPause(spear).IsRunning;

        internal static byte StepsOf(Lancer.LancerLeapAttackState leap) =>
            leap is EarthLancer.EarthLancerSpearSpikeState spear && SpikesBegun(spear)
                ? LateAttack.LeapSteps(Made(leap), Spikes(spear), ChaosStopwatch.GetRemainingIntervals(SpikeClock(spear)))
                : LateAttack.LeapSteps(Made(leap), 0, 0);

        internal static void LetThrow(Lancer.LancerLeapAttackState leap)
        {
            if (Made(leap)) return;
            Made(leap) = true;
            leap.CreateLanceStrike();
        }
    }

    // A super coffin that a blow ends in its jump lands all the same once it has thrown its lid ahead (OnExit): with a
    // crater and a ring of blocks that hurt. A guest's copy that had not come that far went without, while the host's
    // blocks were there. So the host says that it had thrown the lid, and the copy catches up before the blow.
    internal static class CoffinJump
    {
        private static readonly AccessTools.FieldRef<SuperCoffin.SuperCoffinJumpAttackState, bool> Jumped =
            AccessTools.FieldRefAccess<SuperCoffin.SuperCoffinJumpAttackState, bool>("jumpStarted");
        private static readonly AccessTools.FieldRef<SuperCoffin.SuperCoffinJumpAttackState, bool> LidThrown =
            AccessTools.FieldRefAccess<SuperCoffin.SuperCoffinJumpAttackState, bool>("dropCompleted");
        private static readonly MethodInfo ThrowLid = AccessTools.Method(typeof(SuperCoffin), "CreateCoffinBlock");
        private const int LidLevel = 2; // as the state passes it

        internal static bool LandsAnyway(SuperCoffin.SuperCoffinJumpAttackState jump) => LidThrown(jump);

        internal static void LetLand(SuperCoffin.SuperCoffinJumpAttackState jump)
        {
            if (LidThrown(jump)) return;
            Vector2 at = jump.parent.transform.position;
            ThrowLid.Invoke(jump.parent, new object[] { at, at, false, 0f, LidLevel }); // the landing takes it away again
            Jumped(jump) = true;
            LidThrown(jump) = true;
        }
    }
}
