namespace WolMultiplayer.Network
{
    /// <summary>
    /// A cast that begins from a button that is still down, by another player's wizard: how long it waits for the news that the cast has begun on that
    /// player's own screen. The news and the release both leave the player's game one frame after the event, so one of the two is here soon. No Unity types: the
    /// unit tests link this file. now is the time in which the game ran (PlayedTime): after a standstill of 0.25 s the wait was over at once.
    /// </summary>
    internal struct HeldCast
    {
        internal const float MostSec = 0.1f;     // as PressQueue.ColdMs and StunMs: the screens were not measured further apart
        internal const float MakeUpSec = 0.25f;  // so long after it began to wait the cast can still be made up for

        internal ushort Press { get; private set; } // 0: none waits
        private float _since;
        private int _made; // casts here with that press before the one that waits

        /// <summary>press: the input with its press. told: it has begun on its player's own screen. made: the casts here with that press; each one after them waits anew. Returns whether it begins to wait now.</summary>
        internal bool Waits(ushort press, bool told, float now, out bool waits, int made = 0)
        {
            waits = false;
            if (told || press == 0) return false;
            bool first = press != Press || made != _made;
            if (first)
            {
                Press = press;
                _made = made;
                _since = now;
            }
            waits = now - _since < MostSec;
            return first;
        }

        /// <summary>The wizard here would have begun it, and it waits for the word. A press that came after it waits as well (NetManager.HeldIsToCome).</summary>
        internal bool IsWaiting(ushort press, float now) => press != 0 && press == Press && now - _since < MostSec;

        internal bool IsOpen(float now) => Press != 0 && now - _since < MakeUpSec;

        /// <summary>Its press is given to the wizard once more.</summary>
        internal void Done() => _since = float.NegativeInfinity;
    }

    /// <summary>
    /// A cast that another player's wizard began on that player's own screen, with a press that met it here still in the same arcana. The game refuses most arcana, and
    /// a basic one after the last swing of its combo, until the wizard stands, and one that stands asks for a new press only: the cast was missing here for good.
    /// now as in HeldCast: by the clock, a standstill just as the wizard stood up made it miss that cast as well.
    /// </summary>
    internal struct OwedCast
    {
        internal const float AfterSec = 0.1f; // so long after it was busy last; the game stands it up in the next frame

        private ushort _press;
        private float _busyAt;

        /// <summary>made: its casts here with that press. The next swing of a basic arcana, and one cast after another of the same, have rules of their own (PressQueue.CastsOwed).</summary>
        internal static bool CanBeOwed(int made, bool basic, bool inItself) => made == 0 || !basic && !inItself;

        /// <summary>In every frame in which this press has begun nothing here and the wizard is busy.</summary>
        internal void Meets(ushort press, float now)
        {
            _press = press;
            _busyAt = now;
        }

        /// <summary>It stands: give it that press again? Once.</summary>
        internal bool Comes(ushort press, float now)
        {
            bool comes = press != 0 && press == _press && now - _busyAt < AfterSec;
            _press = 0;
            return comes;
        }

        /// <summary>A blow, a fall: what it was busy with is over in another way.</summary>
        internal void Over() => _press = 0;
    }
}
