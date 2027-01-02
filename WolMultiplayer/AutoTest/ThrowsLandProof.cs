#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // throws-land          in an empty boss room
    // throws-land-versus   in the arena, without the thunder archer
    // What is thrown stops at whatever is in its way. On the guest's screen something is in the way of each after half of it, and it must come down where the host's does all the same.
    //   lands-<thing>-<caster>    Thunder Anchor, the bombs of Toxic Trap, the caltrops of a charged exploding boulder, a shark's bait, the vortex bomb of Water Slam: as many on both screens, each at the same place, in Casts casts.
    //                             Of the boulder's ring the host leaves one out for a wall, and the guest another. Without the fix (BoulderRing.cs, Settle: return at once): one more here, one missing there
    //   lands-anchors-archer      both anchors of a thunder archer, between which its lightning runs
    //                             In the second cast the guest takes the host's word only in the last two steps of the flight. Without the fix (AxeLanding.CountsToTheEnd: return at once) it stays half way
    //   lands-fireball-lancer     a flame lancer's ball, and the circle on the ground that shows where. Without its line in AttackDice.Table nobody tells of it: nothing is counted.
    //                             Without the fix of the circle (ThrowLanding.ComesDownAt: leave out MoveCircles) that stays half way
    //   anchor-rises              co-op: the guest's wizard dies as its anchor is thrown, and gets up as the host's anchor lands, when the guest's lies already: it strikes as often on both screens.
    //                             Without the fix (AnchorBeats.MayAsk: return true at once): never on the guest's
    //   was-in-the-last-moment    some of them were put right then, or nothing of it was tested
    //   was-wrong                 the guest had to turn some of them, or nothing was tested
    //   axe-host-held-<caster>    a wall stands just behind the wizard as it throws a whirling axe, on the host's screen only, for WallSec: the axe is held there. The guest's goes there too,
    //                             is not ready either, and both are back once the wall is gone. Without the fix (AxeSticks.cs, Hear: return at once): the guest's lies 8 units further on
    //   axe-guest-held-<caster>   the same wall on the guest's screen only: its axe flies on all the same and comes down where the host's does, and is back with it. Without the fix it stays at the wall
    // Without the fix (ThrowLanding.cs, Hear: return at once): all of the others fail, an anchor of a wizard by up to 5 units.
    [Scenario("throws-land")]
    [Scenario("throws-land-versus")]
    internal sealed class ThrowsLandProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", None = "nothing", Archer = "ThunderArcher", ArcherThrows = "ThunderArcherThunderAnchor", LateCast = "2";
        private const string Anchors = "UseThunderAnchor", Bombs = "PoisonDash", Caltrops = "UseExplodingBoulder", Baits = "SummonShark", Vortices = "UseWaterSlam";
        private const string Lancer = "FlameLancer", Fireballs = "FlameLancerThrownFireball";
        private const int HostsWall = 3, GuestsWall = 5; // places of the ring, on the side where the room is
        private const int DashSlot = 1, ArcanaSlot = 2, Casts = 2;
        private const float LimitSec = 20f, AfterSec = 2.5f, TapSec = 0.1f, ChargeSec = 2f, SamePlace = 0.25f, HalfOf = 0.5f, SpawnSec = 3f, SettleSec = 1f, ThrowFrom = 4f, LongThrow = 1.5f, BodyRadius = 0.6f, WayRadius = 0.3f;
        private static readonly Vector2 LanceTip = new Vector2(0.55f, 1.4f); // from there it throws, on one side or the other

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("ThrowsLand", true, 0);
        private readonly HashSet<int> _before = new HashSet<int>();
        private readonly Dictionary<int, Vector2> _lies = new Dictionary<int, Vector2>(); // each thing of this cast that lies, by instance
        private readonly Dictionary<int, CastingCircle> _circles = new Dictionary<int, CastingCircle>(); // of each ball
        private static ThrowsLandProof? _running;
        private bool _threw;
        private bool _looks; // for what lands
        private BossRoomEventHandler? _room;
        private Vector2[] _homes = new Vector2[0];
        private string _mine = "", _id = "";
        private int _caster = -1;
        private bool _go, _pressed, _down, _entered;
        private float _releaseAt, _castAt;

        public ThrowsLandProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WhirlingAxe), "ThrowAxe"), prefix: new HarmonyMethod(typeof(ThrowsLandProof), nameof(AxeThrown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "OnLanding"), prefix: new HarmonyMethod(typeof(ThrowsLandProof), nameof(Lands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderAnchor), "ShootLightningStream"), postfix: new HarmonyMethod(typeof(ThrowsLandProof), nameof(Bolt)));
            ThrowLanding.Corrected = ThrowLanding.InTheLastMoment = 0;
            ThrowLanding.AtTheLastMoment = false;
            ThrowLanding.Lie = test.IsHostRole ? 1f : HalfOf;
            BoulderRing.WallAt = test.IsHostRole ? HostsWall : GuestsWall;
            InputCapture.SetScriptedProvider(Poll);
        }

        private static string NameOfStep(string id, string caster) => $"lands-{(id == Anchors ? "anchors" : id == Bombs ? "bombs" : id == Fireballs ? "fireball" : id == Baits ? "bait" : id == Vortices ? "vortex" : "caltrops")}-{caster}";
        private static int SlotOf(string id) => id == Bombs ? DashSlot : ArcanaSlot;
        private static readonly string[] Thrown = { Anchors, Bombs, Caltrops, Baits, Vortices };

        public override Func<IEnumerable<string>> StepNames => () => Thrown.SelectMany(id => new[] { Guest, 0 }.Select(caster => NameOfStep(id, NameOf(caster))))
            .Concat(Versus ? new string[0] : new[] { NameOfStep(Anchors, "archer"), Rises }).Concat(new[] { NameOfStep(Fireballs, "lancer") })
            .Concat(new[] { HostHeld, GuestHeld }.SelectMany(side => new[] { Guest, 0 }.Select(caster => $"axe-{side}-{NameOf(caster)}")));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            _homes = new[] { 0, Guest }.Select(slot => (Vector2)Wizard(slot).transform.position).ToArray();
            foreach (string id in Thrown)
                foreach (int caster in new[] { Guest, 0 })
                    yield return Only(NameOfStep(id, NameOf(caster)), () => Step(id, caster));
            if (!Versus) yield return Only(NameOfStep(Anchors, "archer"), ByTheArcher);
            yield return Only(NameOfStep(Fireballs, "lancer"), ByTheLancer);
            if (!Versus) yield return Only(Rises, GetsUp);
            foreach (string side in new[] { HostHeld, GuestHeld })
                foreach (int caster in new[] { Guest, 0 })
                    yield return Only($"axe-{side}-{NameOf(caster)}", () => HeldAxe(side, caster));
            if (!_threw) yield break; // the axes alone, if only those steps are played: nothing is thrown that ThrowLanding tells of
            Order("wrong");
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] counts = GuestSays().Split(' ');
            int turned = int.TryParse(counts[0], out int n) ? n : 0, last = counts.Length > 1 && int.TryParse(counts[1], out n) ? n : 0;
            if (last > 0) Test.Pass("was-in-the-last-moment", $"{last} were about to land on the guest");
            else Test.Fail("was-in-the-last-moment", $"no word came in the last two steps of a flight: the guest says '{GuestSays()}'");
            if (turned > 0) Test.Pass("was-wrong", $"{turned} were turned on the guest");
            else Test.Fail("was-wrong", $"the guest had nothing to put right: it says '{GuestSays()}'");
        }

        private IEnumerator Step(string id, int caster)
        {
            _threw = true;
            var wrong = new List<string>();
            string last = "";
            int lay = 0;
            for (int cast = 1; cast <= Casts; cast++)
            {
                Order("arm", id, caster.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
                if (_mine != "ready" || GuestSays() != "ready") { wrong.Add($"cast {cast} not ready: host '{_mine}', guest '{GuestSays()}'"); continue; }
                Order("go", id, caster.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                lay += Places(_mine).Count;
                if (!Alike(_mine, GuestSays())) wrong.Add($"cast {cast}: {Untested()}{last}");
            }
            Verdict(NameOfStep(id, NameOf(caster)), wrong, lay, last);
        }

        // -- An anchor whose wizard gets up as it lands ------------------------------------------

        private const string Rises = "anchor-rises", GoRises = "rises";
        private const float BoltsSec = 6.5f; // from the cast until the last bolt is long over
        private static readonly AccessTools.FieldRef<ThunderAnchor, LightningStream> StreamOf = AccessTools.FieldRefAccess<ThunderAnchor, LightningStream>("currentLS");
        private int _bolts;
        private bool _rises, _fell, _rose;

        private static void Bolt(ThunderAnchor __instance)
        {
            if (_running != null && _running._rises && !_running._before.Contains(__instance.GetInstanceID()) && StreamOf(__instance) != null) _running._bolts++;
        }

        private IEnumerator GetsUp()
        {
            var wrong = new List<string>();
            string last = "";
            int struck = 0;
            for (int cast = 1; cast <= Casts; cast++)
            {
                Order("arm", Anchors, Guest.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
                if (_mine != "ready" || GuestSays() != "ready") { wrong.Add($"cast {cast} not ready: host '{_mine}', guest '{GuestSays()}'"); continue; }
                Order(GoRises, Anchors, Guest.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine.StartsWith("bolts ", StringComparison.Ordinal) && GuestSays().StartsWith("bolts ", StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                struck += _bolts;
                if (!_rose) wrong.Add($"cast {cast}: nothing was tested, the wizard did not {(_fell ? "get up" : "die")}: {last}");
                else if (_mine != GuestSays() || _bolts == 0) wrong.Add($"cast {cast}: {last}");
            }
            if (Wizard(Guest).IsDead) MomentHooks.BringBack(Guest);
            if (wrong.Count > 0) Test.Fail(Rises, string.Join("; ", wrong.ToArray()));
            else Test.None(Rises, wrong.Count, struck, $"bolts had none on the guest; {last}");
        }

        private void ObeyRises(string[] order, bool isNew, float now)
        {
            if (isNew)
            {
                _before.Clear();
                foreach (var old in SceneThings.All<ThunderAnchor>()) _before.Add(old.GetInstanceID());
                _bolts = 0;
                _fell = _rose = false;
                _rises = _go = true;
                _mine = "";
                KeepAlive(Wizard(Guest).health, _survive, false);
            }
            if (Test.IsHostRole && !_fell && SceneThings.All<ThunderAnchor>().Any(anchor => !_before.Contains(anchor.GetInstanceID())))
            {
                _fell = true;
                MomentHooks.Apply(MomentThing.Death, Guest);
            }
            if (!_entered && Wizard(Guest).fsm.currentState is Player.UseThunderAnchor)
            {
                _entered = true;
                _castAt = now;
            }
            if (_entered && now - _castAt > BoltsSec && _mine == "")
            {
                _rises = false;
                _mine = "bolts " + _bolts;
                Reply(order, _mine);
            }
        }

        // Neither screen saw anything land: that says nothing about where things land.
        private string Untested() => Places(_mine).Count == 0 && Places(GuestSays()).Count == 0 ? "nothing was tested, " : "";

        // -- A whirling axe with a wall just behind its wizard -----------------------------------

        private const string HostHeld = "host-held", GuestHeld = "guest-held", Axes = "UseWhirlingAxe", ArmAxe = "axe-arm", GoAxe = "axe-go";
        private const float HeldAt = 0.9f, WallSec = 1.2f, BackAt = 2.6f; // after the throw
        private const float NearWall = 2f, FarOff = 4f, BesideWizard = 2.5f, SameHold = 0.75f;
        private static readonly Vector2 WallSize = new Vector2(3f, 0.5f);
        private const float WallBehind = 0.7f; // the axe begins a unit behind
        private WhirlingAxe? _axe;
        private GameObject? _wall;
        private bool _wallComes;
        private float _thrownAt;
        private string _down1 = "", _held1 = "";

        private IEnumerator HeldAxe(string side, int caster)
        {
            string name = $"axe-{side}-{NameOf(caster)}";
            foreach (int slot in new[] { 0, Guest }) PlaceEverywhere(Wizard(slot), _homes[slot]);
            yield return Wait(SettleSec);
            Order(ArmAxe, side, caster.ToString());
            yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
            if (_mine != "ready" || GuestSays() != "ready") { Test.Fail(name, $"not ready: host '{_mine}', guest '{GuestSays()}'"); yield break; }
            Order(GoAxe, side, caster.ToString());
            yield return Within(LimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
            string both = $"host '{_mine}', guest '{GuestSays()}' (down, later, whether back at last; from the wizard)";
            string[] mine = _mine.Split(' '), theirs = GuestSays().Split(' ');
                        List<Vector2> here = Places(_mine), there = Places(GuestSays());
            if (here.Count != 2 || there.Count != 2) { Test.Fail(name, both); yield break; }
            bool isHeld = here[0].magnitude <= NearWall;
            if (isHeld != (side == HostHeld) || !isHeld && here[0].magnitude < FarOff) Test.Fail(name, $"nothing was tested, the host's axe {(isHeld ? "was held" : "was not held")}; {both}");
            else if (Vector2.Distance(here[0], there[0]) > SameHold) Test.Fail(name, $"{Vector2.Distance(here[0], there[0]):F1} units apart as it lay; {both}");
            else if (side == HostHeld ? Vector2.Distance(here[1], there[1]) > SameHold : here[1].magnitude > BesideWizard || there[1].magnitude > BesideWizard)
                Test.Fail(name, $"apart {HeldAt} s after the throw; {both}");
            else if (mine[3] != "back" || theirs[3] != "back") Test.Fail(name, "not back at its wizard; " + both);
            else Test.Pass(name, both);
        }

        // The game puts the axe a unit behind its wizard and lets it fly from there. The wall stands between the two, and stops nothing else.
        private static void AxeThrown(WhirlingAxe __instance, Vector2 __0)
        {
            var test = _running;
            if (test == null || !test._go || test._axe != null || test._id != Axes) return;
            test._axe = __instance;
            test._thrownAt = Time.time;
            if (!test._wallComes) return;
            test._wallComes = false;
            var solid = __instance.GetComponentsInChildren<Collider2D>(true).FirstOrDefault(one => !one.isTrigger);
            int layer = solid == null ? -1 : Enumerable.Range(0, 32).FirstOrDefault(n => (ChaosCollisions.layerAllWall & 1 << n) != 0 && !Physics2D.GetIgnoreLayerCollision(solid.gameObject.layer, n));
            if (layer <= 0) { test.Test.Fail("axe-wall", solid == null ? "a whirling axe has no solid collider" : "it stops at no layer of walls"); return; }
            Vector2 way = __0.normalized, wizard = Wizard(test._caster).transform.position;
            var wall = new GameObject("BehindTheWizard") { layer = layer };
            wall.transform.position = wizard - way * WallBehind;
            wall.transform.rotation = Quaternion.FromToRotation(Vector3.up, way);
            var box = wall.AddComponent<BoxCollider2D>();
            box.size = WallSize;
            foreach (int slot in new[] { 0, Guest })
                foreach (var part in Wizard(slot).GetComponentsInChildren<Collider2D>(true)) Physics2D.IgnoreCollision(part, box);
            test._wall = wall;
            if (!test.Test.IsHostRole && SyncRecorder.On) SyncRecorder.PlacesLied();
        }

        private void ObeyAxe(string[] order, bool isNew, float now)
        {
            _id = Axes;
            _caster = int.Parse(order[3]);
            var wizard = Wizard(_caster);
            var wanted = new RunArcana { Id = Axes };
            if (order[1] == ArmAxe)
            {
                if (isNew)
                {
                    _go = _pressed = false;
                    _axe = null;
                    _down1 = _held1 = "";
                    _wallComes = order[2] == (Test.IsHostRole ? HostHeld : GuestHeld);
                    if (wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[ArcanaSlot], wanted)) Equip(ArcanaSlot, wanted);
                }
                if (!PlayerConfigSync.Is(wizard.assignedSkills[ArcanaSlot], wanted) || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                wizard.cooldownManager.ResetCooldowns();
                Reply(order, "ready");
                return;
            }
            _go = true;
            if (_mine != "" || _thrownAt <= 0f || _axe is null) return;
            float since = Time.time - _thrownAt;
            if (_wall != null && since > WallSec) UnityEngine.Object.Destroy(_wall);
            if (_axe != null && AxeSticks.PhaseOf(_axe) == AxePhase.Lies) _down1 = From(wizard); // the last of these: a late word moves it as it lies
            if (_held1 == "" && since > HeldAt) _held1 = From(wizard);
            if (since < BackAt) return;
            _mine = "said";
            Reply(order, $"saw {_down1} {_held1} {(_axe != null && AxeSticks.PhaseOf(_axe) == AxePhase.Circles ? "back" : "away")}");
        }

        private string From(Player wizard)
        {
            if (_axe == null) return "gone";
            Vector2 at = _axe.transform.position - wizard.transform.position;
            return at.x.ToString("F2", CultureInfo.InvariantCulture) + "," + at.y.ToString("F2", CultureInfo.InvariantCulture);
        }

        private IEnumerator Dies(Enemy enemy)
        {
            Order("over");
            yield return Within(LimitSec, () => GuestSays() == "over");
            enemy.health.deathProof.RemoveMod(_survive);
            if (enemy != null) enemy.health.TakeDamage(new AttackInfo { skillID = "ThrowsLandTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private IEnumerator ByTheArcher()
        {
            _threw = true;
            Order("alone");
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            var archer = Enemy.Spawn(Archer, middle, Level.levelContainer, false, true, false, true, false);
            yield return Within(SpawnSec, () => EnemyStateSync.HasId(archer) && archer.fsm != null && archer.fsm.currentState != null);
            archer.health.deathProof.AddMod(_survive);
            var ways = HarmlessEnemy.Make(archer);
            yield return Within(LimitSec, () => !EnemyKept.Attacks(archer.fsm.currentState));
            yield return Within(SettleSec, () => false, orNot: "the guest's copy is done with its attack too");
            Order("watch", Anchors);
            yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
            HarmlessEnemy.Restore(archer, ways);
            archer.UpdateTargetInfo(-1f, false);
            bool aims = archer.closestTargetInfo != null;
            if (aims) archer.fsm.ChangeState(ArcherThrows, true);
            bool threw = archer.fsm.currentStateName == ArcherThrows;
            HarmlessEnemy.Make(archer);
            yield return Within(LimitSec, () => _lies.Count > 1);
            yield return Wait(SettleSec);
            Order("tell", Anchors);
            yield return Within(LimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
            string both = $"host '{_mine}', guest '{GuestSays()}'";
            var wrong = new List<string>();
            if (!aims || !threw) wrong.Add(aims ? "it never threw" : "it found nobody to aim at");
            else if (_mine.Split(' ').Length != 3 || !Alike(_mine, GuestSays())) wrong.Add(both);
            Verdict(NameOfStep(Anchors, "archer"), wrong, Places(_mine).Count, both);
            yield return Dies(archer);
        }

        // A place for the lancer, ThrowFrom away from the wizard next to it, with free ground around it, around the tip of its lance and all the way to that wizard. The steps before
        // had moved the wizards up to a wall: the tip was at that wall, and each ball fell at the lancer's feet on both screens (throws-land-versus 2026-12-30_11-11-14).
        private bool FindRoom(out Vector2 from)
        {
            foreach (var home in _homes)
                for (int angle = 0; angle < 360; angle += 30)
                {
                    from = home + (Vector2)(Quaternion.Euler(0f, 0f, angle) * Vector2.up) * ThrowFrom;
                    var at = from;
                    if (_homes.Any(other => Vector2.Distance(other, at) < ThrowFrom - 0.1f)) continue;
                    var tips = new[] { at + LanceTip, at + new Vector2(-LanceTip.x, LanceTip.y) };
                    if (IsFree(at, home, BodyRadius) && tips.All(tip => IsFree(tip, home, WayRadius))) return true;
                }
            from = Vector2.zero;
            return false;
        }

        private static bool IsFree(Vector2 from, Vector2 to, float radius)
        {
            int blocking = ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit;
            return Physics2D.OverlapCircle(from, radius, blocking) == null && Physics2D.CircleCast(from, radius, to - from, Vector2.Distance(from, to), blocking).collider == null;
        }

        private IEnumerator ByTheLancer()
        {
            _threw = true;
            Order("alone");
            if (!FindRoom(out Vector2 from))
            {
                Test.Fail(NameOfStep(Fireballs, "lancer"), $"nothing was tested, no room for a throw to the wizards at {_homes[0]} and {_homes[1]}");
                yield break;
            }
            foreach (int slot in new[] { 0, Guest }) PlaceEverywhere(Wizard(slot), _homes[slot]);
            var lancer = Enemy.Spawn(Lancer, from, Level.levelContainer, false, true, false, true, false);
            yield return Within(SpawnSec, () => EnemyStateSync.HasId(lancer) && lancer.fsm != null && lancer.fsm.currentState != null);
            lancer.health.deathProof.AddMod(_survive);
            var wrong = new List<string>();
            string both = "";
            int lay = 0;
            for (int cast = 1; cast <= Casts; cast++)
            {
                var ways = HarmlessEnemy.Make(lancer);
                yield return Within(LimitSec, () => !EnemyKept.Attacks(lancer.fsm.currentState));
                foreach (int slot in new[] { 0, Guest }) PlaceEverywhere(Wizard(slot), _homes[slot]); // its last ball pushed them
                yield return Within(SettleSec, () => false, orNot: "the guest's copy is done with its attack too");
                Order("watch", Fireballs, "", cast.ToString());
                yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
                HarmlessEnemy.Restore(lancer, ways);
                // It walks up to its target meanwhile, and a ball thrown at its own feet has no way of which it could stop half.
                BodyMoves.By(lancer.transform, lancer.GetComponent<Rigidbody2D>(), from - (Vector2)lancer.transform.position);
                lancer.UpdateTargetInfo(-1f, false);
                bool aims = lancer.closestTargetInfo != null;
                if (aims) lancer.fsm.ChangeState(Fireballs, true);
                bool threw = lancer.fsm.currentStateName == Fireballs;
                HarmlessEnemy.Make(lancer);
                yield return Within(LimitSec, () => _lies.Count > 1); // the ball and its circle
                yield return Wait(SettleSec);
                Order("tell", Fireballs, "", cast.ToString());
                yield return Within(LimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
                both = $"host '{_mine}', guest '{GuestSays()}'";
                lay += Places(_mine).Count;
                if (!aims || !threw) wrong.Add($"cast {cast}: {(aims ? "it never threw" : "it found nobody to aim at")}");
                else if (Places(_mine).Count != 2 || !Alike(_mine, GuestSays())) wrong.Add($"cast {cast}: {Untested()}{both}");
                else if (Places(_mine).Any(at => Vector2.Distance(at, from) < LongThrow)) wrong.Add($"cast {cast}: nothing was tested, thrown from {from}, {both}");
            }
            Verdict(NameOfStep(Fireballs, "lancer"), wrong, lay, both);
            yield return Dies(lancer);
        }

        // lay: how many things came down on the host.
        private void Verdict(string name, List<string> wrong, int lay, string last)
        {
            if (wrong.Count > 0) Test.Fail(name, string.Join("; ", wrong.ToArray()));
            else Test.None(name, wrong.Count, lay, $"things lay elsewhere on the guest; {last}");
        }

        // "saw x,y x,y": as many, and to each place of the host one of the guest that no other has.
        private static bool Alike(string here, string there)
        {
            var mine = Places(here);
            var theirs = Places(there);
            if (mine.Count == 0 || mine.Count != theirs.Count) return false;
            foreach (var place in mine)
            {
                int same = theirs.FindIndex(other => Vector2.Distance(other, place) <= SamePlace);
                if (same < 0) return false;
                theirs.RemoveAt(same);
            }
            return true;
        }

        private static List<Vector2> Places(string said) => said.Split(' ').Skip(1).Where(word => word.IndexOf(',') > 0).Select(word =>
        {
            string[] xy = word.Split(',');
            return new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
        }).ToList();

        private string Saw() => "saw " + (_lies.Count == 0 ? None : string.Join(" ", _lies.Values
            .Select(at => at.x.ToString("F2", CultureInfo.InvariantCulture) + "," + at.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray()));

        // As it lands: a bait, a vortex bomb and a ball are gone in the same frame, and a look once a frame never saw them down (2026-12-30_10-37-22, "saw nothing" in each cast).
        private static void Lands(ThrownItem __instance)
        {
            if (_running != null && _running._rises && _running._fell && !_running._rose && __instance is ThunderAnchor && !_running._before.Contains(__instance.GetInstanceID()))
            {
                _running._rose = true; // the host's: the guest's lies already
                MomentHooks.BringBack(Guest);
            }
            if (_running == null || !_running._looks || !_running.IsOfThese(__instance)) return;
            int number = __instance.GetInstanceID();
            if (_running._before.Contains(number)) return;
            _running._lies[number] = __instance.transform.position;
            if (_running._circles.TryGetValue(number, out var circle) && circle != null) _running._lies[-number] = circle.transform.position;
        }

        private bool IsOfThese(ThrownItem item) => _id == Anchors ? item is ThunderAnchor : _id == Bombs ? item is PoisonBomb : _id == Baits ? item is SharkBait
            : _id == Vortices ? item is AquaVortexBomb : _id == Fireballs ? item is ThrownFireball && AttackDice.SeedOf(item) != 0 : item is ThrownCaltrop;

        // The things themselves in every frame, where they lie at last: one that lies can still be turned.
        private void LookAtThem(bool isNew)
        {
            if (isNew)
            {
                _before.Clear();
                _lies.Clear();
                _circles.Clear();
                _looks = true;
            }
            IEnumerable<ThrownItem> all = _id == Anchors ? SceneThings.All<ThunderAnchor>().Cast<ThrownItem>()
                : _id == Bombs ? SceneThings.All<PoisonBomb>().Cast<ThrownItem>()
                : _id == Baits ? SceneThings.All<SharkBait>().Cast<ThrownItem>() : _id == Vortices ? SceneThings.All<AquaVortexBomb>().Cast<ThrownItem>()
                : _id == Fireballs ? SceneThings.All<ThrownFireball>().Where(ball => AttackDice.SeedOf(ball) != 0).Cast<ThrownItem>() : SceneThings.All<ThrownCaltrop>().Cast<ThrownItem>();
            foreach (var item in all)
            {
                int number = item.GetInstanceID();
                if (isNew) _before.Add(number);
                else if (!_before.Contains(number) && item.throwComplete) _lies[number] = item.transform.position;
                if (isNew || _id != Fireballs || _before.Contains(number)) continue;
                if (!_circles.ContainsKey(number) && SceneThings.All<CastingCircle>().FirstOrDefault(circle => ThrowLanding.IsCircleOf(circle, item)) is CastingCircle drawn) _circles[number] = drawn;
                if (_circles.TryGetValue(number, out var its)) _lies[-number] = its.transform.position; // until its ball is gone: then the game may use it for another
            }
        }

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private void Reply(string[] order, string what)
        {
            if (Test.IsHostRole) _mine = what;
            else Answer(order, what);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            if (order[1] == GoRises)
            {
                ObeyRises(order, isNew, now);
                return;
            }
            _rises = false;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (!Test.IsHostRole)
                foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                    if (enemy != null) KeepAlive(enemy.health, _survive, order[1] != "over"); // the host's own as they appear
            if (isNew) _mine = "";
            if (order[1] == "alone" || order[1] == "over")
            {
                _looks = false;
                if (isNew) Reply(order, order[1]);
                return;
            }
            if (order[1] == "wrong")
            {
                if (isNew) Reply(order, $"{ThrowLanding.Corrected} {ThrowLanding.InTheLastMoment}");
                return;
            }
            if (order[1] == ArmAxe || order[1] == GoAxe)
            {
                ObeyAxe(order, isNew, now);
                return;
            }
            if (order[2] == "") return;
            _id = order[2];
            if (order[1] == "watch" || order[1] == "tell")
            {
                ThrowLanding.AtTheLastMoment = !Test.IsHostRole && order[1] == "watch" && order.Length > 5 && order[4] == LateCast; // the archer's order is shorter
                _go = false;
                LookAtThem(isNew && order[1] == "watch");
                if (order[1] == "tell") _looks = false;
                if (isNew) Reply(order, order[1] == "watch" ? "ready" : Saw());
                return;
            }
            if (order[3] == "") return;
            _caster = int.Parse(order[3]);
            ThrowLanding.AtTheLastMoment = !Test.IsHostRole && order[4] == LateCast;
            var wizard = Wizard(_caster);
            var wanted = new RunArcana { Id = _id };
            int skill = SlotOf(_id);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _go = _pressed = _entered = false;
                    if (wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[skill], wanted)) Equip(skill, wanted);
                }
                if (!PlayerConfigSync.Is(wizard.assignedSkills[skill], wanted) || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                wizard.cooldownManager.ResetCooldowns();
                Reply(order, "ready");
                return;
            }
            LookAtThem(isNew);
            if (isNew) _go = true;
            if (!_entered && wizard.fsm.currentState is Player.SkillState state && state.skillID == _id)
            {
                _entered = true;
                _castAt = now;
            }
            if (_entered && now - _castAt > AfterSec + (_id == Caltrops ? ChargeSec : 0f) && _mine == "") Reply(order, Saw());
        }

        private static void Equip(int slot, RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            float now = Time.unscaledTime;
            // Each of the two throws to the side where the room is.
            var state = new InputState { AimVector = Vector3.up };
            string button = InputCapture.GameplayActions[SlotOf(_id)];
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (!_go || _pressed || _caster != InputCapture.LocalSlot || Own == null || !IsFree(Own) || !Own.assignedSkills[SlotOf(_id)].IsReady()) return state;
            _pressed = _down = true;
            _releaseAt = now + (_id == Caltrops ? ChargeSec : TapSec);
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            return state;
        }

        protected override void Judge(bool isHost) // the host asks the guest on the way
        {
            _running = null;
            if (_wall != null) UnityEngine.Object.Destroy(_wall);
            ThrowLanding.Lie = 1f;
            ThrowLanding.AtTheLastMoment = false;
            BoulderRing.WallAt = -1;
        }
    }
}
#endif
