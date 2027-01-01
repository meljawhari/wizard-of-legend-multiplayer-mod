using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Place = Compass.CompassIndicatorType;

namespace WolMultiplayer
{
    // Numbers that the game counts on every screen for itself, so that they drift apart, and that a player
    // who joins or comes back would count from zero: the clocks of the floor and the run, the times
    // of the floors before, the enemies defeated, the potions bought, the merchants met and the map.
    // The host sends its own (MsgType.RunNumbers) and guests take them over.
    //
    // Also whether the hub has the crates that stand by the boss rush until this save has beaten three bosses. They stop a
    // wizard, and a guest that did not have them was held by nothing it could see. Who sells there is still each save's own.
    //
    // And what the relic is worth that grows with each boss beaten without a hit (DamageUpWithBossPerfect). Every screen judged by the health that it
    // knew, and one that came back into the fight never calls it perfect: the host's blows then did more than the guest was shown.
    //
    // The map is one for the whole party: in the game's own two player mode every wizard opens it for both. It
    // also counts, a relic does more damage the more of it is open. So on a guest only the host's list opens it.
    // The same for the shops and the like on it: finding one opens a shortcut portal as well. A wizard that passed at the edge
    // of a shop could find it on the guest's screen alone (rooms-ice-1 2026-12-27_22-40-30, 186.8 s).
    //
    // A running clock may differ by the way the news takes, one that stands may not: summaries and the list of best runs show it. So a
    // guest's clock stands while the host's does, and from the call for the next level until that one loads no clock runs.
    [ModFeature]
    internal static class RunNumbersSync
    {
        private const float LookSec = 0.25f;
        private const float RepeatSec = 1f; // for who joins, and the clocks
        private const float ClockDriftSec = 0.25f; // smaller steps of a running clock are not worth a jump
        private const string PieceName = "MinimapSection";
        private const int RushEntry = 1; // RunHistoryEntry.gameMode: 0 usual, 1 boss rush, 2 endless

        // Every one of these belongs to an object that can come and go: its own message brings it.
        private static readonly Place[] Moving = { Place.Arcana, Place.Relic, Place.HealthPowerup, Place.TreasureChest };

        private static readonly AccessTools.FieldRef<MinimapSection, MeshRenderer> Picture =
            AccessTools.FieldRefAccess<MinimapSection, MeshRenderer>("meshRenderer");
        private static readonly AccessTools.FieldRef<MinimapSection, bool> WalkedOn =
            AccessTools.FieldRefAccess<MinimapSection, bool>("revealedByPlayer");

        private static readonly System.Reflection.FieldInfo Shortcuts = AccessTools.Field(typeof(PortalManager), "portDict");
        private static readonly System.Reflection.FieldInfo AtStart = AccessTools.Field(typeof(PortalManager), "redirPortal");

        private static MinimapSection[]? _pieces; // of this floor

        // host
        private static byte[]? _sent; // without the clocks
        private static float _nextLook, _nextRepeat;

        private static HubEventHandler? _hub; // the one that is loaded here
        private static GameObject? _crates;   // its
        private static bool? _hostCleared;    // guest

        /// <summary>Whether Nox stands there on this screen, and not the jeweler. Null: not in the hub.</summary>
        internal static bool? NoxIsThere => _hub == null ? (bool?)null : _hub.noxArea.activeSelf && !_hub.jewelerArea.activeSelf;

        /// <summary>Whether they stand on this screen. Null: not in the hub.</summary>
        internal static bool? CratesStand => _crates == null ? (bool?)null : _crates.activeSelf;

