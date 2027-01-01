#if DEBUG
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>A body as solid as an enemy's that rushes along, as a boss that dashes does. Whoever makes it keeps its speed up and takes it away.</summary>
    internal static class TestRam
    {
        internal static Rigidbody2D Make(Vector2 at, Vector2 velocity)
        {
            var ram = new GameObject("shove-test") { layer = LayerMask.NameToLayer("EnemyFloorContact") };
            ram.transform.position = at;
            ram.AddComponent<CircleCollider2D>().radius = 0.5f;
            var body = ram.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.mass = 50f;
            body.freezeRotation = true;
            body.velocity = velocity;
            return body;
        }
    }
}
#endif
