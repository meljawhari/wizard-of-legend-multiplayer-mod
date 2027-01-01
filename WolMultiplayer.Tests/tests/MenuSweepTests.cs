// The list of the game's menus is complete and every one has a test or a reason.
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class MenuSweepTests
    {
        // The game's 42 menu classes, as tools/Catalog finds them (kind "ui-class").
        private const string Classes =
            "CharacterSelectUI ConfigMenu ConfirmHandlerUI ControllerLayoutUI CooldownUI CurrentGoldUI DeathSummaryUI DebugMenu " +
            "ElementEntryUI ElementSelectionUI EquipMenu EquipWindowUI GameUI GamepadTemplateUI InventoryMenu LoadingScreen LoadoutUI " +
            "NewItemNoticeUI OptionsMenu OptionsWindowUI OutfitMenu PauseMenuUI PlayerCharacterSelectUI PlayerHUD PlayerRoomUI RelicChestUI " +
            "RunHistoryUI SBCardInfoPageUI SBElementPageUI SBPlayerPageUI SBPlayerUI SBSpellPageUI SkillEntryUI SkillInfoWindowUI " +
            "SkillSelectionUI SkillStoreUI SpellBookUI StageTitleUI StockSkillUI StoreUI TitleScreen WardrobeUI";

        private static string Sorted(IEnumerable<string> names) =>
            string.Join(" ", names.OrderBy(n => n, System.StringComparer.Ordinal));

        [Test]
        private static void EveryMenuIsListedOnce()
        {
            T.Equal(42, Classes.Split(' ').Length, "menus");
            T.Equal(Sorted(Classes.Split(' ')), Sorted(MenuSweepPlan.All.Select(m => m.Class)), "the list");
            foreach (var menu in MenuSweepPlan.All)
                T.Check(menu.Effect.Length > 0 && (menu.Who.Length > 0) == (menu.Kind != MenuKind.Never), menu.Class);
        }

        [Test]
        private static void EveryMenuThatCanBeUsedIsUsed()
        {
            var used = MenuSweepPlan.UsedBySweep().Where(name => MenuSweepPlan.All.First(m => m.Class == name).Kind == MenuKind.Used);
            T.Equal(Sorted(MenuSweepPlan.All.Where(m => m.Kind == MenuKind.Used).Select(m => m.Class)), Sorted(used), "used by the sweep");
            T.Equal(Sorted(MenuSweepPlan.All.Where(m => m.Who == "menus-game" && m.Kind == MenuKind.Shown).Select(m => m.Class)),
                Sorted(MenuSweepPlan.Displays), "displays");
        }

        [Test]
        private static void WhatNobodyCanOpenIsOnTheListOfTheCoverageTool()
        {
            var folder = new System.IO.DirectoryInfo(System.AppDomain.CurrentDomain.BaseDirectory);
            while (folder != null && !System.IO.File.Exists(System.IO.Path.Combine(folder.FullName, "coverage/not-synced.tsv"))) folder = folder.Parent;
            T.Check(folder != null, "coverage/not-synced.tsv found");
            var leftOut = System.IO.File.ReadAllLines(System.IO.Path.Combine(folder!.FullName, "coverage/not-synced.tsv"))
                .Select(l => l.Split('\t')).Where(l => l[0] == "ui-class").Select(l => l[1]).ToList();
            foreach (var menu in MenuSweepPlan.All.Where(m => m.Kind == MenuKind.Never)) T.Check(leftOut.Contains(menu.Class), menu.Class);
        }

        [Test]
        private static void AVerdictNeedsBothPlayers()
        {
            var verdicts = new MenuVerdicts();
            verdicts.Add(new[] { "A", "B" }, 0, "");
            verdicts.Add(new[] { "A" }, 1, "");
            T.Equal("", verdicts.Of("A", 2), "used by both");
            T.Equal("used by 1 of 2 wizards", verdicts.Of("B", 2), "only by the host");
            T.Equal("used by 0 of 2 wizards", verdicts.Of("C", 2), "by nobody");
            verdicts.Add(new[] { "A" }, 1, "stayed open");
            T.Equal("P1 stayed open", verdicts.Of("A", 2), "a problem is told");
            T.Equal("A B", string.Join(" ", verdicts.Names), "names");
        }

        [Test]
        private static void FactsComeBackAsWritten()
        {
            var facts = new Dictionary<string, string> { ["open"] = "", ["fail"] = "a=b\nc", ["path0"] = "1.5" };
            var read = MenuFacts.Read(MenuFacts.Write(facts));
            T.Equal(3, read.Count, "facts");
            T.Equal("", read["open"], "empty");
            T.Equal("a=b c", read["fail"], "one line, with its own =");
            T.Equal("1.5", read["path0"], "number");
        }
    }
}
