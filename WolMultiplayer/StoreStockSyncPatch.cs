using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Keeps the goods of the shops equal on every screen. The game rolls item and sale in every
    // instance, from what that player's save has unlocked, and the price follows the relics carried.
    // The host executes every purchase, so what it has on the shelf is what guests must see.
    //
    // A shelf is identified by its position. The host sends what is on it as soon as that is known
    // and again when it changes (price, sold, restocked); a guest that joins gets all of them. A guest
    // keeps a shelf hidden until it knows the host's goods, then lets the game set it up with the
    // host's result in place of each roll.
    //
    // Not shared: hub shops that sell unlocks for platinum, and outfits. Those depend on each player's
    // own save. The cursed relics in the hub are shared: they are for the coming run, one for all.
    //
    // Wire format: StoreStockWire.
    [ModFeature]
    internal static class StoreStockSync
    {
        private const int MaxShelves = 256;
        private const float SamePlace = 0.5f;
        private const float WarnAfterSec = 30f;

        private sealed class Shelf
        {
            public Vector2 Pos;
            public StoreItem? Store;  // the object standing here, if any
            public bool Known;        // Goods is set
            public StoreGoods Goods;
            public float NewAt;       // host, unscaled time: what is on it now came then

            // Guest only.
            public bool Changed;      // Store does not show Goods yet
            public bool Started;      // the game's Start ran for Store
            public string? ShownId;
            public float HiddenSince;
            public List<GameObject>? Covered; // the parts of a card that were switched off
            public bool Warned;
        }

        private static readonly FieldInfo CardRolled = AccessTools.Field(typeof(SkillStoreItem), "initialized");
        private static readonly FieldInfo SaleChance = AccessTools.Field(typeof(StoreItem), "saleChance");
        private static readonly FieldInfo LastCursedHubItem = AccessTools.Field(typeof(ItemStoreItem), "lastUsedCursedHubItemID");
        private static readonly FieldInfo BossRushItemPlaced = AccessTools.Field(typeof(ItemStoreItem), "brdtSpawned");

        private static readonly List<Shelf> _shelves = new List<Shelf>();

        // Guest: the game's own code is setting up a shelf with the host's goods.
        private static bool _filling;
        private static string _hostId = "";

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.StoreStock, (_, data) => Receive(data));
            Pump.Add(670, "store stock", () => Tick());
            WorldReplay.Served += (connId, slot) => SendAllTo(slot);
        }

        private static void Patch(Harmony h)
        {
            var hold = new HarmonyMethod(typeof(StoreStockSync), nameof(StartPrefix));
            h.Patch(AccessTools.Method(typeof(ItemStoreItem), "Start"), prefix: hold);
            h.Patch(AccessTools.Method(typeof(SkillStoreItem), "Start"), prefix: hold);
            h.Patch(AccessTools.Method(typeof(HealStoreItem), "Start"), prefix: hold);
            h.Patch(AccessTools.Method(typeof(StoreItem), "UpdatePrice"),
                prefix: new HarmonyMethod(typeof(StoreStockSync), nameof(UpdatePricePrefix)));

            var roll = new HarmonyMethod(typeof(StoreStockSync), nameof(RollPrefix));
            h.Patch(AccessTools.Method(typeof(ItemStoreItem), "GetCombinedID"), prefix: roll);
            h.Patch(AccessTools.Method(typeof(LootManager), "GetAvailableItemID"), prefix: roll);

            // A host can be in the middle of a run when the first guest arrives.
            TrackPresent();
        }

        private static void OnSessionEnd()
        {
            _shelves.Clear();
            TrackPresent();
        }

        private static void TrackPresent()
        {
            if (IsGuest) return;
            foreach (StoreItem store in UnityEngine.Object.FindObjectsOfType<StoreItem>())
                if (IsShared(store)) ShelfAt(store.transform.position).Store = store;
        }

        // The objects of the scene that was left are gone. What the host already sent for the new one stays.
        private static void OnSceneLoaded(string scene)
        {
            if (!IsGuest) return;
            _shelves.RemoveAll(s => !s.Known);
            foreach (Shelf shelf in _shelves) shelf.Store = null;
        }

        // Host, before the scene change is relayed: guests must not use this floor's goods on the next.
        internal static void LeaveFloor()
        {
            if (IsGuest) return;
            CardShuffleSync.LeaveFloor();
            _shelves.Clear();
            if (NetManager.IsHost) NetManager.SendMsg(MsgType.StoreStock, StoreStockWire.WriteNewFloor());
        }

        internal static bool IsShared(StoreItem store)
        {
            if (store is ItemStoreItem relic) return !relic.usePlatinumCost || relic.cursedOnly;
            if (store is SkillStoreItem card) return !card.usePlatinumCost;
            return store is HealStoreItem;
        }

        private static Shelf ShelfAt(Vector2 pos)
        {
            foreach (Shelf known in _shelves)
                if (Vector2.Distance(known.Pos, pos) < SamePlace) return known;
            var shelf = new Shelf { Pos = pos };
            _shelves.Add(shelf);
            return shelf;
        }

        private static void Tick()
        {
            if (IsGuest) { GuestTick(); return; }
            if (SpawnSync.HostGenActive)
            {
                // A failed layout attempt is destroyed and generated again.
                _shelves.RemoveAll(s => s.Store == null);
                return;
            }
            foreach (Shelf shelf in _shelves) HostUpdate(shelf);
        }

        // ---- host ----

        private static void HostUpdate(Shelf shelf)
        {
            StoreGoods now;
            if (shelf.Store == null) now = new StoreGoods { Sold = true, Id = "" };
            else if (!Read(shelf.Store, out now)) return;
            if (shelf.Known && Same(shelf.Goods, now)) return;

            if (UnseenGoods.AreNew(shelf.Goods, now)) shelf.NewAt = Time.unscaledTime;
            shelf.Known = true;
            shelf.Goods = now;
            if (!NetManager.IsHost) return;
            NetManager.SendMsg(MsgType.StoreStock, Encode(shelf));
            if (NetManager.IsConnected) Plugin.Log.LogInfo("[Store] Stock " + Describe(shelf));
        }

        /// <summary>Host: when this wizard's player pressed, the shelf still had something else.</summary>
        internal static bool PressedForOthers(StoreItem store, Player buyer)
        {
            foreach (Shelf shelf in _shelves)
                if (shelf.Store == store)
                    return UnseenGoods.PressedForOthers(Time.unscaledTime - shelf.NewAt, buyer.playerID == NetManager.OwnSlot ? 0 : NetManager.RttOfSlot(buyer.playerID));
            return false;
        }

        // False while the shelf has not been rolled. A card is rolled when a player comes near.
        private static bool Read(StoreItem store, out StoreGoods goods)
        {
            goods = new StoreGoods { Id = "", Sale = store.isOnSale };
            if (store is ItemStoreItem relic) goods.Id = relic.ID;
            else if (store is SkillStoreItem card)
            {
                if (!(bool)CardRolled.GetValue(card)) return false;
                goods.Id = card.skillID;
                goods.Empowered = card.isEmpowered;
            }
            goods.Price = store.Cost;
            return goods.Id != "" || store is HealStoreItem;
        }

        private static bool Same(StoreGoods a, StoreGoods b) =>
            a.Sold == b.Sold && a.Sale == b.Sale && a.Empowered == b.Empowered && a.Price == b.Price && a.Id == b.Id;

        private static void SendAllTo(int slot)
        {
            int sent = 0;
            foreach (Shelf shelf in _shelves)
            {
                if (!shelf.Known) continue;
                NetManager.SendToSlot(slot, MsgType.StoreStock, Encode(shelf));
                sent++;
            }
            Plugin.Log.LogInfo($"[Store] Stock of {sent} shelves -> slot {slot}");
        }

        private static byte[] Encode(Shelf shelf) => StoreStockWire.Write(shelf.Pos.x, shelf.Pos.y, shelf.Goods);

        // ---- guest ----

        private static void Receive(byte[] data)
        {
            StoreStockNews news = StoreStockWire.Read(data);
            if (news.NewFloor) { _shelves.Clear(); return; }

            Shelf shelf = ShelfAt(new Vector2(news.X, news.Y));
            if (_shelves.Count > MaxShelves)
            {
                _shelves.Remove(shelf);
                throw new InvalidDataException("too many shelves");
            }
            shelf.Goods = news.Goods;
            shelf.Known = true;
            shelf.Changed = true;
        }

        private static bool StartPrefix(StoreItem __instance)
        {
            if (_filling || !IsShared(__instance)) return true;
            Shelf shelf = ShelfAt(__instance.transform.position);
            shelf.Store = __instance;
            shelf.NewAt = Time.unscaledTime; // also the same goods once more, as with potions
            if (!IsGuest) return true;

            shelf.Changed = true;
            shelf.ShownId = null;
            shelf.Covered = null;
            shelf.HiddenSince = Time.unscaledTime;
            var card = __instance as SkillStoreItem;
            if (card != null) card.rollRadius = -1f; // never near enough to roll
            // The shuffler hides its cards itself, and hiding the object would undo that.
            shelf.Started = card != null && card.isShufflerItem;
            if (shelf.Started) return true;
            if (card != null) Cover(shelf, card);
            else __instance.gameObject.SetActive(false);
            return false;
        }

        // A card grows from nothing as it appears, and its next animation says nothing of its size. An Animator that is switched off and on
        // in between takes the size of that moment for the usual one: once grown, the card was nothing again, for good. No guest saw an arcana for
        // sale, or was asked for the button. So the card itself stays on and grows, and only its parts are switched off.
        // Relics and potions have one animation each, which sets everything that it moves, so they may be switched off whole.
        private static void Cover(Shelf shelf, SkillStoreItem card)
        {
            card.enabled = false;
            shelf.Covered = new List<GameObject>();
            foreach (Transform part in card.transform)
            {
                if (!part.gameObject.activeSelf) continue;
                part.gameObject.SetActive(false);
                shelf.Covered.Add(part.gameObject);
            }
        }

        private static void Uncover(Shelf shelf, StoreItem store)
        {
            if (shelf.Covered == null) { store.gameObject.SetActive(true); return; }
            foreach (GameObject part in shelf.Covered)
                if (part != null) part.SetActive(true);
            shelf.Covered = null;
            store.enabled = true;
        }

        private static void GuestTick()
        {
            foreach (Shelf shelf in _shelves)
            {
                if (shelf.Store == null) continue;
                if (!shelf.Known) WarnIfLate(shelf);
                // In a part of the scene that is switched off, new objects are not set up by the game.
                else if (shelf.Changed && IsPlaceActive(shelf.Store))
                {
                    shelf.Changed = false;
                    try { Show(shelf, shelf.Store); }
                    catch (Exception e) { Pump.Fault("store stock " + Describe(shelf), e); }
                }
            }
        }

        private static bool IsPlaceActive(StoreItem store)
        {
            Transform place = store.transform.parent;
            return place == null || place.gameObject.activeInHierarchy;
        }

        // Cards stay unknown until somebody is near them, so they are never late.
        private static void WarnIfLate(Shelf shelf)
        {
            if (shelf.Warned || shelf.Store is SkillStoreItem ||
                Time.unscaledTime - shelf.HiddenSince < WarnAfterSec) return;
            shelf.Warned = true;
            Plugin.Log.LogWarning($"[Store] The host sent nothing for {shelf.Store!.GetType().Name} at {At(shelf)}; it stays hidden.");
        }

        private static void Show(Shelf shelf, StoreItem store)
        {
            StoreGoods goods = shelf.Goods;
            bool firstTime = !shelf.Started;
            bool newId = !goods.Sold && shelf.ShownId != goods.Id;
            shelf.Started = true;
            if (firstTime) Uncover(shelf, store);

            if (firstTime || (newId && store is ItemStoreItem)) RunStart(store, goods);
            if (goods.Sold) RemoveSold(store); // the shopkeeper's laugh comes with the purchase (ShopSounds.Laughs)
            else
            {
                if (newId && store is SkillStoreItem card) SetUpCard(card, goods);
                shelf.ShownId = goods.Id;
                store.UpdatePrice(null); // UpdatePricePrefix puts the host's price in
            }
            Plugin.Log.LogInfo("[Store] Showing " + Describe(shelf));
        }

        // The game's Start, with RollPrefix answering for its random choices. It can run again for a
        // relic that was restocked in the same place.
        private static void RunStart(StoreItem store, StoreGoods goods)
        {
            if (store.priceMarker != null) UnityEngine.Object.Destroy(store.priceMarker.gameObject);
            SaleChance.SetValue(store, goods.Sale ? 2f : -1f); // compared with a random 0..1
            if (store is ItemStoreItem)
            {
                // Two fixed choices the game makes ahead of the roll.
                LastCursedHubItem.SetValue(null, "");
                BossRushItemPlaced.SetValue(null, true);
            }
            _hostId = goods.Id;
            _filling = true;
            try { StartOf(store).Invoke(store, null); }
            finally { _filling = false; }
        }

        private static MethodInfo StartOf(StoreItem store) => AccessTools.Method(store.GetType(), "Start");

        private static bool RollPrefix(ref string __result)
        {
            if (!_filling) return true;
            __result = _hostId;
            return false;
        }

        private static void SetUpCard(SkillStoreItem card, StoreGoods goods)
        {
            card.standardSR.enabled = card.empoweredSR.enabled = card.sigSR.enabled = false;
            card.skillID = goods.Id;
            card.isEmpowered = goods.Empowered;
            card.isOnSale = goods.Sale;
            card.Initialize();
        }

        // What a purchase leaves behind in the game: an "x" on the price tag.
        private static void RemoveSold(StoreItem store)
        {
            store.CurrentOverheadPrompt = null;
            if (store.priceMarker != null) store.priceMarker.SetText("x");
            UnityEngine.Object.Destroy(store.gameObject);
        }

        // Every relic that changes prices calls UpdatePrice after changing costStat.
        private static void UpdatePricePrefix(StoreItem __instance)
        {
            if (!IsGuest) return;
            foreach (Shelf shelf in _shelves)
                if (shelf.Known && shelf.Store == __instance)
                    __instance.costStat.Initialize(shelf.Goods.Price, true);
        }

        private static string At(Shelf shelf) =>
            string.Format(CultureInfo.InvariantCulture, "{0:F1},{1:F1}", shelf.Pos.x, shelf.Pos.y);

        private static string Describe(Shelf shelf)
        {
            StoreGoods g = shelf.Goods;
            return $"at {At(shelf)}: " + (g.Sold ? "sold" : (g.Id == "" ? "healing potion" : g.Id) +
                $" for {g.Price}{(g.Sale ? ", sale" : "")}{(g.Empowered ? ", empowered" : "")}");
        }
    }

    // Ahead of RoomTransitionPatch, on the same calls: every load except the game's own second call
    // for a load that is already queued.
    [HarmonyPatch(typeof(GameController), "LoadLevel")]
    internal static class StoreStockTransitionPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(string givenLevelName)
        {
            if (GameController.queuedLevelName != string.Empty
                && givenLevelName == GameController.queuedLevelName) return;
            StoreStockSync.LeaveFloor();
        }
    }
}
