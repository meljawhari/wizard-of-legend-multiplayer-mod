namespace WolMultiplayer.Network
{
    // Which magma bomb or dragon a word is about, see HunterSync: the cast that made it, and which one of that cast it is. Not counted over a whole
    // session: a cast that one screen did not have would put every later word on the wrong one.
    // Uses no Unity type.
    internal sealed class HunterNumbers
    {
        private int _cast = -1;
        private byte _next;

        /// <summary>The number of a cast. Of one button it only counts upwards: a held one goes on by one, and a new press lies further on than the casts of the one before. So it comes again after 18
        /// minutes, as the inputs do. In one byte that was 4.3 s: a cloud or a sword that was still there then could have the name of a later cast.</summary>
        internal static ushort Cast(ushort press, byte number) => unchecked((ushort)(press + number));

        /// <summary>From 0, for each one that this cast makes.</summary>
        internal byte Next(ushort cast)
        {
            if (cast != _cast) _next = 0;
            _cast = cast;
            return _next++;
        }

        /// <summary>
        /// Guest: a bomb is at whom it goes for. Whether it bursts now: the own one does at once, a friend's at the host's word. It stays with its target meanwhile, and no longer than this.
        /// </summary>
        internal const float WaitSec = 0.5f;
        internal static bool Bursts(bool own, bool told, float waitedSec) => own || told || waitedSec >= WaitSec;

        /// <summary>The session is over: a guest that joins the next one has heard of no cast yet.</summary>
        internal void Forget() => _cast = -1;
    }
}
