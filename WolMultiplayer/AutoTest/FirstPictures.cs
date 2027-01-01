#if DEBUG
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    /// <summary>What fills the first pictures with a guest: the comparison knows no causes for those before its recording began.</summary>
    internal static class FirstPictures
    {
        private const int Most = 12;
        private static int _seen;

        internal static void Note(IScenarioHost host)
        {
            if (!NetManager.IsConnected || _seen >= Most) return;
            _seen++;
            host.Note("picture-" + _seen, $"{Time.unscaledDeltaTime * 1000f:F0} ms; the mod's stages {Pump.LastRunMs:F0}, most in {Pump.SlowestStage} {Pump.SlowestStageMs:F0}; {Plugin.PatchesLeft} patches left");
        }
    }
}
#endif
