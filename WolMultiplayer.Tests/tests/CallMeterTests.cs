using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class CallMeterTests
    {
        [Test]
        private static void ItSaysHowLongAllTookAndWhoMadeTheLongest()
        {
            var meter = new CallMeter();
            meter.Begin(100); meter.End(105, "enemy stream");
            meter.Begin(200);
            meter.Begin(210); meter.End(220, "inside"); // Broadcast calls Send
            meter.End(264, "send frame");
            meter.Begin(300); meter.End(301, "no stage");
            var took = meter.Take();
            T.Equal(70L, took.All, "all of them");
            T.Equal(64L, took.Longest, "the longest");
            T.Equal("send frame", took.By, "who made it");
            T.Equal(0L, meter.Take().All, "after it was taken");
            meter.End(400, "an end without a beginning");
            T.Equal(0L, meter.Take().All, "nothing from an end alone");
        }
    }
}
