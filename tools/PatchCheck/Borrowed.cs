using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A static field of the game that the mod writes, or a field of something that lives through all scenes (the camera, the bars), keeps the mod's value after the session, in a game alone or with somebody on the couch: the
    // camera was without its limits that way. So each is here with the method that puts the right value back, of the mod or of the game. That
    // method must write it, and twice if nobody else does: once to change it and once to put it back.
    internal static class Borrowed
    {
        private static readonly Dictionary<string, string> GivenBackBy = new Dictionary<string, string>
        {
            { "CameraController.disablePlayerTracking", "GameController.LoadLevel" },
            { "CameraController.maxHorizontalDistBetweenPlayers", "CameraUntetherPatch.Prefix" },
            { "CameraController.maxVerticalDistBetweenPlayers", "CameraUntetherPatch.Prefix" },
            { "CameraController.overrideCameraInProgress", "CameraController.OverrideAndMoveToLocation" },
            { "CameraController.overrideCameraUpdate", "GameController.LoadLevel" },
            { "CameraController.teleportToOtherPlayerRange", "CameraUntetherPatch.Prefix" },
            { "ChaosInputDevice.allowMouseAim", "InputInjector.SetOptions" },
            { "ChaosInputDevice.allowMouseDash", "InputInjector.SetOptions" },
            { "ChaosInputDevice.lockControllerAim", "InputInjector.SetOptions" },
            { "Credits.transitionToTitle", "TitleScreen.ConfirmMenuOption" },
            { "DifficultyNpc.difficultySet", "DifficultyNpc.Start" },
            { "EnemyDecorator.useRandomElementalEnemies", "SpawnApplier.Apply" },
            { "EnemyGlobalStatManager.useDiffScaling", "EnemyGlobalStatManager.ResetScaling" },
            { "EpicBeardWizardNpc.levelLocked", "EpicBeardWizardNpc.Start" },
            { "FireExplosion.currentExplosion", "FireExplosion.SpawnExplosion" }, // as the next three: only one that is destroyed is let go
            { "FlameBurst.tempBurst", "FlameBurst.CreateBurst" },
            { "FreePurchaseChance.activateChance", "FreePurchase.Show" },
            { "GameController.activePlayers", "Player.UpdateActivePlayers" },
            { "GameController.coopOn", "PvpModePatch.ClientHoldCoopFlag" },
            { "GameController.lastTotalTime", "GameController.LoadLevel" },
            { "GameController.levelGold", "GameController.ClearLevelStats" },
            { "GameController.levelPlat", "GameController.ClearLevelStats" },
            { "GameController.levelTime", "GameController.ClearLevelStats" },
            { "GameController.loopCount", "GameController.LoadLevel" },
            { "GameController.p1Joined", "GameController.LoadLevel" },
            { "GameController.p2Joined", "GameController.LoadLevel" },
            { "GameController.pausePressed", "GameController.Update" },
            { "GameController.pauseQueued", "GameController.Update" },
            { "GameController.pauseTimer", "GameController.LoadLevel" },
            { "GameController.stageCount", "GameController.LoadLevel" },
            { "GameController.startingDifficulty", "RunProgress.Reset" },
            { "GameController.tierCount", "GameController.LoadLevel" },
            { "GameController.totalGold", "GameController.ClearLevelStats" },
            { "GameController.totalPlat", "GameController.ClearLevelStats" },
            { "GameController.totalTime", "GameController.ClearLevelStats" },
            { "GameUI.noticeText", "GameUI.Update" },
            { "Ghost.currentGhost", "Ghost.Start" }, // only one that is destroyed is let go
            { "HealStoreItem.healBuyCount", "GameController.LoadLevel" },
            { "HubEventHandler.cursePurchased", "HubEventHandler.OnLevelLoad" },
            { "ItemStoreItem.brdtSpawned", "ItemStoreItem.ResetSpawnedItems" },
            { "ItemStoreItem.mimiSpawned", "ItemStoreItem.ResetSpawnedItems" },
            { "JewelerNpc.goldTraded", "JewelerNpc.Start" },
            { "LayoutGenerator.availableMiscList", "LayoutGenerator.GenerateLayout" },
            { "LayoutGenerator.currentMonobehaviour", "LayoutGenerator.StartGenerator" },
            { "LayoutGenerator.currentTileGrid", "LayoutGenerator.StartGenerator" },
            { "LayoutGenerator.isGenerating", "GuestFloor.Leave" },
            { "LayoutGenerator.roomConnOffset", "LayoutGenerator.PlaceTileGrid" }, // written there before it is read
            { "Level.enemiesDefeatedCount", "LevelGenerator.Generate" },
            { "Level.isBossRushMode", "GameController.LoadLevel" },
            { "Level.resetUsedRooms", "GameController.LoadLevel" },
            { "Level.startPosition", "LayoutGenerator.GenerateLayout" },
            { "Level.tileGrid", "LayoutGenerator.GenerateLayout" },
            { "Level.totalEnemyCount", "LevelGenerator.Generate" },
            { "LightningStream.tempStream", "LightningStream.Create" },
            { "LootManager.chaosSkillList", "LastBossLamps.AfterStart" },
            { "LootManager.nonCompensatedGoldVal", "LootManager.Reset" },
            { "LootManager.targetGoldPerStageMulti", "GroupBalance.GoalEnds" },
            { "ManaPowerup.effectPrefab", "ManaPowerup.Awake" }, // the same prefab, loaded earlier
            { "OutfitStoreItem.wardSpawned", "OutfitStoreItem.Awake" },
            { "PauseMenuUI.hasFocus", "PauseMenuUI.TogglePause" }, // each opening sets these three anew
            { "PauseMenuUI.optionClicked", "PauseMenuUI.TogglePause" },
            { "PauseMenuUI.optionsCount", "PauseMenuUI.TogglePause" },
            { "Player.goldDebtWallet", "Player.Start" },
            { "Player.goldWallet", "Player.Start" },
            { "Player.platWallet", "Player.Start" },
            { "PvpController.selectedRoomName", "PvpStageLoader.LoadNextLevel" },
            { "RunData.miscBankerRoomFound", "RunData.Reset" },
            { "RunData.miscCollectorRoomFound", "RunData.Reset" },
            { "RunData.miscCursedStoreFound", "RunData.Reset" },
            { "RunData.miscNurseRoomFound", "RunData.Reset" },
            { "RunData.miscPinataRoomFound", "RunData.Reset" },
            { "RunData.miscSlotsRoomFound", "RunData.Reset" },
            { "RunData.miscTailorRoomFound", "RunData.Reset" },
            { "RunData.reqItemStoreFound", "RunData.Reset" },
            { "RunData.reqSkillStoreFound", "RunData.Reset" },
            { "ShockWhip.tempShock", "ShockWhip.Create" },
            { "SkillStoreItem.tomiSpawned", "SkillStoreItem.ResetSpawnedSkills" },
            { "TimeScaleController.paused", "PauseSync.SetTimeStopped" },
            { "TreasureChest.elementalChance", "ChestSyncPatch.StartFinalizer" },
            { "TreasureChest.mimicChance", "ChestSyncPatch.StartFinalizer" },
            { "TreasureChest.partyChance", "ChestSyncPatch.StartFinalizer" },
        };

        // Added once and left there on purpose: what the mod adds does nothing outside a session.
        private static readonly HashSet<string> Stays = new HashSet<string>
        {
            // Rows for the third and fourth wizard (EveryoneSummary): the game asks for the rows of wizards that are there, and hides the pictures of the others with its own.
            "DeathSummaryUI.allImages", "DeathSummaryUI.imageCount", "DeathSummaryUI.playerRefs", "LevelSummary.playerStatRefs",
            "ItemStoreItem.lastUsedCursedHubItemID", // NOT put back, a fault: O1340
            "LevelGenerator.levelGeneratedEventHandlers", "Player.outfitEquipEventHandlers", "Player.playerDestroyEventHandlers", "Projectile.projectileSpawnEvent"
        };

        internal static List<string> Faults(string dll, string game)
        {
            var written = new Dictionary<string, HashSet<string>>(); // field, by whom of the mod
            var own = new Dictionary<string, int>(); // field + writer, of mod and game: how often
            var byGame = new HashSet<string>();
            var calls = new HashSet<string>(); // caller + called, both of the mod
            using (var resolver = new DefaultAssemblyResolver())
            {
                var lasting = Lasting(game);
                resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(game));
                using (var mod = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = resolver }))
                {
                    foreach (var method in mod.GetTypes().Where(type => !Growing.ForTests(type)).SelectMany(type => type.Methods).Where(m => m.HasBody))
                        foreach (var step in method.Body.Instructions)
                            if (step.Operand is MethodDefinition called) calls.Add(Searching.NameOf(method) + " " + Searching.NameOf(called));
                    foreach (var one in Writes(mod, lasting, type => !Growing.ForTests(type)))
                    {
                        if (!one.Key.DeclaringType.Scope.Name.StartsWith("Assembly-CSharp")) continue;
                        string field = Name(one.Key);
                        if (!written.TryGetValue(field, out var by)) written[field] = by = new HashSet<string>();
                        by.Add(one.Value);
                        Count(own, field + " " + one.Value);
                    }
                }
                using (var theirs = ModuleDefinition.ReadModule(game, new ReaderParameters { AssemblyResolver = resolver }))
                    foreach (var one in Writes(theirs, lasting, type => true))
                    {
                        Count(own, Name(one.Key) + " " + one.Value);
                        if (!one.Value.EndsWith("ctor")) byGame.Add(Name(one.Key)); // a constructor gives only the first value
                    }
            }

            var faults = new List<string>();
            foreach (var one in written.Where(field => !Stays.Contains(field.Key)).OrderBy(field => field.Key))
                if (!GivenBackBy.TryGetValue(one.Key, out string back))
                    faults.Add($"{one.Key} of the game is written by {string.Join(", ", one.Value.OrderBy(name => name).ToArray())}: say in tools/PatchCheck/Borrowed.cs who puts it right after the session");
                // One method writes it, for whoever calls: once to change it and once, from the method named here, to put it back.
                else if (!own.ContainsKey(one.Key + " " + back) && one.Value.Any(by => calls.Contains(back + " " + by) && calls.Any(call => call.EndsWith(" " + by, StringComparison.Ordinal) && call != back + " " + by))) { }
                else if (!own.TryGetValue(one.Key + " " + back, out int times)) faults.Add($"{one.Key}: {back} does not write it (tools/PatchCheck/Borrowed.cs)");
                else if (times < 2 && one.Value.Count == 1 && !byGame.Contains(one.Key)) faults.Add($"{one.Key}: {back} changes it, and nobody puts it back");
            faults.AddRange(GivenBackBy.Keys.Concat(Stays).Where(field => !written.ContainsKey(field)).Select(field => $"{field} is not written by the mod any more: take it off the list in tools/PatchCheck/Borrowed.cs"));
            return faults;
        }

        private static IEnumerable<KeyValuePair<FieldReference, string>> Writes(ModuleDefinition module, HashSet<string> lasting, Func<TypeDefinition, bool> which)
        {
            foreach (var type in module.GetTypes().Where(which))
                foreach (var method in type.Methods.Where(m => m.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is FieldReference && ByAddress.IsWritten(step) && (step.OpCode == OpCodes.Stsfld || step.OpCode == OpCodes.Ldsflda || lasting.Contains(((FieldReference)step.Operand).DeclaringType.Name))) yield return new KeyValuePair<FieldReference, string>((FieldReference)step.Operand, Searching.NameOf(method));
        }

        private static void Count(Dictionary<string, int> of, string what) => of[what] = of.TryGetValue(what, out int before) ? before + 1 : 1;

        // What the game holds once for all scenes.
        private static HashSet<string> Lasting(string game)
        {
            var theirs = Opened.Of(game);
            return new HashSet<string>(theirs.Types.Where(type => type.Name == "GameController" || type.Name == "GameUI").SelectMany(type => type.Fields)
                .Where(field => field.IsStatic && field.FieldType.Scope == theirs && !field.FieldType.IsValueType && !(field.FieldType is TypeSpecification))
                .Select(field => field.FieldType.Name).Where(name => name != "Player"));
        }

        private static string Name(FieldReference field) => field.DeclaringType.Name + "." + field.Name;
    }
}
