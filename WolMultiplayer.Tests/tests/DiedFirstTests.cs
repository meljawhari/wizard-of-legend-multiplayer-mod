using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class DiedFirstTests
    {
        [Test]
        private static void OneWithoutHealthAtTheFirstNewsOfItsFallHadDied()
        {
            var wizard = new DiedFirst();
            T.Check(!wizard.Hear(false, 422), "it casts");
            T.Check(wizard.Hear(true, 0) && wizard.Hear(true, 0), "it died over the pit, and every news of that fall says so");
            T.Check(!wizard.Hear(false, 0), "it lies there: that is no fall");
            T.Check(!wizard.Hear(false, 500) && !wizard.Hear(true, 500), "it stands again, and falls alive");
        }

        [Test]
        private static void OneThatTheFallKillsHadNotDiedBefore()
        {
            var wizard = new DiedFirst();
            T.Check(!wizard.Hear(true, 20) && !wizard.Hear(true, 0), "its health goes at the end of the fall");
            T.Check(!wizard.Hear(false, 0), "it lies there");
        }
    }
}
