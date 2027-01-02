using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // C# asks for the kind before it can name a part that only some kinds have: "npc switch { LoopNpc loop => loop.platCost, JewelerNpc jeweler => jeweler.cost ...". Reflection asked any
    // object that has a part of this name. Whoever turns the one into the other writes down the kinds that come to mind, and one that is left out throws or gets nothing, and only once it is met
    // (O1333: the outfit merchant of the hub had no price, and no reading of the differences had shown it). So each such list is held against the game: a class of the game that can stand where the kinds
    // are told apart, and has a part of the same name and type, its own or of a class above it, is one of the kinds or a line of coverage/kinds.tsv with the reason.
    //   A list is what one method, with its lambdas and steps, tells apart of values of one declared type: two kinds or more of which it uses a part that the declared type has not.
    //   Where the declared type says nothing (object, MonoBehaviour), the nearest class of the game above all its kinds is taken for it. Where the kinds have none in
    //   common the whole game could stand there: such a list has one line with "any", and its reason says what makes it complete.
    //   Not seen: a single cast (one kind: it says which one it means), and lists of types whose parts are found by name (Reflected.cs has a line for each).
    internal static class Kinds
    {
        private const string List = "coverage/kinds.tsv"; // method of the mod, classes of the game with commas between them, why
        private const string Any = "any";

        private sealed class Told
        {
            internal string Where = "";
            internal TypeDefinition? Declared;
            internal readonly HashSet<TypeDefinition> Kinds = new HashSet<TypeDefinition>();
            internal readonly Dictionary<string, HashSet<TypeDefinition>> From = new Dictionary<string, HashSet<TypeDefinition>>(); // part -> the classes that bring it
            internal IEnumerable<string> Parts = new string[0];
        }

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var lists = Lists(mod.GetTypes(), game.GetTypes().ToList(), 2);
            var faults = Compare(lists, game.GetTypes().ToList(), File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').ToList(), Builds.IsForTests(mod), out int looked);
            Console.WriteLine($"{lists.Count} lists of kinds ({lists.Sum(one => one.Kinds.Count)} kinds), {looked} other classes of the game have the same part");
            if (Environment.GetEnvironmentVariable("KINDS") == "all") // every cast, also those of one kind: for a person who reads them
                foreach (var one in Lists(mod.GetTypes(), game.GetTypes().ToList(), 1))
                    Console.WriteLine($"KINDS\t{one.Where}\t{one.Declared?.Name}\t{string.Join(",", one.Kinds.Select(Name).ToArray())}\t{string.Join(",", one.Parts.Select(part => part + " of " + string.Join("+", one.From[part].Select(Name).ToArray())).ToArray())}\t{string.Join(",", Left(one, game.GetTypes()).Select(Name).ToArray())}");
            if (Environment.GetEnvironmentVariable("KINDS") == "all")
                foreach (string one in Hidden(mod.GetTypes(), game.GetTypes().ToList())) Console.WriteLine("HIDDEN\t" + one);
            if (lists.Count < 10) faults.Add($"Kinds found {lists.Count} lists of kinds in the mod: it no longer sees them");
            return faults;
        }

        private static List<string> Compare(List<Told> lists, List<TypeDefinition> game, List<string> lines, bool forTests, out int looked)
        {
            var faults = new List<string>();
            var rows = new Dictionary<string, string>();
            foreach (string line in lines)
            {
                var words = line.Split('\t');
                if (words.Length != 3 || words[2].Trim().Length < 10) { faults.Add($"{List}: no method, class and reason, with tabs between them: {line}"); continue; }
                foreach (string kind in words[1].Split(','))
                {
                    string key = words[0] + "\t" + kind.Trim();
                    if (rows.ContainsKey(key)) faults.Add($"{List}: {words[0]} with {kind.Trim()} stands there twice");
                    rows[key] = words[2];
                }
            }
            var used = new HashSet<string>();
            looked = 0;
            foreach (var one in lists)
            {
                if (one.Declared == null)
                {
                    string any = one.Where + "\t" + Any;
                    if (!rows.ContainsKey(any)) faults.Add($"{one.Where} tells {string.Join(", ", one.Kinds.Select(Name).OrderBy(name => name, StringComparer.Ordinal).ToArray())} apart, which have no class in common: say in {List}, with \"{Any}\", what makes the list complete");
                    used.Add(any);
                }
                foreach (var left in Left(one, game))
                {
                    looked++;
                    string key = one.Where + "\t" + Name(left);
                    if (!rows.ContainsKey(key)) faults.Add($"{one.Where} tells {string.Join(", ", one.Kinds.Select(Name).OrderBy(name => name, StringComparer.Ordinal).ToArray())} apart and leaves out {Name(left)}, which has the same part ({string.Join(", ", one.Parts.OrderBy(name => name, StringComparer.Ordinal).ToArray())}): add it, or say in {List} why it never comes there");
                    used.Add(key);
                }
            }
            foreach (var row in rows)
            {
                string? players = Builds.OfPlayers(row.Value, forTests, used.Contains(row.Key));
                if (players == null ? !used.Contains(row.Key) : players != "")
                    faults.Add($"{List}: {row.Key.Replace("\t", " with ")} " + (players ?? "is no longer left out: take the line away"));
            }
            return faults;
        }

        private static string Name(TypeDefinition type) => type.DeclaringType == null ? type.Name : Name(type.DeclaringType) + "." + type.Name;

        private static IEnumerable<TypeDefinition> Above(TypeDefinition? type) // with itself
        {
            for (; type != null; type = Known(type.BaseType)) yield return type;
        }

        private static readonly Dictionary<string, TypeDefinition?> Resolved = new Dictionary<string, TypeDefinition?>();

        private static TypeDefinition? Known(TypeReference? type)
        {
            if (type == null || type.IsGenericParameter || type is ArrayType) return null;
            string name = type.GetElementType().FullName;
            if (Resolved.TryGetValue(name, out var known)) return known;
            return Resolved[name] = All.TryGetValue(name, out known) ? known : type as TypeDefinition;
        }

        private static Dictionary<string, TypeDefinition> All = new Dictionary<string, TypeDefinition>();

        private static string Part(MemberReference one) => one is FieldReference field ? field.Name + ": " + field.FieldType.Name : one.Name + "(" + ((MethodReference)one).Parameters.Count + ")";

        private static IEnumerable<string> PartsOf(TypeDefinition type) => type.Fields.Where(field => !field.IsStatic).Select(Part).Concat(type.Methods.Where(method => !method.IsStatic && !method.IsConstructor).Select(Part));

        /// <summary>The classes of the game that can stand where the list tells apart, have one of its parts, and are none of its kinds.</summary>
        private static IEnumerable<TypeDefinition> Left(Told list, IEnumerable<TypeDefinition> game)
        {
            var declared = list.Declared;
            if (declared == null) return new TypeDefinition[0];
            return game.Where(type => !type.IsAbstract && !type.IsInterface && type.Name[0] != '<' && type != declared && Above(type).Contains(declared) && !Above(type).Any(list.Kinds.Contains)
                && Above(type).TakeWhile(above => above != declared).Any(above => PartsOf(above).Any(list.Parts.Contains)));
        }

        // A class can have a part of the same name as one above it. Reflection on the kind that the object has finds the lower one, C# the one of the declared type.
        private static IEnumerable<string> Hidden(IEnumerable<TypeDefinition> types, List<TypeDefinition> game)
        {
            var below = new Dictionary<string, List<string>>();
            foreach (var type in game)
                foreach (var above in Above(Known(type.BaseType)))
                {
                    foreach (var field in type.Fields.Where(one => !one.IsStatic && above.Fields.Any(its => !its.IsStatic && its.Name == one.Name))) Add(above, field, type);
                    foreach (var method in type.Methods.Where(one => !one.IsStatic && !one.IsConstructor && (!one.IsVirtual || one.IsNewSlot) && above.Methods.Any(its => !its.IsStatic && its.Name == one.Name && its.Parameters.Count == one.Parameters.Count))) Add(above, method, type);
                }
            void Add(TypeDefinition above, MemberReference part, TypeDefinition type)
            {
                string key = above.FullName + "::" + Part(part);
                if (!below.TryGetValue(key, out var all)) below[key] = all = new List<string>();
                all.Add(Name(type));
            }
            foreach (var type in types)
                foreach (var method in type.Methods.Where(method => method.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MemberReference part && !(part is TypeReference) && step.OpCode.Code != Code.Ldtoken && below.TryGetValue(part.DeclaringType.GetElementType().FullName + "::" + Part(part), out var all))
                            yield return Whose(method) + "\t" + part.DeclaringType.Name + "." + Part(part) + "\t" + string.Join(",", all.ToArray());
        }

        private static List<Told> Lists(IEnumerable<TypeDefinition> types, List<TypeDefinition> game, int least)
        {
            var read = types.ToList();
            All = new Dictionary<string, TypeDefinition>();
            foreach (var type in read.Concat(game)) All[type.FullName] = type;
            Resolved.Clear();
            var ofGame = new HashSet<TypeDefinition>(game);
            var found = new Dictionary<string, Told>();
            foreach (var type in read)
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    var casts = new List<KeyValuePair<TypeDefinition, TypeReference?>>();
                    var used = new List<MemberReference>();
                    foreach (var step in method.Body.Instructions)
                    {
                        if ((step.OpCode.Code == Code.Isinst || step.OpCode.Code == Code.Castclass) && Known((TypeReference)step.Operand) is TypeDefinition kind && ofGame.Contains(kind))
                            casts.Add(new KeyValuePair<TypeDefinition, TypeReference?>(kind, Before(step, method)));
                        else if (step.Operand is MemberReference part && !(part is TypeReference) && step.OpCode.Code != Code.Ldtoken && step.OpCode.Code != Code.Newobj) used.Add(part);
                    }
                    if (casts.Count == 0) continue;
                    foreach (var cast in casts)
                    {
                        var declared = Known(cast.Value);
                        if (declared != null && !ofGame.Contains(declared)) declared = null;
                        var parts = used.Where(part => Known(part.DeclaringType) is TypeDefinition its && its != declared && Above(cast.Key).TakeWhile(above => above != declared).Contains(its)).ToList();
                        if (parts.Count == 0) continue;
                        string where = Whose(method), key = where + "\t" + (cast.Value?.FullName ?? "?");
                        if (!found.TryGetValue(key, out var list)) found[key] = list = new Told { Where = where, Declared = declared };
                        list.Kinds.Add(cast.Key);
                        foreach (var part in parts)
                        {
                            if (!list.From.TryGetValue(Part(part), out var from)) list.From[Part(part)] = from = new HashSet<TypeDefinition>();
                            from.Add(Known(part.DeclaringType)!);
                        }
                    }
                }
            foreach (var list in found.Values.Where(list => list.Declared == null))
                list.Declared = Above(list.Kinds.First()).FirstOrDefault(above => ofGame.Contains(above) && !list.Kinds.Contains(above) && list.Kinds.All(kind => Above(kind).Contains(above)));
            foreach (var list in found.Values) list.Parts = list.From.Where(part => part.Value.Count >= least).Select(part => part.Key).ToList();
            return found.Values.Where(list => list.Parts.Any()).OrderBy(list => list.Where, StringComparer.Ordinal).ToList();
        }

        /// <summary>Class.Method in the source, for lambdas and steps too.</summary>
        private static string Whose(MethodDefinition method)
        {
            var type = method.DeclaringType;
            string name = method.Name;
            while (true)
            {
                if (name.Length > 1 && name[0] == '<' && name.IndexOf('>') > 1) name = name.Substring(1, name.IndexOf('>') - 1);
                if (type.DeclaringType == null || type.Name[0] != '<') break;
                if (type.Name.IndexOf('>') > 1) name = type.Name;
                type = type.DeclaringType;
            }
            return Name(type) + "." + name;
        }

        /// <summary>The declared type of the value that is asked for its kind.</summary>
        private static TypeReference? Before(Instruction step, MethodDefinition method)
        {
            var from = step.Previous;
            while (from != null && (from.OpCode.Code == Code.Dup || from.OpCode.Code == Code.Nop)) from = from.Previous;
            if (from == null) return null;
            switch (from.OpCode.Code)
            {
                case Code.Ldarg_0: return method.IsStatic ? method.Parameters[0].ParameterType : method.DeclaringType;
                case Code.Ldarg_1: return method.Parameters[method.IsStatic ? 1 : 0].ParameterType;
                case Code.Ldarg_2: return method.Parameters[method.IsStatic ? 2 : 1].ParameterType;
                case Code.Ldarg_3: return method.Parameters[method.IsStatic ? 3 : 2].ParameterType;
                case Code.Ldarg: case Code.Ldarg_S: return ((ParameterReference)from.Operand).ParameterType;
                case Code.Ldloc_0: return method.Body.Variables[0].VariableType;
                case Code.Ldloc_1: return method.Body.Variables[1].VariableType;
                case Code.Ldloc_2: return method.Body.Variables[2].VariableType;
                case Code.Ldloc_3: return method.Body.Variables[3].VariableType;
                case Code.Ldloc: case Code.Ldloc_S: return ((VariableReference)from.Operand).VariableType;
                case Code.Ldind_Ref: return from.Previous?.Operand is ParameterReference by ? by.ParameterType.GetElementType() : null;
                case Code.Ldfld: case Code.Ldsfld: return ((FieldReference)from.Operand).FieldType;
                case Code.Call: case Code.Callvirt: return ((MethodReference)from.Operand).ReturnType;
                default: return null;
            }
        }

        internal class SampleBase { }
        internal class SamplePriced : SampleBase { internal int Cost = 1; }
        internal class SampleSame : SampleBase { internal int Cost = 4; }
        internal class SampleDear : SampleBase { internal int Price = 2; }
        internal class SampleLeftOut : SampleBase { internal int Cost = 3; }
        internal class SampleHeir : SampleLeftOut { }
        internal class SampleUnderKind : SamplePriced { }
        internal class SampleOtherType : SampleBase { internal string Cost = ""; }
        internal static int SampleCost(SampleBase one) => one is SamplePriced priced ? priced.Cost : one is SampleSame same ? same.Cost : one is SampleDear dear ? dear.Price : 0;
        internal static int SampleOne(SampleBase one) => ((SamplePriced)one).Cost;

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Kinds).Assembly.Location).GetType(typeof(Kinds).FullName);
            var game = own.NestedTypes.Where(type => type.Name.StartsWith("Sample", StringComparison.Ordinal)).ToList();
            var lists = Lists(new[] { own }, game, 2);
            if (lists.Count != 1 || lists[0].Where != "Kinds.SampleCost") return "a list of kinds: found " + string.Join(" ", lists.Select(list => list.Where).ToArray());
            string left = string.Join(" ", Left(lists[0], game).Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
            if (left != "SampleHeir SampleLeftOut") return "a kind that a list leaves out: found " + left;
            var rows = new List<string> { "Kinds.SampleCost\tKinds.SampleLeftOut\tit never comes there" };
            if (Compare(lists, game, rows, true, out _).Count != 1) return "a kind that is left out without a reason";
            rows.Add("Kinds.SampleCost\tKinds.SampleHeir\tit never comes there");
            if (Compare(lists, game, rows, true, out _).Count != 0) return "that a reason is right";
            rows.Add("Kinds.SampleCost\tKinds.SampleOtherType\tit never comes there");
            return Compare(lists, game, rows, true, out _).Count == 1 ? null : "a reason for a kind that nobody leaves out";
        }
    }
}
