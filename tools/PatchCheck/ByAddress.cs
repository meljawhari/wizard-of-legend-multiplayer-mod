using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A field is changed by stfld, but also where only its address is taken: thing.place.x = 3, Smooth(ref thing.speed), thing.way.Normalize(). Through a FieldRef every such line was a call of Invoke, which the
    // rules knew. Since the mod reaches the game's private members directly (O1333) it is ldflda or ldsflda, and whoever looks for stfld alone does not see it.
    internal static class ByAddress
    {
        private static readonly string[] Changers = { "Set", "Normalize", "Scale", "Clear", "Add", "Remove", "MoveNext" }; // of a value that changes itself

        /// <param name="address">ldflda or ldsflda.</param>
        /// <returns>Whether what stands there is written; also if it is not clear (a branch in between, kept as a ref).</returns>
        internal static bool Writes(Instruction address)
        {
            int above = 0; // so many values lie on top of the address
            for (var step = address.Next; step != null; step = step.Next)
            {
                if (step.OpCode == OpCodes.Nop) continue;
                int takes = Lookups.Pops(step);
                if (step.OpCode == OpCodes.Dup && above == 0) { above = 1; continue; }
                if (takes <= above)
                {
                    if (step.OpCode.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch or FlowControl.Return or FlowControl.Throw) return true;
                    above += (step.OpCode == OpCodes.Dup ? 2 : Lookups.Pushes(step)) - takes;
                    continue;
                }
                if (step.OpCode == OpCodes.Ldflda) { above = 0; continue; } // a part of it
                if (step.Operand is MethodReference called && step.OpCode.FlowControl == FlowControl.Call)
                {
                    int at = takes - 1 - above;
                    if (called.HasThis && at-- == 0) return called.Name.StartsWith("set_", StringComparison.Ordinal) || Changers.Contains(called.Name);
                    return at >= called.Parameters.Count || called.Parameters[at].ParameterType.IsByReference;
                }
                return !(step.OpCode == OpCodes.Ldfld || step.OpCode == OpCodes.Ldobj || step.OpCode == OpCodes.Constrained || step.OpCode.Name.StartsWith("ldind", StringComparison.Ordinal));
            }
            return true;
        }

        internal static bool IsWritten(Instruction step) =>
            step.OpCode == OpCodes.Stfld || step.OpCode == OpCodes.Stsfld || (step.OpCode == OpCodes.Ldflda || step.OpCode == OpCodes.Ldsflda) && Writes(step);

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults()
        {
            var sample = Opened.Of(typeof(ByAddress).Assembly.Location).GetType(typeof(FieldsByAddress).FullName!.Replace('+', '/'));
            foreach (var method in sample.Methods.Where(one => !one.IsConstructor))
                if (method.Body.Instructions.Any(IsWritten) != method.Name.StartsWith("Writes", StringComparison.Ordinal)) return "whether a field is changed by its address: " + method.Name;
            return null;
        }

        // Never run.
        private sealed class FieldsByAddress
        {
            private struct Place
            {
                internal float X;
                internal Part Inner;
                internal float Long => X;
                internal void Normalize() => Console.Write(X);
            }

            private struct Part { internal float Y; }

            private Place _at;
            private int _count;
            private static int _all;

            private void WritesAPart() => _at.X = 3f;
            private void WritesDeeper() => _at.Inner.Y = 3f;
            private void WritesMore() => _at.X += 2f;
            private void WritesByRef() => Take(1, ref _count);
            private void WritesStatic() => Take(2, ref _all);
            private void WritesItself() => _at.Normalize();
            private void WritesAnew() => _at = default;
            private float ReadsAPart() => _at.X + _at.Inner.Y;
            private float ReadsByCall() => _at.Long;
            private string ReadsAsText() => _count.ToString() + _all;
            private static void Take(int by, ref int number) => Console.Write(by + number);
        }
    }
}
