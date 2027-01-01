using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: the input with which a wizard fired its last shot. PlayerState goes out up to a sixtieth of a second later,
    /// and by then the player may aim elsewhere.
    /// </summary>
    internal sealed class LastShot
    {
        private readonly byte[] _counts = SkillCharges.NewCounts();

        internal ushort Input { get; private set; }

        /// <summary>After each frame of the wizard: its charges, and the input that it aimed with in that frame.</summary>
        internal void Note(byte[] counts, ushort input)
        {
            for (int skill = 0; skill < SkillCharges.Slots; skill++)
            {
                if (counts[skill] < _counts[skill]) Input = input;
                _counts[skill] = counts[skill];
            }
        }
    }

    /// <summary>
    /// Which way the shots of another player's volley went on that player's own screen. From the second shot on the game
    /// takes the aim of the moment, and the wizard here fires a frame or more later: a player who turned in between saw the
    /// shot go one way and hit another. Not thread safe: NetManager calls Hear under its input lock, and a shot that is
    /// read while it is written is one frame old.
    /// </summary>
    internal sealed class ToldShots
    {
        internal const int FreshMs = 500; // the same number of an older volley is over for longer
        private const int Remembered = 8; // shots; a volley fires every 0.1 s

        private struct Shot
        {
            public byte Number;
            public Vector2 Way;
            public int At;
        }
        private readonly Shot[] _shots = new Shot[Remembered];
        private byte _last;
        private int _lastAt;
        private bool _between; // a cast was named since that word

        /// <summary>The newest word: the number of the last shot, 0 = a volley has begun or none was told.</summary>
        internal byte Newest => _last;

        /// <summary>Every input names the last shot, so most of them say nothing new.</summary>
        internal void Hear(byte number, Vector2 way, int nowMs)
        {
            if (number == _last && !(_between && (number == 1 || IsStep(number)))) return;
            _between = false;
            _last = number;
            _lastAt = nowMs;
            if (number > 0) _shots[number % Remembered] = new Shot { Number = number, Way = way, At = nowMs };
        }

        /// <summary>The steps of a signature that takes the aim anew at each (StepWays) are told as shots with a number from here on. No volley has as many.</summary>
        internal const int Steps = 0x30;
        internal const int MostSteps = 15;

        internal static bool IsStep(byte word) => word > Steps && word <= Steps + MostSteps;

        internal static byte WordOfStep(int step) => (byte)(Steps + System.Math.Max((byte)1, WireFit.Byte("step of a signature", step, MostSteps)));

        /// <summary>
        /// The way of this step. If its own word was lost, that of the one that came after it: steps are 0.03 to 0.2 s apart, and that is nearer than where
        /// the player aims by now. False: no word of it yet.
        /// </summary>
        internal bool OfStep(int step, int nowMs, out Vector2 way)
        {
            byte word = WordOfStep(step);
            return Of(word, nowMs, out way) || _last > word && _last <= Steps + MostSteps && Of(_last, nowMs, out way);
        }

        /// <summary>How long ago the word came that OfStep takes for this step, -1: there is none.</summary>
        internal int AgeOfStep(int step, int nowMs)
        {
            if (!OfStep(step, nowMs, out _)) return -1;
            byte word = WordOfStep(step);
            var shot = _shots[(Of(word, nowMs, out _) ? word : _last) % Remembered];
            return System.Math.Max(0, unchecked(nowMs - shot.At));
        }

        /// <summary>Instead of a shot the word names a cast (SwingCount). A volley that comes from a held button is named so until its first shot,
        /// without the 0 of others: its first shot is news even if the volley before had only one.</summary>
        internal void HearCast() => _between = true;

        /// <summary>
        /// The word of this shot is not here: its player's screen has not fired it yet, or the news is on the way. A copy that fires
        /// now aims where the player aims by now, or did before the shot. So it is so from the second shot on while the newest word
        /// is of an earlier shot of this volley, also one that is further back (that of the shot before may be lost), and at the
        /// second shot while no word of the volley is here at all.
        /// </summary>
        internal bool Awaits(int number, int nowMs)
        {
            if (number <= 1) return false; // the first shot takes the aim of the press
            if (_last == 0) return number == 2;
            if (_between && number == 2) return !Of(2, nowMs, out _);
            return _last < number && unchecked(nowMs - _lastAt) < FreshMs;
        }

        /// <summary>
        /// The word of this shot, if it is here. The newest one does not age: every input still names it until the next volley begins. A copy
        /// can be far behind, in slow motion the host's was 0.67 s, and then its second arc flew where its player aimed by then.
        /// </summary>
        /// <param name="number">The shot that the wizard here fires next, 0 = none.</param>
        internal bool Of(int number, int nowMs, out Vector2 way)
        {
            var shot = _shots[number % Remembered];
            way = shot.Way;
            // A signature has the same steps each time, so the last one of the cast before must not count for this one.
            return number > 0 && shot.Number == number && (number == _last && number <= Steps || unchecked(nowMs - shot.At) < FreshMs);
        }
    }

    /// <summary>
    /// Guest: where another player's wizard aimed at each shot of a volley. From the second shot on the game
    /// takes the aim of the moment. The copy here fires later than the host's wizard, and after a stun later
    /// than the aim arrives, so it would shoot where the player aims by then. The host's count of charges goes
    /// down with each shot, and the same news names the input of the last one (LastShot).
    /// </summary>
    internal sealed class ShotAims
    {
        internal const float FreshSec = 0.5f; // a copy is not further behind (CopiedCast.LateSec and a slow frame)
        private const int Remembered = 64;    // inputs, about a second
        private const int Most = 16;          // charges

        private readonly ushort[] _seqs = new ushort[Remembered];
        private readonly Vector2[] _aims = new Vector2[Remembered];
        private int _inputs; // how many have arrived

        private readonly byte[] _host = SkillCharges.NewCounts();
        // By how many charges there were before the shot. The last place is that of all charges.
        private readonly ushort[,] _shotSeq = new ushort[SkillCharges.Slots, Most + 1];
        private readonly float[,] _shotAt = new float[SkillCharges.Slots, Most + 1]; // 0 = no shot known

        // Inputs arrive on the network thread.
        internal void Arrived(ushort seq, Vector2 aim)
        {
            lock (_seqs)
            {
                _seqs[_inputs % Remembered] = seq;
                _aims[_inputs % Remembered] = aim;
                _inputs++;
            }
        }

        /// <summary>News of the host's wizard: its charges, and the input of its last shot.</summary>
        internal void Hear(byte[] counts, ushort input, float now)
        {
            for (int skill = 0; skill < SkillCharges.Slots; skill++)
            {
                byte before = _host[skill], after = counts[skill];
                _host[skill] = after;
                if (before == after) continue;
                bool shot = after < before;
                // How many "all" is does not matter: places above it are never asked for.
                int low = shot ? after : before, high = shot ? before : after;
                for (int count = low + 1; count <= high && count < Most; count++) Set(skill, count, shot, input, now);
                if (high == SkillCharges.Full) Set(skill, Most, shot, input, now);
            }
        }

        private void Set(int skill, int place, bool shot, ushort input, float now)
        {
            _shotSeq[skill, place] = input;
            _shotAt[skill, place] = shot ? now : 0f;
        }

        /// <summary>
        /// The aim of the host's wizard at the shot it fired with this many charges left. False if the news of it
        /// is not here yet.
        /// </summary>
        internal bool Of(int skill, byte count, float now, out Vector2 aim)
        {
            aim = new Vector2();
            int place = count == SkillCharges.Full ? Most : count;
            if (place > Most || (place == Most && count != SkillCharges.Full)) return false;
            float at = _shotAt[skill, place];
            if (at == 0f || now - at > FreshSec) return false;
            lock (_seqs)
            {
                // The input itself may be lost; then the one before it is the nearest.
                for (int i = _inputs - 1; i >= 0 && i >= _inputs - Remembered; i--)
                {
                    int older = (short)(_shotSeq[skill, place] - _seqs[i % Remembered]);
                    if (older < 0 || older >= Remembered) continue;
                    aim = _aims[i % Remembered];
                    return true;
                }
            }
            return false;
        }
    }
}
