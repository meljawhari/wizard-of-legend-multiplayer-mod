using System;

namespace WolMultiplayer.Network
{
    // The same number on every instance for the same script at the same place. Uses no Unity type.
    internal static class PlaceSeed
    {
        internal static int Of(string script, float x, float y)
        {
            uint hash = 2166136261; // FNV-1a
            foreach (char c in script) hash = unchecked((hash ^ c) * 16777619);
            hash = unchecked((hash ^ (uint)Step(x)) * 16777619);
            hash = unchecked((hash ^ (uint)Step(y)) * 16777619);
            // Neighbours must not get similar seeds: the game's generator starts out similar for those.
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x85EBCA6B);
            hash ^= hash >> 13;
            hash = unchecked(hash * 0xC2B2AE35);
            hash ^= hash >> 16;
            return unchecked((int)hash);
        }

        // Things stand on multiples of 1/8 or 1/10. The limits lie between those, so that the last
        // digits, which can differ, do not matter.
        private static int Step(float at) => (int)Math.Floor(at * 8.0 + 0.3);
    }
}
