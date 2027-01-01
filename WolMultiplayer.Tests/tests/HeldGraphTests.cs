// HeldGraph.cs
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class HeldGraphTests
    {
        private sealed class Wizard { internal object? Holds; }
        private struct Pair { internal object? In; }
        private sealed class Cast { internal Pair Of; }

        // The first list held one wizard and through it the next: HeldWalk gave all to the first list and nothing to the second.
        [Test]
        private static void EveryRootAndTheChainAreNamed()
        {
            Wizard last = new Wizard(), middle = new Wizard { Holds = new Cast { Of = new Pair { In = last } } };
            var asked = new List<object> { middle, last };
            var graph = new HeldGraph(_ => HeldWalk.Kind.Plain);
            graph.Root("first", new object[] { middle });
            graph.Root("second", new List<object> { middle });
            graph.Root("third", new object[] { last });
            while (!graph.Step(5)) { }
            var ofMiddle = graph.WaysTo(middle, asked);
            T.Equal("first,second", string.Join(",", ofMiddle.Select(w => w.From).OrderBy(n => n).ToArray()), "both lists that name it");
            var ofLast = graph.WaysTo(last, asked);
            T.Equal(1, ofLast.Count(w => w.ByAnother), "the other wizard keeps it");
            T.Equal(graph.NumberOf(middle), ofLast.Single(w => w.ByAnother).Other, "and it is known which");
            T.Check(ofLast.Single(w => w.ByAnother).By.Contains(".Of"), "the way names the field: " + ofLast.Single(w => w.ByAnother).By);
            T.Equal("third", string.Join(",", ofLast.Where(w => !w.ByAnother).Select(w => w.From).ToArray()), "and one list by itself, not those of the other");
        }

        [Test]
        private static void OneOfTheSceneIsARootOfItsOwn()
        {
            Wizard old = new Wizard(), living = new Wizard { Holds = old };
            var graph = new HeldGraph(one => ReferenceEquals(one, living) ? HeldWalk.Kind.Live : HeldWalk.Kind.Plain);
            graph.Root("list", new object[] { living });
            graph.Root("scene Wizard", living, true);
            while (!graph.Step(5)) { }
            T.Equal("scene Wizard", string.Join(",", graph.WaysTo(old, new List<object> { old }).Select(w => w.From).ToArray()), "the list does not keep the living one");
        }
    }
}
