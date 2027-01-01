#if DEBUG
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    internal enum Gate { Waiting, Open, Failed }

    // Checks every scenario makes at its ready gate, so that a wrong starting state fails
    // there, by name, and not as an unrelated check much later.
    internal static class ScenarioGates
    {
        internal const string HubScene = "PlayerRoom";

        // Loadout of the save sandbox's default profile, as slot0|slot1|slot2|slot3, "!" = signature.
        internal const string DefaultLoadout = "WindSlashBasic|Dash|ShootFireArc|ShootFireball!";

        private const int LoadoutSlots = 4;

        // A wizard has no arcana until its Player.Start has run, and a remote wizard may still
        // be reconciled by PlayerConfigSync (one wizard per second).
        private const float LoadoutSettleSec = 8f;

        private static float _waitingSince = -1f;
        private static float _lastPoll = -10f;

        // The hub ready gate: right scene at once, and every wizard present on this instance has the
        // default loadout within LoadoutSettleSec. Poll it every tick once the wizards are present.
        // Failed means the check is logged and finish was called: h.Finish, unless the scenario
        // has its own clean-up.
        internal static Gate PollHub(IScenarioHost h, float now, System.Action? finish = null)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != HubScene)
            {
                h.Fail("hub-scene", $"expected {HubScene}, got {scene}");
                (finish ?? h.Finish)();
                return Gate.Failed;
            }
            if (now - _lastPoll > 1f) _waitingSince = now; // first poll, or the wizards were gone
            _lastPoll = now;
            string? wrong = LoadoutMismatch(DefaultLoadout);
            if (wrong != null)
            {
                if (now - _waitingSince < LoadoutSettleSec) return Gate.Waiting;
                h.Fail("hub-loadout", $"expected {DefaultLoadout}, got {wrong}");
                (finish ?? h.Finish)();
                return Gate.Failed;
            }
            h.Pass("hub-loadout", $"every wizard in {HubScene} has {DefaultLoadout}");
            return Gate.Open;
        }

        internal static string LoadoutOf(Player p)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < LoadoutSlots; i++)
            {
                if (i > 0) sb.Append('|');
                var s = p.assignedSkills != null && i < p.assignedSkills.Length ? p.assignedSkills[i] : null;
                if (s != null) sb.Append(s.skillID).Append(s.isSignature ? "!" : "");
            }
            return sb.ToString();
        }

        private static string? LoadoutMismatch(string expected)
        {
            var scripts = GameController.playerScripts;
            int seen = 0;
            for (int i = 0; scripts != null && i < scripts.Length; i++)
            {
                if (scripts[i] == null) continue;
                seen++;
                string actual = LoadoutOf(scripts[i]);
                if (actual != expected) return $"{actual} on slot {i}";
            }
            return seen > 0 ? null : "no wizards";
        }
    }

    // Holds the host in the hub until every guest has passed its own ready gate. Without it the
    // host leaves for the next scene as soon as its wizards exist, and guests never see the hub.
    // Guests tap Confirm (a no-op in PlayerRoom) through the real input relay.
    internal sealed class HubRendezvous
    {
        private const string Button = "Confirm";
        private const float BeatSec = 0.5f;
        private const float TimeoutSec = 30f;

        private readonly int _clients;
        private readonly bool[] _latched = new bool[NetManager.MaxSlots];
        private float _nextBeat;
        private bool _pressed;

        public HubRendezvous(int clients) { _clients = clients; }

        // Guest, from the scripted input provider, while waiting for the host to leave the hub.
        public void Beat(InputState state)
        {
            if (_pressed)
            {
                _pressed = false;
                state.ReleasedButtons.Add(Button);
            }
            else if (Time.unscaledTime >= _nextBeat)
            {
                _nextBeat = Time.unscaledTime + BeatSec;
                _pressed = true;
                state.PressedButtons.Add(Button);
                state.HeldButtons.Add(Button);
            }
        }

        // Host, every tick. A guest that never reports in fails the run.
        public Gate Poll(IScenarioHost h, float waitedSec)
        {
            int count = 0;
            for (int s = 1; s <= _clients; s++)
            {
                if (NetManager.RemoteInputs[s].PressedButtons.Contains(Button)) _latched[s] = true;
                if (_latched[s]) count++;
            }
            if (count == _clients)
            {
                h.Pass("rendezvous", $"{count}/{_clients} guests ready in the hub");
                return Gate.Open;
            }
            if (waitedSec <= TimeoutSec) return Gate.Waiting;
            h.Fail("rendezvous", $"only {count}/{_clients} guests ready in the hub within {TimeoutSec:F0}s");
            h.Finish();
            return Gate.Failed;
        }
    }
}
#endif
