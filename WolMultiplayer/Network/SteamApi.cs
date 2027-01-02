using System;
using System.Collections.Generic;
using HarmonyLib;
using Steamworks;

namespace WolMultiplayer.Network
{
    // The Steamworks.NET that ships inside the game. The game starts Steam, runs its callbacks every
    // frame (SteamManager.Update) and shuts it down; the mod only makes calls in between.
    internal sealed class SteamApi : ISteamApi
    {
        private const int Channel = 7; // the game itself sends no P2P packets

        // Steamworks.NET unregisters a callback when its object is collected.
        private readonly List<object> _callbacks = new List<object>();
        private readonly List<object> _calls = new List<object>();

        public Action<ulong>? JoinRequested { get; set; }
        public Action<ulong, ulong>? InviteReceived { get; set; }
        public Action<ulong>? SessionRequested { get; set; }
        public Action<ulong>? SessionFailed { get; set; }

        // Null until the game has started Steam itself. Reads SteamManager's fields, not its
        // properties: those would create a second manager while the first is missing.
        internal static SteamApi? TryCreate()
        {
            var manager = AccessTools.TypeByName("SteamManager");
            if (manager == null) return null;
            var instance = AccessTools.Field(manager, "s_instance").GetValue(null) as UnityEngine.Object;
            if (instance == null || !(bool)AccessTools.Field(manager, "m_bInitialized").GetValue(instance)) return null;
            return new SteamApi();
        }

        private SteamApi()
        {
            Listen<GameLobbyJoinRequested_t>(e => JoinRequested?.Invoke(e.m_steamIDLobby.m_SteamID));
            // Steam's own windows show the invite as well; this one comes to a game that is running.
            Listen<LobbyInvite_t>(e =>
            {
                if (new CGameID(e.m_ulGameID).AppID() == SteamUtils.GetAppID()) InviteReceived?.Invoke(e.m_ulSteamIDUser, e.m_ulSteamIDLobby);
            });
            Listen<P2PSessionRequest_t>(e => SessionRequested?.Invoke(e.m_steamIDRemote.m_SteamID));
            Listen<P2PSessionConnectFail_t>(e =>
            {
                ThrottledLog.Warn("steam-p2p", $"[Steam] Connection problem: {(EP2PSessionError)e.m_eP2PSessionError}");
                SessionFailed?.Invoke(e.m_steamIDRemote.m_SteamID);
            });
        }

        private void Listen<T>(Action<T> handler) => _callbacks.Add(Callback<T>.Create(e => Guard(() => handler(e))));

        // Steamworks.NET writes exceptions from handlers to a console nobody sees.
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { ThrottledLog.Error("steam-callback", $"[Steam] Callback failed: {e}"); }
        }

        private void Call<T>(SteamAPICall_t call, Action<T, bool> done)
        {
            var result = CallResult<T>.Create();
            _calls.Add(result);
            result.Set(call, (value, failed) => Guard(() =>
            {
                _calls.Remove(result);
                done(value, failed);
            }));
        }

        public ulong Self => SteamUser.GetSteamID().m_SteamID;
        public bool OverlayEnabled => SteamUtils.IsOverlayEnabled();
        public bool Connected => SteamUser.BLoggedOn();

