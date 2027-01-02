using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Each game plays its music by itself: by the scene, and when a fight, a round or an ending begins. That is right on
    // every screen that was there. For a guest that came later the host says what it plays (Network/MusicFollower.cs).
    // The album (original, jazz, piano) is each player's own choice, so only the track counts.
    [ModFeature]
    internal static class MusicSync
    {
        private static readonly MusicFollower _follower = new MusicFollower();
        private static string _asked = "";
        private static string? _toldScene, _toldTrack; // host

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.Music, (from, data) =>
            {
                if (NetManager.IsHost) return;
                MusicWire.Read(data, out string scene, out string track);
                _follower.Hear(scene, track, Time.unscaledTime);
            });
            Pump.Add(662, "music", Tick);
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayBGM)), prefix: new HarmonyMethod(typeof(MusicSync), nameof(Asks)));

        private static void Asks(string __0)
        {
            _asked = __0 ?? "";
            _follower.Asked(_asked, Time.unscaledTime);
        }

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            string scene = ActiveScene.Name;
            if (NetManager.IsHost)
            {
                if (LoadingScreen.loading || (scene == _toldScene && _asked == _toldTrack)) return;
                _toldScene = scene;
                _toldTrack = _asked;
                NetManager.SendMsg(MsgType.Music, MusicWire.Write(scene, _asked));
                return;
            }
            string? track = _follower.Due(scene, LoadingScreen.loading, Time.unscaledTime);
            if (track == null) return;
            Plugin.Log.LogInfo($"[Music] the host plays '{ThrottledLog.Printable(track, 64)}' in {scene}, here it was '{_asked}': changed");
            SoundManager.PlayBGM(track);
        }

#if DEBUG
        /// <summary>The track that this game was asked for last; empty = silence.</summary>
        internal static string Asked => _asked;
#endif

        private static void OnPeerJoined(int slot) => _toldScene = null; // tells everybody again
        private static void OnSessionEnd()
        {
            _toldScene = null;
            _follower.Forget();
        }
    }
}
