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
        // The Dragon Breath was answered with "follows", as part of a blow. It hangs on nobody and never moves: it stands for 0.7 s where its wizard was on each screen, and 19 hits of one
        // cast were a guest's alone (clear-view-4p 2027-01-02_00-26-27). What an arcana makes so needs the host's word, or how often it was measured apart.
        private const string Alone = "stands alone";
        private static readonly string[] Moves = { "set_position", "set_localPosition", "set_velocity", "MovePosition", "AddForce", "MoveToTarget", "MoveToMoveVector", "set_parent", "SetParent" };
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
            if (!kinds.Contains("ChaosClone")) return new List<string> { "tools/PatchCheck/HelperPlaces.cs does not see the clones of the Chaos Clone Dash: it looks for the wrong thing" };
            var leave = new HashSet<string>(game.Types.Where(type => IsOne(type) && StopsCircling(type)).Select(type => type.Name));
            if (!leave.Contains("VortexOrbital")) return new List<string> { "tools/PatchCheck/HelperPlaces.cs does not see that Vortex Orbitals stop circling: it looks for the wrong thing" };
            var alone = StandAlone(game);
            if (!alone.Contains("DragonBreath") || alone.Contains("FrostSwing")) return new List<string> { "tools/PatchCheck/HelperPlaces.cs does not see that a Dragon Breath stands alone, or says so of a Frost Swing: it looks for the wrong thing" };
            return Compare(kinds, File.ReadAllLines(Path.Combine(Path.Combine(root, "coverage"), List)), file => File.Exists(Path.Combine(mod, file)), leave.Contains, alone.Contains);
        }

        /// <summary>Those of them that look for somebody by themselves or keep whom they go for, for PutBack.cs.</summary>
        internal static HashSet<string> Hunters(string managed)
        {
            using var library = new DefaultAssemblyResolver();
            library.AddSearchDirectory(managed);
            using var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll"), new ReaderParameters { AssemblyResolver = library });
            return new HashSet<string>(game.Types.Where(IsOne).Where(type => Line(type).Where(one => one.Module == type.Module).Any(one => one.Fields.Any(IsTarget) && one.Name != "Entity" && one.Name != "Projectile" || Seeks(one))).Select(type => type.Name));
        }

        private static bool Seeks(TypeDefinition type) => type.Methods.Concat(type.NestedTypes.SelectMany(state => state.Methods)).Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions).Any(step => step.OpCode.FlowControl == FlowControl.Call && step.Operand is MethodReference called && Hunts.Contains(called.Name) && type.Name != "Projectile" && type.Name != "Entity");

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
            List<string> Stands(string row) => Compare(new[] { "Orb" }, new[] { row }, file => true, null, kind => true);
            if (Stands("Orb\tfollows\tpart of a blow").Count != 1) return "a helper that stands alone and is said to follow in helper-places.tsv";
            if (Stands("Orb\tfollows\tstands alone, never apart in 50 casts").Count != 0 || Stands("Orb\ttold\tThere.cs").Count != 0) return "that a helper that stands alone has its reason in helper-places.tsv";
            return Compare(new string[0], new[] { "Orb\tbase\tnothing" }, file => true).Count == 1 ? null : "a row in helper-places.tsv for a kind that the game has not";
        }

        private static List<string> Compare(IEnumerable<string> kinds, IEnumerable<string> lines, Func<string, bool> isThere, Func<string, bool>? leaves = null, Func<string, bool>? alone = null)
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
                    if (row[1] == "follows" && alone != null && alone(row[0]) && !row[2].Contains(Alone))
                        faults.Add($"coverage/{List}: {row[0]} hangs on nobody and never moves, so it follows nothing; say who tells the place (SetDowns.cs), or that it \"{Alone}\" and how often it was measured apart");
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
            bool byStates = Fields(type).Any(field => field.FieldType.Name == "FSM"); // its clocks lie in its states: the clones of the Chaos Clone Dash had no row until 2 January 2027
            if (!hunts && !Fields(type).Any(field => field.FieldType.Name == "Attack" || field.FieldType.Name == "Attack[]" || byStates && Strikes(field.FieldType))) return false;
            return hunts || Is(type, "Entity") || type.Fields.Any(IsTarget) || !FlyOn.Any(kind => Is(type, kind)) && (byStates || Fields(type).Any(IsClock));
        }

        // It holds something that strikes in its place.
        private static bool Strikes(TypeReference held) => held.Resolve() is TypeDefinition type && Is(type, "MonoBehaviour") && Fields(type).Any(field => field.FieldType.Name == "Attack");

        // What an arcana makes with no parent, and whose own code never moves it or hangs it on anything.
        private static HashSet<string> StandAlone(ModuleDefinition game)
        {
            var made = new HashSet<string>();
            foreach (var step in game.GetType("Player").NestedTypes.SelectMany(state => state.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions))
                if (step.Operand is GenericInstanceMethod { Name: "ChaosInst" } call && step.Previous?.OpCode == OpCodes.Ldnull) made.Add(call.GenericArguments[0].Name);
            return new HashSet<string>(game.Types.Where(type => made.Contains(type.Name) && !Line(type).Where(one => one.Module == type.Module).Any(one =>
                one.Fields.Any(field => field.FieldType.Name is "FollowTransform" or "Movement") || one.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                    .Any(step => step.Operand is MethodReference called && Moves.Contains(called.Name)))).Select(type => type.Name));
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
