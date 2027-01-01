using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An effect that loops goes on until somebody stops it. ParticleEffect.Stop takes reqFollowTrans away, which ends an effect with what it follows; ReboundSync played the glow of a Shock Spear
    // anew without it, and it lay on the guest's floor for up to 99 s (rebound-3 2026-12-30_20-31-15). So each class of the game or of the mod that plays one without it has a row in
    // coverage/goes-out.tsv: what ends it. Not found: an effect whose end never comes for another reason, and one that is no ParticleEffect.
    internal static class Staying
    {
        private const string List = "coverage/goes-out.tsv"; // class; stops:<method>, time, part, passes or told; why
        private const string Stops = "stops:";
        private static string _game = "";
        private static readonly string[] Kinds = { "time", "part", "passes", "told" };

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            _game = Path.Combine(managed, "Assembly-CSharp.dll");
            var types = Opened.Of(_game).GetTypes()
                .Concat(Opened.Of(dll).GetTypes().Where(type => !type.FullName.Contains(".AutoTest.") && !type.FullName.Contains(".Diagnostics.")));
            var makers = types.Where(type => type.Methods.Any(PlaysOn)).ToDictionary(type => type.FullName, StoppedBy);
            Console.WriteLine($"{makers.Count} classes play an effect that goes on and does not end with what it follows");
            return Compare(makers, rows);
        }

        private static bool OfAnEffect(MethodReference called) => IsEffect(called.DeclaringType);

        private static bool IsEffect(TypeReference? type)
        {
            for (; type != null; type = Opened.Of(_game).GetType(type.FullName)?.BaseType) // Unity's own types are not looked up
                if (type.Name == "ParticleEffect") return true;
            return false;
        }

        // The last thing given to Play is whether it goes on. reqFollowTrans counts for the next Play only: some methods play two effects.
        private static bool PlaysOn(MethodDefinition method)
        {
            if (!method.HasBody) return false;
            bool follows = false;
            foreach (var step in method.Body.Instructions)
            {
                if (step.OpCode == OpCodes.Stfld && ((FieldReference)step.Operand).Name == "reqFollowTrans") follows = true;
                if (!(step.Operand is MethodReference called) || called.Name != "Play" || called.Parameters.Count != 8 || !OfAnEffect(called)) continue;
                if (!follows && step.Previous.OpCode != OpCodes.Ldc_I4_0) return true;
                follows = false;
            }
            return false;
        }

        // The methods of the class that lead to a Stop, themselves or through another one of the class.
        private static HashSet<string> StoppedBy(TypeDefinition type)
        {
            var found = new HashSet<string>();
            int before;
            do
            {
                before = found.Count;
                foreach (var method in type.Methods.Where(one => one.HasBody))
                    if (method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>()
                        .Any(called => called.Name == "Stop" && OfAnEffect(called) || called.DeclaringType.FullName == type.FullName && found.Contains(called.Name))) found.Add(method.Name);
            }
            while (found.Count != before);
            return found;
        }

        private static List<string> Compare(Dictionary<string, HashSet<string>> makers, List<string[]> rows)
        {
            if (makers.Count == 0) return new List<string> { "nobody plays an effect that goes on: tools/PatchCheck/Staying.cs looks for the wrong thing" };
            var faults = makers.Keys.Where(one => rows.All(row => row[0] != one)).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"{one} plays an effect that goes on until somebody stops it: set reqFollowTrans before Play, or say in {List} what ends it").ToList();
            foreach (var row in rows)
                if (row.Length != 3 || row[2].Trim().Length < 5 || !row[1].StartsWith(Stops, StringComparison.Ordinal) && !Kinds.Contains(row[1])) faults.Add($"{List}: {row[0]} needs stops:<method>, time, part, passes or told, and a reason");
                else if (!makers.TryGetValue(row[0], out var by)) faults.Add($"{List}: {row[0]} plays no such effect");
                else if (row[1].StartsWith(Stops, StringComparison.Ordinal) && !by.Contains(row[1].Substring(Stops.Length))) faults.Add($"{List}: {row[0]}.{row[1].Substring(Stops.Length)} stops no effect");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var makers = new Dictionary<string, HashSet<string>> { { "Aura", new HashSet<string> { "OnExit" } }, { "Glow", new HashSet<string>() } };
            string[] aura = { "Aura", "stops:OnExit", "as it is left" }, glow = { "Glow", "time", "half a second" };
            if (Compare(makers, new List<string[]> { aura, glow }).Count != 0) return "that two rows are enough";
            if (Compare(makers, new List<string[]> { aura }).Count != 1) return "a class that nobody has named";
            if (Compare(makers, new List<string[]> { aura, new[] { "Glow", "stops:OnExit", "as it is left" } }).Count != 1) return "a method that stops nothing";
            return Compare(makers, new List<string[]> { aura, glow, new[] { "Gone", "time", "half a second" } }).Count == 1 ? null : "a row for a class that plays none";
        }
    }
}
