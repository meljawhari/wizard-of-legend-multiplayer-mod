using System;
using BepInEx.Configuration;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// "That felt wrong": a key saves the last 30 seconds here and asks every other player's copy
    /// to do the same, so the files can be compared. The files stay on each computer.
    /// </summary>
    [ModFeature]
    internal static class FeelKey
    {
        private const byte KeySetting = 9;
        private const byte RecorderSetting = 7;
        private const float MinGapSec = 5f;           // between two saves on this computer
        private const int MaxRequestedSaves = 40;     // per session: nobody else may fill this disk. A single guest gets fewer (FloodGuard)

        private static KeyCode _key;
        private static float _lastSave = -MinGapSec;
        private static int _requestedSaves;

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = KeySetting, Section = "Diagnostics", Key = "SaveProblemKey",
                Owner = SettingOwner.Personal, Kind = SettingKind.Choice,
                Choices = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11" }, // F12 takes Steam's screenshots
                Default = "F8",
                Label = "Save Problem Key", Help = "Press when something felt wrong (needs Problem Recorder). Pads: bind it in Steam.",
            });
            ReadKey();
            Settings.Changed += id => { if (id == KeySetting) ReadKey(); };
            NetManager.Handle(MsgType.DumpRequest, OnRequest);
            Pump.Add(996, "save problem key", () => Tick());
        }

        private static void ReadKey() => _key = KeyCode.F1 + Settings.GetInt(KeySetting);

        private static void OnSessionEnd() => _requestedSaves = 0;

        private static bool MaySave => SyncRecorder.CanSaveRecent && Time.unscaledTime - _lastSave >= MinGapSec;

        private static void Tick()
        {
            if (!Input.GetKeyDown(_key)) return;
            if (!SyncRecorder.CanSaveRecent && NetManager.IsConnected && !Settings.GetBool(RecorderSetting))
                Notice("Turn on Problem Recorder in the multiplayer settings first");
            if (!MaySave) return;
            _lastSave = Time.unscaledTime;
            uint id = (uint)new System.Random().Next(1, int.MaxValue); // not Unity's: the game rolls with that one
            NetManager.SendMsg(MsgType.DumpRequest, BitConverter.GetBytes(id));
            SyncRecorder.SaveRecent(id, saved => Notice(saved
                ? "Saved the last 30 seconds in BepInEx/wol-recordings"
                : "Could not save the last 30 seconds. Is the disk full?"));
        }

        private static void OnRequest(int senderSlot, byte[] data)
        {
            if (data.Length != 4 || !MaySave || _requestedSaves >= MaxRequestedSaves) return;
            _lastSave = Time.unscaledTime;
            _requestedSaves++;
            bool first = _requestedSaves == 1; // told once per session: anybody can press the key again and again
            SyncRecorder.SaveRecent(BitConverter.ToUInt32(data, 0), saved =>
            {
                if (saved && first) Notice("Another player saved the last 30 seconds. Yours are in BepInEx/wol-recordings");
            });
        }

        private static void Notice(string text) => GameUI.BroadcastNoticeMessage(text);
    }
}
