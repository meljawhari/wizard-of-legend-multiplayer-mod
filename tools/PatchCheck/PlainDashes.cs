using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A dash during its cooldown is a plain one, and some of its sounds are of a plain one too. RefusedSounds.PlainToo names them, for a guest's own go on when the host says that its
    // wizard's dash was plain; without that the swoosh of every such dash broke off. This walks through the game's dashes as they go when they are not ready, and compares.
    internal static class PlainDashes
    {
        private static readonly string[] Begins = { "OnEnter", "Update", "FixedUpdate", "OnExit", "DashFinished", "ExitTransition" }; // what the game or the state machine calls
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "WaterDash AquaVortex", "only if it holds the ball of water that a full one has made" },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var table = (Dictionary<string, string[]>)mod.GetType("WolMultiplayer.RefusedSounds", true)!.GetField("PlainToo", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var root = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetType("Player").NestedTypes.First(type => type.Name == "BaseDashState");
            var dashes = root.DeclaringType.NestedTypes.Where(type => type == root || IsA(type, root)).ToList();
            var found = dashes.SelectMany(dash => Heard(dash, root).Select(sound => dash.Name + " " + sound)).Distinct().ToList();
            var faults = Compare(found, table, Left.Keys);
            if (dashes.Count < 20) faults.Add($"only {dashes.Count} dashes were found: tools/PatchCheck/PlainDashes.cs looks for the wrong thing");
            return faults;
        }

        private static List<string> Compare(List<string> found, Dictionary<string, string[]> table, ICollection<string> left)
        {
            var named = table.SelectMany(row => row.Value.Select(sound => row.Key + " " + sound)).ToList();
            var faults = found.Except(named).Except(left).Select(one => $"{one}: a plain dash plays it too, and RefusedSounds.PlainToo does not name it").ToList();
            faults.AddRange(named.Concat(left).Except(found).Select(one => $"{one}: no plain dash plays it, take it out of RefusedSounds.PlainToo or of PlainDashes.Left"));
            return faults;
        }

        private static bool IsA(TypeDefinition type, TypeDefinition root)
        {
            for (var up = type.BaseType as TypeDefinition; up != null; up = up.BaseType as TypeDefinition)
                if (up == root) return true;
            return false;
        }

        // Its own methods only: those of the root are asked there.
        private static IEnumerable<string> Heard(TypeDefinition dash, TypeDefinition root)
        {
            var sounds = new HashSet<string>();
            var seen = new HashSet<MethodDefinition>();
            var next = new Queue<MethodDefinition>(dash.Methods.Where(method => method.HasBody && Begins.Contains(method.Name)));
            while (next.Count > 0)
            {
                var method = next.Dequeue();
                if (!seen.Add(method)) continue;
                foreach (var step in Reached(method))
                {
                    if (!(step.Operand is MethodReference called) || step.OpCode.FlowControl != FlowControl.Call) continue;
                    if (called.DeclaringType.Name == "SoundManager" && called.Name.StartsWith("Play", StringComparison.Ordinal)) sounds.Add(NameBefore(step));
                    else if (called is MethodDefinition own && own.HasBody && own.DeclaringType == dash) next.Enqueue(own);
                }
            }
            return sounds;
        }

        private static string NameBefore(Instruction call)
        {
            for (var step = call.Previous; step != null; step = step.Previous)
                if (step.OpCode == OpCodes.Ldstr) return (string)step.Operand;
            return "?";
        }

        // Every instruction that a dash can come to that is not ready.
        private static IEnumerable<Instruction> Reached(MethodDefinition method)
        {
            var seen = new HashSet<Instruction>();
            var next = new Stack<Instruction>();
            next.Push(method.Body.Instructions[0]);
            while (next.Count > 0)
            {
                var step = next.Pop();
                if (step == null || !seen.Add(step)) continue;
                bool asksReady = step.Previous?.OpCode == OpCodes.Ldfld && step.Previous.Operand is FieldReference { Name: "cooldownReady" };
                bool ifNot = step.OpCode == OpCodes.Brfalse || step.OpCode == OpCodes.Brfalse_S, ifSo = step.OpCode == OpCodes.Brtrue || step.OpCode == OpCodes.Brtrue_S;
                bool goes = !(asksReady && ifSo), stays = !(asksReady && ifNot) && step.OpCode.FlowControl != FlowControl.Branch && step.OpCode.FlowControl != FlowControl.Return && step.OpCode.FlowControl != FlowControl.Throw;
                if (goes && step.Operand is Instruction to) next.Push(to);
                if (step.Operand is Instruction[] cases) foreach (var one in cases) next.Push(one);
                if (stays) next.Push(step.Next);
            }
            return seen;
        }

        internal static string? FindsFaults()
        {
            var own = Opened.Of(typeof(PlainDashes).Assembly.Location).GetTypes().First(type => type.Name == nameof(PlainDashes)).NestedTypes;
            var sample = own.First(type => type.Name == nameof(SampleDash));
            string heard = string.Join(" ", Heard(sample, sample).OrderBy(one => one, StringComparer.Ordinal).ToArray());
            if (heard != "AsItEnds Helper Swoosh") return "the sounds of a plain dash: found " + heard;
            var found = new List<string> { "A Swoosh" };
            if (Compare(found, new Dictionary<string, string[]>(), new string[0]).Count != 1) return "a sound of a plain dash that is in no list";
            if (Compare(new List<string>(), new Dictionary<string, string[]> { { "A", new[] { "Swoosh" } } }, new string[0]).Count != 1) return "a sound in the list that no plain dash has";
            return Compare(found, new Dictionary<string, string[]> { { "A", new[] { "Swoosh" } } }, new string[0]).Count == 0 ? null : "that the list is right";
        }

        private static class SoundManager
        {
            internal static void PlaySample(string name) => GC.KeepAlive(name);
        }

        private sealed class SampleDash
        {
            private bool cooldownReady;

            internal SampleDash(bool ready) => cooldownReady = ready;

            internal void OnEnter()
            {
                SoundManager.PlaySample("Swoosh");
                if (cooldownReady) SoundManager.PlaySample("Full");
                Help();
            }

            internal void OnExit()
            {
                SoundManager.PlaySample("AsItEnds");
                if (!cooldownReady) return;
                OnlyFull();
            }

            private void Help() => SoundManager.PlaySample("Helper");
            private void OnlyFull() => SoundManager.PlaySample("Never");
        }
    }
}
