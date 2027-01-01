using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShotAimsTests
    {
        // The five great tornadoes: moments-random-refused 2026-12-28_15-34-31, 30.5 s.
        [Test]
        private static void EachStepOfASignatureGoesTheWayItsPlayerSaw()
        {
            var told = new ToldShots();
            bool Knows(int step, int now, Vector2 way) => told.OfStep(step, now, out var its) && its.x == way.x && its.y == way.y;
            told.Hear(1, Left, 900); // a volley before
            T.Check(!told.OfStep(1, 1000, out _), "no word of a step yet");
            told.Hear(ToldShots.WordOfStep(1), Right, 1000);
            told.Hear(ToldShots.WordOfStep(2), Left, 1100);
            T.Check(Knows(1, 1110, Right) && Knows(2, 1110, Left) && !told.OfStep(3, 1110, out _), "each its own");
            told.Hear(ToldShots.WordOfStep(4), Right, 1200);
            T.Check(Knows(3, 1210, Right), "the word of the third was lost: that of the next");
            for (int step = 1; step <= ToldShots.MostSteps; step++)
            {
                told.Hear(ToldShots.WordOfStep(step), step % 2 == 0 ? Left : Right, 2000 + step * 60);
                T.Check(Knows(step, 2010 + step * 60, step % 2 == 0 ? Left : Right), $"step {step} of Earth Cascade");
            }
            T.Check(!told.OfStep(ToldShots.MostSteps, 4000, out _) && !told.OfStep(1, 4000, out _), "the next cast does not take those of the one before");
            T.Check(ToldShots.WordOfStep(ToldShots.MostSteps) < OwnBeats.Mark, "no beat and no swing");
            told.Hear(0, Left, 4100);
            told.Hear(1, Left, 4110);
            T.Check(told.Awaits(2, 4120) && told.Of(1, 4120, out _), "a volley afterwards is as ever");
        }

        // Hammer Throw, twice in a row: step-ways 2026-12-29_03-31-33, 170.9 s. The last word of a cast can be the first of the next, whatever number of steps it had.
        [Test]
        private static void TheSameStepOfTheNextCastIsNews()
        {
            foreach (bool named in new[] { false, true }) // a cast from a held button is named, one from a press begins with 0 (VolleyShots.CastBegins)
                for (int steps = 1; steps <= ToldShots.MostSteps; steps++)
                {
                    var told = new ToldShots();
                    byte word = ToldShots.WordOfStep(steps);
                    told.Hear(word, Left, 1000);
                    told.Hear(word, Right, 1010);
                    T.Check(told.OfStep(steps, 1020, out var way) && way.x < 0f, "said again in the same cast it is not");
                    if (named) told.HearCast();
                    else told.Hear(0, Left, 1500);
                    T.Check(!told.OfStep(steps, 2000, out _), "the next cast waits for its own");
                    told.Hear(word, Right, 2010);
                    T.Check(told.OfStep(steps, 2020, out way) && way.x > 0f, $"step {steps} of the next cast");
                }
            for (int word = 0; word <= 255; word++)
                T.Equal(word > ToldShots.Steps && word <= ToldShots.Steps + ToldShots.MostSteps, ToldShots.IsStep((byte)word), $"word {word}");
        }

        private const byte Full = SkillCharges.Full;
        private static readonly Vector2 Left = new Vector2(-1f, 0f), Right = new Vector2(1f, 0f);

        private static byte[] Counts(byte count)
        {
            var counts = SkillCharges.NewCounts();
            counts[2] = count;
            return counts;
        }

        private static void Goes(ShotAims aims, byte count, float now, Vector2 expected, string what)
        {
            T.Check(aims.Of(2, count, now, out var aim), what + ": known");
            T.Equal(expected.x, aim.x, what);
        }

        // The player turns after the second of three shots (seen in fault-lossy-5-versus), and the copy fires late.
        [Test]
        private static void ALateCopyShootsWhereTheHostsWizardShot()
        {
            var aims = new ShotAims();
            aims.Hear(Counts(3), 90, 9.9f);
            aims.Arrived(100, Left);
            aims.Hear(Counts(2), 100, 10f);
            aims.Arrived(106, Left);
            aims.Hear(Counts(1), 106, 10.1f);
            aims.Arrived(107, Right);
            Goes(aims, 2, 10.13f, Left, "second shot");
            T.Check(!aims.Of(2, 1, 10.13f, out _), "third shot: the host has not told of it");
            aims.Arrived(112, Right);
            aims.Hear(Counts(0), 112, 10.2f);
            Goes(aims, 1, 10.23f, Right, "third shot");
            T.Check(!aims.Of(2, 0, 10.23f, out _), "no charge, no shot");
            T.Check(!aims.Of(3, 1, 10.23f, out _), "another arcana");
        }

        // versus-duel-3p 2026-12-27_12-06-10, 22.2 s: the player turned to another foe just after the host's second shot. The news
        // of the shot left after that turn had arrived, and named its input.
        [Test]
        private static void ATurnBetweenTheShotAndTheNewsDoesNotCount()
        {
            var shots = new LastShot();
            shots.Note(Counts(7), 99);
            shots.Note(Counts(6), 100); // the shot
            shots.Note(Counts(6), 101); // the turn, a frame later; now the news goes out
            T.Equal((ushort)100, shots.Input, "the input of the shot");
            var aims = new ShotAims();
            aims.Hear(Counts(7), 90, 9.9f);
            aims.Arrived(100, Left);
            aims.Arrived(101, Right);
            aims.Hear(Counts(6), shots.Input, 10f);
            Goes(aims, 7, 10.02f, Left, "the copy");
            shots.Note(Counts(7), 130);
            T.Equal((ushort)100, shots.Input, "a charge that comes back is no shot");
            shots.Note(Counts(5), 65535);
            shots.Note(Counts(4), 0);
            T.Equal((ushort)0, shots.Input, "the number wraps");
        }

        [Test]
        private static void FromAllCharges()
        {
            var aims = new ShotAims();
            aims.Arrived(5, Left);
            aims.Hear(Counts(7), 5, 1f);
            aims.Arrived(6, Right);
            Goes(aims, Full, 1.05f, Left, "all charges");
        }

        [Test]
        private static void LostNewsAndLostInputs()
        {
            var aims = new ShotAims();
            aims.Hear(Counts(4), 1, 0.9f);
            aims.Arrived(65535, Left); // the next one is 0, and that is lost
            aims.Arrived(1, Right);
            aims.Hear(Counts(2), 0, 1f); // two shots in one news
            Goes(aims, 4, 1.05f, Left, "first of two");
            Goes(aims, 3, 1.05f, Left, "second of two");
        }

        [Test]
        private static void AnEarlierVolleyDoesNotCount()
        {
            var aims = new ShotAims();
            aims.Hear(Counts(3), 1, 0.9f);
            aims.Arrived(10, Left);
            aims.Hear(Counts(2), 10, 1f);
            T.Check(!aims.Of(2, 3, 1.01f + ShotAims.FreshSec, out _), "too old");
            aims.Hear(Counts(3), 12, 1.2f);
            T.Check(!aims.Of(2, 3, 1.25f, out _), "the charge came back");
        }

        [Test]
        private static void OnlyWhatIsStillRemembered()
        {
            var aims = new ShotAims();
            aims.Hear(Counts(3), 1, 0.9f);
            aims.Hear(Counts(2), 10, 1f);
            T.Check(!aims.Of(2, 3, 1.01f, out _), "no input yet");
            for (ushort seq = 11; seq < 200; seq++) aims.Arrived(seq, Right);
            T.Check(!aims.Of(2, 3, 1.02f, out _), "only newer ones");
        }

        // playthrough-loop 2026-12-27_15-05-05, 68.1 s: the player turned in the 20 ms between the own third arc and the host's.
        [Test]
        private static void AShotGoesTheWayItWentOnItsPlayersScreen()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 50 }) // the clock wraps
            {
                int At(int ms) => unchecked(start + ms);
                var told = new ToldShots();
                T.Check(!told.Of(0, At(0), out _) && !told.Of(2, At(0), out _), "nothing yet");
                told.Hear(2, Left, At(0));
                told.Hear(3, Right, At(100));
                told.Hear(3, Left, At(120));
                T.Check(told.Of(3, At(130), out var way) && way.x == 1f, "the third, as first told");
                T.Check(told.Of(2, At(130), out way) && way.x == -1f, "the second, for a wizard that is late");
                T.Check(!told.Of(4, At(130), out _), "the fourth is not told yet");
                told.Hear(0, Left, At(200));
                told.Hear(1, Left, At(700));
                T.Check(!told.Of(3, At(700), out _), "one of the volley before");
                told.Hear(3, Left, At(900));
                T.Check(told.Of(3, At(910), out way) && way.x == -1f, "the third of the next volley");
                told.Hear(11, Right, At(920));
                T.Check(!told.Of(3, At(930), out _) && told.Of(11, At(930), out _), "the place is used again");
            }
        }

        // playthrough-earth 2026-12-28_11-56-16, 1054.3 s: a kill began the slow motion between the two arcs of a volley, and the host's wizard fired
        // the second 0.67 s after its player had. It looked up, its player's left.
        [Test]
        private static void TheNewestWordWaitsForACopyThatIsFarBehind()
        {
            var told = new ToldShots();
            told.Hear(2, Left, 1000);
            T.Check(told.Of(2, 1000 + 2 * ToldShots.FreshMs, out var way) && way.x < 0f, "still the last shot that its player fired");
            told.Hear(0, Right, 3000);
            T.Check(!told.Of(2, 3000, out _), "the next volley has begun: that word is old");
        }

        // relics-10 2026-12-27_23-04-49, 64.8 s: the host's volley was cut short after five arcs, and the guest's copy of it fired a sixth.
        [Test]
        private static void AShotThatItsPlayerHasNotFiredYetIsAwaited()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 50 })
            {
                int At(int ms) => unchecked(start + ms);
                var told = new ToldShots();
                T.Check(!told.Awaits(1, At(0)) && told.Awaits(2, At(0)) && !told.Awaits(3, At(0)), "no word yet: the second shot waits for it");
                told.Hear(1, Left, At(0));
                T.Check(!told.Awaits(1, At(1)) && told.Awaits(2, At(1)), "the second");
                T.Check(told.Awaits(3, At(1)), "the word of the second is late or lost: the third waits for its own");
                told.Hear(3, Left, At(200));
                T.Check(!told.Awaits(2, At(210)) && !told.Awaits(3, At(210)), "a copy that is late does not wait");
                T.Check(told.Awaits(4, At(210)) && !told.Awaits(4, At(200 + ToldShots.FreshMs)), "the fourth, but not of an old volley");
                told.Hear(0, Left, At(300));
                T.Check(!told.Awaits(4, At(310)) && !told.Awaits(1, At(310)) && told.Awaits(2, At(310)), "the next volley begins");
            }
        }

        // A volley from a held button is named as a cast until its first shot. The volley before it had one shot only, or several.
        [Test]
        private static void AVolleyFromAHeldButtonAfterAnother()
        {
            foreach (byte before in new byte[] { 1, 2, 5 })
            {
                var told = new ToldShots();
                told.Hear(before, Left, 1000);
                T.Check(!told.Awaits(2, 1010) || before == 1, "the old volley");
                told.HearCast();
                T.Check(told.Of(before, 1020, out var way) && way.x < 0f, "a copy that is still in the old volley");
                T.Equal(before != 2, told.Awaits(2, 1020), "the second shot is awaited unless it is here");
                told.Hear(1, Right, 1700);
                T.Check(told.Of(1, 1701, out way) && way.x > 0f, "the first shot is news");
                T.Check(told.Awaits(2, 1701), "the second of the new volley is awaited");
                told.Hear(1, Left, 1710);
                T.Check(told.Of(1, 1711, out way) && way.x > 0f, "said again it is not");
            }
        }

        // A late word: the shot is awaited until it is here, and then it goes the way that it says. A lost one: the shot after it
        // is still awaited, and what the lost word said is not made up.
        [Test]
        private static void ALateAndALostWordOfAShot()
        {
            var told = new ToldShots();
            told.Hear(0, Left, 1000);
            told.Hear(1, Left, 1100);
            T.Check(told.Awaits(2, 1240) && !told.Of(2, 1240, out _), "late: not here as the copy's shot is due");
            told.Hear(2, Right, 1280);
            T.Check(!told.Awaits(2, 1281) && told.Of(2, 1281, out var way) && way.x > 0f, "here: it goes as it says");
            // The word of the third is lost.
            T.Check(told.Awaits(4, 1450) && !told.Of(3, 1450, out _), "the fourth waits although the third was never told");
            told.Hear(4, Left, 1480);
            T.Check(!told.Awaits(4, 1481) && !told.Of(3, 1481, out _) && told.Of(4, 1481, out way) && way.x < 0f, "only the fourth");
        }
    }
}
