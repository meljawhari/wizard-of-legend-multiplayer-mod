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

        internal bool IsMember(ulong user) => _members.Contains(user);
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
            if (Inside) _members = members;
        }

        /// <summary>Every frame.</summary>
        internal void Tick()
        {
            long now = Now;
            Refresh();
            if (Busy && now - _callAt > CallTimeoutMs) End(_call, "no answer from Steam");
            if (Id != 0 && !Inside && !Busy && now >= _nextRejoin)
            {
                _nextRejoin = now + RejoinIntervalMs;
                Join(Id, failure => Plugin.Log.LogInfo($"[Steam] Back into the lobby: {failure ?? "yes"}"));
            }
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

        /// <summary>We exchange packets with this member; closes the connection when they are gone.</summary>
        internal void Track(ulong user) => _sessions[user] = Now;

        /// <summary>done gets null, or why it failed. Not called if Leave comes first.</summary>
        internal void Create(JoinTarget target, Action<string?> done)
        {
            Leave();
            int call = Begin(done);
            _api.CreateLobby(MaxMembers, (lobby, reason) =>
            {
                if (lobby == 0) { End(call, reason); return; }
                if (call != _call) { _api.LeaveLobby(lobby); return; }
                Enter(lobby, true);
                if (!LobbyData.Write(target, (key, value) => _api.SetLobbyData(lobby, key, value)))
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
            Owned = Inside = false;
            _members.Clear();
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
