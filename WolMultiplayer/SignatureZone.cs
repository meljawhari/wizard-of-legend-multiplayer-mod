using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The water arena has a zone that charges the signature arcana of whoever stands in it. Its list of who heard the
    // chime a moment ago has room for two, so wizards 3 and 4 got an error instead of the chime and the glow. The charge
    // is the host's, like that of hits (OwnActionPrediction.ApplyCharge): a guest that also counted for itself could
    // call the signature ready when the host did not.
    // So the chime and the glow, which say that the charge begins, are the host's too. A copy that a blow threw on, 0.3 units beside the host's, touched the edge of the zone on one
    // guest's screen: it chimed there for a wizard that got nothing (versus-match-air 2026-12-31_17-48-58, 236.3 s). Before the bell nobody can walk, and three of the four start
    // places lie in the zone: each screen puts its wizards there by itself, up to half a second after the host, so there each one chimes for itself.
    [ModFeature]
    internal static class SignatureZone
    {
        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SignatureZone), name);
            h.Patch(AccessTools.Method(typeof(OverdriveRegenZone), "OnTriggerEnter2D"), prefix: Own(nameof(Enters)), postfix: Own(nameof(HasEntered)));
            h.Patch(AccessTools.Method(typeof(OverdriveRegenZone), "OnTriggerStay2D"), prefix: Own(nameof(HostCharges)));
        }

        // __state: who had chimed before, for the host to see whether this one does. The game leaves it out within a second, and for a wizard whose signature is ready.
        private static bool Enters(ref int[] ___cswArr, out int[]? __state)
        {
            __state = null;
            LoadGlow();
            if (___cswArr.Length < NetManager.MaxSlots) Array.Resize(ref ___cswArr, NetManager.MaxSlots);
            if (!NetManager.SessionActive || !VersusRound.Live) return true;
            if (NetManager.IsHost) __state = (int[])___cswArr.Clone();
            return NetManager.IsHost;
        }

        private static void HasEntered(int[] ___cswArr, int[]? __state)
        {
            if (__state == null) return;
            for (int slot = 0; slot < __state.Length; slot++)
                if (___cswArr[slot] != __state[slot]) PickupSyncPatch.SendEvent(PickupSyncPatch.KindZone, (byte)slot, _ => { });
        }

        private static readonly AccessTools.FieldRef<GameObject> Glow = AccessTools.StaticFieldRefAccess<GameObject>(AccessTools.Field(typeof(ManaPowerup), "effectPrefab"));

        // As ManaPowerup.Awake: the game has it only once an orb of that kind has been there.
        private static void LoadGlow()
        {
            if (Glow() == null) Glow() = ChaosBundle.Get("Assets/Prefabs/Effects/ManaEffect.prefab");
        }

        /// <summary>Guest: the host's wizard has come into the zone.</summary>
        internal static void HostSays(Player? wizard)
        {
            if (wizard == null || NetManager.IsHost) return;
            FriendSounds.Play("Powerup", wizard);
            ManaGlow(wizard);
        }

        /// <summary>What the game shows on a wizard whose meter the zone or a mana orb fills. It ends by itself.</summary>
        internal static GameObject ManaGlow(Player wizard)
        {
            LoadGlow();
            return (GameObject)UnityEngine.Object.Instantiate((UnityEngine.Object)Glow(), wizard.transform.position, Quaternion.identity, wizard.transform);
        }

        private static bool HostCharges() => !NetManager.IsConnected || NetManager.IsHost;
    }
}
