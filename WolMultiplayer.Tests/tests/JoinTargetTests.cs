// Network/JoinTarget.cs: what the player may type as an address (ISSUES 116).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class JoinTargetTests
    {
        [Test]
        private static void OnlyFourNumbersAreAnAddress()
        {
            foreach (string good in new[] { "127.0.0.1", "192.168.1.20", "10.0.0.255", "0.0.0.0" })
                T.Check(JoinTarget.IsAddress(good), good);
            foreach (string bad in new[] { "", "5", "1.2.3", "1.2.3.", ".1.2.3", "1.2.3.4.5", "1.2.3.256", "1..2.3",
                                           "192.168.1.2O", "localhost", "a.b.c.d", "::1", "1.2.3.4:7890" })
                T.Check(!JoinTarget.IsAddress(bad), $"\"{bad}\" is refused");
        }

        [Test]
        private static void PastedAddressesAreRead()
        {
            foreach (string good in new[] { "1.2.3.4", " 1.2.3.4 ", "1.2.3.4:7890", "1.2.3.4 : 7890" })
                T.Equal("1.2.3.4", JoinTarget.ReadAddress(good, 7890, out _), $"\"{good}\"");
            foreach (string bad in new[] { "", "1.2.3.4:", "1.2.3.4:7891", "1.2.3.47890.1", ":7890", "80::1", "::1", "1.2.3:7890" })
            {
                T.Check(JoinTarget.ReadAddress(bad, 7890, out string why) == null, $"\"{bad}\" is refused");
                T.Check(why.Contains(bad.StartsWith("1.2.3.4:") ? "always 7890" : "four numbers"), $"\"{bad}\": {why}");
            }
        }

        // Version 1.1.0 dialled whatever stood in the file, and a name leads to the host as well.
        [Test]
        private static void ANameFromTheFileStillLeadsToTheHost()
        {
            foreach (string good in new[] { "localhost", "myhost.example.net", "my-pc.local", "MYHOST.example.NET", "host7.example.org:7890" })
                T.Equal(good.Split(':')[0], JoinTarget.ReadAddress(good, 7890, out _), $"\"{good}\"");
            foreach (string bad in new[] { "192.168.1.2O", "a.b.c.d", "my host.net", "host..net", "http://host.net", "host.net/x", "-", "host.net:80" })
                T.Check(JoinTarget.ReadAddress(bad, 7890, out string why) == null && why.Length > 0, $"\"{bad}\" is refused");
        }

        [Test]
        private static void ALongNameFitsIntoItsLine()
        {
            T.Equal("192.168.100.200", JoinTarget.Shown("192.168.100.200"), "an address as it is");
            T.Equal(new string('a', 40), JoinTarget.Shown(new string('a', 40)), "just as long as the line");
            string shown = JoinTarget.Shown(new string('a', 240) + ".example.net");
            T.Check(shown.Length == 40 && shown.StartsWith("...a") && shown.EndsWith(".example.net"), shown);
        }

        private static OwnAddresses.Card Card(string name, bool gateway, params byte[] address) =>
            new OwnAddresses.Card { Name = name, HasGateway = gateway, Address = address };

        [Test]
        private static void TheLobbyShowsWhereFriendsReachTheHost()
        {
            var home = Card("Ethernet", true, 192, 168, 1, 20);
            var inside = Card("vEthernet (WSL)", false, 172, 20, 0, 1);
            T.Equal("At home: 192.168.1.20", OwnAddresses.Describe(new[] { inside, home }), "home, and a card for programs only");
            foreach (var tool in new[] { Card("Tailscale", false, 100, 80, 1, 2), Card("Radmin VPN", true, 26, 80, 1, 2), Card("ZeroTier", false, 10, 80, 1, 2) })
                T.Equal($"At home: 192.168.1.20  By VPN: {tool.Address[0]}.80.1.2", OwnAddresses.Describe(new[] { tool, home }), tool.Name);
            T.Equal("", OwnAddresses.Describe(new[] { Card("Ethernet", true, 85, 1, 2, 3), Card("Wi-Fi", false, 169, 254, 1, 1) }), "never a public one, nor one that leads nowhere");
            T.Equal("", OwnAddresses.Describe(new OwnAddresses.Card[0]), "none");
        }
    }
}
