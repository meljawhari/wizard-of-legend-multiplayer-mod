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
    // last-shots-1 to -3   the host stuns or kills an enemy in the frame after it has fired
    // A guest shows an attack a little later than the host, and hears of the blow before its own copy has fired. The shot is
    // real on the host, so without LateAttack a guest is hit by a fireball that its screen never showed.
    //   <enemy>-<end>-<shots>   as many fireballs on the guest's screen as on the host's, and as many of them flew
    // A mage without an element makes five fireballs one after the other, 0.1 s apart. They hang in the air and hurt nobody until
    // all five fly at once; if the mage is hit before that, they go out. "fired" ends it just after they flew.
    // No case kills the mage after its first ball. That one comes 9 ms after the attack began, and the host's mage would be dead
    // 7 ms later: the 20 Hz state never tells of such an attack, so the guest shows neither it nor the ball. The game puts that ball out with the mage: one frame at most.
    // "turns" and "turns-mid" ask for as many arrows flown; the guest may have drawn one more, gone within 50 ms (ShotRow).
    //   FrostArcher-turns-mid   the frost archer uses another skill after its first arrow has flown, before the second is due; the
    //                           guest's copy is held late. The guest must show one arrow flying and no second
    //   WindArcher-turns-inside the host's archer draws its arrow and uses another skill in the same call, as the game lets it: nobody sees
    //                           that arrow. The guest's copy, held late, makes none, and must not wait for one. The draw sounds all the same
    //   FlameArcher-turns-inside  the same, and its boomerang bursts once its body is gone: without ReboundSync.Bursts the comparison finds FireExplosion
    //                           2.8 units apart in every try. Without SoundOfTheDraw in ArcherVolley.cs both fail, without SoundAsItLeaves in some tries
    //   SkeletonMage-killed-fired-behind  killed just after its fireballs flew, and the guest's copy is held 0.2 s late, as after a
    //                           frame that stood still: they fly there all the same. Without the fix (LongestShortSec in the
    //                           LateAttack.ComesFirst with the steps: LongestSec) none or fewer fly on the guest's screen
    //   SkeletonMage-killed-3-as-time-stands, -killed-fired-as-time-stands, Archer-killed-fired-as-time-stands  killed right after its third fireball, or as its shots fly, and
    //                           the time all but stands on each screen from then on, as when the guardian of an exit dies: the copy, still behind, makes as many. Without
    //                           EnemyStateSync.ComesAtOnce (return false) it dies one short, or none of its shots fly
    //   SkeletonMage-cut        the host's mage goes over to its next state right after its first fireball, and the guest's copy
    //                           is made to shoot later than it would: it goes on until it has fired too
    //   SkeletonMage-cut-standstill  the same, and the guest's game stands still for 0.25 s once its copy has waited for 0.06 s. The copy shoots in the second picture after that.
    //                           Without PlayedTime.Waited the wait of 0.3 s is over in the first one, and the fireball never comes
    //   WindZoneEnemy-cut       the host's enemy goes over to its next state in the very frame in which it shoots, before the game
    //                           has announced the arrows; the guest's copy is made to shoot later than it would
    //   SkeletonMage-left       the host's mage goes over to its next state when all its fireballs hang there, before they fly, as one that falls into a pit
    //                           does. The guest's copy hears of that 0.35 s late: its fireballs do not fly either
    //   WindZoneEnemy-left      the host's enemy goes over to its next state just before it shoots. The guest's copy shoots, and hears of
    //                           that right after: its arrows go out again within 50 ms, before anybody can have noticed them
    //   Knight-swing-sound      a knight is hit just after the sound of its swing, and the guest's copy, which began the swing late, had not come to that:
    //                           it is heard there all the same, once. Without EnemyStateSync.SoundOfTheSwing it is not
    //   Rogue-swing-sound       the same for a rogue, which sounds in the first frame of its attack. Only the blow can tell that (EnemyStateSync.ChoiceOf):
    //                           with the length of the attack, as before, 1 on the host and 0 on the guest
    //   Knight-swing-sound-blows    the first with three blows in the same frame, which come in one message. Without
    //                           EnemyNetId.EndedAttack, and with "heardEnd" before SoundOfTheSwing in TakeState: 1 on the host, 0 on the guest
    //   Knight-swing-sound-killed   the same for one that dies then. Without EnemyStateSync.LastSwingSounds: 1 on the host, 0 on the guest
    //   Mimic-bite, -killed     a mimic is hit, or dies, two frames after its bite, and the guest's copy began the leap late: sparks fly there all the same, once.
    //                           Without MimicBite.BiteFirst (return at once): 1 on the host, 0 on the guest
    //   Mimic-killed-as-it-bites    the same, and the news of the death waits on the guest until the last frame before the copy would have bitten by itself. The mod makes the bite, and
    //                           the picture, which goes on, must not bite again. Without PictureTwice (May returns true at once): 1 on the host, 2 on the guest
    //   Lancer-killed-as-it-winds-up  the same for a sound: a lancer's picture winds up with two, and the death waits for the last frame before the second. The mod makes that, and the picture must not
    //                           make it again. Without PictureTwice.MaySound (return true at once): 2 on the host, 3 on the guest
    //   WindLancer-landing      a lancer is hit as it lands from its leap; the guest's copy, still in the air, strikes in the same place
    //   WindLancer-lance        his lance drags one wizard into the other and bursts there, on the guest's screen in the same place
    //   <enemy>-<state>-<end>   a teleport or a dash that a blow or a death ends one frame later, before a message can tell of it:
    //                           the guest's copy begins it too, to the same place, with its portal or puff
    //   SkeletonMage-RandomTeleport-attacks  the teleport is over in a frame, an attack begins and a blow ends that, all before one message: the guest's
    //                           copy leaves through its portal and comes out of the other one first
    //   SkeletonMage-RandomTeleport-goes-on  the teleport takes its time on the host and nothing ends it, but the guest's copy is made to be late: it
    //                           comes out of its portal before it goes on. Without the ComeOff for a RandomTeleportState in EnemyStateSync.TakeState it does not
    //   ThunderLancer-stream    the piercing shock meets the host's wizard: the stream of lightning after it is on the guest's
    //                           screen too, in the same place, though the guest's copy is made to meet nobody
    //   ThunderLancer-no-stream the host's copy is made to meet nobody: no stream on either screen
    //   ThunderLancer-jump      a lancer is stunned right after its take-off: the guest's copy, still winding up, takes off and
    //                           lands all the same
    //   ThunderRogue-drop       a thunder rogue is stunned right after it has come down with its strike: it strikes on the guest's screen too
    //   OrbChargeFamiliar-rush, -rush-killed  an orb that a summoner called is stunned or killed right after it has rushed off: it does on the guest's screen too,
    //                           with its burst of air and its sound. Without the OrbChargeAttackState in EnemyStateSync.CameOff: 1 on the host, 0 on the guest
    //   OrbChargeFamiliar-before-rush-killed  it is killed 0.02 s before that: it rushes off on neither screen. With EnemyStateSync.RushesNoMore
    //                           returning false the guest's copy, which goes on a little longer, does
    //   OrbChargeFamiliar-rush-over, -rush-over-killed  it is stunned or killed right after its rush has ended with dust and a sound: on the guest's screen too.
    //                           With EnemyStateSync.EndRush doing nothing: 1 on the host, 0 on the guest in some tries
    //   OrbChargeFamiliar-before-over, -before-over-killed  it is stunned or killed 0.02 s before that: neither on both screens. With EnemyStateSync.RushStaysOpen
    //                           returning false: 0 on the host, 1 on the guest in some tries
    //   OrbChargeFamiliar-rush-over-called, -before-over-called  the same two moments, but a super summoner calls it away into its next line. Without next.IsPut in
    //                           NotesAtItsEnd: 0 on the host, 1 on the guest; without the EndRush for end.Entry.IsPut: 1 and 0, each in some tries
    //   EarthMage-throw, -throw-killed, -before-throw, -before-throw-killed  an earth mage is stunned or killed right after it has thrown its rock, or 0.02 s before:
    //                           thrown on both screens, or on neither. With AttackDone of EnemyDeath always false -throw-killed fails: 1 / 0. With EnemyStateSync.RockStaysHeld returning false: 0 on the host, 1 on the guest in some
    //                           tries of the last two (playthrough 2026-12-28_18-04-39, 365.2 s)
    //   FrostLancer-beam, -beam-killed  a frost lancer is stunned or killed right after its beam has started: it starts on the guest's screen too. Without
    //                           the FrostLancerIceBeamState in EnemyStateSync.HasShownSomething: 1 on the host, 0 on the guest
    //   BlobRoller-spin, -spin-killed  a rolling blob is stunned or killed right after its hum has begun: it hums on the guest's screen too. Without
    //                           the BlobRollState in EnemyStateSync.HasShownSomething: 1 on the host, 0 on the guest
    //   BlobRoller-spin-killed-late  the same, and the copy has had no step of the physics by then, which is when it hums. Without netId.Beats?.GoOn() in
    //                           EnemyStateSync.ComeOff: 0 on the guest in about one try of five
    //   BlobRoller-spin-goal-gone  stunned as -spin, and whom it goes for is gone on the guest's screen before its copy hums. Without SoundOfTheRoll in EnemyStateSync.ComeOff: 1 / 0
    //   ThunderLancer-thrust, ThunderKnight-charge, ThunderRogue-stab, Rogue-lunge, WindKnight-lunge, WindLancer-lance-sound, WindLancer-flurry, WindRogue-shuriken, -slices,
    //   ThunderArcher-spread, Lancer-dash, SuperLancer-jump-killed, SuperArcher-fan-killed
    //                           each is stunned, or killed, right after its attack has set off: it sets off on the guest's screen too. Without EnemyStateSync.HasSetOff
    //                           in HasShownSomething: 1 on the host, 0 on the guest
    //                           SuperArcher-fan-killed fails in some tries if AttackBeats.IsLook returns false: the line that blinks counts then
    //   ThunderRogue-stabs, WindLancer-flurry, WindRogue-shuriken, WindRogue-slices, ThunderArcher-spread, each with -second and all but one with -before-third
    //                           each is stunned right after the second strike or shot of its attack, or 0.02 s before the third is due: two on both screens. With
    //                           AttackBeats.InParts returning false the guest's copy, which then goes by the time, makes a third in some tries of -before-third
    //   WindRogue-before-shuriken  a wind rogue is hit up to 0.04 s before it throws, and the guest, which has the number of the blow, hears of the state that it brought 0.09 s later, as
    //                           if a message were lost. It throws on neither screen. A try counts only if the copy's throw was due in between. Without the fix (AttackBeats.Runs without
    //                           WaitsForWord): 0 on the host, 1 on the guest (moments-random-fight 2026-12-30_20-34-44, 67.9 s)
    //   EarthMage-throw-number-late, EarthMage-throw-heavy-number-late, ThunderLancer-thrust-number-late  an earth mage or a thunder lancer is hit right after its rock flew or its thrust began, and the guest reads the
    //                           number of the blow after the health and the state that it brought, as when both come in one frame. The mage's copy is 0.1 s behind as well, and the heavy blow
    //                           takes 25 of 40, more than it leaves: then the copy waited 0.3 s for a death. Once on both screens. Without the fix (AttackBeats.WasHit without Blows.Number, TakeState without WordIsHere): 1 on the host, 0 on the guest
    //                           (moments-random-fight 2026-12-31_01-03-25, 264.6 s, both guests)
    //   WindKnight-slash-evaded  a wind knight dashes, as after an evade, 0.02 s before its slash would fly, and the guest's copy, held 0.1 s late, hears of
    //                           it in the wind-up: the slash flies on neither screen. With EnemyStateSync.SlashesNoMore returning false: 0 on the host, 1 on the guest
    //   SuperRogue-found        a super rogue is hit a moment after it has hidden, and teleports away in the same moment: it comes out of hiding on the
    //                           guest's screen too. Without EnemyStateSync.ComesOutOfHiding: 1 on the host, 0 on the guest
    //   Archer-bow-sound, -bow-sound-killed  an archer is stunned or killed right after its bow was heard: it is on the guest's screen too.
    //                           With ArcherVolley.Sounded returning false: 1 on the host, 0 on the guest
    //   ThunderLancer-throw     a lancer dies right after it has thrown its javelin; the guest's copy is held 0.4 s late and has not
    //                           thrown yet. As many javelins on the guest's screen as on the host's: that one still hurts
    //   ThunderLancer-throw-stunned  the same with a blow that stuns it
    //   ThunderLancer-before-throw, -before-throw-stunned  it is hit in the air a frame or two before it throws: no javelin on either screen
    //   ThunderLancer-throw-struck, -struck-stunned  the same as -throw, but it strikes in between, for so short a time that no message tells of that
    //   ThunderLancer-throw-told, -told-stunned  the same, but a message has told of the strike as it dies or is stunned
    //   ThunderLancer-throw-heard, -heard-stunned  the same as -struck, but its swing has sounded and the guest's copy is not held: that must swing too, once (held for 0.35 s it leaves out a swing before a stun, see EnemyTrack.TooOld). Without the lancer in EnemyStateSync.ShowedMore
    //                           ("netId.Entity is Lancer"): 0 swings on the guest
    //                           In all of them the guest's jumps before it throws. Without AttackBeats.KnowsItsEnd the copy of -throw-struck and -throw-told
    //                           waits in its wind-up, and most of the time the guest says "1 without a jump"
    //   EarthLancer-spikes      an earth lancer lands, lets spikes come up one after the other and dies right after the second; the guest's copy
    //                           is held 0.2 s late. Two spikes on both screens
    //   up-<end>                a super coffin gets up from its stun and is, before a message can tell of that, killed or stunned again;
    //                           "stays" lives on. The sign over its head that the stun is over appears once on both screens. Only small
    //                           bosses, the last boss and pinatas have it, and those cannot be frozen
    //   ice-<end>               a mage is frozen and, before a message can tell of that, killed or stunned; "stays" thaws by itself. Its ice
    //                           breaks once on both screens, and neither shows the sign, which the game has not for ordinary enemies
    //                           "short" and "short-late": out of the ice before a message tells of it, so the guest shows it once for that moment. With "short-late"
    //                           the guest reads the word about the ice 0.25 s late, after the news of a second blow. Without "isFrozen &&" in StunRecover.IsInTheNextIce it only breaks
    //   stars-kept              two blows in one frame, a long stun and a short one: the stars of the first stay, on the guest's screen too. Without
    //                           EnemyStateSync.ShowStars: 1 on the host, 0 on the guest
    //   stars-over              the host's stars go, and the next blow comes at once: they are gone on the guest's screen too. With StarsOf(hurt) != null for
    //                           HasStars in EnemyStateSync.KeepLongerStun: 0 on the host, 1 on the guest (playthrough 2026-12-28_18-04-39, 806.2 s)
    //   stars-stay              the next blow comes when the host's stars have a frame left and the guest's have just gone out: they turn on, and no new ones
    //                           begin. Without EnemyRecovers.TimeIsUp: 1 on the host, 2 on the guest (moments-random 2026-12-29_03-12-18, 279.8 s)
    //   stars-out               the host's stars have gone out in a stun that goes on, and the next blow stuns for long: the game shows no new ones, nor does the
    //                           guest. Without EnemyRecovers.MayAppear: 1 on the host, 2 on the guest (moments-random 2026-12-29_16-41-53, 41.3 s)
    //   shock-and-ice           one blow shocks the guest's wizard and freezes it: the shock is on the guest's screen too. Without WizardHitSync.EffectPostfix for
    //                           "HandleLightningStatusEffect": 1 on the host, 0 on the guest
    //   pit, pit-late           an enemy falls into a pit: the spark at the end of its fall is on the guest's screen too, once. "late":
    //                           the guest's copy begins to fall so late that the death always comes before its fall is over
    //   at-once-<enemy>-<end>   the host tells of an attack, then of the blow or the death that ended it. The guest's copy begins it only when
    //                           that blow is there. What the attack held is made and gone on both screens, and nothing fails in the mod
    //   on-the-bow              the host's word that an arrow hit somebody right in front of the bow is there while the guest's copy still holds it:
    //                           the arrow stays on the bow, is let go, and ends there
    //   on-the-hand             the same for the rock that an earth mage lifts, whose collider alone is switched off
    //   orb-caller              a super summoner and an ordinary one call orbs side by side: on both screens the same ones have the attack of the super's
    //   orb-health              a summoner calls orbs: as they start, their health and maximum are the same on both screens
    //   full-caller             a summoner that still has all its orbs is told to call them again: it goes on at once, and glows on neither screen
    //   OrbShootFamiliar-before-shot  an orb that shoots is killed 0.02 s before its fireball is due: the guest's copy goes on a little
    //                           longer than the host's orb did, and the fireball that it then makes goes out before anybody sees it
    //   WindMage-before-shot-stunned-blows   -before-shot-stunned with three blows in the same frame
    //   WindMage-before-shot, -before-shot-stunned  a wind mage is killed or stunned a frame before its five arrows are due: the guest's copy
    //                           goes on a little longer than the host's mage did, and makes none
    //   nameless-shots          the six attacks that do not write into their shot whose it is (EnemyShots.Nameless): both screens know it
    // An enemy attacks by itself as soon as it wakes, a mage ten milliseconds after it is there. So the test starts the attack
    // that it measures anew, before the first attack has let anything fly, and counts from there. It hits, or ends the attack,
    // only when a message has told the guest of that attack (Span.IsTold): else the guest goes straight to what follows, and
    // has nothing to show. "cut": only the guest's copy is made late, and only in an attack that begins after it was told so.
    // Before each try the wizards go back to where they stood first. Once a blow had thrown them to the edge of a pit, and the
    // next mage woke up over it: it fell, died, and the test let the dead one shoot (2026-12-27_16-54-07, 107 s).
    // Archers: the arrow on the bow counts as a shot, and the frost archer makes five before the first flies. "turns": the frost
    // archer uses another skill before its first arrow is there, as the game lets it. The guest must show none.
    // There are no enemies in versus.
    //
    // Without the fix: in Network/EnemyStream.cs let the LateAttack.ComesFirst with the steps return false:
    //     waited < LongestShortSec && steps < stepsOnHost;   ->   false;
    // Expected then: the "fired" cases fail with 5 flown on the host and 0 on the guest, unless the guest's copy was not behind; the others
    // can fail by one fireball. The other one, with the time, is for attacks that have no steps: without it OrbShootFamiliar-killed-1
    // fails with one orb fewer on the guest. The landing: let the one with the time return false, and in
    // LeapStrike.cs let Before set __state to null; it is then more than 0.5 units off. One alone is enough here: with the time, the copy
    // lands by itself before it is hit. LeapStrike alone: the scenario leap-strike.
    // The lance: in ShotPlaceSync.cs, LanceMade, begin with "return;"; it is then up to 9 units off in some tries.
    // For "cut": in Network/EnemyStream.cs let ShotCount.Awaits return false; the guest then shows no fireball.
    // For "WindZoneEnemy-cut": in EnemyShots.cs let Made do nothing. The host then tells of no arrow, and the guest shows none.
    // For "SkeletonMage-left": in EnemyStateSync.cs, OnStateChange, leave out the part with "cut"; five then fly on the guest's screen.
    // For "WindZoneEnemy-left": in EnemyStateSync.cs, SaysHowFar, leave out the VolleyGoal, or in TakeState there leave out the TakeBackShots with onlyTheStates and the TakeBackSteps after HadNotStruck; two
    // arrows more then stay on the guest's.
    // For the short teleports and dashes: in EnemyStateSync.cs, DeathOf, leave out death.Before; "killed" then fails. For
    // "attacks": in EnemyStream.cs, HurryUp, let leapt be -1; the guest then shows no teleport.
    // both ends: let ShowsAtOnce there return false. The test starts them only from a state without shots: else the news of those
    // would tell of the move too.
    // For "turns-mid": in ArcherVolley.cs let LetsGo return true; the copy then lets a second arrow fly.
    // For "turns-inside": in EnemyStateSync.cs, OnStateChange, let Shots.Enter() have no argument; the copy then waits 0.3 s for the arrow.
    // For "turns": in ArcherVolley.cs, let Before return true; it then fails in most tries.
    // For the streams: in ShotPlaceSync.cs, leave out the patch with ShockMeets, and let id in StreamMade be null: "stream" then shows
    // none on the guest's screen, "no-stream" one. Not the whole patch with StreamMade: it also notes the places for this test.
    // For "up" and "ice": in EnemyRecovers.cs begin Patch with "return;". "killed" and "stunned" then show none on the guest's screen.
    // For "struck": in Network/EnemyStream.cs, LetOffBefore.Ends, leave out "if (!heardOf) return;"; "stunned" then has no javelin on the guest's
    // screen. For the death: in EnemyStateSync.cs, OnStateChange, call NoteAttack always.
    // For "told": in EnemyStateSync.cs let LeapMustThrow return false; the guest then shows no javelin.
    // For the pit: in EnemyStateSync.cs, Die, leave out SparkOfTheFall; "pit-late" then has 0 on the guest's screen in every try, "pit" in most.
    //    The host's body goes 3 units on as its fall ends: with the place from the news of its death (death.X, death.Y) for the spark, "pit-late" has 3.00 units apart.
    // For "at-once": in EnemyStream.cs let LateAttack.MayEnd return true, and in EnemyStateSync.cs, at the end of TakeState, add
    //     if (news.Hurried) TakeState(netId, b, now, dying);
    // The guest then has an error for each frost summoner, whose ball stays and flies if it was only stunned.
    // For "on-the-bow": in PropSync.cs let IsHeld return false; the copy then lets nothing fly. For "on-the-hand" leave out the collider there.
    // For "orb-caller": in SummonerOrbs.cs, CallBegins, let Calls be false: no orb of the guest has it. In EnemyStateSync.cs let CalledOrb be
    //     only "enemy is OrbFamiliar": all of them have it.
    // For "orb-health": in EnemyScaling.cs leave out KeepHostsHealth; the guest's orbs then have more than the host's, 50 or a part of that.
    // For "full-caller": in EnemyStateSync.cs let HadAllItCalls return false, or in HasLetOff leave out "&& !HadAllItCalls(skill)"; the guest's copy then glows once more than the host's.
    // For "OrbShootFamiliar-before-shot" and "nameless-shots": in EnemyShots.cs begin MakesOne with "return;". The first then has a
    // fireball on the guest's screen in most tries, the second knows of none on either.
    // For "WindMage-before-shot": in MageVolley.cs begin HostEnded with "return;". The guest's copy then makes five in most tries.
    // For the drop: in EnemyStateSync.cs, HasShownSomething, leave out the thunder rogue; the guest then shows none in most tries.
    // For the jump: in EnemyStateSync.cs, HasLetOff, leave out the lancer's line. For the throw: in TakeBackSteps there.
    // For "before-throw": in Network/EnemyStream.cs let LateAttack.LeapIsOver return false; the guest then shows a javelin in most tries.
    // For "throw-stunned": in EnemyStateSync.cs, SaysSteps, leave out the lancer; the guest then shows no javelin.
    // For the spikes: in StateMemory.cs let LancerJump.StepsOf return LateAttack.LeapSteps(Made(leap), 0, 0) always; the guest then shows fewer.
    // Three parts side by side, as the whole table took 21 minutes: each row of Rows() is in one of them (StepParts.Deal).
    [Scenario("last-shots-1", 1)]
    [Scenario("last-shots-2", 2)]
    [Scenario("last-shots-3", 3)]
    internal sealed partial class LastShotsProof : SweepSession, IAutoTestScenario
    {
        protected override string OwnTries => "each try says \"no try\" if its moment did not come";

        private const string Scene = "IceBossLevel"; // empty, always the same
        private const string Mage = "SkeletonMage"; // the only prefab of the class Mage itself
        private const string Frost = "FrostArcher";
        private const string Volley = "NeutralMageAttack", Stun = "Hurt";
        private const float Beside = 4f, LimitSec = 10f, AwakeSec = 1f, StartedSec = 0.5f;
        // A wind zone enemy and a familiar attack by themselves as soon as they wake, and shoot 0.53 and 0.51 s after that. Begun anew 0.51 s after it woke, the host's shot none of those, and the guest's
        // copy shot them 16 ms later and took them back as the news came, 50 ms after that: two arrows too many that the step is not about (last-shots-3 2027-01-01_07-31-01, WindZoneEnemy-left).
        // So the attack begins anew while the one of its own is far from its shot, two messages about enemies and more.
        private const string OrbShooter = "OrbShootFamiliar";
        private const float StartedSoon = 0.2f, BeforeItsOwnShot = 0.38f;
        private const float ShownSec = 0.5f; // longer than a copy is ever behind
        private const int Deadly = 99999, Tries = 3;
        private const string Leaper = "WindLancer", Leap = "WindLancerWindSlam", Landing = "WindLancer-landing";
        private const float SamePlace = 0.5f;
        private const float CalledAway = 3f;
        private const float LeapFrom = 8f; // it walks closer while it wakes up
        private const string Thrust = "WindLancerWindLance", Lance = "WindLancer-lance";
        private const float Behind = 2.5f, ThrustFrom = 4f, FarSec = 4f;
        // How often a try is repeated whose moment did not come: the enemy did not live to shoot, or a message told of what was to stay untold. Some moments last a
        // frame, and guests are told of every other one. On 29 December each of three runs missed another one, with two repeats.
        private const int Again = 8;
        private readonly List<string> _lances = new List<string>();
        private const string Shocker = "ThunderLancer", Shock = "ThunderLancerPiercingShock", Javelin = "ThunderLancerThunderJavelin";
        private const string StreamCase = "ThunderLancer-stream", NoStream = "ThunderLancer-no-stream", Jump = "ThunderLancer-jump", Drop = "ThunderRogue-drop", DropState = "ThunderRogueThunderDrop", Throw = "ThunderLancer-throw", Heard = "-heard", Struck = "-struck", Told = "-told", Stunned = "-stunned";
        private const float HeldFor = 0.35f; // the death waits 0.3 s for the throw, and the copy must still not have thrown. With 0.5, and with 0.4 on a busy computer, the attack itself was too late for the comparison
        private const float LeftFor = 0.35f; // the copy would let its fireballs fly 0.27 s after the last is there
        private const float ShowsUntil = 0.05f; // as SyncCompare and ShotRow: a shot that goes out again sooner was not seen
        private const float BehindFor = 0.2f; // more than a death waits for the time alone, less than for a part
        private readonly Dictionary<string, List<string>> _throws = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrongThrows = new HashSet<string>();
        private static int _javelins, _fromTheGround, _spikes, _lanced;
        private const string SpikeCase = "EarthLancer-spikes", Spiker = "EarthLancer", Spear = "EarthLancerSpearSpike";
        private const int SpikesWanted = 2; // of three
        private readonly List<string> _spikeTries = new List<string>();
        private bool _spikesWrong;
        private const string BeforeThrow = "ThunderLancer-before-throw";
        private const float HidesFor = 0.15f; // the copy has hidden as well by then
        private const float JustBefore = 0.02f; // the copy went on for up to 0.03 s
        private const string WordLate = "word-late", NumberLate = "number-late", WordHeard = "word-late-heard", WaitedForWord = " held";
        private const int HeavyHealth = 40, HeavyBlow = 25;
        private const float WordLateSec = 0.09f, BeforeLate = 0.041f; // a copy is 0.05 to 0.07 s behind the host, and it waits for the word for 0.12 s. The clock of a wind-up goes in steps of 0.02 s
        private float _throwsAfter; // how long after its leap began a lancer threw, here
        private const float ShockSec = 1.5f; // the dash and its stream
        private readonly List<string> _streams = new List<string>(), _noStreams = new List<string>(), _jumps = new List<string>(), _drops = new List<string>();
        private bool _streamsWrong, _noStreamsWrong, _jumpsWrong, _dropsWrong;
        // Heard once in the middle of an attack, and the attack ends in the frame after that.
        private sealed class HeardCase
        {
            public string Case = "", Enemy = "", State = "Attack";
            public bool Kill, Before, Wrong; // Before: it ends just before that
            public bool End; // of an orb's rush, which has dust and a sound of its own, instead of its beginning
            public string Then = ""; // what it goes over to by itself instead of a blow; the guest's copy is held late
            public int Strikes; // hit after so many strikes or shots, as soon as they are there
            public float Every; // and not before the next is about to come, which takes so long
            public float Away = LeapFrom;
            public bool WordLate; // a blow with a number, and the guest hears WordLateSec later of what it stopped
            public bool NumberLate; // a blow with a number, and the guest reads it after the health and the state that it brought
            public bool Heavy; // with NumberLate: the blow takes more than it leaves, so its number alone looks deadly
            public bool Called; // the super summoner puts it elsewhere, instead of a blow
            public bool OneFrame; // it sets off in its first frame: it begins just before a message goes out, or guests hear of it only by chance
            public bool StepLate; // the copy has no step of the physics of its own before the news of the blow is here
            public bool GoalGone; // with StepLate: whom it goes for is gone on the guest's screen by then
            public bool Found; // hit HidesFor after it has hidden, whatever it does then; heard: it came out of hiding
            public readonly List<string> Tries = new List<string>();
        }

        private readonly HeardCase[] _heardCases =
        {
            new HeardCase { Case = "OrbChargeFamiliar-rush", Enemy = "OrbChargeFamiliar" },
            new HeardCase { Case = "OrbChargeFamiliar-rush-killed", Enemy = "OrbChargeFamiliar", Kill = true },
            new HeardCase { Case = "OrbChargeFamiliar-before-rush-killed", Enemy = "OrbChargeFamiliar", Kill = true, Before = true },
            new HeardCase { Case = "OrbChargeFamiliar-rush-over", Enemy = "OrbChargeFamiliar", End = true, Strikes = 1 },
            new HeardCase { Case = "OrbChargeFamiliar-rush-over-killed", Enemy = "OrbChargeFamiliar", End = true, Strikes = 1, Kill = true },
            new HeardCase { Case = "OrbChargeFamiliar-before-over", Enemy = "OrbChargeFamiliar", End = true, Before = true },
            new HeardCase { Case = "OrbChargeFamiliar-before-over-killed", Enemy = "OrbChargeFamiliar", End = true, Before = true, Kill = true },
            new HeardCase { Case = "OrbChargeFamiliar-rush-over-called", Enemy = "OrbChargeFamiliar", End = true, Strikes = 1, Called = true },
            new HeardCase { Case = "OrbChargeFamiliar-before-over-called", Enemy = "OrbChargeFamiliar", End = true, Before = true, Called = true },
            new HeardCase { Case = "EarthMage-throw", Enemy = "EarthMage", State = ShootsRock },
            new HeardCase { Case = "EarthMage-throw-number-late", Enemy = "EarthMage", State = ShootsRock, NumberLate = true },
            new HeardCase { Case = "EarthMage-throw-heavy-number-late", Enemy = "EarthMage", State = ShootsRock, NumberLate = true, Heavy = true },
            new HeardCase { Case = "EarthMage-throw-killed", Enemy = "EarthMage", State = ShootsRock, Kill = true },
            new HeardCase { Case = "EarthMage-before-throw", Enemy = "EarthMage", State = ShootsRock, Before = true },
            new HeardCase { Case = "EarthMage-before-throw-killed", Enemy = "EarthMage", State = ShootsRock, Before = true, Kill = true },
            new HeardCase { Case = "FrostLancer-beam", Enemy = "FrostLancer", State = "FrostLancerIceBeam" },
            new HeardCase { Case = "FrostLancer-beam-killed", Enemy = "FrostLancer", State = "FrostLancerIceBeam", Kill = true },
            new HeardCase { Case = "BlobRoller-spin", Enemy = "BlobRoller" },
            new HeardCase { Case = "BlobRoller-spin-killed", Enemy = "BlobRoller", Kill = true },
            new HeardCase { Case = "BlobRoller-spin-killed-late", Enemy = "BlobRoller", Kill = true, StepLate = true },
            new HeardCase { Case = "BlobRoller-spin-goal-gone", Enemy = "BlobRoller", StepLate = true, GoalGone = true },
            new HeardCase { Case = "ThunderLancer-thrust", Enemy = "ThunderLancer", State = "ThunderLancerPiercingShock" },
            new HeardCase { Case = "ThunderLancer-thrust-number-late", Enemy = "ThunderLancer", State = "ThunderLancerPiercingShock", NumberLate = true },
            new HeardCase { Case = "ThunderKnight-charge", Enemy = "ThunderKnight", State = "ThunderKnightThunderCharge" },
            new HeardCase { Case = "ThunderRogue-stab", Enemy = "ThunderRogue", State = "ThunderRogueTeleStab" },
            new HeardCase { Case = "Rogue-lunge", Enemy = "Rogue", State = "Lunge" },
            new HeardCase { Case = "WindKnight-lunge", Enemy = "WindKnight", State = "WindKnightWindLunge" },
            new HeardCase { Case = "WindLancer-lance-sound", Enemy = "WindLancer", State = "WindLancerWindLance" },
            new HeardCase { Case = "WindLancer-flurry", Enemy = "WindLancer", State = "WindLancerWindFlurry" },
            new HeardCase { Case = "WindRogue-shuriken", Enemy = "WindRogue", State = "WindRogueWindShuriken" },
            new HeardCase { Case = "WindRogue-before-shuriken", Enemy = "WindRogue", State = "WindRogueWindShuriken", Before = true, WordLate = true },
            new HeardCase { Case = "WindRogue-slices", Enemy = "WindRogue", State = "WindRogueSlicingBarrage" },
            new HeardCase { Case = "ThunderArcher-spread", Enemy = "ThunderArcher", State = "ThunderArcherThunderSpread" },
            new HeardCase { Case = "ThunderRogue-stabs-second", Enemy = "ThunderRogue", State = "ThunderRogueTeleStrike", Strikes = 2, Away = Beside },
            new HeardCase { Case = "ThunderRogue-stabs-before-third", Enemy = "ThunderRogue", State = "ThunderRogueTeleStrike", Strikes = 2, Every = 0.15f, Away = Beside },
            new HeardCase { Case = "WindLancer-flurry-second", Enemy = "WindLancer", State = "WindLancerWindFlurry", Strikes = 2 },
            new HeardCase { Case = "WindLancer-flurry-before-third", Enemy = "WindLancer", State = "WindLancerWindFlurry", Strikes = 2, Every = 0.08f },
            new HeardCase { Case = "WindRogue-shuriken-second", Enemy = "WindRogue", State = "WindRogueWindShuriken", Strikes = 2 },
            new HeardCase { Case = "WindRogue-slices-second", Enemy = "WindRogue", State = "WindRogueSlicingBarrage", Strikes = 2 },
            new HeardCase { Case = "WindRogue-slices-before-third", Enemy = "WindRogue", State = "WindRogueSlicingBarrage", Strikes = 2, Every = 0.1f },
            new HeardCase { Case = "ThunderArcher-spread-second", Enemy = "ThunderArcher", State = "ThunderArcherThunderSpread", Strikes = 2 },
            new HeardCase { Case = "ThunderArcher-spread-before-third", Enemy = "ThunderArcher", State = "ThunderArcherThunderSpread", Strikes = 2, Every = 0.125f },
            new HeardCase { Case = "Lancer-dash", Enemy = "Lancer", State = "DiagonalDash", OneFrame = true },
            new HeardCase { Case = "SuperLancer-jump-killed", Enemy = "SuperLancer", State = "SuperLancerRainLance", Kill = true },
            new HeardCase { Case = "SuperArcher-fan-killed", Enemy = "SuperArcher", State = "SuperArcherSpreadShot", Kill = true },
            new HeardCase { Case = "WindKnight-slash-evaded", Enemy = "WindKnight", State = "WindKnightWindSlash", Before = true, Then = "WindKnightShieldDash", OneFrame = true },
            new HeardCase { Case = "SuperRogue-found", Enemy = "SuperRogue", State = "Stealth", Found = true },
            new HeardCase { Case = "Archer-bow-sound", Enemy = Bowman },
            new HeardCase { Case = "Archer-bow-sound-killed", Enemy = Bowman, Kill = true }
        };

        private static readonly AccessTools.FieldRef<SuperRogue, Enemy.SkillState> TeleportOf = AccessTools.FieldRefAccess<SuperRogue, Enemy.SkillState>("teleportState");
        private static readonly AccessTools.FieldRef<Enemy.SkillState, int> TeleportsAt = AccessTools.FieldRefAccess<Enemy.SkillState, int>("requiredDifficultyLevel");
        private static readonly AccessTools.FieldRef<Enemy.SkillState, float> TeleportsFrom = AccessTools.FieldRefAccess<Enemy.SkillState, float>("minActivationRadius");
        private static readonly AccessTools.FieldRef<OrbChargeFamiliar.OrbChargeAttackState, bool> Rushes =
            AccessTools.FieldRefAccess<OrbChargeFamiliar.OrbChargeAttackState, bool>("attackStarted");
        private static readonly AccessTools.FieldRef<OrbChargeFamiliar.OrbChargeAttackState, ChaosQuickStopwatch> RushWaits =
            AccessTools.FieldRefAccess<OrbChargeFamiliar.OrbChargeAttackState, ChaosQuickStopwatch>("chargeStopwatch");
        private static readonly AccessTools.FieldRef<ChaosQuickStopwatch, float> Lasts = AccessTools.FieldRefAccess<ChaosQuickStopwatch, float>("cswDelay");
        private static readonly AccessTools.FieldRef<FrostLancer.FrostLancerIceBeamState, bool> BeamStarted =
            AccessTools.FieldRefAccess<FrostLancer.FrostLancerIceBeamState, bool>("beamStarted");
        private static readonly AccessTools.FieldRef<BlobRoller.BlobRollState, AudioSource> Hum =
            AccessTools.FieldRefAccess<BlobRoller.BlobRollState, AudioSource>("spinAudio");
        private static int _heard; // times that an orb rushed off, an attack set off, a bow was drawn, a blob began to hum, a wind knight's slash flew or a super rogue came out of hiding
        private static int _parts; // strikes and shots of the attacks that have several (AttackBeats.InParts)
        private static float _partAt; // the last of them
        private static int _dropped; // strikes of a thunder rogue that came down
        private const float PortalLateSec = 5f;
        private static bool _portalLate; // this screen's teleports do not come out by themselves
        private static bool _blind; // this screen's piercing shock meets nobody
        private bool _lancesApart;
        private Vector2 _home, _aside, _up; // where the wizards stand, and the way to the enemy

        private struct Case
        {
            public string Enemy, State;
            public int Shots;
            public bool Kill, Fired; // Fired: not when so many are there, but when so many have flown
            public string? Turn; // the skill that it uses instead
            public bool Mid;     // Turn comes after the first arrow has flown
            public bool Inside;  // Turn comes in the call that draws the arrow
            public bool Cut;     // no blow: it goes on to its next state
            public bool Still;   // Cut, and the guest's game stands still for 0.25 s while its copy is waited for
            public bool AtOnce;  // in the very frame in which it shoots
            public bool Left;    // no blow: it goes on to its next state before it shoots (Shots: when so many are there), and the copy hears of that late
            public bool Behind;  // the guest's copy is held well behind
            public bool Slows;   // with its death the time all but stands, on each screen as the news is there
            public int MoreBlows; // in the same frame as the first
            public float Early;  // so long after its attack began, before it shoots
            public string Name => Early > 0f ? $"{Enemy}-before-shot{(Kill ? "" : Stunned)}{(MoreBlows > 0 ? "-blows" : "")}" : Turn != null ? Inside ? $"{Enemy}-turns-inside" : Mid ? $"{Enemy}-turns-mid" : $"{Enemy}-turns" : Left ? $"{Enemy}-left" : Cut ? $"{Enemy}-cut{(Still ? "-standstill" : "")}" : $"{Enemy}-{(Kill ? "killed" : "stunned")}-{(Fired ? "fired" : Shots.ToString())}{(Behind ? "-behind" : "")}{(Slows ? "-as-time-stands" : "")}";
        }

        private static readonly Case[] Cases =
        {
            new Case { Enemy = Mage, State = Volley, Shots = 2, Kill = true },
            new Case { Enemy = Mage, State = Volley, Shots = 3, Kill = true },
            new Case { Enemy = Mage, State = Volley, Shots = 5, Kill = true, Fired = true },
            new Case { Enemy = Mage, State = Volley, Shots = 2, Kill = false },
            new Case { Enemy = Mage, State = Volley, Shots = 5, Kill = false, Fired = true },
            new Case { Enemy = Mage, State = Volley, Shots = 5, Kill = true, Fired = true, Behind = true },
            new Case { Enemy = Mage, State = Volley, Shots = 3, Kill = true, Slows = true },
            new Case { Enemy = Mage, State = Volley, Shots = 5, Kill = true, Fired = true, Slows = true },
            new Case { Enemy = Mage, State = Volley, Shots = 1, Cut = true },
            new Case { Enemy = Mage, State = Volley, Shots = 1, Cut = true, Still = true },
            new Case { Enemy = Zone, State = "Attack", Shots = 2, Cut = true, AtOnce = true },
            new Case { Enemy = Mage, State = Volley, Shots = 5, Left = true },
            new Case { Enemy = Zone, State = "Attack", Shots = 0, Left = true },
            new Case { Enemy = "OrbShootFamiliar", State = "Attack", Shots = 1, Kill = true },
            new Case { Enemy = "OrbShootFamiliar", State = "Attack", Shots = 0, Kill = true, Early = OrbShootsAfter - JustBefore },
            new Case { Enemy = WindCaster, State = "WindMageMultiShot", Shots = 0, Kill = true, Early = WindShootsAfter },
            new Case { Enemy = WindCaster, State = "WindMageMultiShot", Shots = 0, Kill = false, Early = WindShootsAfter },
            new Case { Enemy = WindCaster, State = "WindMageMultiShot", Shots = 0, Kill = false, Early = WindShootsAfter, MoreBlows = 2 },
            new Case { Enemy = "Archer", State = "Attack", Shots = 1, Kill = false },
            new Case { Enemy = "Archer", State = "Attack", Shots = 1, Kill = false, Fired = true },
            new Case { Enemy = "Archer", State = "Attack", Shots = 1, Kill = true, Fired = true },
            new Case { Enemy = "Archer", State = "Attack", Shots = 1, Kill = true, Fired = true, Slows = true },
            new Case { Enemy = Frost, State = "Attack", Shots = 2, Kill = false },
            new Case { Enemy = Frost, State = "Attack", Shots = 1, Kill = false, Fired = true },
            new Case { Enemy = Frost, State = "Attack", Turn = "FrostArcherIceTrap" },
            new Case { Enemy = Frost, State = "Attack", Turn = "FrostArcherIceTrap", Mid = true },
            new Case { Enemy = "WindArcher", State = "Attack", Turn = "WindArcherWindTrap", Inside = true },
            new Case { Enemy = "FlameArcher", State = "Attack", Turn = "FlameArcherFireBoomerang", Inside = true },
        };

        private static readonly string[][] ShortMoves = { new[] { Mage, "RandomTeleport" }, new[] { "Archer", "Dash" } };
        private const float MoveBy = 3f;
        private readonly Dictionary<string, List<string>> _moves = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrongMoves = new HashSet<string>();
        private static int _came; // teleports that came out of their portal, since the last order to arm on a guest
        private static Vector2? _went; // where the last teleport or dash goes
        private static readonly AccessTools.FieldRef<Enemy.DashState, Vector2> DashGoal =
            AccessTools.FieldRefAccess<Enemy.DashState, Vector2>("destinationPosition");
        private static readonly AccessTools.FieldRef<Enemy.RandomTeleportState, Vector2> TeleportGoal =
            AccessTools.FieldRefAccess<Enemy.RandomTeleportState, Vector2>("teleportLocation");

        private readonly Dictionary<string, List<string>> _counts = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrong = new HashSet<string>();
        private readonly HashSet<string> _missing = new HashSet<string>(); // cases that this game cannot play
        private readonly List<string> _landings = new List<string>();
        private bool _landedApart;
        private static Vector2? _landed;
        private int _shots;
        private static int _flown; // of a mage's and an archer's volleys
        private static string? _turn;
        private static Enemy? _turnsInside;    // host: this one uses the other skill in the call that draws its arrow
        private static int _drawSounds; // guest: arrows of flame and wind archers that sounded as they were drawn, since the same moment
        private static int _bowsBegun, _vainWaits; // guest: attacks with the bow since it is held late, and holds for an arrow that never came
        private static int _turnAt;       // host: so many have flown when it turns, 0: none
        private static float _turnAtTime; // host: not before this
        private static float _drawnAt = -1f, _lived = -1f; // the last shot of an archer's drawn, and how long it was there
        private const float BeforeNext = 0.12f; // after the first arrow; the frost archer's second flies 0.2 s after it
        private const string WindCaster = "WindMage";
        private const float WindShootsAfter = 0.875f; // by its own clock, which begins a frame after the attack. Shorter in a harder run, so it is asked
        private static readonly AccessTools.FieldRef<global::Mage.BaseSpreadShotState, float> CastTime =
            AccessTools.FieldRefAccess<global::Mage.BaseSpreadShotState, float>("castTime");
        private const float OrbShootsAfter = 0.49f; // and a copy goes on for 0.05 s after the host's length
        private const float BeforeSend = 0.03f; // so that the guest knows of the other skill before an arrow is due there
        private const float CopyLateSec = 0.2f; // more than an ordinary next state is held for (0.1 s), less than for a shot
        private const string Rest = "Idle";
        private const string Ice = "Frozen", Sign = "StunRecoverEmote", Coffin = "SuperCoffin";
        private static readonly string[] Ups = { "killed", "stunned", "stays" };
        private const string ShortOne = "short"; // hit as a message goes out, and struck out of the ice before the next one tells of it
        private const string ShortLate = "short-late"; // the same, a blow follows, and the guest hears of that before the word about the ice
        private const float IceWordLateSec = 0.25f; // so long stood the guest's game still
        private const float NextBlowSec = 0.1f;     // two messages: the word about the ice names the state after the ice, so only the one after that is later
        private static bool IsShort(string end) => end == ShortOne || end == ShortLate;
        private static readonly string[] Ices = Ups.Concat(new[] { ShortOne, ShortLate }).ToArray();
        private const int StunBlows = 4; // each makes a small boss's stun longer: 1.8 s. From five on the game counts them on the screen
        private const float StarsFrom = 2f; // of the usual stun of a mage, half a second; stars come with 0.63 s
        private const float FreezeSec = 1.5f, LongStun = 4f; // so long that stars show
        private static int _signs, _broken, _stars, _shocks;
        private static int _stood, _iceFrame; // how often ice broke that had been there for a frame at least; the frame in which the last came
        private const string ShockAndIce = "shock-and-ice";
        private readonly List<string> _shockTries = new List<string>();
        private bool _shocksWrong;
        private const string StarsKept = "stars-kept", StarsOver = "stars-over", StarsStay = "stars-stay", StarsOut = "stars-out";
        private const float StarsLastLook = 0.03f, StarsShorter = 0.04f; // the host's blow comes so long before its stars' end; the guest's end sooner by the other
        private bool _shortStars; // guest
        private StunEffect? _shortened;
        private readonly List<string> _starStays = new List<string>();
        private bool _starStaysWrong;
        private readonly List<string> _starOuts = new List<string>();
        private bool _starOutsWrong;
        private const float StarsLeft = 0.15f; // so long would they still have turned when the host's go
        private readonly List<string> _starEnds = new List<string>();
        private bool _starEndsWrong;
        private readonly List<string> _starTries = new List<string>();
        private bool _starsWrong;
        private readonly Dictionary<string, List<string>> _ices = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrongIces = new HashSet<string>();
        private readonly Dictionary<string, List<string>> _ups = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrongUps = new HashSet<string>();
        private const string Pit = "pit", Falling = "Fall";
        private static int _pitSparks;
        private static Vector2 _pitSpark;       // the last one
        private static Enemy? _slidesOn;        // host: its body goes on as the fall ends, before the news of its death
        private const float SlidesBy = 3f, SameSpark = 0.5f;
        private readonly Dictionary<string, List<string>> _pits = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrongPits = new HashSet<string>();
        private static readonly string[][] AtOnce = { new[] { "FrostSummoner", "FrostSummonerAttack" }, new[] { "FrostLancer", "FrostLancerIceLance" } };
        private static int _held;
        private int _faultsBefore;
        private readonly Dictionary<string, List<string>> _atOnces = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _wrongAtOnces = new HashSet<string>();
        private const string OnTheBow = "on-the-bow", Bowman = "Archer", OrbHealth = "orb-health", Caller = "Summoner", CallsOrbs = "SummonChargeOrbs";
        private const float DrawSec = 3f, OrbSec = 3f; // an arrow is let go, called orbs have started
        private const string Whose = "nameless-shots";
        private static readonly HashSet<string> _named = new HashSet<string>(); // kinds of enemies known to have made a shot that does not say so
        private readonly List<string> _namelessTries = new List<string>();
        private bool _namelessWrong;
        private const string OrbCaller = "orb-caller", SuperCaller = "SuperSummoner", SuperCalls = "SuperSummonerOrbMinion";
        private readonly List<string> _callerTries = new List<string>();
        private bool _callersWrong;
        private const string FullCaller = "full-caller", CallsRevolving = "SummonRevolveOrbs";
        private readonly List<string> _fullTries = new List<string>();
        private bool _fullWrong;
        private static int _glows; // of summoners on this screen
        private const float ZoneShootsAfter = 0.45f; // the first arrows come 0.53 s after its attack began
        private static bool _leaves, _toldLate; // guest: the next attack is one that the host's enemy leaves; it is in it
        private static readonly Dictionary<Projectile, float> _seenAt = new Dictionary<Projectile, float>(); // a wind zone enemy's arrows
        private const float EndsWithin = 1.5f; // as far as ShotEnd looks
        private static bool _wordEarly; // guest: the word comes while the arrow is on the bow
        private static Projectile? _onBow; // that arrow
        private static Vector2 _heldAt;
        private static int _early, _letGo, _endedThere;
        private const string OnTheHand = "on-the-hand", Thrower = "EarthMage", ShootsRock = "EarthMageShootRock";
        private readonly List<string> _rocks = new List<string>();
        private bool _rocksWrong;
        private sealed class Swing
        {
            internal string Case = "", Enemy = "";
            internal bool Kill, Wrong, AtTheEdge;
            internal int Blows = 1, Sounds = 1; // Sounds: so many are heard before it is hit, and in all
            internal float Away = Beside;
            internal readonly List<string> Tries = new List<string>();
        }

        private const float OutOfItsLeap = 6f; // one that touches a wizard bounces back before it bites
        private readonly Swing[] _swingCases =
        {
            new Swing { Case = "Knight-swing-sound", Enemy = "Knight" },
            new Swing { Case = "Rogue-swing-sound", Enemy = "Rogue" },
            new Swing { Case = "Knight-swing-sound-blows", Enemy = "Knight", Blows = 3 },
            new Swing { Case = "Knight-swing-sound-killed", Enemy = "Knight", Kill = true },
            new Swing { Case = "Mimic-bite", Enemy = "MimicEnemy", Away = OutOfItsLeap },
            new Swing { Case = "Mimic-bite-killed", Enemy = "MimicEnemy", Away = OutOfItsLeap, Kill = true },
            new Swing { Case = "Mimic-killed-as-it-bites", Enemy = "MimicEnemy", Away = OutOfItsLeap, Kill = true, AtTheEdge = true },
            new Swing { Case = "Lancer-killed-as-it-winds-up", Enemy = "Lancer", Kill = true, AtTheEdge = true, Sounds = 2 },
        };
        private const float AfterSoundSec = 0.034f; // two frames: the mod asks for one to be sure
        private static int _swings; // sounds of an enemy's swing on this screen, or bites of a mimic, or a lancer's wind-up
        private static int _blows;  // of these only the sound of the blow itself: a lancer's two wind-ups come before it
        private const string SwingToTheEdge = "swing-to-the-edge";
        private static bool _swingLate; // guest: the next attack begins late, and what comes after it does not
        private readonly List<string> _bows = new List<string>(), _orbTries = new List<string>();
        private bool _bowsWrong, _orbsWrong;
        private static readonly List<string> _orbs = new List<string>(); // health and maximum of each orb as it starts
        private const string Zone = "WindZoneEnemy";
        private static Enemy? _atOnce;           // host: it goes on as soon as it has shot
        private static bool _late;              // guest: its copy shoots later than it would
        private static bool _thisOne;           // guest: in the attack that it is in
        private static bool _napsOnce;          // guest: its copy shoots in the second picture after the standstill
        private static int _nappedInFrame;
        private static float? _due;

        public LastShotsProof(IScenarioHost test, int number) : base(test, false)
        {
            _part = number;
            _present = this;
            Projectile.projectileSpawnEvent += shot => { if (shot is EnemyFireball || shot.parentEntity is Archer || shot.parentEntity is WindZoneEnemy || shot.parentEntity is WindMage) { _shots++; _seenAt[shot] = Time.unscaledTime; } };
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShotTakeBack), "GoOut"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(TakenBack)));
            Projectile.projectileSpawnEvent += shot => { if (IsHeld(shot)) _held++; };
            Projectile.projectileSpawnEvent += shot => { if (EnemyShots.MakerOf(shot) is Entity maker) _named.Add(maker.GetType().Name); };
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(global::Mage.BaseSpreadShotState), "FireProjectile"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Flies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(global::Mage.BaseSpreadShotState), "ExecuteSkill"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(ShootsLater)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PowerUpEffect), "Activate"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Glows)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), "Emit"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Appears)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(StunEffect), "Play"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HasStars)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDotEffect), "Init"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(IsShocked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrozenOverlay), "Freeze"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(IceIsMade)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrozenOverlay), "LetItGo"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(Thaws)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitSparkEmitter), "EmitSingle"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Sparks)));
            var zone = typeof(WindZoneEnemy.WindZoneAttackState);
            foreach (var shooting in new[] { typeof(global::Mage.BaseSpreadShotState), zone })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(shooting, "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Begins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ZoneEnemy.ZoneRepositionState), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(IsThereAlready)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(zone, "ExecuteAttack"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(ShootsLater)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(zone, "ShootArrows"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(GoesOn)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindLancer.WindLancerWindSlamState), "OnLanding"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Lands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), "Update"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HoldsArrow)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), "ReleaseProjectile"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(LetsArrowGo)));
            var rock = typeof(EarthMage.EarthMageShootRockState);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(rock, "WindupUpdate"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HoldsRock)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(rock, "ThrowBoulder"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(LetsRockGo)),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(ArrowFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy), "ApplyGlobalStats"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Starts)) { priority = Priority.Last });
            foreach (var bow in new[] { typeof(Archer.ArcherAttackSkillState), typeof(FrostArcher.FrostArcherAttackState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(bow, "ReleaseProjectile"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(ArrowFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderLancer.ThunderLancerPiercingShockState), "OnTargetHit"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(Meets)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderLancer.ThunderLancerThunderJavelinState), "OnLanding"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Lands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderLancer.ThunderLancerThunderJavelinState), "CreateLanceStrike"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Throws)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Lancer.LancerAttackStateRotational), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(LancerSwings)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthLancer.EarthLancerSpearSpikeState), "CreateSpearSpike"),
                postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(SpikeComes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.AttackState), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(SwingBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.AttackState), "PlayAttackAudio"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(MaySound)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HasSounded)));
            // A rogue's has both of its own.
            foreach (var its in new[] { typeof(Rogue.RogueAttackState), typeof(MimicEnemy.MimicAttackState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(its, "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(SwingBegins)));
            _noClonePortal = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy), "SpawnEnemyPortal"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(NoPortalByTheTest)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MimicEnemy), "PlayChompEffect"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Bites)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(MecanimEvents), "PlayAudioWithDistance"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Winds)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), "AttackComesFirst"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(WaitsForTheEdge)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Rogue.RogueAttackState), "Update"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(MaySound)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HasSounded)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Lancer.LancerLeapAttackState), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Leaps)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.DashState), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Dashes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.RandomTeleportState), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Teleports)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.RandomTeleportState), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(ComesOut)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueThunderDropState), "OnMoveEnd"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Drops)));
            foreach (var heard in new[] { typeof(OrbChargeFamiliar.OrbChargeAttackState), typeof(Archer.ArcherAttackSkillState), typeof(FrostLancer.FrostLancerIceBeamState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(heard, "Update"),
                    prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(HeardBefore)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HeardAfter)));
            foreach (var setsOff in SetOffs.Concat(SetOffsInUpdate))
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(setsOff, SetOffs.Contains(setsOff) ? "ExecuteSkill" : "Update"),
                    prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(HeardBefore)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HeardAfter)));
            foreach (var part in new[]
            {
                AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), "AttackTarget"), AccessTools.DeclaredMethod(typeof(WindLancer.WindLancerWindFlurryState), "CreateWindFlurry"),
                AccessTools.DeclaredMethod(typeof(WindRogue.WindRogueWindShurikenState), "CreateWindShuriken"), AccessTools.DeclaredMethod(typeof(WindRogue.WindRogueSlicingBarrageState), "CreateSlice"),
                AccessTools.DeclaredMethod(typeof(ThunderArcher.ThunderArcherThunderSpreadState), "CreateShockArrow"),
            })
                F4Patches.Harmony.Patch(part, postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(OnePart)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OrbChargeFamiliar.OrbChargeAttackState), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(OverBefore)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(OverAfter)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BlobRoller.BlobRollState), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(HeardBefore)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HeardAfter)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BlobRoller.BlobRollState), "FixedUpdate"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(StepsNow)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), nameof(EnemyStateSync.SoundOfTheRoll)),
                prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(HumsAlone)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(HummedAlone)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindKnight.WindKnightWindSlashState), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Slashes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMage.EarthMageShootRockState), "ExecuteSkill"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Slashes)));
            F4Patches.Harmony.Patch(RollsAPlace, postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(FindsAPlace)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SuperRogue.SuperRogueStealthState), "ToggleStealth"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Hides)));
            PatchMore();
            PatchMimic(); // LastShotsMimic.cs
            PatchEnds(); // LastShotsEnds.cs
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy), "HandleExtraSkills"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(NoOtherSkill)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrostArcher.FrostArcherAttackState), "Update"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(Turns)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), "Update"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(DrawsWhenTold)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), "OnEnter"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(BowBegins)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: new HarmonyMethod(typeof(LastShotsProof), nameof(DrawSounds)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(ShotHolds), nameof(ShotHolds.Add)), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(WasHeld)));
            // How long the last shard was there, if the attack ended with it still on the bow.
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrostArcher.FrostArcherAttackState), "OnExit"), postfix: new HarmonyMethod(typeof(LastShotsProof), nameof(Ends)));
            Projectile.projectileSpawnEvent += shot =>
            {
                if (!(shot.parentEntity is Archer)) return;
                _drawnAt = Time.unscaledTime;
                _lived = -1f;
            };
        }

        // Its aim is fixed by then, and it is let go some tenths of a second later.
        private static void HoldsArrow(Archer.ArcherAttackSkillState __instance)
        {
            if (__instance.lineLocked && !__instance.projectileReleased) TellsEarly(__instance.currentProjectile);
        }

        private static void HoldsRock(EarthMage.EarthMageShootRockState __instance, Boulder ___currentSR)
        {
            RockWaits(__instance);
            TellsEarly(___currentSR);
        }

        private static void TellsEarly(Projectile? arrow)
        {
            if (!_wordEarly || arrow == null) return;
            _wordEarly = false;
            _early++;
            _onBow = arrow;
            _heldAt = arrow.transform.position;
            PropSync.EndsAt(new Rebound { Flight = AttackDice.SeedOf(arrow), Target = 0, X = _heldAt.x, Y = _heldAt.y });
        }

        private static void LetsArrowGo(Archer.ArcherAttackSkillState __instance) => LetsGo(__instance.currentProjectile);
        private static void LetsRockGo(Boulder ___currentSR) => LetsGo(___currentSR);

        private static void LetsGo(Projectile? arrow)
        {
            if (_early == 0 || !ReferenceEquals(arrow, _onBow)) return;
            if (arrow != null && arrow.gameObject.activeInHierarchy && !arrow.flagForReset) _letGo++;
            else _onBow = null; // it went out on the bow
        }

        private static void FollowArrow()
        {
            if (_letGo == 0 || _onBow is null) return;
            bool over = _onBow == null || _onBow.flagForReset;
            if (over) _endedThere++;
            if (over || Vector2.Distance(_onBow!.transform.position, _heldAt) > EndsWithin) _onBow = null;
        }

        private static void Starts(Enemy __instance)
        {
            if (__instance.GetType() == typeof(Rogue)) _clonesBegin.Add($"{__instance.health.CurrentHealthValue} of {__instance.health.healthStat.ModifiedValue:F0}");
            if (__instance is OrbChargeFamiliar) _orbs.Add($"{__instance.health.CurrentHealthValue} of {__instance.health.healthStat.ModifiedValue:F0}");
        }

        private static void Glows(Transform __0)
        {
            if (__0 != null && __0.GetComponentInParent<Summoner>() != null) _glows++;
        }

        private static string OrbsNow() => _orbs.Count == 0 ? "none" : string.Join(", ", _orbs.ToArray());

        // A shot that the mod takes back so soon that nobody can have noticed it does not count. One that stays longer does.
        private void Forget(Projectile shot)
        {
            if (_seenAt.TryGetValue(shot, out float seen) && Time.unscaledTime - seen <= ShowsUntil) _shots--;
            _seenAt.Remove(shot);
        }

        private static LastShotsProof? _present;
        private static void TakenBack(Projectile shot) => _present?.Forget(shot);

        private static void Appears(ParticleEffect __instance)
        {
            if (__instance.gameObject.name.StartsWith(Sign, StringComparison.Ordinal)) _signs++;
        }

        // After the mod has decided whether this one breaks here, and before the game forgets whose ice it was.
        private static void Thaws(bool __0, Transform ___targetTrans)
        {
            if (__0 || ___targetTrans == null) return;
            _broken++;
            // Only ice whose making was noted: without that every ice would have stood for a frame.
            if (_iceFrame > 0 && Time.frameCount > _iceFrame) _stood++;
            _iceFrame = 0;
        }

        // Not when ice that is there already is asked for once more, as the mod does to break it.
        private static void IceIsMade(FrozenOverlay __instance)
        {
            if (!__instance.gameObject.activeSelf) _iceFrame = Time.frameCount;
        }

        private static bool IsHeld(Projectile shot) => shot.parentEntity is FrostSummoner || shot.parentEntity is FrostLancer;

        // Made, still there, errors.
        private string HeldNow() => string.Format(CultureInfo.InvariantCulture, "{0} made, {1} left, {2} errors",
            _held, SceneThings.All<Projectile>().Count(IsHeld), NetManager.HandlerFaults - _faultsBefore);

        // Only the spark of a fall goes from the enemy to a place two units below it.
        private static void Sparks(Vector3 __1, Vector3 __2)
        {
            if ((__2 - __1 - 2f * Vector3.down).sqrMagnitude < 0.0001f)
            {
                _pitSparks++;
                _pitSpark = __1;
                if (_slidesOn != null) _slidesOn.transform.position += SlidesBy * Vector3.right;
                _slidesOn = null;
            }
        }

        private static void Dashes(Enemy.DashState __instance) => _went = DashGoal(__instance);
        private static void Teleports(Enemy.RandomTeleportState __instance)
        {
            _went = TeleportGoal(__instance);
            if (_portalLate) ChaosStopwatch.Refresh(__instance.windupStopwatchID, PortalLateSec);
        }

        private static void ComesOut() => _came++;
        private static void Drops() => _dropped++;

        private static readonly List<Type> SetOffs = new List<Type>
        {
            typeof(Enemy.LungeState), typeof(ThunderLancer.ThunderLancerPiercingShockState), typeof(ThunderKnight.ThunderKnightThunderChargeState),
            typeof(ThunderRogue.ThunderRogueTeleStabState), typeof(WindLancer.WindLancerWindLanceState), typeof(WindLancer.WindLancerWindFlurryState),
            typeof(WindRogue.WindRogueWindShurikenState), typeof(WindRogue.WindRogueSlicingBarrageState),
            typeof(ThunderArcher.ThunderArcherThunderSpreadState),
        };
        private static readonly List<Type> SetOffsInUpdate = new List<Type>
        {
            typeof(Enemy.DiagonalDashState), typeof(SuperLancer.SuperLancerRainLanceState), typeof(SuperArcher.SuperArcherSpreadShotState),
        };

        private static bool WasHeard(IState state) => state is OrbChargeFamiliar.OrbChargeAttackState rush ? Rushes(rush)
            : state is BlobRoller.BlobRollState roll ? Hum(roll) != null
            : SetOffs.Contains(state.GetType()) || SetOffsInUpdate.Contains(state.GetType()) || state is Enemy.LungeState ? EnemyStateSync.HasSetOff(state)
            : state is FrostLancer.FrostLancerIceBeamState beam ? BeamStarted(beam) : ArcherVolley.Sounded(state);

        // The game rolls three places around the wizard for the teleport and stays if a wall or a pit is at all of them. Here that was so in 14 of 20 blows
        // (last-shots 2026-12-29_03-38-56, _04-05-04, _04-27-19). The test lets this one rogue roll on: the places are the game's own all the same.
        private const int MostRolls = 100;
        private static Enemy.SkillState? _findsPlace;
        private static bool _rolls;
        private static readonly System.Reflection.MethodInfo RollsAPlace = AccessTools.Method(typeof(Enemy.RandomTeleportState), "LocationIsReady");

        private static void FindsAPlace(Enemy.RandomTeleportState __instance, ref bool __result)
        {
            if (_rolls || !ReferenceEquals(__instance, _findsPlace)) return;
            _rolls = true;
            try
            {
                for (int i = 0; i < MostRolls && !__result; i++) __result = (bool)RollsAPlace.Invoke(__instance, null);
            }
            finally { _rolls = false; }
        }

        private static void Hides(bool __0)
        {
            if (!__0) _heard++;
        }

        private static void Slashes() => _heard++;

        private static void HasStars(bool __runOriginal)
        {
            if (__runOriginal) _stars++;
        }

        private static void IsShocked(Entity ___parentEntity)
        {
            if (___parentEntity is Player wizard && wizard.playerID == Guest) _shocks++;
        }

        private static void OnePart()
        {
            _parts++;
            _partAt = Time.time;
        }

        private static readonly AccessTools.FieldRef<OrbChargeFamiliar.OrbChargeAttackState, bool> RushIsOver =
            AccessTools.FieldRefAccess<OrbChargeFamiliar.OrbChargeAttackState, bool>("attackComplete");
        private static readonly AccessTools.FieldRef<Movement, float> DashLeft = AccessTools.FieldRefAccess<Movement, float>("dashTimer");

        private static void OverBefore(OrbChargeFamiliar.OrbChargeAttackState __instance, out bool __state) => __state = RushIsOver(__instance);

        private static void OverAfter(OrbChargeFamiliar.OrbChargeAttackState __instance, bool __state)
        {
            if (!__state && RushIsOver(__instance)) _parts++;
        }

        // Of 50 steps a second and 60 pictures one picture in six has none: here none has.
        private static bool _stepLate;
        private static bool _goalGone;
        private static readonly AccessTools.FieldRef<BlobRoller.BlobRollState, Transform?> RollsAt = AccessTools.FieldRefAccess<BlobRoller.BlobRollState, Transform?>("targetTrans");

        private static bool StepsNow(BlobRoller.BlobRollState __instance)
        {
            if (_goalGone && EnemyStateSync.ComingOff) RollsAt(__instance) = null;
            return !_stepLate || EnemyStateSync.ComingOff;
        }

        // The hum that a copy makes up without that step.
        private static void HumsAlone(BlobRoller.BlobRollState __0, out bool __state) => __state = Hum(__0) == null;

        private static void HummedAlone(BlobRoller.BlobRollState __0, bool __state)
        {
            if (__state && Hum(__0) != null && _goalGone) _heard++;
        }

        private static void HeardBefore(IState __instance, out bool __state) => __state = WasHeard(__instance);

        private static void HeardAfter(IState __instance, bool __state)
        {
            if (!__state && WasHeard(__instance)) _heard++;
        }

        private static void Ends()
        {
            if (_drawnAt >= 0f && _lived < 0f) _lived = Time.unscaledTime - _drawnAt;
        }

        private static void ArrowFlies(bool __runOriginal)
        {
            if (!__runOriginal) return; // held back
            if (++_flown == _turnAt) _turnAtTime = Time.time + BeforeNext;
        }

        // Only when this test says so. The archer asks right after it has drawn its arrow, in the same call.
        private static bool NoOtherSkill(Enemy __instance, ref bool __result)
        {
            if (_nobodyLeft) return true; // Archer-nobody-left is about what the game does then
            __result = _turn != null && _turnsInside != null && ReferenceEquals(__instance, _turnsInside) && __instance.fsm.currentState is Archer.ArcherAttackSkillState;
            if (!__result) return false;
            string turn = _turn!;
            _turn = null;
            _turnsInside = null;
            __instance.fsm.ChangeState(turn, false);
            return false;
        }

        // Its first update waits until a message has told of the attack, or the guest would not show it.
        private static bool DrawsWhenTold(Archer.ArcherAttackSkillState __instance) =>
            _turnsInside == null || !ReferenceEquals(__instance.parent, _turnsInside) || IsTold(_turnsInside);

        private static void BowBegins() => _bowsBegun++;

        private static void DrawSounds(string __0)
        {
            if (__0 == "FireArrowStart" || __0 == "WindBuildup") _drawSounds++;
        }

        private static void WasHeld(string who, bool fired)
        {
            if (!fired && who.StartsWith("WindArcher", StringComparison.Ordinal)) _vainWaits++;
        }

        private static bool Turns(FrostArcher.FrostArcherAttackState __instance)
        {
            if (!NetManager.IsHost || _turn == null) return true;
            if (_turnAt > 0 && (_flown < _turnAt || Time.time < _turnAtTime)) return true;
            if (EnemyStateSync.IdOf(__instance.fsm) is EnemyNetId archer && archer.Span.IsTold)
            {
                __instance.fsm.ChangeState(_turn, false);
                _turn = null;
            }
            return false;
        }

        private static void Begins()
        {
            if (_leaves)
            {
                _leaves = false;
                _toldLate = EnemyStateSync.HoldsStates = true;
                EnemyStateSync.HoldsFor = LeftFor;
            }
            _thisOne = _late;
            _due = null;
        }

        private static void StandsStill(float waited)
        {
            if (_nappedInFrame > 0 || waited < 0.06f) return;
            _nappedInFrame = Time.frameCount;
            LaneLink.Nap(250);
        }

        private static bool ShootsLater()
        {
            if (!_thisOne) return true;
            if (_napsOnce) return _nappedInFrame > 0 && Time.frameCount > _nappedInFrame + 1;
            _due ??= Time.time + CopyLateSec;
            return Time.time >= _due.Value;
        }

        private static void GoesOn(WindZoneEnemy.WindZoneAttackState __instance)
        {
            // Guest: now it hears that the host's has left the attack.
            if (_toldLate) _toldLate = EnemyStateSync.HoldsStates = false;
            if (_atOnce == null || _atOnce.fsm != __instance.fsm) return;
            _atOnce = null;
            __instance.fsm.ChangeState(Rest, true);
        }

        // Guest: the place that its copy rolls to walk to is where it stands. By itself that comes about once in 36 times.
        // Without the fix (EnemyStateSync.EndState without ZoneRepositionState) the comparison misses each WindAmbience of the host on the guest.
        private static void IsThereAlready(ZoneEnemy.ZoneRepositionState __instance, ref Vector2 ___targetLocation)
        {
            if (NetManager.IsHost) return;
            Diagnostics.SyncRecorder.StepApart("the enemy is already where it wants to go");
            ___targetLocation = __instance.parent.transform.position;
        }

        private static void Lands(Lancer.LancerLeapAttackState __instance) => _landed = __instance.parent.transform.position;

        private static void LancerSwings() => _lanced++;

        private static void Throws(Lancer.LancerLeapAttackState __instance)
        {
            _javelins++;
            if (!LancerJump.Jumped(__instance)) _fromTheGround++;
        }
        private static void SpikeComes() => _spikes++;

        // Guest: only the leap is held late. The blow after it must come as it would, or the copy would throw by itself before it.
        private static void Leaps() => EnemyStateSync.HoldsStates = false;

        private static void SwingBegins()
        {
            if (_swingLate) _swingLate = EnemyStateSync.HoldsStates = false;
        }

        private static void MaySound(bool ___soundPlayed, out bool __state) => __state = ___soundPlayed;

        private static void HasSounded(Enemy.AttackState __instance, bool ___soundPlayed, bool __state)
        {
            if (___soundPlayed && !__state && !(__instance is MimicEnemy.MimicAttackState))
            {
                _swings++;
                _blows++;
            }
        }

        private static void Bites(bool __runOriginal)
        {
            if (__runOriginal) _swings++;
        }

        private const string WindsUp = "LancerAttackWindup"; // twice in the picture of a lancer's attack: as it begins, and 0.067 s later

        private static void Winds(MecanimEvents __instance, string __0, bool __runOriginal)
        {
            if (__runOriginal && __0 == WindsUp && __instance.GetComponentInParent<Lancer>() != null) _swings++;
        }

        private static bool _diesAtTheEdge, _diedAtTheEdge; // guest: the death waits for the last frame before a mimic's bite, or a lancer's second sound; one has died so

        // After the mod's own answer, which has also noted that this one is dying.
        private static void WaitsForTheEdge(EnemyDeath death, ref bool __result)
        {
            if (!_diesAtTheEdge || !(EnemyStateSync.NetIdOf(death.Id)?.Entity is Enemy enemy) || !(enemy is MimicEnemy || enemy is Lancer) || !(enemy.fsm.currentState is Enemy.AttackState)) return;
            var clips = enemy.anim.GetCurrentAnimatorClipInfo(0);
            var last = clips.Length == 0 ? null : clips[0].clip.events.LastOrDefault(e => e.functionName == PictureTwice.Bite || e.stringParameter == WindsUp);
            __result = true; // its attack comes first
            if (last == null) return; // the picture is not on yet
            float left = last.time - enemy.anim.GetCurrentAnimatorStateInfo(0).normalizedTime * clips[0].clip.length;
            if (left > Time.deltaTime * enemy.anim.speed) return;
            __result = false;
            _diedAtTheEdge = left > 0f;
            _diesAtTheEdge = false;
        }

        private static bool Meets() => !_blind;

        private static void Flies(Projectile __0) { if (__0 is EnemyFireball) _flown++; }

        private string Seen => $"{_shots} ({_flown} flown)";
        private string Drawn() => string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:F3}", _shots, _flown, _lived);

        private static readonly string[] SetsApart = { "late", "late-still", "stars-short", "leaves", "word-early", "swing-late", SwingToTheEdge, PortalLate, RockLags, "step-late", "blind", Deaf, "hold", "hold-long", "hold-behind", "until-blow" };

        protected override void Obey(string[] order, bool isNew, float now)
        {
            FollowArrow();
            ShortenStars();
            if (ObeyMore(order, isNew)) return; // LastShotsMore.cs
            if (isNew && order[1] == "arm")
            {
                _wordEarly = false;
                _onBow = null;
                _early = _letGo = _endedThere = _swings = _blows = _glows = 0;
                _swingLate = _diesAtTheEdge = _diedAtTheEdge = false;
                _orbs.Clear();
                _named.Clear();
                _shots = _flown = _javelins = _fromTheGround = _spikes = 0;
                _napsOnce = false;
                _nappedInFrame = 0;
                EnemyStateSync.StillAttacks = null;
                _late = _thisOne = _blind = _portalLate = _leaves = _toldLate = _stepLate = _goalGone = false;
                _seenAt.Clear();
                _landed = _went = null;
                _shortStars = false;
                _came = _dropped = _heard = _parts = _stars = _shocks = 0;
                EnemyStateSync.HoldsStates = EnemyStateSync.HoldsUntilBlow = false;
                EnemyStateSync.HoldsFor = EnemyStateSync.UsualHold;
                _turnAt = 0;
                _turnsInside = null;
                _drawnAt = _lived = -1f;
                if (!Test.IsHostRole) ShotPlaceSync.Places = new List<Vector2>();
            }
            if (isNew && !Test.IsHostRole && Array.IndexOf(SetsApart, order[1]) >= 0) Diagnostics.SyncRecorder.StepApart(order[1]);
            // The host's test reads its own orders too: a host that was late as well would show nothing.
            if (isNew && (order[1] == "late" || order[1] == "late-still")) _late = !Test.IsHostRole;
            if (isNew && order[1] == "late-still")
            {
                _napsOnce = !Test.IsHostRole;
                EnemyStateSync.StillAttacks = Test.IsHostRole ? null : (Action<float>)StandsStill;
            }
            if (isNew && order[1] == "stars-short") _shortStars = !Test.IsHostRole;
            if (isNew && order[1] == "leaves") _leaves = !Test.IsHostRole;
            if (isNew && order[1] == "word-early") _wordEarly = !Test.IsHostRole;
            if (isNew && (order[1] == "swing-late" || order[1] == SwingToTheEdge)) _swingLate = EnemyStateSync.HoldsStates = !Test.IsHostRole;
            if (isNew && order[1] == SwingToTheEdge) _diesAtTheEdge = !Test.IsHostRole;
            if (isNew && order[1] == PortalLate) _portalLate = !Test.IsHostRole;
            if (isNew && order[1] == "step-late") _stepLate = !Test.IsHostRole;
            if (isNew && order[1] == "step-late" && order[2] == "goal-gone") _goalGone = !Test.IsHostRole;
            if (isNew && order[1] == "blind") _blind = !Test.IsHostRole;
            if (isNew && (order[1] == "hold" || order[1] == "hold-long" || order[1] == "hold-behind")) EnemyStateSync.HoldsStates = !Test.IsHostRole;
            if (isNew && order[1] == "hold-behind") EnemyStateSync.HoldsFor = BehindFor;
            if (isNew && order[1] == "hold-long") EnemyStateSync.HoldsFor = HeldFor;
            if (isNew && order[1] == "until-blow")
            {
                EnemyStateSync.HoldsUntilBlow = !Test.IsHostRole;
                _held = 0;
                _faultsBefore = NetManager.HandlerFaults;
            }
            if (isNew && order[1] == "hold") _bowsBegun = _vainWaits = _drawSounds = 0;
            if (isNew && order[1] == FromNowOn) _lanced = 0;
            if (isNew && order[1] == FromNowOn) _heard = _parts = 0;
            Answer(order, order[1] == "late" || order[1] == "late-still" || order[1] == "swing-late" || order[1] == SwingToTheEdge || order[1] == "leaves" || order[1] == "word-early" || order[1] == "blind" || order[1] == PortalLate || order[1] == FromNowOn || order[1] == "hold" || order[1] == "hold-long" || order[1] == "hold-behind" || order[1] == "until-blow" || order[1] == "step-late" ? "ready"
                : order[1] == "held" ? HeldNow()
                : order[1] == "swings" ? _swings.ToString(CultureInfo.InvariantCulture)
                : order[1] == "swings-at-the-edge" ? _swings.ToString(CultureInfo.InvariantCulture) + (_diedAtTheEdge ? "" : " missed")
                : order[1] == "bow" ? $"{_early} early, {_letGo} let go, {_endedThere} ended there"
                : order[1] == "orbs" ? OrbsNow()
                : order[1] == "callers" ? CallersNow()
                : order[1] == "glows" ? _glows.ToString(CultureInfo.InvariantCulture)
                : order[1] == "named" ? NamedNow()
                : order[1] == "spikes" ? _spikes.ToString(CultureInfo.InvariantCulture)
                : order[1] == "lancer-swings" ? _lanced.ToString(CultureInfo.InvariantCulture)
                : order[1] == "javelins" ? _javelins.ToString(CultureInfo.InvariantCulture) + (_fromTheGround > 0 ? " without a jump" : "") : order[1] == "landing" ? Place(_landed) : order[1] == "went" ? Place(_went) : order[1] == "drops" ? _dropped.ToString(CultureInfo.InvariantCulture) : order[1] == "came" ? _came.ToString(CultureInfo.InvariantCulture)
                : order[1] == "heard" ? _heard.ToString(CultureInfo.InvariantCulture)
                : order[1] == "stars-now" ? StarsNow
                : order[1] == "stars" ? _stars.ToString(CultureInfo.InvariantCulture)
                : order[1] == "shocks" ? _shocks.ToString(CultureInfo.InvariantCulture)
                : order[1] == "parts" ? _parts.ToString(CultureInfo.InvariantCulture)
                : order[1] == "waits" ? $"{_bowsBegun} {_vainWaits} {_drawSounds}"
                : order[1] == "signs" ? _signs.ToString(CultureInfo.InvariantCulture)
                : order[1] == "ice" ? IceNow(order[2] == ShortLate)
                : order[1] == "sparks" ? string.Format(CultureInfo.InvariantCulture, "{0} {1:F2} {2:F2}", _pitSparks, _pitSpark.x, _pitSpark.y)
                : order[1] == "lance" || order[1] == "stream" ? Bursts() : order[1] == "drawn" ? Drawn()
                : order[1] == "arm" || order[1] == "came" || order[1] == "count" ? Seen
                // An order that nobody answers looked like one that is not obeyed yet, for its whole limit (step-late, last-shots 2026-12-29_03-15-02).
                : "no answer to the order " + order[1]);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            yield return Until("wizards-free", 30f, () => Wizard(0).fsm.currentStateName != "Paused");
            _home = Wizard(0).transform.position;
            if (!FindRoom())
            {
                Test.Fail("room", $"no free ground around {_home}");
                yield break;
            }
            foreach (var row in Mine)
            {
                for (int i = 0; i < row.Tries; i++)
                    foreach (var step in row.Steps)
                        if (WantedOf(row, step.Key)) yield return step.Value();
                if (row.Last == ArmHeld && Test.Wants(ArmHeld)) yield return AskArms();
            }
        }

        // One row: steps that belong together, in the order in which one try of each is played.
        private sealed class Row
        {
            public int Tries = LastShotsProof.Tries;
            public readonly List<KeyValuePair<string, Func<IEnumerator>>> Steps = new List<KeyValuePair<string, Func<IEnumerator>>>();
            public string Last = ""; // is judged from what the others show

            internal Row Add(string name, Func<IEnumerator> step)
            {
                Steps.Add(new KeyValuePair<string, Func<IEnumerator>>(name, step));
                return this;
            }
        }

        private const int Parts = 3;
        private readonly int _part;
        private List<Row>? _rows, _mine;
        private List<Row> AllRows => _rows ??= Rows().ToList();

        // Those of this part; all of them if steps were asked for by name.
        private List<Row> Mine => _mine ??= Test.OnlySome ? AllRows : Shared();

        private List<Row> Shared()
        {
            var parts = StepParts.Deal(AllRows.Select(row => row.Tries * row.Steps.Count).ToArray(), Parts);
            return AllRows.Where((row, i) => parts[i] == _part).ToList();
        }

        // run-autotest.ps1 -Cells: only the steps that it names, and what these need: ThrowEnds[0] measures when a lancer throws, and the arm of a mage is looked at in all of its tries.
        private bool WantedOf(Row row, string name) =>
            Test.Wants(name) || row.Last != "" && Test.Wants(row.Last) || name == Throw && ThrowEnds.Any(Test.Wants);

        // A new step gets its row here, or Judge fails the run (steps-in-rows).
        private IEnumerable<Row> Rows()
        {
            var mages = new Row { Last = ArmHeld };
            foreach (var one in Cases.Where(c => c.Enemy == Mage && !c.Slows)) mages.Add(one.Name, () => TryUnlessMissing(one));
            yield return mages;
            foreach (var one in Cases.Where(c => c.Enemy != Mage || c.Slows)) yield return Of(one.Name, () => TryUnlessMissing(one));
            foreach (var move in ShortMoves)
                foreach (string end in ShortEnds(move[1])) yield return Of(NameOf(move[0], move[1], end), () => TryShort(move[0], move[1], end, 0));
            yield return Of(Landing, () => TryLanding());
            yield return Of(Lance, () => TryLance());
            foreach (var swing in _swingCases) yield return Of(swing.Case, () => TrySwing(swing, 0));
            yield return Of(StreamCase, () => TryStream(true));
            yield return Of(NoStream, () => TryStream(false));
            yield return Of(Jump, () => TryJump());
            yield return Of(Drop, () => TryDrop());
            foreach (var heard in _heardCases) yield return Of(heard.Case, () => TryHeard(heard));
            var throws = new Row();
            foreach (string how in ThrowEnds) throws.Add(how, () => TryThrow(how));
            yield return throws;
            yield return Of(SpikeCase, () => TrySpikes(0));
            foreach (string end in Ups) yield return Of("up-" + end, () => TryUp(end, 0));
            foreach (string end in Ices) yield return Of("ice-" + end, () => TryIce(end, 0));
            yield return Of(StarsKept, () => TryStars(0));
            yield return Of(StarsOver, () => TryStarsOver(0));
            yield return Of(StarsStay, () => TryStarsStay(0));
            yield return Of(StarsOut, () => TryStarsOut(0));
            yield return Of(ShockAndIce, () => TryShockAndIce());
            foreach (bool late in new[] { false, true }) yield return Of(PitName(late), () => TryPit(late));
            foreach (var one in AtOnce)
                foreach (bool kill in new[] { true, false }) yield return Of(AtOnceName(one[0], kill), () => TryAtOnce(one[0], one[1], kill, 0));
            yield return Of(OnTheBow, () => TryBow(Bowman, "Attack", 0));
            yield return Of(OnTheHand, () => TryBow(Thrower, ShootsRock, 0));
            yield return Of(OrbHealth, () => TryOrbs(0));
            yield return Of(OrbCaller, () => TryCallers());
            yield return Of(FullCaller, () => TryFullCaller(0));
            var nameless = new Row { Tries = 1 };
            foreach (var one in EnemyShots.Nameless) nameless.Add(Whose, () => TryNameless(one.Key, 0));
            yield return nameless;
            foreach (var row in MoreRows()) yield return row; // LastShotsMore.cs
        }

        private static Row Of(string name, Func<IEnumerator> step, int tries = Tries) => new Row { Tries = tries }.Add(name, step);

        private IEnumerator TryUnlessMissing(Case one)
        {
            if (!_missing.Contains(one.Name)) yield return Try(one);
        }

        private readonly SortedDictionary<string, int> _repeated = new SortedDictionary<string, int>(StringComparer.Ordinal);

        // The moment of this try did not come: once more, but not for ever. What never came says "no try" and is wrong.
        private float _laterBy; // the next try, as it takes its places

        private bool Repeats(string step, int before)
        {
            if (before >= Again) return false;
            _repeated.TryGetValue(step, out int times);
            _repeated[step] = times + 1;
            _laterBy = Attempt.OffTheBeat(before, EnemyTrack.SendInterval);
            return true;
        }

        // An attack that does not write into its shot whose it is: both screens must know it all the same.
        private IEnumerator TryNameless(Type state, int before)
        {
            string who = state.DeclaringType!.Name;
            yield return TakePlaces();
            _named.Clear();
            var enemy = Wake(who, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            string? attack = Lives(enemy) ? AttackMeetsProof.StateOf(enemy, state) : null;
            bool begun = attack != null && enemy.UpdateTargetInfo(-1f, false) != null;
            if (begun) enemy.fsm.ChangeState(attack, true);
            yield return Within(DrawSec, () => _named.Contains(who));
            yield return Wait(ShownSec);
            string here = NamedNow();
            Order("named");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            if (here != who && Repeats(Whose, before))
            {
                yield return TryNameless(state, before + 1);
                yield break;
            }
            _namelessTries.Add($"{who}: {here} / {there}" + (begun ? "" : " (no try)"));
            _namelessWrong |= here != who || there != who;
        }

        private static string NamedNow() => _named.Count == 0 ? "none" : string.Join(" ", _named.OrderBy(name => name, StringComparer.Ordinal).ToArray());

        private IEnumerator TryBow(string who, string attack, int before)
        {
            yield return TakePlaces();
            var enemy = Wake(who, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order("word-early");
            yield return Until("guest-waits", LimitSec, () => GuestSays() == "ready");
            bool begun = Lives(enemy) && enemy.fsm.HasState(attack) && enemy.UpdateTargetInfo(-1f, false) != null;
            int had = _flown;
            if (begun) enemy.fsm.ChangeState(attack, true);
            yield return Within(DrawSec, () => _flown > had);
            bool flew = _flown > had;
            yield return Wait(ShownSec);
            Order("bow");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            bool tried = flew && there.StartsWith("1 early", StringComparison.Ordinal);
            if (!tried && Repeats(who == Bowman ? OnTheBow : OnTheHand, before))
            {
                yield return TryBow(who, attack, before + 1);
                yield break;
            }
            bool wrong = !tried || there != "1 early, 1 let go, 1 ended there";
            (who == Bowman ? _bows : _rocks).Add(there + (tried ? "" : $" (no try: begun {begun}, flew {flew})"));
            if (who == Bowman) _bowsWrong |= wrong;
            else _rocksWrong |= wrong;
        }

        private IEnumerator TryOrbs(int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Caller, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            _orbs.Clear(); // on the guest "arm" did that, and it has called none yet
            bool begun = Lives(enemy) && enemy.fsm.HasState(CallsOrbs) && enemy.UpdateTargetInfo(-1f, false) != null;
            if (begun) enemy.fsm.ChangeState(CallsOrbs, true);
            yield return Within(OrbSec, () => _orbs.Count > 0);
            yield return Wait(ShownSec);
            string here = OrbsNow();
            Order("orbs");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            bool tried = here != "none";
            if (!tried && Repeats(OrbHealth, before))
            {
                yield return TryOrbs(before + 1);
                yield break;
            }
            _orbTries.Add($"{here} / {there}" + (tried ? "" : $" (no try: begun {begun})"));
            _orbsWrong |= !tried || here != there;
        }

        // Each orb by its id, and whether it strikes with the attack of the super summoner, as that one tells its own.
        private static string CallersNow()
        {
            var orbs = SceneThings.All<OrbFamiliar>().Select(orb => new { Orb = orb, Its = orb.GetComponent<EnemyNetId>() })
                .Where(o => o.Its != null && o.Its.Id >= 0 && o.Orb.health.CurrentHealthValue > 0).OrderBy(o => o.Its.Id)
                .Select(o => $"{o.Its.Id}:{(o.Orb.attack != null && o.Orb.attack.atkInfo != null && o.Orb.attack.atkInfo.skillID == SuperCalls ? "super" : "other")}").ToArray();
            return orbs.Length == 0 ? "none" : string.Join(" ", orbs);
        }

        private IEnumerator TryCallers(int before = 0)
        {
            yield return TakePlaces();
            var one = Wake(Caller, Beside);
            var super = Wake(SuperCaller, LeapFrom);
            HarmlessEnemy.Make(one);
            HarmlessEnemy.Make(super);
            yield return Wait(AwakeSec);
            bool begun = Lives(one) && Lives(super) && one.fsm.HasState(CallsOrbs) && super.fsm.HasState(SuperCalls)
                && one.UpdateTargetInfo(-1f, false) != null && super.UpdateTargetInfo(-1f, false) != null;
            if (begun)
            {
                one.fsm.ChangeState(CallsOrbs, true);
                super.fsm.ChangeState(SuperCalls, true);
            }
            yield return Within(OrbSec, () => CallersNow() is string now && now.Contains("super") && now.Contains("other"));
            yield return Wait(ShownSec);
            var here = CallersNow().Split(' ');
            Order("callers");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            var there = GuestSays().Split(' ');
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            foreach (var left in LivingEnemies().ToList()) Blow(left); // called in the meantime
            yield return Wait(ShownSec);
            if (!(here.Any(orb => orb.EndsWith("super", StringComparison.Ordinal)) && here.Any(orb => orb.EndsWith("other", StringComparison.Ordinal))) && Repeats(OrbCaller, before))
            {
                yield return TryCallers(before + 1);
                yield break;
            }
            // An orb can end between the two looks: only those on both screens are compared, and there have to be some of both kinds.
            string Id(string orb) => orb.Split(':')[0];
            var both = here.Where(orb => there.Any(other => Id(other) == Id(orb))).ToList();
            var wrong = both.Where(orb => !there.Contains(orb)).ToList();
            int supers = both.Count(orb => orb.EndsWith("super", StringComparison.Ordinal)), others = both.Count(orb => orb.EndsWith("other", StringComparison.Ordinal));
            _callerTries.Add($"{supers} of the super's and {others} of the other's on both, {wrong.Count} not alike" + (wrong.Count == 0 ? "" : $" ({string.Join(" ", wrong.ToArray())} on the host)")
                + (begun ? "" : " (no try)"));
            _callersWrong |= !begun || supers == 0 || others == 0 || wrong.Count > 0;
        }

        private IEnumerator TryFullCaller(int before)
        {
            yield return TakePlaces();
            _glows = 0; // on the guest "arm" did that
            var enemy = Wake(Caller, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool begun = Lives(enemy) && enemy.fsm.HasState(CallsRevolving) && enemy.UpdateTargetInfo(-1f, false) != null, full = false;
            var calls = begun ? enemy.fsm.GetState(CallsRevolving) as Enemy.SummonState : null;
            if (calls != null)
            {
                if (calls.minions.Count < calls.maxMinionCount) enemy.fsm.ChangeState(CallsRevolving, true);
                yield return Within(OrbSec, () => !Lives(enemy) || enemy.fsm.currentStateName != CallsRevolving && calls.minions.Count >= calls.maxMinionCount);
                yield return Wait(ShownSec);
                if (Lives(enemy) && calls.minions.Count >= calls.maxMinionCount)
                {
                    int glowed = _glows;
                    enemy.fsm.ChangeState(CallsRevolving, true);
                    full = enemy.fsm.currentStateName != CallsRevolving && _glows == glowed;
                }
            }
            yield return Wait(ShownSec);
            string here = _glows.ToString(CultureInfo.InvariantCulture);
            Order("glows");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            // It can call something by itself between the two counts.
            if ((!full || _glows.ToString(CultureInfo.InvariantCulture) != here) && Repeats(FullCaller, before))
            {
                yield return TryFullCaller(before + 1);
                yield break;
            }
            _fullTries.Add($"{here} / {there}" + (full ? "" : $" (no try: begun {begun})"));
            _fullWrong |= !full || here != there;
        }

        private static string AtOnceName(string prefab, bool kill) => $"at-once-{prefab}-{(kill ? "killed" : "stunned")}";

        private IEnumerator TryAtOnce(string prefab, string state, bool kill, int before)
        {
            yield return TakePlaces();
            var enemy = Wake(prefab, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order("until-blow");
            yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
            _held = 0; // the host reads its own order in a later frame
            _faultsBefore = NetManager.HandlerFaults;
            bool begun = Lives(enemy) && enemy.fsm.HasState(state) && enemy.UpdateTargetInfo(-1f, false) != null, ended = false;
            if (begun)
            {
                enemy.fsm.ChangeState(state, true);
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy) || enemy.fsm.currentStateName != state) return true; // hit, or it has let go already
                    if (!IsTold(enemy)) return false;
                    if (kill) Blow(enemy);
                    else enemy.fsm.ChangeState(Stun, true);
                    ended = true;
                    return true;
                });
            }
            yield return Wait(ShownSec); // stunned for that long at most: then the ball that did not go out flies on the guest's screen
            string here = HeldNow();
            Order("held");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (enemy != null && enemy.health.CurrentHealthValue > 0) Blow(enemy);
            yield return Wait(ShownSec);
            if (!ended && Repeats(AtOnceName(prefab, kill), before))
            {
                yield return TryAtOnce(prefab, state, kill, before + 1);
                yield break;
            }
            string name = AtOnceName(prefab, kill);
            if (!_atOnces.TryGetValue(name, out var all)) _atOnces[name] = all = new List<string>();
            all.Add($"{here} / {there}" + (ended ? "" : $" (no try: begun {begun})"));
            if (!ended || here != there || here != "1 made, 0 left, 0 errors") _wrongAtOnces.Add(name);
        }

        private static string PitName(bool late) => late ? Pit + "-late" : Pit;

        private IEnumerator TryPit(bool late, int before = 0)
        {
            yield return TakePlaces();
            var enemy = Wake(Mage, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            if (late)
            {
                Order("hold");
                yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
            }
            Order("sparks");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            int here = _pitSparks, there = int.Parse(GuestSays().Split(' ')[0], CultureInfo.InvariantCulture);
            bool falls = Lives(enemy) && enemy.fsm.HasState(Falling);
            if (!falls && Repeats(PitName(late), before))
            {
                yield return TryPit(late, before + 1);
                yield break;
            }
            _slidesOn = falls ? enemy : null;
            if (falls) enemy.fsm.ChangeState(Falling, true);
            yield return Wait(2f * ShownSec); // the fall takes 0.35 s
            Order("sparks");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            here = _pitSparks - here;
            string[] said = GuestSays().Split(' ');
            there = int.Parse(said[0], CultureInfo.InvariantCulture) - there;
            float apart = Vector2.Distance(_pitSpark, new Vector2(float.Parse(said[1], CultureInfo.InvariantCulture), float.Parse(said[2], CultureInfo.InvariantCulture)));
            string name = PitName(late);
            if (!_pits.TryGetValue(name, out var all)) _pits[name] = all = new List<string>();
            all.Add(string.Format(CultureInfo.InvariantCulture, "{0} / {1}, {2:F2} units apart", here, there, apart) + (falls ? "" : " (no try: it did not live to fall)"));
            if (!falls || here != 1 || there != 1 || apart > SameSpark) _wrongPits.Add(name);
        }

        // meets: the host's piercing shock touches its wizard and the guest's copy nobody; else the other way round.
        private IEnumerator TryStream(bool meets, int before = 0)
        {
            yield return TakePlaces();
            if (meets)
            {
                Order("blind");
                yield return Until("guest-blind", LimitSec, () => GuestSays() == "ready");
            }
            var enemy = Wake(Shocker, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool awake = Lives(enemy) && enemy.fsm.HasState(Shock) && enemy.UpdateTargetInfo(-1f, false) != null;
            _blind = !meets;
            ShotPlaceSync.Places = new List<Vector2>();
            if (awake) enemy.fsm.ChangeState(Shock, true);
            yield return Wait(ShockSec);
            string here = Bursts();
            int made = ShotPlaceSync.Places!.Count;
            Order("stream");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            bool came = awake && (!meets || made > 0);
            if (!came && Repeats(meets ? StreamCase : NoStream, before))
            {
                ShotPlaceSync.Places = null;
                _blind = false;
                yield return TryStream(meets, before + 1);
                yield break;
            }
            (meets ? _streams : _noStreams).Add($"{here} / {there}" + (came ? "" : " (no try)"));
            if (meets) _streamsWrong |= !awake || made != 1 || !IsNear(ShotPlaceSync.Places[0], there);
            else _noStreamsWrong |= !awake || made != 0 || there != here;
            ShotPlaceSync.Places = null;
            _blind = false;
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
        }

        private IEnumerator TryJump(int before = 0)
        {
            yield return TakePlaces();
            var enemy = Wake(Shocker, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool begun = Lives(enemy) && enemy.fsm.HasState(Javelin) && enemy.UpdateTargetInfo(-1f, false) != null, jumped = false;
            _landed = null;
            if (begun) enemy.fsm.ChangeState(Javelin, true);
            if (begun)
                yield return Within(LimitSec, () =>
                {
                    if (!(enemy.fsm.currentState is Lancer.LancerLeapAttackState leap) || !LancerJump.Jumped(leap)) return false;
                    jumped = IsTold(enemy);
                    enemy.fsm.ChangeState(Stun, true);
                    return true;
                });
            var landed = _landed;
            yield return Wait(ShownSec);
            Order("landing");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            if ((!jumped || landed == null) && Repeats(Jump, before))
            {
                yield return TryJump(before + 1);
                yield break;
            }
            _jumps.Add($"{Place(landed)} / {GuestSays()}" + (jumped ? "" : " (no try)"));
            _jumpsWrong |= !jumped || landed == null || !IsNear(landed.Value, GuestSays());
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
        }

        private IEnumerator TryDrop(int tried = 0)
        {
            yield return TakePlaces();
            var enemy = Wake("ThunderRogue", LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool begun = Lives(enemy) && enemy.fsm.HasState(DropState) && enemy.UpdateTargetInfo(-1f, false) != null, shows = false;
            _dropped = 0;
            if (begun) enemy.fsm.ChangeState(DropState, true);
            if (begun)
                yield return Within(LimitSec, () =>
                {
                    if (enemy.fsm.currentStateName != DropState) return true; // hit before that
                    if (_dropped == 0) return false;
                    shows = IsTold(enemy);
                    enemy.fsm.ChangeState(Stun, true);
                    return true;
                });
            yield return Wait(ShownSec);
            Order("drops");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            int here = _dropped;
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if (!shows && Repeats(Drop, tried))
            {
                yield return TryDrop(tried + 1);
                yield break;
            }
            _drops.Add($"{here} / {there}" + (shows ? "" : " (no try)"));
            _dropsWrong |= !shows || here != 1 || there != "1";
        }

        private IEnumerator TryHeard(HeardCase one, int tried = 0)
        {
            yield return TakePlaces();
            var enemy = Wake(one.Enemy, one.Away);
            HarmlessEnemy.Make(enemy);
            if (one.Heavy) enemy.health.CurrentHealthValue = HeavyHealth;
            yield return Wait(AwakeSec);
            // What it did by itself does not count, on either screen. An orb is still in its first rush then, and that one was taken for the one
            // that the test means (last-shots 2026-12-28_15-28-25, 370 s).
            yield return Within(LimitSec, () => !Lives(enemy) || !(enemy.fsm.currentState is OrbChargeFamiliar.OrbChargeAttackState first) || !Rushes(first));
            Order(FromNowOn);
            yield return Until("guest-counts-anew", LimitSec, () => GuestSays() == "ready");
            bool begun = Lives(enemy) && enemy.fsm.HasState(one.State) && enemy.UpdateTargetInfo(-1f, false) != null, shows = false;
            if (begun && one.Then != "")
            {
                Order("hold");
                yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
                begun = Lives(enemy) && enemy.fsm.HasState(one.Then) && enemy.UpdateTargetInfo(-1f, false) != null;
            }
            if (begun && one.StepLate)
            {
                if (one.GoalGone) Order("step-late", "goal-gone"); else Order("step-late");
                yield return Until("guest-waits-with-the-step", LimitSec, () => GuestSays() == "ready");
                begun = Lives(enemy) && enemy.UpdateTargetInfo(-1f, false) != null;
            }
            if (begun && (one.WordLate || one.NumberLate))
            {
                Order(one.NumberLate ? NumberLate : WordLate);
                yield return Until("guest-hears-late", LimitSec, () => GuestSays() == "ready");
                begun = Lives(enemy) && enemy.UpdateTargetInfo(-1f, false) != null;
            }
            if (begun && one.OneFrame)
            {
                yield return Within(LimitSec, () => EnemyStateSync.TellsNow);
                begun = Lives(enemy) && enemy.UpdateTargetInfo(-1f, false) != null;
            }
            float hidAt = float.MaxValue, beganAt = Time.time;
            if (begun) enemy.fsm.ChangeState(one.State, true);
            if (begun)
                yield return Within(LimitSec, () =>
                {
                    if (one.Found)
                    {
                        if (!Lives(enemy)) return true;
                        if (!(enemy is SuperRogue rogue) || !EnemyStateSync.IsHidden(EnemyStateSync.HidingOf(rogue))) return false;
                        hidAt = Math.Min(hidAt, Time.time);
                        if (Time.time - hidAt < HidesFor) return false;
                        TeleportsAt(TeleportOf(rogue)) = 0; // in the hub nothing is difficult enough for that
                        enemy.cooldownManager.ResetCooldowns(); // it had rested long enough only in some tries
                        TeleportsFrom(TeleportOf(rogue)) = 0f; // it walks up to the wizard as soon as it has hidden, and does not teleport from close by
                        _findsPlace = TeleportOf(rogue);
                        enemy.fsm.ChangeState(Stun, true);
                        _findsPlace = null;
                        shows = enemy.fsm.currentState is SuperRogue.SuperRogueTeleportState;
                        return true;
                    }
                    if (!Lives(enemy) || enemy.fsm.currentStateName != one.State) return true; // hit before that
                    if (enemy.fsm.currentState is WindKnight.WindKnightWindSlashState slash)
                    {
                        if (!slash.windupComplete && Time.time - beganAt < slash.windupTime - JustBefore - Time.deltaTime) return false;
                        shows = IsTold(enemy) && !slash.windupComplete;
                        enemy.fsm.ChangeState(one.Then, false);
                        return true;
                    }
                    if (one.Before && one.End ? !(enemy.fsm.currentState is OrbChargeFamiliar.OrbChargeAttackState last) || !Rushes(last) || DashLeft(enemy.movement) > JustBefore + Time.deltaTime
                        : one.Before && enemy.fsm.currentState is EarthMage.EarthMageShootRockState rock
                        ? !EnemyStateSync.BoulderMade(rock) || ChaosStopwatch.GetRemainingTime(rock.windupStopwatchID) > JustBefore + Time.deltaTime
                        : one.WordLate && enemy.fsm.currentState is WindRogue.WindRogueWindShurikenState winds
                        ? _heard == 0 && (Time.time - beganAt < 0.2f || EnemyStateSync.TellsNow || ChaosStopwatch.GetRemainingTime(winds.windupStopwatchID) > BeforeLate) // its clock runs from its first frame on. Not when the state would go out at once: the guest had it with the number
                        : one.Before
                        ? !(enemy.fsm.currentState is OrbChargeFamiliar.OrbChargeAttackState rush) || (1f - RushWaits(rush).TimePercentage) * Lasts(RushWaits(rush)) > JustBefore + Time.deltaTime // the blow counts a frame later
                        : one.Strikes == 0 ? _heard == 0 : _parts < one.Strikes || one.Every > 0f && Time.time - _partAt < one.Every - JustBefore - Time.deltaTime) return false;
                    shows = IsTold(enemy) && (one.Strikes == 0 && !one.End || _parts == one.Strikes);
                    if (one.Kill) Blow(enemy);
                    else if (one.WordLate || one.NumberLate)
                    {
                        enemy.health.TakeDamage(new AttackInfo { entity = Wizard(0), skillID = "LastShots", damage = one.Heavy ? HeavyBlow : 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = _home }, Wizard(0), true);
                        shows &= Lives(enemy) && enemy.fsm.currentStateName == Stun;
                    }
                    else if (one.Called) LastMomentsProof.Call((OrbChargeFamiliar)enemy, enemy.transform.position + CalledAway * Vector3.up);
                    else enemy.fsm.ChangeState(Stun, true);
                    return true;
                });
            yield return Wait(ShownSec);
            Order(one.WordLate ? WordHeard : one.Strikes > 0 || one.End ? "parts" : "heard");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (one.WordLate)
            {
                // Nothing was due there in between: the word came in time all the same. One that threw is not held, and stays.
                if (there == "0") shows = false;
                there = there.Replace(WaitedForWord, "");
            }
            int here = one.Strikes > 0 || one.End ? _parts : _heard, due = one.Before ? 0 : Math.Max(one.Strikes, 1);
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if ((!shows || here != due) && Repeats(one.Case, tried))
            {
                yield return TryHeard(one, tried + 1);
                yield break;
            }
            one.Tries.Add($"{here} / {there}" + (shows ? "" : " (no try)"));
            one.Wrong |= !shows || here != due || there != due.ToString(CultureInfo.InvariantCulture);
        }

        // The first one measures when it throws.
        private static readonly string[] ThrowEnds = { Throw, Throw + Stunned, Throw + Struck, Throw + Struck + Stunned, Throw + Told, Throw + Told + Stunned, Throw + Heard, Throw + Heard + Stunned, BeforeThrow, BeforeThrow + Stunned };

        private IEnumerator TryThrow(string how, int tried = 0)
        {
            yield return TakePlaces();
            var enemy = Wake(Shocker, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool before = how.StartsWith(BeforeThrow, StringComparison.Ordinal);
            if (!before)
            {
                Order(how.Contains(Heard) ? FromNowOn : "hold-long");
                yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
            }
            bool begun = Lives(enemy) && enemy.fsm.HasState(Javelin) && enemy.UpdateTargetInfo(-1f, false) != null, thrown = false;
            _javelins = _lanced = 0;
            float beganAt = Time.time;
            if (begun) enemy.fsm.ChangeState(Javelin, true);
            if (begun)
                yield return Within(LimitSec, () =>
                {
                    if (!(enemy.fsm.currentState is Lancer.LancerLeapAttackState leap)) return true; // hit before that
                    bool hasThrown = LancerJump.StepsOf(leap) > 0;
                    if (before ? !hasThrown && Time.time - beganAt < _throwsAfter - JustBefore - Time.deltaTime : !hasThrown) return false;
                    if (how == Throw) _throwsAfter = _throwsAfter > 0f ? Math.Min(_throwsAfter, Time.time - beganAt) : Time.time - beganAt; // it is seen up to a frame late
                    thrown = IsTold(enemy) && hasThrown != before && LancerJump.Jumped(leap); // "before": the moment was met
                    // The swing has to sound, a picture later, before a message tells of it, so the next one goes out an interval from now. It went out wherever the throw fell between two
                    // (last-shots-2 2027-01-01_12-24-14: nine tries, all of them in the picture of a message). The swing itself cannot wait for that: once the picture of the throw is over, the
                    // game takes it for the end of the swing and goes on without a sound (rehearsal 12-47-14, 8 of 14).
                    if (how.Contains(Heard)) EnemyStateSync.TellsLater();
                    if (how.Contains(Struck) || how.Contains(Told) || how.Contains(Heard)) enemy.fsm.ChangeState("Attack", true);
                    if (!how.Contains(Told) && !how.Contains(Heard)) EndThrow(enemy, how);
                    return true;
                });
            if (how.Contains(Told) && thrown)
            {
                yield return Within(LimitSec, () => IsTold(enemy) || enemy.fsm.currentStateName != "Attack");
                thrown = Lives(enemy) && enemy.fsm.currentStateName == "Attack";
                EndThrow(enemy, how);
            }
            if (how.Contains(Heard) && thrown)
            {
                // Its picture has sounded, and it is over before a message could tell of it.
                yield return Within(LimitSec, () => EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId its && its.SoundedSeq == its.StateSeq, "the swing is tried again, and one that never sounds is no try");
                thrown = Lives(enemy) && enemy.fsm.currentStateName == "Attack" && !IsTold(enemy);
                EndThrow(enemy, how);
            }
            yield return Wait(ShownSec + HeldFor);
            int swings = _lanced;
            string theirs = "";
            if (how.Contains(Heard))
            {
                Order("lancer-swings");
                yield return Until("guest-counted-swings", LimitSec, () => (theirs = GuestSays()) != "");
            }
            Order("javelins");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            // It threw in the very frame in which it was to be hit, or no message had told of it: that tries nothing.
            if (!thrown && Repeats(how, tried))
            {
                if (Lives(enemy)) Blow(enemy);
                yield return Wait(ShownSec);
                yield return TryThrow(how, tried + 1);
                yield break;
            }
            if (!_throws.TryGetValue(how, out var each)) each = _throws[how] = new List<string>();
            each.Add($"{_javelins} / {GuestSays()}" + (how.Contains(Heard) ? $", swings {swings} / {theirs}" : "") + (thrown ? "" : " (no try)"));
            if (how.Contains(Heard) && (swings != 1 || theirs != "1")) _wrongThrows.Add(how);
            string expected = before ? "0" : "1";
            if (!thrown || _javelins.ToString(CultureInfo.InvariantCulture) != expected || GuestSays() != expected) _wrongThrows.Add(how);
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
        }

        private IEnumerator TrySpikes(int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Spiker, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order("hold-behind");
            yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
            bool begun = Lives(enemy) && enemy.fsm.HasState(Spear) && enemy.UpdateTargetInfo(-1f, false) != null, came = false;
            _spikes = 0;
            if (begun) enemy.fsm.ChangeState(Spear, true);
            if (begun)
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy) || enemy.fsm.currentStateName != Spear) return true;
                    if (_spikes < SpikesWanted) return false;
                    came = _spikes == SpikesWanted;
                    Blow(enemy);
                    return true;
                });
            yield return Wait(ShownSec + BehindFor);
            Order("spikes");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            if (!came && Repeats(SpikeCase, before))
            {
                yield return TrySpikes(before + 1);
                yield break;
            }
            _spikeTries.Add($"{_spikes} / {there}" + (came ? "" : " (no try)"));
            _spikesWrong |= !came || there != SpikesWanted.ToString(CultureInfo.InvariantCulture);
        }

        private static void EndThrow(Enemy enemy, string how)
        {
            if (!how.EndsWith(Stunned)) Blow(enemy);
            else
            {
                enemy.hitStunDurationModifier = LongStun; // it must not throw again while this counts
                enemy.fsm.ChangeState(Stun, true);
            }
        }

        // Free ground for the enemy, and behind the host's wizard for the other one.
        private bool FindRoom()
        {
            for (int angle = 90; angle < 450; angle += 15)
            {
                _up = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                _aside = _home - Behind * _up;
                if (IsFreeWay(_home, _up, LeapFrom) && IsFreeWay(_home, -_up, 2f * Behind)) return true;
            }
            return false;
        }

        private static bool IsFreeWay(Vector2 from, Vector2 way, float far) =>
            Physics2D.CircleCast(from, 1f, way, far, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        private IEnumerator TakePlaces()
        {
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec + _laterBy);
            _laterBy = 0f;
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            for (int slot = 0; slot <= Guests; slot++) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
            HostPlaces.Put(Wizard(0), _home);
            HostPlaces.Put(Wizard(Guest), _aside);
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "0 (0 flown)");
        }

        private static bool Lives(Enemy? enemy) => enemy != null && enemy.fsm != null && enemy.health.CurrentHealthValue > 0
            && enemy.fsm.currentStateName != "Fall" && enemy.fsm.currentStateName != "Dead";

        private Enemy Wake(string prefab, float away) =>
            Enemy.Spawn(prefab, (Vector3)(_home + away * _up), Level.levelContainer, false, true, false, true, false);

        private static string NameOf(string prefab, string state, string end) => $"{prefab}-{state}-{end}";

        private static string[] ShortEnds(string state) =>
            state == "RandomTeleport" ? new[] { "killed", "stunned", "attacks", ByItself } : new[] { "killed", "stunned" };

        private const string ByItself = "goes-on", PortalLate = "portal-late", FromNowOn = "from-now-on";

        private IEnumerator TryShort(string prefab, string state, string end, int before)
        {
            yield return TakePlaces();
            if (end == ByItself)
            {
                Order(PortalLate);
                yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            }
            var enemy = Wake(prefab, Beside);
            yield return Wait(StartedSec);
            Vector2 place = _home;
            bool begun = false, told = false, over = false, attacks = false;
            int came = _came;
            if (Lives(enemy) && enemy.fsm.HasState(state))
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy)) return true;
                    if (!begun)
                    {
                        // Right after a message, so that the blow falls before the next.
                        if (!EnemyStateSync.JustSent || enemy.UpdateTargetInfo(-1f, false) == null) return false;
                        // After a state with shots the news of those tells of the move as well (EnemyStateSync.OnStateChange).
                        if (EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId its && its.Shots.Now > 0) return false;
                        place = (Vector2)enemy.transform.position + MoveBy * _up;
                        var next = enemy.fsm.GetState(state);
                        if (next is Enemy.DashState dash) DashGoal(dash) = place;
                        else if (next is Enemy.RandomTeleportState teleport) TeleportGoal(teleport) = place;
                        enemy.fsm.ChangeState(state, true);
                        if (end == "attacks") ChaosStopwatch.Stop(((Enemy.SkillState)next).windupStopwatchID);
                        begun = true;
                        return false;
                    }
                    if (end == ByItself) return _came != came && enemy.fsm.currentStateName != state; // the guest's comes out when it hears of what follows
                    told |= IsTold(enemy);
                    over |= enemy.fsm.currentStateName != (attacks ? Volley : state);
                    if (end == "attacks" && !attacks && !over)
                    {
                        if (_came == came) return false; // still on its way
                        enemy.fsm.ChangeState(Volley, true);
                        attacks = true;
                        return false;
                    }
                    if (end == "killed") Blow(enemy);
                    else enemy.fsm.ChangeState(Stun, true);
                    return true;
                });
            yield return Wait(ShownSec);
            Order("went");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            string portals = "";
            bool counts = end == "attacks" || end == ByItself;
            if (counts)
            {
                Order("came");
                yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
                portals = $", out of a portal {_came - came} / {GuestSays()}";
            }
            bool cameAlike = !counts || _came - came == 1 && GuestSays() == "1";
            if (enemy != null && enemy.health.CurrentHealthValue > 0) Blow(enemy);
            yield return Wait(ShownSec);
            bool shows = begun && !told && !over && (attacks || end != "attacks") && (end != ByItself || _came != came); // else the test shows nothing: a slow frame, or it was hit or fell before
            if (!shows && Repeats(NameOf(prefab, state, end), before))
            {
                yield return TryShort(prefab, state, end, before + 1);
                yield break;
            }
            string name = NameOf(prefab, state, end);
            if (!_moves.TryGetValue(name, out var all)) _moves[name] = all = new List<string>();
            all.Add($"{Place(place)} / {there}{portals}" + (shows ? "" : $" (no try: begun {begun}, told before the blow {told}, over before it {over})"));
            if (!shows || !cameAlike || !IsNear(place, there)) _wrongMoves.Add(name);
        }

        // Counted from a moment in the stun: a wizard that the enemy hit before that may have shown the sign too.
        private IEnumerator TryUp(string end, int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Coffin, Beside);
            HarmlessEnemy.Make(enemy); // it stays where it is
            yield return Wait(AwakeSec);
            if (Lives(enemy))
            {
                enemy.health.invulnerable = false;
                ((MiniBoss)enemy).AllowHurtState(true, false, false); // else no blow stuns it; not quietly, as in play
                for (int i = 0; i < StunBlows; i++)
                    enemy.health.TakeDamage(new AttackInfo { entity = Wizard(0), skillID = "LastShots", damage = 1, canHitStun = true, attackerPosition = _home }, Wizard(0), true);
            }
            yield return Wait(ShownSec);
            bool stunned = Lives(enemy) && enemy.fsm.currentStateName == Stun && enemy.fsm.GetState(Stun) is Entity.HurtState stun && stun.IsStunned;
            Order("signs");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            int here = _signs, there = int.Parse(GuestSays(), CultureInfo.InvariantCulture);
            bool up = false, told = true;
            if (stunned)
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy)) return true;
                    if (!up)
                    {
                        if (enemy.fsm.currentStateName != Stun) return true; // over by itself
                        if (!EnemyStateSync.JustSent) return false;
                        enemy.fsm.ChangeState(Rest, true);
                        up = true;
                        return false;
                    }
                    told = IsTold(enemy);
                    if (end == "killed") Blow(enemy);
                    else if (end != "stays") enemy.fsm.ChangeState(Stun, true);
                    return true;
                });
            yield return Wait(ShownSec);
            Order("signs");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            here = _signs - here;
            there = int.Parse(GuestSays(), CultureInfo.InvariantCulture) - there;
            if (enemy != null && enemy.health.CurrentHealthValue > 0) Blow(enemy);
            yield return Wait(ShownSec);
            bool shows = up && (!told || end == "stays"); // else the test shows nothing
            if (!shows && Repeats("up-" + end, before))
            {
                yield return TryUp(end, before + 1);
                yield break;
            }
            if (!_ups.TryGetValue(end, out var all)) _ups[end] = all = new List<string>();
            all.Add($"{here} / {there}" + (shows ? "" : $" (no try: stunned {stunned}, up {up}, told of it {told})"));
            if (!shows || here != 1 || there != 1) _wrongUps.Add(end);
        }

        private static string StarsNow => SceneThings.All<Enemy>().Count(e => e.fsm != null && e.fsm.HasState(Stun)
            && e.fsm.GetState(Stun) is Entity.HurtState hurt && EnemyStateSync.HasStars(e, hurt)).ToString(CultureInfo.InvariantCulture);

        // The stars of the host's go, and the next blow is there before the guest's have gone too.
        private IEnumerator TryStarsOver(int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Mage, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool had = false, over = false;
            if (Lives(enemy) && enemy.fsm.GetState(Stun) is Entity.HurtState stun)
            {
                enemy.hitStunDurationModifier = StarsFrom;
                enemy.fsm.ChangeState(Stun, true);
                float began = Time.time, lasts = EnemyStateSync.LengthOfStun(stun);
                yield return Within(LimitSec, () => !Lives(enemy) || enemy.fsm.currentStateName != Stun || Time.time - began >= lasts - StarsLeft);
                had = Lives(enemy) && enemy.fsm.currentStateName == Stun && EnemyStateSync.HasStars(enemy, stun) && IsTold(enemy);
                if (had)
                {
                    EnemyStateSync.StarsOf(stun).Stop(false);
                    enemy.hitStunDurationModifier = 1f;
                    enemy.fsm.ChangeState(Stun, true);
                    over = !EnemyStateSync.HasStars(enemy, stun);
                }
            }
            string here = StarsNow;
            yield return Wait(StarsLeft);
            Order("stars-now");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            bool shows = had && over && Lives(enemy) && enemy.fsm.currentStateName == Stun; // the guest was asked while the second stun lasted
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if (!shows && Repeats(StarsOver, before))
            {
                yield return TryStarsOver(before + 1);
                yield break;
            }
            _starEnds.Add($"{here} / {there}" + (shows ? "" : " (no try)"));
            _starEndsWrong |= !shows || here != "0" || there != "0";
        }

        // Guest: its stars are over a little sooner than the host's, once in each try.
        private void ShortenStars()
        {
            if (!_shortStars) return;
            foreach (var e in SceneThings.All<Enemy>())
            {
                if (e.fsm == null || !e.fsm.HasState(Stun) || !(e.fsm.GetState(Stun) is Entity.HurtState hurt) || !EnemyStateSync.HasStars(e, hurt)) continue;
                _shortened = EnemyStateSync.StarsOf(hurt);
                _shortStars = false;
                _shortened.Readjust(EnemyStateSync.LengthOfStun(hurt) - StarsLastLook - StarsShorter, -1);
                return;
            }
        }

        private IEnumerator TryStarsStay(int before)
        {
            yield return TakePlaces();
            Order("stars-short");
            yield return Until("guest-heard", LimitSec, () => GuestSays() != "");
            var enemy = Wake(Mage, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            _stars = 0;
            bool had = false;
            if (Lives(enemy) && enemy.fsm.GetState(Stun) is Entity.HurtState stun)
            {
                enemy.hitStunDurationModifier = StarsFrom;
                enemy.fsm.ChangeState(Stun, true);
                float began = Time.time, lasts = EnemyStateSync.LengthOfStun(stun);
                yield return Within(LimitSec, () => !Lives(enemy) || enemy.fsm.currentStateName != Stun || Time.time - began >= lasts - StarsLastLook);
                had = Lives(enemy) && enemy.fsm.currentStateName == Stun && EnemyStateSync.HasStars(enemy, stun) && IsTold(enemy);
                if (had)
                {
                    enemy.hitStunDurationModifier = StarsFrom;
                    enemy.fsm.ChangeState(Stun, true);
                }
            }
            yield return Wait(ShownSec);
            Order("stars");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if (!had && Repeats(StarsStay, before))
            {
                yield return TryStarsStay(before + 1);
                yield break;
            }
            _starStays.Add($"{_stars} / {there}" + (had ? "" : " (no try)"));
            _starStaysWrong |= !had || _stars != 1 || there != "1";
        }

        private IEnumerator TryStarsOut(int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Mage, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            _stars = 0;
            bool had = false;
            if (Lives(enemy) && enemy.fsm.GetState(Stun) is Entity.HurtState stun)
            {
                enemy.hitStunDurationModifier = StarsFrom;
                enemy.fsm.ChangeState(Stun, true);
                float began = Time.time, lasts = EnemyStateSync.LengthOfStun(stun);
                yield return Within(LimitSec, () => !Lives(enemy) || enemy.fsm.currentStateName != Stun || Time.time - began >= lasts - StarsLeft);
                had = Lives(enemy) && enemy.fsm.currentStateName == Stun && EnemyStateSync.HasStars(enemy, stun) && IsTold(enemy);
                if (had)
                {
                    EnemyStateSync.StarsOf(stun).Stop(false);
                    enemy.hitStunDurationModifier = StarsFrom;
                    enemy.fsm.ChangeState(Stun, true);
                    had = !EnemyStateSync.HasStars(enemy, stun);
                }
            }
            yield return Wait(ShownSec);
            Order("stars");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if (!had && Repeats(StarsOut, before))
            {
                yield return TryStarsOut(before + 1);
                yield break;
            }
            _starOuts.Add($"{_stars} / {there}" + (had ? "" : " (no try)"));
            _starOutsWrong |= !had || _stars != 1 || there != "1";
        }

        private IEnumerator TryStars(int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Mage, LeapFrom);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            bool kept = false;
            _stars = 0;
            if (Lives(enemy) && enemy.fsm.GetState(Stun) is Entity.HurtState stun)
            {
                // Whatever else it does: it does not rest for longer than a frame, and waiting for that this never came about.
                yield return Within(LimitSec, () => !Lives(enemy) || enemy.fsm.currentStateName != Stun);
                if (Lives(enemy) && enemy.fsm.currentStateName != Stun)
                {
                    enemy.hitStunDurationModifier = StarsFrom;
                    enemy.fsm.ChangeState(Stun, true);
                    enemy.anim.Update(0f);
                    enemy.anim.Play(enemy.anim.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, StarsFrom); // as that of its sleep: far on
                    enemy.anim.Update(0f);
                    enemy.hitStunDurationModifier = 1f;
                    enemy.fsm.ChangeState(Stun, true);
                    kept = stun.IsStunned;
                }
            }
            yield return Wait(ShownSec);
            Order("stars");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
            if (!kept && Repeats(StarsKept, before))
            {
                yield return TryStars(before + 1);
                yield break;
            }
            _starTries.Add($"{_stars} / {there}" + (kept ? "" : " (no try)"));
            _starsWrong |= !kept || _stars != 1 || there != "1";
        }

        private IEnumerator TryShockAndIce(int before = 0)
        {
            yield return TakePlaces();
            _shocks = 0;
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.TakeDamage(new AttackInfo // by whom, as without it the game finds no numbers for the shock
            {
                entity = by, skillCategory = by.skillCategory, skillID = "LastShots", damage = 1, attackerPosition = by.transform.position,
                elementType = ElementType.Lightning, shockChance = 1e6f, shockLevel = 1, freezeChance = 1e6f, freezeDuration = FreezeSec
            }, by, true);
            // The game's own note, the last effect that began: the first tick of the shock breaks the ice at once.
            bool froze = Traverse.Create(wizard.health).Field("statusElementType").GetValue<ElementType>() == ElementType.Water;
            yield return Wait(FreezeSec + ShownSec);
            Order("shocks");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (!froze && Repeats(ShockAndIce, before))
            {
                yield return TryShockAndIce(before + 1);
                yield break;
            }
            _shockTries.Add($"{_shocks} / {there}" + (froze ? "" : " (no try: not frozen)"));
            _shocksWrong |= !froze || _shocks != 1 || there != "1";
        }

        // Guest.
        private static string IceNow(bool wordLate)
        {
            EnemyRecovers.IceWordLate = wordLate ? IceWordLateSec : 0f;
            return $"{_broken} {_signs} {_stood} {EnemyRecovers.IceWordsPast}";
        }

        private IEnumerator TryIce(string end, int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Mage, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order("ice", end);
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            int broken = _broken, signs = _signs;
            var guests = GuestSays().Split(' ');
            bool hit = false, frozen = false, told = true;
            int since = 0;
            if (Lives(enemy))
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy)) return true;
                    if (!hit)
                    {
                        // The game freezes it in its next frame. The frame after a message was too late for the short one: ice a frame later, two frames in it, and the next message,
                        // 50 ms after the last, went out within those (trial 2026-12-30_10-46-22: told of it in each of 24 tries).
                        if (!(IsShort(end) ? EnemyStateSync.TellsNow : EnemyStateSync.JustSent)) return false;
                        enemy.health.invulnerable = false;
                        enemy.health.TakeDamage(new AttackInfo
                        {
                            entity = Wizard(0), skillID = "LastShots", damage = 1, elementType = ElementType.Water, freezeChance = 1e6f,
                            freezeDuration = FreezeSec, attackerPosition = _home
                        }, Wizard(0), true);
                        hit = true;
                        return false;
                    }
                    if (enemy.fsm.currentStateName != Ice) return false;
                    if (!frozen) since = Time.frameCount;
                    frozen = true;
                    if (IsShort(end) && (Time.frameCount == since || !EnemyStateSync.TellsNow)) return false; // the last frame before the next message
                    told = IsTold(enemy);
                    if (end == "killed") Blow(enemy);
                    else if (end == "stunned" || IsShort(end)) enemy.fsm.ChangeState(Stun, true);
                    return true;
                });
            // The game freezes an enemy for half as long again as the blow says, so no fixed time.
            bool thawed = end != "stays";
            if (!thawed) yield return Within(LimitSec, () => !Lives(enemy) || (thawed = enemy.fsm.currentStateName != Ice));
            if (end == ShortLate && thawed)
            {
                yield return Wait(NextBlowSec);
                if (Lives(enemy)) enemy.fsm.ChangeState(Stun, true);
            }
            yield return Wait(ShownSec);
            Order("ice");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            var now = GuestSays().Split(' ');
            string here = $"{_broken - broken} and {_signs - signs}";
            int stood = int.Parse(now[2], CultureInfo.InvariantCulture) - int.Parse(guests[2], CultureInfo.InvariantCulture);
            bool wrongStand = IsShort(end) && stood != 1;
            string there = string.Join(" and ", Enumerable.Range(0, 2)
                .Select(i => (int.Parse(now[i], CultureInfo.InvariantCulture) - int.Parse(guests[i], CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture)).ToArray());
            if (enemy != null && enemy.health.CurrentHealthValue > 0) Blow(enemy);
            yield return Wait(ShownSec);
            bool past = end != ShortLate || int.Parse(now[3], CultureInfo.InvariantCulture) - int.Parse(guests[3], CultureInfo.InvariantCulture) == 1;
            bool shows = frozen && thawed && (!told || end == "stays") && past; // else the test shows nothing
            if (!shows && Repeats("ice-" + end, before))
            {
                yield return TryIce(end, before + 1);
                yield break;
            }
            if (!_ices.TryGetValue(end, out var all)) _ices[end] = all = new List<string>();
            all.Add($"{here} / {there}" + (wrongStand ? $" (the guest's stood in ice {stood} time(s) before it broke, not once)" : "") + (shows ? "" : $" (no try: frozen {frozen}, thawed {thawed}, told of it {told}" + (past ? ")" : ", the word about the ice was not late)")));
            if (!shows || here != "1 and 0" || there != here || wrongStand) _wrongIces.Add(end);
        }

        // The first wizard that the lance touches is dragged into the other one.
        private IEnumerator TrySwing(Swing swing, int before)
        {
            yield return TakePlaces();
            var enemy = Wake(swing.Enemy, swing.Away);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order(swing.AtTheEdge ? SwingToTheEdge : "swing-late");
            yield return Until("guest-waits", LimitSec, () => GuestSays() == "ready");
            _swings = 0;
            bool hit = false;
            float heardAt = -1f;
            if (Lives(enemy) && enemy.UpdateTargetInfo(-1f, false) != null)
            {
                yield return BeginAsInGame(enemy, "Attack");
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy) || enemy.fsm.currentStateName != "Attack") return true;
                    if (heardAt < 0f && _swings >= swing.Sounds) heardAt = Time.time;
                    if (heardAt < 0f || Time.time - heardAt < AfterSoundSec || !IsTold(enemy)) return false;
                    if (swing.Kill) Blow(enemy);
                    else for (int i = 0; i < swing.Blows; i++) enemy.fsm.ChangeState(Stun, true);
                    return hit = true;
                });
            }
            yield return Wait(ShownSec);
            string here = _swings.ToString(CultureInfo.InvariantCulture);
            Order(swing.AtTheEdge ? "swings-at-the-edge" : "swings");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (there.EndsWith(" missed", StringComparison.Ordinal)) hit = false; // the death was not there in time, or the picture had jumped over the edge
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            if (!hit && Repeats(swing.Case, before))
            {
                yield return TrySwing(swing, before + 1);
                yield break;
            }
            swing.Tries.Add($"{here} / {there}" + (hit ? "" : " (no try)"));
            swing.Wrong |= !hit || here != swing.Sounds.ToString(CultureInfo.InvariantCulture) || there != here;
        }

        private IEnumerator TryLance(int before = 0)
        {
            yield return TakePlaces();
            var enemy = Wake(Leaper, LeapFrom);
            HarmlessEnemy.Make(enemy); // it comes closer, but does not strike by itself
            yield return Within(FarSec, () => !Lives(enemy) || Vector2.Distance(enemy.transform.position, _home) <= ThrustFrom);
            if (!Lives(enemy))
            {
                if (Repeats(Lance, before))
                {
                    yield return TryLance(before + 1);
                    yield break;
                }
                _lances.Add("no try: it did not live to thrust");
                _lancesApart = true;
                yield break;
            }
            enemy.UpdateTargetInfo(-1f, false);
            ShotPlaceSync.Places = new List<Vector2>();
            enemy.fsm.ChangeState(Thrust, true);
            yield return Within(LimitSec, () => ShotPlaceSync.Places!.Count > 0);
            string here = Bursts();
            yield return Wait(ShownSec);
            Order("lance");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            bool burst = ShotPlaceSync.Places!.Count > 0;
            if (!burst && Repeats(Lance, before))
            {
                ShotPlaceSync.Places = null;
                yield return TryLance(before + 1);
                yield break;
            }
            _lances.Add($"{here} / {GuestSays()}" + (burst ? "" : " (no try)"));
            _lancesApart |= ShotPlaceSync.Places!.Count != 1 || !IsNear(ShotPlaceSync.Places[0], GuestSays());
            ShotPlaceSync.Places = null;
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
        }

        private static string Bursts() =>
            ShotPlaceSync.Places == null || ShotPlaceSync.Places.Count == 0 ? "nowhere"
            : ShotPlaceSync.Places.Count == 1 ? Place(ShotPlaceSync.Places[0]) : ShotPlaceSync.Places.Count + " times";

        private static string Place(Vector2? at) =>
            at == null ? "nowhere" : string.Format(CultureInfo.InvariantCulture, "{0:F2} {1:F2}", at.Value.x, at.Value.y);

        private static bool IsNear(Vector2 here, string there)
        {
            var parts = there.Split(' ');
            return parts.Length == 2 && Vector2.Distance(here, new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture))) <= SamePlace;
        }

        private IEnumerator TryLanding(int before = 0)
        {
            yield return TakePlaces();
            _landed = null;
            var enemy = Wake(Leaper, LeapFrom);
            HarmlessEnemy.Make(enemy); // it comes closer, but does not strike by itself: next to a wizard it has nowhere to leap
            yield return Wait(AwakeSec);
            enemy.UpdateTargetInfo(-1f, false);
            Vector2 from = enemy.transform.position;
            _landed = null; // it can have leapt by itself
            enemy.fsm.ChangeState(Leap, true);
            yield return Within(LimitSec, () =>
            {
                if (_landed == null) return false;
                enemy.fsm.ChangeState(Stun, true);
                return true;
            });
            var landed = _landed;
            yield return Wait(ShownSec);
            Order("landing");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            bool leapt = landed != null && Vector2.Distance(from, landed.Value) > 2f * SamePlace; // else the test shows nothing
            if (!leapt && Repeats(Landing, before))
            {
                yield return TryLanding(before + 1);
                yield break;
            }
            _landings.Add($"{Place(landed)} / {GuestSays()}" + (leapt ? "" : " (no try: no leap)"));
            _landedApart |= !leapt || !IsNear(landed!.Value, GuestSays());
            if (enemy != null) Blow(enemy);
            yield return Wait(ShownSec);
        }

        private void Missing(Case one, string what)
        {
            _missing.Add(one.Name);
            Count(one, "not possible: " + what, true);
        }

        private IEnumerator Try(Case one, int before = 0)
        {
            if (!Enemy.EnemyPrefabObjects.TryGetValue(one.Enemy, out var prefab) || prefab == null)
            {
                Missing(one, $"the game has no enemy \"{one.Enemy}\". It has: {string.Join(", ", Enemy.EnemyPrefabObjects.Keys.OrderBy(k => k).ToArray())}");
                yield break;
            }
            yield return TakePlaces();
            var enemy = Wake(one.Enemy, Beside);
            float wokeAt = Time.time;
            bool shootsLate = one.Enemy == Zone || one.Enemy == OrbShooter;
            yield return Wait(shootsLate ? StartedSoon : StartedSec); // both screens show it, and nothing flies yet
            if (enemy != null && enemy.fsm != null && !Lives(enemy))
            {
                if (Repeats(one.Name, before)) yield return Try(one, before + 1);
                else Count(one, $"no try: it was in \"{enemy.fsm.currentStateName}\" with {enemy.health.CurrentHealthValue} health before it could shoot, {before + 1} times", true);
                yield break;
            }
            string? lacks = enemy == null || enemy.fsm == null ? "it was gone or not awake after " + StartedSec + " s"
                : new[] { one.State, one.Cut || one.Left ? Rest : Stun }.Where(state => !(one.Kill && state == Stun) && !enemy.fsm.HasState(state))
                    .Select(state => $"it has no state \"{state}\"").FirstOrDefault();
            if (lacks != null)
            {
                Missing(one, $"\"{one.Enemy}\": {lacks}");
                if (enemy != null) Blow(enemy);
                yield break;
            }
            if (one.Turn != null)
            {
                yield return Within(LimitSec, () => EnemyStateSync.SinceSend >= EnemyTrack.SendInterval - BeforeSend);
                _turn = one.Turn;
                _turnAt = 0;
            }
            if (one.Mid || one.Inside)
            {
                Order("hold");
                yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
                if (one.Mid) _turnAt = _flown + 1;
                _turnAtTime = float.MaxValue;
            }
            if (one.Behind)
            {
                Order("hold-behind");
                yield return Until("guest-holds", LimitSec, () => GuestSays() == "ready");
            }
            if (one.Slows)
            {
                Order(TimeStands);
                yield return Until("guest-will-stand", LimitSec, () => GuestSays() == "ready");
            }
            if (one.Left)
            {
                Order("leaves");
                yield return Until("guest-leaves", LimitSec, () => GuestSays() == "ready");
            }
            if (one.Cut)
            {
                Order(one.Still ? "late-still" : "late");
                yield return Until("guest-late", LimitSec, () => GuestSays() == "ready");
                if (one.AtOnce) _atOnce = enemy;
            }
            if (one.Inside) _turnsInside = enemy;
            int Done() => one.Fired ? _flown : _shots;
            int had = Done(); // what its own attack has fired so far does not count
            if (shootsLate && Time.time - wokeAt > BeforeItsOwnShot)
            {
                if (Repeats(one.Name, before))
                {
                    Blow(enemy!);
                    yield return Wait(ShownSec);
                    yield return Try(one, before + 1);
                }
                else Count(one, $"no try: {Time.time - wokeAt:F2} s after it woke its own attack was about to shoot", true);
                yield break;
            }
            enemy!.fsm!.ChangeState(one.State, true); // also when it is in that state: it begins anew
            float beganAt = Time.time;
            bool left = false;
            yield return Within(LimitSec, () =>
            {
                if (one.Turn != null) return _turn == null;
                if (one.Early > 0f)
                {
                    float early = enemy.fsm.currentState is WindMage.WindMageSpreadShotState volley ? CastTime(volley) : one.Early;
                    if (Time.time - beganAt < early && Lives(enemy) && enemy.fsm.currentStateName == one.State) return false;
                    left = Done() == had && Lives(enemy) && enemy.fsm.currentStateName == one.State && IsTold(enemy);
                    if (one.Kill) Blow(enemy);
                    else for (int i = 0; i <= one.MoreBlows; i++) enemy.fsm.ChangeState(Stun, true);
                    return true;
                }
                if (one.Left)
                {
                    if (Done() < had + one.Shots || !IsTold(enemy) || one.Shots == 0 && Time.time - beganAt < ZoneShootsAfter) return false;
                    left = Done() == had + one.Shots && enemy.fsm.currentStateName == one.State;
                    enemy.fsm.ChangeState(Rest, true);
                    return true;
                }
                if (Done() < had + one.Shots || !one.AtOnce && !IsTold(enemy)) return false;
                if (one.Kill) Blow(enemy);
                if (one.Slows) TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
                if (one.Kill) return true;
                if (!one.AtOnce) enemy.fsm.ChangeState(one.Cut ? Rest : Stun, true);
                return true;
            });
            if (Done() < had + one.Shots || one.Turn != null && !one.Inside && _turn != null)
            {
                bool turns = one.Turn != null;
                _turn = null;
                if (Repeats(one.Name, before)) yield return Try(one, before + 1);
                else Count(one, turns ? "no try: it did not turn" : $"no try: it fired only {Done() - had}", true);
                yield break;
            }
            yield return Wait(ShownSec);
            if (enemy != null && enemy.health.CurrentHealthValue > 0) Blow(enemy); // the stunned one: it would go on
            yield return Wait(ShownSec);
            if (one.Turn != null)
            {
                Order("drawn");
                yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
                string drawn = GuestSays();
                if (one.Inside)
                {
                    bool turned = _turn == null;
                    _turn = null;
                    Order("waits");
                    yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
                    var waits = GuestSays().Split(' ');
                    if ((!turned || waits[0] == "0") && Repeats(one.Name, before))
                    {
                        yield return Try(one, before + 1);
                        yield break;
                    }
                    Count(one, $"{Seen} / {drawn}, waited in vain {waits[1]} times, {waits[2]} sounds of the draw" + (turned ? waits[0] == "0" ? " (no try: its copy never drew)" : "" : " (no try: it did not turn)"),
                        !turned || waits[0] == "0" || waits[1] != "0" || waits[2] == "0" || !drawn.Contains($" {_flown} "));
                    yield break;
                }
                CountTurn(one, drawn);
                yield break;
            }
            if ((one.Early > 0f || one.Left) && !left && Repeats(one.Name, before))
            {
                yield return Try(one, before + 1);
                yield break;
            }
            Order("count");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            Count(one, $"{Seen} / {GuestSays()}" + ((one.Left || one.Early > 0f) && !left ? " (no try: it was not in that attack any more)" : ""), GuestSays() != Seen || (one.Left || one.Early > 0f) && !left);
        }

        // A guest's copy can draw one shard more before the news of the change is there (ShotRow).
        private void CountTurn(Case one, string guest)
        {
            var said = guest.Split(' ');
            if (said.Length != 3)
            {
                Count(one, $"{Seen} / {guest}", true);
                return;
            }
            int drawn = int.Parse(said[0], CultureInfo.InvariantCulture), flown = int.Parse(said[1], CultureInfo.InvariantCulture);
            float lived = float.Parse(said[2], CultureInfo.InvariantCulture);
            string extra = drawn <= _shots ? "" : lived < 0f ? ", the last one still there" : $", the last one gone after {lived * 1000f:F0} ms";
            Count(one, $"{Seen} / {drawn} ({flown} flown){extra}", !ShotRow.Alike(_shots, _flown, drawn, flown, lived));
        }

        // Whether a message has told of the state that the enemy is in.
        private static bool IsTold(Enemy enemy) => EnemyStateSync.IdOf(enemy.fsm) is EnemyNetId netId && netId.Span.IsTold;

        private static void Blow(Entity enemy)
        {
            enemy.health.invulnerable = false;
            enemy.health.TakeDamage(new AttackInfo { skillID = "LastShots", damage = Deadly });
        }

        private void Count(Case one, string what, bool wrong)
        {
            if (!_counts.TryGetValue(one.Name, out var all)) _counts[one.Name] = all = new List<string>();
            all.Add(what);
            if (wrong) _wrong.Add(one.Name);
        }

        private void Sum(string name, string what, List<string> all, bool wrong)
            => Tell(name, what + string.Join(", ", all.ToArray()), all.Count == Tries && !wrong);

        private readonly HashSet<string> _told = new HashSet<string>();

        private void Tell(string name, string what, bool good)
        {
            _told.Add(name);
            if (!NamesOf(Mine).Contains(name) || !Test.Wants(name)) return; // it is in another part
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        private static IEnumerable<string> NamesOf(List<Row> rows) => rows.SelectMany(row => row.Steps.Select(step => step.Key).Concat(row.Last == "" ? new string[0] : new[] { row.Last }));

        public override Func<IEnumerable<string>> StepNames => () => NamesOf(AllRows);

        public override string WhyNotOften => $"it plays each step {Tries} times by itself and judges them together";

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            JudgeAll();
            // Whatever is played is judged, and whatever is judged is played in one of the parts.
            var names = NamesOf(AllRows).Distinct().ToList();
            string lost = string.Join(", ", names.Where(name => !_told.Contains(name)).Concat(_told.Where(name => !names.Contains(name))).ToArray());
            // Two steps of one name can be in different parts: the part of the one then judged the other, which it had not played (last-shots-2 2026-12-29_12-22-08).
            string twice = StepParts.InTwoRows(AllRows.Select(row => NamesOf(new List<Row> { row })));
            if (twice != "") Test.Fail("steps-in-rows", "two rows have a step of this name: " + twice);
            else if (lost == "") Test.Pass("steps-in-rows", $"{names.Count} steps, {NamesOf(Mine).Distinct().Count()} of them here");
            else Test.Fail("steps-in-rows", "without a row or without a verdict: " + lost);
            if (_repeated.Count > 0) Test.Note("repeated", string.Join(", ", _repeated.Select(one => $"{one.Key} {one.Value}").ToArray()));
        }

        private void JudgeAll()
        {
            string places = "landed on the host's screen / on the guest's: " + string.Join(", ", _landings.ToArray());
            Tell(Landing, places, _landings.Count == Tries && !_landedApart);
            places = "burst on the host's screen / on the guest's: " + string.Join(", ", _lances.ToArray());
            Tell(Lance, places, _lances.Count == Tries && !_lancesApart);
            Sum(StreamCase, "stream on the host's screen / on the guest's: ", _streams, _streamsWrong);
            Sum(NoStream, "stream on the host's screen / on the guest's: ", _noStreams, _noStreamsWrong);
            Sum(Drop, "strikes on the host's screen / on the guest's: ", _drops, _dropsWrong);
            JudgeMore();
            foreach (var heard in _heardCases) Sum(heard.Case, "heard on the host's screen / on the guest's: ", heard.Tries, heard.Wrong);
            Sum(Jump, "landed on the host's screen / on the guest's: ", _jumps, _jumpsWrong);
            foreach (var swing in _swingCases) Sum(swing.Case, "sounds of the swing on the host's screen / on the guest's: ", swing.Tries, swing.Wrong);
            Sum(OnTheBow, "the guest's arrow: ", _bows, _bowsWrong);
            Sum(OnTheHand, "the guest's rock: ", _rocks, _rocksWrong);
            Sum(OrbHealth, "orbs as they start on the host's screen / on the guest's: ", _orbTries, _orbsWrong);
            Sum(OrbCaller, "orbs: ", _callerTries, _callersWrong);
            Sum(FullCaller, "glows of the summoner on the host's screen / on the guest's: ", _fullTries, _fullWrong);
            string named = "whose shot it is on the host's screen / on the guest's: " + string.Join(", ", _namelessTries.ToArray());
            Tell(Whose, named, _namelessTries.Count == EnemyShots.Nameless.Length && !_namelessWrong);
            foreach (string how in ThrowEnds)
                Sum(how, "javelins on the host's screen / on the guest's: ", _throws.TryGetValue(how, out var each) ? each : new List<string>(), _wrongThrows.Contains(how));
            Sum(SpikeCase, "spikes on the host's screen / on the guest's: ", _spikeTries, _spikesWrong);
            Sum(ShockAndIce, "shocks on the host's screen / on the guest's: ", _shockTries, _shocksWrong);
            Sum(StarsOver, "stars after the blow on the host's screen / on the guest's: ", _starEnds, _starEndsWrong);
            Sum(StarsStay, "times that stars began on the host's screen / on the guest's: ", _starStays, _starStaysWrong);
            Sum(StarsOut, "times that stars began on the host's screen / on the guest's: ", _starOuts, _starOutsWrong);
            Sum(StarsKept, "stars on the host's screen / on the guest's: ", _starTries, _starsWrong);
            foreach (string end in Ups)
                Sum("up-" + end, "signs on the host's screen / on the guest's: ", _ups.TryGetValue(end, out var each) ? each : new List<string>(), _wrongUps.Contains(end));
            foreach (string end in Ices)
                Sum("ice-" + end, "ice broken and signs on the host's screen / on the guest's: ", _ices.TryGetValue(end, out var each) ? each : new List<string>(), _wrongIces.Contains(end));
            foreach (bool late in new[] { false, true })
                Sum(PitName(late), "sparks on the host's screen / on the guest's: ", _pits.TryGetValue(PitName(late), out var fell) ? fell : new List<string>(), _wrongPits.Contains(PitName(late)));
            foreach (var one in AtOnce)
                foreach (bool kill in new[] { true, false })
                {
                    string which = AtOnceName(one[0], kill);
                    Sum(which, "what it held on the host's screen / on the guest's: ", _atOnces.TryGetValue(which, out var held) ? held : new List<string>(), _wrongAtOnces.Contains(which));
                }
            foreach (var move in ShortMoves)
                foreach (string end in ShortEnds(move[1]))
                {
                    string name = NameOf(move[0], move[1], end);
                    int tries = _moves.TryGetValue(name, out var each) ? each.Count : 0;
                    places = "where to on the host's screen / on the guest's: " + (tries > 0 ? string.Join(", ", each!.ToArray()) : "not tried");
                    Tell(name, places, tries == Tries && !_wrongMoves.Contains(name));
                }
            foreach (var one in Cases)
            {
                bool tried = _counts.TryGetValue(one.Name, out var all);
                string detail = tried ? "shots on the host's screen / on the guest's: " + string.Join(", ", all!.ToArray()) : "not tried";
                Tell(one.Name, detail, tried && all!.Count >= Tries && !_wrong.Contains(one.Name));
            }
        }
    }
}
#endif
