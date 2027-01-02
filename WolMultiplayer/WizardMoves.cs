using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game puts a wizard somewhere else at once: into a boss room, onto the last arena, beside another wizard.
    // The host counts it for each wizard; the guest that it belongs to follows at once (HostMoves).
    // Once a second the game looks whether a wizard is stuck in a wall and puts it on the nearest floor. Each screen looked at
    // another moment and at a place of its own: on a guest a wizard at the edge of a pit went 4.5 units aside while the
    // host's fell (playthrough-lightning 2026-12-27, 226.6 s). Only the host looks now.
    [ModFeature]
    internal static class WizardMoves
    {
        private static readonly byte[] _count = new byte[NetManager.MaxSlots]; // host
        private static HostMoves _own = new HostMoves(); // guest
        private static readonly int[] _puts = new int[NetManager.MaxSlots];
        private static readonly byte[] _lying = new byte[NetManager.MaxSlots], _told = new byte[NetManager.MaxSlots]; // guest: the host's count as it last lay there, and the newest

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.TeleportToArea)),
                postfix: new HarmonyMethod(typeof(WizardMoves), nameof(Moved)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.TeleportToNearestFloor)),
                prefix: new HarmonyMethod(typeof(WizardMoves), nameof(HostFreesIt)));
        }

        private static bool HostFreesIt() => !NetManager.IsConnected || NetManager.IsHost;

        private static void OnSessionEnd()
        {
            _own = new HostMoves();
            System.Array.Clear(_lying, 0, _lying.Length);
            System.Array.Clear(_told, 0, _told.Length);
        }

        /// <summary>After the game's TeleportToArea, and after SetDownBeside, which does the same in its place.</summary>
        internal static void Moved(Player __instance, bool __result)
        {
            int slot = __instance.playerID;
            if (!__result || !NetManager.IsConnected || slot < 0 || slot >= _count.Length) return;
            if (NetManager.IsHost)
            {
                Count(slot);
                return;
            }
            PutHere(slot);
            if (slot != NetManager.OwnSlot) WizardCopies.WasPlaced(__instance, __instance.transform.position);
            else
            {
                _own.MovedHere(Time.unscaledTime);
                OwnActionPrediction.ForgetPath();
            }
        }

        /// <summary>Host: this wizard has just been put somewhere else.</summary>
        internal static void Count(int slot)
        {
            _count[slot] = (byte)((_count[slot] + 1) % HostMoves.Counts);
            PutHere(slot);
        }

        /// <summary>This wizard has been put somewhere else at once on this screen, because the game or the host did it.</summary>
        internal static void PutHere(int slot) => _puts[slot]++;

        /// <summary>How often. For the recorder: such a step says nothing about how evenly the wizard moves.</summary>
        internal static int PutsOf(int slot) => _puts[slot];

        internal static byte CountOf(int slot) => _count[slot];

        /// <summary>Guest: with every state of a wizard. The body here rises a little after the host's (PlayerStateSync.RevivalDue), so only the host's word says when it lay.</summary>
        internal static void HearLying(int slot, bool dead, byte count)
        {
            _told[slot] = count;
            if (dead) _lying[slot] = count;
        }

        /// <summary>Guest: the host's wizard was teleported as it came back.</summary>
        internal static bool CameByTeleport(int slot) => _told[slot] != _lying[slot];

        /// <summary>Guest: the host has moved the own wizard since its last state.</summary>
        internal static bool Hear(byte count)
        {
            if (!_own.Hear(count, Time.unscaledTime)) return false;
            PutHere(NetManager.OwnSlot);
            return true;
        }

        /// <summary>Guest: the own wizard was moved here, and the host's news of it is on its way.</summary>
        internal static bool AheadOfHost => _own.Waits(Time.unscaledTime);
    }
}
