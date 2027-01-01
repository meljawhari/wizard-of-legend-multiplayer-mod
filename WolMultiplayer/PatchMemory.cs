using System.Collections;
using System.Reflection;
using HarmonyLib;
using HarmonyLib.Public.Patching;

namespace WolMultiplayer
{
    // What Harmony keeps of each patched method and never needs again. For the text of an error it holds on to the method that it has just
    // put together, and with it to the whole assembly that was made for it: 60 to 70 MB with all the mod's patches. The engine looks through
    // all memory in use each time it collects garbage, and the game stands still for that long.
    // Let go after every few parts, not once at the end: what later parts put between those pieces would keep the memory from being used again.
    // In the game's own Mono, without the game: 100 MB with all patches, 84 if let go once at the end, 32 this way. After each single part it is
    // no less, and patching takes half as long again, because what was looked up is looked up anew.
    internal static class PatchMemory
    {
        private static readonly IDictionary? Patchers = AccessTools.Field(typeof(PatchManager), "MethodPatchers")?.GetValue(null) as IDictionary;
        private static readonly FieldInfo? PutTogether = AccessTools.Field(typeof(ManagedMethodPatcher), "hookBody");
        // Names that were looked up, each with what was found. It is filled again as needed.
        private static readonly IDictionary? LookedUp = AccessTools.TypeByName("MonoMod.Utils.ReflectionHelper") is { } helper
            ? AccessTools.Field(helper, "ResolveReflectionCache")?.GetValue(null) as IDictionary : null;

        /// <summary>False with a version of Harmony that is built in another way: then all stays as it is.</summary>
        internal static bool Fits => Patchers != null && PutTogether != null && LookedUp != null;

        /// <summary>Of so many methods. Never throws: it only saves memory, and the mod's start goes on after it.</summary>
        internal static int Release()
        {
            if (!Fits) return 0;
            int released = 0;
            try
            {
                lock (Patchers!) // as Harmony does: another mod may patch on another thread
                    foreach (object patcher in Patchers.Values)
                    {
                        if (!(patcher is ManagedMethodPatcher) || PutTogether!.GetValue(patcher) == null) continue;
                        PutTogether.SetValue(patcher, null);
                        released++;
                    }
                if (released > 0) lock (LookedUp!) LookedUp.Clear();
            }
            catch (System.Exception e)
            {
                Plugin.Log?.LogWarning($"[Patch] The memory of the patches stays for now: {e.Message}");
            }
            return released;
        }

#if DEBUG
        /// <summary>So many methods still have it. -1: this version of Harmony is built in another way.</summary>
        internal static int Kept()
        {
            if (!Fits) return -1;
            int kept = 0;
            lock (Patchers!)
                foreach (object patcher in Patchers.Values)
                    if (patcher is ManagedMethodPatcher && PutTogether!.GetValue(patcher) != null) kept++;
            return kept;
        }
#endif
    }
}
