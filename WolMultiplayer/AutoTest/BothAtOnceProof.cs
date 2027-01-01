#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // both-at-once, both-at-once-versus (3 instances): two players reach for the same thing at the same moment. Each presses on its own computer by one
    // clock, so on its own screen each is first: a guest takes it at once, and the host's word says later who got it.
    //   <thing>-<who>-<who>[-first|-second]
    //     crate, barrel   both strike it with the plain arcana, one from each side
    //     chest           the same; its loot comes out once, on the host
    //     orb             both are hurt and run to it
    //     coin, gem       it falls between them as they run to each other
    //     relic, card     both stand at it and press the button. In versus only the card of an arcana: nothing else lies in an arena
    //     shelf           both press the button at one relic for sale, with gold for two: one of them has it, for one price
    //     shelves         each at a shelf of its own, gold for both: both have theirs, for two prices
    //     lastgold        the same with gold for one: one is sold, the other still stands
    //     restock         as shelf, with gold for many, and two wizards carry the relic that fills a shelf again: the slower one, whose player saw
    //                     only what is sold, buys nothing, and one new shelf stands there. Without the fix: in NpcOwnershipPatch.StoreBuyPrefix leave
    //                     out PressedForOthers: 'the purse has ... gold more'; in SharedRelics.IsFirst return true: 2 shelves on the host
    //     exit            both stand at the exit of a boss room and press: it closes once, and everybody is in the same scene, one tier further. It
    //                     ends the room, so it comes last, and only for host with guest and guest with guest, both at the same moment.
    //                     The game's own portalEntered keeps it from closing twice; without it the tier would be two further. Without the fix: in
    //                     ExitPortalSync.ClosePostfix "return;": 'closed 0' on both guests
    //     first, second   the first one named is that much ahead or behind (LeadSec)
    // Afterwards all three screens have to show the same: the thing is gone, one wizard has it (or is healed), the purse has it once, and a barrel went
    // off at one place. The glow of an orb has to be seen on the wizard that was healed, on every screen.
    //   a-guest-was-too-late   co-op: at least once a guest had taken a thing on its own screen that the host gave to the other one.
    //                          Without that the run has shown nothing
    // Without the fix (FloorLootSync.GuestReceive, "stays = false" in place of GoesTo): orb-*, coin-* and gem-* fail in those steps, the thing went to the wrong wizard there.
    // With latency= in the suite that happens in nearly every step.
    // chest-*: without _counts.Includes in PropSync.BreakReported and _known and _counts in Find (either is enough) the loot comes out twice.
    // barrel-guest-guest2: with allyContact set for every report in PropSync.BreakReported a barrel that a blow set off can have loot, which it has not in the game itself.
    // shelf-*: with "return true" in NpcOwnershipPatch.Executes each screen sells to whoever pressed first there.
    // Not here: the cursed relic of the hub (plat-store).
    [Scenario("both-at-once", 0)]
    [Scenario("both-at-once-versus", 1)]
    internal sealed class BothAtOnceProof : SweepSession, IAutoTestScenario
    {
        private enum Thing { Crate, Barrel, Chest, Orb, Coin, Gem, Relic, Card, Shelf, Shelves, LastGold, Restock }

        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Arcana = "UseWaterBounce", Dash = "Dash";
        private const string Interact = "Interact", Strike = "Skill0", Ready = "ready";
        private const int Third = 2, MostHurt = 2; // hurt to half of its health
        private const float StrikeFrom = 1.2f, RunFrom = 2f, TakeFrom = 0.35f; // from the thing, on each side
        private const float AwayFrom = 4.5f;      // the one who only looks on: a barrel's blast reaches 2.25
        private const float Near = 0.3f, AtIt = 0.15f, SamePlace = 1f;
        private const float LeadSec = 0.05f;      // six frames at 120
        private const float StartSec = 0.7f;      // until then the order has reached every screen
        private const float RunSec = 1f, TapSec = 0.06f;
        private const float ReadySec = 12f, EndSec = 5f;
        private const float SettleSec = 2f;       // longer than a guest waits for the host's word before it puts a thing back (1.5 s)
        private const float LookEverySec = 0.1f;
        private const float NextPlace = 0.4f;     // from step to step, so that no crate stands where the one before it broke
        private const int CoinWorth = 1;
        private const int Price = 10, Purse = 25, LittleGold = 15, MuchGold = 5000; // enough for two, for one, and for whatever comes next
        private const float ShelfApart = 6f;      // so that nobody is at both
        private const float ShelfRollsSec = 0.3f; // its Start picks a relic at random; then it gets the one of the test
        private const float ToldSec = 0.5f;       // the host's goods are on every guest before their shelves are
        private const float ChestStandsSec = 1.5f; // it comes down from above for a second

        private static readonly string Relic = DoctorVial.staticID;
        private static readonly string Second = IgnorePits.staticID; // on the other shelf; there are no pits here
        private static readonly FieldInfo Shoppers = AccessTools.Field(typeof(StoreItem), "shoppers"), OnShelf = AccessTools.Field(typeof(ItemStoreItem), "itemID");

        private static readonly string Refills = StoreRestock.staticID;

        private static bool IsProp(Thing thing) => thing <= Thing.Chest;
        private static bool IsSold(Thing thing) => thing >= Thing.Shelf;
        private static int ShelvesOf(Thing thing) => IsOneShelf(thing) ? 1 : IsSold(thing) ? 2 : 0;
        private static bool IsOneShelf(Thing thing) => thing == Thing.Shelf || thing == Thing.Restock;

        // Every screen: the present step.
        private Thing _thing;
        private readonly int[] _pair = new int[2];
        private Vector2 _middle;
        private DateTime _at = DateTime.MaxValue; // when this screen's player acts
        private Destructible? _prop;
        private Vector2 _last;
        private bool _broke, _seen, _pressed, _down;
        private float _nextLook, _releaseAt;
        private int _endsBefore, _ownBefore, _gemsBefore, _glowed;
        private BossRoomEventHandler? _room;

        private readonly ItemStoreItem?[] _shelves = new ItemStoreItem?[2];
        private string _lacks = ""; // what a shelf of this screen is still waiting for
        private bool _stocked; // the shelves have been there with the goods of the test
        private float _armedAt;

        // Host
        private int _tooLate, _steps;
        private static int _loots, _goldOut, _gemsOut; // what came out of a chest or a prop: how often, and how much. A crate has 2 gold one time in twenty

        public BothAtOnceProof(IScenarioHost test, int versus) : base(test, versus == 1)
        {
            GuestClaims.BelieveAll = true; // every wizard gives itself arcana
            InputCapture.SetScriptedProvider(Poll);
        }

        protected override string? CannotRun => Guests == 2 ? null : "this test needs exactly two guests";

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Bell();
            yield return Until("wizards-free", 30f, () => Party().All(slot => Wizard(slot) != null && IsFree(Wizard(slot))) && (Versus || _room != null));
            Vector2 middle = SpellSweepProof.OpenPlace(Versus ? ((Vector2)Wizard(0).transform.position + (Vector2)Wizard(Guest).transform.position) / 2f
                : (Vector2)_room!.transform.Find("BossSpawnPosition").position);
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(LootManager), "DropLoot", new[] { typeof(string), typeof(Vector2) }),
                postfix: new HarmonyMethod(typeof(BothAtOnceProof), nameof(CountLoot)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(LootManager), "DropGold"), postfix: new HarmonyMethod(typeof(BothAtOnceProof), nameof(CountGold)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(LootManager), "DropPlat"), postfix: new HarmonyMethod(typeof(BothAtOnceProof), nameof(CountGems)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Destructible), "OnTriggerEnter2D"), prefix: new HarmonyMethod(typeof(BothAtOnceProof), nameof(Bumps)),
                postfix: new HarmonyMethod(typeof(BothAtOnceProof), nameof(Bumped)));
            HealRoll.TestRoll = HealRoll.Plain; // the host's dice: a doubled heal would fill both alike
            foreach (Thing thing in Enum.GetValues(typeof(Thing)))
            {
                if (Versus && thing != Thing.Card) continue;
                foreach (float lead in new[] { 0f, LeadSec, -LeadSec }) yield return Only(NameOfStep(thing, 0, Guest, lead), () => Step(thing, 0, Guest, lead, middle));
                yield return Only(NameOfStep(thing, Guest, Third, 0f), () => Step(thing, Guest, Third, 0f, middle));
            }
            HealRoll.TestRoll = null;
            if (Versus) yield break; // no exit there
            if (Test.OnlySome) yield break; // the exits load floors, one after the other
            yield return Leave(0, Guest, middle);
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => Party().All(slot => Wizard(slot) != null && IsFree(Wizard(slot))) && _room != null);
            yield return Leave(Guest, Third, middle);
        }

        // -- The exit, every screen --------------------------------------------------------------

        private static readonly FieldInfo ExitPrefab = AccessTools.Field(typeof(BossRoomEventHandler), "exitPortalPrefab"),
            AtExit = AccessTools.Field(typeof(NextLevelLoader), "player");
        private const float LoadSec = 90f;
        private static int _exits, _pressFrame, _otherFrame;
        private static bool _countsExits;
        private ExitPortal? _exit;
        private bool _leaving;

        private static void CountExit() => _exits++;

        private IEnumerator Leave(int one, int other, Vector2 middle)
        {
            string name = $"exit-{NameOf(one)}-{NameOf(other)}";
            var pair = new[] { one, other };
            int tier = GameController.tierCount;
            foreach (int slot in Party())
            {
                MomentHooks.BringBack(slot);
                Vector2 at = slot != one && slot != other ? middle + AwayFrom * Vector2.down : middle + TakeFrom * (slot == one ? Vector2.left : Vector2.right);
                at = HostPlaces.Put(Wizard(slot), at);
                Wizard(slot).lastCheckpoint = at;
                Say.PlacedAt[slot] = at;
                Say.Placed[slot]++;
            }
            Order("arm"); // a new number
            Order("exit", one.ToString(), other.ToString(), Text(middle.x), Text(middle.y));
            bool AllReady() => HostSays(Ready) && GuestSays() == Ready && GuestSays(Third) == Ready;
            yield return Within(ReadySec, AllReady);
            bool ready = AllReady();
            _pressFrame = _otherFrame = -1;
            _leaving = true;
            // No summary: it would wait for the host's button.
            if (_exit != null) _exit.GetComponentInChildren<NextLevelLoader>().showLevelSummary = false;
            string start = DateTime.UtcNow.AddSeconds(StartSec).Ticks.ToString();
            Order("go", start, start);
            yield return Within(LoadSec, () => SceneManager.GetActiveScene().name != RoomScene && EverybodyIn(SceneManager.GetActiveScene().name));
            yield return Wait(SettleSec);
            _leaving = false;
            Order("exit-look");
            yield return Within(EndSec, () => GuestSays() != "" && GuestSays(Third) != "");
            string host = TellExit(), due = $"{SceneManager.GetActiveScene().name}, tier {tier + 1}, closed 1";
            bool good = ready && SceneManager.GetActiveScene().name != RoomScene && host == due && GuestSays() == due && GuestSays(Third) == due;
            string apart = _pressFrame < 0 ? "no press was seen on the host" : _otherFrame < 0 ? "the second press came after it had closed" : $"the presses met {_otherFrame - _pressFrame} frames apart on the host";
            string detail = $"{(ready ? "" : "not everybody was ready; ")}host: {host}, guest: {GuestSays()}, other guest: {GuestSays(Third)}, expected {due}; {apart}";
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private static string TellExit() => $"{SceneManager.GetActiveScene().name}, tier {GameController.tierCount}, closed {_exits}";

        // Host: in which frames the two presses reach the wizards.
        private void WatchExit()
        {
            if (!_leaving || GameController.playerScripts == null) return;
            foreach (int slot in _pair)
            {
                var wizard = Wizard(slot);
                if (wizard == null || wizard.inputDevice == null || !wizard.inputDevice.GetButtonDown(Interact)) continue;
                if (_pressFrame < 0) _pressFrame = Time.frameCount;
                else _otherFrame = _otherFrame < 0 ? Time.frameCount : _otherFrame;
            }
        }

        private void ArmExit(string[] order)
        {
            if (!_countsExits)
            {
                _countsExits = true;
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ExitPortal), "Close"), postfix: new HarmonyMethod(typeof(BothAtOnceProof), nameof(CountExit)));
            }
            _exits = 0;
            _thing = Thing.Relic; // the button
            _pair[0] = int.Parse(order[2]);
            _pair[1] = int.Parse(order[3]);
            _middle = new Vector2(Number(order[4]), Number(order[5]));
            _at = DateTime.MaxValue;
            _exit = _room == null ? null : ((GameObject)UnityEngine.Object.Instantiate((GameObject)ExitPrefab.GetValue(_room), _middle, Quaternion.identity)).GetComponent<ExitPortal>();
        }

        // It is open, and whoever of the two sits here is the one it listens to on this screen.
        private bool ExitIsReady()
        {
            var loader = _exit == null ? null : _exit.GetComponentInChildren<NextLevelLoader>();
            var at = loader == null ? null : AtExit.GetValue(loader) as Player;
            return at != null && (Array.IndexOf(_pair, InputCapture.LocalSlot) < 0 || at == Own);
        }

        private static void CountLoot() => _loots++;

        private static bool _bumped; // a wizard ran into the barrel on this screen, by the game's own look

        private static void Bumps(bool ___allyContact, out bool __state) => __state = ___allyContact;
        private static void Bumped(Destructible __instance, bool ___allyContact, bool __state) => _bumped |= __instance is ExplosiveBarrel && ___allyContact && !__state;

        private static void CountGold(int __1) => _goldOut += __1;
        private static void CountGems(int __1) => _gemsOut += __1;

        private static float From(Thing thing) => IsProp(thing) ? StrikeFrom : ShelvesOf(thing) == 2 ? ShelfApart / 2f - TakeFrom
            : IsOneShelf(thing) || thing == Thing.Relic || thing == Thing.Card ? TakeFrom : RunFrom;

        private static Vector2 ShelfAt(Thing thing, int i, Vector2 middle) => middle + (ShelvesOf(thing) == 2 ? (i - 0.5f) * ShelfApart : 0f) * Vector2.right;

        private static Vector2 PlaceOf(int slot, int[] pair, Thing thing, Vector2 middle) =>
            slot != pair[0] && slot != pair[1] ? middle + AwayFrom * Vector2.down
            : middle + (IsSold(thing) ? HostPlaces.FromShelf : Vector2.zero) + From(thing) * (slot == pair[0] ? Vector2.left : Vector2.right);

        private static string NameOfStep(Thing thing, int one, int other, float lead) =>
            $"{thing.ToString().ToLowerInvariant()}-{NameOf(one)}-{NameOf(other)}{(lead > 0f ? "-first" : lead < 0f ? "-second" : "")}";

        public override Func<IEnumerable<string>> StepNames => () => Enum.GetValues(typeof(Thing)).Cast<Thing>().Where(thing => !Versus || thing == Thing.Card)
            .SelectMany(thing => new[] { 0f, LeadSec, -LeadSec }.Select(lead => NameOfStep(thing, 0, Guest, lead)).Concat(new[] { NameOfStep(thing, Guest, Third, 0f) }));

        private IEnumerator Step(Thing thing, int one, int other, float lead, Vector2 middle)
        {
            _steps++;
            // Shelves always at the same place: StoreStockSync knows one by it.
            if (!IsSold(thing)) middle += (_steps % 9 - 4) * NextPlace * Vector2.up;
            var pair = new[] { one, other };
            string name = NameOfStep(thing, one, other, lead);
            if (Versus && !Arena.RoundRunning) yield return Bell();
            foreach (var left in SceneThings.All<PickupItem>())
                if (IsIt(thing, left) || !Versus && left.gameObject.activeSelf) left.Disable(); // of a step that failed, or out of a chest
            var refillers = thing == Thing.Restock ? new[] { one, 3 - one - other } : new int[0];
            foreach (int slot in Party())
            {
                MomentHooks.BringBack(slot);
                FoundRelic.Only(slot, refillers.Contains(slot) ? Refills : "", Relic, Second, Refills);
                Vector2 at = PlaceOf(slot, pair, thing, middle);
                at = HostPlaces.Put(Wizard(slot), at);
                Wizard(slot).lastCheckpoint = at;
                Say.PlacedAt[slot] = at;
                Say.Placed[slot]++;
            }
            if (thing == Thing.Orb) foreach (int slot in pair) Wizard(slot).health.CurrentHealthValue /= MostHurt;
            _bumped = false;
            Order("arm", ((int)thing).ToString(), one.ToString(), other.ToString(), Text(middle.x), Text(middle.y));
            bool AllReady() => HostSays(Ready) && GuestSays() == Ready && GuestSays(Third) == Ready;
            yield return Within(ReadySec, AllReady);
            bool ready = AllReady();
            // Only now: a wizard that still stood in the middle on its own screen, from the step before, would take it there.
            if (thing == Thing.Orb) Lay(FloorDropKind.Health, middle, "");
            if (thing == Thing.Relic) Lay(FloorDropKind.Relic, middle, Relic);
            if (thing == Thing.Card) Lay(FloorDropKind.Skill, middle, Arcana);
            if (IsSold(thing))
            {
                Player.goldWallet.balance = thing == Thing.LastGold ? LittleGold : thing == Thing.Restock ? MuchGold : Purse;
                yield return PutUp();
            }
            Order("lies", Player.goldWallet.balance.ToString());
            yield return Within(ReadySec, AllReady);
            ready &= AllReady();
            var before = Party().Select(slot => Wizard(slot).health.CurrentHealthValue).ToArray();
            _loots = _goldOut = _gemsOut = 0;
            int gold = Player.goldWallet.balance, gems = Player.platWallet.balance;

            DateTime start = DateTime.UtcNow.AddSeconds(StartSec);
            Order("go", start.AddSeconds(-lead).Ticks.ToString(), start.Ticks.ToString());
            yield return Wait(StartSec);
            if (thing == Thing.Coin || thing == Thing.Gem) Lay(thing == Thing.Coin ? FloorDropKind.Gold : FloorDropKind.Platinum, middle, "");
            // What was in it flies to the wizards first.
            if (IsProp(thing)) yield return Within(EndSec, () => IsGone && !SceneThings.All<PickupItem>().Any(IsMoney));
            yield return Within(EndSec, () => IsGone && Party().All(slot => IsFree(Wizard(slot))));
            yield return Wait(SettleSec);
            Order("look");
            yield return Within(EndSec, () => GuestSays() != "" && GuestSays(Third) != "");

            var says = new[] { new Seen(Tell()), new Seen(GuestSays()), new Seen(GuestSays(Third)) };
            var wrong = new List<string>();
            if (!ready) wrong.Add("not everybody was ready" + (IsSold(thing) ? $" (the host's shelves: {_lacks})" : ""));
            var host = says[0];
            for (int i = 0; i < says.Length; i++)
            {
                string on = i == 0 ? " on the host" : " on guest " + i;
                if (says[i].Raw == "")
                {
                    wrong.Add("no answer" + on);
                    continue;
                }
                if (says[i]["gone"] != "1") wrong.Add("it is still there" + on);
                foreach (string what in new[] { "health", "gold", "gems", "relic", "second", "card", "ends", "lying", "shelves", "goods" })
                    if ((what != "ends" || !IsProp(thing)) // each coin out of a prop goes to whoever is nearest on that screen
                        && says[i][what] != host[what]) wrong.Add($"{what}: {says[i][what]}{on}, {host[what]} on the host");
                if (thing == Thing.Barrel && Vector2.Distance(says[i].Place, host.Place) > SamePlace) wrong.Add($"it went off at {says[i]["at"]}{on}, at {host["at"]} on the host");
            }
            string got = "";
            if (thing == Thing.Orb)
            {
                var healed = Party().Where(slot => Wizard(slot).health.CurrentHealthValue > before[slot]).ToList();
                got = string.Join("+", healed.Select(slot => slot.ToString()).ToArray());
                foreach (int slot in healed)
                    for (int i = 0; i < says.Length; i++)
                        if (says[i].Raw != "" && (int.Parse(says[i]["glow"]) & 1 << slot) == 0) wrong.Add($"no glow on the healed wizard {slot} on {(i == 0 ? "the host" : "guest " + i)}");
            }
            if (thing == Thing.Coin || thing == Thing.Gem) got = host["ends"];
            if (thing == Thing.Relic) got = host["relic"];
            if (thing == Thing.Card) got = host["card"];
            if (IsSold(thing))
            {
                // Shelves in the order of the pair: the first has the vial.
                string vial = host["relic"], second = host["second"];
                got = vial + (vial != "" && second != "" ? "+" : "") + second;
                bool right = IsOneShelf(thing) ? second == "" && (vial == one.ToString() || vial == other.ToString())
                    : thing == Thing.Shelves ? vial == one.ToString() && second == other.ToString()
                    : vial == one.ToString() && second == "" || vial == "" && second == other.ToString();
                if (!right) wrong.Add($"the wrong things were sold: the first to '{vial}', the second to '{second}'");
            }
            else if (IsProp(thing))
            {
                got = $"loot {_loots}, {_goldOut} gold and {_gemsOut} gems in it";
                // A barrel has none, unless a wizard bumped into it.
                if (_loots > 1 || _loots == 0 && thing != Thing.Barrel) wrong.Add($"its loot came out {_loots} times");
                if (_loots > 0 && thing == Thing.Barrel && !_bumped) wrong.Add("a barrel that nobody bumped into had loot");
            }
            if (!IsProp(thing) && !IsSold(thing) && got != one.ToString() && got != other.ToString()) wrong.Add($"one of the two should have it, but it went to '{got}'");
            int paid = Player.goldWallet.balance - gold, dug = Player.platWallet.balance - gems;
            int due = IsProp(thing) ? _goldOut : thing == Thing.Coin ? CoinWorth : thing == Thing.Shelves ? -2 * Price : IsSold(thing) ? -Price : 0;
            int dueGems = IsProp(thing) ? _gemsOut : thing == Thing.Gem ? 1 : 0;
            if (paid != due || dug != dueGems) wrong.Add($"the purse has {paid} gold and {dug} gems more, not {due} and {dueGems}");

            var tooLate = pair.Where(slot => slot != 0 && says[slot].Raw != "" && says[slot]["own"] != "0" && got != slot.ToString()).ToArray();
            if (!IsProp(thing) && tooLate.Length > 0) _tooLate++;
            string detail = (!IsProp(thing) ? $"wizard {got} has it" : "broken, " + got) + ", " + string.Join(" / ", says.Select(s => s.Raw).ToArray())
                + (!IsProp(thing) && tooLate.Length > 0 ? $"; guest {string.Join("+", tooLate.Select(s => s.ToString()).ToArray())} had taken it on its own screen" : "");
            int answers = says.Count(s => s.Raw != "");
            if (wrong.Count == 0 && answers > 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", wrong.ToArray())} ({detail})");
        }

        // Host: the shelves of this step, as a shop has them. The guests put up theirs when they are told that these are there.
        private IEnumerator PutUp()
        {
            for (int i = 0; i < ShelvesOf(_thing); i++) _shelves[i] = NewShelf(i);
            yield return Wait(ShelfRollsSec);
            for (int i = 0; i < ShelvesOf(_thing); i++)
            {
                var shelf = _shelves[i];
                if (shelf == null) { Test.Note("no-shelf", "it found nothing to sell and is gone"); continue; }
                OnShelf.SetValue(shelf, i == 0 ? Relic : Second);
                shelf.isOnSale = false;
                shelf.costStat.Initialize(Price, true);
            }
            yield return Wait(ToldSec);
        }

        private ItemStoreItem NewShelf(int i) =>
            UnityEngine.Object.Instantiate(ItemStoreItem.Prefab, ShelfAt(_thing, i, _middle), Quaternion.identity).GetComponent<ItemStoreItem>();

        private static void Lay(FloorDropKind kind, Vector2 at, string id)
        {
            var item = FoundRelic.Drop((ItemSpawner.PoolType)(byte)kind, at, id, flies: false);
            if (item is Gold coin) coin.SetValue(CoinType.Bronze);
        }

        // What one screen says: name=value, parted by semicolons.
        private sealed class Seen
        {
            internal readonly string Raw;
            private readonly Dictionary<string, string> _all;

            internal Seen(string raw)
            {
                Raw = raw;
                _all = raw.Split(';').Select(part => part.Split('=')).Where(part => part.Length == 2).ToDictionary(part => part[0], part => part[1]);
            }

            internal string this[string what] => _all.TryGetValue(what, out string value) ? value : "?";

            internal Vector2 Place
            {
                get
                {
                    var at = this["at"].Split(',');
                    return at.Length == 2 ? new Vector2(Number(at[0]), Number(at[1])) : Vector2.zero;
                }
            }
        }

        private static string Text(float value) => value.ToString("F2", CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        // -- Every screen ------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (!Versus && _room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
            Watch();
            if (Test.IsHostRole) WatchExit();
        }

        private static bool IsIt(Thing thing, PickupItem item) => thing == Thing.Orb ? item is HealthPowerup : thing == Thing.Relic ? item is ItemDrop relic && relic.itemID == Relic
            : thing == Thing.Card ? item is SkillDrop card && card.skillID == Arcana : thing == Thing.Coin ? item is Gold : thing == Thing.Gem && item is Platinum;

        private bool LiesHere() => SceneThings.All<PickupItem>().Any(item => IsIt(_thing, item) && Vector2.Distance(item.transform.position, _middle) < 1f);

        private static bool IsMoney(PickupItem item) => item is Gold || item is Platinum;

        private int Standing => _thing == Thing.Restock ? InPlace().Count : _shelves.Count(shelf => shelf != null);

        // What was put up again is another object on the host, and the same one on a guest.
        private List<ItemStoreItem> InPlace() =>
            SceneThings.All<ItemStoreItem>().Where(shelf => Vector2.Distance(shelf.transform.position, _middle) < SamePlace).ToList();

        private string Goods => _thing == Thing.Restock ? string.Join("+", InPlace().Select(shelf => shelf.ID).ToArray()) : "";

        // The goods of the test are on it, at their price, and the wizard of this side is served there.
        private bool IsStocked(int i)
        {
            var shelf = _shelves[i];
            if (shelf == null)
            {
                _lacks += $"shelf {i} is not there. ";
                if (!Test.IsHostRole) _shelves[i] = NewShelf(i); // the one before showed what an earlier step had sold
                return false;
            }
            var at = (List<Player>)Shoppers.GetValue(shelf);
            bool stocked = shelf.gameObject.activeInHierarchy && shelf.ID == (i == 0 ? Relic : Second) && shelf.Cost == Price
                && (IsOneShelf(_thing) ? _pair.All(slot => at.Contains(Wizard(slot))) : at.Contains(Wizard(_pair[i])));
            if (!stocked) _lacks += $"shelf {i} has {shelf.ID} for {shelf.Cost}, at it {string.Join("+", at.Select(wizard => wizard.playerID.ToString()).ToArray())}. ";
            return stocked;
        }

        // Also once its object is gone: an opened chest is taken away by the end of its own animation, 0.67 s after the blow.
        private bool IsBroken => !ReferenceEquals(_prop, null) && _prop.destroyed;

        // A coin plays its last picture for a moment after it was taken, so for that one the word counts.
        private bool IsGone => IsSold(_thing) ? _stocked && Standing == (_thing == Thing.LastGold || _thing == Thing.Restock ? 1 : 0) && Goods != Relic
            : _thing == Thing.Crate || _thing == Thing.Chest ? IsBroken
            : _thing == Thing.Barrel ? _broke && (_prop == null || _prop.destroyed)
            : _thing == Thing.Coin || _thing == Thing.Gem ? FloorLootSync.CoinEnds.Count > _endsBefore : !LiesHere();

        // Every frame: a barrel is gone when it is asked for, and a glow lasts for a moment only.
        private void Watch()
        {
            if (_prop != null)
            {
                _last = _prop.transform.position;
                _broke |= _prop.destroyed || _prop.fsm != null && _prop.fsm.currentStateName == "Dead";
            }
            if (_thing != Thing.Orb || !_seen || GameController.playerScripts == null) return;
            string glow = HealthPowerup.EffectPrefab.name;
            for (int slot = 0; slot <= Third; slot++)
            {
                var wizard = Wizard(slot);
                if (wizard == null) continue;
                foreach (Transform part in wizard.transform)
                    if (part.name.StartsWith(glow, StringComparison.Ordinal)) _glowed |= 1 << slot;
            }
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Enumerable.Range(0, 3).Any(slot => Wizard(slot) == null)) return;
            switch (order[1])
            {
                case "arm":
                    if (order.Length < 7) return; // only a new number, for the exit
                    if (isNew) Arm(order);
                    if (_seen || now < _nextLook) return;
                    _nextLook = now + LookEverySec;
                    if (!IsReady()) return;
                    _seen = true;
                    Answer(order, Ready);
                    break;
                case "exit":
                    if (isNew) ArmExit(order);
                    if (ExitIsReady()) Answer(order, Ready);
                    break;
                case "exit-look":
                    if (isNew && !Test.IsHostRole) Answer(order, TellExit());
                    break;
                case "lies":
                    if (now < _nextLook) return;
                    _nextLook = now + LookEverySec;
                    if (IsSold(_thing))
                    {
                        bool all = true;
                        _lacks = "";
                        for (int i = 0; i < ShelvesOf(_thing); i++) all &= IsStocked(i);
                        if (!all || Player.goldWallet.balance.ToString() != order[2]) return;
                        _stocked = true;
                        Answer(order, Ready);
                    }
                    else if (IsProp(_thing) || _thing == Thing.Coin || _thing == Thing.Gem || LiesHere()) Answer(order, Ready);
                    break;
                case "go":
                    if (isNew)
                    {
                        _endsBefore = FloorLootSync.CoinEnds.Count;
                        _ownBefore = OwnTaken;
                        _gemsBefore = Player.platWallet.balance;
                        int mine = Array.IndexOf(_pair, InputCapture.LocalSlot);
                        _pressed = false;
                        _at = mine < 0 ? DateTime.MaxValue : new DateTime(long.Parse(order[2 + mine]), DateTimeKind.Utc);
                    }
                    break;
                case "look":
                    if (!isNew) break;
                    _at = DateTime.MaxValue;
                    if (!Test.IsHostRole) Answer(order, Tell());
                    break;
            }
        }

        // What this screen's own wizard took or broke before the host had said so.
        private static int OwnTaken => FloorLootSync.StatPredicted + PropSync.StatOwn;

        private void Arm(string[] order)
        {
            _thing = (Thing)int.Parse(order[2]);
            _pair[0] = int.Parse(order[3]);
            _pair[1] = int.Parse(order[4]);
            _middle = new Vector2(Number(order[5]), Number(order[6]));
            _seen = _broke = _stocked = false;
            _lacks = "";
            _armedAt = Time.unscaledTime;
            for (int i = 0; i < _shelves.Length; i++)
            {
                if (_shelves[i] != null) UnityEngine.Object.Destroy(_shelves[i]!.gameObject);
                _shelves[i] = null;
            }
            foreach (var refilled in SceneThings.All<ItemStoreItem>()) UnityEngine.Object.Destroy(refilled.gameObject);
            _glowed = 0;
            _nextLook = 0f;
            _at = DateTime.MaxValue;
            if (_prop != null) UnityEngine.Object.Destroy(_prop.gameObject);
            _prop = null;
            if (_thing == Thing.Crate) _prop = UnityEngine.Object.Instantiate(Icicle.Prefab, _middle, Quaternion.identity, Level.levelContainer).GetComponent<Destructible>();
            if (_thing == Thing.Barrel)
                _prop = ((GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Destructibles/ExplosiveBarrel.prefab"), _middle, Quaternion.identity,
                    Level.levelContainer)).GetComponent<Destructible>();
            if (_thing == Thing.Chest)
            {
                var chest = ((GameObject)UnityEngine.Object.Instantiate(TreasureChest.Prefab, _middle, Quaternion.identity, Level.levelContainer)).GetComponent<TreasureChest>();
                chest.lootTableName = "TreasureChest";
                chest.preventElemental = chest.preventMimic = true; // nothing to roll, so nothing is told of it
                _prop = chest;
            }
            // Room for the card, which would else push another arcana out.
            var slots = new RunArcana[PlayerConfig.SkillSlots];
            for (int i = 0; i < slots.Length; i++) slots[i].Id = i == 0 ? MomentTable.Plain : i == 1 ? Dash : "";
            PlayerConfigSync.GiveArcana(Own, slots, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        private bool IsReady()
        {
            for (int slot = 0; slot < 3; slot++)
            {
                var wizard = Wizard(slot);
                if (!IsFree(wizard) || Vector2.Distance(wizard.transform.position, PlaceOf(slot, _pair, _thing, _middle)) > Near) return false;
                if (wizard.inventory.ContainsItem(Relic) || wizard.inventory.ContainsItem(Second) || Has(wizard, Arcana) || !Has(wizard, MomentTable.Plain)) return false;
                if (wizard.inventory.ContainsItem(Refills) != (_thing == Thing.Restock && (slot == _pair[0] || slot == Watcher))) return false;
                bool hurt = _thing == Thing.Orb && slot != Watcher;
                if (hurt != wizard.health.HealthPercentage < 1f) return false;
            }
            if (IsProp(_thing))
            {
                if (_thing == Thing.Chest && Time.unscaledTime - _armedAt < ChestStandsSec) return false;
                if (_prop == null || _prop.health == null || _prop.fsm == null || _prop.fsm.currentState == null) return false;
                _prop.health.CurrentHealthValue = 1; // whichever blow comes first breaks it
                return true;
            }
            return true;
        }

        private int Watcher => 3 - _pair[0] - _pair[1];

        private static bool Has(Player wizard, string arcana) => wizard.assignedSkills.Any(skill => skill != null && skill.skillID == arcana);

        private string Tell()
        {
            string Who(Func<Player, bool> has) => string.Join("+", Enumerable.Range(0, 3).Where(slot => has(Wizard(slot))).Select(slot => slot.ToString()).ToArray());
            string ends = string.Join("+", FloorLootSync.CoinEnds.Skip(_endsBefore).Select(end => end.Taker.ToString()).ToArray());
            return string.Join(";", new[]
            {
                "gone=" + (IsGone ? 1 : 0), "at=" + Text(_last.x) + "," + Text(_last.y),
                "health=" + string.Join("/", Enumerable.Range(0, 3).Select(slot => Wizard(slot).health.CurrentHealthValue.ToString()).ToArray()),
                "gold=" + Player.goldWallet.balance, "gems=" + (Player.platWallet.balance - _gemsBefore), // every player has their own
                "relic=" + Who(wizard => wizard.inventory.ContainsItem(Relic)), "card=" + Who(wizard => Has(wizard, Arcana)),
                "second=" + Who(wizard => wizard.inventory.ContainsItem(Second)), "shelves=" + Standing, "goods=" + Goods,
                "lying=" + (Versus ? "" : SceneThings.All<PickupItem>().Count(item => !IsMoney(item)).ToString()), // an arena has cards lying about
                "ends=" + ends, "glow=" + _glowed, "own=" + (OwnTaken - _ownBefore),
            });
        }

        private InputState Poll()
        {
            var state = new InputState();
            if (GameController.playerScripts == null || InputCapture.LocalSlot < 0 || Own == null) return state;
            bool left = _pair[0] == InputCapture.LocalSlot;
            state.AimVector = left ? Vector2.right : Vector2.left;
            float now = Time.unscaledTime;
            string button = IsProp(_thing) ? Strike : Interact;
            if (_down && now >= _releaseAt)
            {
                _down = false;
                state.ReleasedButtons.Add(button);
            }
            if (_down) state.HeldButtons.Add(button);
            double since = (DateTime.UtcNow - _at).TotalSeconds;
            if (_at == DateTime.MaxValue || since < 0.0) return state;
            if (_thing >= Thing.Orb && _thing <= Thing.Gem)
            {
                float way = _middle.x - Own.transform.position.x;
                if (since <= RunSec && Mathf.Abs(way) > AtIt) state.MoveVector = way > 0f ? Vector2.right : Vector2.left;
                return state;
            }
            if (_pressed) return state;
            _pressed = _down = true;
            _releaseAt = now + TapSec;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guests
            string detail = $"in {_tooLate} of {_steps} steps";
            if (Versus || Test.OnlySome) Test.Note("steps", _steps.ToString()); // a guest takes no card by itself there
            else if (_tooLate > 0) Test.Pass("a-guest-was-too-late", detail);
            else Test.Fail("a-guest-was-too-late", detail);
        }
    }
}
#endif
