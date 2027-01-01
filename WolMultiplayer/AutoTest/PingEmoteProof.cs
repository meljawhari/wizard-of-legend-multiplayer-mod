#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ping-emote / ping-emote-3p: in the hub every player sends one mark and one expression, then
    // every guest floods the host. Each instance must get the honest two from everyone and only a
    // handful of the flood, and with the option off nothing can be sent. No expression may cover a name, and
    // some would have at their usual place: the marks raise the names up to there. Real key, mouse and
    // controller presses and the look need a person.
    [Scenario("ping-emote", 1)]
    [Scenario("ping-emote-3p", 2)]
    internal sealed class PingEmoteProof : IAutoTestScenario
    {
        private enum Phase { Boot, Join, Hub, Send, Done }

        private const byte SettingId = 16;
        private const float JoinTimeoutSec = 120f;
        private const float HubTimeoutSec = 210f;
        private const float RetrySec = 5f;
        private const float SendAt = 2f;
        private const float FloodAt = SendAt + Picture.HoldSec + 1f;   // after the picture; the limits are full again
        private const float CheckAt = FloodAt + 6f;
        private const float EndAt = CheckAt;
        private const float HostEndAt = EndAt + 6f; // the guests need the host for their checks
        private const int FloodCount = 40;
        private const int MostOfFlood = 6;  // the host's allowance plus refill while it arrives

        private readonly IScenarioHost _host;
        private readonly int _guests;
        private readonly F4HostBootstrapper _bootstrap;

        private Phase _phase = Phase.Boot;
        private float _start;
        private float _nextRetry;
        private bool _sent, _flooded, _checked;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public PingEmoteProof(IScenarioHost host, int guests)
        {
            _host = host;
            _guests = guests;
            _bootstrap = new F4HostBootstrapper(host, "hub-ready");
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(PingEmoteHud), "Draw"),
                postfix: new HarmonyMethod(typeof(PingEmoteProof), nameof(OnDrawn)));
        }

        private bool IsHost => _host.IsHostRole;

        // What really came on the screen. Every player's mark has its own color.
        private static readonly HashSet<Color> MarkColors = new HashSet<Color>();
        private static int _expressionsDrawn;
        private static float _drawnAt;

        private static void OnDrawn(int picture, Color color)
        {
            color.a = 1f;
            _drawnAt = Time.unscaledTime;
            if (picture == PingEmoteCodec.Marker) MarkColors.Add(color);
            else _expressionsDrawn++;
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "phase=" + _phase;
            switch (_phase)
            {
                case Phase.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(IsHost);
                    Enter(Phase.Join, now);
                    break;
                case Phase.Join: TickJoin(now); break;
                case Phase.Hub: TickHub(now); break;
                case Phase.Send: TickSend(now); break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _start = now;
        }

        private void Finish()
        {
            _phase = Phase.Done;
            F4Patches.UnpatchAll();
            _host.Finish();
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void TickJoin(float now)
        {
            if (!IsHost && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
            {
                _nextRetry = now + RetrySec;
                NetManager.StartClient(Plugin.HostIP.Value);
            }
            if (F4Mesh.Joined(IsHost, _guests))
            {
                _host.Pass("joined", IsHost ? $"{_guests} guests" : $"slot {InputCapture.LocalSlot}");
                Enter(Phase.Hub, now);
            }
            else if (now - _start > JoinTimeoutSec)
            {
                _host.Fail("joined", "no connection");
                Finish();
            }
        }

        private void TickHub(float now)
        {
            if (_bootstrap.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            var scripts = GameController.playerScripts;
            bool ready = SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading && scripts != null;
            for (int slot = 0; ready && slot <= _guests; slot++) ready = scripts![slot] != null;
            if (!ready)
            {
                if (now - _start > HubTimeoutSec)
                {
                    _host.Fail("hub-ready", "wizards missing");
                    Finish();
                }
                return;
            }
            if (ScenarioGates.PollHub(_host, now) != Gate.Open) return;
            _host.Pass("hub-ready", $"{_guests + 1} wizards");
            Enter(Phase.Send, now);
        }

        private void TickSend(float now)
        {
            float t = now - _start;
            if (!_sent && t >= SendAt)
            {
                _sent = true;
                CheckOff(); // in the same frame as what is sent with the option on, so it was the option that kept it back
                Vector2 at = (Vector2)GameController.playerScripts[InputCapture.LocalSlot].transform.position
                             + Vector2.up * 2f;
                bool mark = PingEmote.DebugSend(PingEmoteCodec.Marker, at);
                bool emote = PingEmote.DebugSend(3, Vector2.zero);
                Check("sent", mark && emote, $"mark={mark} emote={emote}");
                Picture.Take("ping-emote");
            }
            if (_sent && t < SendAt + Picture.HoldSec) KeepShown();
            if (!_flooded && t >= FloodAt)
            {
                _flooded = true;
                if (!IsHost) PingEmote.DebugFlood(FloodCount);
            }
            if (!_checked && t >= CheckAt)
            {
                _checked = true;
                CheckReceived();
            }
            if (t >= (IsHost ? HostEndAt : EndAt)) Finish();
        }

        // Marks and expressions last only a few seconds, less than the picture may take.
        private static void KeepShown()
        {
            float until = Time.unscaledTime + 1f;
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                if (PingEmote.Markers[slot].Until > 0f) PingEmote.Markers[slot].Until = until;
                if (PingEmote.Emotes[slot].Until > 0f) PingEmote.Emotes[slot].Until = until;
            }
        }

        private void CheckReceived()
        {
            for (int slot = 0; slot <= _guests; slot++)
            {
                if (slot == InputCapture.LocalSlot) continue;
                int marks = PingEmote.DebugMarksFrom[slot], emotes = PingEmote.DebugEmotesFrom[slot];
                Check("mark-from-" + slot, marks == 1, $"marks={marks}");
                // The host sends no flood; a guest's flood is all expressions.
                bool ok = slot == 0 ? emotes == 1 : emotes >= 2 && emotes <= 1 + MostOfFlood;
                Check("emotes-from-" + slot, ok, $"emotes={emotes} (flood of {(slot == 0 ? 0 : FloodCount)})");
            }
            Check("drawn", MarkColors.Count == _guests + 1 && _expressionsDrawn > 0,
                $"marks of {MarkColors.Count} players, {_expressionsDrawn} expressions");
            // The last of them lasts 2.5 s, and the check comes 6 s after it was sent.
            Check("gone-again", Time.unscaledTime - _drawnAt > 1f, $"the last mark or expression was drawn {Time.unscaledTime - _drawnAt:F1} s ago");
            _host.None("expressions-clear-of-names", PingEmoteHud.ExpressionsOnTags, PingEmoteHud.ExpressionsInTheWay,
                $"times an expression was on a name, of those that would have been at its usual place; {OffscreenIndicators.DrawnTags} names drawn, before the expressions in {PingEmoteHud.NamesCameFirst} pictures");
        }

        private void CheckOff()
        {
            bool before = Settings.GetBool(SettingId);
            Settings.Set(SettingId, false);
            bool sent = PingEmote.DebugSend(PingEmoteCodec.Marker, Vector2.zero);
            Settings.Set(SettingId, before);
            Check("off-sends-nothing", !sent, $"sent={sent}");
        }
    }
}
#endif
