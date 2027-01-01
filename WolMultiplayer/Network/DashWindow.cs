namespace WolMultiplayer.Network
{
    // Three arcana look for a dash only for a moment, just before they go on with what cannot be stopped any more: the great Freezing Lunge while it draws back for its second and its third
    // lunge (0.1 and 0.2 s), and the charged Chaos Scythe in the 0.15 s before its last spin, and the Shield Charge until it begins to go off. A copy that was some hundredths of a second ahead of its player was past that as the dash
    // came: it lunged or spun once more, or its shield burst (StepWays.LungeDrawn, SpinMayCome, ShieldMayGo). So it stays there until its player's screen says that it went on. No Unity types.
    internal static class DashWindow
    {
        /// <summary>Whether a draw that a dash could have cut short is over now.</summary>
        internal static bool LungeIsDue(bool signature, int lungesDone, bool drawn) => signature && lungesDone > 0 && drawn;

        /// <summary>Whether the last spin comes now.</summary>
        internal static bool LastSpinIsDue(bool spins, bool lastIsNext, bool lastIsMade, bool clockIsOver) => spins && lastIsNext && !lastIsMade && clockIsOver;

        /// <summary>Whether the shield begins to go off now.</summary>
        internal static bool BurstIsDue(bool arrived, bool goesOff) => arrived && !goesOff;

        /// <summary>Whether the player's own shield begins to go off, so that the others are told. runs: no dash has cut the cast in that moment. One that it cuts begins to go off as
        /// well and never bursts. Told so, its copy burst (steps-cut-2-versus 2026-12-30_22-18-29).</summary>
        internal static bool BurstBegan(bool before, bool now, bool runs) => !before && now && runs;

        /// <summary>Whether a copy stays where a dash can still stop it: its player's screen has not told of this step yet.</summary>
        internal static bool Stays(ref OnceWait waits, int step, bool told, float now, float limit) => waits.Holds(step == 1, !told, now, limit);
    }
}
