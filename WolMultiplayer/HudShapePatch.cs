using HarmonyLib;

namespace WolMultiplayer
{
    // -- In a session only the own wizard has a lowerHUD (OwnHud) ----
    //
    // Vanilla Player.Hide()/Show() dereference lowerHUD as their FIRST line;
    // the wizards of the others legitimately have it null (see the
    // hub-4 camera-soundness clause which deliberately does not require it).
    // Any scene transition calls these through LoadLevel ->
    // DisplayLoadingScreen(Hide) and Update-consume(ResetPlayer -> Show):
    // each NREs on such a wizard and aborts mid-load, so queuedLevelName is
    // consumed while Application.LoadLevel never runs — scene stuck forever.
    //
    // Fix at the right abstraction level: for HUD-less wizards run the
    // null-safe subset and SKIP the original; every other wizard takes the
    // untouched vanilla path. Patched DEFERRED (Player static-ctor rule).
    internal static class HudShapePatch
    {
        internal static bool HidePrefix(Player __instance)
        {
            if (__instance.lowerHUD != null) return true;
            var sr = __instance.spriteRenderer; if (sr != null) sr.enabled = false;
            var shadow = __instance.shadowSprite; if (shadow != null) shadow.enabled = false;
            var hud = __instance.hud;
            if (hud != null)
            {
                hud.gameObject.SetActive(value: false);
                hud.ToggleBars(enable: false);
            }
            var light = __instance.playerLight; if (light != null) light.enabled = false;
            if (__instance.playerMarker != null) __instance.playerMarker.Disable();
            if (__instance.overdriveEffects != null) __instance.overdriveEffects.ToggleAura(enable: false);
            var trail = AccessTools.Field(typeof(Player), "spriteTrail").GetValue(__instance) as SpriteTrail;
            if (trail != null) trail.Toggle(enableTrails: false);
            Player.playerHideEventHandlers?.Invoke(__instance); // relics that show something around their wizard
            Plugin.Log.LogInfo($"[HudShape] safe Hide for slot {__instance.playerID} (no lowerHUD)");
            return false;
        }

        internal static bool ShowPrefix(Player __instance)
        {
            if (__instance.lowerHUD != null) return true;
            var sr = __instance.spriteRenderer; if (sr != null) sr.enabled = true;
            var shadow = __instance.shadowSprite; if (shadow != null) shadow.enabled = true;
            var hud = __instance.hud;
            if (hud != null)
            {
                hud.gameObject.SetActive(value: true);
                hud.ToggleBars();
            }
            var light = __instance.playerLight; if (light != null) light.enabled = true;
            if (__instance.playerMarker != null) __instance.playerMarker.Activate();
            Player.playerShowEventHandlers?.Invoke(__instance);
            Plugin.Log.LogInfo($"[HudShape] safe Show for slot {__instance.playerID} (no lowerHUD)");
            return false;
        }

        // The game lets a wizard glow again only if its signature is exactly full. A ready one runs down from there, so after a
        // portal or a Chaos Dash it was ready without the glow, and on one screen only if it was hidden
        // there alone (relics-floors-1 2026-12-28_02-01-40, 56.0 s). Outside of a session the game's rule stays.
        internal static void ShowPostfix(Player __instance)
        {
            if (!Network.NetManager.IsConnected || __instance.overdriveEffects == null || !OwnActionPrediction.HasSignature(__instance)) return;
            __instance.overdriveEffects.ToggleAura();
            var trail = AccessTools.Field(typeof(Player), "spriteTrail").GetValue(__instance) as SpriteTrail;
            if (trail != null) trail.Toggle();
        }
    }
}
