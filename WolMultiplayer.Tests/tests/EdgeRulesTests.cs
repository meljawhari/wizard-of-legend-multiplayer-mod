// Whose outline the option "Outlines" draws, and as what.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EdgeRulesTests
    {
        [Test]
        private static void EachChoiceAddsToTheOneBefore()
        {
            foreach (bool versus in new[] { false, true })
            {
                Edge other = versus ? Edge.Opponent : Edge.Friend;
                T.Equal(Edge.None, EdgeRules.OfWizard(EdgesFor.Nobody, true, versus), "off, oneself");
                T.Equal(Edge.None, EdgeRules.OfWizard(EdgesFor.Nobody, false, versus), "off, another");
                T.Equal(Edge.Own, EdgeRules.OfWizard(EdgesFor.Own, true, versus), "you, oneself");
                T.Equal(Edge.None, EdgeRules.OfWizard(EdgesFor.Own, false, versus), "you, another");
                T.Equal(other, EdgeRules.OfWizard(EdgesFor.Players, false, versus), "players, another");
                T.Equal(other, EdgeRules.OfWizard(EdgesFor.Everybody, false, versus), "players and enemies, another");
                T.Equal(Edge.Own, EdgeRules.OfWizard(EdgesFor.Everybody, true, versus), "players and enemies, oneself");
            }
        }

        [Test]
        private static void OnlyAFewPicturesAreMadeAtOnce()
        {
            int made = 0;
            while (made < 100 && EdgeRules.MayMake(made)) made++;
            T.Equal(EdgeRules.MostAtOnce, made, "made in one drawing");
            T.Check(made > 0 && made <= 6, "some, and few: each costs up to a quarter of a millisecond");
        }

        // The option is kept as the place of its text in the list of ClearView.Init.
        [Test]
        private static void TheChoicesAreInTheOrderOfTheMenu() =>
            T.Equal("Nobody Own Players Everybody", string.Join(" ", Enum.GetNames(typeof(EdgesFor))), "as Off, You, Players, Players and Enemies");
    }
}
