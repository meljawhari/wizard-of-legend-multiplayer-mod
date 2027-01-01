using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A state of the game that keeps a shot it has made for a later frame, and then uses it without asking whether it is still there. In the original game it always is: a shot that
    // is held or hangs on somebody touches nobody. In a session the host's word can end it first, for the host's was let go some frames sooner. The shards of a Frost Wing Dash
    // did so: the end of the dash threw an exception, the game's FSM never came to the next state, and a friend's wizard stood in its dash for the rest of the run
    // (playthrough-earth 2026-12-29_05-41-22, client3, from 386.9 s on).
    // Every such place has its answer here; a new one (a new version of the game) is a fault until it has.
    internal static class Hanging
    {
        private const string Off = "its attack is off until it is let go: PropSync.IsHeld waits for that";
        private const string Made = "made just before";

        private static readonly Dictionary<string, string> Answers = new Dictionary<string, string>
        {
            { "Player/FrostWingDash.fwList in FrostWingDash.ReleaseWings", "PropSync.IsHeld waits while it hangs on its wizard, and FrostWings leaves out one that is gone" },
            { "EarthKnight/EarthKnightPoisonBolasState.currentPB in EarthKnightPoisonBolasState.WindupUpdate", Off },
            { "EarthMage/EarthMageShootRockState.currentSR in EarthMageShootRockState.WindupUpdate", Off },
            { "EarthMage/EarthMageShootRockState.currentSR in EarthMageShootRockState.ExecuteSkill", Off },
            { "FireBoss/FireBossFireBarrageState.fbList in FireBossFireBarrageState.WindupUpdate", Off },
            { "FireBoss/FireBossFireBarrageState.fbList in FireBossFireBarrageState.ExecuteSkill", Off },
            { "PhantomArcher.currentProj in PhantomArcher.Update", Off },
            { "Player/UseChaosWeapons.cwArray in UseChaosWeapons.ReleaseChaosWeapon", Off },
            { "Player/ThrowIceLance.lanceArray in ThrowIceLance.ExecuteSkill", "their attack is on: PropSync.IsHeld asks whether the lance is thrown" },
            { "FlameArcher/FlameArcherFireArrowState.fireArrowArray in FlameArcherFireArrowState.CreateProjectile", Made },
            { "IceBoss/IceBossAquaBeamState.waterBounceProjs in IceBossAquaBeamState.PlayWaterFormEffect", Made },
            { "Player/ThrowIceLance.lanceArray in ThrowIceLance.CreateHoldProjectile", Made },
            { "Player/UseShockLine.currentSL in UseShockLine.ExecuteSkill", Made },
            { "FrostLancer/FrostLancerIceLanceState.currentIL in FrostLancerIceLanceState.ExecuteSkill", "only writes its speed and way into it, which does no harm to one that is gone" },
            { "MortalCoil.mortalCoilProj in MortalCoil.ReadjustTrailLength", "its end tells the coil itself (ProjectileReturned), which then does not come here any more" },
        };

        private static TypeDefinition _shot;

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed)
        {
            var faults = new List<string>();
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                _shot = game.GetType("Projectile");
                foreach (var type in game.GetTypes())
                    foreach (var field in type.Fields.Where(f => !f.IsStatic && !f.Name.Contains("$") && IsShot(f.FieldType)))
                        foreach (var user in new[] { type }.Concat(type.NestedTypes))
                            foreach (var method in user.Methods.Where(m => m.HasBody && !m.IsConstructor && UsesUnasked(m, field)))
                                found.Add($"{type.FullName}.{field.Name} in {user.Name}.{method.Name}");
            }
            faults.AddRange(found.Where(one => !Answers.ContainsKey(one)).Select(one =>
                $"{one}: a shot kept from an earlier frame is used without asking whether it is there. The host's word may have ended it: say in tools/PatchCheck/Hanging.cs why not, or what is done about it"));
            faults.AddRange(Answers.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} is not found in the game any more: take it off the list in tools/PatchCheck/Hanging.cs"));
            var release = patched.FirstOrDefault(method => method.DeclaringType!.Name == "FrostWingProjectile" && method.Name == "Release");
            if (release == null || Harmony.GetPatchInfo(release)?.Prefixes.Any(patch => patch.PatchMethod.ReturnType == typeof(bool)) != true)
                faults.Add("nothing leaves out a shard that is gone as a Frost Wing Dash ends (FrostWings): the wizard would stay in its dash");
            Console.WriteLine($"{found.Count} places of the game use a shot from an earlier frame without asking for it, each with its answer");
            return faults;
        }

        private static bool IsShot(TypeReference type)
        {
            if (type is ArrayType array) return IsShot(array.ElementType);
            if (type is GenericInstanceType list) return list.GenericArguments.Any(IsShot);
            for (var one = type as TypeDefinition; one != null; one = one.BaseType as TypeDefinition)
                if (one == _shot) return true;
            return false;
        }

        // It reads the field before it has put a new shot there, calls something of the shot or of its parts, and never asks for it. To write a number into one that is gone does no harm.
        private static bool UsesUnasked(MethodDefinition method, FieldDefinition field)
        {
            var steps = method.Body.Instructions;
            bool many = field.FieldType is ArrayType || field.FieldType is GenericInstanceType;
            var first = steps.FirstOrDefault(step => step.Operand is FieldReference one && one.Name == field.Name && one.DeclaringType.FullName == field.DeclaringType.FullName);
            if (first == null || first.OpCode != OpCodes.Ldfld) return false;
            if (many ? !steps.Any(TakesOne) || steps.Any(Asks)
                     : steps.Any(step => step.OpCode == OpCodes.Ldfld && ((FieldReference)step.Operand).Name == field.Name && (Asks(step.Next) || Asks(step.Next?.Next)))) return false;
            return steps.Any(step => step.Operand is MethodReference call && call.HasThis && (call.DeclaringType.Name is "Component" or "Behaviour" or "GameObject" or "Transform" || IsShot(call.DeclaringType) && !(call.DeclaringType is GenericInstanceType)));
        }

        private static bool TakesOne(Instruction step) => step.OpCode == OpCodes.Ldelem_Ref || step.Operand is MethodReference call && (call.Name is "get_Item" or "GetEnumerator");

        private static bool Asks(Instruction step) => step?.Operand is MethodReference call && call.DeclaringType.Name == "Object" && (call.Name is "op_Inequality" or "op_Equality" or "op_Implicit");
    }
}
