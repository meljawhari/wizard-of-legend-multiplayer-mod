using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // The recorder writes down where an effect is as its method returns (RecorderHooks.EffectShown). Some methods only note whom the effect is to follow, and it goes
    // there later: written down was where the pool had it, and the comparison told of differences that nobody saw (last-moments 2026-12-28_19-10-55). So a method
    // with that hook puts its effect somewhere itself, or is here with whoever has done so before. Any other one needs a hook that takes the place from what it is given.
    internal static class Placing
    {
        private const string Hook = "EffectShown";

        private static readonly Dictionary<string, string> PlacedBefore = new Dictionary<string, string>
        {
            { "Arcana.Start", "the museum makes it at its place; one of the pool has been given its place by then" },
            { "FireExplosion.Explode", "SpawnExplosion, its only caller, puts it there first" },
            { "OverdriveEffects.Burst", "it hangs on its wizard or boss" }
        };

        internal static List<string> Faults(string dll, string managed)
        {
            List<string> hooked;
            var mod = Opened.Of(dll); hooked = HookedWith(mod.GetType("WolMultiplayer.Diagnostics.RecorderHooks").Methods.Single(method => method.Name == "AddTo"));
            if (hooked.Count == 0) return new List<string> { "Placing.cs finds no hook of the recorder any more" };
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var placing = new HashSet<string>(game.GetTypes().SelectMany(type => type.Methods).Where(method => Places(method, 2)).Select(NameOf));
                return Compare(hooked, placing, PlacedBefore).Concat(Following(game, EffectsWithAHook(mod.GetType("WolMultiplayer.Diagnostics.RecorderHooks").Methods.Single(method => method.Name == "AddTo")),
                    KnownToFollow(mod.GetType("WolMultiplayer.Diagnostics.HandEffects")))).ToList();
            }
        }

        // Whoever goes with somebody can go with the hand of an enemy, which a guest turns over one picture late (HandEffects.cs). So each hooked effect with a field for whom it goes with is known there, or is
        // here with why that is never a hand.
        private static readonly Dictionary<string, string> NeverAHand = new Dictionary<string, string>
        {
            { "OverdriveEffects", "the glow of a full meter is around the whole wizard" },
            { "FrozenOverlay", "the ice is around the whole body" },
            { "StunEffect", "the stars turn above the body" },
            { "VinePull", "the vine goes to the body that it pulls" },
            { "CursedAura", "it is around what lies on the floor or around the whole wizard" },
            { "DustEmitter", "the dust is at the feet" },
            { "MiniBossAura", "it is around the whole body" },
            { "ChaosBarrier", "the last boss's shield is around his whole body" },
        };

        internal static List<string> Following(ModuleDefinition game, IEnumerable<string> hooked, ICollection<string> known) => Unknown(hooked.Distinct().Select(name => game.GetType(name.Replace('.', '/')) ?? game.GetType(name))
            .Where(type => type != null).SelectMany(type => Lines(type!).SelectMany(own => own.Fields).Where(IsWhomItGoesWith).Select(field => field.Name + " of " + field.DeclaringType.Name)), known, NeverAHand);

        // Each as "field of Type".
        internal static List<string> Unknown(IEnumerable<string> follow, ICollection<string> known, IDictionary<string, string> never)
        {
            var all = follow.Distinct().ToList();
            var faults = all.Where(one => !known.Contains(one) && !never.ContainsKey(one.Substring(one.LastIndexOf(' ') + 1)))
                .Select(one => $"an effect goes with the {one}, which can be an enemy's hand: HandEffects.GoesWith must know it, or NeverAHand in tools/PatchCheck/Placing.cs why not").ToList();
            faults.AddRange(never.Keys.Where(type => !all.Exists(one => one.EndsWith(" " + type))).Select(type => $"take {type} off NeverAHand in tools/PatchCheck/Placing.cs"));
            return faults;
        }

        private static bool IsWhomItGoesWith(FieldDefinition field) => !field.IsStatic && (field.FieldType.FullName == "UnityEngine.Transform" && (field.Name.StartsWith("parentTrans") || field.Name.StartsWith("follow") || field.Name.StartsWith("target"))
            || field.FieldType.Name == "FollowTransform");

        private static IEnumerable<TypeDefinition> Lines(TypeDefinition type)
        {
            for (var own = type; own != null; own = own.BaseType == null || own.BaseType.FullName.StartsWith("UnityEngine.") || own.BaseType.FullName.StartsWith("System.") ? null : own.BaseType.Resolve()) yield return own;
        }

        internal static List<string> Compare(ICollection<string> hooked, ICollection<string> placing, IDictionary<string, string> before)
        {
            var faults = hooked.Where(method => !placing.Contains(method) && !before.ContainsKey(method))
                .Select(method => $"{method} does not put its effect anywhere, so the recorder must take the place from what it is given (tools/PatchCheck/Placing.cs)").ToList();
            faults.AddRange(before.Keys.Where(method => !hooked.Contains(method) || placing.Contains(method)).Select(method => $"take {method} off the list in tools/PatchCheck/Placing.cs"));
            return faults;
        }

        /// <summary>null, or the made-up fault that it does not find.</summary>
        internal static string? FindsFaults()
        {
            var none = new Dictionary<string, string>();
            var one = new Dictionary<string, string> { { "Glow.Activate", "whoever starts it" } };
            var glow = new[] { "Glow.Activate" };
            if (Compare(glow, new string[0], none).Count != 1) return "an effect that is put nowhere";
            if (Compare(glow, new string[0], one).Count != 0) return "that an effect was put there before";
            if (Compare(glow, glow, one).Count != 1 || Compare(new string[0], new string[0], one).Count != 1) return "a row for an effect that needs none";
            var ice = new[] { "parentTrans of Ice" };
            if (Unknown(ice, new string[0], none).Count != 1) return "an effect that may go with a hand and is not known";
            if (Unknown(ice, new[] { "parentTrans of Ice" }, none).Count != 0 || Unknown(ice, new string[0], new Dictionary<string, string> { { "Ice", "the body" } }).Count != 0) return "that whom an effect goes with is known";
            if (Unknown(new string[0], new string[0], new Dictionary<string, string> { { "Ice", "the body" } }).Count != 1) return "a row for an effect that goes with nobody";
            return null;
        }

        // The recorder places its hooks as it begins, not with the patches that this program applies: so from its list, Hook(typeof(X), "Method", postfix: "EffectShown").
        private static List<string> HookedWith(MethodDefinition list)
        {
            var hooked = new List<string>();
            var said = new List<object>();
            foreach (var step in list.Body.Instructions)
            {
                if (step.Operand is TypeReference) said.Clear();
                if (step.Operand is TypeReference || step.Operand is string) said.Add(step.Operand);
                if (!(step.Operand is MethodReference called) || !called.Name.Contains("__Hook|")) continue;
                var words = said.OfType<string>().ToList();
                if (words.Skip(1).Contains(Hook) && said.OfType<TypeReference>().LastOrDefault() is TypeReference type) hooked.Add(type.FullName + "." + words[0]);
                said.Clear();
            }
            return hooked;
        }

        // The types of all hooks whose name says that something is shown: EffectShown, ParticlesShown, StarsShown, GlowShown ...
        private static List<string> EffectsWithAHook(MethodDefinition list)
        {
            var types = new List<string>();
            var said = new List<object>();
            foreach (var step in list.Body.Instructions)
            {
                if (step.Operand is TypeReference) said.Clear();
                if (step.Operand is TypeReference || step.Operand is string) said.Add(step.Operand);
                if (!(step.Operand is MethodReference called) || !called.Name.Contains("__Hook|")) continue;
                if (said.OfType<string>().Skip(1).Any(word => word.EndsWith("Shown")) && said.OfType<TypeReference>().LastOrDefault() is TypeReference type) types.Add(type.FullName);
                said.Clear();
            }
            return types;
        }

        // What HandEffects reads: FieldRefAccess<IcicleFormEffect, Transform>("parentTrans"), or the field itself where it is open to all.
        private static HashSet<string> KnownToFollow(TypeDefinition table)
        {
            var known = new HashSet<string>();
            string? word = null;
            foreach (var step in table.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions))
            {
                if (step.Operand is string said) word = said;
                else if (step.Operand is GenericInstanceMethod called && called.Name == "FieldRefAccess" && word != null) known.Add(word + " of " + called.GenericArguments[0].Name);
                else if (step.Operand is FieldReference field) known.Add(field.Name + " of " + field.DeclaringType.Name);
            }
            return known;
        }

        private static string NameOf(MethodReference method) => method.DeclaringType.FullName + "." + method.Name;

        private static bool Places(MethodDefinition method, int deep) => method.HasBody && method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>().Any(called =>
            called.DeclaringType.FullName == "UnityEngine.Transform" && (called.Name == "set_position" || called.Name == "set_localPosition")
            || deep > 0 && called.DeclaringType.FullName == method.DeclaringType.FullName && called.Resolve() is MethodDefinition own && own != method && Places(own, deep - 1));
    }
}
