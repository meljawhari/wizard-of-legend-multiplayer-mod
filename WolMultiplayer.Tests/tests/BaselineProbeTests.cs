using System;
using WolMultiplayer.Baseline;

namespace WolMultiplayer.Tests
{
    internal static class BaselineProbeTests
    {
        [Test]
        static void PhasesAreReadFromTheirNames()
        {
            var room = Phase.Parse("room-120");
            T.Check(room.Place == "room" && room.Fps == 120 && !room.BadLine && !room.OnFloor, "room-120");
            var floor = Phase.Parse("floor90-free");
            T.Check(floor.Place == "floor" && floor.Fps == -1 && floor.Enemies == 90 && floor.OnFloor, "floor90-free");
            T.Equal("{\"seed\":1,\"base\":{\"delayMs\":100,\"lossPct\":0}}", Phase.Parse("room-120-d200").LineProfile, "200 ms there and back");
            T.Equal("{\"seed\":1,\"base\":{\"delayMs\":0,\"lossPct\":5}}", Phase.Parse("room-120-l5").LineProfile, "5 percent lost");
            T.Equal("{\"seed\":1,\"base\":{\"delayMs\":0,\"lossPct\":0}}", new Phase().LineProfile, "good line");
            foreach (string bad in new[] { "room", "hall-120", "room-120-x5", "room-fast" })
                T.Throws<FormatException>(() => Phase.Parse(bad), bad);
        }

        [Test]
        static void OneBlowEachSecondAtAnyFrameRate()
        {
            foreach (double frame in new[] { 0.7, 8.3, 16.7, 150.0 })
            {
                var script = new ScriptedInput();
                int down = 0, up = 0;
                double latest = 0;
                script.Step(5400, true);
                for (double ms = 5400 + frame; ms < 15400; ms += frame)
                {
                    script.Step(ms, true);
                    if (script.Down) { down++; latest = Math.Max(latest, ScriptedInput.PressDelay(ms)); }
                    if (script.Up) up++;
                }
                T.Equal(10, down, $"presses at {frame} ms");
                T.Equal(10, up, $"releases at {frame} ms");
                T.Check(latest <= frame, $"pressed in the first frame of the second, not after {latest} ms");
            }
        }

        [Test]
        static void NothingIsPressedWhileInactive()
        {
            var script = new ScriptedInput();
            script.Step(1990, true);
            script.Step(2001, true);
            T.Check(script.Held && script.Down, "pressed");
            script.Step(2010, false);
            T.Check(script.Up && !script.Held && script.MoveX == 0f && script.MoveY == 0f, "let go at once");
            script.Step(3001, false);
            T.Check(!script.Held && !script.Down, "still nothing");
        }

        [Test]
        static void WizardsEndWhereTheyBegan()
        {
            var script = new ScriptedInput();
            float x = 0, y = 0;
            for (int ms = 0; ms < 1000; ms++) { script.Step(ms, true); x += script.MoveX; y += script.MoveY; }
            T.Check(x == 0f && y == 0f, $"off by {x}, {y}");
        }

        [Test]
        static void TheAimCarriesTheTime()
        {
            foreach (double sent in new[] { 0.0, 1234.0, 4194303.0, 98765432101.0 })
            {
                float x = Stamp.Of(sent);
                T.Check(x >= 0f && x < 0.5f, "a valid aim");
                T.Equal(0.0, Stamp.Age(sent, x), $"no age at {sent}");
                T.Equal(150.0, Stamp.Age(sent + 150, x), $"150 ms after {sent}");
            }
        }

        [Test]
        static void PercentilesAndMean()
        {
            var samples = new Samples(100);
            T.Equal(0.0, samples.Percentile(0.99), "empty");
            for (int i = 100; i >= 1; i--) samples.Add(i);
            samples.Add(5);
            samples.Sort();
            T.Equal(50.5, samples.Mean, "mean");
            T.Equal(99.0, samples.Percentile(0.99), "p99");
            T.Equal(100.0, samples.Percentile(1), "highest");
            T.Equal(1, samples.Lost, "says when it was too small");
        }

        [Test]
        static void AFightCanHaveAFullFloorAndALookInside()
        {
            var fight = Phase.Parse("fight90-free-parts");
            T.Check(fight.Place == "fight" && fight.Enemies == 90 && fight.OnFloor && fight.Parts && !fight.Look && !fight.BadLine, "fight90-free-parts");
            T.Check(Phase.Parse("fight90-120-look").Look, "fight90-120-look");
            T.Check(Phase.Parse("fight-120").Enemies == 0 && Phase.Parse("fight-120").Place == "fight", "fight-120 as before");
        }

        [Test]
        static void TheSlowestPicturesKeepTheirTime()
        {
            var samples = new Samples(10);
            T.Equal("", samples.Longest(3), "none");
            foreach (double ms in new[] { 5.0, 9.0, 5.0, 7.4, 5.0 }) samples.Add(ms);
            T.Equal("14:9.0,26:7.4", samples.Longest(2), "in their order, with their end");
            T.Equal(5, samples.Longest(9).Split(',').Length, "not more than there are");
        }

        [Test]
        static void TimesAreAddedByName()
        {
            var tally = new Tally();
            T.Equal("", tally.Text(10, 1000, 5), "none");
            tally.Add("a", 1000); tally.Add("b", 3000); tally.Add("a", 1000); tally.Add("c", 1);
            T.Equal("b:0.5:1.5,a:1:1", tally.Text(2, 1000, 2), "a picture, the longest first");
        }
    }
}
