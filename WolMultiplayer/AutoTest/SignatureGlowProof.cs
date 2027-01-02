#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // signature-glow          in the hub
    // signature-glow-versus   in the arena
    // A wizard whose signature is ready glows, also after it was hidden for a moment, as a portal inside a floor and a Chaos Dash do. The game
    // itself asks for a meter that is exactly full, and a ready one runs down.
    //   glows-again-*     with a ready signature and a meter that is not full any more every screen hides all wizards and shows them again:
    //                     aura and trail are there for each of them
    //   stays-dark-*      the same with an empty meter: they are not
    //   stays-charged-alike   in the hub: both wizards carry WaveDamageUp, by which one use of the signature in four leaves it charged, and use it
    //                         sixteen times each. Every screen writes down at once what became of the meter: the same, and both things happened
    //   spent-once-guest      three times the guest's game forgets what the host has said of the meters, as it does with a new wizard, in the very frame in which its wizard uses
    //                         the signature. The host's news that still call the meter full come after that, and the signature does not look ready once more
    //   refused-in-silence-guest   three times the guest's wizard uses its signature and hears one frame later that the host refused it, as with a fast connection. The slow motion ends, and
    //                         nothing is heard of a signature that has run out. Without the fix: in SignatureSlowMo.Refused, leave out SeesSpentMeter: it fails, one sound for each
    //   heavy-of-placebo      in the arena: the guest's wizard carries DoctorPlacebo, whose blows are all critical, and strikes the host's. The guest
    //                         has shown its own blow already, and hears the heavy sound once, by the host's word
    //   unseen-blow-hides-none   in the arena, after that: a blow of the guest's touches the host's wizard without sound and spark there, as a fire ball
    //                         does that has just met another one, and the host's counts one that has both. The guest hears it
    //   slow-motion-whole-*   every screen starts the slow motion of a signature alone, and then one 34 ms after another, three times each: the second one lasts as long
    //                     as one alone. Without the fix: in SignatureSlowMo.cs, begin FreezeBegins with "return;". Expected then: they fail.
    //   greets-one-filled-anew    both signatures run out in one moment on both screens, and the host's are full again a tenth of a second later: every screen shows the flash of both, three times.
    //                     Without the fix: in SpentMeter.LeftAside, do nothing. Expected then: it fails, fewer on the guest
    //   filled-before-the-relic   the host's meters are full as both wizards get DamageUpNoOverdrive, with which the game takes no charge. The guest hears of the relic first and of the
    //                     full meter then, and has both signatures ready all the same; and it runs out there when the host's does (soak-coop-3p 2026-12-30_16-33-58, 1427.3 s)
    // Without the fix: in OwnActionPrediction.SetMeter, always set OverdriveProgress: filled-before-the-relic fails.
    // Without the fix: in OwnActionPrediction.AfterSignature, leave out _meters[slot].Used(): spent-once-guest fails.
    // Without the fix: in WizardHitSync.WasShown, leave out info.showDamageEffect: unseen-blow-hides-none fails.
    // Without the fix: in RelicChance.cs, leave out the transpiler of HandleOverdrive: stays-charged-alike fails. In WizardHitSync.Describe, let
    // critical be given.isCritical: heavy-of-placebo fails, the guest hears none.
    //
    // Without the fix: in HudShapePatch.cs, ShowPostfix, begin with "return;". Expected then: glows-again-* fail for every wizard.
    [Scenario("signature-glow")]
    [Scenario("signature-glow-versus")]
    internal sealed class SignatureGlowProof : SweepSession, IAutoTestScenario
    {
        private const float LimitSec = 15f, HiddenSec = 0.4f, RestSec = 1f;
        private const float RunDown = 90f; // of 100: ready, and no longer full

        private float _hiddenAt;
        private bool _hidden, _before;
        private const int Button = 3, Uses = 16; // the signature of the loadout that the test save gives everybody
        private const float TapSec = 0.1f;
        private readonly CastId[] _castBefore = new CastId[2];
        private readonly string[] _became = { "", "" }; // both screens: of the meters of both wizards, one letter for each use
        private string _guestBecame = "", _heavy = "", _plain = "";
        private static int _heavies, _plains;
        private const int SpentTries = 3;
        private const float PastSec = 3f; // the ready signature runs down for longer
        private const float SpentWatchSec = 1f; // it was ready again for 0.6 s
        private static bool _forgets, _spentHere, _toldFull, _readyAgain;
        private static float _spentAt;
        private const string RanOut = "PlayerOverdriveExpire";
        private const float QuietSec = 0.5f;
        private static bool _refuses, _endedSlow;
        private static int _refuseAfter = -1, _slowAgainAfter = -1, _ranOut;
        private static float _refusedAt = -1f;
        private int _refusals, _loud;
        private int _triesTold, _triesBack;
        private int _uses;
        private bool _tap, _held;
        private float _releaseAt;
        private bool _secondDue;
        private float _slowLast;

        private const int SlowTries = 3;
        private const float SecondAfterSec = 0.034f, SlowRestSec = 0.3f, SlowOffSec = 0.06f; // the recording: 0.10 s too long, 0.20 s too short
        private readonly List<float> _alone = new List<float>(), _second = new List<float>();
        private readonly string[] _slow = { "", "" };
        private float _slowFrom = -1f, _slowNext;
        private bool _slowTwice;

        private readonly string[] _glow = { "", "" }, _dark = { "", "" }; // by screen

        public SignatureGlowProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true; // the guest carries a relic that the host did not give
            _forgets = _spentHere = _toldFull = _readyAgain = _refuses = _endedSlow = false;
            _refuseAfter = _slowAgainAfter = -1;
            _refusedAt = -1f;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.HandleOverdrive)),
                prefix: new HarmonyMethod(typeof(SignatureGlowProof), nameof(HearsOfTheRefusal)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), postfix: new HarmonyMethod(typeof(SignatureGlowProof), nameof(HeardItRunOut)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.HandleOverdrive)),
                prefix: new HarmonyMethod(typeof(SignatureGlowProof), nameof(ForgetsAsItUses)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OwnActionPrediction), "ApplyCharge"), prefix: new HarmonyMethod(typeof(SignatureGlowProof), nameof(News)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OverdriveEffects), nameof(OverdriveEffects.Burst)), postfix: new HarmonyMethod(typeof(SignatureGlowProof), nameof(Flashed)));
            if (Versus) F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayWithDistAndSPR)), postfix: new HarmonyMethod(typeof(SignatureGlowProof), nameof(Heard)));
        }

        private static void ForgetsAsItUses(Player __instance)
        {
            if (!_forgets || __instance.playerID != NetManager.OwnSlot || !OwnActionPrediction.HasSignature(__instance) || !__instance.inputDevice.GetButton("Skill" + Button)) return;
            _forgets = false;
            _spentHere = true;
            _spentAt = Time.unscaledTime;
            OwnActionPrediction.Forget();
        }

        // Guest: the look in which its wizard uses the signature, and the one after it.
        private static void HearsOfTheRefusal(Player __instance)
        {
            if (__instance.playerID != NetManager.OwnSlot) return;
            if (_refuses && OwnActionPrediction.HasSignature(__instance) && __instance.inputDevice.GetButton("Skill" + Button))
            {
                _refuses = false;
                _refuseAfter = Time.frameCount;
            }
            // The host never refused it: its wizard casts on in slow motion, and so does this one after the look at the meter that is judged here.
            if (_slowAgainAfter >= 0 && Time.frameCount > _slowAgainAfter)
            {
                _slowAgainAfter = -1;
                TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
            }
            if (_refuseAfter < 0 || Time.frameCount <= _refuseAfter) return;
            _refuseAfter = -1;
            _refusedAt = Time.unscaledTime;
            bool slow = Time.timeScale < 1f;
            SignatureSlowMo.Refused(NetManager.OwnSlot, Button, AttackDice.LastPress(NetManager.OwnSlot, Button));
            _endedSlow = slow && Time.timeScale >= 1f;
            _slowAgainAfter = Time.frameCount + 1;
        }

        private static void HeardItRunOut(string __0)
        {
            if (__0 == RanOut && _refusedAt >= 0f) _ranOut++;
        }

        private static void News(int slot, PlayerRow host)
        {
            if (_spentHere && slot == NetManager.OwnSlot && host.Charged) _toldFull = true;
        }

        // A postfix runs for a sound that the mod has left out too.
        private static void Heard(string __0, bool __runOriginal)
        {
            if (!__runOriginal) return;
            if (__0 == HitEffects.CriticalSound) _heavies++;
            else if (__0.StartsWith("Impact", StringComparison.Ordinal)) _plains++;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            Order("arm");
            Fill(100f);
            yield return Until("ready", LimitSec, () => Both(slot => Wizard(slot).overdriveReady));
            Fill(RunDown);
            Order("ready");
            yield return Until("ready-on-the-guest", LimitSec, () => GuestSays() == "yes");
            Order("glow");
            yield return Within(LimitSec, () => _glow[0] != "" && GuestSays() != "");
            _glow[1] = GuestSays();

            Fill(0f);
            yield return Until("spent", LimitSec, () => Both(slot => !Wizard(slot).overdriveReady));
            Order("arm");
            Order("spent");
            yield return Until("spent-on-the-guest", LimitSec, () => GuestSays() == "yes");
            Order("dark");
            yield return Within(LimitSec, () => _dark[0] != "" && GuestSays() != "");
            _dark[1] = GuestSays();
            Order("slow");
            yield return Within(30f, () => _slow[0] != "" && GuestSays() != "");
            _slow[1] = GuestSays();
            yield return SpentOnce();
            yield return RefusedInSilence();
            yield return GreetsAnew();
            yield return Versus ? Heavy() : StaysCharged();
            yield return FilledBeforeTheRelic();
        }

        private static int _flashes; // of signatures that are ready, on this screen
        private int _flashesThere, _flashesHere;
        private const float AnewSec = 0.05f; // with the answer's way less than the quarter of a second in which a guest leaves news of a spent meter aside
        private string _flashesSaid = "";

        // The third one: as the signature is cast. A postfix runs for one that the mod has kept quiet too.
        private static void Flashed(bool __2, bool __runOriginal)
        {
            if (__runOriginal && !__2) _flashes++;
        }

        private IEnumerator GreetsAnew()
        {
            for (int i = 0; i < SpentTries; i++)
            {
                Order("arm");
                yield return Until("full", LimitSec, () =>
                {
                    Fill(100f);
                    return Both(slot => Wizard(slot).overdriveReady);
                });
                Order("both-ready");
                yield return Until("full-on-the-guest", LimitSec, () => GuestSays() == "yes");
                yield return Wait(RestSec);
                Order("run-out");
                Fill(0f);
                yield return Until("run-out", LimitSec, () => GuestSays() == "yes" && Both(slot => !Wizard(slot).overdriveReady));
                _flashes = 0;
                yield return Wait(AnewSec);
                Fill(100f);
                yield return Wait(RestSec);
                int here = _flashes;
                Order("flashes");
                yield return Until("flashes", LimitSec, () => GuestSays() != "");
                _flashesHere += here;
                if (int.TryParse(GuestSays(), out int there)) _flashesThere += there;
                _flashesSaid += $"{here} and {GuestSays()}; ";
                Fill(0f);
                yield return Wait(RestSec);
            }
        }

        private string _past = "", _pastOver = "";

        private const string FullBefore = "the meters are filled on the host behind the game's back";

        private IEnumerator FilledBeforeTheRelic()
        {
            Order("arm");
            Fill(0f);
            Order("no-charge");
            yield return Until("no-charge", LimitSec, () => HostSays("yes") && GuestSays() == "yes");
            Order("past");
            // As it is when the meter was full before the relic came.
            Diagnostics.SyncRecorder.StepApart(FullBefore, more: "snd/PlayerOverdrive,cos/OverdriveEffects");
            for (int slot = 0; slot < 2; slot++) OwnActionPrediction.SetMeter(Wizard(slot), 100f);
            yield return Within(PastSec, () => GuestSays() == "yes");
            _past = $"{(Both(slot => OwnActionPrediction.HasSignature(Wizard(slot))) ? "ready" : "not ready")} on the host, {(GuestSays() == "yes" ? "ready" : "not ready")} on the guest";
            Diagnostics.SyncRecorder.StepOver(FullBefore);
            for (int slot = 0; slot < 2; slot++) Wizard(slot).ForceOverdriveExpire();
            Order("spent");
            yield return Within(LimitSec, () => GuestSays() == "yes");
            _pastOver = GuestSays() == "yes" ? "and it is over there" : "and it is not over there";
        }

        private IEnumerator SpentOnce()
        {
            for (int i = 0; i < SpentTries; i++)
            {
                Order("arm");
                Order("fresh");
                yield return Until("charged", LimitSec, () =>
                {
                    Wizard(Guest).OverdriveProgress = 100f; // the guest hears of it
                    Wizard(0).health.CurrentHealthValue = (int)Wizard(0).health.healthStat.ModifiedValue; // in the arena the signature may strike it
                    return GuestSays() == "yes";
                });
                Order("forget");
                yield return Until("spent-once", LimitSec, () => GuestSays() != "");
                string says = GuestSays();
                if (says.StartsWith("told", StringComparison.Ordinal)) _triesTold++;
                if (says.EndsWith("again", StringComparison.Ordinal)) _triesBack++;
            }
        }

        private IEnumerator RefusedInSilence()
        {
            for (int i = 0; i < SpentTries; i++)
            {
                Order("arm");
                Order("fresh");
                yield return Until("charged-again", LimitSec, () =>
                {
                    Wizard(Guest).OverdriveProgress = 100f;
                    Wizard(0).health.CurrentHealthValue = (int)Wizard(0).health.healthStat.ModifiedValue;
                    return GuestSays() == "yes";
                });
                Order("refuse");
                yield return Until("refused", LimitSec, () => GuestSays() != "");
                string says = GuestSays();
                if (says.StartsWith("ended", StringComparison.Ordinal)) _refusals++;
                if (!says.EndsWith(" 0", StringComparison.Ordinal)) _loud++;
                yield return Wait(RestSec);
            }
        }

        private IEnumerator StaysCharged()
        {
            InputCapture.SetScriptedProvider(Poll);
            for (int use = 0; use < Uses; use++)
            {
                Order("arm");
                Order("load");
                yield return Until("loaded", LimitSec, () =>
                {
                    Fill(100f); // the guest hears of it
                    return HostSays("yes") && GuestSays() == "yes";
                });
                Order("use");
                yield return Until("used", LimitSec, () => _became[0].Length > use && _became[1].Length > use && GuestSays() != "");
                _guestBecame = GuestSays();
                // A guest looks at no news of a meter for a quarter of a second after it was used (SpentMeter). Filled at once, "used" and "ready" fell into one
                // record on the host and into two here (2026-12-29_04-08-37: 15 and 27), and no meter of a player is full again that soon.
                yield return Wait(RestSec);
            }
        }

        private IEnumerator Heavy()
        {
            Order("arm");
            Order("wear");
            yield return Until("worn", LimitSec, () => HostSays("yes") && GuestSays() == "yes");
            Order("strike");
            yield return Until("struck", LimitSec, () => GuestSays() == "yes");
            Strike();
            int here = _heavies;
            yield return Wait(1f);
            Order("count");
            yield return Until("counted", LimitSec, () => GuestSays() != "");
            _heavy = $"host {here}, guest {GuestSays()}";
            Order("touch");
            yield return Until("touched", LimitSec, () => GuestSays() == "yes");
            Strike();
            here = _plains;
            yield return Wait(1f);
            Order("plain");
            yield return Until("plain-counted", LimitSec, () => GuestSays() != "");
            _plain = $"host {here}, guest {GuestSays()}";
        }

        private static void Strike(bool seen = true)
        {
            _heavies = _plains = 0;
            Wizard(0).health.TakeDamage(new AttackInfo
            {
                entity = Wizard(Guest), skillID = "SignatureGlowTest", skillCategory = Wizard(Guest).skillCategory, damage = 1, showDamageEffect = seen,
                attackerPosition = Wizard(Guest).transform.position
            }, Wizard(Guest), true);
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = "Skill" + Button;
            if (_held && Time.unscaledTime >= _releaseAt)
            {
                _held = false;
                state.ReleasedButtons.Add(button);
            }
            else if (_held) state.HeldButtons.Add(button);
            else if (_tap)
            {
                _tap = false;
                _held = true;
                _releaseAt = Time.unscaledTime + TapSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        private static bool HasItsArcana(int slot) => Wizard(slot).assignedSkills[Button] is { isSignature: true }
            && ReferenceEquals(Wizard(slot).GetSignatureSkill(), Wizard(slot).assignedSkills[Button]);

        private static bool Wears(int slot) => HasItsArcana(slot) && Wizard(slot).inventory.ContainsItem(WaveDamageUp.staticID);

        private static void Give(int slot, string relic)
        {
            if (!Wizard(slot).inventory.ContainsItem(relic)) Wizard(slot).inventory.AddItem(relic, false, true);
        }

        private static bool Both(Func<int, bool> so) => Enumerable.Range(0, 2).All(slot => Wizard(slot) != null && so(slot));

        // The host's to give: the guest hears of it.
        private static void Fill(float charge)
        {
            for (int slot = 0; slot < 2; slot++) Wizard(slot).OverdriveProgress = charge;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (!Both(_ => true)) return;
            switch (order[1])
            {
                case "ready":
                    if (Both(slot => Wizard(slot).overdriveReady && Wizard(slot).OverdriveProgress < 100f)) Answer(order, "yes");
                    break;
                case "both-ready":
                    if (Both(slot => Wizard(slot).overdriveReady)) Answer(order, "yes");
                    break;
                case "run-out": // as a ready signature does on each screen by itself
                    if (!isNew || Test.IsHostRole) break;
                    Fill(0f);
                    _flashes = 0;
                    Answer(order, "yes");
                    break;
                case "flashes":
                    if (isNew && !Test.IsHostRole) Answer(order, _flashes.ToString());
                    break;
                case "spent":
                    if (Both(slot => !Wizard(slot).overdriveReady)) Answer(order, "yes");
                    break;
                case "load":
                    if (isNew)
                    {
                        InputCapture.SetScriptedProvider(Poll);
                        for (int slot = 0; slot < 2; slot++)
                        {
                            Give(slot, WaveDamageUp.staticID);
                            Wizard(slot).ResetPlayerCooldowns(false);
                        }
                    }
                    if (Both(slot => Wears(slot) && IsFree(Wizard(slot)) && OwnActionPrediction.HasSignature(Wizard(slot)))) Answer(order, "yes");
                    break;
                case "fresh":
                    if (isNew)
                    {
                        InputCapture.SetScriptedProvider(Poll);
                        for (int slot = 0; slot < 2; slot++) Wizard(slot).ResetPlayerCooldowns(false);
                        _spentHere = _toldFull = _readyAgain = false;
                    }
                    if (HasItsArcana(Guest) && IsFree(Wizard(Guest)) && OwnActionPrediction.HasSignature(Wizard(Guest))) Answer(order, "yes");
                    break;
                case "forget":
                    if (Test.IsHostRole) break;
                    if (isNew) _forgets = _tap = true;
                    if (!_spentHere) break;
                    // The game empties the meter in the frame of the use: whatever is full from here on came after it.
                    if (OwnActionPrediction.HasSignature(Wizard(Guest))) _readyAgain = true;
                    if (now - _spentAt > SpentWatchSec) Answer(order, $"{(_toldFull ? "told" : "not told")}, {(_readyAgain ? "again" : "once")}");
                    break;
                case "refuse":
                    if (Test.IsHostRole) break;
                    if (isNew)
                    {
                        _ranOut = 0;
                        _refusedAt = -1f;
                        _endedSlow = false;
                        _refuses = _tap = true;
                    }
                    if (_refusedAt < 0f || now - _refusedAt < QuietSec) break;
                    Answer(order, $"{(_endedSlow ? "ended" : "went on")} {_ranOut}");
                    _refusedAt = -1f;
                    break;
                case "use":
                    if (isNew)
                    {
                        for (int slot = 0; slot < 2; slot++) _castBefore[slot] = AttackDice.LastCast(slot, Button);
                        _uses++;
                        _tap = true;
                    }
                    // At once, before the host's news can put it right.
                    for (int slot = 0; slot < 2; slot++)
                        if (_became[slot].Length < _uses && !AttackDice.LastCast(slot, Button).Equals(_castBefore[slot]))
                            _became[slot] += OwnActionPrediction.HasSignature(Wizard(slot)) ? "+" : "-";
                    if (_became.All(b => b.Length >= _uses)) Answer(order, string.Join(" ", _became));
                    break;
                case "slow":
                    if (_second.Count < SlowTries) WatchSlow();
                    if (_second.Count < SlowTries) break;
                    if (Test.IsHostRole) _slow[0] = SlowSays();
                    else Answer(order, SlowSays());
                    break;
                case "no-charge":
                    if (isNew)
                        for (int slot = 0; slot < 2; slot++) Give(slot, DamageUpNoOverdrive.staticID);
                    if (Both(slot => Wizard(slot).ignoreODValMod.CurrentValue && !Wizard(slot).overdriveReady)) Answer(order, "yes");
                    break;
                case "past":
                    if (!Test.IsHostRole && Both(slot => OwnActionPrediction.HasSignature(Wizard(slot)))) Answer(order, "yes");
                    break;
                case "wear":
                    if (isNew) Give(Guest, DoctorPlacebo.staticID);
                    Answer(order, "yes");
                    break;
                case "strike":
                    if (!isNew || Test.IsHostRole) break;
                    Strike();
                    Answer(order, "yes");
                    break;
                case "touch":
                    if (!isNew || Test.IsHostRole) break;
                    Strike(false);
                    Answer(order, "yes");
                    break;
                case "plain":
                    if (isNew) Answer(order, _plains.ToString());
                    break;
                case "count":
                    if (isNew) Answer(order, _heavies.ToString());
                    break;
                case "glow":
                case "dark":
                    if (isNew)
                    {
                        _before = Looks() == "1 1, 1 1"; // else nothing was tested
                        for (int slot = 0; slot < 2; slot++) Wizard(slot).Hide();
                        _hiddenAt = now;
                        _hidden = true;
                    }
                    if (!_hidden || now - _hiddenAt < HiddenSec) break;
                    _hidden = false;
                    string whileHidden = Looks();
                    for (int slot = 0; slot < 2; slot++) Wizard(slot).Show();
                    string says = $"before {(_before ? "all" : "not all")}, hidden {whileHidden}, then {Looks()}";
                    if (Test.IsHostRole) (order[1] == "glow" ? _glow : _dark)[0] = says;
                    else Answer(order, says);
                    break;
            }
        }

        // Real time: the game's stands nearly still.
        private void WatchSlow()
        {
            float now = Time.unscaledTime;
            if (_slowFrom < 0f)
            {
                if (now < _slowNext || TimeScaleController.delayInProgress) return;
                TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
                _slowFrom = now;
                _slowTwice = _alone.Count > _second.Count;
                _secondDue = _slowTwice;
                return;
            }
            if (_secondDue)
            {
                if (now - _slowFrom < SecondAfterSec) return;
                _secondDue = false;
                TimeScaleController.StandardFreezeIntoEaseOutTimeScale();
                _slowFrom = now;
                return;
            }
            // Between the hold and the easing out it is over for a frame.
            if (TimeScaleController.delayInProgress) _slowLast = now;
            else if (now - _slowLast > SlowRestSec)
            {
                (_slowTwice ? _second : _alone).Add(_slowLast - _slowFrom);
                _slowFrom = -1f;
                _slowNext = now;
            }
        }

        private static float Middle(List<float> of) => of.OrderBy(sec => sec).ElementAt(of.Count / 2);

        private string SlowSays()
        {
            float alone = Middle(_alone), second = Middle(_second);
            return $"{(alone > 0.5f && Mathf.Abs(second - alone) <= SlowOffSec ? "whole" : "not whole")}: alone {alone:F2} s, after another {second:F2} s";
        }

        // Aura and trail of the first and the second wizard.
        private static string Looks() => string.Join(", ", Enumerable.Range(0, 2).Select(slot => BodySigns.Glow(Wizard(slot))).ToArray());

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            for (int screen = 0; screen < 2; screen++)
            {
                string who = screen == 0 ? "host" : "guest";
                if (_slow[screen].StartsWith("whole", StringComparison.Ordinal)) Test.Pass("slow-motion-whole-" + who, _slow[screen]);
                else Test.Fail("slow-motion-whole-" + who, _slow[screen] == "" ? "not measured" : _slow[screen]);
                Tell("glows-again-" + who, _glow[screen], "before all, hidden 0 0, 0 0, then 1 1, 1 1");
                Tell("stays-dark-" + who, _dark[screen], "before not all, hidden 0 0, 0 0, then 0 0, 0 0");
            }
            Test.None("spent-once-guest", _triesBack, _triesTold, $"uses after which the host still called the meter full made the signature look ready again ({SpentTries} uses)");
            Test.None("refused-in-silence-guest", _loud, _refusals, $"refused signatures whose slow motion ended ran out aloud ({SpentTries} uses)");
            string flashes = "flashes on the host and on the guest: " + _flashesSaid;
            if (_flashesHere == 2 * SpentTries && _flashesThere == _flashesHere) Test.Pass("greets-one-filled-anew", flashes);
            else Test.Fail("greets-one-filled-anew", (_flashesHere == 2 * SpentTries ? "" : "nothing was tested: ") + flashes);
            string past = _past + " " + _pastOver;
            if (past == "ready on the host, ready on the guest and it is over there") Test.Pass("filled-before-the-relic", past);
            else Test.Fail("filled-before-the-relic", past);
            if (Versus)
            {
                if (_heavy == "host 1, guest 1") Test.Pass("heavy-of-placebo", _heavy);
                else Test.Fail("heavy-of-placebo", $"heavy sounds: {_heavy}; expected one on each");
                if (_plain == "host 1, guest 1") Test.Pass("unseen-blow-hides-none", _plain);
                else Test.Fail("unseen-blow-hides-none", $"sounds of the blow: {_plain}; expected one on each");
                return;
            }
            string here = string.Join(" ", _became), detail = $"after each use of the first and of the second wizard (+ still charged): host {here}, guest {_guestBecame}";
            bool all = here.Length == 2 * Uses + 1 && here.Contains("+") && here.Contains("-");
            if (all && here == _guestBecame) Test.Pass("stays-charged-alike", detail);
            else Test.Fail("stays-charged-alike", (all ? "" : "not every case came up; ") + detail);
        }

        private void Tell(string name, string says, string right)
        {
            string detail = $"aura and trail of both wizards: {says}";
            if (says == right) Test.Pass(name, detail);
            else Test.Fail(name, $"{detail}; expected: {right}");
        }
    }
}
#endif
