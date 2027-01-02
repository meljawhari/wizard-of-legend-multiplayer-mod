using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.SameProgram
{
    /// <summary>A method that names something static of a class sets off that class's static part, on the old Mono as the method is put together. Does that part load something, and is it too early?</summary>
    internal static class Starts
    {
        /// <summary>The way from a class's static part to what loads something of the game, or null (the rule of tools/PatchCheck/StartsTheGame.cs).</summary>
        internal static string Loads(TypeDefinition type) => Loads(type?.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic), new HashSet<MethodDefinition>(), 6);

        private static string Loads(MethodDefinition method, HashSet<MethodDefinition> seen, int deeper)
        {
            if (method == null || !method.HasBody || !seen.Add(method)) return null;
            foreach (var called in method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>())
            {
                string owner = called.DeclaringType.Name;
                if (owner == "ChaosBundle" && called.Name.StartsWith("Get", StringComparison.Ordinal) || owner == "Resources" && called.Name.StartsWith("Load", StringComparison.Ordinal))
                    return method.DeclaringType.Name + "." + method.Name;
                if (deeper > 0 && called.DeclaringType.Scope == method.DeclaringType.Scope && Loads(called.Resolve(), seen, deeper - 1) is { } way) return way;
            }
            return null;
        }

        /// <summary>What runs as the mod starts: Awake of the plugin, Init of a feature, every static part, and all that these call in the mod.</summary>
        internal static HashSet<MethodDefinition> Early(ModuleDefinition mod)
        {
            var reached = new HashSet<MethodDefinition>();
            var open = new Stack<MethodDefinition>(Reader.TypesOf(mod).SelectMany(t => t.Methods).Where(m => m.HasBody && m.IsStatic && (m.IsConstructor || m.Name == "Init")
                || m.HasBody && m.Name == "Awake" && m.DeclaringType.Name == "Plugin"));
            while (open.Count > 0)
            {
                var method = open.Pop();
                if (!reached.Add(method)) continue;
                foreach (var line in method.Body.Instructions)
                    if (line.OpCode.FlowControl == FlowControl.Call && line.Operand is MethodReference called && called.DeclaringType.Scope == method.DeclaringType.Scope && called.Resolve() is { HasBody: true } next)
                        open.Push(next);
            }
            return reached;
        }
    }
}
