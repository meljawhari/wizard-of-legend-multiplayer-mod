using System.Collections.Generic;
using System.Diagnostics;

namespace WolMultiplayer.Network
{
    // A number that goes out in fewer bytes than the game keeps it in has a largest value. One beyond it was cut and nobody was told: a phantom knight's glide of 3.3 units
    // arrived as 2.25, and an attack of 15 s as one of 8.2 s. So each such number goes through here with the name of what it is. A test build says it once for each
    // name, as an error, and the harness fails the run (Get-ModFaults); then the message needs more room. Players get the nearest value that fits.
    // One that is meant to end somewhere ("that many or more") stays a plain Min or Clamp, with its reason in coverage/squeezed.tsv (SqueezedTests).
    // Uses no Unity type.
    internal static class WireFit
    {
        private static readonly HashSet<string> _said = new HashSet<string>();

        /// <summary>A count, a number or a level. Below 0 the game means none, and 0 goes out.</summary>
        internal static byte Byte(string what, int value, int high = byte.MaxValue) => (byte)Within(what, value < 0 ? 0 : value, 0, high);

        internal static ushort UShort(string what, int value) => (ushort)Within(what, value < 0 ? 0 : value, 0, ushort.MaxValue);

        /// <summary>A time in whole milliseconds, up to 65 s. An age is the difference of two clocks, and what has just begun came out as -0.000002 s by the rounding of a float alone.
        /// Less than one millisecond below zero is 0 without a word: the message has no smaller step, and a clock of the game rounds by less than that for the first four hours.</summary>
        internal static ushort Ms(string what, float sec)
        {
            float ms = sec * 1000f;
            return ms < 0f && ms > -1f ? (ushort)0 : (ushort)Within(what, ms, 0f, ushort.MaxValue);
        }

        internal static float Within(string what, float value, float low, float high)
        {
            if (!(value < low) && !(value > high)) return value;
            float sent = value < low ? low : high;
            Say(what, value, sent);
            return sent;
        }

        [Conditional("DEBUG")]
        private static void Say(string what, float value, float sent)
        {
            lock (_said) if (!_said.Add(what)) return; // the network threads write, too
            Plugin.Log.LogError($"[Wire] '{what}' does not fit: {value} goes out as {sent}");
        }
    }
}
