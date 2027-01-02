using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Mono.Cecil;

namespace WolMultiplayer.SameProgram
{
    /// <summary>
    /// Is the mod still the same program after its lookups by name were turned into direct access to the game's private members? docs/BUILDING.md, "The game's private members".
    ///   dotnet run --project tools/SameProgram -- before.dll after.dll [blind] [only=Class,Class] [show=part of a method's name] [list=file] [libs=folder;folder]
    /// Each method of both is gone through step by step (Reader.cs). Every one that reads, writes, calls or jumps otherwise is named, and so is every static part of the game that is set off now and was not before.
    /// list: a line for each method, "same", "converted" (the same, and it went through a lookup by name), "other", "gone" or "new", a tab and its whole name.
    /// blind: puts one wrong member after the other into the methods that were converted, and names each that would not be seen.
    /// It cannot see time: how fast something is, and when the runtime puts a method together.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var files = args.Where(a => a.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToArray();
            string Option(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?.Substring(name.Length + 1);
            if (files.Length != 2) { Console.WriteLine("SameProgram: give the mod's DLL before and after"); return 2; }
            string game = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(d => d.Key == "GameDir").Value;
            var folders = Option("libs")?.Split(';') ?? new[] { Path.Combine(game, "WizardOfLegend_Data", "Managed"), Path.Combine(game, "BepInEx", "core"), Path.GetFullPath(Path.Combine("WolMultiplayer", "lib")) };
            return Comparison.Run(files[0], files[1], folders, args.Contains("blind"), Option("only")?.Split(','), Option("show"), Console.WriteLine, Option("list"));
        }
    }

    internal static class Comparison
    {
        internal static int Run(string before, string after, string[] folders, bool blind, string[] only, string show, Action<string> say, string list = null)
        {
            var rows = new List<string>();
            Reader Open(string file)
            {
                var resolver = new DefaultAssemblyResolver();
                foreach (string folder in folders) resolver.AddSearchDirectory(folder);
                return new Reader(ModuleDefinition.ReadModule(file, new ReaderParameters { AssemblyResolver = resolver }));
            }
            var old = Open(before);
            var now = Open(after);
            var was = MethodsOf(old.Mod, only);
            var are = MethodsOf(now.Mod, only);
            int same = 0, converted = 0, other = 0, gone = 0, emptied = 0, asked = 0, unseen = 0;
            var sets = new SortedDictionary<string, (MethodDefinition By, string Type)>(StringComparer.Ordinal);

            foreach (var pair in was)
            {
                if (!are.TryGetValue(pair.Key, out var method))
                {
                    // a static part that did nothing but make lookups goes with them
                    if (pair.Value.IsConstructor && pair.Value.IsStatic && old.Steps(pair.Value, out _).SequenceEqual(new[] { "P0: ", "  returns" })) { emptied++; continue; }
                    gone++;
                    rows.Add("gone\t" + pair.Key);
                    say("GONE  " + pair.Key);
                    continue;
                }
                int through = old.Reads + old.Writes + old.Calls;
                var then = old.Steps(pair.Value, out var startsThen);
                bool byName = old.Reads + old.Writes + old.Calls != through;
                var today = now.Steps(method, out var startsNow);
                foreach (string type in startsNow.Except(startsThen)) sets[pair.Key + " -> " + type] = (method, type);
                if (show != null && pair.Key.Contains(show)) { say("== before " + pair.Key); then.ForEach(say); say("== after"); today.ForEach(say); }
                if (!then.SequenceEqual(today))
                {
                    other++;
                    rows.Add("other\t" + pair.Key);
                    // a part more moves the numbers of all behind it: shown is the first line that says something else
                    string Bare(string step) => Regex.Replace(step, @"\bP\d+\b", "P");
                    int at = then.Zip(today, (a, b) => Bare(a) == Bare(b)).TakeWhile(equal => equal).Count();
                    say($"OTHER {pair.Key}\n        before: {Line(then, at)}\n        after:  {Line(today, at)}");
                    continue;
                }
                same++;
                rows.Add((byName ? "converted\t" : "same\t") + pair.Key);
                if (!byName) continue;
                converted++;
                if (blind) Mistakes(now, method, then, ref asked, ref unseen, say);
            }
            var came = are.Keys.Where(k => !was.ContainsKey(k)).ToList();
            foreach (string name in came) { rows.Add("new\t" + name); say("NEW   " + name); }
            if (list != null) File.WriteAllLines(list, rows);

            var early = Starts.Early(now.Mod);
            var types = new Lazy<Dictionary<string, TypeDefinition>>(() => GameTypes(now.Mod));
            int loading = 0, tooEarly = 0;
            foreach (var set in sets)
            {
                types.Value.TryGetValue(set.Value.Type, out var type);
                string way = Starts.Loads(type);
                bool isEarly = early.Contains(set.Value.By);
                if (way != null) loading++;
                if (way != null && isEarly) tooEarly++;
                say($"STATIC PART SET OFF NOW{(way == null ? "" : ", it loads something (" + way + ")")}{(isEarly ? ", AS THE MOD STARTS" : "")}: {set.Key}");
            }
            int moment = 0;
            foreach (var type in Reader.TypesOf(now.Mod))
                if (old.Mod.GetType(type.FullName) is { } then && then.IsBeforeFieldInit != type.IsBeforeFieldInit) { moment++; say($"STATIC PART OF THE MOD AT ANOTHER MOMENT: {type.FullName}"); }
            var riddles = old.NotUnderstood.Concat(now.NotUnderstood).Distinct().ToList();
            foreach (string riddle in riddles) say("NOT UNDERSTOOD: " + riddle);

            say($"{was.Count} methods before, {are.Count} after: {same} the same ({converted} of them went through lookups by name), {other} otherwise, {gone} gone, {came.Count} new, {emptied} static parts gone that only made lookups.");
            say($"Lookups by name: {old.Reads} reads, {old.Writes} writes, {old.Calls} calls before; {now.Reads}, {now.Writes}, {now.Calls} after.");
            say($"Static parts of the game set off in {sets.Count} more places: {loading} of classes that load something in it, {tooEarly} of those as the mod starts.");
            if (blind) say($"Counter-proof: {asked} wrong members put in, {unseen} not seen.");
            return other + gone + tooEarly + moment + riddles.Count + unseen + (blind && asked == 0 ? 1 : 0) == 0 ? 0 : 1;
        }

        private static Dictionary<string, MethodDefinition> MethodsOf(ModuleDefinition mod, string[] only)
        {
            var found = new Dictionary<string, MethodDefinition>();
            foreach (var type in Reader.TypesOf(mod))
            {
                var outer = type;
                while (outer.DeclaringType != null) outer = outer.DeclaringType;
                if (only != null && !only.Contains(outer.Name)) continue;
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    string name = Reader.Name(method.FullName), key = name;
                    for (int i = 2; found.ContainsKey(key); i++) key = name + " #" + i;
                    found[key] = method;
                }
            }
            return found;
        }

        private static string Line(List<string> steps, int at) => at >= steps.Count ? "(ends)" : steps[at].Trim() is { Length: > 260 } far ? far.Substring(0, 260) + "..." : steps[at].Trim();

        private static Dictionary<string, TypeDefinition> GameTypes(ModuleDefinition mod)
        {
            var types = new Dictionary<string, TypeDefinition>();
            foreach (var reference in mod.AssemblyReferences.Where(r => r.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal)))
                foreach (var type in Reader.TypesOf(mod.AssemblyResolver.Resolve(reference).MainModule)) types[type.FullName] = type;
            return types;
        }

        private static void Mistakes(Reader now, MethodDefinition method, List<string> right, ref int asked, ref int unseen, Action<string> say)
        {
            foreach (var line in method.Body.Instructions)
            {
                object was = line.Operand;
                var type = (was as MemberReference)?.DeclaringType?.Resolve();
                if (type == null || !Reader.IsGame(type.Module)) continue;
                MemberReference wrong = was is FieldReference field ? type.Fields.FirstOrDefault(f => f.Name != field.Name)
                    : was is MethodReference call ? type.Methods.FirstOrDefault(m => m.Name != call.Name && m.HasThis == call.HasThis && m.Parameters.Count == call.Parameters.Count
                        && (m.ReturnType.FullName == "System.Void") == (call.ReturnType.FullName == "System.Void")) : null;
                if (wrong == null) continue;
                line.Operand = wrong;
                asked++;
                if (right.SequenceEqual(now.Steps(method, out _))) { unseen++; say($"NOT SEEN in {method.FullName}: {was} -> {wrong}"); }
                line.Operand = was;
            }
        }
    }
}
