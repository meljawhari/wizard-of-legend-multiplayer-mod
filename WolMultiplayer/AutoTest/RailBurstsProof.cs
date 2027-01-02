#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // rail-bursts          in an empty boss room
    // rail-bursts-versus   in the arena
    // Two knights stand close together, one behind the other, before a wizard with Bolt Rail. Its player holds the button until the last blow of the row, which bursts at the first
    // body that it touches. The host's touches the nearer one first.
    //   elsewhere-<caster>      the guest's touches the other one first. It must burst where the host's did, once, and not at the other one
    //   enhanced-<caster>       the same with the enhanced arcana, whose burst is a circle. A second after the rail is over that circle is gone on both screens
    //   circle-late-<caster>    the same, and the guest hears of the burst only when its own rail is gone
    // Without the fix (RailBursts.Burst: give the circle no parent, leave out Destroy) enhanced-* and circle-late-* fail: the guest's circle is still there.
    //   host-misses-<caster>    the host's last blow touches nobody, the guest's does: no burst on either screen
    //   guest-misses-<caster>   the other way round: the guest's bursts where the host's did
    // Without the fix (RailBursts.Touches: return true at once; Hear: return at once) all of them fail.
    [Scenario("rail-bursts")]
    [Scenario("rail-bursts-versus")]
    internal sealed class RailBurstsProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Rail = "BoltRailBasic", Elsewhere = "elsewhere", Enhanced = "enhanced", HostMisses = "host-misses", GuestMisses = "guest-misses", CircleLate = "circle-late";
        private static readonly string[] Cases = { Elsewhere, HostMisses, GuestMisses, Enhanced, CircleLate };
        private const int Slot = 0, Casts = 2;
        private const float LimitSec = 20f, RowSec = 8f, AfterSec = 1f, CircleSec = 2f /* the rail lasts for less than half a second */, WordSec = 0.7f, SamePlace = 0.3f, Near = 1.8f, Behind = 1.3f, SpawnSec = 3f, StandsSec = 0.3f;

        private static RailBurstsProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("RailBursts", true, 0);
        private readonly List<Vector2> _bursts = new List<Vector2>(); // of this cast, on this screen
        private Attack? _last;
        private BossRoomEventHandler? _room;
        private Vector2[] _homes = new Vector2[0];
        private string _mine = "", _case = "";
        private int _caster = -1, _rows, _touches;
        private bool _go, _down, _blown;
        private float _blownAt;

        public RailBurstsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            GuestClaims.BelieveAll = true; // the guest gives itself another arcana
            InputCapture.SetScriptedProvider(Poll);
            HarmonyMethod Mine(string name, int priority) => new HarmonyMethod(typeof(RailBurstsProof), name) { priority = priority };
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BoltRailBasic), "HandleComboCount"), postfix: Mine(nameof(Swings), Priority.Last));
            _late.Clear();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(RailBursts), "Hear"), prefix: Mine(nameof(KeepWord), Priority.Normal));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BoltRail), "CheckCollision"), prefix: Mine(nameof(Touches), Priority.First));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Attack), "SetAttackInfo", new[] { typeof(string), typeof(string), typeof(int), typeof(bool) }), postfix: Mine(nameof(Bursts), Priority.Normal));
        }

        private static readonly List<Rebound> _late = new List<Rebound>();
        private bool HasCircle => _case == Enhanced || _case == CircleLate;

        // The guest: the word of the burst comes later, as over a long line.
        private static bool KeepWord(Rebound word)
        {
            if (!(_running is { _go: true } test) || test._case != CircleLate || test._blown && Time.unscaledTime - test._blownAt >= WordSec) return true;
            WolMultiplayer.Diagnostics.SyncRecorder.StepApart("the burst of a rail is told late");
            _late.Add(word);
            return false;
        }

        private void LetWordsIn(float now)
        {
            if (_late.Count == 0 || !_blown || now - _blownAt < WordSec) return;
            var words = _late.ToArray();
            _late.Clear();
            foreach (var word in words) RailBursts.Hear(word);
        }

        private bool Misses => _case == (Test.IsHostRole ? HostMisses : GuestMisses);

        // The last blow of the row has begun on this screen.
        private static void Swings(MeleeAttackObject ___currentAttackObject, Player.BoltRailBasic __instance)
        {
            if (!(_running is { _go: true } test) || !(___currentAttackObject is BoltRail rail) || !rail.addLightningBurst || __instance.parent.playerID != test._caster) return;
            if (!test._blown) test._blownAt = Time.unscaledTime;
            test._blown = true;
            test._rows++;
            if (test.Misses) Occurred(rail) = true; // as if it had touched somebody already: it does nothing more
        }

        private static readonly AccessTools.FieldRef<MeleeAttackObject, bool> Occurred = AccessTools.FieldRefAccess<MeleeAttackObject, bool>("collisionOccurred");

        // Whom it touches first is given: on the host the nearer knight, on the guest the one behind it.
        private static void Touches(BoltRail __instance, ref Collider2D __0)
        {
            if (!(_running is { _go: true } test) || !__instance.addLightningBurst || Occurred(__instance)) return;
            var knights = Knights();
            if (knights.Length < 2) return;
            test._touches++;
            var body = knights[test.Test.IsHostRole ? 0 : 1].hurtBoxTransform.GetComponentInChildren<Collider2D>();
            if (body != null) __0 = body;
        }

        private static void Bursts(Attack __instance, string __0, string __1)
        {
            if (!(_running is { _go: true } test) || __1 != (string)RailBursts.BurstId.GetValue(null) || ReferenceEquals(test._last, __instance)) return;
            if (Wizard(test._caster) is Player caster && caster.skillCategory != __0) return;
            test._last = __instance;
            test._bursts.Add(__instance.transform.position);
        }

        // By their numbers, which both screens share: the nearer one was made first.
        private static Knight[] Knights() => EnemyStateSync.SnapshotIds().Where(one => one.Value is Knight && one.Value != null).OrderBy(one => one.Key).Select(one => (Knight)one.Value).ToArray();

        private static string NameOfStep(string what, int caster) => $"{what}-{NameOf(caster)}";
        public override Func<IEnumerable<string>> StepNames => () => Cases.SelectMany(what => new[] { Guest, 0 }.Select(caster => NameOfStep(what, caster)));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            _homes = new[] { 0, Guest }.Select(slot => (Vector2)Wizard(slot).transform.position).ToArray();
            foreach (string what in Cases)
                foreach (int caster in new[] { Guest, 0 })
                    yield return Only(NameOfStep(what, caster), () => Step(what, caster));
        }

        private IEnumerator Step(string what, int caster)
        {
            var wrong = new List<string>();
            int tested = 0;
            string last = "";
            for (int cast = 1; cast <= Casts; cast++)
            {
                foreach (int slot in new[] { 0, Guest }) PlaceEverywhere(Wizard(slot), _homes[slot]);
                Order("arm", what, caster.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
                var knights = new List<Enemy>();
                foreach (float away in new[] { Near, Near + Behind })
                {
                    var knight = Enemy.Spawn("Knight", _homes[caster] + away * Vector2.up, Level.levelContainer, false, true, false, true, false);
                    HarmlessEnemy.Make(knight);
                    knight.health.deathProof.AddMod(_survive);
                    knight.GetComponent<Rigidbody2D>().constraints = RigidbodyConstraints2D.FreezeAll; // the blows before the last one would push it away
                    yield return Within(SpawnSec, () => EnemyStateSync.HasId(knight)); // so that the nearer one has the lower number
                    knights.Add(knight);
                }
                Order("stand", what, caster.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine == "ready" && GuestSays() == "ready");
                yield return Wait(StandsSec);
                Order("go", what, caster.ToString(), cast.ToString());
                yield return Within(LimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                string problem = Problem(what, _mine, GuestSays(), knights);
                if (problem != "") wrong.Add($"cast {cast}: {problem}, {last}");
                else tested++;
                Order("over", what, caster.ToString(), cast.ToString());
                yield return Within(LimitSec, () => GuestSays() == "over");
                foreach (var knight in knights)
                {
                    knight.health.deathProof.RemoveMod(_survive);
                    if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "RailBurstsTest", damage = 99999 });
                }
                yield return Within(LimitSec, () => Knights().Length == 0);
            }
            if (wrong.Count > 0) Test.Fail(NameOfStep(what, caster), string.Join("; ", wrong.ToArray()));
            else Test.None(NameOfStep(what, caster), 0, tested, $"bursts came elsewhere on the guest; {last}");
        }

        // "saw <last blows> <of them touched somebody> <its circle is still there> x,y ..."
        private static string Problem(string what, string here, string there, List<Enemy> knights)
        {
            string[] host = here.Split(' '), guest = there.Split(' ');
            if (host.Length < 4 || guest.Length < 4) return "not ready";
            Vector2[] mine = Places(host), theirs = Places(guest);
            if (host[1] != "1" || guest[1] != "1") return "nothing was tested, not one last blow on each screen";
            if (what != HostMisses && host[2] == "0" || what != GuestMisses && guest[2] == "0") return "nothing was tested, a last blow touched nobody";
            if (what == HostMisses) return mine.Length > 0 ? "nothing was tested, the host's burst" : theirs.Length > 0 ? "the guest's burst, the host's did not" : "";
            if (mine.Length != 1) return $"nothing was tested, {mine.Length} bursts on the host";
            if (Vector2.Distance(knights[0].hurtBoxTransform.position, knights[1].hurtBoxTransform.position) < 2f * SamePlace) return "nothing was tested, the knights stand in one place";
            if (what == Enhanced || what == CircleLate)
            {
                if (host[3] != "0") return "nothing was tested, the circle is still there on the host";
                if (guest[3] != "0") return "the circle is still there on the guest";
            }
            if (theirs.Length != 1) return $"{theirs.Length} bursts on the guest";
            return Vector2.Distance(mine[0], theirs[0]) > SamePlace ? "the guest's burst elsewhere" : "";
        }

        private static Vector2[] Places(string[] said) => said.Skip(4).Select(word => word.Split(','))
            .Select(xy => new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture))).ToArray();

        private string Saw() => $"saw {_rows} {_touches} {(HasCircle && _last != null ? 1 : 0)}" + string.Concat(_bursts
            .Select(at => " " + at.x.ToString("F2", CultureInfo.InvariantCulture) + "," + at.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private void Reply(string[] order, string what)
        {
            _mine = what;
            if (!Test.IsHostRole) Answer(order, what);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (!Test.IsHostRole) KeepKnightsAlive(_survive, order[1] != "over");
            if (isNew) _mine = "";
            _case = order[2];
            _caster = int.Parse(order[3]);
            var wizard = Wizard(_caster);
            if (order[1] == "arm")
            {
                _go = false;
                var wanted = new RunArcana { Id = Rail, Upgraded = HasCircle };
                if (isNew && wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted)) Equip(wanted);
                if (PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted) && IsFree(Wizard(0)) && IsFree(Wizard(Guest)) && _mine == "") Reply(order, "ready");
            }
            else if (order[1] == "stand")
            {
                if (Knights().Length == 2 && _mine == "") Reply(order, "ready");
            }
            else if (order[1] == "over")
            {
                _go = false;
                if (isNew) Reply(order, "over");
            }
            else
            {
                if (isNew)
                {
                    _bursts.Clear();
                    _last = null;
                    _rows = _touches = 0;
                    _blown = _down = false;
                    _blownAt = now;
                    _go = true;
                }
                LetWordsIn(now);
                if (_mine == "" && now - _blownAt > (!_blown ? RowSec : HasCircle ? CircleSec : AfterSec)) Reply(order, Saw());
            }
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, Slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector3.up };
            string button = InputCapture.GameplayActions[Slot];
            bool wants = _go && !_blown && _caster == InputCapture.LocalSlot;
            if (wants && !_down) state.PressedButtons.Add(button);
            if (wants) state.HeldButtons.Add(button);
            else if (_down) state.ReleasedButtons.Add(button);
            _down = wants;
            return state;
        }

        protected override void Judge(bool isHost) => _running = null; // the host asks the guest on the way
    }
}
#endif
