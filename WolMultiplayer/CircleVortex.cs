using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Circle Strike is out as it begins: its cast makes the vortex in OnEnter, and the game counts it as executed there.
    // A cast that is one too many is undone as long as its vortex runs, also one that has struck: its further hits and its
    // frost nova, which comes at its end, go with it (PlayerStateSync.EndExtraCast). Numbers already shown stay.
    [ModFeature]
    internal static class CircleVortex
    {
        private static readonly AquaVortex?[] _of = new AquaVortex?[NetManager.MaxSlots]; // of the cast that began last
        private static AquaVortex? _made;
        private static FieldInfo _complete = null!;

        private static void Patch(Harmony h)
        {
            _complete = AccessTools.DeclaredField(typeof(AquaVortex), "hitComplete");
            h.Patch(AccessTools.DeclaredMethod(typeof(AquaVortex), "Awake"), postfix: new HarmonyMethod(typeof(CircleVortex), nameof(Awoken)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.CircleStrikeState), "CreateAquaVortex"),
                prefix: new HarmonyMethod(typeof(CircleVortex), nameof(Making)), postfix: new HarmonyMethod(typeof(CircleVortex), nameof(Made)));
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            for (int slot = 0; slot < _of.Length; slot++)
                if (_of[slot] == null) _of[slot] = null; // Unity's null: a vortex that is gone
            if (_made == null) _made = null;
        }

        private static void Awoken(AquaVortex __instance) => _made = __instance;

        private static void Making() => _made = null;

        private static void Made(Player.CircleStrikeState __instance)
        {
            int slot = __instance.parent.playerID;
            if (slot >= 0 && slot < NetManager.MaxSlots) _of[slot] = _made;
        }

        /// <summary>Whether the vortex of this wizard's last Circle Strike is there and has not run out.</summary>
        internal static bool Running(int slot)
        {
            var vortex = _of[slot];
            return vortex != null && !(bool)_complete.GetValue(vortex);
        }

        internal static void End(int slot)
        {
            var vortex = _of[slot];
            if (vortex != null) CastThings.End(vortex);
            _of[slot] = null;
        }
    }
}
