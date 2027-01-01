using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Where a body stands as any state begins is the host's by one rule, whatever the state is called: from a standstill the stream is exact, and on a fast way the host says the place
    // (EnemyStateSync.BeginsOnTheWay). What that rule cannot tell from a fast way is a state that puts its owner elsewhere at once: EnemyStateSync.Teleports has to name it. The last
    // boss's intro was missing there, and he slid up to 9.9 units as he lay (O283). So every state of an enemy or a boss that writes the place of its owner is there, or here with the reason.
    internal static class PutElsewhere
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "BasicMinion/FollowParentState", "a minion that goes home at once: the host's word for it, or the way between two messages (WizardHelpers.Jumped)" },
            { "Contestant/ContestantFallState", "nothing of the game makes a Contestant (coverage/not-synced.tsv)" },
            { "FinalBoss/FinalBossHurtState", "the leap to the middle belongs to the shield after it, and is told from the two states (BossForms.Evaded): he calls that shield where he stands as well" },
            { "FinalBoss/FinalBossIntroState", "from where he fell to the middle: package LASTPLACE puts it into EnemyStateSync.Teleports" },
            { "IceBoss/IceBossIceSwordState", "a way from place to place in 0.1 s and more, no leap" },
            { "LightningBoss/LightningBossDashState", "a way from place to place, no leap; where it ends is DashToPlace's" },
            { "LightningBoss/LightningBossIntroState", "puts him where he stands already: 0.25 units at most in the runs of 2026-12-29" },
            { "Pinata/PinataHurtState", "the taunt after it is in EnemyStateSync.Teleports" },
            { "TrainingDummy/IdleState", "home again: TrainingDummies.IsPutHome" },
            { "TrainingDummy/TrainingDummyFallState", "home again: TrainingDummies.IsPutHome" },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var ours = Opened.Of(mod.Location);
            var teleports = ours.GetType("WolMultiplayer.Network.EnemyStateSync")?.Methods.FirstOrDefault(m => m.Name == "Teleports") ?? throw new MissingMethodException("EnemyStateSync", "Teleports");
            var leaps = teleports.Body.Instructions.Where(line => line.OpCode.Code == Code.Isinst).Select(line => ((TypeReference)line.Operand).FullName).ToList();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var types = game.GetTypes().ToDictionary(t => t.FullName);
            TypeDefinition? Base(TypeDefinition type) => type.BaseType != null && types.TryGetValue(type.BaseType.GetElementType().FullName, out var up) ? up : null;
            bool Is(TypeDefinition? type, string name)
            {
                for (; type != null; type = Base(type)) if (type.FullName == name) return true;
                return false;
            }
            // "parent.transform", or "transform" of the owner itself: what the place is written to.
            bool OfOwner(MethodDefinition method, List<Instruction> to, TypeDefinition owner)
            {
                var code = to.Where(line => line.OpCode.Code != Code.Nop).ToList();
                if (!(code.LastOrDefault()?.Operand is MethodReference { Name: "get_transform" })) return false;
                if (Is(method.DeclaringType, "Entity")) return code.Count == 2 && code[0].OpCode.Code == Code.Ldarg_0;
                return code.Count == 3 && code[0].OpCode.Code == Code.Ldarg_0 && code[1].Operand is FieldReference field
                    && types.TryGetValue(field.FieldType.FullName, out var of) && Is(of, "Entity") && Is(owner, of.FullName) && field.Name == "parent";
            }
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            int unread = 0;
            foreach (var type in types.Values)
            {
                if (type.DeclaringType == null || !Is(type.DeclaringType, "Entity") || Is(type.DeclaringType, "Player") || !Is(type, "State`1")) continue;
                foreach (var method in type.Methods.Where(m => m.HasBody && !m.IsConstructor))
                    foreach (var line in method.Body.Instructions)
                    {
                        if (!(line.Operand is MethodReference called)) continue;
                        if (called.Name == "set_position" && called.DeclaringType.Name == "Transform")
                        {
                            var code = method.Body.Instructions;
                            var said = Lookups.Arguments(code, code.IndexOf(line), 2);
                            if (said == null) unread++;
                            else if (OfOwner(method, said[0], type.DeclaringType)) found[type.FullName] = method.Name;
                        }
                        // The owner's own method that does it.
                        else if (types.TryGetValue(called.DeclaringType.GetElementType().FullName, out var by) && Is(by, "Entity") && !Is(by, "Player")
                            && by.Methods.FirstOrDefault(m => m.Name == called.Name && m.Parameters.Count == called.Parameters.Count && m.HasBody) is MethodDefinition its)
                        {
                            var code = its.Body.Instructions;
                            foreach (var set in code.Where(i => i.Operand is MethodReference { Name: "set_position" } m && m.DeclaringType.Name == "Transform"))
                                if (Lookups.Arguments(code, code.IndexOf(set), 2) is { } said && OfOwner(its, said[0], type.DeclaringType)) found[type.FullName] = method.Name + " (" + its.Name + ")";
                        }
                    }
            }
            bool Named(string name) => leaps.Any(leap => Is(types[name], leap));
            var faults = found.Where(one => !Named(one.Key) && !Left.ContainsKey(one.Key)).Select(one =>
                $"{one.Key}.{one.Value} puts its owner elsewhere. If that is at once and further than a step: EnemyStateSync.Teleports, else tools/PatchCheck/PutElsewhere.cs with the reason").ToList();
            faults.AddRange(Left.Keys.Where(one => !found.ContainsKey(one)).Select(one => $"{one} does not write the place of its owner: take it off the list in tools/PatchCheck/PutElsewhere.cs"));
            if (!found.ContainsKey("FireBoss/FireBossDragonLineState")) faults.Add("the fire boss's line of fire, which begins with a leap, was not found: tools/PatchCheck/PutElsewhere.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} states of enemies and bosses write the place of their owner: {found.Keys.Count(Named)} are leaps for the stream, {Left.Count} are left with a reason; {unread} places are written to what could not be read");
            return faults;
        }
    }
}
