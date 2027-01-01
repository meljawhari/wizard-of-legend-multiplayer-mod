using System.Globalization;
using System.IO;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The pause menu online. Opening it stops only the player who opened it: the world keeps
    // running for the others, who see "Paused" above that wizard (PauseHud). In co-op the world
    // really stops once every connected player has the menu open, and runs again as soon as one
    // of them closes it, or somebody joins, leaves or drops. Never in versus.
    // A host with nobody connected any more has the game's own pause, also in versus: its open menu stops the world,
    // and only closing it lets the world run again, for a friend who comes back meanwhile as well (Network/PauseRule.cs).
    //
    // A friend who comes into such a world stands from the first picture of it (ArrivesStanding, below).
    //
    // PauseState 1D: [u8 slot][u8 flags]. flags bit0 = that player's menu is open. Slot 0xFF comes
    // from the host only: whether the world stands, why, and the clock of it (Network/WorldClock.cs).
    // The host decides, everyone applies it.
    //
    // A dead player is no special case: the game lets one open the menu while anybody is alive.
    [ModFeature]
    internal static class PauseSync
    {
        private static readonly bool[] _menuOpen = new bool[NetManager.MaxSlots];
        private static WorldClock _world;     // what the host decided
        private static bool _frozen;          // time is stopped here because of that
        private static PauseRule _rule;       // host
        private static int _ownMenuFrame;     // when the own menu last opened or closed
        private static PausedPace _pace;
        private static bool _loggedTime;
        private static AccessTools.FieldRef<bool>? _slowMotion;
        private static PauseHud _hud = null!;

        internal static bool WorldPaused => _world.Stands;

        /// <summary>For what happens in the world at set moments: the same on every screen, and it stands while the world does.</summary>
        internal static long WorldMs => _world.At(HostMs);

        private static long HostMs => NetManager.LocalClockMs + NetManager.HostClockOffsetMs;

        internal static bool IsMenuOpen(int slot) => _menuOpen[slot];

        /// <summary>The host has paused alone and this guest has come back: its keys do nothing but open the menu.</summary>
        internal static bool HostHolds => _world.HostsOwn && !NetManager.IsHost;

        /// <summary>The game goes slower for a moment, and sees to it itself that this ends.</summary>
        internal static bool InSlowMotion =>
            (_slowMotion ??= AccessTools.StaticFieldRefAccess<bool>(AccessTools.Field(typeof(TimeScaleController), "delayInProgress")))();

        private static void Init(ConfigFile cfg)
        {
            NetManager.Handle(MsgType.PauseState, (sender, data) => OnMessage(data));
            // After the peer events and after every stage that can start a hit-stop.
            Pump.Add(740, "pause", () => Tick());
            _hud = BepInEx.Bootstrap.Chainloader.ManagerObject.AddComponent<PauseHud>();
            _hud.enabled = false;
        }

        // The slot of a guest's message has already been replaced with that guest's own, so only
        // the host can speak for the world or for somebody else.
        private static void OnMessage(byte[] data)
        {
            if (data.Length > 0 && data[0] == WorldClock.World)
            {
                bool stood = WorldPaused, held = HostHolds;
                _world.Hear(data);
                LogWorld(stood);
                if (HostHolds && !held) GameUI.BroadcastNoticeMessage(PlayerNotice.HasPaused(PlayerNames.Of(0)));
                return;
            }
            if (data.Length != 2) throw new InvalidDataException($"PauseState of {data.Length} bytes");
            bool on = (data[1] & 1) != 0;
            if (data[0] < _menuOpen.Length) SetMenuOpen(data[0], on);
            else throw new InvalidDataException($"PauseState for slot {data[0]}");
        }

        private static void Tick()
        {
            if (NetManager.State != ConnectionState.Idle) TickSession();
        }

        private static void TickSession()
        {
            // Read every frame instead of on TogglePause, so the flag can't get stuck if the menu
            // goes away with its scene.
            bool ownMenu = GameUI.pauseMenu != null && GameUI.pauseMenu.paused;
            int own = NetManager.IsHost ? 0 : NetManager.OwnSlot;
            if (own >= 0 && _menuOpen[own] != ownMenu)
            {
                _ownMenuFrame = Time.frameCount;
                SetMenuOpen(own, ownMenu);
                NetManager.SendMsg(MsgType.PauseState, Message((byte)own, ownMenu));
            }

            if (NetManager.IsHost)
            {
                bool pause = _rule.Stands(ownMenu, Others(), EveryoneInMenu(), CameraFocus.IsVersus()) && !LoadingScreen.loading;
                if (pause != WorldPaused || _rule.HostsOwn != _world.HostsOwn && pause)
                {
                    bool stood = WorldPaused;
                    _world.Set(pause, _rule.HostsOwn, HostMs);
                    LogWorld(stood);
                    NetManager.SendMsg(MsgType.PauseState, _world.Word());
                }
            }

            // Whoever closes the menu plays on at once, without waiting for the host's answer.
            bool freeze = WorldPaused && (ownMenu || HostHolds && ArrivesStanding.IsShown);
            if (ownMenu && !freeze) LogTimeOnce();
            if (freeze)
            {
                // Checked every frame: a death arriving from the host starts a hit-stop, which
                // sets the time scale.
                if (Time.timeScale != 0f || !TimeScaleController.paused)
                {
                    SetTimeStopped(true);
                    _frozen = true; // not where the game itself had stopped: a host alone. It lets the time run again itself
                }
                if (HostHolds) ArrivesStanding.GoesOn();
            }
            else if (_frozen)
            {
                SetTimeStopped(false);
                _frozen = false;
                ArrivesStanding.Over();
            }

            _hud.enabled = !ownMenu && AnyMenuOpen();
        }

        private static int Others()
        {
            int others = 0;
            for (int slot = 1; slot < _menuOpen.Length; slot++)
                if (NetManager.IsSlotConnected(slot)) others++;
            return others;
        }

        private static bool EveryoneInMenu()
        {
            if (!_menuOpen[0]) return false;
            for (int slot = 1; slot < _menuOpen.Length; slot++)
                if (!_menuOpen[slot] && NetManager.IsSlotConnected(slot)) return false;
            return true;
        }

        private static bool AnyMenuOpen()
        {
            foreach (bool open in _menuOpen)
                if (open) return true;
            return false;
        }

        private static void SetMenuOpen(int slot, bool open)
        {
            if (_menuOpen[slot] == open) return;
            _menuOpen[slot] = open;
            _rule.MenuChanged();
            Diagnostics.SyncRecorder.MenuOpen(slot, open);
#if DEBUG
            Plugin.Log.LogInfo($"[Pause] slot {slot} {(open ? "opened" : "closed")} the menu");
#endif
        }

        private static void LogWorld(bool stood)
        {
            if (stood != WorldPaused) Plugin.Log.LogInfo(stood ? "[Pause] world running again" : "[Pause] world paused");
        }

        private static void SetTimeStopped(bool stopped)
        {
            // A slow motion goes on where it was, as after the game's own pause.
            if (stopped) _pace.Stops(Time.timeScale, InSlowMotion);
            float pace = stopped ? PausedPace.Full : _pace.Resumes(InSlowMotion);
            Time.timeScale = stopped ? 0f : pace;
            Time.fixedDeltaTime = 0.01f * pace;
            TimeScaleController.paused = stopped;
            SoundManager.TogglePause(stopped);
        }

        // Once per game start, on a frame after the menu opened: what the world really runs at
        // (1 and 0.01 unless a hit-stop is going on), not what was just assigned.
        private static void LogTimeOnce()
        {
            if (_loggedTime || !NetManager.IsConnected || Time.frameCount <= _ownMenuFrame) return;
            _loggedTime = true;
            Plugin.Log.LogInfo(string.Format(CultureInfo.InvariantCulture,
                "[Pause] menu open, world running: timeScale={0} fixedDeltaTime={1}", Time.timeScale, Time.fixedDeltaTime));
        }

        private static byte[] Message(byte slot, bool on) => new[] { slot, (byte)(on ? 1 : 0) };

        private static void OnPeerJoined(int slot)
        {
            for (int other = 0; other < _menuOpen.Length; other++)
                if (other != slot && _menuOpen[other])
                    NetManager.SendToSlot(slot, MsgType.PauseState, Message((byte)other, true));

            // A host alone in the menu may be away from its keys, with enemies around: who comes in does not start its world.
            _rule.Joined(GameUI.pauseMenu != null && GameUI.pauseMenu.paused);
            _world.Set(WorldPaused, _rule.HostsOwn, HostMs);
            NetManager.SendToSlot(slot, MsgType.PauseState, _world.Word()); // also while it runs: the clock of the world
        }

        private static void OnPeerLeft(int slot)
        {
            _menuOpen[slot] = false;
            _rule.Left(WorldPaused);
            NetManager.SendMsg(MsgType.PauseState, Message((byte)slot, false));
        }

        private static void OnSessionEnd()
        {
            for (int slot = 0; slot < _menuOpen.Length; slot++) _menuOpen[slot] = false;
            _world = new WorldClock();
            _rule = new PauseRule();
            if (_frozen) SetTimeStopped(false);
            _frozen = false;
            _hud.enabled = false;
        }
    }

    // A friend comes into a world that the host has paused alone. It had a second of its own first, for its arrival: dummies breathed, the chest of the room opened with its sound and enemies went
    // on, before everything stood (pause-alone 2026-12-30_10-28-34). Now its clock stands from the moment in which the loading screen begins to clear. What of the arrival is played after that,
    // the clearing itself and on a floor the light in which the wizards appear, goes by the real clock: the game waits for the end of both before anybody can do something.
    [ModFeature]
    internal static class ArrivesStanding
    {
        private static readonly AccessTools.FieldRef<LoadingScreen, Animator> Curtain = AccessTools.FieldRefAccess<LoadingScreen, Animator>("anim");
        private static readonly AccessTools.FieldRef<LoadingScreen, AnimEffect> Light = AccessTools.FieldRefAccess<LoadingScreen, AnimEffect>("tpEffect");
        private static readonly AccessTools.FieldRef<LoadingScreen, bool> Waits = AccessTools.FieldRefAccess<LoadingScreen, bool>("fadeOutQueued");

        private static bool _clears;
        private static Animator? _curtain, _light;

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(LoadingScreen), "Enable"), postfix: new HarmonyMethod(typeof(ArrivesStanding), nameof(Covers)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LoadingScreen), "FadeOut"), postfix: new HarmonyMethod(typeof(ArrivesStanding), nameof(Clears)));
        }

        private static void Covers() => _clears = false;

        // It waits for the piece on the map to have moved, and is called again then.
        private static void Clears(LoadingScreen __instance) => _clears = NetManager.IsConnected && !Waits(__instance);

        /// <summary>The own wizard is in the level, and it can be seen.</summary>
        internal static bool IsShown
        {
            get
            {
                var wizards = GameController.playerScripts;
                int own = InputCapture.LocalSlot;
                return (!LoadingScreen.loading || _clears && !ArriveTogether.HoldsBack) && NetManager.PendingSceneName == null && wizards != null && own >= 0 && own < wizards.Length && wizards[own] != null;
            }
        }

        /// <summary>Every frame in which the clock stands.</summary>
        internal static void GoesOn()
        {
            if (!LoadingScreen.loading)
            {
                Over();
                return;
            }
            var screen = LoadingScreen.Instance;
            if (screen == null) return;
            ByTheRealClock(ref _curtain, Curtain(screen));
            var light = Light(screen);
            if (light != null) ByTheRealClock(ref _light, light.anim);
        }

        private static void ByTheRealClock(ref Animator? kept, Animator? now)
        {
            if (now == null || ReferenceEquals(kept, now)) return;
            Back(ref kept);
            kept = now;
            now.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        /// <summary>Both are used again: the curtain for the next level, the light for the next wizard.</summary>
        internal static void Over()
        {
            Back(ref _curtain);
            Back(ref _light);
        }

        private static void OnSessionEnd()
        {
            Over();
            _curtain = _light = null;
            _clears = false;
        }

        private static void Back(ref Animator? kept)
        {
            if (kept != null) kept.updateMode = AnimatorUpdateMode.Normal;
            kept = null;
        }
    }

    // Vanilla TogglePause stops time and disables ALL players. While connected both are undone
    // right after it: the world keeps simulating, and every wizard with it. The own one feels no
    // key while its menu is open (InputInjector.BehindMenu). It used to stay switched off: what it was
    // doing then never ended on its own screen, while it did on the others. A dash glided on for
    // 3.4 units (moments-random 2026-12-28_21-48-08, 117.9 s), and a blow left it in its pain.
    // PauseSync stops time again when everybody is in the menu.
    // Menu navigation is kept from driving the player's remote copy by InputCapture.OwnPlayerInMenu
    // (which also checks pauseMenu.paused).
    [HarmonyPatch(typeof(PauseMenuUI), "TogglePause")]
    internal static class PauseSyncPatch
    {
        [HarmonyPrefix]
        static void Prefix(out float __state) => __state = PausedPace.GoesOnWith(Time.timeScale, PauseSync.InSlowMotion);

        [HarmonyPostfix]
        static void Postfix(float __state)
        {
            if (NetManager.IsConnected) KeepWorldRunning(__state);
        }

        /// <param name="pace">See <see cref="PausedPace"/>.</param>
        internal static void KeepWorldRunning(float pace = PausedPace.Full)
        {
            Time.timeScale = pace;
            // Vanilla Pause(true) goes through CurrentTimeScale = 0, which also
            // zeroes fixedDeltaTime (v * 0.01). Left there, Unity clamps it to
            // its minimum and physics steps ~100x too often.
            Time.fixedDeltaTime = 0.01f * Time.timeScale;
            // CRITICAL: also clear TimeScaleController.paused. Vanilla Pause(true) set it,
            // and the hit-stop ease-back loop (TimeScaleDelayOverRealTime) only advances
            // `if (!paused)` - so with the world live, the first hit (e.g. a training dummy)
            // drops timeScale to ~0.01 and NEVER eases back -> hard freeze until unpause
            // Clearing it lets hit-stops recover normally.
            TimeScaleController.paused = false;
            // Pause(true) has also stopped the sounds. What the world does is still heard: an enemy strikes behind this menu.
            // Without this no loop began, and what had been cut off was played to its end when the menu closed.
            SoundManager.TogglePause(false);

            if (!GameUI.pauseMenu.paused) return;

            // TogglePause disabled every player.
            var scripts = GameController.playerScripts;
            if (scripts != null)
            {
                for (int i = 0; i < scripts.Length; i++)
                {
                    if (scripts[i] == null) continue;
                    scripts[i].enabled = true;
                }
            }

            // Disable the pause blur: vanilla blurs a FROZEN frame, but the world is
            // live here - a full-screen post-process over an animating, VFX-heavy
            // scene (the other player fighting) every frame costs
            // responsiveness. It also just looks wrong on a running game.
            // Blur lives in Assembly-CSharp-firstpass (unreferenced) - access it as
            // its Behaviour base via reflection.
            var cam = GameController.cameraController;
            if (cam != null)
            {
                var blur = AccessTools.Field(typeof(CameraController), "blur")?.GetValue(cam) as Behaviour;
                if (blur != null) blur.enabled = false;
            }
        }
    }
}
