using System;
using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A cast that the host took, and that a blow, a fall or a grab ended there before it did its work. A guest is ahead by then: its dragon of
    // Dragon Grade came down on both guests, and the host's wizard had none (moments-3 2026-12-29_03-25-04, 83.7 s). LateShots counts what
    // CastThings lists. The arcana here make other things, which RefusedThings knows by their cast: they go as those of a refused press do.
    // tools/PatchCheck/BeforeTheWork.cs fails if an arcana is missing here.
    internal static class CutBefore
    {
        // The first line of their ExecuteSkill says that the cast has done its work, so the host's word about that is enough.
        private static readonly Type[] AtOnce =
        {
            typeof(Player.BaseWardState), typeof(Player.SummonMeteorStrikeState), typeof(Player.UseAeroRing), typeof(Player.UseBaseMinion), typeof(Player.UseChaosNullifier), typeof(Player.UseChessPiece),
            typeof(Player.UsePhantomArchers), typeof(Player.UsePhantomKnights), typeof(Player.UsePhantomLancers), typeof(Player.UsePhantomSummoners), typeof(Player.UsePlantBarrage), typeof(Player.UseSeekers),
            typeof(Player.UseShockLace), typeof(Player.UseThunderAnchor), typeof(Player.UseVoidShift), typeof(Player.UseVortexOrbital), typeof(Player.UseVortexWave),
            // It does its work in a coroutine, which no blow stops (CastMakers.StopSteps does): 70 swords rained on every guest's screen, and on the host's none
            // (soak-versus-4p 2026-12-30_08-25-10, 627.5 s).
            typeof(Player.UseChaosSwordStorm),
        };

        // They say so as they begin and make their first thing in a later Update, so SwingWays.HasWorked asks for that thing instead.
        private static readonly Type[] AFrameLater = { typeof(Player.UseTornadoKick) };

        // These work in steps and say so only after the last: every screen counts what they make (CutCast.Made).
        private static readonly string[] InSteps =
        {
            "UseDragonBreath CreateDragonBreath",
            "UseDragonGrade CreateArc", "UseDragonGrade CreateCircuit",
            "UseDragonGrade CreateChaos", "UseDragonGrade CreateBlast", "UseDragonGrade CreateDive", "UseDragonGrade CreateSurge",
            "UseSlicingBarrage CreateWindSlash", "UseSlicingBarrage CreateSlicingBarrage",
            "UseWhirlingAxe CreateWhirlingAxe",
        };

        internal static IEnumerable<Action> Watch(Harmony h, HarmonyMethod begins, HarmonyMethod counted, HarmonyMethod ends)
        {
            foreach (string each in InSteps)
            {
                string[] words = each.Split(' ');
                yield return () => h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(Player), words[0]), words[1])
                    ?? throw new MissingMethodException(words[0], words[1]), prefix: begins, postfix: counted, finalizer: ends);
            }
        }

        /// <summary>Guest: all that this cast made here goes, for the host's wizard made nothing of it. False = it is no such cast.</summary>
        internal static bool TakeBack(Player wizard, CutCast cut)
        {
            if (!cut.MadeNothing || cut.Cast.Skill < 0 || cut.Cast.Skill >= PlayerStateSync.ArcanaOf(wizard).Length) return false;
            var arcana = AttackDice.CastBy(wizard, cut.Cast.Skill, cut.Cast.Press);
            // An aura, swords or a ring's speed: the wizard here would have it for seconds and the host's not. A refused press ended it, a cut cast did not (found by reading).
            bool hadBuff = arcana != null && cut.EndsBuff(arcana.skillExecuted, AttackDice.LastCast(wizard.playerID, cut.Cast.Skill)) && RefusedCasts.BuffLeft(arcana) > 0f;
            if (hadBuff) RefusedCasts.EndBuff(arcana!);
            if (!Knows(arcana))
            {
                // The upgraded Aqua Cooling strikes around its wizard as it begins.
                if (hadBuff) RefusedAttacks.TakeBack(wizard.playerID, cut.Cast.Skill, cut.Cast.Press);
                return hadBuff;
            }
            RefusedThings.TakeBack(wizard.playerID, cut.Cast.Skill, cut.Cast.Press, began: true);
            RefusedAttacks.TakeBack(wizard.playerID, cut.Cast.Skill, cut.Cast.Press);
            return true;
        }

        private static bool Knows(Player.SkillState? arcana)
        {
            if (arcana == null) return false;
            foreach (var type in AtOnce)
                if (type.IsInstanceOfType(arcana)) return true;
            if (Array.IndexOf(AFrameLater, arcana.GetType()) >= 0) return true;
            string name = arcana.GetType().Name;
            foreach (string each in InSteps)
                if (each.StartsWith(name + " ", StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
