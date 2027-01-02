using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Relics that work for everybody, such as more gold for all: the game takes the effect away when one of them is
    // put down, unless "both players" had it. With three or four wizards that meant all of them, so the effect was gone
    // although another wizard still carried the relic. The one who puts it down still counts at that moment, so what
    // the game means is: at least two. The friendship relic asks the same and is stronger when a friend carries it too.
    // The two relics that fill a shelf again when it has sold do so once for each wizard that carries one, at the same place: one press
    // then buys from both, and guests, who know a shelf by its place, see one of them. Here one shelf comes for one that has sold.
    [ModFeature]
    internal static class SharedRelics
    {
        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SharedRelics), name);
            h.Patch(AccessTools.Method(typeof(Inventory), nameof(Inventory.BothPlayersHaveItem)), prefix: Own(nameof(TwoHaveIt)));
            h.Patch(AccessTools.Method(typeof(BuffWithFriendship), nameof(BuffWithFriendship.OnInventoryChange)), prefix: Own(nameof(FriendsLeft)));
            h.Patch(AccessTools.Method(typeof(StoreRestock), nameof(StoreRestock.RestockItem)), prefix: Own(nameof(FillsOnce)));
            h.Patch(AccessTools.Method(typeof(HealRestock), nameof(HealRestock.OnBuyEvent)), prefix: Own(nameof(PotionOnce)));
        }

        private static int _filled; // the shelf that sold last and was filled again, by Unity's number

        private static void OnSessionEnd() => _filled = 0;

        private static bool FillsOnce(StoreItem __1)
        {
            // This relic itself fills the shelf that it is bought from.
            if (NetManager.SessionActive && __1 is ItemStoreItem relic && relic.ID == StoreRestock.staticID) return false;
            return IsFirst(__1);
        }

        private static bool PotionOnce(HealStoreItem __0) => IsFirst(__0);

        private static bool IsFirst(StoreItem sold)
        {
            if (!NetManager.SessionActive || sold == null) return true;
            int number = sold.GetInstanceID();
            if (number == _filled) return false;
            _filled = number;
            return true;
        }

        private static bool TwoHaveIt(string __0, ref bool __result)
        {
            if (!NetManager.SessionActive) return true;
            int having = 0;
            foreach (var wizard in GameController.activePlayers)
                if (wizard != null && wizard.inventory.ContainsItem(__0)) having++;
            __result = having > 1;
            return false;
        }

        // Somebody else puts it down (and still has it at this moment). The game takes it for granted that no friend is left.
        private static void FriendsLeft(BuffWithFriendship __instance, Item __0, ref bool __1)
        {
            if (!NetManager.SessionActive || __1 || __0 == null || __0 == __instance || __0.ID != __instance.ID) return;
            foreach (var wizard in GameController.activePlayers)
            {
                if (wizard == null || !wizard.inventory.ContainsItem(__0.ID)) continue;
                Item its = wizard.inventory.GetItem(__0.ID);
                if (its != __0 && its != __instance) __1 = true;
            }
        }
    }
}
