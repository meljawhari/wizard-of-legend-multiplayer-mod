using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// What an attack can go for, but no message can name: neither a wizard nor something with a number (EnemyNetId). In versus the game counts more than wizards among the
    /// targets: each boulder of a Boulder Shield, stone walls, decoys. The host says which way it was, and the guest takes the one of its own that is nearest to that way.
    /// It took the first one, and all arrows of an Air Sentry flew at the same boulder (soak-versus-4p 2026-12-30_08-25-10, 1557.7 s: 78 to 173 degrees apart).
    /// </summary>
    internal static class Nameless
    {
        internal static bool Is(GameObject target) => target.GetComponent<Player>() == null && !(target.GetComponentInParent<EnemyNetId>() is EnemyNetId id && id.Id >= 0);

        /// <summary>Host.</summary>
        internal static byte WayTo(Vector2 from, GameObject target)
        {
            if (target == null) return 0;
            Vector2 way = PlaceOf(target) - from;
            return Heading.Of(way.x, way.y);
        }

        /// <summary>Guest. Null: nothing without a name is here.</summary>
        internal static GameObject? Find(byte way, Vector2 from, List<GameObject> targets)
        {
            var some = targets.FindAll(target => target != null && Is(target));
            var ways = some.ConvertAll(target => PlaceOf(target) - from);
            int nearest = Heading.Nearest(way, ways.ConvertAll(to => to.x).ToArray(), ways.ConvertAll(to => to.y).ToArray());
            return nearest < 0 ? null : some[nearest];
        }

        /// <summary>Where the game aims at it: Entity.GetTargetInfoFromObject.</summary>
        internal static Vector2 PlaceOf(GameObject target)
        {
            var entity = target.GetComponentInParent<Entity>();
            return entity != null && entity.hurtBoxTransform != null ? entity.hurtBoxTransform.position : target.transform.position;
        }
    }
}
