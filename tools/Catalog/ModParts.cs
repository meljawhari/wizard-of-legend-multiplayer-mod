// What the mod itself has: options, message types and features, read from its source. Each needs a test
// that names it: a scenario (AutoTest/) or a unit test (WolMultiplayer.Tests/). A name proves little: what
// stands in coverage/shown-by.tsv needs its proof instead (ShownBy.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class ModParts
{
    private static readonly Regex Setting = new Regex(@"new SettingDef\s*\{.*?\bKey = ""(\w+)""", RegexOptions.Singleline);
    private static readonly Regex MsgTypes = new Regex(@"enum MsgType\b.*?\n    \}", RegexOptions.Singleline);
    private static readonly Regex MsgNumber = new Regex(@"^\s*(\w+)\s*=\s*0x", RegexOptions.Multiline);
    private static readonly Regex Feature = new Regex(@"^\s*\[ModFeature\].*?\bclass (\w+)", RegexOptions.Singleline | RegexOptions.Multiline);

    private static readonly Regex RunNumber = new Regex(@"^\s*(?:Add|Flag|OnFloor)\(""(\w+)"",(.*)$", RegexOptions.Multiline);
    private static readonly Regex Field = new Regex(@"\b([A-Z]\w+)\.(\w+)");

    internal static bool Has(string kind) => kind == "setting" || kind == "message" || kind == "feature";

    internal static void Add(string root, HashSet<(string Kind, string Id, string Source)> rows)
    {
        string mod = Path.Combine(root, "WolMultiplayer"), tests = Path.Combine(mod, "AutoTest");
        foreach (string file in Sources(mod).Where(f => !f.StartsWith(tests)))
        {
            string text = File.ReadAllText(file);
            void All(string kind, Regex what, string where)
            {
                foreach (Match m in what.Matches(where)) rows.Add((kind, m.Groups[1].Value, "mod"));
            }
            All("setting", Setting, text);
            All("feature", Feature, text);
            All("message", MsgNumber, MsgTypes.Match(text).Value);
        }
    }

    /// <summary>The fields of the game that each "run" record is made of, from the lines of RunRecorder.cs. "slow" is written
    /// while the game's own slow motion goes on.</summary>
    internal static ILookup<string, string> RunFields(string root)
    {
        var fields = new List<(string Record, string Field)> { ("slow", "TimeScaleController::delayInProgress") };
        string file = Path.Combine(root, "WolMultiplayer", "Diagnostics", "RunRecorder.cs");
        foreach (Match line in RunNumber.Matches(File.Exists(file) ? File.ReadAllText(file) : ""))
            foreach (Match field in Field.Matches(line.Groups[2].Value))
                fields.Add((line.Groups[1].Value, field.Groups[1].Value + "::" + field.Groups[2].Value));
        return fields.ToLookup(f => f.Record, f => f.Field);
    }

    /// <summary>The first test file that names each word; for a message, "MsgType." and the word.</summary>
    internal static Dictionary<(string Kind, string Id), string> Named(string root, IEnumerable<(string Kind, string Id)> parts)
    {
        var files = Sources(Path.Combine(root, "WolMultiplayer", "AutoTest")).Concat(Sources(Path.Combine(root, "WolMultiplayer.Tests")))
            .Select(f => (Name: Path.GetFileName(f), Text: File.ReadAllText(f))).ToList();
        var named = new Dictionary<(string, string), string>();
        foreach (var part in parts)
        {
            var word = new Regex((part.Kind == "message" ? @"\bMsgType\." : @"\b") + Regex.Escape(part.Id) + @"\b");
            string? name = files.FirstOrDefault(f => word.IsMatch(f.Text)).Name;
            if (name != null) named[part] = name;
        }
        return named;
    }

    private static IEnumerable<string> Sources(string folder) => !Directory.Exists(folder) ? Array.Empty<string>()
        : Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]")).OrderBy(f => f, StringComparer.Ordinal);
}
