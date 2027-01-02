// The own list of Steam friends, for a game without the Steam Overlay. Made-up friends; no Steam call.
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class InviteListTests
    {
        private sealed class Game : IDisposable
        {
            public long Now;
            public readonly LoopbackSteam Steam = new LoopbackSteam { NoOverlay = true };
            public readonly SteamLobby Lobby;
            public readonly InviteList List;
            public readonly List<string> Told = new List<string>();
            public int Lobbies;

            public Game(params string[] friends)
            {
                Lobby = new SteamLobby(Steam, () => Now);
                List = new InviteList(Steam, Lobby, done =>
                {
                    Lobbies++;
                    Lobby.Create(new JoinTarget { Kind = JoinKind.SteamHost, SteamId = Steam.Self }, done);
                }, name => name.Trim('*'), Told.Add);
                foreach (string name in friends) Come(name);
            }

            // "!" in front: plays this game.
            public void Come(string name) => Steam.MadeUp.Add(new SteamFriend
                { Id = 100 + (ulong)Steam.MadeUp.Count, Name = name.TrimStart('!'), InGame = name.StartsWith("!") });

            public void Frame(long ms = 20)
            {
                Now += ms;
                Steam.RunCallbacks();
                Lobby.Tick();
                List.Send();
                if (List.IsOpen) List.Refresh();
            }

            public string Names => string.Join(" ", List.Shown().Select(row => row.Name).ToArray());
            public InviteList.Row Row(string name) => List.Shown().First(row => row.Name == name);
            public string State(string name) => List.StateOf(Row(name));
            public void Dispose() => Steam.Dispose();
        }

        [Test]
        public static void ThoseInThisGameComeFirstThenByName()
        {
            using var game = new Game("dora", "Anton", "!Zoe", "berta", "!Carl", "***");
            game.List.Open();
            T.Equal("Carl Zoe Anton berta dora " + InviteList.Nameless, game.Names, "order");
            T.Equal("in this game", game.State("Zoe"), "state of one who plays");
            T.Equal("", game.State("Anton"), "state of one who is only online");
            T.Equal(InviteList.ChooseOne, game.List.Status, "status");
        }

        [Test]
        public static void TheFirstInviteMakesTheLobbyAndAllChosenMeanwhileGetTheirs()
        {
            using var game = new Game("Anton", "Berta", "Carl");
            game.List.Open();
            T.Equal(0, game.Lobbies, "lobbies by opening the list");
            game.List.Invite(game.Row("Anton"));
            game.List.Invite(game.Row("Anton"));
            game.List.Invite(game.Row("Carl"));
            T.Equal("inviting...", game.State("Carl"), "before Steam has answered");
            game.Frame();
            T.Equal(1, game.Lobbies, "lobbies");
            T.Equal("100 102", string.Join(" ", game.Steam.InvitesSent.Select(id => id.ToString()).ToArray()), "invites sent to");
            T.Equal("invited", game.State("Anton"), "afterwards");
            T.Equal("", game.State("Berta"), "who was not chosen");
        }

        [Test]
        public static void ASecondPressSendsNothingUntilAWhileLater()
        {
            using var game = new Game("Anton");
            game.List.Open();
            game.List.Invite(game.Row("Anton"));
            game.Frame();
            game.List.Invite(game.Row("Anton"));
            game.Frame(5000);
            game.List.Invite(game.Row("Anton"));
            T.Equal(1, game.Steam.InvitesSent.Count, "invites within a few seconds");
            game.Frame(6000);
            game.List.Invite(game.Row("Anton"));
            T.Equal(2, game.Steam.InvitesSent.Count, "invites after a while");
        }

        [Test]
        public static void NobodyMovesWhileTheListIsOpen()
        {
            using var game = new Game("Berta", "Carl", "Dora");
            game.List.Open();
            game.Steam.MadeUp.RemoveAt(0);
            game.Steam.MadeUp.Add(new SteamFriend { Id = 7, Name = "Anton", InGame = true });
            game.Frame(1000);
            T.Equal("Berta Carl Dora", game.Names, "before it looks again");
            game.Frame(1000);
            T.Equal("Berta Carl Dora Anton", game.Names, "the new one at the end");
            T.Equal("offline", game.State("Berta"), "who has gone");
            game.List.Invite(game.Row("Berta"));
            game.Frame();
            T.Equal(InviteList.WentOffline, game.List.Status, "status");
            T.Equal(0, game.Steam.InvitesSent.Count, "invites");
            game.List.Open();
            T.Equal("Anton Carl Dora", game.Names, "opened anew");
        }

        [Test]
        public static void SteamIsAskedOnlyNowAndThen()
        {
            using var game = new Game("Anton");
            game.List.Open();
            for (int i = 0; i < 500; i++) game.Frame();
            T.Check(game.Steam.FriendLooks >= 5 && game.Steam.FriendLooks <= 7, $"asked {game.Steam.FriendLooks} times in 10 s");
            int looks = game.Steam.FriendLooks;
            game.List.Close();
            for (int i = 0; i < 500; i++) game.Frame();
            T.Equal(looks, game.Steam.FriendLooks, "asked once it is closed");
        }

        [Test]
        public static void PagesShowEverybodyOnceAndGoRound()
        {
            using var game = new Game(Enumerable.Range(10, 2 * InviteList.PageSize + 1).Select(i => "F" + i).ToArray());
            game.List.Open();
            T.Equal(3, game.List.Pages, "pages");
            var seen = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                T.Equal(i + 1, game.List.Page, "page");
                seen.AddRange(game.List.Shown().Select(row => row.Name));
                game.List.NextPage();
            }
            T.Equal(2 * InviteList.PageSize + 1, seen.Distinct().Count(), "friends on all pages");
            T.Equal(seen.Count, seen.Distinct().Count(), "each once");
            T.Equal(1, game.List.Page, "and round");
            using var full = new Game(Enumerable.Range(10, InviteList.PageSize).Select(i => "F" + i).ToArray());
            full.List.Open();
            T.Equal(1, full.List.Pages, "a full page needs no second one");
        }

        [Test]
        public static void EachThingThatGoesWrongHasItsSentence()
        {
            using var game = new Game("Anton");
            game.Steam.Offline = true;
            game.List.Open();
            T.Equal(InviteList.NotConnected, game.List.Status, "Steam is away");
            game.Steam.Offline = false;
            game.Frame(2000);
            T.Equal(InviteList.ChooseOne, game.List.Status, "it is back");

            game.Steam.RefuseInvites = true;
            game.List.Invite(game.Row("Anton"));
            game.Frame();
            T.Equal(InviteList.Refused, game.List.Status, "refused");
            T.Equal("", game.State("Anton"), "and not called invited");
            game.Steam.RefuseInvites = false;
            game.List.Invite(game.Row("Anton"));
            T.Equal(InviteList.ChooseOne, game.List.Status, "the next one goes out");
            T.Equal("invited", game.State("Anton"), "and is called so");

            using var nobody = new Game();
            nobody.List.Open();
            T.Equal(InviteList.NobodyOnline, nobody.List.Status, "nobody online");
            T.Equal(0, nobody.List.Shown().Count, "lines");
        }

        [Test]
        public static void ALobbyThatListsUsLateIsWaitedForAndNotForEver()
        {
            using var game = new Game("Anton");
            game.Steam.NoMembers = true;
            game.List.Open();
            game.List.Invite(game.Row("Anton"));
            for (int i = 0; i < 20; i++) game.Frame();
            T.Equal(0, game.Steam.InvitesSent.Count, "invites before we are in it");
            T.Equal("inviting...", game.State("Anton"), "meanwhile");
            game.Steam.NoMembers = false;
            for (int i = 0; i < 3; i++) game.Frame();
            T.Equal(1, game.Steam.InvitesSent.Count, "invites once we are");

            using var never = new Game("Anton");
            never.Steam.NoMembers = true;
            never.List.Open();
            never.List.Invite(never.Row("Anton"));
            for (int i = 0; i < 15; i++) never.Frame(1000);
            T.Equal(InviteList.LobbyLost, never.List.Status, "told in the end");
            T.Equal(0, never.Steam.InvitesSent.Count, "invites");
        }

        [Test]
        public static void AfterALossTheListSaysSoAndThatOldInvitesAreGone()
        {
            using var game = new Game("Anton", "Berta");
            game.Lobby.Remade = game.List.OnNewLobby;
            game.List.Open();
            game.List.Invite(game.Row("Anton"));
            for (int i = 0; i < 3; i++) game.Frame();
            T.Equal("invited", game.State("Anton"), "before");
            game.Steam.Offline = true;
            game.Frame();
            T.Equal(InviteList.NotConnected, game.List.Status, "while Steam is away");
            game.Steam.Offline = false;
            T.Equal(InviteList.LobbyLost, game.List.Status, "it is back, the lobby is not");
            for (int i = 0; i < 5; i++) game.Frame();
            T.Equal(InviteList.OldInvites, game.List.Status, "a new lobby");
            T.Equal("", game.State("Anton"), "the invite from before");
            game.List.Invite(game.Row("Anton"));
            T.Equal("100 100", string.Join(" ", game.Steam.InvitesSent.Select(id => id.ToString()).ToArray()), "at once again, without the wait for a second press");
            T.Equal(InviteList.ChooseOne, game.List.Status, "status after it");
            T.Equal(1, game.Lobbies, "lobbies that the list asked for");

            game.List.Close();
            game.Steam.Offline = true;
            game.Frame();
            game.Steam.Offline = false;
            for (int i = 0; i < 5; i++) game.Frame();
            T.Equal(InviteList.OldInvites, string.Join("|", game.Told.ToArray()), "told beside the closed list");
            game.Steam.Offline = true;
            game.Frame();
            game.Steam.Offline = false;
            for (int i = 0; i < 5; i++) game.Frame();
            T.Equal(1, game.Told.Count, "nothing to say where nobody was invited");
        }

        [Test]
        public static void AFailureAfterTheListWasClosedIsStillTold()
        {
            using var game = new Game("Anton");
            game.List.Open();
            game.List.Invite(game.Row("Anton"));
            game.List.Close();
            game.Steam.Offline = true; // before Steam answers
            game.Frame();
            T.Equal(InviteList.NotConnected, string.Join("|", game.Told.ToArray()), "told");
            T.Equal(0, game.Steam.InvitesSent.Count, "invites");
            T.Equal(1, game.Lobbies, "no second try by itself");
        }
    }
}
