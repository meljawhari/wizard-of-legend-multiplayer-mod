// Diagnostics/TurnClock.cs: all rows of one look of the recorder have one time.
using System.IO;
using System.Linq;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class TurnClockTests
    {
        // A picture of 517 ms began at 58433. The look that saw its end began at 58950, and a garbage collection of 89 ms came before its row was stamped.
        [Test]
        private static void APauseInTheMiddleOfALookMovesNothing()
        {
            var clock = new TurnClock();
            T.Equal(58433L, clock.Read(58433), "between two looks it goes on");
            clock.Begin(58950);
            long lasted = clock.Read(58951) - 58433, stamped = clock.Read(59040);
            T.Equal(58433L, stamped - lasted, "when the picture began, as the comparison works it out");
            clock.End();
            T.Equal(59041L, clock.Read(59041), "after the look it goes on");
        }

        // Another reading of the clock beside this one brings the fault back.
        [Test]
        private static void TheRecorderReadsTheClockNowhereElse()
        {
            string file = File.ReadAllText(Path.Combine(HarnessTests.Repository(), "WolMultiplayer", "Diagnostics", "SyncRecorder.cs"));
            var lines = file.Split('\n').Where(l => l.Contains("NetManager.LocalClockMs")).Select(l => l.Trim()).ToList();
            T.Check(lines.Count == 2 && lines.All(l => l.Contains("_turn.")), "only through TurnClock: " + string.Join(" / ", lines.ToArray()));
            string look = File.ReadAllText(Path.Combine(HarnessTests.Repository(), "WolMultiplayer", "Diagnostics", "LookWatch.cs"));
            T.Check(!look.Contains("LocalClockMs") && !look.Contains("Stopwatch"), "a picture is measured by the recorder's clock");
        }
    }
}
