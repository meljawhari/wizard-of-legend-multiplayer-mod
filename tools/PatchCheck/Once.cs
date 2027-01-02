using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MonoMod.RuntimeDetour;

namespace WolMultiplayer.PatchCheck
{
    // PatchOnce writes the patches of the session down and then puts each method together once, without what MonoMod makes for the hooks of other mods. It reaches into
    // Harmony and MonoMod for that. Here methods are really patched, in its way, with and without another mod's hook on them: every patch and every hook has to act.
    internal static class Once
    {
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private sealed class Sample
        {
            [MethodImpl(MethodImplOptions.NoInlining)] public int Plain(int number) => number;
            [MethodImpl(MethodImplOptions.NoInlining)] public int HookedLater(int number) => number;
            [MethodImpl(MethodImplOptions.NoInlining)] public int HookedBefore(int number) => number;
            [MethodImpl(MethodImplOptions.NoInlining)] public int PatchedBetween(int number) => number;
            [MethodImpl(MethodImplOptions.NoInlining)] public int PatchedLate(int number) => number;
        }

        private delegate int Asked(Sample sample, int number);

        private static void Double(ref int __result) => __result *= 2;
        private static void AddOne(ref int __result) => __result += 1;
        private static int AddHundred(Asked before, Sample sample, int number) => before(sample, number) + 100; // as another mod hooks with MonoMod

        /// <summary>null: all is well.</summary>
        internal static string? Fault(Assembly mod)
        {
            var once = mod.GetType("WolMultiplayer.PatchOnce", true);
            if (!(bool)once.GetProperty("Fits", All)!.GetValue(null, null)!) return "PatchOnce does not know this version of Harmony: joining takes twice as long";
            var harmony = new Harmony("PatchCheck.Once");
            var sample = new Sample();
            var later = new List<Action>();
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(Once), name);
            MethodInfo Method(string name) => AccessTools.Method(typeof(Sample), name);
            void While(Action work) => once.GetMethod("While", All)!.Invoke(null, new object[] { work, (Action<MethodBase, Action>)((_, put) => later.Add(put)) });
            int Light() => (int)once.GetProperty("Light", All)!.GetValue(null, null)!;
            void Both(string name)
            {
                harmony.Patch(Method(name), postfix: Own(nameof(Double)));
                harmony.Patch(Method(name), postfix: Own(nameof(AddOne)));
            }

            var hook = new Hook(Method("HookedBefore"), typeof(Once).GetMethod(nameof(AddHundred), All));
            if (sample.HookedBefore(3) != 103) return "the sample of another mod's hook does not work";
            While(() =>
            {
                Both("Plain");
                Both("HookedLater");
                Both("HookedBefore");
                Both("PatchedBetween");
            });
            if (later.Count != 4) return $"four methods with two patches each are put together {later.Count} times and not 4";
            if (sample.Plain(3) != 3) return "PatchOnce patches a method while it only writes down";
            harmony.Patch(Method("PatchedBetween"), postfix: Own(nameof(Double))); // at once, by somebody else
            if (sample.PatchedBetween(3) != 14) return $"patched at once in between: {sample.PatchedBetween(3)} of 3 and not 14";
            While(() => later.ForEach(put => put())); // as the queue does it
            if (later.Count != 4) return "a method that is put together is written down once more";
            if (sample.Plain(3) != 7) return $"two patches put together once make {sample.Plain(3)} of 3 and not 7";
            if (sample.PatchedBetween(3) != 14) return "a method that was patched in between is put together wrongly";
            if (sample.HookedBefore(3) != 107) return $"with another mod's hook there before: {sample.HookedBefore(3)} of 3 and not 107";
            if (Light() != 3) return $"{Light()} methods were made without copies and not 3";

            // Another mod comes later: its hook acts, ours too, and both can go again.
            using (new Hook(Method("HookedLater"), typeof(Once).GetMethod(nameof(AddHundred), All)))
            {
                if (sample.HookedLater(3) != 107) return $"with another mod's hook that came later: {sample.HookedLater(3)} of 3 and not 107";
                if (Light() != 2) return "a method with another mod's hook has not gone over to Harmony's own way";
            }
            if (sample.HookedLater(3) != 7) return "our patches went with another mod's hook";

            if (LeftBehind(mod, () => harmony.Patch(Method("PatchedLate"), postfix: Own(nameof(Double)))) is string left) return left;
            if (sample.PatchedLate(3) != 6) return "a method that is patched after the session's patches is patched wrongly";

            harmony.Patch(Method("Plain"), postfix: Own(nameof(Double)));
            if (sample.Plain(3) != 14) return $"a third patch makes {sample.Plain(3)} of 3 and not 14";
            hook.Dispose();
            harmony.UnpatchSelf();
            return sample.Plain(3) == 3 && sample.HookedLater(3) == 3 && sample.HookedBefore(3) == 3 && sample.PatchedBetween(3) == 3 && sample.PatchedLate(3) == 3 ? null : "a patch cannot be taken off any more";
        }

        // Some classes of the mod hold on to lists of Harmony and MonoMod, to ask them. Whoever patches a method that the session's patches left alone, a test or another mod, adds to those lists, and nothing-left-behind
        // took that for something that the session had left (host-leaves-tcp 2027-01-01_21-36-22). So each has a row in SessionResidue. Looked at are all classes with a list of that kind: private ones have no better type.
        private static string? LeftBehind(Assembly mod, Action patch)
        {
            var residue = mod.GetType("WolMultiplayer.AutoTest.SessionResidue");
            if (residue == null) { patch(); return null; } // the players' build
            Func<Type, bool> holds = type => Array.Exists(type.GetFields(All), field => field.IsStatic && field.FieldType == typeof(System.Collections.IDictionary));
            var memory = residue.GetMethod("Memory", All)!;
            Dictionary<string, string> Look() => (Dictionary<string, string>)memory.Invoke(null, new object?[] { mod, holds, null, null })!;
            int Hooked() => ((System.Collections.IDictionary)AccessTools.Field(typeof(ILHook), "_Map").GetValue(null)).Count;
            var before = Look();
            int hooked = Hooked();
            patch();
            if (Hooked() != hooked + 1) return "a method that is patched late is not in MonoMod's list: this check looks at nothing";
            var left = (List<string>)residue.GetMethod("Of", All)!.Invoke(null, new object[] { Look(), new[] { before } })!;
            return left.Count == 0 ? null : $"a method that somebody patches later changes what nothing-left-behind looks at, give it a row in SessionResidue.Harmless: {string.Join("; ", left.ToArray())}";
        }
    }
}
