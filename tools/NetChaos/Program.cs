using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;

namespace NetChaos
{
    internal sealed record Options(int Listen, int Target, int Control, string ProfilePath, string LogPath)
    {
        internal const string Usage =
            "Usage: NetChaos --listen <port> --target <port> --control <port> --profile <file.json> --log <file>";

        internal static Options Parse(string[] args)
        {
            var values = new Dictionary<string, string>();
            string[] names = { "--listen", "--target", "--control", "--profile", "--log" };
            for (int i = 0; i < args.Length; i += 2)
            {
                if (!names.Contains(args[i]) || i + 1 == args.Length || !values.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException($"Unexpected \"{args[i]}\". {Usage}");
            }
            foreach (string name in names)
                if (!values.ContainsKey(name)) throw new ArgumentException($"{name} is missing. {Usage}");

            int listen = Port("--listen"), target = Port("--target"), control = Port("--control");
            if (listen == target || listen == control || target == control)
                throw new ArgumentException("The three ports must be different.");
            return new Options(listen, target, control, values["--profile"], values["--log"]);

            int Port(string name) =>
                int.TryParse(values[name], NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port >= 1 && port <= 65535
                    ? port
                    : throw new ArgumentException($"{name} must be a port number from 1 to 65535. NetChaos only works inside this PC (127.0.0.1), so it takes no address.");
        }
    }

    internal static class Program
    {
        // Runs until the process is stopped. Exit code 1: it could not start; the reason is printed
        // and, because the harness starts it without a window, also written to the log.
        private static int Main(string[] args)
        {
            Options options;
            try { options = Options.Parse(args); }
            catch (ArgumentException e) { Console.Error.WriteLine(e.Message); return 1; }

            StreamWriter? log = null;
            try
            {
                log = new StreamWriter(new FileStream(options.LogPath, FileMode.Create, FileAccess.Write, FileShare.Read));
                var profile = Profile.Parse(File.ReadAllText(options.ProfilePath));
                using var proxy = new ChaosProxy(options.Listen, options.Target, options.Control, profile, log);
                Console.WriteLine($"NetChaos: 127.0.0.1:{options.Listen} -> 127.0.0.1:{options.Target}, control {options.Control}");
                Thread.Sleep(Timeout.Infinite);
                return 0;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is SocketException)
            {
                Console.Error.WriteLine(e.Message);
                log?.WriteLine("could not start: " + e.Message);
                log?.Dispose();
                return 1;
            }
        }
    }
}
