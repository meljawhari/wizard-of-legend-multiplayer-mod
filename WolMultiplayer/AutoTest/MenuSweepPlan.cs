#if DEBUG
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    internal enum MenuKind
    {
        Used,  // a player operates it: MenuSweepProof does, as host and as guest
        Shown, // only shows something: a scenario looks at it on every screen
        Never, // nobody can open it
    }

    internal sealed class MenuInfo
    {
        internal readonly string Class, Who, Effect;
        internal readonly MenuKind Kind;

        internal MenuInfo(MenuKind kind, string name, string who, string effect)
        {
            Kind = kind;
            Class = name;
            Who = who;
            Effect = effect;
        }
    }

    // Every menu class of the game (kind "ui-class" of tools/Catalog): who can open it in a session and what
    // it does there. Without the game, so that the unit tests can check it.
    // Who: for Shown, the scenario that looks at it; for Never, empty. Effect: for Never, the reason.
    internal static class MenuSweepPlan
    {
        private const string Everybody = "every player, on the own screen";
        private const string Stance = "the own wizard stands still in Paused on every screen; nobody else is held up; ";
        private const string PauseFamily = "the own wizard stands still; the world only stops when everybody has it open, never in versus";
        private const string OldShop = "belongs to the shop of StoreNPC, which no code of the game creates";

        internal static readonly MenuInfo[] All =
        {
            new MenuInfo(MenuKind.Used, "PlayerRoomUI", Everybody, "holds the four menus of the own room, one set for each wizard"),
            new MenuInfo(MenuKind.Used, "SpellBookUI", Everybody, Stance + "equips arcana, writes the own save, heals"),
            new MenuInfo(MenuKind.Used, "SBPlayerUI", Everybody, "base of the spell book's pages"),
            new MenuInfo(MenuKind.Used, "SBPlayerPageUI", Everybody, "page of the spell book: what is equipped"),
            new MenuInfo(MenuKind.Used, "SBCardInfoPageUI", Everybody, "page of the spell book: one arcana, equips it"),
            new MenuInfo(MenuKind.Used, "SBElementPageUI", Everybody, "page of the spell book: the elements"),
            new MenuInfo(MenuKind.Used, "SBSpellPageUI", Everybody, "page of the spell book: the arcana of an element"),
            new MenuInfo(MenuKind.Used, "WardrobeUI", Everybody, Stance + "puts on an outfit, writes the own save"),
            new MenuInfo(MenuKind.Used, "RelicChestUI", Everybody, Stance + "chooses the relic of the start, writes the own save"),
            new MenuInfo(MenuKind.Used, "LoadoutUI", Everybody, Stance + "stores and puts on whole loadouts, writes the own save"),
            new MenuInfo(MenuKind.Used, "RunHistoryUI", Everybody, "shows up in front of the trophies; asking to delete the list holds the own wizard; writes the own save"),
            new MenuInfo(MenuKind.Used, "ConfirmHandlerUI", Everybody, "the question \"are you sure?\" of the pause menu and the run history"),
            new MenuInfo(MenuKind.Used, "EquipMenu", Everybody, Stance + "moves arcana between the buttons"),
            new MenuInfo(MenuKind.Used, "InventoryMenu", Everybody, "part of the equipment menu; drops relics"),
            new MenuInfo(MenuKind.Used, "OutfitMenu", Everybody, "part of the equipment menu; shows the outfit"),
            new MenuInfo(MenuKind.Used, "PauseMenuUI", Everybody, PauseFamily),
            new MenuInfo(MenuKind.Used, "OptionsMenu", Everybody, "from the pause menu; changes and stores the own settings"),
            new MenuInfo(MenuKind.Used, "ConfigMenu", Everybody, "from the options; changes and stores the own key bindings"),
            new MenuInfo(MenuKind.Used, "TitleScreen", Everybody, "before a session and after it"),

            new MenuInfo(MenuKind.Shown, "GameUI", "menus-game", "the canvas with bars, purse and notices"),
            new MenuInfo(MenuKind.Shown, "PlayerHUD", "menus-game", "the small bars at the wizard"),
            new MenuInfo(MenuKind.Shown, "StockSkillUI", "menus-game", "the spare arcana on the bar"),
            new MenuInfo(MenuKind.Shown, "LoadingScreen", "menus-game", "covers the screen while a level loads and closes the pause menu"),
            new MenuInfo(MenuKind.Shown, "StageTitleUI", "menus-game", "the name of the floor"),
            new MenuInfo(MenuKind.Shown, "NewItemNoticeUI", "menus-room", "names the relic that was chosen"),
            new MenuInfo(MenuKind.Shown, "CooldownUI", "own-hud", "the arcana on the bar"),
            new MenuInfo(MenuKind.Shown, "DeathSummaryUI", "own-hud", "the results after a run; the host continues"),
            new MenuInfo(MenuKind.Shown, "CharacterSelectUI", "own-hud", "the join panels, which must not ask anybody in a session"),
            new MenuInfo(MenuKind.Shown, "PlayerCharacterSelectUI", "own-hud", "one join panel"),

            new MenuInfo(MenuKind.Never, "ControllerLayoutUI", "", "no code of the game uses it"),
            new MenuInfo(MenuKind.Never, "GamepadTemplateUI", "", "part of the controller library's demo"),
            new MenuInfo(MenuKind.Never, "DebugMenu", "", "the developers' menu; no code of the game opens it"),
            new MenuInfo(MenuKind.Never, "StoreUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "SkillStoreUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "CurrentGoldUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "ElementEntryUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "ElementSelectionUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "EquipWindowUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "OptionsWindowUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "SkillEntryUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "SkillInfoWindowUI", "", OldShop),
            new MenuInfo(MenuKind.Never, "SkillSelectionUI", "", OldShop),
        };

        // What MenuSweepProof does in one go, and the classes that proves. The order matters: the loadout that is
        // stored first is put on again after the spell book has changed it.
        internal static readonly string[][] Room =
        {
            new[] { "loadout-save", "LoadoutUI" },
            new[] { "spells", "PlayerRoomUI", "SpellBookUI", "SBPlayerUI", "SBPlayerPageUI", "SBCardInfoPageUI", "SBElementPageUI", "SBSpellPageUI" },
            new[] { "loadout-equip", "LoadoutUI" },
            new[] { "wardrobe", "WardrobeUI" },
            new[] { "relics", "RelicChestUI", "NewItemNoticeUI" },
            new[] { "history", "RunHistoryUI", "ConfirmHandlerUI" },
        };

        internal static readonly string[][] Game =
        {
            new[] { "equipment", "EquipMenu", "InventoryMenu", "OutfitMenu" },
            new[] { "pause", "PauseMenuUI", "OptionsMenu", "ConfigMenu", "ConfirmHandlerUI" },
        };

        // Displays that menus-game looks for on both screens.
        internal static readonly string[] Displays = { "GameUI", "PlayerHUD", "StockSkillUI", "LoadingScreen", "StageTitleUI" };

        // Left open when a level loads or the connection goes.
        internal static readonly string[] LeftOpen = { "spells", "wardrobe", "relics", "loadout-save", "history", "equipment", "pause", "settings" };

        internal static IEnumerable<string> UsedBySweep() =>
            Room.Concat(Game).SelectMany(m => m.Skip(1)).Concat(new[] { "TitleScreen" }).Distinct();
    }

    /// <summary>What went wrong with each menu, told once at the end.</summary>
    internal sealed class MenuVerdicts
    {
        private readonly Dictionary<string, List<string>> _problems = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, List<int>> _users = new Dictionary<string, List<int>>();

        /// <summary>These classes were used by this wizard; problem "" if all was well.</summary>
        internal void Add(IEnumerable<string> classes, int slot, string problem)
        {
            foreach (string name in classes)
            {
                if (!_users.TryGetValue(name, out var users)) _users[name] = users = new List<int>();
                if (!users.Contains(slot)) users.Add(slot);
                if (problem == "") continue;
                if (!_problems.TryGetValue(name, out var list)) _problems[name] = list = new List<string>();
                list.Add($"P{slot} {problem}");
            }
        }

        /// <summary>"" if both used it and nothing was wrong.</summary>
        internal string Of(string name, int wizards)
        {
            var problems = _problems.TryGetValue(name, out var list) ? new List<string>(list) : new List<string>();
            int users = _users.TryGetValue(name, out var slots) ? slots.Count : 0;
            if (users < wizards) problems.Add($"used by {users} of {wizards} wizards");
            return string.Join(" // ", problems.ToArray());
        }

        internal IEnumerable<string> Names => _users.Keys.OrderBy(n => n, System.StringComparer.Ordinal);
    }

    /// <summary>What one screen says about itself: lines of name=value.</summary>
    internal static class MenuFacts
    {
        internal static string Write(Dictionary<string, string> facts) =>
            string.Join("\n", facts.Select(f => f.Key + "=" + f.Value.Replace('\n', ' ').Replace('\r', ' ')).ToArray());

        internal static Dictionary<string, string> Read(string text)
        {
            var facts = new Dictionary<string, string>();
            foreach (string line in text.Split('\n'))
            {
                int at = line.IndexOf('=');
                if (at > 0) facts[line.Substring(0, at)] = line.Substring(at + 1);
            }
            return facts;
        }
    }
}
#endif
