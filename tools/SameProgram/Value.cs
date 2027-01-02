using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.SameProgram
{
    internal enum ValueKind { Plain, Address, Text, Boxed, Array, TypeOf, FieldByName, MethodByName, FieldRef, StaticFieldRef, Nothing }

    /// <summary>What lies on the stack, said in words: two methods that do the same say the same.</summary>
    internal sealed class Value
    {
        internal ValueKind Kind;
        internal string Words = "";
        internal string Type;             // the full name of its type, where that is known
        internal TypeReference Is;        // the type itself, of what a lookup found
        internal bool Told;               // it was read or called, and that is said already
        internal Value Inner;             // what an address leads to, or what was boxed
        internal Value Owner;             // of an address: the object that it lies in
        internal Value Cast;              // of a cast: what was cast
        internal Value[] Items;           // of an array of arguments
        internal MemberReference Member;  // what a lookup by name found
        internal bool ByReflection;       // it came through a lookup by name

        internal bool IsLength;           // of an array: the compiler asks it directly, a lookup gave it as a System.Array

        public override string ToString() => Items == null ? Words : "[" + string.Join(", ", Items.Select(i => i?.ToString() ?? "null")) + "]";

        internal static Value Of(string words, string type = null) =>
            new Value { Words = words.Length > 3000 ? words.Substring(0, 300) + "~" + Sum(words) : words, Type = type };

        internal Value AsTold() { Told = true; return this; }

        private static string Sum(string words)
        {
            unchecked
            {
                ulong sum = 1469598103934665603;
                foreach (char c in words) { sum ^= c; sum *= 1099511628211; }
                return sum.ToString("x");
            }
        }
    }
}
