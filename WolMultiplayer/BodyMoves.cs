using UnityEngine;

namespace WolMultiplayer
{
    // Something is moved by so much, with its body. In this Unity (5.6) the place of a body that is asked for right after its transform was written is the new one already:
    // "transform.position += by; body.position += by" moved it twice (helpers 2026-12-29_11-56-16: what a wizard sets down stood as far on the other side of the
    // host's place). So the body is asked first. PatchCheck (TwiceMoved.cs) finds every method that does it the other way round.
    internal static class BodyMoves
    {
        internal static void By(Transform thing, Rigidbody2D? body, Vector2 by)
        {
            Vector2 to = body != null ? body.position + by : Vector2.zero;
            thing.position += (Vector3)by;
            if (body != null) body.position = to;
        }
    }
}
