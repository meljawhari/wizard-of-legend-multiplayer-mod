using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SkillChargesTests
    {
        private const byte Full = SkillCharges.Full;

        private static byte[] Bytes(byte[] counts)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            SkillCharges.Write(w, counts);
            w.Flush();
            return ms.ToArray();
        }

        [Test]
        private static void OnlyWhatIsNotFullIsSent()
        {
            foreach (var (counts, size) in new[] {
                (new[] { Full, Full, Full, Full, Full, Full }, 1),
                (new byte[] { Full, 0, 7, Full, Full, Full }, 3),
                (new byte[] { 0, 1, 2, 3, 4, 254 }, 7) })
            {
                var data = Bytes(counts);
                T.Equal(size, data.Length, "bytes");
                var read = new byte[SkillCharges.Slots];
                var ms = new MemoryStream(data);
                SkillCharges.Read(new BinaryReader(ms), read);
                T.Check(read.SequenceEqual(counts), "read back: " + string.Join(",", read));
                T.Equal((long)size, ms.Position, "everything read");
            }
        }

        [Test]
        private static void BadDataIsRefused()
        {
            foreach (var data in new[] { new byte[] { 64 }, new byte[] { 255, 1, 1, 1, 1, 1, 1, 1, 1 }, new byte[] { 3, 1 }, new byte[0] })
            {
                bool refused = false;
                try { SkillCharges.Read(new BinaryReader(new MemoryStream(data)), new byte[SkillCharges.Slots]); }
                catch (IOException) { refused = true; } // InvalidData- and EndOfStreamException
                catch (System.SystemException) { refused = true; }
                T.Check(refused, "accepted: " + string.Join(",", data));
            }
        }

        // relics-2 2026-12-27_13-59-49, 90.2 s: the magician's hat empowered a cast, the arcana could then hold 10 charges and
        // still had 8. The copy fired five pairs, the host's wizard four.
        [Test]
        private static void ACastThatIsEmpoweredBeginsWithTheChargesOfBefore()
        {
            var host = new SkillCharges();
            T.Equal(8, host.AtStart(0, Full, 8), "nothing known yet");
            host.NoteMost(0, 8, false);
            host.NoteMost(0, 10, true);
            T.Equal(8, host.AtStart(0, Full, 10), "empowered");
            T.Equal(6, host.AtStart(0, 6, 10), "not full");
            host.NoteMost(0, 10, false);
            T.Equal(10, host.AtStart(0, Full, 10), "a relic for good");
            T.Equal(8, host.AtStart(0, Full, 8), "the arcana was replaced, or the relic is gone");
        }

        // spells-air 2026-12-27_21-52-33, 101.1 s: the signature of ShootArrow takes 20 arrows as it begins. The host fired 20, the guest 7.
        [Test]
        private static void ASignatureThatFillsItselfKeepsItsCharges()
        {
            foreach (byte before in new byte[] { Full, 5 })
            {
                var host = new SkillCharges();
                host.NoteMost(0, 7, false);
                host.Hear(new byte[] { before, Full, Full, Full, Full, Full }, 9.98f);
                host.NoteMost(0, 20, true);
                T.Equal(20, host.AtCopysStart(0, 20, 20, true, 10f), "another wizard");
                T.Equal(20, host.AtStart(0, Full, 20, true), "the host has all of them while it casts");
                T.Equal(18, host.AtStart(0, 18, 20, true), "two are fired there");
                T.Equal(null, host.OwnCastCount(0, true, 20, before, 100, 99, true, 10f, true), "the own one, not met yet");
                T.Equal(null, host.OwnCastCount(0, true, 19, before, 100, 100, true, 10.1f, true), "met: it goes on as it is");
                T.Equal(null, host.OwnCastCount(0, false, 0, 0, 100, 120, false, 11f, true), "over");
                T.Equal(6, host.OwnCastCount(0, true, 7, 6, 130, 130, true, 20f), "the next, ordinary one goes by the host again");
            }
        }

        [Test]
        private static void CountsAreLimited()
        {
            T.Equal(Full, SkillCharges.Count(8, 8), "full");
            T.Equal((byte)7, SkillCharges.Count(7, 8), "one missing");
            T.Equal((byte)9, SkillCharges.Count(9, 8), "more than usual");
            T.Equal((byte)0, SkillCharges.Count(-1, 8), "below zero");
            T.Equal(Full, SkillCharges.Count(1000, 8), "too many for a byte");
        }

        private static SkillCharges Heard(byte count)
        {
            var c = new SkillCharges();
            c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, 0f);
            return c;
        }

        [Test]
        private static void EachCastBeginsOnce()
        {
            var c = Heard(3);
            T.Check(!c.CastBegins(2, false), "no cast");
            T.Check(c.CastBegins(2, true), "begins");
            T.Check(!c.CastBegins(2, true) && !c.CastBegins(2, false), "goes on and ends");
            T.Check(c.CastBegins(2, true), "the next one");
        }

        [Test]
        private static void ALastingDifferenceIsTakenOver()
        {
            var c = Heard(3);
            T.Check(!c.MustTake(2, 4, false, 10f), "at once");
            T.Check(!c.MustTake(2, 4, false, 10.1f), "too early");
            T.Check(c.MustTake(2, 4, false, 10.2f), "never");
            T.Check(!c.MustTake(2, 3, false, 10.3f), "nothing left to do");
            T.Check(!c.MustTake(2, 4, false, 11f, 0f, true) && !c.MustTake(2, 4, false, 11.3f, 0f, true), "the cast that takes it is still to come here");
            T.Check(c.MustTake(2, 4, false, 11.8f, 0f, true), "it never came");
            T.Check(!c.MustTake(2, 4, false, 12f, 0f, true) && c.MustTake(2, 4, false, 12.3f), "it is over");
            T.Check(!c.MustTake(2, 3, false, 12.4f), "equal again");
            T.Check(!c.MustTake(1, Full, false, 20f) && !c.MustTake(1, Full, false, 30f), "another slot");
        }

        // The own wizard: its cast ends at input 100 (also across the end of the numbers), 200 ms round trip.
        [Test]
        private static void TheOwnWizardWaitsForTheHostsCast()
        {
            foreach (int first in new[] { 60, 65500 })
            {
                ushort Seq(int n) => (ushort)(first + n);
                var c = Heard(3);
                T.Check(!c.OwnCastOpen(2, false, Seq(0), Seq(-12)), "no cast yet");
                for (int n = 1; n <= 40; n++) T.Check(c.OwnCastOpen(2, true, Seq(n), Seq(n - 12)), "during the cast");
                T.Check(c.OwnCastOpen(2, false, Seq(45), Seq(39)), "the host still casts");
                T.Check(!c.OwnCastOpen(2, false, Seq(52), Seq(40)), "over on both");
                T.Check(!c.OwnCastOpen(2, false, Seq(40000), Seq(39990)), "much later it is still over");
                T.Check(!c.MustTake(2, 5, false, 10f, 0.2f) && !c.MustTake(2, 5, false, 10.3f, 0.2f), "the news is old");
                T.Check(c.MustTake(2, 5, false, 10.4f, 0.2f), "it lasts");
            }
        }

        // Measured: the host's wizard got its seventh charge just before the cast, the own one had six.
        [Test]
        private static void TheOwnCastHasTheChargesOfTheHostsCast()
        {
            foreach (int first in new[] { 60, 65530 })
            {
                ushort Seq(int n) => (ushort)(first + n);
                foreach (var (firedBefore, onHost, now) in new[] { (0, 7, 7), (2, 7, 5), (0, 5, 5), (3, 2, 0) })
                {
                    var c = Heard(3);
                    T.Equal(null, c.OwnCastCount(2, false, 6, 6, Seq(0), Seq(-5), true, 10f), "no cast");
                    T.Equal(null, c.OwnCastCount(2, true, 6, 6, Seq(1), Seq(-4), true, 10f), "the host has not met the press");
                    T.Equal(null, c.OwnCastCount(2, true, 6 - firedBefore, 6, Seq(5), Seq(0), true, 10f), "still not");
                    T.Equal(now, c.OwnCastCount(2, true, 6 - firedBefore, onHost, Seq(6), Seq(1), true, 10f), "it has");
                    T.Equal(null, c.OwnCastCount(2, true, now, 3, Seq(7), Seq(2), true, 10f), "once in a cast");
                    c.OwnCastCount(2, false, 1, 1, Seq(20), Seq(15), true, 10f);
                    T.Equal(4, c.OwnCastCount(2, true, 3, 4, Seq(30), Seq(30), true, 10f), "the next cast");
                }
                var over = Heard(3);
                over.OwnCastCount(2, true, 1, 1, Seq(1), Seq(-9), true, 10f);
                T.Equal(null, over.OwnCastCount(2, true, 0, 2, Seq(5), Seq(0), true, 10f), "all fired before the answer");
                T.Equal(1, over.OwnCastCount(2, true, 0, 2, Seq(11), Seq(1), true, 10.04f), "one more on the host");
                T.Check(System.Math.Abs(over.SinceShot(2, 10.1f) - 0.1f) < 0.001f, "since the last shot");
                T.Equal(null, over.OwnCastCount(2, true, 1, 1, Seq(12), Seq(2), true, 10f), "once in a cast");
                over.OwnCastCount(2, false, 1, 1, Seq(1), Seq(-9), true, 10f);
                over.OwnCastCount(2, true, 1, 1, Seq(1), Seq(-9), true, 10f);
                T.Equal(null, over.OwnCastCount(2, true, 0, 2, Seq(11), Seq(1), false, 10f), "the host does not cast it");
                over.OwnCastCount(2, false, 1, 1, Seq(1), Seq(-9), true, 10f);
                over.CountedAtStart(2);
                T.Equal(null, over.OwnCastCount(2, true, 1, 0, Seq(1), Seq(1), true, 10f), "a late cast has its count already");
                over.OwnCastCount(2, false, 1, 1, Seq(1), Seq(-9), true, 10f);
                over.OwnCastCount(2, true, 1, 1, Seq(1), Seq(-9), true, 10f);
                T.Equal(null, over.OwnCastCount(2, false, 1, 2, Seq(11), Seq(1), true, 10f), "the cast is over");
            }
        }

        // playthrough-fire of 2026-12-27, 989.7 s: no news of the host came between the start of the cast and its first
        // shot. The guest had 6, fired one, was told that the host's cast began with 7, set 7 again and fired 8 in all.
        [Test]
        private static void TheOwnCastCountsAShotFiredBeforeTheFirstNewsOfIt()
        {
            ushort Seq(int n) => (ushort)n;
            var c = Heard(3);
            T.Equal(null, c.OwnCastCount(2, false, 6, 6, Seq(0), Seq(-5), true, 10f), "no cast");
            T.Equal(6, c.OwnCastCount(2, true, 5, 7, Seq(6), Seq(6), true, 10.2f), "one of the seven is fired");
        }

        // playthrough-fire 2026-12-27_17-30-53, 391.9 s: a frame of 147 ms came between the start of the cast and the first news after
        // it. The cast counted as begun with the input after that frame. When the host had met that one, both news lacked a shot.
        [Test]
        private static void ALongFrameAfterTheCastBeganDoesNotCostAShot()
        {
            foreach (var (begun, shots) in new[] { (100, 3), (102, 2) })
            {
                var c = new SkillCharges();
                int have = 3, fired = 0;
                void News(byte count, ushort met, bool casting)
                {
                    c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, 1f);
                    if (c.OwnCastCount(2, casting, have, c.AtOwnCastStart(2), (ushort)begun, met, true, 1f) is int now) have = now;
                }
                News(3, 98, false);
                have--; fired++;     // in the long frame
                News(2, 101, true);  // the first news after it: the host has fired one too
                News(2, 103, true);
                T.Equal(shots, fired + have, $"begun with input {begun}");
            }
        }

        // Seen at 50 ms of jitter: the first news that had met the press already lacked the first of three shots, and the
        // guest's own wizard fired only two.
        [Test]
        private static void TheOwnCastCountsShotsThatTheNewsAlreadyLacks()
        {
            foreach (var (before, now, atStart) in new[] { ((byte)3, (byte)2, 3), (Full, (byte)2, Full), ((byte)2, (byte)3, 3), ((byte)3, (byte)3, 3) })
            {
                var c = Heard(1);
                foreach (byte count in new[] { before, now }) c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, 1f);
                T.Equal(atStart, c.AtOwnCastStart(2), $"{before}, then {now}");
            }
        }

        [Test]
        private static void OnlyFreshNewsSaysWhenAChargeCameBack()
        {
            var c = new SkillCharges();
            void Hear(byte count, float now) => c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, now);
            Hear(3, 10f);
            Hear(4, 10.02f);
            T.Check(c.Regained(2) && !c.Regained(1), "one more");
            Hear(4, 10.04f);
            T.Check(!c.Regained(2), "said once");
            Hear(3, 10.06f);
            T.Check(!c.Regained(2), "one fired");
            Hear(4, 10.2f);
            T.Check(!c.Regained(2), "after a gap it may have come back long ago");
            Hear(Full, 10.22f);
            T.Check(c.Regained(2), "the last one");
            // 15 pictures a second here or on the host, and no news lost: the clock of the next charge was never set.
            void Slow(byte count, float now) => c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, now, true);
            Slow(3, 10.29f);
            Slow(4, 10.36f);
            T.Check(c.Regained(2), "a slow picture is no gap");
            Slow(3, 10.43f);
            Slow(4, 10.6f);
            T.Check(!c.Regained(2), "a standstill is one");
        }

        // playthrough-hard 2026-12-28_06-41-42, 210.8 s: a friend's third charge came back 0.09 s after the host's, and the copy cast so much later.
        [Test]
        private static void ANewChargeOfTheHostsSetsTheClock()
        {
            var c = new SkillCharges();
            void Hear(byte count, float now) => c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, now);
            Hear(0, 10f);
            Hear(1, 10.02f);
            T.Check(c.SetsClock(2, 0, 1, false), "this screen lacks just that one");
            T.Check(c.SetsClock(2, 1, 1, false), "it came back here a little sooner");
            T.Check(!c.SetsClock(2, 0, 1, true), "in the middle of the cast the arcana counts");
            T.Check(!c.SetsClock(2, 3, 1, false) && !c.SetsClock(2, 0, 2, false), "a cast is still under way on one side");
            T.Check(!c.SetsClock(1, 0, 1, false), "another arcana");
            Hear(1, 10.04f);
            T.Check(!c.SetsClock(2, 1, 1, false), "nothing new: the clock runs on");
        }

        // The clock of the next charge began whole with the host's news, whatever a relic had taken off it: 2 s less on the host, and up to a round trip late here.
        [Test]
        private static void WhatARelicTookOffTheNextChargeStaysOff()
        {
            float Off(int have, float ahead, params float[][] taken) // sec, rest, how long ago
            {
                var c = new SkillCharges();
                foreach (var one in taken) c.Shortened(2, one[0], one[1], 10f - one[2]);
                float off = c.TakenOffNext(2, have, 1, ahead, 10f);
                T.Equal(0f, c.TakenOffNext(2, have, 1, ahead, 10f), "once only");
                return (float)System.Math.Round(off, 3);
            }
            T.Equal(2f, Off(1, 0.1f, new[] { 2f, 7.95f, 0.05f }), "after the charge had come back here, before the news");
            T.Equal(1.5f, Off(1, 0.1f, new[] { 2f, 0.5f, 0.1f }), "more than the charge still lacked: the game takes the rest off the next one");
            T.Equal(0f, Off(1, 0.1f, new[] { 2f, 2.05f, 0.1f }), "it brought the charge sooner and is used up");
            T.Equal(2.5f, Off(1, 0.1f, new[] { 2f, 0.5f, 0.1f }, new[] { 1f, 6.45f, 0.05f }), "both");
            T.Equal(1.5f, Off(1, 0.1f, new[] { 1f, 2f, 0.12f }, new[] { 2.4f, 0.9f, 0.1f }), "what came before the charge counts for that one alone");
            T.Equal(0f, Off(0, 0.1f, new[] { 2f, 2.5f, 0.05f }), "the charge is not back here: it brought the host's");
            T.Equal(0f, Off(1, 0.1f, new[] { 2f, 7.5f, 0.5f }), "older than the news: the host had taken it off the charge before");
            T.Equal(0f, Off(1, 0.1f, new[] { 2f, 7.95f, 0.06f }, new[] { -2f, 5.93f, 0.04f }), "given back");
            T.Equal(0f, Off(1, 0.1f), "nothing taken: a whole one");
            var other = new SkillCharges();
            other.Shortened(1, 2f, 7.9f, 9.95f);
            T.Equal(0f, other.TakenOffNext(2, 1, 1, 0.1f, 10f), "another arcana");
        }

        // playthrough-earth 2026-12-28_11-56-16, 760.9 s: the own clock was 0.2 s ahead and had brought a third charge, the host's count of two
        // was taken, and the cast that followed fired one of them only.
        // playthrough-air, 561.8 s: the last news before the host's game stood still said one charge; then the other came back here, the
        // wizard fired both, and with the next news the host had them both.
        [Test]
        private static void ACountFromBeforeAChargeCameBackGivesNoShotBack()
        {
            foreach (int began in new[] { 2, 0 })
            {
                var host = new SkillCharges();
                var counts = SkillCharges.NewCounts();
                counts[0] = 1;
                host.Hear(counts, 1f);
                host.OwnCastCount(0, false, 1, 1, 0, 90, false, 1f);
                counts[0] = SkillCharges.Full;
                host.Hear(counts, 1.4f);
                int? given = host.OwnCastCount(0, true, 0, 2, 100, 100, true, 1.4f, false, began);
                T.Equal(began == 2 ? 0 : 1, given ?? -1, "given " + began);
            }
        }

        [Test]
        private static void AChargeThatTheHostTookBackIsNoShot()
        {
            var c = new SkillCharges();
            T.Equal(null, c.OwnCastCount(2, false, 3, 2, 100, 95, false, 10f), "no cast, three here");
            c.Given(2, 2);
            T.Equal(null, c.OwnCastCount(2, true, 2, 2, 101, 96, false, 10.1f), "the cast; the host has not met the press");
            T.Equal(2, c.OwnCastCount(2, true, 2, 2, 106, 101, true, 10.2f), "it has: both charges are still to fire");
        }

        // Shots 100 ms apart from 10.0 on; the copy here begins its cast late, or in a gap of the news.
        [Test]
        private static void ALateCastHasTheChargesFromBeforeTheHostsShots()
        {
            var c = new SkillCharges();
            void Hear(byte count, float now) => c.Hear(new byte[] { Full, Full, count, Full, Full, Full }, now);
            Hear(3, 8f);
            Hear(Full, 9f);
            T.Equal(Full, c.AtCastStart(2, 9.9f), "full");
            Hear(3, 10f);
            T.Equal(Full, c.AtCastStart(2, 10f), "the news lacks one shot");
            Hear(2, 10.1f);
            Hear(2, 10.15f);
            T.Equal(Full, c.AtCastStart(2, 10.2f), "two shots");
            T.Equal((byte)2, c.AtCastStart(2, 10.5f), "a blow ended that cast, this is the next one");
            Hear(1, 10.6f);
            T.Equal((byte)2, c.AtCastStart(2, 10.6f), "its first shot");
            Hear(2, 10.7f);
            T.Equal((byte)2, c.AtCastStart(2, 10.7f), "one back just before the cast");
        }

        [Test]
        private static void NotDuringTheCastAndNotForAMoment()
        {
            var c = Heard(3);
            for (float t = 10f; t < 12f; t += 0.02f) T.Check(!c.MustTake(2, 5, true, t), "during the cast");
            T.Check(!c.MustTake(2, 5, false, 12f), "right after it");
            T.Check(!c.MustTake(2, 3, false, 12.1f), "equal again");
            T.Check(!c.MustTake(2, 5, false, 12.2f), "a new difference waits too");
            c.Hear(new byte[] { Full, Full, 4, Full, Full, Full }, 12.4f);
            T.Check(!c.MustTake(2, 5, false, 12.4f), "the host is still counting");
            T.Check(c.MustTake(2, 5, false, 12.6f), "it lasts");
        }
    }
}
