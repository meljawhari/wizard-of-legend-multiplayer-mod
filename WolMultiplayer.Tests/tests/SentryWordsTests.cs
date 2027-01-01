// Network/SentryWords.cs: a guest's Air Sentry shoots and ends as the host's did.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SentryWordsTests
    {
        private static Rebound Shot(int held, byte at) => new Rebound { Flight = 7, Nth = (byte)held, Target = at, X = 1f, Y = 2f, Way = SentryWords.Shoots };
        private static Rebound Boulder(byte way) => new Rebound { Flight = 7, Nth = 9, Target = Rebound.Nobody, EnemyId = way, X = 1f, Y = 2f, Way = SentryWords.Shoots };
        private static Rebound End(int left) => new Rebound { Flight = 7, Nth = (byte)left, Target = Rebound.Nobody, X = 1f, Y = 2f, Way = SentryWords.Over };

        [Test]
        private static void ItShootsOnlyWhatTheHostsShot()
        {
            var words = new SentryWords();
            T.Check(!words.Any && words.Ends < 0, "without a word nothing happens");
            words.Hear(Shot(11, 1)); // the second of one look came first
            words.Hear(Shot(12, 0));
            var due = words.Take();
            T.Check(due.Count == 2 && due[0].Target == 0 && due[1].Target == 1, "each from the orb that the host's took");
            T.Check(!words.Any && words.Take().Count == 0, "once");
        }

        [Test]
        private static void TheEndComesAfterEveryShot()
        {
            var words = new SentryWords();
            words.Hear(End(3));
            words.Hear(Shot(4, 0));
            T.Check(words.Ends < 0, "a shot is still due");
            words.Take();
            T.Equal(3, words.Ends, "then the rest flies in all directions");
            var empty = new SentryWords();
            empty.Hear(End(0));
            T.Equal(0, empty.Ends, "one that has shot them all is over too");
        }

        // The orbs circle the sentry at 0.75 and turn fast, so on two screens one can be anywhere on that circle. The sentry flies 7.4 units a second.
        [Test]
        private static void AnArrowLeavesFromTheHostsPlaceWhereverTheOrbIsHere()
        {
            const double Circle = 0.75, Speed = 7.4;
            foreach (double ahead in new[] { 0.0, 0.05, 0.1, 0.2, 0.29 })
                for (int host = 0; host < 360; host += 15)
                    for (int here = 0; here < 360; here += 15)
                    {
                        double x = Speed * ahead + Circle * (System.Math.Cos(here * System.Math.PI / 180) - System.Math.Cos(host * System.Math.PI / 180));
                        double y = Circle * (System.Math.Sin(here * System.Math.PI / 180) - System.Math.Sin(host * System.Math.PI / 180));
                        T.Check(SentryWords.IsOfThatOrb((float)System.Math.Sqrt(x * x + y * y)), $"{ahead} s ahead, at {here} degrees and the host's at {host}");
                    }
            T.Check(!SentryWords.IsOfThatOrb(5f), "a sentry somewhere else keeps its orbs");
        }

        [Test]
        private static void ItsWordsGoOverTheWire()
        {
            foreach (var word in new[] { Shot(15, 3), Shot(1, Rebound.Nobody), Boulder(1), Boulder(255), End(12), End(0) })
            {
                T.Equal(word, ReboundWire.Read(ReboundWire.Write(word)), $"{word.Nth} held, way {word.Way}");
                T.Check(!word.IsGone && !word.IsLanding && !word.IsLeap && !word.IsThrow, "nothing else's word");
            }
        }
    }
}
