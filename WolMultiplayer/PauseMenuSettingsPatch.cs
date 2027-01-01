using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Our entries in the pause menu during a multiplayer session: "Multiplayer" above Quit, and a
    // way to the title screen in the tutorial museum.
    // PauseMenuUI.Update acts on the chosen position (0 resume, 1 title, 2 options, 3 quit), so
    // the position of a menu with more entries is translated just before that switch.
    //
    // In the museum the game turns entry 1 into "Skip Tutorial", which loads the hub. Only the host
    // can take the party there, so a guest gets the usual "Title Screen" in its place. The host
    // keeps it and gets "Title Screen" as an entry of its own.
    [HarmonyPatch(typeof(PauseMenuUI))]
    internal static class PauseMenuSettingsPatch
    {
        private static readonly AccessTools.FieldRef<PauseMenuUI, List<Text>> Options =
            AccessTools.FieldRefAccess<PauseMenuUI, List<Text>>("pauseMenuOptions");
        private static readonly AccessTools.FieldRef<PauseMenuUI, int> OptionsCount = Field<int>("optionsCount");
        private static readonly AccessTools.FieldRef<PauseMenuUI, int> CurrentIndex = Field<int>("currentIndex");
        private static readonly AccessTools.FieldRef<PauseMenuUI, bool> OptionClicked = Field<bool>("optionClicked");
        private static readonly AccessTools.FieldRef<PauseMenuUI, bool> HasFocus = Field<bool>("hasFocus");
        internal static readonly AccessTools.FieldRef<PauseMenuUI, OptionsMenu> GameOptions = Field<OptionsMenu>("optionsMenu");
        private static readonly AccessTools.FieldRef<OptionsMenu, ConfigMenu> KeyBindings =
            AccessTools.FieldRefAccess<OptionsMenu, ConfigMenu>("configMenu");

        private static AccessTools.FieldRef<PauseMenuUI, T> Field<T>(string name) =>
            AccessTools.FieldRefAccess<PauseMenuUI, T>(name);

        private static bool _choiceMapped;  // the switch was found, so an extra entry is safe
        private static bool _screenOpen;    // we hold the pause menu's focus
        private static Text? _settings;     // our entries; null when not there
        private static Text? _hostTitle;
        private const string TitleKey = "pauseMenu-titleScreen";
        private static readonly AccessTools.FieldRef<PauseMenuUI, Text> SecondEntry = Field<Text>("titleScreenText");
        private static readonly List<Behaviour> _muted = new List<Behaviour>();
        private static readonly List<EventTrigger> _added = new List<EventTrigger>();
        private static readonly List<HoverLine> _hovers = new List<HoverLine>();

        /// <summary>The frame in which the menu closed last.</summary>
        internal static int ClosedFrame { get; private set; } = -1;

        // Runs on every open and close. The menu outlives the levels, and what belongs into it
        // depends on where it is opened, so our entries are made anew each time.
        [HarmonyPostfix, HarmonyPatch("TogglePause")]
        private static void AfterToggle(PauseMenuUI __instance)
        {
            if (!__instance.paused)
            {
                ClosedFrame = Time.frameCount;
                return;
            }
            var options = Options(__instance);
            RemoveEntries(options);
            if (NetManager.SessionActive && _choiceMapped)
            {
                if (NetManager.IsConnected && !NetManager.IsHost && Globals.IsMuseum)
                    TextManager.AddUIRef(TitleKey, SecondEntry(__instance), true);
                else if (NetManager.IsHost && Globals.IsTutorial)
                    _hostTitle = AddEntry(options, 2, "TitleScreen2", TextManager.GetUIText(TitleKey));
                _settings = AddEntry(options, options.Count - 1, "MultiplayerEntry", "Multiplayer"); // Quit stays last; not the name of the window it opens
                Spread(options);
                // The mouse handlers carry a fixed index, which is wrong from the first new entry on.
                for (int i = 2; i < options.Count; i++) Rewire(__instance, options[i].transform.parent.gameObject, i);
            }
            OptionsCount(__instance) = options.Count;
        }

        // A copy of the entry above it.
        private static Text AddEntry(List<Text> options, int at, string name, string text)
        {
            var above = options[at - 1].transform.parent;
            var row = UnityEngine.Object.Instantiate(above.gameObject, above.parent, false);
            row.name = name;
            row.transform.SetSiblingIndex(options[at].transform.parent.GetSiblingIndex());
            var label = row.transform.Find("Text").GetComponent<Text>();
            label.text = text;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.color = Globals.uiNotSelectedColor;
            options.Insert(at, label);
            return label;
        }

        // The panel has a fixed height: keep the first and last row where the game put them, the rest evenly between.
        private static void Spread(List<Text> options)
        {
            int last = options.Count - 1;
            Vector3 top = options[0].transform.parent.localPosition, bottom = options[last].transform.parent.localPosition;
            for (int i = 1; i < last; i++)
                options[i].transform.parent.localPosition = Vector3.Lerp(top, bottom, (float)i / last);
        }

        // At once and not at the end of the frame: new entries are copied from these rows right after.
        private static void RemoveEntries(List<Text> options)
        {
            if (_settings == null) return; // never without the other one; also when the menu itself is new
            foreach (var trigger in _added) if (trigger != null) UnityEngine.Object.DestroyImmediate(trigger);
            foreach (var hover in _hovers) if (hover != null) UnityEngine.Object.DestroyImmediate(hover);
            _hovers.Clear();
            foreach (var original in _muted) if (original != null) original.enabled = true;
            _added.Clear();
            _muted.Clear();
            foreach (var entry in new[] { _settings, _hostTitle })
            {
                if (entry == null) continue;
                options.Remove(entry);
                UnityEngine.Object.DestroyImmediate(entry.transform.parent.gameObject);
            }
            _settings = _hostTitle = null;
            Spread(options);
        }

        private static void Rewire(PauseMenuUI menu, GameObject row, int index)
        {
            var targets = new List<GameObject>();
            foreach (var behaviour in row.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!(behaviour is EventTrigger) && !(behaviour is Selectable)) continue;
                behaviour.enabled = false;
                _muted.Add(behaviour);
                if (!targets.Contains(behaviour.gameObject)) targets.Add(behaviour.gameObject);
            }
            foreach (var target in targets)
            {
                var trigger = target.AddComponent<EventTrigger>();
                _hovers.Add(HoverLine.Add(target, () =>
                {
                    if (HasFocus(menu) && CurrentIndex(menu) != index) menu.SelectOption(index);
                }));
                var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                click.callback.AddListener(data =>
                {
                    if (((PointerEventData)data).button != PointerEventData.InputButton.Left || !HasFocus(menu)) return;
                    menu.SelectOption(index);
                    menu.OptionWasClicked();
                });
                trigger.triggers.Add(click);
                _added.Add(trigger);
            }
        }

        [HarmonyTranspiler, HarmonyPatch("Update")]
        private static IEnumerable<CodeInstruction> MapChoiceBeforeSwitch(IEnumerable<CodeInstruction> instructions)
        {
            _choiceMapped = false;
            var isTutorial = AccessTools.PropertyGetter(typeof(Globals), nameof(Globals.IsTutorial));
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Switch)
                {
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(PauseMenuSettingsPatch), nameof(MapChoice)));
                    _choiceMapped = true;
                }
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, isTutorial))
                    instruction.operand = AccessTools.Method(typeof(PauseMenuSettingsPatch), nameof(SkipsTutorial));
                yield return instruction;
            }
            if (!_choiceMapped) Plugin.Log.LogError("[Settings] pause menu has changed; no settings entry there.");
        }

        // Entry 1, after "Are you sure?": to the hub, or to the title screen as everywhere else.
        private static bool SkipsTutorial()
        {
            if (!Globals.IsTutorial) return false;
            if (NetManager.IsConnected && !NetManager.IsHost) return false;
            return _hostTitle == null || Options(GameUI.pauseMenu)[CurrentIndex(GameUI.pauseMenu)] != _hostTitle;
        }

        // Position on screen -> the position the game's switch knows. The settings match no case.
        private static int MapChoice(int chosen)
        {
            var menu = GameUI.pauseMenu;
            var options = Options(menu);
            if (_settings == null) return chosen;
            if (options[chosen] == _hostTitle) return 1;
            if (options[chosen] != _settings)
            {
                int position = chosen;
                for (int i = 0; i < chosen; i++)
                    if (options[i] == _settings || options[i] == _hostTitle) position--;
                return position;
            }

            OptionClicked(menu) = false;
            HasFocus(menu) = false;          // the pause menu and the pause key now ignore input
            _screenOpen = true;
            SoundManager.PlayConfirmAudio();
            SettingsMenu.Open(GameController.gameUI.transform, OnScreenClosed);
            return -1;
        }

        private static void OnScreenClosed()
        {
            // The game unpauses when Cancel is let go; this press belongs to the screen, not to that.
            if (Input.GetKeyDown(KeyCode.Escape) || InputController.GetAnyDeviceButtonDown("Cancel") != null)
                GameController.pausePressed = true;
        }

        [HarmonyPrefix, HarmonyPatch("Update")]
        private static bool BeforeUpdate(PauseMenuUI __instance)
        {
            if (LoadingScreen.loading && NetManager.SessionActive)
            {
                TakeFocusBack(); // LoadingScreen.Update closes the menu then
                return false;
            }
            if (!_screenOpen) return true;
            // The PvP rematch prompt must be the only thing reading Confirm and Cancel.
            if (PvpMatchEnd.PromptActive()) SettingsMenu.Close();
            else if (SettingsMenu.IsOpen) return true;

            // Focus comes back a frame after closing, so the closing press is not read twice.
            _screenOpen = false;
            HasFocus(__instance) = true;
            return true;
        }

        // The game closes the pause menu for a level summary and for a load, but not while a screen
        // opened from it (Options, our settings, a question) has the focus. In a single-player game
        // time stands still then, so that never happens.
        internal static void TakeFocusBack()
        {
            var menu = GameUI.pauseMenu;
            if (menu == null || !menu.paused) return;
            if (_screenOpen)
            {
                _screenOpen = false;
                SettingsMenu.Close();
            }
            var options = GameOptions(menu);
            var keys = options != null ? KeyBindings(options) : null;
            if (keys != null && keys.isActive) keys.ExitMenu(false); // or Options would stay locked
            HasFocus(menu) = true;
        }

        [HarmonyPostfix, HarmonyPatch("OnDisable")]
        private static void AfterDisable()
        {
            if (!_screenOpen) return;
            _screenOpen = false;
            SettingsMenu.Close();
        }
    }
}
