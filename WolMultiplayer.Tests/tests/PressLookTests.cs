// Where a wizard goes on with the walking stick at rest: see PressFacing.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PressLookTests
    {
        [Test]
        private static void ThePressSaysItForItsFrameAndEveryInputForTheRest()
        {
            T.Equal((byte)3, PressLook.Of(true, 3, 1), "a press that has waited here goes by its own word");
            T.Equal((byte)1, PressLook.Of(false, 3, 1), "later the newest input counts");
            T.Check(!PressLook.Counts(PressLook.Of(true, 0, 1)), "a press that did not say it: as the wizard looks here");
            for (byte look = 1; look <= 4; look++) T.Check(PressLook.Counts(look), $"{look}");
            T.Check(!PressLook.Counts(5), "no such direction");
        }

        // dash-cut 2026-12-29_15-09-43, 12.7 s: up, struck in the same frame, and turned to the right.
        [Test]
        private static void APressWithoutAnAimSaysSoBesideWhereItsWizardLooked()
        {
            for (byte look = 0; look <= 4; look++)
            {
                byte said = (byte)(look | PressLook.AtRest);
                T.Check(PressLook.IsAtRest(said) && PressLook.WayOf(said) == look && !PressLook.IsAtRest(look) && PressLook.WayOf(look) == look, $"{look}, without an aim and with one");
            }
        }

        // The game's two limits: a leap stays on the spot below the root of 5 units, a blow makes no step below 2.25.
        [Test]
        private static void HowCloseThePointerWasIsSaidByTwoBits()
        {
            for (int i = 0; i <= 256; i++)
            {
                float distance = i / 32f;
                byte near = PointerNear.Of(distance);
                float back = PointerNear.Distance(near);
                T.Check(distance * distance < 5f == back * back < 5f && distance < 2.25f == back < 2.25f, $"{distance}: {back}");
                for (byte look = 0; look <= 4; look++)
                {
                    byte said = (byte)(look | near | PressLook.AtRest);
                    T.Check(PressLook.WayOf(said) == look && PressLook.IsAtRest(said) && PointerNear.In(said) == near && !PressLook.IsAtRest((byte)(look | near)), $"{distance} beside {look}");
                }
            }
            float between = PointerNear.Distance(PointerNear.Of(2.24f));
            T.Check(between * between >= 5f && between < 2.25f, "between the two limits");
        }

        [Test]
        private static void ABlowInTheFrameOfThePressDoesNotChangeWhatItSays()
        {
            var own = new PressLook.OwnCast();
            T.Equal((byte)2, own.AtPress(7, 2), "it has cast nothing yet");
            own.Begins(1, 100);
            T.Equal((byte)1, own.AtPress(100, 2), "cast and struck in one frame");
            T.Equal((byte)2, own.AtPress(101, 2), "a press of the next frame");
            own.Begins(0, 102);
            T.Equal((byte)3, own.AtPress(102, 3), "a look that is none");
        }

        private const float Frame = 0.03f;

        // What the host's wizard does in each frame: s stands, r runs, h is hit. at rest: the stick here. Returns the frames in which it goes by its player's.
        private static string Follows(string states, string rest, string looks)
        {
            var copy = new PressLook.ComesToStand();
            var said = new System.Text.StringBuilder();
            for (int i = 0; i < states.Length; i++) said.Append(copy.Follows((byte)(looks[i] - '0'), rest[i] == '1', states[i] == 's', states[i] == 'r', i * Frame) ? 'x' : '.');
            return said.ToString();
        }

        [Test]
        private static void AWizardThatComesToStandLooksWhereItsPlayersDoes()
        {
            // The first look of all is a turn too, so each begins with a stun.
            T.Equal("...xxx..", Follows("hrrsssss", "10011111", "22222222"), "the host's ran for two frames and turned, its player's for one and did not");
            T.Equal("..xxxx..", Follows("hsssssss", "11111111", "22111111"), "the push was never seen here, and the player's wizard has turned");
            T.Equal("...........", Follows("hssssssssss", "11111111111", "22222222222"), "nothing was pushed and nobody has turned");
            T.Equal("....", Follows("hrhs", "1011", "2222"), "a blow after the push: that one says where it looks");
            T.Equal("...", Follows("hrs", "100", "222"), "as long as the stick is pushed that counts");
        }

        // moments-random-fight 2026-12-30_17-05-15, 232.2 s. It is struck in frame 3 and freezes a frame later.
        [Test]
        private static void ABlowThatTurnsAWizardAsItComesToStandCounts()
        {
            string Goes(bool struck, string looks, string rest = "10011111")
            {
                var copy = new PressLook.ComesToStand();
                string states = "hrrsssss", said = "";
                for (int i = 0; i < states.Length; i++)
                {
                    if (struck && i == 4) copy.IsStruck(4 * Frame);
                    said += copy.Follows((byte)(looks[i] - '0'), rest[i] == '1', states[i] == 's', states[i] == 'r', i * Frame) ? 'x' : '.';
                }
                return said;
            }
            T.Equal("...xxx..", Goes(false, "22222222"), "no blow");
            T.Equal("...x....", Goes(true, "22222222"), "a blow: from then on it does not go by its player's any more");
            T.Equal("...x....", Goes(true, "22222111"), "nor by a turn from before the player heard of the blow");
        }

        [Test]
        private static void OnlyTheHostKnowsWhetherAnotherGuestsWizardLooksApartByRight()
        {
            T.Check(PressLook.IsRightHere(true, 1, 2, 0), "the host needs no news");
            T.Check(PressLook.IsRightHere(false, 0, 2, 4), "the host's wizard is its player's own; older news counts for nothing");
            T.Check(PressLook.IsRightHere(false, 2, 2, 2) && !PressLook.IsRightHere(false, 2, 2, 4) && !PressLook.IsRightHere(false, 2, 2, 0), "another guest's: with the host's news");
        }

        // Frost Surf turns by 0.15 of the stick in each step, and with that at rest by where the wizard looks, which is where it heads
        // (Player.UseFrostSurf). The player turns from the right to the top and lets go; the other screen hears of it a step later.
        [Test]
        private static void ASurfGoesOnWhereItsPlayerSawItGo()
        {
            int apart = 0, apartWhenTold = 0;
            for (int letGo = 1; letGo < 12; letGo++)
            {
                if (EndsApart(letGo, false) > 1.0) apart++;
                if (EndsApart(letGo, true) > 0.5) apartWhenTold++;
            }
            T.Check(apart > 0, "by itself each screen can end another way");
            T.Equal(0, apartWhenTold, "told");
        }

        private sealed class Surf
        {
            public double X = 1.0, Y;
            public byte Looks => Math.Abs(X) >= Math.Abs(Y) ? (byte)2 : (byte)1; // 1 up, 2 right

            public void Step(bool stick, byte look)
            {
                double x = stick || look == 1 ? 0.0 : 1.0, y = stick || look == 1 ? 1.0 : 0.0;
                X += 0.15 * x;
                Y += 0.15 * y;
                double length = Math.Sqrt(X * X + Y * Y);
                X /= length;
                Y /= length;
            }
        }

        // In radians, half a second after the stick was let go.
        private static double EndsApart(int letGo, bool told)
        {
            Surf own = new Surf(), copy = new Surf();
            for (int step = 0; step < letGo + 25; step++)
            {
                byte said = own.Looks;
                own.Step(step < letGo, own.Looks);
                bool walks = step < letGo + 1; // the other screen
                byte faces = PressLook.Of(false, 0, said);
                copy.Step(walks, told && PressLook.Counts(faces) ? faces : copy.Looks);
            }
            return Math.Abs(Math.Atan2(own.Y, own.X) - Math.Atan2(copy.Y, copy.X));
        }
    }
}
