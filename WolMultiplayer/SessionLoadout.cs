using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Keeps every player's own save their own during a session.
    //
    // The game pairs wizard number N with entry N of the save. In a session wizard N can be
    // anybody, so: the own wizard always uses entry 0 (the solo loadout), whatever its slot, and
    // the others use data from PlayerConfigSync that never stays in the save.
    //
    // The rest of the save is one per player, but the game adds to it whatever any wizard does. In a
    // session that would be other people's deeds: an arcana another player unlocks, their deaths and
    // falls, their build in the list of best runs. What the group does together (enemies and bosses
    // defeated, platinum found) belongs to everybody, as in couch co-op. The same with achievements (OwnAchievements.cs).
    //
    // The patches go in when the first session starts, not with the other deferred patches: a
    // host may play for a while before the first guest connects. If one of them is missing there
    // is no online play, because the save could then take in another player's loadout.
    [ModFeature]
    internal static class SessionLoadout
    {
        // Remembered after a disconnect: the game still saves once on its way back to the title.
        internal static int OwnSlot => NetManager.LastOwnSlot;

        internal static PlayerData? Solo => GameDataManager.gameData?.playerData?[0];

        // Set while a wizard of another player is being dressed.
        internal static bool RemoteEquipScope { get; private set; }

        // Player.Start creates the portrait after the arcana, just before outfit and relic.
        internal static bool HasStarted(Player? p) =>
            p != null && p.assignedSkills != null && p.playerMinimapPortrait != null;

        // Null while it does not exist or has not finished starting.
        internal static Player? OwnWizard()
        {
            var players = GameController.playerScripts;
            var own = players != null && OwnSlot < players.Length ? players[OwnSlot] : null;
            return HasStarted(own) && own!.outfitID != "default" ? own : null;
        }

        // Without one in the arena, where the game takes relics away.
        internal static bool HasRelic(Player p) =>
            !string.IsNullOrEmpty(p.designatedItemID) && p.designatedItemID != "default";

        // Nobody carries a relic in versus: Player.Start leaves a wizard without any there, and the loadout screen gives none.
        // In the game every wizard is made there, because the title screen removes the old ones. In a session one can come from
        // elsewhere: a guest whose connection stood still while the host went over the title screen gets both scenes at once
        // and loads only the last. All screens empty all wizards, so that they agree.
        private static void OnSceneLoaded(string scene)
        {
            var players = GameController.playerScripts;
            if (!NetManager.SessionActive || !scene.Contains("PvP") || players == null) return;
            foreach (var wizard in players)
                if (wizard != null && wizard.inventory != null && wizard.inventory.Count > 0)
                    wizard.inventory.ClearInventory(false, false, false, false);
        }

        internal const string HarmonyId = "dev.wol.multiplayer.sessionloadout";
        private static bool _tried;
        private static bool _protected;
#if DEBUG
        /// <summary>For alone-refused: the guard of this method is not found, as after an update of the game.</summary>
        internal static string FailsAt = "";
        internal static bool Protected => _protected;

        /// <summary>For alone-refused: as at the start of the game, so that a first session can be had twice.</summary>
        internal static void TakeBack()
        {
            new Harmony(HarmonyId).UnpatchSelf();
            _tried = _protected = false;
        }
#endif

        // Before every stage that uses the connection.
        private static void Init(ConfigFile cfg) => Pump.Add(95, "save protection", Tick);

        // The first run is in the frame that started the session, so on a failure the session
        // is over before anyone could join or any scene could load.
        private static void Tick()
        {
            if (!NetManager.SessionActive) return;
            if (!_tried)
            {
                _tried = true;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    ApplyPatches();
                    _protected = true;
                    Plugin.Log.LogInfo($"[Save] Protection active: a session only writes the own loadout ({clock.ElapsedMilliseconds} ms).");
                }
                catch (Exception e) { Plugin.Log.LogError($"[Save] Protection FAILED, online play is off: {e}"); }
            }
            if (_protected || NetManager.State == ConnectionState.Idle) return;
            NetManager.Disconnect();
            GameUI.BroadcastNoticeMessage(
                "Online play is off: your save could not be protected. Please update the mod.");
        }

        private static void ApplyPatches()
        {
            var h = new Harmony(HarmonyId);
            Guard(h, typeof(GameData), nameof(GameData.SavePlayerData), nameof(SavePrefix), nameof(SaveFinalizer));
            Guard(h, typeof(Player), nameof(Player.Start), nameof(StartPrefix), nameof(StartFinalizer));
            Guard(h, typeof(Player), nameof(Player.EquipOutfit), nameof(EquipPrefix), nameof(EquipFinalizer));
            Guard(h, typeof(Outfit), nameof(Outfit.OutfitIsAvailable), nameof(OutfitAvailablePrefix));
            Guard(h, typeof(Outfit), nameof(Outfit.OutfitIsInUse), nameof(OutfitInUsePrefix));
            Guard(h, typeof(GameVars), nameof(GameVars.GetLoadouts), nameof(GetLoadoutsPrefix));
            Guard(h, typeof(GameVars), nameof(GameVars.SetLoadoutEntry), nameof(SetLoadoutEntryPrefix));
            Guard(h, typeof(Player), nameof(Player.PickUpSkill), nameof(PickUpPrefix), nameof(PickUpFinalizer));
            Guard(h, typeof(Player), nameof(Player.HandleSkillUnlock), nameof(UnlockPrefix), null, typeof(Player.SkillState), typeof(bool));
            foreach (string state in new[] { nameof(Player.DeadState), nameof(Player.PlayerFallState) })
                Guard(h, AccessTools.Inner(typeof(Player), state), "OnEnter", nameof(MishapPrefix), nameof(MishapFinalizer));
            Guard(h, typeof(GameData.GameStats), nameof(GameData.GameStats.UpdateIntStatValue), nameof(StatPrefix));
            Guard(h, typeof(RunHistoryEntry), nameof(RunHistoryEntry.Save), nameof(OnlyOwnPrefix), nameof(OnlyOwnFinalizer));
            Guard(h, typeof(AchievementManager), nameof(AchievementManager.HoldingFourCursed), nameof(OnlyOwnPrefix), nameof(OnlyOwnFinalizer));
            Guard(h, typeof(AchievementManager), nameof(AchievementManager.UnlockAchievement), nameof(AchievementPrefix));
        }

        // Throws unless the patch is really in place.
        private static void Guard(Harmony h, Type type, string method, string prefix, string? finalizer = null,
            params Type[] parameters)
        {
#if DEBUG
            if (method == FailsAt) method += "Gone";
#endif
            MethodInfo target = AccessTools.Method(type, method, parameters.Length > 0 ? parameters : null);
            h.Patch(target,
                prefix: new HarmonyMethod(typeof(SessionLoadout), prefix),
                finalizer: finalizer != null ? new HarmonyMethod(typeof(SessionLoadout), finalizer) : null);
            Patches info = Harmony.GetPatchInfo(target);
            if (info == null || !Contains(info.Prefixes, prefix) ||
                (finalizer != null && !Contains(info.Finalizers, finalizer)))
                throw new InvalidOperationException($"{type.Name}.{method} could not be guarded");
        }

        private static bool Contains(System.Collections.Generic.IEnumerable<Patch> patches, string name)
        {
            foreach (var patch in patches)
                if (patch.owner == HarmonyId && patch.PatchMethod.Name == name) return true;
            return false;
        }

        // Start reads entry [playerID], which on this machine is not that player's. It gets the
        // right loadout for as long as it runs; the finalizer puts the real entry back, also
        // when Start throws, so the save never holds foreign data.
        private static void StartPrefix(Player __instance, out PlayerData? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return;
            // A save written without the mod has two entries, and the game reads entry [playerID].
            var data = GameDataManager.gameData;
            data.playerData = SlotEntries.Widen(data.playerData, NetManager.MaxSlots, () => new PlayerData());
            var entries = data.playerData;
            int slot = __instance.playerID;
            __state = entries[slot] ?? new PlayerData();
            entries[slot] = slot == OwnSlot ? entries[0] : PlayerConfigSync.StartDataOf(slot);
        }

        private static void StartFinalizer(Player __instance, PlayerData? __state)
        {
            if (__state != null) GameDataManager.gameData.playerData[__instance.playerID] = __state;
        }

        private sealed class SaveSwap
        {
            public Player[] ActivePlayers = null!;
            public string? KeepRelic;
        }

        // SavePlayerData writes activePlayers[i] into entry i. With only the own wizard in that
        // list it writes entry 0 and nothing else. No own wizard means nothing to save: a wizard
        // that has not finished starting would be saved as the default loadout.
        private static bool SavePrefix(out SaveSwap? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return true;
            var own = OwnWizard();
            if (own == null) return false;
            __state = new SaveSwap { ActivePlayers = GameController.activePlayers };
            if (!HasRelic(own)) __state.KeepRelic = Solo!.designatedItemName;
            GameController.activePlayers = new[] { own };
            return true;
        }

        private static void SaveFinalizer(SaveSwap? __state)
        {
            if (__state == null) return;
            GameController.activePlayers = __state.ActivePlayers;
            if (__state.KeepRelic != null) Solo!.designatedItemName = __state.KeepRelic;
        }

        private static void EquipPrefix(Player __instance, ref string newOutfitID, out bool __state)
        {
            __state = false;
            if (!NetManager.SessionActive) return;
            if (__instance.playerID != OwnSlot) RemoteEquipScope = __state = true;
            // The game dresses a new wizard 2 as "Patience", which would end up in the solo save.
            else if (!Globals.IsMuseum && (newOutfitID == "default" || !Outfit.OutfitExists(newOutfitID)))
                newOutfitID = "Hope";
        }

        private static void EquipFinalizer(bool __state)
        {
            if (__state) RemoteEquipScope = false;
        }

        /// <summary>Does something with the outfit of a wizard, also if it is another player's and this save has not unlocked it.</summary>
        internal static void WithAnyOutfit(Player wizard, System.Action act)
        {
            bool before = RemoteEquipScope;
            RemoteEquipScope |= IsOthers(wizard);
            try { act(); }
            finally { RemoteEquipScope = before; }
        }

        // EquipOutfit refuses outfits this save has not unlocked; the owner has.
        private static bool OutfitAvailablePrefix(string __0, ref bool __result)
        {
            if (!RemoteEquipScope) return true;
            // The one behind the last boss is in the game's list only for a save that has won it.
            __result = Outfit.OutfitExists(__0) || __0 == Outfit.normalID;
            return false;
        }

        // The game gives each outfit to one wizard only, because both share a save.
        private static bool OutfitInUsePrefix(ref bool __result)
        {
            if (!NetManager.SessionActive) return true;
            __result = false;
            return false;
        }

        // Saved loadout presets: 0 is the solo set, any other number the couch partner's.
        private static void GetLoadoutsPrefix(ref int __0) => __0 = PresetOwner(__0);
        private static void SetLoadoutEntryPrefix(ref int __2) => __2 = PresetOwner(__2);
        private static int PresetOwner(int playerID) =>
            NetManager.SessionActive && playerID == OwnSlot ? 0 : playerID;

        internal static bool IsOthers(Player wizard) => NetManager.SessionActive && wizard.playerID != OwnSlot;

        // Every screen plays every pickup, and one of a signature arcana unlocks it for good. The arcana
        // the last boss gives is unlocked without a pickup, for the own wizard (EndingSync): that stays.
        private static bool _othersPickup;

        private static void PickUpPrefix(Player __instance, out bool __state)
        {
            __state = _othersPickup;
            _othersPickup = IsOthers(__instance);
        }

        private static void PickUpFinalizer(bool __state) => _othersPickup = __state;

        private static bool UnlockPrefix() => !_othersPickup;

        // Deaths and falls are counted where a wizard enters the state.
        // A death that this player's save already has does not count again.
        private static bool _uncounted;

        internal static readonly OwnDeath OwnDeath = new OwnDeath();

        private static void MishapPrefix(object __instance, out bool __state)
        {
            __state = _uncounted;
            bool others = IsOthers(__instance is Player.PlayerFallState falls ? falls.parent : ((Player.DeadState)__instance).parent);
            bool ownDeath = !others && __instance.GetType().Name == "DeadState" && NetManager.IsConnected && !NetManager.IsHost;
            _uncounted = others || (ownDeath && !OwnDeath.IsNew());
        }

        private static void MishapFinalizer(bool __state) => _uncounted = __state;

        private static bool StatPrefix() => !_uncounted;

        /// <summary>Does something that happened before this player came, or that this save has counted already: it does not count again.</summary>
        internal static void Uncounted(Action act)
        {
            bool before = _uncounted;
            _uncounted = true;
            try { act(); }
            finally { _uncounted = before; }
        }

        private static bool AchievementPrefix(Achievement __0) => OwnAchievements.May(__0);

        // For what looks at one of the active wizards, or at all of them: every place holds the own one.
        // The list of best runs takes the wizard of the co-op "winner", which can be any slot.
        private static bool OnlyOwnPrefix(out Player[]? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return true;
            var own = OwnWizard();
            if (own == null) return false;
            __state = GameController.activePlayers;
            var everywhere = new Player[NetManager.MaxSlots];
            for (int i = 0; i < everywhere.Length; i++) everywhere[i] = own;
            GameController.activePlayers = everywhere;
            return true;
        }

        private static void OnlyOwnFinalizer(Player[]? __state)
        {
            if (__state != null) GameController.activePlayers = __state;
        }
    }
}
