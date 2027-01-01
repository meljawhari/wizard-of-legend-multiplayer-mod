// OutfitPowers.cs: what a player may say about the powers of its outfit.
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OutfitPowersTests
    {
        private static string Said(string outfit, string powers) =>
            OutfitPowers.Checked(outfit, powers, "Chaos", id => new[] { "Hope", "Patience", "Vigor", "Level" }.Contains(id));

        [Test]
        private static void WhatTheGameKnowsIsBelieved()
        {
            foreach (string[] fine in new[] { new[] { "Hope", "" }, new[] { "Hope", "Hope+" }, new[] { "Patience", "Patience+" }, new[] { "Vigor", "" }, new[] { "Chaos", "" },
                         new[] { "Chaos", "Vigor" }, new[] { "Chaos", "Level" }, new[] { "Chaos", "Hope+" } })
                T.Equal(fine[1], Said(fine[0], fine[1]), fine[0]);
        }

        [Test]
        private static void NobodyGetsPowersThatTheRobeCannotHave()
        {
            foreach (string[] wrong in new[] { new[] { "Hope", "Vigor" }, new[] { "Hope", "Patience+" }, new[] { "Hope", "Hope" }, new[] { "Vigor", "Hope+" }, new[] { "Vigor", "Vigor" },
                         new[] { "Vigor", "Vigor+" }, new[] { "Chaos", "Vigor+" }, new[] { "Chaos", "Hope" }, new[] { "Chaos", "Chaos" }, new[] { "Chaos", "Nonsense" }, new[] { "Chaos", "+" } })
                T.Equal("", Said(wrong[0], wrong[1]), wrong[0] + " with " + wrong[1]);
        }

        // The next config is only sent if its text is another one.
        [Test]
        private static void OtherPowersAreNews() =>
            T.Check(new PlayerConfig { Outfit = "Hope", Powers = "Hope+" }.ToString() != new PlayerConfig { Outfit = "Hope" }.ToString(), "Hope with its later powers");
    }
}
