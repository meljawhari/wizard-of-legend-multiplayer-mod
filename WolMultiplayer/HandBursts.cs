using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The hammer of a Hammer Throw is swung around the wizard before it flies, and one that ends in the hand bursts where its head is just then. A blow ends it, and the news of that
    // comes later than the blow: the copy's had turned on, and burst up to 3.8 units from the host's, on the other side of the wizard. A copy that had no hammer yet showed no burst at all
    // (soak-versus-4p 2026-12-30_15-26-47, 31.5, 45.2, 1102.4, 1484.0 and 1576.8 s).
    // So the news of what cut the cast short (a blow, a fall, a pull, a death) says where the head was, and the copy's bursts there. No other arcana turns around its wizard what bursts in the
    // hand: HeldShots.Droppers has all that end something there.
    // One that its player leaves by a dash bursts by itself: the press ends it as far into the swing as on the host.
    [ModFeature]
    internal static class HandBursts
    {
        private struct Place
        {
            public CastId Cast;
            public Vector2 At;
        }

        private const int LevelInHand = 4;  // of the burst: EarthHammer.burstAtkLevel until it is thrown
        private const float Radius = 2.5f, Hears = 24f, Loud = 0.35f; // as in EarthHammer.ResetProjectile

        private static readonly Place[] _ended = new Place[NetManager.MaxSlots]; // of the last cast of each wizard: where the host's ended
        private static readonly CastId[] _made = new CastId[NetManager.MaxSlots]; // guest: whose burst was made here without a hammer

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseHammerThrow), nameof(Player.UseHammerThrow.OnExit)), prefix: new HarmonyMethod(typeof(HandBursts), nameof(Leaves)));

        private static void OnSceneLoaded(string scene) => Clear();

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            Array.Clear(_ended, 0, _ended.Length);
            Array.Clear(_made, 0, _made.Length);
        }

        // Before the game lets it burst.
        private static void Leaves(Player.UseHammerThrow __instance)
        {
            if (!NetManager.IsConnected || !(HeldShots.HammerIn(__instance) is EarthHammer hammer)) return;
            int slot = __instance.parent.playerID;
            if (slot < 0 || slot >= _ended.Length) return;
            var cast = LateShots.CastOf(__instance);
            if (!cast.IsKnown) return;
            if (NetManager.IsHost) _ended[slot] = new Place { Cast = cast, At = HeadOf(hammer) };
            else if (_ended[slot].Cast.Equals(cast)) Put(hammer, _ended[slot].At);
        }

        /// <summary>Host: where the hammer of this cast ended in the hand. Ice comes a frame after the news of it: where it is now. Zero for everything else.</summary>
        internal static Vector2 PlaceOf(int slot, CastId cast)
        {
            if (!cast.IsKnown) return Vector2.zero;
            if (_ended[slot].Cast.Equals(cast)) return _ended[slot].At;
            var wizard = GameController.playerScripts[slot];
            var arcana = wizard != null ? AttackDice.CastBy(wizard, cast.Skill, cast.Press) : null;
            return arcana != null && ReferenceEquals(wizard!.fsm.currentState, arcana) && HeldShots.HammerIn(arcana) is EarthHammer hammer ? HeadOf(hammer) : Vector2.zero;
        }

        /// <summary>Guest: the host's cast was cut short, before that is shown. inHand: those shots of it that have left the hand here and not there. madeHere: this copy has made one.</summary>
        internal static void Hear(Player wizard, CutCast cut, List<Projectile> inHand, bool madeHere)
        {
            int slot = wizard.playerID;
            if (cut.Held == 0 || !(AttackDice.CastBy(wizard, cut.Cast.Skill, cut.Cast.Press) is Player.UseHammerThrow arcana)) return;
            var at = new Vector2(cut.HeldX, cut.HeldY);
            _ended[slot] = new Place { Cast = cut.Cast, At = at }; // for the one that is in the hand here too: Leaves
            foreach (var shot in inHand)
                if (shot is EarthHammer thrown && thrown != null) Put(thrown, at);
            if (madeHere || !cut.Cast.Equals(AttackDice.LastCast(slot, cut.Cast.Skill)) || _made[slot].Equals(cut.Cast)) return; // a fall is told many times
            _made[slot] = cut.Cast;
            Plugin.Log.LogInfo($"[Shots] P{slot}: the host's hammer burst in the hand, and there was none here yet: it bursts at ({at.x:F1}, {at.y:F1})");
            EarthBurst.CreateBurst(at, wizard.skillCategory, arcana.skillID, LevelInHand, Radius);
            SoundManager.PlayAudioWithDistance("EarthExplosion", (Vector2)wizard.attackOriginTrans.position, null, Hears, Loud, 1f, false);
        }

        private static Vector2 HeadOf(EarthHammer hammer) => hammer.wallCollider != null ? (Vector2)hammer.wallCollider.transform.position : (Vector2)hammer.transform.position + hammer.moveVector;

        // It turns to there around the hand, and goes the rest of the way: this wizard can stand a little beside the host's.
        private static void Put(EarthHammer hammer, Vector2 at)
        {
            Vector3 hand = hammer.transform.position;
            Vector2 now = HeadOf(hammer) - (Vector2)hand, shall = at - (Vector2)hand;
            if (now != Vector2.zero && shall != Vector2.zero)
                hammer.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(shall.y, shall.x) * Mathf.Rad2Deg - Mathf.Atan2(now.y, now.x) * Mathf.Rad2Deg) * hammer.transform.rotation;
            hammer.transform.position += (Vector3)(at - HeadOf(hammer));
        }
    }
}
