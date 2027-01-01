using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A static list that is a scratch pad for one call, and is cleared only as the next call begins, keeps what the last one put there: enemies, shots and
    // wizards of a floor that is long gone. EarthWaves kept three waves, and through them a wizard, over floors (old-wizards-forgotten, playthrough-loop
    // 2026-12-28_17-12-09). So a list that holds things of the game is emptied after its use, or at least as another floor loads.
    internal static class Scratch
    {
        private const string OfTheWindow = "lines of the mod's own window: cleared as it closes or is built anew";
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "ArcherVolley._ready", "cleared after each step of an archer's attack, by the method that comes after it (After)" },
            { "CardShuffleSync._orders", "cleared as the wizards leave the floor (LeaveFloor, and NewFloor on guests)" },
            { "LobbyScreen._lines", OfTheWindow },
            { "LobbyScreen._players", OfTheWindow },
            { "SettingsMenu._lines", OfTheWindow },
            { "SettingsMenu._rows", OfTheWindow },
        };

        // Players' builds do not have these.
        private static readonly Dictionary<string, string> InTestBuilds = new Dictionary<string, string>
        {
            { "DecorationPrefabs.Placed", "a list of the floor, for the tests: begun anew with each floor" },
        };

        private static readonly string[] Game = { "Assembly-CSharp", "UnityEngine" };

        // At least so many lists of the mod hold things of the game: fewer, and this does not see them any more.
        private const int Fewest = 60;

        internal static List<string> Faults(string dll)
        {
            var mod = Opened.Of(dll);
            {
                var late = Late(mod, Game, type => !Growing.ForTests(type), out int seen);
                var known = Left.Keys.Concat(Builds.IsForTests(mod) ? InTestBuilds.Keys : Enumerable.Empty<string>()).ToList();
                var faults = late.Where(one => !known.Contains(one)).Select(one =>
                    $"{one} holds things of the game and is cleared only as its next use begins: clear it as soon as it was used, or say in tools/PatchCheck/Scratch.cs why it may keep them").ToList();
                faults.AddRange(known.Where(one => !late.Contains(one)).Select(one => $"{one} is cleared after its use now: take it off the list in tools/PatchCheck/Scratch.cs"));
                if (seen < Fewest) faults.Add($"only {seen} lists of the mod that hold things of the game found: Scratch.cs does not see them any more");
                return faults;
            }
        }

        private static class Example
        {
            private static readonly List<TypeReference> _late = new List<TypeReference>(), _after = new List<TypeReference>(), _byFloor = new List<TypeReference>();
            private static readonly List<Holder> _inside = new List<Holder>();
            private static readonly List<int> _numbers = new List<int>();

            private sealed class Holder { internal TypeReference? It = null; }

            private static void Begin() { _late.Clear(); _inside.Clear(); _numbers.Clear(); _byFloor.Clear(); }
            private static void Fill(TypeReference it) { _late.Add(it); _inside.Add(new Holder { It = it }); _numbers.Add(1); _byFloor.Add(it); _after.Add(it); }
            private static int End() { int all = _late.Count + _inside.Count + _numbers.Count + _byFloor.Count + _after.Count; _after.Clear(); return all; }
            private static void OnSceneLoaded() => Forget();
            private static void Forget() => _byFloor.Clear();
        }

        /// <summary>null: of the sample above it names what is cleared too late, and only that.</summary>
        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(Scratch).Assembly.Location);
            {
                string late = string.Join(" ", Late(own, new[] { "Mono.Cecil" }, type => type.FullName.Contains("Scratch/Example"), out _).ToArray());
                return late == "Example._inside Example._late" ? null : $"scratch pads: of its sample it names \"{late}\"";
            }
        }

        private static readonly string[] Empties = { "Clear", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "RemoveWhere", "RemoveFirst", "RemoveLast", "Dequeue", "Pop" };

        private static List<string> Late(ModuleDefinition mod, string[] game, Func<TypeDefinition, bool> ours, out int seen)
        {
            var bodies = mod.GetTypes().Where(ours).SelectMany(type => type.Methods).Where(method => method.HasBody).ToList();
            var byName = bodies.ToLookup(method => method.FullName);
            var byFloor = new HashSet<MethodDefinition>();
            var queue = new Queue<MethodDefinition>(bodies.Where(method => method.Name == "OnSceneLoaded" || method.Name == "ForgetGone"));
            while (queue.Count > 0)
            {
                var one = queue.Dequeue();
                if (!byFloor.Add(one)) continue;
                foreach (var line in one.Body.Instructions)
                    if (line.Operand is MethodReference called)
                        foreach (var body in byName[called.GetElementMethod().FullName]) queue.Enqueue(body);
            }

            var filled = new HashSet<string>();
            var cleared = new HashSet<string>(); // at the beginning of a use, or by a method that does nothing else with it
            var inTime = new HashSet<string>();
            foreach (var method in bodies.Where(method => method.Name != ".cctor"))
            {
                var touched = new HashSet<string>();
                foreach (var line in method.Body.Instructions)
                {
                    if (!(line.Operand is FieldReference field) || field.DeclaringType.Scope != mod || !(field.Resolve() is FieldDefinition its) || !its.IsStatic || !Holds(its.FieldType, game, 0)) continue;
                    string name = its.DeclaringType.Name + "." + its.Name;
                    string used = line.OpCode == OpCodes.Stsfld ? "Clear" : line.Next?.Operand is MethodReference next && next.HasThis ? next.Name : "";
                    filled.Add(name);
                    // Taken out one by one, or after something else was done with it in the same method.
                    if (Empties.Contains(used) && (used != "Clear" || touched.Contains(name) || byFloor.Contains(method))) inTime.Add(name);
                    else if (used == "Clear") cleared.Add(name);
                    // One that is taken out names what it takes out before the call. The mod's Forgetting takes out what is gone.
                    else if (line.OpCode == OpCodes.Ldsfld && TakesOut(line, its)) inTime.Add(name);
                    touched.Add(name);
                }
            }
            seen = filled.Count;
            return cleared.Where(name => !inTime.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        private static bool TakesOut(Instruction from, FieldDefinition field)
        {
            int left = 12;
            for (var line = from.Next; line != null && left-- > 0; line = line.Next)
            {
                if (line.OpCode == OpCodes.Ldsfld && line.Operand is FieldReference same && same.FullName == field.FullName) return false;
                if (line.Operand is MethodReference called && (called.DeclaringType.FullName == field.FieldType.FullName || called.DeclaringType.Name == "Forgetting"))
                    return called.DeclaringType.Name == "Forgetting" || called.Name != "Clear" && Empties.Contains(called.Name);
            }
            return false;
        }

        // A list, set, queue or dictionary of things of the game or the engine, or of the mod's own that have such a field.
        private static bool Holds(TypeReference type, string[] game, int depth) => type is GenericInstanceType list && list.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
            && list.GenericArguments.Any(one => IsOfTheGame(one, game, depth));

        private static bool IsOfTheGame(TypeReference type, string[] game, int depth)
        {
            if (type is ArrayType array) return IsOfTheGame(array.ElementType, game, depth);
            if (Holds(type, game, depth)) return true;
            string scope = type.Scope?.Name ?? "";
            if (game.Any(one => scope.StartsWith(one, StringComparison.Ordinal))) return !type.IsValueType;
            return depth < 2 && type is TypeDefinition own && !own.IsEnum && own.Fields.Any(field => !field.IsStatic && IsOfTheGame(field.FieldType, game, depth + 1));
        }
    }
}
