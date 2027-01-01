#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// How long the games of a test stood still, for its fixed waits: "one second, then the guest has it too" is true only while the guest's
    /// game runs. A long frame of the busy computer in one of the games makes such a wait longer by as much; without one it is exactly as long as
    /// it says. What a test does on purpose (LaneLink.Nap) does not count, but a wait that begins right after it, in the same frame, begins when it is over: the time
    /// of a frame is that of its beginning, so two seconds after a nap of 2.6 were over at once, and tap-in-a-standstill asked before the guest could know
    /// (tap-edge 2026-12-30_12-20-31). Uses no Unity type.
    /// </summary>
    internal sealed class HeldUp
    {
        /// <summary>A longer frame is a standstill. What is left of it then is an ordinary frame.</summary>
        internal const float LongFrameSec = 0.25f, FrameSec = 0.05f;
        /// <summary>Guests report every 0.1 s.</summary>
        internal const float SilentSec = 0.35f;
        /// <summary>No wait gets longer than this, and who has been silent for as long is gone.</summary>
        internal const float MostSec = 4f;

        private sealed class Guest
        {
            public float Lost, HeardAt;
            public bool Naps;
        }

        private readonly Dictionary<int, Guest> _guests = new Dictionary<int, Guest>();
        private float _last = -1f, _meant;

        /// <summary>What this game lost in long frames since the start, in seconds.</summary>
        internal float Lost { get; private set; }

        /// <summary>Each frame, before anything else.</summary>
        internal void Frame(float now)
        {
            float lost = now - _last - _meant;
            if (_last >= 0f && lost > LongFrameSec) Lost += lost - FrameSec;
            _last = now;
            _meant = 0f;
        }

        /// <summary>This game stands still on purpose in this frame.</summary>
        internal void Meant(float sec) => _meant += sec;

        /// <summary>Host: a guest's report. naps: it is about to stand still on purpose.</summary>
        internal void Heard(int slot, float now, float lost, bool naps)
        {
            if (!_guests.TryGetValue(slot, out var guest)) _guests[slot] = guest = new Guest();
            guest.Lost = lost;
            guest.HeardAt = now;
            guest.Naps = naps;
        }

        internal Wait Begin(float now, float sec) => new Wait(this, now, sec);

        internal sealed class Wait
        {
            private readonly HeldUp _games;
            private readonly Dictionary<int, float> _before = new Dictionary<int, float>();
            private readonly float _own, _until;

            internal Wait(HeldUp games, float now, float sec)
            {
                _games = games;
                _own = games.Lost;
                _until = now + games._meant + sec;
                foreach (var guest in games._guests) _before[guest.Key] = guest.Value.Lost;
            }

            internal bool Over(float now)
            {
                if (now < _until) return false;
                return now >= _until + MostSec || now >= _until + Longest(now);
            }

            /// <summary>How long the game that stood still longest did so since this began, in seconds. Not what it did on purpose.</summary>
            internal float Longest(float now)
            {
                float longer = _games.Lost - _own;
                foreach (var one in _games._guests)
                {
                    Guest guest = one.Value;
                    float silent = guest.Naps ? 0f : now - guest.HeardAt;
                    if (silent >= MostSec || !_before.TryGetValue(one.Key, out float before)) continue;
                    float its = guest.Lost - before + (silent > SilentSec ? silent : 0f);
                    if (its > longer) longer = its;
                }
                return longer;
            }
        }
    }
}
#endif
