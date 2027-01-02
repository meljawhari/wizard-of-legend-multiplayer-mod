#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // refused-cold          in the hub
    // refused-cold-versus   in the arena
    // The host's Fireball of the guest has to rest for some seconds yet, the guest's own is ready: so it is after a standstill of the host as the cast before came. The guest casts,
    // and the host cannot. The cast has to go from the guest's screen, and there the arcana has to rest for as long as on the host. In cooldown-edge
    // 2026-12-29_16-04-58 it rested its own whole 5 s, and nobody was told.
    //   refused-taken-back-N   one cast on the guest's screen, none on the host's; the guest's wizard is free again
    //   refused-rests-N        long: rests on the guest as on the host. short: is ready on both sooner than its own cooldown would be
    //   refused-next-N         the next press, once it is ready, casts on both
    // The same with the dash, which is always possible, but during its cooldown a plain one:
    //   cold-dash-host         the host's has to rest yet, the guest's is ready: a plain dash there, and on the guest the arcana rests as on the host
    //   cold-dash-guest        the other way round: a plain dash on both, the host's stays ready, and the guest's is so again at the host's word
    // Every dash of the game is an arcana with charges (one): it is ready as long as it has one, whatever its clock says. So to let it rest, its charge has to go too. Without that
    // both dashes were full ones, and the steps failed every time (refused-cold 2026-12-29_19-17-18).
    //   cold-dash-both         as cold-dash-guest, and the button goes down in one picture with that of the plain arcana, which has the lower number: its press says nothing of the dash
    //   cold-dash-held         the button goes down during a Fireball and stays down, so the dash begins after its press
    //   cold-dash-again        the dash button stays down for two dashes, with a Fireball in between. Both have everything on the guest's screen and are plain ones on the host's:
    //                          the host's word has to say which of the two it speaks of. Without the fix: in ColdDashes.After, "if (!cast.IsKnown || cast.Number != 1) return;".
    //                          Expected then: it fails, the guest's rests its own time after the second one.
    //                          Both buttons go up one frame after their cast has begun on the guest's screen, and the host is one to four frames behind. Without PressTurn.IsStillToCast
    //                          counting all casts of a press, and the slide, it fails in about half of the tries with one dash on the host.
    //   cold-dash-arrows       as cold-dash-host with Air Channel: its arrows have flown off on the guest's screen as the host's word comes, and all of them go. In two runs of
    //                          moments-random-versus (2026-12-29_08-23-28 and 08-26-15) they flew on and hit nobody.
    //                          Without the fix: in ColdDashes.HostWasPlain leave out the line with TakePlain. Expected then: it fails with 0 taken back.
    //   cold-dash-flames       as cold-dash-host with Flame Shield Dash: it orders half of its burst of fire for a moment later. Here that moment is 0.5 s, as in the slow motion after a
    //                          death, so the host's word comes before it, and none of it may come. In soak-coop-3p 2026-12-30_08-35-52 (870.4 s) it came 0.67 s later.
    //                          Without the fix: in RefusedLooks.TakeBack, "return;" first. Expected then: it fails, all that were ordered have come.
    //                          Earth Jump and Penta Vortex order pictures for later too (0.7 s and more, StartJump and ExecuteJump), and go the same way: no step plays these two.
    //   cold-dash-portals      as cold-dash-host with Chaos Dash: the host's word comes while both sounds of its beginning play, and a plain Chaos Dash has them too. None may break off
    //   cold-dash-swoosh       the same with the first dash of all: its swoosh goes on, the blast of wind that only a full one has ends
    //   cold-dash-slash        the same with Chaos Clone Dash: its slash and the sound of it go on, the clones go
    //                          Without the fix: in RefusedThings.KeepOfAPlainDash, "return;" first. Expected then: it fails, the slash broke off.
    //                          Without the fix for all three: in RefusedSounds.TakeBack, "if (false && wasPlain && sound.OfAPlainDash)". Expected then: they fail, all sounds of the dash are cut off.
    //   refused-dash-portal    a Chaos Dash that the host's wizard never does: its press waits there (the test holds it) until the guest's has begun, and meets the stun of a blow. The portal that the
    //                          guest saw goes with the word. In moments-random-fight 2026-12-31_04-05-26 (135.1 s) it stayed on both guests' screens. In -3p the third player's screen is asked.
    //                          Without the fix: in RefusedLooks.TakeBack, "wasPlain = true;" first. Expected then: it fails, the portal is seen for half a second after the blow.
    //   refused-dash-gust      a plain Ice Dash of the guest begins in the very picture in which the blow comes that the host's wizard got before it met the press (the guest's screen keeps the blow back until
    //                          then). The gust of air goes with the word that the press was refused (clear-view-versus-who 2027-01-02_03-09-16, 44.8 s). The third player's screen is not asked: there the
    //                          copy meets the press only after the blow.
    //                          Without the fix: in RefusedLooks.Stands, "false && ". Expected then: it fails, the gust is seen for some frames after the word.
    //   refused-nova-circle    the same with a Shock Nova, whose circle on the floor goes with it. The stun of the blow ends the cast first, and the nova lets go of its circle there, which then faded
    //                          by itself (clear-view-versus-4p 2027-01-02_02-21-00, 82.6 s). In -3p the third player's screen is asked.
    //                          Without the fix: in RefusedLooks.Drawn, "return;" first. Expected then: it fails, the circle is seen for some frames after the nova was taken back.
    //   refused-drop-field     the same as the gust with a Thunder Drop: the guest's has leapt for 0.06 s as its screen shows the blow. The field of lightning where it would have come down, which goes on until
    //                          the arcana stops it, goes with the host's word (clear-view-versus-4p 2027-01-02_05-06-31, 47.8 s). The third player's screen is not asked, as with the gust.
    //                          Without the fix: in RefusedLooks.GoesOn, "return;" first. Expected then: it fails, the field is seen for some frames after the word.
    //   held-nova-hums         the host's wizard charges its Shock Nova too, and a blow takes it there before it goes off. Its hum was on both screens and goes on to its end, and its circle fades. The hum
    //                          broke off after 32 to 57 ms (clear-view-versus-4p 2027-01-02_03-15-36, 80.9 s). In -3p the third player's screen is asked.
    //                          Without the fix: in LateShots.EndCast, "wasHeld: false". Expected then: it fails with a sound that was cut off.
    // refused-cold-3p, refused-cold-versus-3p: only those three without the gust, and
    //   cold-dash-friend       the guest's dash has everything on its own screen and on the host's; its copy on the third player's screen has no charge yet, and dashes with everything
    //                          all the same. Without the fix: in ColdDashes.Before, for Goes.Full, only "cooldown.Reset();". Expected then: it fails with a plain dash of the copy.
    // Without the fix for -both and -held: in CastHands.cs let NextDashIsTold begin with "plain = false; return false;". Then they fail with a full dash on the host.
    // Without the fix (ColdDashes.Patch: "return;" first): cold-dash-host fails with a rest too short on the guest, cold-dash-guest with a full dash on the host.
    // Without the fix: in RefusedPresses.Look, begin with "return;". Expected then: refused-rests-1 and -2 fail, with some seconds more on the guest.
    // With the relic whose arcana can bring two doves (always, here):
    //   refused-doves          the refused Fireball leaves no dove on the guest's screen, and the next one two on both, which the host names. A dove without a name from the host
    //                          stands there without moving until the end of the floor (playthrough-earth 2026-12-29_20-50-34, 984.4 s).
    // Without the fix: in RefusedThings.RelicBegins, let _now be default(Making). Expected then: refused-doves fails with 2 doves without a name after the refusal.
    // The guest's screen shows a cast for a moment that the host never had, so the recordings are not compared (nocompare in the suite).
    [Scenario("refused-cold")]
    [Scenario("refused-cold-versus")]
    [Scenario("refused-cold-3p")]
    [Scenario("refused-cold-versus-3p")]
    internal sealed class RefusedColdProof : SweepSession, IAutoTestScenario
    {
        private const int Dash = 1;
        private const int Fireball = 3; // ShootFireball of the default loadout: no charges, so nothing else corrects its cooldown
        private const float LimitSec = 15f, SettleSec = 1f, TapSec = 0.1f, SameSec = 0.4f;
        private static readonly float[] Rests = { 3f, 0.6f }; // s; both more than PressQueue.ColdMs, and less than the arcana's own 5 s

        private const int Third = 2;
        private readonly bool _withFriend;

        protected override string? CannotRun => !_withFriend ? base.CannotRun : Guests == 2 ? null : "this test is written for two guests";

        private Player? _watched;
        private int _here, _dashes, _full; // the second: dashes that began here, the third: those with everything
        private const float DashRestSec = 8f; // longer than any dash has to rest
        private int _button = Fireball;
        private bool _press, _down, _keepsCold;
        private const string BothPressed = "dashboth", HeldAlong = "dashheld", Twice = "dashagain", ByFriend = "dashfriend";
        private const float HoldsSec = 1.5f, AfterSec = 0.05f;
        private string _along = ""; // which of the first three, on the guest
        private bool _keepsReady, _wasCold; // the second: the copy had no charge right before it dashed
        private int _step;
        private float _castAt;
        private float _releaseAt;

        private const string Relic = "MagicianSet";
        private static readonly AccessTools.FieldRef<MagicianHat, float> Chance = AccessTools.FieldRefAccess<MagicianHat, float>("empowerChance");
        private static readonly List<Dove> _doves = new List<Dove>(); // every one since the relic came
        private int _dovesBefore;

        private static void Hatched(Dove __instance) => _doves.Add(__instance);

        // Only those in play. The arena's scene has every arena in it, and the game switches off all but the chosen one (PvpController.SetStageLayout) before their six doves have begun: nobody sees
        // them, and no host names them (refused-cold-versus 2026-12-29_23-19-55, where the step waited for them in vain).
        private static int Nameless => _doves.FindAll(one => one != null && one.gameObject.activeInHierarchy && one.GetComponent<EnemyNetId>() == null).Count;

        public RefusedColdProof(IScenarioHost test) : base(test, test.ScenarioName.IndexOf("-versus", StringComparison.Ordinal) >= 0)
        {
            _running = this;
            _withFriend = test.ScenarioName.EndsWith("-3p", StringComparison.Ordinal);
            if (!_withFriend)
            {
                _doves.Clear();
                GuestClaims.BelieveAll = true; // each screen gives the guest's wizard the relic itself
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Dove), "Awake"), postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(Hatched)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.AirChannelDash), "SpawnArrow"), postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(ArrowMade)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), "Emit"), prefix: new HarmonyMethod(typeof(RefusedColdProof), nameof(FireLit)));
            }
            if (test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseDashState), "OnEnter"),
                prefix: new HarmonyMethod(typeof(RefusedColdProof), nameof(RestAtThePress)) { priority = Priority.First });
            if (!test.IsHostRole)
            {
                InputCapture.SetScriptedProvider(Poll);
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(RefusedSounds), nameof(RefusedSounds.TakeBack)), postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(EndTheDash)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(RefusedSounds), nameof(RefusedSounds.TakeBack)), prefix: new HarmonyMethod(typeof(RefusedColdProof), nameof(BeforeTheWord)),
                    postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(AfterTheWord)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(LateShots), nameof(LateShots.TakePlain)), prefix: new HarmonyMethod(typeof(RefusedColdProof), nameof(BeforeAnythingGoes)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(HearAll)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AnimEffect), "Play"), postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(PortalOpens)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), postfix: new HarmonyMethod(typeof(RefusedColdProof), nameof(HearTeleport)));
            }
            else F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)), prefix: new HarmonyMethod(typeof(RefusedColdProof), nameof(MeetsNoPress)));
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            if (_withFriend)
            {
                if (Test.Wants(Friends)) yield return EachTime(DashOfAFriend);
                if (Test.Wants(Portals)) yield return EachTime(DashWithPortal);
                if (Test.Wants(Circles)) yield return EachTime(() => UntilMet(Circles, NovaWithCircle));
                if (Test.Wants(Hums)) yield return EachTime(() => UntilMet(Hums, NovaHeldThere));
                yield break;
            }
            for (int i = 0; i < Rests.Length; i++)
                if (Test.Wants(FirstOf(i)))
                {
                    int step = i;
                    yield return EachTime(() => Refuse(step + 1, Rests[step]));
                }
            if (Test.Wants(HostsRests)) yield return EachTime(() => DashCold(true));
            if (Test.Wants(GuestsRests)) yield return EachTime(() => DashCold(false));
            if (Test.Wants(Both)) yield return EachTime(() => DashLater(true));
            if (Test.Wants(Held)) yield return EachTime(() => DashLater(false));
            if (Test.Wants(Again)) yield return EachTime(DashAgain);
            if (Test.Wants(Arrows)) yield return EachTime(DashWithArrows); // the guest keeps that dash
            if (Test.Wants(Flames)) yield return EachTime(DashWithFlames); // and this one
            if (Test.Wants(PlainPortals)) yield return EachTime(() => UntilMet(PlainPortals, one => DashHeard(one, PlainPortals, PortalsHeard, new[] { "Teleport", "ChaosBeamStart" }, ""))); // and this one
            if (Test.Wants(Swoosh)) yield return EachTime(() => UntilMet(Swoosh, one => DashHeard(one, Swoosh, SwooshHeard, new[] { "StandardDash" }, "WindBlastSharp"))); // and this one
            if (Test.Wants(Slash)) yield return EachTime(() => UntilMet(Slash, one => DashHeard(one, Slash, SlashHeard, new[] { "ChaosDash", SlashThere }, ClonesThere))); // and this one
            if (Test.Wants(Portals)) yield return EachTime(DashWithPortal); // and this one
            if (Test.Wants(Gusts)) yield return EachTime(() => UntilMet(Gusts, DashWithGust)); // and this one
            if (Test.Wants(Fields)) yield return EachTime(() => UntilMet(Fields, DropWithField));
            if (Test.Wants(Circles)) yield return EachTime(() => UntilMet(Circles, NovaWithCircle));
            if (Test.Wants(Hums)) yield return EachTime(() => UntilMet(Hums, NovaHeldThere));
            if (Test.Wants(DovesGo)) yield return EachTime(RefuseDoves); // the last one: the relic stays
        }

        private const string HostsRests = "cold-dash-host", GuestsRests = "cold-dash-guest", Both = "cold-dash-both", Held = "cold-dash-held", Again = "cold-dash-again", Arrows = "cold-dash-arrows", Flames = "cold-dash-flames", DovesGo = "refused-doves", Friends = "cold-dash-friend";

        private static string FirstOf(int refused) => $"refused-taken-back-{refused + 1}"; // its other two go with it

        public override Func<IEnumerable<string>> StepNames => () => _withFriend ? new[] { Friends, Portals, Circles, Hums } : Rests.Select((_, i) => FirstOf(i)).Concat(new[] { HostsRests, GuestsRests, Both, Held, Again, Arrows, Flames, PlainPortals, Swoosh, Slash, Portals, Gusts, Fields, Circles, Hums, DovesGo });

        private IEnumerator Refuse(int step, float restSec)
        {
            Order("arm");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            var arcana = Wizard(Guest).assignedSkills[Fireball];
            Order("press");
            var cooldown = arcana.cooldownRef;
            cooldown.Reset();
            cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(restSec, false, 0f, 0, 0); // as CooldownManager.StartCooldownTimer
            cooldown.IsCharging = true;
            yield return Within(LimitSec, () => Casts() > 0);
            yield return Wait(SettleSec);
            float rest = PlayerStateSync.ColdRest(Wizard(Guest), Fireball), there = Number(1);
            string detail = $"casts: {Casts()} on the guest's screen, {_here} on the host's; the arcana rests {there:F2} s there and {rest:F2} s here; the guest says \"{GuestSays()}\"";
            Check($"refused-taken-back-{step}", Casts() == 1 && _here == 0 && GuestSays().EndsWith(" free", StringComparison.Ordinal), detail);
            Check($"refused-rests-{step}", there >= 0f && Mathf.Abs(rest - there) <= SameSec, detail);

            Order("again");
            yield return Within(LimitSec, () => Casts() > 0);
            yield return Wait(SettleSec);
            Check($"refused-next-{step}", Casts() == 1 && _here == 1, $"casts: {Casts()} on the guest's screen, {_here} on the host's");
        }

        private IEnumerator RefuseDoves()
        {
            Order("armdoves");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("doves");
            var cooldown = Wizard(Guest).assignedSkills[Fireball].cooldownRef;
            cooldown.Reset();
            cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(Rests[0], false, 0f, 0, 0); // as CooldownManager.StartCooldownTimer
            cooldown.IsCharging = true;
            yield return Within(LimitSec, () => Casts() > 0);
            yield return Wait(SettleSec);
            float made = Number(1), left = Number(2);
            int here = _doves.Count - _dovesBefore, casts = Casts(), castsHere = _here;

            Order("doves", "again");
            yield return Within(LimitSec, () => Casts() > 0 && Number(1) >= 2f);
            yield return Wait(SettleSec);
            int hereNext = _doves.Count - _dovesBefore;
            bool isProof = casts == 1 && castsHere == 0 && made == 2f;
            Check(DovesGo, isProof && here == 0 && left == 0f && Casts() == 1 && _here == 1 && Number(1) == 2f && hereNext == 2 && Number(2) == 0f,
                (isProof ? "" : "proves nothing, the first cast was not refused or brought no doves; ")
                + $"refused: casts {casts} on the guest's screen and {castsHere} on the host's, doves {made} and {here}, of the guest's {left} stand there without a name; "
                + $"next: casts {Casts()} and {_here}, doves {Number(1)} and {hereNext}, without a name {Number(2)}");
        }

        private IEnumerator DashCold(bool onHost)
        {
            Order("armdash");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(onHost ? "dash" : "dashcold");
            _restsAtThePress = onHost;
            yield return Within(LimitSec, () => Number(0) > 0f && _dashes > 0);
            yield return Wait(SettleSec);
            float rest = PlayerStateSync.ColdRest(Wizard(Guest), Dash), there = Number(1);
            bool isProof = Number(2) == (onHost ? 1f : 0f); // it began on the guest's screen as the step wants it
            Check(onHost ? HostsRests : GuestsRests, isProof && Number(0) == 1f && _dashes == 1 && _full == 0 && (onHost ? rest > 1f && Mathf.Abs(rest - there) <= SameSec : rest <= 0f && there == 0f),
                (isProof ? "" : "proves nothing, the guest's dash was another one than it should be; ") + $"dashes: {Number(0)} on the guest's screen, {_dashes} on the host's, with everything: {Number(2)} and {_full}; the arcana rests {there:F2} s there and {rest:F2} s here; the guest says \"{GuestSays()}\"");
        }

        private const string Channel = "AirChannelDash";
        private const string ArrowDash = "dasharrows";
        private int _backBefore;

        // Each arrow of that dash as it comes into being, on every screen. LateShots.Made does not know them, for the dash makes them itself and not as a cast that shoots: with it the step saw no
        // arrow on either screen, though three had flown (refused-cold 2026-12-30_13-16-54).
        private static int _arrows;
        private static readonly List<Attack> _ofArrows = new List<Attack>();
        private static readonly AccessTools.FieldRef<Player.AirChannelDash, WindArcherChargedArrow> CurArrow = AccessTools.FieldRefAccess<Player.AirChannelDash, WindArcherChargedArrow>("curArrow");

        private static void ArrowMade(Player.AirChannelDash __instance)
        {
            var arrow = CurArrow(__instance);
            if (arrow == null || __instance.parent != Wizard(Guest)) return;
            _arrows++;
            foreach (var attack in arrow.GetComponentsInChildren<Attack>(true))
            {
                RefusedAttacks.Gone.Remove(attack); // one of a pool
                _ofArrows.Add(attack);
            }
        }

        // Taken back by the host's word (LateShots), or because it came after that word (RefusedAttacks leaves those out that LateShots took).
        private int ArrowsBack() => LateShots.TakenBack[Guest] - _backBefore + _ofArrows.Count(attack => RefusedAttacks.Gone.Contains(attack));

        private static int ArrowsHere() => SceneThings.All<WindArcherChargedArrow>().Count(arrow => arrow.gameObject.activeInHierarchy && arrow.parentEntity == Wizard(Guest));

        private IEnumerator DashWithArrows()
        {
            Order("arm" + ArrowDash);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(ArrowDash);
            _restsAtThePress = true;
            yield return Within(LimitSec, () => Number(0) > 0f && _dashes > 0);
            yield return Wait(SettleSec);
            float made = Number(5), back = Number(6), left = Number(7);
            int here = _arrows;
            bool isProof = Number(2) == 1f && Number(0) == 1f && _dashes == 1 && _full == 0 && made > 0f;
            Check(Arrows, isProof && here == 0 && back == made && left == 0f, (isProof ? "" : "proves nothing, the guest's dash was no full one with arrows, or the host's no plain one; ")
                + $"arrows: {made} on the guest's screen, {back} of them taken back, {left} still there, {here} on the host's; dashes {Number(0)} and {_dashes}, with everything {Number(2)} and {_full}");
        }

        private const string ShieldDash = "FlameShieldDash";
        private const string FlameDash = "dashflames";
        private const float FlamesLaterSec = 0.5f;
        private static bool _watchesFlames;
        private static int _ordered, _came; // bursts of fire for later, and those of them that were seen
        private static readonly List<ParticleEffect> _ofOrders = new List<ParticleEffect>();

        // The game waits with the second half of the burst and then calls the same method again, outside the wizard's own update.
        private static void FireLit(ParticleEffect __instance, ref float delayTime)
        {
            if (!_watchesFlames || !(__instance is FireBurst)) return;
            if (delayTime > 0f)
            {
                delayTime = FlamesLaterSec;
                _ordered++;
                _ofOrders.Add(__instance);
            }
            else if (RefusedAttacks.Own < 0 && _ofOrders.Contains(__instance)) _came++;
        }

        private IEnumerator DashWithFlames()
        {
            Order("arm" + FlameDash);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(FlameDash);
            _restsAtThePress = true;
            yield return Within(LimitSec, () => Number(0) > 0f && _dashes > 0);
            yield return Wait(SettleSec + FlamesLaterSec);
            float ordered = Number(5), came = Number(6);
            bool isProof = Number(2) == 1f && Number(0) == 1f && _dashes == 1 && _full == 0 && ordered > 0f;
            Check(Flames, isProof && came == 0f && _ordered == 0, (isProof ? "" : "proves nothing, the guest's dash was no full one with fire, or the host's no plain one; ")
                + $"bursts of fire for later: {ordered} on the guest's screen, {came} of them came, {_ordered} on the host's; dashes {Number(0)} and {_dashes}, with everything {Number(2)} and {_full}");
        }

        private const string PlainPortals = "cold-dash-portals", Swoosh = "cold-dash-swoosh", PortalsHeard = "dashportalsheard", SwooshHeard = "dashswooshheard",
            Slash = "cold-dash-slash", SlashHeard = "dashslashheard", SlashThere = "the-slash", ClonesThere = "the-clones";
        private static readonly AccessTools.FieldRef<Player.ChaosCloneDash, ChaosDashAttack> SlashOf = AccessTools.FieldRefAccess<Player.ChaosCloneDash, ChaosDashAttack>("currentDA");

        private static bool IsHeardOrder(string order) => order == PortalsHeard || order == SwooshHeard || order == SlashHeard;

        // What stands there of a Chaos Clone Dash, beside its sounds.
        private static IEnumerable<string> Seen()
        {
            if (!(Wizard(Guest)?.assignedSkills[Dash] is Player.ChaosCloneDash dash)) yield break;
            var slash = SlashOf(dash);
            if (slash != null && slash.gameObject.activeInHierarchy) yield return SlashThere;
            if (SceneThings.All<ChaosClone>().Any(clone => clone.gameObject.activeInHierarchy)) yield return ClonesThere;
        }

        // stays: what the game plays in a plain one too. goes: what only a full one has.
        private IEnumerator DashHeard(Attempt attempt, string step, string order, string[] stays, string goes)
        {
            Order("arm" + order);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(order);
            _restsAtThePress = true;
            yield return Within(LimitSec, () => Number(0) > 0f && _dashes > 0);
            yield return Wait(SettleSec);
            string[] said = GuestSays().Split(' ');
            string[] left = said.Length > 7 ? said[5].Split('+') : new string[0], cut = said.Length > 7 ? said[6].Split('+') : new string[0];
            string? missed = Number(0) != 1f || _dashes != 1 ? $"not one dash on each screen but {Number(0)} and {_dashes}" : Number(2) != 1f ? "the guest's dash was a plain one already, it knew of the rest before its press"
                : _full != 0 ? "the host's dash was a full one" : stays.All(one => left.Contains(one) || cut.Contains(one)) ? null
                : $"not every sound could be heard as the word came: went on {string.Join(", ", left)}, broke off {string.Join(", ", cut)}";
            if (missed != null)
            {
                attempt.Miss(missed);
                yield break;
            }
            Check(step, stays.Count(one => left.Contains(one) && !cut.Contains(one)) == stays.Length && stays.Length > 0 && (goes == "" ? cut.All(one => one == "-") : cut.Contains(goes)),
                $"at the host's word went on: {string.Join(", ", left)}; broke off: {string.Join(", ", cut)}; dashes {Number(0)} and {_dashes}, with everything {Number(2)} and {_full}");
        }

        // Guest: what its screen plays from the order on, and which of it still plays right before and right after the host's word that the dash was a plain one.
        private static bool _listens;
        private static readonly List<KeyValuePair<string, AudioSource>> _sounds = new List<KeyValuePair<string, AudioSource>>();
        private static string[] _seen = new string[0];
        private static readonly List<string> _wentOn = new List<string>(), _brokeOff = new List<string>();

        private static void HearAll(string __0, AudioSource? __result)
        {
            if (_listens && __result != null) _sounds.Add(new KeyValuePair<string, AudioSource>(__0, __result));
        }

        private static void BeforeTheWord(int slot, bool wasPlain, out KeyValuePair<string, AudioSource>[]? __state)
        {
            if (!wasPlain && slot == Guest) _running?.WordOfTheGust();
            __state = _listens && wasPlain && slot == Guest ? _played : null;
        }

        private static void AfterTheWord(KeyValuePair<string, AudioSource>[]? __state)
        {
            if (__state == null) return;
            foreach (var one in __state) (one.Value.isPlaying ? _wentOn : _brokeOff).Add(one.Key);
            var left = Seen().ToArray();
            foreach (string one in _seen) (left.Contains(one) ? _wentOn : _brokeOff).Add(one);
        }

        // Before the first thing is taken back: the sound of an Air Channel ends with it, and that comes before the sounds of the dash itself (rehearsal 2026-12-31_19-48-10).
        private static KeyValuePair<string, AudioSource>[] _played = new KeyValuePair<string, AudioSource>[0];

        private static void BeforeAnythingGoes()
        {
            if (!_listens) return;
            _seen = Seen().ToArray();
            _played = _sounds.Where(one => one.Value != null && one.Value.isPlaying).ToArray();
        }

        private static string Names(List<string> sounds) => sounds.Count == 0 ? "-" : string.Join("+", sounds.ToArray());

        private const string Portals = "refused-dash-portal", ChaosDash = "ChaosDash", PortalDash = "dashportal", Portal = "ChaosPortal";
        private const float GoneWithinSec = 0.1f; // it is seen for about half a second by itself
        private const int FramesOfTheWord = 2; // however long they are
        private static bool _holdsPress; // host
        private int _portals; // frames with one before the blow
        private float _struckAt, _portalAfter;
        private int _struckFrame, _framesAfter;
        private static RefusedColdProof? _running;
        private bool _endsDash, _ended, _endHeard; // guest and friend: the dash comes to its end in the very frame of the word
        private AudioSource? _teleport;
        private bool _opened;

        // Guest and friend: on 2026-12-31 the dash was over 1 ms after the word, and its second portal opened with its sound. Here that end is brought about. The blow has mostly ended the dash
        // already as the word comes, with a second portal of its own; then the wizard is in the dash once more for that moment only.
        private static void EndTheDash(int slot, bool wasPlain)
        {
            if (_running == null || !_running._endsDash || slot != Guest || wasPlain) return;
            var wizard = Wizard(slot);
            var now = wizard.fsm.currentState;
            var dash = wizard.assignedSkills.OfType<Player.ChaosDashState>().FirstOrDefault();
            if (dash == null) return;
            _running._endsDash = false;
            Diagnostics.SyncRecorder.StepApart("the dash that the host refused comes to its end once more on this screen, in the frame of the host's word");
            _running._teleport = null;
            _running._opened = false;
            AccessTools.Method(typeof(RefusedAttacks), "OwnBegins").Invoke(null, new object[] { wizard });
            wizard.fsm.currentState = dash;
            AccessTools.Method(typeof(Player.ChaosDashState), "DashFinished").Invoke(dash, null);
            wizard.fsm.currentState = now;
            AccessTools.Method(typeof(RefusedAttacks), "OwnEnds").Invoke(null, null);
            _running._ended = _running._opened;
            _running._endHeard = _running._teleport != null && _running._teleport.isPlaying; // the game plays no second one so soon after another
        }

        private static void PortalOpens(AnimEffect __instance)
        {
            if (_running != null && __instance.name.StartsWith(Portal, StringComparison.Ordinal)) _running._opened = true;
        }

        private static void HearTeleport(string __0, AudioSource? __result)
        {
            if (_running != null && __0 == "Teleport") _running._teleport = __result;
        }

        // Host: the guest's press waits until the blow has come.
        private static bool MeetsNoPress() => !_holdsPress;

        private IEnumerator DashWithPortal()
        {
            int sees = _withFriend ? Third : Guest;
            Order("arm" + PortalDash);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready" && GuestSays(sees) == "ready");
            _holdsPress = true;
            SyncRecorder.PressHeld(Guest, true);
            Order(PortalDash);
            yield return Within(LimitSec, () => Number(5) > 0f && Number(5, sees) > 0f);
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "RefusedPortal", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
            _holdsPress = false;
            SyncRecorder.PressHeld(Guest, false);
            yield return Wait(SettleSec);
            float before = Number(5, sees), struck = Number(6, sees), after = Number(7, sees);
            bool isProof = Number(0) == 1f && Number(0, sees) == 1f && _dashes == 0 && before > 0f && struck == 1f && Number(9, sees) == 1f;
            Check(Portals, isProof && Number(10, sees) == 0f && (after <= GoneWithinSec || Number(8, sees) <= FramesOfTheWord), (isProof ? "" : "nothing was tested, the dash was not one that only the guests saw, with a portal before the blow and its end in the frame of the word; ")
                + $"dashes: {Number(0)} on the guest's screen, {Number(0, sees)} on the one that is asked, {_dashes} on the host's; the portal was there in {before} frames before the blow and for {after:F2} s and {Number(8, sees)} frames after it, the blow showed={struck}, the end came with the word={Number(9, sees)} and its sound was heard={Number(10, sees)}");
        }

        private const string Circles = "refused-nova-circle", ShockNovaId = "UseShockNova", NovaCast = "nova";
        private const int Nova = 2; // the arcana's place: the Fireball keeps its own
        private const float NovaHeldSec = 1.5f; // until the blow: let go sooner, it goes off
        private int _novas, _circles, _circlesAfter; // the last two: frames with a circle before the nova was taken back, and from that on
        private int _novasBack, _wordFrame;

        private IEnumerator NovaWithCircle(Attempt attempt)
        {
            int sees = _withFriend ? Third : Guest;
            Order("arm" + NovaCast);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready" && GuestSays(sees) == "ready");
            _holdsPress = true;
            SyncRecorder.PressHeld(Guest, true);
            Order(NovaCast);
            yield return Within(LimitSec, () => Number(5) > 0f && Number(5, sees) > 0f);
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "RefusedNova", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
            _holdsPress = false;
            SyncRecorder.PressHeld(Guest, false);
            yield return Wait(SettleSec);
            float before = Number(5, sees), struck = Number(6, sees), back = Number(7, sees), after = Number(8, sees);
            string detail = $"casts: {Number(0)} on the guest's screen, {Number(0, sees)} on the one that is asked, {_novas} on the host's; the circle was there in {before} frames before the nova was taken back "
                + $"and in {after} from then on; the blow had shown by then={struck}, novas taken back: {back}";
            // The word before the blow: the nova still has its circle then, which goes with it in any case.
            string? missed = _novas != 0 ? "the host's wizard cast it too" : Number(0, sees) != 1f ? "not one cast there" : before <= 0f ? "no circle was there before the blow" : struck != 1f ? "the blow did not show before the word" : null;
            if (missed != null)
            {
                attempt.Miss(missed + ". " + detail);
                yield break;
            }
            Check(Circles, back == 1f && after == 0f, detail);
        }

        private const string Fields = "refused-drop-field", ThunderDropId = "UseThunderDrop", DropCast = "drop", Lightning = "LightningField";
        private const float LeapsSec = 0.06f; // of 0.25 s: the blow shows in the middle of the leap
        private float _leaptAt;

        private IEnumerator DropWithField(Attempt attempt)
        {
            Order("arm" + DropCast);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(DropCast);
            yield return Within(LimitSec, () => Number(1) == 1f);
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "RefusedDrop", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
            yield return Within(LimitSec, () => Number(0) > 0f);
            yield return Wait(SettleSec);
            float after = Number(5);
            string detail = $"casts: {Number(0)} on the guest's screen, {_novas} on the host's; the blow was there as it leapt={Number(2)}; the field was seen in {Number(3)} frames before the word, as it came={Number(4)}, and in {after} frames after it";
            string? missed = _novas != 0 ? "the host's wizard cast it too" : Number(0) != 1f ? "not one cast on the guest's screen" : Number(2) != 1f ? "the blow did not come in the leap" : Number(4) != 1f ? "no field was seen as the word came" : null;
            if (missed != null)
            {
                attempt.Miss(missed + ". " + detail);
                yield break;
            }
            Check(Fields, after == 0f, detail);
        }

        private static bool SeesAField() => SceneThings.All<ParticleEffect>().Any(one => one.name.StartsWith(Lightning, StringComparison.Ordinal) && one.GetComponentsInChildren<ParticleSystem>().Any(p => p.particleCount > 0));

        private const string Hums = "held-nova-hums", HeldNova = "novaheld";
        private bool _hums, _hummed; // now, and in the last frame before the nova was taken back
        private int _cutBefore, _wipedBefore;

        private IEnumerator NovaHeldThere(Attempt attempt)
        {
            int sees = _withFriend ? Third : Guest;
            Order("arm" + HeldNova);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready" && GuestSays(sees) == "ready");
            Order(HeldNova);
            yield return Within(LimitSec, () => _novas > 0 && Number(5) > 0f && Number(5, sees) > 0f && Number(1, sees) > 0f);
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            bool isHeld = wizard.fsm.currentState is Player.UseShockNova nova && !nova.skillExecuted;
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "HeldNova", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
            yield return Wait(SettleSec);
            float back = Number(7, sees), hummed = Number(2, sees), cut = Number(3, sees), wiped = Number(9, sees);
            string detail = $"casts: {Number(0, sees)} on the screen that is asked, {_novas} on the host's, still held there at the blow={isHeld}; novas taken back: {back}, heard just before={hummed}; "
                + $"sounds cut off: {cut}, circles and other looks taken away: {wiped}";
            string? missed = _novas != 1 || Number(0, sees) != 1f ? "not one cast on each screen" : !isHeld ? "the host's had gone off" : hummed != 1f ? "no hum was heard as the nova was taken back" : null;
            if (missed != null)
            {
                attempt.Miss(missed + ". " + detail);
                yield break;
            }
            Check(Hums, back == 1f && cut == 0f && wiped == 0f, detail);
        }

        // Guest and friend: every frame, after the host's words of it.
        private void WatchCircle(Player wizard)
        {
            if (_struckAt == 0f && wizard.fsm.currentStateName == "Hurt") _struckAt = Time.unscaledTime;
            if (_wordFrame == 0 && RefusedThings.TakenBack[Guest] > _novasBack)
            {
                _wordFrame = Time.frameCount;
                _struckByTheWord = _struckAt > 0f;
            }
            if (_wordFrame == 0) _hummed = _hums;
            _hums = RefusedSounds.HearsANova;
            if (!SceneThings.All<CastingCircle>().Any(one => one.gameObject.activeInHierarchy)) return;
            if (_wordFrame == 0) _circles++;
            else _circlesAfter++;
        }

        private bool _struckByTheWord;

        // Guest and friend: every frame.
        private void WatchPortal(Player wizard)
        {
            bool isThere = SceneThings.All<AnimEffect>().Any(one => one.name.StartsWith(Portal, StringComparison.Ordinal) && one.gameObject.activeInHierarchy);
            if (_struckAt == 0f && wizard.fsm.currentStateName == "Hurt")
            {
                _struckAt = Time.unscaledTime;
                _struckFrame = Time.frameCount;
            }
            if (!isThere) return;
            if (_struckAt == 0f) _portals++;
            else
            {
                _portalAfter = Time.unscaledTime - _struckAt;
                _framesAfter = Time.frameCount - _struckFrame;
            }
        }

        private const string Gusts = "refused-dash-gust", IceDash = "IceDash", GustDash = "dashgust";
        private bool _keepsBlow, _blowCame, _gustAtWord; // guest: until its dash begins; the blow was here by then; the gust was still seen as the word came
        private int _gusts, _gustsAfter, _gustWord; // guest: frames with a gust before the word and after it, and the frame of the word

        private IEnumerator DashWithGust(Attempt attempt)
        {
            Order("arm" + GustDash);
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(GustDash);
            yield return Within(LimitSec, () => Number(5) == 1f);
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo { entity = by, skillID = "RefusedGust", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position }, by);
            yield return Within(LimitSec, () => Number(0) > 0f);
            yield return Wait(SettleSec);
            float after = Number(9);
            string detail = $"dashes: {Number(0)} on the guest's screen, {_dashes} on the host's, with everything: {Number(2)}; the blow was there as the dash began={Number(6)}; the gust was seen in {Number(7)} frames before the word, "
                + $"as it came={Number(8)}, and in {after} frames after it";
            string? missed = _dashes != 0 ? "the host's wizard dashed too" : Number(0) != 1f ? "not one dash on the guest's screen" : Number(2) != 0f ? "the guest's was a full one, which has no gust"
                : Number(6) != 1f ? "the blow did not come in the picture of the dash" : Number(8) != 1f ? "no gust was seen as the word came" : null;
            if (missed != null)
            {
                attempt.Miss(missed + ". " + detail);
                yield break;
            }
            Check(Gusts, after == 0f, detail);
        }

        private bool SeesIt() => _button == Dash ? SeesAGust() : SeesAField();
        private static bool SeesAGust() => SceneThings.All<DashAirBurst>().Any(one => one.gameObject.activeInHierarchy);

        // Guest: right before anything is taken back.
        private void WordOfTheGust()
        {
            if (_gustWord != 0 || (_button == Dash ? _dashes : _leaptAt > 0f ? 1 : 0) == 0) return;
            _gustWord = Time.frameCount;
            _gustAtWord = SeesIt();
        }

        // Guest: every frame.
        private void WatchGust()
        {
            if (Time.frameCount == _gustWord || !SeesIt()) return;
            if (_gustWord == 0) _gusts++;
            else _gustsAfter++;
        }

        private IEnumerator DashLater(bool together)
        {
            string name = together ? Both : Held;
            Order("armdash");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(together ? BothPressed : HeldAlong);
            yield return Within(LimitSec, () => Number(0) > 0f && _dashes > 0);
            yield return Wait(SettleSec);
            float rest = PlayerStateSync.ColdRest(Wizard(Guest), Dash), there = Number(1);
            bool pressSaidSo = NetManager.WasPlainThere(Guest, Dash);
            string detail = $"dashes: {Number(0)} on the guest's screen, {_dashes} on the host's, with everything: {Number(2)} and {_full}; the arcana rests {there:F2} s there and {rest:F2} s here; the guest says \"{GuestSays()}\"";
            Check(name, !pressSaidSo && Number(2) == 0f && _dashes > 0 && Number(0) == _dashes && _full == 0 && rest <= 0f && there == 0f,
                (pressSaidSo ? "proves nothing, the press said it; " : Number(2) != 0f ? "proves nothing, the guest's was a full one; " : "") + detail);
        }

        private IEnumerator DashAgain()
        {
            Order("armdash");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order(Twice);
            _restsAtThePress = true;
            yield return Within(LimitSec, () => Number(0) > 1f && _dashes > 1);
            yield return Wait(SettleSec);
            float rest = PlayerStateSync.ColdRest(Wizard(Guest), Dash), there = Number(1);
            bool isProof = Number(0) == 2f && Number(2) == 2f && _dashes == 2 && _full == 0;
            Check(Again, isProof && rest > 1f && Mathf.Abs(rest - there) <= SameSec, (isProof ? "" : "not two dashes that were full ones there and plain ones here; ")
                + $"dashes: {Number(0)} on the guest's screen, {_dashes} on the host's, with everything: {Number(2)} and {_full}; the arcana rests {there:F2} s there and {rest:F2} s here; the guest says \"{GuestSays()}\"");
        }

        private IEnumerator DashOfAFriend()
        {
            Order("armdash");
            yield return Within(LimitSec, () => HostSays("ready") && GuestSays() == "ready" && GuestSays(Third) == "ready");
            Order(ByFriend);
            yield return Within(LimitSec, () => Number(0) > 0f && _dashes > 0 && Number(0, Third) > 0f);
            yield return Wait(SettleSec);
            bool isProof = Number(0) == 1f && Number(2) == 1f && _dashes == 1 && _full == 1 && Number(3, Third) == 1f;
            Check(Friends, isProof && Number(0, Third) == 1f && Number(2, Third) == 1f, (isProof ? "" : "proves nothing, it was no full dash on both of the first screens, or the copy had its charge; ")
                + $"dashes: {Number(0)} on the guest's screen, {_dashes} on the host's, {Number(0, Third)} of the copy, with everything: {Number(2)}, {_full} and {Number(2, Third)}; the third screen says \"{GuestSays(Third)}\"");
        }

        /// <summary>This arcana rests for so long, also one with charges: none is left. Every test that wants a resting arcana asks here.</summary>
        internal static void Rest(Player.SkillState arcana, float sec)
        {
            var cooldown = arcana.cooldownRef;
            cooldown.Reset();
            cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(sec, false, 0f, 0, 0); // as CooldownManager.StartCooldownTimer
            cooldown.IsCharging = true;
            if (!arcana.isChargeSkill) return;
            cooldown.chargeCount = 0;
            PlayerStateSync.CountMissing(arcana.parent, arcana);
        }

        // Host: the guest's press is here, and its dash begins now. The game asks the clock a moment later. Put to rest with the order, the word of it was a race with that order: it came to the
        // guest before its press, which then was a plain dash there too, in 3 of 10 laps (2026-12-31_21-20-40 and 21-21-51).
        private static bool _restsAtThePress;

        private static void RestAtThePress(Player.BaseDashState __instance)
        {
            var wizard = _restsAtThePress ? Wizard(Guest) : null;
            if (wizard == null || !ReferenceEquals(__instance, wizard.assignedSkills[Dash])) return;
            _restsAtThePress = false;
            Rest(__instance, DashRestSec);
        }

        // Guest, or the third player's copy of it: the host has a charge and gives it back here after 0.15 s. Until the dash has begun there is none.
        // The other way round for the second dash of cold-dash-again: there the host has none.
        private void KeepCold()
        {
            if (!_keepsCold && !_keepsReady) return; // the input is asked for from the title screen on, where the game has no wizards yet
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            var cooldown = wizard.assignedSkills[Dash].cooldownRef;
            if (_keepsCold && _dashes == 0)
            {
                cooldown.chargeCount = 0;
                _wasCold = !cooldown.Ready;
            }
            if (!_keepsReady || _dashes != 1 || wizard.fsm.currentState is Player.BaseDashState || cooldown.Ready && !cooldown.IsCharging) return;
            cooldown.Reset();
            cooldown.chargeCount = Mathf.Max(cooldown.chargeCount, 1);
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // "<casts> <s that it rests> <dashes with everything> <1 = had no charge before> <free or the state>", for refused-doves "<casts> <doves> <doves without a name> <free or busy>".
        // How many there are is not asked: the friend's step brought one more, and refused-doves, joined with it, was read as if nobody had cast (refused-cold 2026-12-30_06-33-06).
        private int Casts() => (int)Number(0);

        private float Number(int which, int whose = Guest)
        {
            string[] said = GuestSays(whose).Split(' ');
            return said.Length > which + 1 && float.TryParse(said[which], NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : which == 0 ? 0f : -1f;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill =>
                {
                    if (ReferenceEquals(skill, wizard.assignedSkills[Fireball])) _here++;
                    if (ReferenceEquals(skill, wizard.assignedSkills[Nova]))
                    {
                        _novas++;
                        _leaptAt = Time.unscaledTime;
                    }
                    if (!ReferenceEquals(skill, wizard.assignedSkills[Dash])) return;
                    _dashes++;
                    if (_keepsBlow)
                    {
                        _keepsBlow = false;
                        _blowCame = WizardHitSync.KeptBack > 0;
                        WizardHitSync.HoldUntil = 0; // it shows later in this very frame
                    }
                    if (skill is Player.BaseDashState dash && dash.cooldownReady) _full++;
                };
            }
            bool ofDash = order[1].Contains("dash");
            bool ofDoves = order[1].Contains("doves");
            bool ofNova = order[1].Contains(NovaCast);
            bool ofDrop = order[1].Contains(DropCast);
            int button = ofDash ? Dash : ofNova || ofDrop ? Nova : Fireball;
            var arcana = wizard.assignedSkills[button];
            if (order[1].StartsWith("arm", StringComparison.Ordinal))
            {
                string wears = order[1] == "arm" + ArrowDash ? Channel : order[1] == "arm" + FlameDash ? ShieldDash : order[1] == "arm" + PortalDash || order[1] == "arm" + PortalsHeard ? ChaosDash : order[1] == "arm" + SwooshHeard ? "Dash" : order[1] == "arm" + SlashHeard ? "ChaosCloneDash" : order[1] == "arm" + GustDash ? IceDash : ofNova ? ShockNovaId : ofDrop ? ThunderDropId : "";
                if (isNew)
                {
                    _keepsBlow = false;
                    WizardHitSync.HoldUntil = 0; // of a try that was missed
                    _keepsCold = _keepsReady = _restsAtThePress = false;
                    if (wears != "" && InputCapture.LocalSlot == Guest)
                    {
                        var hand = wizard.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                        Wardrobe.Put(hand, button, new RunArcana { Id = wears });
                        PlayerConfigSync.GiveArcana(wizard, hand, PlayerConfigSync.ArcanaOf(wizard.stockSkill));
                        PlayerConfigSync.Hurry();
                        arcana = wizard.assignedSkills[button];
                    }
                    arcana.cooldownRef.Reset();
                    if (ofDash) wizard.assignedSkills[Fireball].cooldownRef.Reset();
                    // It brings two doves as it comes, too.
                    if (ofDoves && !wizard.inventory.itemDict.ContainsKey(Relic)) wizard.inventory.AddItem(Relic, false, true);
                }
                if (ofDoves && wizard.inventory.itemDict.TryGetValue(Relic, out var relic) && relic is MagicianHat hat) Chance(hat) = 1f;
                else if (ofDoves) return;
                if (wears != "" && arcana.skillID != wears) return;
                if (IsFree(wizard) && arcana.IsReady() && Nameless == 0) Answer(order, "ready");
                return;
            }
            if (isNew)
            {
                _here = _dashes = _full = 0;
                _novas = _circles = _circlesAfter = _wordFrame = 0;
                _struckByTheWord = false;
                _novasBack = RefusedThings.TakenBack[Guest];
                _hums = _hummed = false;
                _cutBefore = RefusedSounds.EndedWithThings;
                _wipedBefore = RefusedLooks.Ended;
                _dovesBefore = _doves.Count;
                _arrows = 0;
                _ofArrows.Clear();
                _watchesFlames = order[1] == FlameDash;
                _ordered = _came = 0;
                _listens = IsHeardOrder(order[1]);
                _seen = new string[0];
                _sounds.Clear();
                _wentOn.Clear();
                _brokeOff.Clear();
                _portals = 0;
                _struckAt = _portalAfter = 0f;
                _framesAfter = 0;
                _ended = _endHeard = false;
                _endsDash = order[1] == "arm" + PortalDash || order[1] == PortalDash;
                _ofOrders.Clear();
                _blowCame = _gustAtWord = false;
                _gusts = _gustsAfter = _gustWord = 0;
                _backBefore = LateShots.TakenBack[Guest];
                _button = button;
                bool isGuest = InputCapture.LocalSlot == Guest;
                _keepsCold = !Test.IsHostRole && (order[1] == ByFriend ? !isGuest : ofDash && order[1] != "dash" && order[1] != ArrowDash && order[1] != FlameDash && order[1] != PortalDash && !IsHeardOrder(order[1]) && order[1] != Twice);
                _keepsBlow = isGuest && (order[1] == GustDash || order[1] == DropCast);
                _leaptAt = 0f;
                if (_keepsBlow) WizardHitSync.HoldUntil = int.MaxValue;
                _keepsReady = isGuest && order[1] == Twice;
                _wasCold = false;
                if (_keepsCold) Rest(arcana, DashRestSec);
                _along = order[1] == BothPressed || order[1] == HeldAlong || order[1] == Twice ? order[1] : "";
                _step = 0;
                _press = isGuest;
            }
            KeepCold();
            if (Test.IsHostRole) return;
            if (order[1] == PortalDash) WatchPortal(wizard);
            if (order[1] == GustDash) WatchGust();
            if (ofDrop)
            {
                if (_keepsBlow && _leaptAt > 0f && Time.unscaledTime - _leaptAt >= LeapsSec)
                {
                    _keepsBlow = false;
                    _blowCame = WizardHitSync.KeptBack > 0;
                    WizardHitSync.HoldUntil = 0;
                }
                WatchGust();
                Answer(order, $"{_novas} {(WizardHitSync.HoldUntil > 0 ? 1 : 0)} {(_blowCame ? 1 : 0)} {_gusts} {(_gustAtWord ? 1 : 0)} {_gustsAfter} end");
                return;
            }
            if (ofNova)
            {
                WatchCircle(wizard);
                Answer(order, $"{_novas} {(_hums ? 1 : 0)} {(_hummed ? 1 : 0)} {RefusedSounds.EndedWithThings - _cutBefore} {(IsFree(wizard) ? "free" : "busy")} {_circles} {(_struckByTheWord ? 1 : 0)} {RefusedThings.TakenBack[Guest] - _novasBack} {_circlesAfter} {RefusedLooks.Ended - _wipedBefore} end");
                return;
            }
            if (ofDoves)
            {
                Answer(order, $"{_here} {_doves.Count - _dovesBefore} {Nameless} {(IsFree(wizard) ? "free" : "busy")}");
                return;
            }
            Answer(order, $"{(ofDash ? _dashes : _here)} {PlayerStateSync.ColdRest(wizard, button).ToString("F2", CultureInfo.InvariantCulture)} {_full} {(_wasCold ? 1 : 0)} {(IsFree(wizard) ? "free" : wizard.fsm.currentStateName)}"
                + (order[1] == GustDash ? $" {(WizardHitSync.HoldUntil > 0 ? 1 : 0)} {(_blowCame ? 1 : 0)} {_gusts} {(_gustAtWord ? 1 : 0)} {_gustsAfter} end" : order[1] == ArrowDash ? $" {_arrows} {ArrowsBack()} {ArrowsHere()} end" : order[1] == FlameDash ? $" {_ordered} {_came} end" : IsHeardOrder(order[1]) ? $" {Names(_wentOn)} {Names(_brokeOff)} end" : order[1] == PortalDash ? $" {_portals} {(_struckAt > 0f ? 1 : 0)} {_portalAfter.ToString("F2", CultureInfo.InvariantCulture)} {_framesAfter} {(_ended ? 1 : 0)} {(_endHeard ? 1 : 0)} end" : ""));
        }

        private InputState Poll()
        {
            var state = new InputState();
            KeepCold();
            if (_along != "") return PollAlong(state);
            string button = "Skill" + _button;
            if (_down)
            {
                _down = Time.unscaledTime < _releaseAt && !(_button == Nova && _struckAt > 0f);
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (_keepsBlow && WizardHitSync.KeptBack == 0) return state;
            if (!_press || Wizard(0) == null || Own == null || !IsFree(Own) || _button == Fireball && PlayerStateSync.ColdRest(Own, Fireball) > 0f) return state;
            _press = false;
            state.AimVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right; // not at the host
            if (_button == Dash) state.MoveVector = state.AimVector;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _releaseAt = Time.unscaledTime + (_button == Nova && Own.assignedSkills[Nova].skillID == ShockNovaId ? NovaHeldSec : TapSec);
            return state;
        }

        // The other arcana goes down, with the dash or a little before it. That one goes up again, and the dash stays down until it has begun.
        private InputState PollAlong(InputState state)
        {
            if (_along == Twice) return PollTwice(state);
            string other = "Skill" + (_along == BothPressed ? 0 : Fireball), dash = "Skill" + Dash;
            if (_step == 0)
            {
                if (!_press || Wizard(0) == null || Own == null || !IsFree(Own)) return state;
                _press = false;
                _step = 1;
                _castAt = Time.unscaledTime;
                state.PressedButtons.Add(other);
                state.HeldButtons.Add(other);
                if (_along == BothPressed)
                {
                    _step = 2;
                    state.PressedButtons.Add(dash);
                    state.HeldButtons.Add(dash);
                }
            }
            else if (_step == 1)
            {
                state.HeldButtons.Add(other);
                if (Time.unscaledTime - _castAt >= AfterSec)
                {
                    _step = 2;
                    state.PressedButtons.Add(dash);
                    state.HeldButtons.Add(dash);
                }
            }
            else if (_step == 2)
            {
                _step = 3;
                state.ReleasedButtons.Add(other);
                state.HeldButtons.Add(dash);
            }
            else if (_step == 3)
            {
                bool isDone = _dashes > 0 || Time.unscaledTime - _castAt > HoldsSec;
                if (isDone) _step = 4;
                (isDone ? state.ReleasedButtons : state.HeldButtons).Add(dash);
            }
            if (Own != null && Wizard(0) != null) state.AimVector = state.MoveVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right;
            return state;
        }

        // The dash stays down. As the first is over, the Fireball goes down until it is cast; the wizard leaves it for the dash again.
        private InputState PollTwice(InputState state)
        {
            string other = "Skill" + Fireball, dash = "Skill" + Dash;
            if (Own == null || Wizard(0) == null || _step == 0 && (!_press || !IsFree(Own))) return state;
            state.AimVector = state.MoveVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right;
            if (_step == 0)
            {
                _press = false;
                _castAt = Time.unscaledTime;
                state.PressedButtons.Add(dash);
            }
            if (_step == 4) return state;
            bool isDone = _dashes > 1 || Time.unscaledTime - _castAt > 2f * HoldsSec;
            (isDone ? state.ReleasedButtons : state.HeldButtons).Add(dash);
            if (_step == 2 && (isDone || _here > 0))
            {
                state.ReleasedButtons.Add(other);
                _step = 3;
            }
            else if (_step == 2) state.HeldButtons.Add(other);
            else if (_step == 1 && !isDone && _dashes == 1 && IsFree(Own))
            {
                state.PressedButtons.Add(other);
                state.HeldButtons.Add(other);
                _step = 2;
            }
            if (_step == 0) _step = 1;
            if (isDone) _step = 4;
            return state;
        }

        protected override void Judge(bool isHost) { } // each step says so itself
    }
}
#endif
