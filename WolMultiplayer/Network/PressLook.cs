namespace WolMultiplayer.Network
{
    /// <summary>
    /// Where the wizard of another player looks as the game asks which way its stick for walking goes, or its aim, and that is at rest (PressFacing).
    /// 1 + the direction, 0: not said. Uses no Unity type.
    /// </summary>
    internal static class PressLook
    {
        internal enum BareAim : byte { None, Told, Here }

        private const byte Ways = 4, Way = 7;

        /// <param name="press">This is the frame of a press: what was said with that press counts, it can have waited here.</param>
        internal static byte Of(bool press, byte atPress, byte now) => press ? atPress : now;

        /// <summary>
        /// Where the own wizard looked as its cast began. A press is captured at the end of its frame, and a blow in the same frame has turned the wizard by then: the host
        /// dashed up and its press said "right" (dash-cut 2026-12-29_15-09-43, 12.7 s).
        /// </summary>
        internal struct OwnCast
        {
            private byte _look;
            private int _frame;

            internal void Begins(byte look, int frame)
            {
                _look = look;
                _frame = frame;
            }

            /// <summary>For a press of this frame. now: where it looks at the end of it.</summary>
            internal byte AtPress(int frame, byte now) => frame == _frame && Counts(_look) ? _look : now;
        }

        /// <summary>
        /// The host's copy of a guest's wizard comes to stand: for a moment it goes by where its player's looks, if the stick was pushed here or that one has turned since it last stood.
        /// Not for longer: later only a blow, a cutscene or the host turns a wizard that stands, and of those the news is on its way to the player.
        /// </summary>
        internal struct ComesToStand
        {
            /// <summary>The player's last message can be behind the turn by one or two, and the guest puts its own right by the host's after 0.15 s and the way there.</summary>
            internal const float ForSec = 0.1f;

            private bool _open;
            private byte _looks;
            private float _since, _closedUntil;

            /// <summary>
            /// A blow turned it here, and the guests are told that way. What its player's input says of its look is from before that until the player has heard of it. A freeze takes hold only in the
            /// wizard's next frame: by then the host's had turned back, and it stood in the ice looking to the right, on both guests up (moments-random-fight 2026-12-30_17-05-15, 232.2 s).
            /// </summary>
            internal void IsStruck(float now)
            {
                _open = false;
                _closedUntil = now + ForSec;
            }

            /// <param name="looks">where the player's own wizard looks by the newest input</param>
            /// <param name="atRest">the stick for walking, here</param>
            /// <param name="stands">this copy stands</param>
            /// <param name="goesOn">it runs, slides or casts. Neither: a blow or anything else has it, and that says itself where it looks</param>
            internal bool Follows(byte looks, bool atRest, bool stands, bool goesOn, float now)
            {
                bool turned = looks != _looks;
                _looks = looks;
                if (!stands && !goesOn)
                {
                    _open = false;
                    return false;
                }
                if ((turned || !atRest) && now >= _closedUntil)
                {
                    _open = true;
                    _since = now;
                }
                if (!stands || !atRest) _since = now;
                if (_open && now - _since > ForSec) _open = false;
                return _open && stands && atRest;
            }
        }

        /// <summary>
        /// Whether the look of a player's own wizard is right for its copy on this screen. The host alone knows whether it left out a press, after which the two look apart by right. So a guest
        /// takes it for another guest's wizard only once the host's news says the same: then it need not wait to see whether that news is old.
        /// </summary>
        /// <param name="hosts">where the host's news says that this wizard looks, as InputState.Looks</param>
        internal static bool IsRightHere(bool isHost, int slot, byte looks, byte hosts) => isHost || slot == 0 || looks == hosts;

        internal static bool Counts(byte look) => look >= 1 && look <= Ways;

        /// <summary>
        /// Said with a press beside that: the stick was at rest, and the aim of that input is only where the wizard looked. A few arcana ask for the aim itself and stay on the spot
        /// without one (Thunder Drop, Chaos Drop, Earth Jump, Lightning Sword).
        /// </summary>
        internal const byte AtRest = 8;

        internal static bool IsAtRest(byte said) => (said & AtRest) != 0;

        internal static byte WayOf(byte said) => (byte)(said & Way); // the bits above AtRest: PointerNear

        /// <summary>
        /// What InputState.Looks says beside the look of now, and that is of another moment: of the cast that Shot names, as it began. AtRest: it had no aim. The rest: PointerNear.
        /// </summary>
        internal static byte OfTheCast(byte looks) => (byte)(looks & ~Way);

        /// <summary>The aim that a cast of another player's wizard gets if it asks for the bare aim as it begins, and its own player's screen has told that cast.</summary>
        /// <param name="said">OfTheCast.</param>
        /// <param name="newest">The aim that is here now is none: its player may have let go of the stick since.</param>
        internal static BareAim BareAimOf(byte said, bool newest) => IsAtRest(said) ? BareAim.None : newest ? BareAim.Told : BareAim.Here;
    }
}
