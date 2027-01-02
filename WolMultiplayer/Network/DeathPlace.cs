namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: where the host's enemy or helper died, as long as its death is still being shown. A death shows at once and the body is drawn a message or more behind, so it stands at the host's
    /// place while "Dead" begins and then goes back, to glide there (EnemyStateSync.Die). What the picture of the death lets off comes as that picture is first looked at, in the same frame or
    /// the next, and the body was back by then: a water minion that its own shot threw back burst 1.6 units beside the host's (spells-versus-water-host 2027-01-01_22-33-27, 211.7 s).
    /// Later than that the body is where it glides, and that place counts (FallenBodies). Uses no Unity type.
    /// </summary>
    internal struct DeathPlace
    {
        private bool _told;
        private int _frame;
        private float _x, _y;

        internal void Told(float x, float y, int frame)
        {
            _told = true;
            _x = x;
            _y = y;
            _frame = frame;
        }

        internal bool Counts(int frame, out float x, out float y)
        {
            x = _x;
            y = _y;
            return _told && frame - _frame <= 1;
        }
    }
}
