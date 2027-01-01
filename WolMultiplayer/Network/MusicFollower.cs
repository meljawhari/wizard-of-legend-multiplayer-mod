using System.IO;
using System.Text;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What the host asked its game to play, and in which scene. A guest's game asks for the same by itself when the
    /// same things happen there. Somebody who joins was not there when they happened (a round in versus has begun, somebody
    /// has walked through a door that changes the music), and keeps the music that the scene begins with.
    /// </summary>
    internal sealed class MusicFollower
    {
        // Intros and endings run on every screen by themselves, not to the frame. Only what stays different is wrong.
        internal const float PatienceSec = 5f;

        private string? _hostScene, _hostTrack;
        private string _own = ""; // a game that has asked for nothing yet is silent
        private float _since;

        /// <summary>The host's word.</summary>
        internal void Hear(string scene, string track, float now)
        {
            _hostScene = scene;
            _hostTrack = track;
            _since = now;
        }

        /// <summary>The own game has asked for a track; empty is silence.</summary>
        internal void Asked(string track, float now)
        {
            _own = track;
            _since = now;
        }

        /// <summary>The track to change to, or null.</summary>
        internal string? Due(string scene, bool loading, float now)
        {
            if (loading || _hostTrack == null || scene != _hostScene)
            {
                _since = now;
                return null;
            }
            return _own != _hostTrack && now - _since >= PatienceSec ? _hostTrack : null;
        }

        internal void Forget() => _hostScene = _hostTrack = null;
    }

    // Music 0x59, host to guests: [name of the scene][name of the track, without the album; empty = silence], see MusicSync.
    internal static class MusicWire
    {
        internal const int MaxName = 64;

        internal static byte[] Write(string scene, string track)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Cut(scene));
                w.Write(Cut(track));
                return ms.ToArray();
            }
        }

        internal static void Read(byte[] data, out string scene, out string track)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                scene = WireRead.Name(r, MaxName);
                track = WireRead.Name(r, MaxName);
                if (ms.Position != ms.Length) throw new InvalidDataException("Music with more than two names");
            }
        }

        // The game's own names are far shorter. One that is not would be refused by every guest.
        private static string Cut(string name) => Encoding.UTF8.GetByteCount(name) <= MaxName ? name : "";
    }
}
