#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // outfit-levels (2 instances): both wizards wear the outfit that grows with every defeated enemy, for which the game has
    // one object. On each screen the host's wizard defeats enemies: only its outfit grows. Then the guest's wizard puts
    // the outfit on again, and later another one: the host's keeps its level and goes on growing. At last the guest's
    // wizard defeats enemies: now only its outfit grows.
    // The defeats are reported to the wizard as the game does it, without a fight.
    [Scenario("outfit-levels", 1)]
    internal sealed class OutfitLevelProof : HubScenario
    {
        private const string Other = "Patience";
        private const int Defeats = 20;
        private const float WornLimitSec = 15f;

        private readonly string _growing = (string)AccessTools.Field(typeof(Outfit), "lvlStr").GetValue(null);
        private GameObject? _stage;

        public OutfitLevelProof(IScenarioHost host, int guests) : base(host, guests) { }

        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        protected override void Begin(float now)
        {
            Outfit.OutfitDict[_growing].unlocked = true; // in the sandbox save only
            Player own = Wizard(InputCapture.LocalSlot);
            Check("put-on", own.EquipOutfit(_growing), $"now {own.outfitID}");
        }

        protected override bool Act(float now)
        {
            if (Wizard(0).outfitID != _growing || Wizard(1).outfitID != _growing)
            {
                if (now - PhaseStart > WornLimitSec) Abort("both-wear-it", $"{Wizard(0).outfitID} and {Wizard(1).outfitID}");
                return false;
            }
            _stage = new GameObject("OutfitLevelProof");
            _stage.SetActive(false); // the enemy never wakes up
            Enemy enemy = _stage.AddComponent<Knight>();

            float[] start = { Level(0), Level(1) };
            Defeat(0, enemy);
            float grown = Level(0);
            Check("only-the-own-defeats-count", grown > start[0] && Level(1) == start[1],
                $"host's {start[0]} -> {grown}, guest's {start[1]} -> {Level(1)}");

            Wizard(1).EquipOutfit(_growing);
            Check("kept-when-the-other-puts-it-on", Level(0) == grown, $"{grown} -> {Level(0)}");

            Wizard(1).EquipOutfit(Other);
            Defeat(0, enemy);
            Check("grows-on-when-the-other-takes-it-off", Level(0) > grown, $"{grown} -> {Level(0)}");
            Wizard(1).EquipOutfit(_growing); // as its player says
            float[] before = { Level(0), Level(1) };
            Defeat(1, enemy);
            Check("the-guests-grows-too", Level(1) > before[1] && Level(0) == before[0],
                $"guest's {before[1]} -> {Level(1)}, host's {before[0]} -> {Level(0)}");
            OutfitWays.Worn(Host, "Level", 0, 1);
            Object.Destroy(_stage);
            return true;
        }

        private static void Defeat(int slot, Enemy enemy)
        {
            for (int i = 0; i < Defeats; i++) Wizard(slot).absEnemyKillEventHandlers(enemy, null);
        }

        // What the outfit adds to the wizard's values now, all together.
        private static float Level(int slot) =>
            Wizard(slot).equippedOutfit.modList.Sum(m => m.addModifier.modValue + m.multiModifier.modValue);
    }
}
#endif
