#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // lightning-rest, lightning-rest-versus (2 instances): lightning that came out otherwise on the two screens by a matter of a frame. Here the test makes that frame, every time.
    // Each is cast by the host's wizard and by the guest's, on both screens.
    //   fan-doubt-none-<caster>   a bolt of Thunder Fan's ball is over while the ball flies, and a corner lies beside the line between the two: the line is free on the guest only. The
    //                             host's sends no lightning back, so the guest's must not
    //   fan-doubt-sent-<caster>   the same with a line that is free on the host only: the guest's must send it too, and while its ball is still there
    //   fan-back-none-<caster>, fan-back-sent-<caster>   the same two with a bolt of the enhanced arcana, whose lightning goes back to the wizard
    //   strike-rows-<caster>      the five rows of Tele Strike's signature strike a few hundredths of a second apart, in one order on the host and the other way round on the guest: each row
    //                             must strike the same ones from the same sides
    //   dash-line-<caster>        a frame of 0.3 s in a Lightning Dash, on both screens: its line must not have grown to its full strength, as it does not in a smooth game
    // Without FanShots.BoltEnds (return at once): fan-doubt-none-* fail, "lightning on the guest only". Without FanShots.HostsBoltStreamed (return at once): fan-doubt-sent-* fail, "too late".
    // Without FanLightning.BoltEnds (return at once): fan-back-none-* fail, "lightning on the guest only". Without FanLightning.HostsBoltStreamed (return at once): fan-back-sent-* fail.
    // Without StrikeRows.Key (return part) or InReach.RowNow (return -1): strike-rows-* fail. Without DashLine.Grows (return at once): dash-line-* fail, "grew".
    [Scenario("lightning-rest")]
    [Scenario("lightning-rest-versus")]
    internal sealed class LightningRestProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Open = "open", Arm = "arm", Go = "go", Count = "count", Ready = "ready";
        private const string None = "fan-doubt-none", Sent = "fan-doubt-sent", BackNone = "fan-back-none", BackSent = "fan-back-sent", RowsOfStrikes = "strike-rows", Line = "dash-line";
        private const string Fan = "UseThunderFan", Strikes = "TeleStrike", Dash = "LightningDash";
        private const float LimitSec = 20f, NearEnough = 0.7f, KnightAway = 2.5f, OtherAway = 3f;
        private const float FlightSec = 4f, StrikesSec = 2f, DashSec = 1.5f;
        private const int StreamAt = 5;             // this bolt of the ball
        private const int StrikeRowCount = 5;       // of the signature
        private const float ApartSec = 0.015f;      // of the clocks of two rows
        private const int HitchMs = 300, FewestSteps = 4; // so many steps of the physics between the end of the dash and the next frame, or nothing is tested
        private const int DiceOfTheTest = 88888;

        private static readonly BoolVarStatMod _survive = new BoolVarStatMod("LightningRest", true, 0), _noFall = new BoolVarStatMod("LightningRest", true, 0), _strong = new BoolVarStatMod("LightningRest", true, 10);
        private static readonly AccessTools.FieldRef<ThunderFanBall, int> Shot = AccessTools.FieldRefAccess<ThunderFanBall, int>("shootIndex");
        private static readonly AccessTools.FieldRef<ThunderFanBall, ThunderFanProjectile> LastBolt = AccessTools.FieldRefAccess<ThunderFanBall, ThunderFanProjectile>("currentFP");
        private static readonly AccessTools.FieldRef<ThunderFanProjectile, LightningStream?> StreamOf = AccessTools.FieldRefAccess<ThunderFanProjectile, LightningStream?>("currentLS");
        private static readonly AccessTools.FieldRef<Player.TeleStrikeState, bool> HasStruck = AccessTools.FieldRefAccess<Player.TeleStrikeState, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<Player.BaseDashState, bool> DashIsOver = AccessTools.FieldRefAccess<Player.BaseDashState, bool>("finishedDashing");
        private static readonly AccessTools.FieldRef<Player.LightningDashState, ShockLine?> LineOf = AccessTools.FieldRefAccess<Player.LightningDashState, ShockLine?>("currentSL");
        private static readonly Type Row = AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars");
        private static readonly System.Reflection.FieldInfo Side = AccessTools.Field(Row, "animIndex"), Clock = AccessTools.Field(Row, "stopwatchID"),
            Rows = AccessTools.Field(typeof(Player.TeleStrikeState), "tshList");

        // Of the present step on this screen.
        private static string _how = "";
        private static ThunderFanBall? _ball;
        private static ThunderFanProjectile? _bolt;
        private static bool _ends, _ended;           // the bolt comes to its end right now, or has
        private static string _stream = "none";
        private static Player.TeleStrikeState? _strikes;
        private static readonly SortedDictionary<int, List<string>> _struck = new SortedDictionary<int, List<string>>(); // by row
        private static ShockLine? _line;
        private static Player.LightningDashState? _dash;
        private static int _steps, _grown;
        private float _countAt = -1f;

        public LightningRestProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            HarmonyMethod Own(string name, int priority = Priority.Normal) => new HarmonyMethod(typeof(LightningRestProof), name) { priority = priority };
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanBall), "FixedUpdate"), postfix: Own(nameof(EndsBolt), Priority.Last));
            // Around those of the mod.
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanProjectile), "ResetProjectile"), prefix: Own(nameof(BoltEnds), Priority.First), postfix: Own(nameof(BoltHasEnded), Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanProjectile), "FixedUpdate"), postfix: Own(nameof(EndsOwn), Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(FanShots), "StreamLate"), postfix: Own(nameof(StreamedLate)));
            h.Patch(AccessTools.Method(typeof(Entity), "HasLineOfSight"), postfix: Own(nameof(ACornerIsClose)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "SpawnNewTeleStrike"), prefix: Own(nameof(StrikesFrom), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockLine), "FixedUpdate"), prefix: Own(nameof(LineGrows), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(Attack), "ChangeAttackInfoLevel"), postfix: Own(nameof(HasGrown)));
        }

        // -- The bolt ----------------------------------------------------------------------------

        private static bool OfBall => _how == None || _how == Sent;
        private static bool GoesBack => _how == BackNone || _how == BackSent;
        private static bool InDoubt => OfBall || GoesBack;
        private static Transform? _wizard; // to whom its lightning goes back

        // A step after it was thrown.
        private static void EndsOwn(ThunderFanProjectile __instance)
        {
            if (!GoesBack || _ended || !ReferenceEquals(__instance, _bolt)) return;
            _ended = true;
            __instance.ResetProjectile();
        }

        // One step after it was shot: it has begun by then.
        private static void EndsBolt(ThunderFanBall __instance)
        {
            if (!OfBall || !ReferenceEquals(__instance, _ball)) return;
            if (!ReferenceEquals(_bolt, null))
            {
                if (_ended || _bolt == null) return;
                _ended = true;
                _bolt.ResetProjectile();
            }
            else if (Shot(__instance) == StreamAt) _bolt = LastBolt(__instance);
        }

        private static void BoltEnds(ThunderFanProjectile __instance) => _ends = InDoubt && ReferenceEquals(__instance, _bolt);

        private static void BoltHasEnded(ThunderFanProjectile __instance)
        {
            if (!_ends) return;
            _ends = false;
            Streamed(__instance);
        }

        private static void StreamedLate(ThunderFanProjectile __0) => Streamed(__0);

        private static void Streamed(ThunderFanProjectile bolt)
        {
            if (ReferenceEquals(bolt, _bolt) && _stream == "none" && !ReferenceEquals(StreamOf(bolt), null)) _stream = _ball != null || GoesBack ? "at once" : "too late";
        }

        // The line to the ball is free on one screen only, and a little further on it is free on both.
        private static void ACornerIsClose(Vector2 __1, ref bool __result)
        {
            var to = GoesBack ? _wizard : _ball != null ? _ball.transform : null;
            if (!_ends || to == null) return;
            Vector2 off = __1 - (Vector2)to.position;
            __result = off.magnitude < 0.01f ? NetManager.IsHost == (_how == Sent || _how == BackSent) : Vector2.Dot(off, GoesBack ? Vector2.right : _ball!.moveVector) > 0f;
        }

        // -- The strikes -------------------------------------------------------------------------

        // Whom, and from which side.
        private static void StrikesFrom(Player.TeleStrikeState __instance, object __0, Vector3 __1)
        {
            if (!ReferenceEquals(__instance, _strikes)) return;
            int row = ((IList)Rows.GetValue(__instance)).IndexOf(__0);
            if (!_struck.TryGetValue(row, out var all)) _struck[row] = all = new List<string>();
            var whom = GameController.enemies.Where(e => e != null).Select(e => e.GetComponent<Entity>()).Concat(GameController.playerScripts.Cast<Entity>())
                .Where(e => e != null && e.hurtBoxTransform != null).OrderBy(e => Vector2.Distance(e.hurtBoxTransform.position, __1)).First("somebody whom the strike is for");
            var id = whom.GetComponent<EnemyNetId>();
            all.Add((id != null ? "e" + id.Id : "w" + (whom as Player)?.playerID) + "/" + Side.GetValue(__0));
        }

        // As if its dash had just touched somebody. The state itself is never the wizard's, so nothing moves them: the test calls its Update (as in reach-edge).
        private static void BeginStrikes(Player.TeleStrikeState state)
        {
            _strikes = state;
            state.OnEnter();
            AccessTools.Field(typeof(Player.TeleStrikeState), "targetHit").SetValue(state, true);
            float beat = (float)AccessTools.Field(typeof(Player.TeleStrikeState), "hitInterval").GetValue(null);
            var make = AccessTools.FirstConstructor(Row, c => c.GetParameters().Length == 4);
            var rows = (IList)Rows.GetValue(state);
            rows.Clear();
            for (int i = 0; i < StrikeRowCount; i++)
            {
                var row = make.Invoke(new[] { (object)(Vector2)state.parent.transform.position, beat, AccessTools.Field(typeof(Player.TeleStrikeState), "hitCount").GetValue(state), beat });
                Side.SetValue(row, i % 4);
                ChaosStopwatch.AddToRemaingTime((int)Clock.GetValue(row), ApartSec * (NetManager.IsHost ? i : StrikeRowCount - 1 - i));
                rows.Add(row);
            }
        }

        private static void EndStrikes()
        {
            if (_strikes == null) return;
            var state = _strikes;
            _strikes = null;
            state.OnExit();
            SyncRecorder.CastEnded(state.parent.playerID);
            state.parent.fsm.ChangeState("Idle", true);
        }

        // -- The line of the dash ----------------------------------------------------------------

        private static void LineGrows(ShockLine __instance)
        {
            if (ReferenceEquals(__instance, _line) && _dash != null && ReferenceEquals(LineOf(_dash), _line) && DashIsOver(_dash)) _steps++;
        }

        private static void HasGrown(Attack __instance)
        {
            if (_line != null && ReferenceEquals(_line.attackBox, __instance)) _grown++;
        }

        // -- Both copies -------------------------------------------------------------------------

        private static void Cast(string how, int caster, Vector2 aim)
        {
            _how = how;
            _ball = null;
            _wizard = null;
            _bolt = null;
            _ends = _ended = false;
            _stream = "none";
            _struck.Clear();
            _line = null;
            _dash = null;
            _steps = _grown = 0;
            var wizard = Wizard(caster);
            var arcana = wizard.skillsDict[how == RowsOfStrikes ? Strikes : how == Line ? Dash : Fan];
            AccessTools.Field(typeof(Player.SkillState), "inputVector").SetValue(arcana, aim);
            AttackDice.Give(arcana, DiceOfTheTest);
            if (how == RowsOfStrikes)
            {
                SyncRecorder.StepApart("the rows of strikes come in another order");
                BeginStrikes((Player.TeleStrikeState)arcana);
            }
            else if (how == Line)
            {
                SyncRecorder.StepApart("a long frame in a dash");
                wizard.fsm.ChangeState(Dash, true);
                _dash = wizard.fsm.currentState as Player.LightningDashState;
                _line = _dash == null ? null : LineOf(_dash);
                LaneLink.Nap(HitchMs);
            }
            else if (GoesBack)
            {
                SyncRecorder.StepApart("a corner is beside the way of the lightning");
                bool before = arcana.IsEmpowered;
                if (!before) arcana.SetEmpowered(true, _strong);
                _wizard = wizard.attackOriginTrans;
                try
                {
                    AccessTools.Field(typeof(Player.UseThunderFan), "isFirstFan").SetValue(arcana, true);
                    AccessTools.DeclaredMethod(typeof(Player.UseThunderFan), "ThrowFan").Invoke(arcana, null);
                }
                finally { if (!before) arcana.SetEmpowered(false, _strong); }
                _bolt = (ThunderFanProjectile)AccessTools.Field(typeof(Player.UseThunderFan), "currentFP").GetValue(arcana);
            }
            else
            {
                SyncRecorder.StepApart("a corner is beside the way of the lightning");
                bool before = arcana.isUltimate;
                arcana.isUltimate = true;
                try { AccessTools.DeclaredMethod(arcana.GetType(), "ExecuteSkill").Invoke(arcana, null); }
                finally { arcana.isUltimate = before; }
                _ball = (ThunderFanBall)AccessTools.Field(typeof(Player.UseThunderFan), "currentTB").GetValue(arcana);
            }
        }

        private static string Seen() => _how == RowsOfStrikes ? string.Join(" ", _struck.Select(r => r.Key + ":" + string.Join(",", r.Value.ToArray())).ToArray())
            : _how == Line ? $"{(_line is null ? -1 : _steps)},{_grown}" : _stream;

        // -- Host --------------------------------------------------------------------------------

        private static readonly string[] Hows = { None, Sent, BackNone, BackSent, RowsOfStrikes, Line };
        private static string NameOfStep(string how, int caster) => $"{how}-{NameOf(caster)}";

        public override Func<IEnumerable<string>> StepNames => () => new[] { 0, Guest }.SelectMany(caster => Hows.Select(how => NameOfStep(how, caster)));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            else yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Order(Open);
            yield return Until("guest-is-here", LimitSec, () => GuestSays() == Ready);
            Vector2 middle = Wizard(0).transform.position;
            if (!Versus)
                foreach (var place in KnightPlaces)
                {
                    var knight = Enemy.Spawn("Knight", middle + KnightAway * place, Level.levelContainer, false, true, false, true, false);
                    knight.health.deathProof.AddMod(_survive);
                    yield return Wait(0.5f); // Enemy.Start sets the health
                    knight.fall.ignoreFall.AddMod(_noFall);
                    HarmlessEnemy.Make(knight);
                    _knights.Add(knight);
                    yield return Until("knight-has-a-number", 5f, () => knight.GetComponent<EnemyNetId>() != null);
                }
            _middle = middle;
            foreach (int caster in new[] { 0, Guest })
                foreach (string each in Hows)
                {
                    string how = each;
                    yield return Only(NameOfStep(how, caster), () => Step(how, caster, middle));
                }
        }

        private IEnumerator Step(string how, int caster, Vector2 middle)
        {
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest))); // a push would carry them on
            Vector2 its = middle, other = middle + OtherAway * Vector2.down, host = caster == 0 ? its : other, guest = caster == 0 ? other : its;
            HostPlaces.Put(Wizard(0), host);
            HostPlaces.Put(Wizard(Guest), guest);
            Order(Arm, Number(host.x), Number(host.y), Number(guest.x), Number(guest.y));
            yield return Until("guest-is-armed", LimitSec, () => GuestSays() == Ready && Stand(host, guest));
            if (_knights.Count > 0)
            {
                // The lightning of the steps before drove them off, in quick pictures 12 units and more, and the strikes found nobody (2026-12-31, 120 pictures a second).
                for (int i = 0; i < _knights.Count; i++) EnemyPlaces.Put(_knights[i], _middle + KnightAway * KnightPlaces[i]);
                Order(KnightsBack, Number(_middle.x), Number(_middle.y));
                yield return Within(LimitSec, () => GuestSays() == Ready);
            }
            Order(Go, how, caster.ToString(CultureInfo.InvariantCulture));
            yield return Wait(how == RowsOfStrikes ? StrikesSec : how == Line ? DashSec : FlightSec);
            string here = Seen();
            Order(Count, how);
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            string problem = how == None || how == BackNone ? here != "none" ? "the host's sent lightning, so nothing is tested" : there != "none" ? "lightning on the guest only" : ""
                : how == Sent || how == BackSent ? here != "at once" ? "the host's sent no lightning, so nothing is tested" : there == "too late" ? "too late on the guest" : there != here ? "no lightning on the guest" : ""
                : how == RowsOfStrikes ? _struck.Count < StrikeRowCount ? "not all rows struck, so nothing is tested" : here != there ? "the rows differ" : ""
                : OfTheLine(here, "host") + OfTheLine(there, "guest");
            string detail = $"host {here}; guest {there}{(how == Line ? " (steps after the dash, times grown)" : "")}";
            if (problem == "") Test.Pass(NameOfStep(how, caster), detail);
            else Test.Fail(NameOfStep(how, caster), $"{problem}: {detail}");
        }

        private static string OfTheLine(string says, string where)
        {
            var n = says.Split(',').Select(one => int.TryParse(one, out int value) ? value : -1).ToArray();
            return n.Length != 2 || n[0] < FewestSteps ? $"the {where}'s frame was too short, so nothing is tested; " : n[1] > 0 ? $"the line grew on the {where}; " : "";
        }

        private static string Number(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private const string KnightsBack = "knights-back";
        private const float KnightsWithin = KnightAway + 2f; // they may take a step meanwhile
        private static readonly Vector2[] KnightPlaces = { Vector2.right, Vector2.up };
        private readonly List<Enemy> _knights = new List<Enemy>(); // host
        private Vector2 _middle;

        private static bool KnightsStandBy(Vector2 middle)
        {
            int near = 0;
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy is Knight && Vector2.Distance(enemy.transform.position, middle) < KnightsWithin) near++;
            return near >= KnightPlaces.Length;
        }

        private static bool Stand(Vector2 host, Vector2 guest) => IsFree(Wizard(0)) && IsFree(Wizard(Guest))
            && Vector2.Distance(Wizard(0).transform.position, host) < NearEnough && Vector2.Distance(Wizard(Guest).transform.position, guest) < NearEnough;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            Wizard(0).health.invulnerable = Wizard(Guest).health.invulnerable = true;
            if (!Test.IsHostRole) KeepKnightsAlive(_survive, true);
            // Nobody walks through the door here, and the boss must not come.
            var strip = isNew && !Versus ? SceneThings.One<BossRoomEventHandler>() : null;
            if (strip != null) strip.GetComponent<Collider2D>().enabled = false;
            if (_strikes != null && !HasStruck(_strikes)) _strikes.Update();
            switch (order[1])
            {
                case Open:
                    Answer(order, Ready);
                    break;
                case Arm:
                    if (isNew) EndStrikes();
                    if (Stand(new Vector2(Number(order[2]), Number(order[3])), new Vector2(Number(order[4]), Number(order[5])))) Answer(order, Ready);
                    break;
                case KnightsBack:
                    if (KnightsStandBy(new Vector2(Number(order[2]), Number(order[3])))) Answer(order, Ready);
                    break;
                case Go:
                    if (isNew) Cast(order[2], int.Parse(order[3], CultureInfo.InvariantCulture), Vector2.right);
                    break;
                case Count:
                    if (isNew) _countAt = Time.time + 0.3f; // its cast began a moment later
                    if (Time.time < _countAt) break;
                    Answer(order, Seen());
                    break;
            }
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
