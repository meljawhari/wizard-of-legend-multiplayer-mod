#if DEBUG
using System.Collections;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-steam-start (1 instance): "Set Up Steam Invites". An installation by hand has no such line. As if a mod manager had started
    // the game, each device and the mouse reach it, copy the loader's arguments and nothing else, and go back. In three window
    // shapes the window is on the screen and its steps have room. Once copied, the line is called "Steam Invites Help", also at the next start
    // with the same arguments, and its window says what to do if it was never pasted. With another profile it is to be set up again. The text goes to the test, not into the computer's clipboard.
    internal sealed partial class MenuDevicesProof
    {
        private const string ManagerTarget = "C:\\Mod Manager\\My Profile\\BepInEx\\core\\BepInEx.Preloader.dll";
        private const string WantedLine = "--doorstop-enable true --doorstop-target \"" + ManagerTarget + "\"";
        // With an invite, a window size, and the loader's part twice, as a manager does it when Steam has the line already.
        private static readonly string[] ManagerStart =
        {
            "WizardOfLegend.exe", "--doorstop-enable", "true", "--doorstop-target", ManagerTarget, "-screen-width", "1280",
            "--doorstop-enable", "true", "--doorstop-target", ManagerTarget, "+connect_lobby", "42",
        };

        private static readonly string[] OtherProfile =
        {
            "WizardOfLegend.exe", "--doorstop-enable", "true", "--doorstop-target", "C:\\Mod Manager\\Other Profile\\BepInEx\\core\\BepInEx.Preloader.dll",
        };
        private static string WithLine(string label) => $"Host Game|Join Game|{label}|{SettingsMenu.Title}|Back";

        private static bool StepsOpen => LobbyScreen.Current == LobbyScreen.View.SteamStart;
        private static string PanelLabels => string.Join("|", PanelItems.Select(item => item.Label()).Where(label => label != "").ToArray());

        private IEnumerator SteamStartWindow()
        {
            _at = "steam-start";
            _width = UnityEngine.Screen.width;
            _height = UnityEngine.Screen.height;
            string copied = "";
            int copies = 0;
            SteamStart.Clipboard = text => { copied = text; copies++; };
            var title = SceneThings.One<TitleScreen>();
            yield return Awaken(title);

            SteamStart.StartedWith(new[] { "WizardOfLegend.exe", "-screen-width", "1280" });
            yield return IntoPanel(title, DPad);
            Check("steam-start.by-hand", PanelLabels == $"Host Game|Join Game|{SettingsMenu.Title}|Back", PanelLabels);
            yield return Tap(DPad, "cancel");
            yield return LookSec;

            foreach (var way in Ways)
            {
                string name = "steam-start." + way.Name;
                copied = "";
                SteamStart.Forget();
                SteamStart.StartedWith(ManagerStart);
                yield return IntoPanel(title, way);
                yield return To(way, SteamStart.Label, () => PanelLine() == SteamStart.Label);
                yield return Tap(way, "confirm");
                yield return MenuDriver.Until("the window with the steps", 3f, () => StepsOpen);
                yield return LookSec;
                Check(name + ".opens", LobbyLine() == "Copy" && LitLobby() == 1 && LobbyEntries.Count == 2 && LobbyScreen.StatusText == SteamStart.Steps && copied == "", LobbyLine());
                yield return WalkAll(name, way, 2, () => LobbyAt, LitLobby);
                yield return To(way, "Copy", () => LobbyLine() == "Copy");
                yield return Tap(way, "confirm");
                yield return LookSec;
                Check(name + ".copies", copied == WantedLine && StepsOpen && LobbyLine() == "Copy Again" && LobbyScreen.StatusText == SteamStart.Copied, $"{LobbyLine()}: {copied}");
                yield return Tap(way, "cancel");
                yield return LookSec;
                Check(name + ".back", !LobbyScreen.IsOpen && title.currentMenuIndex == OnlineAt && NetManager.State == ConnectionState.Idle, "back in the title menu");

                // Steam starts the game with the pasted line: the same arguments. A test without the way back would not see who never pasted.
                copied = "";
                SteamStart.StartedWith(ManagerStart);
                yield return IntoPanel(title, way);
                string labels = PanelLabels;
                Check(name + ".nothing-to-do", labels == WithLine("Steam Invites Help"), labels);
                yield return To(way, "Steam Invites Help", () => PanelLine() == "Steam Invites Help");
                yield return Tap(way, "confirm");
                yield return MenuDriver.Until("the window with the help", 3f, () => StepsOpen);
                yield return LookSec;
                Check(name + ".help", LobbyLine() == "Copy Again" && LobbyScreen.StatusText == SteamStart.Again && copied == "", $"{LobbyLine()}: {LobbyScreen.StatusText}");
                yield return Tap(way, "confirm");
                yield return LookSec;
                Check(name + ".copies-again", copied == WantedLine && LobbyScreen.StatusText == SteamStart.Copied, copied);
                yield return Tap(way, "cancel");
                yield return LookSec;
            }

            string kept = SteamStart.Kept;
            Check("steam-start.keeps-no-folder", kept.Length == 8 && kept.All(c => "0123456789ABCDEF".IndexOf(c) >= 0), kept);
            SteamStart.StartedWith(OtherProfile);
            yield return IntoPanel(title, DPad);
            Check("steam-start.other-profile", PanelLabels == WithLine(SteamStart.Label), PanelLabels);
            yield return Tap(DPad, "cancel");
            yield return LookSec;

            foreach (int[] wanted in OtherShapes)
            {
                int[] shape = MenuDriver.ShapeThatFits(wanted[0], wanted[1]);
                UnityEngine.Screen.SetResolution(shape[0], shape[1], false);
                yield return MenuDriver.Until("the other shape", 5f, () => UnityEngine.Screen.width == shape[0] && UnityEngine.Screen.height == shape[1]);
                yield return 1f;
                string name = $"steam-start.{shape[0]}x{shape[1]}";
                int before = copies;
                SteamStart.Forget();
                SteamStart.StartedWith(ManagerStart);
                yield return IntoPanel(title, DPad);
                yield return ClickOn(PanelText(SteamStart.Label));
                yield return MenuDriver.Until("the window by mouse", 3f, () => StepsOpen);
                yield return LookSec;
                string steps = StepsFault();
                yield return ClickOn(LobbyText("Copy"));
                yield return LookSec;
                steps += StepsFault() + Outside(typeof(LobbyScreen));
                Check(name, steps == "" && copies == before + 1 && copied == WantedLine, $"{steps} copied {copies - before} times");
                Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=steam-start-" + shape[0]);
                yield return LookSec;
                yield return ClickAndLeave(LobbyText("Back"));
                Check(name + ".back", !LobbyScreen.IsOpen && title.currentMenuIndex == OnlineAt, "back in the title menu");

                yield return IntoPanel(title, DPad);
                yield return ClickOn(PanelText("Steam Invites Help"));
                yield return MenuDriver.Until("the help by mouse", 3f, () => StepsOpen);
                yield return LookSec;
                string help = StepsFault() + Outside(typeof(LobbyScreen));
                Check(name + ".help", help == "" && LobbyScreen.StatusText == SteamStart.Again && LobbyLine() == "Copy Again", $"{help} {LobbyLine()}");
                Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=steam-help-" + shape[0]);
                yield return LookSec;
                yield return ClickAndLeave(LobbyText("Back"));
            }
            SteamStart.Forget();
            SteamStart.Clipboard = null;
        }

        // "" or what of the steps has no room: each must stay one line, and all of them stand above the line below.
        private static string StepsFault()
        {
            var text = MenuDriver.Static<UnityEngine.UI.Text>(typeof(LobbyScreen), "_status");
            var room = text.rectTransform.rect;
            int lines = text.cachedTextGenerator.lineCount, wanted = text.text.Count(c => c == '\n') + 1;
            return (text.preferredHeight > room.height + 0.5f ? $"the steps need {text.preferredHeight:F0} of {room.height:F0}; " : "") + (lines != wanted ? $"{wanted} steps in {lines} lines; " : "");
        }
    }
}
#endif
