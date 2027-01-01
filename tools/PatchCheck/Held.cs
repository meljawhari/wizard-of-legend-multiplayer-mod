using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A list of the mod that holds things of the game keeps each of them, and all that hangs on it, in memory after the game has destroyed them. Growing asks only whether a list is
    // emptied at all: AttackDice's was, as a level loads. A match in versus stays in one arena, and after half an hour that list held 350 MB (soak-versus-4p
    // 2026-12-29_07-31-13). So each such list has a row in coverage/held.tsv: "swept" (GoneThings goes through it), "goes" (what takes an entry out while a level
    // goes on, by name), "moment" (emptied in the same call, frame or step), "level" (things of the level itself, of which a round makes none) or "lasts" (its things are those of the whole game, not of a floor).
    // "level" is not enough by itself: RefusedAttacks.Gone was "one attack for each that was taken back", and at the end of playthrough-earth (2026-12-29_20-50-34) it named three
    // wizards of earlier floors, each some 3 MB. Only a test emptied it. So the mod's own code must take the things out as a scene loads, and that is read out of the code.
    // CutCasts._waited is no list: it names one cast, the last one of the own wizard. At the end of playthrough-hard (2026-12-29_21-17-38) that cast held three wizards of
    // earlier floors. So a static through whose fields a wizard or an enemy can be reached is held to the same: the mod's own code lets go of it as a scene loads, which is
    // read out of the code, or it has a row: "goes" (that code reads it, and lets go inside of it), "call" (set and let go within one call of the game), "lasts".
    internal static class Held
    {
        private const string List = "coverage/held.tsv"; // class.field, kind, why
        private static readonly string[] Kinds = { "swept", "goes", "moment", "level", "lasts" };

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var resolver = new DefaultAssemblyResolver())
            {
                resolver.AddSearchDirectory(managed);
                using (var mod = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = resolver }))
                {
                    var lists = Lists(mod);
                    var singles = Singles(mod);
                    Console.WriteLine($"{lists.Count} lists of the mod hold things of the game, and {singles.Count} other statics lead to a wizard or an enemy");
                    var faults = Compare(lists, Swept(mod), rows.Where(row => !singles.Contains(row[0]) && row[1] != "call").ToList(), Builds.IsForTests(mod), EmptiedAsASceneLoads(mod), EmptiedAtAll(mod));
                    faults.AddRange(WaitsForTheNext(rows, lists, LetGoByItself(mod), new HashSet<string>(ReadBy(From(mod, "ForgetGone")))));
                    faults.AddRange(CompareSingles(singles, rows, LetGoAsASceneLoads(mod), ReadAsASceneLoads(mod), WrittenTwice(mod), LetGoWithAWizard(mod)));
                    faults.AddRange(SaysForgetGone(rows, new HashSet<string>(ReadBy(From(mod, "ForgetGone"))), new HashSet<string>(From(mod, "ForgetGone").SelectMany(Growing.EmptiedBy))));
                    return faults;
                }
            }
        }

        internal static List<string> Compare(ICollection<string> lists, ICollection<string> swept, List<string[]> rows, bool tests, ICollection<string> emptied, ICollection<string> atAll)
        {
            var faults = lists.Where(list => rows.All(row => row[0] != list))
                .Select(list => $"{list} holds things of the game, also when they are destroyed: let GoneThings sweep it, or say in {List} what takes them out within a level").ToList();
            foreach (var row in rows)
            {
                bool there = lists.Contains(row[0]);
                if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs swept, goes, moment, level or lasts, and why");
                else if (!there && (tests || !row[2].StartsWith("Test builds only"))) faults.Add($"{List}: {row[0]} is no such list");
                else if (there && row[1] == "swept" != swept.Contains(row[0])) faults.Add($"{List}: {row[0]} is {(row[1] == "swept" ? "not " : "")}given to GoneThings");
                else if (there && (row[1] == "goes" || row[1] == "moment") && !atAll.Contains(row[0]) && row[0].Split('.').Length == 2)
                    faults.Add($"{List}: {row[0]}: nothing in the mod but a test takes anything out of it");
                else if (there && row[1] == "level" && !emptied.Contains(row[0]) && !row[2].Contains("OnSceneLoaded") && row[0].Split('.').Length == 2)
                    faults.Add($"{List}: {row[0]} keeps what was on the floor before: nothing that OnSceneLoaded or ForgetGone calls empties it (or is it \"lasts\"?)");
            }
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            if (lists.Count < 40) faults.Add($"only {lists.Count} lists found: Held.cs does not see them any more");
            return faults;
        }

        internal static List<string> CompareSingles(ICollection<string> singles, List<string[]> rows, ICollection<string> letGo, ICollection<string> read, ICollection<string> twice, ICollection<string> withAWizard)
        {
            var faults = new List<string>();
            foreach (string one in singles)
            {
                var row = rows.Find(r => r[0] == one);
                if (letGo.Contains(one))
                {
                    if (row != null && row[1] != "goes" && withAWizard.Contains(one)) faults.Add($"{List}: {one} is let go in ForgetGone: it needs no row");
                    else if (row == null && !withAWizard.Contains(one))
                        faults.Add($"{one} is let go only as a scene loads, and an arena makes all wizards anew for each round without one: let go in ForgetGone of what is gone, or say in {List} what else does");
                }
                else if (row == null) faults.Add($"{one} keeps a wizard or an enemy of the floor before in memory: let go of it in ForgetGone, or say in {List} why it does not");
                else if (row.Length != 3 || !(row[1] == "goes" || row[1] == "call" || row[1] == "lasts") || row[2].Trim().Length < 10) faults.Add($"{List}: {one} needs goes, call or lasts, and why");
                else if (row[1] == "goes" && !read.Contains(one)) faults.Add($"{List}: {one}: nothing that OnSceneLoaded or ForgetGone calls reads it");
                else if (row[1] == "call" && !one.Contains("<") && !twice.Contains(one)) faults.Add($"{List}: {one}: only one place writes it, so nothing lets go of it");
            }
            faults.AddRange(rows.Where(row => row[1] == "call" && !singles.Contains(row[0]) && !row[2].StartsWith("Test builds only")).Select(row => $"{List}: {row[0]} is no such static"));
            if (singles.Count < 60) faults.Add($"only {singles.Count} statics found that lead to a wizard: Held.cs does not see them any more");
            return faults;
        }

        // LateShots._shots had the reason "ForgetGone takes out those that are gone", and there was no ForgetGone in that class: only a scene load did it, which counted as well.
        // In versus no scene is loaded, and it named four wizards of rounds long over (memory-rounds 2026-12-30_06-29-40).
        // Most of the lists let go of what is gone only when the next one of the kind came. Each kept the last wizard with all its arcana, some 3 MB, and some forty lists did
        // (soak-versus-4p 2026-12-30_08-25-10); EnemyStateSync._byFsm was "few: as many as the level has enemies", and a match in versus is one level with the helpers of all rounds.
        /// <summary>"goes" is true only if it goes by itself: in ForgetGone or in a stage of the pump. An entry inside of an object that ForgetGone reads may say so by name.</summary>
        internal static IEnumerable<string> WaitsForTheNext(List<string[]> rows, ICollection<string> lists, ICollection<string> byItself, ICollection<string> readInForgetGone) => rows
            .Where(row => row.Length == 3 && row[1] == "goes" && lists.Contains(row[0]) && !byItself.Contains(row[0])
                && !(row[0].Split('.').Length == 3 && row[2].Contains("ForgetGone") && readInForgetGone.Contains(Static(row[0]))))
            .Select(row => $"{List}: {row[0]} lets go only when the next one comes, which in versus may be rounds away: let GoneThings sweep it, let go by age in ForgetGone, or is it \"moment\" or \"level\"?");

        /// <summary>A row whose reason names ForgetGone must be right about that.</summary>
        internal static IEnumerable<string> SaysForgetGone(List<string[]> rows, ICollection<string> read, ICollection<string> emptied) => rows
            .Where(row => row.Length == 3 && row[1] == "goes" && row[2].Contains("ForgetGone") && !read.Contains(Static(row[0])) && !emptied.Contains(row[0]))
            .Select(row => $"{List}: {row[0]}: its reason names ForgetGone, but nothing that ForgetGone calls reads it: only a scene load lets go of it, and versus loads none");

        private static string Static(string row) => string.Join(".", row.Split('.').Take(2).ToArray());

        private static HashSet<string> ReadAsASceneLoads(ModuleDefinition mod) => new HashSet<string>(ReadBy(FromASceneLoad(mod)));

        private static IEnumerable<string> ReadBy(IEnumerable<MethodDefinition> methods) => methods.SelectMany(method => method.Body.Instructions)
            .Where(one => one.OpCode == OpCodes.Ldsfld).Select(one => (FieldReference)one.Operand).Select(field => field.DeclaringType.Name + "." + field.Name);

        private static HashSet<string> WrittenTwice(ModuleDefinition mod) => new HashSet<string>(mod.GetTypes().Where(type => !ForTests(type)).SelectMany(type => type.Methods)
            .Where(method => method.HasBody).SelectMany(method => method.Body.Instructions).Where(one => one.OpCode == OpCodes.Stsfld || one.OpCode == OpCodes.Ldsflda)
            .Select(one => (FieldReference)one.Operand).GroupBy(field => field.DeclaringType.Name + "." + field.Name).Where(places => places.Count() > 1).Select(places => places.Key));

        /// <summary>Static lists, and the lists in an object of the mod that a static holds: "Class.field" or "Class.field.itsField".</summary>
        internal static List<string> Lists(ModuleDefinition mod)
        {
            var found = new List<string>();
            foreach (var type in mod.GetTypes().Where(type => !ForTests(type)))
                foreach (var field in type.Fields.Where(field => field.IsStatic && !field.Name.StartsWith("<>")))
                {
                    string name = type.Name + "." + field.Name;
                    var held = field.FieldType;
                    while (held is ArrayType array) held = array.ElementType;
                    if (IsList(held)) { if (OfTheGame(held, new HashSet<string>())) found.Add(name); }
                    else if (IsOfMod(held) && held.Resolve() is TypeDefinition own)
                    {
                        // ReachBook<T> says nothing about T, and WallReach._book put its questions into it, each with the air channel that asked and so with its wizard:
                        // the last ones stayed until the next question came (memory-rounds 2026-12-30_17-53-19, client 2).
                        bool ofTheGame = held is GenericInstanceType of && of.GenericArguments.Any(one => OfTheGame(one, new HashSet<string>()));
                        foreach (var inside in own.Fields.Where(inside => !inside.IsStatic && IsList(Bare(inside.FieldType))
                            && (OfTheGame(inside.FieldType, new HashSet<string>()) || ofTheGame && Mentions(inside.FieldType, new HashSet<string>()))))
                            found.Add(name + "." + inside.Name);
                    }
                }
            return found.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        private static HashSet<string> EmptiedAtAll(ModuleDefinition mod) =>
            new HashSet<string>(mod.GetTypes().Where(type => !ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(Growing.EmptiedBy));

        /// <summary>What the mod's own code, not a test, empties from OnSceneLoaded or ForgetGone on, however many calls further.</summary>
        internal static HashSet<string> EmptiedAsASceneLoads(ModuleDefinition mod) => new HashSet<string>(FromASceneLoad(mod).SelectMany(Growing.EmptiedBy));

        private static HashSet<MethodDefinition> FromASceneLoad(ModuleDefinition mod) => From(mod, "OnSceneLoaded", "ForgetGone");

        /// <summary>The statics that ForgetGone lets go of, which also runs some time after a wizard has gone (GoneThings).</summary>
        internal static HashSet<string> LetGoWithAWizard(ModuleDefinition mod) => new HashSet<string>(From(mod, "ForgetGone").SelectMany(LetGoBy));

        // What runs by itself while a round follows a round: ForgetGone, and every stage of the pump. The methods that a patch or the net calls do not: they wait for the next one of the kind.
        internal static HashSet<string> LetGoByItself(ModuleDefinition mod)
        {
            var stages = mod.GetTypes().Where(type => !ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Where(one => one.OpCode == OpCodes.Call && ((MethodReference)one.Operand).DeclaringType.Name == "Pump" && ((MethodReference)one.Operand).Name == "Add").Select(Handed)
                .Where(method => method != null && method.HasBody).Select(method => method!);
            var all = Reach(mod, stages);
            all.UnionWith(From(mod, "ForgetGone"));
            var emptied = new HashSet<string>(all.SelectMany(Growing.EmptiedBy));
            emptied.UnionWith(all.SelectMany(method => method.Body.Instructions).Where(one => one.Operand is MethodReference called && called.DeclaringType.Name == "GoneThings"
                && called.Name == "LetGoOf" && one.Previous.OpCode == OpCodes.Ldsfld).Select(one => (FieldReference)one.Previous.Operand).Select(field => field.DeclaringType.Name + "." + field.Name));
            // "Class.field.itsField": that code reads the static, and a method of the object that it comes to takes things out.
            var read = new HashSet<string>(ReadBy(all));
            var inside = new HashSet<string>(all.Where(method => !method.IsStatic).SelectMany(Growing.EmptiedInside));
            foreach (string list in Lists(mod).Where(list => list.Split('.').Length == 3 && read.Contains(Static(list)) && inside.Contains(TypeOf(mod, Static(list)) + "." + list.Split('.')[2])))
                emptied.Add(list);
            return emptied;
        }

        private static string TypeOf(ModuleDefinition mod, string held) => Bare(mod.GetTypes().Where(type => type.Name == held.Split('.')[0]).SelectMany(type => type.Fields)
            .First(field => field.Name == held.Split('.')[1]).FieldType).Name;

        private static MethodDefinition? Handed(Instruction call)
        {
            for (var before = call.Previous; before != null; before = before.Previous)
                if (before.OpCode == OpCodes.Ldftn) return ((MethodReference)before.Operand).Resolve();
            return null;
        }

        private static HashSet<MethodDefinition> From(ModuleDefinition mod, params string[] hooks) => Reach(mod, Hooks(mod, hooks));

        private static IEnumerable<MethodDefinition> Hooks(ModuleDefinition mod, string[] hooks) => mod.GetTypes().Where(type => !ForTests(type)).Where(type => type.Name == "Plugin" || type.CustomAttributes.Any(mark => mark.AttributeType.Name == "ModFeatureAttribute"))
                .SelectMany(type => type.Methods).Where(method => method.HasBody && hooks.Contains(method.Name));

        // These, and all of the mod's own that they call, however many calls further.
        private static HashSet<MethodDefinition> Reach(ModuleDefinition mod, IEnumerable<MethodDefinition> from)
        {
            var next = new Queue<MethodDefinition>(from);
            var seen = new HashSet<MethodDefinition>(next);
            while (next.Count > 0)
                foreach (var one in next.Dequeue().Body.Instructions)
                    if (one.Operand is MethodReference called && ReferenceEquals(called.DeclaringType.Scope, mod) && called.Resolve() is MethodDefinition to && to.HasBody && !ForTests(to.DeclaringType)
                        && seen.Add(to)) next.Enqueue(to);
            return seen;
        }

        /// <summary>Statics that name one thing of a floor, or some in an array or an object of the mod, and are no lists: "Class.field", with the type.</summary>
        internal static List<string> Singles(ModuleDefinition mod)
        {
            var found = new List<string>();
            foreach (var type in mod.GetTypes().Where(type => !ForTests(type) && !type.Name.StartsWith("<>")))
                foreach (var field in type.Fields.Where(field => field.IsStatic && !field.Name.StartsWith("<>") && !IsList(Bare(field.FieldType))
                    && !Bare(field.FieldType).Name.StartsWith("SharedSearch"))) // those: SharedSearch.ForgetAll
                    if (LeadsToAWizard(field.FieldType, new HashSet<string>())) found.Add(type.Name + "." + field.Name);
            return found.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        // A thing of the engine that is destroyed is an empty shell. What weighs is an object of the game or the mod through whose fields a wizard or an enemy can be reached.
        private static bool LeadsToAWizard(TypeReference type, HashSet<string> seen)
        {
            type = Bare(type);
            if (type is GenericParameter || !seen.Add(type.FullName) || type.IsPrimitive || type.FullName == "System.String") return false;
            if (type.FullName == "System.Object") return true;
            if (type.Name.StartsWith("WeakReference") || type.Name.StartsWith("FieldRef") || type.Name.StartsWith("Func`") || type.Name.StartsWith("Action")) return false;
            if (type is GenericInstanceType of && of.GenericArguments.Any(one => LeadsToAWizard(one, seen) || IsOfMod(type) && IsCode(one))) return true;
            if (!IsOfMod(type) && !type.Scope.Name.StartsWith("Assembly-CSharp")) return false;
            for (var own = type.Resolve(); own != null; own = own.BaseType?.Resolve())
            {
                if (own.FullName == "Entity") return true;
                if (own.BaseType?.FullName == "System.MulticastDelegate" || own.IsEnum) return false;
                if (own.Fields.Any(field => !field.IsStatic && LeadsToAWizard(field.FieldType, seen))) return true;
                if (own.BaseType == null || !IsOfMod(own.BaseType) && !own.BaseType.Scope.Name.StartsWith("Assembly-CSharp")) break;
                if (own.BaseType is GenericInstanceType from && from.GenericArguments.Any(one => LeadsToAWizard(one, seen))) return true;
            }
            return false;
        }

        /// <summary>The statics that the mod's own code lets go of from OnSceneLoaded or ForgetGone on: null, a new or an empty one written over it, or Clear called on it or with it.</summary>
        internal static HashSet<string> LetGoAsASceneLoads(ModuleDefinition mod) => new HashSet<string>(FromASceneLoad(mod).SelectMany(LetGoBy));

        /// <summary>The same for any method of the mod that is no test: what is held while a call runs.</summary>
        internal static HashSet<string> LetGoAtAll(ModuleDefinition mod) =>
            new HashSet<string>(mod.GetTypes().Where(type => !ForTests(type)).SelectMany(type => type.Methods).Where(method => method.HasBody && method.Name != ".cctor").SelectMany(LetGoBy));

        private static IEnumerable<string> LetGoBy(MethodDefinition method)
        {
            foreach (var one in method.Body.Instructions)
            {
                if (!(one.Operand is FieldReference field) || !(one.OpCode == OpCodes.Stsfld || one.OpCode == OpCodes.Ldsfld || one.OpCode == OpCodes.Ldsflda)) continue;
                if (one.OpCode == OpCodes.Stsfld ? Empty(one.Previous) : IsCleared(one)) yield return field.DeclaringType.Name + "." + field.Name;
            }
        }

        private static bool Empty(Instruction? before)
        {
            while (before != null && (before.OpCode == OpCodes.Dup || before.OpCode == OpCodes.Stsfld)) before = before.Previous; // a = b = null
            return before != null && (before.OpCode == OpCodes.Ldnull || before.OpCode == OpCodes.Newobj || before.OpCode == OpCodes.Newarr || before.OpCode.Name.StartsWith("ldloc"));
        }

        private static bool IsCleared(Instruction one)
        {
            int steps = 0;
            for (var next = one.Next; next != null && steps++ < 16; next = next.Next)
            {
                if (next.OpCode == OpCodes.Initobj) return true;
                if ((next.OpCode == OpCodes.Stelem_Ref || next.OpCode == OpCodes.Stelem_Any || next.OpCode == OpCodes.Stfld) && Empty(next.Previous)) return true;
                if (next.OpCode == OpCodes.Newobj || next.OpCode == OpCodes.Ldftn || next.Operand is FieldReference kept && kept.DeclaringType.Name.StartsWith("<>")) continue; // the question that Forget is given
                if (next.Operand is MethodReference called && called.Name != "get_Length") return called.Name.StartsWith("Clear") || called.Name.StartsWith("Forget") || called.Name.StartsWith("Reset");
                if ((next.OpCode == OpCodes.Ldsfld || next.OpCode == OpCodes.Ldsflda) && next.Operand != one.Operand) return false;
            }
            return false;
        }

        /// <summary>What is handed to GoneThings: the static that was read last before the call.</summary>
        internal static HashSet<string> Swept(ModuleDefinition mod)
        {
            var swept = new HashSet<string>();
            foreach (var method in mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
                foreach (var call in method.Body.Instructions.Where(one => one.OpCode == OpCodes.Call && ((MethodReference)one.Operand).DeclaringType.Name == "GoneThings"
                    && ((MethodReference)one.Operand).Name == "Sweep"))
                    for (var before = call.Previous; before != null; before = before.Previous)
                        if (before.OpCode == OpCodes.Ldsfld && IsList(((FieldReference)before.Operand).FieldType))
                        {
                            swept.Add(((FieldReference)before.Operand).DeclaringType.Name + "." + ((FieldReference)before.Operand).Name);
                            break;
                        }
            return swept;
        }

        // The Diagnostics count here, unlike in Growing: a player with "Problem Recorder" on has the recorder too, and what it named stayed as well. SyncRecorder._helpers held every
        // minion, turret and seeker of 51 rounds, with 12,000 objects and 93 to 97 MB (soak-versus-4p 2026-12-30_15-26-47).
        private static bool ForTests(TypeDefinition type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Namespace.EndsWith(".AutoTest");
        }

        private static TypeReference Bare(TypeReference type)
        {
            while (type is ArrayType array) type = array.ElementType;
            return type;
        }

        private static bool IsList(TypeReference type) => type is GenericInstanceType && type.Namespace == "System.Collections.Generic" && !type.Name.StartsWith("IEqualityComparer");

        private static bool IsCode(TypeReference type) => type.Name.StartsWith("Func`") || type.Name.StartsWith("Action") || type.Name.StartsWith("Predicate`")
            || IsOfMod(type) && type.Resolve()?.BaseType?.FullName == "System.MulticastDelegate";

        private static bool IsOfMod(TypeReference type) => !(type is GenericParameter) && type.Namespace.StartsWith("WolMultiplayer")
            || type.DeclaringType != null && IsOfMod(type.DeclaringType);

        // Whether a type of the mod keeps something of the type that is put in for its T.
        private static bool Mentions(TypeReference type, HashSet<string> seen)
        {
            type = Bare(type);
            if (type is GenericParameter) return true;
            if (!seen.Add(type.FullName)) return false;
            if (IsOfMod(type)) return type.Resolve() is TypeDefinition own && own.Fields.Any(field => !field.IsStatic && Mentions(field.FieldType, seen));
            return type is GenericInstanceType of && of.GenericArguments.Any(one => Mentions(one, seen));
        }

        // Something of the game or the engine that has a life of its own, or an object of the mod that names one.
        private static bool OfTheGame(TypeReference type, HashSet<string> seen)
        {
            type = Bare(type);
            if (type is GenericParameter || !seen.Add(type.FullName)) return false;
            if (IsCode(type)) return true; // what it is to do later names whom to: LateBursts kept 32 shots of rounds long over that way, 22 to 31 MB, and had no row here
            if (type.Name.StartsWith("FieldRef") || type.Name.StartsWith("WeakReference")) return false; // hold nothing
            if (type is GenericInstanceType of && of.GenericArguments.Any(one => OfTheGame(one, seen))) return true;
            if (type.FullName == "System.Object") return true;
            if (type.Namespace.StartsWith("System") && type.DeclaringType == null) return false;
            if (IsOfMod(type)) return type.Resolve() is TypeDefinition own && own.Fields.Any(field => !field.IsStatic && OfTheGame(field.FieldType, seen));
            return !type.IsValueType && (type.Scope.Name.StartsWith("Assembly-CSharp") || type.Scope.Name.StartsWith("UnityEngine"));
        }
    }
}
