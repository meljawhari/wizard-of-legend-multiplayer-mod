using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A state of the game that asks how far something is away. An enemy's copy begins an attack up to 0.11 s after the host's, and by then stands where the host's has gone; an own wizard is ahead
    // of the host's. So the copy can find another answer: the air boss ran up a few steps, his copy was in reach already, and no guest saw his puff of air (package GALEHOP). So every method
    // of a state that asks this has a line in coverage/distances.tsv, with why the screens agree. Asked: Distance, magnitude, the distance that comes with a target, and whether
    // somebody who runs has arrived (MoveToTarget). A wizard's own states go by its own place, which PlayerStateSync keeps right.
    internal static class Distances
    {
        private const string List = "coverage/distances.tsv"; // method, kind, why
        private static readonly string[] Kinds = { "told", "next", "length", "body", "none" };

        internal static List<string> Faults(string managed)
        {
            if (!File.Exists(List)) return new List<string> { "start PatchCheck in the folder of the repository: it reads " + List };
            return Compare(Found(Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"))), File.ReadAllLines(List));
        }

        internal static HashSet<string> Found(ModuleDefinition game) => new HashSet<string>(game.GetTypes()
            .Where(type => OfAState(type) is TypeDefinition state && state.DeclaringType != null && state.DeclaringType.Name != "Player")
            .SelectMany(type => type.Methods).Where(method => method.HasBody && method.Body.Instructions.Any(Asks)).Select(NameOf));

        internal static List<string> Compare(ICollection<string> found, IEnumerable<string> lines)
        {
            var faults = new List<string>();
            var said = new HashSet<string>();
            foreach (var row in lines.Where(line => line != "" && line[0] != '#').Select(line => line.Split('\t')))
            {
                if (row.Length != 3 || !Kinds.Contains(row[1]) || row[2].Trim().Length < 12) faults.Add($"{List}: {row[0]} needs one of {string.Join(", ", Kinds)}, and why");
                if (!said.Add(row[0])) faults.Add($"{List}: {row[0]} is there twice");
                else if (!found.Contains(row[0])) faults.Add($"{List}: {row[0]} asks for no distance");
            }
            faults.AddRange(found.Where(name => !said.Contains(name)).OrderBy(name => name, StringComparer.Ordinal)
                .Select(name => $"{name} asks how far something is away, and nobody said why a guest's copy, which begins later and stands elsewhere, finds the same ({List})"));
            return faults;
        }

        // The state itself, or what the compiler made of its coroutine.
        private static TypeDefinition? OfAState(TypeDefinition type)
        {
            for (TypeDefinition? one = type; one != null; one = one.DeclaringType)
                for (var up = one.BaseType; up != null; up = (up.GetElementType() as TypeDefinition)?.BaseType) // the game's own types only: Unity's are not opened
                    if (up.Name == "State`1") return one;
            return null;
        }

        private static string NameOf(MethodDefinition method)
        {
            var type = method.DeclaringType;
            var state = OfAState(type)!;
            string name = state.DeclaringType.Name + "/" + state.Name + "::";
            return name + (type == state ? method.Name : type.Name.Split('<', '>')[1]);
        }

        private static bool Asks(Instruction step) =>
            step.Operand is MethodReference called && (called.DeclaringType.Name is "Vector2" or "Vector3" && called.Name is "Distance" or "get_magnitude" or "get_sqrMagnitude" or "SqrMagnitude" or "Magnitude"
                || called.DeclaringType.Name == "Movement" && called.Name == "MoveToTarget")
            || step.OpCode == OpCodes.Ldfld && step.Operand is FieldReference { Name: "distance", DeclaringType: { Name: "TargetInfo" } };
    }
}
