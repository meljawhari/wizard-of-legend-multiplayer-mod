using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// The settings, counters and clocks of the run, as "run" records: one for each number, after every
    /// scene change and whenever it changes. All of them must be the same on every screen.
    /// tools/Catalog reads the names and fields out of the lines of All(), each on one line: a field of the run that
    /// is neither here nor in coverage/not-synced.tsv is a gap.
    /// </summary>
    internal static class RunRecorder
    {
        private sealed class Number
        {
            public string Name = "";
            public Func<int?> Now = null!; // null: it says nothing at the moment
            public int? Last;
        }

        private static Number[]? _numbers;
        private static bool _slow, _covered;

        /// <summary>A new recording: everything counts as not recorded yet.</summary>
        internal static void Reset()
        {
            _numbers = null;
            _slow = _covered = false;
        }

        /// <summary>Every frame: the loading screen came up (1) or went (0), also that of a portal inside a floor. Null: neither.</summary>
        internal static int? LoadingShows()
        {
            if (LoadingScreen.loading == _covered) return null;
            _covered = !_covered;
            return _covered ? 1 : 0;
        }

        /// <summary>Every frame: slow motion or a freeze that is no pause began (1) or ended (0). Null: neither.</summary>
        internal static int? SlowMotion()
        {
            bool slow = Time.timeScale < 0.99f && !TimeScaleController.paused && !PauseSync.WorldPaused && !LoadingScreen.loading;
            if (slow == _slow) return null;
            _slow = slow;
            return slow ? 1 : 0;
        }

        /// <summary>Gives every number that changed to emit.</summary>
        internal static void Sample(Action<string, int> emit)
        {
            if (LoadingScreen.loading || GameController.queuedLevelName != string.Empty) return; // the game sets most of them on the way
            foreach (var number in _numbers ??= All())
            {
                int? now = number.Now();
                if (now == null || now == number.Last) continue;
                number.Last = now;
                emit(number.Name, now.Value);
            }
        }

        /// <summary>After a scene change all of them are recorded again, so that each floor can be judged alone.</summary>
        internal static void SceneChanged()
        {
            if (_numbers == null) return;
            foreach (var number in _numbers) number.Last = null;
        }

        private static Number[] All()
        {
            var numbers = new List<Number>();
            void Add(string name, Func<int?> now) => numbers.Add(new Number { Name = name, Now = now });
            void Flag(string name, Func<bool> now) => Add(name, () => now() ? 1 : 0);
            void OnFloor(string name, Func<int> now) => Add(name, () => NextLevelLoader.InTierScene(string.Empty) ? now() : (int?)null);

            Add("loop", () => GameController.loopCount);
            Add("tier", () => GameController.tierCount);
            Add("stage", () => GameController.stageCount);
            Add("difficulty", () => GameController.startingDifficulty);
            Flag("steeper", () => EnemyGlobalStatManager.useDiffScaling);
            Add("enemyHealth", () => Mathf.RoundToInt(EnemyGlobalStatManager.healthMod.modValue * 100f));
            // How long a boss staggers: two percent less for each step of a harder run or of a loop.
            Add("bossStagger", () => Mathf.RoundToInt(Boss.BaseHurtDurationMultiplier.CurrentValue * 100f));
            Flag("bossRush", () => Level.isBossRushMode);
            Flag("coop", () => GameController.coopOn);
            Flag("versus", () => GameController.pvp);
            Flag("moreEnemies", () => Level.doubleEnemies);
            Flag("noPits", () => Level.removeAllPits);

            // What was agreed in the hub.
            foreach (string mod in new[] { "RushRunMod", "HardRunMod", "RandomRun" })
                Flag(mod, () => GameController.runModifier != null && GameController.runModifier.HasMod(mod));
            Flag("iceFirst", () => EpicBeardWizardNpc.levelLocked);
            Flag("gemsSold", () => JewelerNpc.goldTraded);
            Add("curseSold", () => NextLevelLoader.InTierScene(string.Empty) ? (int?)null : HubEventHandler.cursePurchased ? 1 : 0); // ends with the hub

            Add("potions", () => HealStoreItem.healBuyCount);
            Add("debt", () => Player.goldDebtWallet != null ? Player.goldDebtWallet.balance : 0);
            // Whom the party has dealt with: the pictures in the epilogue.
            Flag("metArcanaShop", () => RunData.reqSkillStoreFound);
            Flag("metRelicShop", () => RunData.reqItemStoreFound);
            Flag("metCursedShop", () => RunData.miscCursedStoreFound);
            Flag("metDoctor", () => RunData.miscNurseRoomFound);
            Flag("metShuffler", () => RunData.miscSlotsRoomFound);
            Flag("metCollector", () => RunData.miscCollectorRoomFound);
            Flag("metTailor", () => RunData.miscTailorRoomFound);
            Flag("metBanker", () => RunData.miscBankerRoomFound);
            Flag("metPinata", () => RunData.miscPinataRoomFound);
            Flag("lastBossBeaten", () => RunData.superSuraDefeated); // in the results and the list of best runs
            Add("floorTimes", () => RunData.timestampList.Count);
            OnFloor("enemies", () => Level.totalEnemyCount);
            OnFloor("defeated", () => Level.enemiesDefeatedCount);
            OnFloor("places", PlacesFound);
            OnFloor("mapPieces", () => Minimap.sectionCount);
            OnFloor("mapOpen", () => Minimap.revealedSectionCount);

            // Running clocks differ by the way the news takes. What the screens show for good must not.
            Add("floorTime", () => GameController.levelSummary != null && GameController.levelSummary.activated ? Hundredths(GameController.levelTime) : null);
            Add("floorGold", () => GameController.levelSummary != null && GameController.levelSummary.activated ? GameController.levelGold : (int?)null);
            Add("runTime", () => GameController.pauseTimer ? Hundredths(GameController.totalTime) : null);
            return numbers.ToArray();
        }

        private static int? Hundredths(float seconds) => (int)(seconds * 100f);

        // Shops and the like only: loot has its own records.
        private static int PlacesFound()
        {
            int found = 0;
            foreach (var place in Level.ctDict)
                if (place.Value != null && place.Value.revealed && !RunNumbersSync.Moves(place.Key)) found |= 1 << (int)place.Key;
            return found;
        }
    }
}
