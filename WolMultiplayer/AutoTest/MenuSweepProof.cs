#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Every menu of the game that a player can open in a session (the list: MenuSweepPlan), 2 instances each.
    // The host's wizard and then the guest's opens it, uses it and closes it, by scripted buttons (MenuUse),
    // while the other one walks about by its own input (on a floor it also casts).
    //
    //   menus-room    the menus of the own room: loadouts, spell book, wardrobe, relic chest, run history
    //   menus-game    equipment and pause menu with everything in it, in the hub and on a floor; there also a hit
    //                 while the equipment is open, the full map in a fight; and what only shows something (bars, titles, loading screen)
    //   menus-load    the guest has a menu open when the host's game loads the next level
    //   menus-drop    the guest has a menu open when its connection goes; it comes back by itself
    //   menus-versus  the room of versus, then the arena; there a round ends with the equipment open
    //
    // Checked on both screens while the menu is used: its wizard stays where it is and does nothing, the
    // other one gets on and is not held; the menu is on its own screen only; the other one's save is the same
    // as before, in memory and on disk. After closing: nothing is open, both are free, and what was equipped
    // is on both screens.
    // Whoever keeps the menu of the own room moves alike on both screens: the wardrobe opens and closes, the book lies open, the stand greets.
    // Without the fix: in RoomKeepers.cs, Tell, leave out SendMsg. Expected then: menu.WardrobeUI, menu.SpellBookUI and menu.LoadoutUI fail.
    // At the end one line per menu: PASS or FAIL menu.<class>. tools/Catalog reads them.
    [Scenario("menus-room", 1)]
    [Scenario("menus-game", 2)]
    [Scenario("menus-load", 3)]
    [Scenario("menus-drop", 4)]
    [Scenario("menus-versus", Versus5)]
    internal sealed class MenuSweepProof : SoakSession, IAutoTestScenario
    {
        private const int Wizards = 2, Versus5 = 5;
        private const string VersusRoom = "PvP";
        private const float StandsWithin = 0.6f, GetsOn = 1f; // units
        private const float OpenSec = 60f, UseSec = 120f, CloseSec = 30f, AnswerSec = 10f, SettleSec = 8f, StepSec = 0.35f;
        private static readonly string[] Quiet = { "Idle", "Run", "Paused" };
        private static readonly string[] Free = { "Idle", "Run" };
        // Written to disk at once by the game.
        private static readonly string[] Saved = { "spells", "wardrobe", "relics" };

        private readonly int _part;
        private readonly StageFile _orders = new StageFile("menus-orders"), _answers = new StageFile("menus-answers");
        private readonly MenuDriver _driver = new MenuDriver();
        private readonly MenuUse _menus;
        private readonly MenuVerdicts _verdicts = new MenuVerdicts();
        private readonly Dictionary<string, string> _others = new Dictionary<string, string>(); // check -> "" or what is wrong

        // This screen, since the last order.
        private int _order;
        private bool _strolls;
        private readonly Vector2?[] _first = new Vector2?[Wizards], _last = new Vector2?[Wizards];
        private readonly float[] _path = new float[Wizards], _far = new float[Wizards];
        private readonly HashSet<string>[] _states = { new HashSet<string>(), new HashSet<string>() };
        private readonly HashSet<string> _seen = new HashSet<string>(), _errors = new HashSet<string>();
        private readonly List<string> _moves = new List<string>(); // of the keepers, since the last rest
        private readonly Dictionary<string, int> _pose = new Dictionary<string, int>();
        private readonly HashSet<string> _displays = new HashSet<string>(); // since the start
        private float _nextWrite, _nextStep, _nextCast;
        private int _step;
        private string? _tap;
        private string _disk = "", _memory = "";
        private int _memoryOrder = -1;
        private float _memoryAt;

        // Host.
        private Dictionary<string, string> _own = new Dictionary<string, string>();
        private float _ownAt;
        private Dictionary<string, string> _guest = new Dictionary<string, string>();
        private string _problem = "";
        private Vector2[] _home = new Vector2[Wizards];

        public MenuSweepProof(IScenarioHost test, int part) : base(test, part == Versus5)
        {
            _part = part;
            _menus = new MenuUse(_driver);
            (test.IsHostRole ? _orders : _answers).Clear();
            MenuDriver.Apply();
            InputCapture.SetScriptedProvider(Poll);
            Application.logMessageReceived += (text, stack, type) =>
            {
                if (type == LogType.Exception && _errors.Count < 5) _errors.Add(text + " " + stack.Trim().Split('\n')[0]);
            };
        }

        protected override string? CannotRun => Guests == 1 ? null : "this test needs exactly one guest";
        protected override bool MayLoseConnection => _part == 4;
        protected override bool ComesBack => _part == 4;

        public new void Tick(float now)
        {
            Watch();
            base.Tick(now);
            if (!NetManager.IsConnected || now < _nextWrite) return;
            _nextWrite = now + 0.1f;
            if (Test.IsHostRole)
            {
                var facts = MenuFacts.Read(_answers.Read());
                if (facts.ContainsKey("end")) _guest = facts;
                return;
            }
            string text = _orders.Read();
            int bar = text.IndexOf('|');
            if (bar > 0 && int.TryParse(text.Substring(0, bar), out int number) && number > _order && Present())
            {
                _order = number;
                Execute(text.Substring(bar + 1));
            }
            if (_order > 0) _answers.Write(MenuFacts.Write(Facts()));
        }

        // -- Both screens ------------------------------------------------------------------------------

        private static Player? Wizard(int slot) => GameController.playerScripts != null ? GameController.playerScripts[slot] : null;
        private static bool Present() => !LoadingScreen.loading && Wizard(0) != null && Wizard(1) != null;

        private void Watch()
        {
            if (LoadingScreen.loading && LoadingScreen.Instance != null && MenuDriver.Get<Canvas>(LoadingScreen.Instance, "canvas").enabled)
                _displays.Add("LoadingScreen");
            if (!Present()) return;
            for (int slot = 0; slot < Wizards; slot++)
            {
                Vector2 at = Wizard(slot)!.transform.position;
                if (_first[slot] == null) _first[slot] = at;
                float step = _last[slot] != null ? Vector2.Distance(at, _last[slot]!.Value) : 0f;
                if (step < 1f) _path[slot] += step; // more is a correction or a new place
                _last[slot] = at;
                _far[slot] = Mathf.Max(_far[slot], Vector2.Distance(at, _first[slot]!.Value));
                if (Wizard(slot)!.fsm != null) _states[slot].Add(Wizard(slot)!.fsm.currentStateName);
            }
            _seen.UnionWith(MenuUse.OpenNow());
            WatchKeepers();
            if (GameUI.Instance != null && GameUI.Instance.isActiveAndEnabled && GameUI.P1Hud != null && MenuDriver.Get<GameObject>(GameUI.P1Hud, "hudObj").activeInHierarchy) _displays.Add("GameUI");
            var title = MenuDriver.Static<StageTitleUI>(typeof(StageTitleUI), "instance");
            if (title != null && MenuDriver.Get<bool>(title, "announcementInProgress")) _displays.Add("StageTitleUI");
        }

        // What they do only for somebody who uses them. The chest opens and closes by itself too; its sounds are compared.
        private static readonly Dictionary<string, string[]> Moves = new Dictionary<string, string[]>
        {
            { "loadout-save", new[] { "Interact" } }, { "wardrobe", new[] { "Bounce", "Open", "Close" } }, { "relics", new[] { "Jump" } },
            { "spells", new[] { "Straighten", "Open", "Close", "Unstraighten" } },
        };

        private void WatchKeepers()
        {
            foreach (var one in Moves)
            {
                var body = MenuUse.Keeper(one.Key)?.GetComponentInChildren<Animator>();
                if (body == null) continue;
                int pose = body.GetCurrentAnimatorStateInfo(0).shortNameHash;
                if (_pose.TryGetValue(one.Key, out int before) && before == pose) continue;
                _pose[one.Key] = pose;
                string? name = one.Value.FirstOrDefault(n => Animator.StringToHash(n) == pose);
                if (name != null) _moves.Add(one.Key + "." + name);
            }
        }

        // Too slow for every frame.
        private void LookAtDisplays()
        {
            // MenuSweepPlan says that nobody can open these. If one is in a room after all, it needs a test.
            foreach (string name in new[] { "StoreNPC", "MainWindow", "StoreUI" })
            {
                var type = HarmonyLib.AccessTools.TypeByName(name);
                if (type != null && SceneThings.One(type) != null) _errors.Add($"{name} is in {SceneManager.GetActiveScene().name}");
            }
            if (SceneThings.All<PlayerHUD>().Count(h => h.isActiveAndEnabled) >= Wizards) _displays.Add("PlayerHUD");
            if (SceneThings.All<StockSkillUI>().Any(s => s.isActiveAndEnabled)) _displays.Add("StockSkillUI");
        }

        // "<slot> <what> <menu>". The wizard of that slot does it, the other one strolls.
        private void Execute(string order)
        {
            string[] words = order.Split(' ');
            bool mine = words[0] == InputCapture.LocalSlot.ToString();
            string menu = words.Length > 2 ? words[2] : "";
            for (int slot = 0; slot < Wizards; slot++)
            {
                _first[slot] = _last[slot] = null;
                _path[slot] = _far[slot] = 0f;
                _states[slot].Clear();
            }
            _seen.Clear();
            _errors.Clear();
            LookAtDisplays();
            _strolls = !mine && words[1] == "use";
            if (words[1] == "rest") _moves.Clear();
            if (words[1] == "prepare")
            {
                if (SceneManager.GetActiveScene().name == ScenarioGates.HubScene) MenuUse.PlaceMissing(MenuUse.Own.transform.position);
                MenuUse.Prepare();
            }
            if (words[1] == "prepare" || words[1] == "rest") _disk = Save(SaveSandbox.ReloadFromDisk());
            if (!mine) return;
            switch (words[1])
            {
                case "open": _driver.Run(_menus.Open(menu)); break;
                case "use": _driver.Run(_menus.Use(menu)); break;
                case "close": _driver.Run(_menus.Close(menu)); break;
                case "escape": _driver.Run(_menus.CancelAll()); break;
                case "drop": Test.Note("dropped", F4HardDrop.Execute()); break;
            }
        }

        // The counters of steps and hits change with every stroll.
        private static string Save(string fingerprint)
        {
            int stats = fingerprint.IndexOf(" stats=", StringComparison.Ordinal);
            return stats < 0 ? fingerprint : fingerprint.Substring(0, stats);
        }

        // Describing the whole save takes too long for ten times a second. Every order gets a new one.
        private string Memory()
        {
            if (_memoryOrder != _order || Time.unscaledTime > _memoryAt + 1f)
            {
                _memory = Save(SaveSandbox.Fingerprint());
                _memoryOrder = _order;
                _memoryAt = Time.unscaledTime;
            }
            return _memory;
        }

        private Dictionary<string, string> Facts()
        {
            var facts = new Dictionary<string, string>
            {
                ["order"] = _order.ToString(),
                ["busy"] = _driver.Busy ? "1" : "0",
                ["failure"] = _driver.Failure,
                ["errors"] = string.Join(" // ", _errors.ToArray()),
                ["seen"] = string.Join(" ", _seen.ToArray()),
                ["moves"] = string.Join(" ", _moves.ToArray()),
                ["open"] = string.Join(" ", MenuUse.OpenNow().ToArray()),
                ["reach"] = string.Join(" ", MenuUse.Keepers.Keys.Where(MenuUse.Reaches).ToArray()),
                ["there"] = string.Join(" ", MenuUse.Keepers.Keys.Where(k => MenuUse.Keeper(k) != null).ToArray()),
                ["displays"] = string.Join(" ", _displays.ToArray()),
                ["time"] = Time.timeScale.ToString(CultureInfo.InvariantCulture),
                ["scene"] = SceneManager.GetActiveScene().name + (LoadingScreen.loading ? " (loading)" : ""),
                ["save"] = Memory(),
                ["disk"] = _disk,
            };
            for (int slot = 0; slot < Wizards; slot++)
            {
                var wizard = Wizard(slot);
                facts["path" + slot] = _path[slot].ToString("F2", CultureInfo.InvariantCulture);
                facts["far" + slot] = _far[slot].ToString("F2", CultureInfo.InvariantCulture);
                facts["states" + slot] = string.Join(" ", _states[slot].ToArray());
                facts["state" + slot] = wizard != null && wizard.fsm != null ? wizard.fsm.currentStateName : "none";
                facts["wears" + slot] = wizard != null ? ScenarioGates.LoadoutOf(wizard) + " " + wizard.outfitID : "none";
                facts["relics" + slot] = wizard != null && wizard.inventory != null
                    ? string.Join(" ", wizard.inventory.itemDict.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray()) : "";
            }
            facts["end"] = "1"; // nothing is missing
            return facts;
        }

        private InputState Poll()
        {
            var state = _driver.Poll();
            if (!_strolls || _driver.Busy) return state;
            float now = Time.unscaledTime;
            if (now >= _nextStep)
            {
                _nextStep = now + StepSec;
                _step++;
            }
            var ways = new[] { Vector2.right, Vector2.zero, Vector2.left, Vector2.zero, Vector2.down, Vector2.zero, Vector2.up, Vector2.zero };
            state.MoveVector = ways[_step % ways.Length];
            state.AimVector = Vector2.right;
            if (_tap != null)
            {
                state.ReleasedButtons.Add(_tap);
                _tap = null;
            }
            else if (now >= _nextCast && !Versus && SceneManager.GetActiveScene().name != ScenarioGates.HubScene)
            {
                _nextCast = now + 1.5f;
                _tap = "Skill0";
                state.PressedButtons.Add(_tap);
                state.HeldButtons.Add(_tap);
            }
            return state;
        }

        // -- Host: one order -----------------------------------------------------------------------------

        private IEnumerator Order(int slot, string what, string menu = "", float limitSec = AnswerSec, bool guestAnswers = true)
        {
            string order = $"{slot} {what} {menu}".Trim();
            _orders.Write(++_order + "|" + order);
            Execute(order);
            float limit = Time.unscaledTime + limitSec;
            if (guestAnswers) yield return Until("guest-answers-" + what, limitSec + 10f, () => Time.unscaledTime > limit || Done());
            yield return Wait(0.3f); // the other screen sees the end a little later
            if (guestAnswers && !Done()) Wrong($"{what}: not finished within {limitSec:F0} s");
        }

        // Too late is a problem of this menu, not the end of the run.
        private IEnumerator WaitFor(string what, float limitSec, Func<bool> done)
        {
            bool good = false;
            float limit = Time.unscaledTime + limitSec;
            yield return Until(what, limitSec + 5f, () => (good = done()) || Time.unscaledTime > limit);
            if (!good) Wrong($"{what}: not within {limitSec:F0} s");
        }

        // An error in the script ends only this menu.
        private IEnumerator Attempt(IEnumerator script)
        {
            var open = new Stack<IEnumerator>();
            open.Push(script);
            while (open.Count > 0)
            {
                object? next = null;
                try
                {
                    if (open.Peek().MoveNext()) next = open.Peek().Current;
                    else open.Pop();
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("[MenuSweep] " + e);
                    Wrong($"the test broke off: {Thrown.Short(e)}");
                    yield break;
                }
                if (next is IEnumerator inner) open.Push(inner);
                else if (next != null) yield return next;
            }
        }

        private bool Done() => !_driver.Busy && _guest.TryGetValue("order", out string order) && order == _order.ToString() && _guest["busy"] == "0";

        private void Wrong(string problem)
        {
            _problem += (_problem == "" ? "" : "; ") + problem;
            Test.Note("problem", problem);
        }

        // Screen 0 is the host's.
        private Dictionary<string, string>[] Screens()
        {
            if (Time.unscaledTime >= _ownAt)
            {
                _own = Facts();
                _ownAt = Time.unscaledTime + 0.1f; // some questions are asked in every frame
            }
            return new[] { _own, _guest };
        }

        private static float Number(Dictionary<string, string> facts, string name) => float.Parse(facts[name], CultureInfo.InvariantCulture);
        private static bool Only(string names, string[] allowed) => names.Split(' ').All(n => n == "" || allowed.Contains(n));

        // -- Host: one menu ------------------------------------------------------------------------------

        // Opens, uses and closes; what is wrong is in _problem.
        private IEnumerator Try(int slot, string menu, bool use = true)
        {
            _problem = "";
            var before = Screens();
            yield return Open(slot, menu);
            if (_problem == "")
            {
                if (use)
                {
                    yield return Order(slot, "use", menu, UseSec);
                    Look(slot);
                }
                yield return Order(slot, "close", menu, CloseSec);
                LookElsewhere(slot);
                Failures(slot);
                yield return KeepersAlike(menu);
            }
            yield return Settle(before, slot, menu);
        }

        private IEnumerator KeepersAlike(string menu)
        {
            string[] Seen() => Screens().Select(s => s["moves"]).ToArray();
            string Missing() => menu == "wardrobe" || menu == "spells" ? string.Join(" ", new[] { menu + ".Open", menu + ".Close" }.Where(m => !Seen()[0].Split(' ').Contains(m)).ToArray()) : "";
            float until = Time.unscaledTime + SettleSec;
            yield return Until("keepers-alike", SettleSec + 5f, () => Time.unscaledTime > until || (Seen()[0] == Seen()[1] && Missing() == ""));
            string[] seen = Seen();
            if (seen[0] != seen[1]) Wrong($"the one who keeps {menu} did '{seen[0]}' on the host's screen, '{seen[1]}' on the guest's");
            else if (Missing() != "") Wrong($"nobody saw {Missing()}");
        }

        private IEnumerator Open(int slot, string menu)
        {
            yield return Order(slot, "rest");
            if (MenuUse.Keepers.ContainsKey(menu)) yield return Approach(slot, menu);
            if (_problem != "") yield break;
            yield return Order(slot, "open", menu, OpenSec);
            LookElsewhere(slot);
            Failures(slot);
        }

        // Interact works from one side only, which differs.
        private IEnumerator Approach(int slot, string menu)
        {
            var keeper = MenuUse.Keeper(menu);
            if (keeper == null || !_guest["there"].Split(' ').Contains(menu))
            {
                Wrong($"nobody keeps {menu} in {SceneManager.GetActiveScene().name}");
                yield break;
            }
            var area = keeper.GetComponentsInChildren<Collider2D>().Where(c => c.isTrigger).Select(c => c.bounds)
                .OrderByDescending(b => b.size.x * b.size.y).DefaultIfEmpty(new Bounds(keeper.transform.position, Vector3.one)).First("a collider of the keeper");
            var sides = new[] { new Vector2(0f, -0.6f), new Vector2(0f, -0.9f), new Vector2(-0.7f, 0f), new Vector2(0.7f, 0f), Vector2.zero, new Vector2(0f, 0.7f) };
            foreach (var side in sides)
            {
                PlaceEverywhere(Wizard(slot)!, (Vector2)area.center + Vector2.Scale(side, area.extents));
                // The shelf only notices a wizard that looks up.
                if (menu == "history") { yield return Wait(1f); yield return Order(slot, "open", menu, 15f); }
                float until = Time.unscaledTime + 1.5f;
                yield return Until("stands-there", 5f, () => Time.unscaledTime > until || Reached(slot, menu));
                if (Reached(slot, menu)) yield break;
            }
            Wrong($"stands beside the keeper of {menu} and is not noticed");
        }

        private bool Reached(int slot, string menu) => Screens()[slot]["reach"].Split(' ').Contains(menu);

        private void Failures(int slot)
        {
            var screens = Screens();
            if (screens[slot]["failure"] != "") Wrong(screens[slot]["failure"]);
            for (int s = 0; s < Wizards; s++)
                if (screens[s]["errors"] != "") Wrong($"error on P{s}'s screen: {screens[s]["errors"]}");
        }

        private void LookElsewhere(int slot)
        {
            string seen = Screens()[1 - slot]["seen"];
            if (seen != "") Wrong($"P{1 - slot}'s screen shows {seen}");
        }

        // While it is used.
        private void Look(int slot)
        {
            int other = 1 - slot;
            LookElsewhere(slot);
            Failures(slot);
            foreach (var pair in Screens().Select((facts, screen) => new { facts, screen }))
            {
                string where = $" on P{pair.screen}'s screen";
                if (Number(pair.facts, "far" + slot) > StandsWithin) Wrong($"its wizard walked {pair.facts["far" + slot]}{where}");
                if (!Only(pair.facts["states" + slot], Quiet)) Wrong($"its wizard did {pair.facts["states" + slot]}{where}");
                if (Number(pair.facts, "path" + other) < GetsOn) Wrong($"the other wizard only walked {pair.facts["path" + other]}{where}");
                if (pair.facts["states" + other].Split(' ').Contains("Paused")) Wrong($"the other wizard was held{where}");
            }
        }

        // Closed again: both free, nothing open, both screens show the same, and only the own save is written.
        private IEnumerator Settle(Dictionary<string, string>[] before, int slot, string menu)
        {
            if (Screens().Any(s => s["open"] != ""))
            {
                Wrong("still open: " + string.Join(" / ", Screens().Select(s => s["open"]).ToArray()));
                for (int s = 0; s < Wizards; s++) yield return Order(s, "escape", "", CloseSec);
            }
            yield return Order(slot, "rest");
            float until = Time.unscaledTime + SettleSec;
            yield return Until("settled", SettleSec + 5f, () => Time.unscaledTime > until || Unsettled() == "");
            if (Unsettled() != "") Wrong(Unsettled());
            yield return Order(slot, "rest"); // reads the disk again
            var after = Screens();
            int other = 1 - slot;
            foreach (string kind in new[] { "save", "disk" })
                if (after[other][kind] != before[other][kind]) Wrong($"P{other}'s {kind} changed from {before[other][kind]} to {after[other][kind]}");
            if (_problem == "" && Saved.Contains(menu) && !_written.Contains(slot + menu))
            {
                _written.Add(slot + menu);
                if (after[slot]["disk"] == before[slot]["disk"]) Wrong("the own save was not written");
            }
        }

        private readonly HashSet<string> _written = new HashSet<string>(); // a second time it equips the same

        private string Unsettled()
        {
            var screens = Screens();
            foreach (var screen in screens)
                for (int s = 0; s < Wizards; s++)
                    if (!Only(screen["state" + s], Free)) return $"P{s} is {screen["state" + s]} on {(screen == _guest ? "P1" : "P0")}'s screen";
            for (int s = 0; s < Wizards; s++)
                if (screens[0]["wears" + s] != screens[1]["wears" + s])
                    return $"P{s} has {screens[0]["wears" + s]} on the host's screen, {screens[1]["wears" + s]} on the guest's";
                else if (screens[0]["relics" + s] != screens[1]["relics" + s])
                    return $"P{s} carries '{screens[0]["relics" + s]}' on the host's screen, '{screens[1]["relics" + s]}' on the guest's";
            return "";
        }

        // -- Host: the parts -----------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Order(0, "prepare");
            RememberHome();
            switch (_part)
            {
                case 1: yield return EachWizard(MenuSweepPlan.Room); break;
                case 2: yield return InTheGame(); break;
                case 3: yield return LeftOpen(ByLoad); break;
                case 4: yield return LeftOpen(ByDrop); break;
                case Versus5: yield return InVersus(); break;
            }
        }

        private void RememberHome()
        {
            for (int slot = 0; slot < Wizards; slot++) _home[slot] = Wizard(slot)!.transform.position;
        }

        private IEnumerator EachWizard(string[][] menus)
        {
            foreach (string[] entry in menus)
                for (int slot = 0; slot < Wizards; slot++)
                {
                    yield return Attempt(Try(slot, entry[0]));
                    _verdicts.Add(entry.Skip(1), slot, _problem);
                    PlaceEverywhere(Wizard(slot)!, _home[slot]);
                    yield return Wait(0.5f);
                }
        }

        // The game saves when it loads a level: every screen its own wizard, in the first entry. What is on disk
        // is read again here, or the next menu would be blamed for it.
        private IEnumerator SavedByLoad(Dictionary<string, string>[] before)
        {
            yield return Order(0, "rest");
            var after = Screens();
            for (int s = 0; s < Wizards; s++)
            {
                string saved = after[s]["disk"], outfit = after[s]["wears" + s].Split(' ').Last("the outfit in the save");
                if (!saved.Contains(" p0=" + outfit + "|")) Wrong($"P{s}'s disk has not its own {outfit} after the load: {saved}");
                if (Friends(saved) != Friends(before[s]["disk"])) Wrong($"P{s}'s disk took in other wizards at the load: {before[s]["disk"]} to {saved}");
            }
        }

        private static string Friends(string saved) => string.Join(" ", saved.Split(' ').Where(p => p.StartsWith("p1=") || p.StartsWith("p2=") || p.StartsWith("p3=")).ToArray());

        private IEnumerator Enter(string scene)
        {
            var before = Screens();
            yield return Load(scene);
            yield return WaitFor("wizards free", 30f, () => Enumerable.Range(0, Wizards).All(s => Free.Contains(Wizard(s)?.fsm?.currentStateName ?? "")));
            RememberHome();
            yield return SavedByLoad(before);
        }

        private IEnumerator InTheGame()
        {
            yield return EachWizard(MenuSweepPlan.Game);
            _problem = "";
            yield return Enter(GameController.levelNameList[0]);
            _others["menus-game.load"] = _problem;
            yield return EachWizard(MenuSweepPlan.Game);
            for (int slot = 0; slot < Wizards; slot++)
            {
                _problem = "";
                yield return Attempt(Hit(slot));
                _verdicts.Add(new[] { "EquipMenu" }, slot, _problem == "" ? "" : "after a hit: " + _problem);
            }
            for (int slot = 0; slot < Wizards; slot++)
            {
                _problem = "";
                yield return Attempt(MapInFight(slot));
                _others["menus-game.map-P" + slot] = _problem;
            }
            yield return Order(0, "rest");
            var screens = Screens();
            foreach (string display in MenuSweepPlan.Displays)
                for (int s = 0; s < Wizards; s++)
                    _verdicts.Add(new[] { display }, s, screens[s]["displays"].Split(' ').Contains(display) ? "" : "never seen on this screen");
        }

        private IEnumerator Hit(int slot)
        {
            yield return Open(slot, "equipment");
            Wizard(slot)!.health.TakeDamage(new AttackInfo { skillID = "MenuSweep", damage = 1, knockbackMultiplier = 1f, showDamageEffect = false });
            yield return WaitFor("closed by the hit", 3f, () => Screens()[slot]["open"] == "");
            yield return Settle(Screens(), slot, "equipment");
        }

        private const int EnemiesAsked = 3;
        private const float EnemySec = 12f; // the slowest of five had struck after 6.7 s

        // The full map is no menu: with it open the wizard walks on, and an enemy can hit it, on both screens. The
        // comparison of the screens judges where everybody stood.
        private IEnumerator MapInFight(int slot)
        {
            yield return Open(slot, "map");
            yield return Order(slot, "use", "map", UseSec);
            LookElsewhere(slot);
            Failures(slot);
            foreach (var pair in Screens().Select((facts, screen) => new { facts, screen }))
                if (Number(pair.facts, "path" + slot) < GetsOn) Wrong($"under the map its wizard only walked {pair.facts["path" + slot]} on P{pair.screen}'s screen");
            var wizard = Wizard(slot)!;
            var enemies = Fighters(wizard.transform.position).Take(EnemiesAsked).ToList();
            if (enemies.Count == 0) Wrong("no enemy that attacks on this floor");
            else
            {
                // One after the other: a place beside an enemy can lie behind a wall from it (Ground.cs).
                float health = wizard.health.CurrentHealthValue;
                bool Struck() => wizard.health.CurrentHealthValue < health;
                string asked = "";
                foreach (var enemy in enemies)
                {
                    if (Struck()) break;
                    if (enemy == null || enemy.health.CurrentHealthValue <= 0) continue;
                    asked += $" {enemy.name} at {(Vector2)enemy.transform.position}";
                    PlaceEverywhere(wizard, (Vector2)enemy.transform.position + Vector2.right);
                    float until = Time.unscaledTime + EnemySec;
                    yield return Until("hit-with-the-map-open", EnemySec + 5f, () => Struck() || Time.unscaledTime > until);
                }
                if (!Struck()) Wrong($"not hit by an enemy with the map open:{asked}, {EnemySec:F0} s each");
                if (!Screens()[slot]["open"].Split(' ').Contains("map")) Wrong("the map did not stay open in the fight");
                foreach (var near in LivingEnemies().Where(e => Vector2.Distance(e.transform.position, wizard.transform.position) < 15f).ToList())
                    near.health.TakeDamage(new AttackInfo { skillID = "MenuSweep", damage = 9999 });
            }
            PlaceEverywhere(wizard, _home[slot]);
            yield return Order(slot, "close", "map", CloseSec);
            yield return Settle(Screens(), slot, "map");
        }

        private IEnumerator RoundEnds(int slot)
        {
            yield return Open(slot, "equipment");
            yield return Kill(1 - slot);
            yield return Until("round-over", 30f, () => !Arena.RoundRunning);
            yield return Bell();
            yield return Settle(Screens(), slot, "");
        }

        // The guest's: somebody in a menu cannot start a level or lose somebody else's connection.
        private IEnumerator LeftOpen(Func<string, IEnumerator> end)
        {
            foreach (string menu in MenuSweepPlan.LeftOpen)
            {
                _problem = "";
                if (MenuUse.Keepers.ContainsKey(menu) && SceneManager.GetActiveScene().name != ScenarioGates.HubScene)
                    yield return Enter(ScenarioGates.HubScene);
                // The keepers this test made are gone with the old room.
                yield return Order(1, "prepare");
                yield return Attempt(Left(menu, end));
                // Away from the keeper: what is still open there would spoil the rows after this one.
                if (_part == 4 && Wizard(1) != null)
                {
                    PlaceEverywhere(Wizard(1)!, _home[1]);
                    yield return Wait(0.5f);
                }
                _others[Test.ScenarioName + "." + menu] = _problem;
            }
        }

        private IEnumerator Left(string menu, Func<string, IEnumerator> end)
        {
            yield return Open(1, menu);
            bool opened = _problem == "";
            if (opened) yield return end(menu);
            // Who comes back stands at the shelf as before, looking up as on the host's screen, and the shelf shows the history again. It holds
            // nobody: looking away is enough.
            if (_part == 4 && opened && Screens()[1]["open"] == "history")
            {
                yield return Order(1, "close", "history", CloseSec);
                Failures(1);
            }
            yield return Order(1, "rest");
            yield return Settle(Screens(), 1, "");
            var screens = Screens();
            if (screens.Any(s => s["time"] != "1")) Wrong($"time runs at {screens[0]["time"]} / {screens[1]["time"]}");
            // It can be opened again; a menu of the own room only there.
            if (opened && _problem == "" && !MenuUse.Keepers.ContainsKey(menu)) yield return Try(1, menu, false);
        }

        private IEnumerator ByLoad(string menu)
        {
            yield return Enter(SceneManager.GetActiveScene().name == ScenarioGates.HubScene ? GameController.levelNameList[0] : ScenarioGates.HubScene);
        }

        private IEnumerator ByDrop(string menu)
        {
            yield return Order(1, "drop", "", AnswerSec, false);
            yield return Until("guest-is-gone", 60f, () => NetManager.PeerSlotCount == 0);
            yield return Until("guest-is-back", ComeBackLimitSec, () => NetManager.PeerSlotCount == 1 && Present()
                && EveryGuest(g => g.World.Scene == SceneManager.GetActiveScene().name && !g.World.Loading && g.World.Wizards.Count == Wizards));
            yield return Wait(3f);
        }

        private IEnumerator InVersus()
        {
            // To be put on again in the room of versus, where nothing can be stored.
            yield return EachWizard(new[] { MenuSweepPlan.Room.First(m => m[0] == "loadout-save", "the menu loadout-save") });
            string Relics() => string.Join(", ", Screens().SelectMany((screen, on) => Enumerable.Range(0, Wizards)
                .Where(s => screen["relics" + s] != "").Select(s => $"P{s} on P{on}'s screen: {screen["relics" + s]}")).ToArray());
            string before = Relics();
            yield return Load(VersusRoom);
            yield return Wait(3f);
            RememberHome();
            yield return Order(0, "rest");
            // These wizards were made in their own room and come with its relic; versus has none.
            string left = Relics();
            _others["menus-versus.no-relics"] = before == "" ? "nobody had a relic before, so this shows nothing" : left;
            var here = MenuSweepPlan.Room.Where(m => m[0] != "loadout-save" && MenuUse.Keeper(m[0]) != null).ToArray();
            Test.Note("in-the-room-of-versus", string.Join(" ", here.Select(m => m[0]).ToArray()));
            _others["menus-versus.room"] = here.Length > 0 ? "" : "no menu at all in " + VersusRoom;
            yield return EachWizard(here);

            yield return Load(Arena.Scene);
            yield return Bell();
            RememberHome();
            yield return Order(0, "rest"); // the load has saved
            yield return EachWizard(MenuSweepPlan.Game);
            for (int slot = 0; slot < Wizards; slot++)
            {
                _problem = "";
                yield return Attempt(RoundEnds(slot));
                _verdicts.Add(new[] { "EquipMenu" }, slot, _problem == "" ? "" : "at the end of a round: " + _problem);
            }
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return;
            // In versus a menu may be missing in the room, so these lines do not count as "the menu is tested".
            string prefix = Versus ? "menu-versus." : "menu.";
            foreach (string name in _verdicts.Names) Tell(prefix + name, _verdicts.Of(name, Wizards));
            foreach (var check in _others) Tell(check.Key, check.Value);
            // Nothing but its menu.
            if (_verdicts.Names.Contains("LoadoutUI")) Tell("interaction.LoadoutNpc", _verdicts.Of("LoadoutUI", Wizards));
        }

        private void Tell(string check, string problem)
        {
            if (problem == "") Test.Pass(check, "host and guest");
            else Test.Fail(check, problem);
        }
    }
}
#endif
