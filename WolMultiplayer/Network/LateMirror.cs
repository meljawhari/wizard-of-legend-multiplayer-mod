namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a copy goes over to the host's state after all updates of a frame, and its animator shows the picture of that state only in the next one. So the
    /// mirror waits for the picture: an enemy that a blow turned was drawn for one frame with the picture of its attack to the other side
    /// (playthrough-loop 2026-12-29_21-47-35, 76.2 s and eight more). Uses no Unity type.
    /// </summary>
    internal struct LateMirror
    {
        /// <summary>Drawn the other way round than it looks: the game has no pictures to the left and mirrors those to the right (scale below 0).</summary>
        internal static bool IsWrong(float scale, bool looksLeft) => scale < 0f != looksLeft;

        private int _frame, _picture;
        private float _at;
        private bool _entered;

        /// <summary>A state begins in this frame, and the animator shows this now, so far. The first of a frame counts.</summary>
        internal void Enters(int frame, int picture, float at)
        {
            if (_entered && _frame == frame) return;
            _entered = true;
            _frame = frame;
            _picture = picture;
            _at = at;
        }

        /// <summary>The picture of the state that began in this frame is still to come: the game mirrors it in its next update, before that picture is there.</summary>
        internal bool Waits(int frame, int picture, float at) => _entered && _frame == frame && _picture == picture && _at == at;
    }
}
