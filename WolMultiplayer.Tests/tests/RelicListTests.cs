// What a relic does goes out after the list that names it (RunRestore.TellIfNew).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RelicListTests
    {
        [Test]
        private static void TheListNamesARelicAloneInAGroupAndWithItsMemory()
        {
            const string list = "/ArmorUp,/ChargeFamiliarGroupItem,ChargeFamiliarGroupItem/EarthChargeFamiliar,/Picks=2";
            foreach (string relic in new[] { "ArmorUp", "ChargeFamiliarGroupItem", "EarthChargeFamiliar", "Picks" })
                T.Check(RelicList.Names(list, relic), relic);
        }

        // moments-random 2026-12-28_23-04-22, 137.7 s: the host's wizard got the relic and was hit at once.
        [Test]
        private static void ARelicThatCameSinceIsNotNamed()
        {
            T.Check(!RelicList.Names("/ClothEnemyPreventSkills,/GradCap", "RootShield"), "it came after the list");
            T.Check(!RelicList.Names("/RootShieldPlus", "RootShield") && !RelicList.Names("RootShield/Part", "RootShield"), "only its whole name");
            T.Check(!RelicList.Names("", "RootShield") && !RelicList.Names(null, "RootShield"), "nothing told yet");
        }
    }
}
