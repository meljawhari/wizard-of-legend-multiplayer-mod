using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The game has fields that its own code never reads or writes. The mod may find one by its name, and it then says the same for ever:
    // HomingMissile.targetHit was asked whether a missile has struck, and was false for every one (ShotTargetSync, moments-random 2026-12-29_01-12-12, 117.4 s).
    internal static class Untouched
    {
        internal static List<string> Faults(Assembly mod, string dll, string managed)
        {
            var touched = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var method in game.GetTypes().SelectMany(type => type.Methods).Where(m => m.HasBody))
                foreach (var step in method.Body.Instructions)
                    if (step.Operand is FieldReference field) touched.Add(Name(field.DeclaringType.GetElementType().FullName.Replace('/', '+'), field.Name));

            var faults = new List<string>();
            if (touched.Contains(Name("HomingMissile", "targetHit")) || !touched.Contains(Name("HomingMissile", "isHoming")))
                faults.Add("the fields that the game never touches were not found: tools/PatchCheck/Untouched.cs looks for the wrong thing");
            var asked = Lookups.Read(mod, File.ReadAllBytes(dll), type => true).Fields.Where(one => one.Value.DeclaringType?.Assembly.GetName().Name == "Assembly-CSharp").ToList();
            foreach (var one in asked)
                if (!touched.Contains(Name(Plain(one.Value.DeclaringType!).FullName!, one.Value.Name))) faults.Add(one.Key + "the game never reads or writes that field, so it says nothing");
            var direct = Direct(Opened.Of(dll), touched, out int named);
            faults.AddRange(direct);
            Console.WriteLine($"{asked.Count} lookups of a field of the game and {named} that the mod reads or writes directly: each must be one that the game itself uses");
            return faults;
        }

        // Since the mod reaches private fields directly (O1333) such a one is no lookup any more: the compiler finds it, and it says as little.
        private static List<string> Direct(ModuleDefinition mod, HashSet<string> touched, out int named)
        {
            var by = new Dictionary<string, string>();
            foreach (var method in mod.GetTypes().SelectMany(type => type.Methods).Where(m => m.HasBody))
                foreach (var step in method.Body.Instructions)
                    if (step.Operand is FieldReference field && IsOfTheGame(field.DeclaringType.GetElementType()))
                    {
                        string name = Name(field.DeclaringType.GetElementType().FullName.Replace('/', '+'), field.Name);
                        if (!by.ContainsKey(name)) by[name] = Lookups.NameOf(method);
                    }
            named = by.Count;
            return by.Where(one => !touched.Contains(one.Key)).Select(one => $"{one.Value} {one.Key}: the game never reads or writes that field, so it says nothing").ToList();
        }

        // What is Steam's own lies in the game's files too, and Steam fills it in: no code of the game does.
        private static bool IsOfTheGame(TypeReference type) => type.Scope.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal) && !type.FullName.StartsWith("Steamworks.", StringComparison.Ordinal)
            || type.Name == nameof(NeverUsed);

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var faults = Direct(Opened.Of(typeof(Untouched).Assembly.Location), new HashSet<string> { Name(typeof(NeverUsed).FullName!, nameof(NeverUsed.Used)) }, out _);
            return faults.Count == 1 && faults[0].Contains(nameof(NeverUsed.Alone)) ? null : "a field read directly that the game never uses";
        }

        private sealed class NeverUsed // for FindsFaults, never made
        {
            internal int Used = 0, Alone = 0;
            internal static int Reads(NeverUsed it) => it.Used + it.Alone;
        }

        private static Type Plain(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        private static string Name(string type, string field) => type + "." + field;
    }
}
