// A relic that a test gives to a wizard on the host at one moment and on the guest at another.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // hurt-relics-versus 2026-12-30_16-14-01: a wait of up to 4 s had come between the host's gift and the order at which the guest gives the relic to itself. The comparison showed four
    // rows that no player could see. A test gives relics in one of two ways: on the host alone, and the mod tells the guests (co-op), or at an order, which every screen obeys. One that
    // does both can give the same relic twice, so it is named here, with what keeps the two together.
    internal static class GivenTwiceTests
    {
        private static readonly Dictionary<string, string> Both = new Dictionary<string, string>
        {
            { "HurtRelicsProof.cs", "in versus nobody tells the guest: the host gives the relic right before the order, with no wait between (Recovered comes first)" },
            { "HostCountsProof.cs", "on purpose: lose and find set the guest's screen apart, and the host's word has to put it right" },
        };

        private static readonly Regex Head = new Regex(@"^        (?:(?:public|private|protected|internal|static|override|sealed|virtual)\s+)+\S.*?\b(\w+)\(");
        private static readonly Regex Gift = new Regex(@"\.AddItem\(|FoundRelic\.Give\(|Wardrobe\.PutOn\(");
        private static readonly Regex Word = new Regex(@"\b(\w+)\(");

        /// <summary>Whether this code gives relics in what an order starts as well as elsewhere.</summary>
        private static bool GivesInBothWays(IEnumerable<string> code)
        {
            var bodies = new Dictionary<string, List<string>>();
            string method = "";
            foreach (string line in code)
            {
                var head = Head.Match(line);
                if (head.Success) method = head.Groups[1].Value;
                if (method == "" || line.TrimStart().StartsWith("//")) continue;
                if (!bodies.TryGetValue(method, out var body)) bodies[method] = body = new List<string>();
                body.Add(line);
            }
            if (!bodies.ContainsKey("Obey")) return false;
            var obeyed = new HashSet<string> { "Obey" };
            var next = new Queue<string>(obeyed);
            while (next.Count > 0)
                foreach (string line in bodies[next.Dequeue()])
                    foreach (Match word in Word.Matches(line))
                        if (bodies.ContainsKey(word.Groups[1].Value) && obeyed.Add(word.Groups[1].Value)) next.Enqueue(word.Groups[1].Value);
            var givers = bodies.Where(b => b.Value.Any(line => Gift.IsMatch(line))).Select(b => b.Key).ToList();
            return givers.Any(obeyed.Contains) && givers.Any(g => !obeyed.Contains(g));
        }

        [Test]
        private static void ARelicIsGivenOnTheHostOrAtAnOrder()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var found = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs").Where(f => Gift.IsMatch(File.ReadAllText(f)) && GivesInBothWays(File.ReadAllLines(f))).Select(Path.GetFileName).ToList();
            T.Equal("", string.Join(", ", found.Where(f => !Both.ContainsKey(f!)).ToArray()),
                "these give relics on the host and at an order too: use one way, or name the file in GivenTwiceTests with what keeps the two together");
            T.Equal("", string.Join(", ", Both.Keys.Where(f => !found.Contains(f)).ToArray()), "named, but they no longer do both: take the line out");
        }

        [Test]
        private static void ItTellsTheTwoWaysApart()
        {
            const string play = "        protected override IEnumerator Play()", obey = "        protected override void Obey(string[] order, bool isNew, float now)", helper = "        private static void Dress(int slot)";
            const string gives = "            Wizard(1).inventory.AddItem(id, false, true);";
            T.Check(GivesInBothWays(new[] { play, gives, obey, gives }), "the host, and the guest at an order");
            T.Check(GivesInBothWays(new[] { play, gives, obey, "            Dress(1);", helper, gives }), "the order calls a method that gives");
            T.Check(!GivesInBothWays(new[] { play, gives, obey, "            Answer(order);" }), "the host alone");
            T.Check(!GivesInBothWays(new[] { play, "            Order(\"give\");", obey, gives }), "at an order alone");
            T.Check(!GivesInBothWays(new[] { play, gives, obey, "            // Wizard(1).inventory.AddItem(id);" }), "a remark gives nothing");
        }
    }
}
