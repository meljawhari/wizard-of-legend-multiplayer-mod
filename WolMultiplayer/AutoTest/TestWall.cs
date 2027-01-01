#if DEBUG
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // A wall for a test, some units to the right of a wizard who has firm ground and nothing else in the way. The room's own where there is one; else a wall of the test's own, the same
    // on every screen. A step that took the first thing on a ray stood its wizard over a pit, in front of a wall on the far side of it, and took for a wall what a dragon breaks
    // (wall-places 2026-12-30_09-50-25, 0 of 18 casts).
    internal static class TestWall
    {
        // At one unit a step the search from (0, 0) found nothing, and the one from (0.7, 0.7) did: the free strip of the room lay between two rows (wall-places 2026-12-30_10-25-00).
        private const float Firm = 0.6f, Step = 0.35f, Behind = 0.5f, Height = 8f;
        private const int Around = 17; // steps to each side
        // That strip is narrower than a step too. From (2.4, 0.7) no place of 1225 lay in it, and the next step found it from (2.3, 0.0) (wall-places 2027-01-01_04-00-19).
        // So where nothing is found the same ground is searched once more, this much finer: then it does not matter where the wizard happens to stand.
        private const int Finer = 5;
        private const float LooksOn = 6f;
        private static GameObject? _own;
        private static Vector2? _proven; // the place of the step before, tried first: the steps of both wizards stand in the same one
        private static string _scene = "";

        /// <summary>Host: after a search that found nothing: what is in the way at the place where it began.</summary>
        internal static string InTheWay { get; private set; } = "";

        /// <summary>Host: where the wizard stands, and whether the room has a wall there. null: nowhere in the room.</summary>
        /// <param name="ahead">How far to the wall.</param>
        /// <param name="behind">So much free ground on the other side.</param>
        /// <param name="beside">So far to both sides of the way there is no other wall: for what asks for walls all around it, and not ahead only.</param>
        /// <param name="height">So far above the wizard's place flies what asks for those walls.</param>
        /// <param name="ownWithRoomBehind">More than 0: never the room's own wall, which may be as thin as a line, and no wall so far on the other side.</param>
        internal static Vector2? Find(Vector2 from, float ahead, float behind, out bool isTheRooms, float ownWithRoomBehind = 0f, float beside = 0f, float height = 0f)
        {
            Remove();
            InTheWay = "";
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != _scene) _proven = null;
            _scene = scene;
            if (Search(Places(from, 1), from, ahead, behind, out isTheRooms, ownWithRoomBehind, beside, height) is Vector2 found) return found;
            var fine = Places(from, Finer);
            if (Search(fine, from, ahead, behind, out isTheRooms, ownWithRoomBehind, beside, height) is Vector2 narrow) return narrow;
            InTheWay = $"{fine.Count} places tried; at the first: on it {Named(Physics2D.OverlapCircleAll(from, Firm, Not))}, to the right {Seen(from, Vector2.right, ahead + Behind)}, to the left {Seen(from, Vector2.left, behind)}";
            return null;
        }

        private static List<Vector2> Places(Vector2 from, int finer)
        {
            var places = new List<Vector2>();
            for (int x = -Around * finer; x <= Around * finer; x++)
                for (int y = -Around * finer; y <= Around * finer; y++) places.Add(from + new Vector2(x, y) * (Step / finer));
            return places;
        }

        private static Vector2? Search(List<Vector2> places, Vector2 from, float ahead, float behind, out bool isTheRooms, float ownWithRoomBehind, float beside, float height)
        {
            var near = places.OrderBy(at => (at - from).sqrMagnitude).ToList();
            if (_proven is Vector2 before) near.Insert(0, before);
            foreach (var at in ownWithRoomBehind > 0f ? new List<Vector2>() : near)
            {
                var wall = Physics2D.Raycast(at, Vector2.right, ahead + LooksOn, ChaosCollisions.layerUpperWall);
                if (wall.collider == null || wall.distance < ahead) continue;
                var place = wall.point + Vector2.left * ahead;
                if (!IsFree(place, ahead - Firm - 0.1f, behind) || !HasRoomBeside(place + height * Vector2.up, ahead, beside)) continue;
                isTheRooms = true;
                _proven = place;
                return place;
            }
            isTheRooms = false;
            foreach (var at in near)
                if (IsFree(at, ahead + Behind, behind) && HasRoomBeside(at + height * Vector2.up, ahead, beside) && (ownWithRoomBehind <= 0f || Physics2D.Raycast(at, Vector2.left, ownWithRoomBehind, ChaosCollisions.layerUpperWall).collider == null))
                {
                    _proven = at;
                    return at;
                }
            return null;
        }

        private static int Not => ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit;

        private static string Named(IEnumerable<Collider2D> things)
        {
            var names = things.Select(one => $"{one.name} ({LayerMask.LayerToName(one.gameObject.layer)})").Distinct().Take(4).ToArray();
            return names.Length == 0 ? "nothing" : string.Join(", ", names);
        }

        private static string Seen(Vector2 from, Vector2 way, float far) => Named(Physics2D.CircleCastAll(from, Firm, way, far, Not).Select(hit => hit.collider));

        private static bool IsFree(Vector2 at, float ahead, float behind)
        {
            int not = Not;
            return Physics2D.OverlapCircle(at, Firm, not) == null && Physics2D.CircleCast(at, Firm, Vector2.right, Mathf.Max(0f, ahead), not).collider == null
                && Physics2D.CircleCast(at, Firm, Vector2.left, behind, not).collider == null;
        }

        // As far as the wall ahead is not itself within that distance.
        private static bool HasRoomBeside(Vector2 at, float ahead, float beside) => beside <= 0f
            || Physics2D.OverlapCircle(at, beside, ChaosCollisions.layerUpperWall) == null
            && Physics2D.CircleCast(at, beside, Vector2.right, Mathf.Max(0f, ahead - beside - 0.1f), ChaosCollisions.layerUpperWall).collider == null;

        /// <summary>Both games: the test's own, its near side at x.</summary>
        internal static void Put(float x, float y, float thick = 1f)
        {
            Remove();
            _own = new GameObject("WallOfTheTest") { layer = LayerMask.NameToLayer("Wall") };
            _own.transform.position = new Vector3(x + thick / 2f, y, 0f);
            _own.AddComponent<BoxCollider2D>().size = new Vector2(thick, Height);
        }

        internal static void Remove()
        {
            if (_own != null) Object.DestroyImmediate(_own);
            _own = null;
        }

        /// <summary>The way to the wall on the right, as this game has it.</summary>
        internal static float Ahead(Vector2 from, float farthest)
        {
            var wall = Physics2D.Raycast(from, Vector2.right, farthest, ChaosCollisions.layerUpperWall);
            return wall.collider == null ? farthest : wall.distance;
        }
    }
}
#endif
