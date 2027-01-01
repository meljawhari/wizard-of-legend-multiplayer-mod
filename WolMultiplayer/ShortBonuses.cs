using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some relics give a bonus for a few seconds, and only the end of that time takes it back. A wizard that gives the relic away
    // before then keeps the bonus for good: the relic no longer knows whose it was. That is the original game's own fault, but online
    // the bonus runs out on each screen at another moment, and so it stayed on one and not on the other. relics-14 of 2026-12-27:
    // the bonus of MoveSpeedUpPerCD was over on the guest 0.1 s before the relic went, and on the host it was not. From then on the host's
    // copy of that wizard was faster than the wizard on its own screen, for the rest of the run.
    // Now the bonus goes with the relic, as it does with the game's own EvadeUpOnHurt. Without a session nothing changes.
    // Not here: relics that give the bonus to one cast (they remember which), and those that take everything back when they go.
    // What ends the bonus after its seconds still runs then, and for CritAfterEvade and DamageOnStageLoad it asks for the numbers of a wizard that
    // is no longer known: an exception of the original game (relics-8 2026-12-28_20-29-11, on both screens). There is nothing left to take back, so it does nothing.
    // EmpowerBasicItem is none of a few seconds, but it stayed in the same way: as it goes, the game takes its critical chance from the
    // basic arcana and gives it back in the same call. It goes too, so that the rule is the same for every relic.
    [ModFeature]
    internal static class ShortBonuses
    {
        internal static readonly System.Type[] Relics =
        {
            typeof(MoveSpeedUpPerCD), typeof(DefenseUpOnTakeDamage), typeof(CritAfterEvade), typeof(DamageOnStageLoad), typeof(FreeDashChargesOnKillChance),
        };

        internal static readonly System.Type[] EndsLater = { typeof(CritAfterEvade), typeof(DamageOnStageLoad) };

        private static readonly AccessTools.FieldRef<DamageOnStageLoad, ChaosQuickStopwatch> Loaded =
            AccessTools.FieldRefAccess<DamageOnStageLoad, ChaosQuickStopwatch>("dmgStopwatch");
        private static readonly AccessTools.FieldRef<FreeDashChargesOnKillChance, ChaosQuickStopwatch> Dashes =
            AccessTools.FieldRefAccess<FreeDashChargesOnKillChance, ChaosQuickStopwatch>("durationStopwatch");

        private static void Patch(Harmony h)
        {
            var leaves = new HarmonyMethod(typeof(ShortBonuses), nameof(Leaves));
            foreach (var relic in Relics)
                // The dashes have theirs from ModWithKills, which other relics share.
                h.Patch(relic == typeof(FreeDashChargesOnKillChance) ? AccessTools.DeclaredMethod(typeof(ModWithKills), "Deactivate")
                    : AccessTools.DeclaredMethod(relic, "Deactivate"), prefix: leaves);
            foreach (var relic in EndsLater)
                h.Patch(AccessTools.DeclaredMethod(relic, "SetModStatus"), prefix: new HarmonyMethod(typeof(ShortBonuses), nameof(HasItsWizard)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EmpowerBasicItem), "Deactivate"), postfix: new HarmonyMethod(typeof(ShortBonuses), nameof(TakesItsCritical)));
        }

        private static void TakesItsCritical(Player.SkillState? ___prevBasic)
        {
            if (NetManager.SessionActive) ___prevBasic?.skillData.RemoveMod(StatData.critChStr, EmpowerBasicItem.staticID);
        }

        private static bool HasItsWizard(Item __instance) => __instance.parentEntity != null || !NetManager.SessionActive;

        // Before the game forgets the wizard.
        private static void Leaves(Item __instance)
        {
            if (!NetManager.SessionActive || __instance.parentEntity == null) return;
            switch (__instance)
            {
                case MoveSpeedUpPerCD _: End(__instance, "ApplyMods", false); break;
                case DefenseUpOnTakeDamage _: End(__instance, "ApplyMod", false); break;
                case CritAfterEvade _: End(__instance, "SetModStatus", false); break;
                // These two do more than take the bonus back: only while it runs. The relic's lasting penalty is left to the game.
                case DamageOnStageLoad load: if (Loaded(load).IsRunning) End(load, "SetModStatus", false, false); break;
                case FreeDashChargesOnKillChance dashes: if (Dashes(dashes).IsRunning) End(dashes, "ModifyDashSkills", false); break;
            }
        }

        private static void End(Item relic, string method, params object[] with) =>
            AccessTools.DeclaredMethod(relic.GetType(), method).Invoke(relic, with);
    }
}
