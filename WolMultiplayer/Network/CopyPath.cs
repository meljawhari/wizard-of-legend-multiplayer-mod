using System;
using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the way that the copy of another player's wizard went here, input by input. The copy walks by the same inputs as the host's, so
    /// it is right if it came past the host's place around the input which that place belongs to. Where it is now says nothing: it has walked on.
    /// Only what is really off is taken back, bit by bit.
    /// No Unity types but Vector2: the unit tests link this file.
    /// </summary>
    internal sealed class CopyPath
    {
        // News and inputs take the same way, but not equally long, and the frames of the two games do not fall together. So much
        // earlier or later on its way is no mistake.
        internal const float SlackSec = 0.05f;
        internal const float FarOff = 6f;          // the host put it somewhere else
        private const float Off = 1.5f, OffSec = 0.25f; // that far for so long: something holds it here (a corner)
        private const float HeldSec = 0.1f;        // farther than Near for so long (while the host's stands: than StuckOff), and a wall stops what would bring it back
        private const float StuckSec = 0.5f, Closer = 0.15f; // off by more than this for so long, and no closer: whatever holds it, it does not come back by itself
        private const float StuckOff = 0.5f;
        // Farther than Near, and what brings it back does not bring it closer: that shows after HeldSec, for by then an error would be a third of what it was. A wizard ran
        // against a gap between a knight and a corner, a hand too narrow. The copy slipped through and ran 1.7 units away for 0.6 s (moments-random 2026-12-29_14-07-22
        // and 14-07-29, 228 s).
        // The host's need not stand still for that: it creeps past the corner that holds it, 0.3 to 0.7 units a second, and by its last two places it stood in one picture and not in the
        // next. Two copies had come round that corner and ran 1.7 units beside it for 0.35 s (soak-versus-4p 2026-12-30_08-25-10, 834.8 s).
        private const float Creeps = 2f, PaceSec = 0.1f; // units a second, a quarter of a run, and over which time that is taken
        private const float WallShare = 0.33f;     // of a step, or it only slides along a wall
        private const float UnknownSec = 0.25f;    // so long nothing to compare with
        internal const float ComesSec = 0.25f;     // so long a cast that is still to come here explains where the host's is
        // Of one picture no more than this counts for it. The standstill that made the cast late, 255 ms, used it all up, and with the next news the copy was led for one step of the
        // physics: 0.94 units, and it dashed from there (no-aim 2026-12-30_13-36-31, 19.4 s). As PressQueue.MostOfAFrameMs.
        private const float ComesPictureSec = 0.05f;
        private const float Near = 1f;             // walked off without being seen; what is farther goes faster
        private const float QuickSec = 0.1f;
        private const float StopSec = 0.1f;        // after a stop, before the host's place is taken for where it rests
        internal const float Resting = 0.3f;       // off by more while it only stands: it is moved, and follows
        internal const float FollowSec = 0.03f;    // two news
        private const float Arrived = 0.01f;
        private const float LongFrameSec = 0.05f;  // the picture stood still for so long that a jump in the next one is none to the eye
        private const float StillLongSec = 0.035f; // and the next ones, until the game is quicker than about 30 pictures a second again
        private const float EaseSec = 0.2f;        // both stand, and not on the same place
        internal const float AfterBlowSec = 0.25f; // so long after a stun it goes on after the host's as in the stun
        private const float SpeedSec = 0.02f;      // over this time its speed is taken
        private const float LeastSec = 0.004f;     // between two places of one input

        /// <summary>
        /// In this state, or in an arcana, a wizard moves by its input alone. The slide at the end of a dash was missing at first: in it the copy was
        /// still put on every news, 9 steps back in half a minute (smooth-versus 2026-12-28_00-21-12).
        /// </summary>
        internal static bool GoesByItself(string state) => state == "Idle" || state == "Run" || state == "PlayerSlide";

        internal enum Answer { Fine, Place }

        private struct Step { public ushort Seq; public float At; public Vector2 Place, Seen; } // Place: without the corrections made up to then, Seen: with them

        private const int Size = 256; // a second and more
        private readonly Step[] _steps = new Step[Size];
        private int _first, _count;
        private Vector2 _corrected;
        private float _stoodAt = -1f, _comesAt = -1f, _comesFor, _offSince = -1f, _heldSince = -1f, _unknownSince = -1f; // negative: it does not
        private bool _rests, _hostStands, _held; // held: a wall stopped the last step
        private bool _isTaken; // it only stands, and the host's is moved: it follows until both rest on one place
        private Vector2 _off, _lastStep;
        private float _stuckSince = -1f, _stuckFar; // _stuckFar: how far off it was then
        private float _hostSeen = -1f, _hostPace = MostPace; // when its last place was heard, and how fast it goes
        private Vector2 _hostWas;
        private const float MostPace = 8f; // a run: of one just heard of nobody knows it
        private float _awaySince = -1f, _awayFar;   // the same beyond Near; _awayFar: the farthest since then

        /// <summary>A wall stopped the last step that took it back.</summary>
        internal bool IsHeld => _held;

        /// <summary>What is still to be taken back.</summary>
        internal Vector2 Left => _off;

        /// <summary>It is being brought back to the host's way, by more than it can be off without a cause.</summary>
        internal bool IsLed => Length(_off) > Resting;

        /// <summary>Of all corrections so far: a step of the copy that is none of these is its own, or somebody pushed it.</summary>
        internal Vector2 AllCorrections => _corrected;

        internal void Clear()
        {
            _first = _count = 0;
            _off = new Vector2(0f, 0f);
            _stoodAt = _comesAt = _offSince = _heldSince = _unknownSince = _stuckSince = _awaySince = _hostSeen = -1f;
            _comesFor = 0f;
            _hostPace = MostPace;
            _hostWas = new Vector2(0f, 0f);
            _rests = _held = _isTaken = false;
        }

        /// <summary>Every frame, before the news.</summary>
        /// <param name="seq">The input that it walks by now.</param>
        /// <param name="wasMoved">Until now it only went where the host's went: if it stands, it rests at once.</param>
        internal void Record(ushort seq, Vector2 place, float now, bool stands, bool wasMoved)
        {
            if (!stands) _stoodAt = -1f;
            else if (_stoodAt < 0f) _stoodAt = wasMoved ? now - 2f * StopSec : now;
            if (_count > 0 && At(_count - 1).Seq == seq && now - At(_count - 1).At < LeastSec) return;
            if (_count == Size)
            {
                _first = (_first + 1) % Size;
                _count--;
            }
            _steps[(_first + _count++) % Size] = new Step { Seq = seq, At = now, Place = place - _corrected, Seen = place };
        }

        /// <summary>The host's wizard was here when it had this input.</summary>
        /// <param name="hostStands">By its last two places.</param>
        /// <param name="dash">The way of the dash that the copy is in, 0 = in none.</param>
        /// <param name="castComes">The host's has begun a cast by this input, and the copy has not read that press yet.</param>
        internal Answer Hear(ushort applied, Vector2 host, bool hostStands, Vector2 here, float now, Vector2 dash = default(Vector2), bool castComes = false)
        {
            _hostStands = hostStands;
            TakePace(host, now);
            bool hardlyMoves = hostStands || _hostPace < Creeps;
            _off = new Vector2(0f, 0f);
            _rests = false;
            // After a long frame the press of a dash and the news of a host's wizard in the middle of it are taken in one picture, and the wizard reads the press in the next,
            // after its physics. That took the copy, which stood, to the host's place, and from there it went its whole dash: 2.8 units too far (relics-6 2026-12-29_19-52-24, 130.1 s).
            if (!castComes) _comesAt = -1f;
            else
            {
                _comesFor = _comesAt < 0f ? 0f : _comesFor + Math.Min(now - _comesAt, ComesPictureSec);
                _comesAt = now;
                if (_comesFor < ComesSec) return Answer.Fine;
            }
            if (!Find(applied, out float from, out float to))
            {
                if (_unknownSince < 0f) _unknownSince = now;
                return now - _unknownSince >= UnknownSec ? Answer.Place : Answer.Fine;
            }
            _unknownSince = -1f;
            _rests = _stoodAt >= 0f && from - _stoodAt >= StopSec;
            _off = host - (_rests ? here : Nearest(host, from - SlackSec, to + SlackSec, false));
            _off = WithoutLead(_off, dash);
            float far = Length(_off);
            if (far >= FarOff) return Answer.Place;
            // By where it was seen, too. What was taken back since then counts for its whole way, so one that walks away from the host's as fast as it is
            // pulled after it looked right: past the corner of a wall, which held the host's, it ran 1.7 units beside it for a second
            // (versus-match 2026-12-28_05-10-35, 166.7 s). An error that is really taken back is over long before OffSec.
            if (!_rests) far = Math.Max(far, Length(WithoutLead(host - Nearest(host, from - SlackSec, to + SlackSec, true), dash)));
            // Three wizards were put onto one spot between two rooms, and something solid there pushed the copy of one 0.78 units less far than the host's.
            // It was held there for two seconds, until it ran on and got caught at a wall (playthrough-loop 2026-12-28_07-03-33, 1222.3 to 1224.9 s).
            // Only while the host's stands.
            if (!hostStands || far < StuckOff) _stuckSince = -1f;
            else if (_stuckSince < 0f || far < _stuckFar - Closer)
            {
                _stuckSince = now;
                _stuckFar = far;
            }
            else if (now - _stuckSince >= StuckSec) return Answer.Place;
            if (!hardlyMoves || far < Near || _awaySince >= 0f && far < _awayFar - Closer) _awaySince = -1f; // what brings it back does so
            if (hardlyMoves && far >= Near)
            {
                if (_awaySince < 0f) { _awaySince = now; _awayFar = far; }
                else if (now - _awaySince >= HeldSec) return Answer.Place;
                _awayFar = Math.Max(_awayFar, far);
            }
            if (far < Off) _offSince = -1f;
            else if (_offSince < 0f) _offSince = now;
            else if (now - _offSince >= OffSec) return Answer.Place;
            // The wall behind a boss room's entrance closes on three wizards at one spot and pushes one of them out, 0.30 units on one screen and 1.08 on another. The copy stood 0.78 units off
            // behind that wall for up to 0.77 s and ran off from there (playthrough-air 2026-12-29_21-23-36, 650.5 s; playthrough-hard 21-17-38, 420.1 s): StuckSec is long,
            // and a silence of the line begins it anew.
            if (!_held || far < (hostStands ? StuckOff : Near)) _heldSince = -1f;
            else if (_heldSince < 0f) _heldSince = now;
            else if (now - _heldSince >= HeldSec) return Answer.Place;
            return Answer.Fine;
        }

        // Two news can come in one picture; the way of both counts with the next.
        private void TakePace(Vector2 host, float now)
        {
            float since = now - _hostSeen;
            if (_hostSeen >= 0f && since <= 0f) return;
            if (_hostSeen >= 0f) _hostPace += (Length(host - _hostWas) / since - _hostPace) * Math.Min(1f, since / PaceSec);
            _hostSeen = now;
            _hostWas = host;
        }

        /// <summary>
        /// A dash is as long on every screen. A copy that began it later, after a long frame, is behind in time only: pulled after the host's, it still went its
        /// whole dash from there and ended up to 1.7 units too far, over a pit too (relics-duel-5 2026-12-28_04-54-03, 176.9 s). So what the host's is ahead on
        /// the way of the dash is left out until the dash is over. Every dash that the game creates is over after 0.125 s, whatever is in its way
        /// (Movement.DashToTarget counts time, not distance), and none can be held.
        /// </summary>
        internal static Vector2 WithoutLead(Vector2 off, Vector2 dash)
        {
            float ahead = off.x * dash.x + off.y * dash.y, long2 = dash.x * dash.x + dash.y * dash.y;
            return ahead <= 0f || long2 <= 0f ? off : new Vector2(off.x - dash.x * ahead / long2, off.y - dash.y * ahead / long2);
        }

        /// <summary>
        /// The way of an arcana that throws its wizard forward for a set time as a dash does: 40 to 80 units a second (Blazing Blitz, Flame Wolf, Tornado Kick, Shield Charge,
        /// Piercing Shock, Earth Drill ...), so a picture later is a unit. A push with a blow counts too while it is that fast. None for the slow ones: a player steers those. A wall takes the speed, and with it this.
        /// </summary>
        internal static Vector2 WayOf(Vector2 velocity) => Length(velocity) >= Fast ? velocity : new Vector2(0f, 0f);
        internal const float Fast = 30f; // a run has 8

        /// <summary>
        /// A copy that is hit goes to the host's place within a few frames. After a long frame it is put there: it had gone on with its dash for as long as that
        /// frame, and was shown up to 2.7 units too far before it came back (relics-duel-7 2026-12-28_04-55-57, 152.3 s: a frame of 79 ms).
        /// At about 20 pictures a second it was put there in one and followed in the next, and that was twice as uneven as either.
        /// </summary>
        /// <param name="already">It was put there in the picture before, by the same blow.</param>
        internal static bool FollowsAtOnce(float frameSec, bool already) => frameSec > (already ? StillLongSec : LongFrameSec);

        /// <summary>One physics step: how far it goes towards the host's way.</summary>
        /// <param name="afterBlow">Its stun has just ended. In it the copy is half a unit behind a push, and a stun of 0.1 s is over before it is there. It walked that off as any small
        /// difference then: still half a unit beside the host's after a quarter of a second (versus-match 2026-12-29_06-06-54, 302.8 s).</param>
        internal Vector2 TakeBack(float sec, float speed, bool afterBlow = false)
        {
            float far = Length(_off);
            _held = false;
            if (far == 0f) return _off;
            // Something pushes the host's, and at a walk the copy is never as far off as Resting for long. It followed fast up to there and eased after that, by turns,
            // so a wizard that two knights pushed went on in jerks: 95 % uneven beside 41 % on the host (moments-random-refused 2026-12-28_15-34-31).
            if (!_rests || _hostStands && far <= Arrived) _isTaken = false; // by one double news alone the host's stands, too
            else if (far > Resting && !_hostStands) _isTaken = true;
            float share = _isTaken || afterBlow ? Of(sec, FollowSec)
                : !_rests && far > Near ? Of(sec, QuickSec)
                : Math.Max(PositionHistory.WalkedOffPerSec(speed) / far, _rests ? 1f / EaseSec : 0f) * sec;
            share = Math.Min(1f, share);
            var step = new Vector2(_off.x * share, _off.y * share);
            _off -= step;
            _corrected += step;
            _lastStep = step;
            return step;
        }

#if DEBUG
        /// <summary>For scenarios: how long the copy of a wizard that casts on the spot takes from so far off to so near, at most: the last quick step may end a little nearer than Near.</summary>
        internal static float SecToComeBack(float from, float to) =>
            (from > Near ? QuickSec * (float)Math.Log(from / Math.Max(to, Near)) : 0f) + Math.Max(0f, Math.Min(from, Near) - to) / PositionHistory.WalkedOffPerSec(0f);
#endif

        /// <summary>
        /// A wall stopped this part of the last step, so it is no correction. Counted all the same, the last tenth of a second of them hid how far
        /// off the copy was: one ran against a pillar for 0.6 s, four units beside the host's (versus-match 2026-12-28_01-06-41, 315.7 s).
        /// </summary>
        internal void WasStopped(Vector2 part)
        {
            _corrected -= part;
            _held = Length(part) >= WallShare * Length(_lastStep);
        }

        /// <summary>What a wall stops of a step. free: how far the body can go that way. normal: of the wall, towards the body.</summary>
        internal static Vector2 StoppedPart(Vector2 step, float free, Vector2 normal)
        {
            float into = -(step.x * normal.x + step.y * normal.y), far = Length(step);
            if (into <= 0f || far <= free) return new Vector2(0f, 0f);
            float share = into * (far - Math.Max(0f, free)) / far; // along the wall it slides on
            return new Vector2(-normal.x * share, -normal.y * share);
        }

        /// <summary>The nearest wall on that way. False: none.</summary>
        internal delegate bool Look(Vector2 from, Vector2 way, out float distance, out Vector2 normal);

        /// <summary>
        /// As much of a long step as the walls let it make: up to the first one, and along that up to the next. Without the second look a phantom knight slid along one wall and through the one beside it,
        /// and never came back to its target (shots-apart 2026-12-30_18-51-38, knights-wall-host: 17 strikes instead of 20).
        /// </summary>
        /// <param name="gap">How far from a wall it stays.</param>
        internal static Vector2 UpToWalls(Vector2 from, Vector2 step, float gap, Look look)
        {
            float far = Length(step);
            if (far <= 0f || !look(from, Times(step, (far + gap) / far), out float distance, out var normal)) return step;
            var part = StoppedPart(step, distance - gap, normal);
            if (part.x == 0f && part.y == 0f) return step;
            var first = Times(step, Math.Max(0f, distance - gap) / far);
            var along = new Vector2(step.x - part.x - first.x, step.y - part.y - first.y);
            float rest = Length(along);
            if (rest < 0.0001f) return first;
            if (look(new Vector2(from.x + first.x, from.y + first.y), Times(along, (rest + gap) / rest), out distance, out _))
                along = Times(along, Math.Min(1f, Math.Max(0f, distance - gap) / rest));
            return new Vector2(first.x + along.x, first.y + along.y);
        }

        private static Vector2 Times(Vector2 way, float by) => new Vector2(way.x * by, way.y * by);

        /// <summary>One physics step of a copy that goes where the host's goes: held, thrown, stunned.</summary>
        internal static Vector2 Follow(Vector2 here, Vector2 host, float sec)
        {
            float share = Of(sec, FollowSec);
            return new Vector2((host.x - here.x) * share, (host.y - here.y) * share);
        }

        // From when to when it walked by that input. An input can have been passed over; then it is the next one's beginning.
        private bool Find(ushort applied, out float from, out float to)
        {
            from = to = 0f;
            if (_count == 0) return false;
            int i = _count - 1;
            while (i >= 0 && Newer(At(i).Seq, applied) > 0) i--;
            to = i + 1 < _count ? At(i + 1).At : At(_count - 1).At;
            if (i < 0) return false; // from before the first
            if (At(i).Seq != applied)
            {
                from = to;
                return i + 1 < _count || Newer(applied, At(i).Seq) < Size;
            }
            while (i > 0 && At(i - 1).Seq == applied) i--;
            from = At(i).At;
            return true;
        }

        // Of what is left, in a step, if it is to fade within about that time.
        private static float Of(float sec, float within) => 1f - (float)Math.Exp(-sec / within);

        // In the time asked for that is still to come, it goes on as it goes now: the host's can be a moment ahead in a dash.
        private Vector2 GoesOnTo(float to, bool seen)
        {
            var last = At(_count - 1);
            int i = _count - 1;
            while (i > 0 && last.At - At(i).At < SpeedSec) i--;
            float took = last.At - At(i).At, more = took > 0f && to > last.At && _stoodAt < 0f ? (to - last.At) / took : 0f;
            var way = last.Place - At(i).Place;
            return PlaceOf(last, seen) + new Vector2(way.x * more, way.y * more);
        }

        // seen: of the places where it was shown. Else of its own way, moved by all that was taken back since.
        private Vector2 Nearest(Vector2 host, float from, float to, bool seen)
        {
            int i = _count - 1;
            while (i > 0 && At(i).At > to) i--;
            var best = PlaceOf(At(i), seen);
            float least = Length(host - best);
            var b = i == _count - 1 ? GoesOnTo(to, seen) : best;
            for (; ; i--)
            {
                var a = PlaceOf(At(i), seen);
                var way = a - b;
                var off = host - b;
                float long2 = way.x * way.x + way.y * way.y;
                float share = long2 > 0f ? Math.Max(0f, Math.Min(1f, (off.x * way.x + off.y * way.y) / long2)) : 0f;
                var on = new Vector2(b.x + way.x * share, b.y + way.y * share);
                float far = Length(host - on);
                if (far < least)
                {
                    least = far;
                    best = on;
                }
                if (i == 0 || At(i).At <= from) return best;
                b = a;
            }
        }

        private Vector2 PlaceOf(Step step, bool seen) => seen ? step.Seen : step.Place + _corrected;
        private Step At(int i) => _steps[(_first + i) % Size];
        private static int Newer(ushort a, ushort b) => unchecked((short)(a - b));
        private static float Length(Vector2 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y);
    }
}
