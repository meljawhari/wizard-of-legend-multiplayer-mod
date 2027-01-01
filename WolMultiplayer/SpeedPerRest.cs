using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: the relic MoveSpeedUpPerCD makes its wizard faster for 2.5 s with each cast, by 12 % for each arcana that rests. For a cast that the host's wizard never began it did so here alone, and
    // the own wizard ran away from the host's. The relic has one bonus and one clock, and each cast sets both anew. So what they were before a cast is kept, and comes back when the cast is taken
    // back (LateShots): also a bonus of an earlier cast that would still run. The game's own routine goes on and ends it. Its burst of wind goes with the cast (RefusedThings).
    // How many arcana rest is not counted anew for a cast that came after the one taken back.
    // Found in the code by tools/PatchCheck/TakenAlong.cs, not in a run.
    [ModFeature]
    internal static class SpeedPerRest
    {
        private static readonly AccessTools.FieldRef<MoveSpeedUpPerCD, NumVarStatMod> Bonus = AccessTools.FieldRefAccess<MoveSpeedUpPerCD, NumVarStatMod>("speedMod");
        private static readonly AccessTools.FieldRef<MoveSpeedUpPerCD, ChaosQuickStopwatch> Clock = AccessTools.FieldRefAccess<MoveSpeedUpPerCD, ChaosQuickStopwatch>("durationStopwatch");
        private static readonly System.Reflection.MethodInfo Apply = AccessTools.DeclaredMethod(typeof(MoveSpeedUpPerCD), "ApplyMods");

        private static BonusBefore[] _before = New();
        private static BonusBefore[] New() => Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new BonusBefore()).ToArray();

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(MoveSpeedUpPerCD), "OnSkillUse"), prefix: new HarmonyMethod(typeof(SpeedPerRest), nameof(Begins)));

        private static void OnSessionEnd() => _before = New();

        internal static float Left(MoveSpeedUpPerCD relic) => Clock(relic).IsRunning ? Mathf.Max(0f, ChaosStopwatch.GetRemainingTime(Clock(relic).ID)) : 0f;
        internal static float Value(MoveSpeedUpPerCD relic) => Bonus(relic).modValue;

        internal static MoveSpeedUpPerCD? Of(Player wizard) => wizard.inventory?.GetItem(MoveSpeedUpPerCD.staticID) as MoveSpeedUpPerCD;

        private static void Begins(MoveSpeedUpPerCD __instance, Player.SkillState? __0)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || __0?.parent == null) return;
            var cast = LateShots.CastOf(__0);
            int slot = __0.parent.playerID;
            if (cast.IsKnown && slot >= 0 && slot < _before.Length) _before[slot].Begins(cast, Value(__instance), Left(__instance), Time.time);
        }

        /// <summary>Guest: the host's wizard never made this cast. later: nor any other with its press.</summary>
        internal static void NeverWas(Player wizard, int skill, ushort press, bool later, int number)
        {
            if (!_before[wizard.playerID].NeverWas(cast => cast.Skill == skill && cast.Press == press && (later || cast.Number == number), Time.time, out float value, out float left)) return;
            if (!(Of(wizard) is MoveSpeedUpPerCD relic)) return;
            var clock = Clock(relic);
            bool goesOn = left > 0f && clock.IsRunning;
            Bonus(relic).modValue = goesOn ? value : 0f;
            if (goesOn) ChaosStopwatch.Refresh(clock.ID, left);
            else if (clock.IsRunning) clock.IsRunning = false; // the game's routine looks each frame, and ends
            Apply.Invoke(relic, new object[] { goesOn });
#if DEBUG
            PutBack++;
#endif
            ThrottledLog.Info("speed-back", $"[Shots] P{wizard.playerID}: the speed of its relic is as before the cast that never was, {value:F2} for {left:F2} s", burst: 5);
        }

#if DEBUG
        internal static int PutBack; // for speed-per-rest
#endif
    }
}
