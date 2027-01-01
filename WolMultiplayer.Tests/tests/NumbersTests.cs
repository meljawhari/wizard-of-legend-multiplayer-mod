// Numbers that start over. A press with the number 0 was taken for none.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class NumbersTests
    {
        [Test]
        private static void NoneIsNeverGiven()
        {
            ushort number = 0;
            for (int i = 0; i < 70000; i++)
            {
                ushort next = Numbers.After(number);
                if (next == 0 || i > 0 && Numbers.Before(next) != number || (short)(next - number) <= 0) { T.Check(false, $"{next} comes after {number}"); return; }
                number = next;
            }
            T.Equal((ushort)(70000 - 65535), number, "it started over");
            T.Check(Enumerable.Range(1, 600).All(n => Numbers.InAByte(n) != 0 && (sbyte)(Numbers.InAByte(n + 1) - Numbers.InAByte(n)) > 0), "in a byte too, and the next one is newer");
            T.Check(Numbers.InAByte(0) == 0 && Numbers.InAByte(255) == 255 && Numbers.InAByte(256) == 1, "0 stays 0");
        }

        [Test]
        private static void ANumberThatIsKeptStaysTheOlderOne()
        {
            ushort kept = 100, newest = 100;
            for (int i = 0; i < 200000; i++)
            {
                newest = Numbers.After(newest);
                kept = Numbers.KeptNear(kept, newest);
                if ((short)(newest - kept) <= 0) { T.Check(false, $"after {i} inputs"); return; }
            }
            T.Equal((ushort)100, Numbers.KeptNear(100, 200), "near: unchanged");
            T.Equal((ushort)65500, Numbers.KeptNear(65500, 20), "over the start");
        }

        // Nobody plays for ten minutes, and then the first cast is refused.
        [Test]
        private static void AfterALongRestTheNewestPressIsStillTheNewest()
        {
            var copy = new CopiedCast();
            var history = new PositionHistory();
            float now = 0f;
            ushort met = 0;
            void News(int inputs)
            {
                for (int i = 0; i < inputs; i++, now += 1 / 60f)
                {
                    met = Numbers.After(met);
                    copy.HostCasts(-1, met);
                    copy.Refused(true, met, 0, true, now);
                    history.Record(met, default, false, true);
                }
            }
            News(40000);
            T.Check(history.StandsSince((ushort)(met - 10)), "it has stood all the while");
            ushort press = met;
            bool refused = false;
            for (int i = 0; i < 30; i++, now += 1 / 60f)
            {
                met = Numbers.After(met);
                refused |= copy.Refused(true, met, Numbers.After(press), true, now);
            }
            T.Check(refused, "the host refused it");
        }

        [Test]
        private static void TheNewsOfABlowHasNeverTheNumberNone()
        {
            var host = new RepeatedNews(new[] { 0.1f });
            var guest = new RepeatedNews(new[] { 0.1f });
            var seen = new List<ushort>();
            for (int i = 0; i < 65600; i++)
            {
                host.Add(number => { seen.Add(number); return new byte[0]; }, i);
                host.StopRepeating();
            }
            T.Check(!seen.Contains(0), "0 is given to none");
            T.Check(seen.All(guest.IsNew) && !guest.IsNew(seen[seen.Count - 1]) && !guest.IsNew(seen[65535 - 5]) , "each is new once, over the start as well");
        }

        // By hand it was forgotten again and again that the number after 65535 is not 0.
        [Test]
        private static void WhoeverCountsCountsWithNumbers()
        {
            var files = PatchGuardTests.OfTheMod();
            if (files == null) return; // the program alone, without its sources
            // No number is "none" for these.
            var fine = new[] { "EnemyStateSync.cs: _tick++", "BankerTrade.cs: ++_number", "PictureSides.cs: _number++", "LobbyWire.cs: (ushort)(UnknownRtt - 1)",
                "OwnActionPrediction.cs: (ushort)(_unmade[skill] - 1)" /* one more than the number, as int */ };
            var byHand = new Regex(@"\(ushort\)\([\w.\[\]]+ *[+-] *1\)|\+\+_\w*([nN]umber|[sS]eq|[tT]ick)\b|_\w*([nN]umber|[sS]eq|[tT]ick)\+\+");
            var found = files.Where(f => !f.Contains("AutoTest") && Path.GetFileName(f) != "Numbers.cs")
                .SelectMany(f => byHand.Matches(File.ReadAllText(f)).Select(m => Path.GetFileName(f) + ": " + m.Value)).Distinct().ToList();
            T.Check(fine.All(found.Contains), "the counters are found: " + string.Join("; ", found));
            T.Equal("", string.Join("; ", found.Except(fine)), "counted by hand, see Numbers.cs");
        }
    }
}
