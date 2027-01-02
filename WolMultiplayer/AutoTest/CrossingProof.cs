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
    // crossing   in an empty boss room; meant for a slow connection (-Chaos wan-200) and for the usual one. There are no enemies in versus.
    //   The guest's wizard runs to and fro across the way of attacks that fly or run straight on. The host decides the hit, and tells the
    //   aim (OtherTargets.cs): the ways are the same, but the wizard is not at the same place of its own way.
    //   <enemy>-<attack>   writes down by which angle the ways differ, and how far apart they are where the wizard ran. That fails nothing. It fails if
    //                      - the attack hit the wizard on the host and passed beside it on its own screen, or was never there, or
    //                      - it went through the wizard on its own screen and passed beside it on the host, or
    //                      - it neither hit in any try nor came as far as the wizard's way on the host: such a line would say nothing.
    //   hits               the host's enemies hit at all; else the lines above say nothing
    // The limit. The guest sees an attack later than the host and its own wizard earlier: by the time between the attack's beginning on both screens, which
    // is measured in every try, half a round trip, and two frames for the way of the input. So an attack counts as beside only if it met no place at
    // which the wizard was within that time (Try, "window"). What is left between two frames cannot be known: two steps of the wizard, one for the frame
    // and one for the frame in which a turn arrives, and one step of the attack (Line.Step), as a shot can go out in the frame in which it touches. Whatever is further away was beside.
    // The place is the middle of the arena: the wizards start in the hall before it, which is too narrow. The strip between them, which brings the boss,
    // is switched off. The enemy is held at its place until its attack begins, and uses no attack of its own choice: one that has walked up to the
    // wizard has no way left to measure.
    // Only a blow of the attack itself counts, not a burn that goes on: in 2026-12-27_22-45-43 the tick of a burn before the blow counted as the blow
    // on the guest's screen, and nothing after it was looked at. And the wall of the try before must be gone: it switches its shapes off and
    // on, so that for a moment none of them can touch.
    // The wall of fire does not fly at anybody. It comes up to both sides of the knight, so the knight stands beside the wizard's way.
    // Not in a unit test: only the game knows the shapes. ShapeGap.cs, which compares them, has one.
    //
    // To see it fail: OtherTargets.cs, SameAim, at its end on a guest: turn __result by 30 degrees and set __instance.targetVector to it.
    [Scenario("crossing")]
    internal sealed class CrossingProof : SweepSession, IAutoTestScenario
    {
        protected override string OwnTries => "each try notes what did not appear, and a case with none shown fails";

        private const string Room = "IceBossLevel", When = "when", How = "how", Ready = "ready", None = "none", Hits = "hits";
        private const int Tries = 3, Corners = 12;
        private const float LimitSec = 20f, AwakeSec = 1f, StateSec = 5f, FlightSec = 1.2f, PauseSec = 0.5f;
        private const float EnemyFrom = 5f, HostFrom = 4f, Reach = 1.5f, RunRoom = 3f;
        private const float SlashFrom = 4f; // the slash of the wind knight flies 5.4
        private const float WallFrom = 1f;
        private const float CameTo = 1f;    // so far before the wizard's way an attack has reached it: their half widths
        private const float OldSec = 4f;    // a wall of fire stands for 3 s
        private const float WayFrom = 1f;           // shorter ways say nothing about a direction
        private const float LongestLateSec = 0.25f; // a copy's state begins no later than this and a message apart (EnemyStateSync.MaxLate)
        private const float InputSec = 2f / 60f;
        private const float RunSec = 0.5f;          // the wizard's steps are measured from so long before the attack: it was put on its place before

        private static readonly string[][] Attacks =
        {
            new[] { "SkeletonMage", "NeutralMageAttack" }, new[] { "FlameMage", "FlameMageFireArc" }, new[] { "FrostMage", "FrostMageIceShard" },
            new[] { "WindMage", "WindMageMultiShot" }, new[] { "EarthMage", "EarthMageShootRock" }, new[] { "Archer", "Attack" },
            new[] { "EarthArcher", "EarthArcherVineWave" }, new[] { "FlameKnight", "FlameKnightCombustionWave" }, new[] { "FlameKnight", "FlameKnightFireWall" },
            new[] { "WindKnight", "WindKnightWindSlash" }, new[] { "WindLancer", "WindLancerWindLance" }, new[] { "FrostLancer", "FrostLancerIceLance" },
            new[] { "WindRogue", "WindRogueWindShuriken" },
        };

        private struct Sample
        {
            public float T;
            public Vector2 At;
            public Vector2[]? Shape; // null: it cannot touch anybody now
        }

        private sealed class Piece
        {
            public Attack It = null!;
            public string Skill = "";
            public readonly List<Sample> Seen = new List<Sample>();
        }

        private sealed class Line
        {
            public Vector2 Start, Way;
            public float Near, Step;
            public bool Touched;
        }

        private static readonly List<Piece> _pieces = new List<Piece>(); // of the enemy's attack on this screen
        private static bool _watches;
        private static long _firstAt; // UTC in ms: all games run on one computer
        private readonly List<Sample> _wizard = new List<Sample>(); // the guest's, on this screen
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Crossing", true, 0);
        private readonly HashSet<string> _told = new HashSet<string>();
        private static readonly BoolVarStatMod _noSkills = new BoolVarStatMod("CrossingNoSkills", true, 0);
        private static readonly HashSet<Type> _held = new HashSet<Type>(); // kinds of enemies that choose no skill
        private Vector2 _home, _up, _side;
        private static readonly List<KeyValuePair<float, string>> _blows = new List<KeyValuePair<float, string>>(); // that the guest's wizard took on this screen: when, and by which attack
        private float _blowAt = -1f; // when the attack hit the wizard on this screen, -1: not in this try
        private int _sign = 1, _hits;
        private bool _runs;

        public CrossingProof(IScenarioHost test) : base(test, false)
        {
            _watches = false;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.SetAttackInfo), new[] { typeof(string), typeof(string), typeof(int), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(CrossingProof), nameof(Begins)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), nameof(Health.TakeDamage)),
                prefix: new HarmonyMethod(typeof(CrossingProof), nameof(BeforeBlow)), postfix: new HarmonyMethod(typeof(CrossingProof), nameof(Hurts)));
            if (!test.IsHostRole) InputCapture.SetScriptedProvider(Poll);
        }

        private static void Begins(Attack __instance, string __0, string __1)
        {
            if (!_watches || __0 == Wizard(0).skillCategory || _pieces.Any(p => ReferenceEquals(p.It, __instance))) return;
            if (_pieces.Count == 0) _firstAt = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            _pieces.Add(new Piece { It = __instance, Skill = __1 });
        }

        private static int LifeOf(Health health) => health.CurrentHealthValue + health.CurrentShieldValue;

        private static void BeforeBlow(Health __instance, out int __state) => __state = LifeOf(__instance);

        // On the guest only the hits that the host tells. What TakeDamage returns is no answer: it is true only for a blow that kills. The test asked for it
        // and counted none of the 39 blows of 2026-12-28_15-19-42, whose recording has them all.
        private static void Hurts(Health __instance, AttackInfo givenAttackInfo, int __state)
        {
            if (!_watches || givenAttackInfo == null || Wizard(Guest) == null || !ReferenceEquals(__instance, Wizard(Guest).health)) return;
            if (NetManager.IsHost ? LifeOf(__instance) < __state : WizardHitSync.IsTheHosts(givenAttackInfo))
                _blows.Add(new KeyValuePair<float, string>(Time.unscaledTime, givenAttackInfo.skillID));
        }

        // Asked when all is over: on the guest the blow can be there before the attack that dealt it.
        private static float BlowAt()
        {
            foreach (var blow in _blows)
                if (_pieces.Any(p => p.Skill == blow.Value)) return blow.Key;
            return -1f;
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            if (!_runs || Own == null) return state;
            Vector2 off = (Vector2)Own.transform.position - _home;
            float across = Vector2.Dot(off, _side);
            if (Mathf.Abs(across) > Reach) _sign = across > 0f ? -1 : 1;
            state.MoveVector = (_sign * _side - Mathf.Clamp(Vector2.Dot(off, _up), -0.5f, 0.5f) * _up).normalized; // a blow may have pushed it
            return state;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _home = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            if (!FindRoom())
            {
                Test.Fail("room", $"no free ground around {_home}");
                yield break;
            }
            Test.Note("room", $"around {_home}, the enemies towards {_up}");
            foreach (var one in Attacks)
                yield return Only(one[0] + "-" + one[1], () => Try(one[0], one[1], one[1] == "WindKnightWindSlash" ? SlashFrom : one[1] == "FlameKnightFireWall" ? WallFrom : EnemyFrom));
            if (!Test.OnlySome) Tell(Hits, _hits > 0, $"{_hits} of {Attacks.Length * Tries} attacks hit the running wizard on the host");
        }

        // Free ground for the enemy, for the way that the guest's wizard runs, and behind it for the host's.
        private bool FindRoom()
        {
            for (int angle = 90; angle < 450; angle += 15)
            {
                _up = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                _side = new Vector2(_up.y, -_up.x);
                if (IsFreeWay(_up, EnemyFrom + 1f) && IsFreeWay(-_up, HostFrom) && IsFreeWay(_side, RunRoom) && IsFreeWay(-_side, RunRoom)) return true;
            }
            return false;
        }

        private bool IsFreeWay(Vector2 way, float far) =>
            Physics2D.CircleCast(_home, 1f, way, far, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        private IEnumerator Try(string prefab, string attack, float distance)
        {
            string name = prefab + "-" + attack, wrong = "";
            var tries = new List<string>();
            int shown = 0;
            bool came = false;
            Vector2 place = _home + distance * _up;
            for (int i = 0; i < Tries; i++)
            {
                foreach (var left in LivingEnemies().ToList()) Kill(left);
                // What the try before left behind must not hit in this one: fire on the ground, burning, poison.
                yield return Within(OldSec, () => !_pieces.Any(p => p.It != null && p.It.gameObject.activeInHierarchy));
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).dotManager.RemoveAll(true);
                yield return Wait(PauseSec);
                yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                HostPlaces.Put(Wizard(0), _home - HostFrom * _up);
                HostPlaces.Put(Wizard(Guest), _home);
                var enemy = Enemy.Spawn(prefab, (Vector3)place, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(enemy); // it attacks when the test says so
                Order("arm", Text(_home.x), Text(_home.y), Text(_up.x), Text(_up.y), enemy.GetType().Name);
                yield return Until("guest-runs", LimitSec, () => Hold(enemy, place) && GuestSays() == Ready);
                float from = Time.realtimeSinceStartup;
                yield return Within(LimitSec, () => Hold(enemy, place) && Time.realtimeSinceStartup - from >= AwakeSec + 0.17f * i); // not always at the same point of its way
                yield return Within(LimitSec, () => Hold(enemy, place) && EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null);
                bool begun = Lives(enemy) && enemy.fsm.HasState(attack) && enemy.UpdateTargetInfo(-1f, false) != null;
                if (begun)
                {
                    enemy.fsm.ChangeState(attack, true);
                    yield return Within(StateSec, () => !Lives(enemy) || enemy.fsm.currentStateName != attack);
                }
                int trip = NetManager.RttOfSlot(Guest);
                yield return Wait(FlightSec + trip / 1000f);
                Order(When);
                yield return Until("guest-says-when", LimitSec, () => GuestSays() != "");
                string when = GuestSays();
                _blowAt = BlowAt();
                bool hit = _blowAt >= 0f;
                if (hit) _hits++;
                if (_pieces.Count == 0) { tries.Add(begun ? "nothing on the host" : "it has no such attack or no target"); continue; }
                if (when == None)
                {
                    tries.Add("nothing on the guest");
                    if (hit) wrong = "hit on the host by what the guest never saw";
                    continue;
                }
                float late = (long.Parse(when, CultureInfo.InvariantCulture) - _firstAt) / 1000f;
                float window = Mathf.Clamp(late, 0f, trip / 1000f + EnemyTrack.SendInterval + LongestLateSec) + trip / 2000f + InputSec;
                Order(How, Text(window));
                yield return Until("guest-says-how", LimitSec, () => GuestSays() != "");
                Line here = Look(window, true), there = Read(GuestSays());
                shown++;
                came |= hit || _pieces.Any(p => p.Seen.Any(s => s.Shape != null && Vector2.Dot(s.At - _home, _up) <= CameTo));
                Vector2 off = _wizard.Count > 0 ? _wizard[0].At - here.Start : Vector2.zero;
                string ways = here.Way == Vector2.zero || there.Way == Vector2.zero ? "no way"
                    : $"{Text(Vector2.Angle(here.Way, there.Way))} degrees, {Text(ShapeGap.Sideways(here.Start, here.Way, there.Start, there.Way, off.magnitude))} beside";
                tries.Add($"{ways}, {(hit ? "hit" : "missed")} on the host at {Text(here.Near)}, {(there.Touched ? "through" : "not through")} the guest's at {Text(there.Near)}, "
                    + $"{Text(late)} s late");
                if (hit && there.Near > there.Step) wrong = $"try {i + 1}: hit on the host, and {Text(there.Near)} beside the wizard on its own screen (limit {Text(there.Step)})";
                else if (!hit && there.Touched && here.Near > here.Step) wrong = $"try {i + 1}: through the wizard on its own screen, and {Text(here.Near)} beside it on the host (limit {Text(here.Step)})";
            }
            foreach (var left in LivingEnemies().ToList()) Kill(left);
            if (wrong == "" && shown == 0) wrong = "never on both screens";
            if (wrong == "" && !came) wrong = "never came as far as the wizard";
            Tell(name, wrong == "", (wrong == "" ? "" : wrong + "; ") + string.Join(" / ", tries.ToArray()));
        }

        private static bool Lives(Enemy? enemy) => enemy != null && enemy.fsm != null && enemy.fsm.currentState != null;

        // True, so that it can stand in a condition: those are asked in every frame.
        private static bool Hold(Enemy? enemy, Vector2 at)
        {
            if (enemy == null || enemy.rigidbody2D == null) return true;
            enemy.rigidbody2D.velocity = Vector2.zero;
            enemy.rigidbody2D.position = at;
            return true;
        }

        private static bool Touches(Attack? attack) => attack != null && attack.gameObject.activeInHierarchy
            && attack.collider != null && attack.collider.enabled && attack.collider.gameObject.activeInHierarchy;

        private static void Kill(Entity enemy)
        {
            if (enemy == null) return; // it fell into a pit, and its body is gone
            enemy.health.invulnerable = false;
            enemy.health.TakeDamage(new AttackInfo { skillID = "Crossing", damage = 99999 });
        }

        private void Tell(string name, bool right, string detail)
        {
            if (!_told.Add(name)) return;
            if (right) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // later: the wizard came to a place on this screen, the host's, after it had been there on its own; else before.
        private Line Look(float window, bool later)
        {
            var line = new Line { Near = float.MaxValue };
            float walked = 0f, flown = 0f;
            float start = _pieces.Where(p => p.Seen.Count > 0).Select(p => p.Seen[0].T).DefaultIfEmpty(0f).Min() - RunSec;
            for (int i = 1; i < _wizard.Count && (_blowAt < 0f || _wizard[i].T < _blowAt); i++)
                if (_wizard[i - 1].T >= start) walked = Mathf.Max(walked, Vector2.Distance(_wizard[i - 1].At, _wizard[i].At));
            int first = 0;
            foreach (var piece in _pieces)
                for (int i = 0; i < piece.Seen.Count; i++)
                {
                    var one = piece.Seen[i];
                    if (one.Shape == null) continue;
                    // What comes after the blow is not what hit: the next shot of a volley may come closer. The news of a blow is on its way for half a
                    // round trip, and "window" holds both that and how much later the attack is here.
                    if (_blowAt >= 0f && one.T > _blowAt + window) continue;
                    // Not from where it lay in the pool.
                    if (i > 0 && piece.Seen[i - 1].Shape != null && one.T - piece.Seen[i - 1].T < 0.1f) flown = Mathf.Max(flown, Vector2.Distance(piece.Seen[i - 1].At, one.At));
                    float from = later ? one.T : one.T - window, to = later ? one.T + window : one.T;
                    while (first > 0 && _wizard[first - 1].T >= from) first--; // each piece begins anew
                    while (first < _wizard.Count && _wizard[first].T < from) first++;
                    for (int k = first; k < _wizard.Count && _wizard[k].T <= to; k++)
                    {
                        float gap = ShapeGap.Between(one.Shape, _wizard[k].Shape!);
                        line.Near = Mathf.Min(line.Near, gap);
                        // One that goes out as it touches is last seen up to a step away.
                        bool last = i > 0 && !piece.Seen.Skip(i + 1).Any(s => s.Shape != null);
                        line.Touched |= gap <= (last ? Vector2.Distance(piece.Seen[i - 1].At, one.At) : 0f) && _wizard[k].T == one.T && (_blowAt < 0f || one.T < _blowAt);
                    }
                }
            line.Step = 2f * walked + flown;
            var seen = _pieces.Where(p => p.Seen.Count > 0).ToList();
            if (seen.Count == 0) return line;
            line.Start = seen[0].Seen[0].At;
            // One that flies goes its own way; a wave comes up piece by piece.
            Vector2 way = seen[0].Seen[seen[0].Seen.Count - 1].At - line.Start;
            if (way.magnitude < WayFrom) way = seen[seen.Count - 1].Seen[0].At - line.Start;
            line.Way = way.magnitude < WayFrom ? Vector2.zero : way.normalized;
            return line;
        }

        private static string Text(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static string Write(Line line) => string.Join(" ", new[] { line.Start.x, line.Start.y, line.Way.x, line.Way.y, line.Near, line.Step, line.Touched ? 1f : 0f }
            .Select(v => v.ToString("R", CultureInfo.InvariantCulture)).ToArray());

        private static Line Read(string said)
        {
            float[] v = said.Split(' ').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            return new Line { Start = new Vector2(v[0], v[1]), Way = new Vector2(v[2], v[3]), Near = v[4], Step = v[5], Touched = v[6] > 0f };
        }

        private static Vector2[] ShapeOf(Collider2D collider)
        {
            var at = collider.transform;
            Vector2 middle = collider.offset;
            Vector2[] own;
            if (collider is CircleCollider2D circle)
                own = Enumerable.Range(0, Corners).Select(i => middle + circle.radius * (Vector2)(Quaternion.Euler(0f, 0f, 360f * i / Corners) * Vector3.right)).ToArray();
            else if (collider is PolygonCollider2D polygon) own = polygon.points.Select(p => p + middle).ToArray();
            else if (collider is BoxCollider2D box) own = Box(middle, 0.5f * box.size);
            else return Box(collider.bounds.center, collider.bounds.extents);
            return own.Select(p => (Vector2)at.TransformPoint(p)).ToArray();
        }

        private static Vector2[] Box(Vector2 middle, Vector2 half) => new[]
        {
            middle - half, middle + new Vector2(half.x, -half.y), middle + half, middle + new Vector2(-half.x, half.y)
        };

        private void Watch(float now)
        {
            var wizard = Wizard(Guest);
            _wizard.Add(new Sample { T = now, At = wizard.transform.position, Shape = ShapeOf(wizard.hurtBoxTransform.GetComponent<Collider2D>()) });
            foreach (var piece in _pieces)
            {
                if (piece.It == null || !piece.It.gameObject.activeInHierarchy) continue;
                piece.Seen.Add(new Sample { T = now, At = piece.It.transform.position, Shape = Touches(piece.It) ? ShapeOf(piece.It.collider) : null });
            }
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (isNew && order[1] == "arm")
            {
                var strip = SceneThings.One<BossRoomEventHandler>();
                if (strip != null) strip.GetComponent<Collider2D>().enabled = false;
                // On both screens: a copy may ask too whether it may (NeutralArcherAttackState). Never taken back: nothing comes after this test.
                var kind = typeof(Enemy).Assembly.GetType(order[6]);
                if (_held.Add(kind)) Enemy.PreventSkills(kind, _noSkills, true);
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).dotManager.RemoveAll(true);
                _pieces.Clear();
                _wizard.Clear();
                _blows.Clear();
                _blowAt = -1f;
                _home = new Vector2(Number(order[2]), Number(order[3]));
                _up = new Vector2(Number(order[4]), Number(order[5]));
                _side = new Vector2(_up.y, -_up.x);
                _watches = _runs = true;
                if (!Test.IsHostRole) Answer(order, Ready);
            }
            if (isNew && order[1] == When)
            {
                _watches = _runs = false;
                _blowAt = BlowAt();
                if (!Test.IsHostRole) Answer(order, _pieces.Count == 0 ? None : _firstAt.ToString(CultureInfo.InvariantCulture));
            }
            if (isNew && order[1] == How && !Test.IsHostRole) Answer(order, Write(Look(Number(order[2]), false)));
            if (_watches) Watch(now);
        }

        private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        public override Func<IEnumerable<string>> StepNames => () => Attacks.Select(one => one[0] + "-" + one[1]);

        protected override void Judge(bool isHost)
        {
            if (!isHost) return;
            foreach (var one in Attacks) if (Test.Wants(one[0] + "-" + one[1])) Tell(one[0] + "-" + one[1], false, "not tried");
            if (!Test.OnlySome) Tell(Hits, false, "not counted");
        }
    }
}
#endif
