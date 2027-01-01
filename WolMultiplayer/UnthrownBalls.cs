using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Aqua Blitz holds its balls around the wizard and throws them one after another. When something stops the cast, the game lets those that are
    // left burst: a splash beside the wizard, and a sound at a place that was never set, the corner of the room. A real cast ends like that on every screen.
    // Of a cast that the host's wizard never made, nobody but this guest would see and hear it, so its balls go quietly.
    [ModFeature]
    internal static class UnthrownBalls
    {
        private static readonly AccessTools.FieldRef<Player.UseAquaBlitz, List<AquaBlitzBall>> Balls =
            AccessTools.FieldRefAccess<Player.UseAquaBlitz, List<AquaBlitzBall>>("abList");

        private static readonly AccessTools.FieldRef<AquaBlitzBall, bool> Landed = AccessTools.FieldRefAccess<AquaBlitzBall, bool>("moveCompleted");
        private static readonly AccessTools.FieldRef<AquaBlitzBall, UnityEngine.Vector2> Aim = AccessTools.FieldRefAccess<AquaBlitzBall, UnityEngine.Vector2>("atkPosition");

#if DEBUG
        internal static readonly int[] PutBack = new int[NetManager.MaxSlots]; // for steps-cut
#endif

        private static CastId[] _never = new CastId[NetManager.MaxSlots]; // the last cast of each wizard that the host's did not make

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseAquaBlitz), "OnExit"), prefix: new HarmonyMethod(typeof(UnthrownBalls), nameof(BallsGoQuietly)));

        private static void OnSessionEnd()
        {
            _never = new CastId[NetManager.MaxSlots];
#if DEBUG
            System.Array.Clear(PutBack, 0, PutBack.Length);
#endif
        }

        /// <summary>Guest: another wizard in this slot.</summary>
        internal static void ForgetSlot(int slot) => _never[slot] = default(CastId);

        /// <summary>
        /// Guest: a blow that stops the wizard's cast is about to be shown. there: the cast that it cut on the host, if any. Another one here is one that
        /// the host had refused, or had not met yet and meets in that stun.
        /// </summary>
        internal static void Blow(Player wizard, CastId there)
        {
            var here = CastNow(wizard);
            if (here.IsKnown && !here.Equals(there)) _never[wizard.playerID] = here;
        }

        /// <summary>Guest: the host's wizard has fallen, this one is about to. met: the newest input that the host's had met.</summary>
        internal static void Falls(Player wizard, ushort met)
        {
            var here = CastNow(wizard);
            if (here.IsKnown && (short)(here.Press - met) > 0) _never[wizard.playerID] = here;
        }

        /// <summary>Guest: the wizard leaves its present cast because the host's did not make it, or has long ended it.</summary>
        internal static void EndsHere(Player wizard) => Blow(wizard, default(CastId));

        /// <summary>
        /// Guest: this ball was thrown here, and a blow or a fall that is about to be shown stopped the host's wizard before that. The wizard here has it again,
        /// and it bursts with the others that were left, as on the host. False: it is no such ball, or has struck.
        /// </summary>
        internal static bool BackInHand(Player wizard, CastId cast, UnityEngine.Component it)
        {
            if (!(it is AquaBlitzBall ball) || ball == null || !cast.Equals(CastNow(wizard)) || Landed(ball)) return false;
            var balls = Balls((Player.UseAquaBlitz)wizard.fsm.currentState);
            if (balls == null || balls.Contains(ball)) return false;
            ball.activated = false;
            Aim(ball) = UnityEngine.Vector2.zero; // as one that was never thrown: its sound goes by this place
            balls.Insert(0, ball);
#if DEBUG
            if (Balls((Player.UseAquaBlitz)wizard.fsm.currentState).Contains(ball) && !ball.activated) PutBack[wizard.playerID]++; // the game's own list is asked
#endif
            Plugin.Log.LogInfo($"[Shots] P{wizard.playerID}: a ball of Aqua Blitz is back with its wizard, the host's had not thrown it");
            return true;
        }

        private static CastId CastNow(Player wizard) =>
            wizard.fsm != null && wizard.fsm.currentState is Player.UseAquaBlitz ? AttackDice.LastCast(wizard.playerID, PlayerStateSync.CastingSlot(wizard)) : default(CastId);

        private static void BallsGoQuietly(Player.UseAquaBlitz __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || __instance.parent == null) return;
            int slot = __instance.parent.playerID;
            if (slot < 0 || slot >= _never.Length || !_never[slot].IsKnown || !_never[slot].Equals(AttackDice.LastCast(slot, _never[slot].Skill))) return;
            _never[slot] = default(CastId);
            var balls = Balls(__instance);
            if (balls == null) return;
            int gone = 0;
            for (int i = balls.Count - 1; i >= 0; i--)
            {
                if (balls[i] == null || balls[i].activated) continue;
                CastThings.End(balls[i]);
                balls.RemoveAt(i);
                gone++;
            }
            if (gone > 0) Plugin.Log.LogInfo($"[Shots] P{slot}: {gone} balls of Aqua Blitz that were not thrown go quietly, the host's wizard did not cast them");
        }
    }
}
