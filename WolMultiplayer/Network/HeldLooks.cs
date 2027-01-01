using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What a friend's water shot shows where it strikes a wall or a thing: splash, spark and sound. A guest's copy can be ahead of the host's and on another way, and splashed at an
    /// icicle that the host's never touched (spells-water 2026-12-29_02-07-45, 232.0 s). So the shot itself bounces at once, as always, and only what that shows waits for the
    /// host's word about this bounce. If the host's bounced elsewhere, it is not shown. Uses no Unity type.
    /// </summary>
    internal sealed class HeldLooks
    {
        internal const float GrazeSec = 0.05f; // a bounce is counted within the frame
        private const float SameBounceSec = 0.03f;

        private struct Look
        {
            public int Nth; // of the bounce, 0: not counted yet
            public float At;
            public Action Show;
        }

        private readonly List<Look> _looks = new List<Look>();

        internal int Count => _looks.Count;

        internal void Add(Action show, float now) => _looks.Add(new Look { At = now, Show = show });

        /// <summary>The copy has counted a bounce: what came before belongs to it.</summary>
        internal void Bounced(int nth)
        {
            for (int i = 0; i < _looks.Count; i++)
                if (_looks[i].Nth == 0) _looks[i] = new Look { Nth = nth, At = _looks[i].At, Show = _looks[i].Show };
        }

        /// <summary>The host's word about a bounce.</summary>
        /// <param name="same">The copy's was there too. Else what it showed there and after it never was.</param>
        internal void Told(int nth, bool same)
        {
            if (same) Take(look => look.Nth > 0 && look.Nth <= nth);
            else Drop();
        }

        /// <summary>The host's word that the shot is over. The last bounce has no word of its own.</summary>
        /// <param name="same">The copy struck there too.</param>
        internal void End(bool same)
        {
            float last = _looks.Count == 0 ? 0f : _looks[_looks.Count - 1].At;
            if (same) Take(look => last - look.At <= SameBounceSec);
            Drop();
        }

        /// <summary>It only grazed a thing and did not bounce: no word comes, so that shows after all. What waited longer than its word can take is not shown.</summary>
        /// <returns>How many it showed.</returns>
        internal int Tick(float now, float longestSec)
        {
            if (_looks.Count == 0) return 0;
            _looks.RemoveAll(look => now - look.At > longestSec);
            return Take(look => look.Nth == 0 && now - look.At > GrazeSec);
        }

        internal void Drop() => _looks.Clear();

        private int Take(Predicate<Look> which)
        {
            var due = _looks.FindAll(which);
            _looks.RemoveAll(which);
            foreach (var look in due) look.Show();
            return due.Count;
        }
    }
}
