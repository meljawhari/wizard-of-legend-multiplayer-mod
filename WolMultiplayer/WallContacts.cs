using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // A shot that ends at a wall can touch two wall colliders in the same physics step, and the game then ends it
    // twice: the ice boss's orb burst into two rings of icicles on the host and into one on the guest. Which screen
    // gets the second contact is luck, so in a session only the first one counts, for every shot.
    [ModFeature]
    internal static class WallContacts
    {
        private static readonly List<Projectile> _ended = new List<Projectile>(); // in this physics step
        private static float _step;

        /// <summary>The shot that is at a wall right now: what ends it in this moment is the wall.</summary>
        internal static Projectile? AtWall { get; private set; }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(ProjectileWallDetector), nameof(ProjectileWallDetector.OnTriggerEnter2D)),
                transpiler: new HarmonyMethod(typeof(WallContacts), nameof(OncePerStep)));

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            _ended.RemoveAll(shot => shot == null);
        }

        // The call is replaced, not the method: what is no wall for this shot must not count as its contact.
        private static IEnumerable<CodeInstruction> OncePerStep(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Projectile), nameof(Projectile.HandleWallCollision));
            int found = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(WallContacts), nameof(HitWall));
                    found++;
                }
                yield return instruction;
            }
            if (found != 1) throw new InvalidOperationException($"{found} calls of HandleWallCollision, not 1");
        }

        internal static void HitWall(Projectile shot, Collider2D wall)
        {
            if (ShotPlaceSync.FliesPast(shot, wall)) return;
            // A water shot that bounces only counts its bounces here.
            bool endsHere = !shot.goThroughWalls && !shot.boomerang && !(shot is WaterBounceProjectile);
            if (endsHere && Network.NetManager.IsConnected)
            {
                if (_step != Time.fixedTime)
                {
                    _step = Time.fixedTime;
                    _ended.Clear();
                }
                if (_ended.Contains(shot))
                {
                    if (Diagnostics.SyncRecorder.On) Plugin.Log.LogInfo($"[Shots] {shot.name} touched a second wall in one step");
                    return;
                }
                _ended.Add(shot);
                if (ShotPlaceSync.WaitsAtWall(shot) || OwnTakes.IsHeldAtWall(shot, wall)) return;
            }
            if (ReboundSync.SparkWaits(shot)) return;
            if (ReboundSync.WasShown(shot, wall)) return;
            float left = endsHere ? LastWalls.Meets(shot) : 0f;
            Vector2 at = LastWalls.PlaceOf(shot);
            AtWall = shot;
            try { shot.HandleWallCollision(wall); }
            finally { AtWall = null; }
            if (!endsHere) return;
            LastWalls.Met(shot, wall, at, left);
            PropSync.EndedAt(wall, shot);
        }
    }
}
