#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer.AutoTest
{
    // playthrough: three players play one run from the first floor to the credits and start another.
    //
    //   two players menu, own room, new arcana, hub, run portal; three areas of two floors and a boss each;
    //   the last boss in all his forms; ending, credits, summary of the run, epilogue, title; again
    //   the own room, the hub and the first floor of a new run
    //
    // A run uses three of the game's five areas, one after the other. Each scenario starts with another area
    // and takes the next ones in this order, so every boss is met first, second and third:
    //   Ice, Earth, Fire, Air, Lightning (then Ice again)
    //
    // Floor: every group of enemies and every locked room is fought, one after the other, then a purchase, the
    // guardian, every chest, and the check: floor number, gold and relics are equal on all screens, nobody is dead
    // and no enemy is left. The last boss's level has no enemies but him. Boss: fight, duel, chest, the same check.
    //
    // The bots really fight (SoakBot), with nobody getting hurt except in the duels. The host puts the party
    // next to each group and ends a fight through Health.TakeDamage once it has gone on for the time in
    // the constants below. Every scene change is one the game offers; in the credits every player skips them.
    // The host's save has beaten the last boss before, which gives him his third form; the guests' have not. In
    // playthrough-lightning nobody has, so there it is the first win for all, against two forms.
    //
    // For the third form he also wants more than nine chaos arcana unlocked, and his lamps broken before he gets up.
    // The host has the first; the first guest breaks one lamp and the host the others. All screens must show them.
    // In a boss rush the game has neither lamps nor a third form (FinalBossRoomEventHandler.Start).
    //
    //   last-boss      only the end of such a run, in a few minutes: from the own room straight to him, two forms, the
    //                  duel, the way to the ending. He, and the new arcana, must be in every save.
    //   last-boss-3    the same with three forms
    //
    // The end of the run: every player has the same crowns, so the winner is a roll, and all screens must show the
    // same one. The player in slot 2 does not read the talk in the ending; the altar is taken meanwhile, and the
    // relic and the arcana of the ending must be in that save too. Nobody may leave the session in the credits.
    //
    // playthrough-rush, -hard and -loop: the same with what people in the hub or in front of the last boss offer
    // (RunChoiceSync). A guest pays, and its platinum is counted. All three saves have beaten the last boss.
    //   rush   five areas of one floor each and no duels; the last boss ends in the summary of the run and leads home,
    //          where the host has to press a button to join, as after every run
    //   hard   the run begins with a higher difficulty
    //   loop   in front of the last boss the run starts over with what the wizards have, in a new order of areas,
    //          and then goes through to the credits
    // The second run of each must be an ordinary one again.
    //
    // Afterwards every entry of every save is compared with what it was in the own room (SaveLedger).
    // playthrough-earth: the bots are hurt too, and each wizard has another build from the seed in each area (RandomBuild): an outfit, a hand and three to six
    // relics, cursed ones too. In a fight one of them in turn is hurt but does not fall; another one, in turn, goes in with little health. Whoever falls
    // gets up by the souls of slain enemies, or by those that the host drops after the fight, or by the duel after a boss. The notes build-<area> name
    // what was worn; -Seed with that seed deals the same. The other steps, and the last boss with his lamps and forms, are the same as in the others.
    //
    // Needs 3 instances, the host's save cleared. In the suite one guest has a save with progress, one a new one (playthrough).
    [Scenario("playthrough", 0)]
    [Scenario("playthrough-earth", Hurt + 1)]
    [Scenario("playthrough-fire", 2)]
    [Scenario("playthrough-air", 3)]
    [Scenario("playthrough-lightning", 4)]
    [Scenario("last-boss", 10 * LastBossOnly)]
    [Scenario("last-boss-3", 10 * LastBossOnly + 1)]
    [Scenario("playthrough-rush", 10)]
    [Scenario("playthrough-hard", 21)]
    [Scenario("playthrough-loop", 32)]
    internal sealed class PlaythroughProof : EndingRun
    {
        private static readonly string[] Areas = { "Ice", "Earth", "Fire", "Air", "Lightning" };
        private const int Rush = 1, Hard = 2, Loop = 3, LastBossOnly = 4; // tens of the scenario's number
        private const int Hurt = 100; // more in the scenario's number
        private const int HardDifficulty = 3;
        private const int Platinum = 500;
        private const string LastBossName = "FinalBoss";
                private const int ArcanaForThirdForm = 10;
        private const float LampSec = 10f;
        private const string NoBlow = "a lamp breaks without a blow on this screen";

        private const float GroupFightSec = 4f;
        private const float GuardianFightSec = 6f;
        private const float BossFightSec = 12f;
        private const float DuelSec = 6f;
        private const float StubbornSec = 15f;  // after that a fight that will not end is a failure or gets a push
        private const string Halt = "halt", Go = "go"; // see _halt
        private const float StillSec = 0.3f, HaltSec = 3f;
        private const float SwingSec = 0.5f;    // a blow at a chest
        private const float GroupRange = 10f;   // units around the place where the party was put
        private const float SteadySec = 3f;     // loot has been picked up
        private const int DearestRelic = 1000;
        private const int HurtPrices = 3; // some cursed relics make everything dearer
        private const float ShuffleSec = 0.05f; // one order in twelve fits
        private const int StatesWanted = 3;

        private readonly F4HostBootstrapper _startAgain;
        private readonly int _mode;
        private readonly bool _hurt;
        private readonly int _floorsPerArea;
        private readonly string[] _route;
        private readonly bool _wonBefore, _wholeRun;
        private int _platinum = -1; // before this player paid

        // Whole run.
        private SaveLedger? _ledger;
        private string _freshRun = "";
        private int _bought;

        // Current step.
        private Vector2 _spot;
        private float _spotAt;
        // Host: while it says Halt no bot casts. A wizard that is put elsewhere in the middle of a cast would let go in the old
        // place on one screen and in the new one on the other. No player can be moved like that.
        private readonly StageFile _halt = new StageFile("playthrough-halt");
        private Vector2? _next;   // where the party goes once all stand still
        private float _nextAt, _movingAt, _placedAt;
        private float _nowhereSince = -1f; // so long has nobody been where the party can stand
        private bool _moved;      // the one who opens the chest was put next to it
        private string _relicWanted = "";
        private string _lastState = "";
        private int _opened, _shuffles;
        private float _nextShuffle;
        private readonly List<Entity> _stubborn = new List<Entity>();
        private float _formAt;
        private bool _pushed;
        private readonly List<int> _forms = new List<int>();
        private int _lampsSeen;
        private readonly HashSet<string> _bossStates = new HashSet<string>();

        public PlaythroughProof(IScenarioHost host, int number) : base(host, "playthrough", players: 3, totalLimitSec: number / 10 % 10 == Loop ? 5400f : 3000f)
        {
            _hurt = number >= Hurt;
            _mode = number / 10 % 10;
            if (_hurt)
            {
                _bot.Everything = true;
                GuestClaims.BelieveAll = true; // the hands are not what a loadout allows
            }
            HeldMemory.Judges = true;
            int first = number % 10;
            _floorsPerArea = _mode == Rush ? 1 : 2;
            _route = new string[_mode == Rush ? 5 : 3];
            _wholeRun = _mode != LastBossOnly;
            _wonBefore = _wholeRun ? first != Areas.Length - 1 : first > 0;
            for (int i = 0; i < _route.Length; i++) _route[i] = Areas[(first + i) % Areas.Length];
            _slowReader = 2;
            _museumGuide = 2;
            _startAgain = new F4HostBootstrapper(host, "second-start", menuIndex: 1);
            if (_isHost) Blows.Apply();

            var steps = new List<Step>
            {
                new Step("join", 100f, Join),
                new Step("start", 80f, now => InOwnRoom(_start, now)),
                new Step("change-arcana", 25f, OpenLedger),
            };
            if (!_wholeRun)
            {
                steps.Add(new Step("run-start", 60f, StraightToLastBoss));
                steps.AddRange(LastBossSteps());
                steps.Add(new Step("saves", 20f, SavesAfterWin, needed: false));
                steps.Add(new Step("leave", 25f, Leave));
                Steps = steps.ToArray();
                return;
            }
            steps.AddRange(new[]
            {
                new Step("hub", 60f, now => TakePortal(HubScene, 1, now) && InHub(now)),
            });
            if (_mode == Rush) steps.Add(new Step("boss-rush", 60f, now => Pay(typeof(BossRushNpc), 1, now)));
            if (_mode == Hard) steps.Add(new Step("hard-mode", 60f, now => Pay(typeof(DifficultyNpc), 2, now)));
            steps.Add(new Step("run-start", 60f, StartRun));
            AddAreas(steps, "");
            if (_mode == Loop)
            {
                steps.Add(new Step("start-over", 90f, StartOver));
                AddAreas(steps, "again-");
            }
            if (_mode == Rush)
            {
                steps.Add(new Step("last-boss", 260f, LastBoss));
                steps.Add(new Step("home", 60f, HomeFromRush));
            }
            else
            {
                steps.AddRange(LastBossSteps());
                steps.AddRange(new[]
                {
                    new Step("ending", 120f, Ending),
                    new Step("altar", 60f, Altar),
                    new Step("credits", 60f, SkipCredits),
                    new Step("epilogue", 90f, Epilogue),
                    new Step("back-to-title", 60f, BackToTitle),
                    new Step("second-start", 80f, now => InOwnRoom(_startAgain, now)),
                });
            }
            steps.AddRange(new[]
            {
                new Step("second-hub", 60f, now => TakePortal(HubScene, 2, now) && InHub(now)),
                new Step("second-run", 60f, StartRun),
                new Step("saves", 20f, _mode == Rush ? SavesAfterRush : (Func<float, bool>)SavesAfterWin, needed: false),
                new Step("leave", 25f, Leave),
            });
            Steps = steps.ToArray();
        }

        // From the first floor up to the last boss. The second time the areas are known only once it has begun.
        private void AddAreas(List<Step> steps, string prefix)
        {
            for (int area = 0; area < _route.Length; area++)
            {
                int tier = area; // for the closures
                string name = prefix + (prefix == "" ? _route[area].ToLowerInvariant() : "area" + (area + 1));
                if (_hurt) steps.Add(new Step(name + "-build", 45f, now => PutOnBuild(tier, now)));
                for (int floor = 1; floor <= _floorsPerArea; floor++)
                {
                    int stage = floor, actor = WhoDoes.OnFloor(area, floor, Players);
                    bool last = area == _route.Length - 1 && floor == _floorsPerArea;
                    string at = name + "-" + floor;
                    // A floor of the boss rush is the exit room, four shops and the halls between them (LayoutGenerator).
                    steps.Add(_mode == Rush ? new Step(at + "-nobody", 20f, NobodyThere, needed: false)
                        : new Step(at + "-fights", 420f, now => ClearFloor(2 * tier + stage, now), needed: false));
                    if (_hurt) steps.Add(new Step(at + "-get-up", 60f, GetUp));
                    steps.Add(new Step(at + "-purchase", 45f, now => Purchase(actor, last, now), needed: false));
                    steps.Add(new Step(at + "-guardian", 75f, now => Guardian(now, actor, GuardianFightSec, bots: true)));
                    steps.Add(new Step(at + "-chests", 120f, now => OpenChests(actor, now), needed: false));
                    steps.Add(new Step(at + "-check", 30f, now => Check(tier, stage, now), needed: false));
                    if (floor < _floorsPerArea)
                        steps.Add(new Step(at + "-exit", 60f, now => LeaveFloor(now, actor) && ArrivedOnFloor() && SceneName == _route[tier]));
                    else
                        steps.Add(new Step(at + "-exit", 60f, now => LeaveFloor(now, actor) && Arrived(GameController.bossLevelNameDict[_route[tier]])));
                }
                steps.Add(new Step(name + "-boss", 120f, now => BossFight(tier, now)));
                if (_mode != Rush) steps.Add(new Step(name + "-duel", 60f, now => Duel(now) && SceneThings.All<ExitPortal>().Any()));
                steps.Add(new Step(name + "-boss-chest", 60f, now => OpenChests(WhoDoes.AfterBoss(tier, Players), now), needed: false));
                steps.Add(new Step(name + "-boss-check", 30f, now => Check(tier, -1, now), needed: false));
                steps.Add(new Step(name + "-boss-exit", 60f, now => LeaveFloor(now, WhoDoes.AfterBoss(tier, Players))
                    && Arrived(tier + 1 < _route.Length ? _route[tier + 1] : LastBossScene)));
            }
        }

        private Step[] LastBossSteps() => new[]
        {
            new Step("last-boss", 260f, LastBoss),
            new Step("last-boss-duel", 60f, Duel),
            new Step("win", 60f, Win),
        };

        protected override bool NewOutfits => true;

        protected override void BeforeRun()
        {
            if (_mode != 0 && _wholeRun) SaveSandbox.GivePlatinum(GameDataManager.gameData, Platinum);
            if (_hurt)
            {
                // A player who wears these has them. In the save before the ledger looks at it.
                foreach (var build in Enumerable.Range(0, _route.Length).SelectMany(area => Deck.Round(area)))
                    if (Outfit.OutfitDict.TryGetValue(build.Outfit, out Outfit outfit)) outfit.unlocked = true;
                GameDataManager.Save(true, false);
            }
            if (_wonBefore && (_isHost || (_mode != 0 && _wholeRun)))
            {
                // What such a save holds: he was beaten often, and gave a chaos arcana each time.
                GameData data = GameDataManager.gameData;
                data.gameStats.EnemyDefeated(LastBossName);
                foreach (string arcana in LootManager.chaosSkillList.Take(ArcanaForThirdForm))
                {
                    if (!data.skillDataDictionary.ContainsKey(arcana)) data.skillDataDictionary[arcana] = new GameData.StoredSkillData();
                    data.skillDataDictionary[arcana].isUnlocked = true;
                }
                GameDataManager.Save(false, false);
            }
            Invariants.Settled = true;
            Invariants.Start();
        }

        protected override void StepBegins()
        {
            _spotAt = _formAt = -1f;
            _relicWanted = _lastState = "";
            _exposed = false;
            if (_hurt) Wardrobe.KeepStanding(-1);
            _opened = _shuffles = 0;
            _nextShuffle = 0f;
            _stubborn.Clear();
            _pushed = _moved = false;
            _next = null;
            _placedAt = 0f;
            if (_isHost) _halt.Write(Go);
            _forms.Clear();
            _lampsSeen = 0;
            _bossStates.Clear();
        }

        protected override void CleanUp()
        {
            Invariants.Stop();
            Blows.Counting = false;
            if (Invariants.Breaches == 0 && Invariants.Looks > 0) _host.Pass("invariants", $"none broken in {Invariants.Looks} looks");
            else _host.Fail("invariants", $"{Invariants.Breaches} broken in {Invariants.Looks} looks, first: {Invariants.First}");
            _host.Note("blows", "damage per wizard " + string.Join(", ", Blows.DamageBy.Select(d => d.ToString()).ToArray()));
        }

        // Each player gets one arcana from the last boss and, if there is one, one from the ending.
        private bool OpenLedger(float now)
        {
            if (!ChangeArcana(now)) return false;
            if (_ledger == null) _ledger = new SaveLedger(gifts: 2);
            return true;
        }

        protected override void EveryFrame() => _ledger?.Watch();

        // -- Before the run ---------------------------------------------------------------------------------

        private bool InHub(float now)
        {
            if (!Held(Arrived(HubScene) && !DialogManager.dialogInProgress && AllWizards(p => !Paused(p)), 3f, now)) return false;
            _report = Looks();
            return true;
        }

        // The hub shuffles the areas, and its level-lock wizard names the first one. The host asks again until
        // the next two fit as well: once per moment, because the game seeds each shuffle from the clock, and those
        // of one frame are all the same. Nobody walks to the portal before the own screen has the order.
        // Both runs of a test begin with this, and must begin alike.
        private bool StartRun(float now)
        {
            if (!_acted)
            {
                _report = "areas " + string.Join(", ", GameController.levelNameList.ToArray());
                if (!_route.SequenceEqual(GameController.levelNameList.Take(_route.Length)))
                {
                    if (!_isHost || now < _nextShuffle) return false;
                    _nextShuffle = now + ShuffleSec;
                    _shuffles++;
                    GameController.NextLevelName = _route[0];
                    return false;
                }
                _acted = true;
                _host.Note("areas", _report + (_isHost ? $" after {_shuffles} shuffles" : ""));
            }
            TakePortal(string.Empty, 1, now);
            if (!Held(Arrived(_route[0]), 2f, now)) return false;
            if (_ownDone) return true;
            string fresh = Standing();
            for (int slot = 0; slot < Players; slot++)
            {
                Player p = Wizard(slot)!;
                fresh += $" | {slot}: {LookOf(p)} spare {p.stockSkill?.skillID} health {p.health.CurrentHealthValue}/{p.health.healthStat.ModifiedValue}";
            }
            _report = fresh;
            if (GameController.tierCount != 0 || GameController.stageCount != 1) Wrong("a run does not begin here");
            CheckMode(first: _freshRun == "");
            if (_freshRun == "") _freshRun = fresh;
            else if (fresh != _freshRun) Wrong($"something is left of the first run, which began with {_freshRun}:");
            return true;
        }

        private void CheckMode(bool first)
        {
            bool rush = first && _mode == Rush, hard = first && _mode == Hard;
            if (Level.isBossRushMode != rush) Wrong($"boss rush is {Level.isBossRushMode}");
            if (GameController.startingDifficulty == HardDifficulty != hard) Wrong($"the starting difficulty is {GameController.startingDifficulty}");
        }

        // Only the one who talks has paid, once, when the talk is over.
        private bool Pay(Type kind, int buyer, float now)
        {
            if (_platinum < 0) _platinum = Player.platWallet.balance;
            Npc? person = Person(kind);
            if (person != null && !_seen)
            {
                _seen = true;
                _cost = RunChoiceSync.CostOf(person);
                if (_slot == buyer && _platinum < _cost) { Fail($"this player has {_platinum} platinum, the price is {_cost}"); return false; }
            }
            if (!Talk(kind, buyer, now) || !Held(InForce() != 0, 2f, now)) return false;
            if (!_ownDone) CheckPaid(buyer);
            _report = "in force " + InForce();
            return true;
        }

        private int _cost;

        private void CheckPaid(int buyer)
        {
            int paid = _platinum - Player.platWallet.balance;
            if (_cost <= 0 || paid != (_slot == buyer ? _cost : 0)) Wrong($"this player paid {paid} platinum, the price is {_cost} for slot {buyer}");
            if (_slot == buyer) _ledger!.Paid(_cost);
        }

        // What the wizards carry stays; the areas come in another order, the same for all.
        private bool StartOver(float now)
        {
            const int Buyer = 1;
            if (_loads == _loadsBefore && !LoadingScreen.loading)
            {
                Npc? person = Person(typeof(LoopNpc));
                if (!Ready || person == null) return false;
                if (now - _stepStart < 2f) // what the boss before has dropped is with its owner
                {
                    _platinum = Player.platWallet.balance;
                    _cost = RunChoiceSync.CostOf(person);
                    _carriedOver = CarriedRelics();
                }
                Talk(typeof(LoopNpc), Buyer, now);
                return false;
            }
            if (!Held(NewScene && OnFloor, 3f, now)) return false;
            if (_ownDone) return true;
            for (int i = 0; i < _route.Length; i++) _route[i] = GameController.levelNameList[i];
            _report = $"loop {GameController.loopCount} areas {string.Join(", ", _route)} {Standing()}";
            if (GameController.loopCount != 1 || GameController.tierCount != 0 || GameController.stageCount != 1 || SceneName != _route[0])
                Wrong("the run did not start over");
            if (CarriedRelics() != _carriedOver) Wrong($"the relics were {_carriedOver}");
            CheckPaid(Buyer);
            if (_isHost && GameController.loopCount == 1) _host.Pass("interaction.LoopNpc-guest", _report);
            return true;
        }

        private string _carriedOver = "";

        private static string CarriedRelics() => string.Join(" | ", Enumerable.Range(0, Players).Select(slot => Relics(Wizard(slot)!)).ToArray());

        private string _summaryTimes = "";

        // The rush is won with the summary of the run, on every screen; the host leads on from there and joins again.
        private bool HomeFromRush(float now)
        {
            if (_loads == _loadsBefore && !LoadingScreen.loading)
            {
                if (!SummaryStands()) return false;
                if (!_seen)
                {
                    _seen = true;
                    _seenAt = now;
                    CheckSummary();
                    _summaryTimes = TimesInSummary();
                }
                if (_isHost && now - _seenAt > 3f) _tap = "Confirm";
                return false;
            }
            HostJoinsAgain(_start, now);
            if (_stopped || !Held(Arrived(RoomScene), 2f, now)) return false;
            if (!_ownDone && !_seen) Wrong("no summary of the run on this screen");
            _report = $"in force {InForce()}, summary {_summaryTimes}";
            if (!_ownDone && InForce() != 0) Wrong("the boss rush is not over");
            return true;
        }

        // -- A floor ----------------------------------------------------------------------------------------

        private static string Standing()
        {
            string text = $"tier {GameController.tierCount} stage {GameController.stageCount} gold {Player.goldWallet.balance} debt {Player.goldDebtWallet.balance}";
            for (int slot = 0; slot < Players; slot++) text += $" relics{slot} {Relics(Wizard(slot)!)}";
            return text;
        }

        // The last boss waits in his room from the start.
        private static List<Entity> Enemies() => SoakSession.LivingEnemies().Where(e => !(e is Boss)).ToList();

        // By the game's own criteria: a dove or a rat takes itself off the list of enemies as it appears, and a pinata,
        // which stays on it to be hit, is left out by type as the game does itself (HealOnCrit). None of them attacks,
        // and no exit waits for them: they may be left on a floor that has no fights, as in the game alone.
        private static bool Fights(Entity e) => !(e is Pinata) && GameController.enemies.Contains(e.gameObject);

        private static List<SurvivalRoom> LockableRooms() => SceneThings.All<SurvivalRoom>().Where(room => !room.roomCleared).ToList();

        private static float Away(Component thing, Vector2 from) => Vector2.Distance(thing.transform.position, from);

        private bool NobodyThere(float now)
        {
            if (!Ready) return false;
            int enemies = Enemies().Count(Fights), rooms = LockableRooms().Count;
            _report = $"{enemies} enemies and {rooms} locked rooms";
            return Held(enemies == 0 && rooms == 0, 3f, now);
        }

        // -- Builds and wounds ------------------------------------------------------------------------------

        private const float WeakShare = 0.15f, SoulsEverySec = 2f;
        private BuildDeck? _deck;
        private readonly string[] _hands = new string[3];
        private bool _exposed;
        private float _nextSoul;
        private readonly bool[] _wasDead = new bool[3];
        private readonly int[] _hurtBy = new int[3], _healthBefore = new int[3];
        private int _falls, _soulRises;

        // The same on every screen.
        private BuildDeck Deck => _deck ??= new BuildDeck(Wardrobe.Seed, Players, Wardrobe.Relics(Wardrobe.NotInARun), Wardrobe.Outfits());

        // At the start of an area. Done once every screen shows the same for two seconds; the reports are compared.
        private bool PutOnBuild(int area, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            RandomBuild[] builds = Deck.Round(area);
            if (!_seen)
            {
                _seen = true;
                for (int slot = 0; slot < Players; slot++) _hands[slot] = Wardrobe.HandOf(builds[slot].Hand);
                _host.Note("build-" + _route[area], $"seed {Wardrobe.Seed}: {string.Join(" / ", builds.Select((build, slot) => Wardrobe.Describe(build, _hands[slot])).ToArray())}");
            }
            if (_isHost && Once(now, 1f))
                for (int slot = 0; slot < Players; slot++)
                {
                    Wardrobe.TakeOff(Wizard(slot)!);
                    Wardrobe.PutOn(Wizard(slot)!, builds[slot].Relics);
                }
            if (Due(now) && !_ownDone) Wardrobe.PutOnOwn(Wizard(_slot)!, builds[_slot].Outfit, Wardrobe.Arcana(_hands[_slot]));
            string shows = string.Join(" | ", Enumerable.Range(0, Players).Select(slot => LookOf(Wizard(slot)!) + " " + Relics(Wizard(slot)!)).ToArray());
            bool same = shows == _lastState;
            _lastState = shows;
            bool worn = now - _stepStart > 3f && Enumerable.Range(0, Players).All(slot => Wardrobe.Wears(Wizard(slot)!, builds[slot].Outfit, Wardrobe.Arcana(_hands[slot])));
            if (!Held(worn && same, SteadySec, now)) return false;
            if (!_ownDone) _report = shows;
            return true;
        }

        // Every frame of a fight. The game itself protects a wizard now and then, in a dash for one: so the protection of the other steps ends once, not again and again.
        private void Fighting(int turn)
        {
            if (!_hurt)
            {
                KeepPartyUnhurt();
                return;
            }
            int[] party = Enumerable.Range(0, Players).ToArray();
            int weak = WhoDoes.Weak(party, turn);
            Wardrobe.KeepStanding(WhoDoes.Stands(party, turn));
            if (!Ready) return;
            for (int slot = 0; slot < Players; slot++)
            {
                Player p = Wizard(slot)!;
                if (!_exposed)
                {
                    p.health.invulnerable = false;
                    _healthBefore[slot] = p.health.CurrentHealthValue;
                    // The others are well again, or after some fights there would be ghosts most of the time.
                    if (_isHost && !p.IsDead)
                    {
                        HurtRelics.ForgetBlow(p);
                        p.health.CurrentHealthValue = Mathf.Max(1, (int)((slot == weak ? WeakShare : 1f) * p.health.healthStat.ModifiedValue));
                    }
                }
                else if (p.health.CurrentHealthValue < _healthBefore[slot]) _hurtBy[slot]++;
                _healthBefore[slot] = p.health.CurrentHealthValue;
                CountFalls(slot);
            }
            _exposed = true;
        }

        private void CountFalls(int slot)
        {
            bool dead = Dead(slot);
            if (dead && !_wasDead[slot]) _falls++;
            if (!dead && _wasDead[slot]) _soulRises++;
            _wasDead[slot] = dead;
        }

        // Host: the souls that a ghost still lacks. Its player presses the button, as in a real run.
        private bool GetUp(float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            for (int slot = 0; slot < Players; slot++) CountFalls(slot);
            if (Dead(_slot)) _tap = "Confirm";
            if (_isHost && now >= _nextSoul)
            {
                _nextSoul = now + SoulsEverySec;
                for (int slot = 0; slot < Players; slot++)
                {
                    Ghost? ghost = Dead(slot) ? Spectate.GhostOf(slot) : null;
                    if (ghost != null && ghost.soulCount < ghost.soulRequired) LootManager.DropSoul(ghost.transform.position, ghost.soulRequired - ghost.soulCount);
                }
            }
            return Held(AllWizards(p => !p.IsDead), 2f, now);
        }

        // At the end: a run in which nobody was hurt, fell or got up would show nothing.
        private void JudgeWounds()
        {
            string text = $"hurt {string.Join(", ", _hurtBy.Select(n => n.ToString()).ToArray())} times, {_falls} falls, {_soulRises} got up again on the spot, seed {Wardrobe.Seed}";
            if (_hurtBy.All(n => n > 0) && _falls > 0 && _soulRises > 0) _host.Pass("wounds", text);
            else _host.Fail("wounds", text);
        }

        // fight: which floor of the run, counted from 1.
        private bool ClearFloor(int fight, float now)
        {
            Fighting(fight);
            if (!Ready) return false;
            List<Entity> enemies = Enemies();
            List<SurvivalRoom> rooms = LockableRooms();
            if (enemies.Count > 0) _seen = true;
            Player me = Wizard(_slot)!;
            _fights = _halt.Read() != Halt && enemies.Any(e => Away(e, me.transform.position) <= GroupRange);
            Blows.Counting = true;
            if (_isHost) Hunt(enemies, rooms, now);
            _report = $"{enemies.Count} enemies and {rooms.Count} locked rooms left, enemies seen: {_seen}"; // the same for all at the end
            return Held(_seen && enemies.Count == 0 && rooms.Count == 0, 2f, now);
        }

        // Host: those that a locked room waits for. Between two lots there is nobody for a moment.
        private static List<Entity> LockedIn(IEnumerable<SurvivalRoom> rooms) => rooms.Where(room => room.triggered)
            .SelectMany(room => (EnemyFactory[])AccessTools.Field(typeof(SurvivalRoom), "enemyFactories").GetValue(room) ?? new EnemyFactory[0])
            .Where(factory => factory != null).SelectMany(factory => factory.spawnedEnemies)
            .Where(e => e != null && e.health != null && e.health.CurrentHealthValue > 0).Select(e => (Entity)e).ToList();

        // Host: one group after the other. A locked room is finished before the party goes on.
        private void Hunt(List<Entity> enemies, List<SurvivalRoom> rooms, float now)
        {
            if (_next != null)
            {
                if (!AllWizards(p => p.fsm.currentStateName is "Idle" or "Run")) _movingAt = now;
                if (now - _movingAt >= StillSec || now - _nextAt >= HaltSec) PlaceParty(_next.Value, now);
                return;
            }
            if (now - _placedAt >= StillSec) _halt.Write(Go);
            bool locked = rooms.Any(room => room.triggered);
            if (_spotAt >= 0f)
            {
                List<Entity> group = enemies.Where(e => Away(e, _spot) <= GroupRange).ToList();
                float fought = now - _spotAt;
                if (group.Count == 0)
                {
                    if (fought > 1f) _spotAt = -1f;
                }
                else if (fought > GroupFightSec + StubbornSec)
                {
                    // Others may have come meanwhile: a locked room sends one lot after the other.
                    List<Entity> still = group.Where(_stubborn.Contains).ToList();
                    if (still.Count > 0)
                        Wrong("these cannot be beaten: " + string.Join(", ", still.Select(e => $"{e.name} {e.fsm?.currentStateName} {e.health.CurrentHealthValue}").ToArray()));
                    foreach (Entity enemy in still) enemy.fsm?.ChangeState("Dead", false);
                    _spotAt = now - GroupFightSec;
                    _stubborn.Clear();
                    _stubborn.AddRange(group);
                }
                else if (fought > GroupFightSec && Due(now))
                {
                    if (_stubborn.Count == 0) _stubborn.AddRange(group);
                    // One that a card brings lies there inactive for a second: no attack of the game can hit it then, and its
                    // number would be over nothing. Its turn comes when it stands.
                    foreach (Entity enemy in group.Where(e => e.gameObject.activeInHierarchy)) enemy.health.TakeDamage(Lethal());
                }
                return;
            }
            Vector2 from = locked ? _spot : (Vector2)Wizard(0)!.transform.position;
            // A dove flies over walls. Put into one, the wizards were freed by the game a second later, in the middle of a cast
            // (playthrough-lightning 2026-12-27_20-59-21, 266.8 s: 11 units away). So the party waits until somebody is where it can stand.
            var nearest = (locked ? LockedIn(rooms) : enemies).OrderBy(e => Away(e, from)).ToList();
            Entity? next = nearest.FirstOrDefault(e => HasRoom(e.transform.position));
            if (next != null || nearest.Count == 0) _nowhereSince = -1f;
            else if (_nowhereSince < 0f) _nowhereSince = now;
            else if (now - _nowhereSince > StubbornSec)
            {
                next = nearest[0];
                _host.Note("no-room", $"nobody can stand at {next.name}, {(Vector2)next.transform.position}");
                // The first place with room on the way there can be too far off to fight from. Then the party was put there again and again, and the floor was never
                // clear: a dove 14.9 units away behind a wall (playthrough-air 2026-12-28_17-12-11). No exit waits for a dove. For anybody else it is a fault.
                if (Away(next, RoomToward(next.transform.position, from)) > GroupRange && next.gameObject.activeInHierarchy)
                {
                    if (Fights(next)) Wrong($"nobody can get near {next.name}, {(Vector2)next.transform.position}, and an exit would wait for it");
                    next.health.TakeDamage(Lethal());
                    _nowhereSince = now;
                    return;
                }
            }
            if (next == null && nearest.Count > 0) return;
            if (next != null) GoTo(RoomToward(next.transform.position, from), now);
            else if (!locked)
            {
                SurvivalRoom? room = rooms.Where(r => !r.triggered && r.order == 0).OrderBy(r => Away(r, from)).FirstOrDefault();
                if (room != null && Ground.Inside(room) is Vector2 door) GoTo(door, now);
            }
        }

        private void GoTo(Vector2 spot, float now)
        {
            _next = spot;
            _nextAt = _movingAt = now;
            _halt.Write(Halt);
        }

        private void PlaceParty(Vector2 spot, float now)
        {
            // The middle of a room is often a pit: the party fell into it three to six times a run, and came back 1.5 s later ("over-a-pit" in 14 runs of 29 and 30 December).
            spot = Ground.Near(spot) ?? spot;
            _next = null;
            _spot = spot;
            _spotAt = _placedAt = now;
            _stubborn.Clear();
            List<Vector2> free = FreeAround(spot);
            for (int slot = 0; slot < Players; slot++)
            {
                // The host alone cannot move a guest's wizard by a little: that one is predicted.
                Player p = Wizard(slot)!;
                if (Away(p, spot) > StepAside) Place(p, free[slot % free.Count]);
            }
        }

        private static bool HasRoom(Vector2 spot) => Entity.GetAvailableNearbyLocations(spot, false).Count > 0;

        // This place, or the first one on the way back to where the wizards are that has room: put into a wall, the host's wizard was pushed out
        // of it by the game and the guests' copies of it walked on (playthrough-lightning 2026-12-28_12-22-49, 167 s: a dove at 304.2, -247.9).
        private static Vector2 RoomToward(Vector2 spot, Vector2 from)
        {
            float far = Vector2.Distance(spot, from);
            for (float gone = 0f; gone < far; gone += RoomStep)
            {
                Vector2 at = Vector2.MoveTowards(spot, from, gone);
                if (HasRoom(at)) return at;
            }
            return from;
        }

        private const float RoomStep = 0.5f;

        // Where a wizard can stand, next to this place.
        internal static List<Vector2> FreeAround(Vector2 spot)
        {
            List<Vector2> free = Entity.GetAvailableNearbyLocations(spot, false);
            return free.Count > 0 ? free : new List<Vector2> { spot };
        }

        private const int GuestAtDoctor = 1;

        // The host's game noted the relics that were sold; the doctor is told by a guest.
        private bool _doctor;
        protected override string[] MuseumPictures => new[] { _bought > 0 ? "ItemMerchant" : "", _doctor ? "Doctor" : "" };

        // A floor may have nothing but arcana for sale; the run must have sold something.
        private bool Purchase(int buyer, bool lastFloor, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            if (_relicWanted == "")
            {
                ItemStoreItem? first = RelicForSale(buyer, _hurt ? HurtPrices * DearestRelic : DearestRelic);
                if (first == null)
                {
                    if (!Held(true, 4f, now)) return false;
                    _report = "no relic for sale";
                    if (lastFloor && _bought == 0) Wrong("no floor of this run had a relic for sale");
                    return true;
                }
                if (!Once(now, 1f)) return false;
                _relicWanted = first.ID;
                int missing = first.Cost - Player.goldWallet.balance;
                if (_isHost && missing > 0)
                {
                    // For everybody, as when the host picks it up.
                    Player.goldWallet.Deposit(missing);
                    PickupSyncPatch.SendGold(0, missing);
                    _host.Note("gold-given", missing.ToString());
                }
            }
            string carriedAs = CarriedAs(Wizard(buyer)!, _relicWanted); // "" when it was chosen, see RelicForSale
            if (carriedAs != "")
            {
                if (!Held(true, 1.5f, now)) return false;
                if (!_ownDone) _bought++;
                // As the doctor's room leaves it on the screen of the one who talked to him; a run may have none.
                if (lastFloor && !_ownDone)
                {
                    _doctor = true;
                    if (_slot == GuestAtDoctor) RunData.miscNurseRoomFound = true;
                }
                _report = $"slot {buyer} has {_relicWanted}{(carriedAs == _relicWanted ? "" : " in " + carriedAs)}"; // the gold is compared once it has settled, in the check
                return true;
            }
            ItemStoreItem? shelf = SceneThings.All<StoreItem>().OfType<ItemStoreItem>().FirstOrDefault(s => s.ID == _relicWanted && s.promptTrigger != null);
            if (AllChose(_relicWanted) && shelf != null) BuyFrom(shelf, buyer, now);
            return false;
        }

        internal static List<TreasureChest> ClosedChests() => SceneThings.All<TreasureChest>()
            .Where(c => c.GetType() == typeof(TreasureChest) && !c.destroyed)
            .OrderBy(c => c.transform.position.y).ThenBy(c => c.transform.position.x).ToList();

        // One player hits every chest until it opens. What was in it shows in the check that follows.
        private bool OpenChests(int opener, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            List<TreasureChest> closed = ClosedChests();
            if (closed.Count > 0 && now - _stepStart > 1f)
            {
                TreasureChest chest = closed[0];
                Vector2 at = chest.transform.position;
                if (_spotAt < 0f || (at - _spot).magnitude > 0.5f)
                {
                    _spot = at;
                    _spotAt = now;
                    _opened++;
                    _moved = false;
                }
                if (_isHost && !_moved && now - _spotAt >= SwingSec)
                {
                    _moved = true;
                    if (Away(Wizard(opener)!, at) > StepAside) Place(Wizard(opener)!, FreeAround(at + 1.5f * Vector2.down)[0]);
                }
                // The blow at the chest before is over by then, see _halt. The guest's own screen shows it at the chest a
                // moment after the host put it there, and a blow before that starts from the old place.
                if (_slot == opener && now - _spotAt >= SwingSec + StillSec && Away(Wizard(opener)!, at) <= StepAside)
                {
                    _goal = at;
                    _strikes = true;
                    _tap = "Skill0";
                }
                if (_isHost && now - _spotAt > StubbornSec && Due(now))
                {
                    _host.Note("chest-pushed", $"slot {opener} did not open the one at {at}");
                    AttackInfo blow = Lethal();
                    blow.entity = Wizard(opener);
                    chest.health.TakeDamage(blow, Wizard(opener), true);
                }
            }
            if (!Held(closed.Count == 0, 2.5f, now)) return false;
            _host.Note("chests", _opened.ToString()); // a screen that hears of two at once counts one
            return true;
        }

        // stage: below 0 in a boss room, which has no number of its own.
        private bool Check(int tier, int stage, float now)
        {
            KeepPartyUnhurt();
            if (!Ready) return false;
            string state = Standing();
            bool same = state == _lastState;
            _lastState = state;
            if (!Held(same, SteadySec, now)) return false;
            if (_ownDone) return true;
            _report = state;
            string left = string.Join(", ", SceneThings.All<Enemy>()
                .Where(e => e.health != null && e.health.CurrentHealthValue > 0 && e.fsm != null && e.fsm.currentStateName != "Dead" && Fights(e))
                .Select(e => $"{e.name} at {(Vector2)e.transform.position}").ToArray());
            if (left != "") Wrong("enemies are left: " + left);
            if (SceneEnemySync.UnboundCount > 0) Wrong($"{SceneEnemySync.UnboundCount} enemies without an id");
            if (!AllWizards(p => !p.IsDead)) Wrong("somebody is dead");
            if (GameController.tierCount != tier || stage >= 0 && GameController.stageCount != stage) Wrong($"expected tier {tier} stage {stage}");
            return true;
        }

        // -- Bosses -----------------------------------------------------------------------------------------

        // Host: he falls by damage. If blows do nothing to him, by his own state, which a note tells.
        private void EndFight(Boss boss, float fought)
        {
            if (!_isHost || fought <= BossFightSec || !Due(Time.unscaledTime)) return;
            if (fought <= BossFightSec + StubbornSec) boss.health.TakeDamage(Lethal());
            else if (!_pushed)
            {
                _pushed = true;
                _host.Note("boss-pushed", $"{boss.name} in {boss.fsm.currentStateName} with {boss.health.CurrentHealthValue} health");
                boss.fsm.ChangeState("Dead", false);
            }
        }

        // Ends when the boss is gone and the duel is on, or the exit open because a relic rules the duel out.
        private bool BossFight(int area, float now)
        {
            if (BossDuel.Current >= BossDuel.Phase.Fight)
            {
                if (_bossStates.Count < StatesWanted && !_ownDone)
                    Wrong("the boss was only seen in " + string.Join(", ", _bossStates.ToArray()));
                if (_hurt) // the duel is the game's own: whoever fell gets up for it, and everybody can fall in it
                {
                    Wardrobe.KeepStanding(-1);
                    Array.Clear(_wasDead, 0, _wasDead.Length);
                }
                return !BossDuel.CountingDown;
            }
            var room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (room == null || !Ready)
            {
                KeepPartyUnhurt();
                return false;
            }
            Boss? boss = FightingBoss(room);
            if (boss != null && !Falling(boss)) Fighting(area);
            else if (boss == null || !_hurt) KeepPartyUnhurt(); // after his fall whoever has fallen stays so until the duel
            if (boss == null)
            {
                WalkIntoBossRoom(room);
                return false;
            }
            if (!_seen)
            {
                _seen = true;
                _seenAt = now;
            }
            _bossStates.Add(boss.fsm.currentStateName);
            _fights = !Falling(boss);
            Blows.Counting = true;
            EndFight(boss, now - _seenAt);
            return false;
        }

        // The bots fight it out for a while; then the host ends it for all but one. Where the boss left only one standing the game calls no duel: the way out is
        // open and the others lie on. In a real run the last one can leave with them so (boss-duel-alone-3p); here they get up as on a floor, for the steps after this.
        private bool Duel(float now)
        {
            if (BossDuel.Current == BossDuel.Phase.Fight && !BossDuel.CountingDown)
            {
                if (!_seen)
                {
                    _seen = true;
                    _seenAt = now;
                }
                _bot.Versus = _fights = true;
                if (_isHost && now - _seenAt > DuelSec && Due(now))
                {
                    List<Player> up = Enumerable.Range(0, Players).Select(slot => Wizard(slot)!).Where(p => p != null && !p.IsDead).ToList();
                    if (up.Count > 1) up[0].health.TakeDamage(Lethal());
                }
                return false;
            }
            _bot.Versus = false;
            if (BossDuel.Current != BossDuel.Phase.Exit || GameController.pvp) return false;
            bool noDuel = !_seen && BossDuel.Winner < 0;
            if (noDuel && _hurt ? !GetUp(now) : !AllWizards(p => !p.IsDead)) return false;
            _report = noDuel ? "no duel" : "winner " + BossDuel.Winner;
            return true;
        }

        // As on the way from the hub to the first floor, so that there is a run which can be won.
        private bool StraightToLastBoss(float now)
        {
            if (Once(now, 1f))
            {
                RunData.InitRun();
                if (_isHost) GameController.LoadLevel(LastBossScene);
            }
            return Held(Arrived(LastBossScene), 1f, now);
        }

        private bool ThirdForm => _wonBefore && _mode != Rush;

        private static GameObject[] LampsLeft(FinalBossRoomEventHandler room) =>
            ((GameObject[])AccessTools.Field(typeof(FinalBossRoomEventHandler), "superModeLamps").GetValue(room)).Where(lamp => lamp != null).ToArray();

        // The way to the third form. True once they are gone.
        private bool LampsAreBroken(FinalBossRoomEventHandler room, float now)
        {
            const int Breaker = 1;
            GameObject[] left = LampsLeft(room);
            if (!ThirdForm || left.Length == 0) return true;
            if (left.All(lamp => lamp.activeInHierarchy)) _lampsSeen = Math.Max(_lampsSeen, left.Length);
            if (_spotAt < 0f)
            {
                _spotAt = now;
                _spot = left.Select(lamp => (Vector2)lamp.transform.position).OrderBy(at => at.x).ThenBy(at => at.y).First("a lamp that is left");
                if (_isHost) Place(Wizard(Breaker)!, FreeAround(_spot + 1.5f * Vector2.down)[0]);
            }
            if (now - _spotAt >= LampSec)
            {
                if (_isHost) Wrong($"{left.Length} lamps do not break: {left[0].name}, {(left[0].activeInHierarchy ? "shown" : "not shown by this save")}");
                return true;
            }
            if (now - _spotAt < StillSec || !Due(now) || !_isHost && _slot != Breaker) return false;
            foreach (GameObject lamp in left)
                if (_isHost != ((Vector2)lamp.transform.position - _spot).magnitude < 0.5f)
                    foreach (Destructible prop in lamp.GetComponentsInChildren<Destructible>())
                        if (!_isHost)
                        {
                            AttackInfo blow = Lethal();
                            Player breaker = Wizard(Breaker)!;
                            blow.entity = breaker;
                            blow.skillCategory = breaker.skillCategory;
                            prop.health.TakeDamage(blow, breaker, true);
                        }
                        else
                        {
                            // The guests show what breaks as struck.
                            Diagnostics.SyncRecorder.StepApart(NoBlow, fewer: "snd/ImpactPhysicalLight,cos/HitSparkEmitter");
                            if (prop.fsm == null || !prop.fsm.HasState("Dead")) prop.Break();
                            else if (prop.fsm.currentStateName != "Dead") prop.fsm.ChangeState("Dead", false);
                            Diagnostics.SyncRecorder.StepOver(NoBlow);
                        }
            return false;
        }

        // Every screen, when he gets up.
        private void CheckLamps(FinalBossRoomEventHandler room)
        {
            int left = LampsLeft(room).Count(lamp => lamp.activeInHierarchy);
            _host.Note("lamps", $"{_lampsSeen} seen, {left} left");
            if (ThirdForm ? _lampsSeen == 0 : _lampsSeen + left > 0) Wrong($"{_lampsSeen} lamps seen, but the host's room has {(ThirdForm ? "some" : "none")}");
            if (left > 0) Wrong($"{left} lamps are still here");
        }

        private bool LastBoss(float now)
        {
            int expected = ThirdForm ? 3 : 2;
            if (_arcanaBefore == 0) _arcanaBefore = ArcanaInSave();
            if (BossDuel.Current >= BossDuel.Phase.Fight)
            {
                _report = "forms " + string.Join(", ", _forms.Select(f => f.ToString()).ToArray());
                if (!_ownDone && !_forms.SequenceEqual(Enumerable.Range(1, expected))) Wrong($"expected {expected} forms");
                return !BossDuel.CountingDown;
            }
            KeepPartyUnhurt();
            var room = SceneThings.All<BossRoomEventHandler>().OfType<FinalBossRoomEventHandler>().FirstOrDefault();
            if (room == null || !Ready) return false;
            var boss = FightingBoss(room) as FinalBoss;
            if (boss == null)
            {
                var trigger = room.GetComponent<Collider2D>();
                if (trigger.enabled && !LampsAreBroken(room, now)) return false; // the others go in after the host's wizard
                BossSyncProof.EnterThroneRoom(trigger, Players);
                if (!BossSyncProof.FarFromTrigger(trigger, Wizard(_slot)!.transform.position)) WalkIntoBossRoom(room);
                return false;
            }
            int form = BossSyncProof.FormOf(boss);
            if (form == 0) return false; // his entrance
            if (_forms.Count == 0 || _forms[_forms.Count - 1] != form)
            {
                if (_forms.Count == 0) CheckLamps(room);
                _forms.Add(form);
                _formAt = now;
                _pushed = false;
                Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=last-boss-form-" + form);
            }
            _fights = !Falling(boss);
            Blows.Counting = true;
            if (!Falling(boss)) EndFight(boss, now - _formAt);
            return false;
        }

        // -- After the win ----------------------------------------------------------------------------------

        // The summary of the last level leads to the ending. Everybody has won, in their own save.
        private bool Win(float now)
        {
            if (SceneName != EndingScene) // the last summary gives a crown; after this it is a draw
                foreach (PlayerRunData wizard in RunData.prdDict.Values) wizard.winTokenCount = 1;
            if (!(LeaveFloor(now, 1) && Arrived(EndingScene))) return false;
            if (_ownDone) return true;
            _unlocksBefore = UnlocksInSave();
            int arcana = ArcanaInSave();
            _host.Note("arcana-in-save", $"{_arcanaBefore} before the last boss, {arcana} now");
            if (!GameDataManager.GameCleared) Wrong("this save does not know that the last boss was beaten");
            if (arcana <= _arcanaBefore) Wrong($"no new arcana in this save: {arcana}");
            if (_isHost && _wholeRun && Enumerable.Range(0, Players).Any(slot => Blows.DamageBy[slot] == 0)) Wrong("a wizard never hit anything in the whole run");
            return true;
        }

        private void JudgeSave()
        {
            string foreign = _ledger!.Judge(_host);
            if (foreign != "") Wrong("this save took in what is not this player's: " + foreign);
        }

        // The end of a run of many minutes: without AttackMemory all its attacks would still be there, on every screen.
        private void JudgeMemory()
        {
            if (!_wholeRun) return;
            string? fault = AttackMemory.Fault();
            if (fault == null) _host.Pass("attacks-forgotten", "");
            else _host.Fail("attacks-forgotten", fault);
        }

        private bool SavesAfterRush(float now)
        {
            if (!CheckSaves(now)) return false;
            if (_ownDone) return true;
            _report = BestRunTimes();
            JudgeSave();
            JudgeMemory();
            return true;
        }

        private bool SavesAfterWin(float now)
        {
            if (!CheckSaves(now)) return false;
            if (_ownDone) return true;
            if (ArcanaInSave() <= _arcanaBefore) Wrong("the new arcana is gone from this save");
            _report = BestRunTimes();
            JudgeSave();
            JudgeMemory();
            if (_hurt && _isHost) JudgeWounds(); // the damage is decided there
            return true;
        }
    }
}
#endif
