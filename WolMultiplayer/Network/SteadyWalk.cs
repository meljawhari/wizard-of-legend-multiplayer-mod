namespace WolMultiplayer.Network
{
    /// <summary>
    /// Whether a cast walks with its wizard: the game sets the wizard's way and speed anew in every step or picture of it, as in a run. Whirlwind, Frost Surf and a charge
    /// that is held do. One step forward at the beginning of a blow counts too, but for no longer than StepSec, and HangWatch needs more than that. So nothing has to be waited for:
    /// with 0.04 s until a walk was believed, a Whirlwind was put back at 2.27 units past a corner and not at 1.4 to 1.8 (grabs 2026-12-29_19-53-49). By what the cast does and not by its name.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class SteadyWalk
    {
        internal const float StepSec = 0.05f; // a picture of 20 a second

        private object? _cast;
        private float _last = float.MinValue;

        internal void Clear()
        {
            _cast = null;
            _last = float.MinValue;
        }

        /// <summary>Lets go of a cast whose wizard is gone.</summary>
        internal void ForgetIf(System.Predicate<object> isGone)
        {
            if (_cast != null && isGone(_cast)) Clear();
        }

        /// <param name="now">Time of the game.</param>
        internal void Step(object? cast, float now)
        {
            _cast = cast;
            _last = now;
        }

        /// <param name="cast">The state that the wizard is in now.</param>
        internal bool Walks(object? cast, float now) => cast != null && ReferenceEquals(cast, _cast) && now - _last <= StepSec;
    }
}
