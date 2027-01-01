namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: who has come into this scene, and when. A wizard that appears where another has stood for a while has
    /// just joined. When a scene begins they all appear one after the other, and nobody arrives.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class Arrivals
    {
        internal const float TogetherSec = 1f;

        private readonly float[] _since;

        internal Arrivals(int slots)
        {
            _since = new float[slots];
            SceneBegins();
        }

        internal void SceneBegins()
        {
            for (int i = 0; i < _since.Length; i++) _since[i] = float.PositiveInfinity;
        }

        /// <summary>
        /// Whether the second wizard came through a portal. The game sets it down on a free place beside the first one, or on that one's own place, with a portal.
        /// It takes a pick of exactly 0,0 for "no free place": the wizard then stays where it was created, with the small effect that all others come with
        /// (versus-match 2026-12-28_04-11-52, 23.3 s). In the museum wizards are created at 20,-88 and the first one stands there too: a pick of just that
        /// place has its portal although the wizard did not move (tutorial-path-3p 2026-12-29_16-18-09, 14.7 s).
        /// </summary>
        internal static bool ThroughPortal(float createdX, float createdY, float hostX, float hostY)
        {
            const float Same = 0.05f; // places beside another wizard are a unit away
            bool moved = System.Math.Abs(hostX - createdX) > Same || System.Math.Abs(hostY - createdY) > Same;
            return moved || System.Math.Abs(hostX) > Same || System.Math.Abs(hostY) > Same;
        }

        /// <summary>How far from the first wizard this one is set down as a round begins. The host takes a free place a unit away, not always the same.</summary>
        internal static float BesideX(int slot) => slot == 1 ? 1f : slot == 2 ? -1f : 0f;

        internal static float BesideY(int slot) => slot == 3 ? -1f : 0f;

        /// <summary>This wizard appears now. True: it joins the others.</summary>
        internal bool Joins(int slot, float now)
        {
            _since[slot] = now;
            foreach (float since in _since)
                if (now - since > TogetherSec) return true;
            return false;
        }
    }
}
