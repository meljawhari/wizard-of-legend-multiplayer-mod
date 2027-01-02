using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The slam of a Shock Whip lashes three times at each one that the whip has met by then. The host's met the second one in the frame of its first lash, just after it, and
    // lashed him twice; on every guest both had been met before that lash, so he got three (soak-versus-4p 2026-12-30_15-26-47, 928.1 s). The host's word about each one it met
    // (TargetCaught) says how many lashes there had been. A friend's copy lashes nobody before that word is here: a lash that it is late for comes with it. The own wizard's lashes
    // at once at whom it met. Damage is the host's.
    [ModFeature]
    internal static class WhipLashes
    {
        private static readonly LashBook<Transform>[] _books = NewBooks();
        private static Transform? _makingUp; // a lash that the word came too late for, at this one
        private static int _nth;

        private static LashBook<Transform>[] NewBooks()
        {
            var books = new LashBook<Transform>[NetManager.MaxSlots];
            for (int i = 0; i < books.Length; i++) books[i] = new LashBook<Transform>();
            return books;
        }

        /// <summary>This lash is none of the row that the game makes right now.</summary>
        internal static bool IsMakingUp => _makingUp != null;

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockWhip), nameof(Player.UseShockWhip.CreateGroundShock)),
                prefix: new HarmonyMethod(typeof(WhipLashes), nameof(Begins)) { priority = Priority.Last }, // its dice are there
                finalizer: new HarmonyMethod(typeof(WhipLashes), nameof(IsOver)));

        private static void ForgetGone() => OnSessionEnd();

        private static void OnSessionEnd()
        {
            foreach (var book in _books) book.Clear();
            _makingUp = null;
            _nth = 0;
        }

        /// <summary>A cast begins under the name of one that never was (RefusedCounts.Begins).</summary>
        internal static void NamedAgain(int slot, CastId cast) => _books[slot].NamedAgain(cast);

        // Of its last cast.
        private static LashBook<Transform>? BookOf(Player.SkillState whip)
        {
            var wizard = whip.parent;
            if (wizard == null || wizard.playerID < 0 || wizard.playerID >= _books.Length) return null;
            var cast = AttackDice.LastCast(wizard.playerID, Array.IndexOf(wizard.assignedSkills, whip));
            if (!cast.IsKnown) return null;
            _books[wizard.playerID].Of(cast);
            return _books[wizard.playerID];
        }

        private static void Begins(Player.UseShockWhip __instance, List<Transform> ___targetList, out Transform[]? __state)
        {
            __state = null;
            if (!NetManager.SessionActive || !(BookOf(__instance) is LashBook<Transform> book)) return;
            if (_makingUp != null)
            {
                // Each one it lashes takes one roll of these dice.
                for (int i = book.Before(_makingUp, _nth); i > 0; i--) _ = UnityEngine.Random.insideUnitCircle;
                return;
            }
            var met = ___targetList.ToArray();
            bool copy = !NetManager.IsHost && __instance.parent.playerID != NetManager.OwnSlot;
            var now = book.Lash(met, whom => copy && whom != null && ArcanaMeets.IsTold(whom.GetComponent<Entity>()));
            if (NetManager.IsHost) return;
            __state = met;
            ___targetList.Clear();
            ___targetList.AddRange(now);
        }

        // With nobody left the game ends the cast. One that is left out for now is still there.
        private static void IsOver(List<Transform> ___targetList, Transform[]? __state, ref bool __result)
        {
            if (__state == null) return;
            if (___targetList.Count < __state.Length) __result = true;
            ___targetList.Clear();
            ___targetList.AddRange(__state);
        }

        /// <summary>Host: how many lashes there have been in this cast.</summary>
        internal static byte Made(object who) => who is Player.UseShockWhip whip && BookOf(whip) is LashBook<Transform> book ? Numbers.InAByte(book.Made) : (byte)0;

        /// <summary>Guest: the host's word.</summary>
        internal static void Hear(Player.SkillState state, Entity target, byte lashes)
        {
            if (state is Player.UseShockWhip whip) BookOf(whip)?.Hear(target.transform, lashes);
        }

        /// <summary>Guest: he is in the list now. The lashes that he should have had by now.</summary>
        internal static void MakeUp(Player.SkillState state, Entity target)
        {
            if (!(state is Player.UseShockWhip whip) || !(BookOf(whip) is LashBook<Transform> book)) return;
            foreach (int nth in book.Missing(target.transform)) LateMeets.Lash(whip, target, nth);
        }

        /// <summary>From which lash on the host's whip lashed him.</summary>
        internal static int First(Player.SkillState state, Entity target) => BookOf(state)?.First(target.transform) ?? 0;

        /// <summary>Makes one lash of its own, with the dice of the nth.</summary>
        internal static void Apart(Player.SkillState state, Entity target, int nth, Action lash)
        {
            _makingUp = target.transform;
            _nth = nth;
            try { AttackDice.AsUse(state, "CreateGroundShock", nth, lash); }
            finally { _makingUp = null; }
        }
    }
}
