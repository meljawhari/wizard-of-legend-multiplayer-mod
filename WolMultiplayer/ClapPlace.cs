using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The earth boss's stone hand comes down, and a moment later stones fly from there: the crater, the cracks, the dust, the bang and the circle that warns
    // of them are put where the hand is. The game does that from an event of the hand's animation, and such events come before the frame's picture is put on:
    // the hand still is where the last frame showed it. After a longer frame that was in the middle of its swing, and the crater lay 2.4 units
    // beside the place from which the stones then flew, the circle 2.7 for a frame (playthrough-hard 2026-12-28_07-15-55, 310.8 s, one of 20 claps).
    // The original has this too, but there everybody sees the same. So it is done at the end of the same frame, when the hand is where it struck.
    [ModFeature]
    internal static class ClapPlace
    {
        private static readonly List<EarthClap> _struck = new List<EarthClap>();
        private static System.Action<EarthClap> Impact = null!;
        private static bool _now;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(655, "stone hand", Strike);

        private static void Patch(Harmony h)
        {
            var impact = AccessTools.DeclaredMethod(typeof(EarthClap), "OnImpact");
            h.Patch(impact, prefix: new HarmonyMethod(typeof(ClapPlace), nameof(AtTheEndOfTheFrame)));
            Impact = (System.Action<EarthClap>)System.Delegate.CreateDelegate(typeof(System.Action<EarthClap>), impact);
        }

        private static void OnSceneLoaded(string scene) => _struck.Clear();

        private static bool AtTheEndOfTheFrame(EarthClap __instance)
        {
            if (_now || !NetManager.IsConnected) return true;
            _struck.Add(__instance);
            return false;
        }

        private static void Strike()
        {
            if (_struck.Count == 0) return;
            _now = true;
            try
            {
                for (int i = 0; i < _struck.Count; i++)
                    if (_struck[i] != null) Impact(_struck[i]);
            }
            finally
            {
                _now = false;
                _struck.Clear();
            }
        }
    }
}
