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
            Console.WriteLine($"{asked.Count} lookups of a field of the game: each must be one that the game itself uses");
            return faults;
        }

        private static Type Plain(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        private static string Name(string type, string field) => type + "." + field;
    }
}
