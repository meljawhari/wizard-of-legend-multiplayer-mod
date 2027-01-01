using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A phantom knight strikes up, down, left or right, by where its target stands. Near a diagonal the target stands a little elsewhere on a
    /// guest's screen, and the same strike went to another side there. So the host says to which side each strike went; a guest's knight that is
    /// about to strike near a diagonal waits for that. After the strike the knight runs on through its target, and the host says that way too: after its last strike
    /// nothing else puts it right, and it vanished 5 units from the host's (spells-chaos 2026-12-29_18-17-01, 184.8 s). No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class StrikeSides
    {
        internal const byte Up = 0, Right = 1, Down = 2, Left = 3; // the game's FacingDirection
        internal const float Reach = 2.5f; // PhantomKnight.FixedUpdate: it strikes when its target is nearer

        /// <summary>
        /// By how much |x| and |y| of the way to the target can differ between the screens, together. In spells-chaos of versions 459, 464 and 472:
        /// 0.31 units for half of 344 strikes, 0.87 for 90 and 1.14 for 95 of 100.
        /// </summary>
        internal const float Doubt = 1.2f;

        private const int Rounds = 8; // a knight has six at most

        private readonly byte[] _told = new byte[Rounds]; // side + 1, 0: not told
        private readonly byte[] _ways = new byte[Rounds];

        /// <summary>The game's own choice (Entity.FaceTarget).</summary>
        internal static byte Of(float x, float y) => Math.Abs(x) > Math.Abs(y) ? x >= 0f ? Right : Left : y > 0f ? Up : Down;

        /// <summary>The host's knight may see its target on another side.</summary>
        internal static bool IsInDoubt(float x, float y) => Math.Abs(Math.Abs(x) - Math.Abs(y)) < Doubt;

        /// <param name="left">How many strikes the knight had left, this one too.</param>
        /// <param name="way">Which way it runs on, see SharedRun.Way.</param>
        internal void Told(int left, byte side, byte way)
        {
            if (left < 0 || left >= Rounds || side > Left) return;
            _told[left] = (byte)(side + 1);
            _ways[left] = way;
        }

        /// <summary>The way in which the host's knight ran on after this strike, of length 1. False: not told.</summary>
        internal bool RunsOn(int left, out float x, out float y)
        {
            x = y = 0f;
            if (!IsTold(left, out _)) return false;
            double angle = _ways[left] * Math.PI / 128;
            x = (float)Math.Cos(angle);
            y = (float)Math.Sin(angle);
            return true;
        }

        internal bool IsTold(int left, out byte side)
        {
            side = left >= 0 && left < Rounds && _told[left] > 0 ? (byte)(_told[left] - 1) : (byte)0;
            return left >= 0 && left < Rounds && _told[left] > 0;
        }

        /// <summary>It would strike now. True: not yet, the host's word could be another than what is seen here.</summary>
        /// <param name="x">The way to its target.</param>
        /// <param name="dead">Its target is: the body lies elsewhere on every screen, so any side is in doubt.</param>
        /// <param name="flees">It is thrown away, or dashes: the host's knight may just have missed it, and then it goes after it.</param>
        /// <param name="sinceFirst">How long it has waited for this.</param>
        internal bool Waits(int left, float x, float y, float sinceFirst, int rttMs, bool dead = false, bool flees = false) =>
            x * x + y * y < Reach * Reach && !IsTold(left, out _) && (dead || flees || IsInDoubt(x, y)) && sinceFirst < SharedRun.Patience(rttMs);
    }
}
