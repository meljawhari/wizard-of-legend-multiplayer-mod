using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What hunts somebody by itself, or strikes for a while by a clock of its own, can begin or end elsewhere on a guest: the host's word often only starts it. That was found one kind at a
    // time, by a test that happened to meet it (missiles, phantom archers, ice decoys, the lightning minion). So each such kind of the game has a row in coverage/helper-places.tsv that
    // says who sees to its place. Whether the reason is right, a person has to read; that the file it names is there, this looks at.
    internal static class HelperPlaces
    {
        private const string List = "helper-places.tsv";
        private static readonly string[] Answers = { "told", "follows", "moment", "unused", "base" };
        // Vortex Orbitals were answered with "follows", and fly off after 3 s and strike elsewhere for 2.5 s more: what stops circling in its own code has a place of its own from then on.
        private const string LetsGo = "lets go";
        private static readonly string[] Hunts = { "MoveToTarget", "DashToTarget", "OrbitTarget", "ThrowToTargetVector", "GetClosestTarget", "GetTargetInfoFromObject", "MoveTowards" };
        private static readonly string[] OthersBusiness = { "Enemy", "Boss", "Player", "Npc", "Destructible", "Pickup", "Attack" }; // aims.tsv, and what strikes nobody
        private static readonly string[] FlyOn = { "Projectile", "Wave", "Beam", "MeleeAttackObject", "ElementalBurst", "Hazard" }; // these have a clock, and go the way they were given

        internal static List<string> Faults(string dll, string managed)
        {
            string? root = Path.GetDirectoryName(Path.GetFullPath(dll));
            while (root != null && !Directory.Exists(Path.Combine(root, "coverage"))) root = Path.GetDirectoryName(root);
            if (root == null) return new List<string> { "no folder named coverage above " + dll };
            string mod = Path.Combine(root, "WolMultiplayer");
            using var library = new DefaultAssemblyResolver();
            library.AddSearchDirectory(managed);
            using var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll"), new ReaderParameters { AssemblyResolver = library });
            var kinds = game.Types.Where(IsOne).Select(type => type.Name).ToList();
            if (kinds.Count < 100) return new List<string> { $"tools/PatchCheck/HelperPlaces.cs finds only {kinds.Count} kinds in the game: it looks for the wrong thing" };
            var leave = new HashSet<string>(game.Types.Where(type => IsOne(type) && StopsCircling(type)).Select(type => type.Name));
            if (!leave.Contains("VortexOrbital")) return new List<string> { "tools/PatchCheck/HelperPlaces.cs does not see that Vortex Orbitals stop circling: it looks for the wrong thing" };
            return Compare(kinds, File.ReadAllLines(Path.Combine(Path.Combine(root, "coverage"), List)), file => File.Exists(Path.Combine(mod, file)), leave.Contains);
        }

        /// <summary>null, or what this check would overlook.</summary>
        internal static string? FindsFaults()
        {
            List<string> Of(string row) => Compare(new[] { "Orb" }, new[] { "# Orb", row }, file => file == "There.cs");
            if (Of("Orb\ttold\tThere.cs: its place").Count != 0) return "that a helper has its row in helper-places.tsv";
            if (Of("").Count != 1) return "a helper without a row in helper-places.tsv";
            if (Of("Orb\tperhaps\tThere.cs").Count != 1) return "an answer in helper-places.tsv that is none";
            if (Of("Orb\ttold\tGone.cs: its place").Count != 1) return "a file named in helper-places.tsv that is gone";
            if (Of("Orb\ttold\tthe host says it").Count != 1) return "a row in helper-places.tsv that does not say where the mod tells the place";
            if (Of("Orb\tfollows\t").Count != 1) return "a row in helper-places.tsv without a reason";
            List<string> Leaves(string row) => Compare(new[] { "Orb" }, new[] { row }, file => true, kind => true);
            if (Leaves("Orb\tfollows\tgoes with its wizard").Count != 1) return "a helper that stops circling and is said to follow in helper-places.tsv";
            if (Leaves("Orb\tfollows\tlets go of it to strike once").Count != 0 || Leaves("Orb\ttold\tThere.cs").Count != 0) return "that a helper that stops circling has its reason in helper-places.tsv";
            return Compare(new string[0], new[] { "Orb\tbase\tnothing" }, file => true).Count == 1 ? null : "a row in helper-places.tsv for a kind that the game has not";
        }

        private static List<string> Compare(IEnumerable<string> kinds, IEnumerable<string> lines, Func<string, bool> isThere, Func<string, bool>? leaves = null)
        {
            var faults = new List<string>();
            var rows = lines.Where(line => line.Trim() != "" && !line.StartsWith("#")).Select(line => line.Split('\t')).ToList();
            var known = new HashSet<string>(rows.Select(row => row[0]));
            foreach (string kind in kinds.Where(kind => !known.Contains(kind)))
                faults.Add($"coverage/{List}: {kind} hunts somebody or strikes for a while, and nothing says whether its place on a guest is the host's");
            var all = new HashSet<string>(kinds);
            foreach (var row in rows)
            {
                if (!all.Contains(row[0])) faults.Add($"coverage/{List}: {row[0]} is no such kind of the game");
                else if (row.Length != 3 || !Answers.Contains(row[1]) || row[2].Trim() == "") faults.Add($"coverage/{List}: {row[0]} needs one of the answers {string.Join(", ", Answers)}, and a reason");
                else
                {
                    var files = Regex.Matches(row[2], @"[\w/]+\.cs\b").Cast<Match>().Select(match => match.Value).ToList();
                    foreach (string gone in files.Where(file => !isThere(file))) faults.Add($"coverage/{List}: {row[0]} is answered with {gone}, which is not in the mod");
                    if (row[1] == "follows" && leaves != null && leaves(row[0]) && !row[2].Contains(LetsGo))
                        faults.Add($"coverage/{List}: {row[0]} stops circling in its own code and is elsewhere on a guest from then on; say who tells the place, or why it does no harm that it \"{LetsGo}\"");
                    if (row[1] == "told" && files.Count == 0 && !row[2].StartsWith("coverage/")) faults.Add($"coverage/{List}: {row[0]} is \"told\", but the row names no file of the mod");
                }
            }
            foreach (var twice in rows.GroupBy(row => row[0]).Where(group => group.Count() > 1)) faults.Add($"coverage/{List}: {twice.Key} has {twice.Count()} rows");
            return faults;
        }

        private static bool IsOne(TypeDefinition type)
        {
            if (type.IsAbstract || !Is(type, "MonoBehaviour") || OthersBusiness.Any(kind => Is(type, kind))) return false;
            bool hunts = type.Methods.Concat(type.NestedTypes.SelectMany(state => state.Methods)).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Any(step => step.OpCode.FlowControl == FlowControl.Call && step.Operand is MethodReference called && Hunts.Contains(called.Name));
            if (!hunts && !Fields(type).Any(field => field.FieldType.Name == "Attack" || field.FieldType.Name == "Attack[]")) return false;
            return hunts || Is(type, "Entity") || type.Fields.Any(IsTarget) || !FlyOn.Any(kind => Is(type, kind)) && Fields(type).Any(IsClock);
        }

        private static bool StopsCircling(TypeDefinition type) =>
            type.Methods.Concat(type.NestedTypes.SelectMany(state => state.Methods)).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Any(step => step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && field.Name == "orbit" && field.DeclaringType.Name == "Movement"
                    && step.Previous?.OpCode == OpCodes.Ldc_I4_0);

        private static bool IsTarget(FieldDefinition field) =>
            !field.Name.StartsWith("parent") && (field.FieldType.Name == "Entity" || field.FieldType.Name == "TargetInfo" || field.FieldType.Name == "Player" || field.FieldType.Name == "Enemy");

        private static bool IsClock(FieldDefinition field) => field.FieldType.Name == "ChaosQuickStopwatch" || field.FieldType.Name == "Int32" && field.Name.EndsWith("topwatchID");

        private static IEnumerable<TypeDefinition> Line(TypeDefinition type)
        {
            for (TypeDefinition? one = type; one != null; one = one.BaseType?.Resolve()) yield return one;
        }

        private static bool Is(TypeDefinition type, string kind) => Line(type).Any(one => one.Name == kind);

        private static IEnumerable<FieldDefinition> Fields(TypeDefinition type) => Line(type).Where(one => one.Module == type.Module).SelectMany(one => one.Fields);
    }
}
