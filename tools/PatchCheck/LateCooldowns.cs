using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Some arcana begin their cooldown long after their cast. If the host's word of it comes before that, the game begins the whole cooldown over it (stood-clocks 2026-12-29_14-47-59, a
    // Void Shift). So each arcana that begins it in a coroutine, or as something of its own goes, is in LateCooldowns. What a cast calls as it goes on begins it in the cast.
    internal static class LateCooldowns
    {
        private const string Begins = "StartCooldownTimer";

        private static readonly HashSet<string> InTheCast = new HashSet<string>
        {
            "OnEnter", "BaseOnEnter", "ExecuteSkill", "ConcludeSkill", "Update", "FixedUpdate", "OnExit", "UpdateCDCounter", Begins,
            "SetEmpowered", "SetChargeCount", // as it is put on or upgraded: arcana with charges
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var rows = (IEnumerable)(mod.GetType("WolMultiplayer.LateCooldowns", true)!.GetField("StillOut", All) ?? throw new MissingFieldException("LateCooldowns", "StillOut")).GetValue(null)!;
            var known = new HashSet<string>(rows.Cast<object>().Select(row => ((Type)row.GetType().GetProperty("Key")!.GetValue(row, null)!).Name));
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var arcana in game.GetType("Player").NestedTypes)
                if (arcana.Methods.Any(method => !InTheCast.Contains(method.Name) && Calls(method)) || arcana.NestedTypes.Any(part => part.Methods.Any(Calls)))
                    found.Add(arcana.Name);
            var faults = found.Where(one => !known.Contains(one)).Select(one => $"{one} begins its cooldown after its cast: add it to WolMultiplayer/LateCooldowns.cs").ToList();
            faults.AddRange(known.Where(one => !found.Contains(one)).Select(one => $"{one} begins its cooldown in its cast: take it out of WolMultiplayer/LateCooldowns.cs"));
            if (found.Count == 0) faults.Add("no arcana with a late cooldown was found: tools/PatchCheck/LateCooldowns.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} arcana begin their cooldown after their cast");
            return faults;
        }

        private static bool Calls(MethodDefinition method) => method.HasBody && method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == Begins);
    }
}
