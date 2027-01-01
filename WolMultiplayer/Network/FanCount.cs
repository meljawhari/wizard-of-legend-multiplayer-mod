using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The ball of Thunder Fan's ultimate shoots a bolt every eighth of a second as it flies, and ends just when one is
    /// due. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class FanCount
    {
        internal const int Most = 24;              // then the game ends the ball
        internal const float HostSec = 0.09f, GuestSec = 0.075f; // of 0.125: since the last bolt, as the ball ends

        /// <summary>The host's word about a ball that ended here comes by then, or never: its own can fly for 3 s longer.</summary>
        internal const float ForgetSec = 4f;

        private readonly int _caster, _cast;
        private HostsCount _host;
        private float? _overAt;

        /// <param name="cast">Which cast of the wizard, see HunterNumbers.Cast.</param>
        internal FanCount(int caster = 0, int cast = 0)
        {
            _caster = caster;
            _cast = cast;
        }

        internal int Here { get; private set; }
        internal bool Over => _overAt != null;
        internal bool IsTold => _host.IsKnown;

        internal void Ends(float now) => _overAt = now;

        internal bool IsForgotten(float now) => now - _overAt > ForgetSec;

        /// <summary>Which ball the host's word is about. Null: that one is not here yet. By their order alone the word about the next
        /// ball went to one that the host had refused, or never had.</summary>
        internal static FanCount? Meant(List<FanCount> balls, int caster, int cast, float now) =>
            balls.Find(ball => ball._caster == caster && ball._cast == cast && !ball.IsTold && !ball.IsForgotten(now));

        internal void Shoots() => Here++;

        /// <summary>The ball ends: whether the bolt that was nearly due still flies. A guest rather has one too many: that one can go out.</summary>
        internal bool OneMore(float sinceLast, bool guest) =>
            Here > 0 && Here < Most && (IsTold ? _host.Missing(Here) > 0 : sinceLast >= (guest ? GuestSec : HostSec));

        /// <summary>The host's word is a byte, and all that are missing are shot at once: never more than a ball of the game has.</summary>
        internal void HostHad(int total, int streams = 0)
        {
            _host.HostHad(System.Math.Min(total, Most));
            _streams |= streams;
        }

        private int _streams; // a bit for each bolt

        /// <summary>
        /// The host's bolt, counted from 0, came to its end while the ball was still there, and sent lightning back to it.
        /// </summary>
        internal bool HostStreamed(int bolt) => bolt >= 0 && bolt < Most && (_streams >> bolt & 1) != 0;

        /// <summary>The host's word about this bolt alone, which comes at once.</summary>
        internal void HostStreams(int bolt) => _streams = WithStream(_streams, bolt);

        internal const float Reach = 16f;     // ThunderFanProjectile.maxDistance: the lightning goes no further, and not through a wall
        internal const float GuestAside = 0.4f, HostAside = 0.8f; // how far the ball can be elsewhere on the other screen. The host tells rather too often

        /// <summary>
        /// Whether a bolt that is over here sends lightning back is in doubt: the ball a little further on or back, and it would be the other way round. The ball lags or leads by a
        /// frame or a round trip on each screen, and a corner of the wall can lie on the line between.
        /// </summary>
        /// <param name="free">Whether no wall is between, for the ball where it is and so far to either side.</param>
        internal static bool IsInDoubt(float distance, float aside, bool free, bool freeOneSide, bool freeOtherSide) =>
            System.Math.Abs(distance - Reach) < aside ? free || freeOneSide || freeOtherSide : distance < Reach && (free != freeOneSide || free != freeOtherSide);

        /// <summary>The enhanced arcana throws two fans, of three and of four bolts: the number of the first bolt of each. The second has its own even if the first is missing here.</summary>
        internal static int FirstOf(bool firstFan) => firstFan ? 0 : 8;

        internal static int WithStream(int streams, int bolt) => bolt >= 0 && bolt < Most ? streams | 1 << bolt : streams;

        /// <summary>How many of the last ones the host never had.</summary>
        internal int TooMany => _host.TooMany(Here);

        /// <summary>How many the host had and this screen did not.</summary>
        internal int Missing => _host.Missing(Here);
    }
}
