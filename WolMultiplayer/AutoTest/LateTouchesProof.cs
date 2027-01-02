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
    // late-touches   a guest's copy of a friend's shot touches something at another moment than the host's word comes, in co-op and in versus.
    //   mine-stands    a Fire Mine of the host's wizard bends and gets faster for 0.75 s, then it smokes. Here only the guest's copy meets a knight on the way: it stands 0.12 s for the host's
    //                  word and flies on (FriendShots). It begins to smoke where the host's does. Seen: moments-random-versus 2027-01-01_17-06-38, 30.5 s, 1.9 units before it.
    //                  Without the fix (OwnClocks.Stand returns at once): about 3 units before it.
    //   arrow-stands   the same with an arrow, which gets slower with each step, and a slash, which gets faster: after as much time in the air both are as far as the host's.
    //   slash-stands   Without the fix (FriendShots.MayGoOut returns true; FlyOn leaves the speed alone): another way.
    //   dragon-cries   the host's word breaks an icicle with a blow of water while the guest's copy of a friend's Aqua Dragon is still on its way there: it cries as it comes by, once.
    //                  Seen in the same run, 115.0 s. Without the fix (PropSync.ShowHit without DragonFlights.WaterBroke): it is silent.
    // Each screen makes the shots itself, with one number, as a cast would: what is asked is what becomes of a copy, not the cast.
    [Scenario("late-touches")]
    internal sealed class LateTouchesProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Ready = "ready", Mine = "mine-stands", Arrowed = "arrow-stands", Slash = "slash-stands", Dragon = "dragon-cries";
        private static readonly string[] Kinds = { Mine, Arrowed, Slash, Dragon };
        private const float LimitSec = 20f, LastsSec = 3f;
        private const float Row = 4f;            // above the icicles of the room
        private const float From = -6.5f;        // from the middle of the room, to the right
        private const float MeetsAfter = 5.5f;   // the mine is there after 0.45 s, in the middle of its clock
        private const float ArrowMeets = 2.5f, SlashMeets = 4f; // an arrow slows down soon after its start and then stands; it has to be fast still
        private const float ArrowSpeed = 30f, SlashSpeed = 8f, SlashGains = 60f; // the step's own, as casts set them: 0.12 s of it are 3.6 units for the arrow, and 2 to 3 for the slash
        private const float AirSec = 1.2f, LeftSec = 0.4f; // an arrow and a slash are looked at after 0.8 s of flight
        private const float SameWithin = 1.2f;   // two steps of a mine at its fastest
        private const float BehindIt = 2.6f;     // the dragon hangs there until the word has come, as the arc of crate-shot
        private const int OfTheTest = 77000;

        private static readonly Vector2 FarOff = new Vector2(0f, 500f);

        private static LateTouchesProof? _running;
        private static readonly AccessTools.FieldRef<FireMine, bool> Smokes = AccessTools.FieldRefAccess<FireMine, bool>("smokePlaying");
        private static readonly AccessTools.FieldRef<FireMine, Vector2> Towards = AccessTools.FieldRefAccess<FireMine, Vector2>("targetVector");
        private static readonly System.Reflection.FieldInfo Faster = AccessTools.Field(typeof(WindSlashProjectile), "fasterOvertime"),
            Gains = AccessTools.Field(typeof(WindSlashProjectile), "speedUpPerTick");

        private static readonly AccessTools.FieldRef<AquaDragon, FSM> States = AccessTools.FieldRefAccess<AquaDragon, FSM>("fsm");

        private Projectile? _shot;
        private AquaDragon? _dragon;
        private Destructible? _prop;
        private Enemy? _knight;
        private Vector2 _from;
        private int _cries, _nth, _waitedBefore;
        private bool _flies;

        public LateTouchesProof(IScenarioHost test) : base(test, false)
        {
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayWithDistAndSPR", new[] { typeof(string), typeof(Vector2), typeof(float) }),
                prefix: new HarmonyMethod(typeof(LateTouchesProof), nameof(Heard)));
        }

        private static void Heard(string __0)
        {
            if (_running != null && __0 == "AquaWhoosh") _running._cries++;
        }

        private static string NameOfStep(string kind, bool versus) => kind + (versus ? "-versus" : "-co-op");
        public override Func<IEnumerable<string>> StepNames => () => new[] { false, true }.SelectMany(versus => Kinds.Select(kind => NameOfStep(kind, versus)));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            Order("shut");
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            foreach (bool versus in new[] { false, true })
            {
                if (versus)
                {
                    GameController.TogglePvpMode(true); // the guest follows
                    yield return Wait(1f);
                }
                HostPlaces.Put(Wizard(0), middle + 3f * Vector2.down);
                HostPlaces.Put(Wizard(Guest), middle + 5f * Vector2.down);
                yield return Wait(1f);
                foreach (string kind in Kinds)
                {
                    string which = kind;
                    bool with = versus;
                    yield return Only(NameOfStep(which, with), () => UntilMet(NameOfStep(which, with), attempt => Step(attempt, which, with, middle)));
                }
            }
            Order("rest");
        }

        private IEnumerator Step(Attempt attempt, string kind, bool versus, Vector2 middle)
        {
            string name = NameOfStep(kind, versus);
            Vector2 from = middle + new Vector2(From, Row);
            // The dragon goes for the knight, past the icicle.
            var knight = Enemy.Spawn("Knight", from + (kind == Dragon ? 7f : kind == Arrowed ? ArrowMeets : kind == Slash ? SlashMeets : MeetsAfter) * Vector2.right, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
            EnemyKept.Still(knight, true);
            yield return Wait(1f); // it can be hit then
            string at = $"{from.x.ToString(CultureInfo.InvariantCulture)},{from.y.ToString(CultureInfo.InvariantCulture)}", nth = (++_nth).ToString(CultureInfo.InvariantCulture);
            if (kind == Dragon)
            {
                Order("dragon", at, nth);
                yield return Within(LimitSec, () => _prop != null && GuestSays() == Ready);
                // As the host's dragon breaks it: one blow of water.
                if (_prop != null)
                    _prop.health.TakeDamage(new AttackInfo { skillID = "LateTouchesTest", damage = 99999, elementType = ElementType.Water, subElementType = ElementType.Water, showDamageEffect = true,
                        attackerPosition = from });
                yield return Within(LastsSec, () => GuestSays().StartsWith("cries", StringComparison.Ordinal));
                bool broke = _prop == null || _prop.destroyed; // not yet in the frame of the blow
                string heard = GuestSays();
                if (!broke) attempt.Miss("the host's blow did not break the icicle");
                else if (heard == "cries 1") Test.Pass(name, "once, as it came by");
                else Test.Fail(name, $"the guest's dragon came by after the word had broken the icicle: {heard}, expected cries 1");
            }
            else
            {
                _lastSaid = "";
                Order("fly", at, nth, kind);
                yield return Within(2f * LastsSec, () => HostSaysPlace && GuestSays().StartsWith("at ", StringComparison.Ordinal));
                string here = _lastSaid, there = GuestSays();
                string detail = $"the host's {here}, the guest's {there}; units from its beginning, and how often it stood";
                if (!here.StartsWith("at ", StringComparison.Ordinal)) attempt.Miss($"the host's never came so far; {detail}");
                else if (!there.StartsWith("at ", StringComparison.Ordinal)) Test.Fail(name, $"the guest's never came so far; {detail}");
                else
                {
                    string[] a = here.Split(' '), b = there.Split(' ');
                    float apart = Mathf.Abs(float.Parse(a[1], CultureInfo.InvariantCulture) - float.Parse(b[1], CultureInfo.InvariantCulture));
                    if (a[2] != "0" || b[2] == "0") attempt.Miss($"only the guest's was to stand at the knight; {detail}");
                    else if (apart <= SameWithin) Test.Pass(name, detail);
                    else Test.Fail(name, $"{apart:F2} units apart; {detail}");
                }
            }
            EnemyKept.Still(knight, false);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "LateTouchesTest", damage = 99999 });
            Order("clear");
            yield return Wait(1.5f);
        }

        private string _lastSaid = "";
        private bool HostSaysPlace => _lastSaid.StartsWith("at ", StringComparison.Ordinal);

        private static Vector2 Place(string text)
        {
            var parts = text.Split(',');
            return new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        // Both screens, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order[1] == "rest" || Wizard(0) == null || Wizard(Guest) == null) return;
            if (order[1] == "shut")
            {
                if (!(SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room) || room == null) return;
                room.GetComponent<Collider2D>().enabled = false; // the boss must not come
                Answer(order, Ready);
            }
            else if (order[1] == "clear")
            {
                if (isNew) Clear();
            }
            else if (order[1] == "fly") Fly(order, isNew);
            else if (order[1] == "dragon") Hang(order, isNew);
        }

        private void Clear()
        {
            if (_shot != null) UnityEngine.Object.Destroy(_shot.gameObject);
            if (_dragon != null) UnityEngine.Object.Destroy(_dragon.gameObject);
            _shot = null;
            _dragon = null;
        }

        private static void Touches(Component shot, bool on)
        {
            foreach (var touch in shot.GetComponentsInChildren<Collider2D>(true))
            {
                touch.enabled = on;
                if (!on) touch.offset = FarOff; // a wind slash switches its own on again in each physics step
            }
        }

        private void Fly(string[] order, bool isNew)
        {
            if (isNew)
            {
                _lastSaid = "";
                _from = Place(order[2]);
                _shot = Make(order[4], OfTheTest + int.Parse(order[3], CultureInfo.InvariantCulture));
                _waitedBefore = FriendShots.Waited;
                _flies = false;
            }
            if (_shot == null || !_shot.gameObject.activeInHierarchy || _lastSaid != "") return;
            Diagnostics.SyncRecorder.StepApart("only the guest's shot meets the knight");
            int stood = FriendShots.Waited - _waitedBefore;
            // The host's meets nobody, and the guest's only the knight: no icicle, no wall behind it.
            if (Test.IsHostRole || stood > 0) Touches(_shot, false);
            float left = HostsWord.FlightLeft(_shot), past = 0f;
            if (left > LeftSec) _flies = true; // its clock begins with its Start, a frame after it was made
            if (!(_shot is FireMine mine ? Smokes(mine) : _flies && left <= LeftSec)) return;
            if (!(_shot is FireMine)) past = _shot.moveSpeed * (LeftSec - left); // where it was at that very time, however long the pictures are
            _lastSaid = $"at {(Vector2.Distance(_from, _shot.transform.position) - past).ToString("F2", CultureInfo.InvariantCulture)} {stood}";
            Answer(order, _lastSaid);
        }

        private Projectile Make(string kind, int number)
        {
            var caster = Wizard(0);
            var prefab = kind == Mine ? FireMine.Prefab : kind == Arrowed ? Arrow.Prefab : WindSlashProjectile.Prefab;
            var shot = Projectile.CreateProjectile(caster, prefab, _from, Quaternion.identity, null);
            shot.attackBox.SetAttackInfo(caster.skillCategory, kind == Mine ? "FireMineDash" : "WindSlashBasic", 1, false);
            shot.UpdateCalculatedDamage(true);
            shot.moveVector = Vector2.right;
            shot.disableOnHit = true;
            if (shot is FireMine mine) Towards(mine) = Vector2.right;
            else shot.flyTime = shot.lifeTime = AirSec;
            if (shot is Arrow) shot.moveSpeed = ArrowSpeed;
            if (shot is WindSlashProjectile)
            {
                shot.moveSpeed = SlashSpeed;
                Faster.SetValue(shot, true);
                Gains.SetValue(shot, SlashGains);
            }
            AttackDice.Renumber(shot, number); // the host's word goes by that: it never comes here, as the host's meets nobody
            return shot;
        }

        private void Hang(string[] order, bool isNew)
        {
            Vector2 from = Place(order[2]), at = from + BehindIt * Vector2.right;
            if (isNew)
            {
                _prop = UnityEngine.Object.Instantiate(Icicle.Prefab, at, Quaternion.identity, Level.levelContainer).GetComponent<Destructible>();
                _dragon = null;
                _knight = null;
            }
            if (Test.IsHostRole || _prop == null && _dragon == null) return;
            if (_dragon == null)
            {
                _knight = SceneThings.All<Knight>().FirstOrDefault(one => one.health.CurrentHealthValue > 0);
                if (_knight == null) return;
                var caster = Wizard(0);
                _dragon = UnityEngine.Object.Instantiate(AquaDragon.Prefab, from, Quaternion.identity).GetComponent<AquaDragon>();
                _dragon.GetComponentInChildren<Attack>(true).SetAttackInfo(caster.skillCategory, "UseAquaDragon", 1, false);
                _dragon.Initialize(caster.attackOriginTrans, new List<GameObject> { _knight.gameObject }, Vector2.right, false, false);
                DragonFlights.Follow(_dragon, 0, (ushort)(OfTheTest - 20000), byte.Parse(order[3], CultureInfo.InvariantCulture));
                _startedAt = Time.time;
                return;
            }
            Diagnostics.SyncRecorder.StepApart("only the guest has this dragon, and it touches nothing");
            Touches(_dragon, false); // it strikes the knight else, and cries at that
            bool stands = _prop != null && !_prop.destroyed;
            if (stands)
            {
                _dragon.transform.position = new Vector3(from.x, from.y, _dragon.transform.position.z);
                _dragon.GetComponent<Rigidbody2D>().position = from;
                if (States(_dragon).currentStateName != "Attack") States(_dragon).ChangeState("Attack", false);
                _cries = 0; // it cries as it is made
                _brokeAt = Time.time;
                if (Time.time - _startedAt > 0.3f) Answer(order, Ready);
            }
            else if (Time.time - _brokeAt > 1f) Answer(order, "cries " + _cries);
        }

        private float _startedAt, _brokeAt;

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
