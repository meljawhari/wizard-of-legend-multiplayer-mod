#if DEBUG
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // One lap of play over a bad connection. The scenario name is "fault-<profile>", with "-versus"
    // at the end for versus; the harness must run it with that same profile (see suites/faults.txt).
    //
    // Passes only if
    //   - the fault was there: the round trip is as slow as the profile makes it, and a dropout was
    //     both triggered by its moment and felt as silence on the host;
    //   - ten seconds later every guest shows what the host shows for ten seconds. Nobody may lose
    //     the session, except after a dropout longer than the mod waits for a silent player: then
    //     every guest must end at the title screen and be told why, or with "-rejoin" come back
    //     without help, as the same player, and match the host again;
    //   - the lap then goes on to its end, so nobody was left behind in a dead session.
    // Every wait has a time limit, so a hang fails by the name of the step that hung.
    [Scenario("fault-wan-100")]
    [Scenario("fault-wan-200")]
    [Scenario("fault-lossy-5")]
    [Scenario("fault-jitter-50")]
    [Scenario("fault-bandwidth-256k")]
    [Scenario("fault-dropout-2s-on-mid-load")]
    [Scenario("fault-dropout-on-purchase")]
    [Scenario("fault-dropout-on-death")]
    [Scenario("fault-dropout-on-boss-start")]
    [Scenario("fault-dropout-8s-on-death")]
    [Scenario("fault-dropout-8s-on-death-rejoin")]
    [Scenario("fault-wan-100-versus")]
    [Scenario("fault-wan-200-versus")]
    [Scenario("fault-lossy-5-versus")]
    [Scenario("fault-jitter-50-versus")]
    [Scenario("fault-bandwidth-256k-versus")]
    [Scenario("fault-dropout-2s-on-mid-load-versus")]
    [Scenario("fault-dropout-on-death-versus")]
    [Scenario("fault-dropout-on-round-end-versus")]
    [Scenario("fault-dropout-8s-on-round-end-versus")]
    internal sealed class FaultProof : SoakSession
    {
        private const string VersusSuffix = "-versus";
        private const string RejoinSuffix = "-rejoin";
        private const float FightSec = 20f;
        private const float ShortFightSec = 3f; // when the script's kill must be the first death
        private const int WatchdogMs = 5000;    // NetManager gives up on a silent player after this
        private const float FeltShare = 0.7f;   // of the dropout's length

        // Twice the delayMs of each profile in tools/NetChaos/profiles. The others add 25 ms each way.
        private static readonly Dictionary<string, int> RoundTripMs = new Dictionary<string, int>
        {
            { "wan-100", 100 }, { "wan-200", 200 }, { "jitter-50", 120 },
        };
        private const int UsualRoundTripMs = 50;

        private readonly string _profile;
        private readonly string _moment = "";   // empty: the fault is there all the time
        private readonly int _dropoutMs;
        private readonly bool _rejoin;
        private bool _checked;

        public FaultProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith(VersusSuffix))
        {
            _profile = test.ScenarioName.Substring("fault-".Length);
            if (Versus) _profile = _profile.Substring(0, _profile.Length - VersusSuffix.Length);
            _rejoin = _profile.EndsWith(RejoinSuffix);
            if (_rejoin) _profile = _profile.Substring(0, _profile.Length - RejoinSuffix.Length);
            int on = _profile.IndexOf("-on-");
            if (on >= 0)
            {
                _moment = _profile.Substring(on + "-on-".Length);
                _dropoutMs = _profile.StartsWith("dropout-2s-") ? 2000 : _profile.StartsWith("dropout-8s-") ? 8000 : 3000;
                FaultPoints.CutAt = _moment;
            }
            FaultPoints.Muted = true;
        }

        protected override string? CannotRun => FaultPoints.Port > 0 ? null
            : $"no network fault tool: run this with -Chaos {_profile}";

        private bool OutlastsWatchdog => _dropoutMs > WatchdogMs;
        protected override bool MayLoseConnection => OutlastsWatchdog;
        protected override bool ComesBack => _rejoin;
        protected override bool ChecksDuringFight => _moment == "" && !_checked;

        protected override IEnumerator Play()
        {
            if (!FaultPoints.Installed)
            {
                Abort("fault-points", "the hooks that report the moments are not installed");
                yield break;
            }
            FaultPoints.Muted = false;
            if (!Versus) yield return CoopLap(0);
            else
            {
                yield return Load(Arena.Scene);
                yield return After(FaultPoints.MidLoad);
                float fight = _moment == FaultPoints.Death ? ShortFightSec : FightSec;
                yield return Round(fight);
                // A second round shows that the match still goes on.
                yield return Round(fight);
            }
        }

        protected override IEnumerator After(string moment)
        {
            if (_checked || moment != _moment) yield break;
            _checked = true;

            if (_dropoutMs > 0)
            {
                // Dropouts are over when somebody is heard again; after a long one everybody is gone.
                yield return Until("fault-felt", 20f, () => FaultPoints.Count(_moment) > 0
                    && FaultPoints.LongestSilenceMs >= _dropoutMs * FeltShare
                    && (FaultPoints.SilentForMs < 500 || OutlastsWatchdog && NetManager.PeerSlotCount == 0));
                Test.Pass("fault-felt", $"{FaultPoints.LongestSilenceMs} ms of silence after \"{_moment}\"");
            }
            if (_rejoin)
            {
                yield return Until("everybody-came-back", ComeBackLimitSec + 10f, () => EveryGuest(g => g.CameBack));
                Test.Pass("everybody-came-back", $"{Guests} guest(s) in {SceneManager.GetActiveScene().name}");
                _givenUp = PressQueue.LoadoutsGivenUp;
                _hereBefore = PressQueue.LoadoutsHere;
            }
            yield return CheckSync();
            CheckRoundTrip();
            if (OutlastsWatchdog && !_rejoin && Party().Count > 1)
                Test.Fail("everybody-gave-up", $"{Party().Count - 1} guest(s) still in the session after {_dropoutMs} ms without a connection");

            if (!SomebodyLeft) yield break;
            // Allowed after a dropout. The host must have noticed, and its own game must still run.
            yield return Until("host-noticed", 30f, () => NetManager.PeerSlotCount == Party().Count - 1);
            Vector2? from = null;
            yield return Until("host-goes-on", 60f, () =>
            {
                var me = GameController.playerScripts[0];
                if (me == null || me.IsDead || LoadingScreen.loading || !NetManager.IsHost) { from = null; return false; }
                Say.Mode = BotMode.Stroll;
                Vector2 at = me.transform.position;
                from ??= at;
                return Vector2.Distance(from.Value, at) > 1f;
            });
            Test.Pass("host-goes-on", $"{Guests + 1 - Party().Count} guest(s) left with a message, the host walks on in {SceneManager.GetActiveScene().name}");
            EndScript();
        }

        // Host: a returned guest's press names a loadout that is here. If not, its first cast comes 0.3 s late on every other screen.
        // Without the fix: in RunRestore.cs leave PlayerConfigSync.TellAgain() out. Expected then: loadouts-known fails, and the comparison with it.
        private int _givenUp, _hereBefore;

        private void CheckRoundTrip()
        {
            if (NetManager.PeerSlotCount == 0) return;
            int least = RoundTripMs.TryGetValue(_profile, out int ms) ? ms : UsualRoundTripMs;
            // Jitter moves single packets either way.
            least = _profile == "jitter-50" ? UsualRoundTripMs : least * 9 / 10;
            string detail = $"round trip {NetManager.LastRttMs} ms, at least {least} expected with {_profile}";
            if (NetManager.LastRttMs >= least) Test.Pass("profile-active", detail);
            else Test.Fail("profile-active", detail);
        }

        protected override void Judge(bool isHost)
        {
            if (isHost)
            {
                if (_rejoin && _checked)
                {
                    int missed = PressQueue.LoadoutsGivenUp - _givenUp, here = PressQueue.LoadoutsHere - _hereBefore;
                    Test.None("loadouts-known", missed, missed + here, "presses of guests waited in vain for a loadout, since the guest returned");
                }
                if (!_checked) Test.Fail("fault-fired", $"the lap ended without \"{_moment}\", so nothing was tested");
                else if (_moment != "" && FaultPoints.Count(_moment) == 0) Test.Fail("fault-fired", $"\"{_moment}\" was never reported to the fault tool");
                else Test.Pass("fault-fired", _moment == "" ? "all the time" : $"at \"{_moment}\"");
            }
            else if (!WasChecked) Test.Fail("checked", "the test ended before this guest was compared with the host");
        }
    }
}
#endif
