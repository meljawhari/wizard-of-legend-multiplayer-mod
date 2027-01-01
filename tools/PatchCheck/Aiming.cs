using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An attack of a boss that aims anew at each beat of its clock needs the host's word for every one of them. AimsAnew lets the copy wait for it. This names every such attack that
    // AimsAnew does not know. The row of pillars of the earth boss was one (fault-lossy-5 2026-12-30_00-18-43, 77.5 s).
    // An attack may pick for that, or only look where the body of its target is, as the air boss's slide with twisters does (attack-meets-2 2027-01-01_04-38-49, 164.3 s).
    internal static class Aiming
    {
        private static readonly Dictionary<string, string> Otherwise = new Dictionary<string, string>
        {
            { "AirBossAirRailState", "BossAimPlaces.MayAim waits before the beat" },
            { "IceBossWaterBarrageState", "ShotPlaceSync.ShowOrb: a late word turns the orb as if it had been let go at the host's place, and puts it as far along" },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var waits = new HashSet<string>(((IEnumerable)mod.GetType("WolMultiplayer.AimsAnew", true)!.GetField("States", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!)
                .Cast<Type>().Select(type => type.Name));
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var state in game.Types.SelectMany(type => type.NestedTypes).Where(IsBossSkill))
                foreach (var method in state.Methods.Where(m => m.HasBody))
                {
                    var steps = method.Body.Instructions;
                    int beat = steps.ToList().FindIndex(step => step.Operand is MethodReference { Name: "CheckInterval" });
                    if (beat >= 0 && steps.Skip(beat).Any(step => step.Operand is MethodReference called && (Aims(step) || IsOwn(called, state) && Body(called, state).Any(Aims))))
                        found.Add(state.Name);
                }
            var faults = found.Where(name => !waits.Contains(name) && !Otherwise.ContainsKey(name))
                .Select(name => $"{name} aims at each beat of its clock, and AimsAnew does not let the copy wait for the host's word").ToList();
            faults.AddRange(waits.Concat(Otherwise.Keys).Where(name => !found.Contains(name)).Select(name => $"{name} aims at no beat of a clock, and AimsAnew or tools/PatchCheck/Aiming.cs names it"));
            Console.WriteLine($"{found.Count} attacks of bosses aim anew at each beat: {string.Join(", ", found.ToArray())}");
            return faults;
        }

        private static bool Aims(Instruction step) => step.Operand is MethodReference called && (Picks(called) || called.Name == "get_position" && IsOfTarget(step.Previous));
        private static bool IsOfTarget(Instruction? from) => from?.Operand is FieldReference field && (field.DeclaringType.Name == "TargetInfo" || field.Name == "targetTrans");
        private static bool Picks(MethodReference called) => called.Name is "UpdateTargetVector" or "UpdateTargetInfo" or "GetTrackingPosition" or "GetTrackingVector";
        private static bool IsOwn(MethodReference called, TypeDefinition state) => called.DeclaringType.FullName == state.FullName;
        private static IEnumerable<Instruction> Body(MethodReference called, TypeDefinition state) =>
            state.Methods.Where(m => m.HasBody && m.FullName == called.FullName).SelectMany(m => m.Body.Instructions);

        private static bool IsBossSkill(TypeDefinition state)
        {
            for (TypeDefinition? up = state; up != null; up = up.BaseType as TypeDefinition)
                if (up.Name == "BossSkillState") return true;
            return false;
        }
    }
}
