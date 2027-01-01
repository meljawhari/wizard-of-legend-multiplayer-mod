#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Does the memory in use grow in a player's game too, and in the game without a session? A measurement, no proof: nothing it measures can fail
    // the run, only that it did not play. The recorder, the layout watch and the invariants are off, so what they keep is not in it.
    //   memory-growth        three players: the five areas, one floor after the other, four laps
    //   memory-growth-alone  the same with one instance (-Instances 1): the mod is loaded, nobody hosts, and the patches that come in with a session
    //                        are not there. It is the title menu's "Single Player"
    //   memory-growth-bare   as alone, but as soon as the wizard is there the mod's patches are taken out, all but those by which the script presses
    //                        buttons. What still grows then is the game's own; what alone has more is the patches'
    //   memory-wizards-bare  as bare: three times a floor, a death and the hub, and then what memory-floors counts (OldWizards). So it says whether the original game keeps its old wizards too
    // On each floor the party goes from enemy to enemy, fights each for some seconds, and then it dies. No boss, no shop, no chest.
    // Every game measures itself, in its log:
    //   note growth-floor        after a collection that the test asks for, when the floor stands and before it is left; with what the static lists hold
    //   note growth-collection   after each collection that came by itself
    //   note growth-result       MB a minute and MB a floor, each floor against the same area one lap before, from the second lap on
    //   note growth-earlier      after the same: what of earlier floors is still in memory
    //   note compare, note more  after the last area of laps two and four: what there is more of, by who holds it and by class (HeldMemory.Compare)
    //   note held                whose the memory is, at the end (HeldMemory)
    // The bot looks for enemies more often than a player's game does; that makes garbage but keeps nothing.
    [Scenario("memory-growth", 0)]
    [Scenario("memory-growth-alone", 1)]
    [Scenario("memory-growth-bare", 2)]
    [Scenario("memory-wizards-bare", 3)]
    internal sealed class GrowthProof : IAutoTestScenario
    {
        private static readonly string[] Areas = { "Ice", "Earth", "Fire", "Air", "Lightning" };
        private const int Laps = 4;
        private const float FloorSec = 20f, FightSec = 4f, SettleSec = 3f, DieSec = 6f, HitEverySec = 0.5f, LookEverySec = 0.5f;
        private const float JoinSec = 180f, WizardSec = 180f, LoadSec = 90f, HostSec = 1500f, GuestsLeaveSec = 12f;
        private const int Lethal = 99999;
        private const string Over = "over";

        private sealed class Failed : Exception { internal Failed(string what) : base(what) { } }

        private readonly IScenarioHost _host;
        private readonly bool _alone, _bare;
        private readonly OldWizards? _wizards;
        private int _takenOut;
        private readonly F4HostBootstrapper _boot;
        private readonly SoakBot _bot = new SoakBot(false) { AnswersPrompt = false };
        private readonly StageFile _stage = new StageFile("memory-growth");
        private readonly GrowthMeter _arrived = new GrowthMeter(), _left = new GrowthMeter();
        private readonly Dictionary<string, int> _laps = new Dictionary<string, int>();
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("MemoryGrowth", true, 0);
        private readonly HashSet<Enemy> _skip = new HashSet<Enemy>();
        private readonly List<Entity> _foes = new List<Entity>();
        private readonly Stack<IEnumerator> _script = new Stack<IEnumerator>();
        private float _waitUntil, _foesAt, _dialAt, _startedAt = -1f;
        private int _collections, _floors, _felled;
        private bool _done;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public GrowthProof(IScenarioHost host, int alone)
        {
            _host = host;
            _alone = alone != 0;
            _bare = alone >= 2;
            _wizards = alone == 3 ? new OldWizards(host.Note) : null;
            _boot = new F4HostBootstrapper(host, "wizard", menuIndex: _alone ? 0 : -1, alone: _alone);
            SyncRecorder.EndFile(); // before a session begins, so its hooks never come in
            LayoutWatch.Watching = false;
            InputCapture.ScriptedAlone = _alone;
            InputCapture.SetScriptedProvider(() => _bot.Poll());
            _bot.Foes = Foes;
            if (_alone || host.IsHostRole) _stage.Clear();
            _script.Push(Leads ? Lead() : Follow());
        }

        private bool Leads => _alone || _host.IsHostRole;
        private int Players => _alone ? 1 : Plugin.AutoTestExpectedClients.Value + 1;
        private static Player? Wizard(int slot) => GameController.playerScripts != null && slot < GameController.playerScripts.Length ? GameController.playerScripts[slot] : null;

        public void Tick(float now)
        {
            if (_done) return;
            if (_startedAt < 0f) _startedAt = now;
            NoteCollection();
            _wizards?.See();
            // The patch that numbers the wizard's own device comes in with a session; without a number the script cannot steer it.
            if (_alone && Wizard(0) is Player own && own != null && own.inputDevice != null) own.inputDevice.playerID = 0;
            try
            {
                while (now >= _waitUntil && _script.Count > 0)
                {
                    var top = _script.Peek();
                    if (!top.MoveNext()) _script.Pop();
                    else if (top.Current is IEnumerator inner) _script.Push(inner);
                    else if (top.Current is float sec) _waitUntil = now + sec;
                    else return; // the next frame
                }
                if (_script.Count > 0) return;
                Judge();
            }
            catch (Failed e) { _host.Fail("memory-growth-ran", e.Message); }
            _done = true;
            _bot.Mode = BotMode.Idle;
            InputCapture.ScriptedAlone = false;
            _host.Finish();
        }

        // -- Host, or the only one ---------------------------------------------------------------

        private IEnumerator Lead()
        {
            if (!_alone) yield return Join();
            yield return Until(WizardSec, "a wizard in the own room", () =>
            {
                if (_boot.Pump(Time.unscaledTime) == F4HostBootstrapper.Status.Failed) throw new Failed("the own wizard could not join");
                return !LoadingScreen.loading && Enumerable.Range(0, Players).All(slot => Wizard(slot) != null);
            });
            yield return SettleSec;
            if (_bare) _takenOut = ModPatches.TakeOut();
            if (_wizards != null)
            {
                yield return Runs();
                yield break;
            }
            for (int lap = 1; lap <= Laps; lap++)
                foreach (string area in Areas)
                {
                    // Always the first floor of a run: no floor is harder than the one a lap before.
                    GameController.tierCount = 0;
                    GameController.stageCount = 0;
                    GameController.LoadLevel(area);
                    yield return Until(LoadSec, area, () => OnFloor(area));
                    yield return Floor(area, () => false);
                }
            _stage.Write(Over);
            if (!_alone) yield return GuestsLeaveSec;
        }

        private IEnumerator Runs()
        {
            for (int run = 0; run < RunsPlayed; run++)
            {
                _host.Note("memory-round", $"{run + 1}: {GC.GetTotalMemory(true) >> 20} MB, {_wizards!.Seen} wizards so far");
                HeldMemory.TellTexts();
                string area = Areas[run];
                GameController.LoadLevel(area);
                yield return Until(LoadSec, area, () => OnFloor(area));
                yield return Floor(area, () => false);
                Wizard(0)!.health.deathProof.RemoveMod(_survive);
                float nextBlow = 0f;
                _bot.Mode = BotMode.Confirm; // leaves the summary
                bool ownRoom = false;
                yield return Until(LoadSec, "back in the hub", () =>
                {
                    if (Time.unscaledTime >= nextBlow && OnFloor(area) && Wizard(0) is Player own && IsLiving(own))
                    {
                        nextBlow = Time.unscaledTime + HitEverySec;
                        own.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = "MemoryGrowth", damage = Lethal, showDamageEffect = false });
                    }
                    ownRoom = SceneManager.GetActiveScene().name == "PlayerRoom" && !LoadingScreen.loading; // where the game goes back to without a session, and where nobody is before he joins
                    return ownRoom || OnFloor(ScenarioGates.HubScene);
                });
                _runs++;
                if (ownRoom)
                {
                    float giveUp = Time.unscaledTime + WizardSec;
                    while (Wizard(0) == null && Time.unscaledTime < giveUp)
                    {
                        _boot.PumpRejoin(Time.unscaledTime);
                        yield return null;
                    }
                    if (Wizard(0) == null)
                    {
                        _host.Note("memory-wizards", $"nobody could join again in the own room; counted after {_runs} runs");
                        break;
                    }
                }
                _bot.Mode = BotMode.Idle;
                yield return SettleSec;
            }
            _host.Note("memory-round", $"{RunsPlayed + 1}: {GC.GetTotalMemory(true) >> 20} MB, {_wizards!.Seen} wizards so far");
            HeldMemory.TellTexts();
            yield return StandSec;
            _bot.LetGo();
            while (!_wizards.Counted()) yield return null;
        }
        private int _runs; // played to their end
        private const int RunsPlayed = 3;
        private const float StandSec = 85f;

        private IEnumerator Fight(float until)
        {
            while (Time.unscaledTime < until)
            {
                var enemy = Nearest();
                if (enemy == null) { yield return 1f; continue; }
                for (int slot = 0; slot < Players; slot++)
                    if (Wizard(slot) is Player wizard && wizard != null && !wizard.IsDead) wizard.TeleportToArea(enemy.transform.position, false, false, false);
                _bot.Mode = BotMode.Fight;
                float end = Time.unscaledTime + FightSec, giveUp = end + DieSec;
                while (IsLiving(enemy) && Time.unscaledTime < end) yield return null;
                while (IsLiving(enemy) && Time.unscaledTime < giveUp)
                {
                    enemy!.health.TakeDamage(new AttackInfo { skillCategory = "", skillID = "MemoryGrowth", damage = Lethal, showDamageEffect = false });
                    yield return HitEverySec;
                }
                if (IsLiving(enemy)) _skip.Add(enemy!); // one that cannot be hit now
                else _felled++;
                _bot.Mode = BotMode.Idle;
                yield return 0.5f;
            }
        }

        private Enemy? Nearest()
        {
            var own = Wizard(0);
            if (own == null) return null;
            Enemy? best = null;
            float least = float.MaxValue;
            foreach (var one in SceneThings.All<Enemy>())
            {
                float far = ((Vector2)(one.transform.position - own.transform.position)).sqrMagnitude;
                if (far >= least || !IsLiving(one) || _skip.Contains(one)) continue;
                least = far;
                best = one;
            }
            return best;
        }

        // -- Guest -------------------------------------------------------------------------------

        private IEnumerator Follow()
        {
            yield return Join();
            string last = "";
            bool Ended() => _floors > 0 && _stage.Read() == Over;
            while (!Ended())
            {
                string next = "";
                yield return Until(HostSec, "the host's next floor", () =>
                {
                    if (!NetManager.IsConnected) throw new Failed("the connection was lost");
                    next = Areas.FirstOrDefault(area => area != last && OnFloor(area)) ?? "";
                    return next != "" || Ended();
                });
                if (next == "") yield break;
                last = next;
                yield return Floor(next, Ended);
            }
        }

        // -- Every game --------------------------------------------------------------------------

        private IEnumerator Join()
        {
            yield return Until(JoinSec, "everybody in the session", () =>
            {
                if (NetManager.State == ConnectionState.Idle && Time.unscaledTime >= _dialAt)
                {
                    _dialAt = Time.unscaledTime + 5f;
                    F4Mesh.StartOurRole(_host.IsHostRole);
                }
                return F4Mesh.Joined(_host.IsHostRole, Players - 1);
            });
        }

        private bool OnFloor(string area) => SceneManager.GetActiveScene().name == area && !LoadingScreen.loading && GameController.queuedLevelName == string.Empty
            && Enumerable.Range(0, Players).All(slot => Wizard(slot) != null);

        private IEnumerator Floor(string area, Func<bool> ended)
        {
            _laps.TryGetValue(area, out int lap);
            _laps[area] = ++lap;
            _floors++;
            _skip.Clear();
            for (int slot = 0; slot < Players; slot++)
                if (Wizard(slot) is Player wizard && !wizard.health.deathProof.CurrentValue) wizard.health.deathProof.AddMod(_survive);
            yield return SettleSec;
            // Nobody came through a portal, which would end the pause.
            GameController.PauseAllPlayers(false);
            Measure(_arrived, "arrived", area, lap);
            float until = Time.unscaledTime + FloorSec;
            if (Leads) yield return Fight(until);
            else
            {
                _bot.Mode = BotMode.Fight;
                while (Time.unscaledTime < until - 1f && !ended() && OnFloor(area)) yield return null; // so that the host has not left yet
                _bot.Mode = BotMode.Idle;
            }
            Measure(_left, "leaves", area, lap);
            if (_wizards != null) yield break;
            HeldMemory.RememberFloor();
            // The game stands still for some seconds. Two laps apart, so that what differs is no matter of the area.
            if (area == Areas[Areas.Length - 1] && lap % 2 == 0) HeldMemory.Compare("lap " + lap);
        }

        private void Measure(GrowthMeter meter, string when, string area, int lap)
        {
            long used = GC.GetTotalMemory(true);
            _collections = GC.CollectionCount(0);
            double mb = used / 1048576.0;
            meter.Add(lap, area, Time.realtimeSinceStartup / 60.0, mb);
            _host.Note("growth-floor", $"{Time.realtimeSinceStartup:F0} s, lap {lap} {area} {when}: {mb:F1} MB; {HeldMemory.Lists()}");
            if (when == "arrived") _host.Note("growth-earlier", $"lap {lap} {area}: {HeldMemory.OfEarlierFloors()}");
        }

        private void NoteCollection()
        {
            int now = GC.CollectionCount(0);
            if (now == _collections) return;
            _collections = now;
            _host.Note("growth-collection", $"{Time.realtimeSinceStartup:F0} s: {(GC.GetTotalMemory(false) / 1048576.0):F1} MB, frame of {Time.unscaledDeltaTime * 1000f:F0} ms{(LoadingScreen.loading ? ", loading" : "")}");
        }

        private void Judge()
        {
            foreach (var one in new[] { new KeyValuePair<string, GrowthMeter>("arrived", _arrived), new KeyValuePair<string, GrowthMeter>("leaves", _left) })
                if (one.Value.Result(out double minute, out double floor, out int pairs))
                    _host.Note("growth-result", $"{(_bare ? "bare" : _alone ? "alone" : _host.IsHostRole ? "host" : "guest")}, {one.Key}: {minute:F2} MB a minute, {floor:F2} MB a floor, from {pairs} pairs of floors");
            int wanted = _wizards != null ? Math.Max(_runs, 1) : Laps * Areas.Length;
            Decide("recorder-off", !SyncRecorder.On, "what the recorder keeps would be in the numbers");
            if (_alone) Decide("no-session", !NetManager.IsConnected && Plugin.PatchedWhere == "", "nobody hosted and the patches of a session did not come in");
            if (_bare) Decide("patches-out", _takenOut > 0 && !ModPatches.Methods().Any(), $"{_takenOut} methods without the mod's patches, {ModPatches.Methods().Count()} still have them");
            Decide("floors", _floors >= wanted, $"{_floors} of {wanted} floors");
            Decide("bot-fought", _bot.Attacks > 0, $"{_bot.Attacks} attacks by the own wizard");
            if (Leads) Decide("enemies-felled", _felled >= wanted, $"{_felled} enemies, at least one a floor is wanted");
        }

        private void Decide(string check, bool good, string detail)
        {
            if (good) _host.Pass(check, detail);
            else _host.Fail(check, detail);
        }

        private static IEnumerator Until(float limitSec, string what, Func<bool> done)
        {
            float end = Time.unscaledTime + limitSec;
            while (!done())
            {
                if (Time.unscaledTime > end) throw new Failed($"not reached within {limitSec:F0} s: {what} (now in {SceneManager.GetActiveScene().name})");
                yield return null;
            }
        }

        // Without a session no enemy has a number, by which the other tests find them.
        private IEnumerable<Entity> Foes()
        {
            if (Time.unscaledTime >= _foesAt)
            {
                _foesAt = Time.unscaledTime + LookEverySec;
                _foes.Clear();
                foreach (var one in SceneThings.All<Enemy>()) _foes.Add(one);
            }
            return _foes.Where(IsLiving);
        }

        private static bool IsLiving(Entity? one) =>
            one != null && one.gameObject.activeInHierarchy && one.health != null && one.health.CurrentHealthValue > 0 && (one.fsm == null || one.fsm.currentStateName != "Dead");
    }
}
#endif
