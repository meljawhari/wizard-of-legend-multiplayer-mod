#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // smooth          in an empty boss room; then the same with a knight and a ghoul that run after the wizards
    // smooth-versus   in the arena, without enemies
    // Both players walk in straight lines, turn, walk slanting, dash, strike while they walk, walk in a circle and stand. Meant for 0, 100 and 200 ms, with
    // jitter and loss (-Chaos). The recorder measures how evenly the copies move and whether their pictures fit in every run ("move" records,
    // MotionMeter.cs), and tools/SyncCompare puts it into compare.txt beside the same movement where it is played ("How evenly they moved", "Other pictures").
    // Judged here, without enemies about, whose bodies push the original back as well:
    //   evenly-<who>    the copy of this wizard does not step back while it walks. Without WizardCopies.cs evenly-host fails: 15 to 131 steps
    // This test also makes sure that there was something to measure:
    //   played-<who>    this wizard walked, dashed and struck on its own player's screen
    //   shown-<who>     and went as far on the other one
    //   enemies-ran     both kinds, on both screens (co-op)
    //   evenly-enemies  they step back on the guest's screen hardly more often than on the host's, where bodies push them. Without StreamClock.cs it fails
    //                   with -Chaos jitter-50: 96 to 121 steps a minute, 1 on the host
    //   led-not-put     an enemy's body that stood in the guest's way on one screen only makes its own wizard glide, not jump. Without LedBack.cs it
    //                   jumped 2 to 10 times a run, up to 5 units
    //   recorded        the recorder was on all the time
    [Scenario("smooth")]
    [Scenario("smooth-versus")]
    internal sealed class SmoothProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel";
        private const int Laps = 4; // each part
        private const float LapSec = 8f, LimitSec = 20f, SettleSec = 1f, Lane = 1.5f, Near = 0.3f;
        private const float LeastWay = 15f, LeastRun = 10f, Same = 0.75f; // units a lap; units; share of the way
        // In four laps. Where they are played there were none in any of six runs on 2026-12-28. The copies had 15 and 21 without delay, 28 with 5 % lost, 36 at
        // 100 ms, 45 at 200 ms, 131 with 50 ms of jitter; with WizardCopies none, or one with that jitter, in a computed line (CopyPathTests).
        private const int MostStepsBack = 3;
        // A wall between the two places is the one reason left. Without LedBack there were 2, 3, 10, 3, 5 and 8 in six runs on 2026-12-28.
        private const int MostPut = 1;
        // More than on the host's screen, both enemies together, in four laps (some 40 s). Without StreamClock 0 to 10 a minute on a good line, 5 to 30 with 5 % lost,
        // 10 to 20 at 100 and 200 ms, 96 to 121 with 50 ms of jitter (12 runs on 2026-12-28); in a computed line (EnemyWalkTests) 2 a minute at most with it.
        private const int MostEnemyStepsBack = 5;
        private const float LongFrameSec = 0.1f;
        private static readonly string[] Kinds = { "Knight", "Ghoul" };

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Smooth", true, 0);
        private readonly float[] _way = new float[2];
        private readonly MotionMeter[] _meters = { new MotionMeter(), new MotionMeter() }; // both wizards, alone
        private readonly Vector2[] _last = new Vector2[2];
        private readonly Dictionary<string, float> _ran = new Dictionary<string, float>(); // by kind of enemy
        private readonly Dictionary<Enemy, MotionMeter> _enemyMeters = new Dictionary<Enemy, MotionMeter>();
        private readonly Dictionary<Enemy, Vector2> _enemyAt = new Dictionary<Enemy, Vector2>();
        private int _dashes, _strikes, _lapsDone;
        private string _doing = "", _guestSaid = "";
        private float _from = -1f;
        private Vector2 _home;
        private ScenarioTimeline _lap = Lap();
        private bool _recorded = true, _alone, _watches;
        private int _putBefore, _ledBefore;
        private float _stood; // seconds in long frames; a wizard that is 6 units away after one is put there

        public SmoothProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            InputCapture.SetScriptedProvider(Poll);
            Camera.onPreCull += Draws; // on both screens: only the host runs Play
        }

        private static ScenarioTimeline Lap() => new ScenarioTimeline()
            .Move(0f, 0.7f, Vector2.right).Move(0.7f, 1.4f, Vector2.left)
            .Move(1.4f, 1.9f, new Vector2(1f, 1f)).Move(1.9f, 2.4f, new Vector2(-1f, -1f))
            .Move(2.6f, 3.3f, Vector2.left).Tap(2.9f, "Skill1").Move(3.6f, 4.3f, Vector2.right).Tap(3.9f, "Skill1")
            .Move(4.5f, 5.1f, Vector2.right).Tap(4.7f, "Skill0").Move(5.1f, 5.7f, Vector2.left).Tap(5.3f, "Skill0");

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            if (_from < 0f || GameController.playerScripts == null || Own == null) return state;
            float t = Time.unscaledTime - _from;
            if (t >= LapSec)
            {
                _from += LapSec;
                t -= LapSec;
                _lapsDone++;
                _lap = Lap();
            }
            state = _lap.Poll(t);
            if (t >= 5.7f && t < 6.7f) state.MoveVector = Quaternion.Euler(0f, 0f, 360f * (t - 5.7f)) * Vector3.right;
            else if (t >= 6.7f && t < 7.6f)
            {
                Vector2 back = _home - (Vector2)Own.transform.position;
                if (back.magnitude > Near) state.MoveVector = back.normalized;
            }
            state.AimVector = state.MoveVector != Vector2.zero ? state.MoveVector : Vector2.right;
            return state;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else
            {
                yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
                HostPlaces.Put(Wizard(0), middle + Lane * Vector2.up);
                HostPlaces.Put(Wizard(Guest), middle + Lane * Vector2.down);
                yield return Wait(SettleSec);
            }
            yield return Part("alone");
            if (Versus) yield break;
            Vector2 at = Wizard(0).transform.position;
            for (int i = 0; i < Kinds.Length; i++)
                HarmlessEnemy.Make(Enemy.Spawn(Kinds[i], at + (i == 0 ? 6f : -6f) * Vector2.right, Level.levelContainer, false, true, false, true, false)); // it only runs after them
            yield return Part("followed");
        }

        private IEnumerator Part(string name)
        {
            Order(name);
            yield return Until("both-played", Laps * LapSec + LimitSec, () => _lapsDone >= Laps && GuestSays() != "");
            yield return Wait(SettleSec);
            Order(name + "-over");
            yield return Until("guest-told", LimitSec, () => GuestSays() != "");
            _guestSaid = GuestSays();
        }

        protected override void EachFrame()
        {
            var strip = Versus ? null : SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (strip != null) strip.GetComponent<Collider2D>().enabled = false; // the boss must not come
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy != null && enemy.health != null) KeepAlive(enemy.health, _survive, true);
            bool plays = !order[1].EndsWith("-over", StringComparison.Ordinal);
            _alone = order[1] == "alone";
            if (isNew)
            {
                for (int slot = 0; slot < 2; slot++) _last[slot] = Wizard(slot).transform.position;
                if (plays) _home = Own.transform.position;
                if (order[1] == "followed")
                {
                    _putBefore = OwnActionPrediction.TimesPut;
                    _ledBefore = OwnActionPrediction.TimesLed;
                    _stood = 0f;
                }
                _lapsDone = 0;
                _lap = Lap();
                _from = plays ? now : -1f;
                if (!plays) Answer(order, Seen());
            }
            if (!plays) return;
            _recorded &= SyncRecorder.On;
            if (_lapsDone >= Laps)
            {
                _from = -1f;
                Answer(order, "played");
            }
            if (Time.unscaledDeltaTime > LongFrameSec) _stood += Time.unscaledDeltaTime;
            _watches = true;
        }

        // As it is drawn. Scenarios run before the news of the enemies is applied (Pump order 0 and 620): until then a copy is where the game's physics has pushed it in this
        // frame, which nobody sees. Measured there, enemies went 11 steps back, by 0.68 units, in a run whose recording has none of what was drawn (2026-12-29_15-29-02).
        private void Draws(Camera camera)
        {
            if (!_watches) return;
            _watches = false; // once a frame, however many cameras there are
            if (GameController.playerScripts != null && Wizard(0) != null && Wizard(Guest) != null) Watch();
        }

        private void Watch()
        {
            for (int slot = 0; slot < 2; slot++)
            {
                Vector2 at = Wizard(slot).transform.position;
                _way[slot] += Vector2.Distance(at, _last[slot]);
                _last[slot] = at;
                if (_alone) _meters[slot].Frame(at.x, at.y, Time.deltaTime, MotionMeter.Picture.Other);
            }
            string doing = Own.fsm.currentStateName;
            if (doing != _doing && Own.fsm.currentState is Player.SkillState skill)
            {
                if (skill.skillSlot == 1) _dashes++;
                if (skill.skillSlot == 0) _strikes++;
            }
            _doing = doing;
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
            {
                if (enemy == null) continue;
                Vector2 at = enemy.transform.position;
                string kind = enemy.GetType().Name;
                _ran.TryGetValue(kind, out float ran);
                if (_enemyAt.TryGetValue(enemy, out var before)) _ran[kind] = ran + Vector2.Distance(at, before);
                _enemyAt[enemy] = at;
                if (!_enemyMeters.TryGetValue(enemy, out var meter)) _enemyMeters[enemy] = meter = new MotionMeter();
                meter.Frame(at.x, at.y, Time.deltaTime, MotionMeter.Picture.Other);
            }
        }

        // Ways of both wizards, own dashes and strikes, ways of the enemies.
        private string Seen() => string.Join(" ", new[] { _way[0], _way[1], _dashes, _strikes, _recorded ? 1f : 0f }.Concat(Kinds.Select(Ran))
            .Concat(new[] { _meters[0].BackSteps, _meters[1].BackSteps, _meters[0].LongestBack, _meters[1].LongestBack, WizardCopies.Placed,
                OwnActionPrediction.TimesPut - _putBefore, OwnActionPrediction.TimesLed - _ledBefore, _stood,
                _enemyMeters.Values.Sum(m => m.BackSteps), _enemyMeters.Values.Select(m => m.LongestBack).DefaultIfEmpty(0f).Max() })
            .Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)).ToArray());

        private float Ran(string kind) => _ran.TryGetValue(kind, out float ran) ? ran : 0f;

        protected override void Judge(bool isHost)
        {
            Camera.onPreCull -= Draws;
            if (!isHost) return; // the host asks the guest
            float[] here = Read(Seen()), there = Read(_guestSaid);
            if (there.Length != here.Length)
            {
                Test.Fail("recorded", $"the guest's answer is '{_guestSaid}'");
                return;
            }
            int laps = Versus ? Laps : 2 * Laps;
            void Wizards(string who, float[] own, float[] other, int slot)
            {
                // Two dashes and two strikes a lap; with enemies about, some may be lost.
                Check("played-" + who, own[slot] > LeastWay * laps && own[2] >= laps && own[3] >= laps, $"{own[slot]:F0} units, {own[2]:F0} dashes, {own[3]:F0} strikes in {laps} laps");
                Check("shown-" + who, other[slot] > Same * own[slot], $"{other[slot]:F0} units on the other screen, {own[slot]:F0} on its own");
                int back = 5 + Kinds.Length + slot;
                Check("evenly-" + who, other[back] <= MostStepsBack && own[back] <= MostStepsBack, $"{other[back]:F0} steps back on the other screen, {own[back]:F0} on its own, "
                    + $"at most {other[back + 2]:F2} units (limit {MostStepsBack} steps)");
            }
            Wizards("host", here, there, 0);
            Wizards("guest", there, here, Guest);
            Check("recorded", here[4] > 0f && there[4] > 0f, "what was played is in the recordings (needs Diagnostics/SyncRecord=true)");
            Test.Note("copies-placed", $"{there[5 + Kinds.Length + 4]:F0} times on the guest's screen a copy that walked by itself was put on the host's place");
            if (Versus) return;
            int put = 5 + Kinds.Length + 5;
            Check("led-not-put", there[put] <= MostPut && there[put + 1] > 0f, $"with enemies about, the guest's own wizard jumped a unit or more {there[put]:F0} times (limit {MostPut}) and was led {there[put + 1]:F0} times; "
                + $"its game stood still for {there[put + 2]:F1} s in long frames");
            int enemies = put + 3;
            Check("evenly-enemies", there[enemies] <= here[enemies] + MostEnemyStepsBack, $"the enemies stepped back {there[enemies]:F0} times on the guest's screen, "
                + $"at most {there[enemies + 1]:F2} units, {here[enemies]:F0} times on the host's (limit {MostEnemyStepsBack} more)");
            string ran = string.Join(", ", Kinds.Select((kind, i) => $"{kind} {here[5 + i]:F0} units here, {there[5 + i]:F0} on the guest's screen").ToArray());
            Check("enemies-ran", Kinds.Select((kind, i) => Mathf.Min(here[5 + i], there[5 + i])).All(least => least > LeastRun), ran);
        }

        private static float[] Read(string said) =>
            said.Split(' ').Where(s => s.Length > 0).Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
