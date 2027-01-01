using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // spells-lightning 2026-12-29_22-27-16, 221.3 s: the five rows of Tele Strike's signature, struck in another order on the guest.
    internal static class StrikeRowsTests
    {
        private const int Rows = 5, Strikes = 4;

        // What each strike rolls and which look of the cast it is, when the rows come in this order each time.
        private static Dictionary<string, string> Play(int[] order)
        {
            var rolls = new AttackRolls(1234);
            var looks = new int[Rows];
            var all = new Dictionary<string, string>();
            for (int beat = 0; beat < Strikes; beat++)
                foreach (int row in order)
                {
                    string key = StrikeRows.Key("GetTargetPosition", row);
                    all[row + "." + beat] = rolls.SeedFor(key) + " " + StrikeRows.LookOf(row, looks[row]++, Rows);
                    rolls.Rolled(key);
                }
            return all;
        }

        [Test]
        private static void EachRowCountsForItself()
        {
            var host = Play(new[] { 0, 1, 2, 3, 4 });
            var guest = Play(new[] { 4, 2, 0, 3, 1 });
            T.Equal(Rows * Strikes, host.Count, "strikes");
            foreach (string strike in host.Keys) T.Equal(host[strike], guest[strike], "strike " + strike);
            T.Equal(host.Count, host.Values.Distinct().Count(), "no two alike");
        }

        [Test]
        private static void ALookSaysWhoseItIs()
        {
            var seen = new HashSet<int>();
            for (int row = 0; row < Rows; row++)
                for (int nth = 0; nth < Strikes; nth++)
                {
                    int look = StrikeRows.LookOf(row, nth, Rows);
                    T.Check(seen.Add(look) && look <= byte.MaxValue, "a number of its own, and it goes over the wire");
                    T.Equal(row, StrikeRows.RowOf(look, Rows), "row");
                    T.Equal(nth, StrikeRows.NthOf(look, Rows), "nth");
                }
            T.Equal(3, StrikeRows.LookOf(0, 3, 1), "with one row it just counts");
            T.Equal("GetTargetPosition", StrikeRows.Key("GetTargetPosition", -1), "no row");
            T.Check(StrikeRows.EndsTheCast(1) && !StrikeRows.EndsTheCast(Rows), "the other rows strike on");
        }
    }
}
