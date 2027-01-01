#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // steps-cut(-versus): arcana that make one thing after another, cut in the middle, while the other screen is held at its first step.
    //   behind-<arcana>   the host's wizard is hit after its second step, and the guest's copy had made one: both screens show as many.
    //                     Without the fix: in StepShots.cs let StepWhile begin with "return false;". Expected then: all of them and press-UseAquaBlitz fail.
    //                     Multi Shot is hit as its second volley hangs in the air: both screens show that too, and the stun breaks it. Without the fix: in HeldShots.cs let BreaksThem
    //                     return false. Expected then: 9 of 17 on the guest.
    //                     behind-UseFlamePunch: after the third punch, with which it takes off; the copy had made one. Without the fix, which is its row in StepShots: as above. Expected then: 1 on the guest.
    //   ahead-<arcana>    the guest's wizard has made three, and is hit on the host after one: the guest takes back the others.
    //                     Without the fix: in LateShots.cs let EndCast take back nothing of them: TakeBeyond begin with "return;" (Slicing Barrage's last, Frost Swing, Whirling Axe), and
    //                     for the lances HeldShots.PlaceOf return made. For Aqua Blitz take its line out of CastThings.Makers.
    //   loosed-MultiShot  the host's wizard is hit just after its arrows have shot off, and the guest's hang 0.25 s longer: they fly there too.
    //                     Without the fix: in HeldShots.cs let HadShotOff begin with "return;". Expected then: 0 of 9 fly on the guest.
    //   flown-MultiShot   the host's wizard is hit while its arrows still hang, and the guest's first nine had shot off by themselves before the word of the blow was there: they break in
    //                     flight, with their puff, as the host's did in the hand. That is chance in behind-MultiShot: its blow comes some 10 ms before the arrows shoot off
    //                     (steps-cut-versus 2026-12-31_01-37-11). Without the fix: in LateShots.EndCast let what was in the hand go out with brokeThere: false. Expected then: nine taken back.
    //   press-<arcana>    the guest dashes out of its cast after two: the host's copy makes the second too, and dashes then.
    //                     Without the fix (Network/VolleyCount.cs, TakeEarly: without the line with "due"): the host's makes three, if its clock is just short of the second.
    // The first run (782) cut only half of them. The signatures of Aqua Blitz and Water Blast give a shield of 50, which took the blow of 1 without a stun, and what is left of it
    // took those of the next steps too: so a blow breaks the shield that is there (Strike), and both screens must have seen the stun. Frost Swing has two swings: the guest
    // is far with both of them, and no dash can cut it after the second, which is its last.
    // The Ice Lance is stopped by ice, which leaves those that have left the hand on their way; a stun takes them all.
    // steps-cut-2(-versus): the other arcana that work in steps, among them a basic arcana, two dashes and Dragon Grade, whose steps are the dragons that its wizard has.
    //   ahead-UseFireBeam    Without the fix: in StepShots.cs take UseFireBeam out of Numbered.
    //   late-<arcana>        as behind, but the guest's copy has made nothing yet, and its picture stands at the beginning. Without the fix: take ByPicture off the row of Water Blast.
    //   late-plain-UseWaterBlast   the plain one, whose copy still sets up its blasts. Without the fix: take Ready off the row of Water Blast.
    //   held-<arcana>        the guest presses its dash after two steps, and the game begins it only before a later one. The host's copy, held at its first step until it is told of the dash,
    //                        makes the missing ones first; the button is up again by then. Without the fix: in StepShots.cs let MakesWay begin with "return;" (fewer steps on the host),
    //                        or in HeldCasts.cs StaysDown with "return false;" (more steps, and no dash).
    //   fall-behind-, fall-ahead-<arcana>   as behind and ahead, but the wizard falls (PlayerRow.FallCut tells of it, no blow does).
    //                        Without the fix: in LateShots.cs let EndByFall begin with "return;".
    //   early-<arcana>   the guest's signature cuts its own cast in the last frame before the strike, a swing and one that was held and let go: it strikes before that, as the
    //                        host's does. Without the fix: in CutCasts.cs let IsAboutToStrike begin with "return false;": 0 on the guest.
    //                        Flame Punch, Earth Rebound and Vine Jump wait for their picture in an Update of their own; Flame Swirl is cut in the frame after it began.
    //                        Without the fix of that one: in CutCasts.cs let KeepsItsWord return false. Expected then: 0 on the guest.
    //   charged-<arcana>, charged-friend-   a basic arcana whose third swing charges is held until it is charged, and let go just then. The other screen's clock takes 2 s, so by
    //                        itself it would let go with a plain swing: the ice swords have to burst there too, both of them.
    //   plain-<arcana>       the button goes up before it is charged, and the other screen's clock is over at once: no burst on either.
    //                        Without the fix of these three: in ChargedSwings.cs let VerdictOf begin with "return ChargeRule.Verdict.Game;". Expected then: 0 bursts on the
    //                        other screen for charged, 2 for plain.
    //   stalled-<arcana>     the host's game stands still for 0.2 s as its copy lets go, and a blow meets the wizard two frames later: the swords burst all the same.
    //                        Without the fix: in SwingWays.cs let IsOverdue begin with "return false;". Expected then: 0 bursts on the host.
    //   overdue-<arcana>     the same with an arcana that is no basic one: the host's game stands still for 0.2 s just before the strike is due, and the blow comes two frames later.
    //                        Without the fix: in CutCasts.cs let MayWait begin with "return true;". Expected then: 0 strikes on the host.
    //   iced-<arcana>        the guest's signature cuts a cast that has done its work on its own screen, and in the frame in which the host's copy would do it for that press, ice has just met the
    //                        wizard: the word of it says that nothing had left the hand, so nothing leaves it any more. Without the fix: in VolleyShots.cs let IsAboutToFreeze return
    //                        false. Expected then: 1 thrown on the host, which the guest has taken back.
    //   over-, over-friend-<arcana>   a player dashes after two steps; the other screen's third is due in the very frame in which the word of the dash is there. The guest dashes and the host's
    //                        copy is due (over), or the host dashes and the guest's copy is (over-friend). None may make it.
    //                        Without the fix: in StepShots.cs let Waits begin with "return false;". Expected then: over fails with a step more on the host; over-friend with one taken back.
    //   surplus-<arcana>     the guest's copy has made a third step when the host's wizard dashes after two: it goes out.
    //                        Without the fix: in LateShots.cs let TakeSurplus begin with "return false;". Expected then: a step more on the guest.
    //   draw-, draw-friend-<arcana>   the great Freezing Lunge can be left only while it draws back for its second or third lunge, 0.1 and 0.2 s. The other screen's copy is over with
    //                        the third draw at once, and its player dashes DashInDrawSec after the own one began: two lunges on both, then the dash. The guest dashes (draw), or the host
    //                        (draw-friend). Without the fix: in StepWays.cs let LungeDrawn begin with "return;". Expected then: both fail with 3 lunges and no dash on the other screen.
    //   window-, window-friend-<arcana>   the same with the two that stop looking for a dash just before their strongest part: the plain Chaos Scythe before its last spin (0.15 s) and the
    //                        Shield Charge before it goes off (0.1 s). The other screen's copy is over with that time some 0.05 s before the dash is there. No last spin and no burst on either.
    //                        Without the fix: in StepWays.cs let SpinMayCome return true after its first line. Expected then: both of the scythe fail with one last spin more on the other screen.
    //                        The shield: let ShieldMayGo do the same. Expected then: both of the shield fail with one burst more on the other screen. In the first runs (2026-12-30_21-45-15 and
    //                        21-46-44) they passed without any repair, but nothing was tested: the game looks only once the slide's picture has come far enough, so its copy was not ahead. Now
    //                        that picture is put forward too, and the last number says that the copy looked for a dash, or had to go off, before the dash was there.
    // Shock Whip needs somebody to strike: in versus only. Not here: Penta Vortex, which the game never gives anybody.
    [Scenario("steps-cut")]
    [Scenario("steps-cut-versus")]
    [Scenario("steps-cut-2")]
    [Scenario("steps-cut-2-versus")]
    internal sealed class StepsCutProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // wide and empty
        private const int ArcanaSlot = 2, DashButton = 1, CutAt = 2;
        private const float ArmLimitSec = 20f, CastLimitSec = 12f, AfterSec = 2.5f, TapSec = 0.1f, HeldSec = 1f;
        private const string Behind = "behind", Ahead = "ahead", Press = "press", Late = "late", LatePlain = "late-plain", Held = "held", FallBehind = "fall-behind", FallAhead = "fall-ahead", Early = "early", Iced = "iced", Charged = "charged", ChargedFriend = "charged-friend", PlainSwing = "plain", Stalled = "stalled", Overdue = "overdue", Twister = "UseTwister", Swords = "UseIceChargeSwordBasic", Finisher = "UseSpikeRing", Swing = "WindSlashBasic", Nova = "UseShockNova", Lance = "ThrowIceLance";
        private const string Streak = "UseAirStreakBasic", Whip = "UseShockWhip", WindBall = "UseWindBall", Dragon = "UseDragonGrade", Arrows = "AirChannelDash", Bubbles = "BubbleDash";
        private const string Swirl = "UseFlameSwirl", Punch = "UseFlamePunch";
        private const float WhipReach = 2f;

        // The arcana, and the state that casts it.
        private static readonly Dictionary<string, string> StateOf = new Dictionary<string, string> { { "MultiShot", "MultiShotState" }, { "SwordThrow", "SwordThrowState" } };
        private static readonly string[] Plain = { "UseFrostFan", "UseDrillFan", "UseThunderFan", "UseFrostSwing", Streak, Whip, Arrows, Bubbles }; // cast as no signature
        private static readonly string[] AllBehind =
        {
            "MultiShot", "SwordThrow", Lance, "UseAeroRipple", "UseAquaBlitz", "UseEarthAxe", "UseEarthCascade", "UseEarthDrill", "UseFireBeam", "UseFireBombard",
            "UseFlameReturner", "UseFlameSlash", "UseSlicingBarrage", "UseSonicBoom", "UseSpikeRing", "UseWaterBlast", "UseWhirlingAxe",
            "UseFrostFan", "UseDrillFan", "UseThunderFan", "UseFrostSwing",
        };
        private static readonly string[] AllAhead = { Lance, "UseAquaBlitz", "UseSlicingBarrage", "UseSonicBoom", "UseWhirlingAxe", "UseFrostSwing" };
        private static readonly string[] AllPress = { "UseAquaBlitz", "UseWaterBlast" }; // the game asks for a dash in every frame of these

        // Mode and arcana.
        private static readonly string[] First = AllBehind.Select(id => Behind + " " + id).Concat(new[] { Loosed + " MultiShot", Flown + " MultiShot" }).Concat(AllAhead.Select(id => Ahead + " " + id)).Concat(AllPress.Select(id => Press + " " + id)).Concat(new[] { Behind + " " + Punch }).ToArray();
        private static readonly string[] Second =
        {
            "behind " + Streak, "behind " + Dragon, "behind " + Arrows, "behind " + Bubbles, "late UseWaterBlast", "late UseSonicBoom", "late UseAeroRipple", "late UseFrostFan", "late-plain UseWaterBlast", "held UseFrostSwing",
            "ahead UseFireBeam", "ahead " + Streak, "ahead " + Dragon, "ahead " + Arrows, "ahead " + Bubbles,
            "fall-behind UseEarthAxe", "fall-behind UseSlicingBarrage", "fall-ahead UseSonicBoom", "fall-ahead UseSlicingBarrage", "fall-ahead UseFireBeam",
            "early " + Swing, "early " + Nova, "early UseFlamePunch", "early UseEarthRebound", "early UseVineJump", "early " + Swirl, "iced " + WindBall,
            "over UseEarthAxe", "over-friend UseEarthAxe", "surplus UseEarthAxe", "surplus UseFireBeam",
            "charged " + Swords, "charged-friend " + Swords, "plain " + Swords, "stalled " + Swords, "overdue " + Twister,
            "draw " + Lunge, "draw-friend " + Lunge, "window " + Scythe, "window-friend " + Scythe, "window " + Shield, "window-friend " + Shield,
        };
        // In the arena the game never looks for other dragons, so Dragon Grade has one step there.
        private static readonly string[] InTheArena = Second.Where(step => !step.EndsWith(Dragon, StringComparison.Ordinal)).ToArray();
        private static readonly string[] WithSomebody = { "behind " + Whip, "ahead " + Whip }; // last: the two stand side by side from then on
        private static readonly string[] OtherDragons = { "ShootFireArc", "UseDragonBreath" }; // each a step more of Dragon Grade, which takes them from its wizard

        private static int FarAt(string id) => id == "UseFrostSwing" ? 2 : 3;
        private static int SlotOf(string id) => id == Streak || id == Swing || id == Swords || id == Scythe ? 0 : id == Arrows || id == Bubbles ? DashButton : ArcanaSlot;

        // A step of it makes several things, and all of them go with it.
        private static bool MakesSeveral(string id) => id == Whip || id == Dragon;
        private static bool HoldsHost(string mode) => mode == Ahead || mode == Press || mode == Held || mode == FallAhead || BySignature(mode) || mode == Overdue || mode == Over || mode == Draw || mode == Window || Charges(mode) && mode != ChargedFriend;
        private static bool Charges(string mode) => mode == Charged || mode == ChargedFriend || mode == PlainSwing || mode == Stalled;
        private static bool BySignature(string mode) => mode == Early || mode == Iced;
        private static bool ByDash(string mode) => mode == Press || mode == Held || TooMany(mode) || Draws(mode);
        private const string Draw = "draw", DrawFriend = "draw-friend", Lunge = "FreezingLunge";
        private const string Window = "window", WindowFriend = "window-friend", Scythe = "UseChaosScytheBasic", Shield = "UseShieldCharge";
        private float DashInDrawSec => _id == Shield ? 0.06f : 0.1f; // of 0.1 for the shield, of 0.15 for the scythe and of 0.2 for the third lunge
        private float CopysWindowSec => _id == Shield ? 0.02f : 0.04f; // the copy sees it begin some 0.03 s after its player, and the dash as much later
        private float SeenSec => _id == Scythe ? 5f : AfterSec; // two swings, a charge and the spins
        private const int MostTries = 3, LungesFirst = 2;
        // Two lunges take it 11 units on, and the ground of the ice boss's room is some 9 wide: two runs fell into the pit after one lunge. Their time goes by the picture, not by the way,
        // so they are made short here, on both screens.
        private static readonly AccessTools.FieldRef<float> LungeSpeed = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(Player.FreezingLungeState), "velocityMagnitude"));
        private const float Slower = 0.1f;
        private float _lungeSpeed; // the game's; 0 = it is as the game has it
        private static readonly Vector2 GoesFrom = new Vector2(-2.7f, -1.1f), OutOfTheWay = new Vector2(0f, 4f); // where the shield charge passed

        private void ShortLunges(bool wanted)
        {
            if (wanted == _lungeSpeed > 0f) return;
            if (wanted) _lungeSpeed = LungeSpeed();
            LungeSpeed() = wanted ? _lungeSpeed * Slower : _lungeSpeed;
            if (!wanted) _lungeSpeed = 0f;
        }
        private static bool Draws(string mode) => mode == Draw || mode == DrawFriend || mode == Window || mode == WindowFriend;
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, bool> LastIsNext = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, bool>("queueFinalSpin");
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, bool> LastIsMade = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, int> SpinClock = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, int>("atkStopwatchID");
        private static readonly AccessTools.FieldRef<Player.UseShieldCharge, bool> Rushes = AccessTools.FieldRefAccess<Player.UseShieldCharge, bool>("dashStarted");
        private static readonly AccessTools.FieldRef<Player.UseShieldCharge, ChaosQuickStopwatch> RushTime = AccessTools.FieldRefAccess<Player.UseShieldCharge, ChaosQuickStopwatch>("dashStopwatch");
        private static readonly AccessTools.FieldRef<Player.UseShieldCharge, bool> HasArrived = AccessTools.FieldRefAccess<Player.UseShieldCharge, bool>("dashCompleted");
        private bool _arrived, _wasAhead; // the copy of a shield charge
        private static readonly AccessTools.FieldRef<ChaosQuickStopwatch, int> ClockOf = AccessTools.FieldRefAccess<ChaosQuickStopwatch, int>("cswID");
        private static readonly AccessTools.FieldRef<Player.FreezingLungeState, int> LungesDone = AccessTools.FieldRefAccess<Player.FreezingLungeState, int>("ultCounter");
        private static readonly AccessTools.FieldRef<Player.FreezingLungeState, bool> LungeBegun = AccessTools.FieldRefAccess<Player.FreezingLungeState, bool>("dashInitiated");
        private float _drawsSince; // the own wizard, for its third lunge
        private const string Over = "over", OverFriend = "over-friend", Surplus = "surplus";
        private static bool TooMany(string mode) => mode == Over || mode == OverFriend || mode == Surplus;
        private int _forced; // the other screen: steps that were made due
        private int CutsAt => _mode == LatePlain ? 1 : _id == Punch ? 3 : CutAt; // one has one wave, and the other takes off with its third punch

        private readonly string[] _steps;
        private int _streaks, _sentBefore;

        private static StepsCutProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("StepsCut", true, 0);
        private BossRoomEventHandler? _room;
        private string _mine = "", _id = "", _mode = "";
        private int _caster = -1, _backBefore, _heldFrames, _madeUp;
        private bool _go, _pressed, _down, _entered, _hit, _dashed, _cut, _ripe;
        private int _struck;
        private float _releaseAt, _castAt;
        private string _button = "";

        public StepsCutProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            InputCapture.SetScriptedProvider(Poll);
            _running = this;
            _steps = !test.ScenarioName.StartsWith("steps-cut-2", StringComparison.Ordinal) ? First : Versus ? InTheArena.Concat(WithSomebody).ToArray() : Second;
            if (_steps == Second || Versus && _steps != First)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(Player.UseWaterBlast), "<SummonWaterBlasts>c__Iterator0"), "MoveNext"),
                    prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(SetsUp)) { priority = Priority.First });
            if (_steps == First) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MultiShotArrow), "SpeedUp"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(ShootsOff)) { priority = Priority.First });
            if (_steps.Any(step => Draws(step.Split(' ')[0])))
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.FreezingLungeState), "HandleHoldButton"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(DrawsBack)) { priority = Priority.First });
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.FreezingLungeState), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(LungeMayBegin)),
                    postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(LungeBegins)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosScytheBasic), "FixedUpdate"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(SpinMayCome)),
                    postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(Spun)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShieldCharge), "ExecuteSkill"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(ShieldIsAhead)) { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(ShieldRushes)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShieldCharge), "FixedUpdate"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(ShieldArrives)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShieldCharge), "ExplodeShield"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(ShieldBurst)));
            }
            foreach (string id in _steps.Where(step => !Draws(step.Split(' ')[0]) && !BySignature(step.Split(' ')[0]) && !step.StartsWith(Overdue, StringComparison.Ordinal) && !step.EndsWith(Swords, StringComparison.Ordinal)).Select(step => step.Split(' ')[1]).Distinct())
                F4Patches.Harmony.Patch(StepShots.StepOf(StateOf.TryGetValue(id, out string state) ? state : id),
                    prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(Steps)) { priority = Priority.First });
            if (_steps == First) return;
            foreach (var kind in new[] { typeof(Player.UseFlamePunch), typeof(Player.UseEarthRebound), typeof(Player.UseVineJump), typeof(Player.UseFlameSwirl) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(kind, "Update"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(Ripens)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlamePunch), "CreateFlamePunch"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(StrikesItself)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), "CreateEarthRebound"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(StrikesItself)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseVineJump), "CreateVineJump"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(StrikesItself)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlameSwirl), "StartFlameSwirl"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(StrikesItself)));
            foreach (var kind in new[] { typeof(Player.SkillState), typeof(Player.MeleeAttackState), typeof(Player.NegMeleeState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(kind, "Update"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(Ripens)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.MeleeAttackState), "HandleComboCount"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseTwister), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "Update"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(BlowIsFirst)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(StandsStillBefore)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWindBall), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VolleyShots), nameof(VolleyShots.Owes)), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(IceComesFirst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.NegMeleeState), "OnEnter"), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(ClockIsWrong)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.NegMeleeState), "Update"), prefix: new HarmonyMethod(typeof(StepsCutProof), nameof(MeetsABlow)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(StandsStill)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceBurst), "CreateBurst", new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float) }), postfix: new HarmonyMethod(typeof(StepsCutProof), nameof(Bursts)));
        }

        private const string Loosed = "loosed", Flown = "flown";
        private const float HangSec = 0.25f;
        private static readonly AccessTools.FieldRef<MultiShotArrow, bool> Dissolves = AccessTools.FieldRefAccess<MultiShotArrow, bool>("destroyQueued");
        private readonly HashSet<int> _hung = new HashSet<int>();
        private int _flown;

        // Loosed: the guest's arrows hang a while longer, flown: the host's. Those that a stun has broken shoot off too, in the game, but fly nowhere: they do not count.
        private static bool ShootsOff(MultiShotArrow __instance)
        {
            if (_running == null || !_running._go || _running._mode != Loosed && _running._mode != Flown) return true;
            if (_running.Test.IsHostRole == (_running._mode == Flown) && _running._hung.Add(__instance.GetInstanceID()))
            {
                if (_running._heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
                __instance.Invoke("SpeedUp", HangSec);
                return false;
            }
            if (!Dissolves(__instance)) _running._flown++;
            return true;
        }

        private void JudgeFlown(string name, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (made, taken back, broken in flight as the host's were in the hand, cut by the blow, steps made up for)";
            if (host.Length != 5 || guest.Length != 5 || host[0] == 0 || host[3] == 0 || guest[3] == 0 || guest[1] + guest[2] == 0) Test.Fail(name, "the guest's had not shot off as the word came, so nothing was tested: " + both);
            else if (guest[1] != 0 || guest[0] != host[0]) Test.Fail(name, both);
            else Test.Pass(name, both);
        }

        private void JudgeLoosed(string name, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (flew, 0, arrows held back, cut by the blow, none had flown yet)";
            if (host.Length != 5 || guest.Length != 5 || host[0] == 0 || host[3] == 0 || guest[3] == 0 || guest[4] == 0) Test.Fail(name, "the guest's did not hang as the blow came, so nothing was tested: " + both);
            else if (guest[0] != host[0]) Test.Fail(name, both);
            else Test.Pass(name, both);
        }

        private int _bursts, _thirds, _letGoFrame;
        private const float SlowClockSec = 2f, QuickClockSec = 0.01f, PlainAfterSec = 0.12f, LongestHoldSec = 1.5f;
        private const int StallMs = 200;
        private float _thirdAt;

        private static bool IsThird(Player.NegMeleeState swing) => _running != null && _running._go && Charges(_running._mode) && swing.parent != null
            && swing.parent.playerID == _running._caster && swing.skillID == _running._id && !swing.useBaseMAS;

        private static bool IsLunge(Player.SkillState cast) => _running != null && _running._go && Draws(_running._mode) && cast.parent != null && cast.parent.playerID == _running._caster;

        // The third draw: the copy's picture is at its end at once, as if it had begun that much before its player's.
        private static void DrawsBack(Player.FreezingLungeState __instance)
        {
            if (!IsLunge(__instance) || !__instance.isUltimate || LungesDone(__instance) != LungesFirst) return;
            if (__instance.parent == Own)
            {
                if (_running!._drawsSince == 0f) _running._drawsSince = Time.time;
                return;
            }
            if (_running!._forced++ > 0) return;
            _running._heldFrames++;
            Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            var anim = __instance.parent.anim;
            anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, __instance.animExecTime);
        }

        private static void SpinMayCome(Player.UseChaosScytheBasic __instance, out bool __state) => __state = LastIsMade(__instance);

        private static void Spun(Player.UseChaosScytheBasic __instance, bool __state)
        {
            if (!IsLunge(__instance)) return;
            if (!__state && LastIsMade(__instance)) _running!._struck++;
            else if (LastIsNext(__instance)) _running!.WindowIsOpen(__instance, SpinClock(__instance));
        }

        private static void ShieldRushes(Player.UseShieldCharge __instance)
        {
            if (IsLunge(__instance) && Rushes(__instance)) _running!.WindowIsOpen(__instance, ClockOf(RushTime(__instance)));
        }

        // The copy's: the slide's picture is far enough as soon as the wizard has arrived.
        private static void ShieldArrives(Player.UseShieldCharge __instance)
        {
            if (!IsLunge(__instance) || __instance.parent == Own || !HasArrived(__instance) || _running!._arrived) return;
            _running._arrived = true;
            var anim = __instance.parent.anim;
            anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, __instance.animExecTime);
        }

        // The copy would go off in this call, and no press of the dash is here yet.
        private static void ShieldIsAhead(Player.UseShieldCharge __instance)
        {
            if (IsLunge(__instance) && __instance.parent != Own && HasArrived(__instance) && !CastHands.NextHasBegun(_running!._caster, DashButton, out _)) _running._wasAhead = true;
        }

        private static void ShieldBurst()
        {
            if (_running != null && _running._go && Draws(_running._mode) && _running._id == Shield) _running._struck++;
        }

        // From here on until its clock is over the game looks for a dash. The copy's is over earlier.
        private void WindowIsOpen(Player.SkillState cast, int clock)
        {
            if (cast.parent == Own)
            {
                if (_drawsSince == 0f) _drawsSince = Time.time;
            }
            else if (_forced++ == 0)
            {
                _heldFrames++;
                Diagnostics.SyncRecorder.CastSlowed(_caster, true);
                StepShots.EndsIn(clock, CopysWindowSec);
            }
        }

        private static void LungeMayBegin(Player.FreezingLungeState __instance, out bool __state) => __state = LungeBegun(__instance);

        private static void LungeBegins(Player.FreezingLungeState __instance, bool __state)
        {
            if (IsLunge(__instance) && !__state && LungeBegun(__instance)) _running!._struck++;
        }

        // The swing that charges begins. On the other screen its clock goes wrong.
        private static void ClockIsWrong(Player.NegMeleeState __instance)
        {
            if (!IsThird(__instance)) return;
            _running!._thirds++;
            _running._thirdAt = Time.time;
            if (__instance.parent == Own || _running._mode == Stalled) return;
            if (_running._heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            __instance.chargeStopwatchID = ChaosStopwatch.Begin(_running._mode == PlainSwing ? QuickClockSec : SlowClockSec, false, 0f, 0, 0);
        }

        // Host, stalled: the frame after its copy has let go is a long one, and in the one after that a blow comes first, as from the physics.
        private static void StandsStill(Player.NegMeleeState __instance)
        {
            if (!IsThird(__instance) || _running!._mode != Stalled || !_running.Test.IsHostRole || !__instance.holdReleased || _running._letGoFrame > 0) return;
            _running._letGoFrame = Time.frameCount;
            _running._heldFrames++;
            Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            LaneLink.Nap(StallMs);
        }

        private static bool MeetsABlow(Player.NegMeleeState __instance)
        {
            if (!IsThird(__instance) || _running!._mode != Stalled || !_running.Test.IsHostRole || _running._letGoFrame == 0 || Time.frameCount < _running._letGoFrame + 2 || _running._hit) return true;
            Diagnostics.SyncRecorder.StepApart("the blow comes before the swing that is due");
            _running.Strike(__instance.parent);
            return false;
        }

        private static bool IsOverdueStep(Player.SkillState cast) => _running != null && _running._go && _running._mode == Overdue && _running.Test.IsHostRole && cast.parent != null
            && cast.parent.playerID == _running._caster && cast.skillID == _running._id;

        // Host, overdue: the strike is due within the long frame.
        private static void StandsStillBefore(Player.SkillState __instance)
        {
            if (!IsOverdueStep(__instance) || _running!._letGoFrame > 0 || __instance.skillExecuted || !_running._entered) return;
            var picture = __instance.parent.anim.GetCurrentAnimatorStateInfo(0);
            if ((__instance.animExecTime - picture.normalizedTime) * picture.length > 0.5f * StallMs / 1000f) return;
            _running._letGoFrame = Time.frameCount;
            _running._heldFrames++;
            Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            LaneLink.Nap(StallMs);
        }

        private static bool BlowIsFirst(Player.SkillState __instance)
        {
            if (!IsOverdueStep(__instance) || _running!._letGoFrame == 0 || Time.frameCount < _running._letGoFrame + 2 || _running._hit) return true;
            Diagnostics.SyncRecorder.StepApart("the blow comes before the strike that is due");
            _running.Strike(__instance.parent);
            return false;
        }

        private static void Bursts(string __1)
        {
            if (_running != null && _running._go && Charges(_running._mode) && Wizard(_running._caster) is Player wizard && wizard.skillCategory == __1) _running._bursts++;
        }

        private const float RipeSec = 0.02f; // before it is due: the frame that is left

        private static bool IsMeant(Player.SkillState cast) => _running != null && _running._go && BySignature(_running._mode) && cast.parent != null && cast.parent.playerID == _running._caster && cast.skillID == _running._id;

        // Early, on the guest's own screen: the frame before its cast strikes lasts until the signature cuts it.
        private static bool Ripens(Player.SkillState __instance)
        {
            if (!IsMeant(__instance)) return true;
            if (_running!._mode == Iced) return !_running.Test.IsHostRole || _running._hit || !_running.StandsInTheHand();
            if (_running.Test.IsHostRole || _running._struck > 0) return true;
            if (!_running._ripe)
            {
                var picture = __instance.parent.anim.GetCurrentAnimatorStateInfo(0);
                _running._ripe = _running._id == Swirl || _running._entered && (__instance.isHoldSkill ? __instance.holdReleased
                    : Time.unscaledTime - _running._castAt > RipeSec && (__instance.animExecTime - picture.normalizedTime) * picture.length <= RipeSec);
                if (_running._ripe && _running._heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            }
            return !_running._ripe;
        }

        // Iced, on the host: its copy keeps the ball until the guest's signature is there.
        private bool StandsInTheHand()
        {
            if (_heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_caster, true);
            return true;
        }

        // Iced, on the host: the press that asks for the cast's work is here, and the blow came in this very frame, as from the physics.
        private static void IceComesFirst(int __0, int __1)
        {
            if (_running == null || !_running._go || _running._mode != Iced || !_running.Test.IsHostRole || __0 != _running._caster || __1 == 0 || _running._hit) return;
            if (!(Wizard(__0) is Player wizard) || !(wizard.fsm.currentState is Player.SkillState cast) || cast.skillID != _running._id) return;
            _running._ripe = true;
            _running.Strike(wizard);
        }

        private static void Strikes(Player.SkillState __instance)
        {
            if (IsMeant(__instance) || _running != null && _running._go && _running._mode == Overdue && __instance.parent.playerID == _running._caster && __instance.skillID == _running._id) _running!._struck++;
        }

        // The second swirl comes by the clock, where the signature has not cut it yet: only the first one is the cast.
        private static void StrikesItself(Player.SkillState __instance)
        {
            if (!(__instance is Player.UseFlameSwirl && __instance.skillExecuted)) Strikes(__instance);
        }

        // A basic arcana is no volley with a count of its own (StepShots.CountOf): here each step shows by what it sent.
        private int StepsNow()
        {
            if (_id != Streak) return StepShots.StepsOf(_caster);
            int sent = StepShots.Sent[_caster];
            if (sent == _sentBefore) return _streaks;
            _sentBefore = sent;
            return ++_streaks;
        }

        // The screen that is behind stands still after its first step, until something makes up for the next.
        private static bool Steps(Player.SkillState __instance)
        {
            if (_running == null || !_running._go || __instance.parent == null || __instance.parent.playerID != _running._caster) return true;
            if (TooMany(_running._mode)) return __instance.skillID != _running._id || _running.Forces(__instance);
            if (StepShots.MakesUp) _running._madeUp++;
            if (_running._madeUp > 0) return true;
            if (_running._mode == Loosed) return true;
            if (HoldsHost(_running._mode) != _running.Test.IsHostRole) return true;
            if (_running._mode == Held && CastHands.NextHasBegun(_running._caster, DashButton, out _)) return true;
            if (_running._mode == Late || _running._mode == LatePlain)
            {
                var anim = __instance.parent.anim;
                anim.Play(anim.GetCurrentAnimatorStateInfo(0).fullPathHash, -1, 0f);
            }
            else if (_running.StepsNow() < 1) return true;
            if (_running._heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            return false;
        }

        // The player's own screen makes no third step before its dash. The other one's is due as soon as the dash is told, or at once.
        private bool Forces(Player.SkillState cast)
        {
            int steps = StepsNow();
            if (steps < CutAt) return true;
            bool copy = cast.parent != Own;
            if (copy && _forced == 0 && (_mode == Surplus || CastHands.NextHasBegun(_caster, DashButton, out _)))
            {
                _forced++;
                if (_heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_caster, true);
                StepShots.Due(cast, true);
            }
            // Once made due it stays so for as long as it is not made.
            else if (!copy || _forced == 0 || steps > CutAt) StepShots.Due(cast, false);
            return true;
        }

        // The plain Water Blast sets up its blasts out of a coroutine: that stands still too.
        private static bool SetsUp(ref bool __result)
        {
            if (_running == null || !_running._go || _running._mode != LatePlain || _running.Test.IsHostRole || StepShots.MakesNow(_running._caster) || _running._madeUp > 0) return true;
            if (_running._heldFrames++ == 0) Diagnostics.SyncRecorder.CastSlowed(_running._caster, true);
            __result = true;
            return false;
        }

        private RunArcana Wanted(string id)
        {
            bool signature = _mode != LatePlain && !BySignature(_mode) && _mode != Overdue && !Charges(_mode) && (Array.IndexOf(Plain, id) < 0 || _mode == Held)
                && id != Scythe && id != Shield;
            return new RunArcana { Id = id, Signature = signature, Upgraded = signature };
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            foreach (string step in _steps) yield return Only(NameOfStep(step), () => Step(step));
        }

        public override Func<IEnumerable<string>> StepNames => () => _steps.Select(NameOfStep);

        private static string NameOfStep(string step) => step.Replace(' ', '-');

        private IEnumerator Step(string step)
        {
            string mode = step.Split(' ')[0], id = step.Split(' ')[1], name = NameOfStep(step);
            string caster = HoldsHost(mode) ? Guest.ToString() : "0";
            for (int tries = 1; tries <= MostTries; tries++)
            {
                // Another arcana in the place of one that still runs would never end as it should: Aqua Blitz kept its shield so.
                yield return Within(ArmLimitSec, () => Party().All(slot => IsFree(Wizard(slot))));
                Order("arm", id, caster, mode);
                yield return Within(ArmLimitSec, () => _mine == "ready" && GuestSays() == "ready");
                if (_mine != "ready" || GuestSays() != "ready")
                {
                    Test.Fail(name, $"not ready: host '{_mine}', guest '{GuestSays()}'");
                    yield break;
                }
                Order("go", id, caster, mode);
                yield return Within(CastLimitSec, () => _mine.StartsWith("made ", StringComparison.Ordinal) && GuestSays().StartsWith("made ", StringComparison.Ordinal));
                // The game may miss a press of this one frame, or the dash fell beside the time that it has.
                if (!Draws(mode) || tries == MostTries || WasDrawn(mode, id, Numbers(_mine), Numbers(GuestSays()))) break;
            }
            Judge(name, mode, id, Numbers(_mine), Numbers(GuestSays()));
        }

        // made, taken back, frames held back, cut, steps made up for
        private void Judge(string name, string mode, string id, int[] host, int[] guest)
        {
            if (Charges(mode))
            {
                JudgeCharged(name, mode, host, guest);
                return;
            }
            if (mode == Loosed)
            {
                JudgeLoosed(name, host, guest);
                return;
            }
            if (mode == Flown)
            {
                JudgeFlown(name, host, guest);
                return;
            }
            if (mode == Overdue)
            {
                JudgeOverdue(name, host, guest);
                return;
            }
            if (mode == Early)
            {
                JudgeEarly(name, host, guest);
                return;
            }
            if (mode == Iced)
            {
                JudgeIced(name, host, guest);
                return;
            }
            if (Draws(mode))
            {
                JudgeDraw(name, mode, id, host, guest);
                return;
            }
            if (TooMany(mode))
            {
                JudgeTooMany(name, mode, host, guest);
                return;
            }
            string both = $"host '{_mine}', guest '{GuestSays()}' (made, taken back, frames held back, cut, steps made up for)";
            if (host.Length != 5 || guest.Length != 5 || (ByDash(mode) ? guest : host)[3] == 0) Test.Fail(name, "the cast was not cut, so this proves nothing: " + both);
            else if (host[0] < 1 || (MakesSeveral(id) ? guest[1] < guest[0] - host[0] || guest[0] < host[0] : guest[0] - guest[1] != host[0])) Test.Fail(name, both);
            else if (host[3] != guest[3]) Test.Fail(name, "only one screen saw the cast cut: " + both);
            else if ((ByDash(mode) ? host[4] : HoldsHost(mode) ? guest[1] : guest[4]) == 0) Test.Fail(name, "neither screen was behind, so this proves nothing: " + both);
            else Test.Pass(name, both);
        }

        private void JudgeTooMany(string name, string mode, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (made, taken back, clocks put forward, cut by the dash, steps made up for)";
            int[] own = mode == Over ? guest : host, copy = mode == Over ? host : guest;
            if (host.Length != 5 || guest.Length != 5 || own[0] == 0 || own[3] == 0 || copy[2] == 0) Test.Fail(name, "no dash, or the other screen's step was not made due, so nothing was tested: " + both);
            else if (mode == Surplus && copy[0] <= own[0]) Test.Fail(name, "the copy was not ahead, so nothing was tested: " + both);
            else if (copy[3] == 0) Test.Fail(name, "the copy did not dash: " + both);
            else if (copy[0] - copy[1] != own[0] || own[1] != 0 || mode != Surplus && copy[1] != 0) Test.Fail(name, both);
            else Test.Pass(name, both);
        }

        private static int DueOf(string id) => id == Lunge ? LungesFirst : 0;

        private static bool WasDrawn(string mode, string id, int[] host, int[] guest)
        {
            bool byGuest = mode == Draw || mode == Window;
            int[] own = byGuest ? guest : host, copy = byGuest ? host : guest;
            return host.Length == 5 && guest.Length == 5 && own[0] == DueOf(id) && own[3] != 0 && copy[2] != 0 && (id != Shield || copy[4] != 0);
        }

        private void JudgeDraw(string name, string mode, string id, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (lunges, last spins or bursts, 0, copies put ahead, cut by the dash, the shield would have gone off before the dash was there)";
            int[] copy = mode == Draw || mode == Window ? host : guest;
            int[] own = mode == Draw || mode == Window ? guest : host;
            if (host.Length != 5 || guest.Length != 5) Test.Fail(name, "not both screens have told, so nothing was tested: " + both);
            else if (copy[2] == 0) Test.Fail(name, "the copy was not put ahead, for its moment never came, so nothing was tested: " + both);
            else if (id == Shield && copy[4] == 0) Test.Fail(name, "the copy was not put ahead by enough, the dash was there before it could go off, so nothing was tested: " + both);
            else if (own[3] == 0) Test.Fail(name, "its player's own screen did not dash, so nothing was tested: " + both);
            else if (own[0] != DueOf(id)) Test.Fail(name, $"its player's own screen dashed after {own[0]} instead of {DueOf(id)}, so nothing was tested: " + both);
            else if (copy[0] != DueOf(id)) Test.Fail(name, "the copy did more than its player: " + both);
            else if (copy[3] == 0) Test.Fail(name, "the copy did not dash: " + both);
            else Test.Pass(name, both);
        }

        private void JudgeCharged(string name, string mode, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (bursts, 0, clocks put wrong or frames stood still, cut by the blow, third swings)";
            int due = mode == PlainSwing ? 0 : 2;
            if (host.Length != 5 || guest.Length != 5 || host[4] != 1 || guest[4] != 1 || (mode == ChargedFriend ? guest : host)[2] == 0 || mode == Stalled && host[3] == 0)
                Test.Fail(name, "not one third swing on each screen with the other one disturbed, so this proves nothing: " + both);
            else if (host[0] != due || guest[0] != due) Test.Fail(name, $"not {due} bursts on both: " + both);
            else Test.Pass(name, both);
        }

        // The player's own cast was a frame from its strike as the signature cut it. The host's strikes in its own time or for the press: both must have struck, once.
        private void JudgeEarly(string name, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (struck, taken back, frames held back, the signature came, it was a frame from its strike)";
            if (host.Length != 5 || guest.Length != 5 || host[3] == 0 || guest[3] == 0 || guest[4] == 0) Test.Fail(name, "the signature did not cut it in time, so this proves nothing: " + both);
            else if (host[0] != 1 || guest[0] != 1) Test.Fail(name, both);
            else Test.Pass(name, both);
        }

        private void JudgeOverdue(string name, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (struck, 0, frames stood still, cut by the blow, 0)";
            if (host.Length != 5 || guest.Length != 5 || host[2] == 0 || host[3] == 0) Test.Fail(name, "no blow after a long frame of the host, so this proves nothing: " + both);
            else if (host[0] != 1 || guest[0] != 1) Test.Fail(name, both);
            else Test.Pass(name, both);
        }

        private void JudgeIced(string name, int[] host, int[] guest)
        {
            string both = $"host '{_mine}', guest '{GuestSays()}' (thrown, taken back, frames held back, frozen, the ice came just before the press was served)";
            if (host.Length != 5 || guest.Length != 5 || host[2] == 0 || host[4] == 0 || guest[0] != 1) Test.Fail(name, "the ice did not come with the press, so this proves nothing: " + both);
            else if (host[3] == 0 || guest[3] == 0) Test.Fail(name, "not both screens show the ice: " + both);
            else if (host[0] != 0 || guest[1] != 1) Test.Fail(name, both);
            else Test.Pass(name, both);
        }

        private static int[] Numbers(string said) =>
            said.StartsWith("made ", StringComparison.Ordinal) ? said.Split(' ').Skip(1).Select(int.Parse).ToArray() : new int[0];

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

        internal static int Back(int slot) => LateShots.TakenBack[slot] + LateShots.ThingsTakenBack[slot] + RefusedThings.TakenBack[slot] + UnthrownBalls.PutBack[slot];

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (isNew) _mine = "";
            if (order.Length < 5) return;
            _id = order[2];
            _caster = int.Parse(order[3]);
            _mode = order[4];
            var wizard = Wizard(_caster);
            var wanted = Wanted(_id);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _go = _pressed = _entered = _hit = _dashed = _cut = _ripe = false;
                    _bursts = _thirds = _letGoFrame = _flown = 0;
                    _hung.Clear();
                    _struck = _heldFrames = _madeUp = _streaks = _sentBefore = _forced = 0;
                    _drawsSince = 0f;
                    _arrived = _wasAhead = false;
                    ShortLunges(_id == Lunge);
                    if (wizard == Own && !Wears(wizard)) Equip();
                    if (Draws(_mode) && !Versus && Test.IsHostRole)
                    {
                        HostPlaces.Put(wizard, GoesFrom);
                        HostPlaces.Put(Wizard(_caster == 0 ? Guest : 0), OutOfTheWay);
                    }
                    if (_id == Whip && Test.IsHostRole) HostPlaces.Put(Wizard(_caster == 0 ? Guest : 0), (Vector2)wizard.transform.position + WhipReach * Vector2.right);
                }
                if (!Wears(wizard) || !IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                if (new[] { 0, Guest }.Count(slot => SpellSweepProof.CooldownIsToCome(Wizard(slot)) || SpellSweepProof.HasBuff(Wizard(slot))) > 0) return;
                wizard.cooldownManager.ResetCooldowns();
                if (_id == Swirl) wizard.skillsDict[Swirl].skillExecuted = true; // as after every earlier one: the game does not take it back
                StepShots.Sent[_caster] = 0;
                _backBefore = Back(_caster);
                LateShots.BrokenInFlight[_caster] = 0;
                Reply(order, "ready");
                return;
            }
            if (isNew) _go = true;
            if (Test.IsHostRole && (wanted.Signature || BySignature(_mode)) && !_entered && !wizard.overdriveReady) wizard.OverdriveProgress = 100f;
            if (!_entered && wizard.fsm.currentState is Player.SkillState state && state.skillID == _id)
            {
                _entered = true;
                _castAt = now;
            }
            if (!_entered) return;
            int steps = StepsNow();
            if (Test.IsHostRole)
            {
                if (!_hit && !ByDash(_mode) && !Charges(_mode) && _mode != Overdue && _mode != Iced && wizard.fsm.currentState is Player.SkillState cast && cast.skillID == _id && (_mode == Loosed ? _flown > 0 : _mode == Flown ? steps >= CutsAt && GuestSays() == "far" : HoldsHost(_mode) ? steps >= 1 && GuestSays() == "far" : steps >= CutsAt)) Strike(wizard);
            }
            else if (_mode == Flown && _flown > 0 && now - _castAt <= AfterSec) Reply(order, "far");
            else if ((_mode == Surplus || HoldsHost(_mode) && !ByDash(_mode) && !Charges(_mode) && _mode != Overdue) && steps >= FarAt(_id) && now - _castAt <= AfterSec) Reply(order, "far");
            _cut |= _mode == Early ? wizard.fsm.currentStateName == Finisher : ByDash(_mode) ? wizard.fsm.currentState is Player.BaseDashState
                : _mode == FallBehind || _mode == FallAhead ? wizard.fsm.currentStateName == Falls : PlayerStateSync.IsStunned(wizard);
            if (_mode == Loosed && _flown == 0) _ripe = _cut;
            if (now - _castAt > SeenSec && _mine == "")
            {
                if (_heldFrames > 0 && _go) Diagnostics.SyncRecorder.CastSlowed(_caster, false);
                _go = false;
                if (BySignature(_mode)) Reply(order, $"made {_struck} {(_mode == Iced ? Back(_caster) - _backBefore : 0)} {_heldFrames} {(_cut ? 1 : 0)} {(_ripe ? 1 : 0)}");
                else if (_mode == Loosed) Reply(order, $"made {_flown} 0 {_heldFrames} {(_cut ? 1 : 0)} {(_ripe ? 1 : 0)}");
                else if (_mode == Overdue) Reply(order, $"made {_struck} 0 {_heldFrames} {(_cut ? 1 : 0)} 0");
                else if (Charges(_mode)) Reply(order, $"made {_bursts} 0 {_heldFrames} {(_cut ? 1 : 0)} {_thirds}");
                else if (Draws(_mode)) Reply(order, $"made {_struck} 0 {_heldFrames} {(_cut ? 1 : 0)} {(_wasAhead ? 1 : 0)}");
                // An arrow that the blow broke in the hand there and in flight here was made on both screens, and is seen to break on both.
                else Reply(order, $"made {StepShots.Sent[_caster]} {Back(_caster) - _backBefore - LateShots.BrokenInFlight[_caster]} {(_mode == Flown ? LateShots.BrokenInFlight[_caster] : _heldFrames)} {(_cut ? 1 : 0)} {_madeUp}");
            }
        }

        private void Strike(Player wizard)
        {
            _hit = true;
            if (_mode == FallBehind || _mode == FallAhead)
            {
                wizard.fsm.ChangeState(Falls, true);
                return;
            }
            bool ice = _id == Lance || _mode == Iced;
            var by = Wizard(_caster == 0 ? Guest : 0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "StepsCut", damage = 1 + 2 * wizard.health.CurrentShieldValue, canHitStun = !ice, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                elementType = ice ? ElementType.Water : ElementType.Neutral, freezeChance = ice ? 1e6f : 0f, freezeDuration = 1f,
            }, by);
        }

        private const string Falls = "Fall";

        // The dash of an earlier step is taken off again: the Bubble Dash works in steps too, so over-UseEarthAxe held up its bubbles and counted them in place of the axe's swings
        // (steps-cut-2-versus 2026-12-30_21-14-21), and was right whenever it was played alone.
        private static readonly RunArcana PlainDash = new RunArcana { Id = MomentTable.PlainDash };

        private bool Wears(Player wizard) => PlayerConfigSync.Is(wizard.assignedSkills[SlotOf(_id)], Wanted(_id))
            && (SlotOf(_id) == DashButton || PlayerConfigSync.Is(wizard.assignedSkills[DashButton], PlainDash))
            && (!BySignature(_mode) || wizard.assignedSkills[ArcanaSlot + 1]?.skillID == Finisher && PlayerConfigSync.ArcanaOf(wizard.assignedSkills[ArcanaSlot + 1]).Signature)
            && (_id != Dragon || OtherDragons.All(other => wizard.assignedSkills.Any(arcana => arcana != null && arcana.skillID == other)));

        private void Equip()
        {
            var wanted = Wanted(_id);
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++) if (wanted.Signature || BySignature(_mode)) arcana[i].Signature = false;
            Wardrobe.Put(arcana, SlotOf(_id), wanted);
            if (SlotOf(_id) != DashButton) Wardrobe.Put(arcana, DashButton, PlainDash);
            if (BySignature(_mode)) Wardrobe.Put(arcana, ArcanaSlot + 1, new RunArcana { Id = Finisher, Signature = true, Upgraded = true });
            for (int i = 0; _id == Dragon && i < OtherDragons.Length; i++) Wardrobe.Put(arcana, ArcanaSlot + 1 + i, new RunArcana { Id = OtherDragons[i] });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            float now = Time.unscaledTime;
            var state = new InputState { AimVector = Vector3.right };
            if (_down && Charges(_mode))
            {
                // Up in the frame in which the own swing goes off charged, or well before that.
                bool isThird = Own != null && Own.fsm.currentState is Player.NegMeleeState swing && swing.skillID == _id && !swing.useBaseMAS && _thirds > 0;
                _down = now < _releaseAt && !(isThird && (_mode == PlainSwing ? Time.time - _thirdAt > PlainAfterSec : ((Player.NegMeleeState)Own!.fsm.currentState).holdReleased));
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(_button);
                return state;
            }
            if (_down && _id == Scythe && Draws(_mode) && !_dashed)
            {
                // Down for all three swings, until the last one is charged.
                _down = now < _releaseAt && !(Own != null && Own.fsm.currentState is Player.UseChaosScytheBasic third && !third.useBaseMAS && third.holdReleased);
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(_button);
                return state;
            }
            if (_down)
            {
                // A held one goes up in the frame after its dash has begun, so the host hears of both together.
                _down = _mode == Held && _dashed ? !(Own.fsm.currentState is Player.BaseDashState) && now < _releaseAt : now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(_button);
                return state;
            }
            if (!_go || _caster != InputCapture.LocalSlot || Own == null) return state;
            int button = SlotOf(_id);
            if (_pressed)
            {
                if ((_mode == Early && _ripe || _mode == Iced && _struck > 0) && !_dashed)
                {
                    _dashed = _down = true;
                    _releaseAt = now + TapSec;
                    _button = InputCapture.GameplayActions[ArcanaSlot + 1];
                    state.PressedButtons.Add(_button);
                    state.HeldButtons.Add(_button);
                    return state;
                }
                if (Draws(_mode) && (_dashed || !(Own.fsm.currentState is Player.SkillState) || _drawsSince == 0f || Time.time - _drawsSince < DashInDrawSec)) return state;
                if (!ByDash(_mode) || _dashed || !Draws(_mode) && StepShots.StepsOf(_caster) < CutAt || _mode == Surplus && GuestSays() != "far") return state;
                _dashed = true;
                button = DashButton;
            }
            else if (!IsFree(Own) || (Wanted(_id).Signature ? !Own.overdriveReady : BySignature(_mode) && !Own.overdriveReady || !Own.assignedSkills[button].IsReady())) return state;
            _pressed = _down = true;
            _releaseAt = now + (Charges(_mode) || _id == Scythe && !_dashed ? LongestHoldSec : _mode == Held && _dashed ? HeldSec : TapSec);
            _button = InputCapture.GameplayActions[button];
            state.PressedButtons.Add(_button);
            state.HeldButtons.Add(_button);
            return state;
        }

        protected override void Judge(bool isHost)
        {
            ShortLunges(false);
            _running = null;
        }
    }
}
#endif
