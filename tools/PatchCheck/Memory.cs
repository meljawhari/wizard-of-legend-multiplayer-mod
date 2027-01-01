using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using HarmonyLib.Public.Patching;

namespace WolMultiplayer.PatchCheck
{
    // The mod lets go of what Harmony keeps of each patched method (PatchMemory). It reaches into Harmony for that, so another version of
    // BepInEx can end it without a word. Here a method is really patched, twice, and works before and after.
    internal static class Memory
    {
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private sealed class Sample
        {
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            public int Get(int number) => number;
        }

        private static void Double(ref int __result) => __result *= 2;
        private static void AddOne(ref int __result) => __result += 1;

        /// <summary>null: all is well.</summary>
        internal static string? Fault(Assembly mod)
        {
            var memory = mod.GetType("WolMultiplayer.PatchMemory", true);
            if (!(bool)memory.GetProperty("Fits", All)!.GetValue(null, null)!) return "PatchMemory does not know this version of Harmony: the memory of the patches stays";
            int Release() => (int)memory.GetMethod("Release", All)!.Invoke(null, null)!;

            var harmony = new Harmony("PatchCheck.Memory");
            var get = AccessTools.Method(typeof(Sample), "Get");
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(Memory), name);
            harmony.Patch(get, postfix: Own(nameof(Double)));
            if (Kept() != 1) return $"Harmony keeps {Kept()} methods after one patch and not 1: PatchMemory may not be needed any more";
            // Another mod that patches on another thread changes the list meanwhile, under Harmony's lock.
            int released = 0;
            var waits = new System.Threading.Thread(() => released = Release());
            lock (typeof(PatchManager).GetField("MethodPatchers", All)!.GetValue(null)!)
            {
                waits.Start();
                if (waits.Join(200)) return "PatchMemory does not wait for Harmony's lock";
            }
            waits.Join();
            if (released != 1 || Kept() != 0) return $"PatchMemory left {Kept()} methods";
            if (new Sample().Get(3) != 6) return "a patch is gone with its memory";
            harmony.Patch(get, postfix: Own(nameof(AddOne)));
            if (Release() != 1 || Kept() != 0) return "PatchMemory does not notice a second patch of the same method";
            int both = new Sample().Get(3);
            if (both != 7) return $"two patches make {both} of 3 and not 7";
            harmony.UnpatchSelf();
            return new Sample().Get(3) == 3 ? null : "a patch cannot be taken off any more";
        }

        private static int Kept()
        {
            int kept = 0;
            var body = typeof(ManagedMethodPatcher).GetField("hookBody", All)!;
            foreach (object patcher in ((IDictionary)typeof(PatchManager).GetField("MethodPatchers", All)!.GetValue(null)!).Values)
                if (patcher is ManagedMethodPatcher && body.GetValue(patcher) != null) kept++;
            return kept;
        }
    }
}
