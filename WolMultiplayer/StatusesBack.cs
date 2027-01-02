using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: an arcana washes a status off its wizard as it is cast: fire a slow, water a burn, air poison, earth a shock, chaos all four (DoTManager.ApplyStopElement). The host's wizard was
    // hit before it met the press of a wind dash, so it never dashed and its poison ticked on. All three guests had seen the dash begin, and the poison was gone there
    // (clear-view-versus-4p 2027-01-01_23-15-03, 81.6 s). Now a cast that is taken back (LateShots) gives back what it had washed off, with the time that is left by then
    // (Network/WashedOff.cs). Only the look and the slowness: what a status takes from a wizard is the host's blows alone (WizardHitSync).
    // A plain dash washes nothing off, so a dash that was one on the host gives it back too.
    [ModFeature]
    internal static class StatusesBack
    {
        // They wash it off as they do their work, or for as long as they last, and not as they begin. tools/PatchCheck/TakenAlong.cs compares.
        private static readonly Type[] AtTheirWork = { typeof(Player.BaseWardState), typeof(Player.UseFireBlastState), typeof(Player.UseBuffSkill) };

        private static readonly WashedOff[] _off = New();
        private static readonly List<EnemyStatus> _runs = new List<EnemyStatus>();

        private static WashedOff[] New()
        {
            var all = new WashedOff[NetManager.MaxSlots];
            for (int slot = 0; slot < all.Length; slot++) all[slot] = new WashedOff();
            return all;
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "ApplyStopElement"), prefix: new HarmonyMethod(typeof(StatusesBack), nameof(Washes)));

        private static void OnSceneLoaded(string scene) => Forget();

        private static void OnSessionEnd()
        {
            Forget();
#if DEBUG
            PutBack = 0;
#endif
        }

        private static void Forget()
        {
            foreach (var off in _off) off.Clear();
            _runs.Clear();
        }

        // A buff asks several times a second.
        private static void Washes(Player.SkillState __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var wizard = __instance.parent;
            if (wizard == null || wizard.dotManager == null || wizard.playerID < 0 || wizard.playerID >= _off.Length) return;
            var off = _off[wizard.playerID];
            if (off.IsEmpty && EnemyStatusSync.RunningOn(wizard.dotManager).Count == 0) return;
            _runs.Clear();
            int element = (int)__instance.element;
            foreach (var running in EnemyStatusSync.RunningOn(wizard.dotManager).Values)
                if (EnemyStatusSync.LeftOf(running, wizard.playerID) is EnemyStatus status && WashedOff.Ends(element, status.Kind)) _runs.Add(status);
            off.Ends(LateShots.CastOf(__instance), element, _runs, Time.time);
            _runs.Clear();
        }

        /// <summary>Guest: the host's wizard never made this cast, or made a plain dash of it. later: nor any other with its press.</summary>
        internal static void NeverWas(Player wizard, int skill, ushort press, bool later, int number)
        {
            var off = _off[wizard.playerID];
            if (off.IsEmpty) return;
            foreach (var status in off.NeverWas(cast => cast.Skill == skill && cast.Press == press && (later || cast.Number == number), Time.time))
            {
                if (!EnemyStatusSync.GoOn(wizard, status)) continue;
#if DEBUG
                PutBack++;
#endif
                ThrottledLog.Info("status-back", $"[Status] P{wizard.playerID}: {status.Kind} goes on, for the cast that washed it off (press {press}) never was: {status.Ticks} hits left, {status.Sec:F2} s to the next or the end", burst: 10);
            }
        }

        /// <summary>Guest: the host's wizard began this cast, and a blow, a fall or a death ended it before its work.</summary>
        internal static void NeverWorked(Player wizard, Player.SkillState? arcana, CutCast cut)
        {
            if (!cut.MadeNothing || arcana == null || !Array.Exists(AtTheirWork, type => type.IsInstanceOfType(arcana))) return;
            NeverWas(wizard, cut.Cast.Skill, cut.Cast.Press, false, cut.Cast.Number);
        }

        /// <summary>Guest: the host says that this status is over on its wizard.</summary>
        internal static void IsOver(int slot, StatusKind kind)
        {
            if (slot >= 0 && slot < _off.Length) _off[slot].IsOver(kind);
        }

#if DEBUG
        internal static int PutBack; // for statuses-back
#endif
    }
}
