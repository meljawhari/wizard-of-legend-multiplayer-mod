#if DEBUG
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // Walks a scripted wizard to a point, and around what stands in the straight way, as a player would.
    internal sealed class BotWalk
    {
        private const float StallSec = 0.4f;
        private const float StallProgress = 0.1f;
        private const float SidestepSec = 0.25f;

        private float _closest = float.MaxValue;
        private float _progressAt = -1f;
        private float _sidestepUntil;
        private int _side = -1;

        internal Vector2 Toward(Vector2 from, Vector2 target)
        {
            float now = Time.time;
            Vector2 to = target - from;
            if (_progressAt < 0f || to.magnitude < _closest - StallProgress)
            {
                _closest = to.magnitude;
                _progressAt = now;
            }
            else if (now - _progressAt > StallSec)
            {
                _progressAt = _sidestepUntil = now + SidestepSec;
                _side = -_side;
                Plugin.Log.LogInfo($"[AUTOTEST] walk: blocked at {from} by {Blocker(from, to.normalized)}, stepping aside");
            }
            Vector2 ahead = to.normalized;
            return now < _sidestepUntil ? new Vector2(-ahead.y, ahead.x) * _side : ahead;
        }

        private static string Blocker(Vector2 from, Vector2 ahead)
        {
            string found = "";
            foreach (var hit in Physics2D.CircleCastAll(from, 0.5f, ahead, 1.5f))
            {
                var c = hit.collider;
                if (c.isTrigger || c.GetComponentInParent<Player>() != null) continue;
                found += $"{c.transform.root.name}/{c.name} (layer {LayerMask.LayerToName(c.gameObject.layer)}, {c.bounds}) ";
            }
            return found == "" ? "nothing found" : found;
        }
    }
}
#endif
