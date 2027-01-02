using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    // A step that its scenario asks for (Only, Test.Wants, Guarded) and that is not in the scenario's StepNames cannot be played alone: -Cells says that no step has that name.
    // Trial of HURTSIDE2, 2026-12-29: ice-turns and burn-broken. Read from the source, for the names need the game.
    // A literal or a constant must be in what StepNames reaches: its own text and that of the members of the class that it names, and those that they name. A name that a
    // method makes must be made by the same method there. Of a name that is put together there the first part must be in it: a wrong end is
    // not seen here, and a run with -Cells says so. A name in a variable cannot be compared: it is in Built, with its pattern and where StepNames has it.
    internal static class StepNamesTests
    {
        private static readonly Dictionary<string, string> Built = new Dictionary<string, string>
        {
            ["ShurikensProof.cs: name"] = "NameOfStep(kind, versus) over all of Names, both ways, as there",
            ["ArcanaMeetsProof.cs: who"] = "one of TwisterSteps, as there",
            ["ThrowsLandProof.cs: $\"axe-{side}-{NameOf(caster)}\""] = "the same two sides and casters in StepNames",
            ["AttackMeetsProof.cs: name"] = "handed on by Guarded, whose calls are looked at",
            ["AttackMeetsProof.cs: i"] = "a number of Cases: NameOf(i, hostTouches), as there",
            ["AttackMeetsProof.cs: InParts[i].Name"] = "AllNames has all of InParts",
            ["AttackMeetsProof.cs: BossesAim[i].Name"] = "AllNames has all of BossesAim",
            ["AttackMeetsProof.cs: Falling[i].Name"] = "AllNames has all of Falling",
            ["AttackMeetsProof.cs: StormCases[i].Name"] = "AllNames has all of StormCases",
            ["AttackMeetsProof.cs: one.Name"] = "of MinionsAim or ShootsAt; AllNames has all of both",
            ["LeapStrikeProof.cs: one.Name"] = "of _landings, as there",
            ["CaughtProof.cs: name"] = "PastEndStep of both casters, in co-op and in versus: all four in StepNames",
            ["CrateShotProof.cs: beside"] = "beside-its-copy-<co-op|versus>, both in Alone",
            ["CrossingProof.cs: one[0] + \"-\" + one[1]"] = "<enemy>-<attack> of Attacks, as there",
            ["DashBallProof.cs: row.Name"] = "of AllRows, which StepNames gives whole",
            ["FarEndsProof.cs: row.Name"] = "of AllRows, as there",
            ["FreshDrillProof.cs: who"] = "New or Late, as there",
            ["HeldCastsProof.cs: name"] = "one of OfNeedles or OfLightning, both whole in the list there",
            ["HelpersProof.cs: name"] = "set-down-, sets-off- or late-word-<arcana>-<co-op|versus>, pushed-, last-enemy-, strong-, shots-, last-, late-shot-, unheard-, ends-, bursts- or helper-<id>-<whose>, for some also with -versus, hunts-only-<host|guest>- or sentry-at-nameless-<co-op|versus>: HelpersPlan.Rows",
            ["HelpersProof.cs: row.Name"] = "a row of HelpersPlan.Rows, as there",
            ["LastShotsProof.cs: name"] = "of Rows, as there; the run itself says which step has no row (steps-in-rows)",
            ["LastShotsProof.cs: row.Last"] = "NamesOf has it",
            ["MomentsProof.cs: cell.Name"] = "of the table that StepNames has whole",
            ["MovedAsideProof.cs: name"] = "one of Strikes, which StepNames gives in co-op, or of Flights, which it gives in both",
            ["WindShieldProof.cs: step"] = "one of Steps, as there",
            ["OwnKicksProof.cs: name"] = "one of Tornadoes, as there",
            ["ReboundProof.cs: $\"{who}-{(versus ? \"versus\" : \"co-op\")}-{NameOf(caster)}\""] = "the earth axe: ReboundPlan.Rows",
            ["ReboundProof.cs: $\"{who}-{arcana.Id}-{(versus ? \"wizard\" : \"knight\")}-{NameOf(caster)}\""] = "ReboundPlan.Rows",
            ["ReboundProof.cs: name"] = "<Blast|EndsAside>-<co-op|versus>-host: ReboundPlan.Rows",
            ["ReboundProof.cs: row.Name"] = "a row of ReboundPlan.Rows, as there",
            ["ShotsApartProof.cs: $\"{how}-{NameOf(caster)}\""] = "Knights to Wall and Stutters to GuestStands, all in the list there",
            ["ShotsApartProof.cs: how + of"] = "Nearer, Shoot, Stutters, HostStands, GuestStands, Aura and AuraAlone, all in the list there",
            ["ShotsApartProof.cs: kind + of"] = "Lancers, Stands and the four GapBeam to GapDrop, all in the list there",
            ["SlamLandsProof.cs: one.Name"] = "of Steps, whose names StepNames gives",
            ["TargetGoneProof.cs: one.Name"] = "of Cases or Goals, and StepNames gives the names of both",
            ["IceDecoyProof.cs: $\"{who}-{NameOf(caster)}\""] = "every one of Steps with both casters, as there",
            ["WardBlowsProof.cs: $\"{who}-{NameOf(caster)}\""] = "the same three times two, as there",
            ["RoundBellProof.cs: one[0]"] = "both go through the same table, Steps"
        };

        [Test]
        private static void EveryStepThatIsAskedForHasItsName()
        {
            if (!(SuiteTests.Root() is string root)) { T.Skip("needs the repository"); return; }
            var unseen = new HashSet<string>(Built.Keys);
            var faults = new List<string>();
            var plans = Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*Plan.cs").ToDictionary(p => Path.GetFileNameWithoutExtension(p), p => File.ReadAllText(p));
            int seen = 0;
            foreach (string path in Directory.GetFiles(Path.Combine(root, "WolMultiplayer", "AutoTest"), "*.cs"))
            {
                string file = Path.GetFileName(path), code = File.ReadAllText(path).Replace("\r", "");
                if (file == "SoakBot.cs" || file == "StepParts.cs" || !code.Contains("> StepNames")) continue;
                foreach (var (asked, fault) in Asked(code, plans))
                {
                    seen++;
                    if (fault == "") continue;
                    if (fault == CannotSee) unseen.Remove($"{file}: {asked}");
                    if (!(fault == CannotSee && Built.ContainsKey($"{file}: {asked}"))) faults.Add($"{file}: {asked}: {fault}");
                }
            }
            T.Equal("", string.Join("\n     ", faults.Distinct()), "asked for, and not to be found in StepNames");
            T.Check(seen > 100, $"{seen} steps asked for");
            T.Equal("", string.Join(" | ", unseen), "in Built, and nobody asks for it any more");
        }

        [Test]
        private static void AStepWithoutItsNameIsFound()
        {
            const string Code = @"
    {
        private const string First = ""first"", Second = ""second"";
        private static readonly string[] Alone = { ""burn"", First };
        private static string NameOf(int kind, int slot) => ""kind-"" + kind;
        private static string Other(int kind) => ""other-"" + kind;
        public override Func<IEnumerable<string>> StepNames => () => Alone.Concat(new[] { NameOf(1, 0) }).Concat(RowsPlan.All);

        protected override IEnumerator Play()
        {
            yield return Only(""burn"", Burn);
            yield return Only(""burn-broken"", () => Burn(""burn""));
            yield return Only(First, Burn);
            yield return Only(Second, Burn);
            yield return Only(NameOf(2, Other(1)), Burn);
            yield return Only(Other(2), Burn);
            if (!Test.Wants(""kind-"" + who) || !Test.Wants(First + who) || !Test.Wants($""{Second}-{who}"")) yield break;
            if (!Test.Wants(""floor"") || !Test.Wants(""never"") || !Test.Wants(who)) yield break;
        }
    }";
            T.Equal("\"burn\" ok|\"burn-broken\" missing|First ok|Second missing|NameOf(2, Other(1)) ok|Other(2) missing|\"kind-\" + who ok|First + who ok|$\"{Second}-{who}\" missing|\"floor\" ok|\"never\" missing|who unseen",
                string.Join("|", Asked(Code, new Dictionary<string, string> { ["RowsPlan"] = "const string Floor = \"floor\";", ["OtherPlan"] = "\"never\"" }).Select(a => a.Name + (a.Fault == "" ? " ok" : a.Fault == CannotSee ? " unseen" : " missing"))), "each is told apart");
        }

        private const string CannotSee = "put together on the spot: compare it with StepNames by hand, and give it a row in Built";

        private static IEnumerable<(string Name, string Fault)> Asked(string code, Dictionary<string, string> plans)
        {
            var members = Members(code);
            string reached = Reached(members);
            foreach (var plan in plans.Where(p => Regex.IsMatch(reached, $@"\b{p.Key}\.")).ToList()) reached += plan.Value; // tables of steps in a file of their own
            foreach (Match call in Regex.Matches(code, @"(?<![.\w])(?<!void |bool |IEnumerator )(?:Only|Guarded)\(|\b[Tt]est\.Wants\("))
            {
                string name = FirstArgument(code, call.Index + call.Length);
                var joined = Regex.Match(name, @"^(""[^""]*""|[A-Z]\w*) \+ |^\$""\{([A-Z]\w*)\}");
                string first = !joined.Success ? name : joined.Groups[1].Success ? joined.Groups[1].Value : joined.Groups[2].Value;
                if (Regex.IsMatch(first, @"^""[^""]*""$")) yield return (name, reached.Contains(first) ? "" : "missing in StepNames");
                else if (Regex.Match(first, @"^([A-Z]\w*)$") is { Success: true } one)
                {
                    var value = Regex.Match(code, $@"\b{one.Value} = (""[^""]*"")");
                    yield return (name, Regex.IsMatch(reached, $@"\b{one.Value}\b") || value.Success && reached.Contains(value.Groups[1].Value) ? "" : "missing in StepNames");
                }
                else if (Regex.Match(name, @"^([A-Z]\w*)\(") is { Success: true } made && Closes(name, made.Length) == name.Length - 1)
                    yield return (name, Regex.IsMatch(reached, $@"\b{made.Groups[1].Value}\b") ? "" : $"StepNames does not make its names with {made.Groups[1].Value}");
                else yield return (name, CannotSee);
            }
        }

        // The members of the class: each begins at the class's own indentation.
        private static List<string> Members(string code)
        {
            var members = new List<string>();
            foreach (string line in code.Split('\n'))
                if (Regex.IsMatch(line, @"^ {8}[a-z]") || members.Count == 0) members.Add(line);
                else if (!Regex.IsMatch(line, @"^\s*//")) members[members.Count - 1] += "\n" + line;
            return members;
        }

        private static string Reached(List<string> members)
        {
            var byName = new Dictionary<string, List<string>>();
            // Who asks for steps has their names in it: not a place where they are named.
            foreach (string member in members.Where(m => !Regex.IsMatch(m, @"\bOnly\(|\bWants\(|\bGuarded\(")))
            {
                string head = Regex.Split(member, @"=>|\{|=|\(")[0];
                var names = Regex.Matches(head, @"\w+").Select(m => m.Value).TakeLast(1).ToList();
                if (!member.Contains("=>") || member.Contains("const ")) names.AddRange(Regex.Matches(member, @"(\w+) = ").Select(m => m.Groups[1].Value));
                foreach (string name in names.Distinct())
                {
                    if (!byName.TryGetValue(name, out var list)) byName[name] = list = new List<string>();
                    list.Add(member);
                }
            }
            var taken = new HashSet<string>();
            var open = new Queue<string>(new[] { "StepNames" });
            string all = "";
            while (open.Count > 0)
            {
                string next = open.Dequeue();
                if (!taken.Add(next) || !byName.TryGetValue(next, out var found)) continue;
                foreach (string member in found)
                {
                    // Of a line of constants only the one that is named.
                    string text = member.Contains("const ") ? Regex.Match(member, $@"\b{next} = [^,;]*").Value : member;
                    all += "\n" + text;
                    foreach (Match word in Regex.Matches(text, @"\b[A-Z_]\w*\b")) open.Enqueue(word.Value);
                }
            }
            return all;
        }

        private static int Closes(string code, int from)
        {
            int at = FirstArgumentEnds(code, from);
            while (at < code.Length && code[at] == ',') at = FirstArgumentEnds(code, at + 1);
            return at;
        }

        private static string FirstArgument(string code, int from) => code.Substring(from, FirstArgumentEnds(code, from) - from);

        private static int FirstArgumentEnds(string code, int from)
        {
            int depth = 0;
            bool text = false;
            for (int i = from; i < code.Length; i++)
            {
                char c = code[i];
                if (c == '"' && code[i - 1] != '\\') text = !text;
                if (text) continue;
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (depth == 0 && (c == ',' || c == ')')) return i;
                else if (c == ')' || c == ']' || c == '}') depth--;
            }
            return code.Length;
        }
    }
}
