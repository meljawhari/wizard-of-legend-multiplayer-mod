using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.Network
{
    internal enum FlightFix
    {
        None,
        Turn,  // it has not turned here yet: it does so there
        Shift, // it turned elsewhere: it is moved by as much as the places differ
        Steer, // it turned there, but flies on another way
        Touch, // it did not touch that one, or another one: it does so there
        Bounce // it did not bounce off that wall or crate, or off another one: it does so there
    }

    /// <summary>
    /// What one flying thing has done on this screen, and what the host's word about it changes. Uses no Unity type.
    /// </summary>
    internal sealed class FlightLog
    {
        internal const float AgainSec = 0.1f;
        internal const float Near = 1f;             // two screens that end a flight a frame apart are this close
        internal const float NearBeats = 0.25f;     // for one that strikes in time as it flies back: further out it does so once more
        internal float NearTurn = Near;
        private const double SameWay = 0.966;       // cosine of 15 degrees: a target stands a little beside its place
        private const double NearlySame = 0.9986;   // of 3 degrees: a way goes over the line in steps of 1.4
        internal const float Beside = 0.3f;         // so far beside the host's line a shot that walls throw back may fly on

        /// <summary>
        /// The water shot. An enemy without another one near by throws it back as a wall does, so a wizard that casts 0.1 units aside sends it 12 to 14 degrees another way. After
        /// 11 units it was three units off, hit other things than the host's and was over early (moments-1 2026-12-28_13-24-09, volley.begin+20.release.host).
        /// </summary>
        internal bool Reflects;

        /// <summary>
        /// Its last own touch sent it off by a roll, not towards somebody: a dart of Shock Volley that found nobody to go on to. Such a way has nothing to do with where a target stands on this screen, so the
        /// host's counts exactly. A dart 10 degrees beside it burst two units from the host's (spells-versus-lightning-guest 2027-01-01_10-43-49, 187.7 s).
        /// </summary>
        internal bool Rolled;

        private struct Touch
        {
            public int Whom;
            public byte Way;
            public float Until; // without the host's word by then it did not count; 0: it does
            public float Late;  // from then on that word is late, see HasToWait
        }

        private struct Bounce
        {
            public float X, Y;
            public byte Way;
        }

        private readonly SortedDictionary<int, Touch> _touches = new SortedDictionary<int, Touch>();
        private readonly List<Bounce> _bounces = new List<Bounce>(); // the first is number 1
        private int _bouncesTold;
        private bool _turned;
        private float _x, _y, _turnUntil;
        private byte _way;
        private int? _byWord; // whom it touched last, if that was by the host's word and not by itself
        private float _due; // when to look at the times again, 0: nothing waits for the host's word
        /// <summary>After a word about a bounce with Steer: where the own one was as it bounced. What it has flown since counts from there.</summary>
        internal float BouncedX { get; private set; }
        internal float BouncedY { get; private set; }
        private bool _lost; // the last own touch was refused, and no word has come since
        private int _ahead; // own touches since the last word that came to nothing
        private readonly Dictionary<int, float> _struck = new Dictionary<int, float>(); // whom it touched, and when
        private int? _touching; // the own touch that is just being made, until its spark is out

        /// <summary>The end of the flight out. With an <paramref name="until"/> the host must say so too.</summary>
        internal void Turned(float x, float y, byte way, float until = 0f)
        {
            _turned = true;
            _x = x;
            _y = y;
            _way = way;
            _turnUntil = until;
            WaitUntil(until);
        }

        /// <summary>
        /// By the host's word it has just touched this one, and its own body does so right after, since it was put there. The game would count that as
        /// the next touch: a spear drew its spark from the knight to that same knight (spells-lightning 2026-12-27 22-42-31, 237.1 s).
        /// If the host's touches the same one again, its word says so.
        /// </summary>
        internal bool IsDone(int whom) => _byWord == whom;

        /// <param name="late">When the host's word about it should have been here.</param>
        internal void Touched(int nth, int whom, byte way, float until, float late = float.MaxValue)
        {
            _byWord = null;
            _touching = whom;
            _touches[nth] = new Touch { Whom = whom, Way = way, Until = until, Late = late };
            WaitUntil(until);
        }

        /// <summary>It has touched this one now, by itself or by the host's word.</summary>
        internal void Struck(int whom, float now) => _struck[whom] = now;

        /// <summary>
        /// The game calls a touch and the spark of that same touch one after the other. The spark belongs to it, though this one has been touched by now.
        /// True once for each touch.
        /// </summary>
        internal bool SparksFor(int whom)
        {
            if (_touching != whom) return false;
            _touching = null;
            return true;
        }

        /// <summary>
        /// It touched this one less than 0.1 s ago. The game does not let Volt Splinter and the darts of Shock Volley do that, but counts from the blow, and a
        /// touch by the host's word is none. The water shot may, between two that stand close together; then the host's word says so.
        /// </summary>
        internal bool IsTooSoon(int whom, float now) => _struck.TryGetValue(whom, out float at) && now - at < AgainSec;

        /// <summary>The word about an own touch is late or never came: most likely the host's flies elsewhere. It touches nobody by itself until the next word.</summary>
        internal bool HasToWait(float now)
        {
            return _lost || FirstLate(now) > 0;
        }

        /// <summary>The last own touch was refused, and nothing has been heard of the host's since.</summary>
        internal bool Lost => _lost;

        /// <summary>The first own touch about which the host's word is late. 0: none. Asked in every frame.</summary>
        internal int FirstLate(float now)
        {
            if (_due == 0f) return 0; // nothing waits
            foreach (var touch in _touches) if (touch.Value.Until > 0f && now > touch.Value.Late) return touch.Key;
            return 0;
        }

        private void WaitUntil(float until)
        {
            if (until > 0f && (_due == 0f || until < _due)) _due = until;
        }

        /// <summary>It bounced off a wall or a thing that stands in the way.</summary>
        internal void Bounced(float x, float y, byte way) => _bounces.Add(new Bounce { X = x, Y = y, Way = way });

        /// <summary>The host's word. The log goes by it from then on.</summary>
        /// <param name="dx">For Shift: by how much.</param>
        internal FlightFix Told(Rebound turn, out float dx, out float dy)
        {
            dx = dy = 0f;
            if (turn.Nth == 0) return ToldTurn(turn, out dx, out dy);
            _lost = false;
            var fix = turn.IsBounce ? ToldBounce(turn) : ToldTouch(turn);
            _ahead = 0;
            return fix;
        }

        /// <summary>The host's word came when this one was over: it can be a little faster than the host's. What it had done by itself counts if the word is the same.</summary>
        internal void ToldAfterwards(Rebound turn)
        {
            if (turn.Nth == 0 || turn.IsBounce) return;
#if DEBUG
            if (turn.Nth == _touches.Count + 1) After.Add(turn.Whom);
            if (Most > 0 && Contacts >= Most && turn.Nth >= Most) AfterItsLast.Add(turn.Whom);
#endif
            if (!_touches.TryGetValue(turn.Nth, out var own) || own.Whom != turn.Whom) return;
            own.Until = 0f;
            _touches[turn.Nth] = own;
        }

        private FlightFix ToldTurn(Rebound turn, out float dx, out float dy)
        {
            bool turned = _turned, sameWay = IsSameWay(_way, turn.Way);
            dx = turn.X - _x;
            dy = turn.Y - _y;
            _turnUntil = 0f;
            if (turned && dx * dx + dy * dy < NearTurn * NearTurn)
            {
                if (sameWay) return FlightFix.None;
                _way = turn.Way;
                return FlightFix.Steer;
            }
            Turned(turn.X, turn.Y, turn.Way);
            return turned ? FlightFix.Shift : FlightFix.Turn;
        }

        private FlightFix ToldTouch(Rebound turn)
        {
            bool here = _touches.TryGetValue(turn.Nth, out var own) && own.Whom == turn.Whom;
            bool wentOn = _touches.Keys.Any(nth => nth > turn.Nth);
            if (!here) TakeBack(_touches.Count(t => t.Key >= turn.Nth && t.Value.Until > 0f));
            // The host's word about a later touch covers those before it.
            foreach (int nth in _touches.Keys.Where(nth => nth < turn.Nth || (!here && nth > turn.Nth)).ToList())
            {
                if (nth > turn.Nth) { _touches.Remove(nth); continue; }
                var before = _touches[nth];
                before.Until = 0f;
                _touches[nth] = before;
            }
            int? byWord = here ? _byWord : turn.Whom;
            Touched(turn.Nth, turn.Whom, turn.Way, 0f);
            _byWord = byWord;
            _touching = null;
            if (!here)
            {
                ForgetBounces(_bouncesTold); // those came after a flight that the host's did not take
                return FlightFix.Touch;
            }
            if (wentOn) return FlightFix.None;
            if (!IsSameWay(own.Way, turn.Way)) return FlightFix.Steer;
            // One that has bounced since goes by the host's word about that bounce.
            return IsALittleOff(own.Way, turn.Way) && _bounces.Count <= _bouncesTold ? FlightFix.Steer : FlightFix.None;
        }

        private FlightFix ToldBounce(Rebound turn)
        {
            int at = turn.Nth - 1;
            _bouncesTold = turn.Nth;
            var word = new Bounce { X = turn.X, Y = turn.Y, Way = turn.Way };
            if (at < _bounces.Count)
            {
                var own = _bounces[at];
                float dx = turn.X - own.X, dy = turn.Y - own.Y;
                if (dx * dx + dy * dy < Near * Near)
                {
                    _bounces[at] = word;
                    if (at + 1 < _bounces.Count) return FlightFix.None;
                    BouncedX = own.X;
                    BouncedY = own.Y;
                    // A little off is no reason to take back whom it has struck since.
                    if (IsSameWay(own.Way, turn.Way)) return (IsALittleOff(own.Way, turn.Way) || IsBeside(dx, dy, turn.Way)) && !Waits ? FlightFix.Steer : FlightFix.None;
                    ForgetUntoldTouches();
                    return FlightFix.Steer;
                }
            }
            ForgetBounces(at);
            while (_bounces.Count <= at) _bounces.Add(word);
            ForgetUntoldTouches();
            return FlightFix.Bounce;
        }

        // It goes back to the host's path: whom it touched beside that path does not count.
        private void ForgetUntoldTouches()
        {
            var untold = _touches.Where(t => t.Value.Until > 0f).Select(t => t.Key).ToList();
            TakeBack(untold.Count);
            foreach (int nth in untold) _touches.Remove(nth);
        }

        private void TakeBack(int touches)
        {
            _ahead += touches;
            MostAhead = Math.Max(MostAhead, _ahead);
        }

        private void ForgetBounces(int from)
        {
            if (_bounces.Count > from) _bounces.RemoveRange(from, _bounces.Count - from);
        }

        /// <summary>The host's never did what this one did. True once. Asked in every frame, also for flights that are long over.
        /// Then FirstRefused is the first touch that did not count, 0: it was the turn.</summary>
        internal bool IsRefused(float now) => _due > 0f && now > _due && Refuse(now);

        // Apart: a method with lambdas makes garbage as soon as it is entered.
        private bool Refuse(float now)
        {
            _due = 0f;
            bool turn = _turnUntil > 0f && now > _turnUntil;
            int first = _touches.Where(t => t.Value.Until > 0f && now > t.Value.Until).Select(t => t.Key).FirstOrDefault();
            // What came after it was on a way that the host's did not take.
            var touches = _touches.Keys.Where(nth => first > 0 && nth >= first).ToList();
            foreach (int nth in touches) _touches.Remove(nth);
            TakeBack(touches.Count);
            _lost |= touches.Count > 0;
            FirstRefused = turn ? 0 : first;
            if (turn) _turned = false;
            if (turn) _turnUntil = 0f;
            WaitUntil(_turnUntil);
            foreach (var touch in _touches.Values) WaitUntil(touch.Until);
            return turn || touches.Count > 0;
        }

        /// <summary>Where the wall is, for something that came one way and went another (both of length 1). When they say nothing: behind it.</summary>
        internal static void TowardsWall(float cameX, float cameY, float wentX, float wentY, out float x, out float y)
        {
            x = cameX - wentX;
            y = cameY - wentY;
            float length = (float)Math.Sqrt(x * x + y * y);
            if (length < 0.1f)
            {
                x = -wentX;
                y = -wentY;
                return;
            }
            x /= length;
            y /= length;
        }

        /// <summary>How far something has flown on its way since then, were it not for a touch that did not count: until now, or until its time was up.</summary>
        internal static float FlownSince(float speed, float since, float until, float now) => speed * Math.Max(0f, Math.Min(now, until) - since);

#if DEBUG
        /// <summary>For tests: where it was as it ended. The first one counts.</summary>
        internal void EndedAt(float x, float y, int contacts = 0, int most = 0)
        {
            if (End != null) return;
            End = new[] { x, y };
            Contacts = contacts;
            Most = most;
        }
        /// <summary>For tests: with whom and with what it had met as it ended, and how many of those it may have.</summary>
        internal int Contacts, Most;
        /// <summary>For tests: whom the host's touched with its last contact or one more, when this one was over because it had had all of its own.</summary>
        internal readonly List<int> AfterItsLast = new List<int>();
        internal float[]? End { get; private set; }
        /// <summary>For tests: how fast it flew before its first touch, how fast after the first that was refused (0: none was), and whether walls stop it then.</summary>
        internal float SpeedBefore, SpeedBack;
        internal bool WallsBack = true;
        internal void IsBack(float speed, bool walls)
        {
            if (SpeedBack != 0f) return;
            SpeedBack = speed;
            WallsBack = walls;
        }
        /// <summary>For tests: whom the host's touched when this one was over.</summary>
        internal readonly List<int> After = new List<int>();
        /// <summary>For tests: the furthest that it was from an own touch while the host's word about that one was still to come.</summary>
        internal float Strayed;
#endif

        /// <summary>
        /// The same way, but beside the host's: from a wall it flies on like that, and past the next corner or into it. 0.88 units further along the wall a guest's met a block that the host's flew past, and was over
        /// with that, 10 units from where the host's ended (spells-versus-water-host 2027-01-02_09-35-23, 198.7 s). How far along the line the two places are apart says nothing: each is that of a frame's end.
        /// </summary>
        private bool IsBeside(float dx, float dy, byte way)
        {
            if (!(Reflects || Rolled) || way == 0) return false;
            Heading.Read(way, out float x, out float y);
            return Math.Abs(dx * y - dy * x) > Beside;
        }

        private bool IsALittleOff(byte a, byte b) => (Reflects || Rolled) && !IsSameWay(a, b, NearlySame);

        private static bool IsSameWay(byte a, byte b, double limit = SameWay)
        {
            if (a == 0 || b == 0) return a == b;
            Heading.Read(a, out float ax, out float ay);
            Heading.Read(b, out float bx, out float by);
            return ax * bx + ay * by >= limit;
        }

        /// <summary>Where it turned (null: it has not) and whom it touched, for tests.</summary>
        internal float[]? Turn => _turned ? new[] { _x, _y } : null;
        internal int FirstRefused;
        internal int Touches, Repeats; // done here, and own ones that did not count
        internal int Sparks;           // the spear's, one for each touch
        internal int MostAhead;        // the most touches between two words of the host that it did not have
        internal int Walls;            // walls shown, met by itself or by the host's word; not the water shot's
#if DEBUG
        internal int EndedAgain;       // times its end showed once more after it was taken away
        internal int FlewOn;           // times the host's word woke the own one after its time was up
#endif
        internal int WentBack;         // times it flew on as before a touch that was refused
        internal int Homeward;         // times the host's word changed whether a splinter goes on to somebody or back to its wizard
        internal int Afterwards;       // the host's touches shown when this one was over
        internal int TooSoon;          // own ones within 0.1 s of the last at the same one
        /// <summary>The host's word came while this one rests at the end of its flight (ReboundSync): does it fly on? Not for another way out of the last touch.</summary>
        internal static bool Wakes(FlightFix fix, bool isBounce) => fix != FlightFix.None && (fix != FlightFix.Steer || isBounce);

        internal bool Waits => _touches.Values.Any(t => t.Until > 0f);
        internal int[] Whom => _touches.Values.Select(t => t.Whom).ToArray();
        internal float[][] Bounces => _bounces.Select(b => new[] { b.X, b.Y }).ToArray();
    }
}
