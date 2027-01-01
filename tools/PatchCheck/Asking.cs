using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // LootManager picks relics and arcana at random for whoever asks. coverage/dice.tsv has one answer for it, for the loot on the floor, and so two relics that
    // ask it as well were missed: a guest gave a wizard other relics than the host, until the host's list came. So everybody that asks is here, with what makes the picks one.
    internal static class Asking
    {
        private static readonly HashSet<string> Picks = new HashSet<string> { "GetAvailableItemID", "GetLockedItemID", "GetSkillID", "GetLockedChaosArcana", "DropSkill" };

        private const string Loot = "only the host drops loot (FloorLootSync.cs)", Shelf = "a guest fills the shared shelves with the host's goods (StoreStockSyncPatch.cs)",
            Ending = "the host's (EndingSync.cs)";
        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            { "CurseEveryFloor::AddCursedItem", "the host's list of relics brings them (RunRestore.HostPicks)" },
            { "ReplaceNonCursedRelics::ReplaceItems", "a guest picks none, the host's list of relics brings them (RunRestore.NoNewRelic)" },
            { "RelicDrop::Update", Loot },
            { "LootManager::DropItem", Loot },
            { "LootManager::DropSkill", Loot },
            { "LootManager::DropLoot", Loot },
            { "Pinata/PinataDeadState::EnemyDropLoot", Loot },
            { "Player::HandleSkillDrop", Loot },
            { "RandomArcanaChest::DropItem", Loot },
            { "TreasureChestParty::Break", Loot },
            { "SlotsNpc::SpawnReward", "the game never makes a slot machine" },
            { "PvpController::HandleSkillSpawn", "the host's news (PvpRoundSyncPatch.cs)" },
            { "ItemStoreItem::Start", Shelf },
            { "SkillStoreItem::SetSkillIDFromList", Shelf },
            { "EndingRoomEventHandler/<SpawnBosses>c__Iterator5::MoveNext", Ending },
            { "FinalBossRoomEventHandler/<BossOutro>c__Iterator4::MoveNext", Ending },
        };

        internal static List<string> Faults(string managed)
        {
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods)
                    if (method.HasBody && method.Body.Instructions.Any(step =>
                        step.Operand is MethodReference called && called.DeclaringType.Name == "LootManager" && Picks.Contains(called.Name)))
                        found.Add(type.FullName + "::" + method.Name);
            var faults = found.Where(one => !Known.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} has LootManager pick a relic or an arcana at random: tools/PatchCheck/Asking.cs needs what makes it the same on every screen").ToList();
            faults.AddRange(Known.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} asks LootManager for nothing: take it off the list in tools/PatchCheck/Asking.cs"));
            Console.WriteLine($"{found.Count} methods have LootManager pick a relic or an arcana at random, each with what makes it one");
            return faults;
        }
    }
}
