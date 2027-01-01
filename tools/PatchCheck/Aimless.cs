using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Many states of the game read the transform of their target as they begin, unchecked. On the host the target was looked for just before. On a guest the mod begins the state, a little
    // later, and what it goes for can be gone by then: a chess piece, a decoy, a wall. A lancer's attack threw on both guests (soak-coop-3p 2026-12-30_08-35-52, 1517.3 s).
    // So this finds the states whose OnEnter, or a method of their own that it calls, reads TargetInfo.transform or hurtBoxTransform, and asks who makes sure of the target:
    //   enemies and bosses          EnemyTarget.Refresh, which calls StandIn
    //   minions of a wizard         WizardHelpers.Aim, which lets no attack begin without a target
    //   anybody else                nobody: the mod must not begin such a state, or this list must learn how (Others)
    // And EnemyStateSync.TakeState must call both before it begins any state, and nothing else may begin one there but the death.
    internal static class Aimless
    {
        private static readonly string[] Read = { "transform", "hurtBoxTransform" };
        private static readonly Dictionary<string, string> Others = new Dictionary<string, string>();

        internal static List<string> Faults(string dll, string managed)
        {
            var faults = new List<string>();
            List<string> states;
            using (var resolver = new DefaultAssemblyResolver())
            {
                resolver.AddSearchDirectory(managed);
                using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll"), new ReaderParameters { AssemblyResolver = resolver })) states = Unsure(game, faults);
            }
            using (var mod = ModuleDefinition.ReadModule(dll)) faults.AddRange(Order(mod));
            Console.WriteLine($"{states.Count} states read their target as they begin: on a guest it can be gone by then, and EnemyTarget.StandIn or WizardHelpers.Aim sees to it");
            return faults;
        }

        private static List<string> Unsure(ModuleDefinition game, List<string> faults)
        {
            var found = new List<string>();
            foreach (var type in game.GetTypes().Where(type => type.IsNested))
            {
                var enter = type.Methods.FirstOrDefault(method => method.Name == "OnEnter" && method.HasBody);
                if (enter == null || !Reads(enter, new HashSet<string>())) continue;
                found.Add(type.FullName);
                var owner = type.DeclaringType;
                if (!Is(owner, "Enemy") && !Is(owner, "BasicMinion") && !Others.ContainsKey(type.FullName))
                    faults.Add($"{type.FullName}.OnEnter reads its target: who makes sure on a guest that it is still there? (tools/PatchCheck/Aimless.cs)");
            }
            if (!found.Contains("Enemy/AttackStateRotational") || !found.Contains("Lancer/LancerAttackStateRotational") || !found.Contains("BasicMinion/MinionAttackState"))
                faults.Add("the states that read their target were not found: tools/PatchCheck/Aimless.cs looks for the wrong thing");
            return found;
        }

        private static bool Reads(MethodDefinition method, HashSet<string> seen)
        {
            if (!method.HasBody || !seen.Add(method.FullName)) return false;
            foreach (var step in method.Body.Instructions)
            {
                if (step.OpCode == OpCodes.Ldfld && step.Operand is FieldReference field && field.DeclaringType.Name == "TargetInfo" && Read.Contains(field.Name)) return true;
                // Its own methods and those of what it is made from. What others do is theirs.
                if (step.Operand is MethodReference called && called.DeclaringType.IsNested && called.Resolve() is MethodDefinition its && IsOf(method.DeclaringType, its.DeclaringType)
                    && Reads(its, seen)) return true;
            }
            return false;
        }

        /// <summary>null, or what it does not tell apart.</summary>
        internal static string? FindsFaults()
        {
            using (var own = ModuleDefinition.ReadModule(typeof(Aimless).Assembly.Location))
            {
                bool Sees(string name) => Reads(own.GetTypes().First(type => type.Name == name).Methods.First(method => method.Name == "OnEnter"), new HashSet<string>());
                if (!Sees(nameof(Sample.Direct))) return "a state that reads its target as it begins";
                if (!Sees(nameof(Sample.ByItsBase))) return "a state that reads its target through what it is made from";
                if (!Sees(nameof(Sample.ByItsOwn))) return "a state that reads its target in a method of its own";
                return Sees(nameof(Sample.OnlyThePlace)) ? "that a state read only the place of its target, which stays" : null;
            }
        }

        private static class Sample
        {
            internal class TargetInfo
            {
                public object? transform = null;
                public float position = 0f;
            }

            internal class Direct
            {
                protected readonly TargetInfo Target = new TargetInfo();
                public virtual void OnEnter() => GC.KeepAlive(Target.transform);
            }

            internal class ByItsBase : Direct
            {
                public override void OnEnter() => base.OnEnter();
            }

            internal class ByItsOwn : Direct
            {
                public override void OnEnter() => Turn();
                private void Turn() => GC.KeepAlive(Target.transform);
            }

            internal class OnlyThePlace : Direct
            {
                public override void OnEnter() => GC.KeepAlive(Target.position);
            }
        }

        private static bool IsOf(TypeDefinition type, TypeDefinition wanted)
        {
            for (TypeDefinition? at = type; at != null; at = at.BaseType?.Resolve())
                if (at.FullName == wanted.FullName) return true;
            return false;
        }

        private static bool Is(TypeDefinition type, string name)
        {
            for (TypeDefinition? at = type; at != null; at = at.BaseType?.Resolve())
                if (at.FullName == name) return true;
            return false;
        }

        private static List<string> Order(ModuleDefinition mod)
        {
            var faults = new List<string>();
            var sync = mod.GetTypes().First(type => type.Name == "EnemyStateSync");
            var take = sync.Methods.First(method => method.Name == "TakeState");
            foreach (string wanted in new[] { "EnemyTarget.Refresh", "WizardHelpers.Aim" })
            {
                int asks = At(take, wanted), begins = At(take, "EnemyStateSync.Apply");
                if (asks < 0 || begins < 0 || asks > begins) faults.Add($"EnemyStateSync.TakeState begins a state before {wanted}: its target can be gone on this screen");
            }
            var all = mod.GetTypes().Where(type => type == sync || type.DeclaringType == sync).SelectMany(type => type.Methods).Where(method => method.HasBody).ToList();
            var refresh = mod.GetTypes().First(type => type.Name == "EnemyTarget").Methods.First(method => method.Name == "Refresh");
            if (At(refresh, "EnemyTarget.StandIn") < 0) faults.Add("EnemyTarget.Refresh does not call StandIn: a target that is gone on this screen makes an attack throw as it begins");
            foreach (var type in mod.GetTypes().Where(type => type == sync || type.DeclaringType == sync))
                foreach (var method in type.Methods.Where(method => method.HasBody && method != take && !OnlyFrom(take, method, all)))
                    foreach (var step in method.Body.Instructions.Where(step => Calls(step, "EnemyStateSync.Apply")))
                        if (!BeginsDeath(step)) faults.Add($"EnemyStateSync.{method.Name} begins a state that is not the death: call EnemyTarget.Refresh before it, as TakeState does");
            return faults;
        }

        // Apply(netId, DeadStateName, null): the name is the constant that was put on the stack before.
        private static bool BeginsDeath(Instruction call)
        {
            for (var at = call.Previous; at != null && at.OpCode.FlowControl != FlowControl.Call; at = at.Previous)
                if (at.OpCode == OpCodes.Ldstr) return (string)at.Operand == "Dead";
            return false;
        }

        // Part of TakeState, after its two questions.
        private static bool OnlyFrom(MethodDefinition take, MethodDefinition method, List<MethodDefinition> all)
        {
            if (method.IsPublic || method.IsAssembly) return false;
            var callers = all.Where(one => one.Body.Instructions.Any(step => step.Operand is MethodReference called && called.FullName == method.FullName)).ToList();
            return callers.Count > 0 && callers.All(one => one == take && At(take, "WizardHelpers.Aim") < At(take, "EnemyStateSync." + method.Name));
        }

        private static bool Calls(Instruction step, string name) => step.Operand is MethodReference called && called.DeclaringType.Name + "." + called.Name == name;

        private static int At(MethodDefinition method, string name) =>
            method.Body.Instructions.Where(step => Calls(step, name)).Select(step => step.Offset).DefaultIfEmpty(-1).First();
    }
}
