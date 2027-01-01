using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A long picture right before the stroke of a Freezing Lunge took it its whole way (Network/LungeWay.cs): the friend's three daggers set out up to 3.4 units behind those of the host,
    // behind the wizard and not in front of it (landing-cut-versus 2026-12-31_20-22-00, 110.7 s: 134 ms, and 21-59-09, 81.0 s: 218 ms). Now the wizard is put on by as much as the physics would have
    // carried it, up to the walls, and what it holds in front of it goes along. On every screen, for each wizard: an own one does not fall behind the host's either.
    // The other arcana that get their way at the stroke end by the physics or by a clock that begins with the way: those get both in a long picture, or neither. Those that are
    // pushed as their cast begins and strike by their picture (Explosive Charge, Creeping Tendril, the fans) have their whole way too: a picture that is put on in a long frame starts after it.
    [ModFeature]
    internal static class LungeWays
    {
        private const float HoldsAheadSec = 0.0625f; // so long the game takes to bring it from behind the wizard to the front of it
        private const float WallGap = 0.05f;

        private static readonly AccessTools.FieldRef<Player.SkillState, float> Begins = AccessTools.FieldRefAccess<Player.SkillState, float>("animExecTime");
        private static readonly AccessTools.FieldRef<Player.SkillState, float> Ends = AccessTools.FieldRefAccess<Player.SkillState, float>("cancelThreshold");
        private static readonly AccessTools.FieldRef<FreezingLungeFist, Vector3> HeldAt = AccessTools.FieldRefAccess<FreezingLungeFist, Vector3>("followOffset");
        private static readonly AccessTools.FieldRef<FreezingLungeFist, Transform> HeldBy = AccessTools.FieldRefAccess<FreezingLungeFist, Transform>("followTrans");
        private static readonly RaycastHit2D[] _walls = new RaycastHit2D[8];
        private static Collider2D? _feet;

        private static void OnSessionEnd() => _feet = null;

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(FreezingLungeFist), "Execute"), postfix: new HarmonyMethod(typeof(LungeWays), nameof(MakeUp)));

        // The game has just given the wizard its speed, and looks next whether the lunge is over.
        private static void MakeUp(FreezingLungeFist __instance)
        {
            if (!NetManager.IsConnected || !(__instance.parentEntity is Player wizard) || !(wizard.fsm.currentState is Player.FreezingLungeState lunge)) return;
            var body = wizard.rigidbody2D;
            if (body == null) return;
            var picture = wizard.anim.GetCurrentAnimatorStateInfo(0);
            float sec = LungeWay.MissedSec(picture.normalizedTime, Begins(lunge), Ends(lunge), picture.length, Time.deltaTime);
            if (sec <= 0f) return;
            Vector2 speed = body.velocity;
            _feet = wizard.floorContact != null ? wizard.floorContact.GetComponent<Collider2D>() : null;
            if (_feet == null || !_feet.enabled) return;
            Vector2 way = CopyPath.UpToWalls(_feet.bounds.center, LungeWay.Goes(body.drag, sec, Time.fixedDeltaTime) * speed, WallGap, SeesWall);
            BodyMoves.By(wizard.transform, body, way);
            body.velocity = LungeWay.Slowed(body.drag, sec, Time.fixedDeltaTime) * speed;
            if (HeldBy(__instance) != null) __instance.transform.position = HeldBy(__instance).position + Mathf.Clamp01(sec / HoldsAheadSec) * HeldAt(__instance);
        }

        // The feet as a box. A wall that it only goes along, or away from, stops nothing.
        private static bool SeesWall(Vector2 from, Vector2 way, out float distance, out Vector2 normal)
        {
            distance = 0f;
            normal = Vector2.zero;
            int count = Physics2D.BoxCastNonAlloc(from, _feet!.bounds.size, 0f, way, _walls, way.magnitude, ChaosCollisions.layerAllWallAndObst);
            bool sees = false;
            for (int i = 0; i < count; i++)
            {
                var wall = _walls[i];
                if (wall.collider.isTrigger || Vector2.Dot(wall.normal, way) >= 0f || Physics2D.GetIgnoreCollision(_feet, wall.collider) || sees && wall.distance >= distance) continue;
                sees = true;
                distance = wall.distance;
                normal = wall.normal;
            }
            return sees;
        }
    }
}
