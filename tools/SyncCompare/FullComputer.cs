using System;
using System.Linq;

namespace SyncCompare
{
    // Few frames because other programs had the processors say nothing about the mod: such a run is played again. It is not green either: it was too slow to say what a player sees.
    // Told only where the recording proves it, so a stretch without long frames stays a fault.
    internal sealed partial class Comparer
    {
        // From the 113 stretches of 10 s at 40 frames per second or fewer in 2473 recordings of 2026-12-29 and 30: beside each long frame the recorder says how busy the computer was and for how long the
        // game's own thread ran. A full computer: 98 % or more in the middle one, and the thread ran at most 46 % of these frames. A game with too much to do runs nearly all of them, whoever gave it the
        // work: a stage of the mod, a patch of ours inside the game, or the game. Two games of the test caught waited beside a computer that was 58 to 68 % busy: no excuse, and nobody knows for what.
        private const double FullPct = 95, MostItRan = 0.5;
        private const int LeastLongFrames = 4, LeastLongMs = 200;
        // The mod's stages, without those of a test, in the middle one of a game's stretches of 10 s: 82 ms of each second at most in the same recordings. What makes the mod dearer for good shows here,
        // also on a full computer. In the slow stretch itself the limit is MuchMs: a stage that waits for a processor takes longer by the clock.
        internal const double UsualModMs = 85;
        private const int LeastStretches = 3;

        private static double Middle(IOrderedEnumerable<double> all) => all.ElementAt(all.Count() / 2);

        // Why the frames between two moments were few, if it was the computer. Null: it was not, or the recording does not say so.
        private string? ComputerWasFull(Recording r, long from, long to)
        {
            // The person whose computer it is played something else beside the test (compare-run.ps1 --beside, from the run folder's beside.txt). Then few pictures alone prove nothing, also without long
            // frames that say who had the processors (rooms-fire-2 at 120 2026-12-31_18-40-48, 76.3 s: 40 pictures a second for 10 s, one frame over 50 ms). What the mod itself spends is judged as ever.
            if (_beside != "" && !TheModIsDear(r, from, to, out double itTook, out double always))
                return $". The computer was shared with {_beside}; the mod took {itTook:0} ms of each second, {always:0} in the whole run";
            var told = Between(r.Feel("hitchMs"), from, to).Select(f => (Ms: f.Num(1), In: r.ProcessorIn(f))).Where(f => f.In != null && f.In.Value.Ran <= 1.5 * f.Ms).ToList();
            double ms = told.Sum(f => f.Ms), ran = told.Sum(f => f.In!.Value.Ran);
            if (told.Count < LeastLongFrames || ms < LeastLongMs || ran > MostItRan * ms) return null;
            double busy = Middle(told.Select(f => f.In!.Value.Busy).OrderBy(b => b));
            if (busy < FullPct) return null;
            if (TheModIsDear(r, from, to, out double most, out double usual)) return null;
            return $". The computer was full: {busy:0} % busy, and in {told.Count} long frames of {ms:0} ms the game got a processor for {ran:0} ms; the mod took {most:0} ms of each second, {usual:0} in the whole run";
        }

        // Or the test's own script, or the recording does not say what they took.
        private static bool TheModIsDear(Recording r, long from, long to, out double most, out double usual)
        {
            most = usual = 0;
            var spent = r.Feel("modMsPerSec").Where(x => x.F.Length > 2).ToList();
            var then = spent.FindAll(x => x.T > from && x.T - EveryMs < to);
            if (spent.Count < LeastStretches || then.Count == 0) return true;
            usual = Middle(spent.Select(OfTheMod).OrderBy(x => x));
            most = then.Max(OfTheMod);
            return usual > UsualModMs || most >= MuchMs || then.Exists(x => x.Num(1) - OfTheMod(x) >= MuchMs);
        }

        private const int EveryMs = 10000; // modMsPerSec: one for the 10 s before it

        private static double OfTheTest(Rec spent) => OfAStage(spent, "autotest ");

        private static double OfAStage(Rec told, string stage)
        {
            string own = told.F[2].Split(", ").FirstOrDefault(part => part.StartsWith(stage)) ?? stage;
            return double.TryParse(own[stage.Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double read) ? read : 0;
        }

        // What the test and the recorder make, KB a second over the whole recording. Each collection of garbage stands the game still for some 110 ms, and what differs then
        // is no fault of the mod: 9 of 13 long pictures of random fights came from that (2026-12-31_03-22-14). There the test made 1100 on the host and 578 on a guest and
        // the recorder 166; since the texts of a frame are kept until they change, 296, 98 and 94 (2026-12-31_04-03-10). No row: the test's judgment stands.
        private static readonly (string Stage, string Who, double Limit)[] MuchGarbage = { ("autotest ", "the test's own code", 400), ("sync recorder ", "the recorder", 200) };
        private const int FewTold = 3; // of 10 s each: loading a level makes much, once

        private void Garbage(Recording r)
        {
            var told = r.Feel("garbageKBps").Where(x => x.F.Length > 2).ToList();
            if (told.Count < FewTold) return;
            foreach (var (stage, who, limit) in MuchGarbage)
                if (told.Average(x => OfAStage(x, stage)) is var made && made > limit)
                    Warnings.Add($"{who} made {made:0} KB of garbage a second in the {r.Role}'s game (limit {limit:0}): something is put together anew in every frame");
        }

        private static double OfTheMod(Rec spent) => spent.Num(1) - OfTheTest(spent);

        /// <summary>Something differs, and nothing but the frame rate of a full computer.</summary>
        internal bool OnlyTheComputer => Mismatches.Count > 0 && Mismatches.TrueForAll(m => m.Computer);
    }
}
