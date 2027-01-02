using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Everybody sees a new level and gets control at the same moment.
    //
    // The host announces each load right before it relays the scene. Every game builds the level
    // at the same time and stops where the loading screen would fade out. Guests report Ready
    // there; when all have, or the limit is over, the host says Go and all screens fade.
    // A guest without an announcement joins in the middle of a run: it waits for nobody, and
    // nobody waits for it.
    [ModFeature]
    internal static class ArriveTogether
    {
        private const float GuestLimitSec = 15f; // the host has its own, shorter limit
        private const float TellAfterSec = 1f;
        private const float RepeatEverySec = 0.05f, RepeatForSec = 0.5f;
        private const int Unread = -1;

        private static ArrivalGate _gate = new ArrivalGate();
        private static int _announced, _released; // guest: the host's newest messages

        private static bool _loading;       // from the start of a load until the screen may fade
        private static int _load;           // its number, 0 = not announced, Unread = see Tick
        private static Scene _left;
        private static float _builtAt = -1f; // the game wanted to end its loading screen
        private static float _readyAt = -1f; // and the level's enemies and props are in place
        private static bool _told;

        // Ready and Go are also repeated outside the ordered channel: there they would wait behind
        // any lost packet until it is sent again, 0.6 s and more at 200 ms round trip.
        private static ArrivalWire _repeated;
        private static float _repeatAt, _repeatUntil;

        internal static LoadClocks Clocks { get; private set; } = new LoadClocks();

        /// <summary>From the start of a load until this screen goes in.</summary>
        internal static bool Loading => _loading;

        /// <summary>The newest load was one of all together, not that of a newcomer.</summary>
        internal static bool CameWithTheOthers => _load > 0;

        /// <summary>How long this game, ready itself, waited for the others at the newest load.</summary>
        internal static float LastWaitSec { get; private set; }

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.ArriveTogether, OnMessage);
            Pump.Add(970, "arrive together", () => Tick()); // after the spawn data
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(LoadingScreen), nameof(LoadingScreen.FadeOut)),
                prefix: new HarmonyMethod(typeof(ArriveTogether), nameof(FadeOutPrefix)));

        // Before the scene is relayed, so that a guest knows it when its load begins.
        internal static void HostLoads(string scene)
        {
            _loading = false;
            _load = 0;
            int guests = ConnectedGuests();
            if (scene == "TitleScreen" || guests == 0) return;
            _gate.Begin(guests);
            Begin(_gate.Load);
            NetManager.SendMsg(MsgType.ArriveTogether, new ArrivalWire { Step = ArrivalStep.Announce, Load = _load }.Serialize());
        }

        // The scene can overtake the announcement by a frame: both may arrive after this frame's
        // messages were handled and before its scene is started.
        internal static void GuestLoads() => Begin(Unread);

        private static void Begin(int load)
        {
            _loading = true;
            _load = load;
            Clocks.Begin();
            LostTimeSync.LoadBegins();
            _left = SceneManager.GetActiveScene();
            _builtAt = _readyAt = -1f;
            _told = false;
        }

        /// <summary>The level is built, and the loading screen stays for the others.</summary>
        internal static bool HoldsBack => _loading && SceneManager.GetActiveScene() != _left;

        // The game also fades when somebody teleports inside a level; that is not ours.
        private static bool FadeOutPrefix(LoadingScreen __instance)
        {
            if (!_loading || SceneManager.GetActiveScene() == _left) return true;
            var board = __instance.gameProgressBoard;
            if (board.visible && !board.pieceFinishedMoving) return true; // the game asks again after that
            if (_builtAt < 0f) _builtAt = Time.unscaledTime;
            return false; // Tick does it
        }

        private static void Tick()
        {
            if (_loading && _load == Unread) _load = _announced;
            Repeat();
            if (!_loading || _builtAt < 0f) return;
            float now = Time.unscaledTime;
            if (_readyAt < 0f)
            {
                if (!NetManager.IsHost && GuestFloor.Unfinished) return;
                _readyAt = now;
                if (!NetManager.IsHost) SendAndRepeat(ArrivalStep.Ready);
                // The game stands still while garbage is collected, and collects when enough has come together: mostly in a fight. Here
                // the floor stands, the one before has just been thrown away, nobody sees a stop, and all games do it at the same time.
                System.GC.Collect();
            }

            float waited = now - _readyAt;
            if (NetManager.IsHost ? !_gate.MayArrive(waited) : _load > _released && waited < GuestLimitSec)
            {
                if (_told || waited < TellAfterSec) return;
                _told = true;
                GameController.loadingScreen.SetPromptText("Waiting for the others...");
                return;
            }

            if (NetManager.IsHost)
            {
                SendAndRepeat(ArrivalStep.Go);
                if (_gate.Awaited != 0) Plugin.Log.LogWarning($"[Arrive] Load {_load}: not everybody was ready in time (slots mask {_gate.Awaited}).");
                _gate.Arrive();
            }
            else if (_load > _released) Plugin.Log.LogWarning($"[Arrive] Load {_load}: the host did not say Go in time.");
            Plugin.Log.LogInfo($"[Arrive] Load {_load}: built, then {now - _builtAt:F2} s until everybody goes in (ready after {_readyAt - _builtAt:F2} s).");
            LastWaitSec = waited;
            Fade();
            if (NetManager.IsHost) return;
            Clocks.GoesIn(_load);
            SettleClocks();
        }

        // The host can go in before this guest, which was too slow, or after it, which waited for too long.
        private static void SettleClocks()
        {
            float behind = Clocks.Behind();
            if (Mathf.Abs(behind) >= LostTime.LeastSec) LostTimeSync.AfterLoad(behind);
        }

        private static void Fade()
        {
            _loading = false;
            GameController.loadingScreen.FadeOut();
        }

        private static void OnMessage(int senderSlot, byte[] data)
        {
            var msg = ArrivalWire.Deserialize(data);
            if (NetManager.IsHost)
            {
                if (msg.Step == ArrivalStep.Ready) _gate.Ready(senderSlot, msg.Load);
            }
            else if (msg.Step == ArrivalStep.Announce) _announced = msg.Load;
            else if (msg.Step == ArrivalStep.Go)
            {
                _released = Mathf.Max(_released, msg.Load); // a repeat can come late
                Clocks.HostGoesIn(msg.Load, msg.Lost);
                SettleClocks();
            }
        }

        private static void OnPeerJoined(int slot)
        {
            string scene = SceneManager.GetActiveScene().name;
            _gate.Joined(slot, scene != "TitleScreen" && scene != "InitialLoad");
        }

        private static void OnPeerLeft(int slot) => _gate.Left(slot);

        private static void OnSessionEnd()
        {
            _gate = new ArrivalGate();
            _announced = _released = _load = 0;
            Clocks = new LoadClocks();
            _repeatUntil = 0f;
            if (_loading && _builtAt >= 0f) Fade();
            _loading = false;
        }

        private static int ConnectedGuests()
        {
            int mask = 0;
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
                if (NetManager.IsSlotConnected(slot)) mask |= 1 << slot;
            return mask;
        }

        private static void SendAndRepeat(ArrivalStep step)
        {
            _repeated = new ArrivalWire { Step = step, Load = _load, Lost = step == ArrivalStep.Go ? Clocks.Own : 0f };
            NetManager.SendMsg(MsgType.ArriveTogether, _repeated.Serialize());
            _repeatAt = Time.unscaledTime;
            _repeatUntil = _repeatAt + RepeatForSec;
            Repeat();
        }

        private static void Repeat()
        {
            float now = Time.unscaledTime;
            if (now >= _repeatUntil || now < _repeatAt) return;
            _repeatAt = now + RepeatEverySec;
            NetManager.SendMsg(MsgType.ArriveTogether, _repeated.Serialize(), DeliveryMode.Unreliable);
        }
    }
}
