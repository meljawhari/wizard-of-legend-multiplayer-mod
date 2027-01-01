using System.IO;

namespace WolMultiplayer.Network
{
    // Greeters 0x60, both ways, reliable: [u8 bits] the people of the hub that have come out. The host tells all of them as they are
    // whenever that changes, a guest tells the one that has just come out on its screen (GreeterSync.cs). Uses no Unity type.
    internal sealed class Greeters
    {
        internal const byte Tomi = 1, Mimi = 2, Ward = 4, All = 7;
        private byte _known; // shown here at the last look
        private byte _due;   // out elsewhere, and not here yet

        internal static byte[] Write(byte bits) => new[] { bits };

        internal static byte Read(byte[] data)
        {
            if (data.Length != 1 || data[0] > All) throw new InvalidDataException($"greeters: {data.Length} bytes");
            return data[0];
        }

        /// <summary>Host: what to tell every guest; null: nothing has changed.</summary>
        internal byte? HostNews(byte shown)
        {
            _due &= (byte)~shown;
            if (shown == _known) return null;
            _known = shown;
            return shown;
        }

        /// <summary>Guest: what to tell the host; null: nobody new has come out here.</summary>
        internal byte? GuestNews(byte shown)
        {
            var news = (byte)(shown & ~_known);
            _known = shown;
            _due &= (byte)~shown;
            return news == 0 ? (byte?)null : news;
        }

        /// <summary>Host: a guest's word adds to what is to come out here.</summary>
        internal void HearGuest(byte bits) => _due |= bits;

        /// <summary>Guest: the host's word is all there is; what it no longer names is not waited for.</summary>
        internal void HearHost(byte bits) => _due = bits;

        /// <summary>Who is to come out here.</summary>
        internal byte Due(byte shown) => (byte)(_due & ~shown);

        /// <summary>This one has come out by the word of the others: not news for them.</summary>
        internal void CameOut(byte one)
        {
            _known |= one;
            _due &= (byte)~one;
        }

        internal void ForgetDue() => _due = 0;

        internal void Clear() => _known = _due = 0;
    }
}
