#if DEBUG
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // wall-rises / wall-rises-versus: something solid rises where the host's wizard stands, on the guest's screen alone, as a pillar of
    // the earth boss that throws the two a different way. The game's physics throws the copy out again and again. In no
    // picture may it stand elsewhere than on the host.
    // At 144 pictures a second (suite file): at 60 nearly every one has news of the host, which puts the copy right anyway.
    // Without the fix (WizardCopies.StaysInPlace) both of the guest's checks fail.
    [Scenario("wall-rises", -1)]
    [Scenario("wall-rises-versus", 2)]
    internal sealed class WallRisesProof : HubScenario
    {
        private const int Thrown = 0;
        private const float RisesAt = 2f, FallsAt = 5f, DoneAt = 6f, Side = 1.5f, Within = 0.15f;

        private float _from, _farthest;
        private int _pictures, _before;
        private bool _moved, _acts;
        private GameObject? _wall;

        public WallRisesProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            if (!host.IsHostRole) Pump.Add(997, "wall watch", Look); // what is drawn
        }

        protected override void Begin(float now)
        {
            _from = now;
            _before = WizardCopies.PutBack[Thrown];
            _acts = true;
        }

        protected override bool Act(float now)
        {
            var wizard = GameController.playerScripts[Thrown];
            _moved |= IsActing(wizard);
            if (!IsHost)
            {
                if (_wall == null && now - _from >= RisesAt && now - _from < FallsAt) Rise(wizard);
                if (_wall != null && now - _from >= FallsAt) Object.Destroy(_wall);
            }
            if (now - _from < DoneAt) return false;

            _acts = false;
            Check("stands-still", !_moved, _moved ? "the wizard did something else" : "the host's wizard only stood there");
            if (IsHost) return true;
            int back = WizardCopies.PutBack[Thrown] - _before;
            Check("was-thrown", back > 0, $"put back {back} times");
            Check("stays-in-place", _pictures > 0 && _farthest <= Within, $"at most {_farthest:F2} units off in {_pictures} pictures");
            return true;
        }

        private void Rise(Player wizard)
        {
            Diagnostics.SyncRecorder.StepApart("a wall rises in the host's wizard");
            Vector2 at = wizard.transform.position;
            foreach (var body in wizard.GetComponentsInChildren<Collider2D>())
                if (!body.isTrigger && body.attachedRigidbody == wizard.rigidbody2D) at = body.bounds.center;
            _wall = new GameObject("WallRises") { layer = LayerMask.NameToLayer("Wall") };
            _wall.transform.position = at + new Vector2(0.3f, 0.1f); // not in the middle: that has no way out
            var wall = _wall.AddComponent<BoxCollider2D>();
            wall.size = new Vector2(Side, Side);
            // The own wizard may stand close by.
            foreach (var body in GameController.playerScripts[NetManager.OwnSlot].GetComponentsInChildren<Collider2D>())
                Physics2D.IgnoreCollision(wall, body);
        }

        private void Look()
        {
            if (!_acts || _wall == null) return;
            var wizard = GameController.playerScripts[Thrown];
            if (wizard == null) return;
            _pictures++;
            _farthest = Mathf.Max(_farthest, Vector2.Distance(wizard.transform.position, PlayerStateSync.LastStreamPos[Thrown]));
        }
    }
}
#endif
