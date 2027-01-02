// Invites of friends that wait for an answer. Made-up friends; no Steam call.
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ReceivedInvitesTests
    {
        private static string Names(ReceivedInvites all) => string.Join(" ", all.All.Select(one => one.Name).ToArray());

        [Test]
        public static void NewestFirstAndOneForEachFriend()
        {
            long now = 0;
            var all = new ReceivedInvites(() => now);
            T.Check(all.Add(1, 100, "Anton") && all.Add(2, 200, "Berta") && all.Add(1, 101, "Anton"), "each says something new");
            T.Equal("Anton Berta", Names(all), "a newer invite replaces the friend's older one");
            T.Equal(101UL, all.All[0].Lobby, "and leads to the newer lobby");
            T.Check(!all.Add(1, 101, "Anton"), "the same once more");
            now += 40000;
            T.Check(all.Add(1, 101, "Anton"), "the same a good while later asks again");
            T.Check(!all.Add(0, 5, "x") && !all.Add(5, 0, "x"), "nobody, or nowhere");
            T.Equal(2, all.All.Count, "invites");
            for (ulong i = 10; i < 30; i++) all.Add(i, i * 10, "");
            T.Equal(ReceivedInvites.Most, all.All.Count, "at most");
            T.Equal(ReceivedInvites.Somebody, all.All[0].Name, "without a name");
        }

        [Test]
        public static void AskedOnceAndThenItWaits()
        {
            var all = new ReceivedInvites(() => 0);
            all.Open();
            T.Check(!all.IsOpen && !all.Unseen, "nothing to show");
            all.Add(1, 100, "Anton");
            T.Check(all.Unseen, "to be shown");
            all.Open();
            T.Equal("Anton invites you to their game.", all.Status, "one");
            T.Equal("Join", all.LabelOf(all.All[0]), "line of one");
            all.Add(2, 200, "Berta");
            T.Equal("2 friends invite you. Choose whom to join.", all.Status, "two");
            T.Equal("Berta", all.LabelOf(all.All[0]), "line of two");
            all.Close();
            T.Check(!all.IsOpen && !all.Unseen && all.All.Count == 2, "Not Now keeps them and does not ask again by itself");
        }

        [Test]
        public static void AcceptedInBothWindowsItIsGoneOnce()
        {
            long now = 0;
            var all = new ReceivedInvites(() => now);
            all.Add(1, 100, "Anton");
            all.Add(2, 200, "Berta");
            all.Open();
            all.Followed(100);
            T.Equal("Berta", Names(all), "the other one stays");
            T.Check(!all.IsOpen, "the window closes");
            T.Check(!all.Add(1, 100, "Anton"), "Steam's word of the same invite comes late");
            now += 11000;
            T.Check(all.Add(1, 100, "Anton"), "invited anew later");
        }
    }
}
