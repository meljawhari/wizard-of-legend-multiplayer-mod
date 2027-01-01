#if DEBUG
using System.Collections;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // old-level   an enemy appears on the host after it has ordered the next level, and the host is slow to load that
    //   guest-was-first        the guest had the next level while the host still stood in the old one
    //   nobody-from-before     no such enemy on the guest's next level
    // The host's recording leaves the straggler out, the guest's does not: one that got through also shows in the comparison.
    // Versus has no enemies.
    //
    // Without the fix: in Network/EnemyStateSync.cs, HostTell:   if (_leaving)   ->   if (false && _leaving)
    // Expected then: guest-was-first passes, nobody-from-before fails with "first 1".
    [Scenario("old-level")]
    internal sealed class OldLevelProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Straggler = "Knight"; // a room without knights, always the same
        private const int StallMs = 3000; // with the load after it below what ends a connection (5 s)
        private const float LimitSec = 20f, ShownSec = 2f;
        private const int FramesUntilFilled = 30;

        private bool _armed, _spawned, _first;
        private int _oldScene, _newFrame;
        private string _said = "";

        public OldLevelProof(IScenarioHost test) : base(test, false) { }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
            _armed = true;
            yield return Load(Scene);
            yield return Wait(ShownSec);
            Order("count");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            _said = GuestSays();
        }

        protected override void EachFrame()
        {
            if (!Test.IsHostRole || !_armed || _spawned || GameController.queuedLevelName == string.Empty) return;
            _spawned = true;
            Order("stall");
            // While it is being spawned, so that nothing else is left out.
            Diagnostics.SyncRecorder.LeftOut = enemy => enemy.name.StartsWith(Straggler);
            Enemy.Spawn(Straggler, Wizard(0).transform.position + 3f * Vector3.up, Level.levelContainer, false, true, false, true, false);
            Diagnostics.SyncRecorder.LeftOut = null;
            LaneLink.Nap(StallMs);
            Order("go-on");
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole) return;
            int scene = SceneManager.GetActiveScene().GetHashCode();
            switch (order[1])
            {
                case "arm":
                    _oldScene = scene;
                    _newFrame = Time.frameCount;
                    Answer(order, "ready");
                    break;
                case "stall":
                    if (scene == _oldScene) _newFrame = Time.frameCount;
                    else if (Time.frameCount > _newFrame + FramesUntilFilled) _first = true;
                    break;
                case "count":
                    int stragglers = 0;
                    foreach (var enemy in SceneThings.All<Enemy>())
                        if (enemy.name.StartsWith(Straggler)) stragglers++;
                    Answer(order, $"{(_first ? "first" : "later")} {stragglers}");
                    break;
            }
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            if (_spawned && _said.StartsWith("first")) Test.Pass("guest-was-first", _said);
            else Test.Fail("guest-was-first", $"nothing was tested: spawned {_spawned}, guest says '{_said}'");
            if (_said.EndsWith(" 0")) Test.Pass("nobody-from-before", _said);
            else Test.Fail("nobody-from-before", $"guest says '{_said}'");
        }
    }
}
#endif
