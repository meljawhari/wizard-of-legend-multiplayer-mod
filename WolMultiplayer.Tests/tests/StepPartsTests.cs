using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // Long tests in parts, and some steps of a test alone.
    internal static class StepPartsTests
    {
        private static string? Code(string file) => SuiteTests.Root() is string root ? File.ReadAllText(Path.Combine(root, "WolMultiplayer", "AutoTest", file)) : null;

        private static string? Folder() => SuiteTests.Root() is string root ? Path.Combine(root, "WolMultiplayer", "AutoTest") : null;

        private static int[] PartsOf(string code, string scenario) =>
            Regex.Matches(code, @"\[Scenario\(""" + scenario + @"-(\d)""").Select(m => int.Parse(m.Groups[1].Value)).OrderBy(n => n).ToArray();

        // In the last two steps of a flight the game asks for the goal no more, so whoever changes the goal also says CountsToTheEnd. The others, each with its reason.
        private static readonly Dictionary<string, string> GoalsWithout = new Dictionary<string, string>
        {
            ["AxeLanding.cs: __instance.targetPosition = _goal.Value"] = "before the throw begins",
            ["CaltropLanding.cs: __instance.targetPosition = place"] = "before the throw begins",
            ["CaltropLanding.cs: __instance.targetPosition += Shift"] = "before the throw begins, test builds",
            ["CaltropLanding.cs: caltrop.targetPosition = place"] = "it lies already, and its body is moved there",
            ["LeapStrike.cs: leap.targetPosition = place"] = "the body of a copy goes by the host's places, not by the flight",
            ["ThrowLanding.cs: item.targetPosition = place"] = "before the throw begins",
            ["ThrowLanding.cs: __instance.targetPosition = from + (__instance.targetPosition - from) * Lie"] = "as the throw begins, test builds",
            ["ThrowLanding.cs: item.targetPosition = goal"] = "it lies already, and its body is moved there",
        };

        // What else of the game has a field of this name. Where the field is written directly, only the variable tells one from the other.
        private static readonly Dictionary<string, string> NothingThrown = new Dictionary<string, string>
        {
            ["ArcanaMeets.cs: state.targetPosition = target.hurtBoxTransform.position"] = "the place to which the wizard leaps along its vine",
            ["EnemyStateSync.cs: teleport.targetPosition = target.position"] = "where an enemy that changes its place appears",
            ["PhantomTargetSync.cs: lancer.targetPosition = new Vector2(word.X, word.Y)"] = "the phantom lancer's own, which its throw takes as it leaps",
            ["PhantomTargetSync.cs: lancer.targetPosition = (Vector2)info.position + beside"] = "the same",
        };

        /// <summary>Each line that gives a thrown thing another goal, and the next line of code.</summary>
        private static IEnumerable<(string Write, string Next)> GoalWrites(string code)
        {
            return Regex.Matches(code.Replace("\r\n", "\n"), @"(?<![\w.])([\w.]+(?:\([^()\n]*\))?\.targetPosition \+?= [^;\n]+);[^\n]*\n(?:[ \t]*//[^\n]*\n)*([^\n]*)").Select(m => (m.Groups[1].Value, m.Groups[2].Value));
        }

        [Test]
        private static void AGoalChangedInFlightCountsToTheEnd()
        {
            T.Equal("item.targetPosition = from + (item.targetPosition - from) | Next(item);", string.Join("; ",
                GoalWrites("  item.targetPosition = from + (item.targetPosition - from);\n  // a word\n  Next(item);\n").Select(w => w.Write + " | " + w.Next.Trim())), "what is looked for");

            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            var found = new List<string>();
            int counted = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories).Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin|AutoTest)[\\/]")))
            {
                foreach (var (write, next) in GoalWrites(File.ReadAllText(file)))
                    if (next.Contains("CountsToTheEnd(")) counted++;
                    else found.Add(Path.GetFileName(file) + ": " + write);
            }
            T.Equal(5, counted, "goals changed in flight: a thrown thing, a coffin block, a phantom lancer's jump, something set down, a wizard's leap at nobody");
            T.Equal("", string.Join("; ", found.Where(one => !GoalsWithout.ContainsKey(one) && !NothingThrown.ContainsKey(one)).ToArray()), "say AxeLanding.CountsToTheEnd in the next line, or here why not");
            T.Equal("", string.Join("; ", GoalsWithout.Keys.Concat(NothingThrown.Keys).Where(one => !found.Contains(one)).ToArray()), "no longer there");
        }

        // Cyclops-beam-killed-before goes by the clock of its laser. As a swing that goes by its picture was added, whoever had no clock of its own went by that too, and it tested nothing any more.
        [Test]
        private static void ABlowBeforeTheFirstPartSaysWhatItGoesBy()
        {
            string? code = Code("AttackMeetsProof.cs");
            if (code == null) { T.Skip("needs the repository"); return; }
            var first = Regex.Matches(code, @"new PartCase \{ Name = ""([\w\-]+)""(.*)").Where(m => m.Groups[2].Value.Contains(" First = true")).ToList();
            T.Check(first.Count > 10, "cases found: " + first.Count);
            string[] ways = { " Clock = ", " Beam = true", " InFirstFrame = true", " ByPicture = true" };
            // A burst dies as soon as it is told of; its fuse is lit by the step.
            T.Equal("", string.Join("; ", first.Where(m => !m.Groups[2].Value.Contains(" Bursts = true") && ways.Count(m.Groups[2].Value.Contains) != 1).Select(m => m.Groups[1].Value).ToArray()),
                "exactly one of Clock, Beam, InFirstFrame and ByPicture");
            foreach (string way in new[] { "one.Beam ? ChargeOf(boss)", "if (one.InFirstFrame)", "if (one.ByPicture)" }) T.Check(code.Contains(way), "TryPart asks: " + way);
        }

        [Test]
        private static void ARunSaysAllItsSteps()
        {
            var steps = new StepFilter("lands-host");
            T.Equal("", steps.There, "nobody asked yet");
            T.Check(steps.Refuses(new[] { "flies-b", "flies-a" }).Contains("'lands-host'"), "refused");
            T.Equal("flies-a, flies-b", steps.There, "all of them, also of a run that is refused");
        }

        [Test]
        private static void EveryArcanaIsInExactlyOnePart()
        {
            string? code = Code("ArcanaMeetsProof.cs");
            if (code == null) { T.Skip("needs the repository"); return; }
            int parts = int.Parse(Regex.Match(code, @"const int Parts = (\d+);").Groups[1].Value);
            // The scenarios are there for each part that is dealt out, in co-op and in versus.
            foreach (string scenario in new[] { "arcana-meets", "arcana-meets-versus" })
                T.Equal(string.Join(",", Enumerable.Range(1, parts)), string.Join(",", PartsOf(code, scenario)), scenario);

            // As many rows as the table has, each with about as many steps as its marks bring.
            var rows = Regex.Matches(code, @"^\s+new Arcana \{(.*)\},", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
            T.Check(rows.Count > 40, $"{rows.Count} arcana found");
            var steps = rows.Select(r => r.Contains("OnlyBack") ? 1 : 2 + (r.Contains("Late =") ? 2 : 0) + new[] { "AtEnd", "Many", "Stays", "Aims", "Parts" }.Count(r.Contains)).ToList();
            var dealt = StepParts.Deal(steps, parts);
            T.Equal(rows.Count, dealt.Length, "each has one part");
            T.Check(dealt.All(p => p >= 1 && p <= parts), "a part that there is");
            var sums = Enumerable.Range(1, parts).Select(p => steps.Where((s, i) => dealt[i] == p).Sum()).ToList();
            T.Check(sums.Max() - sums.Min() <= steps.Max(), $"about as long as each other: {string.Join(", ", sums)}");
        }

        [Test]
        private static void ANewRowFallsIntoAPartAndMovesNoOther()
        {
            var steps = new List<int> { 5, 2, 2, 1, 7, 3 };
            var before = StepParts.Deal(steps, 3);
            T.Equal("1,2,3,2,3,2", string.Join(",", before), "always the part with the fewest steps so far");
            steps.Add(4);
            var after = StepParts.Deal(steps, 3);
            T.Equal(string.Join(",", before), string.Join(",", after.Take(6)), "the others stay where they were");
            T.Equal(1, after[6], "the new one");
            T.Equal(0, StepParts.Deal(new int[0], 3).Length, "nothing");
        }

        [Test]
        private static void EveryStepOfAttackMeetsIsInExactlyOnePart()
        {
            string? code = Code("AttackMeetsProof.cs");
            if (code == null) { T.Skip("needs the repository"); return; }
            T.Equal("1,2,3,4", string.Join(",", PartsOf(code, "attack-meets")), "a scenario for each part");
            T.Equal(4, StepParts.OfAttack("FinalBoss-cluster-touched"), "in a boss's room");
            T.Equal(2, StepParts.OfAttack("AirBoss-AirBossVortexState-behind-host"), "made from the class");
            foreach (string open in new[] { "Knight-aim", "OrbMetalFamiliar-burst-hit" }) T.Equal(3, StepParts.OfAttack(open), open);
            foreach (string open in new[] { "FrostArcher-shot-aim", "blob-parts", "BossHunter-aim" }) T.Equal(1, StepParts.OfAttack(open), open);
            // A case that names a room is in the parts of the rooms, and only such a one.
            var cases = Regex.Matches(code, @"new (?:Case|PartCase|BossAim) \{ (?:Enemy|Name) = ""([\w\-]+)""(.*)").ToList();
            T.Check(cases.Count > 60, $"{cases.Count} cases found");
            foreach (Match one in cases)
                T.Equal(one.Groups[2].Value.Contains("Room = "), StepParts.InRoomOfBoss(one.Groups[1].Value + "-"), one.Groups[1].Value);
            // Whatever is not done by Guarded would run in all parts. The two before the list find the ground.
            string play = Regex.Match(code, @"IEnumerator Play\(\)\s+\{(.*?)\n        \}", RegexOptions.Singleline).Groups[1].Value;
            var bare = Regex.Matches(play, @"yield return (?!Guarded\()(\w+)\(").Select(m => m.Groups[1].Value);
            T.Equal("Load,Until", string.Join(",", bare), "every step of the list goes through Guarded");
        }

        // The run itself checks that each step has a row and a verdict (steps-in-rows): the rows are made of tables that need the game.
        [Test]
        private static void EveryRowOfLastShotsIsPlayedInOnePart()
        {
            string? code = Code("LastShotsProof.cs"), more = Code("LastShotsMore.cs");
            if (code == null || more == null) { T.Skip("needs the repository"); return; }
            int parts = int.Parse(Regex.Match(code, @"const int Parts = (\d+);").Groups[1].Value);
            T.Equal(string.Join(",", Enumerable.Range(1, parts)), string.Join(",", PartsOf(code, "last-shots")), "a scenario for each part");
            string play = Regex.Match(code, @"IEnumerator Play\(\)\s+\{(.*?)\n        \}", RegexOptions.Singleline).Groups[1].Value;
            T.Check(play.Contains("foreach (var row in Mine)") && !play.Contains("Try"), "nothing is played outside of the rows");
            string rows = Regex.Match(code, @"IEnumerable<Row> Rows\(\)\s+\{(.*?)\n        \}", RegexOptions.Singleline).Groups[1].Value
                + Regex.Match(more, @"IEnumerable<Row> MoreRows\(\)\s+\{(.*?)\n        \}", RegexOptions.Singleline).Groups[1].Value;
            var steps = Regex.Matches(code + more, @"private IEnumerator (Try\w+)\(").Select(m => m.Groups[1].Value).Where(name => name != "TryUnlessMissing").ToList();
            T.Check(steps.Count > 20, $"{steps.Count} steps found");
            foreach (string step in steps) T.Check(rows.Contains("=> " + step + "("), $"{step} has a row");
            // Whatever can miss its moment tries again, up to a limit, and says so in the end.
            foreach (string step in steps)
                T.Check(Regex.IsMatch(code + more, @"IEnumerator " + step + @"\((?:(?!\n        \}).)*?Repeats\(", RegexOptions.Singleline), $"{step} repeats a try whose moment did not come");
        }

        // last-shots-2 2026-12-29_12-22-08: the burst of a wind lancer's lance and its sound had one name and were in two parts; the part
        // of the burst judged the sound too, which it had not played, and was red.
        [Test]
        private static void NoTwoStepsOfLastShotsHaveOneName()
        {
            T.Equal("", StepParts.InTwoRows(new[] { new[] { "a", "a" }, new[] { "b", "c" } }), "several tries of one row");
            T.Equal("b", StepParts.InTwoRows(new[] { new[] { "a", "b" }, new[] { "b", "c" } }), "in two rows");
            string? code = Code("LastShotsProof.cs"), more = Code("LastShotsMore.cs");
            if (code == null || more == null) { T.Skip("needs the repository"); return; }
            var cases = Regex.Matches(code + more, @"\bCase = ""([\w\-]+)""").Select(m => m.Groups[1].Value).ToList();
            var single = Regex.Matches(code + more, @"\bOf\((\w+), \(\) =>").Select(m => m.Groups[1].Value)
                .Select(name => Regex.Match(code + more, @"\b" + name + @" = ""([\w\-]+)""")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
            T.Check(cases.Count > 40 && single.Count > 10 && single.Contains("WindLancer-lance"), $"{cases.Count} cases and {single.Count} single steps found");
            T.Equal("", StepParts.InTwoRows(cases.Concat(single).Select(name => new[] { name })), "names of two steps");
        }

        [Test]
        private static void OnlyTheStepsAskedForAreTried()
        {
            var all = new StepFilter("");
            T.Check(!all.IsSet && all.Wants("a-b") && all.Fault == "", "nothing asked for: all of them");
            var some = new StepFilter(" guest-misses-*, blob.parts ,");
            T.Check(some.IsSet && some.Wants("guest-misses-ChaosBeam-host") && some.Wants("blob.parts"), "a star, and one by its name");
            T.Check(!some.Wants("guest-misses") && !some.Wants("blobXparts") && !some.Wants("x-guest-misses-a"), "the whole name, and a dot is a dot");
            T.Equal("", some.Fault, "it has tried some");
            T.Equal("blob.parts, guest-misses-ChaosBeam-host", some.Tried, "which");
            var none = new StepFilter("ChaosBeam");
            T.Check(!none.Wants("guest-misses-ChaosBeam-host") && none.Fault.Contains("'ChaosBeam'"), "a name that no step has fails the run");
            T.Check(new StepFilter("x").Fault.Contains("ended before its first step"), "and so does a run that never came to a step, but it does not blame the name");
        }

        [Test]
        private static void ANameThatNoStepHasEndsTheRunBeforeTheFirstStep()
        {
            var there = new[] { "late-EarthRogue", "late-FlameMage", "rush-IceBoss" };
            T.Equal("", new StepFilter("").Refuses(there), "nothing asked for");
            T.Equal("", new StepFilter("late-*,rush-IceBoss").Refuses(there), "all of them are there");
            string said = new StepFilter("late-FlameMage,late-Rogue").Refuses(there);
            T.Check(said.Contains("'late-Rogue'") && !said.Contains("'late-FlameMage'"), "the wrong one beside a right one, by name: " + said);
            T.Check(said.Contains("such as late-EarthRogue, late-FlameMage") && !said.Contains("rush"), "and what it may have meant");
            T.Check(new StepFilter("nothing-*").Refuses(there).Contains("rush-IceBoss"), "a star that means none; then any names");
            T.Check(new StepFilter("a").Refuses(new string[0]) != "", "a table without steps");
        }

        [Test]
        private static void AStepThatStepNamesLeavesOutIsNamed()
        {
            var filter = new StepFilter("late-*");
            filter.Refuses(new[] { "late-EarthRogue" });
            T.Check(filter.Wants("late-EarthRogue") && filter.Fault == "", "one of the list");
            T.Check(filter.Wants("late-FlameMage") && filter.Fault.Contains("late-FlameMage") && filter.Fault.Contains("StepNames"), "one that the list does not have");
        }

        [Test]
        private static void EachStepSaysHowOftenItPassed()
        {
            T.Equal(1, new StepFilter("", 5).Times, "a whole test is played once");
            var filter = new StepFilter("a*,cell.x,never", 3);
            T.Equal(3, filter.Times, "chosen steps are played as often as asked");
            foreach (string name in new[] { "a", "ab", "cell.x", "never" }) filter.Wants(name);
            foreach (bool good in new[] { true, false, true }) filter.Judged("a", good);
            filter.Judged("ab-first", true);
            filter.Judged("ab-second", false);
            for (int i = 1; i <= 10; i++) filter.Judged("moment-cell.x-" + i, i != 4);
            filter.Judged("lands-a", false);
            filter.Judged("all-tried", true);
            T.Equal("a passed 2 of 3; ab passed 0 of 3; cell.x passed 9 of 10; never passed 0 of 3 (no line of its own); lands-a passed 0 of 1 (not a step by itself)",
                string.Join("; ", filter.Sums().ToArray()), "sums");
            T.Equal(0, new StepFilter("").Sums().Count(), "a whole test has none");

            var several = new StepFilter("first,second,third,fourth");
            T.Equal("", several.Refuses(new[] { "first", "second", "third", "fourth", "fifth" }), "all are steps");
            several.Wants("first");
            foreach (var (check, good) in new[] { ("first", true), ("second", true), ("third", false), ("fifth", true), ("no-step", true) }) several.Judged(check, good);
            T.Equal("first passed 1 of 1; second passed 1 of 1; third passed 0 of 1", string.Join("; ", several.Sums().ToArray()), "steps judged with another one, and one that never came");
        }

        // Which tries are played, what is said of them, and how often it was waited anew.
        private static string Played(int most, Func<Attempt, bool> comes)
        {
            var said = new List<string>();
            IEnumerator Step(Attempt one)
            {
                said.Add("try " + one.Number);
                yield return null;
                if (!comes(one)) yield break;
                said.Add("verdict");
            }
            void Go(IEnumerator script)
            {
                while (script.MoveNext())
                    if (script.Current is IEnumerator inner) Go(inner);
            }
            Go(Attempt.Until(most, Step, () => said.Add("again"), why => said.Add("note"), why => said.Add("never: " + why)));
            return string.Join("|", said);
        }

        [Test]
        private static void AStepIsPlayedUntilItsMomentCame()
        {
            bool Late(Attempt one, int from)
            {
                if (one.Number < from) one.Miss("a long picture");
                return one.Number >= from;
            }
            T.Equal("try 1|verdict", Played(6, one => Late(one, 1)), "at once");
            T.Equal("try 1|note|again|try 2|note|again|try 3|verdict", Played(6, one => Late(one, 3)), "in the third");
            string never = Played(2, one => Late(one, 9));
            T.Check(never.StartsWith("try 1|note|again|try 2|never: ") && !never.Contains("verdict"), "it fails, and is not judged: " + never);
            T.Check(Moments.SaysNothing(never) && never.Contains("Look at the step first") && never.EndsWith("a long picture"), "and says that it is the step, and why");
        }

        [Test]
        private static void TheLastTryIsJudgedAsItIs()
        {
            T.Equal("try 1|note|again|try 2|note|again|try 3|verdict", Played(3, one => !one.Again("the picture stood")), "a red verdict that the computer may have made");
            T.Check(!Attempt.Single.Again("x") && Attempt.Single.Missed == null, "a step that is played once is judged");
            var two = new Attempt(1, 2);
            two.Miss("first");
            two.Miss("second");
            T.Equal("first", two.Missed, "the first reason is the one");
        }

        // The harness reads in the source whether a test has steps to choose from (Get-StepsFault), before it builds.
        [Test]
        private static void WhoNamesItsStepsAlsoAsksForThem()
        {
            string? folder = Folder();
            if (folder == null) { T.Skip("needs the repository"); return; }
            int found = 0;
            foreach (string file in Directory.GetFiles(folder, "*.cs"))
            {
                string code = File.ReadAllText(file);
                bool names = Regex.IsMatch(code, @"override (System\.)?Func<IEnumerable<string>>\??\s+StepNames"), asks = Regex.IsMatch(code, @"\bTest\.Wants\b|(?<![.\w])(?<!void |bool |!)Only\([^;]*(\(\) =>|, \w+\)[,;)])|\btest\.Wants\(");
                if (Path.GetFileName(file) == "SoakBot.cs" || Path.GetFileName(file) == "StepParts.cs") continue; // where both are made
                T.Check(names == asks, $"{Path.GetFileName(file)}: {(names ? "names steps and never asks which are wanted" : "asks which steps are wanted and does not name them: -Cells refuses it")}");
                if (names) found++;
            }
            T.Check(found >= 20, $"{found} tests with steps to choose from");
        }

        // attack-meets-3 2026-12-30_18-53-53: since another step counts the beginning of the same attack, the one with the bomb took that for its part.
        [Test]
        private static void AStepCountsOnlyTheMethodItNames()
        {
            Type attack = typeof(StepPartsTests), other = typeof(T);
            T.Check(StepParts.IsPart(attack, "ExecuteAttack", attack, "ExecuteAttack"), "its own part counts");
            T.Check(!StepParts.IsPart(attack, "OnEnter", attack, "ExecuteAttack"), "the beginning of the same attack is not the bomb");
            T.Check(!StepParts.IsPart(other, "ExecuteAttack", attack, "ExecuteAttack"), "a method of that name in another class is not it");
            T.Check(!StepParts.IsPart(null, "ExecuteAttack", null, "ExecuteAttack"), "no step is under way");
        }

        // A try of any length, in pictures: among the nine of a step some begin elsewhere between two messages, and at three pictures to a message in each of the three.
        [Test]
        private static void RepeatedTriesDoNotAllMeetTheSamePicture()
        {
            const float Beat = 0.05f;
            foreach (int pictures in new[] { 3, 6 })
                for (int length = 0; length < pictures; length++)
                {
                    var met = new HashSet<int>();
                    int at = 0;
                    for (int before = 0; before <= 8; before++)
                    {
                        met.Add(at % pictures);
                        at += length + (int)Math.Round(Attempt.OffTheBeat(before, Beat) / Beat * pictures);
                    }
                    T.Check(met.Count >= 3, $"{pictures} pictures to a message, a try of {length} more than whole ones: only {met.Count} of them met");
                }
            T.Check(Attempt.OffTheBeat(0, Beat) == 0f, "the first repeat begins as it always did");
        }

        [Test]
        private static void NoSuiteOfOursPlaysSingleSteps()
        {
            string? folder = Folder();
            if (folder == null) { T.Skip("needs the repository"); return; }
            foreach (string file in Directory.GetFiles(Path.Combine(folder, "..", "..", "scripts", "suites"), "*.txt"))
                foreach (string line in File.ReadAllLines(file))
                    T.Check(!Regex.IsMatch(line.Split('#')[0], @"\s(cells|steps|times)="), $"{Path.GetFileName(file)}: {line}: such a line never counts as its test");
        }
    }
}
