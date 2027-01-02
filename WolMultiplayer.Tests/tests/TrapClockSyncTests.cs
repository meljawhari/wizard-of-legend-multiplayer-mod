// TrapClockSync.cs: the phases of the floor traps for a guest that joins.
using System.Reflection;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class TrapClockSyncTests
    {
        private static void Say(string clock, Hazard.ActivationState phase) =>
            typeof(Hazard).GetField(clock, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, phase);

        // The host has paused alone as its traps wound up. Its game counts nothing until it closes the menu, so whoever joins has to be told at once, and not as the pause ends
        // (pause-alone 2026-12-30_11-10-46: they wound up on the guest 13 s after the host's).
        [Test]
        private static void WhoJoinsDuringAPauseHearsOfTheTrapsAtOnce()
        {
            Session.Clear();
            try
            {
                Say("globalState", Hazard.ActivationState.Windup);
                Say("globalAltSec", Hazard.ActivationState.Activated);
                int port = Session.Host();
                using var guest = Peer.Joining(port, 11);
                Session.Until(() => guest.Count(MsgType.TrapClock) == 1, "the phases of the traps, which nothing counts"); // no HandleGlobalTime runs here
                T.Equal("1,0,2,0,0", string.Join(",", guest[MsgType.TrapClock]), "as they are on the host");
                using var second = Peer.Joining(port, 12);
                Session.Until(() => second.Count(MsgType.TrapClock) == 1, "the same for the next one");
                T.Equal(1, guest.Count(MsgType.TrapClock), "only who joins is told");
            }
            finally
            {
                Say("globalState", Hazard.ActivationState.Deactivated);
                Say("globalAltSec", Hazard.ActivationState.Deactivated);
                Session.Clear();
            }
        }
    }
}
