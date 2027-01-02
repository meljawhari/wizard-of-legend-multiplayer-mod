// The game's methods that roll dice (kind "dice", Type::method). Every screen rolls for itself, so each needs an
// answer. The tables of AttackDice.cs and SharedDice.cs in the mod give one for what they cover; all others stand
// in coverage/dice.tsv: thing, answer, where or why. A thing is a method, or a type for all its methods and those of
// the types inside it; the longest one that fits counts. Answers:
//   synced   the host's result reaches the others; the third field begins with the file of the mod that does it
//   same     rolled the same on every screen; also with the file
//   host     only the host's roll does anything; also with the file
//   looks    only looks or sounds
// A method that rolls the length of a clock (Clock) needs a line of its own if the answer is "looks": what comes at another time comes at another place if
// the thing moves. The boulders of a shield stood under the "looks" of their type, and their dust came 3 units away from the host's.
// "host" for a type does not answer for the OnEnter of a state: a guest's copy enters the state too, and rolls there. Each has its own line
// (DiagonalDashState stood under "the host's", and a guest's lancer leapt to the other side).
//   unused   no player can come across it, or it never gets to the roll
// Makers of things that roll (Makers.cs) have lines there too, "Type::method makes Thing" with the same answers. Only a line
// for exactly that maker and thing counts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class Dice
{
    /// <summary>Third field of the catalog for a method that rolls the length of a clock.</summary>
    internal const string Clock = "clock";

    private static readonly string[] WithFile = { "synced", "same", "host" }, WithReason = { "looks", "unused" };
    internal static readonly Regex AttackLine = new Regex(@"^\s*""([\w/]+): ([\w~ ]+)"",", RegexOptions.Multiline);
    private static readonly Regex SharedLine = new Regex(@"\bShare\(typeof\((\w+)\), (?:""|nameof\((?:\w+\.)+)(\w+)[""\)]");

    internal sealed class Answers
    {
        private readonly Dictionary<string, (string Answer, string Where)> _all = new Dictionary<string, (string, string)>();

        /// <exception cref="InvalidDataException">A line is wrong, or names a file that is not there.</exception>
        internal Answers(string root)
        {
            string mod = Path.Combine(root, "WolMultiplayer"), table = Path.Combine(root, "coverage", "dice.tsv");
            foreach (Match line in Read(Path.Combine(mod, "AttackDice.cs"), AttackLine))
                foreach (string method in line.Groups[2].Value.Split(' '))
                    _all[line.Groups[1].Value.Replace('/', '+') + "::" + method.TrimStart('~')] = ("same", "AttackDice.cs");
            foreach (Match line in Read(Path.Combine(mod, "SharedDice.cs"), SharedLine))
                _all[line.Groups[1].Value + "::" + line.Groups[2].Value] = ("same", "SharedDice.cs");
            if (!File.Exists(table)) return;
            foreach (string line in File.ReadAllLines(table))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('\t');
                if (p.Length != 3 || p.Any(string.IsNullOrWhiteSpace) || !WithFile.Concat(WithReason).Contains(p[1]))
                    throw new InvalidDataException("coverage/dice.tsv: need thing, answer and where or why, separated by tabs: " + line);
                string file = p[2].Split(' ')[0].TrimEnd(',', ':');
                if (WithFile.Contains(p[1]) && !File.Exists(Path.Combine(mod, file)))
                    throw new InvalidDataException($"coverage/dice.tsv: no file {file} in WolMultiplayer: {line}");
                _all[p[0]] = (p[1], p[2]);
                InTable.Add(p[0]);
            }
        }

        /// <summary>The things of coverage/dice.tsv.</summary>
        internal readonly List<string> InTable = new List<string>();

        /// <summary>The longest thing that covers this method, or null.</summary>
        internal string? For(string method)
        {
            for (string thing = method; ;)
            {
                if (_all.TryGetValue(thing, out var answer) && (thing == method || answer.Answer != "host" || !method.EndsWith("State::OnEnter"))) return thing;
                int cut = Math.Max(thing.LastIndexOf("::"), thing.LastIndexOf('+'));
                if (cut < 0) return null;
                thing = thing.Substring(0, cut);
            }
        }

        /// <summary>The line for this maker of a thing that rolls, or null. What answers for the method itself does not count.</summary>
        internal string? ForMaker(string maker) => _all.ContainsKey(maker) ? maker : null;

        internal bool OnlyLooksOrUnused(string thing) => WithReason.Contains(_all[thing].Answer);
        /// <summary>It rolls the length of a clock, and only a line for the whole type says that this is "looks".</summary>
        internal bool ClockUnderAType(string method, string thing) => thing != method && _all[thing].Answer == "looks";

        internal string Text(string thing) => _all[thing].Answer + ": " + _all[thing].Where;

        private static IEnumerable<Match> Read(string file, Regex line) =>
            File.Exists(file) ? line.Matches(File.ReadAllText(file)) : Enumerable.Empty<Match>();
    }

    /// <summary>The method as written in the source: a coroutine and a local function count for the method they are in.</summary>
    internal static string NameOf(string type, string method)
    {
        Match inner = Regex.Match(type, @"^(.*)\+<(\w+)>c__\w+$");
        if (inner.Success) return inner.Groups[1].Value + "::" + inner.Groups[2].Value;
        Match local = Regex.Match(method, @"^<(\w+)>m__\w+$");
        return type + "::" + (local.Success ? local.Groups[1].Value : method);
    }
}
