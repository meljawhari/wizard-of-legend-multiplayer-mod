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
    // reach-edge (2 instances, co-op): Vine Pull Dash, the signature of Ice Wave, Grasping Earth and Tele Strike take whoever is in reach, and an arrow of the signature goes on to them. One knight stands there, and one screen does not see it as the
    // arcana looks, as at the edge of the reach. The guest casts a moment ahead, as it does with its own wizard, so the host's word finds the cast there already.
    //   guest-more-<arcana>-<caster>   the host finds nobody: what the guest has made for the knight goes out, or is what the game makes for nobody. Of Tele Strike the host's third look
    //                                  finds nobody: the guest's shows no third and fourth strike
    //   guest-less-<arcana>-<caster>   the guest finds nobody: it shows what the host has. Its Tele Strike does not end, but waits for the word
    //   guest-far-TeleStrike-<caster>  the guest finds nobody near either, and its cast is over at once: the host's strikes come late
    //   guest-rows-TeleStrike-<caster> the same with two rows of strikes, as the signature has five, both due in the same picture: the guest's cast is over with it. All rows look from the
    //                                  wizard, so the host's first row takes one knight here and its second another one. All strikes come late, and the line of each begins where
    //                                  the one before it in its own row ended, which a player sees and hears. "16389>16390 left": from there to there, and the side that it ends at.
    //                                  With one row for all in InReach.SetStrike (row = 0) these fail: the lines go to and fro
    // The arrows are the friend's: there the guest casts a moment behind, and the word is here before its arrow looks.
    //   guest-late-ShootArrow-<caster> the guest casts ahead, and its arrow, which found nobody, breaks already as the word comes: it flies on
    //                 Without ReboundSync.ArrowGoesOn for one that breaks, or InReach.HasEndedHere (false), these four fail alone.
    // Without the fix, InReach.Show with "return;" at the top: all but *-ShootArrow-* fail. Those fail without ReboundSync.ArrowIsOver (more) and ArrowGoesOn (less). With MayFindNobody without the three kinds: guest-more-* fail. With ReachWords.WaitsForWord "false":
    // guest-less-TeleStrike-* fail.
    // reach-edge-versus   guest-rows-TeleStrike for both casters: both rows take the opponent, and the first strike of each row begins at the caster. And guest-late-ShootArrow, cast by the guest, in the arena: the host's wizard stands where the knight does, and the guest does not see them as its arrow
    //                 looks. The others have the same way through the same code.
    [Scenario("reach-edge")]
    [Scenario("reach-edge-versus")]
    internal sealed class ReachEdgeProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Arm = "arm", Go = "go", Ready = "ready", More = "guest-more", Less = "guest-less", Far = "guest-far", Late = "guest-late", Rows = "guest-rows";
        private const string Vines = "VinePullDash", Waves = "SummonIceWave", Strikes = "TeleStrike", Rocks = "UseGraspingEarth", Arrows = "ShootArrow";
        // Versus: from so far below the middle of the open ground the arrow, which looks 6 units further up, stays within its 3 units. The opponent stands beside its way.
        private const float LowerDown = 2.9f;
        private static readonly Vector2 OpponentAway = new Vector2(2f, 2f);
        private const float Aside = 0.5f; // it is shot straight up: so far beside that line it has gone on to somebody
        private const float LimitSec = 20f, StepSec = 10f, NearEnough = 0.7f, KnightAway = 2.5f, OtherAway = 2f;
        private const float RowsAway = 4f;     // guest-rows: apart, so that each knight is struck by its own row alone
        private const float BehindSec = 0.1f;  // the host's cast
        private const float ArrowLooksSec = 0.15f, RockReach = 5f, ArrowReach = 8f;
        private const float LookSec = 1.2f;    // four strikes take 0.5 s, and a wait for the word comes on top
        private const float GoneSec = 3f;      // until the waves are over
        private const int StrikesSeen = 2;     // of the host's in guest-more
        // And the number of the order: a shot is known by its dice for 10 s after its end. With the same ones in each step the host's word went to the arrow of the step
        // before, and 40 of 42 arrows of the guest did as they liked (2026-12-29_22-49-04).
        private const int DiceOfTheTest = 77777;

        private static readonly BoolVarStatMod _survive = new BoolVarStatMod("ReachEdge", true, 0), _noFall = new BoolVarStatMod("ReachEdge", true, 0);
        private static readonly AccessTools.FieldRef<VinePull, Transform?> VineHolds = AccessTools.FieldRefAccess<VinePull, Transform?>("targetTrans");
        private static readonly AccessTools.FieldRef<VinePull, bool> VineIsOut = AccessTools.FieldRefAccess<VinePull, bool>("initialized");
        private static readonly AccessTools.FieldRef<Wave, Transform?> WaveHunts = AccessTools.FieldRefAccess<Wave, Transform?>("targetTrans");
        private static readonly AccessTools.FieldRef<Player.SummonIceWaveState, IceWaveBase> NewWave = AccessTools.FieldRefAccess<Player.SummonIceWaveState, IceWaveBase>("currentIW");
        private static readonly AccessTools.FieldRef<Player.TeleStrikeState, bool> HasStruck = AccessTools.FieldRefAccess<Player.TeleStrikeState, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<Player.UseGraspingEarth, GraspingEarthWave> NewRock = AccessTools.FieldRefAccess<Player.UseGraspingEarth, GraspingEarthWave>("currentWave");
        private static readonly AccessTools.FieldRef<Player.UseGraspingEarth, float> Radius = AccessTools.FieldRefAccess<Player.UseGraspingEarth, float>("calcRadius");
        private static readonly AccessTools.FieldRef<Player.ShootArrowState, Arrow> NewArrow = AccessTools.FieldRefAccess<Player.ShootArrowState, Arrow>("currentAS");
        private static readonly AccessTools.FieldRef<Arrow, bool> Breaks = AccessTools.FieldRefAccess<Arrow, bool>("waitingForReset");

        // Of the present cast on this screen.
        private static Player.SkillState? _arcana;
        private static readonly List<Component> _made = new List<Component>();
        private static string _kind = "", _first = "", _after = "";
        private static bool _blind;            // this screen does not see the knight
        private static bool _far;              // nor whether somebody stands near the edge
        private static int _notSeen, _struck, _takenBack;
        private static bool _strikes;          // the test moves the state on
        private static Arrow? _arrow;
        private static bool _wentOn;          // by a word, or as it looked
        private static bool _aside;           // and that could be seen: it left its line
        private static float _arrowsLine;
        private float _arrowLooksAt = -1f;
        private float _castAt = -1f, _lookAt = -1f;
        private string _seen = "";

        public ReachEdgeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            HarmonyMethod Own(string name, int priority = Priority.Normal) => new HarmonyMethod(typeof(ReachEdgeProof), name) { priority = priority };
            var h = F4Patches.Harmony;
            // Before AttackDice ranks them.
            h.Patch(AccessTools.Method(typeof(Entity), "GetAllTargetsInRange"), postfix: Own(nameof(SeesNobody), Priority.First));
            h.Patch(AccessTools.Method(typeof(Entity), "GetClosestTarget", new[] { typeof(List<GameObject>), typeof(Vector3), typeof(float), typeof(bool), typeof(List<GameObject>), typeof(GameObject), typeof(bool), typeof(int) }),
                postfix: Own(nameof(FindsNobody), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(ReboundSync), "ArrowGoesOn"), postfix: Own(nameof(ArrowWentOn)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseGraspingEarth), "CreateGraspingWave"), postfix: Own(nameof(RockMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VinePull), "Initialize"), postfix: Own(nameof(VineMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonIceWaveState), "SetUltVars"), postfix: Own(nameof(WaveMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "SpawnNewTeleStrike"), postfix: Own(nameof(StrikeMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "SpawnNewTeleStrike"), postfix: Own(nameof(StrikeGoes)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LateMeets), "LateStrike"), prefix: Own(nameof(StrikeIsLate)));
            h.Patch(AccessTools.Method(typeof(Entity), "GetAllTargetsInRange"), postfix: Own(nameof(EachRowTakesItsOwn), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(LateShots), "TakeBack", new[] { typeof(int), typeof(Component), typeof(string), typeof(string), typeof(float) }), prefix: Own(nameof(TakenBack)));
            h.Patch(AccessTools.DeclaredMethod(typeof(InReach), "Show"), postfix: Own(nameof(WordShown)));
        }

        // Only the question of the arcana itself; whether somebody stands near the edge is asked with a longer reach.
        // Not ==: 9 + 1.2 as the game's computer adds it is not the 10.2 that the compiler wrote, and the guest's cast waited for the word instead of being over.
        private static bool IsReach(float asked, float reach) => Mathf.Abs(asked - reach) < 0.01f;

        private static void SeesNobody(float __2, List<GameObject> __result)
        {
            if (!_blind || !IsReach(__2, ReachOf(_kind)) && !(_far && IsReach(__2, ReachOf(_kind) + ArcherRange.Doubt)) || __result.Count == 0) return;
            _notSeen++;
            __result.Clear();
        }

        private static void FindsNobody(float __2, ref TargetInfo? __result)
        {
            if (!_blind || _kind != Arrows || !IsReach(__2, ArrowReach) || __result == null) return;
            _notSeen++;
            __result = null;
        }

        private static void ArrowWentOn(Arrow __0)
        {
            if (ReferenceEquals(__0, _arrow) && !Breaks(__0)) _wentOn = true;
        }

        private static void RockMade(Player.UseGraspingEarth __instance, Entity? __0)
        {
            if (_kind == Rocks && ReferenceEquals(__instance, _arcana) && __0 != null) _made.Add(NewRock(__instance));
        }

        private static float ReachOf(string kind) => kind == Rocks ? RockReach : kind == Vines ? 4.25f : kind == Waves ? 12f : 9f;

        private static void VineMade(VinePull __instance)
        {
            if (_kind == Vines && !_made.Contains(__instance)) _made.Add(__instance);
        }

        private static void WaveMade(Player.SummonIceWaveState __instance)
        {
            if (_kind == Waves && ReferenceEquals(__instance, _arcana)) _made.Add(NewWave(__instance));
        }

        private static void StrikeMade(Player.TeleStrikeState __instance)
        {
            if (!ReferenceEquals(__instance, _arcana)) return;
            _struck++;
            if (NetManager.IsHost && _seesOnly == _struck) _blind = true;
        }

        private static int _cameLate; // guest: strikes after its cast was over

        private static void StrikeIsLate(Player.TeleStrikeState __0)
        {
            if (ReferenceEquals(__0, _arcana)) _cameLate++;
        }

        // guest-rows: from whom to whom each strike goes, and on the host whom each row takes. Whom a line comes from is told by the place where a line ended before:
        // the knights are thrown and walk, and the nearest one to it was soon the other (2026-12-30_07-28-29, 0 of 3 with the same lines on both screens).
        private static readonly List<string> _lines = new List<string>();
        private static readonly Enemy?[] _ofRow = new Enemy?[2];
        private static bool _inRows;
        private static readonly Type RowType = AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars");
        private static readonly System.Reflection.FieldInfo LineFrom = AccessTools.Field(RowType, "lastPos"), LineTo = AccessTools.Field(RowType, "nextPos"), Side = AccessTools.Field(RowType, "animIndex");
        private static readonly List<KeyValuePair<Vector2, string>> _ends = new List<KeyValuePair<Vector2, string>>();
        private static Vector2 _castFrom;

        private static void EachRowTakesItsOwn(float __2, List<GameObject> __result)
        {
            if (!_inRows || !NetManager.IsHost || !IsReach(__2, ReachOf(Strikes)) || _arcana == null) return;
            int row = InReach.RowNow(_arcana);
            if (row >= 0 && row < _ofRow.Length && _ofRow[row] is Enemy one && one != null) __result.RemoveAll(other => other != one.gameObject);
        }

        private static void StrikeGoes(Player.TeleStrikeState __instance, object __0, Vector3 __1)
        {
            if (!_inRows || !ReferenceEquals(__instance, _arcana)) return;
            Vector2 from = (Vector2)LineFrom.GetValue(__0), to = (Vector2)LineTo.GetValue(__0), aside = to - (Vector2)__1;
            string whom = Whose(__1), whence = Vector2.Distance(from, _castFrom) < SamePlace ? "caster" : "nowhere";
            foreach (var end in _ends)
                if (Vector2.Distance(end.Key, from) < SamePlace) whence = end.Value;
            _ends.Add(new KeyValuePair<Vector2, string>(to, whom));
            _lines.Add($"{whence}>{whom}-{(Mathf.Abs(aside.x) > Mathf.Abs(aside.y) ? aside.x < 0f ? "left" : "right" : aside.y < 0f ? "below" : "above")}");
        }

        private const float SamePlace = 0.05f;

        // Whom a strike goes to: the other wizard in versus, or the number of the knight, by the place that it is aimed at.
        private static string Whose(Vector2 place)
        {
            var caster = _arcana!.parent;
            string whose = "nobody";
            float nearest = float.MaxValue;
            // In versus wizards are taken too, and co-op's other one is nobody's target.
            foreach (var one in GameController.pvpOn ? GameController.enemies.Concat(new[] { Wizard(0).gameObject, Wizard(Guest).gameObject }) : GameController.enemies)
            {
                if (one == null || one == caster.gameObject) continue;
                var its = one.GetComponentInParent<Entity>();
                float off = Vector2.Distance(its != null && its.hurtBoxTransform != null ? its.hurtBoxTransform.position : one.transform.position, place);
                if (off >= nearest) continue;
                nearest = off;
                var id = one.GetComponentInParent<EnemyNetId>();
                whose = id != null ? id.Id.ToString(CultureInfo.InvariantCulture) : "opponent";
            }
            return whose;
        }

        private static int _seesOnly; // host: so many strikes, 0: all

        private static void TakenBack(string __3)
        {
            if (_strikes && __3 == Strikes) _takenBack++;
        }

        private static void WordShown()
        {
            if (_first != "" && _kind != Strikes && _kind != Arrows) _after = Text();
        }

        // Whom each vine or wave that is there goes for, "-" for nobody.
        private static string Text()
        {
            if (_kind == Arrows) return _aside ? "went-on" : "ended";
            if (_inRows) return _lines.Count == 0 ? "none" : string.Join(",", _lines.ToArray()) + (_takenBack > 0 ? $",{_takenBack}-taken-back" : "");
            if (_kind == Strikes) return (_struck - _takenBack).ToString(CultureInfo.InvariantCulture);
            var all = new List<string>();
            foreach (var one in _made)
            {
                if (one == null || !one.gameObject.activeInHierarchy || one is VinePull pooled && !VineIsOut(pooled)) continue;
                var at = one is VinePull vine ? VineHolds(vine) : one is GraspingEarthWave rock ? rock.targetEntity.transform : WaveHunts((Wave)one);
                var id = at != null ? at.GetComponentInParent<EnemyNetId>() : null;
                all.Add(id != null ? id.Id.ToString(CultureInfo.InvariantCulture) : "-");
            }
            return all.Count == 0 ? "none" : string.Join(",", all.ToArray());
        }

        private void Cast(int order, string how, string kind, int caster, Vector2 aim)
        {
            var wizard = Wizard(caster);
            _arcana = wizard.skillsDict[kind];
            _kind = kind;
            _made.Clear();
            _struck = _takenBack = _notSeen = _cameLate = 0;
            _strikes = kind == Strikes;
            _arrow = null;
            _wentOn = _aside = false;
            bool blind = Test.IsHostRole == (how == More);
            if (blind) SyncRecorder.StepApart("this screen does not see the knight as the arcana looks for whoever is in reach");
            _seesOnly = blind && kind == Strikes && how == More ? StrikesSeen : 0;
            _blind = blind && _seesOnly == 0;
            _far = how == Far || how == Rows;
            _inRows = how == Rows;
            _lines.Clear();
            _ends.Clear();
            bool before = _arcana.isUltimate;
            _arcana.isUltimate = kind == Waves || kind == Arrows;
            AccessTools.Field(typeof(Player.SkillState), "inputVector").SetValue(_arcana, aim);
            AttackDice.Give(_arcana, DiceOfTheTest + order);
            try
            {
                if (_arcana is Player.UseGraspingEarth earth) Radius(earth) = RockReach;
                if (_arcana is Player.ShootArrowState shoots)
                {
                    AccessTools.DeclaredMethod(shoots.GetType(), "FireChainProjectile").Invoke(shoots, null);
                    _arrow = NewArrow(shoots);
                    _arrowsLine = _arrow.transform.position.x;
                    _arrowLooksAt = Time.time + ArrowLooksSec;
                }
                else if (kind == Waves || kind == Rocks) AccessTools.DeclaredMethod(_arcana.GetType(), "ExecuteSkill").Invoke(_arcana, null);
                else if (kind == Vines)
                {
                    // Over at once: only whom it takes is asked for, and the dash would move the wizard.
                    _arcana.OnEnter();
                    _arcana.OnExit();
                    SyncRecorder.CastEnded(caster);
                    wizard.fsm.ChangeState("Idle", true);
                }
                else BeginStrikes((Player.TeleStrikeState)_arcana, how == Rows ? _ofRow.Length : 1);
            }
            finally { _arcana.isUltimate = before; }
            if (kind != Strikes && kind != Arrows) _blind = false;
            _first = Text();
        }

        // As if its dash had just touched somebody. The state itself is never the wizard's, so nothing moves them: the test calls its Update.
        private static void BeginStrikes(Player.TeleStrikeState state, int count)
        {
            state.OnEnter();
            AccessTools.Field(typeof(Player.TeleStrikeState), "targetHit").SetValue(state, true);
            var type = AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars");
            float beat = (float)AccessTools.Field(typeof(Player.TeleStrikeState), "hitInterval").GetValue(null);
            object NewRow() => AccessTools.FirstConstructor(type, c => c.GetParameters().Length == 4).Invoke(new[]
                { (object)(Vector2)state.parent.transform.position, beat, AccessTools.Field(typeof(Player.TeleStrikeState), "hitCount").GetValue(state), beat });
            var rows = (IList)AccessTools.Field(typeof(Player.TeleStrikeState), "tshList").GetValue(state);
            rows.Clear();
            _castFrom = state.parent.transform.position;
            for (int i = 0; i < count; i++)
            {
                rows.Add(NewRow()); // begun in one picture, they are due in one
                Side.SetValue(rows[i], i); // the dice of a real cast roll it alike on every screen
            }
        }

        private static void EndStrikes()
        {
            if (!_strikes || _arcana == null) return;
            _strikes = _blind = _inRows = false;
            _arcana.OnExit();
            SyncRecorder.CastEnded(_arcana.parent.playerID);
            _arcana.parent.fsm.ChangeState("Idle", true);
        }

        // -- Host --------------------------------------------------------------------------------

        private static readonly string[] Kinds = { Vines, Waves, Rocks, Strikes, Arrows }, Hows = { More, Less };
        private static string NameOfStep(string how, string kind, int caster) => $"{how}-{kind}-{NameOf(caster)}";

        private static IEnumerable<string> HowsOf(string kind) => kind == Strikes ? Hows.Concat(new[] { Far, Rows }) : kind == Arrows ? Hows.Concat(new[] { Late }) : Hows;

        public override Func<IEnumerable<string>> StepNames => () => Versus ? new[] { NameOfStep(Late, Arrows, Guest), NameOfStep(Rows, Strikes, 0), NameOfStep(Rows, Strikes, Guest) } : new[] { 0, Guest }.SelectMany(caster => Kinds.SelectMany(kind => HowsOf(kind).Select(how => NameOfStep(how, kind, caster))));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Bell();
                Vector2 low = SpellSweepProof.OpenPlace(0.5f * (Vector2)(Wizard(0).transform.position + Wizard(Guest).transform.position)) + LowerDown * Vector2.down;
                string only = NameOfStep(Late, Arrows, Guest);
                if (Test.Wants(NameOfStep(Late, Arrows, Guest)))
                    for (int time = 0; time < Test.Times; time++)
                        yield return UntilMet(only, attempt => Step(attempt, only, Late, Arrows, Guest, low, null, NoKnight));
                foreach (int caster in new[] { 0, Guest })
                    yield return InRows(caster, low, null, NoKnight);
                yield break;
            }
            yield return Load(Scene);
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = Wizard(0).transform.position;
            var knight = Enemy.Spawn("Knight", middle + KnightAway * Vector2.right, Level.levelContainer, false, true, false, true, false);
            knight.health.deathProof.AddMod(_survive);
            yield return Wait(0.5f); // Enemy.Start sets the health
            knight.fall.ignoreFall.AddMod(_noFall);
            HarmlessEnemy.Make(knight);
            yield return Until("knight-has-a-number", 5f, () => knight.GetComponent<EnemyNetId>() != null);
            string id = knight.GetComponent<EnemyNetId>().Id.ToString(CultureInfo.InvariantCulture);
            foreach (int caster in new[] { 0, Guest })
                foreach (string kind in Kinds)
                    foreach (string how in HowsOf(kind))
                    {
                        string name = NameOfStep(how, kind, caster);
                        if (how == Rows || !Test.Wants(NameOfStep(how, kind, caster))) continue; // Rows: at the end, with one knight more
                        for (int time = 0; time < Test.Times; time++)
                            yield return UntilMet(name, attempt => Step(attempt, name, how, kind, caster, middle, knight, id));
                    }
            if (!new[] { 0, Guest }.Any(caster => Test.Wants(NameOfStep(Rows, Strikes, caster)))) yield break;
            var second = Enemy.Spawn("Knight", middle + RowsAway * Vector2.up, Level.levelContainer, false, true, false, true, false);
            second.health.deathProof.AddMod(_survive);
            yield return Wait(0.5f);
            second.fall.ignoreFall.AddMod(_noFall);
            HarmlessEnemy.Make(second);
            yield return Until("second-knight-has-a-number", 5f, () => second.GetComponent<EnemyNetId>() != null);
            _ofRow[0] = knight;
            _ofRow[1] = second;
            foreach (int caster in new[] { 0, Guest })
                yield return InRows(caster, middle, knight, second.GetComponent<EnemyNetId>().Id.ToString(CultureInfo.InvariantCulture));
        }

        // id: of the second knight, or none in versus.
        private IEnumerator InRows(int caster, Vector2 middle, Enemy? knight, string id)
        {
            string name = NameOfStep(Rows, Strikes, caster);
            if (!Test.Wants(NameOfStep(Rows, Strikes, caster))) yield break;
            for (int time = 0; time < Test.Times; time++)
                yield return UntilMet(name, attempt => Step(attempt, name, Rows, Strikes, caster, middle, knight, id));
        }

        private IEnumerator Step(Attempt attempt, string name, string how, string kind, int caster, Vector2 middle, Enemy? knight, string id)
        {
            Vector2 its = middle, other = middle + (knight == null ? OpponentAway : OtherAway * Vector2.down), host = caster == 0 ? its : other, guest = caster == 0 ? other : its;
            HostPlaces.Put(Wizard(0), host);
            HostPlaces.Put(Wizard(Guest), guest);
            Vector2 stand = middle + (how == Rows ? RowsAway : KnightAway) * Vector2.right;
            if (knight != null) EnemyPlaces.Put(knight, stand);
            if (how == Rows && _ofRow[1] is Enemy second && second != null) EnemyPlaces.Put(second, middle + RowsAway * Vector2.up);
            // It walks after the wizard, and was in the way of the arrow 14 ms after the shot. An arrow that has struck it looks for somebody else
            // (2026-12-29_20-52-00, 102.2 s, both arrows of guest-less).
            bool still = kind == Arrows && knight != null && EnemyKept.Still(knight, true);
            if (still) knight!.movement.rigidbody2D.velocity = Vector2.zero;
            Order(Arm, Number(host.x), Number(host.y), Number(guest.x), Number(guest.y), id);
            yield return Until("armed", LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            yield return Wait(0.3f); // the guest has the knight's place
            float off = knight == null ? Vector2.Distance(Wizard(0).transform.position, other) : Vector2.Distance(knight.transform.position, stand);
            Order(Go, how, kind, caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(StepSec, () => _seen != "" && GuestSays() != "");
            if (still) EnemyKept.Still(knight!, false);
            // What it made at first, what is there after the host's word, and how often the test kept the knight from its sight.
            string[] here = _seen.Split(' '), there = GuestSays().Split(' ');
            string detail = $"host {_seen}; guest {GuestSays()} (at first, in the end, looks that did not see the knight, strikes that came after the cast was over)";
            string problem = here.Length != 4 || there.Length != 4 ? "a screen did not answer"
                // The word can be here before the guest's arrow looks: then it has gone on without looking.
                : (how == More ? here : there)[2] == "0" && !(how == Less && kind == Arrows && there[1] == "went-on") ? "every look saw the knight, so nothing is tested"
                : (how == Far || how == Rows) && there[3] == "0" ? "the guest's cast was not over before the host's struck, so nothing is tested"
                : kind == Arrows && here[1] != (how == More ? "ended" : "went-on") ? "the host's arrow did not do its part, so nothing is tested"
                : how == Less && kind != Strikes && kind != Arrows && !here[1].Contains(id) ? "the host's took nobody, so nothing is tested"
                : how == Rows && !(here[1].Split(',').Length > _ofRow.Length && here[1].Split(',').Count(line => line.StartsWith("caster>", StringComparison.Ordinal)) == _ofRow.Length) ? "the host's two rows did not both strike more than once, so nothing is tested"
                : how != More && kind == Strikes && here[1] == "0" ? "the host's struck nobody, so nothing is tested"
                : how == More && kind != Strikes && kind != Arrows && !there[0].Contains(id) ? "the guest's took nobody at first, so nothing is tested"
                : how == More && kind == Strikes && here[1] != StrikesSeen.ToString(CultureInfo.InvariantCulture) ? "the host's did not end in the middle, so nothing is tested"
                : here[1] != there[1] ? "the screens differ" : "";
            if (kind == Arrows && problem != "") detail += $", the target stood {off.ToString("F1", CultureInfo.InvariantCulture)} units from its place as they shot";
            // Only what tested nothing is played again. A difference between the screens is red at once.
            if (problem.EndsWith("nothing is tested", StringComparison.Ordinal) && attempt.Again($"{problem}: {detail}")) { }
            else if (problem == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{problem}: {detail}");
            if (kind == Waves || kind == Rocks) yield return Wait(GoneSec);
        }

        private const string NoKnight = "-"; // versus
        private static string Number(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        // -- Both copies -------------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            Wizard(0).health.invulnerable = Wizard(Guest).health.invulnerable = true;
            if (!Test.IsHostRole) KeepKnightsAlive(_survive, true);
            // Nobody walks through the door here, and the boss must not come.
            var strip = isNew ? SceneThings.One<BossRoomEventHandler>() : null;
            if (strip != null) strip.GetComponent<Collider2D>().enabled = false;
            if (order[1] == Arm)
            {
                if (isNew)
                {
                    EndStrikes();
                    _seen = _first = _after = _kind = "";
                    _castAt = _lookAt = _arrowLooksAt = -1f;
                }
                bool stands = Stands(0, order[2], order[3]) && Stands(Guest, order[4], order[5]) && (order[6] == NoKnight || EnemyStateSync.EntityOf(int.Parse(order[6], CultureInfo.InvariantCulture)) != null);
                if (!stands) return;
                // A dash that is not ready is only a step, and looks for nobody.
                foreach (var wizard in new[] { Wizard(0), Wizard(Guest) })
                    if (IsFree(wizard)) wizard.cooldownManager.ResetCooldowns();
                Answer(order, Ready);
                return;
            }
            if (isNew) _castAt = Time.time + (Test.IsHostRole != (order[3] == Arrows && order[2] != Late) ? BehindSec : 0f);
            if (_castAt >= 0f && Time.time >= _castAt)
            {
                _castAt = -1f;
                _lookAt = Time.time + LookSec;
                Cast(int.Parse(order[0], CultureInfo.InvariantCulture), order[2], order[3], int.Parse(order[4], CultureInfo.InvariantCulture), order[3] == Arrows ? Vector2.up : Vector2.right); // an arrow passes the knight
            }
            else if (_strikes && _arcana is Player.TeleStrikeState state && !HasStruck(state)) state.Update();
            if (_arrow != null && _arrow.gameObject.activeInHierarchy && Mathf.Abs(_arrow.transform.position.x - _arrowsLine) > Aside) _aside = true;
            if (_arrowLooksAt >= 0f && Time.time >= _arrowLooksAt)
            {
                // The end of its flight, for each screen at the same age. One that the word has sent on already flies.
                _arrowLooksAt = -1f;
                if (_arrow != null && !_wentOn)
                {
                    _arrow.ResetProjectile();
                    _wentOn = _arrow.nextTargetInfo != null && !Breaks(_arrow);
                }
                _blind = false;
            }
            if (_lookAt < 0f || Time.time < _lookAt || _seen != "") return;
            _seen = $"{(_kind == Strikes ? _struck.ToString(CultureInfo.InvariantCulture) : _first)} {(_kind == Strikes || _kind == Arrows ? Text() : _after != "" ? _after : _first)} {_notSeen} {_cameLate}";
            EndStrikes();
            Answer(order, _seen);
        }

        private static bool Stands(int slot, string x, string y) =>
            IsFree(Wizard(slot)) && Vector2.Distance(Wizard(slot).transform.position, new Vector2(Number(x), Number(y))) < NearEnough;

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
