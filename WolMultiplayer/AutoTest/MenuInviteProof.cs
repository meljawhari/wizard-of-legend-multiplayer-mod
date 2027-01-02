#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // menus-invite (1 instance): "Invite Friends" in a game without the Steam Overlay, with LoopbackSteam in Steam's place and
    // made-up friends. Our own list opens: with D-pad, stick, keyboard and mouse every line is reached, a press invites
    // that friend once and nobody else, the pages go round, and Cancel leads back to the line of the lobby.
    // Then friends who come and go while it is open, other resolutions, and what it says when something is wrong.
    internal sealed partial class MenuDevicesProof
    {
        private const ulong FirstFriend = 1000;
        private const int ManyFriends = 19; // three pages
        private const string InviteLine = "Invite Friends";

        private LoopbackSteam? _steam;

        private static bool FriendsOpen => LobbyScreen.Current == LobbyScreen.View.Friends;
        private static Text FriendLine(int at) => MenuDriver.Static<List<Text>>(typeof(LobbyScreen), "_lines")[at];
        private static InviteList.Row[] FriendsShown => SteamInvites.OpenList!.Shown().ToArray();

        private static SteamFriend MadeUpFriend(int number, bool inGame = false, string? name = null) =>
            new SteamFriend { Id = FirstFriend + (ulong)number, Name = name ?? $"Made Up {number:00}", InGame = inGame };

        private IEnumerator Inviting()
        {
            _at = "invite";
            _width = Screen.width;
            _height = Screen.height;
            var steam = _steam = new LoopbackSteam { NoOverlay = true };
            SteamInvites.Fake = steam;
            for (int i = 0; i < ManyFriends; i++) steam.MadeUp.Add(MadeUpFriend(i, i >= ManyFriends - 2));
            // The widest that a name can be, and one with markup.
            steam.MadeUp[ManyFriends - 2] = MadeUpFriend(ManyFriends - 2, true, new string('W', 40));
            steam.MadeUp[ManyFriends - 1] = MadeUpFriend(ManyFriends - 1, true, "<size=90>Big</size>");

            var title = SceneThings.One<TitleScreen>();
            yield return Awaken(title);
            yield return IntoPanel(title, DPad);
            yield return Tap(DPad, "confirm");
            yield return MenuDriver.Until("lobby after Host Game", 10f, () => LobbyScreen.Current == LobbyScreen.View.Lobby);
            yield return LookSec;

            int friend = 2;
            foreach (var way in Ways) yield return ByButtons(way, friend++);
            yield return FriendsByMouse(friend);
            yield return ComingAndGoing();
            yield return InviteShapes();
            yield return WhatGoesWrong();
            yield return Tap(DPad, "cancel");
            yield return To(DPad, "Close Lobby", () => LobbyLine() == "Close Lobby");
            yield return Tap(DPad, "confirm");
            yield return LookSec;
            Check("invite.lobby-closes", NetManager.State == ConnectionState.Idle && !LobbyScreen.IsOpen, "back in the title menu");
        }

        private IEnumerator OpenFriends(Way way)
        {
            yield return To(way, InviteLine, () => LobbyLine() == InviteLine);
            yield return Tap(way, "confirm");
            yield return MenuDriver.Until("our own list of friends", 3f, () => FriendsOpen);
            yield return LookSec;
        }

        private IEnumerator ByButtons(Way way, int number)
        {
            string name = "invite." + way.Name;
            int sent = _steam!.InvitesSent.Count;
            yield return OpenFriends(way);
            var first = FriendsShown;
            Check(name + ".opens-only", _steam.InvitesSent.Count == sent && LobbyAt == 0 && LitLobby() == 1 && _steam.WindowsOpened == 0,
                $"line {LobbyAt}, {_steam.InvitesSent.Count - sent} invites by the press that opened it");
            Check(name + ".order", first.Length == InviteList.PageSize && first[0].InGame && first[1].InGame && first[2].Name == "Made Up 00" && first[3].Name == "Made Up 01",
                string.Join(", ", first.Select(row => row.Name).ToArray()));
            if (way == DPad) Plugin.Log.LogInfo("[AUTOTEST-CAPTURE] label=invite-list");
            yield return WalkAll(name, way, InviteList.PageSize + 2, () => LobbyAt, LitLobby);

            var chosen = first[number];
            yield return To(way, "the friend", () => LobbyAt == number);
            yield return Tap(way, "confirm");
            yield return Tap(way, "confirm"); // at once again: no second invite
            yield return LookSec;
            Check(name + ".invites", _steam.InvitesSent.Count == sent + 1 && _steam.InvitesSent[sent] == chosen.Id
                && FriendLine(number).text.EndsWith("- invited") && LobbyAt == number,
                $"{_steam.InvitesSent.Count - sent} invites, \"{FriendLine(number).text}\"");

            var pages = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                yield return To(way, "More Friends", () => LobbyLine().StartsWith("More Friends"));
                yield return Tap(way, "confirm");
                yield return LookSec;
                pages.Add(FriendsShown.Length);
            }
            Check(name + ".pages", pages[0] == 8 && pages[1] == 3 && pages[2] == 8 && FriendsShown[0].Id == first[0].Id && _steam.InvitesSent.Count == sent + 1,
                string.Join(" ", pages.ConvertAll(count => count.ToString()).ToArray()) + " friends on the next pages");
            yield return Tap(way, "cancel");
            yield return LookSec;
            Check(name + ".one-step-back", LobbyScreen.Current == LobbyScreen.View.Lobby && LobbyLine() == InviteLine && LitLobby() == 1, "at " + LobbyLine());
        }

        private IEnumerator FriendsByMouse(int number)
        {
            int sent = _steam!.InvitesSent.Count;
            yield return ClickOn(LobbyText(InviteLine));
            yield return MenuDriver.Until("our own list by mouse", 3f, () => FriendsOpen);
            var chosen = FriendsShown[number];
            SimulatedMouse.MoveAway(); // it may lie on that very line already, and one that rests takes no focus
            yield return LookSec;
            yield return PointAt(SimulatedMouse.On(FriendLine(number)));
            Check("invite.mouse.hover", LobbyAt == number && LitLobby() == 1, $"line {LobbyAt}");
            SimulatedMouse.Click(PointerEventData.InputButton.Right);
            yield return LookSec;
            _host.None("invite.mouse.right-click", _steam.InvitesSent.Count - sent, 1, "right clicks on a friend invited somebody");
            SimulatedMouse.Click();
            yield return LookSec;
            Check("invite.mouse.invites", _steam.InvitesSent.Count == sent + 1 && _steam.InvitesSent[sent] == chosen.Id, $"\"{FriendLine(number).text}\"");
            yield return ClickOn(FriendLine(InviteList.PageSize));
            Check("invite.mouse.pages", SteamInvites.OpenList!.Page == 2, LobbyLine());
            yield return ClickAndLeave(LobbyText("Back"));
            Check("invite.mouse.back", LobbyScreen.Current == LobbyScreen.View.Lobby, "back in the lobby");
        }

        private IEnumerator ComingAndGoing()
        {
            var all = _steam!.MadeUp.ToArray();
            _steam.MadeUp.RemoveAll(one => one.Id >= FirstFriend + 4);
            yield return OpenFriends(DPad);
            string[] before = FriendsShown.Select(row => row.Name).ToArray();
            yield return To(DPad, "the last friend", () => LobbyAt == 3);
            _steam.MadeUp.RemoveAt(0);
            _steam.MadeUp.Add(MadeUpFriend(50, true, "A Newcomer"));
            int looks = _steam.FriendLooks;
            yield return 5f;
            looks = _steam.FriendLooks - looks;
            var now = FriendsShown;
            Check("invite.live", before.Length == 4 && now.Length == 5 && now.Take(4).Select(row => row.Name).SequenceEqual(before) && !now[0].Online
                && now[4].Name == "A Newcomer" && FriendLine(4).text.EndsWith("- in this game") && LobbyAt == 3, string.Join(", ", now.Select(row => row.Name).ToArray()));
            Check("invite.looks", looks >= 1 && looks <= 3, $"asked Steam {looks} times in 5 s");
            yield return Tap(DPad, "cancel");
            yield return LookSec;
            yield return OpenFriends(DPad);
            Check("invite.sorted-anew", FriendsShown.Length == 4 && FriendsShown[0].Name == "A Newcomer", FriendsShown[0].Name);
            yield return Tap(DPad, "cancel");
            yield return LookSec;
            _steam.MadeUp.Clear();
            _steam.MadeUp.AddRange(all);
        }

        private IEnumerator InviteShapes()
        {
            yield return OpenFriends(DPad);
            foreach (int[] wanted in OtherShapes)
            {
                int[] shape = MenuDriver.ShapeThatFits(wanted[0], wanted[1]);
                yield return Resize(shape[0], shape[1]);
                float room = ((RectTransform)FriendLine(0).transform).rect.width;
                var wide = Enumerable.Range(0, InviteList.PageSize + 2).Select(at => FriendLine(at))
                    .Where(line => LineWidth.Of(line, line.text, line.fontSize) > room - 10f).Select(line => line.text).ToArray();
                string outside = Outside(typeof(LobbyScreen));
                Check($"invite.shape.{shape[0]}x{shape[1]}", outside == "" && wide.Length == 0 && LitLobby() == 1 && FriendLine(0).text.Contains("in this game"),
                    $"{outside} too wide: {string.Join(", ", wide)}");
            }
            yield return Resize(_width, _height);
            yield return Tap(DPad, "cancel");
            yield return LookSec;
        }

        private IEnumerator WhatGoesWrong()
        {
            yield return OpenFriends(DPad);
            int sent = _steam!.InvitesSent.Count;
            yield return To(DPad, "a friend not invited yet", () => LobbyAt == 7);
            _steam.RefuseInvites = true;
            yield return Tap(DPad, "confirm");
            yield return LookSec;
            Check("invite.refused", LobbyScreen.StatusText == InviteList.Refused && !FriendLine(7).text.Contains("invit"), LobbyScreen.StatusText);
            _steam.RefuseInvites = false;
            _steam.Offline = true;
            yield return LookSec;
            Check("invite.not-connected", LobbyScreen.StatusText == InviteList.NotConnected, LobbyScreen.StatusText);
            yield return Tap(DPad, "confirm");
            _host.None("invite.none-sent", _steam.InvitesSent.Count - sent, 2, "presses without Steam or refused by it counted as an invite");
            _steam.Offline = false;
            yield return LookSec;
            Check("invite.lobby-again", LobbyScreen.StatusText == InviteList.OldInvites && _steam.OwnLobbies == 1 && !FriendLine(0).text.Contains("invited"), LobbyScreen.StatusText);
            yield return Tap(DPad, "cancel");
            yield return LookSec;
            _steam.MadeUp.Clear();
            yield return OpenFriends(DPad);
            Check("invite.nobody", LobbyScreen.StatusText == InviteList.NobodyOnline && LobbyLine() == "Back" && LitLobby() == 1, LobbyScreen.StatusText);
        }
    }
}
#endif
