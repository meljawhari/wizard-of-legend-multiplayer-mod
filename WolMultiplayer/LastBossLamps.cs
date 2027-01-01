using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The last boss has a third form if his lamps are broken before he gets up. The room shows them only to a save that has
    // beaten him and knows enough chaos arcana, and every screen asked its own. The host's boss decides, so all screens
    // show the host's lamps. Any wizard may break them: from there on they are props like all others (PropSync), as are
    // the torches that the room breaks for them.
    [ModFeature]
    internal static class LastBossLamps
    {
        private static readonly AccessTools.FieldRef<FinalBossRoomEventHandler, GameObject[]> Lamps =
            AccessTools.FieldRefAccess<FinalBossRoomEventHandler, GameObject[]>("superModeLamps");

        private static ushort? _standing; // guest: the host's news, until the room is there

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.BossLamps, (from, data) =>
            {
                _standing = LampsWire.Read(data);
                var room = _room;
                if (room != null) Show(room);
            });
            WorldReplay.Served += (connId, slot) =>
            {
                var room = SceneLook.One<FinalBossRoomEventHandler>();
                if (room != null && Standing(room, out ushort standing)) NetManager.SendToSlot(slot, MsgType.BossLamps, LampsWire.Write(standing));
            };
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBossRoomEventHandler), "Start"),
                prefix: new HarmonyMethod(typeof(LastBossLamps), nameof(BeforeStart)),
                postfix: new HarmonyMethod(typeof(LastBossLamps), nameof(Started)),
                finalizer: new HarmonyMethod(typeof(LastBossLamps), nameof(AfterStart)));

        private static void OnSessionEnd() => _standing = null;

        private static FinalBossRoomEventHandler? _room; // guest: its Start has run

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            if (_room == null) _room = null; // Unity's null: a room that is gone
        }

        // Without chaos arcana to look for, the game finds none unlocked and puts the lamps away.
        private static void BeforeStart(out List<string>? __state)
        {
            __state = null;
            if (!IsGuest) return;
            __state = LootManager.chaosSkillList;
            LootManager.chaosSkillList = new List<string>();
        }

        private static void AfterStart(List<string>? __state)
        {
            if (__state != null) LootManager.chaosSkillList = __state;
        }

        private static void Started(FinalBossRoomEventHandler __instance)
        {
            if (IsGuest)
            {
                _room = __instance;
                Show(__instance);
            }
            else if (NetManager.IsHost && NetManager.HostsSession && Standing(__instance, out ushort standing))
                NetManager.SendMsg(MsgType.BossLamps, LampsWire.Write(standing));
        }

        // Host. False: this room has put them away. A lamp that is gone was broken.
        private static bool Standing(FinalBossRoomEventHandler room, out ushort standing)
        {
            standing = 0;
            var lamps = Lamps(room);
            for (int i = 0; i < lamps.Length; i++)
            {
                if (lamps[i] == null) continue;
                if (!lamps[i].activeSelf) return false;
                if (i < LampsWire.MaxLamps) standing |= (ushort)(1 << i);
            }
            return true;
        }

        private static void Show(FinalBossRoomEventHandler room)
        {
            if (_standing == null) return;
            ushort standing = _standing.Value;
            _standing = null;
            var lamps = Lamps(room);
            for (int i = 0; i < lamps.Length; i++)
            {
                if (lamps[i] == null) continue;
                if (LampsWire.Stands(standing, i)) lamps[i].SetActive(true);
                else
                {
                    foreach (var prop in lamps[i].GetComponentsInChildren<Destructible>(true)) PropSync.IsGone(prop);
                    Object.Destroy(lamps[i]); // the room takes a lamp that is gone for a broken one
                }
            }
            Plugin.Log.LogInfo($"[Props] The last boss's lamps are here, as on the host: {lamps.Length}, standing 0x{standing:X}.");
        }
    }
}
