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
    // ice-decoy, ice-decoy-versus (2 instances): each wizard leaves a likeness of ice behind with Ice Dash, and one screen alone gives it a blow.
    //   host-breaks-<caster>   the host's breaks; the guest's must break too, and strike back at the same place
    //   guest-hits-<caster>    only the guest's is hit; it must stay whole until its time is up, as on the host
    //   host-strikes-<caster>  the likeness has as much health as the shark's bait, on both screens, and the host's is hit: it stands on, and the critical blow is heard on both.
    //                     Without the fix (IceDecoys.TellOfBlows: begin with "return;") the guest hears none
    //   host-breaks-late-<caster>   the host's breaks with less time left than its picture of breaking lasts, so it bursts as well; the guest's clock has more left than that
    //   host-breaks-early-<caster>  the other way round: the host's has more left and does not burst, and the guest's clock would let it
    //                     Without the fix (IceDecoys.KeepTo: begin with "return;") one screen alone hears the burst, in both
    // The game shows no number over a likeness (its prefab: Health.showDamageNumbers off, unlike a ward), so there must be none. Both blows are critical ones:
    // the host's must be heard as such on both screens, the guest's on none, because the host counted no blow.
    // Without the fix: in IceDecoys.cs, Tick, begin with "return;": host-breaks-* fails. Appeared without AddMod: guest-hits-* fails.
    // ThingHits.Show with "return;": host-breaks-*. HitEffects.MayBeHeard without ThingHits.Has: guest-hits-*. ThingHits.IsDone and HitLooks.Show without PlayCritical: host-breaks-*.
    [Scenario("ice-decoy")]
    [Scenario("ice-decoy-versus")]
    internal sealed class IceDecoyProof : SweepSession, IAutoTestScenario
    {
        private const string Arcana = "IceDash", RoomScene = "IceBossLevel";
        private const string HostBreaks = "host-breaks", GuestHits = "guest-hits", HostStrikes = "host-strikes", BreaksLate = "host-breaks-late", BreaksEarly = "host-breaks-early", Blow = "IceDecoyTest";
        private const int Dash = 1, BaitHealth = 9999; // SharkBait.OnLanding
        private const float LimitSec = 30f, StandsSec = 6f, HitAfterSec = 0.4f, LookSec = 0.4f, OverSec = 1f; // it stands for 1.5 s
        private const float TapSec = 0.1f, RetrySec = 1f, SamePlace = 0.1f, Near = 1.5f;

        private const float LateSec = 0.18f, EarlySec = 0.34f; // what the host's clock has left at the blow; the picture lasts 0.23 s
        private const float GuestsLonger = 0.15f, GuestsShorter = -0.2f; // what the guest's has more: as after a cast that came late, or a long frame
        private const string BurstSound = "IceBreak";

        private const int Said = 10;

        private bool _cast, _held, _hit, _met;
        private int _numbers, _sparks;
        private static int _bursts;      // how often it was heard to burst
        private static int _heavy;       // critical blows heard at the likeness since the step began
        private static Vector2? _place;  // where it stands or stood
        private float _releaseAt, _pressAt, _stoodAt = -1f, _hitAt = -1f;
        private string _seen = "";

        public IceDecoyProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            InputCapture.SetScriptedProvider(Poll);
            _heavy = _bursts = 0;
            _place = null;
            // Here and not in Play, which only the host runs.
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayWithDistAndSPR)), postfix: new HarmonyMethod(typeof(IceDecoyProof), nameof(Heard)));
        }

        // What this screen really played, by whatever way it came.
        private static void Heard(string __0, Vector2 __1, bool __runOriginal)
        {
            if (!__runOriginal || !(_place is Vector2 at) || Vector2.Distance(at, __1) >= Near) return;
            if (__0 == HitEffects.CriticalSound) _heavy++;
            else if (__0 == BurstSound) _bursts++;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Bell();
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (int caster in new[] { 0, Guest })
                foreach (string who in Steps)
                    yield return Only($"{who}-{NameOf(caster)}", () => Step(who, caster));
        }

        private static readonly string[] Steps = { HostBreaks, GuestHits, HostStrikes, BreaksLate, BreaksEarly };
        public override Func<IEnumerable<string>> StepNames => () => new[] { 0, Guest }.SelectMany(caster => Steps.Select(who => $"{who}-{NameOf(caster)}"));

        private static bool Breaks(string who) => who == HostBreaks || who == BreaksLate || who == BreaksEarly;

        private IEnumerator Step(string who, int caster)
        {
            string slot = caster.ToString();
            Order("arm", who, slot);
            yield return Until("armed", LimitSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("go", who, slot);
            yield return Within(StandsSec + LookSec, () => _seen != "" && GuestSays() != "");
            string here = _seen, there = GuestSays();
            Order("end", who, slot);
            yield return Wait(OverSec + 1f);

            // broken, still whole, where it struck back from, whether this screen's blow met it, how many numbers there were, the last one,
            // the blows shown by the host's word, the critical ones heard, and how often it burst
            string[] a = here.Split(' '), b = there.Split(' ');
            string problem = a.Length != Said || b.Length != Said ? "it did not stand on both screens, so nothing is tested"
                : Breaks(who) && a[0] != "1" ? "the host's did not break, so nothing is tested"
                : who == GuestHits && b[4] != "1" ? "the blow did not meet the guest's, so nothing is tested"
                : a[0] != b[0] ? "it broke on one screen only"
                : a[1] != b[1] ? "it stands on one screen only"
                : who == GuestHits && a[0] != "0" ? "it broke, and only the guest's was hit"
                : who == HostStrikes && (a[0] != "0" || a[1] != "1") ? "it does not stand on, so nothing is tested"
                : Breaks(who) && Vector2.Distance(At(a), At(b)) > SamePlace ? "they struck back at two places"
                : a[5] != "0" || b[5] != "0" ? "there is a number over it, and the game shows none over a likeness"
                : who == GuestHits && (a[8] != "0" || b[8] != "0") ? "a critical blow was heard, and the host counted no blow"
                : who != GuestHits && a[8] != "1" ? $"the critical blow was heard {a[8]} times on the host, so nothing is tested"
                : who != GuestHits && b[7] != "1" ? "the host's blow did not show on the guest"
                : a[8] != b[8] ? $"the critical blow was heard {b[8]} times on the guest"
                : a[9] != (who == BreaksLate ? "1" : "0") ? $"the host's burst {a[9]} times, so nothing is tested"
                : a[9] != b[9] ? $"it burst {b[9]} times on the guest" : "";
            string name = $"{who}-{NameOf(caster)}", detail = $"host {here}; guest {there} (broken, whole, struck back at, hit here, numbers, the last one, blows shown by the host's word, critical ones heard, bursts)";
            if (problem == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{problem} ({detail})");
        }

        private static Vector2 At(string[] said) => new Vector2(float.Parse(said[2], CultureInfo.InvariantCulture), float.Parse(said[3], CultureInfo.InvariantCulture));

        // -- Both copies -------------------------------------------------------------------------

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            string who = order[2];
            int caster = int.Parse(order[3]);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = _hit = _met = false;
                    _stoodAt = _hitAt = -1f;
                    _seen = "";
                    if (caster == InputCapture.LocalSlot) Equip();
                }
                if (!IsFree(Wizard(caster)) || !PlayerConfigSync.Is(Wizard(caster).assignedSkills[Dash], new RunArcana { Id = Arcana }) || IceDecoys.Standing.Any()) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                IceDecoys.Broken = 0;
                IceDecoys.StruckFrom = Vector2.zero;
                _numbers = ThingHits.Shown;
                _sparks = ThingHits.ShownForHost;
                _heavy = _bursts = 0;
                _place = null;
                Answer(order, "ready");
                return;
            }
            if (order[1] == "end")
            {
                _cast = false;
                return;
            }
            var decoy = IceDecoys.Standing.FirstOrDefault();
            if (decoy != null && _stoodAt < 0f)
            {
                _stoodAt = Time.time;
                if (who == HostStrikes) decoy.health.healthStat.SetInitialBaseValue(BaitHealth);
                if (!Test.IsHostRole && (who == BreaksLate || who == BreaksEarly))
                {
                    IceDecoys.RunsLonger(decoy, who == BreaksLate ? GuestsLonger : GuestsShorter);
                    Diagnostics.SyncRecorder.StepApart("the time of a likeness of ice is another one on this screen only");
                }
            }
            _cast = caster == InputCapture.LocalSlot && _stoodAt < 0f;
            if (_stoodAt < 0f) return;
            if (decoy != null && _place == null) _place = decoy.transform.position; // at once: the host's blow can be here before HitAfterSec is over
            if (!_hit && IsTime(who, decoy))
            {
                _hit = true;
                _hitAt = Time.time;
                if (decoy != null && Test.IsHostRole == (who != GuestHits))
                {
                    decoy.health.TakeDamage(new AttackInfo { skillID = Blow, damage = who == HostStrikes ? 10 : 99999, isCritical = true, critDmgModifier = 1f, showDamageNumber = true, showDamageEffect = true, attackerPosition = (Vector2)decoy.transform.position + Vector2.up });
                    _met = decoy.health.lastAttack is AttackInfo last && last.skillID == Blow; // the game notes it only once it counts
                }
            }
            if (_hit && _seen == "" && Time.time - _hitAt >= LookSec)
                _seen = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:F2} {3:F2} {4} {5} {6} {7} {8} {9}", IceDecoys.Broken, IceDecoys.Standing.Count(), IceDecoys.StruckFrom.x, IceDecoys.StruckFrom.y, _met ? 1 : 0,
                    ThingHits.Shown - _numbers, ThingHits.Shown > _numbers ? ThingHits.LastNumber : "-", ThingHits.ShownForHost - _sparks, _heavy, _bursts);
            if (_seen != "") Answer(order, _seen);
        }

        // The guest looks from when its own breaks, or is gone.
        private bool IsTime(string who, IceDecoy? decoy)
        {
            if (who != BreaksLate && who != BreaksEarly) return Time.time - _stoodAt >= HitAfterSec;
            if (decoy == null) return true;
            return Test.IsHostRole && IceDecoys.Left(decoy) <= (who == BreaksLate ? LateSec : EarlySec);
        }

        private static void Equip()
        {
            var all = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(all, Dash, new RunArcana { Id = Arcana });
            PlayerConfigSync.GiveArcana(Own, all, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            const string Button = "Skill1";
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(Button);
            }
            else if (_held) state.HeldButtons.Add(Button);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + TapSec;
                state.PressedButtons.Add(Button);
                state.HeldButtons.Add(Button);
            }
            if (_held) state.MoveVector = Vector2.right; // a dash goes the way one walks
            return state;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
