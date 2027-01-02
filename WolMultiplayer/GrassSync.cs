using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Tall grass stays cut for the rest of the floor, and each screen's own copy of a swing reaches a little
    // further or less far. As with crates (PropSync) the host says what is cut. A guest cuts at once what its own
    // wizard hits and reports it.
    [ModFeature]
    internal static class GrassSync
    {
        private const float SamePlace = 0.3f;
        private const float FreshSec = 0.5f;   // what waited longer is cut without effect and sound
        private const float ReportRange = 30f; // from the wizard to what its spell cut

        private sealed class News
        {
            public GrassSpot Spot;
            public bool Earlier;
            public float Received; // unscaled time
        }

        private static readonly List<GrassSpot> _cut = new List<GrassSpot>();    // host: on this floor
        private static readonly List<GrassSpot> _toSend = new List<GrassSpot>(); // host: to all; guest: its report
        private static readonly List<News> _news = new List<News>();             // guest; only the host's NewFloor empties it
        private static bool _byNews;

        // Host: what the guests reported since the last search. Looking for the grass is slow, and a guest can
        // report places where there is none.
        private const int MostReported = 300;
        private static void OnPlaceFreed(int slot) => _reported[slot] = 0;
        private const float SearchSec = 0.1f;
        private static readonly List<GrassSpot> _reports = new List<GrassSpot>();
        private static readonly int[] _reported = new int[NetManager.MaxSlots]; // spots of each slot, the known ones too
        private static float _nextSearch;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.GrassCut, (from, data) =>
            {
                var message = GrassCutWire.Read(data);
                if (NetManager.IsHost) HostReported(from, message);
                else GuestReceive(message);
            });
            WorldReplay.Served += (connId, slot) =>
                Send(_cut, true, true, message => NetManager.SendToSlot(slot, MsgType.GrassCut, message));
            Pump.Add(661, "cut grass", () => Tick());
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(TallGrass), nameof(TallGrass.CutGrass)), prefix: new HarmonyMethod(typeof(GrassSync), nameof(CutPrefix)));

        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (SceneManager.GetActiveScene().name == scene) NewFloor();
        }

        // The rooms are thrown away and built anew: a guest looked for what broke in the first ones (chest-sync 2026-12-30_20-19-09).
        private static void OnLayoutAgain() => NewFloor();

        private static void NewFloor()
        {
            _cut.Clear();
            _toSend.Clear();
            _reports.Clear();
            if (Hosting) NetManager.SendMsg(MsgType.GrassCut, GrassCutWire.Write(new GrassCutMessage { NewFloor = true }));
        }

        private static void OnSessionEnd()
        {
            _cut.Clear();
            _toSend.Clear();
            _news.Clear();
            _reports.Clear();
        }

        private static bool CutPrefix(TallGrass __instance, AttackInfo givenInfo, Entity givenEnt)
        {
            if (_byNews && IsGuest || !NetManager.SessionActive) return true;
            if (IsGuest)
            {
                var wizard = (givenEnt != null ? givenEnt : givenInfo?.entity) as Player;
                if (wizard == null || wizard.playerID != NetManager.OwnSlot) return false;
            }
            Vector2 at = __instance.transform.position;
            var spot = new GrassSpot { X = at.x, Y = at.y };
            if (Hosting) _cut.Add(spot);
            _toSend.Add(spot);
            return true;
        }

        private static void Tick()
        {
            if (!Hosting && !IsGuest) return;
            if (Hosting) TakeReports();
            if (_toSend.Count > 0)
            {
                Send(_toSend, false, false, message => NetManager.SendMsg(MsgType.GrassCut, message));
                _toSend.Clear();
            }
            if (IsGuest && _news.Count > 0 && FloorLootSync.GuestFloorReady) CutNews();
        }

        // Apart: a method with lambdas makes garbage as soon as it is entered.
        private static void CutNews()
        {
            var grass = UnityEngine.Object.FindObjectsOfType<TallGrass>(); // slow
            foreach (var news in _news)
            {
                if (news.Earlier || Time.unscaledTime - news.Received > FreshSec) PropSync.Quietly(() => Cut(news.Spot, grass));
                else Cut(news.Spot, grass);
            }
            _news.Clear();
        }

        // What is cut already is gone from the list: the game removes it and leaves only its picture.
        private static void Cut(GrassSpot spot, TallGrass[] all)
        {
            _byNews = true;
            try
            {
                foreach (var grass in all)
                    if (grass != null && Vector2.Distance(grass.transform.position, new Vector2(spot.X, spot.Y)) < SamePlace)
                        grass.CutGrass(null, null);
            }
            finally { _byNews = false; }
        }

        private static void Send(List<GrassSpot> spots, bool newFloor, bool earlier, Action<byte[]> send)
        {
            for (int first = 0; first < spots.Count || newFloor; first += GrassCutWire.MaxSpots)
            {
                var message = new GrassCutMessage { NewFloor = newFloor, Earlier = earlier };
                message.Spots.AddRange(spots.GetRange(first, Math.Min(GrassCutWire.MaxSpots, spots.Count - first)));
                send(GrassCutWire.Write(message));
                newFloor = false;
            }
        }

        // The host's copy of that wizard has mostly cut it already.
        private static void HostReported(int slot, GrassCutMessage report)
        {
            var wizards = GameController.playerScripts;
            if (LoadingScreen.loading || wizards == null || slot < 0 || slot >= wizards.Length || wizards[slot] == null) return;
            if (_reported[slot] >= MostReported) return;
            _reported[slot] += report.Spots.Count;
            report.Spots.RemoveAll(s => _cut.Exists(c => Distance(c, s) < SamePlace)
                || Vector2.Distance(new Vector2(s.X, s.Y), wizards[slot].transform.position) > ReportRange);
            _reports.AddRange(report.Spots);
        }

        private static void TakeReports()
        {
            if (Time.unscaledTime < _nextSearch) return;
            _nextSearch = Time.unscaledTime + SearchSec;
            Array.Clear(_reported, 0, _reported.Length);
            if (_reports.Count == 0 || LoadingScreen.loading) return;
            var grass = UnityEngine.Object.FindObjectsOfType<TallGrass>();
            int before = _cut.Count;
            foreach (var spot in _reports)
                if (!_cut.Exists(c => Distance(c, spot) < SamePlace)) Cut(spot, grass); // CutPrefix notes it
            _reports.Clear();
            ThrottledLog.Info("grass", $"[Grass] {_cut.Count - before} cut for guests, {_cut.Count} on this floor.");
        }

        private static float Distance(GrassSpot a, GrassSpot b) => Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));

        private static void GuestReceive(GrassCutMessage message)
        {
            if (message.NewFloor) _news.Clear();
            foreach (var spot in message.Spots)
                _news.Add(new News { Spot = spot, Earlier = message.Earlier, Received = Time.unscaledTime });
        }
    }
}
