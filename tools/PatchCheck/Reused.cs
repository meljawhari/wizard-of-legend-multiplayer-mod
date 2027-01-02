using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The game takes some things from a store and uses them again and again. A setting that the mod changes on one of them stays for every later use, also in a game alone, unless somebody sets it anew:
    // an orb of the lightning boss that was once told where to come down never stopped at a wall again (attack-meets-4 2026-12-30_19-00-21, 45.9 s). So each setting that the mod changes on
    // such a thing, or on a part of it, has a row in coverage/reused.tsv: which method of the game or of the mod puts it right, or why it does no harm. That method has to write it.
    // Found: fields (written as they are, by their address, through a FieldRef, or by a patch's "ref ___field"), and what a method that has such a thing in its hands sets on the engine's parts (enabled, colour, scale, speed, layer ...).
    // Scale, layer and parent count on whatever the mod sets them. Not found: places, turns and SetActive on what is only known as a GameObject or a Transform; those were read by hand (head of the list).
    internal static class Reused
    {
        private const string List = "coverage/reused.tsv"; // Class.field or Class.method set_x, who puts it right, why
        private const string Harmless = "-", Constructor = ".ctor";
        private const int FewestKinds = 30;
        private static readonly string[] Sets =
        {
            "set_enabled", "set_color", "set_localScale", "set_speed", "set_layer", "set_isTrigger", "set_gravityScale", "set_isKinematic", "set_sortingOrder", "set_sortingLayerName", "set_sprite", "set_size",
            "set_radius", "set_offset", "set_flipX", "set_parent", "SetParent", "set_simulated", "set_material", "set_mass", "set_drag", "set_constraints", "SetColor", "SetFloat"
        };

        // What a thing keeps from one use to the next whatever it is: asked for wherever the mod does it, also on a plain object or transform.
        private static readonly string[] OnAnything = { "set_localScale", "set_layer", "set_parent", "SetParent" };

        internal static List<string> Faults(string dll, string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            ModuleDefinition mod = Opened.Of(dll), game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var kinds = Kinds(game, mod);
            var found = Changes(mod, kinds, type => !Growing.ForTests(type));
            var faults = Compare(found, rows, Builds.IsForTests(mod), mod, game);
            if (kinds.Count < FewestKinds) faults.Add($"only {kinds.Count} kinds of things from a store found: tools/PatchCheck/Reused.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} settings that the mod changes on things from a store, each with who puts it right in {List}");
            return faults;
        }

        private static List<string> Compare(Dictionary<string, HashSet<string>> found, List<string[]> rows, bool tests, ModuleDefinition mod, ModuleDefinition game)
        {
            var faults = found.Where(one => rows.All(row => row[0] != one.Key)).OrderBy(one => one.Key)
                .Select(one => $"{one.Key}: changed on a thing that the game uses again, by {string.Join(", ", one.Value.OrderBy(name => name).ToArray())}. Who puts it right before the next use? {List} does not say").ToList();
            foreach (var row in rows)
                if (row.Length != 3 || row[2].Trim().Length < 15) faults.Add($"{List}: {row[0]} needs who puts it right (or {Harmless}), and why");
                else if (Builds.OfPlayers(row[2], tests, found.ContainsKey(row[0])) is string fault)
                {
                    if (fault != "") faults.Add($"{List}: {row[0]} {fault}");
                }
                else if (!found.ContainsKey(row[0])) faults.Add($"{List}: {row[0]} is changed no more");
                else if (row[1] != Harmless && !Writes(row[0], row[1], mod) && !Writes(row[0], row[1], game)) faults.Add($"{List}: {row[0]}: {row[1]} does not write it, or is not there");
            return faults;
        }

        /// <summary>By name: what comes from a store, what it is made from, and the parts that it has as fields.</summary>
        private static HashSet<string> Kinds(params ModuleDefinition[] all)
        {
            var kinds = new HashSet<string>();
            foreach (var called in all.SelectMany(module => module.GetTypes()).SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Select(step => step.Operand).OfType<GenericInstanceMethod>().Where(called => called.Name.EndsWith("PoolItem", StringComparison.Ordinal)))
                kinds.Add(called.GenericArguments[0].FullName);
            var game = all[0];
            foreach (string kind in kinds.ToList())
                for (var type = game.GetType(kind); type != null; type = type.BaseType == null ? null : game.GetType(type.BaseType.FullName))
                {
                    kinds.Add(type.FullName);
                    foreach (var part in type.Fields.Where(field => !field.IsStatic).Select(field => game.GetType(field.FieldType.FullName)).Where(IsPart)) kinds.Add(part!.FullName);
                }
            // Named by it as a target or an owner, and in no store themselves. The shots of the bosses are in one: Projectile stays.
            kinds.ExceptWith(new[] { "Entity", "Enemy", "Player", "Boss", "Item", "Npc", "Health" });
            return kinds;

            bool IsPart(TypeDefinition? type)
            {
                for (; type != null; type = type.BaseType == null ? null : game.GetType(type.BaseType.FullName))
                    if (type.BaseType?.FullName == "UnityEngine.MonoBehaviour") return true;
                return false;
            }
        }

        /// <summary>What is changed, and by which methods.</summary>
        private static Dictionary<string, HashSet<string>> Changes(ModuleDefinition module, HashSet<string> kinds, Func<TypeDefinition, bool> which)
        {
            var found = new Dictionary<string, HashSet<string>>();
            var names = RefNames(module);
            foreach (var method in module.GetTypes().Where(which).SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                foreach (string what in FieldsOf(method, kinds, names)) Add(what);
                bool holds = Holds(method, kinds);
                foreach (string set in SetsOf(method))
                    if (holds || OnAnything.Contains(set)) Add($"{NameOf(method)} {set}");

                void Add(string what)
                {
                    if (!found.TryGetValue(what, out var by)) found[what] = by = new HashSet<string>();
                    by.Add(NameOf(method));
                }
            }
            return found;
        }

        private static bool Writes(string what, string who, ModuleDefinition module)
        {
            int space = what.IndexOf(' ');
            var bodies = module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody && NameOf(method) == who);
            if (space >= 0) return bodies.Any(method => SetsOf(method).Contains(what.Substring(space + 1)));
            string field = what.Substring(what.LastIndexOf('.') + 1);
            var names = RefNames(module);
            return bodies.Any(method => FieldsOf(method, null, names).Any(one => one.EndsWith("." + field, StringComparison.Ordinal)));
        }

        private static IEnumerable<string> SetsOf(MethodDefinition method) => method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>()
            .Where(called => called.DeclaringType.Namespace == "UnityEngine" && Sets.Contains(called.Name)).Select(called => called.Name).Distinct();

        // As an argument, in a local, or fetched: GetComponent<ThrownItem>(), or out of a field.
        private static bool Holds(MethodDefinition method, HashSet<string> kinds) =>
            method.Parameters.Select(one => one.ParameterType).Concat(method.Body.Variables.Select(one => one.VariableType)).Concat(method.Body.Instructions.SelectMany(Gives))
                .Any(type => type != null && kinds.Contains(type.GetElementType().FullName));

        private static IEnumerable<TypeReference> Gives(Instruction step)
        {
            if (step.Operand is FieldReference field) yield return field.FieldType;
            if (step.Operand is MethodReference called) yield return called.ReturnType;
            if (step.Operand is GenericInstanceMethod fetched)
                foreach (var kind in fetched.GenericArguments) yield return kind;
        }

        // kinds: null = all.
        private static IEnumerable<string> FieldsOf(MethodDefinition method, HashSet<string>? kinds, Dictionary<string, string> names)
        {
            var code = method.Body.Instructions;
            var taken = new HashSet<int>();
            for (int i = 0; i < code.Count; i++)
            {
                if ((code[i].OpCode == OpCodes.Stfld || code[i].OpCode == OpCodes.Ldflda) && ByAddress.IsWritten(code[i]) && code[i].Operand is FieldReference field && method.Name != Constructor && (kinds == null || kinds.Contains(field.DeclaringType.FullName)))
                    yield return field.DeclaringType.Name + "." + field.Name;
                if (!(code[i].Operand is MethodReference called) || called.Name != "Invoke" || !IsRef(called.DeclaringType)) continue;
                // The last one that nobody has used yet: F(thing) = G(other).
                int from = i - 1;
                while (from >= 0 && (taken.Contains(from) || !(code[from].OpCode == OpCodes.Ldsfld && ((FieldReference)code[from].Operand).FieldType.FullName == called.DeclaringType.FullName))) from--;
                if (from < 0) continue;
                taken.Add(from);
                if (i + 1 < code.Count && (code[i + 1].OpCode.Name.StartsWith("ldind", StringComparison.Ordinal) || code[i + 1].OpCode == OpCodes.Ldobj)) continue; // read
                string kind = ((GenericInstanceType)called.DeclaringType).GenericArguments[0].FullName;
                if ((kinds == null || kinds.Contains(kind)) && names.TryGetValue(((FieldReference)code[from].Operand).FullName, out string? name)) yield return kind.Split('.', '/').Last() + "." + name;
            }
            // A patch: ref T ___field.
            var its = method.Parameters.FirstOrDefault(one => one.Name == "__instance")?.ParameterType;
            foreach (var given in method.Parameters.Where(one => one.Name.StartsWith("___", StringComparison.Ordinal) && one.ParameterType.IsByReference))
                if (its != null && (kinds == null || kinds.Contains(its.FullName))) yield return its.Name + "." + given.Name.Substring(3);
        }

        // Never called: what the self-test reads.
        private sealed class SampleThing
        {
            public float Speed;
        }

        private static class Samples
        {
            private static void Changes(SampleThing thing) => thing.Speed = 0f;
            private static float Looks(SampleThing thing) => thing.Speed;
            private static void PutsBack(SampleThing thing) => thing.Speed = 1f;
        }

        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Reused).Assembly.Location);
            var found = Changes(own, new HashSet<string> { own.GetType(typeof(Reused).FullName).NestedTypes.Single(type => type.Name == nameof(SampleThing)).FullName }, type => true);
            const string Setting = nameof(SampleThing) + ".Speed", Reason = "a reason that is long enough";
            if (found.Count != 1 || !found.ContainsKey(Setting)) return "a setting changed on a thing from a store";
            if (found[Setting].Contains("Samples.Looks")) return "that a setting was only read";
            int Count(params string[][] rows) => Compare(found, rows.ToList(), false, own, own).Count;
            if (Count() != 1) return "that a changed setting has no row";
            if (Count(new[] { Setting, "Samples.Looks", Reason }) != 1) return "that the method named does not write the setting";
            if (Count(new[] { Setting, Harmless, "short" }) != 1) return "that a row has no reason";
            return Count(new[] { Setting, "Samples.PutsBack", Reason }) == 0 ? null : "that a setting is put right";
        }

        private static bool IsRef(TypeReference type) => type is GenericInstanceType && type.Name.StartsWith("FieldRef`2", StringComparison.Ordinal);

        /// <summary>The names of the fields that the mod's FieldRefs stand for.</summary>
        private static Dictionary<string, string> RefNames(ModuleDefinition module)
        {
            var names = new Dictionary<string, string>();
            foreach (var method in module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                string? last = null;
                foreach (var step in method.Body.Instructions)
                    if (step.OpCode == OpCodes.Ldstr) last = (string)step.Operand;
                    else if (step.OpCode == OpCodes.Stsfld && last != null && step.Operand is FieldReference field && IsRef(field.FieldType)) names[field.FullName] = last;
            }
            return names;
        }

        private static string NameOf(MethodDefinition method)
        {
            var type = method.DeclaringType;
            while (type.DeclaringType != null && type.Name.IndexOf('<') >= 0) type = type.DeclaringType;
            return type.Name + "." + method.Name;
        }
    }
}
