using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// How evenly a wizard or an enemy moves on this screen, from its place in every frame. It says nothing by itself: the same is measured on
    /// the screen whose player or host moves it, and tools/SyncCompare lays the two beside each other.
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class MotionMeter
    {
        internal enum Picture { Other, Stands, Walks }

        private const float SmoothSec = 0.1f;     // over this time the usual speed is taken
        private const float Moves = 2f;           // units a second; a walk is 5 to 12
        private const float OnTheSpot = 0.3f;
        private const float BackBy = 0.02f;       // units in a frame, about half a pixel of the game's pictures
        // In a longer frame than this it takes as much more: a copy that comes to rest beside the host's place eases there at up to 1.2 units
        // a second, and at 30 frames that alone came to 0.02 to 0.04 in each.
        private const float BackFrame = 1f / 60f;
        private const float ForwardAgainSec = 0.15f; // later than that it has turned round
        private const float WalkMost = 15f, DashMost = 60f; // units a second: what is faster is a jump
        private const float PhysicsSec = 0.01f;   // the game's own step: a short frame can show a whole one
        private const float WrongSec = 0.3f;      // a wizard slides to a stop within 0.2 s, its picture standing already
        private const float LongestFrame = 0.05f; // after a longer one nothing can be said about evenness
        // Units of usual way since the last Clear, under which how even it was says nothing: the measure is a share of it. The last boss stood
        // up half a unit from where he had fallen, after a moment of drifting, and that second came out as 8728 % and the whole run as 155 %
        // where the rest was 58 % (last-boss-3 2026-12-28_02-34-01).
        private const float LeastUsual = 0.5f;
        // Written down for such a second. It was 0, which said that it had been perfectly even: a wizard that a blow stops in the first frames of its dash
        // and throws back goes 5 units and has no usual speed. The friend's copy hears of the blow a frame later, has one, and came out as 260 % beside 0
        // (relics-duel-15 2026-12-28_03-47-54: 97 % against 73, all of it from seven such seconds; relics-duel-5 of 03-49-51 likewise).
        internal const int NotSaid = -1;

        // Since the last Clear.
        internal float Way { get; private set; }         // units
        internal int BackSteps { get; private set; }     // against its way, and then on
        internal float LongestBack { get; private set; } // units
        internal float Jump { get; private set; }        // the longest step of one frame, less what a walk or dash covers in it
        internal int GlideMs { get; private set; }       // moved with a standing picture, without a break for long enough
        internal float StoodWay { get; private set; }    // units of the way that it went with a standing picture, however shortly
        internal int TreadMs { get; private set; }       // walked on the spot
        internal int Restarts { get; private set; }      // the same picture began again before its end
        internal int Uneven => _usual >= LeastUsual ? (int)Math.Round(100f * _off / _usual) : NotSaid; // percent of its way

        private float _usual, _off;
        private bool _known;
        private float _x, _y, _vx, _vy;       // place and usual speed
        private float _backX, _backY, _back, _backFor; // while it goes back: its way before
        private float _glides, _treads;       // seconds without a break

        internal bool SaysSomething => Way > 0.5f || BackSteps > 0 || Jump > 0f || GlideMs > 0 || TreadMs > 0 || Restarts > 0;

        internal void Clear()
        {
            Way = StoodWay = LongestBack = Jump = _usual = _off = 0f;
            BackSteps = GlideMs = TreadMs = Restarts = 0;
        }

        /// <summary>It is another one now, or was not watched for a while.</summary>
        internal void Forget()
        {
            Clear();
            _known = false;
            _vx = _vy = _back = _backFor = _glides = _treads = 0f;
        }

        /// <summary>
        /// Somebody has put it somewhere else at once: that is no step of its own, and what it does next has no way before it.
        /// boss-sync puts the wizards aside and back every 0.15 s. Counted as steps, it came out as 90 a minute at 30 frames a second
        /// and as 38 at 144 (2026-12-28_02-11-06).
        /// </summary>
        internal void Placed()
        {
            _known = false;
            _vx = _vy = _back = _backFor = 0f;
        }

        internal void Restarted() => Restarts++;

        internal void Frame(float x, float y, float sec, Picture picture)
        {
            float dx = x - _x, dy = y - _y;
            bool known = _known;
            _x = x;
            _y = y;
            _known = true;
            if (!known || sec <= 0f) return;
            float step = Length(dx, dy);
            Way += step;
            if (picture == Picture.Stands) StoodWay += step;
            Jump = Math.Max(Jump, step - (picture == Picture.Other ? DashMost : WalkMost) * (sec + PhysicsSec));
            if (sec > LongestFrame)
            {
                _vx = _vy = _back = 0f;
                return;
            }
            float backBy = BackBy * Math.Max(1f, sec / BackFrame);
            if (_back > 0f) GoesBack(dx, dy, sec, backBy);
            else
            {
                float speed = Length(_vx, _vy);
                float along = speed > 0f ? (dx * _vx + dy * _vy) / speed : 0f;
                if (speed > Moves && along < -backBy)
                {
                    _backX = _vx / speed;
                    _backY = _vy / speed;
                    _back = -along;
                    _backFor = 0f;
                }
                else
                {
                    if (speed > Moves)
                    {
                        _usual += speed * sec;
                        _off += Math.Abs(step - speed * sec);
                    }
                    float share = Math.Min(1f, sec / SmoothSec);
                    _vx += (dx / sec - _vx) * share;
                    _vy += (dy / sec - _vy) * share;
                }
            }
            float now = Length(_vx, _vy);
            GlideMs += Lasts(ref _glides, picture == Picture.Stands && now > Moves, sec);
            TreadMs += Lasts(ref _treads, picture == Picture.Walks && now < OnTheSpot, sec);
        }

        private void GoesBack(float dx, float dy, float sec, float backBy)
        {
            _backFor += sec;
            float along = dx * _backX + dy * _backY;
            if (along > backBy)
            {
                BackSteps++;
                LongestBack = Math.Max(LongestBack, _back);
                _back = 0f;
            }
            else if (_backFor >= ForwardAgainSec)
            {
                _back = 0f;
                _vx = _vy = 0f;
            }
            else if (along < 0f) _back -= along;
        }

        // In milliseconds, from its beginning, once it has lasted too long.
        private static int Lasts(ref float lasted, bool wrong, float sec)
        {
            float before = lasted;
            lasted = wrong ? before + sec : 0f;
            if (lasted <= WrongSec) return 0;
            return (int)Math.Round(lasted * 1000f) - (before > WrongSec ? (int)Math.Round(before * 1000f) : 0);
        }

        private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }
}
