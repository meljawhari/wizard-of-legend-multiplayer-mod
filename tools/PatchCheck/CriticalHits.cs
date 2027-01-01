using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The game rolls whether a blow is critical before it asks the one who is hit, and tells its relics at once. A guest rolls too, for blows that it only shows: a wizard with
    // HealOnCrit had 242 health there and 241 on the host (moments-random 2026-12-29_16-41-53, 144.6 s). So each method that listens to critical hits is held back on a guest,
    // or stands here with the reason why it may do its work there.
    internal static class CriticalHits
    {
        private const string Handler = "Attack/CritEventHandler";

        // Empty since SuperCritChance is held back too. Its reason was that only the host's blows count, and nobody saw that it also slows the time down (CritStops). So a reason has to name
        // everything that the method does.
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>();

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            var held = new HashSet<string>(patched.Where(one => HarmonyLib.Harmony.GetPatchInfo(one).Prefixes.Any(by => by.PatchMethod.ReturnType == typeof(bool)
                    && by.PatchMethod.DeclaringType?.Namespace?.StartsWith("WolMultiplayer", StringComparison.Ordinal) == true)).Select(one => one.DeclaringType!.Name + "." + one.Name));
            var listens = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var method in game.GetTypes().SelectMany(type => type.Methods).Where(one => one.HasBody))
            {
                var body = method.Body.Instructions;
                for (int i = 0; i + 1 < body.Count; i++)
                    if (body[i].OpCode == OpCodes.Ldftn && body[i + 1].Operand is MethodReference made && made.DeclaringType.FullName == Handler && body[i].Operand is MethodReference ear)
                        listens.Add(ear.DeclaringType.Name + "." + ear.Name);
            }
            var faults = listens.Where(one => !held.Contains(one) && !Left.ContainsKey(one.Split('.')[0]))
                .Select(one => $"{one} listens to critical hits, which a guest rolls by itself for blows that it only shows: hold it back there (RelicChance.CritPrefix), or give the reason in tools/PatchCheck/CriticalHits.cs").ToList();
            faults.AddRange(Left.Keys.Where(one => !listens.Any(ear => ear.StartsWith(one + ".", StringComparison.Ordinal))).Select(one => $"{one} no longer listens to critical hits: take it out of tools/PatchCheck/CriticalHits.cs"));
            if (listens.Count == 0) faults.Add("nobody that listens to critical hits was found: tools/PatchCheck/CriticalHits.cs looks for the wrong thing");
            Console.WriteLine($"{listens.Count} methods listen to critical hits: {listens.Count(held.Contains)} held back on a guest, {Left.Count} left with a reason");
            return faults;
        }
    }
}
