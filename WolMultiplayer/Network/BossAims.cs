using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Where the host's bosses aimed, each pick in a message of its own. The stream of states tells it too, up to 0.05 s and a long frame
    /// later, and only the last pick. The copies are about 0.1 s behind: a ball of arrows that the air boss threw 0.11 s after its attack
    /// began was aimed before the place came, at a wizard that had run on (playthrough-earth 2026-12-27, version 282, 1049.5 s).
    /// Uses no Unity type.
    /// </summary>
    internal sealed class BossAims
    {
        internal const int Most = 32;
        internal const float KeepSec = 5f; // then the number of the state may mean another one

        private struct Told
        {
            public ShotPlace News;
            public float Until;
        }
        private readonly List<Told> _told = new List<Told>();

        /// <summary>Of two for the same pick the later one counts: the first is where the wizard is, the second where the boss then aims.</summary>
        internal void Hear(ShotPlace news, float now)
        {
            _told.RemoveAll(t => now >= t.Until || t.News.Enemy == news.Enemy && t.News.State == news.State && t.News.Number == news.Number);
            if (_told.Count >= Most) _told.RemoveAt(0);
            _told.Add(new Told { News = news, Until = now + KeepSec });
        }

        internal bool Find(int boss, byte state, int pick, out ShotPlace news)
        {
            for (int i = 0; i < _told.Count; i++)
            {
                news = _told[i].News;
                if (news.Enemy == boss && news.State == state && news.Number == (byte)pick) return true;
            }
            news = default(ShotPlace);
            return false;
        }

        internal void Clear() => _told.Clear();

        /// <summary>The number of a word that says only where the boss stood as he let off this part of his attack. It is no pick, so it must not be taken for one:
        /// after a pick each screen counts on.</summary>
        internal static int PartNumber(int part) => AimsOut.FinalPick + 1 + part % (byte.MaxValue - AimsOut.FinalPick);

        /// <summary>Where the host's boss stood himself with that pick or part. False: no word of it.</summary>
        internal bool Stood(int boss, byte state, int number, out float x, out float y)
        {
            bool found = Find(boss, state, number, out var told);
            x = told.DirX;
            y = told.DirY;
            return found;
        }

        /// <summary>From where the host's boss stood to where his target did, of length 1. False: they stood in one place.</summary>
        internal static bool Way(ShotPlace told, float moreX, float moreY, out float x, out float y)
        {
            x = told.X - told.DirX + moreX;
            y = told.Y - told.DirY + moreY;
            float length = (float)System.Math.Sqrt(x * x + y * y);
            if (length < 1e-5f) return false; // the game's own limit
            x /= length;
            y /= length;
            return true;
        }

        internal const float Far = 100f; // units

        /// <summary>A place on the line from (x, y) that way. Seen from anywhere near, it lies that way too: the bodies of two screens can be a
        /// unit apart in a dash, as far as the wizard is that the boss dashes up to.</summary>
        internal static void FarAlong(ref float x, ref float y, float wayX, float wayY)
        {
            x += Far * wayX;
            y += Far * wayY;
        }
    }

    /// <summary>Host: which picks of a boss go out at once. One that picks in every frame does not send a message for each: there the
    /// stream is near enough.</summary>
    internal struct AimsOut
    {
        internal const int Always = 4;            // of each state
        internal const float ApartSec = 0.05f;    // the stream's own pace
        internal const int FinalPick = 128;       // the number of a pick after one in every frame of a short wind-up (BossAimPlaces)

        private int _state, _pick; // + 1, 0 = none yet
        private float _at;

        internal bool Goes(byte state, int pick, float now)
        {
            bool again = _state == state + 1 && _pick == pick + 1;
            if (!again && _state == state + 1 && pick > Always && now - _at < ApartSec) return false;
            _state = state + 1;
            _pick = pick + 1;
            _at = now;
            return true;
        }
    }
}
