#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// step-ways: a wizard throws Sonic Booms to the right, and its aim turns up. How much further to the right the booms of the copy came than the player's own, over several casts.
    /// The last throw before the turn says whether the copy turns at the right moment: a copy throws it by its player's word, and by that word it reckons how late it is (AimTrail).
    /// The first throw, five booms at once, goes by the press and no word is told of it. Its throws are 0.05 s apart, just three pictures at 60 a second, and in each cast one of them takes a fourth
    /// picture, on each screen another one. Where that falls between the first throw and the turn on one screen only, the first booms come one picture, 0.2 units, further or less far. Until
    /// 2 January 2027 that throw was the measure, and a sound state failed one step in 14 at 60 pictures (288 casts; step-ways 2027-01-02_09-20-46). Uses no Unity type.
    /// </summary>
    internal sealed class BoomsAside
    {
        /// <summary>The middle of nine casts of a sound state lies within 0.08 at any rate (430 casts, the last throw); 1.5 pictures too late are 0.3.</summary>
        internal const float SameLast = 0.10f;
        private const float UnitsPerSec = 12f; // how fast a boom flies
        private const int Throws = 5;          // the turn comes 0.25 s after the press, mostly before the fifth
        private const float NotTurned = 0.3f;  // further than this to the right: thrown before the turn

        private readonly List<float> _first = new List<float>(), _last = new List<float>();

        internal int Count => _last.Count;

        /// <summary>The middle boom of each throw, "3.04 2.43 1.98 1.52"; "-" for a throw that did not come.</summary>
        internal static string Write(IEnumerable<KeyValuePair<int, float>> booms)
        {
            var throws = booms.GroupBy(boom => boom.Key).ToDictionary(one => one.Key, one => Middle(one.Select(boom => boom.Value)));
            return string.Join(" ", Enumerable.Range(1, Throws).Select(number => throws.TryGetValue(number, out float way) ? Text(way) : "-").ToArray());
        }

        /// <summary>A cast as both screens say it. False: no told throw of it came before the turn, so it says nothing.</summary>
        internal bool Add(string own, string copys)
        {
            float?[] mine = Read(own), theirs = Read(copys);
            if (mine.Length != Throws || theirs.Length != Throws || mine[0] == null || theirs[0] == null) return false;
            int last = Throws - 1;
            while (last > 0 && !(mine[last] > NotTurned)) last--;
            if (last == 0 || theirs[last] == null) return false;
            _first.Add(theirs[0]!.Value - mine[0]!.Value);
            _last.Add(theirs[last]!.Value - mine[last]!.Value);
            return true;
        }

        internal string Said => $"the copy's last boom before the turn further aside by {Row(_last)}, its first ones by {Row(_first)}";

        /// <summary>What is wrong with the middle cast, "" = nothing. The first booms may be one picture further off than the last, for what one picture more or less between two throws does.</summary>
        internal string Wrong(int picturesPerSec)
        {
            if (Count == 0) return "no cast was seen";
            float picture = UnitsPerSec / (picturesPerSec > 0 ? picturesPerSec : 60);
            if (Math.Abs(Middle(_last)) > SameLast) return $"the last boom more than {Text(SameLast)}";
            return Math.Abs(Middle(_first)) > SameLast + picture ? $"the first booms more than {Text(SameLast + picture)}" : "";
        }

        private static float Middle(IEnumerable<float> all)
        {
            var sorted = all.OrderBy(one => one).ToArray();
            return sorted[sorted.Length / 2];
        }

        private static float?[] Read(string said) => said.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(one => float.TryParse(one, NumberStyles.Float, CultureInfo.InvariantCulture, out float way) ? way : (float?)null).ToArray();

        private static string Row(List<float> all) => string.Join(" ", all.Select(Text).ToArray());

        private static string Text(float number) => number.ToString("F2", CultureInfo.InvariantCulture);
    }
}
#endif
