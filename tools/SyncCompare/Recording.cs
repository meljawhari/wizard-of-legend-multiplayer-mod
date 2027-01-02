using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SyncCompare
{
    internal sealed class Rec
    {
        public long T;              // ms on the host clock
        public int Index;           // position in the file
        public string Kind = "", Key = "";
        public string[] F = Array.Empty<string>();

        private double[]? _numbers;     // NaN = not asked for yet

        public double Num(int field)
        {
            if (_numbers == null) Array.Fill(_numbers = new double[F.Length], double.NaN);
            double value = _numbers[field];
            return double.IsNaN(value) ? _numbers[field] = Plain(F[field], out double plain) ? plain : double.Parse(F[field], CultureInfo.InvariantCulture) : value;
        }

        private static readonly double[] TenTo = { 1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15 };

        /// <summary>The value of a number as the recorder writes nearly all: digits, perhaps with a point and a minus, 15 at most. A whole number of so few digits and a power of ten
        /// are exact, so their quotient is the same number that double.Parse finds, bit for bit. False: ask double.Parse.</summary>
        internal static bool Plain(ReadOnlySpan<char> s, out double value)
        {
            value = 0;
            int i = s.Length > 0 && s[0] == '-' ? 1 : 0, point = -1, digits = 0;
            bool minus = i == 1;
            long whole = 0;
            for (; i < s.Length; i++)
            {
                int digit = s[i] - '0';
                if ((uint)digit <= 9) { whole = whole * 10 + digit; if (++digits > 15) return false; }
                else if (s[i] == '.' && point < 0 && digits > 0) point = digits;
                else return false;
            }
            if (digits == 0 || point == digits) return false;
            value = point < 0 ? whole : whole / TenTo[digits - point];
            if (minus) value = -value;
            return true;
        }
    }

    /// <summary>One WOLREC 1 file.</summary>
    internal sealed class Recording
    {
        internal const string FirstLine = "WOLREC 1";

        /// <summary>A field that is a name. The recorder writes "-" for an empty one (RecordWriter.Text), and that is no name.</summary>
        internal static string Named(string field) => field == "-" ? "" : field;

        /// <summary>The game has several of many sounds, and each screen takes any of them: EnemyHurt0 to EnemyHurt4.</summary>
        internal static string SoundFamily(string name) => name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

        // Fields after the key: how many a record must have, and which of them are numbers.
        // Numbers beyond the count only some records of the kind have.
        private static readonly Dictionary<string, (int Count, int[] Numbers)> Shapes =
            new Dictionary<string, (int, int[])>
            {
                ["hdr"] = (6, new[] { 1 }), ["clk"] = (2, new[] { 0, 1 }),
                ["scene"] = (1, new int[0]), ["room"] = (1, new int[0]),
                ["til"] = (3, new[] { 0, 1 }),
                ["wiz"] = (5, new[] { 0, 1, 2 }), ["wst"] = (2, new int[0]),
                ["pic"] = (5, new[] { 1, 2, 3, 4 }),
                ["move"] = (8, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }),
                ["ene"] = (4, new[] { 0, 1, 2 }), ["est"] = (1, new int[0]), ["hst"] = (1, new int[0]),
                ["esp"] = (3, new[] { 1, 2 }), ["edie"] = (0, new int[0]), ["wake"] = (0, new int[0]), ["rest"] = (2, new[] { 0, 1 }), ["held"] = (1, new int[0]),
                ["min"] = (3, new[] { 1, 2 }), ["prj"] = (4, new[] { 2, 3 }), ["back"] = (2, new[] { 1 }),
                ["gone"] = (3, new[] { 2 }), ["went"] = (2, new[] { 0, 1 }), ["knt"] = (5, new[] { 1, 2, 3 }), ["xtra"] = (1, new int[0]), ["hush"] = (2, new[] { 1, 2, 3 }), ["wipe"] = (4, new[] { 1, 2, 3 }), ["over"] = (3, new[] { 1, 2 }), ["late"] = (1, new[] { 0 }), ["only"] = (0, new int[0]),
                ["atk"] = (4, new[] { 2, 3, 4, 5, 6, 7 }), ["bend"] = (5, new[] { 1, 2, 3, 4 }), ["again"] = (5, new[] { 2, 3, 4 }), ["warn"] = (4, new[] { 2, 3 }), ["way"] = (2, new[] { 1 }), ["turn"] = (2, new int[0]), ["aims"] = (4, new[] { 0, 1, 2, 3 }),
                ["hp"] = (1, new[] { 0 }), ["dmg"] = (3, new[] { 0 }), ["hit"] = (3, new[] { 0 }), ["dead"] = (0, new int[0]), ["blow"] = (2, new[] { 0 }),
                ["gold"] = (2, new[] { 0, 1 }), ["item"] = (1, new int[0]), ["wear"] = (2, new int[0]),
                ["loot"] = (4, new[] { 2, 3 }), ["lgon"] = (0, new int[0]),
                ["pick"] = (4, new[] { 2, 3 }), ["cos"] = (3, new[] { 1, 2 }), ["hid"] = (3, new[] { 1, 2 }), ["also"] = (3, new[] { 1, 2 }),
                ["snd"] = (5, new[] { 1, 2 }), ["mus"] = (1, new int[0]), ["stay"] = (1, new[] { 0 }), ["lit"] = (1, new[] { 0 }),
                ["inv"] = (2, new int[0]), ["orb"] = (3, new[] { 1, 2 }), ["apart"] = (2, new[] { 0, 1 }), ["feel"] = (2, new[] { 1, 3 }), ["stick"] = (3, new[] { 0, 1, 2 }),
                ["chg"] = (2, new[] { 1 }), ["num"] = (2, new[] { 1 }), ["sign"] = (2, new[] { 1 }), ["run"] = (1, new[] { 0 }),
                ["slow"] = (1, new[] { 0 }), ["veil"] = (1, new[] { 0 }), ["end"] = (0, new int[0]),
            };

        internal string Name = "", Role = "", Slot = "", Protocol = "";
        internal readonly List<Rec> Records = new List<Rec>();
        internal long First, Last;
        /// <summary>False when the recorder stopped before the session did: a write error, or the game was killed.</summary>
        internal bool Complete;

        // A long recording has several hundred thousand records, and a rule asks for a few of them again and again. The lists
        // are made once, so nobody may change them. Records and their times are final once the file is read.
        private static readonly List<Rec> None = new List<Rec>();
        private Dictionary<string, List<Rec>>? _ofKind;
        private readonly Dictionary<string, List<Rec>> _inOrder = new Dictionary<string, List<Rec>>();
        private readonly Dictionary<string, Dictionary<string, List<Rec>>> _ofKey = new Dictionary<string, Dictionary<string, List<Rec>>>();
        private List<Rec>? _frames;
        private long[] _latest = Array.Empty<long>();   // the latest time among the frames up to this one

        /// <summary>Whether its recorder wrote the look of each effect that it left out beside another (kind "also"): its header says so before the time.</summary>
        internal bool KeepsLooks => Of("hdr").FirstOrDefault()?.F is { Length: > 6 } hdr && hdr[5] == "also";

        /// <summary>In the order of the file.</summary>
        internal List<Rec> Of(string kind) =>
            (_ofKind ??= Split(Records, r => r.Kind)).GetValueOrDefault(kind, None);

        // Neighbours are often of one sort, so the last one is looked at first.
        private static Dictionary<string, List<Rec>> Split(List<Rec> records, Func<Rec, string> by)
        {
            var all = new Dictionary<string, List<Rec>>();
            string? last = null;
            List<Rec> its = None;
            foreach (var r in records)
            {
                string key = by(r);
                if (key != last && !all.TryGetValue(last = key, out its!)) all[key] = its = new List<Rec>();
                its.Add(r);
            }
            return all;
        }

        /// <summary>In order of time.</summary>
        internal List<Rec> InOrder(string kind) =>
            _inOrder.TryGetValue(kind, out var all) ? all : _inOrder[kind] = Sorted(Of(kind));

        // A host's always are. Only a guest's corrected clock goes back now and then.
        private static List<Rec> Sorted(List<Rec> records)
        {
            for (int i = 1; i < records.Count; i++)
                if (records[i].T < records[i - 1].T) return records.OrderBy(r => r.T).ToList();
            return records;
        }

        /// <summary>Those of one wizard, enemy or drop, in order of time.</summary>
        internal List<Rec> InOrder(string kind, string key) => ByKey(kind).GetValueOrDefault(key, None);

        /// <summary>The same of every wizard, enemy or drop; the one that comes first in time is the first.</summary>
        internal Dictionary<string, List<Rec>> ByKey(string kind) =>
            _ofKey.TryGetValue(kind, out var keys) ? keys : _ofKey[kind] = Split(InOrder(kind), r => r.Key);

        /// <summary>One value of the kind "feel" (hitchMs, frameMs ...), in order of time. A long run has 44 000 rows of them all, and only some hundred are
        /// long frames: a rule that goes through all rows for each picture took most of the time of a comparison.</summary>
        internal List<Rec> Feel(string what)
        {
            if (_feel == null)
            {
                _feel = Split(InOrder("feel"), r => r.F[0]);
                // Both kinds together: a slow frame lies beside a hitch as often as beside its like.
                foreach (var kind in Split(AsTheyEnded(InOrder("feel").FindAll(r => LongOnes.Contains(r.F[0]))), r => r.F[0])) _feel[kind.Key] = kind.Value;
                _longestHitch = (long)Math.Ceiling(Feel("hitchMs").Select(r => r.Num(1)).DefaultIfEmpty(0).Max());
            }
            return _feel.GetValueOrDefault(what, None);
        }

        /// <summary>
        /// The length of a long frame whose row the recorder wrote at that moment, 0 = none. In the frame that tells it the game's pictures go on by just that length. Feel puts such a row at the end of
        /// the silence, which can be a good while sooner: a water minion's picture was drawn 28 ms after that, in the same frame of 139 ms (moments-random 2026-12-31_01-53-58, 134.6 s).
        /// </summary>
        internal double LongFrameToldAt(long at, int withinMs) => (_told ??= InOrder("feel").FindAll(r => r.F[0] == "hitchMs")).FindAll(r => Math.Abs(r.T - at) <= withinMs).Select(r => r.Num(1)).DefaultIfEmpty(0).Max();

        private List<Rec>? _told;

        private static readonly string[] LongOnes = { "hitchMs", "slowMs" };

        // The one place that says when a long frame was. The engine tells a frame's length with the frame after it, and if that one is long too, a good while later: a knight was hit just before
        // one of 225 ms, and 225 was written 113 ms after its end, while the row at its end said 121, the length of the one before (moved-aside 2026-12-29_22-18-19, 162.4 s). A frame shows in
        // the recording as a silence, so each length goes to the silence that fits it best, at its row or one frame before it. Where none fits (another clock, a level load) the row stays.
        // It stays too where it is right already: the frame began, counted back from the row, just where the silence does. What the game wrote before it was over made the silence shorter:
        // the recorder's own memory was cleared for 91 of 105 ms, and then it wrote its pictures of that frame (ground-aims 2026-12-30_06-26-33, 201.2 s).
        // A slow one (25 to 50 ms) in whose middle the game wrote has two short silences, each no longer than a usual frame. One of 29.6 ms that stood at its right row was put on the frame before it, and a
        // slide in it seemed to be longer than a frame (relics-duel-9 2026-12-30_19-34-32, 119.5 s). So for these it is enough that a silence of half the frame begins just where the frame did.
        private List<Rec> AsTheyEnded(List<Rec> told)
        {
            const double Half = 0.5;
            const int JustThereMs = 2;
            const double Least = 0.7; // of the frame: at its beginning the game still writes
            const int Rounding = 5, ClearlyMs = 10, UsualMs = 50; // a frame that was longer than this has a row itself
            if (_times == null) Array.Sort(_times = Records.Select(r => r.T).ToArray());
            var hitches = InOrder("feel").FindAll(r => r.F[0] == "hitchMs");
            // Between two usual frames it is silent as well. A frame of 28.8 ms that stood at its right row was put on such a silence, of 21 ms, and what broke in it seemed to have done so a
            // frame later (playthrough-hard 2026-12-29_21-17-38, 694.6 s). So a silence must be nearer to the length that was told than to a usual one.
            var lengths = InOrder("feel").Where(r => r.F[0] == "frameMs").Select(r => r.Num(1)).OrderBy(ms => ms).ToList();
            double usual = lengths.Count == 0 ? 0 : lengths[lengths.Count / 2];
            var fits = new List<(double Off, int Row, long Silence, long End)>();
            for (int n = 0; n < told.Count; n++)
            {
                var row = told[n];
                double ms = row.Num(1);
                int next = Comparer.FirstAtOrAfter(hitches, row.T + 1);
                double after = next < hitches.Count && hitches[next].T - hitches[next].Num(1) <= row.T ? hitches[next].Num(1) : UsualMs;
                int i = Array.BinarySearch(_times, row.T);
                for (; i > 0 && row.T - _times[i] <= after + Rounding; i--)
                {
                    long silent = _times[i] - _times[i - 1];
                    double begins = Math.Abs(row.T - ms - _times[i - 1]);
                    if (row.F[0] == "slowMs" && _times[i] < row.T && begins <= JustThereMs && silent >= Half * ms && silent < ms)
                    {
                        fits.Add((begins, n, _times[i], row.T));
                        continue;
                    }
                    if (silent < Least * ms || silent - usual <= ms - silent || silent > ms + Rounding) continue;
                    if (_times[i] < row.T && begins <= Rounding && ms - silent > ClearlyMs) fits.Add((begins, n, _times[i], row.T));
                    else fits.Add((Math.Abs(silent - ms), n, _times[i], _times[i]));
                }
            }
            // Its length is told with the frame after it. So where two silences fit it is the later one, unless that was a long frame of its own, with its own row. The last boss's beams were made and
            // taken back in a frame of 31.94 ms with a silence of 26, and the one before, of 31, in which nobody had written anything, was nearer in length (attack-meets-4 2026-12-30_20-24-46, 373.9 s).
            var claims = fits.GroupBy(f => f.Silence).ToDictionary(g => g.Key, g => g.Select(f => f.Row).Distinct().Count());
            var latest = fits.Where(f => claims[f.Silence] == 1).GroupBy(f => f.Row).ToDictionary(g => g.Key, g => g.Max(f => f.Silence));
            fits.RemoveAll(f => latest.TryGetValue(f.Row, out long later) && f.Silence < later);
            // A silence is one frame: two long ones on end took the same, and the picture that threw the confetti of a victory was none any more (soak-versus-4p 2026-12-29_22-02-09, 1400.5 s).
            var ends = new Dictionary<int, long>();
            var taken = new HashSet<long>();
            foreach (var (_, n, silence, end) in fits.OrderBy(f => f.Off).ThenBy(f => f.Row))
                if (!ends.ContainsKey(n) && taken.Add(silence)) ends[n] = end;
            // One in which the game wrote is no silence. But a frame of 35 ms does not lie between two pictures that are 8 ms apart: it ended with the earlier one. That one counts from its own
            // end, not from its row: a frame of 254 ms was written 123 ms late, and the next one, of 224, was put on that row, 117 ms too early (versus-match-chaos 2026-12-30_00-37-58, 111.1 s).
            for (int n = 1; n < told.Count; n++)
            {
                long before = ends.TryGetValue(n - 1, out long itsEnd) ? itsEnd : told[n - 1].T;
                if (ends.ContainsKey(n) || told[n].T == told[n - 1].T) continue;
                double ms = told[n].Num(1);
                if (told[n].T - before < Least * ms) ends[n] = before;
                else if (before + ms <= told[n].T && told[n].T - before - ms <= Rounding) ends[n] = before + (long)ms; // it began as that one ended: the confetti of 1400.5 s
            }
            return told.Select((row, n) => !ends.TryGetValue(n, out long end) || end == row.T ? row
                : new Rec { T = end, Index = row.Index, Kind = row.Kind, Key = row.Key, F = row.F }).OrderBy(r => r.T).ToList();
        }

        private Dictionary<string, List<Rec>>? _feel;
        private long _longestHitch;

        /// <summary>The long frames (hitchMs) that ended at the first moment or later and began at the second or sooner.</summary>
        internal IEnumerable<Rec> Hitches(long endedFrom, long begunTo)
        {
            var all = Feel("hitchMs");
            for (int i = Comparer.FirstAtOrAfter(all, endedFrom); i < all.Count && all[i].T <= begunTo + _longestHitch; i++)
                if (all[i].T - all[i].Num(1) <= begunTo) yield return all[i];
        }

        // The recorder reads its clock for each entry and writes whole milliseconds, and a frame's beginning is reckoned back from the row that tells its length.
        private const int OneCallMs = 2;

        /// <summary>Whether all of this lay within one frame, so that nothing of it could be shown. What was written as that frame began may lie that clock's error before the beginning
        /// that is reckoned: an attack at 12450 and its shot at 12460 in a frame of 39.49 ms whose row stood at 12490 (cast-back-flak-early 2027-01-02_04-57-34).
        /// What lasted longer than the frame did not lie within it: the picture before it showed that all through the long one.</summary>
        internal bool InOneFrame(long from, long to) => SlowFrames(to, from + OneCallMs).Any(f => to - from <= f.Num(1));

        // The frames over 50 ms, and from WINDOWS814 on also those that took half as long again as is usual (slowMs, 25 to 50 ms).
        internal IEnumerable<Rec> SlowFrames(long endedFrom, long begunTo) => Hitches(endedFrom, begunTo)
            .Concat(Comparer.Between(Feel("slowMs"), endedFrom, begunTo + LongestSlowMs).Where(r => r.T - r.Num(1) <= begunTo));

        /// <summary>How much (ms) of the time between two moments this game spent in slow frames.</summary>
        internal double InSlowFrames(long from, long to)
        {
            double sum = 0, until = from;
            foreach (var r in SlowFrames(from, to).OrderBy(r => r.T))
            {
                sum += Math.Max(0, Math.Min(to, r.T) - Math.Max(until, r.T - r.Num(1)));
                until = Math.Max(until, Math.Min(to, r.T));
            }
            return sum;
        }

        private const int LongestSlowMs = 50, SameFrameMs = 5;
        private const int FrameMs = 25; // half a frame more than one at 60 pictures a second; what takes longer is on record as slow (FeelMetrics.SlowMs)

        // Of 1.2 million gaps between two entries (14 runs, all at 60 pictures a second) hardly any is 8 ms long: within a frame they are shorter, from one frame to the next
        // longer. So half a frame tells the two apart, and no rule needs a number of its own. A spark 7 ms after its word was called another moment (O137), for 5 ms had
        // been written into that rule.

        /// <summary>Whether two entries of this recording were made in the same frame, however slow it was. The only way to ask that: see windows.tsv.</summary>
        internal bool SameFrame(long a, long b) =>
            Math.Abs(a - b) <= SameFrameMs || Math.Abs(a - b) <= LongestOfAll && !DrewBetween(Math.Min(a, b), Math.Max(a, b));

        // No frame was longer, so what lies further apart needs no look: rules ask this of every row of a list.
        private long LongestOfAll => _longestOfAll ??= (long)Math.Ceiling(new[] { "frameMs", "slowMs", "hitchMs" }.SelectMany(Feel).Select(r => r.Num(1)).DefaultIfEmpty(0).Max());
        private long? _longestOfAll;

        internal bool NotBefore(long t, long start) => t >= start || SameFrame(t, start);
        internal bool NotAfter(long t, long end) => t <= end || SameFrame(t, end);

        /// <summary>What was written in the same frame as this moment. The rows belong to this recording.</summary>
        internal IEnumerable<Rec> OfItsFrame(List<Rec> rows, long t)
        {
            long before = t - FrameMs, after = t + FrameMs;
            foreach (var slow in SlowFrames(t, t + OneCallMs)) (before, after) = (Math.Min(before, slow.T - (long)slow.Num(1) - OneCallMs), Math.Max(after, slow.T));
            return Comparer.Between(rows, before, after).Where(r => SameFrame(t, r.T));
        }

        /// <summary>The same with the frame before it and the one after.</summary>
        internal IEnumerable<Rec> WithinAFrameOf(List<Rec> rows, long t)
        {
            long before = t - FrameMs, after = t + FrameMs;
            foreach (var slow in SlowFrames(before, after)) (before, after) = (Math.Min(before, slow.T - (long)slow.Num(1) - FrameMs), Math.Max(after, slow.T + FrameMs));
            return Comparer.Between(rows, before, after).Where(r => AtMostAFrame(Math.Min(t, r.T), Math.Max(t, r.T)));
        }

        /// <summary>Whether something lasted no longer than from one frame to the next, also where that one was slow.</summary>
        internal bool AtMostAFrame(long from, long to) => to - from <= FrameMs || to - from <= FrameMs + LongestOfAll &&
            to - from - SlowFrames(from, to).Select(r => Math.Min(to, r.T) - Math.Max(from, r.T - r.Num(1))).DefaultIfEmpty(0).Max() <= FrameMs;

        /// <summary>
        /// Whether what began at one moment and ended at the other was in a picture: the two lie in different frames. Within one frame the game needs far less
        /// than half of its usual length from one change to the next (1 or 2 ms), and from one frame to the next one never so little.
        /// </summary>
        internal bool DrewBetween(long from, long to)
        {
            if (to - from <= OneCallMs || InOneFrame(from, to)) return false;
            double usual = UsualPicture(from, to);
            return usual == 0 || 2 * (to - from) >= usual;
        }

        /// <summary>How long (ms) one picture can have stood around then: half as long again as was usual. What lasted longer was two of them, or a slow one. 0 if nothing was measured.</summary>
        internal double OnePictureAtMost(long from, long to) => 1.5 * UsualPicture(from, to);

        internal double UsualPicture(long from, long to)
        {
            const int AroundMs = 500;
            var usual = Comparer.Between(Feel("frameMs"), from - AroundMs, to + AroundMs).Select(r => r.Num(1)).OrderBy(ms => ms).ToList();
            return usual.Count == 0 ? 0 : usual[usual.Count / 2];
        }

        /// <summary>Until when the game wrote on from then without a break: the end of a long frame lies after its silence if much began in it. From one frame to the next one there is never
        /// a gap of less than half a frame (DrewBetween).</summary>
        internal long WroteOnUntil(long from)
        {
            const int HalfAFrameMs = 8;
            if (_times == null) Array.Sort(_times = Records.Select(r => r.T).ToArray());
            int i = Array.BinarySearch(_times, from);
            if (i < 0) return from;
            while (i + 1 < _times.Length && _times[i + 1] - _times[i] < HalfAFrameMs) i++;
            return _times[i];
        }

        /// <summary>What was written first from then on, but before the other moment. Nothing if there is none.</summary>
        internal long? FirstWritten(long from, long before)
        {
            if (_times == null) Array.Sort(_times = Records.Select(r => r.T).ToArray());
            int i = Array.BinarySearch(_times, from);
            if (i < 0) i = ~i;
            return i < _times.Length && _times[i] < before ? _times[i] : null;
        }

        /// <summary>Since when the game wrote on without a break until then: what was written first in that frame (DrewBetween). The moment itself if nobody measured how long a frame was.</summary>
        internal long WroteOnSince(long until)
        {
            double usual = UsualPicture(until, until);
            if (_times == null) Array.Sort(_times = Records.Select(r => r.T).ToArray());
            int i = Array.BinarySearch(_times, until);
            if (i < 0) return until;
            while (i > 0 && 2 * (_times[i] - _times[i - 1]) < usual) i--;
            return _times[i];
        }

        private long[]? _times;

        /// <summary>Whether anything at all was written down between two moments, neither of them included.</summary>
        internal bool WroteBetween(long from, long to)
        {
            if (_times == null) Array.Sort(_times = Records.Select(r => r.T).ToArray());
            int i = Array.BinarySearch(_times, from + 1);
            if (i < 0) i = ~i;
            return i < _times.Length && _times[i] < to;
        }

        /// <summary>
        /// How much (ms) of the time between two moments lay in one long frame, whenever that was written down. It is written in the frame after it, and if that one was long too, a good
        /// while after its end: the next one's beginning says when it was over at the latest. (relics-duel-10 2026-12-30_00-00-35, 142.9 s: 219 ms, written 50 ms after its end; a picture that
        /// came 141 ms into it was judged as if 91 of them were in it.)
        /// </summary>
        internal double HeldUp(long from, long to)
        {
            var all = Feel("hitchMs");
            Ends(all);
            double most = 0;
            for (int i = Comparer.FirstAtOrAfter(all, from); i < all.Count && all[i].T <= to + 2 * _longestHitch; i++)
                most = Math.Max(most, Math.Min(to, _ended[i]) - Math.Max(from, _ended[i] - all[i].Num(1)));
            return most;
        }

        private double[] Ends(List<Rec> all)
        {
            if (_ended != null) return _ended;
            _ended = new double[all.Count];
            for (int i = all.Count - 1; i >= 0; i--) _ended[i] = i + 1 < all.Count ? Math.Min(all[i].T, _ended[i + 1] - all[i + 1].Num(1)) : all[i].T;
            return _ended;
        }

        /// <summary>
        /// How long (ms) the one long frame was in which this moment lay; 0 = in none. What the game does as such a frame begins is written up to two ordinary frames before the beginning that
        /// its row gives (at-rest-1 2026-12-30_21-53-36: a dash at 39.292 s, the frame of 602 ms from 39.322 s by its row, and nothing else was written from 39.294 to 39.888 s).
        /// </summary>
        internal double LongFrameAround(long t) => LongestFrameAround(t).Ms;

        /// <summary>The same, and when it was over.</summary>
        internal (double Ms, double Ended) LongestFrameAround(long t)
        {
            const int TwoFramesMs = 34;
            var all = Feel("hitchMs");
            var ends = Ends(all);
            (double Ms, double Ended) most = (0, 0);
            for (int i = Comparer.FirstAtOrAfter(all, t); i < all.Count && all[i].T <= t + 2 * _longestHitch; i++)
                if (t <= ends[i] && t >= ends[i] - all[i].Num(1) - TwoFramesMs && all[i].Num(1) > most.Ms) most = (all[i].Num(1), ends[i]);
            return most;
        }

        /// <summary>The same for all the long frames between the two moments together. (Its rows end where their frames did: AsTheyEnded.)</summary>
        internal double HeldUpInAll(long from, long to)
        {
            HeldUp(from, from); // reckons when each was over; none lies in another
            var all = Feel("hitchMs");
            double sum = 0;
            for (int i = Comparer.FirstAtOrAfter(all, from); i < all.Count && all[i].T <= to + 2 * _longestHitch; i++)
                sum += Math.Max(0, Math.Min(to, _ended![i]) - Math.Max(from, _ended[i] - all[i].Num(1)));
            return sum;
        }

        private double[]? _ended; // of each long frame, the latest moment at which it can have been over

        /// <summary>The longest frame (ms) that any part of the time between two moments was in. Long ones by their own rows. The samples (frameMs, the longest since the one before)
        /// tell only of the others: a sample beside the moment can speak of a long frame long before it.</summary>
        internal double LongestFrame(long from, long to)
        {
            if (_frames == null)
            {
                var known = new HashSet<string>(LongOnes.SelectMany(Feel).Select(r => r.F[1]));
                _frames = Of("feel").FindAll(r => r.F[0] == "frameMs" && !known.Contains(r.F[1]));
                _latest = new long[_frames.Count];
                // A guest's corrected clock can go back a little.
                for (int i = 0; i < _latest.Length; i++) _latest[i] = i == 0 ? _frames[i].T : Math.Max(_latest[i - 1], _frames[i].T);
            }
            int lo = 0, hi = _latest.Length;    // the first from then on
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_latest[mid] < from) lo = mid + 1; else hi = mid;
            }
            double longest = SlowFrames(from, to).Select(r => r.Num(1)).DefaultIfEmpty(0).Max();
            for (int i = lo; i < _frames.Count; i++)
            {
                if (_frames[i].T < from) continue;
                longest = Math.Max(longest, _frames[i].Num(1));
                if (_frames[i].T >= to) break;
            }
            return longest;
        }

        /// <summary>The frame rate that the test held this game at. Null: free, a player's, or from before 2026-12-28.</summary>
        internal double? HeldFps => Of("feel").Find(r => r.F[0] == "heldFps") is { } held && held.Num(1) > 0 ? held.Num(1) : null;

        internal const int LongStallMs = 250;
        private List<(long From, long To)>? _stalls;

        private readonly Dictionary<long, Rec> _stallsRow = new(); // by the end of the stall

        /// <summary>Single frames so long that nothing on the screen moved, as from and to. hitchMs is recorded in the frame after it, and if
        /// that one was long too, a good while after it had begun: the next row says how long at least.</summary>
        internal List<(long From, long To)> Stalls => _stalls ??= FindStalls();

        private List<(long From, long To)> FindStalls()
        {
            var all = new List<(long From, long To)>();
            double nextFrom = double.MaxValue;
            foreach (var r in Enumerable.Reverse(Feel("hitchMs")))
            {
                double end = Math.Min(r.T, nextFrom), from = end - r.Num(1);
                nextFrom = from;
                if (r.Num(1) < LongStallMs) continue;
                all.Add(((long)end - (long)r.Num(1), (long)end));
                _stallsRow[(long)end] = r;
            }
            all.Reverse();
            return all;
        }

        /// <summary>How long the player has seen pictures since a stall, up to then: another long frame shows none, so it does not use up what is allowed after the stall.
        /// No more than that once again, or a game that only stutters would be excused for good.</summary>
        internal long ShownSince((long From, long To) stall, long t, int withinMs)
        {
            const int LongMs = 100; // two pictures of the ten a second that are written down
            double none = Feel("hitchMs").Where(r => r.Num(1) >= LongMs && r.T - r.Num(1) >= stall.To - 1 && r.T <= t).Sum(r => r.Num(1));
            return t - stall.To - (long)Math.Min(none, withinMs);
        }

        // What the game wrote down about the long frame that ended then. Nothing in older recordings and in players' builds.
        private IEnumerable<Rec> CausesOf(long end)
        {
            var frame = Stalls.Count > 0 && _stallsRow.TryGetValue(end, out var row) ? row : null;
            for (int i = frame == null ? Records.Count : frame.Index + 1; i < Records.Count; i++)
            {
                if (Records[i].Kind != "feel" || Records[i].F[0] == "hitchMs" || !Records[i].F[0].StartsWith("hitch")) yield break;
                yield return Records[i];
            }
        }

        /// <summary>For one row of hitchMs, a standstill or a shorter one: how long the game's main thread ran (ms) and how busy the whole computer was (percent). Null = not recorded.</summary>
        internal (double Ran, double Busy)? ProcessorIn(Rec frame)
        {
            Rec? cpu = null, busy = null;
            for (int i = frame.Index + 1; i < Records.Count && Records[i].Kind == "feel" && Records[i].F[0] != "hitchMs" && Records[i].F[0].StartsWith("hitch"); i++)
                if (Records[i].F[0] == "hitchCpuMs") cpu = Records[i];
                else if (Records[i].F[0] == "hitchBusyPct") busy = Records[i];
            return cpu != null && busy != null ? (cpu.Num(1), busy.Num(1)) : null;
        }

        // Stages of the mod that only tests and recordings have.
        internal static readonly string[] TestStages =
        {
            "drawn enemy", "drawn turn", "drawn fall",
            "autotest", "scripted input", "layout watch", "invariants", "fault points", "flight watch", "frame causes", "sync recorder", "save problem key", "line hops",
            "wizards of this scene", "own dash", "own turn", "drawn blow", "gone look", "wall watch", "stood clocks", "attack-meets stands still", "slow screen", "kept enemies",
        };

        /// <summary>How long (ms) the main thread ran in the long frame that ended then, and how long the mod's own stages took by the clock,
        /// whether they ran or waited: for a lock, a file or a full computer, the player sees the same pause, and the recording cannot tell which it was. Tests: how long the slowest stage took,
        /// if only tests have it. Collected: how much of the mod's part a garbage collection can have been. Ready: how much of it the thread was seen ready in, without a processor. Null = not recorded, or not which part was the test's.</summary>
        internal (double Ran, double Mod, double Tests, double Collected, double Ready)? WorkIn((long From, long To) frame)
        {
            // A collection of the game's whole memory falls into whatever runs then: 134 to 297 ms with 221 to 325 MB (playthrough-loop 2026-12-28_09-57-30).
            const double MsPerMb = 1;
            Rec? mod = null, cpu = null, memory = null, collected = null, ready = null, busy = null, worked = null, held = null;
            foreach (var r in CausesOf(frame.To))
            {
                if (r.F[0] == "hitchModMs") mod = r;
                else if (r.F[0] == "hitchCpuMs") cpu = r;
                else if (r.F[0] == "hitchGc") memory = r;
                else if (r.F[0] == "hitchGcMs") collected = r;
                else if (r.F[0] == "hitchReadyMs") ready = r;
                else if (r.F[0] == "hitchBusyPct") busy = r;
                else if (r.F[0] == "hitchModCpuMs") worked = r;
                else if (r.F[0] == "hitchOthersMs") held = r;
            }
            if (mod == null || cpu == null) return null;
            // Of two long frames in a row the game can write the longer one's causes beside both. They are judged there.
            if (cpu.Num(1) > 1.5 * (frame.To - frame.From)) return null;
            double own = mod.Num(1), tests = 0;
            // The slowest stage, and in newer recordings its time.
            if (mod.F.Length > 2 && (TestStages.Contains(mod.F[2]) || mod.F[2].StartsWith("feel:")))
            {
                if (mod.F.Length <= 3 && own >= Comparer.MostModMs) return null; // an older recording: what the mod's other stages took is not known
                tests = mod.F.Length > 3 ? mod.Num(3) : own;
                own -= tests;
                if (collected?.F[2] == mod.F[2]) collected = null; // it went with the stage
            }
            // A collection stops all threads of the game, also the one that only sleeps and looks at the clock. On a full computer it takes longer than its memory says, and nobody inside
            // the game can see that (at-rest-2-versus 2026-12-31_00-06-57, 58.5 s: 320 ms with 142 MB, 125 ms of them worked, and that thread woke 252 ms late). A lock or a file
            // that the mod waits for does not hold that thread. What of its time can have lain outside the stage does not count.
            double stopped = held != null && collected != null ? held.Num(1) - Math.Max(0, frame.To - frame.From - collected.Num(1)) : 0;
            double most = collected != null && memory is { F.Length: > 2 } && memory.Num(1) > 0 ? Math.Min(collected.Num(1), Math.Max(memory.Num(2) * MsPerMb, stopped)) : 0;
            // By the clock: hitchCpuMs and hitchModCpuMs excuse nothing. A stage that waits for a lock or a file does not run either, and the player sees that pause.
            // Only what Windows itself said does: the thread was ready, and other programs had all the processors. No more than the stages did not run at all.
            const double StepMs = 16, FullPct = 90;
            double withoutOne = 0;
            if (ready is { F.Length: > 2 } && !TestStages.Contains(ready.F[2]) && worked != null && busy?.Num(1) >= FullPct)
                withoutOne = Math.Max(0, Math.Min(ready.Num(1), mod.Num(1) - worked.Num(1) - StepMs));
            return (cpu.Num(1), own, tests, most, withoutOne);
        }

        /// <summary>The frames, long or not, in which the mod's stages worked for so long (ms of the main thread, in steps of 16): without those that only tests have and
        /// without a garbage collection. Nothing in recordings before 2026-12-29 23:00, which do not say it.</summary>
        internal IEnumerable<(long From, long To, double Worked, string Most)> WorkOfTheMod(double leastMs)
        {
            for (int i = 0; i < Records.Count; i++)
            {
                if (Records[i].Kind != "feel" || Records[i].F[0] != "hitchMs") continue;
                Rec? mod = null, worked = null, collected = null;
                for (int j = i + 1; j < Records.Count && Records[j].Kind == "feel" && Records[j].F[0] != "hitchMs" && Records[j].F[0].StartsWith("hitch"); j++)
                {
                    if (Records[j].F[0] == "hitchModMs") mod = Records[j];
                    else if (Records[j].F[0] == "hitchModCpuMs") worked = Records[j];
                    else if (Records[j].F[0] == "hitchGcMs") collected = Records[j];
                }
                if (worked == null || mod is not { F.Length: > 3 }) continue;
                bool test = TestStages.Contains(mod.F[2]) || mod.F[2].StartsWith("feel:");
                double own = worked.Num(1) - (test ? mod.Num(3) : 0);
                if (collected != null && !(test && collected.F[2] == mod.F[2])) own -= collected.Num(1);
                if (own >= leastMs) yield return ((long)(Records[i].T - Records[i].Num(1)), Records[i].T, own, mod.F[2]);
            }
        }

        // How long the mod's stages stood in the way of a long frame without running (ms). Stages of 857 ms with a main thread that ran 47 look like a dear
        // message and were none: the computer was full (playthrough-loop 2026-12-28_12-45-02, 541.2 s). Null: they ran, or that time is not known.
        private static string? WaitOfTheStages(List<Rec> causes)
        {
            const double StepMs = 16, FullPct = 90; // the main thread's time comes in steps, and one can be missing at each end
            Rec? Of(string what) => causes.Find(r => r.F[0] == what);
            if (Of("hitchModMs") is not { } mod || Of("hitchCpuMs") is not { } cpu) return null;
            double waited = mod.Num(1) - cpu.Num(1);
            if (waited <= 2 * StepMs) return null;
            return $"so the mod's stages did not run for at least {waited - 2 * StepMs:0} ms of theirs, but waited" + (Of("hitchBusyPct")?.Num(1) >= FullPct ? " for the full computer" : "");
        }

        /// <summary>The same in words.</summary>
        internal string CauseOf(long end)
        {
            var words = new List<string>();
            foreach (var r in CausesOf(end))
            {
                string[] f = r.F;
                string more = f.Length > 2 ? f[2] : "?";
                double value = r.Num(1);
                string Longest() => f.Length > 3 ? $"{r.Num(3):0} ms, {more}" : more;
                switch (f[0])
                {
                    case "hitchGc": words.Add($"garbage collections {value:0} (memory {more} MB)"); break;
                    case "hitchGcMs": words.Add($"one of them during the mod's stage {more}, {value:0} ms with it"); break;
                    case "hitchModMs": words.Add($"the mod's stages {value:0} ms (most: {more})"); break;
                    case "hitchModCpuMs": words.Add($"the main thread ran {value:0} ms in them"); break;
                    case "hitchReadyMs": words.Add($"for {value:0} ms it was ready in the stage {more}, and other programs had the processors"); break;
                    case "hitchWaitMs": words.Add($"for {value:0} ms it waited in the stage {more}{(f.Length > 3 ? WaitedFor((int)r.Num(3)) : "")}"); break;
                    case "hitchSendMs": words.Add($"{value:0} ms in sending (longest {Longest()})"); break; // told, and excuses nothing
                    case "hitchLogMs": words.Add($"{value:0} ms in writing the log (longest {Longest()})"); break;
                    case "hitchSaveMs": words.Add($"{value:0} ms in writing the game's save (longest {Longest()})"); break;
                    case "hitchBesideMs": words.Add($"meanwhile other programs ran (ms): {more}"); break;
                    case "hitchThreadsMs": words.Add($"the game's other threads {value:0} ms, {more}"); break;
                    case "hitchCpuMs": words.Add($"main thread ran {value:0} ms"); break;
                    case "hitchBusyPct": words.Add($"computer {value:0} % busy, memory {more} % full"); break;
                    case "hitchBetweenMs": words.Add($"{value:0} ms of it between the mod's work and the next frame"); break;
                    case "hitchOthersMs": words.Add($"another thread of the game was held up for {value:0} ms at most"); break;
                    case "hitchFaults": words.Add($"{value:0} pages of memory fetched"); break;
                }
            }
            if (WaitOfTheStages(CausesOf(end).ToList()) is { } wait) words.Add(wait);
            return string.Join(", ", words);
        }

        // Windows' KWAIT_REASON.
        private static string WaitedFor(int reason) => reason switch
        {
            0 or 7 => " for the system, as for a file",
            2 or 9 => " for a page of memory",
            4 or 11 => ", asleep",
            5 or 12 => ", halted by another thread, as for a garbage collection",
            6 or 13 or 37 => " for a lock or another thread",
            _ => $" (reason {reason})",
        };

        /// <summary>How much (ms) of the time between two moments this game stood still in such frames.</summary>
        internal long StoodStill(long from, long to) => Stalls.Sum(s => Math.Max(0, Math.Min(to, s.To) - Math.Max(from, s.From)));

        /// <summary>When this game went on after the frames in which it stood still from then on, one right after the other. The moment itself if there were none.</summary>
        internal long WentOn(long from)
        {
            const int NextFrameMs = 20;
            long until = from;
            foreach (var s in Stalls)
                if (s.From <= until + NextFrameMs && s.To > until) until = s.To;
            return until;
        }

        internal static Recording Load(string path)
        {
            string text;
            using (var reader = new StreamReader(path)) text = reader.ReadToEnd();
            return Parse(text, Path.GetFileName(path));
        }

        // Something thrown turned in flight to where the host's comes down: that is where it struck, not where it was thrown to.
        private void Bend(Rec bend)
        {
            const double Same = 0.02; // rounded twice
            const int LongestFlightMs = 2000, SameFrameMs = 50;
            for (int i = bend.Index - 1; i >= 0 && bend.T - Records[i].T <= LongestFlightMs; i--)
            {
                var r = Records[i];
                if (r.Kind != "atk" || r.F[0] != bend.Key || r.F[1] != bend.F[0]
                    || Math.Abs(r.Num(2) - bend.Num(1)) > Same || Math.Abs(r.Num(3) - bend.Num(2)) > Same) continue;
                var fields = (string[])r.F.Clone();
                (fields[2], fields[3]) = (bend.F[3], bend.F[4]);
                Records[i] = new Rec { T = r.T, Index = i, Kind = r.Kind, Key = r.Key, F = fields };
                BendCircle(bend, i, SameFrameMs);
                return;
            }
        }

        // The circle on the ground went along with its ball. Only where the test had said in that frame that it gives a wrong place, and held the word back until the ball was about to land
        // (throws-land 2026-12-30_11-08-05, 82.6 and 89.8 s: 0.48 s). In play a circle that is wrong when it appears is a finding: a player runs from it.
        private void BendCircle(Rec bend, int thrown, int sameFrameMs)
        {
            const double Same = 0.02;
            long at = Records[thrown].T;
            int first = thrown, end = thrown + 1;
            while (first > 0 && at - Records[first - 1].T <= sameFrameMs) first--;
            while (end < Records.Count && Records[end].T - at <= sameFrameMs) end++;
            if (!Records.GetRange(first, end - first).Exists(r => r.Kind == "apart" && r.Key == "lied")) return;
            for (int i = first; i < end; i++)
            {
                var r = Records[i];
                if (r.Kind != "warn" || r.F[0] != bend.Key || r.F[1] != "CastingCircle" || Math.Abs(r.Num(2) - bend.Num(1)) > Same || Math.Abs(r.Num(3) - bend.Num(2)) > Same) continue;
                var fields = (string[])r.F.Clone();
                (fields[2], fields[3]) = (bend.F[3], bend.F[4]);
                Records[i] = new Rec { T = r.T, Index = i, Kind = r.Kind, Key = r.Key, F = fields };
            }
        }

        internal static Recording Parse(string text, string name)
        {
            var rec = new Recording { Name = name };
            int next = text.IndexOf('\n');
            if (!text.AsSpan(0, next < 0 ? text.Length : next).TrimEnd('\r').SequenceEqual(FirstLine))
                throw new BadInputException($"{name}: not a sync recording (the first line must be \"{FirstLine}\")");

            // What follows the last line break is empty, or a line cut short when the game was closed.
            // The words are taken from the text one by one: a list of all lines and one of each line's words were most of the work of a comparison.
            var words = new Vocabulary(text);
            rec.Records.Capacity = text.Length / 32; // a few more than there will be
            for (int number = 2, from = next + 1; next >= 0 && (next = text.IndexOf('\n', from)) >= 0; number++, from = next + 1)
            {
                int end = next;
                while (end > from && text[end - 1] == '\r') end--;
                int tab = text.IndexOf('\t', from, end - from), second = tab < 0 ? -1 : text.IndexOf('\t', tab + 1, end - tab - 1);
                if (second < 0 || !long.TryParse(text.AsSpan(from, tab - from), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long t))
                    throw new BadInputException($"{name}, line {number}: not a record: {text[from..next]}");
                string kind = words.At(tab + 1, second);
                if (!Shapes.TryGetValue(kind, out var shape))
                    throw new BadInputException($"{name}, line {number}: unknown kind \"{kind}\"");
                int third = text.IndexOf('\t', second + 1, end - second - 1);
                string key = words.At(second + 1, third < 0 ? end : third);
                var fields = third < 0 ? Array.Empty<string>() : words.Between(third + 1, end);
                if (fields.Length < shape.Count || kind == "turn" && (Wrong(fields[0]) || Wrong(fields[1])) || !AreNumbers(fields, shape.Numbers))
                    throw new BadInputException($"{name}, line {number}: bad \"{kind}\" record: {text[from..next]}");
                rec.Records.Add(new Rec { T = t, Index = rec.Records.Count, Kind = kind, Key = key, F = fields });
                if (kind == "bend") rec.Bend(rec.Records[rec.Records.Count - 1]);
            }

            static bool Wrong(string turned) => turned != "-" && !IsNumber(turned);

            var hdr = rec.Of("hdr").FirstOrDefault() ?? throw new BadInputException($"{name}: no hdr record");
            rec.Role = hdr.F[0];
            rec.Slot = hdr.F[1];
            rec.Protocol = hdr.F[3];
            if (rec.Role != "host") rec.CorrectClock();
            rec.Complete = rec.Records[^1].Kind == "end";
            rec.First = rec.Records.Min(r => r.T);
            // A guest that dials again writes its first line before it knows the host's clock: 8.4 s too early, while its last session still ran, and all that the host showed
            // in between was missing here (moments-random-menus-versus 2026-12-30_13-56-40, 27.4 s; 4 of 1019 sessions). So the recording begins with what follows.
            const int StrayMs = 3000;
            if (rec.Role != "host" && hdr.T == rec.First && rec.Records.Where(r => r.T > hdr.T + 10).Select(r => r.T).DefaultIfEmpty(hdr.T).Min() is var after && after - hdr.T > StrayMs) rec.First = after;
            rec.Last = rec.Records.Max(r => r.T);
            return rec;
        }

        private static bool AreNumbers(string[] fields, int[] which)
        {
            foreach (int n in which)
                if (n < fields.Length && !IsNumber(fields[n])) return false;
            return true;
        }

        // The words of a file. Most are among the last few that were read ("Run", "100", the place of one who stands still), and need no second copy.
        private sealed class Vocabulary
        {
            private const int Places = 4096, Longest = 24;
            private readonly string _text;
            private readonly string?[] _read = new string?[Places];

            internal Vocabulary(string text) => _text = text;

            internal string At(int from, int to)
            {
                if (to == from) return "";
                if (to - from > Longest) return _text[from..to];
                var word = _text.AsSpan(from, to - from);
                uint place = 2166136261;
                foreach (char c in word) place = (place ^ c) * 16777619;
                ref string? known = ref _read[(place ^ place >> 15) % Places];
                return known != null && word.SequenceEqual(known) ? known : known = word.ToString();
            }

            internal string[] Between(int from, int to)
            {
                var words = new string[_text.AsSpan(from, to - from).Count('\t') + 1];
                for (int i = 0; i < words.Length; i++)
                {
                    int end = i == words.Length - 1 ? to : _text.IndexOf('\t', from);
                    words[i] = At(from, end);
                    from = end + 1;
                }
                return words;
            }
        }

        private static bool IsNumber(string s) => Rec.Plain(s, out _) ||
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v);

        // A guest stamps records with its estimate of the host clock, which moves while it measures; a clk
        // record gives the estimate used from there on. Single estimates are off by part of the round trip,
        // so go back to the guest's own clock and use the middle one of the surrounding minute.
        private void CorrectClock()
        {
            const int NearbyMs = 30000;
            var clks = Of("clk").Select(r => (r.Index, Local: r.T - (long)r.Num(0), Offset: (long)r.Num(0))).ToList();
            if (clks.Count == 0)
                throw new BadInputException($"{Name}: no clk record, so its times cannot be matched to the host's");
            var byTime = clks.OrderBy(c => c.Local).ToList();
            var middleAt = new Dictionary<long, long>();
            for (int i = 0, from = 0, to = 0; i < byTime.Count; i++)
            {
                while (byTime[i].Local - byTime[from].Local > NearbyMs) from++;
                while (to < byTime.Count && byTime[to].Local - byTime[i].Local <= NearbyMs) to++;
                if (middleAt.ContainsKey(byTime[i].Local)) continue;
                var near = byTime.GetRange(from, to - from).Select(o => o.Offset).OrderBy(o => o).ToList();
                middleAt[byTime[i].Local] = near[near.Count / 2];
            }
            var middle = clks.Select(c => middleAt[c.Local]).ToList();
            int n = 0;      // the header stands before the first clk record and used the same estimate
            foreach (var r in Records)
            {
                if (n + 1 < clks.Count && r.Index >= clks[n + 1].Index) n++;
                r.T += middle[n] - clks[n].Offset;
            }
        }
    }
}
