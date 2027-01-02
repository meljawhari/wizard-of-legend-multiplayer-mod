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
        // Every rogue strikes with one hand and then with the other. A second stroke that a blow ended in the frame in which it began no guest heard of, and
        // from then on it struck with the wrong hand until it fell (playthrough-loop 2026-12-28_07-58-39, 895.7 and 1358.8 s).

        private const int ShotsBeforeTheLast = 1; // SuperMageQuickShotState.repeatCountMax

        /// <summary>Host, before the state begins: is this the later part?</summary>
        internal static bool IsLaterPart(IState next)
        {
            switch (next)
            {
                case EarthRogue.EarthRogueEarthDashState dash: return !dash.primaryDash;
                case SuperArcher.SuperArcherStrafeState strafe: return strafe.strafeCounter > 0;
                case SuperBlob.SuperBlobAttackState jump: return jump.attackComboCount > 0;
                case SuperKnight.SuperKnightLungeState lunge: return lunge.repeatLunge;
                case SuperMage.SuperMageQuickShotState shot: return shot.repeatCounter >= ShotsBeforeTheLast;
                case Rogue.RogueAttackState stroke: return stroke.queueDoubleAttack;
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
                    dash.primaryDash = !laterPart;
                    if (laterPart) dash.startPosition = goal;
                    break;
                case SuperArcher.SuperArcherStrafeState strafe: strafe.strafeCounter = Part(strafe.strafeCounter, laterPart); break;
                case SuperBlob.SuperBlobAttackState jump: jump.attackComboCount = parts.Begins(laterPart, jump.attackComboCount); break;
                case SuperKnight.SuperKnightLungeState lunge: lunge.repeatLunge = laterPart; break;
                case Rogue.RogueAttackState stroke: stroke.queueDoubleAttack = laterPart; break;
                case SuperMage.SuperMageQuickShotState shot: shot.repeatCounter = laterPart ? ShotsBeforeTheLast : 0; break;
            }
        }

        /// <summary>Host, before the state begins: where a dash goes. The way back is only looked up as it begins.</summary>
        internal static Vector2 Goal(Enemy.DashState dash, Vector2 destination) =>
            dash is EarthRogue.EarthRogueEarthDashState back && !back.primaryDash ? back.startPosition : destination;

        private static int Part(int own, bool laterPart) => laterPart ? Mathf.Max(own, 1) : 0;
    }

    // A lancer that a blow ends after its take-off has raised its dust there and lands all the same (OnExit): with a crater,
    // a ring of dust and the sound of it. A guest hears of the blow sooner than it began the leap, so its copy can still be
    // winding up (enemies-thunder 2026-12-27_18-16-03, 80.6 s). So the host says that it had jumped, as for an attack that
    // had come off, and the copy takes off before the blow.
    internal static class LancerJump
    {
        internal static bool Jumped(Lancer.LancerLeapAttackState leap) => leap.hasJumped;

        /// <summary>
        /// Its next Update lets a spike come up. The first one comes in the call that starts their clock (ExitTransition), so there is no clock to ask yet: a copy
        /// did not wait for that place and took its own (ground-aims 2026-12-28_21-01-28, 152.8 and 195.3 s).
        /// </summary>
        internal static bool SpikeIsDue(EarthLancer.EarthLancerSpearSpikeState spear) =>
            spear.spikeStarted ? ChaosStopwatch.GetRemainingCharges(spear.spikeStopwatchID) > 0 : spear.hasLanded && !spear.landingStopwatch.IsRunning;

        internal static byte StepsOf(Lancer.LancerLeapAttackState leap) =>
            leap is EarthLancer.EarthLancerSpearSpikeState spear && spear.spikeStarted
                ? LateAttack.LeapSteps(leap.attackCreated, spear.spikeCount, ChaosStopwatch.GetRemainingIntervals(spear.spikeStopwatchID))
                : LateAttack.LeapSteps(leap.attackCreated, 0, 0);

        internal static void LetThrow(Lancer.LancerLeapAttackState leap)
        {
            if (leap.attackCreated) return;
            leap.attackCreated = true;
            leap.CreateLanceStrike();
        }
    }

    // A super coffin that a blow ends in its jump lands all the same once it has thrown its lid ahead (OnExit): with a
    // crater and a ring of blocks that hurt. A guest's copy that had not come that far went without, while the host's
    // blocks were there. So the host says that it had thrown the lid, and the copy catches up before the blow.
    internal static class CoffinJump
    {
        private const int LidLevel = 2; // as the state passes it

        internal static bool LandsAnyway(SuperCoffin.SuperCoffinJumpAttackState jump) => jump.dropCompleted;

        internal static void LetLand(SuperCoffin.SuperCoffinJumpAttackState jump)
        {
            if (jump.dropCompleted) return;
            Vector2 at = jump.parent.transform.position;
            jump.parent.CreateCoffinBlock(at, at, false, 0f, LidLevel); // the landing takes it away again
            jump.jumpStarted = true;
            jump.dropCompleted = true;
        }
    }
}
