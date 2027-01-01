#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The random players with a seed, in menus: what three of them press while the level changes, a boss falls or a round ends (MenuPlan makes
    // the list). moments-random draws the same for casts.
    //   moments-random-menus          co-op: hub, floor, next floor, boss room, the boss falls, hub again; five times
    //   moments-random-menus-versus   the room of versus, the arena, a round ends, the room again; five times
    // The deeds: pause menu, equipment, large map, wheel of expressions, a talk and a shop in the own room, a guest that leaves, and one that
    // comes back just as the host loads. In versus such a guest can find a round running, which it only watches: the host ends that one (LetIn). Their moments: before the change, in its very frame, during the loading screen, on arrival.
    // Judged after each event, first with everything as the players left it, then after each has closed it by its buttons (MenuVerdict):
    // all are on the same floor; every screen knows who pauses, and nobody has a menu of somebody else; time runs, unless all pause in co-op;
    // nothing is left open; every wizard walks, on every screen.
    //   event-<n>       only one that failed, with the seed, the place and the deeds
    //   deed-<kind>     so often tried, and open so often on its player's screen; none is a fail
    // -Seed n gives the same list again. The host's recordings hold it (moments-menus-<seed>.txt), and each event that failed alone
    // (moments-menus-<seed>-<n>.txt); -MomentList plays such a file.
    // A level that is loaded without a walk through a portal holds everybody "Paused"; the test frees them after 5 s, once in each level
    // (SoakSession.Unpause). So a wizard that only this would have held is not found here, but by the playthroughs, which walk.
    // Without the fix: in PauseSyncPatch.cs, TickSession, leave out NetManager.SendMsg after SetMenuOpen(own, ownMenu). Expected then: event-<n> fails with "screen says".
    [Scenario("moments-random-menus")]
    [Scenario("moments-random-menus-versus")]
    internal sealed class MenuMomentsProof : SweepSession, IAutoTestScenario
    {
        private const int Wizards = 3;
        private const string Ready = "ready", Go = "go", Look = "look", Close = "close", Walk = "walk", VersusRoom = "PvP";
        private const float LeadSec = 1f, AnswerSec = 20f, FreeSec = 20f, StepSec = 0.35f, FallSec = 0.2f, OverSec = 1.5f, ActLimitSec = 60f;
        private const int WalkSteps = 8, WalkTries = 3, MostFindings = 5;
        private const KeyCode WheelKey = KeyCode.T;
        private static readonly string[] KeeperOf = { "spells", "wardrobe", "relics", "loadout-equip" };
        private static readonly Vector2[] Ways = { Vector2.right, Vector2.left, Vector2.down, Vector2.up };

        private readonly MenuDriver _driver = new MenuDriver();
        private string _mapIn = ""; // versus: a scene in which the game would open its large map
        private readonly MenuUse _menus;
        private readonly int _seed;
        private readonly List<MenuEvent> _plan = new List<MenuEvent>();
        private readonly string _cannotRead = "";
        private readonly BoolVarStatMod _survives = new BoolVarStatMod("MenuMomentsStands", true, 0);

        // This screen, since the order.
        private MenuEvent? _event;
        private string _stage = "", _target = "", _error = "";
        private MenuAct? _act;
        private Entity? _boss;
        private bool _acted, _opened, _said, _here;
        private float _startAt, _changeAt = -1f, _loadingAt = -1f, _arrivedAt = -1f, _wheelUntil = -1f, _walkFrom = -1f;
        private readonly Vector2?[] _last = new Vector2?[Wizards];
        private readonly float[] _paths = new float[Wizards];

        // Host.
        private List<string> _problems = new List<string>();
        private readonly Dictionary<MenuDeed, int> _tried = new Dictionary<MenuDeed, int>(), _open = new Dictionary<MenuDeed, int>();
        private readonly int[] _walks = new int[Wizards];
        private int _played, _well;

        public MenuMomentsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _menus = new MenuUse(_driver);
            var config = Plugin.AutoTestScenario.ConfigFile;
            _seed = config.Bind("AutoTest", "Seed", 1, "").Value;
            string file = config.Bind("AutoTest", "MomentList", "", "").Value;
            try { _plan = file != "" ? MenuPlan.Read(File.ReadAllText(file)) : MenuPlan.Make(_seed, Wizards, Versus); }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { _cannotRead = e.Message; }
            MenuDriver.Apply();
            InputCapture.SetScriptedProvider(Poll);
            SceneManager.sceneLoaded += OnLevel;
            Application.logMessageReceived += OnLog;
        }

        protected override string? CannotRun => Guests != Wizards - 1 ? "this test needs exactly two guests"
            : _plan.Count == 0 ? $"no event in the list {_cannotRead}" : null;
        protected override bool MayLoseConnection => true;
        protected override bool ComesBack => true;
        protected override string Whereabouts => $"{_event} {_stage}";

        private void OnLevel(Scene scene, LoadSceneMode mode)
        {
            if (Versus && NextLevelLoader.InTierScene(scene.name)) _mapIn = scene.name;
            if (_stage == Go && scene.name == _target && _changeAt < 0f) _changeAt = Time.unscaledTime;
        }

        private void OnLog(string text, string stack, LogType type)
        {
            if (type == LogType.Exception && _error == "") _error = text + " " + stack.Trim().Split('\n')[0];
        }

        // -- Every screen --------------------------------------------------------------------------

        // While the connection is gone the mod knows no slot.
        private int Me => Test.IsHostRole ? 0 : _me.Slot;
        private bool Away => !Test.IsHostRole && (!NetManager.IsConnected || NetManager.OwnSlot != _me.Slot);

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (!Versus) KeepAllStanding();
            if (isNew)
            {
                _stage = order[1];
                _said = false;
                Begin(order, now);
            }
            Watch(now);
            if (_said || Away || !(Reply(now) is string reply)) return;
            _said = true;
            Answer(order, reply);
        }

        private void Begin(string[] order, float now)
        {
            switch (_stage)
            {
                case Ready:
                    _event = MenuEvent.Read(order[2]);
                    _target = order[3];
                    _act = _event.Acts.FirstOrDefault(act => act.Wizard == Me);
                    _error = "";
                    _changeAt = _loadingAt = _arrivedAt = _startAt = -1f;
                    _acted = _opened = false;
                    _here = _event.ByBlow;
                    if (Own == null) break;
                    if (_event.From == MenuPlace.Room) MenuUse.PlaceMissing(new Vector2(float.Parse(order[4], Invariant), float.Parse(order[5], Invariant)));
                    // The duel between the wizards comes after the fall of a boss, and nobody could walk on. The game holds none while one carries this.
                    if (_event.ByBlow && !Versus && Wizard(0) != null && !Wizard(0).inventory.ContainsItem(BuffWithFriendship.staticID))
                        Wardrobe.PutOn(Wizard(0), new[] { BuffWithFriendship.staticID });
                    break;
                case Go:
                    // The clock of the computer is the same for all; a frame can be long, so not from when the order was read.
                    _startAt = now + (long.Parse(order[2]) - DateTime.UtcNow.Ticks) / (float)TimeSpan.TicksPerSecond;
                    _boss = Versus ? null : FindBoss();
                    break;
                case Close:
                    LetWheelGo();
                    _driver.Run(_menus.CancelAll());
                    break;
                case Walk:
                    Array.Clear(_last, 0, Wizards);
                    Array.Clear(_paths, 0, Wizards);
                    _walkFrom = now;
                    break;
            }
        }

        private static IFormatProvider Invariant => System.Globalization.CultureInfo.InvariantCulture;

        // Null: not yet.
        private string? Reply(float now)
        {
            switch (_stage)
            {
                case Ready:
                    // A wizard that shall talk is put beside the keeper by the host, until its own screen says that he hears it.
                    return Own != null && (_act == null || !AtKeeper(_act) || MenuUse.Reaches(KeeperOf[_act.Keeper])) ? Ready : null;
                case Go:
                    // Who has left says so when it is back.
                    bool over = _act == null || (_act.Deed >= MenuDeed.Leave ? _opened && !LoadingScreen.loading && Own != null
                        : _acted && !_driver.Busy && _wheelUntil < 0f && now > _startAt + 1f);
                    return over ? _opened ? "opened" : "done" : null;
                case Look: return LookHere().Write();
                case Close: return _driver.Busy ? null : _driver.Failure == "" ? "closed" : _driver.Failure;
                case Walk: return now > _walkFrom + (WalkSteps + 1) * StepSec ? LookHere().Write() : null;
                default: return null;
            }
        }

        private static bool AtKeeper(MenuAct act) => act.Deed == MenuDeed.Talk || act.Deed == MenuDeed.Shop;

        private void KeepAllStanding()
        {
            foreach (Player? wizard in GameController.playerScripts)
                if (wizard != null && wizard.health != null && !wizard.health.deathProof.CurrentValue) wizard.health.deathProof.AddMod(_survives);
        }

        private void Watch(float now)
        {
            if (_stage == Go && _event != null)
            {
                if (_here)
                {
                    bool fallen = Versus ? !Arena.RoundRunning : !IsLiving(_boss);
                    if (_changeAt < 0f && now >= _startAt && fallen) _changeAt = now;
                    if (_changeAt >= 0f) { _loadingAt = _changeAt + FallSec; _arrivedAt = _changeAt + OverSec; }
                }
                else
                {
                    if (_loadingAt < 0f && now >= _startAt && LoadingScreen.loading) _loadingAt = now;
                    if (_arrivedAt < 0f && _changeAt >= 0f && !LoadingScreen.loading && Own != null) _arrivedAt = now;
                }
                if (_act != null && !_acted && _act.Deed >= MenuDeed.Leave && now >= MomentOf(_act))
                {
                    _acted = true;
                    Test.Note("dropped", F4HardDrop.Execute());
                }
                if (_act != null && _acted) _opened |= IsOpen(_act.Deed);
            }
            if (_stage == Walk)
                for (int slot = 0; slot < Wizards; slot++)
                {
                    if (Wizard(slot) == null) continue;
                    Vector2 at = Wizard(slot).transform.position;
                    float step = _last[slot] is Vector2 before ? Vector2.Distance(at, before) : 0f;
                    if (step < 1f) _paths[slot] += step; // more is a new place
                    _last[slot] = at;
                }
            if (_wheelUntil >= 0f && now >= _wheelUntil) LetWheelGo();
        }

        private void LetWheelGo()
        {
            UnityKeys.Set(WheelKey, false);
            _wheelUntil = -1f;
        }

        private static bool IsOpen(MenuDeed deed)
        {
            if (deed == MenuDeed.Wheel) return PingEmote.WheelOpen;
            var open = MenuUse.OpenNow();
            string own = ":P" + InputCapture.LocalSlot;
            return deed == MenuDeed.Pause ? open.Contains("pause") : deed == MenuDeed.Map ? open.Contains("map") : deed == MenuDeed.Talk ? open.Contains("dialogue")
                : deed == MenuDeed.Equipment ? open.Contains("equipment" + own)
                : deed == MenuDeed.Shop ? open.Any(o => o.EndsWith(own, StringComparison.Ordinal) && !o.StartsWith("equipment", StringComparison.Ordinal))
                : !NetManager.IsConnected;
        }

        private MenuLook LookHere() => new MenuLook
        {
            Slot = Me, Scene = SceneManager.GetActiveScene().name, Floor = $"{GameController.tierCount}-{GameController.stageCount}",
            Paused = new string(Enumerable.Range(0, Wizards).Select(slot => PauseSync.IsMenuOpen(slot) ? '1' : '0').ToArray()),
            State = Own != null && Own.fsm != null ? Own.fsm.currentStateName : "none", Error = _error, Loading = LoadingScreen.loading,
            WorldPaused = PauseSync.WorldPaused, OwnPause = GameUI.pauseMenu != null && GameUI.pauseMenu.paused, Wheel = PingEmote.WheelOpen,
            Time = Time.timeScale, Open = MenuUse.OpenNow(), Paths = (float[])_paths.Clone(),
        };

        // The input of this frame. A level that is there since this frame has already said so (OnLevel).
        private InputState Poll()
        {
            float now = Time.unscaledTime;
            if (_bot.Mode == BotMode.Stroll) return _bot.Poll(); // CheckSync, at the end
            if (_stage == Go && _act != null && !_acted && _act.Deed < MenuDeed.Leave && now >= MomentOf(_act))
            {
                _acted = true;
                Do(_act, now);
            }
            var state = _driver.Poll();
            if (_stage != Walk || _driver.Busy) return state;
            int step = (int)((now - _walkFrom) / StepSec);
            if (step < WalkSteps) state.MoveVector = Ways[step % Ways.Length];
            return state;
        }

        private float MomentOf(MenuAct act)
        {
            float from = act.Moment == MenuMoment.Before ? _startAt : act.Moment == MenuMoment.Change ? _changeAt : act.Moment == MenuMoment.Loading ? _loadingAt : _arrivedAt;
            if (from < 0f) return float.MaxValue;
            return act.Moment == MenuMoment.Before && act.Deed != MenuDeed.Join ? from - act.Ms / 1000f : act.Deed == MenuDeed.Join ? from : from + act.Ms / 1000f;
        }

        private void Do(MenuAct act, float now)
        {
            switch (act.Deed)
            {
                case MenuDeed.Pause: _driver.Run(_driver.Tap("Menu")); break;
                case MenuDeed.Equipment: _driver.Run(_driver.Tap("EquipMenu")); break;
                case MenuDeed.Map: _driver.Run(_driver.Tap("Map")); break;
                case MenuDeed.Talk: _driver.Run(_driver.Tap("Interact")); break;
                case MenuDeed.Shop: _driver.Run(Talk(KeeperOf[act.Keeper])); break;
                case MenuDeed.Wheel:
                    UnityKeys.Set(WheelKey, true);
                    _wheelUntil = now + act.HeldMs / 1000f;
                    break;
            }
        }

        // As a player does it: until the menu is there, and no longer than the talk takes. Nobody comes that far in every case.
        private IEnumerator Talk(string keeper)
        {
            for (int i = 0; i < 12 && !IsOpen(MenuDeed.Shop) && (i == 0 || !LoadingScreen.loading && SceneManager.GetActiveScene().name != _target); i++)
            {
                yield return _driver.Tap(GameUI.dialogManager != null && GameUI.dialogManager.IsActive ? "Confirm" : "Interact");
                if (!MenuUse.Reaches(keeper)) yield break;
            }
        }

        // -- Host ------------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = false; // guests leave: the recordings are compared from the end on (CheckSync)
            Test.Note("seed", $"{_seed}, {_plan.Count} events");
            string folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "wol-recordings"); // the harness keeps it with the run
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"moments-menus-{_seed}.txt"), MenuPlan.Write(_seed, Versus, _plan));
            MenuPlace? at = Versus ? (MenuPlace?)null : MenuPlace.Room; // co-op begins in the hub
            int found = 0;
            foreach (var one in _plan)
            {
                // Also after a fault: the next event begins as if there had been none.
                if (at != one.From) yield return BeginAt(one);
                _problems = new List<string>();
                yield return PlayEvent(one);
                _played++;
                at = one.To;
                if (_problems.Count == 0) { _well++; continue; }
                File.WriteAllText(Path.Combine(folder, $"moments-menus-{_seed}-{one.Number}.txt"), MenuPlan.Write(_seed, Versus, new[] { one }));
                Test.Fail("event-" + one.Number, $"{string.Join("; ", _problems.Distinct().ToArray())} (seed {_seed}, {one})");
                if (++found >= MostFindings)
                {
                    Test.Note("stopped", $"{found} events failed; those after {one.Number} were not played");
                    break;
                }
                at = null;
            }
            if (SceneManager.GetActiveScene().name != SceneOf(MenuPlace.Room, 0)) yield return Load(SceneOf(MenuPlace.Room, 0));
            yield return CheckSync();
        }

        private IEnumerator BeginAt(MenuEvent one)
        {
            string scene = SceneOf(one.From, one.Lap);
            Command(Close);
            yield return Answers(Close, 30f, Slots);
            // It would be there at once, and not be loaded.
            if (SceneManager.GetActiveScene().name == scene) yield return Load(one.From == MenuPlace.Room ? SceneOf(MenuPlace.Floor, one.Lap) : SceneOf(MenuPlace.Room, one.Lap));
            yield return Load(scene);
            yield return GetFree();
        }

        private string SceneOf(MenuPlace place, int lap)
        {
            var floors = GameController.levelNameList;
            string next = floors[(lap + 1) % floors.Count];
            return place == MenuPlace.Room ? (Versus ? VersusRoom : ScenarioGates.HubScene) : Versus ? Arena.Scene
                : place == MenuPlace.Floor ? floors[lap % floors.Count] : place == MenuPlace.NextFloor ? next : GameController.bossLevelNameDict[next];
        }

        private IEnumerable<int> Slots => Enumerable.Range(0, Wizards);
        private string SaysOf(int slot) => slot == 0 ? _hostReply : GuestSays(slot);
        private string _hostReply = "";
        private bool AllSay(IEnumerable<int> who) => who.All(slot => SaysOf(slot) != "");

        private void Command(string stage, params string[] what)
        {
            _hostReply = "";
            Order(stage, what);
        }

        private new void Answer(string[] order, string what)
        {
            if (Test.IsHostRole) _hostReply = what;
            else base.Answer(order, what);
        }

        // An answer that does not come is a finding of this event, not the end of the run.
        private IEnumerator Answers(string stage, float sec, IEnumerable<int> who)
        {
            var asked = who.ToList();
            float until = Time.unscaledTime + sec;
            yield return Until("answers-" + stage, sec + 5f, () => AllSay(asked) || Time.unscaledTime >= until);
            foreach (int slot in asked.Where(slot => SaysOf(slot) == "")) _problems.Add($"P{slot} did not get done with \"{stage}\" within {sec:F0} s");
        }

        private List<MenuLook> Looks() => Slots.Where(slot => SaysOf(slot) != "").Select(slot => MenuLook.Read(SaysOf(slot))).ToList();

        private IEnumerator PlayEvent(MenuEvent one)
        {
            string target = SceneOf(one.To, one.Lap);
            if (one.ByBlow)
            {
                if (Versus) yield return Bell();
                else yield return BringBoss();
            }
            Vector2 middle = Wizard(0).transform.position;
            Command(Ready, one.ToString(), target, middle.x.ToString("R", Invariant), middle.y.ToString("R", Invariant));
            yield return Wait(0.5f); // the keepers are there
            foreach (var act in one.Acts.Where(AtKeeper)) yield return Approach(act);
            yield return Answers(Ready, AnswerSec, Slots);
            if (_problems.Count > 0) yield break;

            // In versus two of three fall, others each time; the round ends with the second.
            int stands = MenuEvent.WinnerOf(one.Number, Wizards);
            if (one.ByBlow && Versus) yield return Kill((stands + 1) % Wizards);

            float lead = one.LeadSec(LeadSec), start = Time.unscaledTime + lead;
            Command(Go, (DateTime.UtcNow.Ticks + (long)(lead * TimeSpan.TicksPerSecond)).ToString());
            yield return Until("start", lead + 5f, () => Time.unscaledTime >= start);
            if (one.Gone is MenuAct gone && gone.Deed == MenuDeed.Join)
            {
                yield return Until("guest-is-gone", 60f, () => !NetManager.IsSlotConnected(gone.Wizard));
                yield return Until("guest-calls-again", ComeBackLimitSec, () => NetManager.IsSlotConnected(gone.Wizard));
                float load = Time.unscaledTime + gone.Ms / 1000f;
                yield return Until("guest-is-coming-in", 10f, () => Time.unscaledTime >= load);
            }
            if (!one.ByBlow)
            {
                yield return Until("free-to-load", 30f, () => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty);
                GameController.LoadLevel(target);
            }
            else if (Versus) yield return Kill((stands + 2) % Wizards);
            else yield return Fell(_boss!, "boss-falls");

            // Until the host has noticed, whoever left seems to be there still.
            if (one.Gone is MenuAct left)
            {
                if (Versus && target == Arena.Scene) yield return LetIn(one, left.Wizard);
                yield return Answers(Go, ComeBackLimitSec, new[] { left.Wizard });
            }
            float limit = Time.unscaledTime + (one.Gone != null ? ComeBackLimitSec : LoadTimeoutSec);
            yield return Until("everybody-there", ComeBackLimitSec + 10f, () => EverybodyThere(target) || Time.unscaledTime > limit);
            if (!EverybodyThere(target))
            {
                _problems.Add($"not everybody arrived in {target}: {string.Join(", ", LaneLink.Guests.Select(g => $"P{g.Key} in {g.Value.World.Scene}{(g.Value.World.Loading ? " (loading)" : "")}").ToArray())}");
                yield break;
            }
            Loads++;
            yield return Answers(Go, ActLimitSec, Slots);
            foreach (var act in one.Acts) Count(act, SaysOf(act.Wizard));
            // What goes on by itself ends: a fall, a level's title, news under way.
            yield return Wait(one.ByBlow ? 4f : 2f);
            yield return Judged(Look, screens => MenuVerdict.WhileOpen(screens, Versus));

            Command(Close);
            yield return Answers(Close, 30f, Slots);
            foreach (int slot in Slots.Where(slot => SaysOf(slot) != "" && SaysOf(slot) != "closed")) _problems.Add($"P{slot}: {SaysOf(slot)}");
            yield return Judged(Look, MenuVerdict.Closed);
            if (Versus && target == Arena.Scene) yield return Bell(); // until then nobody may walk
            yield return GetFree();
            yield return Judged(Walk, screens =>
            {
                var walkers = Slots.Where(slot => !Wizard(slot).IsDead).ToList();
                var stuck = MenuVerdict.Walked(screens, walkers);
                if (stuck.Count == 0) foreach (int slot in walkers) _walks[slot]++;
                return stuck;
            });
        }

        // Who comes back while a round runs watches it and has no wizard until the next one. The others only stand there, so it would never end
        // (moments-random-menus-versus 2026-12-29_20-42-44: 120 s). That the guest plays then, departure proves too.
        private IEnumerator LetIn(MenuEvent one, int slot)
        {
            float until = Time.unscaledTime + ComeBackLimitSec;
            yield return Until("guest-is-back", ComeBackLimitSec + 5f, () => SaysOf(slot) != "" || Watches(slot) || Time.unscaledTime >= until);
            if (!Watches(slot)) yield break;
            int wins = one.WinnerWithout(slot, Wizards);
            Test.Note("watches", $"P{slot} came back in the middle of a round; P{wins} wins it");
            foreach (int other in Slots.Where(s => s != slot && s != wins)) yield return Kill(other);
            yield return Until("next-round", 60f, () => VersusRound.MaySpawn(slot) || Time.unscaledTime >= until);
        }

        private static bool Watches(int slot) => NetManager.IsSlotConnected(slot) && Arena.RoundRunning && !VersusRound.MaySpawn(slot)
            && LaneLink.Guests.TryGetValue(slot, out var guest) && guest.World.Scene == Arena.Scene && !guest.World.Loading;

        private bool EverybodyThere(string scene) => Slots.Skip(1).All(NetManager.IsSlotConnected) && EverybodyIn(scene);

        // News need a moment, and an enemy can push a wizard on its way: only what stays so in every try counts.
        private IEnumerator Judged(string stage, Func<IList<MenuLook>, List<string>> judge)
        {
            var wrong = new List<string>();
            for (int i = 0; i < WalkTries; i++)
            {
                Command(stage);
                var before = _problems;
                _problems = new List<string>();
                yield return Answers(stage, AnswerSec, Slots);
                wrong = _problems;
                _problems = before;
                if (wrong.Count == 0) wrong = judge(Looks());
                if (wrong.Count == 0) yield break;
                yield return Wait(1f);
            }
            _problems.AddRange(wrong);
        }

        private void Count(MenuAct act, string says)
        {
            _tried[act.Deed] = (_tried.TryGetValue(act.Deed, out int n) ? n : 0) + 1;
            // Who has left is back by now: EverybodyThere asked.
            if (act.Deed >= MenuDeed.Leave || says.StartsWith("opened", StringComparison.Ordinal)) _open[act.Deed] = (_open.TryGetValue(act.Deed, out int m) ? m : 0) + 1;
        }

        private IEnumerator GetFree()
        {
            float until = Time.unscaledTime + FreeSec;
            bool Free() => Slots.All(slot => Wizard(slot) != null && (Wizard(slot).IsDead || IsFree(Wizard(slot))));
            yield return Until("wizards-free", FreeSec + 5f, () => Free() || Time.unscaledTime >= until);
            if (!Free())
                _problems.Add("not free: " + string.Join(", ", Slots.Select(slot => $"P{slot} {Wizard(slot)?.fsm?.currentStateName ?? "missing"}").ToArray()));
        }

        // Interact works from one side only, which differs.
        private IEnumerator Approach(MenuAct act)
        {
            string menu = KeeperOf[act.Keeper];
            var keeper = MenuUse.Keeper(menu);
            if (keeper == null) { _problems.Add($"nobody keeps {menu} in {SceneManager.GetActiveScene().name}"); yield break; }
            var area = keeper.GetComponentsInChildren<Collider2D>().Where(c => c.isTrigger).Select(c => c.bounds)
                .OrderByDescending(b => b.size.x * b.size.y).DefaultIfEmpty(new Bounds(keeper.transform.position, Vector3.one)).First("a collider of the keeper");
            foreach (var side in new[] { new Vector2(0f, -0.6f), new Vector2(0f, -0.9f), new Vector2(-0.7f, 0f), new Vector2(0.7f, 0f), Vector2.zero, new Vector2(0f, 0.7f) })
            {
                PlaceEverywhere(Wizard(act.Wizard), (Vector2)area.center + Vector2.Scale(side, area.extents));
                float until = Time.unscaledTime + 1.5f;
                yield return Until("stands-there", 5f, () => Time.unscaledTime > until || SaysOf(act.Wizard) != "");
                if (SaysOf(act.Wizard) != "") yield break;
            }
        }

        private IEnumerator BringBoss()
        {
            _boss = FindBoss();
            if (_boss != null) yield break;
            var room = SceneThings.One<BossRoomEventHandler>();
            if (room == null) { Abort("boss-room", $"no boss room in {SceneManager.GetActiveScene().name}"); yield break; }
            // Beside the middle of the door, as in the laps of the soak test.
            Gather(room.GetComponent<Collider2D>().bounds.center + 2f * Vector3.right);
            yield return Until("boss-appears", 60f, () => (_boss = FindBoss()) != null);
            yield return Until("everybody-sees-the-boss", 30f, () => EveryGuest(g => g.World.Enemies.Count > 0));
            yield return Until("fight-begins", 30f, () => !AnyPaused());
            yield return Wait(1f);
        }

        // -- The end ---------------------------------------------------------------------------------

        protected override void Judge(bool isHost)
        {
            SceneManager.sceneLoaded -= OnLevel;
            Application.logMessageReceived -= OnLog;
            LetWheelGo();
            if (!isHost)
            {
                if (WasChecked) Test.Pass("checked", "the screens were compared at the end");
                else Test.Fail("checked", "never compared");
                return;
            }
            string all = $"{_well} of {_played} events well, seed {_seed}";
            if (_played > 0 && _well == _played) Test.Pass("events", all);
            else Test.Fail("events", all);
            foreach (MenuDeed deed in _plan.SelectMany(e => e.Acts).Select(a => a.Deed).Distinct().OrderBy(d => d))
            {
                int tried = _tried.TryGetValue(deed, out int n) ? n : 0, open = _open.TryGetValue(deed, out int m) ? m : 0;
                string text = $"tried {tried}, came about {open}";
                if (open > 0) Test.Pass("deed-" + deed, text);
                else Test.Fail("deed-" + deed, text);
            }
            if (Versus)
            {
                string not = string.Join(", ", MenuPlan.NotInVersus.Select(deed => deed.ToString()).ToArray());
                if (_mapIn == "") Test.Note("not-in-versus", $"{not}: the game opens it on the floors of a run only");
                else Test.Fail("not-in-versus", $"{not} was left out, but {_mapIn} has a map");
            }
            string walks = string.Join(", ", Slots.Select(slot => $"P{slot} {_walks[slot]}").ToArray());
            if (_walks.Min() > 0) Test.Pass("walks", walks);
            else Test.Fail("walks", walks);
        }
    }
}
#endif
