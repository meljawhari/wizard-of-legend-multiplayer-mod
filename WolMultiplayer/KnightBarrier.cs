using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // The ice that a frost knight holds before itself while its shield lasts. Only the state that calls it up makes it, so a guest that came
    // later saw a knight without ice whose shield took the blows. The host says that it is there (EnemyStateEntry.Ultimate). It goes as in
    // the game, when the knight is stunned or dies.
    internal static class KnightBarrier
    {
        private const string Calling = "FrostKnightIceShield";
        private const float FormSec = 0.02f; // it is there already
        private static readonly AccessTools.FieldRef<FrostKnight, IceBarrier> Held = AccessTools.FieldRefAccess<FrostKnight, IceBarrier>("iceBarrier");
        private static readonly AccessTools.FieldRef<FrostKnight.FrostKnightIceShieldState, IceBarrier> Called =
            AccessTools.FieldRefAccess<FrostKnight.FrostKnightIceShieldState, IceBarrier>("currentIB");

        internal static bool Has(FrostKnight knight) => Held(knight) != null;

        // Guest. Not while the copy calls it up itself: it is just growing then.
        internal static void Raise(FrostKnight knight)
        {
            if (Has(knight) || knight.leftHandTrans == null || knight.fsm.currentState is FrostKnight.FrostKnightIceShieldState) return;
            var barrier = Globals.ChaosInst<IceBarrier>(IceBarrier.Prefab, null, knight.leftHandTrans.position);
            barrier.followTrans = knight.leftHandTrans;
            barrier.formTime = FormSec;
            Held(knight) = barrier;
            if (knight.fsm.GetState(Calling) is FrostKnight.FrostKnightIceShieldState state) Called(state) = barrier; // it calls up no second one
            Plugin.Log.LogInfo("[EnemySync] A frost knight has its ice on the host and none here; put right");
        }
    }
}