        // Private: only invited friends get in, and it appears in no search.
        public void CreateLobby(int maxMembers, Action<ulong, string> done) =>
            Call<LobbyCreated_t>(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePrivate, maxMembers), (result, failed) =>
            {
                bool ok = !failed && result.m_eResult == EResult.k_EResultOK;
                done(ok ? result.m_ulSteamIDLobby : 0, failed ? "call failed" : result.m_eResult.ToString());
            });

        public void JoinLobby(ulong lobby, Action<string?> done) =>
            Call<LobbyEnter_t>(SteamMatchmaking.JoinLobby(new CSteamID(lobby)), (result, failed) =>
            {
                var answer = (EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
                done(failed ? "call failed"
                    : answer == EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess ? null : answer.ToString());
            });

        public void LeaveLobby(ulong lobby) => SteamMatchmaking.LeaveLobby(new CSteamID(lobby));

        public void GetMembers(ulong lobby, ICollection<ulong> into)
        {
            var id = new CSteamID(lobby);
            for (int i = SteamMatchmaking.GetNumLobbyMembers(id) - 1; i >= 0; i--)
                into.Add(SteamMatchmaking.GetLobbyMemberByIndex(id, i).m_SteamID);
        }

        public bool SetLobbyData(ulong lobby, string key, string value) =>
            SteamMatchmaking.SetLobbyData(new CSteamID(lobby), key, value);

        public string GetLobbyData(ulong lobby, string key) =>
            SteamMatchmaking.GetLobbyData(new CSteamID(lobby), key) ?? "";

        public string NameOf(ulong user) => SteamFriends.GetFriendPersonaName(new CSteamID(user)) ?? "";

        public void OpenInviteWindow(ulong lobby) => SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(lobby));

        // Steam keeps the list on this computer: nothing is asked over the network.
        public void GetFriends(ICollection<SteamFriend> into)
        {
            const EFriendFlags friends = EFriendFlags.k_EFriendFlagImmediate; // no requests, no blocked ones
            AppId_t game = SteamUtils.GetAppID();
            for (int i = SteamFriends.GetFriendCount(friends) - 1; i >= 0; i--)
            {
                CSteamID id = SteamFriends.GetFriendByIndex(i, friends);
                if (SteamFriends.GetFriendPersonaState(id) == EPersonaState.k_EPersonaStateOffline) continue;
                into.Add(new SteamFriend
                {
                    Id = id.m_SteamID,
                    Name = SteamFriends.GetFriendPersonaName(id) ?? "",
                    InGame = SteamFriends.GetFriendGamePlayed(id, out FriendGameInfo_t played) && played.m_gameID.AppID() == game,
                });
            }
        }

        public bool InviteUser(ulong lobby, ulong user) =>
            SteamMatchmaking.InviteUserToLobby(new CSteamID(lobby), new CSteamID(user));

        // Reliable without Steam's own delay of up to 200 ms for collecting small packets.
        public bool Send(ulong user, byte[] data, bool reliable) =>
            SteamNetworking.SendP2PPacket(new CSteamID(user), data, (uint)data.Length,
                reliable ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliable, Channel);

        public bool Read(int maxBytes, out ulong from, out byte[] data, out int size)
        {
            from = 0;
            data = new byte[0];
            size = 0;
            if (!SteamNetworking.IsP2PPacketAvailable(out uint waiting, Channel)) return false;
            data = new byte[Math.Min(waiting, (uint)maxBytes)];
            if (!SteamNetworking.ReadP2PPacket(data, (uint)data.Length, out _, out CSteamID sender, Channel)) return false;
            from = sender.m_SteamID;
            size = waiting > int.MaxValue ? int.MaxValue : (int)waiting;
            return true;
        }

        public void AcceptSession(ulong user) => SteamNetworking.AcceptP2PSessionWithUser(new CSteamID(user));
        public void CloseSession(ulong user) => SteamNetworking.CloseP2PSessionWithUser(new CSteamID(user));

        public bool IsOpen(ulong user) =>
            SteamNetworking.GetP2PSessionState(new CSteamID(user), out P2PSessionState_t state) && state.m_bConnectionActive != 0;

        public bool GetSession(ulong user, out int queuedPackets, out bool relayed)
        {
            bool known = SteamNetworking.GetP2PSessionState(new CSteamID(user), out P2PSessionState_t state);
            queuedPackets = known ? state.m_nPacketsQueuedForSend : 0;
            relayed = known && state.m_bUsingRelay != 0;
            return known;
        }
    }
}
