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
    // step-ways(-versus)     the signatures that take the aim anew at each step, while their player turns one and a half times a second: Tornado, Fireball, Earth Cascade; Hammer Throw;
    //                        and the Chaos Weapons, which take the aim as another arcana strikes: here one swing
    //                        and what is left of a push of the stick that the other screen never saw (look-, and ways-UseSonicBoomFlicked)
    // wall-places(-versus)   the arcana that ask whether a wall is at a place some units away, while the guest's screen gives the wrong answer for some of them:
    //                        the great Meteor Storm, Flame Trap, Throw Boulder; and three whose thing stands where a way meets a wall, while the guest's screen takes
    //                        such ways for half of what they are: Fire Wall, Water Blast, Ion Spike,
    //                        Air Wave, Plant Barrage, Mortal Coil, Shock Lace, Shatter Stone
    // Both wizards cast each of them Casts times.
    //   ways-<arcana>-<caster>    as many steps on both screens, and each the same way.
    //                             Without the fix: in StepWays.cs let Agreed begin with "return way;". Expected then: all of them fail, but not those of the weapons: for these let WayOfCast return
    //                             wizard.GetInputVector(mouse, move, facing) at once.
    //                             The Fireballs also turn their wizard to the same side at each step, though the aim of a friend's wizard is the opposite one here just then
    //                             (StepWays.LooksAway). Without the fix: in StepWays.cs let WayOfStep leave out the line with Face(arcana.parent, agreed). Expected then: both ways-ShootFireball-* fail.
    //                        UseEarthCascade: the words of its rows come RowWordsLateMs late, so the copy is always there before them. Without the fix: in StepWays.cs let RowMayCome begin with
    //                             "if (!RowsBegun(__instance)) return true;". Expected then: both ways-UseEarthCascade-* fail with the first number, and each-step-told.
    //                        ThrowIceLance and ShootBallLightning are tapped: the button is up before the arm is. Without the fix: in HeldWays.cs let WayThere begin with
    //                             "way = Vector2.zero; return false;". Expected then: ways-ThrowIceLance-* and ways-ShootBallLightning-* fail.
    //                        UseEarthDrill, empowered: the way of the second dash as it begins and as it ends, and then the side to which the wizard looks. So a drill that the host's word turns on
    //                             its player's own screen shows too. On the other screen the aim is the opposite one just then. Without the fix: in StepWays.cs let AsTold begin with "return way;" and SecondDrillMayGo with
    //                             "return true;". Expected then: ways-UseEarthDrill-* fail, 1800 apart.
    //                        UseSonicBoom: on the screen that is not its player's all booms seem to have struck at once, and the aim turns away one frame before the end (BoomSteering.NoneFlies). Without the fix: in BoomSteering.cs let
    //                             StillSteers begin with "return;". Expected then: ways-UseSonicBoom-* fail, 900 on its player's screen and 0 on the other.
    //                             The numbers before the last two are the ways of the twelve throws; on the other screen the aim is the opposite one as each comes. Without the fix: in
    //                             BoomSteering.cs let MayThrow leave out "__instance.inputVector = told;". Expected then: from the second throw on 1800 or -900 on the other screen.
    //                             The last number is the way of the last boom in the end. Without the fix: in BoomSteering.cs let TurnAll begin with "return;". Expected then: 900 on its player's
    //                             screen and 1010 or 790 on the other.
    //                             Each throw from the second on turns the copy to its way, though it looked the other way just then (StepWays.LooksAway). Without the fix: in BoomSteering.cs let
    //                             MayThrow leave out "StepWays.Face(__instance.parent, told);". Expected then: ways-UseSonicBoom-* fail, the sides after "looks" differ.
    //                             After "looks" stands for each throw from the second on, as its picture begins: the side of the wizard's picture (0 up, 1 right, 2 down, 3 left), then the
    //                             way of the throw in tenths of a degree (0 right, 900 up). So 1:0 is right, and 0:0 a picture upwards of a throw to the right, never "no picture yet".
    //                             And the last boom that the copy throws before the turn comes as far to the right as the player's own, in the middle of nine casts (BoomsAside). Without the fix: in
    //                             Network/AimTrail.cs let CopyThrows add 0.025f. Expected then: ways-UseSonicBoom-* fail ("further aside").
    //                             The aim turns in a picture in which no input is due, and goes out in that very one. Without the fix: in Network/SteeredAim.cs let GoesOut be asked by nobody
    //                             (InputCapture.SendIsDue). Expected then at 120 pictures a second: "the turned aim did not go out at once", and the copy's booms come further aside.
    //                        UseSonicBoomFlicked: the aim is at rest, but for one frame in which it points up, and the other screen does not see that (PressFacing.MissedAim). The words of the throws and of the end say
    //                             the way too, so what shows it is how far aside the first booms came: they are never turned.
    //                             Without the fix: in PressFacing.cs, LooksWhereItsPlayerDid, let it return where __1 is true. Expected then: both fail ("further aside", by 5 units and more).
    //   look-after-a-tap-guest    a touch of the walking stick whose side the host never hears of turns the guest's wizard, and it still looks there a second later, on both screens.
    //                             Without the fix: in PressFacing.cs let ComeToStand begin with "return;". Expected then: it fails, turned back to where the host's looked.
    //   look-after-a-tap-host     the same with the host's wizard, whose side the guest never hears of: the guest's copy looks there as it comes to stand, not only when the host's news turns it.
    //                             Without the fix: in PressFacing.cs let ComeToStand return where NetManager.IsHost is false. Expected then: it fails, "stood another way" for 6 pictures and more.
    // Scenarios "whirl-behind" and "whirl-behind-versus", of their own because a cast is held back on one screen, which the comparison is not asked about there (their lines in the suite):
    //   whirl-behind-<caster>     the copy of a whirling wizard is behind as its player has gone on to the next arcana, aimed the other way (WhirlBehind). It neither turns nor goes back.
    //                             Without the fix: in CastHands.cs let IsBehindItsPlayer be asked nowhere in PressFacing.cs. Expected then: both fail, two units back.
    // step-ways-3p, step-ways-versus-3p:
    //   ways-<WithFriend>-<caster>  the same as above, and on the third player's screen too: its copy of the other guest's wizard goes by a word that the host passed on. The casts of both wizards give
    //                             each of the three screens steps of others to count for each-step-told. Until 30 December only the tap was played here, nobody cast, and the count was 0 of 0.
    //                             Without the fix: in StepWays.cs let Waits return false at once, and Agreed go on as if StepTold had said false. Expected then: ways-ShootFireball-* and each-step-told fail.
    //   look-after-a-tap-friend   the guest's wizard, and only the third player's screen never hears of the side. Without the fix: in Network/PressLook.cs let IsRightHere leave out "|| looks == hosts".
    //                             Expected then: it fails like -host.
    //   places-<arcana>-<caster>  the same clouds stood on both screens, each where the storm's middle puts it ("astray") and with its meteors round it ("rains-beside"), and the traps and the boulder on the same side of the wall.
    //                             Without the fix: in WallPlaces.cs let Hear begin with "return;". Expected then: all of them fail, was-wrong too. The storm's alone: in WallReach.cs let MoveWhole leave out
    //                             the line with Rewrite ("rains-beside" on the guest), or in WallPlaces.cs let Step return right - old ("astray", in versus).
    //   reach-<arcana>-<caster>   the way was as long on both screens, and what struck stood in the same place at last. Without the fix: in WallReach.cs let Hear begin with "return;" and let
    //                             Agreed return own. The places alone: write the body in Move after the transform, "body.position += by" (Water Blast), or leave out WallMade (Fire Wall).
    //                             A guest's own Mortal Coil has struck and is back before any word can come, so its place is judged only for the host's.
    // In reach-UseShatterStone the wizard is put back from the wall before each cast, so that the word always changes the way, and the word comes at once, while the stone rises, and once it
    // stands. Without the fix: in WallReach.cs leave out the loop with CarrierOf. Expected then: -guest fails in all three casts, 0.5 units and more.
    // Every meteor of the storm has to come down, with only FewMeteors in the game's pool. Without the fix: in MeteorPool.cs let Next leave out MakeRoom ("lost" on both screens).
    // places- also asks the traps and the boulder themselves where they were. Until 29 December both read only what the mod had written down.
    //   dragon-at-wall-<caster>   a Shock Dragon that begins WallAhead units before a wall and could fly twice as far: it turns back at the wall, as often on both screens, and strikes at its wizard
    //                             in the same place. No edge decides here, as in the laps of swing-turn, whose dragons mind no walls. It guards what works; no repair of the mod belongs to it.
    //                             The wall is the room's where one has firm ground before it, else the test's own (TestWall). A cast whose wizard does not stand before it does not count, and is said.
    //   axe-at-wall-<caster>      the axe that a charged Earth Axe basic throws at a wall strikes in the same place on both screens, from ten distances (AxeAtWall). Without the fix: in
    //                             AxeWalls.cs let HasLooked begin with "return;". Expected then: both fail, more than two units apart where only one screen's axe saw the wall at its first look.
    //   was-wrong                 wall-places: the guest had to put something right, or nothing was tested
    [Scenario("step-ways")]
    [Scenario("step-ways-versus")]
    [Scenario("step-ways-3p")]
    [Scenario("step-ways-versus-3p")]
    [Scenario("wall-places")]
    [Scenario("wall-places-versus")]
    [Scenario("whirl-behind")]
    [Scenario("whirl-behind-versus")]
    //   dragon-past-wall-<caster> the same, but the guest's screen does not notice that wall: its dragon rises where the host's does all the same, and in the same turn. That of the
    //                             guest's own wizard is ahead of the host's word by the round trip and may have begun one turn more by then.
    //                             Without the fix (ShotPlaceSync.cs, DragonMetWall returns at once) it flies on until the word that the host's comes down, and rises units away.
    //   dragon-no-wall-host       the other way about: the host's screen does not notice the wall, and its dragon flies on and turns. The guest's copy touches it and does all the same what the
    //                             host's does. Without the fix (ShotPlaceSync.cs, DragonMayMeetWall returns true) it rises at the wall, without a turn. Only for the host's wizard: the own dragon
    //                             of a guest is ahead of every word.
    internal sealed class StepsAndWallsProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // wide and empty
        private const int ArcanaSlot = 2, Casts = 3;
        private const float ArmLimitSec = 20f, CastLimitSec = 12f, AfterSec = 2.5f, TapSec = 0.1f; // a storm of 18 meteors takes 1.4 s
        private const float TurnsPerSec = 1.5f, SameDegrees = 1f;
        private const int WrongAt = 0x15; // the first, third and fifth place of a cast

        private static readonly string[] InSteps = { "SummonTornado", Fireball, Cascade, Hammer, Weapons, "ThrowIceLance", "ShootBallLightning", Boom, Flicked, Drill }; // the drill last: it let a ring of weapons go that was still up (2027-01-02_08-28-01)
        private const string Weapons = "UseChaosWeapons", Hammer = "UseHammerThrow", Boom = "UseSonicBoom", Cascade = "UseEarthCascade";
        private const string Drill = "UseEarthDrill";
        private static readonly AccessTools.FieldRef<Player.UseEarthDrill, Vector2> DrillWay = AccessTools.FieldRefAccess<Player.UseEarthDrill, Vector2>("drillVector");
        private const int RowWordsLateMs = 50; // three frames, of the 250 that a copy waits
        private const string Flicked = "UseSonicBoomFlicked", TapStep = "look-after-a-tap-", Tap = "tap", ByFriend = TapStep + "friend";
        private const float TapWalkSec = 0.06f, TapLooksSec = 1f; // the guest puts its own wizard right after 0.15 s and the way there
        private const float TapsAfterSec = 0.1f; // whoever misses its side has to know of the tap before the stick of it comes
        private const int StandsWrongFrames = 3;     // of the copy. The host's news turns it after 0.1 s, six pictures, and the way there
        private static readonly string[] Held = { "ThrowIceLance", "ShootBallLightning" };
        // The middle one of so many counts (BoomsAside): of three, a sound state failed one step in 16 (rehearsals of 2026-12-30).
        private const int BoomCasts = 9;
        private const string AsideOf = "; aside ";
        private const string UnsaidOf = "; turn unsaid "; // on the caster's own screen: in how many pictures its turned aim did not go out, and how many ms it waited
        private const float SlotIsOffSec = 0.002f, TurnsAtLatestSec = 0.05f;
        private bool _turnsNow;
        private const float BoomTurnsAfterSec = 0.25f; // the first booms are out by then, and more are to come
        private static readonly string[] AtWalls = { "SummonMeteorStrike", "UseFlameTrap", "UseThrowBoulder" };
        private const string Spikes = "UseIonSpike"; // three of them, each with its own way: one more cast right at the wall, where only the way of the first is put right
        private const float RightAtTheWall = 0.25f, StillRightAtIt = 0.5f;
        private static readonly string[] Reaching = { "SummonFireWall", "UseWaterBlast", Spikes,
            // These get the number for the question only from a part of the dice that was made for it.
            "UseAirWave", "UsePlantBarrage", "UseMortalCoil", "UseShockLace",
            Stone }; // rises from the answer to a place that it worked out from it
        private static readonly string[] Plain = { "UseAirWave", "UsePlantBarrage", "UseMortalCoil", "UseShockLace", Stone }; // one way a cast
        private const string Dragon = "UseShockDragon", PastWall = "past-wall", NoWall = "no-wall"; // NoWall: one that the host's lets through. PastWall: an order for a dragon that the guest's wall lets through
        private const int MostNotCounted = 3;
        private const string Gone = "gone";
        private const float GoneSec = 5f;
        // Sonic Booms fly half a unit aside on the two screens. Beside the edge of a wall one is stopped by it only here and flies 6 units on only there (step-ways-versus
        // 2026-12-30_11-47-50, 36.7 s: the wall at (32 to 34, -17); step-ways 10-55-02, 39.7 s: that at (2 to 3, 22)). From these places none comes to an edge.
        // In co-op they stood at y -6 at first, on the very edge of the pit below: sometimes one fell in, 30 ms after it was "ready", and the press for the cast was lost (step-ways 2026-12-30_16-02-02,
        // 171.1 s: "too few booms were seen"). (-3, -5.5) was on an edge too (17-19-44). So the place is moved from there towards the middle until no pit is near, the same on both screens.
        private Vector2 BoomsFrom => Versus ? new Vector2(19f, -22f) : ClearOfPits(new Vector2(0f, -5.5f));
        private Vector2 BoomsPast => Versus ? new Vector2(29f, -22f) : ClearOfPits(new Vector2(-3f, -5.5f)); // the other wizard: never in their way
        private const float PitAway = 0.6f, PitStep = 0.25f;

        // The hub's wizards first stand at its middle, (0, 0).
        private static Vector2 ClearOfPits(Vector2 at)
        {
            while (at.magnitude > PitStep && Physics2D.OverlapCircle(at, PitAway, ChaosCollisions.layerPit) != null) at = Vector2.MoveTowards(at, Vector2.zero, PitStep);
            return at;
        }
        private const float WallAhead = 3f, WallWithin = 0.5f, LooksFar = 40f;
        private Vector2 _dragonFrom;                                      // where its wizard stands before the wall
        private int _touches;                                          // of walls by the caster's dragons, on this screen
        private bool _past, _noWall;
        private int _met;                                              // walls that the guest's copy touched while the host's did not notice them
        private int _missed;                                           // walls that this screen did not notice
        private readonly List<float> _rises = new List<float>();       // where they rose: x
        private int _turns;                                            // that they had made by then
        private readonly List<float> _strikes = new List<float>();     // where they came down: x
        private static StepsAndWallsProof? _running;
        private readonly AxeAtWall? _axe;
        private readonly WhirlBehind? _whirl;
        private const string WhirlOrder = "whirl", WhirlStepName = "whirl-behind-";
        private static readonly Vector2 BesideAWall = new Vector2(37.6f, -12.4f);
        private const string AxeOrder = "axe", AxeStepName = "axe-at-wall-";
        private const float HalfOf = 0.5f, SameLength = 0.5f;
        private const float SamePlace = 0.4f; // an Ion Spike that is put right twice is 0.5 off; the wizards of two screens stood at most 0.06 apart (wall-places 2026-12-29_06-18-08)
        private static readonly string[] Flying = { "UseAirWave", "UsePlantBarrage" }; // how far they came; of the others, where they were last
        private const string Nothing = "nothing", Stands = "; stands ", Looked = "; looks ", Fireball = "ShootFireball", AtOnce = "UseMortalCoil", Storm = "SummonMeteorStrike", Boulder = "UseThrowBoulder", Stone = "UseShatterStone";

        private const float StormSec = 5f;          // its last meteor is down
        private const int FewMeteors = 6, FewestOfAStorm = 7; // the first, and one for each cloud near the middle
        private static readonly float[] WordComesLate = { 0f, 0.05f, 0f }; // the stone rises for 0.13 s and bursts at 0.28 s: as soon as can be, while it rises, and the third time once it stands
        // By the clock, 0.2 s after the word had come, that was the moment of the burst: it came too late for a stone that burst after 0.265 s (wall-places-versus 2027-01-01_04-00-17).
        private const int OnceItStands = 2;
        private static readonly AccessTools.FieldRef<ShatterStone, bool> HasRisen = AccessTools.FieldRefAccess<ShatterStone, bool>("riseComplete");
        private static bool NoStoneRises() => SceneThings.All<ShatterStone>().All(stone => HasRisen(stone));
        private const float RoomAhead = 1.2f, PutBackTo = 1.5f; // halved, that is more than what is left as it is (0.25)

        private const int Third = 2;
        private static readonly string[] WithFriend = { Fireball, "ThrowIceLance" }; // a word of each step, and one of the end of holding
        private readonly bool _walls, _withFriend;
        protected override string? CannotRun => !_withFriend ? base.CannotRun : Guests == 2 ? null : "this test is written for two guests";
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("StepsAndWalls", true, 0);
        private BossRoomEventHandler? _room;
        private string _mine = "", _id = "";
        private int _caster = -1;
        private static readonly AccessTools.FieldRef<Player.UseThrowBoulder, bool> IsThrown = AccessTools.FieldRefAccess<Player.UseThrowBoulder, bool>("boulderThrown");
        private bool _flicks, _flicked, _leftIt, _copyRan;
        private int _stoodWrong;
        private float _tapsAfter;
        private FacingDirection _lookedAt;
        private float _tapAt;
        private bool _go, _pressed, _down, _entered, _swung;
        private float _pressedAt, _releaseAt, _castAt, _putAt;
        private int _rightBefore, _rightSeen;
        private readonly HashSet<int> _before = new HashSet<int>();                       // attacks of an earlier cast that are still there
        private readonly Dictionary<int, float> _stood = new Dictionary<int, float>();    // each attack of this cast: its x; every cast goes to the right

        public StepsAndWallsProof(IScenarioHost test) : base(test, test.ScenarioName.IndexOf("-versus", StringComparison.Ordinal) >= 0)
        {
            _withFriend = test.ScenarioName.EndsWith("-3p", StringComparison.Ordinal);
            _walls = test.ScenarioName.StartsWith("wall-places", StringComparison.Ordinal);
            _running = this;
            if (_walls) _axe = new AxeAtWall(!test.IsHostRole);
            else if (test.ScenarioName.StartsWith("whirl-behind", StringComparison.Ordinal)) _whirl = new WhirlBehind();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "HandleWallCollision"), prefix: new HarmonyMethod(typeof(StepsAndWallsProof), nameof(DragonAtWall)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "HandleWallCollision"), prefix: new HarmonyMethod(typeof(StepsAndWallsProof), nameof(HostsDragonAtWall)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "CreateDropBurst"), prefix: new HarmonyMethod(typeof(StepsAndWallsProof), nameof(DragonStrikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "Update"), prefix: new HarmonyMethod(typeof(StepsAndWallsProof), nameof(DragonRises)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthDrill), "OnEnterVars"), postfix: new HarmonyMethod(typeof(StepsAndWallsProof), nameof(DrillBegins)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthDrill), "OnExit"), prefix: new HarmonyMethod(typeof(StepsAndWallsProof), nameof(DrillEnds)));
            GuestClaims.BelieveAll = true;
            StepWays.Untold = StepWays.Told = 0;
            StepWays.LooksAway = BoomSteering.NoneFlies = !_walls;
            WallPlaces.Corrected = WallPlaces.InTime = 0;
            WallPlaces.Wrong.Clear();
            WallPlaces.Lie = _walls && !test.IsHostRole ? WrongAt : 0;
            WallReach.Corrected = 0;
            WallReach.Lie = _walls && !test.IsHostRole ? HalfOf : 1f;
            WallReach.HoldsWordSec = 0f;
            WallReach.HoldsWordUntil = null;
            InputCapture.SetScriptedProvider(Poll);
        }

        // Flame Trap and the weapons are cast as no signature. The others work in steps, or with a storm, only as one; a boulder is the same in both.
        private static bool AsSignature(string id) => id != "UseFlameTrap" && id != "UseThrowBoulder" && id != Weapons && id != Hammer && id != Drill && id != Boom && Array.IndexOf(Held, id) < 0 && Array.IndexOf(Plain, id) < 0 && id != Dragon;

        private static RunArcana Wanted(string id) => new RunArcana { Id = id, Signature = AsSignature(id), Upgraded = AsSignature(id) || id == Drill };

        private string[] Mine => _walls ? AtWalls.Concat(Reaching).Concat(new[] { Dragon, PastWall, NoWall }).ToArray() : InSteps;
        private static int[] CastersOf(string id) => id == NoWall ? new[] { 0 } : new[] { Guest, 0 };
        private string NameOfStep(string id, int caster) => id == PastWall ? "dragon-past-wall-" + NameOf(caster) : id == NoWall ? "dragon-no-wall-" + NameOf(caster) : id == Dragon ? "dragon-at-wall-" + NameOf(caster) : $"{(Array.IndexOf(Reaching, id) >= 0 ? "reach" : _walls ? "places" : "ways")}-{id}-{NameOf(caster)}";
        public override Func<IEnumerable<string>> StepNames => () => _whirl != null ? new[] { Guest, 0 }.Select(caster => WhirlStepName + NameOf(caster)) : _withFriend ? WithFriend.SelectMany(id => new[] { Guest, 0 }.Select(caster => NameOfStep(id, caster))).Concat(new[] { ByFriend }) : Mine.SelectMany(id => CastersOf(id).Select(caster => NameOfStep(id, caster))).Concat(new[] { Guest, 0 }.Select(caster => (_walls ? AxeStepName : TapStep) + NameOf(caster)));

        private IEnumerator TapStepOf(string name, int caster)
        {
            var wrong = new List<string>();
            string last = "";
            int same = 0;
            for (int tap = 1; tap <= Casts; tap++)
            {
                Order(Tap, tap.ToString(), caster.ToString(), name);
                string FriendSays() => name == ByFriend ? GuestSays(Third) : GuestSays();
                yield return Within(ArmLimitSec, () => _mine.StartsWith("looks ", StringComparison.Ordinal) && GuestSays().StartsWith("looks ", StringComparison.Ordinal) && FriendSays().StartsWith("looks ", StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'" + (name == ByFriend ? $", the third '{FriendSays()}'" : "");
                if (_mine == "" || _mine != GuestSays() || _mine != FriendSays()) wrong.Add(_mine == "" || GuestSays() == "" || FriendSays() == "" ? $"tap {tap}: nothing was tested, a wizard was not free for it: {last}" : $"tap {tap}: {last}");
                else same++;
            }
            if (same == Casts) Test.Pass(name, $"{same} taps, the last: {last}");
            else Test.Fail(name, string.Join("; ", wrong.ToArray()));
        }

        // The wizard is tapped to the side that it does not look to: up, or right if it looks up.
        private void ObeyTap(string[] order, bool isNew, float now)
        {
            int caster = int.Parse(order[3]);
            var wizard = Wizard(caster);
            bool byFriend = order[4] == ByFriend, misses = byFriend ? InputCapture.LocalSlot == Third : wizard != Own;
            if (isNew)
            {
                _go = false; // the last cast is over, and this is no order for another
                _caster = caster;
                _tapAt = 0f;
                _leftIt = _copyRan = false;
                _stoodWrong = 0;
                _tapsAfter = caster == 0 || byFriend ? TapsAfterSec : 0f;
            }
            if (_tapAt == 0f)
            {
                if (!IsFree(wizard)) return;
                _tapAt = now;
                _lookedAt = wizard.facingDirection;
                // A copy that misses it walks as long, but the way it looks already: so it does not turn by the push, and it is not another state on one screen (the rehearsal of STICKFLICK3).
                PressFacing.WalksInstead = misses ? WayOf(_lookedAt) : Vector2.zero;
                Diagnostics.SyncRecorder.StepApart("a wizard takes a step to a side that the other screen does not hear of");
                return;
            }
            var way = TapWay == Vector2.up ? FacingDirection.Up : FacingDirection.Right;
            if (caster == Guest && wizard == Own && now - _tapAt > TapSec * 2f && wizard.facingDirection != way) _leftIt = true; // the host's turns only as it hears of it
            bool atOnce = misses && !Test.IsHostRole; // it is judged how soon this copy looks there
            if (atOnce)
            {
                string state = wizard.fsm.currentStateName;
                if (state == "Run") _copyRan = wizard.facingDirection == _lookedAt;
                else if (_copyRan && state == "Idle" && wizard.facingDirection != way) _stoodWrong++;
            }
            if (now - _tapAt < TapLooksSec || _mine != "") return;
            PressFacing.WalksInstead = Vector2.zero;
            if (atOnce && !_copyRan) Reply(order, "nothing was tested, the copy did not run the way it had looked");
            else Reply(order, "looks " + wizard.facingDirection + (_leftIt ? ", not all the time" : "") + (_stoodWrong > StandsWrongFrames ? $", stood another way for {_stoodWrong} pictures first" : ""));
        }

        private static Vector2 WayOf(FacingDirection side) =>
            side == FacingDirection.Up ? Vector2.up : side == FacingDirection.Down ? Vector2.down : side == FacingDirection.Left ? Vector2.left : Vector2.right;

        private Vector2 TapWay => _lookedAt == FacingDirection.Up ? Vector2.right : Vector2.up;

        // Where the wizard stands, for both games: "x;y;1" with a wall of the test's own.
        private static string Words(Vector2 at, bool own) =>
            string.Join(";", new[] { at.x, at.y }.Select(part => part.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).ToArray()) + (own ? ";1" : ";0");

        private IEnumerator DragonStep(int caster, string kind)
        {
            var wrong = new List<string>();
            string last = "", name = NameOfStep(kind, caster);
            int same = 0, counted = 0, not = 0;
            Vector2 home = Wizard(caster).transform.position;
            var found = TestWall.Find(home, WallAhead, 1f, out bool isTheRooms);
            if (found == null)
            {
                Test.Fail(name, $"no firm ground with room for a wall around {home}: {TestWall.InTheWay}");
                yield break;
            }
            string where = Words(found.Value, !isTheRooms), wall = isTheRooms ? "the room's wall" : "a wall of the test's own";
            for (int cast = 1; counted < Casts && not <= MostNotCounted; cast++)
            {
                HostPlaces.Put(Wizard(caster), found.Value);
                Order("arm", kind, caster.ToString(), cast.ToString(), where);
                yield return Within(ArmLimitSec, () => _mine == "ready" && GuestSays() == "ready");
                bool isReady = _mine == "ready" && GuestSays() == "ready";
                if (isReady)
                {
                    Order("go", kind, caster.ToString(), cast.ToString(), where);
                    yield return Within(CastLimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
                }
                last = $"host '{_mine}', guest '{GuestSays()}'";
                // Only what the test did wrong is not counted: the wizard does not stand before its wall. What a dragon did there always counts.
                Vector2 stands = Wizard(caster).transform.position;
                float ahead = TestWall.Ahead(stands, LooksFar);
                if (!isReady || Vector2.Distance(stands, found.Value) > WallWithin || Mathf.Abs(ahead - WallAhead) > WallWithin)
                {
                    not++;
                    wrong.Add($"cast {cast} does not count: ready {isReady}, it stands at {stands}, the wall {ahead:F1} units ahead");
                    continue;
                }
                counted++;
                string mine = Before(_mine);
                bool alike = kind == NoWall ? RoseAlike(mine, Before(GuestSays()), 0) && Met(Before(GuestSays())) : kind == PastWall ? RoseAlike(mine, Before(GuestSays()), caster == Guest ? 1 : 0) : mine == Before(GuestSays()) && mine != "saw 0";
                if (alike && SamePlaces(Dragon, caster, _mine, GuestSays())) same++;
                else wrong.Add($"cast {cast}: {last}");
            }
            Order("rest", kind, caster.ToString(), "0", where);
            yield return Within(GoneSec, () => _mine == Gone && GuestSays() == Gone);
            bool isGone = _mine == Gone && GuestSays() == Gone;
            HostPlaces.Put(Wizard(caster), home);
            string detail = $"{same} of {counted} casts, {not} do not count, {wall} at {found.Value + Vector2.right * WallAhead}";
            if (!isGone) wrong.Add("the test's wall was not taken away on both screens");
            if (counted == Casts && same == Casts && isGone) Test.Pass(name, $"{detail}, the last: {last}");
            else Test.Fail(name, $"{detail}; {string.Join("; ", wrong.ToArray())}");
        }

        private Vector2 AroundAStrip => Versus ? BesideAWall : SpellSweepProof.OpenPlace(_room!.transform.Find("BossSpawnPosition").position);

        private IEnumerator AxeStep(int caster)
        {
            var wrong = new List<string>();
            string name = AxeStepName + NameOf(caster), last = "";
            int same = 0, edges = 0;
            // Where the wizards arrive in co-op, pits lie on every side and leave no strip as long as this (wall-places 2026-12-31_17-24-24). Where the boss would stand it is wide.
            var other = Wizard(caster == 0 ? Guest : 0);
            Vector2 home = Wizard(caster).transform.position, othersHome = other.transform.position;
            // In versus always from the same spot, the one where the nearest strip has a wall beside it: where the step before left the wizard decided it until 2027-01-01.
            Vector2 around = AroundAStrip;
            var found = TestWall.Find(around, AxeAtWall.Farthest, 1f, out bool isTheRooms, beside: AxeAtWall.Beside, height: AxeAtWall.Above);
            if (found == null)
            {
                Test.Fail(name, $"no firm ground with room for a wall around {around}: {TestWall.InTheWay}");
                yield break;
            }
            float wall = found.Value.x + AxeAtWall.Farthest;
            if (!Versus) HostPlaces.Put(other, found.Value + OtherStands); // behind the caster, on its screen
            int casts = AxeAtWall.Distances.Length + AxeAtWall.Aimed;
            float aimed = AxeAtWall.Farthest;
            for (int cast = 1; cast <= casts; cast++)
            {
                float distance = cast <= AxeAtWall.Distances.Length ? AxeAtWall.Distances[cast - 1] : aimed;
                var from = new Vector2(wall - distance, found.Value.y);
                HostPlaces.Put(Wizard(caster), from);
                string where = Words(from, false) + ";" + Hundredths(isTheRooms ? 0f : distance);
                Order(AxeOrder, "arm", caster.ToString(), cast.ToString(), where);
                yield return Within(ArmLimitSec, () => _mine == "ready" && GuestSays() == "ready");
                if (_mine != "ready" || GuestSays() != "ready")
                {
                    wrong.Add($"{Hundredths(distance)} before the wall: not ready, host '{_mine}', guest '{GuestSays()}'");
                    continue;
                }
                Order(AxeOrder, "go", caster.ToString(), cast.ToString(), where);
                yield return Within(CastLimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
                last = $"{Hundredths(distance)} before the wall: host '{_mine}', guest '{GuestSays()}'";
                aimed = AxeAtWall.Between(_mine, GuestSays(), from.x) ?? aimed;
                string verdict = AxeAtWall.Judge(_mine, GuestSays(), out bool edge);
                if (edge) edges++;
                if (verdict == "") same++;
                else wrong.Add($"{last}: {verdict}");
            }
            Order(AxeOrder, "rest", caster.ToString(), "0", "");
            yield return Within(GoneSec, () => _mine == Gone && GuestSays() == Gone);
            if (_mine != Gone || GuestSays() != Gone) wrong.Add("the test's wall was not taken away on both screens");
            HostPlaces.Put(Wizard(caster), home);
            if (!Versus) HostPlaces.Put(other, othersHome);
            string detail = $"{same} of {casts} axes, {edges} with the wall in reach of one of the two alone at the first look, {(isTheRooms ? "the room's wall" : "a wall of the test's own")} at {Hundredths(wall)}, y {Hundredths(found.Value.y)}";
            if (edges == 0 && wrong.Count == 0) wrong.Add("nothing was tested: at no distance did only one of the two see the wall at its first look; the last: " + last);
            if (same == casts && edges > 0 && wrong.Count == 0) Test.Pass(name, $"{detail}, the last: {last}");
            else Test.Fail(name, $"{detail}; {string.Join("; ", wrong.ToArray())}");
        }

        private IEnumerator WhirlStep(int caster)
        {
            var wrong = new List<string>();
            string last = "", name = WhirlStepName + NameOf(caster);
            int same = 0;
            Vector2 home = Wizard(caster).transform.position;
            // The entrance of the boss room, where everybody begins, is a bridge over a pit.
            Vector2 around = _room != null ? (Vector2)_room.transform.Find("BossSpawnPosition").position : home;
            var found = TestWall.Find(around, WhirlBehind.WallAhead, WhirlBehind.RoomBehind, out bool isTheRooms);
            if (found == null)
            {
                Test.Fail(name, $"no firm ground with room for a wall around {around}: {TestWall.InTheWay}");
                yield break;
            }
            string where = Words(found.Value, !isTheRooms);
            for (int cast = 1; cast <= Casts; cast++)
            {
                HostPlaces.Put(Wizard(caster), found.Value);
                Order(WhirlOrder, "arm", caster.ToString(), cast.ToString(), where);
                yield return Within(ArmLimitSec, () => _mine == "ready" && GuestSays() == "ready");
                if (_mine != "ready" || GuestSays() != "ready")
                {
                    wrong.Add($"cast {cast} not ready: host '{_mine}', guest '{GuestSays()}'");
                    continue;
                }
                Order(WhirlOrder, "go", caster.ToString(), cast.ToString(), where);
                yield return Within(CastLimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                if (_mine == "saw " + WhirlBehind.Good && GuestSays() == _mine) same++;
                else wrong.Add($"cast {cast}: {last}");
            }
            Order(WhirlOrder, "rest", caster.ToString(), "0", "");
            yield return Within(GoneSec, () => _mine == Gone && GuestSays() == Gone);
            if (_mine != Gone || GuestSays() != Gone) wrong.Add("the test's wall was not taken away on both screens");
            HostPlaces.Put(Wizard(caster), home);
            if (same == Casts && wrong.Count == 0) Test.Pass(name, $"{same} whirls, the last: {last}");
            else Test.Fail(name, string.Join("; ", wrong.ToArray()));
        }

        private void ObeyWhirl(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(int.Parse(order[3]));
            if (order[2] == "rest")
            {
                if (isNew) TestWall.Remove();
                _whirl!.Stop();
                Reply(order, Gone);
                return;
            }
            string[] at = order[5].Split(';');
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var from = new Vector2(float.Parse(at[0], invariant), float.Parse(at[1], invariant));
            if (order[2] == "arm")
            {
                if (isNew)
                {
                    if (at[2] == "1") TestWall.Put(from.x + WhirlBehind.WallAhead, from.y);
                    else TestWall.Remove();
                    _go = false; // the last cast of another arcana
                    _caster = -1;
                    _whirl!.Arm(wizard);
                    if (wizard == Own && !WhirlBehind.IsWorn(Own)) WhirlBehind.Wear(Own);
                }
                if (!WhirlBehind.IsWorn(wizard) || Slots.Any(slot => !IsFree(Wizard(slot))) || Vector2.Distance(wizard.transform.position, from) > WallWithin) return;
                wizard.cooldownManager.ResetCooldowns();
                Reply(order, "ready");
                return;
            }
            if (isNew) _whirl!.Go();
            _whirl!.Look(now, wizard == Own);
            if (_whirl.Said != "" && _mine == "") Reply(order, "saw " + _whirl.Said);
        }

        private void ObeyAxe(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(int.Parse(order[3]));
            if (order[2] == "rest")
            {
                if (isNew) TestWall.Remove();
                _axe!.Stop();
                Reply(order, Gone);
                return;
            }
            string[] at = order[5].Split(';');
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var from = new Vector2(float.Parse(at[0], invariant), float.Parse(at[1], invariant));
            if (order[2] == "arm")
            {
                if (isNew)
                {
                    float own = float.Parse(at[3], invariant);
                    if (own > 0f) TestWall.Put(from.x + own, from.y, 3f); // thick: an axe that looks for the second time is far inside
                    else TestWall.Remove();
                    _go = false; // the last cast of another arcana
                    _caster = -1;
                    _axe!.Arm(wizard);
                    if (wizard == Own && !AxeAtWall.IsWorn(Own)) AxeAtWall.Wear(Own);
                }
                if (AxeAtWall.IsWorn(wizard) && Slots.All(slot => IsFree(Wizard(slot))) && Vector2.Distance(wizard.transform.position, from) <= AxeStandsWithin) Reply(order, "ready");
                return;
            }
            if (isNew) _axe!.Go();
            if (_axe!.Said != "" && _mine == "") Reply(order, "saw " + _axe.Said);
        }

        private const float AxeStandsWithin = 0.15f;
        private static readonly Vector2 OtherStands = new Vector2(-0.8f, 0f); // within the free ground that TestWall asks for behind the caster

        private string ThirdToo => _withFriend ? $", the third '{GuestSays(Third)}'" : "";
        private int[] Slots => _withFriend ? new[] { 0, Guest, Third } : new[] { 0, Guest };

        private IEnumerator Step(string id, int caster)
        {
            var wrong = new List<string>();
            string last = "";
            int same = 0;
            var asides = new BoomsAside();
            var unsaid = new List<string>();
            bool lastAtWall = _walls && id == Spikes;
            int casts = IsBoom(id) ? BoomCasts : lastAtWall ? Casts + 1 : Casts;
            var other = Wizard(caster == 0 ? Guest : 0);
            Vector2 home = Wizard(caster).transform.position, othersHome = other.transform.position;
            for (int cast = 1; cast <= casts; cast++)
            {
                bool atWall = lastAtWall && cast == casts;
                if (atWall)
                {
                    var found = TestWall.Find(AroundAStrip, AxeAtWall.Farthest, 1f, out bool isTheRooms);
                    if (found == null || !isTheRooms)
                    {
                        wrong.Add($"cast {cast}: nothing was tested, no wall of the room with firm ground before it around {AroundAStrip}: {TestWall.InTheWay}");
                        break;
                    }
                    if (!Versus) HostPlaces.Put(other, found.Value + OtherStands);
                    HostPlaces.Put(Wizard(caster), found.Value + (AxeAtWall.Farthest - RightAtTheWall) * Vector2.right);
                }
                Order("arm", id, caster.ToString(), cast.ToString());
                yield return Within(ArmLimitSec, () => _mine == "ready" && GuestSays() == "ready" && (!_withFriend || GuestSays(Third) == "ready"));
                if (_mine != "ready" || GuestSays() != "ready" || _withFriend && GuestSays(Third) != "ready")
                {
                    wrong.Add($"cast {cast} not ready: host '{_mine}', guest '{GuestSays()}'{ThirdToo}");
                    continue;
                }
                Order("go", id, caster.ToString(), cast.ToString());
                yield return Within(CastLimitSec, () => _mine.StartsWith("saw ", StringComparison.Ordinal) && GuestSays().StartsWith("saw ", StringComparison.Ordinal)
                    && (!_withFriend || GuestSays(Third).StartsWith("saw ", StringComparison.Ordinal)));
                last = $"host '{_mine}', guest '{GuestSays()}'{ThirdToo}";
                string mine = Before(_mine), guests = Before(GuestSays());
                bool alike = Array.IndexOf(Reaching, id) >= 0 ? SameReach(mine, guests)
                    : _walls ? mine == guests && mine.IndexOf(' ', 4) > 0 : SameWays(mine, guests) && SameLooks(id, _mine, GuestSays());
                if (IsBoom(id))
                {
                    if (!asides.Add(AsideIn(caster == 0 ? _mine : GuestSays()), AsideIn(caster == 0 ? GuestSays() : _mine))) wrong.Add($"cast {cast}: too few booms were seen, nothing was tested: {last}");
                    string turn = UnsaidIn(caster == 0 ? _mine : GuestSays());
                    unsaid.Add(turn);
                    if (!turn.StartsWith("0:", StringComparison.Ordinal)) wrong.Add($"cast {cast}: the turned aim did not go out at once, pictures:ms {turn}");
                }
                if (_walls) alike &= SamePlaces(id, caster, _mine, GuestSays());
                if (_withFriend) alike &= SameWays(mine, Before(GuestSays(Third))) && SameLooks(id, _mine, GuestSays(Third));
                if (!alike) wrong.Add($"cast {cast}: {last}");
                else if (atWall && !(float.TryParse(mine.Substring(4), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float way) && way <= StillRightAtIt))
                    wrong.Add($"cast {cast}: nothing was tested, it was not cast right at the wall: {last}");
                else same++;
            }
            if (lastAtWall)
            {
                HostPlaces.Put(Wizard(caster), home);
                if (!Versus) HostPlaces.Put(other, othersHome);
            }
            string name = NameOfStep(id, caster), further = "";
            if (IsBoom(id) && asides.Count > 0)
            {
                further = $", {asides.Said}, the turn went out late by pictures:ms {string.Join(" ", unsaid.ToArray())}";
                string tooFar = asides.Wrong(Application.targetFrameRate);
                if (tooFar != "") wrong.Add($"the middle cast{further}: {tooFar}");
            }
            if (casts > 0 && same == casts && wrong.Count == 0) Test.Pass(name, $"{same} casts{further}, the last: {last}");
            else Test.Fail(name, string.Join("; ", wrong.ToArray()) + (further != "" && !wrong.Any(one => one.Contains(further)) ? "; of all casts" + further : ""));
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : _whirl != null ? WhirlBehind.RoomScene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            if (_whirl != null)
            {
                foreach (int caster in new[] { Guest, 0 }) yield return Only(WhirlStepName + NameOf(caster), () => WhirlStep(caster));
                yield break;
            }
            if (_withFriend)
            {
                foreach (string id in WithFriend)
                    foreach (int caster in new[] { Guest, 0 })
                        yield return Only(NameOfStep(id, caster), () => Step(id, caster));
                yield return Only(ByFriend, () => TapStepOf(ByFriend, Guest));
                yield break;
            }
            foreach (string id in Mine)
                foreach (int caster in CastersOf(id))
                    yield return Only(NameOfStep(id, caster), () => id == Dragon || id == PastWall || id == NoWall ? DragonStep(caster, id) : Step(id, caster));
            foreach (int caster in _walls ? new int[0] : new[] { Guest, 0 }) yield return Only(TapStep + NameOf(caster), () => TapStepOf(TapStep + NameOf(caster), caster));
            foreach (int caster in _walls ? new[] { Guest, 0 } : new int[0]) yield return Only(AxeStepName + NameOf(caster), () => AxeStep(caster));
            if (!_walls || Test.OnlySome) yield break; // the count at the end is one of all steps
            Order("wrong");
            yield return Within(ArmLimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split('/');
            // SummonMeteorStrike-1:3 and so on: how many casts of an arcana by a wizard the guest took wrongly.
            string[] wrongCasts = said.Length > 3 ? said[3].Split(',') : new string[0];
            int right = int.TryParse(said[0], out int n) ? n : 0, ways = said.Length > 1 && int.TryParse(said[1], out int m) ? m : 0;
            int inTime = said.Length > 2 && int.TryParse(said[2], out int k) ? k : 0;
            // In every cast of both wizards the guest has to have taken a place wrongly, or the checks above prove nothing. It is put right after the host's word, or the word was
            // there before the place was asked for: a storm needs six frames for its first five ways, and the word 5 to 40 ms. Which of the two is chance.
            // How many places it is cannot be said beforehand: the guest halves the way to the storm's middle too, and from a middle 1.75 units off other ways meet a wall than on
            // the host. Where the lie turns such a way over again it is right by chance (wall-places 2026-12-29_17-17-18: 33 in all and not 30, versus 37).
            // The guest's own traps and boulders are always ahead of the word. A way each for those that reach.
            const int AlwaysAhead = 2 * Casts;
            int TakenWrongly(string kind) => wrongCasts.Where(one => one.StartsWith(kind, StringComparison.Ordinal)).Select(one => int.Parse(one.Substring(kind.Length))).FirstOrDefault();
            var tooFew = (from id in AtWalls
                          from caster in new[] { Guest, 0 }
                          let kind = $"{id}-{caster}:"
                          where TakenWrongly(kind) < Casts
                          select kind + TakenWrongly(kind)).ToArray();
            string told = $"{right} places and {ways} ways put right on the guest; for {inTime} places the word was there first";
            if (tooFew.Length == 0 && right >= AlwaysAhead && ways >= Reaching.Length * Casts) Test.Pass("was-wrong", told);
            else Test.Fail("was-wrong", $"{told}; fewer than {Casts} casts taken wrongly of: {string.Join(" ", tooFew)}");
        }

        private static bool IsBoom(string id) => id == Boom || id == Flicked;

        private static string Hundredths(float number) => number.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        private static string AsideIn(string said) => said.IndexOf(AsideOf, StringComparison.Ordinal) is int at && at >= 0 ? Before(said.Substring(at + AsideOf.Length), UnsaidOf) : "";

        private static string UnsaidIn(string said) => said.IndexOf(UnsaidOf, StringComparison.Ordinal) is int at && at >= 0 ? said.Substring(at + UnsaidOf.Length) : "?";

        private static bool SameReach(string here, string there)
        {
            string[] a = here.Split(' '), b = there.Split(' ');
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            return a.Length == 2 && b.Length == 2 && a[0] == "saw" && b[0] == "saw" && float.TryParse(a[1], System.Globalization.NumberStyles.Float, invariant, out float x)
                && float.TryParse(b[1], System.Globalization.NumberStyles.Float, invariant, out float y) && x >= 0f && Mathf.Abs(x - y) <= SameLength;
        }

        private static string Before(string said) => Before(Before(said, Stands), Looked);
        private static string Before(string said, string mark) => said.IndexOf(mark, StringComparison.Ordinal) is int cut && cut >= 0 ? said.Substring(0, cut) : said;

        // Within SameDegrees of a diagonal the side may be the other one, as the way may.
        private static bool SameLooks(string id, string here, string there)
        {
            string[] a = LooksOf(here), b = LooksOf(there);
            if ((id == Fireball || id == Boom || id == Drill) && a.Length == 0) return false; // no step turned its wizard: nothing was tried
            return a.Length == b.Length && a.Zip(b).All(p =>
            {
                string[] mine = p.Key.Split(':'), theirs = p.Value.Split(':');
                return mine[0] == theirs[0] || Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(int.Parse(mine[1]) / 10f, 0f)) % 90f - 45f) <= SameDegrees;
            });
        }

        private static string[] LooksOf(string said) => said.IndexOf(Looked, StringComparison.Ordinal) is int at && at >= 0
            ? Before(said.Substring(at + Looked.Length), AsideOf).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];

        private const string PutRight = " right ", CameDown = "down ", GotLost = " lost ";

        private static bool AllCameDown(string said)
        {
            int at = said.IndexOf(CameDown, StringComparison.Ordinal);
            if (at < 0) return false;
            string[] numbers = said.Substring(at + CameDown.Length).Split(new[] { GotLost }, StringSplitOptions.None);
            return int.Parse(numbers[0]) >= FewestOfAStorm && numbers[1] == "0";
        }

        private static bool SamePlaces(string id, int caster, string here, string there)
        {
            if (id == AtOnce && caster == Guest) return true;
            if (id == Storm) return AllCameDown(here) && AllCameDown(there); // where they do is for the comparison
            // Beside the wall the word changes nothing, and nine of ten casts proved nothing (trial of WALLPLACES2B, 2026-12-29).
            if (id == Stone && caster == Guest && there.EndsWith(PutRight + "0", StringComparison.Ordinal)) return false;
            if (there.IndexOf(PutRight, StringComparison.Ordinal) is int cut && cut >= 0) there = there.Substring(0, cut);
            string[] a = here.Substring(Before(here).Length).Split(' '), b = there.Substring(Before(there).Length).Split(' ');
            if (a.Length != 4 || b.Length != 4) return false; // "", "stands" and two numbers; or nothing stood
            float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
            bool near = Mathf.Abs(Number(a[2]) - Number(b[2])) <= SamePlace, far = Mathf.Abs(Number(a[3]) - Number(b[3])) <= SamePlace;
            return Array.IndexOf(Flying, id) >= 0 ? far : near && far;
        }

        // The things themselves, in every frame, and not what the mod wrote down about them.
        private void LookAtThem(bool isNew)
        {
            var wizard = Wizard(_caster);
            foreach (var attack in SceneThings.All<Attack>())
            {
                var info = attack.atkInfo;
                if (info == null || info.skillID != _id || info.skillCategory != wizard.skillCategory) continue;
                int number = attack.GetInstanceID();
                if (isNew) _before.Add(number);
                if (_before.Contains(number)) continue;
                // Where a boulder rises is what the host says. Then it flies half a unit and more in a picture and breaks at the same wall from wherever: where it was last seen
                // was 1 unit apart though it broke at the same place (wall-places 2026-12-29_17-17-18, 13.76 on both).
                if (_id == Boulder && !(wizard.fsm.currentState is Player.UseThrowBoulder rising && !IsThrown(rising))) continue;
                float x = attack.transform.position.x;
                _stood[number] = Array.IndexOf(Flying, _id) >= 0 && _stood.TryGetValue(number, out float farthest) ? Mathf.Max(farthest, x) : x;
            }
            if (_id != Stone) return;
            // The blow is over before the last of the late words, and stood where it did. The stone goes on.
            if (WallReach.Corrected != _rightSeen) _stood.Clear();
            _rightSeen = WallReach.Corrected;
            foreach (var stone in SceneThings.All<ShatterStone>()) _stood[stone.GetInstanceID()] = stone.transform.position.x;
        }

        private string Stood()
        {
            if (_id == Storm) return Stands + CameDown + MeteorPool.Burst + GotLost + MeteorPool.Lost;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var places = _past ? _rises : _strikes;
            if (_id == Dragon) return Stands + (places.Count == 0 ? Nothing : places.Min().ToString("F2", invariant) + " " + places.Max().ToString("F2", invariant));
            if (_stood.Count == 0) return Stands + Nothing;
            return Stands + _stood.Values.Min().ToString("F2", invariant) + " " + _stood.Values.Max().ToString("F2", invariant)
                + (_id == Stone && !Test.IsHostRole ? PutRight + (WallReach.Corrected - _rightBefore) : "");
        }

        private static bool SameWays(string here, string there)
        {
            string[] a = here.Split(' '), b = there.Split(' ');
            return a.Length > 1 && a.Length == b.Length && a[0] == "saw" && b[0] == "saw" && a[1] != ""
                && a.Skip(1).Zip(b.Skip(1)).All(p => Mathf.Abs(Mathf.DeltaAngle(int.Parse(p.Key) / 10f, int.Parse(p.Value) / 10f)) <= SameDegrees);
        }

        // Each cast of the stone takes its wizard nearer to the wall. Whether it has room is asked as the game asks.
        private static float Ahead(Player wizard)
        {
            Vector2 from = wizard.transform.position;
            return Globals.GetLinecastVector(from, from + Vector2.right * 2f, ChaosCollisions.layerAll).x - from.x;
        }

        private static bool IsOfTheCaster(ShockDragon dragon) =>
            _running is { _go: true, _id: Dragon } test && dragon.parentObject != null && dragon.parentObject.GetComponent<Player>() == Wizard(test._caster);

        // "saw 1 rise after 0 turns": as many rose, and the guest's had made at most so many turns more.
        private static bool RoseAlike(string here, string there, int turnsMore)
        {
            string[] a = here.Split(' '), b = there.Split(' ');
            return a.Length >= 6 && b.Length >= 6 && a[1] != "0" && a[1] == b[1] && int.Parse(b[4]) - int.Parse(a[4]) is int more && more >= 0 && more <= turnsMore;
        }

        // "saw 1 rise after 3 turns met 1": the guest's copy has touched the wall, else nothing was tested.
        private static bool Met(string there)
        {
            string[] words = there.Split(' ');
            return words.Length == 8 && words[7] != "0";
        }

        // The way of one that has touched is over (arcCompleted): whatever else it touches is nothing new.
        private static bool DragonAtWall(ShockDragon __instance, bool ___arcCompleted)
        {
            if (_running!.Test.IsHostRole) return true; // by itself: the compiler makes one "or" of this and arcCompleted, and PatchCheck (SetApart) does not see through that
            if (___arcCompleted || !IsOfTheCaster(__instance) || !_running._past) return true;
            if (_running._noWall)
            {
                _running._met++;
                return true;
            }
            _running._missed++;
            return false;
        }

        // The other way about (order no-wall): the host does not notice the wall, so its dragon flies on, and the guest's has to do the same.
        private static bool HostsDragonAtWall(ShockDragon __instance, bool ___arcCompleted)
        {
            if (!_running!.Test.IsHostRole) return true;
            if (___arcCompleted || !IsOfTheCaster(__instance) || !_running._noWall) return true;
            _running._missed++;
            return false;
        }

        // A wall is counted as the dragon rises for it, not as it is touched: on a guest the host's word that its dragon has met the wall can come before the copy is there (all casts of
        // dragon-at-wall-host, 2026-12-31_16-31-00). The game marks one that rises at a wall by useParentPosition, and so does ShotPlaceSync.ShowDragonAtWall.
        private static void DragonRises(ShockDragon __instance, bool ___arcCompleted, bool ___riseStarted, int ___arcCounter, bool ___useParentPosition)
        {
            if (!___arcCompleted || ___riseStarted || !IsOfTheCaster(__instance)) return;
            if (___useParentPosition) _running!._touches++;
            _running!._rises.Add(__instance.transform.position.x);
            _running._turns += ___arcCounter;
        }

        // The second argument is false for the second dash only. What the game goes by, not what the mod wrote down.
        private static void DrillBegins(Player.UseEarthDrill __instance, bool __1)
        {
            if (!__1) StepWays.NoteWay(__instance.parent.playerID, DrillWay(__instance));
        }

        private static void DrillEnds(Player.UseEarthDrill __instance) => StepWays.NoteWay(__instance.parent.playerID, DrillWay(__instance));

        private static void DragonStrikes(ShockDragon __instance, Vector2 __0)
        {
            if (IsOfTheCaster(__instance)) _running!._strikes.Add(__0.x);
        }

        // WallAhead before the wall to the right, where the host put it.
        private bool StandsBeforeTheWall(Player wizard)
        {
            Vector2 from = wizard.transform.position;
            return Vector2.Distance(from, _dragonFrom) <= WallWithin && Mathf.Abs(TestWall.Ahead(from, LooksFar) - WallAhead) <= WallWithin;
        }

        // Free ground for a dash to the right and one back, some way up or down; the other wizard stands behind.
        private Vector2 DrillsFrom => Versus ? new Vector2(24f, -22f) : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
        private static readonly Vector2 DrillsPast = new Vector2(-5f, 0f);
        private const float DrillTurnsAfterSec = 0.15f, DrillSwings = 30f; // the aim is back by then, and goes up and down by so many degrees as fast as the others turn

        private static Vector2 DrillAim(float since)
        {
            if (since < DrillTurnsAfterSec) return Vector2.right;
            float aside = Mathf.PingPong(360f * TurnsPerSec * since, 2f * DrillSwings) - DrillSwings;
            return Quaternion.Euler(0f, 0f, aside) * Vector2.left;
        }

        private bool StandInTheClear(float now, Vector2 from, Vector2 past)
        {
            var other = Wizard(_caster == 0 ? Guest : 0);
            bool Stands(Player wizard, Vector2 at) => Vector2.Distance(wizard.transform.position, at) <= WallWithin;
            if (Stands(Wizard(_caster), from) && Stands(other, past)) return true;
            if (!Test.IsHostRole || now - _putAt < 1f) return false;
            _putAt = now;
            HostPlaces.Put(other, past);
            HostPlaces.Put(Wizard(_caster), from);
            return false;
        }

        private bool HasRoom(Player wizard, float now)
        {
            float ahead = Ahead(wizard);
            if (ahead >= RoomAhead) return true;
            if (!Test.IsHostRole || now - _putAt < 1f || !IsFree(wizard)) return false;
            _putAt = now;
            HostPlaces.Put(wizard, (Vector2)wizard.transform.position + Vector2.left * (PutBackTo - ahead));
            return false;
        }

        public new void Tick(float now)
        {
            WallReach.HearHeld(now);
            if (!_walls && _id == Cascade != NetManager.ShotWordsLateMs > 0)
            {
                NetManager.ShotWordsLateMs = _id == Cascade ? RowWordsLateMs : 0;
                Diagnostics.SyncRecorder.StepApart("the words of the rows come late, on both screens");
            }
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
            if (Slots.Any(slot => Wizard(slot) == null)) return;
            foreach (int slot in Slots) KeepAlive(Wizard(slot).health, _survive, true);
            if (isNew) _mine = "";
            if (order[1] == "wrong")
            {
                if (isNew) Reply(order, WallPlaces.Corrected + "/" + WallReach.Corrected + "/" + WallPlaces.InTime + "/"
                    + string.Join(",", WallPlaces.Wrong.GroupBy(cast => string.Join("-", cast.Split('-').Take(2).ToArray())).Select(casts => casts.Key + ":" + casts.Count()).ToArray()));
                return;
            }
            if (order[1] == Tap)
            {
                ObeyTap(order, isNew, now);
                return;
            }
            if (order[1] == WhirlOrder)
            {
                ObeyWhirl(order, isNew, now);
                return;
            }
            if (order[1] == AxeOrder)
            {
                ObeyAxe(order, isNew, now);
                return;
            }
            if (order.Length < 5) return;
            _flicks = order[2] == Flicked;
            _noWall = order[2] == NoWall;
            _past = order[2] == PastWall || _noWall;
            _id = _flicks ? Boom : _past ? Dragon : order[2];
            _caster = int.Parse(order[3]);
            var wizard = Wizard(_caster);
            PressFacing.MissedAim = _flicks && wizard != Own ? Vector2.up : Vector2.zero;
            var wanted = Wanted(_id);
            if (order[1] == "rest")
            {
                if (isNew) TestWall.Remove();
                _go = false;
                Reply(order, Gone);
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    if (_id == Dragon && order.Length > 6)
                    {
                        string[] at = order[5].Split(';');
                        var invariant = System.Globalization.CultureInfo.InvariantCulture;
                        _dragonFrom = new Vector2(float.Parse(at[0], invariant), float.Parse(at[1], invariant));
                        if (at[2] == "1") TestWall.Put(_dragonFrom.x + WallAhead, _dragonFrom.y);
                        else TestWall.Remove();
                    }
                    _go = _pressed = _entered = _swung = _flicked = false;
                    if (wizard == Own && !PlayerConfigSync.Is(wizard.assignedSkills[ArcanaSlot], wanted)) Equip(wanted);
                }
                if (!PlayerConfigSync.Is(wizard.assignedSkills[ArcanaSlot], wanted) || Slots.Any(slot => !IsFree(Wizard(slot)))) return;
                if (_id == Stone && !HasRoom(wizard, now)) return;
                if (_id == Dragon && !StandsBeforeTheWall(wizard)) return;
                if (_id == Boom && !StandInTheClear(now, BoomsFrom, BoomsPast)) return;
                if (_id == Drill && !StandInTheClear(now, DrillsFrom, DrillsFrom + DrillsPast)) return;
                // The chaos weapons cool down only when their time is over, and until then they cannot be cast again.
                if (new[] { 0, Guest }.Count(slot => SpellSweepProof.CooldownIsToCome(Wizard(slot)) || SpellSweepProof.HasBuff(Wizard(slot))) > 0) return;
                wizard.cooldownManager.ResetCooldowns();
                foreach (var ways in StepWays.Ways) ways.Clear();
                foreach (var looks in StepWays.Looks) looks.Clear();
                WallReach.LastLength = -1f;
                int late = (int.Parse(order[4]) - 1) % WordComesLate.Length;
                WallReach.HoldsWordSec = _id == Stone && !Test.IsHostRole ? WordComesLate[late] : 0f;
                WallReach.HoldsWordUntil = _id == Stone && !Test.IsHostRole && late == OnceItStands ? NoStoneRises : (Func<bool>?)null;
                if (_id == Storm)
                {
                    MeteorPool.LeaveOnly(FewMeteors);
                    MeteorPool.Burst = MeteorPool.Lost = 0;
                }
                Reply(order, "ready");
                return;
            }
            if (isNew)
            {
                _go = true;
                _turnsNow = false;
                InputCapture.TurnsUnsaid = 0;
                InputCapture.TurnWaitedSec = 0f;
                _before.Clear();
                _stood.Clear();
                _touches = _missed = _met = _turns = 0;
                _rises.Clear();
                _strikes.Clear();
                _rightBefore = _rightSeen = WallReach.Corrected;
            }
            if (_walls && _id != Dragon) LookAtThem(isNew);
            if (_walls && _id == Storm && !isNew) WallPlaces.LookAtClouds(_caster);
            if (Test.IsHostRole && wanted.Signature && !_entered && !wizard.overdriveReady) wizard.OverdriveProgress = 100f;
            if (!_entered && wizard.fsm.currentState is Player.SkillState state && state.skillID == _id)
            {
                _entered = true;
                _castAt = now;
            }
            if (_entered && now - _castAt > (_walls && _id == Storm ? StormSec : AfterSec) && _mine == "") Reply(order, "saw " + (_past ? $"{_rises.Count} rise after {_turns} turns" + (_noWall ? " met " + _met : "") : _id == Dragon ? _touches.ToString() : Array.IndexOf(Reaching, _id) >= 0 ? WallReach.LastLength.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)
                : _walls ? WallPlaces.Stood(_caster) : Ways(_caster)) + (_walls ? Stood() : Looked + string.Join(" ", StepWays.Looks[_caster].ToArray()) + (_id == Boom ? AsideOf + BoomSteering.Aside(_caster) + UnsaidOf + InputCapture.TurnsUnsaid + ":" + Mathf.RoundToInt(InputCapture.TurnWaitedSec * 1000f) : "")));
        }

        private string Ways(int slot) =>
            string.Join(" ", (_id == Boom ? StepWays.Ways[slot].Concat(new[] { BoomSteering.LastWay[slot] }) : StepWays.Ways[slot]).Select(TenthsOfDegrees).ToArray());

        private static string TenthsOfDegrees(Vector2 way) => Mathf.RoundToInt(Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg * 10f).ToString();

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++) if (wanted.Signature) arcana[i].Signature = false;
            Wardrobe.Put(arcana, ArcanaSlot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            float now = Time.unscaledTime;
            var state = new InputState { AimVector = _walls ? Vector3.right : Quaternion.Euler(0f, 0f, 360f * TurnsPerSec * now % 360f) * Vector3.right };
            if (_axe != null && _axe.IsAt(Own))
            {
                _axe.Press(state, Own, IsFree(Own), now);
                return state;
            }
            if (_whirl != null && _whirl.IsAt(Own))
            {
                _whirl.Press(state, Own, IsFree(Own), now);
                return state;
            }
            // A Sonic Boom turns after the aim in every frame. So the aim turns once, and at the end of the cast all of them have to go that way.
            // In a picture in which no input is due anyway: at 120 a second every other one. At 60 there is hardly any, so it does not wait long for that.
            if (_id == Boom)
            {
                float over = _pressed ? now - _pressedAt - BoomTurnsAfterSec : 0f;
                _turnsNow |= over > 0f && (InputCapture.SlotInSec > SlotIsOffSec || over > TurnsAtLatestSec);
                state.AimVector = _turnsNow ? Vector3.up : Vector3.right;
            }
            if (_id == Drill) state.AimVector = DrillAim(_pressed ? now - _pressedAt : 0f);
            if (_flicks && _pressed)
            {
                bool flick = !_flicked && now - _pressedAt > BoomTurnsAfterSec;
                _flicked |= flick;
                state.AimVector = flick ? Vector3.up : Vector3.zero;
            }
            float tapped = now - _tapAt - _tapsAfter;
            if (_tapAt > 0f && _caster == InputCapture.LocalSlot && tapped >= 0f && tapped < TapWalkSec) state.MoveVector = TapWay;
            bool swings = _id == Weapons && _pressed && _entered && !_down || _swung;
            string button = InputCapture.GameplayActions[swings ? 0 : ArcanaSlot];
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (!_go || _pressed && !swings || _swung || _caster != InputCapture.LocalSlot || Own == null || !IsFree(Own)) return state;
            if (swings) _swung = true;
            else if (Wanted(_id).Signature ? !Own.overdriveReady : !Own.assignedSkills[ArcanaSlot].IsReady()) return state;
            _pressed = _down = true;
            _pressedAt = now;
            _releaseAt = now + TapSec;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            return state;
        }

        protected override void Judge(bool isHost)
        {
            // By chance a throw can go the right way without the word, as one of four did on 2026-12-29.
            if (!_walls && _whirl == null) Test.None("each-step-told", StepWays.Untold, StepWays.Told + StepWays.Untold, "steps of the other wizard went without its player's word",
                Test.OnlySome ? "none of the chosen steps waits for a word" : null);
            StepWays.LooksAway = BoomSteering.NoneFlies = false;
            NetManager.ShotWordsLateMs = 0;
            PressFacing.MissedAim = Vector2.zero;
            PressFacing.WalksInstead = Vector2.zero;
            WallPlaces.Lie = 0;
            WallReach.Lie = 1f;
            WallReach.HoldsWordSec = 0f;
            WallReach.HoldsWordUntil = null;
            TestWall.Remove();
        }
    }

    internal static class Pairs
    {
        /// <summary>net35 has none.</summary>
        internal static IEnumerable<KeyValuePair<A, B>> Zip<A, B>(this IEnumerable<A> first, IEnumerable<B> second)
        {
            using (var a = first.GetEnumerator())
            using (var b = second.GetEnumerator())
                while (a.MoveNext() && b.MoveNext()) yield return new KeyValuePair<A, B>(a.Current, b.Current);
        }
    }
}
#endif
