using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LineSilenceTests
    {
        // boss-sync 2026-12-28_02-10-46: answers to pings only, up to 508 ms apart, until the wizards came at 23.5 s.
        [Test]
        private static void WithoutWizardsTheHostHasNothingToSend()
        {
            var line = new LineSilence();
            T.Equal(0, line.Counts(508, false, 21830), "nobody there");
            T.Equal(0, line.Counts(138, true, 23535), "the first news of them ends a silence from before");
            T.Equal(16, line.Counts(16, true, 23551), "from then on");
            T.Equal(41, line.Counts(300, true, 23576), "only the part since they came");
        }

        [Test]
        private static void ALineThatFallsSilentInPlayIsSeenWhole()
        {
            var line = new LineSilence();
            line.Counts(0, true, 1000);
            T.Equal(280, line.Counts(280, true, 45000), "in play");
            T.Equal(0, line.Counts(400, false, 60000), "between two rounds");
            line.Counts(0, true, 61000);
            T.Equal(170, line.Counts(170, true, 62000), "in the next round");
        }
    }
}
