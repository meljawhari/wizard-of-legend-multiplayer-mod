namespace WolMultiplayer.Network
{
    /// <summary>
    /// The dash button of one wizard on one screen. A dash is always possible; during its cooldown it is a plain one, without wall, bubbles or shield, and begins no cooldown.
    /// Each screen has a cooldown clock of its own, and near its end they disagree. Uses no Unity type.
    /// </summary>
    internal sealed class PlainDash
    {
        /// <summary>What the dash that begins now goes by: the clock here, or a cooldown that runs, or none.</summary>
        internal enum Goes { ByClock, Plain, Full }

        // The host's word can be here before the copy of a friend's wizard dashes. The numbers of the presses come round again after 18 minutes.
        internal const float WordSec = 3f;

        private const int Kept = 4; // the word about one dash can come when the next has begun
        private readonly int[] _full = new int[Kept], _plain = new int[Kept], _told = new int[Kept]; // Key, 0 = none
        private readonly float[] _toldAt = new float[Kept];
        private int _begun, _heard;

        private static int Key(ushort press, int number) => press << 8 | (byte)number; // press is never 0

        /// <param name="press">With which it dashes, 0 = none.</param>
        /// <param name="number">Which dash with that press, from 1: a button that stays down can begin another after the next cast.</param>
        /// <param name="fullThere">The press, or the word about the dash itself, said that it was one with everything on its player's own screen.</param>
        /// <param name="plainThere">Or a plain one.</param>
        internal Goes Of(ushort press, int number, bool fullThere, bool plainThere, bool host, float now)
        {
            if (press == 0) return Goes.ByClock;
            if (plainThere) return Goes.Plain; // on the host too: it gives nobody anything
            if (host) return Goes.ByClock; // what a guest says cannot shorten a cooldown
            for (int i = 0; i < Kept; i++)
                if (_told[i] == Key(press, number) && now - _toldAt[i] <= WordSec) return Goes.Plain;
            return fullThere ? Goes.Full : Goes.ByClock;
        }

        /// <summary>This dash has begun here.</summary>
        internal void Begun(ushort press, int number, bool plain)
        {
            int i = _begun++ & (Kept - 1);
            _full[i] = plain ? 0 : Key(press, number);
            _plain[i] = plain ? Key(press, number) : 0;
        }

        /// <summary>The first one with this press was.</summary>
        internal bool WasPlain(ushort press) => press != 0 && System.Array.IndexOf(_plain, Key(press, 1)) >= 0;

        /// <summary>Guest: on the host it was a plain dash. True: here it was not, and has to become one.</summary>
        internal bool HostWasPlain(ushort press, int number, float now)
        {
            int told = _heard++ & (Kept - 1);
            _told[told] = Key(press, number);
            _toldAt[told] = now;
            int i = System.Array.IndexOf(_full, Key(press, number));
            if (i < 0) return false;
            _plain[i] = _full[i];
            _full[i] = 0;
            return true;
        }
    }
}
