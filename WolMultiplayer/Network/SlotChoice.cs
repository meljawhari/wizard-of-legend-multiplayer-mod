using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Host: which slot a guest gets. tokens: per slot, the session token of the guest it belongs to, 0 = nobody.
    // A slot keeps its token when the connection ends, so its place stays free for that guest. No Unity types.
    internal static class SlotChoice
    {
        // The first slot that is neither in use nor kept, or -1: full. admitted counts the host.
        internal static int Free(ICollection<int> inUse, ulong[] tokens, int admitted)
        {
            for (int slot = 1; slot < admitted; slot++)
                if (!inUse.Contains(slot) && tokens[slot] == 0) return slot;
            return -1;
        }

        // The slot of the guest with this token, or -1.
        internal static int Of(ulong[] tokens, ulong token) => token == 0 ? -1 : Array.IndexOf(tokens, token);
    }

    // Guest: how far the host's clock is ahead: the middle one of the last few measurements. No Unity types.
    internal sealed class ClockOffset
    {
        private const int Kept = 5;
        private readonly List<long> _samples = new List<long>();

        internal int Ms { get; private set; }

        internal void Add(long offsetMs)
        {
            // Two games started within 24 days of each other; anything else is not a clock.
            if (offsetMs > int.MaxValue || offsetMs < -int.MaxValue) return;
            if (_samples.Count == Kept) _samples.RemoveAt(0);
            _samples.Add(offsetMs);
            var sorted = new List<long>(_samples);
            sorted.Sort();
            Ms = (int)sorted[sorted.Count / 2];
        }

        internal void Clear()
        {
            _samples.Clear();
            Ms = 0;
        }
    }
}
