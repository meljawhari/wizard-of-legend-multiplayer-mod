using HarmonyLib;

namespace WolMultiplayer
{
    // The game's own, offline too: a wind rogue lights its outline as its Blast Dash comes to a stop, and only the end of the wind-up after that puts it out. Its state says that it uses no
    // such effect, so its exit does not either, and a blow in between left the rogue lit for good (playthrough-hard 2026-12-30_14-26-02, 843.6 s).
    // A guest's copy enters and leaves the state by the same methods of the game, so this covers it as well: nothing is sent.
    // The other three that light one put it out as they end (SkillState, BossSkillState, StealthState).
    [ModFeature]
    internal static class DashGlow
    {
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(WindRogue.WindRogueBlastDashState), nameof(WindRogue.WindRogueBlastDashState.OnExit)), postfix: new HarmonyMethod(typeof(DashGlow), nameof(GoesOut)));

        private static void GoesOut(WindRogue.WindRogueBlastDashState __instance)
        {
            if (__instance.exitQueued && !__instance.windupComplete) __instance.DeactivatePowerUpEffect(false);
        }
    }
}
