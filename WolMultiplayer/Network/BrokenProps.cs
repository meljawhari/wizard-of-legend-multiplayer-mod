using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // How many props of one kind are broken at one place. The game's decorations can put two plants on the same spot, and
    // then "one is broken there" does not say whether there is still one to break. The two can be unlike, a wide one and a tall one, and of two rooms:
    // so each also has a look (PropSync.LookOf), and the word is for the one that has it. No Unity types: the unit tests link this file.
    internal sealed class BrokenProps
    {
        private const float SamePlace = 0.1f;

        private struct Broken
        {
            public ushort Type, Look;
            public float X, Y;
            public byte Count, OfLook;
        }

        private readonly Dictionary<int, Broken> _byId = new Dictionary<int, Broken>();

        /// <summary>Notes it once.</summary>
        /// <returns>how many are broken there with it, as it was when it was noted</returns>
        /// <param name="ofLook">the same, of those that look like it</param>
        internal byte Add(int id, ushort type, float x, float y, ushort look, out byte ofLook)
        {
            if (!_byId.TryGetValue(id, out var broken))
            {
                broken = new Broken { Type = type, Look = look, X = x, Y = y, Count = Next(At(type, x, y, null)), OfLook = Next(At(type, x, y, look)) };
                _byId.Add(id, broken);
            }
            ofLook = broken.OfLook;
            return broken.Count;
        }

        internal bool Has(int id) => _byId.ContainsKey(id);

        private static byte Next(int count) => WireFit.Byte("props broken in one place", count + 1);

        /// <summary>Whether this side has broken as many there as the other one had with this one.</summary>
        /// <param name="stands">One that looks like it still stands here. Else the number of all has to do: a look that this side does not know must not keep the word waiting.</param>
        internal bool Includes(PropBroken news, bool stands) =>
            news.OfLook > 0 && At(news.Type, news.HomeX, news.HomeY, news.Look) >= news.OfLook
            || !(stands && news.OfLook > 0) && At(news.Type, news.HomeX, news.HomeY, null) >= news.Count;

        internal void Clear() => _byId.Clear();

        private int At(ushort type, float x, float y, ushort? look)
        {
            int count = 0;
            foreach (var broken in _byId.Values)
            {
                float dx = broken.X - x, dy = broken.Y - y;
                if (broken.Type == type && (look == null || broken.Look == look) && dx * dx + dy * dy < SamePlace * SamePlace) count++;
            }
            return count;
        }
    }
}
