#if DEBUG
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Host: the game throws the rooms of the next floor away once and builds them anew, as it does when they do not hang together, and something has broken in the first ones by then
    /// (chest-sync 2026-12-30_20-19-09: three icicles under chests).
    /// </summary>
    internal static class LayoutThrownAway
    {
        private const float TellSec = 0.3f; // so that the word about it goes out before the rooms do
        private static bool _armed, _patched;
        private static float _brokeAt;

        private static string _broke = "";

        /// <summary>What broke in the rooms that were thrown away. Empty: none were, or nothing broke in them.</summary>
        internal static string Broke { get; private set; } = "";

        internal static void Arm()
        {
            Broke = _broke = "";
            _armed = true;
            if (_patched) return;
            _patched = true;
            F4Patches.Harmony.Patch(AccessTools.PropertyGetter(typeof(LayoutGenerator), nameof(LayoutGenerator.ConnectionsExist)), postfix: new HarmonyMethod(typeof(LayoutThrownAway), nameof(DoNotExist)));
        }

        // The game asks in each frame while it builds the rooms.
        private static void DoNotExist(ref bool __result)
        {
            if (!_armed || !__result) return;
            if (_broke != "")
            {
                if (Time.unscaledTime - _brokeAt < TellSec) return;
                Broke = _broke;
                _armed = false;
                __result = false;
                return;
            }
            foreach (var one in SceneThings.All<Destructible>())
            {
                if (one.destroyed || one.fsm == null || one is KnockbackWall || one is Candle || one is TreasureChest || one is ExplosiveBarrel) continue;
                one.Break();
                Vector2 at = one.transform.position;
                _broke = $"{one.name} at ({at.x:F1}, {at.y:F1})";
                _brokeAt = Time.unscaledTime;
                return;
            }
        }
    }
}
#endif
