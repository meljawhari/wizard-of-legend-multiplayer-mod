using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;
#if DEBUG
using System.Runtime.InteropServices;
#endif

namespace WolMultiplayer
{
    [BepInPlugin(PluginInfo.GUID, PluginInfo.Name, PluginInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        public static ManualLogSource Log = null!;
        internal static ConfigEntry<string> HostIP = null!;
        internal static ConfigEntry<bool> UseUdp = null!;
        internal static ConfigEntry<int> MaxPlayers = null!;
        internal static ConfigEntry<float> InputSnapThresholdCfg = null!;
        internal static ConfigEntry<bool> FairnessInputDelay = null!
;
        // Clamped accessor so a hand-edited config can't wedge the session. Only for deciding how
        // many players to admit when hosting starts; array sizes and loops use NetManager.MaxSlots.
        internal static int MaxPlayersValue => Mathf.Clamp(MaxPlayers?.Value ?? 4, 2, 4);
#if DEBUG
        // Agentic test driver (DEBUG-only — see AutoTest/AutoTestRunner.cs).
        internal static ConfigEntry<string> AutoTestScenario = null!;
        internal static ConfigEntry<string> AutoTestRole = null!;
        internal static ConfigEntry<int> AutoTestExpectedClients = null!;
        internal static ConfigEntry<int> AutoTestConnectPort = null!;
        internal static ConfigEntry<int> AutoTestListenPort = null!;
        private WolMultiplayer.AutoTest.AutoTestRunner? _autoTest;
#endif
        private Harmony harmony = null!;
        private PatchQueue? _deferred; // null: not begun
        private static bool _patched;
        private float _waitsSince = -1f; // since when a guest waits to dial; -1: none does
        internal static int MethodsPut { get; private set; }
        /// <summary>So much of the session's patches is done, for the window of a guest that waits.</summary>
        internal static int ReadyPercent { get; private set; }
        private int _sinceGuest = -1; // pictures since a guest came in; -1: none is here
        private bool _loadingSeen;   // the loading screen was already there in the last frame
#if DEBUG
        internal static int PatchesLeft { get; private set; } = -1; // -1: not begun
        internal static string PatchedWhere { get; private set; } = "";
        internal static double LongestPatchFrameMs { get; private set; }
        internal static double MiddlePatchWorkMs { get; private set; }
        internal static int PatchPictures { get; private set; }
        internal static double LongestPatchWorkMs { get; private set; } // by the thread's own time: what the checks judge
#endif
#if DEBUG
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern bool SetWindowText(IntPtr hWnd, string text);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern IntPtr FindWindow(string cls, string title);
#endif

        private void Awake()
        {
            Log = Logger;
#if DEBUG
            // Before anything that can throw: a test run must never reach the player's real save.
            WolMultiplayer.AutoTest.SaveSandbox.Install(Config);
            WolMultiplayer.AutoTest.SaveSandbox.AchievementAsked = WolMultiplayer.AutoTest.AchievementWatch.Asked;
#endif
            NetManager.BindMainThread();

            // Belt-and-suspenders: resolve the bundled LiteNetLib.dll from our own
            // plugin folder if the runtime can't find it (BepInEx usually does, but
            // this removes any doubt). Then force an early load so the log says
            // unambiguously whether the UDP transport's dependency is available.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveBundledDependency;
            try
            {
                var t = Type.GetType("LiteNetLib.NetManager, LiteNetLib");
                if (t != null) Log.LogInfo($"[Net] LiteNetLib loaded: v{t.Assembly.GetName().Version}");
                else Log.LogWarning("[Net] LiteNetLib type not found (UDP transport will be unavailable)");
            }
            catch (Exception e) { Log.LogError($"[Net] LiteNetLib load FAILED: {e.Message}"); }

            HostIP = Config.Bind("Network", "HostIP", "127.0.0.1",
                "Host IP address to connect to when joining an online game.");
            // UDP is the default; TCP is the fallback. Both peers must match.
            UseUdp = Config.Bind("Network", "UseUDP", true,
                "Use the UDP transport (LiteNetLib) instead of TCP. Both peers must " +
                "match. UDP avoids TCP head-of-line blocking and detects dead peers " +
                "(recommended). Set false only for debugging the TCP path.");
            InputSnapThresholdCfg = Config.Bind("Fairness", "OwnSnapThreshold", 1.5f,
                "How far your own wizard may predict (units) before snapping to the host position. Higher = smoother, less authoritative.");
            FairnessInputDelay = Config.Bind("Fairness", "InputDelayEqualization", false,
                "EXPERIMENTAL, host only: your friends' movement and aim update at most 20 times a second, at a steady, " +
                "slightly slower pace. Their buttons still act at once.");
            MaxPlayers = Config.Bind("Network", "MaxPlayers", 4,
                new BepInEx.Configuration.ConfigDescription(
                    "Maximum number of players (host included). 2 = classic duo.",
                    new BepInEx.Configuration.AcceptableValueRange<int>(2, 4)));

            // FOUR-PLAYER ENABLER: widen the game's player array before anything
            // touches it. maxPlayerCount is `static readonly int` (a field, not a
            // const — no JIT folding) and playerScripts is allocated once behind a
            // null guard from this value; setting it here (plugin Awake runs long
            // before any GameController use on the title screen) makes every
            // playerScripts.Length consumer see 4 slots. Always all of them, whatever
            // MaxPlayers says: that setting can change in-game and differs per instance; it
            // only limits how many players a host admits (NetManager.StartHost).
            try
            {
                var f = AccessTools.Field(typeof(GameController), "maxPlayerCount");
                f.SetValue(null, NetManager.MaxSlots);
                Log.LogInfo($"[Net] GameController.maxPlayerCount forced to {NetManager.MaxSlots}.");
            }
            catch (Exception e)
            {
                Log.LogError($"[Net] Could not raise maxPlayerCount (>2 play will be limited): {e.Message}");
            }
#if DEBUG
            // Inert unless a scenario name is configured; run-autotest.ps1 sets these
            // per instance before launching. Never ship Debug builds to players.
            AutoTestScenario = Config.Bind("AutoTest", "Scenario", "",
                "DEBUG BUILDS ONLY. Name of the built-in agentic test scenario to run " +
                "at boot (e.g. udp-validate). Leave empty for normal play.");
            AutoTestRole = Config.Bind("AutoTest", "Role", "host",
                "DEBUG BUILDS ONLY. This instance's role in the test scenario: host or client.");
            AutoTestExpectedClients = Config.Bind("AutoTest", "ExpectedClients", 2,
                "DEBUG BUILDS ONLY. For connect-N scenarios: how many CLIENTS the host expects.");
            AutoTestConnectPort = Config.Bind("AutoTest", "ConnectPort", 0,
                "DEBUG BUILDS ONLY. Port the client dials instead of 7890 (0 = off). " +
                "run-autotest.ps1 -LatencyMs points it at a local delay relay.");
            AutoTestListenPort = Config.Bind("AutoTest", "ListenPort", 0,
                "DEBUG BUILDS ONLY. Port the host listens on instead of 7890 (0 = off).");
#endif
            harmony = new Harmony(PluginInfo.GUID);
#if DEBUG
            Pump.Add(0, "autotest", () => TickAutoTest());
#endif
            PumpStages.Register(() => EnsureDeferredPatches());
            ModFeatures.DiscoverAndInit(Config);
            SceneManager.sceneLoaded += OnSceneLoaded;

            harmony.PatchAll();
            PatchMemory.Release();
            if (!PatchMemory.Fits) Log.LogWarning("[Patch] This version of Harmony keeps the memory of the patches: the game may stand still for longer at times.");
            LevelGenerator.levelGeneratedEventHandlers += OnLevelGenerated;

#if DEBUG
            try
            {
                IntPtr hwnd = FindWindow("UnityWndClass", "Wizard of Legend");
                if (hwnd == IntPtr.Zero) hwnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                if (hwnd != IntPtr.Zero) { SetWindowText(hwnd, "Wizard of Legend [net]"); Log.LogInfo("[Dev] Window renamed."); }
                else Log.LogWarning("[Dev] Window handle not found.");
            }
            catch (Exception e) { Log.LogWarning($"[Dev] Window rename failed: {e.Message}"); }
#endif

            Log.LogInfo("WolMultiplayer loaded.");

#if DEBUG
            if (!string.IsNullOrEmpty(AutoTestScenario.Value) && AutoTestScenario.Value.Trim().Length > 0)
            {
                string role = AutoTestRole.Value != null ? AutoTestRole.Value.Trim().ToLowerInvariant() : "host";
                WolMultiplayer.AutoTest.OwnWorld.Begin(harmony);
                _autoTest = new WolMultiplayer.AutoTest.AutoTestRunner(AutoTestScenario.Value.Trim(), role);
            }
#endif
        }

#if DEBUG
        private void TickAutoTest()
        {
            if (_autoTest == null) return;
            AutoTest.TestWindow.StayInBackground();
            _autoTest.Tick();
            AutoTest.StartTogether.Tick(Time.unscaledTime);
        }
#endif

#if DEBUG
        internal static Action? BeforeForgetting; // for memory-floors: as a level is there, before anything is let go of
#endif

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ModFeatures.RaiseSceneLoaded(scene.name);
#if DEBUG
            if (_patched) BeforeForgetting?.Invoke();
#endif
            if (_patched) ModFeatures.RaiseForgetGone();
            Network.SharedSearch.ForgetAll();
            PatchMemory.Release(); // of patches that came later, or from another mod
        }

        // Resolve bundled dependency DLLs (LiteNetLib, our System.Runtime.Serialization
        // net35 stub) from the plugin folder when runtime probing misses them.
        private static Assembly? ResolveBundledDependency(object sender, ResolveEventArgs args)
        {
            string simpleName = new AssemblyName(args.Name).Name;
            if (simpleName != "LiteNetLib" && simpleName != "System.Runtime.Serialization") return null;
            try
            {
                string dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
                string path = Path.Combine(dir, simpleName + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            catch (Exception e) { Log.LogWarning($"[Net] Dependency resolve for {simpleName} failed: {e.Message}"); }
            return null;
        }

        // Fires at the very end of LevelGenerator.Generate — layout, decorations
        // and enemy placement are all final at this point.
        private static void OnLevelGenerated()
        {
            if (NetManager.IsHost)
            {
                SpawnSync.HostGenActive = false;
                var rec = SpawnSync.Recording;
                if (rec != null)
                {
                    rec.TotalEnemyCount = Level.totalEnemyCount;
                    byte[] data = rec.Serialize();
                    // WorldReplay: retain the exact bytes being
                    // broadcast so a later mid-level join/rejoin can replay
                    // THIS floor byte-identically.
                    WorldReplay.RetainSpawn(data);
                    NetManager.SendMsg(MsgType.SpawnData, data);
                    Log.LogInfo($"[SpawnSync] SpawnData sent: {rec.Enemies.Count} enemies, " +
                        $"{rec.Props.Count} props, {rec.SurvivalRooms.Count} survival rooms, {data.Length} bytes");
                    SpawnSync.Recording = null;
                }
            }
            else if (!NetManager.IsConnected) SpawnSync.Reset();
            else
            {
                SpawnSync.ClientGenActive = false;
                SpawnSync.ClientLevelReady = true;
            }
        }

        // Patches on types whose static initializers need game data (LootManager,
        // Player, SkillDrop — PROGRESS.md HARD RULES) cannot be applied at Awake: the
        // initializer would throw and kill PatchAll. They are applied before the first
        // connection counts, when the game is fully loaded. Together they take seconds, so they
        // begin a few each frame at the title screen, as soon as the player hosts or types an
        // address. If a guest is there before the last one they go on so, only faster (PatchQueue.Share). What is left when the host
        // starts the game goes in behind the loading screen.
        // A guest does not connect before they are all there (NetManager.AllowDialing).
        private void EnsureDeferredPatches()
        {
            if (_patched) return;
            bool connected = NetManager.IsConnected;
            bool hosts = NetManager.State != ConnectionState.Idle;
            _sinceGuest = connected ? _sinceGuest + 1 : -1;
            // One frame later, so that the loading screen is drawn first. The game itself waits for two.
            bool loading = hosts && TitleScreenPatch.IsLevelLoading(), behindIt = loading && _loadingSeen;
            _loadingSeen = loading;
            bool waits = NetManager.WaitsToDial;
            if (!waits) _waitsSince = -1f;
            else if (_waitsSince < 0f) _waitsSince = Time.realtimeSinceStartup;
            double share = PatchQueue.Share(connected, _sinceGuest >= 0 && _sinceGuest < 3, hosts || TitleScreenPatch.IsTyping, TitleScreenPatch.IsQuiet, loading, behindIt, waits,
                waits ? Time.realtimeSinceStartup - _waitsSince : 0, TestHurries);
            if (share <= 0) return;
            if (_deferred == null)
            {
                _deferred = new PatchQueue { Tidy = () => PatchMemory.Release() };
#if DEBUG
                _deferred.WorkMs = Diagnostics.FrameCauses.ThreadCpuMs;
#endif
                // Long also without putting a method together: they make what they need for the first time (28 to 47 ms, in the game's Mono without the game).
                foreach (string name in new[] { "Platinum pickup relay", "LastingThings" }) _deferred.LongParts.Add(name);
                ListDeferredPatches();
#if DEBUG
                string gone = string.Join(", ", _deferred.NotThere().ToArray());
                if (gone != "") Log.LogWarning($"[Patch] called long, but no longer there: {gone}");
#endif
            }
            int left = _deferred.Left;
            double before = _deferred.SpentMs;
            PatchOnce.While(() => _deferred.Run(share), PutLater);
#if DEBUG
            PatchesLeft = _deferred.Left;
#endif
            ReadyPercent = _deferred.Percent;
            if (_deferred.Left > 0) return;

            _patched = true;
#if DEBUG
            if (_autoTest != null) AutoTest.StartTogether.Patched(); // the games of a test arrive in their order
            else
#endif
            NetManager.AllowDialing();
            string where = behindIt ? "behind the loading screen" : share == PatchQueue.All ? "at the connection" : "at the title screen";
#if DEBUG
            PatchedWhere = where;
            LongestPatchFrameMs = _deferred.LongestFrameMs;
            LongestPatchWorkMs = _deferred.LongestFrameWorkMs;
            MiddlePatchWorkMs = _deferred.MiddleFrameWorkMs;
            PatchPictures = _deferred.Frames;
            CodeSearch.Judge();
            var costs = new List<KeyValuePair<string, double>>(_deferred.CostMs);
            costs.Sort((a, b) => b.Value.CompareTo(a.Value));
            if (costs.Count > 25) costs.RemoveRange(25, costs.Count - 25);
            Log.LogInfo($"[Patch] {_deferred.WorkSpentMs:F0} ms of work, {_deferred.TidyMs:F0} by the clock for the memory. By feature: {string.Join(", ", costs.ConvertAll(one => $"{one.Key} {one.Value:F0}").ToArray())}");
#endif
            Log.LogInfo($"[Patch] {MethodsPut} methods put together once each, {PatchOnce.Light} of them without a copy for other mods' hooks.");
            Log.LogInfo($"[Patch] {_deferred.Parts} parts in {_deferred.Frames} frames: {_deferred.SpentMs:F0} ms, longest frame {_deferred.LongestFrameMs:F0} ms, " +
                $"slowest part {_deferred.SlowestPart} {_deferred.SlowestPartMs:F0} ms; the last {left} parts {where}, {_deferred.SpentMs - before:F0} ms" +
                (_deferred.SlowParts.Count > 0 ? $"; over {PatchQueue.SlowMs} ms: {string.Join(", ", _deferred.SlowParts.ToArray())}" : ""));
        }

#if DEBUG
        private bool TestHurries => _autoTest != null && AutoTest.StartTogether.HostHurries;
#else
        private const bool TestHurries = false;
#endif

        // Each part of a feature only writes its patches down; a method gets a part of its own, after all of those (PatchOnce).
        private void PutLater(MethodBase method, Action putTogether)
        {
            MethodsPut++;
            string name = $"{PatchQueue.PutsTogether}{method.DeclaringType?.Name}.{method.Name}";
            _deferred!.Add(name, () =>
            {
                try { putTogether(); }
                catch (Exception e) { Log.LogError($"[Patch] Deferred patch FAILED: {name}, patched by {Patchers(method)}: {e.Message}"); }
            });
        }

        private static string Patchers(MethodBase method)
        {
            var names = new List<string>();
            if (Harmony.GetPatchInfo(method) is Patches all)
                foreach (var some in new[] { all.Prefixes, all.Postfixes, all.Transpilers, all.Finalizers })
                    foreach (var patch in some) names.Add($"{patch.PatchMethod.DeclaringType?.Name}.{patch.PatchMethod.Name}");
            return string.Join(", ", names.ToArray());
        }

        private void ListDeferredPatches()
        {
            AddDeferredPatch("PvP SkillDrop relay/suppress",
                () => harmony.Patch(
                    AccessTools.Method(typeof(ItemSpawner), "SpawnItem"),
                    prefix: new HarmonyMethod(typeof(PvpSkillDropRelayPatch), "SpawnItemPrefix"),
                    postfix: new HarmonyMethod(typeof(PvpSkillDropRelayPatch), "SpawnItemPostfix")));
            AddDeferredPatch("PickUpSkill relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Player), "PickUpSkill"),
                    postfix: new HarmonyMethod(typeof(PickupSyncPatch), "PickUpSkillPostfix")));
            AddDeferredPatch("SkillDrop.OnInteract place",
                () => harmony.Patch(
                    AccessTools.Method(typeof(SkillDrop), "OnInteract"),
                    prefix: new HarmonyMethod(typeof(PickupSyncPatch), "SkillDropOnInteractPrefix")));
            // ── duo-HUD guard — Player.Hide/Show NRE on slots 2+ and
            // abort scene loads mid-flight (queued consumed, scene never
            // loads). See HudShapePatch header.
            AddDeferredPatch("Player.Hide/Show duo-HUD guard",
                () => {
                    harmony.Patch(AccessTools.Method(typeof(Player), "Hide"),
                        prefix: new HarmonyMethod(typeof(HudShapePatch), "HidePrefix"));
                    harmony.Patch(AccessTools.Method(typeof(Player), "Show"),
                        prefix: new HarmonyMethod(typeof(HudShapePatch), "ShowPrefix"),
                        postfix: new HarmonyMethod(typeof(HudShapePatch), "ShowPostfix"));
                });
            AddDeferredPatch("Npc ownership routing",
                () => {
                    harmony.Patch(AccessTools.Method(typeof(Npc), "Update"),
                        prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), "UpdatePrefix"),
                        finalizer: new HarmonyMethod(typeof(NpcOwnershipPatch), "ScopeFinalizer"));
                    var ownOnly = new HarmonyMethod(typeof(NpcOwnershipPatch), "NpcTriggerPrefix");
                    harmony.Patch(AccessTools.Method(typeof(Npc), "OnTriggerEnter2D"), prefix: ownOnly);
                    harmony.Patch(AccessTools.Method(typeof(Npc), "OnTriggerStay2D"), prefix: ownOnly);
                });
            AddDeferredPatch("Interact in the own menus",
                () => {
                    foreach (var menu in NpcOwnershipPatch.ReadsInteract())
                        harmony.Patch(menu,
                            prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), "MenuPrefix"),
                            finalizer: new HarmonyMethod(typeof(NpcOwnershipPatch), "MenuFinalizer"));
                });
            // ── loot/economy result relays (LootEvent 0x18) ────────────────────
            AddDeferredPatch("Gold pickup relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Gold), "OnTriggerStay2D"),
                    prefix: new HarmonyMethod(typeof(PickupSyncPatch), "GoldPrefix"),
                    postfix: new HarmonyMethod(typeof(PickupSyncPatch), "GoldPostfix")));
            AddDeferredPatch("Platinum pickup relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Platinum), "OnTriggerStay2D"),
                    prefix: new HarmonyMethod(typeof(PickupSyncPatch), "PlatinumPrefix"),
                    postfix: new HarmonyMethod(typeof(PickupSyncPatch), "PlatinumPostfix")));
            AddDeferredPatch("Health orb relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(HealthPowerup), "OnTriggerEnter2D"),
                    prefix: new HarmonyMethod(typeof(PickupSyncPatch), "HealthOrbPrefix"),
                    postfix: new HarmonyMethod(typeof(PickupSyncPatch), "HealthOrbPostfix")));
            AddDeferredPatch("Item/relic ground-pickup relay",
                () => {
                    harmony.Patch(AccessTools.Method(typeof(ItemDrop), "OnTriggerStay2D"),
                        prefix: new HarmonyMethod(typeof(PickupSyncPatch), "ItemDropActivePrefix"),
                        postfix: new HarmonyMethod(typeof(PickupSyncPatch), "ItemDropStayPostfix"));
                    harmony.Patch(AccessTools.Method(typeof(ItemDrop), "OnInteract"),
                        prefix: new HarmonyMethod(typeof(PickupSyncPatch), "ItemDropActivePrefix"),
                        postfix: new HarmonyMethod(typeof(PickupSyncPatch), "ItemDropInteractPostfix"));
                });
            AddDeferredPatch("Store ownership routing",
                () => {
                    harmony.Patch(AccessTools.Method(typeof(StoreItem), "Update"),
                        prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), "StoreUpdatePrefix"),
                        finalizer: new HarmonyMethod(typeof(NpcOwnershipPatch), "ScopeFinalizer"));
                    var buyPrefix = new HarmonyMethod(typeof(NpcOwnershipPatch), "StoreBuyPrefix");
                    var buyPostfix = new HarmonyMethod(typeof(NpcOwnershipPatch), "StoreBuyPostfix");
                    var buyFinalizer = new HarmonyMethod(typeof(NpcOwnershipPatch), "StoreBuyFinalizer");
                    // Base + every override that does not route through the base
                    // gold path — __0 positional binding keeps one pair reusable.
                    foreach (var t in new System.Type[] {
                        typeof(StoreItem), typeof(ItemStoreItem), typeof(SkillStoreItem),
                        typeof(HealStoreItem), typeof(OutfitStoreItem) })
                    {
                        var m = AccessTools.Method(t, "Buy");
                        if (m == null) { Log.LogWarning($"[Patch] Store Buy missing on {t.Name}"); continue; }
                        harmony.Patch(m, prefix: buyPrefix, postfix: buyPostfix, finalizer: buyFinalizer);
                    }
                });
            AddDeferredPatch("Banker trade relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(BankerNpc), "TradeGold"),
                    prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), "BankerTradePrefix"),
                    postfix: new HarmonyMethod(typeof(NpcOwnershipPatch), "BankerTradePostfix")));
            AddDeferredPatch("Doctor talk relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(DoctorNpc), "HandleConditionalInteraction"),
                    prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), "DoctorTalkPrefix")));
            AddDeferredPatch("Doctor prescription relay",
                () => harmony.Patch(
                    AccessTools.Method(typeof(DoctorNpc), "WritePrescription"),
                    prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), "DoctorPrescriptionPrefix"),
                    postfix: new HarmonyMethod(typeof(NpcOwnershipPatch), "DoctorPrescriptionPostfix")));
            // ── Enemy sync (Enemy/Health touch game-data statics → deferred) ──
            AddDeferredPatch("Enemy client damage suppress",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Health), "TakeDamage"),
                    prefix: new HarmonyMethod(typeof(EnemySyncPatch), "TakeDamagePrefix")));
            AddDeferredPatch("Enemy client loot suppress",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Enemy).Assembly.GetType("Enemy+EnemyDeadState"), "EnemyDropLoot"),
                    prefix: new HarmonyMethod(typeof(EnemySyncPatch), "DropLootPrefix")));
            AddDeferredPatch("Enemy client AI suppress",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Entity), "Update"),
                    prefix: new HarmonyMethod(typeof(EnemySyncPatch), "EntityUpdatePrefix")));
            AddDeferredPatch("Client factory spawn suppress",
                () => harmony.Patch(
                    AccessTools.Method(typeof(EnemyFactory), "Update"),
                    prefix: new HarmonyMethod(typeof(EnemySyncPatch), "FactoryUpdatePrefix")));
            AddDeferredPatch("Survival room host-authoritative clear",
                () => harmony.Patch(
                    AccessTools.Method(typeof(SurvivalRoom), "CheckSpawners"),
                    postfix: new HarmonyMethod(typeof(SurvivalRoomSync), "CheckSpawnersPostfix")));
            // ── root duo-cap replacement (Player touches game-data statics
            //    → deferred like every patch above) ──
            AddDeferredPatch("UpdateActivePlayers generalization (root duo cap)",
                () => harmony.Patch(
                    AccessTools.Method(typeof(Player), "UpdateActivePlayers"),
                    prefix: new HarmonyMethod(typeof(PlayerActiveSetPatch), "UpdateActivePlayersPrefix")));
            // ── relay-load phase-2 NRE guards (GameController touches game-data
            //    statics → deferred like every patch above). Full chain documented
            //    in the LoadLevelSafetyPatch header.
            AddDeferredPatch("Load-level phase-2 NRE guards",
                () => {
                    harmony.Patch(AccessTools.Method(typeof(GameController), "PauseAllPlayers"),
                        prefix: new HarmonyMethod(typeof(LoadLevelSafetyPatch), "PauseAllPlayersPrefix"));
                    harmony.Patch(AccessTools.Method(typeof(GameController), "GetAlivePlayerCount"),
                        prefix: new HarmonyMethod(typeof(LoadLevelSafetyPatch), "GetAlivePlayerCountPrefix"));
                    harmony.Patch(AccessTools.Method(typeof(GameController), "GetPlayerPositionAverage"),
                        prefix: new HarmonyMethod(typeof(LoadLevelSafetyPatch), "GetPlayerPositionAveragePrefix"));
                    harmony.Patch(AccessTools.Method(typeof(GameController), "PlayerIsDead"),
                        prefix: new HarmonyMethod(typeof(LoadLevelSafetyPatch), "PlayerIsDeadPrefix"));
                });
            // ── vanilla duo-array UI structures vs networked
            //    ids. PlayerRoomUI.playerCount=2 sizes spellBooks/wardrobes/
            //    relicChests/loadouts; slots>=2 overlap frames threw IOoE storms
            //    through SpellBookNpc/WardrobeNpc/LoadoutNpc/MimicNpc and aborted
            //    the Interact prompt. Heal = widen playerCount
            //    BEFORE vanilla allocation; the
            //    four IsUsing* finalizers are observe-only class tripwires.
            //    Gameplay type -> deferred like every patch above.
            AddDeferredPatch("PlayerRoomUI duo-array participant heal",
                () => {
                    harmony.Patch(AccessTools.Method(typeof(PlayerRoomUI), "Initialize"),
                        prefix: new HarmonyMethod(typeof(PlayerRoomUIPatch), "InitializePrefix"));
                    harmony.Patch(AccessTools.Method(typeof(PlayerRoomUI), "IsUsingSpellBook"),
                        finalizer: new HarmonyMethod(typeof(PlayerRoomUIPatch), "IsUsingSpellBookFinalizer"));
                    harmony.Patch(AccessTools.Method(typeof(PlayerRoomUI), "IsUsingWardrobe"),
                        finalizer: new HarmonyMethod(typeof(PlayerRoomUIPatch), "IsUsingWardrobeFinalizer"));
                    harmony.Patch(AccessTools.Method(typeof(PlayerRoomUI), "IsUsingRelicChest"),
                        finalizer: new HarmonyMethod(typeof(PlayerRoomUIPatch), "IsUsingRelicChestFinalizer"));
                    harmony.Patch(AccessTools.Method(typeof(PlayerRoomUI), "IsUsingLoadout"),
                        finalizer: new HarmonyMethod(typeof(PlayerRoomUIPatch), "IsUsingLoadoutFinalizer"));
                });
            ModFeatures.ApplyPatches(harmony, AddDeferredPatch, (name, part) => _deferred!.Add(name, () => ApplyGuarded(name, part, quiet: true)));
            _deferred!.Add("shared states", CheckSharedStates);
            Diagnostics.SyncRecorder.AddHooks(_deferred);
        }

        // Like a patch that did not apply: the harness fails the run.
        private static void CheckSharedStates()
        {
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                var prefixes = new List<MethodInfo>();
                foreach (var patch in Harmony.GetPatchInfo(method).Prefixes) prefixes.Add(patch.PatchMethod);
                foreach (string name in PatchGuard.SharedStates(prefixes))
                    Log.LogError($"[Feature] {name} has two prefixes with {PatchGuard.StateName} on {method.DeclaringType?.Name}.{method.Name}.");
            }
        }

        private void AddDeferredPatch(string name, System.Action apply) => _deferred!.Add(name, () => ApplyGuarded(name, apply));

        private static void ApplyGuarded(string name, System.Action apply, bool quiet = false)
        {
            try
            {
                apply();
                if (!quiet) Log.LogInfo($"[Patch] Deferred patch applied: {name}");
            }
            catch (System.Exception e)
            {
                Log.LogError($"[Patch] Deferred patch FAILED: {name}: {e.Message}");
            }
        }

        private void LateUpdate()
        {
            Pump.Run(); // stages: PumpStages.Register
#if DEBUG
            Diagnostics.FrameCauses.ModDone();
#endif
        }
