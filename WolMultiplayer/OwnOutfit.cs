using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game has one object per outfit, because it lets only one wizard wear each. In a session two may choose the
    // same one. Most outfits only add fixed values, but the one that grows with defeated enemies keeps its level and its
    // wearer in that object: a second wizard who put it on took the first one's level, and then only the last one grew,
    // by the enemies of both. So every wizard wears a copy of its own.
    // What three robes do hangs on the save (OutfitPowers), and a couch has only one. Another player's wizard gets what its player says, not what this save would give it:
    // a host with few robes took the health and damage of "Hope" from a guest who had earned them, and saw "Hope" where a guest wore the robe behind the last boss.
    [ModFeature]
    internal static class OwnOutfit
    {
        private static readonly AccessTools.FieldRef<Outfit, List<NumVarStatMod>> LevelMods =
            AccessTools.FieldRefAccess<Outfit, List<NumVarStatMod>>("lvlModList");

        private sealed class Worn
        {
            public Player? Wizard;
            public string Id = "";
            public Outfit? Copy;
        }

        private static readonly Worn[] _worn = NewWorn();

        private static Worn[] NewWorn()
        {
            var all = new Worn[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new Worn();
            return all;
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            foreach (var worn in _worn)
                if (worn.Wizard == null)
                {
                    worn.Wizard = null; // Unity's null: a wizard that is gone
                    worn.Copy = null;
                }
        }

        private static void Patch(Harmony h)
        {
            var own = new HarmonyMethod(typeof(OwnOutfit), nameof(UseCopy));
            h.Patch(AccessTools.Method(typeof(Player), "EquipOutfit"), transpiler: own);
            h.Patch(AccessTools.Method(typeof(Player), "EquipOutfit"), prefix: new HarmonyMethod(typeof(OwnOutfit), nameof(EquipPrefix)));
            h.Patch(AccessTools.Method(typeof(Player), "EquipOutfit"), transpiler: new HarmonyMethod(typeof(OwnOutfit), nameof(KnowAll)));
            h.Patch(AccessTools.Method(typeof(Outfit), "HandleNOutfit"), prefix: new HarmonyMethod(typeof(OwnOutfit), nameof(BorrowPrefix)));
            h.Patch(AccessTools.Method(typeof(TailorNpc), "UpgradePlayerOutfit"), transpiler: own);
            h.Patch(AccessTools.Method(typeof(OutfitMerchantNpc), "HandleConditionalInteraction"), transpiler: own);
        }

        private static IEnumerable<CodeInstruction> UseCopy(IEnumerable<CodeInstruction> code)
        {
            var shared = AccessTools.Method(typeof(Outfit), "GetAvailableOutfit");
            foreach (var instruction in code)
            {
                if (instruction.Calls(shared))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    instruction.operand = AccessTools.Method(typeof(OwnOutfit), nameof(Of));
                }
                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> KnowAll(IEnumerable<CodeInstruction> code)
        {
            var exists = AccessTools.Method(typeof(Outfit), "OutfitExists");
            foreach (var instruction in code)
            {
                if (instruction.Calls(exists)) instruction.operand = AccessTools.Method(typeof(OwnOutfit), nameof(Exists));
                yield return instruction;
            }
        }

        // The same robe again, and the own save has unlocked its powers since it was put on: the old copy would stay.
        private static void EquipPrefix(Player __instance, string __0)
        {
            Worn worn = _worn[__instance.playerID];
            if (SessionLoadout.IsOthers(__instance) || __0 != __instance.outfitID || worn.Wizard != __instance || worn.Id != __0 || worn.Copy == null) return;
            Outfit now = Outfit.GetAvailableOutfit(__0);
            if (now == null || Same(worn.Copy, now)) return;
            __instance.equippedOutfit.SetEquipStatus(__instance, false);
            _worn[__instance.playerID] = new Worn();
        }

        private static bool Exists(string id) => Outfit.OutfitExists(id) || (SessionLoadout.RemoteEquipScope && id == Outfit.normalID);

        // The robe behind the last boss takes over what its wizard wears. The game keeps that once, for the own save: another wizard's stays out of it, and out of the wardrobe.
        private static bool BorrowPrefix() => !SessionLoadout.RemoteEquipScope;

        // The game asks for the outfit that is taken off, then for the new one, each more than once.
        private static Outfit? Of(string id, object wizardOrNpc)
        {
            Player wizard = wizardOrNpc as Player ?? ((Npc)wizardOrNpc).player;
            Worn worn = _worn[wizard.playerID];
            if (worn.Wizard == wizard && worn.Id == id) return worn.Copy;
            Outfit? shared = SessionLoadout.IsOthers(wizard) ? OfOthers(id, PlayerConfigSync.PowersOf(wizard.playerID)) : Outfit.GetAvailableOutfit(id);
            // Without a session as in the game. What was put on in one is still taken off above.
            if (!NetManager.SessionActive) return shared;
            // Put on before this patch, which comes with the first connection.
            if (shared == null || wizard.equippedOutfit == shared) return shared;
            worn.Wizard = wizard;
            worn.Id = id;
            worn.Copy = new Outfit(shared) { useLeveling = shared.useLeveling }; // the game's copy leaves that out
            return worn.Copy;
        }

        // By name, not by what this save has. The powers were checked when they came.
        private static Outfit? OfOthers(string id, string powers)
        {
            bool borrows = id == Outfit.normalID;
            Outfit? from = powers.Length > 0 && (borrows || powers == id + OutfitPowers.Strong) ? WithPowers(powers) : null;
            if (!borrows) return from ?? Outfit.OutfitList.FirstOrDefault(robe => robe.outfitID == id);
            var mods = from == null ? new List<OutfitModStat>() : from.modList.Select(mod => new OutfitModStat(mod)).ToList();
            return new Outfit(id, Outfit.normalOutfit.outfitColorIndex, mods, true, from != null && from.useLeveling);
        }

        private static Outfit? WithPowers(string powers) =>
            powers == OutfitPowers.Hope + OutfitPowers.Strong ? Outfit.enhancedHope
            : powers == OutfitPowers.Patience + OutfitPowers.Strong ? Outfit.enhancedPatience
            : Outfit.OutfitList.FirstOrDefault(robe => robe.outfitID == powers);

        internal static string Checked(string outfit, string powers) =>
            OutfitPowers.Checked(outfit, powers, Outfit.normalID, id => Outfit.OutfitList.Any(robe => robe.outfitID == id));

        /// <summary>Whose powers its outfit has on this screen (OutfitPowers), without the work of tailor and merchant.</summary>
        internal static string PowersOf(Player wizard)
        {
            string id = wizard.outfitID;
            bool borrows = id == Outfit.normalID;
            if (!borrows && !OutfitPowers.GrowsWithUnlocks(id)) return "";
            Worn worn = _worn[wizard.playerID];
            bool worked = OutfitUpgrade.On(wizard) || OutfitAlteration.On(wizard);
            Outfit? robe = worn.Wizard == wizard && worn.Id == id && worn.Copy != null ? worn.Copy : worked ? Outfit.GetAvailableOutfit(id) : wizard.equippedOutfit;
            if (robe == null) return "";
            if (!borrows) return Same(robe, Outfit.enhancedHope) || Same(robe, Outfit.enhancedPatience) ? id + OutfitPowers.Strong : "";
            if (Same(robe, Outfit.enhancedHope)) return OutfitPowers.Hope + OutfitPowers.Strong;
            if (Same(robe, Outfit.enhancedPatience)) return OutfitPowers.Patience + OutfitPowers.Strong;
            return Outfit.OutfitList.FirstOrDefault(other => !OutfitPowers.GrowsWithUnlocks(other.outfitID) && Same(robe, other))?.outfitID ?? "";
        }

        // One that grows has other numbers as soon as it is worn.
        private static bool Same(Outfit a, Outfit b) => a.useLeveling == b.useLeveling && a.modList.Count == b.modList.Count
            && Enumerable.Range(0, a.modList.Count).All(i => Same(a.modList[i], b.modList[i], a.useLeveling));

        private static bool Same(OutfitModStat a, OutfitModStat b, bool grows) => a.modType == b.modType && (grows || a.addModifier.modValue == b.addModifier.modValue
            && a.multiModifier.modValue == b.multiModifier.modValue && a.overrideModifier.modValue == b.overrideModifier.modValue);

        /// <summary>The same outfit with the powers that its player says it has now.</summary>
        internal static void PutOnAnew(Player wizard)
        {
            wizard.equippedOutfit.SetEquipStatus(wizard, false); // with the work of tailor and merchant, which goes on again after it
            _worn[wizard.playerID] = new Worn();
            wizard.EquipOutfit(wizard.outfitID);
        }

        /// <summary>How far the outfit has grown, null if it is one that does not.</summary>
        internal static float? LevelOf(Player wizard)
        {
            Outfit worn = wizard.equippedOutfit;
            if (worn == null || !worn.useLeveling || LevelMods(worn).Count == 0) return null;
            return LevelMods(worn)[0].modValue; // the same in all of them
        }

        // As Outfit.OnEnemyDefeat does it.
        internal static void SetLevel(Player wizard, float level)
        {
            if (LevelOf(wizard) == null) return;
            foreach (NumVarStatMod mod in LevelMods(wizard.equippedOutfit)) mod.modValue = level;
            wizard.equippedOutfit.SetMods(true, false);
        }
    }
}
