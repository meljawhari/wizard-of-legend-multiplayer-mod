using System;

namespace WolMultiplayer.Network
{
    // A host that friends can reach both by address and through Steam, in the same game. The two
    // never hand out the same connId, so each call finds its transport by the id alone.
    internal sealed class HostTransports : ITransport
    {
        private readonly ITransport _direct;
        private readonly SteamTransport _steam;

        internal HostTransports(ITransport direct, SteamTransport steam)
        {
            _direct = direct;
            _steam = steam;
        }

        private ITransport Of(int connId) => connId >= SteamTransport.FirstConnId ? _steam : _direct;

        public Action<int>? OnPeerConnected
        {
            get => _direct.OnPeerConnected;
            set => _direct.OnPeerConnected = _steam.OnPeerConnected = value;
        }

        public Action<int, bool>? OnPeerDisconnected
        {
            get => _direct.OnPeerDisconnected;
            set => _direct.OnPeerDisconnected = _steam.OnPeerDisconnected = value;
        }

        public Action<string>? OnConnectFailed
        {
            get => _direct.OnConnectFailed;
            set => _direct.OnConnectFailed = _steam.OnConnectFailed = value;
        }

        public Action<int, MsgType, byte[]>? OnMessage
        {
            get => _direct.OnMessage;
            set => _direct.OnMessage = _steam.OnMessage = value;
        }

        public Func<int, bool>? IsJoined
        {
            get => _direct.IsJoined;
            set => _direct.IsJoined = _steam.IsJoined = value;
        }

        public void StartHost(int port, int maxRemotePeers)
        {
            _steam.StartHost(port, maxRemotePeers);
            _direct.StartHost(port, maxRemotePeers);
        }

        public void StartClient(JoinTarget target) => throw new NotSupportedException("only for hosting");

        public void Send(int connId, MsgType type, byte[] data, DeliveryMode delivery) =>
            Of(connId).Send(connId, type, data, delivery);

        public void Broadcast(MsgType type, byte[] data, DeliveryMode delivery)
        {
            _direct.Broadcast(type, data, delivery);
            _steam.Broadcast(type, data, delivery);
        }

        public void Disconnect(int connId) => Of(connId).Disconnect(connId);

        public bool LineIsUp(int connId) => Of(connId).LineIsUp(connId);

        public int ReliableQueueDepth => Math.Max(_direct.ReliableQueueDepth, _steam.ReliableQueueDepth);
        public int UnreliableRoom => Math.Min(_direct.UnreliableRoom, _steam.UnreliableRoom);

        public void Stop()
        {
            _steam.Stop();
            _direct.Stop();
        }
    }
}
