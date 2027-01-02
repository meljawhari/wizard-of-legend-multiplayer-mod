// Whatever the host has counted from the floor is told to the guests, whoever took it: Network/LootTaker.cs.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LootTakerTests
    {
        private static FloorDropKind[] Kinds => Enum.GetValues(typeof(FloorDropKind)).Cast<FloorDropKind>().ToArray();

        // playthrough-earth 2026-12-30_14-49-56, 904.1 s: a clone took platinum, and no guest ever got it.
        [Test]
        private static void WhatCountsForAllAlwaysHasATaker()
        {
            float[][] places = { new[] { 3f, 1f, 2f, -1f }, new[] { -1f, -1f, 5f, -1f }, new[] { -1f, -1f, -1f, -1f }, new[] { -1f, 9f, -1f, 4f } };
            int[] nearest = { 1, 2, 0, 3 };
            foreach (var kind in Kinds)
                for (int i = 0; i < places.Length; i++)
                {
                    T.Equal(2, LootTaker.SlotOf(kind, 2, places[i]), $"{kind}: whose clone it was, wherever the others stand");
                    T.Equal(LootTaker.IsForAll(kind) ? nearest[i] : LootTaker.Nobody, LootTaker.SlotOf(kind, LootTaker.Nobody, places[i]), $"{kind}, places {i}");
                }
        }

        [Test]
        private static void OfEveryKindSomebodyDecidedWhoCanTakeIt()
        {
            // Gold and Platinum::OnTriggerStay2D ask only for the tag "Player". HealthPowerup, ItemDrop and SkillDrop ask for the wizard itself.
            var forAll = new[] { FloorDropKind.Gold, FloorDropKind.Platinum };
            var itself = new[] { FloorDropKind.Health, FloorDropKind.Mana, FloorDropKind.Skill, FloorDropKind.Relic };
            foreach (var kind in Kinds)
            {
                T.Check(forAll.Contains(kind) != itself.Contains(kind), $"{kind} is new: read in the game's code whether anything but a wizard can take it");
                T.Equal(forAll.Contains(kind), LootTaker.IsForAll(kind), kind.ToString());
            }
        }

        // The guard: no relay gives up without a word.
        [Test]
        private static void NoRelayGivesUpInSilence()
        {
            string source = File.ReadAllText(Path.Combine(SuiteTests.Root()!, "WolMultiplayer/PickupSyncPatch.cs"));
            T.Check(!Regex.IsMatch(source, @"collector == null[^\n]*\)\s*return"), "a pickup that the host has counted is dropped without a word: TakerOf, or HasTaker, which logs it");
            foreach (string kind in new[] { "Gold", "Plat" })
                T.Check(Regex.IsMatch(source, "void Relay" + kind + @"Collected\([^)]*Collider2D touched\)\s*\{\s*int slot = TakerOf\("), $"Relay{kind}Collected credits it with TakerOf");
        }
    }
}
