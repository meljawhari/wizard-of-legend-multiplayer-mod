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
    // shots-apart, shots-apart-versus
    // Two arcana whose later parts drift apart by themselves, a little and not in every run (spells-lightning, spells-chaos).
    // Here the test makes them differ by much, on one screen only, so that the mod has to bring them together every time.
    // Each is cast by the host's wizard and by the guest's; the host's screen begins, as its word must be there in time.
    //   fan-surplus-<caster>    Thunder Fan's ball ends after 11 bolts on the host's screen and flies on on the guest's, for about 14:
    //                           those too many go out
    //   fan-missing-<caster>    it ends after 10 on the guest's screen, when the host's has had its 11: one more is shot
    //   fan-late-<caster>       it ends after 5 on the guest's screen, before the host's is over: six more are shot when the word comes
    //   fan-stream-<caster>     the host's tenth bolt ends while its ball is there, and sends lightning back to it; the guest's flies on until its ball
    //                           is over: it must send it all the same
    //   fan-stream-late-<caster>  the same with the fifth, and the guest's ball is over with that one, long before the host's word: the lightning comes
    //                           after both
    //   knights-<caster>        after its first strike each phantom knight stands on the other side of its target on the guest's screen:
    //                           all later strikes come from where the host's come from
    //   knights-quick-<caster>  the same with knights that dash on at once after a run, as two of the signature's do: they must not
    //                           strike on the way over. The guest's are ahead here, so they have to wait for the host's word
    //   knights-ahead-<caster>  the same, but they gather before each dash as in play: after each run the guest's dash on when the host's do. Without CatchUp.IsEarly (false) those that
    //                           gather for long dash sooner by as much as they were ahead
    //   knights-anew-<caster>   after its last strike the host's knight looks for another target, as it does when its own is gone: half of
    //                           them at once, before the guest's have struck, and half at the end of the run. No strike more on the guest
    //   knights-gone-<caster>   the host's knights are gone after their second run, as when they find nobody any more: the guest's strike no more
    //                           either. Without KnightRuns.HostsIsOver (nobody calls it): 10 strikes on the host, 20 on the guest
    //   knights-wait-<caster>   the guest's knights find nobody for a tenth of a second after their first run: they strike as often as the
    //                           host's all the same. Without KnightRuns.LooksOn (false): 5 strikes on the guest
    //   knights-side-<caster>   as it strikes, each knight stands 6 degrees beside a diagonal, on the other side of it on the guest's screen: all
    //                           strikes go to the host's side. Done again, three times at most, if the host's picture stood meanwhile. The guest's are ahead here. Without KnightRuns.FaceToStrike telling (host) or without
    //                           AsksForSide (false) the first strikes go to another side
    //   knights-thrown-<caster> the guest's knights are ahead, and an enemy's blow throws their target away as they come: at their first strike they strike where the host's do. Without
    //                           flees in StrikeSides.Waits they strike sooner, where it still was
    //   knights-hit-<caster>    the same, with the guest's first two in reach in the step after the blow, before their target has moved (versus only). Without KnightRuns.IsThrown they strike there
    //   knights-last-<caster>   for its last strike each knight of the guest stands a quarter turn round its target: it runs on the same way as the host's all the same,
    //                           and so vanishes near it. Without the way in KnightRuns (FaceToStrike and HostsSide without RunsOn) it runs off 90 degrees beside.
    //                           The word comes 0.1 s after that strike: without GoesOver there only the rest of the run is turned
    //   knights-cut-<caster>    the host's knights vanish 0.05 s into their last run, as when the body of their target is gone then: the guest's run no further either.
    //                           Without SharedRun.EndsEarly (ToCome > 0, as before) they run on for 2 units and more
    //   knights-early-<caster>  the guest casts so late that the host's words about the first strikes are here before its knights, and the knights of a cast with the same number are gone:
    //                           each first strike knows the word. Without the look at p.Knight in KnightRuns.Of the words go to those that are gone
    //   knights-wall-<caster>   after its first run each knight of the guest stands before a wall, and its target seems to be further inside, as one that
    //                           has just jumped on the host's screen only: they strike as often as the host's. Without KnightRuns.UpToWall
    //                           (return step) they are put behind the wall and strike once each. In co-op the test puts up the walls itself
    //   knights-stutter-<caster>  the guest's game stands still for 0.35 s in the middle of the first strikes: its knights are late then, and their last strikes come when the host's do.
    //                           Without CatchUp (Look returns 1) they stay as late until they are gone. Without CatchUp.Slowed (return 1) they run too far and stay 0.13 to 0.28 s late in versus
    //   knights-glide-<caster>  two of the host's knights stand still as their runs end, and the other three of the guest's: each begins its next dash as far along as the host's.
    //                           Without the glide in the host's word (RoundOf with 0f) those three stay 0.9 to 1.8 units behind; with 1.75 for each (KnightRuns.Step) the two go as much too far
    //   knights-far-<caster>    the knights of the signature, of which one strikes six times and glides up to 3.3 units: each begins its next dash as far along as the host's.
    //                           With a GlideStep of 0.15 (at most 2.25 units) that one stays 1 unit behind
    //   knights-dead-<caster>   co-op: after the first strikes the enemy dies on the host by a blow that the guest does not see, which pushes its body to the
    //                           side, and another enemy stands behind it. Each run of the guest's knights ends 3 units elsewhere: all strikes come from where
    //                           the host's come from, and the body lies where the host's lies. The guest's body is done half as fast again, before knights that are behind have
    //                           struck at it: without KnightRuns.BodyEnds (true) they strike at the other enemy, 2 units and more away. Without SharedRun.Fixed (KnightRuns.After returns without a
    //                           target, as before) the strikes lie units apart; without the speed in EnemyDeath the body does
    //   knights-fell-<caster>   co-op: the word whom the host's last knight goes for waits here until that enemy has fallen, as when one long frame brings both, and so does the
    //                           guest's knight. It strikes at the body, as the host's. Without the fallen ones in ShotTargetSync.Show (TargetOf for a knight) it goes for the other enemy
    //   archers-nearer-<caster> before its second shot each phantom archer stands 9.4 units from its target on the host's screen and 8.5 on the
    //                           guest's: it dashes nearer on both. The guest's are ahead here, so they have to wait for the host's word
    //   archers-shoot-<caster>  the other way round: it shoots at once on both. Without PhantomTargetSync.ArcherGoesOn (true), or without
    //                           ArcherRange.Stretch (1): both archers-* fail, the guest's do the opposite.
    //                           In a boss room the enemy walks on meanwhile: an archer that waits has to go on waiting (ArcherRange.GoesOn)
    //   archers-late-<caster>   as archers-shoot, and the guest keeps the host's words about its archers back for 0.45 s, longer than the one patience and a round trip. Its archers stay
    //                           9.4 units from their target meanwhile. With AwaitWord.WaitSec in place of SharedRun.LastWordSec in ArcherRange.GoesOn they dash nearer
    //   weapon-<caster>         a chaos weapon strikes the target on the host's screen and touches nobody on the guest's: it bursts at the same
    //                           place. Without ShotsMeet.WeaponBursts (nobody calls it): some 5 units further on
    //   weapon-over-<caster>    the time of a chaos weapon is up while its wizard goes one way on the host's screen and the other on the guest's: it flies the host's
    //                           way on both. Without WeaponsGo.Tell (nobody calls it) or WeaponsGo.Show (false) it flies the other way on the guest's
    //   aura-<caster>           the lightning of Electric Aura strikes on the host's screen only at the test's word: the guest's copy strikes the same way, the own wizard
    //                           too. Without ShotPlaceSync.ShowAura and ShowAuraAnyway (nobody calls them) the guest shows none
    //   aura-alone-<caster>     the last blow of the basic arcana comes on the guest's screen with somebody in reach, and the host's lightning strikes nobody (on the
    //                           host the target had been flung out of reach). The guest shows none. Without ShotPlaceSync.AuraLooks (true) it strikes
    //   storm-<caster>          a sword of the enhanced Sword Storm is let go on the guest's screen because its time is over, and then the word comes that the
    //                           host's has had its last strike: it flies on. (A plain one is never let go, it just ends.) Without IsLetGo in ArcanaMeets.Do it shatters at once
    //   storm-stone-<caster>    the last strikes of a sword of Sword Storm hit a thing that has health and is nobody, as a stone of a Boulder Shield, on the host's screen. It breaks on
    //                           the guest's too. Without StruckNobody in ArcanaMeets.NoteMet there is no word, and it circles on until its time is over
    //   bomb-<caster>           the bomb of Magma Bomb Dash finds nobody by itself on the guest's screen: it flies to whom the host's flies to and bursts
    //                           there. Without HunterSync.GoesForTheHosts (return at once) it goes for nobody and lies where it is until the host's bursts
    //   bomb-late-<caster>      versus: it is held for a quarter of a second, so the host's blow has flung the target away before it is there: it bursts where the
    //                           host's did all the same. Without HunterSync.BombBurst (return at once) it flies after the target, 2.9 units further
    //   bomb-early-<caster>     the host's is held for a quarter of a second and its target stands still, so the guest's is there first: a friend's bursts at the host's word, the own one at once.
    //                           Without HunterSync.BombMayBurst (return true) bomb-early-host fails: "alone"
    //   bomb-unformed-<caster>  the guest's needs 0.6 s more to form, and the host's has burst by then: at the word it forms first, with its smoke and its sound, and then bursts.
    //                           Without HasFormed in HunterSync.BombLooks (true) it bursts unformed
    //   dragon-<caster>         a dragon of Aqua Dragon finds nobody by itself on the guest's screen: it goes for whom the host's goes for. Without
    //                           HunterSync.DragonLooked (return at once) it circles on: "nobody"
    //                           The guest's has looked for somebody just before the host's word comes, and sets out within 0.1 s all the same. Without the fix (in
    //                           HunterSync.Heard leave out the part with IdleState): 0.25 s
    //   dragon-wanders-<caster>  no dragon finds anybody. A second after it was made the guest's is put 3 units aside and turned round: four seconds later it is
    //                           where the host's was at that age. Without DragonFlights.Step (return at once) it circles somewhere else
    //   dragon-bursts-<caster>  the same dragon is put 3 units aside again on the guest's screen just before its end: it bursts where the host's does. Without
    //                           DragonFlights.Bursts and WaitForTheEnd (both return at once) it bursts there
    //   dragon-past-its-end-<caster>  the host's dragon lives 0.3 s longer, and the guest's waits for it at its own end. There it is put on the target, and touches nobody any more.
    //                           Without DragonFlights.EndBlows (return at once) it touches the target, which the host's never reached
    //   dragon-last-cry-<caster>  the host's touches the target in its last two steps, the guest's stays away: its cry is heard on the guest's screen too. Without
    //                           DragonEnd.CriesNow (false) it is not
    //   dragon-mid-cry-<caster>  the same a second before its end, and the host's flies on. Without DragonEnd.Owes (false) the cry is not heard on the guest's screen
    //   vine-order-<caster>     co-op: Vine Pull Dash and the signature of Ice Wave take one enemy after the other, and the guest's list of enemies is
    //   wave-order-<caster>     turned round for the cast: four enemies are taken in the same order on both screens. Without AttackDice.OneTarget
    //                           (return at once) the guest's order is the host's backwards. With more enemies than places others are taken
    //   boulders-<caster>       each boulder of the Boulder Shield gives its one puff of dust after as long on both screens, so at the same place of the ring. Without
    //                           BoulderShield in AttackDice.Things each screen rolls for itself
    // In a real cast both screens throw the same dice for how far each knight has gathered as it appears. The test casts by itself, so it has
    // to name the dice (AttackDice.Give): without them one knight was a quarter of a second ahead, and no wait is meant for that.
    // The screens differ on purpose for a moment, so the recordings are not compared.
    //
    // Without the fix, FanCount.HostHad does nothing: every fan-* fails (14 or so, 10 and 5 on the guest, 11 on the host).
    // Without FanShots.ShootLate (nobody calls it): only fan-late-* and fan-stream-late-* fail, with 5.
    // Without FanShots.SendBack (nobody calls it): only fan-stream-* fail, "no lightning on the guest".
    // Without the fix, SharedRun.Compare ends with "_sec = 0f;": every knights-* fails (the strikes lie up to 5 units apart).
    // Without the way in which the host's runs on, KnightRuns.Step does not set the velocity after Turns: knights-<caster> fails.
    // Without the wait, SharedRun.Waits returns false: knights-quick-* fail.
    // Without the fix, SharedRun.StrikesAgain returns true: knights-anew-* fail with more than 20 strikes. Without ChoosesLater (false): their
    // last strikes come from elsewhere.
    //   orbs-<caster>           before its second dash each phantom orb is put 2 units aside on the guest's screen: it bursts where the host's does. Without
    //                           PhantomTargetSync.Follow (only its Turn) it bursts elsewhere
    //   orbs-alone-<caster>     at its second look each phantom orb finds nobody on the guest's screen: it dashes on all the same and bursts where the host's does. The host's
    //                           game has one slow picture just then, so its word is late. Without PhantomTargetSync.OrbMayBurst (return true at once) the guest's own are
    //                           gone 2 s early, and also with SharedRun.Patience in place of OrbStays (seen by chance: 2026-12-29_14-28-49, 2 units apart)
    //   orbs-nobody-<caster>    before its second look each phantom orb is put 2 units aside on the guest's screen, and that look finds nobody on both screens: it bursts where
    //                           the host's does. Without PhantomTargetSync.EndsAt (return at once) it bursts 2 units aside. orbs-<caster> had such an orb by chance
    //   weapon-beside-<caster>  a cast lets a chaos weapon go while its wizard's body is 0.7 units aside on the guest's screen: it flies along the host's line on both.
    //                           Without WeaponsGo.Tell (nobody calls it) or WeaponsGo.Show (false): 0.7 units beside it
    //   weapon-slides-<caster>  the same, but it is let go at the same place and had hovered fast to the side on the guest's screen: without the line in WeaponsGo.IsLetGo
    //                           that takes its speed away it slides 0.7 units aside in the step in which its flight begins
    //   ring-<caster>           something carries the wizard along on the host: the Chaos Weapons around it would stand behind it on both screens. Without
    //                           StepWays.SpeedOf (return body.velocity at once) they stand beside it on the guest
    //   ring-pushed-<caster>    the same, and the wizard is pushed the other way on the guest's screen as its weapons look: they stand as the host's do. Without WeaponRing.IsTold
    //                           (false) they stand on the opposite side, 4 units away
    //   mages-<caster>          the two phantom mages stand 1.5 units aside on the guest's screen as they appear: they shoot from where the host's stand.
    //                           Without PhantomMages.Put (return at once) they shoot from there
    //   lancers-<caster>        each phantom lancer picks a place 3 units aside for its first jump on the guest's screen: it comes down where the host's does.
    //                           Without the lancer's part in PhantomTargetSync.Follow it comes down there
    //   lancers-stopped-<caster>  something stands half way of the first jump, of two lancers on the host's screen only and of the other two on the guest's: each comes down where the host's does.
    //                           Without PhantomTargetSync.JumpEnds (LancerGoal in its place) the first two come down up to 3 units further on on the guest's screen
    //   archers-stand-<caster>  before its second pick each phantom archer is put 1.5 units aside on the guest's screen: from the third on it shoots from where
    //                           the host's stands. Without PhantomTargetSync.StandAt (return at once) it shoots from beside it
    //   storm-again-<caster>    the signature Sword Storm of chaos is cast again while the storm before still falls, and the host's game shows long pictures: each sword of the
    //                           new storm falls on the same place on both screens. Without StormTurns.StandsBack (return true at once) the older storm takes some of them
    //   storm-stutters-<caster>, storm-host-stands-<caster>, storm-guest-stands-<caster>
    //                           every third picture of the host's takes 70 ms, or the host's game or the guest's stands still for 1.2 s in the middle of the storm: it lets all its
    //                           swords go to the same places, and takes as long on both screens. Without StormPace.MakesUp (return at once) the host's takes 0.8 s longer when it
    //                           stutters; without LostTimeSync.SetOnStorm (return at once) one is 0.9 s behind the other after a standstill
    //   gap-beam-, gap-vacuum-, gap-chess-, gap-drop-<caster>
    //                           the second place of the row lies in a wall on the host's screen, and the third on the guest's: the orbs of the signature Chaos Beam, the wall of the
    //                           signature Vacuum Shot, the chess pieces and the shadows of the signature Chaos Drop are as the host's, each orb with the same breadth and time.
    //                           Without WallGaps.Settle (return at once) one is too many and one missing
    [Scenario("shots-apart")]
    [Scenario("shots-apart-versus")]
    internal sealed partial class ShotsApartProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Open = "open", Arm = "arm", Fan = "fan", Knights = "knights", Count = "count", Ready = "ready",
            Held = "bomb-held", HostHeld = "bomb-host-held", BombEarly = "bomb-early", BombUnformed = "bomb-unformed", BombLate = "bomb-late", Quick = "knights-quick", Anew = "knights-anew", Gone = "knights-gone", Waits = "knights-wait", Side = "knights-side", Wall = "knights-wall", Dead = "knights-dead", TargetFell = "knights-fell", Stutter = "knights-stutter", Glide = "knights-glide", Far = "knights-far",
            Streams = "fan-stream", StreamsLate = "fan-stream-late", Aura = "aura", AuraAlone = "aura-alone", Storm = "storm", StormStone = "storm-stone", StormAgain = "storm-again", StormPaced = "storm-paced",
            Stutters = "storm-stutters", HostStands = "storm-host-stands", GuestStands = "storm-guest-stands", Nap = "nap",
            GapBeam = "gap-beam", GapVacuum = "gap-vacuum", GapChess = "gap-chess", GapDrop = "gap-drop",
            LancersStopped = "lancers-stopped", Archers = "archers", Nearer = "archers-nearer", Shoot = "archers-shoot", LateArchers = "archers-late", Weapon = "weapon", Bomb = "bomb", Dragon = "dragon", Wanders = "dragon-wanders", Splash = "dragon-bursts", PastEnd = "dragon-past-its-end", LastCry = "dragon-last-cry", MidCry = "dragon-mid-cry", Vines = "vine-order", Waves = "wave-order", Boulders = "boulders", Orbs = "orbs", OrbsAlone = "orbs-alone", OrbsNobody = "orbs-nobody", Mages = "mages", Lancers = "lancers", Stands = "archers-stand", Ring = "ring", RingPushed = "ring-pushed";
        private const float LimitSec = 20f, NearEnough = 0.7f, ArmsSec = 1f;
        private const int Bolts = 11, EndsEarly = 5, Uncut = 99;                    // the ball shoots 13 or 14 in its flight, one every 0.125 s
        private const string WeaponOver = "weapon-over", WeaponBeside = "weapon-beside", WeaponSlides = "weapon-slides";
        private const float BesideBy = 0.7f, OnOneLine = 0.25f;
        private const float FanBehindSec = 0.4f, FlightSec = 4f;     // the guest's ball begins later: the host's word is there when it ends
        private const float KnightsBehindSec = 0.1f, KnightsAheadSec = 0.16f, StrikesSec = 12f, GoneSec = 3f;
        private const float BesideDegrees = 6f, StrikesFrom = 2.4f;   // a knight strikes when it is nearer than 2.5
        private const float SeemsFrom = 6f, BeforeWall = 1f;        // units
        private const float WallsAway = 8f, WallThick = 2f;          // from the target
        private const float HidesSec = 0.1f;                         // AwaitWord.WaitSec is longer
        private const float FarUnits = 9.4f, NearUnits = 8.5f;       // from its target; the game's border is 8.94
        private const float ArchersSec = 5f, ArchersLeaveSec = 8f, LastArrowsSec = 1f, WeaponSec = 2f, WeaponLives = 5f, WeaponOverSec = 0.6f, OverDegrees = 3f, WeaponsWay = 6f;
        private const int ArcherCount = 3;
        private const float BombSec = 3f, BombRadius = 3f, BombAway = 2.5f, DragonSec = 3f, DragonLeavesSec = 15f, SeesNobody = -1f; // a bomb lies there for 2.5 s
        private const float BombAhead = 3.5f; // versus: so far from its wizard. The game's bomb goes for the nearest wizard, its own too
        private const int TakenOnes = 4;
        private const float WavesGoneSec = 3f;
        private static readonly List<string> _taken = new List<string>(); // by their numbers, in the order of the cast
        private static bool _listens;
        private const float FlightLength = 14f, Together = 1.5f, LateTogether = 1.2f; // units; a strike comes 2 to 2.5 units before the target
        private const int KnightCount = 5, Strikes = 4, FlipAt = 3, StrikesUntilGone = 2, StrikesOfSignature = 3 + 6 + 3 + 4 + 5;  // strikes that are left after the first run

        private static readonly AccessTools.FieldRef<ThunderFanBall, int> Shot = AccessTools.FieldRefAccess<ThunderFanBall, int>("shootIndex");
        private static readonly AccessTools.FieldRef<PhantomKnight, int> StrikesLeft = AccessTools.FieldRefAccess<PhantomKnight, int>("hitCount");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> Struck = AccessTools.FieldRefAccess<PhantomKnight, bool>("moveDone");
        private static readonly AccessTools.FieldRef<PhantomKnight, float> DashesFrom = AccessTools.FieldRefAccess<PhantomKnight, float>("dashAnimThreshold");
        private static readonly AccessTools.FieldRef<PhantomKnight, float> GatheredBefore = AccessTools.FieldRefAccess<PhantomKnight, float>("chargeAnimStartTime");
        private const int DiceOfTheTest = 88888;
        private const float DashesAtOnce = 1.4f; // the clip of its blow is so far when a run ends; from 1.35 on also the last knight has gathered

        // Of the present cast on this screen.
        private static ThunderFanBall? _ball;
        private const float AuraReach = 1.5f, AuraLooksFor = 6f, SameWayDegrees = 2f;
        private static readonly AccessTools.FieldRef<Player.UseElectricAura, Vector2> AuraWay = AccessTools.FieldRefAccess<Player.UseElectricAura, Vector2>("strikeVector");
        private static Player.UseElectricAura? _aura;
        private static bool _auraSaw; // somebody stood in reach of its blow
        private static Vector2 AuraStruck => _aura == null ? Vector2.zero : AuraWay(_aura);
        private static ThunderFanProjectile? _bolt; // the one that sends lightning back
        private static int _streamAt; // its number; 0: no such step
        private static bool _streamed;
        private static readonly AccessTools.FieldRef<ThunderFanBall, ThunderFanProjectile> LastBolt = AccessTools.FieldRefAccess<ThunderFanBall, ThunderFanProjectile>("currentFP");
        private static readonly AccessTools.FieldRef<ThunderFanProjectile, LightningStream?> StreamOf = AccessTools.FieldRefAccess<ThunderFanProjectile, LightningStream?>("currentLS");
        private static int _cutAt = Uncut, _bolts = -1, _goneOut, _late;
        private static bool _flip, _quick, _anew, _endThem, _hide, _beside, _lastRun, _wall, _dead;
        private static Vector2? _bodyAt;     // of the dead enemy, as long as a knight goes for it
        private const float Sideways = 3f, BodysSpeed = 12f, BodyHurries = 1.5f;
        private static GameObject? _walls;   // guest, co-op: those of the test
        private static int _walled;          // knights that stood before a wall
        private static Vector2? _seen;       // from its target, of the one whose run ends now
        private static int _struck, _caster; // strikes of all knights
        private static readonly Dictionary<int, Vector2> _strikes = new Dictionary<int, Vector2>(); // 10 * knight + strikes left -> seen from the target

        private static readonly Dictionary<int, Vector2> _lastFrom = new Dictionary<int, Vector2>(), _lastWays = new Dictionary<int, Vector2>(); // knight -> where it struck last, how far it ran on from there
        private static readonly HashSet<int> _turned = new HashSet<int>(); // guest: knights that were put round their target
        private const string LastRun = "knights-last", CutRun = "knights-cut", EarlyWords = "knights-early", Ahead = "knights-ahead", Thrown = "knights-thrown", JustHit = "knights-hit";
        private const float FarBehindSec = 0.3f; // knights-early: longer than the host's first strikes take from its cast (0.11 to 0.4 s)
        private const float WayDegrees = 25f, LeastRun = 0.5f;
        private static readonly Dictionary<int, string> _sides = new Dictionary<int, string>(); // as _strikes: to which side, and to which it would by itself; "?": without the host's word
        private static readonly Dictionary<int, string> _alive = new Dictionary<int, string>(); // as _strikes, of the step in which one dies: number and place of a target that lived

        private static readonly Dictionary<int, float> _hidden = new Dictionary<int, float>(); // knight -> until when it finds nobody
        private static readonly AccessTools.FieldRef<PhantomKnight, Entity?> KnightsTarget = AccessTools.FieldRefAccess<PhantomKnight, Entity?>("targetEntity");

        private const float WordHeldSec = 0.45f; // from where the last of the guest's archers is about to pick; well over AwaitWord.WaitSec and a round trip, well under SharedRun.LastWordSec
        private static bool _archersLate, _letsWordsGo;
        private static float _lastPutAt;
        private static int _wordsHeld;         // guest: words that came while its archers stood, and were held back
        private static readonly List<ShotTarget> _archersWords = new List<ShotTarget>();
        private static readonly Dictionary<PhantomArcher, Vector2> _archersWay = new Dictionary<PhantomArcher, Vector2>(); // from its target
        private static float _archersFrom; // 0: no such step. How far from its target each archer is put before its second shot
        private static readonly List<PhantomArcher> _put = new List<PhantomArcher>(), _acted = new List<PhantomArcher>();
        private static readonly List<string> _archersDid = new List<string>();
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Opens = AccessTools.FieldRefAccess<PhantomArcher, bool>("isFirstAtk");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Leaves = AccessTools.FieldRefAccess<PhantomArcher, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Stopped = AccessTools.FieldRefAccess<PhantomArcher, bool>("dashCompleted");
        private static readonly AccessTools.FieldRef<PhantomArcher, bool> Shooting = AccessTools.FieldRefAccess<PhantomArcher, bool>("atkStarted");
        private static readonly AccessTools.FieldRef<PhantomArcher, int> Pause = AccessTools.FieldRefAccess<PhantomArcher, int>("delayStopwatchID");
        private static readonly AccessTools.FieldRef<PhantomArcher, TargetInfo?> ArchersTarget = AccessTools.FieldRefAccess<PhantomArcher, TargetInfo?>("targetInfo");

        private static ChaosWeapon? _weapon;
        private static bool _seenAsItSetsOff; // _burst is where the weapon was after the first step of its flight
        private static Vector2 _weaponWay; // where to it flew as it burst
        private static bool _byItself;     // its time is up: nobody lets it go
        private static readonly AccessTools.FieldRef<ChaosWeapon, Vector2> WeaponFlies = AccessTools.FieldRefAccess<ChaosWeapon, Vector2>("relVec");
        private static Vector2? _burst, _targetThen; // where its target stood then
        private static readonly AccessTools.FieldRef<ChaosWeapon, bool> Released = AccessTools.FieldRefAccess<ChaosWeapon, bool>("relCompleted");

        // Where each orb burst, or from where each mage shot, in their order.
        private static readonly SortedDictionary<int, Vector2> _ended = new SortedDictionary<int, Vector2>();
        private static readonly List<Component> _made = new List<Component>();
        private static readonly List<Component> _putAside = new List<Component>();
        private const int OrbCount = 6, MageCount = 2;
        private const int LateWordMs = 120;   // the guest is ahead by about as much already
        private const float OrbAside = 2f, MageAside = 1.5f, OrbsSec = 8f, MagesSec = 3f, BehindSec = 0.12f;
        private static bool _phantoms, _alone, _nobody, _lancers, _stands;
        private const int LancerCount = 4;
        private const float LancerAside = 3f, ArcherAside = 1.5f, LancersSec = 6f, StandSec = 8f;
        private static readonly Dictionary<PhantomArcher, int> _picks = new Dictionary<PhantomArcher, int>();
        private static readonly AccessTools.FieldRef<PhantomLancer, Vector2> LancersGoal = AccessTools.FieldRefAccess<PhantomLancer, Vector2>("targetPosition");
        private const float RingSec = 0.5f, RingSpeed = 3f, RingLongestSec = 3f, RingDegrees = 10f;
        private static readonly AccessTools.FieldRef<PhantomOrb, TargetInfo?> OrbsTarget = AccessTools.FieldRefAccess<PhantomOrb, TargetInfo?>("targetInfo");
        private static readonly AccessTools.FieldRef<Player.UseChaosWeapons, Vector2> RingWay = AccessTools.FieldRefAccess<Player.UseChaosWeapons, Vector2>("curDirVec");

        private static MagmaBomb? _bomb;
        private const float BombHeldSec = 0.25f, BombFlies = 0.5f;
        private static bool _holdBomb;    // on this screen
        private static float _bombFreeAt; // 0 until it could fly
        private static Vector2 _bombFrom, _bombWas;
        private static bool _byWord;      // guest: the host's word was here as it burst
        private static bool _bombHunts;   // it went for somebody as it burst
        private const float FormsLaterSec = 0.6f;
        private static bool _bombFormed, _bombInTime; // as it burst: its orb had formed; its own time for that had come
        private static float _bombFormsAt;
        private static readonly AccessTools.FieldRef<MagmaBomb, float> FormSec = AccessTools.FieldRefAccess<MagmaBomb, float>("primeTime");
        private static readonly AccessTools.FieldRef<MagmaBomb, bool> BombPrimed = AccessTools.FieldRefAccess<MagmaBomb, bool>("primed");
        private static readonly AccessTools.FieldRef<MagmaBomb, Entity?> BombHunts = AccessTools.FieldRefAccess<MagmaBomb, Entity?>("currentEntity");
        private static AquaDragon? _dragon;
        private static bool _wanders, _pushedAside;
        private static float _dragonSince;
        private static Vector2? _dragonAt; // at that age
        private static Vector2? _dragonBurst;
        private static bool _asideAgain;
        private const float ShortSec = 2f, HostLongerSec = 0.3f, CriesSec = 0.04f, MidSec = 1f, OutOfReach = 7f; // DragonEnd.WaitSec is longer than the second, LastSec than the third
        private static string _dragonsEnd = "";      // PastEnd, LastCry or MidCry
        private static float _dragonEnds;            // by its own clock, before anything was added
        private static int _dragonPut, _dragonTouched, _criesBefore; // steps on the target, touches
        private static readonly AccessTools.FieldRef<AquaDragon, FSM> DragonStates = AccessTools.FieldRefAccess<AquaDragon, FSM>("fsm");
        private static readonly AccessTools.FieldRef<AquaDragon, TargetInfo?> DragonTarget = AccessTools.FieldRefAccess<AquaDragon, TargetInfo?>("closestTargetInfo");
        private const float AsideAt = 1f, SeenAt = 5f, Aside = 3f, LastSec = 0.12f; // DragonEnd.NearSec is shorter
        private static readonly AccessTools.FieldRef<AquaDragon, int> DragonLife = AccessTools.FieldRefAccess<AquaDragon, int>("lifeStopwatchID");
        private static readonly AccessTools.FieldRef<AquaDragon, Vector2> DragonHeads = AccessTools.FieldRefAccess<AquaDragon, Vector2>("currentVector");
        private const int DragonSetsOutMs = 100; // a step of the physics or two; it looks every 250 ms by itself
        private static float _dragonTold; // when this guest heard whom the host's goes for
        private static int _dragonAfterMs; // so long after that its own set out
        private static string _dragonHunts = "nobody"; // whom it went for first
        private static readonly AccessTools.FieldRef<MagmaBomb, float> BlastRadius = AccessTools.FieldRefAccess<MagmaBomb, float>("blastRadius");
        private static readonly AccessTools.FieldRef<MagmaBomb, ChaosQuickStopwatch> BombLooksAgain = AccessTools.FieldRefAccess<MagmaBomb, ChaosQuickStopwatch>("targetStopwatch");
        private static readonly AccessTools.FieldRef<AquaDragon, float> DragonSees = AccessTools.FieldRefAccess<AquaDragon, float>("targetRange");
        private static readonly AccessTools.FieldRef<Player.UseAquaDragon, Vector2> DragonFrom = AccessTools.FieldRefAccess<Player.UseAquaDragon, Vector2>("currentPosition");
        private static readonly AccessTools.FieldRef<Player.UseAquaDragon, AquaDragon> NewDragon = AccessTools.FieldRefAccess<Player.UseAquaDragon, AquaDragon>("currentAD");

        private static readonly SortedDictionary<int, float> _gathered = new SortedDictionary<int, float>(); // by knight

        private static readonly BoolVarStatMod _survive = new BoolVarStatMod("ShotsApart", true, 0), _noFall = new BoolVarStatMod("ShotsApart", true, 0);
        private float _castAt = -1f; // guest

        public ShotsApartProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            HarmonyMethod Own(string name, int priority = Priority.Normal) => new HarmonyMethod(typeof(ShotsApartProof), name) { priority = priority };
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanBall), "FixedUpdate"), postfix: Own(nameof(Cut), Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanBall), "ResetProjectile"), postfix: Own(nameof(BallOver)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HostsWord), "GoOut"), prefix: Own(nameof(GoesOut)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosSwordStorm), "QueueSword"), prefix: Own(nameof(SwordQueued)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FanShots), "ShootLate"), postfix: Own(nameof(ShotLate)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanProjectile), "ResetProjectile"), postfix: Own(nameof(SentBack)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FanShots), "StreamLate"), postfix: Own(nameof(SentBackLate)));
            h.Patch(AccessTools.DeclaredMethod(typeof(SharedRun), "EndsHere"), prefix: Own(nameof(SeemsElsewhere)));
            // Before KnightRuns looks where the run has ended.
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "Update"), prefix: Own(nameof(Runs)), postfix: Own(nameof(RunOver), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "FixedUpdate"), prefix: Own(nameof(Dashes), Priority.First), postfix: Own(nameof(StrikesNow)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "AquireTarget"), postfix: Own(nameof(FindsNobody), Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnightRuns), nameof(KnightRuns.HostsSide)), prefix: Own(nameof(HostStruck)));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnightRuns), nameof(KnightRuns.HostsSide)), prefix: Own(nameof(HoldsSide)));
            h.Patch(ShowsWord, prefix: Own(nameof(HoldsWord)));
            h.Patch(AccessTools.Method(typeof(Entity), "ApplyKnockback"), postfix: Own(nameof(TargetIsHit)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomTargetSync), "Show"), prefix: Own(nameof(HoldsArchersWord)));
            // Before PhantomTargetSync looks how far it is.
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomArcher), "Update"), prefix: Own(nameof(PutArcher), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomArcher), "StartDash"), prefix: Own(nameof(ArcherDashes)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomArcher), "CreateProjectile"), prefix: Own(nameof(ArcherShoots)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleCollision"), prefix: Own(nameof(WeaponTouches)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosWeapon), "ResetProjectile"), prefix: Own(nameof(WeaponBursts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosWeapon), "FixedUpdate"), prefix: Own(nameof(WeaponHasSetOff)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MagmaBomb), "Update"), prefix: Own(nameof(BombFindsNobody), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(MagmaBomb), "FixedUpdate"), prefix: Own(nameof(LetBombFly)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MagmaBomb), "Detonate"), prefix: Own(nameof(BombBursts), Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.VinePullDash), "CreateVine"), prefix: Own(nameof(VineTakes)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonIceWaveState), "SetUltVars"), prefix: Own(nameof(WaveTakes)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AquaDragon), "FixedUpdate"), prefix: Own(nameof(DragonFlies), Priority.First), postfix: Own(nameof(DragonAtItsEnd), Priority.Last));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(AquaDragon), "DeadState"), "OnEnter"), postfix: Own(nameof(DragonBursts)));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(AquaDragon), "AttackState"), "OnTargetHit"), prefix: Own(nameof(DragonTouches)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BoulderShield), "Start"), postfix: Own(nameof(BoulderBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomSummoner), "CreateOrb"), postfix: Own(nameof(OrbIsThere)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomOrb), "Attack"), prefix: Own(nameof(OrbPicks)));
            // Before PhantomTargetSync hears of it.
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomOrb), "FindTarget"), postfix: Own(nameof(OrbFindsNobody), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomOrb), "DestroyOrb"), postfix: Own(nameof(OrbBursts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomLancer), "FindTarget"), postfix: Own(nameof(LancerPicks), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomLancer), "CreatePillar"), prefix: Own(nameof(LancerLands)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomArcher), "FindTarget"), postfix: Own(nameof(ArcherPicks), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomArcher), "ReleaseProjectile"), prefix: Own(nameof(ArcherLetsGo)));
            // Before PhantomMages puts it where the host's stands.
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomMage), "Create"), postfix: Own(nameof(MageIsThere), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomMage), "CreateFireball"), prefix: Own(nameof(MageShoots)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HunterSync), "Show"), prefix: Own(nameof(DragonIsTold), Priority.First));
            h.Patch(AccessTools.DeclaredMethod(typeof(AquaDragon), "UpdateTargetInfo"), postfix: Own(nameof(DragonHunts), Priority.Last));
        }

        // -- On both screens ---------------------------------------------------------------------

        private static readonly AccessTools.FieldRef<PhantomSummoner, PhantomOrb> NewOrb = AccessTools.FieldRefAccess<PhantomSummoner, PhantomOrb>("currentPO");
        private static readonly AccessTools.FieldRef<PhantomOrb, bool> Dashed = AccessTools.FieldRefAccess<PhantomOrb, bool>("atkCompleted");

        // The orbs of the two summoners are told apart by where they appear: the dice of the summoners may let the second go first on one screen.
        private static void OrbIsThere(PhantomSummoner __instance)
        {
            if (_phantoms) _made.Add(NewOrb(__instance));
        }

        private static int NumberOf(Component thing) => _made.FindIndex(m => ReferenceEquals(m, thing));

        private static void OrbPicks(PhantomOrb __instance)
        {
            if (_alone && NetManager.IsHost && NumberOf(__instance) >= 0 && Dashed(__instance) && _putAside.Count == 0)
            {
                _putAside.Add(__instance); // once
                LaneLink.Nap(LateWordMs);
            }
            if (_alone || NetManager.IsHost || NumberOf(__instance) < 0 || !Dashed(__instance) || _putAside.Contains(__instance)) return;
            _putAside.Add(__instance);
            Diagnostics.SyncRecorder.StepApart("the phantom orb is pushed aside");
            __instance.transform.position += OrbAside * Vector3.up;
        }

        private static void OrbFindsNobody(PhantomOrb __instance, ref bool __result)
        {
            if (NumberOf(__instance) < 0 || !Dashed(__instance)) return;
            if (!_nobody)
            {
                if (!_alone || NetManager.IsHost || _putAside.Contains(__instance)) return;
                _putAside.Add(__instance);
            }
            if (_alone) Diagnostics.SyncRecorder.StepApart("the phantom orb finds nobody");
            OrbsTarget(__instance) = null;
            __result = false;
        }

        // Not one that waits for the host's word.
        private static void OrbBursts(PhantomOrb __instance, bool __runOriginal)
        {
            if (!__runOriginal) return;
            int nth = NumberOf(__instance);
            if (nth >= 0 && !_ended.ContainsKey(nth)) _ended[nth] = __instance.transform.position;
        }

        private static void LancerPicks(PhantomLancer __instance, bool __result)
        {
            if (!_lancers || !__result || NumberOf(__instance) >= 0) return;
            _made.Add(__instance);
            if (_stopped) StandsInTheWay(__instance);
            else if (!NetManager.IsHost) LancersGoal(__instance) += LancerAside * Vector2.up;
        }

        private static bool _stopped;
        private static float _stoppedBy; // by how much the furthest one comes down short

        // It is gone at the end of this frame, in which the jump begins.
        private static void StandsInTheWay(PhantomLancer lancer)
        {
            if (NumberOf(lancer) % 2 == 0 != NetManager.IsHost) return;
            Diagnostics.SyncRecorder.StepApart("something stands in the way of a phantom lancer");
            Vector2 at = lancer.transform.position, goal = LancersGoal(lancer);
            var obstacle = new GameObject("InTheWay") { layer = LayerMask.NameToLayer("Obstacle") };
            obstacle.transform.position = (at + goal) / 2f;
            obstacle.AddComponent<CircleCollider2D>().radius = 0.25f;
            _stoppedBy = Mathf.Max(_stoppedBy, Vector2.Distance(goal, lancer.GetComponent<ThrownItem>().GetLineCastTargetPosition(at, goal)));
            UnityEngine.Object.Destroy(obstacle);
        }

        private static void LancerLands(PhantomLancer __instance)
        {
            int nth = NumberOf(__instance);
            if (_lancers && nth >= 0 && !_ended.ContainsKey(nth)) _ended[nth] = __instance.transform.position;
        }

        private static void ArcherPicks(PhantomArcher __instance)
        {
            if (!_stands) return;
            int picks = _picks.TryGetValue(__instance, out int before) ? before + 1 : 1;
            _picks[__instance] = picks;
            if (picks == 1) _made.Add(__instance);
            else if (picks == 2 && !NetManager.IsHost) BodyMoves.By(__instance.transform, __instance.rigidbody2D, ArcherAside * Vector2.up);
        }

        private static void ArcherLetsGo(PhantomArcher __instance)
        {
            int nth = NumberOf(__instance);
            if (_stands && nth >= 0 && _picks[__instance] >= 3 && !_ended.ContainsKey(nth)) _ended[nth] = __instance.transform.position;
        }

        private static void MageIsThere(PhantomMage __result)
        {
            if (!_phantoms) return;
            _made.Add(__result);
            if (NetManager.IsHost) return;
            Diagnostics.SyncRecorder.StepApart("the phantom mage stands aside");
            __result.transform.position += MageAside * Vector3.up;
        }

        private static void MageShoots(PhantomMage __instance)
        {
            int nth = NumberOf(__instance);
            if (nth >= 0 && !_ended.ContainsKey(nth)) _ended[nth] = __instance.transform.position;
        }

        private static string EndedText() => _ended.Count == 0 ? "none" : string.Join(";", _ended.Values.Select(at => Text(at.x) + ":" + Text(at.y)).ToArray());

        private static void Cut(ThunderFanBall __instance)
        {
            if (_streamAt > 0 && ReferenceEquals(__instance, _ball))
            {
                // One step after it was shot: it has begun by then.
                if (NetManager.IsHost && _bolt != null && !_streamed) _bolt.ResetProjectile();
                if (ReferenceEquals(_bolt, null) && Shot(__instance) == _streamAt) _bolt = LastBolt(__instance);
            }
            if (ReferenceEquals(__instance, _ball) && _bolts < 0 && Shot(__instance) >= _cutAt) __instance.ResetProjectile();
        }

        private static void BallOver(ThunderFanBall __instance)
        {
            if (ReferenceEquals(__instance, _ball) && _bolts < 0) _bolts = Shot(__instance);
        }

        // Guest: the bolt comes to its end only when the ball is gone.
        private static void EndBolt()
        {
            if (!(_streamAt > 0 && _bolts >= 0 && _ball == null && _bolt != null && _bolt.gameObject.activeInHierarchy)) return;
            Diagnostics.SyncRecorder.StepApart("the bolt ends after its ball");
            _bolt.ResetProjectile();
        }

        private static void SentBack(ThunderFanProjectile __instance) => SentBackLate(__instance);

        private static void SentBackLate(ThunderFanProjectile __0)
        {
            if (ReferenceEquals(__0, _bolt) && !ReferenceEquals(StreamOf(__0), null)) _streamed = true;
        }

        private static void GoesOut() => _goneOut++;
        private static void ShotLate(ThunderFanProjectile __result)
        {
            if (__result != null && __result.gameObject.activeInHierarchy) _late++;
        }

        private static void Runs(PhantomKnight __instance, out int __state)
        {
            __state = StrikesLeft(__instance);
            _gathered[NumberOf(__instance)] = GatheredBefore(__instance);
            if (_quick) DashesFrom(__instance) = DashesAtOnce;
            WaitsForTheFall(__instance);
            if (_dead && ShotTargetSync.TargetOf(__instance) is Entity body && body != null && body.health.CurrentHealthValue <= 0)
            {
                _bodyAt = body.transform.position;
                if (NetManager.IsHost) return;
                Diagnostics.SyncRecorder.StepApart("the picture of a dead body goes faster");
                body.anim.speed = BodyHurries;
            }
        }

        // The game lets each knight of a cast begin a little later than the one before (UsePhantomKnights.ExecuteSkill).
        private static int NumberOf(PhantomKnight knight) => Mathf.RoundToInt((knight.chargeAnimThreshold - 0.75f) / 0.15f);

        private static void LooksAnew(PhantomKnight knight)
        {
            if (_anew && NetManager.IsHost) ShotTargetSync.ChooseAnew(knight, Wizard(_caster));
        }

        private static void RunOver(PhantomKnight __instance, int __state)
        {
            int left = StrikesLeft(__instance);
            NotesRun(__instance, __state);
            NotesOut(__instance);
            NotesGlide(__instance, __state);
            CutsLastRun(__instance);
            // Up to where it vanishes: the host's word can come at the end of its run.
            if (left == 0 && _lastFrom.TryGetValue(NumberOf(__instance), out Vector2 from)) _lastWays[NumberOf(__instance)] = __instance.rigidbody2D.position - from;
            if (left == 0 && __state == 1 && NumberOf(__instance) % 2 == 1) LooksAnew(__instance);
            if (_endThem && NetManager.IsHost && left == Strikes - StrikesUntilGone && __state == left + 1)
                AccessTools.DeclaredMethod(typeof(PhantomKnight), "DestroyKnight").Invoke(__instance, null);
            var target = ShotTargetSync.TargetOf(__instance);
            _seen = null;
            if (_wall && !NetManager.IsHost && left != __state && left == FlipAt && target != null) PutBeforeWall(__instance, target.transform.position);
            if (_dead && !NetManager.IsHost && left < __state) __instance.rigidbody2D.position += Sideways * Vector2.up;
            if (!_flip || left == __state || left != FlipAt || target == null) return;
            __instance.rigidbody2D.position = 2f * (Vector2)target.transform.position - __instance.rigidbody2D.position;
            __instance.rigidbody2D.velocity = -__instance.rigidbody2D.velocity; // as one that came from there: it runs on until its next dash
        }

        // Guest, in co-op: the floor of the boss room ends at pits, and there was no wall in reach (2026-12-28_11-06-09: "0 of 5"). So the test puts eight around
        // the target, as those of the arena in versus. The wizards stand inside.
        private static void RaiseWalls(Vector2 middle)
        {
            const int Sides = 8;
            Diagnostics.SyncRecorder.StepApart("walls stand around the target");
            _walls = new GameObject("ShotsApartWalls");
            for (int side = 0; side < Sides; side++)
            {
                var turn = Quaternion.Euler(0f, 0f, side * 360f / Sides);
                var wall = new GameObject("Wall") { layer = LayerMask.NameToLayer("Wall") };
                wall.transform.parent = _walls.transform;
                wall.transform.position = (Vector3)middle + turn * ((WallsAway + WallThick / 2f) * Vector3.right);
                wall.transform.rotation = turn;
                wall.AddComponent<BoxCollider2D>().size = new Vector2(WallThick, 2f * (WallsAway + WallThick) * Mathf.Tan(Mathf.PI / Sides));
            }
        }

        // On that side of its target where it stands, so that the host's place is further out than the one that it seems to have here: by 6 units at least, also a quarter turn away.
        // With 45 degrees one of five found only pits before its wall, as the knights knock the target about (2026-12-29_19-25-40: "4 of 5").
        private const int MostAside = 90;

        private static void PutBeforeWall(PhantomKnight knight, Vector2 target)
        {
            Vector2 stood = (knight.rigidbody2D.position - target).normalized;
            float least = FlightLength;
            Vector2? way = null;
            for (int angle = -MostAside; angle <= MostAside; angle += 15)
            {
                Vector2 to = Quaternion.Euler(0f, 0f, angle) * stood;
                var wall = Physics2D.Linecast(target, target + FlightLength * to, ChaosCollisions.layerAllWall);
                if (wall.collider == null || wall.distance >= least || Free(target, to) < wall.distance - 2f) continue; // a crate or a pit before it
                least = wall.distance;
                way = to;
            }
            if (!(way is Vector2 away))
            {
                Plugin.Log.LogInfo($"[AUTOTEST] note no-wall knight {NumberOf(knight)} stood {Text(stood.x)}:{Text(stood.y)} from its target at {Text(target.x)}:{Text(target.y)}, and something lay before each wall there");
                return;
            }
            EnemyPlaces.Put(knight, target + Mathf.Max(0f, least - BeforeWall) * away);
            _seen = -SeemsFrom * away;
            _walled++;
        }

        private static void SeemsElsewhere(ref float __1, ref float __2)
        {
            if (!(_seen is Vector2 seen)) return;
            __1 = seen.x;
            __2 = seen.y;
            _seen = null;
        }

        private static readonly AccessTools.FieldRef<PhantomKnight, bool> OnItsWay = AccessTools.FieldRefAccess<PhantomKnight, bool>("dashStarted");

        // Before KnightRuns looks where the target stands.
        private static void Dashes(PhantomKnight __instance, out bool __state)
        {
            __state = Struck(__instance);
            var target = ShotTargetSync.TargetOf(__instance);
            if (_lastRun && !NetManager.IsHost && !__state && target != null && OnItsWay(__instance) && StrikesLeft(__instance) == 1 && !_turned.Contains(NumberOf(__instance)))
            {
                Vector2 stands = target.transform.position, off = __instance.rigidbody2D.position - stands;
                if (off.magnitude >= StrikesFrom + 0.1f) return;
                _turned.Add(NumberOf(__instance));
                Diagnostics.SyncRecorder.StepApart("the phantom knight stands on another side of its target");
                EnemyPlaces.Put(__instance, stands + new Vector2(-off.y, off.x));
                return;
            }
            if (_throws && !NetManager.IsHost && !__state && target != null && OnItsWay(__instance)) ComesAsItFlies(__instance, target);
            if (!_beside || __state || !OnItsWay(__instance) || target == null) return;
            Vector2 its = target.transform.position, from = (Vector2)__instance.transform.position - its;
            if (from.magnitude >= StrikesFrom + 0.1f) return;
            float quarter = Mathf.Floor(Mathf.Atan2(from.y, from.x) * Mathf.Rad2Deg / 90f) * 90f;
            Vector2 at = its + StrikesFrom * (Vector2)(Quaternion.Euler(0f, 0f, quarter + 45f + (NetManager.IsHost ? BesideDegrees : -BesideDegrees)) * Vector3.right);
            __instance.transform.position = new Vector3(at.x, at.y, __instance.transform.position.z);
            __instance.rigidbody2D.position = at;
        }

        // knights-stutter, guest: when the word of each of the host's strikes was here, and how long after that the same one came here.
        private const int StandsStillMs = 350, StandsAfter = 3; // strikes
        private const float WasLate = 0.15f;
        // The latest that a last strike may come after the host's word of it was here, so without the way. What the catching up may leave: less than CatchUp.Least is no reason to hurry. Or, of a knight that has
        // no time to win more: how late its strike before was, less half the time since; in a second of hurry the knights won 0.5 to 1.1 s (31 ways of the runs 2026-12-30_13-59-30 and 14-02-46).
        // And the longest picture of this game since that strike: the words are read and the knights move once in each. 0.1 s for everything was less than Least alone, and red three times in eight.
        private const float WinsAtLeast = 0.5f, Picture = 1f / 60f;
        private static readonly Dictionary<int, int> _toldAt = new Dictionary<int, int>(); // by the clock of the network
        private static int _forgotten; // strikes whose word had come and that knew nothing of it
        private static bool _stutters;
        private static float _wasLate, _lastLate;
        private static float _overLimit;        // by how much the worst last strike was over its own limit, below 0: under it
        private static string _limitSaid = "";  // that strike, its limit and the parts
        private static readonly Dictionary<int, float> _lateBefore = new Dictionary<int, float>(); // of each knight's last strike so far
        private static readonly Dictionary<int, float> _struckAt = new Dictionary<int, float>();
        private static readonly List<KeyValuePair<float, float>> _longOnes = new List<KeyValuePair<float, float>>(); // when a long picture was over, and by how much it was too long
        private static int _lastOnes;
        private static int _stoodAt = -1;       // the frame in which it stood still, -1: not yet
        private static float _longestSince;     // its longest frame since then

        // Not by Time.unscaledTime: a word that waited out the standstill is read in that same frame, whose time is still that of its beginning (0.88 s late instead of 0.53, 2026-12-30_10-33-14).
        private static void HostStruck(ShotTarget word, int heardMs)
        {
            if (_waitsForKnights && word.Round == Strikes) _beforeKnights++;
            if (_stutters && !_toldAt.ContainsKey(10 * word.Index + word.Round)) _toldAt[10 * word.Index + word.Round] = heardMs;
        }

        // The time of the standstill itself is that of the next frame.
        protected override void EachFrame()
        {
            HeldWordGoesOn();
            ThrowsOn();
            if (!_stutters || _stoodAt < 0 || Time.frameCount <= _stoodAt + 1) return;
            _longestSince = Mathf.Max(_longestSince, Time.unscaledDeltaTime);
            NotesLongPicture();
        }

        // The physics step of a strike can come before EachFrame in the same frame.
        private static void NotesLongPicture()
        {
            float over = Time.unscaledDeltaTime - 1f / 60f;
            if (Time.unscaledDeltaTime <= LongFrame || _stoodAt < 0 || Time.frameCount <= _stoodAt + 1) return;
            if (_longOnes.Count == 0 || _longOnes[_longOnes.Count - 1].Key != Time.unscaledTime) _longOnes.Add(new KeyValuePair<float, float>(Time.unscaledTime, over));
        }

        private static void HowLate(int knight, int left, bool knows)
        {
            if (!_stutters || NetManager.IsHost) return;
            if (!knows && _toldAt.ContainsKey(10 * knight + left)) _forgotten++;
            if (_struck == StandsAfter)
            {
                Diagnostics.SyncRecorder.StepApart("this game stands still");
                LaneLink.Nap(StandsStillMs);
                _stoodAt = Time.frameCount;
            }
            float late = _toldAt.TryGetValue(10 * knight + left, out int told) ? (NetManager.NowMs - told) / 1000f : 0f; // no word yet: it is not late
            if (_struck > StandsAfter && left > 1) _wasLate = Mathf.Max(_wasLate, late);
            float before = _struckAt.TryGetValue(knight, out float at) ? at : 0f;
            float lateBefore = _lateBefore.TryGetValue(knight, out float then) ? then : 0f;
            _struckAt[knight] = Time.unscaledTime;
            _lateBefore[knight] = late;
            if (left > 1) return;
            NotesLongPicture();
            float tooLong = _longOnes.Where(p => p.Key > before).Select(p => p.Value).DefaultIfEmpty(0f).Max();
            _lastLate = Mathf.Max(_lastLate, late);
            float left0 = Mathf.Max(CatchUp.Least, lateBefore - WinsAtLeast * (Time.unscaledTime - before)), limit = left0 + Picture + tooLong;
            if (late - limit > _overLimit)
            {
                _overLimit = late - limit;
                _limitSaid = $"knight {knight} {Text(late)} s, at most {Text(limit)}: {Text(left0)} that may be left, {Text(Picture + tooLong)} a picture";
            }
            _lastOnes++;
        }

        private static void StrikesNow(PhantomKnight __instance, bool __state)
        {
            var target = ShotTargetSync.TargetOf(__instance);
            if (__state || !Struck(__instance) || target == null) return;
            int knight = NumberOf(__instance);
            _struck++;
            NotesStrike(knight, StrikesLeft(__instance), target);
            HowLate(knight, StrikesLeft(__instance), NetManager.IsHost || KnightRuns.KnowsSide(__instance));
            if (StrikesLeft(__instance) == 1)
            {
                _lastFrom[knight] = __instance.rigidbody2D.position;
                _lastStruckAt[knight] = Time.time;
            }
            _strikes[10 * knight + StrikesLeft(__instance)] = __instance.transform.position - (_dead || _throws ? Vector3.zero : target.transform.position);
            Vector2 way = target.transform.position - __instance.transform.position;
            _sides[10 * knight + StrikesLeft(__instance)] = $"{(byte)__instance.facingDirection}{StrikeSides.Of(way.x, way.y)}{(NetManager.IsHost || KnightRuns.KnowsSide(__instance) ? "" : "?")}";
            if (_dead && target.health.CurrentHealthValue > 0 && target.GetComponent<EnemyNetId>() is EnemyNetId its && its != null)
                _alive[10 * knight + StrikesLeft(__instance)] = $"{its.Id}/{Text(target.transform.position.x)}/{Text(target.transform.position.y)}";
            if (StrikesLeft(__instance) == 1 && knight % 2 == 0) LooksAnew(__instance);
        }

        // Guest: as if its enemy were not there yet.
        private static void FindsNobody(PhantomKnight __instance)
        {
            if (!_hide || NetManager.IsHost || StrikesLeft(__instance) != FlipAt) return;
            int knight = NumberOf(__instance);
            if (!_hidden.TryGetValue(knight, out float until)) _hidden[knight] = until = Time.time + HidesSec;
            if (Time.time >= until) return;
            Diagnostics.SyncRecorder.StepApart("the phantom knight finds nobody");
            KnightsTarget(__instance) = null;
        }

        private static Entity? ArchersAim() => GameController.pvpOn ? Wizard(_caster == 0 ? Guest : 0)
            : GameController.enemies.Where(e => e != null && e.GetComponent<EnemyNetId>() != null).Select(e => e.GetComponent<Entity>()).FirstOrDefault();

        // Guest, archers-late: the word waits here, so that it is late in every run and for all three.
        private static bool HoldsArchersWord(ShotTarget __0)
        {
            if (!_archersLate || _letsWordsGo || NetManager.IsHost || __0.Kind != ShotTarget.Archer) return true;
            if (ShotTargetWire.Pick(__0) == 2) _wordsHeld++;
            _archersWords.Add(__0);
            return false;
        }

        private static void LetsArchersWordsGo()
        {
            if (_archersWords.Count == 0 || _archersWay.Count < ArcherCount || Time.time - _lastPutAt < WordHeldSec) return;
            _letsWordsGo = true; // from here on, to the end of the step
            foreach (var word in _archersWords) PhantomTargetSync.Show(word);
            _archersWords.Clear();
        }

        // Once, in the frame in which it is about to choose its second target.
        private static void PutArcher(PhantomArcher __instance)
        {
            // The first arrows push a wizard 0.8 units towards the archers, and one that gave up waiting then shot by itself, right by chance: without the repair archers-late-* in versus was not red.
            if (_archersLate && !NetManager.IsHost)
            {
                if (!_acted.Contains(__instance) && _archersWay.TryGetValue(__instance, out var itsWay) && ArchersAim() is Entity pushed) StandsFrom(__instance, pushed, itsWay);
                LetsArchersWordsGo();
            }
            if (_archersFrom <= 0f || Opens(__instance) || Leaves(__instance) || Shooting(__instance) || !Stopped(__instance)
                || !ChaosStopwatch.Check(Pause(__instance)) || _put.Contains(__instance) || !(ArchersAim() is Entity target)) return;
            _put.Add(__instance);
            _lastPutAt = Time.time;
            Vector2 its = target.transform.position;
            for (int angle = 0; angle < 360; angle += 15)
            {
                Vector2 way = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                if (Free(its, way) < FarUnits + 1f) continue;
                _archersWay[__instance] = way;
                StandsFrom(__instance, target, way);
                return;
            }
            _archersDid.Add("no-room");
        }

        private static void StandsFrom(PhantomArcher archer, Entity target, Vector2 way)
        {
            Vector2 at = (Vector2)target.transform.position + _archersFrom * way;
            archer.transform.position = new Vector3(at.x, at.y, archer.transform.position.z);
            archer.rigidbody2D.position = at;
            archer.rigidbody2D.velocity = Vector2.zero;
        }

        private static void ArcherDashes(PhantomArcher __instance, bool __1) => ArcherDoes(__instance, __1 ? "away" : "nearer");
        private static void ArcherShoots(PhantomArcher __instance) => ArcherDoes(__instance, "shot");

        // Only the first thing after it was put there.
        private static void ArcherDoes(PhantomArcher archer, string what)
        {
            if (!_put.Contains(archer) || _acted.Contains(archer)) return;
            _acted.Add(archer);
            _archersDid.Add(ArchersTarget(archer)?.entity == ArchersAim() ? what : what + "-at-another");
        }

        private static bool WeaponTouches(Projectile __instance) => NetManager.IsHost || _byItself || !ReferenceEquals(__instance, _weapon);

        private static void WeaponBursts(ChaosWeapon __instance)
        {
            if (ReferenceEquals(__instance, _weapon) && Released(__instance) && _burst == null)
            {
                _burst = __instance.transform.position;
                _weaponWay = WeaponFlies(__instance);
                _targetThen = ArchersAim() is Entity target ? target.transform.position : (Vector2?)null;
            }
        }

        // The line on which it flies is seen after the first step of its flight. At its end the host's word can have put the guest's onto the host's place: in co-op
        // weapon-slides-* passed without the repair (2027-01-02_00-26-08), as the host's weapon had met somebody.
        private static void WeaponHasSetOff(ChaosWeapon __instance)
        {
            if (_seenAsItSetsOff) WeaponBursts(__instance);
        }

        // Guest: the game looks only when this clock stands.
        private static void BombFindsNobody(MagmaBomb __instance)
        {
            if (NetManager.IsHost || !ReferenceEquals(__instance, _bomb)) return;
            Diagnostics.SyncRecorder.StepApart("the bomb finds nobody");
            BombLooksAgain(__instance).IsRunning = true;
        }

        // False: it is held.
        private static bool LetBombFly(MagmaBomb __instance)
        {
            if (NetManager.IsHost && !_holdBomb || !ReferenceEquals(__instance, _bomb) || !BombPrimed(__instance)) return true;
            _bombWas = __instance.transform.position;
            if (!_holdBomb) return true;
            if (_bombFreeAt == 0f) _bombFreeAt = Time.time + BombHeldSec;
            return Time.time >= _bombFreeAt;
        }

        private static void BombBursts(MagmaBomb __instance, bool __runOriginal)
        {
            if (!__runOriginal || !ReferenceEquals(__instance, _bomb) || _burst != null) return;
            _bombHunts = BombHunts(__instance) != null;
            _bombFormed = BombPrimed(__instance);
            _bombInTime = Time.time >= _bombFormsAt;
            _byWord = !NetManager.IsHost && HunterSync.BurstByWord;
            _burst = __instance.transform.position;
            _targetThen = ArchersAim() is Entity target ? target.transform.position : (Vector2?)null;
        }

        private static void DragonHunts(AquaDragon __instance, TargetInfo? __result)
        {
            if (__result != null && ReferenceEquals(__instance, _dragon) && _dragonHunts == "nobody")
            {
                _dragonAfterMs = Mathf.RoundToInt((Time.time - Mathf.Max(_dragonTold, _dragonSince)) * 1000f); // the word can be here before the dragon
                _dragonHunts = __result.entity == ArchersAim() ? "target" : __result.entity == Wizard(_caster) ? "its own wizard" : "another";
            }
        }

        private static void DragonIsTold(ShotTarget word)
        {
            if (word.Kind == ShotTarget.Dragon && _dragonTold <= 0f && _dragon != null) _dragonTold = Time.time;
        }

        // Before DragonFlights notes where it is.
        private static void DragonFlies(AquaDragon __instance)
        {
            if (!_wanders || !ReferenceEquals(__instance, _dragon)) return;
            var body = __instance.GetComponent<Rigidbody2D>();
            float age = Time.time - _dragonSince;
            if (age >= AsideAt && !_pushedAside)
            {
                _pushedAside = true;
                if (!NetManager.IsHost)
                {
                    Diagnostics.SyncRecorder.StepApart("the dragon is pushed aside");
                    body.position += Aside * Vector2.up;
                    DragonHeads(__instance) = -DragonHeads(__instance);
                }
            }
            if (age >= SeenAt && _dragonAt == null) _dragonAt = body.position;
            if (NetManager.IsHost || _asideAgain || !ChaosStopwatch.entries.TryGetValue(DragonLife(__instance), out var life) || life.endTime - StandingThings.Now() > LastSec) return;
            _asideAgain = true;
            Diagnostics.SyncRecorder.StepApart("the dragon is pushed aside at its end");
            body.position += Aside * Vector2.up;
        }

        // One screen's dragon is on the target at its end, the other's keeps away all the time.
        // After DragonFlights has moved it towards the host's.
        private static void DragonAtItsEnd(AquaDragon __instance)
        {
            var dragon = __instance;
            if (_dragonsEnd == "" || !ReferenceEquals(dragon, _dragon) || !ChaosStopwatch.entries.TryGetValue(DragonLife(dragon), out var life) || !(ArchersAim() is Entity target)) return;
            float now = StandingThings.Now();
            if (_dragonEnds == 0f)
            {
                life.endTime = now + ShortSec + (_dragonsEnd == PastEnd && NetManager.IsHost ? HostLongerSec : 0f);
                _dragonEnds = life.endTime;
            }
            float left = _dragonEnds - now - (_dragonsEnd == MidCry ? MidSec : 0f);
            bool there = _dragonsEnd == PastEnd ? !NetManager.IsHost && now >= _dragonEnds : NetManager.IsHost && left <= CriesSec && (_dragonsEnd == LastCry || left > 0f);
            Vector2 at = target.hurtBoxTransform != null ? target.hurtBoxTransform.position : target.transform.position;
            if (there && _dragonPut++ == 0)
            {
                Diagnostics.SyncRecorder.StepApart(_dragonsEnd == MidCry ? "the dragon is put on the target" : "the dragon is put on the target at its end");
                DragonTarget(dragon) = Entity.GetTargetInfoFromObject(target.gameObject, 0f);
                DragonStates(dragon).ChangeState("Attack", false); // else it hears of no touch
            }
            dragon.GetComponent<Rigidbody2D>().position = there ? at : at + OutOfReach * Vector2.up;
        }

        private static void DragonTouches(State<AquaDragon> __instance)
        {
            if (_dragonPut > 0 && ReferenceEquals(__instance.parent, _dragon)) _dragonTouched++;
        }

        private static string EndText() => $"{_dragonPut}:{_dragonTouched}:{DragonFlights.CriesTold - _criesBefore}";

        // After DragonFlights has put it where the host's burst. The game takes it away at the end of the frame.
        private static void DragonBursts(State<AquaDragon> __instance)
        {
            if (_wanders && _dragonBurst == null && __instance.parent != null && ReferenceEquals(__instance.parent, _dragon)) _dragonBurst = __instance.parent.transform.position;
        }

        private static void VineTakes(Transform? __1) => Takes(__1);
        private static void WaveTakes(Transform? __0) => Takes(__0);

        private static void Takes(Transform? target)
        {
            var id = target != null ? target.GetComponentInParent<EnemyNetId>() : null;
            if (_listens && id != null) _taken.Add(id.Id.ToString());
        }

        private static readonly AccessTools.FieldRef<BoulderShield, int> PuffsAfter = AccessTools.FieldRefAccess<BoulderShield, int>("audioStopwatchID");
        private static readonly List<float> _puffs = new List<float>(); // of the boulders of the present cast, as they were made: after how long
        private const float RingGoneSec = 5f; // it lies there for 4.25 s

        private static void BoulderBegins(BoulderShield __instance)
        {
            if (Wizard(_caster) is Player wizard && ReferenceEquals(__instance.parentEntity, wizard)) _puffs.Add(ChaosStopwatch.GetRemainingTime(PuffsAfter(__instance)));
        }

        private static string PuffsText() => _puffs.Count == 0 ? "none" : string.Join(",", _puffs.Select(Text).ToArray());

        private IEnumerator BoulderShields(int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 4f * way);
            Cast(Boulders, caster, way, Uncut, Boulders);
            Order(Boulders, caster.ToString(), Text(way.x), Text(way.y), "0", Boulders);
            yield return Wait(1f);
            string here = PuffsText();
            Order(Count, Boulders);
            yield return Within(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            Check($"{Boulders}-{NameOf(caster)}", _puffs.Count > 1 && here == there, $"puffs of dust after {here} s on the host, after {there} s on the guest");
            yield return Wait(RingGoneSec); // it would stop the shots of the next step
        }

        private static string Taken() => _taken.Count == 0 ? "none" : string.Join(",", _taken.ToArray());

        private static readonly string[] Casts =
        {
            Boulders, Orbs, Lancers, Stands, Mages, Vines, Waves, Dragon, Bomb, Fan, Aura, Storm, StormAgain, StormPaced, GapBeam, GapVacuum, GapChess, GapDrop, Archers, Weapon, Knights
        };

        private static string ArcanaOf(string kind) =>
            kind == Boulders ? "SummonBoulderShield" : kind == Orbs ? "UsePhantomSummoners" : kind == Lancers ? "UsePhantomLancers" : kind == Stands ? "UsePhantomArchers" : kind == Mages ? "PhantomMageDash" : kind == Vines ? "VinePullDash" : kind == Waves ? "SummonIceWave" : kind == Dragon ? "UseAquaDragon" : kind == Bomb ? "MagmaBombDash" : kind == Fan ? "UseThunderFan" : kind == Aura ? "UseElectricAura" : kind == Storm ? "SummonSwordStorm" : kind == StormAgain || kind == StormPaced ? "UseChaosSwordStorm" : kind == GapBeam ? "UseChaosBeam" : kind == GapVacuum ? "ShootVacuumShot" : kind == GapChess ? Player.UseChessPiece.staticID : kind == GapDrop ? "UseChaosDrop" : kind == Archers ? "UsePhantomArchers" : kind == Weapon ? "UseChaosWeapons" : "UsePhantomKnights";

        // As the arcana does it when it goes off; no meter and no loadout is needed.
        private static void Cast(string kind, int caster, Vector2 aim, int cutAt, string how)
        {
            _ball = null;
            _bolts = -1;
            _goneOut = _late = 0;
            _cutAt = cutAt;
            _bolt = null;
            _streamed = false;
            _streamAt = how == Streams ? Bolts - 1 : how == StreamsLate ? EndsEarly : 0;
            _flip = how == Knights || how == Quick;
            _quick = how == Quick;
            _anew = how == Anew;
            _endThem = how == Gone;
            _hide = how == Waits;
            _beside = how == Side;
            _lastRun = how == LastRun;
            _lastFrom.Clear();
            _lastWays.Clear();
            _turned.Clear();
            ForgetSides();
            _wall = how == Wall;
            _stutters = how == Stutter;
            _toldAt.Clear();
            _forgotten = 0;
            _struckAt.Clear();
            _longOnes.Clear();
            _wasLate = _lastLate = _longestSince = 0f;
            _overLimit = -9f;
            _limitSaid = "";
            _lateBefore.Clear();
            _stoodAt = -1;
            _lastOnes = 0;
            _dead = how == Dead || how == TargetFell;
            ForgetKnightNotes(how);
            if (_throws) _throwWay = aim;
            _bodyAt = null;
            _walled = 0;
            _seen = null;
            _sides.Clear();
            _alive.Clear();
            _hidden.Clear();
            _archersLate = how == LateArchers;
            _letsWordsGo = false;
            _wordsHeld = 0;
            _archersWords.Clear();
            _archersWay.Clear();
            _archersFrom = kind != Archers ? 0f : NetManager.IsHost == (how == Nearer) ? FarUnits : NearUnits;
            _put.Clear();
            _acted.Clear();
            // Those of the cast before can still be here (2026-12-28_07-38-37_L1: up to three were counted too). Neither moved nor counted.
            foreach (var former in SceneThings.All<PhantomArcher>())
            {
                _put.Add(former);
                _acted.Add(former);
            }
            _archersDid.Clear();
            _weapon = null;
            _burst = _targetThen = null;
            _phantoms = kind == Orbs || kind == Mages;
            _alone = how == OrbsAlone;
            _nobody = how == OrbsNobody;
            _lancers = kind == Lancers;
            _stopped = how == LancersStopped;
            _stoppedBy = 0f;
            _stands = kind == Stands;
            _picks.Clear();
            _ended.Clear();
            _made.Clear();
            _putAside.Clear();
            _bomb = null;
            _holdBomb = how == (NetManager.IsHost ? HostHeld : Held);
            _bombFreeAt = 0f;
            _bombHunts = false;
            _dragon = null;
            _dragonHunts = "nobody";
            _dragonTold = 0f;
            HunterSync.HasJustLooked = !NetManager.IsHost && how == Dragon;
            _wanders = how == Wanders;
            _pushedAside = false;
            _dragonAt = null;
            _dragonBurst = null;
            _asideAgain = false;
            _dragonsEnd = how == PastEnd || how == LastCry || how == MidCry ? how : "";
            _dragonEnds = 0f;
            _dragonPut = _dragonTouched = 0;
            _criesBefore = DragonFlights.CriesTold;
            _aura = null;
            _auraSaw = false;
            _struck = 0;
            _caster = caster;
            _strikes.Clear();
            _gathered.Clear();
            _outs.Clear();
            if (!Wizard(caster).skillsDict.TryGetValue(ArcanaOf(kind), out var arcana)) throw new InvalidOperationException($"{kind}: no wizard of the game has the arcana {ArcanaOf(kind)}");
            bool before = arcana.isUltimate;
            arcana.isUltimate = how == Far || kind == Fan || kind == Waves || kind == StormAgain || kind == StormPaced || IsGap(kind) && kind != GapChess;
            _taken.Clear();
            _puffs.Clear();
            _listens = kind == Vines || kind == Waves;
            bool turned = _listens && !NetManager.IsHost;
            if (turned) GameController.enemies.Reverse();
            AccessTools.Field(typeof(Player.SkillState), "inputVector").SetValue(arcana, aim);
            // A shot is known by its dice. The guest's weapon had those of the host's, which was over: the host's word was taken for that one
            // (2026-12-28_08-32-35_L1, 08-34-58_L1). In a real cast slot and press are among them.
            AttackDice.Give(arcana, DiceOfTheTest + (kind == Weapon ? caster : IsGap(kind) ? cutAt : how == StormSecond ? 1 : 0));
            try
            {
                if (kind == Aura)
                {
                    _aura = (Player.UseElectricAura)arcana;
                    AuraWay(_aura) = Vector2.zero;
                    var wizard = Wizard(caster);
                    Vector2 from = wizard.transform.position;
                    _auraSaw = Entity.GetClosestTarget(GameController.enemies, from, AuraLooksFor, false, wizard.playerSummonsList, wizard.gameObject, false, 0) != null; // as the game asks
                    if (!NetManager.IsHost) LastBlow(_aura, (Player.MeleeAttackState)wizard.GetBasicSkill());
                    else if (how != AuraAlone) AccessTools.DeclaredMethod(arcana.GetType(), "CreateGroundShock").Invoke(arcana, new object[] { from, from + AuraReach * aim });
                }
                else if (kind == Storm)
                {
                    var others = SceneThings.All<SwordStorm>().ToList(); // one of the step before can still fly on the guest
                    AccessTools.DeclaredMethod(arcana.GetType(), "SummonSwords").Invoke(arcana, new object[] { (Vector2)Wizard(caster).transform.position, 1 });
                    // Only a sword of the enhanced arcana is let go at its end. The arcana asks its upgrade for that, not isUltimate.
                    IsEnhanced((SwordStorm)AccessTools.Field(arcana.GetType(), "currentSS").GetValue(arcana)) = how != StormStone;
                    _swords.Clear();
                    _swords.AddRange(SceneThings.All<SwordStorm>().Where(sword => !others.Contains(sword)));
                    _swordsSeen = _swords.Count;
                }
                else if (kind == StormAgain || kind == StormPaced) Rain((Player.UseChaosSwordStorm)arcana);
                else if (IsGap(kind)) RowOf(kind, arcana, Wizard(caster).transform.position, aim);
                else if (kind == Vines || kind == Mages || kind == Boulders)
                {
                    // Over at once: only whom it takes is asked for, and the dash would move the wizard.
                    arcana.OnEnter();
                    arcana.OnExit();
                    Wizard(caster).fsm.ChangeState("Idle", true);
                }
                else if (kind == Bomb)
                {
                    // Its arcana makes it as the dash begins, and the dash would move the wizard.
                    var wizard = Wizard(caster);
                    var made = UnityEngine.Object.Instantiate(MagmaBomb.Prefab, wizard.transform.position + (GameController.pvpOn ? BombAhead : 0f) * (Vector3)aim, Quaternion.identity);
                    _bomb = made.GetComponent<MagmaBomb>();
                    _bomb.Initialize(wizard.skillCategory, arcana.skillID, false);
                    BlastRadius(_bomb) = BombRadius;
                    if (how == BombUnformed && !NetManager.IsHost) FormSec(_bomb) += FormsLaterSec;
                    _bombFormsAt = Time.time + FormSec(_bomb);
                    _bombFrom = _bombWas = made.transform.position;
                    HunterSync.Follow(_bomb, caster, 0);
                }
                else if (kind == Dragon)
                {
                    var dragons = (Player.UseAquaDragon)arcana;
                    DragonFrom(dragons) = Wizard(caster).transform.position;
                    AccessTools.DeclaredMethod(arcana.GetType(), "CreateAquaDragon").Invoke(arcana, new object[] { aim, false });
                    _dragon = NewDragon(dragons);
                    _dragonSince = Time.time;
                    if (!NetManager.IsHost || _wanders || _dragonsEnd != "") DragonSees(_dragon) = SeesNobody;
                }
                else if (kind == Weapon)
                {
                    Vector2 from = Wizard(caster).transform.position;
                    _weapon = (ChaosWeapon)AccessTools.DeclaredMethod(arcana.GetType(), "CreateChaosWeapon").Invoke(arcana, new object[] { from + aim, 0 });
                    // The arcana gives it as long as it has itself, and that is 0 until it is really cast: it burst as it appeared, on both screens.
                    _byItself = how == WeaponOver || how == WeaponBeside || how == WeaponSlides;
                    _seenAsItSetsOff = how == WeaponBeside || how == WeaponSlides;
                    _weapon.flyTime = how == WeaponOver ? WeaponOverSec : WeaponLives;
                    if (how == WeaponBeside) _weapon.FireWeapon(from + (NetManager.IsHost ? Vector2.zero : BesideBy * new Vector2(-aim.y, aim.x)), aim);
                    else if (how == WeaponSlides)
                    {
                        if (!NetManager.IsHost)
                        {
                            Diagnostics.SyncRecorder.StepApart("a chaos weapon had hovered to the side on this screen");
                            _weapon.rigidbody2D.velocity = BesideBy / Time.fixedDeltaTime * new Vector2(-aim.y, aim.x);
                        }
                        _weapon.FireWeapon(from, aim);
                    }
                    else if (_byItself) _weapon.UpdateOffset(NetManager.IsHost ? aim : -aim); // as in each frame, by where its wizard goes
                    else _weapon.FireWeapon(from, aim);
                }
                else AccessTools.DeclaredMethod(arcana.GetType(), "ExecuteSkill").Invoke(arcana, null);
            }
            finally
            {
                arcana.isUltimate = before;
                _listens = false;
                if (turned) GameController.enemies.Reverse();
            }
            if (kind == Fan) _ball = (ThunderFanBall)AccessTools.Field(typeof(Player.UseThunderFan), "currentTB").GetValue(arcana);
        }

        private static string Text(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        private static string GatheredText() => string.Join("/", _gathered.Values.Select(Text).ToArray());
        private static string SidesText() => string.Join("/", _sides.OrderBy(s => s.Key).Select(s => $"{s.Key}={s.Value}").ToArray());
        private static string LastWaysText() => string.Join("/", _lastWays.OrderBy(s => s.Key).Select(s => $"{s.Key}={Text(s.Value.x)}={Text(s.Value.y)}").ToArray());
        private static Dictionary<string, Vector2> LastWaysOf(string text) =>
            text.Split('/').Select(s => s.Split('=')).Where(p => p.Length == 3).ToDictionary(p => p[0], p => new Vector2(Number(p[1]), Number(p[2])));
        private static string AliveText() => string.Join("+", _alive.Select(s => $"{s.Key}={s.Value}").ToArray());

        // Two strikes at the same living enemy are compared as seen from it, as in the other steps: a blow of another knight pushed it 2 units while the guest's was on its
        // way, 0.45 s behind (2026-12-28_23-33-57, "41 by 1.88"). At the body, or at two different ones, the place in the room counts.
        private static float ApartAt(int key, Vector2 here, Vector2 there, string alive, string aliveThere)
        {
            string[]? Of(string text) => text.Split('+').Select(s => s.Split('=')).Where(p => p.Length == 2 && p[0] == key.ToString()).Select(p => p[1].Split('/')).FirstOrDefault();
            string[]? ours = Of(alive), theirs = Of(aliveThere);
            if (ours == null || theirs == null || ours[0] != theirs[0]) return Vector2.Distance(here, there);
            return Vector2.Distance(here - new Vector2(Number(ours[1]), Number(ours[2])), there - new Vector2(Number(theirs[1]), Number(theirs[2])));
        }

        private static string BodyText() => _bodyAt is Vector2 at ? $"body={Text(at.x)}/{Text(at.y)}" : "body=?";
        private static string StrikesText() => string.Join(";", _strikes.OrderBy(s => s.Key)
            .Select(s => $"{s.Key}:{Text(s.Value.x)}:{Text(s.Value.y)}").ToArray()) + $";gathered:{GatheredText()};fled:{(_asItIsHit ? _putAsHit : KnightRuns.Fled.Count(key => key % 10 == Strikes))};glides={GlidesText()};hidden:{_hidden.Count};walled:{_walled};sides:{SidesText()};{BodyText()};turned:{_turned.Count};before:{_beforeKnights};ways:{LastWaysText()};alive={AliveText()};{FellText()};outs:{OutsText()};late:{Text(_wasLate)}:{Text(_lastLate)}:{_lastOnes}:{Text(_longestSince)}:{Text(_overLimit)}:{_forgotten}:{_limitSaid.Replace(':', ',').Replace(' ', '_')};{_struck}";

        // -- Host --------------------------------------------------------------------------------

        // The target stands there before the step begins; in the arena there is none.
        private static IEnumerator With(Enemy? enemy, Vector2 at, Func<IEnumerator> step)
        {
            if (enemy != null) PutBack(enemy, at);
            yield return step();
        }

        private IEnumerator UntilTested(string name, Enemy? enemy, Vector2 at, Func<Attempt, IEnumerator> step) =>
            UntilMet(name, attempt => With(enemy, at, () => step(attempt)), most: MostTries);

        private IEnumerator KnightsOfTheDead(string how, Enemy enemy, int caster, Vector2 middle, Vector2 way)
        {
            var dies = Enemy.Spawn("Knight", middle + 1.5f * way, Level.levelContainer, false, true, false, true, false);
            dies.health.deathProof.AddMod(_survive);
            dies.fall.ignoreFall.AddMod(_noFall);
            PutBack(enemy, middle + 4.5f * way);
            yield return Wait(0.5f);
            HarmlessEnemy.Make(dies);
            yield return Until("another-has-a-number", 5f, () => dies.GetComponent<EnemyNetId>() != null);
            _dies = dies;
            if (how == TargetFell) _bothStand = new[] { new KeyValuePair<Enemy, Vector2>(dies, middle + 1.5f * way), new KeyValuePair<Enemy, Vector2>(enemy, middle + 4.5f * way) };
            yield return PhantomKnights(Attempt.Single, how, caster, middle, way);
        }

        // knights-fell: a knight goes for whoever is nearest, and a harmless enemy walks and is pushed all the same. The last one found the enemy that does not fall (2026-12-31_02-57-48_L6): its word waited
        // for nothing, and its last strike came 3 s later and was counted in the next step. So both stand where they were put until the last knight has struck.
        private static KeyValuePair<Enemy, Vector2>[] _bothStand = new KeyValuePair<Enemy, Vector2>[0];
        private static Dictionary<Rigidbody2D, RigidbodyConstraints2D>? _bothHeld;

        private static void HoldsBoth()
        {
            foreach (var one in _bothStand) PutBack(one.Key, one.Value);
            if (_bothStand.Length > 0) _bothHeld = EnemiesHeld();
        }

        private static void LetsBothGo()
        {
            if (_bothHeld != null)
                foreach (var one in _bothHeld)
                    if (one.Key != null) one.Key.constraints = one.Value;
            _bothHeld = null;
            _bothStand = new KeyValuePair<Enemy, Vector2>[0];
        }

        public override Func<IEnumerable<string>> StepNames => () => new[] { 0, Guest }.SelectMany(caster =>
            new[] { "fan-surplus", "fan-missing", "fan-late", Streams, StreamsLate, Knights, Quick, Ahead, Anew, Gone, Waits, Side, Thrown, LastRun, CutRun, EarlyWords, Wall, Stutter, Glide, Far, Nearer, Shoot, Weapon, Ring, RingPushed, Bomb, Dragon, Orbs, OrbsAlone, OrbsNobody, Mages, Lancers, LancersStopped, Stands, Boulders, Storm, StormStone, StormAgain, Stutters, HostStands, GuestStands, GapBeam, GapVacuum, GapChess, GapDrop, Aura, AuraAlone }
                .Concat(new[] { LateArchers })
                .Concat(Versus ? new[] { JustHit } : new string[0])
                .Concat(new[] { PastEnd, LastCry, MidCry })
                .Concat(new[] { BombEarly, BombUnformed, Versus ? BombLate : Dead }).Concat(Versus ? new string[0] : new[] { TargetFell }).Concat(caster == 0 && !Versus ? new[] { Vines } : new string[0])
                .Select(how => $"{how}-{NameOf(caster)}")
                .Concat(new[] { $"{WeaponOver}-{NameOf(caster)}", $"{WeaponBeside}-{NameOf(caster)}" })
                .Concat(new[] { $"{WeaponSlides}-{NameOf(caster)}" })).Concat(new[] { FireBoomerangs });

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            else yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            // Before the first step: a name that no arcana has ended the whole test at its step (2026-12-30_09-48-42: the chess pieces are called StalwartDefenders).
            var unknown = Casts.Where(kind => !Wizard(0).skillsDict.ContainsKey(ArcanaOf(kind))).Select(kind => $"{kind}: {ArcanaOf(kind)}").ToArray();
            if (unknown.Length > 0) Test.Fail("arcana-exist", "no wizard of the game has " + string.Join(", ", unknown));
            Order(Open);
            yield return Until("nobody-calls-the-boss", LimitSec, () => GuestSays() == Ready);
            Vector2 from = LongestWay(Wizard(0).transform.position, out Vector2 way, out float length);
            Test.Note("way", $"{length:0.0} units from {from} towards {way}");
            foreach (int caster in new[] { 0, Guest })
            {
                yield return Only("fan-surplus" + "-" + NameOf(caster), () => ThunderFan("fan-surplus", caster, from, way, Uncut));
                yield return Only("fan-missing" + "-" + NameOf(caster), () => ThunderFan("fan-missing", caster, from, way, Bolts - 1));
                yield return Only("fan-late" + "-" + NameOf(caster), () => ThunderFan("fan-late", caster, from, way, EndsEarly));
                yield return Only(Streams + "-" + NameOf(caster), () => ThunderFan(Streams, caster, from, way, Bolts));
                yield return Only(StreamsLate + "-" + NameOf(caster), () => ThunderFan(StreamsLate, caster, from, way, EndsEarly));
            }
            Vector2 middle = from + 0.5f * length * way;
            Enemy? enemy = null;
            if (!Versus)
            {
                enemy = Enemy.Spawn("Knight", middle + 1.5f * way, Level.levelContainer, false, true, false, true, false);
                enemy.health.deathProof.AddMod(_survive);
                yield return Wait(0.5f); // Enemy.Start sets the health
                // It is thrown about by forty blows and more, and a fall kills it all the same (2026-12-27_21-58-21_L1: four strikes too few).
                enemy.fall.ignoreFall.AddMod(_noFall);
                HarmlessEnemy.Make(enemy);
                yield return Until("enemy-has-a-number", 5f, () => enemy.GetComponent<EnemyNetId>() != null);
            }
            foreach (int caster in new[] { 0, Guest })
                foreach (string how in new[] { Knights, Quick, Ahead, Anew, Gone, Waits, Side, Thrown, LastRun, CutRun, EarlyWords, Wall, Stutter, Glide, Far })
                {
                    yield return Only($"{how}-{NameOf(caster)}", () => UntilTested($"{how}-{NameOf(caster)}", enemy, middle + 1.5f * way, attempt => PhantomKnights(attempt, how, caster, middle, way)));
                }
            if (Versus)
                foreach (int caster in new[] { 0, Guest })
                    yield return Only($"{JustHit}-{NameOf(caster)}", () => UntilTested($"{JustHit}-{NameOf(caster)}", enemy, middle + 1.5f * way, attempt => PhantomKnights(attempt, JustHit, caster, middle, way)));
            if (enemy != null)
                foreach (int caster in new[] { 0, Guest })
                {
                    yield return Only($"{Dead}-{NameOf(caster)}", () => KnightsOfTheDead(Dead, enemy, caster, middle, way));
                    yield return Only($"{TargetFell}-{NameOf(caster)}", () => KnightsOfTheDead(TargetFell, enemy, caster, middle, way));
                }
            foreach (int caster in new[] { 0, Guest })
            {
                string of = "-" + NameOf(caster);
                foreach (string how in new[] { Nearer, Shoot, LateArchers })
                    yield return Only(how + of, () => With(enemy, middle + 1.5f * way, () => PhantomArchers(how, caster, middle, way)));
                yield return Only(Weapon + of, () => UntilTested(Weapon + of, enemy, middle + 0.5f * WeaponsWay * way, attempt => ChaosWeapons(attempt, caster, middle, way)));
                yield return Only(WeaponOver + of, () => With(enemy, middle - 5f * way, () => WeaponsTimeIsUp(caster, middle, way)));
                yield return Only(WeaponBeside + of, () => With(enemy, middle - 5f * way, () => WeaponBesideTheHosts(WeaponBeside, caster, middle, way)));
                yield return Only(WeaponSlides + of, () => With(enemy, middle - 5f * way, () => WeaponBesideTheHosts(WeaponSlides, caster, middle, way)));
                yield return Only(Ring + of, () => Rings(Ring, caster, middle, way));
                yield return Only(RingPushed + of, () => Rings(RingPushed, caster, middle, way));
                yield return Only(Bomb + of, () => With(enemy, middle + 0.5f * BombAway * way, () => MagmaBombs(caster, middle, way, false, enemy)));
                yield return Only(BombEarly + of, () => With(enemy, middle + 0.5f * BombAway * way, () => MagmaBombs(caster, middle, way, false, enemy, true)));
                yield return Only(BombUnformed + of, () => With(enemy, middle + 0.5f * BombAway * way, () => MagmaBombs(caster, middle, way, false, enemy, unformed: true)));
                if (Versus) // in co-op the target is near enough at once
                    yield return Only(BombLate + of, () => With(enemy, middle + 0.5f * BombAway * way, () => MagmaBombs(caster, middle, way, true, enemy)));
                yield return Only(Dragon + of, () => With(enemy, middle + 0.5f * BombAway * way, () => AquaDragons(caster, middle, way)));
                foreach (string how in new[] { PastEnd, LastCry, MidCry })
                    yield return Only(how + of, () => With(enemy, middle + 0.5f * BombAway * way, () => DragonsEnd(how, caster, middle, way)));
                yield return Only(Orbs + of, () => With(enemy, middle + 1.5f * way, () => Phantoms(Orbs, Orbs, OrbCount, OrbsSec, caster, middle, way)));
                yield return Only(OrbsAlone + of, () => With(enemy, middle + 1.5f * way, () => Phantoms(Orbs, OrbsAlone, OrbCount, OrbsSec, caster, middle, way)));
                yield return Only(OrbsNobody + of, () => With(enemy, middle + 1.5f * way, () => Phantoms(Orbs, OrbsNobody, OrbCount, OrbsSec, caster, middle, way)));
                yield return Only(Mages + of, () => With(enemy, middle + 1.5f * way, () => Phantoms(Mages, Mages, MageCount, MagesSec, caster, middle, way)));
                foreach (string kind in new[] { Lancers, Stands })
                    yield return Only(kind + of, () => With(enemy, middle + 1.5f * way,
                        () => Phantoms(kind, kind, kind == Lancers ? LancerCount : ArcherCount, kind == Lancers ? LancersSec : StandSec, caster, middle, way)));
                yield return Only(LancersStopped + of, () => With(enemy, middle + 1.5f * way, () => Phantoms(Lancers, LancersStopped, LancerCount, LancersSec, caster, middle, way)));
                yield return Only(Boulders + of, () => BoulderShields(caster, middle, way));
                yield return Only(Storm + of, () => SwordStorms(caster, middle, way));
                yield return Only(StormStone + of, () => SwordAtAStone(caster, middle, way));
                yield return Only(StormAgain + of, () => With(enemy, middle + 1.5f * way, () => StormsAgain(caster, middle, way)));
                foreach (string how in new[] { Stutters, HostStands, GuestStands })
                    yield return Only(how + of, () => With(enemy, middle + 1.5f * way, () => StormInStep(how, caster, middle, way)));
                foreach (string kind in new[] { GapBeam, GapVacuum, GapChess, GapDrop })
                    yield return Only(kind + of, () => With(enemy, middle + 1.5f * way, () => PlacesAtAWall(kind, caster, middle, way)));
                foreach (string how in new[] { Aura, AuraAlone })
                    yield return Only(how + of, () => With(enemy, middle + 1.5f * way, () => ElectricAuras(how, caster, middle, way)));
            }
            yield return Only(FireBoomerangs, () => With(enemy, middle - 5f * way, () => FireArcher(middle, way)));
            if (enemy != null) yield return Only(Vines + "-" + NameOf(0), () => Orders(enemy, middle, way)); // all four of them
            if (enemy != null) Test.Note("knights' target", enemy.health.CurrentHealthValue + " health left");
        }

        private IEnumerator Orders(Enemy first, Vector2 middle, Vector2 way)
        {
            var all = new List<Enemy> { first };
            while (all.Count < TakenOnes)
            {
                var more = Enemy.Spawn("Knight", middle + (1.5f + 0.7f * all.Count) * way, Level.levelContainer, false, true, false, true, false);
                more.health.deathProof.AddMod(_survive);
                more.fall.ignoreFall.AddMod(_noFall);
                HarmlessEnemy.Make(more);
                all.Add(more);
            }
            yield return Until("enemies-have-numbers", 5f, () => all.All(e => e.GetComponent<EnemyNetId>() != null));
            yield return Wait(1f); // Enemy.Start, and the guest has them too
            foreach (int caster in new[] { 0, Guest })
                foreach (string kind in new[] { Vines, Waves })
                {
                    yield return Places(caster, middle, middle - 2f * way);
                    for (int i = 0; i < all.Count; i++) PutBack(all[i], middle + (1.2f + 0.7f * i) * way);
                    yield return Wait(0.3f); // the guest has their places
                    Cast(kind, caster, way, Uncut, kind);
                    string here = Taken();
                    Order(kind, caster.ToString(), Text(way.x), Text(way.y), "0", kind);
                    yield return Wait(0.3f);
                    Order(Count, kind);
                    yield return Within(LimitSec, () => GuestSays() != "");
                    string there = GuestSays();
                    bool tested = _taken.Count == TakenOnes && there.Split(',').Length == TakenOnes;
                    Check($"{kind}-{NameOf(caster)}", tested && here == there, $"{here} on the host, {there} on the guest" + (tested ? "" : $"; nothing was tested, {TakenOnes} were to be in reach of both"));
                    if (kind == Waves) yield return Wait(WavesGoneSec);
                }
        }

        private static void PutBack(Enemy enemy, Vector2 at) => EnemyPlaces.Put(enemy, at);

        // Both screens show the wizards at these places.
        private IEnumerator Places(int caster, Vector2 its, Vector2 others)
        {
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest))); // a push would carry them on
            Vector2 host = caster == 0 ? its : others, guest = caster == 0 ? others : its;
            // A harmless enemy walks all the same: it ran into the host's wizard as that was put down, and pushed it to the wall before the guest had answered (2026-12-30_19-54-52, 230.7 s).
            var held = EnemiesHeld();
            for (int tries = Mathf.CeilToInt(LimitSec / ArmsSec); tries > 0; tries--)
            {
                HostPlaces.Put(Wizard(0), host);
                HostPlaces.Put(Wizard(Guest), guest);
                Order(Arm, Text(host.x), Text(host.y), Text(guest.x), Text(guest.y));
                yield return Within(ArmsSec, () => GuestSays() == Ready && Stand(host, guest), orNot: "they are put down again, and guest-is-armed judges the last try");
                if (GuestSays() == Ready && Stand(host, guest)) break;
                Test.Note("not-armed", $"the guest says '{GuestSays()}'; {WhereIs(0, host)}; {WhereIs(Guest, guest)}; put down again");
            }
            foreach (var one in held)
                if (one.Key != null) one.Key.constraints = one.Value;
            yield return Until("guest-is-armed", ArmsSec, () => GuestSays() == Ready && Stand(host, guest));
        }

        private static Dictionary<Rigidbody2D, RigidbodyConstraints2D> EnemiesHeld()
        {
            var held = new Dictionary<Rigidbody2D, RigidbodyConstraints2D>();
            foreach (var enemy in SceneThings.All<Enemy>())
            {
                if (!(enemy.GetComponent<Rigidbody2D>() is Rigidbody2D body) || body == null) continue;
                held[body] = body.constraints;
                body.constraints = RigidbodyConstraints2D.FreezeAll;
            }
            return held;
        }

        private static string WhereIs(int slot, Vector2 place) => $"wizard {slot} is {Vector2.Distance(Wizard(slot).transform.position, place):0.00} from its place, "
            + (IsFree(Wizard(slot)) ? "free" : "not free: " + Wizard(slot).fsm.currentStateName);

        private static bool Stand(Vector2 host, Vector2 guest) => IsFree(Wizard(0)) && IsFree(Wizard(Guest))
            && Vector2.Distance(Wizard(0).transform.position, host) < NearEnough && Vector2.Distance(Wizard(Guest).transform.position, guest) < NearEnough;

        private IEnumerator ThunderFan(string name, int caster, Vector2 from, Vector2 way, int guestsCut)
        {
            yield return Places(caster, from, from - way);
            Order(Fan, caster.ToString(), Text(way.x), Text(way.y), guestsCut.ToString(), name);
            Cast(Fan, caster, way, Bolts, name);
            yield return Wait(FlightSec);
            int here = _bolts;
            bool streams = _streamAt > 0, streamed = _streamed;
            Order(Count, Fan);
            yield return Within(LimitSec, () => GuestSays() != "");
            var said = GuestSays().Split(',').Select(n => int.TryParse(n, out int value) ? value : -1).ToArray();
            // Without a difference the case would show nothing: a surplus must have gone out, or bolts must have come after the ball was over.
            bool good = here == Bolts && said.Length == 4 && said[0] - said[1] + said[2] == here
                && (guestsCut != Uncut || said[1] > 0) && (guestsCut != EndsEarly || said[2] > 0);
            string sent = !streams ? "" : !streamed ? "; no lightning on the host" : said.Length == 4 && said[3] == 1 ? "" : "; no lightning on the guest";
            Check($"{name}-{NameOf(caster)}", good && sent == "", $"{here} bolts on the host; guest {GuestSays()} (shot, gone out, shot late, lightning){sent}");
        }

        // A guest's knight waits for the side for 0.25 s and a round trip (AwaitWord). KnightsAheadSec is a player whose game stuttered for that long at the press, and in every run
        // more than the 0.15 s of before. If a picture of the host's stands on top of it, the word is too late here as well: only such a run is done again.
        private const float LongFrame = 0.045f;
        private const int MostTries = 3;

        private static Enemy? _dies;

        // Only the host knows this blow.
        private static void EndsItsLife(Vector2 way)
        {
            if (_dies == null) return;
            _dies.health.deathProof.RemoveMod(_survive);
            _dies.health.TakeDamage(new AttackInfo { skillID = "ShotsApartTest", damage = 99999, canHitStun = true, knockbackVector = BodysSpeed * new Vector2(-way.y, way.x) });
            _dies = null;
        }

        private IEnumerator PhantomKnights(Attempt attempt, string how, int caster, Vector2 middle, Vector2 way, bool again = false)
        {
            // In the arena the other wizard is the target. In a boss room he stands far enough behind the caster.
            yield return Places(caster, middle - 1.5f * way, Versus ? middle + 1.5f * way : middle - 3f * way);
            Order(Knights, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            float ordered = Time.unscaledTime;
            if (how == EarlyWords && !again)
            {
                // The number of a cast comes again: here each has the same. So these are gone, and not forgotten, as the words about the next come.
                Cast(Knights, caster, way, Uncut, how);
                yield return Within(StrikesSec, () => _strikes.Count == KnightCount * Strikes);
                yield return Wait(1f);
                yield return PhantomKnights(attempt, how, caster, middle, way, true);
                yield break;
            }
            if (how == Thrown || how == JustHit) Throws(caster, way);
            if (how == Quick || how == Ahead || how == Side || how == Thrown || how == JustHit) yield return Wait(how == Thrown || how == JustHit ? ThrownAheadSec : KnightsAheadSec);
            float behind = Time.unscaledTime - ordered, longest = 0f, untilAllStruck = 0f; // the second: until each of the host's has struck once
            HoldsBoth();
            // The host's own knights stand where they stand: only the guest's are put on the other side.
            Cast(Knights, caster, way, Uncut, how);
            _flip = false;
            int wanted = how == Far ? StrikesOfSignature : KnightCount * (how == Gone ? StrikesUntilGone : Strikes);
            bool allStruck = false;
            yield return Within(StrikesSec, () =>
            {
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                if ((how == Thrown || how == JustHit) && !allStruck) // also the picture that ended with the last of these strikes
                {
                    untilAllStruck = longest;
                    allStruck = AllStruckOnce();
                }
                if (how == TargetFell && _firstTarget != 0) LetsBothGo();
                if (how == Dead && _strikes.Count >= KnightCount || how == TargetFell && _firstTarget != 0) EndsItsLife(way);
                return _strikes.Count == wanted;
            });
            LetsBothGo();
            if (how == Gone) yield return Wait(GoneSec); // the guest's would strike on for so long
            yield return Wait(1f);
            var here = new Dictionary<int, Vector2>(_strikes);
            int struck = _struck;
            string gathered = GatheredText();
            Order(Count, Knights);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(';');
            string gatheredThere = said.Where(s => s.StartsWith("gathered:", StringComparison.Ordinal)).Select(s => s.Substring(9)).FirstOrDefault() ?? "";
            int struckThere = int.TryParse(said[said.Length - 1], out int count) ? count : -1;
            var there = said.Select(s => s.Split(':')).Where(p => p.Length == 3)
                .ToDictionary(p => int.Parse(p[0]), p => new Vector2(Number(p[1]), Number(p[2])));
            string alive = AliveText(), aliveThere = said.Where(s => s.StartsWith("alive=", StringComparison.Ordinal)).Select(s => s.Substring(6)).FirstOrDefault() ?? "";
            var apart = here.Where(s => there.ContainsKey(s.Key)).Select(s => new { s.Key, Far = ApartAt(s.Key, s.Value, there[s.Key], alive, aliveThere) })
                .OrderByDescending(s => s.Far).ToList();
            if (how == Side)
            {
                string sides = SidesText(), sidesThere = said.Where(s => s.StartsWith("sides:", StringComparison.Ordinal)).Select(s => s.Substring(6)).FirstOrDefault() ?? "";
                var ours = SidesOf(sides);
                var theirs = SidesOf(sidesThere);
                int same = ours.Count(s => theirs.TryGetValue(s.Key, out string side) && side[0] == s.Value[0]);
                // To another side by themselves: else the case would show nothing.
                int other = ours.Count(s => theirs.TryGetValue(s.Key, out string side) && side[1] != s.Value[1]);
                bool all = ours.Count == wanted && theirs.Count == wanted && same == wanted && other >= wanted / 2;
                // A guest's that was ahead by more than it waits strikes without the word. That is no strike against the word, so only such ones are done again
                // (versus 2026-12-28_23-23-26: one struck 15 ms after the host's, and no frame had been long).
                bool unheard = ours.All(s => !theirs.TryGetValue(s.Key, out string side) || side[0] == s.Value[0] || side.EndsWith("?", StringComparison.Ordinal));
                bool swallowed = !all && (unheard && same < wanted && theirs.Count == wanted || behind > KnightsAheadSec + LongFrame || longest > LongFrame);
                if (swallowed && attempt.Again($"{same} of {wanted}, but the guest's struck before the word, or the host's picture stood: it cast {Text(behind)} s after the order, longest frame {Text(longest)} s; sides {sides} on the host, {sidesThere} on the guest")) yield break;
                Check($"{how}-{NameOf(caster)}", all,
                    $"{same} of {wanted} strikes to the host's side, {other} would have gone to another by themselves; knight and strikes left = side and own choice: {sides} on the host, {sidesThere} on the guest");
                yield break;
            }
            if (how == Thrown || how == JustHit)
            {
                JudgesThrown($"{how}-{NameOf(caster)}", attempt, said, here, there, way, untilAllStruck);
                yield break;
            }
            if (how == CutRun)
            {
                JudgesCut($"{how}-{NameOf(caster)}", said);
                yield break;
            }
            if (how == LastRun)
            {
                string ways = LastWaysText(), waysThere = said.Where(s => s.StartsWith("ways:", StringComparison.Ordinal)).Select(s => s.Substring(5)).FirstOrDefault() ?? "";
                string turned = said.FirstOrDefault(s => s.StartsWith("turned:", StringComparison.Ordinal)) ?? "turned:?";
                var ours = LastWaysOf(ways);
                var theirs = LastWaysOf(waysThere);
                int alike = ours.Count(s => theirs.TryGetValue(s.Key, out Vector2 other) && s.Value.magnitude > LeastRun && other.magnitude > LeastRun && Vector2.Angle(s.Value, other) <= WayDegrees);
                Check($"{how}-{NameOf(caster)}", turned == "turned:" + KnightCount && ours.Count == KnightCount && theirs.Count == KnightCount && alike == KnightCount,
                    $"{alike} of {KnightCount} knights ran on the same way after their last strike, {turned.Substring(7)} of the guest's had been put round their target; knight = how far: {ways} on the host, {waysThere} on the guest");
                yield break;
            }
            if (how == Wall)
            {
                string walled = said.FirstOrDefault(s => s.StartsWith("walled:", StringComparison.Ordinal)) ?? "walled:?";
                Check($"{how}-{NameOf(caster)}", walled == "walled:" + KnightCount && struck == wanted && struckThere == wanted,
                    $"{struck} strikes on the host, {struckThere} on the guest; its knights before a wall: {walled.Substring(7)} of {KnightCount}");
                yield break;
            }
            if (how == EarlyWords)
            {
                string known = said.Where(s => s.StartsWith("sides:", StringComparison.Ordinal)).Select(s => s.Substring(6)).FirstOrDefault() ?? "";
                var first = SidesOf(known).Where(s => int.Parse(s.Key) % 10 == Strikes).ToList();
                bool tested = said.Any(s => s.StartsWith("before:", StringComparison.Ordinal) && s != "before:0");
                int blind = first.Count(s => s.Value.EndsWith("?", StringComparison.Ordinal));
                Check($"{how}-{NameOf(caster)}", tested && first.Count == KnightCount && blind == 0 && struck == wanted && struckThere == wanted,
                    (tested ? "" : "nothing was tested: no word was here before the knights; ") + $"{blind} of the guest's {first.Count} first strikes knew nothing of the host's word, which was here before the knight; {struck} strikes on the host, {struckThere} on the guest; knight and strikes left = side and own choice: {known} on the guest");
                yield break;
            }
            if (how == Glide || how == Far)
            {
                JudgesGlides($"{how}-{NameOf(caster)}", attempt, said);
                yield break;
            }
            if (how == Dead || how == Stutter) SaysKnightNotes($"{how}-{NameOf(caster)}");
            if (how == TargetFell)
            {
                if (!JudgesFell($"{how}-{NameOf(caster)}", said)) yield return Wait(HoldsAtMostSec); // the guest's last knight gave up so late, and would strike in the next step
                yield break;
            }
            if (how == Dead)
            {
                string body = BodyText(), bodyThere = said.FirstOrDefault(s => s.StartsWith("body=", StringComparison.Ordinal)) ?? "body=?";
                float bodies = body != "body=?" && bodyThere != "body=?" ? Vector2.Distance(PlaceOf(body), PlaceOf(bodyThere)) : float.PositiveInfinity;
                Check($"{how}-{NameOf(caster)}", struck > 0 && here.Count == wanted && apart.Count == wanted && apart[0].Far <= Together && bodies <= Together && struckThere == struck,
                    $"{struck} strikes on the host, {struckThere} on the guest; the body at {body.Substring(5)} and {bodyThere.Substring(5)}; furthest apart (knight and strikes left) "
                    + string.Join(", ", apart.Take(4).Select(s => $"{s.Key} by {Text(s.Far)}").ToArray()));
                yield break;
            }
            if (how == Stutter)
            {
                string[] late = (said.FirstOrDefault(s => s.StartsWith("late:", StringComparison.Ordinal)) ?? "late:0:9:0:0:9:9").Split(':');
                float was = Number(late[1]);
                float longestThere = Number(late[4]);
                bool knew = late[6] == "0";
                bool level = knew && was >= WasLate && Number(late[5]) <= 0f && late[3] == KnightCount.ToString() && struck == wanted && struckThere == wanted && apart.Count == wanted && apart[0].Far <= LateTogether;
                // Again only if nothing was tested. A long picture of the guest's is in the limit by its length (HowLate).
                if (!level && knew && was < WasLate && attempt.Again($"the guest's were only {late[1]} s late; longest frame {Text(longest)} s on the host, {Text(longestThere)} s on the guest after its standstill")) yield break;
                Check($"{how}-{NameOf(caster)}", level,
                    $"after its standstill the guest's knights struck up to {late[1]} s after the word of the host's (at least {WasLate}), {late[3]} of {KnightCount} last strikes up to {late[2]} s (the nearest to its limit: {(late.Length > 7 ? late[7].Replace('_', ' ') : "none")}); {late[6]} strikes knew nothing of a word that had come; {struck} strikes on the host, {struckThere} on the guest; furthest apart (at most {LateTogether}) "
                    + string.Join(", ", apart.Take(4).Select(s => $"{s.Key} by {Text(s.Far)}").ToArray()));
                yield break;
            }
            // Without a knight that found nobody the case would show nothing.
            string outs = said.Where(s => s.StartsWith("outs:", StringComparison.Ordinal)).Select(s => s.Substring(5)).FirstOrDefault() ?? "";
            if (how == Ahead)
            {
                JudgesDashes($"{how}-{NameOf(caster)}", attempt, outs, struck == wanted && struckThere == wanted);
                yield break;
            }
            bool good = (how != Waits || said.Contains("hidden:" + KnightCount)) && here.Count == wanted && apart.Count == here.Count && apart[0].Far <= Together
                && struck == here.Count && struckThere == struck && gathered == gatheredThere;
            Check($"{how}-{NameOf(caster)}", good, $"{struck} strikes on the host, {struckThere} on the guest, {here.Count} and {there.Count} of them different ones; gathered as they appeared {gathered} and {gatheredThere}; furthest apart (knight and strikes left): "
                + string.Join(", ", apart.Take(4).Select(s => $"{s.Key} by {Text(s.Far)}").ToArray()));
        }

        private static Vector2 PlaceOf(string body)
        {
            string[] at = body.Substring(5).Split('/');
            return new Vector2(Number(at[0]), Number(at[1]));
        }

        private static Dictionary<string, string> SidesOf(string text) =>
            text.Split('/').Select(s => s.Split('=')).Where(p => p.Length == 2 && p[1].Length >= 2).ToDictionary(p => p[0], p => p[1]);

        private IEnumerator PhantomArchers(string how, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle - 1.5f * way, Versus ? middle + 1.5f * way : middle - 3f * way);
            Order(Archers, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            yield return Wait(KnightsAheadSec);
            Cast(Archers, caster, way, Uncut, how);
            yield return Within(ArchersSec, () => _archersDid.Count == ArcherCount);
            yield return Wait(1f);
            string here = string.Join(",", _archersDid.ToArray());
            Order(Count, Archers);
            yield return Within(LimitSec, () => GuestSays() != "");
            string what = how == Nearer ? "nearer" : "shot";
            string[] there = GuestSays().Split(';');
            int held = how == LateArchers && there.Length == 2 ? int.Parse(there[1]) : 0;
            bool tested = how != LateArchers || held >= ArcherCount;
            Check($"{how}-{NameOf(caster)}", tested && here == $"{what},{what},{what}" && there[0] == here, (tested ? "" : "nothing was tested: not every word about the second turn was held back; ")
                + $"the archers' second turn: {here} on the host, {there[0]} on the guest" + (how == LateArchers ? $", where {held} words were held back for {Text(WordHeldSec)} s" : ""));
            // They shoot five times. Their arrows pushed the next step's target from its place (2026-12-28_07-40-49_L1).
            yield return Until("archers-are-gone", ArchersLeaveSec, () => SceneThings.All<PhantomArcher>().Length == 0);
            yield return Wait(LastArrowsSec);
        }

        // A guest's own ones are ahead of the host's word, a friend's come after it.
        private IEnumerator Phantoms(string kind, string how, int count, float sec, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle - 1.5f * way, Versus ? middle + 1.5f * way : middle - 3f * way);
            if (caster == Guest)
            {
                Order(kind, caster.ToString(), Text(way.x), Text(way.y), "0", how);
                yield return Wait(BehindSec);
            }
            Cast(kind, caster, way, Uncut, how);
            if (caster != Guest) Order(kind, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            yield return Within(sec, () => _ended.Count == count);
            yield return Wait(1f);
            string here = EndedText();
            Order(Count, kind);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] ours = here.Split(';'), theirs = GuestSays().Split(';');
            bool all = ours.Length == count && theirs.Length == count;
            float apart = all ? 0f : float.PositiveInfinity;
            for (int i = 0; i < count && all; i++)
            {
                string[] a = ours[i].Split(':');
                Vector2 at = new Vector2(Number(a[0]), Number(a[1]));
                // By the nearest: which summoner is first is up to its frames.
                apart = Mathf.Max(apart, theirs.Select(t => t.Split(':')).Min(t => Vector2.Distance(at, new Vector2(Number(t[0]), Number(t[1])))));
            }
            string seen = $"{apart:0.00} units apart: {here} on the host, {GuestSays()} on the guest";
            if (how == LancersStopped && _stoppedBy <= 1.5f * NearEnough) Test.Fail($"{how}-{NameOf(caster)}", $"nothing was tested: the host's came down only {_stoppedBy:0.00} units short; {seen}");
            else Check($"{how}-{NameOf(caster)}", all && apart <= NearEnough, how == LancersStopped ? $"{seen}; stopped by {_stoppedBy:0.00} on the host" : seen);
            yield return Until(kind + "-are-gone", ArchersLeaveSec, () => SceneThings.All<PhantomOrb>().Length == 0 && SceneThings.All<PhantomMage>().Length == 0
                && SceneThings.All<PhantomLancer>().Length == 0 && SceneThings.All<PhantomArcher>().Length == 0);
            yield return Wait(LastArrowsSec);
        }

        // What the aura hears with the last blow of a series.
        private static void LastBlow(Player.UseElectricAura aura, Player.MeleeAttackState basic)
        {
            Diagnostics.SyncRecorder.StepApart("the aura hears a last blow that nobody struck");
            int before = basic.comboCounter;
            basic.comboCounter = basic.maxComboCount;
            try
            {
                if (basic.HitsRemaining != 0) throw new System.InvalidOperationException($"{basic.HitsRemaining} blows of {basic.skillID} left");
                AccessTools.DeclaredMethod(typeof(Player.UseElectricAura), "OnSkillUse").Invoke(aura, new object[] { basic });
            }
            finally { basic.comboCounter = before; }
        }

        private const string StormSecond = "storm-second";
        private const float SecondStormSec = 1f, StutterSec = 2f; // a storm falls for 2.3 s
        private const int SwordsOfAStorm = 149, StutterMs = 70, LongEach = 3; // 49 in rows, and 100 where the dice say
        private static readonly SortedDictionary<int, int> _cells = new SortedDictionary<int, int>(); // place in the storm's square -> swords of the newest storm there
        private static readonly AccessTools.FieldRef<Player.UseChaosSwordStorm, Vector2> Rows = AccessTools.FieldRefAccess<Player.UseChaosSwordStorm, Vector2>("waveVec"),
            Beside = AccessTools.FieldRefAccess<Player.UseChaosSwordStorm, Vector2>("perpVec");

        // As its OnEnter and ExecuteSkill do for the signature.
        private static void Rain(Player.UseChaosSwordStorm arcana)
        {
            foreach (var pair in new Dictionary<string, object> { { "initDelay", 0f }, { "randDelay", 0.02f }, { "randSwordCount", 100 }, { "waveDelay", 0f }, { "waveSideCount", 3 } })
                AccessTools.Field(typeof(Player.UseChaosSwordStorm), pair.Key).SetValue(arcana, pair.Value);
            _cells.Clear();
            _rainedAt = _lastSwordAt = Time.realtimeSinceStartup;
            AccessTools.DeclaredMethod(typeof(Player.UseChaosSwordStorm), "ExecuteSkill").Invoke(arcana, null);
        }

        // __1: seen from where the storm begins. The game adds that place to it in this method: after it the swords lay by the place of the caster, between two cells in
        // versus, and the hundredth of a unit by which the way that the guest is told is rounded put them into other ones (2026-12-29_23-30-18_L5: 66 of 149).
        private static void SwordQueued(Player.UseChaosSwordStorm __instance, Vector2 __1)
        {
            Vector2 row = Rows(__instance), beside = Beside(__instance);
            int cell = 10 * Mathf.RoundToInt(Vector2.Dot(__1, row) / row.sqrMagnitude) + Mathf.RoundToInt(Vector2.Dot(__1, beside) / beside.sqrMagnitude) + 3;
            _cells.TryGetValue(cell, out int swords);
            _cells[cell] = swords + 1;
            _lastSwordAt = Time.realtimeSinceStartup;
        }

        private static float _rainedAt, _lastSwordAt; // real time

        // How long the storm took to let its last sword go, then its places.
        private static string PaceText() => Text(_lastSwordAt - _rainedAt) + ";" + CellsText();

        private static string CellsText() => string.Join(",", _cells.Select(c => c.Key + "=" + c.Value).ToArray());

        private static Dictionary<int, int> CellsOf(string text) =>
            text.Split(',').Select(s => s.Split('=')).Where(p => p.Length == 2).ToDictionary(p => int.Parse(p[0]), p => int.Parse(p[1]));

        private IEnumerator StormsAgain(int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 4f * way);
            Cast(StormAgain, caster, way, Uncut, StormAgain);
            Order(StormAgain, caster.ToString(), Text(way.x), Text(way.y), "0", StormAgain);
            yield return Wait(SecondStormSec);
            int stoodBack = StormTurns.StoodBack;
            Cast(StormAgain, caster, way, Uncut, StormSecond);
            Order(StormAgain, caster.ToString(), Text(way.x), Text(way.y), "0", StormSecond);
            float until = Time.time + StutterSec;
            for (int picture = 1; Time.time < until; picture++)
            {
                if (picture % LongEach == 0) LaneLink.Nap(StutterMs);
                yield return null;
            }
            yield return Within(LimitSec, () => _cells.Values.Sum() >= SwordsOfAStorm);
            Order(Count, StormAgain);
            yield return Within(LimitSec, () => GuestSays() != "");
            var there = CellsOf(GuestSays());
            int Swords(IDictionary<int, int> all, int cell) => all.TryGetValue(cell, out int swords) ? swords : 0;
            int elsewhere = _cells.Keys.Union(there.Keys).Sum(cell => Math.Max(0, Swords(_cells, cell) - Swords(there, cell)));
            int here = _cells.Values.Sum(), theirs = there.Values.Sum(), waited = StormTurns.StoodBack - stoodBack;
            Check($"{StormAgain}-{NameOf(caster)}", here == SwordsOfAStorm && theirs == SwordsOfAStorm && elsewhere == 0 && waited > 0,
                $"{here} swords of the second storm on the host, {theirs} on the guest, {elsewhere} of them on another place; the first storm stood back in {waited} pictures of the host");
            yield return Wait(1f); // the last ones fall
        }

        private const int StandMs = 1200; // the game counts 333 of them
        private const float StandAtSec = 0.4f, InStepSec = 0.4f;

        private IEnumerator StormInStep(string how, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 4f * way);
            Cast(StormPaced, caster, way, Uncut, how);
            Order(StormPaced, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            yield return Wait(StandAtSec);
            if (how == HostStands) LaneLink.Nap(StandMs);
            if (how == GuestStands) Order(Nap, StandMs.ToString());
            float until = Time.time + StutterSec;
            for (int picture = 1; Time.time < until; picture++)
            {
                if (how == Stutters && picture % LongEach == 0) LaneLink.Nap(StutterMs);
                yield return null;
            }
            yield return Within(LimitSec, () => _cells.Values.Sum() >= SwordsOfAStorm);
            Order(Count, StormPaced);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(';'), mine = PaceText().Split(';');
            float here = Number(mine[0]), there = said.Length == 2 ? Number(said[0]) : -1f;
            Check($"{how}-{NameOf(caster)}", said.Length == 2 && mine[1] == said[1] && Mathf.Abs(here - there) <= InStepSec,
                $"the last sword went after {here:F2} s on the host, after {there:F2} s on the guest; by place '{mine[1]}' and '{(said.Length == 2 ? said[1] : GuestSays())}'");
            yield return Wait(1f); // the last ones fall
        }

        private const int HostsGap = 1, GuestsGap = 2, Side7 = 3;
        private const float GapsSec = 0.4f; // the shots still fly, and the first orb has not gone out

        private static bool IsGap(string kind) => kind == GapBeam || kind == GapVacuum || kind == GapChess || kind == GapDrop;

        // As the arcana does it, without the move of its wizard: a row of places, each of which is asked for.
        private static void RowOf(string kind, Player.SkillState arcana, Vector2 at, Vector2 aim)
        {
            void Set(string field, object value) => AccessTools.Field(arcana.GetType(), field).SetValue(arcana, value);
            void Do(string method, params object[] with) => AccessTools.DeclaredMethod(arcana.GetType(), method).Invoke(arcana, with);
            Vector2 beside = Globals.GetPerpendicular(aim, true);
            WallGaps.WallAt = NetManager.IsHost ? HostsGap : GuestsGap;
            try
            {
                if (kind == GapBeam)
                {
                    Do("CreateChaosBeamOrb", at, aim, true);
                    for (int i = 1; i <= Side7; i++)
                        foreach (int side in new[] { 1, -1 }) Do("CreateChaosBeamOrb", at + 1.5f * side * i * beside, aim, false);
                }
                else if (kind == GapVacuum)
                {
                    Set("spawnPosition", at);
                    Do("CreateVacuumWall");
                }
                else if (kind == GapChess)
                {
                    Set("spawnCenter", at + aim);
                    Set("perpendVec", beside);
                    Do("ExecuteSkill");
                }
                else
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 to = 1.75f * Globals.GetRotatedCircleVector(4, i, aim);
                        Do("CreateDropClone", at + 2f * to, at + to, -to, false, true);
                    }
            }
            finally { WallGaps.WallAt = -1; }
        }

        // What stands at each place, with what its dice gave it.
        private static string RowText() => string.Join(" ", WallGaps.Filled.Select(place => place.Key + ":" + (place.Value is ChaosBeamOrb orb ? Text(orb.attackDuration) + "/" + Text(orb.beamWidth)
            : place.Value is ChaosDropClone shadow ? WallGaps.StrikesInAWall(shadow) is bool wall ? wall ? "wall" : "free" : "not as told" : "there")).ToArray())
            + " orbs " + SceneThings.All<ChaosBeamOrb>().Count(orb => orb != null); // what is there, whatever the mod has noted

        private IEnumerator PlacesAtAWall(string kind, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 4f * way);
            // Dice of its own, as each cast has in the game. With those of the lap before its places counted on from there, and none of them was the second or the third.
            _gapCasts++;
            Cast(kind, caster, way, _gapCasts, kind);
            Order(kind, caster.ToString(), Text(way.x), Text(way.y), _gapCasts.ToString(), kind);
            yield return Wait(GapsSec);
            string here = RowText();
            Order(Count, kind);
            yield return Within(LimitSec, () => GuestSays() != "");
            bool gap = kind == GapDrop ? Has(here, HostsGap, "wall") && Has(here, GuestsGap, "free") : !Has(here, HostsGap, "") && Has(here, GuestsGap, "");
            Check($"{kind}-{NameOf(caster)}", gap && here == GuestSays(), $"at the places of the row: '{here}' on the host, '{GuestSays()}' on the guest");
            yield return Wait(RowGoneSec);
        }

        private int _gapCasts;

        // The eleventh place is not the first.
        private static bool Has(string row, int place, string what) => (" " + row).Contains($" {place}:{what}");

        private const float RowGoneSec = 3f; // an orb waits for 0.3 s, and its beam burns for up to 2.5 s

        private const float LetGoSec = 0.05f, StormGoneSec = 10f; // it flies for 0.25 s after it is let go
        private static readonly AccessTools.FieldRef<SwordStorm, bool> IsEnhanced = AccessTools.FieldRefAccess<SwordStorm, bool>("isEmpowered");
        private static readonly AccessTools.FieldRef<SwordStorm, Vector3> PointsTo = AccessTools.FieldRefAccess<SwordStorm, Vector3>("pointingVector");
        private SwordStorm? _letGo;
        private string _stormSays = ""; // guest: why there is no moment to look at
        private float _letGoAt = -1f;

        private IEnumerator SwordStorms(int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 4f * way);
            Cast(Storm, caster, way, Uncut, Storm);
            Order(Storm, caster.ToString(), Text(way.x), Text(way.y), "0", Storm);
            yield return Wait(1f);
            Order(Count, Storm, Text(way.x), Text(way.y));
            yield return Within(LimitSec, () => GuestSays() != "");
            Check($"{Storm}-{NameOf(caster)}", GuestSays() == "flies", $"the guest's sword that was let go, after the word about the last strike: {GuestSays()}");
            // The guest's is gone. A last strike of this one would let go the sword of the next cast there, as nobody else is left whom its word could mean.
            foreach (var sword in SceneThings.All<SwordStorm>())
            {
                IsEnhanced(sword) = false;
                sword.ResetProjectile();
            }
            yield return Until("swords-are-gone", StormGoneSec, () => SceneThings.All<SwordStorm>().Length == 0);
        }

        private const float BreaksSec = 1f; // it circles for 4 s
        private float _askedAt;

        private IEnumerator SwordAtAStone(int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 4f * way);
            Cast(Storm, caster, way, Uncut, StormStone);
            Order(Storm, caster.ToString(), Text(way.x), Text(way.y), "0", StormStone);
            yield return Wait(0.5f);
            var stone = new GameObject("stone");
            var its = stone.AddComponent<CircleCollider2D>();
            its.isTrigger = true;
            its.enabled = false; // the test strikes it, nothing else shall
            int swords = 0;
            foreach (var sword in SceneThings.All<SwordStorm>())
            {
                swords++;
                for (int strike = 0; strike < (int)ArcanaMeets.MostStrikes.GetValue(null); strike++) AccessTools.DeclaredMethod(typeof(SwordStorm), "IncrementHitCounter").Invoke(sword, new object[] { its });
            }
            UnityEngine.Object.Destroy(stone);
            Order(Count, StormStone);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check($"{StormStone}-{NameOf(caster)}", swords == 1 && GuestSays() == "saw 1, 0 left", $"{swords} swords struck a stone on the host for the last time; the guest {GuestSays()}");
            yield return Until("swords-are-gone", StormGoneSec, () => SceneThings.All<SwordStorm>().Length == 0);
        }

        private static int _swordsSeen; // guest: of the present cast
        private static readonly List<SwordStorm> _swords = new List<SwordStorm>(); // those
        private static int SwordsLeft => SceneThings.All<SwordStorm>().Count(_swords.Contains);

        // guest: true as soon as its sword has broken, or did not.
        private bool HasBroken(bool isNew)
        {
            if (isNew) _askedAt = Time.time;
            return SwordsLeft == 0 || Time.time - _askedAt >= BreaksSec;
        }

        // guest: true as soon as it can be said what became of the sword.
        private bool LetsGo(bool isNew, string[] order)
        {
            if (isNew)
            {
                _letGo = SceneThings.All<SwordStorm>().FirstOrDefault(s => !ArcanaMeets.IsLetGo(s));
                _letGoAt = Time.time;
                _stormSays = _letGo == null ? "no sword was there" : "";
                if (_letGo == null) return true;
                Diagnostics.SyncRecorder.StepApart("a sword of the storm is let go on this screen only");
                PointsTo(_letGo) = new Vector3(Number(order[3]), Number(order[4])); // where no wall is
                _letGo.ResetProjectile(); // as when its time is over
                if (!ArcanaMeets.IsLetGo(_letGo)) _stormSays = "it ended and was not let go, as a plain one";
                else ArcanaMeets.MeetsByWord(Catcher.StormSword, _letGo, Wizard(0));
            }
            return _stormSays != "" || Time.time - _letGoAt >= LetGoSec;
        }

        private string LetGoText() => _stormSays != "" ? _stormSays : _letGo == null || !_letGo.gameObject.activeInHierarchy ? "shattered" : "flies";

        private IEnumerator ElectricAuras(string how, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 3f * way);
            Cast(Aura, caster, way, Uncut, how);
            Order(Aura, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            yield return Wait(1.5f);
            Vector2 here = AuraStruck;
            Order(Count, Aura);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(':');
            Vector2 there = said.Length == 3 ? new Vector2(Number(said[0]), Number(said[1])) : Vector2.zero;
            if (how == AuraAlone)
            {
                Check($"aura-alone-{NameOf(caster)}", said.Length == 3 && said[2] == "1" && here == Vector2.zero && there == Vector2.zero,
                    $"{here} on the host, {GuestSays()} on the guest (the way, and 1 if somebody stood in its reach there)");
                yield break;
            }
            float apart = there != Vector2.zero ? Vector2.Angle(here, there) : 180f;
            Check($"aura-{NameOf(caster)}", here != Vector2.zero && apart <= SameWayDegrees, $"{apart:0.0} degrees apart: {here} on the host, {GuestSays()} on the guest (the way, and 1 if somebody stood in its reach there)");
        }

        private IEnumerator ChaosWeapons(Attempt attempt, int caster, Vector2 middle, Vector2 way)
        {
            Vector2 target = middle + 0.5f * WeaponsWay * way;
            yield return Places(caster, middle - 0.5f * WeaponsWay * way, Versus ? target : middle - (0.5f * WeaponsWay + 1.5f) * way);
            Order(Weapon, caster.ToString(), Text(way.x), Text(way.y), "0", Weapon);
            Cast(Weapon, caster, way, Uncut, Weapon);
            float longest = 0f;
            yield return Within(WeaponSec, () =>
            {
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                return _burst != null;
            });
            yield return Wait(1f);
            Vector2? here = _burst;
            Order(Count, Weapon);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(':');
            Vector2? there = said.Length == 2 ? new Vector2(Number(said[0]), Number(said[1])) : (Vector2?)null;
            // The target runs about, but the weapon must have struck it: at a wall or at the end of its flight it would be some 5 units further on.
            bool good = here != null && there != null && _targetThen != null && Vector2.Distance(here.Value, _targetThen.Value) < 3f && Vector2.Distance(here.Value, there.Value) <= Together;
            // While the host's picture stands, the game draws a shot further on the way it flew, here 8 units past the knight that it struck, and it bursts there. The same
            // place on both screens (2026-12-29_00-02-33_L1: 0.24 s), but it says nothing about whom it met. The last try is judged as it is.
            if (!good && longest > LongFrame && attempt.Again($"the host's picture stood for {Text(longest)} s; it burst at {here} on the host, at {GuestSays()} on the guest, the target stood at {_targetThen}")) yield break;
            Check($"weapon-{NameOf(caster)}", good, $"it burst at {here} on the host, at {GuestSays()} on the guest; the target was put at {target} and stood at {_targetThen} then");
        }

        private IEnumerator WeaponsTimeIsUp(int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 3f * way); // nobody stands in its way
            Order(Weapon, caster.ToString(), Text(way.x), Text(way.y), "0", WeaponOver);
            Cast(Weapon, caster, way, Uncut, WeaponOver);
            yield return Within(WeaponSec, () => _burst != null);
            yield return Wait(1f);
            Order(Count, WeaponOver);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(':');
            Vector2? there = said.Length == 4 ? new Vector2(Number(said[0]), Number(said[1])) : (Vector2?)null;
            Vector2 goes = there != null ? new Vector2(Number(said[2]), Number(said[3])) : Vector2.zero;
            bool tested = _burst != null && Vector2.Angle(_weaponWay, way) < 90f;
            Check($"{WeaponOver}-{NameOf(caster)}", tested && goes != Vector2.zero && Vector2.Angle(_weaponWay, goes) <= OverDegrees && Vector2.Distance(_burst!.Value, there!.Value) <= Together,
                $"it flew {_weaponWay} and burst at {_burst} on the host, and on the guest: {GuestSays()} (place and way); its wizard went {way} on the host and the other way on the guest");
        }

        private IEnumerator WeaponBesideTheHosts(string how, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle - 0.5f * WeaponsWay * way, middle - (0.5f * WeaponsWay + 3f) * way); // nobody stands in its way
            Order(Weapon, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            Cast(Weapon, caster, way, Uncut, how);
            yield return Within(WeaponSec, () => _burst != null);
            yield return Wait(1f);
            Order(Count, WeaponOver); // it tells where it was after its first step, and the way
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(':');
            Vector2? there = said.Length == 4 ? new Vector2(Number(said[0]), Number(said[1])) : (Vector2?)null;
            // Beside the way nothing may be left.
            bool bothFlew = _burst != null && there != null && _weaponWay != Vector2.zero;
            float aside = bothFlew ? Mathf.Abs(Vector2.Dot(there!.Value - _burst!.Value, new Vector2(-_weaponWay.y, _weaponWay.x))) : 99f;
            Check($"{how}-{NameOf(caster)}", bothFlew && aside <= OnOneLine,
                (bothFlew ? "" : "nothing was tested, it did not set off on both screens: ") + $"{aside:0.00} units beside the host's line, {(how == WeaponSlides ? "let go with a speed to the side of" : "let go beside it by")} {BesideBy}{(how == WeaponSlides ? " a step" : "")}; it flew {_weaponWay} and was at {_burst} after its first step on the host, and on the guest: {GuestSays()} (place and way)");
        }

        // What a wizard that is carried along has around it.
        private IEnumerator Rings(string how, int caster, Vector2 middle, Vector2 way)
        {
            yield return Places(caster, middle, middle - 3f * way);
            var wizard = Wizard(caster);
            // Not the way it looks: that is what the game takes for one that stands.
            Vector2 looks = Entity.GetFacingDirectionVector(wizard.facingDirection), goes = new Vector2(-looks.y, looks.x);
            float since = Time.unscaledTime, nextLook = 0f;
            // The weapons look eight times a second, as in the game. The order comes through a file and may be there before a word of the same picture, which goes over the line.
            Func<bool> slides = () =>
            {
                float sec = Time.unscaledTime - since;
                wizard.rigidbody2D.velocity = sec < RingLongestSec ? RingSpeed * goes : Vector2.zero;
                if (sec < RingLongestSec && sec >= nextLook)
                {
                    nextLook = sec + 0.125f;
                    RingOf(caster);
                }
                return sec >= RingSec;
            };
            yield return Within(LimitSec, slides, what: "the wizard slides");
            Vector2 here = RingOf(caster);
            Order(Count, how, caster.ToString(), Text(goes.x), Text(goes.y));
            yield return Within(LimitSec, () => slides() && GuestSays() != "");
            wizard.rigidbody2D.velocity = Vector2.zero;
            string[] said = GuestSays().Split(':');
            Vector2 there = said.Length == 2 ? new Vector2(Number(said[0]), Number(said[1])) : Vector2.zero;
            bool all = here != Vector2.zero && there != Vector2.zero && Vector2.Angle(here, goes) <= RingDegrees;
            Check($"{how}-{NameOf(caster)}", all && Vector2.Angle(here, there) <= RingDegrees,
                (here != Vector2.zero && Vector2.Angle(here, goes) <= RingDegrees ? "" : "nothing was tested, the host's weapons do not go by that push: ") + $"the wizard looks {looks} and is carried {goes}; the weapons take {here} for its way on the host, {GuestSays()} on the guest" + (how == RingPushed ? ", where something pushed it the other way" : ""));
        }

        private static Vector2 RingOf(int caster)
        {
            var weapons = (Player.UseChaosWeapons)Wizard(caster).skillsDict["UseChaosWeapons"];
            AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "WhileBuffActive").Invoke(weapons, null);
            return RingWay(weapons);
        }

        // Guest: the crowd pushes the wizard here the other way than on the host, just as its weapons look which way it goes.
        private static string PushedRingText(int caster, Vector2 goesThere)
        {
            Diagnostics.SyncRecorder.StepApart("the wizard is pushed the other way");
            var body = Wizard(caster).rigidbody2D;
            var before = body.velocity;
            body.velocity = -RingSpeed * goesThere;
            string text = RingText(caster);
            body.velocity = before;
            return text;
        }

        private static string RingText(int caster)
        {
            var way = RingOf(caster);
            return Text(way.x) + ":" + Text(way.y);
        }

        private IEnumerator MagmaBombs(int caster, Vector2 middle, Vector2 way, bool held, Enemy? enemy, bool early = false, bool unformed = false)
        {
            Vector2 target = middle + 0.5f * BombAway * way;
            yield return Places(caster, middle - (0.5f * BombAway + (Versus ? BombAhead : 0f)) * way, Versus ? target : middle - (0.5f * BombAway + 1.5f) * way);
            string how = unformed ? BombUnformed : early ? HostHeld : held ? Held : Bomb;
            Cast(Bomb, caster, way, Uncut, how);
            Order(Bomb, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            yield return Within(BombSec, () =>
            {
                // A knight walks on to the nearest wizard, 6 units while the host's is held: it walked into the own bomb of the guest, which bursts at whom it meets, and the host's
                // flew after it (2026-12-29_22-54-43_L5: 1.3 to 3.1 units apart, six of six). So it stands, as the wizard in versus does.
                if (early && enemy != null && _burst == null) PutBack(enemy, target);
                return _burst != null;
            });
            yield return Wait(0.5f); // less than the guest's would lie there if it found nobody
            Vector2? here = _burst;
            Order(Count, Bomb);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(':');
            Vector2? there = said.Length == 7 ? new Vector2(Number(said[0]), Number(said[1])) : (Vector2?)null;
            // The host's word alone would put a bomb there that never went for anybody.
            bool good = here != null && there != null && said[2] == "hunts" && (!Versus && !early || held || unformed || Number(said[3]) >= BombFlies) && _targetThen != null && Vector2.Distance(here.Value, _targetThen.Value) < 1.5f && Vector2.Distance(here.Value, there.Value) <= Together;
            // A friend's waits for the word, the own one does not.
            if (early) good &= said[4] == (caster == Guest ? "alone" : "told");
            if (unformed) good &= said[4] == "told" && said[5] == "formed" && said[6] == "before-its-time";
            Check($"bomb-{(unformed ? "unformed-" : early ? "early-" : held ? "late-" : "")}{NameOf(caster)}", good, $"it burst at {here} on the host, at {GuestSays()} (and how far it had flown) on the guest; the target stood at {_targetThen} then"
                + (unformed && (here == null || said.Length < 7 || said[4] != "told" || said[6] == "in-its-time") ? "; the word did not come before its own time to form, so nothing is tested" : ""));
        }

        private IEnumerator AquaDragons(int caster, Vector2 middle, Vector2 way)
        {
            Vector2 target = middle + 0.5f * BombAway * way;
            yield return Places(caster, middle - 0.5f * BombAway * way, Versus ? target : middle - (0.5f * BombAway + 1.5f) * way);
            Cast(Dragon, caster, way, Uncut, Dragon);
            Order(Dragon, caster.ToString(), Text(way.x), Text(way.y), "0", Dragon);
            yield return Within(DragonSec, () => _dragonHunts != "nobody");
            yield return Wait(1f);
            string here = _dragonHunts;
            Order(Count, Dragon);
            yield return Within(LimitSec, () => GuestSays() != "");
            // In versus the game looks for the wizard who is nearest to the dragon's own, and that is he himself.
            string[] there = GuestSays().Split(':');
            Check($"dragon-{NameOf(caster)}", here == (Versus ? "its own wizard" : "target") && there[0] == here && there.Length == 2 && Number(there[1]) <= DragonSetsOutMs,
                $"it goes for: {here} on the host, {GuestSays()} ms after the host's word on the guest, at most {DragonSetsOutMs}");
            // It would push the next step's target from its place.
            yield return Until("dragon-is-gone", DragonLeavesSec, () => SceneThings.All<AquaDragon>().Length == 0);

            Cast(Dragon, caster, way, Uncut, Wanders);
            Order(Dragon, caster.ToString(), Text(way.x), Text(way.y), "0", Wanders);
            yield return Within(SeenAt + DragonSec, () => _dragonAt != null);
            yield return Wait(1f);
            string at = DragonText();
            Order(Count, Wanders);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] ours = at.Split(':'), theirs = GuestSays().Split(':');
            bool both = ours.Length == 2 && theirs.Length == 2;
            float apart = both ? Vector2.Distance(new Vector2(Number(ours[0]), Number(ours[1])), new Vector2(Number(theirs[0]), Number(theirs[1]))) : float.PositiveInfinity;
            Check($"{Wanders}-{NameOf(caster)}", both && apart <= NearEnough, $"{SeenAt} s old it was at {at} on the host, at {GuestSays()} on the guest");
            yield return Until("dragon-is-gone-too", DragonLeavesSec, () => SceneThings.All<AquaDragon>().Length == 0);
            yield return Wait(1f);
            at = BurstText();
            Order(Count, Splash);
            yield return Within(LimitSec, () => GuestSays() != "");
            ours = at.Split(':');
            theirs = GuestSays().Split(':');
            both = ours.Length == 2 && theirs.Length == 3 && theirs[2] == "aside";
            apart = both ? Vector2.Distance(new Vector2(Number(ours[0]), Number(ours[1])), new Vector2(Number(theirs[0]), Number(theirs[1]))) : float.PositiveInfinity;
            Check($"{Splash}-{NameOf(caster)}", both && apart <= NearEnough, $"it burst at {at} on the host, at {GuestSays()} on the guest, where it was put aside just before");
        }

        private IEnumerator DragonsEnd(string how, int caster, Vector2 middle, Vector2 way)
        {
            Vector2 target = middle + 0.5f * BombAway * way;
            yield return Places(caster, middle - 0.5f * BombAway * way, Versus ? target : middle - (0.5f * BombAway + 1.5f) * way);
            Cast(Dragon, caster, way, Uncut, how);
            Order(Dragon, caster.ToString(), Text(way.x), Text(way.y), "0", how);
            yield return Until("dragon-is-over", DragonLeavesSec, () => SceneThings.All<AquaDragon>().Length == 0);
            yield return Wait(1f);
            string here = EndText();
            Order(Count, how);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] ours = here.Split(':'), theirs = GuestSays().Split(':');
            string wrong = theirs.Length != 3 ? "the guest says nothing"
                : how == PastEnd ? theirs[0] == "0" || theirs[0] == "1" ? "proves nothing: the guest's did not wait" : ours[1] != "0" ? "proves nothing: the host's touched it" : theirs[1] != "0" ? "the guest's touched it at its end, the host's never did" : ""
                : ours[1] == "0" ? "proves nothing: the host's did not touch it" : theirs[1] != "0" ? "proves nothing: the guest's touched it itself" : theirs[2] != "1" ? $"the host's cried {(how == MidCry ? "on its way" : "at its end")}, and the guest's screen let it be heard {theirs[2]} times" : "";
            Check($"{how}-{NameOf(caster)}", wrong == "", $"{wrong}{(wrong == "" ? "" : "; ")}{here} on the host, {GuestSays()} on the guest (steps on the target, touches, cries by the word)");
        }

        private static string BurstText() => _dragonBurst is Vector2 at ? Text(at.x) + ":" + Text(at.y) + (_asideAgain ? ":aside" : "") : "none";
        private static string DragonText() => _dragonAt is Vector2 at ? Text(at.x) + ":" + Text(at.y) : "none";

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        // A wall would end the ball too early: the longest free way through this place, and where it begins.
        private static Vector2 LongestWay(Vector2 near, out Vector2 way, out float length)
        {
            Vector2 best = near;
            way = Vector2.right;
            length = 0f;
            for (int angle = 0; angle < 360; angle += 15)
            {
                Vector2 to = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                float back = Mathf.Max(0f, Free(near, -to) - 1.5f), all = back + Free(near, to); // the other wizard stands behind
                if (all <= length + 0.1f) continue;
                length = all;
                way = to;
                best = near - back * to;
            }
            return best;
        }

        private static float Free(Vector2 from, Vector2 way)
        {
            var wall = Physics2D.CircleCast(from, 0.75f, way, FlightLength, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit);
            return wall.collider == null ? FlightLength : wall.distance;
        }

        // -- Both copies obey --------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            if (Versus) foreach (int slot in Party()) KeepAlive(Wizard(slot).health, _survive, true);
            else
            {
                Wizard(0).health.invulnerable = Wizard(Guest).health.invulnerable = true;
                if (!Test.IsHostRole) KeepKnightsAlive(_survive, true);
            }
            // The longest way can lead over the strip of the boss room: his fight would begin.
            var strip = isNew && !Versus ? SceneThings.One<BossRoomEventHandler>() : null;
            if (strip != null) strip.GetComponent<Collider2D>().enabled = false;
            if (Test.IsHostRole) return;
            EndBolt();
            if (isNew && _walls != null) UnityEngine.Object.Destroy(_walls);
            switch (order[1])
            {
                case Open:
                    Answer(order, Ready);
                    break;
                case Arm:
                    _castAt = -1f;
                    if (Stand(new Vector2(Number(order[2]), Number(order[3])), new Vector2(Number(order[4]), Number(order[5])))) Answer(order, Ready);
                    break;
                case Fan:
                case Knights:
                case Archers:
                case Orbs:
                case Mages:
                case Lancers:
                case Stands:
                case Weapon:
                case Bomb:
                case Dragon:
                case Vines:
                case Waves:
                case Boulders:
                case Aura:
                case Storm:
                case StormAgain:
                case StormPaced:
                case GapBeam:
                case GapVacuum:
                case GapChess:
                case GapDrop:
                    if (isNew) WaitsForKnights(order[6] == EarlyWords);
                    if (isNew) _castAt = Time.time + (order[1] == Fan ? FanBehindSec : order[1] == StormPaced || IsGap(order[1]) || order[6] == Quick || order[6] == Ahead || order[6] == Side || order[6] == Thrown || order[6] == JustHit || order[1] == Archers || order[1] == Orbs || order[1] == Mages || order[1] == Lancers || order[1] == Stands || order[1] == Bomb || order[1] == Dragon || order[1] == Vines || order[1] == Waves ? 0f : order[6] == EarlyWords ? FarBehindSec : KnightsBehindSec);
                    if (_castAt < 0f || Time.time < _castAt) return;
                    _castAt = -1f;
                    _waitsForKnights = false;
                    if (order[6] == Wall && !Versus && ArchersAim() is Entity middle) RaiseWalls(middle.transform.position);
                    Cast(order[1], int.Parse(order[2]), new Vector2(Number(order[3]), Number(order[4])), int.Parse(order[5]) is var cut && cut > 0 ? cut : Uncut, order[6]);
                    break;
                case FireBoomerangs:
                    if (isNew) AwaitBoomerang();
                    WatchBoomerang(true);
                    if (_boomerangAt == null) Answer(order, Ready);
                    break;
                case Nap:
                    if (isNew) LaneLink.Nap(int.Parse(order[2]));
                    break;
                case Count:
                    if (order[2] == Knights && isNew && (_stutters || _dead)) SaysKnightNotes("");
                    if (order[2] == StormPaced && _cells.Values.Sum() < SwordsOfAStorm) break; // no answer: some are missing
                    if (order[2] == Storm && !LetsGo(isNew, order)) break;
                    if (order[2] == StormStone && !HasBroken(isNew)) break;
                    if (order[2] == StormAgain && _cells.Values.Sum() < SwordsOfAStorm) break; // no answer: some are missing
                    if (order[2] == FireBoomerangs)
                    {
                        WatchBoomerang(true);
                        if (_boomerangAt != null || isNew) Answer(order, BoomerangText());
                        break;
                    }
                    Answer(order, order[2] == Fan ? $"{_bolts},{_goneOut},{_late},{(_streamed ? 1 : 0)}"
                        : order[2] == Archers ? (_archersDid.Count == 0 ? "none" : string.Join(",", _archersDid.ToArray())) + (_archersLate ? ";" + _wordsHeld : "")
                        : order[2] == Orbs || order[2] == Mages || order[2] == Lancers || order[2] == Stands ? EndedText()
                        : order[2] == Ring ? RingText(int.Parse(order[3]))
                        : order[2] == RingPushed ? PushedRingText(int.Parse(order[3]), new Vector2(Number(order[4]), Number(order[5])))
                        : order[2] == Dragon ? $"{_dragonHunts}:{_dragonAfterMs}"
                        : order[2] == Wanders ? DragonText()
                        : order[2] == Splash ? BurstText()
                        : order[2] == PastEnd || order[2] == LastCry || order[2] == MidCry ? EndText()
                        : order[2] == Storm ? LetGoText()
                        : order[2] == StormStone ? $"saw {_swordsSeen}, {SwordsLeft} left"
                        : order[2] == StormAgain ? CellsText()
                        : order[2] == StormPaced ? PaceText()
                        : IsGap(order[2]) ? RowText()
                        : order[2] == Boulders ? PuffsText()
                        : order[2] == Vines || order[2] == Waves ? Taken()
                        : order[2] == Aura ? Text(AuraStruck.x) + ":" + Text(AuraStruck.y) + ":" + (_auraSaw ? 1 : 0)
                        : order[2] == Bomb ? (_burst is Vector2 it ? $"{Text(it.x)}:{Text(it.y)}:{(_bombHunts ? "hunts" : "nobody")}:{Text(Vector2.Distance(_bombFrom, _bombWas))}:{(_byWord ? "told" : "alone")}:{(_bombFormed ? "formed" : "unformed")}:{(_bombInTime ? "in-its-time" : "before-its-time")}" : "none")
                        : order[2] == WeaponOver ? (_burst is Vector2 end ? $"{Text(end.x)}:{Text(end.y)}:{Text(_weaponWay.x)}:{Text(_weaponWay.y)}" : "none")
                        : order[2] == Weapon ? (_burst is Vector2 burst ? Text(burst.x) + ":" + Text(burst.y) : "none")
                        : _strikes.Count == 0 ? "none" : StrikesText());
                    break;
            }
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
