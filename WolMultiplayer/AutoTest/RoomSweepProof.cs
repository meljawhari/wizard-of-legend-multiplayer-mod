#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // rooms-<area>-<half>: every room of the game once. The list is the game's own (RoomStub), so a new room cannot be
    // missing. The host's generator builds floors as always, but its lists hold the rooms that are still to come, and a
    // floor may have several treasure rooms.
    //   floor-<n>      the guest built the same: every room and hallway with all its colliders, everything placed on the
    //                  floor, every prop and every enemy, and every picture that does not move: which one, its colour, which
    //                  way it faces and its layer. Without the fix: take the line of Statue or of Railing out of SharedDice.Patch.
    //                  Also the relics and potions for sale with their pictures and price tags, and who stands there.
    //   room-<name>    what the room has of its own was set off, and both screens showed the same: its fight (gates, waves,
    //                  which enemies came, chest), the enemies that stand in it, its switches and traps, its props and
    //                  chests, all broken by the host's wizard. A won fight leaves no gate shut. In a shop every shelf can be
    //                  reached, shows the same goods and price, and both wizards stand at one. A room that is only a shape passes with its floor.
    //   gates-<name>   a room whose fight shuts gates: they were shut on both screens, and none is after the fight, on neither
    //   all-rooms      none of the part is left
    // The wizards take turns in setting things off. They take no damage. Not here: buying, talking (store and NPC
    // scenarios) and the exit's guardian (journey).
    [Scenario("rooms-ice-1", 0)]
    [Scenario("rooms-ice-2", 1)]
    [Scenario("rooms-earth-1", 2)]
    [Scenario("rooms-earth-2", 3)]
    [Scenario("rooms-fire-1", 4)]
    [Scenario("rooms-fire-2", 5)]
    [Scenario("rooms-air-1", 6)]
    [Scenario("rooms-air-2", 7)]
    [Scenario("rooms-lightning-1", 8)]
    [Scenario("rooms-lightning-2", 9)]
    internal sealed class RoomSweepProof : SweepSession, IAutoTestScenario
    {
        private const string Floor = "floor", Visit = "visit", Leave = "leave", Same = "same", Waiting = "waiting";
        private const float RoomDataSec = 60f;
        private const float SettleSec = 3f;         // Start of everything on a new floor
        private const float SameFloorSec = 60f;     // the guest builds it later than the host
        private const float FloorAgainSec = 1f;
        private const float BreaksSec = 0.5f;      // the word of it is on the guest's screen
        private const float WatchSec = 5f;
        private const float SetOffSec = 5f;
        private const float FightSec = 75f;
        private const float ShownSec = 1.5f;        // the least that an enemy is there for
        private const float StrikeEverySec = 0.5f;
        private const float SwitchSec = 3f;
        private const float BlowGapSec = 0.1f;
        private const float ChestSec = 3f;
        private const float SameSec = 8f;           // news still on its way
        private const float WizardRoom = 0.6f;      // free ground around a wizard
        private const float PausedSec = 1f;
        private const int Deadly = 99999;
        private const float LastDeathsSec = 0.5f; // a copy dies up to 0.3 s after the host's (LateAttack.LongestShortSec)
        private const int MostFloors = 14, MostBarren = 3; // barren: without a room that was still to come
        private const int LateRoom = 4;             // so many rooms before the last a room with one door is added
        private const int MostWords = 6;            // of a failed check

        private const string Breaks = "floor-breaks";

        private static RoomSweepProof? _running;

        private readonly int _part;
        private readonly StageFile _floorFile = new StageFile("room-sweep-floor");

        // Host
        private readonly HashSet<string> _wanted = new HashSet<string>();
        private readonly Dictionary<string, RoomStub> _stubs = new Dictionary<string, RoomStub>();
        private readonly Dictionary<string, Dictionary<MapDirections, List<RoomStub>>> _lists =
            new Dictionary<string, Dictionary<MapDirections, List<RoomStub>>>(); // as the game made them
        private int _expected, _visits, _attempt;
        private bool _building, _offered, _brokeOne;

        // Both copies
        private RoomWatch? _watch;
        private string _watchedStep = "";
        private float _nextLook, _pausedSince = -1f;

        public RoomSweepProof(IScenarioHost test, int part) : base(test, versus: false)
        {
            _part = part;
            _running = this;
            if (!test.IsHostRole) return;
            _floorFile.Clear();
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(LayoutGenerator), nameof(LayoutGenerator.SetGenerationVars)),
                postfix: new HarmonyMethod(typeof(RoomSweepProof), nameof(FloorBegins)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(LayoutGenerator), nameof(LayoutGenerator.GetAvailableRoom)),
                prefix: new HarmonyMethod(typeof(RoomSweepProof), nameof(BeforeRoom)),
                postfix: new HarmonyMethod(typeof(RoomSweepProof), nameof(AfterRoom)));
        }

        // -- Host: what the generator may choose from ---------------------------------------------

        private static bool IsAlone(RoomStub stub) => stub.type == RoomType.Misc || stub.type == RoomType.Party; // at most one on a floor

        private void ReadLists()
        {
            foreach (string field in new[] { nameof(LayoutGenerator.mainRoomDict), nameof(LayoutGenerator.mainFloorPlanDict), nameof(LayoutGenerator.mainHallwayDict), nameof(LayoutGenerator.mainEndRoomDict) })
            {
                _lists[field] = DictOf(field);
                foreach (var stub in _lists[field].Values.SelectMany(list => list)) _stubs[stub.name] = stub;
            }
            foreach (var stub in LayoutGenerator.mainMiscList) _stubs[stub.name] = stub;
            foreach (var stub in new[] { LayoutGenerator.startRoom, LayoutGenerator.exitRoom, LayoutGenerator.itemStoreRoom, LayoutGenerator.skillStoreRoom, LayoutGenerator.cursedStoreRoom, LayoutGenerator.partyRoom })
                _stubs[stub.name] = stub;
        }

        // The four lists of the generator by name.
        private static ref Dictionary<MapDirections, List<RoomStub>> DictOf(string field)
        {
            switch (field)
            {
                case nameof(LayoutGenerator.mainRoomDict): return ref LayoutGenerator.mainRoomDict;
                case nameof(LayoutGenerator.mainFloorPlanDict): return ref LayoutGenerator.mainFloorPlanDict;
                case nameof(LayoutGenerator.mainHallwayDict): return ref LayoutGenerator.mainHallwayDict;
                case nameof(LayoutGenerator.mainEndRoomDict): return ref LayoutGenerator.mainEndRoomDict;
                default: throw new ArgumentException(field);
            }
        }

        // Also when the game gives an attempt up and begins again.
        private static void FloorBegins()
        {
            if (_running == null || !_running._building) return;
            _running.Narrow();
        }

        private void Narrow()
        {
            _offered = false;
            Level.resetUsedRooms = false; // it would undo this
            LayoutGenerator.createdRoomsList.Clear();
            var coming = RoomSweepPlan.Offer(_wanted, ++_attempt).Select(name => _stubs[name]).ToList();
            if (_attempt > 1) Test.Note("floor-again", $"attempt {_attempt}, {coming.Count} of {_wanted.Count} rooms offered");
            if (coming.Count == 0)
            {
                foreach (var list in _lists) DictOf(list.Key) = list.Value;
                LayoutGenerator.availableMiscList = new List<RoomStub>(LayoutGenerator.mainMiscList);
                _offered = true;
                return;
            }
            // Each of these at most once. When none is left for a door, AfterRoom takes a floor plan.
            LayoutGenerator.mainRoomDict = Lists(nameof(LayoutGenerator.mainRoomDict), (door, all) =>
                coming.Where(s => !IsAlone(s) && s.type != RoomType.Hallway && ((s.optionalConnections | s.requiredConnections) & door) != 0).ToList());
            LayoutGenerator.mainHallwayDict = Lists(nameof(LayoutGenerator.mainHallwayDict), (door, all) => OrAll(all.Where(coming.Contains).ToList(), all));
            foreach (string field in new[] { nameof(LayoutGenerator.mainFloorPlanDict), nameof(LayoutGenerator.mainEndRoomDict) })
                DictOf(field) = Lists(field, (door, all) => OrAll(all.Where(s => !coming.Contains(s)).ToList(), all));
            LayoutGenerator.availableMiscList = LayoutGenerator.mainMiscList.Where(s => !coming.Contains(s)).ToList();
            LayoutGenerator.cursedRoomChance = 0f;
        }

        private static List<RoomStub> OrAll(List<RoomStub> some, List<RoomStub> all) => some.Count > 0 ? some : all;

        private Dictionary<MapDirections, List<RoomStub>> Lists(string field, Func<MapDirections, List<RoomStub>, List<RoomStub>> choose) =>
            _lists[field].ToDictionary(pair => pair.Key, pair => choose(pair.Key, pair.Value));

        private static void BeforeRoom()
        {
            if (_running == null || !_running._building) return;
            LayoutGenerator.treasureRoomCreated = false;
            if (_running._offered || LayoutGenerator.roomsRemaining > LateRoom) return;
            var alone = _running._wanted.OrderBy(name => name, StringComparer.Ordinal).Select(name => _running._stubs[name]).FirstOrDefault(IsAlone);
            if (alone == null) return;
            _running._offered = true;
            LayoutGenerator.priorityRoomGenList.Add(alone);
        }

        private static void AfterRoom(IntVec2 __0, MapDirections __1, bool __2, ref RoomStub? __result)
        {
            if (__result != null || __2 || _running == null || !_running._building) return;
            __result = LayoutGenerator.GetAvailableRoom(__0, __1, true);
        }

        // -- Host: the script ----------------------------------------------------------------------

        public override Func<IEnumerable<string>> StepNames => () => RoomSweepPlan.Part(RoomStub.LoadAll().Select(stub => stub.name).ToList(), _part).Select(name => "room-" + name).Concat(new[] { Breaks });

        public override string WhyNotOften => "a room comes only once";

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            Wizard(0).StartCoroutine(LayoutGenerator.LoadRoomData(Wizard(0)));
            yield return Until("room-data", RoomDataSec, () => LayoutGenerator.roomDataLoaded);
            ReadLists();
            var all = RoomStub.LoadAll().Select(stub => stub.name).ToList();
            foreach (string name in RoomSweepPlan.Part(all, _part))
            {
                if (!Test.Wants("room-" + name)) continue;
                _expected++;
                if (_stubs.ContainsKey(name)) _wanted.Add(name);
                else Test.Fail("room-" + name, "the generator does not know it");
            }
            Test.Note("rooms", $"{_expected} of {all.Count} in this part");

            for (int floor = 1, barren = 0; (_wanted.Count > 0 || floor == 1 && Test.Wants(Breaks)) && floor <= MostFloors && barren < MostBarren; floor++)
            {
                yield return Build();
                yield return CompareFloor(floor);
                int before = _wanted.Count;
                for (int i = 0; i < Level.GridRoomTupleList.Count; i++)
                    if (_wanted.Remove(Level.GridRoomTupleList[i].Second.name)) yield return VisitRoom(i);
                foreach (var hall in Level.GridHallTupleList)
                    if (_wanted.Remove(hall.Second.name)) Test.Pass("room-" + hall.Second.name, "a hallway, compared with its floor");
                barren = _wanted.Count < before ? 0 : barren + 1;
            }
            if (!_brokeOne && Test.Wants(Breaks)) Test.Fail(Breaks, "nothing was tested: no floor had a prop to break");
        }

        private IEnumerator Build()
        {
            yield return Until("free-to-load", 30f, () => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty);
            // The last room's enemies fell a moment ago, and the guest's copies are to die on its screen before the floor goes: nobody could compare that otherwise.
            yield return Wait(LastDeathsSec);
            // The scene keeps its name from one floor to the next.
            var before = Level.tileGrid;
            Order("arm", Leave); // the rooms that are watched are about to go
            _building = true;
            _attempt = 0;
            GameController.LoadLevel(RoomSweepPlan.FloorOf(_part));
            yield return Until("floor-built", LoadTimeoutSec, () => !ReferenceEquals(Level.tileGrid, before) && !LoadingScreen.loading
                && !LayoutGenerator.isGenerating && !SpawnSync.HostGenActive && GameController.queuedLevelName == string.Empty
                && Wizard(0) != null && Wizard(Guest) != null);
            _building = false;
            Loads++;
            yield return Wait(SettleSec);
        }

        private IEnumerator CompareFloor(int number)
        {
            yield return CompareLooks("floor-" + number, number.ToString(), null);
            if (_brokeOne || !Test.Wants(Breaks)) yield break;
            // Not in a room that is still to be visited: its props are counted there.
            var prop = PropSync.Standing().Where(p => IsBreakable(p) && !(p is ExplosiveBarrel))
                .OrderBy(p => p.GetComponentInParent<Room>() is { } room && _wanted.Contains(room.name) ? 1 : 0).FirstOrDefault();
            if (prop == null) yield break; // the next floor; none on any is told at the end
            _brokeOne = true;
            yield return CompareLooks(Breaks, number + "b", prop);
        }

        // The host writes its floor down anew as long as the guest names differences, so that both look at one time. It did so once, 3 s after the floor began. A blizzard broke two pots before that, their
        // hurt boxes were still there as the host looked and gone as the guest did, and it said for 60 s what had been true for a moment (rooms-ice-1+fps120 2026-12-31_22-57-55). What lasts stays a difference.
        /// <param name="breaks">Breaks right after the first list: that one can never be the same.</param>
        private IEnumerator CompareLooks(string step, string number, Destructible? breaks)
        {
            int things = WriteLook(number), lists = 1;
            float written = Time.unscaledTime;
            if (breaks != null)
            {
                breaks.health.TakeDamage(Blow(breaks), Wizard(0), true);
                yield return Wait(BreaksSec);
            }
            Order("arm", Floor, number);
            yield return Within(SameFloorSec, () =>
            {
                string guest = GuestSays();
                if (guest == Same) return true;
                if (guest == "" || guest == Waiting || Time.unscaledTime - written < FloorAgainSec) return false;
                things = WriteLook(number);
                lists++;
                written = Time.unscaledTime;
                return false;
            });
            string says = GuestSays();
            string what = $"{Level.GridRoomTupleList.Count} rooms, {Level.GridHallTupleList.Count} hallways, {things} things, list {lists}";
            if (says == Same && breaks != null && lists == 1) Test.Fail(step, $"nothing was tested: the guest called the floor the same by the list from before the prop broke ({what})");
            else if (says == Same) Test.Pass(step, what);
            else Test.Fail(step, $"{(says == "" ? "nothing from the guest" : says)} ({what})");
        }

        private int WriteLook(string number)
        {
            var look = LookOfFloor();
            _floorFile.Write(number + "\n" + string.Join("\n", look.ToArray()) + "\n" + Same);
            return look.Count;
        }

        private IEnumerator VisitRoom(int index)
        {
            var problems = new List<string>();
            Room room = Level.GridRoomTupleList[index].Second;
            int slot = _visits++ % 2;
            _watch = null;
            Order("arm", Visit, index.ToString());
            yield return Within(WatchSec, () => _watch != null && GuestSays() != "");
            if (_watch == null) { Test.Fail("room-" + room.name, "gone before it was visited"); yield break; }
            RoomWatch watch = _watch;

            var first = watch.Waves.FirstOrDefault(wave => wave.order == 0);
            if (first != null)
            {
                var strip = first.GetComponents<Collider2D>();
                Bounds area = strip.Length > 0 ? strip[0].bounds : new Bounds(room.transform.position, Vector3.zero);
                // Only the one who sets it off goes there: the game pulls the other one in.
                Put(slot, FreeSpot(index, area.center, at => strip.Any(c => c.OverlapPoint(at))));
                yield return Within(SetOffSec, () => first.triggered);
                if (!first.triggered) problems.Add($"{NameOf(slot)}'s wizard stood in it and set no fight off");
            }
            else
            {
                Vector2 middle = watch.MiddleOfCards() ?? MiddleOf(index); // a card is only drawn when somebody comes near
                Put(slot, FreeSpot(index, middle, at => true));
                Put(1 - slot, FreeSpot(index, middle, at => true));
            }
            yield return Fight(watch, problems);
            if (first != null && !watch.Seen.AnyLived) problems.Add("no enemy came");

            foreach (var plate in room.GetComponentsInChildren<HazardTrigger>())
            {
                if (plate == null) continue; // one press switches off its neighbours
                string traps = watch.Traps();
                Put(slot, plate.GetComponent<Collider2D>().bounds.center);
                yield return Within(SwitchSec, () => plate == null && watch.Traps() != traps);
                if (plate != null) problems.Add($"the switch at {(Vector2)plate.transform.position} was not pressed");
                else if (watch.Traps() == traps) problems.Add("a switch changed no trap");
                yield return Within(SwitchSec, () => watch.Describe() == GuestSays(), orNot: "the two are compared once more at the end of the visit");
            }

            foreach (var prop in watch.Standing().Concat(watch.ClosedChests()).ToList())
            {
                if (prop == null || !IsBreakable(prop)) continue; // a barrel may have taken it along
                prop.health.TakeDamage(Blow(prop), Wizard(slot), true);
                yield return Wait(BlowGapSec);
            }
            foreach (var chest in watch.ClosedChests().OfType<TreasureChestElemental>().ToList()) OpenElemental(chest);
            yield return Within(ChestSec, () => watch.ClosedChests().Count == 0);
            if (watch.ClosedChests().Count > 0) problems.Add($"{watch.ClosedChests().Count} chests stay closed");
            yield return Fight(watch, problems); // some things let somebody out
            if (watch.IsWon && watch.ClosedGates() > 0) problems.Add($"{watch.ClosedGates()} gates are shut after the fight");
            yield return GoShopping(watch, problems);

            yield return Within(SameSec, () => watch.Describe() == GuestSays());
            string mine = watch.Describe(), guests = GuestSays();
            if (watch.WereShut)
            {
                string gates = watch.Gates();
                if (watch.IsWon && watch.ClosedGates() == 0 && guests.StartsWith(gates + ";")) Test.Pass("gates-" + room.name, gates);
                else Test.Fail("gates-" + room.name, $"host: {gates}, guest: {guests.Split(';')[0]}");
            }
            if (mine != guests) problems.Add($"the guest shows {(guests == "" ? "nothing" : guests)}");
            if (problems.Count == 0) Test.Pass("room-" + room.name, mine);
            else Test.Fail("room-" + room.name, $"{string.Join("; ", problems.ToArray())} (host: {mine})");
        }

        // Until every wave is over and nobody of this room lives. Everybody is there for a moment first.
        private IEnumerator Fight(RoomWatch watch, List<string> problems)
        {
            float next = 0f;
            bool Over() => watch.Living(0f).Count == 0 && (watch.Waves.All(wave => wave.roomCleared) || !watch.Waves.Any(wave => wave.triggered));
            yield return Within(FightSec, () =>
            {
                if (Time.unscaledTime < next) return false;
                next = Time.unscaledTime + StrikeEverySec;
                foreach (var enemy in watch.Living(ShownSec)) enemy.health.TakeDamage(new AttackInfo { skillID = "RoomSweepTest", damage = Deadly });
                return Over();
            });
            if (!Over()) problems.Add($"not over after {FightSec:F0} s: {watch.Waves.Count(wave => !wave.roomCleared)} waves left, alive "
                + string.Join(", ", watch.Living(0f).Select(EnemyStateSync.KeyOf).ToArray()));
        }

        // It takes no damage: it opens when it is hit with its elements in their order, each time by another arcana.
        private static void OpenElemental(TreasureChestElemental chest)
        {
            byte[] elements = ChestSyncPatch.ElementsOf(chest);
            for (int i = 0; i < elements.Length; i++)
            {
                var blow = Blow(chest);
                blow.skillID += i;
                blow.elementType = (ElementType)elements[i];
                chest.health.TakeDamage(blow, Wizard(0), true);
            }
        }

        // Both wizards go to a shelf of their own, if there are two. Nobody buys (store-stock).
        private IEnumerator GoShopping(RoomWatch watch, List<string> problems)
        {
            var shelves = watch.Shelves();
            if (shelves.Count == 0)
            {
                DoesNotCount("shop", "the room has no shelf", isUsual: true);
                yield break;
            }
            yield return Within(SetOffSec, () => watch.Shelves().All(RoomWatch.IsOffered));
            int closed = watch.Shelves().Count(shelf => !RoomWatch.IsOffered(shelf));
            if (closed > 0) problems.Add($"{closed} shelves cannot be reached");
            var open = watch.Shelves().Where(RoomWatch.IsOffered).ToList();
            if (open.Count == 0)
            {
                DoesNotCount("shop", "no shelf can be reached");
                yield break;
            }
            string wanted = open.Count > 1 ? "0,1" : "1";
            Put(Guest, open[0].promptTrigger.bounds.center);
            if (open.Count > 1) Put(0, open[open.Count - 1].promptTrigger.bounds.center);
            yield return Within(SetOffSec, () => watch.Shoppers() == wanted);
            if (watch.Shoppers() != wanted) problems.Add($"at the shelves should be {wanted}, the game sees {watch.Shoppers()}");
        }

        private static bool IsBreakable(Destructible prop) => !prop.destroyed && prop.health != null && !prop.health.invulnerable
            && !prop.health.deathProof.CurrentValue && prop.fsm != null && prop.fsm.HasState("Dead");

        private static AttackInfo Blow(Destructible prop)
        {
            Player wizard = Wizard(0);
            return new AttackInfo { entity = wizard, skillCategory = wizard.skillCategory, skillID = "RoomSweepTest", damage = Deadly,
                                    attackerPosition = prop.transform.position + Vector3.down };
        }

        private void Put(int slot, Vector2 at)
        {
            at = HostPlaces.PutQuietly(Wizard(slot), at);
            Wizard(slot).lastCheckpoint = at;
            Say.PlacedAt[slot] = at;
            Say.Placed[slot]++;
        }

        // The tiles of a floor lie one unit apart, the rows downwards.
        private static Vector2 MiddleOf(int index)
        {
            var part = Level.GridRoomTupleList[index].First;
            return new Vector2(part.colOffset + 0.5f * part.width, -part.rowOffset - 0.5f * part.height);
        }

        private static Vector2 FreeSpot(int index, Vector2 near, Predicate<Vector2> wanted)
        {
            var part = Level.GridRoomTupleList[index].First;
            Vector2 best = near;
            float nearest = float.MaxValue;
            for (int row = 0; row < part.height; row++)
                for (int col = 0; col < part.width; col++)
                {
                    var at = new Vector2(part.colOffset + col, -part.rowOffset - row);
                    float away = (at - near).sqrMagnitude;
                    if (away >= nearest || !wanted(at) || !Globals.CheckCircle(at, WizardRoom, ChaosCollisions.layerAll)) continue;
                    nearest = away;
                    best = at;
                }
            return best;
        }

        // -- Both copies ---------------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (LoadingScreen.loading || Wizard(0) == null || Wizard(Guest) == null) return;
            Wizard(0).health.invulnerable = Wizard(Guest).health.invulnerable = true;
            // Nobody came through a portal, which is what ends this.
            if (Own.fsm == null || !LevelPause.Holds(Own.fsm.currentStateName, Own.fsm.defaultStateName)) _pausedSince = -1f;
            else if (_pausedSince < 0f) _pausedSince = now;
            else if (now - _pausedSince > PausedSec) { _pausedSince = -1f; GameController.PauseAllPlayers(false); }

            if (order[2] == Leave) { _watch = null; return; }
            if (order[2] == Floor)
            {
                if (Test.IsHostRole || now < _nextLook) return;
                _nextLook = now + FloorAgainSec;
                Answer(order, CompareWithHost(order[3]));
                return;
            }
            if (order[0] != _watchedStep)
            {
                int index = int.Parse(order[3]);
                if (index >= Level.GridRoomTupleList.Count) return; // its floor failed already
                _watchedStep = order[0];
                _watch = new RoomWatch(Level.GridRoomTupleList[index].Second);
                _nextLook = 0f;
            }
            if (_watch == null || _watch.IsGone) { _watch = null; return; } // with its floor
            _watch.Look(now);
            if (now < _nextLook) return;
            _nextLook = now + StrikeEverySec;
            Answer(order, _watch.Describe());
        }

        private string CompareWithHost(string number)
        {
            if (!FloorLootSync.GuestFloorReady) return Waiting;
            string[] theirs = _floorFile.Read().Split('\n');
            if (theirs[0] != number || theirs[theirs.Length - 1] != Same) return Waiting;
            var wrong = RoomSweepPlan.Differences(theirs.Skip(1).Take(theirs.Length - 2), LookOfFloor(), 0.3f);
            return wrong.Count == 0 ? Same : $"{wrong.Count} differences: {string.Join("; ", wrong.Take(MostWords).ToArray())}";
        }

        // Everything that stands on this screen's floor.
        private static List<string> LookOfFloor()
        {
            var look = new List<string>();
            AddRooms(look, "room", Level.GridRoomTupleList);
            AddRooms(look, "hall", Level.GridHallTupleList);
            foreach (var placed in DecorationPrefabs.Placed)
            {
                look.Add(RoomSweepPlan.Line("placed " + placed.Name, placed.At.x, placed.At.y));
                if (placed.Object != null) AddPictures(look, "placed " + placed.Name, placed.Object.transform);
            }
            foreach (var prop in PropSync.Standing())
                look.Add(RoomSweepPlan.Line($"prop {prop.GetType().Name} {PropSync.LookOf(prop):X4}", PropSync.HomeOf(prop).x, PropSync.HomeOf(prop).y));
            foreach (var pair in EnemyStateSync.SnapshotIds()) // they walk
                if (pair.Value != null) look.Add(RoomSweepPlan.Line($"enemy {pair.Key} {EnemyStateSync.KeyOf(pair.Value)}", 0f, 0f));
            return look;
        }

        private static void AddRooms(List<string> look, string kind, List<Tuple<TileGridSection, Room>> rooms)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i].Second;
                string name = $"{kind} {i} {room.name}";
                look.Add(RoomSweepPlan.Line(name, room.transform.position.x, room.transform.position.y));
                AddPictures(look, name, room);
                AddGoodsAndPeople(look, name, room);
                foreach (var shape in room.GetComponentsInChildren<Collider2D>(true))
                {
                    // Enemies walk, and a relic lies on the guest's floor where the host says so (FloorLootSync).
                    if (IsPartOf<Enemy>(shape) || IsPartOf<RelicDrop>(shape) || IsPartOf<PickupItem>(shape)) continue;
                    if (IsPassing(shape)) continue;
                    // The host draws a card when somebody comes near, the guest hides it until then. A visit looks at the shelf.
                    if (Owner<SkillStoreItem>(shape) is SkillStoreItem card && IsUndrawn(card))
                    {
                        if (shape == card.promptTrigger) look.Add(RoomSweepPlan.Line(name + ": card to come", card.transform.position.x, card.transform.position.y));
                        continue;
                    }
                    // On a screen that has not shown the card yet its scale is still 0, and its place and size with it.
                    if (Owner<SkillStoreItem>(shape) is SkillStoreItem drawn && shape == drawn.promptTrigger)
                    {
                        string size = shape is BoxCollider2D trigger ? $" {trigger.size.x:F1}x{trigger.size.y:F1}" : "";
                        look.Add(RoomSweepPlan.Line($"{name}: card {drawn.skillID}{size}", drawn.transform.position.x, drawn.transform.position.y));
                        continue;
                    }
                    Vector2 at = shape.transform.TransformPoint(shape.offset);
                    // Traps and props switch theirs on and off all the time.
                    bool still = !shape.isTrigger && !IsPartOf<Hazard>(shape) && !IsPartOf<FloorSpike>(shape) && !IsPartOf<Entity>(shape);
                    string state = still ? shape.enabled && shape.gameObject.activeInHierarchy ? " on" : " off" : "";
                    look.Add(RoomSweepPlan.Line($"{name}: {shape.name} {SizeOf(shape)}{state}", at.x, at.y));
                }
            }
        }

        // Every picture that stays as it is: which one, its colours, which way it faces, what it is in front of. One that moves goes by the
        // name of its object. Not here: who walks, drops, traps (another picture
        // from moment to moment; chest-sync compares when), and shelves and people, who are in AddGoodsAndPeople.
        private static void AddPictures(List<string> look, string name, Component of)
        {
            foreach (var picture in of.GetComponentsInChildren<SpriteRenderer>())
            {
                if (!picture.enabled || IsPassing(picture) || IsPartOf<Enemy>(picture) || IsPartOf<Player>(picture) || IsPartOf<Npc>(picture) || IsPartOf<PickupItem>(picture)
                    || IsPartOf<RelicDrop>(picture) || IsPartOf<StoreItem>(picture) || IsPartOf<SkillStoreItem>(picture) || IsPartOf<OutfitStoreItem>(picture) || IsPartOf<Hazard>(picture) || IsPartOf<FloorSpike>(picture) || IsPartOf<Fog>(picture)
                    || IsPartOf<Projectile>(picture)) continue;
                Vector3 scale = picture.transform.lossyScale;
                string shown = picture.GetComponentInParent<Animator>() != null ? $"{picture.name} moving"
                    : $"{(picture.sprite != null ? picture.sprite.name : "none")} {ColorUtility.ToHtmlStringRGBA(picture.color)} {(scale.x < 0f != picture.flipX ? "left" : "right")} {picture.sortingLayerName}";
                look.Add(RoomSweepPlan.Line($"{name}: picture {shown}", picture.transform.position.x, picture.transform.position.y));
            }
        }

        // A guest hides a relic until it knows the host's. Cards are not drawn yet on either screen: a visit and store-stock compare them.
        // Of a person the body and the head, which move a little; not what comes up over them when somebody is near.
        private static void AddGoodsAndPeople(List<string> look, string name, Room room)
        {
            foreach (var shelf in room.GetComponentsInChildren<StoreItem>())
            {
                if (shelf is SkillStoreItem || !StoreStockSync.IsShared(shelf)) continue;
                ShelfLook.AddPictures(look, name, shelf);
                if (shelf.priceMarker != null && shelf.priceMarker.gameObject.activeInHierarchy) ShelfLook.AddTag(look, name, shelf.priceMarker);
            }
            foreach (var person in room.GetComponentsInChildren<Npc>())
                foreach (string part in new[] { "NpcSprite", "NpcHeadSprite" })
                {
                    var picture = person.transform.Find(part)?.GetComponent<SpriteRenderer>();
                    if (picture == null || !picture.enabled || !picture.gameObject.activeInHierarchy) continue;
                    string side = picture.transform.lossyScale.x < 0f != picture.flipX ? "left" : "right";
                    look.Add(RoomSweepPlan.Line($"{name}: person {person.name} {part} {side}", picture.transform.position.x, picture.transform.position.y));
                }
        }

        // What a trap lets loose hangs below it for a few seconds. The host's list is of one moment, the guest looks later.
        private static bool IsPassing(Component shape) => IsPartOf<Blizzard>(shape) || IsPartOf<Tornado>(shape) || IsPartOf<BoulderDrop>(shape)
            || IsPartOf<FireWall>(shape) || IsPartOf<IceShard>(shape) || IsPartOf<PoisonCircle>(shape);

        private static bool IsUndrawn(SkillStoreItem card) => !card.isShufflerItem && card.skillID == "";

        private static string SizeOf(Collider2D shape)
        {
            Vector2 scale = shape.transform.lossyScale;
            if (shape is BoxCollider2D box) return $"{Mathf.Abs(box.size.x * scale.x):F1}x{Mathf.Abs(box.size.y * scale.y):F1}";
            if (shape is CircleCollider2D circle) return $"r{Mathf.Abs(circle.radius * scale.x):F1}";
            return shape.GetType().Name;
        }

        // GetComponentInParent passes over what is switched off.
        private static T? Owner<T>(Component part) where T : Component
        {
            for (Transform at = part.transform; at != null; at = at.parent)
                if (at.GetComponent<T>() is T owner && owner != null) return owner;
            return null;
        }

        private static bool IsPartOf<T>(Component part) where T : Component => Owner<T>(part) != null;

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            if (_expected == 0 && Test.Wants(Breaks)) return; // it alone was chosen
            if (_expected > 0 && _wanted.Count == 0) Test.Pass("all-rooms", $"{_expected} on {Loads} floors");
            else Test.Fail("all-rooms", $"{_wanted.Count} of {_expected} never came on {Loads} floors: {string.Join(", ", _wanted.ToArray())}");
        }

        // One room as this screen shows it, from the moment on in which it is watched.
        private sealed class RoomWatch
        {
            private const float PropsEverySec = 0.4f;
            private const float CardsAway = 3f;        // as store-stock stands before them
            private const float SmallestPlace = 0.2f;  // of the place before a shelf, usually 0.5 x 2

            private readonly Room _room;
            private readonly Hazard[] _traps;
            private readonly bool[] _wasOn;
            private readonly HashSet<int> _others; // enemies of the other rooms
            private readonly Dictionary<int, Enemy> _enemies = new Dictionary<int, Enemy>();
            private bool _locked;
            private float _nextProps;
            private List<string> _standing = new List<string>();

            internal readonly List<SurvivalRoom> Waves;
            internal bool IsGone => _room == null; // the game destroys it with its floor
            internal bool WereShut => _locked;
            internal bool IsWon => Waves.Count > 0 && Waves.All(wave => wave.roomCleared);
            internal readonly RoomSweepPlan.Seen Seen = new RoomSweepPlan.Seen();

            internal RoomWatch(Room room)
            {
                _room = room;
                Waves = room.GetComponentsInChildren<SurvivalRoom>().OrderBy(wave => wave.order).ToList();
                _traps = room.GetComponentsInChildren<Hazard>(true);
                _wasOn = new bool[_traps.Length];
                _others = new HashSet<int>(EnemyStateSync.SnapshotIds().Where(pair => pair.Value == null || !pair.Value.transform.IsChildOf(room.transform))
                    .Select(pair => pair.Key));
            }

            // Every frame.
            internal void Look(float now)
            {
                foreach (var pair in EnemyStateSync.SnapshotIds())
                {
                    if (_others.Contains(pair.Key) || pair.Value == null) continue;
                    _enemies[pair.Key] = pair.Value;
                    bool fallen = pair.Value.fsm != null && pair.Value.fsm.currentStateName == "Dead";
                    Seen.Look(pair.Key, EnemyStateSync.KeyOf(pair.Value), fallen, IsLiving(pair.Value), now);
                }
                for (int i = 0; i < _traps.Length; i++) _wasOn[i] |= IsOn(_traps[i]);
                _locked = _locked || (Waves.Count > 0 && ClosedGates() > 0);
                if (now < _nextProps) return;
                _nextProps = now + PropsEverySec;
                _standing = Standing().Select(prop => prop.GetType().Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
            }

            private static bool IsLiving(Enemy enemy) => enemy != null && !(enemy is TrainingDummy) && enemy.gameObject.activeInHierarchy && enemy.health != null
                && enemy.health.CurrentHealthValue > 0 && enemy.fsm != null && enemy.fsm.currentStateName != "Dead";

            internal List<Enemy> Living(float atLeastSec) =>
                _enemies.Where(pair => IsLiving(pair.Value) && Seen.For(pair.Key, Time.unscaledTime) >= atLeastSec).Select(pair => pair.Value).ToList();

            private static bool IsOn(Hazard trap) => trap != null && trap.activationType != Hazard.ActivationType.Disabled;

            internal string Traps() => new string(_traps.Select((trap, i) => IsOn(trap) ? '+' : _wasOn[i] ? '-' : '0').ToArray());

            internal List<Destructible> Standing() => PropSync.Standing().Where(prop => prop.transform.IsChildOf(_room.transform)).ToList();

            internal List<Destructible> ClosedChests() =>
                _room.GetComponentsInChildren<TreasureChest>().Where(chest => !chest.destroyed).Cast<Destructible>().ToList();

            // Also the walls that come out of the ground. An open gate is switched off as a whole; its colliders stay enabled.
            internal int ClosedGates()
            {
                int Shut(Component part) => part.GetComponentsInChildren<Collider2D>().Count(c => c.enabled && c.gameObject.activeInHierarchy);
                int closed = _room.GetComponentsInChildren<RetractableWall>().Sum(wall => Shut(wall));
                foreach (var wave in Waves)
                    foreach (Transform part in wave.transform)
                        if (part.name.EndsWith("Gate", StringComparison.Ordinal)) closed += Shut(part);
                return closed;
            }

            // Those whose goods the host decides. A guest hides one until it knows them. The shuffler has a test of its own.
            internal List<StoreItem> Shelves() => _room.GetComponentsInChildren<StoreItem>(true)
                .Where(shelf => StoreStockSync.IsShared(shelf) && !(shelf is SkillStoreItem card && card.isShufflerItem))
                .OrderBy(shelf => shelf.transform.position.x).ToList();

            internal Vector2? MiddleOfCards()
            {
                var cards = Shelves().OfType<SkillStoreItem>().ToList();
                return cards.Count == 0 ? (Vector2?)null : cards[cards.Count / 2].transform.position + Vector3.down * CardsAway;
            }

            // The goods are known and a wizard can stand where the game asks for the button.
            internal static bool IsOffered(StoreItem shelf)
            {
                if (shelf is SkillStoreItem card && IsUndrawn(card)) return false;
                Collider2D place = shelf.promptTrigger;
                return place != null && place.enabled && place.gameObject.activeInHierarchy && Mathf.Min(place.bounds.size.x, place.bounds.size.y) > SmallestPlace;
            }

            private static string Goods(StoreItem shelf)
            {
                var icon = shelf.itemSpriteRenderer.sprite;
                return $"{(icon != null ? icon.name : "nothing")} for {(shelf.priceMarker != null ? shelf.priceMarker.GetText() : "no price")}";
            }

            internal string Shoppers() => string.Join(",", Shelves().SelectMany(shelf => shelf.shoppers)
                .Where(wizard => wizard != null).Select(wizard => wizard.playerID).Distinct().OrderBy(slot => slot).Select(slot => slot.ToString()).ToArray());

            internal string Gates() =>
                $"{Waves.Count(wave => wave.roomCleared)} of {Waves.Count} waves won, gates {(_locked ? "were shut" : "never shut")}, {ClosedGates()} shut now";

            internal string Describe()
            {
                var parts = new List<string>();
                if (Waves.Count > 0) parts.Add(Gates());
                if (Seen.Kinds.Count > 0)
                    parts.Add("enemies " + string.Join(", ", Seen.Kinds.Values.GroupBy(k => k).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => g.Count() + " " + g.Key).ToArray()));
                if (_traps.Length > 0) parts.Add("traps " + Traps());
                var chests = _room.GetComponentsInChildren<TreasureChest>();
                if (chests.Length > 0) parts.Add($"{chests.Count(chest => chest.destroyed)} of {chests.Length} chests open");
                var shelves = Shelves();
                if (shelves.Count > 0) parts.Add($"{shelves.Count(IsOffered)} of {shelves.Count} shelves can be reached, at them {Shoppers()}, for sale {string.Join(", ", shelves.Where(IsOffered).Select(Goods).ToArray())}");
                parts.Add($"{_standing.Count} props stand" + (_standing.Count == 0 ? "" : ": " + string.Join(", ", _standing.Take(MostWords).ToArray())));
                return string.Join("; ", parts.ToArray());
            }
        }
    }
}
#endif
