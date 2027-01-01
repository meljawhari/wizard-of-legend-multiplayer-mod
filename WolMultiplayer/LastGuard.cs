using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Limited Guard keeps off five blows, each with the two seconds after it. Once the fifth two seconds are over it is gone, unless a blow lands before the relic
    // looks: then it keeps off that one too and lasts two seconds more. Under blows that go on all the time this is a matter of one frame, and each screen looked for
    // itself: the guard was gone on both guests 2 s before the host's (soak-coop-3p 2026-12-29_22-02-08, 1640.5 s). On a guest it now stays until the host's
    // list of relics goes without it (RunRestore), a blow starts it again, or its count says that there is one left (RelicCounts). If no word comes at all it goes by itself (HostsEnd).
    [ModFeature]
    internal static class LastGuard
    {
        private static FieldInfo? _relic, _step;
        private static readonly HostsEnd _end = new HostsEnd(NetManager.MaxSlots);
        private static readonly AccessTools.FieldRef<LimitedGuard, int> Left = AccessTools.FieldRefAccess<LimitedGuard, int>("guardCount");
        private static readonly AccessTools.FieldRef<LimitedGuard, ChaosQuickStopwatch> Lasts = AccessTools.FieldRefAccess<LimitedGuard, ChaosQuickStopwatch>("activeStopwatch");

        private static void Patch(Harmony h)
        {
            var steps = Array.Find(typeof(LimitedGuard).GetNestedTypes(AccessTools.all), type => type.Name.StartsWith("<StartTimers>", StringComparison.Ordinal))
                ?? throw new MissingMethodException(nameof(LimitedGuard), "StartTimers");
            _relic = AccessTools.Field(steps, "$this") ?? throw new MissingFieldException(steps.Name, "$this");
            _step = AccessTools.Field(steps, "$PC") ?? throw new MissingFieldException(steps.Name, "$PC");
            h.Patch(AccessTools.DeclaredMethod(steps, "MoveNext"), prefix: new HarmonyMethod(typeof(LastGuard), nameof(StaysAsOnHost)));
        }

        private static void OnSessionEnd() => _end.Clear();

        /// <summary>It has kept off its last blow: when the host's list goes without it, the player is told, as by the game itself.</summary>
        internal static bool IsUsedUp(Item relic) => relic is LimitedGuard guard && Left(guard) <= 0;

        // The first step starts the two seconds, so it always runs. Afterwards the game asks in every frame, and waiting is one more of those.
        private static bool StaysAsOnHost(object __instance, ref bool __result)
        {
            if (NetManager.IsHost || !NetManager.IsConnected || !RunRestore.HostsListCounts) return true;
            var relic = (LimitedGuard)_relic!.GetValue(__instance);
            var wizard = relic.parentPlayer;
            if (wizard == null) return true;
            if ((int)_step!.GetValue(__instance) <= 0 || Left(relic) > 0 || Lasts(relic).IsRunning)
            {
                _end.GoesOn(wizard.playerID);
                return true;
            }
            if (!_end.Waits(wizard.playerID, Time.time)) return true;
            __result = true;
            return false;
        }
    }
}
