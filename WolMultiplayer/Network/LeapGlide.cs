using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>The way from where a leap lands on this screen to where the host's lands, in small steps: a wizard in the air is not put four units aside in one picture.</summary>
    internal sealed class LeapGlide
    {
        internal const float GlideSec = 0.2f; // four units in it are half as fast as a dash. The leap up of Heroic Leap lasts 0.6 s
        internal const float Least = 0.5f, Most = 15f; // less comes of the two screens' pictures and is put right after the landing; more is no leap that went wrong

        private Vector2 _left;
        private float _sec;

        internal bool Active => _sec > 0f;

        // Unless one of the two places lies over a pit and the other does not. Then the one wizard strikes as it comes down and the other falls (moments-random-fight 2026-12-30_09-21-49,
        // 248.1 s: 0.19 units), and no later correction takes the blow back.
        internal const float LeastAtAPit = 0.01f;

        /// <param name="pitUnderOne">One of the two places is over a pit, the other on firm ground.</param>
        internal bool Begin(Vector2 lands, Vector2 hostLands, bool pitUnderOne)
        {
            var off = new Vector2(hostLands.x - lands.x, hostLands.y - lands.y);
            double far = System.Math.Sqrt(off.x * off.x + off.y * off.y);
            if (far < (pitUnderOne ? LeastAtAPit : Least) || far > Most) return false;
            _left = off;
            _sec = GlideSec;
            return true;
        }

        /// <summary>
        /// Whether a copy that has come down over a pit falls at once, before the news says that the host's falls. The game strikes one picture after the landing, and a wizard that falls does
        /// so in between. The news is 5 to 15 ms behind: a picture of 60 a second is longer than that, one of 120 is not, and the copy struck where the host's fell without a blow
        /// (slam-lands+fps120 2026-12-31_07-19-20, 79.5 s).
        /// </summary>
        /// <param name="told">The host has said where this very cast comes down.</param>
        /// <param name="apart">Between there and where the copy came down.</param>
        /// <param name="pitThere">That place is over a pit.</param>
        /// <param name="pitAround">Of a leap that nobody tells of: there is a pit under the copy and Least around it, so the host's is over it too.</param>
        internal static bool FallsBeforeTheNews(bool told, float apart, bool pitThere, bool pitAround) => told ? pitThere && apart < Least : pitAround;

        /// <summary>By how much both ends of the flight move in this picture.</summary>
        internal Vector2 Step(float sec)
        {
            if (_sec <= 0f || sec <= 0f) return new Vector2(0f, 0f);
            float part = System.Math.Min(1f, sec / _sec);
            var by = new Vector2(_left.x * part, _left.y * part);
            _left = new Vector2(_left.x - by.x, _left.y - by.y);
            _sec = part >= 1f ? 0f : _sec - sec;
            return by;
        }

        internal void Clear()
        {
            _left = new Vector2(0f, 0f);
            _sec = 0f;
        }
    }
}
