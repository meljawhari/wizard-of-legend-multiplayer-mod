using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // CutCasts lets a cast strike before the next one cuts it, and knows of a cast by the game's common Update. An arcana that calls ExecuteSkill in an Update of its own
    // is not seen there: six were missed so (O697). So each is a row of CutCasts.OwnUpdates, or here with the reason.
    internal static class OwnUpdates
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "UseFlameSwirl", "it waits for no picture: CutCasts asks for it by name" },
            { "UsePentaVortex", "the game never makes this state, so nobody can cast it" },
            { "TeleStrikeState", "it strikes only whom it touches on its flight, and no signature begins in the air" },
        };

        private static readonly string[] Common = { "SkillState", "MeleeAttackState", "NegMeleeState" };

        private static bool IsCast(TypeDefinition? type)
        {
            for (; type != null; type = type.BaseType?.Resolve()) if (type.Name == "SkillState") return true;
            return false;
        }

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var field = mod.GetType("WolMultiplayer.CutCasts", true).GetField("OwnUpdates", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException("CutCasts", "OwnUpdates");
            var known = new HashSet<string>(((IDictionary)field.GetValue(null)).Keys.Cast<Type>().Select(one => one.Name));
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var states = game.GetType("Player").NestedTypes.Where(IsCast).ToList();
            var own = new HashSet<string>(states.Where(one => !Common.Contains(one.Name) && one.Methods.Any(method => (method.Name == "Update" || method.Name == "FixedUpdate") && method.HasBody
                && method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "ExecuteSkill"))).Select(one => one.Name));
            var faults = own.Where(one => !known.Contains(one) && !Left.ContainsKey(one))
                .Select(one => $"{one} strikes in an Update of its own: cut just before that, it strikes on the host only. Add it to CutCasts.OwnUpdates, or to tools/PatchCheck/OwnUpdates.cs with the reason").ToList();
            faults.AddRange(known.Concat(Left.Keys).Where(one => !own.Contains(one)).Select(one => $"{one} does not strike in an Update of its own: take it off CutCasts.OwnUpdates or tools/PatchCheck/OwnUpdates.cs"));
            if (states.SelectMany(one => one.Methods).Where(one => one.HasBody).Concat(game.GetType("Player").Methods.Where(one => one.HasBody))
                .Any(one => one.Body.Instructions.Any(step => step.Operand is MethodReference made && made.Name == ".ctor" && made.DeclaringType.Name == "UsePentaVortex")))
                faults.Add("the game makes UsePentaVortex now: its reason in tools/PatchCheck/OwnUpdates.cs is not true any more");
            if (own.Count == 0) faults.Add("no arcana with an Update of its own was found: tools/PatchCheck/OwnUpdates.cs looks for the wrong thing");
            Console.WriteLine($"{own.Count} arcana strike in an Update of their own: {known.Count} are rows of CutCasts, {Left.Count} left with a reason");
            return faults;
        }
    }
}
