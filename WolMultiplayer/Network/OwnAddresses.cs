using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The addresses under which friends reach this computer, for the host's lobby: at home, and by a virtual LAN tool. Only from the
    /// computer's own list. The public one is not in it, and nobody outside is asked for it. No Unity type: the unit tests link it.
    /// </summary>
    internal static class OwnAddresses
    {
        internal struct Card
        {
            public string Name;
            public byte[] Address; // IPv4
            public bool HasGateway;
        }

        private static readonly string[] Inside = { "VirtualBox", "VMware", "vEthernet", "Hyper-V", "WSL", "docker" }; // only for programs on this computer

        private static volatile string _text = "";
        private static bool _busy;

        /// <summary>"" = none found, or still looking.</summary>
        internal static string Text => _text;

        /// <summary>Looks again, on a thread of its own: it can take a while.</summary>
        internal static void Look()
        {
            if (_busy) return;
            _busy = true;
            NetThread.Start("own addresses", () =>
            {
                try { _text = Describe(Cards()); }
                catch (Exception e) { Plugin.Log.LogWarning($"[Net] This computer's addresses are not known: {e.Message}"); }
                finally { _busy = false; }
            });
        }

        private static List<Card> Cards()
        {
            var cards = new List<Card>();
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var all = card.GetIPProperties();
                bool gateway = false;
                foreach (var g in all.GatewayAddresses)
                    gateway |= g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any);
                foreach (var one in all.UnicastAddresses)
                    if (one.Address.AddressFamily == AddressFamily.InterNetwork)
                        cards.Add(new Card { Name = card.Name + " " + card.Description, Address = one.Address.GetAddressBytes(), HasGateway = gateway });
            }
            return cards;
        }

        /// <summary>At most one of each kind, so that it fits on a line. A public address is not shown: others may see the screen.</summary>
        internal static string Describe(IEnumerable<Card> cards)
        {
            string home = "", tool = "";
            foreach (var card in cards)
            {
                byte[] a = card.Address;
                if (Array.Exists(Inside, word => card.Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                bool isPrivate = a[0] == 10 || (a[0] == 172 && a[1] >= 16 && a[1] < 32) || (a[0] == 192 && a[1] == 168);
                // Tailscale, Hamachi and Radmin VPN have ranges of their own; ZeroTier has a private one without a way out.
                bool isTool = (a[0] == 100 && a[1] >= 64 && a[1] < 128) || a[0] == 25 || a[0] == 26 || (isPrivate && !card.HasGateway);
                string text = new IPAddress(a).ToString();
                if (isTool) { if (tool == "") tool = text; }
                else if (isPrivate && home == "") home = text;
            }
            if (home != "" && tool != "") return $"At home: {home}  By VPN: {tool}";
            return home != "" ? "At home: " + home : tool != "" ? "By VPN: " + tool : "";
        }
    }
}
