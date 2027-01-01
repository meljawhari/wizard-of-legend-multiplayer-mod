#if DEBUG
using UnityEngine;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.AutoTest
{
    // The ways in which a wizard comes to wear what it wears: wardrobe, tailor, the hub's merchant, a random build, the mirror, a robe
    // that levels up, joining late, coming back, a ghost that is revived, a new round. The scenario that passes by one says so on every
    // screen, once it is done there. The recordings then hold it by name, and the coverage list asks for each for the host's wizard and
    // for a guest's (coverage/shown-by.tsv; ids Outfit<way>-host and -guest). Whether the screens agree is judged by the signs Colours
    // and ColourSet, for as long as the wizards are there.
    internal static class OutfitWays
    {
        private static readonly int Palette = Shader.PropertyToID("_PaletteIndex");

        internal static void Worn(IScenarioHost test, string way, params int[] slots)
        {
            foreach (int slot in slots)
            {
                Player? wizard = GameController.playerScripts[slot];
                if (wizard == null) continue; // that player has just left; the coverage list then misses it
                float drawn = wizard.spriteRenderer.sharedMaterial.GetFloat(Palette);
                SyncRecorder.OutfitWorn(slot, way, drawn);
                if (Mathf.RoundToInt(drawn) != wizard.outfitColorIndex)
                    test.Fail($"outfit-drawn-{way}-{slot}", $"wears {wizard.outfitID} with the colours {wizard.outfitColorIndex}, drawn with {drawn}");
            }
        }
    }
}
#endif
