using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A shot that makes a burst, or more shots, as its flight ends. It also ends when its time is up, and a guest's copy can be over before that, at somebody whom the host's flew
    // past: then the host's burst, with its damage, was seen by no guest (Thunder Orb, soak-coop-3p 2026-12-30_08-35-52). So each of them has a row in coverage/ends.tsv that says
    // how the guests come to see it. The same for one that steers at somebody who moves: a homing missile set off on two guests alone, at a wizard just in reach there, and burst 20 units
    // from the host's (moments-random-versus 2026-12-30_11-42-09). Not found: one that only shows sparks or a sound at its end, and one that makes its burst in another method than ResetProjectile and what that calls.
    internal static class EndBursts
    {
        private const string List = "coverage/ends.tsv"; // class, how, why
        private static readonly string[] Kinds = { "word", "takenback", "same", "open" };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            var rows = File.ReadAllLines(List).Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')).ToList();
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var bursting = Bursting(game);
                var hunting = Hunting(game);
                var shots = bursting.Union(hunting).ToList();
                Console.WriteLine($"{bursting.Count} kinds of shots make something as their flight ends and {hunting.Count} steer at somebody, {rows.Count(row => row.Length > 1 && row[1] == "open")} of them with nobody who says where if their time is up");
                return Compare(shots, rows);
            }
        }

        private static List<string> Bursting(ModuleDefinition game)
        {
            var shots = WallEnds.Shots(game);
            return game.GetTypes().Where(type => shots.ContainsKey(type.Name))
                .Where(type => type.Methods.FirstOrDefault(method => method.Name == "ResetProjectile" && method.HasBody) is MethodDefinition end && Makes(end, new HashSet<MethodDefinition>()))
                .Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        // Its way is made in a method that reads whom it goes for, its own or one that it has from another shot.
        private static List<string> Hunting(ModuleDefinition game)
        {
            var shots = WallEnds.Shots(game);
            var types = game.GetTypes().Where(type => shots.ContainsKey(type.Name)).ToList();
            var steering = new HashSet<string>(types.Where(type => type.Methods.Any(Steers)).Select(type => type.FullName));
            bool Has(TypeDefinition? type) => type != null && (steering.Contains(type.FullName) || Has(type.BaseType as TypeDefinition));
            return types.Where(Has).Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        private static bool Steers(MethodDefinition method)
        {
            if (!method.HasBody) return false;
            var steps = method.Body.Instructions;
            return steps.Any(step => step.OpCode == OpCodes.Stfld && step.Operand is FieldReference way && way.Name == "moveVector") &&
                steps.Any(step => step.OpCode == OpCodes.Ldfld && step.Operand is FieldReference whom && whom.Name.IndexOf("arget", StringComparison.Ordinal) >= 0 && Whom.Contains(whom.FieldType.Name));
        }

        private static readonly string[] Whom = { "Entity", "TargetInfo", "Transform", "Player", "Enemy" };

        // Itself, or in a method of its own class that it calls.
        private static bool Makes(MethodDefinition method, HashSet<MethodDefinition> seen)
        {
            if (!method.HasBody || !seen.Add(method)) return false;
            foreach (var step in method.Body.Instructions)
            {
                if (step.OpCode != OpCodes.Call && step.OpCode != OpCodes.Callvirt || !(step.Operand is MethodReference called)) continue;
                if (called.Name.StartsWith("Create", StringComparison.Ordinal) && called.DeclaringType.Scope == method.Module) return true;
                if (called.DeclaringType.FullName == method.DeclaringType.FullName && called.Resolve() is MethodDefinition own && Makes(own, seen)) return true;
            }
            return false;
        }

        internal static List<string> Compare(ICollection<string> shots, List<string[]> rows)
        {
            var faults = shots.Where(shot => rows.All(row => row[0] != shot))
                .Select(shot => $"{shot} makes something as its flight ends or steers at somebody, and {List} does not say how a guest's ends where the host's does").ToList();
            foreach (var row in rows)
                if (!shots.Contains(row[0])) faults.Add($"{List}: {row[0]} is no shot that makes something as its flight ends or steers at somebody");
                else if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 10) faults.Add($"{List}: {row[0]} needs {string.Join(", ", Kinds)}, and why");
            faults.AddRange(rows.GroupBy(row => row[0]).Where(same => same.Count() > 1).Select(same => $"{List}: {same.Key} is there twice"));
            return faults;
        }

        // The words of FarBursts name a shot by its number, and it has one only if a method in AttackDice.Table made it. A Water Arc is made by its cast itself and had none, so the
        // host said nothing of it (far-ends 2026-12-30_13-00-19). Right: a method that takes the prefab or the shot is in the table, calls one that is, or is called only by such.
        internal static List<string> Unnumbered(Assembly mod, string managed)
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var kinds = (KeyValuePair<Type, string>[])(mod.GetType("WolMultiplayer.FarBursts", true).GetField("Kinds", any) ?? throw new MissingFieldException("FarBursts", "Kinds")).GetValue(null);
            var table = (string[])(mod.GetType("WolMultiplayer.AttackDice", true).GetField("Table", any) ?? throw new MissingFieldException("AttackDice", "Table")).GetValue(null);
            var numbered = new HashSet<string>(table.Select(line => line.Split(':')).SelectMany(line => line[1].Split(' ').Where(name => name != "").Select(name => line[0] + "::" + name.TrimStart('~'))));
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var calls = game.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody && !method.IsConstructor).ToDictionary(NameOf, method => new HashSet<string>(method.Body.Instructions
                    .Select(step => step.Operand).OfType<MethodReference>().SelectMany(NamesOf)), StringComparer.Ordinal);
                return kinds.SelectMany(kind => Unnumbered(kind.Key.Name, calls, numbered)).ToList();
            }
        }

        private static int _same;

        private static string NameOf(MethodDefinition method) =>
            method.DeclaringType.FullName + "::" + method.Name + (method.DeclaringType.Methods.Count(other => other.Name == method.Name) > 1 ? "#" + _same++ : ""); // overloads are apart

        private static IEnumerable<string> NamesOf(MethodReference called)
        {
            yield return called.DeclaringType.FullName + "::" + called.Name;
            if (called is GenericInstanceMethod generic) foreach (var one in generic.GenericArguments) yield return "<" + one.Name + ">";
        }

        private static List<string> Unnumbered(string shot, Dictionary<string, HashSet<string>> calls, HashSet<string> numbered)
        {
            bool Is(KeyValuePair<string, HashSet<string>> method) => numbered.Contains(method.Key.Split('#')[0]) || method.Value.Overlaps(numbered);
            var makers = calls.Where(method => method.Value.Contains(shot + "::get_Prefab") || method.Value.Contains("<" + shot + ">"))
                .Where(method => !method.Key.StartsWith(shot + "::", StringComparison.Ordinal)).ToList();
            if (makers.Count == 0) return new List<string> { $"FarBursts.Kinds: no method that makes a {shot} was found" };
            return makers.Where(maker => !Is(maker)).Where(maker =>
            {
                var callers = calls.Where(method => method.Value.Contains(maker.Key.Split('#')[0])).ToList();
                return callers.Count == 0 || !callers.All(Is);
            }).Select(maker => $"{shot} is in FarBursts.Kinds, but {maker.Key} makes it and has no line in AttackDice.Table: it has no number, and the host says nothing of it").ToList();
        }

