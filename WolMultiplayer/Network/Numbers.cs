namespace WolMultiplayer.Network
{
    /// <summary>
    /// Numbers that go up by one, on the wire or in a table, and start over: inputs after 18 minutes, blows, casts. 0 says "none" everywhere, so no input,
    /// blow or cast gets it: a press with that number that met a stun waited it out whole. Whoever counts, counts with this; whoever
    /// keeps a number for long keeps it with KeptNear.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal static class Numbers
    {
        internal static ushort After(ushort number) => number == ushort.MaxValue ? (ushort)1 : (ushort)(number + 1);

        internal static ushort Before(ushort number) => number <= 1 ? ushort.MaxValue : (ushort)(number - 1);

        /// <summary>For a count from 1 on that goes over the wire in one byte: 1 to 255, and from 1 again. 0 stays 0.</summary>
        internal static byte InAByte(int count) => count <= 0 ? (byte)0 : (byte)((count - 1) % byte.MaxValue + 1);

        // Two numbers say which of them is newer only while they are less than half of all apart: nine minutes of inputs.
        internal const int Far = 16384;

        /// <summary>
        /// A number that is compared with later ones for as long as nothing new comes. With each news: one that is far back moves along, else it would be
        /// the newer one after nine minutes.
        /// </summary>
        internal static ushort KeptNear(ushort kept, ushort newest) => unchecked((short)(newest - kept)) > Far ? unchecked((ushort)(newest - Far)) : kept;
    }
}
