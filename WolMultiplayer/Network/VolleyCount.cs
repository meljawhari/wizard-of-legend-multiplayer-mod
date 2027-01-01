namespace WolMultiplayer.Network
{
    /// <summary>
    /// The shots of one wizard's volley (an arcana that fires again and again) on this screen: of the one that runs, and
    /// of the one that a press cut short in this very frame.
    /// </summary>
    internal sealed class VolleyCount
    {
        private int _fired, _cutFired, _cutFrame = -1;

        internal bool Runs { get; private set; }

        /// <summary>So far in the volley that runs.</summary>
        internal int Fired => Runs ? _fired : 0;

        internal void Begins()
        {
            Runs = true;
            _fired = 0;
        }

        internal void Fires(int frame)
        {
            // The game fires and looks for the dash in one call, so the news of the shot can come after the end.
            if (Runs) _fired++;
            else if (_cutFrame == frame) _cutFired++;
        }

        internal void Ends(int frame)
        {
            if (!Runs) return;
            Runs = false;
            _cutFired = _fired;
            _cutFrame = frame;
        }

        private const float TwoFramesSec = 0.035f;

        /// <summary>A cast strikes when its picture is that far (shares of the picture, which takes so long at this speed): in two frames at the latest. Each screen begins and
        /// cuts it in a frame of its own, so within that time one can strike and another not.</summary>
        internal static bool IsAboutTo(float played, float due, float lengthSec, float speed) => speed > 0f && (due - played) * lengthSec <= TwoFramesSec * speed;

        /// <summary>
        /// Takes the next step of the game's clock now, though it is not due yet: as the game does when it is, so the one after it comes an interval after that. With the time
        /// left as it was, the game's clock came to it a moment later and made a second step for the same interval, before the dash that the press waits for: three on the host
        /// and two on its player's own screen (steps-cut-versus 2026-12-29_17-37-48 and 17-40-10).
        /// True: one less is left.
        /// </summary>
        internal static bool TakeEarly(ref int charges, int left, ref float due, float every)
        {
            if (charges > 0 || left <= 0) return false; // due already, or none left
            charges = 1;
            due += every;
            return true;
        }

        /// <summary>
        /// The shots of the volley that a press of this frame cuts short. A key has done so by the time it is sent, and
        /// the next volley may have begun; a scripted press will do it in the next frame.
        /// </summary>
        internal int CutBy(int frame) => _cutFrame == frame ? _cutFired : Fired;

        /// <summary>Of the one that runs, or of the last one: the game can end a cast in the middle of a step, before that is counted.</summary>
        internal int Newest => Runs ? _fired : _cutFired;

        internal bool HasEndedIn(int frame) => frame >= 0 && _cutFrame == frame;

        /// <summary>The shots of the volley that ended in that frame, 0 = the last one did not. Until the next one has ended.</summary>
        internal int EndedIn(int frame) => frame >= 0 && _cutFrame == frame ? _cutFired : 0;
    }
}
