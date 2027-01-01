using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// How far a guest's phantom knight is behind the host's, and whether it hurries. The host tells of every strike and of the end of every run. A game that stood still for 0.2 s right after
    /// the cast counted only a part of that, and its knights struck that much later than on all other screens until they were gone (soak-versus-4p 2026-12-29_22-02-09, 252.3 s; after 0.38 s
    /// of standstill at 1053.9 s). Uses no Unity type.
    /// </summary>
    internal sealed class CatchUp
    {
        internal const float Least = 0.12f; // seconds; less is the way of the words and a slow picture
        internal const float Level = 0.03f; // one that was late hurries until it is no more than that behind
        internal const float Faster = 2f;
        private const int Steps = 16;       // two for each strike, and a knight has six at most

        private readonly float?[] _heard = new float?[Steps]; // when the host's had come to this step
        private readonly int?[] _came = new int?[Steps];      // the same by the clock of the network, not read yet
        private bool _unread;
        private int _at = -1;
        private float _behind;
        private bool _hurries, _wasLate;

        /// <param name="progress">SharedRun.Progress of the host's knight, by its word.</param>
        /// <param name="at">When the word came, in the time of the game.</param>
        internal void Hears(int progress, float at)
        {
            if (progress >= 0 && progress < Steps && _heard[progress] == null) _heard[progress] = at;
        }

        /// <summary>
        /// A word came then, by the clock of the network. In a frame that stands still it is read at the end of that same frame, and the time of the game is then still that of its beginning:
        /// a word that had waited 0.34 s was taken for 0.35 s older than it was (2026-12-30_10-33-14). So it gets its time in the game only in the next frame (Reads).
        /// </summary>
        internal void Came(int progress, int atMs)
        {
            if (progress < 0 || progress >= Steps || _heard[progress] != null || _came[progress] != null) return;
            _came[progress] = atMs;
            _unread = true;
        }

        /// <summary>In every frame, before Look.</summary>
        /// <param name="now">The time of the game in this frame.</param>
        /// <param name="beganMs">When this frame began, by the clock of the network (FrameClock).</param>
        internal void Reads(float now, int beganMs, float scale)
        {
            if (!_unread) return;
            _unread = false;
            for (int i = 0; i < Steps; i++)
            {
                if (!(_came[i] is int at)) continue;
                _came[i] = null;
                Hears(i, now - Math.Max(0, beganMs - at) / 1000f * scale);
            }
        }

        /// <summary>Once in every frame. How fast it goes now: 1 as always.</summary>
        /// <param name="progress">SharedRun.Progress of this knight.</param>
        internal float Look(int progress, float now, float frameSec)
        {
            if (_hurries) _behind -= frameSec * (Faster - 1f);
            if (progress != _at)
            {
                _at = progress;
                // It has come to this step just now. Without a word it is ahead.
                _behind = progress >= 0 && progress < Steps && _heard[progress] is float then ? now - then : 0f;
                if (_behind <= Level) _wasLate = false;
            }
            // The host's has come to one that this one has still before it.
            for (int next = Math.Min(progress, Steps) - 1; next >= 0; next--)
            {
                if (!(_heard[next] is float since)) continue;
                _behind = Math.Max(_behind, now - since);
                break;
            }
            // It wins less than it counts: some frames of each run stay as long as ever. With Least at the next step as well the rest of up to 0.12 s stayed until it was gone
            // (trial of KNIGHTSLATE2, 2026-12-30_09-45-15: 0.13 to 0.15 s from 1.5 s after the cast on).
            _hurries = _behind > (_hurries ? 0f : _wasLate ? Level : Least);
            if (_hurries) _wasLate = true;
            return _hurries ? Faster : 1f;
        }

        private const float Picture = 1f / 60f; // it dashes in the picture after

        /// <summary>
        /// The other way round: a knight that ended its run before the host's did waits for that word, and then dashed at once, for it had gathered meanwhile. The host's gathers first. So it stayed as
        /// far ahead at every strike. When the host's pictures took 45 ms that was a tenth of a second: it struck a wizard who was thrown away just then, the host's went after him and
        /// struck 0.4 s later, 5.5 units away (moments-random-versus 2026-12-30_23-32-58, 78.7 and 79.1 s). True: it gathers a little longer, until the host's dashes.
        /// </summary>
        /// <param name="progress">SharedRun.Progress of this knight, at the end of a run.</param>
        /// <param name="ended">When that run ended here.</param>
        /// <param name="gathers">How long the game lets it gather: SharedRun.Gathers.</param>
        internal bool IsEarly(int progress, float ended, float gathers, float now) =>
            progress >= 0 && progress < Steps && _heard[progress] is float there && there - ended > Level && now < there + gathers - Picture;

        /// <summary>
        /// What is left of a body's speed after the further part of a physics step that one in a hurry makes, as the engine slows it. After its strike a knight sets off at 68 units a second and
        /// has 13 left 0.15 s later. In half the time it kept more of that, ran 8.3 units instead of 5.5 (same trial), and its next dash was longer by what it had won.
        /// </summary>
        internal static float Slowed(float drag, float pace, float stepSec) => 1f / (1f + Math.Max(0f, drag) * Math.Max(0f, pace - 1f) * stepSec);
    }

    /// <summary>
    /// When a frame began, by the clock of the network. The engine's own time of a frame has another beginning; how far the two are apart is seen once in every frame, late in it, so the least
    /// of the last few is the nearest. A frame that stood still is never the least. Uses no Unity type.
    /// </summary>
    internal sealed class FrameClock
    {
        private const int Frames = 16;
        private readonly int[] _apart = new int[Frames];
        private int _seen;

        /// <param name="nowMs">The clock of the network, now.</param>
        /// <param name="frameSec">The engine's real time of this frame.</param>
        internal void Sees(int nowMs, float frameSec)
        {
            _apart[_seen % Frames] = nowMs - Ms(frameSec);
            _seen = _seen == 2 * Frames - 1 ? Frames : _seen + 1; // full from Frames on
        }

        internal int BeganMs(float frameSec)
        {
            int least = _seen > 0 ? _apart[0] : 0;
            for (int i = 1; i < Math.Min(_seen, Frames); i++) least = Math.Min(least, _apart[i]);
            return Ms(frameSec) + least;
        }

        private static int Ms(float sec) => (int)(sec * 1000.0);
    }
}
