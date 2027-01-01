using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Numbers over the same one that come to the screen in one frame would lie exactly on each other, and three hits look like one. A slow
    /// computer has that often: at 5 frames a second three or four come at once. So each has a row of its own. Uses no Unity type.
    /// </summary>
    internal sealed class NumberRows
    {
        internal const int Rows = 5; // then beside them

        private readonly Dictionary<int, int> _shown = new Dictionary<int, int>();
        private int _frame = -1;

        /// <summary>How many this target already has in this frame.</summary>
        internal int Next(int target, int frame)
        {
            if (frame != _frame) { _shown.Clear(); _frame = frame; }
            _shown.TryGetValue(target, out int before);
            _shown[target] = before + 1;
            return before;
        }

        internal static int RowOf(int n) => n % Rows;
        internal static int ColumnOf(int n) => n / Rows;
    }
}
