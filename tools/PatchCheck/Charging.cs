using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // An arcana that gets stronger for as long as it is held counts its charges by the clock of each screen. A friend's Vacuum Flame got three of its five on one guest, so it struck
    // 8 times instead of 10 there (moments-random-versus 2026-12-29_17-00-15, 78.0 s). BallNeedles lets the player's own screen count: each arcana that adds a charge has to go
    // through it.
    internal static class Charging
    {
        private const string Adds = "AddProjectileCharge", Counter = "WolMultiplayer.BallNeedles";

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            var counted = new HashSet<string>(patched.Where(one => one.Name == Adds && HarmonyLib.Harmony.GetPatchInfo(one).Prefixes.Any(by => by.PatchMethod.DeclaringType?.FullName == Counter))
                .Select(one => one.DeclaringType!.Name));
            List<string> all;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            all = game.GetTypes().Where(type => type.Methods.Any(one => one.Name == Adds && one.HasBody && one.Body.Instructions.Count > 1)).Select(type => type.Name).ToList();
            var faults = all.Where(one => !counted.Contains(one)).Select(one => $"{one} charges by the clock of each screen: add it to BallNeedles.Charging").ToList();
            if (all.Count == 0) faults.Add("no arcana that charges was found: tools/PatchCheck/Charging.cs looks for the wrong thing");
            Console.WriteLine($"{all.Count} arcana charge while they are held: {all.Count(counted.Contains)} by the count of the player's own screen");
            return faults;
        }
    }
}
