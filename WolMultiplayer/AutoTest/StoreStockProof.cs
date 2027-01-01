#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // store-stock (3 instances): the shops show the same goods and prices on every screen.
    //
    //   1. All three on a tier floor. The host walks to the skill shop, so that its cards are rolled.
    //      Every shelf of both guests must read like the host's: place, name, icon, price, sale. And look like it: each picture of
    //      the goods, its size and its place, and every price tag, also the "x" where something was sold (ShelfLook).
    //      Without the fix: take SetText out of StoreStockSync.RemoveSold (tags), or switch the whole card off in StartPrefix, as a
    //      relic is, in place of Cover (cards of size 0).
    //   2. The guest in slot 2 leaves. The host lets the wizards buy a relic, a card and the healing
    //      potion, then takes a relic that restocks shops and one that lowers prices, and buys again.
    //      Two wizards carry the relic that puts up a new potion: one comes, not one for each of them.
    //      So two shelves are empty, one has a new relic, one a new potion, and the remaining relics cost less. Once the new potion is bought too,
    //      three are empty: the game does not put up another.
    //      Then a guest takes both price relics: the same one, and the cursed one that only it has and that makes everything
    //      dearer again. The host counts them, and all shelves must show its price.
    //      Without the fix: in SharedRelics.PotionOnce "return true": potion-restocked has one more. Leave the price out of
    //      StoreStockSync.Same: same-shelves-sold fails with the old prices.
    //      The guest that stayed, and the other one after it has rejoined, must again read the same.
    //      The one who buys the potion carries the relic that puts a new one there (HealRestock). The guest that stayed must read the shop with the
    //      new one like the host (potion-restocked, same-shelves-restocked); then that one is bought too, and none comes again.
    //      The potion heals the wizards by the same amounts on both screens (potion-heals). Without the fix, a fixed 50 in
    //      NpcOwnershipPatch.HealAllPlayers, the guest's say 50 (or 100). The health itself would not tell: the host's comes all the time.
    //
    //      The shopkeeper laughs at each purchase, on the guest's screen too, also when the shelf is filled again at once (keeper-laughs). Without the fix (ShopSounds.Laughs
    //      "return;") at none; when the laugh hung on the empty shelf (StoreStockSync.Show) at one fewer: soak-coop-3p 2026-12-29_22-02-08, 110.4 s.
    //
    //      The new potion comes with sparkles on every screen: the comparison of the recordings (cos SparkleAura) judges it, since the buyer stands there. Without PotionBack.Show only the host has them.
    //
    // Before that one purchase breaks off with an error: the ones after it must still be told to the guests.
    //
    // Before the host walks there, its cards are not rolled. Both guests have them covered then: nothing of such a card can be
    // touched, so nobody who stands there is asked for the button or reads a description. Once shown, the same look finds it.
    //
    // The host writes what its own shelves read to a file in the temp folder and the guests compare
    // with that, so the comparison does not depend on the messages under test.
    [Scenario("store-stock")]
    internal sealed class StoreStockProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Floor, WalkToCards, Stocked, Settle, Restocked, SettleAgain, Sold, Leave, Redial, Compare, Stay, Done }

        private const string FloorScene = "Ice";
        private const string StageCovered = "covered", StageStocked = "stocked", StageRestocked = "restocked", StageSold = "sold";
        private const int Guests = 2;
        private const int LateSlot = 2;
        private const int MaxFloorTries = 5;
        private const int WantedMatches = 3;
        private const int StartGold = 5000;
        private const float LongLimit = 210f;
        private const float StepLimit = 90f;

        private static readonly FieldInfo TopText = AccessTools.Field(typeof(StoreItem), "topText");
        private static readonly string Folder = Path.GetTempPath();
        private static readonly string StatePath = Path.Combine(Folder, "wol-store-stock.txt");

        private readonly IScenarioHost _host;
        private readonly bool _isHost;
        private readonly F4HostBootstrapper _bootstrap;
        private readonly HubRendezvous _hubReady = new HubRendezvous(Guests);

        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextStep;

        // host
        private int _floorTries;
        private int _shelvesBefore, _potionsBefore;

        // guest
        private string _awaited = StageCovered;
        private bool _late;
        private int _matches;
        private string _difference = "";

        public string[] RequiredTags => new[] { "SS.stocked", "SS.sold", "SS.late", "F7.store.buy-relay" };
        public string[] ResidueTags => new string[0];

        public StoreStockProof(IScenarioHost host)
        {
            _host = host;
            _isHost = host.IsHostRole;
            _bootstrap = new F4HostBootstrapper(host, "hub");
            DebugMarkers.Ensure(host.ScenarioName, _isHost ? "host" : "client");
            _laughs = 0;
            if (!_isHost) F4Patches.Harmony.Patch(AccessTools.Method(typeof(Npc), "PlayDefaultEmote"), postfix: new HarmonyMethod(typeof(StoreStockProof), nameof(Laughed)));
            if (!_isHost)
            {
                InputCapture.SetScriptedProvider(GuestInput);
                return;
            }
            StageFile.Remove(StatePath);
            _heals.Clear();
            _laughter.Clear();
            for (int slot = 1; slot <= Guests; slot++) StageFile.Remove(AckPath(slot));
        }

        private static string AckPath(int slot) => Path.Combine(Folder, $"wol-store-stock-guest{slot}.txt");

        // Tells the host that this guest is past its hub checks.
        private InputState GuestInput()
        {
            var state = new InputState();
            if (_phase == Phase.Compare && Scene == ScenarioGates.HubScene) _hubReady.Beat(state);
            return state;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_isHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Floor: TickFloor(now); break;
                case Phase.WalkToCards: TickWalkToCards(now); break;
                case Phase.Stocked: TickStocked(now); break;
                case Phase.Settle: TickSettle(now); break;
                case Phase.Restocked: TickRestocked(now); break;
                case Phase.SettleAgain: TickSettleAgain(now); break;
                case Phase.Sold: TickSold(now); break;
                case Phase.Leave: TickLeave(now); break;
                case Phase.Redial: TickRedial(now); break;
                case Phase.Compare: TickCompare(now); break;
                case Phase.Stay: TickStay(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _phaseStart = now;
            _nextStep = now;
        }

        private bool StepDue(float now, float interval)
        {
            if (now < _nextStep) return false;
            _nextStep = now + interval;
            return true;
        }

        private bool TimedOut(float now, float limit, string check, string detail)
        {
            if (now - _phaseStart <= limit) return false;
            Abort(check, $"{detail} within {limit:F0}s (scene={Scene}, state={NetManager.State})");
            return true;
        }

        private void Abort(string check, string detail)
        {
            _host.Fail(check, detail);
            Finish();
        }

        private void Finish()
        {
            _phase = Phase.Done;
            _host.Finish();
        }

        private static string Scene => SceneManager.GetActiveScene().name;

        private static bool WizardsPresent()
        {
            var wizards = GameController.playerScripts;
            if (Scene == "InitialLoad" || Scene == "TitleScreen" || LoadingScreen.loading) return false;
            return wizards != null && wizards.Length > Guests && wizards.Take(Guests + 1).All(w => w != null);
        }

        private static bool OnFloor =>
            Scene == FloorScene && !LoadingScreen.loading && !LayoutGenerator.isGenerating;

        private void TickJoin(float now)
        {
            if (!_isHost && NetManager.State == ConnectionState.Idle && StepDue(now, 5f)) F4Mesh.StartOurRole(false);
            if (!F4Mesh.Joined(_isHost, Guests))
            {
                TimedOut(now, LongLimit, "joined", "no session");
                return;
            }
            _late = !_isHost && NetManager.OwnSlot == LateSlot;
            _host.Pass("joined", _isHost ? $"{Guests} guests slotted" : $"slot {NetManager.OwnSlot}");
            Enter(Phase.Hub, now);
        }

        private void TickHub(float now)
        {
            if (_isHost && _bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (!WizardsPresent())
            {
                TimedOut(now, LongLimit, "hub", "the wizards never appeared");
                return;
            }
            Gate gate = ScenarioGates.PollHub(_host, now);
            if (gate == Gate.Failed) _phase = Phase.Done;
            if (gate == Gate.Open) Enter(_isHost ? Phase.Floor : Phase.Compare, now);
        }

        // ---- host ----

        private void TickFloor(float now)
        {
            if (_floorTries == 0)
            {
                Gate gate = _hubReady.Poll(_host, now - _phaseStart);
                if (gate == Gate.Failed) _phase = Phase.Done;
                if (gate == Gate.Open) LoadFloor(now);
                return;
            }
            // The first seconds: the load asked for above has not begun, or rooms have not started.
            if (now - _phaseStart < 5f || !OnFloor || SpawnSync.HostGenActive || !WizardsPresent())
            {
                TimedOut(now, StepLimit, "floor", "the floor was never ready");
                return;
            }
            int relics = PlainRelics().Count, cards = Cards().Count, potions = Potions().Count(Sellers);
            string found = $"{relics} relics, {cards} cards, {potions} potions on floor {_floorTries}";
            bool rolled = Cards().Any(c => c.skillID != ""); // a wizard began close to them
            if (relics >= 3 && cards >= 1 && potions >= 1 && !rolled)
            {
                GameController.PauseAllPlayers(state: false);
                _host.Pass("floor", found);
                Enter(Phase.WalkToCards, now);
            }
            else if (_floorTries < MaxFloorTries) LoadFloor(now);
            else Abort("floor", "no floor with both shops; " + found);
        }

        private void LoadFloor(float now)
        {
            _floorTries++;
            GameController.LoadLevel(FloorScene);
            _phaseStart = now;
        }

        private void TickWalkToCards(float now)
        {
            if (!AllGuestsSaw(StageCovered))
            {
                TimedOut(now, LongLimit, "guests-covered", "not every guest reported");
                return;
            }
            StandAtCards();
            if (Cards().Any(c => c.skillID == ""))
            {
                TimedOut(now, StepLimit, "cards-rolled", "the cards were never rolled");
                return;
            }
            _host.Pass("cards-rolled", OneLine(Shelves()));
            Enter(Phase.Stocked, now);
        }

        private static void StandAtCards()
        {
            Player me = GameController.playerScripts[0];
            me.health.invulnerable = true;
            List<SkillStoreItem> cards = Cards();
            if (cards.Count == 0) return;
            HostPlaces.PutQuietly(me, cards[0].transform.position + new Vector3(0f, -3f, 0f));
        }

        private float _atPotion = -1f; // since when

        // Which potion was bought tells the place of its buyer alone (ShopSounds.Laughs). From the cards, 107 units away, one that no seller sells was nearer, and nobody laughed on the
        // guest's screen (2026-12-30_20-10-44, 31.6 s).
        private static void StandAtPotion()
        {
            var potion = Potions().First(Sellers, "a potion that a seller sells");
            HostPlaces.PutQuietly(GameController.playerScripts[0], potion.transform.position + new Vector3(0f, -3f, 0f));
        }

        private void TickStocked(float now)
        {
            if (_atPotion >= 0f)
            {
                StandAtPotion();
                if (now - _atPotion < 1f) return; // until the guest has seen it there
                Shop(now);
                return;
            }
            StandAtCards();
            Publish(now, StageStocked);
            if (!AllGuestsSaw(StageStocked) || NetManager.PeerSlotCount != Guests - 1)
            {
                TimedOut(now, LongLimit, "guests-stocked", "not every guest reported, or slot 2 did not leave");
                return;
            }
            CoverageProbe.Hit("SS.stocked");
            _host.Pass("guests-stocked", "both guests reported equal shelves");
            _atPotion = now;
        }

        // Real purchases, for the host and for the guest that stayed.
        private void Shop(float now)
        {
            Player me = GameController.playerScripts[0], guest = GameController.playerScripts[1];
            List<ItemStoreItem> relics = PlainRelics();
            _shelvesBefore = Shelves().Count;
            _potionsBefore = Potions().Count;
            // Found together, as when picked up: the purse is the same on every instance.
            Player.goldWallet.Deposit(StartGold);
            PickupSyncPatch.SendGold(0, StartGold);

            CheckBrokenPurchase(relics[0], guest);
            FoundRelic.Give(me.playerID, HealRestock.staticID);
            FoundRelic.Give(guest.playerID, HealRestock.staticID);
            bool bought = Buy(relics[0], guest) & Buy(Cards()[0], me) & Buy(Potions().First(Sellers, "a potion that a seller sells"), me);
            _heals.Write(Heals());
            int priceBefore = relics[2].Cost;
            FoundRelic.Give(me.playerID, StoreRestock.staticID);
            FoundRelic.Give(me.playerID, RelicDiscount.staticID);
            int priceAfter = relics[2].Cost;
            bought &= Buy(relics[1], me);

            if (!bought) { Abort("purchases", "a purchase was refused, see the notes"); return; }
            if (priceAfter >= priceBefore)
            {
                Abort("purchases", $"the discount changed nothing ({priceBefore} -> {priceAfter})");
                return;
            }
            FoundRelic.Give(guest.playerID, RelicDiscount.staticID);
            int priceOfTwo = relics[2].Cost;
            FoundRelic.Give(guest.playerID, ArmorUpStorePriceUp.staticID);
            int priceDearer = relics[2].Cost;
            if (priceDearer <= priceOfTwo)
            {
                Abort("purchases", $"the guest's cursed relic did not raise the price ({priceOfTwo} -> {priceDearer})");
                return;
            }
            _laughter.Write(_laughs.ToString());
            _host.Pass("purchases", $"4 purchases, discount {priceBefore} -> {priceAfter}, the guest has it too -> {priceOfTwo}, and its cursed relic -> {priceDearer}");
            Enter(Phase.Settle, now);
        }

        // ---- the potion, both ----

        private const int FixedHeal = 50;
        private static readonly FieldInfo LastHeal = AccessTools.Field(typeof(Health), "healRestoreAmount");
        private readonly StageFile _heals = new StageFile("store-stock-heals");

        // Of the host's wizard and of that of the guest who stayed. Nothing else heals anybody here.
        private static string Heals() => string.Join(" ", new[] { 0, 1 }.Select(slot => LastHeal.GetValue(GameController.playerScripts[slot].health).ToString()).ToArray());

        private void CompareHeals()
        {
            string host = _heals.Read(), here = Heals();
            // The message that once came from the host healed this much, or twice that, whatever the wizard's health: only those amounts prove nothing.
            // A potion gives a share of the health, and that can be a multiple of 50 as well: 200 of 500.
            if (host == "" || host.Split(' ').All(heal => int.Parse(heal) is FixedHeal or 2 * FixedHeal)) _host.Fail("potion-heals", $"nothing is tested: the host's potion healed '{host}'");
            else if (host != here) _host.Fail("potion-heals", $"{here} here, {host} on the host");
            else _host.Pass("potion-heals", $"{here} on both screens");
        }

        // ---- the shopkeeper's laugh, both ----

        private static int _laughs; // host: purchases of which a shopkeeper stood by; guest: how often one laughed here
        private readonly StageFile _laughter = new StageFile("store-stock-laughs");

        private static void Laughed() => _laughs++;

        private void CompareLaughs()
        {
            string host = _laughter.Read(), here = _laughs.ToString();
            if (host == "" || host == "0") _host.Fail("keeper-laughs", $"nothing is tested: '{host}' purchases with a shopkeeper");
            else if (host != here) _host.Fail("keeper-laughs", $"laughed {here} times here, at {host} purchases");
            else _host.Pass("keeper-laughs", $"at each of {host} purchases");
        }

        private void CheckBrokenPurchase(StoreItem store, Player buyer)
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Wallet), "Withdraw"),
                prefix: new HarmonyMethod(typeof(StoreStockProof), nameof(FailPrefix)));
            string broke = "no error";
            try { store.Buy(buyer); }
            catch (NotSupportedException e) { broke = e.Message; }
            finally { F4Patches.UnpatchAll(); }
            int depth = ((PurchaseDepth)AccessTools.Field(typeof(NpcOwnershipPatch), "_purchase").GetValue(null)).Calls;
            if (broke == Broken && depth == 0) _host.Pass("broken-purchase", "it is not counted as still running");
            else _host.Fail("broken-purchase", $"{broke}; purchases still running: {depth}");
        }

        private const string Broken = "Test: this purchase breaks off";
        private static void FailPrefix() { throw new NotSupportedException(Broken); }

        private bool Buy(StoreItem store, Player buyer)
        {
            string what = Shelf(store);
            if (store.parentNpc != null) _laughs++;
            bool done = store.Buy(buyer);
            _host.Note("buy", $"slot {buyer.playerID}: {what} -> {done}");
            return done;
        }

        // The restocked shelf is rolled a frame later.
        private void TickSettle(float now)
        {
            if (now - _phaseStart < 2f) return;
            int left = Shelves().Count, potions = Potions().Count;
            if (potions != _potionsBefore || left != _shelvesBefore - 2)
            {
                Abort("potion-restocked", $"{potions} of {_potionsBefore} potions and {left} of {_shelvesBefore} shelves, expected a new potion, 2 empty shelves and 1 restocked");
                return;
            }
            _host.Pass("potion-restocked", OneLine(Potions().Select(p => Shelf(p))));
            Enter(Phase.Restocked, now);
        }

        private void TickRestocked(float now)
        {
            GameController.playerScripts[0].health.invulnerable = true;
            Publish(now, StageRestocked);
            if (ReadFile(AckPath(1)) != StageRestocked)
            {
                TimedOut(now, LongLimit, "guest-restocked", "the guest that stayed did not report");
                return;
            }
            // The new one: the shelf of the one that was bought is empty.
            if (!Buy(Potions().Last(p => p.parentNpc != null && !p.allowRestock, "a potion that is sold once"), GameController.playerScripts[0])) { Abort("purchases", "the new potion was refused"); return; }
            Enter(Phase.SettleAgain, now);
        }

        private void TickSettleAgain(float now)
        {
            if (now - _phaseStart < 2f) return;
            int left = Shelves().Count;
            if (left != _shelvesBefore - 3 || Potions().Count != _potionsBefore - 1)
            {
                Abort("shelves-left", $"{left} of {_shelvesBefore} shelves, expected 3 empty and a new relic; {Potions().Count} potions, {_potionsBefore} before, and the new one is not put up again");
                return;
            }
            _host.Pass("shelves-left", OneLine(Shelves()));
            Enter(Phase.Sold, now);
        }

        private void TickSold(float now)
        {
            GameController.playerScripts[0].health.invulnerable = true;
            Publish(now, StageSold);
            if (!AllGuestsSaw(StageSold))
            {
                TimedOut(now, LongLimit, "guests-sold", "not every guest reported");
                return;
            }
            _host.Pass("guests-sold", "both guests reported equal shelves, one of them after rejoining");
            Finish();
        }

        private long _published;

        private void Publish(float now, string stage)
        {
            if (!StepDue(now, 0.5f)) return;
            if (WriteBehind.IsOver(_published)) _published = WriteBehind.Put(StatePath, stage + "\n" + string.Join("\n", Look().ToArray()));
        }

        private static bool AllGuestsSaw(string stage)
        {
            for (int slot = 1; slot <= Guests; slot++)
                if (ReadFile(AckPath(slot)) != stage) return false;
            return true;
        }

        // ---- guest ----

        // Who comes back to a shop: how large its cards are in the first picture of the level, and later (LEFTTHREE, row 110 of the things left).
        private bool _cameBack;
        private Dictionary<SkillStoreItem, float>? _first;

        private void LookAtFirst()
        {
            if (_first == null && ArrivesStanding.IsShown && Scene == FloorScene) _first = Cards().FindAll(c => c.enabled).ToDictionary(c => c, c => c.transform.lossyScale.x);
        }

        private bool JudgeFirst()
        {
            _cameBack = false;
            var there = _first == null ? new List<SkillStoreItem>() : _first.Keys.Where(c => c != null).ToList();
            string sizes = string.Join(", ", there.Select(c => string.Format(CultureInfo.InvariantCulture, "{0:F2} of {1:F2}", _first![c], c.transform.lossyScale.x)).ToArray());
            if (there.Count > 0 && there.All(c => c.transform.lossyScale.x > 0f && _first![c] > 0.95f * c.transform.lossyScale.x))
            {
                _host.Pass("cards-are-grown", $"in the first picture: {sizes}");
                return true;
            }
            Abort("cards-are-grown", there.Count == 0 ? "nothing was tested: no card of the first picture is left" : $"in the first picture: {sizes}");
            return false;
        }

        // The host's shelves can change while they are compared, so they have to agree several
        // times in a row.
        private void TickCompare(float now)
        {
            if (_cameBack) LookAtFirst();
            if (!StepDue(now, 0.6f)) return;
            if (_awaited == StageCovered)
            {
                TickCovered(now);
                return;
            }
            string published = ReadFile(StatePath);
            if (OnFloor && WizardsPresent() && published.StartsWith(_awaited + "\n", StringComparison.Ordinal))
            {
                var theirs = new List<string>(published.Split('\n').Skip(1));
                List<string> wrong = RoomSweepPlan.Differences(theirs, Look(), ShelfLook.Within);
                bool same = wrong.Count == 0;
                _matches = same ? _matches + 1 : 0;
                if (!same) _difference = OneLine(wrong);
                if (_matches == WantedMatches)
                {
                    if (_cameBack && !JudgeFirst()) return;
                    Report(now, Shelves());
                    return;
                }
            }
            TimedOut(now, LongLimit + StepLimit, "same-shelves-" + _awaited,
                (_difference == "" ? "nothing to compare" : _difference) + "; not equal");
        }

        private void TickCovered(float now)
        {
            List<SkillStoreItem> covered = OnFloor && WizardsPresent() ? Cards().FindAll(c => !c.enabled) : new List<SkillStoreItem>();
            _matches = covered.Count > 0 ? _matches + 1 : 0;
            if (_matches < WantedMatches)
            {
                TimedOut(now, LongLimit + StepLimit, "covered-cards", "no covered card here");
                return;
            }
            int touched = covered.Count(CanBeTouched), told = covered.Count(c => OwnPrompts.Shows(c));
            string found = $"{covered.Count} covered, {touched} of them can be touched, {told} show a description";
            if (touched + told > 0) { Abort("covered-cards", found); return; }
            _host.Pass("covered-cards", found);
            WriteBehind.Put(AckPath(NetManager.OwnSlot), StageCovered);
            _awaited = StageStocked;
            _matches = 0;
            Enter(Phase.Compare, now);
        }

        // By a wizard in front of it: the game asks for the button and shows the description from the touch of a trigger.
        private static bool CanBeTouched(SkillStoreItem card) =>
            Physics2D.OverlapCircleAll(card.transform.position, 1f).Any(c => c.GetComponentInParent<SkillStoreItem>() == card);

        private void Report(float now, List<string> shelves)
        {
            if (_awaited == StageStocked)
            {
                List<SkillStoreItem> cards = Cards();
                int touched = cards.Count(CanBeTouched);
                if (touched != cards.Count) { Abort("shown-cards", $"{touched} of {cards.Count} can be touched"); return; }
                _host.Pass("shown-cards", $"all {touched} can be touched");
            }
            _host.Pass("same-shelves-" + _awaited, OneLine(shelves));
            if (_awaited == StageRestocked) { CompareHeals(); CompareLaughs(); }
            WriteBehind.Put(AckPath(NetManager.OwnSlot), _awaited);
            if (_awaited == StageSold)
            {
                CoverageProbe.Hit(_late ? "SS.late" : "SS.sold");
                if (_late) Finish();
                else Enter(Phase.Stay, now);
                return;
            }
            _awaited = _awaited == StageStocked && !_late ? StageRestocked : StageSold;
            _matches = 0;
            _difference = "";
            if (_late) PumpStages.EndSessionToTitle("Test: leaving.");
            Enter(_late ? Phase.Leave : Phase.Compare, now);
        }

        // Who leaves takes the wizard along, and the late guest compares with all three present.
        private void TickStay(float now)
        {
            if (ReadFile(AckPath(LateSlot)) == StageSold || NetManager.State == ConnectionState.Idle) Finish();
            else TimedOut(now, LongLimit + StepLimit, "late-guest", "the late guest never reported");
        }

        private void TickLeave(float now)
        {
            bool sold = ReadFile(StatePath).StartsWith(StageSold + "\n", StringComparison.Ordinal);
            if (sold && Scene == "TitleScreen" && !LoadingScreen.loading) Enter(Phase.Redial, now);
            else TimedOut(now, LongLimit, "left", "no title screen, or the host sold nothing");
        }

        private void TickRedial(float now)
        {
            if (NetManager.State == ConnectionState.Idle && StepDue(now, 5f)) F4Mesh.StartOurRole(false);
            if (!F4Mesh.Joined(false, Guests))
            {
                TimedOut(now, StepLimit, "rejoined", "not let back in");
                return;
            }
            // The report file is per slot, and the host waits for this one.
            if (NetManager.OwnSlot != LateSlot) { Abort("rejoined", $"slot {NetManager.OwnSlot}, expected {LateSlot}"); return; }
            _host.Pass("rejoined", $"slot {NetManager.OwnSlot}");
            _cameBack = true;
            Enter(Phase.Compare, now);
        }

        private static readonly Dictionary<string, ReadBehind> Files = new Dictionary<string, ReadBehind>();

        private static string ReadFile(string path)
        {
            if (!Files.TryGetValue(path, out ReadBehind file)) Files[path] = file = new ReadBehind(path);
            return file.Read();
        }

        // ---- what the shelves read ----

        private static List<ItemStoreItem> Relics() => InPlaceOrder(SceneThings.All<ItemStoreItem>()
            .Where(r => !r.usePlatinumCost && !r.cursedOnly));

        // Without those that change the shop themselves when bought.
        private static List<ItemStoreItem> PlainRelics() => Relics().FindAll(r =>
            r.ID != StoreRestock.staticID && r.ID != HealRestock.staticID && r.ID != RelicDiscount.staticID);

        private static List<SkillStoreItem> Cards() => InPlaceOrder(SceneThings.All<SkillStoreItem>()
            .Where(c => !c.usePlatinumCost && !c.isShufflerItem));

        // The game puts up a new one only for a potion that a seller sold (HealRestock.OnBuyEvent). One that stood in a room by itself, for 75, was
        // bought here, and no new one came (store-stock 2026-12-30_18-02-59: 1 of 2 potions).
        private static bool Sellers(HealStoreItem potion) => potion.parentNpc != null && potion.allowRestock;

        private static List<HealStoreItem> Potions() =>
            InPlaceOrder(SceneThings.All<HealStoreItem>());

        private static List<T> InPlaceOrder<T>(IEnumerable<T> stores) where T : StoreItem =>
            stores.OrderBy(s => s.transform.position.x).ThenBy(s => s.transform.position.y).ToList();

        private static List<string> Shelves()
        {
            List<string> all = SceneThings.All<StoreItem>().Select(s => Shelf(s)).ToList();
            all.Sort(string.CompareOrdinal);
            return all;
        }

        // The shuffler turns its cards over all the time, and has a test of its own.
        private static List<string> Look()
        {
            List<string> look = Shelves().ConvertAll(shelf => RoomSweepPlan.Line(shelf, 0f, 0f)); // their places are in the words
            foreach (StoreItem store in SceneThings.All<StoreItem>())
                if (!(store is SkillStoreItem card && card.isShufflerItem)) ShelfLook.AddPictures(look, "shop", store);
            foreach (PriceMarker tag in SceneThings.All<PriceMarker>()) ShelfLook.AddTag(look, "shop", tag);
            return look;
        }

        // Taken from what is drawn, not from the fields behind it.
        private static string Shelf(StoreItem s)
        {
            Vector3 at = s.transform.position;
            string price = s.priceMarker != null ? s.priceMarker.GetText() : "no tag";
            string icon = s.itemSpriteRenderer != null && s.itemSpriteRenderer.sprite != null
                ? s.itemSpriteRenderer.sprite.name : "no icon";
            var top = (UnityEngine.UI.Text?)TopText.GetValue(s);
            string label = top != null ? top.text : "";
            // A card once stayed at size 0 on a guest: nothing to see, and no place in front of it (rooms-lightning-1 2026-12-27_22-52-11).
            return string.Format(CultureInfo.InvariantCulture, "{0} {1:F1},{2:F1} size {7:F1} '{3}' {4} {5} {6}",
                s.GetType().Name, at.x, at.y, s.itemText.text, icon, price, label, s.transform.lossyScale.x).Replace('\n', ' ').Trim();
        }

        private static string OneLine(IEnumerable<string> shelves) => string.Join(" / ", shelves.ToArray());
    }
}
#endif
