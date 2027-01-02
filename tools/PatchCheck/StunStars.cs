using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The stars over whoever is stunned. Entity.HurtState shows them for ordinary enemies and wizards, and the host says how long (EnemyStateSync.PrepareStun, StunShows). Every other stun of the game
    // that shows stars by itself times them by a clock of its own, which a guest's copy cannot know: it is in BossStars, in each of the three methods, or a guest's stars go out in the middle
    // of the stun (last-boss-3 2027-01-01_13-19-48). Bosses had been left out of the host's word for months with "they have a clock of their own".
    internal static class StunStars
    {
        private const string Everybodys = "Entity/HurtState";
        private static readonly string[] Lists = { "Has", "ClockOf", "SetClock" };

        internal static List<string> Faults(string dll, string managed)
        {
            var stuns = new List<TypeDefinition>();
            foreach (var type in Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetTypes())
                if (type.Name != "StunEffect" && type.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(step =>
                        step.Operand is MethodReference called && called.Name == "Play" && called.DeclaringType.Name == "StunEffect")))
                    stuns.Add(type);
            var faults = new List<string>();
            if (stuns.All(type => type.FullName != Everybodys)) faults.Add("tools/PatchCheck/StunStars.cs is blind: Entity.HurtState shows stars");
            stuns.RemoveAll(type => type.FullName == Everybodys);

            var mod = Opened.Of(dll).GetType("WolMultiplayer.BossStars") ?? throw new TypeLoadException("WolMultiplayer.BossStars");
            foreach (string name in Lists)
            {
                var method = mod.Methods.Single(one => one.Name == name);
                var known = new HashSet<string>(method.Body.Instructions.Where(step => step.OpCode == OpCodes.Isinst || step.OpCode == OpCodes.Castclass).Select(step => ((TypeReference)step.Operand).FullName));
                faults.AddRange(stuns.Where(type => !known.Contains(type.FullName)).Select(type =>
                    $"{type.FullName} shows stars by a clock of its own, and BossStars.{name} does not know it: a guest's stars would go out at another time than the host's"));
                faults.AddRange(known.Where(one => stuns.All(type => type.FullName != one)).Select(one => $"{one} shows no stars by itself: take it out of BossStars.{name}"));
            }
            Console.WriteLine($"{stuns.Count} stuns of the game with stars by a clock of their own");
            return faults;
        }
    }
}
