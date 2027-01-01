#if DEBUG
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // Which of the wizards does a thing in a test. The news of it travels another way for each: from the host, from the first guest, from the second. A test that always
    // takes the same one leaves the other ways untried, and nobody sees it: only the host paused in moments-random, only the last guest bought and fell in the soak.
    // So who is asked here, and TurnsTests counts what comes out. No Unity types: the unit tests link this file.
    internal static class WhoDoes
    {
        /// <summary>Of two guests the one who casts in the case of this name. The next seed takes the other one.</summary>
        internal static int GuestFor(string name, int seed = 0) => 1 + (int)((Hash(name) + (uint)seed) % 2);

        /// <summary>Another wizard than this one, for a case of this name. By the half of the seed: by the seed itself it would go together with GuestFor, and always be the host or never.</summary>
        internal static int OtherThan(int wizard, string name, int seed = 0) => (wizard + 1 + (int)((Hash(name + " other") + (uint)(seed / 2)) % 2)) % 3;

        // The same on every computer, which string.GetHashCode does not promise.
        private static uint Hash(string name)
        {
            uint hash = 2166136261;
            foreach (char c in name) hash = unchecked((hash ^ c) * 16777619);
            return hash ^ hash >> 15;
        }

        // The soak. In lap 0 as it always was: the last guest buys and falls first.
        internal static int Falls(IList<int> party, int lap) => party[(party.Count - 1 + lap) % party.Count];
        internal static int Buys(IList<int> party, int lap) => party[party.Count - 1 - lap % party.Count];

        /// <summary>Whether the turn to buy is over, or goes on to the next one who lives: only if this one fell before it had bought anything.</summary>
        internal static bool BuyingIsOver(bool lives, bool bought) => lives || bought;

        /// <summary>Of wizards that are hurt in a fight the one that does not fall, so that the run goes on. In a lap of the soak never the one that the script lets fall.</summary>
        internal static int Stands(IList<int> party, int fight) => party[fight % party.Count];

        /// <summary>The one that goes into a fight with little health.</summary>
        internal static int Weak(IList<int> party, int fight) => party[(fight + 1 + fight / party.Count % (party.Count - 1)) % party.Count];

        /// <summary>The order in which everybody falls at the end of a lap.</summary>
        internal static List<int> InTurn(IList<int> party, int lap) => Enumerable.Range(0, party.Count).Select(i => party[(i + lap) % party.Count]).ToList();

        /// <summary>Versus: the script lets one after the other fall until one stands, and that is another one in each round.</summary>
        internal static int NextToFall(IList<int> party, IList<int> standing, int round) => standing.Last(slot => slot != party[round % party.Count], "a wizard who stands besides the one whose turn it is");

        /// <summary>The playthroughs: who buys, opens the chests and leaves first on this floor.</summary>
        internal static int OnFloor(int area, int floor, int players) => (area + floor) % players;
        internal static int AfterBoss(int area, int players) => area % players;
    }
}
#endif
