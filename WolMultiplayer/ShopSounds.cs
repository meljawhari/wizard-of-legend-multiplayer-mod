using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    internal enum ShopAnswer : byte { No = 0, Sold = 1, SoldWithoutAFace = 2 }

    // Purchases for gold run on the host only. What the shop says to them did too: the shopkeeper's words to the first
    // purchase of a floor, and the "no" (a sound, and the shopkeeper's face) to a wizard who cannot pay or carry it. A guest
    // who pressed the button with too little gold got no answer at all.
    // For platinum each player buys on the own screen, and only there the shopkeeper made a face. At one computer everybody sees it, so whoever
    // carries out a purchase tells the others what the shop said (Tell). A "no" of the people who change the run: RunChoiceSync.ShowRefusal.
    internal static class ShopSounds
    {
        private const float ShelfReach = 5f;
        internal const EmoteType No = (EmoteType)9; // as in StoreItem.Buy

        // Host: what the shopkeeper says to the purchase that runs now.
        private static bool _listens;
        private static string _words = "";

        internal static void Begins()
        {
            _listens = NetManager.IsHost;
            _words = "";
        }

        internal static string Ends()
        {
            _listens = false;
            string words = _words;
            _words = "";
#if DEBUG
            if (words != "") Said = words;
#endif
            return words;
        }

        /// <summary>Every sound without a place comes by here.</summary>
        internal static void Played(string name)
        {
            if (_listens && IsShopkeeper(name)) _words = name;
        }

        private static bool IsShopkeeper(string name) =>
            name != null && (name.StartsWith("Artisan", System.StringComparison.Ordinal) || name.StartsWith("Virtuoso", System.StringComparison.Ordinal)
                             || name.StartsWith("CursedMerchant", System.StringComparison.Ordinal));

        internal static void Say(string words, Player? buyer)
        {
            if (!IsShopkeeper(words)) return;
#if DEBUG
            Said = words;
#endif
            FriendSounds.Play(words, buyer);
        }

        /// <summary>The purchase ran here, so this screen has seen and heard the answer.</summary>
        internal static void Tell(ShopAnswer answer, Player buyer)
        {
            Count(answer);
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindShopAnswer, (byte)buyer.playerID, w => w.Write((byte)answer));
        }

        /// <summary>The purchase ran on another screen.</summary>
        internal static void Answer(ShopAnswer answer, Player? buyer)
        {
            if (buyer == null || answer > ShopAnswer.SoldWithoutAFace) return;
            Count(answer);
            FriendSounds.Play(answer == ShopAnswer.No ? "MenuError" : "MenuBuy", buyer);
            Npc? keeper = answer == ShopAnswer.SoldWithoutAFace ? null : ShelfNear(buyer)?.parentNpc;
            if (keeper == null) return;
            if (answer == ShopAnswer.No) keeper.PlayEmote(No);
            else keeper.PlayDefaultEmote();
        }

        /// <summary>A guest hears of a purchase for gold: the shopkeeper is pleased, as in StoreItem.Buy. That hung on the news that the shelf is empty, and a shelf that is filled again at once
        /// never is: with that relic nobody but the host saw it (playthrough-earth, 483.7 s; soak-coop-3p, 110.4 s). The goods still stand there now, those tell which shelf it was.</summary>
        internal static void Laughs(byte grant, string goods, Player? buyer)
        {
            if (buyer == null || grant == PickupSyncPatch.GrantNone) return; // nobody laughs at an outfit
            var shelf = ShelfNear(buyer, float.MaxValue, one => Has(one, grant, goods)) ?? ShelfNear(buyer);
            if (shelf != null && shelf.parentNpc != null) shelf.parentNpc.PlayDefaultEmote();
        }

        private static bool Has(StoreItem shelf, byte grant, string goods) =>
            grant == PickupSyncPatch.GrantHealAll ? shelf is HealStoreItem
            : grant == PickupSyncPatch.GrantItem ? shelf is ItemStoreItem relic && relic.ID == goods
            : grant == PickupSyncPatch.GrantSkill && shelf is SkillStoreItem card && card.skillID == goods;

        internal static StoreItem? ShelfNear(Player buyer, float within = ShelfReach, System.Func<StoreItem, bool>? which = null)
        {
            StoreItem? nearest = null;
            float least = within;
            foreach (var shelf in Object.FindObjectsOfType<StoreItem>())
            {
                if (which != null && !which(shelf)) continue;
                float far = Vector2.Distance(shelf.transform.position, buyer.transform.position);
                if (far >= least) continue;
                nearest = shelf;
                least = far;
            }
            return nearest;
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private static void Count(ShopAnswer answer)
        {
#if DEBUG
            if (answer == ShopAnswer.No) Refusals++;
            else Sales++;
#endif
        }

#if DEBUG
        internal static int Refusals { get; private set; } // seen on this screen, whoever was refused
        internal static int Sales { get; private set; }    // for platinum, the same
        internal static string Said { get; private set; } = ""; // the last words of a shopkeeper to a buyer
#endif
    }
}
