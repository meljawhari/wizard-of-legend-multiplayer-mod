using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A copy that is behind when its player's next cast cuts it, or the news of a blow, is made to do its work by a call of ExecuteSkill (CutCasts.FinishCopy, WizardHitSync.DoItsWork). Some arcana
    // need several calls, each after a clock: one call more only began the last clock of a Shield Charge, and no other screen had its burst (moments-3 2027-01-01_21-45-25, 224.7 s). So whoever
    // can come out of ExecuteSkill without having done its work is brought there by LateStrikes.MakeReady, is counted step by step, or stands here with the reason.
    internal static class InOneCall
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "FreezingLungeState", "its blow comes with its first call; the daggers come as its fist goes, which a cast that is cut sees to as well (CleanupFist)" },
            { "ShootVacuumShot", "its signature makes a wall with each call that is due, and the one that makes the last wall says that the work is done" },
            { "UseChaosLunge", "all that strikes is there as it begins; the work is done as its way is over" },
            { "UseHammerThrow", "LateStrikes.ThrowHammer throws it, and VolleyShots.FireNow goes there first" },
            { "UsePiercingShock", "its work is done only as its lightning is over, and that makes nothing more; whom it struck on the way the host says (ArcanaMeets, LateMeets)" },
            { "UseShockSpin", "no code of the game creates its arcana" },
        };

        private static IEnumerable<TypeDefinition> Bases(TypeDefinition type)
        {
            for (var one = type; one != null && one.Name != "SkillState"; one = one.BaseType?.Resolve()) yield return one;
        }

        /// <summary>Whether the method can return before it has called the one above it, which says that the work is done. A dash that is asked for (CancelToDash) is no such way: a copy is not asked.</summary>
        internal static bool CanLeaveUndone(MethodDefinition method)
        {
            var seen = new HashSet<Instruction>();
            var open = new Stack<Instruction>();
            open.Push(method.Body.Instructions[0]);
            while (open.Count > 0)
            {
                var step = open.Pop();
                if (step == null || !seen.Add(step)) continue;
                if (step.Operand is MethodReference called && called.Name == "ExecuteSkill" && step.OpCode.Code == Code.Call) continue;
                if (step.OpCode.Code == Code.Ret) return true;
                bool afterDash = step.Previous?.Operand is MethodReference asked && asked.Name == "CancelToDash";
                if (step.Operand is Instruction target && !(afterDash && step.OpCode.Code is Code.Brtrue or Code.Brtrue_S)) open.Push(target);
                if (step.Operand is Instruction[] targets) foreach (var one in targets) open.Push(one);
                if (step.OpCode.FlowControl is FlowControl.Branch or FlowControl.Throw) continue;
                if (!(afterDash && step.OpCode.Code is Code.Brfalse or Code.Brfalse_S)) open.Push(step.Next);
            }
            return false;
        }

        internal static List<string> Faults(Assembly mod, string dll, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object List(string type, string name) => (mod.GetType("WolMultiplayer." + type, true).GetField(name, All) ?? throw new MissingFieldException(type, name)).GetValue(null);
            var faults = new List<string>();
            var ours = Opened.Of(dll);
            var ready = ours.GetType("WolMultiplayer.LateStrikes").Methods.Single(one => one.Name == "MakeReady");
            var brought = new HashSet<string>(ready.Body.Instructions.Where(one => one.OpCode.Code == Code.Isinst).Select(one => ((TypeReference)one.Operand).Name));
            foreach (string caller in new[] { "CutCasts FinishCopy", "WizardHitSync DoItsWork" })
            {
                var method = ours.GetType("WolMultiplayer." + caller.Split(' ')[0]).Methods.Single(one => one.Name == caller.Split(' ')[1]);
                if (!method.Body.Instructions.Any(one => one.Operand is MethodReference called && called.Name == "MakeReady"))
                    faults.Add($"{caller.Replace(' ', '.')} does not call LateStrikes.MakeReady: an arcana whose work needs several calls does not do it on a copy that is behind");
            }
            var stepped = new HashSet<string>(((IEnumerable)List("StepShots", "Rows")).Cast<object>().Select(row => ((Type)row.GetType().GetField("State", All)!.GetValue(row)!).Name));
            var states = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetType("Player").NestedTypes.Where(one => Bases(one).LastOrDefault()?.BaseType?.Name == "SkillState").ToList();
            // The next one up the line that has an ExecuteSkill: the heirs of one that is known are known.
            var undone = new HashSet<string>(states.Where(one => one.Methods.Any(method => method.Name == "ExecuteSkill" && method.HasBody && CanLeaveUndone(method))).Select(one => one.Name));
            faults.AddRange(undone.Where(one => !brought.Contains(one) && !stepped.Contains(one) && !Left.ContainsKey(one))
                .Select(one => $"{one} can leave ExecuteSkill without having done its work: a copy that is behind when it is cut does nothing by one call more. Bring it there in LateStrikes.MakeReady, or add it to tools/PatchCheck/InOneCall.cs with the reason"));
            faults.AddRange(Left.Keys.Where(one => !undone.Contains(one) || brought.Contains(one) || stepped.Contains(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/InOneCall.cs"));
            if (!undone.Contains("UseShieldCharge")) faults.Add("the Shield Charge was not found: tools/PatchCheck/InOneCall.cs looks for the wrong thing");
            Console.WriteLine($"{undone.Count} arcana can leave ExecuteSkill before their work is done: {undone.Count(brought.Contains)} are brought there, {undone.Count(stepped.Contains)} are counted step by step, {Left.Count} left with a reason");
            return faults;
        }
    }
}
