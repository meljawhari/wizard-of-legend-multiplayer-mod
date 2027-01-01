using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // What the mod has made for a copy in place of its picture, in the state that the copy is in. Uses no Unity type. See PictureTwice.cs.
    internal sealed class PictureOnce
    {
        private readonly Dictionary<string, int> _made = new Dictionary<string, int>();
        private int _seq = -1;

        internal void Made(int seq, string what)
        {
            if (seq != _seq) _made.Clear();
            _seq = seq;
            _made.TryGetValue(what, out int times);
            _made[what] = times + 1;
        }

        /// <summary>The picture comes to it now: true if it has been made already. Each that was made stands for one of the picture's, and only in its own state.</summary>
        internal bool WasMade(int seq, string what)
        {
            if (seq != _seq || !_made.TryGetValue(what, out int times) || times == 0) return false;
            _made[what] = times - 1;
            return true;
        }
    }
}
