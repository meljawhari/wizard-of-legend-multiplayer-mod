#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Steps that wait: a float is seconds, null the next frame, an IEnumerator what has to be done first. A wait that ends in vain throws Failed.
    internal sealed class StepScript
    {
        internal sealed class Failed : Exception { internal Failed(string what) : base(what) { } }

        private readonly Stack<IEnumerator> _steps = new Stack<IEnumerator>();
        private float _waitUntil;

        internal StepScript(IEnumerator first) { _steps.Push(first); }

        /// <summary>Every frame. True once all is done.</summary>
        internal bool Run(float now)
        {
            while (now >= _waitUntil && _steps.Count > 0)
            {
                var top = _steps.Peek();
                if (!top.MoveNext()) _steps.Pop();
                else if (top.Current is IEnumerator inner) _steps.Push(inner);
                else if (top.Current is float sec) _waitUntil = now + sec;
                else return false;
            }
            return _steps.Count == 0;
        }

        internal static IEnumerator Must(float limitSec, string what, Func<bool> done)
        {
            float end = Time.unscaledTime + limitSec;
            while (!done())
            {
                if (Time.unscaledTime > end) throw new Failed($"not reached within {limitSec:F0} s: {what} (now in {SceneManager.GetActiveScene().name})");
                yield return null;
            }
        }
    }

    // One game without a session, from the title screen back to it, and what it looked like (AloneSheet): the title menu, the own room, one floor with a
    // fight and a purchase, the pause, death, the summary, the save. With "couch" a second player joins at the panel with a simulated controller: both
    // bars, the shared gold, a fall and getting up again. The floor is another one each time, so only what does not depend on it is written down.
    // What the script does for the player: it puts the wizard beside the enemy and before the shelf, and ends lives through Health.TakeDamage.
    internal sealed class AloneScript
    {
        private const string FloorScene = "Ice", Lobby = "PlayerRoom", FoeName = "Knight", FoeAttack = "NeutralKnightAttack", NeverCritical = "AloneScriptNoCrit";
        private const float LoadSec = 90f, WizardSec = 60f, StepSec = 30f, FightSec = 60f, ClockSec = 4f, SettleSec = 3f, TapSec = 0.8f, BlowTapSec = 0.35f;
        private const float ScriptSec = 5f;
        private const int Purse = 5000, Hurt = 20, Lethal = 99999, Blows = 5, Floors = 5;

        private readonly IScenarioHost _host;
        private readonly bool _couch;
        private readonly F4HostBootstrapper _boot;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("AloneScript", true, 0);
        private readonly byte[] _marksBefore = new byte[PatchMarks.Most];
        private string? _tap, _tapped;
        private Vector2 _aim = Vector2.right;

        internal readonly SortedDictionary<string, string> Sheet = new SortedDictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Patches that kept the game from something or handed it a value, without a row in AloneSheet. Null: this build has no marks.</summary>
        internal List<string>? Interfered { get; private set; }
        internal int MarksReached { get; private set; }

        internal readonly string Name;
        private bool _marking;

        internal AloneScript(IScenarioHost host, bool couch, string name)
        {
            _host = host;
            Name = name;
            _couch = couch;
            _boot = new F4HostBootstrapper(host, "wizard", menuIndex: couch ? -1 : 0, alone: true);
        }

        private int Players => _couch ? 2 : 1;
        private static Player? Wizard(int slot) => GameController.playerScripts != null && slot < GameController.playerScripts.Length ? GameController.playerScripts[slot] : null;
        private static Player Own => Wizard(0)!;
        private static string Scene => SceneManager.GetActiveScene().name;
        // Not by a class of the mod: its patches may be out. The first title screen of a game that has just started is in InitialLoad.
        internal static bool AtTitle => (Scene == "TitleScreen" || Scene == "InitialLoad") && !LoadingScreen.loading && GameController.queuedLevelName == string.Empty && SceneThings.One<TitleScreen>() != null;
        private bool AllHere => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty && Enumerable.Range(0, Players).All(slot => Wizard(slot) != null);

        internal InputState Poll()
        {
            var state = new InputState { AimVector = _aim };
            if (_tapped != null)
            {
                state.ReleasedButtons.Add(_tapped);
                _tapped = null;
            }
            else if (_tap != null)
            {
                _tapped = _tap;
                _tap = null;
                state.PressedButtons.Add(_tapped);
                state.HeldButtons.Add(_tapped);
            }
            return state;
        }

        /// <summary>Every frame. The patch that numbers a wizard's own device comes in with a session; without a number the script cannot steer it.</summary>
        internal void Watch()
        {
            for (int slot = 0; slot < Players; slot++)
                if (Wizard(slot) is Player wizard && wizard != null && wizard.inputDevice != null) wizard.inputDevice.playerID = slot;
        }

        internal IEnumerator Play()
        {
            yield return StepScript.Must(LoadSec, "the title screen", () => AtTitle);
            yield return SettleSec;
            InputCapture.ScriptedAlone = true;
            InputCapture.SetScriptedProvider(Poll);
            yield return StepScript.Must(ScriptSec, "the game asks for the script's presses", () => InputCapture.ScriptedActive);
            BeginMarks();
            LookAtTitle();
            yield return Room();
            var before = SaveLedger.Now();
            int felled = Felled();

            ItemStoreItem? shelf = null;
            for (int tries = 0; shelf == null; tries++)
            {
                if (tries == Floors) throw new StepScript.Failed($"nothing was tested: no relic for gold on {Floors} floors");
                GameController.tierCount = 0;
                GameController.stageCount = 0;
                GameController.LoadLevel(FloorScene);
                yield return StepScript.Must(LoadSec, "the floor", () => Scene == FloorScene && AllHere);
                yield return SettleSec;
                shelf = Shelf(int.MaxValue);
            }
            GameController.PauseAllPlayers(false); // nobody came through a portal, which would end the pause
            yield return 1f;
            LookAtWizard();
            yield return Clock("play");
            yield return Pause();
            yield return Fight(felled);
            yield return Buy(_couch ? 1 : 0);
            if (_couch) yield return FallAndGetUp();
            yield return Die();
            LookAtSave(before);
            GameController.LoadLevel("TitleScreen");
            yield return StepScript.Must(LoadSec, "back at the title screen", () => AtTitle);
            yield return SettleSec;
            EndMarks();
            Tell();
            InputCapture.ScriptedAlone = false;
            InputCapture.SetScriptedProvider(null);
        }

        private void Tell()
        {
            foreach (var line in Sheet) _host.Note("sheet-" + Name, $"{line.Key}: {line.Value}");
        }

        /// <summary>A step failed: what was seen until then, and the marks of the whole run.</summary>
        internal void BreakOff()
        {
            if (_marking) EndMarks();
            Tell();
        }

        // -- What the patches did meanwhile --------------------------------------------------------

        // The marks of the whole run are written at its end (PatchMarks.Save), so those from before come back.
        private void BeginMarks()
        {
            _marking = true;
            Array.Copy(PatchMarks.Did, _marksBefore, PatchMarks.Most);
            Array.Clear(PatchMarks.Did, 0, PatchMarks.Most);
        }

        private void EndMarks()
        {
            _marking = false;
            string[]? places = PatchMarks.Places();
            if (places != null) Interfered = AloneSheet.Interfered(PatchMarks.Did, places);
            for (int i = 0; i < PatchMarks.Most; i++)
            {
                if (PatchMarks.Did[i] != 0) MarksReached++;
                if (_marksBefore[i] != 0) PatchMarks.Did[i] = 1;
            }
        }

        // -- The parts -----------------------------------------------------------------------------

        private void LookAtTitle()
        {
            var title = SceneThings.One<TitleScreen>();
            var entries = ((Text[])AccessTools.Field(typeof(TitleScreen), "menuTextOpts").GetValue(title)).Select(text => text.text).ToList();
            Sheet["title.entry-of-the-mod"] = entries.Remove("Online Multiplayer") ? "yes" : "no";
            Sheet["title.menu"] = string.Join(", ", entries.ToArray());
        }

        private IEnumerator Room()
        {
            yield return StepScript.Must(WizardSec, "the first wizard", () =>
            {
                if (_boot.Pump(Time.unscaledTime) == F4HostBootstrapper.Status.Failed) throw new StepScript.Failed("the first wizard could not join");
                return Scene == Lobby && !LoadingScreen.loading && Wizard(0) != null;
            });
            var second = CharacterSelectUI.P2CharacterSelectUI;
            if (_couch)
            {
                yield return StepScript.Must(StepSec, "the second panel asks for a press", () => second.activated && second.gameObject.activeInHierarchy);
                Sheet["couch.panel-asks"] = "yes";
                yield return StepScript.Must(StepSec, "the second wizard", () =>
                {
                    Press("Confirm", Wizard(1) == null);
                    return Wizard(1) != null;
                });
                SimulatedInput.Pad.LetGo();
                yield return 1f;
                Sheet["couch.panel-after"] = second.activated ? "still there" : "gone";
                yield return Walk();
            }
            else Sheet["couch.panel"] = second != null && second.activated ? "asks" : "none";
            yield return SettleSec;
        }

        // On and off, so that each is a new press.
        private static void Press(string action, bool wanted) =>
            SimulatedInput.Pad.Set(SimulatedInput.Pad.ButtonOf(action), wanted && Time.unscaledTime % TapSec < TapSec / 4f);

        private IEnumerator Walk()
        {
            float first = 0f, most = 0f;
            foreach (var way in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down }) // a wall may stand on one side
            {
                Vector2 here = Own.transform.position, there = Wizard(1)!.transform.position;
                SimulatedInput.Pad.Push(way);
                yield return 0.7f;
                SimulatedInput.Pad.Push(Vector2.zero);
                first = Mathf.Max(first, Vector2.Distance(here, Own.transform.position));
                most = Mathf.Max(most, Vector2.Distance(there, Wizard(1)!.transform.position));
                yield return 0.3f;
            }
            Sheet["couch.walks"] = most > 1f && first < 0.5f ? "the second only" : $"the first {first:F1}, the second {most:F1}";
        }

        private void LookAtWizard()
        {
            for (int slot = 0; slot < Players; slot++)
            {
                Player wizard = Wizard(slot)!;
                string name = slot == 0 ? "wizard" : "second";
                Sheet[name + ".loadout"] = ScenarioGates.LoadoutOf(wizard);
                Sheet[name + ".health"] = $"{wizard.health.CurrentHealthValue} of {wizard.health.healthStat.ModifiedValue}";
                Sheet[name + ".relics"] = string.Join(",", wizard.inventory.itemDict.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray());
            }
            Sheet["bar.first"] = Bar(0);
            Sheet["bar.second"] = Bar(1);
            if (_couch) Sheet["couch.bars"] = Bar(0) != "none" && Bar(1) != "none" ? "two" : "not two";
            int had = Player.goldWallet.balance;
            Player.goldWallet.Deposit(Purse);
            Sheet["gold.given"] = (Player.goldWallet.balance - had).ToString();
        }

        private static readonly AccessTools.FieldRef<PlayerStatusBar, Player> HolderOf = AccessTools.FieldRefAccess<PlayerStatusBar, Player>("player");
        private static readonly AccessTools.FieldRef<PlayerStatusBar, Text> HealthOn = AccessTools.FieldRefAccess<PlayerStatusBar, Text>("HPText");

        private static string Bar(int which)
        {
            var bars = GameController.playerStatusBars;
            if (bars == null || which >= bars.Length || bars[which] == null || !bars[which].gameObject.activeInHierarchy || HolderOf(bars[which]) == null) return "none";
            return $"{HealthOn(bars[which]).text} of wizard {HolderOf(bars[which]).playerID}";
        }

        private IEnumerator Clock(string when)
        {
            float game = GameController.totalTime, time = Time.unscaledTime, scaled = Time.time;
            yield return ClockSec;
            float went = when == "pause" ? Time.unscaledTime - time : Time.time - scaled; // a long frame counts less in the game's time
            Sheet["clock." + when] = ((GameController.totalTime - game) / Mathf.Max(went, 0.01f)).ToString("F1");
            Sheet["speed." + when] = $"{Time.timeScale:F2}, steps of {Time.fixedDeltaTime:F4}";
        }

        private IEnumerator Pause()
        {
            GameUI.TogglePause();
            yield return StepScript.Must(StepSec, "the pause menu", () => GameUI.pauseMenu.paused);
            yield return 1f;
            Sheet["pause.menu"] = string.Join(", ", PauseMenuChoice.Entries());
            yield return Clock("pause");
            Sheet["pause.stands-still"] = Time.timeScale == 0f ? "yes" : "no";
            GameUI.TogglePause();
            yield return StepScript.Must(StepSec, "the end of the pause", () => !GameUI.pauseMenu.paused && Time.timeScale > 0f);
            yield return 1f;
            yield return Clock("after");
        }

        private IEnumerator Fight(int felledBefore)
        {
            for (int slot = 0; slot < Players; slot++) Wizard(slot)!.health.deathProof.AddMod(_survive);
            Vector2 place = Own.transform.position;
            // The game rolls one blow in twenty of every enemy as critical, half as strong again (SkillStats.Initialize), and the sheets are to be alike.
            var knight = StatManager.GetSkillData(Enemy.globalEnemySkillCategory, FoeAttack);
            knight.AddMod(StatData.critChStr, new NumVarStatMod(NeverCritical, -2f, 10, VarStatModType.Additive, false));
            Enemy? foe = Enemy.Spawn(FoeName, place + 1.2f * Vector2.right, Level.levelContainer, false, true, false, true, false);
            if (foe == null) throw new StepScript.Failed("nothing was tested: no " + FoeName);
            for (int slot = 0; slot < Players; slot++)
            {
                // Within one call, so nothing else can hurt it meanwhile.
                Player wizard = Wizard(slot)!;
                wizard.health.invulnerable = false;
                int had = wizard.health.CurrentHealthValue;
                wizard.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = "AloneScript", damage = Hurt, showDamageEffect = true, showDamageNumber = true }, foe);
                Sheet[slot == 0 ? "hurt.damage" : "couch.hurt-damage"] = (had - wizard.health.CurrentHealthValue).ToString();
                wizard.health.invulnerable = true; // until the bars were read: how often the enemy strikes in that second is chance
            }
            yield return 1f;
            if (_couch) Sheet["couch.bars-after-a-blow"] = $"{Bar(0)}, {Bar(1)}";
            yield return Struck(foe);
            knight.RemoveMod(StatData.critChStr, NeverCritical);

            int full = Mathf.RoundToInt(foe.health.healthStat.ModifiedValue), least = int.MaxValue, blows = 0, last = foe.health.CurrentHealthValue;
            Sheet["fight.enemy-health"] = full.ToString();
            float end = Time.unscaledTime + FightSec, next = 0f;
            while (blows < Blows)
            {
                if (Time.unscaledTime > end) throw new StepScript.Failed($"nothing was tested: {blows} blows on the {FoeName} in {FightSec:F0} s, {Blows} are wanted"
                    + $" (the wizard: {Own.fsm.currentStateName}, {Vector2.Distance(Own.transform.position, foe != null ? foe.transform.position : Own.transform.position):F1} from it, the script is heard: {InputCapture.ScriptedActive})");
                if (foe == null || foe.health.CurrentHealthValue <= 0) throw new StepScript.Failed($"the {FoeName} was gone after {blows} blows");
                for (int slot = 0; slot < Players; slot++) Wizard(slot)!.health.invulnerable = true; // so that no blow of its own breaks off a cast
                int health = foe.health.CurrentHealthValue;
                var blow = foe.health.lastAttack;
                if (health < last && blow != null && !blow.isCritical && !blow.isStatusEffect && blow.entity == Own)
                {
                    blows++;
                    least = Mathf.Min(least, last - health);
                }
                if (health < full / 2) foe.health.CurrentHealthValue = full;
                last = foe.health.CurrentHealthValue;
                Vector2 to = foe.transform.position - Own.transform.position;
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + BlowTapSec;
                    if (to.magnitude > 1.6f) HostPlaces.PutQuietly(Own, (Vector2)foe.transform.position + Vector2.left);
                    _aim = ((Vector2)(foe.transform.position - Own.transform.position)).normalized;
                    _tap = "Skill0";
                }
                yield return null;
            }
            Sheet["fight.blow"] = least.ToString(); // of a cast in several steps the weakest; the crits are left out
            yield return StepScript.Must(StepSec, "the enemy falls", () =>
            {
                if (foe == null || foe.health.CurrentHealthValue <= 0) return true;
                foe.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = "AloneScript", damage = Lethal, showDamageEffect = false }, Own);
                return false;
            });
            yield return 2f;
            Sheet["fight.kills"] = (Felled() - felledBefore).ToString();
            for (int slot = 0; slot < Players; slot++) Wizard(slot)!.health.invulnerable = false;
        }

        // The enemy strikes each wizard once by itself.
        private IEnumerator Struck(Enemy foe)
        {
            var had = Enumerable.Range(0, Players).Select(slot => Wizard(slot)!.health.CurrentHealthValue).ToArray();
            var struck = new bool[Players];
            for (int slot = 0; slot < Players; slot++) Wizard(slot)!.health.invulnerable = false;
            yield return StepScript.Must(StepSec, $"a blow of the {FoeName} on each wizard", () =>
            {
                for (int slot = 0; slot < Players; slot++)
                {
                    Player wizard = Wizard(slot)!;
                    if (struck[slot]) continue;
                    if (wizard.health.CurrentHealthValue < had[slot] && wizard.health.lastAttack != null && wizard.health.lastAttack.entity == foe)
                    {
                        struck[slot] = wizard.health.invulnerable = true;
                        Sheet[slot == 0 ? "fight.struck" : "couch.struck"] = (had[slot] - wizard.health.CurrentHealthValue).ToString();
                    }
                    else if (Vector2.Distance(wizard.transform.position, foe.transform.position) > 1.6f) HostPlaces.PutQuietly(wizard, (Vector2)foe.transform.position + Vector2.left);
                }
                return struck.All(one => one);
            });
        }

        // Without the relics that would change the steps to come, and without those that cost nothing (StepRun.Buyable).
        internal static ItemStoreItem? Shelf(int gold) => SceneThings.All<ItemStoreItem>()
            .Where(shelf => !shelf.usePlatinumCost && shelf.Cost > 0 && shelf.Cost <= gold && shelf.promptTrigger != null
                && LootManager.completeItemDict.TryGetValue(shelf.ID ?? "", out Item item) && !(item is ResurrectItem) && shelf.ID != BuffWithFriendship.staticID)
            .OrderBy(shelf => shelf.transform.position.y).ThenBy(shelf => shelf.transform.position.x).FirstOrDefault();

        private IEnumerator Buy(int buyer)
        {
            ItemStoreItem shelf = Shelf(Player.goldWallet.balance) ?? throw new StepScript.Failed("nothing was tested: the relic is gone or too dear");
            Player wizard = Wizard(buyer)!;
            string relic = shelf.ID;
            int cost = shelf.Cost, had = 0;
            Vector2 before = shelf.promptTrigger.bounds.center;
            bool Has(int slot) => Wizard(slot)!.inventory.ContainsItem(relic);
            // At one computer the game fetches the second wizard to the first when they are 32 apart (CameraController.Update), in the middle of its purchase.
            if (_couch) HostPlaces.PutQuietly(Wizard(1 - buyer)!, before);
            HostPlaces.PutQuietly(wizard, before);
            yield return 2f; // the shelf notices it, and gold that lies about has come in
            float next = 0f;
            yield return StepScript.Must(StepSec, $"wizard {buyer} buys {relic}", () =>
            {
                if (Has(buyer)) return true;
                had = Player.goldWallet.balance;
                if (!shelf.promptTrigger.OverlapPoint(wizard.transform.position)) HostPlaces.PutQuietly(wizard, before);
                if (buyer == 1) Press("Interact", true);
                else if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + TapSec;
                    _tap = "Interact";
                }
                return false;
            });
            if (_couch) SimulatedInput.Pad.LetGo();
            int paid = had - Player.goldWallet.balance;
            Sheet["shop.paid"] = paid == cost ? "the price" : $"{paid} for {cost}";
            Sheet["shop.relic"] = "carried";
            Sheet["shop.buyer"] = _couch ? Has(0) ? "both" : "the second" : "the first";
            _host.Note("alone-bought", $"{relic} for {cost}");
        }

        private IEnumerator FallAndGetUp()
        {
            Player second = Wizard(1)!;
            // Beside the first: the ghost stays near whoever lives.
            HostPlaces.PutQuietly(second, Own.transform.position + 0.5f * Vector3.right);
            yield return Fall(1);
            Ghost? ghost = null;
            yield return StepScript.Must(StepSec, "the ghost of the second wizard", () => (ghost = SceneThings.One<Ghost>()) != null);
            Sheet["couch.falls"] = ghost!.parentPlayer == second ? "a ghost" : "a ghost of somebody else";
            Sheet["couch.bars-after-the-fall"] = $"{Bar(0) != "none"}, {Bar(1) != "none"}";
            Sheet["couch.souls"] = ghost.soulRequired.ToString();
            yield return 2f;
            ghost.ModifySoulCount(ghost.soulRequired - ghost.soulCount); // what its souls would do
            yield return StepScript.Must(StepSec, "the second wizard gets up", () =>
            {
                Press("Confirm", second.IsDead);
                return !second.IsDead;
            });
            SimulatedInput.Pad.LetGo();
            yield return 1f;
            Sheet["couch.gets-up"] = !second.IsDead && SceneThings.One<Ghost>() == null ? "yes" : "no";
            Sheet["couch.health-after"] = $"{Mathf.RoundToInt(100f * second.health.CurrentHealthValue / second.health.healthStat.ModifiedValue)} percent";
        }

        private IEnumerator Fall(int slot)
        {
            Player wizard = Wizard(slot)!;
            wizard.health.deathProof.RemoveMod(_survive);
            float next = 0f;
            yield return StepScript.Must(StepSec, $"wizard {slot} falls", () =>
            {
                if (wizard.IsDead) return true;
                if (Time.unscaledTime < next) return false;
                next = Time.unscaledTime + 0.5f;
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = "AloneScript", damage = Lethal, showDamageEffect = false });
                return false;
            });
        }

        private IEnumerator Die()
        {
            for (int slot = Players - 1; slot >= 0; slot--) yield return Fall(slot);
            var lines = (Dictionary<string, Text>)AccessTools.Field(typeof(DeathSummaryUI), "stats").GetValue(GameUI.deathSummary);
            yield return StepScript.Must(StepSec, "the results", () => lines["cancel"].gameObject.activeInHierarchy && lines["time"].text != "");
            yield return 1f;
            Sheet["death.summary"] = string.Join(", ", lines.Where(line => line.Value.gameObject.activeInHierarchy && line.Value.text.Trim() != "")
                .OrderBy(line => line.Key, StringComparer.Ordinal).Select(line => line.Key == "time" || line.Key == "plat" ? line.Key : $"{line.Key}={line.Value.text}").ToArray());
            Sheet["death.time-is-the-clocks"] = lines["time"].text == Globals.TimeToString(GameController.totalTime) ? "yes" : $"{lines["time"].text}, not {Globals.TimeToString(GameController.totalTime)}";
            float next = 0f;
            yield return StepScript.Must(StepSec, "Confirm closes the results", () =>
            {
                if (Scene != FloorScene) return true;
                if (Time.unscaledTime < next) return false;
                next = Time.unscaledTime + TapSec;
                _tap = "Confirm";
                return false;
            });
            yield return StepScript.Must(LoadSec, "the next scene stands", () => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty);
            yield return SettleSec;
            Sheet["death.leads-to"] = Scene;
            Sheet["death.gold-left"] = Player.goldWallet != null ? Player.goldWallet.balance.ToString() : "none";
        }

        // Which lines of the save are others than before, but for those that go by the floor and by what was unlocked before. Numbers only where the script knows them.
        private static readonly string[] ByChance = { "playTime", "platinum", "relic.", "stat.", "arcana.", "arcanaUses.", "elementUses.", "enemy.", "choice.", "own.runs" };

        private void LookAtSave(Dictionary<string, string> before)
        {
            var after = SaveLedger.OnDisk();
            string Of(Dictionary<string, string> save, string key) => save.TryGetValue(key, out string value) ? value : "0";
            int Grew(string key) => int.Parse(Of(after, key)) - int.Parse(Of(before, key));
            Sheet["save.falls"] = Grew("stat.Death").ToString();
            Sheet["save.enemies"] = after.Keys.Where(key => key.StartsWith("enemy.", StringComparison.Ordinal)).Sum(key => Grew(key)).ToString();
            Sheet["save.shape"] = SaveLedger.WizardsOnDisk().ToString();
            var changed = before.Keys.Union(after.Keys).Where(key => Of(before, key) != Of(after, key) && !ByChance.Any(one => key.StartsWith(one, StringComparison.Ordinal)))
                .OrderBy(key => key, StringComparer.Ordinal).Select(key => $"{key}={Of(after, key)}").ToArray();
            Sheet["save.changed"] = changed.Length == 0 ? "nothing else" : string.Join("; ", changed);
            Sheet["save.wizard"] = Of(after, "own.wizard");
        }

        private static int Felled() => ((Dictionary<string, int>)AccessTools.Field(typeof(GameData.GameStats), "enemiesDefeatedDictionary")
            .GetValue(GameDataManager.gameData.gameStats)).Values.Sum();
    }
}
#endif
