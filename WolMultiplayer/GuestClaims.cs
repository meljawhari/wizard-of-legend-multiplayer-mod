using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host: what guests say about their own wizard is compared with what the host knows (LoadoutClaim), and a relic they
    // say they got must come from a doctor or be the cursed one the host has let them buy. All other pickups and
    // purchases of gold happen on the host.
    [ModFeature]
    internal static class GuestClaims
    {
        private static readonly LoadoutClaim[] _known = NewClaims();

        private static LoadoutClaim[] NewClaims()
        {
            var all = new LoadoutClaim[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new LoadoutClaim();
            return all;
        }

#if DEBUG
        /// <summary>For scenarios in which a guest gives itself arcana that nobody can find that way.</summary>
        internal static bool BelieveAll;

        internal static int StatCorrected, StatRelicsRefused;
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Player), "Start"), prefix: new HarmonyMethod(typeof(GuestClaims), nameof(StartPrefix)));
            h.Patch(AccessTools.Method(typeof(Player), "PickUpSkill"), postfix: new HarmonyMethod(typeof(GuestClaims), nameof(PickUpPostfix)));
        }

        private static bool InRun
        {
            get
            {
                string scene = SceneManager.GetActiveScene().name;
                return scene != "TitleScreen" && scene != "InitialLoad" && scene != "PlayerRoom" && scene != "Hub" && !Globals.IsPvPScene;
            }
        }

        // From PlayerConfigSync.Forget: somebody else may get the slot.
        internal static void Forget(int slot) => _known[slot] = new LoadoutClaim();

        // In a run the wizard of a guest is made anew only for the same guest, who keeps what it had.
        private static void StartPrefix(Player __instance)
        {
            if (!InRun) _known[__instance.playerID].NewWizard();
        }

        private static void PickUpPostfix(Player __instance, string __0, bool __1, bool __2) => _known[__instance.playerID].PickedUp(__0, __1, __2);

        /// <summary>The random build person has given this wizard another build: what it brings next counts as its loadout.</summary>
        internal static void NewBuild(int slot) => _known[slot] = _known[slot].NewBuild();

        internal static void TailorPaid(int slot)
        {
            _known[slot].TailorPaid();
            PlayerConfigSync.TailorPaid(slot);
        }

        /// <summary>The same PlayerConfig without what cannot be. Malformed data throws.</summary>
        internal static byte[] Correct(int slot, byte[] data)
        {
#if DEBUG
            if (BelieveAll) return data;
#endif
            Look(slot);
            var claim = PlayerConfig.Parse(data);
            if (claim.Relic == RandomSkillAfterUse.staticID) _known[slot].CarriesSwapRelic();
            bool upgraded = claim.OutfitUpgraded, altered = claim.OutfitAltered;
            string refused = _known[slot].Correct(claim, InRun, OutfitAlteration.MerchantNear);
            if (_known[slot].NewlyAltered) BuyerPlatinum.Charge(slot, OutfitAlteration.Cost);
            if (refused.Length == 0) return data;
            ThrottledLog.Info("claim", $"[Config] Slot {slot} cannot have:{ThrottledLog.Printable(refused, 200)}", burst: 5);
#if DEBUG
            StatCorrected++;
#endif
            // The guest's own screen still shows work on the outfit that was refused.
            var work = new OutfitRefused { Outfit = claim.Outfit, Upgrade = upgraded && !claim.OutfitUpgraded, Alteration = altered && !claim.OutfitAltered };
            if (work.Upgrade || work.Alteration) NetManager.SendToSlot(slot, MsgType.OutfitRefused, work.Write());
            if (work.Alteration) BuyerPlatinum.Settle(slot);
            return claim.Serialize();
        }

        // From PlayerConfigSync.Update, so that a relic which is lost again was seen.
        internal static void Look(int slot)
        {
            Player[] wizards = GameController.playerScripts;
            Player? wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard != null && wizard.inventory != null && wizard.inventory.ContainsItem(RandomSkillAfterUse.staticID))
                _known[slot].CarriesSwapRelic();
        }

        // -- Relics ---------------------------------------------------------------------------------

        internal static bool MayHaveRelic(int slot, string id)
        {
#if DEBUG
            if (BelieveAll) return true;
#endif
            if (!LootManager.completeItemDict.TryGetValue(id, out Item relic)) return false;
            // The arcana that a refused doctor has taken stays gone. No player gets there: the wizard stands at him, and he gives once.
            if (relic.isCursed ? CursedRelicSale.MayHaveBought(slot) : IsFromDoctor(id) && FloorLootSync.DoctorGives(slot)) return true;
            if (relic.isCursed) BuyerPlatinum.Settle(slot);
#if DEBUG
            StatRelicsRefused++;
#endif
            return false;
        }

        internal static bool IsFromDoctor(string id) =>
            ((List<string>)AccessTools.Field(typeof(DoctorNpc), "itemList").GetValue(null)).Contains(id);
    }
}
