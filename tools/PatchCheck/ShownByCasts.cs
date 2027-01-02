using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A cast that the host refused goes again on the guest, with all that it showed: RefusedLooks notes each look as it begins. It can only note what it hears of. ParticleEffect.Play was heard of for
    // buffs only, and the field of a Thunder Drop stayed (clear-view-versus-4p 2027-01-02_05-06-31, 47.8 s); before that it was the gust of a dash, the circle and the strokes of a nova. So whatever
    // an arcana, a shot or a thing of a cast calls on a look out of the game's pools leads to a method that RefusedLooks watches, or only sets, turns or ends it: those have a row in
    // coverage/shown-by-casts.tsv. Not found: a look that is a part of the thing itself, which goes with it, and one that is made without a pool.
    internal static class ShownByCasts
    {
        private const string List = "coverage/shown-by-casts.tsv"; // class.method; why nobody has to take it back
        private static readonly string[] Makers = { "WolMultiplayer.RefusedThings", "WolMultiplayer.CastThings", "WolMultiplayer.CastMakers" };
        private const string Looks = "WolMultiplayer.RefusedLooks";

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var all = game.GetTypes().ToList();
            var mod = Opened.Of(dll).GetTypes().ToList();
            var pooled = new HashSet<string>(all.SelectMany(Steps).Select(step => step.Operand).OfType<GenericInstanceMethod>().Where(called => called.Name == "GetPoolItem")
                .Select(called => called.GenericArguments[0]).Where(kind => !(kind is GenericParameter) && !IsA(game, kind, "Attack") && !IsA(game, kind, "Projectile")).Select(kind => kind.FullName));
            var named = new HashSet<string>(mod.Where(type => Makers.Any(maker => type.FullName == maker || type.FullName.StartsWith(maker + "/", StringComparison.Ordinal))).SelectMany(Steps)
                .Where(step => step.OpCode == OpCodes.Ldtoken).Select(step => step.Operand).OfType<TypeReference>().Select(type => type.FullName));
            var makers = all.Where(type => type.FullName.StartsWith("Player/", StringComparison.Ordinal) || IsA(game, type, "Projectile") || named.Contains(type.FullName)).ToList();
            var watched = Watched(mod);
            var calls = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var type in makers)
                foreach (var called in Steps(type).Select(step => step.Operand).OfType<MethodReference>())
                    if (pooled.Contains(called.DeclaringType.FullName) && called.DeclaringType.FullName != type.FullName && called.Resolve() is { IsConstructor: false, IsGetter: false } method && !LeadsTo(method, watched, new HashSet<string>())) calls[Name(called)] = type.FullName;
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            Console.WriteLine($"{makers.Count} classes of casts use {pooled.Count} kinds of looks out of the pools; RefusedLooks watches {watched.Count} methods, {calls.Count} others are called");
            if (watched.Count < 8 || pooled.Count < 15 || makers.Count < 100) return new List<string> { "tools/PatchCheck/ShownByCasts.cs looks for the wrong thing" };
            return Compare(calls, rows);
        }

        private static IEnumerable<Instruction> Steps(TypeDefinition type) => type.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions);
        private static string Name(MethodReference method) => method.DeclaringType.FullName + "." + method.Name;

        private static bool IsA(ModuleDefinition game, TypeReference? type, string kind)
        {
            for (; type != null; type = game.GetType(type.FullName)?.BaseType)
                if (type.FullName == kind) return true;
            return false;
        }

        // typeof(Kind), "Method" as RefusedLooks patches them.
        private static HashSet<string> Watched(List<TypeDefinition> mod)
        {
            var found = new HashSet<string>();
            foreach (var type in mod.Where(one => one.FullName == Looks || one.FullName.StartsWith(Looks + "/", StringComparison.Ordinal)))
                foreach (var step in Steps(type).Where(one => one.OpCode == OpCodes.Ldtoken && one.Operand is TypeReference))
                {
                    var next = step.Next?.Next; // GetTypeFromHandle between them
                    if (next?.OpCode == OpCodes.Ldstr) found.Add(((TypeReference)step.Operand).FullName + "." + (string)next.Operand);
                }
            return found;
        }

        private static bool LeadsTo(MethodDefinition method, HashSet<string> watched, HashSet<string> seen)
        {
            if (watched.Contains(Name(method))) return true;
            if (!method.HasBody || !seen.Add(method.FullName)) return false;
            return method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>().Where(called => called.DeclaringType.Scope == method.DeclaringType.Scope || called.DeclaringType is TypeDefinition)
                .Any(called => called.Resolve() is { } next && LeadsTo(next, watched, seen));
        }

        private static List<string> Compare(IDictionary<string, string> calls, List<string[]> rows)
        {
            var faults = calls.Where(call => rows.All(row => row[0] != call.Key))
                .Select(call => $"{call.Value} calls {call.Key} on a look, and RefusedLooks hears nothing of it: with a refused cast it would stay. Patch it there, or say in {List} why not").ToList();
            foreach (var row in rows)
                if (row.Length != 2 || row[1].Trim().Length < 5) faults.Add($"{List}: {row[0]} needs a reason");
                else if (!calls.ContainsKey(row[0])) faults.Add($"{List}: no cast calls {row[0]}, or RefusedLooks hears of it");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var calls = new Dictionary<string, string> { { "Glow.Play", "Player/Drop" }, { "Glow.Stop", "Player/Drop" } };
            string[] play = { "Glow.Play", "never seen" }, stop = { "Glow.Stop", "ends it" };
            if (Compare(calls, new List<string[]> { play, stop }).Count != 0) return "that two rows are enough";
            if (Compare(calls, new List<string[]> { stop }).Count != 1) return "a look of which nobody hears";
            if (Compare(calls, new List<string[]> { play, new[] { "Glow.Stop", "" } }).Count != 1) return "a row without a reason";
            return Compare(calls, new List<string[]> { play, stop, new[] { "Gone.Play", "never seen" } }).Count == 1 ? null : "a row for what no cast calls";
        }
    }
}
