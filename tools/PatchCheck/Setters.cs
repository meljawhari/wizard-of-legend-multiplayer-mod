using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A setter of the game that can refuse, called by the mod. Player.OverdriveProgress takes no gain while the wizard carries DamageUpNoOverdrive. The host's meter had been
    // filled before that relic came, the guests' setter threw the host's number away, and for 21 s nobody but the host saw a signature that was ready, its owner included
    // (O544, soak-coop-3p 2026-12-30_16-33-58, 1427.3 s). What the host says goes in all the same: OwnActionPrediction.SetMeter.
    // Named: a setter with a way out on which it stores nothing, by something else than the number it keeps, and the method of the mod that calls it.
    // Not found: a method that is no setter, and a setter that stores something else than it was given.
    internal static class Setters
    {
        // setter and the method that calls it: why it does no harm
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "Player.OverdriveProgress OwnActionPrediction.SetMeter", "it writes past the setter where that refuses" },
        };

        // Stores nothing with one of the two values because there is nothing to store.
        private static readonly HashSet<string> Whole = new HashSet<string>
        {
            "ChaosQuickStopwatch.IsRunning", // false stops the clock that runs, by its number
            "StoreItem.CurrentOverheadPrompt", "NextLevelLoader.CurrentOverheadPrompt", // null puts away the prompt that is there, if one is
        };

        internal static List<string> Faults(string dll, string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var refusing = new Dictionary<string, string>();
            foreach (var type in game.GetTypes())
                foreach (var one in type.Properties)
                    if (one.SetMethod != null && RefusesBy(one.SetMethod) is string by) refusing[type.FullName + "." + one.Name] = by;
            if (!refusing.ContainsKey("Player.OverdriveProgress")) return new List<string> { "tools/PatchCheck/Setters.cs is blind: Player.OverdriveProgress refuses a gain by ignoreODValMod" };

            var faults = new List<string>();
            var met = new HashSet<string>();
            using (var mod = ModuleDefinition.ReadModule(dll))
                foreach (var type in mod.GetTypes().Where(t => !Outermost(t).FullName.StartsWith("WolMultiplayer.AutoTest.", StringComparison.Ordinal)))
                    foreach (var method in type.Methods.Where(m => m.HasBody))
                        foreach (var step in method.Body.Instructions)
                        {
                            if (!(step.Operand is MethodReference called) || !called.Name.StartsWith("set_", StringComparison.Ordinal)) continue;
                            string name = called.DeclaringType.GetElementType().FullName + "." + called.Name.Substring(4);
                            string use = name + " " + type.Name + "." + method.Name;
                            if (Whole.Contains(name) || !refusing.TryGetValue(name, out string by) || !met.Add(use) || Left.ContainsKey(use)) continue;
                            faults.Add($"{type.Name}.{method.Name} sets {name}, which the game's setter can refuse ({by}): write past it, or say in tools/PatchCheck/Setters.cs why that does no harm");
                        }
            faults.AddRange(Left.Keys.Where(one => !met.Contains(one)).Select(one => $"{one}: no such use in the mod: take it off the list in tools/PatchCheck/Setters.cs"));
            faults.AddRange(Whole.Where(one => !refusing.ContainsKey(one)).Select(one => $"{one} refuses nothing: take it off the list in tools/PatchCheck/Setters.cs"));
            Console.WriteLine($"{refusing.Count} setters of the game can refuse, {met.Count} uses in the mod");
            return faults;
        }

        private static TypeDefinition Outermost(TypeDefinition type) => type.DeclaringType == null ? type : Outermost(type.DeclaringType);

        // What the setter reads besides its own number, if it can end without having stored or called anything that changes something.
        private static string? RefusesBy(MethodDefinition setter)
        {
            if (!setter.HasBody) return null;
            var stored = new HashSet<string>(setter.Body.Instructions.Where(i => i.OpCode.Code == Code.Stfld || i.OpCode.Code == Code.Stsfld).Select(i => ((FieldReference)i.Operand).Name));
            if (stored.Count == 0) return null;
            var reads = new HashSet<string>();
            var seen = new HashSet<Instruction>();
            var open = new Stack<Instruction>();
            open.Push(setter.Body.Instructions[0]);
            bool leaves = false;
            while (open.Count > 0)
            {
                var step = open.Pop();
                if (step == null || !seen.Add(step)) continue;
                var code = step.OpCode.Code;
                if (code == Code.Stfld || code == Code.Stsfld) continue;
                if (code == Code.Ret) { leaves = true; continue; }
                if ((code == Code.Ldfld || code == Code.Ldsfld) && !stored.Contains(((FieldReference)step.Operand).Name)) reads.Add(((FieldReference)step.Operand).Name);
                if (step.Operand is Instruction target) open.Push(target);
                if (step.OpCode.FlowControl != FlowControl.Branch && step.OpCode.FlowControl != FlowControl.Throw) open.Push(step.Next);
            }
            return leaves && reads.Count > 0 ? string.Join(", ", reads.OrderBy(r => r, StringComparer.Ordinal).ToArray()) : null;
        }
    }
}
