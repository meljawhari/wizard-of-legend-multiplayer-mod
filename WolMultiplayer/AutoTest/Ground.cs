#if DEBUG
using System.Collections.Generic;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // What a test wants under a wizard that it puts somewhere.
    internal enum Under { Floor, Pit, Wall }

    // Where a test can put a wizard down. Over a pit it falls and is carried back, 1.5 s in which nothing can touch or push it and no press casts; at the edge that is a matter of chance:
    // step-ways lost a press so (2026-12-30_16-02-02, 171.1 s), a step of attack-meets measured the way back for weeks, and playthroughs put the whole party into the pit in the middle of a room,
    // three to six times a run. In a wall the game frees it a second later. So every placement goes through here (HostPlaces, SoakBot.PlaceEverywhere): to the nearest place with floor
    // under its feet (by them the game judges) and clear of walls. If there is none the wizard stays, and the test fails by the name "no-ground". A step that wants a pit or a wall says so (Under.Pit, Under.Wall).
    // Uses no wizard: the same place gives the same answer on every screen of one level.
    internal static class Ground
    {
        private const float Around = 0.25f; // around the feet, as Entity.GetAvailableNearbyLocations
        private const float Step = 0.25f, Farthest = 8f; // the largest pit in the middle of a room is 10 wide
        private const int Ways = 16;

        internal static AutoTestRunner? Runner;

        /// <summary>The place itself, or the nearest one where a wizard can stand. Null: nowhere near.</summary>
        internal static Vector2? Near(Vector2 at)
        {
            if (IsFree(at)) return at;
            bool inWall = InWall(at);
            for (float away = Step; away <= Farthest; away += Step)
                for (int way = 0; way < Ways; way++)
                {
                    Vector2 there = at + (Vector2)(Quaternion.Euler(0f, 0f, 360f / Ways * way) * (away * Vector2.up));
                    if (!IsFree(there)) continue;
                    // Not into the room behind the wall.
                    if (inWall || Physics2D.Linecast(at, there, ChaosCollisions.layerAllWallAndObst).collider == null) return there;
                }
            return null;
        }

        /// <summary>The nearest place from which a shot can fly so far without meeting anything solid: a shot with a body of its own that is made in a wall is pushed out of it, also while it is held
        /// (ground-aims-versus 2027-01-02_05-41-17: 0.99 units). Null: none within Farthest. Over a pit it flies all the same.</summary>
        /// <param name="inTheWay">What stood in the way at the place itself; empty: nothing.</param>
        internal static Vector2? ForAShot(GameObject prefab, Vector2 at, Vector2 way, float far, float radius, out string inTheWay)
        {
            int solid = ChaosCollisions.layerAllWallAndObst;
            foreach (var body in prefab.GetComponentsInChildren<Collider2D>(true)) if (!body.isTrigger) solid |= Physics2D.GetLayerCollisionMask(body.gameObject.layer);
            inTheWay = InTheWay(at, way, far, radius, solid);
            if (inTheWay == "") return at;
            for (float away = Step; away <= Farthest; away += Step)
                for (int i = 0; i < Ways; i++)
                {
                    Vector2 there = at + (Vector2)(Quaternion.Euler(0f, 0f, 360f / Ways * i) * (away * Vector2.up));
                    if (InTheWay(there, way, far, radius, solid) == "") return there;
                }
            return null;
        }

        private static string InTheWay(Vector2 at, Vector2 way, float far, float radius, int solid)
        {
            foreach (var hit in Physics2D.CircleCastAll(at, radius, way, far, solid)) // one that it begins in counts too
                if (!hit.collider.isTrigger) return $"{hit.collider.name} ({LayerMask.LayerToName(hit.collider.gameObject.layer)})";
            return "";
        }

        /// <summary>For whoever puts wizard number slot there. The place where it then stands: wanted itself if the step wants what is under it.</summary>
        internal static Vector2 For(Player wizard, Vector2 wanted, Under under = Under.Floor)
        {
            if (under != Under.Floor) return wanted;
            if (IsFree(wanted)) return wanted;
            string what = InWall(wanted) ? "in a wall" : "over a pit";
            if (Near(wanted) is Vector2 there)
            {
                Plugin.Log.LogInfo($"[AUTOTEST] note set-on-ground wizard {wizard.playerID}: {wanted} is {what}, it is put at {there}");
                return there;
            }
            Runner?.Fail("no-ground", $"wizard {wizard.playerID} was to be put at {wanted}, {what}, and nobody can stand within {Farthest:F0} units");
            return wizard.transform.position;
        }

        /// <summary>Where a wizard touches what waits for one: the floor in its trigger that is nearest to the trigger's middle. Null: none, or the trigger is off.
        /// Not the thing's own place: the strips of some rooms lie away from it, and whoever was put there was never noticed (join-state 2026-12-28_22-14-39,
        /// 2026-12-29_15-49-28, 2026-12-30_18-08-30, room tr_ge_sew_southWalledPlatformRelicDrop).</summary>
        internal static Vector2? Inside(Component waits)
        {
            Vector2? best = null;
            float nearest = float.MaxValue;
            foreach (var strip in waits.GetComponents<Collider2D>())
            {
                if (!strip.enabled) continue;
                Bounds area = strip.bounds;
                for (float x = 0f; x <= area.extents.x; x += Step)
                    for (float y = 0f; y <= area.extents.y; y += Step)
                        for (int side = 0; side < 4; side++)
                        {
                            Vector2 at = (Vector2)area.center + new Vector2(side % 2 == 0 ? x : -x, side < 2 ? y : -y);
                            float away = x * x + y * y;
                            if (away >= nearest || !Touches(strip, at) || !IsFree(at)) continue;
                            nearest = away;
                            best = at;
                        }
            }
            return best;
        }

        /// <summary>Is a wizard that stands there in one of its triggers? The feet count.</summary>
        internal static bool IsInside(Component waits, Vector2 at)
        {
            foreach (var strip in waits.GetComponents<Collider2D>()) if (strip.enabled && Touches(strip, at)) return true;
            return false;
        }

        private static bool Touches(Collider2D strip, Vector2 at) => strip.OverlapPoint(at + PitReturn.ToFeet);

        private static bool IsFree(Vector2 at) => !IsOverPit(at) && !InWall(at);

        private static bool IsOverPit(Vector2 at) => Physics2D.OverlapCircle(at + PitReturn.ToFeet, Around, ChaosCollisions.layerPit) != null
            || Physics2D.OverlapPoint(at, ChaosCollisions.layerPit) != null; // the note "over-a-pit" asks so

        private static readonly Collider2D[] _hits = new Collider2D[8];

        // The point alone: many a step puts a wizard right beside a wall.
        private static bool InWall(Vector2 at)
        {
            int hits = Physics2D.OverlapPointNonAlloc(at, _hits, ChaosCollisions.layerAllWallAndObst);
            for (int i = 0; i < hits; i++) if (!_hits[i].isTrigger) return true;
            return false;
        }
    }
}
#endif
