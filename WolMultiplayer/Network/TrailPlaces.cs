using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>Guest: where the pieces of a trail came up on the host, which an enemy lays as it dashes (WaveWays.cs). Its own trail can begin later than the words come. Uses no Unity type.</summary>
    internal sealed class TrailPlaces
    {
        internal const float KeptSec = 5f; // a trail is laid in half a second, in slow motion in some more

        private struct Piece
        {
            public int Number, Step;
            public float X, Y, HeardAt;
        }

        private readonly List<Piece> _told = new List<Piece>();

        internal void Hears(int number, int step, float x, float y, float now)
        {
            _told.RemoveAll(one => now - one.HeardAt > KeptSec || one.Number == number && one.Step == step);
            _told.Add(new Piece { Number = number, Step = step, X = x, Y = y, HeardAt = now });
        }

        /// <summary>False: the host's has not come so far as this screen knows. A word that was lost is seen by a later one: that piece lies between its neighbours.</summary>
        internal bool Place(int number, int step, out float x, out float y)
        {
            Piece? before = null, after = null;
            x = y = 0f;
            foreach (var one in _told)
            {
                if (one.Number != number) continue;
                if (one.Step <= step && (before == null || one.Step > before.Value.Step)) before = one;
                if (one.Step >= step && (after == null || one.Step < after.Value.Step)) after = one;
            }
            if (!(after is Piece next)) return false;
            var last = before ?? next;
            float part = next.Step == last.Step ? 0f : (step - last.Step) / (float)(next.Step - last.Step);
            x = last.X + part * (next.X - last.X);
            y = last.Y + part * (next.Y - last.Y);
            return true;
        }

        internal void Clear() => _told.Clear();
    }
}
