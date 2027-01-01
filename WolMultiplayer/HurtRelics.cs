using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Relics that a blow sets off, and that then rest for a while. Guests show each blow again through the game's own code, so that every screen asked its own clock.
    // The time between two blows differs by up to 50 ms between the screens in 99 of 100 cases and by up to 0.24 s at the most: a blow at the end of a rest set the relic off on one
    // screen only. DestroyEnemyProjectilesOnHit never went off on a guest at all: it asks which shot struck, and a blow that is shown again has none.
    // FreeCooldownsAtLowHealth (all arcana ready at once, and free for five seconds) goes off when a blow leaves little health, and a guest took that blow off twice for a moment: in 60 to
    // 80 of 100 blows on wizards the host's health is there before the blow is shown (runs of 2026-12-30). With 200 left after a blow of 100 it went off there as if 100 were left.
    // BurstOnDotItem bursts as something begins to burn its wizard, at most every three seconds.
    // Now the host says with each blow which of them it set off (WizardHit.SetOff), and on a guest exactly those go off, whatever their clocks say.
    // Other relics that ask a clock at a blow need nothing: DamageUpWhenHurt, RetributionHeal and BuffOnTakeNoDamage begin anew either way, RelicChance has the dice, LastGuard the guard.
    [ModFeature]
    internal static class HurtRelics
    {
        private static readonly AccessTools.FieldRef<DestroyEnemyProjectilesOnHit, List<Projectile>> Shots =
            AccessTools.FieldRefAccess<DestroyEnemyProjectilesOnHit, List<Projectile>>("enemyProjectiles");
        private static readonly AccessTools.FieldRef<InvulnerableOnMultiHurt, int> Blows = AccessTools.FieldRefAccess<InvulnerableOnMultiHurt, int>("hurtCounter");
        private static readonly AccessTools.FieldRef<InvulnerableOnMultiHurt, int> BlowsNeeded = AccessTools.FieldRefAccess<InvulnerableOnMultiHurt, int>("activateHurtCount");
        private static readonly AccessTools.FieldRef<InvulnerableOnMultiHurt, ChaosQuickStopwatch> BlowsCount =
            AccessTools.FieldRefAccess<InvulnerableOnMultiHurt, ChaosQuickStopwatch>("hurtStopwatch");

        private static readonly AccessTools.FieldRef<FreeCooldownsAtLowHealth, float> Little = AccessTools.FieldRefAccess<FreeCooldownsAtLowHealth, float>("healthThreshold");
        private static readonly AccessTools.FieldRef<FreeCooldownsAtLowHealth, bool> Struck = AccessTools.FieldRefAccess<FreeCooldownsAtLowHealth, bool>("damageTakenOnFrame");
        private static readonly AccessTools.FieldRef<BurstOnDotItem, ChaosQuickStopwatch> BurstRests = AccessTools.FieldRefAccess<BurstOnDotItem, ChaosQuickStopwatch>("cdStopwatch");
        private static readonly FieldInfo FreeRests = AccessTools.Field(typeof(FreeCooldownsAtLowHealth), "idCDDict"); // the game's own: a clock for each wizard
        private static readonly int[] _health = new int[NetManager.MaxSlots]; // guest: what each wizard had at the last change, for that relic
        private const float Always = 2f; // of the whole health

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(FreeCooldownsAtLowHealth), "OnHealthChange"),
                prefix: new HarmonyMethod(typeof(HurtRelics), nameof(FreeAsOnHost)), postfix: new HarmonyMethod(typeof(HurtRelics), nameof(FreeHasGone)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FreeCooldownsAtLowHealth), "OnTakeDamage"), postfix: new HarmonyMethod(typeof(HurtRelics), nameof(NoteHealth)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BurstOnDotItem), "OnDotApply"),
                prefix: new HarmonyMethod(typeof(HurtRelics), nameof(BurstsAsOnHost)), postfix: new HarmonyMethod(typeof(HurtRelics), nameof(HasBurst)));
            foreach (string name in SetOffRelics.Names)
            {
                if (name == nameof(FreeCooldownsAtLowHealth) || name == nameof(BurstOnDotItem)) continue;
                var kind = typeof(Item).Assembly.GetType(name, true);
                h.Patch(AccessTools.DeclaredMethod(kind, "OnTakeDamageActual") ?? throw new MissingMethodException(name, "OnTakeDamageActual"),
                    prefix: new HarmonyMethod(typeof(HurtRelics), nameof(AsOnHost)), postfix: new HarmonyMethod(typeof(HurtRelics), nameof(NoteSetOff)));
            }
        }

        private static void OnSessionEnd() => Array.Clear(_health, 0, _health.Length);
        private static void OnPlaceFreed(int slot) => _health[slot] = 0; // as for one that is new in the session

        /// <summary>For the relics of SetOffRelics: a blow does not set it off now.</summary>
        internal static bool Rests(Item relic) => relic switch
        {
            FreeCooldownsAtLowHealth free => free.parentPlayer != null && RestsOfFree().TryGetValue(free.parentPlayer.playerID, out int clock) && !ChaosStopwatch.Check(clock),
            BurstOnDotItem bursts => BurstRests(bursts).IsRunning,
            _ => TimedRelics.Rests(relic)
        };

        internal static void EndRest(Item relic)
        {
            if (relic is BurstOnDotItem bursts) BurstRests(bursts).IsRunning = false;
            else TimedRelics.EndRest(relic);
            if (relic is FreeCooldownsAtLowHealth free && free.parentPlayer != null) RestsOfFree()[free.parentPlayer.playerID] = -1; // as the game has it at first
        }

