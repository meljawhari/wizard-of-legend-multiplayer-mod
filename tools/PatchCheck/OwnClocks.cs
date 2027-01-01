using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // An enemy that has died on the host begins nothing more in its copy: AttackBeats holds the copy's attack back where the host's ended. It can only hold back what the attack
    // does itself. A thing with states of its own (an FSM) goes on by its own clock: a cyclops's laser fired 80 ms after the cyclops had no health left (O240).
    // So each attack that uses such a thing must be here, with what tells whether the host's had gone off.
    internal static class OwnClocks
    {
        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            ["Cyclops/CyclopsAttackState > Laser"] = "AttackBeats.LayoutOf notes that the beam is out, and ComesFirst asks for it",
        };

        // Things that are fine whichever attack uses them.
        private static readonly Dictionary<string, string> Things = new Dictionary<string, string>
        {
            ["LightningGirl"] = "the lightning boss's sister strikes only what an attack has queued for her, which is a beat of it, and the boss's death destroys her",
        };

        internal static List<string> Faults(string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var types = game.GetTypes().ToDictionary(t => t.FullName);
                bool Is(TypeDefinition? type, string name)
                {
                    for (; type != null; type = type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null)
                        if (type.FullName == name) return true;
                    return false;
                }
                // Enemies and wizards have an FSM too, but they are kept by the host's word themselves.
                bool HasItsOwn(TypeReference used) => types.TryGetValue(used.FullName, out var type) && !Is(type, "Entity") && type.Fields.Any(f => !f.IsStatic && f.FieldType.FullName == "FSM")
                    && type.NestedTypes.Any(n => n.BaseType != null && n.BaseType.Name.StartsWith("State`", StringComparison.Ordinal));
                var found = new HashSet<string>();
                foreach (var type in types.Values.Where(t => Is(t, "Enemy/SkillState")))
                    foreach (var call in type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>())
                        if (HasItsOwn(call.DeclaringType)) found.Add(type.FullName + " > " + call.DeclaringType.FullName);
                var faults = found.Where(one => !Known.ContainsKey(one) && !Things.ContainsKey(one.Substring(one.IndexOf(" > ", StringComparison.Ordinal) + 3))).OrderBy(one => one, StringComparer.Ordinal)
                    .Select(one => $"{one}: this thing has a clock of its own and can go off in a copy that is dead on the host. See tools/PatchCheck/OwnClocks.cs").ToList();
                faults.AddRange(Known.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} is not in the game: take it off the list in tools/PatchCheck/OwnClocks.cs"));
                faults.AddRange(Things.Keys.Where(thing => !found.Any(one => one.EndsWith(" > " + thing, StringComparison.Ordinal))).Select(thing => $"no attack uses {thing}: take it off the list in tools/PatchCheck/OwnClocks.cs"));
                Console.WriteLine($"{found.Count} attacks of enemies use a thing with states of its own.");
                return faults;
            }
        }
    }
}
