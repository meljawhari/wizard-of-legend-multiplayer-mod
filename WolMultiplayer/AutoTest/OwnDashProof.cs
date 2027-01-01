#if DEBUG
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // own-dash / own-dash-versus: a guest dashes there and back twelve times. In the first eight its game shows pictures of 70 ms meanwhile. The mod may put the own wizard to the host's place
    // at once then, as it may after a refused cast (OwnActionPrediction.IsElsewhere). In every other dash the picture is slow before its input goes out (as three of four slow
    // ones in play), in the others after it.
    // In the last four the host's game has one such picture: in the middle of the dash, and just as its press arrives, in turn.
    //   dashed                 every dash went its way, and each of the first eight had a picture of 60 ms or more
    //   host-was-slow          so had the host in each of the last four
    //   never-back             from no picture to the next did the own wizard go back by more than 0.8 units
    //   Without the fix (PositionHistory.TryGetNear: "back" and "on" are 0): the host's wizard dashes on under the last input for all of the long picture, or began its dash
    //   later by it. The own one is put about 2 units aside and in the next picture back (moments-versus 2026-12-29_13-06-24, 99.5 s; with "on" alone own-dash
    //   2026-12-29_14-33-25: two of four dashes, each time by 2).
    //   The dashes come 1.7 s apart: at 2 s the third came just as the first one's charge was back after 4 s, on the host with its gust and on the guest without.
    //   The host's picture: without PositionHistory.HostHas (return at once) the host's news names inputs that its wizard has not lived through yet. Expected then: never-back
    //   fails in the last four; not run. Without "on += under" there: the two with the slow picture in the middle, by 1.5 and 2.1 (own-dash 2026-12-29_16-34-54).
    [Scenario("own-dash", -1)]
    [Scenario("own-dash-versus", 2)]
    internal sealed class OwnDashProof : HubScenario
    {
        private const int Dashes = 12, OwnSlow = 8, NapMs = 70, Dasher = 1;
        private const float FirstAt = 2f, EverySec = 1.7f, StandsAfterSec = 1f, DoneAt = FirstAt + Dashes * EverySec;
        private const float Free = 7f;        // a dash goes 5 units, and the wizard slides on for one
        private const float LeastDash = 3f, LongSec = 0.06f, MostBack = 0.8f;

        private readonly float[] _back = new float[Dashes], _went = new float[Dashes], _picture = new float[Dashes];
        private ScenarioTimeline? _script;
        private Vector2 _way = Vector2.right, _start;
        private int _dash = -1;
        private float _from, _dashedAt;
        private readonly System.Collections.Generic.List<float> _hostsPictures = new System.Collections.Generic.List<float>();
        private int _hostsNap = OwnSlow - 1; // host: the last dash with a slow picture
        private bool _dashes, _runs, _napsLater, _napped;

        public OwnDashProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            if (!host.IsHostRole) Pump.Add(996, "own dash", NapLater); // the frame's input has gone out (994)
        }

        private void NapLater()
        {
            if (!_napsLater) return;
            _napsLater = false;
            LaneLink.Nap(NapMs);
        }

        private bool Own => NetManager.OwnSlot == Dasher;

        protected override void Begin(float now)
        {
            _from = Time.unscaledTime;
            if (!Own) return;
            Vector2 at = GameController.playerScripts[Dasher].transform.position;
            _way = new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down }.OrderByDescending(way =>
            {
                var wall = Physics2D.Raycast(at, way, Free, ChaosCollisions.layerAllWallAndObst);
                return wall.collider == null ? Free : wall.distance;
            }).First("a way to dash");
            _script = new ScenarioTimeline();
            for (int i = 0; i < Dashes; i++)
            {
                float starts = FirstAt + i * EverySec;
                float walks = i < OwnSlow ? 0.02f : 0.05f; // time for the host to see it walk before the press is there
                _script.Move(starts, starts + walks + 0.03f, i % 2 == 0 ? _way : -_way).Tap(starts + walks, "Skill1");
            }
        }

        protected override void Drive(InputState state)
        {
            if (_script == null) return;
            var now = _script.Poll(Time.unscaledTime - _from);
            state.MoveVector = now.MoveVector;
            state.PressedButtons.UnionWith(now.PressedButtons);
            state.HeldButtons.UnionWith(now.HeldButtons);
            state.ReleasedButtons.UnionWith(now.ReleasedButtons);
        }

        protected override bool Act(float now)
        {
            float since = Time.unscaledTime - _from;
            var wizard = GameController.playerScripts[Dasher];
            bool dashes = wizard.fsm.currentState is Player.BaseDashState;
            if (!Own) return HostActs(wizard, dashes, since);
            if (dashes && !_dashes && _dash < Dashes - 1)
            {
                _dash++;
                _dashedAt = Time.unscaledTime;
                _start = wizard.transform.position;
                _way = wizard.movement.dashVector.normalized;
            }
            else if (dashes && _dash >= 0) _picture[_dash] = Mathf.Max(_picture[_dash], Time.unscaledDeltaTime);
            _dashes = dashes;
            if (_dash >= 0 && Time.unscaledTime - _dashedAt <= StandsAfterSec)
            {
                float went = Vector2.Dot((Vector2)wizard.transform.position - _start, _way);
                _back[_dash] = Mathf.Max(_back[_dash], _went[_dash] - went);
                _went[_dash] = went;
            }
            if (dashes)
            {
                OwnActionPrediction.IsElsewhere();
                if (_dash >= OwnSlow) { }
                else if (_dash % 2 == 0) LaneLink.Nap(NapMs);
                else _napsLater = true;
            }
            if (since < DoneAt) return false;
            string all = "", missing = "", back = "";
            bool dashed = _dash == Dashes - 1;
            if (!dashed) missing = $"only {_dash + 1} of {Dashes} dashes; ";
            for (int i = 0; i < Dashes; i++)
            {
                string one = $"dash {i + 1} ({(i < OwnSlow ? "own picture slow" : i % 2 == 0 ? "the host's slow in it" : "the host's slow as it began")}): ";
                if (i <= _dash && _went[i] < LeastDash) missing += one + string.Format(CultureInfo.InvariantCulture, "only {0:F2} units; ", _went[i]);
                if (i <= _dash && i < OwnSlow && _picture[i] < LongSec) missing += one + string.Format(CultureInfo.InvariantCulture, "its longest picture was {0:F0} ms; ", _picture[i] * 1000f);
                if (_back[i] > MostBack) back += one + string.Format(CultureInfo.InvariantCulture, "back by {0:F2}; ", _back[i]);
                all += string.Format(CultureInfo.InvariantCulture, "{0:F2} units, back by {1:F2}, a picture of {2:F0} ms; ", _went[i], _back[i], _picture[i] * 1000f);
            }
            dashed &= missing == "";
            if (missing != "") missing = "MISSING: " + missing + "all: ";
            Check("dashed", dashed, $"{missing}{_dash + 1} of {Dashes} dashes: {all}at least {LeastDash} units, and {LongSec * 1000f:F0} ms in the first {OwnSlow}");
            Check("never-back", dashed && back == "", (back == "" ? "" : "WENT BACK: " + back + "all: ") + (dashed ? "" : "not all was tested, see dashed: ") + all + $"at most {MostBack} back");
            return true;
        }

        private bool HostActs(Player copy, bool dashes, float since)
        {
            if (_napped) _hostsPictures.Add(Time.unscaledDeltaTime);
            _napped = false;
            bool runs = copy.fsm.currentStateName == "Run", begins = dashes && !_dashes, sets = runs && !_runs;
            if (begins) _dash++;
            _dashes = dashes;
            _runs = runs;
            // It walks for a moment before each dash: the press arrives in the picture that begins then.
            int now = begins && _dash % 2 == 0 ? _dash : sets && _dash % 2 == 0 ? _dash + 1 : -1;
            if (now > _hostsNap && now < Dashes)
            {
                _hostsNap = now;
                _napped = true;
                LaneLink.Nap(NapMs);
            }
            if (since < DoneAt) return false;
            string all = string.Join(", ", _hostsPictures.Select(sec => (sec * 1000f).ToString("F0", CultureInfo.InvariantCulture)).ToArray());
            Check("host-was-slow", _hostsPictures.Count == Dashes - OwnSlow && _hostsPictures.All(sec => sec >= LongSec),
                $"{_dash + 1} dashes; pictures of {all} ms in the last {Dashes - OwnSlow}, at least {LongSec * 1000f:F0} each");
            return true;
        }
    }
}
#endif
