using System;
using System.Collections.Generic;
using System.Linq;

namespace NetChaos.Tests
{
    // ChaosCore on a made-up clock: exact, no sockets, no waiting.
    internal static class CoreTests
    {
        private static ChaosCore Core(string profile, List<string>? log = null) =>
            new ChaosCore(Profile.Parse(profile), (at, line) => log?.Add(ChaosCore.Ms(at) + " " + line));

        // One packet every stepMs from one guest.
        private static Decision[] Run(ChaosCore core, int count, double stepMs = 10, int link = 1, Direction direction = Direction.ToHost, int bytes = 100, double from = 0) =>
            Enumerable.Range(0, count).Select(i => core.Decide(from + i * stepMs, link, direction, bytes)).ToArray();

        private const string Everything =
            "{\"seed\":7,\"base\":{\"delayMs\":50,\"jitterMs\":20,\"lossPct\":5,\"dupPct\":5,\"reorderPct\":5,\"bandwidthKbps\":500}," +
            "\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":300}},{\"atMs\":2000,\"action\":{\"set\":{\"lossPct\":50},\"forMs\":500}}]}";

        [Test]
        private static void SameSeed_SameLog()
        {
            List<string> Play(string profile)
            {
                var log = new List<string>();
                var core = Core(profile, log);
                for (int i = 0; i < 5000; i++)
                {
                    if (i == 1000) core.Moment(i, "death");
                    core.Decide(i, 1 + i % 3, i % 2 == 0 ? Direction.ToHost : Direction.ToGuest, 50 + i % 400);
                }
                return log;
            }
            var first = Play(Everything);
            T.Check(first.SequenceEqual(Play(Everything)), "the same run twice gives the same log");
            T.Check(!first.Skip(1).SequenceEqual(Play(Everything.Replace("\"seed\":7", "\"seed\":8")).Skip(1)), "another seed gives another run");
            foreach (string what in new[] { "drop loss", "drop dropout", "reordered", "duplicate", "deliver" })
                T.Check(first.Any(l => l.Contains(what)), "the run contains: " + what);
        }

        // Pins the random numbers themselves: a failing run must still replay after an update.
        [Test]
        private static void Decisions_DoNotChangeBetweenVersions()
        {
            var lost = Run(Core("{\"seed\":1,\"base\":{\"lossPct\":10}}"), 100)
                .Select((d, i) => (d, i)).Where(x => x.d.Drop != null).Select(x => x.i);
            T.Equal("11,16,36,37,54,58,64,67,72", string.Join(",", lost), "lost packets for seed 1");
        }

        [Test]
        private static void OneLink_IsNotChangedByOthers()
        {
            const string profile = "{\"seed\":3,\"base\":{\"lossPct\":30,\"jitterMs\":10,\"delayMs\":20,\"bandwidthKbps\":300}}";
            var alone = Run(Core(profile), 500);
            var core = Core(profile);
            var mixed = new List<Decision>();
            for (int i = 0; i < 500; i++)
            {
                core.Decide(i * 10, 2, Direction.ToHost, 700);
                mixed.Add(core.Decide(i * 10, 1, Direction.ToHost, 100));
                core.Decide(i * 10, 1, Direction.ToGuest, 700);
            }
            T.Check(alone.SequenceEqual(mixed), "guest 1 to host is the same with and without other traffic");
            T.Check(!alone.Select(d => d.Drop).SequenceEqual(Run(Core(profile), 500, link: 2).Select(d => d.Drop)), "links differ");
            T.Check(!alone.Select(d => d.Drop).SequenceEqual(Run(Core(profile), 500, direction: Direction.ToGuest).Select(d => d.Drop)), "directions differ");
        }

        [Test]
        private static void ChangingOneSetting_KeepsTheOtherDecisions()
        {
            var plain = Run(Core("{\"seed\":3,\"base\":{\"lossPct\":10}}"), 1000);
            var more = Run(Core("{\"seed\":3,\"base\":{\"lossPct\":10,\"dupPct\":50,\"jitterMs\":5,\"delayMs\":90}}"), 1000);
            T.Check(plain.Select(d => d.Drop).SequenceEqual(more.Select(d => d.Drop)), "the same packets are lost");
        }

        [Test]
        private static void Rates_OverManyPackets()
        {
            const int n = 100000;
            var d = Run(Core("{\"seed\":11,\"base\":{\"lossPct\":5,\"dupPct\":3,\"reorderPct\":2}}"), n, 1);
            T.Between(4.7, 5.3, d.Count(x => x.Drop == "loss") * 100.0 / n, "loss percent");
            var arrived = d.Where(x => x.Drop == null).ToArray();
            T.Between(2.7, 3.3, arrived.Count(x => x.DuplicateAt != null) * 100.0 / arrived.Length, "duplicate percent");
            T.Between(1.8, 2.2, arrived.Count(x => x.Reordered) * 100.0 / arrived.Length, "reordered percent");

            // Losses must be independent: after a loss, the next packet is lost as often as any other.
            int pairs = Enumerable.Range(1, n - 1).Count(i => d[i].Drop != null && d[i - 1].Drop != null);
            T.Between(0.17, 0.33, pairs * 100.0 / n, "two losses in a row, percent");
        }

        [Test]
        private static void NoFaults_PassesEverythingAtOnce()
        {
            foreach (string profile in new[] { "{}", "{\"seed\":1,\"base\":{\"delayMs\":0,\"jitterMs\":0,\"lossPct\":0,\"dupPct\":0,\"reorderPct\":0,\"bandwidthKbps\":0},\"rules\":[]}" })
            {
                var d = Run(Core(profile), 10000);
                T.Check(d.Select((x, i) => x == new Decision(null, i * 10, null, false)).All(ok => ok), "delivered unchanged: " + profile);
            }
            T.Check(Run(Core("{\"base\":{\"lossPct\":100}}"), 10000).All(x => x.Drop == "loss"), "100 percent loses everything");
        }

        [Test]
        private static void Jitter_StaysInRangeAndInOrder()
        {
            var d = Run(Core("{\"seed\":2,\"base\":{\"delayMs\":60,\"jitterMs\":50}}"), 20000, 100);
            var delays = d.Select((x, i) => x.DeliverAt - i * 100).ToArray();
            T.Between(10, 13, delays.Min(), "shortest delay");
            T.Between(107, 110, delays.Max(), "longest delay");
            T.Between(59, 61, delays.Average(), "average delay");

            var dense = Run(Core("{\"seed\":2,\"base\":{\"delayMs\":60,\"jitterMs\":50}}"), 20000, 5);
            T.Check(dense.Zip(dense.Skip(1)).All(p => p.First.DeliverAt <= p.Second.DeliverAt), "jitter alone keeps the order");
        }

        [Test]
        private static void Reorder_LetsLaterPacketsOvertake()
        {
            var d = Run(Core("{\"seed\":2,\"base\":{\"delayMs\":20,\"reorderPct\":10}}"), 5000, 16);
            T.Check(Enumerable.Range(0, 4990).Where(i => d[i].Reordered).All(i => d[i + 1].DeliverAt < d[i].DeliverAt || d[i + 1].Reordered),
                "a reordered packet arrives after its successor");
            T.Check(d.Select((x, i) => x.Reordered || x.DeliverAt == i * 16 + 20).All(ok => ok), "the others are not delayed by it");
        }

        [Test]
        private static void Bandwidth_LimitsBytesPerSecond()
        {
            // Offers 4 times what 256 kbit/s carries, for 10 s.
            const int bytes = 1000;
            var d = Run(Core("{\"base\":{\"bandwidthKbps\":256}}"), 1280, 1000.0 / 128, bytes: bytes);
            var arrived = d.Where(x => x.Drop == null).ToArray();
            for (int second = 0; second < 10; second++)
            {
                int wire = arrived.Count(x => x.DeliverAt > second * 1000 && x.DeliverAt <= (second + 1) * 1000) * (bytes + ChaosCore.HeaderBytes);
                T.Between(30500, 33100, wire, $"bytes in second {second} (32000 allowed)");
            }
            T.Check(d.Where(x => x.Drop != null).All(x => x.Drop == "queue"), "the rest is dropped because the queue is full");
            T.Check(d.Select((x, i) => x.Drop != null || x.DeliverAt - i * 1000.0 / 128 <= ChaosCore.MaxQueueMs + 33).All(ok => ok), "waiting time is bounded");

            var light = Run(Core("{\"base\":{\"bandwidthKbps\":256}}"), 100, 100, bytes: 292);
            T.Check(light.Select((x, i) => Math.Abs(x.DeliverAt - i * 100 - 10) < 0.001).All(ok => ok), "320 bytes on an idle line take 10 ms");
        }

        [Test]
        private static void Directions_CanDiffer()
        {
            const string profile = "{\"base\":{\"delayMs\":10,\"toHost\":{\"delayMs\":80},\"toGuest\":{\"lossPct\":100}}}";
            T.Equal(80.0, Core(profile).Decide(0, 1, Direction.ToHost, 9).DeliverAt, "to host");
            T.Equal("loss", Core(profile).Decide(0, 1, Direction.ToGuest, 9).Drop, "to guest");
        }

        [Test]
        private static void Dropout_OnMoment()
        {
            var log = new List<string>();
            var core = Core("{\"rules\":[{\"on\":\"purchase\",\"action\":{\"dropoutMs\":2000}}]}", log);
            core.Moment(5, "purchase");
            T.Equal<string?>(null, core.Decide(10, 1, Direction.ToHost, 9).Drop, "a moment before the first guest does nothing");
            core.Moment(100, "death");
            T.Equal<string?>(null, core.Decide(101, 1, Direction.ToHost, 9).Drop, "another moment does nothing");
            core.Moment(1000, "purchase");
            foreach (var direction in new[] { Direction.ToHost, Direction.ToGuest })
                foreach (int link in new[] { 1, 2 })
                {
                    T.Equal("dropout", core.Decide(1000, link, direction, 9).Drop, "at the start");
                    T.Equal("dropout", core.Decide(2999, link, direction, 9).Drop, "until the end");
                }
            core.Moment(1050, "purchase");
            T.Equal<string?>(null, core.Decide(3000, 1, Direction.ToHost, 9).Drop, "over after 2000 ms, not extended by the second report");
            core.Moment(9000, "purchase");
            T.Equal<string?>(null, core.Decide(9001, 1, Direction.ToHost, 9).Drop, "fires once");
            T.Check(log.Contains("1000.0 moment purchase: rule 1, dropout for 2000.0 ms"), "start is logged");
            T.Check(log.Contains("3000.0 dropout over"), "end is logged with its true time");
        }

        [Test]
        private static void TimedRules_CountFromTheFirstPacket()
        {
            var core = Core("{\"base\":{\"delayMs\":10},\"rules\":[" +
                "{\"atMs\":3000,\"action\":{\"set\":{\"delayMs\":90}}}," +
                "{\"atMs\":1000,\"action\":{\"set\":{\"toHost\":{\"delayMs\":50}},\"forMs\":500}}]}");
            double Delay(double now, Direction direction = Direction.ToHost) => core.Decide(now, 1, direction, 9).DeliverAt - now;
            T.Equal(10.0, Delay(60000), "first packet, a minute after the start");
            T.Equal(10.0, Delay(60999), "just before");
            T.Equal(50.0, Delay(61000), "changed");
            T.Equal(10.0, Delay(61000, Direction.ToGuest), "the other direction is untouched");
            T.Equal(10.0, Delay(61600), "back after forMs");
            T.Equal(90.0, Delay(63000), "without forMs");
            T.Equal(90.0, Delay(999999), "it stays");
        }

        [Test]
        private static void TimedRule_OverBeforeAnyPacket_IsStillLogged()
        {
            var log = new List<string>();
            var core = Core("{\"rules\":[{\"atMs\":100,\"action\":{\"dropoutMs\":50}}]}", log);
            core.Decide(0, 1, Direction.ToHost, 9);
            T.Equal<string?>(null, core.Decide(500, 1, Direction.ToHost, 9).Drop, "the dropout is over");
            T.Check(log.Contains("100.0 time: rule 1, dropout for 50.0 ms") && log.Contains("150.0 dropout over"), "both lines are there");
        }

        [Test]
        private static void Set_ReplacesProfileAndArmsRulesAgain()
        {
            var core = Core("{\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":5000}}]}");
            core.Decide(0, 1, Direction.ToHost, 9);
            core.Moment(10, "death");
            T.Equal("dropout", core.Decide(20, 1, Direction.ToHost, 9).Drop, "fault runs");
            core.Set(1000, Profile.Parse("{\"base\":{\"delayMs\":5},\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":100}},{\"atMs\":500,\"action\":{\"set\":{\"delayMs\":70}}}]}"));
            T.Equal(1005.0, core.Decide(1000, 1, Direction.ToHost, 9).DeliverAt, "old fault gone, new base active");
            core.Moment(1010, "death");
            T.Equal("dropout", core.Decide(1020, 1, Direction.ToHost, 9).Drop, "rule armed again");
            T.Equal(1570.0, core.Decide(1500, 1, Direction.ToHost, 9).DeliverAt, "atMs counts from the set");
        }
    }
}
