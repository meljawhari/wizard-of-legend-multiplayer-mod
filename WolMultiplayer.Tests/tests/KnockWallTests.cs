using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // The flying walls of the earth boss. Without the game: what goes over the wire, and when a guest shows it.
    internal static class KnockWallTests
    {
        private static bool HasWay(WallEvent what) => new KnockWall { What = what }.HasWay;

        private static KnockWall News(WallEvent what, float age, float sincePunch = 0f) => new KnockWall
        {
            What = what, Enemy = 0x4001, Number = 4, Age = age, SincePunch = sincePunch, X = 1.5f, Y = -2f,
            DirX = HasWay(what) ? 3f : 0f, DirY = HasWay(what) ? -4f : 0f,
            Category = what == WallEvent.Struck ? "Player2" : null,
            Damage = what == WallEvent.Struck ? 12 : 0, Force = what == WallEvent.Struck ? 100f : 0f, Dust = what == WallEvent.Broken
        };

        [Test]
        private static void TheNewsIsChecked()
        {
            foreach (var what in new[] { WallEvent.Struck, WallEvent.Met, WallEvent.Bursts, WallEvent.Broken, WallEvent.Course })
            {
                byte[] good = KnockWallWire.Write(News(what, 0.9f));
                T.Equal(News(what, 0.9f), KnockWallWire.Read(good), what.ToString());
                T.Throws<InvalidDataException>(() => KnockWallWire.Read(good.Concat(new byte[1]).ToArray()), $"{what}, extra byte");
                T.Throws<EndOfStreamException>(() => KnockWallWire.Read(good.Take(good.Length - 1).ToArray()), $"{what}, cut short");
            }
            void Refused(KnockWall wrong, string what) => T.Throws<InvalidDataException>(() => KnockWallWire.Read(KnockWallWire.Write(wrong)), what);
            Refused(new KnockWall { What = WallEvent.Course + 1 }, "an unknown event");
            Refused(new KnockWall { What = WallEvent.Bursts, Y = float.NaN }, "no place");
            Refused(new KnockWall { What = WallEvent.Met, DirX = float.PositiveInfinity }, "a speed without end");
            Refused(new KnockWall { Category = new string('x', 41) }, "a name without end");
        }

        // playthrough-rush 2026-12-27_20-50-56, 181.5 s: the host's boss punched at 0.86 s, a wizard struck one wall 0.03 s later, and
        // the word was on the guest's screen 0.02 s before its own boss punched. The punch then sent the wall off with the others.
        [Test]
        private static void ABlowWaitsForThePunch()
        {
            var story = new WallStory();
            story.Add(News(WallEvent.Struck, 0.89f, 0.03f));
            T.Check(!story.Next(0.84f, null, out _), "before the punch");
            T.Check(!story.Next(0.88f, 0.02f, out _), "just after it, but the host's flew longer");
            T.Check(!story.Next(0.90f, null, out _), "a slower boss: not before he has punched");
            T.Check(story.Next(0.90f, 0.03f, out var news) && news.What == WallEvent.Struck, "now");
            T.Check(!story.Next(5f, 4f, out _), "once");
        }

        // attack-meets 2026-12-28_04-33-27, 395.4 s: struck in the very frame of the punch, at 1.007 s of the host's wave. The guest's boss
        // punched at 0.988 s, and for a frame the wall flew on, into the guest's own wizard.
        [Test]
        private static void AWallFliesAsLongAsTheHostsHowEverOldItsWaveIs()
        {
            var story = new WallStory();
            story.Add(News(WallEvent.Struck, 1.007f, 0f));
            T.Check(story.Next(0.988f, 0f, out _), "in the frame of the punch");
            story.Add(News(WallEvent.Met, 1.1f, 0.1f));
            T.Check(!story.Next(1.12f, 0.08f, out _), "a boss who punches late");
            T.Check(story.Next(1.14f, 0.1f, out _), "a touch too");
        }

        [Test]
        private static void ABossWhoDoesNotPunchHoldsNothing()
        {
            var story = new WallStory();
            story.Add(News(WallEvent.Met, 1f));
            story.Add(News(WallEvent.Bursts, 1.5f));
            T.Check(!story.Next(1f + WallStory.LateSec - 0.01f, null, out _), "he can still punch");
            T.Check(story.Next(1f + WallStory.LateSec, null, out var first) && first.What == WallEvent.Met, "he will not any more");
            T.Check(!story.Next(1.49f, null, out _), "its end has its own time");
            T.Check(story.Next(1.5f, null, out var last) && last.What == WallEvent.Bursts, "walls end without a punch too");
        }

        // playthrough-loop 2026-12-29_21-47-35, 1992 s: on the host the wall at (1.49, 41.52) flew on to the left, on the guest up and to the left.
        [Test]
        private static void TheHostSaysHowAWallFliesOnAfterItGlancedOff()
        {
            T.Check(WallCourse.IsDue(0f, 0f, 20f, 0f, 0f), "it has just been punched");
            T.Check(!WallCourse.IsDue(20f, 0f, 19f, 1f, 0.05f), "it flies as before");
            T.Check(WallCourse.IsDue(20f, 0f, 19f, 5f, 0.02f), "it glanced off something");
            T.Check(WallCourse.IsDue(20f, 0f, 15f, 0f, 0.1f), "now and then all the same: the guest's may have glanced off");
            T.Check(WallCourse.IsDue(20f, 0f, 0.1f, 0f, 0.02f) && !WallCourse.IsDue(0.1f, 0f, 0f, 0.1f, 5f), "that it lies still is said once");
        }

        [Test]
        private static void AGuestsWallIsPutRightOnlyIfItFliesOtherwise()
        {
            var news = new KnockWall { What = WallEvent.Course, X = 2f, Y = 1f, DirX = 10f, DirY = 0f };
            WallCourse.Now(news, 0.02f, out float x, out float y);
            T.Check(System.Math.Abs(x - 2.2f) < 1e-4f && y == 1f, "the word is a frame old");
            WallCourse.Now(news, 3f, out x, out _);
            T.Check(x == 3f, "a late one does not carry it through the room");
            T.Check(!WallCourse.Differs(2.3f, 1f, 9f, 0.5f, 2.2f, 1f, 10f, 0f), "as good as the host's");
            T.Check(WallCourse.Differs(2.9f, 1f, 10f, 0f, 2.2f, 1f, 10f, 0f), "elsewhere");
            T.Check(WallCourse.Differs(2.2f, 1f, -5f, 9f, 2.2f, 1f, 10f, 0f), "another way");
        }

        [Test]
        private static void ACourseWaitsLikeABlowUntilTheWallHasFlownAsLong()
        {
            var story = new WallStory();
            story.Add(News(WallEvent.Course, 1f, 0.1f));
            T.Check(!story.Next(1.05f, 0.05f, out _), "too soon");
            T.Check(story.Next(1.05f, 0.1f, out var news) && news.What == WallEvent.Course, "now");
        }

        // Blows can use up its health while it still stands in its row.
        [Test]
        private static void AWallCanBreakBeforeThePunch()
        {
            var story = new WallStory();
            story.Add(News(WallEvent.Broken, 0.6f));
            T.Check(!story.Next(0.59f, null, out _), "not yet");
            T.Check(story.Next(0.6f, null, out var news) && news.What == WallEvent.Broken, "it does not wait for the punch");
        }

        [Test]
        private static void NewsOfANewWaveIsNotForTheOneBefore()
        {
            T.Check(WallStory.CanBeOf(0.8f, 0.9f) && WallStory.CanBeOf(1.0f, 0.9f), "a guest who is a little behind or ahead");
            T.Check(WallStory.CanBeOf(1.8f, 0.9f), "a message that was lost and sent again");
            T.Check(!WallStory.CanBeOf(2f, 0.9f), "the last moment of the wave before");
        }

        // A long line, or a long frame: all at once, in the order in which it happened.
        [Test]
        private static void LateNewsComesAtOnceAndInOrder()
        {
            var story = new WallStory();
            foreach (var what in new[] { WallEvent.Struck, WallEvent.Met, WallEvent.Bursts }) story.Add(News(what, 1f + 0.1f * (int)what));
            foreach (var what in new[] { WallEvent.Struck, WallEvent.Met, WallEvent.Bursts })
                T.Check(story.Next(1.9f, 0.9f, out var news) && news.What == what, what.ToString());
        }
    }
}
