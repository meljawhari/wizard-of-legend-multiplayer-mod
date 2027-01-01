// ThrottledLog (Network/ITransport.cs), ISSUES 167.
using System.Collections;
using System.Reflection;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ThrottledLogTests
    {
        // The clock belongs to the other tests as well, so it is the two seconds of this category that begin later or earlier.
        private static void Begins(string category, int laterMs)
        {
            var windows = (IDictionary)typeof(ThrottledLog).GetField("_windows", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            lock (windows)
            {
                var window = windows[category]!;
                var start = window.GetType().GetField("StartMs")!;
                start.SetValue(window, (long)start.GetValue(window)! + laterMs);
            }
        }

        [Test]
        private static void SaysHowMuchItLeftOut()
        {
            const int Hour = 3600000; // so the two seconds do not end on a busy computer
            for (int i = 0; i < 100; i++) { ThrottledLog.Warn("test-a", "a" + i); if (i == 0) Begins("test-a", Hour); }
            for (int i = 0; i < 100; i++) { ThrottledLog.Info("test-b", "b" + i, burst: 3); if (i == 0) Begins("test-b", Hour); }
            T.Equal("warn  a0|info  b0|info  b1|info  b2", string.Join("|", Plugin.Log.Drain()), "the first of each kind");
            Begins("test-a", -Hour - 2000);
            ThrottledLog.Warn("test-a", "again");
            T.Equal("warn  again (99 similar not shown)", string.Join("|", Plugin.Log.Drain()), "two seconds later");
        }

        [Test]
        private static void TextFromOthersIsOneShortPlainLine()
        {
            T.Equal("a?b??c", ThrottledLog.Printable("a\nb\r\u001bc"), "control characters");
            T.Equal(new string('x', 32) + "...", ThrottledLog.Printable(new string('x', 5000)), "length");
            T.Equal("12345...", ThrottledLog.Printable("123456", 5), "own limit");
            T.Equal("12345", ThrottledLog.Printable("12345", 5), "exactly at the limit");
        }
    }
}
