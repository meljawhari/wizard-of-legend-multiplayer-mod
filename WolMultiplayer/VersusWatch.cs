using BepInEx.Configuration;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Versus, and the duel after a boss: what the camera shows (Network/VersusView.cs has the rule), and the button with which a fallen player, or one who
    // came in the middle of a round, chooses whom to watch. All of it is this screen's own business: nobody is told. So that press is for nobody else either, or
    // a body that lies on an arcana would take it on the host (InputCapture, InputInjector).
    [ModFeature]
    internal static class VersusWatch
    {
        private const float HintAfterSec = 1f;       // the death is seen first
        private const float HintAfterLineSec = 6f;   // who joined reads first that they play from the next round (VersusRound.WatchText)
        private const float LineSec = 4f;

        private static readonly VersusView _view = new VersusView(NetManager.MaxSlots);
        private static readonly VersusView.Wizard[] _wizards = new VersusView.Wizard[NetManager.MaxSlots];
        private static VersusView.Picture _picture;
        private static int _frame = -1;
        private static float _watchesSince = -1f;
        private static int _told = VersusView.Everybody; // whom the last line named
        private static bool _hintShown; // of this fall
        private static string _line = string.Empty;

#if DEBUG
        internal static VersusView View => _view;
        internal static string Line => _line;
#endif

        private static void Init(ConfigFile cfg) => Pump.Add(657, "versus watch", Tick);

        private static void OnSceneLoaded(string scene) => Forget();

        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            _view.Clear();
            System.Array.Clear(_wizards, 0, _wizards.Length);
            _picture = default;
            _frame = -1;
            _told = VersusView.Everybody;
            _watchesSince = -1f;
            _hintShown = false;
            TakeLineAway();
        }

        /// <summary>The own press of Interact chooses whom to watch, and is nothing else.</summary>
        internal static bool TakesInteract => (NetManager.IsConnected || NetManager.IsHost) && _view.MayChoose && Time.frameCount - _frame <= 1 && CameraFocus.IsVersus();

        /// <summary>Once a frame, by whoever asks first.</summary>
        /// <param name="middle">Where the game would look.</param>
        internal static VersusView.Picture Look(Vector2 middle)
        {
            if (_frame == Time.frameCount) return _picture;
            _frame = Time.frameCount;
            var scripts = GameController.playerScripts;
            for (int slot = 0; slot < _wizards.Length; slot++)
            {
                Player? wizard = scripts != null && slot < scripts.Length ? scripts[slot] : null;
                _wizards[slot] = default;
                if (wizard == null) continue;
                Vector3 at = wizard.transform.position;
                _wizards[slot] = new VersusView.Wizard { Here = true, Lives = wizard.fsm == null || wizard.fsm.currentStateName != "Dead", X = at.x, Y = at.y };
            }
            var games = new VersusView.Picture { X = middle.x, Y = middle.y, Size = CameraController.originalCameraSize };
            _picture = _view.Look(_wizards, InputCapture.LocalSlot, VersusRound.Live, !CameraFocus.InArena(), games, Camera.main.aspect, Time.time); // the clock that the game moves the camera by, also in the slow motion of a death
            return _picture;
        }

        /// <summary>Not in versus any more.</summary>
        internal static float SizeAfter(float size) => _view.SizeAfter(size, Time.time);

        private static void Tick()
        {
            if (!_view.Watches || !(NetManager.IsConnected || NetManager.IsHost) || !CameraFocus.IsVersus())
            {
                _watchesSince = -1f;
                _hintShown = false;
                _told = VersusView.Everybody;
                TakeLineAway();
                return;
            }
            float now = Time.unscaledTime;
            if (_watchesSince < 0f) _watchesSince = now;
            bool pressed = TakesInteract && InputCapture.InteractForWatching;
            if (pressed) _view.Next(_wizards);
            if (!_view.MayChoose)
            {
                TakeLineAway(); // one is left: nothing to choose
                _told = _view.Watched;
                return;
            }
            bool hintDue = !_hintShown && now - _watchesSince >= (VersusRound.JoinedToWatch ? HintAfterLineSec : HintAfterSec);
            if (!pressed && _view.Watched == _told && !hintDue) return;
            _hintShown = true;
            _told = _view.Watched;
            string button = Spectate.InteractName();
            _line = WatchWords.Of(_told == VersusView.Everybody ? "" : PlayerNames.Of(_told), button);
            GameUI.BroadcastNoticeMessage(_line, LineSec);
            Plugin.Log.LogInfo($"[Versus] watching {(_told == VersusView.Everybody ? "everybody" : "slot " + _told)}{(pressed ? ", by the button" : "")}");
        }

        private static void TakeLineAway()
        {
            if (_line.Length == 0) return;
            if (GameUI.noticeText == _line) GameUI.noticeText = string.Empty;
            _line = string.Empty;
        }
    }
}
