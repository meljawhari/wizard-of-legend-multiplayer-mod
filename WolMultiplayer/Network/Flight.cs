namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: one wizard on a way that the game reckons by the clock between two settled places, up to 48 units a second. Each step names the place anew, and
    /// a correction in the same step takes its place. Uses no Unity type.
    /// </summary>
    internal sealed class Flight
    {
        // From one step to the next, by the time of the game: a step of the physics is 0.01 s, and one arcana moves its wizard once a picture.
        private const float StepSec = 0.035f;
        // The host's wizard can come down a little later than the one here.
        internal const float LaterSec = 0.1f;
        // While the cast goes on: Wind Slam's signature rests between its flights, and after the last one sends two more slams out from where it stands.
        internal const float SameCastSec = 0.4f;

        private object? _cast;
        private float _at = float.MinValue, _signatureAt = -1f;

        internal void Clear()
        {
            _cast = null;
            _at = float.MinValue;
            _signatureAt = -1f;
        }

        /// <param name="now">Time of the game: in slow motion the flight is slow too.</param>
        internal void Step(object? cast, float now)
        {
            _cast = cast;
            _at = now;
            _signatureAt = -1f;
        }

        /// <summary>
        /// It begins its signature, which slows the time down. The host's can cast it only once its own flight is over, so LaterSec counts by the real time from here on: by the
        /// time of the game it took 0.8 s, and the wizard cast 1.8 units from the host's (moments-random 2026-12-29_08-45-55, 195.9 s). In any other slow motion the
        /// host's may still fly, and as slowly: there the time of the game is right.
        /// </summary>
        /// <param name="real">Real time.</param>
        internal void SignatureBegins(float real) => _signatureAt = real;

        /// <summary>
        /// It flies: whatever would move it waits. Not once it is in another state. The time of the game nearly stands still in the slow motion of a signature, so a wizard that
        /// cast one less than StepSec after a blow had cut its dash still "flew" for 0.2 to 0.6 s, and nothing led it to the host's place (stun-edge 2026-12-30_08-05-53).
        /// </summary>
        /// <param name="cast">The state that it is in now.</param>
        internal bool Goes(object? cast, float now) => now - _at <= StepSec && ReferenceEquals(cast, _cast);

        /// <summary>It flies, or has just come down: where the host's is says nothing yet.</summary>
        /// <param name="cast">The state that it is in now.</param>
        /// <param name="real">Real time.</param>
        /// <param name="wasLast">It has come down and does not fly again in this cast. The host's came down onto a body, which pushed it up to a unit aside, and the one here waited
        /// SameCastSec before anything led it there: 0.8 units off for half a second (spells-water 2026-12-29_00-44-04, 292.3 s).</param>
        internal bool Covers(object? cast, float now, float real, bool wasLast = false)
        {
            if (ReferenceEquals(cast, _cast)) return now - _at <= (wasLast ? LaterSec : SameCastSec);
            return now - _at <= LaterSec && (_signatureAt < 0f || real - _signatureAt <= LaterSec);
        }
    }
}
