using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class FrameRateWindowTests
    {
        private const float Frame = 1f / 60f;
        private const double Work = 5; // ms

        // Ordinary frames until the window is full, with one long frame after the tenth.
        private static float PerSec(FrameRateWindow window, float longSec, double workedMs, double modMs = 1, bool workedBefore = false)
        {
            window.Restart();
            for (int i = 0; i < 10000; i++)
            {
                bool isLong = i == 10;
                double cpu = isLong && !workedBefore || i == 9 && workedBefore ? workedMs : Work;
                if (window.Frame(isLong ? longSec : Frame, cpu, isLong ? modMs : 1, out float perSec, out _)) return perSec;
            }
            return float.NaN;
        }

        // swing-turn-versus 2026-12-30_00-48-33: 7 s in which the thread only waited, as the computer was full.
        [Test]
        private static void AComputerThatStandsStillIsNotASlowMod()
        {
            var window = new FrameRateWindow();
            float perSec = PerSec(window, 7.3f, 0);
            T.Check(perSec > 55f, $"{perSec}");
            T.Equal(7.3f, window.LeftOut, "and it is said");
        }

        [Test]
        private static void AFrameThatWorkedForLongCounts()
        {
            T.Check(PerSec(new FrameRateWindow(), 9.5f, 9000) < 15f, "in the frame itself");
            T.Check(PerSec(new FrameRateWindow(), 9.5f, 9000, workedBefore: true) < 15f, "in the stages before this one");
        }

        [Test]
        private static void AStageOfTheModThatWaitsCounts() => T.Check(PerSec(new FrameRateWindow(), 9.5f, 0, modMs: 9400) < 15f, "a lock, for example");

        [Test]
        private static void ManySlowFramesCount()
        {
            var window = new FrameRateWindow();
            float perSec = 0f;
            for (int i = 0; i < 1000 && !window.Frame(0.1f, 1, 1, out perSec, out _); i++) { }
            T.Check(perSec < 15f, $"{perSec}");
        }

        // slow-guest and slow-host 2026-12-30: 15 pictures a second, as asked for, were a breach.
        [Test]
        private static void ATestThatAsksForFewerFramesIsMeasuredByThem()
        {
            foreach (int cap in new[] { 0, -1, 30, 60, 144 }) T.Equal(15f, FrameRateWindow.LimitFor(cap), $"cap {cap}");
            T.Equal(7.5f, FrameRateWindow.LimitFor(15), "half of them");
            T.Check(Steady(1f / 15f) >= FrameRateWindow.LimitFor(15), "as fast as it was asked to be");
            T.Check(Steady(1f / 3f) < FrameRateWindow.LimitFor(15), "far slower than that still counts");
            T.Check(Steady(1f / 14f) < FrameRateWindow.LimitFor(60), "and so do 14 in a test that did not ask for it");
        }

        private static float Steady(float frameSec)
        {
            var window = new FrameRateWindow();
            float perSec;
            while (!window.Frame(frameSec, Work, 1, out perSec, out _)) { }
            return perSec;
        }

        [Test]
        private static void NotMoreThanSomeOfThemAreLeftOut()
        {
            var window = new FrameRateWindow();
            for (int i = 0; i < 2; i++) T.Check(PerSec(window, 9.5f, 0) > 55f, $"number {i + 1}");
            T.Check(PerSec(window, 9.5f, 0) < 15f, "the third");
        }
    }
}
