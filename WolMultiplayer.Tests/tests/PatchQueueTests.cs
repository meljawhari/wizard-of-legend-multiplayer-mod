// PatchQueue.cs
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class PatchQueueTests
    {
        // Parts that take the given times on a clock of our own.
        private static PatchQueue Of(List<string> ran, params double[] times)
        {
            double now = 1000;
            var queue = new PatchQueue(() => now);
            for (int i = 0; i < times.Length; i++)
            {
                string name = "p" + i;
                double takes = times[i];
                queue.Add(name, () => { ran.Add(name); now += takes; });
            }
            return queue;
        }

        [Test]
        private static void EachFrameDoesOnlyWhatFits()
        {
            var ran = new List<string>();
            var queue = Of(ran, 3, 3, 3, 40, 1, 1);
            queue.Run(8);
            T.Equal("p0,p1,p2", string.Join(",", ran), "a part may begin while there is time");
            queue.Run(8);
            T.Equal(4, ran.Count, "a long one has a frame of its own");
            queue.Run(8);
            T.Equal("p0,p1,p2,p3,p4,p5", string.Join(",", ran), "all, in order, each once");
            T.Equal(0, queue.Left, "nothing left");
            queue.Run(8);
            T.Equal("6 in 3 frames, 51 ms, longest 40, slowest p3 40",
                $"{queue.Parts} in {queue.Frames} frames, {queue.SpentMs} ms, longest {queue.LongestFrameMs}, slowest {queue.SlowestPart} {queue.SlowestPartMs}",
                "what it cost; an empty frame does not count");
            T.Equal(0, queue.SlowParts.Count, "40 ms is not a stop");
        }

        [Test]
        private static void ALongPartBeginsItsFrame()
        {
            var ran = new List<string>();
            var queue = Of(ran, 30, 120, 1, 120);
            queue.LongParts.Add("p1");
            queue.LongParts.Add("p3");
            queue.Run(60);
            T.Equal("p0", string.Join(",", ran), "there was time, but it would make a stop of 150 ms");
            queue.Run(60);
            T.Equal("p0,p1", string.Join(",", ran), "first in its frame, and it used the time up");
            queue.RunAll();
            T.Equal("p0,p1,p2,p3", string.Join(",", ran), "all at once means all");
            T.Equal(3, queue.Frames, "frames");
        }

        [Test]
        private static void TheLogNamesEveryPartThatStopsThePicture()
        {
            var queue = Of(new List<string>(), 3, 120, 50, 51);
            queue.RunAll();
            T.Equal("p1 120, p3 51", string.Join(", ", queue.SlowParts), "all over 50 ms, not only the slowest");
        }

        [Test]
        private static void AWaitIsNotWork()
        {
            double clock = 0, ran = 100;
            var queue = new PatchQueue(() => clock) { WorkMs = () => ran };
            // 812 ms by the clock of which the thread ran 40: another program had the processor.
            queue.Add("waits", () => { clock += 812; ran += 40; });
            queue.Add("works", () => { clock += 500; ran += 500; });
            queue.Run(8);
            T.Equal("812, work 40", $"{queue.LongestFrameMs}, work {queue.LongestFrameWorkMs}", "both are kept");
            queue.Run(8);
            T.Equal("812, work 500", $"{queue.LongestFrameMs}, work {queue.LongestFrameWorkMs}", "a part that works long is seen as before");

            var plain = Of(new List<string>(), 30);
            plain.RunAll();
            T.Equal(30d, plain.LongestFrameWorkMs, "without a clock of work it is the other one");
        }

        // versus-match-air 2026-12-31_16-35-49: the guests were there with 132 parts left on the host, and one frame did them all.
        [Test]
        private static void AFriendWhoIsEarlyDoesNotStopTheHostsPicture()
        {
            double Share(bool connected = false, bool justCame = false, bool hosts = true, bool atTitle = true, bool loading = false, bool behindIt = false, bool waits = false, double waited = 0, bool hurries = false) =>
                PatchQueue.Share(connected, justCame, hosts, atTitle, loading, behindIt, waits, waited, hurries);
            T.Equal(PatchQueue.PerFrameMs, Share(), "alone in the lobby");
            T.Equal(PatchQueue.WithAGuestMs, Share(connected: true), "a guest is there: faster, and never all in one frame");
            T.Equal(0d, Share(connected: true, justCame: true), "the picture in which it comes is full");
            T.Equal(PatchQueue.All, Share(connected: true, justCame: true, atTitle: false, loading: true, behindIt: true), "behind the loading screen nobody waits for a picture");
            T.Equal(PatchQueue.WhileWaitingMs, Share(waits: true), "a guest that has not dialed");
            T.Equal(0d, Share(hosts: false), "nobody hosts or types");
            T.Equal(0d, Share(hosts: false, hurries: true), "nor for a test in a hurry: alone plays without them first");
            foreach (bool connected in new[] { false, true })
            {
                T.Equal(0d, Share(connected, atTitle: false, loading: true), "the loading screen is drawn first");
                T.Equal(PatchQueue.All, Share(connected, atTitle: false, loading: true, behindIt: true), "behind it the rest");
            }
            T.Equal(PatchQueue.All, Share(connected: true, justCame: true, atTitle: false), "in a game they have to be there");
            T.Equal(0d, Share(atTitle: false), "neither");
        }

        // The owner's game, 1 January 2027: 1704 parts in 131 frames of some 68 ms, 15 pictures a second for nine seconds, as they came to a friend by an invite.
        [Test]
        private static void WhoWaitsForTheLobbySeesAnEvenPicture()
        {
            double Share(double waited, bool hurries = false) => PatchQueue.Share(false, false, true, true, false, false, true, waited, hurries);
            T.Equal(PatchQueue.WhileWaitingMs, Share(0), "at first");
            T.Equal(PatchQueue.WhileWaitingMs, Share(PatchQueue.PatientSec - 0.1), "for six seconds");
            T.Equal(PatchQueue.LongWaitMs, Share(PatchQueue.PatientSec), "a slow computer: sooner done, and still a picture in which something moves");
            T.Equal(PatchQueue.InAHurryMs, Share(0, hurries: true), "a test");
            T.Check(PatchQueue.WhileWaitingMs + 5 < 1000 / 60.0, "with the title screen's own 5 ms there is a picture each sixtieth of a second");
            T.Check(PatchQueue.LongWaitMs + 5 < 1000 / 30.0, "... each thirtieth");

            // 1773 parts of 0.4 ms that write down, 1945 methods of 1.7 ms: as measured in the game's Mono.
            double now = 0;
            var queue = new PatchQueue(() => now);
            for (int i = 0; i < 1773; i++)
            {
                bool first = i < 1772;
                int methods = first ? 1 : 1945 - 1772;
                queue.Add("p", () => { now += 0.4; for (int m = 0; m < methods; m++) queue.Add(PatchQueue.PutsTogether + "m", () => now += 1.7); });
            }
            double shown = 0;
            int percent = 0;
            while (queue.Left > 0)
            {
                queue.Run(Share(shown / 1000));
                shown += System.Math.Max(queue.LongestFrameMs, 10) + 5;
                T.Check(queue.Percent >= percent, "what the window says never goes back: " + percent + ", " + queue.Percent);
                percent = queue.Percent;
            }
            T.Equal(100, percent, "done");
            T.Check(queue.MiddleFrameWorkMs < 12, "the middle picture: " + queue.MiddleFrameWorkMs);
            T.Check(shown < 7000, "over after so many ms: " + shown);
            T.Equal("methods put together,p", string.Join(",", queue.CostMs.Keys.OrderBy(k => k).ToArray()), "one line for all methods in the log");
        }

        [Test]
        private static void TheWindowSaysHowFarItIs()
        {
            double now = 0;
            var queue = new PatchQueue(() => now);
            queue.Add("a", () => { now++; queue.Add("put x", () => now++); });
            queue.Add("b", () => { now++; queue.Add("put y", () => now++); });
            var said = new List<int> { queue.Percent };
            while (queue.Left > 0) { queue.Run(1); said.Add(queue.Percent); }
            T.Equal("0,10,20,60,100", string.Join(",", said), "writing down is a fifth, the methods are the rest");
        }

        [Test]
        private static void TheRestCanBeDoneAtOnce()
        {
            var ran = new List<string>();
            var queue = Of(ran, 9, 9, 9, 9);
            queue.Run(8);
            queue.RunAll();
            T.Equal("p0,p1,p2,p3", string.Join(",", ran), "a connection cannot wait");
            T.Equal(2, queue.Frames, "in one frame");
        }

        [Test]
        private static void APartWithoutTimeDoesNotEndlesslyCount()
        {
            var ran = new List<string>();
            var queue = Of(ran, 0, 0, 9, 1);
            queue.Run(8);
            T.Equal(3, ran.Count, "parts too short for the clock, then one that uses the time up");
        }

        // A host's patches still go in while a friend is in its lobby, so what the friend sends can come before the last of them. Every receiver is there from the start of the
        // game (Init), and none comes with the patches, where a message before it would be lost. (A guest does not dial before its own are in: WholeSessionTests.)
        [Test]
        private static void EveryReceiverIsThereBeforeAnyPatch()
        {
            if (!(SuiteTests.Root() is string root)) return;
            var late = new List<string>();
            int found = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories).Where(file => !Regex.IsMatch(file, @"[\\/](obj|bin)[\\/]")))
            {
                string method = "";
                foreach (string line in File.ReadAllLines(file))
                {
                    var begins = Regex.Match(line, @"^ {8}(?:(?:private|internal|public|protected|static|override|sealed) )+[\w<>\[\], .?]+ (\w+)\(");
                    if (begins.Success) method = begins.Groups[1].Value;
                    if (!Regex.IsMatch(line, @"\bNetManager\.Handle\(")) continue;
                    found++;
                    if (method != "Init") late.Add(Path.GetFileName(file) + " " + method);
                }
            }
            T.Check(found >= 70, "receivers found: " + found);
            T.Equal("", string.Join(", ", late.ToArray()), "receivers that do not come in Init");
        }
    }
}
