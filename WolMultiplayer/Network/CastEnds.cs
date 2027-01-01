namespace WolMultiplayer.Network
{
    // Host: a cast that moves its wizard until it meets somebody, and that is over without having met anybody. The guests are told then (ArcanaMeets):
    // a guest whose own wizard stopped at somebody knows at once that its place is wrong. Uses no Unity type.
    internal sealed class CastEnds
    {
        private struct Open
        {
            public bool Is, Met;
            public Catcher By;
            public CastId Cast;
            public int Thing; // which lunge. Of a vine the touch carries its number, and its wizard's state does not know that

            public bool Same(Catcher by, CastId cast, int thing) => Is && By == by && (by != Catcher.FreezingLunge || Thing == thing) && Cast.Equals(cast);
        }

        private readonly Open[] _open;

        internal CastEnds(int slots) => _open = new Open[slots];

        /// <summary>The host's met somebody.</summary>
        internal void Met(int slot, Catcher by, CastId cast, int thing)
        {
            if (slot >= 0 && slot < _open.Length) _open[slot] = new Open { Is = true, Met = true, By = by, Cast = cast, Thing = thing };
        }

        /// <summary>For each frame. can: the wizard is in such a cast, and it can still meet somebody. True: the one before met nobody.</summary>
        internal bool Ended(int slot, bool can, Catcher by, CastId cast, int thing, out TargetCaught nobody)
        {
            var was = _open[slot];
            nobody = default(TargetCaught);
            if (can && was.Same(by, cast, thing)) return false;
            _open[slot] = can ? new Open { Is = true, By = by, Cast = cast, Thing = thing } : default(Open);
            if (!was.Is || was.Met) return false;
            nobody = new TargetCaught { Caster = (byte)slot, By = was.By, Target = TargetCaught.Nobody, Cast = was.Cast, Thing = was.Thing };
            return true;
        }

        internal void Clear() => System.Array.Clear(_open, 0, _open.Length);
    }
}
