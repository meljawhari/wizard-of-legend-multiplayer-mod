#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // knight-ice     in an empty boss room, co-op only (versus has no enemies): a frost knight swings at a wizard above it and calls up its ice shield for one to its left in the end of that swing
    //   left, right  the ice grows at the same hand on both screens, and the recordings say where it is seen. Mirrored pictures are those to the left, so "right" is the plain one beside it.
    // "left" proves nothing if the ice began at the same hand on both screens: then the guest's knight had turned before it.
    // Without the fix: HandEffects.Waits returns false at once. Then "left" fails: the recordings have it where it began.
    [Scenario("knight-ice")]
    internal sealed class KnightIceProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Kind = "FrostKnight", Ready = "ready", None = "-";
        private const float LimitSec = 20f, StateSec = 3f, SettleSec = 0.4f, Away = 4f, SamePlace = 0.5f, LateInTheSwing = 0.8f, GrownSec = 0.1f;
        private static readonly AccessTools.FieldRef<FrostKnight.FrostKnightIceShieldState, IceBarrier> Called = AccessTools.FieldRefAccess<FrostKnight.FrostKnightIceShieldState, IceBarrier>("currentIB");
        private static readonly AccessTools.FieldRef<IceBarrier, IcicleFormEffect> Growing = AccessTools.FieldRefAccess<IceBarrier, IcicleFormEffect>("icicleFormEffect");
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("KnightIce", true, 0);
        private FrostKnight? _knight;
        private int _count;
        private float _sinceSec, _countSec = -1f;
        private string _noted = "";
        private bool _said;
        private string _seen = None; // where it was written down, where it is seen, where it began: all from the knight's place

        public KnightIceProof(IScenarioHost test) : base(test, false) { }

        private static readonly string[] Sides = { "left", "right" };

        public override Func<IEnumerable<string>> StepNames => () => Sides;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            if (Test.Wants("left")) yield return EachTime(() => One("left", Vector2.left));
            if (Test.Wants("right")) yield return EachTime(() => One("right", Vector2.right));
            Order("rest");
        }

        private IEnumerator One(string name, Vector2 side)
        {
            Vector2 middle = SpellSweepProof.OpenPlace(SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position);
            var knight = (FrostKnight)Enemy.Spawn(Kind, middle, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(LimitSec, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null && !EnemyKept.Attacks(knight.fsm.currentState));
            EnemyKept.Still(knight, true);
            knight.movement.EndMovement();
            EnemyPlaces.Put(knight, middle);
            PutBoth(middle + Away * Vector2.up);
            yield return Wait(SettleSec);
            Order("arm", EnemyStateSync.IdOf(knight.fsm)!.Id.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => GuestSays() == Ready && HostSays(Ready));
            EnemyKept.Still(knight, false);
            knight.UpdateTargetInfo(-1f, false);
            yield return BeginAsInGame(knight, "Attack");
            bool up = knight.facingDirection == FacingDirection.Up;
            yield return Within(StateSec, () => LateIn(knight));
            bool inTheSwing = knight.fsm.currentState is Enemy.AttackState;
            PutBoth(middle + Away * side);
            knight.UpdateTargetInfo(-1f, false);
            yield return BeginAsInGame(knight, AttackMeetsProof.StateOf(knight, typeof(FrostKnight.FrostKnightIceShieldState)));
            yield return Within(StateSec, () => _seen != None);
            string here = _seen;
            Order("count");
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays(), wrong = !up || !inTheSwing ? "proves nothing: the knight was in no swing upwards" : Wrong(here, there, side.x < 0f);
            string what = $"ice written down, seen and begun, from the knight's place: host {here}, guest {there}";
            if (wrong == "") Test.Pass(name, what);
            else Test.Fail(name, $"{wrong}; {what}");
            knight.health.TakeDamage(new AttackInfo { skillID = "KnightIce", damage = 99999 });
            yield return Wait(SettleSec);
        }

        private void PutBoth(Vector2 at)
        {
            foreach (int slot in new[] { 0, Guest }) HostPlaces.Put(Wizard(slot), at + 0.5f * slot * Vector2.up);
        }

        private static bool LateIn(Enemy enemy)
        {
            var shows = enemy.anim.GetCurrentAnimatorStateInfo(0);
            return shows.IsName("AttackUp") && shows.normalizedTime >= LateInTheSwing;
        }

        private static string Wrong(string here, string there, bool turns)
        {
            if (here == None || there == None) return $"no ice on the {(here == None ? "host" : "guest")}";
            Vector2[] host = Read(here), guest = Read(there);
            if (Vector2.Distance(host[1], guest[1]) > SamePlace) return "the ice is seen at another hand on the guest";
            if (Vector2.Distance(host[0], host[1]) > SamePlace) return "the host's recording has it elsewhere than it is seen";
            if (Vector2.Distance(guest[0], guest[1]) > SamePlace) return "the guest's recording has it elsewhere than it is seen";
            return turns && Vector2.Distance(guest[2], host[2]) <= SamePlace ? "proves nothing: the guest's knight had not turned under it" : "";
        }

        private static Vector2[] Read(string said) => Array.ConvertAll(said.Split(' '), place =>
        {
            string[] xy = place.Split(',');
            return new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
        });

        private static string Written(Vector2 place) => string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", place.x, place.y);

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _knight = null;
                    _said = false;
                    _seen = None;
                    _sinceSec = 0f;
                    _noted = "";
                    _count = IceFormed;
                }
                if (_knight == null && EnemyStateSync.SnapshotIds().TryGetValue(int.Parse(order[2], CultureInfo.InvariantCulture), out var copy)) _knight = copy as FrostKnight;
                if (_knight == null) return;
                if (!_said) Answer(order, Ready);
                _said = true;
                Watch(_knight);
            }
            else if (order[1] == "count" && !Test.IsHostRole)
            {
                if (_knight != null) Watch(_knight); // it can be a moment behind the host
                if (isNew) _countSec = now;
                if (_countSec < 0f || _seen == None && now - _countSec < StateSec) return;
                Answer(order, _seen);
                _countSec = -1f;
            }
        }

        private static int IceFormed => SyncRecorder.IceFormed;

        // Where the ice is once the knight holds still with it. It goes with the hand in every picture, by the game's own code.
        private void Watch(FrostKnight knight)
        {
            if (_seen != None || IceFormed == _count || !(knight.fsm.currentState is FrostKnight.FrostKnightIceShieldState state)) return;
            // The knight can still walk on: where it stands belongs to the moment.
            if (_noted == "") _noted = Written(SyncRecorder.IceBegan - (Vector2)knight.transform.position) + ";" + Written(SyncRecorder.IceWritten - (Vector2)knight.transform.position);
            _sinceSec += Time.deltaTime;
            var barrier = Called(state);
            if (_sinceSec < GrownSec || barrier == null || Growing(barrier) == null) return;
            Vector2 from = knight.transform.position;
            string[] noted = _noted.Split(';');
            _seen = noted[1] + " " + Written((Vector2)Growing(barrier).transform.position - from) + " " + noted[0];
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
