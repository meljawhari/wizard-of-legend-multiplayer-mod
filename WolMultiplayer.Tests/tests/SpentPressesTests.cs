// A press that a menu took does not reach the wizard until the button is let go and pressed anew.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SpentPressesTests
    {
        private sealed class Button
        {
            private readonly SpentPresses _presses = new SpentPresses(1);
            private bool _held;
            public bool Released; // the wizard hears that it is let go

            // What the wizard hears during the frame. The menu closes or opens before it looks.
            public bool Frame(bool menu, bool held)
            {
                bool heard = held && !_presses.IsSpent(0, menu, held && !_held);
                Released = !held && _held && !_presses.IsSpent(0, menu, false);
                _presses.Follow(0, menu, down: held && !_held, held: held);
                _presses.EndFrame(menu);
                _held = held;
                return heard;
            }
        }

        [Test]
        private static void ThePressThatClosesAMenuIsSpentUntilLetGo()
        {
            var button = new Button();
            button.Frame(menu: true, held: false);
            T.Check(!button.Frame(menu: false, held: true), "the frame in which it closes");
            T.Check(!button.Frame(menu: false, held: true), "still held");
            button.Frame(menu: false, held: false);
            T.Check(button.Frame(menu: false, held: true), "pressed anew");
        }

        [Test]
        private static void APressInsideAMenuIsSpentToo()
        {
            var button = new Button();
            button.Frame(menu: true, held: false);
            T.Check(button.Frame(menu: true, held: true), "the menu itself hears it");
            T.Check(!button.Frame(menu: false, held: true), "closed while held");
            T.Check(!button.Frame(menu: false, held: true), "and after");
        }

        [Test]
        private static void WhatWasHeldBeforeTheMenuGoesOn()
        {
            var button = new Button();
            T.Check(button.Frame(menu: false, held: true), "before");
            button.Frame(menu: true, held: true);
            T.Check(button.Frame(menu: false, held: true), "the first frame after");
            T.Check(button.Frame(menu: false, held: true), "after");
        }

        [Test]
        private static void ItsReleaseIsHeardOnlyIfThePressWas()
        {
            var before = new Button();
            before.Frame(menu: false, held: true);
            before.Frame(menu: true, held: true);
            before.Frame(menu: false, held: false);
            T.Check(before.Released, "held since before the menu, let go as it closes");
            var inside = new Button();
            inside.Frame(menu: true, held: false);
            inside.Frame(menu: true, held: true);
            inside.Frame(menu: false, held: false);
            T.Check(!inside.Released, "pressed in the menu");
        }

        [Test]
        private static void WithoutAMenuNothingIsSpent()
        {
            var button = new Button();
            for (int i = 0; i < 3; i++)
            {
                T.Check(button.Frame(menu: false, held: true), "press " + i);
                button.Frame(menu: false, held: false);
            }
        }
    }
}
