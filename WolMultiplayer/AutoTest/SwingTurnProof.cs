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
    // swing-turn          in the hub
    // swing-turn-versus   in the arena
    // Both players hold the button of Shock Touch, which swings again and again, and turn round right after each swing of their own
    // wizard has begun. On the other screen that swing begins a moment later, when the player already aims the other way. It must
    // strike the way it did on the player's own screen, or it is seen on one side and hurts on the other.
    // In the last two series they turn by one degree only, across a diagonal: there the wizard's picture goes from its side to its back.
    //
    // Then the same once more with Shock Dragon, which goes on as long as its button is down (every-cast-the-same-way, cast-after-each).
    // Without the fix: in SwingWays.cs let CastBegun begin with "return;". Expected then: both every-cast checks fail, nothing else.
    //
    // Then a dash, and then a volley (Fire Arc), pressed in the middle of a Shock Dragon and held until the dragon lets them go. The player turns
    // round, with the stick and the aim, as soon as it has begun (every-dash-the-same-way, every-first-shot-the-same-way).
    // Without the fix: in SwingWays.cs let CastBegins begin with "if (__instance is Player.BaseDashState || __instance is
    // Player.ProjectileChainAttackState) return;" and in HeldCasts.cs Waits with "return false;". Expected then: these four checks fail, nothing else.
    //
    // Then the same with a Flame Swirl, which begins past the game's common method (every-swirl-the-same-way).
    // Without the fix: in SwingWays.cs let PatchParts begin with "yield break;". Expected then: both every-swirl checks and those of the four arcana below fail, nothing else.
    // Every other swirl is pressed exactly 64 inputs, or twice that, after the one before (swirls-64-inputs-later): with 64 names it had the same name, and nobody heard its way.
    // Without the fix: in Network/ToldSwings.cs let NameOf return only the lowest byte, of press * 11 + blow * 29 + count. Expected then: both every-swirl checks fail, nothing else.
    //
    // A copy can go straight from its swirl into the next dragon, though the player's own wizard stood for a frame between them. The arcana are made ready again there too
    // (swirls-out-of-the-dragon): only one that stood got them back, so the copy's next swirl was not ready in the dragon and came up to 0.15 s later, out of a stand
    // (swing-turn-versus 2026-12-29_23-15-34, 105.5 s; swing-turn 23-53-45, 106.2 s: a dragon's strike and a stand on the guest alone).
    // The same for the four arcana that begin by themselves (swing-turn 2026-12-30_06-14-23, 143.0 s).
    // Without the fix: let DragonBegins leave out the line with ResetCooldowns. Expected then: swirls-out-of-the-dragon fails if a copy went straight on (47 of 79 did), nothing else.
    // And these arcana themselves (every-<arcana>-the-same-way, and -on-the-guest): they begin without the OnEnter of all others.
    // Without the fix: in SwingWays.cs leave BeginThemselves empty. Expected then: these eight checks and both every-swirl checks fail, nothing else.
    //
    // Then the volley once more, by the guest alone, and the host's time goes slower while the dragon lasts there, as in the signature of another player (volley-late): the
    // host's copy begins the volley more than half a second after the word of its way (every-late-shot-the-same-way, late-shots-were-late).
    // Without the fix: in Network/NetManager.cs let AimMs return NowMs. Expected then: every-late-shot-the-same-way fails, nothing else.
    //
    // Then the swings once more, by the guest alone, whose game stands still for a moment in each series (hitch): the host's copy is then ahead of it
    // (every-swing-after-a-hitch, swings-waited).
    // Without the fix: in Network/SwingPatience.cs let Waits return false. Expected then: these two checks fail, nothing else.
    //
    // Then both wizards are stunned, and the guest gets no news of it, as after a break in the line (blow-lost). A moment later it knows the numbers of both blows all the same
    // (lost-blow-is-told), and the swings go the same way (every-swing-after-a-lost-blow): the number is in the name by which a swing is known.
    // Without the fix: in Network/HitNews.cs let ToTell return null. Expected then: these three checks fail, nothing else.
    //
    // Then once more, and the guest's wizard stays in its second swing until its player lets go (letgo), while its inputs go on, as with frames so long that the game's time
    // falls behind: the host's copy must not make the swing that the guest's wizard never came to (no-swing-after-letting-go, swings-waited-for-letting-go).
    // A standstill would not do: while nothing is heard the copy waits anyway (SwingPatience.SilentSec, late-release-stall).
    // Without the fix: in Network/SwingPatience.cs let BehindSec be WaitSec. Expected then: no-swing-after-letting-go fails, nothing else.
    //
    // Without the fix: in Network/ToldSwings.cs let ToldSwings.Hear begin with "return;".
    // Expected then: every-swing-the-same-way fails on the host and turned-after-each passes.
    // Without the look: in Network/CopyFacing.cs let LooksAlike return true. Expected then: the same, by the last two series alone.
    //
    // Then, in co-op in the wide room of the ice boss, two arcana that ask for the aim again in the middle of a cast (AimReadSync):
    //   drill       an empowered Earth Drill; its player turns round in the first dash. That of the guest goes the way that its own game took, on both screens
    //               (StepWays.cs). Without that: let AsTold begin with "return way;" and SecondDrillMayGo with "return true;". Expected then: aim-drill-guest fails, "was turned"
    //   leap        Earth Jump, one leap
    //   leap-stays  the same; the guest's game asks when the player aims nowhere, so it would stay on the spot
    //   leap-close  the same with the player's mouse pointer close to the wizard: the leap stays on the spot, on both screens
    //   leaps       Earth Jump as the signature: three leaps; its player turns round in the first
    // Whether a turn falls between the two screens' questions is chance. So the guest's game gets another answer here to exactly these
    // questions, the opposite way or none, as if the aim had been there at that moment. The host's gets the real one.
    //   aim-<case>-<caster>  both screens drilled the same way, or leapt the same way and far, landed at the same place and looked the
    //                        same way, though the guest's game had been told another aim
    // The recordings end before these cases; the checks compare them.
    // Without the fix: in AimReadSync.cs let Patch begin with "return;". Expected then: the checks of the leaps fail, nothing else (the drills go by StepWays.cs).
    [Scenario("swing-turn")]
    [Scenario("swing-turn-versus")]
    internal sealed class SwingTurnProof : SweepSession, IAutoTestScenario
    {
        private const string Arcana = "ShockTouchBasic";
        private const int Series = 8, SteepFrom = 6, SwingsEach = 5;
        private const float LimitSec = 60f, SettleSec = 1f, PauseSec = 0.6f;

        private bool _go, _down;
        private int _series, _begun;
        private float _nextAt;
        private int _seenCasts;
        // Of each wizard: the press, and for each swing that struck since the side to which the wizard looked: U, R, D or L.
        private readonly Dictionary<ushort, string>[] _struck = { new Dictionary<ushort, string>(), new Dictionary<ushort, string>() };
        private string _guestSaid = "", _hostCasts = "", _guestCasts = "", _hostSwings = "";
        private const string HeldArcana = "UseShockDragon", HeldStage = "held";
        private const string SwingStage = "go", DashStage = "dash", VolleyStage = "volley", LateStage = "volley-late", SwirlStage = "swirl", HitchStage = "hitch", LetGoStage = "letgo", Volley = "ShootFireArc", Swirl = "UseFlameSwirl";
        private const int DashSkill = 1, VolleySkill = 3;
        private const float IntoCastSec = 0.05f, OnSec = 0.1f; // the press comes so long after the dragon began; the button goes up so long after the turn
        private readonly Dictionary<string, string[]> _through = new Dictionary<string, string[]>(); // stage: what the host saw, what the guest said
        private bool Through => _skill == DashSkill || _skill == VolleySkill;
        private const float SlowSec = 1.2f, SlowPace = 0.2f, LateSec = 0.5f, LatePauseSec = 2.5f;
        private const int HitchMs = 130;
        private const int LetGoMs = 480; // longer than SwingPatience.WaitSec and a swing, shorter than BehindSec and a swing
        private const float LetGoLimitSec = 30f; // eight series of 1.5 s
        private float _letGoAt;       // guest: when the button goes up, in letgo
        private bool Hitches => _stage == HitchStage || _stage == LetGoStage;
        private int _waitedLetGo;     // host: the same as _waited, in letgo
        private bool _stood;          // the guest's game has stood still in this series
        private int _waited;          // host: swings of the guest's wizard that waited for their way
        private string _held = Volley; // the arcana on VolleySkill
        private bool _late, _slowed;  // the stage volley-late; the host's time was slowed for this dragon
        private ulong _word;           // host: the name of the guest's last cast, and since when it is here
        private float _wordAt;
        private int _lateOnes;        // volleys that began so long after it
        private float _dragonAt, _heldAt, _turnedAt;
        private readonly bool[] _swirled = new bool[NetManager.MaxSlots], _straight = new bool[NetManager.MaxSlots]; // of each wizard here: no stand since its swirl or other arcana held through the dragon; its dragon began so
        private int _straightOnes, _stoodFirst; // dragons that began straight out of a swirl; those that ended in a stand and not in the next swirl
        // A game that stands still for long plays less than the other: the host's swallowed a whole swirl, its next dragon was the player's last one and ended in a stand on both screens
        // (swing-turn-versus 2026-12-30_00-51-35, 1.9 s at 113.2 s), and a leap on the guest was over before the host's word could come (swing-turn 00-47-31, 1.8 s).
        private const float LongStandSec = 0.3f;
        private readonly float[] _swirledAt = new float[NetManager.MaxSlots];
        private float _lookedAt, _stoodUntil, _stoodFor; // by the real clock
        private int _afterStand; // dragons that are not counted for it

        private void WatchTheClock()
        {
            float now = Time.realtimeSinceStartup;
            if (_lookedAt > 0f && now - _lookedAt > LongStandSec)
            {
                _stoodUntil = now;
                _stoodFor = now - _lookedAt;
            }
            _lookedAt = now;
        }
        private Vector2 _side;
        private int _skill; // whose button is held
        private string _stage = "";

        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Drill = "drill", OneLeap = "leap", LeapStays = "leap-stays", LeapClose = "leap-close", Leaps = "leaps";
        private const int Slot = 2, Tries = 3;
        private const float Lane = 9.5f, LaneRadius = 0.8f;            // one dash of the drill is 8.4 long
        private const float ReadySec = 8f, CastSec = 6f, TurnAfterSec = 0.15f, TapSec = 0.1f, RetrySec = 1f, NearEnough = 0.7f;
        private const float PointerClose = 1f, OnTheSpot = 0.5f;        // the game's limit is 2.24
        private const float SameWay = 15f, SameTravel = 30f;           // degrees
        private const float SameLeap = 1f, SameLanding = 1.5f;         // a leap the other way or on the spot ends at least 4.5 away
        private static readonly AccessTools.FieldRef<Player.UseEarthDrill, Vector2> DrillWay = AccessTools.FieldRefAccess<Player.UseEarthDrill, Vector2>("drillVector");
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, Vector2> LeapFrom = AccessTools.FieldRefAccess<Player.BaseJumpState, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, ThrownItem> LeapThrow = AccessTools.FieldRefAccess<Player.BaseJumpState, ThrownItem>("parentThrow");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> LeapTo = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");

        // One second dash or one leap, as this screen showed it.
        private struct Move
        {
            internal Vector2 Asked; // the answer to the question for the aim
            internal Vector2 Way;   // of the drill, or from the take-off to where the leap goes
            internal Vector2 End;   // how far the second dash came, or where the leap landed
            internal string Looks;

            public override string ToString() => string.Join(",", new[] { Asked.x, Asked.y, Way.x, Way.y, End.x, End.y }
                .Select(n => n.ToString("0.##", CultureInfo.InvariantCulture)).Concat(new[] { Looks }).ToArray());

            internal static Move Read(string text)
            {
                string[] parts = text.Split(',');
                var n = parts.Take(6).Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray();
                return new Move { Asked = new Vector2(n[0], n[1]), Way = new Vector2(n[2], n[3]), End = new Vector2(n[4], n[5]), Looks = parts[6] };
            }
        }

        private static SwingTurnProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("SwingTurn", true, 0);
        private readonly List<Move> _moves = new List<Move>();
        private BossRoomEventHandler? _room;
        private Vector2 _from, _way, _aside;    // host: where the caster begins, the way of its first aim, where the other one stands
        private string _case = "";              // "" = none
        private int _caster;
        private bool _watching, _pressed;
        private Vector2 _aim, _asked, _dashFrom;
        private Player? _asks;                  // its game asks for the aim again right now
        private float _pressAt, _releaseAt, _enteredAt;

        public SwingTurnProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            SwingWays.OnStrike = (slot, way) =>
            {
                if (_go && _skill == 0) NoteWay(slot);
            };
            InputCapture.SetScriptedProvider(Poll);
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "ExecuteSkill"), prefix: Mine(nameof(GoesOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnExit"), prefix: Mine(nameof(DashEnds)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileChainAttackState), "HandleHoldButton"),
                prefix: Mine(nameof(BeforeFirst)), postfix: Mine(nameof(AfterFirst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlameSwirl), "StartFlameSwirl"), prefix: Mine(nameof(SwirlBegins)));
            foreach (string arcana in Beginners)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(Player), arcana), "OnEnter"),
                    postfix: new HarmonyMethod(typeof(SwingTurnProof), nameof(HasBegun)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockDragon), "OnEnter"), prefix: Mine(nameof(DragonBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "HandleWallCollision"), prefix: Mine(nameof(MeetsWalls)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthDrill), "OnEnterVars"),
                prefix: Mine(nameof(DrillAsks)), finalizer: Mine(nameof(Asked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthDrill), "OnExit"), prefix: Mine(nameof(DrillEnds)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthJump), "OnEnter"),
                prefix: Mine(nameof(LeapAsks)), finalizer: Mine(nameof(Asked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthJump), "OnLanding"), prefix: Mine(nameof(LeapLands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosInputDevice), "GetAimVector"),
                postfix: new HarmonyMethod(typeof(SwingTurnProof), nameof(Answers)) { priority = Priority.Last });
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            yield return Stage(SwingStage, LimitSec, () => _series >= Series, SettleSec);
            _guestSaid = GuestSays();
            _hostSwings = Seen();
            yield return Stage(HeldStage, 2f * LimitSec, () => _skill == Slot && _series >= Series, SettleSec);
            _guestCasts = GuestSays();
            _hostCasts = Seen();
            foreach (string stage in new[] { DashStage, VolleyStage, SwirlStage }.Concat(Beginners))
            {
                if (stage == DashStage) yield return AwayFromCorners();
                yield return Stage(stage, LimitSec, () => _stage == stage && _series >= Series, SettleSec);
                _through[stage] = new[] { Seen(), GuestSays() };
                if (stage == SwirlStage && !Versus && !StandClear()) Test.Fail("clear-lanes", "no two lanes beside each other without a practice enemy near them"); // for the Beginners
            }
            yield return Stage(LateStage, LimitSec, () => _late, SettleSec + SlowSec);
            _through[LateStage] = new[] { Seen(), GuestSays() };
            yield return Stage(HitchStage, LimitSec, () => _stage == HitchStage, SettleSec);
            _through[HitchStage] = new[] { Seen(), GuestSays() };
            _waited = SwingWays.Waited - _waitedBefore;
            yield return LoseABlow();
            yield return Stage(LostStage, LimitSec, () => _stage == LostStage && _series >= Series, SettleSec);
            _through[LostStage] = new[] { Seen(), GuestSays() };
            int beforeLetGo = SwingWays.Waited;
            Order(LetGoStage);
            yield return Within(LetGoLimitSec, () => _stage == LetGoStage && GuestSays().StartsWith(Series + ";", StringComparison.Ordinal));
            yield return Wait(SettleSec);
            _through[LetGoStage] = new[] { Seen(), GuestSays() };
            _waitedLetGo = SwingWays.Waited - beforeLetGo;
            if (!Versus) yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => AllFree);
            if (!FindLane())
            {
                Test.Fail("lane", "no free ground for a drill");
                yield break;
            }
            foreach (string one in new[] { Drill, OneLeap, LeapStays, LeapClose, Leaps })
                foreach (int caster in new[] { 0, Guest }) yield return TryAim(one, caster);
        }

        private const string LoseStage = "blow-lost", LostStage = "after-a-lost-blow";

        private static string Blows() => WizardHitSync.LastBlow(0) + " " + WizardHitSync.LastBlow(Guest);

        private static void Stun(int slot)
        {
            Player whom = Wizard(slot), by = Wizard(1 - slot);
            whom.health.invulnerable = false;
            whom.health.TakeDamage(new AttackInfo { skillID = "SwingTurnTest", skillCategory = by.skillCategory, damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
                entity = by, attackerPosition = by.transform.position, targetPosition = whom.transform.position }, by, false);
        }

        private IEnumerator LoseABlow()
        {
            Order(LoseStage);
            yield return Until("the guest loses blows", 20f, () => GuestSays() != "" && AllFree);
            string was = GuestSays();
            foreach (int slot in new[] { 0, Guest })
            {
                ushort before = WizardHitSync.LastBlow(slot);
                for (int tries = 0; tries < 5 && WizardHitSync.LastBlow(slot) == before; tries++)
                {
                    Stun(slot);
                    yield return Wait(0.5f);
                }
                Check("blow-put-" + NameOf(slot), WizardHitSync.LastBlow(slot) != before, $"number {before} before, {WizardHitSync.LastBlow(slot)} now");
            }
            yield return Within(HitNews.TellSec + 2f, () => GuestSays() == Blows());
            Check("lost-blow-is-told", GuestSays() == Blows(), $"the last blows of both wizards: {Blows()} here, {GuestSays()} on the guest, {was} there before");
            yield return Until("wizards-free", 30f, () => AllFree);
        }

        // Both games stood still for 7 s in the hitch stage of swing-turn-versus 2026-12-30_00-48-33, as the computer was full. The host then does not carry out presses from before
        // that (PressQueue.AllAreOld), the guest's one swing was for nothing, and its list had one beginning more. A stage with such a standstill is played again; the
        // last try counts whatever happened. Shorter ones the mod has to bear, and those that the stage makes on purpose do not count.
        private const float CutSec = 1.5f; // the host lets go of presses after 2 s
        private const int StageTries = 3;
        private int _waitedBefore;

        private IEnumerator Stage(string stage, float limit, Func<bool> hostIsOver, float settle)
        {
            for (int tries = 1; ; tries++)
            {
                var games = LaneLink.HeldUp.Begin(Time.unscaledTime, 0f);
                _waitedBefore = SwingWays.Waited;
                Order(stage);
                yield return Within(limit, () => hostIsOver() && GuestSays().StartsWith(Series + ";", StringComparison.Ordinal));
                yield return Wait(settle);
                float still = games.Longest(Time.unscaledTime);
                if (still < CutSec || tries >= StageTries) yield break;
                Test.Note("standstill", $"a game stood still for {still:F1} s in {stage}, try {tries}: once more");
            }
        }

        // -- The aim that is asked for again -----------------------------------------------------

        private static HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(SwingTurnProof), name);
        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));
        private static int MovesOf(string one) => one == Leaps ? 3 : 1;
        private static RunArcana ArcanaFor(string one) => new RunArcana
        {
            Id = one == Drill ? "UseEarthDrill" : "UseEarthJump",
            Upgraded = one == Drill || one == Leaps,
            Signature = one == Leaps,
        };

        // Free ground for the dash and its way back, and behind its beginning a place for the other wizard.
        private const float BodyRadius = 0.35f, DashReach = 12f, BesideDash = 0.4f, EvenWall = 0.05f;

        // The dashes go up and down until a wall stops them. At x = 2.0 a doorway of that room begins in the wall: 0.02 units further left the guest's own wizard slid through its
        // corner, 2.2 units on, and was led back 0.35 s later (2026-12-30_07-02-15, 71.1 s). Where the swings before had left it was chance.
        private IEnumerator AwayFromCorners()
        {
            yield return Until("wizards-free", 30f, () => AllFree);
            foreach (int slot in new[] { 0, Guest })
            {
                Vector2 at = Wizard(slot).transform.position;
                bool found = false;
                for (float away = 0f; away <= 4f && !found; away += 0.5f)
                    foreach (float side in new[] { away, -away })
                    {
                        Vector2 to = at + side * Vector2.right;
                        if (found || side != 0f && !IsFreeWay(at, to, BodyRadius) || !IsEven(to, Vector2.up) || !IsEven(to, Vector2.down)) continue;
                        found = true;
                        PlaceEverywhere(Wizard(slot), to);
                    }
                Test.Note("dash-place", $"{NameOf(slot)} from {at} to {(found ? Wizard(slot).transform.position.ToString() : "nowhere: no even wall near it")}");
            }
            yield return Wait(SettleSec);
        }

        private static bool IsEven(Vector2 from, Vector2 way)
        {
            float Reach(float aside)
            {
                var wall = Physics2D.CircleCast(from + aside * Vector2.right, BodyRadius, way, DashReach, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit);
                return wall.collider == null ? DashReach : wall.distance;
            }
            float middle = Reach(0f);
            return Mathf.Abs(Reach(-BesideDash) - middle) < EvenWall && Mathf.Abs(Reach(BesideDash) - middle) < EvenWall;
        }

        private bool FindLane()
        {
            int blocking = ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit;
            var arena = Versus ? PvpMatchEnd.Controller : null;
            Vector2 middle = arena != null ? 0.5f * (VersusPlaces.Of(arena, 0) + VersusPlaces.Of(arena, Guest))
                : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
            for (float away = 0f; away <= 9f; away += 1.5f)
                for (int from = 0; from < 360; from += 30)
                {
                    _from = middle + Turned(Vector2.right, from) * away;
                    if (!IsFreeWay(middle, _from, 0.1f) || Physics2D.OverlapCircle(_from, LaneRadius, blocking) != null) continue;
                    for (int angle = 0; angle < 360; angle += 30)
                    {
                        _way = Turned(Vector2.right, angle);
                        if (!IsFreeWay(_from, _from + Lane * _way, LaneRadius)) continue;
                        for (int behind = 90; behind <= 270; behind += 30)
                        {
                            _aside = _from + 5f * Turned(_way, behind);
                            if (IsFreeWay(_from, _aside, 0.5f)) return true;
                        }
                    }
                }
            return false;
        }

        private static Vector2 Turned(Vector2 way, float degrees) => Quaternion.Euler(0f, 0f, degrees) * way;

        private static bool IsFreeWay(Vector2 from, Vector2 to, float radius) => Physics2D.CircleCast(from, radius, to - from, Vector2.Distance(from, to),
            ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        private IEnumerator TryAim(string one, int caster)
        {
            string name = $"aim-{one}-{NameOf(caster)}", seen = "", nothing = "";
            for (int i = 0; i < Tries; i++)
            {
                yield return Until("wizards-free", 30f, () => AllFree);
                PlaceEverywhere(Wizard(caster), _from);
                PlaceEverywhere(Wizard(1 - caster), _aside);
                string[] what = { one, caster.ToString(), Text(_from.x), Text(_from.y), Text(_way.x), Text(_way.y), Say.Placed[Guest].ToString() };
                Order("arm", what);
                yield return Within(ReadySec, () =>
                {
                    foreach (int slot in new[] { 0, Guest }) Wizard(slot).OverdriveProgress = one == Leaps && slot == caster ? 100f : 0f;
                    return HostSays("ready") && GuestSays() == "ready";
                });
                bool ready = HostSays("ready") && GuestSays() == "ready";
                int put = AimReadSync.Put;
                float cast = Time.realtimeSinceStartup;
                Order("cast", what);
                yield return Within(CastSec, () => _moves.Count >= MovesOf(one) && GuestSays().Split(';').Length > MovesOf(one));
                yield return Wait(0.3f);
                string[] there = GuestSays().Split(';');
                Move[] host = _moves.ToArray(), guest = there.Skip(1).Select(Move.Read).ToArray();
                seen = $"asked, way, end, looks: host {Moves(host)}, guest {Moves(guest)}, put right {(there[0] == "" ? "?" : there[0])} so far{(ready ? "" : ", not ready")}";
                nothing = _stoodUntil > cast ? $"the host's game stood still for {_stoodFor:F1} s" : ProvesNothing(one, caster, host, guest);
                if (nothing != "")
                {
                    Test.Note(name, $"once more: {nothing}; {seen}");
                    if (i < Tries - 1) Test.Moments.Forget();
                    continue;
                }
                string wrong = "";
                for (int n = 0; n < host.Length; n++) wrong += Apart(one, host[n], guest[n]);
                if (one == Drill && caster == Guest && Vector2.Angle(guest[0].Asked, guest[0].Way) > SameWay) wrong += "the player's own drill was turned; ";
                Check(name, wrong == "", wrong + seen);
                yield break;
            }
            Check(name, false, $"not tested: {nothing}; {seen}");
        }

        // Only if the guest's game was told another aim than the host's wizard took.
        private static string ProvesNothing(string one, int caster, Move[] host, Move[] guest)
        {
            int wanted = MovesOf(one);
            if (host.Length != wanted || guest.Length != wanted) return $"{host.Length} moves on the host and {guest.Length} on the guest instead of {wanted}";
            for (int n = 0; n < wanted; n++)
            {
                if (one == LeapClose) continue; // it need not differ: Apart wants both on the spot
                // The player's own screen tells the way of a leap that comes without a press, so the host takes the guest's other aim itself: that is what is wanted, and Apart compares.
                // So with the second dash of a drill. There the host's own aim has to be another, or its wizard went that way by itself.
                bool told = caster == Guest && (one == Leaps && n > 0 || one == Drill);
                if (one == Drill && caster == Guest && Vector2.Angle(guest[n].Asked, host[n].Asked) < 90f) return "both screens were told the same aim";
                if (one != Drill && host[n].Way.magnitude < 2f) return "the host's wizard leapt nowhere";
                if (!told && (one == LeapStays ? guest[n].Asked != Vector2.zero : Vector2.Angle(guest[n].Asked, host[n].Way) < 90f)) return "both screens were told the same aim";
            }
            return "";
        }

        private static string Apart(string one, Move host, Move guest)
        {
            string wrong = "";
            if (one == Drill)
            {
                if (Vector2.Angle(host.Way, guest.Way) > SameWay) wrong += "drilled another way; ";
                if (Vector2.Angle(host.End, guest.End) > SameTravel) wrong += "moved another way; ";
            }
            else
            {
                if (one == LeapClose && host.Way.magnitude > OnTheSpot) wrong += "leapt away on the host; ";
                if (one == LeapClose && guest.Way.magnitude > OnTheSpot) wrong += "leapt away on the guest; ";
                if (Vector2.Distance(host.Way, guest.Way) > SameLeap) wrong += "leapt elsewhere; ";
                if (Vector2.Distance(host.End, guest.End) > SameLanding) wrong += "landed elsewhere; ";
            }
            return host.Looks == guest.Looks ? wrong : wrong + "looked another way; ";
        }

        private static string Text(float n) => n.ToString("0.###", CultureInfo.InvariantCulture);
        private static string Moves(IEnumerable<Move> moves) => "[" + string.Join(" ", moves.Select(m => m.ToString()).ToArray()) + "]";

        // order: number, stage, case, slot of the caster, its place, its first aim, how often the guest's wizard was placed
        private void ObeyAim(string[] order, bool isNew)
        {
            // From here on the screens are made to differ: the guest's own drill appears on the wrong side until the host's word comes.
            if (_case == "")
            {
                Diagnostics.SyncRecorder.EndFile();
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).health.invulnerable = false;
            }
            _go = false;
            _case = order[2];
            _caster = int.Parse(order[3]);
            var n = order.Skip(4).Take(4).Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            var wizard = Wizard(_caster);
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (order[1] == "cast")
            {
                _watching = true;
                Answer(order, string.Join(";", new[] { AimReadSync.Put.ToString() }.Concat(_moves.Select(m => m.ToString())).ToArray()));
                return;
            }
            var wanted = ArcanaFor(_case);
            if (isNew)
            {
                _watching = _pressed = false;
                _enteredAt = _pressAt = 0f;
                _aim = new Vector2(n[2], n[3]);
                _moves.Clear();
                if (_caster == InputCapture.LocalSlot && !PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted)) Equip(wanted);
            }
            if (wizard.overdriveReady && !wanted.Signature) wizard.ForceOverdriveExpire();
            if (!Test.IsHostRole && PlacedHere.ToString() != order[8]) return;
            if (!AllFree || !PlayerConfigSync.Is(wizard.assignedSkills[Slot], wanted) || wizard.overdriveReady != wanted.Signature
                || Vector2.Distance(wizard.transform.position, new Vector2(n[0], n[1])) > NearEnough) return;
            wizard.cooldownManager.ResetCooldowns();
            Answer(order, "ready");
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++) arcana[i].Signature = false; // there is one signature only
            Wardrobe.Put(arcana, Slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        private InputState PollAim()
        {
            var state = new InputState { AimVector = _aim, MouseDistance = _case == LeapClose ? PointerClose : 0f };
            if (!_watching || _caster != InputCapture.LocalSlot || Wizard(_caster) == null) return state;
            float now = Time.unscaledTime;
            string button = InputCapture.GameplayActions[Slot];
            if (_enteredAt == 0f && ReferenceEquals(Own.fsm.currentState, Own.assignedSkills[Slot])) _enteredAt = now;
            // Long before the second dash and the second leap, so that the host's game knows of it by then.
            if ((_case == Drill || _case == Leaps) && _enteredAt > 0f && now - _enteredAt > TurnAfterSec) state.AimVector = -_aim;
            if (_pressed)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                _pressed = held;
            }
            else if (_enteredAt == 0f && now >= _pressAt)
            {
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _pressed = true;
                _releaseAt = now + TapSec;
                _pressAt = now + RetrySec;
            }
            return state;
        }

        private static bool IsWatched(Player.SkillState state) => _running is { _watching: true } && state.parent != null && state.parent.playerID == _running._caster;

        // The second argument is false for the second dash only.
        private static void DrillAsks(Player.UseEarthDrill __instance, bool __1)
        {
            if (__1 || !IsWatched(__instance)) return;
            _running!._asks = __instance.parent;
            _running._dashFrom = __instance.parent.transform.position;
        }

        private static void LeapAsks(Player.UseEarthJump __instance)
        {
            if (IsWatched(__instance)) _running!._asks = __instance.parent;
        }

        private static void Asked()
        {
            if (_running != null) _running._asks = null;
        }

        private static void Answers(ChaosInputDevice __instance, ref Vector2 __result)
        {
            if (_running == null || _running._asks == null || _running._asks.inputDevice != __instance) return;
            if (!_running.Test.IsHostRole)
            {
                Diagnostics.SyncRecorder.StepApart("the aim is another");
                __result = _running._case == LeapStays ? Vector2.zero : -__result;
            }
            _running._asked = __result;
        }

        private static void DrillEnds(Player.UseEarthDrill __instance)
        {
            if (!IsWatched(__instance) || _running!._dashFrom == Vector2.zero) return;
            _running.Note(__instance.parent, DrillWay(__instance), (Vector2)__instance.parent.transform.position - _running._dashFrom);
            _running._dashFrom = Vector2.zero;
        }

        private static void LeapLands(Player.UseEarthJump __instance)
        {
            if (IsWatched(__instance)) _running!.Note(__instance.parent, LeapTo(LeapThrow(__instance)) - LeapFrom(__instance), __instance.parent.transform.position);
        }

        private void Note(Player wizard, Vector2 way, Vector2 end) =>
            _moves.Add(new Move { Asked = _asked, Way = way, End = end, Looks = wizard.facingDirection.ToString().Substring(0, 1) });

        protected override void EachFrame()
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }

        // -- The swings --------------------------------------------------------------------------

        // Not before the last swing is over: the button goes up while it still has to strike, and the host took the answer of that moment for the whole one
        // (2026-12-30_07-06-14: "8;" with one swing in the last series, and the host had seen the second).
        private int Over => _series > 0 && !_down && Own != null && !IsFree(Own) ? _series - 1 : _series;

        // Own swings that ended before they struck, with what the wizard did then. None is expected: the button goes up in the second one, and the game lets it go on.
        private Player.MeleeAttackState? _swing;
        private void WatchOwnSwing()
        {
            var now = Own.fsm.currentState as Player.MeleeAttackState;
            if (_swing != null && !ReferenceEquals(now, _swing) && !SwingWays.HasActed(_swing))
                Test.Note("swing-without-a-strike", $"the own {_swing.skillID} of press {AttackDice.LastCast(InputCapture.LocalSlot, _skill).Press} ended in {Own.fsm.currentStateName}");
            _swing = now;
        }

        private string Seen() => Over + ";" + string.Join(";", _struck.Select(all => string.Join(",", all.Select(p => p.Key + ":" + p.Value).ToArray())).ToArray());

        private static int SkillOf(string stage) => stage == HitchStage || stage == LostStage || stage == SwingStage || stage == LetGoStage ? 0 : stage == DashStage ? DashSkill : stage == VolleyStage || stage == LateStage || stage == SwirlStage ? VolleySkill : Slot;

        private bool Has(Player wizard) => PlayerConfigSync.Is(wizard.assignedSkills[_skill == 0 ? 0 : Slot], new RunArcana { Id = _skill == 0 ? Arcana : HeldArcana })
            && (_skill != VolleySkill || PlayerConfigSync.Is(wizard.assignedSkills[VolleySkill], new RunArcana { Id = _held }));

        private void NoteWay(int slot) => NoteWay(slot, GameController.playerScripts[slot].facingDirection);

        private void NoteWay(int slot, FacingDirection side)
        {
            if (slot < 0 || slot >= _struck.Length) return;
            ushort press = AttackDice.LastCast(slot, _skill).Press;
            _struck[slot].TryGetValue(press, out string before);
            _struck[slot][press] = before + side.ToString().Substring(0, 1);
        }

        private static void DashEnds(Player.BaseDashState __instance)
        {
            if (_running is { _go: true, _skill: DashSkill }) _running.NoteWay(__instance.parent.playerID, SideOf(__instance.inputVector));
        }

        private static void SwirlBegins(Player.UseFlameSwirl __instance)
        {
            if (!(_running is { _go: true, _stage: SwirlStage })) return;
            int slot = __instance.parent.playerID;
            _running.NoteWay(slot, SideOf(__instance.inputVector));
            _running.CastBegins(slot);
        }

        // The swirl, or another arcana that is held through the dragon: no stand since.
        private void CastBegins(int slot)
        {
            if (slot < 0 || slot >= NetManager.MaxSlots) return;
            _swirled[slot] = true;
            _straight[slot] = false;
            _swirledAt[slot] = Time.realtimeSinceStartup;
        }

        // Whether a dragon touches a wall at the end of its way is a matter of 4 cm in these laps (swing-turn-versus 2026-12-30_06-23-06, 106.7 and 109.8 s), and it then comes back
        // 0.3 s later. They ask which way the arcana after it goes, and no lane is long enough to keep the walls out of reach. The same on every screen.
        private static bool MeetsWalls() => !(_running is { _go: true, Through: true });

        // Before the game takes a charge for this dragon, as for a wizard that stood. Not for one dragon out of another: it would get a third. One rule for all laps, by the state that the wizard
        // comes from: it was one for the swirl first, then one for the arcana that begin by themselves, and the volley and the dash had none (swing-turn-versus 2026-12-30_09-35-25, 89.9 s).
        private static void DragonBegins(Player.UseShockDragon __instance)
        {
            int slot = __instance.parent.playerID;
            if (!(_running is { _go: true, Through: true }) || slot < 0 || slot >= NetManager.MaxSlots) return;
            if (__instance.fsm.previousState is Player.SkillState before && !(before is Player.UseShockDragon)) __instance.parent.cooldownManager.ResetCooldowns();
            if (!_running._swirled[slot]) return;
            _running._swirled[slot] = false;
            _running._straight[slot] = true;
            _running._straightOnes++;
        }

        private static void BeforeFirst(Player.ProjectileChainAttackState __instance, out bool __state) => __state = __instance.firstAnim;

        private static void AfterFirst(Player.ProjectileChainAttackState __instance, bool __state)
        {
            if (__state && !__instance.firstAnim && _running is { _go: true, _skill: VolleySkill })
            {
                if (_running._late && __instance.parent.playerID == Guest && Time.unscaledTime - _running._wordAt >= LateSec) _running._lateOnes++;
                _running.NoteWay(__instance.parent.playerID, SideOf(__instance.inputVector));
                _running.CastBegins(__instance.parent.playerID);
            }
        }

        // Host: from the moment when the guest's volley is held through the dragon here.
        private void SlowTheDragon(float now)
        {
            ulong word = NetManager.RemoteInputs[Guest].ShotWord;
            if (word != _word && SwingCount.IsName(word)) _wordAt = now;
            _word = word;
            bool casts = ReferenceEquals(Wizard(Guest).fsm.currentState, Wizard(Guest).assignedSkills[Slot]);
            if (!casts) _slowed = false;
            else if (!_slowed && NetManager.RemoteInputs[Guest].HeldButtons.Contains(InputCapture.GameplayActions[VolleySkill]))
            {
                _slowed = true;
                TimeScaleController.SetTimeScaleDelayOverRealTime(SlowSec, SlowPace, false, true);
            }
        }

        private static void HasBegun(Player.SkillState __instance)
        {
            if (_running is { _go: true, _skill: VolleySkill } && __instance.GetType().Name == _running._held)
            {
                _running.NoteWay(__instance.parent.playerID, SideOf(__instance.inputVector));
                _running.CastBegins(__instance.parent.playerID);
            }
        }

        private static FacingDirection SideOf(Vector2 way) => (FacingDirection)CopyFacing.SideOf(way.x, way.y);

        private static void GoesOff(Player.SkillState __instance)
        {
            if (_running is { _go: true, _skill: Slot } && ReferenceEquals(__instance, __instance.parent.assignedSkills[Slot])) _running.NoteWay(__instance.parent.playerID);
        }

        private void StageBegins(string stage, float now)
        {
            _stage = stage;
            _skill = Beginners.Contains(stage) ? VolleySkill : SkillOf(stage);
            _late = stage == LateStage;
            _held = stage == SwirlStage ? Swirl : Beginners.Contains(stage) ? stage : Volley;
            if (_late) Diagnostics.SyncRecorder.EndFile(); // from here on the host is late on purpose
            _word = 0;
            _wordAt = now;
            if (_late) _lateOnes = 0; // judged when all stages are over
            _slowed = false;
            _dragonAt = _turnedAt = 0f;
            _lastPress = 0;
            _go = _down = _stood = false;
            _series = _begun = _seenCasts = 0;
            _nextAt = now + PauseSec;
            foreach (var all in _struck) all.Clear();
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            string stage = order[1];
            string[] asked = order; // the answer names what the host asked for
            if (Beginners.Contains(stage)) order = new[] { order[0], VolleyStage }.Concat(order.Skip(2)).ToArray(); // the wizards get ready as for a volley
            WatchTheClock();
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            if (order[1] == LoseStage)
            {
                _go = false;
                WizardHitSync.LosesBlows = !Test.IsHostRole;
                Answer(order, Blows());
                return;
            }
            WizardHitSync.LosesBlows = false;
            if (order[1] == HeldStage || order[1] == DashStage || order[1] == VolleyStage || order[1] == SwirlStage || order[1] == LateStage || order[1] == HitchStage || order[1] == LostStage || order[1] == LetGoStage)
            {
                if (isNew) StageBegins(stage, now);
                foreach (int slot in new[] { 0, Guest })
                {
                    KeepAlive(Wizard(slot).health, _survive, true);
                    // By the wizard's own state, not by whether this game's player holds the button: the host pressed a frame before the guest, whose game then gave the
                    // host's wizard its first charge back, and it cast three dragons there instead of two (2026-12-28_16-00-33, five of eight series).
                    if (IsFree(Wizard(slot)))
                    {
                        Wizard(slot).cooldownManager.ResetCooldowns();
                        if (_straight[slot] && _stoodUntil > _swirledAt[slot]) _afterStand++;
                        else if (_straight[slot]) _stoodFirst++;
                        _swirled[slot] = _straight[slot] = false;
                    }
                    // In versus the first dragon of the one now and then struck the other in its second cast. Blows are for other scenarios.
                    Wizard(slot).health.invulnerable = true;
                }
            }
            else if (order[1] == SwingStage)
            {
                if (isNew) StageBegins(SwingStage, now);
            }
            else
            {
                ObeyAim(order, isNew);
                return;
            }
            if (!Has(Wizard(0)) || !Has(Wizard(Guest)))
            {
                if (isNew && !Has(Own)) Equip();
                return;
            }
            _go = true;
            if (_late && Test.IsHostRole) SlowTheDragon(now);
            Answer(asked, Seen());
        }

        private void Equip()
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            if (_skill == 0) arcana[0] = new RunArcana { Id = Arcana };
            else Wardrobe.Put(arcana, Slot, new RunArcana { Id = HeldArcana });
            if (_skill == VolleySkill) Wardrobe.Put(arcana, VolleySkill, new RunArcana { Id = _held });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private static readonly string[] Beginners = { "UseBlazingBlitz", "UseMortalCoil", "UseWindSlam", "UseThunderDrop" }; // each is a stage too

        // A blitz catches whom it passes within a unit. A practice enemy 0.8 beside the lane was caught on one screen and passed on the other, by 2 cm (swing-turn 2026-12-30_06-14-23,
        // 114.9 and 115.9 s).
        private const float LaneFrom = -1.5f, LaneTo = 5.6f, ClearOfEnemies = 1.8f; // the way that the wizards go up and down in

        private static bool StandClear()
        {
            var enemies = SceneThings.All<Enemy>().Select(enemy => (Vector2)enemy.transform.position).ToArray();
            bool Clear(float x) => IsFreeWay(new Vector2(x, LaneFrom), new Vector2(x, LaneTo), 0.5f) && enemies.All(at => Mathf.Abs(at.x - x) >= ClearOfEnemies);
            for (float x = -3f; x <= 3f; x += 0.5f)
            {
                if (!Clear(x) || !Clear(x + 1f)) continue;
                HostPlaces.Put(Wizard(0), new Vector2(x, 0f));
                HostPlaces.Put(Wizard(Guest), new Vector2(x + 1f, 0f));
                return true;
            }
            return false;
        }

        private static Vector2 Way(float degrees) => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

        private InputState Poll()
        {
            if (_case != "") return PollAim();
            var state = new InputState();
            if (!_go || GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return state;
            float now = Time.unscaledTime;
            if (Through) return _late && Test.IsHostRole ? state : PollThrough(state, now);
            if (Hitches)
            {
                if (Test.IsHostRole) return state;
                if (_down && _begun == 2 && !_stood)
                {
                    _stood = true;
                    if (_stage == HitchStage) LaneLink.Nap(HitchMs);
                    else _letGoAt = now + LetGoMs / 1000f;
                }
                else if (!_down) _stood = false;
                if (_stage == LetGoStage)
                {
                    bool stays = _down && _stood && now < _letGoAt;
                    if (_down && _stood && !stays) _nextAt = 0f; // the button goes up
                    if (stays) Diagnostics.SyncRecorder.StepApart("the second swing lasts longer"); // no file is written any more by now
                    Own.anim.speed = stays ? 0f : 1f;
                }
            }
            if (_stage == LetGoStage) WatchOwnSwing();
            string button = InputCapture.GameplayActions[_skill];
            if (_down)
            {
                int casts = AttackDice.CastsSincePress(InputCapture.LocalSlot, _skill);
                if (ReferenceEquals(Own.fsm.currentState, Own.assignedSkills[_skill]) && casts != _seenCasts)
                {
                    _seenCasts = casts;
                    _begun++;
                }
            }
            bool first = (_series + _begun) % 2 == 0;
            state.AimVector = _series < SteepFrom ? (first ? Vector2.up : Vector2.down) : Way(first ? 45.6f : 44.4f);
            if (_down)
            {
                bool held = _begun < SwingsEach && now < _nextAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                if (held) return state;
                _down = false;
                _series++;
                _begun = 0;
                _nextAt = now + PauseSec;
                return state;
            }
            if (_series >= Series || now < _nextAt || !IsFree(Own)) return state;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _begun = _seenCasts = 0;
            _nextAt = now + 3f; // five swings take half a second
            return state;
        }

        // A tap for the dragon, then the button that is held through it.
        private InputState PollThrough(InputState state, float now)
        {
            string dragon = InputCapture.GameplayActions[Slot], button = InputCapture.GameplayActions[_skill];
            if (!_down)
            {
                if (_series >= Series || now < _nextAt || !IsFree(Own)) return state;
                if (InStep && ToStep(_lead) != StepSpare) return state;
                _dragonPress = NetManager.NextInputSeq;
                state.PressedButtons.Add(dragon);
                state.HeldButtons.Add(dragon);
                _down = true;
                _dragonAt = _heldAt = _turnedAt = 0f;
                _side = _series % 2 == 0 ? Vector2.up : Vector2.down;
                state.AimVector = _side;
                _nextAt = now + 3f;
                return state;
            }
            state.AimVector = _side;
            bool casts = ReferenceEquals(Own.fsm.currentState, Own.assignedSkills[Slot]);
            if (_dragonAt == 0f)
            {
                if (casts)
                {
                    _dragonAt = now;
                    state.ReleasedButtons.Add(dragon);
                }
                else if (now < _nextAt) state.HeldButtons.Add(dragon);
                else GiveUp(state, dragon, now);
                return state;
            }
            if (_heldAt == 0f)
            {
                if (now - _dragonAt < IntoCastSec) return state;
                if (casts)
                {
                    if (InStep && ToStep(0) is > 0 and <= 2 * StepSpare) return state;
                    if (!InStep) _lead = unchecked((ushort)(NetManager.NextInputSeq - _dragonPress));
                    _lastPress = NetManager.NextInputSeq;
                    state.PressedButtons.Add(button);
                    state.HeldButtons.Add(button);
                    state.MoveVector = _side;
                    _heldAt = now;
                }
                else // too late to be held through it: once more
                {
                    _down = false;
                    _nextAt = now + PauseSec;
                }
                return state;
            }
            if (_turnedAt == 0f && AttackDice.CastsSincePress(InputCapture.LocalSlot, _skill) > 0)
            {
                _turnedAt = now;
                _side = -_side;
                if (now - _heldAt >= IntoCastSec) _series++; // begun at once, with the press, it proves nothing
            }
            // Every other time the button goes up at once: a copy that is a frame behind must not miss the cast.
            if (_turnedAt > 0f ? now - _turnedAt >= OnSec || _series % 2 == 0 : now >= _nextAt)
            {
                GiveUp(state, button, now);
                return state;
            }
            state.AimVector = state.MoveVector = _side;
            state.HeldButtons.Add(button);
            return state;
        }

        // Every other swirl comes 64 inputs after the last, or a multiple of that. The dragon before it is pressed so early that the swirl's button has a few inputs to spare.
        private const int Step = 64, StepSpare = 3;
        private ushort _lastPress, _dragonPress;
        private int _lead; // inputs from the dragon's button to the swirl's
        private bool InStep => _stage == SwirlStage && _lastPress != 0 && _series % 2 == 1;
        private int ToStep(int lead) => (_lastPress - NetManager.NextInputSeq - lead) & (Step - 1);

        // How many presses came so after the one before, of the series of one wizard as Seen writes them.
        private static int InSteps(string presses)
        {
            int[] all = presses.Split(',').Where(p => p != "").Select(p => int.Parse(p.Split(':')[0], CultureInfo.InvariantCulture)).ToArray();
            return Enumerable.Range(1, Math.Max(0, all.Length - 1)).Count(i => ((all[i] - all[i - 1]) & (Step - 1)) == 0);
        }

        private void GiveUp(InputState state, string button, float now)
        {
            state.ReleasedButtons.Add(button);
            _down = false;
            _nextAt = now + (_late ? LatePauseSec : PauseSec); // the host's wizard must be done too
        }

        // Host: compares each press as far as both screens show it. Whether one swings once more is what late-release tests.
        private static void Compare(string own, string other, out int same, out int apart, out int bothWays)
        {
            same = apart = bothWays = 0;
            var there = other.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
            foreach (string[] press in own.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2))
            {
                if (!there.TryGetValue(press[0], out string ways)) continue;
                for (int i = 0; i < Math.Min(ways.Length, press[1].Length); i++)
                    if (ways[i] == press[1][i]) same++;
                    else apart++;
                if (press[1].Distinct().Count() > 1) bothWays++;
            }
        }

        protected override void Judge(bool isHost)
        {
            SwingWays.OnStrike = null;
            _watching = false;
            if (!isHost) return; // the host asks the guest
            string[] here = _hostSwings.Split(';'), there = _guestSaid.Split(';');
            if (there.Length != 3)
            {
                Test.Fail("every-swing-the-same-way", $"the guest's answer is '{_guestSaid}'");
                return;
            }
            string all = $"host {_hostSwings}, guest {_guestSaid}";
            const int Enough = Series * (SwingsEach - 1);
            Compare(there[2], here[2], out int same, out int apart, out int turnedGuest);
            Check("every-swing-the-same-way", apart == 0 && same >= Enough, $"the guest's wizard: {same} the same way on the host, {apart} not; {all}");
            Compare(here[1], there[1], out same, out apart, out int turnedHost);
            Check("every-swing-the-same-way-on-the-guest", apart == 0 && same >= Enough, $"the host's wizard: {same} the same way on the guest, {apart} not; {all}");
            Check("turned-after-each", turnedGuest >= Series - 1 && turnedHost >= Series - 1, $"{turnedGuest} and {turnedHost} of {Series} series went both ways");

            here = _hostCasts.Split(';');
            there = _guestCasts.Split(';');
            if (here.Length != 3 || there.Length != 3)
            {
                Test.Fail("every-cast-the-same-way", $"the guest's answer is '{_guestCasts}'");
                return;
            }
            all = $"host {_hostCasts}, guest {_guestCasts}";
            Compare(there[2], here[2], out same, out apart, out turnedGuest);
            Check("every-cast-the-same-way", apart == 0 && same >= 2 * Series, $"the guest's wizard: {same} the same way on the host, {apart} not; {all}");
            Compare(here[1], there[1], out same, out apart, out turnedHost);
            Check("every-cast-the-same-way-on-the-guest", apart == 0 && same >= 2 * Series, $"the host's wizard: {same} the same way on the guest, {apart} not; {all}");
            Check("cast-after-each", turnedGuest >= Series - 1 && turnedHost >= Series - 1, $"{turnedGuest} and {turnedHost} of {Series} series went both ways");
            JudgeThrough(DashStage, "every-dash-the-same-way");
            JudgeThrough(VolleyStage, "every-first-shot-the-same-way");
            foreach (string arcana in Beginners) JudgeThrough(arcana, $"every-{arcana}-the-same-way");
            JudgeThrough(SwirlStage, "every-swirl-the-same-way");
            int stepsHost = InSteps(_through[SwirlStage][0].Split(';')[1]), stepsGuest = InSteps(_through[SwirlStage][1].Split(';').Last("the guest's way of the swirl"));
            Check("swirls-64-inputs-later", stepsHost >= Series / 2 - 1 && stepsGuest >= Series / 2 - 1, $"{stepsHost} of the host's swirls and {stepsGuest} of the guest's: without them nothing was tested");
            Test.None("swirls-out-of-the-dragon", _stoodFirst, _straightOnes, $"dragons that began here straight out of the last arcana ended in a stand, not in the next one; {_afterStand} not counted, this game stood still since their swirl", notHere: "no dragon began straight out of a swirl on this screen, which is up to the frames: 0 to 6 in a run");
            JudgeThrough(LateStage, "every-late-shot-the-same-way", guestOnly: true);
            JudgeThrough(HitchStage, "every-swing-after-a-hitch", guestOnly: true, enough: Series * (SwingsEach - 1));
            JudgeThrough(LostStage, "every-swing-after-a-lost-blow", enough: Series * (SwingsEach - 1));
            Check("swings-waited", _waited >= Series / 2, $"{_waited} swings waited here for the word of a guest that had stood still in {Series} series: without them nothing was tested");
            JudgeLetGo();
            Check("late-shots-were-late", _lateOnes >= Series / 2, $"{_lateOnes} of {Series} volleys began here {LateSec} s or more after their word: without them nothing was tested");
        }

        private void JudgeThrough(string stage, string name, bool guestOnly = false, int enough = Series - 1)
        {
            string[] here = new string[0], there = here;
            if (_through.TryGetValue(stage, out string[] said))
            {
                here = said[0].Split(';');
                there = said[1].Split(';');
            }
            if (here.Length != 3 || there.Length != 3)
            {
                Test.Fail(name, $"the guest's answer is '{(said == null ? "" : said[1])}'");
                return;
            }
            string all = $"host {said![0]}, guest {said[1]}";
            Compare(there[2], here[2], out int same, out int apart, out _);
            Check(name, apart == 0 && same >= enough, $"the guest's wizard: {same} the same way on the host, {apart} not; {all}");
            if (guestOnly) return;
            Compare(here[1], there[1], out same, out apart, out _);
            Check(name + "-on-the-guest", apart == 0 && same >= Series - 1, $"the host's wizard: {same} the same way on the guest, {apart} not; {all}");
        }

        private void JudgeLetGo()
        {
            string[] here = new string[0], there = here;
            if (_through.TryGetValue(LetGoStage, out string[] said))
            {
                here = said[0].Split(';');
                there = said[1].Split(';');
            }
            if (here.Length != 3 || there.Length != 3)
            {
                Test.Fail("no-swing-after-letting-go", $"the guest's answer is '{(said == null ? "" : said[1])}'");
                return;
            }
            Dictionary<string, int> Swings(string all) => all.Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1].Length);
            var its = Swings(there[2]);
            int same = 0, more = 0;
            foreach (var press in Swings(here[2]))
                if (!its.TryGetValue(press.Key, out int own)) continue;
                else if (press.Value > own) more++;
                else same++;
            Check("no-swing-after-letting-go", more == 0 && same >= Series - 1,
                $"the guest's wizard: in {same} series no more swings on the host than on its own screen, in {more} more; host {said![0]}, guest {said[1]}");
            Check("swings-waited-for-letting-go", _waitedLetGo >= Series / 2, $"{_waitedLetGo} swings waited here in {Series} series: without them nothing was tested");
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }
    }
}
#endif
