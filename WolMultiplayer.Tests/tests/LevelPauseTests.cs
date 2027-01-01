// When a test may end the pause of a level that nobody walked into.
using System.IO;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class LevelPauseTests
    {
        [Test]
        private static void OnlyThePauseOfTheLevelIsEnded()
        {
            T.Check(LevelPause.Holds("Paused", "Paused"), "a level that was loaded directly");
            T.Check(!LevelPause.Holds("Paused", "Idle"), "a talk or a menu (room-npcs 2026-12-30_23-16-39, 650.5 s)");
            T.Check(!LevelPause.Holds("Idle", "Paused"), "not paused any more");
            T.Check(!LevelPause.Holds("Idle", "Idle"), "walking about");
        }

        // Whoever ends a pause because it lasted too long has to ask what kind it is.
        [Test]
        private static void EveryClockOfAPauseAsksWhichOneItIs()
        {
            if (!(SuiteTests.Root() is string root)) return;
            var clocks = Directory.GetFiles(Path.Combine(Path.Combine(root, "WolMultiplayer"), "AutoTest"), "*.cs").Where(file => File.ReadAllText(file).Contains("_pausedSince")).ToList();
            T.Check(clocks.Count >= 2, $"found {clocks.Count} of them");
            foreach (string file in clocks) T.Check(File.ReadAllText(file).Contains("LevelPause.Holds("), Path.GetFileName(file) + " takes a talk for the pause of a level");
        }
    }
}
