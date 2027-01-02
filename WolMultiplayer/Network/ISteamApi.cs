using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Everything the mod asks of Steam. SteamApi is the real one; tests use a stand-in, because one
    // Steam account cannot connect to itself. Main thread only, and callbacks arrive there too.
    // Users and lobbies are plain Steam IDs.
    internal interface ISteamApi
    {
        ulong Self { get; }
        bool OverlayEnabled { get; } // false also in a game that Steam did not start
        bool Connected { get; }      // to Steam's servers

        Action<ulong>? JoinRequested { get; set; }    // the player accepted an invite; arg: lobby
        Action<ulong, ulong>? InviteReceived { get; set; } // a friend invites the player into this game; args: friend, lobby
        Action<ulong>? SessionRequested { get; set; } // a user wants to send us packets; ignoring it refuses

        Action<ulong>? SessionFailed { get; set; }    // packets do not get through to a user; Steam waits up to 20 s before it says so

        void CreateLobby(int maxMembers, Action<ulong, string> done); // args: lobby, or 0 and the reason
        void JoinLobby(ulong lobby, Action<string?> done);            // arg: null, or the reason it failed
        void LeaveLobby(ulong lobby);
        void GetMembers(ulong lobby, ICollection<ulong> into);        // nobody if we are not in it
        bool SetLobbyData(ulong lobby, string key, string value);     // lobby owner only
        string GetLobbyData(ulong lobby, string key);                 // "" if missing
        string NameOf(ulong user);                                    // "" if unknown
        void OpenInviteWindow(ulong lobby);
        void GetFriends(ICollection<SteamFriend> into);               // those who are online
        bool InviteUser(ulong lobby, ulong user);                     // needs no overlay; false: not sent

        // False: refused, too large or too much waiting. Sending to a user also accepts them.
        bool Send(ulong user, byte[] data, bool reliable);
        // Takes the next packet, cut to maxBytes. size is its real length.
        bool Read(int maxBytes, out ulong from, out byte[] data, out int size);
        void AcceptSession(ulong user);
        void CloseSession(ulong user);
        bool IsOpen(ulong user); // Steam has a working connection to them, whatever their game does
        bool GetSession(ulong user, out int queuedPackets, out bool relayed);
    }

    // Steam's limits for one packet.
    internal static class SteamLimits
    {
        internal const int Unreliable = 1200;
        internal const int Reliable = 1024 * 1024;
    }
}
