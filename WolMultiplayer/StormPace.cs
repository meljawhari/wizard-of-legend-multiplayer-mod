using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The Sword Storm of chaos lets a sword go every 0.02 s (the signature) or 0.04 s, but at most one in a picture. In a picture that lasts longer several are due, and they are made up
    // for one by one in those that follow. So the storm of a host whose game stutters fell behind: 3.8 s for 3.0 s on the guests with every third picture at 70 ms (shots-apart
    // 2026-12-30_00-26-12), and a wizard was hit 0.8 s after the sword that it saw. Now every screen lets go what is due, by the clock, a few at once at most.
    // After a standstill, of which the game counts a third of a second at most, a guest's storm waits for the host's, or makes up for what it missed itself (LostTimeSync).
    // No sword is left out: they are told apart by their number. StormTurns sees to it that the newest storm alone takes them.
    [ModFeature]
    internal static class StormPace
    {
        private static readonly AccessTools.FieldRef<Player.UseChaosSwordStorm, int> Rows = AccessTools.FieldRefAccess<Player.UseChaosSwordStorm, int>("waveStopwatchID"),
            Others = AccessTools.FieldRefAccess<Player.UseChaosSwordStorm, int>("randStopwatchID");
        private static readonly AccessTools.FieldRef<Player.UseChaosSwordStorm, List<int>> Falling = AccessTools.FieldRefAccess<Player.UseChaosSwordStorm, List<int>>("timeIDList");
        private static FieldInfo _arcana = null!, _step = null!;
        private static bool _makesUp;
        private static readonly float[] _began = new float[NetManager.MaxSlots]; // unscaled time

        private static void Patch(Harmony h)
        {
            var steps = AccessTools.Inner(typeof(Player.UseChaosSwordStorm), "<SpawnSwords>c__Iterator0") ?? throw new MissingMemberException("UseChaosSwordStorm", "SpawnSwords");
            _arcana = AccessTools.Field(steps, "$this");
            _step = AccessTools.Field(steps, "$PC");
            // Before the others look: each step that is made up for is a whole one, with dice of its own (AttackDice).
            h.Patch(AccessTools.DeclaredMethod(steps, "MoveNext"), prefix: new HarmonyMethod(typeof(StormPace), nameof(MakesUp)) { priority = Priority.First });
        }

        private static void MakesUp(IEnumerator __instance)
        {
            if (_makesUp || !NetManager.IsConnected && !NetManager.IsHost) return;
            int step = (int)_step.GetValue(__instance);
            var arcana = (Player.UseChaosSwordStorm)_arcana.GetValue(__instance);
            int slot = arcana.parent.playerID;
            if (step == 0 && slot >= 0 && slot < _began.Length) _began[slot] = Time.unscaledTime;
            if (step != 1) return; // it begins, and the clocks are those of the storm before
            _makesUp = true;
            try
            {
                for (int made = 0; OverdueSteps.MakesAnother(Due(arcana), made); made++)
                {
                    int before = Due(arcana);
                    if (!__instance.MoveNext() || Due(arcana) >= before) break; // it stands back for a newer storm
                }
            }
            finally { _makesUp = false; }
        }

        private static int Due(Player.UseChaosSwordStorm arcana) => Math.Max(Due(Rows(arcana)), Due(Others(arcana)));
        private static int Due(int clock) => ChaosStopwatch.entries.TryGetValue(clock, out var values) ? values.charges : 0;

        /// <summary>Of this wizard's storm that still falls: the clocks that let swords go, and those of the swords that hang in the air.</summary>
        internal static IEnumerable<ChaosTimeValues> ClocksOf(Player wizard)
        {
            // Not among those that it carries now: it may have changed this one for another since, and the storm falls on.
            if (wizard.skillsDict == null || !wizard.skillsDict.TryGetValue(Player.UseChaosSwordStorm.staticID, out var arcana) || !(arcana is Player.UseChaosSwordStorm storm)
                || StormTurns.HasEnded(storm) || Rows(storm) == 0 && Others(storm) == 0) yield break; // 0: never cast
            foreach (int clock in new[] { Rows(storm), Others(storm) })
                if (ChaosStopwatch.entries.TryGetValue(clock, out var values) && values.useInterval) yield return values;
            foreach (int clock in Falling(storm))
                if (ChaosStopwatch.entries.TryGetValue(clock, out var values)) yield return values;
        }

        /// <summary>How long ago the last storm of this wizard began.</summary>
        internal static float Ran(Player wizard) => wizard.playerID >= 0 && wizard.playerID < _began.Length ? Time.unscaledTime - _began[wizard.playerID] : 0f;

        private static void OnSessionEnd()
        {
            Array.Clear(_began, 0, _began.Length);
            _makesUp = false;
        }
    }
}
