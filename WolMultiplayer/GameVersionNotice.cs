using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// The host reads when a guest's game itself is of another version: rooms and enemies may then differ. Only a warning, and only
    /// if both versions are known. It is the number that the game's own code puts on the title screen, so it is equal in equal games.
    /// </summary>
    [ModFeature]
    internal static class GameVersionNotice
    {
        private static void OnPeerJoined(int slot)
        {
            if (!NetManager.IsHost) return;
            string? text = Handshake.OtherGameText(PlayerNames.Of(slot), NetManager.GameVersionOf(slot), NetManager.GameVersion);
            if (text == null) return;
            Plugin.Log.LogWarning($"[Net] Slot {slot} plays version '{ThrottledLog.Printable(NetManager.GameVersionOf(slot))}' of the game, this is '{NetManager.GameVersion}'");
            GameUI.BroadcastNoticeMessage(text);
        }
    }
}
