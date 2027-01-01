using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // Network/Greeters.cs: who has come out in the hub is the same on every screen.
    internal static class GreetersTests
    {
        [Test]
        private static void WhoComesOutOnAGuestsScreenComesOutOnTheHostsAndTheOtherGuests()
        {
            var host = new Greeters();
            var first = new Greeters();
            var second = new Greeters();
            T.Check(first.GuestNews(Greeters.Ward) == Greeters.Ward, "the guest tells");
            host.HearGuest(Greeters.Ward);
            T.Check(host.Due(0) == Greeters.Ward, "it comes out on the host's");
            host.CameOut(Greeters.Ward);
            T.Check(host.HostNews(Greeters.Ward) == null, "what came by another's word is not the host's own news");
            second.HearHost(Greeters.Ward);
            T.Check(second.Due(0) == Greeters.Ward, "and on the second guest's");
            second.CameOut(Greeters.Ward);
            T.Check(second.GuestNews(Greeters.Ward) == null && first.GuestNews(Greeters.Ward) == null, "nobody says it again");
        }

        [Test]
        private static void TheHostTellsTheSetWheneverItChanges()
        {
            var host = new Greeters();
            T.Check(host.HostNews(0) == null, "nobody yet");
            T.Check(host.HostNews(Greeters.Tomi) == Greeters.Tomi, "one");
            T.Check(host.HostNews(Greeters.Tomi) == null, "once");
            T.Check(host.HostNews(Greeters.Tomi | Greeters.Mimi) == (Greeters.Tomi | Greeters.Mimi), "two");
            T.Check(host.HostNews(0) == 0, "a new floor: nobody, and that is told too");
        }

        [Test]
        private static void AGuestDoesNotWaitForWhomTheHostNoLongerNames()
        {
            var guest = new Greeters();
            guest.HearHost(Greeters.All);
            T.Check(guest.Due(Greeters.Tomi) == (Greeters.Mimi | Greeters.Ward), "those not here yet");
            guest.HearHost(0);
            T.Check(guest.Due(0) == 0, "none");
        }

        [Test]
        private static void WhatCannotBeIsRefused()
        {
            T.Check(Greeters.Read(Greeters.Write(Greeters.All)) == Greeters.All, "there and back");
            T.Throws<InvalidDataException>(() => Greeters.Read(new byte[] { 8 }), "an unknown one");
            T.Throws<InvalidDataException>(() => Greeters.Read(new byte[0]), "nothing");
        }
    }
}
