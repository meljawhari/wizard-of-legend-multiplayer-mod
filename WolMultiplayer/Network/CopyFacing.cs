namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: when a wizard that stands, slides, lies or is stunned looks another way than the host's, and has done so for longer than news takes.
    /// While it walks or casts its input turns it, and a hit says itself which way it turned (WizardHit.Faces).
    /// No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class CopyFacing
    {
        internal const int Ways = 5;           // the game's FacingDirection, "Neutral" included
        // The comparison of the screens allows 0.3 (tools/SyncCompare, "facesMs"), for its picture 0.15 ("otherSideMs"), and 0.1 and the round trip more for the own one.
        // For the own one it begins when the host has met what its player pressed until then.
        // In 409 pairs of recordings 0.2 would turn the own wizard 93 times, once although the host's soon looked as this one did; 0.15: 128 times, once;
        // 0.1: 146 times, six times.
        private const float PatienceSec = 0.15f;

        /// <summary>As "ahead" for a friend's wizard: its input comes from the host too, so this screen is not ahead of the news.</summary>
        internal const float Friend = -0.05f;

        internal const string Fallen = "Dead"; // it has one picture for all sides

        /// <summary>
        /// The states in which nothing on a screen turns a wizard, and what the game calls their picture; empty for all others. A frozen one
        /// shows that of a hit. Left out, a copy that the blow had not turned showed its other side for 0.6 s (playthrough-loop
        /// 2026-12-28_11-33-22, 633.3 s).
        /// </summary>
        internal static string PictureOf(string state)
        {
            switch (state)
            {
                case "Idle":
                case "Paused": return "Idle";
                case "Fall":
                case "TeleToLoc": // the flight back after it, or the pull of a room
                case "Hurt":
                case "Frozen": return "Hurt";
                case Fallen: return state;
                // It keeps the way in which its run ended. A step to the side of one frame just before was lost on the way to one guest: it
                // slid with its back to the player there, and to the right elsewhere (playthrough-air 2026-12-28_09-57-31, 398.9 s).
                case "PlayerSlide": return "Slide";
                default: return "";
            }
        }

        internal static bool IsStroke(string picture) =>
            picture.StartsWith("Forehand", System.StringComparison.Ordinal) || picture.StartsWith("Backhand", System.StringComparison.Ordinal);

        /// <summary>The name of a picture that the game has for each side, without the side; empty if it is no such.</summary>
        internal static string WithoutSide(string picture)
        {
            foreach (string side in new[] { "Up", "Down", "Right" })
                if (picture.Length > side.Length && picture.EndsWith(side, System.StringComparison.Ordinal)) return picture.Substring(0, picture.Length - side.Length);
            return "";
        }

        private const float Even = 0.001f; // the game's sum of a place and a way is right to about a ten-thousandth

        /// <summary>
        /// As far to the side as up or down, but for rounding: the way of two keys at once. The game compares the two after adding the
        /// wizard's place and taking it off again, so there it was chance on each screen which one is larger.
        /// </summary>
        internal static bool IsDiagonal(float x, float y)
        {
            float side = System.Math.Abs(x), up = System.Math.Abs(y);
            return side > 0f && System.Math.Abs(side - up) <= Even * System.Math.Max(side, up);
        }

        /// <summary>A wizard that turns to this way (Entity.FaceTarget, WizardFacing) looks to the same side as one that turns to that.</summary>
        internal static bool LooksAlike(float x, float y, float otherX, float otherY) => SideOf(x, y) == SideOf(otherX, otherY);

        private const double WireStep = 2 * System.Math.PI / 65536; // a direction goes out as a sixteen-bit part of a turn
        private const int Clear = 2, MostSteps = 32;               // steps; the rule for a diagonal ends 5 steps beside it

        /// <summary>
        /// The way of a swing for the other screens. The rounding on the wire can move it across the line between two sides, and then its player saw
        /// the wizard's back and all others its side. So near that line it is told a little to the side that the wizard shows, at most a tenth of a degree.
        /// </summary>
        /// <param name="side">The FacingDirection that this wizard has taken with this swing.</param>
        internal static void ToTell(float x, float y, int side, out float tellX, out float tellY)
        {
            tellX = x;
            tellY = y;
            if (side < 0 || side > 3) return;
            double length = System.Math.Sqrt((double)x * x + (double)y * y), angle = System.Math.Atan2(y, x), middle = (1 - side) * System.Math.PI / 2;
            double away = System.Math.IEEERemainder(middle - angle, 2 * System.Math.PI);
            for (int step = 0; step <= MostSteps; step++)
            {
                double at = angle + System.Math.Sign(away) * step * WireStep;
                if (At(at - Clear * WireStep) != side || At(at + Clear * WireStep) != side) continue;
                if (step == 0) return;
                tellX = (float)(System.Math.Cos(at) * length);
                tellY = (float)(System.Math.Sin(at) * length);
                return;
            }

            int At(double a) => SideOf((float)System.Math.Cos(a), (float)System.Math.Sin(a));
        }

        /// <summary>
        /// The same for one that has no way of its own. Without an aim, or with the pointer close by, Thunder Drop and Chaos Drop stay on the spot and roll a way for what they throw about.
        /// The wizard goes on looking where it did, but all others were told the rolled way and turned it there: it stood with its back to them for 0.3 to 1.3 s (no-aim 2026-12-30_09-26-33).
        /// </summary>
        internal static void ToTell(float x, float y, int side, bool rolled, out float tellX, out float tellY)
        {
            if (!rolled || side < 0 || side > 3)
            {
                ToTell(x, y, side, out tellX, out tellY);
                return;
            }
            tellX = side == 1 ? 1f : side == 3 ? -1f : 0f;
            tellY = side == 0 ? 1f : side == 2 ? -1f : 0f;
        }

        // As the game's FacingDirection.
        internal static int SideOf(float x, float y) =>
            System.Math.Abs(x) > System.Math.Abs(y) || IsDiagonal(x, y) ? (x > 0f ? 1 : 3) : y > 0f ? 0 : 2;

        private string _state = "";
        private int _here = -1, _host = -1;
        private float _since;
        private bool _rises;        // it was dead until now, and nothing has turned it since
        private const float TakenBackSec = 1f;
        private int _from = -1;     // the way it looked before the last turn
        private float _turnedAt;

        /// <summary>Now it looks that way because of <see cref="IsWrong"/>.</summary>
        internal void Turned(int from, float now)
        {
            _from = from;
            _turnedAt = now;
        }

        /// <summary>True once if it looks the old way again within a second of a turn: the player saw it flicker.</summary>
        internal bool WasTakenBack(int here, float now)
        {
            if (_from < 0) return false;
            bool late = now - _turnedAt > TakenBackSec, back = !late && here == _from;
            if (late || back) _from = -1;
            return back;
        }

        private ushort _asked; // the newest own input when this began
        private bool _met;     // the host has met it

        /// <summary>
        /// For the own wizard, which is ahead of the news. How far, the news itself says. Until package OPENENDS the last measured round trip was added:
        /// one of 176 ms, from a moment in which the computer was busy, held a turn back for 0.33 s (playthrough-fire 2026-12-28_07-20-45, 221.0 s).
        /// </summary>
        /// <param name="newest">the newest input of this player</param>
        /// <param name="applied">the newest input the news includes, 0: none ever came there</param>
        internal bool IsOwnWrong(string state, int here, int host, float now, ushort newest, ushort applied)
        {
            if (Begins(state, here, host, now))
            {
                _asked = newest;
                _met = false;
            }
            if (!_met && (applied == 0 || unchecked((short)(applied - _asked)) >= 0))
            {
                _met = true;
                _since = now;
            }
            return Lasts(state, here, host, _met && now - _since >= PatienceSec);
        }

        /// <param name="state">Of the copy; empty when it is none in which only news can turn it.</param>
        /// <param name="ahead">Seconds more than for one that is as old as the news; <see cref="Friend"/>.</param>
        internal bool IsWrong(string state, int here, int host, float now, float ahead)
        {
            Begins(state, here, host, now);
            return Lasts(state, here, host, now - _since >= PatienceSec + ahead);
        }

        private bool _neverCast;
        private int _castWay;
        private ushort _press;

        /// <summary>The host's wizard never cast with this press, so what turned this one was there for its screen alone.</summary>
        internal void CastNeverWas(int here, ushort press)
        {
            _neverCast = true;
            _castWay = here;
            _press = press;
        }

        private int _oldSide, _lookedIn = -1;
        private const int OldSideLooks = 3; // a new picture is there only when the animator has run

        /// <summary>A blow that meets it there turns it, and the game gives it no new picture: Health.TakeDamage leaves out the state Hurt in a fall only. Whoever is dead takes no blow, in
        /// the flight back nothing can touch it, and ice breaks with a blow. So its picture may be of another side than it looks to.</summary>
        internal static bool KeepsItsPicture(string state) => state == "Fall";

        /// <summary>
        /// Its picture is of another side than it looks to, and has been for some looks. A copy whose dash the host refused was turned in the frame in which that dash ended:
        /// the picture was still the dash's, so none was put right, and the friend stood sideways for 1.8 s (moments-3 2026-12-28_23-26-28, 150.7 s).
        /// </summary>
        /// <param name="shown">the side of its picture; "" if that is another picture</param>
        /// <param name="frame">Time.frameCount. After a long frame the news of all of it come in one: that is one look, for the animator has not run in between (package SLOWNEWS).</param>
        internal bool ShowsAnOldSide(string shown, string side, int frame)
        {
            if (frame == _lookedIn && shown.Length > 0 && shown != side) return false;
            _lookedIn = frame;
            _oldSide = shown.Length == 0 || shown == side ? 0 : _oldSide + 1;
            if (_oldSide < OldSideLooks) return false;
            _oldSide = 0;
            return true;
        }

        /// <summary>
        /// It still looks where a cast turned it that the host's never made: no need to wait, with the first news that includes the press. A room
        /// had pulled the wizard out of the cast, and it flew and stood with its back to its player for 0.4 s (landing-press 2026-12-28_13-22-10, 36.8 s).
        /// Older news may be from before a blow that turned both.
        /// </summary>
        internal bool IsLeftFromACast(string state, int here, int host, ushort applied)
        {
            if (!_neverCast) return false;
            if (state.Length == 0 || state == Fallen || here != _castWay)
            {
                _neverCast = false; // its input, or a blow, has turned it since
                return false;
            }
            if (applied != 0 && unchecked((short)(applied - _press)) < 0) return false;
            _neverCast = false;
            return here != host;
        }

        private bool Begins(string state, int here, int host, float now)
        {
            if (state == _state && here == _here && host == _host) return false;
            _state = state;
            _here = here;
            _host = host;
            _since = now;
            return true;
        }

        private bool Lasts(string state, int here, int host, bool longEnough)
        {
            if (state == Fallen) _rises = true;
            else if (state.Length == 0 || here == host) _rises = false;
            if (state.Length == 0 || state == Fallen || here == host) return false;
            return _rises || longEnough;
        }
    }
}
