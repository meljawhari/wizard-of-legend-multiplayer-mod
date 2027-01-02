using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // One relic lets its owner add platinum when the gold is not enough. Platinum belongs to each player's
    // own save, but the host carries out every purchase for gold and the game looks at the wallet it has
    // there. So each guest tells the host its balance, and during a guest's purchase the wallet holds that.
    // The host believes what it is told: the platinum is in the guest's own save, which only the guest has.
    // A changed game could claim too much and get its goods too cheaply; nobody else pays for that.
    //
    // Two relics make a wizard stronger the more platinum its player owns. Every screen works out each wizard's
    // relic with the balance of that wizard's own player, so the host tells the guests everybody's balance.
    // Those of others are only shown to these relics for a moment: no save ever sees them.
    //
    // Whatever a guest gets in the host's game for its own platinum goes through one account (PlatinumAccount): the platinum added to a price in
    // gold, a choice for the whole run (RunChoiceSync), the cursed relic (CursedRelicSale) and the altered outfit (OutfitAlteration).
    // A guest that never comes back has not paid what it did not hear of; nobody can tell it.
    [ModFeature]
    internal static class BuyerPlatinum
    {
        private static readonly int[] _owned = new int[NetManager.MaxSlots]; // guest: by the other players
        private static readonly int[] _told = new int[NetManager.MaxSlots];  // what the others know from us

        private static readonly GuestAccount?[] _accounts = new GuestAccount[NetManager.MaxSlots]; // host
        private static readonly OwnAccount _own = new OwnAccount(); // guest: kept for as long as the game runs
        private static int _toldPaid, _toldAccount;

        private static int _buyer = -1; // the wallet is lent to this slot
        private static int _hostOwns, _lent;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.PlatinumBalance, Told);
            Pump.Add(672, "platinum balance", () =>
            {
                if (!NetManager.IsConnected || NetManager.OwnSlot < 0 || Player.platWallet == null) return;
                if (!NetManager.IsHost) PayWhatIsDue();
                Tell();
            });
            WorldReplay.Served += (connId, slot) =>
            {
                for (int of = 0; of < _told.Length; of++)
                    if (_told[of] != 0) NetManager.SendToSlot(slot, MsgType.PlatinumBalance, PurchaseWire.WriteBalanceOf(of, _told[of]));
            };
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(BuyerPlatinum), name);

            foreach (var relic in new[] { typeof(DamageUpWithPlatCount), typeof(ArmorUpWithPlatCount) })
                h.Patch(AccessTools.Method(relic, nameof(ArmorUpWithPlatCount.CalculateStatValue)),
                    prefix: Own(nameof(RelicPrefix)), finalizer: Own(nameof(PutBack)));
            // Nothing in a purchase for gold saves the game today; if something ever does, it must not write
            // the buyer's platinum into the host's save.
            h.Patch(AccessTools.Method(typeof(GameData), nameof(GameData.PushPlatinumBalance)),
                prefix: Own(nameof(SavePrefix)), finalizer: Own(nameof(PutBack)));
        }

        private static void Told(int from, byte[] data)
        {
            if (NetManager.IsHost)
            {
                int balance = PurchaseWire.ReadOwn(data, out int paid, out int account);
                AccountOf(from).Told(balance, paid, account);
            }
            else if (PurchaseWire.IsBill(data))
            {
                int account = PurchaseWire.ReadBill(data, out int charged, out bool settled);
                _own.Bill(account, charged, settled);
                return;
            }
            else
            {
                int balance = PurchaseWire.ReadBalanceOf(data, NetManager.MaxSlots, out int slot);
                _owned[slot] = balance;
            }
            LookAgain();
        }

        // ---- host: the accounts ----

        internal static GuestAccount AccountOf(int slot) => _accounts[slot] ??= new GuestAccount();

        /// <summary>Host: this guest has got something for its own platinum.</summary>
        internal static void Charge(int slot, int price)
        {
            if (price == 0) return;
            AccountOf(slot).Charge(price);
            Plugin.Log.LogInfo($"[Store] P{slot} owes {price} platinum, {AccountOf(slot).Charged} in all");
            Bill(slot, settled: false);
        }

        /// <summary>Host: what this guest has paid for and has not got, it takes back.</summary>
        internal static void Settle(int slot) => Bill(slot, settled: true);

        private static void Bill(int slot, bool settled)
        {
            GuestAccount account = AccountOf(slot);
            NetManager.SendToSlot(slot, MsgType.PlatinumBalance, PurchaseWire.WriteBill(account.Number, account.Charged, settled));
        }

        // Everything that came over the old connection has been handled by now.
        private static void OnPeerJoined(int slot) => Settle(slot);

        /// <summary>Host: the place is free for anybody.</summary>
        internal static void Forget(int slot) => _accounts[slot] = null;

        // ---- guest ----

        /// <summary>Guest: its own wallet has paid for something that the host will hear of.</summary>
        internal static void PaidAhead(int price)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) _own.PaidAhead(price);
        }

        /// <summary>The party's find or trade, for the own save.</summary>
        internal static void Receive(int amount)
        {
            if (amount <= 0) return;
            PlatWallet? wallet = Player.platWallet;
            if (wallet != null && !LoadingScreen.loading && SessionLoadout.OwnWizard() != null)
            {
                wallet.Deposit(Mathf.Min(amount, wallet.maxBalance));
                return;
            }
            // Not Deposit: the relics that answer it belong to a wizard that is not there yet, or no longer.
            Wallet saved = GameDataManager.gameData.platinumWallet;
            saved.balance = LatePlatinum.With(saved.balance, amount, saved.maxBalance);
            if (wallet != null) wallet.balance = LatePlatinum.With(wallet.balance, amount, wallet.maxBalance);
            // Written at once, as it stands in memory: the game saves next with the next floor, and this one may be closed before its wizard stands.
            GameDataManager.Save(false, false);
            Plugin.Log.LogInfo($"[Loot] {amount} platinum, found while this game was loading, are in the save now ({saved.balance})");
        }

        // After a return the bill is here before the own wizard, whose start opens a new wallet.
        private static void PayWhatIsDue()
        {
            if (LoadingScreen.loading || SessionLoadout.OwnWizard() == null) return;
            int due = _own.Due(Player.platWallet.balance);
            if (due == 0) return;
            if (due > 0) Player.platWallet.Withdraw(due);
            else
            {
                Player.platWallet.balance = Mathf.Min(Player.platWallet.balance - due, Player.platWallet.maxBalance);
                LookAgain();
            }
            Plugin.Log.LogInfo(due > 0 ? $"[Store] Paid {due} platinum" : $"[Store] {-due} platinum come back: the host has not heard of what they were for");
        }

        private static void OnSessionEnd()
        {
            System.Array.Clear(_told, 0, _told.Length);
            System.Array.Clear(_owned, 0, _owned.Length);
            System.Array.Clear(_accounts, 0, _accounts.Length);
            _own.Leave();
            _toldPaid = _toldAccount = 0;
        }

        // A guest its own balance, the host everybody's.
        private static void Tell()
        {
            bool changed = false;
            for (int slot = 0; slot < _told.Length; slot++)
            {
                if (!NetManager.IsHost && slot != NetManager.OwnSlot) continue;
                int balance = Mathf.Max(0, BalanceOf(slot));
                bool own = !NetManager.IsHost;
                if (balance == _told[slot] && (!own || _own.Paid == _toldPaid && _own.Number == _toldAccount)) continue;
                _told[slot] = balance;
                if (own)
                {
                    _toldPaid = _own.Paid;
                    _toldAccount = _own.Number;
                }
                changed = true;
                NetManager.SendMsg(MsgType.PlatinumBalance,
                    NetManager.IsHost ? PurchaseWire.WriteBalanceOf(slot, balance) : PurchaseWire.WriteOwn(balance, _own.Paid, _own.Number));
            }
            // The game's relics look just before platinum comes in, so they would be one step behind the other screens.
            if (changed) LookAgain();
        }

        // Makes the relics look at the balance. Not Deposit: they answer that with health and overdrive.
        private static void LookAgain()
        {
            if (Player.platWallet != null) Player.platWallet.Withdraw(0);
        }

        internal static int BalanceOf(int slot)
        {
            if (slot == _buyer) return Player.platWallet.balance;
            if (slot != NetManager.OwnSlot) return Mathf.Min(NetManager.IsHost ? _accounts[slot]?.Owned ?? 0 : _owned[slot], Player.platWallet.maxBalance);
            return _buyer < 0 ? Player.platWallet.balance : _hostOwns;
        }

        // Shows the game the balance of this slot until PutBack.
        private static int Show(int slot)
        {
            int before = Player.platWallet.balance;
            Player.platWallet.balance = BalanceOf(slot);
            return before;
        }

        private static void RelicPrefix(Item __instance, out int __state)
        {
            Player wizard = __instance.parentPlayer;
            __state = (NetManager.IsHost || NetManager.IsConnected) && wizard != null && Player.platWallet != null ? Show(wizard.playerID) : -1;
        }

        private static void SavePrefix(out int __state) => __state = _buyer >= 0 ? Show(NetManager.OwnSlot) : -1;

        private static void PutBack(int __state)
        {
            if (__state >= 0) Player.platWallet.balance = __state;
        }

        // Host, around a purchase for gold.
        internal static void Lend(Player buyer)
        {
            if (buyer.playerID == NetManager.OwnSlot || Player.platWallet == null) return;
            _lent = BalanceOf(buyer.playerID);
            _buyer = buyer.playerID;
            _hostOwns = Player.platWallet.balance;
            Player.platWallet.balance = _lent;
        }

        internal static void TakeBack()
        {
            if (_buyer < 0) return;
            int buyer = _buyer, spent = _lent - Player.platWallet.balance;
            Player.platWallet.balance = _hostOwns;
            _buyer = -1;
            Charge(buyer, spent);
        }
    }
}
