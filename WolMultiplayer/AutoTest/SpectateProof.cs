#if DEBUG
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // spectate-2p / -3p: dying, watching and coming back in co-op, checked on every instance.
    //   ghost-shown       the last guest falls: its ghost is there and follows a living wizard
    //   follows-at-once   and goes on following one, from the first frame on. Without the fix (Spectate.Collect names nobody until the ghost has chosen)
    //                     it follows one, nobody and one again on the guests' screens
    //   camera-follows    (that guest) the wizard its ghost follows walks away, and the camera goes along
    //   expression-at-ghost  that guest steers its ghost away from the body, for a ghost stays where it is until it is 12
    //                     units behind, and sends an expression: on every screen it is over the ghost, not over the body.
    //                     Without the fix (PingEmote.PlaceOf always takes the wizard) it is over the body, and this fails
    //   tag-at-the-body   on the other screens: while nobody walks yet, the fallen player's name is just above the body. (3p) The body lies beside the
    //                     host's wizard and a little higher, so on guest 1's screen both names want the same place. Without the fix
    //                     (OffscreenIndicators.OnGUI: FallenFirst without the order, { false, true }) it is on top of the host's name there, and this fails
    //   follow-cycles     (3p) Interact goes to the next living wizard and back
    //   follow-survivor   (3p) the followed wizard falls too: both ghosts follow the host
    //   soul-seen         the first soul the host dropped lies on every screen, before any is collected
    //   soul-noticed      and a ghost shows the sign of having noticed it. Without the fix (Spectate.ShowDropped) only on the host's screen
    //   revived-by-souls  the bar is full, the guest confirms: up again, ghost gone
    //   full-ghost-leaves-souls  (3p) every soul touches the other ghost on its way: that one takes the five it needs and no more. Without the fix (let
    //                     FallenState.LeavesSouls return false) it takes all, and revived-by-souls fails
    //   revived-by-item   the guest falls with a resurrection ring and confirms: up, ring used up
    //   ring-before-arcana  the host's wizard falls with a ring and with the relic that pays for a new life with arcana, and confirms: on every screen the ring is
    //                     used up and the arcana are there. Without the fix (in Spectate.UseUpItem ask GetResurrectItem) the guests lose the arcana too
    //   pays-with-arcana  it falls again, now with that relic alone: up, and the arcana are gone on every screen, each with the sound of
    //                     it. On the guests the word that it is up comes RevivalLateSec late, after that of its new arcana. Without the fix (PlayerConfigSync.PaysFirst returns
    //                     false) there is no sound there
    //   host-revived-by-souls  the same with the host's wizard, while the last guest lives
    //   run-over          everybody falls: the run is over
    //   back-in-hub       the host confirms the summary and all arrive in the hub
    // spectate-leave: the host has fallen and the only living player drops: the run ends.
    // The wizards fall through their own Dead state and the host drops the souls by code.
    [Scenario("spectate-2p", 1)]
    [Scenario("spectate-3p", 2)]
    [Scenario("spectate-leave", 1 + Leave)]
    internal sealed class SpectateProof : IAutoTestScenario
    {
        private enum Step
        {
            Boot, Join, Hub, GoFloor, Floor, Ghost, Cycle, Survivor, Soul, Souls, Item, HostItems, HostPays, HostSouls, RunOver, BackInHub,
            HostDown, Alone, Grace, Done
        }

        private const int Leave = 10;
        private const string FloorScene = "Ice";
        private const float JoinTimeoutSec = 120f;
        private const float HubTimeoutSec = 210f;
        private const float StepTimeoutSec = 60f;
        private const float RetrySec = 5f;
        private const float SettleSec = 4f;      // between two steps of the host, for slow guests
        private const float FloorSettleSec = 12f; // the guests load the floor later than the host
        private const float CameraSec = 1.5f;
        private const float CameraSlack = 2.5f;  // units
        private const float AwayUnits = 5f;      // the followed wizard walks this far from where it stood
        private const float WalkUnits = 6f;      // and stops here, so that every screen sees AwayUnits
        private const float StillUnits = 0.5f;
        private static readonly Vector2 BesideHost = new Vector2(-0.7f, 1f); // between the places where wizards arrive
        private const float WalkSec = 1.5f;      // then another direction: there may be a wall
        private static readonly Vector2[] Ways = { Vector2.left, Vector2.down, Vector2.up, Vector2.right };
        private const float TapSec = 0.8f;
        private const float FeedSec = 0.3f;
        private const float SoulSpeed = 5f;      // units a second: guests are 0.4 behind (Spectate.CatchUpPerSec), and what a message takes
        private const float SoulAside = 5f;      // units; out of the ghost's reach
        private const float GraceSec = 8f;

        private readonly IScenarioHost _host;
        private readonly int _guests;
        private readonly bool _leave;
        private readonly F4HostBootstrapper _boot;
        private readonly HubRendezvous _hubReady;

        private Step _step = Step.Boot;
        private float _start;
        private float _nextRetry, _nextTap, _nextFeed;
        private float _holdUntil; // nothing moves on while a picture is pending
        private string? _tapped;
        private bool _emoted, _emoteAtGhost, _emoteAtBody;
        private int _looksAtFriend;
        private bool _acted, _besideHost, _sawOther, _looksAway, _sawSoul, _tagAtBody;
        private float _tagAbove = float.NaN; // units
        private Vector2 _stood;       // the followed wizard, when the ghost appeared
        private float _awayAt = -1f;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public SpectateProof(IScenarioHost host, int arg)
        {
            _host = host;
            _guests = arg % Leave;
            _leave = arg > Leave;
            _boot = new F4HostBootstrapper(host, "hub-ready");
            _hubReady = new HubRendezvous(_guests);
            DebugMarkers.Ensure(host.ScenarioName, host.IsHostRole ? "host" : "client");
            InputCapture.SetScriptedProvider(Script);
        }

        private bool IsHost => _host.IsHostRole;
        private int Fallen => _guests; // slot of the guest who falls and gets up again
        private bool IsFallen => InputCapture.LocalSlot == Fallen;
        private static Player Wizard(int slot) => GameController.playerScripts[slot];
        private static bool Dead(int slot) => Wizard(slot) != null && Wizard(slot).IsDead;
        private static int Watched(int slot) => Spectate.WatchedBy(slot)?.playerID ?? -1;

        private InputState Script()
        {
            var state = new InputState();
            LooksAway();
            if (!IsHost && _step == Step.Floor && SceneManager.GetActiveScene().name == ScenarioGates.HubScene)
            {
                _hubReady.Beat(state);
                return state;
            }
            if (_step == Step.Ghost && _sawOther && InputCapture.LocalSlot == Watched(Fallen))
            {
                float walking = Time.unscaledTime - _start - SettleSec; // the others have seen the ghost by then
                if (walking > 0f && Walked(InputCapture.LocalSlot) < WalkUnits)
                    state.MoveVector = Ways[(int)(walking / WalkSec) % Ways.Length];
                return state;
            }
            if (_step == Step.Ghost && _sawOther && IsFallen && Walked(Watched(Fallen)) >= AwayUnits && FromBody() < SteerUnits)
            {
                // The way the followed wizard went, which is free.
                state.MoveVector = ((Vector2)(Wizard(Watched(Fallen)).transform.position - Wizard(Fallen).transform.position)).normalized;
                return state;
            }
            string? button = null;
            if (IsFallen && _step == Step.Cycle && Dead(Fallen)) button = "Interact";
            else if (IsFallen && (_step == Step.Souls || _step == Step.Item) && Dead(Fallen)) button = "Confirm";
            else if (IsHost && (_step == Step.HostSouls || _step == Step.HostItems || _step == Step.HostPays) && Dead(0)) button = "Confirm";
            else if (IsHost && _step == Step.BackInHub && SceneManager.GetActiveScene().name == FloorScene) button = "Confirm";
            Tap(state, Time.unscaledTime < _holdUntil ? null : button);
            return state;
        }

        // While nobody is followed: not at all.
        private float Walked(int slot) => slot < 0 ? 0f : Vector2.Distance(Wizard(slot).transform.position, _stood);

        // Every frame: the ghost has followed somebody, and now it follows nobody although all others live.
        private void LooksAway()
        {
            if (_step != Step.Ghost || !_sawOther || !Dead(Fallen) || Dead(0)) return;
            if (Watched(Fallen) < 0) _looksAway = true;
            else _looksAtFriend++;
        }

        private void Tap(InputState state, string? button)
        {
            if (_tapped != null)
            {
                state.ReleasedButtons.Add(_tapped);
                _tapped = null;
            }
            else if (button != null && Time.unscaledTime >= _nextTap)
            {
                _nextTap = Time.unscaledTime + TapSec;
                _tapped = button;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
        }

        private void Enter(Step step, float now)
        {
            _step = step;
            _start = now;
            _acted = false;
        }

        private void Finish()
        {
            _step = Step.Done;
            _host.Finish();
        }

        private void Passed(string check, Step next, float now)
        {
            _host.Pass(check, Describe());
            if (check == "ghost-shown" || check == "soul-seen" || check == "revived-by-souls")
            {
                Picture.Take(check);
                _holdUntil = now + Picture.HoldSec;
            }
            Enter(next, now);
        }

        // The host waits before it confirms, so that BackInHub can take a picture of the summary.
        private void SummaryUp(float now)
        {
            Passed("run-over", Step.BackInHub, now);
            _nextTap = Time.unscaledTime + Picture.HoldSec + SettleSec;
        }

        private void TimedOut(string check, float now, float limit = StepTimeoutSec)
        {
            if (now - _start <= limit) return;
            _host.Fail(check, $"not within {limit:F0}s: {Describe()}");
            Finish();
        }

        private string Describe()
        {
            string text = $"scene={SceneManager.GetActiveScene().name} runOver={Spectate.RunOver}";
            for (int slot = 0; slot <= _guests; slot++)
            {
                Ghost? ghost = Spectate.GhostOf(slot);
                text += $" [{slot}: {(Wizard(slot) == null ? "none" : Dead(slot) ? "dead" : "up")}" +
                        (ghost != null ? $" ghost follows {Watched(slot)} souls {ghost.soulCount}/{ghost.soulRequired}" +
                                         $", {Vector2.Distance(ghost.transform.position, Wizard(slot).transform.position):F1} units from the body]" : "]");
            }
            return text;
        }

        // Host: once per step, when the guests have had time to see the one before.
        private bool Act(float now, float wait = SettleSec)
        {
            if (!IsHost || _acted || now - _start < wait) return false;
            return _acted = true;
        }

        private static void Fell(int slot)
        {
            Wizard(slot).health.CurrentHealthValue = 0; // the next floor looks at the health
            if (!Dead(slot)) Wizard(slot).fsm.ChangeState("Dead", false);
        }

        public void Tick(float now)
        {
            DebugMarkers.StatusText = "step=" + _step;
            if (_noticed < 0 && _step >= Step.Ghost)
            {
                _noticed = 0;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(EmoteEmitter), nameof(EmoteEmitter.Emit)), postfix: new HarmonyMethod(typeof(SpectateProof), nameof(NoteSign)));
            }
            // Also before its step: a slow guest may get there only after the soul has been collected.
            if (!_sawSoul && _step >= Step.Ghost && _step <= Step.Soul) _sawSoul = AnySoul() && NoneCollected();
            if (now < _holdUntil) { _start = now; return; } // step times count from after the hold
            switch (_step)
            {
                case Step.Boot:
                    if (NetManager.State == ConnectionState.Idle) F4Mesh.StartOurRole(IsHost);
                    Enter(Step.Join, now);
                    break;
                case Step.Join: TickJoin(now); break;
                case Step.Hub: TickHub(now); break;
                case Step.GoFloor:
                    if (LoadingScreen.loading || _hubReady.Poll(_host, now - _start) != Gate.Open) return;
                    GameController.LoadLevel(FloorScene);
                    Enter(Step.Floor, now);
                    break;
                case Step.Floor:
                    if (SceneManager.GetActiveScene().name == FloorScene && WizardsPresent())
                        Passed("floor", _leave ? Step.HostDown : Step.Ghost, now);
                    else TimedOut("floor", now, HubTimeoutSec);
                    break;
                case Step.Ghost: TickGhost(now); break;
                case Step.Cycle: TickCycle(now); break;
                case Step.Survivor:
                    if (Act(now)) Fell(1);
                    if (Dead(1) && Watched(1) == 0 && Watched(2) == 0) Passed("follow-survivor", Step.Soul, now);
                    else TimedOut("follow-survivor", now);
                    break;
                case Step.Soul: TickSoul(now); break;
                case Step.Souls: TickSouls(now); break;
                case Step.Item: TickItem(now); break;
                case Step.HostItems: TickHostItems(now); break;
                case Step.HostPays: TickHostPays(now); break;
                case Step.HostSouls:
                    if (Act(now)) Fell(0);
                    if (Dead(0) && Spectate.GhostOf(0) != null) _hostFell = true;
                    if (!_hostFell || !Risen(0, now)) { TimedOut("host-revived-by-souls", now, 2f * StepTimeoutSec); break; }
                    OutfitWays.Worn(_host, "Revival", 0);
                    Passed("host-revived-by-souls", Step.RunOver, now);
                    break;
                case Step.RunOver:
                    if (Act(now)) for (int slot = 0; slot <= _guests; slot++) Fell(slot);
                    if (Spectate.RunOver) SummaryUp(now);
                    else TimedOut("run-over", now);
                    break;
                case Step.BackInHub:
                    if (!_acted && now - _start >= SettleSec)
                    {
                        _acted = true;
                        Picture.Take("run-over");
                    }
                    if (SceneManager.GetActiveScene().name == ScenarioGates.HubScene && !LoadingScreen.loading)
                        Passed("back-in-hub", Step.Grace, now);
                    else TimedOut("back-in-hub", now);
                    break;
                case Step.HostDown: TickHostDown(now); break;
                case Step.Alone:
                    if (Spectate.RunOver) SummaryUp(now);
                    else TimedOut("run-over", now, 2f * StepTimeoutSec); // longer than the rejoin time
                    break;
                case Step.Grace:
                    if (!IsHost || now - _start > GraceSec) Finish();
                    break;
            }
        }

        private bool WizardsPresent()
        {
            if (LoadingScreen.loading || GameController.playerScripts == null) return false;
            for (int slot = 0; slot <= _guests; slot++)
                if (Wizard(slot) == null) return false;
            return true;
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
                _host.Pass("joined", IsHost ? $"{_guests} guests" : $"slot {NetManager.OwnSlot}");
                Enter(Step.Hub, now);
            }
            else TimedOut("joined", now, JoinTimeoutSec);
        }

        private void TickHub(float now)
        {
            if (_boot.Pump(now) == F4HostBootstrapper.Status.Failed) { Finish(); return; }
            if (!WizardsPresent() || SceneManager.GetActiveScene().name != ScenarioGates.HubScene)
            {
                TimedOut("hub-ready", now, HubTimeoutSec);
                return;
            }
            Gate gate = ScenarioGates.PollHub(_host, now, Finish);
            if (gate == Gate.Open) Enter(IsHost ? Step.GoFloor : Step.Floor, now);
        }

        private void TickGhost(float now)
        {
            if (IsHost && !_besideHost && now - _start >= FloorSettleSec - SettleSec)
            {
                _besideHost = true;
                HostPlaces.Put(Wizard(Fallen), (Vector2)Wizard(0).transform.position + BesideHost);
            }
            if (Act(now, FloorSettleSec)) Fell(Fallen);
            bool shown = Dead(Fallen) && Watched(Fallen) >= 0;
            if (!shown) { TimedOut("ghost-shown", now); return; }
            if (!_sawOther) // from here on: since the ghost is there
            {
                _sawOther = true;
                _start = now;
                _stood = Wizard(Watched(Fallen)).transform.position;
            }
            LooksAway();
            if (Watched(Fallen) < 0) { TimedOut("follows-at-once", now); return; }
            // The last look before anybody walks counts: by then every name has settled.
            if (!IsFallen && Walked(Watched(Fallen)) < StillUnits)
            {
                _tagAtBody = TagLiesLow(Fallen, out float above);
                _tagAbove = above;
            }
            if (Walked(Watched(Fallen)) < AwayUnits) { _awayAt = -1f; TimedOut("followed-walks", now); return; }
            if (_awayAt < 0f) _awayAt = now;
            WatchEmote();
            if (now - _awayAt < CameraSec) return;
            if (!_emoteAtGhost && !_emoteAtBody) { TimedOut("expression-at-ghost", now); return; }
            if (_emoteAtGhost && !_emoteAtBody) _host.Pass("expression-at-ghost", "the fallen player's expression is over the ghost, not over the body");
            else _host.Fail("expression-at-ghost", $"over the ghost: {_emoteAtGhost}, over the body: {_emoteAtBody}");
            if (_looksAtFriend > 0 && !_looksAway) _host.Pass("follows-at-once", $"one friend, without a break, in {_looksAtFriend} pictures");
            else _host.Fail("follows-at-once", $"the ghost followed a friend in {_looksAtFriend} pictures, and nobody in between: {_looksAway}");
            _sawOther = false;
            if (IsFallen)
            {
                float off = Vector2.Distance(Camera.main.transform.position, Wizard(Watched(Fallen)).transform.position);
                if (off <= CameraSlack) _host.Pass("camera-follows", $"{off:F1} units off after a walk of {Walked(Watched(Fallen)):F1}");
                else _host.Fail("camera-follows", $"{off:F1} units off, {Describe()}");
            }
            else if (_tagAtBody) _host.Pass("tag-at-the-body", $"the name of the fallen friend begins {_tagAbove:F1} units above the body");
            else _host.Fail("tag-at-the-body", float.IsNaN(_tagAbove) ? "the body has no name" : $"the name begins {_tagAbove:F1} units above the body, or beside it");
            // The save starts without any. Only the one who died has a death in it.
            int deaths = GameDataManager.gameData.GetIntStat(GameData.Stat.Death);
            if (deaths > 0 == IsFallen) _host.Pass("death-in-own-save", $"{deaths}");
            else _host.Fail("death-in-own-save", $"{deaths} deaths in the save of slot {InputCapture.LocalSlot}, slot {Fallen} died");
            Passed("ghost-shown", _guests > 1 ? Step.Cycle : Step.Soul, now);
        }

        // How far the ghost is from the body on this screen; 0 without a ghost.
        private float FromBody()
        {
            Ghost? ghost = Spectate.GhostOf(Fallen);
            return ghost != null ? Vector2.Distance(ghost.transform.position, Wizard(Fallen).transform.position) : 0f;
        }

        private void WatchEmote()
        {
            if (IsFallen && !_emoted && FromBody() >= SteerUnits) _emoted = PingEmote.DebugSend(1, Vector2.zero);
            if (FromBody() < 2f * AtSlack || !(PingEmoteHud.DebugOver[Fallen] is Vector3 over)) return;
            Ghost ghost = Spectate.GhostOf(Fallen)!;
            Vector2 body = Wizard(Fallen).transform.position;
            _emoteAtGhost |= Vector2.Distance(over, ghost.transform.position) < AtSlack;
            _emoteAtBody |= Vector2.Distance(over, body) < AtSlack;
        }

        private const float AtSlack = 1f; // the picture was drawn a frame ago
        // The own ghost may be 1.5 units ahead of the host's (Spectate.OwnGhostSlack): the others see it far enough away too.
        private const float SteerUnits = 2f * AtSlack + 2f;

        // Above a standing wizard the name begins 2.4 units over the feet.
        private static bool TagLiesLow(int slot, out float above)
        {
            above = float.NaN;
            if (!OffscreenIndicators.DrawsTags || !OffscreenIndicators.TagOf.TryGetValue(slot, out ScreenBox tag)) return false;
            Vector3 at = Wizard(slot).transform.position;
            Vector2 feet = Camera.main.WorldToScreenPoint(at);
            above = (Screen.height - tag.Bottom - feet.y) / (Camera.main.WorldToScreenPoint(at + Vector3.up).y - feet.y);
            return tag.Left <= feet.x && tag.Right >= feet.x && Mathf.Abs(above) < 1.6f;
        }

        // The ghost starts with guest 1, the last living one.
        private void TickCycle(float now)
        {
            if (Watched(Fallen) == 0) _sawOther = true;
            if (_sawOther && Watched(Fallen) == 1) Passed("follow-cycles", Step.Survivor, now);
            else TimedOut("follow-cycles", now);
        }

        private void TickSoul(float now)
        {
            if (Act(now)) DropSoul();
            if (!_sawSoul) { TimedOut("soul-seen", now); return; }
            // Both come in the same frame on every screen.
            if (_noticed > 0) _host.Pass("soul-noticed", $"{_noticed} signs");
            else _host.Fail("soul-noticed", "no ghost has shown that a soul was dropped");
            Passed("soul-seen", Step.Souls, now);
        }

        private static int _noticed = -1; // signs of a ghost; -1: not counted yet

        private static void NoteSign(EmoteType __0, Transform __7)
        {
            if ((int)__0 == 2 && Ghost.currentGhost != null && ReferenceEquals(__7, Ghost.currentGhost.emoteTrans)) _noticed++;
        }

        // On that side of the host which is farthest from every ghost: they stay behind when the host walks.
        private void DropSoul()
        {
            Vector2 best = Vector2.zero;
            float farthest = -1f;
            foreach (Vector2 way in Ways)
            {
                Vector2 at = (Vector2)Wizard(0).transform.position + way * SoulAside;
                float nearest = float.MaxValue;
                for (int slot = 0; slot <= _guests; slot++)
                {
                    Ghost? ghost = Spectate.GhostOf(slot);
                    if (ghost != null) nearest = Mathf.Min(nearest, Vector2.Distance(at, ghost.transform.position));
                }
                if (nearest <= farthest) continue;
                farthest = nearest;
                best = at;
            }
            LootManager.DropSoul(best, 1); // as an enemy's death does
            // It scatters them. This one must lie out of the ghosts' reach.
            foreach (var soul in SceneThings.All<SoulPowerup>()) MoveTo(soul, best);
        }

        private static void MoveTo(SoulPowerup soul, Vector2 at)
        {
            var body = soul.GetComponent<Rigidbody2D>();
            if (body != null) body.position = at;
            soul.transform.position = at;
        }

        private bool NoneCollected()
        {
            for (int slot = 0; slot <= _guests; slot++)
                if (Spectate.GhostOf(slot) is Ghost ghost && ghost.soulCount > 0) return false;
            return true;
        }

        private static bool AnySoul()
        {
            foreach (var soul in SceneThings.All<SoulPowerup>())
                if (soul.gameObject.activeInHierarchy) return true;
            return false;
        }

        private bool _hostFell, _wentBy;

        private Ghost? OtherGhost(int slot)
        {
            for (int other = 0; other <= _guests; other++)
                if (other != slot && Spectate.GhostOf(other) is Ghost ghost) return ghost;
            return null;
        }

        // The host feeds the ghost of this wizard until it can come back. True once it is up again.
        private bool Risen(int slot, float now)
        {
            Ghost? ghost = Spectate.GhostOf(slot);
            if (IsHost && ghost != null && ghost.soulCount < ghost.soulRequired && now - _start > SettleSec && now >= _nextFeed)
            {
                // Seen first and then collected: one that drops onto the ghost is gone after a frame.
                var soul = SceneThings.One<SoulPowerup>();
                if (soul == null)
                {
                    _nextFeed = now + FeedSec;
                    _wentBy = false;
                    DropSoul();
                }
                // It comes to the ghost, for the ghost stays where it is. Never in one leap, which no soul makes in play: on the guests' screens it was still on
                // its way as it was collected, and burst up to 10 units beside the ghost (spectate-2p 2026-12-29_15-34-39, 66.9 s).
                // In 3p it comes by the other ghost first, which takes what it needs and leaves the rest (full-ghost-leaves-souls).
                else
                {
                    Ghost? other = OtherGhost(slot);
                    if (other == null || Vector2.Distance(soul.transform.position, other.transform.position) < 0.1f) _wentBy = true;
                    MoveTo(soul, Vector2.MoveTowards(soul.transform.position, (_wentBy ? ghost : other!).transform.position, SoulSpeed * Time.deltaTime));
                }
            }
            return !Dead(slot) && ghost == null;
        }

        private void TickSouls(float now)
        {
            if (!Risen(Fallen, now)) { TimedOut("revived-by-souls", now, 2f * StepTimeoutSec); return; }
            OutfitWays.Worn(_host, "Revival", Fallen);
            Ghost? full = OtherGhost(Fallen);
            _host.None("full-ghost-leaves-souls", full == null ? 0 : Mathf.Max(0, full.soulCount - full.soulRequired), full != null && full.soulCount >= full.soulRequired ? 1 : 0,
                "ghosts with enough souls took more", _guests == 1 ? "there is no other ghost" : null);
            // A relic picked up in the game is added on every instance as well.
            Wizard(Fallen).inventory.AddItem(ResurrectRing.staticID, false);
            Passed("revived-by-souls", Step.Item, now);
        }

        private void TickItem(float now)
        {
            if (Act(now)) Fell(Fallen);
            bool used = !Wizard(Fallen).inventory.ContainsItem(ResurrectRing.staticID);
            if (used && !Dead(Fallen) && Spectate.GhostOf(Fallen) == null)
            {
                foreach (string id in new[] { ResurrectRing.staticID, ResurrectArcanaLoss.staticID }) Wizard(0).inventory.AddItem(id, false);
                Passed("revived-by-item", Step.HostItems, now);
            }
            else TimedOut("revived-by-item", now);
        }

        private bool _hostLay;

        private static bool HostCanPay => Wizard(0).inventory.itemDict.TryGetValue(ResurrectArcanaLoss.staticID, out Item relic) && ((ResurrectItem)relic).IsAvailable;

        // The game takes the ring first (priority 0), then a potion pack (5), and arcana only if there is neither (10).
        private void TickHostItems(float now)
        {
            if (!_acted && !_hostLay && !HostCanPay) { _host.Fail("ring-before-arcana", "it has no arcana to pay with, so this proves nothing"); Finish(); return; }
            if (Act(now)) Fell(0);
            _hostLay |= Dead(0);
            if (!_hostLay || Dead(0) || Wizard(0).inventory.ContainsItem(ResurrectRing.staticID)) { TimedOut("ring-before-arcana", now); return; }
            if (!HostCanPay) { _host.Fail("ring-before-arcana", "the ring is used up, and the arcana are gone too"); Finish(); return; }
            _hostLay = false;
            Passed("ring-before-arcana", Step.HostPays, now);
        }

        private const float RevivalLateSec = 0.25f, SoundWithinSec = 1f;
        private float _paidAt;
        private static int _lostSounds;
        private static bool _hearsLost;

        private static void CountLost(string __0)
        {
            if (__0 == "LostArcana") _lostSounds++;
        }

        private void TickHostPays(float now)
        {
            if (!_hearsLost)
            {
                _hearsLost = true;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), prefix: new HarmonyMethod(typeof(SpectateProof), nameof(CountLost)));
                if (!IsHost)
                {
                    Diagnostics.SyncRecorder.StepApart("the word that the host's wizard is up again comes later on this screen");
                    PlayerStateSync.RevivalLateSec = RevivalLateSec;
                }
            }
            if (Act(now)) Fell(0);
            _hostLay |= Dead(0);
            if (!_hostLay || Dead(0) || HostCanPay) { TimedOut("pays-with-arcana", now); return; }
            PlayerStateSync.RevivalLateSec = 0f;
            // The sound comes 2 to 4 ms after the wizard is up, on the host in the same frame but after this look (rehearsal of 2026-12-31_17-49-34).
            if (_paidAt == 0f) _paidAt = now;
            if (_lostSounds == 0 && now - _paidAt < SoundWithinSec) return;
            if (_lostSounds > 0) { Passed("pays-with-arcana", Step.HostSouls, now); return; }
            _host.Fail("pays-with-arcana", "the arcana are gone without a sound");
            Enter(Step.HostSouls, now); // the others go on: who left here took the other game to the title screen
        }

        private void TickHostDown(float now)
        {
            if (Act(now, FloorSettleSec)) Fell(0);
            if (!Dead(0) || Spectate.GhostOf(0) == null) { TimedOut("host-down", now); return; }
            if (IsHost) { Passed("host-down", Step.Alone, now); return; }
            if (!_sawOther) { _sawOther = true; _start = now; }
            if (now - _start < CameraSec) return;
            _host.Pass("host-down", Describe());
            _host.Note("dropped", F4HardDrop.Execute()); // the host checks what follows
            Finish();
        }
    }
}
#endif
