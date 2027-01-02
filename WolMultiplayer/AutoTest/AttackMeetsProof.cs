#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // attack-meets   ordinary enemies in an empty boss room, bosses each in their own room; co-op only, versus has no enemies
    //   Every attack of an enemy that goes on differently once it touches somebody (AttackTouchSync.States), with the
    //   touch on one screen only. No attack touches anybody by itself here; the test makes the one touch.
    //   <enemy>-<state>-host    it touches the guest's wizard on the host's screen only: the guest's copy goes on as well
    //   LightningBoss-shock-net     the guest rolls once more before each shock net turns its ring of orbs: the ring stands as on
    //                          the host all the same. Without AttackDice.Turn going back to where the part began it fails, but for 1 in 125 runs
    //   <enemy>-<state>-guest   it touches on the guest's screen only: nothing happens on either
    //   ThunderRogue-...-late-host  the guest hears of the touch when its rogue's strike, 0.05 s, is over. The copy also winds up 0.1 s longer, so that
    //                               the host's rogue has struck before: the copy must strike from where it stood all the same
    //   AirBoss-AirBossVortexState  the vortex that becomes a tornado (VortexSync): the guest's wizard touches it, with -own-
    //                          the host's. What counts is the tornado after a vortex, not the call.
    //   ...-behind-host        the guest's boss still winds up when the word comes
    //   EarthBoss-rocks-killed      a boss dies on the host just before the next part of an attack is due, after one part at least: the
    //   FireBoss-line-killed        guest's copy, a little behind, makes as many parts as the host's. A rock names no owner, the arcs of
    //                               the dragon line come from a pool. They come last, since they end the fight.
    //                               Without the fix (AttackBeats.Runs: return true at once, and in AttackBeats.ComesFirst only the
    //                               line with the time) the guest has one more in many runs, not in all: it depends on the frames
    //   BlobSpitter-volley-killed   the same for an ordinary enemy, whose spat blobs are thrown things and no shots. Without the fix (the
    //                               CountsForDeath of AttackBeats: only bosses) the guest has one more in many runs
    //   BlobSpitter-volley-late     the guest takes the news of the death only when its copy has spat once more: that blob goes out, and
    //                               as many are left as on the host. Without the fix (EnemyThrows.cs, begin Patch with "return;"): one more on the guest
    //   FrostZoneEnemy-ice-doomed, EarthZoneEnemy-waves-doomed   a blow kills it 0.035 s before its first part, and the guest hears of the death 0.05 s later than of
    //                               the blow: its copy makes nothing in between. Without the fix (BeatCount.WaitsForDeath: false) it makes one, which goes out again
    //   FrostZoneEnemy-blades-killed, -blades-stunned   it dies or is hit in the very frame in which its ice blades swing. The guest's swing 0.02 s after their time: they have
    //                               to be heard there too. Without the fix (AttackBeats.HaveSwung: false) the copy's attack ends as long as the host's was, before them
    //   SkeletonMage-volley-doomed, NeutralArcher-shot-doomed, Lancer-leap-doomed   the same for those that count their own steps: a mage after its first fireball, an archer
    //                               before its shot, a lancer before its jump. The mage's death comes 0.15 s later than its blow, as in a host's long frame. Without the fix
    //                               (AttackBeats.AwaitsDeath: false) one more fireball, a shot, or a jump with its dust and its landing on the guest
    //   LaserOrb-lasers-doomed      a blow kills it in the first frame of its attack, and the same: its lasers come in the second, by no clock. Both screens hold it in that first
    //                               frame until the blow. Without the fix (LaserOrbs.MayCharge: return true) the guest makes them
    //   LaserOrb-lasers-doomed-before  the same, and the guest's copy begins the attack 0.1 s late, when the number of the blow is there already. Without the fix
    //                               (BeatCount.KnowsOf: return at once) the copy does not know of the blow and never waits
    //   Lancer-leap-on-the-dot, Ghoul-swing-on-the-dot   the death says that nothing had come off, the guest's copy
    //                               still has a moment to go, and its wind-up is over in the next frame. Without the fix (EnemyStateSync.LetsGoNoMore: false) it jumps
    //                               or is heard swinging, each time. An archer cannot come to that: it has made its arrow from its first frame on, so its death always
    //                               says how many steps it had, and the copy goes no further than that
    //   BlobSpitter-volley-stunned  it is hit right after its first blob: the guest's copy, held 0.1 s late, spits that one too.
    //                               Without the same fix: 1 on the host, 0 on the guest
    //   FlameZoneEnemy-fire-killed  the same for an attack that is no SkillState. Without the fix (the ZoneAttackState in AttackBeats.CountsForDeath):
    //                               one ball of fire more on the guest in many runs
    //   WindZoneEnemy-arrows-behind-killed  the same with the guest's copy held 0.23 s late, as after a frame that stood still: the arrows
    //                               still come. Without the fix (LongestShortSec in LateAttack.ComesFirst: LongestSec): two fewer on the guest
    //   FlameZoneEnemy-fire-stunned  it is hit right after its first ball of fire: the guest's copy, held 0.1 s late, throws it too, as it burns
    //                               on the host. Without both fixes (the ZoneAttackState in AttackBeats.Counts, and EnemyThrows as above): 1 on the host, 0 on the guest
    //   EarthZoneEnemy-waves-late, -late-stunned, ThunderZoneEnemy-bomb-late   it is killed or hit just before it strikes, and the guest hears of that only
    //                               when its copy has struck: the waves or the bomb go out. Without the fix (EnemyStrikes.cs, begin Patch with "return;"): 0 on
    //                               the host, 4 waves or 1 bomb on the guest, none was taken back. The dust and the crack of the waves go too
    //   SuperLancer-lances-late     it is killed right after its sixth lance, and the guest hears of that when its copy has made the seventh: that one goes
    //                               out. Without the fix (in EnemyStrikes.After: return at once): 7 on the guest, none was taken back
    //   SuperLancer-lances-, WindLancer-flurry-, WindZoneEnemy-arrows-, EarthBoss-rocks-as-time-stands   it is killed right after its ninth lance or second blow, volley or rock, and
    //                               the time all but stands on the guest as it hears of that, as in a room that is won: its copy, 0.1 s behind, makes as many all the same.
    //                               Without the fix (EnemyStateSync.ComesAtOnce, inBeats = false): fewer on the guest
    //   WindArcher-trap-late, -late-stunned   an ordinary enemy is killed or hit just before the end of its wind-up, and the guest hears of
    //                               that when its copy has struck. Without the fix (AttackBeats.TakeBackAll: return at once): 0 on the host, 1 or 2 on the guest.
    //                               These lie loose in this scene: without the Loose of EnemyStrikes.Before (false) it fails too
    //   FlameKnight-shield-late-stunned, ThunderKnight-shield-late-stunned   the same with a flame knight and its shield, which slows it for 3.5 s, and with a thunder knight,
    //                               whose shield ends with a blast: neither stays. Without the fix (EnemyStrikes.EndShield: return at once): slow, and a blast
    //   ThunderMage-blast-late      the same, but its blast waits for the host's place, which never comes: the copy passes over it, and nothing has to go out.
    //                               Without the fix (GroundAims.AtPlace: return true at once): none was passed over
    //   EarthMage-wave-late         the same with a wave that lies there from the beginning: it must stop at its first spikes.
    //                               Without the same fix the whole wave runs on the guest's screen
    //   FinalBoss-wave-late-stunned, FinalBoss-beams-late-stunned   the last boss is hit out of his chaos attacks just before they come. In a game that can only be when
    //                               his barrier breaks. Without the fix (in EnemyStrikes.After: return at once): his wave or his orbs stay on the guest's screen
    //   EarthMinion-landing-late    a minion of an earth summoner is killed just before it lands, and the guest hears of that when its copy has
    //                               landed: the blast goes out. Without the fix (EnemyStrikes.Landed: return at once, or in EnemyStateSync.DeathOf known = there): 0 on the host, 1 on the guest
    //   Coffin-landing-late         a coffin is killed just before it comes down, and the guest hears of that when its copy has: the dust, the crack and the
    //                               thud go out. Without the fix (EnemyStrikes.CameDown: return at once): 1 on the guest, none was taken back
    //   Coffin-landing-killed       it is killed right after it has come down: the guest's copy, held 0.16 s late, comes down too. Without the fix
    //                               (the CoffinAttackState in AttackBeats.CountsForDeath) by chance only. Without the line with "lands" in AttackBeats.ComesFirst: 0 on
    //                               the guest, whose copy gives up after 0.15 s (seen so in 2026-12-28_12-19-07)
    //   EarthRogue-crater-stunned   it is hit right after the crater of its blast: the guest's copy, held 0.1 s late, leaves one too. Without the fix
    //                               (GroundAims.HasMadeItsBlast: return false): 1 on the host, 0 on the guest. Without GroundAims.BlastIsComing (return false)
    //                               the same in a run in which a long frame of the guest falls into it
    //   Cyclops-beam-killed-before   it dies up to 25 ms before its beam comes; the guest's copy, held 0.1 s and with a laser that is 45 ms quicker, hears of that before
    //                         its own comes: no beam on either screen. Without the fix (AttackBeats.ComesFirst: leave out the line with CyclopsAttackState): 0 / 1
    //   EarthMage-rock-stunned, Cyclops-beam-stunned   it is hit right after its boulder is there, or its beam is out: the guest's copy, held 0.1 s
    //                               late, shows that too. Without the fix (EnemyStateSync.HasShownSomething: return false): 1 on the host, 0 on the guest
    //   Cyclops-beam-no-hum         the same, and the copy, held only 0.05 s late, hears of the blow well before its beam comes out. The host's beam is over in the frame
    //                               in which it came out and never hums, so the guest's must not either. Without the fix (EnemyStateSync.BeamIsOver: return false):
    //                               ChaosBeamLoop 0 / 1
    //   ThunderArcher-drawn-unheard it is hit right after it has drawn its bolt, before a message can tell of the attack: the guest's draws too.
    //                               Without the fix (EnemyStateSync.ShowedMore: return false): 0 on the guest
    //   FinalBoss-dash-unheard      the same for the last boss's dash and its puff of air, likewise
    //   FinalBoss-cluster-unheard   and for the chaos cluster that he throws as that attack begins, likewise
    //   ThunderArcher-second-unheard the same right after an attack of which it let fly. Without the fix (EnemyStateSync.ShowedMore: "LetOff.Steps > 0" for
    //                               "LetOff.StillCounts(Time.time)"): 2 on the host, 1 on the guest
    //   EarthMage-boulder-unheard   and for the boulder that an earth mage lifts as its throw begins. It comes down and hurts although the mage was hit.
    //                               Without the fix (EarthMageThrowBoulderState in EnemyStateSync.ShowsAtOnce): 0 on the guest
    //   EarthKnight-shield-unheard  and for an earth knight's shield, which goes off by its own clock. Without the fix (likewise): 0 on the guest
    //   EarthRogue-wave-late, -late-stunned  an earth rogue is killed or hit after the first piece of the wave of its dash, and the guest hears of it
    //                               when its copy has one more: it goes, with its dust and crack. Without the fix (WavePieces.HideIfStopped: return):
    //                               one more on the guest than on the host
    //   LightningBoss-partner-struck  the host alone strikes the partner of the lightning boss, then both do, critically: the guest shows the host's numbers
    //                               over it, none of its own, and the look of the blow it did not strike. Without the fix (HitNumbers.IsShared: without the
    //                               HealthProxy): its own number, none of the host's. HitEffects.MayBeHeard without BossOf: the second sound of its own blow
    //   LightningBoss-partner-comes  the word of a blow on her is on the guest before she is made there: number and look come as she does. Without the fix
    //                               (HitNumber.ArrivalOver: return enemy): neither ever
    //   FinalBoss-barrier-other-side  the last boss's barrier is up, and the guest's own wizard is on the other side of it than on the host: it goes to the host's
    //                               place through the barrier. Without the fix (LastBossPuppet.BodyOfBarrier: return null): it stays on the wrong side
    //   LightningBoss-orb-burst-at-death  a metal orb begins to burst and the boss dies 0.2 s later: heard on both screens. Not known to fail
    //   BlobRoller-roll-struck-early  a rolling blob is stunned right after its roll is heard: the guest's copy, held 0.1 s late, is heard too. Without
    //                               the fix (EnemyStateSync.HasShownSomething: without the line of BlobRollState): 0 on the guest
    //   SuperArcher-fan-drawn-struck  a super archer is hit right after the draw of its fan of arrows is heard: heard on the guest too. Without
    //                               the fix (EnemyStateSync.SoundOfTheFan): 0 on the guest
    //   SuperArcher-fan-drawn-early, -early-killed  the host's draws its fan in 0.5 s, not 0.625 s, and is hit or killed as it is heard: the guest cannot reckon that from
    //                               the length of the attack, the host has to say it. Without the fix (EnemyStateSync.RushNotes: without the fan): 0 on the guest
    //                               when hit; a killed one's copy goes on until its own clock sounds, so that step only guards that it sounds once
    //   EarthKnight-reflect-struck  an earth knight is hit right after its shield that throws back is made: the guest has one too
    //   OrbShootFamiliar-windup-unheard, OrbChargeFamiliar-windup-unheard, OrbMetalFamiliar-spin-unheard, MovingStatue-roar-unheard
    //                               the same for what sounds as its attack begins. Without the fix (those four in EnemyStateSync.ShowsAtOnce): 0 on the guest
    //   OrbChargeFamiliar-woken-unheard   the same for an orb whose copy still lies there inactive on the guest: it wakes when the blow is here already. Without the fix
    //                               (EnemyTrack.FirstAndStruck: return false): 0 on the guest
    //   SuperArcher-ready-unheard   and for a super enemy that gets ready, when its armor goes. Without the fix (MiniBossReadyState in ShowsAtOnce): 0 on the guest
    //   Coffin-circle-unheard       a coffin's circle is there as its attack begins; no blow stuns it, so it dies. Without the fix (the line of
    //                               CoffinAttackState in ShowedMore): 0 on the guest
    //   Rogue-swing-unheard, Lancer-swing-unheard   and for a swing that has sounded, by the game's clock and by its picture. Without the fix (the line
    //                               of Enemy.AttackState in EnemyStateSync.ShowedMore): 0 on the guest
    //   BlobRoller-warning-unheard  the same for an attack that has let nothing off yet: the sound with which a blob winds up to roll. Without the fix (in
    //                               EnemyStateSync.ShowedMore for an Enemy.SkillState without "Time.time > netId.StateSince ||"): 0 on the guest
    //   BlobRoller-warning-at-once-unheard   and if the blow falls in the very frame in which the attack begins. Without the fix ("|| byBlow" in ShowedMore): 0 on the guest
    //   ThunderZoneEnemy-drill-unheard, FlameZoneEnemy-burst-unheard, WindZoneEnemy-wind-unheard, EarthZoneEnemy-charge-unheard   the same for zone enemies, which sound as their
    //                               attack begins. Without the fix (those four in EnemyStateSync.ShowsAtOnce): 0 on the guest
    //   FinalBoss-coils-stunned, FinalBoss-coils-ultimate-stunned   the last boss is hit in the frame in which the coils of his grab strike: the guest's copy,
    //                               held 0.23 s late, strikes as often. Without the fix (AttackBeats.HasStruck: return false): 8 or 3 on the host, 0 on the guest
    //   IceBoss-orbs-walls     the orbs of the ice boss's Water Barrage fly through the wizards into the walls, each with a spark there, on the guest's
    //                               screen as often. Without the fix (ShotPlaceSync.SparkAtWall: return at once): fewer on the guest in most runs. And each flies
    //                               on the line of the host's. Without the fix (ShotPlaceSync.OrbAims and ShowOrb: DirX and DirY = where its own orb is): half a unit beside, as the step moves the guest's orbs aside
    //                               before they leave. The guest hears of every second one a picture late; without the fix (TurnRecorder.TurnedByTheWord(Projectile): return at once)
    //                               3 at the end of the guest's word, as the recorder writes them down without a way
    //   EarthMinion-landing-stunned a minion of an earth summoner is hit right after it has landed: the guest's copy, held 0.1 s late, lands too, and the floor
    //                               bursts there. Without the fix (IsMinions in AttackBeats.Counts): 1 on the host, 0 on the guest
    //   OrbMetalFamiliar-burst-hit  a metal orb is hit in the frame in which it has burst: the guest hears of both at once, and must show
    //                               the burst too. Without the fix (BurstAttackState in EnemyStateSync.TakeState): 1 on the host, 0 on the guest
    //   OrbMetalFamiliar-burst-stood-hit  the same, but it is hit only when a message has told that it stands again. The guest's copy, held 0.1 s late, has shown
    //                               neither yet as it hears of the blow, and must show the burst. Without the fix (EnemyTrack.OnlyStands: return false): 0 on the guest
    //   OrbMetalFamiliar-burst-killed  a metal orb dies right before it would have burst: the guest's copy goes out without a burst too. Without the fix
    //                               (BurstAttackState in AttackBeats.CountsForDeath): 0 on the host, 1 on the guest in most runs
    //   Lancer-dash-hit        a lancer is hit in the second frame of its dash, by a step of the engine that is less than 0.02 s after its beginning: its puff of air is out.
    //                               Without the fix (StateSpan.Enter: without the line with "frame"): 0 on the guest
    //   Rogue-hides-late       the guest's copy, held 0.28 s late, is taken out of the state in which a rogue goes into hiding before the end of it. It hides all the
    //                               same, and is seen again when it is hit. Without the fix (EnemyStateSync.HideFirst: return at once): 2 on the host, 0 on the guest
    //   FireBoss-combo-first-step, AirBoss-gale-first-step   the boss begins to run, bursts off in the first step of the physics and is hit in that frame, before a message tells
    //                          of the attack: the burst is on the guest's screen too. Without the fix (EnemyStateSync.ShowsInItsFirstStep: return false): 1 on the host, 0 on the guest
    //   AirBoss-gale-hop       he stands just out of reach and is in reach after a step or two. The guest's copy, held 0.1 s late, begins at the place where he is by then:
    //                          it bursts off all the same. Without the fix (EnemyStateSync.ReckonsFromHere: without ShowsInItsFirstStep, and
    //                          StrikeHold.StepsFrom: return false): 1 on the host, 0 on the guest
    //   ThunderRogue-stabs-as-the-hosts   a thunder rogue has met a wizard and stabs three times more. For the second one the wizard is out of his reach on the guest's screen alone, then on the
    //                          host's alone: the guest sees 3 and 2 stabs, as the host. Without the fix (AsksDistance.ToStab: return here): 2 and 3 on the guest
    //   AirBoss-rest-swing     the guest's copy comes to the air boss's rest 0.13 s after the word and begins the next attack in time: the ball that he holds up has not turned yet, and its
    //                          swing is heard all the same. Without the fix (EnemyStateSync.PictureBeside: return null): 1 on the host, 0 on the guest
    //   AirBoss-gale-ends      three arrows of the air boss's fan touch a wizard. A wizard's shot ends the first on the host's screen only, after its second
    //                          strike, and the second on the guest's only, where a blade ends the third too: the guest must show 2 strikes of the first, and 3 of the other two.
    //                          Without the fix (ArrowEnds.cs, begin Patch with "return;"): 3, 2 and 2 on the guest, 2, 3 and 3 on the host
    //   AirBoss-balls-own-arrows, AirBoss-rail-own-arrows   both wizards stand beside the air boss as he shoots his three arrows at his balls of wind, and a volley of his
    //                          rail. On the host the second arrow bursts at the guest's wizard and the third at the host's. The guest's first arrow touches the host's
    //                          wizard by itself: it must fly on there, and the second and third burst at whom the host's did. Without the fix (AttackTouchSync.Released:
    //                          number = ofFan ? ++_fan : 0) the guest's first bursts, and the others at nobody
    //   AirBoss-gale-thrown-back   a shield that catches on the host's screen only (it is seen on both) throws arrows of the fan back, and a blade on the guest's only takes the middle one: the same arrows
    //                               fly back on the guest, the same way, and the middle one flies on. Without the fix (ShotsMeet.IsArrow: return false): none does there;
    //                               (ArrowEnds.FliesOn without ChaosStopwatch.Refresh): the middle one is over in the next frame
    //   AirBoss-gale-thrown-back-ended   the middle one ends on the host right after it was thrown back, as when it meets the arrow beside it: the guest's ends by the
    //                               host's word. Without the fix (AttackTouchWire.IsNewsOfOneThrownBack: return false): it flies on there
    //   AirBoss-gale-walls     the other arrows of that fan fly into the walls: the same ones do on the guest, with their spark. Without the fix
    //                          (AttackTouchWire.IsNews: without "!atWall &&"): the host's word ends the guest's just before the wall
    //   EarthBoss-walls        the earth boss punches his row of walls (KnockWallSync). On the host one is struck back as soon as it is punched,
    //                          when the guest's boss has not punched yet, another one touches somebody, and a third is broken by a blow. The guest strikes and touches two
    //                          others. All end at the same places, and only the broken one without a burst on both screens, the first one behind the rest, the guest's two as if nothing had been.
    //                          The guest's own wizard is pushed as far on its screen as on the host's: a wall struck back a frame late threw it 5 units (by chance of the frames).
    //                          It is put behind the end of the row that is struck back, two units beside the boss: at his body a wall that comes back squeezes it out
    //                          between the two, to one side or the other by a tenth of a unit (2026-12-28_08-50-26: 0.93 and 2.38). If it stood there all the same, or no
    //                          wall pushed it, the step proves nothing and fails. Where it stands a moment later is compared too.
    //                          The one that touched somebody then glances off something on the host alone, by TurnedBy degrees: the guest's must follow (WallCourse).
    //                          Without the fix (KnockWallSync.SayCourse: return at once): it ends units apart
    //                          He is put where there is floor for five units behind both ends of the row (FloorForWalls), or both wizards fall and what is
    //                          measured is their way back (seen in every run up to 2026-12-28_23-57-00). If the guest's falls all the same, the step proves nothing and fails.
    //                          In the second before the walls fly it must stand still on both screens, or the push may not be theirs.
    //                          Without the fix (KnockWallSync.WaveMade: return at once): fails, units apart
    //   FinalBoss-slash-fell   the last boss falls right after his strike and gets up in his next form, and no message tells of him lying there.
    //                               The guest's copy, held 0.1 s late, strikes too. Without the fix (EnemyStateSync.SaysHowFar: return false):
    //                               1 on the host, 0 on the guest
    //   AirBoss-twister-word-late, EarthBoss-pillars-word-late, FinalBoss-balls-, FinalBoss-beam-, FinalBoss-coils-, LightningBoss-drum-, LightningBoss-orbs-word-late   an attack that aims anew at each
    //                               beat: the word of each aim comes 0.2 s late to the guest, on whose screen the wizards stand on his other side, in the stream too. All
    //                               parts go the same ways. Without the fix (AimsAnew.IsToWait: return false): the other way, some 180 degrees or 2 units and more apart
    //   LightningBoss-strike-word-late   the same, but where the orbs go off as the lightning boss's partner comes to them. Without the fix (AimsAnew.IsOrbLate: return false) they
    //                               are still on their way on the guest, up to 9 units short
    //   LightningBoss-strike-in-flight   the same without late words: the host's partner comes to some orbs, the guest's to others, while they still fly. Each goes off where the
    //                               host's did. Without the fix (ThrowLanding.OrbMayBurst: return true) those are 1.5 units and more apart
    //   FinalBoss-beam-no-word      that word never comes: the guest's copy goes on after 0.3 s before each beam, and makes them all. Without the fix it waits 0 s; with a
    //                               wait that has no end (WordWait.GoesOn: without the limit) it makes no beam
    //   LightningBoss-drum-nobody   he drums, and after his first stroke all wizards fall, each with a ring to get up with, which nobody uses. He drums on, but makes no wave on any
    //                               screen. Without the fix (EnemyTarget.NobodyStands: "return GameController.AllPlayersDead();") the guest makes one with each stroke.
    //   LightningBoss-drum-dash     he drums, and is away from his drum when he drums again: he dashes there first. He must not strike before
    //                               the dash, and strikes as often on both screens. Without the fix (the line with LeftAtOnce at the end of
    //                               EnemyStateSync.Apply): the guest's strikes before it
    //                               The statue as which he dashes breaks as often on both screens, though the guest's copy never comes to the end of a dash by itself here.
    //                               Without the fix (DashToPlace.Lands: return at once): none breaks on the guest
    //   FinalBoss-no-dash      the last boss is near enough and leaves his dash out. The guest's must not dash.
    //                               Without the fix (BossForms.DashRange: return -1): it does
    //   AirBoss-arrows-aim     on the guest's screen the wizards stand on his other side while he aims (ShownOpposite), and the guest gets his aim only by the
    //                               message of its own (BossAims): its balls fly the same ways. Without the fix (EnemyStateSync.TellAim:
    //                               return at once): degrees apart
    //                               Without BossAimPlaces.cs (begin SameWay with "return;"): some 160 degrees apart
    //   AirBoss-gale-aim, AirBoss-rail-aim, AirBoss-twister-aim, EarthBoss-bombs-aim, FireBoss-heel-aim, IceBoss-lances-aim   the same for bosses
    //                               that look where the wizard stands, long after they have picked it. The host moves the wizards after the pick. In AirBoss-gale-aim
    //                               the guest's screen shows them out of his reach instead (ShownFar). Without the fix in BossAimPlaces: SameWay ("return;" at once): rail
    //                               and heel fail; AskHost (each instruction unchanged): twister, bombs and lances; CaughtUp ("return here;"): gale, the guest's makes nothing
    //   FireBoss-barrage-pushed, FinalBoss-beam-pushed   the fire balls and the orbs of the beam begin where he stood as he began, however far a wizard inside
    //                               him pushes him on in the next moment. Without the fix (EnemyStateSync.PrepareMove: take the two states out of the last line): apart
    //   AirBoss-gale-place     the air boss makes his fan as he stops running, and the guest's copy, which is behind, stops with the host's word: the fan is where the
    //                               host's is. Without the fix (BossAimPlaces.FromHosts: return at once): some 2 units apart
    //   AirBoss-twister-begins   the air boss begins his slide with twisters by where he stands: here a little above and to the right of the middle, and the guest's copy
    //                               below and to the left of it. It winds up as long and goes round the same way, as wide. Without the fix (BossAimPlaces.StoodAt: return here): 0.125 s
    //                               shorter, and the other way round: 1.4 units
    //   FinalBoss-stones-aim   the last boss aims at the place that he noted with his pick, and on the guest's screen he stands on its other side in that moment: his
    //                               three rows of stones begin at the same places. Without "if (!__1 || __0)" and its block in BossAimPlaces.SameWay, but "if (!__1) return;":
    //                               2.5 units apart
    //   AirBoss-rail-early     the same as AirBoss-rail-aim, but the host's boss waits 0.2 s before he aims, so the guest's copy is ready before it can know
    //                               the host's aim: it waits for it. Without the fix (BossAimPlaces.MayAim: return true at once): some 180 degrees apart
    //   SkeletonMage-aim, FrostLancer-aim   on the guest's screen the wizards stand on the other side of an ordinary enemy (InfoOpposite): its copy
    //                               aims where the host's did (OtherTargets). Without the fix (OtherTargets.Same: return false at once): some 180 degrees apart
    //   Knight-aim                  the same for the side to which a knight swings. Without the fixes (EnemySwings.FacesAsOnHost: return at once, and EnemyPictures.Puts: return before it asks SideOf; either is enough by itself): 180 degrees apart
    //   Rogue-aim, Lancer-aim, SuperLancer-aim, PoisonPlant-aim   the same for the way in which a slash is turned and a plant shoots, which each works out by itself.
    //                               Without the fix (SlashAims.HostsWay: return way at once): some 180 degrees apart
    //   OrbShootFamiliar-aim, OrbChargeFamiliar-aim   the same for a summoner's orbs. Without the fix (SlashAims.HostsWay: return way at once; TakesHostsWay: return)
    //   LightningMinion-aim, WindMinion-aim, FireMinion-aim, WaterMinion-aim   the same for the first attack of a summoner's minion, which attacks by itself.
    //                               Without the fix (SlashAims.WayOfMinion: return way at once): some 180 degrees apart
    //                               The lightning minion counts once it strikes, and the guest's screen shows the wizard out of its reach too: it strikes all the same. Without the fix
    //                               (SlashAims.WalksUp: return true at once): the guest's never strikes
    //   FrostMage-two-looks         a mage looks at its target as its attack begins and again a frame later, and the message about the attack leaves between the two.
    //                               The host's sees the wizard 30 degrees further on at the second look: all its shards fly the same way on both screens
    //                               (AttackMeetsAims.cs). Without the fix (EnemyStateSync.HostAimsVolley: return at once): 30 degrees off
    //   SuperArcher-aim             the same for the way of its strafe, along which its arrows stand. Without the fix (AimWait.MayTellAim: told == 0 || told == aim)
    //   EarthArcher-mid-draw-aim, SuperArcher-mid-draw-aim   the same for a skill that begins while the archer draws, as most do. Without the fix (AimBesideVolley.Tells:
    //                               return false): some 180 degrees apart
    //   Cyclops-aim                 the same for its beam, which it aims at the body as it begins. Without the fix (OtherTargets.SameBeam: return at once): some
    //                               180 degrees apart
    //   AirBoss-rail-sides          his copy turns to the other side each time before he dashes and points: its first four pictures look to the sides that the host's
    //                               looked to. Without the fix (EnemyPictures.Puts: return before it asks SideOf): 180 degrees apart
    //   IceBoss-dash-ends           the ice boss dashes behind his ice, and on the guest's screen the wizards stand on his other side as he looks for the last time: the
    //                               ice that then goes straight on ends where the host's does. Without the fix (IceDashEnd.GoTo: return at once): several units apart
    //   FireBoss-line-slides        he dashes down his line of fire and turns to the left to slide, a picture of which no word is sent: 0.06 s later the copy
    //                               still looks to the left. Without the fix (PictureSides.Facing without "&& way != _own"): 90 degrees apart
    //   FireBoss-line-slides-first  the same with a copy that begins to dash 0.2 s late and slides before the host's does: 0.05 s after the stream has told of the
    //                               turn it looks to the left. Without the fix (PictureSides.Facing: "_own = -1" with no condition): 90 degrees apart
    //   FireBoss-line-slides-mirrored, FinalBoss-line-slides   he, and the last boss, do the same, and the guest's copy turns to the other side for it, as it can where a wizard stands straight below
    //                               him. It looks to the left all the same. Without the fix (EnemyPictures.Slides: return at once): 180 degrees apart
    //   FrostArcher-shot-aim, SuperArcher-shot-aim, SuperArcher-fan-aim, EnemyTurret-shot-aim   the same for enemies that follow a wizard until they
    //                               shoot. Without the fix (ArcherAim.TakeHostsAim, for the turret ShotPlaceSync.TurretShoots: return at once) the guest's
    //                               shoots some 180 degrees apart
    //   PoisonPlant-shot-number     its ball flies the host's way and has the same number on both screens, not 0, as those of the turret above: by it the host says where one ended.
    //                               Without the fix (AttackDice.Table: without the line of the plant, or of the turret): "its number is 0"
    //   ThunderMage-decoy-aim       the host's mage goes for a decoy, of which the stream does not tell, and the guest's sees a wizard elsewhere: the ion
    //                               spikes run the same way (AttackMeetsAims.cs). Without the fix (OtherTargets.Same: return false at once): some 90 degrees apart
    //   EarthBoss-clap-long-frame   the guest has one frame of 0.3 s in which his stone hand strikes: crater and circle lie where the stones then fly from.
    //                               Without the fix (ClapPlace.AtTheEndOfTheFrame: return true at once): up to 2.4 units beside
    //   EarthMage-wave-hunts, EarthBoss-waves-hunt   on the guest's screen the two wizards stand in each other's place while a wave looks for the nearest one.
    //                               It hunts whom the host's hunts all the same, step by step; the boss's also after the two have changed places on the host.
    //                               Without the fix (EarthWaves.Chooses: return after "__state = false;"): the other wizard at nearly every step
    //   EarthMage-wave-way     on the guest's screen the wave is put 1.4 units aside at its fifth piece. From five pieces later on each piece comes up where the
    //                               host's does all the same. Without the fix (WaveWays.ComesUp: return at once) it swings up to a unit beside (reckoned, 0.5 at least).
    //                               The mage stands still after its cast: it walked through both wizards and pushed them along, the guest's own 0.4 units less far on the
    //                               guest's screen, and the wave hunted him there (2026-12-29_13-40-33)
    //   EnemyTurret-after-extra-ball   the guest's turret has made a ball that the host's never made, so no word comes for it. The next one flies the
    //                               host's way all the same. Without the fix (ShotPlace.IsBallOf without "&& Number == state"): some 180 degrees apart
    //   WindRogue-shurikens    the first shuriken touches the guest's wizard on the host's screen only, the second on the guest's only: on both screens the
    //                               first ends and only the second turns, at the same place. Without the fix (in WindShurikens.cs begin
    //                               Show with "return false;" and Touches with "if (!NetManager.IsHost) return true;"): the guest's first one turns and its second one does not.
    //                               The host's second one then touches as soon as it has had its gust of wind, and the guest's has it too. Without the fix
    //                               (WindShurikens.Show: ShotEnd without AtThePlace): "still" on the guest. Without the wait for the gust that the host's
    //                               word names (WindShurikens.Tick: without AfterGust): "early" on the guest at 120 pictures a second
    //   BlobRoller-BlobRollState-stunned   a rolling blob is stunned on the host and touches the wizard in the same frame: the guest's bounces off too.
    //                               Without the fix (AttackTouchSync.TryEndedRoll: return false at once, after setting both numbers): 0 on the guest
    //   ThunderRogue-ThunderRogueTeleStabState-ended   the guest's shuriken is still on its way to where the host's touched as the rogue's next state comes: it ends there
    //                               all the same. Without the fix ("if (!first && interrupts)" before AttackTouchSync.ShowBeforeEnd in EnemyStateSync.TakeState): 0 on the guest
    //   BlobRoller-BlobRollState-slow      the guest's copy still winds up as it hears of the touch: it bounces only once it rolls. Without the fix
    //                               (AttackTouchSync.ShowState without the line with Rolls): 0 on the guest, where only a bounce after the winding up counts
    //   Blob-BlobAttackState-struck    a blob touches the wizard on the host and is stunned in the same frame, after that: the guest's bounces off too, wherever it is.
    //                               Without the fix (AttackTouchSync.ShowBeforeEnd: return at once): 0 on the guest in most runs, where it is not yet that near.
    //                               Without AttackTouchSync.NotOutYet (return null) the same while the copy has not jumped yet. Without the lines with
    //                               NetManager.DeliverAhead in EnemyStateSync: 0 on the guest whenever the touch and the blow arrive in one frame (seen so in
    //                               2026-12-28_12-19-07 and _13-37-54)
    //   ThunderRogue-, ThunderKnight-, EarthLancer-, BlobRoller-, SuperKnight-...-thing   the same with something that is no crate: a helper, or a likeness of ice.
    //                               Without the fix (AttackTouchSync.ByHelpers: empty): -host 0 on the guest, -guest 1 or more there
    //   Blob-, SuperBlob-, MimicEnemy-, Cyclops-, Rogue-...-thing   the attack meets something that is no wizard, on one screen only: the host's counts for both, the guest's
    //                               for none. Without the fix (AttackTouchSync.MetAThing: return true at once): -host 0 on the guest, -guest 1 or more there
    //   WindArcher-traps       two traps of a wind archer touch the guest's wizard in one frame on the host's screen only, and nothing touches them on the
    //                               guest's: both go off on both screens. Without the fix (AttackTouchSync.TrapOf: return null at once): 0 on the guest.
    //                               On the guest the wizard stands a unit aside as they go off, and the shots fly the way of the host's all the same. Without
    //                               the fix (AttackTouchSync.TrapShoots: return at once) they go another way
    // Of the next three the first has to fail without `parentEntity is Player` in ReboundSync.MayEnd: the word took the bolt off the bow (O397).
    //   ThunderArcher-bolt-one the host's bolt strikes the guest's wizard, and the guest's copy touches the host's wizard too: lightning at one wizard on both
    //                               screens. Without the fix (BoltLines.Off = true at the beginning of Patch) at both on the guest
    //   ThunderArcher-bolt-two the host's bolt strikes both, and the guest's copy touches one: at both on both screens. Without the fix
    //                               (BoltLines.StrikesAfterItsEnd: return at once) at one on the guest (seen so in 2026-12-28_22-35-45 and _22-39-49)
    //   ThunderArcher-bolt-late the same, and the host's words come only when the guest's bolt is over. Without the fix as in -bolt-two
    //   Rogue-strokes          a rogue strikes with one hand and then with the other, on the guest with the same, whose copy is made to forget which was last.
    //                               Without the fix (RogueAttackState in StateMemory.Prepare): the first two differ
    //   EarthMage-boulder-place     the guest's copy stands half a unit beside the host's as the mage lifts its boulder: it lifts it where the host's does.
    //                               Without the fix (EarthMageThrowBoulderState in EnemyStateSync.PrepareMove): about half a unit apart
    //   FlameArcher-arrow-unmade    the guest takes an arrow back that is still on the bow, as if the host's archer had never drawn it: it is gone without a blast.
    //                               Without the fix (ShotTakeBack.Finish without the lines with FireArrow): 1 blast
    //   AirBoss-rail-line      the guest's copy is 2 units behind the end of its dash as it shows the line along which it will shoot: the line begins where the
    //                               host's does. Without the fix (BossAimPlaces.BehindHost: return Vector2.zero): 2 units apart
    //   FinalBoss-cluster-touched, FinalBoss-storm-touched   a pillar or the storm of the last boss touches the guest's wizard with its first blow, and the
    //                               guest, whose copy is held 0.1 s late, hears of it before its own strikes: it strikes as often as the host's. Without the fix
    //                               (AttackTouchSync.IsTooEarly: return Held(attack)): 9 and 8 for the pillar, 6 and 8 for the storm
    //   FinalBoss-beam-touched      he sends out two beams, 1.2 units from each other, and the second one touches the guest's wizard. The guest, held 0.2 s late, hears of it
    //                               before it has that beam: the second one goes on as the host's, not the first. Without the fix
    //                               (AttackTouchSync.MayBeAnother: return false at once, and NumberOf: return 0): the first strikes some 9 times
    //   FinalBoss-first-beam-touched   the same, and the first one touches: the late copy stood some 0.7 units aside as it sent it out, and the guest takes it all the same
    //                               at once. Without the fix (AttackTouchSync.NumberOf: return 0): some 10 blows, 7 on the host
    //   FinalBoss-erasers-touched   he sends out his row of erasers. The middle one takes the guest's wizard and sends one on; then the one beside it takes the host's, further out. The guest, held
    //                               0.2 s late, lets the same two take hold. Without the fix (AttackTouchSync.NumberOf without ChaosEraser): the one sent on, which is nearer, takes the second
    //   FinalBoss-swords-touched    he throws three swords. The first sticks in the guest's wizard, just where the third flies, and the third in the host's: the same on the guest, which is held
    //                               0.2 s late. Without the fix (AttackTouchSync.NumberOf without ChaosSwordProjectile): another one sticks in the guest's wizard
    //   FinalBoss-ball-sends-hunters  the small ones of a chaos ball that has flown and touches somebody set off the same way on both screens, wherever their ring has turned to (HuntFromTheMiddle)
    //   FinalBoss-balls-touched     one of his first pair of chaos balls touches both wizards in one frame, just as the second pair is made: the small balls of that
    //                               pair fly off once, and the same ways on both screens. Without the fix (AttackTouchSync.LetsGoOnce: return true at once): twice.
    //                               Without LetsGoOnce moving them to the middle: up to 40 degrees apart. The five of a ball that flies to its end are compared too.
    //                               Balls of an attack that he made by himself just before do not count (2026-12-28_09-59-50: they were all that was compared)
    //   FinalBoss-small-ball-touched   a small ball beside a big one that flies touches a wizard: the guest's big one flies on, as the host's. Without
    //                               AttackTouchWire.MayBe (return true at once): its five small ones hunt the wizard on the guest
    //   FinalBoss-ball-touched-later   one of the first pair touches as he makes the third, and the guest's boss is 0.1 s late: the second pair flies on both screens.
    //                               Without the fix (AttackTouchWire.HasLetGo: return true at once): two flew on the guest, four on the host. And the one that touched
    //                               flies on to where the host's touched. Without that (AttackTouchWire.MustCome: return false at once): "aside" on the guest
    //   FinalBoss-hunter-touches-two   one of five small chaos balls that stand close together touches the guest's wizard, and a tenth of a second later, as it ends, the
    //                               host's. So the second word comes as the guest's has ended, as it does if another message has ended it: no other one ends by it. Without the fix (AttackTouchSync.NumberOf without ChaosBall): the second word ends another one on the guest
    //   FinalBoss-hunter-beside-another   one of the five is put to where the next one stands on the host, and touches one wizard: the same one ends on the guest. Without the fix
    //                               (the same): the next one does
    //   blob-parts             a super blob dies: each part is thrown from the same place and as high on the guest's screen (BlobSplitSync)
    // Each result is written as soon as it is known. A case that cannot be set up fails by its name, and the next one follows.
    //
    // Without the fix (AttackTouchSync.TryState: return false at once): every -host fails with 0 on the guest, every
    // -guest with 1 on the guest. AttackTouchSync.ShowState without StrikeOn: -late-host fails with 0 on the guest.
    // OwnKicks.NextOf: return Nothing: -late-host fails, its strike began units away from where it stood.
    // Without VortexSync.Catches ("return true;" at once): all five AirBossVortexState cases fail, those -host with 0 on the
    // guest, those -guest with 1. With "EndsWindupFirst(true)" in VortexSync.Show: -behind-host fails with 0 on the guest, -host and
    // -own-host in most runs: the tornado comes before the vortex has begun. Without VortexSync._again (Repeat): -lost-host fails with 0 on the guest.
    // Without the place in BlobSplitSync.GuestSplit (part.transform.position, .rigidbody2D.position): blob-parts fails, each screen rolls one of up
    // to eight free places around it.
    // Four parts: the open field (1 and 3), and the rooms of the bosses (2 and 4). The name of a step says which: one in a boss's room begins with his class
    // (StepParts.OfAttack). Guarded leaves out what is of the other parts.
    [Scenario("attack-meets-1", 1)]
    [Scenario("attack-meets-2", 2)]
    [Scenario("attack-meets-3", 3)]
    [Scenario("attack-meets-4", 4)]
    internal sealed partial class AttackMeetsProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Arm = "arm", Touch = "touch", Count = "count", Ready = "ready";
        private const float LimitSec = 20f, AttackSec = 10f, AwakeSec = 1f, ShownSec = 1.5f, Beside = 3f, IntroSec = 30f;
        private const int Deadly = 99999;

        private const float WindupSec = 2f; // of a guest's boss that is behind: the host's takes 0.75 s at most
        private static readonly Type Vortex = typeof(AirBoss.AirBossVortexState);

        private struct Case
        {
            public string Enemy, Handler;
            public Type State;
            public string? Room; // of a boss: the room makes him. He is not killed, which would end the fight
            public string? Once; // field of the state: only once it is true can the attack touch anybody
            public bool Late;    // the guest hears of it when the strike is over there
            public bool Behind;  // the guest hears of it before the attack has begun there
            public bool Lost;     // the first copy of the host's word does not arrive on the guest
            public bool HostsOwn; // the host's wizard is touched, not the guest's
            public bool Stunned; // on the host a blow stuns it, and it touches the wizard in the same frame, after that
            public bool Thing;   // it touches something that is no wizard
            public bool Struck;  // the same, but it touches the wizard first, and then the blow comes
            public bool Ended;   // the guest's shot does not come to the place before the next state does
            public bool Slow;    // the guest's copy winds up longer, and hears of the touch before it has begun
            public float After;  // the host's touch comes this long after the attack is there: a shot has flown a way by then
            public string Name => $"{Enemy}-{State.Name}{(HostsOwn ? "-own" : "")}{(Late ? "-late" : "")}{(Behind ? "-behind" : "")}{(Lost ? "-lost" : "")}{(Stunned ? "-stunned" : "")}{(Struck ? "-struck" : "")}{(Slow ? "-slow" : "")}{(Ended ? "-ended" : "")}{(Thing ? "-thing" : "")}";
            public bool OnlyHost => Late || Behind || Lost || Stunned || Struck || Slow || Ended;
            public int Touched => HostsOwn ? 0 : Guest;
        }

        private static readonly Case[] Cases =
        {
            new Case { Enemy = "ThunderRogue", State = typeof(ThunderRogue.ThunderRogueTeleStrikeState), Handler = nameof(ThunderRogue.ThunderRogueTeleStrikeState.OnTargetHit) },
            new Case { Enemy = "ThunderRogue", State = typeof(ThunderRogue.ThunderRogueTeleStrikeState), Handler = nameof(ThunderRogue.ThunderRogueTeleStrikeState.OnTargetHit), Late = true },
            new Case { Enemy = "ThunderRogue", State = typeof(ThunderRogue.ThunderRogueTeleStabState), Handler = nameof(ThunderRogue.ThunderRogueTeleStabState.OnTargetHit), After = 0.2f },
            new Case { Enemy = "ThunderRogue", State = typeof(ThunderRogue.ThunderRogueTeleStabState), Handler = nameof(ThunderRogue.ThunderRogueTeleStabState.OnTargetHit), After = 0.2f, Ended = true },
            new Case { Enemy = "ThunderKnight", State = typeof(ThunderKnight.ThunderKnightThunderChargeState), Handler = nameof(ThunderKnight.ThunderKnightThunderChargeState.OnTargetHit) },
            new Case { Enemy = "EarthLancer", State = typeof(EarthLancer.EarthLancerDrillChargeState), Handler = nameof(EarthLancer.EarthLancerDrillChargeState.OnTargetHit) },
            new Case { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Handler = nameof(BlobRoller.BlobRollState.OnTargetHit), Once = "rollStarted" },
            new Case { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Handler = nameof(BlobRoller.BlobRollState.OnTargetHit), Once = "rollStarted", Stunned = true },
            new Case { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Handler = nameof(BlobRoller.BlobRollState.OnTargetHit), Once = "rollStarted", Slow = true },
            new Case { Enemy = "Blob", State = typeof(Blob.BlobAttackState), Handler = nameof(Blob.BlobAttackState.CheckCollision) },
            new Case { Enemy = "Blob", State = typeof(Blob.BlobAttackState), Handler = nameof(Blob.BlobAttackState.CheckCollision), Struck = true },
            new Case { Enemy = "SuperBlob", State = typeof(SuperBlob.SuperBlobAttackState), Handler = nameof(SuperBlob.SuperBlobAttackState.OnTargetHit) },
            new Case { Enemy = "MimicEnemy", State = typeof(MimicEnemy.MimicAttackState), Handler = nameof(MimicEnemy.MimicAttackState.CheckCollision) },
            new Case { Enemy = "Cyclops", State = typeof(Cyclops.CyclopsAttackState), Handler = nameof(Cyclops.CyclopsAttackState.OnLaserHit) },
            new Case { Enemy = "SuperKnight", State = typeof(SuperKnight.SuperKnightLungeState), Handler = nameof(SuperKnight.SuperKnightLungeState.OnAttackHit) },
            new Case { Enemy = "Rogue", State = typeof(Rogue.RogueLungeState), Handler = nameof(Rogue.RogueLungeState.StopLunge) },
            new Case { Enemy = "Blob", State = typeof(Blob.BlobAttackState), Handler = nameof(Blob.BlobAttackState.CheckCollision), Thing = true },
            new Case { Enemy = "SuperBlob", State = typeof(SuperBlob.SuperBlobAttackState), Handler = nameof(SuperBlob.SuperBlobAttackState.OnTargetHit), Thing = true },
            new Case { Enemy = "MimicEnemy", State = typeof(MimicEnemy.MimicAttackState), Handler = nameof(MimicEnemy.MimicAttackState.CheckCollision), Thing = true },
            new Case { Enemy = "Cyclops", State = typeof(Cyclops.CyclopsAttackState), Handler = nameof(Cyclops.CyclopsAttackState.OnLaserHit), Thing = true },
            new Case { Enemy = "Rogue", State = typeof(Rogue.RogueLungeState), Handler = nameof(Rogue.RogueLungeState.StopLunge), Thing = true },
            new Case { Enemy = "ThunderRogue", State = typeof(ThunderRogue.ThunderRogueTeleStrikeState), Handler = nameof(ThunderRogue.ThunderRogueTeleStrikeState.OnTargetHit), Thing = true },
            new Case { Enemy = "ThunderKnight", State = typeof(ThunderKnight.ThunderKnightThunderChargeState), Handler = nameof(ThunderKnight.ThunderKnightThunderChargeState.OnTargetHit), Thing = true },
            new Case { Enemy = "EarthLancer", State = typeof(EarthLancer.EarthLancerDrillChargeState), Handler = nameof(EarthLancer.EarthLancerDrillChargeState.OnTargetHit), Thing = true },
            new Case { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Handler = nameof(BlobRoller.BlobRollState.OnTargetHit), Once = "rollStarted", Thing = true },
            new Case { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Handler = nameof(BlobRoller.BlobRollState.OnTargetHit), Once = "rollStarted", Stunned = true, Thing = true },
            new Case { Enemy = "SuperKnight", State = typeof(SuperKnight.SuperKnightLungeState), Handler = nameof(SuperKnight.SuperKnightLungeState.OnAttackHit), Thing = true },
            new Case { Enemy = "EarthBoss", State = typeof(EarthBoss.EarthBossDrillAttackState), Handler = nameof(EarthBoss.EarthBossDrillAttackState.OnTargetHit), Room = "EarthBossLevel", Once = "isDashing" },
            new Case { Enemy = "AirBoss", State = typeof(AirBoss.AirBossTornadoDashState), Handler = nameof(AirBoss.AirBossTornadoDashState.OnTargetHit), Room = "AirBossLevel" },
            new Case { Enemy = "FireBoss", State = typeof(FireBoss.FireBossFireDashState), Handler = nameof(FireBoss.FireBossFireDashState.OnTargetHit), Room = "FireBossLevel" },
            // In one room one after the other. -behind first: then this fight has had no vortex yet.
            new Case { Enemy = "AirBoss", State = Vortex, Handler = nameof(AirBoss.AirBossVortexState.OnHit), Room = "AirBossLevel", Behind = true },
            new Case { Enemy = "AirBoss", State = Vortex, Handler = nameof(AirBoss.AirBossVortexState.OnHit), Room = "AirBossLevel" },
            new Case { Enemy = "AirBoss", State = Vortex, Handler = nameof(AirBoss.AirBossVortexState.OnHit), Room = "AirBossLevel", HostsOwn = true },
            new Case { Enemy = "AirBoss", State = Vortex, Handler = nameof(AirBoss.AirBossVortexState.OnHit), Room = "AirBossLevel", Lost = true },
        };

        private struct PartCase
        {
            public string Name, Make;
            public string? Clock; // null with Stuns
            // Make: the method that makes a part. Clock: until the next
            public string? Room;  // null: an ordinary enemy
            public string? Enemy;
            public Type State;
            public bool Falls; // no real death: he falls right after his first part and gets up in his next form
            public bool Stuns; // it is only hit, right after its first part
            public bool Quick; // with Stuns: a super archer draws its fan a little faster on the host, so that it is heard earlier than the guest reckons from its own
            public bool Unheard; // with Stuns: the attack began right after a message, and is over before the next
            public bool AtOnce;  // with Unheard: and the blow falls in the frame in which it begins
            public bool Wakes;   // with Unheard: the guest's copy wakes only when the blow is heard of, and has shown nothing before
            public bool Second;  // with Unheard, an archer's: right after another one that has let fly 0.5 s ago. The parts of both count
            public string? Effect; // this effect is the part, not a method of the attack
            public string? Sound;  // the start of this kept sound is the part
            public string? Hum;    // beside the part, this sound has to start as often on both screens
            public bool Soon;      // the guest's copy is held only a little: it hears of the blow well before its part, and has time to go on too long
            public bool Far;       // late in its attack it asks how far away somebody is, and on one screen that is further than it reaches (TryFar)
            public bool Hops;      // a boss's: he stands just out of the reach of his attack and is in reach after a step or two (TryHop)
            public bool CutsRest;   // the copy's rest between two attacks is shorter than the host's (TryRestSwing)
            public bool OrbAtDeath; // a metal orb begins to burst, and the boss dies right after (TryOrbAtDeath)
            public bool Behind; // it is killed as the others, and the guest's copy is held well behind
            public bool Stood;  // with Bursts: a message has told that it stands again before it is hit
            public bool InStep; // it is hit in the second frame of the attack, while the engine moves the bodies
            public bool RunsUp; // a boss's, and its part is the start of his run: he only runs to somebody who is further away than his attack reaches (6.5 units, the fire boss 2)
            public bool Hides;  // its parts are going into hiding and being seen again; it is hit a while after the first
            public bool Beam;    // with First: a cyclops's, whose clock is the laser's; the guest's laser is a little quicker
            public bool Early;   // the guest has the number of the deadly blow before its copy begins the attack
            public bool Slows;   // with After: the guest's time all but stands from the word of the death on, and its copy is still behind
            public bool Held => Slows || Early || Falls || Behind || Stood || Beam || Hops || Stuns && !Unheard;
            public bool Late;  // the guest hears of the death only when the copy has gone on to the next part
            public bool First; // with Late: it is over just before its first part, and the guest hears of that when the copy has made it
            public bool Bursts; // it is over as soon as its part is made, and then it is hit; with First it dies before that
            public Type? MakeIn; // where Make is, if not in State
            public int After;    // it is killed right after so many parts, and the guest hears of that when the copy has made one more
            public int Stray;    // so many of its parts the guest may have seen before the rest was stopped
            public bool Shields;    // a copy whose shield went out must not go on as slowly as with it, nor send out its blast
            public bool Lightning;  // with Shields: what it struck with is a flash that is over by then, and nothing is left to go out
            public bool PassedOver; // with First: the copy waits for the host's word there and makes nothing
            public float Every;  // with Doomed and After: the time from one part to the next
            public float DeathComes; // with Doomed: so much later than it would, 0: DoomedLate
            public bool Doomed;  // a real blow kills it a little before its first part, and the guest hears of the death a little later than of the blow
            public bool Stands; // with Doomed: the guest's game stands still from before the blow until its copy's part is due
            public bool InFirstFrame; // with Doomed, a laser orb's: its part comes in the second frame of the attack, by no clock
            public bool ByPicture; // with First: its part comes by the picture of its swing (SwingIsNear), by no clock. Whoever has neither a Clock nor Beam nor InFirstFrame needs this
            public bool OnTheDot; // with Doomed: the guest's copy began so late that it may go on for 5 ms more as the death is heard of, and its wind-up is over in the next frame
            public bool Echoes;  // dust, a crack or a sound came with its parts, and goes with them
            public bool Blades;  // the guest's ice blades swing BladesLate after their time
            public bool Dies;    // with Stuns: it is killed, not hit
            public bool Ultimate; // a boss's attack in its strongest form
        }

        private const string WallsArm = "walls", WallsSay = "walls-say", WallsCase = "EarthBoss-walls", WallsRoom = "EarthBossLevel";
        private const int WallsOfOne = 5, HostBreaks = 4, HostTouches = 3, GuestTouches = 2, GuestStrikes = 1, HostStrikes = 0; // walls by their number, from one end of the row
        private const float SameWall = 0.1f, WellBehind = 1f, BlowBack = 500f, FliesSec = 0.1f;
        private bool _struckHere, _touchedHere; // guest: its two walls
        private const float SamePush = 0.15f; // it was 1, more than the whole push; both runs of it on record were 0.01 apart, and 0.02 as they ended
        private const string Pushed = "pushed ", Ends = "ends ";
        private const float ClearOfBoss = 1.2f;   // units from his middle: nearer, his body and a wall that comes back squeeze a wizard out to either side
        private const float BehindWall = 1.2f, IsPushed = 0.1f; // units. A wall moves a wizard that stands by 0.19 and slides off; with none it was exactly 0.00
        private const float WallsTo = 4f, RowBefore = 1.5f, RowTo = 2f; // he raises the row so far before him, and its ends are so far to either side
        private const float Roomy = 0.6f, PushRoom = 5f;                 // half a wizard's width, and how far one may be pushed back; less if the arena has no such place

        // Four units beside the middle, both wizards were put over a pit behind the ends of the row. Their way back out of it was taken for the push, in every run on record, also
        // in the green ones (attack-meets-2, seven runs of 2026-12-28; red when it was measured halfway).
        private static bool FloorForWalls(Vector2 middle, out Vector2 at, out Vector2 way)
        {
            int not = ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit;
            bool Free(Vector2 from, Vector2 to, float far) =>
                Physics2D.OverlapCircle(from, Roomy, not) == null && Physics2D.CircleCast(from, Roomy, to, far, not).collider == null;
            for (float room = PushRoom; room >= PushRoom - 2f; room--)
            foreach (var place in Enumerable.Range(-10, 21).SelectMany(x => Enumerable.Range(-6, 13).Select(y => new Vector2(x, y))).OrderBy(p => p.sqrMagnitude))
                foreach (var d in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                {
                    at = middle + place;
                    way = d;
                    Vector2 behind = at + (RowBefore - BehindWall) * d, side = RowTo * new Vector2(-d.y, d.x);
                    if (Physics2D.Linecast(middle, at, ChaosCollisions.layerAllWallAndObst).collider == null // else outside the arena
                        && Free(at, d, WallsTo + 1f) && Free(behind + side, -d, room) && Free(behind - side, -d, room)) return true;
                }
            at = way = Vector2.zero;
            return false;
        }

        private bool _fell; // the guest's wizard, since a wall may push it
        // The control: in the second in which he raises them no wall touches the wizard, and nothing else may move it either. On record it stood to the hundredth on both
        // screens (07-43-09, 09-59-50 and 10-19-07 of 2026-12-28). A guest's own wizard may be led by up to 0.15 (OwnActionPrediction).
        private const float LeastStandSec = 0.3f;
        private const string Alone = "alone ";
        private readonly StoodStill _alone = new StoodStill();
        private float _fromBoss;                  // the guest's wizard as the walls come, on the host
        private Vector2 _stoodAt; // the guest's wizard as the walls come
        private float _pushedBy;

        private bool NotePush()
        {
            if (Wizard(Guest) != null && Wizard(Guest).fsm.currentStateName is "Fall" or "TeleToLoc") _fell = true;
            if (Wizard(Guest) != null) _pushedBy = Mathf.Max(_pushedBy, Vector2.Distance(_stoodAt, Wizard(Guest).transform.position));
            return false;
        }

        // As long as no wall flies, every frame. From a little after the test has put it there. False: on the guest the push has begun by the host's word (StoodStill).
        private bool NoteAlone(bool anew = false)
        {
            if (Wizard(Guest) == null) return true;
            Vector2 at = Wizard(Guest).transform.position, hosts = PlayerStateSync.LastStreamPos[Guest];
            return _alone.Look(anew, Time.unscaledTime, at.x, at.y, !Test.IsHostRole && PlayerStateSync.HasStreamPos[Guest], hosts.x, hosts.y, WizardMoves.PutsOf(Guest));
        }

        // By a wall and by nothing else, on this screen.
        private static bool PushedByWall(float pushed, float alone, float aloneFor) => pushed >= IsPushed && alone <= StoodStill.Still && aloneFor >= LeastStandSec;

        private string AloneNow() => Alone + Text(_alone.By) + ":" + Text(_alone.For);

        private void BeginPush()
        {
            _stoodAt = Wizard(Guest).transform.position;
            _pushedBy = 0f;
            _fell = Wizard(Guest).fsm.currentStateName is "Fall" or "TeleToLoc";
            _fromBoss = _boss != null ? Vector2.Distance(_stoodAt, _boss.transform.position) : 0f;
        }

        private static readonly PartCase[] InParts =
        {
            new PartCase { Name = "BlobSpitter-volley-killed", Enemy = "BlobSpitter", State = typeof(BlobSpitter.BlobSpitState), Make = nameof(BlobSpitter.BlobSpitState.CreateThrownBlob), Clock = nameof(BlobSpitter.BlobSpitState.shotStopwatchID) },
            new PartCase { Name = "BlobSpitter-volley-late", Enemy = "BlobSpitter", State = typeof(BlobSpitter.BlobSpitState), Make = nameof(BlobSpitter.BlobSpitState.CreateThrownBlob), Clock = nameof(BlobSpitter.BlobSpitState.shotStopwatchID), Late = true },
            new PartCase { Name = "BlobSpitter-volley-stunned", Enemy = "BlobSpitter", State = typeof(BlobSpitter.BlobSpitState), Make = nameof(BlobSpitter.BlobSpitState.CreateThrownBlob), Clock = nameof(BlobSpitter.BlobSpitState.shotStopwatchID), Stuns = true },
            new PartCase { Name = "FlameZoneEnemy-fire-killed", Enemy = "FlameZoneEnemy", State = typeof(FlameZoneEnemy.FlameZoneAttackState), Make = nameof(FlameZoneEnemy.FlameZoneAttackState.CreateThrownFireball), Clock = nameof(FlameZoneEnemy.FlameZoneAttackState.atkStopwatchID) },
            new PartCase { Name = "WindZoneEnemy-arrows-behind-killed", Enemy = "WindZoneEnemy", State = typeof(WindZoneEnemy.WindZoneAttackState), Make = nameof(WindZoneEnemy.WindZoneAttackState.CreateArrow), Clock = nameof(WindZoneEnemy.WindZoneAttackState.shotStopwatchID), Behind = true },
            new PartCase { Name = "FlameZoneEnemy-fire-stunned", Enemy = "FlameZoneEnemy", State = typeof(FlameZoneEnemy.FlameZoneAttackState), Make = nameof(FlameZoneEnemy.FlameZoneAttackState.CreateThrownFireball), Clock = nameof(FlameZoneEnemy.FlameZoneAttackState.atkStopwatchID), Stuns = true },
            new PartCase { Name = "EarthZoneEnemy-waves-late", Enemy = "EarthZoneEnemy", State = typeof(EarthZoneEnemy.EarthZoneAttackState), Make = nameof(EarthZoneEnemy.EarthZoneAttackState.CreateEarthWave), Clock = nameof(EarthZoneEnemy.EarthZoneAttackState.enterStopwatchID), Late = true, First = true, Echoes = true },
            new PartCase { Name = "EarthZoneEnemy-waves-late-stunned", Enemy = "EarthZoneEnemy", State = typeof(EarthZoneEnemy.EarthZoneAttackState), Make = nameof(EarthZoneEnemy.EarthZoneAttackState.CreateEarthWave), Clock = nameof(EarthZoneEnemy.EarthZoneAttackState.enterStopwatchID), Late = true, First = true, Stuns = true },
            new PartCase { Name = "FrostZoneEnemy-ice-doomed", Enemy = "FrostZoneEnemy", State = typeof(FrostZoneEnemy.FrostZoneAttackState), Make = nameof(FrostZoneEnemy.FrostZoneAttackState.CreateFrostStab), Clock = nameof(FrostZoneEnemy.FrostZoneAttackState.enterStopwatchID), First = true, Doomed = true },
            new PartCase { Name = "FrostZoneEnemy-blades-killed", Enemy = "FrostZoneEnemy", State = typeof(FrostZoneEnemy.FrostZoneAttackState), Make = "", Sound = "IceSwordSwing", Stuns = true, Dies = true, Soon = true, Blades = true },
            new PartCase { Name = "FrostZoneEnemy-blades-stunned", Enemy = "FrostZoneEnemy", State = typeof(FrostZoneEnemy.FrostZoneAttackState), Make = "", Sound = "IceSwordSwing", Stuns = true, Soon = true, Blades = true },
            new PartCase { Name = "LaserOrb-lasers-doomed", Enemy = "LaserOrb", State = typeof(LaserOrb.LaserOrbAttackState), Make = nameof(LaserOrb.LaserOrbAttackState.CreateLasers), First = true, Doomed = true, InFirstFrame = true },
            new PartCase { Name = "LaserOrb-lasers-doomed-before", Enemy = "LaserOrb", State = typeof(LaserOrb.LaserOrbAttackState), Make = nameof(LaserOrb.LaserOrbAttackState.CreateLasers), First = true, Doomed = true, InFirstFrame = true, Early = true, DeathComes = 0.2f },
            new PartCase { Name = "EarthZoneEnemy-waves-doomed", Enemy = "EarthZoneEnemy", State = typeof(EarthZoneEnemy.EarthZoneAttackState), Make = nameof(EarthZoneEnemy.EarthZoneAttackState.CreateEarthWave), Clock = nameof(EarthZoneEnemy.EarthZoneAttackState.enterStopwatchID), First = true, Doomed = true },
            new PartCase { Name = "SkeletonMage-volley-doomed", Enemy = "SkeletonMage", State = typeof(Mage.MageSpreadShotState), MakeIn = typeof(Mage.BaseSpreadShotState), Make = nameof(Mage.BaseSpreadShotState.CreateProjectile), After = 1, Every = 0.1f, DeathComes = 0.15f, Doomed = true },
            new PartCase { Name = "NeutralArcher-shot-doomed", Enemy = "Archer", State = typeof(Archer.NeutralArcherAttackState), MakeIn = typeof(Archer.ArcherAttackSkillState), Make = nameof(Archer.ArcherAttackSkillState.ReleaseProjectile), Clock = nameof(Archer.NeutralArcherAttackState.chargeDelayStopwatchID), First = true, Doomed = true },
            new PartCase { Name = "NeutralArcher-shot-doomed-stood", Enemy = "Archer", State = typeof(Archer.NeutralArcherAttackState), MakeIn = typeof(Archer.ArcherAttackSkillState), Make = nameof(Archer.ArcherAttackSkillState.ReleaseProjectile), Clock = nameof(Archer.NeutralArcherAttackState.chargeDelayStopwatchID), First = true, Doomed = true, Stands = true },
            new PartCase { Name = "FrostZoneEnemy-ice-doomed-stood", Enemy = "FrostZoneEnemy", State = typeof(FrostZoneEnemy.FrostZoneAttackState), Make = nameof(FrostZoneEnemy.FrostZoneAttackState.CreateFrostStab), Clock = nameof(FrostZoneEnemy.FrostZoneAttackState.enterStopwatchID), First = true, Doomed = true, Stands = true },
            new PartCase { Name = "Lancer-leap-doomed", Enemy = "Lancer", State = typeof(Lancer.LancerLeapAttackState), Make = "", Sound = "StandardJump", Clock = nameof(Lancer.LancerLeapAttackState.windupStopwatchID), First = true, Doomed = true },
            new PartCase { Name = "Lancer-leap-on-the-dot", Enemy = "Lancer", State = typeof(Lancer.LancerLeapAttackState), Make = "", Sound = "StandardJump", Clock = nameof(Lancer.LancerLeapAttackState.windupStopwatchID), First = true, Doomed = true, OnTheDot = true },
            new PartCase { Name = "Ghoul-swing-on-the-dot", Enemy = "Ghoul", State = typeof(Enemy.AttackState), Make = "", Sound = "GhoulAttack", First = true, ByPicture = true, Doomed = true, OnTheDot = true },
            new PartCase { Name = "ThunderZoneEnemy-bomb-late", Enemy = "ThunderZoneEnemy", State = typeof(ThunderZoneEnemy.ThunderZoneAttackState), Make = nameof(ThunderZoneEnemy.ThunderZoneAttackState.ExecuteAttack), Clock = nameof(ThunderZoneEnemy.ThunderZoneAttackState.enterStopwatchID), Late = true, First = true },
            new PartCase { Name = "SuperLancer-lances-late", Enemy = "SuperLancer", State = typeof(SuperLancer.SuperLancerHundredLanceState), Make = nameof(SuperLancer.SuperLancerHundredLanceState.CreateLanceStab), Late = true, After = 6 },
            new PartCase { Name = "SuperLancer-lances-as-time-stands", Enemy = "SuperLancer", State = typeof(SuperLancer.SuperLancerHundredLanceState), Make = nameof(SuperLancer.SuperLancerHundredLanceState.CreateLanceStab), After = 9, Slows = true },
            new PartCase { Name = "WindLancer-flurry-as-time-stands", Enemy = "WindLancer", State = typeof(WindLancer.WindLancerWindFlurryState), Make = nameof(WindLancer.WindLancerWindFlurryState.CreateWindFlurry), Clock = nameof(WindLancer.WindLancerWindFlurryState.attackStopwatchID), After = 2, Slows = true },
            new PartCase { Name = "WindZoneEnemy-arrows-as-time-stands", Enemy = "WindZoneEnemy", State = typeof(WindZoneEnemy.WindZoneAttackState), Make = nameof(WindZoneEnemy.WindZoneAttackState.ShootArrows), Clock = nameof(WindZoneEnemy.WindZoneAttackState.shotStopwatchID), After = 2, Slows = true },
            new PartCase { Name = "ThunderMage-blast-late", Enemy = "ThunderMage", State = typeof(ThunderMage.ThunderMageThunderBlastState), Make = nameof(ThunderMage.ThunderMageThunderBlastState.CreateThunderBlast), Clock = nameof(ThunderMage.ThunderMageThunderBlastState.windupStopwatchID), Late = true, First = true, PassedOver = true },
            new PartCase { Name = "WindArcher-trap-late", Enemy = "WindArcher", State = typeof(WindArcher.WindArcherWindTrapState), Make = nameof(WindArcher.WindArcherWindTrapState.CreateVortexTrap), Clock = nameof(WindArcher.WindArcherWindTrapState.windupStopwatchID), Late = true, First = true, Echoes = true },
            new PartCase { Name = "WindArcher-trap-late-stunned", Enemy = "WindArcher", State = typeof(WindArcher.WindArcherWindTrapState), Make = nameof(WindArcher.WindArcherWindTrapState.CreateVortexTrap), Clock = nameof(WindArcher.WindArcherWindTrapState.windupStopwatchID), Late = true, First = true, Stuns = true, Echoes = true },
            new PartCase { Name = "FlameKnight-shield-late-stunned", Enemy = "FlameKnight", State = typeof(FlameKnight.FlameKnightFlameShieldState), Make = nameof(FlameKnight.FlameKnightFlameShieldState.ExecuteSkill), Clock = nameof(FlameKnight.FlameKnightFlameShieldState.windupStopwatchID), Late = true, First = true, Stuns = true, Shields = true },
            new PartCase { Name = "ThunderKnight-shield-late-stunned", Enemy = "ThunderKnight", State = typeof(ThunderKnight.ThunderKnightThunderShieldState), Make = nameof(ThunderKnight.ThunderKnightThunderShieldState.ExecuteSkill), Clock = nameof(ThunderKnight.ThunderKnightThunderShieldState.windupStopwatchID), Late = true, First = true, Stuns = true, Shields = true, Lightning = true },
            new PartCase { Name = "EarthMage-wave-late", Enemy = "EarthMage", State = typeof(EarthMage.EarthMageEarthWaveState), MakeIn = typeof(EarthWave), Make = nameof(EarthWave.ActivateWave), Clock = nameof(EarthMage.EarthMageEarthWaveState.windupStopwatchID), Late = true, First = true, Stray = 2 },
            new PartCase { Name = "EarthRogue-crater-stunned", Enemy = "EarthRogue", State = typeof(EarthRogue.EarthRogueBurrowAttackState), Make = "", Effect = "FloorCraterMed", Stuns = true },
            new PartCase { Name = "EarthMage-rock-stunned", Enemy = "EarthMage", State = typeof(EarthMage.EarthMageShootRockState), Make = nameof(EarthMage.EarthMageShootRockState.SummonBoulder), Stuns = true },
            new PartCase { Name = "Cyclops-beam-stunned", Enemy = "Cyclops", State = typeof(Cyclops.CyclopsAttackState), Make = "", Effect = "AirWaveShockwave", Stuns = true }, // of Laser.ShootState.OnEnter
            new PartCase { Name = "Cyclops-beam-killed-before", Enemy = "Cyclops", State = typeof(Cyclops.CyclopsAttackState), Make = "", Effect = "AirWaveShockwave", First = true, Beam = true },
            new PartCase { Name = "Cyclops-beam-no-hum", Enemy = "Cyclops", State = typeof(Cyclops.CyclopsAttackState), Make = "", Effect = "AirWaveShockwave", Hum = "ChaosBeamLoop", Stuns = true, Soon = true },
            new PartCase { Name = "ThunderArcher-drawn-unheard", Enemy = "ThunderArcher", State = typeof(ThunderArcher.ThunderArcherShockArrowState), Make = nameof(ThunderArcher.ThunderArcherShockArrowState.CreateProjectile), Stuns = true, Unheard = true },
            new PartCase { Name = "ThunderArcher-second-unheard", Enemy = "ThunderArcher", State = typeof(ThunderArcher.ThunderArcherShockArrowState), Make = nameof(ThunderArcher.ThunderArcherShockArrowState.CreateProjectile), Stuns = true, Unheard = true, Second = true },
            new PartCase { Name = "EarthMage-boulder-unheard", Enemy = "EarthMage", State = typeof(EarthMage.EarthMageThrowBoulderState), Make = nameof(EarthMage.EarthMageThrowBoulderState.CreateBoulder), Stuns = true, Unheard = true },
            new PartCase { Name = "EarthKnight-shield-unheard", Enemy = "EarthKnight", State = typeof(EarthKnight.EarthKnightExplosionShieldState), Make = nameof(EarthKnight.EarthKnightExplosionShieldState.CreateExplosionShield), Stuns = true, Unheard = true },
            new PartCase { Name = "OrbShootFamiliar-windup-unheard", Enemy = "OrbShootFamiliar", State = typeof(OrbShootFamiliar.OrbShootAttackState), Make = nameof(OrbShootFamiliar.OrbShootAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "OrbChargeFamiliar-windup-unheard", Enemy = "OrbChargeFamiliar", State = typeof(OrbChargeFamiliar.OrbChargeAttackState), Make = nameof(OrbChargeFamiliar.OrbChargeAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "OrbChargeFamiliar-woken-unheard", Enemy = "OrbChargeFamiliar", State = typeof(OrbChargeFamiliar.OrbChargeAttackState), Make = nameof(OrbChargeFamiliar.OrbChargeAttackState.OnEnter), Stuns = true, Unheard = true, Wakes = true },
            new PartCase { Name = "OrbMetalFamiliar-spin-unheard", Enemy = "OrbMetalFamiliar", State = typeof(OrbMetalFamiliar.SpinAttackState), Make = nameof(OrbMetalFamiliar.SpinAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "MovingStatue-roar-unheard", Enemy = "MovingStatue", State = typeof(MovingStatue.MovingStatueAttackState), Make = nameof(MovingStatue.MovingStatueAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "Rogue-swing-unheard", Enemy = "Rogue", State = typeof(Rogue.RogueAttackState), Make = "", Sound = "RogueAttack", Stuns = true, Unheard = true },
            new PartCase { Name = "Lancer-swing-unheard", Enemy = "Lancer", State = typeof(Lancer.LancerAttackStateRotational), Make = "", Sound = "LancerAttackWindup", Stuns = true, Unheard = true },
            new PartCase { Name = "SuperArcher-ready-unheard", Enemy = "SuperArcher", State = typeof(MiniBoss.MiniBossReadyState), Make = nameof(MiniBoss.MiniBossReadyState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "Coffin-circle-unheard", Enemy = "Coffin", State = typeof(Coffin.CoffinAttackState), Make = nameof(Coffin.CoffinAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "BlobRoller-warning-unheard", Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), MakeIn = typeof(Enemy.SkillState), Make = nameof(Enemy.SkillState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "BlobRoller-warning-at-once-unheard", Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), MakeIn = typeof(Enemy.SkillState), Make = nameof(Enemy.SkillState.OnEnter), Stuns = true, Unheard = true, AtOnce = true },
            new PartCase { Name = "ThunderZoneEnemy-drill-unheard", Enemy = "ThunderZoneEnemy", State = typeof(ThunderZoneEnemy.ThunderZoneAttackState), Make = nameof(ThunderZoneEnemy.ThunderZoneAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "FlameZoneEnemy-burst-unheard", Enemy = "FlameZoneEnemy", State = typeof(FlameZoneEnemy.FlameZoneAttackState), Make = nameof(FlameZoneEnemy.FlameZoneAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "WindZoneEnemy-wind-unheard", Enemy = "WindZoneEnemy", State = typeof(WindZoneEnemy.WindZoneAttackState), Make = nameof(WindZoneEnemy.WindZoneAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "EarthZoneEnemy-charge-unheard", Enemy = "EarthZoneEnemy", State = typeof(EarthZoneEnemy.EarthZoneAttackState), Make = nameof(EarthZoneEnemy.EarthZoneAttackState.OnEnter), Stuns = true, Unheard = true },
            new PartCase { Name = "EarthRogue-wave-late", Enemy = "EarthRogue", State = typeof(EarthRogue.EarthRogueEarthDashState), MakeIn = typeof(EarthWave), Make = nameof(EarthWave.ActivateWave), Late = true, After = 1, Echoes = true },
            new PartCase { Name = "EarthRogue-wave-late-stunned", Enemy = "EarthRogue", State = typeof(EarthRogue.EarthRogueEarthDashState), MakeIn = typeof(EarthWave), Make = nameof(EarthWave.ActivateWave), Late = true, After = 1, Stuns = true, Echoes = true },
            new PartCase { Name = "LightningBoss-orb-burst-at-death", Room = "LightningBossLevel", State = typeof(OrbMetalFamiliar.BurstAttackState), Make = "", Sound = "LightningPinball", OrbAtDeath = true },
            new PartCase { Name = "BlobRoller-roll-struck-early", Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Make = "", Sound = "BlobSpin", Stuns = true },
            new PartCase { Name = "SuperArcher-fan-drawn-struck", Enemy = "SuperArcher", State = typeof(SuperArcher.SuperArcherSpreadShotState), Make = "", Sound = "ArcherAttackWindup", Stuns = true },
            new PartCase { Name = "SuperArcher-fan-drawn-early", Enemy = "SuperArcher", State = typeof(SuperArcher.SuperArcherSpreadShotState), Make = "", Sound = "ArcherAttackWindup", Stuns = true, Quick = true },
            new PartCase { Name = "SuperArcher-fan-drawn-early-killed", Enemy = "SuperArcher", State = typeof(SuperArcher.SuperArcherSpreadShotState), Make = "", Sound = "ArcherAttackWindup", Stuns = true, Dies = true, Quick = true },
            new PartCase { Name = "EarthKnight-reflect-struck", Enemy = "EarthKnight", State = typeof(EarthKnight.EarthKnightReflectShieldState), MakeIn = typeof(ReflectShield), Make = nameof(ReflectShield.Start), Stuns = true },
            new PartCase { Name = "OrbMetalFamiliar-burst-hit", Enemy = "OrbMetalFamiliar", State = typeof(OrbMetalFamiliar.BurstAttackState), MakeIn = typeof(LightningBurst), Make = nameof(LightningBurst.CreateBurst), Clock = nameof(OrbMetalFamiliar.BurstAttackState.delayStopwatchID), Bursts = true },
            new PartCase { Name = "OrbMetalFamiliar-burst-stood-hit", Enemy = "OrbMetalFamiliar", State = typeof(OrbMetalFamiliar.BurstAttackState), MakeIn = typeof(LightningBurst), Make = nameof(LightningBurst.CreateBurst), Clock = nameof(OrbMetalFamiliar.BurstAttackState.delayStopwatchID), Bursts = true, Stood = true },
            new PartCase { Name = "OrbMetalFamiliar-burst-killed", Enemy = "OrbMetalFamiliar", State = typeof(OrbMetalFamiliar.BurstAttackState), MakeIn = typeof(LightningBurst), Make = nameof(LightningBurst.CreateBurst), Clock = nameof(OrbMetalFamiliar.BurstAttackState.delayStopwatchID), Bursts = true, First = true },
            new PartCase { Name = "Lancer-dash-hit", Enemy = "Lancer", State = typeof(Enemy.DiagonalDashState), Make = nameof(Enemy.DiagonalDashState.PlayDashEffects), InStep = true },
            new PartCase { Name = "ThunderRogue-stabs-as-the-hosts", Enemy = "ThunderRogue", State = typeof(ThunderRogue.ThunderRogueTeleStrikeState), Make = "", Far = true },
            new PartCase { Name = "Rogue-hides-late", Enemy = "Rogue", State = typeof(Rogue.RogueStealthState), MakeIn = typeof(Enemy.StealthState), Make = nameof(Enemy.StealthState.ToggleStealth), Hides = true, Behind = true },
            new PartCase { Name = "FireBoss-combo-first-step", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFireComboState), Make = "", Sound = "FireArcEnd", Stuns = true, Unheard = true, RunsUp = true },
            new PartCase { Name = "AirBoss-rest-swing", Room = "AirBossLevel", State = typeof(AirBoss.AirBossIdleState), Make = "", Sound = "HeavySwing", CutsRest = true },
            new PartCase { Name = "AirBoss-gale-first-step", Room = "AirBossLevel", State = typeof(AirBoss.AirBossGaleBlastState), MakeIn = typeof(DashAirBurst), Make = nameof(DashAirBurst.Burst), Stuns = true, Unheard = true, RunsUp = true },
            new PartCase { Name = "AirBoss-gale-hop", Room = "AirBossLevel", State = typeof(AirBoss.AirBossGaleBlastState), MakeIn = typeof(DashAirBurst), Make = nameof(DashAirBurst.Burst), Hops = true },
            new PartCase { Name = "EarthBoss-rocks-killed", Room = "EarthBossLevel", State = typeof(EarthBoss.EarthBossRockThrowState), Make = nameof(EarthBoss.EarthBossRockThrowState.CreateRock), Clock = nameof(EarthBoss.EarthBossRockThrowState.punchStopwatchID) },
            new PartCase { Name = "EarthBoss-rocks-as-time-stands", Room = "EarthBossLevel", State = typeof(EarthBoss.EarthBossRockThrowState), Make = nameof(EarthBoss.EarthBossRockThrowState.CreateRock), Clock = nameof(EarthBoss.EarthBossRockThrowState.punchStopwatchID), After = 2, Slows = true },
            new PartCase { Name = "FireBoss-line-killed", Room = "FireBossLevel", State = typeof(FireBoss.FireBossDragonLineState), Make = nameof(FireBoss.FireBossDragonLineState.CreateFireArcs), Clock = nameof(FireBoss.FireBossDragonLineState.shotStopwatchID) },
            new PartCase { Name = "FinalBoss-dash-unheard", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossDashState), Make = nameof(FinalBoss.FinalBossDashState.PlayDashEffects), Stuns = true, Unheard = true },
            new PartCase { Name = "FinalBoss-cluster-unheard", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossSuperClusterState), Make = nameof(FinalBoss.FinalBossSuperClusterState.CreateChaosCluster), Stuns = true, Unheard = true },
            new PartCase { Name = "FinalBoss-wave-late-stunned", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosWaveState), Make = nameof(FinalBoss.FinalBossChaosWaveState.CreateChaosWave), Clock = nameof(FinalBoss.FinalBossChaosWaveState.windupStopwatchID), Late = true, First = true, Stuns = true },
            new PartCase { Name = "FinalBoss-beams-late-stunned", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosBeamState), Make = nameof(FinalBoss.FinalBossChaosBeamState.CreateChaosBeamOrb), Clock = nameof(FinalBoss.FinalBossChaosBeamState.windupStopwatchID), Late = true, First = true, Stuns = true, Ultimate = true },
            new PartCase { Name = "FinalBoss-coils-stunned", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosGrabState), MakeIn = typeof(MortalCoil), Make = nameof(MortalCoil.CreateMortalCoilProj), Stuns = true, Behind = true },
            new PartCase { Name = "FinalBoss-coils-ultimate-stunned", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosGrabState), MakeIn = typeof(MortalCoil), Make = nameof(MortalCoil.CreateMortalCoilProj), Stuns = true, Ultimate = true, Behind = true },
            new PartCase { Name = "FinalBoss-slash-fell", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossAirAttackState), Make = nameof(FinalBoss.FinalBossAirAttackState.CreateWindSlash), Clock = nameof(FinalBoss.FinalBossAirAttackState.windupStopwatchID), Falls = true },
        };

        private const float ToldTooShort = 0.0195f, StepJustWas = 0.0025f, HiddenSec = 0.3f; // StepJustWas: then the second step from now falls into the frame after the next
        private static Enemy? _stepHits; // host
        private static float _dashedAt;
        private static int _dashedIn;
        private static bool _hitInStep;

        // Host: as a shot that touches it.
        private static void HitsInStep(Enemy.DiagonalDashState __instance)
        {
            if (_stepHits == null || !ReferenceEquals(__instance.parent, _stepHits) || _parts == 0 || Time.frameCount < _dashedIn + 2) return;
            var hit = _stepHits;
            _stepHits = null;
            if (Time.time - _dashedAt >= ToldTooShort) return; // once more
            hit.hitStunDurationModifier = LongStun;
            hit.fsm.ChangeState("Hurt", true);
            _hitInStep = true;
        }

        private static string? _dotClock; // guest: OnTheDot, and the clock of the wind-up. "": a swing, which goes by its picture
        private static int _dots;
        private const float DotSec = 0.005f;

        private static void OnTheDot(EnemyDeath __0, out EnemyNetId? __state)
        {
            __state = null;
            if (_dotClock == null || _dots > 0) return;
            var copy = EnemyStateSync.Puppets.FirstOrDefault(one => one != null && one.Id == __0.Id);
            if (copy == null || copy.StateDone || __0.Attack != (byte)copy.AppliedSeq || copy.Entity.fsm.currentState.GetType() != _partOf || _parts > 0 || __0.LetOff || __0.AttackSteps > 0) return;
            copy.AppliedAt = Time.time - __0.AttackMs / 1000f + DotSec;
            __state = copy;
        }

        private static void WindupIsOver(EnemyNetId? __state, bool __result)
        {
            if (__state == null || !__result) return;
            Diagnostics.SyncRecorder.StepApart("a wind-up that is over at once on the guest");
            var state = __state.Entity.fsm.currentState;
            if (_dotClock == "")
            {
                var enemy = (Enemy)__state.Entity;
                enemy.anim.Play(enemy.anim.GetCurrentAnimatorStateInfo(0).fullPathHash, -1, SoundsAt(enemy) + 0.01f);
                enemy.anim.Update(0f);
            }
            else
                foreach (string clock in new[] { "chargeStopwatchID", _dotClock! })
                    if (AccessTools.Field(state.GetType(), clock) is System.Reflection.FieldInfo field) ChaosStopwatch.Stop((int)field.GetValue(state));
            _dots++;
        }

        // Guest, for Stands: the blow falls 0.035 s before the part of the host's enemy, and the copy is 0.04 to 0.08 s behind it. So the number comes within this nap.
        private const float NapBefore = 0.15f;
        private const int NapMs = 165;
        private static string? _napClock;
        private static EnemyNetId? _napped;
        private static int _naps; // 1: the number of the deadly blow was not here before the nap, and was right after it
        private static bool _lies; // guest: its copies lie there until the blow is heard of

        private static bool HasNumber(EnemyNetId copy) => AttackBeats.AwaitsDeath(copy, copy.Entity.fsm.currentState) || copy.Beats?.WaitsForDeath(copy.Entity.fsm.currentState) == true;

        // The last stage of a frame: its news is read.
        private static void StandStill()
        {
            if (_napped != null)
            {
                if (_napped.Entity != null && _napped.Entity.fsm?.currentState != null && HasNumber(_napped)) _naps = 1;
                _napped = null;
                return;
            }
            if (_napClock == null || _partOf == null) return;
            foreach (var copy in EnemyStateSync.Puppets)
            {
                if (copy == null || copy.Entity == null || copy.StateDone || copy.Entity.fsm?.currentState is not IState state || state.GetType() != _partOf) continue;
                int clock = (int)AccessTools.Field(state.GetType(), _napClock).GetValue(state);
                float left = ChaosStopwatch.GetRemainingTime(clock);
                if (left <= 0f || left > NapBefore) continue;
                _napClock = null;
                if (HasNumber(copy)) return;
                _napped = copy;
                LaneLink.Nap(NapMs);
                return;
            }
        }

        private static float SoundsAt(Enemy enemy) => enemy.attackAnimAudioPlayTime;

        // Host: the picture of its swing comes to the sound in a moment.
        private static bool SwingIsNear(Enemy enemy)
        {
            var picture = enemy.anim.GetCurrentAnimatorStateInfo(0);
            return picture.IsName("Attack" + enemy.facingDirection) && picture.normalizedTime < SoundsAt(enemy) && (SoundsAt(enemy) - picture.normalizedTime) * picture.length <= DoomedBefore;
        }

        private static readonly Type[] BurstAt = { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float), typeof(bool) };
        private const string Parts = "attack-parts", DeadState = "Dead";
        private const float VolleyDoomed = 0.05f; // a mage's fireballs come every 0.1 s: the host's must be dead a frame after the blow
        private const float DoomedBefore = 0.035f, DoomedLate = 0.05f; // the host's is dead a frame after the blow, before its part. The death is here about 0.075 s after the blow: later than the copy's part is due, and within BeatCount.DoomedSec
        private const float JustBefore = 0.025f; // the death falls into one of the last two frames before the part
        private const float BurstSize = 2f;
        private const float FuseSec = 0.2f; // time for a message to tell of the burst
        // More than a blow or a death waits for the time alone, less than for a part: in the middle of the two, as the words themselves take 0.06 to 0.1 s. With 0.28 s the copy's coils were due in
        // the frame in which the wait ended (attack-meets-4 2026-12-30_16-42-57, 377.1 s).
        private const float BehindSec = (LateAttack.LongestSec + LateAttack.LongestShortSec) / 2f;
        private const float HidesLateSec = 0.28f; // no wait ends this one: the rogue is taken out of its state
        private const float SoonHeldSec = 0.05f, HeldSec = 0.1f, LandsHeldSec = 0.16f, FallSec = 2f; // HeldSec: the copy has not struck when it hears of the fall, but does within the 0.15 s that this waits
        private const float MostLateSec = 0.3f; // a blob comes every 0.15 s
        private static bool _hearsLate;   // guest: of the present case
        private static bool _isDeaf;      // guest: takes no news now, and the recording says so
        private static int _passedOver;   // guest: parts that the mod did not let the copy make
        private static bool _hearsAfterFirst, _copyAttacks; // guest: the same, and whether its copy has begun that attack
        private const float LongestWindup = 2f; // a super lancer's and its first seven lances take the longest
        private static float _deafSince;  // guest: when its copy made its first part
        private static Boss? _falls; // host: nothing is sent while he lies there
        private const float LongAgo = 0.5f; // no copy can lack it any more
        private static bool _addsUp; // the present case is one with Second
        private const float SoonSec = 0.6f, LongStun = 10f; // before he dashes or it shoots again; times 0.36 s of a zone enemy, longer than ShownSec
        private const string MinionCase = "EarthMinion-landing-stunned", MinionLateCase = "EarthMinion-landing-late", MinionArm = "minion", Landings = "landings";
        private const string CoffinCase = "Coffin-landing-killed", CoffinLateCase = "Coffin-landing-late";
        private const string OfCoffin = "coffin";
        private static bool _coffins;          // guest: the same for a coffin, from the beginning of its attack
        private const float ComesDownWithin = 2f; // after 1.04 s
        private static int _landings;
        private static Type? _partOf;   // the attack of the present case
        private static string? _effect; // likewise
        private static string? _sound, _hum;
        private static int _hums;
        private static Type? _madeIn;   // likewise
        private static string? _make;   // likewise: another case can count another method of the same class
        private static int _hearsAfter; // guest: it hears nothing of the attack until its copy has made so many parts, 0: this case is not such a one
        private static bool _minionLate;       // guest: from the fall of a minion until it has landed here it hears nothing
        private static float _landsLate = -1f; // since when. -1: it hears
        private const float LandsWithin = 1f;  // it falls for 0.75 s at most
        private static int _parts; // that a boss made on this screen in his last attack of those
        private static bool _quiet;       // nothing touches by itself
        private static Type? _kind;       // of the present case
        private static string? _once;     // likewise
        private static bool _late, _behind, _slow; // guest: likewise
        private static bool _saysHeld; // guest: the recording says that the news is kept back, and not yet that this is over
        private const float LongerSec = 0.1f, SamePlace = 0.5f;
        private static Vector2 _stood;    // guest: where its rogue was as it began to wind up
        private static float _struckOff;  // guest: how far from there its strike began, -1: there was none
        private static int _reactions;    // calls of its handler on this screen
        private bool _touched;            // guest: it has made its touch
        private Vector2 _home, _aside, _up;
        private readonly HashSet<string> _told = new HashSet<string>();
        private Boss? _boss;              // host: of the room, once he fights
        private string _fault = "";       // host: what went wrong while it waited for something

        private readonly int _part;
        private bool Mine(string name) => (Test.OnlySome || StepParts.OfAttack(name) == _part) && Test.Wants(name);

        public AttackMeetsProof(IScenarioHost test, int part) : base(test, false)
        {
            _part = part;
            foreach (var one in InParts)
                if ((one.Room != null) != StepParts.InRoomOfBoss(one.Name)) throw new InvalidOperationException(one.Name + ": a step in a boss's room begins with his class, and no other");
            // Two orders of one name: the guest obeyed only the first, and counted nothing of the attacks in parts (2026-12-27_22-59-44_L1).
            var orders = new[] { Arm, Touch, Count, Parts, PartsArm, PartsSay, MinionArm, Landings, WallsArm, WallsSay, LeaveArm, LeaveSay, Aims, Gale, OneAim, OneShot, Shurikens, Traps, Hunts, Way, Orbs, Storms, Back, Bolt, PartnerArm, PartnerStrike, PartnerAway, PartnerBack, Lone, BarrierArm, BarrierGo, FallsArm, FallsSay, GlowArm, GlowSay };
            if (orders.Distinct().Count() != orders.Length) throw new InvalidOperationException("two orders have the same name");
            _quiet = false;
            _throws = null;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), "Bind"),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PartBegins)));
            _partOf = null;
            _effect = null;
            var patched = new HashSet<System.Reflection.MethodBase>(); // two cases can have the same
            var begun = new HashSet<System.Reflection.MethodBase>();
            foreach (var one in InParts)
            {
                var makes = one.Effect != null || one.Sound != null ? null : AccessTools.DeclaredMethod(one.MakeIn ?? one.State, one.Make, one.MakeIn == typeof(LightningBurst) ? BurstAt : null);
                if (makes != null && patched.Add(makes)) F4Patches.Harmony.Patch(makes, postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PartMade)));
                var begins = AccessTools.Method(one.State, nameof(AirBoss.AirBossGaleBlastState.OnEnter));
                begins = AccessTools.DeclaredMethod(begins.DeclaringType, "OnEnter"); // an archer's stands in the class before
                if (begun.Add(begins)) F4Patches.Harmony.Patch(begins, prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PartsBegin)));
            }
            _stepHits = null;
            _bladesLate = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrostStab), nameof(FrostStab.Start)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BladeStarts)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.DiagonalDashState), nameof(Enemy.DiagonalDashState.FixedUpdate)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HitsInStep)));
            foreach (var emits in typeof(ParticleEffect).GetMethods().Where(m => m.Name == "Emit" && m.DeclaringType == typeof(ParticleEffect)))
                F4Patches.Harmony.Patch(emits, postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(EffectMade)));
            NoteStops();
            NoteDistances();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Coffin), nameof(Coffin.Land)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(CoffinLands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMinion.EarthMinionAttackState), nameof(EarthMinion.EarthMinionAttackState.HandleLanding)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Lands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(Drum, nameof(LightningBoss.LightningBossThunderDrumState.CreateThunderWave)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Drums)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(Drum, nameof(LightningBoss.LightningBossThunderDrumState.OnEnter)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(DrumBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss.LightningBossDashState), nameof(LightningBoss.LightningBossDashState.Update)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(EndsDash)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss), nameof(LightningBoss.EmitStatueMetalBreak)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(StatueBroke)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(LastDash, nameof(FinalBoss.FinalBossDashState.OnEnter)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(DashBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(LastDash, nameof(FinalBoss.FinalBossDashState.PlayDashEffects)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Dashes)));
            NoteBeginnings();
            _aims = null;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossAirRailState), nameof(AirBoss.AirBossAirRailState.InitLockOn)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LagsBehind)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LineLies)) { priority = Priority.Last });
            _aimsLate = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossAirRailState), nameof(AirBoss.AirBossAirRailState.ExecuteSkill)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(AimsLate)));
            NoteBack(false);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), nameof(WindArcherChargedArrow.FixedUpdate)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(FliesBack)));
            NoteLone(null);
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(WindArcherChargedArrow), nameof(WindArcherChargedArrow.Release)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LoneLetGo)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), nameof(WindArcherChargedArrow.FixedUpdate)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LoneMeets)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), nameof(WindArcherChargedArrow.OnTargetHit)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LoneBursts)));
            StormOver();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), nameof(WindArcherChargedArrow.ResetProjectile)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NoteWay)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosPillar), nameof(ChaosPillar.FixedUpdate)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PillarStrikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosCircle), nameof(ChaosCircle.FixedUpdate)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(CircleStrikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBeam), nameof(ChaosBeam.FixedUpdate)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BeamStrikes)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BeamTouchesNobody)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossSuperEraserState), nameof(FinalBoss.FinalBossSuperEraserState.CreateChaosEraser)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(EraserMade)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossSuperSpearState), nameof(FinalBoss.FinalBossSuperSpearState.CreateChaosSword)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SwordThrown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosSwordProjectile), nameof(ChaosSwordProjectile.OnTargetHit)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(WhetherItHadTaken)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SwordStuck)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosEraser), nameof(ChaosEraser.FixedUpdate)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(EraserFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosEraser), nameof(ChaosEraser.OnTargetHit)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(WhetherItHadTaken)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(EraserTook)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), nameof(ChaosBall.Update)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BallGoes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), nameof(ChaosBall.OnTargetHit)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BallTouches)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), nameof(ChaosBall.OnTargetHit)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(RingTurned)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.HandleCollision)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(WhetherItEnds)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HunterTook)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), nameof(ChaosBall.Update)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HunterStands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), nameof(ChaosBall.InitHoming)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SentOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossIceDashState), nameof(IceBoss.IceBossIceDashState.ExecuteSkill)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(IceGoesOn)) { priority = Priority.Last });
            _slidAt = 0f;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossDragonLineState), nameof(FireBoss.FireBossDragonLineState.ExecuteSkill)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(DashesApart)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossTwisterSlideState), nameof(AirBoss.AirBossTwisterSlideState.OnEnter)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BeginsElsewhere)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HasBegun)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossDragonLineState), nameof(FireBoss.FireBossDragonLineState.PlayAnim)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SlidesTheOtherWay)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LinePicture)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossDragonLineState), nameof(FireBoss.FireBossDragonLineState.FixedUpdate)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SlidesOn)));
            // Two steps of one attack: noted once.
            foreach (var makes in BossesAim.Where(one => !one.Sides && !one.Line && !one.Slides && !one.Late && !one.Ends && !one.Begins && !one.Bursts)
                         .GroupBy(one => new { Method = AccessTools.DeclaredMethod(one.State, one.Make), Notes =
                             one.State == typeof(IceBoss.IceBossIceLanceState) ? nameof(Points) : one.Places ? nameof(Falls) : nameof(Flies) }))
                F4Patches.Harmony.Patch(makes.Key.Method, postfix: new HarmonyMethod(typeof(AttackMeetsProof), makes.Key.Notes));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockBurstOrb), nameof(ShockBurstOrb.Burst)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbBursts)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss.LightningBossTeleStrikeState), nameof(LightningBoss.LightningBossTeleStrikeState.CreateBurstOrb)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbIsThrown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningGirl), nameof(LightningGirl.HandleAttacks)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PartnerComesOnce)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockBurstOrb), nameof(ShockBurstOrb.ThrowUpdate)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbIsStruckEarly)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AimsAnew), "IsToWait"), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(IsDue)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudioWithDistance)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SoundPlayed)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), nameof(WindArcherChargedArrow.CreateSpinEffect)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Swirls)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VortexTrap), nameof(VortexTrap.CreateVacuumShot)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(TrapGoesOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VortexTrap), nameof(VortexTrap.OnTargetHit)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(TrapMeets)),
                finalizer: new HarmonyMethod(typeof(AttackMeetsProof), nameof(TrapHasMet)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Archer.ArcherAttackSkillState), nameof(Archer.ArcherAttackSkillState.ReleaseProjectile)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BoltFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PropSync), "EndsAt"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BoltWordComes)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BoltWord)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockSpear), nameof(ShockSpear.HandleEntityCollision)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SpearStrikes)));
            _standsAside = false;
            ExpectBolt();
            _gale = _notesWay = _notesShot = false;
            _ball = null;
            WatchVolleys();
            foreach (var one in ShootsAt)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(one.State, one.Shoots), postfix: new HarmonyMethod(typeof(AttackMeetsProof), one.Turret ? nameof(BallFlies) : nameof(BowShoots)));
            _extraBall = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyTurret.TurretAttackState), nameof(EnemyTurret.TurretAttackState.Update)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(TurretWaits)));
            NoteShurikens(false);
            _countsSparks = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitSparkEmitter), nameof(HitSparkEmitter.EmitSingle)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SparkShown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterBarrage), nameof(WaterBarrage.Release)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbsRingIsAside)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbLetGo)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterBarrage), nameof(WaterBarrage.FixedUpdate)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.SkillState), nameof(Enemy.SkillState.UpdateTargetVector)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(AimsAt)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.AttackState), nameof(Enemy.AttackState.OnEnter)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SwingBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.FaceTarget)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SwingsOpposite)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Chaos.AnimatorExtensions.AnimationExtension), nameof(Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PictureIsPut)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrostLancer.FrostLancerIceLanceState), nameof(FrostLancer.FrostLancerIceLanceState.CreateIceLance)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LanceMade)));
            foreach (var state in SlashAims.States)
            {
                bool plant = state == typeof(PoisonPlant.PoisonPlantAttackState);
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, nameof(PoisonPlant.PoisonPlantAttackState.OnEnter)), prefix: plant ? null : new HarmonyMethod(typeof(AttackMeetsProof), nameof(SlashSeesOpposite)),
                    postfix: new HarmonyMethod(typeof(AttackMeetsProof), plant ? nameof(PlantAims) : nameof(SlashTurned)),
                    finalizer: plant ? null : new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownAgain)));
            }
            foreach (var state in new[] { typeof(OrbShootFamiliar.OrbShootAttackState), typeof(OrbChargeFamiliar.OrbChargeAttackState) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, nameof(OrbChargeFamiliar.OrbChargeAttackState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NotedOpposite)),
                    postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OrbAims)));
            // It strafes by the body of the wizard, not by the place noted with it.
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SuperArcher.SuperArcherStrafeState), nameof(SuperArcher.SuperArcherStrafeState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SlashSeesOpposite)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(StrafeBegins)), finalizer: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownAgain)));
            _own.Clear();
            NoteLeaps();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthArcher.EarthArcherVineWaveState), nameof(EarthArcher.EarthArcherVineWaveState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(VinesSeeOpposite)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OtherTargets), "Same"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OwnAim)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SlashAims), "HostsWay"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OwnSlash)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SlashAims), "WayOfMinion"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OwnOfMinion)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SuperArcherStrafe), "SameWay"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OwnStrafe)));
            foreach (var one in MinionsAim)
            {
                bool strikes = one.Way == nameof(BoltStrikes);
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(one.State, nameof(FireMinion.FireMinionAttackState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), strikes ? nameof(BoltSeesFar) : nameof(SlashSeesOpposite)),
                    postfix: strikes ? null : new HarmonyMethod(typeof(AttackMeetsProof), one.Way) { priority = Priority.Last }, finalizer: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownAgain)));
                if (strikes) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(one.State, nameof(LightningMinion.LightningMinionAttackState.FireLightningStream)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), one.Way));
            }
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(LaserCharge, nameof(Laser.ChargeState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BeamCharges)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Cyclops.CyclopsAttackState), nameof(Cyclops.CyclopsAttackState.OnEnter)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(SlashSeesOpposite)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BeamAims)) { priority = Priority.Last }, finalizer: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownAgain)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IonSpike), nameof(IonSpike.GetEndPointVector)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(BeamIsMeasured)));
            WatchTheHand();
            EnemyStateSync.AimsOnlyAtOnce = false;
            EnemyStateSync.AimsLateSec = 0f;
            _falls = null;
            _hearsLate = _hearsAfterFirst = _copyAttacks = _minionLate = _isDeaf = false;
            EnemyStateSync.DeathLate = 0f;
            _passedOver = _dots = _naps = 0;
            _dotClock = _napClock = null;
            _bladesLate = false;
            _napped = null;
            if (!test.IsHostRole) Pump.Add(998, "attack-meets stands still", StandStill);
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), "AttackComesFirst"),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(OnTheDot)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(WindupIsOver)));
            _madeIn = null;
            _hearsAfter = 0;
            _landsLate = -1f;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), nameof(EnemyStateSync.HostTick)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(MaySend)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), nameof(Attack.OnTriggerEnter2D)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(MayTouchByItself)));
            ShowElsewhere();
            _hunted = null;
            _wavePlaces = null;
            foreach (var one in Cases)
                if (!one.OnlyHost && !one.HostsOwn && !one.Thing && one.State != Vortex) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(one.State, one.Handler),
                    prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Reacts)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(Vortex, nameof(AirBoss.AirBossVortexState.OnHit)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Tornado)));
            _late = _behind = _loses = _slow = _saysHeld = _quickBeam = _slowsWithDeath = false;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.HandleWallCollision)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ComesToWall)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Rogue.RogueAttackState), nameof(Rogue.RogueAttackState.OnEnter)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NoteStroke)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthMage.EarthMageThrowBoulderState), nameof(EarthMage.EarthMageThrowBoulderState.OnEnter)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NoteLift)));
            if (test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), nameof(EnemyStateSync.ClientTick)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(MayHear)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), nameof(EnemyStateSync.ClientKill)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(DeathSlows)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BlobRoller.BlobRollState), nameof(BlobRoller.BlobRollState.OnEnter)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(RollWindsUp)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(VortexSync), "Hear"), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HearsOfTheVortex)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(Vortex, nameof(AirBoss.AirBossVortexState.OnEnter)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(VortexWindsUp)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AttackTouchSync), "ShowOne"),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(MayShow)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueLightningMoveState), nameof(ThunderRogue.ThunderRogueLightningMoveState.OnEnter)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(WindsUp)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), nameof(ThunderRogue.ThunderRogueTeleStrikeState.OnMoveStart)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderRogue.ThunderRogueTeleStrikeState), nameof(ThunderRogue.ThunderRogueTeleStrikeState.OnMoveEnd)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(StruckOn)));
        }

        private const string PartsArm = "blob-parts", PartsSay = "blob-parts-say", PartsCase = "blob-parts";
        private const int PartsOfOne = 15;
        private const float SamePart = 0.05f;
        private static Dictionary<int, Vector3>? _throws; // by id: where a part begins on this screen, and how high it is thrown

        // On Bind: AssignNetId is so short that Mono may put it into its callers.
        private static void PartBegins(Entity entity, int id)
        {
            if (_throws != null && entity is Blob enemy && enemy.GetComponent<ThrownItem>() is ThrownItem thrown && thrown != null)
                _throws[id] = new Vector3(enemy.transform.position.x, enemy.transform.position.y, thrown.throwHeight);
        }

        private static string Text(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        private static string Exact(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        private static float Number(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        private IEnumerator BlobParts()
        {
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            foreach (var left in LivingEnemies().ToList()) Blow(left); // what those split into
            yield return Wait(ShownSec);
            Order(PartsArm);
            bool ready = false;
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            if (!ready) { Tell(PartsCase, false, $"the guest is not ready {_fault}"); yield break; }
            var whole = Enemy.Spawn("SuperBlob", (Vector3)(_home + Beside * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(whole);
            yield return Wait(AwakeSec);
            yield return Until(5f, () => EnemyStateSync.HasId(whole) && whole.fsm != null && whole.fsm.currentState != null);
            _throws = new Dictionary<int, Vector3>();
            Blow(whole);
            yield return Until(5f, () => _throws.Count >= PartsOfOne);
            var here = _throws;
            _throws = null;
            yield return Wait(ShownSec);
            Order(PartsSay);
            yield return Until(LimitSec, () => GuestSays() != "");
            var there = GuestSays().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 4)
                .ToDictionary(p => int.Parse(p[0]), p => new Vector3(Number(p[1]), Number(p[2]), Number(p[3])));
            var apart = here.Where(p => there.ContainsKey(p.Key)).Select(p => Vector3.Distance(p.Value, there[p.Key])).OrderByDescending(far => far).ToList();
            Tell(PartsCase, here.Count >= PartsOfOne && apart.Count == here.Count && apart[0] <= SamePart && _fault == "",
                $"{here.Count} parts on the host, {there.Count} on the guest, at most {(apart.Count > 0 ? Text(apart[0]) : "?")} apart as they begin {_fault}");
        }

        private const string LeaveArm = "leave", LeaveSay = "leave-say", DrumCase = "LightningBoss-drum-dash", NobodyCase = "LightningBoss-drum-nobody", NoDashCase = "FinalBoss-no-dash", DashState = "Dash";
        private const float DrumSec = 15f, AwayUnits = 4f, NearEnough = 999f;
        private static readonly Type Drum = typeof(LightningBoss.LightningBossThunderDrumState), LastDash = typeof(FinalBoss.FinalBossDashState);
        private static int _strikes, _early, _left; // of an attack on this screen; before the dash to its place; how often it left at once
        private static int _atNobody;    // strikes while nobody stood on this screen
        private static bool _dashes;
        private static int _landed;      // statues that broke as he went on from a dash
        private static bool _landsByWord; // guest: his dash ends with the host's word only

        private static bool EndsDash(bool ___moveDone) => !_landsByWord || !___moveDone;

        private static void StatueBroke()
        {
            var boss = SceneThings.One<LightningBoss>();
            if (boss != null && boss.fsm != null && boss.fsm.currentState is LightningBoss.LightningBossDashState) _landed++;
        }

        private static void Drums(IState __instance)
        {
            _strikes++;
            if (EnemyTarget.NobodyStands()) _atNobody++;
            if (!((LightningBoss.LightningBossThunderDrumState)__instance).dashToPosCompleted) _early++;
        }

        private static void DrumBegins(IState __instance)
        {
            if (!((LightningBoss.LightningBossThunderDrumState)__instance).dashToPosCompleted) _left++;
        }

        private static void Dashes() => _dashes = true;

        // After Dashes, which is called within.
        private static void DashBegins()
        {
            if (_dashes) _early++;
            else _left++;
            _dashes = false;
        }

        private static string Leaves() => $"{_strikes} {_early} {_left} {_landed} {_atNobody}";

        private IEnumerator TryLeave(string name, string room, Func<Boss, IEnumerator> attack, Func<int[], int[], bool> right)
        {
            yield return MeetBoss(name, room);
            if (_boss == null) yield break;
            bool ready = false;
            Order(LeaveArm);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _strikes = _early = _left = _landed = _atNobody = 0;
            if (ready) yield return attack(_boss);
            yield return Wait(ShownSec);
            string here = Leaves();
            Order(LeaveSay);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            Tell(name, ready && there != "" && _fault == "" && right(Numbers(here), Numbers(there)),
                $"strikes, those before the dash (last boss: dashes), left at once, statues broken after a dash, strikes with nobody standing: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
        }

        private struct BossAim
        {
            public string Name, Room, Make; // Make: the method that makes a part of the attack
            public Type State;
            public int Parts;   // so many are compared
            public bool Places; // it is told where to go, not which way
            public bool Sides;  // not that, but to which side his pictures look
            public bool Moves;  // he moves as he looks, so the way from his body differs a little
            public bool Line;   // not that, but where the line begins that shows his aim
            public bool Late;   // the host's aims later than its copy is ready
            public bool Ends;   // not that, but where the ice behind which he dashes will end
            public bool Slides; // not that, but how he looks at the end of his dash, as he begins to slide, and a moment later
            public bool Mirrored; // with Slides: the guest's copy turns to the other side to slide
            public bool Ahead;  // with Slides: the guest's copy begins to dash later and slides sooner than the host's
            public bool Runs;   // with Places: where he makes it as he stops running. The guest's copy is behind then
            public bool Pushed; // host: something pushes him on in the very moment in which he begins
            public bool WordLate; // the host's word for each aim but the first is held back on the guest, as when it was lost on the way
            public bool NoWord;   // with WordLate: it never comes, and what is compared is how long the guest's copy waits for it before each part
            public bool Bursts; // not that, but where the orbs of the lightning boss go off as his partner comes
            public bool InFlight; // with Bursts: two of three orbs are struck while they still fly, one on the host and one on the guest
            public bool Ultimate; // the great form of the attack: only that one aims again and again
            public bool Begins; // not that, but how he begins: the guest's copy stands on the other side of the middle then
        }

        private static readonly BossAim[] BossesAim =
        {
            new BossAim { Name = "AirBoss-arrows-aim", Room = "AirBossLevel", State = typeof(AirBoss.AirBossWindArrowBallState), Make = nameof(AirBoss.AirBossWindArrowBallState.CreateWindArrowBall), Parts = 3 },
            new BossAim { Name = "AirBoss-gale-aim", Room = "AirBossLevel", State = typeof(AirBoss.AirBossGaleBlastState), Make = nameof(AirBoss.AirBossGaleBlastState.CreateGaleBlast), Parts = 1 },
            new BossAim { Name = "AirBoss-gale-place", Room = "AirBossLevel", State = typeof(AirBoss.AirBossGaleBlastState), Make = nameof(AirBoss.AirBossGaleBlastState.CreateGaleBlast), Parts = 1, Places = true, Runs = true },
            new BossAim { Name = "AirBoss-rail-aim", Room = "AirBossLevel", State = typeof(AirBoss.AirBossAirRailState), Make = nameof(AirBoss.AirBossAirRailState.ShootRailArrow), Parts = 1 },
            new BossAim { Name = "AirBoss-rail-early", Room = "AirBossLevel", State = typeof(AirBoss.AirBossAirRailState), Make = nameof(AirBoss.AirBossAirRailState.ShootRailArrow), Parts = 1, Late = true },
            new BossAim { Name = "AirBoss-twister-aim", Room = "AirBossLevel", State = typeof(AirBoss.AirBossTwisterSlideState), Make = nameof(AirBoss.AirBossTwisterSlideState.CreateTwister), Parts = 1, Moves = true },
            new BossAim { Name = "AirBoss-twister-begins", Room = "AirBossLevel", State = typeof(AirBoss.AirBossTwisterSlideState), Make = nameof(AirBoss.AirBossTwisterSlideState.CreateTwister), Parts = 2, Places = true, Begins = true },
            new BossAim { Name = "AirBoss-twister-word-late", Room = "AirBossLevel", State = typeof(AirBoss.AirBossTwisterSlideState), Make = nameof(AirBoss.AirBossTwisterSlideState.CreateTwister), Parts = 3, Moves = true, WordLate = true },
            new BossAim { Name = "EarthBoss-bombs-aim", Room = "EarthBossLevel", State = typeof(EarthBoss.EarthBossPoisonBombState), Make = nameof(EarthBoss.EarthBossPoisonBombState.ThrowBomb), Parts = 1, Places = true },
            // Moves: the rows beside the first go by how far he is from the wizard too.
            new BossAim { Name = "EarthBoss-pillars-word-late", Room = "EarthBossLevel", State = typeof(EarthBoss.EarthBossEarthPillarState), Make = nameof(EarthBoss.EarthBossEarthPillarState.CreatePillarWave), Parts = 4, Moves = true, WordLate = true },
            new BossAim { Name = "FireBoss-heel-aim", Room = "FireBossLevel", State = typeof(FireBoss.FireBossHeelDropState), Make = nameof(FireBoss.FireBossHeelDropState.CreateCombustionWave), Parts = 3 },
            new BossAim { Name = "FireBoss-barrage-pushed", Room = "FireBossLevel", State = typeof(FireBoss.FireBossFireBarrageState), Make = nameof(FireBoss.FireBossFireBarrageState.CreateFireball), Parts = 1, Places = true, Pushed = true },
            new BossAim { Name = "IceBoss-lances-aim", Room = "IceBossLevel", State = typeof(IceBoss.IceBossIceLanceState), Make = nameof(IceBoss.IceBossIceLanceState.RetargetLances), Parts = 1, Places = true },
            new BossAim { Name = "IceBoss-dash-ends", Room = "IceBossLevel", State = typeof(IceBoss.IceBossIceDashState), Make = "", Parts = 1, Places = true, Ends = true },
            new BossAim { Name = "FinalBoss-beam-pushed", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosBeamState), Make = nameof(FinalBoss.FinalBossChaosBeamState.CreateChaosBeamOrb), Parts = 1, Places = true, Pushed = true },
            new BossAim { Name = "FinalBoss-balls-word-late", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosBallState), Make = nameof(FinalBoss.FinalBossChaosBallState.CreateAllChaos), Parts = 3, Places = true, WordLate = true, Ultimate = true }, // the plain one throws only once
            // With each boss that AimsAnew lets wait and that has no step above. Places of the coils: their ways, of length 1.
            new BossAim { Name = "FinalBoss-beam-word-late", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosBeamState), Make = nameof(FinalBoss.FinalBossChaosBeamState.CreateChaosBeamOrb), Parts = 3, Places = true, WordLate = true },
            new BossAim { Name = "FinalBoss-coils-word-late", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosGrabState), Make = nameof(FinalBoss.FinalBossChaosGrabState.CreateChaosCoilOrb), Parts = 9, Places = true, WordLate = true, Ultimate = true },
            new BossAim { Name = "FinalBoss-beam-no-word", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossChaosBeamState), Make = nameof(FinalBoss.FinalBossChaosBeamState.CreateChaosBeamOrb), Parts = 3, Places = true, WordLate = true, NoWord = true },
            // Moves: the way is from his drum on each screen to the host's place.
            new BossAim { Name = "LightningBoss-drum-word-late", Room = "LightningBossLevel", State = typeof(LightningBoss.LightningBossThunderDrumState), Make = nameof(LightningBoss.LightningBossThunderDrumState.CreateThunderWave), Parts = 4, Moves = true, WordLate = true },
            new BossAim { Name = "LightningBoss-orbs-word-late", Room = "LightningBossLevel", State = typeof(LightningBoss.LightningBossTeleStrikeState), Make = nameof(LightningBoss.LightningBossTeleStrikeState.CreateBurstOrb), Parts = 5, Places = true, WordLate = true },
            new BossAim { Name = "LightningBoss-strike-word-late", Room = "LightningBossLevel", State = typeof(LightningBoss.LightningBossTeleStrikeState), Make = "", Parts = 5, Places = true, WordLate = true, Bursts = true },
            new BossAim { Name = "LightningBoss-strike-in-flight", Room = "LightningBossLevel", State = typeof(LightningBoss.LightningBossTeleStrikeState), Make = "", Parts = 6, Places = true, Bursts = true, InFlight = true },
            new BossAim { Name = "AirBoss-rail-sides", Room = "AirBossLevel", State = typeof(AirBoss.AirBossAirRailState), Make = "", Parts = 4, Sides = true },
            new BossAim { Name = "AirBoss-rail-line", Room = "AirBossLevel", State = typeof(AirBoss.AirBossAirRailState), Make = "", Parts = 1, Places = true, Line = true },
            new BossAim { Name = "FireBoss-line-slides", Room = "FireBossLevel", State = typeof(FireBoss.FireBossDragonLineState), Make = "", Parts = 3, Slides = true },
            new BossAim { Name = "FireBoss-line-slides-first", Room = "FireBossLevel", State = typeof(FireBoss.FireBossDragonLineState), Make = "", Parts = 3, Slides = true, Ahead = true },
            new BossAim { Name = "FireBoss-line-slides-mirrored", Room = "FireBossLevel", State = typeof(FireBoss.FireBossDragonLineState), Make = "", Parts = 3, Slides = true, Mirrored = true },
            new BossAim { Name = "FinalBoss-line-slides", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossFireBossState), Make = "", Parts = 3, Slides = true, Mirrored = true },
            new BossAim { Name = "FinalBoss-stones-aim", Room = "FinalBossLevel", State = typeof(FinalBoss.FinalBossEarthAttackState), Make = nameof(FinalBoss.FinalBossEarthAttackState.CreateDragonStomp), Parts = 3, Places = true },
        };
        private const string Aims = "aims";
        private const float SameWay = 1f, SameWayMoving = 10f, Elsewhere = 5f, OutOfReach = 5f, SameSpot = 0.1f, SameStop = 0.8f, SameEnd = 1.5f, SameBurst = 1f; // degrees; degrees; then units. SameEnd: the guest's ice may be a step or so behind. SameBurst: an orb can still fly for its last frame, half a unit
        private static readonly List<Vector2> _ways = new List<Vector2>();
        private const float WordLateSec = 0.2f; // the copy is about 0.06 s behind, and waits up to 0.3 s
        private const float WaitsMore = 0.2f; // a busy computer's frame or two: the wait ends with the first one after LateAttack.LongestShortSec
        private static bool _noWord; // how long he waits for a word before each part, not where it goes. The wizards are shown where they stand: his own aim is the host's then
        private static float _dueAt = -1f; // since when the next part could be made; -1: it could not yet
        private static Type? _aims; // whose attack is noted
        private static bool _sides; // only the sides of its pictures
        private static bool _aimsLate; // host: he aims later
        private static float _aimsFrom; // since when he could have
        private static bool _line;  // only where its line begins
        private static bool _begins; // only how it begins
        private static bool _ahead; // the guest's copy slides before the host's
        private static bool _bursts; // only where its orbs go off
        private static bool _places; // where a part is made, not which way it goes
        private static Vector3 _wasAt;

        // After EnemyPictures. The picture to the left is the one to the right, mirrored.
        private static void PictureIsPut(Animator __0, string __1, float __3)
        {
            if (!_sides || _aims == null || __3 != 0f || !PictureSides.Split(__1, out int side, out _)) return;
            var boss = __0.GetComponentInParent<AirBoss>();
            if (boss == null || boss.fsm.currentState == null || boss.fsm.currentState.GetType() != _aims) return;
            _ways.Add(SideWay(side == PictureSides.Right && boss.facingDirection == FacingDirection.Left ? FacingDirection.Left : (FacingDirection)side));
        }

        private static void Flies(IState __instance, Vector2 __1) { if (!_sides && !_line && !_begins && !_places && __instance.GetType() == _aims) NotePart(__1); }
        private static void Falls(IState __instance, Vector2 __0) { if (_places && !_bursts && __instance.GetType() == _aims) NotePart(__0); }
        // After ThrowLanding, which may let it wait or put it where the host's went off.
        private static void OrbBursts(ShockBurstOrb __instance, bool ___destroyQueued, bool __runOriginal)
        {
            if (__runOriginal && _bursts && _aims != null && !___destroyQueued) NotePart(__instance.transform.position);
        }

        private const float StruckAt = 0.7f; // of its flight
        private static bool _inFlight;
        private static int _orbsThrown;
        private const float FlownSec = 0.04f; // an orb from the store still says how far its last flight had come: it was struck in the boss's hand (2026-12-30_19-00-21, 46.3 s)
        private static ShockBurstOrb? _struckEarly; // the one that is to be struck on this screen
        private static ShockBurstOrb? _wasStruck;   // the partner is to come for it once, not twice
        private static float _fliesSince = -1f;
        private static void OrbIsThrown(ShockBurstOrb ___currentBO)
        {
            if (_inFlight && _orbsThrown++ % 3 == (NetManager.IsHost ? 1 : 2))
            {
                _struckEarly = ___currentBO;
                _fliesSince = -1f;
            }
            if (ReferenceEquals(_wasStruck, ___currentBO)) _wasStruck = null; // the same one again, from the store
        }

        private static void OrbIsStruckEarly(ShockBurstOrb __instance, ThrownItem ___throwScript, bool ___delayCompleted)
        {
            if (!_inFlight || !ReferenceEquals(_struckEarly, __instance) || !___delayCompleted) return;
            if (_fliesSince < 0f) _fliesSince = Time.time;
            if (Time.time - _fliesSince < FlownSec || !___throwScript.throwInitiated || ___throwScript.throwComplete || AxeLanding.Share(___throwScript) < StruckAt) return;
            _struckEarly = null;
            _wasStruck = __instance;
            __instance.Burst();
        }

        // That was her strike, only sooner.
        private static void PartnerComesOnce(ref ShockBurstOrb? ___currentBO)
        {
            if (_inFlight && _wasStruck != null && ReferenceEquals(___currentBO, _wasStruck)) ___currentBO = null;
        }

        private static void StrikeInFlight(bool on)
        {
            _inFlight = on;
            _orbsThrown = 0;
            _struckEarly = _wasStruck = null;
        }

        private static void NotePart(Vector2 at)
        {
            if (_noWord && _dueAt < 0f) return; // one more of the same beat
            _ways.Add(_noWord ? new Vector2(Time.unscaledTime - _dueAt, 0f) : at);
            _dueAt = -1f;
        }

        // After AimsAnew.IsToWait, which asks in every frame of such an attack.
        private static void IsDue(int __0, Boss.BossSkillState __1)
        {
            if (_dueAt < 0f && __1.GetType() == _aims && ChaosStopwatch.GetRemainingCharges(__0) > 0) _dueAt = Time.unscaledTime;
        }

        // After IceDashEnd. Where it would end without a wall: the last thing noted counts, as the host's word can be a moment late.
        private static void IceGoesOn(IceBoss.IceBossIceDashState __instance, IceWaveBase ___mainIW, bool ___followWave)
        {
            if (___followWave || ___mainIW == null || !___mainIW.IsSpawning || __instance.GetType() != _aims) return;
            Vector2 at = ___mainIW.lastWavePosition, way = ___mainIW.moveVector;
            StraightEnd.EndOf(at.x, at.y, way.x, way.y, ___mainIW.calculatedSpacing, ___mainIW.maxWaveCount - ___mainIW.wavesElapsed, out float x, out float y);
            _ways.Clear();
            _ways.Add(new Vector2(x, y));
        }

        private static void LagsBehind(AirBoss ___parent)
        {
            _wasAt = ___parent.transform.position;
            if (_line && !NetManager.IsHost) ___parent.transform.position += LineLag * Vector3.down;
        }

        private const float AimsLateSec = 0.2f;
        private static bool AimsLate(AirBoss.AirBossAirRailState __instance)
        {
            if (!_aimsLate || !NetManager.IsHost || !BossAimPlaces.IsAboutToAim(__instance))
            {
                _aimsFrom = -1f;
                return true;
            }
            if (_aimsFrom < 0f) _aimsFrom = Time.unscaledTime;
            return Time.unscaledTime - _aimsFrom >= AimsLateSec;
        }
        private static void LineLies(AirBoss ___parent)
        {
            if (!_line) return;
            _ways.Add(___parent.targetLine.transform.position);
            ___parent.transform.position = _wasAt;
        }

        private const float LineLag = 2f;

        private const float PushedOn = 0.6f; // units: that far two wizards pushed the ice boss as he began (2026-12-29_11-49-34, 322.8 s)
        private static readonly Vector2 BeginsFrom = new Vector2(0.3f, 0.3f), BeginsLag = new Vector2(-0.6f, -0.6f); // from the middle; from there
        private static void BeginsElsewhere(Boss ___parent)
        {
            _wasAt = ___parent.transform.position;
            if (_begins && !NetManager.IsHost) ___parent.transform.position += (Vector3)BeginsLag;
        }

        // The wind-up and the size of his circle, and whether he crosses the middle and which way round he goes.
        private static void HasBegun(AirBoss.AirBossTwisterSlideState __instance, Boss ___parent, float ___orbitRadius, bool ___moveAcrossStage, bool ___orbitCC)
        {
            if (!_begins) return;
            ___parent.transform.position = _wasAt;
            _ways.Add(new Vector2(__instance.windupTime, ___orbitRadius));
            _ways.Add(new Vector2(___moveAcrossStage ? 1f : 0f, ___orbitCC ? 1f : 0f));
        }

        private const float SlidSec = 0.06f; // a few frames: the stream has turned the copy by then, if it does
        private static FacingDirection _dashed;
        private static float _slidAt; // 0: he does not slide, or that is noted

        private static bool _mirrored, _turned; // the guest's copy slides to the other side; it has been turned there

        // Before the mod's own patch: as if the game had turned him so.
        [HarmonyPriority(Priority.First)]
        private static void SlidesTheOtherWay(Enemy.SkillState __instance, int __0)
        {
            if (!_mirrored || NetManager.IsHost || __0 != 2 || __instance.GetType() != _aims) return;
            var boss = __instance.parent;
            _turned = true;
            boss.isFacingRight = boss.facingDirection == FacingDirection.Left;
            boss.facingDirection = boss.isFacingRight ? FacingDirection.Right : FacingDirection.Left;
        }

        private static void LinePicture(Enemy.SkillState __instance, int __0)
        {
            if (__instance.GetType() != _aims) return;
            var looks = __instance.parent.facingDirection;
            if (__0 == 1) _dashed = looks;
            if (__0 != 2 || _mirrored && !NetManager.IsHost && !_turned) return; // not turned: with no ways noted the step fails
            _ways.Add(SideWay(_dashed));
            _ways.Add(SideWay(looks));
            _slidAt = Time.time;
        }

        private const float DashLateSec = 0.2f, DashLongerSec = 0.4f; // so the copy slides some 0.1 s before the host's, and hears of it 0.1 to 0.15 s later
        private const float ShowsSoonSec = 0.05f; // a few frames
        private static float _mayDashAt, _toldAt;

        private static bool DashesApart(Enemy.SkillState __instance, bool ___shotStarted)
        {
            if (!_ahead || ___shotStarted || __instance.GetType() != _aims) return true;
            if (NetManager.IsHost)
            {
                __instance.windupTime += DashLongerSec;
                return true;
            }
            if (_mayDashAt == 0f) _mayDashAt = Time.time + DashLateSec;
            return Time.time >= _mayDashAt;
        }

        private static void SlidesOn(Enemy.SkillState __instance)
        {
            if (_slidAt == 0f || __instance.GetType() != _aims) return;
            if (_ahead && !NetManager.IsHost)
            {
                // The way that he slid to is the second one noted. Told of it already: he was not ahead, and with two ways noted the step fails.
                bool told = EnemyStateSync.ToldFacing(__instance.parent) is FacingDirection way && SideWay(way) == _ways[_ways.Count - 1];
                if (told && _toldAt == 0f) _toldAt = Time.time;
                if (_toldAt == _slidAt) _slidAt = 0f;
                if (_toldAt == 0f || _slidAt == 0f || Time.time - _toldAt < ShowsSoonSec) return;
            }
            else if (Time.time - _slidAt < SlidSec) return;
            _slidAt = 0f;
            _ways.Add(SideWay(__instance.parent.facingDirection));
        }

        private static void Points(IState __instance, bool ___delayStarted, Vector3 ___lastTargetPos)
        {
            if (___delayStarted && __instance.GetType() == _aims) _ways.Add(___lastTargetPos);
        }

        // Guest: while an enemy under test looks for the wizards, this screen shows them elsewhere, as if they had run on since the host's looked.
        // To move them on the host proves nothing by itself: that news can come before the guest's looks or after it.
        private static readonly Dictionary<Transform, Vector3> _really = new Dictionary<Transform, Vector3>();
        private static readonly Dictionary<int, Vector2> _newest = new Dictionary<int, Vector2>(); // slot: its place in the stream, while a word is late
        private static int _looking; // such methods call each other

        private static void ShowElsewhere()
        {
            _really.Clear();
            _newest.Clear();
            _looking = 0;
            var back = new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownAgain));
            foreach (var look in new[]
                     {
                         AccessTools.DeclaredMethod(typeof(Boss.BossSkillState), nameof(Boss.BossSkillState.UpdateTargetVector)),
                         AccessTools.DeclaredMethod(typeof(AirBoss.AirBossTwisterSlideState), nameof(AirBoss.AirBossTwisterSlideState.ExecuteSkill)),
                         AccessTools.DeclaredMethod(typeof(EarthBoss.EarthBossPoisonBombState), nameof(EarthBoss.EarthBossPoisonBombState.ExecuteSkill)),
                         AccessTools.DeclaredMethod(typeof(IceBoss.IceBossIceLanceState), nameof(IceBoss.IceBossIceLanceState.RetargetLances)),
                         AccessTools.DeclaredMethod(typeof(SuperArcher.SuperArcherAttackState), nameof(SuperArcher.SuperArcherAttackState.Update)),
                         AccessTools.DeclaredMethod(typeof(SuperArcher.SuperArcherSpreadShotState), nameof(SuperArcher.SuperArcherSpreadShotState.Update))
                     })
                F4Patches.Harmony.Patch(look, prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownOpposite)), finalizer: back);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Boss), nameof(Boss.UpdateTargetInfo)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(PicksOpposite)), finalizer: back);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossGaleBlastState), nameof(AirBoss.AirBossGaleBlastState.FixedUpdate)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ShownFar)), finalizer: back);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy), nameof(Enemy.UpdateTargetInfo)),
                postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(InfoOpposite)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Wave), nameof(Wave.GetHomingVector)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HuntBegins)), finalizer: new HarmonyMethod(typeof(AttackMeetsProof), nameof(Hunted)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.GetClosestTarget)),
                prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LooksForTheNearest)), finalizer: new HarmonyMethod(typeof(AttackMeetsProof), nameof(HasLooked)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Wave), nameof(Wave.ActivateWave)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(NoteWavePlace)));
        }

        // The ice boss's lances turn with the wizard until they flash, and only that last look is meant here. Turned the other way before it, they were a shot that flew
        // 171 degrees another way in the comparison (2026-12-28_16-47-33, 233.2 s).
        private static void ShownOpposite(Enemy.SkillState __instance)
        {
            bool onlyTurns = __instance is IceBoss.IceBossIceLanceState lances && !lances.delayStarted;
            Show(__instance, way => onlyTurns ? way : -way);
        }
        // The lightning boss takes the place out of his pick himself.
        private static void PicksOpposite(Boss __instance)
        {
            if (__instance is LightningBoss && __instance.fsm.currentState is Boss.BossSkillState state) Show(state, way => -way);
            else _looking++;
        }
        private static void ShownFar(Enemy.SkillState __instance) => Show(__instance, way => way + OutOfReach * way.normalized);

        private static int _partsLate; // guest: after so many parts the words come at once again. 0: they are not late

        private static void Show(Enemy.SkillState state, Func<Vector2, Vector2> elsewhere)
        {
            // The step has seen what it judges. A word held back here, and late by itself too, would not be waited for: the copy would throw to where only this step shows the wizards.
            if (_partsLate > 0 && !_noWord && _ways.Count >= _partsLate) EnemyStateSync.AimsLateSec = 0f;
            if (_looking++ > 0 || NetManager.IsHost || _noWord || !_notesShot && state.GetType() != _aims) return;
            if (state is FinalBoss.FinalBossEarthAttackState && state.parent.closestTargetInfo is TargetInfo picked)
            {
                // He aims at the place noted with his pick, wherever the wizard is by now: so he himself stands on its other side here while he looks.
                var boss = state.parent.transform;
                _really[boss] = boss.position;
                Vector2 beyond = 2f * (Vector2)picked.position - (Vector2)boss.position;
                boss.position = new Vector3(beyond.x, beyond.y, boss.position.z);
                return;
            }
            ShowFrom(state.parent.transform.position, elsewhere);
        }

        private static void ShowFrom(Vector2 from, Func<Vector2, Vector2> elsewhere)
        {
            foreach (int slot in new[] { 0, Guest })
            {
                var wizard = Wizard(slot).transform;
                var stands = _really[wizard] = wizard.position;
                Vector2 at = from + elsewhere((Vector2)stands - from);
                wizard.position = new Vector3(at.x, at.y, stands.z);
                if (EnemyStateSync.AimsLateSec == 0f) continue;
                // A pick without the host's word goes by the newest place in the stream, and that is the host's place too: the wizards stand still.
                var newest = _newest[slot] = PlayerStateSync.LastStreamPos[slot];
                PlayerStateSync.LastStreamPos[slot] = from + elsewhere(newest - from);
            }
        }

        private static void ShownAgain()
        {
            if (--_looking > 0) return;
            foreach (var one in _really) one.Key.position = one.Value;
            _really.Clear();
            foreach (var one in _newest) PlayerStateSync.LastStreamPos[one.Key] = one.Value;
            _newest.Clear();
        }

        // The vines of an earth archer ask nobody anew: they go by the info that the copy was given as their state began (EnemyTarget.Refresh, not UpdateTargetInfo). So three trials
        // tested nothing, with the wizards put on the other side too (attack-meets-1 2026-12-30_06-42-36).
        private static void VinesSeeOpposite(Enemy ___parent) => InfoOpposite(___parent, ___parent.closestTargetInfo);

        // Ordinary enemies aim by the places noted with their target.
        private static void InfoOpposite(Enemy __instance, TargetInfo? __result)
        {
            MovedOn(__instance, __result);
            if (NetManager.IsHost || !_notesWay && !_notesShot || __result == null) return;
            __result.position = 2f * __instance.transform.position - __result.position;
            // From body to body and from hurt box to hurt box. An enemy without a reach (HarmlessEnemy) walks right up to the wizard: from 0.05 units away the place of the hurt box, thrown
            // over the body, was still below the enemy's own, and from 28 Dec 22:00 on both screens aimed alike without the repair too (trial of PROOFSOFF1, 2026-12-29_21-32-05).
            var chest = __instance.hurtBoxTransform != null ? __instance.hurtBoxTransform : __instance.transform;
            __result.hurtBoxPosition = 2f * chest.position - __result.hurtBoxPosition;
        }

        // As near to that way as there is floor. Over a pit a wizard falls, or is put back from its edge: the guest's fell for a moment and the host's did not
        // (EarthBoss-bombs-aim, 2026-12-29_04-31-29, 216.1 s; in 12-01-23 both were put over one).
        private static Vector2 OnFloor(Vector2 from, Vector2 way)
        {
            for (int turn = 0; turn < 180; turn = turn > 0 ? -turn : 15 - turn)
            {
                Vector2 at = from + (Vector2)(Quaternion.Euler(0f, 0f, turn) * way);
                if (Physics2D.OverlapCircle(at, 1f, ChaosCollisions.layerPit) == null) return at;
            }
            return from + way;
        }

        private IEnumerator TryAims(int index)
        {
            var one = BossesAim[index];
            yield return MeetBoss(one.Name, one.Room);
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, one.State);
            bool ready = false;
            yield return Until(LimitSec, () => MayBegin(boss, one.State));
            if (one.Pushed) yield return Until(RestSec, () => AtRest(boss));
            if (one.Begins || one.Pushed) KeepStill(boss, true); // until it begins
            Order(LeaveArm, Aims, index.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Until(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _ways.Clear();
            _aims = one.State;
            _sides = one.Sides;
            _line = one.Line;
            _aimsLate = one.Late;
            _begins = one.Begins;
            _places = one.Places;
            _bursts = one.Bursts;
            StrikeInFlight(one.InFlight);
            _noWord = one.NoWord;
            _dueAt = -1f;
            _ahead = one.Ahead;
            if (one.Slides)
            {
                // Below the middle and a little to the left: he dashes down, and looks to the left as he slides.
                foreach (int slot in new[] { 0, Guest }) HostPlaces.Put(Wizard(slot), boss.stageCenter + new Vector2(slot == 0 ? -1f : -1.5f, -Elsewhere));
                yield return Wait(ShownSec);
            }
            if (one.Begins)
            {
                StandAt(boss, boss.stageCenter + BeginsFrom);
                foreach (int slot in new[] { 0, Guest }) HostPlaces.Put(Wizard(slot), boss.stageCenter + new Vector2(slot == 0 ? Elsewhere : Elsewhere + 1f, 0f));
                yield return Wait(ShownSec);
                KeepStill(boss, false);
            }
            if (one.Pushed)
            {
                yield return Wait(ShownSec); // the guest's copy has come to rest too
                KeepStill(boss, false);
            }
            if (one.Ultimate) ((Boss.BossUltimateState)boss.fsm.GetState(state)).queueUltimate = true;
            if (ready && state != "" && boss.UpdateTargetInfo(-1f, false) != null) EnemyKept.Begins(boss, state);
            if (one.Pushed) boss.transform.position += PushedOn * Vector3.up; // as a wizard inside him does in the next step of the physics
            foreach (int slot in one.Slides || one.Begins || one.Pushed ? new int[0] : new[] { 0, Guest })
            {
                Vector2 at = Wizard(slot).transform.position, way = at - (Vector2)boss.transform.position;
                HostPlaces.Put(Wizard(slot), OnFloor(boss.transform.position, -Elsewhere * way.normalized)); // on his other side
            }
            yield return Until(AttackSec, () => _ways.Count >= one.Parts);
            yield return Wait(ShownSec);
            _aims = null;
            _sides = _line = _aimsLate = _begins = _places = _bursts = _ahead = _noWord = false;
            StrikeInFlight(false);
            var here = _ways.ToList();
            Order(LeaveSay, Aims);
            yield return Until(LimitSec, () => GuestSays() != "");
            var there = GuestSays().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 2).Select(p => new Vector2(Number(p[0]), Number(p[1]))).ToList();
            if (one.NoWord)
            {
                float longest = LateAttack.LongestShortSec;
                Tell(one.Name, here.Count >= one.Parts && there.Count >= one.Parts && here.All(w => w.x == 0f) && there.All(w => w.x >= longest && w.x <= longest + WaitsMore) && _fault == "",
                    $"parts on the host / the guest: {here.Count} / {there.Count}, at least {one.Parts} each; the guest's copy waited for a word {string.Join(", ", there.Select(w => Text(w.x)).ToArray())} s, "
                    + $"to be {Text(longest)} to {Text(longest + WaitsMore)}, the host's {string.Join(", ", here.Select(w => Text(w.x)).ToArray())} {_fault}");
                yield break;
            }
            if (one.Slides && here.Count >= one.Parts && here[0] == here[1]) _fault += " he did not turn to slide, so it proves nothing";
            float apart = here.Count >= one.Parts && there.Count >= one.Parts
                ? here.Take(one.Parts).Select((way, i) => one.Places ? Vector2.Distance(way, there[i]) : Vector2.Angle(way, there[i])).Max() : -1f;
            Tell(one.Name, apart >= 0f && apart <= (one.Ends ? SameEnd : one.InFlight ? SameSpot : one.Bursts ? SameBurst : one.Runs ? SameStop : one.Places ? SameSpot : one.Moves ? SameWayMoving : SameWay) && _fault == "",
                $"parts on the host / the guest: {here.Count} / {there.Count}, the first {one.Parts}: their {(one.Places ? "places" : "ways")} at most {(apart < 0f ? "?" : Text(apart))} {(one.Places ? "units" : "degrees")} apart {_fault}");
        }

        private const string BallsCase = "AirBoss-balls-own-arrows", RailCase = "AirBoss-rail-own-arrows", Lone = "lone";
        private const int LoneArrows = 3;
        private const string LoneRight = "2:1/3:0"; // which arrow : at whom
        private static readonly Dictionary<Projectile, int> _lone = new Dictionary<Projectile, int>(); // of this screen's attack: which one, from 1 on, however the mod numbers them
        private static readonly HashSet<int> _loneMet = new HashSet<int>(); // has met whom it is to meet on this screen
        private static readonly SortedDictionary<int, int> _loneAt = new SortedDictionary<int, int>(); // which one burst at which wizard
        private static string? _loneSkill;
        private static int _loneShot;

        private static void NoteLone(string? skill)
        {
            _loneSkill = skill;
            _loneShot = 0;
            _lone.Clear();
            _loneMet.Clear();
            _loneAt.Clear();
        }

        private static void LoneLetGo(WindArcherChargedArrow __instance)
        {
            _lone.Remove(__instance); // the game uses them again
            if (_loneSkill == null || !(__instance.parentEntity is AirBoss) || __instance.attackBox?.atkInfo?.skillID != _loneSkill) return;
            _lone[__instance] = ++_loneShot;
        }

        // In its first step: only then its handler is there on every screen, and all are still beside him.
        private static void LoneMeets(WindArcherChargedArrow __instance)
        {
            if (_loneSkill == null || !_lone.TryGetValue(__instance, out int which) || !_loneMet.Add(which)) return;
            int slot = NetManager.IsHost ? which == 2 ? Guest : which == 3 ? 0 : -1 : which == 1 ? 0 : -1;
            if (slot < 0) return;
            var wizard = Wizard(slot);
            __instance.attackBox.AnnounceCollisionEvent(wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard);
        }

        private static void LoneBursts(WindArcherChargedArrow __instance, Entity __0)
        {
            if (_loneSkill != null && __0 is Player wizard && _lone.TryGetValue(__instance, out int which) && !_loneAt.ContainsKey(which)) _loneAt[which] = wizard.playerID;
        }

        private static string LoneNow() => _loneShot + " " + (_loneAt.Count == 0 ? "none" : string.Join("/", _loneAt.Select(b => b.Key + ":" + b.Value).ToArray()));

        private IEnumerator TryLone(string name, Type attack, bool ultimate)
        {
            yield return MeetBoss(name, "AirBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, attack);
            bool ready = false, free = false;
            yield return Until(AttackSec, () => MayBegin(boss, attack));
            KeepStill(boss, true); // until it begins
            StandAt(boss, boss.stageCenter);
            string? skill = state == "" ? null : (boss.fsm.GetState(state) as Enemy.SkillState)?.skillID;
            Order(LeaveArm, Lone, skill ?? "");
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            NoteLone(skill);
            _quiet = true;
            HostPlaces.Put(Wizard(0), (Vector2)boss.transform.position + 2f * GaleWay);
            HostPlaces.Put(Wizard(Guest), (Vector2)boss.transform.position + 2.7f * GaleWay);
            free = MayBegin(boss, attack);
            KeepStill(boss, false);
            if (ready && free && skill != null && boss.UpdateTargetInfo(-1f, false) != null)
            {
                if (ultimate) ((Boss.BossUltimateState)boss.fsm.GetState(state)).queueUltimate = true; // a volley, not one arrow
                boss.fsm.ChangeState(state, true);
            }
            yield return Until(AttackSec, () => _loneMet.Count >= LoneArrows);
            yield return Wait(ShownSec); // an arrow flies for a second at most
            string here = LoneNow();
            _quiet = false;
            NoteLone(null);
            Order(LeaveSay, Lone);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            // How many the volley has does not matter: the guest is a little behind, and may be asked before its last ones.
            Tell(name, here.EndsWith(" " + LoneRight, StringComparison.Ordinal) && there.EndsWith(" " + LoneRight, StringComparison.Ordinal) && _fault == "",
                $"arrows, and which burst at which wizard: on the host {here}, on the guest {(there == "" ? "not told" : there)}, must be {LoneRight} {_fault}");
        }

        private const string GaleCase = "AirBoss-gale-ends", GaleWalls = "AirBoss-gale-walls", Gale = "gale";
        private const int GaleArrows = 3, EndedAfter = 2;
        private static readonly Vector2 GaleWay = new Vector2(1f, -1f);
        private static readonly int[] _swirls = new int[GaleArrows + 1]; // by the number of the arrow: how often it has struck on this screen
        private static readonly HashSet<int> _galeTouched = new HashSet<int>(); // host
        private static bool _gale;
        private static readonly SortedDictionary<int, bool> _atWalls = new SortedDictionary<int, bool>(); // arrows of the fan that flew into a wall on this screen

        private static void ComesToWall(Projectile __instance)
        {
            int number = _gale ? ArrowEnds.NumberOf(__instance) : 0;
            if (number > GaleArrows) _atWalls[number] = true; // the others have touched somebody
        }

        private static string WallsNow() => _atWalls.Count == 0 ? "none" : string.Join("/", _atWalls.Keys.Select(n => n.ToString()).ToArray());

        private static void Swirls(WindArcherChargedArrow __instance)
        {
            int number = _gale ? ArrowEnds.NumberOf(__instance) : 0;
            if (number < 1 || number > GaleArrows) return;
            if (++_swirls[number] != EndedAfter) return;
            if (number == (NetManager.IsHost ? 1 : 2)) Loses(__instance);
            else if (number == GaleArrows && !NetManager.IsHost)
            {
                Diagnostics.SyncRecorder.StepApart("the last arrow of the gale is taken by a blade");
                __instance.ForceProjectileToReturn(); // as a blade does (NegateProjectiles)
            }
        }

        // As the game does it when a stronger shot meets this one. The third arrow stands for that shot.
        private static void Loses(WindArcherChargedArrow arrow)
        {
            var other = SceneThings.All<WindArcherChargedArrow>().FirstOrDefault(one => ArrowEnds.NumberOf(one) == GaleArrows);
            if (other == null) return;
            bool wins = other.alwaysWinCollision;
            other.alwaysWinCollision = true;
            try { arrow.OnProjectileCollision(other.GetComponentInChildren<Collider2D>(true), other, true); }
            finally { other.alwaysWinCollision = wins; }
        }

        private static readonly string[][] AimedAt =
        {
            new[] { "SkeletonMage", "NeutralMageAttack" }, new[] { "FrostLancer", "FrostLancerIceLance" }, new[] { "Knight", "Attack" },
            new[] { "Rogue", "Attack" }, new[] { "Lancer", "Attack" }, new[] { "SuperLancer", "SuperLancerHundredLance" }, new[] { "PoisonPlant", "Attack" },
            new[] { "OrbShootFamiliar", "Attack" }, new[] { "OrbChargeFamiliar", "Attack" }, new[] { "SuperArcher", "SuperArcherStrafeShot" },
            new[] { "Cyclops", "Laser" },
            // The third: it draws its bow first and changes its mind.
            new[] { "EarthArcher", "EarthArcherVineWave", "Attack" }, new[] { "SuperArcher", "SuperArcherStrafeShot", "Attack" }
        };
        private static string NameOf(string[] aim) => aim[0] + (aim.Length > 2 ? "-mid-draw" : "") + AimCase;
        private const string AimCase = "-aim", OneAim = "one-aim";
        private const float PlantSees = 10f;
        private static bool _notesWay;
        private static readonly List<Vector2> _own = new List<Vector2>(); // guest: the ways that its copy would have taken without the host's word

        // Before the repairs. If its own way is the host's already, the step passes with and without them.
        private static void NoteOwn(Vector2 way)
        {
            if (_notesWay && !NetManager.IsHost && way != Vector2.zero) _own.Add(way.normalized);
        }

        private static void OwnAim(Enemy enemy, ref Vector2 way)
        {
            // ThunderMage-decoy-aim: the host names the place of the decoy too (EnemyTarget.Name). If that word was there first, the guest's copy went for the decoy by itself, and the step
            // showed nothing (attack-meets-3 2026-12-31_15-15-42, at 120 pictures a second). It is to see a wizard on its other side in any case.
            if (_notesWay && !NetManager.IsHost && enemy is ThunderMage) way = Vector2.up;
            if (!(enemy is Summoner) && !(enemy is SuperArcher)) NoteOwn(way); // the one only calls the minion, and the other goes by its strafe
        }

        private static void OwnSlash(Vector3 way) => NoteOwn(way);

        private static void OwnOfMinion(Vector2 way, BasicMinion minion)
        {
            if (_ways.Count == 0 && minion.isEnemy) NoteOwn(way);
        }

        private static void OwnStrafe(ref Vector2 __2) => NoteOwn(__2);

        private string GuestAims() => GuestSays().Split(';')[0];

        /// <summary>"" = the guest's copy by itself would have gone the other way each time; else why nothing was tested.</summary>
        private string AimedAlike()
        {
            var said = GuestSays().Split(';');
            var own = said.Length < 2 ? new List<Vector2>() : said[1].Split('/').Select(p => p.Split(':')).Where(p => p.Length == 2).Select(p => new Vector2(Number(p[0]), Number(p[1]))).ToList();
            if (_ways.Count == 0) return "";
            if (own.Count == 0) return "nothing was tested, the guest's copy worked out no way of its own; ";
            // The last: a Frost Lancer, a Cyclops and a Super Lancer first work out the way that every attack has, and then one of their own for the lance or the beam. The first was the
            // host's, as it goes by the body, and the attack does not use it (attack-meets-1 2026-12-29_23-23-29).
            float apart = Vector2.Angle(_ways[0], own[own.Count - 1]);
            return apart >= OtherWay ? "" : $"nothing was tested, the guest's copy by itself went only {Text(apart)} degrees another way; ";
        }
        private const float OtherWay = 60f;

        // After OtherTargets.
        private static void AimsAt(Enemy.SkillState __instance)
        {
            // A summoner aims too as it calls: its way stood for that of its minion, which was never noted then (trial of PROOFSOFF1).
            if (_notesWay && !ArcherVolley.Counts(__instance) && !(__instance.parent is Boss) && !(__instance.parent is Summoner) && !(__instance is FrostLancer.FrostLancerIceLanceState || __instance is SuperLancer.SuperLancerHundredLanceState || __instance is SuperArcher.SuperArcherStrafeState) && !(__instance is Enemy.DashState)) _ways.Add(__instance.targetVector);
        }

        // The mod gives a copy its target right before the swing, past InfoOpposite.
        private static void SwingsOpposite(Entity __instance, ref Vector3 __0)
        {
            if (!NetManager.IsHost && (_notesWay && __instance is Knight || _sides && _aims != null && __instance is AirBoss)) __0 = 2f * __instance.transform.position - __0;
            if (_notesWay && __instance is Knight knight && _ways.Count == 0 && knight.fsm?.currentState is Enemy.AttackState) NoteOwn(__0 - __instance.transform.position);
        }

        // The slash itself, not the body: which way it is turned as the attack has begun.
        private static void SlashTurned(Entity ___parent)
        {
            if (_notesWay) _ways.Add(Quaternion.Euler(0f, 0f, ___parent.attack.transform.localEulerAngles.z * (___parent.isFacingRight ? 1f : -1f)) * Vector3.up);
        }

        private static void PlantAims(Vector2 ___shootVector)
        {
            if (_notesWay) _ways.Add(___shootVector);
        }

        // These go by the place noted with their target. The mod can have given it a moment ago, past InfoOpposite.
        private static void NotedOpposite(Enemy ___parent)
        {
            if (NetManager.IsHost || !_notesWay || ___parent.closestTargetInfo == null) return;
            Vector3 there = 2f * ___parent.transform.position - Wizard(0).transform.position;
            ___parent.closestTargetInfo.position = there;
            ___parent.closestTargetInfo.hurtBoxPosition = there;
            if (___parent is OrbChargeFamiliar) NoteOwn(there - ___parent.transform.position); // the others are asked as they work it out
        }

        // After OtherTargets too.
        private static void BeamAims(Cyclops ___parent)
        {
            if (_notesWay) _ways.Add(___parent.currentLaser.targetLine0.aimVector);
        }

        private static void OrbAims(Vector3 ___targetVector)
        {
            if (_notesWay) _ways.Add(___targetVector);
        }

        private static void BoltSeesFar(LightningMinion ___parent)
        {
            if (_looking++ == 0 && !NetManager.IsHost && _notesWay && ___parent.isEnemy) ShowFrom(___parent.transform.position, way => -way - OutOfReach * way.normalized);
        }

        private static void BoltStrikes(LightningMinion ___parent, Vector2 __0, Vector2 __1)
        {
            MinionAims(___parent, __1 - __0);
        }

        // It strafes up to three times in a row, each time another way.
        private static void StrafeBegins(Vector2 ___dashVector)
        {
            if (_notesWay && _ways.Count == 0) _ways.Add(___dashVector);
        }

        // These look at the body of the wizard itself, past InfoOpposite.
        private static void SlashSeesOpposite(Entity ___parent)
        {
            if (_looking++ == 0 && !NetManager.IsHost && _notesWay) ShowFrom(___parent.transform.position, way => -way);
        }

        private static void SwingBegins(Enemy ___parent)
        {
            if (!_notesWay) return;
            _ways.Add(SideWay(___parent.facingDirection));
        }

        private static Vector2 SideWay(FacingDirection side) =>
            side == FacingDirection.Up ? Vector2.up : side == FacingDirection.Down ? Vector2.down : side == FacingDirection.Left ? Vector2.left : Vector2.right;

        private static void LanceMade(Vector2 ___throwVector)
        {
            if (_notesWay) _ways.Add(___throwVector);
        }

        private IEnumerator Spawned(string prefab, Action<Enemy> made)
        {
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            yield return Until(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            HostPlaces.Put(Wizard(0), _home);
            HostPlaces.Put(Wizard(Guest), _aside);
            var enemy = Enemy.Spawn(prefab, (Vector3)(_home + Beside * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            yield return Until(5f, () => EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null);
            made(enemy);
        }

        private struct MinionAim
        {
            public string Summoner, Way; // Way: the method that notes it
            public Type Minion, State;
            public string Name => Minion.Name + AimCase;
        }
        private static readonly MinionAim[] MinionsAim =
        {
            new MinionAim { Summoner = "ThunderSummoner", Minion = typeof(LightningMinion), State = typeof(LightningMinion.LightningMinionAttackState), Way = nameof(BoltStrikes) },
            new MinionAim { Summoner = "WindSummoner", Minion = typeof(WindMinion), State = typeof(WindMinion.WindMinionAttackState), Way = nameof(MinionAims) },
            new MinionAim { Summoner = "FlameSummoner", Minion = typeof(FireMinion), State = typeof(FireMinion.FireMinionAttackState), Way = nameof(MinionAimsAt) },
            new MinionAim { Summoner = "FrostSummoner", Minion = typeof(WaterMinion), State = typeof(WaterMinion.WaterMinionAttackState), Way = nameof(MinionAimsAt) },
        };

        // It attacks again and again. Only the first time counts.
        private static void MinionAims(BasicMinion ___parent, Vector2 ___targetVector)
        {
            if (_notesWay && _ways.Count == 0 && ___parent.isEnemy) _ways.Add(___targetVector);
        }

        private static void MinionAimsAt(BasicMinion ___parent, Vector2 ___targetPosition) =>
            MinionAims(___parent, ___targetPosition - (Vector2)___parent.hurtBoxTransform.position);

        // host: a summoner calls, and one minion is left, which goes for a wizard by itself.
        private IEnumerator TryMinionAim(MinionAim one)
        {
            Enemy summoner = null!;
            yield return Spawned(one.Summoner, made => summoner = made);
            bool ready = false;
            Order(LeaveArm, OneAim);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _ways.Clear();
            _notesWay = true;
            string calls = StateOf(summoner, typeof(Summoner.SummonerMinionState));
            if (ready && calls != "" && summoner.UpdateTargetInfo(-1f, false) != null) summoner.fsm.ChangeState(calls, true);
            BasicMinion? minion = null;
            yield return Until(LimitSec, () =>
            {
                foreach (BasicMinion called in SceneThings.All(one.Minion))
                {
                    if (!called.isEnemy || !EnemyStateSync.HasId(called)) continue;
                    if (minion == null) minion = called;
                    else if (!ReferenceEquals(called, minion)) Blow(called);
                }
                return _ways.Count > 0;
            });
            yield return Wait(ShownSec);
            _notesWay = false;
            Order(LeaveSay, OneAim);
            yield return Until(LimitSec, () => GuestSays() != "");
            var there = GuestAims().Split(':');
            float apart = _ways.Count > 0 && there.Length == 2 ? Vector2.Angle(_ways[0], new Vector2(Number(there[0]), Number(there[1]))) : -1f;
            _fault += AimedAlike();
            Tell(one.Name, apart >= 0f && apart <= SameWay && _fault == "",
                $"its first aims on the two screens are {(apart < 0f ? "?" : Text(apart))} degrees apart, on the guest: {GuestSays()}{(calls == "" ? ", the summoner calls none" : "")} {_fault}");
            if (minion != null) Blow(minion);
        }

        private const float OffTheLine = 0.7f;

        private IEnumerator TryAim(string[] aim)
        {
            string prefab = aim[0], attack = aim[1];
            Enemy enemy = null!;
            yield return Spawned(prefab, made => enemy = made);
            // It shows its jump forwards or backwards by the side of its shot. Straight above the wizard there is none: 0.0000007 decided, and once another one on each screen
            // (attack-meets-3 2026-12-30_00-21-54, 119.1 s).
            if (enemy is SuperArcher) HostPlaces.Put(Wizard(0), _home + OffTheLine * new Vector2(-_up.y, _up.x));
            bool ready = false;
            Order(LeaveArm, OneAim);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _ways.Clear();
            _notesWay = true;
            if (enemy is PoisonPlant) enemy.attackRadius = PlantSees; // it looks for a target as it begins, and only so far
            if (ready && enemy.fsm.HasState(attack) && enemy.UpdateTargetInfo(-1f, false) != null)
            {
                if (aim.Length > 2)
                {
                    enemy.fsm.ChangeState(aim[2], true);
                    yield return Until(LimitSec, () => ArcherVolley.StepsOf(enemy.fsm.currentState) > 0);
                    if (ArcherVolley.StepsOf(enemy.fsm.currentState) != 1) _fault += "it had not just drawn; ";
                    enemy.fsm.ChangeState(attack, true);
                }
                else yield return BeginAsInGame(enemy, attack);
            }
            yield return Wait(ShownSec);
            _notesWay = false;
            Order(LeaveSay, OneAim);
            yield return Until(LimitSec, () => GuestSays() != "");
            // A mage aims three times within two frames, and all of them are one aim (Aimed).
            var there = GuestAims().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 2).Select(p => new Vector2(Number(p[0]), Number(p[1]))).ToList();
            float apart = _ways.Count > 0 && there.Count > 0 ? there.Max(way => Vector2.Angle(_ways[0], way)) : -1f;
            _fault += AimedAlike();
            Tell(NameOf(aim), apart >= 0f && apart <= SameWay && _fault == "",
                $"its aims on the two screens are {(apart < 0f ? "?" : Text(apart))} degrees apart, on the guest: {GuestSays()} {_fault}");
        }

        private struct Shooter
        {
            public string Enemy, Name, Shoots; // Shoots: the method that lets the shots fly
            public Type State;
            public bool Extra; // the guest's copy has made one before that the host's never made
            public bool Turret => Shoots == "CreateProjectile"; // it aims until it shoots, without a hold
        }

        private static readonly Shooter[] ShootsAt =
        {
            new Shooter { Enemy = "FrostArcher", Name = "FrostArcher-shot-aim", State = typeof(FrostArcher.FrostArcherAttackState), Shoots = nameof(FrostArcher.FrostArcherAttackState.ReleaseProjectile) },
            new Shooter { Enemy = "SuperArcher", Name = "SuperArcher-shot-aim", State = typeof(SuperArcher.SuperArcherAttackState), Shoots = nameof(SuperArcher.SuperArcherAttackState.ReleaseProjectile) },
            new Shooter { Enemy = "SuperArcher", Name = "SuperArcher-fan-aim", State = typeof(SuperArcher.SuperArcherSpreadShotState), Shoots = nameof(SuperArcher.SuperArcherSpreadShotState.ReleaseProjectiles) },
            new Shooter { Enemy = "EnemyTurret", Name = "EnemyTurret-shot-aim", State = typeof(EnemyTurret.TurretAttackState), Shoots = nameof(EnemyTurret.TurretAttackState.CreateProjectile) },
            new Shooter { Enemy = "EnemyTurret", Name = "EnemyTurret-after-extra-ball", State = typeof(EnemyTurret.TurretAttackState), Shoots = nameof(EnemyTurret.TurretAttackState.CreateProjectile), Extra = true },
            new Shooter { Enemy = "PoisonPlant", Name = "PoisonPlant-shot-number", State = typeof(PoisonPlant.PoisonPlantAttackState), Shoots = nameof(PoisonPlant.PoisonPlantAttackState.CreateProjectile) },
        };
        private const string OneShot = "one-shot", ExtraBall = "extra-ball";
        // The guest's turret aims so long before it shoots, longer than the 0.75 s of the game's and shorter than its state is held:
        // the host's word is there first, as it is when the guest is behind.
        private const float LateAimSec = 0.9f;
        private static bool _extraBall;
        private static float _aimsSince;
        private bool _extraMade;
        private static bool _notesShot;
        private static Projectile? _ball; // the first of a turret on this screen. Its way can still change after it has left

        private static void BowShoots(Enemy.SkillState __instance, bool __runOriginal)
        {
            if (!_notesShot || !__runOriginal) return;
            ArcherAim.Holds(__instance, out var aim);
            _ways.Add(aim);
        }

        private static void BallFlies(Projectile __result)
        {
            if (_notesShot && ReferenceEquals(_ball, null)) _ball = __result;
        }

        private static bool TurretWaits()
        {
            if (!_notesShot || !_extraBall || NetManager.IsHost) return true;
            Diagnostics.SyncRecorder.StepApart("the turret aims late");
            if (_aimsSince == 0f) _aimsSince = Time.time;
            return Time.time - _aimsSince >= LateAimSec;
        }

        // The guest's copy shoots, and the host's turret does not.
        private static bool MakeExtraBall()
        {
            foreach (var turret in SceneThings.All<EnemyTurret>())
            {
                int id = -1;
                string state = turret.fsm != null && turret.health.CurrentHealthValue > 0 && EnemyStateSync.StateNumber(turret.fsm, out id, out _) && id >= 0 ? StateOf(turret, typeof(EnemyTurret.TurretAttackState)) : "";
                if (state == "") continue;
                Diagnostics.SyncRecorder.ExtraShot(id);
                ((EnemyTurret.TurretAttackState)turret.fsm!.GetState(state)).CreateProjectile();
                _ball = null; // the next one is looked at
                return true;
            }
            return false;
        }

        private static string ShotNow()
        {
            if (!ReferenceEquals(_ball, null)) _ways.Add(_ball.moveVector); // also when it is gone by now
            return _ways.Count == 0 ? "none" : Exact(_ways[0].x) + ":" + Exact(_ways[0].y) + (ReferenceEquals(_ball, null) ? "" : ":" + AttackDice.SeedOf(_ball));
        }

        private IEnumerator TryShot(Shooter one)
        {
            Enemy enemy = null!;
            yield return Spawned(one.Enemy, made => enemy = made);
            if (enemy is PoisonPlant) enemy.attackRadius = PlantSees;
            string state = StateOf(enemy, one.State);
            bool ready = false, shoots = false;
            // From then on it begins no attack by itself. The end of one would take that back.
            yield return Until(AttackSec, () => !EnemyKept.Attacks(enemy.fsm.currentState) && (enemy.enemySkillUseInProgress = true));
            yield return Wait(ShownSec);
            Order(LeaveArm, OneShot, one.Extra ? ExtraBall : "");
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _ways.Clear();
            _ball = null;
            _notesShot = true;
            if (ready && state != "" && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
            enemy.enemySkillUseInProgress = true;
            yield return Until(AttackSec, () => shoots = one.Turret ? !ReferenceEquals(_ball, null)
                : enemy.fsm.currentState is Enemy.SkillState shot && ArcherAim.Holds(shot, out _));
            yield return Wait(ShownSec);
            _notesShot = false;
            string here = ShotNow();
            Order(LeaveSay, OneShot);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] a = here.Split(':'), b = GuestSays().Split(':');
            if (one.Turret && a.Length == 3 && b.Length == 3)
            {
                // By its number the host tells where a ball ended. A turret's had none.
                if (a[2] == "0" || a[2] != b[2]) _fault += $" its number is {a[2]} on the host and {b[2]} on the guest";
                a = new[] { a[0], a[1] };
                b = new[] { b[0], b[1] };
            }
            float apart = a.Length == 2 && b.Length == 2 ? Vector2.Angle(new Vector2(Number(a[0]), Number(a[1])), new Vector2(Number(b[0]), Number(b[1]))) : -1f;
            Tell(one.Name, shoots && apart >= 0f && apart <= SameWay && _fault == "",
                $"the shots on the two screens fly {(apart < 0f ? "?" : Text(apart))} degrees apart: on the host {here}, on the guest {GuestSays()} {_fault}");
        }

        private const string MageWaveCase = "EarthMage-wave-hunts", BossWavesCase = "EarthBoss-waves-hunt", Hunts = "hunts";
        private const float SwapSec = 1.5f;
        private static Dictionary<int, int>? _hunted; // which wave and step: the slot that it hunted on this screen

        // Only while the wave looks for the nearest one. The wave then goes to where that wizard really stands: with the two swapped for all of the step it hunted the
        // right one and bent to the place of the other, mirrored to the host's (attack-meets-2 2026-12-28_22-38-13, 126.5 s).
        private static bool _homesIn;
        private static void HuntBegins() => _homesIn = true;

        private static void LooksForTheNearest(out bool __state)
        {
            __state = _homesIn;
            if (__state) ShownSwapped();
        }

        private static void HasLooked(bool __state)
        {
            if (__state) ShownAgain();
        }

        private static void ShownSwapped()
        {
            if (_looking++ > 0 || NetManager.IsHost || _hunted == null) return;
            Transform one = Wizard(0).transform, other = Wizard(Guest).transform;
            Vector3 at = _really[one] = one.position;
            one.position = _really[other] = other.position;
            other.position = at;
        }

        private static void Hunted(Wave __instance)
        {
            _homesIn = false;
            int wave = _hunted == null ? -1 : EarthWaves.NumberOf(__instance);
            var whom = wave < 0 ? null : __instance.targetTrans;
            if (whom == null) return;
            int slot = whom == Wizard(0).transform ? 0 : whom == Wizard(Guest).transform ? Guest : -1;
            _hunted![100 * wave + __instance.wavesElapsed] = slot;
        }

        private static string HuntsNow() => _hunted == null || _hunted.Count == 0 ? "none" : string.Join("/", _hunted.Select(h => h.Key + ":" + h.Value).ToArray());

        private const string WayCase = "EarthMage-wave-way", Way = "way";
        private const int PutAsideAt = 5, BackAfter = 5;
        private const float PutAside = 1.4f, BackWithin = 0.4f; // the comparison lets 1.5 units pass
        private const float SameHunted = 0.2f; // the one it hunts must stand at one place, or its way is another one by right
        private const int HuntedAt = 1000;     // so much more is the number of a piece under which the place of the one it hunts is noted
        private static Dictionary<int, Vector2>? _wavePlaces; // by the piece: where it came up on this screen

        private static void NoteWavePlace(Wave __instance)
        {
            if (_wavePlaces == null || EarthWaves.NumberOf(__instance) < 0) return;
            int piece = __instance.wavesElapsed;
            _wavePlaces[piece] = __instance.lastWavePosition;
            if (__instance.targetTrans is Transform hunted && hunted != null) _wavePlaces[HuntedAt + piece] = hunted.position;
            if (!NetManager.IsHost && piece == PutAsideAt) __instance.lastWavePosition += PutAside * new Vector2(-__instance.homingVector.y, __instance.homingVector.x).normalized;
        }

        private static string WavePlacesNow() => _wavePlaces == null || _wavePlaces.Count == 0 ? "none"
            : string.Join("/", _wavePlaces.Select(p => $"{p.Key}:{Exact(p.Value.x)}:{Exact(p.Value.y)}").ToArray());

        private IEnumerator TryWaveWay()
        {
            Enemy enemy = null!;
            yield return Spawned("EarthMage", made => enemy = made);
            string state = StateOf(enemy, typeof(EarthMage.EarthMageEarthWaveState));
            bool ready = false;
            yield return Until(LimitSec, () => MayBegin(enemy, typeof(EarthMage.EarthMageEarthWaveState)));
            Order(LeaveArm, Way);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Until(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _wavePlaces = new Dictionary<int, Vector2>();
            if (ready && state != "" && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
            yield return Until(AttackSec, () => !(enemy.fsm.currentState is EarthMage.EarthMageEarthWaveState));
            Vector2 stands = enemy.transform.position;
            KeepStill(enemy, true);
            StandAt(enemy, stands);
            yield return Until(AttackSec, () => _wavePlaces.ContainsKey(PutAsideAt + BackAfter + 1));
            yield return Wait(ShownSec + ShownSec);
            Order(LeaveSay, Way);
            yield return Until(LimitSec, () => GuestSays() != "");
            var here = _wavePlaces;
            _wavePlaces = null;
            KeepStill(enemy, false);
            var there = GuestSays().Split('/').Select(p => p.Split(new[] { ':' }, 2)).Where(p => p.Length == 2).ToDictionary(p => int.Parse(p[0]), p => PlaceOf(p[1]));
            var late = here.Keys.Where(piece => piece >= PutAsideAt + BackAfter && piece < HuntedAt && there.ContainsKey(piece)).ToList();
            var hunts = here.Keys.Where(piece => piece > HuntedAt + PutAsideAt && there.ContainsKey(piece)).ToList();
            float stood = hunts.Count == 0 ? float.MaxValue : hunts.Max(piece => Vector2.Distance(here[piece], there[piece]));
            float farthest = late.Count == 0 ? float.MaxValue : late.Max(piece => Vector2.Distance(here[piece], there[piece]));
            Tell(WayCase, late.Count >= 3 && there.ContainsKey(PutAsideAt) && stood <= SameHunted && farthest <= BackWithin && _fault == "",
                $"pieces seen on both screens after the guest's wave was put aside: {late.Count}, the farthest {(late.Count == 0 ? "?" : Text(farthest))} units from the host's; "
                + $"the one it hunts stood {(hunts.Count == 0 ? "?" : Text(stood))} units apart at most{(stood <= SameHunted ? "" : ", so nothing was tested")} {_fault}");
        }

        private const string Strokes = "Rogue-strokes", Lifts = "EarthMage-boulder-place";
        private const float StandsAside = 0.5f, SameLift = 0.1f;
        private static List<string>? _strokes; // which hand, in the order of the strokes; or where a boulder was lifted
        private Vector2? _copyStood;

        private static void NoteStroke(Rogue.RogueAttackState __instance, ref bool ___queueDoubleAttack)
        {
            if (_strokes == null) return;
            _strokes.Add(___queueDoubleAttack ? "2" : "1");
            if (NetManager.IsHost) return;
            Diagnostics.SyncRecorder.StepApart("the rogue is one stroke off");
            ___queueDoubleAttack = !___queueDoubleAttack; // as if it had missed one
        }

        private static void NoteLift(ThrownBoulder ___currentTB)
        {
            var at = ___currentTB.transform.position;
            _strokes?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.000}:{1:0.000}", at.x, at.y));
        }

        private IEnumerator TryStrokes(string name, string kind, Type attack, int times)
        {
            Enemy enemy = null!;
            yield return Spawned(kind, made => enemy = made);
            string state = StateOf(enemy, attack);
            bool ready = false;
            Order(LeaveArm, name);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _strokes = new List<string>();
            for (int i = 0; ready && state != "" && i < times; i++)
            {
                yield return Until(AttackSec, () => MayBegin(enemy, attack));
                if (enemy.UpdateTargetInfo(-1f, false) == null) break;
                int before = _strokes.Count;
                yield return BeginAsInGame(enemy, state); // else the last picture of its walk ended the stroke in the frame in which it began
                yield return Until(AttackSec, () => _strokes.Count > before);
                yield return Wait(ShownSec);
            }
            yield return Wait(ShownSec);
            Order(LeaveSay, name);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] here = _strokes.ToArray(), there = GuestSays().Split('/');
            _strokes = null;
            bool same = here.Length >= times && here.Length == there.Length;
            for (int i = 0; same && i < here.Length; i++) same = name == Strokes ? here[i] == there[i] : Vector2.Distance(PlaceOf(here[i]), PlaceOf(there[i])) <= SameLift;
            Tell(name, same && _fault == "", $"on the host {string.Join("/", here)}, on the guest {string.Join("/", there)} {_fault}");
        }

        private static Vector2 PlaceOf(string said)
        {
            string[] parts = said.Split(':');
            return parts.Length == 2 ? new Vector2(float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture))
                : new Vector2(float.MaxValue, 0f);
        }

        // Guest: its copy stands beside the host's until it lifts.
        private const string Unmade = "FlameArcher-arrow-unmade";
        private static int _tookAt = -1, _blasts; // guest: the frame in which it took the arrow back

        private IEnumerator TryUnmade()
        {
            Enemy archer = null!;
            yield return Spawned("FlameArcher", made => archer = made);
            string state = StateOf(archer, typeof(FlameArcher.FlameArcherFireArrowState));
            bool ready = false;
            Order(LeaveArm, Unmade);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            if (ready && state != "" && archer.UpdateTargetInfo(-1f, false) != null) yield return BeginAsInGame(archer, state);
            yield return Wait(ShownSec + ShownSec);
            Order(LeaveSay, Unmade);
            yield return Until(LimitSec, () => GuestSays() != "");
            Tell(Unmade, GuestSays() == "taken 0" && _fault == "", $"the guest took an arrow back that is on the bow, and blasts it showed: {GuestSays()} {_fault}");
            if (archer != null) Blow(archer);
        }

        // Guest: one of the three on the bow, as if the host's archer had been stopped before it drew.
        private static void TakeOneBack()
        {
            if (_tookAt >= 0) return;
            var arrow = SceneThings.All<FireArrow>().FirstOrDefault(a => EnemyShots.OwnerOf(a) is FlameArcher && EnemyShots.StageOf(a) == ShotStage.Begun);
            if (arrow == null) return;
            _tookAt = Time.frameCount;
            if (Diagnostics.SyncRecorder.On) Diagnostics.SyncRecorder.ProjectileTakenBack(arrow, EnemyShots.OwnerOf(arrow)!);
            if (EnemyStateSync.IdOf(EnemyShots.OwnerOf(arrow)!.fsm) is EnemyNetId archer) Diagnostics.SyncRecorder.ShotTaken(archer.Id);
            ShotTakeBack.GoOut(arrow, unmade: true);
        }

        private void HoldAside()
        {
            var mage = LivingEnemies().OfType<EarthMage>().FirstOrDefault();
            if (mage == null || mage.fsm == null || _strokes == null || _strokes.Count > 0) return;
            _copyStood ??= mage.transform.position;
            Diagnostics.SyncRecorder.StepApart("the earth mage stands aside");
            mage.transform.position = _copyStood.Value + StandsAside * Vector2.right;
        }

        private IEnumerator TryHunt(string name, bool ofBoss)
        {
            Enemy enemy = null!;
            if (ofBoss)
            {
                yield return MeetBoss(name, "EarthBossLevel");
                if (_boss == null) yield break;
                enemy = _boss;
                // The game has called both to the same spot. There it makes no difference whom a wave hunts.
                yield return Until(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                Vector2 middle = SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center;
                HostPlaces.Put(Wizard(0), middle + 2f * Vector2.right);
                HostPlaces.Put(Wizard(Guest), middle + 2f * Vector2.left);
                yield return Wait(ShownSec);
            }
            else yield return Spawned("EarthMage", made => enemy = made);
            string state = StateOf(enemy, ofBoss ? typeof(EarthBoss.EarthBossLeapAttackState) : typeof(EarthMage.EarthMageEarthWaveState));
            bool ready = false;
            yield return Until(LimitSec, () => MayBegin(enemy, enemy.fsm.GetState(state).GetType()));
            Order(LeaveArm, Hunts);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Until(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _hunted = new Dictionary<int, int>();
            if (ofBoss) ((Boss.BossUltimateState)enemy.fsm.GetState(state)).queueUltimate = true;
            if (ready && state != "" && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
            yield return Until(AttackSec, () => _hunted.Count > 0);
            if (ofBoss)
            {
                yield return Wait(SwapSec);
                Vector2 one = Wizard(0).transform.position, other = Wizard(Guest).transform.position;
                HostPlaces.Put(Wizard(0), other);
                HostPlaces.Put(Wizard(Guest), one);
            }
            yield return Wait(ShownSec + ShownSec);
            Order(LeaveSay, Hunts);
            yield return Until(LimitSec, () => GuestSays() != "");
            var here = _hunted;
            _hunted = null;
            var there = GuestSays().Split('/').Select(p => p.Split(':')).Where(p => p.Length == 2).ToDictionary(p => int.Parse(p[0]), p => int.Parse(p[1]));
            int both = here.Keys.Count(there.ContainsKey), others = here.Count(h => there.TryGetValue(h.Key, out int whom) && whom != h.Value);
            int hunted = here.Values.Distinct().Count();
            // A word can come a step late.
            Tell(name, both >= (ofBoss ? 20 : 2) && 5 * others <= both && !here.ContainsValue(-1) && hunted >= (ofBoss ? 2 : 1) && _fault == "",
                $"steps of its waves seen on both screens: {both}, at {others} of them the guest's hunted another wizard; wizards hunted on the host: {hunted} {_fault}");
        }

        private const string ShurikenCase = "WindRogue-shurikens", Shurikens = "shurikens", Gust = "gust";

        private static string TurnsNow() => WindShurikens.Turns == null || WindShurikens.Turns.Count == 0 ? "none"
            : string.Join("/", WindShurikens.Turns.Select(t => $"{t.Key}:{Exact(t.Value.x)}:{Exact(t.Value.y)}:{(WindShurikens.Early!.Contains(t.Key) ? "early" : WindShurikens.Gusts!.Contains(t.Key) ? Gust : "still")}").ToArray());

        private static void NoteShurikens(bool on)
        {
            WindShurikens.Made = on ? new List<WindShuriken>() : null;
            WindShurikens.Turns = on ? new Dictionary<int, Vector2>() : null;
            WindShurikens.Gusts = on ? new HashSet<int>() : null;
            WindShurikens.Early = on ? new HashSet<int>() : null;
        }

        // The shuriken with that number, from 0 on, touches the guest's wizard on this screen, once it is there.
        private static bool TouchWithShuriken(int number)
        {
            var made = WindShurikens.Made;
            if (made == null || made.Count <= number || made[number] == null) return false;
            var wizard = Wizard(Guest);
            made[number].attackBox.AnnounceCollisionEvent(wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard);
            return true;
        }

        private IEnumerator TryShurikens()
        {
            Enemy enemy = null!;
            yield return Spawned("WindRogue", made => enemy = made);
            bool ready = false, touched = false, again = false;
            Order(LeaveArm, Shurikens);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            NoteShurikens(true);
            string state = StateOf(enemy, typeof(WindRogue.WindRogueWindShurikenState));
            if (ready && state != "" && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
            yield return Until(AttackSec, () => touched = TouchWithShuriken(0));
            // The second one as soon as it has had its gust, as at a wizard right beside the place where it turned.
            if (touched) yield return Until(AttackSec, () => WindShurikens.Gusts!.Count > 0 && (again = TouchWithShuriken(1)));
            yield return Wait(ShownSec + ShownSec);
            var made = WindShurikens.Made!.Count;
            string here = TurnsNow();
            NoteShurikens(false);
            Order(LeaveSay, Shurikens);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] a = here.Split('/', ':'), b = GuestSays().Split('/', ':');
            // One turn on each screen: which, where, and that its gust was seen.
            bool same = a.Length == 4 && b.Length == 5 && b[4] == BothDone.Substring(1) && a[0] == b[0] && a[3] == Gust && b[3] == Gust
                && Vector2.Distance(new Vector2(Number(a[1]), Number(a[2])), new Vector2(Number(b[1]), Number(b[2]))) < SamePlace;
            Tell(ShurikenCase, touched && again && made == 2 && same && _fault == "",
                $"{made} thrown, the second touched after its gust {again}, those that turned (which:x:y:gust): on the host {here}, on the guest {GuestSays()} {_fault}");
        }

        private const string TrapsCase = "WindArcher-traps", Traps = "traps";
        private static int _wentOff; // traps on this screen

        private const float WayApart = 3f; // degrees; the host's way is told in steps of 1.4
        private static readonly List<Vector2> _trapWays = new List<Vector2>();
        private static bool _standsAside; // guest: the wizard, while a trap goes off at it
        private static readonly Vector3 Aside = new Vector3(0f, 1f, 0f);

        private static void TrapGoesOff(Vector2 __0)
        {
            _wentOff++;
            _trapWays.Add(__0);
        }

        private static void TrapMeets(Entity __0, out bool __state)
        {
            __state = _standsAside && __0 is Player;
            if (__state) __0.transform.position += Aside;
        }

        private static void TrapHasMet(Entity __0, bool __state)
        {
            if (__state) __0.transform.position -= Aside;
        }

        private static string TrapsNow() => string.Join("/", _trapWays.Select(way => Exact(way.x) + ":" + Exact(way.y)).ToArray());

        // In any order: which of the two goes off first is up to each screen.
        private static bool SameWays(string here, string there)
        {
            Vector2[] Ways(string all) => all.Split('/').Select(one => one.Split(':')).Where(one => one.Length == 2).Select(one => new Vector2(Number(one[0]), Number(one[1]))).ToArray();
            Vector2[] a = Ways(here), b = Ways(there);
            return a.Length == 2 && b.Length == 2 && a.All(x => b.Any(y => Vector2.Angle(x, y) <= WayApart)) && b.All(y => a.Any(x => Vector2.Angle(x, y) <= WayApart));
        }

        private const string BoltOneCase = "ThunderArcher-bolt-one", BoltTwoCase = "ThunderArcher-bolt-two", BoltLateCase = "ThunderArcher-bolt-late", Bolt = "bolt";
        private static int[] _boltTouches = new int[0]; // whom the bolt of this screen is made to touch, until it has
        private static ShockSpear? _bolt; // it flies
        private static int _boltWords, _boltWordsDue;
        private static bool _boltFlew, _holdsBoltWords; // the words of the host wait until the bolt is over here
        private static readonly List<Rebound> _heldBoltWords = new List<Rebound>();
        private static readonly List<int> _boltStruck = new List<int>();

        private static void ExpectBolt(params int[] touches)
        {
            _boltTouches = touches;
            if (_bolt != null) TouchesNobodyItself(_bolt, false);
            _bolt = null;
            _boltWords = _boltWordsDue = 0;
            _boltFlew = _holdsBoltWords = false;
            _heldBoltWords.Clear();
            _boltStruck.Clear();
        }

        private static void BoltFlies(Archer.ArcherAttackSkillState __instance)
        {
            if (_boltTouches.Length == 0 || !(__instance.currentProjectile is ShockSpear bolt)) return;
            _bolt = bolt;
            _boltFlew = true;
            TouchesNobodyItself(bolt, true);
            TouchWithBolt();
        }

        // Only whom the step names is touched, wherever the wizards stand.
        private static void TouchesNobodyItself(ShockSpear bolt, bool on)
        {
            foreach (var box in bolt.attackBox.GetComponents<Collider2D>()) box.enabled = !on;
        }

        private static bool BoltWordComes(Rebound word)
        {
            if (!_holdsBoltWords || word.Target == Rebound.Enemy) return true;
            _heldBoltWords.Add(word);
            return false;
        }

        // Every frame.
        private static void LetBoltWordsGo()
        {
            if (!_holdsBoltWords || !_boltFlew || _bolt != null || _heldBoltWords.Count == 0) return;
            _holdsBoltWords = false;
            foreach (var word in _heldBoltWords) PropSync.EndsAt(word);
            _heldBoltWords.Clear();
        }

        // The words of the host's hits are here, one after the other.
        private static void BoltWord(Rebound word)
        {
            if (_boltTouches.Length == 0 || word.Target == Rebound.Enemy || _holdsBoltWords) return;
            _boltWords++;
            TouchWithBolt();
        }

        private static void TouchWithBolt()
        {
            if (_bolt == null || _boltWords < _boltWordsDue) return;
            int[] whom = _boltTouches;
            _boltTouches = new int[0];
            foreach (int slot in whom) _bolt.attackBox.ExecuteAttack(Wizard(slot).hurtBoxTransform.GetComponent<Collider2D>());
        }

        private static void SpearStrikes(ShockSpear __instance, Entity __0, bool __runOriginal)
        {
            if (__runOriginal && ReferenceEquals(__instance, _bolt) && __0 is Player wizard) _boltStruck.Add(wizard.playerID);
        }

        private static string StruckNow() => _boltStruck.Count == 0 ? "none" : string.Join("/", _boltStruck.OrderBy(slot => slot).Select(slot => slot.ToString()).ToArray());

        private const string Late = "late";

        private IEnumerator TryBolt(string name, int[] hosts, int guests, bool late = false)
        {
            Enemy enemy = null!;
            yield return Spawned("ThunderArcher", made => enemy = made);
            bool ready = false;
            Order(LeaveArm, Bolt, late ? Late : hosts.Length.ToString(), guests.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            // It had walked up and pushed one wizard onto the other. A line of lightning without a length ends in no tip, and only the guest's, where they were some
            // hundredths of a unit apart, had one (2026-12-28_23-57-02, 418.4 s).
            KeepStill(enemy, true);
            StandAt(enemy, _home + Beside * _up);
            HostPlaces.Put(Wizard(0), _home);
            HostPlaces.Put(Wizard(Guest), _aside);
            yield return Wait(ThereTooSec);
            KeepStill(enemy, false);
            ExpectBolt(hosts); // in this order, for the line goes from the first one to the next, and is seen where it begins
            string state = StateOf(enemy, typeof(ThunderArcher.ThunderArcherShockArrowState));
            if (ready && state != "" && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
            yield return Until(AttackSec, () => _boltStruck.Count == hosts.Length);
            yield return Wait(ShownSec);
            string here = StruckNow();
            ExpectBolt();
            Order(LeaveSay, Bolt);
            yield return Until(LimitSec, () => GuestSays() != "");
            string should = string.Join("/", hosts.OrderBy(slot => slot).Select(slot => slot.ToString()).ToArray());
            Tell(name, here == should && GuestSays() == here + BothDone && _fault == "", $"wizards struck by its lightning: on the host {here}, on the guest {GuestSays()} {_fault}");
            if (enemy != null) Blow(enemy);
        }

        private IEnumerator TryTraps()
        {
            Enemy enemy = null!;
            yield return Spawned("WindArcher", made => enemy = made);
            bool ready = false;
            Order(LeaveArm, Traps);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            _wentOff = 0;
            _trapWays.Clear();
            string state = StateOf(enemy, typeof(WindArcher.WindArcherWindTrapState));
            if (ready && state != "" && enemy.UpdateTargetInfo(-1f, false) != null) enemy.fsm.ChangeState(state, true);
            int touched = 0;
            yield return Until(AttackSec, () =>
            {
                var traps = SceneThings.All<VortexTrap>().Where(trap => trap.warmupCompleted).ToList();
                if (traps.Count < 2) return false;
                var wizard = Wizard(Guest);
                foreach (var trap in traps.Take(2))
                {
                    trap.GetComponentInChildren<Attack>().AnnounceCollisionEvent(wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard);
                    touched++;
                }
                return true;
            });
            yield return Wait(ShownSec);
            int here = _wentOff;
            string ways = TrapsNow();
            Order(LeaveSay, Traps);
            yield return Until(LimitSec, () => GuestSays() != "");
            Tell(TrapsCase, touched == 2 && here == 2 && SameWays(ways, GuestSays()) && _fault == "", $"ways of the shots of the traps that went off: on the host {ways}, on the guest {GuestSays()} {_fault}");
            if (enemy != null) Blow(enemy);
        }

        private const string OrbsCase = "IceBoss-orbs-walls", Orbs = "orbs";
        private const float AtAnOrb = 0.7f; // the spark is where the orb's own collider for walls is
        private static bool _countsSparks;
        private static int _sparks;

        private static string PoolNumbers() => string.Join(",", PoolUses.Numbers.Select(n => n.ToString("x")).ToArray());

        // Each orb of the barrage, looked at on its way a moment after it was let go, when the host's word of it has come: where it is and which way it flies.
        private const float OnItsWaySec = 0.15f, BesideTheLine = 0.05f, OtherOrbsWay = 0.5f;
        private const int MostOrbs = 4; // of seven
        private sealed class OrbsFlight
        {
            public WaterBarrage Orb = null!;
            public float Since;
            public Vector2 Way;  // as it was let go
            public bool Turned;  // after that
            public string Seen = "";
        }
        private static readonly List<OrbsFlight> _flights = new List<OrbsFlight>(); // in the order in which they were let go

        // The two rings are turned alike in some runs, and then the repair made no difference (2027-01-01_08-46-46: 0.21 degrees without it). So the guest's orbs are not where the host's are.
        private static readonly Vector3 RingAside = new Vector3(0.5f, 0.5f, 0f);

        private static void OrbsRingIsAside(WaterBarrage __instance)
        {
            if (!_countsSparks || NetManager.IsHost) return;
            __instance.transform.position += RingAside;
        }

        private static void OrbLetGo(WaterBarrage __instance)
        {
            if (_countsSparks) _flights.Add(new OrbsFlight { Orb = __instance, Since = Time.time, Way = __instance.moveVector });
        }

        private static void OrbFlies(WaterBarrage __instance)
        {
            if (!_countsSparks || !__instance.released) return;
            var one = _flights.FindLast(f => ReferenceEquals(f.Orb, __instance));
            if (one == null) return;
            Vector2 now = __instance.moveVector;
            if (now != Vector2.zero && Vector2.Angle(one.Way, now) > OtherOrbsWay) one.Turned = true;
            if (one.Seen != "" || Time.time - one.Since < OnItsWaySec) return;
            Vector2 at = __instance.transform.position, way = __instance.moveVector;
            one.Seen = string.Join(",", new[] { at.x, at.y, way.x, way.y }.Select(n => n.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)).ToArray());
        }

        private static string OrbWays() => string.Join(";", _flights.Select(f => f.Seen).ToArray());

        // How far beside the line of the host's the guest's flies at the most (x), and how many degrees another way (y); -1 if fewer than MostOrbs were seen on both screens.
        // Beside a wall one can be over before it was looked at: the host's word of its end came 0.15 s after the guest's had left (2027-01-01_08-24-30).
        private static Vector2 OrbsApart(string here, string there)
        {
            string[] hosts = here.Split(';'), guests = there.Split(';');
            if (hosts.Length != guests.Length || hosts.Where((one, i) => one != "" && guests[i] != "").Count() < MostOrbs) return -Vector2.one;
            var most = Vector2.zero;
            for (int i = 0; i < hosts.Length; i++)
            {
                if (hosts[i] == "" || guests[i] == "") continue;
                float[] h = Numbers(hosts[i]), g = Numbers(guests[i]);
                most.x = Mathf.Max(most.x, Mathf.Abs((g[0] - h[0]) * h[3] - (g[1] - h[1]) * h[2]));
                most.y = Mathf.Max(most.y, Vector2.Angle(new Vector2(h[2], h[3]), new Vector2(g[2], g[3])));
            }
            return most;
            float[] Numbers(string one) => one.Split(',').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }

        private static bool OrbsFly() => SceneThings.All<WaterBarrage>().Length > 0;

        // The boss's next attack can have sparks too.
        private static void SparkShown(HitSparkType __0, Vector3 __2)
        {
            if (_countsSparks && __0 == 0 && SceneThings.All<WaterBarrage>().Any(orb => Vector2.Distance(orb.transform.position, __2) < AtAnOrb)) _sparks++;
        }

        private IEnumerator TryOrbs()
        {
            yield return MeetBoss(OrbsCase, "IceBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            var barrage = typeof(IceBoss.IceBossWaterBarrageState);
            string state = StateOf(boss, barrage);
            bool ready = false, free = false, over = false;
            yield return Until(LimitSec, () => MayBegin(boss, barrage) && !OrbsFly());
            Order(LeaveArm, Orbs);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Until(LimitSec, () => free = MayBegin(boss, barrage) && !OrbsFly());
            _sparks = 0;
            PoolUses.Numbers.Clear();
            _flights.Clear();
            _countsSparks = true;
            if (ready && free && state != "" && boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(state, true);
            yield return Until(LimitSec, () => over = boss.fsm.currentState.GetType() != barrage && !OrbsFly());
            yield return Wait(SoonSec);
            _countsSparks = false;
            int here = _sparks;
            const int HeardLate = 2; // of the second, fourth and sixth of seven; one can be over at once beside a wall
            // Every shot that he took from his pool has a number of its own, the same on the guest. Without the fix none has one.
            string numbers = PoolNumbers();
            bool apart = PoolUses.Numbers.Count > 0 && !PoolUses.Numbers.Contains(0) && PoolUses.Numbers.Distinct().Count() == PoolUses.Numbers.Count;
            Order(LeaveSay, Orbs);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] guests = GuestSays().Split('/');
            string ways = OrbWays();
            Vector2 off = guests.Length == 5 ? OrbsApart(ways, guests[2]) : -Vector2.one;
            Tell(OrbsCase, over && here > 0 && apart && guests.Length == 5 && int.Parse(guests[3]) >= HeardLate && guests[4] == "0" && guests[0] + "/" + guests[1] == here + "/" + numbers && off.x >= 0f && off.x <= BesideTheLine && off.y <= OtherOrbsWay && _fault == "",
                $"sparks of its orbs at walls / numbers of the shots from its pool / where and which way each flew / how many were turned on their way / how many the recorder took for turning on, at most {(off.x < 0f ? "?" : Text(off.x))} units beside the line of the host's and {(off.x < 0f ? "?" : Text(off.y))} degrees another way: on the host {here}/{numbers}/{ways}, on the guest {GuestSays()} {_fault}");
        }

        private IEnumerator TryGale()
        {
            yield return MeetBoss(GaleCase, "AirBossLevel");
            if (_boss == null) yield break;
            string state = StateOf(_boss, typeof(AirBoss.AirBossGaleBlastState));
            bool ready = false, free = false;
            yield return Until(AttackSec, () => MayBegin(_boss, typeof(AirBoss.AirBossGaleBlastState)));
            KeepStill(_boss, true); // until it begins
            // He goes where he likes. From (7.5, 48.2), in the corner, no arrow came to a wall (2026-12-28_22-54-08), and from (8.7, 48.0) one; from the middle two or three.
            StandAt(_boss, _boss.stageCenter);
            Order(LeaveArm, Gale);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            Array.Clear(_swirls, 0, _swirls.Length);
            _galeTouched.Clear();
            _atWalls.Clear();
            _gale = true;
            // He sends the fan at whom is closest, and an arrow flies 21 units. The game calls the guest's wizard in to one of several places: at (2.7, 43.7)
            // the fan went so flat that no arrow came to a wall (2026-12-28_05-09-56). This way it was 4 and 5 in both runs before, at least 5 units before their end.
            HostPlaces.Put(Wizard(0), (Vector2)_boss.transform.position + 2f * GaleWay);
            HostPlaces.Put(Wizard(Guest), (Vector2)_boss.transform.position + 2.7f * GaleWay);
            free = MayBegin(_boss, typeof(AirBoss.AirBossGaleBlastState));
            KeepStill(_boss, false);
            if (ready && free && state != "" && _boss.UpdateTargetInfo(-1f, false) != null) _boss.fsm.ChangeState(state, true);
            yield return Until(AttackSec, () =>
            {
                foreach (var arrow in SceneThings.All<WindArcherChargedArrow>())
                {
                    int number = ArrowEnds.NumberOf(arrow);
                    if (number < 1 || number > GaleArrows || !_galeTouched.Add(number)) continue;
                    var wizard = Wizard(Guest);
                    arrow.attackBox.AnnounceCollisionEvent(wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard);
                }
                return _galeTouched.Count == GaleArrows;
            });
            yield return Wait(ShownSec + ShownSec); // it spins for 0.4 s, and the guest is a little behind
            string here = SwirlsNow(), walls = WallsNow();
            _gale = false;
            Order(LeaveSay, Gale);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            string there = said[0], itsWalls = said.Length > 1 ? said[1] : "not told";
            Tell(GaleCase, here == "2/3/3" && there == here && _fault == "",
                $"strikes of three arrows, the first ended on the host only, the others on the guest only: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
            Tell(GaleWalls, walls != "none" && itsWalls == walls && _fault == "",
                $"arrows of the fan that flew into a wall: on the host {walls}, on the guest {itsWalls}, the boss at {(_boss == null ? "?" : _boss.transform.position.ToString())} {_fault}");
        }

        private const string BackCase = "AirBoss-gale-thrown-back", Back = "gale-back", BackEndsCase = "AirBoss-gale-thrown-back-ended", ByWord = "word", Far = "far";
        private static bool _endsBack; // host: the middle arrow ends right after it was thrown back, as when it meets the one beside it
        private const int MiddleArrow = 4;
        private const float ShieldAhead = 3f, WizardsBehind = 3f;
        private const float ArrowsAhead = 1f, ClearOfArrows = 0.5f; // he makes the arrows 1 unit before the middle of his fan
        private static ReflectShield? _looks; // guest: the picture of the host's shield

        private static ReflectShield Shield(Vector2 at)
        {
            var shield = UnityEngine.Object.Instantiate(ReflectShield.Prefab, at, Quaternion.identity).GetComponent<ReflectShield>();
            shield.parentEntity = Wizard(0);
            shield.parentObject = Wizard(0).gameObject;
            shield.skillCategory = "AttackMeetsTest";
            shield.useDuration = shield.useReflectCount = false;
            return shield;
        }

        private static CircleCollider2D Edge(ReflectShield shield) => shield.transform.Find("Reflect").GetComponent<CircleCollider2D>();

        // Guest: it is seen here too, as a real one would be, but no arrow ever touches it.
        private static void ShowShield(Vector2 at)
        {
            _looks = Shield(at);
            Edge(_looks).offset = new Vector2(1000f, 0f);
        }

        private static void HideShield()
        {
            if (_looks != null) UnityEngine.Object.Destroy(_looks.gameObject);
            _looks = null;
        }
        private static bool _notesBack, _taken;
        private static readonly List<WindArcherChargedArrow> _passes = new List<WindArcherChargedArrow>(); // arrows of the fan, which pass each other in this case
        private static readonly SortedDictionary<int, Vector2> _back = new SortedDictionary<int, Vector2>(); // which arrows of the fan were thrown back, and which way
        private static readonly Dictionary<int, Vector2> _backFrom = new Dictionary<int, Vector2>(); // where each was seen first after that
        private static float _backFar; // how far the middle one flew then
        private const float FarBack = 5f; // the host's flies 19 units, to the wall

        private static void NoteBack(bool on)
        {
            _notesBack = on;
            _taken = _endsBack = false;
            _back.Clear();
            _backFrom.Clear();
            _backFar = 0f;
            foreach (var arrow in _passes) if (arrow != null) arrow.ignoreProjectileCollisions = false; // the game uses them again
            _passes.Clear();
        }

        private static void FliesBack(WindArcherChargedArrow __instance)
        {
            if (!_notesBack || !(ArrowEnds.KeyOf(__instance) is int key) || key == 0) return;
            // One that is thrown back is another's from then on, and met the arrow beside it in the same step: both were gone before anybody could note it
            // (2026-12-28_12-19-07, 545.5 s). As they leave him they are 0.2 units apart.
            if (!__instance.ignoreProjectileCollisions)
            {
                __instance.ignoreProjectileCollisions = true;
                _passes.Add(__instance);
            }
            int number = key & 0xFF;
            if (__instance.parentEntity == null)
            {
                NoteWay(__instance);
                if (!_endsBack || number != MiddleArrow || _taken) return;
                _taken = true;
                __instance.ForceProjectileToReturn();
            }
            else if (number == MiddleArrow && !NetManager.IsHost && !_taken)
            {
                _taken = true;
                Diagnostics.SyncRecorder.StepApart("the middle arrow is taken by a blade");
                __instance.ForceProjectileToReturn(); // as a blade does (NegateProjectiles)
            }
        }

        // Also as it ends: both words of the host can be carried out in one frame here, flash and sound and then its end, before the arrow has made a step
        // (2026-12-29_02-57-07, 170.5 s).
        private static void NoteWay(WindArcherChargedArrow __instance)
        {
            if (!_notesBack || __instance.parentEntity != null || !(ArrowEnds.KeyOf(__instance) is int key) || key == 0) return;
            int number = key & 0xFF;
            _back[number] = __instance.moveVector;
            Vector2 at = __instance.transform.position;
            if (!_backFrom.TryGetValue(number, out var from)) _backFrom[number] = from = at;
            if (number == MiddleArrow) _backFar = Mathf.Max(_backFar, Vector2.Distance(from, at));
        }

        private static string BackNow() => _back.Count == 0 ? "none" : string.Join("/", _back.Select(b => b.Key + ":" + Exact(b.Value.x) + ":" + Exact(b.Value.y)).ToArray());

        private IEnumerator TryGaleBack(string name, bool ends = false)
        {
            yield return MeetBoss(name, "AirBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            var gale = typeof(AirBoss.AirBossGaleBlastState);
            string state = StateOf(boss, gale);
            bool ready = false, free = false;
            yield return Until(AttackSec, () => MayBegin(boss, gale));
            KeepStill(boss, true); // until it begins
            StandAt(boss, boss.stageCenter); // as in TryGale: the shield and the wizards need 7 units before him
            Vector2 way = GaleWay.normalized, from = boss.attackOriginTrans.position, at = from + ShieldAhead * way;
            Order(LeaveArm, Back, Exact(at.x), Exact(at.y));
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            NoteBack(true);
            _endsBack = ends;
            _quiet = true;
            HostPlaces.Put(Wizard(0), from + (ShieldAhead + WizardsBehind) * way);
            HostPlaces.Put(Wizard(Guest), from + (ShieldAhead + WizardsBehind + 1f) * way);
            var shield = Shield(at);
            yield return Wait(ShownSec); // it opens first
            free = MayBegin(boss, gale);
            KeepStill(boss, false);
            if (ready && free && state != "" && boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(state, true);
            // The arrows were made within the shield, 3 units from him, and it caught two of the seven, not the middle one (2026-12-28_10-19-07). So it goes before
            // them, as soon as it is known where they will be: that is a wind-up earlier.
            GaleBlast? fan = null;
            yield return Until(AttackSec, () => (fan = SceneThings.One<GaleBlast>()) != null);
            if (fan != null && shield != null)
            {
                float radius = Edge(shield).radius * Mathf.Abs(Edge(shield).transform.lossyScale.x);
                shield.transform.position = (Vector2)fan.transform.position + (ArrowsAhead + radius + ClearOfArrows) * fan.atkVector.normalized;
            }
            yield return Until(AttackSec, () => _back.Count > 0);
            yield return Wait(ShownSec + ShownSec);
            if (shield != null) UnityEngine.Object.Destroy(shield.gameObject);
            string here = BackNow();
            float far = _backFar;
            _quiet = false;
            NoteBack(false);
            Order(LeaveSay, Back);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            var ours = here.Split('/').Select(p => p.Split(':')).Where(p => p.Length == 3).ToList();
            var its = there.Split('/').Select(p => p.Split(':')).Where(p => p.Length == 3).ToList();
            bool same = ours.Count > 0 && ours.Select(p => p[0]).SequenceEqual(its.Select(p => p[0]));
            float apart = same ? ours.Select((p, i) => Vector2.Angle(new Vector2(Number(p[1]), Number(p[2])), new Vector2(Number(its[i][1]), Number(its[i][2])))).Max() : -1f;
            bool middle = ours.Exists(p => p[0] == MiddleArrow.ToString());
            float itsFar = there.Split('/').Where(p => p.StartsWith(Far, StringComparison.Ordinal)).Select(p => Number(p.Substring(Far.Length))).FirstOrDefault();
            if (ends)
            {
                Tell(name, middle && its.Exists(p => p[0] == MiddleArrow.ToString()) && there.Contains(ByWord) && _fault == "", $"arrows thrown back on the host {here}, the middle one ended there; on the guest {(there == "" ? "not told" : there)}{(_fault == "" ? "" : ", error: " + _fault)}");
                yield break;
            }
            Tell(name, same && middle && apart <= SameWay && far >= FarBack && itsFar >= FarBack && _fault == "",
                $"arrows thrown back: on the host {here}, on the guest {(there == "" ? "not told" : there)}, their ways at most {(same ? Text(apart) : "?")} degrees apart{(middle ? "" : ", not the middle one")}; the middle one flew on for {Text(far)} / {Text(itsFar)} units, must be {Text(FarBack)} at least{(far < FarBack ? ": the host's did not, so that is not tested" : "")} {_fault}");
        }

        // What the last boss's chaos attacks do after a touch.
        private struct StormCase
        {
            public string Name;
            public Type State;
            public bool Balls;
            public bool Small; // a small ball beside one that flies touches somebody
            public bool Hunt;  // the ways of the small ones that hunt whom their big one has touched. The ring of the guest's is a quarter further round then, as if its frames had been others
            public bool Later; // one of the first pair touches as he makes the third, and the guest's boss is late: he still holds the second then
            public bool Hunters; // one of the small ones that hunt touches both wizards, one after the other
            public bool Beside;  // or only one, where the next of them stands
            public bool Beams;
            public bool First; // of the beams the first one touches
            public bool Erasers;
            public bool Swords;
            public int Untouched; // so often it strikes if it touches nobody. 0: as often, and which one it was tells
        }

        private static readonly StormCase[] StormCases =
        {
            new StormCase { Name = "FinalBoss-cluster-touched", State = typeof(FinalBoss.FinalBossSuperClusterState), Untouched = 8 },
            new StormCase { Name = "FinalBoss-storm-touched", State = typeof(FinalBoss.FinalBossChaosGrabState), Untouched = 8 },
            new StormCase { Name = "FinalBoss-beam-touched", State = typeof(FinalBoss.FinalBossSuperBeamState), Beams = true },
            new StormCase { Name = "FinalBoss-first-beam-touched", State = typeof(FinalBoss.FinalBossSuperBeamState), Beams = true, First = true },
            new StormCase { Name = "FinalBoss-erasers-touched", State = typeof(FinalBoss.FinalBossSuperEraserState), Erasers = true },
            new StormCase { Name = "FinalBoss-swords-touched", State = typeof(FinalBoss.FinalBossSuperSpearState), Swords = true },
            new StormCase { Name = "FinalBoss-balls-touched", State = typeof(FinalBoss.FinalBossChaosBallState), Balls = true },
            new StormCase { Name = "FinalBoss-small-ball-touched", State = typeof(FinalBoss.FinalBossChaosBallState), Balls = true, Small = true },
            new StormCase { Name = "FinalBoss-ball-touched-later", State = typeof(FinalBoss.FinalBossChaosBallState), Balls = true, Later = true },
            // Without the fix (AttackTouchSync.cs, no patch HuntFromTheMiddle): tens of degrees apart
            new StormCase { Name = "FinalBoss-hunter-touches-two", State = typeof(FinalBoss.FinalBossChaosBallState), Balls = true, Hunters = true },
            new StormCase { Name = "FinalBoss-hunter-beside-another", State = typeof(FinalBoss.FinalBossChaosBallState), Balls = true, Hunters = true, Beside = true },
            new StormCase { Name = "FinalBoss-ball-sends-hunters", State = typeof(FinalBoss.FinalBossChaosBallState), Balls = true, Hunt = true },
        };
        private const string Storms = "storms";
        private const int BallsAtOnce = 2;
        private const float MostAside = 2f; // the copy of the boss stands up to 0.7 aside, and a step of the ball is 0.4
        private const float BeamHeldSec = 0.2f, NextBeamSec = 0.25f, NextBeamAway = 1.2f;
        private static bool _firstBeam;
        private const float FirstEraserOut = 1.5f, NextEraserOut = 3.5f; // how far each has flown as it touches
        private const string NextLane = "1", SentOn = "sent on"; // the middle one is 0
        private static bool _stormErasers, _middleTook;
        private const int SwordsOfOne = 3;
        private const float SwordOut = 1.5f; // how far they have flown as they touch
        private const string SwordsStick = "0 in 1/2 in 0";
        private static bool _stormSwords;
        private static readonly List<ChaosSwordProjectile> _thrown = new List<ChaosSwordProjectile>(); // as he makes them
        private static Vector2 _thrownFrom;
        private static readonly List<ChaosEraser> _erasers = new List<ChaosEraser>(); // of his row, as he makes them
        private static readonly List<Vector2> _eraserFrom = new List<Vector2>();
        private static readonly List<string> _took = new List<string>(); // which ones took a wizard
        private static int _bigTouched; // small balls that hunt somebody, because their big one has touched
        private static bool _stormSmall, _stormLater, _stormHunt;
        private static readonly List<Vector2> _huntWays = new List<Vector2>();
        private const int HuntersNeeded = 3;
        private const float HunterAbove = 3f, HunterApart = 0.6f, HuntersStandSec = 0.1f;
        private static bool _stormHunters, _hunterBeside, _hunterTouched;
        private static readonly List<ChaosBall> _hunters = new List<ChaosBall>(); // as their big one sends them off
        private static Vector2 _huntersAt;
        private const float NextTouchSec = 0.1f;
        private static ChaosBall? _hunterStays; // host: it has touched one wizard and is to touch the other
        private static float _hunterTouchedAt;
        private static float _huntersStand; // since when enough of them do
        private static float _ringWas; // how far from the big ball the nearest of its small ones stood as it touched
        private const float ARing = 0.1f;
        private static readonly HashSet<ChaosBall> _flew = new HashSet<ChaosBall>();
        private static readonly Dictionary<ChaosBall, Vector2> _ballAt = new Dictionary<ChaosBall, Vector2>(); // big ones that fly, in their last update
        private static readonly Dictionary<ChaosBall, float> _ballPicture = new Dictionary<ChaosBall, float>(); // the longest picture (s) in which each flew
        private static float _ballJumped = -1f; // how far from there one touched somebody at most, -1: none did
        private static bool _storm, _stormBalls, _stormTouched, _stormLate;
        private static readonly Dictionary<Component, int> _blows = new Dictionary<Component, int>(); // of each pillar and circle
        private static readonly List<Component> _met = new List<Component>();
        private static readonly List<ChaosBall> _bigBalls = new List<ChaosBall>();
        private static readonly HashSet<ChaosBall> _sentOff = new HashSet<ChaosBall>();
        private static readonly List<Vector2> _sentWays = new List<Vector2>();
        private static readonly List<Vector2> _laterWays = new List<Vector2>(); // of the first ball that flew to its end
        private static readonly HashSet<Component> _stoodBefore = new HashSet<Component>(); // host: of such an attack before
        private static Type? _stormOf; // what that attack is made of
        private static readonly HashSet<ChaosBall> _older = new HashSet<ChaosBall>(); // of an attack that he made by himself before
        private const int SmallOfOne = 5;
        private static int _sentAgain, _sentFrame;

        private static void StormBegins(int index)
        {
            StormOver();
            _storm = true;
            _stormBalls = StormCases[index].Balls;
            // He had made a wave of pillars by himself just before. One of them touched in place of the second beam, and the guest had begun to count after its first blow: 7 and 6
            // (attack-meets-4 2026-12-30_15-44-35, 175.3 s).
            _stormOf = StormCases[index].Beams ? typeof(ChaosBeam) : StormCases[index].State == typeof(FinalBoss.FinalBossSuperClusterState) ? typeof(ChaosPillar) : typeof(ChaosCircle);
            if (NetManager.IsHost)
            {
                foreach (var one in SceneThings.All<ChaosBeam>()) _stoodBefore.Add(one);
                foreach (var one in SceneThings.All<ChaosPillar>()) _stoodBefore.Add(one);
                foreach (var one in SceneThings.All<ChaosCircle>()) _stoodBefore.Add(one);
            }
            _firstBeam = StormCases[index].First;
            _stormSmall = StormCases[index].Small;
            _stormLater = StormCases[index].Later;
            _stormHunt = StormCases[index].Hunt;
            _stormHunters = StormCases[index].Hunters;
            _hunterBeside = StormCases[index].Beside;
            _stormErasers = StormCases[index].Erasers;
            _stormSwords = StormCases[index].Swords;
            if (_stormBalls) foreach (var ball in SceneThings.All<ChaosBall>()) _older.Add(ball);
            if (NetManager.IsHost) return;
            bool late = StormCases[index].Beams || _stormErasers || _stormSwords;
            EnemyStateSync.HoldsFor = late ? BeamHeldSec : HeldSec;
            // So much later than a copy ever is by itself: the last boss's orbs too (LaserOrb, 2026-12-28_12-19-07, 702.5 s).
            if (late) Diagnostics.SyncRecorder.StatesLate(BeamHeldSec, _stormLate = true);
            EnemyStateSync.HoldsStates = !_stormBalls || _stormLater; // these come late enough by themselves, and the second pair must be here
        }

        private static void StormOver()
        {
            if (_stormLate) Diagnostics.SyncRecorder.StatesLate(BeamHeldSec, _stormLate = false);
            _stormErasers = _middleTook = _stormSwords = false;
            _thrown.Clear();
            _erasers.Clear();
            _eraserFrom.Clear();
            _took.Clear();
            _storm = _stormBalls = _stormTouched = _firstBeam = _stormSmall = _stormLater = _stormHunt = false;
            _huntWays.Clear();
            _stormHunters = _hunterBeside = _hunterTouched = false;
            _hunters.Clear();
            _huntersStand = 0f;
            _hunterStays = null;
            _ringWas = 0f;
            _flew.Clear();
            _ballAt.Clear();
            _ballPicture.Clear();
            _ballJumped = -1f;
            _bigTouched = 0;
            _blows.Clear();
            _met.Clear();
            _bigBalls.Clear();
            _sentOff.Clear();
            _sentWays.Clear();
            _laterWays.Clear();
            _older.Clear();
            _stoodBefore.Clear();
            _stormOf = null;
            _sentAgain = 0;
            _sentFrame = -1;
        }

        private static void TouchedBy(Attack attack, int slot)
        {
            var wizard = Wizard(slot);
            attack.AnnounceCollisionEvent(wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard);
        }

        private static void PillarStrikes(ChaosPillar __instance, Attack ___attack, bool ___readyComplete, bool ___attackComplete, bool ___targetHit, int ___hitStopwatchID)
        {
            if (___readyComplete) BlowBy(__instance, ___attack, ___attackComplete, ___targetHit, ___hitStopwatchID);
        }

        private static void CircleStrikes(ChaosCircle __instance, Attack ___attack, bool ___attackComplete, bool ___targetHit, int ___hitStopwatchID) =>
            BlowBy(__instance, ___attack, ___attackComplete, ___targetHit, ___hitStopwatchID);

        private static void BeamStrikes(ChaosBeam __instance, Attack ___attack, bool ___beamActive, bool ___targetHit, int ___hitStopwatchID) =>
            BlowBy(__instance, ___attack, !___beamActive, ___targetHit, ___hitStopwatchID);

        private static void EraserMade(ChaosEraser ___currentCE)
        {
            if (!_stormErasers) return;
            _erasers.Add(___currentCE);
            _eraserFrom.Add(___currentCE.transform.position);
            EraserTouchesNobody(___currentCE);
        }

        // Host: an eraser takes only whom the test says.
        private static void EraserTouchesNobody(ChaosEraser eraser)
        {
            if (!NetManager.IsHost) return;
            foreach (var one in eraser.attackBox.GetComponents<Collider2D>()) one.enabled = false;
        }

        // Host, before each step: the middle one takes the guest's wizard, and a little later the one beside it the host's.
        private static void EraserFlies(ChaosEraser __instance, bool ___targetHit)
        {
            if (!_stormErasers || !NetManager.IsHost || ___targetHit) return;
            EraserTouchesNobody(__instance);
            int lane = _erasers.IndexOf(__instance);
            if (_stormTouched || lane != (_middleTook ? 1 : 0)) return;
            if (Vector2.Distance(_eraserFrom[lane], __instance.transform.position) < (_middleTook ? NextEraserOut : FirstEraserOut)) return;
            if (_middleTook) _stormTouched = true;
            _middleTook = true;
            TouchedBy(__instance.attackBox, lane == 0 ? Guest : 0);
        }

        private static void SwordThrown(ChaosSwordProjectile ___currentCS)
        {
            if (!_stormSwords || _thrown.Count == SwordsOfOne) return;
            _thrown.Add(___currentCS);
            _thrownFrom = ___currentCS.transform.position;
            SwordTouchesNobody(___currentCS);
        }

        private static void SwordTouchesNobody(ChaosSwordProjectile sword)
        {
            if (!NetManager.IsHost) return;
            foreach (var one in sword.attackBox.GetComponents<Collider2D>()) one.enabled = false;
        }

        // Host, as the third has flown so far: the first is put to where the third is and sticks in the guest's wizard, and then the third in the host's.
        private static void SwordsFly()
        {
            if (!_stormSwords || !NetManager.IsHost || _stormTouched || _thrown.Count < SwordsOfOne || _thrown.Exists(s => s == null)) return;
            var last = _thrown[SwordsOfOne - 1];
            if (Vector2.Distance(_thrownFrom, last.transform.position) < SwordOut) return;
            _stormTouched = true;
            Diagnostics.SyncRecorder.StepApart("the first thrown sword is put to where the third flies");
            _thrown[0].transform.position = last.transform.position;
            TouchedBy(_thrown[0].attackBox, Guest);
            TouchedBy(last.attackBox, 0);
        }

        private static void SwordStuck(ChaosSwordProjectile __instance, Entity __0, bool ___targetHit, bool __state)
        {
            if (!_stormSwords || __state || !___targetHit || !(__0 is Player wizard)) return;
            int which = _thrown.IndexOf(__instance);
            if (which >= 0) _took.Add(which + " in " + wizard.playerID);
        }

        // On both screens: once a small ball has set off at the wizard it stands still above him, each a step higher than the one before. On the host they touch only whom the test says.
        private static void HunterStands(ChaosBall __instance)
        {
            int which = _stormHunters ? _hunters.IndexOf(__instance) : -1;
            if (which < 0) return;
            if (NetManager.IsHost)
                foreach (var one in __instance.attackBox.GetComponents<Collider2D>()) one.enabled = false;
            if (!__instance.homingStarted) return;
            __instance.moveSpeed = 0.01f;
            Vector2 place = _huntersAt + (HunterAbove + HunterApart * which) * Vector2.up;
            __instance.rigidbody2D.position = place;
            __instance.transform.position = place;
        }

        // Host, as enough of them stand there.
        private static void HunterTouches()
        {
            if (!_stormHunters || !NetManager.IsHost || _hunterTouched) return;
            if (_hunterStays is object)
            {
                if (_hunterStays == null || Time.time - _hunterTouchedAt < NextTouchSec) return;
                _hunterTouched = true;
                TouchedBy(_hunterStays.attackBox, 0);
                return;
            }
            var stand = _hunters.Where(h => h != null && h.homingStarted).ToList();
            if (stand.Count < HuntersNeeded) return;
            if (_huntersStand == 0f) _huntersStand = Time.time;
            if (Time.time - _huntersStand < HuntersStandSec) return;
            if (_hunterBeside)
            {
                Diagnostics.SyncRecorder.StepApart("a small chaos ball is put to where the next one stands");
                stand[0].transform.position = stand[1].transform.position;
            }
            TouchedBy(stand[0].attackBox, Guest);
            _hunterTouched = _hunterBeside;
            if (_hunterBeside) return;
            stand[0].flagForReset = false; // it ends with its second touch
            _hunterStays = stand[0];
            _hunterTouchedAt = Time.time;
        }

        private static void WhetherItEnds(Projectile __instance, out bool __state) => __state = __instance.flagForReset;

        // A small ball has no OnTargetHit, only the big one listens there. It ends as any shot does.
        private static void HunterTook(Projectile __instance, bool __state)
        {
            int which = _stormHunters && !__state && __instance.flagForReset && __instance is ChaosBall ball ? _hunters.IndexOf(ball) : -1;
            if (which >= 0 && !_took.Contains(which.ToString())) _took.Add(which.ToString());
        }

        private static void WhetherItHadTaken(bool ___targetHit, out bool __state) => __state = ___targetHit;

        private static void EraserTook(ChaosEraser __instance, bool ___targetHit, bool __state)
        {
            if (!_stormErasers || __state || !___targetHit) return;
            int lane = _erasers.IndexOf(__instance);
            _took.Add(lane < 0 ? SentOn : lane.ToString());
        }

        // Host: a beam touches only whom the test says.
        private static void BeamTouchesNobody(BoxCollider2D ___attackCollider)
        {
            if (_storm && NetManager.IsHost) ___attackCollider.enabled = false;
        }

        // Before each step: the host's first one touches after its first blow, of the beams the second.
        private static void BlowBy(Component one, Attack attack, bool over, bool met, int clock)
        {
            // With the balls, a pillar of the wave that he had made by himself just before was taken for the one that touches, and no ball touched (2026-12-28_23-57-00).
            if (!_storm || _stormBalls || one.GetType() != _stormOf || _stoodBefore.Contains(one) || over || attack.atkInfo?.skillCategory?.Contains("Player") != false) return;
            _blows.TryGetValue(one, out int blows);
            if (blows == 1 && !met && NetManager.IsHost && !_stormTouched && (!(one is ChaosBeam) || (_blows.Keys.First("a blow of the storm") == one) == _firstBeam))
            {
                _stormTouched = met = true;
                TouchedBy(attack, Guest);
                clock = one is ChaosPillar pillar ? pillar.hitStopwatchID : one is ChaosCircle circle ? circle.hitStopwatchID : ((ChaosBeam)one).hitStopwatchID;
            }
            if (met && !_met.Contains(one)) _met.Add(one);
            if (ChaosStopwatch.GetRemainingCharges(clock) > 0) _blows[one] = blows + 1;
        }

        // Host: the first of the second pair comes to its first update, and one of the first pair, which flies since a frame ago, touches both wizards.
        private static void BallGoes(ChaosBall __instance, bool ___isMain, bool ___isSubBall)
        {
            if (!_stormBalls || !___isMain || ___isSubBall || _older.Contains(__instance)) return;
            if (__instance.moveSpeed > 1f) // in his hands it has none
            {
                _flew.Add(__instance);
                _ballPicture.TryGetValue(__instance, out float longest);
                _ballPicture[__instance] = Mathf.Max(longest, Time.deltaTime);
                _ballAt[__instance] = __instance.transform.position;
            }
            if (_bigBalls.Contains(__instance)) return;
            _bigBalls.Add(__instance);
            if (!NetManager.IsHost || _stormTouched || _bigBalls.Count != (_stormLater ? 2 : 1) * BallsAtOnce + 1 || _bigBalls[0] == null) return;
            if (_stormSmall)
            {
                // The one that is least beside the way of the big one.
                Vector2 way = _bigBalls[0].moveVector.normalized;
                var small = _bigBalls[0].subProjList?.Where(s => s != null)
                    .OrderBy(s => Mathf.Abs(Vector2.Dot(s.transform.position - _bigBalls[0].transform.position, new Vector2(-way.y, way.x)))).FirstOrDefault();
                if (small == null) return;
                _stormTouched = true;
                TouchedBy(small.attackBox, Guest);
                return;
            }
            _stormTouched = true;
            TouchedBy(_bigBalls[0].attackBox, Guest);
            TouchedBy(_bigBalls[0].attackBox, 0);
        }

        // The host's word puts it to where the host's touched. Nobody must see it leap there: it has to have flown there by itself first.
        private static void BallTouches(ChaosBall __instance, bool ___targetHit)
        {
            if (___targetHit || !_ballAt.TryGetValue(__instance, out var last)) return;
            _ballPicture.TryGetValue(__instance, out float longest);
            longest = Mathf.Max(longest, Time.deltaTime); // the word can be read in the long picture itself, before the ball's own update
            Vector2 leap = (Vector2)__instance.transform.position - last, way = __instance.moveVector.normalized;
            float counted = BallLeap.Counted(leap.x, leap.y, way.x, way.y, __instance.moveSpeed, longest);
            _ballJumped = Mathf.Max(_ballJumped, counted);
            Plugin.Log.LogInfo($"[AUTOTEST] note the ball that touched was put {leap.magnitude:F1} units off ({Vector2.Dot(leap, way):F1} along its way); longest picture {longest * 1000f:F0} ms, "
                + $"speed {__instance.moveSpeed:F0}, counted {counted:F1} of {MostAside:F0}");
        }

        // Before the mod has its say.
        private static void RingTurned(ChaosBall __instance, bool ___targetHit)
        {
            if (!_stormHunt || ___targetHit || _huntWays.Count > 0 || _older.Contains(__instance) || !(__instance.subProjList is List<ChaosBall> small) || small.Count == 0) return;
            Vector3 middle = __instance.transform.position;
            _ringWas = small.Where(one => one != null).Select(one => Vector2.Distance(one.transform.position, middle)).DefaultIfEmpty(0f).Min();
            if (NetManager.IsHost) return;
            Diagnostics.SyncRecorder.StepApart("the ring of small chaos balls is a quarter further round");
            foreach (var one in small)
                if (one != null) one.transform.position = middle + Quaternion.Euler(0f, 0f, 90f) * (one.transform.position - middle);
        }

        // Those of the pair that he still had in his hands go in one frame. Those of the ball that flew beside the one that touched go later, from where it ends.
        private static void SentOff(ChaosBall __instance, bool __4, Vector2 ___moveVector)
        {
            if (_stormBalls && __4 && !_older.Contains(__instance)) _bigTouched++;
            if (_stormHunters && __4 && !_older.Contains(__instance) && _hunters.Count < SmallOfOne)
            {
                if (_hunters.Count == 0)
                {
                    _huntersAt = Wizard(Guest).transform.position;
                    Diagnostics.SyncRecorder.StepApart("the small chaos balls that hunt stand still");
                }
                _hunters.Add(__instance);
            }
            if (_stormHunt && __4 && !_older.Contains(__instance) && _huntWays.Count < SmallOfOne) _huntWays.Add(___moveVector);
            if (!_stormBalls || __4 || _older.Contains(__instance)) return;
            if (!_sentOff.Add(__instance)) _sentAgain++;
            if (_sentFrame < 0) _sentFrame = Time.frameCount;
            if (_sentFrame == Time.frameCount) _sentWays.Add(___moveVector);
            else if (_laterWays.Count < SmallOfOne) _laterWays.Add(___moveVector);
        }

        private static string StormNow() => _stormErasers || _stormSwords || _stormHunters ? _took.Count == 0 ? "none" : string.Join("/", _took.ToArray()) : _stormHunt ? Text(_ringWas) + ";" + Ways(_huntWays) : _stormLater ? _flew.Count + (_ballJumped < 0f ? " none touched" : _ballJumped > MostAside ? " aside" : "") : _stormSmall ? _bigTouched + " " + _laterWays.Count : _stormBalls
            ? _sentAgain + "/" + Ways(_sentWays) + ";" + Ways(_laterWays)
            : _met.Count == 0 ? "none" : string.Join("/", _met.Select(one => _blows.TryGetValue(one, out int blows) ? blows.ToString() : "0").ToArray());

        private static string Ways(List<Vector2> ways) => string.Join("/", ways.Select(w => Exact(w.x) + ":" + Exact(w.y)).ToArray());

        // The most that two rows of ways lie apart, in degrees. -1: not as many on both screens, or none.
        private static float MostApart(string[] ours, string[] its) =>
            ours.Length > 0 && ours[0] != "" && ours.Length == its.Length ? ours.Select((way, i) => Vector2.Angle(WayOf(way), WayOf(its[i]))).Max() : -1f;

        private IEnumerator TryStorm(int index)
        {
            var one = StormCases[index];
            yield return MeetBoss(one.Name, "FinalBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, one.State);
            bool ready = false, free = false;
            yield return Until(AttackSec, () => MayBegin(boss, one.State));
            KeepStill(boss, true); // until it begins
            Order(LeaveArm, Storms, index.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            yield return Until(LimitSec, () => free = MayBegin(boss, one.State) && IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            KeepStill(boss, false);
            StormBegins(index);
            _quiet = true;
            if (one.Balls || one.Erasers) ((Boss.BossUltimateState)boss.fsm.GetState(state)).queueUltimate = true;
            if (ready && free && state != "" && boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(state, true);
            if (one.Beams)
            {
                yield return Wait(NextBeamSec);
                boss.transform.position += NextBeamAway * Vector3.up;
                boss.fsm.ChangeState(state, true);
            }
            yield return Until(AttackSec, () =>
            {
                SwordsFly();
                return _stormTouched;
            });
            if (one.Hunters) yield return Until(AttackSec, () =>
            {
                HunterTouches();
                return _hunterTouched;
            });
            else if (one.Balls && !one.Later) yield return Until(AttackSec, () => _laterWays.Count >= SmallOfOne);
            yield return Wait(ShownSec + ShownSec); // a second of blows, and the guest is a little behind
            bool touched = _stormTouched && (!one.Hunters || _hunterTouched);
            string here = StormNow();
            _quiet = false;
            StormOver();
            Order(LeaveSay, Storms);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            if (one.Small)
            {
                // The big balls touch nobody here, so all of them fly to their end.
                Tell(one.Name, touched && here.StartsWith("0 ", StringComparison.Ordinal) && there.StartsWith("0 ", StringComparison.Ordinal) && _fault == "",
                    (touched ? "" : "nothing was tested: ") + $"small balls that hunt because a big one touched, and those of balls that flew to their end: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
                yield break;
            }
            if (one.Hunt)
            {
                string[] ringHere = here.Split(';'), ringThere = (there + ";").Split(';');
                string[] hunters = ringHere[1].Split('/'), itsHunters = ringThere[1].Split('/');
                float hunt = MostApart(hunters, itsHunters);
                bool stood = touched && Number(ringHere[0]) >= ARing && ringThere[0] != "" && Number(ringThere[0]) >= ARing && hunters.Length == SmallOfOne;
                Tell(one.Name, stood && hunt >= 0f && hunt <= SameWayMoving && _fault == "",
                    (stood ? "" : "nothing was tested: no ring stood around the ball that touched; ") + $"small balls that hunt whom the big one touched: on the host {hunters.Length}, on the guest {itsHunters.Length}, "
                    + $"at most {(hunt < 0f ? "?" : Text(hunt))} degrees apart, limit {Text(SameWayMoving)}; the nearest of the ring at {ringHere[0]} / {(ringThere[0] == "" ? "?" : ringThere[0])} units {_fault}");
                yield break;
            }
            if (one.Hunters)
            {
                bool tested = touched && here.Length == 1; // one of them, by its place in the row
                Tell(one.Name, tested && there == here && _fault == "",
                    (tested ? "" : "nothing was tested: ") + $"small balls that hunt and ended at a wizard, by their place in the row: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
                yield break;
            }
            if (one.Later)
            {
                Tell(one.Name, touched && here == (2 * BallsAtOnce).ToString() && there == here && _fault == "",
                    (touched ? "" : "nothing was tested: ") + $"big balls that flew: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
                yield break;
            }
            if (one.Swords)
            {
                Tell(one.Name, touched && here == SwordsStick && there == here && _fault == "",
                    (touched && here == SwordsStick ? "" : "nothing was tested: ") + $"his thrown swords, and in whom each sticks: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
                yield break;
            }
            if (one.Erasers)
            {
                Tell(one.Name, touched && here == "0/" + NextLane && there == here && _fault == "",
                    (touched && here == "0/" + NextLane ? "" : "nothing was tested: ") + $"erasers of his row that took a wizard, 0 the middle one: on the host {here}, on the guest {(there == "" ? "not told" : there)} {_fault}");
                yield break;
            }
            if (!one.Balls)
            {
                Tell(one.Name, touched && here == there && here != "none" && here != one.Untouched.ToString() && _fault == "",
                    $"blows of the one that touched: on the host {here}, on the guest {(there == "" ? "not told" : there)}, of one that touches nobody {(one.Untouched == 0 ? "as many" : one.Untouched.ToString())} {_fault}");
                yield break;
            }
            string[] ourRows = here.Split(';'), itsRows = (there + ";").Split(';');
            string[] ours = ourRows[0].Split('/'), its = itsRows[0].Split('/');
            float apart = touched ? MostApart(ours.Skip(1).ToArray(), its.Skip(1).ToArray()) : -1f, later = MostApart(ourRows[1].Split('/'), itsRows[1].Split('/'));
            Tell(one.Name, apart >= 0f && apart <= SameWayMoving && later >= 0f && later <= SameWayMoving && ours[0] == "0" && its[0] == "0" && _fault == "",
                $"small balls sent off: on the host {ours.Length - 1}, on the guest {its.Length - 1}, at most {(apart < 0f ? "?" : Text(apart))} degrees apart; of the first ball that flew to its end {(later < 0f ? "?" : Text(later))}; sent off again {ours[0]} / {its[0]} {_fault}");
        }

        private static Vector2 WayOf(string said)
        {
            string[] parts = said.Split(':');
            return parts.Length == 2 ? new Vector2(Number(parts[0]), Number(parts[1])) : Vector2.zero;
        }

        private static string SwirlsNow() => string.Join("/", _swirls.Skip(1).Select(n => n.ToString()).ToArray());

        private static int[] Numbers(string said) => said.Split(' ').Select(int.Parse).ToArray();

        // Twice: the first leaves behind what the second would go on with.
        private IEnumerator DrumTwice(Boss boss)
        {
            string drum = StateOf(boss, Drum);
            for (int i = 1; i <= 2; i++)
            {
                yield return Until(DrumSec, () => EnemyKept.Rests(boss));
                int before = _strikes;
                boss.transform.position += AwayUnits * Vector3.down;
                if (boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(drum, true);
                yield return Until(DrumSec, () => _strikes > before && boss.fsm.currentStateName != drum);
            }
        }

        private const float LieSec = 2f;          // so long he has to drum on at nobody: four strokes and more
        private const float StrokeEverywhereSec = 0.25f; // a fall slows the game down: one just before the stroke of the guest's copy kept that back for 0.7 s (trial of 2026-12-29 21:25)

        private IEnumerator DrumWithNobody(Boss boss)
        {
            string drum = StateOf(boss, Drum);
            yield return Until(DrumSec, () => EnemyKept.Rests(boss));
            int slots = GameController.activePlayers.Length;
            for (int slot = 0; slot < slots; slot++) FoundRelic.Give(slot, ResurrectRing.staticID);
            yield return Wait(ShownSec);
            if (boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(drum, true);
            yield return Until(DrumSec, () => _strikes > 0);
            yield return Wait(StrokeEverywhereSec);
            bool drums = boss.fsm.currentStateName == drum;
            for (int slot = 0; slot < slots; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                wizard.health.CurrentHealthValue = 0;
                if (!wizard.IsDead) wizard.fsm.ChangeState("Dead", false);
            }
            float fell = Time.time;
            // The rings wait for a press that nobody makes: all lie there until the next room.
            yield return Until(DrumSec, () => boss.fsm.currentStateName != drum);
            float drummed = Time.time - fell;
            if (!drums || drummed < LieSec || !EnemyTarget.NobodyStands())
                _fault += $" he drummed for {Text(drums ? drummed : 0f)} s after they fell, {(EnemyTarget.NobodyStands() ? "nobody" : "somebody")} stood at the end: it proves nothing";
        }

        private IEnumerator LeaveOutTheDash(Boss boss)
        {
            var last = (FinalBoss)boss;
            var dash = (Enemy.SkillState)boss.fsm.GetState(DashState);
            yield return Until(DrumSec, () => MayBegin(boss, LastDash));
            _strikes = _early = _left = 0;
            dash.usePowerUpEffect = true; // as after any dash of his: then a message tells of it
            dash.disablePowerUpEffect = false;
            last.nextSkillRange = NearEnough;
            if (boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(DashState, true);
        }

        private static bool MayTouchByItself() => !_quiet;
        // Before their clock starts, which it does with this number.
        private const float BladesLate = 0.02f;
        private static bool _bladesLate;
        private static void BladeStarts(FrostStab __instance)
        {
            if (!_bladesLate) return;
            __instance.attackDelay += BladesLate;
            Diagnostics.SyncRecorder.StepApart("the ice blades swing late");
        }

        private static void PartMade(System.Reflection.MethodBase __originalMethod, bool __runOriginal)
        {
            if (_effect != null || !StepParts.IsPart(__originalMethod.DeclaringType, __originalMethod.Name, _madeIn ?? _partOf, _make)) return;
            if (__runOriginal) _parts++;
            else _passedOver++;
        }

        // A sound that is kept going (PlayIfNotPlaying) comes here once, as it starts. That method cannot be asked itself: it puts what it returns into its own
        // argument, so a postfix sees the same source twice and took every start for one that went on (0 / 0 in 2026-12-28_14-48-08, though both blobs were heard).
        private static void SoundPlayed(string __0)
        {
            if (_sound != null && __0 == _sound) _parts++;
            if (_hum != null && __0 == _hum) _hums++;
        }

        private static void EffectMade(ParticleEffect __instance)
        {
            if (_tookAt >= 0 && Time.frameCount - _tookAt <= 1 && __instance is SmallFireballExplosion) _blasts++;
            if (_effect != null && __instance.name.StartsWith(_effect, StringComparison.Ordinal)) _parts++;
        }

        private static int ShieldsLeft() => EnemyStrikes.Blasts + EnemyStateSync.Puppets.Where(one => one != null).Select(one => one.Entity).OfType<FlameKnight>()
            .Count(knight => knight != null && knight.movement.moveSpeedStat.modifiers.Any(mod => mod.ID == EnemyStrikes.ShieldState));

        private static void Lands(EarthMinion ___parent)
        {
            if (___parent.isEnemy) _landings++;
        }

        // Guest: the copy of a laser orb stays in the first frame of its attack until the number of the deadly blow is here, as the host's does until the blow.
        private static void KeepInFirstFrame()
        {
            foreach (var orb in LivingEnemies().OfType<LaserOrb>())
                if (orb.fsm?.currentState is LaserOrb.LaserOrbAttackState attack && EnemyStateSync.IdOf(orb.fsm)?.Beats is AttackBeats beats && LaserOrbs.Held == 0)
                    attack.firstFrame = !beats.WaitsForDeath(attack);
        }

        private static void DeathsLate(bool late, float sec = DoomedLate)
        {
            if (late != EnemyStateSync.DeathLate > 0f) Diagnostics.SyncRecorder.DeathsLate(sec, late);
            EnemyStateSync.DeathLate = late ? sec : 0f;
        }

        private static void PartsBegin(IState __instance)
        {
            if (__instance.GetType() != _partOf) return;
            if (!_addsUp || _parts == 0)
            {
                _parts = _passedOver = EnemyThrows.TakenBack = EnemyStrikes.TakenBack = EnemyStrikes.EchoesTakenBack = EnemyStrikes.Blasts = 0;
                GoneLook.StillThere.Clear();
            }
            _copyAttacks = true;
            _deafSince = Time.unscaledTime;
            EnemyStateSync.HoldsStates = false; // guest: only the attack is held late, not the fall
            if (_saysHeld) Diagnostics.SyncRecorder.NewsHeld(_saysHeld = false);
        }

        private static bool FallsNow(EarthMinion minion) => minion.fsm != null && minion.fsm.currentState is EarthMinion.EarthMinionAttackState leap && leap.fallStarted;

        private static bool IsAboutToLand(EarthMinion minion) =>
            FallsNow(minion) && minion.thrownItem.PercentComplete < 1f && (1f - minion.thrownItem.PercentComplete) * minion.thrownItem.baseFlightTime <= JustBefore;

        // Host: his fall lasts 10 to 44 ms, and here no message ever falls into it.
        private static bool MaySend() => _falls == null || _falls.fsm.currentStateName != DeadState;

        // Guest, a case with Late: from the copy's first part to its second it takes no news of enemies, as when they come late. So the part
        // that the host's never made is there for a frame, whatever the delay, and no longer than it can be in a game.
        // With First: from the beginning of the copy's attack until it has made its first part.
        private static bool _slowsWithDeath; // guest: the time all but stands from the word of the next death on

        // Guest: the first word of the death. The copy is behind and lacks its last parts.
        private static void DeathSlows(EnemyDeath __0)
        {
            if (!_slowsWithDeath || !(EnemyStateSync.EntityOf(__0.Id) is Entity copy) || copy.fsm?.currentState?.GetType() != _partOf) return;
            _slowsWithDeath = false;
            TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
        }

        private static bool MayHear()
        {
            bool hears = HearsNow();
            // Its game goes on and looks for news in every frame, only there is none. Without this the copy took it for a game that stands still (UnreadNews) and began nothing new, while this
            // waited for its first part: all of LongestWindup, and nothing was there to be taken back (attack-meets-3 2026-12-30_17-13-41, the six late steps).
            if (!hears) AttackBeats.News.Read(Time.realtimeSinceStartup);
            else if (_isDeaf && Time.unscaledTime - _deafSince >= LongestWindup) Plugin.Log.LogInfo($"[AUTOTEST] note the guest heard nothing for {LongestWindup:F1} s, and its copy did not make the part that this waits for");
            if (hears == _isDeaf) Diagnostics.SyncRecorder.NewsHeld(_isDeaf = !hears);
            return hears;
        }

        private static bool HearsNow()
        {
            if (_minionLate && _coffins)
            {
                if (_landsLate < 0f && SceneThings.All<Coffin>().Any(Leaps)) _landsLate = Time.unscaledTime;
                return _landsLate < 0f || _landings > 0 || Time.unscaledTime - _landsLate >= ComesDownWithin;
            }
            if (_minionLate && _landsLate < 0f && SceneThings.All<EarthMinion>().Any(m => m.isEnemy && FallsNow(m))) _landsLate = Time.unscaledTime;
            if (_landsLate >= 0f) return _landings > 0 || Time.unscaledTime - _landsLate >= LandsWithin;
            if (_hearsAfter > 0) return !_copyAttacks || _parts >= _hearsAfter || Time.unscaledTime - _deafSince >= LongestWindup;
            if (_hearsAfterFirst) return !_copyAttacks || _parts > 0 || _passedOver > 0 || Time.unscaledTime - _deafSince >= LongestWindup;
            if (!_hearsLate || _parts != 1)
            {
                _deafSince = Time.unscaledTime;
                return true;
            }
            return Time.unscaledTime - _deafSince >= MostLateSec;
        }

        private static void Reacts(System.Reflection.MethodBase __originalMethod, IState __instance)
        {
            if (_slow && __instance is BlobRoller.BlobRollState rolls && !rolls.rollStarted) return; // its winding up would go on and hide the bounce
            if (__originalMethod.DeclaringType == _kind) _reactions++;
        }

        private static void WindsUp(ThunderRogue.ThunderRogueLightningMoveState __instance, ref float ___delayTime)
        {
            _stood = __instance.parent.transform.position;
            if (!_late) return;
            Diagnostics.SyncRecorder.StepApart("the lightning move takes longer");
            ___delayTime += LongerSec;
        }

        private static void Strikes(ThunderRogue.ThunderRogueTeleStrikeState __instance) =>
            _struckOff = Vector2.Distance(_stood, __instance.parent.transform.position);

        // The word of the touch is kept back until after this. So the strike has met nobody here, and its line goes on to the end.
        private static void StruckOn(ThunderRogue.ThunderRogueTeleStrikeState __instance)
        {
            if (_late && EnemyStateSync.IdOf(__instance.parent.fsm) is EnemyNetId its) Diagnostics.SyncRecorder.StruckOn(its.Id);
        }

        // Also after a call that VortexSync refused: then there is none. A tornado without the vortex before it is wrong: the
        // vortex was never shown, and the boss's state breaks if the tornado is over before the wind-up.
        private static void Tornado(IState __instance)
        {
            if (_kind == Vortex && __instance is AirBoss.AirBossVortexState his && his.tornadoStarted && his.vortexStarted) _reactions++;
        }

        // The roll before the touch is told lasts longer than this on the host.
        private const float SlowerSec = 0.2f;
        private static void RollWindsUp(BlobRoller.BlobRollState __instance)
        {
            if (!_slow) return;
            __instance.windupStopwatchID = ChaosStopwatch.Begin(__instance.windupTime + SlowerSec);
            if (EnemyStateSync.IdOf(((Enemy.SkillState)__instance).parent.fsm) is EnemyNetId blob) Diagnostics.SyncRecorder.WindUpSlowed(blob.Id, SlowerSec);
        }

        private static bool _loses; // the next word of a vortex, on the guest
        private static bool HearsOfTheVortex()
        {
            if (!_loses) return true;
            Diagnostics.SyncRecorder.StepApart("the first word of the vortex is lost");
            return _loses = false;
        }

        private static void VortexWindsUp(IState __instance)
        {
            if (!_behind) return;
            Diagnostics.SyncRecorder.StepApart("the vortex winds up anew");
            ((Enemy.SkillState)__instance).windupStopwatchID = ChaosStopwatch.Begin(WindupSec);
        }

        private const string StrikeHeld = "the news waits for the end of the strike";

        // The news stays where it is for as long as the strike is not over here.
        private static bool MayShow(ref bool __result)
        {
            if (!_late) return true;
            foreach (var enemy in LivingEnemies())
                if (enemy.fsm?.currentState is ThunderRogue.ThunderRogueTeleStrikeState strike && strike.moveCompleted) return true;
            // The strike goes on, but the body follows the places of the host's, which is further already. So each of its later moves begins at its own goal, and a line without a length
            // has no tip at its end (attack-meets-3 2026-12-30_18-53-53, 28.5 s: the host's went from 0,-3.48 to -1,-4.49, the guest's stood there before it began).
            Diagnostics.SyncRecorder.StepApart(StrikeHeld, fewer: "cos/LightningTip");
            return __result = false;
        }

        private static bool Is(IState state, string field) => (bool)AccessTools.Field(state.GetType(), field).GetValue(state);

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            _home = Wizard(0).transform.position;
            if (!FindRoom())
            {
                Test.Fail("room", $"no free ground around {_home}");
                yield break;
            }
            for (int i = 0; i < Cases.Length; i++)
            {
                if (Cases[i].Room != null) continue;
                yield return Guarded(i, true);
                if (!Cases[i].OnlyHost) yield return Guarded(i, false);
            }
            for (int i = 0; i < InParts.Length; i++)
                if (InParts[i].Room == null) yield return Guarded(InParts[i].Name, TryParts(i));
            foreach (var one in AimedAt) yield return Guarded(NameOf(one), TryAim(one));
            yield return Guarded(LeapCase, TryLeap());
            foreach (var one in MinionsAim) yield return Guarded(one.Name, TryMinionAim(one));
            yield return Guarded(TwoLooksCase, TryTwoLooks());
            yield return Guarded(DecoyCase, TryDecoy());
            foreach (var one in ShootsAt) yield return Guarded(one.Name, TryShot(one));
            yield return Guarded(ShurikenCase, TryShurikens());
            yield return Guarded(TrapsCase, TryTraps());
            yield return Guarded(BoltOneCase, TryBolt(BoltOneCase, new[] { Guest }, 2));
            yield return Guarded(BoltTwoCase, TryBolt(BoltTwoCase, new[] { 0, Guest }, 1));
            yield return Guarded(BoltLateCase, TryBolt(BoltLateCase, new[] { Guest, 0 }, 1, late: true));
            yield return Guarded(MageWaveCase, TryHunt(MageWaveCase, false));
            yield return Guarded(WayCase, TryWaveWay());
            yield return Guarded(Strokes, TryStrokes(Strokes, "Rogue", typeof(Rogue.RogueAttackState), 2));
            yield return Guarded(Lifts, TryStrokes(Lifts, "EarthMage", typeof(EarthMage.EarthMageThrowBoulderState), 1));
            yield return Guarded(Unmade, TryUnmade());
            _fault = "";
            yield return Guarded(MinionCase, UntilMet(MinionCase, attempt => TryMinion(attempt, false)));
            _fault = "";
            yield return Guarded(MinionLateCase, UntilMet(MinionLateCase, attempt => TryMinion(attempt, true)));
            yield return Guarded(CoffinCase, UntilMet(CoffinCase, attempt => TryCoffin(attempt, false)));
            yield return Guarded(CoffinLateCase, UntilMet(CoffinLateCase, attempt => TryCoffin(attempt, true)));
            _fault = "";
            yield return Guarded(PartsCase, BlobParts());
            // Not both halves of a boss in a row: a room is loaded anew only from another one. The vortex stays in its room.
            foreach (bool hostTouches in new[] { true, false })
                for (int i = 0; i < Cases.Length; i++)
                    if (Cases[i].Room != null && (hostTouches || !Cases[i].OnlyHost)) yield return Guarded(i, hostTouches);
            yield return Guarded(WallsCase, TryWalls());
            yield return Guarded(BossWavesCase, TryHunt(BossWavesCase, true));
            yield return Guarded(ClapCase, TryClap());
            yield return Guarded(GaleCase, TryGale(), GaleWalls);
            yield return Guarded(BallsCase, TryLone(BallsCase, typeof(AirBoss.AirBossWindArrowBallState), false));
            yield return Guarded(RailCase, TryLone(RailCase, typeof(AirBoss.AirBossAirRailState), true));
            yield return Guarded(BackCase, TryGaleBack(BackCase));
            yield return Guarded(BackEndsCase, TryGaleBack(BackEndsCase, ends: true));
            for (int i = 0; i < BossesAim.Length; i++)
                if (BossesAim[i].Room != "FinalBossLevel" && BossesAim[i].Room != "LightningBossLevel") yield return Guarded(BossesAim[i].Name, TryAims(i));
            yield return Guarded(OrbsCase, TryOrbs());
            for (int i = 0; i < StormCases.Length; i++) yield return Guarded(StormCases[i].Name, TryStorm(i));
            yield return Guarded(TurnCase, TryTurns());
            yield return Guarded(PartnerCase, TryPartner());
            yield return Guarded(PartnerComes, TryPartnerComes());
            for (int i = 0; i < BossesAim.Length; i++)
                if (BossesAim[i].Room == "LightningBossLevel") yield return Guarded(BossesAim[i].Name, TryAims(i));
            yield return Guarded(DrumCase, TryLeave(DrumCase, "LightningBossLevel", DrumTwice,
                (host, guest) => host[0] > 0 && host[1] == 0 && host[2] >= 2 && host[3] >= 2 && guest.SequenceEqual(host)));
            yield return Guarded(NobodyCase, TryLeave(NobodyCase, "LightningBossLevel", DrumWithNobody,
                (host, guest) => host[0] > 0 && guest[0] == host[0] && host[4] == 0 && guest[4] == 0));
            yield return Guarded(NoDashCase, TryLeave(NoDashCase, "FinalBossLevel", LeaveOutTheDash,
                (host, guest) => host[2] >= 1 && guest[2] >= 1 && guest[1] == host[1]));
            for (int i = 0; i < BossesAim.Length; i++)
                if (BossesAim[i].Room == "FinalBossLevel") yield return Guarded(BossesAim[i].Name, TryAims(i));
            yield return Guarded(EvadeCase, TryEvade());
            yield return Guarded(StunnedCase, TryStop(StunnedCase, "FinalBossLevel", LastDash, true));
            yield return Guarded(DashPlace, TryDashPlace()); // before he falls: only in his first form he comes to rest
            yield return Guarded(KilledCase, TryStop(KilledCase, "FireBossLevel", typeof(FireBoss.FireBossFireDashState), false));
            for (int i = 0; i < InParts.Length; i++)
                if (InParts[i].Room != null) yield return Guarded(InParts[i].Name, TryParts(i));
            yield return Guarded(ArmorAgain, TryArmorAgain()); // in the form in which he got up there
            yield return Guarded(BarrierCase, TryBarrier()); // the barrier stays
            yield return Guarded(RisePlace, TryRisePlace()); // in a new room
            foreach (string name in new[] { GlowStays, GlowGoesOut }) yield return Guarded(name, TryGlow(name)); // likewise
            for (int i = 0; i < Falling.Length; i++) yield return Guarded(Falling[i].Name, TryFalls(i)); // each in a new room
        }

        private const string TurnCase = "LightningBoss-shock-net";
        private const int Nets = 3; // one turn of five the same by chance would pass the case
        private static readonly Type ShockNet = typeof(LightningBoss.LightningBossShockNetState);

        private static string Turns() => string.Join(",", AttackDice.Turned.Select(t => t.ToString()).ToArray());

        // Or he gets ready for a second. The last boss's second form rests for 3 ms only and dashes on from attack to attack, about 15 s until he gets ready again: a step
        // that waited for his rest alone gave up after 20 s, in the middle of a throw (2026-12-29_12-01-23, 555 s). Whoever is kept still there is no longer the one that his copy shows.
        // As he gets ready he throws five bursts around himself, one after another. A step that went on in his first frame of that left the guest without the first one, and one that kept
        // him still there left it alone with the others (2026-12-29_13-17-55, 526.4 and 537.3 s). So only once they are over, on the guest's screen too. No other boss is taken there:
        // each has a rest of its own.
        private const float RestSec = 50f, BurstsTooSec = 0.2f; // about every fifth time he dashes on before that
        private static float _burstsOverAt = -1f;

        private static bool BurstsAreOver(Boss boss)
        {
            if (!(boss.fsm.currentState is FinalBoss.FinalBossReadyState ready) || ready.effectCounter < ready.effectMax) _burstsOverAt = -1f;
            else if (_burstsOverAt < 0f) _burstsOverAt = Time.time;
            return _burstsOverAt >= 0f && Time.time - _burstsOverAt >= BurstsTooSec;
        }

        private static bool AtRest(Boss boss)
        {
            bool over = BurstsAreOver(boss); // in each frame
            return EnemyKept.Rests(boss) || EnemyKept.RestsBehindHisShield(boss) || over && EnemyStateSync.IdOf(boss.fsm) is EnemyNetId its && its.Span.IsTold;
        }

        // Not out of an attack of its own, which the game never cuts off like that. The guest's copy is a little behind: what the host's had just struck with would be
        // missing there (2026-12-28_05-09-56, 610.6 s: eight coils), and the same attack once more shows its warning twice on the host (134.4 s).
        private static bool MayBegin(Enemy enemy, Type attack)
        {
            var now = enemy.fsm.currentState;
            // And not in the frame in which a boss begins to rest: four rests of 34 ms, with the armor that breaks and the sound, were on the host's screen
            // alone (2026-12-28_07-43-09, 429.6, 485.0, 518.1 and 622.0 s).
            return now.GetType() != attack && !(now is Enemy.AttackState) && (!(now is Enemy.SkillState) || EnemyKept.RestsBehindHisShield(enemy as Boss))
                && !(enemy is Boss boss && boss.fsm.currentStateName == "Idle" && !EnemyKept.Rests(boss));
        }

        private IEnumerator TryTurns()
        {
            yield return MeetBoss(TurnCase, "LightningBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, ShockNet);
            bool ready = false;
            Order(LeaveArm, TurnCase);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            AttackDice.Turned.Clear();
            for (int i = 0; ready && state != "" && i < Nets; i++)
            {
                yield return Until(LimitSec, () => EnemyKept.Rests(boss));
                if (boss.UpdateTargetInfo(-1f, false) == null) break;
                int before = AttackDice.Turned.Count; // he also makes nets by himself
                boss.fsm.ChangeState(state, true);
                yield return Until(AttackSec, () => AttackDice.Turned.Count > before);
            }
            yield return Wait(ShownSec);
            string here = Turns();
            Order(LeaveSay, TurnCase);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            // One that has just begun as the two are asked can be there on one screen only.
            string[] a = here.Split(','), b = there.Split(',');
            int both = Math.Min(a.Length, b.Length);
            bool moved = AttackDice.NewEmitterMovesTheDice();
            Tell(TurnCase, here != "" && there != "" && both >= Nets && Math.Abs(a.Length - b.Length) <= 1 && a.Take(both).SequenceEqual(b.Take(both)) && !moved && _fault == "",
                $"{(moved ? "an emitter made in between moves the dice of an attack; " : "")}how the rings of orbs stood: on the host {here}, on the guest, which rolls once more before each, {(there == "" ? "not told" : there)} {_fault}");
        }

        private IEnumerator TryWalls()
        {
            yield return MeetBoss(WallsCase, WallsRoom);
            if (_boss == null) yield break;
            var boss = _boss;
            string state = StateOf(boss, typeof(EarthBoss.EarthBossWallWaveState));
            bool ready = false, struck = false, touched = false, broke = false;
            yield return Until(LimitSec, () => MayBegin(boss, typeof(EarthBoss.EarthBossWallWaveState)));
            // He goes where he likes. Once he stood at the edge of the arena, and no wall could push the wizard behind the row any further.
            KeepStill(boss, true);
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center;
            if (!FloorForWalls(middle, out var from, out var toThem))
            {
                KeepStill(boss, false);
                Tell(WallsCase, false, "no place in the arena has floor behind both ends of the row");
                yield break;
            }
            Plugin.Log.LogInfo($"[AUTOTEST] note {WallsCase} he stands at {from}, the wizards towards {toThem}");
            StandAt(boss, from);
            HostPlaces.Put(Wizard(0), from + (WallsTo + 1f) * toThem); // one behind the other: whomever he aims at, it is the same way
            HostPlaces.Put(Wizard(Guest), from + WallsTo * toThem);
            yield return Wait(ShownSec);
            Order(WallsArm);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            KeepStill(boss, false);
            KnockWallSync.Places = new Dictionary<int, Vector2>();
            KnockWallSync.Broken.Clear();
            BeginPush();
            NoteAlone(true);
            var earlier = KnockWallSync.Raised(HostStrikes);
            if (ready && state != "" && boss.UpdateTargetInfo(-1f, false) != null) boss.fsm.ChangeState(state, true);
            // He raises them for a second before he punches. The end of the row is two units beside him, so what comes back there passes him by.
            KnockbackWall? raised = null;
            yield return Until(AttackSec, () => (raised = KnockWallSync.Raised(HostStrikes)) != null && raised != earlier);
            if (raised != null && raised != earlier && boss.fsm.currentState is Boss.BossSkillState punching)
            {
                Vector2 back = -BehindWall * (Vector2)punching.targetVector;
                HostPlaces.Put(Wizard(Guest), (Vector2)raised.transform.position + back);
                if (KnockWallSync.Raised(HostBreaks) is KnockbackWall far) HostPlaces.Put(Wizard(0), (Vector2)far.transform.position + back);
            }
            var way = Vector2.zero;
            yield return Until(AttackSec, () =>
            {
                var wall = KnockWallSync.Flying(HostStrikes);
                if (wall == null)
                {
                    BeginPush();
                    NoteAlone();
                    return false;
                }
                way = wall.movement.moveVector;
                StrikeBack(wall, Wizard(0));
                return struck = true;
            });
            yield return Until(FliesSec, NotePush, orNot: "the push is asked for once more below, and byWalls judges it");
            if (KnockWallSync.Flying(HostTouches) is KnockbackWall other)
            {
                TouchWith(other, Wizard(Guest));
                touched = true;
            }
            if (KnockWallSync.Flying(HostBreaks) is KnockbackWall weak) broke = StrikeBack(weak, Wizard(0), Deadly);
            // As when it meets the edge of something. The one beside it is broken, so it flies that way and meets none of the others.
            bool glanced = false;
            if (KnockWallSync.Flying(HostTouches) is KnockbackWall glances && KnockWallSync.Flying(GuestTouches) is KnockbackWall inner)
            {
                Vector2 flies = glances.rigidbody2D.velocity, outward = glances.transform.position - inner.transform.position;
                float side = Mathf.Sign(flies.x * outward.y - flies.y * outward.x);
                glances.rigidbody2D.velocity = Quaternion.Euler(0f, 0f, side * TurnedBy) * flies;
                glanced = flies.magnitude > WallCourse.Slow;
            }
            yield return Until(AttackSec, () => NotePush() || KnockWallSync.Places.Count >= WallsOfOne);
            var here = KnockWallSync.Places;
            KnockWallSync.Places = null;
            string brokenHere = BrokenWalls();
            yield return Wait(ShownSec);
            Order(WallsSay);
            yield return Until(LimitSec, () => GuestSays() != "");
            string said = GuestSays();
            var there = said.Split('/').Select(p => p.Split(':')).Where(p => p.Length == 3).ToDictionary(p => int.Parse(p[0]), p => new Vector2(Number(p[1]), Number(p[2])));
            string brokenThere = said.Split('/').LastOrDefault(p => p.StartsWith(BrokenAre)) ?? "not told";
            string pushThere = said.Split('/').FirstOrDefault(p => p.StartsWith(Pushed));
            bool samePush = pushThere != null && Mathf.Abs(Number(pushThere.Substring(Pushed.Length)) - _pushedBy) <= SamePush;
            string aloneThere = said.Split('/').FirstOrDefault(p => p.StartsWith(Alone)) ?? "not told";
            var alone = aloneThere.StartsWith(Alone) ? aloneThere.Substring(Alone.Length).Split(':') : new string[0];
            bool byWalls = PushedByWall(_pushedBy, _alone.By, _alone.For)
                && pushThere != null && alone.Length == 2 && PushedByWall(Number(pushThere.Substring(Pushed.Length)), Number(alone[0]), Number(alone[1]));
            string nothing = _fell ? "; proves nothing: it fell into a pit" : _fromBoss < ClearOfBoss ? "; proves nothing: it stood at his body" : !byWalls ? "; proves nothing: no wall pushed it, or it had not stood still before" : "";
            var endThere = (said.Split('/').FirstOrDefault(p => p.StartsWith(Ends)) ?? Ends).Substring(Ends.Length).Split(':');
            float endsApart = endThere.Length == 2 ? Vector2.Distance(Wizard(Guest).transform.position, new Vector2(Number(endThere[0]), Number(endThere[1]))) : -1f;
            samePush &= endsApart >= 0f && endsApart <= SamePush;
            string jumpThere = said.Split('/').FirstOrDefault(p => p.StartsWith(Jumped));
            float jump = jumpThere == null ? float.PositiveInfinity : Number(jumpThere.Substring(Jumped.Length));
            var apart = here.Where(p => there.ContainsKey(p.Key)).Select(p => Vector2.Distance(p.Value, there[p.Key])).OrderByDescending(far => far).ToList();
            bool cameBack = here.ContainsKey(HostStrikes) && here.ContainsKey(GuestStrikes)
                && Vector2.Dot(here[HostStrikes] - here[GuestStrikes], way.normalized) < -WellBehind;
            Tell(WallsCase, struck && touched && glanced && cameBack && here.Count == WallsOfOne && apart.Count == WallsOfOne && apart[0] <= SameWall && jump <= MostJump
                    && broke && brokenHere == BrokenAre + HostBreaks && brokenThere == brokenHere && samePush && nothing == "" && said.EndsWith(BothDone) && _fault == "",
                $"walls on the host / the guest: {here.Count} / {there.Count}, at most {(apart.Count > 0 ? Text(apart[0]) : "?")} apart as they end, before the host's word {Text(jump)}; {brokenHere} / {brokenThere}; on the host one was struck {struck}"
                + $" and came back {cameBack}, one touched {touched}, one glanced off {glanced}, one was broken {broke}; the guest struck and touched its two: {said.EndsWith(BothDone)}; its wizard was pushed {Text(_pushedBy)} on the host, {pushThere ?? "not told"} on its own screen, before the walls (units, seconds) {AloneNow()} and {aloneThere}, {Text(_fromBoss)} from the boss{nothing}; at the end {(endsApart < 0f ? "?" : Text(endsApart))} apart {_fault}");
        }

        private const float TurnedBy = 25f, MostJump = 1.5f;
        private const string Jumped = "jumped ";
        private const string BothDone = "/both", BrokenAre = "broken ";

        private static string BrokenWalls() => BrokenAre + string.Join(",", KnockWallSync.Broken.OrderBy(n => n).Select(n => n.ToString()).ToArray());

        // As a wizard's blow does it.
        private static bool StrikeBack(KnockbackWall wall, Player wizard, int damage = 1) => wall.health.TakeDamage(new AttackInfo
        {
            skillID = "AttackMeets", skillCategory = wizard.skillCategory, damage = damage,
            knockbackVector = -wall.movement.moveVector, knockbackMultiplier = BlowBack
        }, wizard);

        private static void TouchWith(KnockbackWall wall, Player wizard) => wall.attack.AnnounceCollisionEvent(wizard.hurtBoxTransform.GetComponent<Collider2D>(), wizard);

        // Guest: every frame between the two orders.
        private void ObeyWalls(string[] order, bool isNew)
        {
            if (Test.IsHostRole) return;
            if (order[1] == WallsSay)
            {
                if (!isNew) return;
                var places = KnockWallSync.Places ?? new Dictionary<int, Vector2>();
                KnockWallSync.Places = null;
                Answer(order, string.Join("/", places.Select(p => $"{p.Key}:{Text(p.Value.x)}:{Text(p.Value.y)}").ToArray())
                    + "/" + Pushed + Text(_pushedBy) + "/" + Ends + Text(Wizard(Guest).transform.position.x) + ":" + Text(Wizard(Guest).transform.position.y) + "/" + AloneNow() + "/" + Jumped + Text(KnockWallSync.JumpedAtTheEnd) + "/" + BrokenWalls() + (_struckHere && _touchedHere ? BothDone : "/not both"));
                return;
            }
            if (isNew)
            {
                KnockWallSync.Places = new Dictionary<int, Vector2>();
                KnockWallSync.Broken.Clear();
                KnockWallSync.JumpedAtTheEnd = 0f;
                _struckHere = _touchedHere = false;
                NoteAlone(true);
            }
            if (Wizard(Guest) == null) return;
            if (FightingBoss() != null) Answer(order, Ready);
            if (!_struckHere && KnockWallSync.Flying(GuestStrikes) == null) // the walls do not fly yet
            {
                if (NoteAlone()) BeginPush();
                else NotePush();
            }
            else if (KnockWallSync.Places != null && KnockWallSync.Places.Count < WallsOfOne) NotePush(); // as long as the host does
            if (!_struckHere && KnockWallSync.Flying(GuestStrikes) is KnockbackWall mine)
            {
                StrikeBack(mine, Wizard(Guest));
                _struckHere = true;
            }
            if (!_touchedHere && KnockWallSync.Flying(GuestTouches) is KnockbackWall first)
            {
                TouchWith(first, Wizard(Guest));
                _touchedHere = true;
            }
        }

        // host: the boss or enemy dies in the attack, so shortly before its next part that the copy could come to it.
        private const float QuickerSec = 0.045f; // the copy, held by HeldSec, comes to its beam after it has heard of the death and before it has lasted as long as the host's
        private static readonly Type LaserCharge = typeof(Laser.ChargeState);
        private static bool _quickBeam; // guest

        private static void BeamCharges(object __instance)
        {
            if (!_quickBeam) return;
            var laser = ((object)((Laser.ChargeState)__instance).parent);
            ((Laser)laser).chargeTime = ((Laser)laser).chargeTime - QuickerSec; // set anew by each attack
        }

        // 0: it does not charge now.
        private static int ChargeOf(Enemy enemy) =>
            enemy is Cyclops cyclops && cyclops.currentLaser is Laser laser && laser != null && laser.fsm is FSM states && states.currentState != null
                && LaserCharge.IsInstanceOfType(states.currentState) ? ((Laser.ChargeState)states.currentState).chargeStopwatchID : 0;

        private IEnumerator TryParts(int index)
        {
            var one = InParts[index];
            Enemy boss;
            if (one.Room != null)
            {
                yield return MeetBoss(one.Name, one.Room);
                if (_boss == null) yield break;
                boss = _boss;
                if (one.CutsRest)
                {
                    yield return TryRestSwing(one, index, (Boss)boss);
                    yield break;
                }
                if (one.Hops)
                {
                    yield return TryHop(one, index, (Boss)boss);
                    yield break;
                }
                if (one.OrbAtDeath)
                {
                    yield return TryOrbAtDeath(one, index, boss);
                    yield break;
                }
            }
            else
            {
                foreach (var left in LivingEnemies().ToList()) Blow(left);
                yield return Wait(ShownSec);
                HostPlaces.Put(Wizard(0), _home);
                HostPlaces.Put(Wizard(Guest), _aside);
                boss = Fresh(one);
                yield return Wait(AwakeSec);
                yield return Until(5f, () => IsAwake(boss));
                if (one.Far)
                {
                    yield return TryFar(one, index, boss);
                    yield break;
                }
            }
            yield return UntilMet(one.Name, attempt => TryAlive(attempt));

            // A try that did not count can have killed it.
            IEnumerator TryAlive(Attempt attempt)
            {
                if (one.Room == null && (boss == null || boss.health.CurrentHealthValue <= 0))
                {
                    boss = Fresh(one);
                    yield return Wait(AwakeSec);
                    yield return Until(5f, () => IsAwake(boss));
                }
                yield return TryPart(one, index, boss, attempt);
            }
        }

        private const float QuickDrawSec = 0.5f;

        private static void DrawsFaster(SuperArcher.SuperArcherSpreadShotState fan)
        {
            ChaosStopwatch.Stop(fan.chargeStopwatchID);
            fan.chargeStopwatchID = ChaosStopwatch.Begin(QuickDrawSec);
            Diagnostics.SyncRecorder.StepApart("the fan is drawn faster on the host");
        }

        private static bool EndsByItsPicture(IState state) => state is Enemy.AttackState || state is Coffin.CoffinAttackState;

        private static bool IsAwake(Enemy enemy) => EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null;

        private Enemy Fresh(PartCase one)
        {
            var enemy = Enemy.Spawn(one.Enemy, (Vector3)(_home + Beside * _up), Level.levelContainer, false, true, false, !one.Bursts, false);
            if (enemy is OrbMetalFamiliar metal) MetalOrbs.Arm(metal);
            // So that it does not attack by itself. A zone enemy does all the same, and throws within that radius, which the guest's copy keeps.
            if (!(enemy is ZoneEnemy)) HarmlessEnemy.Make(enemy);
            return enemy;
        }

        private IEnumerator TryPart(PartCase one, int index, Enemy boss, Attempt attempt)
        {
            string state = StateOf(boss, one.State);
            bool ready = false, free = false, told = false, killed = false, begun = false;
            // Before the order too, and from then on he does nothing: a guest would take his own attack of that kind for the one that is meant.
            yield return Until(AttackSec, () => MayBegin(boss, one.State));
            KeepStill(boss, true);
            // A lancer had walked up to the wizard. From a third of a unit away a push of as much turned its dash around, and the burst of air was on the other side of it on
            // the guest, 1.8 units apart (2026-12-28_23-57-02, 281.3 s).
            // His own attacks had brought the air boss within 2 units of the wizards, and six times he made his fan without a step (attack-meets-2 2026-12-29_02-13-06, 470.7 to 480.7 s).
            if (one.RunsUp && boss is Boss runner)
            {
                var aside = RunsFrom * GaleWay.normalized;
                StandAt(boss, runner.stageCenter - aside);
                HostPlaces.Put(Wizard(0), runner.stageCenter + aside);
                HostPlaces.Put(Wizard(Guest), runner.stageCenter + aside + GaleWay.normalized);
                yield return Wait(ThereTooSec);
            }
            if ((one.State == typeof(EarthRogue.EarthRogueEarthDashState) || one.InStep) && Vector2.Distance(boss.transform.position, _home + Beside * _up) > Strayed)
            {
                // It dashes to the wizard, and an attack of its own had taken it there: out of the ground beside him, and the dash was over in one frame, before the first
                // piece of its wave (2026-12-28_14-48-08).
                StandAt(boss, _home + Beside * _up);
                yield return Wait(ThereTooSec);
            }
            Order(Parts, index.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() != "");
            var clock = one.Clock == null ? null : AccessTools.Field(one.State, one.Clock);
            _partOf = one.State;
            _effect = one.Effect;
            _sound = one.Sound;
            _hum = one.Hum;
            _hums = 0;
            _madeIn = one.MakeIn;
            _make = one.Make;
            _addsUp = one.Second;
            float hidAt = -1f, partAt = -1f;
            float lasted = -1f;
            int partsThen = 0;
            _hitInStep = false;
            yield return Until(LimitSec, () =>
            {
                free = MayBegin(boss, one.State) && (!one.Unheard || EnemyStateSync.JustSent) && (!one.InStep || Time.time - Time.fixedTime < StepJustWas);
                if (!free || !one.InStep || !ready || state == "" || boss.UpdateTargetInfo(-1f, false) == null) return free;
                // Right here: a frame later the steps fall otherwise.
                _parts = 0;
                _dashedAt = Time.time;
                _dashedIn = Time.frameCount;
                KeepStill(boss, false);
                boss.fsm.ChangeState(state, true);
                _stepHits = boss;
                return true;
            });
            KeepStill(boss, false);
            float began = Time.time;
            if (one.InStep) begun = _stepHits != null || _hitInStep;
            else _parts = 0; // of the case before
            if (!one.InStep && ready && free && state != "" && boss.UpdateTargetInfo(-1f, false) != null)
            {
                begun = true;
                if (one.Second)
                {
                    boss.fsm.ChangeState(state, true);
                    // And until it stands with its bow down, for nearly a second. In the picture of the shot, which then stayed, the host's never came to that, and
                    // the guest's did (2026-12-28_12-19-07, 236.8 s).
                    yield return Until(AttackSec, () => boss.fsm.currentState.GetType() != one.State
                        || ArcherVolley.StepsOf(boss.fsm.currentState) == 2 && boss.anim.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
                    KeepStill(boss, true, inAttack: true); // the copy stands so too
                    yield return Wait(LongAgo);
                    yield return Until(LimitSec, () => EnemyStateSync.JustSent);
                    KeepStill(boss, false);
                    began = Time.time;
                    free = boss.fsm.currentState.GetType() == one.State; // else it has changed its mind
                }
                if (one.Unheard && boss is FinalBoss last) last.nextSkillRange = 0f; // else he leaves the dash out when he is near
                if (one.Ultimate) ((Boss.BossUltimateState)boss.fsm.GetState(state)).queueUltimate = true;
                if (one.Bursts && boss is OrbMetalFamiliar orb) orb.QueueBurst(BurstSize, one.First ? FuseSec : 0f, false, true);
                else if (free)
                {
                    if (boss.fsm.GetState(state) is EarthRogue.EarthRogueEarthDashState dash) EnemyKindsProof.ChoosePlace(dash, boss);
                    boss.fsm.ChangeState(state, true);
                    if (one.Quick && boss.fsm.currentState is SuperArcher.SuperArcherSpreadShotState fan) DrawsFaster(fan);
                    // This comes after the animators ran: in the next frame the swing still read the picture before it, 1.4 times through, took that for its own end and
                    // was over (18 of 18 in attack-meets-3 2026-12-30_06-10-04). The game itself changes a state before they run.
                    // A coffin and a rogue were over like that too, and a statue's swing was heard with it (attack-meets-3 and -1 2026-12-30_14-09-30 and _14-11-43).
                    if (one.AtOnce)
                    {
                        boss.hitStunDurationModifier = LongStun;
                        boss.fsm.ChangeState("Hurt", true);
                        killed = true;
                    }
                    else if (one.OnTheDot && clock == null || one.Unheard && EndsByItsPicture(boss.fsm.currentState)) boss.anim.Update(0f);
                }
            }
            int old = clock == null ? 0 : (int)clock.GetValue(boss.fsm.GetState(state));
            yield return Until(AttackSec, () =>
            {
                if (one.InStep) return _hitInStep ? told = killed = true : boss.fsm.currentState.GetType() != one.State;
                if (one.Hides)
                {
                    if (_parts == 0) return false;
                    if (hidAt < 0f) hidAt = Time.time;
                    if (Time.time - hidAt < HiddenSec) return false;
                    boss.fsm.ChangeState("Hurt", true);
                    return told = killed = true;
                }
                if (one.Bursts && !one.First)
                {
                    if (_parts == 0) return false;
                    if (one.Stood && !(EnemyTrack.OnlyStands(boss.fsm.currentStateName) && EnemyStateSync.IdOf(boss.fsm) is EnemyNetId stands && stands.Span.IsTold)) return false;
                    boss.fsm.ChangeState("Hurt", true);
                    return told = killed = true; // that no message has told of it yet is the case
                }
                if (boss.fsm.currentState.GetType() != one.State)
                {
                    lasted = Time.time - began;
                    return true;
                }
                told |= EnemyStateSync.IdOf(boss.fsm) is EnemyNetId its && its.Span.IsTold;
                if (one.After > 0)
                {
                    if (_parts != partsThen)
                    {
                        partsThen = _parts;
                        partAt = Time.time;
                    }
                    if (_parts < one.After || !told) return false;
                    if (one.Doomed)
                    {
                        if (Time.time - partAt < one.Every - VolleyDoomed) return false;
                        Blow(boss);
                        return killed = true;
                    }
                    if (one.Stuns) boss.hitStunDurationModifier = LongStun;
                    boss.fsm.ChangeState(one.Stuns ? "Hurt" : DeadState, one.Stuns);
                    if (one.Slows) TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
                    return killed = true;
                }
                if (one.InFirstFrame)
                {
                    if (_parts > 0) return true;
                    ((LaserOrb.LaserOrbAttackState)boss.fsm.currentState).firstFrame = true;
                    if (!told) return false;
                    Blow(boss);
                    return killed = true;
                }
                if (one.First)
                {
                    // Not "clock == null": a cyclops's has none either, and waited here for a swing that never comes, until its beam was out (attack-meets-1 2026-12-30_20-34-27, 6 of 6).
                    if (one.ByPicture)
                    {
                        if (_parts > 0) return true;
                        if (!told || !SwingIsNear(boss)) return false;
                        Blow(boss);
                        return killed = true;
                    }
                    int windup = one.Beam ? ChargeOf(boss) : (int)clock!.GetValue(boss.fsm.currentState);
                    if (_parts > 0) return true;
                    // The host's is dead a frame after the blow. Its death names the attack only if the wind-up is over by then (NoteAttack): else the copy ends at once
                    // (attack-meets-3 2026-12-30_06-10-04, twice of three).
                    float before = one.OnTheDot ? Time.deltaTime : one.Doomed ? DoomedBefore : JustBefore;
                    if (!told || ChaosStopwatch.Check(windup) || ChaosStopwatch.GetRemainingTime(windup) > before) return false;
                    if (one.Doomed)
                    {
                        Blow(boss);
                        return killed = true;
                    }
                    boss.hitStunDurationModifier = LongStun;
                    boss.fsm.ChangeState(one.Stuns ? "Hurt" : DeadState, one.Stuns);
                    return killed = true;
                }
                if (one.Stuns)
                {
                    if (_parts < (one.Second ? 2 : 1) || !told && !one.Unheard || Time.time <= began) return false; // no blow falls in the frame in which an attack begins
                    boss.hitStunDurationModifier = LongStun; // it must not attack again while this counts
                    if (boss is Coffin || boss is MovingStatue || one.Dies) boss.fsm.ChangeState(DeadState, false); // no blow stuns one: it has no such state
                    else boss.fsm.ChangeState("Hurt", true);
                    return killed = true;
                }
                if (one.Falls)
                {
                    if (_parts == 0) return false;
                    _falls = boss as Boss;
                    boss.fsm.ChangeState(DeadState, false);
                    return killed = true;
                }
                int id = (int)clock!.GetValue(boss.fsm.currentState);
                if (_parts == 0 || id == old || ChaosStopwatch.Check(id) || ChaosStopwatch.GetRemainingTime(id) > JustBefore) return false;
                boss.fsm.ChangeState(DeadState, false);
                return killed = true;
            });
            float partCame = Time.time - began;
            bool rose = !one.Falls;
            if (killed && one.Falls) yield return Until(FallSec, () => rose = boss.fsm.currentStateName != DeadState);
            _falls = null;
            yield return Wait(one.Unheard ? SoonSec : ShownSec);
            int here = _parts;
            Order(Count);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // how many are left, and how many went out
            string there = said[0];
            bool wentOn = one.Doomed ? said.Length > 1 && said[1] == "0" : !one.Late || said.Length > 3 && said[one.PassedOver ? 3 : 1] != "0";
            bool noDot = one.OnTheDot && killed && (said.Length < 6 || said[5] == "0");
            bool noNap = one.Stands && killed && there == here.ToString() && (said.Length < 10 || said[9] == "0");
            bool awake = one.Wakes && killed && (said.Length < 11 || said[10] == "0");
            bool missed = (one.Unheard && told || awake || !killed || noDot || noNap) && begun;
            if (missed)
            {
                var last = new LastPart(); // what is still under way counts until then, else the next try takes it for its own
                yield return Until(AttackSec, () => last.IsOver(_parts, Time.time));
            }
            _partOf = null;
            _effect = null;
            _sound = _hum = null;
            _madeIn = null;
            // A message fell into that moment (EarthKnight-shield-unheard on 447 and 449): once more, when he is out of the stun. Or an archer changed its mind.
            // One that could not begin cannot the next time either: five cases took two minutes each like that (2026-12-28_07-00-00).
            _stepHits = null;
            // Or the moment just before a part lies within one long frame: 25 ms are waited for, and the frame took 41 (EarthZoneEnemy-waves-late, 2026-12-29_13-28-19, 195 s).
            if (missed)
            {
                attempt.Miss(awake && !told ? "the guest's copy was awake before the blow" : noNap ? "the blow was not told while the guest's game stood still" : noDot ? "the guest's copy was not in its wind-up any more as the death came" : one.Unheard && told ? "a message had told of the attack before"
                    : one.Unheard && lasted >= 0f ? $"its attack was over by itself after {lasted * 1000f:0} ms, with {_parts} of the {(one.Second ? 2 : 1)} parts" : one.First && _parts > 0 ? $"a part ({_parts}) was made before the blow, {partCame * 1000f:0} ms after the attack began{(told ? "" : ", and no message had told of the attack")}"
                    : "he did not come to that part, or what is left of it before lay in one long frame");
                yield return Until(AttackSec, () => boss.fsm.currentStateName != "Hurt");
                yield break;
            }
            if (one.Stray > 0)
            {
                wentOn = true;
                if (int.TryParse(there, out int spikes) && spikes <= here + one.Stray) there = here.ToString();
            }
            bool shielded = one.Shields && (said.Length < 9 || said[7] != "0" || said[8] == "0");
            if (one.Lightning && said.Length > 8 && said[8] != "0")
            {
                wentOn = true;
                there = here.ToString();
            }
            // Hit in the frame in which its beam came out, the host's never hums.
            string hums = one.Hum == null ? "" : $", {one.Hum} {_hums} / {(said.Length > 4 ? said[4] : "not told")}";
            bool alike = one.Hum == null || said.Length > 4 && said[4] == _hums.ToString() && _hums == 0;
            if (one.Echoes) wentOn &= said.Length > 2 && said[2] != "0";
            bool waited = !one.InFirstFrame || said.Length > 6 && said[6] != "0";
            Tell(one.Name, here > 0 != one.First && killed && told != one.Unheard && rose && wentOn && alike && !shielded && waited && there == here.ToString() && _fault == "",
                $"parts on the host's screen / on the guest's: {here} / {(there == "" ? "not told" : there)}" + hums + (waited ? "" : ", and the guest's never waited: nothing was tested") + (wentOn ? "" : one.Doomed ? ", and the guest's made something that went out again" : one.PassedOver ? ", none was passed over" : ", none was taken back")
                + (killed ? told != one.Unheard ? "" : told ? ", a message had told of it" : ", no message had told of the attack" : begun ? ", he did not come to that part" : ready ? ", he was never free to begin it, or no message went out: nothing is tried" : ", the guest is not ready: nothing is tried") + (rose ? "" : ", he did not get up") + (shielded ? ", the copy never raised its shield, still walks as slowly as with it, or sent out its blast: " + string.Join(" ", said) : "") + (_fault == "" ? "" : ", error: " + _fault));
        }

        // host: a metal orb begins its burst and the lightning boss dies 0.2 s later, as in playthrough-lightning 2026-12-28_12-22-49 at 406.8 s,
        // where the burst was heard on the host's screen alone. Whether it is heard on the guest's too.
        private IEnumerator TryOrbAtDeath(PartCase one, int index, Enemy boss)
        {
            // He rests until he dies. Stopped in an attack of his own, he no longer held its picture, and the guest's copy did (2026-12-28_14-48-08, 788.9 s: GroundSlam).
            bool rests = false;
            yield return Until(LimitSec, () => rests = EnemyKept.Rests((Boss)boss));
            KeepStill(boss, true);
            var orb = Enemy.Spawn("OrbMetalFamiliar", boss.transform.position, Level.levelContainer, false, true, false, false, false) as OrbMetalFamiliar;
            if (orb != null) MetalOrbs.Arm(orb);
            yield return Wait(AwakeSec);
            yield return Until(5f, () => orb != null && EnemyStateSync.HasId(orb));
            bool ready = false;
            Order(Parts, index.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() != "");
            _sound = one.Sound;
            _parts = 0;
            if (ready && orb != null) orb.QueueBurst(BurstSize, 0f, false, true);
            yield return Wait(OrbLeadSec);
            boss.fsm.ChangeState(DeadState, false);
            yield return Wait(ShownSec);
            int here = _parts;
            Order(Count);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays().Split(' ')[0];
            _sound = null;
            Tell(one.Name, rests && ready && here > 0 && int.TryParse(there, out int heard) && heard > 0,
                $"the burst was heard on the host's screen / on the guest's: {here} / {there} times{(rests ? "" : ", he never rested before")}");
        }

        private const float OrbLeadSec = 0.2f;
        private const float RunsFrom = 4.2f; // units from the middle, he on one side and the wizards on the other: 8.4 apart
        private const float Strayed = 0.5f, ThereTooSec = 0.5f; // units; until the guest's copy stands there as well

        // host: a summoner's minion attacks by itself. It is hit in the frame after it has landed, or (late) killed just before.
        private IEnumerator TryMinion(Attempt attempt, bool late)
        {
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            yield return AllQuiet(attempt);
            if (attempt.Missed != null) yield break;
            HostPlaces.Put(Wizard(0), _home);
            HostPlaces.Put(Wizard(Guest), _aside);
            var summoner = Enemy.Spawn("EarthSummoner", (Vector3)(_home + Beside * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(summoner);
            yield return Wait(AwakeSec);
            yield return Until(5f, () => EnemyStateSync.HasId(summoner) && summoner.fsm != null && summoner.fsm.currentState != null);
            bool ready = false, hit = false;
            Order(MinionArm, late ? "late" : "");
            yield return Until(LimitSec, () => ready = GuestSays() != "");
            _landings = 0;
            string calls = StateOf(summoner, typeof(Summoner.SummonerMinionState));
            if (ready && calls != "" && summoner.UpdateTargetInfo(-1f, false) != null) summoner.fsm.ChangeState(calls, true);
            EarthMinion? minion = null;
            yield return Until(LimitSec, () =>
            {
                if (late)
                {
                    if (_landings > 0) return true; // it was missed
                    var called = SceneThings.All<EarthMinion>().Where(m => m.isEnemy && EnemyStateSync.HasId(m)).ToList();
                    minion = called.FirstOrDefault(m => FallsNow(m)) ?? called.FirstOrDefault();
                    foreach (var other in called.Where(m => !ReferenceEquals(m, minion))) Blow(other); // only one is to land
                    if (minion == null || !IsAboutToLand(minion)) return false;
                    minion.fsm.ChangeState(DeadState, false);
                    return hit = true;
                }
                if (_landings == 0) return false;
                minion = SceneThings.All<EarthMinion>().FirstOrDefault(m => m.isEnemy && m.fsm.currentState is EarthMinion.EarthMinionAttackState);
                if (minion == null) return true;
                minion.hitStunDurationModifier = LongStun;
                minion.fsm.ChangeState("Hurt", true);
                return hit = true;
            });
            // The summoner may have called more than one.
            foreach (var other in SceneThings.All<EarthMinion>().Where(m => m.isEnemy && !ReferenceEquals(m, minion)).ToList()) Blow(other);
            yield return Wait(SoonSec);
            if (late && !hit && _landings > 0) // as the coffin below
            {
                attempt.Miss("it had landed before a frame saw it just above the ground");
                foreach (var left in SceneThings.All<EarthMinion>().Where(m => m.isEnemy).ToList()) Blow(left);
                yield break;
            }
            int here = _landings;
            Order(Landings);
            yield return Until(LimitSec, () => GuestSays() != "");
            Tell(late ? MinionLateCase : MinionCase, hit && here == (late ? 0 : 1) && GuestSays() == (late ? "0 1" : "1 0") && _fault == "",
                $"landings on the host's screen / left on the guest's and taken back there: {here} / {(GuestSays() == "" ? "not told" : GuestSays())}{(hit ? "" : ", nothing was hit")}{(_fault == "" ? "" : ", error: " + _fault)}");
            foreach (var left in SceneThings.All<EarthMinion>().Where(m => m.isEnemy).ToList()) Blow(left);
        }

        private static bool Leaps(Coffin coffin) => coffin.fsm != null && coffin.fsm.currentState is Coffin.CoffinAttackState;

        private static void CoffinLands(Coffin __instance)
        {
            if (Leaps(__instance)) _landings++;
        }

        // An event of its picture.
        private static bool IsAboutToComeDown(Coffin coffin)
        {
            var clips = coffin.anim.GetCurrentAnimatorClipInfo(0);
            if (!Leaps(coffin) || clips.Length == 0) return false;
            var lands = clips[0].clip.events.FirstOrDefault(e => e.functionName == "Land");
            float at = coffin.anim.GetCurrentAnimatorStateInfo(0).normalizedTime * clips[0].clip.length;
            return lands != null && at < lands.time && lands.time - at <= JustBefore;
        }

        // host: it leaps, and is killed just before it comes down (late) or in the frame after.
        private IEnumerator TryCoffin(Attempt attempt, bool late)
        {
            foreach (var left in LivingEnemies().ToList()) Blow(left);
            yield return Wait(ShownSec);
            yield return AllQuiet(attempt);
            if (attempt.Missed != null) yield break;
            HostPlaces.Put(Wizard(0), _home);
            HostPlaces.Put(Wizard(Guest), _aside);
            var coffin = (Coffin)Enemy.Spawn("Coffin", (Vector3)(_home + Beside * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(coffin); // only when told to
            yield return Wait(AwakeSec);
            yield return Until(5f, () => EnemyStateSync.HasId(coffin) && coffin.fsm != null && coffin.fsm.currentState != null);
            bool ready = false, hit = false;
            Order(MinionArm, late ? "late" : "", OfCoffin);
            yield return Until(LimitSec, () => ready = GuestSays() != "");
            _landings = 0;
            if (ready && coffin.UpdateTargetInfo(-1f, false) != null) yield return BeginAsInGame(coffin, "Attack"); // else the picture of its rest ended the leap in the frame in which it began (2026-12-28_11-13-44)
            bool leapt = Leaps(coffin);
            yield return Until(LimitSec, () =>
            {
                if (coffin == null || late && _landings > 0) return true; // it was missed
                if (late ? !IsAboutToComeDown(coffin) : _landings == 0) return false;
                coffin.fsm.ChangeState(DeadState, false);
                return hit = true;
            });
            yield return Wait(SoonSec);
            // The 25 ms before it comes down lay within one long frame (of up to 67 ms, 2026-12-29_14-20-22, 499.8 to 500.4 s): it came down alive on both screens, and nothing was tested.
            if (late && !hit && leapt && _landings > 0)
            {
                attempt.Miss("it had come down before a frame saw it just above the ground");
                yield break;
            }
            int here = _landings;
            Order(Landings);
            yield return Until(LimitSec, () => GuestSays() != "");
            Tell(late ? CoffinLateCase : CoffinCase, hit && here == (late ? 0 : 1) && GuestSays() == (late ? "0 1" : "1 0") && _fault == "",
                $"landings on the host's screen / left on the guest's and taken back there: {here} / {(GuestSays() == "" ? "not told" : GuestSays())}{(hit ? "" : ", it was not killed")}{(leapt ? "" : ", it did not leap")}{(_fault == "" ? "" : ", error: " + _fault)}");
        }

        private static string NameOf(int index, bool hostTouches) => Cases[index].Name + (hostTouches ? "-host" : "-guest");

        protected override void NeverMet(string step, string why) => Tell(step, false, why);

        private void Tell(string name, bool right, string detail)
        {
            if (!_told.Add(name)) return;
            if (right) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // An error in one case is that case's.
        private IEnumerator Guarded(int index, bool hostTouches) => Guarded(NameOf(index, hostTouches), Try(index, hostTouches));

        /// <param name="also">Another check that this step makes.</param>
        private IEnumerator Guarded(string name, IEnumerator test, string? also = null)
        {
            if (!Mine(name) && (also == null || !Mine(also)))
            {
                _leftOut |= !Test.OnlySome;
                yield break;
            }
            TellWhatStands();
            var parts = new Stack<IEnumerator>();
            parts.Push(test);
            _fault = "";
            while (parts.Count > 0)
            {
                bool more;
                object? next = null;
                try
                {
                    more = parts.Peek().MoveNext();
                    if (more) next = parts.Peek().Current;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[AUTOTEST] {name}: {e}");
                    Tell(name, false, "error: " + Thrown.Short(e));
                    yield break;
                }
                if (!more) parts.Pop();
                else if (next is IEnumerator deeper) parts.Push(deeper);
                else yield return next;
            }
        }

        // Within, and an error while it waits is noted instead of ending the test.
        private object Until(float sec, Func<bool> done, string orNot = "", [CallerArgumentExpression("done")] string what = "") => Within(sec, () =>
        {
            try { return done(); }
            catch (Exception e)
            {
                if (_fault == "") _fault = Thrown.Short(e);
                return true;
            }
        }, orNot, what);


        // The boss of the room on this screen, once his intro is over and he fights. There is no speech (SoakSession).
        internal static Boss? FightingBoss()
        {
            var room = SceneThings.One<BossRoomEventHandler>();
            var boss = room != null && room.bossSpawned ? room.boss : null;
            return boss != null && boss.fsm != null && boss.fsm.currentState != null && EnemyStateSync.HasId(boss) ? boss : null;
        }

        private bool _leftOut; // a step of another part would have been played here

        private IEnumerator MeetBoss(string name, string scene)
        {
            _boss = null;
            // All steps of one boss are in one part. So the one left out would have led to another room, and this step has a new boss, as in the whole table.
            bool anew = _leftOut;
            _leftOut = false;
            if (!anew && EverybodyIn(scene) && (_boss = FightingBoss()) != null) yield break;
            bool there = false, free = false;
            // A room is loaded anew only from another one. In the whole table the order sees to that, but not with some steps alone.
            if (EverybodyIn(scene)) yield return Load(scene == "AirBossLevel" ? "FireBossLevel" : "AirBossLevel");
            yield return Until(LimitSec, () => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty);
            yield return UntilTheLastBossIsUp();
            GameController.LoadLevel(scene);
            yield return Until(LoadTimeoutSec, () => there = EverybodyIn(scene));
            if (!there) { Tell(name, false, $"not everybody came to {scene} {_fault}"); yield break; }
            yield return Wait(2f);
            yield return Until(LimitSec, () => free = IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            var room = SceneThings.One<BossRoomEventHandler>();
            if (!free || room == null) { Tell(name, false, $"{scene}: wizards free {free}, a boss room {room != null} {_fault}"); yield break; }
            // Beside the middle: something round stands there. The game calls the guest's wizard in.
            HostPlaces.PutQuietly(Wizard(0), (Vector2)room.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            yield return Until(IntroSec, () => (_boss = FightingBoss()) != null);
            if (_boss == null) Tell(name, false, $"no boss fights in {scene} {_fault}");
        }

        private IEnumerator Try(int index, bool hostTouches, int passedBy = 0)
        {
            var one = Cases[index];
            string name = NameOf(index, hostTouches);
            bool free = false, ready = false;
            if (one.Room != null)
            {
                yield return MeetBoss(name, one.Room);
                if (_boss == null) yield break;
            }
            else
            {
                foreach (var left in LivingEnemies().ToList()) Blow(left);
                yield return Wait(ShownSec);
                yield return Until(LimitSec, () => free = IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                if (!free) { Tell(name, false, $"the wizards are not free {_fault}"); yield break; }
                HostPlaces.Put(Wizard(0), _home);
                HostPlaces.Put(Wizard(Guest), _aside);
            }
            Order(Arm, index.ToString());
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            if (!ready) { Tell(name, false, $"the guest is not ready {_fault}"); yield break; }
            _kind = one.State;
            _once = one.Once;
            _reactions = 0;
            Enemy enemy;
            if (one.Room != null) enemy = _boss!;
            else
            {
                enemy = Enemy.Spawn(one.Enemy, (Vector3)(_home + Beside * _up), Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(enemy);
                yield return Wait(AwakeSec);
                yield return Until(5f, () => EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null);
            }
            if (!hostTouches) Order(Touch, index.ToString());
            string state = StateOf(enemy, one.State);
            bool begun = state != "" && enemy.UpdateTargetInfo(-1f, false) != null, made = false;
            // An earth lancer's wind-up sounds with the first frame of its picture. Begun from here it had none on the host, in every run, and the guest's had (2026-12-28_23-57-02, 50.9 s).
            if (begun && enemy is EarthLancer) yield return BeginAsInGame(enemy, state);
            else if (begun) enemy.fsm.ChangeState(state, true);
            float due = 0f;
            if (hostTouches)
                yield return Until(AttackSec, () =>
                {
                    if (!begun || due == 0f && !TryTouch(enemy, null)) return false;
                    if (due == 0f) due = Time.time + one.After;
                    return made = Time.time >= due && TryTouch(enemy, one.Thing ? enemy : Wizard(one.Touched), one.Stunned, one.Struck);
                });
            else
            {
                yield return Until(AttackSec, () => GuestSays() != "");
                made = GuestSays() == Ready;
            }
            yield return Wait(ShownSec);
            int here = _reactions;
            Order(Count, index.ToString());
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            float off = -1f, beside = -1f;
            int there = 0;
            bool counted = said.Length == 3 && int.TryParse(said[0], out there) && float.TryParse(said[1], NumberStyles.Float, CultureInfo.InvariantCulture, out off)
                && float.TryParse(said[2], NumberStyles.Float, CultureInfo.InvariantCulture, out beside);
            bool inPlace = !one.Late || off >= 0f && off < SamePlace;
            // Without the fix (AttackTouchSync.ShowState: IsDue for a shot too, and no PutThere): up to 2 units.
            bool flewThere = !hostTouches || one.State != typeof(ThunderRogue.ThunderRogueTeleStabState) || beside >= 0f && beside < SamePlace;
            bool right = counted && inPlace && flewThere && made && _fault == "" && (hostTouches ? here >= 1 && there >= 1 : here == 0 && there == 0);
            // This strike goes 2 units in a step of the physics and can pass a wizard without a touch, in the original game too. It went on to the end of its line, over a pit
            // (2026-12-29_03-00-51, 40.9 s). Nobody was met on either screen: it is played again, up to twice.
            if (!right && !hostTouches && !made && one.State == typeof(ThunderRogue.ThunderRogueTeleStrikeState) && counted && here == 0 && there == 0 && _fault == "" && passedBy < 2)
            {
                if (enemy != null) Blow(enemy);
                yield return Wait(ShownSec);
                Test.Moments.Forget(); // the wait for the touch that never came, else the good second one proved nothing (2026-12-29_13-28-19)
                yield return Try(index, hostTouches, passedBy + 1);
                yield break;
            }
            Tell(name, right, $"reactions on the host's screen / on the guest's: {here} / {(counted ? there.ToString() : "not told")}"
                + (off < 0f ? "" : $"; the guest's strike began {off:F2} units from where it stood{(inPlace ? "" : ", too far")}")
                + (beside < 0f && flewThere ? "" : $"; the guest's shot ended {beside:F2} units from the place of the host's{(flewThere ? "" : ", too far")}")
                + (begun ? made ? "" : ", its attack never came" : ", it has no such attack or no target") + (_fault == "" ? "" : ", error: " + _fault));
            if (one.Room == null && enemy != null) Blow(enemy);
        }

        // The name under which the enemy knows this state.
        internal static string StateOf(Enemy enemy, Type kind)
        {
            var states = enemy.fsm.states;
            foreach (var pair in states)
                for (var type = pair.Value.GetType(); type != null; type = type.BaseType)
                    if (type == kind) return pair.Key;
            return "";
        }

        // The attack of the enemy's present state that has the handler of the case touches the wizard, once it is there.
        // whom null: only whether it is there. Its own body stands for a crate: what counts is that it is no wizard.
        private static bool TryTouch(Enemy enemy, Entity? whom, bool stunned = false, bool struck = false)
        {
            if (_once != null && (enemy.fsm.currentState.GetType() != _kind || !Is(enemy.fsm.currentState, _once))) return false;
            // A blob can touch from its first step of the physics on, and is heard from that step on. Touched before, it was heard on the guest only, where
            // EnemyStateSync.SoundOfTheRoll makes up for that step (2026-12-28_14-48-08, 59.1 and 73.2 s).
            if (enemy.fsm.currentState is BlobRoller.BlobRollState roll && roll.spinAudio == null) return false;
            foreach (var attack in SceneThings.All<Attack>())
            {
                if (!HasHandler(attack.entityCollisionEventHandlers, enemy) && !HasHandler(attack.attackCollisionEventHandlers, enemy)) continue;
                if (whom != null && stunned) enemy.fsm.ChangeState("Hurt", true);
                if (whom != null) attack.AnnounceCollisionEvent((whom is Player wizard ? wizard.hurtBoxTransform : whom.transform).GetComponent<Collider2D>(), whom);
                if (whom != null && struck) enemy.fsm.ChangeState("Hurt", true);
                return true;
            }
            return false;
        }

        private static bool HasHandler(Delegate? handlers, Enemy enemy) =>
            handlers != null && handlers.GetInvocationList().Any(one => one.Method.DeclaringType == _kind
                && ReferenceEquals(enemy.fsm.currentState, one.Target));

        // The boss does nothing by itself on the host meanwhile.
        private void KeepStill(Entity boss, bool begins, bool inAttack = false)
        {
            if (!EnemyKept.Still(boss, begins, inAttack) && _fault == "") _fault = $"he was in {boss.fsm.currentStateName} and could not be kept still";
        }

        // Host: only while it is kept still. The guests' copies go there with the stream.
        private static void StandAt(Entity enemy, Vector2 at)
        {
            EnemyPlaces.Put(enemy, at);
        }

        private static void Blow(Entity enemy)
        {
            enemy.health.invulnerable = false;
            enemy.health.TakeDamage(new AttackInfo { skillID = "AttackMeets", damage = Deadly });
        }

        // What an earlier step left there stops shots and beams. In 2026-12-28_18-11-44 and _19-12-48 a thunder mage's beam ended after half a unit on the host
        // and went 8.5 units on the guest, over ground that was free on both as the test began, and no recording says at what. So each screen
        // says it whenever that changes.
        private string? _stands; // null: not said yet
        private void TellWhatStands()
        {
            string stands = string.Join(", ", Physics2D.OverlapCircleAll(_home, 5f, ChaosCollisions.layerAllWallAndObst)
                .Select(c => $"{c.transform.root.name}/{c.name} at {Text(c.bounds.center.x)},{Text(c.bounds.center.y)}").OrderBy(s => s, StringComparer.Ordinal).ToArray());
            if (stands != _stands) Test.Note("stands-there", stands == "" ? "nothing" : stands);
            _stands = stands;
        }

        // A thunder mage's beam that ends early says at what: the notes above are taken between the steps, and what stopped it can come and go within one.
        private static void BeamIsMeasured(IonSpike __instance, Vector2 __result)
        {
            const float Short = 2f, Around = 0.3f;
            if (Vector2.Distance(__instance.transform.position, __result) > Short) return;
            Plugin.Log.LogInfo($"[AUTOTEST] note beam-stopped at {Text(__result.x)},{Text(__result.y)} by " + string.Join(", ",
                Physics2D.OverlapCircleAll(__result, Around, ChaosCollisions.layerUpperWallAndObst).Select(c => $"{c.transform.root.name}/{c.name}").ToArray()));
        }

        // Free ground for the enemy, and behind the host's wizard for the other one.
        private bool FindRoom()
        {
            for (int angle = 90; angle < 450; angle += 15)
            {
                _up = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                _aside = _home - 2.5f * _up;
                if (IsFreeWay(_home, _up, 2f * Beside) && IsFreeWay(_home, -_up, 4f)) return true;
            }
            return false;
        }

        private static bool IsFreeWay(Vector2 from, Vector2 way, float far) =>
            Physics2D.CircleCast(from, 1f, way, far, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            _quiet = true;
            if (isNew) TellWhatStands();
            if (isNew) Diagnostics.SyncRecorder.StepOver(StrikeHeld);
            if (order[1] == PartnerAway || order[1] == PartnerBack)
            {
                if (!Test.IsHostRole) ObeyPartnerComes(order, isNew);
                return;
            }
            if (order[1] == PartnerArm || order[1] == PartnerStrike)
            {
                if (!Test.IsHostRole) ObeyPartner(order, isNew);
                return;
            }
            if (order[1] == BarrierArm || order[1] == BarrierGo)
            {
                if (!Test.IsHostRole) ObeyBarrier(order, isNew);
                return;
            }
            if (order[1] == WallsArm || order[1] == WallsSay)
            {
                ObeyWalls(order, isNew);
                return;
            }
            if (order[1] == LeaveArm || order[1] == LeaveSay)
            {
                if (Test.IsHostRole) return;
                if (order[1] == LeaveSay)
                {
                    if (!isNew) return;
                    EnemyStateSync.AimsOnlyAtOnce = false;
                    EnemyStateSync.AimsLateSec = 0f;
                    _gale = _notesWay = _notesShot = _landsByWord = false;
                    _aims = null;
                    if (order[2] == Stops)
                    {
                        Answer(order, StopNow());
                        NoteStop(false);
                        return;
                    }
                    if (order[2] == TurnCase)
                    {
                        AttackDice.RollBeforeTurn = false;
                        Answer(order, Turns());
                        return;
                    }
                    if (order[2] == ClapCase)
                    {
                        Answer(order, HandNow());
                        return;
                    }
                    if (order[2] == Begun)
                    {
                        Answer(order, BegunNow());
                        _begun = null;
                        return;
                    }
                    if (order[2] == OneShot)
                    {
                        Answer(order, ShotNow());
                        return;
                    }
                    if (order[2] == Hunts)
                    {
                        Answer(order, HuntsNow());
                        _hunted = null;
                        return;
                    }
                    if (order[2] == Way)
                    {
                        Answer(order, WavePlacesNow());
                        _wavePlaces = null;
                        return;
                    }
                    if (order[2] == Strokes || order[2] == Lifts)
                    {
                        Answer(order, _strokes == null || _strokes.Count == 0 ? "none" : string.Join("/", _strokes.ToArray()));
                        _strokes = null;
                        return;
                    }
                    if (order[2] == Unmade)
                    {
                        Answer(order, (_tookAt < 0 ? "none " : "taken ") + _blasts);
                        _tookAt = -1;
                        return;
                    }
                    if (order[2] == LeapCase)
                    {
                        Answer(order, LeapsNow());
                        return;
                    }
                    if (order[2] == ArmorAgain)
                    {
                        Answer(order, _armorBroke.ToString());
                        return;
                    }
                    if (order[2] == Storms)
                    {
                        EnemyStateSync.HoldsStates = false;
                        Answer(order, StormNow());
                        StormOver();
                        return;
                    }
                    if (order[2] == Back)
                    {
                        Answer(order, BackNow() + (ArrowEnds.EndedInFlight.Contains(MiddleArrow) && GoneLook.StillThere.Count == 0 ? "/" + ByWord : "") + "/" + Far + Exact(_backFar));
                        NoteBack(false);
                        HideShield();
                        return;
                    }
                    if (order[2] == Lone)
                    {
                        Answer(order, LoneNow());
                        NoteLone(null);
                        return;
                    }
                    if (order[2] == Orbs)
                    {
                        _countsSparks = false;
                        ShotPlaceSync.HearsLate = false;
                        Answer(order, _sparks + "/" + PoolNumbers() + "/" + OrbWays() + "/" + _flights.Count(f => f.Turned) + "/" + Diagnostics.TurnRecorder.WentOnTurning);
                        return;
                    }
                    if (order[2] == Traps)
                    {
                        Answer(order, _wentOff == 0 ? "none" : TrapsNow());
                        _standsAside = false;
                        return;
                    }
                    if (order[2] == Bolt)
                    {
                        Answer(order, StruckNow() + (_boltTouches.Length == 0 ? BothDone : "/not touched"));
                        ExpectBolt();
                        return;
                    }
                    if (order[2] == Shurikens)
                    {
                        Answer(order, TurnsNow() + (_touched ? BothDone : "/not touched"));
                        NoteShurikens(false);
                        return;
                    }
                    if (order[2] == OneAim && order.Length > 3 && order[3] == TwoLooksCase)
                    {
                        Answer(order, ShardsNow());
                        return;
                    }
                    Answer(order, order[2] == Gale ? SwirlsNow() + " " + WallsNow() : order[2] != Aims && order[2] != OneAim ? Leaves() : (_ways.Count == 0 ? "none" : string.Join("/", _ways.Select(w => Exact(w.x) + ":" + Exact(w.y)).ToArray()))
                        + (order[2] == OneAim ? ";" + string.Join("/", _own.Select(w => Exact(w.x) + ":" + Exact(w.y)).ToArray()) : ""));
                }
                else if (!isNew) WatchStop();
                else
                {
                    NoteStop(order[2] == Stops);
                    _strikes = _early = _left = _landed = _atNobody = 0;
                    _landsByWord = order[2] == "";
                    _begun = order[2] == Begun ? new Dictionary<int, Vector2>() : null;
                    AttackDice.Turned.Clear();
                    NoteBack(order[2] == Back);
                    ArrowEnds.EndedInFlight.Clear();
                    GoneLook.StillThere.Clear();
                    HideShield();
                    if (order[2] == Back) ShowShield(new Vector2(Number(order[3]), Number(order[4])));
                    _armorBroke = 0;
                    if (order[2] == Storms) StormBegins(int.Parse(order[3]));
                    AttackDice.RollBeforeTurn = order[2] == TurnCase;
                    _ways.Clear();
                    EnemyStateSync.AimsOnlyAtOnce = order[2] == Aims;
                    EnemyStateSync.AimsLateSec = order[2] == Aims && BossesAim[int.Parse(order[3])].WordLate ? BossesAim[int.Parse(order[3])].NoWord ? EnemyStateSync.NeverSec : WordLateSec : 0f;
                    _aims = order[2] == Aims ? BossesAim[int.Parse(order[3])].State : null;
                    _sides = _aims != null && BossesAim[int.Parse(order[3])].Sides;
                    _line = _aims != null && BossesAim[int.Parse(order[3])].Line;
                    _begins = _aims != null && BossesAim[int.Parse(order[3])].Begins;
                    _places = _aims != null && BossesAim[int.Parse(order[3])].Places;
                    _bursts = _aims != null && BossesAim[int.Parse(order[3])].Bursts;
                    StrikeInFlight(_aims != null && BossesAim[int.Parse(order[3])].InFlight);
                    _partsLate = EnemyStateSync.AimsLateSec > 0f ? BossesAim[int.Parse(order[3])].Parts : 0;
                    if (EnemyStateSync.AimsLateSec > 0f) Diagnostics.SyncRecorder.StepApart("the host's word of a boss's aim is late or lost");
                    _noWord = _aims != null && BossesAim[int.Parse(order[3])].NoWord;
                    _dueAt = -1f;
                    _ahead = _aims != null && BossesAim[int.Parse(order[3])].Ahead;
                    _turned = false;
                    _mirrored = _aims != null && BossesAim[int.Parse(order[3])].Mirrored;
                    _mayDashAt = _toldAt = 0f;
                    if (_ahead) Diagnostics.SyncRecorder.StepApart("the fire boss dashes late and slides early");
                    Array.Clear(_swirls, 0, _swirls.Length);
                    _atWalls.Clear();
                    _gale = order[2] == Gale;
                    NoteLone(order[2] == Lone ? order[3] : null);
                    _notesWay = order[2] == OneAim;
                    _shards.Clear();
                    _own.Clear();
                    _notesShot = order[2] == OneShot;
                    _ball = null;
                    _extraBall = order[2] == OneShot && order.Length > 3 && order[3] == ExtraBall;
                    _extraMade = false;
                    _aimsSince = 0f;
                    _touched = false;
                    NoteShurikens(order[2] == Shurikens);
                    _wentOff = 0;
                    _trapWays.Clear();
                    _standsAside = order[2] == Traps;
                    ExpectBolt();
                    if (order[2] == Bolt)
                    {
                        // With one of the host's this copy touches both, with two only one.
                        // Late: its own wizard, for a shot at a friend waits for the word (FriendShots).
                        _boltTouches = order[4] == "2" ? new[] { 0, Guest } : new[] { order[3] == Late ? Guest : 0 };
                        _holdsBoltWords = order[3] == Late;
                        _boltWordsDue = _holdsBoltWords ? 0 : int.Parse(order[3]);
                    }
                    _countsSparks = ShotPlaceSync.HearsLate = order[2] == Orbs;
                    Diagnostics.TurnRecorder.WentOnTurning = 0;
                    _sparks = 0;
                    PoolUses.Numbers.Clear();
                    _flights.Clear();
                    _hunted = order[2] == Hunts ? new Dictionary<int, int>() : null;
                    _wavePlaces = order[2] == Way ? new Dictionary<int, Vector2>() : null;
                    _strokes = order[2] == Strokes || order[2] == Lifts ? new List<string>() : null;
                    _copyStood = null;
                    ForgetTheHand();
                    _tookAt = -1;
                    _blasts = 0;
                }
                if (order[1] == LeaveArm && order[2] == ClapCase) SleepBeforeTheStroke();
                if (order[1] == LeaveArm && order[2] == Unmade) TakeOneBack();
                if (order[1] == LeaveArm && order[2] == Lifts) HoldAside();
                if (order[1] == LeaveArm && order[2] == Bolt) LetBoltWordsGo();
                if (order[1] == LeaveArm && order[2] == Shurikens && !_touched) _touched = TouchWithShuriken(1);
                if (order[1] == LeaveArm && _extraBall && !_extraMade && !(_extraMade = MakeExtraBall())) return;
                if (order[1] == LeaveArm && (order[2] == Shurikens || order[2] == Traps || order[2] == Bolt || order[2] == Hunts || order[2] == Way || order[2] == Strokes || order[2] == Lifts || order[2] == Unmade || order[2] == OneAim || order[2] == OneShot || FightingBoss() != null)) Answer(order, Ready);
                return;
            }
            if (order[1] == PartsArm || order[1] == PartsSay)
            {
                if (Test.IsHostRole || !isNew) return;
                if (order[1] == PartsArm)
                {
                    _throws = new Dictionary<int, Vector3>();
                    Answer(order, Ready);
                    return;
                }
                Answer(order, _throws == null || _throws.Count == 0 ? "none" : string.Join("/",
                    _throws.Select(p => $"{p.Key}:{Text(p.Value.x)}:{Text(p.Value.y)}:{Text(p.Value.z)}").ToArray()));
                _throws = null;
                return;
            }
            if (isNew && order[1] == Arm)
            {
                var one = Cases[int.Parse(order[2])];
                _kind = one.State;
                _once = one.Once;
                _late = one.Late && !Test.IsHostRole;
                _behind = one.Behind;
                _loses = one.Lost && !Test.IsHostRole;
                _slow = one.Slow && !Test.IsHostRole;
                AttackTouchSync.NoShotComes = one.Ended && !Test.IsHostRole;
                _reactions = 0;
                _struckOff = AttackTouchSync.ShotEndedAside = -1f;
                _touched = false;
            }
            if (Test.IsHostRole || Wizard(0) == null || Wizard(Guest) == null) return;
            if (ObeyFalls(order, isNew) || ObeyGlow(order, isNew)) return;
            if (order[1] == Parts)
            {
                if (isNew)
                {
                    _parts = 0; // of the case before
                    WavePieces.HiddenPieces = 0;
                    GoneLook.StillThere.Clear();
                    _partOf = InParts[int.Parse(order[2])].State;
                    _effect = InParts[int.Parse(order[2])].Effect;
                    AskFar(InParts[int.Parse(order[2])], order.Length > 3 ? order[3] : "", false);
                    _sound = InParts[int.Parse(order[2])].Sound;
                    _quickBeam = InParts[int.Parse(order[2])].Beam;
                    _hum = InParts[int.Parse(order[2])].Hum;
                    _hums = 0;
                    _hearsLate = InParts[int.Parse(order[2])].Late;
                    _hearsAfterFirst = _hearsLate && InParts[int.Parse(order[2])].First;
                    _madeIn = InParts[int.Parse(order[2])].MakeIn;
                    _make = InParts[int.Parse(order[2])].Make;
                    _addsUp = InParts[int.Parse(order[2])].Second;
                    _slowsWithDeath = InParts[int.Parse(order[2])].Slows;
                    _hearsAfter = InParts[int.Parse(order[2])].After > 0 && !InParts[int.Parse(order[2])].Doomed && !_slowsWithDeath ? InParts[int.Parse(order[2])].After + 1 : 0;
                    _copyAttacks = false;
                    _dots = 0;
                    _dotClock = InParts[int.Parse(order[2])].OnTheDot ? InParts[int.Parse(order[2])].Clock ?? "" : null;
                    DeathsLate(InParts[int.Parse(order[2])].Doomed, InParts[int.Parse(order[2])].DeathComes is var sec && sec > 0f ? sec : DoomedLate);
                    LaserOrbs.Held = 0;
                    _naps = 0;
                    _bladesLate = InParts[int.Parse(order[2])].Blades;
                    _napClock = InParts[int.Parse(order[2])].Stands ? InParts[int.Parse(order[2])].Clock : null;
                }
                if (InParts[int.Parse(order[2])].CutsRest) WatchRest(isNew);
                if (InParts[int.Parse(order[2])].InFirstFrame) KeepInFirstFrame();
                if (isNew) _lies = false;
                if (InParts[int.Parse(order[2])].Wakes && (isNew || !_lies))
                {
                    var copies = EnemyStateSync.Puppets.Where(one => one != null && one.Entity != null && !one.HostDead && one.Entity.GetType().Name == InParts[int.Parse(order[2])].Enemy).ToList();
                    _lies = copies.Count > 0 && copies.All(EnemyStateSync.WakesWithTheBlow);
                    if (!_lies) return;
                }
                if (isNew && InParts[int.Parse(order[2])].Held)
                {
                    EnemyStateSync.HoldsFor = InParts[int.Parse(order[2])].Behind ? InParts[int.Parse(order[2])].Hides ? HidesLateSec : BehindSec : InParts[int.Parse(order[2])].Soon ? SoonHeldSec : HeldSec;
                    EnemyStateSync.HoldsStates = true;
                    // Much later than a copy ever is by itself: the comparison must know (WindZoneEnemy's Idle, 2026-12-28_07-43-09, 148.6 s).
                    if (InParts[int.Parse(order[2])].Behind) Diagnostics.SyncRecorder.NewsHeld(_saysHeld = true);
                }
                if (InParts[int.Parse(order[2])].Room == null || FightingBoss() != null) Answer(order, Ready);
            }
            else if (order[1] == MinionArm)
            {
                if (isNew)
                {
                    _landings = EnemyStrikes.TakenBack = _hearsAfter = 0;
                    GoneLook.StillThere.Clear();
                    _hearsLate = _hearsAfterFirst = false;
                    _minionLate = order[2] == "late";
                    _coffins = order.Length > 3 && order[3] == OfCoffin;
                    _landsLate = -1f;
                }
                EnemyStateSync.HoldsFor = LandsHeldSec;
                EnemyStateSync.HoldsStates = !_minionLate;
                Answer(order, Ready);
            }
            else if (order[1] == Landings)
            {
                EnemyStateSync.HoldsStates = _minionLate = false;
                _landsLate = -1f;
                Answer(order, $"{_landings - EnemyStrikes.TakenBack + GoneLook.StillThere.Count} {EnemyStrikes.TakenBack}");
            }
            else if (order[1] == RestSay)
            {
                if (isNew) LetRestsGo();
                Answer(order, _rested.ToString("F3", CultureInfo.InvariantCulture));
            }
            else if (order[1] == Count && order[2] == "")
            {
                DeathsLate(false);
                Answer(order, $"{_parts - EnemyThrows.TakenBack - EnemyStrikes.TakenBack - WavePieces.HiddenPieces + GoneLook.StillThere.Count} {EnemyThrows.TakenBack + EnemyStrikes.TakenBack + WavePieces.HiddenPieces} {EnemyStrikes.EchoesTakenBack} {_passedOver} {_hums} {_dots} {LaserOrbs.Held} {ShieldsLeft()} {_parts} {_naps} {(_lies && !EnemyStateSync.Puppets.Any(one => one != null && one.WakesAtBlow) ? 1 : 0)}");
                _dotClock = _napClock = null;
                _bladesLate = false;
            }
            else if (order[1] == Arm)
            {
                if (Cases[int.Parse(order[2])].Room == null || FightingBoss() != null) Answer(order, Ready);
            }
            else if (order[1] == Count) Answer(order, string.Format(CultureInfo.InvariantCulture, "{0} {1:F2} {2:F2}", _reactions, _struckOff, AttackTouchSync.ShotEndedAside));
            // Also one that has no health any more. A thunder rogue that nobody stops runs over the pit and dies there, 50 ms after its attack has begun: heard of before the copy
            // here struck, it was left out, and "its attack never came", three tries in a row (2026-12-29_20-14-09, 100.7, 116.3 and 131.9 s; its attack was there for 50 ms).
            else if (order[1] == Touch && !_touched)
                foreach (var enemy in EnemyStateSync.Puppets.Where(one => one != null).Select(one => one.Entity).OfType<Enemy>().Where(one => one != null).ToList())
                    if (enemy.fsm != null && TryTouch(enemy, Cases[int.Parse(order[2])].Thing ? enemy : Wizard(Cases[int.Parse(order[2])].Touched)))
                    {
                        _touched = true;
                        Answer(order, Ready);
                        break;
                    }
        }

        private void NotTried(string name)
        {
            if (!_told.Contains(name) && Mine(name)) Tell(name, false, "not tried");
        }

        private static IEnumerable<string> AllNames()
        {
            yield return GaleWalls;
            yield return PartsCase;
            yield return WallsCase;
            foreach (var one in BossesAim) yield return one.Name;
            foreach (var one in StormCases) yield return one.Name;
            yield return DrumCase;
            yield return NobodyCase;
            yield return NoDashCase;
            yield return DashPlace;
            yield return ArmorAgain;
            yield return RisePlace;
            yield return GlowStays;
            yield return GlowGoesOut;
            foreach (var one in Falling) yield return one.Name;
            yield return GaleCase;
            yield return BallsCase;
            yield return RailCase;
            yield return BackCase;
            yield return BackEndsCase;
            yield return MinionCase;
            yield return MinionLateCase;
            yield return CoffinCase;
            yield return CoffinLateCase;
            yield return ShurikenCase;
            yield return TrapsCase;
            yield return BoltOneCase;
            yield return BoltTwoCase;
            yield return BoltLateCase;
            yield return MageWaveCase;
            yield return WayCase;
            yield return Strokes;
            yield return Lifts;
            yield return Unmade;
            yield return BossWavesCase;
            yield return DecoyCase;
            yield return KilledCase;
            yield return EvadeCase;
            yield return StunnedCase;
            yield return ClapCase;
            foreach (var one in AimedAt) yield return NameOf(one);
            yield return LeapCase;
            foreach (var one in MinionsAim) yield return one.Name;
            yield return TwoLooksCase;
            foreach (var one in ShootsAt) yield return one.Name;
            foreach (var one in InParts) yield return one.Name;
            for (int i = 0; i < Cases.Length; i++)
                foreach (bool hostTouches in new[] { true, false })
                    if (hostTouches || !Cases[i].OnlyHost) yield return NameOf(i, hostTouches);
        }

        public override Func<IEnumerable<string>> StepNames => () => AllNames().Concat(new[] { OrbsCase, TurnCase, PartnerCase, PartnerComes, BarrierCase });

        // A boss's room is loaded anew only from another one, and a step can leave its enemy there: from the first room on again.
        protected override bool AllAgain => true;
        protected override void BeginsAgain()
        {
            _told.Clear();
            _fault = "";
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return;
            foreach (string name in AllNames()) NotTried(name);
        }
    }
}
#endif
