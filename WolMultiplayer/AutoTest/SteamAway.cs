#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// A test game never signs in to Steam by itself: no lobby, no callback and no packet can reach it that is meant for the game that the owner of this computer plays.
    /// Installed by SaveSandbox, so only with a scenario set, and also in tools/WithoutMod and tools/BaselineProbe, which share both files.
    ///
    /// Not in its power: WizardOfLegend.exe is wrapped by Valve and speaks to Steam before any code of a mod runs. Steam may count the process as the game all the same.
    /// </summary>
    internal static class SteamAway
    {
        // In the place of the account number in the path of the save.
        private const string Folder = "0/";

        // Not public.
        private static Type Manager => Need(AccessTools.TypeByName("SteamManager"), "SteamManager");

        private static Action<string> _refuse = why => throw new InvalidOperationException(why);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);

        /// <summary>Before the game has loaded anything. Throws if one of the places is not as expected: the caller then ends the game.</summary>
        internal static void Install(Harmony harmony, Action<string> refuse)
        {
            _refuse = refuse;
            // The game's own switch for a start without Steam. Its first value comes from the static constructor, which must not run after this.
            RuntimeHelpers.RunClassConstructor(typeof(InitialLoad).TypeHandle);
            FieldInfo use = Need(AccessTools.Field(typeof(InitialLoad), nameof(InitialLoad.useSteamManager)), "InitialLoad.useSteamManager");
            use.SetValue(null, false);
            Need(AccessTools.Field(typeof(GameDataManager), nameof(GameDataManager.steamIDStr)), "GameDataManager.steamIDStr").SetValue(null, Folder);

            // Both ask SteamManager.Initialized, and the question alone creates a SteamManager. No call to Steam stays in them or in UnlockAchievement.
            harmony.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.Start)), transpiler: new HarmonyMethod(typeof(SteamAway), nameof(EndAtTheQuestion)));
            harmony.Patch(AccessTools.Method(AccessTools.Inner(typeof(AchievementManager), "<Init>c__Iterator0"), "MoveNext"), transpiler: new HarmonyMethod(typeof(SteamAway), nameof(WithoutSteam)));
            harmony.Patch(AccessTools.Method(typeof(AchievementManager), nameof(AchievementManager.UnlockAchievement)), transpiler: new HarmonyMethod(typeof(SteamAway), nameof(WithoutSteam)));
            // Whatever else would sign in ends the game.
            harmony.Patch(AccessTools.Method(AccessTools.TypeByName("SteamManager"), "Awake"), prefix: new HarmonyMethod(typeof(SteamAway), nameof(Stop)));
        }

        private static T Need<T>(T? found, string what) where T : class => found ?? throw new InvalidOperationException(what + " was not found");

        private static bool IsSteam(CodeInstruction c) =>
            c.operand is MethodBase m && (m.DeclaringType == Manager || m.DeclaringType?.Namespace == "Steamworks");

        // GameController.Start: the question is its last deed, and after a "yes" it only listens for Steam's overlay.
        private static IEnumerable<CodeInstruction> EndAtTheQuestion(IEnumerable<CodeInstruction> code)
        {
            var list = code.ToList();
            int at = list.FindIndex(IsSteam);
            if (at < 0 || list.Count - at > 12) throw new InvalidOperationException($"the question for Steam is not at the end: {at} of {list.Count}");
            list[at].opcode = OpCodes.Ret; // labels stay
            list[at].operand = null;
            list.RemoveRange(at + 1, list.Count - at - 1);
            return list;
        }

        // The achievements: whatever is asked of Steam is answered "yes", so that the list is made as in a real start. None is ever sent: SaveSandbox stops them.
        private static IEnumerable<CodeInstruction> WithoutSteam(IEnumerable<CodeInstruction> code)
        {
            int found = 0;
            foreach (var c in code)
            {
                if (!IsSteam(c)) { yield return c; continue; }
                found++;
                var asked = (MethodInfo)c.operand;
                if (!asked.IsStatic || asked.ReturnType != typeof(bool)) throw new InvalidOperationException(asked.Name + " cannot be answered with yes");
                var labels = c.labels;
                foreach (var _ in asked.GetParameters())
                {
                    yield return new CodeInstruction(OpCodes.Pop) { labels = labels };
                    labels = new List<Label>();
                }
                yield return new CodeInstruction(OpCodes.Ldc_I4_1) { labels = labels };
            }
            if (found != 2) throw new InvalidOperationException($"Steam is asked {found} times here, not twice");
        }

        private static bool Stop(MethodBase __originalMethod)
        {
            _refuse($"{__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} would have signed in to Steam");
            return false;
        }

        /// <summary>
        /// Null if this game never signed in to Steam, else what shows that it did. SteamAPI.Init is called by SteamManager.Awake alone, which notes its success in s_EverInialized,
        /// and it brings Steam's overlay into the game at once. That steam_api64.dll lies in memory is no sign-in: putting the patches on compiles methods that
        /// call it, and that loads it. Without Init it has no line to Steam.
        /// </summary>
        internal static string? Fault()
        {
            var there = new List<string>();
            if (!ReferenceEquals(AccessTools.Field(Manager, "s_instance").GetValue(null), null)) there.Add("a SteamManager");
            if ((bool)AccessTools.Field(Manager, "s_EverInialized").GetValue(null)) there.Add("SteamAPI.Init succeeded");
            if (GetModuleHandle("gameoverlayrenderer64.dll") != IntPtr.Zero) there.Add("Steam's overlay");
            return there.Count == 0 ? null : "this game signed in to Steam: " + string.Join(", ", there.ToArray());
        }

        /// <summary>That the look at the libraries sees one that is there: else "none" says nothing.</summary>
        internal static bool LookWorks => GetModuleHandle("kernel32.dll") != IntPtr.Zero;
    }
}
#endif
