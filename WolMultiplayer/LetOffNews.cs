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
            NetManager.Handle(MsgType.LetOff, (from, data) => EnemyStateSync.HearLetOff(data));
            Pump.Add(309, "attacks let off", EnemyStateSync.TellLetOff); // before the stream, by the same time
        }
    }
}
