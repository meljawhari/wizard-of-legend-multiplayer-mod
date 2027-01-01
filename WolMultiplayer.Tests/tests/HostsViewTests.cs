// AutoTest/HostsView.cs
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class HostsViewTests
    {
        // landing-cut-versus 2026-12-31_23-35-05: the host's last view before it stood still from 82.332 to 88.823 s.
        [Test]
        private static void AViewFromBeforeAStandstillSaysNothing()
        {
            T.Check(!HostsView.IsOld(82.40f, 82.30f), "the next one is due in a tenth of a second");
            T.Check(!HostsView.IsOld(83.25f, 82.30f), "some are missing: the last one still counts");
            T.Check(HostsView.IsOld(84.30f, 82.30f), "two seconds without one");
            T.Check(HostsView.IsOld(88.80f, 82.30f), "at the end of the standstill");
            T.Check(!HostsView.IsOld(88.90f, 88.90f), "the host tells again");
        }
    }
}
