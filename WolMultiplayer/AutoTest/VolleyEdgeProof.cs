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
    // volley-edge          in the hub
    // volley-edge-versus   in the arena
    // The guest fires ShootFireArc and dashes away right after an arrow. The host's volley is a little behind, as it is when
    // somebody's signature freezes its game: its test puts that arrow off by LateSec. The host must fire it all the same, before
    // the dash. Without that the guest sees an arrow that hits nobody.
    //
    // Without the fix: in Network/PressQueue.cs, WaitsForShot, begin with "owed = false;".
    // Expected then: was-behind passes, every-arrow-on-the-host fails with fewer on the host.
    // The guest also turns round right after each arrow. The host's late one must fly the way the guest's did.
    // Without the fix: in Network/ShotAims.cs let ToldShots.Hear begin with "return;". Expected then: every-arrow-the-same-way fails.
    // In every second volley the host is ahead instead: its next arrow is due just after the last one, and the guest dashes AheadCutSec
    // after its own last one. The host must not fire an arrow that the guest never does.
    // Without the fix: in Network/ShotAims.cs let ToldShots.Awaits begin with "return false;". Expected then: was-ahead and
    // every-arrow-on-the-host fail, the latter with more on the host.
    // Then WordVolleys more, in which the host hears the words of the shots badly: that of the first is lost and the others
    // are WordsLateMs late. Its copy must still fire each arrow the way the guest's went.
    // Without the fix: in VolleyShots.cs HoldSec 0.05, or in Network/ShotAims.cs let ToldShots.Awaits wait only while the newest
    // word is that of the shot before. Expected then: each-arrow-the-same-way fails.
    // Last, the host's own volley is empty, and the clock of the guest's copy of it runs half a second behind. Each charge must come back there
    // when the host's does (friends-charges). Without the fix: in Network/PlayerStateSync.cs, TakeCharges, leave out the last "else if". Expected
    // then: each comes 0.15 s late or more, as the copy only takes the host's count when it has differed for so long.
    [Scenario("volley-edge")]
    [Scenario("volley-edge-versus")]
    internal sealed class VolleyEdgeProof : SweepSession, IAutoTestScenario
    {
        private const string Volley = "ShootFireArc";
        private const int VolleySlot = 2, DashSlot = 1; // as in the loadout of the test
        private const int CutAfter = 4;        // shots on the guest's own screen
        private const float LateSec = 0.04f;   // of 0.1 s between two shots
        private const float TapSec = 0.04f, LimitSec = 200f, SettleSec = 1f;
        private const float EarlySec = 0.09f;  // the host's next arrow, of 0.1 s
        private const float AheadCutSec = 0.03f;
        private const int Volleys = 12;        // half of them with a host that is late
        private const int WordVolleys = 4;     // on top, with bad words
        private const int WordsLateMs = 80;
        private const int Expected = Volleys / 4; // of each half: the test does not always hit the moment

        private static int _waits;
        private static ushort _lastWait; // the press that waited last
        private readonly int[] _fired = new int[2]; // host: arrows of the guest's wizard here, on the guest's screen
        private readonly int[] _up = new int[2]; // host: those that flew upwards
        private int _before = -1, _upBefore; // arrows of the guest's wizard on this screen before the test
        private long _ways, _guestWays; // of its arrows, in order
        private int _wordWaits = -1; // host: frames held before the volleys with bad words
        private int _volleys, _seen; // cut short by the guest; host: that came this far
        private float _lastArrow = -1f;
        private bool _go, _cut, _putOff;
        private int _down = -1;
        private int _ahead, _heldBefore; // host: volleys in which an arrow after the last one waited
        private float _releaseAt;
        private bool _inVolley; // host: one of those with bad words runs
        private const string Friend = "friend", FriendSays = "friend-says";
        private const float BehindSec = 0.5f, ChargesSec = 20f;
        private readonly List<long> _back = new List<long>(); // when each charge of the host's wizard came back here, by the host's clock
        private readonly List<float> _pictures = new List<float>(); // ms: for each, the two pictures before it was seen here
        private float _pictureBefore;
        private int _had = -1, _clock = -1;
        private string _backThere = "";
        private int _most;

        public VolleyEdgeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PressQueue), nameof(PressQueue.WaitsForShot)),
                    prefix: new HarmonyMethod(typeof(VolleyEdgeProof), nameof(CountWaits)));
            else InputCapture.SetScriptedProvider(Poll);
        }

        // Before the answer, so that it also counts without the fix.
        private static void CountWaits(PressQueue __instance, bool owed)
        {
            if (!owed || __instance.NextSeq == _lastWait) return;
            _lastWait = __instance.NextSeq;
            _waits++;
        }

        private int Arrows => _before < 0 ? 0 : VolleyShots.Total[Guest] - _before;
        private int Up => _before < 0 ? 0 : VolleyShots.Upwards[Guest] - _upBefore;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            Order("arm");
            yield return Until("guest-has-the-volley", 30f, () => GuestSays() == "ready" && HasVolley(Wizard(Guest)));
            Order("go");
            yield return Within(LimitSec, () => Said(0) >= Volleys + WordVolleys);
            yield return Wait(SettleSec);
            _fired[0] = Arrows;
            _fired[1] = Said(1);
            _up[0] = Up;
            _up[1] = Said(2);
            _ways = VolleyShots.Ways[Guest];
            string[] words = GuestSays().Split(',');
            if (words.Length == 4) long.TryParse(words[3], out _guestWays);
            NetManager.ShotWordsLateMs = 0;
            yield return FriendsCharges();
        }

        private IEnumerator FriendsCharges()
        {
            var wizard = Wizard(0);
            if (!HasVolley(wizard)) yield break;
            var volley = wizard.assignedSkills[VolleySlot];
            yield return Within(ChargesSec, () => IsFree(wizard) && !volley.cooldownRef.OnChargeDelay);
            volley.cooldownRef.Reset();
            _most = volley.cooldownRef.MaxChargeCount;
            yield return Wait(SettleSec);
            Order(Friend);
            yield return Until("guest-watches", ChargesSec, () => GuestSays() == "ready");
            volley.cooldownRef.chargeCount = 0;
            PlayerStateSync.CountMissing(wizard, volley);
            yield return Within(ChargesSec, () => volley.cooldownRef.chargeCount >= _most);
            yield return Wait(SettleSec);
            Order(FriendSays);
            yield return Until("guest-has-watched", ChargesSec, () => GuestSays().StartsWith("at", StringComparison.Ordinal));
            _backThere = GuestSays();
        }

        // Both screens. The guest's clock is put back each time it begins.
        private void WatchFriend()
        {
            float picture = Time.unscaledDeltaTime * 1000f, two = picture + _pictureBefore;
            _pictureBefore = picture;
            var cooldown = Wizard(0)?.assignedSkills[VolleySlot]?.cooldownRef;
            if (cooldown == null) return;
            if (_had >= 0 && cooldown.chargeCount > _had)
            {
                _back.Add(NetManager.LocalClockMs + (Test.IsHostRole ? 0 : NetManager.HostClockOffsetMs));
                _pictures.Add(two);
            }
            _had = cooldown.chargeCount;
            if (Test.IsHostRole || cooldown.chargeCount >= cooldown.MaxChargeCount || cooldown.remainingTimeStopwatchID == _clock) return;
            _clock = cooldown.remainingTimeStopwatchID;
            Diagnostics.SyncRecorder.StepApart("a charge comes back later");
            ChaosStopwatch.ReduceTimeRemaining(_clock, -BehindSec);
        }

        private void JudgeFriend()
        {
            // The guest's "at time:pictures time:pictures". It looks at the beginning of a picture, so what a message brought waits for the end of one that had begun, and for the next.
            var there = _backThere.Split(' ').Skip(1).Select(word => word.Split(':')).ToList();
            var late = there.Take(_back.Count).Select((t, i) => long.Parse(t[0], CultureInfo.InvariantCulture) - _back[i]).ToList();
            var limits = there.Take(_back.Count).Select(t => TimeLimit.OfTheStream().And("for two pictures there", float.Parse(t[1], CultureInfo.InvariantCulture))).ToList();
            string detail = $"charges came back on the guest's screen after the host's by {string.Join(", ", late.Select((ms, i) => $"{ms} ms ({limits[i]})").ToArray())}; "
                + $"{_back.Count} of {_most} on the host's, {there.Count} on the guest's";
            if (_most > 1 && _back.Count == _most && there.Count == _most && limits.Select((limit, i) => limit.Holds(late[i])).All(right => right)) Test.Pass("friends-charges", detail);
            else Test.Fail("friends-charges", detail);
        }

        // Of the guest's "volleys,arrows,arrows upwards,ways".
        private int Said(int which)
        {
            string[] words = GuestSays().Split(',');
            return words.Length == 4 && int.TryParse(words[which], out int number) ? number : 0;
        }

        private static bool HasVolley(Player wizard) => wizard.assignedSkills[VolleySlot] != null && wizard.assignedSkills[VolleySlot].skillID == Volley;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            if (_before < 0)
            {
                _before = VolleyShots.Total[Guest];
                _upBefore = VolleyShots.Upwards[Guest];
                VolleyShots.Ways[Guest] = 0;
            }
            if (order[1] == Friend || order[1] == FriendSays)
            {
                _go = false;
                if (isNew && order[1] == Friend)
                {
                    _back.Clear();
                    _pictures.Clear();
                    _had = _clock = -1;
                }
                WatchFriend();
                if (!Test.IsHostRole) Answer(order, order[1] == Friend ? "ready" : "at " + string.Join(" ", _back.Select((t, i) => t + ":" + _pictures[i].ToString("F0", CultureInfo.InvariantCulture)).ToArray()));
                return;
            }
            if (Test.IsHostRole) PutOff(wizard);
            else if (order[1] == "arm") Arm(order, wizard);
            else
            {
                _go = true;
                Answer(order, _volleys + "," + Arrows + "," + Up + "," + VolleyShots.Ways[Guest]);
            }
        }

        private void Arm(string[] order, Player wizard)
        {
            if (HasVolley(wizard)) Answer(order, "ready");
        }

        private static bool IsAhead(int volley) => volley % 2 == 1;

        // Host: once in each volley, after the arrow before the last, or after the last if it is to be ahead.
        private void PutOff(Player wizard)
        {
            if (!(wizard.fsm.currentState is Player.ShootFireArc volley))
            {
                if (_putOff && IsAhead(_seen) && VolleyShots.Held[Guest] > _heldBefore) _ahead++;
                if (_putOff || _seen >= Volleys && _inVolley) _seen++;
                _putOff = false;
                if (_seen >= Volleys && _wordWaits < 0)
                {
                    NetManager.ShotWordsLateMs = WordsLateMs;
                    _wordWaits = VolleyShots.Held[Guest];
                }
                _inVolley = false;
            }
            else if (_seen >= Volleys) _inVolley = true;
            else if (!_putOff && VolleyShots.FiredBy(Guest) == (IsAhead(_seen) ? CutAfter : CutAfter - 1))
            {
                _putOff = true;
                _heldBefore = VolleyShots.Held[Guest];
                ChaosStopwatch.ReduceTimeRemaining(volley.shotStopwatchID, IsAhead(_seen) ? EarlySec : -LateSec);
            }
        }

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (_down >= 0)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(InputCapture.GameplayActions[_down]);
                if (!held) _down = -1;
                return state;
            }
            if (!_go || Wizard(0) == null || Own == null) return state;
            // Not at the host, and the other way after each arrow.
            state.AimVector = (_volleys + VolleyShots.FiredBy(Guest)) % 2 == 0 ? Vector2.up : Vector2.down;
            if (Own.fsm.currentState is Player.ShootFireArc)
            {
                if (_cut || VolleyShots.FiredBy(Guest) < CutAfter) return state;
                if (_lastArrow < 0f) _lastArrow = now;
                if (IsAhead(_volleys) && now - _lastArrow < AheadCutSec) return state;
                _cut = true;
                _volleys++;
                state.MoveVector = state.AimVector;
                Press(state, DashSlot, now);
                return state;
            }
            _cut = false;
            _lastArrow = -1f;
            if (_volleys >= Volleys + WordVolleys || !IsFree(Own)) return state;
            var volley = Own.assignedSkills[VolleySlot].cooldownRef;
            if (volley.chargeCount >= volley.MaxChargeCount && Own.assignedSkills[DashSlot].IsReady()) Press(state, VolleySlot, now);
            return state;
        }

        private void Press(InputState state, int skill, float now)
        {
            string button = InputCapture.GameplayActions[skill];
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = skill;
            _releaseAt = now + TapSec;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            string counts = $"{_fired[1]} arrows on the guest's screen, {_fired[0]} on the host's";
            int held = _wordWaits < 0 ? 0 : VolleyShots.Held[Guest] - _wordWaits;
            if (_ways == _guestWays && held >= WordVolleys) Test.Pass("each-arrow-the-same-way", $"also with late and lost words, for which a copy's arrow waited in {held} frames");
            else Test.Fail("each-arrow-the-same-way", $"the order of the ways {(_ways == _guestWays ? "is the same" : "differs")}; frames of waiting with bad words: {held}");
            if (_fired[1] >= (Volleys + WordVolleys) * CutAfter && _fired[0] == _fired[1]) Test.Pass("every-arrow-on-the-host", counts);
            else Test.Fail("every-arrow-on-the-host", counts);
            string ways = $"{_up[1]} of them upwards on the guest's screen, {_up[0]} on the host's";
            if (_up[1] > 0 && _up[1] < _fired[1] && _up[0] == _up[1]) Test.Pass("every-arrow-the-same-way", ways);
            else Test.Fail("every-arrow-the-same-way", ways);
            JudgeFriend();
            // If the host was never behind, nothing was tested.
            if (_waits >= Expected) Test.Pass("was-behind", $"the host had fired one fewer before {_waits} dashes");
            else Test.Fail("was-behind", $"the host had fired one fewer before {_waits} dashes, expected {Expected}");
            if (_ahead >= Expected) Test.Pass("was-ahead", $"in {_ahead} volleys the host's next arrow waited for the guest's");
            else Test.Fail("was-ahead", $"in {_ahead} volleys the host's next arrow waited for the guest's, expected {Expected}");
        }
    }
}
#endif
