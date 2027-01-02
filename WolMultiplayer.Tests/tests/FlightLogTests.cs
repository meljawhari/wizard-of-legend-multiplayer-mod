// Network/FlightLog.cs and ReboundWire.cs
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FlightLogTests
    {
        private const int EnemyA = 0x4001, EnemyB = 0x4002;
        private static readonly byte East = Heading.Of(1f, 0f), North = Heading.Of(0f, 1f), NearlyEast = Heading.Of(1f, 0.15f);

        private static Rebound Turn(float x, float y, byte way = 0) => new Rebound { Flight = 9, Target = Rebound.Nobody, X = x, Y = y, Way = way };
        private static Rebound At(int nth, int enemy, byte way) =>
            new Rebound { Flight = 9, Nth = (byte)nth, Target = Rebound.Enemy, EnemyId = (ushort)enemy, X = 3f, Way = way };
        private static Rebound Wall(int nth, float x, float y, byte way) =>
            new Rebound { Flight = 9, Nth = (byte)nth, Target = Rebound.Nobody, EnemyId = 3, X = x, Y = y, Way = way };
        private static int Whom(int enemy) => At(1, enemy, 0).Whom;

        private static FlightFix Told(FlightLog log, Rebound turn) => log.Told(turn, out _, out _);

        // spells-lightning 2026-12-29_22-27-16, 241.4 s: a dart that touched a knight on the guest only flies on as if it had not.
        [Test]
        private static void ADartIsWhereItWouldBeWithoutThatTouch()
        {
            T.Equal(2.6f, (float)System.Math.Round(FlightLog.FlownSince(26f, 10f, 10.4f, 10.1f), 3), "a tenth of a second on");
            T.Equal(10.4f, (float)System.Math.Round(FlightLog.FlownSince(26f, 10f, 10.4f, 11f), 3), "no further than its time");
            T.Equal(0f, FlightLog.FlownSince(26f, 10f, 9f, 11f), "never back");
            var log = new FlightLog();
            log.EndedAt(1f, 2f);
            log.EndedAt(3f, 4f);
            T.Equal(1f, log.End![0], "the first end counts");
        }

        // spells-lightning 2026-12-30_13-36-15, 252.4 s: a friend's dart whose touch was refused waits for the host's word when its time is up. Until that word, and only then.
        [Test]
        private static void ADartThatWentBackAwaitsTheHostsWord()
        {
            var log = new FlightLog();
            log.Touched(1, 5, 1, 0.1f);
            T.Check(!log.Lost, "its touch may still count");
            T.Check(log.IsRefused(0.2f) && log.Lost, "refused, and nothing heard since");
            T.Equal(FlightFix.Touch, Told(log, new Rebound { Nth = 1, Target = Rebound.Enemy, EnemyId = 5, Way = 1 }), "the host's touched that one after all");
            T.Check(!log.Lost, "it goes by the host's word again");
            log.WentBack = 1;
            log.IsBack(28f, true);
            log.IsBack(40f, false);
            T.Check(log.SpeedBack == 28f && log.WallsBack, "the first time counts");
        }

        // The splash of a shot that the host's word turns lies on the wall that turned the host's.
        [Test]
        private static void TheWallIsWhereAShotTurned()
        {
            void Wall(string what, float cameX, float cameY, float wentX, float wentY, float x, float y)
            {
                FlightLog.TowardsWall(cameX, cameY, wentX, wentY, out float isX, out float isY);
                T.Check(Math.Abs(isX - x) < 0.01f && Math.Abs(isY - y) < 0.01f, $"{what}: {isX}, {isY}");
            }
            Wall("straight down and back", 0f, -1f, 0f, 1f, 0f, -1f);
            Wall("along a wall on the right", 0.6f, 0.8f, -0.6f, 0.8f, 1f, 0f);
            Wall("it flies that way already", 0f, 1f, 0f, 1f, 0f, -1f);
            Wall("it stood still", 0f, 0f, 1f, 0f, -1f, 0f);
        }

        // spells-lightning 2026-12-27 22-42-31, 237.1 s: the spear was put at the knight by the word, and touched it 6 ms later.
        [Test]
        private static void TheOneOfTheHostsWordIsNotTouchedAgain()
        {
            var log = new FlightLog();
            T.Check(!log.IsDone(Whom(EnemyA)), "nobody yet");
            T.Equal(FlightFix.Touch, Told(log, At(1, EnemyA, East)), "the word is first");
            T.Check(log.IsDone(Whom(EnemyA)) && !log.IsDone(Whom(EnemyB)), "only that one");
            T.Equal(FlightFix.None, Told(log, At(1, EnemyA, East)), "the same word again");
            T.Check(log.IsDone(Whom(EnemyA)), "changes nothing");
            log.Touched(2, Whom(EnemyB), East, 5f);
            T.Check(!log.IsDone(Whom(EnemyA)) && !log.IsDone(Whom(EnemyB)), "it can come back to the first");
            T.Equal(FlightFix.None, Told(log, At(2, EnemyB, East)), "the word about an own touch");
            T.Check(!log.IsDone(Whom(EnemyB)), "asks for nothing");
            T.Equal(FlightFix.Touch, Told(log, At(3, EnemyA, East)), "the host's came back");
            T.Check(log.IsDone(Whom(EnemyA)), "by the word again");
            T.Equal(FlightFix.Touch, Told(log, At(4, EnemyA, East)), "and touched it twice: the word says so");
        }

        // rebound 2026-12-27 23-14-48, 186.4 s: the guest's shot was over after five touches, before the host's word about the second.
        [Test]
        private static void AWordThatComesAfterTheEndConfirmsOnlyWhatWasDone()
        {
            var log = new FlightLog();
            Told(log, At(1, EnemyA, East));
            log.Touched(2, Whom(EnemyB), East, 5f);
            log.Touched(3, Whom(EnemyA), East, 5f);
            log.Touched(4, Whom(EnemyB), East, 5f);
            log.ToldAfterwards(At(2, EnemyB, East));
            log.ToldAfterwards(At(3, EnemyB, East));
            log.ToldAfterwards(At(5, EnemyA, East));
            log.ToldAfterwards(Wall(4, 1f, 1f, East));
            log.ToldAfterwards(Turn(1f, 1f));
            T.Check(log.IsRefused(5.1f), "the third was another one, and nobody spoke of the fourth");
            T.Check(log.Whom.SequenceEqual(new[] { Whom(EnemyA), Whom(EnemyB) }), "what the host's did and this one did not is not made up");
        }

        // rebound 2026-12-27 23-51-12, 188.29 to 188.33 s: the water shot went to and fro between two knights that stood close together, three times in 43 ms.
        [Test]
        private static void TheSameOneIsNotTouchedAgainAtOnce()
        {
            var log = new FlightLog();
            log.Struck(Whom(EnemyA), 0.177f);
            log.Struck(Whom(EnemyB), 0.286f);
            T.Check(!log.IsTooSoon(Whom(EnemyA), 0.309f), "0.13 s after");
            log.Struck(Whom(EnemyA), 0.309f);
            T.Check(log.IsTooSoon(Whom(EnemyB), 0.320f) && log.IsTooSoon(Whom(EnemyA), 0.329f), "11 and 20 ms");
            T.Check(!log.IsTooSoon(Whom(EnemyB), 0.4f) && !log.IsTooSoon(3, 0.329f), "later, and somebody else");
        }

        // spells-lightning 2026-12-28_08-04-12, 97.2 s: the touch had just been marked, so the spark of that very touch was refused as one too soon.
        [Test]
        private static void ATouchHasItsSpark()
        {
            var log = new FlightLog();
            T.Check(!log.SparksFor(Whom(EnemyA)), "nobody yet");
            log.Touched(1, Whom(EnemyA), East, 5f);
            log.Struck(Whom(EnemyA), 1f);
            T.Check(log.IsTooSoon(Whom(EnemyA), 1f), "it counts as touched by the time the game calls the spark");
            T.Check(!log.SparksFor(Whom(EnemyB)) && log.SparksFor(Whom(EnemyA)), "the spark is for the one it touched");
            T.Check(!log.SparksFor(Whom(EnemyA)), "once");
            Told(log, At(1, EnemyA, East));
            Told(log, At(2, EnemyB, East));
            T.Check(!log.SparksFor(Whom(EnemyB)), "a touch by the word has sparked already, and its own body's right after is none");
            log.Touched(3, Whom(EnemyA), East, 5f);
            Told(log, At(3, EnemyB, East));
            T.Check(!log.SparksFor(Whom(EnemyA)), "and none for a touch that the word took back");
        }

        // rebound 2026-12-27 23-51-12, 225.2 s: the splinter touched one that the host's did not, and was gone when the host's touched the next.
        [Test]
        private static void AShotWhoseWordIsLateWaitsForTheNext()
        {
            var log = new FlightLog();
            T.Check(!log.HasToWait(9f), "nothing asked yet");
            log.Touched(1, Whom(EnemyA), East, 5f, 4.6f);
            T.Check(!log.HasToWait(4.6f) && log.HasToWait(4.7f), "the word should be here");
            T.Equal(FlightFix.None, Told(log, At(1, EnemyA, East)), "it was only late");
            T.Check(!log.HasToWait(4.8f) && log.MostAhead == 0, "and all is well");

            log.Touched(2, Whom(EnemyB), East, 6f, 5.6f);
            log.Touched(3, Whom(EnemyA), East, 6.1f, 5.7f);
            T.Check(log.IsRefused(6.05f) && log.FirstRefused == 2, "no word: back to before the second");
            T.Check(log.Whom.SequenceEqual(new[] { Whom(EnemyA) }) && !log.IsRefused(7f), "what followed goes with it");
            T.Check(log.HasToWait(7f) && log.MostAhead == 2, "two blows that the host does not have, and no more by itself");
            T.Equal(FlightFix.Touch, Told(log, At(2, EnemyA, East)), "the host's next touch");
            T.Check(!log.HasToWait(7f), "it goes on");
        }

        // rebound 2026-12-28_09-20-17: the guest's fifth and last touch was the wrong knight. It was over, and the word about the host's fifth came to nothing.
        [Test]
        private static void TheLastTouchIsTheEndOnlyIfTheHostSaysSo()
        {
            FlightLog AfterTheLast(byte way)
            {
                var log = new FlightLog();
                Told(log, At(4, EnemyA, East));
                log.Touched(5, Whom(EnemyB), way, 5f);
                T.Check(log.Waits, "it rests");
                return log;
            }
            var other = AfterTheLast(East);
            var fix = Told(other, At(5, EnemyA, North));
            T.Check(fix == FlightFix.Touch && FlightLog.Wakes(fix, false), "the host's touched another one: it does so too");
            T.Check(other.Whom.SequenceEqual(new[] { Whom(EnemyA), Whom(EnemyA) }) && !other.Waits, "and that is the end");
            foreach (byte way in new[] { East, North })
            {
                var same = AfterTheLast(way);
                T.Check(!FlightLog.Wakes(Told(same, At(5, EnemyB, East)), false) && !same.Waits, "the same one: it ends, whichever way it looked");
            }
            var wall = AfterTheLast(East);
            fix = Told(wall, Wall(1, 9f, 0f, North));
            T.Check(FlightLog.Wakes(fix, true) && !wall.Waits, "the host's flew on to a wall");
            var silent = AfterTheLast(East);
            T.Check(silent.IsRefused(5.1f) && silent.FirstRefused == 5 && !silent.Waits, "no word: it goes back to before that touch");
        }

        [Test]
        private static void BlowsWithoutTheHostAreCountedBetweenItsWords()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyB), East, 5f);
            Told(log, At(1, EnemyA, East));
            T.Equal(1, log.MostAhead, "another one");
            log.Touched(2, Whom(EnemyB), East, 5f);
            Told(log, Wall(1, 9f, 0f, North));
            T.Equal(1, log.MostAhead, "one more, after a word");
            log.Touched(2, Whom(EnemyB), East, 5f);
            log.Touched(3, Whom(EnemyA), East, 5f);
            Told(log, At(2, EnemyB, East));
            Told(log, At(3, EnemyA, East));
            T.Equal(1, log.MostAhead, "those that the host has are none");
        }

        // The numbers of spells-water 15-05-27, 53.6 s: the host's touched a knight, the guest's flew past it.
        [Test]
        private static void ABoomerangThatFliesOnHereTurnsWhereTheHostsDid()
        {
            var log = new FlightLog();
            T.Equal(FlightFix.Turn, Told(log, Turn(5.04f, 36.87f)), "still on its way out");
            T.Check(log.Turn![0] == 5.04f && log.Turn[1] == 36.87f, "it turned there");
            T.Equal(FlightFix.None, Told(log, Turn(5.04f, 36.87f)), "once");
        }

        // And of spells-lightning 13-16-53, 171.8 s: a frame of 70 ms on the host.
        [Test]
        private static void ABoomerangThatTurnedElsewhereIsMovedByTheDifference()
        {
            var log = new FlightLog();
            log.Turned(3.75f, 38.9f, 0);
            T.Equal(FlightFix.Shift, log.Told(Turn(5.75f, 38.9f), out float dx, out float dy), "two units further out");
            T.Check(dx == 2f && dy == 0f, $"by {dx}, {dy}");
            T.Check(log.Turn![0] == 5.75f, "the host's place counts");
        }

        [Test]
        private static void AFrameMoreOrLessChangesNothing()
        {
            var log = new FlightLog();
            log.Turned(3.75f, 38.9f, 0);
            T.Equal(FlightFix.None, Told(log, Turn(4.4f, 38.9f)), "0.65 units");
            T.Check(!log.IsRefused(1000f), "a boomerang always comes back: nothing to refuse");
        }

        // spells-lightning 2026-12-28_08-04-12, 56.7 s: at x 12.55 on the guest, 12.15 on the host.
        [Test]
        private static void AShockBoomerangIsMovedByLessThanAStrike()
        {
            foreach (bool beats in new[] { false, true })
            {
                var log = new FlightLog();
                if (beats) log.NearTurn = FlightLog.NearBeats;
                log.Turned(12.55f, 38.9f, 0);
                T.Equal(beats ? FlightFix.Shift : FlightFix.None, log.Told(Turn(12.15f, 38.9f), out float dx, out _), "beats " + beats);
                T.Check(Math.Abs(dx + 0.4f) < 0.001f, "by that much");
                T.Equal(FlightFix.None, Told(log, Turn(12f, 38.9f)), "less than a frame of its flight");
            }
        }

        [Test]
        private static void AShotThatMissedGoesOnFromWhomTheHostsTouched()
        {
            var log = new FlightLog();
            T.Equal(FlightFix.Touch, Told(log, At(1, EnemyA, East)), "missed here");
            T.Equal(FlightFix.Touch, Told(log, At(2, EnemyB, North)), "and the next");
            T.Check(log.Whom.SequenceEqual(new[] { Whom(EnemyA), Whom(EnemyB) }), "both, in order");
        }

        [Test]
        private static void TheSameTouchIsLeftAlone()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            T.Equal(FlightFix.None, Told(log, At(1, EnemyA, NearlyEast)), "the same one, nearly the same way");
            T.Check(!log.IsRefused(6f), "the host has said so");
        }

        [Test]
        private static void TheHostSaysWhichTargetIsNext()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            T.Equal(FlightFix.Steer, Told(log, At(1, EnemyA, North)), "another way on");

            log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            log.Touched(2, Whom(EnemyB), East, 6f);
            T.Equal(FlightFix.None, Told(log, At(1, EnemyA, North)), "it is past the next one: the word about that one decides");
            T.Equal(FlightFix.Touch, Told(log, At(2, EnemyA, North)), "and that was another");
        }

        [Test]
        private static void AWrongTouchTakesTheLaterOnesWithIt()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyB), East, 5f);
            log.Touched(2, Whom(EnemyA), East, 5f);
            T.Equal(FlightFix.Touch, Told(log, At(1, EnemyA, North)), "another one first");
            T.Check(log.Whom.SequenceEqual(new[] { Whom(EnemyA) }), "what came after is forgotten");
            T.Check(!log.IsRefused(6f), "and not waited for");
        }

        [Test]
        private static void ATouchTheHostNeverHadIsRefusedOnce()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            T.Check(!log.IsRefused(5f), "in time");
            T.Check(log.IsRefused(5.1f), "too late");
            T.Check(log.Whom.Length == 0 && !log.IsRefused(6f), "once");

            log = new FlightLog();
            log.Turned(1f, 1f, East, 5f);
            T.Check(log.IsRefused(5.1f) && log.Turn == null, "an arrow that went on here only");
        }

        // The water shot counts walls too, and one screen can have counted one more.
        [Test]
        private static void AWordAboutALaterTouchCoversTheEarlierOnes()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            Told(log, At(2, EnemyA, East));
            T.Check(!log.IsRefused(6f), "the first is no longer waited for");
        }

        // The numbers of rebound 15-59-53, 147.4 s: the icicle that the host's bounced off was gone here.
        [Test]
        private static void AShotThatFlewPastAWallBouncesWhereTheHostsDid()
        {
            var log = new FlightLog();
            T.Equal(FlightFix.Bounce, Told(log, Wall(1, -7f, 29.75f, North)), "still on its way");
            log.Bounced(-1f, 39f, East);
            T.Equal(FlightFix.None, Told(log, Wall(2, -1f, 39f, East)), "the next one is number 2 on both");

            log = new FlightLog();
            log.Bounced(-6.78f, 28.81f + 2f, East);
            log.Bounced(-11.7f, 34.68f, East);
            T.Equal(FlightFix.Bounce, Told(log, Wall(1, -7f, 29.75f, North)), "off the wall behind");
            T.Check(log.Bounces.Length == 1 && log.Bounces[0][0] == -7f, "the one after it is forgotten");
        }

        [Test]
        private static void TheSameBounceIsLeftAlone()
        {
            var log = new FlightLog();
            log.Bounced(-7f, 29.75f, East);
            T.Equal(FlightFix.None, Told(log, Wall(1, -7.2f, 29.9f, NearlyEast)), "nearly the same");
            T.Equal(FlightFix.Steer, Told(log, Wall(1, -7.2f, 29.9f, North)), "another way on");
            log.Bounced(2f, 2f, East);
            T.Equal(FlightFix.None, Told(log, Wall(1, -7.2f, 29.9f, East)), "it has bounced again: that word decides");
            T.Check(log.Whom.Length == 0, "a wall is nobody");
        }

        // moments-1 2026-12-28_13-24-09, volley.begin+20.release.host: 12 to 14 degrees off at the enemy, three units off at the wall.
        [Test]
        private static void AShotThatIsThrownBackGoesTheHostsWayExactly()
        {
            byte Way(double degrees) => Heading.Of((float)Math.Cos(degrees * Math.PI / 180), (float)Math.Sin(degrees * Math.PI / 180));
            foreach (var (off, reflects, fix) in new[] { (13, true, FlightFix.Steer), (13, false, FlightFix.None), (1, true, FlightFix.None), (40, false, FlightFix.Steer) })
            {
                var log = new FlightLog { Reflects = reflects };
                log.Touched(1, Whom(EnemyA), Way(90), 5f);
                T.Equal(fix, Told(log, At(1, EnemyA, Way(90 + off))), $"at an enemy, {off} degrees, {reflects}");
                log.Bounced(2f, 2f, Way(20));
                T.Equal(fix, Told(log, Wall(1, 2f, 2f, Way(20 + off))), $"at a wall, {off} degrees, {reflects}");
            }

            foreach (var (off, rolled, fix) in new[] { (10, true, FlightFix.Steer), (10, false, FlightFix.None), (1, true, FlightFix.None) }) // a dart that found nobody to go on to, and one that did
            {
                var log = new FlightLog { Rolled = rolled };
                log.Touched(1, Whom(EnemyA), Way(180), 5f);
                T.Equal(fix, Told(log, At(1, EnemyA, Way(180 + off))), $"a dart, {off} degrees, {rolled}");
                log.Bounced(2f, 2f, Way(20));
                T.Equal(fix, Told(log, Wall(1, 2f, 2f, Way(20 + off))), $"a dart off an icicle, {off} degrees, {rolled}");
            }

            var later = new FlightLog { Reflects = true };
            later.Touched(1, Whom(EnemyA), Way(90), 5f);
            later.Bounced(2f, 2f, Way(20));
            T.Equal(FlightFix.None, Told(later, At(1, EnemyA, Way(103))), "it has bounced since");
            later.Touched(2, Whom(EnemyB), Way(0), 5f);
            T.Equal(FlightFix.None, Told(later, Wall(1, 2f, 2f, Way(33))), "it has struck since");
            T.Check(later.Whom.SequenceEqual(new[] { Whom(EnemyA), Whom(EnemyB) }), "and that blow stays");
        }

        // spells-versus-water-host 2027-01-02_09-35-23, 197.97 s: the host's came off the wall at (16.22, -11.37), the guest's at (17.10, -11.40), both the same way to two steps of it on the wire.
        // It flew on 0.75 units beside the host's line, into a block that the host's flew past.
        [Test]
        private static void AShotThatBouncedBesideTheHostsFliesOnAlongTheHostsLine()
        {
            byte way = Heading.Of(-0.546f, -0.837f), own = Heading.Of(-0.51f, -0.86f);
            foreach (var (thrownBack, rolled, fix) in new[] { (true, false, FlightFix.Steer), (false, true, FlightFix.Steer), (false, false, FlightFix.None) })
            {
                var log = new FlightLog { Reflects = thrownBack, Rolled = rolled };
                log.Bounced(17.10f, -11.40f, own);
                T.Equal(fix, Told(log, Wall(1, 16.22f, -11.37f, way)), $"0.75 units beside, thrown back {thrownBack}, rolled {rolled}");
                if (fix == FlightFix.Steer) T.Check(log.BouncedX == 17.10f && log.BouncedY == -11.40f, "what it has flown since counts from its own wall");
            }

            var along = new FlightLog { Reflects = true };
            along.Bounced(16.22f - 0.8f * 0.546f, -11.37f - 0.8f * 0.837f, way);
            T.Equal(FlightFix.None, Told(along, Wall(1, 16.22f, -11.37f, way)), "further along the same line: a later picture, nothing to put right");

            var near = new FlightLog { Reflects = true };
            near.Bounced(16.42f, -11.37f, way);
            T.Equal(FlightFix.None, Told(near, Wall(1, 16.22f, -11.37f, way)), "0.17 units beside: as the two screens always are");

            var struck = new FlightLog { Reflects = true };
            struck.Bounced(17.10f, -11.40f, way);
            struck.Touched(1, Whom(EnemyA), Heading.Of(1f, 0f), 5f);
            T.Equal(FlightFix.None, Told(struck, Wall(1, 16.22f, -11.37f, way)), "it has struck somebody since: that blow stays");

            var further = new FlightLog { Reflects = true };
            further.Bounced(17.10f, -11.40f, way);
            further.Bounced(14.63f, -15.79f, Heading.Of(0f, 1f));
            T.Equal(FlightFix.None, Told(further, Wall(1, 16.22f, -11.37f, way)), "it has bounced since: the next word puts it right");
        }

        // The numbers of rebound 17-35-31, 185.5 s: the host's touched an icicle and went for the next knight, half a unit in front of
        // the wall that the guest's bounced off.
        [Test]
        private static void AShotThatWentOnFromACrateIsSteeredWhereTheHostsWent()
        {
            byte toTheKnight = Heading.Of(5.9f, 9.5f), offTheWall = Heading.Of(-4.75f, 5.4f);
            var log = new FlightLog();
            Told(log, At(1, EnemyA, East));
            Told(log, At(2, EnemyB, East));
            log.Bounced(-6.95f, 29.27f, offTheWall);
            log.Touched(4, Whom(EnemyA), North, 5f);
            T.Equal(FlightFix.Steer, Told(log, Wall(1, -6.82f, 29.84f, toTheKnight)), "nearly the same place, another way");
            T.Check(log.Whom.SequenceEqual(new[] { Whom(EnemyA), Whom(EnemyB) }), "whom it touched on the wrong way does not count");
            T.Check(!log.IsRefused(6f), "and does not end it");
            T.Equal(FlightFix.Touch, Told(log, At(4, EnemyB, North)), "the host's next touch follows");
        }

        [Test]
        private static void ABounceElsewhereTakesTheTouchesBesideThePathWithIt()
        {
            var log = new FlightLog();
            Told(log, At(1, EnemyA, East));
            log.Touched(2, Whom(EnemyB), North, 5f);
            T.Equal(FlightFix.Bounce, Told(log, Wall(1, 9f, 0f, North)), "the host's flew on to the wall");
            T.Check(log.Whom.SequenceEqual(new[] { Whom(EnemyA) }) && !log.IsRefused(6f), "it flies on, and only the host's touch counts");
        }

        [Test]
        private static void AMissedTouchTakesTheBouncesAfterItWithIt()
        {
            var log = new FlightLog();
            log.Bounced(-7f, 0f, East);
            Told(log, Wall(1, -7f, 0f, East));
            log.Bounced(7f, 0f, North);
            T.Equal(FlightFix.Touch, Told(log, At(2, EnemyA, North)), "it flew past");
            T.Check(log.Bounces.Length == 1, "the wall behind does not count");
        }

        [Test]
        private static void AnArrowTurnsWithItsWay()
        {
            var log = new FlightLog();
            log.Turned(3f, 0f, East, 5f);
            T.Equal(FlightFix.Steer, Told(log, Turn(3.2f, 0f, North)), "the same place, another target");
            T.Equal(FlightFix.None, Told(log, Turn(3.2f, 0f, North)), "and now the same");
            T.Check(!log.IsRefused(6f), "the host's went on too");
        }

        // Asked in every frame for every flight of a floor.
        [Test]
        private static void AFlightThatWaitsForNothingCostsNothing()
        {
            var told = new FlightLog();
            told.Touched(1, Whom(EnemyA), East, 5f);
            Told(told, At(1, EnemyA, East));
            told.IsRefused(6f); // it was due once
            var waits = new FlightLog();
            waits.Touched(1, Whom(EnemyA), East, 50f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) if (told.IsRefused(7f) || waits.IsRefused(7f)) throw new InvalidOperationException("refused");
            T.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "bytes in 1000 frames");
        }

        [Test]
        private static void EachTouchHasItsOwnTime()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            log.Turned(1f, 1f, East, 7f);
            log.Touched(2, Whom(EnemyB), East, 6f);
            Told(log, At(1, EnemyA, East));
            T.Check(!log.IsRefused(5.5f), "the first has its word");
            T.Check(log.IsRefused(6.5f) && log.FirstRefused == 2 && !log.IsRefused(6.6f), "the second");
            T.Check(log.IsRefused(7.5f) && log.FirstRefused == 0 && log.Turn == null && !log.IsRefused(100f), "the turn");
        }

        // spells-lightning 2026-12-30_06-52-24, 152.8 s: both splinters touched the same knight, the host's went home from it, the guest's on to another one and out of the room.
        [Test]
        private static void ASplinterGoesHomeWhereTheHostsDoes()
        {
            var log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            T.Equal(FlightFix.Steer, Told(log, At(1, EnemyA, 0)), "the host's went home");
            log = new FlightLog();
            log.Touched(1, Whom(EnemyA), 0, 5f);
            T.Equal(FlightFix.Steer, Told(log, At(1, EnemyA, East)), "the host's went on");
            log = new FlightLog();
            log.Touched(1, Whom(EnemyA), 0, 5f);
            T.Equal(FlightFix.None, Told(log, At(1, EnemyA, 0)), "both went home");
            log = new FlightLog();
            log.Bounced(1f, 1f, East);
            T.Equal(FlightFix.Steer, Told(log, Wall(1, 1f, 1f, 0)), "from a crate");
            log = new FlightLog();
            log.Touched(1, Whom(EnemyA), East, 5f);
            log.Touched(2, Whom(EnemyB), North, 5f);
            T.Equal(FlightFix.None, Told(log, At(1, EnemyA, 0)), "it has touched another one since: that one is refused in time");
            T.Check(log.IsRefused(6f) && log.FirstRefused == 2, "and then it goes back");
        }

        // rebound-2 2026-12-30_08-25-10, 119.3 s: a touch that the host's did not have, and half a second of flight out of the room.
        [Test]
        private static void ASplinterKnowsWhichTouchHasNoWordYet()
        {
            var log = new FlightLog();
            T.Equal(0, log.FirstLate(9f), "nothing asked yet");
            log.Touched(1, Whom(EnemyA), East, 5f, 4.6f);
            log.Touched(2, Whom(EnemyB), East, 5.1f, 4.7f);
            T.Equal(0, log.FirstLate(4.5f), "the words are not due");
            T.Equal(1, log.FirstLate(4.8f), "the first of them");
            Told(log, At(1, EnemyA, East));
            T.Equal(2, log.FirstLate(4.8f), "now the second");
            Told(log, At(2, EnemyB, East));
            T.Equal(0, log.FirstLate(9f), "all is told: it is on its way again");
            log.Touched(3, Whom(EnemyA), East, 9.5f, 9.1f);
            T.Check(log.IsRefused(9.6f) && log.FirstLate(9.6f) == 0, "refused: nothing is late any more");
        }

        [Test]
        private static void TheLastTouchOfTheHostsCanComeWhenTheGuestsIsOver()
        {
            var log = new FlightLog();
            Told(log, At(1, EnemyA, East));
            log.ToldAfterwards(At(1, EnemyA, East));
            T.Equal(0, log.After.Count, "it has that one");
            log.ToldAfterwards(At(3, EnemyB, East));
            T.Equal(0, log.After.Count, "one between was never told");
            log.ToldAfterwards(At(2, EnemyB, East));
            T.Check(log.After.SequenceEqual(new[] { Whom(EnemyB) }), "the host's last");
            T.Check(AutoTest.ReboundPlan.SameTouches("5,6", "5,6", "") && AutoTest.ReboundPlan.SameTouches("5,6", "5", "6") && AutoTest.ReboundPlan.SameTouches("5", "", "5"), "the same");
            T.Check(!AutoTest.ReboundPlan.SameTouches("5,6", "5", ""), "no word came");
            T.Check(!AutoTest.ReboundPlan.SameTouches("5,6", "6", "6") && !AutoTest.ReboundPlan.SameTouches("5,6,7", "5", "6,7"), "another one, or more than the last");
        }

        // rebound-1 2026-12-31_19-49-16, 111.6 s: four contacts are allowed, the host's made five in all, the last two of them in one step.
        [Test]
        private static void ADartThatMetTwoAtOnceWithItsLastContact()
        {
            bool Same(string host, string guest, string after, int hostMet, int guestMet, int most = 4) => AutoTest.ReboundPlan.MetTwoAtOnce(host, guest, after, hostMet, guestMet, most);
            T.Check(Same("8,8", "8", "8", 5, 4), "as recorded");
            T.Check(Same("8", "", "8", 5, 4), "the only one");
            T.Check(!Same("8,8", "8", "", 5, 4), "no word came");
            T.Check(!Same("8,8", "8", "8", 4, 4), "the host's made no more than it may: the guest's met what the host's did not");
            T.Check(!Same("8,8", "8", "8", 5, 3), "the guest's had one left: it had to wait for the word");
            T.Check(!Same("8,8", "8", "9", 5, 4) && !Same("8,9", "9", "9", 5, 4), "another one");
            T.Check(!Same("8,8,9", "8", "8,9", 6, 4), "two are missing");
            T.Check(!Same("8", "", "8", 1, 0, 0), "one that ended elsewhere");

            FlightLog Over(int contacts)
            {
                var log = new FlightLog();
                log.EndedAt(3f, 46f, contacts, 4);
                return log;
            }
            foreach (byte nth in new byte[] { 4, 5 })
            {
                var log = Over(4);
                log.ToldAfterwards(At(nth, EnemyB, East));
                T.Check(log.AfterItsLast.SequenceEqual(new[] { Whom(EnemyB) }), "the word of contact " + nth);
            }
            var earlier = Over(4);
            earlier.ToldAfterwards(At(3, EnemyB, East));
            var hadOneLeft = Over(3);
            hadOneLeft.ToldAfterwards(At(4, EnemyB, East));
            T.Check(earlier.AfterItsLast.Count == 0 && hadOneLeft.AfterItsLast.Count == 0, "the word of an earlier contact, and a dart that had one left");
        }

        [Test]
        private static void ReboundsAreChecked()
        {
            foreach (var good in new[] { Turn(1f, -2f), Turn(1f, 2f, East), At(255, EnemyA, North), new Rebound { Flight = -7, Nth = 1, Target = 3 }, new Rebound { Flight = -7, Nth = 2, Target = 3, X = 0.5f, Y = -8.28f }, Wall(2, 1f, 1f, North), Wall(2, 1f, 1f, 0), At(2, EnemyA, 0),
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.Leap, X = 142.25f, Y = -273f },
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.Throw, X = 23.65f, Y = -30.14f },
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.Stop, X = 7.66f, Y = 48.07f }, Rebound.Bursts(3, 6.13f, 47.06f),
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.Gone, X = 4.51f, Y = 2.71f },
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.Spark, X = 7.66f, Y = 29.5f },
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.LastWall, X = 39.8f, Y = -23.27f },
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.EndedHere, X = 17.33f, Y = -31.06f },
                new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.AtWall, X = 12.2f, Y = 38.9f }, new Rebound { Flight = 3, Target = Rebound.Nobody, EnemyId = Rebound.AtWall, X = 10.71f, Y = 38.77f, Way = East },
                Rebound.OfAxe(3, AxeSays.HeldInFlight, -6.26f, 47.99f), Rebound.OfAxe(3, AxeSays.Free, 1f, 2f), Rebound.Stands(3, true, 23.44f, -31.54f), Rebound.Stands(3, false, 23.57f, -31.61f),
                Rebound.HopsOn(4, 252f, -213.5f, 0f, -1f), Rebound.Lands(4, 1, false, 263f, -271.5f), Rebound.Lands(4, Rebound.MostLandings, true, 1f, 2f),
                new Rebound { Flight = 5, Target = 2, X = 3f, Y = 4f }, new Rebound { Flight = 5, Target = Rebound.Enemy, X = 3f, Y = 4f },
                new Rebound { Flight = 5, Target = Rebound.Enemy, X = 3f, Y = 4f, Way = Rebound.Wall }, new Rebound { Flight = 5, Target = Rebound.Enemy, EnemyId = 0x4007, X = 3f, Y = 4f } })
                T.Equal(good, ReboundWire.Read(ReboundWire.Write(good)), "nth " + good.Nth);
            void Refused(Rebound wrong, string what) => T.Throws<InvalidDataException>(() => ReboundWire.Read(ReboundWire.Write(wrong)), what);
            Refused(new Rebound { Target = Rebound.Nobody }, "no flight");
            Refused(new Rebound { Flight = 1, Nth = 1, Target = 4 }, "wizard 4");
            Refused(new Rebound { Flight = 1, Nth = 1, Target = Rebound.Nobody, EnemyId = 256, Way = East }, "a bounce after 256 others");
            T.Check(new Rebound { Flight = 5, Target = 0 }.IsEnd && new Rebound { Flight = 5, Target = Rebound.Enemy }.IsEnd && !Turn(1f, 1f).IsEnd && !At(1, 1, East).IsEnd && !Wall(1, 1f, 1f, East).IsEnd, "a shot that ended at a wizard");
            Refused(new Rebound { Flight = 1, Target = 1, EnemyId = 4 }, "it ended at a wizard and an enemy");
            Refused(new Rebound { Flight = 1, Target = 1, Way = East }, "it ended and flies on");
            Refused(new Rebound { Flight = 1, Target = 1, Way = Rebound.Wall }, "it ended at a wizard and a wall");
            Refused(new Rebound { Flight = 1, Target = Rebound.Enemy, Way = Rebound.Wall + 1 }, "it ended at a thing and flies on");
            // The enemies that stand in the scene have the numbers from 1 on, which mean something else where a flight is over at nobody.
            for (ushort id = 1; id <= Rebound.Row + 1; id++)
            {
                var at = ReboundWire.Read(ReboundWire.Write(new Rebound { Flight = 1, Target = Rebound.Enemy, EnemyId = id }));
                T.Check(at.IsEnd && at.EnemyId == id && !(at.IsLeap || at.IsThrow || at.IsLanding || at.IsGone || at.IsSpark || at.IsAtWall || at.IsLastWall || at.IsStop || at.IsNotThrown || at.IsEndedHere || at.IsRoom || at.IsAxe || at.IsRow), "it ended at enemy " + id + " and that is all");
                Refused(new Rebound { Flight = 1, Target = Rebound.Enemy, EnemyId = id, Way = Rebound.Wall }, "it ended at a wall, and enemy " + id);
            }
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, X = float.NaN }, "no place");
            Refused(Rebound.OfAxe(1, AxeSays.Nothing, 1f, 1f), "nothing of an axe");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Axe, Way = (byte)AxeSays.Free + 1 }, "an unknown word of an axe");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Spark, Way = East }, "only a spark, and it bounced");
            T.Check(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Spark }.IsSpark && !Turn(1f, 1f).IsSpark && !Wall(5, 1f, 1f, East).IsSpark, "only a spark is one");
            T.Check(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.AtWall }.IsAtWall && !Turn(1f, 1f).IsAtWall && !Wall(6, 1f, 1f, East).IsAtWall && !new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Spark }.IsAtWall, "only a wall is one");
            var row = Rebound.HopsOn(4, 252f, -213.5f, 0f, -1f);
            Heading.Read(row.Way, out float wayX, out float wayY);
            T.Check(row.IsRow && !row.IsLanding && !row.IsEnd && !RailWord.Is(row) && !Rebound.Lands(4, 1, false, 1f, 1f).IsRow && !Wall(Rebound.Row, 1f, 1f, East).IsRow, "only a block that is thrown begins a row");
            T.Check(Math.Abs(wayX) < 0.02f && wayY < -0.99f, "the row goes down");
            Refused(Rebound.HopsOn(4, 252f, -213.5f, 0f, 0f), "a row that goes nowhere");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Row + 1 }, "neither a turn nor a leap nor a landing nor a throw nor a burst nor a wall nor a stop nor an empty place");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.EndedHere, Way = East }, "it ended there and flies on");
            T.Check(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.EndedHere }.IsEndedHere && !Turn(1f, 1f).IsEndedHere && !Wall(11, 1f, 1f, East).IsEndedHere, "only an end at nobody is one");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.LastWall, Way = East }, "its flight was over and it flies on");
            T.Check(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.LastWall }.IsLastWall && !Turn(1f, 1f).IsLastWall && !Wall(7, 1f, 1f, East).IsLastWall, "only the last wall is one");
            var stop = new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Stop, X = 2f, Y = 3f };
            T.Check(stop.IsStop && !stop.IsThrow && !stop.IsLanding && !stop.IsAtWall && !stop.IsEnd && !new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Throw }.IsStop && !Wall(8, 1f, 1f, East).IsStop, "only a stop is one");
            T.Equal(stop, ReboundWire.Read(ReboundWire.Write(stop)), "a stop comes as it was sent");
            T.Check(!stop.IsBurst && Rebound.Bursts(1, 2f, 3f).IsBurst && Rebound.Bursts(1, 2f, 3f).IsStop && !Rebound.Stands(1, true, 1f, 1f).IsBurst && !Turn(1f, 1f).IsBurst, "where it went off is not where it comes down");
            var none = new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.NotThrown };
            T.Check(none.IsNotThrown && !none.IsStop && !none.IsEnd && !stop.IsNotThrown && !Wall(9, 1f, 1f, East).IsNotThrown, "only an empty place is one");
            T.Equal(none, ReboundWire.Read(ReboundWire.Write(none)), "an empty place comes as it was sent");
            none.Way = East;
            Refused(none, "it was not thrown and flies on");
            stop.Way = 2; // 1: it went off there
            Refused(stop, "it comes down and flies on");
            T.Check(Rebound.Stands(1, true, 1f, 1f).IsRoom && Rebound.Stands(1, true, 1f, 1f).HadRoom && !Rebound.Stands(1, false, 1f, 1f).HadRoom, "whether a chaos shot has room");
            T.Check(!Rebound.Stands(1, true, 1f, 1f).IsEnd && !Rebound.Stands(1, true, 1f, 1f).IsLastWall && !Turn(1f, 1f).IsRoom && !Wall(10, 1f, 1f, East).IsRoom, "nothing else says so");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Room, Way = 2 }, "neither room nor none");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Gone, Way = East }, "it burst and flies on");
            T.Check(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Gone }.IsGone && !Turn(1f, 1f).IsGone && !Wall(4, 1f, 1f, East).IsGone, "only a burst is one");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Gone, Way = Rebound.Wall }, "it burst and ended at a wall inside a thing");
            T.Check(!new Rebound { Flight = 5, Target = Rebound.Enemy, Way = Rebound.Wall }.IsGone && !new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Gone }.IsEnd, "neither is the other");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Landing }, "a landing without its number");
            var last = Rebound.Lands(4, 9, true, 1f, 2f);
            T.Check(last.IsLanding && last.IsLastLanding && last.NthLanding == 9 && !Rebound.Lands(4, 9, false, 1f, 2f).IsLastLanding, "which landing, and whether it was the last");
            T.Check(!last.IsLeap && !last.IsEnd && !last.IsBounce && !Turn(1f, 1f).IsLanding && !At(1, 2, East).IsLanding && !Wall(1, 1f, 1f, East).IsLanding, "nothing else is a landing");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Leap, Way = East }, "a leap with a heading");
            Refused(new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Throw, Way = East }, "a throw with a heading");
            var thrown = new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Throw };
            T.Check(thrown.IsThrow && !thrown.IsLeap && !thrown.IsLanding && !thrown.IsEnd && !thrown.IsBounce, "a throw is nothing else");
            T.Check(!new Rebound { Flight = 1, Target = Rebound.Nobody, EnemyId = Rebound.Leap }.IsThrow && !last.IsThrow && !Turn(1f, 1f).IsThrow && !At(1, 3, East).IsThrow, "and nothing else is one");
            T.Check(!Turn(1f, 1f).IsLeap && !At(1, 1, East).IsLeap && !Wall(1, 1f, 1f, East).IsLeap, "the others are none, also when they touched enemy 1");
            T.Throws<InvalidDataException>(() => ReboundWire.Read(ReboundWire.Write(Turn(1f, 1f)).Concat(new byte[1]).ToArray()), "extra byte");
        }
    }
}
