#if DEBUG
using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cooldown-edge          in the hub
    // cooldown-edge-versus   in the arena
    // Every screen counts the cooldowns itself. Here the guest's own ends a moment early once, and from then on the guest
    // presses as soon as its own is over: a cast on its own screen, and on the host's a press during the rest of the
    // cooldown, every time by the same bit: the host's cast was as late as it waited. The host must let the press wait and
    // cast too. Without that the guest sees a cast that never happened.
    // A long picture beside a cast moves the two screens apart by itself. The guest's game stood still for 231 ms in the picture of its second cast: the host cast 256 ms
    // later instead of 105, so the third press met 231 ms of the cooldown, not 80, and is refused with more than 100 (2026-12-29_16-04-58, 20.3 s). So after such
    // a picture the guest presses no more, both rest and the row begins anew, three times at most. Any other row that fails is the mod's fault.
    //   upgrade-*   the same with Aqua Prison, whose upgrade starts a wait of 0.125 s. It comes on the host in the very frame in which
    //               the guest's press arrives, and on the guest just after its cast; the next time the upgrade ends like that.
    //               Without the fix: in NetManager.FlushRemoteInput, without the line with UpgradeWaits.
    //   charge-just-back   on the host: with several charges missing there is one frame in which the first is back and not counted yet. A press in it
    //               waits for that charge and not for the next one, seconds later.
    //               Without the fix: PlayerStateSync.ColdRest without GetRemainingCharges.
    //   extra-cast-leaves-no-pause   on the host, at once, without the race that late-release plays: the guest's Aqua Prison with
    //               a third charge is cast and ended as one too many. The game began its pause after a cast for it.
    //               Without the fix: PlayerStateSync.EndExtraCast without the two lines before CountMissing.
    [Scenario("cooldown-edge")]
    [Scenario("cooldown-edge-versus")]
    internal sealed class CooldownEdgeProof : SweepSession, IAutoTestScenario
    {
        private const int Fireball = 3; // ShootFireball of the default loadout: no charges, so nothing corrects its cooldown
        private const int PrisonSlot = 2; // where CaughtProof.Equip puts it
        private const string Prison = "UseAquaPrison";
        private const float PrisonGapSec = 2f, WholeWaitSec = 0.11f; // more than PressQueue.ColdMs
        private static readonly BoolVarStatMod Upgrade = new BoolVarStatMod("CooldownEdge", true, 0); // not the one that PlayerConfig tells
        private static readonly FieldInfo Queues = AccessTools.Field(typeof(NetManager), "_presses");
        private static CooldownEdgeProof? _running;
        private const float EarlySec = 0.06f; // below PressQueue.ColdMs
        private const float TapSec = 0.1f;
        private const float LimitSec = 120f, SettleSec = 1f, ChargeSec = 30f;
        private const int Casts = 6, Rows = 3;
        private const float LongPicture = 0.03f, SoonSec = 0.1f; // s. Of the 100 ms for which a press waits 80 to 91 are used up

        private readonly int[] _begun = new int[2]; // host: by the guest's wizard here, by it on the guest's screen
        private static int _waits;
        private static bool _waiting;
        private Player? _watched;
        private int _here;
        private bool _disturbed; // on this screen, in this row
        private float _longUntil = float.NegativeInfinity, _castAt = float.NegativeInfinity;
        private int _row;
        private bool _go, _down, _early, _toggleDue;
        private float _releaseAt, _pressAt;
        private int _slot = Fireball, _upgradeWaits;
        private int _coldWaits, _prisonHere, _prisonThere; // host
        private ushort _upgradedFor;
        private bool _upgraded;
        private static int _justBack; // frames of that kind
        private static float _longestRest;
        private string _paused = "not run";
        private bool _leftRight;

        public CooldownEdgeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            _running = this;
            if (test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PressQueue), nameof(PressQueue.WaitsForCooldown)),
                    postfix: new HarmonyMethod(typeof(CooldownEdgeProof), nameof(CountWaits)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PlayerStateSync), "IsFlyingBack"),
                    prefix: new HarmonyMethod(typeof(CooldownEdgeProof), nameof(UpgradeAtThePress)));
            }
            else InputCapture.SetScriptedProvider(Poll);
            _justBack = 0;
            _longestRest = 0f;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Update)), prefix: new HarmonyMethod(typeof(CooldownEdgeProof), nameof(LookAtCharge)));
        }

        private static void LookAtCharge(Player __instance)
        {
            if (_running == null || !_running.Test.IsHostRole || !ReferenceEquals(__instance, Wizard(Guest))) return;
            var cooldown = __instance.assignedSkills[PrisonSlot]?.cooldownRef;
            if (cooldown == null || !cooldown.isChargeSkill || cooldown.chargeCount > 0 || ChaosStopwatch.GetRemainingCharges(cooldown.remainingTimeStopwatchID) <= 0) return;
            _justBack++;
            _longestRest = Mathf.Max(_longestRest, PlayerStateSync.ColdRest(__instance, PrisonSlot));
        }

        private static void CountWaits(bool __result)
        {
            if (__result && !_waiting) _waits++;
            _waiting = __result;
        }

        // Host: the upgrade comes just before the press of the guest's cast is looked at. FlushRemoteInput asks this first, for every press.
        private static void UpgradeAtThePress()
        {
            var test = _running;
            if (test == null || !test._go || test._slot != PrisonSlot || Wizard(Guest) == null) return;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            if (presses.Count == 0 || presses.NextCast != PrisonSlot || presses.NextSeq == test._upgradedFor) return;
            test._upgradedFor = presses.NextSeq;
            test.Toggle();
            if (PlayerStateSync.ColdRest(Wizard(Guest), PrisonSlot) >= WholeWaitSec) test._upgradeWaits++;
        }

        private void Toggle()
        {
            _upgraded = !_upgraded;
            Wizard(Guest).assignedSkills[PrisonSlot].SetEmpowered(_upgraded, Upgrade);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            for (_row = 1; _row <= Rows; _row++)
            {
                Order("go", Fireball.ToString(), _row.ToString());
                yield return Within(LimitSec, () => GuestCasts() >= Casts || IsDisturbed());
                yield return Wait(SettleSec);
                _begun[0] = _here;
                _begun[1] = GuestCasts();
                _coldWaits = _waits;
                if (_row == Rows || _begun[1] >= Casts || !IsDisturbed()) break;
                Plugin.Log.LogInfo($"[AUTOTEST] note row {_row}: a long picture beside cast {_begun[1]} on the {(_disturbed ? "host" : "guest")}'s screen. Once more");
                Order("rest", Fireball.ToString());
                yield return Within(LimitSec, () => HostSays("rested") && GuestSays() == "rested");
            }

            Order("arm", PrisonSlot.ToString());
            yield return Within(15f, () => HostSays("ready") && GuestSays() == "ready");
            Order("go", PrisonSlot.ToString());
            yield return Within(LimitSec, () => GuestCasts() >= Casts);
            yield return Wait(SettleSec);
            _prisonHere = _here;
            _prisonThere = GuestCasts();

            var prison = Wizard(Guest).assignedSkills[PrisonSlot];
            prison.cooldownRef.Reset();
            _justBack = 0;
            _longestRest = 0f;
            prison.cooldownRef.chargeCount = 0;
            PlayerStateSync.CountMissing(Wizard(Guest), prison);
            yield return Within(ChargeSec, () => _justBack > 0);

            var wizard = Wizard(Guest);
            var cooldown = prison.cooldownRef;
            yield return Within(ChargeSec, () => IsFree(wizard) && !cooldown.OnChargeDelay);
            int most = cooldown.MaxChargeCount;
            cooldown.Reset();
            cooldown.MaxChargeCount = 3;
            cooldown.chargeCount = 2; // as after the cast before, whose pause is over
            wizard.fsm.ChangeState(prison.skillID, true);
            bool began = cooldown.OnChargeDelay;
            int during = cooldown.chargeCount;
            PlayerStateSync.EndExtraCast(Guest);
            _leftRight = began && during == 1 && cooldown.chargeCount == 2 && !cooldown.OnChargeDelay;
            _paused = $"the cast took a charge ({during} left) and began a pause: {began}; ended, {cooldown.chargeCount} charges, "
                + $"paused: {cooldown.OnChargeDelay}";
            cooldown.MaxChargeCount = most;
            cooldown.Reset();
        }

        private const string Disturbed = " disturbed";
        private bool IsDisturbed() => _disturbed || GuestSays().EndsWith(Disturbed, StringComparison.Ordinal);

        private int GuestCasts() => int.TryParse(GuestSays().Split(' ')[0], out int casts) ? casts : 0;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill => { if (_go && ReferenceEquals(skill, wizard.assignedSkills[_slot])) Begun(); };
            }
            _slot = int.Parse(order[2]);
            if (Time.unscaledDeltaTime >= LongPicture)
            {
                _longUntil = now;
                // The guest's press went out late, or the host's wizard met it late.
                if (!Test.IsHostRole) _disturbed |= _go && _slot == Fireball && _here < Casts && now - Time.unscaledDeltaTime - _castAt < SoonSec;
            }
            if (order[1] == "rest")
            {
                _go = false;
                if (PlayerStateSync.ColdRest(wizard, _slot) > 0f || !IsFree(wizard)) return;
                Answer(order, "rested");
                return;
            }
            if (order[1] == "go" && isNew)
            {
                _here = _waits = 0;
                _early = _disturbed = false;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _go = false;
                    _here = 0;
                    if (!Test.IsHostRole) CaughtProof.Equip(Prison);
                }
                if (!IsFree(wizard) || wizard.assignedSkills[PrisonSlot]?.skillID != Prison) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            _go = true;
            Answer(order, _here + (_disturbed ? Disturbed : ""));
        }

        private void Begun()
        {
            _here++;
            _castAt = Time.unscaledTime;
            if (Test.IsHostRole && _slot == Fireball && _here < Casts) _disturbed |= _castAt - _longUntil < SoonSec / 2f;
            if (Test.IsHostRole || _slot != PrisonSlot) return;
            _pressAt = Time.unscaledTime + PrisonGapSec;
            _toggleDue = true;
        }

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            string button = "Skill" + _slot;
            if (_toggleDue && Own != null)
            {
                _toggleDue = false; // a frame after the cast began: not from inside it
                Toggle();
            }
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (!_go || _slot == Fireball && _disturbed || now < _pressAt || _here >= Casts || Wizard(0) == null || Own == null || !IsFree(Own)) return state;
            var arcana = Own.assignedSkills[_slot];
            if (arcana == null) return state;
            float rest = PlayerStateSync.ColdRest(Own, _slot);
            // With its last charge gone here, the host may still have none, and then the upgrade starts no wait.
            if (_slot == PrisonSlot && arcana.cooldownRef.chargeCount < 2) return state;
            // Only once: each time again would add up on the host, which no game does.
            if (rest > (_early || _slot == PrisonSlot ? 0f : EarlySec)) return state;
            if (rest > 0f)
            {
                _early = true;
                Diagnostics.SyncRecorder.StepApart("the own cooldown is over sooner");
                arcana.cooldownRef.Reset();
            }
            state.AimVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right; // not at the host
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _releaseAt = now + TapSec;
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            string counts = $"{_begun[1]} casts on the guest's screen, {_begun[0]} on the host's{(_row > 1 ? $", in row {_row}" : "")}";
            if (_begun[1] >= Casts && _begun[0] == _begun[1]) Test.Pass("every-cast-on-the-host", counts);
            else Test.Fail("every-cast-on-the-host", counts);
            // The first press meets no cooldown. If the others did not either, nothing was tested.
            if (_coldWaits >= Casts - 1) Test.Pass("met-the-cooldown", $"{_coldWaits} presses waited for it on the host");
            else Test.Fail("met-the-cooldown", $"{_coldWaits} presses waited for it on the host, expected {Casts - 1}");

            counts = $"{_prisonThere} casts on the guest's screen, {_prisonHere} on the host's";
            if (_prisonThere >= Casts && _prisonHere == _prisonThere) Test.Pass("upgrade-every-cast-on-the-host", counts);
            else Test.Fail("upgrade-every-cast-on-the-host", counts);
            if (_upgradeWaits >= Casts) Test.Pass("upgrade-met-the-wait", $"{_upgradeWaits} presses came just after it");
            else Test.Fail("upgrade-met-the-wait", $"{_upgradeWaits} presses came just after it, expected {Casts}");
            string rest = $"{_justBack} frames, longest rest {_longestRest:F3} s";
            if (_justBack > 0 && _longestRest <= PressQueue.ColdMs / 1000f) Test.Pass("charge-just-back", rest);
            else Test.Fail("charge-just-back", rest);
            if (_leftRight) Test.Pass("extra-cast-leaves-no-pause", _paused);
            else Test.Fail("extra-cast-leaves-no-pause", _paused);
        }
    }
}
#endif
