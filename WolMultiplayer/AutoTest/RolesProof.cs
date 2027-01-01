#if DEBUG
using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // An evening with a friend: several sessions in one start of the game, and the two change who hosts. A is the first game, B the second.
    //   leg 0   A plays alone, before it was ever online (AloneScript)
    //   leg 1   A hosts B: a floor, a fight, the host buys a relic. A leaves, both are back at the title screen
    //   leg 2   B hosts A: the same, and the guest buys
    //   leg 3   A plays alone again, as in leg 0: nothing of the two sessions may show (AloneProof.Judge)
    //   leg 4   A hosts B again
    // Each session ends with nothing-left-behind on both screens (TitleTwice). The screens of each session are compared, whoever hosts it
    // (scripts/compare-run.ps1). Both games run on one port, so there is no bad connection in between here.
    // Without the fix: in OwnOutfit.Of leave out the question for a session (leg 3).
    [Scenario("roles")]
    internal sealed class RolesProof : IAutoTestScenario
    {
        private const string FloorScene = "Ice";
        private const float MeetSec = 480f, JoinSec = 180f, LoadSec = 90f, StepSec = 60f, FightSec = 8f, SettleSec = 3f, HitEverySec = 0.5f, DialSec = 5f;
        private const int Purse = 5000, Lethal = 99999, Floors = 5, Legs = 5, SameRunSec = 240;
        private const string LastCast = "WindSlashBasic", Fights = "fight", Buys = "buy", Rests = "rest", Over = "over", Here = "here", Failed = "failed";

        private readonly IScenarioHost _host;
        private readonly StepScript _script;
        private readonly SoakBot _bot = new SoakBot(false) { AnswersPrompt = false };
        private readonly StageFile _own, _others; // how far each game is: "<leg> <word> <when that game began, in seconds>"
        private readonly long _began = DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Roles", true, 0);
        private readonly int _port;
        private AloneScript? _alone;
        private TitleTwice? _title;
        private bool _done;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public RolesProof(IScenarioHost host)
        {
            _host = host;
            _own = new StageFile(IsA ? "roles-a" : "roles-b");
            _others = new StageFile(IsA ? "roles-b" : "roles-a");
            _own.Clear();
            Plugin.AutoTestScenario.ConfigFile.SaveOnConfigSet = false; // the port is changed for this run only
            _port = IsA ? Plugin.AutoTestListenPort.Value : Plugin.AutoTestConnectPort.Value;
            _script = new StepScript(Evening());
        }

        private bool IsA => _host.IsHostRole;
        private static string Scene => SceneManager.GetActiveScene().name;
        private static Player? Wizard(int slot) => GameController.playerScripts != null && slot < GameController.playerScripts.Length ? GameController.playerScripts[slot] : null;
        private static bool BothOn(string scene) => Scene == scene && !LoadingScreen.loading && GameController.queuedLevelName == string.Empty && Wizard(0) != null && Wizard(1) != null;

        public void Tick(float now)
        {
            if (_done) return;
            _title?.Watch();
            _alone?.Watch();
            try { if (!_script.Run(now)) return; }
            catch (StepScript.Failed e)
            {
                _host.FailForAll("evening-played", e.Message);
                _alone?.BreakOff();
                Tell(Legs, Failed);
            }
            _done = true;
            _bot.Mode = BotMode.Idle;
            InputCapture.ScriptedAlone = false;
            _host.Finish();
        }

        private IEnumerator Evening()
        {
            yield return StepScript.Must(StepSec, "the title screen", () => AloneScript.AtTitle);
            _host.Note("port", _port.ToString());
            if (_port <= 0) throw new StepScript.Failed("the harness gave no port");
            var before = new AloneScript(_host, false, "before");
            var after = new AloneScript(_host, false, "after");
            if (IsA)
            {
                SaveSandbox.KeepFiles();
                yield return Alone(before);
                foreach (string wrong in AloneSheet.Missing(before.Sheet, false)) _host.Fail("before-complete", wrong);
            }
            yield return Meet(1);
            yield return Session(1, IsA, guestBuys: false);
            yield return Meet(2);
            yield return Session(2, !IsA, guestBuys: true);
            if (IsA)
            {
                yield return Alone(after);
                AloneProof.Whole(_host, after, false);
                AloneProof.Alike(_host, after, before);
            }
            yield return Meet(4);
            yield return Session(4, IsA, guestBuys: false);
            yield return Meet(Legs); // whoever is done first would end the other's game
            _host.Pass("evening-played", $"{Legs} legs");
        }

        private IEnumerator Alone(AloneScript script)
        {
            SaveSandbox.PutBackFiles();
            _alone = script;
            yield return script.Play();
            _alone = null;
        }

        // -- Between the two games ------------------------------------------------------------------

        private void Tell(int leg, string word) => _own.Write($"{leg} {word} {_began}");

        // The file of the run before may still lie there: that game began a whole run earlier.
        private string Said(out int leg)
        {
            string[] part = _others.Read().Split(' ');
            leg = 0;
            if (part.Length != 3 || Math.Abs(long.Parse(part[2]) - _began) > SameRunSec) return "";
            leg = int.Parse(part[0]);
            return part[1];
        }

        private string Said(int leg)
        {
            string word = Said(out int of);
            return of == leg ? word : "";
        }

        private IEnumerator Meet(int leg)
        {
            Tell(leg, Here);
            yield return StepScript.Must(MeetSec, $"the other game at leg {leg}", () =>
            {
                if (Said(out int others) == Failed) throw new StepScript.Failed("the other game could not go on");
                return others >= leg;
            });
        }

        // -- A session -------------------------------------------------------------------------------

        private IEnumerator Session(int leg, bool hosts, bool guestBuys)
        {
            string name = $"-leg{leg}";
            _title = new TitleTwice();
            yield return StepScript.Must(StepSec, "a quiet title screen", _title.LooksBefore);
            Plugin.AutoTestListenPort.Value = hosts ? _port : 0;
            Plugin.AutoTestConnectPort.Value = hosts ? 0 : _port;
            InputCapture.SetScriptedProvider(_bot.Poll);
            _bot.Mode = BotMode.Idle;

            float dialAt = 0f;
            yield return StepScript.Must(JoinSec, $"both in the session of leg {leg}", () =>
            {
                if (NetManager.State == ConnectionState.Idle && Time.unscaledTime >= dialAt)
                {
                    dialAt = Time.unscaledTime + DialSec;
                    F4Mesh.StartOurRole(hosts);
                }
                return F4Mesh.Joined(hosts, 1);
            });
            Decide("role" + name, NetManager.IsHost == hosts && NetManager.OwnSlot == (hosts ? 0 : 1), $"host={NetManager.IsHost} slot={NetManager.OwnSlot}");

            var boot = new F4HostBootstrapper(_host, "wizard" + name, alone: hosts);
            yield return StepScript.Must(JoinSec, "both wizards in the own room", () =>
            {
                if (hosts && boot.Pump(Time.unscaledTime) == F4HostBootstrapper.Status.Failed) throw new StepScript.Failed("the host's wizard could not join");
                return BothOn("PlayerRoom");
            });
            yield return SettleSec;
            if (hosts) yield return Lead(leg, guestBuys ? 1 : 0, name);
            else yield return Follow(leg, guestBuys, name);

            // The host leaves as if it quit: by the pause menu it would take everybody along to the lobby.
            _bot.Mode = BotMode.Idle;
            if (hosts)
            {
                Decide("goodbye" + name, SessionEndProof.SayGoodbyeAsOnQuit(), "the host left as on Quit");
                ActsAfterTheGoodbye(name);
                GameController.LoadLevel("TitleScreen");
            }
            else yield return StepScript.Must(StepSec, "the word that the host left", () => LobbyScreen.Current == LobbyScreen.View.Message);
            yield return StepScript.Must(LoadSec, "back at the title screen, and what is left behind", () =>
            {
                if (AloneScript.AtTitle && LobbyScreen.Current == LobbyScreen.View.Message) LobbyScreen.Choose("Back");
                return _title.Judge(_host, Time.unscaledTime, name);
            });
            _title = null;
            InputCapture.SetScriptedProvider(null);
        }

        // The session is over and all is cleared, but the old floor is still there until the title screen comes: somebody is struck there and casts, and nothing of that may lie there as the next
        // session begins. That one finds it (its first look had slot 0 struck, 2026-12-31_16-26-59); the check of this one takes a time of its own span for a clock.
        // Without the fix: in NetManager.TrackSessionActive leave out RaiseSessionEnd.
        private void ActsAfterTheGoodbye(string name)
        {
            var wizard = Wizard(0)!;
            int before = wizard.health.CurrentHealthValue;
            var by = SoakSession.LivingEnemies().FirstOrDefault();
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillCategory = "", skillID = "Roles", damage = 1, showDamageEffect = false }, by);
            bool struck = wizard.health.CurrentHealthValue < before;
            wizard.fsm.ChangeState(LastCast);
            Decide("acts-after-goodbye" + name, struck && wizard.fsm.currentStateName == LastCast && NetManager.SessionActive && !NetManager.IsHost,
                $"struck {struck}, then {wizard.fsm.currentStateName}, on the old floor");
        }

        private IEnumerator Lead(int leg, int buyer, string name)
        {
            ItemStoreItem? shelf = null;
            for (int tries = 0; shelf == null; tries++)
            {
                if (tries == Floors) throw new StepScript.Failed($"nothing was tested: no relic for gold on {Floors} floors");
                GameController.tierCount = 0;
                GameController.stageCount = 0;
                GameController.LoadLevel(FloorScene);
                yield return StepScript.Must(LoadSec, "the floor", () => BothOn(FloorScene));
                yield return 2f * SettleSec; // the guest's too
                shelf = AloneScript.Shelf(int.MaxValue);
            }
            GameController.PauseAllPlayers(false); // nobody came through a portal, which would end the pause
            for (int slot = 0; slot < 2; slot++) Wizard(slot)!.health.deathProof.AddMod(_survive);

            Entity? foe = SoakSession.LivingEnemies().OrderBy(one => Vector2.Distance(one.transform.position, Wizard(0)!.transform.position)).FirstOrDefault();
            if (foe == null) throw new StepScript.Failed("nothing was tested: no enemy on the floor");
            for (int slot = 0; slot < 2; slot++) HostPlaces.Put(Wizard(slot)!, foe.transform.position + (slot == 0 ? 1.2f : -1.2f) * Vector3.left);
            int attacks = _bot.Attacks;
            Tell(leg, Fights);
            _bot.Mode = BotMode.Fight;
            yield return FightSec;
            _bot.Mode = BotMode.Idle;
            Tell(leg, Rests);
            yield return StepScript.Must(StepSec, "the enemy falls", () =>
            {
                if (foe == null || foe.health.CurrentHealthValue <= 0) return true;
                foe.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = "Roles", damage = Lethal, showDamageEffect = false }, Wizard(0));
                return false;
            });
            Decide("host-fought" + name, _bot.Attacks > attacks, $"{_bot.Attacks - attacks} attacks by the host's wizard");
            yield return SettleSec;

            Player.goldWallet.Deposit(Purse);
            shelf = AloneScript.Shelf(Player.goldWallet.balance) ?? throw new StepScript.Failed("nothing was tested: the relic is gone");
            string relic = shelf.ID;
            int cost = shelf.Cost, had = 0;
            HostPlaces.Put(Wizard(buyer)!, shelf.promptTrigger.bounds.center);
            yield return 2f;
            Tell(leg, Buys);
            if (buyer == 0) _bot.Mode = BotMode.Buy;
            yield return StepScript.Must(StepSec, $"wizard {buyer} buys {relic}", () =>
            {
                if (Wizard(buyer)!.inventory.ContainsItem(relic)) return true;
                had = Player.goldWallet.balance;
                return false;
            });
            _bot.Mode = BotMode.Idle;
            Decide("bought" + name, had - Player.goldWallet.balance == cost && !Wizard(1 - buyer)!.inventory.ContainsItem(relic),
                $"wizard {buyer} has {relic}; {had - Player.goldWallet.balance} gold for {cost}");
            Tell(leg, Over);
            yield return StepScript.Must(StepSec, "the guest has seen it", () => Said(leg) == Over);
            yield return SettleSec;
        }

        private IEnumerator Follow(int leg, bool buys, string name)
        {
            int attacks = _bot.Attacks, relics = -1;
            bool free = false;
            yield return StepScript.Must(Floors * LoadSec + 3f * StepSec, "the host's floor, fight and purchase", () =>
            {
                if (!NetManager.IsConnected) throw new StepScript.Failed("the connection was lost");
                string word = BothOn(FloorScene) ? Said(leg) : "";
                if (word == Fights && !free)
                {
                    free = true;
                    GameController.PauseAllPlayers(false); // as the host did: the pause is each screen's own, and nobody came through a portal here either
                    for (int slot = 0; slot < 2; slot++) Wizard(slot)!.health.deathProof.AddMod(_survive); // the same on both screens, or the comparison finds it
                }
                if (word == Rests) relics = Relics(buys ? 1 : 0);
                _bot.Mode = word == Fights ? BotMode.Fight : word == Buys && buys ? BotMode.Buy : BotMode.Idle;
                return word == Over;
            });
            _bot.Mode = BotMode.Idle;
            yield return 1f;
            Decide("guest-fought" + name, _bot.Attacks > attacks, $"{_bot.Attacks - attacks} attacks by the guest's wizard");
            int now = Relics(buys ? 1 : 0);
            Decide("purchase-seen" + name, relics >= 0 && now == relics + 1, $"wizard {(buys ? 1 : 0)} has {now} relics on the guest's screen, {relics} before");
            Tell(leg, Over);
        }

        private static int Relics(int slot) => Wizard(slot)!.inventory.itemDict.Count;

        private void Decide(string check, bool good, string detail)
        {
            if (good) _host.Pass(check, detail);
            else _host.Fail(check, detail);
        }
    }
}
#endif
