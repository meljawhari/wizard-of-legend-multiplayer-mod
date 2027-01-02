using System;
using System.Collections.Generic;
using System.Globalization;

namespace WolMultiplayer.Network
{
    // The Steam lobby we are in: a private meeting place that says where the game is, and whose
    // members may connect to us. It can outlive a session (see SteamInvites). Main thread only.
    internal sealed class SteamLobby
    {
        // More than can play: someone who dropped out keeps a place here, and must not keep a
        // new friend out. How many play is decided by the join handshake.
        private const int MaxMembers = 8;
        private const int CallTimeoutMs = 20000;
        private const int CloseDelayMs = 2000;
        private const int RejoinIntervalMs = 10000;
        private const int TriesForTheOldOne = 3; // where Steam does not say that it is gone
        private const string Gone = "DoesntExist"; // the end of Steam's name for that answer

        private readonly ISteamApi _api;
        private readonly Func<long> _clock;
        private HashSet<ulong> _members = new HashSet<ulong>();
        private readonly Dictionary<ulong, long> _sessions = new Dictionary<ulong, long>(); // user -> last seen as a member

        // The one call Steam still has to answer. A new number makes a late answer count as stale.
        private int _call;
        private long _callAt;
        private Action<string?>? _done;
        private ulong _wanted; // the lobby being joined
        private long _nextRejoin;

        // A lobby ends with its last member. When Steam's line breaks it takes us out, so a host who was alone has none
        // to go back to, and makes a new one. Who was in the old one may go on with this game: an old list, but of invited friends.
        private JoinTarget? _target; // of our own lobby
        private readonly HashSet<ulong> _kept = new HashSet<ulong>(); // members of the one before, until we leave
        private int _tries;
        private bool _connected = true, _wasInside;

        internal ulong Id { get; private set; }
        internal bool Owned { get; private set; }
        internal bool Busy => _done != null;
        internal ulong Self => _api.Self;
        internal long Now => _clock();

        internal SteamLobby(ISteamApi api, Func<long> clock)
        {
            _api = api;
            _clock = clock;
        }

        internal bool IsMember(ulong user) => _members.Contains(user) || _kept.Contains(user);
        /// <summary>In the lobby as it is now, or playing with us.</summary>
        internal bool IsHere(ulong user) => _members.Contains(user) || IsPlaying != null && IsPlaying(user);
        internal Func<ulong, bool>? IsPlaying; // set by SteamTransport
        /// <summary>We were in it, and Steam has taken us out: invites have to wait.</summary>
        internal bool Lost => Id != 0 && !Inside && _wasInside;
        /// <summary>A new lobby stands for our lost one: no invite to that one works any more.</summary>
        internal Action? Remade;
        /// <summary>False while Steam has taken us out because it lost its own connection.</summary>
        internal bool Inside { get; private set; }

        // Without us in it the list says nothing. The last one stays valid then: a running game does
        // not end because Steam's servers are away for a moment.
        internal void Refresh()
        {
            Inside = false;
            if (Id == 0) return;
            var members = new HashSet<ulong>();
            _api.GetMembers(Id, members);
            Inside = members.Contains(_api.Self);
            if (!Inside) return;
            _members = members;
            _wasInside = true;
            _tries = 0;
        }

        /// <summary>Every frame.</summary>
        internal void Tick()
        {
            long now = Now;
            Refresh();
            if (Busy && now - _callAt > CallTimeoutMs) End(_call, "no answer from Steam");
            bool connected = _api.Connected;
            if (connected && !_connected) _nextRejoin = now; // it is back: at once
            _connected = connected;
            if (Id != 0 && !Inside && !Busy && connected && now >= _nextRejoin)
                GoBack();
            if (_sessions.Count == 0) return;

            // Steam keeps a connection open after its user left the lobby. The delay lets our last
            // packets out.
            foreach (ulong user in new List<ulong>(_sessions.Keys))
            {
                if (IsMember(user)) _sessions[user] = now;
                else if (now - _sessions[user] > CloseDelayMs)
                {
                    _sessions.Remove(user);
                    _api.CloseSession(user);
                }
            }
        }

        private void GoBack()
        {
            _tries++;
            Join(Id, failure =>
            {
                // From the end of a try: one that Steam never answers takes longer than that, and a guest whose session is over must find a
                // moment without one to leave (LobbyKeep).
                _nextRejoin = Now + RejoinIntervalMs;
                Plugin.Log.LogInfo($"[Steam] Back into the lobby: {failure ?? "yes"}");
                if (Inside || !Owned || !_api.Connected) return;
                if (_tries >= TriesForTheOldOne || failure != null && failure.EndsWith(Gone, StringComparison.Ordinal)) Remake();
            });
        }

        // Id and Owned stay as they are until the new one is there, so nobody makes another one meanwhile.
        private void Remake()
        {
            int call = Begin(failure => Plugin.Log.LogInfo($"[Steam] New lobby for the lost one: {failure ?? "yes"}"));
            _api.CreateLobby(MaxMembers, (lobby, reason) =>
            {
                if (lobby == 0) { End(call, reason); return; }
                if (call != _call) { _api.LeaveLobby(lobby); return; }
                if (Inside || !Write(lobby, _target!))
                {
                    _api.LeaveLobby(lobby);
                    End(call, Inside ? "not needed, the old one is back" : "lobby data refused");
                    return;
                }
                _api.LeaveLobby(Id); // should Steam let us in after all
                foreach (ulong user in _members) if (user != Self) _kept.Add(user);
                _members.Clear();
                _wasInside = false;
                _tries = 0;
                Enter(lobby, true);
                End(call, null);
                Remade?.Invoke();
            });
        }

