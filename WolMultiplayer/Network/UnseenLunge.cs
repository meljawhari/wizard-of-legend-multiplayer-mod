namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: whether the host's hits by the marks of a Chaos Lunge on one wizard come from a lunge that this screen did not see.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class UnseenLunge
    {
        // Between two of its hits. The touch itself is one too, half a second before them.
        internal const float LeastSec = 0.05f, MostSec = 0.4f;
        // After marks that this screen did see the host's last hits are still on their way: as long as the way there and back, since
        // the player who lunged saw them first. A lunge that was not seen and comes this soon hits on for longer, and is noticed then.
        internal const float NewsSec = 0.5f;

        private float _hitAt = -1000f, _seenAt = -1000f;

        /// <summary>In each frame in which the wizard has marks that began here by themselves.</summary>
        internal void Seen(float now) => _seenAt = now;

        /// <summary>The host's hit. True: the wizard should have marks and never got them. has: it has some.</summary>
        internal bool Hit(bool has, float now)
        {
            float since = now - _hitAt;
            _hitAt = now;
            return !has && since >= LeastSec && since <= MostSec && now - _seenAt > NewsSec;
        }

        /// <summary>No hit has come for so long that the host's marks are gone.</summary>
        internal bool IsOver(float now) => now - _hitAt > MostSec;
    }
}
