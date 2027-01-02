#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Tells the network fault tool (tools/NetChaos) when something worth disturbing happens, so that
    // a profile can cut the connection exactly then. Active only when the harness set
    // [AutoTest] FaultControlPort. Only the host reports: its game decides when things happen.
    //
    // Hooks sit on methods Unity calls itself, or on long ones: very short methods can be inlined
    // by the game's Mono, and a patch on them would then never run.
    [ModFeature]
    internal static class FaultPoints
    {
        internal const string MidLoad = "mid-load";
        internal const string BossStart = "boss-start";
        internal const string Purchase = "purchase";
        internal const string Death = "death";
        internal const string RoundEnd = "round-end";
        private const string SceneLoaded = "scene-loaded";
        private const string CutsceneStart = "cutscene-start";

        internal static int Port { get; private set; }

        // False until every hook is in place.
        internal static bool Installed { get; private set; }

        // A fault scenario keeps this set until its players stand in the hub: every rule of a
        // profile fires once, and the first level load would use it up.
        internal static bool Muted;

        // The moment that cuts the connection. Silence is measured from its first report on, so that
        // an earlier pause, such as a level load, is not taken for the cut.
        internal static string CutAt = "";

        private static readonly Dictionary<string, int> _sent = new Dictionary<string, int>();
        private static readonly bool[] _dead = new bool[NetManager.MaxSlots];
        private static bool _matchWasOver;
        private static Socket? _socket;

        internal static int Count(string moment) => _sent.TryGetValue(moment, out int n) ? n : 0;

        private static void Init(ConfigFile cfg)
        {
            Port = cfg.Bind("AutoTest", "FaultControlPort", 0,
                "DEBUG BUILDS ONLY. Control port of the network fault tool (0 = off).").Value;
            if (Port > 0) Pump.Add(997, "fault points", () => WatchDeaths());
        }

        private static void Patch(Harmony h)
        {
            if (Port <= 0) return;
            Hook(h, AccessTools.Method(typeof(NetManager), "DispatchMsg"), nameof(MessageArrived));
            Hook(h, AccessTools.Method(typeof(GameController), nameof(GameController.LoadLevel)), nameof(LevelLoading));
            Hook(h, AccessTools.Method(typeof(StoreItem), nameof(StoreItem.Buy)), nameof(Bought));
            Hook(h, AccessTools.Method(typeof(PvpController), nameof(PvpController.Update)), nameof(PvpUpdated));
            Type cutscene = AccessTools.Inner(typeof(MuseumTutorial), "<StartAdventure>c__Iterator1");
            h.Patch(AccessTools.Method(cutscene, "MoveNext"),
                prefix: new HarmonyMethod(typeof(FaultPoints), nameof(CutsceneStep)));
            Installed = true;
        }

        private static void Hook(Harmony h, MethodInfo target, string postfix) =>
            h.Patch(target, postfix: new HarmonyMethod(typeof(FaultPoints), postfix));

        private static void Report(string moment)
        {
            if (Port <= 0 || Muted || !NetManager.IsHost || !NetManager.IsConnected) return;
            _socket ??= new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _socket.SendTo(Encoding.ASCII.GetBytes("moment " + moment), new IPEndPoint(IPAddress.Loopback, Port));
            _sent[moment] = Count(moment) + 1;
            if (moment == CutAt && Count(moment) == 1) RestartSilence();
            Plugin.Log.LogInfo($"[AUTOTEST] note fault-point {moment} #{_sent[moment]}");
        }

        private static void OnSceneLoaded(string scene)
        {
            Report(SceneLoaded);
            if (scene.Contains("Boss")) Report(BossStart);
        }

        // The game calls LoadLevel twice: the first call only queues the scene, the second one
        // empties the queue and starts loading.
        private static void LevelLoading()
        {
            if (GameController.queuedLevelName == string.Empty) Report(MidLoad);
        }

        private static void Bought(bool __result)
        {
            if (__result) Report(Purchase);
        }

        private static void PvpUpdated(bool ___matchOver)
        {
            if (___matchOver && !_matchWasOver) Report(RoundEnd);
            _matchWasOver = ___matchOver;
        }

        private static void CutsceneStep(object __instance)
        {
            if ((int)AccessTools.Field(__instance.GetType(), "$PC").GetValue(__instance) == 0) Report(CutsceneStart);
        }

        private static void WatchDeaths()
        {
            var players = GameController.playerScripts;
            for (int slot = 0; players != null && slot < players.Length && slot < _dead.Length; slot++)
            {
                bool dead = players[slot] != null && players[slot].IsDead;
                if (dead && !_dead[slot]) Report(Death);
                _dead[slot] = dead;
            }
        }

        // -- Was the connection really cut? ------------------------------------------------------
        // Longest time without any message from another player. Messages arrive on net threads.

        private static readonly object _lock = new object();
        private static readonly Stopwatch _sinceMessage = new Stopwatch();
        private static long _longestMs;

        private static void MessageArrived()
        {
            lock (_lock)
            {
                _longestMs = Math.Max(_longestMs, _sinceMessage.ElapsedMilliseconds);
                _sinceMessage.Reset();
                _sinceMessage.Start();
            }
        }

        internal static long SilentForMs { get { lock (_lock) return _sinceMessage.ElapsedMilliseconds; } }
        internal static long LongestSilenceMs { get { lock (_lock) return Math.Max(_longestMs, _sinceMessage.ElapsedMilliseconds); } }
        private static void RestartSilence()
        {
            lock (_lock)
            {
                _longestMs = 0;
                _sinceMessage.Reset();
                _sinceMessage.Start();
            }
        }
    }
}
#endif
