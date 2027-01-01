using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CarriedTests
    {
        // A stone with its blow, and the spark on that. Whichever comes first in the list, each is moved once.
        [Test]
        private static void WhatHangsOnAMovedThingIsNotMovedItself()
        {
            var parents = new Dictionary<string, string?> { ["spark"] = "blow", ["blow"] = "stone", ["stone"] = null, ["crack"] = "level", ["level"] = null };
            var moved = new HashSet<string> { "spark", "blow", "stone", "crack" };
            string left = "";
            foreach (string one in new[] { "blow", "spark", "stone", "crack" })
                if (!Carried.ByOneOf(moved, one, thing => parents[thing])) left += one + " ";
            T.Check(left == "stone crack ", "moved themselves: " + left);
            T.Check(!Carried.ByOneOf(new HashSet<string> { "blow" }, "blow", thing => parents[thing]), "a thing does not carry itself");
            T.Check(Carried.ByOneOf(new HashSet<string> { "stone" }, "spark", thing => parents[thing]), "also over one that is not moved itself");
        }

        // The blow tells of itself as it is made and the stone does not, but the cast holds the stone.
        [Test]
        private static void TheThingThatTheCastHoldsIsMovedAndNotItsBlow()
        {
            var parents = new Dictionary<string, string?> { ["spark"] = "blow", ["blow"] = "stone", ["stone"] = null, ["other"] = null };
            var held = new HashSet<string> { "stone" };
            T.Check(Carried.CarrierOf(held, "blow", thing => parents[thing]) == "stone", "of the blow: the stone");
            T.Check(Carried.CarrierOf(held, "spark", thing => parents[thing]) == "stone", "of what hangs on the blow: the stone");
            T.Check(Carried.CarrierOf(held, "other", thing => parents[thing]) == null, "of what hangs on nothing: none");
            T.Check(Carried.CarrierOf(held, "stone", thing => parents[thing]) == null, "of the stone itself: none");
        }
    }
}
