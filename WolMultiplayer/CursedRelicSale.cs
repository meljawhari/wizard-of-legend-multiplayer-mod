using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The cursed merchant in the hub sells one relic per run for the whole party. Each player pays with
    // their own platinum on their own screen, so two of them could buy at the same moment. A guest therefore
    // asks the host first, and the host lets one buyer at a time go ahead (SaleTurn).
    [ModFeature]
    internal static class CursedRelicSale
    {
        private static readonly SaleTurn _turn = new SaleTurn(NetManager.MaxSlots); // host

        // guest
        private static bool _asked, _allowed;
        private static ItemStoreItem? _wanted;

        private static bool Free => _turn.Free && !HubEventHandler.cursePurchased;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.CursedRelic, (from, data) =>
            {
                if (NetManager.IsHost) HostReceive(from, PurchaseWire.ReadWish(data));
                else GuestAnswered(PurchaseWire.ReadFlag(data));
            });

        private static void OnPeerLeft(int slot) => _turn.Ends(slot);

        /// <summary>Host: a guest says that it has bought a cursed relic. True once for each yes it got.
        /// It has paid on its own screen; charged here, the price does not come back.</summary>
        internal static bool MayHaveBought(int slot)
        {
            int price = _turn.Bought(slot);
            BuyerPlatinum.Charge(slot, price);
            return price > 0;
        }

        private static void OnSceneLoaded(string scene) => _turn.Over();

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_wanted == null) _wanted = null; // Unity's null
        }

        private static void OnSessionEnd()
        {
            _turn.Clear();
            _asked = false;
            _wanted = null;
        }

        // Before the own wizard buys something for platinum. False: not now.
        internal static bool MayBuy(StoreItem item, Player buyer)
        {
            var relic = item as ItemStoreItem;
            if (relic == null || !relic.cursedOnly || _allowed) return true;
            if (NetManager.IsHost) return Free;
            // The game says no by itself.
            if (Player.platWallet.balance < relic.Cost || buyer.inventory.IsFull || buyer.inventory.ContainsItem(relic.ID)) return true;
            if (_asked) return false;
            _asked = true;
            _wanted = relic;
            NetManager.SendMsg(MsgType.CursedRelic, PurchaseWire.WriteWish(relic.Cost));
            return false;
        }

        // The purchase is known here.
        internal static void Sold() => _turn.Over();

        private static void HostReceive(int slot, int price)
        {
            if (price == 0)
            {
                _turn.Ends(slot);
                return;
            }
            bool yes = Free && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Hub" && _turn.Ask(slot, price);
            if (!yes) PickupSyncPatch.CoverageHit("W2A.store.cursed-refused");
            ThrottledLog.Info("cursed relic", $"[Store] Slot {slot} asks for a cursed relic: {(yes ? "yes" : "no")}", burst: 5);
            NetManager.SendToSlot(slot, MsgType.CursedRelic, PurchaseWire.WriteFlag(yes));
        }

        private static void GuestAnswered(bool yes)
        {
            ItemStoreItem? relic = _wanted;
            _asked = false;
            _wanted = null;
            if (!yes) return;

            var wizards = GameController.playerScripts;
            Player? own = wizards != null && NetManager.OwnSlot < wizards.Length ? wizards[NetManager.OwnSlot] : null;
            bool bought = false;
            int price = relic != null ? relic.Cost : 0;
            _allowed = true;
            try { bought = relic != null && own != null && relic.Buy(own); }
            finally
            {
                _allowed = false;
                if (bought) BuyerPlatinum.PaidAhead(price);
                else NetManager.SendMsg(MsgType.CursedRelic, PurchaseWire.WriteWish(0));
            }
        }
    }
}
