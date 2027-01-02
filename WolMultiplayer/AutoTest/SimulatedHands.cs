#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Does with a simulated controller, or keyboard and mouse, what a scripted input says. So the same steps go the
    /// whole way of a real press: Rewired, the join panel, which device is the own wizard's, who may use Interact,
    /// presses that belong to a menu, the questions that ask every device.
    /// </summary>
    internal sealed class SimulatedHands
    {
        private const float PressSec = 0.08f;
        private const float Slant = 0.38f; // keys know eight directions: from here on the second one is held too
        private static readonly string[] Actions = InputCapture.GameplayActions.Concat(new[] { "Cancel", "Map" }).ToArray();

        private readonly Dictionary<string, float> _until = new Dictionary<string, float>(); // action -> end of its press
        private bool _started;

        /// <summary>True once the devices are plugged in. Asked every frame.</summary>
        internal bool Ready()
        {
            if (_started) return true;
            if (!TitleScreenPatch.IsQuiet || !Rewired.ReInput.isReady) return false;
            SimulatedInput.Start();
            Plugin.Log.LogInfo($"[AUTOTEST] by hand. controller: {SimulatedInput.Pad.Buttons}; keyboard and mouse: {SimulatedInput.Keys.Buttons}");
            return _started = true;
        }

        /// <summary>Every frame. aimAt: where the mouse points in the world, if it matters.</summary>
        internal void Do(InputState wanted, bool keyboard, Vector2? aimAt)
        {
            foreach (string action in wanted.PressedButtons) _until[action] = Time.unscaledTime + PressSec;
            SimulatedInput.Pad.LetGo();
            SimulatedInput.Keys.LetGo();
            var device = keyboard ? SimulatedInput.Keys : SimulatedInput.Pad;
            foreach (string action in Actions)
                if (wanted.HeldButtons.Contains(action) || (_until.TryGetValue(action, out float end) && Time.unscaledTime < end))
                    device.Set(device.ButtonOf(action), true);
            if (keyboard) Walk(wanted.MoveVector);
            else SimulatedInput.Pad.Push(wanted.MoveVector);
            if (aimAt.HasValue && Camera.main != null) SimulatedMouse.MoveTo(Camera.main.WorldToScreenPoint(aimAt.Value));
            SimulatedInput.Tick();
        }

        private static void Walk(Vector2 way)
        {
            if (way.x > Slant) SimulatedInput.Keys.Set("D", true);
            if (way.x < -Slant) SimulatedInput.Keys.Set("A", true);
            if (way.y > Slant) SimulatedInput.Keys.Set("W", true);
            if (way.y < -Slant) SimulatedInput.Keys.Set("S", true);
        }

        internal void LetGo()
        {
            if (!_started) return;
            _until.Clear();
            SimulatedInput.Pad.LetGo();
            SimulatedInput.Keys.LetGo();
            SimulatedInput.Tick();
        }
    }

    /// <summary>
    /// Stands in for UnityEngine.Input where the game or the mod reads the pointer or a key past Rewired: the mouse aim
    /// and the pings. Their own code runs, only the question to Unity is answered from here. In every test run (OwnWorld).
    /// </summary>
    // The scripted input is asked at the end of a frame, for the next one: what it presses then goes down in that one, also for who asks early in it.
    internal static class UnityKeys
    {
        private static readonly Dictionary<KeyCode, KeyPress> _down = new Dictionary<KeyCode, KeyPress>();

        internal static void Set(KeyCode key, bool down)
        {
            if (!down) _down.Remove(key);
            else if (!_down.ContainsKey(key)) _down.Add(key, new KeyPress(Time.frameCount));
        }

        internal static void Apply()
        {
            HoverLine.Pointer = () => SimulatedMouse.Place;
            SettingsMenu.Wheel = () => SimulatedMouse.Wheel;
            var harmony = new Harmony("dev.wol.multiplayer.autotest.ownworld"); // not F4Patches: those go when a scenario ends
            var ours = new HarmonyMethod(typeof(UnityKeys), nameof(AskHere));
            foreach (var method in new[]
            {
                AccessTools.Method(typeof(ChaosInputDevice), nameof(ChaosInputDevice.GetAimVector)),
                AccessTools.PropertyGetter(typeof(ChaosInputDevice), nameof(ChaosInputDevice.GetMouseDist)),
                AccessTools.PropertyGetter(typeof(ChaosInputDevice), nameof(ChaosInputDevice.GetSqMouseDist)),
                AccessTools.Method(typeof(PingEmote), "Tick"),
                AccessTools.Method(typeof(PingEmote), "BeginPress"),
                AccessTools.Method(typeof(PingEmote), "ContinuePress"),
                AccessTools.Method(typeof(PingEmote), "Mark"),
            })
                harmony.Patch(method, transpiler: ours);
        }

        // Also where a method of Input is handed on instead of called.
        private static IEnumerable<CodeInstruction> AskHere(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            var pointer = AccessTools.PropertyGetter(typeof(Input), nameof(Input.mousePosition));
            var pressed = AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) });
            var held = AccessTools.Method(typeof(Input), nameof(Input.GetKey), new[] { typeof(KeyCode) });
            int changed = 0;
            foreach (var instruction in code)
            {
                string? ours = pointer.Equals(instruction.operand) ? nameof(Pointer)
                    : pressed.Equals(instruction.operand) ? nameof(WentDown)
                    : held.Equals(instruction.operand) ? nameof(IsHeld) : null;
                if (ours != null)
                {
                    instruction.operand = AccessTools.Method(typeof(UnityKeys), ours);
                    changed++;
                }
                yield return instruction;
            }
            if (changed == 0) throw new InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} does not ask Unity");
        }

        private static Vector3 Pointer() => SimulatedMouse.Place;
        private static bool WentDown(KeyCode key) => _down.TryGetValue(key, out var press) && press.WentDownIn(Time.frameCount);
        private static bool IsHeld(KeyCode key) => _down.ContainsKey(key);
    }
}
#endif
