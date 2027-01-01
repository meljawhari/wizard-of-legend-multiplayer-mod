using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // AttackBeats counts what an attack notes in its own fields, so that a guest's copy goes as far as the host's did. A flag that goes on and off again by the clock counts too,
    // and how often it has by a certain moment is a matter of frames. A super archer's line blinks as it aims: its copy counted as further on than the host's and never shot.
    // So each flag of an attack that one of its own methods both sets and clears, or turns round, and that is about a colour (the method uses one), must be left out by
    // AttackBeats.IsLook, or be here with the reason. The other 35 or so change with the strikes of a boss, in the same order on every screen: those are what is to be counted.
    internal static class Blinking
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
        };

        private static bool IsLook(string field) => field.StartsWith("flash", StringComparison.Ordinal); // as AttackBeats.IsLook

        internal static List<string> Faults(string dll, string managed)
        {
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var types = game.GetTypes().ToDictionary(t => t.FullName);
                bool IsAttack(TypeDefinition? type)
                {
                    for (; type != null; type = type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null)
                        if (type.FullName == "Enemy/SkillState") return true;
                    return false;
                }
                var faults = new List<string>();
                var look = mod.GetTypes().First(t => t.Name == "AttackBeats").Methods.FirstOrDefault(m => m.Name == "IsLook");
                if (look == null || !look.Body.Instructions.Any(i => i.Operand as string == "flash")) faults.Add("AttackBeats.IsLook does not leave out flash*: tools/PatchCheck/Blinking.cs goes by that");
                var found = new HashSet<string>();
                int looks = 0;
                foreach (var type in types.Values.Where(t => t.FullName != "Enemy/SkillState" && IsAttack(t)))
                    foreach (var method in type.Methods.Where(m => m.HasBody && !m.IsConstructor && m.Name != "OnEnter" && m.Name != "OnExit"
                                 && m.Body.Instructions.Any(i => i.Operand is FieldReference field && field.FieldType.FullName == "UnityEngine.Color")))
                        foreach (var set in method.Body.Instructions.Where(i => i.OpCode.Code == Code.Stfld && ((FieldReference)i.Operand).FieldType.FullName == "System.Boolean")
                                     .GroupBy(i => ((FieldReference)i.Operand).Name))
                        {
                            bool on = set.Any(i => i.Previous.OpCode.Code == Code.Ldc_I4_1), off = set.Any(i => i.Previous.OpCode.Code == Code.Ldc_I4_0), turns = set.Any(i => i.Previous.OpCode.Code == Code.Ceq);
                            if (!(on && off) && !turns) continue;
                            if (IsLook(set.Key)) looks++;
                            else found.Add(type.FullName + "::" + set.Key);
                        }
                faults.AddRange(found.Where(one => !Left.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal)
                    .Select(one => $"{one} blinks within an attack, and AttackBeats counts that: leave it out in AttackBeats.IsLook, or put it into tools/PatchCheck/Blinking.cs with the reason"));
                faults.AddRange(Left.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} does not blink: take it off the list in tools/PatchCheck/Blinking.cs"));
                if (looks == 0) faults.Add("no line that blinks was found: tools/PatchCheck/Blinking.cs looks for the wrong thing");
                Console.WriteLine($"{looks + found.Count} flags of a colour go on and off within an attack: {looks} only blink and do not count, {found.Count(Left.ContainsKey)} left with a reason");
                return faults;
            }
        }
    }
}
