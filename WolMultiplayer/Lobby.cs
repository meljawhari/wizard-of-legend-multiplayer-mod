using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Who is in the session, how far away they are and whether they are ready. The host collects it
    // and tells everyone once a second and on every change (LobbyState). Ready is only a signal
    // between players: the host may start without it. Leaving the title screen takes it back.
    [ModFeature]
    internal static class Lobby
    {
        private const float SendIntervalSec = 1f;

        private static readonly bool[] _ready = new bool[NetManager.MaxSlots]; // host: what the guests said
        private static LobbyList? _fromHost;                                   // guest
        private static bool _ownReady;                                         // guest
        private static bool _atTitle;
        private static float _nextSend;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        internal static bool OwnReady => _ownReady;
        internal static bool HostPlaying => !NetManager.IsHost && _fromHost != null && _fromHost.HostPlaying;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.LobbyState, OnMessage);
            Pump.Add(745, "lobby", () => Tick());
        }

        private static void OnMessage(int sender, byte[] data)
        {
            if (NetManager.IsHost)
            {
                bool ready = LobbyList.ParseReady(data);
                if (_ready[sender] == ready) return;
                _ready[sender] = ready;
                _nextSend = 0f;
            }
            else
            {
                _fromHost = LobbyList.Deserialize(data, NetManager.MaxSlots);
                // The host forgets what a slot said when the guest's coming is noted, and that is after the guest's first messages if the host's game stood still meanwhile (its
                // window being moved). The guest saw "ready", and everybody else "not ready". A list that was on its way as the player pressed makes it say so once more.
                if (_fromHost.SaysOtherwise(NetManager.OwnSlot, _ownReady)) NetManager.SendMsg(MsgType.LobbyState, LobbyList.Ready(_ownReady));
            }
        }

        private static void OnPeerJoined(int slot) { _ready[slot] = false; _nextSend = 0f; }
        private static void OnPeerLeft(int slot) { _ready[slot] = false; _nextSend = 0f; }

        private static void OnSessionEnd()
        {
            Array.Clear(_ready, 0, _ready.Length);
            _fromHost = null;
            _ownReady = false;
        }

        private static void Tick()
        {
            bool atTitle = TitleScreenPatch.IsQuiet;
            if (_atTitle && !atTitle)
            {
                Array.Clear(_ready, 0, _ready.Length);
                SetReady(false);
                _nextSend = 0f;
            }
            _atTitle = atTitle;

            if (!NetManager.IsHost || !NetManager.IsConnected || Time.unscaledTime < _nextSend) return;
            _nextSend = Time.unscaledTime + SendIntervalSec;
            NetManager.SendMsg(MsgType.LobbyState, Collect().Serialize());
        }

        internal static void SetReady(bool ready)
        {
            if (!IsGuest || _ownReady == ready) return;
            _ownReady = ready;
            NetManager.SendMsg(MsgType.LobbyState, LobbyList.Ready(ready));
        }

        /// <summary>Everybody in the session, by slot. Empty on a guest until the host's first message.</summary>
        internal static List<LobbyPlayer> Players()
        {
            if (NetManager.IsHost) return Collect().Players;
            if (_fromHost == null) return new List<LobbyPlayer>();
            var players = new List<LobbyPlayer>(_fromHost.Players);
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Slot != NetManager.OwnSlot) continue;
                LobbyPlayer own = players[i];
                own.Ready = _ownReady; // the player's own press shows at once
                players[i] = own;
            }
            return players;
        }

        private static LobbyList Collect()
        {
            var list = new LobbyList { HostPlaying = !TitleScreenPatch.IsQuiet };
            list.Players.Add(new LobbyPlayer { Slot = 0, RttMs = -1 });
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
            {
                bool here = NetManager.IsSlotConnected(slot);
                if (!here && !Departures.IsAway(slot)) continue;
                list.Players.Add(new LobbyPlayer
                {
                    Slot = (byte)slot, Ready = _ready[slot], Away = !here, RttMs = here ? NetManager.RttOfSlot(slot) : -1,
                });
            }
            return list;
        }
    }
}
