using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The tailor makes an outfit stronger until its wizard changes clothes. The dialogue runs on the screen of the
    // player who talks. That the outfit is upgraded travels in PlayerConfig, so that every screen has the same wizard;
    // the price is paid on the host (FloorLootSync), because purse and health are the host's.
    [ModFeature]
    internal static class OutfitUpgrade
    {
        private static readonly FieldInfo Served = AccessTools.Field(typeof(TailorNpc), "playerBuffed");
        private static readonly FieldInfo LevelLimit = AccessTools.Field(typeof(Outfit), "levelModStat");
        private static readonly MethodInfo UpgradeOutfit = AccessTools.Method(typeof(TailorNpc), "UpgradePlayerOutfit");
        private static readonly Player?[] _upgraded = new Player[NetManager.MaxSlots]; // by slot, the wizard it was done for

        internal static readonly int GoldCost = (int)AccessTools.Field(typeof(TailorNpc), "goldCost").GetValue(null);
        internal static readonly int HealthCost = (int)AccessTools.Field(typeof(TailorNpc), "healthCost").GetValue(null);

        private static void Patch(Harmony h)
        {
            h.Patch(UpgradeOutfit,
                prefix: new HarmonyMethod(typeof(OutfitUpgrade), nameof(UpgradePrefix)),
                postfix: new HarmonyMethod(typeof(OutfitUpgrade), nameof(UpgradePostfix)));
            h.Patch(AccessTools.Method(typeof(TailorNpc), "HandleUpgradeOutfit"),
                prefix: new HarmonyMethod(typeof(OutfitUpgrade), nameof(TradePrefix)),
                postfix: new HarmonyMethod(typeof(OutfitUpgrade), nameof(TradePostfix)));
            h.Patch(AccessTools.Method(typeof(Player), "EquipOutfit"),
                postfix: new HarmonyMethod(typeof(OutfitUpgrade), nameof(EquipPostfix)));
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _upgraded.Length; slot++)
                if (_upgraded[slot] == null) _upgraded[slot] = null; // Unity's null: a wizard that is gone
        }

        internal static bool On(Player wizard) => _upgraded[wizard.playerID] == wizard;

        /// <summary>The wizard of another player gets the outfit it is wearing with or without the upgrade.</summary>
        internal static void Set(Player wizard, bool upgraded)
        {
            if (On(wizard) == upgraded) return;
            if (upgraded)
            {
                Upgrade(wizard);
                RunChoiceSync.SparkleBeside(Object.FindObjectOfType<TailorNpc>(), wizard, 15);
            }
            else TakeBack(wizard);
        }

        // The game never does this. Putting the same outfit on again leaves what only the better one had: "Hope" gets health,
        // speed, damage and critical hits from the tailor, and all of that stayed.
        private static void TakeBack(Player wizard)
        {
            Outfit better = wizard.equippedOutfit;
            if (better.useLeveling)
            {
                // It only grows further with the tailor's work. Put on again, it would have to grow anew.
                ((SyncedNumVarStat)LevelLimit.GetValue(better)).RemoveMod("TailorNPC");
                NotUpgraded(wizard);
            }
            else
            {
                better.SetEquipStatus(wizard, false);
                wizard.EquipOutfit(wizard.outfitID);
            }
            if (RunData.prdDict.TryGetValue(wizard.playerID, out var run) && run != null) run.outFitEnhanced = false;
            Plugin.Log.LogInfo($"[Tailor] The outfit of P{wizard.playerID} is as it was before");
        }

        // By the game's own code, which wants a tailor who talks to the wizard. This one is never awake.
        internal static void Upgrade(Player wizard)
        {
            var stage = new GameObject("OutfitUpgrade");
            stage.SetActive(false);
            try
            {
                var tailor = stage.AddComponent<TailorNpc>();
                tailor.player = wizard;
                SessionLoadout.WithAnyOutfit(wizard, () => UpgradeOutfit.Invoke(tailor, null));
            }
            finally { Object.Destroy(stage); }
        }

        // The game counts on an entry for the run, which somebody who joined later may not have.
        private static void UpgradePrefix(TailorNpc __instance)
        {
            Player wizard = __instance.player;
            if (!RunData.prdDict.ContainsKey(wizard.playerID)) RunData.prdDict[wizard.playerID] = new PlayerRunData(wizard);
        }

        private static void UpgradePostfix(TailorNpc __instance)
        {
            Player wizard = __instance.player;
            if (!wizard.outfitEnhanced) return; // the game did not find the outfit
            _upgraded[wizard.playerID] = wizard;
            SetServed(wizard, true);
            if (!NetManager.SessionActive) return;
            Plugin.Log.LogInfo($"[Tailor] The outfit of P{wizard.playerID} is upgraded");
            PlayerConfigSync.Hurry();
        }

        // The game's tailor learns of new clothes only on a screen that has had a tailor before.
        private static void EquipPostfix(Player __instance, bool __result)
        {
            if (__result) NotUpgraded(__instance);
        }

        private static void NotUpgraded(Player wizard)
        {
            _upgraded[wizard.playerID] = null;
            if (!NetManager.SessionActive) return; // the game's own way
            wizard.outfitEnhanced = false;
            SetServed(wizard, false);
        }

        private const int TooPoor = 5; // the line that the game has for it

        // The game looks at the purse one line before it takes the gold, and then does the work whether the purse has it or not. With one player at the
        // tailor that is the same. Here a friend can spend the gold in between, and the host's outfit was made stronger for nothing.
        private static bool TradePrefix(TailorNpc __instance, bool __0, out bool __state)
        {
            __state = !On(__instance.player);
            if (!NetManager.SessionActive || __0 || !__state || Player.goldWallet.balance >= GoldCost) return true;
            __instance.CurrentDialogIndex = TooPoor;
            Plugin.Log.LogInfo($"[Tailor] Somebody has spent the gold while P{__instance.player.playerID} talked: no upgrade");
            return false;
        }

        // A token goes by itself (RunRestore), and then there is nothing else to pay.
        private static void TradePostfix(TailorNpc __instance, bool __0, bool __state)
        {
            if (__state && !__0 && On(__instance.player)) FloorLootSync.PayTailor();
        }

        private static void SetServed(Player wizard, bool served) => ((bool[])Served.GetValue(null))[wizard.playerID] = served;
    }
}
