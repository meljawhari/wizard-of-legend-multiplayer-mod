using System.IO;

namespace WolMultiplayer.Network
{
    // RunDeeds 0x45, guest to host: [u16 deeds]. Whom of the run's merchants and helpers the party has dealt with; the epilogue
    // shows their pictures. The game notes it on the screen where the deal is made. The host adds up what the guests tell and sends
    // the sum with RunNumbers. Uses no Unity type.
    internal static class RunDeeds
    {
        internal const ushort Arcana = 1, Relics = 2, Cursed = 4, Doctor = 8, Shuffler = 16, Collector = 32, Tailor = 64, Banker = 128, Pinata = 256;
        internal const ushort All = 511;
        /// <summary>What happens on a guest's own screen only. The rest the host's game notes by itself.</summary>
        internal const ushort ByGuests = Cursed | Doctor | Shuffler | Collector | Tailor | Banker;

        internal static byte[] Write(ushort deeds) => new[] { (byte)deeds, (byte)(deeds >> 8) };

        /// <summary>Host: what a guest cannot have done alone is left out.</summary>
        internal static ushort Read(byte[] data)
        {
            if (data.Length != 2) throw new InvalidDataException($"run deeds of {data.Length} bytes");
            return (ushort)((data[0] | data[1] << 8) & ByGuests);
        }
    }

    // A guest's side: what its game has noted and the host does not know yet.
    internal sealed class OwnDeeds
    {
        private ushort _sum, _told;

        /// <summary>What is to be told to the host, given what the game has noted; 0: nothing.</summary>
        internal ushort News(ushort noted)
        {
            _sum &= noted; // the game forgets all of it when a run begins
            _told &= noted;
            var news = (ushort)(noted & RunDeeds.ByGuests & ~(_sum | _told));
            _told |= news;
            return news;
        }

        /// <summary>The host's sum has come. Returns what the game is to have noted: the sum, and what was told since.</summary>
        internal ushort Take(ushort sum)
        {
            _sum = sum;
            _told &= (ushort)~sum;
            return (ushort)(_sum | _told);
        }

        internal void Clear() => _sum = _told = 0;
    }
}
