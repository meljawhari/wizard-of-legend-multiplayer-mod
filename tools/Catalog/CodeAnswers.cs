// Places in the game's code that need an answer each, because a session breaks what they take for granted. One table per
// kind in coverage/: thing, answer, where or why. A thing is a method, or a type for all its methods; the method's own line counts first.
//   handled    the mod sees to it; the third field begins with the file that does
//   harmless   right for a session as it is
//   unused     no player can come across it
// - two-players.tsv: code for two players (TwoPlayers.cs)
// - nearest.tsv: code that picks whoever is near, on each screen by its own picture (OwnChoices.cs)
// - own-save.tsv: code that asks what this computer's own save has, and each achievement that it gives: only a line of its own answers for one (OwnChoices.cs)
// - touch.tsv: what an attack does once it has touched somebody, and what the engine calls at a touch (OwnChoices.cs)
// - moves.tsv: arcana, dashes and relics that move their wizard by themselves (OwnChoices.cs)
// - aims.tsv: arcana and enemies that take the aim after their beginning, enemies that go by where a wizard stands, and who asks whether a wall is in the way (OwnChoices.cs)
// - strikes.tsv: what hurts without having got its data anew, and how the recording has it all the same (OwnChoices.cs)
// - late.tsv: arcana that strike a while after they were cast, or that go by whether a blow ends them (OwnChoices.cs)
// - lasting.tsv: what a touch changes in a wizard's cast and no later cast sets anew (OwnChoices.cs)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal sealed class CodeAnswers
{
    internal static readonly string[] Kinds = { "two-players", "nearest", "own-save", "touch", "moves", "aims", "lasting", "strikes", "late" };

    internal readonly string File;
    private readonly Dictionary<string, (bool Handled, string Text)> _all = new Dictionary<string, (bool, string)>();

    /// <exception cref="InvalidDataException">A line is wrong, or names a file that is not there.</exception>
    internal CodeAnswers(string root, string kind)
    {
        File = "coverage/" + kind + ".tsv";
        string table = Path.Combine(root, "coverage", kind + ".tsv");
        if (!System.IO.File.Exists(table)) return;
        foreach (string line in System.IO.File.ReadAllLines(table))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] p = line.Split('\t');
            if (p.Length != 3 || p.Any(string.IsNullOrWhiteSpace) || !new[] { "handled", "harmless", "unused" }.Contains(p[1]))
                throw new InvalidDataException(File + ": need method, answer and where or why, separated by tabs: " + line);
            string file = p[2].Split(' ')[0].TrimEnd(',', ':');
            if (p[1] == "handled" && !System.IO.File.Exists(Path.Combine(root, "WolMultiplayer", file)))
                throw new InvalidDataException($"{File}: no file {file} in WolMultiplayer: {line}");
            if (!_all.TryAdd(p[0], (p[1] == "handled", p[1] + ": " + p[2]))) throw new InvalidDataException(File + ": twice: " + p[0]);
        }
    }

    internal int Count => _all.Count;
    internal IEnumerable<string> Things => _all.Keys;

    /// <summary>The line that answers for this method, or null.</summary>
    internal string? For(string method)
    {
        if (_all.ContainsKey(method)) return method;
        if (method.Contains(OwnChoices.Gives)) return null;
        string type = method.Substring(0, Math.Max(0, method.IndexOf("::")));
        return _all.ContainsKey(type) ? type : null;
    }

    internal bool Handled(string thing) => _all[thing].Handled;
    internal string Text(string thing) => _all[thing].Text;
}
