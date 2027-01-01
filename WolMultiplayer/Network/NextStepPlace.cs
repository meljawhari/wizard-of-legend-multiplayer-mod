namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: a minion went to its summoner or its wizard at once. The game puts it to that one itself, lets the next step of the physics take it to a place that it has rolled
    /// close by, and gives the sound at that place now. A message before the step told of the summoner's own place: guests heard the sound there, 2.2 units beside, and showed the minion at its
    /// feet until the next message (enemies-earth 2026-12-29_18-11-18, 91.4 s). So until the step guests hear of the place where it will stand. Uses no Unity type.
    /// </summary>
    internal struct NextStepPlace
    {
        private bool _rolled;
        private float _x, _y, _step;

        /// <param name="step">The time of the last step of the physics (Time.fixedTime).</param>
        internal void Roll(float x, float y, float step)
        {
            _rolled = true;
            _x = x;
            _y = y;
            _step = step;
        }

        internal bool IsToCome(float step, out float x, out float y)
        {
            _rolled = _rolled && step == _step;
            x = _x;
            y = _y;
            return _rolled;
        }
    }
}
