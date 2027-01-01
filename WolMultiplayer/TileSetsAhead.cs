using BepInEx.Configuration;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// The game builds the list of what decorates each kind of floor when somebody first asks for it, and stands still for 70 to 90 ms. A floor asks behind its loading screen. But so do two relics
    /// (NoRandomPits, RandomExplosiveBarrels): if no floor had been built yet, the game stood still as a friend put one on (moments-random-fight 2026-12-31_01-03-25, 29.9 s). So it is asked for behind
    /// the first loading screen of a session. Building it rolls no dice and reads nothing of the run; the game keeps it for as long as it runs.
    /// </summary>
    [ModFeature]
    internal static class TileSetsAhead
    {
        private static bool _done;

        private static void Init(ConfigFile cfg) => Pump.Add(995, "tile sets ahead", Tick);

        private static void Tick()
        {
            if (_done || !NetManager.SessionActive || !LoadingScreen.loading) return;
            _done = true;
            int kinds = Decorator.TileSetDecorators.Count;
            Plugin.Log.LogInfo($"[TileSets] The decorations of {kinds} kinds of floor are built.");
        }
    }
}