#if DEBUG
        private void FixedUpdate() => Diagnostics.FrameCauses.ScriptRuns();
        private void Update() => Diagnostics.FrameCauses.ScriptRuns();
#endif

        // Before anything is destroyed: the game shuts Steam down in an OnDestroy of its own, and
        // the goodbye to friends has to go out first.
        private void OnApplicationQuit()
        {
            HostLeftNotice.CloseGame("The game is closing");
            _closing = true;
        }

        private static bool _closing;

        private void OnDestroy()
        {
            QuitLog.Step("The mod is being removed");
            NetManager.OrderlyExit(); // announce deliberate quit BEFORE teardown (teardown grace)
            NetManager.Disconnect();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_closing)
            {
                // What the game's own Quit does. When its window is closed instead, the engine shuts down step by
                // step, and now and then that never ends (seen in test runs). Nothing is saved in there.
                // The patches stay: to take back 1400 of them took seconds, on a busy computer half a minute, and the process is gone anyway.
                QuitLog.Step("The mod is done");
                System.Diagnostics.Process.GetCurrentProcess().Kill();
                return;
            }
            QuitLog.Step("Removing the patches");
            harmony.UnpatchSelf();
            QuitLog.Step("Patches removed");
        }
    }

    internal static class PluginInfo
    {
        public const string GUID = "dev.wol.multiplayer";
        public const string Name = "Wol Multiplayer";
        public const string Version = "1.9.2";
    }
}
