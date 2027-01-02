using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Relics that do something for a moment after they were set off: more damage for a minute on a new floor, arcana without a rest for five seconds. Who
    // joins or comes back meanwhile puts the relics on anew, and there none of it ran: the mark at the relic was dark, and the own arcana rested.
    // What is told is how long it runs yet (StandingThings); the guest starts the relic's own routine, which also ends it.
    // tools/PatchCheck/Standing.cs keeps this list whole: every relic with such a clock is here or there with its reason.
    internal static class TimedRelics
    {
        // Relic, its clock, and what runs while it does. Some have two clocks in one routine. begunBefore: the routine only waits for a clock that somebody else has begun.
        private static readonly Dictionary<Type, Row> Rows = new[]
        {
            Of<CritAfterEvade>(relic => relic.durationStopwatch, relic => relic.StartCritBuff()),
            Of<DamageOnStageLoad>(relic => relic.dmgStopwatch, relic => relic.BuffDamage()),
            Of<DamageUpWhenHurt>(relic => relic.durationStopwatch, relic => relic.StartDamageBuff()),
            Of<DefenseUpOnTakeDamage>(relic => relic.durationStopwatch, relic => relic.StartArmorBuff()),
            Of<EvadeUpOnHurt>(relic => relic.durationStopwatch, relic => relic.StartEvadeBuff()),
            Of<FreeCooldownsAtLowHealth>(relic => relic.durationStopwatch, relic => relic.StartTimer()),
            Of<FreeDashChargesOnKillChance>(relic => relic.durationStopwatch, relic => relic.BoostDashCharges()),
            Of<MoveSpeedUpPerCD>(relic => relic.durationStopwatch, relic => relic.BoostSpeed()),
            // How long they rest (16 and 30 s). A shield that was ready here and spent on the host sent up its pillars at the next blow, on this screen alone.
            Of<DestroyEnemyProjectilesOnHit>(relic => relic.cdStopwatch, relic => relic.StartCooldownTimer()),
            Of<InvulnerableOnMultiHurt>(relic => relic.durationStopwatch, relic => relic.StartTimers(), relic => relic.cdStopwatch),
            Of<OutOfCombatCrit>(relic => relic.cdStopwatch, relic => relic.StartCooldownTimer()),
            Of<ResetCooldownsOnHurt>(relic => relic.cdTimer, relic => relic.HandleCooldown(), begunBefore: true),
            Of<RootShield>(relic => relic.cooldownStopwatch, relic => relic.StartCooldownTimer()),
            Of<ShockShield>(relic => relic.cdStopwatch, relic => relic.StartCooldownTimer()),
            Of<StunShield>(relic => relic.cdStopwatch, relic => relic.StartCooldownTimer()),
        }.ToDictionary(row => row.Relic);

        private sealed class Row
        {
            internal Type Relic = null!;
            internal Func<Item, ChaosQuickStopwatch> Clock = null!;
            internal Func<Item, ChaosQuickStopwatch>? Second; // null for most
            internal Func<Item, IEnumerator> Runs = null!;
            internal bool BegunBefore;
        }

        private static Row Of<T>(Func<T, ChaosQuickStopwatch> clock, Func<T, IEnumerator> runs, Func<T, ChaosQuickStopwatch>? second = null, bool begunBefore = false) where T : Item => new Row
        {
            Relic = typeof(T), Clock = relic => clock((T)relic), Runs = relic => runs((T)relic), BegunBefore = begunBefore,
            Second = second == null ? null : relic => second((T)relic)
        };

        private static float Left(Func<Item, ChaosQuickStopwatch>? clock, Item relic) =>
            clock?.Invoke(relic) is ChaosQuickStopwatch runs && runs.IsRunning ? Math.Max(0f, ChaosStopwatch.GetRemainingTime(runs.ID)) : 0f;

        /// <summary>What works for this wizard right now, or rests, and for how long yet.</summary>
        internal static IEnumerable<StandingThingsMessage.Relic> Of(Player wizard)
        {
            foreach (var relic in wizard.inventory.itemDict.Values)
            {
                if (relic == null || !Rows.TryGetValue(relic.GetType(), out var row)) continue;
                var told = new StandingThingsMessage.Relic { Wizard = (byte)wizard.playerID, Id = relic.ID, Left = Left(row.Clock, relic), Second = Left(row.Second, relic) };
                if (told.Left > 0f || told.Second > 0f) yield return told;
            }
        }

        /// <summary>Guest: false if it runs here already, or the relic is not worn.</summary>
        internal static bool GoOn(Player wizard, StandingThingsMessage.Relic told)
        {
            Item? relic = wizard.inventory?.GetItem(told.Id);
            if (relic == null || !wizard.isActiveAndEnabled || !Rows.TryGetValue(relic.GetType(), out var row)
                || Left(row.Clock, relic) > 0f || Left(row.Second, relic) > 0f) return false;
            if (row.BegunBefore) Set(row.Clock, relic, told.Left);
            wizard.StartCoroutine(row.Runs(relic)); // begins its clocks at once
            Set(row.Clock, relic, told.Left);
            Set(row.Second, relic, told.Second);
            return true;
        }

        // How long it rests: for one with two clocks the second.
        private static ChaosQuickStopwatch RestOf(Item relic) => Rows[relic.GetType()] is var row && row.Second != null ? row.Second(relic) : Rows[relic.GetType()].Clock(relic);

        /// <summary>For the relics of SetOffRelics: a blow does not set it off now.</summary>
        internal static bool Rests(Item relic) => RestOf(relic).IsRunning;

        internal static float RestLeft(Item relic) => Left(RestOf, relic);

        /// <summary>It rests from now on, for the whole of its time.</summary>
        internal static void RestAnew(Item relic)
        {
            var clock = RestOf(relic);
            if (clock.IsRunning) clock.IsRunning = true; // as the game does: it begins anew
            else BeginRest(relic);
        }

        /// <summary>It rests for so long yet, 0 = it is ready. One that is ready here is left as it is.</summary>
        internal static void RestFor(Item relic, float sec)
        {
            if (sec > 0f && Rests(relic)) Set(RestOf, relic, sec);
            else if (sec <= 0f) EndRest(relic);
        }

        internal static void EndRest(Item relic)
        {
            var row = Rows[relic.GetType()];
            Set(row.Clock, relic, 0f);
            Set(row.Second, relic, 0f);
        }

        internal static void BeginRest(Item relic)
        {
            var row = Rows[relic.GetType()];
            if (relic.parentEntity == null || !relic.parentEntity.isActiveAndEnabled) return;
            if (row.BegunBefore) row.Clock(relic).IsRunning = true;
            relic.parentEntity.StartCoroutine(row.Runs(relic)); // begins its clocks at once
        }

#if DEBUG
        internal static ChaosQuickStopwatch RestClock(Item relic) => RestOf(relic);
#endif

        private static void Set(Func<Item, ChaosQuickStopwatch>? clock, Item relic, float sec)
        {
            if (!(clock?.Invoke(relic) is ChaosQuickStopwatch it)) return;
            if (it.IsRunning != sec > 0f) it.IsRunning = sec > 0f;
            if (sec > 0f) ChaosStopwatch.Refresh(it.ID, sec);
        }
    }
}