        private bool Write(ulong lobby, JoinTarget target) => LobbyData.Write(target, (key, value) => _api.SetLobbyData(lobby, key, value));

        /// <summary>We exchange packets with this member; closes the connection when they are gone.</summary>
        internal void Track(ulong user) => _sessions[user] = Now;

        /// <summary>done gets null, or why it failed. Not called if Leave comes first.</summary>
        internal void Create(JoinTarget target, Action<string?> done)
        {
            Leave();
            _target = target;
            int call = Begin(done);
            _api.CreateLobby(MaxMembers, (lobby, reason) =>
            {
                if (lobby == 0) { End(call, reason); return; }
                if (call != _call) { _api.LeaveLobby(lobby); return; }
                Enter(lobby, true);
                if (!Write(lobby, target))
                {
                    LeaveCurrent();
                    End(call, "lobby data refused");
                    return;
                }
                End(call, null);
            });
        }

        /// <summary>done gets null, or why it failed. Not called if Leave comes first.</summary>
        internal void Join(ulong lobby, Action<string?> done)
        {
            if (lobby != Id) Leave();
            if (Inside) { done(null); return; }
            int call = Begin(done);
            _wanted = lobby;
            _api.JoinLobby(lobby, failure =>
            {
                if (call != _call)
                {
                    if (failure == null && lobby != Id && lobby != _wanted) _api.LeaveLobby(lobby);
                    return;
                }
                if (failure == null) Enter(lobby, lobby == Id && Owned);
                End(call, failure);
            });
        }

        internal void OpenInviteWindow() => _api.OpenInviteWindow(Id);

        /// <summary>Where the game is, or null if the lobby does not say or its host is gone.</summary>
        internal JoinTarget? ReadTarget()
        {
            if (!Inside) return null;
            var target = LobbyData.Read(key => _api.GetLobbyData(Id, key));
            if (target == null || target.Kind != JoinKind.SteamHost) return target;
            return target.SteamId != _api.Self && IsMember(target.SteamId) ? target : null;
        }

        internal void Leave()
        {
            _call++;
            _done = null;
            _wanted = 0;
            LeaveCurrent();
        }

        private void LeaveCurrent()
        {
            if (Id == 0) return;
            ulong lobby = Id;
            Id = 0;
            Owned = Inside = _wasInside = false;
            _tries = 0;
            _target = null;
            _members.Clear();
            _kept.Clear();
            _api.LeaveLobby(lobby);
            Plugin.Log.LogInfo("[Steam] Left the lobby.");
        }

        private void Enter(ulong lobby, bool owned)
        {
            Id = lobby;
            Owned = owned;
            Refresh();
        }

        private int Begin(Action<string?> done)
        {
            _done = done;
            _callAt = Now;
            return ++_call;
        }

        private void End(int call, string? failure)
        {
            if (call != _call) return;
            var done = _done;
            _done = null;
            _wanted = 0;
            _call++;
            done?.Invoke(failure);
        }
    }

    // The join target as lobby data. It names the game's host, never "the owner of the lobby": the
    // owner changes when that player leaves, and a game on a server has no host in the lobby.
    // Someone outside the lobby may be able to read this, so a target's JoinSecret is never written.
    internal static class LobbyData
    {
        private const string Mark = "wolmp", Kind = "kind", SteamId = "steamid", Address = "address", Port = "port";
        private const string SteamHost = "steamhost", Server = "server";
        private const int MaxAddress = 64;

        internal static bool Write(JoinTarget target, Func<string, string, bool> set)
        {
            bool details;
            switch (target.Kind)
            {
                case JoinKind.SteamHost:
                    details = set(SteamId, target.SteamId.ToString(CultureInfo.InvariantCulture)) && set(Kind, SteamHost);
                    break;
                case JoinKind.Server:
                    details = set(Address, target.Address) && set(Port, target.Port.ToString(CultureInfo.InvariantCulture))
                              && set(Kind, Server);
                    break;
                default:
                    return false;
            }
            return details && set(Mark, "1");
        }

        internal static JoinTarget? Read(Func<string, string> get)
        {
            if (get(Mark) != "1") return null;
            string kind = get(Kind);
            if (kind == SteamHost)
                return ulong.TryParse(get(SteamId), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id != 0
                    ? new JoinTarget { Kind = JoinKind.SteamHost, SteamId = id } : null;
            if (kind != Server) return null;
            string address = get(Address);
            return IsAddress(address) && int.TryParse(get(Port), NumberStyles.None, CultureInfo.InvariantCulture, out int port)
                   && port > 0 && port <= ushort.MaxValue
                ? new JoinTarget { Kind = JoinKind.Server, Address = address, Port = port } : null;
        }

        private static bool IsAddress(string text)
        {
            if (text.Length == 0 || text.Length > MaxAddress) return false;
            foreach (char c in text)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '.' || c == '-' || c == ':'))
                    return false;
            return true;
        }
    }
}
