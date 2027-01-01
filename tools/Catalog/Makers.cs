// Who makes the things that roll for themselves (kind "maker", "Type::method makes Thing"). A thing in the table of
// AttackDice.cs, for example ThrownItem with "ThrownItem: InitThrow", has no dice of its own: it takes them from the part of
// an attack that runs while it is made. Made by anything else it rolls on every screen for itself, although its own method
// stands in the table. The poison bombs of the earth archer landed beside each other that way.
// So each maker needs an answer: it is a part in the table, or only parts of the table call it, or it has a line in
// coverage/dice.tsv, written as here.
// A maker is a method that
//   - creates a component of that class or one derived from it, or takes the one on the body of an enemy or a wizard
//   - names the class's prefab, or the file of it; also one that only hands it on to a method that creates it
// A class that has such a thing on its own prefab (it takes it from itself, or has a field for it that no code fills) counts as
// such a thing: the trap of the ice archer is thrown by the ThrownItem beside it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

internal static class Makers
{
    /// <summary>How the catalog says that a maker is part of the table; the rest names the part.</summary>
    internal const string Within = "within ";

    /// <summary>
    /// One instruction. Method: as Dice.NameOf writes it. Coroutine: it is in the steps of one. Member: the field or method it
    /// names, Classes: the types given to a generic method, Text: a text in the code.
    /// </summary>
    internal readonly record struct Step(string Method, bool Coroutine, OpCode Code, string? Member, string[]? Classes, string? Text);

    /// <summary>A field of a class of the game whose type is one, too.</summary>
    internal readonly record struct Field(string Owner, string Name, string Type);

    private static readonly Regex Creates = new Regex("::(ChaosInst|Instantiate|AddComponent|GetComponent)$"), Takes = new Regex("::GetComponent$");
    private static readonly Regex Prefab = new Regex("^(.+)::(get_)?_?prefab(Large)?$", RegexOptions.IgnoreCase);
    private static readonly Regex PrefabFile = new Regex(@"/(\w+)\.prefab$");
    private static readonly Regex Standing = new Regex(@"\bthing is (\w+)");

    /// <summary>The table of AttackDice.cs, and which things have dice without a maker (its method Standing).</summary>
    internal sealed class Table
    {
        internal readonly HashSet<string> Parts = new HashSet<string>(); // Type::Method, Type::~Coroutine
        internal readonly HashSet<string> Types = new HashSet<string>(); // the outermost ones
        internal readonly HashSet<string> OfTheirOwn = new HashSet<string>();

        internal Table(string source)
        {
            foreach (Match line in Dice.AttackLine.Matches(source))
            {
                string type = line.Groups[1].Value.Replace('/', '+');
                Types.Add(type.Split('+')[0]);
                foreach (string method in line.Groups[2].Value.Split(' ')) Parts.Add(type + "::" + method);
            }
            foreach (Match thing in Standing.Matches(source)) OfTheirOwn.Add(thing.Groups[1].Value);
        }
    }

    private static string TypeOf(string method) => method.Substring(0, method.IndexOf("::", StringComparison.Ordinal));

    /// <param name="steps">The whole code of the game.</param>
    /// <param name="fields">Those that are not static.</param>
    /// <param name="basesOf">Every class of the game and the classes it is derived from.</param>
    /// <param name="isVirtual">Whether a method can be called by the name of the one it replaces. Its callers are not all known.</param>
    /// <returns>Each maker, and the part of the table within which it always runs, or null.</returns>
    internal static SortedDictionary<string, string?> Find(IReadOnlyList<Step> steps, IReadOnlyCollection<Field> fields, IReadOnlyDictionary<string, List<string>> basesOf,
        Table table, Func<string, bool> isVirtual)
    {
        // Enemies have dice of their own by their number, relics and wizards by the cast.
        // A state of Enemy itself in the table does not make it one: each relic that looks at an enemy that is there counted as its maker.
        bool IsMade(string type) => type != "Player" && type != "Enemy" && !table.OfTheirOwn.Contains(type)
            && basesOf.TryGetValue(type, out var its) && its.Contains("UnityEngine.MonoBehaviour") && !its.Contains("Enemy");
        var filled = steps.Where(s => s.Code == OpCodes.Stfld && s.Member != null).Select(s => s.Member!).ToHashSet();
        var parts = fields.Where(f => !filled.Contains(f.Owner + "::" + f.Name)).Select(f => (f.Owner, f.Type))
            .Concat(steps.Where(s => s.Classes != null && s.Member != null && Takes.IsMatch(s.Member)).SelectMany(s => s.Classes!.Select(c => (Owner: TypeOf(s.Method), Type: c))))
            .Where(p => IsMade(p.Owner)).Distinct().ToList();
        var needs = table.Types.Where(IsMade).ToHashSet();
        var things = new HashSet<string>();
        do things = basesOf.Where(c => IsMade(c.Key) && (needs.Contains(c.Key) || c.Value.Any(needs.Contains))).Select(c => c.Key).ToHashSet();
        while (parts.Count(p => things.Contains(p.Type) && needs.Add(p.Owner)) > 0);

        var made = new HashSet<(string Method, bool Coroutine, string Thing)>();
        var callers = new Dictionary<string, HashSet<(string Method, bool Coroutine)>>();
        var handedOn = new HashSet<string>(); // called through a delegate, at any time
        foreach (Step step in steps)
        {
            void Makes(string thing)
            {
                bool only = Prefab.Match(step.Method) is { Success: true } get && get.Groups[1].Value == thing;
                if (things.Contains(thing) && !only) made.Add((step.Method, step.Coroutine, thing));
            }
            if (step.Text != null && PrefabFile.Match(step.Text) is { Success: true } file) Makes(file.Groups[1].Value);
            if (step.Member == null) continue;
            if (step.Classes != null && Creates.IsMatch(step.Member) && !(Takes.IsMatch(step.Member) && things.Contains(TypeOf(step.Method)))) foreach (string thing in step.Classes) Makes(thing);
            if (Prefab.Match(step.Member) is { Success: true } prefab) Makes(prefab.Groups[1].Value);
            if (step.Code == OpCodes.Ldftn || step.Code == OpCodes.Ldvirtftn) handedOn.Add(step.Member);
            else if (step.Code.OperandType == OperandType.InlineMethod)
            {
                if (!callers.TryGetValue(step.Member, out var by)) callers[step.Member] = by = new HashSet<(string, bool)>();
                by.Add((step.Method, step.Coroutine));
            }
        }

        string? PartOf(string method, bool coroutine, HashSet<string> asked)
        {
            int cut = method.IndexOf("::", StringComparison.Ordinal) + 2;
            string part = coroutine ? method.Insert(cut, "~") : method;
            if (table.Parts.Contains(part)) return part;
            // A coroutine goes on after the one that started it.
            if (coroutine || handedOn.Contains(method) || isVirtual(method) || !callers.TryGetValue(method, out var by) || !asked.Add(method)) return null;
            string? first = null;
            foreach (var caller in by.OrderBy(c => c.Method, StringComparer.Ordinal))
            {
                string? its = PartOf(caller.Method, caller.Coroutine, asked);
                if (its == null) return null;
                first ??= its;
            }
            return first;
        }
        var found = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (method, coroutine, thing) in made)
        {
            string id = method + " makes " + thing;
            string? part = PartOf(method, coroutine, new HashSet<string>());
            found[id] = found.TryGetValue(id, out string? other) && other == null ? null : part; // in the coroutine and outside of it
        }
        return found;
    }
}
