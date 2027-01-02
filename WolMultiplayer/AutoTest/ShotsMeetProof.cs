#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // shots-meet (2 instances): what a fireball of the host's wizard meets on one screen only, with hits between wizards off and on.
    //   ends-<co-op|versus>       it meets a stronger shot on the host's screen only: the guest's must end there too
    //   strike-ends-<co-op|versus>  the same with a strike of a Lightning X-Strike, which flies on to its next corner before it bursts: at the same place on both
    //   strike-word-first-<co-op|versus>  the same, and the host's word is on the guest while its strike still has the corner before it that the host's had passed
    //   goes-on-<co-op|versus>    it meets one on the guest's screen only: the guest's must fly on as the host's does
    //   goes-on-past-arrow-<co-op|versus>  the same with one that has no number, as an arrow of the air boss: that one ends, the guest's flies on
    //   own-ends-<..>, own-goes-on-<..>, own-goes-on-past-arrow-<..>, own-thrown-back-<..>  the same four with a fireball of the guest's own wizard, which is
    //                             ahead of the host's: it ends or turns at the host's word, and what it meets on its own screen alone does not end it
    //   spinner-goes-on-<co-op|versus>, own-spinner-goes-on-<..>  goes-on with the spinner of an Air Spin, which circles its wizard: instead of its place it tells how long
    //                             it was there, ten units for each second
    //   number-<what>-<co-op|versus>  goes-on for shots that something else lets go, which an attack made before, and for those of three relics (NumberedShots.cs): the
    //                             same numbers on both screens, and the guest's does not end by itself
    //   lightning-ends-<co-op|versus>, lightning-weaker-<..>  a ball lightning meets a stronger or a weaker shot on the host's screen only: the guest's ends too, or has as
    //                             many strikes left as the host's
    //   prison-ends-<co-op|versus>  lightning-ends with an Aqua Prison
    //   combo-in-hand-<co-op|versus>  the same with a Blazing Combo that is still in the hand of the host's wizard and thrown already on the guest's screen: the bursts of both are harmless
    //   thrown-back-<co-op|versus>  a shield stands in its way on the host's screen only: the guest's must turn there too
    //   ends-in-dash-<co-op|versus>  a blade takes the ball of the host's Water Dash on the host's screen only. The guest reads the word once its own ball is well past the
    //                             place, still on the wizard: it must end then, and not be let go at the end of the dash
    //   ends-between-strikes-<co-op|versus>  an arrow of the host's Air Channel has met somebody on both screens and strikes several times. A blade takes it on the host's screen only.
    //                             The guest reads the word right after a strike, while the attack of its arrow is off: it must end then and not strike once more
    //   ends-at-shield-<co-op|versus>  on the host's screen it meets a stronger shot and a shield in the same moment: it ends on both, and the shield flashes once on both
    //   ring-at-shield-<co-op|versus>, ring-boomerang-<co-op|versus>  the guest's wizard wears the shield of a relic that takes shots away. It circles
    //                             at another point on each screen: here it is far from the shot on both, and on the host's it takes it all the same. Its ring of ice
    //                             must show once on both, for a fireball and for a boomerang
    //   relic-shield-<co-op|versus>, knight-shield-<co-op|versus>  the shield of the host's wizard (a relic) and of an earth knight. The guest's
    //                             throws back ten shots more than it can and must stand; then the host's breaks, and the guest's must break
    //                             too, but only once the guest no longer waits for a shot that the host's threw back. That of the relic must come back on both
    //   ball-bursts-<co-op|versus>, ball-stays-<..>, ball-touched-first-<..>  a ball of wind of the air boss, with the same dice on both screens, meets its arrow
    //                             on the host's screen only, on the guest's only, on the guest's and then on the host's. It must burst on both, on none, on both
    //   ball-flies-on-<co-op|versus>  a ball of wind touches the host's wizard on its way. It flies on, and must burst at the same place on both
    //   ball-word-first-<co-op|versus>  the host's word that it bursts is there before the guest's ball has stopped: it waits for its arrow and bursts then
    //   own-blade-misses-<co-op|versus>, own-shield-misses-<..>  the blade or shield of the guest's own wizard takes away or throws back a shot on the guest's screen
    //                             only: it must fly on there and end where the host's does. The host's flight is over before the guest stops waiting for its word
    //                             The one thrown back reaches the wizard who cast it before that: it must wait there, not end
    //   own-blade-misses-early-<..>  the same near the wizard: it flies on a little
    //   own-shield-misses-wall-<..>  the one thrown back comes to a wall instead
    //   taken-in-silence-<co-op|versus>  a blade 4 units beside the way takes the boulder of the host's wizard on the host's screen only. Both must hear the blade once, where it is, and the
    //                             boulder fall apart, and neither the boulder's blow
    //   ended-at-birth-<co-op|versus>  the wind of an Air Trap Dash that a blade takes in the frame in which it was made, the guest's by the host's word, and a boomerang whose flight is over then:
    //                             the wind must be gone and the boomerang must turn, though the Start of both is still to come (EndedAtBirth.cs)
    // Without the fix: in Network/EndedBy.cs, "Of(ShotMetKind kind) => EndedBy.Touch": taken-in-silence-* fail, the guest hears the blow; in ShotsMeet.cs, Knock, always the shot's place: they
    // fail too, the blade is heard 4 units aside.
    // Without the fix: in HostsWord.cs, ClocksStart, without the if with IsOver: ended-at-birth-* fail, the wind flies on and the boomerang turns late.
    // Without the fix: in ShotsMeet.cs, "WayOf(Projectile shot) => shot.moveVector": ends-in-dash-* fail, the guest's was let go at the end of the dash.
    //   own-goes-on-to-somebody-<co-op|versus>  own-goes-on, and right behind that place stands a knight or the host's wizard. The host's fireball strikes there, and the
    //                             guest's must end there too, not fly through and burst behind
    // Without the fix: in ShotsMeet.cs, MayStrike, without the line with WaitInDoubt: own-goes-on-to-somebody-* fail, the guest's ended units behind.
    // Without the fix: in PropSync.cs, IsHeld without "!ArcanaMeets.HasMetSomebody(shot)": ends-between-strikes-* fail, the guest's struck once more.
    // Without the fix: in OwnTakes.cs, HasTouched, "return;" before "__instance.flagForReset = false;": own-shield-misses-<..> fail, the guest's ended at the wizard.
    // Without the fix: in OwnTakes.cs, begin IsHeldAtWall with "return false;": own-shield-misses-wall-<..> fail, the guest's ended there.
    // Without the fix: in OwnTakes.cs, begin Begin with "return;": own-blade-misses-* and own-shield-misses-* fail, the guest's ended there or flew back.
    // Without the fix: in OwnTakes.cs, End, without the line with Lengthen: own-blade-misses-<..> and own-shield-misses-<..> fail, the guest's blew up at the blade.
    // Without the fix: in ArrowBalls.cs, Ends, without the question for its time (Life): ball-word-first-* fail, the guest's bursts as it stops.
    // Without the fix: in PropSync.cs, "FliesOn(Projectile shot) => false": ball-flies-on-* fail, the guest's stands still at the wizard.
    // Without the fix: in PropSync.cs, "GoesOnAsItEnds(Projectile shot) => false": strike-ends-* fail, the guest's stands still and bursts there.
    // Without the fix: in Network/ShotMetWire.cs, "IsBeforeCorner(byte step, int passed) => false": strike-word-first-* fail, the guest's bursts one corner too soon.
    // Without the fix: in ArrowBalls.cs, begin Patch with "return;": ball-bursts-* and ball-stays-* fail.
    // Without the fix: in ShotsMeet.cs, Tell, begin with "return;": ends-* and thrown-back-* fail, the guest's flies on.
    // Without the fix: in ShotsMeet.cs, Show, without the line with Glint(met): ends-at-shield-* fail, 0 flashes on the guest's screen.
    // Without the fix: in ShotsMeet.cs, ShieldOf, begin with "return null;": ring-* fail, no ring on the guest's screen.
    // Without the fix: in ShotsMeet.cs, HasNegated, "if (shot.boomerang && ReboundSync.TurnedBack(shot)) return;": ring-boomerang-* fail.
    // Without the fix: in ShotsMeet.cs, MayMeet, "return true;" for a guest: goes-on-* fail.
    // Without the fix: in AttackDice.cs, without the line of the maker (OnBasicFireArcItem, "FlameBuster: DoubleBuster", ...): its number-* fails with "one without a
    // number" (number-shock-partner: "ShockBoomerang: CreatePartnerBoom", number-eraser-second: "ChaosEraser: CreateContinuation", number-lightning-small: "BallLightning: CreateSecondaryBallLightnings"); without "WindArrowBall: CreateArrow" ball-bursts-* fail, as only arrows with a number count.
    // Without the fix: in AttackDice.cs, without the line with CreateAirSpinner: *spinner-goes-on-* fail, the guest's ends as it meets.
    // Without the fix: in ShotsMeet.cs, MayMeet, for a guest "if (!known || !otherKnown) return true;": goes-on-past-arrow-* fail.
    // Without the fix: in ShotsMeet.cs, MayMeet, for a guest "if (IsOwn(__instance) || IsOwn(other)) return true;": own-goes-on-* and own-goes-on-past-arrow-* fail.
    // Without the fix: in ShotsMeet.cs, IsKnown, "!(shot is BallLightning)": lightning-* and number-ball-lightning-* fail, "!(shot is AquaPrisonProjectile)": prison-ends-*; TellWeaker with "return;": lightning-weaker-* fail.
    // Without the fix: in ShotsMeet.cs, IsInHand, "=> false": combo-in-hand-* fail, the guest's "ended with UseBlazingCombo".
    // Without the fix: in ShieldCount.cs, begin Patch with "return;": *-shield-* fail, the guest's breaks by itself.
    // Without the fix: in ShotsMeet.cs, HasToThrowBack, "=> false": relic-shield-* fail, the guest's breaks before the shot is there.
    [Scenario("shots-meet")]
    internal sealed class ShotsMeetProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string ArcanaId = "ShootFireball", None = "none";
        private const string Relic = "ReflectProjectileShield";
        private const int ArcanaSlot = 2, ShotOfTheTest = 77777, Extra = 10;
        private const float WordFramesSec = 2f / 60f, ReadySec = 12f, CastSec = 6f, HoldSec = 0.1f, RetrySec = 1.5f, ShieldSec = 3f;
        private const float MeetsAfter = 2.5f, ShieldAt = 3.5f; // units from where the shot began, and from the wizard
        private const float MissedAfter = 8f, MissedShieldAhead = 3f; // so late, that one thrown back does not reach a wall before it turns again
        private const float SomebodyAt = 2.5f; // from the middle: some 2 units behind the place where it meets, so that the host's word cannot be there yet
        private const float Near = 1.6f, Beyond = 1.5f;       // of the host's place; further than where it met
        private const int Ends = 0, GoesOn = 1, ThrownBack = 2, RelicShield = 3, KnightShield = 4, BallBursts = 5, BallStays = 6, BallFirst = 7, BallFliesOn = 8, BallWordFirst = 9, EndsAtShield = 10, RingAtShield = 11, RingBoomerang = 12, PastArrow = 13,
            OwnEnds = 14, OwnGoesOn = 15, OwnPastArrow = 16, OwnThrownBack = 17, Spinner = 18, OwnSpinner = 19, OwnBlade = 20, OwnShield = 21, OwnBladeEarly = 22, OwnShieldWall = 23, Riding = 24, StrikeEnds = 25, StrikeWordFirst = 26, OwnStrikes = 27, Paused = 28, Silent = 29, Numbered = 30; // the same as Ends, GoesOn, PastArrow and ThrownBack, with a shot of the guest's own wizard
        private static readonly string[] Names = new[] { "ends", "goes-on", "thrown-back", "relic-shield", "knight-shield", "ball-bursts", "ball-stays", "ball-touched-first", "ball-flies-on", "ball-word-first", "ends-at-shield", "ring-at-shield", "ring-boomerang", "goes-on-past-arrow",
            "own-ends", "own-goes-on", "own-goes-on-past-arrow", "own-thrown-back", "spinner-goes-on", "own-spinner-goes-on", "own-blade-misses", "own-shield-misses", "own-blade-misses-early", "own-shield-misses-wall", "ends-in-dash", "strike-ends", "strike-word-first", "own-goes-on-to-somebody", "ends-between-strikes",
            "taken-in-silence" }.Concat(NumberedShots.Names).ToArray();
        private const float ShotSpeed = 32f; // units a second, as a fireball flies (0.32 in each step of 0.01 s; 20 was wrong): so far an own shot is ahead of the host's
        private const string BoomerangId = "UseEarthBoomerang", StrikeId = "UseLightningXStrike";
        private const float SameCorner = 0.8f; // it flies about 2.5 units from one corner to the next
        private const float RingAway = 6f, RingSec = 1.5f; // above the way of the shot; how long it stays from then on

        private static bool IsOwn(int kind) => kind >= OwnEnds && kind != Spinner && kind <= OwnSpinner || kind == OwnStrikes;
        private static bool IsMissed(int kind) => kind >= OwnBlade && kind <= OwnShieldWall;
        private static bool IsShield(int kind) => kind == OwnShield || kind == OwnShieldWall;
        private static bool IsSpinner(int kind) => kind == Spinner || kind == OwnSpinner;
        private static int Alike(int kind) => kind == OwnEnds || kind == Silent ? Ends : kind == OwnGoesOn ? GoesOn : kind == OwnPastArrow ? PastArrow : kind == OwnThrownBack ? ThrownBack : kind == StrikeWordFirst ? StrikeEnds : IsSpinner(kind) || IsMissed(kind) || kind == OwnStrikes ? GoesOn : kind;
        private static bool IsStrike(int kind) => kind == StrikeEnds || kind == StrikeWordFirst;
        private static int CasterOf(int kind) => IsOwn(kind) ? Guest : 0;

        private static bool IsRing(int kind) => kind == RingAtShield || kind == RingBoomerang;
        private static string ArcanaOf(int kind) => kind == RingBoomerang ? BoomerangId : kind == Riding ? DashId : kind == Paused ? ChannelId : kind == Silent ? RockId : IsStrike(kind) ? StrikeId : kind >= Numbered ? NumberedShots.Basic : IsSpinner(kind) ? SpinnerId : ArcanaId;
        private static int SlotOf(int kind) => IsDash(kind) ? 1 : IsSpinner(kind) || kind >= Numbered ? 0 : ArcanaSlot;
        private const string RockId = "UseThrowBoulder", Blow = "ExplosionShort", OfTheBlade = "ImpactNegate", InPieces = "ImpactEarthAlt";
        private static readonly Dictionary<string, List<Vector2>> _heard = new Dictionary<string, List<Vector2>>(); // on this screen, in this step
        private const string SpinnerId = "AirSpinBasic", DashId = "WaterDash", ChannelId = "AirChannelDash";
        private static bool IsDash(int kind) => kind == Riding || kind == Paused;
        private const float TakenAfter = 0.3f, ReadAfter = 2.5f, HoldsSec = 1f, ArrowTakenAfter = 1f, PastThePlace = 1.5f; // units of a dash of five; the last is ShotEnd's Near
        private static ShotsMeetProof? _rider;
        private static bool _wordWaits; // guest: its ball is not far enough yet
        private static readonly AccessTools.FieldRef<Player.WaterDash, WaterBallProjectile?> BallOfDash = AccessTools.FieldRefAccess<Player.WaterDash, WaterBallProjectile?>("currentWB");
        private const float StruckSec = 0.03f; // so short a time ago: a third of the pause between two strikes
        private static Projectile? _pausing; // the arrow of this step
        private static float _struckAt; // when it struck last
        private static int _strikesAfter; // guest: after the word could be read
        private static bool _read; // guest: it could be read before the arrow was over
        private bool _taken; // host
        private static bool _letGo; // guest: the dash ended and the ball was still there
        private const float UnitsForASecond = 10f, SpinnerMeetsAfter = 0.25f; // so 25 ms after it came
        private const string BallSkill = "AirBossWindArrowBall", Burst = "burst", Quiet = "quiet";
        private const int BallOfTheTest = 88000, Enough = 6; // of its twelve arrows
        private const float BallSpeed = 21f, WizardInItsWay = 1.5f; // units a second, as his fastest; from where it begins
        private const float BallLifeSec = 4f, BallFliesSec = 0.2f, FirstTouch = 0.3f, SecondTouch = 0.8f, BallAt = 4f;
        private static readonly MethodInfo Hit = AccessTools.DeclaredMethod(typeof(ReflectShield), "ReflectShieldHit");
        private static readonly AccessTools.FieldRef<ReflectShield, bool> IsBroken = AccessTools.FieldRefAccess<ReflectShield, bool>("waitingForRefresh");
        private static readonly AccessTools.FieldRef<ReflectShield, bool> IsOver = AccessTools.FieldRefAccess<ReflectShield, bool>("markedForDestroy");

        private Projectile? _shot;
        private bool _flew, _blewUp, _atWall;
        private const float BackToWall = 2f;
        private ReflectShield? _shield;
        private ProjectileNegateShield? _ring;
        private GameObject? _ringAt; // it stands there, and goes when this does
        private int _kind;
        private int _shields; // of whom this step is about, as it began
        private Vector2 _start, _last, _met;
        private bool _fired, _held, _cast, _hasMet;
        private float _born; // when its shot came
        private float _releaseAt, _pressAt, _farthest;
        private BossRoomEventHandler? _room;
        private string _said = "";
        private bool _shieldAside;
        private static int _flashes;
        private static readonly MethodInfo Negates = AccessTools.DeclaredMethod(typeof(NegateProjectiles), "OnTriggerEnter2D");
        private int _done;
        private WindArrowBall? _ball;
        private float _ballGo;
        private bool _ballTouched, _ballMetHim;
        private float _ballAt; // how far it came
        private int _arrows;

        public ShotsMeetProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), "Emit"), postfix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(Flashes)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(Hears)));
            _heard.Clear();
            _burst = null;
            _wordWaits = _letGo = false;
            _standsSince = 0f;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShotsMeet), "Tick"), prefix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(MayRead)));
            _pausing = null;
            _strikesAfter = 0;
            _read = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), "CreateSpinEffect"), postfix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.WaterDash), "OnExit"), prefix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(DashEnds)));
            _rider = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.WaterDash), "FixedUpdate"), postfix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(Rides)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.WaterDash), "FixedUpdate"), prefix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(StandsUntilTheWord)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FlameBurst), "CreateBurst", new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float), typeof(bool) }), prefix: new HarmonyMethod(typeof(ShotsMeetProof), nameof(Bursts)));
        }

        private static string? _burst; // with whose attack the last one came

        private static void Hears(string __0, Vector2? __1)
        {
            if (__1 == null || __0 != Blow && __0 != OfTheBlade && __0 != InPieces) return;
            if (!_heard.TryGetValue(__0, out var places)) _heard[__0] = places = new List<Vector2>();
            places.Add(__1.Value);
        }

        private static List<Vector2> Heard(string sound) => _heard.TryGetValue(sound, out var places) ? places : new List<Vector2>();

        private static bool MayRead() => !_wordWaits;

        // In the steps of the physics and not picture by picture: the dash is over after 0.1 s, and news is read once a picture. Both screens dash from -3.0 to 2.06, and the word that the
        // host's ball was taken at -2.6 came with the last step of the guest's dash, eight times of eight (2026-12-30_11-48-30 and _12-26-16: 20 ms before its end). So the guest's dash stands
        // still where the ball is well past that place, until the word has been read there.
        private static float _standsSince; // guest; 0: it does not

        private static bool StandsUntilTheWord(Player.WaterDash __instance)
        {
            if (_standsSince == 0f || __instance.parent.playerID != 0) return true;
            var ball = BallOfDash(__instance);
            if (ball == null || ball.flagForReset || Time.time - _standsSince >= HoldsSec) return true;
            __instance.parent.rigidbody2D.velocity = Vector2.zero; // its time does not go on either
            return false;
        }

        private static void Rides(Player.WaterDash __instance)
        {
            if (_rider is not { } test || test._kind != Riding || !test._cast && !test._fired || __instance.parent.playerID != 0) return;
            var ball = BallOfDash(__instance);
            if (ball == null || !ball.enabled) return;
            Vector2 at = ball.transform.position;
            if (!test._fired)
            {
                test._fired = true;
                test._shot = ball;
                test._start = at;
                test._born = Time.time;
                test._cast = false;
            }
            test._last = at;
            test._farthest = Mathf.Max(test._farthest, at.x);
            float far = at.x - test._start.x;
            if (!test.Test.IsHostRole)
            {
                if (!_wordWaits || far < ReadAfter) return;
                if (_standsSince == 0f) _standsSince = Time.time;
                _wordWaits = false;
                ReadTheWord.Invoke(null, null);
                if (!ball.flagForReset && Time.time - _standsSince < HoldsSec) _wordWaits = true; // it is not here yet
                return;
            }
            if (test._hasMet || far < TakenAfter || test._shield == null) return;
            test._hasMet = true;
            test._met = at;
            Negates.Invoke(test._shield.GetComponentInChildren<NegateProjectiles>(true), new object[] { ball.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == ball.transform, "the ball's own collider") });
        }

        private static readonly MethodInfo ReadTheWord = AccessTools.DeclaredMethod(typeof(ShotsMeet), "Tick");

        private static void DashEnds(Player.WaterDash __instance)
        {
            if (__instance.parent.playerID == 0 && BallOfDash(__instance) != null) _letGo = true;
        }

        private static void Strikes(WindArcherChargedArrow __instance)
        {
            if (!ReferenceEquals(__instance, _pausing)) return;
            _struckAt = Time.time;
            if (_read) _strikesAfter++;
        }

        private static void Bursts(string __2) => _burst = __2 ?? "";

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (bool versus in new[] { false, true })
            {
                if (versus)
                {
                    GameController.TogglePvpMode(true); // the guest follows
                    yield return Wait(1f);
                }
                for (int kind = Ends; kind <= ThrownBack; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShotStep(kind, versus));
                yield return Only(NameOfStep(EndsAtShield, versus), () => ShotStep(EndsAtShield, versus));
                yield return Only(NameOfBirth(versus), () => BirthStep(versus));
                yield return Only(NameOfStep(PastArrow, versus), () => ShotStep(PastArrow, versus));
                for (int kind = OwnEnds; kind <= OwnThrownBack; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShotStep(kind, versus));
                for (int kind = Spinner; kind <= OwnSpinner; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShotStep(kind, versus));
                for (int kind = OwnBlade; kind <= OwnShieldWall; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShotStep(kind, versus));
                yield return Only(NameOfStep(Riding, versus), () => ShotStep(Riding, versus));
                for (int kind = StrikeEnds; kind <= StrikeWordFirst; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShotStep(kind, versus));
                yield return Only(NameOfStep(OwnStrikes, versus), () => StrikeStep(versus));
                yield return Only(NameOfStep(Paused, versus), () => ShotStep(Paused, versus));
                yield return Only(NameOfStep(Silent, versus), () => ShotStep(Silent, versus));
                for (int kind = Numbered; kind < Names.Length; kind++)
                    yield return Only(NameOfStep(kind, versus), () => NumberStep(kind, versus));
                for (int kind = RingAtShield; kind <= RingBoomerang; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShotStep(kind, versus));
                for (int kind = RelicShield; kind <= KnightShield; kind++)
                    yield return Only(NameOfStep(kind, versus), () => ShieldStep(kind, versus));
                for (int kind = BallBursts; kind <= BallWordFirst; kind++)
                    yield return Only(NameOfStep(kind, versus), () => BallStep(kind, versus));
            }
            GameController.TogglePvpMode(false);
        }

        private const int AtBirth = 1000; // not one of Names: it makes its own shots
        private EndedAtBirth? _births;
        private static string NameOfBirth(bool versus) => "ended-at-birth" + (versus ? "-versus" : "-co-op");

        private IEnumerator BirthStep(bool versus)
        {
            PlaceEverywhere(Wizard(0), Middle + 3f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), Middle + 3f * Vector2.left + 4f * Vector2.down);
            Order("arm", AtBirth.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("no blade on both screens");
            Order("go", AtBirth.ToString());
            yield return Within(CastSec, () => _said != "" && GuestSays() != "");
            string here = _said, there = GuestSays();
            foreach (var one in new[] { new KeyValuePair<string, string>("host", here), new KeyValuePair<string, string>("guest", there) })
            {
                var n = one.Value.Split(',');
                if (n.Length != 4)
                {
                    problems.Add($"the {one.Key} says nothing");
                    continue;
                }
                var said = n.Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                if (said[3] == 0f) problems.Add($"the blade did not take the {one.Key}'s, so this shows nothing");
                if (said[1] < EndedAtBirth.FreeAtLeast) problems.Add($"the {one.Key}'s without a blade came only {said[1]:F2} far, so this shows nothing");
                if (said[0] > Near) problems.Add($"the {one.Key}'s flew on, {said[0]:F2} units");
                if (said[2] < 0f) problems.Add($"the {one.Key}'s boomerang never turned, so this shows nothing");
                else if (said[2] > EndedAtBirth.TurnsWithinSec) problems.Add($"the {one.Key}'s boomerang turned after {said[2]:F2} s");
            }
            Tell(NameOfBirth(versus), problems, $"wind taken, wind free, turned after, taken: on the host {here}, on the guest {there}");
            yield return Wait(0.5f);
        }

        // Both screens.
        private void ObeyBirth(string[] order, bool isNew)
        {
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _births = null;
                    _said = "";
                    if (_shield != null) UnityEngine.Object.Destroy(_shield.gameObject);
                    _shield = Blade(Wizard(Guest), Middle);
                }
                if (_shield != null && Catches(_shield)) Answer(order, "ready");
                return;
            }
            if (_said != "" || _shield == null && _births == null) return;
            _births ??= new EndedAtBirth(Middle, Wizard(0), _shield!, Test.IsHostRole, int.Parse(order[0]));
            _said = _births.Follow();
            if (_said == "") return;
            if (_shield != null) UnityEngine.Object.Destroy(_shield.gameObject);
            _shield = null;
            Answer(order, _said);
        }

        // It takes shots away.
        private static ReflectShield Blade(Player owner, Vector2 at)
        {
            var blade = UnityEngine.Object.Instantiate(ReflectShield.Prefab, at, Quaternion.identity).GetComponent<ReflectShield>();
            blade.parentEntity = owner;
            blade.parentObject = owner.gameObject;
            blade.skillCategory = "ShotsMeetTest";
            blade.useDuration = blade.useReflectCount = false;
            blade.GetComponentInChildren<NegateProjectiles>(true).reflect = false;
            return blade;
        }

        private Vector2 Middle => _room!.transform.Find("BossSpawnPosition").position;

        private static string NameOfStep(int kind, bool versus) => Names[kind] + (versus ? "-versus" : "-co-op");

        // Three casts at the knight: the shot flies half a unit in a frame, so each time it touches somewhere else.
        private IEnumerator StrikeStep(bool versus)
        {
            int before = _done;
            for (int cast = 0; cast < (versus ? 1 : 3); cast++) yield return ShotStep(OwnStrikes, versus);
            _done = before + 1; // one step, however many casts
        }

        private IEnumerator ShotStep(int kind, bool versus)
        {
            PlaceEverywhere(Wizard(CasterOf(kind)), Middle + 3f * Vector2.left);
            PlaceEverywhere(Wizard(Guest - CasterOf(kind)), kind == OwnStrikes && versus ? Middle + SomebodyAt * Vector2.right : Middle + 3f * Vector2.left + 4f * Vector2.down);
            Enemy? knight = null;
            if (kind == OwnStrikes && !versus)
            {
                knight = Enemy.Spawn("Knight", Middle + SomebodyAt * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
                EnemyKept.Still(knight, true);
                yield return Wait(1f); // it can be hit then
            }
            // An own shot is a round trip further than the host's as the host's word comes.
            float near = Near + (IsOwn(kind) ? ShotSpeed * Mathf.Max(0, NetManager.RttOfSlot(Guest)) / 1000f : 0f);
            // One that is thrown back shows how far it flew on until then. The press waits for a frame of the host, the word for one of the guest: 1.92 units, both
            // times in 2026-12-28_23-41-53.
            float far = near + (IsOwn(kind) ? ShotSpeed * WordFramesSec : 0f);
            float whole = knight != null ? knight.health.CurrentHealthValue : 0f;
            Order("arm", kind.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            if (GuestSays() != "ready") problems.Add("the guest is not ready");
            Order("go", kind.ToString());
            yield return Within(CastSec, () => _fired && _shot == null && GuestSays() != "" && GuestSays() != None);
            string here = Said(), there = GuestSays();
            if (_shield != null) UnityEngine.Object.Destroy(_shield.gameObject);
            if (here == None || there == None || there == "") problems.Add("nothing flew, or it never ended");
            else
            {
                Report host = Report.Of(here), guest = Report.Of(there);
                int like = Alike(kind);
                if (like == GoesOn || like == PastArrow ? !guest.Met : !host.Met) problems.Add("it met nothing");
                switch (like)
                {
                    case Ends:
                    case EndsAtShield:
                        if (guest.End.x - host.End.x > near) problems.Add("the guest's flew on");
                        if (host.End.x - guest.End.x > Near) problems.Add("the guest's ended too soon");
                        if (kind == Silent) Listen(host, guest, problems);
                        if (kind == EndsAtShield && host.Flashes != 1) problems.Add("the host's shield did not flash, so this shows nothing");
                        if (kind == EndsAtShield && guest.Flashes != 1) problems.Add($"{guest.Flashes} flashes on the guest's screen");
                        break;
                    case Riding:
                        if (guest.Farthest - host.Place.x < PastThePlace) problems.Add("the guest's was not past the place, so this shows nothing");
                        if (guest.Flashes != 0) problems.Add("the guest's was let go at the end of the dash");
                        if (host.Flashes != 0) problems.Add("the host's was let go too, so this shows nothing");
                        break;
                    case StrikeEnds:
                        if (Vector2.Distance(host.End, host.Place) < 2f * SameCorner) problems.Add("the host's did not fly on to its corner, so this shows nothing");
                        if (kind == StrikeWordFirst && !guest.Met) problems.Add("the guest's had passed its corner already, so this shows nothing");
                        if (Vector2.Distance(guest.End, host.End) > SameCorner) problems.Add($"they ended {Vector2.Distance(guest.End, host.End):F2} units apart");
                        break;
                    case Paused:
                        if (host.Flashes != 1) problems.Add("the blade did not take the host's, so this shows nothing");
                        if (!guest.Met || guest.Flashes < 0) problems.Add("the guest's was over before the word could be read, so this shows nothing");
                        else if (guest.Flashes > 0) problems.Add("the guest's struck once more");
                        if (Vector2.Distance(guest.End, host.End) > Near) problems.Add("the guest's did not end there");
                        break;
                    case RingAtShield:
                    case RingBoomerang:
                        if (host.Flashes != 1) problems.Add("the host's shield did not take it, so this shows nothing");
                        if (guest.Flashes != host.Flashes) problems.Add($"{guest.Flashes} rings on the guest's screen, {host.Flashes} on the host's");
                        if (kind == RingAtShield && Vector2.Distance(guest.End, host.End) > Near) problems.Add("the guest's did not end there");
                        if (kind == RingBoomerang && Vector2.Distance(guest.End, host.End) > Near) problems.Add("the guest's did not come back as the host's did");
                        break;
                    case GoesOn when kind == OwnStrikes:
                        // By the wound, not by the place: the knight had walked from 2.5 to 1.75 before it was held, and was struck 1.55 before its middle (2026-12-30_13-35-32).
                        bool struck = knight != null ? knight.health.CurrentHealthValue < whole : Mathf.Abs(host.End.x - (Middle.x + SomebodyAt)) <= Near;
                        if (!struck || host.End.x > Middle.x + SomebodyAt) problems.Add("the host's did not strike the one behind, so this shows nothing");
                        if (Vector2.Distance(guest.End, host.End) > Near) problems.Add("they did not end at the same place");
                        break;
                    case GoesOn:
                    case PastArrow:
                        if (host.End.x - guest.Place.x < Beyond) problems.Add("the host's did not fly on, so this shows nothing");
                        if (guest.End.x - guest.Place.x < Beyond) problems.Add("the guest's ended there");
                        if ((IsOwn(kind) || IsMissed(kind)) && Mathf.Abs(guest.End.x - host.End.x) > Near) problems.Add("they did not end at the same place");
                        break;
                    case ThrownBack:
                        if (host.End.x > host.Place.x) problems.Add("the host's was not thrown back");
                        if (guest.Farthest > host.Place.x + far) problems.Add("the guest's flew on");
                        if (guest.End.x > host.Place.x) problems.Add("the guest's did not come back");
                        if (IsOwn(kind) && Vector2.Distance(guest.End, host.End) > Near) problems.Add("they did not end at the same place");
                        break;
                }
            }
            Tell(kind, versus, problems, $"on the host {here}, on the guest {there}");
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "ShotsMeetTest", damage = 99999 });
            yield return Wait(1f);
        }

        private IEnumerator NumberStep(int kind, bool versus)
        {
            PlaceEverywhere(Wizard(0), Middle + 3f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), Middle + 3f * Vector2.left + 4f * Vector2.down);
            Order("arm", kind.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("not ready on both screens");
            Order("go", kind.ToString());
            yield return Within(CastSec, () => _numbers != "" && GuestSays() != "");
            string here = _numbers, there = GuestSays();
            if (here == "" || there == "") problems.Add("no shot came");
            else
            {
                string[] its = there.Split(':');
                // One screen may see two strokes of a relic where the other sees one yet, so only what both have must agree.
                string[] mine = here.Split(':')[0].Split('/'), others = its[0].Split('/');
                if (mine.Intersect(others).Count() != Math.Min(mine.Length, others.Length)) problems.Add("other numbers on the guest's screen");
                if (here.Split(':')[0].Split('/').Contains("0")) problems.Add("one without a number");
                if (_maker!.HostsMeets)
                {
                    string[] host = here.Split(':');
                    if (host[1] != _maker.Due) problems.Add("the host's did not meet it as planned, so this shows nothing");
                    if (its[1] != host[1]) problems.Add("the guest's went on otherwise");
                }
                else if (its[1] != "flies") problems.Add("the guest's ended by itself");
            }
            _maker?.TakeBack(Wizard(0));
            Tell(kind, versus, problems, $"on the host {here}, on the guest {there}");
            yield return Wait(1.5f);
        }

        // Both screens.
        private void ObeyNumber(string[] order, bool isNew, int kind)
        {
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _maker?.Clear();
                    _maker = new NumberedShots(kind - Numbered);
                    _numbers = _numbersSoFar = "";
                    _lightning = null;
                    _burst = null;
                    _lastSaid = "";
                    _cast = _fired = false;
                    _kind = kind;
                    if (Test.IsHostRole && _maker.IsCast) GiveArcana(kind);
                }
                var wizard = Wizard(0);
                if (!IsFree(wizard) || !IsFree(Wizard(Guest)) || _maker == null || !_maker.Prepare(wizard, Test.IsHostRole)) return;
                if (_maker.IsCast && PlayerConfigSync.ArcanaOf(wizard.assignedSkills[0]).Id != NumberedShots.Basic) return;
                Answer(order, "ready");
                return;
            }
            if (_maker == null || _numbers != "") return;
            if (isNew && !_maker.IsCast) _maker.Make(Wizard(0), Middle, int.Parse(order[0]));
            _cast = Test.IsHostRole && _maker.IsCast;
            if (_numbersSoFar != "")
            {
                FollowLightning(order);
                return;
            }
            var shots = _maker.New();
            if (shots.Count == 0) return;
            _cast = false;
            string numbers = string.Join("/", shots.Select(shot => AttackDice.SeedOf(shot).ToString(CultureInfo.InvariantCulture)).ToArray());
            if (_maker.HostsMeets)
            {
                _numbersSoFar = numbers;
                _lightning = shots[0];
                _born = Time.time;
                _hasMet = false;
                return;
            }
            bool ended = false;
            if (!Test.IsHostRole)
            {
                Meet(shots[0], true);
                ended = shots[0] == null || shots[0].flagForReset || !shots[0].gameObject.activeInHierarchy;
            }
            _numbers = numbers + (ended ? ":ended" : ":flies");
            Answer(order, _numbers);
        }

        private NumberedShots? _maker;
        private string _numbers = "", _numbersSoFar = "";
        private Projectile? _lightning;
        private string _lastSaid = "";
        private const float LightningMeetsSec = 0.3f, LightningSec = 1.2f;

        private void FollowLightning(string[] order)
        {
            float age = Time.time - _born;
            bool flies = _lightning != null && !_lightning.flagForReset && _lightning.gameObject.activeInHierarchy;
            if (flies) _lightning!.moveSpeed = NumberedShots.Speed;
            if (flies && Test.IsHostRole && !_hasMet && age >= LightningMeetsSec)
            {
                _hasMet = true;
                if (!_maker!.Loses) NumberedShots.MakeStrong(_lightning!);
                string before = NumberedShots.Says(_lightning);
                int strength = _maker!.Loses ? Strong : NumberedShots.Lost * NumberedShots.DamageOfOne(_lightning!);
                Meet(_lightning!, true, strength);
                Plugin.Log.LogInfo($"[AUTOTEST] note {_numbersSoFar} after {age:F2} s meets one of strength {strength}. Before: {before}. After: {NumberedShots.Says(_lightning)}");
            }
            if (flies) _lastSaid = NumberedShots.Says(_lightning);
            else if (_lastSaid != "")
            {
                Plugin.Log.LogInfo($"[AUTOTEST] note {_numbersSoFar} ended after {age:F2} s. The last time it flew: {_lastSaid}. Now: {NumberedShots.Says(_lightning)}");
                _lastSaid = "";
            }
            if (age < LightningSec) return;
            _numbers = _numbersSoFar + ":" + (flies ? $"flies {NumberedShots.StrikesLeft(_lightning!)}" : _maker!.EndedWith(_burst));
            if (_lightning != null) UnityEngine.Object.Destroy(_lightning.gameObject);
            Answer(order, _numbers);
        }

        private IEnumerator ShieldStep(int kind, bool versus)
        {
            Enemy? knight = null;
            if (kind == RelicShield) Wizard(0).inventory.AddItem(Relic, false, true);
            else
            {
                knight = Enemy.Spawn("EarthKnight", Middle + 4f * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                // It raises its shield by itself as soon as it sees a wizard. Made to raise one 1.5 s later, it had two, and the guest looked at the one that the host's
                // word did not break (2026-12-28_09-10-36). The game never comes to that: a shield lasts 4 s, the next may come after 7.
                yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
                yield return Within(1.5f, () => ShieldsOf(knight) > 0, orNot: "the test lets it raise one below, if it has none yet");
                string state = AttackMeetsProof.StateOf(knight, typeof(EarthKnight.EarthKnightReflectShieldState));
                if (ShieldsOf(knight) == 0 && state != "") knight.fsm.ChangeState(state, true);
            }
            Order("arm", kind.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("no shield on both screens");
            if (_shields != 1) problems.Add($"{_shields} shields on the host");
            Order("wear", kind.ToString());
            yield return Within(5f, () => GuestSays() != "");
            if (GuestSays() == "several") problems.Add("several shields on the guest");
            else if (GuestSays() != "stands") problems.Add("the guest's broke by itself");
            Order("break", kind.ToString());
            // The guest waits a second for this shot, which never comes.
            if (kind == RelicShield)
                NetManager.SendMsg(MsgType.ShotMet, ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.Reflected, Flight = ShotOfTheTest + 1, X = Middle.x, Y = Middle.y, Way = 1, Wizard = 0 }));
            if (_shield != null) _shield.availableReflectCount = 0;
            yield return Wait(0.5f);
            if (kind == RelicShield && GuestSays() == "broken") problems.Add("the guest's broke before the shot that it had to throw back was there");
            yield return Within(3f, () => HostSays("broken") && GuestSays() == "broken");
            if (!HostSays("broken")) problems.Add("the host's did not break");
            if (GuestSays() != "broken") problems.Add("the guest's did not break");
            if (kind == RelicShield)
            {
                Order("back", kind.ToString());
                yield return Within(ShieldSec + 3f, () => HostSays("ready") && GuestSays() == "ready");
                if (!HostSays("ready") || GuestSays() != "ready") problems.Add("it did not come back on both screens");
                Wizard(0).inventory.RemoveItem(Relic, true, false);
            }
            Tell(kind, versus, problems, "one shield");
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "ShotsMeetTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private IEnumerator BallStep(int kind, bool versus)
        {
            PlaceEverywhere(Wizard(0), Middle + (kind == BallFliesOn ? BallAt + WizardInItsWay : -3f) * Vector2.right);
            PlaceEverywhere(Wizard(Guest), Middle + 3f * Vector2.left + 4f * Vector2.down);
            Order("arm", kind.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("no ball on both screens");
            Order("go", kind.ToString());
            yield return Within(BallLifeSec + 2f, () => _ball == null && GuestSays() != "");
            string here = BallSays(), there = GuestSays(), right = kind == BallStays ? Quiet : Burst;
            if (kind == BallFliesOn)
            {
                string[] its = there.Split(':');
                float far = its.Length == 2 ? float.Parse(its[1], CultureInfo.InvariantCulture) : float.NaN;
                if (!_ballMetHim) problems.Add("it touched nobody on the host, so this shows nothing");
                if (_ballAt < WizardInItsWay + Beyond) problems.Add("the host's did not fly on, so this shows nothing");
                if (!(Mathf.Abs(far - _ballAt) <= Near)) problems.Add($"the host's burst {_ballAt:F2} from where it began, the guest's {far:F2}");
                here = here.Split(':')[0];
                there = its[0];
            }
            if (here != right) problems.Add($"the host's: {(here == "" ? "still there" : here)}");
            if (there != right) problems.Add($"the guest's: {(there == "" ? "still there" : there)}");
            Tell(kind, versus, problems, $"on the host {here}, on the guest {there}");
            yield return Wait(0.5f);
        }

        private void Tell(int kind, bool versus, List<string> problems, string detail) => Tell(NameOfStep(kind, versus), problems, detail);

        private void Tell(string name, List<string> problems, string detail)
        {
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
        }

        private static void Listen(Report host, Report guest, List<string> problems)
        {
            if (host.Blades != 1 || host.Blows != 0 || host.Pieces != 1)
                problems.Add($"the host heard the blade {host.Blades} times, the blow {host.Blows} times and {host.Pieces} boulders fall apart, so this shows nothing");
            if (Vector2.Distance(host.Blade, host.Place) < 2f * Near) problems.Add("the host's blade was at the boulder, so this shows nothing");
            if (guest.Blows != 0) problems.Add($"the guest heard the boulder's blow {guest.Blows} times");
            if (guest.Pieces != 1) problems.Add($"the guest heard {guest.Pieces} boulders fall apart");
            if (guest.Blades != 1) problems.Add($"the guest heard the blade {guest.Blades} times");
            else if (Vector2.Distance(host.Blade, guest.Blade) > SameSound) problems.Add($"the guest heard the blade {Vector2.Distance(host.Blade, guest.Blade):F2} units from where it is");
        }

        private const float SameSound = 0.1f;

        // What a screen says of its shot: where it ended, how far it came, and where it met something.
        private struct Report
        {
            public Vector2 End, Place;
            public float Farthest;
            public bool Met;
            public int Flashes; // of a shield that throws one back
            public Vector2 Blade; // where it was heard last
            public int Blades, Blows, Pieces; // how often each was heard, for taken-in-silence

            public static Report Of(string text)
            {
                var n = text.Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                return new Report { End = new Vector2(n[0], n[1]), Farthest = n[2], Met = n[3] > 0f, Place = new Vector2(n[4], n[5]), Flashes = (int)n[6],
                    Blade = new Vector2(n[7], n[8]), Blades = (int)n[9], Blows = (int)n[10], Pieces = (int)n[11] };
            }
        }

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // order: number, stage, which kind
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            int kind = int.Parse(order[2]);
            if (!IsDash(kind)) _wordWaits = false;
            // The guest's blade or shield goes when it takes its shot. If none came, it stood there and took one of a later step: the boomerang that was to make its partner (2026-12-30_19-30-13, O575).
            if (isNew && order[1] == "arm" && _shield != null && _shield.skillCategory == "ShotsMeetTest")
            {
                UnityEngine.Object.Destroy(_shield.gameObject);
                _shield = null;
            }
            if (kind == AtBirth)
            {
                ObeyBirth(order, isNew);
                return;
            }
            if (kind >= Numbered)
            {
                ObeyNumber(order, isNew, kind);
                return;
            }
            if (kind >= BallBursts && kind < EndsAtShield)
            {
                ObeyBall(order, isNew, kind);
                return;
            }
            if (kind >= RelicShield && kind < EndsAtShield)
            {
                ObeyShield(order, isNew, kind);
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew) Arm(kind);
                if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest)) || PlayerConfigSync.ArcanaOf(Wizard(CasterOf(kind)).assignedSkills[SlotOf(kind)]).Id != ArcanaOf(kind)) return;
                if (_shield != null && !Catches(_shield)) return;
                Wizard(CasterOf(kind)).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            _cast = Test.IsHostRole != IsOwn(kind) && !_fired;
            if (!_fired) _shot = Fired();
            if ((IsStrike(kind) || kind == Silent) && _shot != null && !_shot.gameObject.activeInHierarchy) _shot = null;
            if (_shot != null) Follow(_shot, kind);
            else if (_fired) _wordWaits = false;
            string says = Said();
            if (says == _said) return;
            _said = says;
            Answer(order, says);
        }

        private static bool Catches(ReflectShield shield) => shield.transform.Find("Reflect").GetComponent<CircleCollider2D>().enabled;

        private void Arm(int kind)
        {
            _maker?.Clear();
            _cast = _fired = _hasMet = _blewUp = _flew = _atWall = false;
            _flashes = 0;
            _heard.Clear();
            _letGo = false;
            _wordWaits = IsDash(kind) && !Test.IsHostRole;
            _standsSince = 0f;
            _pausing = null;
            _strikesAfter = 0;
            _read = _taken = false;
            _shot = null;
            _said = "";
            _farthest = float.MinValue;
            _kind = kind;
            if (IsRing(kind))
            {
                _ringAt = new GameObject("ShotsMeetTest");
                _ringAt.transform.position = Middle + (ShieldAt - 3f) * Vector2.right + RingAway * Vector2.up;
                _ringAt.transform.SetParent(Wizard(Guest).transform, true); // so it is his, though not around him
                _ring = UnityEngine.Object.Instantiate(ProjectileNegateShield.Prefab, _ringAt.transform.position, Quaternion.identity).GetComponent<ProjectileNegateShield>();
                _ring.Initialize("ShotsMeetTest", _ringAt.transform);
            }
            if (Test.IsHostRole != IsOwn(kind)) GiveArcana(kind);
            if (Test.IsHostRole == IsMissed(kind) || kind != ThrownBack && kind != OwnThrownBack && kind != EndsAtShield && kind != Silent && !IsDash(kind) && !IsMissed(kind)) return;
            // Of the wizard who does not cast, but it stays where it is.
            var other = Wizard(Guest - CasterOf(kind));
            _shieldAside = kind == EndsAtShield || kind == Silent || IsDash(kind);
            _shield = UnityEngine.Object.Instantiate(ReflectShield.Prefab, Middle + ((IsMissed(kind) ? MissedAfter + MissedShieldAhead : ShieldAt) - 3f) * Vector2.right + (_shieldAside ? 4f : 0f) * Vector2.up, Quaternion.identity).GetComponent<ReflectShield>();
            _shield.parentEntity = other;
            _shield.parentObject = other.gameObject;
            _shield.skillCategory = "ShotsMeetTest";
            _shield.useDuration = _shield.useReflectCount = false;
            if (!IsShield(kind) && IsMissed(kind) || IsDash(kind) || kind == Silent) _shield.GetComponentInChildren<NegateProjectiles>(true).reflect = false; // as a blade: it takes the shot away
        }

        // The blade or shield of the guest's own wizard takes the shot on this screen only. It counts only if the shot is out of sight or turned then.
        private bool IsTaken(Projectile shot, int kind)
        {
            Diagnostics.SyncRecorder.StepApart("the own blade or shield takes a shot on this screen only");
            Negates.Invoke(_shield!.GetComponentInChildren<NegateProjectiles>(true), new object[] { shot.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == shot.transform, "the shot's own collider") });
            UnityEngine.Object.Destroy(_shield!.gameObject); // it must not take it once more as it flies on
            _shield = null;
            return IsShield(kind) ? shot.moveVector.x < 0f : !shot.rigidbody2D.simulated || shot.forcedReturn;
        }

        private void GiveArcana(int kind)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, SlotOf(kind), new RunArcana { Id = ArcanaOf(kind) });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private Projectile? Fired()
        {
            var shot = (IsSpinner(_kind) ? SceneThings.All<AirSpinner>().Cast<Projectile>() : _kind == RingBoomerang ? SceneThings.All<EarthBoomerang>().Cast<Projectile>()
                : _kind == Silent ? SceneThings.All<Boulder>().Cast<Projectile>()
                : _kind == Riding ? SceneThings.All<WaterBallProjectile>().Cast<Projectile>()
                : IsStrike(_kind) ? SceneThings.All<LightningXStrike>().OrderBy(AttackDice.SeedOf).Cast<Projectile>()
                : _kind == Paused ? SceneThings.All<WindArcherChargedArrow>().OrderBy(a => a.transform.position.x).Cast<Projectile>() : SceneThings.All<Fireball>().Cast<Projectile>())
                .FirstOrDefault(s => s.enabled && ReferenceEquals(s.parentEntity, Wizard(CasterOf(_kind))));
            if (shot == null) return null;
            _fired = true;
            _start = _last = shot.transform.position;
            _born = Time.time;
            if (IsSpinner(_kind)) _start = _last = Vector2.zero;
            // Right in its way: it is thrown back from the middle of the shield. One 0.9 lower sent it up and away, not back (2026-12-28_09-10-36).
            if (_shield != null && !_shieldAside) _shield.transform.position = new Vector3(_shield.transform.position.x, _start.y, _shield.transform.position.z);
            if (_ringAt != null) UnityEngine.Object.Destroy(_ringAt, RingSec);
            return shot;
        }

        private void Follow(Projectile shot, int kind)
        {
            Vector2 at = IsSpinner(kind) ? UnitsForASecond * (Time.time - _born) * Vector2.right : (Vector2)shot.transform.position;
            // Where it blows up is its end, also if it was put there in that very frame: after the wait for the host's word its flight is often over, and nobody sees it fly again
            // (2026-12-29_22-31-51: read as ended at the blade, though it blew up 0.5 units from the host's). What moves after that is no flight.
            if (IsMissed(kind) && _blewUp) return;
            _flew |= shot.moveVector != Vector2.zero; // in its first frame it has no way yet
            _blewUp = _flew && shot.moveVector == Vector2.zero;
            _last = at;
            _farthest = Mathf.Max(_farthest, at.x);
            if (_hasMet && kind == OwnShieldWall && !_atWall && at.x <= _met.x - BackToWall)
            {
                _atWall = true; // as ProjectileWallDetector does it
                WallContacts.HitWall(shot, shot.wallCollider);
            }
            if (kind == Riding) return; // Rides does it
            if (kind == Paused)
            {
                FollowPause((WindArcherChargedArrow)shot, at);
                return;
            }
            if (_hasMet) return;
            if (kind == StrikeWordFirst && !Test.IsHostRole)
            {
                if (ShotsMeet.Corners((LightningXStrike)shot) != 0) return;
                _hasMet = true;
                _met = at;
                ShotsMeet.Hear(new ShotMet { Kind = ShotMetKind.EndsBright, Flight = AttackDice.SeedOf(shot), X = at.x, Y = at.y, Step = ShotMet.AtCorner(1) });
                return;
            }
            if (IsStrike(kind))
            {
                // Just past its first corner, so that it has the longest way to the next.
                if (!Test.IsHostRole || ShotsMeet.Corners((LightningXStrike)shot) != 1) return;
                _hasMet = true;
                _met = at;
                Meet(shot, true);
                return;
            }
            if (Alike(kind) == ThrownBack)
            {
                if (!Test.IsHostRole || shot.moveVector.x >= 0f) return;
                _hasMet = true;
                _met = at;
            }
            else if (Test.IsHostRole == (Alike(kind) != GoesOn && Alike(kind) != PastArrow) && at.x - _start.x >= (IsSpinner(kind) ? SpinnerMeetsAfter : IsMissed(kind) && kind != OwnBladeEarly ? MissedAfter : MeetsAfter))
            {
                if (IsMissed(kind))
                {
                    if (_shield == null || !IsTaken(shot, kind)) return;
                    _hasMet = true;
                    _met = at;
                    return;
                }
                _hasMet = true;
                _met = at;
                if (kind == Silent)
                {
                    Negates.Invoke(_shield!.GetComponentInChildren<NegateProjectiles>(true), new object[] { shot.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == shot.transform, "the boulder's own collider") });
                    return;
                }
                if (IsRing(kind))
                {
                    Negates.Invoke(_ring!.GetComponentInChildren<NegateProjectiles>(true), new object[] { shot.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == shot.transform, "the shot's own collider") });
                    return;
                }
                Meet(shot, Alike(kind) != PastArrow);
                if (kind == EndsAtShield) Negates.Invoke(_shield!.GetComponentInChildren<NegateProjectiles>(true), new object[] { shot.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == shot.transform, "the shot's own collider") });
            }
        }

        // It strikes three times more, 0.1 to 0.15 s apart. The guest may read the word only right after a strike: then it can be shown long before the next one is due.
        private void FollowPause(WindArcherChargedArrow arrow, Vector2 at)
        {
            if (!_hasMet)
            {
                if (at.x - _start.x < ArrowTakenAfter) return;
                _hasMet = true;
                _met = at;
                _pausing = arrow;
                ArcanaMeets.MeetsByWord(Catcher.ChargedArrow, arrow, Wizard(Guest));
                return;
            }
            if (Test.IsHostRole)
            {
                if (_taken) return;
                _taken = true; // one frame after it met somebody, so that the guest's has strikes left as the word comes
                Diagnostics.SyncRecorder.StepApart("a blade takes the arrow on this screen only");
                arrow.attackBox.gameObject.SetActive(true); // a blade meets it as it strikes
                Negates.Invoke(_shield!.GetComponentInChildren<NegateProjectiles>(true), new object[] { arrow.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == arrow.transform, "the arrow's own collider") });
            }
            else if (_wordWaits && ShotsMeet.WordIsHere && Time.time - _struckAt <= StruckSec)
            {
                _wordWaits = false;
                _read = true;
            }
        }

        private static void Flashes(ParticleEffect __instance) 
        {
            if (__instance.name.StartsWith("ReflectEffect", StringComparison.Ordinal) || __instance.name.StartsWith("IcicleBreakEffect", StringComparison.Ordinal)) _flashes++;
        }

        // With a stronger one of nobody, that only this screen has. A guest leaves the end to the host only if every screen knows both shots.
        private const int Strong = 99999;

        internal static void Meet(Projectile shot, bool numbered, int strength = Strong)
        {
            var other = UnityEngine.Object.Instantiate(Fireball.Prefab, shot.transform.position, Quaternion.identity).GetComponent<Projectile>();
            other.attackBox.atkInfo = new AttackInfo { skillID = "ShotsMeetTest", skillCategory = "ShotsMeetTest", damage = 999 };
            other.attackBox.gameObject.SetActive(true);
            other.destroyOnDisable = true;
            other.alwaysWinCollision = strength == Strong;
            AccessTools.Field(typeof(Projectile), "calculatedDamage").SetValue(other, strength); // a ball lightning asks only for that
            if (!NetManager.IsHost && numbered) AttackDice.Give(other, ShotOfTheTest);
            try { shot.HandleProjectileCollision(other.attackBox.GetComponentInChildren<Collider2D>(true)); }
            finally { UnityEngine.Object.Destroy(other.gameObject); }
        }

        // Where the shot of this step ended.
        private string Said() => !_fired || _shot != null ? None
            : string.Join(",", new[] { _last.x, _last.y, _farthest, _hasMet ? 1f : 0f, _met.x, _met.y, _kind == Riding ? _letGo ? 1f : 0f : _kind == Paused ? Test.IsHostRole ? _taken ? 1f : 0f : !_read ? -1f : _strikesAfter : _flashes,
                Heard(OfTheBlade).LastOrDefault().x, Heard(OfTheBlade).LastOrDefault().y, Heard(OfTheBlade).Count, Heard(Blow).Count, Heard(InPieces).Count }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private void ObeyBall(string[] order, bool isNew, int kind)
        {
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _ballTouched = _ballMetHim = false;
                    _ballFliesOn = kind == BallFliesOn;
                    _ballAt = 0f;
                    _arrows = 0;
                    _ball = UnityEngine.Object.Instantiate(WindArrowBall.Prefab, Middle + BallAt * Vector2.right, Quaternion.identity).GetComponent<WindArrowBall>();
                    _ball.parentEntity = Wizard(Guest);
                    _ball.parentObject = Wizard(Guest).gameObject;
                    _ball.attackBox.SetAttackInfo(Enemy.globalEnemySkillCategory, BallSkill, 1, false);
                    _ball.moveVector = Vector2.right;
                    _ball.moveSpeed = _ballFliesOn ? BallSpeed : 0f;
                    _ball.flyTime = BallFliesSec;
                    _ball.lifeTime = BallLifeSec;
                    _ball.destroyOnDisable = true;
                    int seed = BallOfTheTest + int.Parse(order[0]);
                    AttackDice.Give(_ball, seed); // the same on both screens, and another one in each step
                    if (kind == BallWordFirst && !Test.IsHostRole) ArrowBalls.Hear(new ShotMet { Kind = ShotMetKind.Bursts, Flight = seed, X = _ball.transform.position.x, Y = _ball.transform.position.y });
                }
                FollowBall();
                if (_ball != null && BallStands(_ball)) Answer(order, "ready");
                return;
            }
            if (isNew) _ballGo = Time.time;
            FollowBall();
            if (_ball != null)
            {
                float touch = !Test.IsHostRole ? kind == BallBursts ? float.MaxValue : FirstTouch : kind == BallStays ? float.MaxValue : SecondTouch;
                if (!_ballTouched && Time.time - _ballGo >= touch)
                {
                    _ballTouched = true;
                    ShootAt(_ball);
                }
            }
            _arrows = Math.Max(_arrows, SceneThings.All<Projectile>().Count(p => !(p is WindArrowBall) && AttackDice.SeedOf(p) != 0 && p.attackBox?.atkInfo?.skillID == BallSkill));
            string says = BallSays();
            if (says != "") Answer(order, says);
        }

        private static readonly AccessTools.FieldRef<WindArrowBall, bool> BallStands = AccessTools.FieldRefAccess<WindArrowBall, bool>("isStopped");

        private bool _ballFliesOn;

        private void FollowBall()
        {
            if (_ball == null) return;
            _ballAt = _ball.transform.position.x - Middle.x - BallAt;
            _ballMetHim |= _ball.flagForReset; // the game marks it at the first that it touches
        }

        // The game destroys a ball at the end of the frame in which it lets its arrows go.
        private string BallSays() => _ball != null ? "" : (_arrows >= Enough ? Burst : Quiet)
            + (_ballFliesOn ? ":" + _ballAt.ToString("F2", CultureInfo.InvariantCulture) : "");

        private static void ShootAt(WindArrowBall ball)
        {
            var arrow = UnityEngine.Object.Instantiate(Fireball.Prefab, ball.transform.position, Quaternion.identity).GetComponent<Projectile>();
            arrow.attackBox.atkInfo = new AttackInfo(ball.attackBox.atkInfo);
            arrow.attackBox.gameObject.SetActive(true);
            arrow.destroyOnDisable = true;
            try { ball.HandleProjectileCollision(arrow.attackBox.GetComponentInChildren<Collider2D>(true)); }
            finally { if (arrow != null) UnityEngine.Object.Destroy(arrow.gameObject); }
        }

        private void ObeyShield(string[] order, bool isNew, int kind)
        {
            switch (order[1])
            {
                case "arm":
                    if (isNew) _shield = null;
                    if (_shield == null)
                        _shield = Shields(kind).FirstOrDefault();
                    if (_shield == null || !Catches(_shield)) return;
                    _shields = Shields(kind).Count();
                    _shield.refreshTime = ShieldSec;
                    _shield.useDuration = false; // that of the knight lasts 4 s
                    Answer(order, "ready");
                    break;
                case "wear":
                    if (Test.IsHostRole) return;
                    if (isNew)
                    {
                        Diagnostics.SyncRecorder.StepApart("the shield has taken more blows");
                        for (int i = 0; i < Extra && _shield != null; i++) Hit.Invoke(_shield, new object?[] { null, null });
                        _pressAt = Time.unscaledTime + 0.5f;
                    }
                    if (Time.unscaledTime >= _pressAt) Answer(order, _shields != 1 ? "several" : Stands ? "stands" : "broken");
                    break;
                case "break":
                    if (!Stands) Answer(order, "broken");
                    break;
                case "back":
                    if (Stands) Answer(order, "ready");
                    break;
            }
        }

        private IEnumerable<ReflectShield> Shields(int kind) => SceneThings.All<ReflectShield>().Where(s => !IsBroken(s) && !IsOver(s)
            && (kind == RelicShield ? ReferenceEquals(s.parentEntity, Wizard(0)) : s.parentEntity is EarthKnight));

        private static int ShieldsOf(Entity owner) => SceneThings.All<ReflectShield>().Count(s => ReferenceEquals(s.parentEntity, owner));

        private bool Stands => _shield != null && !IsBroken(_shield) && !IsOver(_shield);

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            string button = "Skill" + SlotOf(_kind);
            if (IsDash(_kind) && (_cast || _held)) state.MoveVector = Vector2.right; // a dash goes where he walks
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(button);
            }
            else if (_held) state.HeldButtons.Add(button);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + HoldSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        public override Func<IEnumerable<string>> StepNames => () => Enumerable.Range(0, Names.Length).SelectMany(kind => new[] { false, true }.Select(versus => NameOfStep(kind, versus)))
            .Concat(new[] { false, true }.Select(NameOfBirth));

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int steps = Enumerable.Range(0, Names.Length).Sum(kind => new[] { false, true }.Count(versus => Test.Wants(NameOfStep(kind, versus))));
            steps += new[] { false, true }.Count(versus => Test.Wants(NameOfBirth(versus)));
            steps *= Test.Times;
            if (_done == steps) Test.Pass("all-tried", $"{_done} steps");
            else Test.Fail("all-tried", $"{_done} steps of {steps}");
        }
    }
}
#endif
