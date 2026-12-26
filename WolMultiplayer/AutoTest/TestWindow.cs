#if DEBUG
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // Tests run while someone is using the PC: never hold their mouse or keyboard focus.
    // It also keeps their real clicks and keys out of the test.
    internal static class TestWindow
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        private const uint NextWindow = 2;
        private const uint NoSizeNoMoveNoActivate = 0x0001 | 0x0002 | 0x0010;
        private static readonly IntPtr Bottom = new IntPtr(1);
        private static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;
        private const int ShowNoActivate = 4;
        private static float _nextCheck;
        private static IntPtr _window;

        // The game confines the cursor again on every mouse movement after an idle spell
        // (ChaosMouseCursor.Show -> Toggle), which drags it into the game window even if it is
        // released in the same frame. So the confining calls must never run.
        internal static void LeaveMouseAlone(Harmony harmony)
        {
            foreach (string method in new[] { "Toggle", "OnApplicationFocus" })
                harmony.Patch(AccessTools.Method(typeof(ChaosMouseCursor), method),
                    prefix: new HarmonyMethod(typeof(TestWindow), nameof(Skip)));
            Plugin.Log.LogInfo("[AUTOTEST] cursor confinement disabled for this test run");
        }

        private static bool Skip() => false;

        // Real key presses and clicks have joined wizards and started levels mid-test.
        // Scripted input does not come from these devices.
        private static void IgnoreRealInput()
        {
            if (Rewired.ReInput.isReady)
                foreach (var controller in Rewired.ReInput.controllers.Controllers)
                    if (controller.enabled) controller.enabled = false;
            var clicks = UnityEngine.EventSystems.EventSystem.current;
            if (clicks != null) clicks.enabled = false;
        }

        internal static void StayInBackground()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.1f;
            IgnoreRealInput();

            uint pid;
            if (_window == IntPtr.Zero)
            {
                for (IntPtr w = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "UnityWndClass", null); w != IntPtr.Zero;
                     w = FindWindowEx(IntPtr.Zero, w, "UnityWndClass", null))
                {
                    GetWindowThreadProcessId(w, out pid);
                    if (pid == OwnPid) _window = w;
                }
            }
            // The harness starts and keeps the game minimized while it loads; screenshots
            // need a real window.
            if (_window != IntPtr.Zero && IsIconic(_window))
            {
                ShowWindow(_window, ShowNoActivate);
                SetWindowPos(_window, Bottom, 0, 0, 0, 0, NoSizeNoMoveNoActivate);
            }

            IntPtr own = GetForegroundWindow();
            GetWindowThreadProcessId(own, out pid);
            if (own == IntPtr.Zero || pid != OwnPid) return;

            var title = new StringBuilder(128);
            for (IntPtr w = GetWindow(own, NextWindow); w != IntPtr.Zero; w = GetWindow(w, NextWindow))
            {
                if (!IsWindowVisible(w) || IsIconic(w)) continue;
                title.Length = 0;
                if (GetWindowText(w, title, title.Capacity) == 0) continue;
                if (title.ToString().StartsWith("Wizard of Legend")) continue;
                SetForegroundWindow(w);
                break;
            }
            SetWindowPos(own, Bottom, 0, 0, 0, 0, NoSizeNoMoveNoActivate);
        }
    }
}
#endif
