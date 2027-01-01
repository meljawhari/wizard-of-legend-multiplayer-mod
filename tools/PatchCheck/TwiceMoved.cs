using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // In this Unity (5.6) a body that is asked for its place after its transform was written says the new one already. So "transform.position += by; body.position += by"
    // moves it twice: wards, traps and mines of a guest stood as far on the other side of the host's place (helpers 2026-12-29_11-56-16). BodyMoves.By asks first.
    // Found by the order of the calls in a method: transform written, body asked, body written.
    internal static class TwiceMoved
    {
        private const string Body = "UnityEngine.Rigidbody2D";

        internal static List<string> Faults(string dll)
        {
            var faults = new List<string>();
            bool sees = false;
            var mod = Opened.Of(dll);
            foreach (var method in mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                var calls = method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>().Select(called => called.DeclaringType.FullName + "." + called.Name).ToList();
                sees |= calls.Contains(Body + ".set_position");
                if (MovesTwice(calls)) faults.Add($"{method.DeclaringType.FullName}.{method.Name} writes the transform and then asks the body where it is, which moves it twice: use BodyMoves.By");
            }
            if (!sees) faults.Add("no method places a body: tools/PatchCheck/TwiceMoved.cs looks for the wrong thing");
            return faults;
        }

        /// <summary>null, or what it does not tell apart.</summary>
        internal static string? FindsFaults()
        {
            const string Writes = "UnityEngine.Transform.set_position", Asks = Body + ".get_position", Puts = Body + ".set_position";
            if (!MovesTwice(new[] { Writes, Asks, Puts })) return "a body that is asked for its place after its transform was written";
            if (MovesTwice(new[] { Asks, Writes, Puts })) return "that a body was asked first";
            if (MovesTwice(new[] { Writes, Puts, Asks, Puts })) return "that a body was put somewhere before it was asked";
            return MovesTwice(new[] { Writes, Asks }) ? "that a body was only asked" : null;
        }

        private static bool MovesTwice(IEnumerable<string> calls)
        {
            bool written = false, asked = false;
            foreach (string call in calls)
                if (call == "UnityEngine.Transform.set_position" || call == "UnityEngine.Transform.set_localPosition" || call == "UnityEngine.Transform.Translate") written = true;
                else if (call == Body + ".get_position") asked |= written;
                else if (call == Body + ".set_position" || call == Body + ".MovePosition")
                {
                    if (asked) return true;
                    written = false;
                }
            return false;
        }
    }
}
