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
            GameUI.pauseMenu.pauseMenuOptions;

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
            ConfirmHandlerUI.SetConfirmStatus(true);
            ConfirmHandlerUI.ConfirmSelected();
        }

        /// <summary>Answers the question about leaving, once, as a player does. If the game goes on all the same, what the menu says of itself then is noted: twice an answer had no effect
        /// (host-quits 2026-12-31_08-33-25 and 2027-01-02_04-48-36), as the question had been taken away (MenuQuestion.cs). Answers given again and again hid that.</summary>
        internal static void ConfirmAndWatch()
        {
            var watch = new GameObject("ConfirmAndWatch").AddComponent<Watch>();
            UnityEngine.Object.DontDestroyOnLoad(watch.gameObject);
            Confirm();
        }

        private static string HowItStands()
        {
            var menu = GameUI.pauseMenu;
            return $"asks {ConfirmHandlerUI.RequestInProgress}, confirmationStatus {ConfirmHandlerUI.confirmationStatus}, optionSelected {ConfirmHandlerUI.optionSelected}, inputReset {ConfirmHandlerUI.inputReset}; "
                + $"menu open {menu.isActiveAndEnabled}, paused {menu.paused}, hasFocus {menu.hasFocus}, currentIndex {menu.currentIndex}, optionClicked {menu.optionClicked}, "
                + $"confirmationRequested {menu.confirmationRequested}, confirmationStatus {menu.confirmationStatus}";
        }

        private sealed class Watch : MonoBehaviour
        {
            private const float TakenSec = 0.5f;
            private float _pressedAt;
            private bool _told;

            private void Awake() => _pressedAt = Time.unscaledTime;

            private void Update()
            {
                if (_told || Time.unscaledTime - _pressedAt < TakenSec) return;
                _told = true;
                Plugin.Log.LogInfo($"[AUTOTEST] note answer-without-effect {HowItStands()}");
            }
        }
    }
}
#endif
