using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PoolRoomTests
    {
        // Takes as the game's pool does (GenericPool.GetItem). With room made, none that is still busy is handed out.
        private static int TwiceOf(int size, int takes, bool makesRoom)
        {
            var items = new object[size];
            for (int i = 0; i < size; i++) items[i] = new object();
            var busy = new HashSet<object>();
            int last = 5, twice = 0;
            for (int i = 0; i < takes; i++)
            {
                if (makesRoom && busy.Contains(items[PoolRoom.NextOf(last, items.Length)])) items = PoolRoom.With(items, last, new object());
                if (++last >= items.Length) last = 0;
                if (!busy.Add(items[last])) twice++;
            }
            T.Equal(items.Length, new HashSet<object>(items).Count, "each is in the pool once");
            return twice;
        }

        [Test]
        private static void AStormOfNineteenHasRoomInAPoolOfEighteen()
        {
            T.Equal(1, TwiceOf(18, 19, makesRoom: false), "the game's own");
            T.Equal(0, TwiceOf(18, 19, makesRoom: true), "one storm");
            T.Equal(0, TwiceOf(18, 76, makesRoom: true), "four storms at once");
            T.Equal(0, TwiceOf(6, 19, makesRoom: true), "of six, as wall-places does it");
        }
    }
}
