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
    // dead-bodies   in the wide room of the ice boss. The arena has no enemies: dead-bodies-versus plays the steps of the minions.
    // A knight dies on both screens, and a moment later something takes its body along on one of them only: another blow, or a wizard that runs through it. A second after the death the guest's lies where
    // the host's does. Phantom knights and others that hunted it run to the body.
    //   host-pushed    on the host: the guest's lay where it fell
    //   guest-pushed   on the guest: it lay two units further on than the host's (soak-coop-3p 2026-12-29_22-02-08, 1293.9 s: eight)
    //   minion-pushed  the guest's earth minion is killed and slides on, on the host: the guest's burst where it had died (target-gone 2026-12-30_22-56-17, 104.5 s: 2.8 units)
    //   minion-leaps   it dies in its leap and flies on, and the guest's copy was on its way to another place: each screen rolls that (rooms-earth-2 2026-12-30_00-09-10, 95.0 s: 6 units)
    // Without the fix (EnemyStateSync.BodyLiesAt "return;" at the top) all fail.
    [Scenario("dead-bodies")]
    [Scenario("dead-bodies-versus")]
    internal sealed class DeadBodiesProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", HostPushed = "host-pushed", GuestPushed = "guest-pushed", MinionPushed = "minion-pushed", MinionLeaps = "minion-leaps", Lies = "lies";
        private const int Times = 3;
        private const float PushAfterSec = 0.05f, PushSec = 0.25f, PushSpeed = 10f, LiesAfterSec = 1f, LimitSec = 10f, SettleSec = 0.5f;
        private const float SamePlace = 0.4f, LeastMoved = 1.2f, KnightAway = 4f;
        private const float LeapUnits = 4f, LeapSec = 0.5f, LeapsForSec = 0.15f, LeapHeight = 2f, GuestMakesItSec = 2f, MinionLivesSec = 60f;
        private const int MinionHealth = 1000;

        private BossRoomEventHandler? _room;
        private Entity? _body;
        private Vector2 _diedAt, _liesAt;
        private float _pushed;
        private float _diedSince = -1f;
        private bool _pushes, _leapsOtherwise;

        public DeadBodiesProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal)) { }

        public override Func<IEnumerable<string>> StepNames => () => Versus ? new[] { MinionPushed, MinionLeaps } : new[] { HostPushed, GuestPushed, MinionPushed, MinionLeaps };

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            if (!Versus)
            {
                yield return Only(HostPushed, () => Push(HostPushed));
                yield return Only(GuestPushed, () => Push(GuestPushed));
            }
            yield return Only(MinionPushed, () => Push(MinionPushed));
            yield return Only(MinionLeaps, () => Push(MinionLeaps));
        }

        private IEnumerator Push(string step)
        {
            string all = "";
            bool good = true, isMinion = step == MinionPushed || step == MinionLeaps;
            for (int i = 0; i < Times; i++)
            {
                Vector2 middle = Versus ? SpellSweepProof.OpenPlace((Wizard(0).transform.position + Wizard(Guest).transform.position) / 2f) : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
                if (!Versus)
                {
                    PlaceEverywhere(Wizard(0), middle + KnightAway * Vector2.down);
                    PlaceEverywhere(Wizard(Guest), middle + KnightAway * Vector2.down + 2f * Vector2.right);
                }
                Entity? knight;
                if (isMinion) knight = Summon(middle);
                else
                {
                    var enemy = Enemy.Spawn("Knight", middle, Level.levelContainer, false, true, false, true, false);
                    HarmlessEnemy.Make(enemy);
                    knight = enemy;
                }
                if (knight == null)
                {
                    Test.Fail(step, "nothing was tested: no minion came");
                    yield break;
                }
                yield return Within(LimitSec, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
                if (isMinion)
                {
                    knight.enabled = false; // it would go for somebody
                    knight.transform.position = middle;
                    knight.rigidbody2D.velocity = Vector2.zero;
                    yield return Wait(GuestMakesItSec); // the guest makes one that it lacks after a second (MinionPairs.CreateSec)
                }
                Order("watch", knight.GetComponent<EnemyNetId>().Id.ToString(), step);
                yield return Until("guest-has-it", LimitSec, () => GuestSays() != "");
                yield return Wait(SettleSec);
                if (step == MinionLeaps)
                {
                    Leap(knight, LeapUnits);
                    yield return Wait(LeapsForSec);
                }
                Watch(knight, step == HostPushed || step == MinionPushed);
                knight.enabled = true;
                knight.health.TakeDamage(new AttackInfo { skillID = "DeadBodiesTest", damage = 99999 });
                yield return Until("bodies-lie", LimitSec, () => LiesHere && GuestSays().StartsWith(Lies, StringComparison.Ordinal));
                string[] said = GuestSays().Split(' '); // its place, and how far this step pushed it there
                var there = new Vector2(Read(said[1]), Read(said[2]));
                float moved = step == GuestPushed ? Read(said[3]) : _pushed, apart = Vector2.Distance(_liesAt, there);
                all += $"pushed {Text(moved)} units along, {Text(apart)} apart; ";
                good &= moved >= LeastMoved && apart <= SamePlace;
                yield return Wait(SettleSec);
            }
            string limits = $"(at least {LeastMoved} along, at most {SamePlace} apart)";
            if (good) Test.Pass(step, all + limits);
            else Test.Fail(step, all + limits);
        }

        // The host alone: one of the guest's wizard, which the guest hears of and makes too.
        private static Entity? Summon(Vector2 at)
        {
            var arcana = Wizard(Guest).skillsDict.Values.OfType<Player.UseEarthMinion>().FirstOrDefault();
            if (arcana == null) return null;
            arcana.summonDuration = MinionLivesSec;
            arcana.summonHealth = MinionHealth;
            arcana.spawnLocation = at;
            return arcana.SummonMinion();
        }

        private static void Leap(Entity minion, float to)
        {
            var leap = minion.GetComponent<ThrownItem>();
            leap.throwHeight = LeapHeight;
            leap.baseFlightTime = LeapSec;
            leap.useCalculatedValues = false;
            leap.ThrowToTargetVector((Vector2)minion.transform.position + to * Vector2.right);
        }

        private void Watch(Entity body, bool pushes)
        {
            _body = body;
            _pushes = pushes;
            _diedSince = -1f;
            _pushed = 0f;
        }

        private bool LiesHere => _diedSince >= 0f && Time.time - _diedSince >= LiesAfterSec;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole) return;
            _leapsOtherwise = order[3] == MinionLeaps;
            if (isNew) Watch(EnemyStateSync.NetIdOf(int.Parse(order[2]))?.Entity!, order[3] == GuestPushed);
            if (_body == null && _diedSince < 0f) Watch(EnemyStateSync.NetIdOf(int.Parse(order[2]))?.Entity!, order[3] == GuestPushed);
            if (LiesHere) Answer(order, $"{Lies} {Text(_liesAt.x)} {Text(_liesAt.y)} {Text(_pushed)}");
            else if (_body != null) Answer(order, "watches");
        }

        // The place is kept: the game takes the body away some time.
        private void FollowTheBody()
        {
            if (_body == null || _body.fsm == null) return;
            if (_diedSince < 0f)
            {
                if (_body.fsm.currentStateName != "Dead")
                {
                    if (!_leapsOtherwise || LeapStrike.IsInTheAir(_body)) return;
                    Diagnostics.SyncRecorder.StepApart("only this screen's minion leaps the other way");
                    Leap(_body, -LeapUnits);
                    return;
                }
                _diedSince = Time.time;
                _diedAt = _body.transform.position;
            }
            _liesAt = _body.transform.position;
            float since = Time.time - _diedSince;
            _pushed = Mathf.Max(_pushed, Vector2.Distance(_liesAt, _diedAt));
            if (!_pushes || since < PushAfterSec || _body.rigidbody2D == null) return;
            if (since > PushAfterSec + PushSec) return;
            if (!Test.IsHostRole) Diagnostics.SyncRecorder.StepApart("only this screen's body is taken along");
            _body.rigidbody2D.velocity = PushSpeed * Vector2.right;
        }

        protected override void Judge(bool isHost) { } // all is said as it goes along

        protected override void EachFrame()
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            FollowTheBody();
        }

        private static string Text(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);
        private static float Read(string number) => float.Parse(number, CultureInfo.InvariantCulture);
    }
}
#endif
