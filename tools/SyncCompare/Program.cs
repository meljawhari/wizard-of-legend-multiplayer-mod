using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SyncCompare
{
    internal static class Program
    {
        private const int Match = 0, Different = 1, BadInput = 2, PlayAgain = 3;

        private static int Main(string[] args) => Run(args, Console.Out);

        internal static int Run(string[] args, TextWriter output)
        {
            try
            {
                var files = new List<string>();
                string? rulesFile = null;
                long? from = null, to = null;
                bool all = false;
                string beside = "";
                var otherGuests = new List<string>();
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--rules")
                        rulesFile = ++i < args.Length ? args[i] : throw new BadInputException("--rules needs a file");
                    else if (args[i] == "--from")
                        from = ++i < args.Length && long.TryParse(args[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long ms)
                            ? ms : throw new BadInputException("--from needs a time in ms on the host clock, as in the first column of the recordings");
                    else if (args[i] == "--to")
                        to = ++i < args.Length && long.TryParse(args[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long until)
                            ? until : throw new BadInputException("--to needs a time in ms on the host clock, as in the first column of the recordings");
                    else if (args[i] == "--beside")
                        beside = ++i < args.Length ? args[i] : throw new BadInputException("--beside needs the names of what else ran on this computer");
                    else if (args[i] == "--all") all = true;
                    else if (args[i] == "--other-guest")
                        otherGuests.Add(++i < args.Length ? args[i] : throw new BadInputException("--other-guest needs a recording"));
                    else files.Add(args[i]);
                }
                if (files.Count > 0 && files[0] == "never-needed")
                {
                    if (files.Count is < 2 or > 3) throw new BadInputException("usage: SyncCompare never-needed <folder of the runs> [name of the first one]");
                    foreach (string word in Comparer.NeverNeeded(files[1], files.Count > 2 ? files[2] : "")) output.WriteLine("A step says a name that no run needed: " + word);
                    return Match;
                }
                if (files.Count < 2)
                    throw new BadInputException("usage: SyncCompare host.wolrec guest.wolrec [more guests] [--rules file] [--from ms] [--to ms] [--beside names] [--other-guest recording that is read and not compared] [--all]");
                return Compare(files, Rules.Load(rulesFile), from, to, all, output, beside, otherGuests);
            }
            catch (Exception e) when (e is BadInputException or IOException or UnauthorizedAccessException)
            {
                output.WriteLine("RESULT: BAD INPUT - " + e.Message);
                return BadInput;
            }
        }

        private static int Compare(List<string> files, Dictionary<string, Rule> rules, long? from, long? to, bool all, TextWriter output, string beside, List<string> otherGuests)
        {
            var host = Recording.Load(files[0]);
            var builds = new Builds(host);
            var guests = files.Skip(1).Select(Recording.Load).ToList();
            var others = new Lazy<List<Recording>>(() => guests.Concat(otherGuests.Select(Recording.Load)).ToList());
            var results = guests.Select(guest => (Guest: guest, Result: new Comparer(host, guest, rules, from, beside, others, to))).ToList();

            output.WriteLine($"Host: {host.Name}. Times count from the start of this recording.");
            foreach (var (guest, result) in results)
            {
                output.WriteLine();
                output.WriteLine($"Guest in slot {guest.Slot}: {guest.Name}");
                output.WriteLine($"Compared from {Words.Sec(result.Time.Start - host.First)} to {Words.Sec(result.Time.End - host.First)}"
                                 + $" (host recording ends at {Words.Sec(host.Last - host.First)}, guest's at {Words.Sec(guest.Last - host.First)})");
                output.WriteLine(result.Mismatches.Count == 0 ? "No mismatch"
                    : "First mismatch: " + result.Sentence(result.Mismatches[0]));
                var share = builds.Share(result.Mismatches, result.Time.Start, result.Time.End);
                if (result.Mismatches.Count > 0 && builds.At(result.Mismatches[0].T) is { Length: > 0 } worn) output.WriteLine("  The wizards wore then: " + worn);
                if (share.Count > 1)
                {
                    output.WriteLine($"Mismatches by what the wizards wore and carried{(share.Count > Builds.Told ? $" (the first {Builds.Told} of {share.Count})" : "")}:");
                    foreach (var (build, times, ms) in share.Take(Builds.Told)) output.WriteLine($"  {times} in {Words.Sec(ms)}: {build}");
                }
                if (all) foreach (var mismatch in result.Mismatches) output.WriteLine($"  {mismatch.Kind,-6}{result.Sentence(mismatch)}");
                if (result.Refused.Casts > 0) output.WriteLine(result.Refused);
                if (result.Lances.Thrown > 0) output.WriteLine(result.Lances);
                foreach (string made in result.MadeOnHost.LeftOut.Concat(result.MadeOnGuest.LeftOut).Concat(result.Museum.Told)) output.WriteLine(made);
                if (result.OwnActionsCutOff.Count > 0)
                    output.WriteLine($"Own actions the host's wizard lacks because a blow came first: {result.OwnActionsCutOff.Count}, at "
                                     + string.Join(", ", result.OwnActionsCutOff.Select(t => Words.Sec(t - host.First))));
                if (result.OwnCastsOfOtherLength.Count > 0)
                    output.WriteLine($"Own casts longer or shorter than on the host: {result.OwnCastsOfOtherLength.Count} of {result.OwnCasts}, "
                                     + string.Join(", ", result.OwnCastsOfOtherLength.Select(c => $"{c.Arcana} {c.Guest} instead of {c.Host} ms at {Words.Sec(c.T - host.First)}")));
                foreach (var (who, game) in new[] { ("host's", host), ("guest's", guest) })
                {
                    var stalls = game.Stalls.FindAll(s => s.To >= result.Time.Start && s.From <= result.Time.End);
                    if (stalls.Count > 0)
                        output.WriteLine($"The {who} game stood still in one long frame: {stalls.Count}, "
                                         + string.Join(", ", stalls.Select(s => $"{s.To - s.From} ms at {Words.Sec(s.From - host.First)}")));
                    foreach (var s in stalls)
                        if (game.CauseOf(s.To) is { Length: > 0 } cause) output.WriteLine($"  {s.To - s.From} ms at {Words.Sec(s.From - host.First)}: {cause}");
                }
                if (result.OverLongFrames.Count > 0)
                    output.WriteLine("Frames over 50 ms: " + string.Join("; ", result.OverLongFrames.Select(f => FormattableString.Invariant($"{f.Who} {f.Frames}, {f.Ms:0} ms in all, {100 * f.Part:0.0} % of the time compared"))));
                foreach (string warning in result.Warnings) output.WriteLine("WARNING: " + warning);
                if (result.Pace.Slow() is { } slow) output.WriteLine(slow);
                if (result.EnemiesFacingApart.Count > 0)
                    output.WriteLine("Enemies that looked another way than the host's (counted, not judged): "
                                     + string.Join(", ", result.EnemiesFacingApart.Select(e => $"{e.Key} {e.Value}")));
                if (result.OtherPictures.Count > 0)
                {
                    output.WriteLine("Other pictures than on the host's screen, in another state than there (counted; the states are judged):");
                    foreach (var (what, apart) in result.OtherPictures.OrderByDescending(e => e.Value.Times)) output.WriteLine($"  {what}: {apart}");
                }
                if (result.Clips.Count > 0) output.WriteLine("Pictures, how far and how fast (measured unless the rules give a limit):");
                foreach (var (whose, times) in result.Clips) output.WriteLine($"  {whose}: {times}");
                if (result.TurnsTakenBack > 0)
                    output.WriteLine($"Wizards that were turned as on the host and looked the old way again within a second: {result.TurnsTakenBack}");
                if (result.Motions.Count > 0) output.WriteLine("How evenly they moved (judged only as the rule move says):");
                foreach (var (whose, copy, original) in result.Motions)
                {
                    output.WriteLine($"  {whose}: {copy}");
                    output.WriteLine($"    where they are played: {original}");
                }
                if (result.InRefusedCasts is { } refused) output.WriteLine("  " + refused);
                if (result.StepsPassedOver.Count > 0)
                    output.WriteLine($"Short steps of the host that a copy went past: {result.StepsPassedOver.Count}, at "
                                     + string.Join(", ", result.StepsPassedOver.OrderBy(t => t).Select(t => Words.Sec(t - host.First))));
                if (result.TurnedBy.Count + result.SizedBy.Count > 0)
                    output.WriteLine("Turned another way (degrees) and of another size (percent) than on the host, half/95 %/most: "
                                     + string.Join("; ", result.TurnedBy.Select(k => $"{k.Key} turn {Comparer.Spread(k.Value)}").Concat(result.SizedBy.Select(k => $"{k.Key} size {Comparer.Spread(k.Value)}"))));
                if (result.TurnUnsaid.Count > 0)
                    output.WriteLine("Direction not judged, because only one screen says it / none does: "
                                     + string.Join(", ", result.TurnUnsaid.Select(k => $"{k.Key} {k.Value.One}/{k.Value.None}")));
                if (result.ShotsTakenBack.Count > 0)
                    output.WriteLine($"Shots that the host never had and the guest took back: {result.ShotsTakenBack.Count}, at "
                                     + string.Join(", ", result.ShotsTakenBack.OrderBy(t => t).Select(t => Words.Sec(t - host.First))));
                if (result.HopsOnHost.Count + result.HopsOnGuest.Count > 0)
                    output.WriteLine($"Hops of doves, not compared one by one: {result.HopsOnHost.Count} on the host, {result.HopsOnGuest.Count} on the guest");
                if (result.PurseApart.Count > 0)
                    output.WriteLine($"The purse differed as the test had announced: {result.PurseApart.Count}, at "
                                     + string.Join(", ", result.PurseApart.Select(t => Words.Sec(t - host.First))));
                if (result.HeldBackByTheTest.Count > 0)
                    output.WriteLine($"Differences while a test kept the guest's news of enemies back, or let a copy shoot once more or less, or had a deal refused: {result.HeldBackByTheTest.Count}, at "
                                     + string.Join(", ", result.HeldBackByTheTest.OrderBy(t => t).Select(t => Words.Sec(t - host.First))));
                if (all) foreach (var m in result.InHoles.OrderBy(m => m.T)) output.WriteLine($"  in the hole: {m.Kind,-5} {result.Sentence(m)}");
                if (result.EnemyNumbersApart.Count > 0)
                    output.WriteLine($"Numbers of enemies that differ and are not judged: {result.EnemyNumbersApart.Count}, first: {result.EnemyNumbersApart[0]}");
                if (all) foreach (string number in result.EnemyNumbersApart) output.WriteLine("  num   " + number);
                if (result.Excused.Any())
                    output.WriteLine("Excused, by rule: " + string.Join(", ", result.Excused.Select(e => $"{e.Rule} {e.Times}")));
                foreach (string said in result.SaidBySteps) output.WriteLine(said);
                foreach (var hits in result.NumbersNotShown)
                    output.WriteLine($"Numbers that the guest's own game came to and did not show, {hits}");
                output.WriteLine($"  {"kind",-6}{"host",8}{"guest",8}{"mismatches",14}");
                foreach (var t in result.Tallies)
                    output.WriteLine($"  {t.Kind,-6}{t.Host,8}{t.Guest,8}{(t.Compared ? t.Mismatches.ToString() : "not compared"),14}".TrimEnd());
            }

            output.WriteLine();
            var worst = results.Where(r => r.Result.Mismatches.Count > 0)
                               .OrderBy(r => r.Result.Mismatches[0].T).FirstOrDefault();
            if (worst.Result == null)
            {
                // What was recorded matched, but nobody knows about the rest.
                var cut = results.Select(r => r.Guest).Prepend(host).FirstOrDefault(r => !r.Complete);
                if (cut != null) throw new BadInputException($"{cut.Name}: the recording was cut short (its last line is not \"end\")");
                output.WriteLine("RESULT: MATCH");
                return Match;
            }
            if (host.Complete && results.TrueForAll(r => r.Guest.Complete) && results.TrueForAll(r => r.Result.Mismatches.Count == 0 || r.Result.OnlyTheComputer))
            {
                output.WriteLine($"RESULT: COMPUTER TOO FULL - guest in slot {worst.Guest.Slot}: {worst.Result.Sentence(worst.Result.Mismatches[0])}");
                return PlayAgain;
            }
            output.WriteLine($"RESULT: MISMATCH - guest in slot {worst.Guest.Slot}: {worst.Result.Sentence(worst.Result.Mismatches[0])}");
            return Different;
        }
    }
}
