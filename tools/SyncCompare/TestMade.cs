using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // A step of a test makes a shot on one screen alone, without a press and without a word to the others, and says so for that one shot (SyncRecorder.MadeHere: kind "apart", key "made",
    // with the slot, 1, the number of the record that it stands for, the name and why). missile-cloud makes two such missiles on the guest; whatever it showed of them lay in the last two seconds
    // of the recording, where nothing was judged, until tests waited at their end (missile-cloud-versus 2027-01-01_15-50-02, 59.7 s: five rows).
    // Left out are, on that screen only:
    //   the one shot and the one strike of that number, of a wizard, if they were written down in the moment in which the step said it, and under the name that it said;
    //   what the game shows and sounds as such a shot ends (Ends, by name), in the frame and at the place of the end of this very shot, and only if nobody is there.
    // So these stay red: a shot that the step did not name, on either screen; a shot of that name that is missing; a shot that strikes somebody, by its spark, by the number and by the health.
    internal sealed class TestMade
    {
        private const int SaidMs = 100; // the recorder says it as it writes the shot down
        private const double Beside = 1, Reach = 2; // units: the end is where the shot was in the frame before it, 0.24 from its spark; a body is less than 2 wide

        private static readonly Dictionary<string, string[]> Ends = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "HomingMissile", new[] { "cos/HitSparkEmitter", "cos/FireExplosion", "snd/FireArcEnd" } },
        };

        internal readonly Recording Game;
        internal readonly List<string> Wrong = new List<string>();
        private readonly SortedDictionary<string, int> _left = new SortedDictionary<string, int>(StringComparer.Ordinal);

        internal TestMade(Recording game)
        {
            Game = game;
            var said = game.InOrder("apart", "made");
            if (said.Count == 0) return;
            var gone = new HashSet<Rec>();
            foreach (var word in said)
            {
                string number = word.F.Length > 4 ? word.F[2] : "", name = word.F.Length > 4 ? word.F[3] : "", kind = number.StartsWith("p", StringComparison.Ordinal) ? "prj" : number.StartsWith("a", StringComparison.Ordinal) ? "atk" : "";
                var it = kind == "" ? null : game.InOrder(kind, number[1..]).Find(r => r.F[1] == name && r.F[0].StartsWith("w", StringComparison.Ordinal) && Math.Abs(r.T - word.T) <= SaidMs);
                if (it == null)
                {
                    Wrong.Add(FormattableString.Invariant($"a step names something that it made on slot {game.Slot} and that is not there, so nothing is left out for it: {string.Join(" ", word.F)}"));
                    continue;
                }
                if (!gone.Add(it)) continue;
                string why = word.F[4];
                Count($"{kind}/{name}", why);
                var end = game.InOrder("went", number).Find(r => r.T >= it.T);
                // Nothing may look for the shot of a record that is not there any more.
                foreach (var of in game.InOrder("turn", number).Concat(game.InOrder("went", number))) gone.Add(of);
                if (end == null || kind != "prj" || !Ends.TryGetValue(name, out var shows) || SomebodyAt(game, end)) continue;
                foreach (string one in shows)
                    foreach (var r in game.OfItsFrame(game.InOrder(one[..3]), end.T).Where(r => r.F[0] == one[4..] && Away(r, 1, end, 0) <= Beside && gone.Add(r)).ToList())
                        Count(one, why);
            }
            if (gone.Count == 0) return;
            Game = new Recording { Name = game.Name, Role = game.Role, Slot = game.Slot, Protocol = game.Protocol, First = game.First, Last = game.Last, Complete = game.Complete };
            foreach (var r in game.Records)
                if (!gone.Contains(r)) Game.Records.Add(new Rec { T = r.T, Index = Game.Records.Count, Kind = r.Kind, Key = r.Key, F = r.F });
        }

        private void Count(string what, string why)
        {
            string line = $"{what} on slot {Game.Slot} ({why})";
            _left[line] = (_left.TryGetValue(line, out int n) ? n : 0) + 1;
        }

        // The last place written down before that moment, and the next one: a body that runs is written down several times a second.
        private static bool SomebodyAt(Recording game, Rec end) => new[] { "wiz", "ene" }.Any(kind => game.ByKey(kind).Values.Any(places =>
            places.FindLast(p => p.T <= end.T) is { } before && Away(before, 0, end, 0) <= Reach || places.Find(p => p.T > end.T) is { } after && Away(after, 0, end, 0) <= Reach));

        private static double Away(Rec a, int x, Rec b, int bx) => Math.Sqrt(Math.Pow(a.Num(x) - b.Num(bx), 2) + Math.Pow(a.Num(x + 1) - b.Num(bx + 1), 2));

        /// <summary>One line for each thing that is not compared, for the report.</summary>
        internal IEnumerable<string> LeftOut => _left.Select(one => string.Format(CultureInfo.InvariantCulture, "Made by the test on one screen only: {0} {1}", one.Value, one.Key));
    }
}
