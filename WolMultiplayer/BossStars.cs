using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The stars over a stunned boss, small boss, pinata or boss dummy go by a clock of its stun, which each blow in the stun sets on by half as much, by a third, a quarter and so on. Two blows of
    // the host 64 ms apart came to a guest as one, which said nothing of that: its stars went out 0.97 s after, in the middle of the stun, and no later blow brought them back, as the game
    // gives stars that have gone out only a new time (last-boss-3 2027-01-01_13-19-48, client3, 48.0 s: 2.4 s without them).
    // So each blow says how long the host's clock runs from then on and whether the host's stars turn (StunClock.cs). The copy has the same clock, and its stars go with its stun,
    // which ends by the host's word. However long the host makes a stun, and however it does that: what counts is the clock that it has.
    // Ordinary enemies: EnemyStateSync.PrepareStun and ShowStars. Wizards: StunShows.GoWithTheStun.
    // No patches here. EnemyStateSync asks as it sends and as a copy begins its state, EnemyRecovers as the time of stars is up.
    internal static class BossStars
    {
        private static readonly AccessTools.FieldRef<Boss.BossHurtState, int> ClockOfABoss = AccessTools.FieldRefAccess<Boss.BossHurtState, int>("hurtStopwatchID");
        private static readonly AccessTools.FieldRef<MiniBoss.MiniBossHurtState, int> ClockOfASmallOne = AccessTools.FieldRefAccess<MiniBoss.MiniBossHurtState, int>("hurtStopwatchID");
        private static readonly AccessTools.FieldRef<Pinata.PinataHurtState, int> ClockOfAPinata = AccessTools.FieldRefAccess<Pinata.PinataHurtState, int>("hurtStopwatchID");
        private static readonly AccessTools.FieldRef<BossDummy.BossDummyHurtState, int> ClockOfADummy = AccessTools.FieldRefAccess<BossDummy.BossDummyHurtState, int>("hurtStopwatchID");

        /// <summary>The stuns that have a clock of their own. tools/PatchCheck/StunStars.cs names any other of the game.</summary>
        internal static bool Has(IState? state) =>
            state is Boss.BossHurtState || state is MiniBoss.MiniBossHurtState || state is Pinata.PinataHurtState || state is BossDummy.BossDummyHurtState;

        internal static int ClockOf(IState stun) =>
            stun is Boss.BossHurtState boss ? ClockOfABoss(boss)
            : stun is MiniBoss.MiniBossHurtState small ? ClockOfASmallOne(small)
            : stun is Pinata.PinataHurtState pinata ? ClockOfAPinata(pinata)
            : ClockOfADummy((BossDummy.BossDummyHurtState)stun);

        private static void SetClock(IState stun, int clock)
        {
            if (stun is Boss.BossHurtState boss) ClockOfABoss(boss) = clock;
            else if (stun is MiniBoss.MiniBossHurtState small) ClockOfASmallOne(small) = clock;
            else if (stun is Pinata.PinataHurtState pinata) ClockOfAPinata(pinata) = clock;
            else if (stun is BossDummy.BossDummyHurtState dummy) ClockOfADummy(dummy) = clock;
        }

        /// <summary>Host, before the state begins: the next message about it says how long it stuns. A number that says something else of the blow stays, and the length goes beside it.</summary>
        internal static void WillTell(EnemyNetId netId, IState? next)
        {
            if (netId.GoalNumber != 0 || !Has(next)) return;
            netId.Goal = Vector2.zero;
            netId.GoalNumber = EnemyStateEntry.ClockGoal;
            netId.GoalHeading = 0;
        }

        /// <summary>Host, with every message.</summary>
        internal static void Tell(EnemyNetId netId, IState? state)
        {
            if (!EnemyStateEntry.TellsAClock(netId.GoalNumber) || !Has(state) || !(state is Entity.HurtState hurt)) return;
            int clock = ClockOf(hurt);
            netId.Goal.x = netId.StunTold.Said(netId.StateSeq, clock, Time.time - netId.StateSince + ChaosStopwatch.GetRemainingTime(clock), EnemyStateSync.HasStars(netId.Entity, hurt));
        }

        /// <summary>Guest, right before the host's stun begins here. Stars that have gone out are forgotten, or the game would only give them a new time.</summary>
        internal static void Prepare(Entity enemy, EnemyStateEntry news, IState state)
        {
            if (!news.SaysAClock || !(state is Entity.HurtState hurt)) return;
            bool stars = StunShows.HasStars(news.GoalX), turn = EnemyStateSync.HasStars(enemy, hurt);
            EnemyRecovers.WithoutStars = stars ? null : enemy;
            if (stars && turn) return;
            if (turn) EnemyStateSync.StarsOf(hurt).Stop(false);
            EnemyStateSync.StarsOf(hurt) = null!;
        }

        /// <summary>Guest: the stun has begun here, by the copy's own count of blows. Now it has the host's clock, and as many stars as that leaves.</summary>
        internal static void Begun(Entity enemy, EnemyStateEntry news)
        {
            if (!news.SaysAClock || !Has(enemy.fsm.currentState) || !(enemy.fsm.currentState is Entity.HurtState hurt)) return;
            ChaosStopwatch.Stop(ClockOf(hurt));
            int clock = ChaosStopwatch.Begin(StunShows.LengthOf(news.GoalX), false, 0f, 0, 0);
            SetClock(hurt, clock);
            if (EnemyStateSync.HasStars(enemy, hurt)) EnemyStateSync.StarsOf(hurt).Readjust(-1f, clock);
        }

        /// <summary>Guest: these stars are those of a stun that goes on here, so they stay. The end of the stun takes them away (Reset), and that is the host's to say.</summary>
        internal static bool Stay(Entity enemy, StunEffect stars) =>
            Has(enemy.fsm?.currentState) && enemy.fsm!.currentState is Entity.HurtState hurt && StunShows.GoWithTheClock(ReferenceEquals(EnemyStateSync.StarsOf(hurt), stars), EnemyStateSync.HasId(enemy));
    }
}
