#if DEBUG
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    // The rematch question and the floor summary ask InputController.GetAnyDeviceButton, which
    // reads the hardware and not a wizard's device, so scripted input does not reach them. While
    // Active, a scripted press counts as one on the keyboard there too.
    internal static class ScriptedKeyboard
    {
        internal static bool Active;

        // The direction that is held now, and in the frame before. Set once per frame by MenuDriver.
        private static InputDirection _direction, _before;

        internal static void Point(InputDirection direction)
        {
            _before = _direction;
            _direction = direction;
        }

        internal static void ApplyDirections() =>
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetAnyDeviceDirection)),
                postfix: new HarmonyMethod(typeof(ScriptedKeyboard), nameof(DirectionPostfix)));

        // __1: only in the frame in which it was pressed.
        private static void DirectionPostfix(InputDirection __0, bool __1, ref bool __result)
        {
            if (Active && _direction == __0 && (!__1 || _before != __0)) __result = true;
        }

        internal static void Apply() =>
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetAnyDeviceButton)),
                postfix: new HarmonyMethod(typeof(ScriptedKeyboard), nameof(Postfix)));

        private static void Postfix(string __0, string __1, ref Rewired.Controller __result)
        {
            if (!Active || __result != null) return;
            bool pressed = __0 == "Down" ? InputCapture.ScriptedButtonDown(__1)
                : __0 == "Up" && InputCapture.ScriptedButtonUp(__1);
            if (pressed) __result = Rewired.ReInput.controllers.Keyboard;
        }
    }
}
#endif
