using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // The table only: that every method of it is in the game, once, is what tools/PatchCheck checks as it applies the patches.
    public static class LateMakersTests
    {
        [Test]
        public static void EveryMethodIsNamedOnce()
        {
            var all = LateMakers.Methods.Concat(LateMakers.Left.SelectMany(row => row.Skip(1))).ToList();
            var twice = all.GroupBy(name => name).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            T.Check(twice.Length == 0, "named twice, or watched and left: " + string.Join(", ", twice));
            var odd = all.Where(name => name.Split('.').Length != 2 || name.Split('.').Any(part => part.Length == 0)).ToArray();
            T.Check(odd.Length == 0, "not Type.Method: " + string.Join(", ", odd));
            T.Check(LateMakers.Left.All(row => row.Length > 1 && row[0].Contains(" ")), "a row that is left has its reason and its methods");
        }
    }
}
