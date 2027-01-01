using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Only a floor that the game generates has a Level.levelContainer: in the hub, a boss room and an arena it is null. As the parent of something new
    // that is well, and nothing may be asked of it unseen: moved-aside looked for its pillars below it in a boss room, and ended there each time
    // (2026-12-29_05-23-45). So whoever calls it does that through a variable that he has compared with null.
    internal static class Ungenerated
    {
        internal static List<string> Faults(string dll, string managed)
        {
            var faults = new List<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            if (Callers(game).Count == 0) faults.Add("no method of the game calls something of Level.levelContainer: tools/PatchCheck/Ungenerated.cs does not see it any more");
            var mod = Opened.Of(dll);
            foreach (string name in Callers(mod))
                faults.Add($"{name} calls something of Level.levelContainer, which is null where the floor is not generated (hub, boss room, arena): search the scene, or put it into a variable and compare that with null");
            return faults;
        }

        private static List<string> Callers(ModuleDefinition module) => module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody && Calls(method.Body.Instructions))
            .Select(method => method.DeclaringType.Name + "." + method.Name).ToList();

        private static bool Calls(Mono.Collections.Generic.Collection<Instruction> code)
        {
            for (int at = 0; at < code.Count; at++)
            {
                if (code[at].OpCode != OpCodes.Ldsfld || !(code[at].Operand is FieldReference field) || field.Name != "levelContainer" || field.DeclaringType.Name != "Level") continue;
                // The steps up to the call only bring its arguments, one each.
                for (int given = 0; at + 1 + given < code.Count; given++)
                {
                    var step = code[at + 1 + given];
                    if (step.OpCode == OpCodes.Call || step.OpCode == OpCodes.Callvirt)
                    {
                        var called = (MethodReference)step.Operand;
                        if (called.HasThis && called.Parameters.Count == given) return true;
                        break;
                    }
                    if (!step.OpCode.Name.StartsWith("ld")) break;
                }
            }
            return false;
        }
    }
}
