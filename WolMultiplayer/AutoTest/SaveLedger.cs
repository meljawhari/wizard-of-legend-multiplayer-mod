#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    // The whole save, entry by entry, before and after a run: every change must be the player's own deed or the
    // group's (SaveLedgerRules). SaveSandbox.Fingerprint is the short form of the same.
    internal sealed class SaveLedger
    {
        private readonly Dictionary<string, string> _before;
        private readonly SaveLedgerRules.Deeds _deeds = new SaveLedgerRules.Deeds();
        private string _state = "";

        /// <summary>gifts: how many arcana the game itself will give to every player.</summary>
        internal SaveLedger(int gifts)
        {
            GameDataManager.Save(true, true); // takes over what the running game has, such as SaveSandbox.GivePlatinum
            _before = Read(GameDataManager.gameData, GameDataManager.gameVars);
            _deeds.Gifts = gifts;
            if (gifts > 0) _deeds.Relics.Add(PlayerWinItem.staticID);
        }

        /// <summary>In every frame: what the own wizard has and does.</summary>
        internal void Watch()
        {
            Player? own = SessionLoadout.OwnWizard();
            if (own == null || own.fsm == null) return;
            foreach (var skill in own.assignedSkills) if (skill != null) _deeds.Arcana.Add(skill.skillID);
            if (own.stockSkill != null) _deeds.Arcana.Add(own.stockSkill.skillID);
            string state = own.fsm.currentState?.GetType().Name ?? "";
            if (state == _state) return;
            _state = state;
            if (state == nameof(Player.DeadState)) _deeds.Deaths++;
            if (state == nameof(Player.PlayerFallState)) _deeds.Falls++;
        }

        /// <summary>A scenario that lets this player buy something for platinum says so.</summary>
        internal void Paid(int platinum) => _deeds.Paid += platinum;

        /// <summary>Saves the game first. "" if all is well.</summary>
        internal string Judge(IScenarioHost test)
        {
            GameDataManager.Save(true, true);
            var after = Read(GameDataManager.gameData, GameDataManager.gameVars);
            var changed = _before.Keys.Union(after.Keys).Where(key => Of(_before, key) != Of(after, key)).OrderBy(key => key);
            test.Note("save-changes", string.Join(" ", changed.Select(key => $"{key}={Of(_before, key)}>{Of(after, key)}").ToArray()));
            return string.Join("; ", SaveLedgerRules.Wrong(_before, after, _deeds).ToArray());
        }

        /// <summary>The save as the game has it now, and as it stands in the file. The choices are the game's in both.</summary>
        internal static Dictionary<string, string> Now() => Read(GameDataManager.gameData, GameDataManager.gameVars);
        internal static Dictionary<string, string> OnDisk() => Read(File(), GameDataManager.gameVars);
        internal static int WizardsOnDisk() => File().playerData.Length;

        private static GameData File()
        {
            using (var file = new System.IO.FileStream(SaveSandbox.FileOnDisk, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                return (GameData)new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter().Deserialize(file);
        }

        private static string Of(Dictionary<string, string> entries, string key) => entries.TryGetValue(key, out string value) ? value : "";

        // Only what is not as in an empty save.
        private static Dictionary<string, string> Read(GameData data, GameVars vars)
        {
            var all = new Dictionary<string, string>();
            void Add(string key, object value)
            {
                string text = value is bool on ? (on ? "1" : "0") : Convert.ToString(value, CultureInfo.InvariantCulture);
                if (text != "0" && text != "") all[key] = text;
            }

            Add("tutorialCleared", data.tutorialCleared);
            Add("lastBoss", data.chaosSpellsAvailable);
            Add("platinum", data.platinumWallet.balance);
            Add("playTime", data.gameStats.totalPlayTime);
            for (int i = 0; i < data.playerData.Length; i++)
            {
                PlayerData p = data.playerData[i];
                // An entry that nobody has used is written as an empty one.
                if (p != null) Add(i == 0 ? "own.wizard" : "friend." + i, $"{p.outfitName}|{string.Join(",", p.skills)}|{p.signatureSkillIndex}|{p.designatedItemName}");
            }
            foreach (var arcana in data.skillDataDictionary)
            {
                Add("arcana." + arcana.Key, arcana.Value.isUnlocked);
                Add("signature." + arcana.Key, arcana.Value.signatureUnlocked);
                Add("arcanaUses." + arcana.Key, arcana.Value.useCount + arcana.Value.overdriveCount);
            }
            foreach (var element in data.elementUsage) Add("elementUses." + element.Key, element.Value);
            foreach (var outfit in data.outfitDataDictionary) Add("outfit." + outfit.Key, outfit.Value);
            foreach (var relic in data.ItemDataDict) Add("relic." + relic.Key, relic.Value.isUnlocked);
            foreach (var npc in data.npcDataDictionary) Add("npc." + npc.Key, npc.Value);
            foreach (GameData.Stat stat in Enum.GetValues(typeof(GameData.Stat))) Add("stat." + stat, data.gameStats.GetIntStatValue(stat));
            foreach (var enemy in Dictionary<string, int>(data.gameStats, "enemiesDefeatedDictionary")) Add("enemy." + enemy.Key, enemy.Value);

            foreach (var choice in Dictionary<GameVarsKey, bool>(vars, "boolDict")) Add("choice." + choice.Key, choice.Value);
            foreach (var choice in Dictionary<GameVarsKey, string>(vars, "strDict")) Add("choice." + choice.Key, choice.Value ?? "");
            foreach (var choice in Dictionary<GameVarsKey, int>(vars, "intDict"))
                Add((choice.Key == GameVarsKey.TitleBG ? "own." : "choice.") + choice.Key, choice.Value);
            Add("own.runs", string.Join("/", ((RunHistoryEntry[])Field(vars, "runEntries")).Select(run => run == null ? "" : $"{run.outfitID} {run.timeText}").ToArray()));
            Add("own.loadouts", Loadouts(vars, "p1Loadouts"));
            Add("friend.loadouts", Loadouts(vars, "p2Loadouts"));
            return all;
        }

        private static string Loadouts(GameVars vars, string field) => string.Join("/", ((LoadoutEntry[])Field(vars, field))
            .Select(l => l == null ? "" : $"{l.outfitID} {l.relicID} {string.Join(",", l.arcanaIDs ?? new string[0])}").ToArray());

        private static object Field(object of, string name) => AccessTools.Field(of.GetType(), name).GetValue(of);

        private static Dictionary<TKey, TValue> Dictionary<TKey, TValue>(object of, string name) => (Dictionary<TKey, TValue>)Field(of, name);
    }
}
#endif
