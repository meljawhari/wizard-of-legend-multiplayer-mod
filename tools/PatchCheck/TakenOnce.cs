using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A value of the game that the mod takes once, as a class of its own is first used, must be one that the game never sets again. InReach took ChaosStopwatch.entries like that,
    // before the game had made that list: every guest that saw a Tele Strike hit threw from then on (reach-edge 2026-12-29_19-16-25). So what a static constructor of the mod reads
    // out of a static field of the game is a fault if anything but that field's own class constructor writes to it.
    internal static class TakenOnce
    {
        internal static List<string> Faults(string dll, string managed)
        {
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var faults = Faults(mod, game, out int seen);
            int starts = mod.GetTypes().Count(type => type.Methods.Any(method => method.IsConstructor && method.IsStatic && method.HasBody));
            Console.WriteLine($"{seen} values of the game taken once for all, in {starts} classes that do something as they are first used");
            if (starts < 100) faults.Add($"only {starts} classes of the mod do something as they are first used: tools/PatchCheck/TakenOnce.cs looks for the wrong thing");
            return faults;
        }

        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(TakenOnce).Assembly.Location);
            var faults = Faults(own, own, out _).Where(fault => fault.StartsWith("Sample", StringComparison.Ordinal)).ToList();
            return faults.Count(fault => fault.Contains(nameof(OfTheGame.Later))) != 2 ? "a list taken before the game makes it"
                : faults.Any(fault => fault.Contains(nameof(OfTheGame.Always))) ? "that a value which is never set again may be taken once" : null;
        }

        private static List<string> Faults(ModuleDefinition mod, ModuleDefinition game, out int seen)
        {
            var set = new HashSet<string>(game.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody)
                .SelectMany(method => method.Body.Instructions.Where(line => line.OpCode.Code == Code.Stsfld || line.OpCode.Code == Code.Ldsflda).Select(line => (FieldReference)line.Operand)
                    .Where(field => !(method.IsConstructor && method.IsStatic && method.DeclaringType.FullName == field.DeclaringType.FullName))).Select(field => field.FullName));
            var faults = new List<string>();
            seen = 0;
            foreach (var type in mod.GetTypes())
            {
                var begins = type.Methods.FirstOrDefault(method => method.IsConstructor && method.IsStatic && method.HasBody);
                if (begins == null) continue;
                TypeReference? of = null;
                string? name = null;
                foreach (var line in begins.Body.Instructions)
                {
                    if (line.OpCode.Code == Code.Ldtoken) of = line.Operand as TypeReference;
                    else if (line.OpCode.Code == Code.Ldstr) name = (string)line.Operand;
                    FieldDefinition? taken = null;
                    if (line.OpCode.Code == Code.Ldsfld) taken = OfGame(((FieldReference)line.Operand).DeclaringType, ((FieldReference)line.Operand).Name, game);
                    else if (line.Operand is MethodReference { Name: "GetValue", DeclaringType: { Name: "FieldInfo" } } && of != null && name != null) taken = OfGame(of, name, game);
                    if (taken == null || !taken.IsStatic || taken.HasConstant || ReferenceEquals(taken.DeclaringType, type)) continue;
                    seen++;
                    if (set.Contains(taken.FullName))
                        faults.Add($"{type.Name}: takes {taken.DeclaringType.Name}.{taken.Name} once for all, and the game sets it later: read it each time that it is needed");
                }
            }
            return faults;
        }

        private static FieldDefinition? OfGame(TypeReference of, string name, ModuleDefinition game)
        {
            for (var type = game.GetType(of.FullName); type != null; type = type.BaseType == null ? null : game.GetType(type.BaseType.FullName))
                if (type.Fields.FirstOrDefault(field => field.Name == name) is FieldDefinition found) return found;
            return null;
        }

        // For FindsFaults.
        internal static class OfTheGame
        {
            internal static List<int>? Later;
            internal static readonly int[] Always = { 1 };
            internal static void Awake() => Later = new List<int>();
        }

        internal static class SampleByName
        {
            internal static readonly object? Its = AccessTools.Field(typeof(OfTheGame), "Later").GetValue(null), Fine = AccessTools.Field(typeof(OfTheGame), "Always").GetValue(null);
        }

        internal static class SampleDirect
        {
            internal static readonly List<int>? Its = OfTheGame.Later;
            internal static readonly int[] Fine = OfTheGame.Always;
        }
    }
}
