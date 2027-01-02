#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // own-kicks       attacks that let something off where the body stands and move that body off at once (OwnKicks.cs). The guest's copy winds up 0.12 s longer, as in slow motion or
    //                 after a long picture, so that the host's has been moved off before.
    //   tornado-*     the air boss's Tornado Dash touches somebody: OwnKicksTornado.cs
    //   dash-ends-<enemy>-<attack>   what the fire boss lets off as a dash of his ends, burst and flares, comes from where the host's stood. If the copy's body was not elsewhere by
    //                 then, the step proves nothing. Without BossAimPlaces.BurstFromHosts and EndOfDash (nothing added on a guest) both fail ("began elsewhere").
    //   stands-<enemy>-<attack>   the copy lets each part off from where the host's did. If the copy never stayed behind the host's body, the step proves nothing.
    //   The fire boss dashes three times there: no touch counts, for that ends the attack. All three are judged, starts and ends.
    //   touched-FireBoss-<attack>   he touches somebody at the end of his first dash, and that ends the attack: no other dash begins on either screen, and the copy never goes back on its way. If the
    //                 copy was not elsewhere as that dash ended, the step proves nothing. Without OwnKicks.Dropped (Nothing in its place) it leaps back by about a unit.
    //   turns-<enemy>-<attack>   he turns away for his dash and back again, and the copy that is late does so as well.
    //   turns-at-the-word-<enemy>-<attack>   the same if the copy sets off in the very frame in which it hears that the host's has turned back. Without the fix (PictureSides.Facing takes the word in
    //                 only after it has judged the copy's turn): "the copy did not turn for its dash", 0.00 s. By chance the plain step met that in one run of three (15-44-32).
    //   trail-<enemy>-<attack>   each piece of the fire that he lays as he dashes comes up where the host's did. If the copy's body never was elsewhere then, the step proves nothing. Without the fix
    //                 (WaveWays.PutWhereTheHostsCameUp: null at once): the first ones lie 3 to 4 units further on
    //   Without the fix: let StrikeHold.Stays return false at once, and all of them fail ("began elsewhere").
    // Not the wind rogue's blast dash: it has no wind-up, so a copy cannot be behind in it (17-11-39, "proves nothing"). Half a unit is less than half of a body, in an attack that goes on at 20 units a
    // second and more; and whom it hits the host says.
    // The comparison hears of each copy that winds up longer (WindUpSlowed) and leaves out what follows from it: LateWindUps in tools/SyncCompare.
    // Elsewhere: the thunder rogue in attack-meets (-late-host), water, lightning and wind minion in helpers (late-shot-*).
    [Scenario("own-kicks")]
    internal sealed partial class OwnKicksProof : SweepSession, IAutoTestScenario
    {
        private const string Empty = "IceBossLevel", None = "-", Ready = "ready", Stayed = "stayed";
        private const float LimitSec = 20f, StateSec = 8f, SettleSec = 0.4f, IntroSec = 40f, LateSec = 0.12f, LongestSec = 0.6f, WordSec = 0.25f, SamePlace = 0.5f, Away = 5f, OnePlace = 0.01f, LeastTurnedSec = 0.07f;

        private sealed class Row
        {
            internal string Enemy = "", Room = Empty, Clock = "windupStopwatchID"; // the clock that ends the wind-up of its first part
            internal Type State = typeof(object);
            internal bool Ends; // it lets something off as its dash ends too
            internal int Parts; // so many begin in every lap, as no touch counts. 0: it is not said
            internal bool Touched; // a touch ends it after the first part
            internal string Name => $"{(Touched ? "touched" : "stands")}-{Enemy}-{State.Name}";
            internal bool Turns; // it turns away for its dash and back again
            internal bool AtTheWord; // the copy sets off as it hears that the host's has turned back; only that turn is judged
            internal string TurnName => $"turns-{(AtTheWord ? "at-the-word-" : "")}{Enemy}-{State.Name}";
            internal string[] Names => AtTheWord ? new[] { TurnName } : Turns ? new[] { Name, EndName, TurnName, TrailName } : Ends ? new[] { Name, EndName, TrailName } : new[] { Name };
            internal string TrailName => $"trail-{Enemy}-{State.Name}"; // the attacks that end with something are those that lay fire
            internal string EndName => $"dash-ends-{Enemy}-{State.Name}";
        }

        private const char EndsFrom = '_';
        private FacingDirection _looked; // as the attack began
        private float _turnedSec;
        private bool _heardAway, _setOff; // guest, for a row AtTheWord: the host's has turned away; the copy has set off

        private static readonly Row[] Rows =
        {
            new Row { Enemy = "OrbChargeFamiliar", State = typeof(OrbChargeFamiliar.OrbChargeAttackState), Clock = "chargeStopwatch" },
            new Row { Enemy = "SpikeSpider", State = typeof(Enemy.LungeState) },
            new Row { Enemy = "Rogue", State = typeof(Rogue.RogueLungeState) },
            new Row { Enemy = "SuperKnight", State = typeof(SuperKnight.SuperKnightLungeState) },
            new Row { Enemy = "FrostRogue", State = typeof(FrostRogue.FrostRogueIceBombState) },
            new Row { Enemy = "FrostRogue", State = typeof(FrostRogue.FrostRogueIceDecoyState) },
            new Row { Enemy = "EarthRogue", State = typeof(EarthRogue.EarthRogueEarthDashState) },
            new Row { Enemy = "FlameRogue", State = typeof(FlameRogue.FlameRogueFlameRushState) },
            new Row { Enemy = "FrostKnight", State = typeof(FrostKnight.FrostKnightIceBashState) },
            new Row { Enemy = "ThunderKnight", State = typeof(ThunderKnight.ThunderKnightThunderChargeState) },
            new Row { Enemy = "WindKnight", State = typeof(WindKnight.WindKnightWindLungeState) },
            new Row { Enemy = "FireBoss", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFireComboState), Clock = "comboStopwatchID" },
            new Row { Enemy = "FireBoss", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFireDashState), Ends = true, Parts = 3 },
            new Row { Enemy = "FireBoss", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFireDashState), Touched = true },
            new Row { Enemy = "FireBoss", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFlareFadeState), Ends = true, Turns = true },
            new Row { Enemy = "FireBoss", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFlareFadeState), Turns = true, AtTheWord = true },
            new Row { Enemy = "FireBoss", Room = "FireBossLevel", State = typeof(FireBoss.FireBossDragonLineState) },
            new Row { Enemy = "AirBoss", Room = "AirBossLevel", State = typeof(AirBoss.AirBossAirRailState), Clock = "lockStopwatch" },
            new Row { Enemy = "FinalBoss", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossSuperEraserState) },
            new Row { Enemy = "FinalBoss", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossAirAttackState) },
        };

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("OwnKicks", true, 0), _noSkills = new BoolVarStatMod("OwnKicks", true, 0);

        // Both screens, for the attack of this step.
        private Enemy? _enemy;
        private Row? _row;
        private IState? _attack;
        private bool _said, _over, _isLater;
        private int _next;       // the part that was to come, a frame ago
        private Vector2 _was;    // where the body was then
        private bool _stayed;    // guest: the host's body had been moved off before the copy let off
        private readonly List<Vector2> _places = new List<Vector2>();
        private readonly List<Vector2> _ends = new List<Vector2>(); // where the end of each dash let something off
        private readonly List<Vector2> _trail = new List<Vector2>(); // where each piece came up
        private bool _trailAside; // guest: the copy's own body was elsewhere then
        private bool _aside;     // guest: the copy's own body was elsewhere then
        private Vector2 _from;   // where the attack began
        private float _furthest, _back; // after the first dash: how far it has come from there, and by how much it went back at most
        private static bool _noTouch;

        public OwnKicksProof(IScenarioHost test) : base(test, false)
        {
            BossAimPlaces.DashEnds = DashEnds;
            _noTouch = false;
            if (!test.IsHostRole) Pump.Add(619, "own turn", SetOffAtTheWord);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossFireDashState), "OnTargetHit"), prefix: new HarmonyMethod(typeof(OwnKicksProof), nameof(TouchCounts)));
            _trails = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Wave), "ActivateWave"), postfix: new HarmonyMethod(typeof(OwnKicksProof), nameof(LaysPiece)) { priority = Priority.Last });
        }

        private static bool TouchCounts() => !_noTouch;

        private static readonly AccessTools.FieldRef<Wave, Vector2> CameUp = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static OwnKicksProof? _trails;

        private static void LaysPiece(Wave __instance)
        {
            if (!(_trails is OwnKicksProof one) || one._attack == null || one._over || !(WaveWays.LaidBy(__instance) is Enemy body) || !ReferenceEquals(body, one._enemy)) return;
            one._trail.Add(CameUp(__instance));
            one._trailAside |= Vector2.Distance(CameUp(__instance), body.transform.position) > SamePlace;
        }

        // The five flares of one dash, and the puff of fire with them, come from one place.
        private void DashEnds(Vector2 at, float aside)
        {
            if (_attack == null || _over) return;
            _aside |= aside > SamePlace;
            if (_ends.Count == 0 || Vector2.Distance(_ends[_ends.Count - 1], at) > OnePlace) _ends.Add(at);
        }

        public override Func<IEnumerable<string>> StepNames => () => Rows.SelectMany(row => row.Names).Concat(Tornadoes);

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            foreach (var one in Rows)
            {
                var row = one;
                if (!row.Names.Any(Test.Wants)) continue;
                if (_room != row.Room) yield return Enter(row.Room);
                yield return EachTime(() => One(row));
            }
            foreach (string one in Tornadoes)
            {
                string name = one;
                if (!Test.Wants(name)) continue;
                if (_room != TornadoRoom) yield return Enter(TornadoRoom);
                yield return EachTime(() => Touches(name));
            }
            Order("rest");
        }

        private string _room = "";

        private IEnumerator Enter(string room)
        {
            yield return Load(room);
            _room = room;
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            if (room == Empty) yield break;
            // Beside the middle: something round stands there. The game calls the guest's wizard in.
            HostPlaces.PutQuietly(Wizard(0), (Vector2)SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            yield return Within(IntroSec, () => AttackMeetsProof.FightingBoss() != null);
        }

        private IEnumerator One(Row row)
        {
            bool isBoss = row.Room != Empty;
            Enemy enemy;
            var ways = default(HarmlessEnemy.Ways);
            Vector2 middle;
            if (isBoss)
            {
                var boss = AttackMeetsProof.FightingBoss();
                if (boss == null) { Test.Fail(row.Name, "no boss fights in " + row.Room); yield break; }
                enemy = boss;
                middle = boss.stageCenter;
                enemy.health.CurrentHealthValue = (int)enemy.health.healthStat.ModifiedValue;
            }
            else
            {
                middle = SpellSweepProof.OpenPlace(SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position);
                enemy = Enemy.Spawn(row.Enemy, middle, Level.levelContainer, false, true, false, true, false);
                Enemy.PreventSkills(enemy.GetType(), _noSkills, true);
                ways = HarmlessEnemy.Make(enemy);
            }
            yield return Within(LimitSec, () => EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null && !EnemyKept.Attacks(enemy.fsm.currentState)
                // Kept still as he gets ready he never comes to the flourish in the middle of it, and his copy does (17-11-39, 47.3 s).
                && !(enemy.fsm.currentState is Boss.BossReadyState));
            if (EnemyKept.Still(enemy, true)) enemy.movement.EndMovement(); // else it slides on
            EnemyPlaces.Put(enemy, middle);
            foreach (int slot in new[] { 0, Guest })
            {
                Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                PlaceEverywhere(Wizard(slot), middle + Away * Vector2.right + slot * Vector2.up);
            }
            yield return Wait(SettleSec);
            _enemy = enemy;
            Order("arm", Array.IndexOf(Rows, row).ToString(CultureInfo.InvariantCulture), EnemyStateSync.IdOf(enemy.fsm)!.Id.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => GuestSays() == Ready && HostSays(Ready));
            EnemyKept.Still(enemy, false);
            if (!isBoss)
            {
                HarmlessEnemy.Restore(enemy, ways);
                Enemy.PreventSkills(enemy.GetType(), _noSkills, false);
            }
            enemy.UpdateTargetInfo(-1f, false);
            yield return BeginAsInGame(enemy, AttackMeetsProof.StateOf(enemy, row.State));
            yield return Within(StateSec, () => _over);
            yield return Wait(SettleSec);
            var here = _places.ToList();
            var hereEnds = _ends.ToList();
            var hereTrail = _trail.ToList();
            float turned = _turnedSec;
            Order("count");
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] both = GuestSays().Split(EndsFrom);
            string said = both[0];
            if (row.Touched)
            {
                JudgeTouched(row, here, hereEnds, both);
                yield break;
            }
            if (row.AtTheWord)
            {
                JudgeTurn(row, turned, both);
                yield break;
            }
            string wrong = Wrong(here, said);
            if (wrong == "" && row.Parts > 0 && here.Count != row.Parts) wrong = $"{here.Count} parts, not {row.Parts}";
            string what = $"where it let off: host {Written(here)}, guest {said} (last: whether it stayed while the host's was moved off)";
            if (wrong == "") Test.Pass(row.Name, what);
            else Test.Fail(row.Name, $"{wrong}; {what}");
            if (row.Ends)
            {
                string ends = both.Length > 1 ? both[1] : None, wrongEnds = Wrong(hereEnds, ends);
                string whatEnds = $"where the ends of its dashes let off: host {Written(hereEnds)}, guest {ends} (last: whether the copy's own body was elsewhere)";
                if (wrongEnds == "") Test.Pass(row.EndName, whatEnds);
                else Test.Fail(row.EndName, $"{wrongEnds}; {whatEnds}");
                string trail = both.Length > 4 ? both[4] : None, wrongTrail = Wrong(hereTrail, trail);
                string whatTrail = $"where each piece of its trail came up: host {Written(hereTrail)}, guest {trail} (last: whether the copy's own body was elsewhere)";
                if (wrongTrail == "") Test.Pass(row.TrailName, whatTrail);
                else Test.Fail(row.TrailName, $"{wrongTrail}; {whatTrail}");
            }
            if (row.Turns) JudgeTurn(row, turned, both);
            if (isBoss) yield break;
            if (enemy != null) enemy.health.TakeDamage(new AttackInfo { skillID = "OwnKicks", damage = 99999 });
            yield return Wait(SettleSec);
        }

        private void JudgeTurn(Row row, float turned, string[] both)
        {
            // His copy sets off 0.12 s later, as the host's has turned back already. It dashed with its back to the front (12-49-46, 71.9 s).
            bool known = float.TryParse(both.Length > 3 ? both[3] : "?", NumberStyles.Float, CultureInfo.InvariantCulture, out float there);
            string wrongTurn = turned < LeastTurnedSec ? "proves nothing: the host's did not turn for its dash" : !known ? row.AtTheWord ? "proves nothing: the copy never heard that the host's had turned back" : "the guest did not say how long its copy was turned"
                : there < LeastTurnedSec ? "the copy did not turn for its dash" : "";
            string whatTurn = $"turned away for {turned:F2} s on the host, {(both.Length > 3 ? both[3] : "?")} s on the guest";
            if (wrongTurn == "") Test.Pass(row.TurnName, whatTurn);
            else Test.Fail(row.TurnName, $"{wrongTurn}; {whatTurn}");
        }

        private void JudgeTouched(Row row, List<Vector2> here, List<Vector2> hereEnds, string[] both)
        {
            string ends = both.Length > 1 ? both[1] : None, back = both.Length > 2 ? both[2] : "?";
            bool known = float.TryParse(back, NumberStyles.Float, CultureInfo.InvariantCulture, out float far);
            string wrong = here.Count != 1 || hereEnds.Count != 1 ? $"proves nothing: {here.Count} dashes began on the host and {hereEnds.Count} ended"
                : both[0].Split(' ').Count(p => p.Contains(',')) != 1 ? "the guest saw another number of dashes"
                : !known ? "the guest did not say how far it went back"
                : far > SamePlace ? "the copy went back on its way"
                : !ends.EndsWith(Stayed) ? "proves nothing: the copy was not elsewhere as the dash ended" : "";
            string what = $"dashes began at {Written(here)} on the host, {both[0]} on the guest, and ended at {Written(hereEnds)} and {ends}; the copy went back by {back} at most";
            if (wrong == "") Test.Pass(row.Name, what);
            else Test.Fail(row.Name, $"{wrong}; {what}");
        }

        private static string Wrong(List<Vector2> here, string said)
        {
            string[] parts = said.Split(' ');
            var there = parts.Take(parts.Length - 1).Where(p => p != None).Select(Read).ToList();
            if (here.Count == 0) return "it let nothing off on the host";
            if (there.Count != here.Count) return $"{here.Count} parts on the host, {there.Count} on the guest";
            int far = Enumerable.Range(0, here.Count).Count(i => Vector2.Distance(here[i], there[i]) > SamePlace);
            if (far > 0) return $"{far} of {here.Count} began elsewhere";
            return parts[parts.Length - 1] != Stayed ? "proves nothing: the copy was not behind" : "";
        }

        private static Vector2 Read(string text)
        {
            string[] xy = text.Split(',');
            return new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
        }

        private static string Written(List<Vector2> places) => places.Count == 0 ? None
            : string.Join(" ", places.Select(p => string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", p.x, p.y)).ToArray());

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (order[1] == TornadoArms || order[1] == TornadoCounts) ObeyTornado(order, isNew);
            else if (order[1] == "arm")
            {
                if (isNew)
                {
                    _row = Rows[int.Parse(order[2], CultureInfo.InvariantCulture)];
                    _noTouch = _row.Parts > 0;
                    _furthest = _back = _turnedSec = 0f;
                    if (!Test.IsHostRole) _enemy = null;
                    _attack = null;
                    _said = _over = _isLater = _stayed = _aside = _heardAway = _setOff = false;
                    _next = OwnKicks.Nothing;
                    _places.Clear();
                    _ends.Clear();
                    _trail.Clear();
                    _trailAside = false;
                }
                if (!Test.IsHostRole && _enemy == null && EnemyStateSync.SnapshotIds().TryGetValue(int.Parse(order[3], CultureInfo.InvariantCulture), out var copy)) _enemy = copy;
                if (_enemy == null) return;
                if (!_said) Answer(order, Ready);
                _said = true;
                Watch();
            }
            else if (order[1] == "count" && isNew && !Test.IsHostRole)
                Answer(order, Written(_places) + " " + (_stayed ? Stayed : None) + EndsFrom + Written(_ends) + " " + (_aside ? Stayed : None) + EndsFrom + _back.ToString("F2", CultureInfo.InvariantCulture)
                    + EndsFrom + (_row != null && _row.AtTheWord && !_setOff ? None : _turnedSec.ToString("F2", CultureInfo.InvariantCulture))
                    + EndsFrom + Written(_trail) + " " + (_trailAside ? Stayed : None));
        }

        // Every frame, after the game's own part of it. What let off did so before its body was moved in this frame: so the place of the frame before counts, on both screens.
        private void Watch()
        {
            if (_over || _enemy == null || _enemy.fsm == null) return;
            var state = _enemy.fsm.currentState;
            Vector2 at = _enemy.transform.position;
            if (_attack == null)
            {
                if (state == null || state.GetType() != _row!.State) return;
                _attack = state;
                _next = OwnKicks.Nothing;
                _from = at;
                _looked = _enemy.facingDirection;
            }
            else if (_enemy.facingDirection != _looked) _turnedSec += Time.deltaTime;
            if (_row!.Touched && _ends.Count > 0)
            {
                float way = Vector2.Distance(at, _from);
                _furthest = Mathf.Max(_furthest, way);
                _back = Mathf.Max(_back, _furthest - way);
            }
            _stayed |= !Test.IsHostRole && EnemyStateSync.IdOf(_enemy.fsm) is EnemyNetId id && id.Strike.Holds;
            int next = ReferenceEquals(state, _attack) ? OwnKicks.NextOf(_enemy) : OwnKicks.Nothing;
            if (_next >= 0 && next != _next && next != OwnKicks.Dropped && ReferenceEquals(state, _attack)) _places.Add(_was);
            if (next >= 0 && !_isLater && !Test.IsHostRole) MakeLater(state!);
            _next = next;
            _was = at;
            _over = !ReferenceEquals(state, _attack);
        }

        // Guest: after the messages have been read, before the copies are driven (620). The game's own step of the attack, at the moment that a frame of any length can bring about.
        private void SetOffAtTheWord()
        {
            if (_row == null || !_row.AtTheWord || _setOff || _over || _enemy == null || _attack == null || !_isLater || !ReferenceEquals(_enemy.fsm.currentState, _attack)) return;
            if (!(EnemyStateSync.ToldFacing(_enemy) is FacingDirection told)) return;
            _heardAway |= told != _looked;
            if (!_heardAway || told != _looked || !(EnemyStateSync.IdOf(_enemy.fsm) is EnemyNetId copy)) return;
            _setOff = true;
            ChaosStopwatch.Stop(ClockOf(_attack));
            Diagnostics.SyncRecorder.StepApart("the copy sets off as it hears that the host's has turned back");
            EnemyStateSync.RunState(copy, fixedStep: false, justBegun: true);
        }

        private int ClockOf(IState state)
        {
            object clock = AccessTools.Field(state.GetType(), _row!.Clock).GetValue(state);
            return clock is ChaosQuickStopwatch quick ? quick.ID : (int)clock;
        }

        private void MakeLater(IState state)
        {
            _isLater = true;
            if (EnemyStateSync.IdOf(_enemy!.fsm) is EnemyNetId copy) Diagnostics.SyncRecorder.WindUpSlowed(copy.Id, _row!.AtTheWord ? WordSec : LateSec);
            if (!ChaosStopwatch.entries.TryGetValue(ClockOf(state), out var windup)) return;
            windup.endTime += _row!.AtTheWord ? LongestSec : LateSec;
            Diagnostics.SyncRecorder.StepApart("the enemy winds up longer here");
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
