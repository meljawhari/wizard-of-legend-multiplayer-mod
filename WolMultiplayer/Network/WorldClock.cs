using System.IO;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The host's word whether the world stands, and the clock of that world: the host's, less all the time in which its world has stood. What happens in the world at set moments goes by it and
    /// not by the host's own clock (the poses of the hub, SharedMoments; the countdown of a versus round). So a friend who comes into a standing world finds it as it was when it stopped, and
    /// after a pause everything goes on where it was, in step with the pictures.
    /// [slot 0xFF][flags: bit0 = it stands, bit1 = by the host alone][i32 ms: while it stands, the clock of the world; else how far that is behind the host's]. Uses no Unity type.
    /// </summary>
    internal struct WorldClock
    {
        internal const byte World = 0xFF;
        internal const int Bytes = 6;

        private int _ms; // as in the word

        internal bool Stands { get; private set; }

        /// <summary>By the host's own open menu, so it stands for a friend without one too.</summary>
        internal bool HostsOwn { get; private set; }

        /// <summary>Host.</summary>
        internal void Set(bool stands, bool hostsOwn, long hostMs)
        {
            if (stands != Stands) _ms = (int)(hostMs - _ms); // from the one to the other
            Stands = stands;
            HostsOwn = stands && hostsOwn;
        }

        internal byte[] Word() =>
            new[] { World, (byte)((Stands ? 1 : 0) | (HostsOwn ? 2 : 0)), (byte)_ms, (byte)(_ms >> 8), (byte)(_ms >> 16), (byte)(_ms >> 24) };

        /// <summary>Guest.</summary>
        internal void Hear(byte[] word)
        {
            if (word.Length != Bytes || word[0] != World) throw new InvalidDataException($"PauseState of the world with {word.Length} bytes");
            Stands = (word[1] & 1) != 0;
            HostsOwn = Stands && (word[1] & 2) != 0;
            _ms = word[2] | word[3] << 8 | word[4] << 16 | word[5] << 24;
        }

        internal long At(long hostMs) => Stands ? _ms : hostMs - _ms;
    }
}
