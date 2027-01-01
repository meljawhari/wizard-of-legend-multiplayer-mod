using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Ownership-based interaction routing (replaces all scene classification).
    //
    // Interactions split into two classes:
    //  - WORLD interactables (chests, portals, ground loot): host-exclusive.
    //    Interact/Confirm are relayed and execute once, on the host; results
    //    propagate via the sync channels. The client never runs them locally.
    //  - NPC flows (dialogues, Tomi/arcana selector, wardrobe, ...): run on the
    //    OWNING instance of the interacting player — host for P1, client for P2 —
    //    in ANY scene (hub, versus lobby, mid-run doctor). Resulting state changes
    //    flow through the ownership sync channels (PlayerConfigSync et al).
    //
    // NPC economy sync:
    //  - GOLD purchases (runs) execute on the HOST for every buyer: gold belongs to the
    //    team, and the host sees every slot's Interact. The result is relayed as OBSERVED WALLET
    //    DELTAS + grant descriptor (PickupSyncPatch.KindStoreBuy) — immune to
    //    sale-price RNG divergence between instances — and guests replay
    //    wallet/grant mutations and consume their mirrored store object.
    //  - PLATINUM purchases (hub) execute on the BUYER's own instance: platinum and what it
    //    unlocks belong to that player's save. Nobody else pays or unlocks anything. Only an item
    //    the buyer carries from then on (cursed relics) is relayed; arcana and outfits
    //    reach the others through PlayerConfigSync.
    //  - BANKER / DOCTOR mid-run flows run owner-side already; their discrete
    //    results (plat trade, prescription items) are diffed/observed here and
    //    relayed through the same LootEvent channel.
    //
    // All NPC subclasses funnel their interaction input reads through Npc.Update
    // (verified: every interactive subclass calls base.Update; NpcWizard's Update
    // overrides are nested FSM-state classes, not the NPC itself).
    //
    // NOT attribute-patched — applied deferred (PROGRESS.md HARD RULES).
    internal static class NpcOwnershipPatch
    {
        // True while Npc.Update (or, for a platinum offer, StoreItem.Update) is processing
        // this instance's own player, or one of the menus in ReadsInteract is reading its buttons. The input injector answers Interact/
        // Confirm from local input ONLY inside this scope; everywhere else on
        // the client they stay relay-only, so world interactables can never
        // double-execute.
        internal static bool LocalNpcScope;

        internal static bool UpdatePrefix(Npc __instance)
        {
            if (!NetManager.IsConnected) return true;
            var p = __instance.player;
            if (p == null) return true;

            int ownSlot = NetManager.OwnSlot >= 0 ? NetManager.OwnSlot : (NetManager.IsHost ? 0 : 1);
            // This NPC flow belongs to whichever instance OWNS that player's slot:
            // slot 0 belongs to the host; every other slot belongs to its client.
            bool remoteOwned = NetManager.IsHost ? p.playerID != 0 : p.playerID != ownSlot;
            if (remoteOwned)
                return false; // this player's NPC flows belong to the other instance
            // It would also end the talk when Cancel is let go in the pause menu.
            if (InputCapture.PauseMenuHasInput) return false;
            // Who could walk away could spend the platinum elsewhere, or ask the next person, before the host has said that it is due.
            if (RunChoiceSync.Asks(__instance)) return false;

            if (!NetManager.IsHost && p.playerID == ownSlot)
                LocalNpcScope = true;
            return true;
        }

        // The game's menus and dialogues that ask for Interact. They run on the own screen only.
        internal static MethodBase[] ReadsInteract() => new MethodBase[]
        {
            AccessTools.Method(typeof(DialogManager), "HandleDialog"),
            AccessTools.Method(typeof(InventoryMenu), "HandleDropItem"),
            AccessTools.Method(typeof(LoadoutUI), "Update"),
            AccessTools.Method(typeof(RunHistoryUI), "Update"),
        };

        // A dialogue can be read from inside Npc.Update, whose scope goes on after it.
        internal static void MenuPrefix(out bool __state)
        {
            __state = LocalNpcScope;
            LocalNpcScope = true;
        }

        internal static void MenuFinalizer(bool __state) => LocalNpcScope = __state;

        // Also closes the scope of StoreItem.Update. Finalizers, so an exception cannot leave it open.
        internal static void ScopeFinalizer()
        {
            LocalNpcScope = _byPress = false;
        }

        // Some NPCs start talking to whoever touches them. Only the own wizard may start that:
        // a dialogue with somebody else's wizard could not be advanced or closed on this screen.
        internal static bool NpcTriggerPrefix(Collider2D __0)
        {
            if (!NetManager.SessionActive || __0.gameObject.name != "AllyFloorContact") return true;
            var wizard = __0.transform.parent.GetComponent<Player>();
            return wizard == null || wizard.playerID == InputCapture.LocalSlot;
        }

        // ── Store ownership routing ──────────────────────────────────────────

        // Wallet balances captured at Buy entry — the relay carries the exact
        // observed deltas (final cost AFTER sale mods/pre-buy events). Depth
        // guard: overrides that call base.Buy() run this pair twice; capture
        // is idempotent but only the OUTERMOST postfix may relay.
        private static int _preGoldBalance;
        private static int _prePlatBalance;
        private static readonly PurchaseDepth _purchase = new PurchaseDepth();
        private static bool _byPress; // host: StoreItem.Update runs, so a purchase is somebody's press of the button

        // Guest: a platinum offer is bought here, so the own wizard's Interact counts here.
        internal static void StoreUpdatePrefix(StoreItem __instance)
        {
            _byPress = NetManager.IsHost;
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            LocalNpcScope = CostsPlatinum(__instance);
#if DEBUG
            PickupSyncPatch.CoverageHit("F7.store.scope-open");
            LogShoppers(__instance);
#endif
        }

#if DEBUG
        // Throttled shopper telemetry — pins "arrived but never a shopper"
        // vs "shopper present but Buy gated" without guessing.
        private static float _lastShopperDiag;
        private static void LogShoppers(StoreItem item)
        {
            if (Time.unscaledTime - _lastShopperDiag < 2f) return;
            _lastShopperDiag = Time.unscaledTime;
            var shoppers = AccessTools.Field(typeof(StoreItem), "shoppers").GetValue(item) as List<Player>;
            if (shoppers == null) return;
            var ids = shoppers.ConvertAll(s => s != null ? s.playerID.ToString() : "null").ToArray();
            Plugin.Log.LogInfo($"[Store] Update: shoppers=[{string.Join(",", ids)}] item={item.GetType().Name}");
        }
#endif

        // OutfitStoreItem always charges platinum and does not set the flag everywhere.
        internal static bool CostsPlatinum(StoreItem item) => item.usePlatinumCost || item is OutfitStoreItem;

        // Only one instance may execute a purchase (see Executes). __0 positional
        // binding — override parameter names differ from the base's.
        // __state: this call was counted. Harmony runs the postfix after a suppressed call too, which must not
        // count down, or a guest's third press would buy locally and the host's relay would charge it again.
        internal static bool StoreBuyPrefix(StoreItem __instance, Player __0, out bool __state)
        {
            __state = false;
            bool shared = NetManager.IsConnected, first = shared && _purchase.IsNew; // asked once: between two questions the only guest dropped out, and the wallet stayed lent to it
            if (first)
            {
                if (!Executes(__instance, __0))
                {
                    ThrottledLog.Info("foreign purchase", $"[Store] Buy suppressed for P{__0?.playerID} — owned by the peer instance", burst: 5);
                    return false;
                }
                if (CostsPlatinum(__instance))
                {
                    if (!CursedRelicSale.MayBuy(__instance, __0)) return false;
                }
                else
                {
                    if (_byPress && StoreStockSync.PressedForOthers(__instance, __0))
                    {
                        ThrottledLog.Info("late press", $"[Store] P{__0.playerID} pressed for what this shelf had before", burst: 5);
                        return false; // without a sound, as for the slower one at any other shelf
                    }
                }
            }
            __state = _purchase.Begins(shared); // before the loan: from here on the finalizer gives it back, whatever comes
            if (first)
            {
                if (!CostsPlatinum(__instance)) BuyerPlatinum.Lend(__0);
                _preGoldBalance = Player.goldWallet != null ? Player.goldWallet.balance : 0;
                _prePlatBalance = Player.platWallet != null ? Player.platWallet.balance : 0;
                FreePurchase.Begins();
                PotionBack.Begins();
                ShopSounds.Begins();
                PickupSyncPatch.CoverageHit("F7.store.buy-owned");
            }
            return true;
        }

        // Runs after the postfix, and also when Buy threw.
        internal static void StoreBuyFinalizer(bool __state)
        {
            if (_purchase.IsDone(__state)) BuyerPlatinum.TakeBack();
        }

        internal static void StoreBuyPostfix(StoreItem __instance, Player __0, bool __result, bool __state)
        {
            if (!__state || _purchase.Calls > 1 || !NetManager.IsConnected) return;
            string words = ShopSounds.Ends();
            if (__0 == null) return;
            if (!__result)
            {
                if (NetManager.IsHost || CostsPlatinum(__instance)) ShopSounds.Tell(ShopAnswer.No, __0);
                return;
            }
            if (CostsPlatinum(__instance))
            {
                RelayPlatinumBuy(__instance, __0);
                return;
            }

            int goldOut = _preGoldBalance - (Player.goldWallet != null ? Player.goldWallet.balance : 0);
            int platOut = _prePlatBalance - (Player.platWallet != null ? Player.platWallet.balance : 0);
            // Platinum added to a gold price is the buyer's own: BuyerPlatinum.TakeBack sends the bill. Here it is only shown.

            byte grant;
            string grantId = string.Empty;
            var itemStore = __instance as ItemStoreItem;
            var skillStore = __instance as SkillStoreItem;
            if (__instance is HealStoreItem)
            {
                grant = PickupSyncPatch.GrantHealAll;
            }
            else if (skillStore != null)
            {
                // Skill grants ride PlayerConfigSync's loadout snapshot diff on
                // both directions; we still relay the wallet impact.
                grant = PickupSyncPatch.GrantSkill;
                grantId = skillStore.skillID ?? string.Empty;
            }
            else if (itemStore != null)
            {
                grant = PickupSyncPatch.GrantItem;
                grantId = itemStore.ID ?? string.Empty;
            }
            else
            {
                grant = PickupSyncPatch.GrantNone; // outfits etc. ride ConfigSync
            }

            byte slot = (byte)__0.playerID;
            PickupSyncPatch.CoverageHit("F7.store.buy-relay");
            Plugin.Log.LogInfo($"[Store] P{slot} bought {__instance.GetType().Name} " +
                $"(gold -{goldOut}, plat -{platOut}, grant={grant} '{grantId}') — relaying");
            RelayBuy(slot, goldOut, platOut, grant, grantId, words);
        }

        internal static void RelayBuy(byte slot, int goldOut, int platOut, byte grant, string grantId, string words = "")
        {
            byte doubled = HealRoll.LastDoubled();
            bool free = FreePurchase.TakeWasFree(), another = PotionBack.TakeCame();
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindStoreBuy, slot, w =>
            {
                w.Write(goldOut);
                w.Write(platOut);
                w.Write(grant);
                w.Write(grantId ?? string.Empty);
                w.Write(free);
                w.Write(words);
                if (grant != PickupSyncPatch.GrantHealAll) return;
                w.Write(doubled);
                w.Write(another);
            });
        }

        private static void RelayPlatinumBuy(StoreItem item, Player buyer)
        {
            PickupSyncPatch.CoverageHit("W2A.store.plat-owned");
            Plugin.Log.LogInfo($"[Store] P{buyer.playerID} bought {item.GetType().Name} with their own platinum");
            ShopSounds.Tell(item is OutfitStoreItem ? ShopAnswer.SoldWithoutAFace : ShopAnswer.Sold, buyer); // before the shelves close
            var relic = item as ItemStoreItem;
            if (relic == null || !relic.cursedOnly) return; // an unlock in the buyer's save
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindItem, (byte)buyer.playerID, w => w.Write(relic.ID));
        }

        // Receiver side of KindStoreBuy (called from PickupSyncPatch.ApplyEvent).
        internal static int StoreApplyCount; // AutoTest oracle: relays applied here

        internal static void ApplyStoreBuy(byte slot, Player? player, BinaryReader r)
        {
            int goldOut = PickupSyncPatch.Sane(r.ReadInt32());
            int platOut = PickupSyncPatch.Sane(r.ReadInt32());
            byte grant = r.ReadByte();
            string grantId = WireRead.Text(r);
            bool free = r.ReadBoolean();
            string words = WireRead.Text(r);

            // With too little in this purse nothing is taken. That happens only when this wizard's own trade with the banker has emptied it and the host
            // sold something before it heard of that. The goods are the host's, which had the gold, so nothing is given away;
            // the trade then counts for what is left there, and the purse becomes the host's within a round trip and half a second (GoldBalance).
            if (goldOut > 0 && Player.goldWallet != null) Player.goldWallet.Withdraw(goldOut);
            if (goldOut > 0 || free) FriendSounds.Play("MenuBuy", player); // as in StoreItem.Buy
            if (free) FreePurchase.Show(player);
            ShopSounds.Say(words, player);
            ShopSounds.Laughs(grant, grantId, player);
            if (platOut > 0 && player != null)
            {
                // The relic that adds platinum to missing gold shows itself, as in BuyWithPlat.OnBalanceCheck.
                PoolManager.GetPoolItem<ParticleEffect>("CursedAuraBurstEffect").Play(null, player.transform.position, null, null, null, null, 0f, false);
                FriendSounds.Play("Gem", player);
            }

            switch (grant)
            {
                case PickupSyncPatch.GrantItem:
                    if (player != null && player.inventory != null)
                        player.inventory.AddItem(grantId, showNotice: true);
                    break;
                case PickupSyncPatch.GrantSkill:
                    Plugin.Log.LogInfo($"[Store] Skill grant '{grantId}' left to PlayerConfigSync reconciliation");
                    break;
                case PickupSyncPatch.GrantHealAll:
                    HealAllPlayers(r.ReadByte());
                    if (r.ReadBoolean()) PotionBack.Show(player);
                    break;
            }
            StoreApplyCount++;
            PickupSyncPatch.CoverageHit("F7.store.buy-apply");
            Plugin.Log.LogInfo($"[Loot] Applied store buy for P{slot} (gold -{goldOut}, plat -{platOut}, grant={grant} '{grantId}')");
        }

        private const int LeastHeal = 50; // the game's own
        private static readonly MethodInfo HealValue = AccessTools.Method(typeof(HealStoreItem), "GetHealValue");

        // As HealStoreItem.Buy: a part of each wizard's own health, less with every potion bought in this run.
        // The shelf still stands here; the message that empties it comes after this one.
        private static void HealAllPlayers(int doubled)
        {
            var players = GameController.activePlayers;
            if (players == null) return;
            var shelf = HealStoreItem.healItemList.Find(item => item != null);
            foreach (var p in players)
            {
                if (p == null || p.fsm.currentStateName == "Dead") continue;
                if (p.health.CurrentHealthValue <= 0) continue;
                int heal = shelf != null ? (int)HealValue.Invoke(shelf, new object[] { p }) : LeastHeal;
                HealRoll.Repeat(p.health, heal, (doubled & 1 << p.playerID) != 0);
                Plugin.Log.LogInfo($"[Store] HealAll replay: P{p.playerID} +{heal} hp={p.health.CurrentHealthValue}");
            }
            HealStoreItem.healBuyCount++;
        }

        // Somebody bought a cursed relic in the hub. There is one per run for the whole party, so the
        // other cursed shelves close, as CurseBuyEvent does it where it was bought.
        internal static void CloseCursedShelves(string itemID)
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Hub") return;
            if (LootManager.completeItemDict.TryGetValue(itemID, out Item item) && item.isCursed) CloseCursedShelves();
        }

        internal static void CloseCursedShelves()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Hub") return;
            HubEventHandler.cursePurchased = true;
            CursedRelicSale.Sold();
            foreach (var shelf in ItemStoreItem.cursedItems)
            {
                if (shelf == null) continue;
                if (shelf.priceMarker != null) shelf.priceMarker.SetText("x");
                Object.Destroy(shelf.gameObject);
            }
        }

        // ── Banker / doctor owner-flow result relays ─────────────────────────

        private static int _preBankerGold;
        private static int _bankerPays, _prePlatinum;
        private static readonly OwnTrade _ownTrade = new OwnTrade();
        private static readonly Wallet.PreDepositEventHandler SeePay = (ref int plat) => _bankerPays = plat;

        internal static void BankerTradePrefix(BankerNpc __instance)
        {
            _preBankerGold = Player.goldWallet != null ? Player.goldWallet.balance : 0;
            // Seen before the relics that turn platinum into gold or damage take it: every screen has them,
            // so the others need the whole sum.
            _bankerPays = 0;
            _prePlatinum = Player.platWallet != null ? Player.platWallet.balance : 0;
            if (Player.platWallet != null)
                Player.platWallet.preDepositEventHandlers =
                    (Wallet.PreDepositEventHandler)System.Delegate.Combine(SeePay, Player.platWallet.preDepositEventHandlers);
        }

        // BankerNpc.TradeGold converts ALL held gold into plat (rate rolled
        // owner-side) — relay what it pays and what it got.
        internal static void BankerTradePostfix(BankerNpc __instance)
        {
            if (Player.platWallet != null)
                Player.platWallet.preDepositEventHandlers =
                    (Wallet.PreDepositEventHandler)System.Delegate.Remove(Player.platWallet.preDepositEventHandlers, SeePay);
            if (!NetManager.IsConnected || __instance == null || __instance.player == null) return;
            int platGained = _bankerPays;
            if (platGained <= 0)
            {
                Plugin.Log.LogInfo("[Doctor] Banker trade produced no plat — nothing to relay");
                return;
            }
            byte slot = (byte)__instance.player.playerID;
            PickupSyncPatch.CoverageHit("F7.npc.banker-relay");
            Plugin.Log.LogInfo($"[Banker] P{slot} traded (gold {_preBankerGold} -> " +
                $"{Player.goldWallet.balance}, plat +{platGained}) — relaying");
            int number = NetManager.IsHost ? BankerTrade.NoneYet : _ownTrade.Made(platGained, Player.platWallet!.balance - _prePlatinum);
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindBanker, slot, w => BankerTrade.Write(w, platGained, _preBankerGold, number));
        }

        // A talk runs on the screen of the one who talks. The others see that the doctor thinks, as in the game.
        internal static void DoctorTalkPrefix(DoctorNpc __instance)
        {
            if (__instance.CurrentDialogIndex == 0 && __instance.player != null)
                PickupSyncPatch.SendEvent(PickupSyncPatch.KindDoctor, (byte)__instance.player.playerID, _ => { });
        }

        internal static void ShowDoctorThinking(Player? wizard)
        {
            var doctor = wizard != null ? FloorLootSync.NpcNear<DoctorNpc>(wizard) : null;
            if (doctor != null) RunChoiceSync.Emote(4, doctor.transform.position + 3f * Vector3.up);
        }

        internal static void DoctorPrescriptionPrefix(DoctorNpc __instance)
        {
            _prescribed = "";
            var player = __instance.player;
            if (player != null && player.inventory != null) player.inventory.inventoryChangeEventHandler += SeePrescription;
        }

        // It can vanish into a group at once, so it is noticed when it is put on.
        private static void SeePrescription(Item relic, bool added)
        {
            if (added && GuestClaims.IsFromDoctor(relic.ID)) _prescribed = relic.ID;
        }

        // WritePrescription adds exactly one doctor item (and removes a random
        // skill — that half self-heals through PlayerConfigSync's snapshot).
        // The other screens put on the same item, and it joins a group there as it did here.
        internal static void DoctorPrescriptionPostfix(DoctorNpc __instance)
        {
            var player = __instance.player;
            if (player == null || player.inventory == null) return;
            player.inventory.inventoryChangeEventHandler -= SeePrescription;
            if (!NetManager.IsConnected || _prescribed.Length == 0) return;
            string relic = _prescribed;
            byte slot = (byte)player.playerID;
            PickupSyncPatch.CoverageHit("F7.npc.doctor-relay");
            Plugin.Log.LogInfo($"[Doctor] Prescription granted '{relic}' to P{slot} — relaying");
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindItem, slot, w => w.Write(relic));
        }

        private static string _prescribed = "";

        private static readonly byte[]?[] _bankerAnswers = new byte[NetManager.MaxSlots][]; // host: the last one to each guest

        private static byte[] BankerAnswer(int slot, int paid, int given, int number)
        {
            var message = new MemoryStream();
            var w = new BinaryWriter(message);
            w.Write(PickupSyncPatch.KindBanker);
            w.Write((byte)slot);
            BankerTrade.Write(w, paid, given, number);
            return message.ToArray();
        }

        /// <summary>Host: a guest has joined, or is back in its place and may have missed the last answer.</summary>
        internal static void AnswerAgain(int slot, bool isBack)
        {
            if (!isBack) _bankerAnswers[slot] = null;
            NetManager.SendToSlot(slot, MsgType.LootEvent,
                _bankerAnswers[slot] ?? BankerAnswer(slot, 0, 0, isBack ? BankerTrade.NoneYet : BankerTrade.Stranger));
        }

        // Host: a guest says that it has traded. The guest's wizard must stand at a banker who has not traded with it yet (a
        // trade that did not count is none). False: it was no trade. Else the message says how it counts.
        internal static bool SettleBankerTrade(int slot, ref byte[] data)
        {
            int paid, given, number;
            using (var r = new BinaryReader(new MemoryStream(data, 2, data.Length - 2))) BankerTrade.Read(r, out paid, out given, out number);
            int saidPaid = paid, saidGiven = given;
            // With the token the banker also trades when there is no gold, and pays one.
            bool good = FloorLootSync.BankerIsNew(slot) && Player.goldWallet != null && Player.platWallet != null
                && (BankerTrade.Settle(ref paid, ref given, Player.goldWallet.balance, Player.platWallet.maxBalance) || (saidPaid == 1 && saidGiven == 0));
            if (!good) paid = given = 0;
            _bankerAnswers[slot] = data = BankerAnswer(slot, paid, given, number);
            NetManager.SendToSlot(slot, MsgType.LootEvent, data);
            if (paid != saidPaid || given != saidGiven)
                ThrottledLog.Info("banker", $"[Banker] P{slot} says {saidGiven} gold for {saidPaid} platinum; it counts as {given} for {paid}", burst: 5);
            if (good) FloorLootSync.BankerPaid(slot);
            else GoldBalance.TellAgain(); // the guest's purse is empty by now, and the one here has not changed
            return good;
        }

        /// <summary>Guest: how its own trade counts.</summary>
        internal static void OwnTradeCounts(BinaryReader r)
        {
            BankerTrade.Read(r, out int paid, out _, out int number);
            _ownTrade.Answer(number, paid);
            GiveBackTooMuch();
        }

        // Guest, also every frame: after a return the answer is here before the own wizard, whose start opens a new wallet.
        internal static void GiveBackTooMuch()
        {
            if (LoadingScreen.loading || SessionLoadout.OwnWizard() == null || Player.platWallet == null) return;
            int more = _ownTrade.TooMuch(out int counts, out int inWallet);
            if (more == 0) return;
            Player.platWallet.Withdraw(Mathf.Min(inWallet, Player.platWallet.balance));
            GameController.levelPlat = Mathf.Max(0, GameController.levelPlat - more); // may be another floor by now
            GameController.totalPlat = Mathf.Max(0, GameController.totalPlat - more);
            if (counts == 0) FloorLootSync.BankerTradesAgain();
            Plugin.Log.LogInfo($"[Banker] The trade counts for {counts} platinum on the host, so {more} go back");
        }

        // Receiver side of KindBanker (called from PickupSyncPatch.ApplyEvent):
        // credit the plat, then take out the gold that TradeGold took.
        internal static void ApplyBankerTrade(BinaryReader r)
        {
            BankerTrade.Read(r, out int platGained, out int given, out _);
            platGained = PickupSyncPatch.Sane(platGained);
            int before = Player.goldWallet != null ? Player.goldWallet.balance : 0, taken = 0;
            var banker = Object.FindObjectOfType<BankerNpc>();
            if (banker != null) RunChoiceSync.Emote(1, banker.transform.position + 2.75f * Vector3.up); // as TradeGold
            if (platGained > 0)
            {
                BuyerPlatinum.Receive(platGained);
                GameController.levelPlat += platGained;
                GameController.totalPlat += platGained;
            }
            if (Player.goldWallet != null)
            {
                taken = BankerTrade.Taken(given, Player.goldWallet.balance - before, Player.goldWallet.balance);
                Player.goldWallet.Withdraw(taken);
            }
            PickupSyncPatch.CoverageHit("F7.npc.banker-apply");
            Plugin.Log.LogInfo($"[Loot] Applied banker trade (+{platGained} plat, -{taken} gold, {(Player.goldWallet != null ? Player.goldWallet.balance : 0)} left)");
        }

        // Gold: the host sees every slot's inputs
        // authoritatively, so IT executes every Buy natively (any slot) and
        // relays deltas; clients suppress native buys and apply
        // relays. An older rule (host==slot0 / client==ownSlot) left slots
        // >=2 owned by nobody: vanilla consumed their press via
        // first-match-break, then suppression ate the execution everywhere
        // -> permanently blocked purchases at 3-4 players.
        // Platinum: every instance executes exactly its own wizard's purchases, whatever the slot.
        private static bool Executes(StoreItem item, Player buyer)
        {
            if (buyer == null) return false;
            return CostsPlatinum(item) ? buyer.playerID == NetManager.OwnSlot : NetManager.IsHost;
        }
    }
}
