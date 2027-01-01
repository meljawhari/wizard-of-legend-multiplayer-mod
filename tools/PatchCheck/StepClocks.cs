using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // AttackBeats counts a clock of an attack that has run out as the attack looks at it. Most do that in Update. Those that do in FixedUpdate have to be in AttackBeats.InFixedUpdate, or the beat
    // counts only in the next Update, and one that ends in between has made a part of which it says that there was none: a wind minion's spin that no guest saw (package SPINLOOKS).
    // So the clocks that the attacks look at in FixedUpdate, in the methods it calls too, are looked for in the game, and the list must be the same.
    internal static class StepClocks
    {
        private const string InBoth = " (and in Update)";
        private static readonly string[] Bases = { "Enemy/SkillState", "ZoneEnemy/ZoneAttackState", "Coffin/CoffinAttackState", "OrbMetalFamiliar/BurstAttackState",
            "EarthMinion/EarthMinionAttackState", "FireMinion/FireMinionAttackState", "WaterMinion/WaterMinionAttackState", "WindMinion/WindMinionAttackState",
            "LightningMinion/LightningMinionAttackState", "ChaosMinion/ChaosMinionAttackState" }; // AttackBeats.CountsForDeath

        private static bool IsClock(FieldReference field) => field.FieldType.FullName == "ChaosQuickStopwatch"
            || field.FieldType.FullName == "System.Int32" && (field.Name.EndsWith("StopwatchID", StringComparison.Ordinal) || field.Name.EndsWith("TimerID", StringComparison.Ordinal));

        private static bool LooksAt(Instruction load)
        {
            var next = load.Next;
            while (next != null && next.OpCode.FlowControl == FlowControl.Next) next = next.Next;
            return next?.Operand is MethodReference called && (called.Name == "get_IsRunning" || called.DeclaringType.FullName.StartsWith("Chaos", StringComparison.Ordinal)
                && called.Name.StartsWith("Check", StringComparison.Ordinal));
        }

        internal static List<string> Faults(string dll, string managed)
        {
            using (var mod = ModuleDefinition.ReadModule(dll))
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var types = game.GetTypes().ToDictionary(t => t.FullName);
                List<TypeDefinition> Chain(TypeDefinition? type)
                {
                    var chain = new List<TypeDefinition>();
                    for (; type != null; type = type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null) chain.Add(type);
                    return chain;
                }
                HashSet<string> Looks(List<TypeDefinition> chain, string start)
                {
                    var found = new HashSet<string>();
                    var seen = new HashSet<string>();
                    void Go(MethodDefinition? method)
                    {
                        if (method == null || !method.HasBody || !seen.Add(method.FullName)) return;
                        foreach (var i in method.Body.Instructions)
                            if ((i.OpCode.Code == Code.Ldfld || i.OpCode.Code == Code.Ldflda) && i.Operand is FieldReference field && IsClock(field)
                                && chain.Any(t => t.FullName == field.DeclaringType.FullName) && LooksAt(i)) found.Add(field.Name);
                            else if (i.Operand is MethodReference called && chain.Any(t => t.FullName == called.DeclaringType.FullName))
                                Go((i.OpCode.Code == Code.Callvirt ? chain : chain.SkipWhile(t => t.FullName != called.DeclaringType.FullName))
                                    .SelectMany(t => t.Methods).FirstOrDefault(m => m.Name == called.Name && m.Parameters.Count == called.Parameters.Count));
                    }
                    Go(chain.SelectMany(t => t.Methods).FirstOrDefault(m => m.Name == start && m.Parameters.Count == 0));
                    return found;
                }
                var needed = new HashSet<string>();
                foreach (var type in types.Values.Where(t => !t.IsAbstract))
                {
                    var chain = Chain(type);
                    if (!chain.Any(t => Bases.Contains(t.FullName))) continue;
                    var update = Looks(chain, "Update");
                    foreach (string clock in Looks(chain, "FixedUpdate")) needed.Add(type.FullName + ": " + clock + (update.Contains(clock) ? InBoth : ""));
                }
                var listed = new HashSet<string>(mod.GetTypes().First(t => t.Name == "AttackBeats").Methods.Where(m => m.IsConstructor && m.IsStatic && m.HasBody)
                    .SelectMany(m => m.Body.Instructions).Select(i => i.Operand as string).Where(text => text != null && text.Contains(": ")).Select(text => text!));
                var faults = needed.Except(listed).OrderBy(one => one, StringComparer.Ordinal)
                    .Select(one => $"\"{one}\" is a clock that an attack looks at in FixedUpdate, and AttackBeats.InFixedUpdate does not have it: a guest misses what came just before the end").ToList();
                faults.AddRange(listed.Except(needed).OrderBy(one => one, StringComparer.Ordinal).Select(one => $"\"{one}\" is in AttackBeats.InFixedUpdate, and the game has no such look at a clock"));
                if (needed.Count == 0) faults.Add("no attack looks at a clock in FixedUpdate: tools/PatchCheck/StepClocks.cs looks for the wrong thing");
                Console.WriteLine($"{needed.Count} clocks of attacks are looked at in FixedUpdate, {needed.Count(listed.Contains)} of them counted there");
                return faults;
            }
        }
    }
}
