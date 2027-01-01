#if DEBUG
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    // Takes the mod's patches out of a running game, for a look at the game as it is without them (memory-growth-bare, alone). They do not come
    // back in this start. Not taken out: those by which the script presses buttons, those that leave the mouse of whoever works at this PC alone
    // (TestWindow), those by which tests know what is in the scene (SceneThings: without them its lists would stand still), and those that keep the
    // real save apart, which have another name.
    internal static class ModPatches
    {
        private static readonly string[] Names = { PluginInfo.GUID, SessionLoadout.HarmonyId };

        internal static IEnumerable<MethodBase> Methods() => Harmony.GetAllPatchedMethods()
            .Where(method => method.DeclaringType != typeof(ChaosInputDevice) && method.DeclaringType != typeof(ChaosMouseCursor) && Ours(method).Any());

        private static IEnumerable<MethodInfo> Ours(MethodBase method) => Harmony.GetPatchInfo(method) is HarmonyLib.Patches all
            ? all.Prefixes.Concat(all.Postfixes).Concat(all.Transpilers).Concat(all.Finalizers).Concat(all.ILManipulators)
                .Where(patch => Names.Contains(patch.owner) && patch.PatchMethod.DeclaringType != typeof(SceneThings)).Select(patch => patch.PatchMethod)
            : Enumerable.Empty<MethodInfo>();

        /// <summary>From how many methods.</summary>
        internal static int TakeOut()
        {
            int count = 0;
            foreach (var method in Methods().ToList())
            {
                foreach (var patch in Ours(method).ToList()) new Harmony(PluginInfo.GUID).Unpatch(method, patch);
                count++;
            }
            PatchMemory.Release();
            return count;
        }
    }
}
#endif
