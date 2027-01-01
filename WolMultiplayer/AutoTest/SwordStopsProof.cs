#if DEBUG
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // sword-stops / sword-stops-versus   The game stops its shots once per picture and moves them a hundred times a second (ShotStops). Each screen makes one of the signature's swords
    // and the tip of a Mortal Coil, and shows pictures of a tenth of a second while they fly. The sword must stand still within 1.6 units of where it turned,
    // and the tip within as much of where it was made.
    //   1.6: both fly at 32. Held, the tip goes two steps in each of its two stages, 1.28 units. The sword goes 0.64, and the host's word may still shift a guest's by as much.
    //   Not held, one picture of 80 ms is 2.56 units.
    //   Without the fix (ShotStops.Hold: return at once): both checks fail by those 2.56 units or more (reckoned, not run).
    //   Then a Wind Ball, a Vacuum Flame and a Ball Lightning, each at half its charge, let go into such a picture: it must be where the speed of that charge takes it in that time.
    //   Without the fix (ShotStops.Hold: Vector2.zero for all) it stands after two steps. Without ShotStops it flies at full speed all along. Both are more than two steps off.
    //   Not here: that the two screens agree in a real cast. That is spells-air's.
    [Scenario("sword-stops", 0)]
    [Scenario("sword-stops-versus", 1)]
    internal sealed class SwordStopsProof : HubScenario
    {
        private const int PictureMs = 100;
        private const float LongSec = 0.08f, Near = 1.6f, FlySec = 0.1f, MostSec = 3f;

        private static readonly AccessTools.FieldRef<SwordThrowProjectile, bool> SwordStands = AccessTools.FieldRefAccess<SwordThrowProjectile, bool>("empoweredEffectStarted");
        private static readonly AccessTools.FieldRef<MortalCoilProjectile, bool> TipStands = AccessTools.FieldRefAccess<MortalCoilProjectile, bool>("delayStarted");

        private static string TooShort(float picture) => picture >= LongSec ? "" : ": too short, nothing was tested";

        // What is looked at: where it should stand, where it stood, and how long the picture before that was.
        private struct Look
        {
            public Vector2? From, Stood;
            public float Picture;

            public bool IsGood => From != null && Stood != null && Picture >= LongSec && Vector2.Distance(From.Value, Stood.Value) <= Near;

            public override string ToString() => From == null || Stood == null ? $"from {From}, stood {Stood}: nothing was tested"
                : $"{Vector2.Distance(From.Value, Stood.Value):F2} units off, limit {Near}, in a picture of {Picture * 1000f:F0} ms{TooShort(Picture)}";
        }

        private static SwordThrowProjectile? _sword;
        private static MortalCoilProjectile? _tip;
        private static Look _swords, _tips;
        private static Projectile? _ball;
        private static Vector2? _letGo;
        private static float _fullSpeed, _part;
        private static bool _ballSeen;
        private static string _balls = "";
        private static bool _ballIsGood;
        private int _nextBall;
        private bool _tipIsNext;
        private bool _ballsAreNext;
        private float _madeAt = -1f;

        public SwordStopsProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) { }

        protected override void Begin(float now)
        {
            _sword = null;
            _tip = null;
            _swords = _tips = new Look();
            _ball = null;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SwordThrowProjectile), "Update"), postfix: new HarmonyMethod(typeof(SwordStopsProof), nameof(SwordSeen)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MortalCoilProjectile), "Update"), postfix: new HarmonyMethod(typeof(SwordStopsProof), nameof(TipSeen)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindBall), "Update"), postfix: new HarmonyMethod(typeof(SwordStopsProof), nameof(BallSeen)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VacuumFlame), "Update"), postfix: new HarmonyMethod(typeof(SwordStopsProof), nameof(BallSeen)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BallLightning), "Update"), postfix: new HarmonyMethod(typeof(SwordStopsProof), nameof(BallSeen)));
        }

        // Let go at the end of its own Update, so that a whole picture lies before the next one, in which it gets its speed. It is gone before it can strike.
        private static void BallSeen(Projectile __instance)
        {
            if (!ReferenceEquals(__instance, _ball) || _ballSeen) return;
            if (_letGo == null)
            {
                _letGo = __instance.transform.position;
                _fullSpeed = __instance.moveSpeed;
                __instance.moveVector = Vector2.right;
                AccessTools.Field(__instance.GetType(), "released").SetValue(__instance, true);
                return;
            }
            _ballSeen = true;
            float way = Vector2.Distance(_letGo.Value, __instance.transform.position), due = _fullSpeed * _part * Time.deltaTime, limit = 2f * Time.fixedDeltaTime * _fullSpeed;
            _ballIsGood = Time.deltaTime >= LongSec && due > limit && Mathf.Abs(way - due) <= limit;
            _balls = $"{way:F2} units in a picture of {Time.deltaTime * 1000f:F0} ms, {due:F2} is right, limit {limit:F2}, full speed {_fullSpeed:F1}{TooShort(Time.deltaTime)}";
            Object.Destroy(__instance.gameObject);
        }

        private static Projectile Ball(int number)
        {
            const int Most = 10, Half = 5;
            _part = number == 2 ? 0.75f : 0.5f; // a Ball Lightning has a quarter more
            if (number == 0)
            {
                var wind = Make<WindBall>(WindBall.Prefab, "UseWindBall", 1);
                wind.maxCharge = Most;
                wind.currentCharge = Half;
                return wind;
            }
            if (number == 1)
            {
                var flame = Make<VacuumFlame>(VacuumFlame.Prefab, "UseVacuumFlame", 1);
                flame.maxCharge = Most;
                flame.currentCharge = Half;
                return flame;
            }
            var ball = Make<BallLightning>(BallLightning.Prefab, "ShootBallLightning", 1);
            ball.maxCharge = Most;
            ball.currentCharge = Half;
            return ball;
        }

        private static readonly string[] BallNames = { "a-wind-ball-goes-on", "a-vacuum-flame-goes-on", "a-ball-lightning-goes-on" };

        private bool BallsAreOver(float now)
        {
            if (_madeAt < 0f)
            {
                _madeAt = now;
                _letGo = null;
                _ballSeen = _ballIsGood = false;
                _balls = "nothing was tested, it was never let go or never got its speed";
                _ball = Ball(_nextBall);
            }
            if (!_ballSeen && now - _madeAt <= MostSec)
            {
                System.Threading.Thread.Sleep(PictureMs);
                return false;
            }
            Check(BallNames[_nextBall], _ballIsGood, _balls);
            _madeAt = -1f;
            return ++_nextBall >= BallNames.Length;
        }

        // In the game's own Update: later in the picture, or in the next, the physics may have moved it.
        private static void SwordSeen(SwordThrowProjectile __instance)
        {
            if (!ReferenceEquals(__instance, _sword) || !__instance.boomerangReturning) return;
            if (_swords.From == null) _swords.From = __instance.transform.position;
            else if (_swords.Stood == null && SwordStands(__instance)) Stands(ref _swords, __instance);
        }

        private static void TipSeen(MortalCoilProjectile __instance)
        {
            if (ReferenceEquals(__instance, _tip) && _tips.Stood == null && TipStands(__instance)) Stands(ref _tips, __instance);
        }

        private static void Stands(ref Look look, Projectile shot)
        {
            look.Stood = shot.transform.position;
            look.Picture = Time.deltaTime;
        }

        // Both screens make it for the host's wizard, so that both show the same.
        private static T Make<T>(GameObject prefab, string skill, int level) where T : Projectile
        {
            var wizard = GameController.playerScripts[0];
            var shot = Object.Instantiate(prefab, Origin.position + 2f * Vector3.right, Quaternion.identity).GetComponent<T>();
            shot.parentEntity = wizard;
            shot.parentObject = wizard.gameObject;
            shot.destroyOnDisable = true;
            shot.goThroughWalls = true;
            shot.attackBox.SetAttackInfo(wizard.skillCategory, skill, level, false);
            shot.attackBox.collider.enabled = false; // it strikes nobody
            return shot;
        }

        protected override bool Act(float now)
        {
            if (_ballsAreNext) return BallsAreOver(now);
            if (_madeAt < 0f)
            {
                _madeAt = now;
                if (_tipIsNext)
                {
                    _tip = Make<MortalCoilProjectile>(MortalCoilProjectile.Prefab, "UseMortalCoil", 2);
                    _tip.delayStopwatchTime = 0.3f;
                    _tip.moveVector = Vector2.right;
                    _tips.From = _tip.transform.position;
                }
                else
                {
                    _sword = Make<SwordThrowProjectile>(SwordThrowProjectile.Prefab, "SwordThrow", 1);
                    _sword.flyTime = FlySec;
                    _sword.moveVector = Vector2.right;
                    AccessTools.Field(typeof(SwordThrowProjectile), "isEmpowered").SetValue(_sword, true);
                    AccessTools.Field(typeof(SwordThrowProjectile), "parentTrans").SetValue(_sword, Origin);
                }
            }
            bool isOver = (_tipIsNext ? _tips.Stood : _swords.Stood) != null || now - _madeAt > MostSec;
            if (!isOver)
            {
                System.Threading.Thread.Sleep(PictureMs);
                return false;
            }
            if (!_tipIsNext)
            {
                _tipIsNext = true;
                _madeAt = -1f;
                return false;
            }
            Check("the-sword-stands-where-it-turned", _swords.IsGood, _swords.ToString());
            Check("the-tip-stands-where-it-was-made", _tips.IsGood, _tips.ToString());
            _ballsAreNext = true;
            _madeAt = -1f;
            return false;
        }

        private static Transform Origin => GameController.playerScripts[0].attackOriginTrans;
    }
}
#endif
