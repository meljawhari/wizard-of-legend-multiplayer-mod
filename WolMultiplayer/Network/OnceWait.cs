namespace WolMultiplayer.Network
{
    // A cast waits for a word once: if it did not come in time, the steps after it go without waiting (StepWays.cs). No Unity types.
    internal struct OnceWait
    {
        private float _since; // 0 = nothing waits
        private bool _gaveUp;

        /// <summary>A dash may have cut the cast before while it waited. That wait is not this one's: the next cast took it for its own, long over, and went on at once
        /// (steps-cut-2 2026-12-30_22-07-15: the last spin of a Chaos Scythe after a lunge that was cut).</summary>
        internal void CastBegins()
        {
            _since = 0f;
            _gaveUp = false;
        }

        /// <summary>Whether this step of a cast has to wait on.</summary>
        internal bool Holds(bool firstStep, bool awaited, float now, float limit)
        {
            if (firstStep && _since == 0f) _gaveUp = false;
            if (!_gaveUp && awaited)
            {
                if (_since == 0f) _since = now;
                if (now - _since < limit) return true;
                _gaveUp = true;
            }
            _since = 0f;
            return false;
        }
    }
}
