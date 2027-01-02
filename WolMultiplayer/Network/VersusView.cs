using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// What the camera shows in versus: whom it counts, the middle, how far it zooms out, and whom a fallen player watches. A dead body counts for nothing, on nobody's
    /// screen. Until package VERSUSWATCH it did on that of its own player: the camera stayed 65 % on it, and zoomed out to whoever was farthest from it.
    ///   - The own wizard lives: more toward it than toward the middle of the others.
    ///   - It lies, or this player only watches: everybody who lives, or one of them by choice.
    ///   - The last death of a round leaves the picture as it is: the two of the last fight stay counted, until all are up again.
    ///   - With two players all is as it was.
    /// Every change glides. Uses no Unity type: the unit tests link this file. Times are in seconds, places in the game's units.
    /// </summary>
    internal sealed class VersusView
    {
        internal const int Everybody = -1;
        internal const float OwnShare = 0.65f;     // how far from the middle of the others toward the own wizard
        internal const float ZoomPerUnit = 0.42f;  // the game's: half the height of the picture, for each unit between two wizards
        internal const float GlideSec = 0.6f;
        internal const float MarginY = 3f;         // above the highest and below the lowest: the names, and the bars at the top
        internal const float MarginX = 2.5f;
        private const int Crowd = 3;

        internal struct Wizard
        {
            public bool Here, Lives;
            public float X, Y;
        }

        internal struct Picture
        {
            public float X, Y;
            public float Size; // half the height, as the engine has it
        }

        private readonly bool[] _counted;
        private bool _crowd, _shows, _special;
        private int _key, _living;
        private Picture _last, _offset;
        private float _changedAt;

        internal VersusView(int slots) => _counted = new bool[slots];

        /// <summary>The own wizard lies, or there is none, and others fight on.</summary>
        internal bool Watches { get; private set; }

        /// <summary>The one who is watched, or Everybody.</summary>
        internal int Watched { get; private set; } = Everybody;

        /// <summary>There are two or more to choose from.</summary>
        internal bool MayChoose => Watches && _living >= 2;

        internal bool Counts(int slot) => _counted[slot];

        internal void Clear()
        {
            Array.Clear(_counted, 0, _counted.Length);
            _crowd = _shows = _special = Watches = false;
            _living = _key = 0;
            _last = _offset = default;
            _changedAt = 0f;
            Watched = Everybody;
        }

        /// <summary>The button: everybody, then one after the other, then everybody again.</summary>
        internal void Next(Wizard[] all)
        {
            if (!MayChoose) return;
            Watched = After(all, Watched);
        }

        // By slot, upwards. After the last one comes everybody.
        private static int After(Wizard[] all, int from)
        {
            for (int slot = from + 1; slot < all.Length; slot++)
                if (all[slot].Here && all[slot].Lives) return slot;
            return Everybody;
        }

        /// <summary>The picture of this frame.</summary>
        /// <param name="runs">A round runs: whoever has no wizard in it watches.</param>
        /// <param name="duel">The duel after a boss, where the game shows the middle of all who live, the own wizard too.</param>
        /// <param name="games">What the game itself would show.</param>
        /// <param name="aspect">Width of the picture by its height.</param>
        internal Picture Look(Wizard[] all, int own, bool runs, bool duel, Picture games, float aspect, float now)
        {
            int here = 0;
            _living = 0;
            foreach (Wizard one in all)
            {
                if (!one.Here) continue;
                here++;
                if (one.Lives) _living++;
            }
            _crowd = here >= Crowd || _crowd && _living < here; // also if somebody leaves while others lie
            bool ownHere = own >= 0 && own < all.Length && all[own].Here;
            // If the last two fall together, or the winner right after, the picture stays as well: nobody begins to watch then.
            Watches = ownHere ? _crowd && !all[own].Lives && (_living > 0 || Watches) : runs && here > 0;
            for (int slot = 0; slot < all.Length; slot++)
                _counted[slot] = all[slot].Here && (all[slot].Lives || _living < 2 && _counted[slot]);

            if (!Watches) Watched = Everybody;
            else if (Watched != Everybody && !(all[Watched].Here && all[Watched].Lives)) Watched = _living >= 2 ? After(all, Watched) : Everybody;

            Picture aim = Watches ? Watched != Everybody ? new Picture { X = all[Watched].X, Y = all[Watched].Y, Size = games.Size } : Around(all, games, aspect)
                : ownHere ? Usual(all, own, duel, games) : games;
            bool special = _crowd || Watches;
            return Glide(aim, Key(special, ownHere), special, now);
        }

        // Everybody who counts is in the picture, with room around. The middle between the outermost ones: that of their places would leave one of three who is far off at the edge.
        private Picture Around(Wizard[] all, Picture games, float aspect)
        {
            float left = float.MaxValue, right = float.MinValue, low = float.MaxValue, high = float.MinValue;
            for (int slot = 0; slot < all.Length; slot++)
            {
                if (!_counted[slot]) continue;
                left = Math.Min(left, all[slot].X);
                right = Math.Max(right, all[slot].X);
                low = Math.Min(low, all[slot].Y);
                high = Math.Max(high, all[slot].Y);
            }
            if (left > right) return games; // nobody
            float size = Math.Max((high - low) / 2f + MarginY, ((right - left) / 2f + MarginX) / Math.Max(aspect, 0.1f));
            return new Picture { X = (left + right) / 2f, Y = (low + high) / 2f, Size = Math.Max(games.Size, size) };
        }

        private Picture Usual(Wizard[] all, int own, bool duel, Picture games)
        {
            float x = 0f, y = 0f, farthest = 0f;
            int others = 0;
            for (int slot = 0; slot < all.Length; slot++)
            {
                if (slot == own || !all[slot].Here) continue;
                // With two the zoom has always counted a body, and the place has not.
                if (_crowd ? _counted[slot] : all[slot].Lives)
                {
                    x += all[slot].X;
                    y += all[slot].Y;
                    others++;
                }
                else if (_crowd) continue;
                float dx = all[slot].X - all[own].X, dy = all[slot].Y - all[own].Y;
                farthest = Math.Max(farthest, (float)Math.Sqrt(dx * dx + dy * dy));
            }
            var picture = new Picture { X = all[own].X, Y = all[own].Y, Size = Math.Max(games.Size, ZoomPerUnit * farthest) };
            if (duel && !_crowd)
            {
                picture.X = games.X;
                picture.Y = games.Y;
            }
            else if (others > 0)
            {
                float share = duel ? 1f / (others + 1) : OwnShare;
                picture.X = x / others + (all[own].X - x / others) * share;
                picture.Y = y / others + (all[own].Y - y / others) * share;
            }
            return picture;
        }

        // What makes another picture: a new one is glided to.
        private int Key(bool special, bool ownHere)
        {
            if (!special) return ownHere ? -1 : -2;
            int key = Watches ? 1 + (Watched + 1) * 2 : 0;
            if (Watched == Everybody)
                for (int slot = 0; slot < _counted.Length; slot++)
                    if (_counted[slot]) key |= 1 << (slot + 8);
            return key;
        }

        // From where the picture is now, also in the middle of another glide. The goal may move meanwhile: what fades is the way that is left to it.
        private Picture Glide(Picture aim, int key, bool special, float now)
        {
            if (!_shows || key != _key)
            {
                bool glides = _shows && (special || _special || now - _changedAt < GlideSec);
                _offset = glides ? new Picture { X = _last.X - aim.X, Y = _last.Y - aim.Y, Size = _last.Size - aim.Size } : default;
                _changedAt = glides ? now : now - GlideSec;
            }
            _shows = true;
            _key = key;
            _special = special;
            float left = Left(now);
            _last = new Picture { X = aim.X + _offset.X * left, Y = aim.Y + _offset.Y * left, Size = aim.Size + _offset.Size * left };
            return _last;
        }

        // 1 at first, 0 at the end, slow at both.
        private float Left(float now)
        {
            float t = Math.Min(1f, Math.Max(0f, (now - _changedAt) / GlideSec));
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>The duel after a boss is over and the camera is co-op's again: only the zoom still glides back. Asked in every frame until it is the game's own size.</summary>
        internal float SizeAfter(float size, float now)
        {
            if (!_shows) return size;
            const int Over = -3;
            float shown = Glide(new Picture { X = _last.X, Y = _last.Y, Size = size }, Over, false, now).Size;
            if (now - _changedAt >= GlideSec) Clear();
            return shown;
        }
    }
}
