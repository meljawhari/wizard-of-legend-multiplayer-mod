namespace WolMultiplayer.Network
{
    /// <summary>Guest: something that this screen may have shown by itself before the host's word of it came, for each wizard.</summary>
    internal sealed class ShownOnce
    {
        // Longer than a line needs, and much shorter than a meter takes to fill again.
        internal const float SameSec = 1.5f;

        private readonly float[] _at;

        internal ShownOnce(int slots)
        {
            _at = new float[slots];
            Forget();
        }

        internal void Here(int slot, float now) => _at[slot] = now;

        /// <summary>The host's word. True: it is still to be shown.</summary>
        internal bool Told(int slot, float now)
        {
            if (slot < 0 || slot >= _at.Length || now - _at[slot] < SameSec) return false;
            _at[slot] = now;
            return true;
        }

        internal void Forget()
        {
            for (int i = 0; i < _at.Length; i++) _at[i] = float.NegativeInfinity;
        }
    }
}