        private static RunNumbers? _latest; // guest: not shown yet
        private static int? _defeated;      // guest: the host's count on this floor
        private static RunNumbers? _standing;       // guest: the host's clocks stand at these
        private static RunHistoryEntry? _rushEntry; // guest: of the boss rush just won, with the own time still

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.RunNumbers, (from, data) =>
            {
                _latest = RunNumbersWire.Read(data);
                _hostCleared = _latest.Cleared;
                GuestTake();
            });
            NetManager.Handle(MsgType.RunDeeds, (from, data) => { if (Hosting) Deeds |= RunDeeds.Read(data); });
            Pump.Add(653, "run numbers", () => Tick());
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(MinimapSection), "OnTriggerEnter2D"),
                prefix: new HarmonyMethod(typeof(RunNumbersSync), nameof(OwnMapPrefix)));
            h.Patch(AccessTools.Method(typeof(CompassIndicatorTrigger), "OnTriggerEnter2D"),
                prefix: new HarmonyMethod(typeof(RunNumbersSync), nameof(OwnPlacePrefix)));
            h.Patch(AccessTools.Method(typeof(GameController), "LoadLevel"),
                prefix: new HarmonyMethod(typeof(RunNumbersSync), nameof(GuestLeaves)),
                postfix: new HarmonyMethod(typeof(RunNumbersSync), nameof(StopWhileLeaving)));
            h.Patch(AccessTools.Method(typeof(RunData), "AddTimeStamp"),
                prefix: new HarmonyMethod(typeof(RunNumbersSync), nameof(OwnTimeStampPrefix)));
            h.Patch(AccessTools.Method(typeof(RunHistoryEntry), "Save"),
                postfix: new HarmonyMethod(typeof(RunNumbersSync), nameof(RunSaved)));
            h.Patch(AccessTools.Method(typeof(PortalManager), "CreateDirectedPortal"),
                prefix: new HarmonyMethod(typeof(RunNumbersSync), nameof(OnePortalPrefix)));
            h.Patch(AccessTools.Method(typeof(DamageUpWithBossPerfect), "OnBossPerfect"),
                prefix: new HarmonyMethod(typeof(RunNumbersSync), nameof(HostCallsItPerfect)));
            h.Patch(AccessTools.Method(typeof(HubEventHandler), "ToggleBossRushArea"),
                postfix: new HarmonyMethod(typeof(RunNumbersSync), nameof(HubIsReady)));
            foreach (var asks in new[] { AccessTools.Method(typeof(HubEventHandler), "ToggleNoxArea"), AccessTools.Method(typeof(LoopNpc), "Start") })
                h.Patch(asks, transpiler: new HarmonyMethod(typeof(RunNumbersSync), nameof(AsksTheHost)));
        }

        // ---- the relic that grows with each boss beaten unhurt ----

        private const float PerfectStep = 0.1f; // DamageUpWithBossPerfect.OnBossPerfect
        private static readonly AccessTools.FieldRef<DamageUpWithBossPerfect, NumVarStatMod> PerfectMod =
            AccessTools.FieldRefAccess<DamageUpWithBossPerfect, NumVarStatMod>("damageMod");

        private static bool HostCallsItPerfect() => !IsGuest;

        /// <summary>What it is worth to this wizard, more damage as a share. Null: it does not carry it.</summary>
        internal static NumVarStatMod? PerfectOf(int slot)
        {
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            return wizard != null && wizard.inventory != null && wizard.inventory.itemDict.TryGetValue(DamageUpWithBossPerfect.staticID, out var relic)
                && relic is DamageUpWithBossPerfect own ? PerfectMod(own) : null;
        }

        private static void TakePerfect(byte[] tenths)
        {
            for (int slot = 0; slot < tenths.Length; slot++)
                if (PerfectOf(slot) is NumVarStatMod mod && Mathf.RoundToInt(mod.modValue / PerfectStep) != tenths[slot])
                {
                    Plugin.Log.LogInfo($"[Run] P{slot} has beaten {tenths[slot]} bosses unhurt, says the host");
                    mod.modValue = tenths[slot] * PerfectStep;
                }
        }

        private static void OnSceneLoaded(string scene) => _pieces = null;

        // Also without a session: the host may open one while it stands there.
        private static void HubIsReady(HubEventHandler __instance)
        {
            _hub = __instance;
            _crates = __instance.bossRushCrates;
        }

        // Where the last boss was beaten once, Nox stands in the hub in the place of the jeweler, and somebody offers another round after the
        // run. Each screen asked its own save: a guest could stand before a person whom nobody else had.
        private static IEnumerable<CodeInstruction> AsksTheHost(IEnumerable<CodeInstruction> instructions, System.Reflection.MethodBase original)
        {
            var own = AccessTools.PropertyGetter(typeof(GameDataManager), "GameCleared");
            int changed = 0;
            foreach (var instruction in instructions)
            {
                if (own.Equals(instruction.operand))
                {
                    instruction.operand = AccessTools.Method(typeof(RunNumbersSync), nameof(Cleared));
                    changed++;
                }
                yield return instruction;
            }
            if (changed != 1) throw new System.InvalidOperationException($"{original.DeclaringType.Name}.{original.Name} asks {changed} times");
        }

        private static bool Cleared() => IsGuest && _hostCleared is bool cleared ? cleared : GameDataManager.GameCleared;

        private static void OnSessionEnd()
        {
            GuestLeaves();
            Own.Clear();
            _sent = null;
            _pieces = null;
            _hostCleared = null;
        }

        internal static bool Moves(Place place) => Array.IndexOf(Moving, place) >= 0;

        private static bool OwnMapPrefix() => !IsGuest;

        // Loot opens its own mark, and where the host sends no list, everybody finds by themselves.
        private static bool OwnPlacePrefix(CompassIndicatorTrigger __instance) => !IsGuest || Moves(__instance.indicatorType) || Pieces() == null;

        // The game opens the shortcut of a place once for every wizard that comes near in the same moment, all at one spot.
        private static bool OnePortalPrefix(Portal.PortalType __0) =>
            !NetManager.SessionActive || !((Dictionary<Portal.PortalType, Portal>)Shortcuts.GetValue(null)).TryGetValue(__0, out var portal) || portal == null;

        /// <summary>Host, before the guests hear of the next scene. After that they take nothing of this floor any more, and the game
        /// adds up the open part of its map as it is left, for the relic's damage.</summary>
        internal static void HostLeaves()
        {
            if (!Hosting) return;
            GameController.pauseTimer = true;
            SendNow();
        }

        // What belongs to the floor that is left.
        private static void GuestLeaves()
        {
            _latest = _standing = null;
            _defeated = null;
            _rushEntry = null;
        }

        // The game waits a few frames before it loads, as many as each screen needs, and then writes the time of a won run down.
        // Loading lets the clock run again. A guest's own call, which is refused, queues nothing.
        private static void StopWhileLeaving()
        {
            if (NetManager.SessionActive && GameController.queuedLevelName != string.Empty) GameController.pauseTimer = true;
        }

        // The end of a boss rush comes on every screen by itself. The host's list has that time already, or brings it in a moment:
        // with an own one too the last boss stood there twice for up to a second, which is when the summary lists them.
        private static bool OwnTimeStampPrefix() => !IsGuest;

        // And there a guest may write its best run down before the host's clock is known to stand.
        private static void RunSaved()
        {
            if (!IsGuest || !Level.isBossRushMode) return;
            var entry = GameDataManager.gameVars.GetRunEntries()[RushEntry];
            if (entry != null && entry.timeStr == GameController.totalTime.ToString()) _rushEntry = entry; // else an older run was better
        }

        private static void Tick()
        {
            if (Hosting)
            {
                if (Time.unscaledTime < _nextLook || LoadingScreen.loading) return;
                _nextLook = Time.unscaledTime + LookSec;
                if (Time.unscaledTime >= _nextRepeat || _sent == null || !RunNumbersWire.Write(Count(false)).SequenceEqual(_sent)) SendNow();
            }
            else if (IsGuest)
            {
                TellDeeds();
                GuestTake();
                if (_standing != null) SetClocks(_standing);
                // Each copy that dies counts too. The host's number has it already or brings it in a moment: counted twice, a skull
                // of the enemy bar went out too early, and the bar never lights one again.
                if (_defeated is { } count) Level.enemiesDefeatedCount = count;
            }
        }

        // ---- host ----

        /// <summary>insideFloor: a portal inside the floor fades the screen; the floor stands.</summary>
        internal static void SendNow(bool insideFloor = false)
        {
            if (!Hosting || (LoadingScreen.loading && !insideFloor)) return;
            _nextRepeat = Time.unscaledTime + RepeatSec;
            _sent = RunNumbersWire.Write(Count(false));
            NetManager.SendMsg(MsgType.RunNumbers, RunNumbersWire.Write(Count(true)));
        }

        private static RunNumbers Count(bool clocks)
        {
            var numbers = new RunNumbers
            {
                ClockStopped = GameController.pauseTimer || !GameController.inGameScene, // the game counts on floors and in boss rooms only
                CurseSold = HubEventHandler.cursePurchased,
                Cleared = GameDataManager.GameCleared,
                InHub = CratesStand != null,
                Crates = CratesStand == true,
                LevelTime = clocks ? Mathf.Max(0f, GameController.levelTime) : 0f,
                RunTime = clocks ? Mathf.Max(0f, GameController.totalTime) : 0f,
                PotionsBought = WireFit.Byte("potions bought", HealStoreItem.healBuyCount),
                Deeds = Deeds
            };
            for (int slot = 0; slot < numbers.Perfect.Length; slot++)
                if (PerfectOf(slot) is NumVarStatMod worth) numbers.Perfect[slot] = WireFit.Byte("bosses beaten unhurt", Mathf.RoundToInt(worth.modValue / PerfectStep));
            foreach (var one in RunData.timestampList.Take(RunNumbersWire.MaxFloorTimes))
                numbers.FloorTimes.Add(new RunNumbers.FloorTime { Scene = one.First, Time = one.Second });
            var pieces = Pieces();
            if (pieces == null) return numbers;

            numbers.OnFloor = true;
            numbers.Defeated = WireFit.UShort("enemies defeated", Level.enemiesDefeatedCount);
            numbers.Enemies = WireFit.UShort("enemies of a floor", Level.totalEnemyCount);
            foreach (var place in Level.ctDict)
            {
                if (place.Value == null || !place.Value.revealed || Moves(place.Key)) continue;
                numbers.Found |= (ushort)(1 << (int)place.Key);
                if (place.Value.revealedByStageMap) numbers.FoundByMap |= (ushort)(1 << (int)place.Key);
            }
            var back = (Portal)AtStart.GetValue(null);
            if (back != null && back.gameObject.activeSelf)
            {
                numbers.WayBack = true;
                numbers.WayBackX = back.targetLocation.x;
                numbers.WayBackY = back.targetLocation.y;
            }
            numbers.Open = pieces.Select(IsOpen).ToArray();
            numbers.Walked = pieces.Select(piece => WalkedOn(piece)).ToArray();
            return numbers;
        }

        private static bool IsOpen(MinimapSection piece) => Picture(piece) != null && Picture(piece).enabled;

        // In the order they are built, which is the same everywhere. Null: this floor has none, or not yet.
        private static MinimapSection[]? Pieces()
        {
            if (!NextLevelLoader.InTierScene(string.Empty)) return null;
            if (_pieces != null && _pieces.Length == Minimap.sectionCount && _pieces.All(piece => piece != null)) return _pieces;
            var there = MinimapSection.MinimapSections;
            if (Minimap.sectionCount == 0 || Minimap.sectionCount > RunNumbersWire.MaxPieces || there.Count != Minimap.sectionCount) return null;
            return _pieces = there.OrderBy(piece => int.Parse(piece.name.Substring(PieceName.Length))).ToArray();
        }

        // ---- guest ----

        private static void GuestTake()
        {
            var numbers = _latest;
            if (numbers == null || !FloorLootSync.GuestFloorReady) return;
            var pieces = numbers.OnFloor ? Pieces() : null;
            if (numbers.OnFloor && pieces == null) return; // still being built
            _latest = null;

            _standing = numbers.ClockStopped ? numbers : null;
            SetClocks(numbers);
            if (_rushEntry != null && numbers.ClockStopped)
            {
                _rushEntry.timeText = Globals.TimeToString(numbers.RunTime);
                _rushEntry.timeStr = numbers.RunTime.ToString();
                _rushEntry = null;
            }
            if (numbers.CurseSold && !HubEventHandler.cursePurchased) NpcOwnershipPatch.CloseCursedShelves();
            if (numbers.InHub && CratesStand == !numbers.Crates)
            {
                Plugin.Log.LogInfo($"[Hub] The host has {(numbers.Crates ? "the" : "no")} crates by the boss rush, and so has this screen now");
                _crates!.SetActive(numbers.Crates);
            }
            // Into the hub before the host's first word: who stands there by the own save goes.
            if (numbers.InHub && NoxIsThere == !numbers.Cleared)
            {
                Plugin.Log.LogInfo($"[Hub] {(numbers.Cleared ? "Nox" : "The jeweler")} stands in the host's hub, and so on this screen now");
                _hub!.noxArea.SetActive(numbers.Cleared);
                _hub.jewelerArea.SetActive(!numbers.Cleared);
            }
            HealStoreItem.healBuyCount = numbers.PotionsBought;
            TakeDeeds(numbers.Deeds);
            TakePerfect(numbers.Perfect);
            RunData.timestampList.Clear();
            foreach (var one in numbers.FloorTimes) RunData.timestampList.Add(new Tuple<string, string>(one.Scene, one.Time));
            if (pieces == null) return;

            _defeated = Level.enemiesDefeatedCount = numbers.Defeated;
            Level.totalEnemyCount = numbers.Enemies;
            ShowPlaces(numbers);
            ShowWayBack(numbers);
            ShowMap(numbers, pieces);
        }

        private static void SetClocks(RunNumbers host)
        {
            if (host.ClockStopped || Mathf.Abs(host.LevelTime - GameController.levelTime) > ClockDriftSec) GameController.levelTime = host.LevelTime;
            if (host.ClockStopped || Mathf.Abs(host.RunTime - GameController.totalTime) > ClockDriftSec) GameController.totalTime = host.RunTime;
        }

        // Also opens the shortcut portals to the shops and the special room, but not for what only the Stage Map shows.
        // The exit is the first kind: once it is found, the others get their portal there and none at their own door.
        private static void ShowPlaces(RunNumbers numbers)
        {
            foreach (var place in Level.ctDict.OrderBy(place => place.Key).ToArray())
            {
                int bit = 1 << (int)place.Key;
                bool byMap = (numbers.FoundByMap & bit) != 0;
                if (place.Value == null || (numbers.Found & bit) == 0) continue;
                if (!place.Value.revealed || (place.Value.revealedByStageMap && !byMap)) place.Value.Activate(byMap);
            }
        }

        // There is one portal at the start for all shortcuts. It leads to the place that was found or used last, which
        // who joined or came back has not seen.
        private static void ShowWayBack(RunNumbers numbers)
        {
            var back = (Portal)AtStart.GetValue(null);
            var to = new Vector2(numbers.WayBackX, numbers.WayBackY);
            if (!numbers.WayBack || back == null || (Vector2)back.targetLocation == to) return;
            back.targetLocation = to;
            float item = Vector2.Distance(to, Level.itemStorePortalOutPosition), skill = Vector2.Distance(to, Level.skillStorePortalOutPosition),
                misc = Vector2.Distance(to, Level.miscRoomPortalOutPosition);
            back.InitColor(misc < item && misc < skill ? PortalManager.miscColor : skill < item ? PortalManager.skillColor : PortalManager.itemColor);
        }

        private static void ShowMap(RunNumbers numbers, MinimapSection[] pieces)
        {
            if (numbers.Open.Length != pieces.Length)
                ThrottledLog.Info("run-numbers", $"[Map] The host's map has {numbers.Open.Length} pieces, this one {pieces.Length}.");
            for (int i = 0; i < pieces.Length && i < numbers.Open.Length; i++)
            {
                bool open = IsOpen(pieces[i]);
                if (!numbers.Open[i])
                {
                    if (open) pieces[i].Hide(false);
                }
                else if (!open || (numbers.Walked[i] && !WalkedOn(pieces[i]))) pieces[i].Reveal(numbers.Walked[i]);
            }
        }

        // ---- whom the party has dealt with ----

        private static readonly OwnDeeds Own = new OwnDeeds();
        private static readonly System.Reflection.MethodInfo HangPictures = AccessTools.Method(typeof(Epilogue), "LoadNpcSprites");

        private static void TellDeeds()
        {
            ushort news = Own.News(Deeds);
            if (news == 0) return;
            Plugin.Log.LogInfo($"[Run] Telling the host of deeds {news}");
            NetManager.SendMsg(MsgType.RunDeeds, RunDeeds.Write(news));
        }

        private static void TakeDeeds(ushort sum)
        {
            TellDeeds();
            ushort before = Deeds;
            Deeds = Own.Take(sum);
            if (Deeds == before) return;
            // Who joins in the epilogue has built it before the sum was there.
            foreach (Epilogue museum in UnityEngine.Object.FindObjectsOfType<Epilogue>()) HangPictures.Invoke(museum, null);
        }

        // As the game keeps them.
        internal static ushort Deeds
        {
            get => (ushort)((RunData.reqSkillStoreFound ? RunDeeds.Arcana : 0) | (RunData.reqItemStoreFound ? RunDeeds.Relics : 0)
                | (RunData.miscCursedStoreFound ? RunDeeds.Cursed : 0) | (RunData.miscNurseRoomFound ? RunDeeds.Doctor : 0)
                | (RunData.miscSlotsRoomFound ? RunDeeds.Shuffler : 0) | (RunData.miscCollectorRoomFound ? RunDeeds.Collector : 0)
                | (RunData.miscTailorRoomFound ? RunDeeds.Tailor : 0) | (RunData.miscBankerRoomFound ? RunDeeds.Banker : 0)
                | (RunData.miscPinataRoomFound ? RunDeeds.Pinata : 0));
            private set
            {
                RunData.reqSkillStoreFound = (value & RunDeeds.Arcana) != 0;
                RunData.reqItemStoreFound = (value & RunDeeds.Relics) != 0;
                RunData.miscCursedStoreFound = (value & RunDeeds.Cursed) != 0;
                RunData.miscNurseRoomFound = (value & RunDeeds.Doctor) != 0;
                RunData.miscSlotsRoomFound = (value & RunDeeds.Shuffler) != 0;
                RunData.miscCollectorRoomFound = (value & RunDeeds.Collector) != 0;
                RunData.miscTailorRoomFound = (value & RunDeeds.Tailor) != 0;
                RunData.miscBankerRoomFound = (value & RunDeeds.Banker) != 0;
                RunData.miscPinataRoomFound = (value & RunDeeds.Pinata) != 0;
            }
        }
    }
}
