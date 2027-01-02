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
    // crate-shot (2 instances): the host's wizard fires at an icicle or a tree that stands in the same place on both screens. The guest's copy
    // of the shot is held at its start until the host's word has broken it there, and can touch nobody. With hits
    // between wizards off and on.
    //   ends-<co-op|versus>     a fireball ends at its first touch: the guest's must end where the icicle stood, not fly on
    //   goes-on-<co-op|versus>  a flame slash goes through what it touches: the guest's must fly on as the host's does
    //   tree-<co-op|versus>     but it ends at the wall inside a tree. The host's touches nobody either and the tree breaks after that:
    //                           whether a blow breaks it before the slash is at the wall is luck in the game itself
    //   wizard-versus           a fireball hits the guest's wizard on the host's screen. The guest's copy of it, held for 0.5 s, touches nobody and must end there too
    //   enemy-<co-op|versus>    the same with a knight in its way
    //   lance-<co-op|versus>    the same with an ice lance and a knight that it cannot carry along: it breaks there. Without BreaksThere in PropSync.cs they fail
    //   lance-alone-<co-op|versus>  only the guest's copy of the lance meets that knight: it flies on as the host's does. Without LanceWaits in PropSync.cs they fail
    //   enemy-alone-<co-op|versus>  the same with a fireball, an ordinary shot. Without FriendShots.cs (begin Patch with "return;") they fail: it ends at the knight
    //                           In HostsWord.cs, StandStill with sec, leave out the two clocks: they fail too, it flies on but ends four units too soon
    //   host-silent-<co-op|versus>  the host's game stands still for 0.8 s while its fireball flies at a knight and the guest's copy is on its way, so no word can come: the copy ends at the knight,
    //                           and does not fly through it. In FriendTouch.WhenOver, return FliesOn at once: they fail, it bursts at the wall behind
    //   lance-silent-*, ball-silent-*, spear-silent-*  the same with an ice lance that cannot carry the knight, a ball of lightning, which waits at it and catches it when the host's does, and
    //                           a shock spear of the host's wizard, whose touch must not be taken back. In LancesUnsaid.cs, let BreaksNow return false and Tick do nothing: lance-silent-* fail, in
    //                           TargetCaughtSync.cs, IsPast, ask only for the time: ball-silent-* fail, in ReboundSync.cs let HeardTime be Time.time: spear-silent-* fail
    //   sentry-silent-<co-op|versus>  the host's game stands still for 1.5 s while its Air Sentry throws: the guest's waits, throws as many, from the same places, and ends with as many arrows left.
    //                           In SentryShots.cs, leave out WaitForTheHost and let HasWaited ask only for the time: they fail, it lets go of all that it holds at once
    //   falcon-silent-<co-op|versus>  the host's game stands still for 1.5 s while its Wind Falcon goes for a knight: the guest's hangs where it turns until the host's has turned, and turns there.
    //                           In FalconTurns.cs, MayTurn, leave out HostsWord.Longer: they fail, it turns alone
    //   bubble-alone-<co-op|versus>  the same with a bubble, which nothing steers: only its body knows its flight. In HostsWord.cs, GoOn, leave out what is after
    //                           "if (flight.Steered)": they fail, the bubble stays where it met the knight
    //   helper-<co-op|versus>   the host's fireball ends at a minion of the guest's wizard: the guest's copy of it, held for 0.5 s, must end there too. In co-op no wizard's shot
    //                           touches a minion, those of enemies do: the test makes the fireball one of an enemy. Without NamedOf in PropSync.cs (return null for a helper) they fail
    //   helper-alone-<co-op|versus>  only the guest's copy meets the minion: it flies on as the host's does. Without WizardHelpers.IsOne in FriendShots.cs they fail
    //   evaded-versus           a fireball that the guest's wizard evades on the host, and by its own screen's dice does not: it flies on there too. Without the part with
    //                           IsOwn(target) in FriendShots.cs it fails, the fireball ends at the wizard
    //   wizard-alone-versus     only the guest's copy meets the guest's wizard, which nothing lets evade: it flies on as the host's does. Without the same part it fails, as evaded-versus does
    //   landed-versus           the guest's wizard comes out of a pit just as a fireball passes: on the guest's screen before the ball is there, on the host's as it is in it.
    //                           It goes off at the host's place. Without the part with IsOwn(target) in FriendShots.cs it fails, it goes off a unit before that
    //   beside-its-copy-<co-op|versus>  the guest's copy of the host's wizard stands 0.9 units aside and makes a shot: it begins at the host's hand. Without ShotStarts.cs
    //                           (begin Patch with "return;") they fail, it begins 0.9 units beside it
    //                           So do the far end of a Vacuum Shot and the outer circle of an Aero Ripple, four units ahead. Without it: in ShotStarts.cs leave out one of the
    //                           two arcana, and its number is 0.9
    //   splash-<co-op|versus>   that last blow is one of water: both screens show exactly one splash, the guest's by the host's word
    //   wall-spark-<co-op|versus>  the slash that ended at the wall inside the tree showed one spark there on both screens
    // Without the fix: in PropSync.cs, EndShot, leave out the part with Sparks(by): wall-spark-* fail, the guest shows none.
    //   pushed-early-<co-op|versus>  a barrel was pushed 0.4 units on the guest's screen before its place was noted: it goes where the host's is pushed and breaks with it
    // Without the fix: in PropSync.cs, HomeNow, return prop.transform.position at once: pushed-early-* fail, the guest's barrel stays and stands.
    //   silent                  a blow that the game does not show, as a boss's, breaks a tree. No knock is heard on either screen
    //   heavy-*                 a blow breaks an icicle on the host, and the guest's copy of it rolled the other dice: critical there and not here, or the
    //                           other way round; or the guest's wizard broke it there first. Both screens hear the heavy sound as often as the host's dice say
    //   heavy-outlasted*        the same with a blow that the icicle outlasts, as an elemental chest does: it still stands on both screens
    //   heavy-by-both           the guest's wizard breaks it, and in the same frame the guest's copy of the host's wizard hits it too: it is gone on both screens
    //   word-first              the guest's wizard breaks it, and its word is on the host before the host's copy of that blow: the copy still meets the icicle
    // Without the fix: in PropSync.cs, CopySec = 0: word-first fails, the word broke it at once and the copy meets nothing.
    //   arc-burst               a fire arc breaks it on the host and bursts there; the guest's copy of the arc waits beside it until the word has broken it, and bursts too
    // Without the fix: in PropSync.cs, ShowHit, leave out BurstOfAnArc: arc-burst fails, none on the guest.
    //   arc-burst-behind        the same, but the guest's copy is still 2.6 units off as the word breaks it: it bursts as it comes by. Without the fix (BurstOfAnArc, no Owe): none on the guest
    //   arc-burst-barrel        the arc sets off a barrel, which stands until it explodes. The guest's copy waits beside it until the word has come, and then touches it: one burst on both
    // Without the fix (PropSync.ShowHit, leave out the question for a barrel): two on the guest.
    //   arc-burst-high          the same with the guest's arc at the far upper side, where a fire orb of the host's broke one: 2.03 units from its foot, 1.43 from its body. It flies away from there
    //                           once the word has come, so that none is owed. With prop.transform.position in BurstOfAnArc: none on the guest
    //   leaves-*                a tree that a blow does not fell drops leaves. A blow of the guest's copy alone: on no screen. One on the host alone: once
    //                           on both. One of the guest's own wizard on both: once on both, not again by the host's word
    // Without the fix: in StruckSync.cs, LeavesFall, begin with "return true;": leaves-of-a-copy and leaves-of-the-host fail.
    // In ShowLeaves, leave out "if (shown >= 0)" and its block: leaves-of-its-own fails, the guest sees them twice.
    //   blow-*                  the sound of a blow on an icicle that stands it. One of the guest's copy of the host's wizard alone: on no screen. One on the host alone:
    //                           once on both. One of the guest's own wizard on both: once on both. blow-breaks: the copy's blow of ice comes to one that
    //                           the host breaks with fire: the guest hears the fire and no ice
    //                           blow-and-silent, blow-and-another: a blow of ice breaks it on the host, and in the same frame comes one that shows nothing, or one of
    //                           fire. Both screens hear the ice, and the fire too
    //   blow-and-touch, touch-and-blow, heavy-and-touch: a blow of ice would break it on the host, and in the same step the host's wizard runs into it, after the blow or before it;
    //                           the third with a critical blow. Both screens hear the blow
    // Without the fix: in PropSync.cs, Note, leave out TellBlowBefore: blow-and-touch and heavy-and-touch fail. In HitFinalizer leave out "_known.Contains": touch-and-blow fails.
    // Without the fix: in DyingBlows.cs, TryTake, begin with "look = 0; return false;" and in IsFurther with "return false;": blow-and-silent and blow-and-another fail, no ice there.
    // Without the fix: in PropSync.cs, HitPrefix, leave out "givenAttackInfo.showDamageEffect = false": blow-of-a-copy and blow-breaks fail. In StruckSync.cs,
    // TellBlow, begin with "return;": blow-of-the-host fails. In ShowBlow, leave out the line with WasShown: blow-of-its-own fails, the guest hears two.
    //   burn                    the guest's wizard strikes an icicle with a burn that cannot miss: it burns on neither screen. The host's does: both
    // Without the fix: in EnemyStatusSync.cs, MayRoll, return true: burn fails, the guest's icicle burns by its own dice. In Added, leave out
    // the part with Destructible: burn fails, the guest's does not burn after the host's blow.
    //   burn-broken             the guest's wizard breaks an icicle there first, and the host's catches fire before it breaks: both screens hear the flame once,
    //                           and the icicle that stands beside it does not burn
    // Without the fix: in EnemyStatusSync.cs, Show, leave out the part with BrokeAt: burn-broken fails, none on the guest.
    // In PropSync.cs, StandingAt, begin with "nearest = SamePlace": burn-broken fails, the one beside it burns on the guest.
    // Without the fix: in PropSync.cs, HitPrefix, leave out the line with _reported: heavy-by-both fails, it still stands on the guest's screen.
    // Without the fix: in StruckSync.cs, TellHeavy, begin with "return;": heavy-outlasted fails, the guest hears none.
    // Without the fix: in PropSync.cs, HostTellsHowHeavy, return false: heavy-plain fails, and heavy-by-the-guest hears two.
    //   sisters-<co-op|versus>  the host's wizard dashes with the wings of frost at a still knight. One attack touches the same enemy only once in half a second, so after the first
    //                           shard the others fly through it. On the guest's screen none may stand in the air there for longer than a word is on its way
    // Without the fix: in FriendShots.cs, begin SistersFlyOn with "return;": sisters-* fail, a shard stands for 0.12 s.
    // The heavy sound has to come from the body of the icicle, also once that is gone. In PropSync, let BodyOf give back "home": heavy-by-the-guest and
    // heavy-by-both say "beside 1".
    // In ShowHit, leave out PlayCritical: heavy-critical fails. In Handled, leave out the part with IsHeavy: heavy-by-the-guest hears none.
    // Without the fix: in PropSync.cs, ShowHit, leave out "if (_blow != 0 ...)" and what follows: splash-* fail.
    // In ShowHit, a knock of its own if _blow is 0: silent fails.
    // Without the fix: in PropSync.cs, HasTouched, leave out TellEnd: wizard-versus fails, the guest's shot flies on. TellEndAtEnemy: enemy-* fail.
    // Without the fix: in PropSync.cs, EndShots, leave out IsOver. Expected then: ends-*, tree-* and wizard-versus fail, the guest's shot flies on.
    //   ball-<co-op|versus>     a ball of lightning stays on what it meets and strikes from there: the guest's catches where the icicle stood, though
    //                           the host's word broke it first. Without the fix: in PropSync.cs, where NoteShot is called, leave out
    //                           "|| Catches(shot)": ball-* fail, the guest's ball flies past. And it has to stay there as long as the host's: in PropSync.cs, CatchAt, set
    //                           flagForReset at its end: ball-* and ball-by-the-guest-* fail, one is gone at once
    //   by-the-guest-*, ball-by-the-guest-*  the other way round: the guest's wizard fires, and the host's copy of its shot is held and touches nothing until
    //                           the guest's report has broken the icicle on the host. It must end there. Without the fix: in PropSync.cs, HasTouched, leave out
    //                           NoteOwnShot: they fail, the host's flies on
    //   twins-<by-the-host|by-the-guest|by-both>-<co-op|versus>   two pairs of icicles, both of a pair on the same spot with another name, and made in another order on the
    //                           guest's screen. Of one pair the first is broken, of the other the second: the same one must stand on both screens. by-both: the guest's
    //                           wizard breaks the one and the host's the other before either has heard: none stands. Without the fix: in PropSync.cs let LookOf return 0:
    //                           all six fail
    //   pit-<co-op|versus>      a barrel is over a pit on the guest's screen alone: it does not fall there. Then the host's is: it falls once on both screens, at the same place
    // Without the fix: in PropSync.cs, MayFall, return true: pit-* fail, the guest's falls alone. In FallPostfix begin with "return;": they fail, the guest's never falls.
    [Scenario("crate-shot")]
    internal sealed class CrateShotProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Skill = "Skill2", None = "none", Tough = "tough", Barrel = "barrel"; // Tough: in the order that arms a prop, no blow brings it down
        private const int ArcanaSlot = 2;
        private const float ReadySec = 10f, CastSec = 6f, HoldSec = 0.1f, RetrySec = 1.5f;
        private const float Away = 2f, Beside = 0.3f, Near = 1.6f, Before = 2.5f, Beyond = 2f; // the prop from the middle, one step from the next; what counts
        // The icicles that are struck stand so far above the line of the shots. Some stay for good (burn, heavy-outlasted*), and 1.5 above the middle they stopped
        // the shots of the versus steps that came after them (crate-shot 2026-12-28_11-56-19).
        private const float StruckRow = 4f, CloseBy = 0.2f; // CloseBy: nearer than what counts as the same place (PropSync)
        private Destructible? _beside; // the prop of the order before

        private static readonly string[] Ids = { "ShootFireball", "UseFlameSlash", "UseFlameSlash", "ShootFireball", "ShootFireball", "ThrowIceLance", "ThrowIceLance", "ShootFireball", "ShootBallLightning", "SummonBubbleBarrage", "ShootFireball", "ShootFireball", "ShootFireball", "ShootFireball", "ShootFireball", "ShootFireball", "ShootBallLightning" };
        private static readonly string[] Names = { "ends", "goes-on", "tree", "wizard", "enemy", "lance", "lance-alone", "enemy-alone", "ball", "bubble-alone", "evaded", "landed", "helper", "helper-alone", "wizard-alone", "by-the-guest", "ball-by-the-guest" };
        private const int GoesOn = 1, AtTree = 2, AtWizard = 3, AtEnemy = 4;
        private static readonly int LanceAtEnemy = Array.IndexOf(Names, "lance"), LanceAlone = Array.IndexOf(Names, "lance-alone"), EnemyAlone = Array.IndexOf(Names, "enemy-alone"), BubbleAlone = Array.IndexOf(Names, "bubble-alone"), ByTheGuest = Array.IndexOf(Names, "by-the-guest"); // others add kinds behind and before them
        private static readonly int Evaded = Array.IndexOf(Names, "evaded"), Landed = Array.IndexOf(Names, "landed"), AtHelper = Array.IndexOf(Names, "helper"), HelperAlone = Array.IndexOf(Names, "helper-alone"), WizardAlone = Array.IndexOf(Names, "wizard-alone"), Rows = Ids.Length - 5; // these five have a place of their own, not one in the row
        private const string HelperId = "UseFireMinion", EnemysShot = "CrateShotEnemy";
        private const float LandedSpeed = 24f, SameBlast = 0.3f; // slower than it flies: a picture is 0.4 units then, not one
        private static readonly AccessTools.FieldRef<Player.PlayerTeleToLocState, bool> FlightOver = AccessTools.FieldRefAccess<Player.PlayerTeleToLocState, bool>("moveCompleted");
        private static readonly AccessTools.FieldRef<Player.PlayerTeleToLocState, ChaosQuickStopwatch> Flight = AccessTools.FieldRefAccess<Player.PlayerTeleToLocState, ChaosQuickStopwatch>("moveStopwatch");
        private bool _lands, _burst;
        private const string EvadeId = "CrateShotEvade";
        private const float WordSec = 0.5f; // the host's shot has hit the wizard by then
        private static readonly Type[] Shots = { typeof(Fireball), typeof(FlameSlash), typeof(FlameSlash), typeof(Fireball), typeof(Fireball), typeof(IceLance), typeof(IceLance), typeof(Fireball), typeof(BallLightning), typeof(BubbleProjectile), typeof(Fireball), typeof(Fireball), typeof(Fireball), typeof(Fireball), typeof(Fireball), typeof(Fireball), typeof(BallLightning) };

        private Destructible? _prop;
        private Vector2 _stood, _start, _last;
        private const float PastHim = 2f;
        private readonly List<Collider2D> _switchedOff = new List<Collider2D>();
        private bool _missesOnlyHim, _aside;
        private Projectile? _shot;
        private bool _fired, _held, _late, _cast, _casts, _touchesNothing;
        private float _releaseAt, _pressAt, _holdUntil;
        private float _caughtAt, _stayed; // a ball of lightning: when it met something, and how long it was there
        private static readonly AccessTools.FieldRef<BallLightning, bool> BallCaught = AccessTools.FieldRefAccess<BallLightning, bool>("targetHit");
        private const float StaysAlike = 0.25f, LeastStay = 0.4f;
        private BossRoomEventHandler? _room;
        private string _said = "", _brokeOn = "";
        private int _done, _heavies, _trees, _early;
        private static CrateShotProof? _running;
        private FireArc? _arc;
        private Vector2 _arcFrom;
        private static int _splashes, _knocks, _heavy, _leaves, _bursts, _arcBursts, _wallSparks, _flames, _ice, _fire; // since the prop was made

        public CrateShotProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireExplosion), "Explode"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(Burst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireArc), "OnTargetHit"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(ArcBursts)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Fireball), "PlayImpact"), prefix: new HarmonyMethod(typeof(CrateShotProof), nameof(GoesOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(IceLance), "ResetProjectile"), prefix: new HarmonyMethod(typeof(CrateShotProof), nameof(LanceEnds)));
            GuestClaims.BelieveAll = true;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterHitEffect), "EmitSingle"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(Splashed)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitSparkEmitter), "EmitSingle"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(Sparked)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayWithDistAndSPR"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(Knocked)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(FlameHeard)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), "CheckAttackHistory"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(MayTouch)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LeafEmitter), "EmitSingle"), postfix: new HarmonyMethod(typeof(CrateShotProof), nameof(LeavesFell)));
        }

        private static void FlameHeard(string __0)
        {
            if (__0 == "FlameLight") _flames++;
        }

        private static void LeavesFell() => _leaves++;

        // A postfix runs for a sound that the mod has left out too.
        private static int _heavyBeside;
        private static Vector2 _body; // where the hits on the prop are shown; an icicle's is 0.75 above its foot
        private const float AtItsBody = 0.3f;
        private static string HeavyBeside => _heavyBeside > 0 ? $" beside {_heavyBeside}" : "";

        private static void Knocked(string __0, Vector2 __1, bool __runOriginal)
        {
            if (!__runOriginal) return;
            if (__0 == HitEffects.CriticalSound && Vector2.Distance(__1, _body) > AtItsBody) _heavyBeside++;
            if (__0 == HitEffects.CriticalSound) _heavy++;
            if (__0 == "ImpactPhysicalLight") _knocks++;
            if (__0 == "ImpactIce") _ice++;
            if (__0 == "ImpactFire") _fire++;
        }

        private static void Splashed() => _splashes++;

        // Where a shot meets a wall the two places are one; at a blow they are a little apart.
        private static void Sparked(Vector3 __1, Vector3 __2)
        {
            if (__1 == __2) _wallSparks++;
        }

        // -- Two on one spot: both sides ----------------------------------------------------------

        private static readonly string[] Breakers = { "by-the-host", "by-the-guest", "by-both" };
        private const float TwinsApart = 1.2f;
        private readonly Destructible?[] _twins = new Destructible?[4]; // of the first spot One and Two, then of the second
        private static string NameOfTwins(string by, bool versus) => "twins-" + by + (versus ? "-versus" : "-co-op");

        private void MakeTwins(Vector2 at)
        {
            foreach (int nth in Test.IsHostRole ? new[] { 0, 1, 2, 3 } : new[] { 1, 0, 3, 2 })
            {
                var place = at + nth / 2 * TwinsApart * Vector2.left;
                var made = UnityEngine.Object.Instantiate(Icicle.Prefab, place, Quaternion.identity, Level.levelContainer);
                made.name = (nth % 2 == 0 ? "TwinOne" : "TwinTwo") + "(Clone)";
                _twins[nth] = made.GetComponentInChildren<Destructible>();
                _twins[nth]!.name = made.name;
            }
        }

        private void BreakTwins(int slot, params int[] which)
        {
            foreach (int nth in which)
                if (_twins[nth] is Destructible one && one != null && !one.destroyed)
                    one.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", skillCategory = Wizard(slot).skillCategory, damage = 99999, showDamageEffect = true,
                        entity = Wizard(slot), attackerPosition = (Vector2)one.transform.position + Vector2.left }, Wizard(slot));
        }

        private string Twins => "twins " + string.Join("", _twins.Select(one => one != null && !one.destroyed ? "+" : "-").ToArray());

        // -- A barrel over a pit: both sides -------------------------------------------------------

        private const float FromPit = 2f, PitWide = 2f, FallsWithinSec = 3f;
        private const string PitApart = "a barrel over a pit on one screen only";
        private GameObject? _pit;
        private Destructible? _barrel;
        private bool _inPit, _wasOver;
        private int _falls;
        private Vector2 _barrelHome, _fellAt;
        private static string NameOfPit(bool versus) => "pit-" + (versus ? "versus" : "co-op");
        private Vector2 OverPit => _barrelHome + FromPit * Vector2.right;

        private void LayPit(Vector2 home)
        {
            ClearPit();
            _barrelHome = home;
            _falls = 0;
            _inPit = _wasOver = false;
            _pit = new GameObject("CrateShotPit") { layer = LayerMask.NameToLayer("Pit") };
            _pit.transform.position = OverPit;
            var box = _pit.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = PitWide * Vector2.one;
            _barrel = ((GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Destructibles/ExplosiveBarrel.prefab"), home, Quaternion.identity,
                Level.levelContainer)).GetComponent<Destructible>();
        }

        private void ClearPit()
        {
            if (_pit != null) UnityEngine.Object.Destroy(_pit);
            if (_barrel != null) UnityEngine.Object.Destroy(_barrel.gameObject);
            _pit = null;
            _barrel = null;
        }

        private void PutBarrel(Vector2 at)
        {
            _barrel!.transform.position = new Vector3(at.x, at.y, _barrel.transform.position.z);
            _barrel.rigidbody2D.position = at;
            _barrel.rigidbody2D.velocity = Vector2.zero;
        }

        private void AtPit(string[] order, bool isNew)
        {
            if (order[1] == "pit-lay" && isNew) LayPit(Place(order[2]));
            if (order[1] == "pit-away")
            {
                if (isNew) ClearPit();
                Answer(order, "away");
                return;
            }
            if (_barrel == null) return;
            bool falls = _barrel.fsm?.currentStateName == "Fall";
            if (falls && !_inPit)
            {
                _falls++;
                _fellAt = _barrel.transform.position;
            }
            _inPit = falls;
            switch (order[1])
            {
                case "pit-lay":
                    if (_barrel.fsm?.currentStateName == "Idle" && _barrel.fall != null && _barrel.fall.enabled) Answer(order, "ready");
                    return;
                case "pit-over":
                    if (order[2] == "guest" && !Test.IsHostRole) Diagnostics.SyncRecorder.StepApart(PitApart);
                    if (falls || order[2] == "guest" == Test.IsHostRole) return;
                    PutBarrel(OverPit);
                    _wasOver |= Physics2D.OverlapPoint(_barrel.transform.position, ChaosCollisions.layerPit) != null;
                    return;
                case "pit-back":
                    if (!falls && !Test.IsHostRole) PutBarrel(_barrelHome);
                    Answer(order, "back");
                    return;
                case "pit-said":
                    if (isNew) Answer(order, $"{_falls} {_wasOver} {Text(_fellAt)}");
                    return;
            }
        }

        private IEnumerator PitStep(string name)
        {
            // Below the row of the shots, and left of the trees.
            Order("pit-lay", Text((Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(-2f, -4f)));
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            bool ready = HostSays("ready") && GuestSays() == "ready";
            yield return Wait(1f);
            Order("pit-over", "guest");
            yield return Wait(0.7f);
            Order("pit-said", "alone");
            yield return Within(ReadySec, () => GuestSays() != "");
            string alone = GuestSays();
            int early = _falls;
            Order("pit-back", "guest");
            yield return Within(ReadySec, () => GuestSays() == "back");
            yield return Wait(0.5f);
            Order("pit-over", "host");
            yield return Within(FallsWithinSec, () => _falls > 0);
            yield return Wait(1f);
            Order("pit-said", "both");
            yield return Within(ReadySec, () => GuestSays() != "");
            string[] told = GuestSays().Split(' ');
            string detail = $"on the guest alone over the pit: '{alone}' there and {early} falls on the host; then on the host: {_falls} falls at {Text(_fellAt)}, guest: '{GuestSays()}'";
            Vector2 fellAt = _fellAt;
            int here = _falls;
            Order("pit-away", "both");
            yield return Within(ReadySec, () => GuestSays() == "away");
            if (!ready || !alone.Contains(" True ")) Test.Fail(name, "nothing was tested, the barrel did not come or was never over the pit; " + detail);
            else if (alone.StartsWith("0 ", StringComparison.Ordinal) && early == 0 && here == 1 && told.Length == 3 && told[0] == "1" && Vector2.Distance(Place(told[2]), fellAt) < 0.5f)
                Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // -- A barrel that was pushed on one screen before the floor was ready ----------------------

        private const float PushedEarlyBy = 0.4f, GoesWithinSec = 3f; // seen: 0.36
        private static string NameOfEarly(bool versus) => "pushed-early-" + (versus ? "versus" : "co-op");

        private void AtEarly(string[] order, bool isNew)
        {
            switch (order[1])
            {
                case "early-lay":
                    if (isNew)
                    {
                        ClearPit();
                        _barrelHome = Place(order[2]);
                        if (!Test.IsHostRole)
                        {
                            Diagnostics.SyncRecorder.StepApart("the barrel lies a little aside on this screen only, as one that was pushed before its place was noted");
                            PropSync.BeforeItsHome = prop =>
                            {
                                if (prop is ExplosiveBarrel && Vector2.Distance(prop.transform.position, _barrelHome) < 0.1f) prop.transform.position += PushedEarlyBy * Vector3.right;
                            };
                        }
                        _barrel = ((GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Destructibles/ExplosiveBarrel.prefab"), _barrelHome, Quaternion.identity,
                            Level.levelContainer)).GetComponent<Destructible>();
                    }
                    if (_barrel != null && _barrel.fsm?.currentStateName == "Idle") Answer(order, "ready");
                    return;
                case "early-where":
                    PropSync.BeforeItsHome = null;
                    Answer(order, _barrel == null || _barrel.destroyed ? "broken" : Text((Vector2)_barrel.transform.position));
                    return;
                case "early-away":
                    ClearPit();
                    Answer(order, "away");
                    return;
            }
        }

        // Each barrel has its own place, in every lap too: a word about a second barrel at the place of one that broke on this floor counts as known (PropSync.Includes), and no room lays two there.
        // At the place of the last lap, or of the barrel of pit-*, the guest's stayed where it was (trial of 2026-12-31_18-04-17, 9 of 10).
        // The guest's lay a little aside as its place was noted. What the host says about the barrel must reach it: where it is pushed to, and that it breaks.
        private IEnumerator EarlyStep(string name)
        {
            Vector2 home = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(-4f + 0.7f * _early++, -5f), aside = home + 1.5f * Vector2.left;
            Order("early-lay", Text(home));
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            bool ready = HostSays("ready") && GuestSays() == "ready";
            yield return Wait(0.5f);
            Order("early-where", "before");
            yield return Within(ReadySec, () => GuestSays() != "");
            string before = GuestSays();
            if (_barrel != null) PutBarrel(aside);
            yield return Wait(GoesWithinSec);
            Order("early-where", "pushed");
            yield return Within(ReadySec, () => GuestSays() != "");
            string pushed = GuestSays();
            _barrel?.Break();
            yield return Wait(1f);
            Order("early-where", "after");
            yield return Within(ReadySec, () => GuestSays() != "");
            string after = GuestSays(), detail = $"laid at {Text(home)}, the guest's then at '{before}'; the host's pushed to {Text(aside)}, the guest's at '{pushed}'; broken on the host, the guest's '{after}'";
            Order("early-away", "both");
            yield return Within(ReadySec, () => GuestSays() == "away");
            if (ready && pushed.Contains(",") && Vector2.Distance(Place(pushed), aside) < 0.2f && after == "broken") Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // -- Host --------------------------------------------------------------------------------

        private static string NameOfStep(int kind, bool versus) => Names[kind] + (versus ? "-versus" : "-co-op");
        private static readonly string[] Alone = { "beside-its-copy-co-op", "beside-its-copy-versus", "silent", "burn", "burn-broken", "heavy-critical", "heavy-plain", "heavy-by-the-guest", "heavy-by-both", "word-first", "arc-burst", "arc-burst-high", "arc-burst-behind", "arc-burst-barrel", "blow-of-a-copy", "blow-of-the-host", "blow-of-its-own", "blow-breaks", "blow-and-silent", "blow-and-another", "blow-and-touch", "touch-and-blow", "heavy-and-touch", "heavy-outlasted", "heavy-outlasted-plain", "leaves-of-a-copy", "leaves-of-the-host", "leaves-of-its-own" };
        public override Func<IEnumerable<string>> StepNames => () => new[] { false, true }.SelectMany(versus => Enumerable.Range(0, Ids.Length).Where(kind => versus || !AtTheOther(kind)).Select(kind => NameOfStep(kind, versus)).Concat(Breakers.Select(by => NameOfTwins(by, versus)))).Concat(new[] { NameOfSilent(false), NameOfSilent(true) }).Concat(Silents.SelectMany(what => new[] { NameOfSilent(false, what), NameOfSilent(true, what) })).Concat(new[] { NameOfSentry(false), NameOfSentry(true), NameOfFalcon(false), NameOfFalcon(true) }).Concat(Alone).Concat(new[] { Sisters(false), Sisters(true), NameOfPit(false), NameOfPit(true), NameOfEarly(false), NameOfEarly(true) });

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
                // Not every step places them, and by its name any can be the first: from the entrance the guest's wizard is too far away for the host to believe its
                // word that it broke something (PropSync.ReportRange; crate-shot 2026-12-30_00-15-22).
                Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
                PlaceEverywhere(Wizard(0), middle + 2f * Vector2.left);
                PlaceEverywhere(Wizard(Guest), middle + 6f * Vector2.left);
                yield return Within(ReadySec, () => IsNear(Wizard(0), middle) && IsNear(Wizard(Guest), middle));
                for (int kind = 0; kind < Ids.Length; kind++)
                    if (versus || !AtTheOther(kind)) yield return Only(NameOfStep(kind, versus), () => Step(kind, versus)); // in co-op it hurts no wizard
                bool with = versus;
                yield return Only(NameOfSilent(with), () => HostSilent(with));
                foreach (int what in Silents)
                {
                    int which = what;
                    yield return Only(NameOfSilent(with, which), () => HostSilent(with, which));
                }
                yield return Only(NameOfSentry(with), () => SentrySilent(with));
                yield return Only(NameOfFalcon(with), () => FalconSilent(with));
                string beside = "beside-its-copy" + (versus ? "-versus" : "-co-op");
                yield return Only(beside, () => FromBeside(beside));
                yield return Only(Sisters(versus), () => SistersStep(with));
                foreach (string by in Breakers) yield return Only(NameOfTwins(by, versus), () => TwinsStep(by, versus));
                yield return Only(NameOfPit(versus), () => PitStep(NameOfPit(with)));
                yield return Only(NameOfEarly(versus), () => EarlyStep(NameOfEarly(with)));
                if (versus) continue;
                yield return Only("silent", Silent);
                yield return Only("burn", Burn);
                yield return Only("burn-broken", BurnBroken);
                yield return Only("heavy-critical", () => Heavy("critical", true, 0));
                yield return Only("heavy-plain", () => Heavy("plain", false, 0));
                yield return Only("heavy-by-the-guest", () => Heavy("by-the-guest", true, Guest));
                yield return Only("heavy-by-both", () => Heavy("by-both", true, Guest, false, true));
                yield return Only("word-first", WordFirst);
                yield return Only("arc-burst", () => ArcBurst("arc-burst", "beside"));
                yield return Only("arc-burst-behind", () => ArcBurst("arc-burst-behind", ArcBehind));
                yield return Only("arc-burst-high", () => ArcBurst("arc-burst-high", High));
                yield return Only("arc-burst-barrel", ArcAtABarrel);
                yield return Only("heavy-outlasted", () => Heavy("outlasted", true, 0, true));
                yield return Only("heavy-outlasted-plain", () => Heavy("outlasted-plain", false, 0, true));
                yield return Only("blow-of-a-copy", () => Blow("of-a-copy", 0, false, true, 0));
                yield return Only("blow-of-the-host", () => Blow("of-the-host", 0, true, false, 1));
                yield return Only("blow-of-its-own", () => Blow("of-its-own", Guest, true, true, 1));
                yield return Only("blow-breaks", BlowBreaks);
                yield return Only("blow-and-silent", () => TwoBlows("and-silent", false));
                yield return Only("blow-and-another", () => TwoBlows("and-another", true));
                yield return Only("blow-and-touch", () => BlowAndTouch("blow-and-touch", false));
                yield return Only("touch-and-blow", () => BlowAndTouch("touch-and-blow", true));
                yield return Only("heavy-and-touch", () => Heavy("and-touch", true, 0, touched: true));
                yield return Only("leaves-of-a-copy", () => Leaves("of-a-copy", 0, false, true, 0));
                yield return Only("leaves-of-the-host", () => Leaves("of-the-host", 0, true, false, 1));
                yield return Only("leaves-of-its-own", () => Leaves("of-its-own", Guest, true, true, 1));
            }
            GameController.TogglePvpMode(false);
        }

        private static bool IsNear(Player? wizard, Vector2 at) => wizard != null && Vector2.Distance(wizard.transform.position, at) < 8f;

        // The last kind stands less than Beyond before the wall: none that has to go through.
        // The steps of versus stand between those of co-op. Further on in the row the wall came less than Beyond after the prop, and a shot that went on to the
        // wall counted as stopped (goes-on-versus, 2026-12-28_19-28-00: prop at 4.70, wall at 6.42).
        private static float PlaceOf(int step) => Away + Beside * (step % Rows) + (step >= Rows ? Beside / 2f : 0f);

        private static string Sisters(bool versus) => "sisters" + (versus ? "-versus" : "-co-op");

        private IEnumerator SistersStep(bool versus)
        {
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            // The dash lets its shards go at its end, and they fly back over the way it took, further and further apart. So the knight stands on that way, close behind its end
            // (while it stood ahead no shard ever came to it, 2026-12-29_23-36-25). Whether a second one comes before the knight is knocked away is up to the game: a round without one
            // says nothing, and the next one puts the knight a little elsewhere.
            float end = 0f;
            string detail = "";
            for (int round = 0; round < DashRounds; round++)
            {
                PlaceEverywhere(Wizard(0), middle + DashFrom * Vector2.right);
                PlaceEverywhere(Wizard(Guest), middle + new Vector2(5f, -3f));
                Vector2 stand = middle + new Vector2(DashFrom + DashLong - Behind[round % Behind.Length], 0f);
                var knight = Enemy.Spawn("Knight", stand, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
                KeepStill(knight, true);
                knight.transform.position = new Vector3(stand.x, stand.y, knight.transform.position.z); // it had begun to run
                yield return Wait(1f); // it can be hit then
                Order("wing-arm", "0");
                yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
                Order("wing", "0");
                yield return Within(CastSec, () => _shards.Count > 0);
                end = Wizard(0).transform.position.x - middle.x;
                yield return Wait(1f);
                Order("wing-said", "0");
                yield return Within(ReadySec, () => GuestSays().StartsWith("shards", StringComparison.Ordinal));
                string[] told = GuestSays().Split(' ');
                KeepStill(knight, false);
                if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999 });
                yield return Wait(1.5f);
                bool answered = told.Length == 7;
                float stood = answered ? float.Parse(told[3], CultureInfo.InvariantCulture) : 0f;
                int could = answered ? int.Parse(told[5]) + int.Parse(told[6].Substring(told[6].LastIndexOf('-') + 1)) : 0; // one that waited came to the knight too
                detail = $"round {round + 1}, the dash ended at {end:F2}, the knight stood at {stand.x - middle.x:F2}; the host's flew through {_through.Count} times; guest: {GuestSays()}";
                if (_through.Count == 0 || could == 0) continue;
                if (_through.Count > 0 && could > 0 && stood < StandsSec) Test.Pass(Sisters(versus), detail);
                else Test.Fail(Sisters(versus), "a shard stood in the air at the knight; " + detail);
                yield break;
            }
            Test.Fail(Sisters(versus), $"proves nothing: in {DashRounds} rounds no second shard came to the knight; {detail}");
        }

        private const string Wings = "FrostWingDash";
        private const int DashSlot = 1, DashRounds = 10;
        private const float DashFrom = -6.5f, DashLong = 5.06f;
        private static readonly float[] Behind = { 0.6f, 0.9f, 0.4f, 1.2f, 0.75f };
        private const float StandsSec = 0.09f; // FriendTouch.WaitSec is 0.12; a word that is on its way takes less
        private string _button = Skill;
        private readonly Dictionary<FrostWingProjectile, Vector2> _shards = new Dictionary<FrostWingProjectile, Vector2>(); // of this dash, and where each was in the frame before
        private readonly Dictionary<FrostWingProjectile, float> _standsFor = new Dictionary<FrostWingProjectile, float>();
        private readonly HashSet<int> _through = new HashSet<int>(); // shards that came to somebody whom their attack may not touch now
        private float _stoodMost;

        // Every screen.
        private static void MayTouch(Attack __instance, bool __result)
        {
            if (__result || _running == null || __instance.atkInfo == null || !(__instance.GetComponentInParent<Projectile>() is FrostWingProjectile shard)) return;
            // Not by _shards: one that touches in the first step after it was let go has not been looked at yet.
            if (ReferenceEquals(shard.parentEntity, Wizard(0)) && !FrostWings.HangsOn(shard)) _running._through.Add(shard.GetInstanceID());
        }

        // Every screen, in every frame. A shard that has let go of its wizard flies until it ends.
        private void WatchShards()
        {
            foreach (var shard in SceneThings.All<FrostWingProjectile>())
            {
                if (!ReferenceEquals(shard.parentEntity, Wizard(0)) || FrostWings.HangsOn(shard) || shard.flagForReset) continue;
                Vector2 at = shard.transform.position;
                bool stands = _shards.TryGetValue(shard, out var before) && at == before;
                _shards[shard] = at;
                _standsFor.TryGetValue(shard, out float sec);
                _standsFor[shard] = sec = stands ? sec + Time.deltaTime : 0f;
                _stoodMost = Mathf.Max(_stoodMost, sec);
            }
        }

        private void Dash(string[] order, bool isNew)
        {
            var wizard = Wizard(0);
            if (order[1] == "wing-arm")
            {
                if (isNew)
                {
                    _cast = _fired = false;
                    _shot = null;
                    if (Test.IsHostRole) Equip(DashSlot, Wings);
                }
                if (!IsFree(wizard) || !IsFree(Wizard(Guest)) || PlayerConfigSync.ArcanaOf(wizard.assignedSkills[DashSlot]).Id != Wings) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (order[1] == "wing-said")
            {
                if (isNew) Answer(order, $"shards {_shards.Count} stood {_stoodMost.ToString("F3", CultureInfo.InvariantCulture)} spared {FriendShots.Spared + _through.Count} waited-in-vain-{FriendShots.WentOn}");
                return;
            }
            if (isNew)
            {
                _shards.Clear();
                _standsFor.Clear();
                _through.Clear();
                _stoodMost = 0f;
                FriendShots.Spared = FriendShots.WentOn = 0;
                _button = "Skill" + DashSlot;
                _cast = Test.IsHostRole;
            }
            WatchShards();
            if (wizard.fsm.currentState is Player.FrostWingDash || _shards.Count > 0) _cast = false;
        }

        private IEnumerator Step(int kind, bool versus)
        {
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position, at = middle + new Vector2(PlaceOf(_done), 0f);
            // A bubble bounces off the wall and pops by its age, about ten units on: it needs the length of the room.
            if (kind == BubbleAlone || kind == Evaded || kind == WizardAlone || IsAtHelper(kind)) at = middle + 0.5f * Vector2.right;
            if (kind == Landed) at = middle + 2.5f * Vector2.right;
            // Far from the wall: one that flies on to it must not count as ended here.
            if (kind >= ByTheGuest) at = middle + new Vector2(Away + Beside * (kind - ByTheGuest) + (versus ? Beside / 2f : 0f), 0f);
            int caster = CasterOf(kind);
            PlaceEverywhere(Wizard(caster), middle + (kind == BubbleAlone ? 5.5f : 2f) * Vector2.left);
            PlaceEverywhere(Wizard(Guest - caster), AtTheOther(kind) ? at : middle + 6f * Vector2.left + (kind == BubbleAlone ? 3f : 0f) * Vector2.down);
            Enemy? knight = null;
            if (IsAtEnemy(kind))
            {
                knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                if (kind == LanceAtEnemy || kind == LanceAlone) knight.health.ignoreGrab = true;
                yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
                // It would walk up to the wizard and stand in the hand that throws (crate-shot 2026-12-28_19-09-56).
                if (IsAlone(kind)) KeepStill(knight, true);
                yield return Wait(1f); // it can be hit then
            }
            string[] what = { kind.ToString(), Text(at) };
            Order("arm", what);
            yield return Within(ReadySec, () => HostSays("ready") && Ready(kind) && GuestSays() == "ready");
            var problems = new List<string>();
            if (GuestSays() != "ready") problems.Add("the guest is not ready");
            BasicMinion? helper = null;
            if (IsAtHelper(kind))
            {
                helper = Summon(at);
                if (helper == null) problems.Add("no minion came");
                yield return Within(5f, () => helper == null || EnemyStateSync.HasId(helper) && helper.fsm != null && helper.fsm.currentState != null && helper.hurtBoxCollider.name == "AllyHurtBox");
                if (helper != null)
                {
                    helper.enabled = false; // it would go for somebody
                    helper.transform.position = at;
                    if (helper.rigidbody2D != null) helper.rigidbody2D.velocity = Vector2.zero;
                }
                yield return Wait(2f); // the guest makes one that it lacks after a second (MinionPairs.CreateSec)
            }
            Order("go", what);
            yield return Within(kind == BubbleAlone ? 2f * CastSec : CastSec, () => _fired && _shot == null); // a bubble lives for five seconds
            if (kind == AtTree && IsStanding) _prop!.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999, elementType = ElementType.Water, subElementType = ElementType.Water,
                showDamageEffect = true, attackerPosition = at + Vector2.left });
            yield return Within(CastSec, () => GuestSays() != "" && GuestSays() != None);

            string[] told = GuestSays().Split(';'); // '|' parts the answers themselves
            string says = told[0], here = Said().Split(';')[0];
            if (kind == AtTree)
            {
                string there = told.Length > 1 ? told[1] : None;
                if (_splashes == 1 && there == "1") Test.Pass("splash" + (versus ? "-versus" : "-co-op"), "one on both screens");
                else Test.Fail("splash" + (versus ? "-versus" : "-co-op"), $"{_splashes} on the host, {there} on the guest");
                string sparks = told.Length > 3 ? told[3] : None;
                if (_wallSparks == 1 && sparks == "1") Test.Pass("wall-spark" + (versus ? "-versus" : "-co-op"), "one on both screens");
                else Test.Fail("wall-spark" + (versus ? "-versus" : "-co-op"), $"{_wallSparks} on the host, {sparks} on the guest");
            }
            if (IsStanding) problems.Add("the host's prop still stands");
            if (here == None) problems.Add("nothing flew on the host");
            else if (here.StartsWith("early", StringComparison.Ordinal)) problems.Add("the host's shot was not held");
            if (says == "" || says == None) problems.Add("nothing flew on the guest, or it never ended");
            else if (says.StartsWith("early", StringComparison.Ordinal)) problems.Add("the guest's shot was not held");
            if (problems.Count == 0)
            {
                // The knight walks: it is where the host's shot ended, on this side of the wall.
                if ((IsAtEnemy(kind) || kind == AtHelper) && !IsAlone(kind) && PastBy(here, at) <= Near) at = Place(here);
                float host = PastBy(here, at), guest = PastBy(says, at);
                bool passes = kind == GoesOn || kind == Evaded || IsAlone(kind);
                if (!passes && (host > Near || host < -Before)) problems.Add("the host's did not end there");
                if (!passes && guest > Near) problems.Add("the guest's flew on");
                if (!passes && guest < -Before) problems.Add("the guest's ended too soon");
                if (passes && host < Beyond) problems.Add("the host's did not go through");
                if (passes && guest < Beyond) problems.Add(kind == WizardAlone && EndedThere(says, at) ? "the guest's ended at its own wizard while the host's flew on" : "the guest's ended too soon");
                // Two units behind the knight was not enough: in co-op it passed with an end four units before the host's (2026-12-28_23-06-27).
                if ((IsAlone(kind) || kind == Evaded) && Vector2.Distance(Place(here), Place(says)) > Near) problems.Add("the guest's did not end where the host's did");
            }
            if (kind == Landed && problems.Count == 0)
            {
                // Its middle is where the host's wizard was put down, so the guest's has to have met the ball before that.
                if (PastBy(here, at) < -0.6f) problems.Add("the host's met it at the edge, so nothing is tested");
                if (Vector2.Distance(Place(here), Place(says)) > SameBlast) problems.Add("the blasts are not at one place");
            }
            if ((IsAlone(kind) || kind == Evaded || kind == Landed) && !(told.Length > 2 && told[2] != "0") && !EndedThere(says, at)) problems.Add("the guest's met nobody, so nothing is tested");
            string name = NameOfStep(kind, versus), detail = $"prop at {Text(at)}, host's ended at {here}, guest's at {says}";
            if (Shots[kind] == typeof(BallLightning))
            {
                string stayed = told.Length > 4 ? told[4] : None;
                float there = stayed == None ? -1f : float.Parse(stayed, CultureInfo.InvariantCulture);
                // The caster's own ball meets the icicle by itself, and the game lets it stay.
                if ((CasterOf(kind) == 0 ? _stayed : there) < LeastStay) problems.Add("the caster's ball did not stay, so nothing is tested");
                else if (Mathf.Abs(_stayed - there) > StaysAlike) problems.Add("the ball did not stay as long on both screens");
                detail += $", stayed {_stayed:F2} s on the host, {stayed} s on the guest";
            }
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            if (helper != null)
            {
                helper.enabled = true;
                WizardHelpers.End(helper);
            }
            if (kind != Evaded && kind != Landed && kind != WizardAlone && !IsAtHelper(kind)) _done++;
            if (knight != null && IsAlone(kind)) KeepStill(knight, false);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private const string SilentMark = "silent";
        private const int NapMs = 800;
        private const float FlownFirst = 2f; // the guest hears of the cast two frames later: one that slept as its ball left told nobody of it (2026-12-31_17-44-33)
        private bool _hostSilent, _napped;
        private int _quietMost; // guest: how long the host was silent while the copy flew
        private const int Spear = 100; // no step of the row has it
        private static readonly int Ball = Array.IndexOf(Names, "ball");
        private static readonly int[] Silents = { LanceAtEnemy, Ball, Spear };
        private static string IdOf(int kind) => kind == Spear ? "UseShockSpear" : Ids[kind];
        private static Type ShotOf(int kind) => kind == Spear ? typeof(ShockSpear) : Shots[kind];
        private static string NameOfSilent(bool versus, int kind = AtEnemy) => (kind == AtEnemy ? "host" : kind == Spear ? "spear" : Names[kind]) + "-silent" + (versus ? "-versus" : "-co-op");
        private static int TakenBack => ReboundSync.LogsOf(typeof(ShockSpear)).Sum(one => one.Value.WentBack);
        private static int SpearTouches => ReboundSync.LogsOf(typeof(ShockSpear)).Sum(one => one.Value.Touches);
        private int _takenBefore, _touchesBefore;

        // The host's game stands still with its fireball in the air. The guest's goes on, and nothing tells it whether the host's touched the knight.
        private IEnumerator HostSilent(bool versus, int kind = AtEnemy) =>
            Attempt.Until(3, attempt => HostSilentOnce(attempt, versus, kind), () => { }, why => Test.Note(NameOfSilent(versus, kind) + "-again", why), why => Test.Fail(NameOfSilent(versus, kind), why));

        // After its sleep the host's game makes up for a third of a second at once, and a spear that homes flew past the knight in that (2026-12-31_18-33-31): such a try does not count.
        private void NotMet(Attempt attempt, string name, string why)
        {
            if (!attempt.Again(why)) Test.Fail(name, why);
        }

        private IEnumerator HostSilentOnce(Attempt attempt, bool versus, int kind)
        {
            string name = NameOfSilent(versus, kind);
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position, at = middle + 3.5f * Vector2.right; // so far that the copy still flies as the host has fallen silent
            PlaceEverywhere(Wizard(0), middle + 6f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), middle + new Vector2(-6f, -3f));
            var knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
            KeepStill(knight, true);
            knight.health.ignoreGrab = kind == LanceAtEnemy;
            yield return Wait(1f); // it can be hit then
            // The first blow of a ball threw it 9 units, into the icicles of the room, and the guest's ball met one of those (2026-12-31_18-33-31).
            if (kind != AtEnemy) knight.rigidbody2D.constraints = RigidbodyConstraints2D.FreezeAll;
            string[] what = { kind.ToString(), Text(at), SilentMark };
            Order("arm", what);
            yield return Within(ReadySec, () => HostSays("ready") && Ready(kind) && GuestSays() == "ready");
            bool ready = GuestSays() == "ready";
            at = knight.transform.position; // it slid on by 0.75 units before it stood
            Order("go", what);
            yield return Within(CastSec, () => _fired && _shot == null);
            yield return Within(CastSec, () => GuestSays() != "" && GuestSays() != None);
            string[] told = GuestSays().Split(';');
            string says = told[0], here = Said().Split(';')[0];
            string quiet = told.Length > 6 ? told[6] : None, waited = told.Length > 2 ? told[2] : "0";
            string detail = $"knight at {Text(at)}, host's ended at {here}, guest's at {says}, ended without a word: {(told.Length > 5 ? told[5] : None)}, the host silent for {quiet} ms";
            bool metInSilence = quiet != None && int.Parse(quiet, CultureInfo.InvariantCulture) >= FriendTouch.SilentMs && (kind == Ball || kind == Spear || waited != "0");
            if (kind == Spear)
            {
                int touches = SpearTouches - _touchesBefore;
                string guest = told.Length > 7 ? told[7] : None; // touches, and those taken back
                detail = $"the host's touched {touches}, the guest's (touches, taken back): {guest}, the host silent for {quiet} ms";
                if (!ready || !_napped || touches == 0 || guest == None || guest.StartsWith("0 ", StringComparison.Ordinal)) NotMet(attempt, name, "nothing was tested, one of them did not touch the knight; " + detail);
                else if (!metInSilence) NotMet(attempt, name, "nothing was tested, the host was not silent while the guest's flew; " + detail);
                else if (!guest.EndsWith(" 0", StringComparison.Ordinal)) Test.Fail(name, "the guest took its touch back; " + detail);
                else Test.Pass(name, detail);
            }
            else if (kind == Ball)
            {
                // It stays at whom it caught and strikes from there. One that flew on from the knight has not stayed.
                float there = told.Length > 4 ? float.Parse(told[4], CultureInfo.InvariantCulture) : -1f;
                detail += $", stayed {_stayed:F2} s on the host, {there:F2} s on the guest";
                if (!ready || !_napped || here == None || _stayed < LeastStay) NotMet(attempt, name, "nothing was tested, the host's did not catch the knight after it had stood still; " + detail);
                else if (!metInSilence) NotMet(attempt, name, "nothing was tested, the host was not silent while the guest's flew; " + detail);
                else if (says == "" || says == None) Test.Fail(name, "nothing flew on the guest, or it never ended; " + detail);
                else if (Mathf.Abs(_stayed - there) > StaysAlike) Test.Fail(name, "the guest's did not catch the knight as the host's did; " + detail);
                else if (Vector2.Distance(Place(says), Place(here)) > Near) Test.Fail(name, "the guest's did not stay where the host's did; " + detail);
                else Test.Pass(name, detail);
            }
            // A lance is long: its middle is up to 2.5 units before whom it meets, as in lance-*.
            else if (!ready || !_napped || here == None || PastBy(here, at) > Near || PastBy(here, at) < (kind == LanceAtEnemy ? -Before : -Near)) NotMet(attempt, name, "nothing was tested, the host's did not end at the knight after it had stood still; " + detail);
            else if (says == "" || says == None) Test.Fail(name, "nothing flew on the guest, or it never ended; " + detail);
            else if (!metInSilence) NotMet(attempt, name, "nothing was tested, the guest's did not meet the knight while the host was silent; " + detail);
            else if (Vector2.Distance(Place(says), Place(here)) > Near) Test.Fail(name, "the guest's did not end at the knight; " + detail);
            else Test.Pass(name, detail);
            KeepStill(knight, false);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private const string SentryId = "UseAirSentry";
        private const int SentryNapMs = 1500;
        private AirSentry? _sentry;
        private int _holds;
        private static string NameOfSentry(bool versus) => "sentry-silent" + (versus ? "-versus" : "-co-op");

        private IEnumerator SentrySilent(bool versus)
        {
            string name = NameOfSentry(versus);
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position, at = middle + 1f * Vector2.right;
            PlaceEverywhere(Wizard(0), middle + 3f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), middle + new Vector2(-6f, -9f)); // in versus the sentry would throw at it too
            var knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
            KeepStill(knight, true);
            yield return Wait(1f);
            Order("sentry-arm", "0");
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            Order("sentry-go", "0");
            yield return Within(2f * CastSec, () => _fired && _sentry == null);
            yield return Within(CastSec, () => GuestSays().StartsWith("left", StringComparison.Ordinal));
            string here = Thrown(), says = GuestSays(), detail = $"on the host: {here}, on the guest: {says}";
            if (!_napped || SentryShots.LeftAtEnd < 0) Test.Fail(name, "nothing was tested, the host's sentry threw nothing before it stood still, or never ended; " + detail);
            else if (SentryShots.From.Count < 2) Test.Fail(name, "nothing was tested, the host's sentry threw no arrow after it had stood still; " + detail);
            else if (!says.StartsWith($"left {SentryShots.LeftAtEnd} unsaid 0 ", StringComparison.Ordinal)) Test.Fail(name, "the guest's did not throw as the host's did; " + detail);
            else
            {
                var there = says.Substring(says.LastIndexOf(' ') + 1).Split('/');
                float most = there.Length != SentryShots.From.Count || there[0] == None ? -1f : SentryShots.From.Select((from, i) => Vector2.Distance(from, Place(there[i]))).Max();
                if (most < 0f) Test.Fail(name, "the guest's did not throw as many at somebody; " + detail);
                // As many were left on both in the counter-proof too, none, and the guest's had left 9 units further on (2026-12-31_17-44-33).
                else if (most > SameThrow) Test.Fail(name, $"an arrow of the guest's left {most:F1} units from the host's; " + detail);
                else Test.Pass(name, detail);
            }
            KeepStill(knight, false);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private const float SameThrow = 1.5f; // as the comparison of the screens has it for an attack
        private static string Thrown() => $"left {SentryShots.LeftAtEnd} unsaid {SentryShots.EndsUnsaid} from {(SentryShots.From.Count == 0 ? None : string.Join("/", SentryShots.From.Select(Text).ToArray()))}";

        // Every screen, in every frame.
        private void AtSentry(string[] order, bool isNew)
        {
            if (order[1] == "sentry-arm")
            {
                if (isNew)
                {
                    _cast = _fired = _napped = _hostSilent = false;
                    _shot = null;
                    _sentry = null;
                    SentryShots.LeftAtEnd = -1;
                    SentryShots.EndsUnsaid = 0;
                    SentryShots.From.Clear();
                    _button = Skill;
                    if (Test.IsHostRole) Equip(ArcanaSlot, SentryId);
                }
                if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest)) || PlayerConfigSync.ArcanaOf(Wizard(0).assignedSkills[ArcanaSlot]).Id != SentryId) return;
                Wizard(0).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            _cast = Test.IsHostRole && !_fired;
            if (!_fired)
            {
                _sentry = SceneThings.All<AirSentry>().FirstOrDefault(s => s.enabled && ReferenceEquals(s.parentEntity, Wizard(0)));
                if (_sentry == null) return;
                _fired = true;
                _holds = SentryShots.HeldBy(_sentry);
            }
            if (_sentry == null)
            {
                Answer(order, Thrown());
                return;
            }
            if (!Test.IsHostRole || _napped || SentryShots.HeldBy(_sentry) >= _holds) return;
            _napped = true;
            LaneLink.Nap(SentryNapMs);
        }

        private const string FalconId = "UseWindFalcon";
        private WindFalcon? _falcon;
        private static string NameOfFalcon(bool versus) => "falcon-silent" + (versus ? "-versus" : "-co-op");

        private IEnumerator FalconSilent(bool versus) =>
            Attempt.Until(3, attempt => FalconSilentOnce(attempt, versus), () => { }, why => Test.Note(NameOfFalcon(versus) + "-again", why), why => Test.Fail(NameOfFalcon(versus), why));

        private IEnumerator FalconSilentOnce(Attempt attempt, bool versus)
        {
            string name = NameOfFalcon(versus);
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position, at = middle + 1f * Vector2.right;
            PlaceEverywhere(Wizard(0), middle + 3f * Vector2.left);
            PlaceEverywhere(Wizard(Guest), middle + new Vector2(-6f, -9f)); // in versus the falcon would go for it too
            var knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(knight);
            yield return Within(5f, () => EnemyStateSync.HasId(knight) && knight.fsm != null && knight.fsm.currentState != null);
            KeepStill(knight, true);
            yield return Wait(1f);
            knight.rigidbody2D.constraints = RigidbodyConstraints2D.FreezeAll;
            Order("falcon-arm", "0");
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            Order("falcon-go", "0");
            yield return Within(2f * CastSec, () => _fired && _falcon == null);
            yield return Within(CastSec, () => GuestSays().StartsWith("alone", StringComparison.Ordinal));
            string says = GuestSays(), detail = $"on the host: {Turns()}, on the guest: {says}";
            var told = says.Split(' '); // alone <n> silent <ms> at <nth>=<place>/...
            if (!_napped || FalconTurns.Turned.Count < 2) NotMet(attempt, name, "nothing was tested, the host's falcon turned less than twice, or did not stand still; " + detail);
            else if (told.Length != 6) Test.Fail(name, "nothing flew on the guest, or it never ended; " + detail);
            else if (int.Parse(told[3], CultureInfo.InvariantCulture) < FriendTouch.SilentMs) NotMet(attempt, name, "nothing was tested, the guest's had no turn to make while the host was silent; " + detail);
            else if (told[1] != "0") Test.Fail(name, "the guest's turned without the host's word; " + detail);
            else
            {
                float most = 0f;
                int both = 0;
                foreach (string turn in told[5].Split('/'))
                {
                    int cut = turn.IndexOf('=');
                    if (cut < 0 || !FalconTurns.Turned.TryGetValue(int.Parse(turn.Substring(0, cut), CultureInfo.InvariantCulture), out var here)) continue;
                    both++;
                    most = Mathf.Max(most, Vector2.Distance(here, Place(turn.Substring(cut + 1))));
                }
                if (both == 0) Test.Fail(name, "no turn was made on both screens; " + detail);
                else if (most > SameThrow) Test.Fail(name, $"the guest's turned {most:F1} units from the host's; " + detail);
                else Test.Pass(name, detail);
            }
            if (knight != null) knight.rigidbody2D.constraints = RigidbodyConstraints2D.FreezeRotation;
            KeepStill(knight!, false);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999 });
            yield return Wait(1.5f);
        }

        private static string Turns() => $"alone {FalconTurns.TurnedAlone} silent {FalconTurns.WaitedInSilenceMs} at " +
            (FalconTurns.Turned.Count == 0 ? None : string.Join("/", FalconTurns.Turned.OrderBy(turn => turn.Key).Select(turn => turn.Key + "=" + Text(turn.Value)).ToArray()));

        // Every screen, in every frame.
        private void AtFalcon(string[] order, bool isNew)
        {
            if (order[1] == "falcon-arm")
            {
                if (isNew)
                {
                    _cast = _fired = _napped = _hostSilent = false;
                    _shot = null;
                    _falcon = null;
                    FalconTurns.Turned.Clear();
                    FalconTurns.TurnedAlone = FalconTurns.WaitedInSilenceMs = 0;
                    _button = Skill;
                    if (Test.IsHostRole) Equip(ArcanaSlot, FalconId);
                }
                if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest)) || PlayerConfigSync.ArcanaOf(Wizard(0).assignedSkills[ArcanaSlot]).Id != FalconId) return;
                Wizard(0).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            _cast = Test.IsHostRole && !_fired;
            if (!_fired)
            {
                _falcon = SceneThings.All<WindFalcon>().FirstOrDefault(f => f.enabled && ReferenceEquals(f.parentEntity, Wizard(0)));
                if (_falcon == null) return;
                _fired = true;
            }
            if (_falcon == null || !_falcon.gameObject.activeInHierarchy)
            {
                _falcon = null;
                Answer(order, Turns());
                return;
            }
            // It has met the knight and is on its way to its first turn: here it stands still, the guest's comes to that turn.
            if (!Test.IsHostRole || _napped || FalconTurns.DivesOf(_falcon) < 1) return;
            _napped = true;
            LaneLink.Nap(SentryNapMs);
        }

        // The guest puts the copy of the host's wizard aside, and lets it make a shot while the mod walks that off.
        private IEnumerator FromBeside(string name)
        {
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(0), middle);
            PlaceEverywhere(Wizard(Guest), middle + 6f * Vector2.left);
            yield return Wait(1f);
            Order("aside", GoesOn.ToString(), Text(Wizard(0).transform.position));
            yield return Within(ReadySec, () => GuestSays() != "" && GuestSays() != None);
            string[] told = GuestSays().Split(';'); // how far off the copy was, how far from the host's hand the shot began, how many the mod moved, and how far off the two far ones began
            bool said = told.Length == 5;
            float off = said ? float.Parse(told[0], CultureInfo.InvariantCulture) : 0f, apart = said ? float.Parse(told[1], CultureInfo.InvariantCulture) : 99f;
            float far = said ? float.Parse(told[3], CultureInfo.InvariantCulture) : 99f, ripple = said ? float.Parse(told[4], CultureInfo.InvariantCulture) : 99f;
            string detail = $"the copy was {off:F2} units off, the shot began {apart:F2} from the host's place, the far end of a Vacuum Shot {far:F2}, the outer circle of an Aero Ripple {ripple:F2}, moved: {(said ? told[2] : "-")}";
            if (said && off > 0.5f && apart < 0.3f && far < 0.3f && ripple < 0.3f) Test.Pass(name, detail);
            else Test.Fail(name, (!said ? "the guest says nothing: " + GuestSays() : off <= 0.5f ? "the copy was not aside, so nothing is tested; " : "") + detail);
            yield return Wait(1f);
        }

        // Guest: a frame after the news that finds the copy aside.
        private void MakeAside(string[] order, bool isNew)
        {
            const float Aside = 0.9f;
            if (Test.IsHostRole) return;
            var wizard = Wizard(0);
            Vector2 stands = Place(order[3]);
            if (isNew)
            {
                Diagnostics.SyncRecorder.StepApart("the copy is put aside and makes a shot of its own");
                _aside = true;
            }
            // As if it had gone there by itself: put there in any other way it was back within a frame, and the step never began (2026-12-29_22-23-18).
            if (_aside && WizardCopies.StillOff(0) == Vector2.zero) WizardCopies.GoesTo(wizard, stands + Aside * Vector2.up);
            if (!_aside || WizardCopies.StillOff(0).magnitude <= 0.5f) return;
            _aside = false;
            ShotStarts.Moved = 0;
            Vector2 at = wizard.transform.position;
            float apart = BeginsOff(wizard, "ShootFireball", Fireball.Prefab, at, stands, Vector2.right);
            float far = BeginsOff(wizard, "ShootVacuumShot", VacuumShot.Prefab, at, stands, 4f * Vector2.right);
            float ripple = BeginsOff(wizard, "UseAeroRipple", AeroRipple.Prefab, at, stands, 4f * Vector2.right);
            Answer(order, $"{Number(Vector2.Distance(at, stands))};{Number(apart)};{ShotStarts.Moved};{Number(far)};{Number(ripple)}");
        }

        private static float BeginsOff(Player wizard, string arcana, GameObject prefab, Vector2 at, Vector2 stands, Vector2 ahead)
        {
            var shot = (Projectile)AccessTools.Method(typeof(Player.ProjectileAttackState), "CreateProjectile").Invoke(wizard.skillsDict[arcana],
                new object?[] { prefab, (Vector3?)(at + ahead), null, null, true });
            float apart = Vector2.Distance(shot.transform.position, stands + ahead);
            shot.flagForReset = true; // it has no way to fly
            return apart;
        }

        private static string Number(float number) => number.ToString("F2", CultureInfo.InvariantCulture);

        private static void KeepStill(Enemy knight, bool begins)
        {
            EnemyKept.Still(knight, begins);
        }

        private IEnumerator Silent()
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(PlaceOf(_done++), 0f);
            Order("arm", AtTree.ToString(), Text(at));
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            if (IsStanding) _prop!.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999, showDamageEffect = false, attackerPosition = at + Vector2.left });
            yield return Wait(1.5f);
            Order("knocks", AtTree.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("knocks", StringComparison.Ordinal));
            string told = GuestSays();
            if (stood && !IsStanding && _knocks == 0 && told == "knocks 0 down") Test.Pass("silent", "the tree is down on both screens");
            else Test.Fail("silent", !stood ? "no tree on both screens" : $"host: knocks {_knocks} {(IsStanding ? "stands" : "down")}, guest: {told}");
        }

        private IEnumerator Burn()
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at), Tough);
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            Order("kindle", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("burns", StringComparison.Ordinal));
            string own = GuestSays();
            yield return Wait(0.5f);
            if (IsStanding) Kindle();
            int here = Burns;
            yield return Wait(0.5f);
            Order("burns", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("burns", StringComparison.Ordinal));
            string told = GuestSays();
            if (stood && own == "burns 0" && here == 1 && told == "burns 1") Test.Pass("burn", "by the host's dice only");
            else Test.Fail("burn", !stood ? "no icicle on both screens" : $"after the guest's blow: {own}; after the host's: {here} on the host, {told} on the guest");
        }

        // The guest's word breaks the host's a moment later (PropSync.CopySec), so it still stands as the fire comes.
        private IEnumerator BurnBroken()
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            // Another one stands close by. In the whole test that was the one of the step before, and the flame went to it: played alone the step was green.
            Order("arm", GoesOn.ToString(), Text(at + CloseBy * Vector2.up), Tough);
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            Order("arm", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            stood &= IsStanding && GuestSays() == "ready";
            Order("strike", GoesOn.ToString(), Text(at), Guest.ToString(), "0", "alone");
            yield return Within(ReadySec, () => GuestSays() == "struck");
            bool stands = IsStanding;
            if (stands)
            {
                var survive = new BoolVarStatMod("CrateShotTest", true, 0); // the fire itself is not to break it
                _prop!.health.deathProof.AddMod(survive);
                Kindle();
                _prop.health.deathProof.RemoveMod(survive.ID);
            }
            int burnt = Burns;
            yield return Wait(1f);
            Order("flames", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("flames", StringComparison.Ordinal));
            string told = GuestSays();
            const string Wanted = "flames 1 down, beside it 0";
            if (stood && burnt == 1 && FlamesHere == Wanted && told == Wanted) Test.Pass("burn-broken", "one flame heard on both screens");
            else Test.Fail("burn-broken", !stood ? "no icicle on both screens" : !stands ? "the host's was broken before it could burn"
                : $"host: burns {burnt}, {FlamesHere}; guest: {told}");
        }

        private int Burns => BurnsOn(_prop);

        private static int BurnsOn(Destructible? prop) => prop == null || prop.dotManager == null ? 0 : EnemyStatusSync.RunningOn(prop.dotManager).Count;

        private string FlamesHere => $"flames {_flames} {(IsStanding ? "stands" : "down")}, beside it {(_beside == null || _beside.destroyed ? "none stands" : BurnsOn(_beside).ToString())}";

        private void Kindle() => _prop!.health.TakeDamage(new AttackInfo
        {
            skillID = "CrateShotTest", skillCategory = Wizard(0).skillCategory, damage = 5, elementType = ElementType.Fire, subElementType = ElementType.Fire,
            showDamageEffect = true, burnChance = 100f, burnLevel = 1, entity = Wizard(0), attackerPosition = _stood + Vector2.left
        }, Wizard(0));

        // striker: whose blow the guest's copy takes. That of the guest's own wizard breaks it there, and here by its report.
        private IEnumerator Heavy(string name, bool critical, int striker, bool outlasts = false, bool both = false, bool touched = false)
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", outlasts ? new[] { GoesOn.ToString(), Text(at), Tough } : new[] { GoesOn.ToString(), Text(at) });
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready", own = striker == Guest;
            Order("strike", GoesOn.ToString(), Text(at), striker.ToString(), own == critical ? "1" : "0", both ? "both" : "alone");
            yield return Within(ReadySec, () => GuestSays() == "struck");
            if (!own && IsStanding) Strike(0, critical);
            if (touched && stood && !Touched()) stood = false;
            yield return Wait(1.5f);
            Order("knocks", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("knocks", StringComparison.Ordinal));
            string wanted = critical ? "heavy 1" : "heavy 0", here = "heavy " + _heavy + HeavyBeside, told = GuestSays(), after = outlasts ? "stands " : "down ";
            // Of one that stands and makes no heavy sound nothing else shows that it was struck at all.
            if (outlasts && stood && (_ice == 0 || told.Contains(" ice 0 "))) Test.Fail("heavy-" + name, $"nothing was tested, the blow was not heard on both screens; host: ice {_ice}, guest: {told}");
            else if (stood && IsStanding == outlasts && here == wanted && told.EndsWith(after + wanted, StringComparison.Ordinal)) Test.Pass("heavy-" + name, $"{wanted} on both screens");
            else Test.Fail("heavy-" + name, !stood ? "no icicle on both screens" : $"wanted {wanted}; host: {here} {(IsStanding ? "stands" : "down")}, guest: {told}");
        }

        private IEnumerator TwinsStep(string by, bool versus)
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(-4f, StruckRow);
            string name = NameOfTwins(by, versus), kind = GoesOn.ToString();
            Order("twins", kind, Text(at));
            yield return Within(ReadySec, () => Twins == "twins ++++" && GuestSays() == "twins ++++");
            bool stood = Twins == "twins ++++" && GuestSays() == "twins ++++", met = true;
            yield return Wait(0.5f); // each screen knows their homes then
            if (by != "by-the-host")
            {
                Order("break", kind, Text(at));
                yield return Within(ReadySec, () => PropSync.HasReports);
                met = Twins == "twins ++++"; // the host has not broken the guest's yet (PropSync.CopySec)
            }
            if (by == "by-the-host") BreakTwins(0, 0, 3);
            if (by == "by-both") BreakTwins(0, 1, 2);
            yield return Wait(1.5f);
            Order("look", kind, Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("twins", StringComparison.Ordinal));
            string here = Twins, told = GuestSays(), wanted = by == "by-both" ? "twins ----" : "twins -++-";
            if (stood && (met || by != "by-both") && here == wanted && told == wanted) Test.Pass(name, wanted + " on both screens");
            else Test.Fail(name, !stood ? $"no four icicles on both screens; host: {here}, guest: {told}" : !met && by == "by-both" ? "the guest's word broke one before the host's blow: nothing is tested"
                : $"wanted {wanted}; host: {here}, guest: {told}");
            BreakTwins(0, 0, 1, 2, 3); // out of the way of the next
            yield return Wait(1f);
        }

        private IEnumerator WordFirst()
        {
            const float CopyAfterSec = 0.07f;
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            Order("strike", GoesOn.ToString(), Text(at), Guest.ToString(), "0", "alone");
            yield return Within(ReadySec, () => PropSync.HasReports);
            bool told = PropSync.HasReports;
            yield return Wait(CopyAfterSec);
            bool met = IsStanding;
            if (met) Strike(Guest, false);
            yield return Wait(1f);
            if (stood && told && met && !IsStanding) Test.Pass("word-first", "the host's copy of the blow still met it");
            else Test.Fail("word-first", !stood ? "no icicle on both screens" : !told && met ? "the guest's word never came"
                : !met ? "the guest's word broke it before the host's copy of the blow was there" : "it still stands");
        }

        private const string ArcBehind = "behind", High = "high";
        private const float BesideIt = 1.2f, BehindIt = 2.6f; // the guest's arc hangs there until the word has come
        private static readonly Vector2 HighAside = new Vector2(-1.02f, 1.75f); // as far as in ward-blows 2026-12-31_05-35-16, 30.022 s, but on the side to which it flies
        private const float FlatRange = 0.5f;
        private float _arcHangs = BesideIt;

        private IEnumerator ArcBurst(string step, string where)
        {
            // Away from the icicles that stay in the row, and it flies the other way.
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(-3f, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            Order("arc", GoesOn.ToString(), Text(at), where);
            yield return Within(ReadySec, () => GuestSays() == "flies");
            string broke = "";
            try { ThrowArc(); }
            catch (Exception e) { broke = $"the arc could not be thrown: {e.InnerException ?? e}; "; } // it would end the scenario
            yield return Wait(1.5f);
            Order("bursts", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("bursts", StringComparison.Ordinal));
            string told = GuestSays();
            if (stood && !IsStanding && _bursts == 1 && told == "bursts 1 down") Test.Pass(step, "one on both screens");
            else Test.Fail(step, !stood ? "no icicle on both screens" : $"{broke}host: bursts {_bursts} {(IsStanding ? "stands" : "down")}, guest: {told}");
        }

        private bool IsSetOff => _prop == null || _prop.destroyed || _prop.fsm != null && _prop.fsm.currentStateName == "Dead";

        private void BarrelInstead(Vector2 at)
        {
            UnityEngine.Object.Destroy(_prop!.gameObject);
            _prop = ((GameObject)UnityEngine.Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Destructibles/ExplosiveBarrel.prefab"), at, Quaternion.identity, Level.levelContainer))
                .GetComponent<Destructible>();
        }

        private IEnumerator ArcAtABarrel()
        {
            const string step = "arc-burst-barrel";
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(-3f, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at), Barrel);
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready" && _prop is ExplosiveBarrel;
            yield return Wait(0.5f); // each screen knows its home then
            Order("arc", GoesOn.ToString(), Text(at), "beside");
            yield return Within(ReadySec, () => GuestSays() == "flies");
            string broke = "";
            try { ThrowArc(); }
            catch (Exception e) { broke = $"the arc could not be thrown: {e.InnerException ?? e}; "; }
            yield return Wait(2f);
            Order("arc-bursts", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("arc-bursts", StringComparison.Ordinal));
            string told = GuestSays();
            if (stood && !IsStanding && _arcBursts == 1 && told == "arc-bursts 1 down") Test.Pass(step, "one on both screens");
            else Test.Fail(step, !stood ? "no barrel on both screens" : IsStanding || _arcBursts == 0 || told.StartsWith("arc-bursts 0", StringComparison.Ordinal) ? $"nothing was tested, an arc never met the barrel; host: {_arcBursts}, guest: {told}" : $"{broke}host: arc-bursts {_arcBursts} {(IsStanding ? "stands" : "down")}, guest: {told}");
        }

        // One arc of the host's wizard, as its cast throws them.
        private FireArc? ThrowArc()
        {
            var before = SceneThings.All<FireArc>().ToList();
            _arcFrom = _stood + (Test.IsHostRole ? BesideIt : _arcHangs) * Vector2.right;
            AccessTools.Method(typeof(Player.ShootFireArc), "FireFireArc").Invoke(Wizard(0).skillsDict["ShootFireArc"], new object[] { _arcFrom, Vector2.left, true });
            var thrown = SceneThings.All<FireArc>().FirstOrDefault(arc => !before.Contains(arc));
            if (thrown != null) thrown.arcRange = FlatRange; // rolled by the cast: one swung out so far that it passed the icicle (2026-12-31_23-11-51)
            return thrown;
        }

        // Guest: it touches nothing, and stays where it is until the word has broken the icicle.
        private void HoldArc()
        {
            if (_arc == null) return;
            bool atBarrel = _prop is ExplosiveBarrel;
            if (atBarrel && IsSetOff)
            {
                foreach (var touch in _arc.attackBox.GetComponentsInChildren<Collider2D>(true)) touch.enabled = true;
                _arc = null;
                return;
            }
            Diagnostics.SyncRecorder.StepApart("the arc hangs where it was and touches nothing");
            foreach (var touch in _arc.attackBox.GetComponentsInChildren<Collider2D>(true)) touch.enabled = false;
            if (!IsStanding) return;
            _arc.transform.position = new Vector3(_arcFrom.x, _arcFrom.y, _arc.transform.position.z);
            _arc.rigidbody2D.position = _arcFrom;
            _arc.RefreshFlightTime(false);
        }

        private static void ArcBursts(FireArc __instance)
        {
            if (_running != null && Vector2.Distance(__instance.transform.position, _running._stood) < 3f) _arcBursts++;
        }

        private static void Burst(FireExplosion __instance)
        {
            if (_running != null && Vector2.Distance(__instance.transform.position, _running._stood) < 2.5f) _bursts++;
        }

        // wanted: how often the guest hears it.
        private IEnumerator Blow(string name, int striker, bool onHost, bool onGuest, int wanted)
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at), Tough);
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            if (onGuest)
            {
                Order("strike", GoesOn.ToString(), Text(at), striker.ToString(), "0", "alone");
                yield return Within(ReadySec, () => GuestSays() == "struck");
                stood &= GuestSays() == "struck";
            }
            if (onHost && IsStanding) Strike(striker, false);
            yield return Wait(1.5f);
            Order("blows", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("ice", StringComparison.Ordinal));
            int here = onHost ? 1 : 0;
            Compare("blow-" + name, stood, $"ice {here} fire 0 stands", $"ice {wanted} fire 0 stands");
        }

        private IEnumerator BlowBreaks()
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            Order("strike", GoesOn.ToString(), Text(at), "0", "0", "alone");
            yield return Within(ReadySec, () => GuestSays() == "struck");
            stood &= GuestSays() == "struck" && IsStanding;
            if (stood) _prop!.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999, elementType = ElementType.Fire, subElementType = ElementType.Fire,
                showDamageEffect = true, entity = Wizard(0), attackerPosition = at + Vector2.left }, Wizard(0));
            yield return Wait(1.5f);
            Order("blows", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("ice", StringComparison.Ordinal));
            Compare("blow-breaks", stood, "ice 0 fire 1 down", "ice 0 fire 1 down");
        }

        // Both on the host, in one frame, and either would break it.
        private IEnumerator TwoBlows(string name, bool shown)
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            void Hit(ElementType element, bool shows) => _prop!.health.TakeDamage(new AttackInfo { skillID = "CrateShotTest", damage = 99999, elementType = element, subElementType = element,
                showDamageEffect = shows, entity = Wizard(0), attackerPosition = at + Vector2.left }, Wizard(0));
            if (stood)
            {
                Hit(ElementType.Ice, true);
                Hit(ElementType.Fire, shown);
            }
            yield return Wait(1.5f);
            Order("blows", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("ice", StringComparison.Ordinal));
            string wanted = $"ice 1 fire {(shown ? 1 : 0)} down";
            Compare("blow-" + name, stood, wanted, wanted);
        }

        // Both on the host, in one frame: a blow of ice that breaks it, and the host's wizard runs into it.
        private IEnumerator BlowAndTouch(string name, bool touchFirst)
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _heavies++, StruckRow);
            Order("arm", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            if (stood && touchFirst) stood = Touched();
            if (stood) Strike(0, false);
            if (stood && !touchFirst) stood = Touched();
            yield return Wait(1.5f);
            Order("blows", GoesOn.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("ice", StringComparison.Ordinal));
            Compare(name, stood, "ice 1 fire 0 down", "ice 1 fire 0 down");
        }

        private static readonly System.Reflection.MethodInfo Touch = AccessTools.DeclaredMethod(typeof(Destructible), "OnTriggerEnter2D");

        // As the game calls it when the feet of the host's wizard are there. Not yet broken by that: nothing was touched.
        private bool Touched()
        {
            Collider2D? feet = Wizard(0).GetComponentsInChildren<Collider2D>(true).FirstOrDefault(one => one.name == Globals.allyFCStr);
            if (feet == null || _prop == null) return false;
            Touch.Invoke(_prop, new object[] { feet });
            return _prop.destroyed;
        }

        private void Compare(string name, bool stood, string wantedHere, string wantedThere)
        {
            string here = Heard, told = GuestSays();
            if (stood && here == wantedHere && told == wantedThere) Test.Pass(name, $"host: {here}, guest: {told}");
            else Test.Fail(name, !stood ? "no icicle on both screens, or no blow" : $"wanted {wantedHere} and {wantedThere}; host: {here}, guest: {told}");
        }

        private string Heard => $"ice {_ice} fire {_fire} {(IsStanding ? "stands" : "down")}";

        private IEnumerator Leaves(string name, int striker, bool onHost, bool onGuest, int wanted)
        {
            Vector2 at = (Vector2)_room!.transform.Find("BossSpawnPosition").position + new Vector2(Away + Beside * _trees++, -4f);
            Order("arm", AtTree.ToString(), Text(at), Tough);
            yield return Within(ReadySec, () => IsStanding && GuestSays() == "ready");
            bool stood = IsStanding && GuestSays() == "ready";
            if (onGuest)
            {
                Order("strike", AtTree.ToString(), Text(at), striker.ToString(), "0", "alone");
                yield return Within(ReadySec, () => GuestSays() == "struck");
                stood &= GuestSays() == "struck";
            }
            if (onHost && IsStanding) Strike(striker, false);
            yield return Wait(1.5f);
            Order("leaves", AtTree.ToString(), Text(at));
            yield return Within(ReadySec, () => GuestSays().StartsWith("leaves", StringComparison.Ordinal));
            string told = GuestSays();
            int here = onHost ? 1 : 0;
            if (stood && IsStanding && _leaves == here && told == $"leaves {wanted} stands") Test.Pass("leaves-" + name, $"{here} on the host, {wanted} on the guest");
            else Test.Fail("leaves-" + name, !stood ? "no tree on both screens, or no blow" : $"wanted {here} and {wanted}; host: {_leaves} {(IsStanding ? "stands" : "down")}, guest: {told}");
        }

        private void Strike(int slot, bool critical) => _prop!.health.TakeDamage(new AttackInfo
        {
            skillID = "CrateShotTest", damage = 50, elementType = ElementType.Ice, subElementType = ElementType.Ice, showDamageEffect = true,
            critHitChance = critical ? 2f : 0f, critDmgModifier = 1.5f, entity = Wizard(slot), attackerPosition = _stood + Vector2.left
        }, Wizard(slot));

        // The shots fly to the right.
        private static float PastBy(string place, Vector2 prop) => Place(place).x - prop.x;

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private static bool IsAtEnemy(int kind) => kind == AtEnemy || kind == LanceAtEnemy || IsAlone(kind) && kind != HelperAlone && kind != WizardAlone;

        private static bool IsAtHelper(int kind) => kind == AtHelper || kind == HelperAlone;

        // The host alone: one of the guest's wizard, which the guest hears of and makes too.
        private static BasicMinion? Summon(Vector2 at)
        {
            var arcana = Wizard(Guest).skillsDict.Values.OfType<Player.UseBaseMinion>().FirstOrDefault();
            if (arcana == null) return null;
            arcana.summonDuration = 60f;
            arcana.summonHealth = 1000;
            arcana.spawnLocation = at;
            return arcana.SummonMinion();
        }

        // Only the guest's copy meets the knight.
        private static bool IsAlone(int kind) => kind == LanceAlone || kind == EnemyAlone || kind == BubbleAlone || kind == HelperAlone || kind == WizardAlone;

        // Without the repair it does not wait, so nothing counts the touch: that it ended at the one who stands there shows that it touched.
        private static bool EndedThere(string says, Vector2 at) => says != "" && says != None && !says.StartsWith("early", StringComparison.Ordinal) && Mathf.Abs(PastBy(says, at)) <= Near;

        private static bool AtTheOther(int kind) => kind == AtWizard || kind == Evaded || kind == Landed || kind == WizardAlone; // versus only

        // The spear by the host's wizard: the guest waits 0.1 s for the word about a friend's touch, and half a second and a round trip for its own, whose flight is over by then, so there is
        // nothing to take back (spear-silent-co-op passed without the repair, 2026-12-31_19-00-04).
        private static int CasterOf(int kind) => kind != Spear && kind >= ByTheGuest ? Guest : 0;

        // This screen's wizard casts it. The other screen's copy is the one that is held.
        private bool Casts(int kind) => Test.IsHostRole == (CasterOf(kind) == 0);

        private static bool Ready(int kind) => IsFree(Wizard(0)) && IsFree(Wizard(Guest))
            && PlayerConfigSync.ArcanaOf(Wizard(CasterOf(kind)).assignedSkills[ArcanaSlot]).Id == IdOf(kind)
            && (!IsAtHelper(kind) || PlayerConfigSync.ArcanaOf(Wizard(Guest).assignedSkills[ArcanaSlot]).Id == HelperId);

        // order: number, stage, which arcana, place of the prop, what the stage adds, and the mark of its end.
        // What throws here fails the step by name. Left to the runner it ended the scenario of this game, and no later step had it.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            try { Do(order, isNew); }
            catch (Exception e)
            {
                string at = order[0] + "/" + order[1];
                if (at == _brokeOn) return; // the order for the flight of a shot is obeyed in every frame
                _brokeOn = at;
                Test.Fail($"obey-{order[0]}-{order[1]}", $"arcana {order[2]}: {e}");
            }
        }

        private void Do(string[] order, bool isNew)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            if (order[1].StartsWith("wing", StringComparison.Ordinal))
            {
                Dash(order, isNew);
                return;
            }
            if (order[1].StartsWith("early-", StringComparison.Ordinal))
            {
                AtEarly(order, isNew);
                return;
            }
            if (order[1].StartsWith("sentry-", StringComparison.Ordinal))
            {
                AtSentry(order, isNew);
                return;
            }
            if (order[1].StartsWith("falcon-", StringComparison.Ordinal))
            {
                AtFalcon(order, isNew);
                return;
            }
            if (order[1].StartsWith("pit-", StringComparison.Ordinal))
            {
                AtPit(order, isNew);
                return;
            }
            int kind = int.Parse(order[2]);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    Arm(kind, Place(order[3]), order[4] == SilentMark);
                    if (order[4] == Barrel) BarrelInstead(Place(order[3]));
                    if (order[4] == Tough) _prop!.health.deathProof.AddMod(new BoolVarStatMod("CrateShotTest", true, 0));
                }
                if (!Ready(kind)) return;
                Wizard(CasterOf(kind)).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (order[1] == "aside")
            {
                MakeAside(order, isNew);
                return;
            }
            if (order[1] == "twins")
            {
                if (isNew) MakeTwins(Place(order[3]));
                Answer(order, Twins);
                return;
            }
            if (order[1] == "break")
            {
                if (isNew && !Test.IsHostRole) BreakTwins(Guest, 0, 3);
                return;
            }
            if (order[1] == "look")
            {
                if (isNew) Answer(order, Twins);
                return;
            }
            if (order[1] == "strike")
            {
                if (!isNew || Test.IsHostRole) return;
                if (IsStanding) Strike(int.Parse(order[4]), order[5] == "1");
                if (order[6] == "both") Strike(0, false);
                Answer(order, "struck");
                return;
            }
            if (order[1] == "kindle" || order[1] == "burns")
            {
                if (!isNew || Test.IsHostRole) return;
                if (order[1] == "kindle" && IsStanding) Kindle();
                Answer(order, "burns " + Burns);
                return;
            }
            if (order[1] == "flames")
            {
                if (isNew && !Test.IsHostRole) Answer(order, FlamesHere);
                return;
            }
            if (order[1] == "arc")
            {
                if (Test.IsHostRole) return;
                if (isNew)
                {
                    _arcHangs = order[4] == ArcBehind ? BehindIt : BesideIt;
                    _arc = ThrowArc();
                    if (order[4] == High) _arcFrom = _stood + HighAside; // it is held there
                    if (_arc != null) Answer(order, "flies");
                }
                HoldArc();
                return;
            }
            if (order[1] == "arc-bursts")
            {
                if (isNew) Answer(order, $"arc-bursts {_arcBursts} {(IsStanding ? "stands" : "down")}");
                return;
            }
            if (order[1] == "bursts")
            {
                if (isNew) Answer(order, $"bursts {_bursts} {(IsStanding ? "stands" : "down")}");
                return;
            }
            if (order[1] == "knocks")
            {
                if (isNew) Answer(order, $"knocks {_knocks} {(kind == GoesOn ? $"ice {_ice} " : "")}{(IsStanding ? "stands" : "down")}{(kind == GoesOn ? " heavy " + _heavy + HeavyBeside : "")}");
                return;
            }
            if (order[1] == "blows")
            {
                if (isNew) Answer(order, Heard);
                return;
            }
            if (order[1] == "leaves")
            {
                if (isNew) Answer(order, $"leaves {_leaves} {(IsStanding ? "stands" : "down")}");
                return;
            }
            _cast = Casts(kind) && !_fired;
            if (!_fired) _shot = Fired(kind);
            if (_shot != null) Follow(_shot);
            string says = Said();
            if (says == _said) return;
            _said = says;
            Answer(order, says);
        }

        private void Arm(int kind, Vector2 at, bool hostSilent)
        {
            _cast = _fired = _late = _touchesNothing = _lands = _burst = _napped = false;
            _hostSilent = hostSilent;
            _shot = null;
            _said = "";
            _takenBefore = TakenBack;
            _touchesBefore = SpearTouches;
            _caughtAt = _stayed = 0f;
            _splashes = _knocks = _heavy = _leaves = _bursts = _arcBursts = _wallSparks = _flames = _ice = _fire = 0;
            _stood = at;
            _beside = _prop;
            _casts = Casts(kind);
            var evade = Wizard(Guest).health.evadeStat;
            evade.RemoveMod(EvadeId);
            // On the host it evades for sure, by the guest's own dice next to never.
            if (kind == Evaded) evade.AddMod(new NumVarStatMod(EvadeId, Test.IsHostRole ? 0.9999f : 0.0001f, 10, VarStatModType.Additive, false));
            _prop = hostSilent || AtTheOther(kind) || IsAtEnemy(kind) || IsAtHelper(kind) ? null : UnityEngine.Object.Instantiate(kind == AtTree ? Tree.Prefab : Icicle.Prefab, at, Quaternion.identity, Level.levelContainer).GetComponent<Destructible>();
            _body = _prop != null && _prop.health != null ? (Vector2)HitLooks.PlaceOf(_prop.health) : at;
            _heavyBeside = 0;
            if (!_casts && IsAtHelper(kind)) Equip(ArcanaSlot, HelperId);
            if (!_casts) return;
            _button = Skill;
            Equip(ArcanaSlot, IdOf(kind));
        }

        // This screen's own wizard.
        private static void Equip(int slot, string id)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, slot, new RunArcana { Id = id });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private Projectile? Fired(int kind)
        {
            var shot = SceneThings.All(ShotOf(kind)).Cast<Projectile>()
                .FirstOrDefault(s => s.enabled && ReferenceEquals(s.parentEntity, Wizard(CasterOf(kind))));
            if (shot == null) return null;
            _fired = true;
            _start = _last = shot.transform.position;
            if (kind == LanceAlone)
            {
                foreach (var body in SceneThings.All<Knight>()) body.health.ignoreGrab = true;
                PropSync.LancesWaited = 0;
            }
            FriendShots.Waited = 0;
            _touchesNothing = IsAlone(kind) ? Test.IsHostRole : kind != Evaded && kind != Landed && (!_casts || kind == AtTree);
            _missesOnlyHim = kind == EnemyAlone || kind == HelperAlone || kind == WizardAlone;
            if (IsAtHelper(kind) && !GameController.pvpOn)
            {
                var info = shot.attackBox.atkInfo;
                info.skillCategory = EnemysShot;
                info.targetNames = new List<string> { "AllyHurtBox" };
            }
            _switchedOff.Clear();
            _holdUntil = kind == AtWizard || kind == AtHelper || IsAtEnemy(kind) && !IsAlone(kind) ? Time.time + WordSec : 0f;
            _late = IsHeld || IsAlone(kind) || kind == Evaded || kind == Landed; // held from here, so that the word is there first
            if (_hostSilent)
            {
                _touchesNothing = false;
                if (kind == LanceAtEnemy) foreach (var body in SceneThings.All<Knight>()) body.health.ignoreGrab = true;
                _holdUntil = 0f;
                _late = true;
                PropSync.LancesWaited = 0;
                FriendShots.EndedUnsaid = 0;
                _quietMost = 0;
            }
            _lands = kind == Landed;
            if (_lands) Wizard(Guest).RequestTeleportMoveToLocation(Wizard(Guest).transform.position, false);
            return shot;
        }

        private bool IsStanding => _prop != null && !_prop.destroyed;

        private bool IsHeld => IsStanding || Time.time < _holdUntil;

        private void Follow(Projectile shot)
        {
            if (_hostSilent && !Test.IsHostRole) _quietMost = Math.Max(_quietMost, NetManager.HostQuietMs(out _, out _));
            if (_hostSilent && Test.IsHostRole && !_napped && Vector2.Distance(_start, shot.transform.position) >= FlownFirst)
            {
                _napped = true;
                LaneLink.Nap(NapMs);
            }
            // In every frame: the cast switches those of a lance on again as it throws it, and the host's hit the knight that it was to miss.
            if (_touchesNothing)
                foreach (var touch in shot.attackBox.GetComponentsInChildren<Collider2D>(true))
                {
                    if (touch.enabled && !_switchedOff.Contains(touch)) _switchedOff.Add(touch);
                    touch.enabled = false;
                }
            // Only the knight is to be missed. The room's icicles are 6 units behind it, and the guest's ended at them: 8.24, the host's flew through to 10.16
            // (2026-12-28_23-43-21).
            if (_touchesNothing && _missesOnlyHim && shot.transform.position.x > _stood.x + PastHim)
            {
                _touchesNothing = false;
                foreach (var touch in _switchedOff) if (touch != null) touch.enabled = true;
            }
            if (shot is BubbleProjectile)
            {
                // Each flies its own way, up to 17 degrees off: the first goes straight at the knight, the others touch nothing.
                shot.rigidbody2D.velocity = shot.rigidbody2D.velocity.magnitude * Vector2.right;
                foreach (var other in SceneThings.All<BubbleProjectile>())
                    if (!ReferenceEquals(other, shot))
                        foreach (var touch in other.GetComponentsInChildren<Collider2D>(true)) touch.enabled = false;
            }
            if (!_casts && IsHeld)
            {
                shot.transform.position = new Vector3(_start.x, _start.y, shot.transform.position.z);
                shot.rigidbody2D.position = _start;
                shot.RefreshFlightTime(false);
            }
            if (_lands) LandsBeside(shot);
            if (!_burst) _last = shot.transform.position;
            if (!(shot is BallLightning ball) || !BallCaught(ball)) return;
            if (_caughtAt == 0f) _caughtAt = Time.time;
            _stayed = Time.time - _caughtAt;
        }

        // The game holds the wizard untouchable on its way; it is put down as the ball is so near: on the guest's screen before it is there, on the host's in it.
        private void LandsBeside(Projectile shot)
        {
            if (shot.moveSpeed > LandedSpeed) shot.moveSpeed = LandedSpeed;
            float past = shot.transform.position.x - _stood.x;
            if (past < 1f && !shot.flagForReset) shot.RefreshFlightTime(false);
            if (!(Wizard(Guest).fsm.currentState is Player.PlayerTeleToLocState way)) return;
            Flight(way).Refresh();
            if (past > (Test.IsHostRole ? -0.5f : -2.2f)) FlightOver(way) = true;
        }

        // After the sleep it flies several units in one frame, so where it was in the last one says nothing.
        private static void LanceEnds(IceLance __instance)
        {
            if (_running == null || !_running._hostSilent || !ReferenceEquals(_running._shot, __instance) || _running._burst) return;
            _running._burst = true;
            _running._last = __instance.transform.position;
        }

        private static void GoesOff(Fireball __instance)
        {
            if (_running == null || !(_running._lands || _running._hostSilent) || !ReferenceEquals(_running._shot, __instance) || _running._burst) return;
            _running._burst = true;
            _running._last = __instance.transform.position;
        }

        // Where the shot of this step ended.
        private string Said() => !_fired || _shot != null ? None : (_casts || _late ? Text(_last) : "early " + Text(_stood)) + ";" + _splashes + ";" + (PropSync.LancesWaited + FriendShots.Waited) + ";" + _wallSparks + ";" + _stayed.ToString("F2", CultureInfo.InvariantCulture) + ";" + FriendShots.EndedUnsaid + ";" + _quietMost + ";" + (SpearTouches - _touchesBefore) + " " + (TakenBack - _takenBefore);

        private static string Text(Vector2 at) => at.x.ToString("F2", CultureInfo.InvariantCulture) + "," + at.y.ToString("F2", CultureInfo.InvariantCulture);

        private static Vector2 Place(string text)
        {
            var n = text.Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            return new Vector2(n[0], n[1]);
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            if (_button != Skill && (_held || _cast)) state.MoveVector = Vector2.right; // the dash
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(_button);
            }
            else if (_held) state.HeldButtons.Add(_button);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                // The ball of lightning is charged before it goes (CaughtProof).
                _releaseAt = now + (PlayerConfigSync.ArcanaOf(Own.assignedSkills[ArcanaSlot]).Id is string id && (id == "ShootBallLightning" || id == "UseShockSpear") ? 0.8f : HoldSec);
                state.PressedButtons.Add(_button);
                state.HeldButtons.Add(_button);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            // Co-op has no shot at a wizard, and its silent step takes a place in the row like a shot: as many as two rounds of all.
            if (Test.OnlySome) return;
            if (_done == 2 * Rows) Test.Pass("all-fired", $"{_done} steps");
            else Test.Fail("all-fired", $"{_done} steps");
        }
    }
}
#endif
