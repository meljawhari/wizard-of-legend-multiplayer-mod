using System.Collections;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The Sword Storm of chaos lets its swords fall out of a coroutine, which goes on without its wizard. Its clocks and counts are fields of the arcana. Cast again while the
    // storm before still falls (2.3 s, the signature), the game sets those clocks to their beginning and never stops the older coroutine: from then on two of them take the
    // swords of the one new storm. In a picture of usual length only one sword is due, and the newer coroutine gets it. In a long one several are, the older takes the
    // second, and it chooses the place with the dice of its own cast. So whose game stuttered saw other places than its friends: up to 14 of 100 swords, 5 and 6 units aside
    // (moments-random-versus 2026-12-29_21-38-30, 335.9 and 336.7 s). The older one stands back now, as it does without a stutter. At the end both close the storm, as in the game.
    // Should the newer one be stopped (CastMakers.StopSteps), the older goes on.
    [ModFeature]
    internal static class StormTurns
    {
        private static readonly AccessTools.FieldRef<Player.UseChaosSwordStorm, bool> IsOver = AccessTools.FieldRefAccess<Player.UseChaosSwordStorm, bool>("swordsCompleted");
        private static readonly NewestSteps[] _storms = NewStorms();
        private static System.Reflection.FieldInfo _arcana = null!, _step = null!;

#if DEBUG
        /// <summary>For shots-apart: how often an older storm stood back.</summary>
        internal static int StoodBack;
#endif

        private static NewestSteps[] NewStorms()
        {
            var all = new NewestSteps[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new NewestSteps();
            return all;
        }

        private static void Patch(Harmony h)
        {
            var steps = AccessTools.Inner(typeof(Player.UseChaosSwordStorm), "<SpawnSwords>c__Iterator0") ?? throw new System.MissingMemberException("UseChaosSwordStorm", "SpawnSwords");
            _arcana = AccessTools.Field(steps, "$this");
            _step = AccessTools.Field(steps, "$PC");
            h.Patch(AccessTools.DeclaredMethod(steps, "MoveNext"), prefix: new HarmonyMethod(typeof(StormTurns), nameof(StandsBack)));
        }

        private static bool StandsBack(IEnumerator __instance, ref bool __result)
        {
            if (!NetManager.IsConnected) return true;
            var arcana = (Player.UseChaosSwordStorm)_arcana.GetValue(__instance);
            int slot = arcana.parent.playerID;
            if (slot < 0 || slot >= _storms.Length) return true;
            bool begins = (int)_step.GetValue(__instance) == 0;
            // Begun, and the storm is over: all that is left is to close it.
            if (!begins && IsOver(arcana) || _storms[slot].MayWork(__instance, begins, Time.frameCount)) return true;
#if DEBUG
            StoodBack++;
#endif
            __result = true; // it goes on in the next picture
            return false;
        }

        /// <summary>All its swords have fallen. The clocks that it had may be somebody else's by now.</summary>
        internal static bool HasEnded(Player.UseChaosSwordStorm arcana) => IsOver(arcana);

        private static void OnSceneLoaded(string scene) => Forget();

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            foreach (var storm in _storms) storm.ForgetIf(GoneThings.IsGone);
        }

        private static void OnSessionEnd()
        {
            Forget();
#if DEBUG
            StoodBack = 0;
#endif
        }

        private static void Forget()
        {
            foreach (var storm in _storms) storm.Forget();
        }
    }
}
