#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// How a player opens, uses and closes each menu of MenuSweepPlan, on its own screen and by the same
    /// buttons. Every step looks whether the menu did what it should.
    /// </summary>
    internal sealed class MenuUse
    {
        // Unlocked by Prepare; the wizard starts without them.
        internal const string NewBasic = "ShockTouchBasic", NewOutfit = "Vigor";
        private const int OptionsAt = 2, TitleAt = 1, SoundSlider = 6, KeyBindings = 14; // places in the game's menus
        private const int PlayerPage = 5, InfoPage = 3, ElementPage = 0, AllArcana = 4;  // SpellBookUI.SBFocus, and the place below the cards
        private const byte RecorderSetting = 7; // a personal switch

        private readonly MenuDriver _do;
        private bool _relicChosen; // the notice comes when the chest is closed

        internal MenuUse(MenuDriver driver) { _do = driver; }

        internal static Player Own => GameController.playerScripts[InputCapture.LocalSlot];

        // -- Where the menus are ---------------------------------------------------------------------

        internal static readonly Dictionary<string, Type> Keepers = new Dictionary<string, Type>
        {
            { "spells", typeof(SpellBookNpc) }, { "wardrobe", typeof(WardrobeNpc) }, { "relics", typeof(MimicNpc) },
            { "loadout-save", typeof(LoadoutNpc) }, { "loadout-equip", typeof(LoadoutNpc) }, { "history", typeof(TrophyShelf) },
        };

        private static readonly Dictionary<Type, KeyValuePair<float, Component?>> _found = new Dictionary<Type, KeyValuePair<float, Component?>>();

        // Asked ten times a second, and looking through a whole floor each time costs frames.
        internal static Component? Keeper(string menu)
        {
            if (!Keepers.TryGetValue(menu, out var type)) return null;
            if (_found.TryGetValue(type, out var last) && (last.Value != null || Time.unscaledTime < last.Key + 1f)) return last.Value;
            var keeper = (Component?)SceneThings.One(type);
            _found[type] = new KeyValuePair<float, Component?>(Time.unscaledTime, keeper);
            return keeper;
        }

        /// <summary>The own wizard stands where Interact reaches this one.</summary>
        internal static bool Reaches(string menu)
        {
            var keeper = Keeper(menu);
            if (keeper == null || Own == null) return false;
            return MenuDriver.Get<Player>(keeper, keeper is TrophyShelf ? "curPlayer" : "player") == Own;
        }

        // The game puts some of them into the room only after progress that a test save does not have.
        internal static void PlaceMissing(Vector2 beside)
        {
            int at = 0;
            _found.Clear();
            foreach (var type in Keepers.Values.Distinct())
            {
                at++;
                if (type == typeof(TrophyShelf) || SceneThings.One(type) != null) continue;
                var prefab = (GameObject)AccessTools.Property(type, "Prefab").GetValue(null, null);
                UnityEngine.Object.Instantiate(prefab, beside + new Vector2(1.5f * at - 4f, 1.5f), Quaternion.identity);
                Plugin.Log.LogInfo($"[MenuSweep] {type.Name} is not in this room, made one");
            }
        }

        /// <summary>Things to choose from, on the own (sandbox) save.</summary>
        internal static void Prepare()
        {
            foreach (string id in new[] { NewBasic, "FireDash", "UseEarthAxe" })
            {
                if (!GameDataManager.gameData.skillDataDictionary.ContainsKey(id))
                    GameDataManager.gameData.skillDataDictionary[id] = new GameData.StoredSkillData();
                GameDataManager.gameData.skillDataDictionary[id].isUnlocked = true;
                Own.skillsDict[id].isUnlocked = true;
            }
            Outfit.UnlockOutfit(NewOutfit, true);
            foreach (string id in LootManager.completeItemDict.Keys.ToList()) GameDataManager.gameData.UpdateItemDataEntry(id, true);
            GameDataManager.Save(false, false);
        }

        // -- What is open on this screen ---------------------------------------------------------------

        private static T? RoomMenu<T>(string field, int slot) where T : Component
        {
            var room = MenuDriver.Static<PlayerRoomUI>(typeof(PlayerRoomUI), "currentUI");
            if (room == null) return null;
            var all = MenuDriver.Get<T[]>(room, field);
            return all != null && slot < all.Length ? all[slot] : null;
        }

        private static T Room<T>(string field) where T : Component =>
            RoomMenu<T>(field, InputCapture.LocalSlot) ?? throw new InvalidOperationException(field + " do not exist");

        private static bool Active(Component? menu) => menu != null && MenuDriver.Get<bool>(menu, "isActive");
        private static OptionsMenu? Options => GameUI.pauseMenu != null ? PauseMenuSettingsPatch.GameOptions(GameUI.pauseMenu) : null;
        private static bool OptionsOpen => GameUI.pauseMenu != null && GameUI.pauseMenu.paused && Options != null && Options.gameObject.activeInHierarchy;
        private static RunHistoryUI? History => MenuDriver.Static<RunHistoryUI>(typeof(RunHistoryUI), "instance");
        private static bool Equipment(Player? wizard) => wizard != null && wizard.lowerHUD != null && MenuDriver.Get<bool>(wizard.lowerHUD, "equipMenuActive");

        /// <summary>The own wizard stands still because of a menu that its player has opened.</summary>
        internal static bool HoldsOwn => Equipment(Own) || (GameUI.pauseMenu != null && GameUI.pauseMenu.paused);

        private static bool MapOpen => MinimapFullscreen.Instance != null && MinimapFullscreen.Instance.IsActive;

        /// <summary>Every menu that is open on this screen, with the wizard it belongs to.</summary>
        internal static List<string> OpenNow()
        {
            var open = new List<string>();
            for (int slot = 0; slot < GameController.playerScripts.Length; slot++)
            {
                if (Active(RoomMenu<SpellBookUI>("spellBooks", slot))) open.Add("spells:P" + slot);
                if (Active(RoomMenu<WardrobeUI>("wardrobes", slot))) open.Add("wardrobe:P" + slot);
                if (Active(RoomMenu<RelicChestUI>("relicChests", slot))) open.Add("relics:P" + slot);
                if (Active(RoomMenu<LoadoutUI>("loadouts", slot))) open.Add("loadout:P" + slot);
                if (Equipment(GameController.playerScripts[slot])) open.Add("equipment:P" + slot);
            }
            if (Active(History)) open.Add("history");
            if (MapOpen) open.Add("map");
            if (GameUI.dialogManager != null && GameUI.dialogManager.IsActive) open.Add("dialogue");
            if (GameUI.pauseMenu != null && GameUI.pauseMenu.paused) open.Add("pause");
            if (OptionsOpen) open.Add("options");
            if (ConfirmHandlerUI.RequestInProgress) open.Add("question");
            if (SettingsMenu.IsOpen) open.Add("settings");
            if (LobbyScreen.IsOpen) open.Add("lobby");
            return open;
        }

        private static bool IsOpen(string menu)
        {
            int own = InputCapture.LocalSlot;
            switch (menu)
            {
                case "spells": return Active(RoomMenu<SpellBookUI>("spellBooks", own));
                case "wardrobe": return Active(RoomMenu<WardrobeUI>("wardrobes", own));
                case "relics": return Active(RoomMenu<RelicChestUI>("relicChests", own));
                case "loadout-save":
                case "loadout-equip": return Active(RoomMenu<LoadoutUI>("loadouts", own));
                case "history": return Active(History);
                case "equipment": return Equipment(Own);
                case "map": return MapOpen;
                case "pause": return GameUI.pauseMenu.paused;
                case "settings": return SettingsMenu.IsShown;
                default: throw new ArgumentException("unknown menu " + menu);
            }
        }

        // -- Open and close ----------------------------------------------------------------------------

        internal IEnumerator Open(string menu)
        {
            switch (menu)
            {
                case "equipment": yield return MenuDriver.Repeat("equipment opens", 4, () => _do.Tap("EquipMenu"), () => IsOpen(menu)); break;
                case "map": yield return MenuDriver.Repeat("map opens", 3, () => _do.Tap("Map"), () => IsOpen(menu)); break;
                case "pause": yield return MenuDriver.Repeat("pause menu opens", 3, () => _do.Tap("Menu"), () => IsOpen(menu)); break;
                case "settings":
                    yield return Open("pause");
                    yield return ToMultiplayer();
                    break;
                case "history": yield return MenuDriver.Repeat("run history shows up", 6, () => _do.Push(Vector2.up), () => IsOpen(menu)); break;
                default:
                    // First a talk, then the menu.
                    yield return MenuDriver.Repeat(menu + " opens", 25, () => Talk(menu), () => IsOpen(menu));
                    break;
            }
            yield return 0.6f; // it slides in
        }

        private IEnumerator Talk(string menu)
        {
            yield return _do.Tap(GameUI.dialogManager.IsActive ? "Confirm" : "Interact");
            for (int i = 0; i < 6 && !IsOpen(menu); i++) yield return 0.1f;
        }

        internal IEnumerator Close(string menu)
        {
            if (menu == "history") yield return MenuDriver.Repeat("run history goes away", 6, () => _do.Push(Vector2.down), () => !IsOpen(menu));
            else if (menu == "equipment") yield return MenuDriver.Repeat("equipment closes", 3, () => _do.Tap("EquipMenu"), () => !IsOpen(menu));
            else if (menu == "map") yield return MenuDriver.Repeat("map closes", 3, () => _do.Tap("Map"), () => !IsOpen(menu));
            else yield return CancelAll();
            if (menu == "relics" && _relicChosen)
            {
                _relicChosen = false;
                yield return MenuDriver.Until("notice that names the relic", 4f,
                    () => Own.newItemNoticeUI != null && MenuDriver.Get<bool>(Own.newItemNoticeUI, "animPlaying"));
            }
            yield return 0.5f;
        }

        /// <summary>Out of everything, also after something went wrong.</summary>
        internal IEnumerator CancelAll() => MenuDriver.Repeat("everything closes", 12, () => _do.Tap(MapOpen ? "Map" : "Cancel"), () => OpenNow().Count == 0);

        // -- Use ----------------------------------------------------------------------------------------

        internal IEnumerator Use(string menu)
        {
            switch (menu)
            {
                case "spells": return Spells();
                case "wardrobe": return Wardrobe();
                case "relics": return Relics();
                case "loadout-save": return SaveLoadout();
                case "loadout-equip": return EquipLoadout();
                case "history": return RunHistory();
                case "equipment": return EquipmentMenu();
                case "map": return WalkUnderMap();
                case "pause": return Pause();
                default: throw new ArgumentException("unknown menu " + menu);
            }
        }

        private static void Must(bool good, string otherwise)
        {
            if (!good) throw new TimeoutException(otherwise);
        }

        // The map lies over the game: its wizard goes on obeying.
        private IEnumerator WalkUnderMap()
        {
            foreach (var way in new[] { Vector2.right, Vector2.left, Vector2.down, Vector2.up }) yield return _do.Walk(way, 0.4f);
            Must(IsOpen("map"), "the map closed by itself");
        }

        private IEnumerator Spells()
        {
            var book = Room<SpellBookUI>("spellBooks");
            Func<int> page = () => Convert.ToInt32(AccessTools.Field(typeof(SpellBookUI), "currentFocus").GetValue(book));
            Func<string> card = () => MenuDriver.Get<Player.SkillState>(book, "currentSkill")?.skillID ?? "";
            Must(page() == PlayerPage, "the spell book does not begin with what is equipped");

            // The first card is the basic arcana. Take another one.
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("card of the basic arcana", 4f, () => page() == InfoPage && !book.InTransition);
            var ways = new[] { Vector2.down, Vector2.right };
            int tries = 0;
            yield return MenuDriver.Repeat("card of " + NewBasic, 24, () => _do.Push(ways[tries++ / 12]), () => card() == NewBasic);
            yield return MenuDriver.Until("page turned", 3f, () => !book.InTransition);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until(NewBasic + " equipped", 3f, () => Own.GetBasicSkill()?.skillID == NewBasic);
            yield return 1f; // its animation
            yield return MenuDriver.Repeat("back to the equipped arcana", 4, () => _do.Tap("Cancel"), () => page() == PlayerPage);

            // By element.
            yield return MenuDriver.Repeat("line of all arcana", 4, () => _do.Push(Vector2.down), () => MenuDriver.Get<int>(book, "currentPlayerIndex") == AllArcana);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("page of the elements", 4f, () => page() == ElementPage && !book.InTransition);
            yield return MenuDriver.Repeat("page of an element's arcana", 8, () => Element(book), () => page() != ElementPage);
            yield return MenuDriver.Repeat("card of an arcana of the element", 4, () => _do.Tap("Confirm"), () => page() == InfoPage);
        }

        private IEnumerator Element(SpellBookUI book)
        {
            yield return _do.Push(Vector2.down);
            yield return MenuDriver.Until("element turned", 3f, () => !book.InTransition);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("page turned", 3f, () => !book.InTransition);
        }

        private IEnumerator Wardrobe()
        {
            var wardrobe = Room<WardrobeUI>("wardrobes");
            string before = Own.outfitID;
            yield return MenuDriver.Repeat("outfit " + NewOutfit, 12, () => TurnRight(wardrobe), () => Shown(wardrobe) == NewOutfit);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until(NewOutfit + " put on instead of " + before, 3f, () => Own.outfitID == NewOutfit);
        }

        private IEnumerator TurnRight(WardrobeUI wardrobe)
        {
            yield return _do.Push(Vector2.right);
            yield return MenuDriver.Until("wardrobe turned", 4f, () =>
                Mathf.Approximately(MenuDriver.Get<float>(wardrobe, "currentAngle"), MenuDriver.Get<float>(wardrobe, "targetAngle")));
        }

        private static string Shown(WardrobeUI wardrobe) =>
            MenuDriver.Get<List<Outfit>>(wardrobe, "availableOutfitList")[MenuDriver.Get<int>(wardrobe, "currentOutfitIndex")].outfitID;

        private IEnumerator Relics()
        {
            var chest = Room<RelicChestUI>("relicChests");
            Func<int> page = () => Convert.ToInt32(AccessTools.Field(typeof(RelicChestUI), "currentFocus").GetValue(chest));
            // Not "currentID": the game sets that one only for a relic that was taken.
            Func<string> card = () => MenuDriver.Get<List<string>>(chest, "currentSelectionList")
                [MenuDriver.Get<int>(chest, "currentStartIndex") + MenuDriver.Get<int>(chest, "currentSelectionIndex")];
            yield return _do.Push(Vector2.down); // another kind
            yield return MenuDriver.Repeat("relics of a kind", 3, () => _do.Tap("Confirm"), () => page() == 1);
            yield return 0.6f;
            string first = card();
            yield return _do.Push(Vector2.right);
            string relic = card();
            Must(relic != first, "Right does not move in the relics");
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until(relic + " chosen", 3f, () => Own.designatedItemID == relic);
            _relicChosen = true;
        }

        private IEnumerator SaveLoadout()
        {
            var menu = Room<LoadoutUI>("loadouts");
            yield return _do.Push(Vector2.down);
            Must(MenuDriver.Get<int>(menu, "curNavIndex") != 0, "Down does not move in the loadouts");
            yield return MenuDriver.Repeat("first loadout", 6, () => _do.Push(Vector2.up), () => MenuDriver.Get<int>(menu, "curNavIndex") == 0);
            yield return _do.Tap("Interact");
            yield return SayYes(menu);
            Must(MenuDriver.Get<bool>(menu, "isDirty"), "the loadout was not stored");
        }

        private IEnumerator EquipLoadout()
        {
            var menu = Room<LoadoutUI>("loadouts");
            string before = Own.GetBasicSkill().skillID;
            yield return MenuDriver.Repeat("first loadout", 6, () => _do.Push(Vector2.up), () => MenuDriver.Get<int>(menu, "curNavIndex") == 0);
            yield return _do.Tap("Confirm");
            yield return SayYes(menu);
            yield return MenuDriver.Until("stored loadout equipped instead of " + before, 3f, () => Own.GetBasicSkill()?.skillID != before);
        }

        // The question starts at "No".
        private IEnumerator SayYes(LoadoutUI menu)
        {
            yield return MenuDriver.Until("question about the loadout", 3f, () => MenuDriver.Get<bool>(menu, "confirmVisible"));
            yield return 0.3f;
            yield return MenuDriver.Repeat("\"yes\" to the loadout", 4, () => _do.Push(Vector2.down),
                () => MenuDriver.Get<Text>(menu, "yesText").color == Globals.uiSelectedColor);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("question answered", 3f, () => !MenuDriver.Get<bool>(menu, "confirmVisible"));
        }

        // Deleting the list needs "yes" three times; here the answer is no.
        private IEnumerator RunHistory()
        {
            yield return MenuDriver.Repeat("question about the list", 3, () => _do.Tap("Interact"), () => ConfirmHandlerUI.RequestInProgress);
            yield return SayNo();
        }

        private IEnumerator SayNo()
        {
            Must(!MenuDriver.Static<bool>(typeof(ConfirmHandlerUI), "confirmationStatus"), "the question starts at \"yes\"");
            yield return _do.Push(Vector2.down);
            yield return _do.Push(Vector2.up);
            yield return MenuDriver.Repeat("question answered with no", 3, () => _do.Tap("Cancel"), () => !ConfirmHandlerUI.RequestInProgress);
        }

        private IEnumerator EquipmentMenu()
        {
            var menu = MenuDriver.Get<EquipMenu>(Own.lowerHUD, "equipMenu");
            Func<int> at = () => MenuDriver.Get<int>(menu, "navigationIndex");
            string before = ScenarioGates.LoadoutOf(Own);
            // The two arcana that may change places, there and back.
            for (int swap = 0; swap < 2; swap++)
            {
                yield return MenuDriver.Repeat("third arcana", 8, () => _do.Push(Vector2.right), () => at() == 2);
                yield return _do.Tap("Confirm");
                Must(MenuDriver.Get<bool>(menu, "currentlySwapping"), "Confirm does not pick up the arcana");
                yield return _do.Push(Vector2.right);
                Must(at() == 3, "Right does not move in the equipment menu");
                yield return _do.Tap("Confirm");
                bool swapped = ScenarioGates.LoadoutOf(Own) != before;
                Must(swapped == (swap == 0), swap == 0 ? "the arcana did not change places" : "the arcana did not change back");
            }
            var relics = MenuDriver.Get<InventoryMenu>(Own.lowerHUD, "inventoryMenu");
            var outfit = MenuDriver.Get<OutfitMenu>(Own.lowerHUD, "outfitMenu");
            // The outfit is above the arcana, the relics are below.
            yield return _do.Push(Vector2.up);
            Must(MenuDriver.Get<bool>(outfit, "hasFocus"), "the outfit cannot be reached");
            yield return _do.Push(Vector2.down);
            Must(MenuDriver.Get<bool>(menu, "hasFocus"), "Down does not lead from the outfit to the arcana");
            yield return _do.Push(Vector2.down);
            // The arena takes all relics away; the game then stays at the arcana.
            bool any = MenuDriver.Get<int>(relics, "itemCount") > 0;
            Must(any || GameController.pvpOn, "the wizard has no relic to look at");
            Must(MenuDriver.Get<bool>(relics, "hasFocus") == any, any ? "the relics cannot be reached" : "the empty relics take the selection");
            if (any) yield return _do.Push(Vector2.up);
            Must(MenuDriver.Get<bool>(menu, "hasFocus"), "Up does not lead from the relics to the arcana");
        }

        private static int PauseAt => MenuDriver.Get<int>(GameUI.pauseMenu, "currentIndex");
        private IEnumerator ToEntry(int index) =>
            MenuDriver.Repeat("entry " + index + " of the pause menu", 8, () => _do.Push(Vector2.down), () => PauseAt == index);

        private IEnumerator ToMultiplayer()
        {
            int at = Array.IndexOf(PauseMenuChoice.Entries(), "Multiplayer");
            Must(at >= 0, "no multiplayer entry in the pause menu");
            yield return ToEntry(at);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("multiplayer settings open", 3f, () => SettingsMenu.IsShown);
            yield return 0.3f;
        }

        private IEnumerator Pause()
        {
            yield return ToMultiplayer();
            yield return ChangeSetting();
            yield return MenuDriver.Repeat("multiplayer settings close", 3, () => _do.Tap("Cancel"), () => !SettingsMenu.IsOpen);
            Must(GameUI.pauseMenu.paused, "the pause menu went away with the multiplayer settings");

            yield return ToEntry(TitleAt);
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("question about leaving", 3f, () => ConfirmHandlerUI.RequestInProgress);
            yield return 0.3f;
            yield return SayNo();
            Must(GameUI.pauseMenu.paused, "the pause menu went away with the question");

            yield return ToEntry(OptionsAt);
            yield return MenuDriver.Repeat("options open", 3, () => _do.Tap("Confirm"), () => OptionsOpen);
            yield return 0.3f;
            var options = Options!;
            Func<int> at = () => MenuDriver.Get<int>(options, "currentIndex");
            yield return MenuDriver.Repeat("volume of the sounds", 20, () => _do.Push(Vector2.down), () => at() == SoundSlider);
            var volume = MenuDriver.Get<Slider>(options, "sfxVolume");
            float before = volume.value;
            yield return _do.Push(Vector2.left);
            if (volume.value == before) yield return _do.Push(Vector2.right); // it was at its end
            Must(volume.value != before, "the volume does not change");
            yield return MenuDriver.Repeat("line of the key bindings", 20, () => _do.Push(Vector2.down), () => at() == KeyBindings);
            var keys = MenuDriver.Get<ConfigMenu>(options, "configMenu");
            yield return _do.Tap("Confirm");
            yield return MenuDriver.Until("key bindings open", 3f, () => MenuDriver.Get<bool>(keys, "isActive"));
            int key = MenuDriver.Get<int>(keys, "currentIndex");
            yield return _do.Push(Vector2.down);
            Must(MenuDriver.Get<int>(keys, "currentIndex") != key, "Down does not move in the key bindings");
            yield return MenuDriver.Repeat("key bindings close", 3, () => _do.Tap("Cancel"), () => !MenuDriver.Get<bool>(keys, "isActive"));
            if (OptionsOpen) yield return MenuDriver.Repeat("options close", 3, () => _do.Tap("Cancel"), () => !OptionsOpen);
            Must(GameUI.pauseMenu.paused, "the pause menu went away with the options");
        }

        /// <summary>In the mod's own settings page: a switch there and back.</summary>
        internal IEnumerator ChangeSetting()
        {
            bool before = Settings.GetBool(RecorderSetting);
            yield return MenuDriver.Repeat("the recorder's line", 40, () => _do.Push(Vector2.down), () => SettingsMenu.FocusedId == RecorderSetting);
            yield return _do.Push(Vector2.right);
            Must(Settings.GetBool(RecorderSetting) != before, "Right does not change the setting");
            yield return _do.Tap("Confirm");
            Must(Settings.GetBool(RecorderSetting) == before, "Confirm does not change the setting back");
        }
    }
}
#endif
