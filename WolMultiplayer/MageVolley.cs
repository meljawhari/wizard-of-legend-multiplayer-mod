using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A mage makes its fireballs one after the other and then lets them all fly. A blow ends that, on a guest's screen a little
    // later than on the host's. Both count the steps of a volley: each time fireballs appear, all are there, or they fly. The
    // blow and the death say how many there were on the host (EnemyStateEntry.GoalHeading, EnemyDeath.AttackSteps), and the
    // copy goes on to that step and no further (LateAttack, and Before here). If it was ahead and its fireballs fly already, they go out.
    // Where the game's time all but stands, nothing comes by its clock: then the copy makes what it lacks at once (MakeDue).
    // A volley that something else breaks off, as a fall into a pit, is told the same way (EnemyStateEntry.VolleyGoal).
    [ModFeature]
    internal static class MageVolley
    {
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, System.Collections.Generic.List<Projectile>> Shots =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, System.Collections.Generic.List<Projectile>>("projectileList");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Created =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("projectilesCreated");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Fired =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("projectilesFired");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Begun =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("attackInitalized");

        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, int> CastClock =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, int>("castStopwatchID");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, int> HoldClock =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, int>("holdStopwatchID");
        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, int> WaveClock =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, int>("waveStopwatchID");
        private static readonly AccessTools.FieldRef<FrostMage.FrostMageSpreadShotState, int> PointClock =
            AccessTools.FieldRefAccess<FrostMage.FrostMageSpreadShotState, int>("pointedStopwatchID");

        internal struct Stage
        {
            public int Shots;
            public bool Created, Fired;
            public Projectile[]? Ready; // that this call lets fly
        }

        private static void Patch(Harmony h)
        {
            var volley = typeof(Mage.BaseSpreadShotState);
            h.Patch(AccessTools.DeclaredMethod(volley, "OnEnter"), postfix: new HarmonyMethod(typeof(MageVolley), nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(volley, "ExecuteSkill"),
                prefix: new HarmonyMethod(typeof(MageVolley), nameof(Before)), postfix: new HarmonyMethod(typeof(MageVolley), nameof(After)));
        }

        private static void Begins(Mage.BaseSpreadShotState __instance)
        {
            if (EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId mage)
            {
                mage.VolleySteps = 0;
                mage.MakesNone = false;
                mage.Flown = null;
            }
        }

        /// <summary>
        /// Guest: a blow or the death ended the host's volley, and the copy goes on for as long as the host's lasted, and a frame, to show what that did.
        /// A wind mage winds up for 0.9 s within its volley. Struck right before the end of that, its copy came to the arrows in that frame, let
        /// them fly and lost them at once: a puff, five arrows that fade, dust and a sound (rooms-air-2 2026-12-28_03-59-36, 134.9 and 296.7 s).
        /// </summary>
        internal static void HostEnded(EnemyNetId mage, int hostSteps)
        {
            if (VolleyLimit.EndedBeforeItsFirst(mage.Entity.fsm?.currentState is Mage.BaseSpreadShotState, hostSteps)) mage.MakesNone = true;
        }

        /// <summary>
        /// Guest: the clock that the next step of this volley waits for has run out. The guardian of an exit died 16 ms after a ball of its second wave. Its room was won
        /// 37 ms later, which all but stops the game's time, and the copy, 76 ms behind, died one ball short (pause-alone-floor 2026-12-31_00-23-14, 31.3 s).
        /// </summary>
        internal static void MakeDue(Mage.BaseSpreadShotState volley)
        {
            if (!Begun(volley))
            {
                if (Fired(volley) && EnemyStateSync.IdOf(volley.fsm) is EnemyNetId mage && mage.VolleySteps > 0) return; // the next wave begins by itself
                ChaosStopwatch.Stop(volley.windupStopwatchID);
            }
            else if (!Created(volley))
            {
                RunsOut(CastClock(volley));
                if (volley is FrostMage.FrostMageSpreadShotState frost) ChaosStopwatch.Stop(PointClock(frost));
            }
            else ChaosStopwatch.Stop(Fired(volley) ? WaveClock(volley) : HoldClock(volley));
        }

        /// <summary>A clock that is gone counts as run out. One that beats has its next beat now, and those after it stay.</summary>
        internal static void RunsOut(int id)
        {
            if (!ChaosStopwatch.entries.TryGetValue(id, out var clock)) return;
            if (!clock.useInterval) ChaosStopwatch.Stop(id);
            else if (clock.charges <= 0 && clock.intervalsRemaining > 0)
            {
                clock.intervalsRemaining--;
                clock.charges = 1;
            }
        }

        // A wave begins with what the last one left in the fields.
        // False: the host's volley was stopped at this step, and what comes next is known here already and only waits for its time. Or the host's mage
        // has had its last blow, and how far it was is not known yet.
        private static bool Before(Mage.BaseSpreadShotState __instance, out Stage __state)
        {
            __state = Begun(__instance) ? new Stage { Shots = Shots(__instance).Count, Created = Created(__instance), Fired = Fired(__instance),
                Ready = !NetManager.IsHost && Created(__instance) && !Fired(__instance) ? Shots(__instance).ToArray() : null } : new Stage();
            if (NetManager.IsHost || !(EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId mage)
                || !(mage.MakesNone && Begun(__instance)) && !AttackBeats.AwaitsDeath(mage, __instance) && VolleyLimit.MayLetGo(mage.VolleySteps, EnemyStateSync.HostsSteps(__instance.fsm))) return true;
            // The game holds the first picture until they fly, also while all hang there, and keeps them from going out by themselves. The arm
            // came down while the copy waited (last-shots 2026-12-28_02-39-29 and _03-28-14, 26.3 s).
            // Before its first step the fields tell of the volley before: OnEnter clears attackInitalized only.
            bool first = !Begun(__instance) && mage.VolleySteps == 0;
            if (first || !Created(__instance)) __instance.parent.anim.Play(__instance.castingAnimName, -1, 0f);
            else if (!Fired(__instance)) __instance.OnProjectileHold();
            return false;
        }

        private static void After(Mage.BaseSpreadShotState __instance, Stage __state, bool __runOriginal)
        {
            if (!__runOriginal) return;
            if (!Begun(__instance) && !Fired(__instance)) return;
            bool flies = Fired(__instance) && !__state.Fired;
            bool step = Shots(__instance).Count > __state.Shots || (Created(__instance) && !__state.Created) || flies;
            if (!step || !(EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId mage) || mage.VolleySteps == byte.MaxValue) return;
            mage.VolleySteps++;
            mage.VolleySteppedAt = Time.time;
            mage.Flown = flies ? __state.Ready : null;
        }

        /// <summary>Guest: a blow ended the volley of the host's mage after this many steps. Those that hang in the air go out by themselves.</summary>
        internal static void TakeBack(EnemyNetId mage, int stepsOnHost)
        {
            if (mage.Flown == null || mage.VolleySteps <= stepsOnHost) return;
            foreach (var shot in mage.Flown)
                if (ShotTakeBack.IsStillThere(shot, mage.Entity)) ShotTakeBack.GoOut(shot);
            mage.Flown = null;
            ThrottledLog.Info("mage-ahead", $"[EnemySync] {mage.Id}: its fireballs go out, the host's was stopped before they flew");
        }
    }
}
