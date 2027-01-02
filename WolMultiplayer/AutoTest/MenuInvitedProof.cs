#if DEBUG
using System.Collections;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-invited (1 instance): friends invite this player, with LoopbackSteam in Steam's place and made-up friends.
    // At the title menu the window opens by itself and a press of that moment does not answer it; Not Now with each device
    // leaves the invite under "Online"; several invites keep their lines; Join of a lobby that is gone says so
    // and takes the invite away. In an own lobby only a line tells of it, and the window comes back at the title menu.
    internal sealed partial class MenuDevicesProof
    {
        private const ulong GoneLobby = 10; // of no account: the stand-in says at once that it is not there
        private const string DeadInvite = "This invite no longer works. Ask your friend for a new one.";

        private static bool InvitesOpen => LobbyScreen.Current == LobbyScreen.View.Invites;
        private static string InvitesLine => PanelItems.Select(item => item.Label()).FirstOrDefault(label => label.StartsWith("Invites (")) ?? "";

        private IEnumerator Invited()
        {
            _at = "invited";
            _width = UnityEngine.Screen.width;
            _height = UnityEngine.Screen.height;
            var steam = _steam = new LoopbackSteam { NoOverlay = true };
            SteamInvites.Fake = steam;
            for (int i = 0; i < 4; i++) steam.MadeUp.Add(MadeUpFriend(i));
            steam.MadeUp.Add(MadeUpFriend(4, true, new string('W', 40)));
            var title = SceneThings.One<TitleScreen>();
            yield return Awaken(title);

            yield return IntoPanel(title, DPad);
            Check("invited.no-line", InvitesLine == "", "without an invite there is no line for it");
            yield return Tap(DPad, "cancel");
            yield return LookSec;

            ulong friend = FirstFriend;
            foreach (var way in Ways)
            {
                string name = "invited." + way.Name;
                steam.BeInvited(friend, GoneLobby + friend - FirstFriend);
                yield return MenuDriver.Until("the window with the invite", 3f, () => InvitesOpen);
                yield return Tap(way, "confirm"); // meant for the title menu
                Check(name + ".opens", InvitesOpen && LobbyLine() == "Join" && LitLobby() == 1 && LobbyScreen.StatusText.StartsWith("Made Up 0"), LobbyScreen.StatusText);
                yield return LookSec;
                yield return WalkAll(name, way, 2, () => LobbyAt, LitLobby);
                yield return Tap(way, "cancel");
                yield return LookSec;
                Check(name + ".not-now", !LobbyScreen.IsOpen && NetManager.State == ConnectionState.Idle, "back in the title menu");
                yield return IntoPanel(title, way);
                Check(name + ".waits", InvitesLine == "Invites (1)", InvitesLine);
                yield return To(way, "the invites", () => PanelLine() == InvitesLine);
                yield return Tap(way, "confirm");
                yield return MenuDriver.Until("the window from the menu", 3f, () => InvitesOpen);
                yield return LookSec;
                yield return LookSec;
                yield return To(way, "Join", () => LobbyLine() == "Join");
                yield return Tap(way, "confirm");
                yield return MenuDriver.Until("the sentence about a lobby that is gone", 10f, () => LobbyScreen.Current == LobbyScreen.View.Message);
                Check(name + ".gone", LobbyScreen.StatusText == DeadInvite && SteamInvites.Received == null, LobbyScreen.StatusText);
                yield return Tap(way, "cancel");
                yield return LookSec;
                friend++;
            }
            yield return Several(title);
            yield return WhileHosting(title);
        }

        // Three friends; another one comes while the first line has the focus. Then the mouse.
        private IEnumerator Several(TitleScreen title)
        {
            for (ulong i = 0; i < 2; i++) _steam!.BeInvited(FirstFriend + i, GoneLobby + 50 + i);
            yield return MenuDriver.Until("the window with two invites", 3f, () => InvitesOpen);
            yield return LookSec;
            yield return LookSec;
            string line = LobbyLine();
            _steam!.BeInvited(FirstFriend + 4, GoneLobby + 54);
            yield return LookSec;
            string outside = Outside(typeof(LobbyScreen));
            Check("invited.several", line == "Made Up 01" && LobbyLine() == line && LobbyAt == 1 && LitLobby() == 1 && LobbyEntries.Count == 4 && outside == ""
                && !GameUI.noticeText.Contains("invites you"), // the window says it already
                $"{LobbyScreen.StatusText} at {LobbyLine()} {outside}");
            Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=invited-several");
            yield return ClickAndLeave(LobbyText("Not Now"));
            Check("invited.mouse.not-now", !LobbyScreen.IsOpen && title.currentMenuIndex == OnlineAt, "back in the title menu");
            yield return IntoPanel(title, DPad);
            yield return ClickOn(PanelText("Invites (3)"));
            yield return MenuDriver.Until("the window by mouse", 3f, () => InvitesOpen);
            yield return LookSec;
            yield return LookSec;
            yield return ClickAndLeave(LobbyText("Made Up 00"));
            yield return MenuDriver.Until("the sentence after a click", 10f, () => LobbyScreen.Current == LobbyScreen.View.Message);
            Check("invited.mouse.joins", LobbyScreen.StatusText == DeadInvite, LobbyScreen.StatusText);
            yield return Tap(DPad, "cancel");
            yield return LookSec;
            yield return IntoPanel(title, DPad);
            Check("invited.others-stay", InvitesLine == "Invites (2)", InvitesLine);
        }

        private IEnumerator WhileHosting(TitleScreen title)
        {
            yield return To(DPad, "Host Game", () => PanelLine() == "Host Game");
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("lobby after Host Game", 10f, () => LobbyScreen.Current == LobbyScreen.View.Lobby);
            _steam!.BeInvited(FirstFriend + 2, GoneLobby + 60);
            yield return 1f;
            Check("invited.hosting", LobbyScreen.Current == LobbyScreen.View.Lobby && NetManager.IsHost && GameUI.noticeText.Contains("The invite waits on the title screen"), GameUI.noticeText);
            yield return To(DPad, "Close Lobby", () => LobbyLine() == "Close Lobby");
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("the window after the lobby", 5f, () => InvitesOpen);
            yield return LookSec;
            Check("invited.after-hosting", LobbyEntries.Count == 4 && NetManager.State == ConnectionState.Idle, $"{LobbyEntries.Count - 1} invites");
        }
    }
}
#endif
