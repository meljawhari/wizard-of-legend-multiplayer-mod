using System;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// The game of a player stands still although the line is fine: they drag the window, or their disk is slow (Network/Standstill.cs).
    /// After 2 s the others read who is being waited for, and the wizard lets go of its buttons on every screen. In co-op it cannot be
    /// hurt meanwhile (Departures); in versus it can, or holding the window would save anyone. If it is the host whose game stands
    /// still, so does the world on the guests' screens. The host sees it of its guests and tells the others; each guest sees it of the host.
    /// </summary>
    [ModFeature]
    internal static class StandingStill
    {
        private const float RepeatSec = 3f; // the game takes a notice away after a few seconds

        private static readonly bool[] _still = new bool[NetManager.MaxSlots];
        private static float _repeatAt;

        internal static bool Of(int slot) => _still[slot];

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(724, "standing still", Tick); // before "away wizards"

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            int first = NetManager.IsHost ? 1 : 0, last = NetManager.IsHost ? NetManager.MaxSlots - 1 : 0;
            for (int slot = first; slot <= last; slot++)
            {
                // While this screen loads, everybody does.
                bool still = NetManager.StandsStill(slot) && (_still[slot] || !LoadingScreen.loading);
                if (still == _still[slot]) continue;
                var news = still ? PlayerNews.StandsStill : PlayerNews.Returned;
                Plugin.Log.LogInfo($"[Still] The game of slot {slot} {(still ? "stands still" : "goes on")}");
                if (NetManager.IsHost) PlayerNotices.Tell(news, slot);
                else PlayerNotices.Show(new PlayerNotice { News = news, Slot = (byte)slot });
            }
            if (Array.IndexOf(_still, true) < 0 || Time.unscaledTime < _repeatAt) return;
            for (int slot = 0; slot < _still.Length; slot++)
                if (_still[slot]) PlayerNotices.Show(new PlayerNotice { News = PlayerNews.StandsStill, Slot = (byte)slot });
        }

        /// <summary>Every notice about a player that is shown here.</summary>
        internal static void Heard(PlayerNotice notice)
        {
            bool still = notice.News == PlayerNews.StandsStill;
            if (still) _repeatAt = Time.unscaledTime + RepeatSec;
            if (still && !_still[notice.Slot]) NetManager.HoldStill(notice.Slot);
            _still[notice.Slot] = still;
        }

        private static void OnPeerLeft(int slot) => _still[slot] = false;
        private static void OnSessionEnd() => Array.Clear(_still, 0, _still.Length);
    }
}
