using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A basic arcana that the host's wizard never began, because a blow met it first, is taken back with what it made (LateShots.TakeUncastBasics). That finds only what is
    // booked as it is made: the ball of Shock Touch hummed on for a second (soak-versus-4p 2026-12-29_22-02-09, 1676.3 s). So the blow of every basic arcana
    // must come to a method that CastThings books, or that makes a shot. It does not see whether that method makes everything that the arcana shows.
    internal static class BasicBlows
    {
        private const string Shots = "ProjectileAttackState"; // LateShots books what this one fires
        private static readonly string[] Apart = { "UsePhantomRoguesBasic ExecuteAttack" }; // in no field, so CastThings watches it apart from its list
        private static readonly string[] Begins = { "ExecuteAttack", "OnEnter", "Update", "FixedUpdate" }; // Earth Spike strikes as it begins, the streaks come one by one
        private const int Fewest = 20;

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var rows = (string[])(mod.GetType("WolMultiplayer.CastThings", true)!.GetField("Makers", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("CastThings", "Makers")).GetValue(null)!;
            var booked = new HashSet<string>(rows.Select(row => string.Join(" ", row.Split(' ').Take(2).ToArray())).Concat(Apart));
            var faults = new List<string>();
            int found = 0;
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                foreach (var state in game.GetType("Player").NestedTypes.Where(one => one.Name.EndsWith("Basic", StringComparison.Ordinal) && !one.IsAbstract))
                {
                    found++;
                    if (!Reaches(state, booked)) faults.Add($"the blow of {state.Name} comes to no method that CastThings books: one that the host never cast would stay on its player's screen. Add its maker to CastThings.Makers");
                }
                // That it would notice: without the base class's row, Shock Touch has none.
                var fewer = new HashSet<string>(booked.Where(one => one != "MeleeAttackState ExecuteAttack"));
                var touch = game.GetType("Player").NestedTypes.FirstOrDefault(one => one.Name == "ShockTouchBasic");
                if (touch == null || Reaches(touch, fewer)) faults.Add("tools/PatchCheck/BasicBlows.cs does not notice that the maker of Shock Touch's ball is missing");
            }
            if (found < Fewest) faults.Add($"only {found} basic arcana found: tools/PatchCheck/BasicBlows.cs looks for the wrong thing");
            Console.WriteLine($"{found} basic arcana: the blow of {found - faults.Count(one => one.StartsWith("the blow of", StringComparison.Ordinal))} is booked");
            return faults;
        }

        // From where the game calls it on, through the methods of the arcana and of its base classes, each as the arcana itself has it.
        private static bool Reaches(TypeDefinition state, HashSet<string> booked)
        {
            var kin = new List<TypeDefinition>();
            for (var type = state; type != null && type.Module == state.Module; type = type.BaseType as TypeDefinition) kin.Add(type);
            MethodDefinition? Of(string name, int from) => kin.Skip(from).SelectMany(type => type.Methods).FirstOrDefault(one => one.Name == name && one.HasBody);
            var seen = new HashSet<MethodDefinition>();
            var next = new Stack<MethodDefinition>();
            foreach (string name in Begins)
                if (Of(name, 0) is MethodDefinition first) next.Push(first);
            while (next.Count > 0)
            {
                var method = next.Pop();
                if (!seen.Add(method)) continue;
                if (method.DeclaringType.Name == Shots || booked.Contains(method.DeclaringType.Name + " " + method.Name)) return true;
                foreach (var step in method.Body.Instructions)
                {
                    if (!(step.Operand is MethodReference called)) continue;
                    int at = kin.FindIndex(type => type.FullName == called.DeclaringType.FullName);
                    if (at >= 0 && Of(called.Name, step.OpCode == OpCodes.Callvirt ? 0 : at) is MethodDefinition then) next.Push(then);
                }
            }
            return false;
        }
    }
}
