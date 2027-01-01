using System;
using System.IO;
using System.Linq;

namespace NetChaos.Tests
{
    internal static class ProfileTests
    {
        [Test]
        private static void ShippedProfiles_AreValid()
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "profiles");
            string[] expected = { "bandwidth-256k", "dropout-2s-on-mid-load", "dropout-8s-on-death",
                "dropout-8s-on-round-end", "dropout-on-boss-start", "dropout-on-death",
                "dropout-on-purchase", "dropout-on-round-end", "jitter-50", "lossy-5", "wan-100", "wan-200", "wifi-gaps" };
            var files = Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
            T.Equal(string.Join(" ", expected), string.Join(" ", files.Select(Path.GetFileNameWithoutExtension)), "profiles");
            foreach (string file in files)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                var profile = Profile.Parse(File.ReadAllText(file));
                int at = name.IndexOf("on-", StringComparison.Ordinal);
                if (name == "wifi-gaps")
                {
                    // Short silences by the clock, long enough apart that each is over before the next one.
                    var gaps = profile.Rules;
                    T.Check(gaps.Length > 20 && gaps.All(r => r.Action!.DropoutMs == 250), name + " has short silences");
                    T.Check(Enumerable.Range(1, gaps.Length - 1).All(i => gaps[i].AtMs - gaps[i - 1].AtMs == 5000), name + " has one every five seconds");
                }
                else if (at < 0) T.Equal(0, profile.Rules.Length, name + " has no rules");
                else T.Equal(name.Substring(at + 3), profile.Rules.Single().On, name + " waits for its moment");
                T.Equal(profile.ToString(), Profile.Parse(profile.ToString()).ToString(), name + " survives the log line");
            }
        }

        [Test]
        private static void HarnessLatencyProfile_IsValid()
        {
            // What run-autotest.ps1 -LatencyMs 200 writes.
            var p = Profile.Parse("{\"seed\":1,\"base\":{\"delayMs\":100,\"jitterMs\":0,\"lossPct\":0,\"dupPct\":0,\"reorderPct\":0,\"bandwidthKbps\":0},\"rules\":[]}\r\n");
            T.Equal<double?>(100, p.Base.DelayMs, "one-way delay");
        }

        [Test]
        private static void Mistakes_AreRefused()
        {
            foreach (string bad in new[]
            {
                "", "null", "[]", "{", "{\"base\":null}", "{\"rules\":[null]}",
                "{\"base\":{\"delay\":5}}", "{\"sead\":1}", "{\"base\":{\"delayMs\":\"5\"}}",
                "{\"base\":{\"delayMs\":-1}}", "{\"base\":{\"lossPct\":101}}", "{\"base\":{\"toHost\":{\"lossPct\":101}}}",
                "{\"base\":{\"toHost\":{\"toGuest\":{}}}}",
                "{\"rules\":[{\"action\":{\"dropoutMs\":5}}]}",
                "{\"rules\":[{\"on\":\"death\",\"atMs\":5,\"action\":{\"dropoutMs\":5}}]}",
                "{\"rules\":[{\"on\":\"deaht\",\"action\":{\"dropoutMs\":5}}]}",
                "{\"rules\":[{\"atMs\":-5,\"action\":{\"dropoutMs\":5}}]}",
                "{\"rules\":[{\"on\":\"death\"}]}",
                "{\"rules\":[{\"on\":\"death\",\"action\":{}}]}",
                "{\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":0}}]}",
                "{\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":5,\"forMs\":5}}]}",
                "{\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":5,\"set\":{}}}]}",
                "{\"rules\":[{\"on\":\"death\",\"action\":{\"set\":{\"lossPct\":-1}}}]}",
            })
                T.Throws<InvalidDataException>(() => Profile.Parse(bad), "refused: " + bad);
        }

        [Test]
        private static void Options_AsTheHarnessPassesThem()
        {
            var o = Options.Parse("--listen 7991 --target 7990 --control 7992 --profile a.json --log b.log".Split(' '));
            T.Equal(new Options(7991, 7990, 7992, "a.json", "b.log"), o, "options");
        }

        [Test]
        private static void Options_NeverAcceptAnAddress()
        {
            foreach (string bad in new[] { "0.0.0.0:7991", "192.168.1.5:7990", "127.0.0.1:7990", "example.com", "0", "-1", "65536", "" })
                foreach (string name in new[] { "--listen", "--target", "--control" })
                {
                    string[] args = "--listen 1 --target 2 --control 3 --profile a --log b".Split(' ');
                    args[Array.IndexOf(args, name) + 1] = bad;
                    string message = T.Throws<ArgumentException>(() => Options.Parse(args), $"{name} \"{bad}\"");
                    T.Check(message.Contains("only works inside this PC"), "says why");
                }
            foreach (string bad in new[] { "", "--listen", "--listen 1 --target 2 --control 3 --profile a", "--listen 1 --target 1 --control 3 --profile a --log b",
                "--listen 1 --target 2 --control 3 --profile a --log b --host x", "--listen 1 --listen 1 --target 2 --control 3 --profile a --log b" })
                T.Throws<ArgumentException>(() => Options.Parse(bad.Split(' ', StringSplitOptions.RemoveEmptyEntries)), "refused: " + bad);
        }
    }
}
