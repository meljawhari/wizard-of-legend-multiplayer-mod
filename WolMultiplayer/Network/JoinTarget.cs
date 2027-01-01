namespace WolMultiplayer.Network
{
    internal enum JoinKind : byte { Direct = 0, SteamHost = 1, Server = 2 }

    // What a guest joins. Transports accept the kinds they can dial and refuse the rest.
    internal sealed class JoinTarget
    {
        public JoinKind Kind;
        public string Address = "";
        public int Port;
        public ulong SteamId = 0;
        public string JoinSecret = "";

        public static JoinTarget Direct(string address, int port) =>
            new JoinTarget { Kind = JoinKind.Direct, Address = address, Port = port };

        /// <summary>Four numbers. TryParse alone would accept "1.2.3" and "5" as shorthand addresses.</summary>
        internal static bool IsAddress(string text) =>
            text.Split('.').Length == 4 && System.Net.IPAddress.TryParse(text, out _);

        private const int MostShown = 40;

        /// <summary>What a line on the screen has room for: of a long name the end, where one types.</summary>
        internal static string Shown(string text) => text.Length <= MostShown ? text : "..." + text.Substring(text.Length - MostShown + 3);

        /// <summary>The name of a computer, such as host.example.net. The options and the file can hold one, and version 1.1.0 dialled it. The
        /// last part is only letters, so that a slip in a number (192.168.1.2O) is still refused at once.</summary>
        internal static bool IsHostName(string text)
        {
            if (System.Uri.CheckHostName(text) != System.UriHostNameType.Dns) return false;
            string last = text.Substring(text.LastIndexOf('.') + 1);
            foreach (char c in last)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')) return false;
            return last.Length > 1;
        }

        /// <summary>
        /// The address in what somebody typed or pasted: spaces around it and our own port behind it do no harm. Null: none, and why.
        /// </summary>
        internal static string? ReadAddress(string typed, int port, out string why)
        {
            string text = typed.Trim();
            int colon = text.IndexOf(':');
            bool hasPort = colon > 0 && colon == text.LastIndexOf(':');
            string address = hasPort ? text.Substring(0, colon).Trim() : text;
            why = "";
            if (!IsAddress(address) && !IsHostName(address)) why = "That is not an address. It is four numbers, like 192.168.1.20";
            else if (hasPort && text.Substring(colon + 1).Trim() != port.ToString()) why = $"The port is always {port}. Type only the four numbers.";
            return why.Length == 0 ? address : null;
        }

        // For logs: never prints JoinSecret.
        public string Describe()
        {
            switch (Kind)
            {
                case JoinKind.SteamHost: return "a Steam host";
                case JoinKind.Server: return $"server {Address}:{Port}";
                default: return $"{Address}:{Port}";
            }
        }
    }
}
