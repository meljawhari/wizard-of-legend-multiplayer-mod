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
        // Relic, its clock, and what runs while it does. "a+b": two clocks in one routine. "*": the routine only waits for a clock that somebody else has begun.
        private static readonly string[] Table =
        {
            "CritAfterEvade durationStopwatch StartCritBuff",
            "DamageOnStageLoad dmgStopwatch BuffDamage",
            "DamageUpWhenHurt durationStopwatch StartDamageBuff",
            "DefenseUpOnTakeDamage durationStopwatch StartArmorBuff",
            "EvadeUpOnHurt durationStopwatch StartEvadeBuff",
            "FreeCooldownsAtLowHealth durationStopwatch StartTimer",
            "FreeDashChargesOnKillChance durationStopwatch BoostDashCharges",
            "MoveSpeedUpPerCD durationStopwatch BoostSpeed",
            // How long they rest (16 and 30 s). A shield that was ready here and spent on the host sent up its pillars at the next blow, on this screen alone.
            "DestroyEnemyProjectilesOnHit cdStopwatch StartCooldownTimer",
            "InvulnerableOnMultiHurt durationStopwatch+cdStopwatch StartTimers",
            "OutOfCombatCrit cdStopwatch StartCooldownTimer",
            "ResetCooldownsOnHurt *cdTimer HandleCooldown",
            "RootShield cooldownStopwatch StartCooldownTimer",
            "ShockShield cdStopwatch StartCooldownTimer",
            "StunShield cdStopwatch StartCooldownTimer",
        };

        private sealed class Row
        {
            internal FieldInfo Clock = null!, Second = null!; // Second: null for most
            internal MethodInfo Runs = null!;
            internal bool BegunBefore;
        }

        private static readonly Dictionary<Type, Row> Rows = Table.Select(line => line.Split(' ')).ToDictionary(words => TypeOf(words[0]), Read);

        private static Type TypeOf(string name) => typeof(Item).Assembly.GetType(name, true);

        private static Row Read(string[] words)
        {
            string[] clocks = words[1].TrimStart('*').Split('+');
            return new Row
            {
                Clock = Field(words[0], clocks[0]),
                Second = clocks.Length > 1 ? Field(words[0], clocks[1]) : null!,
                Runs = AccessTools.DeclaredMethod(TypeOf(words[0]), words[2]) ?? throw new MissingMethodException(words[0], words[2]),
                BegunBefore = words[1][0] == '*'
            };
        }

        private static FieldInfo Field(string type, string name) => AccessTools.Field(TypeOf(type), name) ?? throw new MissingFieldException(type, name);

        private static float Left(FieldInfo? clock, Item relic) =>
            clock?.GetValue(relic) is ChaosQuickStopwatch runs && runs.IsRunning ? Math.Max(0f, ChaosStopwatch.GetRemainingTime(runs.ID)) : 0f;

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
            wizard.StartCoroutine((IEnumerator)row.Runs.Invoke(relic, null)); // begins its clocks at once
            Set(row.Clock, relic, told.Left);
            Set(row.Second, relic, told.Second);
            return true;
        }

        // How long it rests: for one with two clocks the second.
        private static FieldInfo RestOf(Item relic) => Rows[relic.GetType()] is var row && row.Second != null ? row.Second : Rows[relic.GetType()].Clock;

        /// <summary>For the relics of SetOffRelics: a blow does not set it off now.</summary>
        internal static bool Rests(Item relic) => ((ChaosQuickStopwatch)RestOf(relic).GetValue(relic)).IsRunning;

        internal static float RestLeft(Item relic) => Left(RestOf(relic), relic);

        /// <summary>It rests from now on, for the whole of its time.</summary>
        internal static void RestAnew(Item relic)
        {
            var clock = (ChaosQuickStopwatch)RestOf(relic).GetValue(relic);
            if (clock.IsRunning) clock.IsRunning = true; // as the game does: it begins anew
            else BeginRest(relic);
        }

        /// <summary>It rests for so long yet, 0 = it is ready. One that is ready here is left as it is.</summary>
        internal static void RestFor(Item relic, float sec)
        {
            if (sec > 0f && Rests(relic)) Set(RestOf(relic), relic, sec);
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
            if (row.BegunBefore) ((ChaosQuickStopwatch)row.Clock.GetValue(relic)).IsRunning = true;
            relic.parentEntity.StartCoroutine((IEnumerator)row.Runs.Invoke(relic, null)); // begins its clocks at once
        }

#if DEBUG
        internal static ChaosQuickStopwatch RestClock(Item relic) => (ChaosQuickStopwatch)RestOf(relic).GetValue(relic);
#endif

        private static void Set(FieldInfo? clock, Item relic, float sec)
        {
            if (!(clock?.GetValue(relic) is ChaosQuickStopwatch it)) return;
            if (it.IsRunning != sec > 0f) it.IsRunning = sec > 0f;
            if (sec > 0f) ChaosStopwatch.Refresh(it.ID, sec);
        }
    }
}
