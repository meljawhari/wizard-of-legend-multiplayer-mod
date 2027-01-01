using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What the mod itself puts into the world, nobody ends unless somebody was thought of: the game ends its own things in the state that made them, or lets them hang under
    // something that goes. The circle of a Bolt Rail was made without the rail that it hangs under in the game, and stayed on the guests until the floor was left
    // (spells-lightning 2026-12-30_15-50-32). So every place where the mod makes an object has a line in coverage/made.tsv: who ends it, and when.
    // Where the code can tell, the answer is held against it: a kind that is said to end itself has to do so, a parent has to be there, a method has to exist and to end something.
    // Not found: what a method of the game makes that the mod only calls (states, attacks), for there the game's own answer holds.
    internal static class Made
    {
        private const string List = "coverage/made.tsv"; // Class.method, what, who ends it, why
        private const string Itself = "itself", Under = "under", Mod = "mod", Game = "game", Word = "word", Floor = "floor", Screen = "screen";
        private static readonly string[] Makers = { "Create", "Spawn", "Drop" };
        private const int Fewest = 60;

        internal struct Thing
        {
            public string Where, What; // "Class.method", "ThrownCaltrop"
            public bool NoParent;      // read out of the code: made under nothing
            public string Name => Where + " " + What;
        }

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            var mod = Opened.Of(dll);
            var found = Found(mod);
            var faults = Compare(found, rows, Builds.IsForTests(mod), mod, Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")));
            if (found.Count < Fewest) faults.Add($"only {found.Count} places where the mod makes something found: tools/PatchCheck/Made.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} places where the mod makes something, each with who ends it in {List}");
            return faults;
        }

        internal static List<string> Compare(List<Thing> found, List<string[]> rows, bool tests, ModuleDefinition mod, ModuleDefinition game)
        {
            var faults = found.Where(one => rows.All(row => row.Length < 2 || row[0] + " " + row[1] != one.Name))
                .Select(one => $"{one.Name}: the mod makes it. Who ends it, and when, also if its wizard falls or leaves? {List} does not say").ToList();
            foreach (var row in rows)
            {
                if (row.Length != 4 || row[3].Trim().Length < 15)
                {
                    faults.Add($"{List}: {row[0]} needs what, who ends it, and why");
                    continue;
                }
                string name = row[0] + " " + row[1];
                var its = found.Where(one => one.Name == name).ToList();
                if (Builds.OfPlayers(row[3], tests, its.Count > 0) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {name} {fault}");
                }
                else if (its.Count == 0) faults.Add($"{List}: {name} is there no more");
                else if (Wrong(row, its, mod, game) is string wrong) faults.Add($"{List}: {name}: {wrong}");
            }
            return faults;
        }

        private static string? Wrong(string[] row, List<Thing> its, ModuleDefinition mod, ModuleDefinition game)
        {
            string[] says = row[2].Split(' ');
            string named = says.Length == 2 ? says[1] : "";
            switch (says[0])
            {
                case Itself when says.Length <= 2:
                    string kind = named != "" ? named : row[1];
                    var type = game.Types.FirstOrDefault(one => one.Name == kind);
                    if (type == null) return $"the game has no kind {kind}: say \"{Itself} <kind>\"";
                    return EndsItself(type) ? null : $"a {kind} never puts itself away";
                case Under when says.Length == 1:
                    return its.Any(one => one.NoParent) ? "it is made under nothing" : null;
                case Mod when says.Length == 2:
                    return Bodies(mod).Any(one => NameOf(one) == named && Calls(one).Any(called => Ends(called) || called.DeclaringType.Name == row[1])) ? null : $"{named} ends nothing, or is not there";
                case Game when says.Length == 2:
                    return Bodies(game).Any(one => one.DeclaringType.Name + "::" + one.Name == named) ? null : $"the game has no {named}";
                case Word: case Floor: case Screen:
                    return says.Length == 1 ? null : $"\"{says[0]}\" stands alone";
                default:
                    return $"who ends it is one of {string.Join(", ", new[] { Itself, Under, Mod, Game, Word, Floor, Screen })}, not \"{row[2]}\"";
            }
        }

        private static bool Ends(MethodReference called) => called.DeclaringType.Name == "Object" && called.Name.StartsWith("Destroy", StringComparison.Ordinal);

        // Destroys its own object, or puts it away for the pool. What it does to others, or only in a coroutine of its own that somebody has to start, does not count.
        internal static bool EndsItself(TypeDefinition type)
        {
            for (TypeDefinition? up = type; up != null; up = up.BaseType as TypeDefinition)
                foreach (var method in up.Methods.Where(method => method.HasBody))
                {
                    var code = method.Body.Instructions;
                    for (int i = 1; i < code.Count; i++)
                    {
                        if (!(code[i].Operand is MethodReference called)) continue;
                        bool away = called.Name == "SetActive" && code[i - 1].OpCode == OpCodes.Ldc_I4_0;
                        if (!away && !Ends(called)) continue;
                        for (int k = i - 1; k >= 1 && k >= i - 3; k--)
                            if (code[k].Operand is MethodReference its && its.Name == "get_gameObject" && code[k - 1].OpCode == OpCodes.Ldarg_0) return true;
                    }
                }
            return false;
        }

        internal static List<Thing> Found(ModuleDefinition mod)
        {
            var found = new List<Thing>();
            foreach (var method in Bodies(mod).Where(one => !Growing.ForTests(one.DeclaringType)))
            {
                var code = method.Body.Instructions;
                for (int i = 0; i < code.Count; i++)
                    if (code[i].Operand is MethodReference called && What(called) is string what)
                        found.Add(new Thing { Where = NameOf(method), What = what, NoParent = called.Name == "ChaosInst" && HasNoParent(code, i, called) });
            }
            return found.GroupBy(one => one.Name).Select(same => new Thing { Where = same.First().Where, What = same.First().What, NoParent = same.Any(one => one.NoParent) })
                .OrderBy(one => one.Name, StringComparer.Ordinal).ToList();
        }

        private static string? What(MethodReference called)
        {
            string type = called.DeclaringType.Name, of = called is GenericInstanceMethod made ? made.GenericArguments[0].Name : "";
            if (type == "Object" && called.Name == "Instantiate" || type == "GameObject" && called.Name == ".ctor") return "GameObject";
            if (type == "Globals" && called.Name == "ChaosInst" || type == "PoolManager" && called.Name == "GetPoolItem") return of;
            // The game's own makers: LightningBurst.CreateBurst, Player.SpawnAllyPortal.
            if (called.HasThis || called.DeclaringType.Scope.Name != "Assembly-CSharp" || !Makers.Any(one => called.Name.StartsWith(one, StringComparison.Ordinal))) return null;
            return called.Name.StartsWith("Create", StringComparison.Ordinal) ? type : type + "." + called.Name;
        }

        // ChaosInst(prefab, parent, place, turn): the parent is null if that is what is loaded right after the prefab.
        private static bool HasNoParent(IList<Instruction> code, int call, MethodReference called)
        {
            for (int i = call - 1; i > 0; i--)
                if (code[i].Operand is MethodReference prefab && prefab.Name.StartsWith("get_", StringComparison.Ordinal) && prefab.Name.EndsWith("Prefab", StringComparison.Ordinal))
                    return code[i + 1].OpCode == OpCodes.Ldnull;
            return false;
        }

        private static IEnumerable<MethodDefinition> Bodies(ModuleDefinition module) => module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody);
        private static IEnumerable<MethodReference> Calls(MethodDefinition method) => method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>();

        // What a lambda or an iterator does counts for the method that holds it.
        private static string NameOf(MethodDefinition method)
        {
            var type = method.DeclaringType;
            string name = method.Name;
            if (name.StartsWith("<", StringComparison.Ordinal) && name.IndexOf('>') > 1) name = name.Substring(1, name.IndexOf('>') - 1);
            while (type.Name.StartsWith("<", StringComparison.Ordinal) && type.DeclaringType != null)
            {
                if (type.Name.IndexOf('>') > 1) name = type.Name.Substring(1, type.Name.IndexOf('>') - 1);
                type = type.DeclaringType;
            }
            return type.Name + "." + name;
        }

        /// <summary>null, or what this check would not notice. The circle of a Bolt Rail, as it was made and as it is made now.</summary>
        internal static string? FindsFaults(string managed)
        {
            var own = Opened.Of(typeof(Made).Assembly.Location);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            List<string> Told(string ends, bool noParent, string what) =>
                Compare(new List<Thing> { new Thing { Where = "A.B", What = what, NoParent = noParent } }, new List<string[]> { new[] { "A.B", what, ends, "one that is long enough" } }, true, own, game);
            if (Compare(new List<Thing> { new Thing { Where = "A.B", What = "Attack" } }, new List<string[]>(), true, own, game).Count != 1) return "a thing without a row";
            foreach (var one in new[]
            {
                new { Ends = "under", NoParent = false, What = "Attack", Right = true }, new { Ends = "under", NoParent = true, What = "Attack", Right = false }, new { Ends = "itself", NoParent = true, What = "Attack", Right = false }, new { Ends = "itself", NoParent = true, What = "FlakField", Right = true }, new { Ends = "itself", NoParent = true, What = "IceBarrier", Right = true },
                new { Ends = "itself GraspingEarth", NoParent = true, What = "GameObject", Right = true }, new { Ends = "itself", NoParent = true, What = "GameObject", Right = false }, new { Ends = "mod Made.Nothing", NoParent = true, What = "GameObject", Right = false }, new { Ends = "mod Made.Compare", NoParent = true, What = "GameObject", Right = false },
                new { Ends = "game Attack::NoSuch", NoParent = true, What = "GameObject", Right = false }, new { Ends = "later", NoParent = true, What = "GameObject", Right = false },
            })
                if ((Told(one.Ends, one.NoParent, one.What).Count == 0) != one.Right) return $"a {one.What} {(one.NoParent ? "under nothing" : "with a parent")} whose end is \"{one.Ends}\": right should be {one.Right}";
            return null;
        }
    }
}
