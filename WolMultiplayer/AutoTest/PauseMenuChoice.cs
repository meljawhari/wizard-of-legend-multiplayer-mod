#if DEBUG
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer.AutoTest
{
    // Opens the pause menu and chooses one entry as a click does, up to the game's "Are you sure?".
    internal sealed class PauseMenuChoice
    {
        private const float OpenSec = 1f;

        private readonly string _entry;
        private readonly string? _picture;
        private float _openedAt = -1f;
        private bool _pictured, _chosen;

        /// <summary>The entry is named by the key of the game's own text, so it is found in every language.</summary>
        internal PauseMenuChoice(string textKey, string? picture = null)
        {
            _entry = TextManager.GetUIText(textKey);
            _picture = picture;
        }

        /// <summary>The entries of the open menu, from top to bottom.</summary>
        internal static string[] Entries() => Texts().ConvertAll(text => text.text).ToArray();

        private static List<Text> Texts() =>
            (List<Text>)AccessTools.Field(typeof(PauseMenuUI), "pauseMenuOptions").GetValue(GameUI.pauseMenu);

        /// <summary>Call it every tick. True once the game asks for the confirmation.</summary>
        internal bool Asked(float now)
        {
            if (_chosen)
            {
                if (ConfirmHandlerUI.RequestInProgress) CoverageProbe.Hit("menu.ConfirmHandlerUI");
                return ConfirmHandlerUI.RequestInProgress;
            }
            if (_openedAt < 0f)
            {
                _openedAt = now;
                GameUI.TogglePause();
            }
            if (now - _openedAt < OpenSec) return false;
            if (_picture != null && !_pictured)
            {
                _pictured = true;
                Picture.Take(_picture);
            }
            if (_picture != null && now - _openedAt < OpenSec + Picture.HoldSec) return false;
            int at = System.Array.IndexOf(Entries(), _entry);
            if (at < 0) return false; // the caller's time limit reports it
            GameUI.pauseMenu.SelectOption(at);
            GameUI.pauseMenu.OptionWasClicked();
            _chosen = true;
            return false;
        }

        internal static void Confirm()
        {
            AccessTools.Method(typeof(ConfirmHandlerUI), "SetConfirmStatus").Invoke(null, new object[] { true });
            AccessTools.Method(typeof(ConfirmHandlerUI), "ConfirmSelected").Invoke(null, null);
        }

        /// <summary>
        /// Answers the question about leaving, and again every AgainSec while the game goes on all the same: once one answer had no effect, and nobody knows why (host-quits
        /// 2026-12-31_08-33-25, 120 pictures a second). Each further one is noted with what the menu says of itself then.
        /// </summary>
        /// <param name="before">Called right before each answer.</param>
        internal static void ConfirmUntilTaken(Action before)
        {
            var presses = new GameObject("ConfirmUntilTaken").AddComponent<Presses>();
            UnityEngine.Object.DontDestroyOnLoad(presses.gameObject);
            presses.Before = before;
            presses.Press();
        }

        private static string HowItStands()
        {
            var menu = Traverse.Create(GameUI.pauseMenu);
            var question = Traverse.Create(typeof(ConfirmHandlerUI));
            string Of(Traverse of, params string[] names) => string.Join(", ", Array.ConvertAll(names, name => $"{name} {of.Field(name).GetValue()}"));
            return $"asks {ConfirmHandlerUI.RequestInProgress}, {Of(question, "confirmationStatus", "optionSelected", "inputReset")}; menu open {GameUI.pauseMenu.isActiveAndEnabled}, "
                + Of(menu, "paused", "hasFocus", "currentIndex", "optionClicked", "confirmationRequested", "confirmationStatus");
        }

        private sealed class Presses : MonoBehaviour
        {
            private const float AgainSec = 0.5f;
            private const int Most = 5; // the runner closes the game after 4 s

            internal Action Before = () => { };
            private float _pressedAt;
            private int _count;

            internal void Press()
            {
                _pressedAt = Time.unscaledTime;
                _count++;
                Before();
                Confirm();
            }

            private void Update()
            {
                if (_count >= Most || Time.unscaledTime - _pressedAt < AgainSec) return;
                Plugin.Log.LogInfo($"[AUTOTEST] note answer-without-effect {_count}: {HowItStands()}");
                Press();
            }
        }
    }
}
#endif
