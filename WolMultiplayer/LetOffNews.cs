using BepInEx.Configuration;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The host tells when and where an enemy or a helper let something off that moves its body off (OwnKicks), so that the copy lets off from there too (StrikeHold).
    [ModFeature]
    internal static class LetOffNews
    {
        private static void Init(ConfigFile cfg)
        {
            // Ahead: the place where one died on a fast way comes in one frame with its death, which is shown before the other messages are handed out (spells-versus-water-host 2027-01-01_22-33-27, 211.7 s).
            NetManager.HandleAhead(MsgType.LetOff, (from, data) => EnemyStateSync.HearLetOff(data));
            Pump.Add(309, "attacks let off", EnemyStateSync.TellLetOff); // before the stream, by the same time
        }
    }
}
