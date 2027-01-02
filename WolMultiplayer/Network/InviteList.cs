using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    internal struct SteamFriend
    {
        public ulong Id;
        public string Name;
        public bool InGame; // plays this game now
    }

    // The own list of friends to invite, for a game without the Steam Overlay (one that Steam did not start, for
    // example): inviting one by name needs no overlay. One for each session of a host. Main thread only.
    // No name and no Steam ID of a friend may go from here into a log.
    internal sealed class InviteList
    {
        internal const int PageSize = 8;
        private const int LookEveryMs = 2000;
        private const int InsideWithinMs = 10000; // Steam may list us in a lobby a moment after it made it
        private const int AgainAfterMs = 10000; // a second press must not send a friend a second invite

        internal const string NotConnected = "Steam is not connected right now. Try again in a moment.";
        internal const string NoLobby = "Steam could not make an invite. Friends can still join with your address.";
        internal const string LobbyLost = "Steam lost the connection for invites and sets it up again. Friends can still join with your address.";
        internal const string OldInvites = "Steam was away. Invites from before no longer work: invite your friends again.";
        internal const string AwayShort = "Steam is not connected. Invites work again once it is back.";
        internal const string LostShort = "Steam invites are being set up again...";
        internal const string InviteWaits = "Steam is not connected right now. You join your friend as soon as it is back.";
        internal const string InviteNotNow = "Steam is not connected right now. Accept the invite again once it is back.";
        internal const string Refused = "Steam did not send this invite. Try again in a moment.";
        internal const string WentOffline = "This friend is not online any more.";
        internal const string NobodyOnline = "None of your Steam friends is online right now.";
        internal const string ChooseOne = "Choose a friend to invite.\nThey accept the invite in Steam.";
        internal const string Nameless = "Friend without a name";

        internal sealed class Row
        {
            public ulong Id;
            public string Name = "";
            public bool InGame, Online;
        }

        private readonly ISteamApi _api;
        private readonly SteamLobby _lobby;
        private readonly Action<Action<string?>> _makeLobby; // arg of the answer: null, or why it failed
        private readonly Func<string, string> _clean;
        private readonly Action<string> _tell; // for what goes wrong after the list was closed
        private List<Row> _rows = new List<Row>();
        private readonly List<ulong> _waiting = new List<ulong>(); // chosen, and the lobby is not there yet
        private readonly Dictionary<ulong, long> _sent = new Dictionary<ulong, long>();
        private long _nextLook, _giveUpAt;
        private int _page;
        private string? _problem;
        private bool _invited; // somebody may hold an invite to the lobby as it is

        internal bool IsOpen { get; private set; }

        internal InviteList(ISteamApi api, SteamLobby lobby, Action<Action<string?>> makeLobby, Func<string, string> clean,
                            Action<string> tell)
        {
            _api = api;
            _lobby = lobby;
            _makeLobby = makeLobby;
            _clean = clean;
            _tell = tell;
        }

        internal void Open()
        {
            IsOpen = true;
            _page = 0;
            _problem = null;
            Look();
            Sort();
        }

        internal void Close() => IsOpen = false;

        /// <summary>A few times a second while it is shown.</summary>
        internal void Refresh()
        {
            if (_lobby.Now >= _nextLook) Look();
        }

        // A row keeps its place while it is shown, so that nobody is chosen who has just moved under the pointer:
        // who goes offline stays and says so, who comes is added at the end.
        private void Look()
        {
            _nextLook = _lobby.Now + LookEveryMs;
            var online = new List<SteamFriend>();
            if (_api.Connected) _api.GetFriends(online);
            foreach (var row in _rows) row.Online = row.InGame = false;
            var come = new List<Row>();
            foreach (var friend in online)
            {
                var row = _rows.Find(one => one.Id == friend.Id);
                if (row == null) come.Add(row = new Row { Id = friend.Id });
                string name = _clean(friend.Name);
                row.Name = name.Length > 0 ? name : Nameless;
                row.InGame = friend.InGame;
                row.Online = true;
            }
            come.Sort(InOrder);
            _rows.AddRange(come);
        }

        // Only as the list opens and when its first page comes round again.
        private void Sort()
        {
            _rows = _rows.FindAll(row => row.Online);
            _rows.Sort(InOrder);
        }

        private static int InOrder(Row a, Row b)
        {
            if (a.InGame != b.InGame) return a.InGame ? -1 : 1;
            int byName = string.Compare(a.Name, b.Name, StringComparison.InvariantCultureIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        }

        internal int Pages => Math.Max(1, (_rows.Count + PageSize - 1) / PageSize);
        internal int Page => _page + 1;

        internal void NextPage()
        {
            _problem = null;
            _page++;
            if (_page < Pages) return;
            _page = 0;
            Look();
            Sort();
        }

        internal List<Row> Shown() => _rows.GetRange(_page * PageSize, Math.Min(PageSize, _rows.Count - _page * PageSize));

        internal string StateOf(Row row) =>
            _lobby.IsHere(row.Id) ? "joined"
            : _waiting.Contains(row.Id) ? "inviting..."
            : _sent.ContainsKey(row.Id) ? "invited"
            : !row.Online ? "offline"
            : row.InGame ? "in this game" : "";

        internal string Status =>
            !_api.Connected ? NotConnected : _lobby.Lost ? LobbyLost : (IsOver ? null : _problem) ?? (_rows.Count == 0 ? NobodyOnline : ChooseOne);

        // Steam, or the lobby, is back since this was said.
        private bool IsOver => _problem == NotConnected || _problem == LobbyLost && _lobby.Inside;

        /// <summary>Steam's own window was opened: whom the player invites there is not told.</summary>
        internal void WindowOpened() => _invited = true;

        /// <summary>The lobby was lost and another one stands for it (SteamLobby.Remade).</summary>
        internal void OnNewLobby()
        {
            _problem = null;
            if (!_invited) return;
            _invited = false;
            _sent.Clear();
            Fail(OldInvites);
        }

        internal void Invite(Row row)
        {
            _problem = null;
            if (_lobby.IsHere(row.Id) || _waiting.Contains(row.Id)) return;
            if (!_api.Connected) return; // the status says so
            if (!row.Online) { _problem = WentOffline; return; }
            if (_sent.TryGetValue(row.Id, out long at) && _lobby.Now - at < AgainAfterMs) return;
            _waiting.Add(row.Id);
            _giveUpAt = _lobby.Now + InsideWithinMs;
            Send();
        }

        private void Fail(string why)
        {
            _problem = why;
            if (!IsOpen) _tell(why);
        }

        /// <summary>Every frame: sends what was chosen while the lobby was not there yet.</summary>
        internal void Send()
        {
            if (_waiting.Count == 0 || _lobby.Busy) return;
            if (!_lobby.Owned)
            {
                _makeLobby(failure =>
                {
                    _giveUpAt = _lobby.Now + InsideWithinMs;
                    if (failure == null) { Send(); return; }
                    _waiting.Clear();
                    Fail(_api.Connected ? NoLobby : NotConnected);
                });
                return;
            }
            if (!_lobby.Inside)
            {
                if (_api.Connected && _lobby.Now < _giveUpAt) return;
                _waiting.Clear();
                Fail(_api.Connected ? LobbyLost : NotConnected);
                return;
            }
            var chosen = _waiting.ToArray();
            _waiting.Clear();
            int sent = 0;
            foreach (ulong friend in chosen)
            {
                if (!_api.InviteUser(_lobby.Id, friend)) { Fail(Refused); continue; }
                _sent[friend] = _lobby.Now;
                _invited = true;
                sent++;
            }
            Plugin.Log.LogInfo($"[Steam] Invites sent from the own list: {sent} of {chosen.Length}.");
        }
    }
}
