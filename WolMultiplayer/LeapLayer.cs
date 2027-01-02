using HarmonyLib;

namespace WolMultiplayer
{
    // A leap draws its wizard above everything else (sorting layer "UI") until it lands. The original game leaves three arcana without a landing when a blow or death ends
    // them in the air (Earth Rebound, Flame Punch, Vine Jump): the wizard then stood in front of walls and friends until its next leap, on that screen only, because
    // the others were hit a frame sooner or later (moments-versus 2026-12-29_03-12-04, 74.4 s: for a minute). Out of a leap it is drawn as before it, whatever ended it.
    [ModFeature]
    internal static class LeapLayer
    {
        internal const string InTheAir = "UI", OnTheGround = "Actor";

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseJumpState), nameof(Player.BaseJumpState.OnExit)),
            postfix: new HarmonyMethod(typeof(LeapLayer), nameof(Down)));

        private static void Down(Player.BaseJumpState __instance)
        {
            var picture = __instance.parent != null ? __instance.parent.spriteRenderer : null;
            if (picture != null && picture.sortingLayerName == InTheAir) picture.sortingLayerName = OnTheGround;
        }
    }
}
