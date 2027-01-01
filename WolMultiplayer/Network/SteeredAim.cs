namespace WolMultiplayer.Network
{
    /// <summary>
    /// The aim that steers what the own wizard has in the air (Sonic Booms) goes out in the picture in which it turns, and does not wait for the 60 Hz slot of the inputs. The words of the throws go
    /// out at once, and by their age a friend's copy reckons how late it is: an aim that waited one or two pictures more turned its booms so much later, always to the same side
    /// (step-ways+fps120 2027-01-01_09-37-45: 0.14 units in the middle of nine casts).
    /// Only a flick: the numbers of the inputs are clocks in many places (StunnedInput.Known, SpentMeter.ActedOnAfter, OwnPresses.Forgotten), and a mouse that turns slowly all the time
    /// must not make them run twice as fast. Less than this turn waits for the slot, as before. Uses no Unity type.
    /// </summary>
    internal static class SteeredAim
    {
        internal const float ShortestSec = 0.0078f; // between two inputs for this alone: a picture at 120 a second, which is never quite even. A host lets 300 a second pass (FloodGuard)
        private const float SameWay = 0.98481f;     // the cosine of ten degrees

        internal static bool HasTurned(float x, float y, float saidX, float saidY)
        {
            float now = x * x + y * y, said = saidX * saidX + saidY * saidY;
            if (now == 0f || said == 0f) return now != said;
            float along = x * saidX + y * saidY;
            return along <= 0f || along * along < SameWay * SameWay * now * said;
        }

        /// <summary>Whether this aim goes out now, so long after the last input.</summary>
        internal static bool GoesOut(bool steers, float sinceLastSec, float x, float y, float saidX, float saidY) =>
            steers && sinceLastSec >= ShortestSec && HasTurned(x, y, saidX, saidY);
    }
}
