#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// For steps in which the host's word names another place than the one where the guest's own met somebody: whether the guest's went to the place
    /// that the word names. Not by how far it was moved: after a slow picture of the guest's, a friend's arrows begin up to 1.5 units further on, where
    /// they meet a knight that stands there. The word then rightly moves them by 1 or 2 units and not by 3 (arcana-meets-1 2026-12-29_15-06-26,
    /// guest-elsewhere-ChargedArrow-host). Uses no Unity type: unit tests.
    /// </summary>
    internal static class WordPlaces
    {
        internal const string Met = "met", Put = "put";
        internal const float Same = 0.5f;      // units
        internal const float NoNeed = 1f;      // MeetingBook does not move one that is nearer

        internal static string Say(string how, int target, float x, float y) =>
            string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2:F2},{3:F2}", how, target, x, y);

        /// <param name="host">What the host noted: where each of its own met the target.</param>
        /// <param name="guest">The same of the guest, and where the place of the touch lies since the word moved the thing.</param>
        /// <param name="beside">So far to the right of the host's place lies the one that the word named.</param>
        /// <returns>What is wrong, or null.</returns>
        internal static string? Wrong(string host, string guest, int target, float beside)
        {
            var named = Of(host, Met, target).Select(at => new KeyValuePair<float, float>(at.Key + beside, at.Value)).ToList();
            var put = Of(guest, Put, target);
            if (named.Count == 0) return "the host's met nobody, so nothing is tested";
            if (put.Count == 0)
                return Of(guest, Met, target).Any(at => Nearest(named, at) <= NoNeed)
                    ? "the guest's had met its target where the word says, so nothing is tested" : "the guest's stayed where it had met its target";
            float off = put.Max(at => Nearest(named, at));
            return off <= Same ? null : string.Format(CultureInfo.InvariantCulture, "the guest's was put {0:F2} units from the place that the word named", off);
        }

        private static float Nearest(List<KeyValuePair<float, float>> places, KeyValuePair<float, float> at) =>
            places.Min(place => (float)Math.Sqrt((place.Key - at.Key) * (place.Key - at.Key) + (place.Value - at.Value) * (place.Value - at.Value)));

        private static List<KeyValuePair<float, float>> Of(string report, string how, int target)
        {
            string begins = $"{how}:{target}:";
            return report.Split(' ').Where(word => word.StartsWith(begins, StringComparison.Ordinal)).Select(word => word.Substring(begins.Length).Split(','))
                .Select(at => new KeyValuePair<float, float>(float.Parse(at[0], CultureInfo.InvariantCulture), float.Parse(at[1], CultureInfo.InvariantCulture))).ToList();
        }
    }
}
#endif
