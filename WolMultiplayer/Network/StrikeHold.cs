using System.IO;

namespace WolMultiplayer.Network
{
    /// <summary>The host's enemy or helper has let something off from here, and its body was moved off by it (OwnKicks).</summary>
    internal struct LetOff
    {
        internal const int Size = 14;
        internal const byte Begins = 255; // a state that reckons its way from where it stands as it begins, or that begins on a fast way
        public ushort Enemy;
        public byte State; // the number of its state, as in the stream
        public byte Part;  // of the attack
        public float X, Y; // where the body stood
        public ushort At;  // the host's time in ms, its last 16 bits, as the stream has it

        internal byte[] Write()
        {
            using (var stream = new MemoryStream(Size))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Enemy);
                w.Write(State);
                w.Write(Part);
                w.Write(X);
                w.Write(Y);
                w.Write(At);
                return stream.ToArray();
            }
        }

        internal static LetOff Read(byte[] data)
        {
            if (data.Length != Size) throw new InvalidDataException($"LetOff of {data.Length} bytes");
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var word = new LetOff { Enemy = r.ReadUInt16(), State = r.ReadByte(), Part = r.ReadByte(), X = r.ReadSingle(), Y = r.ReadSingle(), At = r.ReadUInt16() };
                if (!IsPlace(word.X) || !IsPlace(word.Y)) throw new InvalidDataException("LetOff at no place");
                return word;
            }
        }

        private static bool IsPlace(float x) => x > -1e5f && x < 1e5f; // not NaN either
    }

    /// <summary>
    /// Guest: attacks that let something off where the body stands and move it off at once (OwnKicks). The body here is shown at the host's places in real time, and the copy
    /// winds up in the game's. So it stands where the host's stood until it has let off itself. The host says where that was and when. Until package KICKS3 the copy told it by
    /// how fast its body was shown to go: one message of a dash that begins in the middle of it is slower than a dash, so the copy had been taken along by up to
    /// 0.74 units before it held, and with each step of the last boss's air slashes, which are 11 units a second between two messages, it did not hold at all
    /// (own-kicks 2026-12-29_17-11-39). Uses no Unity type.
    /// </summary>
    internal struct StrikeHold
    {
        internal const float LongestSec = 0.3f; // of the game's time; then something is wrong, and the host's place counts
        // The way between two messages is drawn straight, so a body that stood until the middle of it seems to set off with the first one.
        // That is one interval, or longer if the host's frame was (EnemyTrack.DrawnBefore).
        private const float Near = 0.3f;
        private const int Most = 8; // a boss's blows are 0.25 s apart, and his copy is no more than that behind; as many states can begin between them

        private LetOff[]? _words; // the newest last
        private int _count;
        private bool _began;
        private byte _state, _part; // of the hold
        private float _since;

        /// <summary>For own-kicks: the host's body has been moved off, and this part has not been let off here.</summary>
        internal bool Holds { get; private set; }

        internal void Hear(LetOff word)
        {
            _words = _words ?? new LetOff[Most];
            if (_count == Most) System.Array.Copy(_words, 1, _words, 0, --_count);
            _words[_count++] = word;
        }

        /// <summary>
        /// Host: a blow does not end the way that the body is on, so its place is none where the copy may stand: in a leap, and while an earlier blow still throws it. A death says it
        /// all the same: its effects come from there, and the body glides after them.
        /// </summary>
        internal static bool FliesOn(string? from, string next, bool inTheAir) => (inTheAir || from != null && EnemyTrack.Interrupts(from)) && next != "Dead" && EnemyTrack.Interrupts(next);

        private LetOff _stop; // where the blow met it that ended its way
        private byte _stopFor;
        private bool _stopped;

        /// <summary>
        /// Guest, in a blow: where the way of the host's body ended, as far as this screen has not come there yet (EnemyTrack.FromTheStop). A second blow right after it has no place of its own
        /// (FliesOn), and the copy still does not go back.
        /// </summary>
        internal bool StoppedAt(byte state, out LetOff word)
        {
            if (Began(state, out word)) _stop = word;
            else if (!_stopped || (byte)(state - _stopFor) > 1) return _stopped = false;
            else word = _stop;
            _stopFor = state;
            return _stopped = true;
        }

        /// <summary>Where the host's body stood as it began this state.</summary>
        internal bool Began(byte state, out LetOff word)
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                word = _words![i];
                if (word.State == state && word.Part == LetOff.Begins) return true;
            }
            word = default(LetOff);
            return false;
        }

        /// <summary>He has left the place where he stood as his attack began, by so much. The slowest step of one that runs up is 0.2 units.</summary>
        internal static bool RanUp(float dx, float dy) => dx * dx + dy * dy > 0.1f * 0.1f;

        /// <summary>Guest: the first step of a state that asks in it where the body is. It is taken where the host's stood, every later one where the copy is.</summary>
        /// <param name="stepped">It has had a step already.</param>
        /// <param name="asks">It is such a state.</param>
        internal bool StepsFrom(byte state, bool stepped, bool asks, out LetOff word)
        {
            word = default(LetOff);
            return asks && !stepped && Began(state, out word);
        }

        // The numbers of states begin anew after 256. A word about one that is over must not be taken for that of the same number much later.
        private void ForgetThoseBefore(int state)
        {
            int kept = 0;
            for (int i = 0; i < _count; i++)
                if ((byte)(state - _words![i].State) is 0 or >= 128) _words[kept++] = _words[i];
            _count = kept;
        }

        /// <summary>What the host has said of the part that comes next here, or of the dash that comes after this state.</summary>
        internal bool Find(int state, int next, out LetOff word)
        {
            ForgetThoseBefore(state);
            if (state >= 0 && next < 0 && Began((byte)(state + 1), out word)) return true;
            for (int i = _count - 1; i >= 0; i--)
            {
                word = _words![i];
                if (next >= 0 && word.State == state && word.Part == next) return true;
            }
            word = default(LetOff);
            Holds = _began = false;
            return false;
        }

        /// <param name="word">From Find.</param>
        /// <param name="ago">So long ago the host's body let off, by what this screen shows of it; below 0: that is to come.</param>
        /// <param name="shownX">Where the copy is now.</param>
        /// <param name="hostX">Where the host's body would be shown.</param>
        /// <param name="now">In the game's time: slow motion makes the wind-up longer, too.</param>
        /// <returns>True: the copy stands at the place of the word.</returns>
        internal bool Stays(LetOff word, float ago, float shownX, float shownY, float hostX, float hostY, float now, float drawnBefore = EnemyTrack.SendInterval)
        {
            Holds = false;
            if (ago < 0f) return ago > -System.Math.Max(drawnBefore, EnemyTrack.SendInterval) && Within(word, shownX, shownY);
            if (!_began || word.State != _state || word.Part != _part)
            {
                _began = true;
                _state = word.State;
                _part = word.Part;
                _since = now;
            }
            if (now - _since >= LongestSec) return false;
            Holds = word.Part != LetOff.Begins && !Within(word, hostX, hostY);
            return true;
        }

        private static bool Within(LetOff word, float x, float y) => (x - word.X) * (x - word.X) + (y - word.Y) * (y - word.Y) <= Near * Near;
    }

    /// <summary>
    /// Host: where a blow last ended the way of a body. A second blow before the next message can be the only one that a guest hears of, and it has no place of its own
    /// (StrikeHold.FliesOn): it says that of the first. Later than that, every guest has had the first. Uses no Unity type.
    /// </summary>
    internal struct StopWord
    {
        private LetOff _word;
        private float _toldAt;
        private bool _any;

        internal void Told(LetOff word, float now)
        {
            _word = word;
            _toldAt = now;
            _any = true;
        }

        internal bool Again(byte state, float now, out LetOff word)
        {
            word = _word;
            word.State = state;
            return _any && now - _toldAt < EnemyTrack.SendInterval;
        }
    }

    /// <summary>Host: where the last two messages told a body. Uses no Unity type.</summary>
    internal struct SentPlaces
    {
        // As far as 15 units a second go between two messages: what is slower is shown that close at any time.
        internal const float Far = 0.75f;

        // A wizard's minion that dies bursts, and the burst shows where that was: one carried against a wall was 0.32 units from its last message but one,
        // nothing was told of it, and it burst that far beside (helpers-1 2027-01-02_00-49-44). Where it stands or only walks slowly there is nothing to tell.
        internal const float FarForABurst = 0.2f;

        private float _x, _y, _beforeX, _beforeY;
        private bool _any;

        internal void Told(float x, float y)
        {
            _beforeX = _any ? _x : x;
            _beforeY = _any ? _y : y;
            _x = x;
            _y = y;
            _any = true;
        }

        /// <summary>It is further than that from where a guest can draw it now: that is up to two messages behind.</summary>
        internal bool IsOnTheWay(float x, float y, float far = Far) => _any && (x - _beforeX) * (x - _beforeX) + (y - _beforeY) * (y - _beforeY) > far * far;
    }

    /// <summary>Host: when an enemy lets a part of its attack off, and where it stood. Asked once a frame, after the game's own part of it. Uses no Unity type.</summary>
    internal struct LetOffWatch
    {
        internal const int Dropped = -2; // OwnKicks: the part that was to come never does

        private int _next;  // the part that was to come a frame ago, and one more. 0: none
        private byte _state;
        private float _x, _y;

        /// <param name="next">Which part it lets off next from where it stands, below 0: none.</param>
        /// <returns>True: it has let one off in this frame. The place is that of the frame before: what let off did so before the body was moved.</returns>
        internal bool Look(int next, byte state, float x, float y, out LetOff word)
        {
            // Where a dash begins is said as it does (EnemyStateSync.OnStateChange).
            bool off = _next > 0 && (state != _state || next != Dropped && next + 1 != _next);
            word = off ? new LetOff { State = _state, Part = (byte)(_next - 1), X = _x, Y = _y } : default(LetOff);
            _next = next < 0 ? 0 : next + 1;
            _state = state;
            _x = x;
            _y = y;
            return off;
        }
    }
}
