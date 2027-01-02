#if DEBUG
using System.Globalization;
using System.Threading;
using HarmonyLib;
using Rewired;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// What a test run would otherwise take from the PC that it runs on, shut out in one place, before any scenario begins:
    ///   the mouse's place   UnityKeys, SimulatedMouse: it lies outside the window until a scenario moves it
    ///   keys, clicks, wheel the window is switched off for input (TestWindow), Rewired's devices are too
    ///   a real controller   the game gives a new wizard any device that is free: with a gamepad it would aim and step as with a gamepad
    ///   the region          numbers are written as in en-US, as in all runs so far. What the mod itself does with a decimal comma: unit tests
    /// Elsewhere: save, settings and language (SaveSandbox), window size and free disk (the scripts), frame rate (-TargetFps; 0 leaves it to the game).
    /// </summary>
    internal static class OwnWorld
    {
        internal static void Begin(Harmony harmony)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            TestWindow.LeaveMouseAlone(harmony);
            UnityKeys.Apply();
            harmony.Patch(AccessTools.Method(typeof(ChaosInputDevice), nameof(ChaosInputDevice.SetPrimaryController)),
                prefix: new HarmonyMethod(typeof(OwnWorld), nameof(NoRealGamepad)));
        }

        private static void NoRealGamepad(ref Controller __0)
        {
            if (__0 != null && __0.type == ControllerType.Joystick && !SimulatedInput.Owns(__0)) __0 = ReInput.controllers.Keyboard;
        }
    }
}
#endif
