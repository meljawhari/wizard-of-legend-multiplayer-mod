#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Presses buttons like a player: a script of taps and pushes that waits for what the screen does.
    /// It only reads the menus, it never calls them. A script yields null (one frame), seconds, or another script.
    /// </summary>
    internal sealed class MenuDriver
    {
        private const float HeldSec = 0.08f, PushSec = 0.12f, GapSec = 0.3f;

        private readonly Stack<IEnumerator> _open = new Stack<IEnumerator>();
        private string? _press, _hold, _release;
        private Vector2 _move;
        private float _waitUntil;

        /// <summary>Taps and pushes come from the simulated controller; its Start and Tick are the scenario's business.</summary>
        internal bool ByController;

        internal bool Busy => _open.Count > 0;
        /// <summary>Why the last script broke off, or "".</summary>
        internal string Failure { get; private set; } = "";

        internal static void Apply()
        {
            ScriptedKeyboard.Apply();
            ScriptedKeyboard.ApplyDirections();
        }

        internal void Run(IEnumerator script)
        {
            _open.Clear();
            _open.Push(script);
            _press = _hold = _release = null;
            _move = Vector2.zero;
            _waitUntil = 0f;
            Failure = "";
        }

        /// <summary>Once per frame, as the scripted input.</summary>
        internal InputState Poll()
        {
            Advance(Time.unscaledTime);
            var state = new InputState { MoveVector = _move };
            if (_press != null) state.PressedButtons.Add(_press);
            if (_hold != null) state.HeldButtons.Add(_hold);
            if (_release != null) state.ReleasedButtons.Add(_release);
            ScriptedKeyboard.Active = Busy;
            ScriptedKeyboard.Point(Globals.GetInputDirection(_move));
            return state;
        }

        private void Advance(float now)
        {
            if (now < _waitUntil) return;
            try
            {
                while (_open.Count > 0)
                {
                    var top = _open.Peek();
                    if (!top.MoveNext()) { _open.Pop(); continue; }
                    if (top.Current is IEnumerator inner) { _open.Push(inner); continue; }
                    if (top.Current is float sec) _waitUntil = now + sec;
                    return;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[MenuDriver] " + e);
                _open.Clear();
                _press = _hold = _release = null;
                _move = Vector2.zero;
                Failure = e is TimeoutException ? e.Message : e.GetType().Name + ": " + e.Message;
            }
        }

        // -- What a player does --------------------------------------------------------------------

        internal IEnumerator Tap(string button)
        {
            if (ByController)
            {
                string pad = button == "Confirm" ? "A" : button == "Cancel" ? "B" : throw new ArgumentException(button);
                SimulatedInput.Pad.Set(pad, true);
                yield return HeldSec;
                SimulatedInput.Pad.Set(pad, false);
                yield return GapSec;
                yield break;
            }
            _press = _hold = button;
            yield return null;
            _press = null;
            yield return HeldSec;
            _hold = null;
            _release = button;
            yield return null;
            _release = null;
            yield return GapSec;
        }

        internal IEnumerator Push(Vector2 direction)
        {
            if (ByController)
            {
                SimulatedInput.Pad.Push(direction);
                yield return PushSec;
                SimulatedInput.Pad.Push(Vector2.zero);
                yield return GapSec;
                yield break;
            }
            _move = direction;
            yield return PushSec;
            _move = Vector2.zero;
            yield return GapSec;
        }

        internal IEnumerator Walk(Vector2 direction, float sec)
        {
            _move = direction;
            yield return sec;
            _move = Vector2.zero;
            yield return GapSec;
        }

        internal static IEnumerator Until(string what, float limitSec, Func<bool> done)
        {
            float limit = Time.unscaledTime + limitSec;
            while (!done())
            {
                if (Time.unscaledTime > limit) throw new TimeoutException($"{what}: not within {limitSec:F0} s");
                yield return null;
            }
        }

        /// <summary>The same again until it has worked.</summary>
        internal static IEnumerator Repeat(string what, int times, Func<IEnumerator> act, Func<bool> done)
        {
            for (int i = 0; !done(); i++)
            {
                if (i == times) throw new TimeoutException($"{what}: not after {times} tries");
                yield return act();
            }
        }

        // -- Reading the game's private fields -------------------------------------------------------

        internal static T Get<T>(object from, string field)
        {
            var info = AccessTools.Field(from.GetType(), field) ?? throw new MissingFieldException(from.GetType().Name, field);
            object value = info.GetValue(from);
            return value is T typed ? typed : (T)Convert.ChangeType(value, typeof(T));
        }

        internal static T Static<T>(Type type, string field) => (T)AccessTools.Field(type, field).GetValue(null);

        /// <summary>Windows makes no window wider or higher than the screen (an upright one has 1440 pixels). A shape that is too large
        /// gets as large as fits, with the same proportions: these are what the tests of the layout are about.</summary>
        internal static int[] ShapeThatFits(int width, int height)
        {
            const int Border = 40;
            float scale = Mathf.Min(1f, (Display.main.systemWidth - Border) / (float)width, (Display.main.systemHeight - 2 * Border) / (float)height);
            if (scale >= 1f) return new[] { width, height };
            var fits = new[] { (int)(width * scale) / 2 * 2, (int)(height * scale) / 2 * 2 };
            Plugin.Log.LogInfo($"[AUTOTEST] a window of {width}x{height} does not fit on this screen: {fits[0]}x{fits[1]} instead");
            return fits;
        }
    }
}
#endif
