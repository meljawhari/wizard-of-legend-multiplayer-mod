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
    // arcana-meets-1 to -3, arcana-meets-versus-1 to -3 (2 instances): the arcana that go on in another way once they have met somebody (ArcanaMeets),
    // cast by each wizard at a knight, or at the other wizard. On one screen they meet nobody by themselves (ArcanaMeets.Blind):
    //   guest-misses-<what>-<caster>  the host's meets its target; the guest's must meet the same one after the host's word
    //   host-misses-<what>-<caster>   only the guest's meets; it must not be told of any, and what lasts must be taken back
    // Babylon Scales: the wizard's cooldown must be as long on both screens afterwards. Without ArcanaMeets they are two seconds apart.
    // Without the fix: in ArcanaMeets.cs, Hear, begin with "return;": every guest-misses-* fails. In Network/MeetingBook.cs, Unsaid, the
    // same: host-misses-* of all that must be taken back fail (TakenBack and FliesOn below): the Cupid arrow, the scales, the pillars of
    // Chaos Cluster, Earth Drill, the rock of Earth Rebound, the bomb, the whirl, the pool and the marks that a touch leaves, and the balls that
    // stop or slow down at whom they meet. Those must also be somewhere else then, as one is that has met nobody, and fly on from there
    // (without the line with flagForReset in TouchUndo.GoOn both VacuumFlame steps fail: it ended where it was put).
    // host-misses-HeroicLeap-* and -FlamePunch-*: the leap that follows must also land where the host's does. Without LeapPlaces.Hear (return at once) it lands where the touch was.
    // An Earth Wheel, an Ion Spike and the like: without its case in ArcanaMeets.TakeBack its host-misses fails. A Flame Trap, the trap of the
    // Air Trap Dash and the swords of Sword Storm wait for the word: without that (Waits in ArcanaMeets) theirs says that it did not wait.
    // host-misses-LightningSword-*: the swords must go without the burst of lightning that each ends with. Without the line with QuietEnds in TouchUndo.Unsummon: they do not.
    // guest-misses-Tendril-* and host-misses-Tendril-*: its hold, the ten blows after the touch, is on the target on both screens or on none. Without the line with
    // CreepingTendril in EnemyStatusSync.Patch the guest's has it alone in host-misses; without StatusKind.Tendril in KindOf nobody but the host has it in guest-misses.
    // With 200 ms of delay (-LatencyMs 200) the own Tele Strike is over when the word comes, and must be taken up again.
    //   guest-hears-late-<what>-<caster>  and -upgraded: the host's word comes two seconds late, when the cast is over on the guest. What
    //                                 follows and hurts must still come there: an attack of that arcana, after the word (LateMeets).
    //                                 Current Burst: its ball is over by then. Without LateBursts.Show (return false) no lightning comes
    //   guest-hears-late-busy-TeleStrike-<caster>  the same, and the wizard is at something else by then, so the cast is not taken up again: the strikes are made up for
    //                                 (the first one's streak begins where the host's does: with cast.Place in LateMeets.Strikes 3.6 units further on)
    //                                 without it (LateMeets.Strikes), and each slashes from the side from which the host's does. Without InReach.AsStrikeOf and AsInUse there, other sides
    //   guest-hears-at-end-<what>-<caster>  Water Ball as the signature, Boulder, Charged Arrow, Chaos Ball, Chaos Pillar, Chaos Beam, Chaos Circle and Chaos Lunge: the guest's has met nobody and
    //                                 has just ended when the word comes. What follows a touch must still come there. Without
    //                                 LateBursts.Show (return -1) they fail. Water Ball also without IsOver in FollowThing: the ball that bursts on at the wall takes the word
    //   guest-hears-at-end-Falcon-<caster>  and -signature: a Wind Falcon reaches the wall 0.5 s after its cast. As many as on the host must dive at the target then, from where the host's met it: itself, or the
    //                                 signature's five. Those that it calls at the wall dive at nobody. -timed-...-signature: its time is over in the air, before the wall, and it calls none
    //                                 by itself. Without FalconSpent in LateBursts all three fail
    //   guest-hears-at-end-beside-ChaosPillar-<caster>  the same, and another pillar 0.8 units away has met the same one on the guest. Without
    //                                 Closest.Reach in FollowThing (beside = kind.Beside) that one takes the word and nothing follows
    //   guest-hears-at-end-number-<what>-<caster>  Chaos Pillar, Chaos Beam, Chaos Circle: the same, and that other one stands at the very place: only
    //                                 the number tells them apart. Without it (Closest.Between: return places, or HasNumber in TargetCaughtWire.cs
    //                                 without that one) the other one takes the word
    //   guest-nobody-first-<what>-<caster>  Tele Strike and Blazing Blitz: the host's meets nobody, and the guest's touches somebody only after the word of that. It goes past.
    //                                 Without MeetingBook.GoesPast (return false) they fail with a "touch" on the guest.
    //   guest-word-first-<what>-<caster>  for those that do something for each one they meet: on the guest the host's word is done before
    //                                 the own touch, which must then add nothing: no second bomb, no bolt more, no two seconds more.
    //                                 Without MeetingBook.WasDone (return false) they fail with a "touch" on the guest.
    //   guest-elsewhere-<what>-<caster>  for those that stay where they meet somebody: both screens' meet the target, the host's by its word
    //                                 three units further on. The guest's must go there, wherever it had met it itself (WordPlaces). Without MetElsewhere in FollowThing they fail.
    //   guest-flies-as-long-WaterBall-<caster>  as guest-misses, and the word comes 0.15 s late: the guest's ball is past its target and is put back there. From the touch on it must fly
    //                                 as long as the host's. Without FliesAsLong in ArcanaMeets.FollowThing 0.15 s less
    //   guest-rocks-late-ReboundRock-<caster>  on the guest the cast of Earth Rebound stands for 0.2 s, so the host's word about each of its rocks is here before that rock. As many
    //                                 must burst there as the wizard lands as on the host. Without ReboundRock in MeetingBook.HasOwnNumber the first rock takes the words of the others
    //   guest-rocks-at-once-ReboundRock-<caster>  as guest-rocks-late, and no rock touches anybody by itself on the guest, and the scene is searched right before each is thrown: each must do as the word says at most three pictures after it has appeared.
    //                                 Without ArcanaMeets.ThingIsHere 0.1 s later, and the wizard leaps and lands so much too late
    //   guest-misses-at-part-ChaosBall-<caster>  as guest-misses, and one of the five small balls around the guest's is nearer to the host's
    //                                 place than the ball itself. Without "begun" in its line of the table the stage of ArcanaMeets fails.
    //   guest-misses-there-Falcon-<caster>  the signature's Wind Falcon: as guest-misses, and the host's word is read when the guest's falcon is where the host's touched and has touched nobody yet. It must
    //                                 call its five there. In versus it ended first, by the word of its end: with TellEnd for a WindFalcon in PropSync.HasTouched both in versus fail. In co-op nobody tells of that end
    //   guest-hears-before-burst-ShieldCharge-<caster>  the guest's has met nobody and dashed to its end, and the word comes before its shield bursts. It bursts where the
    //                                 host's does. Without LateMeets.BurstsThere (return false) the word is dropped ("over") and it bursts a unit further on
    //   guest-meets-other-LightningSword-<caster>  both screens' meet the target, and on the guest the host's word names another one, the caster: the
    //                                 swords that circle there must go for that one. Without SwordsGoFor in FollowThing (aimed = 0) it fails
    //                                 A friend's sword does nothing at its own touch and goes for that one from the beginning. Without copiesWait in its line of the table -host fails
    //   guest-told-of-other-LightningSword-guest  the same, and the guest's touches its target when the word is here and not followed yet: the swords come around the
    //                                 other one at once. Without IsMeantForAnother in ArcanaMeets.Meets -guest fails with a "touch"
    //   guest-meets-other-<what>-<caster>  Blazing Blitz, Heroic Leap, Tornado Kick, the rock of Earth Rebound: the same with a second knight, which the
    //                                 guest's must hold from then on. Without GoesOver in FollowCast and FollowThing (HeldTarget) all eight fail. Not in versus: a third
    //                                 one is needed
    //                                 Current Burst and Poison Bolas too, and in versus the word names their own wizard. Without their cases in HeldTarget.GoOver the lightning strikes at the
    //                                 first one, and the bolas glides there. A friend's bolas waits for the word as a friend's sword does: without copiesWait in its line of the table
    //                                 guest-meets-other-Bolas-host and host-misses-Bolas-host fail
    //   host-misses-<what>-host for Phantom Rogues, Piercing Shock, Chaos Ball, Bolt Claymore, Charged Arrow and Earth Wheel: a friend's does nothing at its own touch. Without copiesWait in
    //                                 their lines of the table all six fail ("did not wait"), as do guest-elsewhere-ChargedArrow-host and guest-meets-other-Rogue-host and -ChaosBall-host
    //   host-misses-CupidArrow-host the same, at an enemy and in versus at the own wizard, but by FriendShots: its cast hears of nobody before the host's word. Without the fix (FriendShots.MayStrike: leave out
    //                                 IsOwn(target)) the one in versus fails ("did not wait")
    //   guest-trades-places-CurrentBurst-<caster>  the signature's nine bolts: the host's word names another one than the guest's that met the target, so the two change places. A second word
    //                                 names the number that the first one had, and means the one that flies on now. Without Renumber in TradesPlaces it moves the first one, and bolts: stays 1
    //   guest-touch-counts-FrostSurf-guest  the guest's own board touches one that it cannot carry along, and the host's touches nobody. The guest's ride is over, so the host's must be too.
    //                                 Without HearOwners in ArcanaMeets.Tick the host's wizard rides on for more than a second
    //   guest-touch-refused-FrostSurf-guest  the guest says so of one that stands far behind it. The host's rides on. Without the gap in OwnTouchWire.Judge it ends there
    //                                 Phantom Rogues and Chaos Ball too: without their cases in HeldTarget.GoOver the rogue strikes at the first one, and the small balls fly to it
    //   guest-aims-aside-Rogue-<caster>  the guest's rogue turns 120 degrees to the side at both strikes, as one that met another one. Its slashes must go the way of the
    //                                 host's. Without RogueTurns.Hear (return at once) they do not. And the recording has to know of it: RogueWays.IsItsRecord with made >= the second turn, it does not.
    //                                 The first slash of the guest's own rogue is asked nothing: it is to be seen before the host's word can be there. The second must go right;
    //                                 without "first.IsLent" in Network/RogueWays.cs (return false there) it does not
    //   two-in-reach-VineTrap-<caster>  the target stands between the two halves of a Vine Wave, in reach of both. On the host only the vines below it touch, on the guest by themselves only those
    //                                 above. The same ones must close on both screens. Without the line of VineTrap in ArcanaMeets.FillTable the guest closes others
    //   Tele Strike, in every step where the word comes: its strikes begin where the host's do. Without StrikeFrom in ArcanaMeets.FollowCast guest-misses and guest-hears-late fail
    //   guest-target-gone-<what>-<caster>  Chaos Pillar, Chaos Beam, Chaos Circle and Wind Ball, co-op only: as guest-misses, and whom the host's met has died here already. It goes on
    //                                 all the same. Without MeetsWhom.AsksNobody in ArcanaMeets.Tick ("its target is unknown here") they fail
    //   target-dies-<what>-<caster>  Phantom Rogues and Freezing Lunge, co-op only: as guest-misses, and the touch kills. The word is handed over once the death is here (WordAfterDeath), and
    //                                 the guest's goes on at the body that lies there. With EntityOf in TargetCaughtSync.TargetOf the word is dropped
    //   target-is-dead-there-<what>-<caster>  Earth Drill, Blazing Blitz, Heroic Leap and Wind Ball, co-op only: the target has died on the host before the cast, and the guest, who knows it, still shows
    //                                 it alive, as while it finishes an attack (EnemyStateSync.TheDeadGoOn). The guest's must go past. Without IsDeadOnHost in ArcanaMeets.Meets it stops there
    //   guest-held-dies-<what>-<caster>  Blazing Blitz and Chaos Ball, co-op only (a third one is needed): as guest-meets-other, and the touch kills. The guest's holds a dead one as the word
    //                                 about the other knight comes, and must hold that one from then on. Without WaitsAtTheDead in ArcanaMeets the Blitz has ended by then, and without
    //                                 "isMain" in HeldTarget.GoOver the small balls fly straight on. In the Blitz's the guest's game stands still meanwhile, so the word is read after the patience, in the frame
    //                                 that ended it: without HostsWord.ReadAt the Blitz ends just before that
    //   guest-last-blow-BlazingBlitz-<caster>  co-op only: the target dies between two blows, and the guest knows at once that it has no health left and only 0.15 s later that it is dead.
    //                                 The host's makes no last blow then, and the guest's must not. Without AwaitsTheDeath in ArcanaMeets it does
    //   guest-meets-pot-<what>-<caster>  Wind Ball, Vacuum Flame and Water Ball, co-op only: an icicle stops the guest's, and there is none on the host. It is taken back and flies on.
    //                                 Without the ball in MeetsWhom.TellsOfPots nobody is told and it stays there
    //   guest-meets-pot-VacuumFlame-guest  in versus too: the guest's own flame ends at the icicle, its report ends the host's there, and so it must not fly on. Without EndedForItsPlayer in
    //                                 ArcanaMeets it is taken back and opens a second time
    //   host-meets-pot-WaterBall-<caster>  co-op only: the icicle stands on the host only. The guest's ball has to be over when the host's is. Without the ball in
    //                                 MeetsWhom.TellsOfPots the host tells nobody
    //   host-leaves-behind-first-HeroicLeap-<caster>  the same, and the host's words are here before the guest's own touch. Without StaysBehind in ArcanaMeets.FollowCast it carries it on
    //   host-leaves-behind-HeroicLeap-<caster>  both screens' meet the target, and on the host it cannot be moved. The guest's must let go of it. Without LeapsAlone in ArcanaMeets
    //                                 (return at once) it is carried through the air there, and host-misses-HeroicLeap-* fails without its case in TouchUndo.PutOut
    // Of the signature forms only these are here: the Water Ball, which shows something at each further hit, and in host-misses-*-signature
    // the small flames of the Vacuum Flame and the pool of the Poison Bolas.
    // arcana-meets-1 only: the twister of a wind mage, which stays at whom it meets. A wizard's own does not: it flies on.
    //   enemy-twister-meets    the host's meets a wizard; the guest's must meet the same one after the word
    //   enemy-twisters-each    three mages' fly at one wizard at the same time: each touches as often on the guest's screen as the same one of the host's. Without
    //                          the line of WindMageSummonTwister in AttackDice.Table: none has a number (playthrough-rush 2026-12-28_17-59-04, 320.7 s)
    //   enemy-bolas-meets      the same for an earth knight's Poison Bolas, which glides to whom it met, and for the ball of a frost summoner, which bursts on at him.
    //   enemy-ball-meets       enemy-arrow-meets: a wind archer's charged arrow, which stays and spins at him. All three in arcana-meets-versus-1 too. Without ArcanaMeets.IsOfAnEnemy there is no word about them, and the guest's met whom its own touched, or nobody (enemies-earth 2026-12-30_22-45-11, 38.1 s)
    //   enemy-arrow-at-once    the host's word about that arrow is here while the guest's is still on the bow, and the guest has just searched the scene: the arrow must do as the word says within
    //                          three pictures after it is let go, as a short flight is over soon. Without ArcanaMeets.LookAtOnce only 0.1 s later
    //   enemy-arrow-at-end     the word comes when the guest's arrow is over: its whirls of air must come there all the same. Without ArcanaMeets.CasterOf in LateBursts.CasterOf none
    //   enemy-twister-misses   the host's meets nobody (Blind); the guest's must not stay at anybody by itself
    // Three parts of each: every arcana, with all its steps, is in one of them (StepParts.Deal). A new line of the table falls into one by itself.
    [Scenario("arcana-meets-1", 1)]
    [Scenario("arcana-meets-2", 2)]
    [Scenario("arcana-meets-3", 3)]
    [Scenario("arcana-meets-versus-1", Versus1)]
    [Scenario("arcana-meets-versus-2", Versus1 + 1)]
    [Scenario("arcana-meets-versus-3", Versus1 + 2)]
    internal sealed class ArcanaMeetsProof : SweepSession, IAutoTestScenario
    {
        private sealed class Arcana
        {
            public Catcher By;
            public string Id = "";
            public float Away = 2.5f, HoldSec = 0.1f;
            public bool Marks = true; // the game keeps in mind that it met somebody
            public bool TakenBack;    // what only the guest's met
            public bool Many;         // it does something for each one it meets
            public bool Late;         // something that hurts follows, and only after a meeting
            public bool AtEnd;        // it shows something after a touch that must come too if the guest's has just ended
            public bool Signature;    // in that step
            public bool Trades;       // only guest-trades-places
            public bool There;        // only guest-misses-there
            public string? Only;      // only this step
            public bool Stays;        // a thing that strikes on for a while where it met somebody
            public bool Parts;        // smaller ones of the same type fly with it
            public bool FliesOn;      // one that only the guest's met goes on as if it had met nobody
            public float BackHoldSec; // in host-misses, if not HoldSec: with few blows it has burst before it can be taken back
            public bool Aims;         // what it calls goes for whom it met
            public bool Holds => HeldTarget.Holds(By); // it stays with the one that it met first
            public bool Waits;        // it strikes a while after the cast: the knight must not have walked away by then
            public bool ByWord;       // a guest's own touch does nothing before the word
            public bool Upgraded;     // only that form does something
            public bool CannotPush;   // it does something only at one that cannot be pushed
            public bool OnlyEnemies;  // it does nothing at a wizard, so versus has no step of it
            public bool AllSignature; // every step is with the signature: only that one does something
            public bool Moves => By == Catcher.Vine || By == Catcher.FlamePunch || By == Catcher.BlazingCombo || By == Catcher.FreezingLunge || By == Catcher.FlameWolf
                || By == Catcher.ShockWhip || By == Catcher.ShieldCharge || By == Catcher.FrostSurf || By == Catcher.HeroicLeap || By == Catcher.EarthRebound; // the host also says that it met nobody
            public bool Slides => By == Catcher.BlazingBlitz || By == Catcher.TeleStrike; // the same, and in host-misses the guest's must slide on at that word. Without SlidesOn in ArcanaMeets.HearNobody it strikes on
            public bool OnlyBack;     // only the step host-misses, and as the signature
            public bool Counts;       // only the step in which the owner's touch counts on the host
            public bool Lies;         // only the step in which the owner's word is not believed
            public float WordSec;     // in guest-misses the host's word comes so much later, when the cast has carried its wizard on
        }

        private static readonly Arcana[] All =
        {
            new Arcana { By = Catcher.PiercingShock, Id = "UsePiercingShock", Late = true, Many = true },
            new Arcana { By = Catcher.TeleStrike, Id = "TeleStrike", Late = true },
            new Arcana { By = Catcher.ShockWhip, Id = "UseShockWhip", Late = true, TakenBack = true },
            // Without moves: true in its line of ArcanaMeets.FillTable host-misses-EarthRebound-* fail: the guest's wizard flies all four units of the leap back.
            new Arcana { By = Catcher.EarthRebound, Id = "UseEarthRebound", Away = 2f, Late = true, TakenBack = true },
            // The guest's rocks have crumbled as the word comes. Without LateMeets.Lands guest-misses-ReboundRock-* fail.
            new Arcana { By = Catcher.ReboundRock, Id = "UseEarthRebound", Away = 2f, TakenBack = true, WordSec = 0.13f },
            new Arcana { By = Catcher.FlameWolf, Id = "UseFlameWolf" },
            new Arcana { By = Catcher.TornadoKick, Id = "UseTornadoKick", Late = true, TakenBack = true },
            new Arcana { By = Catcher.ShieldCharge, Id = "UseShieldCharge" },
            new Arcana { By = Catcher.ExplosiveCharge, Id = "UseExplosiveCharge", Marks = false, Late = true, Many = true, TakenBack = true },
            new Arcana { By = Catcher.EarthDrill, Id = "UseEarthDrill", Late = true, TakenBack = true },
            new Arcana { By = Catcher.FrostSurf, Id = "UseFrostSurf", Late = true }, // only at one that cannot be carried along, see Obey
            new Arcana { By = Catcher.BlazingBlitz, Id = "UseBlazingBlitz", Late = true },
            new Arcana { By = Catcher.HeroicLeap, Id = "UseHeroicLeap", TakenBack = true },
            new Arcana { By = Catcher.CupidArrow, Id = "UseMindControlCloud", Marks = false, TakenBack = true },
            new Arcana { By = Catcher.Boulder, Id = "UseExplodingBoulder", BackHoldSec = 0.8f, AtEnd = true, FliesOn = true },
            new Arcana { By = Catcher.WindBall, Id = "UseWindBall", HoldSec = 0.8f, Stays = true, FliesOn = true },
            new Arcana { By = Catcher.VacuumFlame, Id = "UseVacuumFlame", HoldSec = 0.8f, Stays = true, FliesOn = true },
            new Arcana { By = Catcher.VacuumFlame, Id = "UseVacuumFlame", HoldSec = 0.8f, FliesOn = true, OnlyBack = true, Signature = true },
            new Arcana { By = Catcher.ChargedArrow, Id = "AirChannelDash", Stays = true, AtEnd = true, FliesOn = true },
            new Arcana { By = Catcher.WaterBall, Id = "UseWaterBall", HoldSec = 0.8f, AtEnd = true, Signature = true, FliesOn = true },
            new Arcana { By = Catcher.WaterBall, Id = "UseWaterBall", HoldSec = 0.8f, FliesOn = true, OnlyBack = true, Signature = true },
            new Arcana { By = Catcher.CurrentBurst, Id = "UseCurrentBurst", Late = true, FliesOn = true },
            new Arcana { By = Catcher.ChaosBall, Id = "UseChaosBall", Parts = true, AtEnd = true },
            new Arcana { By = Catcher.ChaosPillar, Id = "UseChaosCluster", Away = 3.5f, TakenBack = true, AtEnd = true, Waits = true }, // where the cluster comes down
            // Without their lines in ArcanaMeets.FillTable all steps of these two fail; guest-hears-at-end also without BeamEnds and CircleEnds in LateBursts.
            new Arcana { By = Catcher.ChaosBeam, Id = "UseChaosBeam", TakenBack = true, AtEnd = true, Waits = true },
            new Arcana { By = Catcher.ChaosCircle, Id = "UseChaosWard", Away = 1.2f, TakenBack = true, AtEnd = true, Waits = true }, // the one that burns as the ward comes up
            new Arcana { By = Catcher.LightningSword, Id = "UseLightningSword", Away = 2f, Late = true, TakenBack = true, Aims = true },
            new Arcana { By = Catcher.LightningSword, Id = "UseLightningSword", Away = 2f, TakenBack = true, OnlyBack = true, Signature = true },
            new Arcana { By = Catcher.Rogue, Id = "UsePhantomRoguesBasic", Away = 1.5f },
            new Arcana { By = Catcher.Bolas, Id = "UsePoisonBolas", HoldSec = 0.8f, Marks = false, Many = true },
            new Arcana { By = Catcher.Bolas, Id = "UsePoisonBolas", HoldSec = 0.8f, Marks = false, TakenBack = true, OnlyBack = true, Signature = true },
            new Arcana { By = Catcher.Lunge, Id = "UseChaosLunge", Marks = false, TakenBack = true, Many = true, AtEnd = true },
            new Arcana { By = Catcher.ScalesHelp, Id = "UseBabylonScales", Away = 1.5f, TakenBack = true, Many = true },
            // Without their lines in ArcanaMeets.FillTable all steps of these nine fail.
            new Arcana { By = Catcher.IonSpike, Id = "UseIonSpike", Upgraded = true, TakenBack = true, Many = true, Waits = true },
            new Arcana { By = Catcher.FlameTrap, Id = "UseFlameTrap", Away = 1.2f, ByWord = true, Waits = true }, // the first trap lies there
            new Arcana { By = Catcher.Falcon, Id = "UseWindFalcon", FliesOn = true },
            new Arcana { By = Catcher.Falcon, Id = "UseWindFalcon", TakenBack = true, OnlyBack = true, Signature = true },
            new Arcana { By = Catcher.Tendril, Id = "UseCreepingTendril", Away = 1.5f, TakenBack = true, WordSec = 0.2f }, // its first one goes along with the wizard
            new Arcana { By = Catcher.DragonStomp, Id = "UseDragonStomp", TakenBack = true, CannotPush = true }, // it touches the same one twice, so no guest-word-first
            new Arcana { By = Catcher.EarthWheel, Id = "UseEarthWheel", TakenBack = true },
            new Arcana { By = Catcher.Claymore, Id = "ShootBoltClaymore" },
            new Arcana { By = Catcher.AirTrap, Id = "AirTrapDash", Away = 5f, ByWord = true, Waits = true }, // where the dash ends
            new Arcana { By = Catcher.StormSword, Id = "SummonSwordStorm", Away = 1.2f, ByWord = true, Waits = true }, // the first strike is the last, see the constructor
            // Without their lines in ArcanaMeets.FillTable all steps of these four fail. Flame Punch also without LeapsShortAgain: the leap back is still the
            // long one of the step before. A Vine Jump's guest-hears-late also without LeapsLate, and host-misses-Vine-host without copiesWait.
            new Arcana { By = Catcher.FlamePunch, Id = "UseFlamePunch", OnlyEnemies = true, CannotPush = true },
            new Arcana { By = Catcher.Vine, Id = "UseVineJump", Marks = false, Late = true },
            new Arcana { By = Catcher.BlazingCombo, Id = "UseBlazingCombo", TakenBack = true, CannotPush = true },
            new Arcana { By = Catcher.FreezingLunge, Id = "FreezingLunge", Signature = true, AllSignature = true },
            // At the end, so that no other row changes its part.
            new Arcana { By = Catcher.FrostSurf, Id = "UseFrostSurf", Counts = true },
            new Arcana { By = Catcher.FrostSurf, Id = "UseFrostSurf", Away = -3f, Lies = true }, // behind its back
            new Arcana { By = Catcher.CurrentBurst, Id = "UseCurrentBurst", Trades = true, Signature = true, AllSignature = true },
            new Arcana { By = Catcher.VineTrap, Id = "UseVineWave", Away = 1.4f, ByWord = true, Waits = true }, // the first two vines come up beside it
            new Arcana { By = Catcher.Falcon, Id = "UseWindFalcon", There = true, Signature = true, AllSignature = true },
            new Arcana { By = Catcher.Falcon, Id = "UseWindFalcon", Only = HearsAtEnd },
            new Arcana { By = Catcher.Falcon, Id = "UseWindFalcon", Only = HearsAtEnd, Signature = true },
            new Arcana { By = Catcher.Falcon, Id = "UseWindFalcon", Only = EndTimed, Signature = true },
        };

        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string TwisterMeets = "enemy-twister-meets", TwisterMisses = "enemy-twister-misses", TwistersEach = "enemy-twisters-each", BolasMeets = "enemy-bolas-meets", BallMeets = "enemy-ball-meets", ArrowMeets = "enemy-arrow-meets",
            ArrowAtOnce = "enemy-arrow-at-once", ArrowAtEnd = "enemy-arrow-at-end";
        private static readonly string[] TwisterSteps = { TwisterMeets, TwisterMisses, TwistersEach, BolasMeets, BallMeets, ArrowAtOnce, ArrowAtEnd, ArrowMeets };
        private Type _thrown = typeof(Twister); // what the enemy of this step throws
        private Catcher Thrown => _thrown == typeof(PoisonBolasProjectile) ? Catcher.Bolas : _thrown == typeof(WaterBallProjectile) ? Catcher.WaterBall : _thrown == typeof(WindArcherChargedArrow) ? Catcher.ChargedArrow : Catcher.Twister;
        private static Type ThrownIn(string who) => who == BolasMeets ? typeof(PoisonBolasProjectile) : who == BallMeets ? typeof(WaterBallProjectile) : IsArrow(who) ? typeof(WindArcherChargedArrow) : typeof(Twister);
        private static bool IsArrow(string who) => who == ArrowMeets || who == ArrowAtOnce || who == ArrowAtEnd;

        // enemy-arrow-at-once, on the guest: whether the host's word was here as the arrow left the bow, and how many pictures later the arrow did as the word says.
        private const int AtOncePictures = 3;
        private static bool _looksBefore, _wordWasHere;
        private static int _leftBowIn = -1, _followedAfter = -1;

        // The worst moment: the scene was searched right before the arrow could be found.
        private static void LeavesBow()
        {
            if (!_looksBefore || _leftBowIn >= 0) return;
            _wordWasHere = ArcanaMeets.WordIsHere(Catcher.ChargedArrow, TargetCaught.Enemy);
            _leftBowIn = Time.frameCount;
            ArcanaMeets.HasLooked(Catcher.ChargedArrow);
        }

        private static void Whirls()
        {
            if (_leftBowIn >= 0 && _followedAfter < 0) _followedAfter = Time.frameCount - _leftBowIn;
        }

        private static readonly AccessTools.FieldRef<Twister, int> TwisterHits = AccessTools.FieldRefAccess<Twister, int>("hitCount");
        private readonly SortedDictionary<int, int> _hitsOfEach = new SortedDictionary<int, int>(); // by the twister's number, the most seen
        private const float GoneSec = 8f;
        private const float SummonSec = 4f;   // the mage's windup and the flight
        private const string LeavesBehind = "host-leaves-behind", LeavesFirst = "host-leaves-behind-first", GuestMisses = "guest-misses", BeforeBurst = "guest-hears-before-burst", TradesPlaces = "guest-trades-places", HostMisses = "host-misses", NobodyFirst = "guest-nobody-first", GuestLate = "guest-hears-late", LateUpgraded = "guest-hears-late-upgraded", LateBusy = "guest-hears-late-busy", HearsAtEnd = "guest-hears-at-end", EndBeside = "guest-hears-at-end-beside", EndThere = "guest-hears-at-end-number", EndTimed = "guest-hears-at-end-timed", WordFirst = "guest-word-first", MeetsOther = "guest-meets-other", HeldDies = "guest-held-dies", LastBlow = "guest-last-blow", ToldFirst = "guest-told-of-other", Elsewhere = "guest-elsewhere", TargetGone = "guest-target-gone", TargetDies = "target-dies", DeadThere = "target-is-dead-there", PotHere = "guest-meets-pot", AtPart = "guest-misses-at-part", RocksLate = "guest-rocks-late", RocksAtOnce = "guest-rocks-at-once", TouchCounts = "guest-touch-counts", TouchRefused = "guest-touch-refused", CastSeen = "cast", RestsAnew = "guest-rests-anew", RestedAnew = "guest-rested-anew";
        private const float ReadySec = 10f, AppearSec = 8f, FlightSec = 2.5f, KnightThereSec = 0.1f, DeadThereSec = 0.4f, StandsSec = 0.2f, RetrySec = 1f, AnswerSec = 0.1f, LateSec = 2f, BesideBy = 3f, PillarBeside = 0.8f;
        private const float SameSec = 0.7f, TooShortSec = 0.5f; // of a cooldown

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("ArcanaMeets", true, 0);
        internal const int Parts = 3;
        private const string HostPot = "host-meets-pot", FliesAsLong = "guest-flies-as-long"; // the ball is past its target when the word comes, and is put back there
        private const float PastSec = 0.15f, SameFlightMs = 60f;
        private const int Versus1 = 101;
        private readonly bool _atWizard;
        private readonly int _part;
        private BossRoomEventHandler? _room;
        private bool _cast, _held;
        private int _button;
        private float _releaseAt, _pressAt, _answerAt, _holdSec;
        private CastId _before;
        private int _done;
        private bool _armed;      // this screen is ready for the step: its cooldowns and its log are of this step
        private float _standsSince; // both wizards at their places of the step, on this screen
        private bool _again;      // the step did not test anything
        private int _replays;     // steps that had to be done again
        private const int MostReplays = 3; // more: the arrangement of a step is wrong, not one dash of bad luck
        private bool _doingTwister;
        private int _twisters; // most at a time, on this screen
        private string _hurts = ""; // the arcana whose attack came on this screen after the host's word

        public ArcanaMeetsProof(IScenarioHost test, int part) : base(test, false)
        {
            _atWizard = part >= Versus1;
            _part = _atWizard ? part - Versus1 + 1 : part;
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            _late = -1;
            _bursts.Clear();
            ForgetRocks();
            // The game's rocks burst by the first one, those that LateMeets makes up for by the second.
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), "CreateBurst", new[] { typeof(Vector3), typeof(AttackInfo), typeof(float) }), postfix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(RockHasBurst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), "CreateBurst", new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float) }), postfix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(RockHasBurst)));
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), "Update"), prefix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(CastStands)));
            if (!test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), "CreateEarthRebound"), prefix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(RockComes)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthRebound), "Start"), postfix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(RockAppears)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthRebound), "OnTargetHit"), postfix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(RockSticks)));
            }
            F4Patches.Harmony.Patch(HarmonyLib.AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "SpawnNewTeleStrike"), prefix: new HarmonyLib.HarmonyMethod(typeof(ArcanaMeetsProof), nameof(Slashes)));
            if (!test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(WindArcherChargedArrow), "Release"), prefix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(LeavesBow)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), "CreateSpinEffect"), postfix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(Whirls)));
            }
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), "CheckCollision"), prefix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(VineStrikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VineTrap), "EntityEventHandler"), prefix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(VineTouches)) { priority = Priority.First }, postfix: new HarmonyMethod(typeof(ArcanaMeetsProof), nameof(VineTouched)));
            ArcanaMeets.MostStrikes.SetValue(null, 1); // one enemy alone is not struck seven times by one sword
        }

        // Those of this part; all of them if steps were asked for by name.
        private Arcana[] Mine()
        {
            var parts = StepParts.Deal(All.Select(a => StepsOf(a).Length).ToArray(), Parts);
            return All.Where((arcana, i) => (Test.OnlySome || parts[i] == _part) && !(_atWizard && arcana.OnlyEnemies)).ToArray();
        }

        private bool HasTwisters => Test.OnlySome || _part == 1;
        private static readonly string[] InVersus = { BolasMeets, BallMeets, ArrowAtOnce, ArrowAtEnd, ArrowMeets };
        private string[] EnemySteps => _atWizard ? InVersus : TwisterSteps;

        private static string NameOfStep(string who, Arcana arcana, int caster) => $"{who}-{arcana.By}-{NameOf(caster)}{(arcana.OnlyBack || arcana.Only != null && arcana.Signature ? "-signature" : "")}";

        // A friend's sword or bolas does nothing at its own touch. The word comes later than that touch and names another one.
        // A list of its own: a step that asked the mod which copies wait would pass without the wait.
        private static readonly Catcher[] CopiesThatWait = { Catcher.FrostSurf, Catcher.Bolas, Catcher.LightningSword, Catcher.Vine, Catcher.PiercingShock, Catcher.ChargedArrow, Catcher.ChaosBall, Catcher.Rogue,
            Catcher.WindBall, Catcher.VacuumFlame,
            Catcher.EarthWheel, Catcher.Claymore };
        private static bool CopyMustWait(Catcher by) => Array.IndexOf(CopiesThatWait, by) >= 0;
        private static bool IsCopyThatWaits(string who, Arcana arcana, int caster) => who == MeetsOther && caster == 0 && CopyMustWait(arcana.By);

        // Versus too, where the word names its own wizard.
        private static bool GoesOver(Arcana arcana) => arcana.By == Catcher.CurrentBurst || arcana.By == Catcher.Bolas;

        // The word of the owner is a guest's to say, and its own touch is never one that the host's missed.
        private static int[] CastersOf(string who, Arcana arcana) => who == TouchCounts || who == TouchRefused || who == ToldFirst || who == HeldDies && CopyMustWait(arcana.By) ? new[] { Guest } // a copy that waits holds nobody yet
            : who == HostMisses && OwnTouchWire.Counts(arcana.By) ? new[] { 0 } : new[] { 0, Guest };

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        private static int ButtonOf(Arcana arcana)
        {
            var skill = Own.skillsDict[arcana.Id];
            return skill.isBasic ? 0 : skill.isDash ? 1 : 2;
        }

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => AllFree);
            var mine = Mine();
            var missing = mine.Where(a => !Wizard(0).skillsDict.ContainsKey(a.Id)).ToArray();
            foreach (var arcana in missing) Test.Fail("arcana-exists", "no wizard of the game has " + arcana.Id);
            if (_atWizard)
            {
                GameController.TogglePvpMode(true); // the guest follows
                yield return Wait(1f);
            }
            foreach (var arcana in mine.Except(missing))
                foreach (int caster in new[] { 0, Guest })
                    foreach (string who in StepsOf(arcana))
                    {
                        if (Array.IndexOf(CastersOf(who, arcana), caster) < 0 || !Test.Wants(NameOfStep(who, arcana, caster))) continue;
                        for (int time = 0; time < Test.Times; time++)
                        {
                            yield return Step(who, arcana, caster, false);
                            if (_again) yield return Step(who, arcana, caster, true);
                        }
                    }
            if (HasTwisters)
                foreach (string who in EnemySteps)
                    yield return Only(who, () => TwisterStep(who));
            if (_atWizard) GameController.TogglePvpMode(false);
        }

        private IEnumerator TwisterStep(string who)
        {
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(0), middle + 6f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), middle + Vector2.left);
            var mages = new List<Enemy>(); // for "each" three close together, whose twisters fly at one wizard at the same time
            for (int i = 0; i < (who == TwistersEach ? 3 : 1); i++)
            {
                var one = Enemy.Spawn(who == BolasMeets ? "EarthKnight" : who == BallMeets ? "FrostSummoner" : IsArrow(who) ? "WindArcher" : "WindMage", middle + 2f * Vector2.right + 0.5f * i * Vector2.up, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(one); // only when it is told to
                one.health.deathProof.AddMod(_survive);
                mages.Add(one);
            }
            yield return Within(2f, () => mages.All(mage => EnemyStateSync.HasId(mage) && mage.fsm != null && mage.fsm.currentState != null));
            Order("arm", who, "0", "0");
            yield return Within(ReadySec, () => AllFree && GuestSays() == "ready");
            var problems = new List<string>();
            if (GuestSays() != "ready") problems.Add("the guest is not ready");
            float healthBefore = Wizard(0).health.CurrentHealthValue + Wizard(Guest).health.CurrentHealthValue;
            foreach (var mage in mages)
            {
                string state = AttackMeetsProof.StateOf(mage, who == BolasMeets ? typeof(EarthKnight.EarthKnightPoisonBolasState)
                    : who == BallMeets ? typeof(FrostSummoner.FrostSummonerAttackState) : IsArrow(who) ? typeof(WindArcher.WindArcherChargedArrowState) : typeof(WindMage.WindMageSummonTwister));
                if (state == "" || mage.UpdateTargetInfo(-1f, false) == null) problems.Add("the enemy has no such attack or no target");
                else mage.fsm.ChangeState(state, true);
            }
            yield return Wait(SummonSec);
            // All its hits, on both screens: they are counted.
            yield return Within(GoneSec, () => SceneThings.All(_thrown).Length == 0);
            yield return Wait(1f);
            Order("go", who, "0", "0");
            yield return Within(AppearSec, () => GuestSays().StartsWith(CastSeen, StringComparison.Ordinal));

            string here = who == TwistersEach ? EachReport() : TwisterReport(), there = GuestSays();
            string met = here.Split(' ').FirstOrDefault(e => e.StartsWith("touch:", StringComparison.Ordinal)) ?? "";
            if (who == TwisterMeets || Array.IndexOf(InVersus, who) >= 0)
            {
                bool struck = Wizard(0).health.CurrentHealthValue + Wizard(Guest).health.CurrentHealthValue < healthBefore;
                if (met == "") problems.Add(struck ? "no word came: the host's struck a wizard and told nobody of it" : "the host's met nobody, so nothing is tested");
                else if (who == ArrowAtEnd)
                {
                    // Its copy flew on and was over; the whirls come all the same, as many as the word brings.
                    string late = there.Split(' ').FirstOrDefault(e => e.StartsWith("late:" + met.Split(':')[1] + ":", StringComparison.Ordinal)) ?? "";
                    if (late == "" || late.EndsWith(":0", StringComparison.Ordinal)) problems.Add("no whirl of air came on the guest, whose arrow was over as the word came");
                }
                else if (!there.Contains(met.Replace("touch:", "word:"))) problems.Add("the guest's did not follow the host's");
                if (there.Contains("touch:")) problems.Add("the guest's met somebody by itself");
                // It goes out after so many touches, so the guest's must count the host's.
                int Count(string report, string how) => report.Split(' ').Count(e => e.StartsWith(how, StringComparison.Ordinal));
                if (Count(here, "touch:") != Count(there, who == ArrowAtEnd ? "late:" : "word:")) problems.Add("not as many touches as on the host");
            }
            else if (who == TwistersEach)
            {
                // Each goes out after so many touches of its own, so the word has to mean the same one.
                if (_hitsOfEach.Count != mages.Count || _hitsOfEach.ContainsKey(0)) problems.Add("not every twister has a number of its own");
                if (_hitsOfEach.Values.Count(hits => hits > 0) < 2) problems.Add("fewer than two met the wizard, so nothing is tested");
                if (here != there) problems.Add("the guest's did not touch as often, each for itself");
            }
            else if (met != "" || there != CastSeen) problems.Add("it met somebody");
            if (_twisters == 0) problems.Add("nothing was thrown on the host");
            if (who == ArrowAtOnce)
            {
                string[] took = (there.Split(' ').FirstOrDefault(e => e.StartsWith("took:", StringComparison.Ordinal)) ?? "took:none:-1").Split(':');
                int pictures = int.Parse(took[2], CultureInfo.InvariantCulture);
                if (took[1] != "here") problems.Add("the word was not here before the guest's arrow left the bow, so nothing is tested");
                else if (pictures < 0 || pictures > AtOncePictures) problems.Add($"the guest's arrow did as the word says {pictures} pictures after it left the bow, at most {AtOncePictures}");
            }
            string detail = $"{_twisters} on the host; host {here}; guest {there}";
            if (problems.Count == 0) Test.Pass(who, detail);
            else Test.Fail(who, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            Order("end", who, "0", "0");
            yield return Wait(0.3f);
            foreach (var mage in mages)
            {
                mage.health.deathProof.RemoveMod(_survive);
                if (mage != null) mage.health.TakeDamage(new AttackInfo { skillID = "ArcanaMeetsTest", damage = 99999 });
            }
            yield return Wait(1f);
        }

        private string EachReport() => (CastSeen + " " + string.Join(" ", _hitsOfEach.Select(one => $"{one.Key}:{one.Value}").ToArray())).TrimEnd();

        private void CountHitsOfEach()
        {
            foreach (var twister in SceneThings.All<Twister>())
            {
                int number = ArcanaMeets.SeedNumber(twister);
                _hitsOfEach.TryGetValue(number, out int most);
                _hitsOfEach[number] = Mathf.Max(most, TwisterHits(twister));
            }
        }

        private string TwisterReport() => (CastSeen + " " + string.Join(" ", (ArcanaMeets.Log ?? new List<ArcanaMeets.Entry>())
            .Where(e => e.By == Thrown).Select(e => $"{e.How}:{e.Target}:{e.Marked}").Take(12).ToArray())
            + (_looksBefore ? $" took:{(_leftBowIn < 0 ? "none" : _wordWasHere ? "here" : "later")}:{_followedAfter}" : "")).TrimEnd();

        // The orders of TwisterStep.
        private void ObeyTwister(string[] order, bool isNew)
        {
            if (order[1] == "arm")
            {
                if (!isNew) { Answer(order, "ready"); return; }
                _cast = false;
                _twisters = 0;
                _thrown = ThrownIn(order[2]);
                _hitsOfEach.Clear();
                _doingTwister = true;
                ArcanaMeets.Log = new List<ArcanaMeets.Entry>();
                ArcanaMeets.Blind = Test.IsHostRole && order[2] == TwisterMisses ? TargetCaught.Enemy : -1;
                ArcanaMeets.WordAtEnd = !Test.IsHostRole && order[2] == ArrowAtEnd;
                if (ArcanaMeets.WordAtEnd) Diagnostics.SyncRecorder.StepApart("the word about the arrow waits on this screen only, until the arrow is over");
                _looksBefore = !Test.IsHostRole && order[2] == ArrowAtOnce;
                _wordWasHere = false;
                _leftBowIn = _followedAfter = -1;
            }
            else if (order[1] == "go") Answer(order, order[2] == TwistersEach ? EachReport() : TwisterReport());
            else
            {
                _doingTwister = _looksBefore = ArcanaMeets.WordAtEnd = false;
                ArcanaMeets.Blind = -1;
            }
        }

        private string[] StepsOf(Arcana arcana) => StepsOf(arcana, _atWizard);

        // In versus there are two wizards: the one that casts, and the one that it meets.
        private static string[] StepsOf(Arcana arcana, bool atWizard) => arcana.Only != null ? new[] { arcana.Only } : arcana.OnlyBack ? new[] { HostMisses } : arcana.Counts ? new[] { TouchCounts } : arcana.Lies ? new[] { TouchRefused } : arcana.Trades ? new[] { TradesPlaces } : arcana.There ? new[] { MissesThere } : new[] { GuestMisses, HostMisses }
            .Concat(arcana.Late ? new[] { GuestLate, LateUpgraded } : new string[0])
            .Concat(arcana.By == Catcher.TeleStrike ? new[] { LateBusy } : new string[0])
            .Concat(arcana.AtEnd ? new[] { HearsAtEnd } : new string[0])
            .Concat(arcana.By == Catcher.ChaosPillar ? new[] { EndBeside } : new string[0])
            .Concat(arcana.By == Catcher.ChaosPillar || arcana.By == Catcher.ChaosBeam || arcana.By == Catcher.ChaosCircle ? new[] { EndThere } : new string[0])
            .Concat(arcana.By == Catcher.VineTrap ? new[] { TwoInReach } : new string[0])
            .Concat(arcana.By == Catcher.ShieldCharge ? new[] { BeforeBurst } : new string[0])
            .Concat(arcana.By == Catcher.ReboundRock ? new[] { RocksLate, RocksAtOnce } : new string[0])
            .Concat(arcana.By == Catcher.HeroicLeap ? new[] { LeavesBehind, LeavesFirst } : new string[0])
            .Concat(arcana.Many ? new[] { WordFirst } : new string[0])
            .Concat(arcana.By == Catcher.ScalesHelp ? new[] { RestsAnew, RestedAnew } : new string[0])
            .Concat(arcana.Slides ? new[] { NobodyFirst } : new string[0])
            .Concat(arcana.Stays ? new[] { Elsewhere } : new string[0])
            .Concat(arcana.Aims || arcana.Holds && !atWizard || GoesOver(arcana) ? new[] { MeetsOther } : new string[0])
            .Concat(arcana.Aims ? new[] { ToldFirst } : new string[0]) // a friend's copy waits for the word anyway: MeetsOther
            .Concat(arcana.Parts ? new[] { AtPart } : new string[0])
            .Concat(!atWizard && HeldTarget.LetsGoOfTheDead(arcana.By) ? new[] { HeldDies } : new string[0])
            .Concat(!atWizard && arcana.By == Catcher.BlazingBlitz ? new[] { LastBlow } : new string[0])
            .Concat(arcana.By == Catcher.Rogue ? new[] { AimsAside } : new string[0])
            .Concat(!atWizard && Array.IndexOf(AtTheGone, arcana.By) >= 0 ? new[] { TargetGone } : new string[0])
            .Concat(!atWizard && Array.IndexOf(AtTheDead, arcana.By) >= 0 ? new[] { TargetDies } : new string[0])
            .Concat(!atWizard && Array.IndexOf(PastTheDead, arcana.By) >= 0 ? new[] { DeadThere } : new string[0])
            .Concat(!atWizard && Array.IndexOf(AtPots, arcana.By) >= 0 || arcana.By == Catcher.VacuumFlame ? new[] { PotHere } : new string[0])
            .Concat(arcana.By == Catcher.WaterBall ? new[] { FliesAsLong } : new string[0])
            .Concat(!atWizard && arcana.By == Catcher.WaterBall ? new[] { HostPot } : new string[0])
            .ToArray();

        private static readonly Catcher[] AtTheGone = { Catcher.ChaosPillar, Catcher.ChaosBeam, Catcher.ChaosCircle, Catcher.WindBall }, AtPots = { Catcher.WindBall, Catcher.VacuumFlame, Catcher.WaterBall },
            AtTheDead = { Catcher.Rogue, Catcher.FreezingLunge }, PastTheDead = { Catcher.EarthDrill, Catcher.BlazingBlitz, Catcher.HeroicLeap, Catcher.WindBall };
        private GameObject? _pot;
        private bool _atPot; // in versus the other wizard stands aside then

        // The touch of this one ball marks it as used up, so the guest's report of the icicle ends the host's too.
        private static bool EndsTheHosts(Arcana arcana, int caster) => arcana.By == Catcher.VacuumFlame && caster == Guest;

        private static bool IsAtEnd(string who) => who == HearsAtEnd || who == EndBeside || who == EndThere || who == EndTimed;

        private static bool Leaves(string who) => who == LeavesBehind || who == LeavesFirst;

        private static bool IsLate(string who) => who == GuestLate || who == LateUpgraded || who == LateBusy;

        private Vector2 Middle => _room!.transform.Find("BossSpawnPosition").position;
        private Vector2 TargetPlace(Arcana arcana) => Middle + (arcana.Away - 1f) * Vector2.right;

        // On the host: a vine pulls him to itself, and on the guest he could be gone before the guest's own vine touches him.
        private void StandsFast(bool on, int slot)
        {
            if (!Test.IsHostRole || !_atWizard || on == _fast.HasValue) return;
            var body = Wizard(slot).rigidbody2D;
            if (on) _fast = body.constraints;
            body.constraints = on ? RigidbodyConstraints2D.FreezeAll : _fast!.Value;
            if (!on) _fast = null;
        }

        private RigidbodyConstraints2D? _fast;
        private Vector2 StartOf(int slot, int caster, Arcana arcana) =>
            slot == caster ? Middle + Vector2.left : _atWizard && !_atPot ? TargetPlace(arcana) : Middle + 6f * Vector2.left;
        private bool AtStart(int caster, Arcana arcana) =>
            new[] { 0, Guest }.All(slot => Vector2.Distance(Wizard(slot).transform.position, StartOf(slot, caster, arcana)) < 0.2f);

        // One that met nobody where it must tests nothing: once more, and then it counts. A dash covers four units in a frame at times.
        private IEnumerator Step(string who, Arcana arcana, int caster, bool isSecond)
        {
            _again = false;
            _armed = false;
            _atPot = who == PotHere;
            PlaceEverywhere(Wizard(caster), StartOf(caster, caster, arcana));
            PlaceEverywhere(Wizard(1 - caster), StartOf(1 - caster, caster, arcana));
            // The knight comes only when the wizards stand at their places on both screens. In arcana-meets 2026-12-28_10-32-38 the guest's copy was
            // on its way back there, was held up by the knight, and cast from behind it: its arrows began two units further on than the host's.
            string number = Array.IndexOf(All, arcana).ToString(), slot = caster.ToString();
            var problems = new List<string>();
            Order("arm", who, number, slot);
            yield return Within(ReadySec, () => FillMeter(arcana, caster, who) && _armed && Ready(arcana, caster, who) && GuestSays() == "ready");
            if (GuestSays() != "ready") problems.Add("the guest is not ready");
            Enemy? knight = null, beside = null;
            int target = 1 - caster, other = caster;
            if (who == PotHere || who == HostPot) target = caster; // so it is told: ArcanaMeets.Tell
            else if (!_atWizard)
            {
                knight = Enemy.Spawn("Knight", TargetPlace(arcana), Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight); // it does not strike
                if (who != TargetDies && who != HeldDies && who != LastBlow && who != DeadThere) knight.health.deathProof.AddMod(_survive);
                // It walks after the wizard, and a guest shows it a little late: a ball that comes after it from behind then meets it a unit
                // further on there. Where it matters that both meet at the same place, or that the host's meets at all, it stands.
                var body = knight.GetComponent<Rigidbody2D>();
                var free = body.constraints;
                body.constraints = RigidbodyConstraints2D.FreezeAll;
                yield return Within(2f, () => EnemyStateSync.HasId(knight));
                yield return Wait(KnightThereSec);
                // Only now: its first frame (Enemy.Start) fills its health up again. All target-dies-* of 2026-12-29_19-57-30 had a knight that the touch did not kill.
                if (who == TargetDies || who == HeldDies) knight.health.CurrentHealthValue = 1;
                if (who == LastBlow)
                {
                    _toDie = knight;
                    _healthThen = knight.health.CurrentHealthValue;
                }
                // Wherever the guest's own has to meet it, too: a guest's knight that walks is a little behind. In host-misses the Cupid arrow was gone
                // before it reached it, ended where the host's had hit (arcana-meets 2026-12-28_14-24-58, twice in a row).
                if (who != Elsewhere && who != MissesThere && who != HostMisses && who != NobodyFirst && who != WordFirst && who != MeetsOther && who != HeldDies && who != LastBlow && who != ToldFirst && who != AimsAside && !Leaves(who) && who != BeforeBurst && who != RocksLate && who != RocksAtOnce && who != TouchCounts && who != TouchRefused && who != TradesPlaces && !IsAtEnd(who) && !arcana.Waits) body.constraints = free;
                target = MeetingBook.KeyOf(TargetCaught.Enemy, (ushort)knight.GetComponent<EnemyNetId>().Id);
            }
            if ((who == MeetsOther && arcana.Holds && !IsCopyThatWaits(who, arcana, caster) || who == HeldDies) && !_atWizard)
            {
                // Out of the way of the cast: only the word names it.
                beside = Enemy.Spawn("Knight", TargetPlace(arcana) + OtherAside * Vector2.up, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(beside);
                beside.health.deathProof.AddMod(_survive);
                beside.GetComponent<Rigidbody2D>().constraints = RigidbodyConstraints2D.FreezeAll;
                yield return Within(2f, () => EnemyStateSync.HasId(beside));
                yield return Wait(KnightThereSec);
                other = MeetingBook.KeyOf(TargetCaught.Enemy, (ushort)beside.GetComponent<EnemyNetId>().Id);
            }
            if (who == DeadThere && knight != null)
            {
                // The death reaches the guest, which shows it no further, before the cast begins.
                knight.health.TakeDamage(new AttackInfo { skillID = "ArcanaMeetsTest", damage = 99999 });
                yield return Within(2f, () => knight == null || HeldTarget.IsDead(knight));
                yield return Wait(DeadThereSec);
            }
            // The scales help the wizards beside them.
            if (arcana.By == Catcher.ScalesHelp) target = caster;

            Order("go", who, number, slot);
            yield return Within(AppearSec, () => HasCast(arcana, caster) && GuestSays().StartsWith(CastSeen, StringComparison.Ordinal));
            yield return Wait(IsLate(who) || IsAtEnd(who) ? FlightSec + LateSec : FlightSec);

            string here = Report(arcana, caster, who == Elsewhere || who == MissesThere), there = GuestSays();
            if (!there.StartsWith(CastSeen, StringComparison.Ordinal)) problems.Add("the guest did not see the cast");
            bool hostMet = Has(here, "touch", target), guestMet = Has(there, "touch", target), told = Has(there, "word", target);
            if (who == TwoInReach)
            {
                string hosts = WordOf(here, Closed), guests = WordOf(there, Closed);
                if (hosts == "") problems.Add("no vine of the host closed, so nothing is tested");
                else if (WordOf(there, Touched) == "") problems.Add("no vine above the target touched it on the guest, so nothing is tested");
                else if (guests != hosts) problems.Add($"the vines at {(guests == "" ? "no place" : guests)} closed on the guest, on the host those at {hosts}");
            }
            else if (IsLate(who))
            {
                // Tele Strike is taken up again, and that is a "word".
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (!told && !Has(there, "late", target)) problems.Add("the guest did nothing at the late word");
                else if (!there.Contains(Hurts)) problems.Add("no attack of it came on the guest after the late word");
                else if (who == LateBusy)
                {
                    string ofHost = SidesIn(here), ofGuest = SidesIn(there);
                    if (told) problems.Add("the guest's was taken up again, so nothing is tested");
                    else if (ofHost.Length < FewSides) problems.Add($"the host's struck {ofHost.Length} times, so nothing is tested");
                    else if (ofGuest != ofHost) problems.Add($"the guest's strikes came from other sides: {ofGuest}, the host's {ofHost}");
                }
            }
            else if (IsAtEnd(who))
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (told) problems.Add("the guest's had not ended, so nothing is tested");
                else if (!Has(there, "late", target)) problems.Add("the guest did nothing at the word");
                else if (there.Split(' ').Any(e => e.StartsWith($"late:{target}:0", StringComparison.Ordinal))) problems.Add("nothing followed on the guest");
                if (arcana.By == Catcher.Falcon)
                {
                    int due = arcana.Signature ? Five : 1;
                    float hosts = Along(here, Falcons) ?? 0f, guests = Along(there, Falcons) ?? 0f;
                    if (hosts != due) problems.Add($"{hosts} falcons dived on the host and not {due}, so nothing is tested");
                    else if (guests != due) problems.Add($"{guests} of {due} falcons dived at the target on the guest");
                    else if (!(Along(here, DiveFrom) is float from) || !(Along(there, DiveFrom) is float its)) problems.Add("nobody saw where the falcons began, so nothing is tested");
                    else if (Mathf.Abs(from - its) > SameDive) problems.Add($"the falcons began to dive at x {Text(its)} on the guest, on the host at {Text(from)}");
                }
            }
            else if (who == RestsAnew || who == RestedAnew)
            {
                if (!hostMet) problems.Add("the host's helped nobody, so nothing is tested");
                else if (who == RestsAnew ? !told : !guestMet) problems.Add(who == RestsAnew ? "the guest's did not follow the host's" : "the guest's helped nobody itself, so nothing is tested");
                else if (!(Along(there, Lost) is float lost)) problems.Add("no other arcana rested on the guest, so nothing is tested");
                else if (Mathf.Abs(lost) > SameSec) problems.Add($"a cooldown that the host's scales never met was shortened by {Text(lost)} s on the guest");
            }
            else if (who == WordFirst)
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (!told) problems.Add("the guest's did not follow the host's");
                else if (!Has(there, "skip", target)) problems.Add("the guest's own touch did not come after the word");
                if (guestMet) problems.Add("it was done twice on the guest");
            }
            else if (who == NobodyFirst)
            {
                if (hostMet || told) problems.Add("the host's met somebody");
                else if (!guestMet && !Has(there, "past", target)) problems.Add("the guest's touch did not come after the word, so nothing is tested");
                else if (guestMet) problems.Add("the guest's struck on, though it was told before that the host's had gone past");
            }
            else if (who == ToldFirst || IsCopyThatWaits(who, arcana, caster))
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (guestMet) problems.Add("the guest's went for the one that it touched itself, and the host's met another one");
                else if (!Has(there, "waits", target)) problems.Add("the guest's touched nobody before it followed the word, so nothing is tested");
                else if (!Has(there, "word", other) && !Has(there, "late", other)) problems.Add("the guest's did not go for the one that the host's met");
                else if (who == MeetsOther && arcana.Holds && !there.Contains(HoldsIt + other)) problems.Add("the guest's holds the wrong one");
            }
            else if (who == MeetsOther)
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (!guestMet) problems.Add("the guest's met nobody, so nothing is tested");
                else if (Has(there, "burst", other)) problems.Add("the guest's had burst before the word came, so nothing is tested");
                else if (!Has(there, "aimed", other) || there.Contains($"aimed:{other}:0")) problems.Add(arcana.Holds ? "the guest's did not go over to the other one" : "the guest's swords did not go for the other one");
                else if (arcana.Holds && !there.Contains(HoldsIt + other)) problems.Add("the guest's holds the wrong one");
            }
            else if (who == LastBlow)
            {
                if (!hostMet || !guestMet) problems.Add($"{(hostMet ? "the guest's" : "the host's")} met nobody, so nothing is tested");
                else if (_toDie != null) problems.Add($"the host's struck it only {_blowsSeen} times, so it was not killed and nothing is tested");
                else if (here.Contains(LastSeen)) problems.Add("the host's made its last blow, so nothing is tested");
                else if (!there.Contains(DyingSeen)) problems.Add("the guest heard of the death as soon as of the health, so nothing is tested");
                else if (there.Contains(LastSeen)) problems.Add("the guest's made a last blow, the host's did not");
            }
            else if (who == HeldDies)
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (!guestMet) problems.Add("the guest's met nobody, so nothing is tested");
                else if (knight != null && knight.health.CurrentHealthValue > 0) problems.Add($"the touch did not kill it, it has {knight.health.CurrentHealthValue} health, so nothing is tested");
                else if (arcana.By == Catcher.BlazingBlitz && Has(there, "dead", target)) problems.Add("the word was read before the patience was over, so nothing is tested");
                else if (!Has(there, "dead", target) && !Has(there, "dead-late", target)) problems.Add("the one that the guest's held was not dead as the word came, so nothing is tested");
                else if (!Has(there, "aimed", other)) problems.Add("the guest's did not go over to the living one");
                else if (!there.Contains(HoldsIt + other)) problems.Add("the guest's holds the living one no more");
            }
            else if (who == TouchCounts)
            {
                float hosts = Along(here, Rode) ?? -1f, guests = Along(there, Rode) ?? -1f;
                if (!guestMet) problems.Add("the guest's met nobody, so nothing is tested");
                else if (!Has(here, "owner", target)) problems.Add("the guest's touch did not count on the host");
                // A board that touches somebody as it lands is over before the ride is seen.
                else if (Mathf.Abs(Mathf.Max(0f, hosts) - Mathf.Max(0f, guests)) > SameRide) problems.Add($"the host's rode for {Text(hosts)} s and the guest's for {Text(guests)}");
            }
            else if (who == TradesPlaces)
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (!Has(there, "traded", caster)) problems.Add("no two bolts changed places on the guest, so nothing is tested");
                else if (!there.Contains(Bolts + "2")) problems.Add("the second word was taken for the bolt that had met somebody already");
            }
            else if (who == MissesThere)
            {
                float hosts = Along(here, Falcons) ?? 0f, guests = Along(there, Falcons) ?? 0f;
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (hosts != Five) problems.Add($"the host's called {hosts} falcons, so nothing is tested");
                else if (guestMet) problems.Add("the guest's met somebody by itself, so nothing is tested");
                else if (guests != Five) problems.Add($"{guests} of {Five} falcons came on the guest");
                else if (!told) problems.Add("the guest's did not follow the host's");
                else if (WordPlaces.Wrong(here, there, target, 0f) is string wrong) problems.Add(wrong);
            }
            else if (who == TouchRefused)
            {
                float hosts = Along(here, Rode) ?? 0f;
                if (!there.Contains(Lied)) problems.Add("the guest said nothing, so nothing is tested");
                else if (Has(here, "owner", target) || hostMet) problems.Add("the host believed it");
                else if (!Has(here, "refused", target)) problems.Add("the host did not refuse it");
                else if (hosts < WholeRide) problems.Add($"the host's ride ended after {Text(hosts)} s");
            }
            else if (Leaves(who))
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (who == LeavesFirst && guestMet) problems.Add("the guest's touched before the host's word was there, so nothing is tested");
                else if (!guestMet && !told) problems.Add("the guest's met nobody, so nothing is tested"); // a copy that is behind goes past, and meets by the word
                else if (!Has(there, "alone", target)) problems.Add("the guest's carried it on: let go 0 times");
            }
            else if (who == AimsAside)
            {
                List<float> hosts = WaysOf(here), guests = WaysOf(there);
                if (!hostMet || hosts.Count != 2) problems.Add("the host's struck nobody twice, so nothing is tested");
                else if (!guestMet && !(told && caster == 0 && CopyMustWait(arcana.By)) || guests.Count != 2 || !there.Contains(Asides + "2")) problems.Add("the guest's struck nobody twice, so nothing is tested");
                else if (Enumerable.Range(caster == Guest ? 1 : 0, caster == Guest ? 1 : 2).Any(i => Mathf.Abs(Mathf.DeltaAngle(hosts[i], guests[i])) > SameWay)) problems.Add("the guest's struck another way than the host's");
                else if (there.Contains(Written + "0")) problems.Add("the recording does not know that the host's word turned the guest's");
            }
            else if (who == Elsewhere)
            {
                bool waits = caster == 0 && CopyMustWait(arcana.By);
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (waits && guestMet) problems.Add("the guest's did not wait for the word");
                else if (!waits && !guestMet) problems.Add("the guest's met nobody, so nothing is tested");
                else if (WordPlaces.Wrong(here, there, target, BesideBy) is string wrong) problems.Add(wrong);
            }
            else if (who == DeadThere)
            {
                if (hostMet || told) problems.Add("the host's met one that was dead, so nothing is tested");
                else if (guestMet) problems.Add("the guest's met one that it knew to be dead on the host");
                else if (!Has(there, "fallen", target)) problems.Add("the guest's touched nobody, so nothing is tested");
            }
            else if (who == PotHere && EndsTheHosts(arcana, caster))
            {
                if (!guestMet) problems.Add("the guest's met no pot, so nothing is tested");
                else if (!Has(here, "ended", target)) problems.Add("the host's did not end at its player's word, so nothing is tested");
                else if (Has(there, "back", target) || Has(there, "on", target)) problems.Add("it was taken back and opened a second time");
            }
            else if (who == PotHere)
            {
                if (hostMet || told) problems.Add("the host's met something, so nothing is tested");
                else if (!guestMet) problems.Add("the guest's met no pot, so nothing is tested");
                else if (!there.Contains($"back:{target}:0")) problems.Add("it was not taken back");
                else if (!there.Split(' ').Any(e => e.StartsWith($"on:{target}:", StringComparison.Ordinal) && !e.EndsWith(":0", StringComparison.Ordinal))) problems.Add("it did not fly on");
                else if (Has(there, "used", target)) problems.Add("it ended where it was put");
            }
            else if (who == HostPot)
            {
                if (_pot != null && _pot.GetComponent<Destructible>().health.CurrentHealthValue > 0) problems.Add("the host's met no pot, so nothing is tested");
                else if (!hostMet) problems.Add("the host told nobody of the pot");
                else if (!told) problems.Add("the guest's did not follow the host's");
                else if (there.Split(' ').Any(e => e.StartsWith($"word:{target}:0", StringComparison.Ordinal))) problems.Add("the guest's took no notice of the pot");
            }
            else if (who == BeforeBurst)
            {
                float apart = Along(here, Burst) is float hosts && Along(there, Burst) is float guests ? Mathf.Abs(hosts - guests) : -1f;
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (there.Contains($"over:{target}:0")) problems.Add("the guest's had burst before the word, so nothing is tested");
                else if (!told) problems.Add("the guest's did not follow the host's");
                if (hostMet && apart < 0f) problems.Add("a burst was not seen");
                else if (hostMet && apart > SameBurst) problems.Add($"the shield burst {Text(apart)} units from where the host's did");
            }
            else if (who == RocksLate)
            {
                float hosts = Along(here, Bursts) ?? 0f, guests = Along(there, Bursts) ?? 0f;
                if (hosts < LeastRocks) problems.Add($"{hosts} rocks burst on the host, at least {LeastRocks} must, so nothing is tested");
                else if (!there.Contains(StoodStill)) problems.Add("the guest's cast did not stand, so nothing is tested");
                else if (guests != hosts) problems.Add($"{guests} of {hosts} rocks burst on the guest as the wizard landed");
            }
            else if (who == RocksAtOnce)
            {
                float hosts = Along(here, Bursts) ?? 0f, stuck = Along(there, Stuck) ?? 0f, slowest = Along(there, SlowestRock) ?? 0f;
                if (hosts < LeastRocks) problems.Add($"{hosts} rocks burst on the host, at least {LeastRocks} must, so nothing is tested");
                else if (!there.Contains(StoodStill)) problems.Add("the guest's cast did not stand, so nothing is tested");
                else if (stuck < hosts) problems.Add($"{stuck} rocks on the guest did as the word says, {hosts} on the host");
                else if (slowest > MostRockFrames) problems.Add($"a rock on the guest did as the word says only {slowest} pictures after it had appeared, at most {MostRockFrames}");
            }
            else if (who == FliesAsLong)
            {
                float hosts = Along(here, $"left:{target}:") ?? -1f, guests = Along(there, $"left:{target}:") ?? -1f;
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (!told) problems.Add("the guest's did not follow the host's");
                else if (hosts <= SameFlightMs || guests < 0f) problems.Add($"{Text(hosts)} ms of its flight were left on the host, {Text(guests)} on the guest, so nothing is tested");
                else if (Mathf.Abs(hosts - guests) > SameFlightMs) problems.Add($"from the touch on it flies {Text(guests)} ms on the guest, {Text(hosts)} on the host");
            }
            else if (who == GuestMisses || who == AtPart || who == TargetGone || who == TargetDies)
            {
                if (!hostMet) problems.Add("the host's met nobody, so nothing is tested");
                else if (who == TargetDies && knight != null && knight.health.CurrentHealthValue > 0) problems.Add($"the touch did not kill it, it has {knight.health.CurrentHealthValue} health, so nothing is tested");
                else if (who == TargetDies && !Has(there, "fell", target)) problems.Add("the target did not die on the guest, so nothing is tested");
                else if (!told) problems.Add("the guest's did not follow the host's");
                else if (arcana.By == Catcher.ReboundRock && !there.Contains(Rocks)) problems.Add("no rock that had crumbled burst as the wizard landed");
                else if (who == AtPart && !there.Contains(NearPart)) problems.Add("no small ball was near on the guest, so nothing is tested");
                else if (arcana.Marks && there.Split(' ').Any(e => e.StartsWith($"word:{target}:0", StringComparison.Ordinal))) problems.Add("the guest's took no notice of its target");
            }
            else
            {
                bool waits = arcana.ByWord || caster == 0 && (CopyMustWait(arcana.By) || arcana.By == Catcher.CupidArrow); // that arrow: FriendShots, since 1009 at the own wizard too. No other here goes that way: the end of a shot in the table of ArcanaMeets is not told (PropSync.TellsEndOf), and this one stands there as its cast
                // One that touches instead of waiting has had its moment: that is the fault, not a miss.
                if (!guestMet && !(waits && Has(there, "waits", target))) problems.Add("the guest's met nobody, so nothing is tested");
                if (waits && guestMet) problems.Add("the guest's did not wait for the word");
                if (hostMet || told) problems.Add("the host's met somebody");
                if ((arcana.TakenBack || arcana.FliesOn) && guestMet && !there.Contains($"back:{target}:0")) problems.Add("it was not taken back");
                else if (arcana.By == Catcher.LightningSword && guestMet && !there.Contains(Quietly)) problems.Add("its swords went with a burst of lightning each");
                else if (arcana.FliesOn && guestMet && !there.Split(' ').Any(e => e.StartsWith($"on:{target}:", StringComparison.Ordinal) && !e.EndsWith(":0", StringComparison.Ordinal)))
                    problems.Add("it did not fly on");
                else if (Has(there, "used", target)) problems.Add("it ended where it was put");
            }
            if (arcana.By == Catcher.TeleStrike && hostMet && (told || Has(there, "late", target)))
            {
                float apart = Along(here, StrikesAt) is float hostsX && Along(there, StrikesAt) is float guestsX && Along(here, StrikesAtY) is float hostsY && Along(there, StrikesAtY) is float guestsY
                    ? Vector2.Distance(new Vector2(hostsX, hostsY), new Vector2(guestsX, guestsY)) : -1f;
                if (apart < 0f) problems.Add("the place of its strikes was not seen");
                else if (apart > SameStrikes) problems.Add($"it strikes {Text(apart)} units from where the host's does");
            }
            if (who == HostMisses && guestMet && arcana.Slides && !Has(there, "slid", target)) problems.Add("the guest's struck on while the host's slid");
            if (who == HostMisses && caster != 0 && guestMet && (arcana.Moves || arcana.Slides) && !Has(there, "nobody", TargetCaught.Nobody)) problems.Add("the host did not say that its own met nobody");
            if (arcana.By == Catcher.Tendril)
            {
                bool hostHeld = here.Contains(Hold), guestHeld = there.Contains(Hold);
                if (hostHeld != hostMet) problems.Add(hostMet ? "the host's gave no hold, so nothing is tested" : "the host's held somebody");
                else if (guestHeld != hostHeld) problems.Add(guestHeld ? "its hold is on the guest's screen only" : "its hold is on the host's screen only");
            }
            if (who == HostMisses && guestMet && !hostMet && (arcana.By == Catcher.HeroicLeap || arcana.By == Catcher.FlamePunch))
            {
                float apart = Along(here, Lands) is float hosts && Along(there, Lands) is float guests ? Mathf.Abs(hosts - guests) : -1f;
                if (apart < 0f) problems.Add("a leap was not seen");
                else if (apart > SameLanding) problems.Add($"its leap went {Text(apart)} units beside the host's");
            }
            if (who == HostMisses && guestMet && !hostMet && arcana.By == Catcher.EarthRebound)
            {
                float far = Along(there, Back) ?? 0f, on = Along(there, WentOn) ?? 0f;
                if (Along(here, Back) != null) problems.Add("the host's leapt back, so nothing is tested");
                else if (on > MostWentOn) problems.Add($"it leapt on for {Text(on)} units on the guest after the host's word, at most {Text(MostWentOn)}");
                else if (far > NearlyLanded) problems.Add($"it had leapt back {Text(far)} of 4 units before the word came, so nothing was tested");
            }
            if (arcana.By == Catcher.FlamePunch)
            {
                string back = hostMet ? LongLeap : ShortLeap;
                if (!here.Contains(back) || !(guestMet && !hostMet ? there.Contains(LongLeap) : there.Contains(back))) problems.Add("the leap back is not as long as it must be");
            }
            if (arcana.By == Catcher.ScalesHelp)
            {
                float a = Rest(here), b = Rest(there);
                if (Mathf.Max(a, b) < TooShortSec) problems.Add("the cooldown was over, so it tells nothing");
                else if (Mathf.Abs(a - b) > SameSec) problems.Add("the cooldowns differ");
            }
            string name = NameOfStep(who, arcana, caster), detail = $"target {target}; host {here}; guest {there}";
            _again = !isSecond && problems.Count == 1 && problems[0].EndsWith("so nothing is tested", StringComparison.Ordinal);
            if (_again)
            {
                _replays++;
                Plugin.Log.LogInfo($"[AUTOTEST] {name} once more: {problems[0]} ({detail})");
            }
            else if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            if (!_again) _done++;

            Order("end", who, number, slot);
            yield return Wait(0.3f);
            foreach (var one in new[] { knight, beside })
            {
                if (one == null || (who == TargetDies || who == HeldDies || who == LastBlow || who == DeadThere) && one.health.CurrentHealthValue <= 0) continue; // the touch has killed it
                one.health.deathProof.RemoveMod(_survive);
                one.health.TakeDamage(new AttackInfo { skillID = "ArcanaMeetsTest", damage = 99999 });
            }
            yield return Within(5f, () => AllFree);
            yield return Wait(1f);
        }

        private static bool Has(string report, string how, int target) =>
            report.Split(' ').Any(e => e.StartsWith($"{how}:{target}:", StringComparison.Ordinal));

        private static float Rest(string report)
        {
            string[] parts = report.Split(' ');
            return parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float rest) ? rest : 0f;
        }

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
            Watch();
            WatchLeapBack();
            WatchRide();
            if (_armed && ArcanaMeets.Log != null && ArcanaMeets.Log.FirstOrDefault(e => e.How == "traded") is var said && said.How != null) _bolts = Mathf.Max(_bolts, ArcanaMeets.BoltsThatMet(said.Caster));
            if (_doingTwister) _twisters = Mathf.Max(_twisters, SceneThings.All(_thrown).Length);
            if (_doingTwister) CountHitsOfEach();
        }

        private static bool Ready(Arcana arcana, int caster, string who) => AllFree
            && PlayerConfigSync.Is(Wizard(caster).assignedSkills[ButtonOf(arcana)], Form(arcana, who)) && (!IsSignature(arcana, who) || Wizard(caster).overdriveReady);

        private static bool IsSignature(Arcana arcana, string who) => arcana.Signature && (arcana.OnlyBack || arcana.AllSignature || IsAtEnd(who));

        private static RunArcana Form(Arcana arcana, string who)
        {
            bool signature = IsSignature(arcana, who);
            return new RunArcana { Id = arcana.Id, Upgraded = who == LateUpgraded || signature || arcana.Upgraded, Signature = signature };
        }

        // The meter is the host's to give.
        private static bool FillMeter(Arcana arcana, int caster, string who)
        {
            if (IsSignature(arcana, who)) Wizard(caster).OverdriveProgress = 100f;
            return true;
        }

        private bool HasCast(Arcana arcana, int caster) => !AttackDice.LastCast(caster, ButtonOf(arcana)).Equals(_before);

        // "cast", the rest of the cooldown, then what happened: how:target:mark
        // guest-rests-anew, guest-rested-anew: another arcana begins to rest on the guest only, as one that is cast just after the host's scales helped. In the first the guest's scales miss,
        // and the word comes later than any round trip; in the second they touch, and the game shortens all. Of the host's scales the word would come
        // before the guest's touch, so it is held back there too, but no longer than the guest waits for it (0.25 s).
        // It rests for its own time, as after a cast: with a longer one (8 s) the first step passed without the repair, for the age of a cooldown is counted from its own time.
        private const float RestWordSec = 0.5f, LeastRestSec = 3.5f, StillRestsSec = 0.8f;
        private const string Lost = "lost:";
        private Player.SkillState? _anew;
        private float _anewAt, _anewFor, _lost;

        private static Player.SkillState? RestAnew(Player wizard, int button)
        {
            Player.SkillState? longest = null;
            for (int i = 1; i < InputState.Skills; i++)
            {
                var other = PlayerStateSync.ArcanaAt(wizard, i);
                if (i == button || other == null || other.isUltimate || other.isChargeSkill || other.cooldownRef == null || other.cooldownRef.MaxTime < LeastRestSec) continue;
                if (longest == null || other.cooldownRef.MaxTime > longest.cooldownRef.MaxTime) longest = other;
            }
            if (longest == null) return null;
            Diagnostics.SyncRecorder.StepApart("a cooldown begins on this screen only, after the scales helped on the host");
            longest.StartCooldownTimer(-1f, false);
            return longest.cooldownRef.RemainingTime > 0f ? longest : null;
        }

        // The last look before it would end by itself counts: what was taken off and given back by then is not lost.
        private void WatchRest()
        {
            float since = Time.time - _anewAt;
            if (_anew != null && since < _anewFor - StillRestsSec) _lost = _anewFor - since - _anew.cooldownRef.RemainingTime;
        }

        private string Report(Arcana arcana, int caster, bool places)
        {
            if (!HasCast(arcana, caster)) return "waits";
            var cooldowns = Wizard(caster).cooldownManager.cooldowns;
            float rest = cooldowns.TryGetValue(arcana.Id, out var cooldown) ? cooldown.RemainingTime : 0f;
            var seen = (ArcanaMeets.Log ?? new List<ArcanaMeets.Entry>()).Where(e => e.By == arcana.By && e.Caster == caster)
                .Select(e => $"{e.How}:{e.Target}:{e.Marked}").Take(12);
            string lost = _anew != null ? $" {Lost}{Text(_lost)}" : "";
            return $"{CastSeen} {rest.ToString("F2", CultureInfo.InvariantCulture)} {string.Join(" ", seen.ToArray())}".TrimEnd() + lost + (_hurts == arcana.Id ? " " + Hurts : "") + (_holdSeen ? " " + Hold : "") + (_dyingSeen ? " " + DyingSeen : "") + (_lastSeen ? " " + LastSeen : "") + (ArcanaMeets.PartsNamed > 0 ? " " + NearPart : "")
                + (Wizard(caster).assignedSkills[ButtonOf(arcana)] is Player.UseFlamePunch punch ? " leap:" + LeapsBack(punch).ToString("F1", CultureInfo.InvariantCulture) : "")
                + (_closed.Count > 0 ? $" {Closed}{string.Join(",", _closed.OrderBy(place => place, StringComparer.Ordinal).ToArray())}" : "") + (_touchedAbove > 0 ? $" {Touched}{_touchedAbove}" : "")
                + (LateMeets.RocksMadeUpFor > 0 ? $" {Rocks}{LateMeets.RocksMadeUpFor}" : "")
                + (_bursts.Count > 0 ? $" {Bursts}{_bursts.Count}" : "") + (_stoodFrames > 0 ? $" {StoodStill}{_stoodFrames}" : "")
                + (_rocksStuck > 0 ? $" {Stuck}{_rocksStuck} {SlowestRock}{_slowestRock}" : "")
                + (_heldKey.HasValue ? " " + HoldsIt + _heldKey : "") + (_rode >= 0f ? $" {Rode}{Text(_rode)}" : "") + (_lied ? " " + Lied : "") + (_there || _dives ? $" {Falcons}{_falcons}" : "") + (_diveFrom is float dive ? $" {DiveFrom}{Text(dive)}" : "") + (_bolts > 0 ? $" {Bolts}{_bolts}" : "")
                 + (RogueTurns.Struck.Count > 0 ? $" {Strikes}{string.Join(",", RogueTurns.Struck.Select(Text).ToArray())} {Asides}{RogueTurns.Asides} {Written}{Diagnostics.TurnRecorder.WordsWritten}" : "") + (QuietEnds.Count > 0 ? $" {Quietly}{QuietEnds.Count}" : "")
                + (_strikesFrom is Vector2 from ? $" {StrikesAt}{Text(from.x)} {StrikesAtY}{Text(from.y)}" : "")
                + (_burstAt is float burst ? $" {Burst}{Text(burst)}" : "") + (LeapPlaces.Lands[caster] is Vector2 lands ? $" {Lands}{Text(lands.x)}" : "") + (_backBy >= 0f ? $" {Back}{Text(_backBy)} {WentOn}{Text(_backBy - _backAtWord)}" : "") + (places ? PlacesOf(arcana, caster) : "") + (_sides != "" ? " " + Sides + _sides : "");
        }

        // guest-misses-there. The word of the falcon's end is done as soon as the guest's is within 0.4 units of the host's place (ShotEnd), so this one is read in that very frame. The own wizard's falcon is ahead and
        // can be past it already: it is put back.
        private const string MissesThere = "guest-misses-there", Falcons = "falcons:";
        private const float FalconNear = 0.35f;
        private const int Five = 5;
        private static readonly AccessTools.FieldRef<WindFalcon, bool> IsCalled = AccessTools.FieldRefAccess<WindFalcon, bool>("skipInitialAirBurst");
        private static bool _wordRead;
        private bool _there;  // this step is that one
        private static bool IsCalledNow(WindFalcon falcon) => falcon.gameObject.activeInHierarchy && IsCalled(falcon);
        private int _falcons; // called on this screen, the most at a time
        // guest-hears-at-end, and -timed: those that dive, and where they were when they were first seen. At 36 units a second two pictures at 30 a second are 2.4 units; the wall is 11 from the target.
        private const string DiveFrom = "dive-from:";
        private const float SameDive = 3f, TimedSec = 0.3f; // by then it is 7 units on and past the target
        private bool _dives, _timed;
        private float? _diveFrom;
        private static readonly AccessTools.FieldRef<WindFalcon, bool> HasTarget = AccessTools.FieldRefAccess<WindFalcon, bool>("targetHit");

        private void WatchDives()
        {
            var all = SceneThings.All<WindFalcon>();
            if (_timed)
                foreach (var falcon in all)
                {
                    if (IsCalled(falcon) || falcon.flyTime == TimedSec) continue;
                    Diagnostics.SyncRecorder.StepApart("the first falcon flies for a shorter time on this screen only");
                    falcon.flyTime = TimedSec;
                    falcon.RefreshFlightTime(false);
                }
            var diving = all.Where(falcon => falcon.gameObject.activeInHierarchy && HasTarget(falcon)).ToList();
            if (diving.Count == 0) return;
            _falcons = Mathf.Max(_falcons, diving.Count);
            if (_diveFrom == null) _diveFrom = diving.Average(falcon => falcon.transform.position.x);
        }


        private static bool FalconWordWaits(TargetCaught word)
        {
            if (_wordRead || word.By != Catcher.Falcon) return false;
            var at = new Vector2(word.X, word.Y);
            foreach (var falcon in SceneThings.All<WindFalcon>())
            {
                if (IsCalled(falcon) || ArcanaMeets.CasterOf(falcon) != word.Caster || !Closest.Same(ArcanaMeets.SeedNumber(falcon), word.Thing)) continue;
                Vector2 left = at - (Vector2)falcon.transform.position;
                if (left.magnitude > FalconNear)
                {
                    if (Vector2.Dot(left, falcon.moveVector) > 0f) return true; // it is still to come there
                    Diagnostics.SyncRecorder.StepApart("the first falcon is put back to where the host's touched, on this screen only");
                    falcon.rigidbody2D.position = at;
                    falcon.transform.position = new Vector3(at.x, at.y, falcon.transform.position.z);
                }
                _wordRead = true;
                return false;
            }
            return true;
        }

        private const string TwoInReach = "two-in-reach", Closed = "closed:", Touched = "touched-above:";
        private static bool _halves, _isHost;
        private static float _middleY;
        private static int _touchedAbove; // guest: by its own touch
        private static readonly List<string> _closed = new List<string>(); // where the vines stand that hold somebody, on this screen

        private static string WordOf(string said, string mark) => said.Split(' ').FirstOrDefault(word => word.StartsWith(mark, StringComparison.Ordinal))?.Substring(mark.Length) ?? "";

        // The host's touch with the lower half, a guest's by themselves with the upper one.
        private static bool VineTouches(VineTrap __instance, Entity __0)
        {
            if (!_halves || ArcanaMeets.IsByWord || __0 == null) return true;
            if (!_isHost) _touchedAbove++;
            return true;
        }

        // Before the strike and not only before the touch: whom one vine has struck the others of that cast strike no more (Attack.CheckAttackHistory), so the one that may touch
        // did nothing when the other one had come first (rehearsal 2026-12-31_23-37-25).
        private static bool VineStrikes(Attack __instance, ref bool __result)
        {
            if (!_halves || !(__instance.GetComponentInParent<VineTrap>() is VineTrap vine) || vine == null || vine.transform.position.y > _middleY != _isHost) return true;
            __result = false;
            return false;
        }

        private static void VineTouched(VineTrap __instance, Entity ___rootedEntity)
        {
            if (!_halves || ___rootedEntity == null) return;
            Vector2 at = __instance.transform.position;
            string place = at.x.ToString("F1", CultureInfo.InvariantCulture) + "/" + at.y.ToString("F1", CultureInfo.InvariantCulture);
            if (!_closed.Contains(place)) _closed.Add(place);
        }

        private static string PlacesOf(Arcana arcana, int caster) => string.Concat((ArcanaMeets.Log ?? new List<ArcanaMeets.Entry>())
            .Where(e => e.By == arcana.By && e.Caster == caster && (e.How == "touch" || e.How == "moved" || e.How == "word")).Take(12)
            .Select(e => " " + WordPlaces.Say(e.How == "touch" ? WordPlaces.Met : WordPlaces.Put, e.Target, e.At.x, e.At.y)).ToArray());

        // guest-rocks-late. On the host the rocks touch 0.09, 0.17 and 0.25 s after the cast began: all their words are here before the guest's second one.
        private const float RocksLateSec = 0.2f;
        private const int LeastRocks = 2;
        private const string Bursts = "bursts:", StoodStill = "stood:";
        private static readonly HashSet<EarthBurst> _bursts = new HashSet<EarthBurst>(); // on this screen, of the step
        private static int _late = -1;     // guest: the wizard whose cast stands
        private static float _standsUntil; // 0: it has not begun
        private static int _stoodFrames;

        // guest-rocks-at-once. A rock is found in the picture in which it begins or in the next one, and takes the word in the one after that.
        private const int MostRockFrames = 3;
        private const string Stuck = "stuck:", SlowestRock = "slowest-rock:";
        private static readonly Dictionary<int, int> _rockSince = new Dictionary<int, int>(); // guest: in which frame each rock of the step appeared
        private static int _rocksStuck, _slowestRock;

        private static void ForgetRocks()
        {
            _rockSince.Clear();
            _rocksStuck = _slowestRock = 0;
        }

        // By chance a look by the clock fell right after the rock, and the step passed without the repair (rehearsal of REBOUNDAHEADOFF, 2027-01-02, one of four).
        private static void RockComes()
        {
            if (_late >= 0) ArcanaMeets.LooksNow(Catcher.ReboundRock);
        }

        private static void RockAppears(EarthRebound __instance) => _rockSince[__instance.GetInstanceID()] = Time.frameCount;

        // Also after a touch that ArcanaMeets has held back: that one leaves the rock as it was.
        private static void RockSticks(EarthRebound __instance, bool ___targetHit)
        {
            int id = __instance.GetInstanceID();
            if (!___targetHit || !_rockSince.TryGetValue(id, out int since)) return;
            _rockSince.Remove(id);
            _rocksStuck++;
            _slowestRock = Mathf.Max(_slowestRock, Time.frameCount - since);
        }

        private static void RockHasBurst(EarthBurst __result)
        {
            if (__result != null) _bursts.Add(__result);
        }

        private static bool CastStands(Player.UseEarthRebound __instance)
        {
            if (_late < 0 || __instance.parent.playerID != _late) return true;
            if (_standsUntil == 0f)
            {
                _standsUntil = Time.time + RocksLateSec;
                Diagnostics.SyncRecorder.StepApart("the cast of Earth Rebound stands for a moment on this screen only");
            }
            if (Time.time >= _standsUntil) return true;
            _stoodFrames++;
            return false;
        }

        // Earth Rebound: how far its wizard flew back on this screen, as seen in each frame, and how much of that after the word that the host's met nobody. The whole leap has 4 units and 13 a
        // second. How far it is when the word comes is not the mod's to say: all three rocks miss here on the host, each flies on to its end before the next, and so the word came 0.12 to 0.21 s
        // after the leap began, 1.4 to 2.7 units (arcana-meets-1 2026-12-30_11-50-05; 1.6 in all was allowed). That the leap ends with the word is.
        private const string Back = "back-by:", WentOn = "went-on:";
        private const float MostWentOn = 0.5f, NearlyLanded = 3.7f; // two frames of the leap
        private float _backBy = -1f, _backAtWord; // -1: it did not leap
        private static readonly HarmonyLib.AccessTools.FieldRef<Player.UseEarthRebound, bool> LeapsNow = HarmonyLib.AccessTools.FieldRefAccess<Player.UseEarthRebound, bool>("jumpStarted");
        private static readonly HarmonyLib.AccessTools.FieldRef<Player.BaseJumpState, Vector2> LeaptFrom = HarmonyLib.AccessTools.FieldRefAccess<Player.BaseJumpState, Vector2>("startPosition");

        private void WatchLeapBack()
        {
            foreach (int slot in new[] { 0, Guest })
                if (_armed && Wizard(slot) is Player wizard && wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.UseEarthRebound rebound && LeapsNow(rebound))
                {
                    _backBy = Mathf.Max(_backBy, Vector2.Distance(LeaptFrom(rebound), wizard.transform.position));
                    if (ArcanaMeets.Log == null || !ArcanaMeets.Log.Any(e => e.By == Catcher.EarthRebound && e.How == "nobody")) _backAtWord = _backBy;
                }
        }

        // Frost Surf: how long the wizard rode on this screen, from its landing until it met somebody or its time was over (1.25 s).
        private const string Rode = "rode:", Lied = "lied";
        private const float SameRide = 0.35f; // the way of the word, half a round trip, and what the host waits for its copy
        private const float WholeRide = 1f;
        private float _rode = -1f; // -1: it did not ride
        private bool _lies, _lied;

        private void WatchRide()
        {
            if (!_armed) return;
            foreach (int slot in new[] { 0, Guest })
            {
                if (Wizard(slot) == null || Wizard(slot).fsm == null || !(Wizard(slot).fsm.currentState is Player.UseFrostSurf ride) || !ArcanaMeets.Rides(ride)) continue;
                _rode = _rode < 0f ? 0f : _rode + Time.deltaTime;
                if (!_lies || _lied || slot != NetManager.OwnSlot) continue;
                _lied = true;
                var knight = EnemyStateSync.SnapshotIds().FirstOrDefault(one => one.Value is Knight);
                Diagnostics.SyncRecorder.StepApart("this guest says that its board met somebody who stands far behind it");
                if (_atWizard) ArcanaMeets.SayOwnTouch(ride, 0, 0);
                else if (knight.Value != null) ArcanaMeets.SayOwnTouch(ride, TargetCaught.Enemy, (ushort)knight.Value.GetComponent<EnemyNetId>().Id);
                else _lied = false;
            }
        }

        // From which of four sides each strike of a Tele Strike slashes, on this screen since the step began.
        private const string Sides = "sides:";
        private const int FewSides = 3; // three alike by chance: once in 36
        private static readonly System.Reflection.FieldInfo SideOf = HarmonyLib.AccessTools.Field(HarmonyLib.AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars"), "animIndex");
        private static string _sides = "";

        private static void Slashes(object __0)
        {
            _sides += SideOf.GetValue(__0);
            if (_strikesFrom == null) _strikesFrom = (Vector2)StreakFrom.GetValue(__0);
        }

        private static string SidesIn(string report) => report.Split(' ').FirstOrDefault(e => e.StartsWith(Sides, StringComparison.Ordinal)) is string said ? said.Substring(Sides.Length) : "";

        private const string Rocks = "rocks:", Burst = "burst:", Lands = "lands:";
        private const string StrikesAt = "strikes-x:", StrikesAtY = "strikes-y:";
        private const float SameStrikes = 0.1f; // the word carries the place as it is
        private static readonly System.Reflection.FieldInfo StreakFrom = AccessTools.Field(AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars"), "lastPos");
        private static Vector2? _strikesFrom; // where the streak of the first strike began. Its state says where the dash ended, which strikes that are made up for do not use
        private const float SameLanding = 0.25f; // in 18 leaps of the trial of 2026-12-30 (00-34-37, 00-37-03) at most 0.01; a leap that began at the touch lands four to five units off
        private const float SameBurst = 0.4f; // it bursts 1.1 units further on by itself
        private float? _burstAt; // along the way of the cast

        private static string Text(float number) => number.ToString("F2", CultureInfo.InvariantCulture);

        private static float? Along(string report, string what) => report.Split(' ').FirstOrDefault(e => e.StartsWith(what, StringComparison.Ordinal)) is string said
            ? float.Parse(said.Substring(what.Length), CultureInfo.InvariantCulture) : (float?)null;

        private const string AimsAside = "guest-aims-aside", Strikes = "strikes:", Asides = "asides:", Written = "written:";
        private const float SameWay = 5f; // degrees

        private static List<float> WaysOf(string report) => (report.Split(' ').FirstOrDefault(e => e.StartsWith(Strikes, StringComparison.Ordinal)) ?? Strikes).Substring(Strikes.Length)
            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(e => float.Parse(e, CultureInfo.InvariantCulture)).ToList();

        private const string Quietly = "quiet:", HoldsIt = "holds:";
        private const float OtherAside = 4f, OtherWordSec = 0.15f, HeldSec = 0.1f, DeadSec = 0.18f; private const int NapMs = 320; // the news of the death is here by then, and the patience not over
        private const string Bolts = "bolts:";
        private int _bolts; // of one cast, how many sprang back at once after the second word
        private int? _heldKey; // whom the guest's holds after the host's word

        // The game makes the leap back of a Flame Punch longer once it has met somebody.
        private static readonly HarmonyLib.AccessTools.FieldRef<Player.UseFlamePunch, float> LeapsBack = HarmonyLib.AccessTools.FieldRefAccess<Player.UseFlamePunch, float>("jumpRange");
        private const string ShortLeap = "leap:2.5", LongLeap = "leap:4.0";

        private const string Hurts = "hurts", NearPart = "part", Hold = "hold";
        private bool _looksForBurst;
        private const string DyingSeen = "dying", LastSeen = "last-blow";
        private const float DeathSec = 0.15f; // longer than from one blow to the next
        private bool _dyingSeen, _lastSeen; // this screen's Blitz held one without health that was not dead yet; went to its last blow
        private Enemy? _toDie; // host
        private int _healthThen, _blowsSeen;

        private void WatchLastBlow()
        {
            foreach (int slot in new[] { 0, Guest })
                if (Wizard(slot)?.fsm?.currentState is Player.UseBlazingBlitz blitz)
                {
                    // The host's stream says it without health only if one of its messages falls into the one frame before the death: in the first rehearsal that was so for one caster and
                    // not for the other (2026-12-30_19-53-57). Here it always is.
                    if (EnemyStateSync.DeathLate > 0f && EnemyStateSync.HoldsADeath && HeldTarget.TargetOf(blitz) is Entity held && held != null && held.health.CurrentHealthValue > 0)
                        held.health.CurrentHealthValue = 0;
                    _dyingSeen |= HeldTarget.MetTheDying(blitz);
                    _lastSeen |= HeldTarget.IsAtItsLastBlow(blitz);
                }
            if (_toDie == null) return;
            int health = _toDie.health.CurrentHealthValue;
            if (health < _healthThen) _blowsSeen++;
            _healthThen = health;
            // Right after a blow: the next one is a tenth of a second away, and the host's Blitz has seen by then that it is dead.
            if (_blowsSeen < 2) return;
            _toDie.health.TakeDamage(new AttackInfo { skillID = "ArcanaMeetsTest", damage = 99999 });
            _toDie = null;
        }

        private bool _holdSeen; // of a Creeping Tendril, on a knight or a wizard of this screen

        // Late steps, on the guest: every frame, as some of these attacks are there for a moment only.
        private void Watch()
        {
            if (_armed) WatchLastBlow();
            if (_armed) WatchRest();
            if (_armed && _there) _falcons = Mathf.Max(_falcons, SceneThings.All<WindFalcon>().Count(IsCalledNow));
            if (_armed && _dives) WatchDives();
            if ((_there || _dives) && !Test.IsHostRole && _falcons > 0 && ArcanaMeets.Blind >= 0) // the five end at their last touch, as the host's do
            {
                ArcanaMeets.Blind = -1;
                Diagnostics.SyncRecorder.StepApart("the falcons of this screen touch by themselves again");
            }
            if (_armed && !_holdSeen)
                _holdSeen = new Entity[] { Wizard(0), Wizard(Guest) }.Concat(EnemyStateSync.SnapshotIds().Values.Cast<Entity>())
                    .Any(one => one != null && one.dotManager != null && one.dotManager.HasDot(Player.UseCreepingTendril.staticID));
            if (_armed && _looksForBurst && _burstAt == null)
                foreach (var burst in SceneThings.All<EarthBurst>())
                    if (burst.attack != null && burst.attack.atkInfo != null && burst.attack.atkInfo.skillID == "UseShieldCharge") _burstAt = burst.transform.position.x;
            // Each small ball waits for an eighth to half a second, by chance, before it asks whether its target lives. The word would come before most of them did.
            if (!Test.IsHostRole && ArcanaMeets.WordAtOther && ArcanaMeets.TouchHeldSec == DeadSec) HeldTarget.SetOutAtTheDead();
            if (ArcanaMeets.NapsAtTheDead && ArcanaMeets.NappedAt == 0f
                && new[] { Wizard(0), Wizard(Guest) }.Any(one => one?.fsm?.currentState is Player.UseBlazingBlitz blitz && HeldTarget.MetTheDead(blitz)))
            {
                ArcanaMeets.NappedAt = Time.time;
                LaneLink.Nap(NapMs);
            }
            // Frames after the word, not in the moment of it: the game could have gone back to the first one.
            if (!Test.IsHostRole && (_atWizard && ArcanaMeets.WordAtCaster || ArcanaMeets.NamesCaster) && HeldTarget.Held() is Player goesFor && goesFor != null) _heldKey = goesFor.playerID;
            if (!Test.IsHostRole && ArcanaMeets.WordAtOther && HeldTarget.Held() is Entity held && held != null && held.GetComponent<EnemyNetId>() is EnemyNetId its && its != null)
                _heldKey = MeetingBook.KeyOf(TargetCaught.Enemy, (ushort)its.Id);
            if (Test.IsHostRole || ArcanaMeets.WordLate == 0f || ArcanaMeets.Log == null || _hurts != "") return;
            // Only of what stands in the table: the scales also slow, and that word has no row there.
            var said = ArcanaMeets.Log.FirstOrDefault(e => (e.How == "word" || e.How == "late") && Array.Exists(All, a => a.By == e.By));
            if (said.How == null || Wizard(said.Caster) == null) return;
            string id = Array.Find(All, a => a.By == said.By).Id, category = Wizard(said.Caster).skillCategory;
            foreach (var attack in SceneThings.All<Attack>())
                if (attack.atkInfo != null && attack.atkInfo.skillID == id && attack.atkInfo.skillCategory == category) _hurts = id;
        }

        private static void DeathsLate(bool late)
        {
            if (late != EnemyStateSync.DeathLate > 0f) Diagnostics.SyncRecorder.DeathsLate(DeathSec, late);
            EnemyStateSync.DeathLate = late ? DeathSec : 0f;
        }

        private static void DeadGoOn(bool on)
        {
            if (on && !EnemyStateSync.TheDeadGoOn) Diagnostics.SyncRecorder.StepApart("one that is dead on the host goes on here");
            EnemyStateSync.TheDeadGoOn = on;
        }

        // order: number, stage, who misses, which arcana, slot of the caster
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            string who = order[2];
            // Poison of the step before would throw the wizard out of a cast that it holds.
            if (isNew && order[1] == "arm")
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).dotManager.RemoveAll(true);
            if (TwisterSteps.Contains(who))
            {
                ObeyTwister(order, isNew);
                return;
            }
            var arcana = All[int.Parse(order[3])];
            int caster = int.Parse(order[4]);
            bool ends = order[1] == "end";
            if (!Test.IsHostRole && SceneManager.GetActiveScene().name == RoomScene) KeepKnightsAlive(_survive, !ends && who != TargetDies && who != HeldDies && who != LastBlow && who != DeadThere);
            HoldInPlace(!ends && (arcana.By == Catcher.FrostSurf || arcana.CannotPush || Leaves(who) && Test.IsHostRole), 1 - caster);
            if (order[1] == "go" && who == TwoInReach) StandsFast(true, 1 - caster);
            if (ends && arcana.By == Catcher.VineTrap)
            {
                StandsFast(false, 1 - caster);
                _halves = false;
                foreach (var wave in SceneThings.All<VineWave>()) UnityEngine.Object.Destroy(wave.gameObject);
                foreach (var vine in SceneThings.All<VineTrap>()) UnityEngine.Object.Destroy(vine.gameObject);
            }
            // They lie there for eight seconds, and would go off in the next step.
            if (ends && arcana.By == Catcher.FlameTrap)
                foreach (var trap in SceneThings.All<FlameTrap>()) UnityEngine.Object.Destroy(trap.gameObject);
            if (ends && arcana.By == Catcher.StormSword)
                foreach (var sword in SceneThings.All<SwordStorm>()) sword.ResetProjectile();
            // A ward goes on throwing for longer than a step lasts. Its circles hit and pushed the other wizard, which then never stood
            // at its place, and the next step's guest was not ready and never cast (arcana-meets-versus-3 2026-12-28_16-55-40).
            if (ends)
                foreach (var ward in SceneThings.All<Ward>()) ward.DestroyWard();
            if (ends)
            {
                _cast = false;
                RogueTurns.Aside = false;
                if (_pot != null) UnityEngine.Object.Destroy(_pot);
                ArcanaMeets.TargetsAreGone = false;
                ArcanaMeets.Blind = -1;
                ArcanaMeets.WordLate = ArcanaMeets.TouchHeldSec = ArcanaMeets.WordBeside = ArcanaMeets.TouchBeside = 0f;
                ArcanaMeets.HostGoesOn = ArcanaMeets.NapsAtTheDead = ArcanaMeets.AtPart = ArcanaMeets.WordAtEnd = ArcanaMeets.TouchThere = ArcanaMeets.WordAtCaster = ArcanaMeets.WordAtOther = ArcanaMeets.WordAtBurst = ArcanaMeets.WordAfterDeath = ArcanaMeets.WordOfAnother = false;
                ArcanaMeets.PartsNamed = 0;
                ArcanaMeets.LetWordBeFirst(-1);
                _late = -1;
                ArcanaMeets.IsBusy = false;
                ArcanaMeets.HoldsWord = null;
                _there = _dives = _timed = false;
                DeathsLate(false);
                DeadGoOn(false);
                _toDie = null;
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = false;
                    _armed = false;
                    _atPot = who == PotHere;
                    _standsSince = now;
                    QuietEnds.Count = 0;
                    _halves = who == TwoInReach;
                    _isHost = Test.IsHostRole;
                    _middleY = _room != null ? Middle.y : 0f;
                    _closed.Clear();
                    _touchedAbove = 0;
                    if (_halves) Diagnostics.SyncRecorder.StepApart("only one half of the vines touches anybody by itself on this screen");
                    LateMeets.RocksMadeUpFor = 0;
                    _there = who == MissesThere;
                    _wordRead = false;
                    _falcons = 0;
                    _diveFrom = null;
                    _dives = arcana.By == Catcher.Falcon && IsAtEnd(who);
                    _timed = !Test.IsHostRole && who == EndTimed;
                    if (_dives && !Test.IsHostRole) Diagnostics.SyncRecorder.StepApart("the first falcon touches nobody by itself on this screen only, and ends beyond its target");
                    ArcanaMeets.HoldsWord = _there && !Test.IsHostRole ? FalconWordWaits : (Func<TargetCaught, bool>?)null;
                    if (ArcanaMeets.HoldsWord != null) Diagnostics.SyncRecorder.StepApart("the first falcon touches nobody by itself on this screen only");
                    _bursts.Clear();
                    ForgetRocks();
                    _late = !Test.IsHostRole && (who == RocksLate || who == RocksAtOnce) ? caster : -1;
                    _standsUntil = 0f;
                    _stoodFrames = 0;
                    ArcanaMeets.IsBusy = !Test.IsHostRole && who == LateBusy;
                    ArcanaMeets.Blind = (who != RestedAnew && who != Elsewhere && who != MeetsOther && who != HeldDies && who != LastBlow && who != ToldFirst && who != AimsAside && !Leaves(who) && who != PotHere && who != RocksLate && who != TouchRefused && who != TradesPlaces && who != DeadThere && who != TwoInReach && (Test.IsHostRole ? who == HostMisses || who == NobodyFirst || who == TouchCounts : who != TouchCounts && who != HostMisses && who != NobodyFirst && who != WordFirst)) ? caster : -1;
                    ArcanaMeets.LetWordBeFirst(!Test.IsHostRole && (who == WordFirst || who == NobodyFirst || who == ToldFirst || who == LeavesFirst) ? caster : -1);
                    ArcanaMeets.TouchAsWordComes = !Test.IsHostRole && who == ToldFirst;
                    ArcanaMeets.NamesCaster = !Test.IsHostRole && (who == ToldFirst || IsCopyThatWaits(who, arcana, caster));
                    // The guest's own has to touch its target first, and still hold it as the word comes.
                    ArcanaMeets.WordLate = IsLate(who) ? LateSec : who == GuestMisses ? arcana.WordSec : who == RestsAnew ? RestWordSec : who == TradesPlaces || who == RestedAnew && caster == 0 ? OtherWordSec : 0f;
                    ArcanaMeets.TouchHeldSec = who == MeetsOther && arcana.Holds && !IsCopyThatWaits(who, arcana, caster) ? HeldSec : who == HeldDies ? DeadSec : 0f;
                    _heldKey = null;
                    _bolts = 0;
                    ArcanaMeets.ForgetLater();
                    ArcanaMeets.WordOfAnother = !Test.IsHostRole && who == TradesPlaces;
                    if (ArcanaMeets.WordOfAnother) Diagnostics.SyncRecorder.StepApart("the host's word names another bolt on this screen only, and a second word is made up");
                    _lies = !Test.IsHostRole && who == TouchRefused;
                    _lied = false;
                    HeldTarget.Forget();
                    RogueTurns.Forget();
                    RogueTurns.Aside = !Test.IsHostRole && who == AimsAside;
                    ArcanaMeets.WordBeside = who == Elsewhere ? BesideBy : 0f;
                    ArcanaMeets.TouchDoesNothing = who == Elsewhere && caster == 0 && CopyMustWait(arcana.By);
                    if (IsCopyThatWaits(who, arcana, caster)) ArcanaMeets.WordLate = OtherWordSec;
                    ArcanaMeets.WordAtCaster = !Test.IsHostRole && who == MeetsOther && (!arcana.Holds || _atWizard) && !IsCopyThatWaits(who, arcana, caster);
                    ArcanaMeets.NapsAtTheDead = !Test.IsHostRole && who == HeldDies && arcana.By == Catcher.BlazingBlitz;
                    ArcanaMeets.HostGoesOn = who == HeldDies;
                    DeathsLate(!Test.IsHostRole && who == LastBlow);
                    ArcanaMeets.NappedAt = 0f;
                    DeadGoOn(!Test.IsHostRole && who == DeadThere);
                    ArcanaMeets.WordAtOther = !Test.IsHostRole && (who == MeetsOther && arcana.Holds && !IsCopyThatWaits(who, arcana, caster) || who == HeldDies) && !_atWizard;
                    if (!Test.IsHostRole && (who == MeetsOther && (GoesOver(arcana) || arcana.Aims) || who == ToldFirst || IsCopyThatWaits(who, arcana, caster))) Diagnostics.SyncRecorder.StepApart("the host's word names another one on this screen only");
                    if (!Test.IsHostRole && who == HeldDies) Diagnostics.SyncRecorder.StepApart("the host's word names a living one on this screen only, where the host's died");
                    if (Test.IsHostRole && who == TouchCounts) Diagnostics.SyncRecorder.StepApart("the board meets nobody by itself on this screen only");
                    if (Test.IsHostRole && Leaves(who)) Diagnostics.SyncRecorder.StepApart("the target cannot be moved on this screen only");
                    ArcanaMeets.AtPart = !Test.IsHostRole && who == AtPart;
                    ArcanaMeets.TargetsAreGone = !Test.IsHostRole && who == TargetGone;
                    if (!Test.IsHostRole && who == TargetGone) Diagnostics.SyncRecorder.StepApart("whom the host's met is not known here");
                    bool pot = _room != null && (who == PotHere && !Test.IsHostRole || who == HostPot && Test.IsHostRole);
                    if (pot) Diagnostics.SyncRecorder.StepApart("an icicle stands on this screen only");
                    if (pot) _pot = (GameObject)UnityEngine.Object.Instantiate(Icicle.Prefab, TargetPlace(arcana), Quaternion.identity, Level.levelContainer);
                    ArcanaMeets.WordAtEnd = !Test.IsHostRole && IsAtEnd(who);
                    ArcanaMeets.WordAtBurst = !Test.IsHostRole && who == BeforeBurst;
                    ArcanaMeets.WordAfterDeath = !Test.IsHostRole && who == TargetDies;
                    if (who == FliesAsLong) ArcanaMeets.WordLate = PastSec;
                    _looksForBurst = who == BeforeBurst;
                    ArcanaMeets.TouchBeside = !Test.IsHostRole && who == EndBeside ? PillarBeside : 0f;
                    ArcanaMeets.TouchThere = !Test.IsHostRole && who == EndThere;
                    ArcanaMeets.PartsNamed = 0;
                    // The host has put them there at once. What this screen shows of them would only glide there.
                    if (!Test.IsHostRole && _room != null)
                        foreach (int one in new[] { 0, Guest }) Place(Wizard(one), StartOf(one, caster, arcana));
                    if (caster == InputCapture.LocalSlot) Equip(arcana, Form(arcana, who));
                }
                if (_armed) { Answer(order, "ready"); return; }
                // For a while: news from before it was put there can still draw a copy back.
                if (_room == null || !AtStart(caster, arcana)) _standsSince = now;
                if (now - _standsSince < StandsSec || !Ready(arcana, caster, who))
                {
                    // What a step without an armed guest needs to be read. It names the step: the harness takes one line 12 times in a row for a test that hangs.
                    ThrottledLog.Info("meets-arm", $"[AUTOTEST] {NameOfStep(who, arcana, caster)} not armed: free {AllFree}, at start {_room != null && AtStart(caster, arcana)}, wizards at " +
                        $"{(Vector2)Wizard(0).transform.position} {Wizard(0).fsm.currentStateName} and {(Vector2)Wizard(Guest).transform.position} {Wizard(Guest).fsm.currentStateName}");
                    return;
                }
                Wizard(caster).cooldownManager.ResetCooldowns();
                _before = AttackDice.LastCast(caster, ButtonOf(arcana));
                ArcanaMeets.Log = new List<ArcanaMeets.Entry>();
                _hurts = "";
                _sides = "";
                _strikesFrom = null;
                _holdSeen = _dyingSeen = _lastSeen = false;
                _blowsSeen = 0;
                _burstAt = null;
                _backBy = -1f;
                _backAtWord = 0f;
                _rode = -1f;
                LeapPlaces.Lands[caster] = null;
                _anew = !Test.IsHostRole && (who == RestsAnew || who == RestedAnew) ? RestAnew(Wizard(caster), ButtonOf(arcana)) : null;
                _anewAt = Time.time;
                _anewFor = _anew != null ? _anew.cooldownRef.MaxTime : 0f;
                _lost = 0f;
                _armed = true;
                Answer(order, "ready");
                return;
            }
            _holdSec = who == HostMisses && arcana.BackHoldSec > 0f ? arcana.BackHoldSec : arcana.HoldSec;
            _button = ButtonOf(arcana);
            _cast = caster == InputCapture.LocalSlot && !HasCast(arcana, caster);
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Report(arcana, caster, who == Elsewhere || who == MissesThere));
        }

        // The board of Frost Surf carries others along and only stops at one that cannot be carried. A Dragon Stomp slows down only there.
        private void HoldInPlace(bool on, int wizard)
        {
            if (_atWizard) Wizard(wizard).health.ignoreGrab = on;
            else foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy is Knight) enemy.health.ignoreGrab = on;
        }

        private static void Equip(Arcana arcana, RunArcana form)
        {
            var all = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(all, ButtonOf(arcana), form);
            PlayerConfigSync.GiveArcana(Own, all, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = "Skill" + _button;
            float now = Time.unscaledTime;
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
                _releaseAt = now + _holdSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            if (_held && _button == 1) state.MoveVector = Vector2.right; // a dash goes the way one walks
            return state;
        }

        public override Func<IEnumerable<string>> StepNames => () => Mine().SelectMany(a => StepsOf(a).SelectMany(who => CastersOf(who, a).Select(caster => NameOfStep(who, a, caster))))
            .Concat(HasTwisters ? EnemySteps : new string[0]);

        protected override void Judge(bool isHost)
        {
            _halves = false;
            ArcanaMeets.TargetsAreGone = false;
            ArcanaMeets.Blind = -1;
            ArcanaMeets.WordLate = ArcanaMeets.TouchHeldSec = ArcanaMeets.WordBeside = ArcanaMeets.TouchBeside = 0f;
            ArcanaMeets.HostGoesOn = ArcanaMeets.NapsAtTheDead = ArcanaMeets.AtPart = ArcanaMeets.WordAtEnd = ArcanaMeets.TouchThere = ArcanaMeets.WordAtCaster = ArcanaMeets.WordAtOther = ArcanaMeets.WordAtBurst = ArcanaMeets.WordAfterDeath = ArcanaMeets.WordOfAnother = false;
            ArcanaMeets.LetWordBeFirst(-1);
            ArcanaMeets.Log = null;
            ArcanaMeets.IsBusy = false;
            ArcanaMeets.HoldsWord = null;
            DeathsLate(false);
            DeadGoOn(false);
            RogueTurns.Forget();
            if (!isHost) return; // the host asks the guest
            if (_replays <= MostReplays * Test.Times) Test.Pass("few-replays", $"{_replays} steps done again, at most {MostReplays}");
            else Test.Fail("few-replays", $"{_replays} steps tested nothing the first time, at most {MostReplays}");
            int steps = Mine().Sum(a => StepsOf(a).Sum(who => CastersOf(who, a).Count(caster => Test.Wants(NameOfStep(who, a, caster)))))
                + (HasTwisters ? EnemySteps.Count(Test.Wants) : 0);
            steps *= Test.Times;
            if (_done == steps) Test.Pass("all-met", $"{_done} steps");
            else Test.Fail("all-met", $"{_done} steps of {steps}");
        }
    }
}
#endif