#if DEBUG
        internal static void BeginRest(Item relic)
        {
            if (relic is FreeCooldownsAtLowHealth free)
            {
                // The game's own timer would make all arcana free for five seconds as well, on this screen alone. So it rests as after those (hurt-relics 2026-12-30_14-09-53, 81.2 s).
                EndRest(free);
                RestsOfFree()[free.parentPlayer.playerID] = ChaosStopwatch.Begin(WholeRest(free), false, 0f, 0, 0);
            }
            else if (relic is BurstOnDotItem bursts) BurstRests(bursts).IsRunning = true;
            else TimedRelics.BeginRest(relic);
        }

        private static int ClockOf(Item relic) => relic switch
        {
            FreeCooldownsAtLowHealth free => RestsOfFree()[free.parentPlayer.playerID],
            BurstOnDotItem bursts => BurstRests(bursts).ID,
            _ => TimedRelics.RestClock(relic).ID
        };

        /// <summary>How long it rests as a whole.</summary>
        internal static float WholeRest(Item relic) =>
            relic is FreeCooldownsAtLowHealth ? (float)AccessTools.Field(typeof(FreeCooldownsAtLowHealth), "cdTime").GetValue(null) : relic is BurstOnDotItem bursts ? BurstRests(bursts).Delay : TimedRelics.RestClock(relic).Delay;

        /// <summary>When its rest is over, in the game's time; 0: it does not rest.</summary>
        internal static float RestEnds(Item relic) => Rests(relic) ? UnityEngine.Time.time + ChaosStopwatch.GetRemainingTime(ClockOf(relic)) : 0f;

        /// <summary>
        /// Before a test takes health from a wizard without a blow. The last blow may have met a shield; then FreeCooldownsAtLowHealth still waits for a change of the health, takes the test's for
        /// that and goes off on the host alone (playthrough-earth 2026-12-30_17-08-13, 609.3 s: 26 s after such a blow, 24 rows).
        /// </summary>
        internal static void ForgetBlow(Player wizard)
        {
            if (wizard.inventory.GetItem(FreeCooldownsAtLowHealth.staticID) is FreeCooldownsAtLowHealth free) Struck(free) = false;
        }

        internal static void ShortenRest(Item relic, float part) => ChaosStopwatch.Refresh(ClockOf(relic), part * WholeRest(relic));
