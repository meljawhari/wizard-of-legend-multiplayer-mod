using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Invites that friends have sent to this player, newest first, until one is followed. A game without the Steam
    // Overlay has no other place to accept them. No name and no Steam ID goes from here into a log.
    internal sealed class ReceivedInvites
    {
        internal const int Most = 8;                // what the window has lines for
        private const int FollowedForMs = 10000;    // Steam's word of an invite may come after it was accepted
        private const int SameAgainMs = 30000;      // a friend who presses twice is no second invite
        internal const string Somebody = "A friend";

        internal sealed class Invite
        {
            public ulong From, Lobby;
            public string Name = "";
            public long At;
        }

        private readonly Func<long> _clock;
        private readonly List<Invite> _all = new List<Invite>();
        private ulong _followed;
        private long _followedAt;

        internal ReceivedInvites(Func<long> clock) => _clock = clock;

        internal IList<Invite> All => _all;
        /// <summary>The window with them is wanted.</summary>
        internal bool IsOpen { get; private set; }
        /// <summary>One has come that no window has shown yet.</summary>
        internal bool Unseen { get; private set; }

        /// <summary>False if it says nothing new.</summary>
        internal bool Add(ulong from, ulong lobby, string name)
        {
            long now = _clock();
            if (from == 0 || lobby == 0 || lobby == _followed && now - _followedAt < FollowedForMs) return false;
            // A friend is in one lobby at a time: the newest counts.
            var old = _all.Find(one => one.From == from);
            if (old != null && old.Lobby == lobby && now - old.At < SameAgainMs) return false;
            if (old != null) _all.Remove(old);
            _all.Insert(0, new Invite { From = from, Lobby = lobby, Name = name.Length > 0 ? name : Somebody, At = now });
            if (_all.Count > Most) _all.RemoveAt(Most);
            if (!IsOpen) Unseen = true;
            return true;
        }

        /// <summary>This lobby is being joined, by our window or by Steam's: no invite to it is left.</summary>
        internal void Followed(ulong lobby)
        {
            _followed = lobby;
            _followedAt = _clock();
            _all.RemoveAll(one => one.Lobby == lobby);
            Close();
        }

        internal void Open()
        {
            IsOpen = _all.Count > 0;
            Unseen = false;
        }

        /// <summary>They stay in the menu "Online".</summary>
        internal void Close()
        {
            IsOpen = false;
            if (_all.Count == 0) Unseen = false;
        }

        internal string Status => _all.Count == 1 ? $"{_all[0].Name} invites you to their game." : $"{_all.Count} friends invite you. Choose whom to join.";
        internal string LabelOf(Invite invite) => _all.Count == 1 ? "Join" : invite.Name;
    }
}
