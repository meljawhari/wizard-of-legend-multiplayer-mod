using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Tells those who stay when a friend leaves, comes back or is no longer waited for, or when their game stands still. Not at the
    // title screen: the lobby's list shows it. Departures and StandingStill report what happened.
    [ModFeature]
    internal static class PlayerNotices
    {
        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.PlayerNotice, (sender, data) => Show(PlayerNotice.Deserialize(data, NetManager.MaxSlots)));

        // Host.
        internal static void Tell(PlayerNews news, int slot, int seconds = 0)
        {
            var notice = new PlayerNotice { News = news, Slot = (byte)slot, Seconds = (ushort)seconds };
            NetManager.SendToAllExcept(NetManager.ConnIdOfSlot(slot), MsgType.PlayerNotice, notice.Serialize());
            Show(notice);
        }

        internal static void Show(PlayerNotice notice)
        {
            StandingStill.Heard(notice);
            if (notice.News == PlayerNews.PlaceFree) // no words: that the player left has been said
            {
                ModFeatures.RaisePlaceFreed(notice.Slot);
                return;
            }
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene == "TitleScreen" || scene == "InitialLoad") return;
            GameUI.BroadcastNoticeMessage(notice.Text(PlayerNames.Of(notice.Slot)));
        }
    }
}
