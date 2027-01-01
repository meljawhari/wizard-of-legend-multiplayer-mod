// What the own input says about a menu when the game itself takes hold of the wizard.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MenuWordTests
    {
        [Test]
        private static void AMenuIsSaidWhileThePlayerIsInIt()
        {
            T.Check(!MenuWord.Next(false, false, false), "walking about");
            T.Check(MenuWord.Next(false, true, false), "a menu or a talk");
            T.Check(!MenuWord.Next(true, false, false), "closed, or ended by a hit");
        }

        // floor-places 2026-12-27 23-14-12, 164.9 s: the talk with the looper went over into the game's hold of every wizard,
        // the menu was said to be over, and a guest that had joined again saw the host's wizard get up and be held anew.
        [Test]
        private static void ATalkThatGoesOverIntoTheGamesHoldIsNotOver()
        {
            T.Check(MenuWord.Next(true, true, true), "held by the game, out of the talk");
            T.Check(MenuWord.Next(MenuWord.Next(true, true, true), true, true), "and so on until the game lets go");
            T.Check(!MenuWord.Next(true, false, false), "let go");
        }

        [Test]
        private static void TheGamesHoldAloneIsNoMenu()
        {
            T.Check(!MenuWord.Next(false, true, true), "a cutscene, a summary, loading");
        }
    }
}
