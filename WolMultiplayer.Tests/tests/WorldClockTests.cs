// Network/WorldClock.cs: whether the world stands and which time it is in it, on the host's screen and on a guest's.
using System;
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WorldClockTests
    {
        [Test]
        private static void TheClockStandsWithTheWorldAndGoesOnFromThere()
        {
            WorldClock host = new WorldClock(), guest = new WorldClock();
            T.Equal(500L, host.At(500), "at first it is the host's own");
            host.Set(true, true, 1000000);
            T.Equal(1000000L, host.At(1090000), "it stands");
            guest.Hear(host.Word());
            T.Check(guest.Stands && guest.HostsOwn, "a friend who comes in a minute and a half later stands too");
            T.Equal(1000000L, guest.At(1095000), "at the host's moment");
            host.Set(true, false, 1096000);
            T.Check(host.Stands && !host.HostsOwn && host.At(1097000) == 1000000L, "another reason to stand moves nothing");
            host.Set(false, false, 1100000);
            guest.Hear(host.Word());
            T.Check(!guest.Stands && !guest.HostsOwn, "nothing holds it");
            foreach (var screen in new[] { host, guest }) T.Equal(1000250L, screen.At(1100250), "a quarter of a second after the pause, none of it is lost");
            host.Set(true, false, 1200000);
            host.Set(false, false, 1230000);
            T.Equal(1100001L, host.At(1230001), "two pauses");
            var later = new WorldClock();
            later.Hear(host.Word());
            T.Equal(1100001L, later.At(1230001), "and who comes in after them knows of both");
        }

        [Test]
        private static void OnlyAWholeWordIsTaken()
        {
            foreach (var bad in new[] { new byte[] { WorldClock.World, 1 }, new byte[] { 0, 1, 0, 0, 0, 0 }, new byte[0] })
            {
                bool refused = false;
                try { new WorldClock().Hear(bad); }
                catch (InvalidDataException) { refused = true; }
                T.Check(refused, "refused: " + BitConverter.ToString(bad));
            }
            var before = new WorldClock();
            before.Set(true, false, -70000);
            var there = new WorldClock();
            there.Hear(before.Word());
            T.Equal(-70000L, there.At(0), "a clock below zero");
        }

        // The spell book strikes a pose only when it has breathed out, and breathes no more in a pause. With a clock that went on, a pause left the next moment too early for some
        // screens and not for others (pause-sync-3p 2026-12-30_10-57-34, 34.3 s).
        [Test]
        private static void APauseLeavesTheBookTimeToBreathe()
        {
            for (int start = 0; start < 6000; start += 250)
            {
                var clock = new WorldClock();
                var book = SharedMoments.OfTheBook();
                long struck = -1;
                int breathed = SharedMoments.BookBreathMs + SharedMoments.BookPoseMs, poses = 0;
                for (long now = 600000; now < 660000; now += 16)
                {
                    if (now >= 612000 + start && !clock.Stands && now < 618500 + start) clock.Set(true, false, now);
                    if (now >= 618500 + start && clock.Stands) clock.Set(false, false, now);
                    if (clock.Stands) continue;
                    breathed += 16;
                    if (!book.IsDue(clock.At(now), out _)) continue;
                    T.Check(breathed >= SharedMoments.BookBreathMs + SharedMoments.BookPoseMs, $"pause from {start}: only {breathed} ms after the last one");
                    book.Done(clock.At(now));
                    if (struck >= 0) poses++;
                    struck = now;
                    breathed = 0;
                }
                T.Check(poses >= 7, $"pause from {start}: {poses} poses");
            }
        }

        // Who comes into a standing world goes on with the pose that the host's is in.
        [Test]
        private static void APoseThatIsUnderWayGoesOnFromWhereItIs()
        {
            SharedMoments host = SharedMoments.OfTheBook(), guest = SharedMoments.OfTheBook();
            long moment = host.MomentOf(120);
            T.Check(host.IsDue(moment + 5, out int dice), "it is due");
            foreach (int after in new[] { 5, 220, 1500, 4000 })
            {
                guest.GoOn(moment + after, out int seed, out int since);
                T.Check(seed == dice && since == after, $"after {after} ms: the same dice, {since} ms on");
                T.Check(!guest.IsDue(moment + after, out _), "and it does not begin anew");
                T.Check(guest.IsDue(host.MomentOf(121), out _), "the next one comes");
            }
        }

        // A round of versus whose countdown stood with the world.
        [Test]
        private static void TheCountdownOfARoundStandsWithTheWorld()
        {
            var ago = typeof(VersusRound).GetProperty("BegunAgo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            int now = (int)(NetManager.LocalClockMs + NetManager.HostClockOffsetMs);
            try
            {
                PauseSync.StoodAtMs = now;
                VersusRound.GuestReceive(new VersusNews { Kind = VersusNewsKind.Running, HostMs = now - 1500, Round = 1 });
                T.Check(Math.Abs((float)ago.GetValue(null)! - 1.5f) < 0.01f, "it stands at a second and a half");
            }
            finally
            {
                PauseSync.StoodAtMs = 0;
                VersusRound.GuestReceive(new VersusNews { Kind = VersusNewsKind.Running, HostMs = 0, Round = 0 });
            }
        }
    }
}
