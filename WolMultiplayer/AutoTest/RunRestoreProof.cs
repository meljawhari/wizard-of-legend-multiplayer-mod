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
    // run-restore (2 instances): what a player gets who comes into the middle of a run.
    //
    //   0. In the hub, with a save that knows the cursed merchant there, the guest's line drops, and meanwhile the host's
    //      game sells the cursed relic of this run. The guest returns by itself, to new shelves that nobody told of the
    //      sale: none may lie there, and this screen must count the relic as sold (cursed-relic-sold). The shelves close by
    //      the host's stock (StoreStockSyncPatch) and by the numbers of the run. Without the latter (in RunNumbersSync.GuestTake,
    //      no CloseCursedShelves) it says "sold False"; without both the shelves lie there and the host refuses to sell.
    //   1. On a floor both wizards get the relic that looks at the arcana only when it is put on, and then a found, upgraded arcana (on their owner's screen), two
    //      relics that have already collected something, one of them maximum health (on the host), and a familiar.
    //      Both also find a dragon and then Dragon Grade, which takes it in on its owner's screen (DragonGrades). A relic had made the dragon stronger: what that one gave is gone
    //      with it on both screens (dragon-left-plain; without the event in PlayerConfigSync.GiveArcana it stays on the other player's).
    //      The party gets gold and a debt. Both wear the outfit that grows with defeated enemies, and it has grown.
    //      Then the guest's screen alone has a wizard at the edge of a shop, and a copy that died: the shop stays hidden and the count of
    //      defeated enemies is the host's. When the host's wizard finds the shop, the guest has it too, with the shortcut portal.
    //   2. The guest's game stands still for longer than the host waits for a silent player. Its line
    //      is alive, so nobody leaves, and it still sees everything as the host does.
    //   3. The guest's line drops and it returns by itself: it sees both wizards and the gold as the
    //      host has them, and its own wizard still carries everything. An arcana of both wizards that the host's game let
    //      rest meanwhile rests on the guest's screen for as long (arcana-rest).
    //      Its Dragon Grade still has the dragon (dragons-returned; without the first line of ArcanaMemory.Collect it has none), and one who comes as somebody new has none (5).
    //   4. The guest's wizard falls, and the line drops and comes back again: the wizard still lies
    //      there, and the guest's save has that death once.
    //   5. The guest leaves for good and joins as somebody new: it sees the host's wizard with
    //      everything, and its own with the loadout of its save. The host has to hear that it left on purpose (goodbye-heard):
    //      else it keeps the place and the wizard for a minute. Without the fix (UdpTransport.cs, SayGoodbye) that is a matter of luck;
    //      the unit tests *GoodbyeArrivesOnABadLine lose the message on purpose.
    //
    // Each time the guest also sees every familiar of the host's screen once, under the host's id and near its place.
    //
    // The host writes what it has to a file, so the comparison does not depend on the messages under test.
    [Scenario("run-restore")]
    internal sealed class RunRestoreProof : IAutoTestScenario
    {
        private enum Step { Boot, Join, Hub, Ready, Shop, ShopReturn, Floor, Give, Map, Freeze, Drop, Return, Fall, ReturnFallen, Leave, New, Hold, Done }

        private const string ShopScene = "Hub", FloorScene = "Ice", Go = "go"; // the shop is one door on from ScenarioGates.HubScene
        private const string LastBoss = "FinalBoss"; // who has beaten him finds the cursed merchant in the hub
        private const string FoundArcana = "UseFrostFan";
        private const int FoundSlot = 4;
        private const string Dragon = "UseDragonStomp", Grade = "UseDragonGrade";
        private const int Gold = 321, Debt = 45;
        private static readonly string GrowingOutfit = (string)AccessTools.Field(typeof(Outfit), "lvlStr").GetValue(null);
        private const float LimitSec = 210f, StepSec = 90f;
        private const float FamiliarApart = 2.5f, FamiliarsSec = 0.1f; // the guest shows them a little late
        private const float DialSec = 5f, SettleSec = 5f, BalanceSec = 2f, SameSec = 3f, FreezeSec = 8f;
        private const float RestSec = 120f, RestApart = 1f; // longer than the guest may take to come back

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady = new HubRendezvous(1);
        private readonly StageFile _stage = new StageFile("run-restore");
        private readonly StageFile _run = new StageFile("run-restore-host");
        private readonly StageFile _guest = new StageFile("run-restore-guest");
        private readonly StageFile _familiars = new StageFile("run-restore-familiars");
        private readonly StageFile _rests = new StageFile("run-restore-rests"); // "s s": the found arcana of both wizards

        private Step _step = Step.Boot;
        private float _start, _nextDial, _sameSince, _nextFamiliars;
        private bool _acted, _balanced;
        private int _deaths;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public RunRestoreProof(IScenarioHost host)
        {
            _host = host;
            _boot = new F4HostBootstrapper(host, "hub");
            DebugMarkers.Ensure(host.ScenarioName, IsHost ? "host" : "client");
            if (IsHost)
            {
                _stage.Clear();
                _run.Clear();
                _guest.Clear();
                _familiars.Clear();
                _rests.Clear();
            }
            else InputCapture.SetScriptedProvider(GuestInput);
        }

        private bool IsHost => _host.IsHostRole;
        private static string Scene => SceneManager.GetActiveScene().name;
        private static Player? Wizard(int slot) => GameController.playerScripts?[slot];
        private static bool BothWizards => Wizard(0) != null && Wizard(1) != null;
        private static bool OnFloor =>
            Scene == FloorScene && !LoadingScreen.loading && !LayoutGenerator.isGenerating && BothWizards;
        private static bool InShop => Scene == ShopScene && !LoadingScreen.loading && BothWizards;
        private static bool BothWearIt => BothWizards && Wizard(0)!.outfitID == GrowingOutfit && Wizard(1)!.outfitID == GrowingOutfit;

        private InputState GuestInput()
        {
            var state = new InputState();
            if (_step == Step.Ready) _hubReady.Beat(state);
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = $"step={_step}";
            if (IsHost && OnFloor && _step > Step.Give)
            {
                foreach (Player? p in new[] { Wizard(0), Wizard(1) }) p!.health.invulnerable = true;
                if (now >= _nextFamiliars)
                {
                    _nextFamiliars = now + FamiliarsSec;
                    _run.Write(Describe(RunRestore.Current()));
                    _familiars.Write(WrittenFamiliars());
                    _rests.Write(WrittenRests());
                }
            }
            switch (_step)
            {
                case Step.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(IsHost);
                    Enter(Step.Join, now);
                    break;
                case Step.Join:
                    if (!IsHost) Dial(now);
                    Await("joined", F4Mesh.Joined(IsHost, 1), Step.Hub, now, LimitSec);
                    break;
                case Step.Hub:
                    if (IsHost && _boot.Pump(now) == F4HostBootstrapper.Status.Failed) { _step = Step.Done; _host.Finish(); return; }
                    if (Scene != ScenarioGates.HubScene || LoadingScreen.loading || !BothWizards) { Limit("hub", now, LimitSec); return; }
                    if (ScenarioGates.PollHub(_host, now, Finish) == Gate.Open) Enter(Step.Ready, now);
                    break;
                case Step.Ready: TickReady(now); break;
                case Step.Shop: TickShop(now); break;
                case Step.ShopReturn: TickShopReturn(now); break;
                case Step.Floor:
                    if (IsHost && !_acted) { _acted = true; GameController.LoadLevel(FloorScene); }
                    Await("floor", OnFloor, Step.Give, now, StepSec);
                    break;
                case Step.Give: TickGive(now); break;
                case Step.Map: TickMap(now); break;
                case Step.Freeze: TickFreeze(now); break;
                case Step.Drop: TickDrop(now); break;
                case Step.Return: TickReturn(now); break;
                case Step.Fall: TickFall(now); break;
                case Step.ReturnFallen: TickReturnFallen(now); break;
                case Step.Leave: TickLeave(now); break;
                case Step.New: TickNew(now); break;
                case Step.Hold:
                    if (now - _start > SettleSec) Finish();
                    break;
            }
        }

        private void TickReady(float now)
        {
            // The host may be gone, and its wizard with it.
            if (!BothWizards) { Limit("both-wizards", now, StepSec); return; }
            if (!_acted)
            {
                _acted = true;
                GameDataManager.gameData.gameStats.EnemyDefeated(LastBoss);
                Outfit.UnlockOutfit(GrowingOutfit, true); // in the sandbox save only
                Player own = Wizard(NetManager.OwnSlot)!;
                own.EquipOutfit(GrowingOutfit);
                GameDataManager.Save(true, true); // whoever comes back starts from the save
            }
            if (!BothWearIt) { Limit("both-wear-it", now, StepSec); return; }
            if (IsHost)
            {
                Gate gate = _hubReady.Poll(_host, now - _start);
                if (gate == Gate.Failed) _step = Step.Done;
                if (gate != Gate.Open) return;
                _stage.Write(Go);
            }
            else if (_stage.Read() != Go) { Limit("started", now, StepSec); return; }
            Enter(Step.Shop, now);
            if (IsHost) GameController.LoadLevel(ShopScene);
        }

        // ---- the cursed relic is sold while the guest is away ----

        private static ItemStoreItem[] CursedShelves() => SceneThings.All<ItemStoreItem>().Where(shelf => shelf.cursedOnly).ToArray();

        private static string Shelves => $"{CursedShelves().Length} cursed shelves in {Scene}, sold {HubEventHandler.cursePurchased}";

        private void TickShop(float now)
        {
            if (IsHost)
            {
                if (_guest.Read() != nameof(Step.Shop) || NetManager.IsSlotConnected(1)) { Limit("dropped-in-the-hub", now, StepSec); return; }
                ItemStoreItem? shelf = CursedShelves().FirstOrDefault();
                if (shelf == null) { Abort("sold", Shelves); return; }
                AccessTools.Method(typeof(ItemStoreItem), "CurseBuyEvent").Invoke(shelf, new object[] { false }); // as ItemStoreItem.Buy in the hub
                Check("sold", HubEventHandler.cursePurchased, Shelves);
                Enter(Step.ShopReturn, now);
                return;
            }
            if (!InShop || CursedShelves().Length == 0) _sameSince = now;
            if (now - _sameSince < SameSec)
            {
                if (now - _start > StepSec) Abort("shelves-open", Shelves);
                return;
            }
            Check("shelves-open", !HubEventHandler.cursePurchased, Shelves);
            Diagnostics.SyncRecorder.EndFile(forGood: false);
            _host.Note("dropped-in-the-hub", F4HardDrop.Execute());
            _guest.Write(nameof(Step.Shop));
            Enter(Step.ShopReturn, now);
        }

        private void TickShopReturn(float now)
        {
            if (IsHost)
            {
                Await("returned-to-the-hub", _guest.Read() == nameof(Step.ShopReturn) && NetManager.IsSlotConnected(1) && InShop && BothWearIt,
                    Step.Floor, now, StepSec);
                return;
            }
            if (ReconnectFlow.Active) _acted = true;
            bool closed = _acted && NetManager.IsConnected && !RunRestore.Waiting && InShop && BothWearIt
                && HubEventHandler.cursePurchased && CursedShelves().Length == 0;
            if (!closed) _sameSince = now;
            if (now - _sameSince < SameSec)
            {
                if (now - _start > StepSec) Abort("cursed-relic-sold", $"{Shelves}, outfits {Wizard(0)?.outfitID} and {Wizard(1)?.outfitID}");
                return;
            }
            _host.Pass("cursed-relic-sold", Shelves);
            _guest.Write(nameof(Step.ShopReturn));
            Enter(Step.Floor, now);
        }

        // ---- the things ----

        private void TickGive(float now)
        {
            if (!OnFloor) { Limit("given", now, StepSec); return; }
            if (now - _start < SettleSec) return;
            if (!_balanced)
            {
                _balanced = true;
                for (int slot = 0; IsHost && slot < 2; slot++) Wizard(slot)!.inventory.AddItem(ArcanaBalancer.staticID, false, true);
            }
            // It takes upgrades away and must not know of the arcana that comes now, here as on the guest.
            if (now - _start < SettleSec + BalanceSec) return;
            if (!_acted)
            {
                _acted = true;
                // On the host, as in a run, into the first free place. The guest hears of it.
                for (int slot = 0; IsHost && slot < 2; slot++)
                {
                    Wizard(slot)!.inventory.AddItem(EmpowerAllArcanaAtMaxHealth.staticID, false, true);
                    Wizard(slot)!.PickUpSkill(FoundArcana, false, true);
                    Wizard(slot)!.PickUpSkill(Dragon, false, false);
                }
            }
            // It gives its strength at full health only, and what comes next changes that.
            foreach (int slot in new[] { 0, 1 }) TakesIn(Wizard(slot)!, now);
            if (_takenIn == 3 && !_gifted)
            {
                _gifted = true;
                Player.goldWallet.balance = Gold;
                Player.goldDebtWallet.balance = Debt;
                for (int slot = 0; slot < 2; slot++)
                {
                    OwnOutfit.SetLevel(Wizard(slot)!, LevelOf(slot));
                    ArcanaMemory.Restore(Wizard(slot)!, Remembered(slot)); // as if cast before; a wizard that is new here has 0 and 1
                }
                for (int slot = 0; IsHost && slot < 2; slot++)
                {
                    float before = MaxHealth(slot);
                    GiveRelic(Wizard(slot)!, slot, MaxHealthUpOnHeal.staticID, HealthMemory(slot));
                    GiveRelic(Wizard(slot)!, slot, DamageUpWithKills.staticID, DamageMemory(slot));
                    Wizard(slot)!.inventory.AddItem(FamiliarOf(slot), false, true);
                    Check($"more-health-{slot}", MaxHealth(slot) > before, $"{before} -> {MaxHealth(slot)}");
                }
            }
            Await("given", _gifted && HasGifts(RunRestore.Current(), 0) && HasGifts(RunRestore.Current(), 1), Step.Map, now, StepSec);
        }

        private bool _gifted;
        private int _strong, _takenIn; // a bit for each wizard

        // The game looks for dragons as Dragon Grade is cast (UseDragonGrade.CheckForDragons), on its owner's screen before all others.
        private void TakesIn(Player wizard, float now)
        {
            int slot = wizard.playerID, bit = 1 << slot;
            byte dragon = DragonNames.BitOf(Dragon);
            var taken = wizard.skillsDict[Dragon];
            if (wizard.HasSkill(Dragon))
            {
                if (taken.IsEmpowered) _strong |= bit;
                if (slot == NetManager.OwnSlot && (_strong & bit) != 0 && now - _start > SettleSec + 2f * BalanceSec)
                    AccessTools.Method(typeof(Player.UseDragonGrade), "CheckForDragons").Invoke(wizard.skillsDict[Grade], null);
            }
            else if ((_takenIn & bit) == 0 && (DragonGrades.TakenBy(wizard) & dragon) != 0)
            {
                _takenIn |= bit;
                if ((_strong & bit) == 0) _host.Fail("dragon-left-plain-" + slot, "no relic had made it stronger here, so this proves nothing");
                else Check("dragon-left-plain-" + slot, !taken.IsEmpowered, $"{Dragon} of slot {slot} is {(taken.IsEmpowered ? "still upgraded" : "as plain as before")}");
                if (IsHost) wizard.PickUpSkill(Grade, false, false);
            }
        }

        private static bool HasDragon(RunState run, int slot) =>
            run.Memories.Any(m => m.Slot == slot && m.Which == ArcanaMemory.Dragons && ((int)m.Value & DragonNames.BitOf(Dragon)) != 0);

        // ---- what the guest's screen must not find by itself ----

        private static CompassIndicatorTrigger? Shop() =>
            new[] { Compass.CompassIndicatorType.ItemMerchant, Compass.CompassIndicatorType.SpellMerchant }
                .Select(type => Level.ctDict.TryGetValue(type, out var place) ? place : null).FirstOrDefault(place => place != null);

        // As if the own wizard came near.
        private static void Touch(CompassIndicatorTrigger shop) =>
            AccessTools.Method(typeof(CompassIndicatorTrigger), "OnTriggerEnter2D").Invoke(shop, new object[]
                { Wizard(NetManager.OwnSlot)!.GetComponentsInChildren<Collider2D>(true).First(c => c.name == "AllyMinimapRevealer", "AllyMinimapRevealer") });

        private static string Counted => $"{Level.enemiesDefeatedCount} defeated";
        private int _hosts;
        private float _touched;

        private void TickMap(float now)
        {
            CompassIndicatorTrigger? shop = Shop();
            if (shop == null) { Abort("shop-there", "no shop on this floor"); return; }
            if (IsHost)
            {
                if (_guest.Read() != nameof(Step.Map)) { Limit("guest-looked", now, StepSec); return; }
                Touch(shop);
                Check("host-finds-shop", shop.revealed, shop.name);
                Enter(Step.Freeze, now);
                return;
            }
            if (!_acted)
            {
                if (now - _start < BalanceSec) return; // the host's numbers have come
                if (shop.revealed) { Abort("shop-hidden", shop.name + " was found before"); return; }
                _acted = true;
                _touched = now;
                _hosts = Level.enemiesDefeatedCount;
                Touch(shop);
                Check("shop-stays-hidden", !shop.revealed, shop.name);
                Diagnostics.SyncRecorder.StepApart("one more enemy is counted");
                Level.enemiesDefeatedCount++;
                return;
            }
            if (_hosts >= 0)
            {
                if (now - _touched < 0.1f) return;
                Check("count-is-the-hosts", Level.enemiesDefeatedCount == _hosts, $"{Counted}, {_hosts} before");
                _hosts = -1;
                _guest.Write(nameof(Step.Map));
            }
            Await("shop-shared", shop.revealed && (Level.itemStoreFound || Level.skillStoreFound), Step.Freeze, now, StepSec);
        }

        private static float LevelOf(int slot) => -0.375f + 0.125f * slot; // a fresh one has -0.5

        private static string FamiliarOf(int slot) =>
            LootManager.completeItemDict.Values.OfType<ChargeFamiliarItem>().Select(r => r.ID).OrderBy(id => id, StringComparer.Ordinal).ElementAt(slot);

        private static float MaxHealth(int slot) => Wizard(slot)!.health.healthStat.ModifiedValue;

        private static string HealthMemory(int slot) => (15 + 10 * slot).ToString(CultureInfo.InvariantCulture);
        private static string DamageMemory(int slot) => (0.25f + 0.25f * slot).ToString("R", CultureInfo.InvariantCulture);

        private static void GiveRelic(Player wizard, int slot, string id, string memory)
        {
            RelicMemory.BeforePuttingOn(id, slot, memory);
            wizard.inventory.AddItem(id, false, true);
            RelicMemory.AfterPuttingOn(wizard.inventory.itemDict[id], memory);
        }

        // The pace of Ball Lightning and the side of Sword Throw: their places in ArcanaMemory's list.
        private static List<RunMemory> Remembered(int slot) => new List<RunMemory>
        {
            new RunMemory { Slot = (byte)slot, Which = 0, Value = 0.2f }, new RunMemory { Slot = (byte)slot, Which = 7, Value = 0f }
        };

        private static bool HasGifts(RunState run, int slot)
        {
            RunWizard? w = run.Wizards.FirstOrDefault(x => x.Slot == slot);
            return w != null && w.Arcana[FoundSlot].Id == FoundArcana && w.Arcana[FoundSlot].Upgraded && w.OutfitLevel == LevelOf(slot)
                && Remembered(slot).All(run.Memories.Contains) && HasDragon(run, slot) && w.Arcana.Any(a => a.Id == Grade)
                && w.Relics.Any(r => r.Id == MaxHealthUpOnHeal.staticID && r.Memory == HealthMemory(slot))
                && w.Relics.Any(r => r.Id == DamageUpWithKills.staticID && r.Memory == DamageMemory(slot))
                && w.Relics.Any(r => r.Id == ArcanaBalancer.staticID)
                && w.Relics.Any(r => r.Id == FamiliarOf(slot));
        }

        private static bool HasNoGifts(RunState run, int slot)
        {
            RunWizard? w = run.Wizards.FirstOrDefault(x => x.Slot == slot);
            return w != null && w.Arcana.All(a => a.Id != FoundArcana && a.Id != Grade) && run.Memories.All(m => m.Slot != slot || m.Which != ArcanaMemory.Dragons) && w.OutfitLevel < LevelOf(0)
                && w.Relics.All(r => r.Id != ArcanaBalancer.staticID && r.Id != MaxHealthUpOnHeal.staticID && r.Id != DamageUpWithKills.staticID);
        }

        private static string Describe(RunState run) => $"{run.Scene}, gold {run.Gold}, debt {run.Debt}; "
            + string.Join("; ", run.Wizards.Select(w => $"P{w.Slot} max {w.MaxHealth}, outfit {w.OutfitLevel}, arcana "
                + string.Join(",", w.Arcana.Concat(new[] { w.Stock }).Select(a => a.ToString()).ToArray()) + ", relics "
                + string.Join(",", w.Relics.Select(r => $"{r.Group}/{r.Id}={r.Memory}").OrderBy(r => r, StringComparer.Ordinal).ToArray())).ToArray())
            + "; remembered " + string.Join(" ", run.Memories.Select(m => m.Slot + "/" + m.Which + "=" + m.Value.ToString("R", CultureInfo.InvariantCulture)).ToArray());

        // ---- the familiars ----

        // One "wizard element id x y" for each on this screen; id -1 = it has none of this level.
        private static string WrittenFamiliars() => string.Join(";", SceneThings.All<ChargeFamiliar>()
            .Where(f => f.fsm != null && f.fsm.currentStateName != "Dead").Select(f => string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3:F2} {4:F2}",
                f.parentEntity is Player owner ? owner.playerID : -1, f.element, EnemyStateSync.HasId(f) ? f.GetComponent<EnemyNetId>().Id : -1,
                f.transform.position.x, f.transform.position.y)).OrderBy(f => f, StringComparer.Ordinal).ToArray());

        private static string[] Familiars(string written) => written.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

        // Guest: the same ones as on the host's screen, and where they are there.
        private static bool SameFamiliars(string mine, string hosts)
        {
            string[] here = Familiars(mine), there = Familiars(hosts);
            if (here.Length == 0 || here.Length != there.Length) return false;
            for (int i = 0; i < here.Length; i++)
            {
                string[] a = here[i].Split(' '), b = there[i].Split(' ');
                if (a[0] != b[0] || a[1] != b[1] || a[2] != b[2] || a[2] == "-1") return false;
                if (Vector2.Distance(PlaceOf(a), PlaceOf(b)) > FamiliarApart) return false;
            }
            return true;
        }

        private static Vector2 PlaceOf(string[] familiar) =>
            new Vector2(float.Parse(familiar[3], CultureInfo.InvariantCulture), float.Parse(familiar[4], CultureInfo.InvariantCulture));

        // How many there are to be: a wizard that left has taken its own along.
        private void CheckFamiliars(string when, int wanted) =>
            Check("familiars-" + when, Familiars(WrittenFamiliars()).Length == wanted, WrittenFamiliars());

        // ---- the guest's game stands still ----

        private void TickFreeze(float now)
        {
            if (!IsHost)
            {
                if (now - _start < SettleSec) return;
                // Neither frozen nor cut off can this screen show what the host shows. It records
                // again when the guest is back.
                Diagnostics.SyncRecorder.EndFile(forGood: false);
                System.Threading.Thread.Sleep((int)(FreezeSec * 1000f));
                _guest.Write(nameof(Step.Freeze));
                Enter(Step.Drop, now + FreezeSec);
                return;
            }
            if (!NetManager.IsSlotConnected(1)) { Abort("frozen-guest-stays", "the host dropped it"); return; }
            Await("frozen-guest-stays", _guest.Read() == nameof(Step.Freeze), Step.Drop, now, StepSec);
        }

        // ---- the line drops, the guest returns ----

        private void TickDrop(float now)
        {
            if (IsHost)
            {
                Await("dropped", !NetManager.IsSlotConnected(1), Step.Return, now, StepSec);
                return;
            }
            if (!SameAsHost(now)) { LimitCompare("same-after-freeze", now); return; }
            _host.Pass("dropped", F4HardDrop.Execute());
            Enter(Step.Return, now);
        }

        private void TickReturn(float now)
        {
            if (IsHost)
            {
                if (!_acted)
                {
                    _acted = true;
                    foreach (Player? wizard in new[] { Wizard(0), Wizard(1) }) LetRest(wizard!);
                }
                if (_guest.Read() != nameof(Step.Return)) { Limit("returned", now, StepSec); return; }
                RunState run = RunRestore.Current();
                Check("returned", HasGifts(run, 0) && HasGifts(run, 1) && run.Gold == Gold && run.Debt == Debt, Describe(run));
                CheckFamiliars("returned", 2);
                Enter(Step.Fall, now);
                return;
            }
            // Until the guest has noticed the silence, it still stands on the floor.
            if (ReconnectFlow.Active) _acted = true;
            if (!_acted || !SameAsHost(now)) { LimitCompare("returned", now); return; }
            RunState own = RunRestore.Current();
            Check("returned", NetManager.OwnSlot == 1 && HasGifts(own, 0) && HasGifts(own, 1) && own.Gold == Gold && own.Debt == Debt,
                Describe(own));
            Check("dragons-returned", HasDragon(own, 1) && HasDragon(own, 0), string.Join(", ", new[] { 0, 1 }.Select(slot => $"P{slot} has {DragonGrades.TakenBy(Wizard(slot)!)}").ToArray()));
            CheckFamiliars("returned", 2);
            Check("arcana-rest", SameRests(WrittenRests(), _rests.Read()), $"{FoundArcana} rests for {WrittenRests()} s here, on the host for {_rests.Read()} s");
            _guest.Write(nameof(Step.Return));
            Enter(Step.Fall, now);
        }

        // As a cast just before the line dropped would do it, but long enough to be compared after it.
        private static void LetRest(Player wizard)
        {
            wizard.assignedSkills[FoundSlot].cooldownRef.Reset();
            wizard.cooldownManager.StartCooldownTimer(FoundArcana, RestSec);
        }

        private static string WrittenRests() => string.Join(" ", new[] { Wizard(0)!, Wizard(1)! }.Select(wizard =>
            ArcanaRest.Of(wizard).Where(r => r.Arcana == FoundArcana).Select(r => r.Sec).FirstOrDefault().ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private static bool SameRests(string mine, string hosts)
        {
            float[] here = Seconds(mine), there = Seconds(hosts);
            return here.Length == 2 && there.Length == 2 && Enumerable.Range(0, 2).All(i => there[i] > RestApart && Mathf.Abs(here[i] - there[i]) <= RestApart);
        }

        private static float[] Seconds(string written) => written.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();

        // ---- the same with a fallen wizard ----

        private static bool Fallen => OnFloor && Wizard(1)!.IsDead;
        private static int Deaths => GameDataManager.gameData.GetIntStat(GameData.Stat.Death);

        private void TickFall(float now)
        {
            if (IsHost && !_acted && OnFloor && now - _start > SettleSec)
            {
                _acted = true;
                Wizard(1)!.health.CurrentHealthValue = 0;
                Wizard(1)!.fsm.ChangeState("Dead", false);
            }
            if (!Fallen) { _sameSince = now; Limit("fallen", now, StepSec); return; }
            if (now - _sameSince < SameSec) return;
            if (!IsHost)
            {
                _deaths = Deaths;
                Check("death-counted", _deaths > 0, $"{_deaths} in the save");
                Diagnostics.SyncRecorder.EndFile(forGood: false);
                _host.Note("dropped-fallen", F4HardDrop.Execute());
            }
            Enter(Step.ReturnFallen, now);
        }

        private void TickReturnFallen(float now)
        {
            if (IsHost)
            {
                Await("returned-fallen", _guest.Read() == nameof(Step.ReturnFallen) && Fallen, Step.Leave, now, StepSec);
                return;
            }
            if (ReconnectFlow.Active) _acted = true;
            if (!_acted || !NetManager.IsConnected || RunRestore.Waiting || !Fallen) _sameSince = now;
            if (now - _sameSince < SameSec) { Limit("returned-fallen", now, StepSec); return; }
            Check("death-counted-once", Deaths == _deaths, $"{Deaths} in the save, before the drop {_deaths}");
            _guest.Write(nameof(Step.ReturnFallen));
            Enter(Step.Leave, now);
        }

        // ---- somebody new ----

        private void TickLeave(float now)
        {
            if (IsHost)
            {
                if (!_acted && !NetManager.IsSlotConnected(1))
                {
                    _acted = true;
                    // Without it the place is kept, and the one who joins next gets another.
                    Check("goodbye-heard", NetManager.LeftOnPurpose(1), "the guest left for the title screen, on purpose");
                }
                Await("left", !NetManager.IsSlotConnected(1) && Wizard(1) == null, Step.New, now, StepSec);
                return;
            }
            if (!_acted)
            {
                if (now - _start < SettleSec) return;
                _acted = true;
                GameController.LoadLevel("TitleScreen");
            }
            if (Scene != "TitleScreen" || LoadingScreen.loading || NetManager.State != ConnectionState.Idle
                || now - _start < 3f * SettleSec) { Limit("left", now, StepSec); return; }
            // From here on somebody else, as the host tells players apart.
            AccessTools.Field(typeof(NetManager), "_sessionToken").SetValue(null, 0UL);
            _host.Pass("left", "at the title screen");
            Enter(Step.New, now);
        }

        private void TickNew(float now)
        {
            if (IsHost)
            {
                if (_guest.Read() != nameof(Step.New)) { Limit("new-player", now, StepSec); return; }
                RunState run = RunRestore.Current();
                Check("new-player", HasGifts(run, 0) && HasNoGifts(run, 1) && run.Gold == Gold && run.Debt == Debt, Describe(run));
                CheckFamiliars("new-player", 1);
                Enter(Step.Hold, now);
                return;
            }
            Dial(now);
            if (!SameAsHost(now)) { LimitCompare("new-player", now); return; }
            RunState own = RunRestore.Current();
            Check("new-player", HasGifts(own, 0) && HasNoGifts(own, 1) && own.Gold == Gold && own.Debt == Debt, Describe(own));
            CheckFamiliars("new-player", 1);
            _guest.Write(nameof(Step.New));
            Enter(Step.Hold, now);
        }

        // ---- both ----

        private void Dial(float now)
        {
            if (NetManager.State != ConnectionState.Idle || now < _nextDial) return;
            _nextDial = now + DialSec;
            NetManager.StartClient(Plugin.HostIP.Value);
        }

        // Guest: the same as the host for a while.
        private bool SameAsHost(float now)
        {
            bool same = NetManager.IsConnected && OnFloor && !RunRestore.Waiting && Describe(RunRestore.Current()) == _run.Read()
                && SameFamiliars(WrittenFamiliars(), _familiars.Read());
            if (!same) _sameSince = now;
            return now - _sameSince >= SameSec;
        }

        private void LimitCompare(string check, float now)
        {
            if (now - _start > StepSec)
                Abort(check, $"not as on the host: {(OnFloor ? Describe(RunRestore.Current()) + ", familiars " + WrittenFamiliars() : Scene)} | host: {_run.Read()}, familiars {_familiars.Read()}");
        }

        private void Enter(Step step, float now)
        {
            _step = step;
            _start = now;
            _sameSince = now;
            _acted = false;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Await(string check, bool done, Step next, float now, float limit)
        {
            if (!done) { Limit(check, now, limit); return; }
            _host.Pass(check, $"scene={Scene} state={NetManager.State}");
            Enter(next, now);
        }

        private void Limit(string check, float now, float limit)
        {
            if (now - _start > limit) Abort(check, $"not within {limit:F0}s: scene={Scene} state={NetManager.State}");
        }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, detail);
            Finish();
        }

        private void Finish()
        {
            _step = Step.Done;
            _host.Finish();
        }
    }
}
#endif
