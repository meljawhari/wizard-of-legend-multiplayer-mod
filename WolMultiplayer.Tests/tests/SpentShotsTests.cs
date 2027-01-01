// Network/SpentShots.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SpentShotsTests
    {
        private const float Reach = 2f, Ago = 0.3f;

        [Test]
        private static void OneWithANumberIsTakenByIt()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 0.46f, 39f, 0f, 0f, 10f, "near", 78);
            spent.Add(0, 0.90f, 39f, 0f, 0f, 10f, "meant", 77);
            T.Equal("meant", spent.Take(0, 0.23f, 39f, 0.5f, 10.05f, Ago, 77)!, "not the nearer one");
            T.Check(spent.Take(0, 0.23f, 39f, 0.5f, 10.05f, Ago, 77) == null, "and no other");
            T.Equal("near", spent.Take(0, 0.23f, 39f, 0.5f, 10.05f, Ago)!, "a word without a number goes by the place");
        }

        [Test]
        private static void OfSeveralThatAreOverTheMarkPicks()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 7.5f, 38.9f, 1f, 0f, 10f, "near", mark: 41);
            spent.Add(0, 7.5f, 44f, 1f, 0f, 10f, "meant", mark: 42);
            T.Equal("meant", spent.Take(0, 7.5f, 38.9f, Reach, 10.05f, Ago, 42)!, "the number, not the place");
            T.Equal("near", spent.Take(0, 7.5f, 38.9f, Reach, 10.05f, Ago, 99)!, "a number that none has: by the place");
        }

        // spells-lightning 2026-12-27 22-42-31, 97.7 s: the word came some hundredths of a second after the flight.
        [Test]
        private static void OneThatEndedAMomentAgoIsFoundOnce()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 7.6f, 38.9f, 1f, 0f, 10f, "ball");
            T.Check(spent.Take(1, 7.5f, 38.9f, Reach, 10.05f, Ago) == null, "another wizard's");
            T.Equal("ball", spent.Take(0, 7.5f, 38.9f, Reach, 10.05f, Ago)!, "a tenth of a unit before its end");
            T.Check(spent.Take(0, 7.5f, 38.9f, Reach, 10.05f, Ago) == null, "each once");
        }

        [Test]
        private static void OneOfTheCastBeforeIsNot()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 7.6f, 38.9f, 1f, 0f, 10f, "ball");
            T.Check(spent.Take(0, 7.5f, 38.9f, Reach, 10.4f, Ago) == null, "too long ago");
        }

        [Test]
        private static void OfSeveralItIsTheOneThatFlewClosestPast()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 6f, 0f, 1f, 0f, 10f, "east");
            spent.Add(0, 0f, 6f, 0f, 1f, 10f, "north");
            spent.Add(0, 6f, 1f, 1f, 0f, 10f, "beside");
            T.Equal("east", spent.Take(0, 3f, 0.2f, Reach, 10f, Ago)!, "it had flown past the place, three units before its end");
            T.Equal("beside", spent.Take(0, 3f, 0.2f, Reach, 10f, Ago)!, "then the next");
            T.Check(spent.Take(0, 3f, 0.2f, Reach, 10f, Ago) == null, "the third flew another way");
            T.Check(spent.Take(0, 0f, 8.5f, Reach, 10f, Ago) == null, "it never came so far");
            T.Equal(1, spent.Count, "and is still there");
        }

        // arcana-meets 2026-12-28_10-32-38, 586.8 s: of the three arrows of Air Channel the first had ended, and the word about it went to
        // the third, which still flew 0.44 units beside. ArcanaMeets compares the two distances.
        [Test]
        private static void HowFarBesideThePlaceItFlew()
        {
            var spent = new SpentShots<string>();
            T.Equal(float.MaxValue, spent.Nearest(0, 0.9f, 38.46f, Reach, 10f, Ago), "none at all");
            spent.Add(0, 11.7f, 38.46f, 1f, 0f, 10f, "first");
            T.Check(spent.Nearest(0, 0.9f, 38.46f, Reach, 10.02f, Ago) < 0.01f, "it flew right through the host's place");
            T.Check(System.Math.Abs(spent.Nearest(0, 0.9f, 38.9f, Reach, 10.02f, Ago) - 0.44f) < 0.01f, "beside that of the third");
            T.Equal(float.MaxValue, spent.Nearest(0, 0.9f, 41f, Reach, 10.02f, Ago), "out of reach");
            T.Equal(float.MaxValue, spent.Nearest(0, 0.9f, 38.46f, Reach, 10.5f, Ago), "too long ago");
            T.Equal(1, spent.Count, "it stays");
        }

        // LateBursts asks this for the test, with whose and which kind in one number.
        [Test]
        private static void OneIsThereUntilItIsTaken()
        {
            var spent = new SpentShots<string>();
            spent.Add(4 * 23 + 1, 0f, 0f, 1f, 0f, 10f, "water");
            T.Check(spent.Has(4 * 23 + 1) && !spent.Has(4 * 23) && !spent.Has(4 * 17 + 1), "only this wizard's of this kind");
            T.Check(spent.Take(4 * 17 + 1, 0f, 0f, Reach, 10f, Ago) == null, "a boulder is no ball of water");
            T.Check(spent.Take(4 * 23 + 1, 0f, 0f, Reach, 10f, Ago) != null && !spent.Has(4 * 23 + 1), "taken");
        }

        // LateBursts asks for the test whether the one that a word means has ended.
        [Test]
        private static void OnlyTheOneThatIsMeantCounts()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 5f, 0f, 1f, 0f, 10f, "ball");
            T.Check(!spent.Has(0, 5f, 9f, Reach, 10f, Ago), "another one, far beside the place");
            T.Check(!spent.Has(0, 3f, 0f, Reach, 11f, Ago), "one that an earlier cast left");
            T.Check(spent.Has(0, 3f, 0f, Reach, 10f, Ago) && spent.Count == 1, "it flew past there, and it stays");
        }

        // arcana-meets-1 2026-12-29_00-20-55: the ball at the wall, whose number the word names, goes before the picture of it that is still there.
        [Test]
        private static void TheVeryOneIsKnownByItsNumber()
        {
            var spent = new SpentShots<string>();
            spent.Add(0, 12f, 0f, 1f, 0f, 10f, "ball", mark: 7);
            spent.Add(0, 12f, 0f, 1f, 0f, 10f, "without a number");
            T.Check(spent.HasMark(0, 10f, Ago, 7) && spent.Count == 2, "it is here, and stays");
            T.Check(!spent.HasMark(0, 10f, Ago, 8) && !spent.HasMark(1, 10f, Ago, 7), "another ball, another wizard");
            T.Check(!spent.HasMark(0, 10f, Ago, 0), "a word without a number means none of them");
            T.Check(!spent.HasMark(0, 11f, Ago, 7), "too long ago");
        }

        [Test]
        private static void ItKeepsNoMoreThanItNeeds()
        {
            var spent = new SpentShots<string>();
            for (int i = 0; i < 100; i++) spent.Add(0, i * 10f, 0f, 1f, 0f, 10f, "ball");
            T.Equal(32, spent.Count, "the last ones");
            T.Check(spent.Take(0, 990f, 0f, Reach, 10f, Ago) != null, "the newest is among them");
        }

        // Fifty rounds of versus in one arena, one shot in each. The next shot alone let go: the last ones kept their wizards.
        [Test]
        private static void NoRoundKeepsAShotOfTheRoundBefore()
        {
            var spent = new SpentShots<object>();
            for (int round = 0; round < 50; round++)
            {
                spent.Add(0, 0f, 0f, 1f, 0f, round * 60f, new object());
                spent.ForgetOld(round * 60f + 40f - 10f);
                T.Equal(0, spent.Count, "after round " + round);
            }
            spent.Add(0, 0f, 0f, 1f, 0f, 100f, new object());
            spent.ForgetOld(95f);
            T.Equal(1, spent.Count, "one that ended just now stays");
        }
    }
}