#pragma warning disable CS0649, CS0414 // only read, by Mono.Cecil
        private static class Sample
        {
            internal sealed class Entity { public float X; }
            internal sealed class Homes { public Entity targetEntity = new Entity(); public float moveVector; private void Update() => moveVector = targetEntity.X; }
            internal sealed class Straight { public Entity targetEntity = new Entity(); public float moveVector; private void Update() => moveVector = -moveVector; }
        }
#pragma warning restore CS0649, CS0414

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var good = new List<string[]> { new[] { "Orb", "word", "the host says where it burst" } };
            if (Compare(new[] { "Orb" }, good).Count != 0) return "that a shot with its row is right";
            if (Compare(new[] { "Orb", "Bomb" }, good).Count != 1) return "a shot that bursts at its end without a row";
            var samples = Opened.Of(typeof(EndBursts).Assembly.Location).GetTypes().Where(type => type.DeclaringType?.Name == nameof(Sample)).ToList();
            if (!samples.Single(type => type.Name == nameof(Sample.Homes)).Methods.Any(Steers)) return "a shot that steers at whom it goes for";
            if (samples.Single(type => type.Name == nameof(Sample.Straight)).Methods.Any(Steers)) return "that a shot which only flies on steers at nobody";
            var made = new Dictionary<string, HashSet<string>> { { "Cast::Make", new HashSet<string> { "<Orb>" } }, { "Cast::Begin", new HashSet<string> { "Cast::Make" } } };
            if (Unnumbered("Orb", made, new HashSet<string>()).Count != 1) return "a shot of FarBursts that gets no number";
            if (Unnumbered("Orb", made, new HashSet<string> { "Cast::Make" }).Count != 0) return "that a shot made in a method of the table has a number";
            if (Unnumbered("Orb", made, new HashSet<string> { "Cast::Begin" }).Count != 0) return "that a shot made by what a method of the table calls has a number";
            return Compare(new string[0], good).Count == 1 ? null : "a row for a shot that makes nothing at its end";
        }
    }
}
