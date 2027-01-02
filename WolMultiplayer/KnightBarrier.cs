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

        internal static bool Has(FrostKnight knight) => knight.iceBarrier != null;

        // Guest. Not while the copy calls it up itself: it is just growing then.
        internal static void Raise(FrostKnight knight)
        {
            if (Has(knight) || knight.leftHandTrans == null || knight.fsm.currentState is FrostKnight.FrostKnightIceShieldState) return;
            var barrier = Globals.ChaosInst<IceBarrier>(IceBarrier.Prefab, null, knight.leftHandTrans.position);
            barrier.followTrans = knight.leftHandTrans;
            barrier.formTime = FormSec;
            knight.iceBarrier = barrier;
            if (knight.fsm.GetState(Calling) is FrostKnight.FrostKnightIceShieldState state) state.currentIB = barrier; // it calls up no second one
            Plugin.Log.LogInfo("[EnemySync] A frost knight has its ice on the host and none here; put right");
        }
    }
}
