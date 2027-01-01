using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The outfit Fall gives lost health back, eight seconds after the last blow, and the wizard glows and sounds meanwhile. The game counts beforehand how many
    // points are missing. A guest that counted for itself went another way than the host: it began in the moment of a blow, when the host's health for it had not
    // come yet, so the count was too small and the sounds ended early (one of six: playthrough-earth 2026-12-30_08-59-33, 284.3 s); and a wizard that a blow
    // brought down waits on where it lies only if the game began to count between the blow and the fall. The host's had, both guests' had not, and
    // when it got up its health came back without a glow or a sound there (161.0 s). The health was always the host's.
    // Now a guest counts nothing: the host says when it glows, sounds and ends (MsgType.HealthReturn).
    [ModFeature]
    internal static class HealthReturns
    {
        private const float Density = 40f; // the game's own: how many sparks a second. It has no time of its own: full health, a blow or a fall ends it, and the host says so

        private static readonly AccessTools.FieldRef<Player, ParticleEffect?> Glow = AccessTools.FieldRefAccess<Player, ParticleEffect?>("regenEffect");
        private static readonly AccessTools.FieldRef<Player, bool> Played = AccessTools.FieldRefAccess<Player, bool>("regenEffectPlayed");
        private static readonly AccessTools.FieldRef<Player, bool> Completed = AccessTools.FieldRefAccess<Player, bool>("regenCompleted");
        private static readonly AccessTools.FieldRef<Player, int> Points = AccessTools.FieldRefAccess<Player, int>("regenAudioInterval");
        private static readonly System.Reflection.MethodInfo Complete = AccessTools.Method(typeof(Player), "OnRegenCompleted");

        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Plays = AccessTools.FieldRefAccess<ParticleEffect, bool>("playing");
        private static readonly AccessTools.FieldRef<ParticleEffect, ParticleSystem> Sparks = AccessTools.FieldRefAccess<ParticleEffect, ParticleSystem>("effectEmitter");

        private struct Before
        {
            public bool Hosts, Played, Completed;
            public int Points;
        }

        private static readonly bool[] _told = new bool[NetManager.MaxSlots]; // host: guests have been told that it glows

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => NetManager.Handle(MsgType.HealthReturn, (from, data) => Hear(data));

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(Player), "HandleHealthRegen"), prefix: new HarmonyMethod(typeof(HealthReturns), nameof(Count)),
                postfix: new HarmonyMethod(typeof(HealthReturns), nameof(Tell)));

        private static void OnSessionEnd() => System.Array.Clear(_told, 0, _told.Length);

        private static bool Count(Player __instance, out Before __state)
        {
            __state = default;
            if (!NetManager.IsConnected) return true;
            if (!NetManager.IsHost) return false;
            __state = new Before { Hosts = true, Played = Played(__instance), Completed = Completed(__instance), Points = Points(__instance) };
            return true;
        }

        private static void Tell(Player __instance, Before __state)
        {
            int slot = __instance.playerID;
            if (!__state.Hosts || slot < 0 || slot >= _told.Length) return;
            if (HealthReturnWire.Sounds(__state.Points, Points(__instance))) Send(slot, HealthReturnWire.Rises);
            if (!__state.Played && Played(__instance))
            {
                _told[slot] = true;
                Send(slot, HealthReturnWire.Begins);
            }
            if (!__state.Completed && Completed(__instance)) Over(slot, HealthReturnWire.Through);
            else if (_told[slot] && Glow(__instance) == null) Over(slot, HealthReturnWire.Ends); // a blow ends it between two frames
        }

        /// <summary>Host: a guest that has just taken over the run hears who glows. It heard only of a glow that begins.</summary>
        internal static void TellOfRunning(int slot)
        {
            foreach (var wizard in GameController.activePlayers)
            {
                if (wizard == null || wizard.playerID < 0 || wizard.playerID >= _told.Length || !IsGlowing(wizard)) continue;
                _told[wizard.playerID] = true; // also one that began while nobody was there: its end is told only then
                NetManager.SendToSlot(slot, MsgType.HealthReturn, HealthReturnWire.Write(wizard.playerID, HealthReturnWire.Glows));
            }
        }

        private static void Over(int slot, byte step)
        {
            _told[slot] = false;
            Send(slot, step);
        }

        private static void Send(int slot, byte step) => NetManager.SendMsg(MsgType.HealthReturn, HealthReturnWire.Write(slot, step));

        private static void Hear(byte[] data)
        {
            HealthReturnWire.Read(data, out int slot, out byte step);
            if (NetManager.IsHost || LoadingScreen.loading && step != HealthReturnWire.Ends && step != HealthReturnWire.Glows) return;
            var wizards = GameController.playerScripts;
            Player? wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null) return;
            switch (step)
            {
                case HealthReturnWire.Rises:
                    FriendSounds.Play("HealRegen", wizard);
                    break;
                case HealthReturnWire.Begins:
                    GoOut(wizard);
                    FriendSounds.Play("Heal", wizard);
                    Object.Instantiate(HealthPowerup.EffectPrefab, wizard.transform.position, Quaternion.identity, wizard.transform);
                    LightUp(wizard);
                    break;
                case HealthReturnWire.Glows:
                    GoOut(wizard);
                    LightUp(wizard);
                    break;
                case HealthReturnWire.Ends:
                    GoOut(wizard);
                    break;
                case HealthReturnWire.Through:
                    Complete.Invoke(wizard, null);
                    break;
            }
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.HealthReturns");
#endif
        }

        internal static void LightUp(Player wizard)
        {
            var glow = PoolManager.GetPoolItem<ParticleEffect>("RegenEffect");
            glow.followTransform = wizard.transform;
            glow.Play(Density, null, null, null, null, null, 0f, true);
            Glow(wizard) = glow;
        }

        // To be seen it needs sparks: who took over a run was told a density of 0, for the seconds that were left of a time that the glow does not have.
        internal static bool IsGlowing(Player wizard) => Glow(wizard) is ParticleEffect glow && glow != null && Plays(glow) && Sparks(glow).emission.rateOverTime.constant > 0f;

        private static void GoOut(Player wizard)
        {
            ParticleEffect? glow = Glow(wizard);
            if (glow != null) glow.Stop();
            Glow(wizard) = null;
        }
    }
}
