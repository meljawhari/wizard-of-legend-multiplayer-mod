using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The outfit merchant in the hub alters an outfit for platinum: until its wizard changes clothes, it has the powers of
    // another one and keeps its look and name. The dialogue runs on the screen of the player who talks, and that player pays.
    // That the outfit is altered travels in PlayerConfig, like the tailor's work (OutfitUpgrade), so that every screen has
    // the same wizard. The tailor comes later in a run: whoever gets both, gets this first.
    [ModFeature]
    internal static class OutfitAlteration
    {
        private static readonly FieldInfo Altered = AccessTools.Field(typeof(OutfitMerchantNpc), "playerBuffed");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(OutfitMerchantNpc), "HandleConditionalInteraction"),
                prefix: new HarmonyMethod(typeof(OutfitAlteration), nameof(TalkPrefix)),
                postfix: new HarmonyMethod(typeof(OutfitAlteration), nameof(TalkPostfix)));
            // The game undoes it when the wizard changes clothes or is gone, but only on a screen that has had this merchant.
            var changed = Handler<Player.OutfitEquipEventHandler>("PlayerOutfitEquipEvent");
            var gone = Handler<Player.PlayerEventHandler>("PlayerDestroyEvent");
            Player.outfitEquipEventHandlers = (Player.OutfitEquipEventHandler)Delegate.Combine(Delegate.Remove(Player.outfitEquipEventHandlers, changed), changed);
            Player.playerDestroyEventHandlers = (Player.PlayerEventHandler)Delegate.Combine(Delegate.Remove(Player.playerDestroyEventHandlers, gone), gone);
        }

        private static T Handler<T>(string method) where T : Delegate =>
            (T)Delegate.CreateDelegate(typeof(T), AccessTools.Method(typeof(OutfitMerchantNpc), method));

        // The host charges a guest for it, also on the first floor, where the merchant is not any more.
        private static int _cost;
        internal static int Cost
        {
            get
            {
                var merchants = UnityEngine.Resources.FindObjectsOfTypeAll<OutfitMerchantNpc>();
                if (merchants.Length > 0) _cost = RunChoiceSync.CostOf(merchants[0]);
                return _cost;
            }
        }

        private static void OnSceneLoaded(string scene)
        {
            if (scene == "Hub") _ = Cost;
        }

        private static bool[] All => (bool[])Altered.GetValue(null);

        internal static bool On(Player wizard) => All[wizard.playerID];

        /// <summary>Host: a guest may say that it was done. On the first floor the news from the hub may still be on its way.</summary>
        internal static bool MerchantNear => SceneManager.GetActiveScene().name == "Hub" || GameController.prevLevelName == "Hub";

        internal static void Set(Player wizard, bool altered)
        {
            if (On(wizard) == altered) return;
            if (!altered)
            {
                wizard.EquipOutfit(wizard.outfitID);
                return;
            }
            // As the merchant does it.
            Outfit powers = Outfit.SavileOutfit;
            All[wizard.playerID] = true;
            powers.outfitColorIndex = wizard.outfitColorIndex;
            wizard.equippedOutfit.SetEquipStatus(wizard, false);
            powers.SetEquipStatus(wizard, true);
            wizard.equippedOutfit = powers;
            RunChoiceSync.SparkleBeside(UnityEngine.Object.FindObjectOfType<OutfitMerchantNpc>(), wizard, 13);
        }

        private static void TalkPrefix(OutfitMerchantNpc __instance, out bool __state) => __state = On(__instance.player);

        private static void TalkPostfix(OutfitMerchantNpc __instance, bool __state)
        {
            if (__state || !NetManager.SessionActive || !On(__instance.player)) return;
            Plugin.Log.LogInfo($"[Outfit] The outfit of P{__instance.player.playerID} is altered");
            BuyerPlatinum.PaidAhead(RunChoiceSync.CostOf(__instance));
            PlayerConfigSync.Hurry();
        }
    }
}
