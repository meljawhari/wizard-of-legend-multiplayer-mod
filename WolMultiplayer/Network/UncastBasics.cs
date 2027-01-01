namespace WolMultiplayer.Network
{
    /// <summary>
    /// A blow stuns the host's wizard while it stands free, and its player's screen has begun one more blow of the basic arcana by the time that word is there. A basic press is never refused, for
    /// its button also asks for the next blow of the combo and strikes again after the stun, so the dart that this cast had thrown flew on alone (soak-versus-4p 2026-12-29_22-02-09, 1244.4 s).
    /// The number of a cast does not tell: after one that the host never had, the player's screen counts one more for good. So each side counts the basic casts of a wizard, and what has come
    /// to the difference since the blow before are casts that the host's never began.
    /// </summary>
    internal sealed class UncastBasics
    {
        private byte _begun; // both go round after 255
        private int? _ahead; // at the last blow; null = not known
        private const int Most = 4; // more than that is no cast on the way of a word: the count is lost

        internal byte Begun => _begun;

        internal void Begins() => _begun = unchecked((byte)(_begun + 1));

        /// <summary>Guest: another floor, a fall or a death. The next blow only sets the difference anew.</summary>
        internal void Lose() => _ahead = null;

        /// <summary>
        /// Guest: with each blow that holds the own wizard. there: how many the host's had begun by then. beganAt, met: the newest input when the last one began here, and that which the host's
        /// wizard had met. Returns how many of the last ones the host's never began. Two things have to say so, for a dart too many is better than one that hits without being seen.
        /// </summary>
        internal int Blow(byte there, ushort beganAt, ushort met)
        {
            int ahead = unchecked((sbyte)(_begun - there)), extra = _ahead == null ? 0 : ahead - _ahead.Value;
            _ahead = ahead;
            bool wasOnItsWay = unchecked((short)(beganAt - met)) > -UnfiredShots<object>.NearInputs;
            return extra > 0 && extra <= Most && wasOnItsWay ? extra : 0;
        }
    }
}
