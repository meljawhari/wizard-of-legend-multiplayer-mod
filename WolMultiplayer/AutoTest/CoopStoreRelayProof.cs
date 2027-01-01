#if DEBUG
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ── coop-store-3p: store-purchase relay proof at N=3 (F7) ────────────────
    //
    // The defect: OwnsPlayer gated purchases to host==slot0 / client==ownSlot,
    // leaving slots >=2 owned by nobody — vanilla's first-match-break consumed
    // their press, then suppression ate execution everywhere: permanently
    // blocked purchases at 3-4 players.
    //
    // This scenario proves the REPAIRED SEAM end-to-end through the REAL
    // StoreItem.Buy pipeline (prefix gate -> vanilla purchase -> postfix relay
    // -> ApplyStoreBuy on peers -> mirror consumption):
    //   1. mesh join in hub, host loads a dungeon floor that spawns an
    //      ItemMerchant (real store placement path)
    //   2. host invokes the REAL Buy(P_slot2) on the first live StoreItem —
    //      no input simulation needed because the subject under test is the
    //      ownership gate + relay, not navigation
    //   3. the host asserts that exactly the price left its wallet; every guest
    //      asserts that the relay was applied once, took the same amount from
    //      its own wallet and gave the buyer the item
    //
    //   4. slot 1 drops a relic from its equipment menu, with the buttons a player presses.
    //      The guest only asks for it: on every screen slot 1 no longer carries the relic
    //      and exactly one lies on the floor
    //
    // Gold is a STATIC communal wallet by design (vanilla), so the observable
    // is the single global deduction + per-buyer grant, not per-slot wallets.
    internal sealed class CoopStoreRelayProof : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, GoFloor, AwaitFloor, Buy, Verify, MenuDrop, Hop2Go, Hop2Await }

        private const float ConnectTimeoutSec = 120f;
        private const float ConnectRetrySec = 5f;
        private const float SetupTimeoutSec = 90f;

        // First dungeon floor: Wizard Chambers lineage spawns an ItemMerchant
        // with item/heal stores (LevelGenerator.SetExitAndStorePositions).
        private const string FloorScene = "Ice"; // levelNameList[0] - tier floors spawn ItemMerchant stores
        private const float FloorLoadTimeoutSec = 60f;
        private const float StoreFindTimeoutSec = 30f;
        private const float RelayWaitSec = 30f;  // guest: floor entry -> host's purchase relayed
        private const float GuestCheckSec = 16f; // host stays on the floor while guests check
        private const float MenuDropSec = 12f;   // guest, after its check of the purchase
        private const float MenuPressSec = 0.6f;
        private const int DropperSlot = 1;
        private static readonly string DroppedRelic = "TokenShuffler"; // a merchant takes it too, and then nothing may lie on the floor
        private const float RepeatWaitSec = 1f;
        private const int SeedGold = 500;        // so that a real price can be deducted
        private const int BuyerSlot = 2; // the previously-blocked slot class

        private readonly IScenarioHost _host;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady = new HubRendezvous(2);
        private bool _floorRequested;
        private StoreItem? _store;
        private bool _buyAttempted;
        private bool _floorRequested2;
        private float _appliedAt = -1f; // guest
        private bool _dropSeen;
        private string? _pressed;       // dropper
        private float _nextPress;

        public string[] RequiredTags =>
            new[]
            {
                "F7.store.scenario-setup", "F7.store.floor-entered", "F7.store.found",
                "F7.store.buy-owned", "F7.store.buy-relay", "F7.store.parity",
            };

        public string[] ResidueTags => new string[0];

        public CoopStoreRelayProof(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "host-bootstrap");
            DebugMarkers.Ensure(_host.ScenarioName, _host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(PollScriptedInput);
        }

        private InputState PollScriptedInput()
        {
            var state = new InputState();
            if (WaitingInHub) _hubReady.Beat(state);
            if (!_host.IsHostRole && _phase == Phase.MenuDrop && NetManager.OwnSlot == DropperSlot) PollMenuDrop(state);
            return state;
        }

        // Guest: past its own hub gate, host not gone yet.
        private bool WaitingInHub => !_host.IsHostRole && _phase == Phase.AwaitFloor &&
                                     SceneManager.GetActiveScene().name == ScenarioGates.HubScene;

        private bool WizardsPresent(int n)
        {
            if (SceneManager.GetActiveScene().name == "InitialLoad" ||
                SceneManager.GetActiveScene().name == "TitleScreen") return false;
            if (LoadingScreen.loading) return false;
            var scripts = GameController.playerScripts;
            if (scripts == null || scripts.Length < n) return false;
            for (int i = 0; i < n; i++)
                if (scripts[i] == null) return false;
            return true;
        }

        public void Tick(float now)
        {
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.AwaitConnect: TickAwaitConnect(now); break;
                case Phase.Setup: TickSetup(now); break;
                case Phase.GoFloor: TickGoFloor(now); break;
                case Phase.AwaitFloor: TickAwaitFloor(now); break;
                case Phase.Buy: TickBuy(now); break;
                case Phase.Verify: TickVerify(now); break;
                case Phase.MenuDrop: TickMenuDrop(now); break;
                case Phase.Hop2Go: TickHop2(now); break;
                case Phase.Hop2Await: TickHop2(now); break;
            }
        }

        private void EnterPhase(Phase p, float now) { _phase = p; _phaseStart = now; }

        private void TickBoot(float now)
        {
            Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} " +
                               $"role={(_host.IsHostRole ? "host" : "client")} started");
            if (NetManager.State == ConnectionState.Idle)
            {
                if (_host.IsHostRole) NetManager.StartHost();
                else NetManager.StartClient(Plugin.HostIP.Value);
            }
            EnterPhase(Phase.AwaitConnect, now);
        }

        private void TickAwaitConnect(float now)
        {
            if (NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + ConnectRetrySec;
                if (!_host.IsHostRole) NetManager.StartClient(Plugin.HostIP.Value);
            }
            bool joined = _host.IsHostRole
                ? NetManager.PeerSlotCount >= 2
                : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
            if (joined)
            {
                _host.Pass("joined", _host.IsHostRole ? "2/2 clients slotted" : $"slot {NetManager.OwnSlot}");
                EnterPhase(Phase.Setup, now);
                return;
            }
            if (now - _phaseStart > ConnectTimeoutSec)
            { _host.Fail("joined", "no mesh in time"); _host.Finish(); }
        }

        private void TickSetup(float now)
        {
            var boot = _boot.Pump(now);
            if (boot == F4HostBootstrapper.Status.Failed) { _host.Finish(); return; }
            if (boot == F4HostBootstrapper.Status.Started) CoverageProbe.Hit("F7.store.scenario-setup");
            if (WizardsPresent(3))
            {
                if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
                _host.Pass("slotted-ready", "3/3 wizards present");
                if (!_host.IsHostRole) ApplyWatch.Install();
                EnterPhase(Phase.GoFloor, now);
                return;
            }
            if (now - _phaseStart > SetupTimeoutSec + ConnectTimeoutSec)
            { _host.Fail("slotted-ready", "wizards missing"); _host.Finish(); }
        }

        // HOST drives the real transition into the first dungeon floor via the
        // game's own next-floor portal logic equivalent (LoadLevel), clients
        // follow the RoomTransition relay.
        private void TickGoFloor(float now)
        {
            if (!_host.IsHostRole || SceneManager.GetActiveScene().name == FloorScene ||
                _floorRequested)
            { EnterPhase(Phase.AwaitFloor, now); return; }
            if (LoadingScreen.loading) return;
            if (_hubReady.Poll(_host, now - _phaseStart) != Gate.Open) return;
            _floorRequested = true;
            Plugin.Log.LogInfo($"[AUTOTEST] host queuing {FloorScene}");
            GameController.LoadLevel(FloorScene);
            EnterPhase(Phase.AwaitFloor, now);
        }

        private void TickAwaitFloor(float now)
        {
            if (SceneManager.GetActiveScene().name == FloorScene && !LoadingScreen.loading &&
                WizardsPresent(3))
            {
                CoverageProbe.Hit("F7.store.floor-entered");
                _host.Pass("floor-entered", FloorScene);
                EnterPhase(Phase.Buy, now);
                return;
            }
            if (now - _phaseStart > FloorLoadTimeoutSec)
            {
                _host.Fail("floor-entered", $"never reached {FloorScene} (scene={SceneManager.GetActiveScene().name}, queued='{GameController.queuedLevelName}')");
                _host.Finish();
            }
        }

        private void TickBuy(float now)
        {
            if (!_host.IsHostRole) { TickAwaitRelay(now); return; }
            var stores = SceneThings.All<StoreItem>()
                .Where(s => s != null).ToArray();
            if (stores.Length == 0)
            {
                if (now - _phaseStart > StoreFindTimeoutSec)
                {
                    _host.Fail("store-found", $"no StoreItem spawned in {FloorScene} within {StoreFindTimeoutSec:F0}s");
                    _host.Finish();
                }
                return;
            }
            if (_store == null)
            {
                // Not the cursed merchant's: the game gives one of those relics away for nothing.
                var itemStores = stores.Where(s => (s is ItemStoreItem relic && !relic.cursedOnly || s is HealStoreItem)
                                                   && !s.usePlatinumCost).ToArray();
                if (itemStores.Length == 0)
                {
                    // SkillStoreItem.Buy can open a replace-skill dialog - not
                    // our subject. Fail loudly instead of hanging.
                    _host.Fail("store-found", $"only Skill/Outfit stores present ({stores.Length}); need Item/Heal sold for gold for a clean single-shot buy");
                    _host.Finish();
                    return;
                }
                // A relic first: guests can check that the buyer got it.
                _store = itemStores.OrderByDescending(s => s is ItemStoreItem).First("an item store");
                CoverageProbe.Hit("F7.store.found");
                _host.Pass("store-found", $"{stores.Length} store item(s), using {_store.GetType().Name}");
            }

            var scripts = GameController.playerScripts;
            var buyer = scripts != null && scripts.Length > BuyerSlot ? scripts[BuyerSlot] : null;
            if (buyer == null || buyer.health == null || buyer.fsm == null)
            {
                if (now - _phaseStart > StoreFindTimeoutSec)
                {
                    _host.Fail("buy-executed", $"no usable wizard in slot {BuyerSlot} within {StoreFindTimeoutSec:F0}s");
                    _host.Finish();
                }
                return;
            }

            if (!_buyAttempted)
            {
                _buyAttempted = true;
                try {
                int price = _store.Cost;
                if (Player.goldWallet.balance < price + SeedGold)
                    Player.goldWallet.balance = price + SeedGold;
                int before = Player.goldWallet.balance;
                Plugin.Log.LogInfo($"[AUTOTEST] invoking REAL Buy(slot{BuyerSlot}) gold={before} price={price}");
                bool result = _store.Buy(buyer); // REAL pipeline incl. prefix/relay
                int after = Player.goldWallet.balance;
                CoverageProbe.Hit(BuyResultTag(result));
                int paid = before - after;
                string detail = $"Buy returned {result}, price {price}, gold {before} -> {after} (delta {paid})";
                if (!result || paid <= 0 || paid != price)
                {
                    _host.Fail("buy-executed", detail);
                    _host.Finish();
                    return;
                }
                _host.Pass("buy-executed", detail);
                FoundRelic.Give(DropperSlot, DroppedRelic);
                EnterPhase(Phase.Verify, now);
                } catch (System.Exception ex)
                {
                    _host.Fail("buy-executed", $"Buy threw: {ex.Message}");
                    _host.Finish();
                }
            }
        }

        // Guest: the host's purchase must be applied here. Not seeing it is a failure, also when
        // the relay was dropped because the buyer's puppet did not exist yet.
        private void TickAwaitRelay(float now)
        {
            int applied = NpcOwnershipPatch.StoreApplyCount;
            bool left = SceneManager.GetActiveScene().name != FloorScene;
            if (applied == 0 && !left && now - _phaseStart < RelayWaitSec) return;
            // A second application would come right after the first.
            if (_appliedAt < 0f) _appliedAt = now;
            if (applied == 1 && !left && now - _appliedAt < RepeatWaitSec) return;

            if (applied == 0)
                _host.Fail("store-relay-applied", left
                    ? "the host left the floor and its purchase was never applied here"
                    : $"no purchase applied here within {RelayWaitSec:F0}s");
            else if (applied == 1 && ApplyWatch.Correct)
            {
                _host.Pass("store-relay-applied", ApplyWatch.Describe());
                CoverageProbe.Hit("F7.store.parity");
            }
            else _host.Fail("store-relay-applied", $"applied x{applied}, {ApplyWatch.Describe()}");
            EnterPhase(Phase.MenuDrop, now);
        }

        // Guest: compares what the relay says with what applying it did on this instance.
        private static class ApplyWatch
        {
            private static int _relayedGold, _goldBefore, _goldAfter;
            private static byte _grant;
            private static string _grantId = "";
            private static bool _granted;

            internal static bool Correct => _relayedGold > 0 && _goldBefore - _goldAfter == _relayedGold && _granted;

            internal static string Describe() => $"host paid {_relayedGold}, gold here {_goldBefore} -> {_goldAfter}, " +
                                                 $"grant {_grant} '{_grantId}' {(_granted ? "given" : "MISSING")}";

            internal static void Install() => F4Patches.Harmony.Patch(
                AccessTools.Method(typeof(NpcOwnershipPatch), "ApplyStoreBuy"),
                prefix: new HarmonyMethod(typeof(ApplyWatch), nameof(Before)),
                postfix: new HarmonyMethod(typeof(ApplyWatch), nameof(After)));

            private static void Before(BinaryReader r)
            {
                long start = r.BaseStream.Position;
                _relayedGold = r.ReadInt32();
                r.ReadInt32(); // platinum
                _grant = r.ReadByte();
                _grantId = r.ReadString();
                r.BaseStream.Position = start;

                // The host's test gold was put straight into its wallet, so this one needs its own.
                if (Player.goldWallet.balance < _relayedGold + SeedGold)
                    Player.goldWallet.balance = _relayedGold + SeedGold;
                _goldBefore = Player.goldWallet.balance;
            }

            private static void After(Player player)
            {
                _goldAfter = Player.goldWallet.balance;
                // A heal has no lasting trace: wizards at full health do not change.
                _granted = _grant == PickupSyncPatch.GrantHealAll ||
                           _grant == PickupSyncPatch.GrantItem && player != null && player.inventory != null &&
                           player.inventory.ContainsItem(_grantId);
            }
        }

        private static string BuyResultTag(bool r) => r ? "F7.store.buy-owned" : "F7.store.buy-failed";

        private void TickVerify(float now)
        {
            LookForDrop();
            if (now - _phaseStart < GuestCheckSec) return;
            if (!_dropSeen) _host.Fail("menu-drop", DescribeDrop());
            EnterPhase(Phase.Hop2Go, now);
        }

        // ---- a relic dropped from the menu ----

        private static bool DropperCarries()
        {
            var dropper = GameController.playerScripts[DropperSlot];
            return dropper != null && dropper.inventory.ContainsItem(DroppedRelic);
        }

        private static int RelicsOnFloor() => SceneThings.All<ItemDrop>().Count(d => d.itemID == DroppedRelic);

        private static string DescribeDrop() => $"slot {DropperSlot} carries {DroppedRelic}: {DropperCarries()}, on the floor: {RelicsOnFloor()}";

        private void LookForDrop()
        {
            if (_dropSeen || DropperCarries() || RelicsOnFloor() != 1) return;
            _dropSeen = true;
            _host.Pass("menu-drop", DescribeDrop());
        }

        // Guest. The dropper also closes its menu before it goes on.
        private void TickMenuDrop(float now)
        {
            bool dropper = NetManager.OwnSlot == DropperSlot;
            if (dropper && MenuOpen && DropperCarries()) SelectRelic();
            LookForDrop();
            if (_dropSeen && !(dropper && (MenuOpen || _pressed != null))) EnterPhase(Phase.Hop2Await, now);
            else if (now - _phaseStart > MenuDropSec)
            {
                if (!_dropSeen) _host.Fail("menu-drop", $"{DescribeDrop()}, menu open: {MenuOpen}");
                EnterPhase(Phase.Hop2Await, now);
            }
        }

        // The own menu is the left one of the two.
        private static bool MenuOpen => Traverse.Create(GameUI.P1Hud).Field("equipMenuActive").GetValue<bool>();

        private static void SelectRelic()
        {
            Traverse menu = Traverse.Create(GameUI.P1Hud).Field("inventoryMenu");
            if (!menu.Field("hasFocus").GetValue<bool>()) menu.Method("SwapFocus", true, false).GetValue();
            if (menu.Field("selectedItem").GetValue<Item>()?.ID == DroppedRelic) return;
            int at = menu.Field("givenItemList").GetValue<System.Collections.Generic.List<string>>().IndexOf(DroppedRelic);
            if (at < 0) return;
            menu.Field("navigationIndex").SetValue(at);
            menu.Method("SelectItem", at).GetValue();
        }

        private void PollMenuDrop(InputState state)
        {
            if (_pressed != null)
            {
                state.ReleasedButtons.Add(_pressed);
                _pressed = null;
                return;
            }
            bool carries = DropperCarries();
            if (Time.unscaledTime < _nextPress || !carries && !MenuOpen) return;
            _nextPress = Time.unscaledTime + MenuPressSec;
            _pressed = carries && MenuOpen ? "Interact" : "EquipMenu";
            state.PressedButtons.Add(_pressed);
            state.HeldButtons.Add(_pressed);
        }

        // Second hop: a chained floor change (Ice -> Earth), which guests follow.
        private void TickHop2(float now)
        {
            if (_host.IsHostRole && !_floorRequested2)
            {
                if (LoadingScreen.loading) return;
                _floorRequested2 = true;
                Plugin.Log.LogInfo("[AUTOTEST] host queuing hop-2 floor (Earth)");
                GameController.LoadLevel("Earth");
                return;
            }
            if (SceneManager.GetActiveScene().name == "Earth" && WizardsPresent(3))
            {
                CoverageProbe.Hit("F7.store.hop2");
                _host.Pass("hop2-entered", "chained transition Ice->Earth with 3/3 wizards");
                if (!_host.IsHostRole)
                {
                    int applied = NpcOwnershipPatch.StoreApplyCount;
                    if (applied == 1) _host.Pass("store-relay-once", "still applied once after the next floor");
                    else _host.Fail("store-relay-once", $"applied x{applied}");
                }
                _host.Finish();
            }
            else if (now - _phaseStart > FloorLoadTimeoutSec + (_host.IsHostRole ? 0f : 30f))
            {
                _host.Fail("hop2-entered", $"stuck at {SceneManager.GetActiveScene().name}");
                _host.Finish();
            }
        }
    }
}
#endif
