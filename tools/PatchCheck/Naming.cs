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
    // Every method of the game that names an attack or makes a burst outside the wizards' own states has to be in one of the
    // mod's lists: watched (LateMakers.Methods, CastMakers), or left with its reason (LateMakers.Left, LeftKinds). Read from the
    // game's code, so that a method that nobody has thought of fails here and not in a game (CastMakers, RefusedAttacks).
    internal static class Naming
    {
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var table = mod.GetType("WolMultiplayer.Network.LateMakers", true);
            var makers = mod.GetType("WolMultiplayer.CastMakers", true);
            var watched = new HashSet<string>(((string[])Read(table, "Methods")));
            var coroutines = new HashSet<string>();
            foreach (string list in new[] { "Methods", "Coroutines" })
                foreach (object later in (IEnumerable)Read(makers, list))
                {
                    var type = (Type?)Field(later, "Type");
                    string method = (string)Field(later, "Method")!;
                    if (type == null) throw new MissingMemberException("a type of CastMakers." + list);
                    (list == "Methods" ? watched : coroutines).Add(type.FullName + "." + method);
                }
            var left = new HashSet<string>(((string[][])Read(table, "Left")).SelectMany(row => row.Skip(1)));
            var kinds = new HashSet<string>(((string[][])Read(table, "LeftKinds")).SelectMany(row => row.Skip(1)));

            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).Assembly;
            var all = new List<TypeDefinition>();
            void Walk(TypeDefinition type)
            {
                all.Add(type);
                foreach (var nested in type.NestedTypes) Walk(nested);
            }
            foreach (var type in game.MainModule.Types) Walk(type);

            // A static method that names is a helper: who calls it names (WaterWard through FrostNova.CreateFrostNova).
            var helpers = new HashSet<string>();
            for (bool more = true; more;)
            {
                more = false;
                foreach (var type in all)
                    foreach (var method in type.Methods)
                        if (method.IsStatic && method.HasBody && !Chain(type).Any(name => name == "ElementalBurst" || name == "AttackGeneric")
                            && Names(method, type, 0, helpers) && helpers.Add(method.FullName)) more = true;
            }

            var faults = new List<string>();
            var found = new HashSet<string>();
            int naming = 0;
            foreach (var type in all)
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody) continue;
                    bool steps = type.Name.Contains("c__Iterator") && method.Name == "MoveNext";
                    var owner = steps ? type.DeclaringType : type;
                    string name = owner.FullName.Replace('/', '+') + "."
                        + (steps ? type.Name.Substring(1, type.Name.IndexOf('>') - 1) : method.Name);
                    // A coroutine goes on after its cast also in a state of a wizard, and may name by a method of its class.
                    if (!Names(method, owner, steps ? 2 : 0, helpers)) continue;
                    found.Add(name);
                    var top = owner;
                    while (top.DeclaringType != null) top = top.DeclaringType;
                    if (Environment.GetEnvironmentVariable("NAMING") != null && Chain(top).Any(kinds.Contains)) Console.WriteLine("KIND " + string.Join("<", Chain(top).ToArray()) + " " + name);
                    if (Chain(top).Any(kinds.Contains) && !(steps && Chain(top).Contains("Player"))) continue;
                    naming++;
                    if (steps ? coroutines.Contains(name) || left.Contains(name) : watched.Contains(name) || left.Contains(name)) continue;
                    faults.Add($"{name} names an attack or makes a burst and is in no list: add it to LateMakers.Methods"
                        + (steps ? " (a coroutine: CastMakers.Coroutines)" : "") + " or to LateMakers.Left with the reason");
                }
            // Left because it only names its own attack as it begins. A burst is another thing, which stays as the thing is taken back: those of three wards did.
            var starts = ((string[][])Read(table, "Left")).Where(row => row[0].StartsWith("the Start of a thing", StringComparison.Ordinal)).SelectMany(row => row.Skip(1)).ToList();
            if (starts.Count == 0) faults.Add("the row of LateMakers.Left about the Start of a thing is gone: Naming.cs does not see it any more");
            foreach (var type in all)
                foreach (var method in type.Methods.Where(m => m.HasBody && starts.Contains(type.Name + "." + m.Name) && !NotedAsItBegins.Contains(type.Name + "." + m.Name)))
                    if (MakesABurst(method)) faults.Add($"{type.Name}.{method.Name} makes a burst as the thing begins, and it is left: the burst stays when the cast is refused. Add it to LateMakers.Methods");
            if (!all.Any(type => type.Name == "WaterWard" && type.Methods.Any(m => m.Name == "Start" && m.HasBody && MakesABurst(m)))) faults.Add("the burst of a Water Ward was not found: Naming.cs looks for the wrong thing");
            foreach (string entry in left)
                if (!found.Contains(entry)) faults.Add($"{entry} is left in LateMakers.Left, but the game has no such method that names an attack");
            Console.WriteLine($"{naming} methods that name an attack outside what is left by kind: {faults.Count} in no list or gone");
            return faults;
        }

        private static readonly string[] NotedAsItBegins = { "FireMinion.PlaySpawnEffect" }; // RefusedThings.SpawnBegins

        private static bool MakesABurst(MethodDefinition method) => method.Body.Instructions.Any(i => i.OpCode.FlowControl == FlowControl.Call
            && i.Operand is MethodReference called && called.Name == "CreateBurst" && called.DeclaringType.Name.EndsWith("Burst", StringComparison.Ordinal));

        private static object Read(Type type, string field) =>
            (type.GetField(field, Static) ?? throw new MissingFieldException(type.Name, field)).GetValue(null);

        private static object? Field(object of, string name) =>
            (of.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
             ?? throw new MissingFieldException(of.GetType().Name, name)).GetValue(of);

        // The type and those it is made from.
        private static IEnumerable<string> Chain(TypeDefinition? type)
        {
            while (type != null)
            {
                yield return type.Name;
                var from = type.BaseType;
                type = null;
                if (from != null && from.Scope.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal)) type = from.Resolve();
            }
        }

        // depth: also through methods of the same class.
        private static bool Names(MethodDefinition method, TypeDefinition owner, int depth, HashSet<string> helpers)
        {
            foreach (var instruction in method.Body.Instructions)
            {
                if (instruction.OpCode.FlowControl != FlowControl.Call || !(instruction.Operand is MethodReference called)) continue;
                string type = called.DeclaringType.Name, name = called.Name;
                if (name == "SetAttackInfo" || name == "CreateBurst" && type.EndsWith("Burst", StringComparison.Ordinal)
                    || type == "AttackGeneric" && (name == "CircleAttack" || name == "RectAttack") || name == "SetSkillData" || name == "SetSkillInfo"
                    || helpers.Contains(called.FullName))
                    return true;
                if (depth > 0 && called.DeclaringType.FullName == owner.FullName && called.Resolve() is MethodDefinition own && own.HasBody
                    && Names(own, owner, depth - 1, helpers)) return true;
            }
            return false;
        }
    }
}