#endif

        private static Dictionary<int, int> RestsOfFree() => (Dictionary<int, int>)FreeRests.GetValue(null);

        private static bool OfSession => NetManager.IsConnected && !NetManager.IsHost;

        // The relic waits for the next change of the health after a blow. One that a shield or a guard took changes none on the host, but here the health is set back to what it was with
        // every blow that is shown (WizardHitSync.Show): with little health left the relic went off for that. Noted here, it is no change.
        private static void NoteHealth(FreeCooldownsAtLowHealth __instance)
        {
            var wizard = __instance.parentPlayer;
            if (OfSession && wizard != null) _health[wizard.playerID] = wizard.health.CurrentHealthValue;
        }

        // __state: it rested before.
        private static bool FreeAsOnHost(FreeCooldownsAtLowHealth __instance, out bool __state)
        {
            __state = Rests(__instance);
            var wizard = __instance.parentPlayer;
            if (!OfSession || wizard == null) return true;
            int health = wizard.health.CurrentHealthValue, before = _health[wizard.playerID];
            _health[wizard.playerID] = health;
            if (!WizardHitSync.IsShown(wizard, out byte setOff)) return health > before; // less health comes with a blow, which is shown yet
            if (!SetOffRelics.Has(setOff, BitOf(__instance)))
            {
                Struck(__instance) = false; // this blow reached the health, so the game is done with it
                return false;
            }
            if (__state) EndRest(__instance);
            Struck(__instance) = true;
            Little(__instance) = Always;
            return true;
        }

        private static void FreeHasGone(FreeCooldownsAtLowHealth __instance, bool __state)
        {
            Little(__instance) = PlayerStatusBar.healthBlinkThreshold; // as the relic is made
            Note(__instance, __state);
        }

        private static bool BurstsAsOnHost(BurstOnDotItem __instance, out bool __state)
        {
            __state = Rests(__instance);
            if (!OfSession || !WizardHitSync.IsShown(__instance.parentEntity, out byte setOff)) return true;
            if (!SetOffRelics.Has(setOff, BitOf(__instance))) return false;
            if (__state) EndRest(__instance);
            return true;
        }

        private static void HasBurst(BurstOnDotItem __instance, bool __state) => Note(__instance, __state);

        private static byte BitOf(Item relic) => SetOffRelics.BitOf(relic.GetType().Name);

        // __state: it rested before the blow.
        private static bool AsOnHost(Item __instance, AttackInfo __0, out bool __state)
        {
            __state = TimedRelics.Rests(__instance);
            if (!NetManager.IsConnected || NetManager.IsHost || !WizardHitSync.IsShown(__instance.parentEntity, out byte setOff)) return true;
            if (!SetOffRelics.Has(setOff, BitOf(__instance))) return false;
            if (__state)
            {
                TimedRelics.EndRest(__instance);
                ThrottledLog.Info("relic-rest", $"[Relic] {__instance.ID} rested here still and went off on the host; it does here too");
            }
            if (__instance is InvulnerableOnMultiHurt counts) // this blow is the last that it needs
            {
                Blows(counts) = BlowsNeeded(counts) - 1;
                BlowsCount(counts).IsRunning = true;
            }
            if (__instance is DestroyEnemyProjectilesOnHit)
            {
                // The game wants to know a shot that struck, and asks no more of it than that there is one.
                var shot = Shots((DestroyEnemyProjectilesOnHit)__instance).Find(one => one != null && one.gameObject.activeInHierarchy);
                if (shot == null)
                {
                    TimedRelics.BeginRest(__instance); // no shot flies here
                    return false;
                }
                __0.gameObject = shot.gameObject;
            }
            return true;
        }

        private static void NoteSetOff(Item __instance, bool __state) => Note(__instance, __state);

        private static void Note(Item relic, bool restedBefore)
        {
            if (!restedBefore && NetManager.IsConnected && NetManager.IsHost && Rests(relic)) WizardHitSync.NoteSetOff(relic.parentEntity as Player, BitOf(relic));
        }
    }
}
