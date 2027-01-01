#if DEBUG
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The ring under each wizard: co-op style on every instance, or the flag is out of sync.
    internal static class CoopMarkerCheck
    {
        internal static void Run(IScenarioHost host)
        {
            Report(host, "coop-flag", GameController.coopOn, $"coopOn={GameController.coopOn}");
            for (int slot = 0; slot < 2; slot++)
            {
                var player = GameController.playerScripts[slot];
                var marker = player != null ? player.playerMarker : null;
                if (marker == null) { host.Fail("marker-" + slot, "no marker"); continue; }
                var ring = (SpriteRenderer)AccessTools.Field(typeof(PlayerMarker), "spriteRenderer").GetValue(marker);
                var outline = (SpriteRenderer)AccessTools.Field(typeof(PlayerMarker), "outlineRenderer").GetValue(marker);
                var glow = (Sprite)AccessTools.Field(typeof(PlayerMarker), "glowSprite").GetValue(marker);
                Report(host, "marker-" + slot, outline.sprite == glow,
                    $"style={(outline.sprite == glow ? "co-op" : "single-player")} color={ring.color}");
            }
        }

        private static void Report(IScenarioHost host, string check, bool ok, string detail)
        {
            if (ok) host.Pass(check, detail);
            else host.Fail(check, detail);
        }
    }

    // mirror-probe: does the host's wizard, as drawn on the GUEST's screen, follow the host or
    // the guest? First only the guest acts, then only the host; the guest watches both wizards.
    // "early-join" additionally has the guest confirm its own character-select panel before the
    // host's wizard exists, exactly as pressing Confirm there does.
    internal sealed class MirrorProbe : IAutoTestScenario
    {
        private enum Phase { Boot, AwaitConnect, Setup, GuestActs, HostActs, Finished }

        private const float ActSec = 8f;
        private const float SettleSec = 1.5f;
        private static readonly Vector2 HostRestAim = Vector2.up;

        private readonly IScenarioHost _host;
        private readonly F4HostBootstrapper _boot;
        private readonly bool _earlyJoin;
        private Phase _phase = Phase.Boot;
        private float _phaseStart;
        private float _nextRetry;
        private bool _joinedEarly;
        private float _panelSeenAt = -1f;
        private float _nextTap;
        private bool _release;

        private int _samples, _hostWizardActed, _ownActed, _aimMismatch, _aimedElsewhere;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public MirrorProbe(IScenarioHost host, bool earlyJoin)
        {
            _host = host;
            _earlyJoin = earlyJoin;
            _boot = new F4HostBootstrapper(host, "host-bootstrap", menuIndex: 2);
            InputCapture.SetScriptedProvider(Poll);
        }

        private InputState Poll()
        {
            var s = new InputState { AimVector = _host.IsHostRole ? HostRestAim : Vector2.down };
            bool acting = _phase == (_host.IsHostRole ? Phase.HostActs : Phase.GuestActs);
            float now = Time.unscaledTime;
            float t = now - _phaseStart;
            if (!acting || t < SettleSec || t > ActSec - SettleSec) return s;

            s.AimVector = _host.IsHostRole ? Vector2.right : Vector2.left;
            if (_release)
            {
                s.ReleasedButtons.Add("Skill0");
                _release = false;
            }
            else if (now >= _nextTap)
            {
                _nextTap = now + 0.6f;
                s.PressedButtons.Add("Skill0");
                s.HeldButtons.Add("Skill0");
                _release = true;
            }
            return s;
        }

        public void Tick(float now)
        {
            switch (_phase)
            {
                case Phase.Boot:
                    Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} role={(_host.IsHostRole ? "host" : "client")} started");
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(_host.IsHostRole);
                    Enter(Phase.AwaitConnect, now);
                    break;

                case Phase.AwaitConnect:
                    if (F4Mesh.Joined(_host.IsHostRole, 1)) { Enter(Phase.Setup, now); break; }
                    if (!_host.IsHostRole && NetManager.State == ConnectionState.Idle && now >= _nextRetry)
                    {
                        _nextRetry = now + 5f;
                        F4Mesh.StartOurRole(false);
                    }
                    if (now - _phaseStart > 120f) Abort("joined");
                    break;

                case Phase.Setup:
                    _boot.Pump(now);
                    if (_earlyJoin && !_host.IsHostRole) TryEarlyJoin(now);
                    if (WizardsReady())
                    {
                        LogRouting("ready");
                        Enter(Phase.GuestActs, now);
                    }
                    else if (now - _phaseStart > 90f) Abort("wizards-ready");
                    break;

                case Phase.GuestActs:
                    Sample();
                    if (now - _phaseStart < ActSec) break;
                    if (!_host.IsHostRole)
                    {
                        // The own wizard acts by the same input that must not move the host's.
                        _host.None("host-wizard-ignores-guest-input", _hostWizardActed, _ownActed, "frames in which only the guest attacked had the host's wizard acting");
                        Check("guest-wizard-acts", _ownActed > 0, $"own wizard acted in {_ownActed}/{_samples} frames");
                        CheckAim();
                    }
                    ResetSamples();
                    Enter(Phase.HostActs, now);
                    break;

                case Phase.HostActs:
                    Sample();
                    if (now - _phaseStart < ActSec) break;
                    if (_host.IsHostRole) _host.Pass("host-done", "host attack window finished");
                    else
                    {
                        Check("host-wizard-follows-host", _hostWizardActed > 0,
                            $"host wizard acted in {_hostWizardActed}/{_samples} frames while only the host attacked");
                        _host.None("guest-wizard-ignores-host-input", _ownActed, _hostWizardActed, "frames in which only the host attacked had the own wizard acting");
                        CheckAim();
                    }
                    CoopMarkerCheck.Run(_host);
                    LogRouting("end");
                    _phase = Phase.Finished;
                    _host.Finish();
                    break;
            }
        }

        // What vanilla PlayerCharacterSelectUI.Update does when Confirm is pressed.
        private void TryEarlyJoin(float now)
        {
            if (_joinedEarly || LoadingScreen.loading) return;
            var ui = CharacterSelectUI.P1CharacterSelectUI;
            if (ui == null || !ui.activated || GameController.p1Joined) { _panelSeenAt = -1f; return; }
            if (_panelSeenAt < 0f) { _panelSeenAt = now; return; }
            if (now - _panelSeenAt < 1f) return;
            _joinedEarly = true;
            AccessTools.Field(typeof(PlayerCharacterSelectUI), "currentController").SetValue(ui, ReInput.controllers.Keyboard);
            object claimed = AccessTools.Method(typeof(PlayerCharacterSelectUI), "ClaimInputDevice").Invoke(ui, null);
            Plugin.Log.LogInfo($"[AUTOTEST] guest confirmed its own character-select panel (claimed={claimed})");
        }

        private void Sample()
        {
            if (_host.IsHostRole) return;
            var scripts = GameController.playerScripts;
            var remote = scripts[0];
            var own = scripts[1];
            if (remote == null || own == null || remote.fsm == null || own.fsm == null) return;
            _samples++;
            if (IsActing(remote)) _hostWizardActed++;
            if (IsActing(own)) _ownActed++;
            Vector2 hosts = NetManager.RemoteInputs[0].AimVector;
            if (remote.inputDevice.GetAimVector() != hosts) _aimMismatch++;
            if (hosts != Vector2.zero && hosts != own.inputDevice.GetAimVector()) _aimedElsewhere++;
        }

        private static bool IsActing(Player p)
        {
            string s = p.fsm.currentStateName;
            return s != "Idle" && s != "Run";
        }

        private void CheckAim() => _host.None("host-wizard-aim-is-the-hosts", _aimMismatch, _aimedElsewhere,
            "frames in which the host aimed another way than the guest showed another aim than the host's stream");

        private void ResetSamples() { _samples = _hostWizardActed = _ownActed = _aimMismatch = _aimedElsewhere = 0; }

        private void LogRouting(string when)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                var dev = GameController.playerScripts[slot].inputDevice;
                Plugin.Log.LogInfo($"[AUTOTEST] routing {when}: wizard {slot} device.playerID={dev.playerID} " +
                    $"scheme={dev.inputScheme} state={GameController.playerScripts[slot].fsm?.currentStateName}");
            }
            Plugin.Log.LogInfo($"[AUTOTEST] input focus {when}: focused={Application.isFocused} " +
                $"runInBackground={Application.runInBackground} " +
                $"rewiredIgnoresUnfocused={ReInput.configuration.ignoreInputWhenAppNotInFocus} mouse={Input.mousePosition}");
        }

        private static bool WizardsReady()
        {
            string scene = SceneManager.GetActiveScene().name;
            var p = GameController.playerScripts;
            return scene != "InitialLoad" && scene != "TitleScreen" && !LoadingScreen.loading
                && p != null && p.Length > 1 && p[0] != null && p[1] != null
                && p[0].fsm != null && p[1].fsm != null;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Enter(Phase p, float now) { _phase = p; _phaseStart = now; }

        private void Abort(string check)
        {
            _host.Fail(check, "timeout");
            _phase = Phase.Finished;
            _host.Finish();
        }
    }
}
#endif
