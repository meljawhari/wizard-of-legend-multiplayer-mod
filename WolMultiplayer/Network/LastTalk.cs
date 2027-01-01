namespace WolMultiplayer.Network
{
    /// <summary>
    /// A guest who has talked to the last person of the museum asks the host for the cutscene. The host's copy of its wizard can be
    /// behind, so a wizard that is not there yet may still arrive. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class LastTalk
    {
        internal const float WaitSec = 5f;  // host: how long the wizard may take to arrive
        internal const float AgainSec = 8f; // guest: without the cutscene by then it can talk to that person again

        private readonly float[] _until; // host: of each slot, 0 = has not asked

        internal LastTalk(int slots) { _until = new float[slots]; }

        internal void Asked(int slot, float now) => _until[slot] = now + WaitSec;

        /// <summary>Whether this slot still waits for its wizard to arrive.</summary>
        internal bool Waits(int slot, float now) => _until[slot] > 0f && now <= _until[slot];

        /// <summary>True once, when the time is over.</summary>
        internal bool GivesUp(int slot, float now)
        {
            if (_until[slot] <= 0f || now <= _until[slot]) return false;
            _until[slot] = 0f;
            return true;
        }

        internal void Clear() => System.Array.Clear(_until, 0, _until.Length);
        internal void Clear(int slot) => _until[slot] = 0f;
    }
}
