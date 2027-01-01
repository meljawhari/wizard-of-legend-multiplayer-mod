using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A line of AttackDice.Table for a thing (not for an attack) works only if something gives the thing its dice as it is made: AttackDice.Things, or a patch that
    // calls Created. Without that the line does nothing, and nothing said so: package ROUNDS5 had the line for the boulders of the Boulder Shield alone, and they
    // went on rolling for themselves (moments-versus 2026-12-29_03-12-04, 246.2 s).
    internal static class Givers
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Those that get them another way.
        private static readonly Dictionary<string, string> Otherwise = new Dictionary<string, string>
        {
            { "FlakField", "AttackDice.FlakCreated, as its shell makes it" },
            { "PhantomMage", "PhantomMages, with AttackDice.GiveFrom" },
            { "OrbRevolveFamiliar", "AttackDice.Standing: by its id" },
            { "ProjectileHazard", "AttackDice.Standing: by its place" },
        };

        internal static List<string> Faults(Assembly mod, IEnumerable<MethodBase> patched, string managed)
        {
            var dice = mod.GetType("WolMultiplayer.AttackDice", true);
            var table = (string[])(dice.GetField("Table", Any) ?? throw new MissingFieldException("AttackDice", "Table")).GetValue(null);
            var given = new HashSet<string>(patched.Where(method => Harmony.GetPatchInfo(method) is Patches all && all.Postfixes.Concat(all.Prefixes)
                .Any(patch => patch.PatchMethod.DeclaringType == dice && patch.PatchMethod.Name is "Created" or "StompCreated"))
                .Select(method => method.DeclaringType!.FullName + "." + method.Name));
            var faults = new List<string>();
            int things = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (string name in table.Select(line => line.Substring(0, line.IndexOf(':'))).Distinct())
            {
                var type = game.GetType(name);
                if (type == null)
                {
                    faults.Add($"{name} in AttackDice.Table is no class of the game");
                    continue;
                }
                if (!IsThing(type)) continue;
                things++;
                bool has = Gets(type, given);
                if (!has && !Otherwise.ContainsKey(name))
                    faults.Add($"{name} has a line in AttackDice.Table, but nothing gives it dice, so the line does nothing: add it to AttackDice.Things, or to tools/PatchCheck/Givers.cs with who gives them");
                if (has && Otherwise.ContainsKey(name)) faults.Add($"{name} gets its dice from AttackDice.Created: take it off the list in tools/PatchCheck/Givers.cs");
            }
            faults.AddRange(Otherwise.Keys.Where(name => !table.Any(line => line.StartsWith(name + ":", StringComparison.Ordinal)))
                .Select(name => $"{name} is not in AttackDice.Table: take it off the list in tools/PatchCheck/Givers.cs"));
            if (things == 0 || given.Count == 0) faults.Add("no thing in AttackDice.Table was found: tools/PatchCheck/Givers.cs looks for the wrong thing");
            Console.WriteLine($"{things} things in the table of the dice: {things - Otherwise.Count} get them as they are made, {Otherwise.Count} another way");
            return faults;
        }

        private static bool IsThing(TypeDefinition type)
        {
            for (var one = type; one != null; one = Above(one))
                if (one.BaseType?.FullName == "UnityEngine.MonoBehaviour") return true;
            return false;
        }

        private static TypeDefinition? Above(TypeDefinition type) => type.BaseType == null || type.BaseType.Scope != type.Scope && type.BaseType.Scope.Name != type.Module.Name
            ? null : type.Module.GetType(type.BaseType.FullName);

        // A class with an Awake of its own runs the one above it only if it calls it.
        private static bool Gets(TypeDefinition type, HashSet<string> given)
        {
            bool runs = true;
            for (var one = type; one != null; one = Above(one))
            {
                if (one.Methods.Any(method => method.Name != "Awake" && given.Contains(one.FullName + "." + method.Name))) return true;
                var awake = one.Methods.FirstOrDefault(method => method.Name == "Awake");
                if (!runs || awake == null) continue;
                if (given.Contains(one.FullName + ".Awake")) return true;
                runs = awake.Body.Instructions.Any(step => step.OpCode == OpCodes.Call && step.Operand is MethodReference called && called.Name == "Awake");
            }
            return false;
        }
    }
}
