#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WolMultiplayer.AutoTest
{
    // menus-lines (1 instance): each line of the title menu opens what it says, "Online" in the middle of them too. With D-pad,
    // stick and keyboard, then by mouse in three shapes of the window, and in another language. The way goes on from the line that
    // one came back to, so a line that is lost on the way back is found. Options, credits and the panel are really opened and left
    // again; the three kinds of game and Exit are only noted as the game begins them.
    // Each look at the menu leaves a picture: title-<language>-<shape>.
    internal sealed partial class MenuDevicesProof
    {
        // The object, the game's word for its text, and what it opens. In the order on the screen.
        private static readonly string[][] TitleMenu =
        {
            new[] { "SinglePlayer", "titleScreen-onePlayer", "one player" },
            new[] { "TwoPlayers", "titleScreen-twoPlayers", "two players" },
            new[] { "Versus", "titleScreen-versus", "versus" },
            new[] { "OnlineMultiplayer", "", "online" },
            new[] { "Options", "titleScreen-options", "options" },
            new[] { "Credits", "titleScreen-credits", "credits" },
            new[] { "Exit", "titleScreen-exit", "exit" },
        };

        private const string Nothing = "nothing";
        private static string _begun = ""; // a game or Exit
        private static int _confirms;      // of the title menu since the press

        private static bool NotesGame(bool __0) { _begun = __0 ? "versus" : "a game"; return false; }
        private static void CountsConfirm(TitleScreen __instance) { if (__instance.currentState == TitleScreen.TitleScreenState.Menu) _confirms++; }
        private static bool NotesExit() { _begun = "exit"; return false; }

        private static Text LineOf(string name) => SceneThings.One<TitleScreen>().transform.Find("TitleMenu/" + name).GetComponent<Text>();

        // By what one sees: the one line that is lit.
        private static string LitLine()
        {
            var lit = TitleMenu.Where(line => LineOf(line[0]).color == Globals.uiSelectedColor).Select(line => line[0]).ToArray();
            return string.Join("+", lit);
        }

        private static string Opened()
        {
            if (_begun != "") return _begun != "a game" ? _begun : GameController.coopOn ? "two players" : "one player";
            if (SceneManager.GetActiveScene().name == EndingSync.CreditsScene) return LoadingScreen.loading ? Nothing : "credits";
            if (!TitleScreenPatch.IsOpen) return Nothing;
            if (PanelOpen) return "online";
            return TitleScreenPatch.InOptions && GameController.optionsMenu.gameObject.activeInHierarchy ? "options" : Nothing;
        }

        private IEnumerator TitleLines()
        {
            _at = "lines";
            _width = Screen.width;
            _height = Screen.height;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(TitleScreen), nameof(TitleScreen.StartGame)), prefix: new HarmonyMethod(typeof(MenuDevicesProof), nameof(NotesGame)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(GameController), nameof(GameController.Quit)), prefix: new HarmonyMethod(typeof(MenuDevicesProof), nameof(NotesExit)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(TitleScreen), nameof(TitleScreen.ConfirmMenuOption)),
                prefix: new HarmonyMethod(typeof(MenuDevicesProof), nameof(CountsConfirm)) { priority = Priority.First });
            _host.Note("handlers", HandlersOf("SinglePlayer") + "; " + HandlersOf("Options"));
            yield return Awaken(SceneThings.One<TitleScreen>());
            foreach (var way in Ways) yield return EachLine(way.Name, way);
            yield return EachShape();

            _at = "lines.language";
            _language = TextManager.currentLanguage;
            var language = (ChaosLang)Enum.Parse(typeof(ChaosLang), NewLanguage);
            var old = SceneThings.One<TitleScreen>();
            TextManager.SetLanguage(language);
            GameUI.dialogManager.InitDialogDicts(language);
            GameController.LoadLevel("TitleScreen");
            yield return MenuDriver.Until("the title screen in the new language", 30f, () => old == null && TitleScreenPatch.IsQuiet);
            yield return Awaken(SceneThings.One<TitleScreen>());
            yield return EachShape();
        }

        private IEnumerator EachShape()
        {
            foreach (var wanted in OtherShapes)
            {
                int[] shape = MenuDriver.ShapeThatFits(wanted[0], wanted[1]);
                yield return Resize(shape[0], shape[1]);
                string name = $"{TextManager.currentLanguage}-{wanted[0]}x{wanted[1]}";
                LookAtLines(name);
                Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=title-" + name);
                yield return 2f;
                if (wanted[0] > 2 * wanted[1]) yield return EdgesOfLines(name); // where they stand closer together
                // What a line opens does not hang on the language: there once is enough, in the last shape.
                if (_language == null || wanted == OtherShapes[OtherShapes.Length - 1]) yield return EachLine(name + ".mouse", null);
            }
        }

        // What of a line hears the mouse. The first line is as the game made it.
        private static string HandlersOf(string line) => line + ": " + string.Join(", ", LineOf(line).GetComponentsInChildren<MonoBehaviour>(true).Select(part =>
            part is UnityEngine.EventSystems.EventTrigger trigger ? "EventTrigger of " + string.Join("+", trigger.triggers.ConvertAll(entry =>
                entry.eventID + (entry.callback.GetPersistentEventCount() > 0 ? " " + entry.callback.GetPersistentMethodName(0) : "")).ToArray())
            : part is Button button ? "Button with " + button.onClick.GetPersistentEventCount() : part.GetType().Name).ToArray());

        // The game hides its pointer after a while without a mouse, and then no line hears of it. Moving a real one shows it again.
        private static void WakePointer()
        {
            GameController.mouseCursor.idleCounter = 0f;
            GameController.mouseCursor.Show();
        }

        // The order, the words, the same letters for all, even steps, and everything on the screen.
        private void LookAtLines(string name)
        {
            var lines = TitleMenu.Select(line => LineOf(line[0])).ToArray();
            string[] words = TitleMenu.Select(line => line[1] == "" ? "Online" : TextManager.GetUIText(line[1])).ToArray();
            var wrong = new List<string>();
            float step = lines[1].transform.localPosition.y - lines[0].transform.localPosition.y;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].gameObject.activeInHierarchy || lines[i].text != words[i]) wrong.Add($"\"{lines[i].text}\" is not \"{words[i]}\"");
                if (lines[i].font != lines[0].font) wrong.Add(words[i] + " in " + lines[i].font.name);
                float off = lines[i].transform.localPosition.y - lines[0].transform.localPosition.y - step * i;
                if (step >= 0f || Mathf.Abs(off) > 0.5f) wrong.Add($"{words[i]} is {off:F1} off its place");
                Vector2 at = SimulatedMouse.On(lines[i]);
                if (at.x < 0f || at.x > Screen.width || at.y < 0f || at.y > Screen.height) wrong.Add($"{words[i]} at {at}");
            }
            _host.None($"lines.{name}.order", wrong.Count, lines.Length, "lines are not as they should be: " + string.Join(", ", words) + " " + string.Join("; ", wrong.ToArray()));
        }

        // Near its upper and its lower edge a line is still the one that the mouse means.
        private IEnumerator EdgesOfLines(string name)
        {
            Vector2 step = SimulatedMouse.On(LineOf(TitleMenu[1][0])) - SimulatedMouse.On(LineOf(TitleMenu[0][0]));
            var wrong = new List<string>();
            int pointed = 0;
            foreach (var line in TitleMenu)
                foreach (float part in new[] { -0.4f, 0.4f })
                {
                    WakePointer();
                    yield return PointAt(SimulatedMouse.On(LineOf(line[0])) + step * part);
                    pointed++;
                    if (LitLine() != line[0]) wrong.Add($"{line[0]}{(part < 0f ? " above" : " below")} leads to {LitLine()}");
                }
            _host.None($"lines.{name}.edges", wrong.Count, pointed, "places lead to another line " + string.Join(", ", wrong.ToArray()));
            SimulatedMouse.MoveAway();
        }

        // Without a way: by mouse.
        private IEnumerator EachLine(string name, Way? way)
        {
            foreach (var line in TitleMenu)
            {
                string wanted = line[0];
                if (way != null) yield return To(way, wanted, () => LitLine() == wanted);
                else
                {
                    WakePointer();
                    yield return PointAt(SimulatedMouse.On(LineOf(wanted)));
                }
                string lit = LitLine();
                _begun = "";
                _confirms = 0;
                GameController.coopOn = false;
                if (way != null) yield return Tap(way, "confirm");
                else
                {
                    SimulatedMouse.Click();
                    SimulatedMouse.MoveAway();
                }
                for (float until = Time.unscaledTime + 10f; Opened() == Nothing && Time.unscaledTime < until;) yield return null;
                yield return LookSec;
                string opened = Opened();
                Check($"lines.{name}.{wanted}", lit == wanted && opened == line[2] && _confirms == 1, $"lit: {lit}, opens: {opened}, confirmed {_confirms} times");
                yield return BackFrom(opened);
                // The credits end at a new title screen.
                string back = opened == "credits" ? TitleMenu[0][0] : wanted;
                Check($"lines.{name}.{wanted}-back", LitLine() == back, "lit: " + LitLine());
            }
        }

        private IEnumerator BackFrom(string opened)
        {
            _begun = "";
            GameController.coopOn = false;
            if (opened == "exit") QuitLog.GoesOn();
            if (opened == "options" || opened == "online")
                yield return MenuDriver.Repeat("back from " + opened, 3, () => Tap(DPad, "cancel"), () => Opened() == Nothing);
            if (opened == "credits")
            {
                yield return MenuDriver.Repeat("back from the credits", 40, () => Tap(DPad, "cancel"),
                    () => SceneManager.GetActiveScene().name != EndingSync.CreditsScene);
                yield return MenuDriver.Until("the title screen after the credits", 30f, () => TitleScreenPatch.IsQuiet);
                yield return Awaken(SceneThings.One<TitleScreen>());
            }
            yield return LookSec;
        }
    }
}
#endif
