#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ground-aims          in an empty boss room
    // ground-aims-versus   in the arena, the stuns only
    //   places-<enemy>     its attack comes down where a wizard stands. On the guest every wizard is taken to stand three units
    //                      further right as it aims; the attack must come down at the host's places all the same.
    //                      Each place is held back there until the copy has waited 0.1 s for it: every one comes too late
    //   late-<enemy>       those that aim later (AimLater). The host's enemy is stunned right after it has aimed, and the place reaches the guest only
    //                      when the blow has ended the attack there. What the host's made hurts all the same, so the guest shows it there too
    //   places-GhoulLarge  it lunges and strikes three times where it stands then, on the guest at the host's places
    //   late-rest-<enemy>  the blow comes after the third of a series, and the guest has none of the three by then: all three come down there after the attack.
    //                      Without it: in GroundAims.MakeLate write "if" for "while", and in Take leave out the last line. Expected then: fewer on the guest than the host's 3.
    //   overdue-<enemy>    the same and the big ghoul. The place arrives 0.43 s late while the attack runs. The copy does not wait that long: it goes on
    //                      without the aim, and the attack comes down at the host's place when that is here
    //   throws-overdue-EarthArcher, -EarthRogue  the copy that goes on without the aim is seen to throw all the same: the picture of the host's as it throws
    //   lands-*-EarthArcher  in each of the three: the bomb rolls how far beside that place it lands, and does so alike on both screens
    //   lands-*-EarthRogue  the burrow: each blast comes up where the host's does, though the copy's body is still on its way there
    //   lands-*-EarthRogue-caltrops  the caltrops, which stop at whatever is in their way. On the guest each is thrown two units beside where its own
    //                      way ends, and must lie where the host's lies all the same
    //                      A super coffin and a big ghoul attack by themselves before that, and again at once: the place of the first attack comes
    //                      when the copy is in the second
    //   rush-IceBoss       the ice boss makes its sword where it stands as it rushes off. The guest's copy begins that late, when its body is shown
    //                      further on already
    //   lances-IceBoss     the ice boss is pushed on as soon as his lances hang there: the guest's hang where the host's do
    //   no-way-LaserOrb    after its attack the host's laser orb finds nowhere to go, and keeps the picture of its attack; the guest's could go anywhere, and keeps it too
    //   arcs-burst-once     a mage's five arcs of fire, each of whose touches of a wizard comes twice on the guest: the second one makes no burst. Without the fix (ArcBursts, MayBurst: return true): one more each
    //   finds-way-LaserOrb  then the host's finds a way and the guest's own look would find none: both are in the picture Idle
    //   *-ThunderRogue-2, -3  its lightning strikes where it arrives, and the trail of its stab ends there
    //   nobody-<enemy>     a blizzard, a leap and a wind archer's volley that the host's enemy begins without a target. The guest's does the same, and at once
    //   ice-then-blow      a freeze and, a frame later, a blow. Both reach the guest in one frame; its wizard is stunned after it, not frozen
    //   ice-and-blow       both in one frame on the host. There the ice comes last, so on the guest too
    //   ice-then-scratch   a freeze and, a frame later, a hit that does not stun and so breaks the ice. Both reach the guest in one frame; free on both
    //   ice-and-scratch    both in one frame on the host, where the ice then stays. They reach the guest a frame apart; frozen on both
    //   ice-scratch-blow   a freeze, a hit that breaks the ice, and once the host's wizard is out of it a blow. All three reach the guest in one frame; both are
    //                      stunned, and still are a tenth of a second later
    //   press-as-the-ice-breaks  a hit that breaks the ice, and in the same frame of the guest the news that the host's wizard is free. The guest's player presses in the next
    //                      frame, and the wizard casts there as on the host. Without the line with IsWayOut in PlayerStateSync.EndStun: no cast on the guest
    //   ice-until-the-hosts  the host's wizard freezes, and on the guest its ice is over 0.15 s sooner: the copy stays in it until the host's is free. In play
    //                      it is the host's ice that lasts longer, by a long frame
    //   ice-turns          the guest's wizard strikes the host's, first on the guest's screen alone: that turns nobody. Then the host's is struck too and freezes, and looks to
    //                      the attacker on both screens, from the first frame of the ice. Without the fix (WizardHit.TurnsWhomItHits, only if Stunned): it freezes there and looks where it
    //                      did. That its own blow turns nobody is the game's own doing (HitEffects.EffectsShown), and no repair is behind it
    //   ice-as-it-stands   the guest's wizard turns where it stands, and in the frame in which the host's copy follows it is struck from the left there and freezes. It looks left in the ice
    //                      on both screens. Without the fix (WizardFacing.HurtDirectionPostfix, without PressFacing.IsStruck): on the host it has turned back before the ice is there
    //   ice-without-a-stun  the guest's wizard turns, and in that frame the host's copy, which looks another way, is frozen by a hit that does not stun. In the ice it looks where the host's does on
    //                      its player's screen too, from the first frame. Without the fix (WizardHitSync, without FreezesAsItLooks): where its player had turned it
    //   zone-as-the-host-says  versus. A zone that charges the signature on both screens. A wizard that touches the guest's alone makes no chime there, its own no more than the host's; one that
    //                      touches the host's chimes on the guest's screen, once. Without the fix (SignatureZone.Enters: return true): two chimes for the touches there, none for the host's
    //   wizard-turns-with-its-picture  the host's wizard stands and turns to the left and down, three times. No frame of the guest may show either picture the wrong way round.
    //                      Without the fix (LateTurns.Tick: Mirror(wizard) alone, no anim.Update): one frame at each turn
    //   hosts-own-turns-at-once  the host's wizard is struck from above and, a frame later, from the left; then from the left and from the right; then as at first. The host draws it
    //                      to the right side in the very frame of each second blow, as a Heroic Leap that lands gives it. Without the fix (LateTurns.Tick: return on the host): the other way round, all three
    //   struck-as-it-falls  a blow from the left, then one from above with which the host's wizard falls. The guest's copy falls before it hears of the second: with that it lies on its
    //                      back at once. Without the fix (WizardHitSync.Show, without StruckAsItFell): HurtRight in that frame
    //   struck-in-its-fall  the host's wizard is struck from the left and falls; on its way down three more blows turn it up, to the left and up. It keeps the picture with which it fell
    //                      on both screens, and that never begins again. Without the fix (WizardHitSync.Show, without stunnedThere): the guest begins it three times
    //   blow-that-was-overtaken  two blows of one frame on the host's wizard, from the left and then from above. The guest is shown the second first, as when the first copy of the other is lost.
    //                      It never looks to the left there. Without the fix (HitNews.StillTurns: return true): it does, until CopyFacing turns it back
    //   called-in-flight   the host's wizard falls, and right after its flight back both are put over the strip of the boss room. On the guest its own wizard crosses it first, while the
    //                      copy still flies: the game calls the copy to a place that this screen picks. The flight ends right then, and must end where the host's wizard is.
    //                      Without the fix (BossRoomGathering.PutBack, without the line with _flewTo): two to five units beside it
    //   stun-of-two-blows  two blows in one frame hit the guest's wizard, a long stun and a short one. The host's wizard has stood
    //                      for long and gets the short one; the guest's began to stand just now and kept most of the long one
    //   stars-from-the-left  the same wizard, as if no blow had ever turned it anywhere but to the left, has stars over it on both screens
    //   mirrored-with-the-blow  it looked to the right, and is drawn to the left in the very frame of the blow. Without the fix (LateTurns.Tick: return at once): Right
    //   turned-with-its-picture  a ghoul that strikes to the right is hit from the left, three times. No frame of the guest may show the picture of its attack to the left.
    //                      Without the fix (LateMirror.Waits: return false): each of the three shows it for a frame
    //   held-shots-fly-on  a shot that ended while HostsWord held it flies in its next use, and one that was held before its Start goes its whole way.
    //                      Without the fixes: HostsWord.cs without the patch of OnEnable: the first way is 0. Without the one of Start: the second is under 1. Without FlightStarts: the
    //                      water shot flies while it is held, and stands afterwards
    //   stun-starts-at-once  the guest's animation of the stun runs from the frame of the blow, as the host's does
    //
    // Without the fixes: GroundAims.cs, Same: told = false instead of SamePlace(...): places-* fail. The last arrow of a shower comes in the
    // frame before its state ends, and the archer dies right after: sent with the state, that place never arrived.
    // EnemyStateSync.cs without GroundAims.Waits: the attacks that aim later fail, without WaitsToBegin those that aim as they begin.
    // GroundAims.cs, Leaves: return at once: late-* fail.
    // GroundAims.cs, MakeAt without the anim.Update: the comparison fails: late-EarthArcher, -EarthRogue and -ThunderRogue stand in the picture of
    // their attack while they are stunned.
    // EnemyStateSync.cs, WaitsToBegin only if !first: places-BlobSpitter, -ThunderLancer and -FrostLancer fail ("without waiting"): an enemy that attacks as
    // soon as it is there took whatever place it had.
    // AttackDice.cs, without the line of the EarthArcher: lands-* fail (up to 1.8 units apart).
    // GroundAims.cs, BlastComesUp: return true after "__state = null": places-, late- and overdue-EarthRogue-2 and lands-*-EarthRogue fail.
    // CaltropLanding.cs, Hear: return at once: lands-*-EarthRogue-caltrops fail, two units apart.
    // EnemyStateSync.cs, PrepareMove, without the IceBossIceSwordState: rush-IceBoss fails, a unit or more apart. Without the IceBossIceLanceState: lances-IceBoss fails.
    //   shard-ring-IceBoss each orb of his great barrage that touches a wizard bursts beside him into twelve shards, and none of them ends at him at once
    // ShotPlaceSync.cs, ShowOrb: without NoteTouches: shard-ring-IceBoss fails, one shard of each ring ends at the wizard on the guest.
    // RoamWays.cs, MayLook: return true at once: no-way-LaserOrb and no-way-* fail. HasLooked: return after the part of the host: finds-way-LaserOrb and finds-way-* fail.
    // GroundAims.cs, IsInUse: leave out the first line of the condition: late-SuperCoffin and overdue-GhoulLarge fail.
    // GroundAims.cs, Patch and AimsLater without the big ghoul: places-GhoulLarge and overdue-GhoulLarge fail.
    // GroundAims.cs, Patch without Drop and Stab: places-ThunderRogue-2 and -3 fail (three units apart). EnemyStateSync.cs, RunState without AimsInAStep: they fail
    // ("before the host's place was there"), and late- and overdue-ThunderRogue-2 and -3 too.
    // GroundAims.cs, AimsAsItBegins and Patch without the burrow: places-EarthRogue-2 fails.
    // GroundAims.cs, AimsAsItBegins without the wind archer: places-WindArcher fails.
    // GroundAims.cs, AimsLater without the earth lancer's spikes: late- and overdue-EarthLancer-2 fail, and places-EarthLancer-2 ("before the host's place was there").
    // GroundAims.cs, PassOver, without the two anim.Play: throws-overdue-* fail, the copy stays in the picture of its windup.
    // GroundAims.cs, Waits: never PassOver: overdue-* fail. AtTarget: return if there is no target: nobody-* fail.
    // WizardHitSync.cs, without FreezeNow: ice-then-blow fails. Without IceFollows: ice-and-blow fails. GuestReceive, without the
    // FreezeNow for Thaws: ice-then-scratch fails; without the line with BreaksIce: ice-and-scratch.
    // PlayerStateSync.cs, IceEnds: return true at once: ice-until-the-hosts fails, the copy is free for some frames before the host's.
    // Without ThawNow: ice-scratch-blow fails, the guest's wizard is free a frame after the blow.
    // GroundAims.cs, without SoundsLate and the sound in ThrowCaltrops: the comparison misses sounds of late-FrostArcher, -EarthLancer and -EarthRogue.
    // EnemySwings.cs, without SoundedSeq: it misses LancerAttackWindup of a lancer that is killed right after it struck, which comes up by chance.
    // Pictures: in late-* and overdue-* the copy waits in its attack or makes it late because the test holds the place back. GroundAims says so in the recording
    // (SaysHeld), and the comparison lists these pictures instead of judging them. What the attack makes is judged by the checks here.
    // WizardHitSync.cs, StunPrefix: return at once: stun-of-two-blows fails. CatchUp: no anim.Update: stun-starts-at-once fails.
    // StunPrefix without the lines about ___animLength: stars-from-the-left fails.
    //   shards-used-again-IceBoss   shards of his store that the host's word had ended on the guest's screen fly again at their next use. Without the fix (StoredShots) they hang still there
    [Scenario("ground-aims")]
    [Scenario("ground-aims-versus")]
    internal sealed class GroundAimsProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Aim = "aim", Say_ = "say", Stun = "stun", Ready = "ready", LateAim = "late", LateRest = "late-rest", Overdue = "overdue", Nobody = "nobody", Ice = "ice", Apart = "apart", Three = "three", Outlast = "outlast", Rush = "rush", Way = "way", Lances = "IceBossIceLance", None = "none";
        private const string Burrow = "EarthRogueBurrowAttack", Spear = "EarthLancerSpearSpike", Caltrops = "EarthRogueEarthCaltrop", Sword = "IceBossIceSword", BigGhoul = "GhoulLarge", Drop = "ThunderRogueThunderDrop", Stab = "ThunderRogueTeleStrike";
        private const float LimitSec = 20f, StateSec = 8f, SamePlace = 0.1f, ShiftBy = 3f, StunAfter = 0.02f, HoldBack = 0.1f, StunSec = 3f, OverdueBy = 0.43f, SettleSec = 0.3f;
        private const float LongStun = 4f, ShortStun = 0.2f, StandSec = 20f;
        // StunSec: the enemy dies in its stun, which lasts half of this, and not as it gets up. OverdueBy: longer than a copy waits (0.3 s),
        // but within the 0.5 s in which the comparison of the screens looks for the same attack.
        private static readonly string[] Kinds = { "ThunderMage", "FrostArcher", "FlameMage", "EarthArcher", "EarthRogue", "ThunderRogue",
            "EarthLancer", "BlobSpitter", "EarthMage", "FlameLancer", "FlameArcher", "ThunderLancer", "ThunderLancer", "FrostMage", "SuperCoffin",
            "Lancer", "EarthLancer", "WindLancer", "FrostLancer", "ThunderMage", "EarthRogue", BigGhoul, "WindArcher", "ThunderRogue", "ThunderRogue" };
        private static readonly string[] States =
        {
            "ThunderMageThunderBlast", "FrostArcherArrowShower", "FlameMageFirePillar", "EarthArcherPoisonBomb", "EarthRogueEarthCaltrop", "ThunderRogueShockBomb",
            "EarthLancerTremorLance", "NeutralBlobSpit", "EarthMageThrowBoulder", "FlameLancerThrownFireball", "FlameArcherThrowFlame", "ThunderLancerGroundShock",
            "ThunderLancerThunderJavelin", "FrostMageSummonBlizzard", "Attack",
            "NeutralLancerLeapAttack", Spear, "WindLancerWindSlam", "FrostLancerIceWave", "ThunderMageThunderWave", Burrow, "Attack", "WindArcherWindVolley", Drop, Stab
        };

        private static readonly string[] AimLater = { "ThunderMageThunderBlast", "FrostArcherArrowShower", "EarthLancerTremorLance", "EarthArcherPoisonBomb",
            Caltrops, "ThunderRogueShockBomb", "Attack", Burrow, Spear, Drop, Stab };

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("GroundAims", true, 0);
        private static GroundAimsProof? _running;
        private const float CaltropsBeside = 2f, CaltropRests = 0.25f; // a body comes to rest in the physics step after its way has ended
        // Where the poison bombs and caltrops of this step land here or the blasts of the burrow came up. Apart, as the ice boss is always there: its swords.
        private static readonly List<Vector2> _bombs = new List<Vector2>(), _swords = new List<Vector2>();
        private static readonly HashSet<EarthExplosion> _blasts = new HashSet<EarthExplosion>(); // those that are counted already
        private static readonly AccessTools.FieldRef<IceBoss.IceBossIceSwordState, IceSword> SwordOf =
            AccessTools.FieldRefAccess<IceBoss.IceBossIceSwordState, IceSword>("currentIS");
        // The picture in which the enemy of this step was first seen to throw here: which one, and how far it is.
        private static string _throwing = None;
        private static readonly AccessTools.FieldRef<IceBoss.IceBossIceLanceState, Transform> LancesAt = AccessTools.FieldRefAccess<IceBoss.IceBossIceLanceState, Transform>("spawnTransform");
        private static readonly AccessTools.FieldRef<Enemy.RoamState, int> Tries = AccessTools.FieldRefAccess<Enemy.RoamState, int>("maxRetries");
        private const float Push = 0.6f, OrbSec = 1f;
        private static readonly string[] SeenToThrow = { "EarthArcherPoisonBomb", "EarthRogueEarthCaltrop" };
        private const float SamePart = 0.05f;
        private readonly BoolVarStatMod _noSkills = new BoolVarStatMod("GroundAims", true, 0);
        private bool _stands, _wasHurt, _atOnce;
        private string _drawn = ""; // guest: the side to which its wizard is drawn in the frame of the blow
        private string _stars = "";
        private static readonly AccessTools.FieldRef<Entity.HurtState, float> StunLength = AccessTools.FieldRefAccess<Entity.HurtState, float>("animLength");
        private int _standing; // guest: the animation of its wizard before the blow
        private float _stun;
        private bool _iceAsked; // guest: it has not yet said how the ice ended
        private float _shown;

        public GroundAimsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerStateSync), "EndStun"), prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(BeforeTheStunEnds)));
            _bombs.Clear();
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireArc), "OnTargetHit"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(TouchesTwice)) { priority = Priority.Last });
            if (!test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireExplosion), "SpawnExplosion"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(ArcBurst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "InitThrow"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(Thrown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthRogue.EarthRogueBurrowAttackState), "CreateExplosion"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(Blasts)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownCaltrop), "OnLanding"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(CaltropLies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossIceSwordState), "CreateIceSword"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(SwordMade)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossIceLanceState), "SpawnLances"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(LancesMade)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy.RoamState), "OnEnter"),
                postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(HasLookedForAWay)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossWaterBarrageState), "CreateUltBurst"), prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(RingBegins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShotPlaceSync), "NoteTouched"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(OrbTouched)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleCollision"), prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(ShardEnds)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleCollision"), prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(ShardMayTouch)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PropSync), nameof(PropSync.EndShot)), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(WordEnds)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceShard), "ReleaseIceShard"), prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(ShardFlies)));
            ClearRings();
            ArmAgain(false);
            _walker = null;
            _throwing = None;
            if (test.IsHostRole)
                foreach (var state in new[] { typeof(EarthArcher.EarthArcherPoisonBombState), typeof(EarthRogue.EarthRogueEarthCaltropState) })
                    F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, "ExecuteSkill"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(HostThrows)));
            else
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(GroundAims), "PassOver"), postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(CopyPassesOver)));
            _awaitsStrip = false;
            _cameDown = "";
            if (!test.IsHostRole) Pump.Add(996, "drawn blow", LookAtTheBlow);
            if (test.IsHostRole) Pump.Add(996, "drawn turn", LookAtTheHostsOwn);
            Pump.Add(996, "drawn fall", LookAtTheWayDown);
            if (!test.IsHostRole) Pump.Add(996, "drawn enemy", LookAtTheStruck);
            if (!test.IsHostRole) Pump.Add(996, "drawn turn", LookAtTheTurned);
            if (!test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), "OnTriggerEnter2D"),
                    prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(BeforeTheStrip)) { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(BehindTheStrip)) { priority = Priority.Last });
            if (!test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WizardHitSync), "CatchUp"),
                    postfix: new HarmonyMethod(typeof(GroundAimsProof), nameof(BlowsShown)));
        }

        private static void Thrown(ThrownItem __instance)
        {
            if (__instance is PoisonBomb) _bombs.Add(__instance.targetPosition);
        }

        private static void CaltropLies(ThrownCaltrop __instance) => _bombs.Add(__instance.transform.position);

        private static void HostThrows(Enemy.SkillState __instance) => NotePicture(__instance);
        private static void CopyPassesOver(Enemy.SkillState state) => NotePicture(state);

        private static void NotePicture(Enemy.SkillState state)
        {
            if (_throwing != None || !SeenToThrow.Contains(state.name)) return;
            state.parent.anim.Update(0f); // what was told to play is known to the animator only then
            var shown = state.parent.anim.GetCurrentAnimatorStateInfo(0);
            _throwing = string.Format(CultureInfo.InvariantCulture, "{0}@{1:F2}", shown.shortNameHash, shown.normalizedTime);
        }

        private static bool SamePicture(string here, string there)
        {
            string[] a = here.Split('@'), b = there.Split('@');
            return a.Length == 2 && b.Length == 2 && a[0] == b[0]
                && Mathf.Abs(float.Parse(a[1], CultureInfo.InvariantCulture) - float.Parse(b[1], CultureInfo.InvariantCulture)) <= SamePart;
        }

        // The blast itself: the body is put back. One of an earlier burrow can still be there.
        private static void Blasts()
        {
            foreach (var blast in SceneThings.All<EarthExplosion>())
                if (_blasts.Add(blast)) _bombs.Add(blast.transform.position);
        }

        private static void SwordMade(IceBoss.IceBossIceSwordState __instance) => _swords.Add(SwordOf(__instance).transform.position);

        private static void LancesMade(IceBoss.IceBossIceLanceState __instance) => _swords.Add(LancesAt(__instance).position);

        private static string Text(List<Vector2> places) => places.Count == 0 ? None : string.Join("/",
            places.Select(p => p.x.ToString("F2", CultureInfo.InvariantCulture) + "," + p.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            else yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            yield return Only(TwoBlows, StunOfTwoBlows);
            yield return Only("ice-then-blow", () => IceAndBlow("ice-then-blow", false));
            yield return Only("ice-and-blow", () => IceAndBlow("ice-and-blow", true));
            yield return Only("ice-then-scratch", () => IceAndBlow("ice-then-scratch", false, scratch: true));
            yield return Only("ice-and-scratch", () => IceAndBlow("ice-and-scratch", true, scratch: true));
            yield return Only("ice-scratch-blow", () => IceAndBlow("ice-scratch-blow", false, scratch: true, blowAfter: true));
            yield return Only(PressStep, PressAsTheIceBreaks);
            yield return Only(UntilTheHosts, IceUntilTheHosts);
            yield return Only("ice-turns", IceTurns);
            yield return Only(IceStandsStep, IceAsItStands);
            yield return Only(ColdStep, IceWithoutAStun);
            if (Versus) yield return Only(ZoneStep, ZoneAsTheHostSays);
            yield return Only(FallsStep, StruckAsItFalls);
            yield return Only(InFallStep, StruckInItsFall);
            yield return Only(OvertakenStep, BlowThatWasOvertaken);
            yield return Only(TurnsStep, TurnsAsItStands);
            yield return Only(OwnStep, HostsOwnTurnsAtOnce);
            yield return Only(HeldStep, HeldShotsFlyOn);
            if (Versus) yield break;
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            yield return Only(CalledStep, CalledInFlight);
            yield return MeetIceBoss();
            yield return Only(TurnedStep, () => TurnedByABlow(middle));
            foreach (var one in Aimed()) yield return Only(NameOfPlaces(one.Key, one.Value), () => Places(one.Key, middle, one.Value));
            yield return Only(RushStep, () => RushOfTheIceBoss(middle));
            yield return Only(LancesStep, () => LancesOfTheIceBoss(middle));
            yield return Only(RingStep, () => ShardsOfTheIceBoss(middle));
            yield return Only(AgainStep, () => ShardsUsedAgain(middle));
            yield return Only(OrbStep, () => WaysOfAnOrb(middle));
            yield return Only(ArcsStep, () => ArcsBurstOnce(middle));
            foreach (var walk in Walks) yield return Only(WalkStep(walk), () => WaysOfAWalk(walk[0], walk[1], middle));
        }

        // The steps that can be chosen. Some have further lines (stars-from-the-left, lands-..., no-way-...), which are played with them.
        private const string TwoBlows = "stun-of-two-blows", UntilTheHosts = "ice-until-the-hosts", RushStep = "rush-IceBoss", LancesStep = "lances-IceBoss", RingStep = "shard-ring-IceBoss", OrbStep = "finds-way-LaserOrb";
        private static string WalkStep(string[] walk) => $"finds-way-{walk[0]}-{walk[1]}";

        private static string NameOfPlaces(int kind, string mode)
        {
            int before = Kinds.Take(kind).Count(k => k == Kinds[kind]);
            return $"{(mode == Aim ? "places" : mode)}-{Kinds[kind]}{(before > 0 ? "-" + (before + 1) : "")}";
        }

        // The number of the enemy and its attack, and how.
        private static IEnumerable<KeyValuePair<int, string>> Aimed()
        {
            for (int i = 0; i < Kinds.Length; i++) yield return new KeyValuePair<int, string>(i, Aim);
            foreach (string mode in new[] { LateAim, Overdue })
                foreach (string state in AimLater) yield return new KeyValuePair<int, string>(Array.IndexOf(States, state), mode);
            // Its arrows are 0.2 s apart. A thunder mage's blasts are 0.63 s apart: the first ones had struck long ago as they were let go, and such are left out on purpose (AimWait.StillHurts).
            yield return new KeyValuePair<int, string>(Array.IndexOf(States, "FrostArcherArrowShower"), LateRest);
            yield return new KeyValuePair<int, string>(Array.IndexOf(Kinds, BigGhoul), Overdue); // no blow stops it, so there is no "late"
            foreach (string state in new[] { "FrostMageSummonBlizzard", "NeutralLancerLeapAttack", "WindArcherWindVolley" })
                yield return new KeyValuePair<int, string>(Array.IndexOf(States, state), Nobody);
        }

        public override Func<IEnumerable<string>> StepNames => () => new[] { PressStep }.Concat(OtherSteps());

        private Func<IEnumerable<string>> OtherSteps => () =>
        {
            var both = new[] { TwoBlows, "ice-then-blow", "ice-and-blow", "ice-then-scratch", "ice-and-scratch", "ice-scratch-blow", UntilTheHosts, "ice-turns", IceStandsStep, ColdStep, FallsStep, InFallStep, OvertakenStep, TurnsStep, OwnStep, HeldStep };
            return Versus ? both.Concat(new[] { ZoneStep }) : both.Concat(new[] { TurnedStep }).Concat(Aimed().Select(one => NameOfPlaces(one.Key, one.Value))).Concat(new[] { CalledStep, RushStep, LancesStep, RingStep, AgainStep, OrbStep, ArcsStep }).Concat(Walks.Select(WalkStep));
        };

        private const string TurnedStep = "turned-with-its-picture", Turned = "turned", Walker = "Ghoul", Strikes = "Attack";
        private const int Blows = 3;
        private const float StrikesForSec = 0.12f; // its picture is there, and its blow has not come yet
        private Enemy? _struck; // guest: whose pictures it looks at
        private int _strikes, _turnedWrong, _hurts;
        private bool _wasStriking;

        private IEnumerator TurnedByABlow(Vector2 middle)
        {
            PutWizard(0, middle + new Vector2(2f, 0.5f));
            PutWizard(Guest, middle + new Vector2(2f, -0.5f));
            var ghoul = Enemy.Spawn(Walker, middle, Level.levelContainer, false, true, false, true, false);
            yield return Within(3f, () => EnemyStateSync.HasId(ghoul) && ghoul.fsm != null && ghoul.fsm.currentState != null);
            HarmlessEnemy.Make(ghoul);
            yield return Within(StateSec, () => !EnemyKept.Attacks(ghoul.fsm.currentState));
            yield return Within(SettleSec, () => false, orNot: "the guest's copy is done with its attack too");
            Order("arm", Turned, ghoul.GetComponent<EnemyNetId>().Id.ToString(CultureInfo.InvariantCulture));
            yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
            int turned = 0;
            for (int blow = 0; blow < Blows; blow++)
            {
                yield return Within(StateSec, () => ghoul.fsm.currentStateName != "Hurt" && !EnemyKept.Attacks(ghoul.fsm.currentState));
                ghoul.health.CurrentHealthValue = (int)ghoul.health.healthStat.ModifiedValue; // not deathProof: only the host's would have that
                // It has gone up to them since, and strikes up or down at one who stands above or below it (2026-12-29_23-48-32: seven of twelve). So they stand to its right again.
                // In the middle: the ice boss had pushed them to the right wall, it went after them, and there was no room to its right any more (2026-12-31_12-04-18).
                EnemyPlaces.Put(ghoul, middle);
                Vector2 at = ghoul.transform.position;
                PutWizard(0, at + new Vector2(2f, 0.5f));
                PutWizard(Guest, at + new Vector2(2f, -0.5f));
                float put = Time.fixedTime;
                yield return Within(1f, () => Time.fixedTime > put); // a step of the physics, so that it finds them there
                ghoul.UpdateTargetInfo(-1f, false);
                yield return BeginAsInGame(ghoul, Strikes);
                yield return Wait(StrikesForSec);
                bool struck = ghoul.fsm.currentStateName == Strikes && ghoul.anim.GetCurrentAnimatorStateInfo(0).IsName("AttackRight") && ghoul.facingDirection == FacingDirection.Right;
                ghoul.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(0), skillID = "GroundAimsTest", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
                    attackerPosition = (Vector2)ghoul.transform.position + Vector2.left
                }, Wizard(0));
                if (struck && ghoul.fsm.currentStateName == "Hurt" && ghoul.facingDirection == FacingDirection.Left) turned++;
                yield return Wait(1f);
            }
            Order(Say_, Turned);
            yield return Until("guest-says-how", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // attacks seen, of these ended by a blow, frames to the wrong side
            Check(TurnedStep, turned == Blows && said.Length == 3 && said[1] == Blows.ToString(CultureInfo.InvariantCulture) && said[2] == "0",
                $"{turned} of {Blows} blows turned it on the host; the guest's struck {said[0]} times, {(said.Length == 3 ? said[1] : "?")} ended by a blow, {(said.Length == 3 ? said[2] : "?")} frames of its attack to the left");
            if (ghoul != null) ghoul.health.TakeDamage(new AttackInfo { skillID = "GroundAimsTest", damage = 99999 });
            yield return Wait(1f);
        }

        // Guest, behind all that the mod does in this frame: what is drawn.
        private void LookAtTheStruck()
        {
            if (_struck == null || _struck.anim == null || _struck.fsm == null) return;
            bool striking = _struck.anim.GetCurrentAnimatorStateInfo(0).IsName("AttackRight");
            if (striking && !_wasStriking) _strikes++;
            if (striking && _struck.transform.localScale.x < 0f) _turnedWrong++;
            if (striking && _struck.fsm.currentStateName == "Hurt") _hurts++;
            _wasStriking = striking;
        }

        private const float IntroSec = 30f;
        private const string NoBoss = "no boss fights in this room";

        // He comes only when a wizard goes in. In the whole test an earlier step has seen to that; a step played alone found nobody (trial of REPOSITION, 2026-12-29_19-53-31).
        private IEnumerator MeetIceBoss()
        {
            if (AttackMeetsProof.FightingBoss() != null) yield break;
            Vector2 door = SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center; // beside its middle: something round stands there
            PutWizard(0, door + 2f * Vector2.right);
            PutWizard(Guest, door + 2f * Vector2.left);
            yield return Within(IntroSec, () => AttackMeetsProof.FightingBoss() != null);
        }

        private const string CalledStep = "called-in-flight", Called = "called", Flight = "TeleToLoc", NoFlight = "no-flight", NotCalled = "not-called";
        private const string OtherRoom = "AirBossLevel";
        private const string FliesOn = "the guest's copy flies on until its own wizard has crossed the strip";
        private const float FliesOnSec = 0.1f;
        private static readonly AccessTools.FieldRef<Player.PlayerTeleToLocState, ChaosQuickStopwatch> FlightClock =
            AccessTools.FieldRefAccess<Player.PlayerTeleToLocState, ChaosQuickStopwatch>("moveStopwatch");
        private static bool _awaitsStrip;    // guest: the copy flies on until its own wizard has crossed
        private static string _cameDown = ""; // guest: where the copy's flight ended
        private static int _putsBefore;

        private IEnumerator CalledInFlight()
        {
            // The strip is there until the boss fights. From the second time on nobody was called in: the host's wizard landed by itself, and this step held the guest's
            // copy in the air for seconds (ground-aims 2026-12-30_09-08-21, laps 2 and 3). A room is loaded anew only from another one.
            if (AttackMeetsProof.FightingBoss() != null)
            {
                yield return Load(OtherRoom);
                yield return Load(Room);
            }
            var wizard = Wizard(0);
            yield return Within(StandSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            Order("arm", Called);
            yield return Until("guest-watches-the-strip", LimitSec, () => GuestSays() == Ready);
            wizard.fsm.ChangeState("Fall", true);
            yield return Until("host-flies", LimitSec, () => wizard.fsm.currentStateName == Flight);
            yield return Until("host-has-landed", LimitSec, () => IsFree(wizard));
            yield return MeetIceBoss();
            yield return Within(5f, () => GuestSays() != Ready && GuestSays() != "");
            string said = GuestSays();
            Vector2 here = wizard.transform.position;
            Check(CalledStep, said.Contains(",") && Vector2.Distance(Place(said), here) <= SamePlace, $"{Text(new List<Vector2> { here })} on the host; on the guest its flight ended at {said}");
        }

        // Guest: every frame, behind all that the mod does in it.
        private static void KeepFlying()
        {
            if (!_awaitsStrip) return;
            if (!(Wizard(0)?.fsm?.currentState is Player.PlayerTeleToLocState flight)) return;
            Diagnostics.SyncRecorder.StepApart(FliesOn);
            int clock = FlightClock(flight).ID;
            float left = ChaosStopwatch.GetRemainingTime(clock);
            if (left < FliesOnSec) ChaosStopwatch.ReduceTimeRemaining(clock, left - FliesOnSec);
        }

        private static void BeforeTheStrip() => _putsBefore = WizardMoves.PutsOf(0);

        // The next step of the bodies often comes in the same frame, before any news of the host: here always, and it is the flight's last.
        private static void BehindTheStrip(Collider2D ___triggerCollider)
        {
            if (!_awaitsStrip || ___triggerCollider.enabled) return;
            _awaitsStrip = false;
            var copy = Wizard(0);
            if (!(copy.fsm.currentState is Player.PlayerTeleToLocState flight)) _cameDown = NoFlight;
            else if (WizardMoves.PutsOf(0) == _putsBefore) _cameDown = NotCalled;
            else
            {
                Diagnostics.SyncRecorder.StepApart(FliesOn);
                ChaosStopwatch.ReduceTimeRemaining(FlightClock(flight).ID, LimitSec);
                flight.FixedUpdate();
                _cameDown = Text(new List<Vector2> { copy.transform.position });
            }
        }

        // Guest: every frame.
        private void WatchTheStrip(string[] order, bool isNew)
        {
            if (isNew)
            {
                _cameDown = "";
                _awaitsStrip = true;
                Answer(order, Ready);
            }
            else if (_cameDown != "")
            {
                Answer(order, _cameDown);
                _cameDown = "";
            }
        }

        // He stands in the middle at first, and later where his last rush has brought him: the wizards go to the one of two places that is further from him, at least 2.5 units.
        private void AwayFrom(Boss boss, Vector2 middle)
        {
            Vector2 him = boss.transform.position, below = middle + 5f * Vector2.down;
            Vector2 at = (middle - him).sqrMagnitude >= (below - him).sqrMagnitude ? middle : below;
            PutWizard(0, at + Vector2.left);
            PutWizard(Guest, at + Vector2.right);
        }

        private IEnumerator RushOfTheIceBoss(Vector2 middle)
        {
            var boss = AttackMeetsProof.FightingBoss();
            if (boss == null) { Check(RushStep, false, NoBoss); yield break; }
            bool rests = false;
            yield return Within(LimitSec, () => rests = EnemyKept.Rests(boss));
            AwayFrom(boss, middle);
            Order("arm", Rush, "0");
            yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
            _swords.Clear();
            boss.UpdateTargetInfo(-1f, false);
            var target = boss.closestTargetInfo;
            float way = target == null ? 0f : Vector2.Distance(target.position, boss.transform.position);
            if (target != null) boss.fsm.ChangeState(Sword, true);
            yield return Wait(1f); // the rush takes 0.25 s, the whole attack 2 s
            Order(Say_, Rush);
            yield return Until("guest-says-where", LimitSec, () => GuestSays() != "");
            string there = GuestSays().Substring(GuestSays().LastIndexOf(';') + 1);
            Check(RushStep, rests && way > 2f && _swords.Count == 1 && there != None && there.IndexOf('/') < 0 && Vector2.Distance(_swords[0], Place(there)) <= SamePlace,
                $"{Text(_swords)} on the host, {there} on the guest, {way:F1} units to go" + (rests ? "" : ", the boss never rested"));
        }

        private IEnumerator LancesOfTheIceBoss(Vector2 middle)
        {
            var boss = AttackMeetsProof.FightingBoss();
            if (boss == null) { Check(LancesStep, false, NoBoss); yield break; }
            bool rests = false;
            yield return Within(LimitSec, () => rests = EnemyKept.Rests(boss));
            AwayFrom(boss, middle);
            Order("arm", Rush, "1");
            yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
            _swords.Clear();
            boss.UpdateTargetInfo(-1f, false);
            bool aims = boss.closestTargetInfo != null;
            if (aims) EnemyKept.Begins(boss, Lances);
            boss.transform.position += Push * Vector3.up; // as a wizard inside him does in the next step of the physics
            yield return Wait(1f);
            Order(Say_, Rush);
            yield return Until("guest-says-where", LimitSec, () => GuestSays() != "");
            string there = GuestSays().Substring(GuestSays().LastIndexOf(';') + 1);
            Check(LancesStep, rests && aims && _swords.Count == 1 && there != None && there.IndexOf('/') < 0 && Vector2.Distance(_swords[0], Place(there)) <= SamePlace,
                $"{Text(_swords)} on the host, {there} on the guest, he was pushed {Push:F1} units on" + (rests ? "" : ", the boss never rested") + (aims ? "" : ", he found no target"));
            yield return Within(LimitSec, () => boss.fsm.currentStateName != Lances, orNot: "the next step waits for no boss");
        }

        // Each orb of his great barrage that touches a wizard bursts beside him into twelve shards, and the game lets none of these touch him for a moment. The guest's orb bursts by the
        // host's word alone, and there one of every twelve ended at him at once. Each screen counts the rings at its wizards and the shards that ended at them in that moment.
        private const string Ring = "ring", Barrage = "IceBossWaterBarrage";
        private const int LeastRings = 3;
        private static readonly float[] _ringAt = new float[4], _touchedAt = new float[4], _lastTouch = new float[4];
        private static int _ringsHere, _swallowed, _touchesNoted;
        private static float _immuneSec;

        private static void ClearRings()
        {
            for (int slot = 0; slot < _ringAt.Length; slot++) _ringAt[slot] = _touchedAt[slot] = _lastTouch[slot] = -100f;
            _ringsHere = _swallowed = _touchesNoted = 0;
            _immuneSec = 0f;
            ShotPlaceSync.BurstTouched = 0;
        }

        // Host: the game has just let an orb touch that wizard, and spares him from now on.
        private static void OrbTouched(Projectile? __0, int __1)
        {
            if (__0 is WaterBarrage && __0.flagForReset && __1 < _lastTouch.Length) _lastTouch[__1] = Time.time;
        }

        private static void RingBegins()
        {
            for (int slot = 0; slot < _ringAt.Length; slot++)
            {
                if ((ShotPlaceSync.BurstTouched >> slot & 1) == 0) continue;
                _ringAt[slot] = Time.time;
                _touchedAt[slot] = NetManager.IsHost ? _lastTouch[slot] : Time.time; // on the guest the touch is noted as the orb bursts (ShotPlaceSync.NoteTouches)
                _ringsHere++;
                // The orb bursts in the picture after the steps of the physics in which it touched him. Without a touch from there ShardEnds would call no shard too soon.
                if (Time.time - _touchedAt[slot] <= Time.deltaTime + 2f * Time.fixedDeltaTime) _touchesNoted++;
            }
            ShotPlaceSync.BurstTouched = 0;
        }

        private static void ShardEnds(Projectile __instance, Collider2D __0)
        {
            if (!(__instance is IceShard) || __instance.attackBox == null || __instance.attackBox.atkInfo == null || !(__0.GetComponentInParent<Player>() is Player wizard)) return;
            _immuneSec = __instance.attackBox.atkInfo.sameTargetImmunityTime;
            if (wizard.playerID < _ringAt.Length && ShardRow.TooSoon(Time.time, _ringAt[wizard.playerID], _touchedAt[wizard.playerID], _immuneSec)) _swallowed++;
        }

        private static string RingsSeen() => string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:F2}", _swallowed, _ringsHere, _immuneSec);

        // His store has fifty shards, and he gives them their speed only once. One whose end the host had told was stopped by its speed on the guest, and hung still at its next use. There no
        // shard ends at a wizard by itself in this step, so that only the word ends them, and he strikes until the guest has seen some of those again.
        private const string Again = "again", AgainStep = "shards-used-again-IceBoss";
        private const int MostBarrages = 3, LeastAgain = 3;
        private static readonly HashSet<int> _endedByWord = new HashSet<int>();
        private static bool _onlyByWord;
        private static int _fliesAgain, _hangs;

        private static void ArmAgain(bool on)
        {
            _onlyByWord = on;
            _endedByWord.Clear();
            _fliesAgain = _hangs = 0;
        }

        private static bool ShardMayTouch(Projectile __instance, Collider2D __0) => !_onlyByWord || !(__instance is IceShard) || __0.GetComponentInParent<Player>() == null;

        private static void WordEnds(Projectile __0)
        {
            if (_onlyByWord && __0 is IceShard && !__0.destroyOnDisable) _endedByWord.Add(__0.GetInstanceID());
        }

        private static void ShardFlies(IceShard __instance)
        {
            if (!_onlyByWord || !_endedByWord.Remove(__instance.GetInstanceID())) return;
            _fliesAgain++;
            if (__instance.moveSpeed == 0f) _hangs++;
        }

        private IEnumerator ShardsUsedAgain(Vector2 middle)
        {
            var iceBoss = AttackMeetsProof.FightingBoss();
            var great = iceBoss?.fsm.GetState(Barrage) as Boss.BossUltimateState;
            if (iceBoss == null || great == null) { Check(AgainStep, false, "no boss fights in this room"); yield break; }
            Order("arm", Again);
            yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
            int again = 0, hang = 0, barrages = 0;
            while (barrages < MostBarrages && again < LeastAgain)
            {
                yield return Until("boss-rests", LimitSec, () => EnemyKept.Rests(iceBoss));
                Vector2 boss = iceBoss.transform.position;
                Vector2 way = (middle - boss).sqrMagnitude > 1f ? (middle - boss).normalized : Vector2.down;
                PutWizard(Guest, boss + 3f * way);
                PutWizard(0, boss + 7f * way);
                iceBoss.UpdateTargetInfo(-1f, false);
                AccessTools.Field(typeof(Boss.BossUltimateState), "queueUltimate").SetValue(great, true);
                iceBoss.fsm.ChangeState(Barrage, true);
                barrages++;
                yield return Until("barrage-is-over", LimitSec, () => iceBoss.fsm.currentStateName != Barrage);
                yield return Wait(1f); // the last ones have burst, there too
                Order(Say_, Again);
                yield return Until("guest-says-how-many", LimitSec, () => GuestSays() != "");
                string[] says = GuestSays().Split(' ');
                if (says.Length != 2) break;
                again = int.Parse(says[0], CultureInfo.InvariantCulture);
                hang = int.Parse(says[1], CultureInfo.InvariantCulture);
            }
            Order("rest", Again);
            yield return Until("guest-rests", LimitSec, () => GuestSays() == Ready);
            Check(AgainStep, again >= LeastAgain && hang == 0,
                $"shards that the host's word had ended on the guest's screen and that flew again: {again}, of them without a speed: {hang}, after {barrages} barrages" + (again < LeastAgain ? "; nothing was tested, too few of them came again" : ""));
        }

        private IEnumerator ShardsOfTheIceBoss(Vector2 middle)
        {
            // He comes only when a wizard goes in, which an earlier step has seen to in the whole test.
            if (AttackMeetsProof.FightingBoss() == null)
            {
                Vector2 door = SceneThings.One<BossRoomEventHandler>().GetComponent<Collider2D>().bounds.center;
                PutWizard(0, door + 2f * Vector2.right);
                PutWizard(Guest, door + 2f * Vector2.left);
                yield return Within(30f, () => AttackMeetsProof.FightingBoss() != null);
            }
            var iceBoss = AttackMeetsProof.FightingBoss();
            if (iceBoss == null) { Check(RingStep, false, "no boss fights in this room"); yield break; }
            // He rests, and the guest has heard of it: an attack that begins in the first frame of the rest leaves the rest out there.
            bool rests = false;
            yield return Within(LimitSec, () => rests = EnemyKept.Rests(iceBoss));
            Vector2 boss = iceBoss.transform.position;
            // He aims at the nearest one: the guest's wizard, whose own screen it is about.
            Vector2 way = (middle - boss).sqrMagnitude > 1f ? (middle - boss).normalized : Vector2.down;
            PutWizard(Guest, boss + 3f * way);
            PutWizard(0, boss + 7f * way);
            Order("arm", Ring);
            yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
            ClearRings();
            var great = iceBoss.fsm.GetState(Barrage) as Boss.BossUltimateState;
            iceBoss.UpdateTargetInfo(-1f, false);
            if (great != null)
            {
                AccessTools.Field(typeof(Boss.BossUltimateState), "queueUltimate").SetValue(great, true);
                iceBoss.fsm.ChangeState(Barrage, true);
            }
            yield return Within(LimitSec, () => iceBoss.fsm.currentStateName != Barrage);
            yield return Wait(1f); // the last ones have burst, there too
            string here = RingsSeen();
            bool noted = _touchesNoted == _ringsHere;
            Order(Say_, Ring);
            yield return Until("guest-says-how-many", LimitSec, () => GuestSays() != "");
            string there = GuestSays();
            string[] own = here.Split(' '), its = there.Split(' ');
            bool heard = its.Length == 3;
            int rings = heard ? Math.Min(int.Parse(own[1], CultureInfo.InvariantCulture), int.Parse(its[1], CultureInfo.InvariantCulture)) : 0;
            Check(RingStep, rests && great != null && rings >= LeastRings && noted && own[0] == "0" && its[0] == "0",
                $"shards that ended at once at a wizard whom their orb had touched, such rings, and for how long the game spares him: {here} on the host, {there} on the guest, {_touchesNoted} touches noted on the host"
                + (rings < LeastRings ? "; too few rings, this proves nothing" : noted ? "" : "; nothing was tested: the touch was not noted"));
        }

        private IEnumerator WaysOfAnOrb(Vector2 middle)
        {
            var orb = Enemy.Spawn("LaserOrb", middle, Level.levelContainer, false, true, false, true, false);
            Enemy.PreventSkills(orb.GetType(), _noSkills, true); // only the attack that is told
            yield return Within(LimitSec, () => EnemyStateSync.HasId(orb) && orb.fsm != null && orb.fsm.currentState != null);
            yield return Wait(OrbSec); // the guest has it too
            var roams = orb.fsm!.GetState("Idle") as Enemy.RoamState;
            int tries = roams == null ? 0 : Tries(roams);
            foreach (bool finds in new[] { false, true })
            {
                Order("arm", Way, finds ? "0" : "");
                yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
                if (roams != null) Tries(roams) = finds ? tries : 0;
                bool attacked = finds;
                if (!finds)
                {
                    yield return Within(StateSec, () => !EnemyKept.Attacks(orb.fsm.currentState));
                    orb.fsm.ChangeState("Attack", true);
                    yield return Within(LimitSec, () => attacked = orb.fsm.currentStateName == "Idle");
                }
                yield return Wait(OrbSec);
                string here = PictureOf(orb);
                Order(Say_, Way);
                yield return Until("guest-says-which", LimitSec, () => GuestSays() != "");
                Check((finds ? "finds-way" : "no-way") + "-LaserOrb", roams != null && tries > 0 && attacked && here == (finds ? "Idle" : "Attack") && GuestSays() == here,
                    $"its picture: {here} on the host, {GuestSays()} on the guest, {tries} tries");
            }
            yield return Within(StateSec, () => !EnemyKept.Attacks(orb.fsm.currentState));
            Enemy.PreventSkills(orb.GetType(), _noSkills, false);
            if (orb != null) orb.health.TakeDamage(new AttackInfo { skillID = "GroundAimsTest", damage = 99999 });
        }

        // Whoever changes its place or flees looks for a way like the orb, and goes on in the next frame if there is none: too short for its picture to tell.
        // So this looks at what each screen's own state found. With tries = 0 it finds none.
        private const string Walk = "walk", Went = "went", Stayed = "stayed";
        private static readonly string[][] Walks = { new[] { "FlameMage", "Reposition" }, new[] { "Summoner", "Reposition" }, new[] { "Summoner", "Flee" } };
        private static string? _walker;
        private static readonly NumberedWords _walked = new NumberedWords();
        private const int WalkTries = 10; // a copy may pass over a state of one frame
        private const float ApartSec = 0.25f; // between two ways of one enemy
        private const float NoWaySec = 0.1f; // six frames: the stream tells of a state 60 times a second
        private static float _walkedAt;

        // After RoamWays.
        private static void HasLookedForAWay(Enemy ___parent, IState __instance, bool ___isRoaming)
        {
            if (_walker != ___parent.GetType().Name + "." + __instance.name) return;
            _walkedAt = Time.time;
            if (EnemyStateSync.StateNumber(___parent.fsm, out _, out byte seq)) _walked.Add(seq, ___isRoaming ? Went : Stayed);
        }

        private IEnumerator WaysOfAWalk(string kind, string state, Vector2 middle)
        {
            var enemy = Enemy.Spawn(kind, middle, Level.levelContainer, false, true, false, true, false);
            Enemy.PreventSkills(enemy.GetType(), _noSkills, true);
            yield return Within(LimitSec, () => EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null);
            yield return Wait(OrbSec); // the guest has it too
            var roams = enemy.fsm!.GetState(state) as Enemy.RoamState;
            int tries = roams == null ? 0 : Tries(roams);
            // Its own attack goes on beside this, which PreventSkills does not stop. Sent off in the frame in which its wind-up ended, a summoner's copy showed that picture two frames longer
            // (2026-12-29_15-01-54, 321.3 s). As in the game it goes only once an attack is over. After its attack it changes its place by itself, with a way.
            bool Rests() => !EnemyKept.Attacks(enemy.fsm.currentState) && enemy.fsm.currentStateName != state;
            foreach (bool finds in new[] { false, true })
            {
                _walked.Clear();
                _walker = kind + "." + state;
                Order("arm", Walk, finds ? "0" : "", kind, state);
                yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
                if (roams != null) Tries(roams) = finds ? tries : 0;
                // Only what comes after this state counts. The copy is some frames behind, and may still have to begin the way that the host's found by itself before
                // (2026-12-29_19-10-39: the host's at 343.7 s, the copy's 67 ms later, when both listened).
                EnemyStateSync.StateNumber(enemy.fsm, out _, out byte from);
                string sought = finds ? Went : Stayed;
                string here = None, there = None;
                // It rolls its places: one roll in the middle of the room may still find none. And each screen must have begun it, or nothing has been seen.
                for (int i = 0; roams != null && i < WalkTries && !(here.Contains(sought) && there.Contains(sought)) && (finds || !there.Contains(Went)); i++)
                {
                    // After its attack it changes its place by itself, and that is as good. Sent off once more in the frame after, it did so twice within 32 ms, which no guest can show
                    // (trial of REPOSITION2, 2026-12-29_20-21-48, 38.7 s: "host flickered").
                    EnemyStateSync.StateNumber(enemy.fsm, out _, out byte since);
                    yield return Within(StateSec, () => _walked.After(since) != "" || Rests() && Time.time - _walkedAt > ApartSec);
                    if (_walked.After(since) == "")
                    {
                        enemy.UpdateTargetInfo(-1f, false);
                        enemy.fsm.ChangeState(state, true);
                        // Without a way the state is over in the next frame, and the copy may pass over it: ten times running (2026-12-30_06-26-33, 334.9 to 341.5 s). So he stays in it
                        // for a moment here. What is looked at, whether the copy found a way, falls as it begins the state.
                        if (!finds && enemy.fsm.currentStateName == state)
                        {
                            EnemyKept.Still(enemy, true);
                            yield return Wait(NoWaySec);
                            EnemyKept.Still(enemy, false);
                        }
                    }
                    yield return Wait(OrbSec / 2f); // the guest has it too
                    here = _walked.After(from);
                    Order(Say_, Walk, from.ToString(CultureInfo.InvariantCulture), kind, state);
                    yield return Until("guest-says-which", LimitSec, () => GuestSays() != "");
                    there = GuestSays();
                }
                _walker = null;
                Check((finds ? "finds-way" : "no-way") + "-" + kind + "-" + state, tries > 0 && here.Contains(sought) && there.Contains(sought) && here.Contains(Went) == finds && there.Contains(Went) == finds,
                    $"what it found: {here} on the host, {there} on the guest, {tries} tries");
            }
            yield return Within(StateSec, Rests);
            Enemy.PreventSkills(enemy.GetType(), _noSkills, false);
            if (enemy != null) enemy.health.TakeDamage(new AttackInfo { skillID = "GroundAimsTest", damage = 99999 });
            yield return Wait(OrbSec);
        }

        // Guest. order[3] as for the orb, or the number of the host's state after which it counts; then its kind and its state.
        private void WatchWalk(string[] order)
        {
            if (order[1] != "arm")
            {
                string found = _walked.After(byte.Parse(order[3], CultureInfo.InvariantCulture)); // and listens on: the host may ask again
                Answer(order, found == "" ? None : found);
                return;
            }
            _walked.Clear();
            _walker = order[4] + "." + order[5];
            var enemy = SceneThings.All<Enemy>().FirstOrDefault(e => e.GetType().Name == order[4] && EnemyStateSync.HasId(e) && e.fsm.currentStateName != "Dead");
            if (enemy != null && order[3] != "" && enemy.fsm.GetState(order[5]) is Enemy.RoamState roams) Tries(roams) = int.Parse(order[3], CultureInfo.InvariantCulture);
            Answer(order, enemy == null ? "no " + order[4] : Ready);
        }

        private static string PictureOf(Enemy? orb)
        {
            if (orb == null) return "no orb";
            var shown = orb.anim.GetCurrentAnimatorStateInfo(0);
            return shown.IsName("Idle") ? "Idle" : shown.IsName("Attack") ? "Attack" : "another";
        }

        // Guest. order[3]: so often its own copy looks for a way; empty: as in the game.
        private void WatchOrb(string[] order)
        {
            var orb = SceneThings.One<LaserOrb>();
            if (order[1] != "arm")
            {
                Answer(order, PictureOf(orb));
                return;
            }
            if (order[3] != "") Diagnostics.SyncRecorder.StepApart("the orb looks for its way more or less often");
            if (orb != null && order[3] != "" && orb.fsm.GetState("Idle") is Enemy.RoamState roams) Tries(roams) = int.Parse(order[3], CultureInfo.InvariantCulture);
            Answer(order, orb == null ? "no orb" : Ready);
        }

        private void PutWizard(int slot, Vector2 at)
        {
            Vector2 from = Wizard(slot).transform.position;
            at = HostPlaces.PutQuietly(Wizard(slot), at);
            Diagnostics.SyncRecorder.WizardPut(slot, from, at); // quietly only for the count of moves: a blow of the ice boss came 15 ms later (2026-12-31_22-10-11, 200.6 s)
            Say.PlacedAt[slot] = at;
            Say.Placed[slot]++;
        }

        private const string ArcsStep = "arcs-burst-once", Arcs = "arcs";
        private static readonly System.Reflection.MethodInfo ArcTouches = AccessTools.DeclaredMethod(typeof(FireArc), "OnTargetHit");
        private static bool _touchesTwice, _again;
        private static int _arcTouches, _firstBursts, _moreBursts;

        // A flame mage shoots its five arcs at the wizards. On the guest each touch of a wizard comes a second time at once, as it does by itself when an arc catches up with a wizard that was thrown
        // (2026-12-31_22-10-11, 64.7 s): that one must not burst.
        private IEnumerator ArcsBurstOnce(Vector2 middle)
        {
            const int MostTries = 4;
            var mage = Enemy.Spawn("FlameMage", middle, Level.levelContainer, false, true, false, true, false);
            Enemy.PreventSkills(mage.GetType(), _noSkills, true);
            yield return Within(3f, () => EnemyStateSync.HasId(mage) && mage.fsm != null && mage.fsm.currentState != null);
            yield return Within(1f, () => false, orNot: "the guest has it too");
            yield return Within(StateSec, () => !EnemyKept.Attacks(mage.fsm.currentState));
            string[] said = { "0", "0", "0" };
            for (int tries = 0; tries < MostTries && said[0] == "0"; tries++)
            {
                Order("arm", Arcs);
                yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
                PutWizard(0, middle + new Vector2(-1f, -4f)); // just before: the ice boss is there too, and threw them out of the way (2026-12-31_22-43-04)
                PutWizard(Guest, middle + new Vector2(1f, -4f));
                mage.UpdateTargetInfo(-1f, false);
                mage.fsm.ChangeState("FlameMageFireArc", true);
                yield return Until("mage-has-shot", LimitSec, () => mage.fsm.currentStateName != "FlameMageFireArc");
                yield return Wait(1.5f); // the last arc is gone on both screens
                Order(Say_, Arcs);
                yield return Until("guest-says-bursts", LimitSec, () => GuestSays() != "" && GuestSays() != Ready);
                said = GuestSays().Split(' ');
            }
            string words = $"{said[0]} touches of a wizard on the guest, {said[1]} burst, and {said[2]} once more at the second touch";
            Enemy.PreventSkills(mage.GetType(), _noSkills, false);
            if (mage != null) mage.health.TakeDamage(new AttackInfo { skillID = "GroundAimsTest", damage = 99999 });
            if (said[0] == "0") Check(ArcsStep, false, "nothing was tested, no arc touched a wizard: " + words);
            else Check(ArcsStep, said[1] != "0" && said[2] == "0", words);
            yield return Wait(OrbSec);
        }

        // Guest. The mod's own look comes before.
        private static void TouchesTwice(FireArc __instance, Entity __0)
        {
            if (!_touchesTwice || _again || !(__0 is Player)) return;
            _arcTouches++;
            _again = true;
            try { ArcTouches.Invoke(__instance, new object[] { __0 }); }
            finally { _again = false; }
        }

        private static void ArcBurst()
        {
            if (!_touchesTwice) return;
            if (_again) _moreBursts++;
            else _firstBursts++;
        }

        // scratch: the second hit does not stun. blowAfter: a third one does, once the ice is gone on the host.
        private IEnumerator IceAndBlow(string name, bool together, bool scratch = false, bool blowAfter = false)
        {
            var wizard = Wizard(Guest);
            yield return Within(StandSec, () => IsFree(wizard));
            Order("arm", Ice, blowAfter ? Three : scratch && together ? Apart : "");
            yield return Until("guest-stands", LimitSec, () => GuestSays() == Ready);
            wizard.health.invulnerable = false;
            void Hit(bool freezes, bool stuns) => wizard.health.TakeDamage(new AttackInfo
            {
                entity = Wizard(0), skillID = "GroundAimsTest", damage = 1, canHitStun = stuns, hitStunDurationModifier = LongStun,
                elementType = freezes ? ElementType.Water : ElementType.Neutral, freezeChance = freezes ? 1e6f : 0f, freezeDuration = 2f,
                attackerPosition = (Vector2)wizard.transform.position + Vector2.left
            }, Wizard(0), true);
            Hit(true, true);
            bool froze = together;
            if (!together) yield return Within(1f, () => froze = wizard.fsm.currentStateName == "Frozen");
            Hit(false, !scratch);
            if (blowAfter)
            {
                yield return Within(1f, () => wizard.fsm.currentStateName != "Frozen");
                Hit(false, true);
            }
            yield return Wait(0.1f);
            string here = wizard.fsm.currentStateName;
            yield return Within(5f, () => GuestSays() != Ready && GuestSays() != "");
            string there = GuestSays();
            Check(name, froze && (here == "Frozen") == together && (here == "Hurt") == (!together && !scratch || blowAfter) && there == here, $"{here} on the host, {there} on the guest" + (froze ? "" : ", it never froze"));
        }

        private const string PressStep = "press-as-the-ice-breaks", Breaks = "breaks", InIce = "in-ice", NoCast = "no cast";
        private const int Pressed = 2;
        private const float CastSec = 0.5f; // the host's word about the press is long here by then
        private bool _awaitsIce, _awaitsFree, _presses, _lets; // guest: the stages of that step
        private int _scratches;    // guest: 1 if the hit was shown in the frame of the news, and the way out of the ice was still to come
        private float _pressedAt;
        private CastId _castBefore;

        private static string CastSince(int slot, CastId before)
        {
            var cast = AttackDice.LastCast(slot, Pressed);
            return !cast.IsKnown || cast.Equals(before) ? NoCast : "press " + cast.Press;
        }

        private IEnumerator PressAsTheIceBreaks()
        {
            var wizard = Wizard(Guest);
            yield return Within(StandSec, () => IsFree(wizard) && wizard.assignedSkills[Pressed].cooldownRef.Ready);
            Order("arm", Breaks);
            yield return Until("guest-stands", LimitSec, () => GuestSays() == Ready);
            var before = AttackDice.LastCast(Guest, Pressed);
            wizard.health.invulnerable = false;
            void Hit(bool freezes) => wizard.health.TakeDamage(new AttackInfo
            {
                entity = Wizard(0), skillID = "GroundAimsTest", damage = 1, canHitStun = freezes,
                elementType = freezes ? ElementType.Water : ElementType.Neutral, freezeChance = freezes ? 1e6f : 0f, freezeDuration = 2f,
                attackerPosition = (Vector2)wizard.transform.position + Vector2.left
            }, Wizard(0), true);
            Hit(true);
            bool froze = false;
            yield return Within(1.5f, () => (froze |= wizard.fsm.currentStateName == "Frozen") && GuestSays() == InIce);
            bool heard = GuestSays() == InIce && wizard.fsm.currentStateName == "Frozen";
            Hit(false);
            yield return Within(5f, () => GuestSays().Contains(";"));
            string here = CastSince(Guest, before);
            string[] said = GuestSays().Split(';');
            string there = said.Length == 2 ? said[0] : "'" + GuestSays() + "'";
            bool met = said.Length == 2 && said[1] == "1";
            Check(PressStep, froze && heard && met && here != NoCast && there == here, $"{here} on the host, {there} on the guest"
                + (froze && heard ? "" : ", it never froze on both") + (met ? "" : $"; the hit and the news did not come in one frame, so this proves nothing: {(said.Length == 2 ? said[1] : "?")} of 1"));
            yield return Within(StandSec, () => IsFree(wizard));
        }

        // Guest: every frame.
        private void WatchThePress(string[] order, bool isNew, float now)
        {
            if (isNew)
            {
                Diagnostics.SyncRecorder.StepApart("the blow that breaks the ice is held back");
                _castBefore = AttackDice.LastCast(Guest, Pressed);
                _awaitsIce = true;
                _awaitsFree = _presses = _lets = false;
                _scratches = 0;
                _pressedAt = 0f;
                InputCapture.SetScriptedProvider(PressOnce);
                Answer(order, Ready);
            }
            else if (_awaitsIce && Own.fsm.currentStateName == "Frozen")
            {
                _awaitsIce = false;
                _awaitsFree = true;
                WizardHitSync.OnePerFrame = false;
                WizardHitSync.HoldUntil = int.MaxValue;
                Answer(order, InIce);
            }
            else if (_pressedAt > 0f && now - _pressedAt > CastSec)
            {
                _pressedAt = 0f;
                InputCapture.SetScriptedProvider(null);
                Answer(order, CastSince(Guest, _castBefore) + ";" + _scratches);
            }
        }

        // The word that the host's wizard is free is here: the hit comes in the same frame.
        private static void BeforeTheStunEnds(int slot)
        {
            if (_running == null || !_running._awaitsFree || slot != Guest || !PlayerStateSync.IsStunned(Guest)) return;
            _running._awaitsFree = false;
            _running._scratches = WizardHitSync.ShowHeldNow() > 0 && Own.fsm.queuedState == Own.fsm.defaultStateName ? 1 : 0;
            _running._presses = true;
        }

        // Asked at the end of a frame, for the next one.
        private InputState PressOnce()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = InputCapture.GameplayActions[Pressed];
            if (_presses)
            {
                _presses = false;
                _lets = true;
                _pressedAt = Time.unscaledTime;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            else if (_lets)
            {
                _lets = false;
                state.ReleasedButtons.Add(button);
            }
            return state;
        }

        private const float SoonerSec = 0.15f; // less than StunnedInput.LongerSec
        private const int LeastKept = 3;
        private bool _cut;            // guest: the ice of the host's wizard
        private int _freeTooSoon;     // frames

        private IEnumerator IceUntilTheHosts()
        {
            var wizard = Wizard(0);
            yield return Within(LimitSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            Order("arm", Outlast);
            yield return Until("guest-watches", LimitSec, () => GuestSays() == Ready);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = Wizard(Guest), skillID = "GroundAimsTest", damage = 1, elementType = ElementType.Water, freezeChance = 1e6f, freezeDuration = 2f,
                attackerPosition = (Vector2)wizard.transform.position + Vector2.left
            }, Wizard(Guest), true);
            bool froze = false;
            yield return Within(1f, () => froze = wizard.fsm.currentStateName == "Frozen");
            yield return Within(5f, () => GuestSays() != Ready && GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            bool heard = said.Length == 2 && int.TryParse(said[0], out _) && int.TryParse(said[1], out _);
            Check(UntilTheHosts, froze && heard && int.Parse(said[0]) >= LeastKept && said[1] == "0",
                heard ? $"on the guest it was kept in the ice for {said[0]} frames, and free for {said[1]} before the host's was" : $"the guest said '{GuestSays()}'" + (froze ? "" : ", it never froze"));
        }

        // Guest: every frame.
        private void WatchIce(string[] order, bool isNew)
        {
            var copy = Wizard(0);
            if (isNew)
            {
                _cut = false;
                _freeTooSoon = 0;
                PlayerStateSync.StunsLonger[0] = 0;
                Answer(order, Ready);
                _iceAsked = true;
                return;
            }
            if (!_iceAsked) return;
            bool frozen = copy.fsm.currentStateName == "Frozen";
            if (!_cut)
            {
                if (!frozen) return;
                Diagnostics.SyncRecorder.StepApart("the ice of the copy ends sooner");
                _cut = true;
                ChaosStopwatch.ReduceTimeRemaining((int)AccessTools.Field(typeof(Entity.FrozenState), "freezeStopwatchID").GetValue(copy.fsm.currentState), SoonerSec);
                return;
            }
            if (frozen) return;
            if (!PlayerStateSync.HostFree[0])
            {
                _freeTooSoon++;
                return;
            }
            _iceAsked = false;
            Answer(order, PlayerStateSync.StunsLonger[0] + " " + _freeTooSoon);
        }

        private const string Turns = "turns", FromLeft = "left", FromRight = "right";
        private string _looked = ""; // guest: before and after its own blow; empty: it has said all

        private const string FallsStep = "struck-as-it-falls", Falls = "falls", Struck = "struck";
        private bool _awaitsFall, _awaitsBlow; // guest: the second blow is held back until the copy falls; it is let go, and not yet seen
        private string _lies = "";             // guest: how the copy lies in the frame of that blow

        private IEnumerator StruckAsItFalls()
        {
            var wizard = Wizard(0);
            yield return Within(StandSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            Order("arm", Falls);
            yield return Until("guest-watches-the-fall", LimitSec, () => GuestSays() == Ready);
            void Strike(Vector2 from)
            {
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(Guest), skillID = "GroundAimsTest", damage = 1, canHitStun = true, showDamageEffect = true, hitStunDurationModifier = LongStun,
                    attackerPosition = (Vector2)wizard.transform.position + from
                }, Wizard(Guest), true);
            }
            Strike(Vector2.left);
            yield return Until("guest-saw-the-first", LimitSec, () => GuestSays() == Struck);
            bool lay = wizard.fsm.currentStateName == "Hurt" && wizard.facingDirection == FacingDirection.Left;
            Strike(Vector2.up);
            string here = wizard.facingDirection.ToString();
            wizard.fsm.ChangeState("Fall", true); // as the edge of a pit does, in the frame of the blow
            yield return Within(5f, () => GuestSays() != Struck && GuestSays() != Ready && GuestSays() != "");
            Check(FallsStep, lay && here == "Up" && GuestSays() == "Fall Up HurtUp", $"struck from above it looks {here} on the host{(lay ? "" : ", and did not lie to the left before")}; on the guest: {GuestSays()}");
            yield return Within(StandSec, () => IsFree(wizard));
        }

        private const string OvertakenStep = "blow-that-was-overtaken", Overtaken = "overtaken";
        private bool _keepsTwo, _watchesSides; // guest: until both blows are here; then until its stun is over
        private string _sides = "";            // guest: where the copy looked from the second blow on

        private IEnumerator BlowThatWasOvertaken()
        {
            var wizard = Wizard(0);
            yield return Within(StandSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            Order("arm", Overtaken);
            yield return Until("guest-keeps-blows-back", LimitSec, () => GuestSays() == Ready);
            void Strike(Vector2 from)
            {
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(Guest), skillID = "GroundAimsTest", damage = 1, canHitStun = true, showDamageEffect = true, hitStunDurationModifier = LongStun,
                    attackerPosition = (Vector2)wizard.transform.position + from
                }, Wizard(Guest), true);
            }
            Strike(Vector2.left);
            string first = wizard.facingDirection.ToString();
            Strike(Vector2.up);
            string here = wizard.facingDirection.ToString();
            yield return Within(5f, () => GuestSays() != Ready && GuestSays() != "");
            Check(OvertakenStep, first == "Left" && here == "Up" && GuestSays() == "Up",
                $"{(first == "Left" && here == "Up" ? "" : "nothing was tested: ")}on the host it looked {first}, then {here}; on the guest, shown the second blow first, it looked {GuestSays()}");
            yield return Within(StandSec, () => IsFree(wizard));
        }

        // Guest: every frame.
        private void KeepTheTwo(string[] order, bool isNew)
        {
            if (isNew)
            {
                Diagnostics.SyncRecorder.StepApart("the word of the first blow comes after that of the second");
                _sides = "";
                _watchesSides = false;
                _keepsTwo = true;
                WizardHitSync.OnePerFrame = false;
                WizardHitSync.HoldUntil = int.MaxValue;
                Answer(order, Ready);
            }
            else if (_keepsTwo && WizardHitSync.KeptBack >= 2)
            {
                _keepsTwo = false;
                _watchesSides = true;
                WizardHitSync.ShowHeldNewestFirst();
            }
            else if (_watchesSides && !WizardHitSync.HoldsHits && _sides != "" && IsFree(Wizard(0)))
            {
                _watchesSides = false;
                Answer(order, _sides);
            }
        }

        // Behind all that the mod does in this frame.
        private void LookAtTheSides()
        {
            if (!_watchesSides) return; // asked first: this runs from the first picture on, when there are no wizards yet
            var copy = Wizard(0);
            if (copy == null || copy.fsm == null || copy.fsm.currentStateName != "Hurt") return;
            string side = copy.facingDirection.ToString();
            if (!_sides.Split('+').Contains(side)) _sides += (_sides == "" ? "" : "+") + side;
        }

        private const string InFallStep = "struck-in-its-fall", InFall = "in-its-fall";
        private const int BlowsInFall = 3;
        private const float BetweenBlowsSec = 0.15f; // a fall lasts 1.4 s
        private bool _watchesFall;        // from the order on until the fall of the host's wizard is over on this screen
        private bool _tellsFall;          // guest: its answer is still to come
        private int _turnsInFall, _begunInFall, _framesInFall;
        private float _pictureAt;
        private string _picturesInFall = "", _lookedInFall = "";

        private IEnumerator StruckInItsFall()
        {
            var wizard = Wizard(0);
            yield return Within(StandSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            Order("arm", InFall);
            yield return Until("guest-watches-the-pit", LimitSec, () => GuestSays() == Ready);
            BeginFallWatch();
            void Strike(Vector2 from)
            {
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(Guest), skillID = "GroundAimsTest", damage = 1, canHitStun = true, showDamageEffect = true, hitStunDurationModifier = LongStun,
                    attackerPosition = (Vector2)wizard.transform.position + from
                }, Wizard(Guest), true);
            }
            Strike(Vector2.left);
            yield return Wait(BetweenBlowsSec);
            bool lay = wizard.fsm.currentStateName == "Hurt";
            wizard.fsm.ChangeState("Fall", true);
            int met = 0;
            foreach (var from in new[] { Vector2.up, Vector2.left, Vector2.up })
            {
                yield return Wait(BetweenBlowsSec);
                if (wizard.fsm.currentStateName == "Fall") met++;
                Strike(from);
            }
            yield return Within(5f, () => !_watchesFall && GuestSays() != Ready && GuestSays() != "");
            string here = FallSeen(), wanted = $"{BlowsInFall} turns, HurtRight, begun again 0 times";
            Check(InFallStep, lay && met == BlowsInFall && here == wanted && GuestSays() == wanted,
                (lay && met == BlowsInFall ? "" : $"nothing was tested, {met} blows met it in its fall{(lay ? "" : " and it did not lie before")}: ") + $"on the host {here}; on the guest {GuestSays()}");
            yield return Within(StandSec, () => IsFree(wizard));
        }

        private void BeginFallWatch()
        {
            _watchesFall = true;
            _turnsInFall = _begunInFall = _framesInFall = 0;
            _picturesInFall = _lookedInFall = "";
        }

        private string FallSeen() => $"{_turnsInFall} turns, {_picturesInFall}, begun again {_begunInFall} times";

        // Both screens, behind all that the mod does in this frame: what the game itself does with the host's own wizard is what the guest's copy is held to.
        private void LookAtTheWayDown()
        {
            if (!_watchesFall) return; // asked first: this runs from the first picture on, when there are no wizards yet
            var wizard = Wizard(0);
            if (wizard == null || wizard.anim == null || wizard.fsm == null || wizard.fsm.currentState == null) return;
            bool falls = wizard.fsm.currentStateName == "Fall";
            if (!falls)
            {
                if (_framesInFall > 0 && !OwnLanding.IsOnItsWay(wizard.fsm.currentStateName)) _watchesFall = false; // it has landed; the flight back has its own picture
                return;
            }
            if (++_framesInFall <= 2) return; // the animator shows the picture from before until it has run
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            string picture = new[] { "HurtUp", "HurtRight", "HurtDown" }.FirstOrDefault(one => shown.IsName(one)) ?? "another picture", looks = wizard.facingDirection.ToString();
            if (_lookedInFall != "" && looks != _lookedInFall) _turnsInFall++;
            if (_lookedInFall != "" && shown.normalizedTime < _pictureAt) _begunInFall++;
            if (!_picturesInFall.Split('+').Contains(picture)) _picturesInFall += (_picturesInFall == "" ? "" : "+") + picture;
            _lookedInFall = looks;
            _pictureAt = shown.normalizedTime;
        }

        private const string OwnStep = "hosts-own-turns-at-once";
        private const string NotStruck = "not struck";
        private int _ownStruckIn = -1; // host: the frame of the second blow
        private string _ownDrawn = ""; // and how its wizard is drawn in it

        // A step runs behind the updates of a frame and before its animators, as the landing of a leap does whose wizard is updated after the one it strikes.
        private IEnumerator HostsOwnTurnsAtOnce()
        {
            var wizard = Wizard(0);
            void Strike(Vector2 from)
            {
                bool was = wizard.health.invulnerable;
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(Guest), skillID = "GroundAimsTest", damage = 1, canHitStun = true, showDamageEffect = true, hitStunDurationModifier = 1f,
                    attackerPosition = (Vector2)wizard.transform.position + from
                }, Wizard(Guest), true);
                wizard.health.invulnerable = was;
            }
            string seen = "", wanted = "";
            int drawn = 0; // second blows that gave a picture of the stun
            foreach (var blows in new[] { new[] { Vector2.up, Vector2.left }, new[] { Vector2.left, Vector2.right }, new[] { Vector2.up, Vector2.left } })
            {
                yield return Within(StandSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
                _ownDrawn = NotStruck;
                Strike(blows[0]);
                yield return null;
                Strike(blows[1]);
                _ownStruckIn = Time.frameCount;
                yield return null;
                seen += _ownDrawn + ";";
                if (_ownDrawn != NotStruck) drawn++;
                wanted += (blows[1] == Vector2.left ? "Left mirrored" : "Right as it is") + ";";
            }
            yield return Within(StandSec, () => IsFree(wizard));
            Check(OwnStep, drawn == 3 && seen == wanted, (seen.Contains(NotStruck) ? "nothing was tested, a second blow gave no picture of the stun: " : "") + $"in the frames of the second blows the host's wizard lay: {seen} expected: {wanted}");
        }

        // Host, behind all that the mod does in this frame.
        private void LookAtTheHostsOwn()
        {
            if (_ownStruckIn != Time.frameCount) return;
            var wizard = Wizard(0);
            if (wizard == null || wizard.anim == null) return;
            _ownDrawn = !wizard.anim.GetCurrentAnimatorStateInfo(0).IsName("HurtRight") ? NotStruck
                : wizard.facingDirection + (wizard.transform.localScale.x < 0f ? " mirrored" : " as it is");
        }

        private const string HeldStep = "held-shots-fly-on", Fly = "fly";

        // Both screens make the same three shots, so that the comparison has nothing to excuse. HostsWord holds them as it holds a friend's.
        private IEnumerator HeldShotsFlyOn()
        {
            Order("arm", Fly);
            ShotsHeld.Begin();
            yield return Until("shots-are-over", LimitSec, () => ShotsHeld.Said != "");
            yield return Until("guest-says-how-they-flew", LimitSec, () => GuestSays() != "");
            Check(HeldStep, ShotsHeld.AreGood(ShotsHeld.Said) && ShotsHeld.AreGood(GuestSays()),
                (new[] { GuestSays(), ShotsHeld.Said }.Any(said => said == "" || said == ShotsHeld.NoRoom) ? "nothing was tested, a screen has not made its shots: " : "") + $"ways: of a shard of a pool that had ended while it was held, of one held before its Start, of a water shot held before its Start while it was held and after: {ShotsHeld.Said} on the host, {GuestSays()} on the guest");
        }

        private sealed class ShotsHeld : MonoBehaviour
        {
            internal static string Said = "";
            internal const string NoRoom = "no-room";
            private const float WayNeeded = 5f, RoomAround = 0.75f; // the shards fly up to 4 units
            private bool _makes;
            private Projectile? _made;
            private HostsWord.Flight _flight;
            private float _until; // so long the one that was made is to stand
            private const float LongFrameSec = 0.08f;
            private GameObject _prefab = null!;
            private Projectile? _watched;
            private Vector2 _from;
            private float _far;

            internal static void Begin()
            {
                Said = "";
                new GameObject("ShotsHeldOfTheTest").AddComponent<ShotsHeld>();
            }

            internal static bool AreGood(string said)
            {
                string[] ways = said.Split(' ');
                if (ways.Length != 4) return false;
                float[] far = ways.Select(way => float.Parse(way, CultureInfo.InvariantCulture)).ToArray();
                return far[0] > 2.5f && far[1] > 2.5f && far[2] < 0.1f && far[3] > 1.5f;
            }

            private IEnumerator Start()
            {
                Vector2 wanted = (Vector2)Wizard(0).transform.position + 6f * Vector2.up;
                // The water shot has a solid body. Where the steps before had left the wizard there was a wall here: it was pushed out sideways while it was held, and that counted as its way.
                if (!(Ground.ForAShot(WaterBounceProjectile.Prefab, wanted, Vector2.right, WayNeeded, RoomAround, out string inTheWay) is Vector2 at))
                {
                    Plugin.Log.LogInfo($"[AUTOTEST] note no-room-for-the-shots around {wanted}: {inTheWay}");
                    Said = NoRoom;
                    Destroy(gameObject);
                    yield break;
                }
                Plugin.Log.LogInfo($"[AUTOTEST] note shots-are-made-at {at}" + (inTheWay == "" ? "" : $", not at {wanted}: {inTheWay} is in the way"));
                var shard = Instantiate(IceShard.ArrowPrefab, at, Quaternion.identity).GetComponent<IceShard>();
                shard.destroyOnDisable = false;
                Release(shard, at);
                yield return null;
                HostsWord.StandStill(shard, FriendTouch.WaitSec);
                shard.flagForReset = true; // as at somebody whom it touched meanwhile
                yield return Pause(0.3f);
                Release(shard, at);
                string said = "";
                yield return Watch(shard, at, 0.4f, far => said = far);
                shard.destroyOnDisable = true;
                Destroy(shard.gameObject);

                yield return Make(IceShard.ArrowPrefab, at);
                yield return Pause(FriendTouch.WaitSec - LongFrameSec / 2f);
                LaneLink.Nap((int)(LongFrameSec * 1000f)); // it goes on later than was thought, and flies as far all the same
                yield return null;
                HostsWord.GoOn(_made!, _flight, _until);
                yield return Watch(_made!, at, 0.4f, far => said += " " + far);

                yield return Make(WaterBounceProjectile.Prefab, at);
                yield return Watch(_made!, at, FriendTouch.WaitSec, far => said += " " + far);
                HostsWord.GoOn(_made!, _flight);
                yield return Watch(_made!, at, 0.3f, far => said += " " + far);
                if (_made != null) _made.ResetProjectile();
                Said = said;
                Destroy(gameObject);
            }

            private static void Release(IceShard shard, Vector2 at)
            {
                shard.RecycleProjectile();
                shard.transform.position = at;
                Settings(shard, 25f, 0.15f);
                shard.RefreshFlightTime(true);
                shard.ReleaseIceShard(Vector2.right);
                shard.attackBox.gameObject.SetActive(false); // it is about its flight only
            }

            private static void Settings(Projectile shot, float speed, float sec)
            {
                shot.moveVector = Vector2.right;
                shot.moveSpeed = speed;
                shot.flyTime = sec;
                shot.goThroughWalls = shot.ignoreProjectileCollisions = true;
            }

            private IEnumerator Make(GameObject prefab, Vector2 at)
            {
                _prefab = prefab;
                transform.position = at;
                _made = null;
                _makes = true;
                while (_made == null) yield return null; // the next step of the bodies makes it
            }

            // In a step of the bodies, where a state makes its shots: what they touch in it comes before their Start.
            private void FixedUpdate()
            {
                if (_watched != null && _watched.gameObject.activeInHierarchy) _far = Mathf.Max(_far, Vector2.Distance(_from, _watched.rigidbody2D.position));
                if (!_makes) return;
                _makes = false;
                var shot = Instantiate(_prefab, transform.position, Quaternion.identity).GetComponent<Projectile>();
                bool isShard = shot is IceShard;
                Settings(shot, isShard ? 25f : 10f, isShard ? 0.15f : 1f);
                if (shot is IceShard shard) shard.ReleaseIceShard(Vector2.right);
                if (shot.attackBox != null) shot.attackBox.gameObject.SetActive(false);
                _flight = HostsWord.FlightOf(shot);
                HostsWord.StandStill(shot, FriendTouch.WaitSec);
                _until = Time.time + FriendTouch.WaitSec;
                _made = shot;
            }

            private static IEnumerator Pause(float sec)
            {
                for (float until = Time.time + sec; Time.time < until;) yield return null;
            }

            // By the steps of the bodies: it can end in a long frame in which it still flew, and no picture shows that way.
            private IEnumerator Watch(Projectile shot, Vector2 from, float sec, Action<string> say)
            {
                _watched = shot;
                _from = from;
                _far = 0f;
                for (float until = Time.time + sec; Time.time < until && shot != null && shot.gameObject.activeInHierarchy;) yield return null;
                _watched = null;
                say(_far.ToString("F2", CultureInfo.InvariantCulture));
            }
        }

        private const string TurnsStep = "wizard-turns-with-its-picture", Stands = "stands-and-turns";
        private const int TurnsEachWay = 3;
        private const float TurnShownSec = 1f; // CopyFacing waits before it takes the host's side
        private bool _watchesTurns; // guest
        private int _turnsSeen, _wrongWay, _lastTurn; // turns, frames the wrong way round, 1: to the left, 2: down

        private IEnumerator TurnsAsItStands()
        {
            var wizard = Wizard(0);
            yield return Within(StandSec, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            void Turn(FacingDirection way, string picture)
            {
                wizard.facingDirection = way;
                wizard.anim.Play(picture);
            }
            Turn(FacingDirection.Down, "IdleDown");
            yield return Wait(TurnShownSec);
            Order("arm", Stands);
            yield return Until("guest-watches-the-turns", LimitSec, () => GuestSays() == Ready);
            for (int i = 0; i < TurnsEachWay; i++)
            {
                Turn(FacingDirection.Left, "IdleRight");
                yield return Wait(TurnShownSec);
                Turn(FacingDirection.Down, "IdleDown");
                yield return Wait(TurnShownSec);
            }
            Order(Say_, Stands);
            yield return Until("guest-says-how-it-turned", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            Check(TurnsStep, said.Length == 2 && said[0] == (2 * TurnsEachWay).ToString(CultureInfo.InvariantCulture) && said[1] == "0",
                $"{2 * TurnsEachWay} turns on the host; turns and frames the wrong way round on the guest: {GuestSays()}");
        }

        // Guest, behind all that the mod does in this frame. It never looks to the right here, so the picture for the sides has to be mirrored, and the one for down must not be.
        private void LookAtTheTurned()
        {
            if (!_watchesTurns) return;
            var copy = Wizard(0);
            if (copy == null || copy.anim == null) return;
            var shown = copy.anim.GetCurrentAnimatorStateInfo(0);
            int way = shown.IsName("IdleRight") ? 1 : shown.IsName("IdleDown") ? 2 : 0;
            if (way == 0) return;
            if (_lastTurn != 0 && way != _lastTurn) _turnsSeen++;
            _lastTurn = way;
            if (copy.transform.localScale.x < 0f != (way == 1)) _wrongWay++;
        }

        // Guest: every frame.
        private void WatchTheFall(string[] order, bool isNew)
        {
            var copy = Wizard(0);
            if (isNew)
            {
                Diagnostics.SyncRecorder.StepApart("the word of the second blow comes after the fall");
                _awaitsFall = _awaitsBlow = false;
                _lies = "";
                Answer(order, Ready);
            }
            else if (!_awaitsFall && !_awaitsBlow && _lies == "" && copy.fsm.currentStateName == "Hurt" && copy.anim.GetCurrentAnimatorStateInfo(0).IsName("HurtRight"))
            {
                WizardHitSync.OnePerFrame = false;
                WizardHitSync.HoldUntil = int.MaxValue;
                _awaitsFall = true;
                Answer(order, Struck);
            }
            else if (_awaitsFall && copy.fsm.currentStateName == "Fall")
            {
                WizardHitSync.HoldUntil = 0; // it comes in the next frame
                _awaitsFall = false;
                _awaitsBlow = true;
            }
            else if (_awaitsBlow && _lies != "")
            {
                _awaitsBlow = false;
                Answer(order, _lies);
            }
        }

        // Behind all that the mod does in this frame.
        private void LookAtTheFall()
        {
            if (!_awaitsBlow || _lies != "") return; // asked first: this runs from the first picture on, when there are no wizards yet
            var copy = Wizard(0);
            if (copy == null || copy.anim == null || copy.fsm == null || copy.fsm.currentState == null || WizardHitSync.HoldsHits || copy.facingDirection != FacingDirection.Up) return;
            var shown = copy.anim.GetCurrentAnimatorStateInfo(0);
            _lies = copy.fsm.currentStateName + " Up " + (new[] { "HurtUp", "HurtRight", "HurtDown" }.FirstOrDefault(one => shown.IsName(one)) ?? "another picture");
        }

        private static void StrikeFrom(string side, bool freezes, int slot = 0, bool stuns = true)
        {
            var wizard = Wizard(slot);
            var by = Wizard(slot == 0 ? Guest : 0);
            bool was = wizard.health.invulnerable;
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "GroundAimsTest", damage = 1, canHitStun = stuns, showDamageEffect = true, hitStunDurationModifier = 1f,
                elementType = ElementType.Water, freezeChance = freezes ? 1e6f : 0f, freezeDuration = 1f,
                attackerPosition = (Vector2)wizard.transform.position + (side == FromLeft ? Vector2.left : Vector2.right)
            }, by, true);
            wizard.health.invulnerable = was;
        }

        private IEnumerator IceTurns()
        {
            var wizard = Wizard(0);
            yield return Within(5f, () => IsFree(wizard) && IsFree(Wizard(Guest)));
            yield return Wait(0.5f); // the guest's copy stands too, and looks as it does
            string side = wizard.facingDirection == FacingDirection.Left ? FromRight : FromLeft, wanted = side == FromLeft ? "Left" : "Right";
            Order("arm", Turns, side);
            yield return Until("guest-has-struck", LimitSec, () => GuestSays() == Ready);
            StrikeFrom(side, true);
            string here = wizard.facingDirection.ToString();
            bool froze = false;
            yield return Within(1f, () => froze = wizard.fsm.currentStateName == "Frozen");
            yield return Within(5f, () => GuestSays() != Ready && GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            Check("ice-turns", froze && here == wanted && said.Length == 3 && said[0] != wanted && said[1] == said[0] && said[2] == wanted,
                $"{here} on the host{(froze ? "" : ", not frozen")}; on the guest before its own blow, after it and as the ice came: {GuestSays()}");
        }

        private const string IceStandsStep = "ice-as-it-stands", LooksThere = "looks-there";
        private const float FollowSec = 2f; // an answer over the network, and 0.1 s at most for the turn

        private IEnumerator IceAsItStands()
        {
            var wizard = Wizard(Guest);
            yield return Within(5f, () => IsFree(wizard) && IsFree(Wizard(0)));
            yield return Wait(0.5f);
            var asked = wizard.facingDirection == FacingDirection.Down ? FacingDirection.Up : FacingDirection.Down;
            Order("arm", LooksThere, asked.ToString());
            bool followed = false;
            yield return Within(FollowSec, () => followed = wizard.facingDirection == asked);
            StrikeFrom(FromLeft, true, Guest); // the mod still looks at the wizard in this frame (PressFacing), and the ice is there in the next
            string struck = wizard.facingDirection.ToString(), ice = "";
            yield return Within(1f, () => (ice = wizard.fsm.currentStateName == "Frozen" ? wizard.facingDirection.ToString() : "") != "");
            yield return Within(FollowSec, () => GuestSays() != Ready && GuestSays() != "");
            Check(IceStandsStep, followed && struck == "Left" && ice == "Left" && GuestSays() == "Left",
                $"{(followed ? "" : "it did not follow; ")}{struck} as it was struck, {(ice == "" ? "not frozen" : ice)} in the ice; on its player's screen in the ice: {GuestSays()}");
        }

        private const string ColdStep = "ice-without-a-stun", ZoneStep = "zone-as-the-host-says", InTheZone = "zone";

        private IEnumerator IceWithoutAStun()
        {
            var wizard = Wizard(Guest);
            yield return Within(5f, () => IsFree(wizard) && IsFree(Wizard(0)));
            yield return Wait(0.5f);
            Order("arm", LooksThere, FacingDirection.Up.ToString());
            yield return Within(FollowSec, () => GuestSays() == Ready);
            wizard.facingDirection = FacingDirection.Down; // as if the input that turned its player's had not been met here yet
            StrikeFrom(FromLeft, true, Guest, stuns: false);
            string ice = "";
            yield return Within(1f, () => (ice = wizard.fsm.currentStateName == "Frozen" ? wizard.facingDirection.ToString() : "") != "");
            yield return Within(FollowSec, () => GuestSays() != Ready && GuestSays() != "");
            Check(ColdStep, ice == "Down" && GuestSays() == ice, $"{(ice == "" ? "not frozen" : ice)} in the ice; on its player's screen, where it had turned up: {GuestSays()}");
        }

        private const float ChimesForSec = 1.2f; // the game leaves a second chime of one wizard out for a second
        private static int _chimes;
        private static bool _hearsChimes;
        private float _toldAt = -1f;
        private int _alone;
        private bool _touched;

        private static void Heard(string __0)
        {
            if (__0 == "Powerup") _chimes++;
        }

        private static OverdriveRegenZone ZoneHere()
        {
            if (!_hearsChimes) F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), prefix: new HarmonyMethod(typeof(GroundAimsProof), nameof(Heard)));
            _hearsChimes = true;
            var zone = new GameObject("zone of the test");
            zone.AddComponent<BoxCollider2D>().enabled = false; // the recorder asks how large it is; the test says who touches it
            return zone.AddComponent<OverdriveRegenZone>();
        }

        private static void Touches(OverdriveRegenZone zone, Player wizard)
        {
            var body = wizard.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == wizard.transform && ((1 << c.gameObject.layer) & ChaosCollisions.layerPlayer) != 0, "body of the wizard that touches the zone");
            AccessTools.Method(typeof(OverdriveRegenZone), "OnTriggerEnter2D").Invoke(zone, new object[] { body });
        }

        private IEnumerator ZoneAsTheHostSays()
        {
            yield return Within(5f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (int slot in new[] { 0, Guest }) Wizard(slot).OverdriveProgress = 0f; // a ready one makes no chime. The meter is the host's to set: the guest waits for its word
            var zone = ZoneHere();
            Order("arm", InTheZone);
            yield return Until("guest-has-touched", LimitSec, () => GuestSays() == Ready);
            _chimes = 0;
            Touches(zone, Wizard(0));
            Touches(zone, Wizard(Guest));
            int here = _chimes;
            yield return Within(LimitSec, () => GuestSays() != Ready && GuestSays() != "");
            UnityEngine.Object.Destroy(zone.gameObject);
            Check(ZoneStep, here == 2 && GuestSays() == "0 2", $"{here} chimes on the host for two wizards; on the guest for its own touches alone and for the host's two: {GuestSays()}");
        }

        // Guest: every frame.
        private void WatchTheZone(string[] order, bool isNew)
        {
            if (isNew)
            {
                _touched = false;
                _toldAt = -1f;
            }
            if (!_touched)
            {
                if (Wizard(0).overdriveReady || Wizard(Guest).overdriveReady) return;
                _touched = true;
                var zone = ZoneHere();
                _chimes = 0;
                Touches(zone, Wizard(0));
                Touches(zone, Wizard(Guest));
                UnityEngine.Object.Destroy(zone.gameObject);
                _alone = _chimes;
                _chimes = 0;
                _toldAt = Time.unscaledTime + ChimesForSec;
                Answer(order, Ready);
            }
            else if (_toldAt >= 0f && Time.unscaledTime >= _toldAt)
            {
                _toldAt = -1f;
                Answer(order, _alone + " " + _chimes);
            }
        }

        // Guest: every frame.
        private void WatchTheIce(string[] order, bool isNew)
        {
            var own = Wizard(Guest);
            if (isNew)
            {
                WizardFacing.Turn(own, CopyFacing.PictureOf("Idle"), (FacingDirection)System.Enum.Parse(typeof(FacingDirection), order[3]));
                Answer(order, Ready);
                _waitsForIce = true;
            }
            else if (_waitsForIce && own.fsm.currentStateName == "Frozen")
            {
                _waitsForIce = false;
                Answer(order, own.facingDirection.ToString());
            }
        }

        private bool _waitsForIce; // guest

        // Guest: every frame.
        private void WatchTurns(string[] order, bool isNew)
        {
            var copy = Wizard(0);
            if (isNew)
            {
                _looked = copy.facingDirection.ToString();
                StrikeFrom(order[3], false);
                _looked += " " + copy.facingDirection;
                Answer(order, Ready);
            }
            else if (_looked != "" && copy.fsm.currentStateName == "Frozen")
            {
                Answer(order, _looked + " " + copy.facingDirection);
                _looked = "";
            }
        }

        private IEnumerator StunOfTwoBlows()
        {
            var wizard = Wizard(Guest);
            Order("arm", Stun);
            yield return Until("guest-stands", LimitSec, () => GuestSays() == Ready);
            wizard.facingDirection = FacingDirection.Right; // the blow turns it, on both screens
            yield return Within(StandSec, () => IsFree(wizard) && wizard.anim.GetAnimTime() > LongStun + 1f);
            wizard.health.invulnerable = false;
            ForgetBlows(wizard);
            string stars = "";
            foreach (float stun in new[] { LongStun, ShortStun })
            {
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(0), skillID = "GroundAimsTest", damage = 1, canHitStun = true, hitStunDurationModifier = stun,
                    showDamageEffect = true, attackerPosition = (Vector2)wizard.transform.position + Vector2.left
                }, Wizard(0));
                if (stars == "") stars = StarsOver(wizard);
            }
            float here = wizard.hitStunDurationModifier;
            yield return Within(5f, () => GuestSays() != Ready && GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            bool heard = said.Length == 4;
            float there = heard ? float.Parse(said[0], CultureInfo.InvariantCulture) : -1f;
            Check(TwoBlows, here < 1f && heard && Mathf.Abs(there - here) < 0.05f, $"{here:F2} on the host, {there:F2} on the guest");
            Check("stars-from-the-left", stars == "Left:True" && heard && said[2] == stars, $"{stars} on the host, guest: {GuestSays()}");
            Check("stun-starts-at-once", heard && said[1] == "True", heard ? "" : "the guest's wizard was never stunned");
            Check("mirrored-with-the-blow", heard && said[3] == "Left", heard ? $"struck from the left, it is drawn to the {said[3]} in that frame" : "the guest's wizard was never stunned");
        }

        // As a wizard that no blow has turned anywhere yet.
        private static void ForgetBlows(Player wizard) => StunLength((Entity.HurtState)wizard.fsm.GetState("Hurt")) = 0f;

        private static string StarsOver(Player wizard) => wizard.facingDirection + ":" + ((Entity.HurtState)wizard.fsm.GetState("Hurt")).IsStunned;

        private IEnumerator Places(int kind, Vector2 middle, string mode)
        {
            bool rest = mode == LateRest, late = mode == LateAim || rest, held = late || mode == Overdue, nobody = mode == Nobody;
            // Until the host's first word about its target a copy goes for the nearest wizard. Both stood as far away, and it came in the picture in which they were put there, while the host's wizard
            // was still on its way of six units on the guest: a frost archer that shot at once aimed at the other one, 19 and 33 degrees aside (2026-12-31_17-26-54, 22.7 s; 2026-12-28_22-48-25,
            // 163.6 s). In play nobody is put anywhere. So the host's wizard, whom the host takes of two as near, is a little nearer, and the enemy comes once both are there on the guest too.
            Vector2 host = middle + new Vector2(-1f, -3.8f), guest = middle + new Vector2(1f, -4f);
            foreach (int slot in new[] { 0, Guest }) PutWizard(slot, slot == 0 ? host : guest);
            yield return Within(SettleSec, () => false, orNot: "the guest shows both wizards where they were put");
            // The rogue aims once as it begins, and again as it throws or as its blast comes up. An earth lancer leaps, and aims again with each spike.
            int aims = States[kind] == "EarthRogueEarthCaltrop" || States[kind] == Burrow || States[kind] == Spear ? 2 : 1;
            int beforeTheBlow = rest ? 3 : aims;
            var enemy = Enemy.Spawn(Kinds[kind], middle, Level.levelContainer, false, true, false, true, false);
            // Only the attack that is measured: a rogue that wakes burrows at once, and those places counted as the caltrops'. The blow came
            // before the rogue had thrown any (2026-12-27_21-59-49).
            if (held) Enemy.PreventSkills(enemy.GetType(), _noSkills, true);
            // What happens to hit it must not kill it. Not with deathProof: only the host's would have that, a difference of our own making.
            int full = (int)enemy.health.healthStat.ModifiedValue;
            bool Lives(bool done)
            {
                if (enemy.health.CurrentHealthValue < full / 2) enemy.health.CurrentHealthValue = full;
                return done;
            }
            yield return Within(3f, () => Lives(EnemyStateSync.HasId(enemy) && enemy.fsm != null && enemy.fsm.currentState != null));
            yield return Within(1f, () => Lives(false), orNot: "it only keeps it alive for that long"); // the guest has it too
            // Some attack by themselves at once. The game begins the next attack only when that one is over: a thunder lancer that was told to throw while it was still in the
            // air for its own javelin put the light of that onto itself up there, two units apart on the two screens (2026-12-28_22-48-25, 74.5 s).
            // It begins no other: an archer shot one arrow after the other for 8 s, and this waited in vain (2026-12-29_00-20-45, 58.9 s).
            var ways = HarmlessEnemy.Make(enemy);
            // A plain blow is an attack too: a rogue was kept still 83 ms after it had begun one, and the guest's copy struck alone (2026-12-29_14-22-03, 234.8 s).
            yield return Within(StateSec, () => Lives(!EnemyKept.Attacks(enemy.fsm.currentState)));
            // Only now does the guest hold places back. A super coffin throws a block as it wakes, and the guest held the place of that one for so long that the block could hurt
            // nobody any more and was left out: "2 on the host, 1 on the guest" (the same run, 193.7 s).
            StandStill(enemy, true);
            yield return Within(SettleSec, () => Lives(false), orNot: "the guest's copy is done with its attack too");
            Order("arm", mode, (aims - 1).ToString(CultureInfo.InvariantCulture));
            yield return Until("guest-listens", LimitSec, () => GuestSays() == Ready);
            GroundAims.Places = new List<Vector2>();
            GroundAims.AtNobody = 0;
            _bombs.Clear();
            _throwing = None;
            // It catches the lid of its leap 0.38 s into its rest, a beat of its picture, just when the step ends that rest: by one frame it is heard or not, on either screen
            // (2026-12-30_10-00-49, 114.3 s, and the other way round in 09-09-36).
            const string LidSound = "snd/LancerAttackWindup", Rests = "the super coffin's rest ends as it catches its lid";
            if (Kinds[kind] == "SuperCoffin") Diagnostics.SyncRecorder.StepApart(Rests, LidSound, LidSound);
            StandStill(enemy, false);
            HarmlessEnemy.Restore(enemy, ways);
            enemy.UpdateTargetInfo(-1f, false);
            var target = enemy.closestTargetInfo;
            if (nobody) enemy.closestTargetInfo = null;
            int before = GroundAims.Places.Count; // of its own attack
            if (Kinds[kind] == BigGhoul) yield return BeginAsInGame(enemy, States[kind]); // its wind-up goes by its picture
            else enemy.fsm.ChangeState(States[kind], true);
            enemy.closestTargetInfo = target;
            Diagnostics.SyncRecorder.StepOver(Rests);
            bool entered = enemy.fsm.currentStateName == States[kind];
            yield return Within(StateSec, () => Lives(enemy.fsm.currentStateName != States[kind] || late && GroundAims.Places.Count >= before + beforeTheBlow));
            if (late)
            {
                yield return Wait(StunAfter); // the rogue throws its caltrops one by one
                // It breaks for everybody to see, as in every attack of the game. Broken quietly it was seen to break on the guest alone (2026-12-29_01-48-12, 178.9 s).
                if (enemy is MiniBoss small) small.AllowHurtState(true, false, false);
                enemy.health.TakeDamage(new AttackInfo
                {
                    entity = Wizard(0), skillID = "GroundAimsTest", damage = 1, canHitStun = true, hitStunDurationModifier = StunSec,
                    attackerPosition = (Vector2)enemy.transform.position + Vector2.left
                }, Wizard(0));
                if (enemy.fsm.currentStateName != "Hurt") enemy.fsm.ChangeState("Hurt", true); // some have to be hit more often
                yield return Within(1f, () => Lives(false), orNot: "it only keeps it alive for that long");
            }
            // The last place is still held back on the guest. In play no death overtakes a place: both come in the same order.
            // Meanwhile it begins no attack of its own. The big ghoul did, and died 33 ms after that one had struck: the guest, which also held its place back, never showed it (2026-12-29_14-12-45, 276.6 s).
            if (mode == Overdue)
            {
                HarmlessEnemy.Make(enemy);
                yield return Within(OverdueBy + SettleSec, () => Lives(false), orNot: "it only keeps it alive for that long");
                yield return Within(StateSec, () => Lives(!EnemyKept.Attacks(enemy.fsm.currentState)));
            }
            if (enemy != null) enemy.health.TakeDamage(new AttackInfo { skillID = "GroundAimsTest", damage = 99999 });
            if (held) Enemy.PreventSkills(enemy!.GetType(), _noSkills, false);
            yield return Wait(1.5f);
            Order(Say_, mode);
            yield return Until("guest-says-where", LimitSec, () => GuestSays() != "");
            var here = GroundAims.Places;
            GroundAims.Places = null;
            string said = GuestSays();
            int[] counts = new int[5];
            if (said.IndexOf(';') is int cut && cut > 0)
            {
                counts = said.Substring(0, cut).Split(' ').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                said = said.Substring(cut + 1);
            }
            string bombs = "", throwing = said.Substring(said.LastIndexOf(';') + 1);
            if (said.IndexOf(';') >= 0) said = said.Substring(0, said.LastIndexOf(';'));
            if (said.IndexOf(';') is int last && last > 0)
            {
                bombs = said.Substring(last + 1);
                said = said.Substring(0, last);
            }
            string[] there = said == None ? new string[0] : said.Split('/');
            string wrong = there.Length != here.Count ? $"{here.Count} on the host, {there.Length} on the guest"
                : string.Join(", ", Enumerable.Range(0, here.Count).Where(i => Vector2.Distance(here[i], Place(there[i])) > SamePlace)
                    .Select(i => $"place {i + 1} of {here.Count}: host {here[i].x:F2},{here[i].y:F2}, guest {there[i]}").ToArray());
            int waits = counts[0], made = counts[1], early = counts[2], unasked = counts[3], atNobody = counts[4];
            // Late: how many the guest made after the blow. The rogue's first aim makes nothing.
            int expected = here.Count - (aims - 1);
            if (rest && here.Count < beforeTheBlow) wrong = $"nothing was tested, the series was cut short: {here.Count} places on the host before the blow, not {beforeTheBlow}";
            if (wrong == "" && late && made != expected) wrong = $"the guest made {made} of {expected} after the blow";
            if (wrong == "" && mode == Overdue && made == 0) wrong = "the guest made nothing later than its attack";
            if (wrong == "" && !held && early > 0) wrong = $"the guest aimed {early} times before the host's place was there";
            if (wrong == "" && mode == Aim && unasked > 0) wrong = $"the guest aimed {unasked} times without waiting for the place, which had come by itself";
            if (wrong == "" && mode == Aim && waits < aims) wrong = $"the guest waited for {waits} of {here.Count} places";
            if (wrong == "" && nobody && (GroundAims.AtNobody == 0 || atNobody != GroundAims.AtNobody)) wrong = $"{GroundAims.AtNobody} attacks at nobody on the host, {atNobody} on the guest";
            Check(NameOfPlaces(kind, mode), entered && (nobody || here.Count > 0) && wrong == "",
                wrong == "" ? $"{here.Count} places, waited for {waits}, made later {made}" + (entered ? "" : ", it never attacked") : wrong);
            if (mode == Overdue && SeenToThrow.Contains(States[kind]))
                Check($"throws-overdue-{Kinds[kind]}", SamePicture(_throwing, throwing), $"picture and how far it is, as it throws: {_throwing} on the host, {throwing} on the guest");
            if (Kinds[kind] != "EarthArcher" && States[kind] != Burrow && States[kind] != Caltrops) yield break;
            var thrown = bombs == None || bombs == "" ? new Vector2[0] : bombs.Split('/').Select(Place).ToArray();
            if (States[kind] == Caltrops)
            {
                // Those with a shorter way are there first.
                var left = _bombs.ToList();
                bool all = thrown.Length == _bombs.Count && _bombs.Count > 0;
                foreach (var one in thrown)
                {
                    int nearest = left.FindIndex(p => Vector2.Distance(p, one) <= CaltropRests);
                    all &= nearest >= 0;
                    if (nearest >= 0) left.RemoveAt(nearest);
                }
                Check($"lands-{mode}-{Kinds[kind]}-caltrops", all, $"{Text(_bombs)} on the host, {bombs} on the guest");
                yield break;
            }
            Check($"lands-{mode}-{Kinds[kind]}", _bombs.Count > 0 && _bombs.Count == here.Count / aims && thrown.Length == _bombs.Count
                    && !_bombs.Where((bomb, i) => Vector2.Distance(bomb, thrown[i]) > SamePlace).Any(),
                $"{Text(_bombs)} on the host, {bombs} on the guest, aimed at {Text(here)}");
        }

        private static void StandStill(Enemy enemy, bool begins)
        {
            if (EnemyKept.Still(enemy, begins) && begins) enemy.movement.EndMovement(); // else it slides on
        }

        private static Vector2 Place(string text)
        {
            string[] xy = text.Split(',');
            return new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (Test.IsHostRole) return;
            if (_awaitsFall && order[2] != Falls) // that step gave up: nothing stays held back
            {
                WizardHitSync.HoldUntil = 0;
                _awaitsFall = false;
            }
            if (_keepsTwo && order[2] != Overtaken) // the same
            {
                WizardHitSync.HoldUntil = 0;
                _keepsTwo = false;
            }
            if (order[2] == Overtaken)
            {
                KeepTheTwo(order, isNew);
                return;
            }
            if (order[2] == Arcs)
            {
                if (isNew && order[1] == "arm")
                {
                    _arcTouches = _firstBursts = _moreBursts = 0;
                    _touchesTwice = true;
                }
                else if (isNew) _touchesTwice = false;
                Answer(order, order[1] == "arm" ? Ready : $"{_arcTouches} {_firstBursts} {_moreBursts}");
                return;
            }
            _touchesTwice = false;
            if (order[2] == Fly)
            {
                if (isNew) ShotsHeld.Begin();
                else if (ShotsHeld.Said != "") Answer(order, ShotsHeld.Said);
                return;
            }
            if (order[2] != Called) _awaitsStrip = false;
            if (order[2] == Called)
            {
                WatchTheStrip(order, isNew);
                return;
            }
            if ((_awaitsFree || _awaitsIce) && order[2] != Breaks) // the same
            {
                if (_awaitsFree) WizardHitSync.HoldUntil = 0;
                _awaitsFree = _awaitsIce = false;
                InputCapture.SetScriptedProvider(null);
            }
            if (order[2] == Breaks)
            {
                WatchThePress(order, isNew, now);
                return;
            }
            if (order[2] == Stun)
            {
                if (isNew)
                {
                    _wasHurt = _atOnce = false;
                    _drawn = "";
                    Own.facingDirection = FacingDirection.Right;
                    ForgetBlows(Own);
                    _stands = true;
                    Answer(order, Ready);
                }
                if (_stands && !_wasHurt && IsFree(Own))
                {
                    _standing = Own.anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
                    Own.anim.Play(_standing, 0, 0f);
                }
                if (_stands && _wasHurt && IsFree(Own))
                {
                    _stands = false;
                    Answer(order, _stun.ToString("F2", CultureInfo.InvariantCulture) + " " + _atOnce + " " + _stars + " " + _drawn);
                }
                return;
            }
            if (order[2] == InFall)
            {
                if (isNew)
                {
                    BeginFallWatch();
                    _tellsFall = true;
                    Answer(order, Ready);
                }
                else if (_tellsFall && !_watchesFall)
                {
                    _tellsFall = false;
                    Answer(order, FallSeen());
                }
                return;
            }
            if (order[2] == LooksThere)
            {
                WatchTheIce(order, isNew);
                return;
            }
            if (order[2] == InTheZone)
            {
                WatchTheZone(order, isNew);
                return;
            }
            if (order[2] == Turns)
            {
                WatchTurns(order, isNew);
                return;
            }
            if (order[2] == Stands)
            {
                if (!isNew) return;
                _watchesTurns = order[1] == "arm";
                if (_watchesTurns) _turnsSeen = _wrongWay = _lastTurn = 0;
                Answer(order, _watchesTurns ? Ready : _turnsSeen + " " + _wrongWay);
                return;
            }
            if (order[2] == Falls)
            {
                WatchTheFall(order, isNew);
                return;
            }
            if (order[2] == Outlast)
            {
                WatchIce(order, isNew);
                return;
            }
            if (order[2] == Ice)
            {
                if (isNew)
                {
                    Diagnostics.SyncRecorder.StepApart("blows and ice are held back");
                    WizardHitSync.OnePerFrame = order[3] == Apart;
                    WizardHitSync.HoldUntil = order[3] == Three ? 3 : 2;
                    _shown = -1f;
                    Answer(order, Ready);
                }
                else if (!WizardHitSync.HoldsHits && _iceAsked)
                {
                    if (_shown < 0f) _shown = now;
                    else if (now - _shown > 0.1f)
                    {
                        _iceAsked = false;
                        Answer(order, Own.fsm.currentStateName);
                    }
                }
                if (isNew) _iceAsked = true;
                return;
            }
            if (!isNew) return;
            if (order[2] == Turned)
            {
                if (order[1] == "arm")
                {
                    _strikes = _turnedWrong = _hurts = 0;
                    _wasStriking = false;
                    _struck = EnemyStateSync.TryGetEnemy(int.Parse(order[3], CultureInfo.InvariantCulture), out var copy) ? copy as Enemy : null;
                    Answer(order, _struck == null ? "no ghoul" : Ready);
                    return;
                }
                _struck = null;
                Answer(order, $"{_strikes} {_hurts} {_turnedWrong}");
                return;
            }
            if (order[2] == Ring)
            {
                if (order[1] == "arm") ClearRings();
                Answer(order, order[1] == "arm" ? Ready : RingsSeen());
                return;
            }
            if (order[2] == Again)
            {
                if (order[1] != Say_) ArmAgain(order[1] == "arm");
                Answer(order, order[1] != Say_ ? Ready : $"{_fliesAgain} {_hangs}");
                return;
            }
            if (order[2] == Walk)
            {
                WatchWalk(order);
                return;
            }
            if (order[2] == Way)
            {
                WatchOrb(order);
                return;
            }
            if (order[1] == "arm")
            {
                Diagnostics.SyncRecorder.StepApart("places and times of the thrown things: " + order[2]);
                _bombs.Clear();
                _throwing = None;
                _swords.Clear();
                GroundAims.Places = new List<Vector2>();
                GroundAims.Shift = ShiftBy * Vector2.right;
                CaltropLanding.Shift = CaltropsBeside * Vector2.up;
                GroundAims.HoldBackSec = order[2] == Aim ? HoldBack : 0f;
                GroundAims.HoldFrom = order[2] == LateAim || order[2] == LateRest || order[2] == Overdue ? int.Parse(order[3], CultureInfo.InvariantCulture) : -1;
                GroundAims.HoldSec = order[2] == Overdue ? OverdueBy : 0f;
                EnemyStateSync.HoldsStates = order[2] == Rush;
                GroundAims.LateWords = GroundAims.MadeLate = GroundAims.Early = GroundAims.Unasked = GroundAims.AtNobody = 0;
                Answer(order, Ready);
                return;
            }
            string all = Text(GroundAims.Places!);
            GroundAims.Places = null;
            GroundAims.Shift = CaltropLanding.Shift = Vector2.zero;
            GroundAims.HoldBackSec = 0f;
            GroundAims.HoldFrom = -1;
            GroundAims.HoldSec = 0f;
            EnemyStateSync.HoldsStates = false;
            string counts = string.Join(" ", new[] { GroundAims.LateWords, GroundAims.MadeLate, GroundAims.Early, GroundAims.Unasked, GroundAims.AtNobody }
                .Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray());
            Answer(order, counts + ";" + all + ";" + (order[2] == Rush ? "" : Text(_bombs) + ";") + (order[2] == Rush ? Text(_swords) : _throwing));
        }

        // What is drawn: behind all that the mod does in this frame.
        private void LookAtTheBlow()
        {
            LookAtTheFall();
            LookAtTheSides();
            KeepFlying();
            if (_stands && _wasHurt && _drawn == "" && Own != null) _drawn = Own.transform.localScale.x < 0f ? "Left" : "Right";
        }

        private static void BlowsShown() => _running?.AfterTheBlows();

        private void AfterTheBlows()
        {
            if (!_stands || Own == null || Own.fsm == null || Own.fsm.currentStateName != "Hurt") return;
            if (!_wasHurt)
            {
                _atOnce = Own.anim.GetCurrentAnimatorStateInfo(0).fullPathHash != _standing;
                _stars = StarsOver(Own);
            }
            _wasHurt = true;
            _stun = Own.hitStunDurationModifier;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
