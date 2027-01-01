#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>What the caster of a moment has to end in. The names are the game's states.</summary>
    internal enum MomentEnd { Free, Dead, Frozen }

    // What one screen says of itself after a moment (MomentWatch takes it). Uses no Unity type: unit tests.
    internal sealed class MomentPrint
    {
        internal sealed class OfWizard
        {
            internal string State = ""; // "Free", else the game's name; "" = nobody has this slot here
            internal float X, Y;
            internal int Stuns;         // since the last print; not one that a signature ended
            internal int CutShort;      // those that one ended
            internal readonly Dictionary<string, int> Casts = new Dictionary<string, int>(); // begun since the last print, by arcana
            // Cooldowns, meter, health and shield always, everything else only if it is not as it was before the moment.
            internal readonly Dictionary<string, string> Numbers = new Dictionary<string, string>();
        }

        // A number over somebody, since the last print.
        internal struct Blow
        {
            internal string What;      // whom and how much
            internal float From, Ago;  // seconds since the step began, and before it ended
        }

        internal readonly List<OfWizard> Wizards = new List<OfWizard>(); // by slot
        internal readonly Dictionary<string, int> Things = new Dictionary<string, int>();  // owner and name of what was not there before the moment
        internal readonly List<Blow> Blows = new List<Blow>();
        internal readonly Dictionary<string, int> Struck = new Dictionary<string, int>();  // host: "w1 WindSlashBasic", blows on enemies that counted
        internal readonly List<string> AfterTheWord = new List<string>(); // made although the refusal was known here
        internal readonly List<string> Exceptions = new List<string>();

        internal float Stood; // seconds, the longest frame of this screen's game since the cell began

        private const char Between = '~', Within = '`';

        // Never with '|' (SweepSession parts its answers by it) or a line break.
        internal string Write()
        {
            var all = new List<string>();
            void Add(params string[] parts) => all.Add(string.Join(Within.ToString(), parts.Select(Clean).ToArray()));
            for (int i = 0; i < Wizards.Count; i++)
            {
                var w = Wizards[i];
                Add("wizard", w.State, Text(w.X), Text(w.Y), Text(w.Stuns), Text(w.CutShort));
                foreach (var cast in w.Casts) Add("cast", cast.Key, Text(cast.Value)); // of the wizard before it
                foreach (var number in w.Numbers) Add("number", number.Key, number.Value);
            }
            foreach (var thing in Things) Add("thing", thing.Key, Text(thing.Value));
            foreach (var blow in Blows) Add("blow", blow.What, Text(blow.From), Text(blow.Ago));
            foreach (var struck in Struck) Add("struck", struck.Key, Text(struck.Value));
            if (Stood > 0f) Add("stood", Text(Stood));
            foreach (string made in AfterTheWord) Add("after", made);
            foreach (string exception in Exceptions) Add("exception", exception);
            return string.Join(Between.ToString(), all.ToArray());
        }

        internal static MomentPrint Read(string text)
        {
            var print = new MomentPrint();
            foreach (string entry in text.Split(Between))
            {
                string[] p = entry.Split(Within);
                switch (p[0])
                {
                    case "wizard": print.Wizards.Add(new OfWizard { State = p[1], X = Number(p[2]), Y = Number(p[3]), Stuns = (int)Number(p[4]), CutShort = (int)Number(p[5]) }); break;
                    case "cast": print.Wizards[print.Wizards.Count - 1].Casts[p[1]] = (int)Number(p[2]); break;
                    case "number": print.Wizards[print.Wizards.Count - 1].Numbers[p[1]] = p[2]; break;
                    case "thing": print.Things[p[1]] = (int)Number(p[2]); break;
                    case "blow": print.Blows.Add(new Blow { What = p[1], From = Number(p[2]), Ago = Number(p[3]) }); break;
                    case "struck": print.Struck[p[1]] = (int)Number(p[2]); break;
                    case "stood": print.Stood = Number(p[1]); break;
                    case "after": print.AfterTheWord.Add(p[1]); break;
                    case "exception": print.Exceptions.Add(p[1]); break;
                    default: throw new FormatException("not a line of a print: " + entry);
                }
            }
            return print;
        }

        private static string Clean(string text)
        {
            foreach (char one in new[] { '|', '\r', '\n', Between, Within }) text = text.Replace(one, ' ');
            return text;
        }

        internal static string Text(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }

    // Whether all screens came out of a moment alike and with nothing left over, whatever the moment was (handoff: PLAN-MOMENTS, section 3).
    // It sees what stays. What is wrong for a moment only and leaves nothing (a missing puff, a sound) is the comparison's.
    internal static class MomentRule
    {
        internal const string Cooldown = "wait ", Meter = "meter";
        internal const string Layer = "layer", Kinematic = "kinematic", Simulated = "simulated", Seen = "seen";
        internal const string Thing = "R2 thing "; // begins what is said of a thing that only some screens have

        /// <summary>
        /// The box with which the game strikes once. It is there for the frames of that blow, so how many there are while something still strikes says nothing
        /// (moments-4 2026-12-28_19-35-15, steps-signature.strike.freeze.guest: a storm of swords, 2 and 1). Once it is over there may be none on one screen only.
        /// </summary>
        /// <summary>
        /// A game stood still by itself during the cell, for longer than any that the cell asks for. What strikes by itself goes on that much later there: the next
        /// blow of the host's minion came 0.8 s after a guest's, and one look met one of them (moments-3 2026-12-29_12-07-51, helper.after.relic.guest).
        /// </summary>
        internal static bool StoodStill(System.Collections.Generic.IEnumerable<MomentPrint?> prints)
        {
            foreach (var print in prints) if (print != null && print.Stood >= StoodSec) return true;
            return false;
        }
        internal const float StoodSec = 0.5f; // twice MomentTable.StallMs

        internal static bool IsOneBlow(string problem) => problem.StartsWith(Thing, System.StringComparison.Ordinal) && problem.Contains("/AttackGeneric:");
        /// <summary>
        /// Both screens had some, only not as many: what comes and goes many times over (the balls of a Thunder Fan, twenty swords). Which screen has one more as it is over is a
        /// matter of milliseconds (moments-3 2026-12-28_23-26-28: 1 and 0 streams, 1 and 2 swords). What one screen alone has gets no such time.
        /// </summary>
        internal static bool HadOnBoth(string problem)
        {
            if (!problem.StartsWith(Thing, System.StringComparison.Ordinal)) return false;
            string counts = problem.Substring(problem.LastIndexOf(':') + 1).Trim();
            int host = counts.LastIndexOf(", ", System.StringComparison.Ordinal);
            return host > 0 && !counts.StartsWith("0 ", System.StringComparison.Ordinal) && !counts.Substring(host + 2).StartsWith("0 ", System.StringComparison.Ordinal);
        }

        /// <summary>
        /// Only one of the two screens had it, and at the look before only the other one: it comes and goes, as the bolt of a Lightning Ward each second, and is seen a little sooner on its
        /// player's screen (moments-3 2026-12-29_04-24-58, helper.after.death.guest). To be looked at once more: what stays is there then too.
        /// </summary>
        internal static bool ChangedSides(string before, string later)
        {
            string[] a = before.Split(':'), b = later.Split(':');
            if (!before.StartsWith(Thing, System.StringComparison.Ordinal) || a.Length != 2 || b.Length != 2 || a[0] != b[0]) return false;
            string[] one = a[1].Trim().Split(' '), two = b[1].Trim().Split(' '); // "1 on guest 2, 0 on the host"
            if (one.Length != two.Length || one.Length < 5 || one[3] != two[3]) return false;
            return one[0] == "0" && two[4] == "0" && two[0] != "0" && one[4] != "0" || two[0] == "0" && one[4] == "0" && one[0] != "0" && two[4] != "0";
        }

        /// <summary>
        /// What a guest's own wizard made before the word of its death came, 36 ms: the burst of a Vine Jump, which lies there for longer than two looks (moments-1 2026-12-30_20-57-11,
        /// leap.strike.death.guest). The whirl of a Tornado Kick fades for a second of the game's time, which the slow motion of a death makes 1.8 s (2026-12-31_02-48-05, leap.strike-1.death.guest:
        /// there the guest in slot 2 cast it, and only the other one was known here). It has to be gone in the end like everything else.
        /// </summary>
        internal static bool IsOnlyItsPlayers(string problem, int caster) =>
            caster != 0 && problem.StartsWith(Thing, System.StringComparison.Ordinal) && problem.EndsWith($" on {Screen(caster)}, 0 on the host", System.StringComparison.Ordinal);

        /// <summary>
        /// The same on any guest's screen: asked of the moments before a strike only. The host stops its wizard there before it strikes, and says so a picture after the word of the cast. A copy
        /// that struck in between keeps what the strike left: a Flame Wolf meets its target 7 to 16 ms after its cast, and in 7 of 10 tries both guests had its burst, the host never
        /// (2026-12-31_21-04-30, shot.strike-1.death.guest). Seen first in moments-4 2026-12-31_20-36-36. It has to be gone in the end like everything else.
        /// </summary>
        internal static bool IsOnlyTheGuests(string problem) =>
            problem.StartsWith(Thing, System.StringComparison.Ordinal) && problem.EndsWith(", 0 on the host", System.StringComparison.Ordinal);

        private static readonly string[] Body = { Layer, Kinematic, Simulated, Seen }; // of a free wizard always the same, also on the host

        private const float PlaceUnits = 0.5f;
        private const float CooldownSec = 0.35f; // the screens start a cooldown, and say this, a line's delay apart
        private const float MeterPart = 5f;      // of 100; a signature that is ready runs out by itself
        private const float StunSec = 0.5f;
        private const float EdgeSec = 0.25f;     // a number so near to the beginning or end of a step can be in the next one on another screen

        /// <param name="after">By slot, the host first. null: that screen gave no answer.</param>
        /// <param name="plain">"" after the moment itself; else the basic arcana that the caster cast once since.</param>
        /// <returns>What is wrong, each beginning with its rule, R1 to R4. Empty: all is well.</returns>
        internal static List<string> Judge(MomentPrint?[] after, int caster, MomentEnd end, string plain)
        {
            var wrong = new List<string>();
            for (int i = 0; i < after.Length; i++)
                if (after[i] == null) wrong.Add($"R1 no answer from {Screen(i)}");
            if (!(after[0] is MomentPrint host)) return wrong;
            for (int i = 0; i < after.Length; i++)
            {
                if (!(after[i] is MomentPrint print)) continue;
                string on = " on " + Screen(i);
                if (print.Wizards.Count != host.Wizards.Count) wrong.Add($"R1 {print.Wizards.Count} wizards{on}, {host.Wizards.Count} on the host");
                for (int w = 0; w < Math.Min(print.Wizards.Count, host.Wizards.Count); w++) Wizard(w, print.Wizards[w], host.Wizards[w], w == caster ? end : MomentEnd.Free, i == 0, plain != "", w != caster && plain == "" && IsHurtByABlowJustNow(print, w), on, wrong);
                foreach (string made in print.AfterTheWord) wrong.Add($"R2 made after the word{on}: {made}");
                foreach (string exception in print.Exceptions) wrong.Add($"R2 exception{on}: {exception}");
                if (i > 0)
                {
                    foreach (string thing in host.Things.Keys.Union(print.Things.Keys))
                        if (Count(print.Things, thing) != Count(host.Things, thing))
                            wrong.Add($"{Thing}{thing}: {Count(print.Things, thing)}{on}, {Count(host.Things, thing)} on the host");
                    Blows(print.Blows, host.Blows, on, wrong);
                }
                if (plain == "" || caster >= print.Wizards.Count) continue;
                int begun = Count(print.Wizards[caster].Casts, plain);
                if (begun != 1) wrong.Add($"R4 {plain} began {begun} times{on}");
            }
            // Only the host knows which arcana a number is of. That the guests showed the same is R3.
            if (plain != "" && Count(host.Struck, $"w{caster} {plain}") is int struck && struck != 1) wrong.Add($"R4 {plain} struck {struck} times on the host");
            return wrong;
        }

        // Another wizard that something of this cast struck just before the look, as the original does it: a minion struck every 1.15 s, and the look came 17 ms after one of its blows
        // (moments-versus 2026-12-29_12-53-17, steps.strike.blow.then-other.guest). Not stuck: a stun by a blow lasts 0.3 s. One that nothing struck, or long ago, is.
        private static bool IsHurtByABlowJustNow(MomentPrint print, int slot) =>
            print.Wizards[slot].State == "Hurt" && print.Blows.Exists(b => b.Ago <= StunSec && b.What.EndsWith(" on w" + slot, StringComparison.Ordinal));

        private static void Wizard(int slot, MomentPrint.OfWizard here, MomentPrint.OfWizard host, MomentEnd end, bool isHost, bool plain, bool justStruck, string on, List<string> wrong)
        {
            if (here.State == "" && host.State == "") return;
            string who = "w" + slot;
            if (here.State != end.ToString() && !justStruck) wrong.Add($"R1 {who} is {here.State}{on}, not {end}");
            double apart = Math.Sqrt((here.X - host.X) * (here.X - host.X) + (here.Y - host.Y) * (here.Y - host.Y));
            if (apart > PlaceUnits) wrong.Add($"R1 {who} stands {MomentPrint.Text((float)apart)} units off{on}");
            // Nobody strikes during the plain cast. Before that a blow is the host's word.
            if (plain && here.Stuns > 0) wrong.Add($"R4 {who} was stunned{on} though nobody struck");
            // Whether a signature ended a stun goes by a time between the two. The same stun was some 99 ms from it on the host and on a guest, at a limit of 100, and one of them let it off (moments-random-versus 2026-12-31_15-08-59,
            // stretch 8), so what counts is whether this screen had more of them in all.
            else if (here.Stuns > 0 && host.Stuns == 0 && here.Stuns + here.CutShort > host.CutShort) wrong.Add($"R1 {who} was stunned{on}, never on the host");
            if (isHost)
            {
                if (end == MomentEnd.Free)
                    foreach (string part in Body)
                        if (here.Numbers.TryGetValue(part, out string left)) wrong.Add($"R2 {who} {part} stayed {left}{on}");
                return;
            }
            foreach (string key in host.Numbers.Keys.Union(here.Numbers.Keys))
            {
                string mine = Value(here.Numbers, key), hosts = Value(host.Numbers, key);
                if (!Same(key, mine, hosts)) wrong.Add($"R2 {who} {key}: {mine}{on}, {hosts} on the host");
            }
        }

        private static bool Same(string key, string a, string b)
        {
            if (a == b) return true;
            float may = key.StartsWith(Cooldown, StringComparison.Ordinal) ? CooldownSec : key == Meter ? MeterPart : 0.01f;
            return float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out float y) && Math.Abs(x - y) <= may;
        }

        private static void Blows(List<MomentPrint.Blow> here, List<MomentPrint.Blow> host, string on, List<string> wrong)
        {
            // From the middle outwards, so that what is left without a partner lies at an edge if it can.
            var left = host.OrderBy(AtEdge).ToList();
            foreach (var blow in here.OrderBy(AtEdge))
            {
                int same = left.FindIndex(b => b.What == blow.What);
                if (same >= 0) left.RemoveAt(same);
                else if (!AtEdge(blow)) wrong.Add($"R3 {blow.What}{on} only");
            }
            foreach (var blow in left)
                if (!AtEdge(blow)) wrong.Add($"R3 {blow.What} not{on}");
        }

        private static bool AtEdge(MomentPrint.Blow blow) => Math.Min(blow.From, blow.Ago) < EdgeSec;

        private static string Value(Dictionary<string, string> all, string key) => all.TryGetValue(key, out string value) ? value : "as before";

        private static int Count(Dictionary<string, int> all, string key) => all.TryGetValue(key, out int count) ? count : 0;

        private static string Screen(int slot) => slot == 0 ? "the host" : "guest " + slot;
    }
}
#endif
