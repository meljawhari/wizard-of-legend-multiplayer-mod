namespace WolMultiplayer.Network
{
    /// <summary>
    /// How fast this game runs while and after a menu is open online. The game stops for its own pause menu, and the mod lets it run on at once. It set
    /// the full speed for that: a slow motion that was going on (a signature, a heavy blow, the end of a round) was over at that moment on this
    /// screen alone. Its world ran ahead of the others', and cooldowns were up to 0.4 s apart (moments-random 2026-12-28_12-35-13, 73.9 s).
    /// </summary>
    internal struct PausedPace
    {
        internal const float Full = 1f;
        private float _stoppedAt; // the speed as the world stopped for everybody, 0 = it has not

        /// <param name="before">The speed just before the menu opened or closed. 0: the game stood still, so there is nothing to go on with.</param>
        /// <param name="slowMotion">The game is in one and will end it. Else a slow pace is a rest of something, and would stay for good.</param>
        internal static float GoesOnWith(float before, bool slowMotion) => slowMotion && before > 0f && before < Full ? before : Full;

        /// <summary>Asked in every frame of the pause: only the first time says how fast the game ran.</summary>
        internal void Stops(float before, bool slowMotion)
        {
            if (_stoppedAt == 0f) _stoppedAt = GoesOnWith(before, slowMotion);
        }

        /// <summary>The world runs again. Its speed from now on.</summary>
        internal float Resumes(bool slowMotion)
        {
            float pace = GoesOnWith(_stoppedAt, slowMotion);
            _stoppedAt = 0f;
            return pace;
        }
    }
}
