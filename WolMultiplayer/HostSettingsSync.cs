using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Keeps guests on the host's settings: all synced values go to a guest when it joins and to
    // every guest when one of them changes. Passwords and personal settings are never in the
    // message (Settings.BuildHostValues).
    [ModFeature]
    internal static class HostSettingsSync
    {
        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.HostSettings, (_, data) => Settings.ApplyHostValues(data));
            Settings.Changed += OnChanged;
        }

        private static void OnPeerJoined(int slot) =>
            NetManager.SendToSlot(slot, MsgType.HostSettings, Settings.BuildHostValues());

        private static void OnSessionEnd() => Settings.ApplyHostValues(new byte[0]);

        private static void OnChanged(byte id)
        {
            if (!NetManager.IsHost) return;
            foreach (var def in Settings.All)
                if (def.Id == id && def.Synced)
                    NetManager.SendMsg(MsgType.HostSettings, Settings.BuildHostValues());
        }
    }
}
