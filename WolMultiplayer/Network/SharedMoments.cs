using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Something that happens again and again after a random pause, at the same moments on every screen: they depend only on
    // what it is and on the clock of the host's world (PauseSync.WorldMs), so somebody who joins later is in step at once. Uses no Unity type.
    internal sealed class SharedMoments
    {
        internal const int GraceMs = 500; // a screen that was busy at the moment itself still does it

        // The spell book (SpellBookNpc) strikes a pose only when it has breathed once in and out since the last one, which takes 3.77 s. Its
        // longer pose takes 1.6 s. Moments that come sooner are skipped by some screens and not by others, for as long as they
        // stand there: which ones hangs on when the last breath began. So the next one never comes before the book is through. The
        // game lets 4.2 to 5.4 s pass.
        internal const int BookBreathMs = 3767, BookPoseMs = 1600;
        private const int BookLeastMs = 5500, BookMostMs = 6500;

        internal static SharedMoments OfTheBook() => new SharedMoments("SpellBookNpc", BookLeastMs, BookMostMs);

        private readonly string _what;
        private readonly int _period, _spread;
        private long _last = -1, _settled = -1; // _settled: up to this one the screen has done them, or knows what it would look like

        // The pauses are between these two long, as those of the game.
        internal SharedMoments(string what, int leastMs, int mostMs)
        {
            _what = what;
            _period = (leastMs + mostMs) / 2;
            _spread = (mostMs - leastMs) / 2;
        }

        // Whether one is due and not done yet; then also the seed of its dice.
        internal bool IsDue(long hostMs, out int seed)
        {
            long number = hostMs / _period;
            seed = PlaceSeed.Of(_what, number, 1f);
            long late = hostMs - MomentOf(number);
            return number != _last && late >= 0 && late < GraceMs;
        }

        // The last one that has begun, for a room that appears in a world that stands: it goes on from there, and is done.
        internal void GoOn(long worldMs, out int seed, out int sinceMs)
        {
            long number = worldMs / _period;
            if (MomentOf(number) > worldMs) number--;
            seed = PlaceSeed.Of(_what, number, 1f);
            sinceMs = (int)(worldMs - MomentOf(number));
            _last = _settled = number;
        }

        // The dice of the last ones that are over, the oldest first. One that a screen may still do late is not among them.
        internal IEnumerable<int> SeedsOfThePast(long hostMs, int count)
        {
            long last = LastOver(hostMs);
            for (long number = last - count + 1; number <= last; number++) yield return PlaceSeed.Of(_what, number, 1f);
        }

        private long LastOver(long hostMs)
        {
            long last = hostMs / _period;
            return hostMs - MomentOf(last) < GraceMs ? last - 1 : last;
        }

        // One is over that this screen neither did nor settled: whatever remembers the last one is a step behind the others.
        internal bool HasMissed(long hostMs) => LastOver(hostMs) > _settled;

        // One that is done already stays so, though another screen may still do it.
        internal void Settle(long hostMs) => _settled = _last == hostMs / _period ? _last : LastOver(hostMs);

        internal void Done(long hostMs) => _last = _settled = hostMs / _period;

        internal long MomentOf(long number) => number * _period + unchecked((uint)PlaceSeed.Of(_what, number, 0f)) % (_spread + 1);
    }
}
