#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // plat-store (3 instances, every save "advanced": 500 platinum): what a player buys with
    // platinum in the hub is paid from and unlocked in their own save, and nobody else's.
    //
    // The same offer is put on a shelf on every screen, the host places the buyer's wizard in front of
    // it and the buyer presses Interact, again and again. Only the host places wizards, as in the game: a guest that began
    // an offer late put another guest's wizard where the host's no longer stood (2026-12-27_19-13-02, 38.7 s). Slots 0, 1 and 2 each unlock a relic.
    // Then both guests press at the same moment for a cursed relic, of which there is one for the party:
    // one of them pays and carries it on every screen, the other pays nothing. Last, slot 1 buys for gold
    // the party does not have, with the relic that adds platinum, while the host owns too little of it.
    // Both carry the relic that is as strong as its owner's platinum: on the host each must go by the balance
    // of its own player, the buyer's after paying. A save in the middle of a purchase keeps the host's own.
    //
    // At the moment of that purchase the host hears once more the balance that the guest sent before it knew of it: the
    // platinum must not be there again (platinum-pays-once). Without the fix (PurchaseWire.StillOwned returns the first
    // number) the host counts 20 too many. At the end the host must count what the buyer's own wallet holds.
    // The buyer gets the relic that adds platinum only when the goods are on the shelf: a press left over from the offer
    // before would else buy what the game itself puts there first, at the game's own price.
    //
    // The first three offers are too dear at first. The shopkeeper's no to that press, and the thanks for the purchase after it, are seen
    // and heard on every screen, once (told-<offer>; the sign over the shopkeeper is in the recordings). Without ShopSounds.Tell in
    // NpcOwnershipPatch.StoreBuyPostfix: only the buyer's screen has them.
    //
    // The host names the step in a file and each guest writes what it sees into its own, so that the
    // comparison does not depend on the messages under test.
    [Scenario("plat-store")]
    internal sealed class PlatStoreProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Ready, Walk, Offer, Settle, Follow, End, Done }

        private const int Players = 3;
        private const int Price = 20, TooDear = 9999;
        private const int HostPlatinum = 7;
        private const float LongLimit = 210f, StepLimit = 40f;
        private const float StockDelaySec = 0.5f; // the shelf's own Start has run by then
        private const float PressDelaySec = 2f;   // every screen shows the offer by then
        private const float SettleSec = 3f;       // presses go on: a second purchase would show
        private const float PressEverySec = 0.6f;
        private const float EndSec = 4f;
        private const string End = "end";
        // Platinum is spent in the hub, one door on from the own room where a session starts, and some rules hold only there.
        // The shelf stands in the place of one of the shop's own.
        private const string ShopScene = "Hub";
        private const float ArriveSec = 6f; // on the screens of the others too

        private static readonly int[][] Buyers = { new[] { 0 }, new[] { 1 }, new[] { 2 }, new[] { 1, 2 }, new[] { 1 } };
        private const int CursedOffer = 3, GoldOffer = 4; // the last two are carried, the others unlocked

        private readonly IScenarioHost _host;
        private readonly bool _isHost;
        private readonly F4HostBootstrapper _bootstrap;
        private readonly HubRendezvous _hubReady = new HubRendezvous(Players - 1);
        private readonly StageFile _step = new StageFile("plat-store-step");
        private readonly StageFile[] _reports = new StageFile[Players];

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextDial;
        private float _arrivedAt = -1f;

        private readonly string[] _goods = new string[Buyers.Length];
        private int _offer = -1;
        private Vector2 _shelfAt;
        private ItemStoreItem? _shelf;
        private float _shelfPlacedAt;
        private bool _stocked, _tooDear;
        private int _refusals, _sales; // on this screen, before the offer
        private Npc? _keeper;
        private DateTime _nextPress; // the same clock everywhere, so that two buyers press together
        private bool _pressed;
        private Report[] _before = new Report[Players];
        private bool _mayPay; // slot 1 has the relic that adds platinum

        // What one instance sees of one offer.
        private sealed class Report
        {
            public int Offer, Platinum;
            public bool Unlocked;
            public int CarriedBy; // one bit for each slot
            public int Refused, Sold; // answers of the shop that this screen showed

            public override string ToString() => $"{Offer} {Platinum} {(Unlocked ? 1 : 0)} {CarriedBy} {Refused} {Sold}";

            public static Report? Parse(string text)
            {
                string[] parts = text.Split(' ');
                if (parts.Length != 6) return null;
                return new Report
                {
                    Offer = int.Parse(parts[0]), Platinum = int.Parse(parts[1]),
                    Unlocked = parts[2] == "1", CarriedBy = int.Parse(parts[3]), Refused = int.Parse(parts[4]), Sold = int.Parse(parts[5]),
                };
            }
        }

        public string[] RequiredTags => new[] { "W2A.store.plat-owned", "W2A.store.cursed-refused" };
        public string[] ResidueTags => new string[0];

        public PlatStoreProof(IScenarioHost host)
        {
            _host = host;
            _isHost = host.IsHostRole;
            _bootstrap = new F4HostBootstrapper(host, "hub");
            for (int slot = 1; slot < Players; slot++) _reports[slot] = new StageFile("plat-store-" + slot);
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            if (_isHost)
            {
                _step.Clear();
                for (int slot = 1; slot < Players; slot++) _reports[slot].Clear();
            }
            InputCapture.SetScriptedProvider(ScriptedInput);
        }

        private InputState ScriptedInput()
        {
            var state = new InputState();
            if (_phase == Phase.Ready && !_isHost) _hubReady.Beat(state);
            if (_pressed)
            {
                _pressed = false;
                state.ReleasedButtons.Add("Interact");
            }
            else if (_stocked && Array.IndexOf(Buyers[_offer], InputCapture.LocalSlot) >= 0 && DateTime.UtcNow >= _nextPress)
            {
                _nextPress = DateTime.UtcNow.AddSeconds(PressEverySec);
                _pressed = true;
                state.PressedButtons.Add("Interact");
                state.HeldButtons.Add("Interact");
            }
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = $"phase={_phase} offer={_offer}";
            if (_phase == Phase.Done) return;
            if (_phase > Phase.Join && _phase != Phase.End && !F4Mesh.Joined(_isHost, Players - 1))
            {
                if (_phase == Phase.Follow && _step.Read() == End) { Followed(); return; } // the host is done and gone
                _host.Fail("session", $"lost in phase {_phase}, offer {_offer}");
                Finish();
                return;
            }
            if (_offer >= 0) TickShelf();
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_isHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Ready: TickReady(now); break;
                case Phase.Walk: TickWalk(now); break;
                case Phase.Offer: TickOffer(now); break;
                case Phase.Settle: if (now - _phaseStart > SettleSec) Judge(now); break;
                case Phase.Follow: TickFollow(now); break;
                case Phase.End: if (now - _phaseStart > EndSec) Finish(); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
        }

        private void Finish()
        {
            _phase = Phase.Done;
            _host.Finish();
        }

        private void AbortAfter(float now, float limit, string check, string detail)
        {
            if (now - _phaseStart <= limit) return;
            _host.Fail(check, $"{detail} within {limit:F0}s (scene={SceneManager.GetActiveScene().name})");
            Finish();
        }

        private static Player? Wizard(int slot)
        {
            var all = GameController.playerScripts;
            return all != null && slot < all.Length && all[slot] != null ? all[slot] : null;
        }

        // ---- start ----

        private void TickJoin(float now)
        {
            if (!_isHost && NetManager.State == ConnectionState.Idle && now >= _nextDial)
            {
                _nextDial = now + 5f;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (F4Mesh.Joined(_isHost, Players - 1))
            {
                _host.Pass("joined", _isHost ? "all guests slotted" : $"slot {NetManager.OwnSlot}");
                Enter(Phase.Hub, now);
                return;
            }
            AbortAfter(now, LongLimit, "joined", "no full session");
        }

        private void TickHub(float now)
        {
            if (_isHost && _bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            bool present = SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading;
            for (int slot = 0; slot < Players; slot++) present &= Wizard(slot) != null;
            if (!present || Player.platWallet == null)
            {
                AbortAfter(now, LongLimit, "hub", "the wizards never stood in the hub");
                return;
            }
            if (!ChooseGoods()) { Finish(); return; }
            Enter(Phase.Ready, now);
        }

        // Same tables and same kind of save everywhere, so every instance picks the same relics.
        private bool ChooseGoods()
        {
            var ids = new List<string>(LootManager.completeItemDict.Keys);
            ids.Sort(string.CompareOrdinal);
            string? cursed = ids.Find(id => LootManager.completeItemDict[id].isCursed);
            List<string> locked = ids.FindAll(id => !LootManager.completeItemDict[id].isCursed && !Item.IsUnlocked(id, false));
            if (cursed == null || locked.Count < CursedOffer || Player.platWallet.balance != SaveSandbox.AdvancedPlatinum)
            {
                _host.Fail("save", $"needs profile advanced: {locked.Count} locked relics, cursed {cursed}, platinum {Player.platWallet.balance}");
                return false;
            }
            for (int i = 0; i < CursedOffer; i++) _goods[i] = locked[i];
            _goods[CursedOffer] = cursed;
            _goods[GoldOffer] = locked[0];
            _host.Pass("save", $"goods {string.Join(",", _goods)}, platinum {Player.platWallet.balance}");
            return true;
        }

        private void TickReady(float now)
        {
            if (!_isHost)
            {
                if (InShop) Enter(Phase.Follow, now);
                else AbortAfter(now, LongLimit, "started", "the host never began");
                return;
            }
            Gate gate = _hubReady.Poll(_host, now - _phaseStart);
            if (gate == Gate.Failed) _phase = Phase.Done;
            if (gate != Gate.Open) return;
            GameController.LoadLevel(ShopScene);
            Enter(Phase.Walk, now);
        }

        private static bool InShop => SceneManager.GetActiveScene().name == ShopScene && !LoadingScreen.loading;

        private void TickWalk(float now)
        {
            AbortAfter(now, LongLimit, "shop", "the host never stood in the hub");
            if (!InShop || _phase == Phase.Done) _arrivedAt = -1f;
            else if (_arrivedAt < 0f) _arrivedAt = now;
            if (_arrivedAt < 0f || now - _arrivedAt < ArriveSec) return;
            ItemStoreItem? own = OwnShelves().OrderBy(s => s.transform.position.x).FirstOrDefault();
            if (own == null) { _host.Fail("shelf-open", "the shop in the hub has no shelf"); Finish(); return; }
            _shelfAt = own.transform.position;
            float range = ItemStoreItem.Prefab.GetComponent<ItemStoreItem>().disableRange, nearest = float.MaxValue;
            foreach (var enemy in GameController.enemies)
                if (enemy != null) nearest = Mathf.Min(nearest, Vector2.Distance(enemy.transform.position, _shelfAt));
            string detail = $"nearest dummy {nearest:F2} from the shelf, a shop closes within {range:F2}";
            if (nearest <= range) { _host.Fail("shelf-open", detail); Finish(); return; }
            _host.Pass("shelf-open", detail);
            Begin(0, now);
        }

        // ---- the shelf, everywhere ----

        private static IEnumerable<ItemStoreItem> OwnShelves() =>
            SceneThings.All<ItemStoreItem>().Where(shelf => shelf.usePlatinumCost && !shelf.cursedOnly);

        private void PutUp(int offer)
        {
            if (_offer < 0)
                foreach (ItemStoreItem shelf in OwnShelves())
                {
                    if (shelf.parentNpc != null) _keeper = shelf.parentNpc;
                    UnityEngine.Object.Destroy(shelf.gameObject);
                }
            if (offer != _offer)
            {
                _refusals = ShopSounds.Refusals;
                _sales = ShopSounds.Sales;
                _tooDear = offer < CursedOffer;
            }
            if (_shelf != null) UnityEngine.Object.Destroy(_shelf.gameObject);
            _offer = offer;
            _stocked = false;
            _shelfPlacedAt = Time.unscaledTime;
            _shelf = UnityEngine.Object.Instantiate(ItemStoreItem.Prefab, _shelfAt, Quaternion.identity)
                .GetComponent<ItemStoreItem>();
            _shelf.parentNpc = _keeper;
            _shelf.usePlatinumCost = offer != GoldOffer; // before Start: shelves for gold follow the host's stock
        }

        private void TickShelf()
        {
            if (_shelf == null)
            {
                // Sold here, or Start found no relic for it.
                if (!_stocked) PutUp(_offer);
                else ClearRestock();
                return;
            }
            if (!_stocked)
            {
                if (Time.unscaledTime - _shelfPlacedAt < StockDelaySec) return;
                if (_offer == GoldOffer && !_isHost)
                {
                    _stocked = _shelf.gameObject.activeSelf && _shelf.ID == _goods[_offer]; // the host's stock has come
                    return;
                }
                // Start has put a random relic on it.
                AccessTools.Field(typeof(ItemStoreItem), "itemID").SetValue(_shelf, _goods[_offer]);
                _shelf.cursedOnly = _offer == CursedOffer;
                if (_shelf.cursedOnly) ItemStoreItem.cursedItems.Add(_shelf); // so that it closes once one is sold
                _shelf.isOnSale = false;
                _shelf.costStat.Initialize(_tooDear ? TooDear : Price, true);
                _shelf.itemText.text = TextManager.GetItemName(_goods[_offer]);
                _shelf.UpdatePrice(string.Empty);
                _stocked = true;
            }
            if (_tooDear && ShopSounds.Refusals > _refusals)
            {
                _tooDear = false;
                _shelf.costStat.Initialize(Price, true);
                _shelf.UpdatePrice(string.Empty);
            }
            Vector2? front = HostPlaces.Before(_shelf);
            foreach (int slot in Buyers[_offer]) HostPlaces.Keep(Wizard(slot), front);
        }

        // The game puts the next locked relic on a shelf that sold one. The buyer goes on pressing, and
        // would rightly buy that too.
        private void ClearRestock()
        {
            foreach (var shelf in SceneThings.All<ItemStoreItem>())
                if (Vector2.Distance(shelf.transform.position, _shelfAt) < 0.1f) UnityEngine.Object.Destroy(shelf.gameObject);
        }

        private Report Look()
        {
            int carriedBy = 0;
            for (int slot = 0; slot < Players; slot++)
                if (Wizard(slot)?.inventory.ContainsItem(_goods[_offer]) ?? false) carriedBy |= 1 << slot;
            return new Report
            {
                Offer = _offer,
                Platinum = Player.platWallet.balance,
                Unlocked = Item.IsUnlocked(_goods[_offer], false),
                CarriedBy = carriedBy,
                Refused = ShopSounds.Refusals - _refusals,
                Sold = ShopSounds.Sales - _sales,
            };
        }

        // Why nobody buys: what the shelf's own Update and trigger look at.
        private string ShelfState()
        {
            if (_shelf == null) return "no shelf";
            Player? buyer = Wizard(Buyers[_offer][0]);
            var shoppers = (List<Player>)AccessTools.Field(typeof(StoreItem), "shoppers").GetValue(_shelf);
            int near = Entity.GetAllTargetsInRange(GameController.enemies, _shelf.transform.position,
                _shelf.disableRange, false, null, null, false, 0).Count;
            var prompt = _shelf.promptTrigger;
            var body = buyer?.GetComponent<Rigidbody2D>();
            var contact = buyer?.transform.Find("AllyFloorContact");
            return $"stocked {_stocked}, shoppers {shoppers.Count}, enemies within {_shelf.disableRange}: {near}, " +
                   $"trigger {(prompt == null ? "none" : $"{prompt.enabled} {prompt.bounds}")}, shelf {_shelf.transform.position}, " +
                   $"buyer {buyer?.transform.position} {buyer?.fsm.currentStateName} asleep {body?.IsSleeping()}, " +
                   $"contact {contact?.position} active {contact?.gameObject.activeInHierarchy}";
        }

        // ---- guest ----

        private void Followed()
        {
            _host.Pass("followed", $"{_offer + 1} offers, platinum {Player.platWallet.balance}");
            Finish();
        }

        private void TickFollow(float now)
        {
            string step = _step.Read();
            if (step == End) { Followed(); return; }
            if (!InShop)
            {
                AbortAfter(now, LongLimit, "shop", "this screen never came to the hub");
                return;
            }
            string[] parts = step.Split(' ');
            if (parts.Length == 4 && int.Parse(parts[0]) != _offer)
            {
                _shelfAt = new Vector2(float.Parse(parts[1], CultureInfo.InvariantCulture),
                                       float.Parse(parts[2], CultureInfo.InvariantCulture));
                _nextPress = new DateTime(long.Parse(parts[3]), DateTimeKind.Utc);
                PutUp(int.Parse(parts[0]));
                _phaseStart = now;
            }
            if (_offer >= 0) _reports[NetManager.OwnSlot].Write(Look().ToString());
            AbortAfter(now, 2f * StepLimit, "followed", "no further step from the host");
        }

        // ---- host ----

        private void Begin(int offer, float now)
        {
            if (offer == GoldOffer)
            {
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(BuyerPlatinum), "TakeBack"),
                    prefix: new HarmonyMethod(typeof(PlatStoreProof), nameof(BeforeTakeBack)), postfix: new HarmonyMethod(typeof(PlatStoreProof), nameof(AfterTakeBack)));
                Player.goldWallet.balance = 0;
                Player.platWallet.balance = HostPlatinum; // the buyer's must count
                FoundRelic.Give(0, ArmorUpWithPlatCount.staticID);
                FoundRelic.Give(1, ArmorUpWithPlatCount.staticID);
            }
            PutUp(offer);
            _before = new Report[Players];
            _nextPress = DateTime.UtcNow.AddSeconds(PressDelaySec);
            _step.Write(string.Format(CultureInfo.InvariantCulture, "{0} {1:F2} {2:F2} {3}", offer, _shelfAt.x, _shelfAt.y, _nextPress.Ticks));
            Enter(Phase.Offer, now);
        }

        // As strong as ArmorUpWithPlatCount.CalculateStatValue makes it with this much platinum.
        private void CheckPlatinumRelic(int slot, int platinum)
        {
            Traverse relic = Traverse.Create(Wizard(slot)!.inventory.GetItem(ArmorUpWithPlatCount.staticID));
            float armor = relic.Field("armorMod").Field("modValue").GetValue<float>();
            float expected = relic.Field("armorIncBase").GetValue<float>() +
                             relic.Field("armorIncPerPlat").GetValue<float>() * platinum;
            string detail = $"armor {armor:F4}, {expected:F4} with {platinum} platinum";
            if (Mathf.Abs(armor - expected) < 0.00005f) _host.Pass("platinum-relic-" + slot, detail);
            else _host.Fail("platinum-relic-" + slot, detail);
        }

        private static int Owned => BuyerPlatinum.AccountOf(1).Owned;
        private static int _ownedBefore = -1, _ownedAfter = -1; // by slot 1 on the host
        private static byte[] _lastWord = new byte[0];

        private static void BeforeTakeBack()
        {
            if (_ownedAfter >= 0) return;
            _ownedBefore = Owned;
            // The guest's last word, as it was: platinum and what it had paid by then. Its balance with "nothing paid" is a word that no guest
            // can send once it has bought the cursed relic, and the host took the price of that off again (2026-12-28_18-38-44: 420, not 440).
            var account = Traverse.Create(BuyerPlatinum.AccountOf(1));
            _lastWord = PurchaseWire.WriteOwn(account.Field("_platinum").GetValue<int>(), account.Field("_paid").GetValue<int>(), BuyerPlatinum.AccountOf(1).Number);
        }

        private static void AfterTakeBack()
        {
            if (_ownedAfter >= 0 || Owned == _ownedBefore) return; // seen already, or nothing was bought
            AccessTools.Method(typeof(BuyerPlatinum), "Told").Invoke(null, new object[] { 1, _lastWord });
            _ownedAfter = Owned;
        }

        private void CheckPaysOnce(int buyerOwns)
        {
            int now = Owned;
            string detail = $"slot 1 owned {_ownedBefore} platinum, the host counted {_ownedAfter} after its first purchase " +
                            $"and counts {now} now, its wallet holds {buyerOwns}";
            if (_ownedAfter >= 0 && _ownedAfter == _ownedBefore - Price && now == buyerOwns) _host.Pass("platinum-pays-once", detail);
            else _host.Fail("platinum-pays-once", detail);
        }

        private void CheckSaveWhileLent()
        {
            BuyerPlatinum.Lend(Wizard(1)!);
            int lent = Player.platWallet.balance;
            GameDataManager.gameData.PushPlatinumBalance(); // what a save does
            BuyerPlatinum.TakeBack();
            int saved = GameDataManager.gameData.GetPlatinumBalance();
            string detail = $"saved {saved} while the wallet held {lent}, the host owns {Player.platWallet.balance}";
            if (saved == HostPlatinum && lent != saved && Player.platWallet.balance == saved) _host.Pass("host-save", detail);
            else _host.Fail("host-save", detail);
        }

        private Report? ReportOf(int slot)
        {
            Report? report = slot == 0 ? Look() : Report.Parse(_reports[slot].Read());
            return report != null && report.Offer == _offer ? report : null;
        }

        private void TickOffer(float now)
        {
            if (_offer < 0) return;
            bool all = true;
            for (int slot = 0; slot < Players; slot++)
            {
                if (_before[slot] == null) _before[slot] = ReportOf(slot)!;
                all &= _before[slot] != null;
            }
            if (_offer == GoldOffer && !_mayPay && all && _stocked && DateTime.UtcNow >= _nextPress)
            {
                _mayPay = true;
                FoundRelic.Give(1, BuyWithPlat.staticID);
            }
            if (all && Payer() >= 0)
            {
                Enter(Phase.Settle, now);
                return;
            }
            AbortAfter(now, StepLimit, "bought-" + _offer, $"slot {Buyers[_offer][0]} bought nothing (all reported: {all}; {ShelfState()})");
        }

        // The first buyer whose platinum went down, or -1.
        private int Payer()
        {
            foreach (int slot in Buyers[_offer])
                if (ReportOf(slot)?.Platinum < _before[slot].Platinum) return slot;
            return -1;
        }

        private void Judge(float now)
        {
            int buyer = Payer();
            bool ok = buyer >= 0;
            string seen = "", told = "keeper " + (_keeper != null ? _keeper.name : "none");
            bool allTold = _keeper != null;
            int buyerOwns = 0;
            for (int slot = 0; slot < Players; slot++)
            {
                Report? report = ReportOf(slot);
                if (report == null) return; // its file is being written; look again next frame
                bool own = slot == buyer;
                if (own) buyerOwns = report.Platinum;
                ok &= report.Platinum == _before[slot].Platinum - (own ? Price : 0);
                // The relic itself: unlocked in the buyer's save only, or carried by the buyer on every screen.
                ok &= _offer >= CursedOffer ? report.CarriedBy == 1 << buyer : report.Unlocked == own && report.CarriedBy == 0;
                allTold &= report.Refused == 1 && report.Sold == 1;
                told += $" | slot {slot}: {report.Refused} refused, {report.Sold} sold";
                seen += $" | slot {slot}: platinum {_before[slot].Platinum} -> {report.Platinum}, " +
                        $"unlocked {report.Unlocked}, carried by {report.CarriedBy}";
            }
            string detail = $"slot {buyer} bought {_goods[_offer]} for {Price}{seen}";
            if (ok) _host.Pass("bought-" + _offer, detail);
            else _host.Fail("bought-" + _offer, detail);
            if (_offer < CursedOffer)
            {
                if (allTold) _host.Pass("told-" + _offer, told);
                else _host.Fail("told-" + _offer, told);
            }

            if (_offer == GoldOffer)
            {
                CheckPlatinumRelic(0, HostPlatinum);
                CheckPlatinumRelic(1, buyerOwns);
                CheckPaysOnce(buyerOwns);
                CheckSaveWhileLent();
            }
            if (_offer + 1 < Buyers.Length) { Begin(_offer + 1, now); return; }
            _step.Write(End);
            Enter(Phase.End, now);
        }
    }
}
#endif
