#if DEBUG
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // run-stall / run-stall-versus: a guest runs to one side and back, six times, and as it sets out the host's game stands still for half a second. The host's wizard has lost
    // that way for good, about four units, and the own one must be led to it while it still runs.
    //   host-stood-still       the host's game did so in every run, for 0.4 s or more by its own clock
    //   put-right              by the first news after it the two were at least 1.5 units apart, and HomeSec later they were together again (Together), in every run
    //   Without the fix (PositionHistory.TryGetNear: staysBehind is false): for half a second after the picture the mod takes a place that the own wizard was at half a second ago
    //   for the same place. Expected then: put-right fails, 0.9 to 1.0 s (PositionHistoryTests.ARunIsPutRightSoonAfterAHostThatStoodStill; soak-versus-4p 2026-12-29_22-02-09, 1866 s).
    //   HomeSec is what that test allows, 0.6 s, and 0.15 s for the line and the pictures of two real games.
    [Scenario("run-stall", -1)]
    [Scenario("run-stall-versus", 2)]
    internal sealed class RunStallProof : HubScenario
    {
        private const int Runs = 6, StallMs = 500, Runner = 1;
        private const float FirstAt = 2f, EverySec = 5f, ThereSec = 0.65f, RunSec = 1.6f, DoneAt = FirstAt + Runs * EverySec;
        private const float HomeAfterSec = 2.4f, HomeBySec = 4.4f; // in each round: then it walks back to where it began
        private const float LeastApart = 1.5f, Together = 0.8f, HomeSec = 0.75f, StoodSec = 0.4f;
        private const float NoNewsSec = 0.3f, Near = 0.4f, Ahead = 6.5f, Behind = 5f; // behind: that is where the host's wizard gets to

        private readonly float[] _apart = new float[Runs], _homeAfter = new float[Runs];
        private readonly List<float> _stood = new List<float>(); // host
        private Vector2 _start, _way = Vector2.right, _lastHost;
        private float _from, _heardAt, _newsAt = -1f, _nextStall;
        private int _run = -1;
        private ushort _applied;
        private bool _walksHome, _stalls;

        public RunStallProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            for (int i = 0; i < Runs; i++) _homeAfter[i] = -1f;
        }

        private static bool Own => NetManager.OwnSlot == Runner;
        private float Since => Time.unscaledTime - _from;

        protected override void Begin(float now)
        {
            _from = Time.unscaledTime;
            _heardAt = _from;
            _start = GameController.playerScripts[Runner].transform.position;
            if (!Own) return;
            _way = new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down }
                .OrderByDescending(way => Mathf.Min(Room(way, Ahead) - Ahead, Room(-way, Behind) - Behind)).First("a way to run");
        }

        private float Room(Vector2 way, float most)
        {
            var wall = Physics2D.Raycast(_start, way, most, ChaosCollisions.layerAllWallAndObst);
            return wall.collider == null ? most : wall.distance;
        }

        protected override void Drive(InputState state)
        {
            if (!Own || Since < FirstAt || Since >= DoneAt) return;
            float into = (Since - FirstAt) % EverySec;
            if (into < RunSec)
            {
                state.MoveVector = into < ThereSec ? _way : -_way;
                _walksHome = true;
            }
            else if (_walksHome && into >= HomeAfterSec && into < HomeBySec)
            {
                Vector2 home = _start - (Vector2)GameController.playerScripts[Runner].transform.position;
                if (home.magnitude > Near) state.MoveVector = home.normalized;
                else _walksHome = false;
            }
        }

        protected override bool Act(float now)
        {
            return Own ? GuestActs() : HostActs();
        }

        private bool GuestActs()
        {
            int run = Mathf.FloorToInt((Since - FirstAt) / EverySec);
            if (Since >= FirstAt && run < Runs)
            {
                if (run != _run)
                {
                    _run = run;
                    _newsAt = -1f;
                    _heardAt = Time.unscaledTime;
                }
                Vector2 host = PlayerStateSync.LastStreamPos[Runner];
                float apart = Vector2.Distance(host, GameController.playerScripts[Runner].transform.position);
                if (PlayerStateSync.AppliedInputSeq != _applied || host != _lastHost)
                {
                    if (_newsAt < 0f && Time.unscaledTime - _heardAt >= NoNewsSec) _newsAt = Time.unscaledTime;
                    _applied = PlayerStateSync.AppliedInputSeq;
                    _lastHost = host;
                    _heardAt = Time.unscaledTime;
                }
                if (_newsAt >= 0f && _homeAfter[run] < 0f)
                {
                    _apart[run] = Mathf.Max(_apart[run], apart);
                    if (_apart[run] >= LeastApart && apart <= Together) _homeAfter[run] = Time.unscaledTime - _newsAt;
                }
            }
            if (Since < DoneAt) return false;
            string all = "", late = "";
            for (int i = 0; i < Runs; i++)
            {
                string one = _apart[i] < LeastApart ? string.Format(CultureInfo.InvariantCulture, "run {0}: at most {1:F2} units apart, so nothing was tested; ", i + 1, _apart[i])
                    : _homeAfter[i] < 0f ? string.Format(CultureInfo.InvariantCulture, "run {0}: {1:F2} units apart and never together; ", i + 1, _apart[i])
                    : string.Format(CultureInfo.InvariantCulture, "run {0}: {1:F2} units apart, together after {2:F2} s; ", i + 1, _apart[i], _homeAfter[i]);
                all += one;
                if (_apart[i] < LeastApart || _homeAfter[i] < 0f || _homeAfter[i] > HomeSec) late += one;
            }
            Check("put-right", late == "", (late == "" ? "" : "NOT IN TIME: " + late + "all: ") + all + string.Format(CultureInfo.InvariantCulture, "at most {0} s", HomeSec));
            return true;
        }

        private bool HostActs()
        {
            if (_stalls) _stood.Add(Time.unscaledDeltaTime);
            _stalls = false;
            var copy = GameController.playerScripts[Runner];
            // It sets out from where it began; on its way home it comes from somewhere else, and that is less than EverySec after the last time.
            if (_stood.Count < Runs && Since >= FirstAt - 0.5f && Time.unscaledTime >= _nextStall && copy.fsm.currentStateName == "Run")
            {
                _nextStall = Time.unscaledTime + EverySec - 0.5f;
                _stalls = true;
                LaneLink.Nap(StallMs);
            }
            if (Since < DoneAt) return false;
            string all = string.Join(", ", _stood.Select(sec => sec.ToString("F2", CultureInfo.InvariantCulture)).ToArray());
            Check("host-stood-still", _stood.Count == Runs && _stood.All(sec => sec >= StoodSec), $"{_stood.Count} of {Runs} runs, pictures of {all} s, at least {StoodSec} each");
            return true;
        }
    }
}
#endif
