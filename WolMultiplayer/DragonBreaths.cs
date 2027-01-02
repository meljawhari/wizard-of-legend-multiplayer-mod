using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A Dragon Breath draws in for half a second and goes off 0.15 s later. A blow that ends the cast while it draws in takes it back (UseDragonBreath.OnExit asks the breath itself); after that
    // it goes off without its wizard. The host's wizard was hit 435 ms after its cast and the one on its player's screen 475 ms after: the blast came on that screen alone, for every screen had made
    // one breath and the word of the blow said no more (clear-view-versus-4p 2027-01-02_02-54-28, 61.7 s). Now the moment in between counts as one thing more that the cast has made.
    // That of a Dragon Grade goes off in any case: no end of a cast takes it back.
    [ModFeature]
    internal static class DragonBreaths
    {
        private static readonly AccessTools.FieldRef<Player.UseDragonBreath, bool> IsMade = AccessTools.FieldRefAccess<Player.UseDragonBreath, bool>("blastCreated");
        private static readonly AccessTools.FieldRef<Player.UseDragonBreath, ChaosQuickStopwatch> HeldFor = AccessTools.FieldRefAccess<Player.UseDragonBreath, ChaosQuickStopwatch>("blastStopwatch");
        private static readonly AccessTools.FieldRef<Player.UseDragonBreath, DragonBreath> Left = AccessTools.FieldRefAccess<Player.UseDragonBreath, DragonBreath>("dbLeft");
        private static readonly AccessTools.FieldRef<Player.UseDragonBreath, DragonBreath> Right = AccessTools.FieldRefAccess<Player.UseDragonBreath, DragonBreath>("dbRight"); // of an enhanced one
        private static readonly AccessTools.FieldRef<DragonBreath, bool> IsDue = AccessTools.FieldRefAccess<DragonBreath, bool>("blastQueued");
        private static readonly AccessTools.FieldRef<DragonBreath, bool> WentOff = AccessTools.FieldRefAccess<DragonBreath, bool>("blastCompleted");
        private static readonly AccessTools.FieldRef<DragonBreath, bool> IsOver = AccessTools.FieldRefAccess<DragonBreath, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<DragonBreath, ChaosQuickStopwatch> Fuse = AccessTools.FieldRefAccess<DragonBreath, ChaosQuickStopwatch>("blastStopwatch");
        private static readonly MethodInfo DrawsIn = AccessTools.DeclaredMethod(typeof(DragonBreath), "SetVacuumStatus") ?? throw new MissingMethodException("DragonBreath", "SetVacuumStatus");

        private static readonly float[] _wentOffAt = new float[NetManager.MaxSlots]; // by wizard: its last blast, unscaled time

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(DragonBreath), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(DragonBreaths), nameof(Before)), postfix: new HarmonyMethod(typeof(DragonBreaths), nameof(After)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(DragonBreath), "Blast"), postfix: new HarmonyMethod(typeof(DragonBreaths), nameof(GoesOff)));
        }

        private static void OnSessionEnd() => Array.Clear(_wentOffAt, 0, _wentOffAt.Length);

        /// <summary>Nothing takes the breath of this cast back any more.</summary>
        internal static bool IsCertain(Player.SkillState cast)
        {
            var arcana = (Player.UseDragonBreath)cast;
            var breath = Left(arcana);
            return GoesOffAlone.Certain(IsMade(arcana) && !ReferenceEquals(breath, null), arcana.skillExecuted, !ReferenceEquals(breath, null) && IsDue(breath));
        }

        // Both of an enhanced cast come to it in the same step of the physics, and the first one says so.
        private static Player.UseDragonBreath? CastOf(DragonBreath breath)
        {
            var wizards = GameController.playerScripts;
            for (int slot = 0; wizards != null && slot < wizards.Length; slot++)
            {
                var arcana = wizards[slot] == null ? null : wizards[slot].assignedSkills;
                for (int i = 0; arcana != null && i < arcana.Length; i++)
                    if (arcana[i] is Player.UseDragonBreath one && ReferenceEquals(Left(one), breath)) return one;
            }
            return null;
        }

        private static void Before(DragonBreath __instance, out Player.UseDragonBreath? __state)
        {
            __state = NetManager.IsConnected && !IsDue(__instance) ? CastOf(__instance) : null;
            if (__state != null && IsCertain(__state)) __state = null; // counted already
        }

        private static void After(Player.UseDragonBreath? __state)
        {
            if (__state != null && IsCertain(__state)) LateStrikes.HasStruck(__state);
        }

        private static void GoesOff(DragonBreath __instance)
        {
            if (NetManager.IsConnected && CastOf(__instance) is Player.UseDragonBreath cast && cast.parent != null && cast.parent.playerID >= 0 && cast.parent.playerID < _wentOffAt.Length)
                _wentOffAt[cast.parent.playerID] = Time.unscaledTime;
        }

        /// <summary>A copy that is behind: what its breath still waits for is over, and then what its cast waits for.</summary>
        internal static void MakeReady(Player.SkillState cast)
        {
            var arcana = (Player.UseDragonBreath)cast;
            if (!IsMade(arcana)) return; // ExecuteSkill makes it
            if (IsCertain(cast))
            {
                HeldFor(arcana).IsRunning = false;
                return;
            }
            LetGo(Left(arcana));
            LetGo(Right(arcana));
            if (!IsCertain(cast)) return;
            LateStrikes.HasStruck(cast);
#if DEBUG
            if (!LateStrikes.Owing) LateStrikes.MadeUp[cast.parent.playerID]++; // StrikeOwed counts its own
#endif
        }

        // As the game does it after the last time that it draws in.
        private static void LetGo(DragonBreath? breath)
        {
            if (breath == null || IsOver(breath) || IsDue(breath)) return;
            IsDue(breath) = true;
            if (Fuse(breath) != null) Fuse(breath).IsRunning = true; // made in this very frame, it has none yet
            DrawsIn.Invoke(breath, new object[] { false });
        }

        /// <summary>The same at the end of a cast that no word of its steps has named.</summary>
        internal static void Strike(Player wizard, Player.SkillState cast) => StepShots.AtOnce(cast, () =>
        {
            if (!IsMade((Player.UseDragonBreath)cast)) cast.ExecuteSkill();
            MakeReady(cast);
        });

        /// <summary>The wizard whose word holds was stopped while it drew in: it ends here as the game ends it there.</summary>
        internal static void TakeBack(Player.SkillState cast)
        {
            var arcana = (Player.UseDragonBreath)cast;
            if (!IsMade(arcana)) return;
            End(arcana, Left(arcana));
            End(arcana, Right(arcana));
        }

        private static void End(Player.UseDragonBreath arcana, DragonBreath? breath)
        {
            if (breath == null) return;
            int slot = arcana.parent.playerID;
            // Of a cast of which the host's wizard made nothing it is gone already, switched off until the end of this frame.
            var takes = GoesOffAlone.Takes(IsOver(breath) || !breath.gameObject.activeSelf, WentOff(breath), NetManager.IsHost);
            if (takes == GoesOffAlone.Back.Nothing) return;
            if (takes == GoesOffAlone.Back.WithItsBlast)
            {
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(slot, nameof(DragonBreath), arcana.skillID, Time.unscaledTime - _wentOffAt[slot], true);
                RefusedSounds.GoesOut(slot, breath);
            }
            breath.Reset();
            ThrottledLog.Info("breath-back", $"[Shots] P{slot}: its {arcana.skillID} was cut before the blast was certain; the breath ends here too" + (takes == GoesOffAlone.Back.WithItsBlast ? ", with its blast" : ""));
        }
    }
}
