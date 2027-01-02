using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    internal sealed class Mismatch
    {
        public long T;
        public string Kind = "", Text = "";
        public bool Computer; // no fault: too many programs at once (FullComputer.cs)
    }

    internal sealed class Tally
    {
        public string Kind = "";
        public bool Compared;
        public int Host, Guest, Mismatches;
    }

    /// <summary>The hits of some wizards as the guest's own game worked them out, beside those that the host counted.</summary>
    internal sealed class OwnNumbers
    {
        public string Whose = "";
        public int Guest, Host, NeverCounted, OtherAmount, OtherCritical, NotSeen;
        public override string ToString() => $"{Whose}: {Guest} on the guest, {Host} on the host; {NeverCounted} the host never counted, "
            + $"{OtherAmount} with another amount ({OtherCritical} of them critical on one side only), {NotSeen} only the host had";
    }

    /// <summary>Compares one guest recording with the host's, by the rules in PLAN 2.6 (see README.md).</summary>
    internal sealed partial class Comparer
    {
        internal readonly List<Mismatch> Mismatches = new List<Mismatch>();   // in order of time
        internal readonly List<Tally> Tallies = new List<Tally>();
        // Own actions that only the guest showed and that a blow explains; see CutOffByABlow. A press that got lost
        // looks the same, so the report says how many there were.
        internal readonly List<long> OwnActionsCutOff = new List<long>();
        // Short steps of the host that a copy on the guest went past without a difference to see. The report counts them: often is not nothing.
        internal readonly List<long> StepsPassedOver = new List<long>();
        // One that stands in the level from the start can have a number: "Dove (5)".
        private static string KindOf(string prefab)
        {
            int number = prefab.LastIndexOf(" (", StringComparison.Ordinal);
            return number > 0 && prefab.EndsWith(")", StringComparison.Ordinal) ? prefab.Substring(0, number) : prefab;
        }

        // Times of a value of the guest's purse that the test had announced (kind "apart") and that is not judged.
        internal readonly List<long> PurseApart = new List<long>();
        // What the guest showed otherwise while a test kept its news of enemies back, or let a copy shoot once more (kind "apart"). Counted, not judged.
        internal readonly List<long> HeldBackByTheTest = new List<long>();
        // Numbers of an enemy that each copy has for itself and no player sees (rule "countOnEnemies"). Counted, not judged.
        internal readonly List<string> EnemyNumbersApart = new List<string>();
        // What the numbers over a hit would have been if the guest had shown its own (kind "hit"). Counted: no player sees them.
        internal readonly List<OwnNumbers> NumbersNotShown = new List<OwnNumbers>();
        // Shots that the host never had and that the guest took back in time (kind "back"). Counted for the same reason.
        internal readonly List<long> ShotsTakenBack = new List<long>();
        // Attacks that one screen lacks for a reason of its own (HasItsReason). For the sounds.
        private readonly List<(long T, bool OnHost)> _attacksOfOneScreen = new List<(long, bool)>();
        // Casts of the guest's own wizard that both screens ended the same way, and those of them that took longer or shorter there.
        internal int OwnCasts;
        internal readonly List<(long T, long Guest, long Host, string Arcana)> OwnCastsOfOtherLength = new List<(long, long, long, string)>();
        internal readonly RefusedCasts Refused;
        internal readonly TestLance Lances;
        internal readonly TestMade MadeOnHost, MadeOnGuest;
        internal readonly MuseumShows Museum;
        internal readonly Timeline Time;

        private static readonly string[] Kinds =
        {
            "scene", "room", "til", "esp", "ene", "wiz", "move", "est", "wst", "hp", "dmg", "hit", "num", "sign", "dead", "edie",
            "item", "chg", "loot", "gold", "plat", "run", "slow", "pic", "min", "prj", "atk", "warn", "cos", "mus", "snd", "stay", "lit", "feel",
        };

        private readonly Recording _host, _guest;
        private readonly Lazy<List<Recording>>? _others; // read only if they are needed
        private readonly Dictionary<string, Rule> _rules;
        private readonly List<long> _changes;                                 // scene and room changes in either file
        private readonly ILookup<string, Rec> _hostSpawns, _guestSpawns;      // by enemy id
        private readonly List<(Life? Host, Life? Guest)> _lives;
        private readonly List<Rec> _stopped = new List<Rec>();                // the host's projectiles that a blow stopped on the guest

        private readonly Lazy<long> _usualLag;
        private HashSet<Rec>? _takenBack;             // shots of the guest
        private HashSet<Rec>? _helpersTakenBack, _wentWithTheirThing;
        private readonly Lazy<List<(long Host, long Guest)>> _stops;
        private readonly Lazy<List<(long From, long Ms)>> _slowHost, _slowGuest, _coveredHost, _coveredGuest;
        private readonly Lazy<List<(List<Rec> Host, List<Rec> Guest)>> _bodies; // the positions of every wizard and enemy
        private readonly Lazy<ILookup<string, (List<Rec> Host, List<Rec> Guest)>> _bodiesByName;

        private readonly string _beside; // what else ran on this computer, "": nothing that anybody noted

        /// <param name="others">the recordings of the other guests of that run, if there are any: only how evenly their wizards move is looked up there (Moves)</param>
        internal Comparer(Recording host, Recording guest, Dictionary<string, Rule> rules, long? from = null, string beside = "", Lazy<List<Recording>>? others = null, long? to = null)
        {
            _others = others;
            _beside = beside;
            if (host.Role != "host") throw new BadInputException($"{host.Name}: this is not a host recording");
            if (guest.Role == "host") throw new BadInputException($"{guest.Name}: this is not a guest recording");
            if (host.Protocol != guest.Protocol)
                throw new BadInputException($"{guest.Name}: recorded with protocol {guest.Protocol}, the host's with {host.Protocol}");

            Refused = new RefusedCasts(host, guest);
            Lances = new TestLance(Refused.Host, Refused.Guest);
            MadeOnHost = new TestMade(Lances.Host);
            MadeOnGuest = new TestMade(Refused.Guest);
            Museum = new MuseumShows(MadeOnHost.Game, MadeOnGuest.Game);
            _host = host = Museum.Host;
            _guest = guest = Museum.Guest;
            _rules = rules;
            Time = new Timeline(host, guest, rules["scene"], from, to);
            _changes = new[] { host, guest }.SelectMany(r => r.Of("scene").Concat(r.Of("room"))).Select(r => r.T).OrderBy(t => t).ToList();
            _hostSpawns = Of(host, "esp").ToLookup(r => r.Key);
            _guestSpawns = Of(guest, "esp").ToLookup(r => r.Key);
            _lives = PairLives();
            _livesById = new Lazy<ILookup<string, Life>>(() => _lives.Where(l => l.Host != null).ToLookup(l => l.Host!.Id, l => l.Host!));
            _usualLag = new Lazy<long>(UsualLag);
            _stops = new Lazy<List<(long, long)>>(TimeStops);
            _slowHost = new Lazy<List<(long, long)>>(() => JoinedLike(Stretches(_host, "slow"), Stretches(_guest, "slow")));
            _slowGuest = new Lazy<List<(long, long)>>(() => JoinedLike(Stretches(_guest, "slow"), Stretches(_host, "slow")));
            _coveredHost = new Lazy<List<(long, long)>>(() => Stretches(_host, "veil"));
            _coveredGuest = new Lazy<List<(long, long)>>(() => Stretches(_guest, "veil"));
            _breaks = new Lazy<List<(long, long)>>(Breaks);
            _bodiesByName = new Lazy<ILookup<string, (List<Rec>, List<Rec>)>>(() => _bodies!.Value.Where(b => b.Host.Count > 0).ToLookup(b => NameOf(b.Host[0])));
            _bodies = new Lazy<List<(List<Rec>, List<Rec>)>>(() =>
                Groups("wiz").Concat(Groups("ene")).Select(b => (b.Host, b.Guest)).ToList());

            if (rules["scene"].Compare)
                foreach (var (t, text) in Time.SceneMismatches) Report("scene", t, text);
            if (Mismatches.Count == 0 && Time.End - Time.Start < 2000)
                throw new BadInputException($"{guest.Name}: the two recordings have less than 2 s in the same scene in common, nothing to compare");

            ReadTheWords();
            Warnings.AddRange(MadeOnHost.Wrong.Concat(MadeOnGuest.Wrong));
            foreach (var wrong in Museum.Wrong)
                if (wrong.T >= Time.Start && wrong.T <= Time.End) Report(wrong.Kind, wrong.T, wrong.Text);
            Run("room", _ => Sequence("room", Of(_host, "room"), Of(_guest, "room"), "", "went to"));
            Run("til", r => FloorLook.Compare(_host, _guest, Time, r.WithinMs, _rules["scene"].WithinMs, (t, text) => Report("til", t, text)));
            Run("esp", Spawns);
            Run("ene", r => Positions("ene", r));
            Run("wiz", r => Positions("wiz", r));
            Run("ene", r => Facing("ene", r));
            Run("wiz", r => Facing("wiz", r));
            foreach (string kind in new[] { "ene", "wiz" }) Run(kind, r => Pictures(kind, r));
            Run("wiz", _ => Moves());
            Run("pic", ClipTimesOf);
            Run("est", _ => EnemyStates());
            Run("wst", _ => WizardStates());
            FreeBetweenStuns();
            Run("hp", Health);
            Run("dmg", HitNumbers);
            Run("hit", HitsOfTheGuest);
            Run("num", rule => Numbers("num", rule));
            Run("sign", rule => Numbers("sign", rule));
            Run("dead", rule => { DeadAtStart(rule); Deaths("dead"); });
            Run("edie", _ => { Deaths("edie"); Bodies(); });
            Run("item", Items);
            Run("chg", Charges);
            Run("loot", Loot);
            Run("gold", r => Balance("gold", 0, "gold", r));
            Run("plat", r => Balance("plat", 1, "platinum", r));
            Run("run", RunNumbers);
            Run("slow", SlowMotion);
            Run("min", _ => Appearances("min", r => "", r => r.F[0]));
            Run("prj", _ => Appearances("prj", r => r.F[0], r => r.F[1]));
            Run("atk", rule => { ArrowsOffTheirLine(rule); AttackPlaces("atk", rule); AttacksMissing("atk", rule, _rules["prj"].WithinMs); });
            Run("warn", rule => { AttackPlaces("warn", rule); AttacksMissing("warn", rule, rule.WithinMs); });
            Run("cos", Effects);
            Run("mus", Music);
            Run("snd", Sounds);
            Run("snd", _ => RoundStarts());
            Run("snd", BeadsTooFarApart);
            Run("stay", SoundsThatStay);
            Run("lit", EffectsThatGoOn);
            Run("min", _ => Places("min", 1, r => r.F[0]));
            Run("prj", _ => Places("prj", 2, r => r.F[0] + " " + r.F[1]));
            Run("cos", _ => { Places("cos", 1, r => r.F[0]); EffectLooks(); HowMany("cos"); });
            Run("snd", _ => { Places("snd", 1, r => Recording.SoundFamily(r.F[0])); HowTheyLasted(); WhereShotsEnded(); WavePieces(); LancerWaves(); SeriesInOrder(); HowTheySounded(); HowMany("snd"); });
            Run("feel", r =>
            {
                foreach (var game in new[] { _host, _guest }) { FrameRate(game, r); LongFrames(game); ShortStalls(game); Unwritten(game); Garbage(game); }
                SilentLine();
            });
            Holes();
            OwedAfterStandstill();
            // What stays does not pass with a long frame, so it is told beside its line.
            foreach (var (what, until) in Refused.Stayed)
                Report(what.Kind, what.T, $"{Wizard(RefusedCasts.OwnerOf(what))}: {RefusedCasts.NameOf(what)} of a refused cast was not taken back, it was there until {Clock(until)}");

            // At the same moment the earlier kind in the list is closer to the cause.
            Mismatches = Mismatches.OrderBy(m => m.T).ThenBy(m => Array.IndexOf(Kinds, m.Kind)).ToList();
            foreach (string kind in Kinds)
                Tallies.Add(new Tally
                {
                    Kind = kind,
                    Compared = rules[kind].Compare,
                    Host = Count(host, kind),
                    Guest = Count(guest, kind),
                    Mismatches = Mismatches.Count(m => m.Kind == kind),
                });
            Pace.Stop();
        }

        internal readonly Pace Pace = new Pace();

        internal string Sentence(Mismatch m) => $"At {Clock(m.T)} {m.Text}{MomentOf(m.T)}";

        // The scenario moments names each of its cells as it begins (kind "apart", key "moment").
        private string MomentOf(long t)
        {
            var cell = _host.InOrder("apart").LastOrDefault(r => r.Key == "moment" && r.T <= t);
            return cell == null || cell.F.Length < 3 ? "" : $" [moment {cell.F[2]}]";
        }

        private string Clock(long t) => Words.Sec(t - _host.First);

        private int Count(Recording r, string kind) =>
            r.Of(kind == "plat" ? "gold" : kind).Count(x => x.T >= Time.Start && x.T <= Time.End);

        private void Run(string kind, Action<Rule> compare)
        {
            if (_rules[kind].Compare) Pace.Time(kind, () => compare(_rules[kind]));
        }

        private void Report(string kind, long t, string text)
        {
            if ((kind == "est" || kind == "pic" && text.StartsWith("enemy ", StringComparison.Ordinal)) && (WhileNewsIsHeld(t, text) || WhileTheShotWasLate(t, text))) HeldBackByTheTest.Add(t);
            else Mismatches.Add(new Mismatch { T = t, Kind = kind, Text = text + CloseToAStepApart(t) });
        }

        // The tests say what they make differ on one screen where none of the rules here knows of it (kind "apart", "step"). That names the last such step, and excuses only what the step says by name (SaidByTheStep.cs).
        private string CloseToAStepApart(long t)
        {
            const int AfterMs = 5000, BeforeMs = 1000; // what is judged over a while is told from its beginning
            var said = _host.Of("apart").Concat(_guest.Of("apart")).Where(r => r.Key == "step" && r.F.Length > 2 && r.F[1] == "1" && t - r.T is >= -BeforeMs and <= AfterMs).OrderBy(r => Math.Abs(t - r.T)).FirstOrDefault();
            return said == null ? "" : $" [the test set slot {said.F[0]}'s screen apart at {Words.Sec(said.T - _host.First)}: {said.F[2]}]";
        }

        // A frame in which nothing moved explains what came late or never (LostInAStall, OverInAStall, StoodStill, InTime), so it is judged itself.
        // Limits from 86 recordings with causes and 1898 in all, 2026-12-27 10:00 to 17:28:
        //   the mod's stages ran at most 118 ms in any of 975 long frames in play (a garbage collection falls into one of them);
        //   all but 21 of the 4524 recordings had two such frames in play or fewer.
        internal const int MostModMs = 150, MostStalls = 2;
        // What the mod's stages may work in any one picture, long or not: a computer with nothing else to do stands still for as long. Of 859 frames of 2026-12-30 with this
        // number and 40 ms or more by the clock two had 125 and 109, fifteen relics put on at once (package LONGSTAGE), and no other more than 62.
        internal const int MostModWorkMs = 100;
        // Whoever did the work, the game or a patch of ours inside it: nobody can play through that. Of 220 long frames with causes of 2026-12-27
        // only the two of a test that killed 43 blobs at once (2609 and 1797 ms) had more than 600.
        internal const int MostWorkMs = 1000;
        /// <summary>What does not fail the run and must not go unseen either.</summary>
        internal readonly List<string> Warnings = new List<string>();

        private void LongFrames(Recording r)
        {
            foreach (var one in r.WorkOfTheMod(MostModWorkMs))
                if (Time.Steady((one.From + one.To) / 2, (one.To - one.From) / 2)
                    && !By((one.From, one.To), r.Of("run").Any(b => b.Key == "bossRush" && b.F.Length > 0 && b.F[0] == "1" && b.T >= one.From && b.T - one.To <= 100), "TheGameOpensThePortalOfTheBossRush"))
                    Report("feel", one.To, $"the {r.Role}'s mod worked for {one.Worked:0} ms in one picture, most in the stage {one.Most} (limit {MostModWorkMs})");
            // Behind the loading screen nobody plays.
            var stalls = r.Stalls.FindAll(s => Time.Steady((s.From + s.To) / 2, (s.To - s.From) / 2));
            int unexplained = 0;
            foreach (var s in stalls)
            {
                if (r.WorkIn(s) is not { } work)
                {
                    unexplained++;
                    continue;
                }
                if (work.Mod >= MostModMs && !By(s, work.Mod - work.Collected < MostModMs, "CollectedInAStageOfTheMod")
                    && !By(s, work.Mod - work.Collected - work.Ready < MostModMs, "NoProcessorForAStageOfTheMod")
                    // A test can let its game stand still inside a stage of the mod: last-shots does as the word of an enemy's shot is held (2026-12-30_15-42-24, 257 ms for 250 asked for).
                    && !By(s, MadeByTheTest(r, s), "NapOfTheTestInAStageOfTheMod"))
                    Report("feel", s.To, $"the {r.Role}'s game stood still for {s.To - s.From} ms, and the mod itself ran or waited for {work.Mod:0} ms of it (limit {MostModMs})");
                else if (work.Ran - work.Tests >= MostWorkMs)
                    Report("feel", s.To, $"the {r.Role}'s game stood still for {s.To - s.From} ms, because it worked for {work.Ran:0} ms (limit {MostWorkMs})");
                // The computer did not keep it waiting: the game did this, or a patch of ours inside it.
                else if (work.Ran >= Recording.LongStallMs)
                    Warnings.Add($"the {Who(r)} game stood still for {s.To - s.From} ms at {Words.Sec(s.From - _host.First)} because it worked for {work.Ran:0} ms");
            }
            // They excuse differences all the same (StoodStill), so somebody should know.
            if (unexplained > 0)
                Warnings.Add($"the {Who(r)} game stood still in {unexplained} long frame(s) in play without a recorded cause, so nobody judged them");
            if (stalls.Count > MostStalls)
                Warnings.Add($"the {Who(r)} game stood still {stalls.Count} times in play, {stalls.Sum(s => s.To - s.From)} ms in all (more than {MostStalls} is unusual)");
        }

        // Many rules leave out what one frame of over 50 ms explains, and no more than it does. In a game that has such frames all the time they
        // apply all the time, and then a comparison says little.
        internal const double MostInLongFrames = 0.1;

        /// <summary>For each game: how many frames of over 50 ms, how long in all, and which part of the time compared.</summary>
        internal readonly List<(string Who, int Frames, double Ms, double Part)> OverLongFrames = new List<(string, int, double, double)>();

        private void ShortStalls(Recording r)
        {
            var frames = Between(r.Feel("hitchMs"), Time.Start, Time.End).ToList();
            if (frames.Count == 0) return;
            double ms = frames.Sum(f => f.Num(1)), part = ms / Math.Max(1, Time.End - Time.Start);
            OverLongFrames.Add((Who(r), frames.Count, ms, part));
            if (part > MostInLongFrames)
                Warnings.Add($"the {Who(r)} game spent {part:P0} of the time in frames of over 50 ms: the rules for a long frame apply nearly always, so this comparison says little");
        }

        // A recorder that stopped writing one of these would leave a rule without anything to judge, and nobody would notice.
        private void Unwritten(Recording r)
        {
            if (r.Of("pic").Exists(p => p.F.Length <= LeftField)) Warnings.Add($"the {Who(r)} recording does not say how long a picture was mirrored: left and right were not judged where they are not known");
            if (r.Of("turn").Count == 0 && r.Of("atk").Count + r.Of("prj").Count > 0) Warnings.Add($"the {Who(r)} recording has no \"turn\": no direction or size of a shot or strike was judged");
            if (r == _guest && Refused.Casts > 0 && r.Of("went").Count == 0) Warnings.Add($"the {Who(r)} recording has no \"went\": whether what the refused casts had made went away was not judged");
        }

        // The guest's game ran and nothing came from the host. What is late or bunched up then is the line's. Only a whole break of the
        // line excuses something, and only what could not come before it was over: see DueAfterABreak.
        private void SilentLine()
        {
            var silent = _guest.Feel("lineSilentMs").FindAll(r => r.Num(1) - _host.StoodStill(r.T - (long)r.Num(1), r.T) >= SilentMs && Time.Steady(r.T, 0));
            if (silent.Count > 0)
                Warnings.Add($"nothing came from the host to the {Who(_guest)} game for up to {silent.Max(r => r.Num(1)):0} ms, {silent.Count} time(s): "
                    + string.Join(", ", silent.Take(8).Select(r => Words.Sec(r.T - _host.First))) + ". Differences at these moments come from the line or the busy computer");
        }
        internal const int SilentMs = 100; // the host sends 60 times a second

        // All of it passed while nothing came from the host to the guest's game, and the host did not stand still: the next news is the newest, so what
        // was over by then never got there.
        private bool NothingCameFrom(long from, long to) => _guest.Feel("lineSilentMs").Exists(f => f.Num(1) - _host.StoodStill(f.T - (long)f.Num(1), f.T) >= SilentMs && f.T - (long)f.Num(1) <= from && f.T >= to);

        // A friend's cast that death ended within such a silence, before it had made anything (versus-match-lightning 2026-12-28_14-23-00, 106.9 s: 82 ms
        // of Earth Axe in 135 ms without news). No blow goes unseen: there was none.
        private bool GoneBeforeAnythingCame(List<Rec> host, Rec step)
        {
            int i = IndexIn(host, step);
            if (i < 0 || i + 1 == host.Count || step.Key == _guest.Slot || step.F[0] is "Hurt" or "Frozen" or "Dead" || host[i + 1].F[0] != "Dead") return false;
            long over = host[i + 1].T;
            return NothingCameFrom(step.T, over) && !_host.Of("atk").Exists(a => a.F[0] == "w" + step.Key && a.T >= step.T && a.T <= over);
        }

        // A second or more in which a screen showed nothing new. Everything that happened then differs, and says fifty times what one line says once
        // (playthrough-air 2026-12-28_08-49-00, 102.4 s: 45 rows for one frame of 2362 ms). The run fails as before, with that one line; --all lists the rest.
        private const int HoleMs = 1000, JustBeforeMs = 100, CatchesUpMs = 500; // the last of those 45 came 0.3 s after the end of that frame
        internal readonly List<Mismatch> InHoles = new List<Mismatch>();
        // What passes. The rest (health in numbers, money, loot, relics, the dead, the numbers of the run) comes after such a frame all the same, and one that
        // does not is a fault of its own.
        private static readonly string[] Passing = { "ene", "wiz", "move", "est", "wst", "hp", "sign", "pic", "min", "prj", "atk", "warn", "cos", "snd", "stay", "lit" };

        private void Holes()
        {
            if (!_rules["feel"].Compare) return;
            foreach (var game in new[] { _host, _guest })
                foreach (var s in game.Stalls.FindAll(s => s.To - s.From >= HoleMs && PlayedIn(s)))
                    OneLineFor(s, (MadeByTheTest(game, s) ? TheTestsOwn : "") + $"the {Who(game)} game stood still for {s.To - s.From} ms, until {Clock(s.To)}" + (game.CauseOf(s.To) is { Length: > 0 } cause ? $" ({cause})" : ""), false);
            // For a line that was gone DueAfterABreak lets off what it held up. What is left then has a line of its own.
            foreach (var h in NewsThatWaited())
                OneLineFor(h, $"the {Who(_guest)} game showed nothing new of any enemy for {h.To - h.From} ms, until {Clock(h.To)}, though it ran and the host's messages came: they waited in the mod", true);
        }

        private const string TheTestsOwn = "the test wanted it: ";

        // The test lets a game stand still, and says so in that game's own recording as it begins (kind "apart", "nap": for how long). Only if that explains the whole frame but for
        // what a frame takes anyway; 1500 ms asked for took 1504 to 1509 (moments-4 2026-12-29_01-30-53 and 01-40-28).
        private static bool MadeByTheTest(Recording game, (long From, long To) s)
        {
            const int BesidesMs = 100, ClockMs = 20;
            double asked = Between(game.InOrder("apart"), s.From - ClockMs, s.To).Where(r => r.Key == "nap" && r.F[0] == (game.Role == "host" ? "0" : game.Slot)).Sum(r => r.Num(1));
            return asked > 0 && s.To - s.From - asked is >= -ClockMs and <= BesidesMs;
        }

        private bool PlayedIn((long From, long To) s) => Time.Steady((s.From + s.To) / 2, (s.To - s.From) / 2);

        // always: also if nothing differs.
        private void OneLineFor((long From, long To) hole, string what, bool always)
        {
            var its = Mismatches.FindAll(m => Passing.Contains(m.Kind) && m.T >= hole.From - JustBeforeMs && m.T <= hole.To + CatchesUpMs);
            if (its.Count == 0 && !always)
            {
                Warnings.Add($"{what}, from {Clock(hole.From)} on. Nothing differs because of it");
                return;
            }
            InHoles.AddRange(its);
            Mismatches.RemoveAll(its.Contains);
            // Not judged, but told: what differs around it comes of it on every computer, and the test looks itself how the screens are afterwards.
            bool wanted = what.StartsWith(TheTestsOwn, StringComparison.Ordinal);
            string kinds = string.Join(", ", its.GroupBy(m => m.Kind).OrderBy(k => Array.IndexOf(Kinds, k.Key)).Select(k => $"{k.Key} {k.Count()}"));
            void Tell(string text)
            {
                if (wanted) Warnings.Add($"{text}, from {Clock(hole.From)} on");
                else Report("feel", hole.From, text);
            }
            Tell(what + (its.Count > 0 ? $". {its.Count} difference(s) from then until {CatchesUpMs / 1000.0:0.0} s after are left out here: {kinds}" : ""));
        }

        // The guest's game ran, the line was not silent, the host's enemies moved, and no enemy did here. In 500 runs of 2026-12-28 there was none:
        // each of the 19 such gaps from 0.7 s on lay in long frames.
        private List<(long From, long To)> NewsThatWaited()
        {
            const int AtLeastASecond = 10, OnTheWayMs = 150;
            var all = new List<(long From, long To)>();
            var here = Of(_guest, "ene").Select(r => r.T).OrderBy(t => t).ToList();
            var there = Of(_host, "ene").Select(r => r.T).OrderBy(t => t).ToList();
            var held = _guest.Of("apart").FindAll(r => r.Key == "news");
            for (int i = 1; i < here.Count; i++)
            {
                var gap = (From: here[i - 1], To: here[i]);
                long ms = gap.To - gap.From;
                if (ms < HoleMs || !PlayedIn(gap) || held.Exists(r => r.T >= gap.From - HoleMs && r.T <= gap.To + HoleMs)) continue;
                double stood = _guest.Feel("hitchMs").Where(r => r.T > gap.From && r.T - r.Num(1) < gap.To).Sum(r => r.Num(1));
                double silent = _guest.Feel("lineSilentMs").Where(r => r.T > gap.From && r.T <= gap.To + SilentMs).Sum(r => r.Num(1));
                if (ms - stood - silent - _host.StoodStill(gap.From, gap.To) < HoleMs) continue;
                if (there.Count(t => t > gap.From + OnTheWayMs && t < gap.To - OnTheWayMs) >= ms * AtLeastASecond / 1000) all.Add(gap);
            }
            return all;
        }

        // The line was gone. What the host did in that time the guest can only show when it is back, and is late no longer than that.
        // (versus-result 2026-12-28_02-39-19, 42.7 to 45.7 s: a draw, its slow motion and the end of the fight.) What the host does afterwards is due as ever.
        private const int BreakMs = 1000; // a few lost messages in a row are none: 0.7 s is the longest seen at a loss of 5 %
        private readonly Lazy<List<(long From, long To)>> _breaks;

        private List<(long From, long To)> Breaks() => _guest.Of("feel")
            .FindAll(r => r.F[0] == "lineSilentMs" && r.Num(1) - _host.StoodStill(r.T - (long)r.Num(1), r.T) >= BreakMs)
            .ConvertAll(r => (r.T - (long)r.Num(1) - SilentMs, r.T)); // what was just on its way is lost too

        private long DueAfterABreak(long hostDid) => _breaks.Value.Where(b => hostDid >= b.From && hostDid <= b.To).Select(b => b.To).Append(hostDid).Max();

        private static string Who(Recording r) => r.Role == "host" ? "host's" : $"guest's (slot {r.Slot})";

        // The limit is for a game that runs at this rate or freely. One that the test holds at fewer frames (-TargetFps 144,30) may
        // fall to the same share of those, and no further.
        private const double UsualFps = 60;

        // Not a difference between the screens: both can slow down together, and then differences follow.
        private void FrameRate(Recording r, Rule rule)
        {
            var frames = Of(r, "feel").Where(x => x.F[0] == "frameMs" && x.T >= Time.Start && x.T <= Time.End).ToList();
            int first = 0, slow = 0; // slow: how many from first to last are above the limit
            double limit = rule.FrameMs * UsualFps / Math.Min(UsualFps, r.HeldFps ?? UsualFps);
            Mismatch? excused = null; // a stretch that the computer explains hides no later one that it does not
            bool Slow(int i) => frames[i].Num(1) > limit;
            for (int last = 0; last < frames.Count; last++)
            {
                // Loading is not recorded: what comes after it is a new stretch.
                if (last > 0 && frames[last].T - frames[last - 1].T > frames[last].Num(1) + 1000) (first, slow) = (last, 0);
                if (Slow(last)) slow++;
                while (frames[last].T - frames[first].T > rule.WithinMs)
                    if (Slow(first++)) slow--;
                if (frames[last].T - frames[first].T < rule.WithinMs * 0.9) continue;
                if (slow < (last - first + 2) / 2) continue; // the middle one is not slow
                var window = frames.GetRange(first, last - first + 1).Select(x => x.Num(1)).OrderBy(ms => ms).ToList();
                double middle = window[window.Count / 2];
                if (middle <= limit) continue;
                string? full = ComputerWasFull(r, frames[first].T, frames[last].T);
                var one = new Mismatch
                {
                    T = frames[first].T, Kind = "feel", Computer = full != null,
                    Text = $"the {r.Role}'s game ran at {1000 / middle:0} frames per second for {Words.Sec(rule.WithinMs)} (limit {1000 / limit:0}{(limit > rule.FrameMs ? $", held at {r.HeldFps:0}" : "")})"
                        + WhySlow(r, frames[first].T, frames[last].T) + full + CloseToAStepApart(frames[first].T)
                };
                if (full == null)
                {
                    Mismatches.Add(one);
                    return;
                }
                excused ??= one;
                (first, slow) = (last + 1, 0);
            }
            if (excused != null) Mismatches.Add(excused);
        }

        // Whose fault few frames are: of the test, of the mod or of the computer. For lack of these words five tests that searched the scene in
        // every frame were taken for victims of a busy computer and put off (run-restore 2026-12-28_13-52-24: 682 ms a second).
        private const double MuchMs = 150; // of each second, as HarnessCost.Limit

        private string WhySlow(Recording r, long from, long to)
        {
            // One is written every 10 s, for the 10 s before it: the one that shares the most with this stretch.
            long Shared(Rec x) => Math.Min(to, x.T) - Math.Max(from, x.T - EveryMs);
            string why = "";
            var spent = r.Of("feel").Where(x => x.F[0] == "modMsPerSec" && x.F.Length > 2 && Shared(x) > 0).OrderByDescending(Shared).FirstOrDefault();
            if (spent != null)
            {
                double test = OfTheTest(spent), mod = OfTheMod(spent);
                if (test >= MuchMs) why = $": the test's own script took {test:0} ms of each second";
                else if (mod >= MuchMs) why = $": the mod took {mod:0} ms of each second ({spent.F[2]})";
            }
            var other = r == _host ? _guest : _host;
            var its = other.Of("feel").Where(x => x.F[0] == "frameMs" && x.T >= from && x.T <= to).Select(x => x.Num(1)).OrderBy(ms => ms).ToList();
            return why + (its.Count == 0 ? "" : $". The {other.Role}'s ran at {1000 / its[its.Count / 2]:0} meanwhile");
        }

        private static List<Rec> Of(Recording r, string kind) => r.InOrder(kind);

        // ---- the numbers over a hit -----------------------------------------------------------------

        private static (string, string, string) Look(Rec r) => (r.F[0], r.F[1], r.F[2]);
        private static string Said(Rec r) => (r.F[0] == "-1" ? "\"Guard\"" : r.F[0]) + (r.F[1] == "1" ? " (critical)" : "");

        // They pass in half a second, so only what both could show counts. One of the same look at the other side for each.
        private void HitNumbers(Rule rule)
        {
            foreach (var target in Groups("dmg"))
            {
                var (host, guest) = Unpaired(target.Host, target.Guest, Look, rule.WithinMs);
                // One that was due while the other game stood still in one long frame can only come after it. It still has to come, and the same one.
                (host, guest) = Unpaired(host, guest, Look, rule.WithinMs, r => DueAfterStall(r, _guest), r => DueAfterStall(r, _host));
                host.RemoveAll(r => !Time.Steady(r.T, rule.WithinMs));
                guest.RemoveAll(r => !Time.Steady(r.T, rule.WithinMs));
                foreach (var (h, g) in Pairing.InOrder(host, guest, r => r.T, rule.WithinMs))
                {
                    host.Remove(h);
                    guest.Remove(g);
                    Report("dmg", g.T, $"{Entity(g.Key, g.T)}: guest shows the number {Said(g)} over a hit, the host {Said(h)}"
                        + (Said(g) == Said(h) ? " in another color" : ""));
                }
                foreach (var g in guest) Report("dmg", g.T, $"{Entity(g.Key, g.T)}: guest shows the number {Said(g)} over a hit, the host shows none");
                foreach (var h in host) Report("dmg", h.T, $"{Entity(h.Key, h.T)}: the host shows the number {Said(h)} over a hit, the guest none");
            }
        }

        private void HitsOfTheGuest(Rule rule)
        {
            foreach (bool own in new[] { true, false })
            {
                var sum = new OwnNumbers { Whose = own ? "own hits" : "hits of others" };
                foreach (var hits in Groups("hit", r => r.Key + " " + r.F[2]))
                {
                    if (own != hits.Key.EndsWith(" w" + _guest.Slot)) continue;
                    // On a guest a wizard is hit only by the guest's own.
                    if (!own && hits.Key.StartsWith('w')) continue;
                    bool Judged(Rec r) => Time.Steady(r.T, rule.WithinMs);
                    sum.Guest += hits.Guest.Count(Judged);
                    sum.Host += hits.Host.Count(Judged);
                    var (host, guest) = Unpaired(hits.Host, hits.Guest, r => (r.F[0], r.F[1], ""), rule.WithinMs);
                    host.RemoveAll(r => !Judged(r));
                    guest.RemoveAll(r => !Judged(r));
                    var others = Pairing.InOrder(host, guest, r => r.T, rule.WithinMs);
                    sum.OtherAmount += others.Count;
                    sum.OtherCritical += others.Count(p => p.Host.F[1] != p.Guest.F[1]);
                    sum.NeverCounted += guest.Count - others.Count;
                    sum.NotSeen += host.Count - others.Count;
                }
                if (sum.Guest + sum.Host > 0) NumbersNotShown.Add(sum);
            }
            PromisesNotKept(rule);
        }

        // What is left on each side when those that look the same have found each other.
        // hostDue, guestDue: from when on the other side can show it, if not from its own time on.
        private static (List<Rec> Host, List<Rec> Guest) Unpaired(List<Rec> host, List<Rec> guest, Func<Rec, (string, string, string)> look, long within,
                                                                  Func<Rec, long>? hostDue = null, Func<Rec, long>? guestDue = null)
        {
            var due = host.Select(r => (Rec: r, T: hostDue?.Invoke(r) ?? r.T)).Concat(guest.Select(r => (Rec: r, T: guestDue?.Invoke(r) ?? r.T)))
                .ToDictionary(x => x.Rec, x => x.T);
            var paired = new HashSet<Rec>();
            var there = guest.ToLookup(look);
            foreach (var same in host.GroupBy(look))
                foreach (var (h, g) in Pairing.InOrder(same.ToList(), there[same.Key].ToList(), r => due[r], within))
                {
                    paired.Add(h);
                    paired.Add(g);
                }
            return (host.Where(r => !paired.Contains(r)).ToList(), guest.Where(r => !paired.Contains(r)).ToList());
        }

        // The end of the long frame of that game in which this fell, or its own time. Also of one that began while the news of it was on the way: the host showed a
        // number 29 ms before the guest's frame of 1508 ms (moments-3 2026-12-29_12-29-25, 299.8 s). It is asked only for what has no partner without that.
        private static long DueAfterStall(Rec r, Recording other)
        {
            int i = other.Stalls.FindIndex(s => r.T >= s.From - JustBeforeMs && r.T < s.To);
            return i < 0 ? r.T : other.Stalls[i].To;
        }

        // ---- names --------------------------------------------------------------------------------

        private string Entity(string entKey, long t)
        {
            if (entKey.StartsWith('w')) return Wizard(entKey.Substring(1));
            return entKey.StartsWith('e') ? Enemy(entKey.Substring(1), t) : entKey;
        }

        private static string Wizard(string slot) => $"wizard in slot {slot}";

        private string Enemy(string id, long t)
        {
            var spawn = _hostSpawns[id].LastOrDefault(r => r.T <= t) ?? _hostSpawns[id].FirstOrDefault()
                        ?? _guestSpawns[id].FirstOrDefault();
            return spawn == null ? $"enemy {id}" : $"enemy {id} ({spawn.F[0]})";
        }

        // ---- enemies: ids start again on every floor, so one id is several enemies ("lives") -------

        private sealed class Life
        {
            public string Id = "", Prefab = "";
            public int Floor;
            public bool Seen;                       // false: was already there when the recording began
            public long From, To;                   // spawn, last record
            public long? Died;
            public long Shown = long.MinValue;      // first position
            public readonly List<Rec> States = new List<Rec>(), Hp = new List<Rec>(), Numbers = new List<Rec>(), Signs = new List<Rec>();
        }

        private List<Life> LivesOf(Recording r)
        {
            var all = new List<Life>();
            var current = new Dictionary<string, Life>();
            foreach (var x in r.Records)
            {
                string? id = x.Kind is "esp" or "est" or "ene" or "edie" ? x.Key
                           : x.Kind is "hp" or "num" or "sign" && x.Key.StartsWith('e') ? x.Key.Substring(1) : null;
                if (id == null) continue;
                if (x.Kind == "esp" || !current.TryGetValue(id, out var life))
                {
                    life = new Life { Id = id, Floor = Time.Floor(r == _host, x.T), From = x.T, Seen = x.Kind == "esp", Prefab = x.Kind == "esp" ? x.F[0] : "" };
                    current[id] = life;
                    all.Add(life);
                }
                life.To = Math.Max(life.To, x.T);
                if (x.Kind == "ene" && life.Shown == long.MinValue) life.Shown = x.T;
                if (x.Kind == "est") life.States.Add(x);
                if (x.Kind == "hp") life.Hp.Add(x);
                if (x.Kind == "num") life.Numbers.Add(x);
                if (x.Kind == "sign") life.Signs.Add(x);
                if (x.Kind == "edie") life.Died = x.T;
            }
            return all;
        }

        private List<(Life?, Life?)> PairLives()
        {
            int within = _rules["esp"].WithinMs;
            var guests = LivesOf(_guest).GroupBy(l => (l.Floor, l.Id)).ToDictionary(g => g.Key, g => new Queue<Life>(g));
            var pairs = new List<(Life?, Life?)>();
            foreach (var h in LivesOf(_host))
            {
                Life? match = null;
                if (guests.TryGetValue((h.Floor, h.Id), out var queue))
                {
                    var (lo, hi) = Time.Reach(h.From, within);
                    bool AtStart(Life l) => Time.JudgesStateAtStart && l.From <= Time.Start && l.To >= Time.Start;
                    bool Same(Life g) => (AtStart(h) && AtStart(g))
                        || (h.Seen && g.Seen ? g.From >= lo && g.From <= hi : g.From <= h.To && g.To >= h.From);
                    while (queue.Count > 0 && !Same(queue.Peek()) && queue.Peek().From < lo) pairs.Add((null, queue.Dequeue()));
                    if (queue.Count > 0 && Same(queue.Peek())) match = queue.Dequeue();
                }
                pairs.Add((h, match));
            }
            foreach (var queue in guests.Values) pairs.AddRange(queue.Select(g => ((Life?)null, (Life?)g)));
            return pairs;
        }

        private void Spawns(Rule rule)
        {
            foreach (var (h, g) in _lives)
            {
                var one = (h ?? g)!;
                var reach = Time.Reach(one.From, rule.WithinMs);
                if (h != null && g != null)
                {
                    if (h.Seen && g.Seen && h.Prefab != g.Prefab && h.From <= Time.End
                        && (Time.JudgesStateAtStart ? h.To : h.From) >= Time.Start)
                        Report("esp", Math.Max(h.From, Time.Start), $"enemy {h.Id}: host spawned {h.Prefab}, guest spawned {g.Prefab}");
                    continue;
                }
                // It may have lived and died while the other copy was loading.
                bool missedWhileLoading = reach.Hi > one.From + rule.WithinMs && one.Died <= reach.Hi;
                bool neverThere = !Time.WasBuilt(onHost: h == null, one.Floor);
                if (!one.Seen || missedWhileLoading || neverThere || !Time.Covers(reach)) continue;
                if (By(one, MadeAsItsLevelEnded(h != null ? _host : _guest, one))) continue;
                Report("esp", one.From, h != null
                    ? $"enemy {h.Id} ({h.Prefab}) appeared on the host, guest never spawned it within {Words.Sec(rule.WithinMs)}"
                    : $"enemy {g!.Id} ({g.Prefab}) appeared on the guest, host never spawned it within {Words.Sec(rule.WithinMs)}");
            }
        }

        // Made on one screen in the moment before that screen loaded another level, and gone with its floor: the word for the other one comes together with
        // the word to load, and nobody can have seen it for longer than that. The last boss made five orbs of light 0.23 s before attack-meets-2 left his
        // room (2026-12-29_01-03-09, 349.5 s). One that is made as a level begins is judged.
        // Nobody sees anything from the moment on in which the screen goes dark for that. How long the loading itself takes until the next level is there says nothing: a super blob
        // fell to pieces 9 ms before the dark, and the next level came 309 ms later on a full computer (attack-meets-3 2026-12-30_21-14-14, 26.8 s).
        private bool MadeAsItsLevelEnded(Recording game, Life one)
        {
            if (game.InOrder("scene").Find(s => s.T >= one.From) is not { } next || one.To > next.T) return false;
            var dark = (game == _host ? _coveredHost : _coveredGuest).Value.Where(c => c.From >= one.From && c.From <= next.T && c.From + c.Ms >= next.T).Select(c => c.From);
            return dark.Append(next.T).Min() - one.From <= _rules["room"].IgnoreAroundMs;
        }

        // ---- positions ----------------------------------------------------------------------------

        private const int LongestSampleGapMs = 500;     // no straight line is drawn across a longer gap

        private void Positions(string kind, Rule rule)
        {
            var host = _host.ByKey(kind);
            var guest = _guest.ByKey(kind);
            string Who(string key, long t) => kind == "wiz" ? Wizard(key) : Enemy(key, t);
            var none = new List<Rec>();

            foreach (string key in host.Keys.Union(guest.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                var hs = host.GetValueOrDefault(key, none);
                var gs = guest.GetValueOrDefault(key, none);
                Absent(hs, gs, _guest, t => $"{Who(key, t)}: host shows it, guest does not");
                Absent(gs, hs, _host, t => $"{Who(key, t)}: guest shows it, host does not");

                bool own = kind == "wiz" && key == _guest.Slot;
                if (kind == "wiz") hs = WithPuts(WithBlows(hs, key), key);
                double limit = own ? rule.OwnDistance : rule.Distance;
                var ahead = new List<(Rec At, double Off)>();
                foreach (var g in gs)
                {
                    if (!Time.Steady(g.T, rule.WithinMs) || NearChange(g.T)) continue;
                    // Just after a frame in which nothing moved, the guest's enemy goes on from where it stood, and is as far behind as that
                    // frame was long. What is left of the limit counts from the end of the frame.
                    // The same for every wizard, the guest's own too: a blow that came in that frame showed only after it (soak-versus-4p 2026-12-29_22-02-09, 779.3 s: 683 ms,
                    // 5.2 units, over 0.2 s later). A picture that is drawn in the frame itself is as old as the frame is by then. One that is where the host's never was stays a difference.
                    long stood = kind == "ene" ? _guest.Stalls.Where(s => s.To <= g.T && _guest.ShownSince(s, g.T, rule.WithinMs) < rule.WithinMs).Select(s => s.To - s.From).LastOrDefault()
                        : kind == "wiz" ? StoodStillInALongFrame(gs, g.T, rule.WithinMs) : 0;
                    double d = DistanceToPath(hs, g, rule.WithinMs, rule.WithinMs + stood, limit);
                    if (d <= limit || double.IsPositiveInfinity(d)) { RanAhead(); continue; }
                    if (kind == "ene" && (By(g, StandsWhereItSpawned(g, limit, rule.WithinMs, rule.WithinMs + stood)) || StandsWhereTheNewsLeftIt(hs, g, limit))) continue;
                    if (kind == "ene" && By(g, RanOnThroughALongFrame(hs, g))) continue;
                    if (kind == "ene" && By(g, OnTheWayOfTheHostsBody(hs, g, limit))) continue;
                    if (kind == "ene" && By(g, StoodAsTimeSlowedDown(hs, gs, g))) continue;
                    if (kind == "ene" && By(g, OnTheHostsDashBetweenTwoSamples(hs, g, rule.WithinMs))) continue;
                    if (kind == "wiz" && By(g, HiddenInADrop(key, g.T, g.T))) continue;
                    if (kind == "wiz" && !own && By(g, d <= rule.Distance + UnitsPerMs * LostInAFreeze(g.T, rule.WithinMs), "LostInAFreeze")) continue;
                    if (kind == "wiz" && !own && (By(g, DashedOnInALongFrame(g, d - limit)) || By(g, CopyDashedOnUntilTheFallWasTold(g, d - limit)) || By(g, DashedBeforeTheHeldBlow(key, g, d - limit)) || By(g, DashedOnUntilTheNews(g, d - limit)))) continue;
                    if (kind == "wiz" && !own && By(g, HostsStrokeSaysTheSame(key, g))) continue;
                    if (kind == "wiz" && !own && By(g, LeaptAsTimeSlowedDown(hs, gs, g, d))) continue;
                    if (kind == "wiz" && !own && By(g, SlippedPastWhatHoldsTheHosts(hs, gs, g, d))) continue;
                    if (kind == "wiz" && !own && By(g, RanOnUntilTheNewsOfTheStop(g, d - limit))) continue;
                    if (kind == "wiz" && !own && By(g, RanOnWhileTheHostsStood(hs, gs, g, d - limit, limit))) continue;
                    if (kind == "wiz" && !own && By(g, RanOnUntilItsCastWasTold(hs, gs, g, d, limit))) continue;
                    if (own && By(g, PutThereByTheTest(key, g, limit))) continue;
                    if (own && By(g, FallsLonger(key, g.T) is double longer && DistanceToPath(hs, g, rule.WithinMs, rule.WithinMs + (long)longer) <= limit, "FallsLonger")) continue;
                    if (own && By(g, StandsWhereTheOwnDashEnded(g))) continue;
                    if (own && By(g, OnTheWayOfALeapThatTheBlowMet(g, limit))) continue;
                    if (own && By(g, AheadOnTheFlightBack(key, g))) continue;
                    if (own && By(g, OwnDashUntilTheFallWasTold(g))) continue;
                    if (kind == "wiz" && By(g, LeaptOnUntilTheDeathWasTold(g, d - limit))) continue;
                    if (own) ahead.Add((g, d));
                    else Off(g, d);
                }
                RanAhead();

                void Off(Rec g, double d) => Report(kind, g.T, string.Format(CultureInfo.InvariantCulture,
                    "{0}: guest shows it at ({1}, {2}), {3:0.0} units from where the host had it within {4} (limit {5:0.0#})",
                    Who(key, g.T), g.F[0], g.F[1], d, Words.Sec(rule.WithinMs), limit));

                // The guest's own wizard acts at once. When a blow stops the host's, it runs on until it hears of
                // that, and is put right a moment later: neither further nor longer than the round trip explains.
                // The same when the host's game stood still in one long frame: its wizard is behind by the time that was lost.
                void RanAhead()
                {
                    if (ahead.Count > 0)
                    {
                        double trip = RoundTrip(ahead[0].At.T);
                        double further = DashCutShort(ahead[0].At, rule.WithinMs + trip) ? DashUnitsPerMs * (trip + TwoFramesMs) : UnitsPerMs * trip;
                        further += UnitsPerMs * LostByHost(ahead[0].At.T, rule.WithinMs + trip);
                        double waited = WaitedToFall(ahead[0].At, rule.WithinMs);
                        further += DashUnitsPerMs * waited;
                        if (By(ahead[0].At, DashBegunBeforeTheSlowMotion(hs, ahead, limit)) || By(ahead[0].At, OwnDashIntoTheHeldBlow(key, ahead)))
                        {
                            ahead.Clear();
                            return;
                        }
                        if (ahead[^1].At.T - ahead[0].At.T > rule.WithinMs + trip + LostInAFreeze(ahead[0].At.T, rule.WithinMs + trip)
                            || ahead.Exists(a => a.Off > Math.Max(limit, rule.Distance + further)))
                            foreach (var (at, off) in ahead) Off(at, off);
                        else By(ahead[0].At, true, waited > 0 ? "WaitedToFall" : "RanAhead");
                    }
                    ahead.Clear();
                }
            }

            // One report for each stretch in which a copy does not show what the other shows.
            void Absent(List<Rec> shown, List<Rec> other, Recording game, Func<long, string> text)
            {
                bool reported = false;
                foreach (var s in shown)
                {
                    int i = FirstAtOrAfter(other, s.T - rule.AbsentMs);
                    bool absent = Time.Steady(s.T, rule.AbsentMs) && !NearChange(s.T)
                                  && (i == other.Count || other[i].T > s.T + rule.AbsentMs)
                                  && !By(s, StoodStill(game, other, i)) && !(kind == "ene" && (By(s, LivedBetweenSamples(s, onHost: game == _host)) || By(s, FlewOffFromAWizardPutElsewhere(s.Key, s.T))));
                    if (absent && !reported) Report(kind, s.T, text(s.T));
                    reported = absent;
                }
            }
        }

        // landing-press keeps the guest's wizard falling longer than the host's, so that it must find the way back by itself, and says for how much longer and
        // from when until when (kind "apart", "fall"; landing-press 2026-12-28_13-22-10, 27.9 s). It then flies back that much later: the same way, with the same picture.
        private double? FallsLonger(string wizard, long t)
        {
            const int LongestMs = 3000;
            var said = _guest.InOrder("apart").FindAll(r => r.Key == "fall" && r.F.Length > 2 && r.F[0] == wizard);
            int at = said.FindLastIndex(r => r.Num(2) == 1 && r.T <= t);
            return at >= 0 && at + 1 < said.Count && said[at + 1].Num(2) == 0 && t <= said[at + 1].T && said[at + 1].T - said[at].T <= LongestMs ? said[at].Num(1) : null;
        }

        // host-counts lets relics collect, go or come on the guest's screen alone, to see them put right, and says on the host from when until when, and which relic (kind "apart",
        // "relic"; 2026-12-29_15-16-01, 21.1 s). What the guest has at the end of that is judged. relic: null = maximum health and armour, which hang on them.
        private long RelicsKeptApart(string wizard, string? relic, long t)
        {
            const int LongestMs = 60000;
            var said = _host.InOrder("apart").FindAll(r => r.Key == "relic" && r.F.Length > 2 && Wizard(r.F[0]) == wizard);
            int at = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= t);
            return at >= 0 && at + 1 < said.Count && said[at + 1].Num(1) == 0 && t <= said[at + 1].T && said[at + 1].T - said[at].T <= LongestMs && (relic == null || said[at].F[2] == relic) ? said[at + 1].T : t;
        }

        // attack-meets puts the guest's own wizard on the other side of a barrier on that screen alone, and says so there (kind "apart", "wizard"): the host's word is to bring it
        // back (2026-12-29_12-01-23, 556.4 s: 3.4 units off, back after 0.12 s). Only where it was put, and no longer than the host's word may take.
        private bool PutThereByTheTest(string wizard, Rec g, double limit)
        {
            const int BackMs = 300, FrameMs = 20;
            return _guest.InOrder("apart").Exists(r => r.Key == "wizard" && r.F.Length > 5 && r.F[0] == wizard && g.T >= r.T - FrameMs && g.T <= r.T + BackMs
                && Math.Sqrt(Math.Pow(r.Num(4) - g.Num(0), 2) + Math.Pow(r.Num(5) - g.Num(1), 2)) <= limit);
        }

        // A blow throws a wizard back in the same frame, and the row of its place comes after that. Where it was struck is where it flashed: a dash
        // had come 0.4 units further than the rows say (relics-duel-10 2026-12-28_03-15-40, 68.2 s).
        private List<Rec> WithBlows(List<Rec> places, string wizard)
        {
            var struck = _host.Of("cos").Where(r => r.F[0] == "Flash.w" + wizard).ToList();
            if (struck.Count == 0 || places.Count == 0) return places;
            var all = new List<Rec>(places);
            foreach (var flash in struck) all.Insert(FirstAtOrAfter(all, flash.T), new Rec { T = flash.T, Kind = "wiz", Key = wizard, F = new[] { flash.F[1], flash.F[2] } });
            return all;
        }

        // A test puts a wizard elsewhere and says from where and to where (kind "apart"). The host drew two frames in 0.4 s then and took no sample of the old
        // place, where the guest had it until the moment before (playthrough-air 2026-12-28_10-42-22, 943.5 s).
        private List<Rec> WithPuts(List<Rec> places, string wizard)
        {
            var puts = _host.InOrder("apart").FindAll(r => r.Key == "wizard" && r.F.Length > 5 && r.F[0] == wizard);
            if (puts.Count == 0 || places.Count == 0) return places;
            var all = new List<Rec>(places);
            foreach (var put in puts)
                foreach (var (t, x) in new[] { (put.T - 1, 2), (put.T, 4) })
                    all.Insert(FirstAtOrAfter(all, t), new Rec { T = t, Kind = "wiz", Key = wizard, F = new[] { put.F[x], put.F[x + 1] } });
            return all;
        }

        // A dove that flies away is gone once its flight is over or a wizard is 18 units off. Each screen rolls how fast it flies and which way. A test put
        // the wizards just that far from one: on the guests it was gone at once, on the host it was half a step nearer and went 1.1 s later, again at
        // 18 units (playthrough-air 2026-12-28_11-33-23, 209.7 s). Or it flew towards them, and went when its flight was over (playthrough-loop
        // 2026-12-28_17-12-09, 524.9 s: 18.8 and 17.6 units off, and 1.9 s). Only as the wizard is put there, and that far from it on both screens in that moment.
        private bool FlewOffFromAWizardPutElsewhere(string id, long t)
        {
            const int AtOnceMs = 200, LaterMs = 3000;
            const double GoneAt = 18, Flown = 1.5; // since its last place
            foreach (var (h, g) in _lives)
            {
                if (h?.Died is not long there || g?.Died is not long here || h.Id != id || h.Prefab != "Dove" || g.Prefab != "Dove") continue;
                long first = Math.Min(there, here), last = Math.Max(there, here);
                if (t < first - SampleMs || t > last || last - first > LaterMs) continue;
                bool Flies(Life life) => life.States.LastOrDefault()?.F[0] == "Fly";
                Rec? hostAt = _host.InOrder("ene", id).LastOrDefault(r => r.T <= first), guestAt = _guest.InOrder("ene", id).LastOrDefault(r => r.T <= first);
                if (!Flies(h) || !Flies(g) || hostAt == null || guestAt == null) continue;
                bool Far(Rec at, Rec put) => Math.Abs(Math.Sqrt(Math.Pow(at.Num(0) - put.Num(4), 2) + Math.Pow(at.Num(1) - put.Num(5), 2)) - GoneAt) <= Flown;
                if (_host.InOrder("apart").Exists(p => p.Key == "wizard" && p.F.Length > 5 && Math.Abs(first - p.T) <= AtOnceMs && Far(hostAt, p) && Far(guestAt, p))) return true;
            }
            return false;
        }

        private const int SampleMs = 200; // places are recorded every 100 ms

        // The other game had this enemy too, from its appearance to its death, but both came between two samples of places: the host's
        // knight lived for 26 ms, the guest's for 60 (blow-owner 2026-12-27_17-32-13, 38.8 s).
        private bool LivedBetweenSamples(Rec shown, bool onHost) => _lives.Any(pair =>
        {
            var (there, here) = onHost ? (pair.Host, pair.Guest) : (pair.Guest, pair.Host);
            return there != null && here != null && here.Id == shown.Key && here.From <= shown.T && here.To >= shown.T
                && there.Seen && there.Shown == long.MinValue && there.Died - there.From <= SampleMs;
        });

        // Nothing was recorded between these two samples because that game drew a single frame in all the time: it showed the
        // same picture until then. Its frame records tell; a copy that is gone while the game runs has no such frame.
        private static bool StoodStill(Recording game, List<Rec> samples, int next)
        {
            if (next == 0 || next == samples.Count) return false;
            long before = samples[next - 1].T, after = samples[next].T;
            return game.LongestFrame(before + 1, after) >= after - before - SampleMs;
        }

        // The own wizard's dash began on its screen a moment before the host's copy of it, and then a signature slowed the time down on both: the few
        // frames that it was ahead took a third of a second (spells-chaos 2026-12-29_02-37-35, 105.2 s: 54 ms, 3.7 units; both ended at the same place). Only in one and the same
        // cast, while the time is slow, no further than a dash goes in the time between the two begins, and only if the host's comes by all those places before the slow motion is over.
        private bool DashBegunBeforeTheSlowMotion(List<Rec> host, List<(Rec At, double Off)> ahead, double limit)
        {
            long from = ahead[0].At.T, to = ahead[^1].At.T;
            string cast = ahead[0].At.F[3];
            if (cast is "Idle" or "Run" or "Hurt" or "Frozen" or "Dead" || ahead.Exists(a => a.At.F[3] != cast)) return false;
            var guest = _guest.InOrder("wiz", ahead[0].At.Key);
            if (BeganBefore(guest, from) is not long here || host.Find(r => r.F.Length > 3 && r.F[3] == cast && r.T >= here && r.T <= here + SameStepMs) is not { } there) return false;
            foreach (var s in _slowGuest.Value)
            {
                if (from < s.From || to > s.From + s.Ms || here > s.From || s.From - here > SameStepMs) continue;
                if (_slowHost.Value.FindIndex(h => Math.Abs(h.From - s.From) <= SameStepMs) is var at && at < 0) continue;
                var slow = _slowHost.Value[at];
                double most = DashUnitsPerMs * (there.T - here + Math.Abs(slow.From - s.From) + TwoFramesMs);
                var later = host.FindAll(r => r.T >= from && r.T <= slow.From + slow.Ms);
                return ahead.TrueForAll(a => a.Off <= most && ComesBy(later, a.At) <= limit / 2);
            }
            return false;

            long? BeganBefore(List<Rec> path, long t)
            {
                int i = path.FindLastIndex(r => r.T <= t);
                while (i > 0 && path[i - 1].F[3] == cast) i--;
                return i < 0 || path[i].F[3] != cast ? null : path[i].T;
            }

            static double ComesBy(List<Rec> path, Rec place)
            {
                double least = double.PositiveInfinity;
                for (int i = 1; i < path.Count; i++)
                {
                    double x = path[i - 1].Num(0), y = path[i - 1].Num(1), dx = path[i].Num(0) - x, dy = path[i].Num(1) - y, way = dx * dx + dy * dy;
                    double part = way > 0 ? Math.Clamp(((place.Num(0) - x) * dx + (place.Num(1) - y) * dy) / way, 0, 1) : 0;
                    least = Math.Min(least, Math.Sqrt(Math.Pow(x + part * dx - place.Num(0), 2) + Math.Pow(y + part * dy - place.Num(1), 2)));
                }
                return least;
            }
        }

        private const double UnitsPerMs = 0.012; // a wizard that runs
        private const double DashUnitsPerMs = 0.05;
        private const double TwoFramesMs = 33;   // one on each side; in a dash that is 1.7 units

        // The game gives a runner its speed once a frame, and the drag of its body (8) takes it away again: in a frame of any
        // length it comes no further than in an eighth of a second.
        private const int MadeUpMs = 125;

        // What the host's game lost (ms) in a long frame that this moment lies in, or that ended at most so long before it.
        private double LostByHost(long t, double before) =>
            _host.Stalls.Where(s => t >= s.From && t <= s.To + before).Select(s => (double)(s.To - s.From - MadeUpMs)).DefaultIfEmpty(0).Max();

        // The same for a frame of more than half a second. Its input goes on to the other guests meanwhile, so a friend's copy runs on too, and both are put
        // right only when that game goes on (playthrough-loop 2026-12-28_07-03-33, 1289.4 s: 970 ms, 4.9 units).
        private const int FreezeMs = 500;

        private double LostInAFreeze(long t, double before) => LostByHost(t, before) is var lost && lost + MadeUpMs >= FreezeMs ? lost : 0;

        // The guest's own wizard had just begun a dash, and a blow or a parry stopped the host's.
        private bool DashCutShort(Rec g, double around) =>
            Between(_guest.InOrder("wst", g.Key), (long)Math.Floor(g.T - around), g.T).Any(r => r.F[0].EndsWith("Dash", StringComparison.Ordinal) && g.T - r.T <= around) // IceDash too
            && _host.Of("wst").Any(r => r.Key == g.Key && r.F[0] is "Hurt" or "Dead" or "PlayerParry" or "Fall" or "Frozen" && Math.Abs(r.T - g.T) <= around);

        // A blow stopped the host's wizard in a dash, and in the same frame that game stood still. The news left after that frame, so the dash of the copy went on
        // for as long (relics-duel-4 2026-12-28_02-06-47, 48.0 s: a frame of 68 ms, 2.3 units). No further than a dash gets in that frame, and only until the
        // copy is hit too.
        private bool DashedOnInALongFrame(Rec g, double beyond)
        {
            var copy = Of(_guest, "wst").FindAll(r => r.Key == g.Key);
            int hit = copy.FindIndex(r => r.T >= g.T - SameFrameMs && r.F[0] is "Hurt" or "Dead" or "PlayerParry");
            if (hit < 1 || copy[hit - 1].F[0] != "Dash" || copy[hit - 1].T > g.T) return false;
            var stopped = Of(_host, "wst").FindLast(r => r.Key == g.Key && r.F[0] == copy[hit].F[0] && r.T <= copy[hit].T);
            if (stopped == null || stopped.T < copy[hit - 1].T - LongestTripMs) return false;
            double frame = _host.LongestFrame(stopped.T, copy[hit].T);
            return frame > _rules["feel"].FrameMs && copy[hit].T - stopped.T <= frame + RoundTrip(g.T) + TwoFramesMs && beyond <= DashUnitsPerMs * frame;
        }

        // The guest struck a friend early in a dash, and saw that at once (HitEffects). Whether the friend is hurt the host says, and the copy dashes on
        // until that word is there (relics-duel-1 2026-12-28_14-49-41, 114.3 s: it came 61 ms after the host's blow, on a line that had been silent for up
        // to 315 ms before; the copy dashed for 85 ms and the host's wizard for 33). Both dashes must end in the same blow, the word may be late by a round
        // trip and one repeat of it (HitNews sends it again after 30 ms), and no further than a dash gets in the time the copy's was longer.
        private bool DashedOnUntilTheNews(Rec g, double beyond)
        {
            var copy = Of(_guest, "wst").FindAll(r => r.Key == g.Key);
            int hit = copy.FindIndex(r => r.T >= g.T - TwoFramesMs && r.F[0] is "Hurt" or "Dead" or "PlayerParry");
            if (hit < 1 || copy[hit - 1].F[0] != "Dash" || copy[hit - 1].T > g.T) return false;
            var its = Of(_host, "wst").FindAll(r => r.Key == g.Key);
            int there = its.FindLastIndex(r => r.F[0] == copy[hit].F[0] && r.T <= copy[hit].T);
            if (there < 1 || its[there - 1].F[0] != "Dash" || its[there - 1].T < copy[hit - 1].T - LongestTripMs) return false;
            string it = "w" + g.Key, own = "w" + _guest.Slot;
            if (!Between(_guest.InOrder("hit"), copy[hit - 1].T, copy[hit].T).Any(h => h.Key == it && h.F[2] == own)) return false;
            double late = copy[hit].T - its[there].T;
            double longer = copy[hit].T - copy[hit - 1].T - (its[there].T - its[there - 1].T);
            return late <= RoundTrip(g.T) + NewsAgainMs + TwoFramesMs && longer <= late + TwoFramesMs && beyond <= DashUnitsPerMs * longer;
        }

        private const int NewsAgainMs = 33;     // the first repeat of a hit (HitNews.RepeatSec) and the frame that sends it
        private const int LongestTripMs = 250;   // slower than this is a fault of its own

        // The middle one of the guest's measurements around then, in ms.
        private double RoundTrip(long t)
        {
            const int AroundMs = 5000;
            if (_trips.TryGetValue(t, out double known)) return known;
            var trips = Between(_guest.InOrder("clk"), t - AroundMs, t + AroundMs).Select(r => r.Num(1)).OrderBy(x => x).ToList();
            return _trips[t] = trips.Count == 0 ? 0 : Math.Min(LongestTripMs, trips[trips.Count / 2]);
        }

        private readonly Dictionary<long, double> _trips = new Dictionary<long, double>();

        private bool NearChange(long t)
        {
            int around = _rules["room"].IgnoreAroundMs;
            int i = _changes.BinarySearch(t - around);
            if (i < 0) i = ~i;
            return i < _changes.Count && _changes[i] <= t + around;
        }

        internal static int FirstAtOrAfter(List<Rec> sorted, long t)
        {
            int lo = 0, hi = sorted.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (sorted[mid].T < t) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>The last one until then, that moment included. -1: none.</summary>
        private static int LastAt(List<Rec> sorted, long t) => FirstAtOrAfter(sorted, t + 1) - 1;

        /// <summary>The same as IndexOf, without going through all that came before. A record that was made up and stands out of its time is found too.</summary>
        private static int IndexIn(List<Rec> sorted, Rec r)
        {
            for (int i = FirstAtOrAfter(sorted, r.T); i < sorted.Count && sorted[i].T == r.T; i++)
                if (ReferenceEquals(sorted[i], r)) return i;
            return sorted.IndexOf(r);
        }

        internal static IEnumerable<Rec> Between(List<Rec> sorted, long from, long to)
        {
            for (int i = FirstAtOrAfter(sorted, from); i < sorted.Count && sorted[i].T <= to; i++) yield return sorted[i];
        }

        // This game wrote down nothing at all between two samples, while it writes something in every frame: it drew none, and showed
        // the first place until the second.
        private static bool DrewNothing(Recording game, long from, long to) =>
            to - from > LongestSampleGapMs && !game.WroteBetween(from + SampleMs, to);

        // Shortest distance from the guest's sample to the way the host's copy went around that moment.
        /// <param name="enough">Whoever only asks whether it is this near needs no nearer place.</param>
        private double DistanceToPath(List<Rec> host, Rec g, long lag, long behind, double enough = double.NegativeInfinity)
        {
            double x = g.Num(0), y = g.Num(1), best = double.PositiveInfinity;
            for (int i = Math.Max(0, FirstAtOrAfter(host, g.T - behind) - 1); i < host.Count && host[i].T <= g.T + lag && best > enough; i++)
            {
                double ax = host[i].Num(0), ay = host[i].Num(1);
                bool stillShown = i + 1 < host.Count && host[i + 1].T >= g.T - behind && DrewNothing(_host, host[i].T, host[i + 1].T);
                if (host[i].T >= g.T - behind || stillShown) best = Math.Min(best, Math.Sqrt((x - ax) * (x - ax) + (y - ay) * (y - ay)));
                if (i + 1 == host.Count || host[i + 1].T - host[i].T > LongestSampleGapMs) continue;

                // The part of the line to the next sample that lies inside the time limit.
                double span = Math.Max(1, host[i + 1].T - host[i].T);
                double from = Math.Clamp((g.T - behind - host[i].T) / span, 0, 1);
                double to = Math.Clamp((g.T + lag - host[i].T) / span, 0, 1);
                double dx = host[i + 1].Num(0) - ax, dy = host[i + 1].Num(1) - ay;
                double length2 = dx * dx + dy * dy;
                double at = length2 == 0 ? from : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length2, from, to);
                double px = ax + at * dx - x, py = ay + at * dy - y;
                best = Math.Min(best, Math.Sqrt(px * px + py * py));
            }
            return best;
        }

        // ---- states and rooms: same names in the same order ---------------------------------------

        // A dove hops one to three times, 0.15 s each, and stands still again. Its place is the host's on every screen and is compared
        // (kind "ene"); in how many hops it went there nobody can tell, and a game with a long frame leaves some out. So its hops are
        // only counted: over all doves there must be about as many, in the whole recording and in every ten seconds. That it flies off or
        // dies is judged as with any enemy.
        internal readonly List<long> HopsOnHost = new List<long>(), HopsOnGuest = new List<long>();

        private void Hops()
        {
            const int Few = 20, SpanMs = 10000;
            bool Apart(int host, int guest, double share) => Math.Abs(host - guest) > Math.Max(Few, share * Math.Max(host, guest));
            if (Apart(HopsOnHost.Count, HopsOnGuest.Count, 0.25))
                Report("est", Time.Start, $"the doves hopped {HopsOnHost.Count} times on the host, {HopsOnGuest.Count} times on the guest");
            var there = HopsOnGuest.ToLookup(t => (t - Time.Start) / SpanMs);
            var here = HopsOnHost.ToLookup(t => (t - Time.Start) / SpanMs);
            foreach (long span in here.Select(s => s.Key).Union(there.Select(s => s.Key)).OrderBy(s => s))
                if (Apart(here[span].Count(), there[span].Count(), 0.5))
                    Report("est", Time.Start + span * SpanMs, $"in {SpanMs / 1000} s the doves hopped {here[span].Count()} times on the host, {there[span].Count()} times on the guest");
        }

        private void Dove(Life h, Life g)
        {
            static bool IsHop(Rec r) => r.F[0] is "Roam" or "Idle";
            Sequence("est", h.States.FindAll(r => !IsHop(r)), g.States.FindAll(r => !IsHop(r)), $"{Enemy(h.Id, h.From)}: ", "entered", h.Died, g.Died, g.Seen ? g.From : long.MinValue);
            long from = Math.Max(h.From, g.From) + _rules["est"].WithinMs, to = Math.Min(h.To, g.To);
            IEnumerable<long> Of(Life life) => life.States.Where(r => r.F[0] == "Roam" && r.T >= from && r.T <= to && Time.Steady(r.T, _rules["est"].WithinMs)).Select(r => r.T);
            HopsOnHost.AddRange(Of(h));
            HopsOnGuest.AddRange(Of(g));
        }

        private void EnemyStates()
        {
            foreach (var (h, g) in _lives)
            {
                if (h != null && g != null && KindOf(h.Prefab) == "Dove") Dove(h, g);
                else if (h != null && g != null) Sequence("est", OneStand(h, h.States), OneStand(h, g.States), $"{Enemy(h.Id, h.From)}: ", "entered", h.Died, g.Died, g.Seen ? g.From : long.MinValue);
                if (h != null && g != null) ShortAttacksThatSounded(h, g);
            }
            Hops();
        }

        private void WizardStates()
        {
            foreach (var (slot, host, guest) in Groups("wst"))
            {
                var here = Standing(_host, host);
                if (slot == _guest.Slot)
                {
                    // With such a run goes the Idle that ends it: without the run the wizard stood all along. A cast that ends it stays.
                    var ran = here.Where(r => By(r, RanUntilTheReleaseCame(r)) || By(r, RanWhileItsPlayerStood(r))).ToList();
                    here = here.Where((r, i) => !ran.Contains(r) && !(i > 0 && r.F[0] == "Idle" && ran.Contains(here[i - 1]))).ToList();
                }
                Sequence("wst", here, Standing(_guest, guest), Wizard(slot) + ": ", "entered");
                if (slot == _guest.Slot) CastLengths(host, guest);
            }
        }

        // tap-edge ends a cast on one screen alone, so that the wizard stands there sooner than on the other, and says so at that moment (kind "apart", "end";
        // 2026-12-29_11-56-16, 80.7 and 102.4 s). Only the standing that this very mark began.
        private static bool EndedByTheTest(Recording game, Rec stands)
        {
            const int SameFrameMs = 34;
            return stands.F[0] is "Idle" or "Run" && game.InOrder("apart", "end").Any(r => r.Num(0).ToString("0") == stands.Key && stands.T - r.T is >= 0 and <= SameFrameMs);
        }

        // A cast ends earlier for a wizard that walks. Whether it does is asked in one frame, so now and then a stop just
        // before that counts on one screen only. More often than that is a difference. So is an arcana that is off every time: in a sweep each is cast
        // two or three times among a hundred others, so one that always lasts 0.36 s instead of 0.24 s would pass (issue 221).
        // One that a blow, a fall or the like cut short on both screens ends on the guest's when the host's word of it comes. Then the length says
        // nothing, and what counts is how long the word took: a fall in the middle of a volley, 0.45 s instead of 0.15 s (fall-cast 2026-12-28_19-12-50).
        private void CastLengths(List<Rec> host, List<Rec> guest)
        {
            const int ApartMs = 60, FewCasts = 5, OneIn = 20, Twice = 2;
            var castsOf = new Dictionary<string, int>();
            static bool Walks(Rec r) => r.F[0] is "Idle" or "Run";
            static bool Cuts(Rec r) => r.F[0] is "Hurt" or "Dead" or "Fall" or "Frozen" or "TeleToLoc";
            static bool IsCast(Rec r) => !Walks(r) && !Cuts(r) && r.F[0] != "Paused";
            var none = new HashSet<Rec>();
            var pairOf = Counterparts(host, none, guest, none, false);
            var slowed = Of(_host, "slow").Concat(Of(_guest, "slow")).Select(r => r.T).ToList();
            for (int g = 0; g + 1 < guest.Count; g++)
            {
                Rec own = guest[g], ownEnd = guest[g + 1];
                if (!IsCast(own) || !pairOf.TryGetValue(own, out var its)) continue;
                int h = IndexIn(host, its);
                if (h + 1 >= host.Count) continue;
                Rec itsEnd = host[h + 1];
                if (ownEnd.F[0] != itsEnd.F[0] && !(Walks(ownEnd) && Walks(itsEnd))) continue;
                if (By(own, EndedByTheTest(_guest, ownEnd) || EndedByTheTest(_host, itsEnd), "EndedByTheTest")) continue;
                long from = Math.Min(own.T, its.T), to = Math.Max(ownEnd.T, itsEnd.T);
                if (!Time.Steady(from, to - from) || slowed.Exists(t => t >= from && t <= to)) continue;
                OwnCasts++;
                castsOf[own.F[0]] = castsOf.TryGetValue(own.F[0], out int before) ? before + 1 : 1;
                long guestMs = ownEnd.T - own.T, hostMs = itsEnd.T - its.T;
                double limit = ApartMs + RoundTrip(from) + Math.Max(_host.LongestFrame(from, to), _guest.LongestFrame(from, to));
                if (Math.Abs(guestMs - hostMs) > limit && !(Cuts(ownEnd) && ownEnd.F[0] == itsEnd.F[0] && Math.Abs(ownEnd.T - itsEnd.T) <= limit))
                    OwnCastsOfOtherLength.Add((own.T, guestMs, hostMs, own.F[0]));
            }
            int apart = OwnCastsOfOtherLength.Count;
            if (apart >= FewCasts && apart * OneIn > OwnCasts)
            {
                Report("wst", OwnCastsOfOtherLength[0].T, $"{apart} of {OwnCasts} casts of the own wizard took longer or shorter than on the host, "
                    + $"the first {Words.Sec(OwnCastsOfOtherLength[0].Guest)} instead of {Words.Sec(OwnCastsOfOtherLength[0].Host)}");
                return;
            }
            foreach (var arcana in OwnCastsOfOtherLength.GroupBy(c => c.Arcana))
                if (arcana.Count() >= Twice && arcana.Count() == castsOf[arcana.Key])
                    Report("wst", arcana.First().T, $"every cast of {arcana.Key} by the own wizard ({arcana.Count()}) took longer or shorter than on the host, "
                        + string.Join(", ", arcana.Select(c => $"{Words.Sec(c.Guest)} instead of {Words.Sec(c.Host)}")));
        }

        // Where everybody reads the dialogues on the own screen, a wizard is Paused only there. It looks
        // the same as Idle, so both count as one state.
        // When a window closes and the next one opens in the same frame (a person's words, then the menu), the game
        // lets the wizard go and holds it again. No other screen can hear of that, and nobody sees it.
        private const int SameFrameMs = 2; // the recorder reads its clock for each entry

        private List<Rec> Standing(Recording recording, List<Rec> states)
        {
            var scenes = recording.Of("scene").ToList();
            var kept = new List<Rec>();
            int lastScene = -1;
            foreach (var r in states)
            {
                int scene = scenes.FindLastIndex(s => s.T <= r.T);
                bool dialogues = scene >= 0 && _rules["wst"].OwnDialogueScenes.Contains(scenes[scene].F[0]);
                bool stands = dialogues && r.F[0] is "Paused" or "Idle";
                bool stoodAlready = dialogues && scene == lastScene && kept[^1].F[0] == "Idle";
                lastScene = scene;
                if (stands && stoodAlready) continue;
                if (r.F[0] == "Paused" && kept.Count > 1 && kept[^1].F[0] == "Idle" && r.T - kept[^1].T <= SameFrameMs && kept[^2].F[0] == "Paused")
                {
                    kept.RemoveAt(kept.Count - 1);
                    continue;
                }
                kept.Add(dialogues && r.F[0] == "Paused" ? new Rec { T = r.T, Key = r.Key, F = new[] { "Idle", r.F[1] } } : r);
            }
            return kept;
        }

        // Without what nobody could see: a state left again within a few frames that the other side did not
        // show for longer, and going on with the standing or walking that it interrupted, also when only
        // the other side has the state that did. Enemy states
        // are also sent only every 50 ms, by the first frame after that; sentLate: how long the host's frames took
        // from one time to another, null for what is not sent like that. A dove that leaves the floor far
        // from everybody enters its last state one frame before that. How it went is compared on its own.
        // pairOf: which entry of the other side is the same one, so that a neighbour is not taken for it.
        // isShort: whether an entry of either side was left again that soon. hasLonger: whether the other side shows for
        // longer what this glimpse is.
        // glimpses: gets what was left out because it was too short, a new list after each state that was not.
        // goingOn: gets each one that goes on with the one before it, with that one; see ApartByACastIntoAStun.
        private static List<Rec> Seen(List<Rec> states, List<Rec> other, HashSet<Rec> isShort, Dictionary<Rec, Rec> pairOf, Func<Rec, bool> hasLonger, Rule rule, Func<long, long, double>? sentLate, List<List<Rec>> glimpses, Dictionary<Rec, Rec> goingOn)
        {
            bool NeverSent(int i) => sentLate != null && !pairOf.ContainsKey(states[i]) && i + 1 < states.Count && states[i + 1].F[0] != states[i].F[0]
                && states[i + 1].T - states[i].T < rule.GlimpseMs + sentLate(states[i].T, states[i + 1].T)
                && !other.Exists(o => o.F[0] == states[i].F[0] && Math.Abs(o.T - states[i].T) <= SameStepMs
                                      && (!pairOf.TryGetValue(o, out var its) || its == states[i]));
            var shortThere = other.Where(isShort.Contains).Select(o => o.T).OrderBy(t => t).ToList();
            bool ShortThere(long t)
            {
                int i = shortThere.BinarySearch(t - SameStepMs);
                if (i < 0) i = ~i;
                return i < shortThere.Count && shortThere[i] <= t + SameStepMs;
            }
            var kept = new List<Rec>();
            glimpses.Add(new List<Rec>());
            bool interrupted = false;
            for (int i = 0; i < states.Count; i++)
            {
                var r = states[i];
                if (isShort.Contains(r) && !hasLonger(r))
                {
                    interrupted = true;
                    glimpses[^1].Add(r);
                    continue;
                }
                if (NeverSent(i))
                {
                    interrupted = true;
                    continue;
                }
                interrupted |= ShortThere(r.T);
                bool goesOn = interrupted && kept.Count > 0 && kept[^1].F[0] == r.F[0] && (r.F[0] is "Idle" or "Run" or "Chase");
                interrupted = false;
                if (goesOn)
                {
                    goingOn[r] = kept[^1];
                    continue;
                }
                kept.Add(r);
                glimpses.Add(new List<Rec>());
            }
            return kept;
        }

        private const int SameStepMs = 200; // as late as a copy usually is at most

        // Entered again at once, by the next blow, it goes on; see Repeats. gone: when that enemy was removed.
        private static bool Short(List<Rec> list, int i, long? gone, int glimpseMs) => i + 1 < list.Count
            ? list[i + 1].F[0] != list[i].F[0] && list[i + 1].T - list[i].T < glimpseMs
            : list[i].F[0] != "Dead" && gone - list[i].T < glimpseMs;

        // Pairs what the host entered with what the guest did, all states together, in order and each only once, so
        // that the same state several times in a row on a late copy is not taken for its neighbour. As many pairs as
        // possible, among those the ones with the most longer states, then the nearest; the late copy is not first,
        // but for what the clocks are off and a long frame of the host holds up. guestBehind: the guest has the late copy.
        private Dictionary<Rec, Rec> Counterparts(List<Rec> host, HashSet<Rec> hostShort, List<Rec> guest, HashSet<Rec> guestShort, bool guestBehind)
        {
            const long Pair = 1L << 48, Longer = 1L << 28;
            const int ClockMs = 30, LongestHeldUpMs = 500;
            long Worth(Rec h, Rec g)
            {
                long late = g.T - h.T;
                if (h.F[0] != g.F[0]) return 0;
                // A long frame of the later game does not count: 184 ms on the guest, and the host's state was taken for one that it never showed
                // (helpers 2026-12-28_09-55-30, 542.4 s).
                if (Math.Abs(late) > SameStepMs && (Math.Abs(late) > LongestHeldUpMs
                    || Math.Abs(late) - (late > 0 ? _guest.HeldUp(h.T, g.T) : _host.HeldUp(g.T, h.T)) > SameStepMs)) return 0;
                bool tooEarly = guestBehind && late < -ClockMs - LongestHostFrame(g.T, h.T);
                bool hostLong = !hostShort.Contains(h), guestLong = !guestShort.Contains(g);
                return Pair + (hostLong ? 2 * Longer : 0) + (guestLong ? 2 * Longer : 0) + (hostLong == guestLong ? Longer : 0)
                    - Math.Abs(late) - (tooEarly ? SameStepMs : 0);
            }
            var paired = new Dictionary<Rec, Rec>();
            int fromHost = 0, fromGuest = 0;
            while (fromHost < host.Count && fromGuest < guest.Count)
            {
                // Up to the next pause so long that no pair reaches across it. A long frame counts here as it does in Worth: a run that the host's game held up for 206 ms
                // was the first after such a pause, so it had no partner, and what followed was told as out of order (versus-match-chaos 2026-12-30_00-37-58, 113.2 s).
                // Of wizards: an enemy's step that comes so late is for BehindByItsLongFrames, which lets none of its attacks be late.
                bool Reaches(long from, long to) => to - from <= SameStepMs || host[0].Kind == "wst" && to - from <= LongestHeldUpMs && to - from - Math.Max(_host.HeldUp(from, to), _guest.HeldUp(from, to)) <= SameStepMs;
                int toHost = fromHost, toGuest = fromGuest;
                long last = Math.Min(host[fromHost].T, guest[fromGuest].T);
                while (true)
                {
                    if (toHost < host.Count && Reaches(last, host[toHost].T)) last = Math.Max(last, host[toHost++].T);
                    else if (toGuest < guest.Count && Reaches(last, guest[toGuest].T)) last = Math.Max(last, guest[toGuest++].T);
                    else break;
                }
                int hosts = toHost - fromHost, guests = toGuest - fromGuest;
                var best = new long[hosts + 1, guests + 1]; // for the entries from i and from j on
                for (int i = hosts - 1; i >= 0; i--)
                    for (int j = guests - 1; j >= 0; j--)
                        best[i, j] = Math.Max(Math.Max(best[i + 1, j], best[i, j + 1]), best[i + 1, j + 1] + Worth(host[fromHost + i], guest[fromGuest + j]));
                for (int i = 0, j = 0; i < hosts && j < guests;)
                {
                    if (best[i, j] == best[i + 1, j]) i++;
                    else if (best[i, j] == best[i, j + 1]) j++;
                    else
                    {
                        Rec h = host[fromHost + i++], g = guest[fromGuest + j++];
                        paired[h] = g;
                        paired[g] = h;
                    }
                }
                (fromHost, fromGuest) = (toHost, toGuest);
            }
            return paired;
        }

        // What a wizard does on the host for so short a time that a guest need not show it.
        private bool Needless(List<Rec> states, int i)
        {
            const int RestartMs = 100;
            if (i == 0 || i + 1 == states.Count) return false;
            var r = states[i];
            long lasted = states[i + 1].T - r.T;
            // A new round in the arena: every screen gives the wizards their health back and lets them stand up. Who won the last
            // one unhurt has nothing to get back; that somebody else does, as the pause ends, tells of the round as well.
            if (r.F[0] == "Paused")
                return lasted < RestartMs + LongestHostFrame(r.T, states[i + 1].T) && _host.Of("scene").LastOrDefault(s => s.T <= r.T)?.F[0] == Arena
                    && _host.InOrder("hp").Any(x => x.Key.StartsWith('w') && x.T >= r.T
                                             && x.T <= (x.Key == "w" + r.Key ? r.T + _rules["wst"].WithinMs : states[i + 1].T + _rules["wst"].GlimpseMs)
                                             && x.Num(0) > (_host.InOrder("hp", x.Key).LastOrDefault(b => b.T < x.T)?.Num(0) ?? x.Num(0)));
            // A blow ended it at once, and the guest showed the blow first.
            if (r.F[0] is not ("Hurt" or "Frozen" or "Dead") && states[i + 1].F[0] is "Hurt" or "Dead" && lasted < _rules["wst"].GlimpseMs) return true;
            if (By(r, CutOffBeforeTheWord(states, i, lasted)) || By(r, WithinALongFrameOfTheHost(states, i)) || By(r, TheSignatureOutlastedTheBlow(states, i, lasted))) return true;
            // The guest's own wizard hears of the end of a stun half a round trip later, and its next action begins
            // half a round trip earlier. What it does in between is that much shorter there.
            if (r.Key != _guest.Slot || r.F[0] is not ("Idle" or "Run")) return false;
            int first = i;
            while (first > 0 && states[first - 1].F[0] is "Idle" or "Run") first--;
            return first > 0 && states[first - 1].F[0] == "Hurt" && r.T - states[first].T <= _rules["wst"].GlimpseMs
                && lasted <= _rules["wst"].GlimpseMs + RoundTrip(r.T);
        }

        // Out of a stun the game begins one arcana, the signature. Pressed on a guest before the blow was seen there, it goes on on the guests' screens, and no stun
        // is shown (WizardHitSync.Outlasts). Only a stun that ends in the signature (the host's recording
        // says which cast is one), which the guest had begun by then and was not stopped in.
        private bool TheSignatureOutlastedTheBlow(List<Rec> states, int i, long lasted)
        {
            var (r, next) = (states[i], states[i + 1]);
            if (r.F[0] != "Hurt" || next.F.Length < 3 || next.F[2] != "signature") return false;
            double ahead = _rules["wst"].GlimpseMs + RoundTrip(r.T);
            var copy = _guest.InOrder("wst", r.Key);
            int cast = copy.FindLastIndex(g => g.T <= next.T + SameFrameMs);
            return lasted <= ahead && cast >= 0 && copy[cast].F[0] == next.F[0] && copy[cast].T >= r.T - ahead
                && !copy.Exists(g => g.F[0] == "Hurt" && g.T >= copy[cast].T && g.T <= next.T + ahead);
        }

        // A cast right after a stun waits on the other guests' screens for the host's word that its wizard was free (StunnedInput), 40 to 63 ms. A blow 50 ms
        // after its beginning was there first (versus-match 2026-12-28_08-05-29, 41.4 s). Only one that had not struck yet, of another player's wizard.
        private bool CutOffBeforeTheWord(List<Rec> states, int i, long lasted)
        {
            const int LongestWordMs = 67, StoodMs = 50;
            var r = states[i];
            return i > 1 && r.Key != _guest.Slot && r.F.Length > 1 && r.F[1] != "-" && states[i + 1].F[0] == "Hurt" && lasted <= LongestWordMs
                && states[i - 1].F[0] is "Idle" or "Run" && states[i - 2].F[0] == "Hurt" && r.T - states[i - 1].T <= StoodMs
                && !Between(_host.InOrder("atk"), r.T, states[i + 1].T).Any(a => a.F[0] == "w" + r.Key);
        }

        // The host's game stood still in one long frame right after the step began, and what ended the step came with the end of that frame: the news of both left
        // together (versus-match 2026-12-28_08-05-29, 68.7 s: it stood for 98 ms, all of them in a frame of 98 ms).
        private bool WithinALongFrameOfTheHost(List<Rec> states, int i)
        {
            const int FrameMs = 20;
            var r = states[i];
            return r.F[0] is "Idle" or "Run" && _host.Feel("hitchMs").Exists(f => f.Num(1) > LongestLostStepMs / 2
                && f.T >= states[i + 1].T - SameFrameMs && f.T <= states[i + 1].T + FrameMs && r.T >= f.T - f.Num(1) - FrameMs);
        }

        // In slow motion one picture of the game is a glimpse of 50 ms and more: the host's wizard stood for 50 ms, 7 of them in the time of the game (0.135 of the speed), between a cast and a dash,
        // and a friend's copy, whose cast had begun 8 ms later, went from one into the other (moments-random 2026-12-30_20-19-53, 84.2 s). Only between two steps that both screens have, only if all of it
        // was slow on both, the next step came together, and its own picture says so: played for no more than one usual frame of the game, in at least twice that time on the clock.
        private bool StoodAPictureInSlowMotion(Recording here, List<Rec> shown, Rec r, List<Rec> other, Dictionary<Rec, Rec> pairOf)
        {
            int i = IndexIn(shown, r), glimpse = _rules["wst"].GlimpseMs;
            if (r.F[0] is not ("Idle" or "Run") || i <= 0 || i + 1 >= shown.Count || shown[i + 1].T - r.T > glimpse + UsualFrameMs) return false;
            if (!pairOf.TryGetValue(shown[i - 1], out var cast) || !pairOf.TryGetValue(shown[i + 1], out var next) || IndexIn(other, next) != IndexIn(other, cast) + 1) return false;
            bool Slow(Lazy<List<(long From, long Ms)>> game, long from, long to) => game.Value.Exists(s => s.From <= from && s.From + s.Ms >= to);
            long stood = shown[i + 1].T - r.T;
            if (!here.WithinAFrameOf(here.InOrder("pic", "w" + r.Key), shown[i + 1].T).Any(p => Math.Abs(p.Num(4) - stood) <= UsualFrameMs && p.Num(3) <= UsualFrameMs && 2 * p.Num(3) <= p.Num(4))) return false;
            return Math.Abs(next.T - shown[i + 1].T) <= glimpse && Slow(_slowHost, r.T, next.T) && Slow(_slowGuest, r.T, next.T);
        }

        // The other way round: on the host a cast ended and the next one began in one long frame, so its wizard stood in no frame at all, and nobody can tell a friend's copy, whose
        // cast ended meanwhile, what comes next (moments-random 2026-12-30_06-42-42, 343.7 s: an Earth Jump, a frame of 136 ms, the copy stood for 161 ms). By the copy's own time: how
        // much sooner than the host's its cast had begun.
        private bool StoodThroughALongFrameOfTheHost(Rec r, List<Rec> copy, Dictionary<Rec, Rec> pairOf, List<Rec> host)
        {
            const int FrameMs = 20;
            int i = IndexIn(copy, r);
            if (r.Key == _guest.Slot || r.F[0] != "Idle" || i <= 0 || i + 1 >= copy.Count) return false;
            if (!pairOf.TryGetValue(copy[i - 1], out var cast) || !pairOf.TryGetValue(copy[i + 1], out var next) || IndexIn(host, next) != IndexIn(host, cast) + 1) return false;
            long sooner = Math.Max(0, cast.T - copy[i - 1].T);
            return sooner <= _rules["wst"].GlimpseMs + FrameMs && _host.Feel("hitchMs").Exists(f => f.Num(1) > LongestLostStepMs / 2 && f.T >= next.T - SameFrameMs && f.T <= next.T + FrameMs
                && r.T + sooner >= f.T - f.Num(1) - FrameMs && copy[i + 1].T - r.T <= f.Num(1) + 2 * FrameMs);
        }

        // A long frame of the guest put off the strokes of a copy, and each after it came as late. The host's then ran for a moment; that was over before the copy's
        // stroke was, so it held its pose until the next blow, as a copy does for a quarter of a second at most (CopiedCast.LateSec; versus-match
        // 2026-12-28_08-05-29, 163.6 s: a frame of 145 ms, strokes 111 ms late, 100 ms of running). Leaves out the steps between.
        private void DropStepsBehindALateStroke(List<Rec> shown, List<Rec> copy, Dictionary<Rec, Rec> pairOf)
        {
            const int HeldMs = 250, ClockMs = 30;
            for (int i = shown.Count - 2; i > 0; i--)
            {
                if (shown[i].F[0] is not ("Idle" or "Run") || shown[i - 1].F[0] is "Idle" or "Run") continue;
                int next = i + 1;
                while (next < shown.Count && shown[next].F[0] is "Idle" or "Run") next++;
                if (OneStepBehindALateStroke(shown, copy, pairOf, i))
                {
                    By(shown[i], true, "StepsBehindALateStroke");
                    shown.RemoveAt(i);
                    continue;
                }
                if (next < i + 2 || next == shown.Count || shown[next].F[0] != "Hurt" || shown[next].T - shown[i].T > HeldMs) continue;
                Rec stroke = shown[i - 1];
                if (stroke.Key == _guest.Slot || !pairOf.TryGetValue(stroke, out var late)) continue;
                int at = IndexIn(copy, late);
                long by = late.T - stroke.T;
                if (at < 0 || at + 1 == copy.Count || copy[at + 1].F[0] != "Hurt" || Math.Abs(copy[at + 1].T - shown[next].T) > ClockMs) continue;
                if (shown[i + 1].T > shown[i].T + by + ClockMs) continue; // it would have shown the run
                int first = i - 1;
                while (first > 0 && shown[first - 1].F[0] == stroke.F[0] && pairOf.TryGetValue(shown[first - 1], out var before) && Math.Abs(before.T - shown[first - 1].T - by) <= ClockMs) first--;
                if (!pairOf.TryGetValue(shown[first], out var held) || _guest.HeldUp(shown[first].T - by, held.T) < by - ClockMs || by <= _rules["feel"].FrameMs) continue;
                By(shown[i], true, "StepsBehindALateStroke");
                shown.RemoveRange(i, next - i);
                i--;
            }
        }

        // A cast that waits for the end of a slide or of another cast begins there in the same frame. Slow motion ends a frame or two apart on two screens, and on the one that is
        // ahead the wizard is free before the press has come: it stands for that lead and the way of the press, 50 to 127 ms (moments-random 2026-12-29_14-07-22, 283.1 s;
        // 12-27-38, 285.1 s; 13-17-58, 287.9 s; 13-37-09, 330.5 s). Only between the same two states, which follow each other at once on the other screen.
        private static bool StoodUntilThePressCame(Rec step, List<Rec> here, List<Rec> there)
        {
            const int AheadMs = 50, PressMs = 100;
            static bool IsCast(Rec r) => r.F.Length > 1 && r.F[1] != "-";
            int i = IndexIn(here, step);
            if (step.F[0] != "Idle" || i < 1 || i + 1 >= here.Count || !IsCast(here[i + 1])) return false;
            Rec before = here[i - 1], cast = here[i + 1];
            if (IsBlow(before) || before.F[0] is "Idle" or "Run" or "Dead" or "Paused") return false;
            int k = there.FindIndex(r => r.F[0] == cast.F[0] && r.T >= cast.T - PressMs && r.T <= cast.T);
            return k > 0 && there[k - 1].F[0] == before.F[0] && step.T >= there[k].T - AheadMs;
        }

        private const int LongestLostStepMs = 100, TwinMs = 50;

        // The guest's step was taken for the one lost in a long frame, and the host's own twin of it was left over (playthrough-air 2026-12-28_09-57-31, 548.6 s).
        private bool TwinOfALostStep(Rec r, Dictionary<Rec, Rec> pairOf) =>
            pairOf.TryGetValue(r, out var twin) && Math.Abs(twin.T - r.T) <= TwinMs && _host.InOrder("wst", r.Key) is var shown && IndexIn(shown, r) is > 1 and var i
            && shown[i - 2].F[0] == r.F[0] && LostInAStall(shown, shown[i - 2], _guest.InOrder("wst", r.Key), _guest);

        // A friend's copy can begin to run before the host's does: 105 ms, by the host's own long frames. Counted from there all of the stop lay in one frame of the copy (playthrough-lightning
        // 2026-12-30_15-21-53, 757.2 s: 67 ms in one of 114).
        private bool StopInOneFrameByItsOwnTime(Rec run, Rec stop, Rec next, Rec its, Recording otherGame) =>
            its.T < run.T && run.T - its.T <= _rules["wst"].WithinMs && otherGame.InOneFrame(stop.T - (run.T - its.T), next.T - (run.T - its.T));

        // A long frame makes a state end late, and what follows waits for that: a short step between two casts can
        // be over by then. Only if the other copy was still in the state from before the step until the step was
        // as good as over, had such a frame in that time, and the step was no longer than the frame explains.
        private bool LostInAStall(List<Rec> shown, Rec step, List<Rec> other, Recording otherGame)
        {
            int glimpse = _rules["wst"].GlimpseMs, i = IndexIn(shown, step);
            // The step lost before this one led away and this one back again: the other never left it (versus-match 2026-12-28_05-10-35, 326.9 s: a run of
            // 66 ms in a frame of 122 ms, then it stood again). Only for one that stands: a run that goes on where the other's did says that it had stopped.
            if (i > 1 && step.F[0] == "Idle" && shown[i - 2].F[0] == "Idle" && other.FindLast(r => r.T <= step.T) is { } its && its.F[0] == "Idle"
                && Math.Abs(its.T - shown[i - 2].T) <= _rules["wst"].WithinMs && LostInAStall(shown, shown[i - 1], other, otherGame)) return true;
            // Of a run too, if all of the stop lay in one frame (playthrough-air 2026-12-28_09-57-31, 448.0 s: it stood for 65 ms in a frame of 138 ms).
            if (i > 1 && step.F[0] == "Run" && shown[i - 1].F[0] == "Idle" && shown[i - 2].F[0] == "Run" && other.FindLastIndex(r => r.T <= step.T) is >= 0 and var runs
                && runs + 1 < other.Count && other[runs].F[0] == "Run" && (StopInOneFrameByItsOwnTime(shown[i - 2], shown[i - 1], step, other[runs], otherGame)
                    || Math.Abs(other[runs].T - shown[i - 2].T) <= TwinMs && step.T - shown[i - 1].T <= otherGame.LongestFrame(shown[i - 1].T, step.T + LongestLostStepMs))
                && By(step, LostInAStall(shown, shown[i - 1], other, otherGame), "RunsOnThroughOneFrame")) return true;
            if (i < 1 || i + 1 == shown.Count || step.F[0] is "Hurt" or "Frozen" or "Dead" or "Paused") return false;
            long over = shown[i + 1].T;
            int still = LastAt(other, step.T);
            if (still < 0 || still + 1 == other.Count || other[still + 1].T < over - glimpse) return false;

            int before = i - 1;
            // Not past the one that the other was in: a stun that had just ended there as well is no glimpse (versus-match 2026-12-28_04-11-52, 251.3 s).
            bool There(Rec r) => r.F[0] == other[still].F[0] && Math.Abs(r.T - other[still].T) <= _rules["wst"].WithinMs;
            while (before > 0 && !There(shown[before]) && shown[before + 1].T - shown[before].T < glimpse) before--;
            if (shown[before].F[0] != other[still].F[0] || Math.Abs(shown[before].T - other[still].T) > _rules["wst"].WithinMs) return false;
            double frame = otherGame.LongestFrame(other[still].T, other[still + 1].T);
            // A longer pause only if that one frame alone lasted as long, and so for a longer run (playthrough-air 2026-12-28_09-57-31, 264.3 to 1092.6 s: runs of 116
            // to 149 ms in frames of 138 to 238 ms, in which the engine tidied up its memory).
            bool isLong = over - step.T > LongestLostStepMs;
            if (isLong && (step.F[0] is not ("Idle" or "Run") || over - step.T > frame)) return false;
            return frame > _rules["feel"].FrameMs && over - step.T <= frame + glimpse && (!isLong || step.F[0] == "Idle" || By(step, true, "RunWithinOneFrame"));
        }

        // The same without a blow: the copy goes from its late stroke to the second step (playthrough-air 2026-12-28_09-57-31, 601.0 s: a frame of 176 ms, two strokes
        // 136 and 133 ms late, and the host's wizard ran for 115 ms before it stood).
        private bool OneStepBehindALateStroke(List<Rec> shown, List<Rec> copy, Dictionary<Rec, Rec> pairOf, int i)
        {
            const int HeldMs = 250, ClockMs = 30;
            Rec stroke = shown[i - 1], step = shown[i];
            if (step.F[0] != "Run" || shown[i + 1].F[0] != "Idle" || stroke.Key == _guest.Slot || !pairOf.TryGetValue(stroke, out var late)) return false;
            long by = late.T - stroke.T;
            int at = IndexIn(copy, late), first = i - 1;
            if (by <= _rules["feel"].FrameMs || shown[i + 1].T > step.T + by + ClockMs || at < 0 || at + 1 == copy.Count || copy[at + 1].F[0] != "Idle"
                || copy[at + 1].T < step.T + by - ClockMs || copy[at + 1].T > step.T + HeldMs) return false;
            while (first > 0 && shown[first - 1].F[0] == stroke.F[0] && pairOf.TryGetValue(shown[first - 1], out var before) && Math.Abs(before.T - shown[first - 1].T - by) <= ClockMs) first--;
            return pairOf.TryGetValue(shown[first], out var held) && _guest.HeldUp(shown[first].T - by, held.T) >= by - ClockMs;
        }

        // The other way round: the guest's game stood still in one long frame, and the news of both blows was there when it went on. So its wizard was never free between
        // them, and one of the later blows was taken for missing (versus-match 2026-12-28_18-54-18, 254.6 s: 91 ms apart, a frame of 100 ms). Only if the guest
        // shows both, in one frame, and the step was no longer than that frame.
        private bool BetweenTwoBlowsOfOneFrame(Rec step, List<Rec> shown, Dictionary<Rec, Rec> pairOf, List<Rec> copy)
        {
            int i = IndexIn(shown, step);
            if (i < 1 || i + 1 == shown.Count || step.F[0] is not ("Idle" or "Run") || shown[i - 1].F[0] != "Hurt" || shown[i + 1].F[0] != "Hurt") return false;
            if (!pairOf.TryGetValue(shown[i - 1], out var first) || !pairOf.TryGetValue(shown[i + 1], out var second)
                || IndexIn(copy, second) != IndexIn(copy, first) + 1 || second.T - first.T > SameFrameMs) return false;
            double frame = _guest.LongestFrame(step.T, second.T);
            return frame > _rules["feel"].FrameMs && shown[i + 1].T - step.T <= frame && second.T - shown[i - 1].T <= frame + _rules["wst"].GlimpseMs;
        }

        // Two blows close together, and the host's game stood still in one long frame right after the second: its news left after that frame. So the
        // guest's stun of the first was over, and its wizard stood or walked for a moment, which the host's did not (versus-match 2026-12-28_01-06-41, 264.0 s:
        // 33 ms apart, then a frame of 89 ms). Only between the same two blows, and no longer than that frame explains.
        private bool BeforeALateBlow(Rec step, List<Rec> copy, Dictionary<Rec, Rec> pairOf, List<Rec> shown)
        {
            int glimpse = _rules["wst"].GlimpseMs, i = IndexIn(copy, step);
            if (i < 1 || i + 1 == copy.Count || step.F[0] is not ("Idle" or "Run") || copy[i - 1].F[0] != "Hurt" || copy[i + 1].F[0] != "Hurt") return false;
            if (!pairOf.TryGetValue(copy[i - 1], out var first) || !pairOf.TryGetValue(copy[i + 1], out var second)
                || IndexIn(shown, second) != IndexIn(shown, first) + 1) return false;
            double frame = _host.LongestFrame(second.T, copy[i + 1].T);
            return frame > _rules["feel"].FrameMs && copy[i + 1].T - step.T <= frame && copy[i + 1].T - second.T <= frame + glimpse;
        }

        // The other way round: the guest's game stood still in one long frame as the news of a blow came. It showed the blow after that frame, and the
        // next one right away, while the host's wizard had stood and walked for a moment in between (versus-match 2026-12-28_04-11-52, 198.9 s: a frame of
        // 167 ms). Both blows are there. The first and what followed it on the host are left out, only if that frame explains how late it was.
        // One blow alone can come out of such a frame so late that its stun is as good as over: it lasts for a single frame then, and as a glimpse it would be
        // missing here (versus-match 2026-12-28_06-09-32, 253.3 s: a frame of 131 ms, a stun of 7 ms). Both are left out, only if the host's was over by then too.
        private void DropBlowsShownAfterAStall(List<Rec> shown, List<Rec> copy)
        {
            int glimpse = _rules["wst"].GlimpseMs;
            for (int late = copy.Count - 2; late >= 0; late--)
            {
                if (copy[late].F[0] != "Hurt" || copy[late + 1].F[0] is not ("Idle" or "Run") || copy[late + 1].T - copy[late].T >= glimpse) continue;
                int its = shown.FindLastIndex(r => r.F[0] == "Hurt" && r.T <= copy[late].T);
                if (its < 0 || its + 1 == shown.Count || shown[its + 1].F[0] is not ("Idle" or "Run")) continue;
                if (late > 0 && copy[late - 1].T >= shown[its].T) continue; // the copy had shown something of its own since
                double frame = _guest.LongestFrame(shown[its].T, copy[late].T);
                if (frame <= _rules["feel"].FrameMs || copy[late].T - shown[its].T > frame + SameFrameMs || shown[its + 1].T > copy[late + 1].T + glimpse) continue;
                By(copy[late], true, "BlowAfterAStall");
                var after = shown[its + 1];
                shown.RemoveAt(its);
                // A step that began in that same frame went with it (versus-match 2026-12-28_08-05-29, 223.5 s: 98 ms of running before the blow, a frame of 169 ms).
                if (its > 1 && late > 0 && shown[its - 1].F[0] is "Idle" or "Run" && shown[its - 1].T >= copy[late].T - frame - SameFrameMs
                    && copy[late - 1].T < shown[its - 1].T && By(shown[its - 1], copy[late - 1].F[0] == shown[its - 2].F[0], "StepBeforeABlowAfterAStall")) shown.RemoveAt(its - 1);
                copy.RemoveAt(late);
                // That blow also ended a cast that the host refused: its player had pressed before the blow was shown (PressQueue.WasCutByBlow). With the blow gone nothing explained that cast any more, and the
                // guest "entered" it alone (stun-edge-versus 2027-01-01_07-19-09, 16.5 s: a Fireball of 90 ms on the own screen, over with the blow, a stun of 49 ms; stun-edge 07-11-24, 11.5 s, on a friend's).
                // Only a cast that lasted until the blow, and whose press the test says it held: in every other run CastIntoAStun judges it, which needs no stun in these lists. A cast that stayed after the blow, or that the host's wizard made too, is judged as ever.
                if (late > 1 && its > 0 && IsCast(copy[late - 1]) && shown[its - 1] is var stood && stood.F[0] is "Idle" or "Run" && stood.T < copy[late - 1].T + SameFrameMs && copy[late - 2].F[0] == stood.F[0]
                    && By(copy[late - 1], HeldByTheTest(copy[late - 1]), "CastEndedByABlowAfterAStall")) copy.RemoveAt(--late);
                // Without that stun the stand before it goes on, on both screens. As two of them they were judged one by one: the second was left out on the host as a glimpse, and the
                // guest's, 17 ms longer, was then "in a different order" (versus-match 2026-12-31_02-09-03, 217.2 s: every state alike on both). In 2026-12-31_00-43-53, 249.7 s, a blow
                // four states further on was left over by it (the rule PastGlimpsesOfBoth had passed over that place; it is not needed any more).
                int on = shown.IndexOf(after);
                if (on > 0 && late > 0 && shown[on].F[0] == shown[on - 1].F[0] && copy[late].F[0] == copy[late - 1].F[0] && copy[late].F[0] == shown[on].F[0]
                    && By(copy[late], true, "StandGoesOnWithoutTheStun"))
                {
                    shown.RemoveAt(on);
                    copy.RemoveAt(late);
                }
            }
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                int next = i + 1;
                while (next < shown.Count && shown[next].F[0] is "Idle" or "Run") next++;
                if (shown[i].F[0] != "Hurt" || next == i + 1 || next == shown.Count || shown[next].F[0] != "Hurt") continue;
                int late = copy.FindIndex(r => r.F[0] == "Hurt" && r.T >= shown[i].T);
                if (late < 0 || late + 1 == copy.Count || copy[late + 1].F[0] != "Hurt") continue;
                long behind = copy[late].T - shown[i].T;
                double frame = _guest.LongestFrame(shown[i].T, copy[late].T);
                if (frame <= _rules["feel"].FrameMs || behind > frame || copy[late].T > shown[next].T || Math.Abs(copy[late + 1].T - shown[next].T) > glimpse) continue;
                By(copy[late], true, "TwoBlowsAfterAStall");
                // Nor could the guest show a stand that began and ended with that blow within the same long frame. Without the blow it reached to the next one: 41 and 50 ms counted as 182 and 175, and it was "in a
                // different order" (last-shots-2 2026-12-31_23-14-15, 417.9 s, two wizards: a frame of 126 ms). Not if the copy had a stand there itself.
                var step = i > 0 ? shown[i - 1] : null;
                bool unshown = step?.F[0] is "Idle" or "Run" && late > 0 && copy[late - 1].T <= step.T && copy[late - 1].F[0] == "Hurt" && _guest.InOneFrame(step.T, shown[i].T);
                shown.RemoveRange(i, next - i);
                copy.RemoveAt(late);
                if (step != null && By(step, unshown, "StoodWithinThatLongFrame")) shown.RemoveAt(i - 1);
            }
        }

        // The guest pressed in the last moment of its cooldown. Its own game refused the press, as the game does, and the wizard stood; the press reached the
        // host when the cooldown there was over, and the host's cast. The own wizard then casts with it (OwnPresses; versus-match 2026-12-28_01-06-41, 47.4 s).
        // An own cast comes before the host's but in this one case, so the order tells it: stood, the host casts, the own one casts the same.
        private bool StoodBeforeARepeatedPress(Rec step, List<Rec> own, Dictionary<Rec, Rec> pairOf, List<Rec> shown)
        {
            const int LongestMs = 250; // OwnPresses.ColdSec
            int i = IndexIn(own, step);
            if (step.Key != _guest.Slot || step.F[0] != "Idle" || i < 1 || i + 1 == own.Count) return false;
            Rec before = own[i - 1], cast = own[i + 1];
            if (cast.F[1] == "-" || cast.T - step.T > LongestMs || !pairOf.TryGetValue(cast, out var its) || !pairOf.TryGetValue(before, out var itsBefore)) return false;
            return its.T > step.T && its.T < cast.T && IndexIn(shown, its) == IndexIn(shown, itsBefore) + 1;
        }

        // The host's game stood still in the middle of a held arcana. The guest's copy of it was over sooner, and so was its rest: its player pressed again, the arcana still
        // rested on the host, and the mod took the cast back at once (spells-versus-water-guest 2026-12-29_23-21-55, 53.8 s: a frame of 419 ms, the end 315 ms later there, the
        // cast to be seen for 135 ms). Only the next cast of the same arcana, if one frame of the host explains all that its last one ended later, and only for as long as an
        // answer takes.
        private bool RefusedAfterAStandstill(Rec step, List<Rec> own, Dictionary<Rec, Rec> pairOf, List<Rec> shown)
        {
            int i = IndexIn(own, step);
            if (step.Key != _guest.Slot || step.F.Length < 2 || step.F[1] == "-" || i < 1 || i + 1 == own.Count) return false;
            if (own[i + 1].F[0] is not ("Idle" or "Run") || own[i + 1].T - step.T > LongestTripMs) return false;
            int last = own.FindLastIndex(i - 1, r => r.F[0] == step.F[0]);
            if (last < 0 || last + 1 >= i || !pairOf.TryGetValue(own[last], out var its)) return false;
            int there = IndexIn(shown, its);
            if (there < 0 || there + 1 >= shown.Count || shown[there + 1].F[0] != own[last + 1].F[0]) return false;
            long late = shown[there + 1].T - own[last + 1].T;
            return late > 0 && step.T >= shown[there + 1].T && _host.HeldUp(its.T, shown[there + 1].T) >= late;
        }

        // The host's wizard fell into a pit in the last frame of its stun. The guest's own was a few hundredths short of the edge as the same stun ended, and
        // stood until the word of the fall came (relics-duel-2 2026-12-28_00-07-49, 145.6 s: 74 ms). Left on purpose: only a longer stun of the own wizard
        // would close this, and that takes control from the player at every edge.
        private bool FreeAtTheEdge(Rec step, List<Rec> own, Dictionary<Rec, Rec> pairOf, List<Rec> shown)
        {
            const int TwoFramesMs = 34, WordMs = 200, SampleMs = 250;
            const double SamePlace = 1;
            int i = IndexIn(own, step);
            if (step.Key != _guest.Slot || step.F[0] is not ("Idle" or "Run") || i < 1 || i + 1 == own.Count) return false;
            // Or it stood free on both screens and its player ran off just as the host's fell (moments-random 2026-12-31_16-02-11, 268.5 s: 3 ms before it). What it cast then goes by CastIntoAStun.
            int next = step.F[0] == "Run" && i + 2 < own.Count && IsCast(own[i + 1]) && CastIntoAStun(own[i + 1].T) ? i + 2 : i + 1;
            Rec stun = own[i - 1], fall = own[next];
            if (stun.F[0] != (step.F[0] == "Run" ? "Idle" : "Hurt") || fall.F[0] != "Fall" || !pairOf.TryGetValue(stun, out var its) || !pairOf.TryGetValue(fall, out var itsFall)) return false;
            return IndexIn(shown, itsFall) == IndexIn(shown, its) + 1 && Math.Abs(step.T - itsFall.T) <= TwoFramesMs && fall.T - itsFall.T is >= 0 and <= WordMs
                && At(_host) is { } a && At(_guest) is { } b && Math.Abs(a.Num(0) - b.Num(0)) <= SamePlace && Math.Abs(a.Num(1) - b.Num(1)) <= SamePlace;

            Rec? At(Recording game) => game.InOrder("wiz", step.Key).LastOrDefault(w => w.T <= step.T) is { } at && step.T - at.T <= SampleMs ? at : null;
        }

        // The host's stream says that the fallen wizards stand again; the news that the arena is reset was lost and comes with a later message. The guest's
        // fallen ones get up, and then new ones stand there (versus-result 2026-12-28_02-41-44, 62.3 and 62.5 s). They stand once, from the first time on.
        private bool StoodUpBeforeTheReset(List<Rec> states, Rec step, List<Rec> host)
        {
            const int SentAgainMs = 250; // as long as the message that was lost twice then took each time
            static bool Twice(List<Rec> all, int i) => i >= 2 && all[i].F[0] == "Idle" && all[i - 1].F[0] == "Idle" && all[i - 2].F[0] == "Dead" && all[i].T - all[i - 1].T <= SentAgainMs;
            return Twice(states, IndexIn(states, step)) && !Enumerable.Range(0, host.Count).Any(i => Twice(host, i) && Math.Abs(host[i].T - step.T) <= _rules["wst"].WithinMs)
                && _guest.Of("scene").LastOrDefault(s => s.T <= step.T)?.F[0] == Arena;
        }

        private const int LongestBreakMs = 100;

        // Long frames on the other side put a copy ahead: it already runs, is put back to where the other still stands,
        // stops for a moment and runs again, while the other is still in the state from before the run. Only if the run
        // began later there than here by no more than those frames took.
        private bool BreakWhileAhead(List<Rec> shown, Rec step, List<Rec> other, Recording otherGame)
        {
            int i = IndexIn(shown, step), still = LastAt(other, step.T);
            if (i < 2 || i + 1 == shown.Count || still < 0 || still + 1 == other.Count || step.F[0] != "Idle") return false;
            Rec before = shown[i - 2], run = shown[i - 1], its = other[still], itsRun = other[still + 1];
            return run.F[0] == "Run" && shown[i + 1].F[0] == "Run" && itsRun.F[0] == "Run" && before.F[0] == its.F[0]
                && Math.Abs(before.T - its.T) <= _rules["wst"].WithinMs
                && shown[i + 1].T - step.T <= LongestBreakMs && itsRun.T >= shown[i + 1].T - _rules["wst"].GlimpseMs
                && itsRun.T - run.T <= Between(otherGame.Feel("hitchMs"), before.T, itsRun.T).Sum(r => r.Num(1));
        }

        // The fall of a wizard or a boss stops the time for a moment, on every screen when it learns of it. What the guest
        // still began between the host's stop and its own comes on the host only when the time goes on, or not at all.
        private bool BeforeItsTimeStopped(Rec step)
        {
            const int LongestNewsMs = 500;
            return step.F[0] is not ("Hurt" or "Frozen" or "Dead")
                && _stops.Value.Any(s => step.T >= s.Host && step.T <= s.Guest + _rules["wst"].GlimpseMs && s.Guest - s.Host is >= 0 and <= LongestNewsMs);
        }

        // A death freezes the time and lets it go on slowly, on every screen when it learns of it. A cast that was about to end
        // then ends just before that on one screen, and on the other its last moment takes half a second. Only if both were
        // in the same cast, begun together; the first ended before the time slowed down there, but not before the other
        // could have been so far; and the second ended while the time was slow. After its cast the first may have begun to run for a moment, until the
        // end of the fight took its controls away (last-boss-3 2026-12-28_04-31-08, 74.3 s: 71 ms).
        private const int PassingRunMs = 100;

        // Or it ended in the first frame of the slow motion there: a friend's cast 15 ms after its begin on the guest, and on the host, whose time had slowed down 21 ms
        // sooner, 0.56 s later (playthrough-rush 2026-12-29_01-46-54, 67.7 s). How much later is bounded by how far apart the two began (PutOffBySlowMotion).
        private const int FirstSlowFrameMs = 20;
        // How far PutOffBySlowMotion is asked. The Multi Shot signature slows the time down for 1.5 s: the fourth shot of a Frost Fan that it met came 1040 ms
        // apart, and with 1000 here the fifth stood for it (moments-random 2026-12-29_15-24-56, 35.6 s).
        private const int LongestSlowMs = 1500;
        private const int PictureGameMs = 3, PictureClockMs = 4; // of "pic"

        private bool StretchedBySlowMotion(List<Rec> hostStates, Rec host, List<Rec> guestStates, Rec guest)
        {
            if (host.F[0] != guest.F[0] || host.F[0] is "Hurt" or "Frozen" or "Dead") return false;
            int h = IndexIn(hostStates, host), g = IndexIn(guestStates, guest);
            var earlier = host.T < guest.T ? hostStates : guestStates;
            int at = host.T < guest.T ? h : g;
            if (host.F[0] == "Idle" && at > 1 && earlier[at - 1].F[0] == "Run" && earlier[at].T - earlier[at - 1].T <= PassingRunMs)
            {
                if (host.T < guest.T) h--;
                else g--;
                at--;
                // And on the other screen, when its cast had ended there too (versus-match-air 2026-12-29_06-10-16, 152.9 s: 52 ms and 33 ms).
                var (later, its) = host.T < guest.T ? (guestStates, g) : (hostStates, h);
                if (its > 1 && later[its - 1].F[0] == "Run" && later[its].T - later[its - 1].T <= PassingRunMs)
                {
                    if (host.T < guest.T) g--;
                    else h--;
                }
            }
            if (h < 1 || g < 1 || hostStates[h - 1].F[0] != guestStates[g - 1].F[0]
                || Math.Abs(hostStates[h - 1].T - guestStates[g - 1].T) > SameStepMs) return false;
            bool hostFirst = host.T < guest.T;
            long first = earlier[at].T, second = Math.Max(host.T, guest.T);
            var (firstSlow, secondSlow) = hostFirst ? (_slowHost.Value, _slowGuest.Value) : (_slowGuest.Value, _slowHost.Value);
            double ahead = _rules["wst"].GlimpseMs + RoundTrip(first);
            // The pictures say how long the cast was in the game's time and how long by the clock. A signature began one frame before the end of Flame Returner on the host, whose
            // throwing picture had just begun once more, and right after it on the guests: 0.68 s by the clock and 0.09 s of the game's time (moments-random 2026-12-29_03-12-18, 59.2 s).
            const int OncePictureMs = 120; // the picture of a volley begins again as it goes, and once more or less by chance
            double Stretch(Recording game, Rec cast, long ends) => Between(game.InOrder("pic", "w" + cast.Key), cast.T + 1, ends + FirstSlowFrameMs)
                .Sum(p => p.Num(PictureClockMs) - p.Num(PictureGameMs));
            double onHost = Stretch(_host, hostStates[h - 1], host.T), onGuest = Stretch(_guest, guestStates[g - 1], guest.T);
            double more = hostFirst ? onGuest - onHost : onHost - onGuest;
            if (more > 0 && Math.Abs(second - first - more) <= OncePictureMs && secondSlow.Any(s => second >= s.From && second <= s.From + s.Ms
                && firstSlow.Any(f => Math.Abs(f.From - s.From) <= SameStepMs && first >= Math.Min(f.From, s.From) - ahead))) return true;
            // The copy had begun a stroke more just before, and it was taken back (PlayerStateSync.EndExtraCast): what was left of the stroke before it is not shown there. In the
            // game's time that is a quarter of a second, and the slow motion comes on top of it (versus-match 2026-12-29_06-06-54, 203.2 s: 0.98 s, 0.72 of them by the slow motion).
            const int RestOfAStrokeMs = 350;
            var (firstGame, slowOfSecond) = hostFirst ? (_host, onGuest - onHost) : (_guest, onHost - onGuest);
            if (slowOfSecond > 0 && second - first - slowOfSecond is >= 0 and <= RestOfAStrokeMs && firstSlow.Any(f => Math.Abs(f.From - first) <= SameStepMs)
                && Between(firstGame.InOrder("xtra", "w" + host.Key), first - FirstSlowFrameMs, first).Any()) return true;
            return secondSlow.Any(s => second >= s.From && second <= s.From + s.Ms + _rules["wst"].GlimpseMs
                && firstSlow.Any(f => Math.Abs(f.From - s.From) <= _rules["slow"].WithinMs && first >= Math.Min(f.From, s.From) - ahead
                    && (first <= f.From || first <= f.From + FirstSlowFrameMs && s.From < f.From && PutOffBySlowMotion(host.T, guest.T))));
        }

        // The host stood still for 1.25 s in a volley as the computer was full, and the wizard was through with it 1.19 s later there (swing-turn-versus 2026-12-30_00-48-33, 126.1 s).
        // Both went from the same cast, begun together, to the same state, and the later one had stood still in it for about as long as it is behind.
        private const int LongestHoldMs = 20000;

        private bool HeldUpInItsCast(List<Rec> hostStates, Rec host, List<Rec> guestStates, Rec guest)
        {
            if (Math.Abs(host.T - guest.T) is < SilentMs or > LongestHoldMs || host.F[0] != guest.F[0] || host.F[0] is not ("Idle" or "Run")) return false;
            int h = IndexIn(hostStates, host), g = IndexIn(guestStates, guest);
            if (h < 1 || g < 1 || hostStates[h - 1].F[0] is "Idle" or "Run" || hostStates[h - 1].F[0] != guestStates[g - 1].F[0]
                || Math.Abs(hostStates[h - 1].T - guestStates[g - 1].T) > SameStepMs) return false;
            bool hostFirst = host.T < guest.T;
            var (game, cast, ends) = hostFirst ? (_guest, guestStates[g - 1], guest.T) : (_host, hostStates[h - 1], host.T);
            double stood = Between(game.Feel("hitchMs"), cast.T, ends).Where(r => r.Num(1) >= SilentMs && r.T - r.Num(1) >= cast.T - SameStepMs).Sum(r => r.Num(1));
            double longer = Math.Abs(host.T - hostStates[h - 1].T - (guest.T - guestStates[g - 1].T));
            return stood > 0 && Math.Abs(longer - stood) <= SilentMs;
        }

        // When a fall stopped the time on the host, and when on the guest.
        private List<(long Host, long Guest)> TimeStops()
        {
            var stops = new List<(long, long)>();
            void Add(IEnumerable<Rec> host, IEnumerable<Rec> guest)
            {
                foreach (var h in host.Where(r => r.F[0] == "Dead"))
                    if (guest.FirstOrDefault(r => r.F[0] == "Dead" && r.T >= h.T) is Rec g) stops.Add((h.T, g.T));
            }
            foreach (var (_, host, guest) in Groups("wst")) Add(host, guest);
            foreach (var (h, g) in _lives)
                if (h != null && g != null && Enemy(h.Id, h.From).Contains("Boss") && !Enemy(h.Id, h.From).Contains("MiniBoss")) Add(h.States, g.States);
            return stops;
        }

        // The other copy is a little late, and a blow that hits both comes before the step could be seen there. Only if
        // it was still in the state from before the step, and that one began, by the latency, so late that the step would have begun
        // after the blow or less than a glimpse before it. Only a short Idle or Run, but of the guest's own wizard, which is
        // ahead of the host's, any that the blow ended.
        private bool CutOffByABlow(List<Rec> shown, Rec step, List<Rec> other, Recording otherGame, bool ownAhead, Dictionary<Rec, Rec> pairOf)
        {
            static bool Blow(Rec r) => r.F[0] is "Hurt" or "Frozen" or "Dead";
            int i = IndexIn(shown, step);
            bool byTheTest = HeldByTheTest(step);
            // A press that the test held for longer than a dash takes: its slide began here before the blow, and both belong to that press (stun-edge 2026-12-30_07-10-35, 39.5 s).
            int first = i, last = i;
            if (ownAhead && byTheTest && SlidesOutOfADash(shown, i + 1)) last = i + 1;
            if (ownAhead && byTheTest && SlidesOutOfADash(shown, i)) first = i - 1;
            if (first < 1 || last + 1 >= shown.Count || Blow(step) || !Blow(shown[last + 1])) return false;
            Rec before = shown[first - 1], blow = shown[last + 1];
            if (!ownAhead && !byTheTest && (step.F[0] is not ("Idle" or "Run") || blow.T - step.T > LongestLostStepMs)) return false;
            int hit = pairOf.TryGetValue(blow, out var sameBlow) ? other.IndexOf(sameBlow) : other.FindIndex(r => r.T > step.T && r.F[0] == blow.F[0]);
            if (hit < 1 || Math.Abs(other[hit].T - blow.T) > LongestTripMs) return false;
            if (ownAhead && StruckAsItWentOn(otherGame, step.T, other[hit].T)) return true;
            if (other[hit - 1].F[0] != before.F[0]) return false;
            if (byTheTest) return true;
            long late = other[hit - 1].T - before.T;
            // A long frame of the other game as that state began here holds it up too, by as much of it as was left (versus-match-chaos 2026-12-28_07-48-49,
            // 116.1 s: 79 ms, of them 54 in a frame of 143 ms).
            return late > 0 && (late <= RoundTrip(step.T) + _rules["wst"].GlimpseMs + LongFrameInItsFall(otherGame, other, hit - 1) + otherGame.HeldUp(before.T, other[hit - 1].T)
                        + LaterOutOfASlowMotion(shown, first - 1, other, hit - 1, ReferenceEquals(otherGame, _host))
                    || ownAhead && late <= LateFromItsPress(shown, first) + OneFrameMs)
                && (ownAhead && NoFrameForAStep(step, other[hit - 1], other[hit]) || step.T + late + (ownAhead ? HeldUp(step) : 0) > other[hit].T - _rules["wst"].GlimpseMs);
        }

        private static bool SlidesOutOfADash(List<Rec> states, int i) => i > 0 && i < states.Count && states[i].F[0] == "PlayerSlide" && IsDash(states[i - 1]);

        // That game stood still in one long frame when this one's wizard cast, and the blow came as it went on. So the press can only have met the blow
        // (versus-match-chaos 2026-12-28_09-12-47, 115.2 s: a frame of 162 ms, the blow 8 ms after it).
        private static bool StruckAsItWentOn(Recording game, long cast, long blow)
        {
            const int NextFrameMs = 17;
            return blow >= cast && game.Feel("hitchMs").Exists(f => f.Num(1) >= SilentMs && f.T - f.Num(1) <= cast && f.T >= cast && blow <= f.T + NextFrameMs);
        }

        // A wizard on its way back from a fall is behind by a long frame that this screen had as the fall began or during it: both take their time from
        // there. Struck as it landed on the host (it had stood for 66 ms), it was still in the last moment of that way here
        // (relics-duel-11 2026-12-28_03-47-26, 144.7 s, a frame of 73 ms; relics-duel-6 of 03-51-27, 179.6 s, one of 72 ms).
        private double LongFrameInItsFall(Recording game, List<Rec> states, int back)
        {
            if (back < 1 || states[back].F[0] != "TeleToLoc" || states[back - 1].F[0] != "Fall") return 0;
            double frame = game.LongestFrame(states[back - 1].T, states[back].T);
            return frame > _rules["feel"].FrameMs ? frame : 0;
        }

        // How much longer than usual the host's answer to the guest's press for this cast took (ms). A computer that is busy sends a press late
        // although the states before went out in time: fault-dropout-2s-on-mid-load-versus 2026-12-28_02-19-37, 79.3 s, no input left the
        // guest for 94 ms, and the answer came after 183 ms instead of 83 to 99.
        private double HeldUp(Rec step)
        {
            const int Enough = 5;
            var its = AnswerTo(step.T, out var answers);
            if (its == null || answers.Count < Enough) return 0;
            return Math.Max(0, its.Num(1) - answers.Select(r => r.Num(1)).OrderBy(x => x).ElementAt(answers.Count / 2));
        }

        private List<Rec>? _answers;

        // The host's answer to the press of the own wizard at this time, and all of them.
        private Rec? AnswerTo(long press, out List<Rec> answers)
        {
            const int PressMs = 50;
            answers = _answers ??= _guest.Of("feel").FindAll(r => r.F[0] == "hostDelayMs");
            return answers.Find(r => Math.Abs(r.T - r.Num(1) - press) <= PressMs);
        }

        // On an uneven line the press can take much longer than the news of the blow took. The answer to this very press says how long: half of that and the frames of both
        // games it was on its way (fault-jitter-50-versus 2026-12-29_15-18-56, 76.4 s: the news took 49 ms, the answer 199, the blow came 118 ms after the press). Only if the
        // line is as slow as that at that time: a host that lets a press lie answers late, too, and that is a fault.
        private bool StillOnItsWay(long press, long blow, int framesMs)
        {
            const double Uneven = 1.5;
            // The answer also waits for a frame of each game, and that is most of it on a short line (relics-duel-11 2026-12-30_12-44-25, 18.1 s: a round trip of 12 ms, the answer after
            // 40. The host read the press one frame before the blow, and a press counts from the next frame on: the blow came 52 ms after it).
            return AnswerTo(press, out _) is Rec its && its.Num(1) <= Uneven * RoundTrip(press) + framesMs && blow <= press + its.Num(1) / 2 + framesMs;
        }

        // stun-edge makes the blow come after the press reached the host and was passed on: the third screen's copy of that wizard starts the
        // dash before it can hear of the blow, which no game does by itself. Only the wizard of the announced press, from its beginning
        // until the copy can have heard, and no further than it dashes in that time.
        private bool DashedBeforeTheHeldBlow(string key, Rec g, double beyond)
        {
            const int HeardMs = 300;
            var said = _host.InOrder("apart").FindAll(r => r.Key == "press" && r.Num(0).ToString("0") == key);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= g.T);
            if (begin < 0 || begin + 1 >= said.Count || said[begin + 1].Num(1) != 0 || g.T > said[begin + 1].T + HeardMs) return false;
            return beyond <= DashUnitsPerMs * (said[begin + 1].T - said[begin].T + RoundTrip(g.T) + TwoFramesMs);
        }

        // And the waves of its channel of air: they come 16 and 116 ms after the dash, and the guest takes the channel away when it hears that its press was refused, a frame after the
        // blow. The press was held for 107 and 116 ms instead of 99, and the second wave came in that very frame (stun-edge 2026-12-30_07-33-57, 41.5 s; -versus 07-36-52, 48.3 s).
        // Two frames of that guest: with one of 36 ms among them it came 63 ms after the blow (stun-edge 2026-12-30_13-29-57, 43.4 s).
        // Only of the dash whose press the test held until the host's blow, and none after the channel is gone.
        private bool WaveOfTheHeldDash(Rec wave) => wave.F[0] == "AirWaveShockwave" && DuringTheHeldDash(wave, _ => true);

        // Whom that dash went through on the guest before the word was here, nobody struck on the host (43.5 s of that run, two dummies). Such a spark was held against the
        // spark of the very blow that ended the dash there, 2.2 units away.
        private bool SparkOfTheHeldDash(string name, Rec spark) => name == "HitSparkEmitter" && LookOfABlowOfTheGuestsOnly(name, spark)
            && DuringTheHeldDash(spark, wizard => _guest.OfItsFrame(_guest.InOrder("hit"), spark.T).Any(hit => hit.F[2] == wizard));

        private bool DuringTheHeldDash(Rec wave, Func<string, bool> by)
        {
            const int AgeMs = 30; // the age is written with two digits
            return _guest.Of("gone").Any(gone =>
            {
                // On the other guest's screen too: its copy had the press before the host's word.
                if (!gone.Key.StartsWith('w') || gone.F[0] != "AirChannel" || gone.F.Length < 4 || gone.F[3] != "1" || !_guest.NotAfter(wave.T, gone.T) || !by(gone.Key)) return false;
                string slot = gone.Key[1..];
                var dash = Between(_guest.InOrder("atk"), gone.T - LongestTripMs, wave.T).FirstOrDefault(a => a.F[0] == gone.Key && a.F[1] == "Dash" && OffItsMaking(gone, gone.Num(2) * 1000, a.T) <= AgeMs);
                if (dash == null) return false;
                var said = _host.InOrder("apart").FindAll(r => r.Key == "press" && r.Num(0).ToString("0") == slot);
                int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= dash.T + RoundTrip(dash.T));
                return begin >= 0 && begin + 1 < said.Count && said[begin + 1] is var let && let.Num(1) == 0 && let.T >= dash.T && gone.T <= let.T + RoundTrip(let.T) + Math.Max(TwoFramesMs, 2 * _guest.LongestFrame(let.T, gone.T))
                    && _host.WithinAFrameOf(_host.InOrder("wst", slot), let.T).Any(IsBlow);
            });
        }

        // The same step on the screen of the one who dashed: that dash is as old as the press was held, not only as a round trip (stun-edge 2026-12-29_15-53-31, 37.2 s:
        // held for 115 ms, 3.9 units). Only that dash, only if the host's blow ended it here within a round trip, no further than it got in its own time, and every place after
        // the blow has to be nearer to the host's than the one before, until it is home within HomeMs.
        private bool OwnDashIntoTheHeldBlow(string key, List<(Rec At, double Off)> ahead)
        {
            const int HomeMs = 200, FrameMs = 20; // LedBack glides for 0.1 s, once the first news after the dash is there
            long from = ahead[0].At.T;
            double trip = RoundTrip(from);
            var said = _host.InOrder("apart").FindAll(r => r.Key == "press" && r.Num(0).ToString("0") == key);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= from + trip);
            if (begin < 0 || begin + 1 >= said.Count || said[begin + 1].Num(1) != 0) return false;
            long held = said[begin].T, blow = said[begin + 1].T;
            var states = _guest.InOrder("wst", key);
            int at = states.FindLastIndex(r => IsDash(r) && r.T <= from + SameFrameMs);
            int struck = SlidesOutOfADash(states, at + 1) ? at + 2 : at + 1; // held for longer than the dash took
            if (at < 0 || struck >= states.Count || states[struck].F[0] is not ("Hurt" or "Frozen")) return false;
            long dash = states[at].T, end = states[struck].T;
            if (dash < held - trip - FrameMs || dash > blow || Math.Abs(end - blow) > trip + TwoFramesMs || ahead[^1].At.T > end + HomeMs) return false;
            if (!_host.InOrder("wst", key).Exists(r => r.F[0] == states[struck].F[0] && Math.Abs(r.T - blow) <= FrameMs)) return false;
            if (ahead.Exists(a => a.Off > DashUnitsPerMs * (Math.Min(a.At.T, end) - dash + FrameMs))) return false;
            var back = ahead.FindAll(a => a.At.T >= end);
            return !back.Where((a, i) => i > 0 && a.Off >= back[i - 1].Off).Any();
        }

        // stun-edge keeps a press of the guest back on the host until a blow has come, and says from when until when (kind "apart").
        private bool HeldByTheTest(Rec step)
        {
            var said = _host.InOrder("apart").FindAll(r => r.Key == "press" && r.Num(0).ToString("0") == step.Key);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= step.T + _rules["wst"].GlimpseMs);
            return begin >= 0 && begin + 1 < said.Count && said[begin + 1].Num(1) == 0 && step.T <= said[begin + 1].T + _rules["wst"].GlimpseMs;
        }

        // Standing or walking for a moment between two other states, which a copy never showed or only part of: it was late already, and went
        // straight on or lost the one message that named the step. Nobody sees that if the copy went from the same state to
        // the same next one, was not there before the host, and is at the host's place then.
        private bool PassedOver(string kind, List<Rec> shown, Rec step, List<Rec> copy, Dictionary<Rec, Rec> pairOf)
        {
            const int LateMs = 50, ClockMs = 30, SampledMs = 100, FrameMs = 20;
            const double SamePlace = 0.5;
            bool Walks(Rec r) => kind == "wst" ? r.F[0] is "Idle" or "Run" : r.F[0] is "Chase" or "Surround" or "Roam" or "GoBack" or "Reposition";
            int from = IndexIn(shown, step), to = from + 1;
            if (kind == "wst" && step.Key == _guest.Slot || !Walks(step)) return false;
            while (from > 0 && Walks(shown[from - 1]) && to < shown.Count && shown[to].T - shown[from - 1].T <= LongestLostStepMs) from--;
            while (to + 1 < shown.Count && Walks(shown[to]) && shown[to + 1].T - shown[from].T <= LongestLostStepMs) to++;
            if (from == 0 || to >= shown.Count) return false;
            // What a long frame of the copy put off was over that much later, and the step may have been as long as that frame (versus-match
            // 2026-12-28_06-29-34, 159.9 s: 116 ms of running, after a frame of 127 ms in the stroke before it).
            double lost = LongestLostStepMs;
            if (kind == "wst" && pairOf.TryGetValue(shown[from - 1], out var putOff) && putOff.T > shown[from - 1].T
                && _guest.LongestFrame(shown[from - 1].T, putOff.T) is var stood && stood > _rules["feel"].FrameMs) lost = Math.Max(lost, stood);
            if (shown[to].T - shown[from].T > lost) return false;
            if (!pairOf.TryGetValue(shown[from - 1], out var before) || !pairOf.TryGetValue(shown[to], out var after)) return false;
            // What it did show in between, for no longer than the host, belongs to the same steps.
            int first = IndexIn(copy, before) + 1, last = IndexIn(copy, after);
            if (last < first || after.T < shown[to].T - ClockMs || after.T - copy[first].T > shown[to].T - shown[from].T) return false;
            for (int i = first, at = from; i < last; i++, at++)
            {
                at = shown.FindIndex(at, to - at, r => r.F[0] == copy[i].F[0]);
                if (at < 0) return false;
            }
            // Less late, it must have gone on at the moment when the step was due there: at most a frame of it was left.
            long late = before.T - shown[from - 1].T;
            if (kind == "wst" && LaterInTheLastRoundOfItsPicture(shown[from], after) is > 0 and var rounds) late = Math.Max(late, rounds);
            // Or its game stood still in one long frame, begun before the word of the step can have been there and ended with what came after the step
            // (versus-match-chaos 2026-12-28_06-38-42, 159.5 s: 99 ms of a knight's walk, a frame of 113 ms).
            // The clocks of two games are a few ms apart: a friend's copy was hit 4 ms before the host's wizard by them, and could show nothing of a step of one frame
            // (spells-versus-chaos-guest 2026-12-28_15-16-01, 137.2 s).
            if (late < LateMs && (late < (kind == "wst" ? -ClockMs : 0) || Math.Abs(after.T - (shown[from].T + late)) > FrameMs)
                && !(kind == "est" && HeldInALongFrame(shown[from].T, after.T, FrameMs))) return false;

            string places = kind == "wst" ? "wiz" : "ene";
            var there = _guest.InOrder(places, step.Key).Find(r => r.T >= after.T && r.T <= after.T + _rules[places].WithinMs);
            long lag = Math.Abs(after.T - shown[to].T) + SampledMs;
            return there != null && DistanceToPath(_host.InOrder(places, step.Key), there, lag, lag) <= SamePlace;
        }

        // Struck five times a second, an enemy takes a step of a few frames between two blows. A guest whose game stood still for a moment shows two blows as one, and
        // from then on its steps are put to others than the host's (moments-3 2026-12-29_02-19-58, 274.9 to 277.7 s: steps of 12 to 67 ms, after a frame of 261 ms).
        // That is no other order, if the blows are the same (SameFlinches), the other screen has such a step between two blows about then, and the guest did
        // stand still in this very run of blows.
        private bool BreathBetweenBlows(List<Rec> shown, Rec step, List<Rec> other, bool onHost)
        {
            const int BreathMs = 100, ApartMs = 1000, FrameMs = 17, LongFrameMs = 200;
            Recording here = onHost ? _host : _guest, there = onHost ? _guest : _host;
            bool Breath(List<Rec> list, Rec r, Recording game)
            {
                int at = IndexIn(list, r);
                if (at < 1 || at + 1 >= list.Count || list[at - 1].F[0] != "Hurt" || list[at + 1].F[0] != "Hurt") return false;
                return list[at + 1].T - r.T - Math.Max(0, game.HeldUp(r.T, list[at + 1].T) - FrameMs) <= BreathMs;
            }
            if (step.F[0] is not ("Chase" or "Surround" or "Roam" or "GoBack" or "Reposition")) return false;
            // After the last blow both go on alike, and the step may last.
            static bool AfterABlow(List<Rec> list, Rec r) => IndexIn(list, r) is > 0 and int at && list[at - 1].F[0] == "Hurt";
            bool Twin(Rec r) => r.F[0] == step.F[0] && (Breath(shown, step, here) ? Math.Abs(r.T - step.T) <= _rules["est"].WithinMs && Breath(other, r, there)
                : AfterABlow(shown, step) && AfterABlow(other, r) && Math.Abs(r.T - step.T) <= BreathMs);
            if (!other.Exists(Twin)) return false;
            List<Rec> states = onHost ? shown : other, copy = onHost ? other : shown;
            var blows = states.FindAll(r => r.F[0] == "Hurt");
            int from = blows.FindLastIndex(r => r.T <= step.T + _rules["est"].WithinMs);
            if (from < 0 || !SameFlinches(states, copy, blows[from])) return false;
            while (from > 0 && blows[from].T - blows[from - 1].T < ApartMs) from--;
            return _guest.HeldUp(blows[from].T, step.T + FrameMs) >= LongFrameMs;
        }

        // The host's enemy began something that was over soon, and the guest's screen stood still in one frame from before a copy could show it until after that. Six orbs of a
        // super summoner charged for 83 ms; the guest's frame of 127 ms began 43 ms after the host's orbs did, and the other guest showed them after 42 ms
        // (enemies-super-2 2026-12-29_16-59-54, 94.2 s).
        private bool OverInALongFrame(List<Rec> states, Rec begun)
        {
            const int CopyMs = 45; // so long after the host's a copy shows a state at the earliest: up to one sending and the way
            int next = IndexIn(states, begun) + 1;
            if (begun.Kind != "est" || next >= states.Count || IsBlow(begun)) return false;
            return _guest.Feel("hitchMs").Exists(frame => begun.T >= frame.T - frame.Num(1) - CopyMs && states[next].T <= frame.T - CopyMs);
        }

        // An aim line goes with its state.
        private bool LineOverInALongFrame(Rec warning)
        {
            if (!IsAimLine(warning) || !warning.F[0].StartsWith('e')) return false;
            string id = warning.F[0].Substring(1);
            var states = _host.InOrder("est", id);
            int i = states.FindLastIndex(r => r.T <= warning.T);
            return i >= 0 && OverInALongFrame(states, states[i]) && !Between(_guest.InOrder("est", id), states[i].T, states[i].T + _rules["est"].WithinMs).Any(r => r.F[0] == states[i].F[0]);
        }

        // Whether one long frame of the guest, begun at most one sending of the host after the first time, ended at the second.
        private bool HeldInALongFrame(long from, long to, int frameMs)
        {
            const int SendMs = 50;
            return _guest.Feel("hitchMs").Exists(r => r.T >= to && r.T <= to + frameMs && r.T - r.Num(1) <= from + SendMs);
        }

        // A guest's enemy flinches when the host says it did. Two blows in one message of the host are one flinch there, and so are two
        // of which the first still waited for the end of the copy's attack (LateAttack): playthrough-earth 2026-12-27_20-30-31, 380.8 s,
        // two blows 110 ms apart. That is no other order. It holds only if, in the whole run of blows around this one, every flinch of the
        // guest stands for one blow of the host or a few right after each other, shortly after the last of them; every blow of the host
        // is stood for, but one that the enemy died of right away; and the health is the host's afterwards.
        private bool SameFlinches(List<Rec> states, List<Rec> copy, Rec around)
        {
            const int HeldMs = 150, SendMs = 50, ClockMs = 30, LagMs = 100, SpanMs = 350, ApartMs = 1000;
            var blows = states.FindAll(r => r.F[0] == around.F[0]);
            int from = blows.FindIndex(r => Math.Abs(r.T - around.T) <= _rules["est"].WithinMs);
            if (from < 0) return false;
            int to = from;
            while (from > 0 && blows[from].T - blows[from - 1].T < ApartMs) from--;
            while (to + 1 < blows.Count && blows[to + 1].T - blows[to].T < ApartMs) to++;
            blows = blows.GetRange(from, to - from + 1);
            // A flinch ahead of the first blow has none to stand for. The pairing would take it for that blow, and a later one would be excused.
            // (The run before ended ApartMs earlier at least, twice as long as a flinch may be late for it.)
            if (copy.Exists(r => r.F[0] == around.F[0] && r.T >= blows[0].T - _rules["est"].WithinMs && r.T < blows[0].T - ClockMs)) return false;
            var shown = copy.FindAll(r => r.F[0] == around.F[0] && r.T >= blows[0].T - ClockMs && r.T <= blows[blows.Count - 1].T + _rules["est"].WithinMs);
            bool Dies(Rec blow) => states.Exists(d => d.F[0] == "Dead" && d.T >= blow.T && d.T <= blow.T + HeldMs + SendMs + LongestHostFrame(blow.T, d.T))
                || By(blow, FellBeforeTheNextSending(blow), "FellBeforeTheNextSending");
            // Or it fell into a pit before the next message, and falls on the guest too (playthrough-loop 2026-12-29_21-47-35, 886.2 s: 34 ms after its third blow).
            bool FellBeforeTheNextSending(Rec blow) => IndexIn(states, blow) + 1 is var n && n < states.Count && states[n].F[0] == "Fall" && states[n].T - blow.T <= SendMs
                && copy.Exists(c => c.F[0] == "Fall" && Math.Abs(c.T - states[n].T) <= LagMs);

            // As everywhere, the time that the guest's screen stood still does not count.
            long Apart(long a, long b) => b <= a ? b - a : b - a - _guest.StoodStill(a, b);

            // tried[i, j]: no way from blow i and flinch j on.
            var tried = new bool[blows.Count + 1, shown.Count + 1];
            bool Fits(int i, int j)
            {
                if (j == shown.Count) return blows.Skip(i).All(Dies);
                if (tried[i, j]) return false;
                tried[i, j] = true;
                for (int last = i; last < blows.Count; last++)
                {
                    if (last > i && (Apart(blows[i].T, blows[last].T) > SpanMs
                        || Apart(blows[last - 1].T, blows[last].T) > HeldMs + SendMs + LongestHostFrame(blows[last - 1].T, blows[last].T))) break;
                    if (shown[j].T - blows[last].T >= -ClockMs && Apart(blows[last].T, shown[j].T) <= HeldMs + LagMs
                        && Apart(blows[i].T, shown[j].T) <= _rules["est"].WithinMs && Fits(last + 1, j + 1)) return true;
                }
                return false;
            }
            if (shown.Count == 0 || !Fits(0, 0)) return false;

            // The last blows of a life may show as the death alone, and then so does the health.
            long end = blows[blows.Count - 1].T;
            if (Dies(blows[blows.Count - 1])) return true;
            var health = _host.InOrder("hp", "e" + around.Key).FindLast(r => r.T <= end + ClockMs);
            // It is written only when it changes, and one that a test keeps alive stays at 1: then what the guest had before the last blow counts (spells-water 2026-12-28_17-18-59, 41.3 s).
            var theirs = _guest.InOrder("hp", "e" + around.Key);
            return health == null || health.F[0] == "1" && theirs.FindLast(r => r.T < end - ClockMs)?.F[0] == "1"
                || theirs.Exists(r => r.F[0] == health.F[0] && r.T >= end - ClockMs && r.T <= end + _rules["est"].WithinMs);
        }

        // rooms-lightning-2 2026-12-27_22-53-27, 85.7 s: a card brings an enemy that lies there for about a second, on each screen by its own
        // clock. After long frames the guest's lancer got up a quarter of a second late, and took what the host's did by then: a chase of 140 ms
        // was over. Only steps between the host's getting up and the guest's, only with "wake" in both recordings, and only if the
        // guest's got up within the limit of est and then did what the host's was doing.
        private bool OverBeforeItWoke(List<Rec> shown, Rec step, List<Rec> copy, Dictionary<Rec, Rec> pairOf, long within)
        {
            const int FrameMs = 20; // it is recorded in the mod's turn, the state as it begins
            static bool Walks(Rec r) => r.F[0] is "Chase" or "Surround" or "Roam" or "GoBack" or "Reposition";
            if (!Walks(step)) return false;
            // The numbers begin again with each floor.
            if (_host.InOrder("wake", step.Key).Find(r => r.T >= shown[0].T - FrameMs) is not { } up) return false;
            if (copy.Count == 0 || _guest.InOrder("wake", step.Key).Find(r => r.T >= copy[0].T - FrameMs) is not { } late) return false;
            if (step.T < up.T - FrameMs || late.T - up.T > within) return false;
            int next = IndexIn(shown, step) + 1;
            while (next < shown.Count && Walks(shown[next]) && !pairOf.ContainsKey(shown[next])) next++;
            if (next >= shown.Count || shown[next].T > late.T) return false;
            return pairOf.TryGetValue(shown[next], out var taken) && copy.Find(r => r.T >= late.T - FrameMs) == taken;
        }

        private const string Arena = "PvPArena";

        // Blows can fall so close together that the other screen shows two of them as one. For each entry that is
        // part of such a series: how many of the series may be missing there, one for each such pair. None if all are there.
        private static Dictionary<Rec, int[]> Repeats(List<Rec> states, int glimpseMs, Func<long, long, double>? sentLate, Func<Rec, bool> isThere)
        {
            var spare = new Dictionary<Rec, int[]>();
            int[] series = new int[1];
            for (int i = 0; i < states.Count; i++)
            {
                bool goesOn = i > 0 && states[i].F[0] == states[i - 1].F[0];
                if (!goesOn) series = new int[1];
                else if (states[i].T - states[i - 1].T < glimpseMs + (sentLate?.Invoke(states[i - 1].T, states[i].T) ?? 0)) series[0]++;
                spare[states[i]] = series;
            }
            foreach (var all in spare.GroupBy(s => s.Value, s => s.Key).Where(g => g.All(isThere))) all.Key[0] = 0;
            return spare;
        }

        private const int MostGlimpses = 3, FlickerMs = 1000;

        // One glimpse is nothing, but more than that many within a second can be seen. The first of each such stretch.
        private static IEnumerable<Rec> Flickers(List<Rec> glimpses)
        {
            for (int i = 0; i + MostGlimpses < glimpses.Count; i++)
            {
                if (glimpses[i + MostGlimpses].T - glimpses[i].T >= FlickerMs) continue;
                yield return glimpses[i];
                while (i + 1 < glimpses.Count && glimpses[i + 1].T - glimpses[i].T < FlickerMs) i++;
            }
        }

        // For the next round of a match the host's game gets the wizards up in three frames, and the guests show all of them in one when the last is there.
        // So what the host's game stood still in between makes the first ones late here (versus-match-chaos 2026-12-28_09-12-47, 232.5 s: two frames of 289 and
        // 366 ms after the second of four).
        private bool ComeTogether(Rec here)
        {
            var slots = _guest.Of("wst").Select(r => r.Key).Distinct().ToList();
            return here.F[0] == "Idle" && slots.Count > 1
                && slots.TrueForAll(slot => _guest.InOrder("wst", slot).Exists(r => r.F[0] == "Idle" && Math.Abs(r.T - here.T) <= SameFrameMs));
        }

        // When the host's game had got the last of them up, but only as far as its own long frames made that late: the guests hear of the wizards when all stand. Two frames of 54 and 208 ms made
        // the first two 0.53 s late on a guest whose own frame took 249 ms, neither of them a stall (versus-result 2026-12-31_17-12-54, 47.9 s; the bells fell within 15 ms of each other).
        private long LastOneUp(Rec first, Rec here)
        {
            long last = first.T;
            foreach (string slot in _guest.Of("wst").Select(r => r.Key).Distinct())
            {
                if (_host.InOrder("wst", slot).Find(r => r.F[0] == "Idle" && r.T >= first.T - SameFrameMs) is not { } up || up.T > here.T) return first.T;
                last = Math.Max(last, up.T);
            }
            double stood = 0, until = first.T;
            foreach (var frame in _host.Feel("hitchMs").Where(f => f.T > first.T && f.T - f.Num(1) < last))
            {
                stood += Math.Max(0, Math.Min(last, frame.T) - Math.Max(until, frame.T - frame.Num(1)));
                until = Math.Max(until, frame.T);
            }
            return first.T + (long)stood;
        }

        private double LongestHostFrame(long from, long to) => _host.LongestFrame(from, to);

        private void Sequence(string kind, List<Rec> host, List<Rec> guest, string who, string verb,
                              long? hostGone = null, long? guestGone = null, long guestFrom = long.MinValue)
        {
            const int MostSkipped = 40;
            int tol = _rules[kind].WithinMs;
            List<List<Rec>> hostGlimpses = new List<List<Rec>>(), guestGlimpses = new List<List<Rec>>();
            if (kind == "wst")
            {
                // The two halves of such a run are one.
                var shown = guest;
                var breaks = Enumerable.Range(0, shown.Count).Where(i => By(shown[i], BreakWhileAhead(shown, shown[i], host, _host))).ToList();
                if (breaks.Count > 0) guest = shown.Where((_, i) => !breaks.Contains(i) && !breaks.Contains(i - 1)).ToList();
            }
            if (kind == "wst")
            {
                host = host.FindAll(r => !By(r, OneTooManyThatEnded(r, _host)));
                guest = guest.FindAll(r => !By(r, OneTooManyThatEnded(r, _guest)));
                guest = guest.FindAll(r => !By(r, StoodUpBeforeTheReset(guest, r, host)));
                DropBlowsWhoseWordWasLost(host);
                DropBlowsShownAfterAStall(host, guest);
            }
            // Before all rules that go by the order of the states: they all see the same.
            if (kind == "est") (host, guest) = WithoutTheHostsToAndFro(host, guest, who);
            List<Rec> allHost = host, allGuest = guest;
            bool CutOff(Rec r) => kind == "wst" && r.Key == _guest.Slot && r.F[0] is "Idle" or "Run" && CastIntoAStun(r.T, pitToo: false);
            HashSet<Rec> ShortOf(List<Rec> list, long? gone) => new HashSet<Rec>(list.Where((_, i) => Short(list, i, gone, _rules[kind].GlimpseMs)));
            HashSet<Rec> hostShort = ShortOf(host, hostGone), guestShort = ShortOf(guest, guestGone);
            // Its last state before its death, which no copy waits for: the state itself comes as late as always, so one that was shorter than that way and a
            // sending never shows (attack-meets 2026-12-28_03-37-30, 538.1 s: 68 ms). A copy that did show it is compared as before.
            if (kind == "est" && host.Count > 0 && host[^1] is { } last && last.F[0] != "Dead" && hostGone is long died && died >= last.T
                && died - last.T < _rules[kind].GlimpseMs + Math.Min(_usualLag.Value, SameStepMs)) hostShort.Add(last);
            var isShort = new HashSet<Rec>(hostShort.Concat(guestShort));
            // The guest's own wizard is ahead with what it does and behind with what is done to it.
            bool guestBehind = kind != "wst" || (host.FirstOrDefault() ?? guest.FirstOrDefault())?.Key != _guest.Slot;
            var pairOf = Counterparts(host, hostShort, guest, guestShort, guestBehind);
            if (kind == "wst" && guest.FindAll(r => By(r, BeforeALateBlow(r, allGuest, pairOf, allHost))) is { Count: > 0 } late)
            {
                // Without that step the two blows follow each other on both sides, and the second is not taken for one that the guest lacks.
                allGuest = guest = guest.FindAll(r => !late.Contains(r));
                guestShort = ShortOf(guest, guestGone);
                isShort = new HashSet<Rec>(hostShort.Concat(guestShort));
                pairOf = Counterparts(host, hostShort, guest, guestShort, guestBehind);
            }
            if (kind == "wst" && host.FindAll(r => By(r, BetweenTwoBlowsOfOneFrame(r, allHost, pairOf, allGuest))) is { Count: > 0 } between)
            {
                allHost = host = host.FindAll(r => !between.Contains(r));
                hostShort = ShortOf(host, hostGone);
                isShort = new HashSet<Rec>(hostShort.Concat(guestShort));
                pairOf = Counterparts(host, hostShort, guest, guestShort, guestBehind);
            }
            if (kind == "wst" && host.ToList() is var kept)
            {
                DropStepsBehindALateStroke(kept, guest, pairOf);
                if (kept.Count < host.Count)
                {
                    allHost = host = kept;
                    hostShort = ShortOf(host, hostGone);
                    isShort = new HashSet<Rec>(hostShort.Concat(guestShort));
                    pairOf = Counterparts(host, hostShort, guest, guestShort, guestBehind);
                }
            }
            if (kind == "wst")
            {
                List<Rec> hostAll = host, guestAll = guest;
                // A longer one that finds no partner is judged further on (ReportSkipped), where the other rules for it are.
                bool IsAGlimpse(List<Rec> all, Rec r) => IndexIn(all, r) + 1 is var n && n < all.Count && all[n].T - r.T < _rules[kind].GlimpseMs;
                // Too long for a glimpse and without a partner: the walk took the next stand for such a one's, and the blow between was left over. An own cast over just before a blow, and a run
                // of 66 ms in a frame of 82 ms of the host with a stand of 51 ms after it (versus-match 2027-01-01_08-54-58, 311.6 s), so they go before it. Only what led to a blow of both screens.
                bool Alone(List<Rec> all, Rec r) => IsStep(r) && !IsAGlimpse(all, r) && !pairOf.ContainsKey(r) && all.Skip(IndexIn(all, r) + 1).SkipWhile(IsStep).FirstOrDefault() is { } blow && IsBlow(blow)
                    && pairOf.ContainsKey(blow);
                // A stand alone that is longer than the frame stays a difference (AGuestMayStandBeforeABlowThatALongFrameHeldBack).
                bool RunBetweenStands(List<Rec> all, Rec r) => IndexIn(all, r) - (r.F[0] == "Run" ? 0 : 1) is var run && run > 0 && run + 1 < all.Count && all[run].F[0] == "Run"
                    && all[run - 1].F[0] == "Idle" && all[run + 1].F[0] == "Idle";
                var hostWaits = host.FindAll(r => By(r, StoodUntilThePressCame(r, hostAll, guestAll)) || By(r, RanUntilThePressCame(hostAll, r, guestAll)) || kind == "wst" && By(r, SwungOnAsItsPlayersGameStood(r))
                    || IsAGlimpse(hostAll, r) && By(r, BehindByItsLongFrames(kind, hostAll, r, guestAll, _guest)) || Alone(hostAll, r) && RunBetweenStands(hostAll, r) && By(r, LostInAStall(hostAll, r, guestAll, _guest)));
                var guestWaits = guest.FindAll(r => By(r, StoodUntilThePressCame(r, guestAll, hostAll)) || By(r, RanBeforeItsCastCame(guestAll, r, hostAll))
                    || !MadeUpForALateCast(guestAll, r, hostAll, _host) && By(r, BehindByItsLongFrames(kind, guestAll, r, hostAll, _host))
                    || Alone(guestAll, r) && (By(r, OverJustBeforeTheBlow(r, guestAll, pairOf, hostAll)) || RunBetweenStands(guestAll, r) && By(r, LostInAStall(guestAll, r, hostAll, _host))));
                hostWaits.AddRange(host.FindAll(r => By(r, GoesWithItsStand(hostAll, r, hostWaits, guestAll, _guest, pairOf))));
                guestWaits.AddRange(guest.FindAll(r => By(r, GoesWithItsStand(guestAll, r, guestWaits, hostAll, _host, pairOf))));
                if (hostWaits.Count + guestWaits.Count > 0)
                {
                    allHost = host = host.FindAll(r => !hostWaits.Contains(r));
                    allGuest = guest = guest.FindAll(r => !guestWaits.Contains(r));
                    hostShort = ShortOf(host, hostGone);
                    guestShort = ShortOf(guest, guestGone);
                    isShort = new HashSet<Rec>(hostShort.Concat(guestShort));
                    pairOf = Counterparts(host, hostShort, guest, guestShort, guestBehind);
                }
            }
            if (kind == "wst")
                foreach (var (there, here) in SeriesInOrder(allHost, allGuest))
                {
                    if (pairOf.TryGetValue(there, out var other) && other == here) continue;
                    By(here, true, nameof(SeriesInOrder));
                    foreach (var one in new[] { there, here })
                        if (pairOf.Remove(one, out var was)) pairOf.Remove(was);
                    pairOf[there] = here;
                    pairOf[here] = there;
                }
            // Both screens show this stand and the blow that ended it. The host's lasted 49 ms and went as a glimpse, the guest's own 59 ms: it had no partner any more, took the next stand for it, and that
            // one was then "in a different order" (versus-match 2026-12-31_21-37-36, 168.8 s: every state alike on both).
            bool EndedByTheSameBlow(Rec there, Rec here)
            {
                int h = IndexIn(allHost, there) + 1, g = IndexIn(allGuest, here) + 1;
                return h < allHost.Count && g < allGuest.Count && IsBlow(allHost[h]) && allHost[h].F[0] == allGuest[g].F[0] && pairOf.TryGetValue(allHost[h], out var its) && its == allGuest[g];
            }
            Dictionary<Rec, int[]> hostRepeats = Repeats(host, _rules[kind].GlimpseMs, kind == "est" ? LongestHostFrame : null, pairOf.ContainsKey),
                                   guestRepeats = Repeats(guest, _rules[kind].GlimpseMs, null, pairOf.ContainsKey);
            var hostGoesOn = new Dictionary<Rec, Rec>();
            (host, guest) = (Seen(host, guest, isShort, pairOf,
                                  r => pairOf.TryGetValue(r, out var g) && !guestShort.Contains(g) && (!CutOff(g) || By(g, EndedByTheSameBlow(r, g))),
                                  _rules[kind], kind == "est" ? LongestHostFrame : null, hostGlimpses, hostGoesOn),
                             Seen(guest, host, isShort, pairOf,
                                  r => pairOf.TryGetValue(r, out var h) && !hostShort.Contains(h), _rules[kind], null, guestGlimpses, new Dictionary<Rec, Rec>()));
            // Two stands of the host's with a glimpse between them are one. Not if the guest has both of them as two, with nothing between but a cast into a stun of the host's (CastIntoAStun): then the second
            // had no partner, and it was "in a different order" (versus-match 2026-12-29_00-31-13, 204.5 s: an Ice Chakram of 55 ms; the blow that ended it went with a long frame, BlowAfterAStall).
            bool ApartByACastIntoAStun(Rec r, Rec before)
            {
                if (kind != "wst" || !pairOf.TryGetValue(r, out var its) || !pairOf.TryGetValue(before, out var itsBefore)) return false;
                int from = guest.IndexOf(itsBefore), to = guest.IndexOf(its);
                return from >= 0 && to > from + 1 && guest.GetRange(from + 1, to - from - 1).TrueForAll(x => x.Key == _guest.Slot && IsCast(x) && CastIntoAStun(x.T, pitToo: true));
            }
            if (hostGoesOn.Where(x => By(x.Key, ApartByACastIntoAStun(x.Key, x.Value))).Select(x => x.Key).ToHashSet() is { Count: > 0 } two)
            {
                two.UnionWith(host);
                host = allHost.FindAll(two.Contains);
            }
            // A state of the host's that lasted one picture, and that a long one, was over before a message went out. Its two states around it are one then. The guest never heard of it, but of a
            // new number, and entered the state anew that it was in: without a partner (spells-fire 2027-01-01_19-27-02, 59.4 s: a knight went back for one picture of 81 ms).
            bool EnteredAnewWhereTheHostsGoesOn(Rec r)
            {
                int i = IndexIn(allGuest, r);
                return i > 0 && allGuest[i - 1].F[0] == r.F[0] && pairOf.TryGetValue(r, out var its) && hostGoesOn.TryGetValue(its, out var before)
                    && !host.Contains(its) && pairOf.TryGetValue(allGuest[i - 1], out var itsBefore) && itsBefore == before;
            }
            if (kind == "est") guest = guest.FindAll(r => !By(r, EnteredAnewWhereTheHostsGoesOn(r)));
            List<List<Rec>>? hostFlickers = null; // with all that the host's did, for a guest that did the same
            if (kind == "est")
            {
                var torn = TornBursts();
                foreach (var glimpses in hostGlimpses) glimpses.RemoveAll(r => torn.Any(b => r.T > b.From.T && r.T < b.To.T)); // the first stays: one glimpse
                // A guest that shows such a burst late, and changes no more often than the host's did, flickers with it and not by itself (versus-match-chaos
                // 2026-12-28_07-10-44, 39.9 s: seven changes on the host, six on two guests).
                foreach (var b in torn)
                {
                    bool Its(Rec r) => r.T > b.From.T && r.T < b.To.T + SameStepMs && (r.F[0] == "Chase" || r.F[0] == b.Other);
                    if (allGuest.Count(Its) <= b.Changes + 1) // with the one that it began in
                        foreach (var glimpses in guestGlimpses) glimpses.RemoveAll(r => By(r, Its(r), "FlickersWithTheHosts"));
                }
                foreach (var (from, to, changes, other) in torn.Where(b => Time.Steady(b.From.T, tol)))
                    Warnings.Add($"{who}host changed between Chase and {other} {changes} times in {to.T - from.T} ms at {Words.Sec(from.T - _host.First)}, "
                        + "which is the game's own fault and no guest can show");
                hostFlickers = hostGlimpses; // but the first of a torn burst only: a guest that changes more often than the host's did flickers
                hostGlimpses = hostGlimpses.ConvertAll(AsSent).ConvertAll(OneWayForward);
                foreach (var glimpses in hostGlimpses) glimpses.RemoveAll(r => By(r, ChaseStoppedForOnePicture(allHost, r, allGuest)));
            }
            if (kind is "wst" or "est")
            {
                // A state left in the very frame in which it began was in no picture (versus-match 2026-12-28_01-06-41, 278.5 s: a wizard began to run and was
                // hit within 1 ms). It is no glimpse, on either side. Of an enemy too: a mage that finds no other place goes Reposition, Idle, Reposition in one frame
                // (ground-aims 2026-12-29_20-21-48, 38.7 s).
                static void Undrawn(List<List<Rec>> glimpses, List<Rec> all) =>
                    glimpses.ForEach(l => l.RemoveAll(r => IndexIn(all, r) + 1 is int next && next < all.Count && all[next].T - r.T <= SameFrameMs));
                Undrawn(hostGlimpses, allHost);
                Undrawn(guestGlimpses, allGuest);
            }
            // The rules below take glimpses out of the count of the screen that showed them. That screen showed them all the same: as the witness for the other one
            // they stay. Else two screens with the same steps were told as a flicker of one (versus-match-air 2027-01-02_14-03-42, 150.9 s: Idle, Run, Idle,
            // Axe within 66 ms on the host and on two guests; the host's Run and Idle were one glimpse by OneGlimpseOfSteps, the guests' three were told).
            var hostShowed = hostGlimpses.ConvertAll(l => l.ToList());
            var guestShowed = guestGlimpses.ConvertAll(l => l.ToList());
            if (kind == "wst")
            {
                // One that lay within one long frame of the other game could not be shown there: it says nothing about a flicker (versus-match
                // 2026-12-28_05-10-35, 304.6 s: three blows in 0.25 s, 17 ms between two of them in a frame of 136 ms).
                void Unshowable(List<List<Rec>> glimpses, List<Rec> all, Recording other) =>
                    glimpses.ForEach(l => l.RemoveAll(r => By(r, IndexIn(all, r) + 1 is int next && next < all.Count && other.InOneFrame(r.T, all[next].T), "Unshowable")));
                Unshowable(hostGlimpses, allHost, _guest);
                Unshowable(guestGlimpses, allGuest, _host);
                hostGlimpses = hostGlimpses.ConvertAll(l => OneGlimpseOfSteps(l, allHost, allGuest));
                guestGlimpses.ForEach(l => l.RemoveAll(r => By(r, RanOnTheSpot(allGuest, r, allHost))));
                guestGlimpses.ForEach(l => l.RemoveAll(r => By(r, RanUntilItHeard(allGuest, r, allHost))));
            }
            ReportFlicker("host", hostGlimpses, guestShowed);
            // What counts as less on the host is still there: a guest that showed all of it does not flicker alone (each recording compared with itself, 2026-12-28).
            ReportFlicker("guest", guestGlimpses, hostFlickers ?? hostShowed);
            // A state of an enemy or a wizard that was due while the later game stood still in one long frame can only begin after it: that frame does not count.
            // (relics-duel-11 2026-12-27_23-51-19, 143.1 s: 747 ms of the host, in which its wizard's stun ended.)
            bool InTime(Rec h, Rec g)
            {
                long apart = Math.Abs(h.T - g.T);
                if (apart <= tol || kind == "room") return apart <= tol;
                if (kind == "wst" && h.T < g.T && ComeTogether(g) && Math.Max(_host.WentOn(h.T), LastOneUp(h, g)) is var on && on > h.T && on < g.T)
                    return By(g, g.T - on - _guest.StoodStill(on, g.T) <= tol, "ComeTogether");
                if (apart - (h.T < g.T ? _guest.StoodStill(h.T, g.T) : _host.StoodStill(g.T, h.T)) <= tol) return true;
                return kind == "est" && By(g, ToldAfterAStand(h, g, allHost, allGuest));
            }
            bool Same(int a, int b) => a < host.Count && b < guest.Count && host[a].F[0] == guest[b].F[0] && InTime(host[a], guest[b]);

            // The same state a few ms longer on one side is a glimpse only on the other, and then what is left does
            // not fit. No difference if both sides showed exactly the same between two places that do.
            bool SameWithGlimpses(Rec? hostFrom, Rec? guestFrom, Rec? hostTo, Rec? guestTo)
            {
                static List<Rec> Between(List<Rec> all, Rec? from, Rec? to)
                {
                    int first = from == null ? 0 : IndexIn(all, from) + 1;
                    return all.GetRange(first, (to == null ? all.Count : IndexIn(all, to)) - first);
                }
                List<Rec> a = Between(allHost, hostFrom, hostTo), b = Between(allGuest, guestFrom, guestTo);
                return a.Count == b.Count && a.Zip(b).All(p => p.First.F[0] == p.Second.F[0] && InTime(p.First, p.Second));
            }

            int h = 0, g = 0;
            // A cast that its player pressed just before a blow of the host's, of which nothing was known yet: the host's never began it. On that player's screen the blow ends it, on the
            // others' the host's word that he stands does. The host's wizard can act on a press a round trip and three frames after it (one to send, one to take, one to act), or once its long
            // frame is over. In versus-match 2026-12-30_14-17-43 a guest's casts began 26 ms before the host's (the middle of 160; 39 ms at nine in ten). Its blows came 38 ms after the press
            // at 185.9 s, and 57 ms after it at 175.9 s, with a frame of 46 ms between.
            bool Prevented(Rec r)
            {
                const int ToActMs = 50;
                int at = IndexIn(allGuest, r);
                if (kind != "wst" || at < 1 || at + 1 >= allGuest.Count || !IsCast(r) || allGuest[at - 1].F[0] is not ("Idle" or "Run")) return false;
                if (Between(allHost, r.T - tol, r.T + tol).Any(there => there.F[0] == r.F[0])) return false;
                var next = allGuest[at + 1];
                if (r.Key == _guest.Slot)
                    return IsBlow(next) && pairOf.TryGetValue(next, out var blow) && blow.T - r.T <= RoundTrip(r.T) + Math.Max(ToActMs, _host.LongestFrame(r.T, blow.T));
                return next.F[0] == "Idle" && next.T - r.T <= RoundTrip(r.T) + TwoFramesMs && Between(allHost, r.T - LongestTripMs, r.T).Any(IsBlow);
            }

            // Such a cast splits a stand between two blows that is short anyway. So other parts of it are glimpses here than on the host, and the wrong stand was taken for the pair: the blow
            // between was left over. After such a cast comes the next place where the two are a pair, if nothing is passed over but such casts and what the other side has too and left out
            // as a glimpse.
            (int Host, int Guest)? PlaceAfterPrevented()
            {
                const int SoonMs = 700;
                if (kind != "wst" || g >= guest.Count || !Between(allGuest, guest[g].T - SoonMs, guest[g].T + SoonMs).Any(Prevented)) return null;
                bool LeftOut(List<Rec> one, int at, List<Rec> other) => pairOf.TryGetValue(one[at], out var its) && !other.Contains(its);
                for (int skip = 0; skip <= MostSkipped; skip++)
                    for (int a = 0; a <= skip; a++)
                        if (Same(h + a, g + skip - a) && pairOf.TryGetValue(guest[g + skip - a], out var its) && its == host[h + a]
                            && Enumerable.Range(h, a).All(i => LeftOut(host, i, guest)) && Enumerable.Range(g, skip - a).All(i => Prevented(guest[i]) || LeftOut(guest, i, host)))
                            return (a, skip - a);
                return null;
            }

            // What the host's did before the guest had a copy is none of the blows of a series that the guest may lack.
            bool Early(Rec r) => guestFrom != long.MinValue && r.T < guestFrom - tol;

            // The walk takes the nearest place where both go on alike, and there an entry can stand for the partner of another one. What it then leaves over has its partner on the other screen, in
            // time and in the same order (Counterparts): Hurt, Idle, Hurt, Idle on both, and the first stand was "in a different order" (GlimpsePairTests: a part of moments-1 2026-12-30_00-21-38, 335.8 s). Such a row waits for the
            // next place where the walk meets a pair. Pairs keep their order, so what lies between two of those places is closed. The row goes only if every state in there has its partner:
            // with a single one that only one screen shows, also one that a rule has a reason for, the row stays as it was.
            var waiting = new List<(long T, string Text, Rec Left)>();
            int closedHost = 0, closedGuest = 0;
            bool OnBoth(Rec r, bool isHost) => pairOf.TryGetValue(r, out var its) && (isHost ? guest : host).Contains(its) && (isHost ? InTime(r, its) : InTime(its, r));
            void CloseStretch(int toHost, int toGuest)
            {
                if (waiting.Count > 0)
                {
                    bool allThere = host.GetRange(closedHost, toHost - closedHost).TrueForAll(r => OnBoth(r, true)) && guest.GetRange(closedGuest, toGuest - closedGuest).TrueForAll(r => OnBoth(r, false));
                    foreach (var (t, text, left) in waiting)
                        if (!By(left, allThere, "AllOnBothScreens")) Report(kind, t, text);
                    waiting.Clear();
                }
                (closedHost, closedGuest) = (toHost, toGuest);
            }

            Rec? lastHost = null, lastGuest = null; // the last two that fitted
            while (h < host.Count || g < guest.Count)
            {
                if (PlaceAfterPrevented() is var (onHosts, onGuests) && onHosts + onGuests > 0)
                {
                    By(guest[g], true, "PreventedBetweenTwoBlows");
                    ReportSkipped(new List<Rec>(), guest.GetRange(g, onGuests).FindAll(Prevented)); // the cast itself is still a matter of the rules for such casts
                    h += onHosts;
                    g += onGuests;
                }
                // First the blows of a series that the other side may lack. Else the next blow there is taken for them,
                // and what lies between is left over.
                if (!Same(h, g) && (g == guest.Count || !CutOff(guest[g])) && h < host.Count && !Early(host[h]) && Spare(host, h, hostRepeats)) { h++; continue; }
                if (!Same(h, g) && Spare(guest, g, guestRepeats)) { g++; continue; }
                // Two series with a step between them that the guest passed over are one there. Then the blows that the
                // first lacks would be taken from the second.
                if (kind == "est" && Same(h, g) && !pairOf.ContainsKey(host[h]) && pairOf.TryGetValue(guest[g], out var later) && later != host[h]
                    && IndexIn(host, later) > h && hostRepeats[host[h]][0]-- > 0) { h++; continue; }

                // The one that comes now has its counterpart a little further on, past states that have none: those are what did not match. The nearest
                // place would pass over this one instead and then miss both halves of the pair (spells-chaos 2026-12-28_14-18-23, 79.0 s: a freeze 15 ms
                // into a stun, and the next stun within the limit of the first).
                if (kind == "est" && !Same(h, g) && (Ahead(host, h, guest, g) is > 0 and var onHost && Same(h + onHost, g)))
                {
                    ReportSkipped(host.GetRange(h, onHost), new List<Rec>());
                    h += onHost;
                    continue;
                }

                // The nearest place where both go on alike; what is skipped to get there did not match. Of two that are
                // equally near, the one that keeps the distance of the last pair: a guest shows all of it about equally late.
                int skipHost = -1, skipGuest = -1;
                long lag = lastHost != null && lastGuest != null ? lastGuest.T - lastHost.T : 0;
                long OffLag(int a, int b) => Math.Abs(guest[b].T - host[a].T - lag);
                // Before that the one for which only such states are passed over as the other side has too and that were left out there as a glimpse. The lag of the last pair misleads where the
                // guest's own wizard goes over from what it does (ahead of the host) to what is done to it (behind): an Idle of 49 ms there and 50 here was taken for the next one, and
                // the blow between them was left over (versus-match 2026-12-30_18-37-54, 212.3 s).
                bool LeftOutThere(List<Rec> one, int at, List<Rec> other) => pairOf.TryGetValue(one[at], out var its) && !other.Contains(its);
                bool OnlyGlimpses(int a, int b) => kind == "wst" && Enumerable.Range(h, a - h).All(i => LeftOutThere(host, i, guest)) && Enumerable.Range(g, b - g).All(i => LeftOutThere(guest, i, host));
                // Nor may one pass over a blow that is a pair with the one that the other side has right there, if the other place does not. The copy of a friend's wizard was 0.16 s behind after a long
                // frame, and that lag made a Run the counterpart of one two blows later, by 3 ms (versus-match 2026-12-30_14-17-43, 70.4 s: runs of 50 and 51 ms, one of them left out).
                // Only if the last pair was a cast that a frame of 0.1 s or more had held back on this guest: then its lag says nothing about what comes next.
                const int HeldBackMs = 100;
                bool lagOfALongFrame = kind == "wst" && lag > HeldBackMs && IsCast(lastGuest!) && _guest.LongestFrame(lastHost!.T - lag, lastGuest!.T) >= HeldBackMs;
                bool HasItsOwn(List<Rec> one, int i, List<Rec> other, int from) => IsBlow(one[i]) && pairOf.TryGetValue(one[i], out var its) && other.IndexOf(its) is var at && at >= from && at <= from + MostSkipped;
                bool PassesABlow(int a, int b) => lagOfALongFrame && (Enumerable.Range(h, a - h).Any(i => HasItsOwn(host, i, guest, g)) || Enumerable.Range(g, b - g).Any(i => HasItsOwn(guest, i, host, h)));
                bool Nearer(int a, int b, int a2, int b2) => OnlyGlimpses(a, b) != OnlyGlimpses(a2, b2) ? OnlyGlimpses(a, b)
                    : PassesABlow(a, b) != PassesABlow(a2, b2) ? !PassesABlow(a, b) : OffLag(a, b) < OffLag(a2, b2);
                for (int skip = 0; skip <= MostSkipped && skipHost < 0; skip++)
                    for (int a = 0; a <= skip; a++)
                        if (Same(h + a, g + skip - a) && (skipHost < 0 || Nearer(h + a, g + skip - a, h + skipHost, g + skipGuest)))
                            (skipHost, skipGuest) = (a, skip - a);

                if (skipHost == 0 && skipGuest == 0) { By(guest[g], kind != "room" && Math.Abs(host[h].T - guest[g].T) > tol, "LateByAStall"); lastHost = host[h++]; lastGuest = guest[g++]; if (pairOf.TryGetValue(lastHost, out var partner) && partner == lastGuest) CloseStretch(h, g); continue; }
                bool same = skipHost >= 0 && SameWithGlimpses(lastHost, lastGuest, host[h + skipHost], guest[g + skipGuest]);
                if (skipHost < 0)
                {
                    // Nothing ahead fits. Settle one entry of each side if they are close in time, else the earlier one.
                    long apart = h == host.Count ? long.MaxValue : g == guest.Count ? long.MinValue : host[h].T - guest[g].T;
                    skipHost = apart <= 4L * tol ? 1 : 0;
                    skipGuest = apart >= -4L * tol ? 1 : 0;
                }
                if (!same) ReportSkipped(host.GetRange(h, skipHost), guest.GetRange(g, skipGuest));
                h += skipHost;
                g += skipGuest;
            }
            CloseStretch(host.Count, guest.Count);

            // What the host's enemy began while the guest's screen stood still, and either ended in that time too,
            // or the guest's copy is in that state after it (it may never have left it).
            // A test kept this very state back on the guest on purpose, so it was short there or not at all. The test says itself what must show all the same.
            bool HeldBackByTheTest(Rec r)
            {
                const int LongestHoldMs = 500;
                return _guest.Of("held").Exists(x => x.Key == r.Key && x.F[0] == r.F[0] && x.T - r.T is >= -20 and <= LongestHoldMs);
            }

            // The host's enemy began the same thing anew before the message of the first beginning was here: the game gives the orbs of a super summoner their attack twice, once as he
            // lets them go and once at their places (SuperSummonerBlastState.QueueAttackState; playthrough-fire 2026-12-29_21-30-33, 868.0 s: 85 ms apart). The guest began it once, with the
            // second, so it goes on for as long. Only of such an orb, if nothing of a frame's length lay between the two, and the guest's one is the second and not the first.
            bool BegunAnew(Rec r)
            {
                if (r.F[0] != "Attack" || PrefabOf(r.Key, r.T)?.EndsWith("Familiar", StringComparison.Ordinal) != true) return false;
                bool Twice(int one)
                {
                    int two = one + 1;
                    while (two < allHost.Count && allHost[two].F[0] != r.F[0] && two + 1 < allHost.Count && _host.AtMostAFrame(allHost[two].T, allHost[two + 1].T)) two++;
                    if (one < 0 || two >= allHost.Count || allHost[two].F[0] != r.F[0] || r != allHost[one] && r != allHost[two] || allHost[two].T - allHost[one].T > LongestLostStepMs) return false;
                    var its = allGuest.FindAll(g => g.F[0] == r.F[0] && _guest.NotBefore(g.T, allHost[one].T) && g.T <= allHost[two].T + tol);
                    return its.Count == 1 && _guest.NotBefore(its[0].T, allHost[two].T);
                }
                int at = IndexIn(allHost, r);
                return Twice(at) || Twice(allHost.FindLastIndex(at - 1 < 0 ? 0 : at - 1, x => x.F[0] == r.F[0]) is var before && before < at ? before : -1);
            }

            bool OverInAStall(Rec r)
            {
                const int SameFrameMs = 20;
                int next = IndexIn(allHost, r) + 1;
                if (OverInALongFrame(allHost, r)) return true;
                return _guest.Stalls.Exists(s => r.T >= s.From && r.T <= s.To
                    && (next < allHost.Count && allHost[next].T <= s.To || allGuest.FindLast(g => g.T <= s.To + SameFrameMs)?.F[0] == r.F[0]));
            }

            // How far on the counterpart of other[j] is in list, from i; 0 if it is not there, or something before it has a counterpart too.
            int Ahead(List<Rec> list, int i, List<Rec> other, int j)
            {
                if (j >= other.Count || !pairOf.TryGetValue(other[j], out var its)) return 0;
                for (int n = 0; n <= MostSkipped && i + n < list.Count; n++)
                {
                    if (list[i + n] == its) return n;
                    if (pairOf.ContainsKey(list[i + n])) break;
                }
                return 0;
            }

            static bool Spare(List<Rec> list, int i, Dictionary<Rec, int[]> repeats) =>
                i > 0 && i < list.Count && list[i].F[0] == list[i - 1].F[0] && repeats[list[i]][0]-- > 0;

            void ReportFlicker(string side, List<List<Rec>> glimpses, List<List<Rec>> others)
            {
                const int SameMs = 100;
                foreach (var first in glimpses.SelectMany(Flickers))
                    // One more than on the other side is one glimpse, and that is nothing.
                    if (Time.Steady(first.T, tol)
                        && glimpses.SelectMany(x => x).Count(r => r.T >= first.T && r.T < first.T + FlickerMs)
                           > 1 + others.SelectMany(x => x).Count(r => r.T >= first.T - SameMs && r.T < first.T + FlickerMs + SameMs)
                        && !others.SelectMany(Flickers).Any(o => Math.Abs(o.T - first.T) <= FlickerMs + tol)
                        && !(kind == "est" && side == "host" && By(first, UnderABlowEveryFewFrames(first.Key, first))))
                        Report(kind, first.T, $"{who}{side} flickered: it {verb} {first.F[0]} and more states for under {_rules[kind].GlimpseMs} ms each, only there");
            }

            // helpers 2026-12-27_19-17-52, 128.0 s: the game's ChaseState looks for a target in one way and GoBackState in another, and where
            // the two disagree each sends the enemy to the other in every frame. No line of the mod has a part in that on the host.
            // smooth 2026-12-28_00-02-09, 60.7, 68.7 and 76.7 s, and versus-match-chaos 2026-12-27_21-32-58, 94.1 s: the same with Surround, up to
            // 148 ms. ChaseState measures how far the wizard is, SurroundState how far a place beside the wizard is. Shorter ones: AsSent. Only in
            // these limits, and always with a warning: a guest that shows neither state, or stays in the other one, is wrong all the same.
            List<(Rec From, Rec To, int Changes, string Other)> TornBursts() => TornBetween("GoBack").Concat(TornBetween("Surround")).Concat(TornBetween("Attack").Where(_ => ChecksItsAttack())).ToList();

            // The "Attack" of a mage or a summoner only looks whether it may strike (Mage.BaseAttackCheckState): Chase goes there once it is close enough, and that one
            // sends it back because the wizard is a little further than its reach (playthrough-fire 2026-12-29_05-45-24, 496.1 s).
            bool ChecksItsAttack() => kind == "est" && (who.Contains("Mage") || who.Contains("Summoner"));

            IEnumerable<(Rec From, Rec To, int Changes, string Other)> TornBetween(string other)
            {
                // GoBack: 471 ms seen. Surround: 262 ms at most in 225 recordings (25 bursts), 148 ms in the first runs.
                // Attack: 281 ms. GoBack has no longest: Chase finds no way to somebody whom GoBack sees, until one of them has gone elsewhere (5103 ms in
                // moments-random-fight 2026-12-29_07-06-55, 291.5 s, 978 in relic-kinds-2 07-01-16, 166.0 s). Then the guest has to be in one of the two all the while.
                const int LongestMs = 300, SureMs = 500;
                bool endless = other == "GoBack";
                const int TwoSendingsMs = 100;
                bool OfTheTwo(Rec r) => r.F[0] == "Chase" || r.F[0] == other;
                // One picture of Surround in such a burst does not end it (soak-coop-3p 2026-12-30_08-35-52, 723.6 s).
                bool OfTheBurst(int i) => OfTheTwo(allHost[i]) || endless && StopsForOnePicture(allHost, i)
                    && (i > 1 && allHost[i - 2].F[0] == other || i + 2 < allHost.Count && allHost[i + 2].F[0] == other);
                bool Brief(int i) => i + 1 < allHost.Count && OfTheBurst(i)
                    && allHost[i + 1].T - allHost[i].T < _rules[kind].GlimpseMs && allHost[i + 1].F[0] != allHost[i].F[0];
                var all = new List<(Rec From, Rec To, int Changes)>();
                for (int i = 0; i < allHost.Count; i++)
                {
                    int from = i;
                    while (Brief(i)) i++;
                    if (i - from <= MostGlimpses) continue;
                    // One that a slow frame tore apart is one.
                    if (endless && all.Count > 0 && allHost[from].T - all[^1].To.T < FlickerMs && allHost.GetRange(IndexIn(allHost, all[^1].To), from - IndexIn(allHost, all[^1].To)).All(OfTheTwo))
                        all[^1] = (all[^1].From, allHost[i], all[^1].Changes + i - from);
                    else all.Add((allHost[from], allHost[i], i - from));
                }

                bool StaysInThem(Rec from, Rec to) =>
                    !allGuest.Where((g, i) => !OfTheTwo(g) && g.T < to.T && (i + 1 == allGuest.Count || allGuest[i + 1].T > from.T + SureMs)).Any();

                bool GuestShowsIt(Rec from, Rec to)
                {
                    bool shown = false;
                    for (int i = 0; i < allGuest.Count && allGuest[i].T <= to.T; i++)
                        shown |= OfTheTwo(allGuest[i]) && (i + 1 == allGuest.Count || allGuest[i + 1].T > from.T);
                    // Or it was late: all the while still in what the host's did just before, and then in one of the two, in time (smooth
                    // 2026-12-28_00-49-45, 53.1 and 77.1 s: a ghoul's stun ended 19 and 66 ms after the last change). In another state it is wrong.
                    int begins = IndexIn(allHost, from), still = allGuest.FindLastIndex(g => g.T <= to.T);
                    shown |= begins > 0 && still >= 0 && still + 1 < allGuest.Count && allGuest[still].F[0] == allHost[begins - 1].F[0]
                        && OfTheTwo(allGuest[still + 1]) && allGuest[still + 1].T <= to.T + tol;
                    if (!shown) return false;
                    if (!OfTheTwo(to)) return allGuest.Exists(g => g.F[0] == to.F[0] && Math.Abs(g.T - to.T) <= tol);
                    // By then the host's can have gone on to the other one, and the guest's with it (versus-match-chaos 2026-12-28_09-12-47, 42.7 and 162.1 s: 0.2 and
                    // 0.1 s after the burst). So also what the guest showed when the host's went on.
                    string? ShownAt(long t) => allGuest.FindLast(g => g.T <= t && OfTheTwo(g))?.F[0];
                    var next = allHost.Find(r => r.T > to.T);
                    return ShownAt(to.T + tol) == to.F[0] || next != null && next.T < to.T + tol && ShownAt(next.T) == to.F[0];
                }
                // Two of them within a second are one long one with a slow frame in between. Not if a blow ended the first, and the guest shows that blow: it stuns the enemy, and then
                // the wizards still stand where one state takes them and the other does not (a knight: memory-floors 2026-12-29_22-47-12, 143.5 and 144.6 s).
                bool ABlowIsBetween((Rec From, Rec To, int Changes) one, (Rec From, Rec To, int Changes) other)
                {
                    var (first, second) = one.From.T < other.From.T ? (one, other) : (other, one);
                    return allHost.Exists(r => r.F[0] is "Hurt" or "Frozen" && r.T >= first.To.T && r.T < second.From.T && pairOf.ContainsKey(r));
                }
                return all.FindAll(b => (b.To.T - b.From.T <= LongestMs || endless && (b.To.T - b.From.T <= SureMs || StaysInThem(b.From, b.To))) && (other != "Surround" || b.To.T - b.From.T > TwoSendingsMs) && GuestShowsIt(b.From, b.To)
                    && !all.Exists(o => o != b && o.From.T < b.To.T + FlickerMs && o.To.T > b.From.T - FlickerMs && !ABlowIsBetween(o, b))).Select(b => (b.From, b.To, b.Changes, other));
            }

            // The host sends an enemy's state 20 times a second. At the edge of its distance an enemy changes between chasing and
            // surrounding with every frame; when such a burst is over within two sendings, no guest can show it and nobody sees it: it
            // counts as one glimpse.
            List<Rec> AsSent(List<Rec> glimpses)
            {
                const int TwoSendingsMs = 100;
                bool Brief(int i) => i >= 0 && i + 1 < allHost.Count && allHost[i + 1].T - allHost[i].T < _rules[kind].GlimpseMs;
                // A blow that the guest shows too can cut the attack that such a burst led to, a frame or two after its begin (a ghoul: versus-match-chaos
                // 2027-01-01_05-29-39, 77.5 s). Then the burst ends where the attack begins, and the attack is a glimpse of its own.
                // There two blows came 1 ms apart, and the guest's one had the second for its partner.
                bool AttackThatABlowCut(int i) => Brief(i) && allHost[i].F[0] == "Attack"
                    && allHost.Skip(i + 1).TakeWhile(r => r.F[0] is "Hurt" or "Frozen" && r.T - allHost[i + 1].T <= SameFrameMs).Any(pairOf.ContainsKey);
                var kept = new List<Rec>();
                int counted = -1; // the burst that has its glimpse already begins here
                long wentBack = long.MinValue / 2; // the last burst with GoBack
                foreach (var glimpse in glimpses)
                {
                    int from = IndexIn(allHost, glimpse), to = from + 1;
                    while (Brief(from - 1)) from--;
                    while (Brief(to) && !AttackThatABlowCut(to)) to++;
                    bool inTime = to < allHost.Count && allHost[to].T - allHost[from].T <= TwoSendingsMs;
                    bool unsent = inTime && allHost.GetRange(from, to - from).All(r => r.F[0] is "Chase" or "Surround");
                    bool back = inTime && !unsent && BackAndOn(from, to);
                    if ((unsent || back) && counted == from) continue;
                    if (unsent || back) counted = from;
                    if (back)
                    {
                        // No guest shows any of them, however often it begins anew: as one long burst of them (TornBursts).
                        bool goesOn = allHost[from].T - wentBack < FlickerMs;
                        wentBack = allHost[from].T;
                        if (goesOn) continue;
                    }
                    kept.Add(glimpse);
                }
                return kept;

                // The same with GoBack (TornBursts), in shorter ones than it takes: Chase finds no path, GoBack sees somebody, a few pictures long and often
                // again within a second (crowd-cost 2027-01-02_02-28-05, 41.1 s: 3 changes in 50 ms, and again 0.25 s later), at 52.6 s with a picture of
                // Surround before it. Only if the enemy goes on chasing then, and the guest's chases or goes back at some moment of it.
                bool BackAndOn(int from, int to)
                {
                    static bool Walks(Rec r) => r.F[0] is "Chase" or "GoBack" or "Surround";
                    var burst = allHost.GetRange(from, to - from);
                    if (allHost[to].F[0] != "Chase" || !burst.All(Walks) || !burst.Exists(r => r.F[0] == "GoBack")) return false;
                    long begins = allHost[from].T, ends = allHost[to].T + tol;
                    return Enumerable.Range(0, allGuest.Count).Any(i => Walks(allGuest[i]) && allGuest[i].T <= ends && (i + 1 == allGuest.Count || allGuest[i + 1].T > begins));
                }
            }

            // An enemy that goes from one state through others to the next, each once and for a frame or two, goes its way forward and does not
            // change its mind: a summoner that finds no place to flee to (Flee, Idle, Chase, Attack; enemies-super-2 2026-12-27_23-48-04,
            // 133.2 s), a mage that sees somebody whom it cannot come near (Chase, GoBack; rooms-ice-1 2026-12-27_22-40-30, 175.5 s). If all of it
            // is over within two sendings and the guest shows what it leads to, it counts as one glimpse. More than three such ways within a
            // second are a flicker all the same. A blow is no step of a way, but one that the guest shows can end it (a rogue on its way to strike, hit in the last
            // frame before its death: playthrough 2026-12-29_05-40-33, 90.2 s).
            List<Rec> OneWayForward(List<Rec> glimpses)
            {
                const int TwoSendingsMs = 100;
                bool Brief(int i) => i >= 0 && i + 1 < allHost.Count && allHost[i + 1].T - allHost[i].T < _rules[kind].GlimpseMs;
                var kept = new List<Rec>(glimpses);
                for (int from = 0; from < allHost.Count; from++)
                {
                    if (!Brief(from)) continue;
                    int to = from + 1;
                    while (Brief(to) && !(allHost[to].F[0] is "Hurt" or "Frozen" && pairOf.ContainsKey(allHost[to]))) to++;
                    var way = allHost.GetRange(from, to - from);
                    if (to < allHost.Count && allHost[to].T - allHost[from].T <= TwoSendingsMs && way.Select(r => r.F[0]).Distinct().Count() == way.Count
                        && (!way.Exists(r => r.F[0] is "Hurt" or "Frozen" or "Dead") && pairOf.ContainsKey(allHost[to]) || By(way[0], StruckOutOfTheIce(way, allHost[to], allGuest))))
                        foreach (var step in glimpses.Where(way.Contains).Skip(1)) kept.Remove(step);
                    from = to;
                }
                return kept;
            }

            void ReportSkipped(List<Rec> hs, List<Rec> gs)
            {
                if (kind == "wst" && hs.RemoveAll(r => By(r, Needless(allHost, IndexIn(allHost, r)))) > 0)
                    gs.RemoveAll(r => By(r, Needless(allGuest, IndexIn(allGuest, r))));
                if (kind == "wst")
                {
                    hs.RemoveAll(r => By(r, EndedByTheTest(_host, r)));
                    gs.RemoveAll(r => By(r, EndedByTheTest(_guest, r)));
                    hs.RemoveAll(r => By(r, SteppedAsItLanded(allHost, r, allGuest)));
                    hs.RemoveAll(r => By(r, SlideThatOneScreenSkipped(allHost, r, allGuest, false)));
                    gs.RemoveAll(r => By(r, SlideThatOneScreenSkipped(allGuest, r, allHost, true)));
                    hs.RemoveAll(r => By(r, LostInAStall(allHost, r, allGuest, _guest)));
                    hs.RemoveAll(r => By(r, TwinOfALostStep(r, pairOf)));
                    hs.RemoveAll(r => By(r, BetweenCastsInManyLongFrames(allHost, r, allGuest)) || By(r, MadeUpForALateCast(allHost, r, allGuest, _guest)));
                    gs.RemoveAll(r => By(r, BetweenCastsInManyLongFrames(allGuest, r, allHost)) || By(r, MadeUpForALateCast(allGuest, r, allHost, _host)) || By(r, MadeUpForACarriedDelay(allGuest, r, allHost, _host)));
                    gs.RemoveAll(r => By(r, LostInAStall(allGuest, r, allHost, _host)));
                    hs.RemoveAll(r => By(r, CutOffByABlow(allHost, r, allGuest, _guest, false, pairOf)));
                    hs.RemoveAll(r => By(r, GoneBeforeAnythingCame(allHost, r)));
                    var cutOff = gs.Where(r => By(r, CutOffByABlow(allGuest, r, allHost, _host, r.Key == _guest.Slot, pairOf)) || By(r, AheadInItsCombo(allGuest, r, allHost, _host, pairOf))).ToList();
                    gs.RemoveAll(cutOff.Contains);
                    gs.RemoveAll(r => By(r, StoodBeforeARepeatedPress(r, allGuest, pairOf, allHost)));
                    gs.RemoveAll(r => By(r, FreeAtTheEdge(r, allGuest, pairOf, allHost)));
                    gs.RemoveAll(r => By(r, DueInTheHostsLongFrame(r)));
                    gs.RemoveAll(r => By(r, StoodBeforeTheWordOfASignature(r)));
                    hs.RemoveAll(r => By(r, SlidOnInSlowMotion(allHost, r, allGuest)));
                    gs.RemoveAll(r => By(r, StoodThroughALongFrameOfTheHost(r, allGuest, pairOf, allHost)));
                    hs.RemoveAll(r => By(r, StoodAPictureInSlowMotion(_host, allHost, r, allGuest, pairOf)));
                    gs.RemoveAll(r => By(r, StoodAPictureInSlowMotion(_guest, allGuest, r, allHost, pairOf)));
                    var refused = gs.Where(r => By(r, RefusedAfterAStandstill(r, allGuest, pairOf, allHost))).ToList();
                    // It stood before it and after it, and the host's wizard only once: one of the two has no partner.
                    gs.RemoveAll(r => refused.Contains(r) || r.F[0] is "Idle" or "Run" && refused.Exists(cast => Math.Abs(IndexIn(allGuest, cast) - IndexIn(allGuest, r)) == 1));
                    const int LongestStopMs = 1500;
                    hs.RemoveAll(r => By(r, allGuest.Exists(x => x.F[0] == r.F[0] && r.T - x.T is > 0 and <= LongestStopMs && BeforeItsTimeStopped(x)), "BeforeItsTimeStopped"));
                    gs.RemoveAll(r => By(r, BeforeItsTimeStopped(r)));
                    hs.RemoveAll(r => By(r, allGuest.Exists(x => StretchedBySlowMotion(allHost, r, allGuest, x)), "StretchedBySlowMotion"));
                    gs.RemoveAll(r => By(r, allHost.Exists(x => StretchedBySlowMotion(allHost, x, allGuest, r)), "StretchedBySlowMotion"));
                    hs.RemoveAll(r => By(r, allGuest.Exists(x => HeldUpInItsCast(allHost, r, allGuest, x)), "HeldUpInItsCast"));
                    gs.RemoveAll(r => By(r, allHost.Exists(x => HeldUpInItsCast(allHost, x, allGuest, r)), "HeldUpInItsCast"));
                    hs.RemoveAll(r => By(r, OverWhileTheOthersTimeWasSlow(allHost, r, allGuest, false)));
                    gs.RemoveAll(r => By(r, OverWhileTheOthersTimeWasSlow(allGuest, r, allHost, true)));
                    gs.RemoveAll(r => By(r, OverAsTheTimeSlowed(allGuest, r, allHost, true)));
                    hs.RemoveAll(r => By(r, OverAsTheTimeSlowed(allHost, r, allGuest, false)));
                    gs.RemoveAll(r => By(r, OverWithinTheSlowMotion(allGuest, r, allHost, true)));
                    hs.RemoveAll(r => By(r, OverWithinTheSlowMotion(allHost, r, allGuest, false)));
                    OwnActionsCutOff.AddRange(cutOff.Where(r => r.Key == _guest.Slot && r.F[0] is not ("Idle" or "Run") && Time.Steady(r.T, tol)).Select(r => r.T));
                }
                if (kind == "est")
                {
                    hs.RemoveAll(r => By(r, OverInAStall(r)));
                    hs.RemoveAll(r => By(r, StoodInTheSameStandstill(allHost, r, allGuest, pairOf)));
                    hs.RemoveAll(r => By(r, HeldBackByTheTest(r)));
                    hs.RemoveAll(r => By(r, BegunAnew(r)));
                    hs.RemoveAll(r => By(r, CutShortByItsDeath(r, allHost, allGuest)));
                    hs.RemoveAll(r => By(r, HitAsItWoke(r.Key, r.T)));
                    hs.RemoveAll(r => By(r, HitBeforeTheCopyWokeUp(r.Key, r.T)));
                    hs.RemoveAll(r => By(r, StandsAnew(r, allHost, allGuest)));
                    gs.RemoveAll(r => By(r, FirstOfTwoTornByTheTest(r.Key, r.F[0], r.T) != null, "TornByTheTest"));
                    hs.RemoveAll(r => By(r, StoodAfterItsLateShot(r, allHost, tol)));
                    bool Stands(Rec r) => r.F[0] is "Hurt" or "Frozen" && By(r, SameFlinches(allHost, allGuest, r));
                    hs.RemoveAll(Stands);
                    gs.RemoveAll(Stands);
                    hs.RemoveAll(r => By(r, BreathBetweenBlows(allHost, r, allGuest, true)));
                    gs.RemoveAll(r => By(r, BreathBetweenBlows(allGuest, r, allHost, false)));
                }
                hs.RemoveAll(r => !Early(r) && hostRepeats[r][0]-- > 0);
                gs.RemoveAll(r => guestRepeats[r][0]-- > 0);
                if (kind == "wst") gs.RemoveAll(r => r.Key == _guest.Slot && By(r, CastIntoAStun(r.T, pitToo: r.F[0] is not ("Idle" or "Run"))));
                if (kind is "wst" or "est")
                {
                    var passed = hs.Where(r => By(r, PassedOver(kind, allHost, r, allGuest, pairOf))
                        || kind == "est" && By(r, OverBeforeItWoke(allHost, r, allGuest, pairOf, tol))).ToList();
                    hs.RemoveAll(passed.Contains);
                    StepsPassedOver.AddRange(passed.Where(r => Time.Steady(r.T, tol)).Select(r => r.T));
                    if (kind == "wst") hs.RemoveAll(r => By(r, LessThanAGlimpseLeft(allHost, r, allGuest)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, StoodAfterARowThatALongFrameHeldUp(allHost, r, allGuest)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, LetGoAsTheHostStoodStill(allHost, r, allGuest)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, StoodUntilItsPlayersCastCame(allHost, r, allGuest)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, StoodAsTheOthersCastWentOn(allHost, r, allGuest, true)));
                    if (kind == "wst") gs.RemoveAll(r => By(r, StoodAsTheOthersCastWentOn(allGuest, r, allHost, false)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, FrozeOnceForBlowsOfOnePicture(r, allHost, allGuest)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, StoodAfterItsLastStroke(_host, _guest, r)));
                    if (kind == "wst") hs.RemoveAll(r => By(r, StoodAfterACastTooMany(_host, _guest, r)));
                    if (kind == "wst") gs.RemoveAll(r => By(r, StoodAfterACastTooMany(_guest, _host, r)));
                    if (kind == "wst") gs.RemoveAll(r => By(r, StoodAfterItsLastStroke(_guest, _host, r)));
                    hs.RemoveAll(r => By(r, BehindByItsLongFrames(kind, allHost, r, allGuest, _guest)));
                    if (kind == "est") hs.RemoveAll(r => By(r, MadeWithItInALongFrame(allHost, r, allGuest)));
                }
                if (kind == "wst" && hs.RemoveAll(r => By(r, PausedAfterLongFrames(r, guest, tol))) > 0) gs.RemoveAll(r => r.F[0] == "Paused" && host.Exists(h => h.F[0] == "Paused" && h.T < r.T && PausedAfterLongFrames(h, guest, tol)));
                if (kind == "wst") LeaveOutHeldByTheMenu(hs, gs);
                if (kind == "est") hs.RemoveAll(r => Time.Steady(r.T, tol) && !Has(guest, r) && By(r, InTheLastMomentOfALevel(r)));
                if (kind == "wst")
                {
                    LeaveOutBegunInAStand(hs, gs, allHost, allGuest, _host, tol);
                    LeaveOutBegunInAStand(gs, hs, allGuest, allHost, _guest, tol);
                }
                var a = hs.FirstOrDefault(r => Time.Steady(r.T, tol));
                var b = gs.FirstOrDefault(r => Time.Steady(r.T, tol));
                bool allHere = hs.TrueForAll(r => OnBoth(r, true)) && gs.TrueForAll(r => OnBoth(r, false));
                void Row(long t, string text)
                {
                    if (allHere) waiting.Add((t, text, a ?? b!));
                    else Report(kind, t, text);
                }
                if (a != null && gs.Find(r => r.F[0] == a.F[0] && Math.Abs(r.T - a.T) > tol) is Rec same)
                    Row(a.T, $"{who}host {verb} {a.F[0]}, guest did so {Words.Lag(same.T - a.T)} (limit {Words.Sec(tol)})");
                else if (a != null && b != null && Math.Abs(a.T - b.T) <= tol)
                    Row(Math.Min(a.T, b.T), $"{who}host {verb} {a.F[0]}, guest {verb} {b.F[0]} instead");
                else if (a != null)
                    Row(a.T, $"{who}host {verb} {a.F[0]}, guest " + (Has(guest, a)
                        ? "did so in a different order" : ShownFor(allGuest, a) is var (late, ms) ? $"did so {Words.Lag(late)} and for {ms} ms only" : $"never did within {Words.Sec(tol)}"));
                else if (b != null)
                    Row(b.T, $"{who}guest {verb} {b.F[0]}, host " + (Has(host, b)
                        ? "did so in a different order" : $"never did within {Words.Sec(tol)}"));
            }

            // What was over within a glimpse is not in the list, and "never" was not true (playthrough-lightning 2026-12-30_15-21-53, 805.3 s: a chase 0.36 s late, for 38 ms).
            (long Late, long Ms)? ShownFor(List<Rec> all, Rec r)
            {
                int i = all.FindIndex(x => x.F[0] == r.F[0] && Math.Abs(x.T - r.T) <= tol);
                return i >= 0 && i + 1 < all.Count ? (all[i].T - r.T, all[i + 1].T - all[i].T) : null;
            }

            bool Has(List<Rec> list, Rec r) => list.Exists(x => x.F[0] == r.F[0] && Math.Abs(x.T - r.T) <= tol);
        }

        // The guest let go of the stick about as its hit stun ended. The host's copy was free a trip sooner than the guest's own wizard,
        // ran on the newest input it had and stopped as the release came (spells-versus-chaos-host 2026-12-28_13-48-42, 23.9 s). Only a
        // longer stun on the host would close this, which costs the player more.
        private bool RanUntilTheReleaseCame(Rec run)
        {
            const int ApartMs = 60, SameFrameMs = 34, TripMs = 200;
            if (run.Key != _guest.Slot || run.F[0] != "Run") return false;
            var here = _host.InOrder("wst", run.Key);
            int i = IndexIn(here, run);
            if (i < 2 || i + 1 >= here.Count || here[i - 2].F[0] != "Hurt" || here[i - 1].F[0] != "Idle" || here[i + 1].F[0] != "Idle"
                || run.T - here[i - 1].T > SameFrameMs) return false;
            var there = _guest.InOrder("wst", run.Key);
            var freed = there.Where((r, j) => j > 0 && r.F[0] == "Idle" && there[j - 1].F[0] == "Hurt" && Math.Abs(r.T - run.T) <= TripMs).FirstOrDefault();
            // The guest's ran as well, until the same release: then both have the run, and without the host's the guest's would be left over
            // (versus-match-air 2026-12-28_15-48-07, 122.8 s: 50 and 51 ms).
            if (freed == null || there.Exists(r => r.F[0] == "Run" && r.T >= freed.T && r.T <= here[i + 1].T)) return false;
            var release = _guest.InOrder("stick", run.Key).FirstOrDefault(r => r.Num(0) == 0 && r.Num(1) == 0 && Math.Abs(r.T - freed.T) <= ApartMs);
            return release != null && _host.InOrder("stick", run.Key)
                .Any(r => r.F[2] == release.F[2] && r.Num(0) == 0 && r.Num(1) == 0 && Math.Abs(r.T - here[i + 1].T) <= SameFrameMs);
        }

        // A new cast of the Sword Storm makes the game forget the swords of the one before that are not down yet (SpawnSwords). The
        // guest's old storm and new cast are not equally late, so one sword can come down on one screen only (same run, 86.6 s).
        // The host's cast that began about as this sword came down, within the rain of one before it and on both screens; else null.
        private Rec? NewStorm(Rec sword, bool onHost)
        {
            const string Storm = "UseChaosSwordStorm";
            const int AroundMs = 100, RainMs = 5000;
            if (sword.F[1] != Storm || !sword.F[0].StartsWith('w') || sword.F[0].Length < 2) return null;
            string slot = sword.F[0].Substring(1);
            List<Rec> Casts(Recording screen) => screen.InOrder("wst", slot).FindAll(r => r.F[0] == Storm);
            var (shown, other) = onHost ? (_host, _guest) : (_guest, _host);
            var casts = Casts(shown);
            var next = casts.FirstOrDefault(c => Math.Abs(c.T - sword.T) <= AroundMs && casts.Exists(before => c.T - before.T is > 0 and <= RainMs));
            if (next == null) return null;
            var same = Casts(other).FirstOrDefault(c => Math.Abs(c.T - next.T) <= _rules["wst"].WithinMs);
            return same == null ? null : onHost ? next : same;
        }

        // ---- values: hp and gold --------------------------------------------------------------------

        private void Health(Rule rule)
        {
            foreach (var (key, host, guest) in Groups("hp").Where(g => g.Key.StartsWith('w')))
                Values("hp", SinceItIsHere(_host, key, host), SinceItIsHere(_guest, key, guest), 0, Entity(key, 0), "hp", rule, null, null, false);
            foreach (var (h, g) in _lives)
                if (h != null && g != null && h.To >= Time.Start && g.To >= Time.Start)
                    Values("hp", h.Hp, g.Hp, 0, Enemy(h.Id, h.From), "hp", rule, h, g, false);
        }

        // Numbers of wizards and enemies beside their health: shield, limits, armor, what modifies an arcana, status
        // effects. A name that starts with "sts." or "s." is 0 while there is no record of it.
        // The kind "sign", what one sees on a body, goes the same way; every sign is 0 while there is no record of it.
        private void Numbers(string kind, Rule rule)
        {
            var ofWizards = Groups(kind).Where(g => g.Key.StartsWith('w')).SelectMany(g =>
            {
                List<Rec> onHost = SortedAtOnce(g.Host), onGuest = NamedAsTheHosts(onHost, SortedAtOnce(g.Guest), rule.WithinMs);
                return onHost.Concat(onGuest).Select(r => r.F[0]).Distinct().Select(name => (g.Key, name, onHost.FindAll(r => r.F[0] == name), onGuest.FindAll(r => r.F[0] == name)));
            });
            foreach (var (key, name, host, guest) in ofWizards)
            {
                bool size = kind == "sign" && name == "Size";
                List<Rec> there = size ? SizeByState(key, host, _host) : host, here = size ? SizeByState(key, guest, _guest) : guest;
                Values(kind, SinceItIsHere(_host, key, FromNone(key, name, there)), SinceItIsHere(_guest, key, FromNone(key, name, here)), 1, Entity(key, 0), name, rule, null, null, true);
            }
            foreach (var (h, g) in _lives)
            {
                if (h == null || g == null || h.To < Time.Start || g.To < Time.Start) continue;
                // The numbers are read a few times a second. An enemy that is there for less than a difference may
                // last was read on one side only, or before the host's news of it had arrived.
                if (Math.Min(h.To - h.From, g.To - g.From) < rule.WithinMs) continue;
                bool signs = kind == "sign";
                List<Rec> onHost = SortedAtOnce(signs ? h.Signs : h.Numbers), onGuest = signs ? SortedAtOnce(g.Signs)
                    : NamedAsTheHosts(onHost, SortedAtOnce(WithoutTakenBack(g.Numbers, h.Numbers, rule.WithinMs)), rule.WithinMs);
                if (!signs) onHost = onHost.ConvertAll(r => AsTold(r, onGuest));
                if (signs && onHost.Count > 0 && By(onHost[0], DiedBehindTheLoadingScreen(g), "DiedBehindTheLoadingScreen")) continue;
                foreach (string name in onHost.Concat(onGuest).Select(r => r.F[0]).Distinct())
                {
                    if (signs && name == "Size" && (EndedUnsized(h) || EndedUnsized(g))) continue;
                    int before = Mismatches.Count;
                    Values(kind, FromNone("e" + h.Id, name, onHost.FindAll(r => r.F[0] == name)), FromNone("e" + h.Id, name, onGuest.FindAll(r => r.F[0] == name)),
                           1, Enemy(h.Id, h.From), name, rule, h, g, true);
                    if (Mismatches.Count == before || !rule.CountOnEnemies.Any(p => (KindOf(h.Prefab) + "/" + name).StartsWith(p, StringComparison.Ordinal))) continue;
                    EnemyNumbersApart.AddRange(Mismatches.Skip(before).Select(m => m.Text));
                    Mismatches.RemoveRange(before, Mismatches.Count - before);
                }
            }

            // The host tells the most health of an enemy as a whole number, like the health itself (EnemyEntry.MaxHp): 121.25 is 121 on a guest, one hundredth of
            // a bar. Seen with the relic that lowers it (moments-random-fight 2026-12-29_14-46-28, 267.4 s). A whole number less is told.
            static Rec AsTold(Rec one, List<Rec> there) => one.F[0] != "Health.healthStat" || one.Num(1) == Math.Floor(one.Num(1))
                                                       || there.Exists(r => r.F[0] == one.F[0] && r.Num(1) == one.Num(1)) ? one
                : new Rec { T = one.T, Index = one.Index, Kind = one.Kind, Key = one.Key, F = new[] { one.F[0], Math.Floor(one.Num(1)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) } };

            List<Rec> FromNone(string body, string name, List<Rec> list) =>
                kind == "sign" || name.StartsWith("sts.", StringComparison.Ordinal) || name.StartsWith("s.", StringComparison.Ordinal)
                    ? (kind == "sign" && name == "Size" ? SinceItWasSeen(list) : list).Prepend(new Rec { T = LongAgo, Kind = kind, Key = body, F = new[] { name, "0" } }).ToList() : list;

            // A guest came back 1 s before a dove flew off. Its picture and its layer are in the recording, its size could not be yet: it is written down once it has stayed for half a second,
            // and the dove was gone 0.52 s after the first look at it (chest-sync 2027-01-01_01-26-42, second recording, 0.3 s).
            static bool EndedUnsized(Life one)
            {
                const int StaysMs = 500, LooksMs = 150; // how long it has to stay, and how far apart the looks are
                return one.Signs.Count > 0 && !one.Signs.Exists(r => r.F[0] == "Size") && one.To - one.Signs.Min(r => r.T) < StaysMs + LooksMs;
            }

            // A size is written down once it has stayed for half a second (LastingSize), so a body had its first one that much earlier. A guest that came back had its wizard 0.7 s after
            // the host's, within the limit, and its size 0.5 s after that: "size 0" for 1.2 s, though it was there to be seen (departure 2026-12-30_22-59-11, 99.7 s).
            static List<Rec> SinceItWasSeen(List<Rec> sizes)
            {
                const int StaysMs = 500;
                if (sizes.Count == 0 || sizes[0].Num(1) == 0) return sizes;
                var first = sizes[0];
                return sizes.Skip(1).Prepend(new Rec { T = first.T - StaysMs, Index = first.Index, Kind = first.Kind, Key = first.Key, F = first.F }).ToList();
            }
        }

        // A wizard's size is written down only once it has stayed for half a second of the game's time (LastingSize), as it is in that look, in hundredths. Between two falls, and around a death and its slow
        // motion, that is about as long as there is: one screen has it written and the other not, or later, or already in the first step of the next shrinking (last-cast 2027-01-01_23-08-22 36.3 s,
        // 2027-01-02_01-47-58 36.0 s and 02-30-34 35.9 s; relics-duel-7 2026-12-28_03-51-27 64.3 s). So it is not compared by when it was written, but by the wizard's states, on each screen alike.
        // The game makes it whole as a fall ends (FallState.OnExit), and from then:
        // - it falls again (or the recording ends) sooner than the size is sure to be written: a whole size of that time, or of the first steps of that fall, says nothing and goes, on whichever screen has it;
        // - it stays out long enough: if the screen's last size by then is whole, it counts from the end of the fall. Else the records count as written, so that one that stays small is told.
        // Every other size (0.90, small again out of a fall, whole so soon that it cannot have been written for having stayed, or one of a wizard that never falls) is compared as it is written.
        private List<Rec> SizeByState(string wizard, List<Rec> sizes, Recording game)
        {
            const int StaysMs = 500, ByThenMs = 700, FirstStepMs = 350; // StaysMs: LastingSize.StaysSec; ByThenMs: and a look of the recorder or two
            var states = new List<Rec>();
            foreach (var state in game.InOrder("wst", wizard.TrimStart('w')))
            {
                if (states.Count > 0 && states[^1].T == state.T) states[^1] = state; // "Dead" and "Fall" in one look: the later one holds
                else states.Add(state);
            }
            if (!states.Exists(r => r.F[0] == "Fall")) return sizes;
            double whole = Math.Max(1, sizes.Count == 0 ? 0 : sizes.Max(r => r.Num(1)));
            bool Whole(Rec r) => r.Num(1) >= whole - 0.015;
            string full = whole.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

            var result = new List<Rec>(sizes);
            for (int i = 1; i < states.Count; i++)
            {
                if (states[i - 1].F[0] != "Fall" || states[i].F[0] == "Fall") continue;
                int next = states.FindIndex(i + 1, r => r.F[0] == "Fall");
                long from = states[i].T, to = next < 0 ? Math.Min(_host.Last, _guest.Last) : states[next].T; // at the end: what one screen could not write any more
                if (AtFullSpeed(game, from, to) < (next < 0 ? StaysMs : ByThenMs))
                {
                    foreach (var size in sizes.Where(r => Whole(r) && r.T > from && r.T <= (next < 0 ? to : to + FirstStepMs) && AtFullSpeed(game, from, r.T) >= StaysMs))
                        By(size, result.Remove(size), "SizeByState");
                    continue;
                }
                var by = sizes.FindLast(r => r.T <= from || AtFullSpeed(game, from, r.T) < ByThenMs); // what the screen had written by then
                if (by == null || !Whole(by)) continue;
                if (by.T > from) result.Remove(by);
                var before = result.FindLast(r => r.T <= from);
                if (before != null && before.F[1] == full) continue;
                var since = new Rec { T = from, Index = states[i].Index, Kind = "sign", Key = wizard, F = new[] { "Size", full } };
                By(since, true, "SizeByState");
                int at = result.FindIndex(r => r.T > from);
                result.Insert(at < 0 ? result.Count : at, since);
            }
            return result;
        }

        // How much of that time was no slow motion.
        private static long AtFullSpeed(Recording game, long from, long to)
        {
            long full = 0, since = from;
            bool slows = false;
            foreach (var slow in game.InOrder("slow"))
            {
                if (slow.T >= to) break;
                if (slow.T > since)
                {
                    if (!slows) full += slow.T - since;
                    since = slow.T;
                }
                slows = slow.Num(0) == 1;
            }
            return slows || to <= since ? full : full + to - since;
        }

        // Several shots of one cast that touch an enemy in the same frame give it one effect each, numbered in the order of the
        // touches ("sts.ChaosLungeDotEffect.7"). That order means nothing and differs per screen. So the levels of effects of one
        // kind that began in one frame are handed out in order of size: how many there are, and of which level, still counts.
        // The recorder looks once in a while and writes down what it finds one after the other, so one look can be 773, 774, 774 ms (spells-chaos
        // 2026-12-28_07-10-15, 190.8 s).
        private static List<Rec> SortedAtOnce(List<Rec> numbers)
        {
            (string Kind, int Number)? Effect(Rec r)
            {
                int dot = r.F[0].LastIndexOf('.');
                return r.F[0].StartsWith("sts.", StringComparison.Ordinal) && dot > 4 && int.TryParse(r.F[0].AsSpan(dot + 1), out int number) && r.Num(1) > 0
                    ? (r.F[0].Substring(0, dot), number) : null;
            }
            const int OneLookMs = 5;
            var looks = new Dictionary<Rec, long>();
            var newest = new Dictionary<string, (long First, long Last)>();
            foreach (var r in numbers.Where(r => Effect(r) != null).OrderBy(r => r.T))
            {
                string kindOf = Effect(r)!.Value.Kind;
                long first = newest.TryGetValue(kindOf, out var look) && r.T - look.First <= OneLookMs ? look.First : r.T;
                newest[kindOf] = (first, r.T);
                looks[r] = first;
            }
            var changed = new Dictionary<Rec, Rec>();
            foreach (var atOnce in looks.GroupBy(l => (l.Value, Effect(l.Key)!.Value.Kind), l => l.Key).Where(b => b.Count() > 1))
                foreach (var (r, level) in atOnce.OrderBy(r => Effect(r)!.Value.Number).Zip(atOnce.OrderBy(r => r.Num(1)).Select(r => r.F[1])))
                    if (r.F[1] != level) changed[r] = new Rec { T = r.T, Index = r.Index, Kind = r.Kind, Key = r.Key, F = new[] { r.F[0], level } };
            return changed.Count == 0 ? numbers : numbers.ConvertAll(r => changed.GetValueOrDefault(r, r));
        }

        // The game counts the marks of a Chaos Lunge over all enemies and wizards, so one that a guest took back again on another body moves the numbers of all that come after
        // it (spells-chaos 2026-12-29_02-06-53, 187.9 s: 18 to 27 on the host and 20 to 29 on the guest, and a mark of level 4 was compared with one of
        // level 2). So the numbers mean nothing: the effects of one kind on one body are paired in the order in which they began, and the guest's take the names of the
        // host's. One without a partner keeps a name of its own, so how many there are, when and of which level still counts.
        private static List<Rec> NamedAsTheHosts(List<Rec> host, List<Rec> guest, int withinMs)
        {
            var there = Counted(host).ToLookup(e => e.Kind);
            var names = new Dictionary<string, string>();
            foreach (var kind in Counted(guest).GroupBy(e => e.Kind))
            {
                foreach (var e in kind) names[e.Begins.F[0]] = e.Begins.F[0] + " of the guest";
                foreach (var (h, g) in Pairing.InOrder(there[kind.Key].ToList(), kind.ToList(), e => e.Begins.T, withinMs)) names[g.Begins.F[0]] = h.Begins.F[0];
            }
            return names.Count == 0 ? guest : guest.ConvertAll(r => names.TryGetValue(r.F[0], out string? name)
                ? new Rec { T = r.T, Index = r.Index, Kind = r.Kind, Key = r.Key, F = r.F.Skip(1).Prepend(name).ToArray() } : r);

            static List<(string Kind, int Number, Rec Begins)> Counted(List<Rec> numbers)
            {
                var all = new List<(string Kind, int Number, Rec Begins)>();
                foreach (var one in numbers.Where(r => r.F[0].StartsWith("sts.", StringComparison.Ordinal)).GroupBy(r => r.F[0]))
                {
                    int dot = one.Key.LastIndexOf('.');
                    if (dot > 4 && int.TryParse(one.Key.AsSpan(dot + 1), out int number) && one.FirstOrDefault(r => r.Num(1) > 0) is Rec begins) all.Add((one.Key[..dot], number, begins));
                }
                return all.OrderBy(e => e.Number).ToList();
            }
        }

        // The recorder writes gold under one slot, since all wizards share one purse.
        private void Balance(string kind, int field, string unit, Rule rule)
        {
            foreach (var (_, host, guest) in Groups("gold"))
                Values(kind, host, kind == "gold" ? WithoutAnnounced(guest, rule.WithinMs) : guest, field, "the purse", unit, rule, null, null, true);
        }

        // A test that loses a trade on purpose says on the host which value the guest's purse has, from when and until when. Left out is
        // one stretch of just that value that begins then and is over then. One that lasts longer, a second one or another value is judged.
        private List<Rec> WithoutAnnounced(List<Rec> guest, long tol)
        {
            var said = _host.InOrder("apart").FindAll(r => r.Key == "gold");
            for (int i = 0; i + 1 < said.Count; i++)
            {
                Rec begin = said[i], end = said[i + 1];
                if (begin.Num(1) != 1 || end.Num(1) != 0) continue;
                int first = guest.FindIndex(r => r.T >= begin.T - tol && r.T <= begin.T + tol && r.Num(0) == begin.Num(0));
                if (first < 0) continue;
                int next = guest.FindIndex(first, r => r.Num(0) != begin.Num(0));
                if (next < 0 || guest[next].T > end.T + tol) continue;
                PurseApart.Add(guest[first].T);
                guest = guest.Where((_, at) => at < first || at >= next).ToList();
            }
            return guest;
        }

        // attack-meets keeps all news of enemies back on the guest until a copy has struck, and says from when until when (kind "apart"). Meanwhile the
        // copies there show older states, and what the host's had for a moment they never show. As late as a copy can be beyond that. One without an end excuses
        // nothing, nor does one that lasts longer than the test ever waits. ground-aims holds back only where one enemy aims, and names it: then only rows about
        // that one are let off, and no effect, which does not say whose it is.
        private bool WhileNewsIsHeld(long t, string about = "")
        {
            const int LongestMs = 2500;
            var said = _guest.InOrder("apart").FindAll(r => r.Key == "news" && (r.Num(0) == 0 || about.StartsWith("enemy " + r.Num(0).ToString("0") + " ", StringComparison.Ordinal)));
            for (int i = 0; i + 1 < said.Count; i++)
                if (said[i].Num(1) == 1 && said[i + 1].Num(1) == 0 && said[i + 1].T - said[i].T <= LongestMs && t >= said[i].T - SameStepMs && t <= said[i + 1].T + SameStepMs) return true;
            return false;
        }

        // Meanwhile the copy stands where the last news left it: about where the host's was when that began.
        private bool StandsWhereTheNewsLeftIt(List<Rec> hs, Rec g, double limit)
        {
            const int NewsMs = 150; // on its way and shown, before it was held
            var begin = _guest.InOrder("apart").FindLast(r => r.Key == "news" && r.Num(1) == 1 && r.T <= g.T);
            if (begin == null || !WhileNewsIsHeld(g.T, "enemy " + g.Key + " ")) return false;
            if (!hs.Exists(h => h.T <= begin.T && h.T >= begin.T - NewsMs && Math.Sqrt(Math.Pow(h.Num(0) - g.Num(0), 2) + Math.Pow(h.Num(1) - g.Num(1), 2)) <= limit)) return false;
            HeldBackByTheTest.Add(g.T);
            return true;
        }

        // The first sample of an enemy comes up to 0.12 s after it appeared, and one that dashed off at once was 1.8 units away by then. Where it appeared
        // is known too (attack-meets 2026-12-28_12-19-07, 376.7 s).
        private bool StandsWhereItSpawned(Rec g, double limit, long lag, long behind) =>
            _hostSpawns[g.Key].Any(s => s.T >= g.T - behind && s.T <= g.T + lag && Math.Sqrt(Math.Pow(s.Num(1) - g.Num(0), 2) + Math.Pow(s.Num(2) - g.Num(1), 2)) <= limit);

        // attack-meets takes one arrow of a guest's archer away while it is on the bow, and says so (kind "apart", "taken"). So the host's has one more, and it hurts
        // once more as it flies: one of each, the shot from about then and the attack before that archer does something else.
        private readonly HashSet<(Rec Said, string Kind)> _takenOnce = new HashSet<(Rec, string)>();

        private bool TakenByTheTest(Rec one, string owner)
        {
            const int DrawnMs = 250, FliesMs = 2000;
            if (!owner.StartsWith('e')) return false;
            foreach (var said in _guest.InOrder("apart").FindAll(r => r.Key == "taken" && "e" + r.Num(0).ToString("0") == owner))
            {
                bool about = one.Kind == "prj" ? Math.Abs(one.T - said.T) <= DrawnMs
                    : one.T >= said.T && one.T <= said.T + FliesMs && !_host.InOrder("est", owner[1..]).Exists(s => s.T > said.T && s.T < one.T);
                if (!about || !_takenOnce.Add((said, one.Kind))) continue;
                HeldBackByTheTest.Add(one.T);
                return true;
            }
            return false;
        }

        // A strike of the copy while its news is held back, as the first spikes of a wave: the host's was stopped before.
        private bool HeldEffect(Rec effect)
        {
            if (!WhileNewsIsHeld(effect.T)) return false;
            HeldBackByTheTest.Add(effect.T);
            return true;
        }

        // room-npcs lets the host refuse a deal that the guest's own talk has just shown, and says so at that moment (kind "apart", "trade": whose, and which sign
        // it is: the banker's joy, the tailor's sparkle). One of that name, on that guest's own screen, just before the refusal.
        private bool RefusedDealOfTheTest(Rec effect)
        {
            const int WayMs = 1000, ClocksMs = 50;
            string slot = _guest.Slot.ToString();
            var said = _host.InOrder("apart").Find(r => r.Key == "trade" && r.F.Length > 2 && r.F[0] == slot && r.F[2] == effect.F[0]
                && effect.T >= r.T - WayMs && effect.T <= r.T + ClocksMs);
            if (said == null || _guest.InOrder("cos").FindLast(r => r.F[0] == effect.F[0] && r.T <= said.T + ClocksMs) != effect) return false;
            HeldBackByTheTest.Add(effect.T);
            return true;
        }

        // In the same test the guest's own tailor has begun to change the outfit as the host's no comes: the old one is off, with its health, for three frames
        // (2026-12-28_19-10-30, 736.0 s: 400 for 52 ms, then 500 again). Only on that guest's screen, and gone within a second of the refusal.
        private bool HealthInARefusedDeal(Rec health, long until)
        {
            const int WayMs = 1000, ClocksMs = 50;
            return _host.InOrder("apart").Any(r => r.Key == "trade" && r.F.Length > 2 && r.F[0] == _guest.Slot.ToString() && r.F[2] == "SparkleAura"
                && health.T >= r.T - WayMs && health.T <= r.T + ClocksMs && until <= r.T + WayMs);
        }

        // A wizard gets another outfit and all of its health in one frame of the host. The health goes with every message about its place, the outfit in one of its own that
        // comes a moment later: until then the guest's wizard has room for no more than the old outfit gives (moments-random 2026-12-29_14-07-29, 91.1 s: 100 for 86 ms, then 550
        // with the outfit). Only less than the host's, only until that outfit is on there, and with the host's health then.
        private bool HealthBeforeItsOutfit(Rec health, long until)
        {
            const int SameMs = 20, WayMs = 200;
            if (!health.Key.StartsWith('w')) return false;
            string slot = health.Key.Substring(1);
            var worn = _host.InOrder("wear", slot).FindLast(r => r.T <= health.T + SameMs);
            var given = worn == null ? null : _host.InOrder("hp", health.Key).Find(r => _host.AtMostAFrame(Math.Min(r.T, worn.T), Math.Max(r.T, worn.T)));
            if (given == null || health.T - worn!.T > WayMs || until - worn.T > WayMs || health.Num(0) >= given.Num(0)) return false;
            var next = _guest.InOrder("hp", health.Key).Find(r => r.T > health.T);
            var there = _guest.InOrder("wear", slot).Find(r => r.T >= health.T);
            return next != null && next.Num(0) == given.Num(0) && there != null && there.F.SequenceEqual(worn.F) && _guest.AtMostAFrame(Math.Min(there.T, next.T), Math.Max(there.T, next.T));
        }

        // The relic that walks over pits leaves a puff on the tile while the wizard stands over one. The guest's own wizard may stand a little beside the host's
        // (up to 0.15, OwnActionPrediction.Tolerance), which at the very edge of a pit is over it or not (relics-15 2026-12-28, 17.9 s: y -6.01 and -5.93, the edge at -6).
        // Only of a wizard that stands on both screens, so far apart at most, with an edge between two tiles between them.
        private bool WalksOnAirAtTheEdge(Rec puff)
        {
            const double Beside = 0.15, OnTheTile = 1;
            if (puff.F[0] != "AirWalkEmitter") return false;
            string own = _guest.Slot.ToString();
            Rec? At(Recording game) => game.InOrder("wiz", own).OrderBy(w => Math.Abs(w.T - puff.T)).FirstOrDefault();
            if (!(At(_host) is Rec there && At(_guest) is Rec here)) return false;
            if (Math.Abs(here.Num(0) - puff.Num(1)) > OnTheTile || Math.Abs(here.Num(1) - puff.Num(2)) > OnTheTile) return false;
            double x = Math.Abs(here.Num(0) - there.Num(0)), y = Math.Abs(here.Num(1) - there.Num(1));
            return x <= Beside && y <= Beside && (Math.Floor(here.Num(0)) != Math.Floor(there.Num(0)) || Math.Floor(here.Num(1)) != Math.Floor(there.Num(1)));
        }

        // The same test lets a guest's turret shoot once more than the host's: one shot of that enemy right after it says so. Its attack names no owner.
        private bool ShotOfTheTest(Rec shot, string owner)
        {
            const int AtOnceMs = 100;
            foreach (var said in _guest.InOrder("apart").FindAll(r => r.Key == "shot"))
                if (shot.T >= said.T && shot.T <= said.T + AtOnceMs && (owner == "-" || owner == "e" + said.Num(0).ToString("0")))
                {
                    var first = _guest.InOrder(shot.Kind).Find(r => r.T >= said.T);
                    if (first != shot) continue;
                    HeldBackByTheTest.Add(shot.T);
                    return true;
                }
            return false;
        }

        // The settings, counters and clocks of the run, each under its own name.
        private void RunNumbers(Rule rule)
        {
            foreach (var (name, host, guest) in Groups("run"))
                Values("run", host, guest, 0, "the run", name, rule, null, null, true);
        }

        // Slow motion and short freezes, as at the death of a boss: 1 where one begins, 0 where it ends.
        private const int SameSlowMs = 40; // two frames: nobody sees the time go on in between

        private static List<(long From, long Ms)> Stretches(Recording recording, string kind)
        {
            var found = new List<(long, long)>();
            long? from = null;
            foreach (var r in Of(recording, kind))
            {
                // One ends and the next begins at once, as when two wizards cast their signatures together.
                if (r.Num(0) != 0 && from == null && found.Count > 0 && r.T - (found[^1].Item1 + found[^1].Item2) <= SameSlowMs)
                {
                    from = found[^1].Item1;
                    found.RemoveAt(found.Count - 1);
                }
                else if (r.Num(0) != 0) from ??= r.T;
                else if (from is long began) { found.Add((began, r.T - began)); from = null; }
            }
            if (from is long still) found.Add((still, recording.Last - still));
            return found;
        }

        // Two signatures one after the other: the time went on for 34 ms between them on one screen and for 45 on the other, so it was one stretch here and two there
        // (moments-random-refused 2026-12-28_15-34-31, 88.9, 178.9 and 245.1 s). Two are one if the other screen has one over just that time.
        private List<(long From, long Ms)> JoinedLike(List<(long From, long Ms)> mine, List<(long From, long Ms)> others)
        {
            // The pause, and by how much another way of the news can lengthen it. A blow between two signatures of one wizard: 34 ms on the host, 115 and 148 on the guests
            // (moments-random-fight 2026-12-30_09-12-03, 276.5 s).
            const int BarelyMs = 160;
            int within = _rules["slow"].WithinMs;
            bool Is((long From, long Ms) a, (long From, long Ms) b) => Math.Abs(a.From - b.From) <= SameStepMs && Math.Abs(a.Ms - b.Ms) <= within;
            var all = new List<(long From, long Ms)>();
            foreach (var one in mine)
            {
                if (all.Count > 0 && one.From - (all[^1].From + all[^1].Ms) <= BarelyMs)
                {
                    var both = (all[^1].From, one.From + one.Ms - all[^1].From);
                    if (others.Exists(o => Is(o, both)) && !others.Exists(o => Is(o, all[^1])))
                    {
                        all[^1] = both;
                        continue;
                    }
                }
                all.Add(one);
            }
            return all;
        }

        // While a signature slows the time down, a few milliseconds become half a second. What one screen did just before the time slowed down there, or a little earlier in it,
        // comes on the other so much later (moments-random-refused 2026-12-28_15-34-31: a wizard landed 0.44 s apart at 210.7 s, a sword came 0.5 s apart at 230.7 s).
        // How much later hangs on how far apart the two slow motions began: 28 times that was the most. If they began together nothing is put off: without that, the second
        // wave of the great Water Blast stood for the first, and one that lay 4.2 units off was not told (124.8 s).
        private const int MostTimes = 40;
        private bool PutOffBySlowMotion(long hostT, long guestT)
        {
            bool hostFirst = hostT < guestT;
            long first = Math.Min(hostT, guestT), second = Math.Max(hostT, guestT);
            var (firstSlow, secondSlow) = hostFirst ? (_slowHost.Value, _slowGuest.Value) : (_slowGuest.Value, _slowHost.Value);
            double ahead = _rules["wst"].GlimpseMs + RoundTrip(first);
            return secondSlow.Any(s => second >= s.From && second <= s.From + s.Ms + _rules["wst"].GlimpseMs && second - first <= s.Ms
                && firstSlow.Any(f => Math.Abs(f.From - s.From) <= SameStepMs && second - first <= MostTimes * Math.Abs(f.From - s.From) && first >= Math.Min(f.From, s.From) - ahead));
        }

        // Of two slow motions that run into each other the second began a little sooner here, so the time was slow for less long, and a cast that began on both
        // screens together was over here. On the other it was not, and a blow ended it (moments-random-refused 2026-12-28_15-34-31, 275.9 s: 60 ms).
        private bool OverWhileTheOthersTimeWasSlow(List<Rec> mine, Rec end, List<Rec> others, bool onGuest)
        {
            if (end.F[0] != "Idle") return false;
            int at = IndexIn(mine, end);
            if (at < 1 || mine[at - 1] is not { } cast || cast.F[0] is "Hurt" or "Frozen" or "Dead" or "Run" or "Idle") return false;
            int same = others.FindIndex(o => o.F[0] == cast.F[0] && Math.Abs(o.T - cast.T) <= SameStepMs);
            if (same < 0 || same + 1 >= others.Count || others[same + 1] is not { } blow || blow.F[0] is not ("Hurt" or "Frozen" or "Dead") || blow.T <= end.T) return false;
            var (here, there) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            return here.Exists(h => h.From >= cast.T - SameStepMs && h.From + h.Ms <= end.T + SameStepMs && there.Exists(t => Math.Abs(t.From - h.From) <= SameStepMs && t.Ms > h.Ms
                && blow.T - end.T <= t.From + t.Ms - (h.From + h.Ms) + _rules["wst"].GlimpseMs));
        }

        // The own wizard's cast was over just as a signature slowed the time down, 16 ms into it. The host's had begun 35 ms later, so a few hundredths of a second of it were left there; they lasted
        // for as long as the slow motion, and a blow ended it (moments-random-versus 2026-12-30_19-09-33, 270.8 s: 0.05 s left, a freeze 0.28 s later).
        // Only if the two slow motions began together, the cast took as long here as is usual, no more was left on the host than its beginning came later and two frames,
        // and the blow came within that slow motion.
        // Or the host's was over then, of any wizard: the signature was the guest's own, so the time slowed there sooner by the way of its press (moments-random-versus 2026-12-31_16-03-18, 261.0 s: 38 ms,
        // 0.05 s of a Chaos Cluster left, a freeze 0.26 s later).
        private bool OverAsTheTimeSlowed(List<Rec> mine, Rec end, List<Rec> others, bool onGuest)
        {
            if (end.F[0] != "Idle" || onGuest && end.Key != _guest.Slot) return false;
            var (slowHere, slowThere) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            double sooner = onGuest ? 0 : RoundTrip(end.T); // how much sooner the time may have slowed there
            int at = IndexIn(mine, end);
            if (at < 1 || mine[at - 1] is not { } cast || !IsCast(cast)) return false;
            int same = others.FindIndex(o => o.F[0] == cast.F[0] && o.T >= cast.T - UsualFrameMs && o.T - cast.T <= SameStepMs);
            if (same < 0 || same + 1 >= others.Count || others[same + 1] is not { } blow || !IsBlow(blow)) return false;
            return slowHere.Exists(h => end.T >= h.From - UsualFrameMs && end.T <= h.From + UsualFrameMs * 2 && slowThere.Exists(t => t.From - h.From <= UsualFrameMs * 2 && h.From - t.From <= UsualFrameMs * 2 + sooner
                && t.From > others[same].T && blow.T > t.From && blow.T <= t.From + t.Ms
                && end.T - cast.T - (t.From - others[same].T) is var left && left > 0 && left <= others[same].T - cast.T + UsualFrameMs * 2 + (onGuest ? 0 : Math.Max(0, h.From - t.From))));
        }

        // The same with the end well within the slow motion, where the clock says nothing: a signature runs the time at a twentieth. A friend's Lightning X-Strike had 16 ms left on the host as the time slowed
        // and was over 329 ms later; on the guests, where it had begun 25 ms later, 20 and 6 ms of it were left when a blow ended it 0.2 s after that (moments-random-versus 2026-12-31_19-27-26, 36.7 s).
        // The cast's last picture says how far it had come in the game's time: here to its end, there not yet, by no more than what the time had slowed down sooner after its beginning, and two frames.
        private bool OverWithinTheSlowMotion(List<Rec> mine, Rec end, List<Rec> others, bool onGuest)
        {
            if (end.F[0] != "Idle" || onGuest && end.Key != _guest.Slot) return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            var (slowHere, slowThere) = onGuest ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            int at = IndexIn(mine, end);
            if (at < 1 || mine[at - 1] is not { } cast || !IsCast(cast)) return false;
            int same = others.FindIndex(o => o.F[0] == cast.F[0] && Math.Abs(o.T - cast.T) <= SameStepMs);
            if (same < 0 || same + 1 >= others.Count || others[same + 1] is not { } blow || !IsBlow(blow) || blow.T <= end.T) return false;
            Rec? LastOf(Recording game, Rec from, long to) => Between(game.InOrder("pic", "w" + from.Key), to - FirstSlowFrameMs, to + FirstSlowFrameMs)
                .LastOrDefault(p => p.T - p.Num(PictureClockMs) >= from.T - FirstSlowFrameMs);
            if (LastOf(here, cast, end.T) is not { } whole || LastOf(there, others[same], blow.T) is not { } part || whole.F[0] != part.F[0]) return false;
            double left = whole.Num(PictureGameMs) - part.Num(PictureGameMs);
            return left > 0 && slowHere.Exists(h => h.From > cast.T && end.T >= h.From && end.T <= h.From + h.Ms && slowThere.Exists(t => t.From > others[same].T && blow.T >= t.From && blow.T <= t.From + t.Ms
                && Math.Abs(t.From - h.From) <= UsualFrameMs * 2 + RoundTrip(end.T)
                && left <= Math.Max(0, h.From - cast.T - (t.From - others[same].T)) + UsualFrameMs * 2));
        }

        // A portal inside a floor brings up the loading screen for half a second, and the host sends nothing of the enemies meanwhile: nobody can see them
        // (playthrough-loop 2026-12-28_09-57-30, 1601 s). The guest hears of what they did with the first message after it.
        private bool BehindTheLoadingScreen(long from, long to)
        {
            // The recorder writes the enemies of a frame before the screen of the same one: a dove was still 1 ms before it (playthrough-hard 2026-12-28, 712.9 s).
            const int FirstNewsMs = 100;
            return _coveredGuest.Value.Any(g => _guest.NotBefore(from, g.From) && to <= g.From + g.Ms + FirstNewsMs
                && _coveredHost.Value.Any(h => h.From <= g.From + g.Ms && h.From + h.Ms >= g.From));
        }

        // boss-last-blow keeps the fall of one boss back on the guest, and names it (kind "apart", "news"). The slow motion of that fall comes as much later there, and runs into the
        // one of the wizards who fell meanwhile (2026-12-30_00-28-20, 17.4 s). Only that of the fall itself: from it on it must last as long as the host's.
        private bool SlowedWithAHeldFall((long From, long Ms) host, (long From, long Ms) guest, Rule rule)
        {
            foreach (var fell in Of(_host, "est").Where(r => r.F[0] == "Dead" && Math.Abs(r.T - host.From) <= SameStepMs))
            {
                if (!_guest.Of("apart").Exists(r => r.Key == "news" && r.F[0] == fell.Key) || !WhileNewsIsHeld(fell.T, "enemy " + fell.Key + " ")) continue;
                var here = Of(_guest, "est").FirstOrDefault(r => r.Key == fell.Key && r.F[0] == "Dead" && r.T >= fell.T);
                if (here == null || !WhileNewsIsHeld(here.T, "enemy " + fell.Key + " ")) continue;
                long ends = guest.From + guest.Ms;
                if (guest.From <= here.T + SameStepMs && ends > here.T && Math.Abs(ends - here.T - (host.From + host.Ms - fell.T)) <= rule.GlimpseMs) return true;
            }
            return false;
        }

        private void SlowMotion(Rule rule)
        {
            var host = _slowHost.Value;
            var guest = _slowGuest.Value;
            Missing(host, guest, "host", "guest", (from, there) => there - DueAfterABreak(from));
            Missing(guest, host, "guest", "host", (from, there) => from - DueAfterABreak(there));

            void Missing(List<(long From, long Ms)> here, List<(long From, long Ms)> there, string side, string other, Func<long, long, long> late)
            {
                foreach (var (from, ms) in here)
                    if (ms >= rule.GlimpseMs && Time.Steady(from, rule.WithinMs + ms)
                        && !there.Any(o => (Math.Abs(o.From - from) <= rule.WithinMs || HeldUp(from, o)) && Math.Abs(o.Ms - ms) <= rule.WithinMs))
                    {
                        if (there.Any(o => side == "host" ? SlowedWithAHeldFall((from, ms), o, rule) : SlowedWithAHeldFall(o, (from, ms), rule))) HeldBackByTheTest.Add(from);
                        else Report("slow", from, $"the {side}'s game was slowed down for {Words.Sec(ms)}, the {other}'s not as long or not within {Words.Sec(rule.WithinMs)}");
                    }
                // Not one of its own in the break, nor one that belongs to another here.
                bool HeldUp(long from, (long From, long Ms) o) => (side == "host" ? o.From >= from : from >= o.From)
                    && late(from, o.From) is var ms && ms >= -SilentMs && ms <= rule.WithinMs
                    && !here.Any(x => x.From != from && Math.Abs(x.From - o.From) <= rule.WithinMs && Math.Abs(x.Ms - o.Ms) <= rule.WithinMs);
            }
        }

        // How many charges an arcana has left. Every cast changes it, so only what stays is judged.
        private void Charges(Rule rule)
        {
            foreach (var ((slot, arcana), host, guest) in Groups("chg", r => (r.Key, r.F[0])))
                Values("chg", SinceItIsHere(_host, slot, FromNone(host, guest)), SinceItIsHere(_guest, slot, FromNone(guest, host)), 1, Wizard(slot), arcana + " charges", rule, null, null, true);

            // Before its first record a wizard has no such arcana, which is recorded as 0 when it loses
            // one. That matters only if the other side says 0 before then.
            List<Rec> FromNone(List<Rec> counts, List<Rec> others)
            {
                bool none = counts.Count == 0 || others.Exists(r => r.T < counts[0].T && r.F[1] == "0");
                return none ? counts.Prepend(new Rec { T = LongAgo, F = new[] { "", "0" } }).ToList() : counts;
            }
        }

        // Holding an item is a value too, 1 or 0. That way an inventory that is taken away and given back
        // while a floor loads is no difference.
        private void Items(Rule rule)
        {
            foreach (var ((slot, item), host, guest) in Groups("item", r => (r.Key, Item: r.F[0].TrimStart('+', '-'))))
            {
                bool heldAtFirst = (host.FirstOrDefault() ?? guest[0]).F[0][0] == '-';
                Values("item", SinceItIsHere(_host, slot, Held(host)), SinceItIsHere(_guest, slot, Held(guest)), 0, Wizard(slot), "", rule, null, null, true, item);

                List<Rec> Held(List<Rec> records)
                {
                    bool before = records.Count > 0 ? records[0].F[0][0] == '-' : heldAtFirst;
                    var held = records.Select(r => new Rec { T = r.T, F = new[] { r.F[0][0] == '+' ? "1" : "0" } }).ToList();
                    held.Insert(0, new Rec { T = LongAgo, F = new[] { before ? "1" : "0" } });
                    return held;
                }
            }
        }

        private const long LongAgo = long.MinValue / 2;

        // A wizard's values stay in force when it is taken away, as after its player has left, and its next one writes down only what differs.
        // If there is none as the comparison begins, they count from when it is there again: a guest that came back while a round
        // ran "never showed" the arcana of a wizard that nobody had (departure 2026-12-28_01-41-21, 82.5 s).
        private List<Rec> SinceItIsHere(Recording game, string wizard, List<Rec> values)
        {
            int old = values.FindLastIndex(r => r.T < Time.Start);
            var seen = game.InOrder("wiz", wizard.TrimStart('w'));
            int next = FirstAtOrAfter(seen, Time.Start);
            if (old < 0 || next == 0 || Time.Start - seen[next - 1].T <= LongestSampleGapMs) return values;
            var since = values.GetRange(old + 1, values.Count - old - 1);
            if (next < seen.Count)
                since.Insert(0, new Rec { T = since.Count > 0 ? Math.Min(since[0].T, seen[next].T) : seen[next].T, Kind = values[old].Kind, Key = values[old].Key, F = values[old].F });
            return since;
        }

        // Each record is the value from then on. settledOnly: a guest value that is replaced within the
        // limit is a step of one change and is not judged. onHost, enemy: the two copies, when the values are an enemy's.
        // With settledOnly a value read less than a glimpse before that copy is gone counts as gone with it.
        private const int FirstNewsMs = 100; // the host sends every 50 ms
        private const int RampStepMs = 600; // a number that glides is read about four times a second

        // A number that glides from one value to another is read at other moments on each screen, so each reads values that
        // the other never read. That counts as the same only on a ramp that came from the same value and ended at the same one.
        private static bool OnTheSameRamp(List<Rec> host, List<Rec> guest, int g, int field, long tol)
        {
            // The records around i that rise (way 1) or fall (-1) one after the other.
            (int First, int Last) Ramp(List<Rec> list, int i, int way)
            {
                bool Step(int a) => list[a + 1].T - list[a].T <= RampStepMs && Math.Sign(list[a + 1].Num(field) - list[a].Num(field)) == way;
                int first = i, last = i;
                while (first > 0 && Step(first - 1)) first--;
                while (last + 1 < list.Count && Step(last)) last++;
                return (first, last);
            }
            double value = guest[g].Num(field);
            foreach (int way in new[] { 1, -1 })
            {
                var (first, last) = Ramp(guest, g, way);
                if (last - first < 2 || first == 0) continue;
                for (int h = 0; h < host.Count; h++)
                {
                    var (from, to) = Ramp(host, h, way);
                    h = to;
                    if (to - from < 2 || from == 0 || guest[g].T < host[from].T - tol || guest[g].T > host[to].T + tol) continue;
                    double one = host[from].Num(field), other = host[to].Num(field);
                    if (value >= Math.Min(one, other) && value <= Math.Max(one, other)
                        && host[from - 1].Num(field) == guest[first - 1].Num(field) && other == guest[last].Num(field)) return true;
                }
            }
            return false;
        }

        private const int FirstInPlay = 0x4000; // EnemyStateSync.DynamicBase

        private static bool CameInPlay(string key) => key.Length > 1 && key[0] == 'e' && int.TryParse(key.Substring(1), out int id) && id >= FirstInPlay;

        private void Values(string kind, List<Rec> host, List<Rec> guest, int field, string who, string unit,
                            Rule rule, Life? onHost, Life? enemy, bool settledOnly, string? item = null)
        {
            long tol = rule.WithinMs;
            long HostUntil(int i) => i + 1 < host.Count ? host[i + 1].T : LastUntil(host[i], onHost);
            long GuestUntil(int i) => i + 1 < guest.Count ? guest[i + 1].T : LastUntil(guest[i], enemy);
            long LastUntil(Rec last, Life? copy) => settledOnly && copy != null && copy.To - last.T < rule.GlimpseMs ? copy.To : long.MaxValue;
            string Difference(Rec r, string here, string there) => r.T < Time.Start
                ? $"{who}: {here} has {(r.F[0] == "1" ? "" : "no ")}item {item}, {there} has {(r.F[0] == "1" ? "none" : "it")}"
                : $"{who}: {(r.F[0] == "1" ? "got" : "lost")} item {item} on the {here}, not on the {there} within {Words.Sec(tol)}";
            int InEffect(List<Rec> list, long t) => LastAt(list, t);
            // The first value that can still hold then. All before it were replaced sooner.
            int FirstUntil(List<Rec> list, long t) => Math.Max(0, FirstAtOrAfter(list, t) - 1);

            bool HadAround(Rec shown)
            {
                for (int h = FirstUntil(host, shown.T - tol); h < host.Count && host[h].T <= shown.T + tol; h++)
                    if (HostUntil(h) >= shown.T - tol && host[h].Num(field) == shown.Num(field)) return true;
                return false;
            }

            // What does not pass (money, relics, charges) and changed while the other game stood still in one long frame, or was on the way as that began, comes after it. What
            // was over by then too need not. Of the test's own 1500 ms no limit of 1 s knew (moments).
            bool CameAfterAStandstill(Rec one, long until, List<Rec> there, Recording other)
            {
                const int FrameMs = 35; // the frame's own row stands up to 21 ms after what it showed
                if (Passing.Contains(kind) || DueAfterStall(one, other) is var stoodUntil && stoodUntil <= one.T) return false;
                return until <= stoodUntil || Between(there, stoodUntil - FrameMs, stoodUntil + tol).Any(r => r.Num(field) == one.Num(field));
            }

            // Until when a test keeps this apart, if it does at t.
            long KeptApart(long t) => kind == "item" && field == 0 ? RelicsKeptApart(who, item, t) : kind == "num" && unit is "Health.healthStat" or "Health.armorStat" ? RelicsKeptApart(who, null, t) : t;

            // Every value the guest shows must be one the host had around then, in the host's order.
            int from = 0;
            var glimpses = new List<Rec>();
            for (int g = 0; g < guest.Count; g++)
            {
                long apartUntil = KeptApart(guest[g].T);
                if (By(guest[g], apartUntil > guest[g].T && GuestUntil(g) <= apartUntil + tol, "KeptApart")) continue; // its row comes a moment after the test saw it
                if (GuestUntil(g) < guest[g].T + rule.GlimpseMs) // gone again before anybody could see it
                {
                    if (Time.Steady(guest[g].T, tol) && !HadAround(guest[g])
                        && !(unit == "shield" && By(guest[g], ReadBetween(host, guest, g, field, tol)))
                        && !(kind == "num" && By(guest[g], OnTheSameRamp(host, guest, g, field, tol))))
                        glimpses.Add(guest[g]);
                    continue;
                }
                // The value that holds at the start is judged there, however old it is.
                long t = Math.Max(apartUntil, Time.Start);
                bool old = guest[g].T < Time.Start;
                var (lo, hi) = Time.Reach(t, tol);
                if ((old && !(Time.JudgesStateAtStart && GuestUntil(g) > t)) || hi > Time.End) continue;
                // The same goes for what is replaced before the floor is ready on both sides.
                long settled = hi > t + tol ? hi : settledOnly ? guest[g].T + tol : t;
                if (Math.Min(GuestUntil(g), Time.End) < settled) continue;

                // A new enemy has the health of its kind until the host's first news of it: until it is shown where it
                // stands, or for two messages. One that never gets that news keeps it, and that is judged.
                // It can also show two: its kind's own, and what the difficulty makes of that. The host may have the same
                // number much later, so it says nothing about the order either.
                // A long frame of the guest puts that off (playthrough 2026-12-28_12-19-09, 699.4 s: 106 ms, with a frame of 104 ms in it).
                // One that is never replaced is no such value, and the search for a frame would go on to the end of the recording.
                double held = enemy == null || GuestUntil(g) == long.MaxValue ? 0 : _guest.LongestFrame(guest[0].T + 1, GuestUntil(g));
                // Not one that came during play: the news of it carries its health (SummonedHealth, O910).
                if (enemy != null && !CameInPlay(guest[g].Key) && GuestUntil(g) <= Math.Max(enemy.Shown, guest[0].T + FirstNewsMs + (held >= LongMs ? held : 0))) continue;

                int found = -1;
                for (int h = Math.Max(from, FirstUntil(host, lo)); h < host.Count && host[h].T <= hi; h++)
                    if (HostUntil(h) >= lo && host[h].Num(field) == guest[g].Num(field)) { found = h; break; }
                if (found >= 0) { from = found; continue; }
                if (kind == "hp" && who == $"wizard in slot {_guest.Slot}" && By(guest[g], HealthInARefusedDeal(guest[g], GuestUntil(g)))) continue;
                if (kind == "hp" && who == $"wizard in slot {_guest.Slot}" && By(guest[g], OldHealthUntilTheHostHadTheOutfit(guest[g], host, guest))) continue;
                if (kind == "hp" && enemy == null && By(guest[g], HealthBeforeItsOutfit(guest[g], GuestUntil(g)))) continue;
                if (kind == "num" && By(guest[g], OnTheSameRamp(host, guest, g, field, tol))) continue;
                if (kind == "num" && By(guest[g], CameAsTheRelicWent(unit, host, guest, onHost, enemy))) continue;
                if (kind == "num" && By(guest[g], LevelOfAThrowThatWasTakenBack(who, unit, guest[g], GuestUntil(g)))) continue;
                if (kind == "chg" && By(guest[g], CameAfterALongFrame(guest[g], _host, host, field, tol))) continue;
                if (By(guest[g], CameAfterAStandstill(guest[g], GuestUntil(g), host, _host))) continue;
                if (kind == "hp" && By(guest[g], HealthBetweenTwoBlowsOfOneFrame(guest[g], host, guest))) continue;
                if (kind == "sign" && By(guest[g], ReadAfterItStoodStill(guest[g], _host, host, field))) continue;
                if (kind == "sign" && onHost == null && By(guest[g], FellInOneLongPicture(guest[g], _guest, _host))) continue;

                int then = InEffect(host, t);
                // The first record only says what the value was when this copy first saw it; the host may not have recorded that.
                if (g == 0 && (host.Count == 0 || host[0].T > hi)) continue;
                Report(kind, t, item != null ? Difference(guest[g], "guest", "host")
                    : $"{who}: guest {unit} {guest[g].F[field]}, host never had {guest[g].F[field]} within {Words.Sec(tol)} "
                    + (then < 0 ? $"(host recorded no {unit})" : $"(host had {host[then].F[field]})"));
            }

            foreach (var first in Flickers(glimpses))
                Report(kind, first.T, $"{who}: guest {unit} flickered, {first.F[field]} and more values that the host never had");

            // Every value that stays on the host must arrive, which includes the final one.
            for (int h = 0; h < host.Count; h++)
            {
                long t = Math.Max(host[h].T, Time.Start), lo = t - tol;
                long due = Math.Max(Time.Reach(t, tol).Hi, Math.Max(Time.Start, enemy?.From ?? Time.Start) + tol);
                if (kind == "run") due = Math.Max(due, DueAfterABreak(t) + tol);
                due = Math.Max(due, KeptApart(host[h].T) + tol);
                if (due > Time.End || HostUntil(h) <= due) continue;
                // Some orbs burst as they are hit, with health left, or get all of it back in the moment they vanish. Nobody can
                // see that, and the guest hears of the death alone. A killing blow leaves none: see below.
                if (onHost?.Died is long died && host[h].Num(field) > 0 && Math.Abs(died - host[h].T) < rule.GlimpseMs) continue;
                bool arrived = false;
                for (int g = FirstUntil(guest, lo); g < guest.Count && guest[g].T <= due && !arrived; g++)
                    arrived = GuestUntil(g) >= lo && guest[g].Num(field) == host[h].Num(field);
                if (!arrived && By(host[h], CameAfterAStandstill(host[h], HostUntil(h), guest, _guest))) continue;
                if (arrived || kind == "chg" && By(host[h], CameAfterALongFrame(host[h], _guest, guest, field, tol))) continue;
                if (kind == "run" && host[h].Key == "defeated" && By(host[h], InTheLastMomentOfALevel(host[h]))) continue;
                if (kind == "num" && By(host[h], CameAsTheRelicWent(unit, host, guest, onHost, enemy))) continue;
                if (kind == "num" && enemy != null && By(host[h], NumberWasNotDueYet(host, h, guest, field, enemy.Died))) continue;
                if (kind == "sign" && By(host[h], ReadAfterItStoodStill(host[h], _guest, guest, field))) continue;
                if (kind == "sign" && onHost == null && By(host[h], FellInOneLongPicture(host[h], _host, _guest))) continue;
                // An enemy's layer changes with its landing, see StillBeforeItInSlowMotion.
                if (kind == "sign" && onHost != null && By(host[h], guest.Exists(r => r.T > t && r.Num(field) == host[h].Num(field) && PutOffBySlowMotion(t, r.T)), "SignInSlowMotion")) continue;
                // The 0 of an enemy that dies need not be shown: its bar goes with it. A copy that dies at once is gone before its health is read,
                // and one whose floor the host left in the same moment goes with that floor, behind the loading screen.
                if (kind == "hp" && onHost != null && host[h].Num(field) <= 0 && (enemy?.Died <= due || By(host[h], FloorLeftAtOnce(onHost.Died ?? host[h].T, LateDeathMs), "FloorLeftAtOnce"))) continue;

                if (kind == "hp" && onHost == null && By(host[h], ToldAfterTheHostsLongPicture(host[h], guest, field, tol))) continue;
                if (kind == "hp" && onHost != null && By(host[h], StruckAsTheFloorWasLeft(guest, t))) continue;
                if (kind == "hp" && onHost != null && By(host[h], SetRightBeforeTheHostStoodStill(host, h, guest, field))) continue;
                if (kind == "hp" && onHost != null && By(host[h], HealthOfOneThatWasTakenAway(host, h, guest, field, onHost, enemy, rule.GlimpseMs))) continue;

                int then = InEffect(guest, t);
                if (then < 0) then = InEffect(guest, due);
                // From before the guest came: nothing changed since, so the guest had nothing to record.
                if (then < 0 && host[h].T < Time.Start) continue;
                string had = then < 0 ? $"guest recorded no {unit}"
                    : $"guest had {guest[then].F[field]} " + (then + 1 == guest.Count || GuestUntil(then) > Time.End ? "until the end"
                        : $"until {Clock(GuestUntil(then))}, then {guest[then + 1].F[field]}");
                Report(kind, t, item != null ? Difference(host[h], "host", "guest")
                    : $"{who}: host {unit} {host[h].F[field]}, guest never showed {host[h].F[field]} within {Words.Sec(tol)} ({had})");
            }
        }

        // The numbers are read four times a second. The shield of the last boss loses fifty in that time, and each copy reads it at another
        // moment: the host had this value between two readings. Only on the way down or up, the same on both; one that goes back and forth is none.
        private static bool ReadBetween(List<Rec> host, List<Rec> guest, int g, int field, long tol)
        {
            if (g == 0 || g + 1 == guest.Count) return false;
            double value = guest[g].Num(field);
            int way = Math.Sign(guest[g + 1].Num(field) - value);
            bool Between(double from, double to) => way != 0 && Math.Sign(value - from) == way && Math.Sign(to - value) == way;
            if (!Between(guest[g - 1].Num(field), guest[g + 1].Num(field))) return false;
            for (int h = 0; h + 1 < host.Count; h++)
                if (Math.Abs(host[h + 1].T - guest[g].T) <= tol && Between(host[h].Num(field), host[h + 1].Num(field))) return true;
            return false;
        }

        // The host's last blow on a floor, in the frame that brings up its loading screen. The guest's was up 14 ms later, before the news of the blow could be shown, and
        // the enemy goes with that floor (moments-rooms 2026-12-28_14-04-47, 163.3 s).
        private const int LastFrameMs = 50;
        // The guest's counts from the host's, not from the blow: once the host loads it sends no health any more (moments-rooms at 120 pictures a second 2026-12-31_16-46-12, 121.9 s:
        // the host's came 25 ms after the blow, the guest's 29 ms after that).
        private bool StruckAsTheFloorWasLeft(List<Rec> guest, long t) =>
            _coveredHost.Value.Any(h => t >= h.From - LastFrameMs && t <= h.From + h.Ms
                && _coveredGuest.Value.Any(g => g.From <= Math.Max(t, h.From) + LastFrameMs && t <= g.From + g.Ms && guest.Count > 0 && guest[0].T < g.From))
            && _host.Of("scene").Any(s => s.T > t && s.T - t < LongestLoadMs);

        // A level load pauses the wizards in its first frame; the next scene follows.
        private bool FloorLeftAtOnce(long t, long withinMs) =>
            _host.Of("wst").Any(w => w.F[0] == "Paused" && w.T >= t && w.T - t < withinMs
                                     && _host.Of("scene").Any(s => s.T > w.T && s.T - w.T < LongestLoadMs));
        private const int LongestLoadMs = 2000;
        // A copy finishes its attack before it dies (LateAttack.LongestSec). Two that attacked as they were killed had not yet, 52 ms later, as the test left the floor (rooms-earth-2
        // 2026-12-29_16-53-24, 274.6 s); the third, which was not held up, had fallen.
        private const int LateDeathMs = 150;

        // ---- single events --------------------------------------------------------------------------

        // A death before the start is no event to compare any more, but who is dead then must agree.
        private void DeadAtStart(Rule rule)
        {
            if (!Time.JudgesStateAtStart || !Time.Steady(Time.Start + rule.WithinMs, rule.WithinMs)) return;
            foreach (var (slot, host, guest) in Groups("wst"))
            {
                // Null while it is just changing or not known.
                bool? Dead(List<Rec> states)
                {
                    int i = states.FindLastIndex(r => r.T <= Time.Start);
                    if (i < 0) return null;
                    bool dead = states[i].F[0] == "Dead";
                    bool changing = states.Exists(r => Math.Abs(r.T - Time.Start) <= rule.WithinMs && (r.F[0] == "Dead") != dead);
                    return changing ? null : dead;
                }
                bool? h = Dead(host), g = Dead(guest);
                if (h != null && g != null && h != g)
                    Report("dead", Time.Start, $"{Wizard(slot)}: {(h.Value ? "dead" : "alive")} on the host, {(g.Value ? "dead" : "alive")} on the guest");
            }
        }

        private void Deaths(string kind)
        {
            foreach (var (key, host, guest) in Groups(kind))
                Events(kind, host, guest, t => (kind == "dead" ? Entity(key, t) : Enemy(key, t)) + (kind == "dead" ? ": died" : ": was removed as dead"));
        }

        // The wizard of this player casts a round trip sooner on its own screen, but a trap that it left behind goes off with the news of the host. So a Fire Bounce flew before the
        // Vacuum Shot of an Air Trap there and 33 and 60 ms after it on the host (moments-random-fight 2026-12-30_09-12-03, 93.8 s, and 09-21-49, 91.2 s). Two shots of its hand keep their order.
        private bool OwnCastBeforeATrap((Rec Host, Rec Guest) trap, (Rec Host, Rec Guest) cast)
        {
            const int CloseMs = 100;
            if (trap.Host.F[0] != "w" + _guest.Slot || cast.Host.T - trap.Host.T > CloseMs || trap.Guest.T - cast.Guest.T > CloseMs) return false;
            return LeftBehind(_host, trap.Host) && LeftBehind(_guest, trap.Guest) && !LeftBehind(_host, cast.Host) && !LeftBehind(_guest, cast.Guest);
        }

        // Its attack, written down beside it, is of another arcana than the one that the wizard is casting.
        private bool LeftBehind(Recording screen, Rec shot)
        {
            const double Beside = 0.5;
            var state = screen.InOrder("wst", shot.F[0].Substring(1)).LastOrDefault(r => r.T <= shot.T);
            var attack = Between(screen.InOrder("atk"), shot.T - SameStepMs, shot.T + SameStepMs)
                .Where(a => a.F[0] == shot.F[0] && Math.Abs(a.Num(2) - shot.Num(2)) <= Beside && Math.Abs(a.Num(3) - shot.Num(3)) <= Beside).OrderBy(a => Math.Abs(a.T - shot.T)).FirstOrDefault();
            return state != null && attack != null && attack.F[1] != state.F[0];
        }

        private void Appearances(string kind, Func<Rec, string> owner, Func<Rec, string> prefab)
        {
            string What(string who, string name, long t) =>
                kind == "min" ? $"minion {name} appeared" : who == "-" ? $"projectile {name} of no known owner appeared" : $"{Entity(who, t)}: projectile {name} appeared";

            if (kind == "prj")
            {
                var recorded = owner;
                var thrownBack = new HashSet<Rec>(new[] { _host, _guest }.SelectMany(game => game.InOrder("prj").FindAll(r => By(r, ThrownBackAtOnce(r, game)))));
                owner = r => thrownBack.Contains(r) ? "-" : recorded(r);
            }
            var pairs = new List<(Rec Host, Rec Guest)>();
            var takenBack = kind == "prj" ? TakenBack() : HelpersTakenBack();
            foreach (var ((who, name), host, guest) in Groups(kind, r => (owner(r), prefab(r))))
                pairs.AddRange(Events(kind, host.FindAll(r => !By(r, NeverShot(r, host, _host, guest, _guest, _usualLag.Value)) && !By(r, LastBeatOnOneScreen(r))), guest.FindAll(r => !By(r, NeverShot(r, guest, _guest, host, _host, -_usualLag.Value)) && !By(r, LastBeatOnOneScreen(r)) && !By(r, MadeAsTheNewsOfItsEndCame(r)) && !takenBack.Contains(r)), t => What(who, name, t)));

            if (kind != "prj") return;
            foreach (var same in pairs.GroupBy(p => (Who: owner(p.Host), Name: prefab(p.Host))))
                ShotsTurned(EachFromItsPlace(same.ToList()), t => What(same.Key.Who, same.Key.Name, t));
            foreach (var one in pairs.GroupBy(p => owner(p.Host)).Where(o => o.Key != "-"))
            {
                (Rec Host, Rec Guest)? last = null;     // the one the guest showed last so far
                foreach (var p in one.OrderBy(p => p.Host.T).ThenBy(p => p.Host.Index))
                {
                    if (last is var (h, g) && p.Host.T > h.T && p.Guest.T < g.T && Time.Steady(p.Host.T, 0) && !By(h, OwnCastBeforeATrap((h, g), p)) && !By(h, BeatBesideTheNextThrow((h, g), p)))
                        Report(kind, h.T, $"{Entity(one.Key, h.T)}: host fired {prefab(h)} before {prefab(p.Host)}, guest showed them the other way round");
                    if (last == null || p.Guest.T >= last.Value.Guest.T) last = p;
                }
            }
        }

        // A shot that a shield throws back belongs to nobody any more. Of a fan of five the first was thrown back in the very frame in which it was made, so it is
        // written down as the wizard's there and as nobody's on the guest (playthrough-air 2026-12-28_10-42-22, 1118.5 s). Only beside others of its fan.
        private static bool ThrownBackAtOnce(Rec shot, Recording game)
        {
            const int FanMs = 200;
            const double Near = 2;
            return shot.F[0][0] == 'w'
                && game.OfItsFrame(game.InOrder("cos"), shot.T).Any(c => c.F[0] == "ReflectEffect" && Math.Abs(c.Num(1) - shot.Num(2)) <= Near && Math.Abs(c.Num(2) - shot.Num(3)) <= Near)
                && Between(game.InOrder("prj"), shot.T, shot.T + FanMs).Any(o => o.F[0] == "-" && o.F[1] == shot.F[1]);
        }

        // The guest heard from the host that a shot of its own screen never was, and ended it. Only a short sight is
        // excused: the news of the host takes a round trip, and it comes when the host's cloud of missiles has ended.
        // An enemy's shot that went out again is excused only while nobody can have noticed it.
        private const double EnemyShownMs = 50;

        // When what the guest took back had been made. How long it was shown is written by the clock of the frames, which stands still within one, and the word itself by the
        // clock on the wall. In a long frame the word comes late by as much of it as was over (stun-edge-versus 2026-12-28_17-33-58, 31.7 s: 73 of 88 ms).
        private double MadeAt(Rec word, double shownMs)
        {
            // For what the mod cut off or wiped not only the longest frames: 25 ms into one of 44 the word was written, and what it took had come 27 ms before the moment reckoned without it
            // (clear-view-versus-4p 2027-01-02_03-43-12, 51.0 s). Not for the others: lines of beams that stayed would go with those that were taken back.
            var frame = (word.Kind is "hush" or "wipe" ? _guest.SlowFrames(word.T, word.T) : _guest.Hitches(word.T, word.T)).FirstOrDefault();
            return (frame == null ? word.T : frame.T - frame.Num(1)) - shownMs;
        }

        // How far this moment is from the one in which that was made. Made in the same long frame as the word, it was noted late in it as well: two arrows, gone after
        // 1 ms at the end of a frame of 66 ms, were looked for at its beginning (last-shots 2026-12-29_01-26-37, 164.5 s).
        private double OffItsMaking(Rec word, double shownMs, long t)
        {
            double from = MadeAt(word, shownMs), to = Math.Max(from, word.T - shownMs);
            return Math.Max(0, Math.Max(from - t, t - to));
        }

        private HashSet<Rec> TakenBack()
        {
            if (_takenBack != null) return _takenBack;
            const int SameShotMs = 50, CloudEndMs = 500;
            const double EnemyFlownUnits = 1, SetsOutPerMs = 0.02, FliesPerMs = 0.016; // the fastest of 108 that went out in the recordings of 2026-12-28
            var gone = new HashSet<Rec>();
            // Time that stood still for everybody is no time that it was seen for. A Twister was thrown 13 ms after another wizard's signature stopped the time, and lay there for 0.61 s
            // until the signature struck the host's wizard, who had not thrown yet (moments-random-versus 2026-12-30_23-32-58, 169.3 s).
            double Ran(Rec word, double shownMs) => Math.Max(GameMs(_slowGuest.Value, word.T - (long)shownMs, word.T), GameMs(_slowHost.Value, word.T - (long)shownMs, word.T));
            foreach (var back in _guest.Of("back"))
            {
                if (back.F.Length > 2 && back.F[2] == "ended") continue; // it had ended by itself: it ran its whole life here
                double shownMs = back.Num(1) * 1000;
                bool ofAnEnemy = back.Key.StartsWith("e");
                double late = ofAnEnemy ? DeathsLate(back.T) : 0;
                if (Ran(back, shownMs) > (ofAnEnemy ? EnemyShownMs + late : RoundTrip(back.T) + CloudEndMs)) continue;
                bool farther = ofAnEnemy && back.F.Length > 2 && back.Num(2) > EnemyFlownUnits + late * FliesPerMs;
                var shot = _guest.Of("prj").Where(r => r.F[0] == back.Key && r.F[1] == back.F[0] && !gone.Contains(r) && !_dropped.Exists(d => ReferenceEquals(d.Guest, r)) && OffItsMaking(back, shownMs, r.T) <= SameShotMs)
                    .OrderBy(r => OffItsMaking(back, shownMs, r.T)).FirstOrDefault();
                if (shot == null) continue;
                // A wind rogue's slash sets out at some 36 units a second and slows down: 1.2 units in its first two frames (playthrough-fire 2026-12-30_14-35-48, 435.6 s).
                // As far as that only if it is known why the host has none: its enemy had been struck out of this very attack.
                if (farther && (back.Num(2) > EnemyFlownUnits + shownMs * SetsOutPerMs || !AfterItsEnd(shot))) continue;
                if (DroppedByTheHostsWizard(shot, back)) continue; // the host had it too
                gone.Add(shot);
                if (Time.Steady(shot.T, _rules["prj"].WithinMs)) ShotsTakenBack.Add(shot.T);
            }
            // Drills of a dash or an arcana go out through the list of things that a cast made (RefusedThings), and that says "gone" and not "back". Three of a refused Vine Dash
            // were there for 50 ms, and were told (moments-random 2026-12-29_13-17-58, 164.2 s). Each word takes one, and only a wizard's: what an enemy makes is judged with its strikes.
            foreach (var word in _guest.Of("gone"))
            {
                double shownMs = word.Num(2) * 1000;
                if (!word.Key.StartsWith('w') || word.F.Length < 4 || word.F[3] != "1" || shownMs > RoundTrip(word.T) + CloudEndMs) continue;
                var shot = _guest.Of("prj").Where(r => r.F[0] == word.Key && r.F[1] == word.F[0] && !gone.Contains(r) && OffItsMaking(word, shownMs, r.T) <= SameShotMs)
                    .OrderBy(r => OffItsMaking(word, shownMs, r.T)).FirstOrDefault();
                // A line of a dash that a blow cut goes out so too, and the host has made its own: those two are one (14-07-22, 318.4 s).
                int Beside(Recording game) => shot == null ? 0 : Between(game.InOrder("prj"), shot.T - _rules["prj"].WithinMs, shot.T + _rules["prj"].WithinMs)
                    .Count(r => r.F[0] == shot.F[0] && r.F[1] == shot.F[1] && !gone.Contains(r));
                if (shot == null || Beside(_host) >= Beside(_guest)) continue;
                gone.Add(shot);
                if (Time.Steady(shot.T, _rules["prj"].WithinMs)) ShotsTakenBack.Add(shot.T);
            }
            return _takenBack = gone;
        }

        // The same for the seekers and minions of a cast that a blow stopped on the host before it called them. The guest's wizard showed the cast at once, and at the host's word they went
        // out in the frame of the blow, after 0.16 s (cast-back-seekers 2026-12-30_00-38-31, 12.5 s; cast-back-minions 00-42-34, 13.1 s). Each word takes one helper of its own
        // wizard and name, and only where the guest showed more of them than the host: one that stays is told.
        private HashSet<Rec> HelpersTakenBack()
        {
            if (_helpersTakenBack != null) return _helpersTakenBack;
            const int SameHelperMs = 50, LongestMs = 500;
            var gone = new HashSet<Rec>();
            foreach (var word in _guest.Of("gone"))
            {
                double shownMs = word.Num(2) * 1000;
                if (!word.Key.StartsWith('w') || word.F.Length < 4 || word.F[3] != "1" || shownMs > RoundTrip(word.T) + LongestMs) continue;
                string name = word.F[0] + "Player" + word.Key[1..];
                var helper = _guest.Of("min").Where(r => r.F[0] == name && !gone.Contains(r) && OffItsMaking(word, shownMs, r.T) <= SameHelperMs)
                    .OrderBy(r => OffItsMaking(word, shownMs, r.T)).FirstOrDefault();
                int Beside(Recording game) => helper == null ? 0 : Between(game.InOrder("min"), helper.T - _rules["min"].WithinMs, helper.T + _rules["min"].WithinMs)
                    .Count(r => r.F[0] == name && !gone.Contains(r));
                if (helper != null && Beside(_host) < Beside(_guest)) gone.Add(helper);
            }
            return _helpersTakenBack = gone;
        }

        // Phantom Lancers were taken back in the frame in which they had come, and with them the portal and the burst of each, which the guest says itself ("wipe": which, where, and
        // after how long; soak-versus-4p 2026-12-30_08-25-10, 1729.2 s). A lancer is an effect too, "PhantomLancer.0", and its word ("gone") names no place.
        // Each word takes one effect with it, and no longer a sight than other things that go have. A guest that leaves the portal there says nothing, and that is told.
        private HashSet<Rec> WentWithItsThing()
        {
            if (_wentWithTheirThing != null) return _wentWithTheirThing;
            const int SameMs = 20, LateMs = 500;
            const double SamePlace = 0.1;
            var went = new HashSet<Rec>();
            foreach (var word in _guest.Of("wipe").Concat(_guest.Of("gone").Where(g => g.Key.StartsWith('w') && g.F.Length > 3 && g.F[3] == "1")))
            {
                bool wiped = word.Kind == "wipe";
                double shownMs = word.Num(wiped ? 3 : 2) * 1000;
                if (shownMs > RoundTrip(word.T) + LateMs) continue;
                var effect = _guest.Of("cos").Where(r => !went.Contains(r) && OffItsMaking(word, shownMs, r.T) <= SameMs
                        && (wiped ? r.F[0] == word.F[0] && Off(r, 1, word, 1) <= SamePlace : r.F[0].StartsWith(word.F[0] + ".", StringComparison.Ordinal)))
                    .OrderBy(r => OffItsMaking(word, shownMs, r.T)).FirstOrDefault();
                if (effect != null) went.Add(effect);
            }
            return _wentWithTheirThing = went;
        }

        // The flash and the glow with which such a helper comes, in its frame and at its place or at the wizard's, one unit beside it.
        private bool OfAHelperTakenBack(Rec effect)
        {
            const double Beside = 1.1;
            return effect.F[0] is "LightningHitEffect" or "LightningAuraEffect"
                && HelpersTakenBack().Any(m => m.F[0].StartsWith("LightningMinion", StringComparison.Ordinal) && _guest.SameFrame(m.T, effect.T) && Off(effect, 1, m, 1) <= Beside);
        }

        // helpers lets the guest hear of deaths so many ms later, and says from when until when (kind "apart"): what an enemy had not shot any more goes out
        // that much later (2026-12-28_04-43-16, 277.6 s). 0: not then. A stretch without an end excuses nothing.
        private double DeathsLate(long t)
        {
            var said = _guest.InOrder("apart").FindAll(r => r.Key == "death");
            int begin = said.FindLastIndex(r => r.T <= t);
            return begin >= 0 && said[begin].Num(1) == 1 && begin + 1 < said.Count && said[begin + 1].Num(1) == 0 ? Math.Min(said[begin].Num(0), MostLateMs) : 0;
        }

        private const double MostLateMs = 100;

        // An archer lays the arrow on its bow as the attack begins and shoots it a second later. When a blow or another
        // attack comes first, the arrow is gone again: one screen can draw it for a frame, the other not at all. The draw
        // can last a little longer on one screen, so it is left out on both if it was cut short on either. That is said of the
        // same arrow only, the nearest to each other: one that was only drawn 0.4 s before a real one, in an earlier attack, is another.
        // The super archer's other two attacks shoot the same arrows at once: those count, whatever comes next.
        private const int DrawMs = 500;

        // later: by how much the other screen shows an enemy's things later than this one. Two arrows 0.13 s apart, and a guest 0.1 s behind: its first one was
        // nearer to the host's second (playthrough-hard 2026-12-28_07-15-55, 76.0 s).
        private static bool NeverShot(Rec projectile, List<Rec> beside, Recording own, List<Rec> others, Recording other, long later)
        {
            if (OnlyDrawn(projectile, own)) return true;
            return IsLaidOnABow(projectile, own) && Nearest(others, projectile.T + later) is Rec same && Math.Abs(same.T - later - projectile.T) <= DrawMs
                && ReferenceEquals(Nearest(beside, same.T - later), projectile) && OnlyDrawn(same, other)
                && !other.InOrder("est", same.F[0].Substring(1)).Any(r => r.T > same.T && r.T <= projectile.T + later && r.F[0].EndsWith("Attack"));
        }

        private static Rec? Nearest(List<Rec> records, long t) => records.OrderBy(r => Math.Abs(r.T - t)).FirstOrDefault();

        private static bool IsLaidOnABow(Rec projectile, Recording recording) =>
            projectile.F.Length > 1 && projectile.F[1] is "ArrowLarge" or "BaseArrow" && projectile.F[0].StartsWith('e')
            && recording.InOrder("est", projectile.F[0].Substring(1)).LastOrDefault(r => !IsLater(r, projectile))?.F[0]
                is not ("SuperArcherStrafeShot" or "SuperArcherSpreadShot");

        private static bool OnlyDrawn(Rec projectile, Recording recording)
        {
            return IsLaidOnABow(projectile, recording)
                && recording.InOrder("est", projectile.F[0].Substring(1)).Exists(r => IsLater(r, projectile) && r.T <= projectile.T + DrawMs);
        }

        // Also of two in the same millisecond: a super archer drew its bow and went over to its strafe at once, on the host within one, on the guest 2 ms apart
        // (attack-meets 2026-12-28_16-14-50, 344.1 s).
        private static bool IsLater(Rec one, Rec than) => one.T > than.T || one.T == than.T && one.Index > than.Index;

        // By wizard, enemy or whatever the key is. The recording has them sorted so already; each asker gets lists of its own, for some take out what they have dealt with.
        private IEnumerable<(string Key, List<Rec> Host, List<Rec> Guest)> Groups(string kind)
        {
            if (kind is "cos" or "snd") return Groups(kind, r => r.Key);
            Dictionary<string, List<Rec>> host = _host.ByKey(kind), guest = _guest.ByKey(kind);
            List<Rec> Its(Dictionary<string, List<Rec>> all, string key) => all.TryGetValue(key, out var its) ? new List<Rec>(its) : new List<Rec>();
            return host.Keys.Union(guest.Keys).Select(k => (k, Its(host, k), Its(guest, k)));
        }

        private IEnumerable<(TKey Key, List<Rec> Host, List<Rec> Guest)> Groups<TKey>(string kind, Func<Rec, TKey> key)
        {
            var host = Of(_host, kind).ToLookup(key);
            var guest = Of(_guest, kind).ToLookup(key);
            var ofTheTest = kind is "cos" or "snd" ? StrikesOfLateDrills(kind) : null;
            if (kind is "cos" or "snd")
            {
                var held = HeldFarewells(kind);
                if (held.Count > 0)
                {
                    host = Of(_host, kind).Where(r => !held.Contains(r)).ToLookup(key);
                    guest = Of(_guest, kind).Where(r => !held.Contains(r)).ToLookup(key);
                }
            }
            return host.Select(g => g.Key).Union(guest.Select(g => g.Key))
                       .Select(k => (k, ofTheTest == null ? host[k].ToList() : host[k].Where(r => !ofTheTest.Contains(r)).ToList(), guest[k].ToList()));
        }

        // fresh-drill makes a drill of the host's too late in the frame on purpose, so that it strikes an icicle at once, and says so for each (kind "apart", "drill", with its place):
        // 40 such strikes of the host's alone (2026-12-29_16-44-22, 35.5 s). Left out is the one spark and the one sound of that strike, 13 to 16 ms after the word, and only if the
        // guest has none there: a drill of the guest's that struck too would be the fault that the test is about.
        private HashSet<Rec>? StrikesOfLateDrills(string kind)
        {
            const int NextStepMs = 50;
            const double BesideDrill = 1.5;
            var words = _host.InOrder("apart").Where(a => a.Key == "drill").ToList();
            if (words.Count == 0) return null;
            string name = kind == "cos" ? "HitSparkEmitter" : "ImpactEarth";
            bool IsThere(Rec r, Rec word) => r.F[0] == name && Math.Abs(r.Num(1) - word.Num(0)) <= BesideDrill && Math.Abs(r.Num(2) - word.Num(1)) <= BesideDrill;
            var left = new HashSet<Rec>();
            foreach (var word in words)
            {
                var struck = Between(_host.InOrder(kind), word.T, word.T + NextStepMs).FirstOrDefault(r => IsThere(r, word) && !left.Contains(r));
                if (struck == null || Between(_guest.InOrder(kind), word.T - NextStepMs, word.T + 2 * NextStepMs).Any(r => IsThere(r, word))) continue;
                left.Add(struck);
                By(struck, true, "StrikeOfALateDrill");
            }
            return left;
        }

        // The host's Earth Drill met somebody just as the guest's dash was over. The guest makes its drill once more there, so that the blow is seen, and says so (kind "apart", "drill", with its
        // place and wizard). It comes and goes with a sound and an effect of its own, and strikes as a new attack: the host has none of that (soak-versus-4p 2026-12-30_08-25-10, 1464.4 s).
        // Only that, there, and of that wizard: what it does to whom it strikes is judged as ever.
        private bool OfADrillMadeOnceMore(string kind, Rec shown)
        {
            const int LongestMs = 1500;
            const double BesideIt = 1.5;
            int x = kind == "atk" ? 2 : 1;
            if (kind == "atk" ? shown.F[1] != "UseEarthDrill" : !DrillShows.Contains(shown.F[0])) return false;
            return _guest.InOrder("apart", "drill").Any(made => made.F.Length > 2 && _guest.NotBefore(shown.T, made.T) && shown.T - made.T <= LongestMs
                && (kind != "atk" || shown.F[0] == "w" + made.F[2])
                && Math.Abs(shown.Num(x) - made.Num(0)) <= BesideIt && Math.Abs(shown.Num(x + 1) - made.Num(1)) <= BesideIt);
        }

        private static readonly string[] DrillShows = { "Drill", "RockFormShort", "RockFormEffect", "RockDebrisEmitter" };

        // By how much the guest usually shows an enemy's new state later than the host: the middle one of all.
        private long UsualLag()
        {
            var lags = new List<long>();
            foreach (var (h, g) in _lives)
                if (h != null && g != null)
                    foreach (string state in h.States.Select(r => r.F[0]).Distinct())
                        lags.AddRange(Pairing.InOrder(h.States.FindAll(r => r.F[0] == state), g.States.FindAll(r => r.F[0] == state),
                            r => r.T, _rules["est"].WithinMs).Select(p => p.Guest.T - p.Host.T));
            lags.Sort();
            return lags.Count == 0 ? 0 : lags[lags.Count / 2];
        }

        // Pairs the same event on both sides and reports what is left over.
        private List<(Rec Host, Rec Guest)> Events(string kind, List<Rec> host, List<Rec> guest, Func<long, string> what)
        {
            const int SameEventMs = 30000;      // further apart it is not called late but missing
            int tol = _rules[kind].WithinMs;

            // What an enemy fires comes as late as its states do; else a volley every 0.13 s would be paired with the next one.
            long lag = kind == "prj" && host.Concat(guest).All(r => !r.F[0].StartsWith('w')) ? _usualLag.Value : 0;
            var pairs = Pairing.InOrder(host, guest, r => r.T, tol, lag);
            // What a blow stopped on one screen only has no partner. It is the last before the blow, not the one
            // that is furthest from the other screen's.
            if (kind == "prj")
            {
                while (WithoutStopped(guest, pairs.Select(p => p.Guest), r => (r.F[0] == "w" + _guest.Slot && By(r, CastIntoAStun(r.T))) || By(r, Interrupted(r, _guest, _host)) || By(r, AtItsWorkAsTheBlowCame(r, false)),
                                      others => Pairing.InOrder(host, others, r => r.T, tol, lag)) is var (g, others, fit))
                {
                    (guest, pairs) = (others, fit);
                }
                while (WithoutStopped(host, pairs.Select(p => p.Host), r => By(r, Interrupted(r, _host, _guest)) || By(r, AtItsWorkAsTheBlowCame(r, true)) || By(r, OfAStrikeOfTheDying(r)),
                                      others => Pairing.InOrder(others, guest, r => r.T, tol, lag)) is var (h, others, fit))
                {
                    (host, pairs) = (others, fit);
                    _stopped.Add(h);
                }
                var diedAtOnce = host.Except(pairs.Select(p => p.Host))
                    .Where(r => r.F[0].StartsWith('e') && By(r, EndedByItsDeath(r.F[0].Substring(1), r.T) != null)).ToList();
                host = host.Except(diedAtOnce).ToList();
                _stopped.AddRange(diedAtOnce);
            }
            var onlyHost = host.Except(pairs.Select(p => p.Host)).ToList();
            var onlyGuest = guest.Except(pairs.Select(p => p.Guest)).ToList();
            // A death while the other game stood still in one long frame, or on the way as that began, can only come after it.
            if (kind is "dead" or "edie")
                foreach (var h in onlyHost.ToList())
                    if (onlyGuest.Find(g => Math.Abs(DueAfterStall(h, _guest) - DueAfterStall(g, _host)) <= tol) is { } after)
                    {
                        By(h, true, "DiedInAStandstill");
                        onlyHost.Remove(h);
                        onlyGuest.Remove(after);
                        pairs.Add((h, after));
                    }

            bool Judged(Rec r) => Time.Steady(r.T, tol);
            foreach (var h in onlyHost.Where(Judged))
            {
                if (kind == "prj" && (TakenByTheTest(h, h.F[0]) || By(h, LaidOnByOneThatDiedAsItsCopyBegan(h)))) continue;
                var late = onlyGuest.Where(x => Math.Abs(x.T - h.T) <= SameEventMs).OrderBy(x => Math.Abs(x.T - h.T)).FirstOrDefault();
                if (late != null) onlyGuest.Remove(late);
                if (kind == "edie" && late != null && By(h, FlewOffFromAWizardPutElsewhere(h.Key, h.T))) continue;
                Report(kind, h.T, $"{what(h.T)} on the host, on the guest " + (late == null
                    ? $"not within {Words.Sec(tol)}" : $"{Words.Lag(late.T - h.T)} (limit {Words.Sec(tol)})"));
            }
            foreach (var x in onlyGuest.Where(Judged).Where(x => kind != "prj" || !By(x, ShotOfTheTest(x, x.F[0])) && !By(x, ShotBehindTheLoadingScreen(x))))
                Report(kind, x.T, $"{what(x.T)} on the guest, on the host not within {Words.Sec(tol)}");
            return pairs;
        }

        // Loot on the floor goes by the host's id. Compared is what lies where, and when it is gone; the way a
        // coin hops or flies to a wizard is up to each screen and not recorded.
        private void Loot(Rule rule)
        {
            LootAtStart(rule);
            int tol = rule.WithinMs;
            var goneOnHost = Of(_host, "lgon").ToLookup(r => r.Key);
            var goneOnGuest = Of(_guest, "lgon").ToLookup(r => r.Key);
            bool Near(Rec a, Rec b) => Math.Abs(a.T - b.T) <= tol;
            static string What(Rec r) => $"drop {r.Key} ({r.F[0]}{(Recording.Named(r.F[1]) == "" ? "" : " " + r.F[1])})";
            string To(Rec r) => r.F[0] == "-" ? "nobody" : "the " + Entity(r.F[0], r.T);

            foreach (var (_, host, guest) in Groups("loot"))
            {
                foreach (var h in host.Where(r => Time.Steady(r.T, tol)))
                {
                    var g = guest.FirstOrDefault(r => Near(r, h));
                    if (g == null)
                    {
                        // Taken before the guest could show it.
                        if (!goneOnHost[h.Key].Any(r => r.T >= h.T && Near(r, h)))
                            Report("loot", h.T, $"{What(h)} fell on the host, on the guest not within {Words.Sec(tol)}");
                    }
                    else if (g.F[0] != h.F[0] || g.F[1] != h.F[1])
                        Report("loot", h.T, $"{What(h)} on the host is {What(g)} on the guest");
                    else if (Math.Sqrt(Math.Pow(g.Num(2) - h.Num(2), 2) + Math.Pow(g.Num(3) - h.Num(3), 2)) > rule.Distance)
                        Report("loot", h.T, $"{What(h)} lies at {h.F[2]}, {h.F[3]} on the host, at {g.F[2]}, {g.F[3]} on the guest");
                }
                foreach (var g in guest)
                {
                    // Gone on the host before the guest showed it. While a floor loads the guest may still hear
                    // of it, but then it must go at once.
                    var gone = goneOnHost[g.Key].LastOrDefault(r => r.T <= g.T);
                    if (gone == null || host.Any(r => r.T >= gone.T && r.T <= g.T + tol)) continue;
                    long due = Time.Reach(g.T, tol).Hi;
                    bool late = Time.Steady(g.T, tol) ? gone.T < g.T - tol
                        : g.T >= Time.Start && due <= Time.End && !goneOnGuest[g.Key].Any(r => r.T >= g.T && r.T <= due);
                    if (late) Report("loot", g.T, $"{What(g)} fell on the guest, on the host it was gone {Words.Lag(gone.T - g.T)}");
                }
                // A newcomer is told of what fell long ago.
                foreach (var g in guest.Where(r => Time.Steady(r.T, tol) && !host.Any(h => h.T <= r.T + tol)))
                    Report("loot", g.T, $"{What(g)} fell on the guest, the host has no such drop");

                foreach (var gone in goneOnHost[host.Concat(guest).First().Key].Where(r => Time.Steady(r.T, tol)))
                {
                    var g = guest.LastOrDefault(r => r.T <= gone.T + tol);
                    if (g == null) continue;
                    var there = goneOnGuest[g.Key].Where(r => Near(r, gone)).MinBy(r => Math.Abs(r.T - gone.T));
                    if (there == null)
                        Report("loot", gone.T, $"{What(g)} was gone on the host, on the guest not within {Words.Sec(tol)}");
                    // Who took it is what a player sees: a coin and its number go to that wizard. Recordings from before package RECORDWHOSE do not say it. Told and not judged:
                    // the guest's own wizard, which takes at once, before the host has said who was first (FloorLootSync.Touched, GoesTo); and what went to somebody on one screen only.
                    else if (gone.F.Length > 0 && there.F.Length > 0 && gone.F[0] != there.F[0])
                    {
                        string text = $"{What(g)} went to {To(gone)} on the host, to {To(there)} on the guest";
                        if (gone.F[0] == "-" || there.F[0] == "-" || there.F[0] == "w" + _guest.Slot) Warn(gone.T, text);
                        else Report("loot", gone.T, text);
                    }
                }
                foreach (var gone in goneOnGuest[host.Concat(guest).First().Key].Where(r => Time.Steady(r.T, tol)))
                {
                    if (host.Any(r => r.T <= gone.T + tol) && !goneOnHost[gone.Key].Any(r => Near(r, gone)))
                        Report("loot", gone.T, $"{What(host[0])} was gone on the guest, on the host not within {Words.Sec(tol)}");
                }
            }
        }

        // What fell or was taken before the start is no event to compare any more, but what lies there then must agree.
        private void LootAtStart(Rule rule)
        {
            if (!Time.JudgesStateAtStart || !Time.Steady(Time.Start + rule.WithinMs, rule.WithinMs)) return;
            // The drop, or null when there is none. known: false while that is just changing.
            Rec? Lies(Recording recording, List<Rec> drops, string id, out bool known)
            {
                var gone = Of(recording, "lgon").Where(r => r.Key == id).ToList();
                known = !drops.Concat(gone).Any(r => Math.Abs(r.T - Time.Start) <= rule.WithinMs);
                long floor = recording.Of("scene").LastOrDefault(r => r.T <= Time.Start)?.T ?? 0;
                var drop = drops.LastOrDefault(r => r.T >= floor && r.T <= Time.Start);
                return drop == null || gone.Any(r => r.T >= drop.T && r.T <= Time.Start) ? null : drop;
            }
            foreach (var (id, host, guest) in Groups("loot"))
            {
                Rec? h = Lies(_host, host, id, out bool hostKnown), g = Lies(_guest, guest, id, out bool guestKnown);
                if (!hostKnown || !guestKnown || (h == null) == (g == null)) continue;
                var drop = (h ?? g)!;
                Report("loot", Time.Start, $"drop {id} ({drop.F[0]}{(Recording.Named(drop.F[1]) == "" ? "" : " " + drop.F[1])}) lies on the {(h != null ? "host, not on the guest" : "guest, not on the host")}");
            }
        }

        // Takes one projectile that a blow stopped out of a volley with one too many, if the others then fit as well.
        private static (Rec Stopped, List<Rec> Others, List<(Rec, Rec)> Pairs)? WithoutStopped(List<Rec> fired, IEnumerable<Rec> paired,
            Func<Rec, bool> stopped, Func<List<Rec>, List<(Rec, Rec)>> pair, int volleyMs = 1000)
        {
            int fitted = paired.Count();
            var alone = fired.Except(paired).ToList();
            foreach (var one in fired.Where(r => alone.Exists(a => Math.Abs(a.T - r.T) <= volleyMs) && stopped(r)).Reverse())
            {
                var others = fired.Where(r => r != one).ToList();
                var pairs = pair(others);
                if (pairs.Count == fitted) return (one, others, pairs);
            }
            return null;
        }

        // A blow stops a spell. When it lands just as the spell goes off, one screen can show the projectile
        // and the other the blow a frame sooner. shown: the recording that has the projectile.
        private bool Interrupted(Rec projectile, Recording shown, Recording other)
        {
            string slot = projectile.F[0].TrimStart('w');
            bool Hit(Recording recording, long from, long to) => Between(recording.InOrder("wst", slot), from, to).Any(r => r.F[0] is "Hurt" or "Dead");
            long t = projectile.T;
            // It must be the same blow, the shot or stroke must be over with it or be taken back, and nothing may stay of what it struck. Without these three it also excused one that
            // flew on, and one that hurt somebody on one screen only.
            bool EndedByTheSameBlow() => Between(shown.InOrder("wst", slot), t, t + _rules["prj"].InterruptedMs).FirstOrDefault(r => r.F[0] is "Hurt" or "Dead") is { } blow
                && SameBlowThere(blow, shown, other) != null && IsOverWith(projectile, blow, shown) && !StruckMore(shown, other, slot, t, blow.T);
            return projectile.F[0].StartsWith('w') && (EndedByTheSameBlow() || By(projectile, StruckInALongFrame()) || By(projectile, AsEverybodyWasStopped()) || shown == _guest && (By(projectile, OvertakenByTheBlow(projectile)) || By(projectile, SecondHalfOfInterrupted(projectile))));

            // The whole of it fell into one long frame of the other game, and the blow was there at the end of that frame: no stroke could begin in it
            // (versus-match 2026-12-28_07-04-07, 283.6 s: a frame of 123 ms, and 51 ms from the guest's stroke to its blow). The frame is written down at the end
            // of the next one, so the blow can stand well before it (versus-match-chaos 2026-12-28_09-12-47, 261.8 s: 26 ms). Only one more stroke of what
            // the other's wizard was doing already: a cast that it never began is one that was refused, and what is left of that is a fault.
            string StateAt(Recording game, long at) => game.InOrder("wst", slot).FindLast(r => r.T <= at)?.F[0] ?? "";
            bool StruckInALongFrame() => StateAt(other, t) is var doing && doing != "" && doing == StateAt(shown, t) && other.Feel("hitchMs").Exists(f => f.T >= t && f.T - f.Num(1) <= t
                && Hit(other, t, f.T) && Hit(shown, t, f.T + _rules["prj"].InterruptedMs));

            // The way out stops all wizards, on every screen when it hears of it. The second flame of a volley came 232 ms after its cast had begun, 12 ms before that; the
            // host's cast had been stopped after 215 ms (playthrough-earth 2026-12-28_14-19-06, 699.5 s). Only the same cast, stopped on both sooner than it takes.
            bool AsEverybodyWasStopped()
            {
                const int StoppedMs = 50;
                var own = shown.InOrder("wst", slot);
                int last = own.FindLastIndex(r => r.T <= t);
                if (last < 0 || last + 1 == own.Count || own[last + 1].F[0] != "Paused" || own[last + 1].T - t > StoppedMs) return false;
                var others = other.InOrder("wst", slot);
                int stop = others.FindIndex(r => r.F[0] == "Paused" && Math.Abs(r.T - own[last + 1].T) <= _rules["wst"].WithinMs);
                return stop > 0 && others[stop - 1].F[0] == own[last].F[0] && others[stop].T - others[stop - 1].T < t - own[last].T;
            }
        }

        // The host's wizard was hit before its stroke could strike, and the guest's had struck. Both had begun it together (the own wizard acts sooner than the host's), and in the
        // game's own time the host's had run for less than the guest's needed. Four kinds of it:
        // a death slowed the time down, and the blow came half a second later: 20 ms of the stroke had run, the guest's struck after 46 (versus-match-chaos 2026-12-29_06-12-38, 144.9 s);
        // the guest's began 81 ms sooner, 65 ms had run, it struck after 95 (versus-match-chaos 2026-12-29_20-35-48, 143.1 s; 110.1 s: the blow in the frame of 50 ms that it was due in);
        // the host's game stood for 148 ms, and one stroke came out of it instead of two (versus-match-air 2026-12-29_20-36-03, 260.3 s, on the friends' screens);
        // the host's wizard died 3 ms after its leap had begun, the guest's landed after 19 (moments-1 2026-12-29_20-42-16, 64.1 s: that strike is written without its owner).
        private bool OvertakenByTheBlow(Rec attack)
        {
            return FirstKeptFromTheHost(attack) != null;
        }

        // Of the strokes of this cast like this one, the first that the host's wizard did not live or stand to strike. Null if there is none, or the host's had the time for it.
        private Rec? FirstKeptFromTheHost(Rec attack, bool pitToo = false)
        {
            string slot = attack.F[0].StartsWith('w') ? attack.F[0].TrimStart('w') : attack.F[0] == "-" && attack.F[1] == "Player" + _guest.Slot ? _guest.Slot : "";
            bool Alike(Rec r) => r.F[0] == attack.F[0] && r.F[1] == attack.F[1];
            if (slot == "" || CutSoonerThere(slot, attack.T, pitToo) is not { } both) return null;
            var here = Between(_guest.InOrder("atk"), both.Mine.T, both.Ended.T).Where(Alike).ToList();
            int there = Between(_host.InOrder("atk"), both.Its.T, both.Blow.T).Count(Alike);
            // A friend's copy strikes by the host's word. Only of several strokes one can be missing there, those that one long frame of the host's took together.
            // That frame can also lie between the two beginnings: a copy had just begun a Throw Boulder as the host stood still for 410 ms, and threw it. The host's came out of that frame and was hit after
            // 82 ms, 100 before its throw (soak-versus-4p 2026-12-30_08-25-10, 801.7 s, two friends' screens).
            if (slot != _guest.Slot && (there == 0 || !_host.Feel("hitchMs").Exists(f => f.T > Math.Min(both.Its.T, both.Mine.T) && f.T - f.Num(1) < both.Blow.T))) return null;
            return there < here.Count && both.Ran < both.Needed(here[there].T) ? here[there] : null;
        }

        // What an own strike shows a frame after it, when the host's wizard was cut off in between: a Tele Strike's line, 18 ms after the strike, and the host's wizard fell into a
        // pit 2 ms after its own (moments-1 2026-12-29_20-42-16, 75.2 s).
        // And what is left of any wizard's stroke that a blow kept from the host's: the whirl of an Air Spin that the blow broke off 2 ms after it (versus-match 2026-12-29_20-41-31, 187.2 s).
        // It comes as the stroke's shot ends, and that was 1.1 s later when the blow was a death and slowed the time down (playthrough 2026-12-29_20-57-30, 1043.1 s).
        private bool ShownBeforeTheBlow(Rec effect)
        {
            const int BlowMs = 35;
            string own = "w" + _guest.Slot;
            var strokes = Between(_guest.InOrder("atk"), effect.T - BlowMs, effect.T).Where(a => a.F[0].StartsWith('w')).ToList();
            bool ItsShotEnds(Rec a) => _guest.OfItsFrame(_guest.InOrder("went", "a" + a.Key), effect.T).Any();
            var ended = Between(_guest.InOrder("atk"), effect.T - LongestSlowMs, effect.T - BlowMs - 1).Where(a => a.F[0].StartsWith('w') && ItsShotEnds(a));
            if (strokes.Concat(ended).Any(a => Between(_guest.InOrder("wst", a.F[0][1..]), a.T, effect.T).Any(r => r.F[0] is "Hurt" or "Dead") && Interrupted(a, _guest, _host)
                && !Between(_host.InOrder("atk"), a.T - SameStepMs, a.T + SameStepMs).Any(h => h.F[0] == a.F[0] && h.F[1] == a.F[1]))) return true;
            // The line of a Tele Strike's second strike, which goes as the pit ends the cast (the same run, 75.4 s), and the end of a whirl that a Heroic Leap's last strike left behind.
            const string WhirlsEnd = "TornadoEnd";
            const double Beside = 0.5;
            bool castEnds = _guest.OfItsFrame(_guest.InOrder("wst", _guest.Slot), effect.T).Any(r => r.F[0] is "Hurt" or "Dead" or "Fall");
            if (ended.Concat(castEnds ? Between(_guest.InOrder("atk"), effect.T - SameStepMs, effect.T) : Enumerable.Empty<Rec>()).Concat(effect.F[0] == WhirlsEnd ? Between(_guest.InOrder("atk"), effect.T - LongestSlowMs, effect.T).Where(a => a.F[0] == own
                    && Math.Abs(a.Num(2) - effect.Num(1)) <= Beside && Math.Abs(a.Num(3) - effect.Num(2)) <= Beside) : Enumerable.Empty<Rec>())
                .Any(a => a.F[0] == own && FirstKeptFromTheHost(a, pitToo: true) is { } first && a.T >= first.T)) return true;
            return strokes.Any(a => a.F[0] == own)
                && CutSoonerThere(_guest.Slot, effect.T, pitToo: true) is { } both && both.Ran < both.Needed(effect.T);
        }

        // The same cast on both screens at that moment, ended by the same blow on both: its beginning and its end here and there, how long the host's had run in the game's time, and
        // how long the guest's needed until a moment. Null if it is not so.
        private (Rec Mine, Rec Ended, Rec Its, Rec Blow, double Ran, Func<long, double> Needed)? CutSoonerThere(string slot, long t, bool pitToo = false)
        {
            const int ClockMs = 15, FrameMs = 17;
            bool IsBlow(Rec r) => r.F[0] is "Hurt" or "Dead" || pitToo && r.F[0] == "Fall";
            // Strokes that follow each other are one row of the same name, and it is the row's beginning that counts: which of them is missing cannot be told.
            Rec? Row(Recording game, long at)
            {
                var steps = game.InOrder("wst", slot);
                int i = steps.FindLastIndex(r => r.T <= at);
                if (i < 0 || steps[i].F[0] is "Idle" or "Run" || IsBlow(steps[i])) return null;
                while (i > 0 && steps[i - 1].F[0] == steps[i].F[0]) i--;
                return steps[i];
            }
            if (Row(_guest, t) is not { } mine) return null;
            // The blow that ended it on the guest, and the same one on the host.
            var ended = Between(_guest.InOrder("wst", slot), t, t + LongestSlowMs).FirstOrDefault(r => r.F[0] != mine.F[0]);
            if (ended == null || !IsBlow(ended)) return null;
            var blow = Between(_host.InOrder("wst", slot), ended.T - SameStepMs, ended.T + SameStepMs).FirstOrDefault(IsBlow);
            if (blow == null || (blow.F[0] == "Fall") != (ended.F[0] == "Fall") || Row(_host, blow.T - 1) is not { } its || its.F[0] != mine.F[0]) return null;
            // A friend's copy never begins before the host's. After a long frame the host's begins in the next one (the 801.7 s below: 16 ms after it).
            if (BegunLater(its, mine, _host) > (slot == _guest.Slot ? SameStepMs : ClockMs + (_host.HeldUp(mine.T, its.T) > 0 ? FrameMs : 0)) || mine.T - its.T > (slot == _guest.Slot ? ClockMs : SameStepMs)) return null;
            var stood = _host.Feel("hitchMs").Where(f => f.T > its.T && f.T - f.Num(1) < blow.T).ToList();
            double ran = GameMs(_slowHost.Value, its.T, blow.T) - stood.Sum(f => Math.Min(f.T, blow.T) - Math.Max(f.T - f.Num(1), its.T));
            // What was due in the last frame before the long one is struck at its end.
            return (mine, ended, its, blow, ran, at => GameMs(_slowGuest.Value, mine.T, at) + (stood.Count > 0 ? FrameMs : 0));
        }

        // How much later a cast began in this game than on the other screen, without a long frame of this game in between: the press waited for its end. An Air Spin of the guest's
        // own began 218 ms before the host's, which stood still for 153 ms of them, so the two were not taken for one cast (versus-match 2026-12-31_00-43-53, 248.5 s: the guest's
        // struck after 125 ms, and the host's was hit 46 ms after its beginning).
        private static long BegunLater(Rec its, Rec mine, Recording game) => its.T <= mine.T ? its.T - mine.T : its.T - mine.T - (long)game.HeldUp(mine.T, its.T);

        // The third stroke of a Shock Touch lets a burst go 150 ms after it, whatever has become of the wizard. If the stroke is one that a blow kept from the host's wizard,
        // so is the burst (versus-match-chaos 2026-12-29_20-35-48, 69.0 s).
        private bool SecondHalfOfInterrupted(Rec attack)
        {
            const int HalvesMs = 200;
            if (!attack.F[0].StartsWith('w') || _guest.InOrder("wst", attack.F[0].TrimStart('w')).FindLast(r => r.T <= attack.T)?.F[0] is not ("Hurt" or "Dead")) return false;
            var first = Between(_guest.InOrder("atk"), attack.T - HalvesMs, attack.T - 1).LastOrDefault(r => r.F[0] == attack.F[0]);
            return first != null && first.F[1] != attack.F[1] && Interrupted(first, _guest, _host);
        }

        // A guest's own wizard acts at once, and the host refuses what reaches it after a blow. The guest shows it
        // until it hears of that blow. Only that: the blow must end it on the guest, and must have hit the host's
        // wizard before the press could get there, which takes about as long as the news of the blow took.
        // A parry is a blow too, and also takes the wizard out of what it did (relics-duel-10 2026-12-27_23-49-28, 56.7 s). It must be one on both.
        // The clocks of the two games are off by some ms, so that blow can seem to come a little later there than here (relics-duel-11
        // 2026-12-28_03-16-18, 67.4 s: 3 ms).
        private bool CastIntoAStun(long t, bool pitToo = true)
        {
            const int FramesMs = 35, ClockMs = 15;
            // The host's wizard had stepped into a pit is such a blow too (moments-random 2026-12-29_01-12-12, 209.0 and 303.0 s: 26 ms before the press, 36 ms after it).
            // Standing there free is no cast: FreeAtTheEdge has narrower limits for that.
            const string Parry = "PlayerParry", Pit = "Fall";
            Rec? Blow(Recording recording, long from, long to) => Between(recording.InOrder("wst", _guest.Slot), from, to)
                .FirstOrDefault(r => r.F[0] is "Hurt" or "Frozen" or "Dead" or Parry || pitToo && r.F[0] == Pit);
            var here = Blow(_guest, t, t + 2 * LongestTripMs);
            if (here == null) return false;
            var there = Blow(_host, here.T - LongestTripMs, here.T + ClockMs);
            if (there == null || (here.F[0] == Parry) != (there.F[0] == Parry) || (here.F[0] == Pit) != (there.F[0] == Pit)) return false;
            if (there.T <= t + (here.T - there.T) + FramesMs || StillOnItsWay(t, there.T, FramesMs) || ReadAFrameBefore(t, there.T, FramesMs)) return true;
            // The press waited while the host's game stood in one long frame, and the blow was decided in the frame that ended it, before the press was
            // looked at (relics-duel-1 2026-12-28_14-49-41, 123.6 s: a frame of 61 ms, the blow 68 ms after the press).
            return _host.Feel("hitchMs").Exists(f => f.T - f.Num(1) <= t + FramesMs && f.T >= t && Math.Abs(there.T - f.T) <= FramesMs);
        }

        // When a boss dies, the game removes what hangs on it, and the guest goes to its death at once. What the
        // host's boss began just before that nobody saw. Returns when it began the state that its death ended.
        private long? EndedByItsDeath(string id, long t)
        {
            const int AtOnceMs = 100;
            if (_hostSpawns[id].LastOrDefault(r => r.T <= t)?.F[0].EndsWith("Boss") != true) return null;
            var states = _host.InOrder("est", id);
            int i = states.FindLastIndex(r => r.T <= t);
            return i >= 0 && i + 1 < states.Count && states[i + 1].F[0] == "Dead" && states[i].F[0] != "Dead"
                && states[i + 1].T - states[i].T <= AtOnceMs ? states[i].T : null;
        }

        // The orbs of a boss go with him, without a death of their own. One that began its attack 18 ms before showed a charge for 45 ms on the host, for
        // lasers that never came (boss-sync-last3 2026-12-28_04-08-23, 18.0 s).
        private long? GoneWithItsBoss(string id, long t)
        {
            const int AtOnceMs = 100;
            long? began = _host.InOrder("est", id).LastOrDefault(r => r.T <= t)?.T, gone = _host.InOrder("edie", id).FirstOrDefault(r => r.T >= t)?.T;
            return gone - began <= AtOnceMs && _hostSpawns.Any(e => e.Key != id && e.LastOrDefault(r => r.T <= t)?.F[0].EndsWith("Boss") == true
                && Between(_host.InOrder("est", e.Key), began!.Value, gone!.Value).Any(r => r.F[0] == "Dead")) ? began : null;
        }

        // A friend that cast and fell within one frame: its press came to the guests with its fall, so they show the fall and nothing of the cast (moments-4
        // 2026-12-29_01-40-28, 66.7 s: a Flame Shield Dash, 5 ms). Only what began with that cast, at that wizard, and only if the guest shows the fall.
        private bool OfACastInTheFrameOfItsFall(Rec effect)
        {
            const int SameFallMs = 500;
            const double Beside = 3;
            // The shield that this dash had already put up goes out over the fallen wizard with a puff of smoke and a burst.
            const int ShieldMs = 1000;
            const double AtTheShield = 2;
            if (effect.F[0] is "SmokeEmitter" or "FireBurst" && Between(_host.InOrder("cos"), effect.T - ShieldMs, effect.T - 1).Any(c => c.F[0] == "FlameShield"
                && Math.Abs(c.Num(1) - effect.Num(1)) <= AtTheShield && Math.Abs(c.Num(2) - effect.Num(2)) <= AtTheShield && OfACastInTheFrameOfItsFall(c))) return true;
            return _host.WithinAFrameOf(_host.InOrder("wst"), effect.T).Where(cast => _host.NotAfter(cast.T, effect.T)).Any(cast =>
            {
                if (cast.Key == _guest.Slot || cast.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall" or "Idle" or "Run") return false;
                var next = _host.InOrder("wst", cast.Key).Find(s => s.T > cast.T || s.T == cast.T && s.Index > cast.Index);
                if (next?.F[0] != "Dead" || !_host.AtMostAFrame(cast.T, next.T) || !_host.NotAfter(effect.T, next.T)) return false;
                var there = _guest.InOrder("wst", cast.Key);
                return there.Exists(s => s.F[0] == "Dead" && Math.Abs(s.T - next.T) <= SameFallMs) && !there.Exists(s => s.F[0] == cast.F[0] && Math.Abs(s.T - cast.T) <= SameFallMs)
                    && PlaceAt(_host.InOrder("wiz", cast.Key), cast.T) is var (x, y) && Math.Abs(effect.Num(1) - x) <= Beside && Math.Abs(effect.Num(2) - y) <= Beside;
            });
        }

        // Effects that come with such a projectile or such a state which the guest did not show.
        private bool OfInterrupted(Rec effect)
        {
            return _stopped.Any(p => _host.SameFrame(p.T, effect.T))
                || _hostSpawns.Any(e => EndedByItsDeath(e.Key, effect.T) is long died && _host.NotAfter(effect.T, died) || GoneWithItsBoss(e.Key, effect.T) is long went && _host.NotAfter(effect.T, went));
        }

        // Kind "warn" is what tells a player of an attack before it strikes (circles on the floor, aim lines); it goes the same way.
        private static string Noun(string kind) => kind == "warn" ? "warning" : "attack";

        // Where attacks strike. Only the place: whether one is missing is judged by AttacksMissing.
        // Two enemies can use the same attack at once and nothing tells them apart, so any order will do.
        // The arcana sweeps put their knights back between two steps, and say so (kind "apart"). One had begun its swing in that very frame, at its old
        // place, and guests heard of the swing with the new one (spells-earth 2026-12-28_05-02-54, 315.5 s). Only that frame, and only if
        // the guest's strikes where the host's would have after the way that the test moved it.
        private bool PutElsewhereByTheTest(Rec h, Rec g, Rule rule)
        {
            const int SameFrameMs = 16;
            if (!h.F[0].StartsWith('e') || Turned(h, g) > rule.Degrees) return false;
            string id = h.F[0][1..];
            var put = _host.InOrder("apart").Find(r => r.Key == "put" && r.Num(0).ToString("0") == id && r.T >= h.T && r.T <= h.T + SameFrameMs);
            if (put == null) return false;
            var bodies = _host.InOrder("ene", id);
            var before = bodies.LastOrDefault(r => r.T <= h.T);
            var after = bodies.Find(r => r.T > put.T);
            return before != null && after != null && Apart(h, g, after.Num(0) - before.Num(0), after.Num(1) - before.Num(1)) <= rule.Distance;
        }

        // The host's game stood still in one long frame, and a friend's copy went on with its combo. Its stroke was made before the host's wizard had even begun
        // that one, with the aim that its player had until then (versus-match-air 2026-12-28_07-14-23, 223.8 s: a frame of 139 ms). Only the way of it.
        private bool MadeWhileTheHostStoodStill(Rec h, Rec g)
        {
            if (!h.F[0].StartsWith('w') || h.F[0] == "w" + _guest.Slot) return false;
            // Of a quick series the host's later one may be the one that is left over, so by the first cast after that frame.
            return _host.Feel("hitchMs").Exists(r => r.Num(1) >= SilentMs && g.T >= r.T - r.Num(1)
                && _host.InOrder("wst", h.F[0][1..]).Find(s => s.T >= r.T) is { } begun && begun.F[0] == h.F[1] && begun.T - r.T <= SilentMs && g.T < begun.T && h.T >= begun.T);
        }

        private static bool IsAimLine(Rec warning) => warning.Kind == "warn" && warning.F[1] == "AimLine";

        // The way to a wizard that stands on the archer is any way at all (playthrough-hard 2026-12-28_07-15-55, 77.5 s: the test had put it there, 0.0 units
        // off on the host and 0.6 on the guests).
        private bool AimsAtOneThatItStandsOn(Rec h, Rec g)
        {
            const double OnHost = 0.5, OnGuest = 1;
            if (!IsAimLine(h)) return false;
            return _host.Of("wiz").Select(r => r.Key).Distinct().Any(slot => Stands(_host, h, slot) <= OnHost && Stands(_guest, g, slot) <= OnGuest);

            static double Stands(Recording game, Rec line, string slot) => game.InOrder("wiz", slot).LastOrDefault(r => r.T <= line.T) is Rec at && line.T - at.T <= SampleMs
                ? Math.Sqrt(Math.Pow(at.Num(0) - line.Num(2), 2) + Math.Pow(at.Num(1) - line.Num(3), 2)) : double.MaxValue;
        }

        // The test puts wizards from place to place at once, and says so (kind "apart", "wizard": from where to where). An archer that began to aim in that
        // moment pointed to the old place on the host and to the new one on the guest, or the other way round (the same run, 734.9 s). Nothing else moves
        // an aim so, and any other way is a fault. If it was put onto the archer itself, any way is right there (playthrough-earth 2026-12-28_11-56-16, 740.5 s).
        private bool AimsAsATargetIsPutElsewhere(Rec h, Rec g, Rule rule)
        {
            const int AroundMs = 50;
            if (!IsAimLine(h) || TurnOf(_host, h) is not { } there || TurnOf(_guest, g) is not { } here || there.F[0] == Unsaid || here.F[0] == Unsaid) return false;
            // All may be put there at once, and then another one is the nearest (791.3 s, below).
            var puts = Between(_host.InOrder("apart"), h.T - AroundMs, Math.Max(h.T, there.T) + AroundMs).Where(put => put.Key == "wizard" && put.F.Length > 5).ToList();
            return puts.Exists(put => PointsTo(h, there, put, 2)) && puts.Exists(put => PointsTo(g, here, put, 4)) || puts.Exists(put => PointsTo(h, there, put, 4)) && puts.Exists(put => PointsTo(g, here, put, 2));

            bool PointsTo(Rec line, Rec turn, Rec put, int x)
            {
                const double OnIt = 0.5;
                double far = Math.Sqrt(Math.Pow(put.Num(x) - line.Num(2), 2) + Math.Pow(put.Num(x + 1) - line.Num(3), 2));
                if (far <= OnIt) return true;
                double way = turn.Num(0) * Math.PI / 180;
                // From foot to foot; the line goes from the bow to the body, which are up to so much off that. A wizard 1.0 units away was aimed at 22 degrees beside that way
                // (playthrough-fire 2026-12-29_21-30-33, 791.3 s, where the turn was written down 16 ms before the wizards were put there).
                return Between(Math.Cos(way), Math.Sin(way), put.Num(x) - line.Num(2), put.Num(x + 1) - line.Num(3)) <= rule.Degrees + Math.Atan(OnIt / far) * 180 / Math.PI;
            }
        }

        // ground-aims held the news of one archer back, so its copy began to aim up to half a second after the host's. By then the wizard that the host's had aimed at
        // was blown away, and both archers aimed at the next (2026-12-28_22-48-25, 163.6 s: 33 degrees). It has to point to a wizard all the same.
        private bool AimsLateAsTheNewsWasHeld(Rec g, Rule rule)
        {
            if (!IsAimLine(g) || !g.F[0].StartsWith('e') || !WhileNewsIsHeld(g.T, "enemy " + g.F[0][1..] + " ") || TurnOf(_guest, g) is not { } here || here.F[0] == Unsaid) return false;
            double way = here.Num(0) * Math.PI / 180;
            return _guest.Of("wiz").Select(r => r.Key).Distinct().Any(slot => _guest.InOrder("wiz", slot).LastOrDefault(r => r.T <= g.T) is Rec at && g.T - at.T <= SampleMs
                && Between(Math.Cos(way), Math.Sin(way), at.Num(0) - g.Num(2), at.Num(1) - g.Num(3)) <= rule.Degrees);
        }

        private void AttackPlaces(string kind, Rule rule)
        {
            foreach (var ((who, name), allHost, allGuest) in Groups(kind, r => (r.F[0], r.F[1])))
            {
                if (Array.IndexOf(rule.Ignore, name) >= 0) continue;
                var (host, guest) = NotWhileLied(who, allHost, allGuest, rule);
                bool Judged(Rec r) => Time.Steady(r.T, rule.WithinMs) && !NearChange(r.T);
                bool Near(Rec a, Rec b) => Math.Abs(a.T - b.T) <= rule.WithinMs;

                // As many pairs as possible that are at the same place and fly the same way.
                var matching = new Matching<Rec>(guest, h =>
                {
                    List<(double X, double Y)>? offs = null;
                    return Between(guest, h.T - LongestSlowMs, h.T + LongestSlowMs).Where(x => Near(x, h) || PutOffBySlowMotion(h.T, x.T) || KickPutOffAsTheCopyWasBehind(h, x, host, guest, rule) || PutOffAsTheHostWasBehind(h, x, host, guest, rule)).OrderBy(x => OffBy(h, x))
                        .Where(g => SameTurn(h, g, rule) && (Apart(h, g) <= rule.Distance || BegunInALongFrame(h, g, rule.Distance) || (offs ??= BodiesOffBy(h)).Exists(o => Apart(h, g, o.X, o.Y) <= rule.Distance)));
                });
                var left = host.Where(h => !matching.Place(h)).ToList();
                var others = guest.Where(g => !matching.Has(g)).ToList();

                // The guest's one that is meant may have been taken for the next of a quick series, that for the one after it, and so on:
                // what is left on the guest is then the last, too late to be compared with this one. If all the others fit
                // without the one that is meant, it is free, and no attack is missing.
                Rec? TakenFor(Rec h)
                {
                    foreach (var g in guest.Where(x => Near(x, h) && matching.Has(x)).OrderBy(x => Math.Abs(x.T - h.T)))
                    {
                        if (!matching.Place(matching.HostOf(g), g)) continue;
                        matching.Free(g);
                        others.RemoveAll(matching.Has);
                        return g;
                    }
                    return null;
                }
                foreach (var h in left.Where(Judged))
                {
                    var g = others.Where(x => Near(x, h) || PutOffBySlowMotion(h.T, x.T) || KickPutOffAsTheCopyWasBehind(h, x, host, guest, rule) || PutOffAsTheHostWasBehind(h, x, host, guest, rule)).OrderBy(x => Math.Abs(x.T - h.T)).FirstOrDefault() ?? TakenFor(h);
                    if (g == null) continue;
                    others.Remove(g);
                    NoteTurn(kind, h, g);
                    if (kind == "atk" && Apart(h, g) > rule.Distance && SameTurn(h, g, rule) && SameSize(h, g, rule) && By(h, FlewPastWhatHadJustBroken(h, g))) continue;
                    if (By(h, PutElsewhereByTheTest(h, g, rule)) || By(h, MadeWhileTheHostStoodStill(h, g))
                        || Turned(h, g) > rule.Degrees && (By(h, LookedAtInFullSwing(h, g, rule)) || kind == "atk" && By(h, SeenBeforeTheWordOfItsWay(h, g)) || By(h, AimsAtOneThatItStandsOn(h, g)) || By(h, StreamAtOneThatFliesOverIt(h, g)) || By(h, LineToItsOwnWizard(h, g)) || By(h, AimsAsATargetIsPutElsewhere(h, g, rule)) || By(h, KnightStruckAsItsTargetWasPutElsewhere(h, g)) || By(h, AimsLateAsTheNewsWasHeld(g, rule)) || By(h, AimsAtTheSameOneCloseBy(h, g, rule)))
                        || Apart(h, g) > rule.Distance && (By(h, StabbedLateAsItsPlaceWasHeld(h, g)) || By(h, OfTwoFiresThatMetLater(h, g, 2)) || By(h, LungedInALongFrame(h, g, rule.Distance)) || By(h, OwnShotMetTheSameOneEarlier(h, g)) || By(h, OwnBombMetTheSameOneEarlier(h, g, rule.Distance)) || By(h, BegunLateAsTheTestHeldIt(h, g)) || By(h, FlewOnInALongFrame(h, g)) || By(h, StrikesWhereTheOwnDashEnded(h, g)) || By(h, OwnBallLetGoBeforeTheWord(h, g)) || By(h, LetGoAsTheHostsWasTakenAlong(h, g)) || By(h, JumpsToTheSamePlace(h, g)))) continue;
                    if (Turned(h, g) > rule.Degrees)
                        Report(kind, h.T, string.Format(CultureInfo.InvariantCulture,
                            "{0}{4} {1} {5} {2:0} degrees another way on the guest than on the host (limit {3:0})",
                            who == "-" ? "" : Entity(who, h.T) + ": ", name, Turned(h, g), rule.Degrees, Noun(kind), TurnApart(h, g) == null ? "flew" : "was turned"));
                    else if (!SameSize(h, g, rule))
                        Report(kind, h.T, $"{(who == "-" ? "" : Entity(who, h.T) + ": ")}{Noun(kind)} {name} {OtherSize(h, g, rule)}");
                    else Report(kind, h.T, string.Format(CultureInfo.InvariantCulture,
                        "{0}{8} {1} at ({2}, {3}) on the host, at ({4}, {5}) on the guest, {6:0.0} units apart (limit {7:0.0#})",
                        who == "-" ? "" : Entity(who, h.T) + ": ", name, h.F[2], h.F[3], g.F[2], g.F[3], Apart(h, g), rule.Distance, Noun(kind)) + OfSeveralAtOnce(h, g, host, guest));
                }
                foreach (var (g, h) in matching.Pairs)
                {
                    NoteTurn(kind, h, g);
                    if (!Near(h, g)) By(h, true, PutOffBySlowMotion(h.T, g.T) ? "PutOffBySlowMotion" : SwordPutOffAsTheHostsStormWasBehind(h, g, rule) ? "SwordPutOffAsTheHostsStormWasBehind" : PutOffAsTheHostWasBehind(h, g, host, guest, rule) ? "PutOffAsTheHostWasBehind" : "PutOffAsTheCopyWasBehind");
                    if (Apart(h, g) > rule.Distance) By(h, true, BegunInALongFrame(h, g, rule.Distance) ? "BegunInALongFrame" : "BodiesOffBy");
                    if (Judged(h) && UnsaidHere(h, g)) Report(kind, h.T, $"{(who == "-" ? "" : Entity(who, h.T) + ": ")}{Noun(kind)} {name} {StillOnHostOnly(h)}");
                }
            }
        }

        // Attacks that only one screen has: the other one was not hurt by what it saw, or hurt by what it did not see. How late one may be
        // is prj's limit. Up to package ONLYONE nobody judged this: 327 of 17670 in the 80 newest pairs, from six faults and the
        // causes below. Each cause has its own proof in the recordings; what has none is a mismatch.
        private void AttacksMissing(string kind, Rule rule, int tol)
        {
            const int StormsMs = 5000; // as long as NewStorm looks back
            var stormsSaid = new HashSet<Rec>(); // casts that have forgotten their one sword
            var alone = new List<(Rec One, bool OnHost)>();
            foreach (var ((who, name), all, copies) in Groups(kind, r => (r.F[0], r.F[1])))
            {
                if (Array.IndexOf(rule.Ignore, name) >= 0) continue;
                var (host, guest) = NotWhileLied(who, all, copies, rule);
                long lag = who.StartsWith('w') ? 0 : _usualLag.Value;
                var pairs = Pairing.InOrder(host, guest, r => r.T, tol, lag);
                // Of a series with one too many it is the one with a cause that has no partner, not the one that is furthest from the other screen's.
                while (WithoutStopped(host, pairs.Select(p => p.Host), r => HasItsReason(r, true),
                                      others => Pairing.InOrder(others, guest, r => r.T, tol, lag)) is var (gone, rest, fit))
                {
                    (host, pairs) = (rest, fit);
                    _attacksOfOneScreen.Add((gone.T, true));
                }
                // A stream goes on for longer than a volley, and the one without a partner was its first, 1.2 s before the step that only one screen has.
                // So with a last beat in slow motion: its last strike was 1010 ms from the one without a partner (moments-random-versus 2026-12-30_18-10-31, 346.5 s).
                while (WithoutStopped(host, pairs.Select(p => p.Host), r => By(r, ShortLastStep(r, _host, _guest)) || By(r, LastBeatOnOneScreen(r)),
                                      others => Pairing.InOrder(others, guest, r => r.T, tol, lag), tol) is var (gone, rest, fit))
                {
                    (host, pairs) = (rest, fit);
                    _attacksOfOneScreen.Add((gone.T, true));
                }
                while (WithoutStopped(guest, pairs.Select(p => p.Guest), r => By(r, ShortLastStep(r, _guest, _host)) || By(r, LastBeatOnOneScreen(r)),
                                      others => Pairing.InOrder(host, others, r => r.T, tol, lag), tol) is var (gone, rest, fit))
                {
                    (guest, pairs) = (rest, fit);
                    _attacksOfOneScreen.Add((gone.T, false));
                }
                while (WithoutStopped(guest, pairs.Select(p => p.Guest), r => HasItsReason(r, false) || kind == "atk" && By(r, StruckOnceMoreBeforeTheNews(r)) || kind == "warn" && (By(r, OfAStrikeTakenBack(r.T, r.Num(2), r.Num(3), r)) || By(r, OfAThrowTakenBack(r))),
                                      others => Pairing.InOrder(host, others, r => r.T, tol, lag)) is var (gone, rest, fit))
                {
                    (guest, pairs) = (rest, fit);
                    _attacksOfOneScreen.Add((gone.T, false));
                }
                // The next storm forgets one sword of the one before, below. The swords come so close that the pairs move on by one each: the one left over was that of a storm
                // three seconds before, in the same rain (spells-versus-chaos-host 2026-12-28_21-59-52, 86.1 s in place of 89.1).
                // Time alone would let off any one that is missing before it: the pairs fit just as many. Without the forgotten one they must also lie where they should,
                // no worse than without any other sword of that rain.
                bool ForgottenHere(Rec r, bool onHost)
                {
                    if (NewStorm(r, onHost) is not { } cast || stormsSaid.Contains(cast) && !BetweenTheTwoCasts(r, onHost) && !DueInThePictureOfTheCast(r, onHost)) return false;
                    var shown = onHost ? host : guest;
                    int Elsewhere(Rec left)
                    {
                        var others = shown.Where(x => x != left).ToList();
                        return (onHost ? Pairing.InOrder(others, guest, x => x.T, tol, lag) : Pairing.InOrder(host, others, x => x.T, tol, lag)).Count(p => Apart(p.Host, p.Guest) > rule.Distance);
                    }
                    int without = Elsewhere(r);
                    return shown.Where(x => x != r && r.T - x.T is >= 0 and <= StormsMs).All(x => Elsewhere(x) >= without);
                }
                while (WithoutStopped(host, pairs.Select(p => p.Host), r => By(r, ForgottenHere(r, true), "ForgottenByTheNextStorm"),
                                      others => Pairing.InOrder(others, guest, r => r.T, tol, lag), StormsMs) is var (gone, rest, fit))
                {
                    (host, pairs) = (rest, fit);
                    stormsSaid.Add(NewStorm(gone, true)!);
                }
                while (WithoutStopped(guest, pairs.Select(p => p.Guest), r => By(r, ForgottenHere(r, false), "ForgottenByTheNextStorm"),
                                      others => Pairing.InOrder(host, others, r => r.T, tol, lag), StormsMs) is var (gone, rest, fit))
                {
                    (guest, pairs) = (rest, fit);
                    stormsSaid.Add(NewStorm(gone, false)!);
                }
                alone.AddRange(host.Except(pairs.Select(p => p.Host)).Select(r => (r, true)));
                alone.AddRange(guest.Except(pairs.Select(p => p.Guest)).Select(r => (r, false)));
            }

            // The game knows whose attack it is only while it is part of the body, so the same one can have an owner on one screen only.
            foreach (var (h, _) in alone.Where(a => a.OnHost).ToList())
            {
                var same = alone.Where(a => !a.OnHost && a.One.F[1] == h.F[1] && (a.One.F[0] == "-") != (h.F[0] == "-")
                    && Math.Abs(a.One.T - h.T) <= rule.WithinMs && Apart(h, a.One) <= rule.Distance).OrderBy(a => Math.Abs(a.One.T - h.T)).FirstOrDefault();
                if (same.One == null) continue;
                alone.Remove((h, true));
                alone.Remove(same);
            }
            // Only what is left now: let off sooner, the host's own would stand alone in its place (playthrough-loop 2026-12-30_14-56-02, 1034.1 s).
            alone.RemoveAll(a => !a.OnHost && By(a.One, KnownByItsNumberThere(a.One)));
            // One sword for each such cast: two that are missing stay a difference.
            var forgotten = alone.Select(a => (a.One, Cast: NewStorm(a.One, a.OnHost))).Where(a => a.Cast != null && !stormsSaid.Contains(a.Cast))
                .GroupBy(a => a.Cast).Where(g => g.Count() == 1).Select(g => g.Single().One).ToList();
            alone.RemoveAll(a => By(a.One, forgotten.Contains(a.One), "ForgottenByTheNextStorm"));

            foreach (var (one, onHost) in alone.Where(a => Time.Steady(a.One.T, tol) && !NearChange(a.One.T) && !(kind == "atk" && (By(a.One, DueInAStandstill(a.One)) || By(a.One, LeapThatWasOverAsItBegan(a.One, a.OnHost)) || a.OnHost && By(a.One, StrikeBehindAHeldState(a.One)))) && (a.OnHost ? !(kind == "atk" && TakenByTheTest(a.One, a.One.F[0])) : !By(a.One, ShotOfTheTest(a.One, a.One.F[0])))))
                Report(kind, one.T, $"{(one.F[0] == "-" ? "" : Entity(one.F[0], one.T) + ": ")}{Noun(kind)} {one.F[1]} at ({one.F[2]}, {one.F[3]}) on the "
                    + $"{(onHost ? "host, on the guest" : "guest, on the host")} not within {Words.Sec(tol)}");
        }

        // A held button casts again and again. Where its release comes a moment too late, the wizard has begun one cast more than on its player's
        // screen, and the mod ends that one and says so (kind "xtra"). A Circle Strike is out as it begins, so it has struck by then (late-release-arcana
        // 2026-12-28_10-45-59, 31.8 s: 68 ms, of either wizard on the other's screen). Left out is that one cast with its attack: on a screen that is not its
        // player's, right after another of the same arcana, and over as soon as a release can be late. If its player did cast it, theirs is now
        // the one without a partner, and is told.
        // late-release-stall lets the player's game stand still as he lets go, and says so there for how long (kind "apart", "nap"): the release is late by that much. The swing that the copy begins
        // meanwhile waits and must not strike (2026-12-29_23-19-21, 10.7 s: begun 103 ms into 400, ended 17 ms after them). With a strike it is told.
        private bool OneTooManyThatEnded(Rec what, Recording shown)
        {
            const int LateMs = 150;
            string wizard = what.Kind == "wst" ? "w" + what.Key : what.F[0], skill = what.F[1];
            if (!wizard.StartsWith('w') || wizard == "w" + (shown == _host ? _host.Slot : _guest.Slot)) return false;
            var end = shown.InOrder("xtra", wizard).Find(r => shown.NotBefore(r.T, what.T));
            if (end == null || end.F[0] != skill) return false;
            double late = RoundTrip(end.T) + LateMs;
            if (end.T - what.T > late && !(what.Kind == "wst" && WhileTheTestHeldItsPlayer(what, end, late, shown))) return false;
            var steps = shown.InOrder("wst", wizard[1..]);
            int last = steps.FindLastIndex(s => s.T <= end.T && s.F[1] == skill);
            return last > 0 && steps[last - 1].F[1] == skill && shown.NotBefore(what.T, steps[last].T);
        }

        // Begun while its player's own game stood still, over as soon as the news after that can be here, and it struck nobody and nothing.
        private bool WhileTheTestHeldItsPlayer(Rec cast, Rec end, double lateMs, Recording shown)
        {
            var player = shown == _host ? _guest : _host;
            string slot = player == _host ? "0" : player.Slot;
            return cast.Key == slot && player.InOrder("apart", "nap").Any(nap => nap.F[0] == slot && nap.T <= cast.T && cast.T < nap.T + nap.Num(1) && end.T <= nap.T + nap.Num(1) + lateMs)
                && !shown.InOrder("atk").Exists(a => a.F[0] == "w" + slot && a.F[1] == cast.F[1] && shown.NotBefore(a.T, cast.T) && a.T <= end.T);
        }

        private bool HasItsReason(Rec attack, bool onHost)
        {
            var (shown, other) = onHost ? (_host, _guest) : (_guest, _host);
            if (!onHost && (By(attack, EndedByTheLateWord(attack)) || By(attack, OfARogueThatMetHereOnly(attack)))) return true;
            if (By(attack, ShownToTheBuyer(attack, shown)) || By(attack, OneTooManyThatEnded(attack, shown)) || By(attack, OfAFlameThatTouchedAsItTurned(attack, shown, other)) || By(attack, AtTheFarEndOfAFlamesWay(attack, shown, other)) || By(attack, LastBeatOnOneScreen(attack)) || By(attack, LastBeatOfAWaterBall(attack, onHost))
                || By(attack, LastTurnAtTheWall(attack, shown, other))) return true;
            if (!onHost && By(attack, OfADrillMadeOnceMore("atk", attack))) return true;
            if (!onHost && By(attack, OwnOrbAtOneThatWasGone(attack))) return true;
            if (!onHost && By(attack, LastBlowBeforeTheDeath(attack))) return true;
            if (!onHost && By(attack, OwnLeapIntoAStun(attack))) return true;
            if (attack.F[0].StartsWith('w') && (By(attack, Interrupted(attack, shown, other))
                || !onHost && (By(attack, LastOfASeriesThatTheBlowMet(attack)) || By(attack, LandedBeforeTheWordOfItsFall(attack)) || attack.F[0] == "w" + _guest.Slot && By(attack, CastIntoAStun(attack.T))))) return true;
            if (onHost && attack.Kind == "atk" && By(attack, OfASwingAsItsPlayersGameStood(attack))) return true;
            return onHost
                ? By(attack, OfInterrupted(attack)) || By(attack, FallOfALeapThatTheBlowMetRising(attack)) || By(attack, AtTheEndOfAnAttackThatWoundUpLonger(attack, 2)) || By(attack, BegunAndStopped(attack)) || By(attack, StoppedSoonerThere(attack)) || By(attack, TornadoAtOnce(attack)) || By(attack, LastTurnOfAnArrowThatEndedThere(attack)) || By(attack, OfAnAttackOfAFrame(attack))
                    || By(attack, DrawnInAGlimpse(attack)) || By(attack, LineOfABeamStoppedBeforeIt(attack)) || By(attack, LineOfOneThatWasStruckAtOnce(attack)) || By(attack, LineOverInALongFrame(attack)) || By(attack, StruckNobodyInAGlimpse(attack)) || By(attack, StruckAsItsCopyWasDying(attack)) || By(attack, attack.F[0].StartsWith('e') && HitBeforeTheCopyWokeUp(attack.F[0][1..], attack.T), "HitBeforeTheCopyWokeUp") || By(attack, OlderThanTheCopysAttackEverWas(attack)) || By(attack, LinesOfAnOrbThatFellAtOnce(attack)) || By(attack, OfAHelperThatFellAtOnce(attack)) || By(attack, OfAFamiliarMadeTwice(attack)) || By(attack, OfOneThatWasHitAsItWoke(attack)) || By(attack, DueAsTheBlowCame(attack)) || By(attack, AtItsWorkAsTheBlowCame(attack, true))
                : By(attack, WithAShotTakenBack(attack)) || By(attack, OfAThingTakenBack(attack)) || By(attack, AfterItsEnd(attack)) || By(attack, SecondOfABlowOfTheGuestsOnly(attack)) || By(attack, ShotAsItsMakerWasStruck(attack)) || By(attack, ShotBeforeTheBlow(attack)) || By(attack, MadeAsTheNewsOfItsEndCame(attack))
                    || By(attack, AimOfAHelperThatWasGoneAtOnce(attack)) || By(attack, StruckOnceMoreAsItBurst(attack)) || By(attack, OvertakenByTheBlow(attack)) || By(attack, AtItsWorkAsTheBlowCame(attack, false)) || By(attack, ThrownAsTheHostsWasOver(attack)) || By(attack, PhantomStruckOneThatHadDied(attack)) || By(attack, WhippedOneMoreBeforeTheWord(attack)) || By(attack, ChargedAtOneThatHadJustDied(attack))
                    || By(attack, MetOneThatHadDiedThere(attack)) || By(attack, MetOneThatTheHostsFlewPast(attack));
        }

        // A relic that is a group gives its familiars, and the host's game makes one of them twice in that frame and takes the first away again before anybody sees it
        // (moments-random 2026-12-28_23-41-47, 138.1 s). A guest makes them by the list of relics, once each.
        private bool OfAFamiliarMadeTwice(Rec attack)
        {
            return attack.F[1].EndsWith("ChargeFamiliar", StringComparison.Ordinal) && EndOf(_host, attack) is Rec end && _host.AtMostAFrame(attack.T, end.T)
                && _host.OfItsFrame(_host.InOrder("atk"), attack.T).Any(o => o != attack && o.F[0] == attack.F[0] && o.F[1] == attack.F[1]);
        }

        // A charged arrow that has touched a wizard flies on slowly and turns there four times more, the last time with other damage, which writes its attack down
        // anew. On one guest it touched them a step of the physics further on, so it was at its end just before that turn (playthrough-air
        // 2026-12-28_11-33-23, 225.4 s: 358.86 instead of 358.68). Only beside the host's turn and its end, and if the guest's arrow turned
        // there before, went at least as far, met no other shot (which can be heard) and ended no more than a turn sooner. Damage is the host's alone.
        private bool LastTurnOfAnArrowThatEndedThere(Rec attack)
        {
            const string Arrow = "WindArcherChargedArrow", Turn = "SpinningAirBurst", End = "WindWallHitEffect";
            const int TurnMs = 150;
            const double Step = 0.5, SamePlace = 0.1;
            if (attack.F[0] != "-" || attack.F[1] != Arrow) return false;
            double Off(Rec r) => Math.Sqrt(Math.Pow(r.Num(1) - attack.Num(2), 2) + Math.Pow(r.Num(2) - attack.Num(3), 2));
            Rec? Seen(Recording game, string name, long from, long to, double within) => Between(game.InOrder("cos"), from, to).LastOrDefault(c => c.F[0] == name && Off(c) <= within);
            var its = Seen(_host, End, attack.T, attack.T + TurnMs, Step);
            if (its == null || !_host.OfItsFrame(_host.InOrder("cos"), attack.T).Any(c => c.F[0] == Turn && Off(c) <= SamePlace)) return false;
            var end = Seen(_guest, End, attack.T - TurnMs, attack.T + TurnMs, Step);
            if (end == null || _guest.OfItsFrame(_guest.InOrder("snd"), end.T).Any(s => s.F[0] == "ImpactNegate" && Off(s) <= Step)) return false;
            var before = Seen(_guest, Turn, end.T - TurnMs, end.T - 1, 2 * Step);
            if (before == null) return false;
            double Along(Rec r) => (r.Num(1) - before.Num(1)) * (end.Num(1) - before.Num(1)) + (r.Num(2) - before.Num(2)) * (end.Num(2) - before.Num(2));
            return Along(end) >= Along(its);
        }

        // The arrows of a wizard's Air Channel do the same, on either screen: the last turn, which strikes harder, or the wall first. On the host the third arrow touched the enemy
        // 0.19 units further along and met the wall 23 ms before that turn was due, on both guests it turned in the very frame of the wall (moments-random-fight
        // 2026-12-30_09-21-49, 108.2 s). Players see a spark and hear a touch more, damage is the host's alone. Only at most a frame before the arrow's end, right at it, if
        // the other screen's arrow ended there too and that screen has fewer strikes of the dash.
        private bool LastTurnAtTheWall(Rec attack, Recording shown, Recording other)
        {
            const string Dash = "AirChannelDash", End = "WindWallHitEffect";
            const int ApartMs = 300, CastMs = 600;
            const double AtIt = 0.1, Step = 0.5;
            if (!attack.F[0].StartsWith('w') || attack.F[1] != Dash) return false;
            double Off(Rec r) => Math.Sqrt(Math.Pow(r.Num(1) - attack.Num(2), 2) + Math.Pow(r.Num(2) - attack.Num(3), 2));
            bool Ends(Recording game, long from, long to, double within, bool atOnce) =>
                Between(game.InOrder("cos"), from, to).Any(c => c.F[0] == End && Off(c) <= within && (!atOnce || game.AtMostAFrame(attack.T, c.T)));
            int Strikes(Recording game) => Between(game.InOrder("atk"), attack.T - CastMs, attack.T + CastMs).Count(r => r.F[0] == attack.F[0] && r.F[1] == Dash);
            return Ends(shown, attack.T, attack.T + ApartMs, AtIt, true) && Ends(other, attack.T - ApartMs, attack.T + ApartMs, Step, false) && Strikes(other) < Strikes(shown);
        }

        // A flame of Flame Returner gets another level of damage at the far end of its way, and with it its data anew; that is all this strike is, nothing is
        // seen of it, and damage is the host's alone. One that touches the wall just there turns by the touch. The game marks it as turned with the next
        // picture, so whether it still gets there first goes by how many steps of the physics lie before that picture (refused-sweep-fire 2026-12-28_11-27-35,
        // 215.6 s). So: exactly at the spark of its touch, right after it, and the other screen's touched the wall at the same place without that.
        private bool OfAFlameThatTouchedAsItTurned(Rec attack, Recording shown, Recording other)
        {
            const string Flame = "UseFlameReturner";
            const int ApartMs = 300;
            const double OnIt = 0.5, SamePlace = 0.1; // a step of the physics
            if (!attack.F[0].StartsWith('w') || attack.F[1] != Flame) return false;
            double Off(Rec spark) => Math.Sqrt(Math.Pow(spark.Num(1) - attack.Num(2), 2) + Math.Pow(spark.Num(2) - attack.Num(3), 2));
            bool Spark(Recording game, long from, long to, double within) => Between(game.InOrder("cos"), from, to).Any(c => c.F[0] == "HitSparkEmitter" && Off(c) <= within);
            return shown.WithinAFrameOf(shown.InOrder("cos"), attack.T).Any(c => c.T <= attack.T && c.F[0] == "HitSparkEmitter" && Off(c) <= OnIt) && Spark(other, attack.T - ApartMs, attack.T + ApartMs, OnIt)
                && !Between(other.InOrder("atk"), attack.T - ApartMs, attack.T + ApartMs).Any(a => a.F[0] == attack.F[0] && a.F[1] == Flame && Apart(a, attack) <= SamePlace);
        }

        // The same flames thrown by Fire Orb: at the far end the game gives them the next level of damage, draws nothing, and leaves it out if the flame has touched somebody before
        // (FlameReturner.FixedUpdate; playthrough-earth 2026-12-29_20-50-34, 105.7, 152.1 and 184.6 s). Only if the flame itself was thrown on both screens from one place: one
        // that is missing is still told, and so is the strike with which it is thrown.
        private bool AtTheFarEndOfAFlamesWay(Rec attack, Recording shown, Recording other)
        {
            const string Orb = "UseFireOrbBasic", Flame = "FlameReturner";
            const int FliesMs = 300, StalledMs = 2000; // 0.25 s, as the arcana sets it, and as long as the longest picture meanwhile: at 249.2 s that was 0.71 s
            const double AtTheHand = 0.1;
            if (!attack.F[0].StartsWith('w') || attack.F[1] != Orb) return false;
            var limit = _rules["prj"];
            bool Is(Rec p) => p.F[0] == attack.F[0] && p.F[1] == Flame;
            if (shown.OfItsFrame(shown.InOrder("prj"), attack.T).Any(p => Is(p) && Apart(p, attack) <= AtTheHand)) return false;
            return Between(shown.InOrder("prj"), attack.T - FliesMs - StalledMs, attack.T).Any(p => Is(p) && attack.T - p.T <= FliesMs + shown.LongestFrame(p.T, attack.T)
                && Between(other.InOrder("prj"), p.T - limit.WithinMs, p.T + limit.WithinMs).Any(o => Is(o) && Apart(o, p) <= limit.Distance));
        }

        // A Chaos Pillar strikes on for as long as it has met somebody, and is written down again for its last, strong blow. At the edge of its reach a guest's met a
        // knight that the host's just missed, and 16 ms later came that blow; the host's word is there only after it (spells-chaos 2026-12-28_09-06-21, 187.1 s,
        // Phantom Lancers). The host's has to stand there too and to have met nobody in that time. Damage is the host's alone.
        // The last pillar of the guest's own Chaos Ward met a knight that a blow had thrown out of the host's one 30 ms before; its last blow came a quarter of a second
        // later (spells-chaos 2026-12-29_01-00-40, 43.1 s). There the host's must stand on past that blow as well.
        // On a friend's screen nothing is written down of whom a pillar met. There the host's pillar has to have struck at that very moment too, which can be heard: then it is the same blow,
        // the strong one on this screen alone. The host's word that nobody was met comes later than the third and last blow of a ward's pillar (soak-versus-4p 2026-12-30_15-26-47, 768.5 s:
        // blows at .353, .469 and .585 there, .347, .480 and .596 here).
        private bool SecondOfABlowOfTheGuestsOnly(Rec attack)
        {
            const string Lancers = "UsePhantomLancers"; // the only pillar of which that was seen
            const int StrikesMs = 200, FrameMs = 20, TwoFramesMs = 35, WardMs = 400;
            const double Still = 0.02;
            bool ward = attack.F[1] == "UseChaosWard", ownWard = ward && _guest.Slot != "0" && attack.F[0] == "w" + _guest.Slot;
            if (!attack.F[0].StartsWith('w') || attack.F[1] != Lancers && !ward) return false;
            bool Same(Rec a) => a.F[0] == attack.F[0] && a.F[1] == attack.F[1];
            var first = Between(_guest.InOrder("atk"), attack.T - (ward ? WardMs : StrikesMs), attack.T - 1).LastOrDefault(a => Same(a) && Apart(a, attack) <= Still);
            if (first == null) return false;
            var twin = Between(_host.InOrder("atk"), first.T - _rules["est"].GlimpseMs, first.T + _rules["est"].GlimpseMs)
                .Where(a => Same(a) && Apart(a, attack) <= _rules["atk"].Distance).OrderBy(a => Math.Abs(a.T - first.T)).FirstOrDefault();
            if (twin == null || ownWard && !(EndOf(_host, twin) is Rec end && end.T - twin.T > attack.T - first.T)) return false;
            if (ward && !ownWard)
                return Between(_host.InOrder("snd"), attack.T - TwoFramesMs, attack.T + TwoFramesMs).Any(b => b.F[0] == "ChaosStormEnd"
                    && Math.Abs(b.Num(1) - twin.Num(2)) <= Still && Math.Abs(b.Num(2) - twin.Num(3)) <= Still);
            // The game notes only that it has met somebody (ChaosPillar.targetHit), whenever that was, and looks at its last interval. One that stood on its victim met it in the picture it came up in,
            // 124 ms before (at-rest-5-versus at 120 pictures a second, 2027-01-01_09-33-09, 106.3 s). In between, the blow can be another pillar's: that says nothing.
            var met = Between(_guest.InOrder("hit"), first.T, attack.T).Where(h => h.F[2] == attack.F[0] && (ownWard || h.T >= attack.T - TwoFramesMs || _guest.SameFrame(first.T, h.T)));
            if (met.Any(g => !Between(_host.InOrder("hit"), twin.T, twin.T + attack.T - first.T + FrameMs).Any(h => h.Key == g.Key && h.F[0] == g.F[0] && h.F[2] == g.F[2]))) return true;
            return !ward && TheHostsPillarStruckOn(first, attack);
        }

        private static bool IsBlow(Rec state) => state.F[0] is "Hurt" or "Frozen" or "Dead";

        // Some enemies' attacks are written down as they begin, before anything strikes. When one ends before the next message, the guest is
        // told only of what came after: a knight that a fire minion shot at again and again (helpers 2026-12-27_18-56-20), a rogue that
        // dashed 3 ms later (enemies-earth 2026-12-27_18-16-16). est leaves such a state out by the same limit.
        // Only the one of that very beginning: what comes later in the attack has struck.
        private bool BegunAndStopped(Rec attack)
        {
            const int WithItMs = 2;
            if (!attack.F[0].StartsWith('e')) return false;
            var states = _host.InOrder("est", attack.F[0].Substring(1));
            // The next state can be as near.
            int i = states.FindIndex(r => Math.Abs(attack.T - r.T) <= WithItMs && !IsBlow(r));
            return i >= 0 && i + 1 < states.Count && states[i + 1].F[0] != states[i].F[0]
                && states[i + 1].T - states[i].T <= _rules["est"].GlimpseMs + LongestHostFrame(states[i].T, states[i + 1].T);
        }

        // A blow that stops a cast: the host's wizard struck and was hit soon after. The guest shows its casts later than the
        // blows, so there the same blow stopped the same cast before it came to its strike (fault-jitter-50-versus 2026-12-27_10-47-26).
        private bool StoppedSoonerThere(Rec attack)
        {
            if (!attack.F[0].StartsWith('w') || attack.F[0] == "w") return false;
            string slot = attack.F[0].Substring(1);
            List<Rec> here = _host.InOrder("wst", slot), there = _guest.InOrder("wst", slot);
            int h = here.FindLastIndex(r => r.T <= attack.T);
            if (h < 0 || h + 1 >= here.Count || !IsBlow(here[h + 1])) return false;
            int g = there.FindIndex(r => r.F[0] == here[h + 1].F[0] && Math.Abs(r.T - here[h + 1].T) <= LongestTripMs);
            return g > 0 && there[g - 1].F[0] == here[h].F[0] && there[g].T - there[g - 1].T < attack.T - here[h].T;
        }

        // Spells are bought for platinum by each player alone, and the merchant shows the spell to the buyer only (plat-store). Nobody's slot
        // stands with that shot, and the platinum falls in that moment.
        private static bool ShownToTheBuyer(Rec attack, Recording shown)
        {
            const int SameMomentMs = 200;
            if (attack.F[0] != "w") return false;
            var purse = shown.InOrder("gold");
            int i = purse.FindIndex(r => Math.Abs(r.T - attack.T) <= SameMomentMs);
            return i > 0 && purse[i].Key == purse[i - 1].Key && purse[i].Num(1) < purse[i - 1].Num(1);
        }

        // The air boss's vortex that touches somebody as it begins turns into the tornado at once. The guest can know of the touch before its own
        // boss is that far, and then shows only the tornado (VortexSync).
        private bool TornadoAtOnce(Rec attack) => attack.F[1] == "AirBossVortex"
            && Between(_host.InOrder("atk"), attack.T, attack.T + _rules["est"].GlimpseMs).Any(r => r != attack && r.F[1] == attack.F[1] && r.F[0] == attack.F[0]);

        // The same for a thrown axe, a wave and the like (gone): what it did from its first moment until it was taken back. It strikes
        // under its own name and under that of its arcana. Only a short sight is excused, as for shots. What an enemy threw takes one record of
        // each name with it, the one from the moment in which it was made: others of its kind can throw at the same time.
        private bool OfAThingTakenBack(Rec attack)
        {
            const int SameFrameMs = 50, LateMs = 500, MadeWithinMs = 10; // the seconds are written with two digits
            const double BesideStrike = 0.75; // the attack is half a unit above the wave, the next wave 1.4 away
            return _guest.Of("gone").Any(gone =>
            {
                double shownMs = gone.Num(2) * 1000;
                if (gone.F.Length > 3 && gone.F[3] == "0") return false; // it had ended by itself: it ran its whole life here
                if (gone.Key != attack.F[0] || gone.F[0] != attack.F[1] && gone.F[1] != attack.F[1]) return false;
                if (!gone.Key.StartsWith('w'))
                {
                    double made = MadeAt(gone, shownMs);
                    // A zone enemy's waves: each names its place, and strikes twice there.
                    if (gone.F.Length > 5)
                        // How long it was shown goes by the times of the frames, and a frame can be drawn late (attack-meets 2026-12-28_05-09-56, 346.8 s: 18 ms).
                        // And one made at the end of a long frame goes out in the next one, "after 0.00 s": 17 ms on the clock on the wall (attack-meets-3 2026-12-30_11-35-54, 203.5 s).
                        return shownMs <= EnemyShownMs && (attack.T >= made - MadeWithinMs || _guest.AtMostAFrame(attack.T, gone.T)) && attack.T <= gone.T + MadeWithinMs
                            && Math.Sqrt(Math.Pow(gone.Num(4) - attack.Num(2), 2) + Math.Pow(gone.Num(5) - attack.Num(3), 2)) <= BesideStrike;
                    return shownMs <= EnemyShownMs && OffItsMaking(gone, shownMs, attack.T) <= MadeWithinMs && attack == _guest.Of("atk")
                        .Where(r => r.F[0] == attack.F[0] && r.F[1] == attack.F[1]).OrderBy(r => OffItsMaking(gone, shownMs, r.T)).First();
                }
                return shownMs <= RoundTrip(gone.T) + LateMs
                    && attack.T >= MadeAt(gone, shownMs) - SameFrameMs && attack.T <= gone.T + SameFrameMs;
            });
        }

        // The circle on the floor where a thrown ball will land. The guest takes it away with the ball, and the word for that names no place, as the ball is still at the enemy: so by the
        // ball's own record. The host's flame spirits were killed in the frame before they threw, and the guest's had thrown in the frame in which the news came
        // (rooms-fire-1 2026-12-29_14-31-05, 111.2 s; rooms-fire-2 14-35-42, 183.8 s): ball and circle went in that same frame, so nobody saw either.
        // A wizard's too, with the storm that stands over it: SummonBlizzard went after two frames, and the circle with it (soak-versus-4p 2026-12-30_08-25-10, 939.6 s).
        // And with the strike under a leap of the guest's own wizard, if that had been struck or had fallen on the host just before: the strike goes by CastIntoAStun, and its circle has no owner
        // (Earth Jump, moments-random-fight 2026-12-30_17-05-15, 255.9 s: down on its player's screen 31 ms before the host's fell as it came down).
        private bool OfAThrowTakenBack(Rec circle)
        {
            if (circle.F[0] == "-" && circle.F[1] == "CastingCircle" && _guest.OfItsFrame(_guest.InOrder("atk"), circle.T).Any(a =>
                a.F[2] == circle.F[2] && a.F[3] == circle.F[3] && (a.F[0] == "w" + _guest.Slot && CastIntoAStun(a.T) || LandedBeforeTheWordOfItsFall(a)))) return true;
            if (circle.F[1] == "CastingCircle" && EndOf(_guest, circle) is { } end && _guest.OfItsFrame(_guest.InOrder("atk"), circle.T).Any(a => a.F[0].StartsWith('w')
                && a.F[2] == circle.F[2] && a.F[3] == circle.F[3] && OfAThingTakenBack(a)
                && _guest.InOrder("gone", a.F[0]).Exists(g => g.F[1] == a.F[1] && _guest.AtMostAFrame(Math.Min(g.T, end.T), Math.Max(g.T, end.T))))) return true;
            return circle.F[1] == "CastingCircle" && _guest.OfItsFrame(_guest.InOrder("atk"), circle.T).Any(a =>
                    a.F[0] == "-" && a.F[2] == circle.F[2] && a.F[3] == circle.F[3] && OfAThingTakenBack(a))
                && EndOf(_guest, circle) is { } went && _guest.AtMostAFrame(circle.T, went.T);
        }

        // The guest took its shot back, and prj has judged for how long it was to be seen. It is written down with the shot, at the same place.
        private bool WithAShotTakenBack(Rec attack)
        {
            // A wind knight's slash hurts at its front edge, 0.87 units ahead of the shot, and bears its name (playthrough-loop 2026-12-28_10-42-21, 1426.1 s).
            const double Beside = 0.5, BesideOwn = 1;
            return TakenBack().Any(shot => _guest.SameFrame(shot.T, attack.T)
                && Apart(shot, attack) <= (attack.F[1].EndsWith(shot.F[1], StringComparison.Ordinal) ? BesideOwn : Beside));
        }

        // The host's enemy was hit or killed in the middle of an attack. The copy goes on with it until the news is there.
        // What an enemy does is sent 20 times a second and shown a tenth of a second late, whatever the round trip: 123 ms behind in enemies-thunder
        // 2026-12-27_18-41-22, 142.6 s. An attack without an owner bears the name of the enemy's state.
        private bool AfterItsEnd(Rec attack)
        {
            return attack.F[0] == "-" ? _hostSpawns.Any(e => EndedBefore(e.Key, attack.F[1]) && StoodBeside(e.Key)) : attack.F[0].StartsWith('e') && EndedBefore(attack.F[0].Substring(1), null);

            // With several of a kind in a fight, a blow on one is no reason for what another did.
            bool StoodBeside(string id)
            {
                var way = _guest.InOrder("ene", id);
                int next = FirstAtOrAfter(way, attack.T);
                double limit = _rules["atk"].Distance;
                return new[] { next - 1, next }.Any(i => i >= 0 && i < way.Count
                    && Math.Sqrt(Math.Pow(way[i].Num(0) - attack.Num(2), 2) + Math.Pow(way[i].Num(1) - attack.Num(3), 2)) <= limit);
            }

            bool EndedBefore(string id, string? state)
            {
                List<Rec> here = _guest.InOrder("est", id), there = _host.InOrder("est", id);
                int g = here.FindIndex(r => r.T >= attack.T && IsBlow(r));
                if (g < 1 || here[g - 1].T > attack.T || (state != null && here[g - 1].F[0] != state)) return false;
                int h = there.FindLastIndex(r => r.T <= attack.T);
                // Two wizards struck a wind rogue 28 ms apart on the host, and the guest's went on for 52 ms after the first blow: it is the first of the row that ended the attack.
                int first = h;
                while (first >= 1 && IsBlow(there[first]) && IsBlow(there[first - 1])) first--;
                return first >= 1 && there.GetRange(first, h - first + 1).Exists(r => r.F[0] == here[g].F[0]) && there[first - 1].F[0] == here[g - 1].F[0]
                    && here[g].T - there[first].T <= LongestTripMs;
            }
        }

        private static double Between(double x, double y, double otherX, double otherY) =>
            Math.Abs(Math.Atan2(x * otherY - y * otherX, x * otherX + y * otherY)) * 180 / Math.PI;

        // The host takes no sample of an enemy once it is dead, only the place where its body comes to rest. A blow takes the body along: one that had fallen into a pit lay 10 units
        // on, and the guest's was drawn in between, 4.8 from the last sample (playthrough-earth 2026-12-29_20-50-34, 420.4 s). Only a dead one, dead on the host too, and
        // only on the straight way from that last sample to where the host's came to rest, before it did.
        private bool OnTheWayOfTheHostsBody(List<Rec> hs, Rec g, double limit)
        {
            if (g.F.Length < 4 || g.F[3] != "Dead" || hs.LastOrDefault(r => r.T <= g.T) is not { } last || hs.Exists(r => r.T > last.T && r.T <= g.T + RestsWithinMs)) return false;
            if (!_host.InOrder("edie", g.Key).Any(d => d.T >= last.T && d.T <= g.T + BodyFrameMs)) return false;
            if (_host.InOrder("rest", g.Key).Find(r => r.T >= last.T && r.T <= last.T + RestsWithinMs) is not { } rest || g.T > rest.T + BodyFrameMs) return false;
            double x = rest.Num(0) - last.Num(0), y = rest.Num(1) - last.Num(1), length = x * x + y * y;
            double part = length == 0 ? 0 : Math.Clamp(((g.Num(0) - last.Num(0)) * x + (g.Num(1) - last.Num(1)) * y) / length, 0, 1);
            return Math.Sqrt(Math.Pow(last.Num(0) + part * x - g.Num(0), 2) + Math.Pow(last.Num(1) + part * y - g.Num(1), 2)) <= limit;
        }

        // A boss dashes at 46 units a second and slides back at the end, and its place is written every 116 ms: the end of the host's dash lay between two samples, and the straight line
        // between them passed it by 1.6 units. The guest's sample was that end (boss-sync-last3 2026-12-30_06-42-33, 18.6 s). The host's went on from its first sample as it had come
        // from where the dash began, for as long as its picture of the dash was drawn. Only a guest's that dashes too, and only on that line.
        private bool OnTheHostsDashBetweenTwoSamples(List<Rec> hs, Rec g, int withinMs)
        {
            const string Dash = "Dash";
            const double Beside = 0.5;
            if (g.F.Length < 4 || g.F[3] != Dash) return false;
            if (_host.InOrder("est", g.Key).LastOrDefault(e => e.T <= g.T) is not { } begun) return false;
            if (begun.F[0] != Dash) begun = _host.InOrder("est", g.Key).LastOrDefault(e => e.T < begun.T && e.T >= g.T - withinMs - LongestSampleGapMs)!;
            if (begun == null || begun.F[0] != Dash) return false;
            int from = hs.FindLastIndex(r => r.T <= begun.T);
            if (from < 0 || begun.T - hs[from].T > BodyFrameMs || from + 2 >= hs.Count) return false;
            Rec start = hs[from], one = hs[from + 1], next = hs[from + 2];
            if (one.F.Length < 4 || one.F[3] != Dash || one.T <= start.T || next.T - one.T > LongestSampleGapMs || g.T < one.T - withinMs || g.T > next.T + withinMs) return false;
            if (_host.InOrder("pic", "e" + g.Key).Find(p => p.T > one.T && p.T <= next.T && p.F[0].StartsWith(Dash, StringComparison.Ordinal)) is not { } drawn) return false;
            double part = (drawn.T - one.T) / (double)(one.T - start.T), x = part * (one.Num(0) - start.Num(0)), y = part * (one.Num(1) - start.Num(1)), length = x * x + y * y;
            double at = length == 0 ? 0 : Math.Clamp(((g.Num(0) - one.Num(0)) * x + (g.Num(1) - one.Num(1)) * y) / length, 0, 1);
            return Math.Sqrt(Math.Pow(one.Num(0) + at * x - g.Num(0), 2) + Math.Pow(one.Num(1) + at * y - g.Num(1), 2)) <= Beside;
        }

        private const int BodyFrameMs = 17, RestsWithinMs = 1000; // it comes to rest 0.6 s after the death

        // A dove killed in flight is thrown aside as it dies, at 30 to 65 units a second and on every screen by itself, and is gone 26 to 93 ms later: it never lies anywhere (rooms-lightning-2
        // 2027-01-01_05-21-08, 147.1 s: both died on one point, and the host's went 2.0 units in 41 ms). Only if both flew, died no further apart than bodies may lie, and were gone at once.
        private bool GoneBeforeItLay(Rec body, Rec copy, double limit)
        {
            const int GoneMs = 150, SampleMs = 250;
            return DiedInFlight(_host, body) is { } here && DiedInFlight(_guest, copy) is { } there
                && Math.Sqrt(Math.Pow(here.Num(0) - there.Num(0), 2) + Math.Pow(here.Num(1) - there.Num(1), 2)) <= limit;

            // Where it was last seen in flight, just before or as it died.
            Rec? DiedInFlight(Recording game, Rec rest)
            {
                if (game.InOrder("edie", rest.Key).LastOrDefault(d => d.T <= rest.T) is not { } died || rest.T - died.T > GoneMs) return null;
                var states = game.InOrder("est", rest.Key).FindAll(s => s.T <= rest.T);
                if (states.Count < 2 || states[^1].F[0] != "Dead" || states[^2].F[0] != "Fly") return null;
                return game.InOrder("ene", rest.Key).LastOrDefault(r => r.T <= died.T + BodyFrameMs && r.F.Length > 3 && r.F[3] == "Fly") is { } last && died.T - last.T <= SampleMs ? last : null;
            }
        }

        // An archer's line tells a player where not to stand. On each screen by itself: the arrow flies where that screen's line pointed.
        // Recordings from before 2026-12-28 do not have the line's direction.
        // Knights and others of a wizard go on for an enemy that has died, so its body belongs to the same place. No body in 60 whole runs of 2026-12-31 lay further off than this.
        private void Bodies()
        {
            const double Limit = 1.5;
            foreach (var body in _host.Of("rest"))
            {
                if (body.T > Time.End) continue; // where it comes to lie is the host's word, and a guest whose line was cut has none
                if (_guest.InOrder("rest", body.Key).OrderBy(r => Math.Abs(r.T - body.T)).FirstOrDefault() is not { } copy || Math.Abs(copy.T - body.T) > 2000) continue;
                double apart = Math.Sqrt(Math.Pow(copy.Num(0) - body.Num(0), 2) + Math.Pow(copy.Num(1) - body.Num(1), 2));
                if (apart > Limit && !By(body, SetApartBefore(body.T, body.T), "BodiesAfterAStepApart") && !By(body, GoneBeforeItLay(body, copy, Limit))) Report("rest", body.T, string.Format(CultureInfo.InvariantCulture, "the body of enemy {0} came to lie {1:0.0} units from the host's (limit {2:0.0})", body.Key, apart, Limit));
            }
        }

        private void ArrowsOffTheirLine(Rule rule)
        {
            const int WithLine = 8;
            foreach (var game in new[] { _host, _guest })
                foreach (var shot in game.InOrder("atk").Where(r => r.F.Length >= WithLine))
                {
                    double off = Between(shot.Num(4), shot.Num(5), shot.Num(6), shot.Num(7));
                    if (off > rule.Degrees)
                        Report("atk", shot.T, string.Format(CultureInfo.InvariantCulture,
                            "{0}attack {1} flew {2:0} degrees off the line that the {3} was shown (limit {4:0})",
                            shot.F[0] == "-" ? "" : Entity(shot.F[0], shot.T) + ": ", shot.F[1], off, game.Role, rule.Degrees));
                }
        }

        private static double Apart(Rec h, Rec g, double byX = 0, double byY = 0) =>
            Math.Sqrt(Math.Pow(g.Num(2) - h.Num(2) - byX, 2) + Math.Pow(g.Num(3) - h.Num(3) - byY, 2));

        // An attack starts at the body of its owner or its target, and under latency that is not at the same
        // place on both screens. By how much the guest's copy of a body beside this attack was off in the second
        // before it. More than a wizard runs in the longest round trip is a fault of its own.
        // Only its owner's or that of somebody it struck: any other that stood near explained it too.
        private List<(double X, double Y)> BodiesOffBy(Rec attack)
        {
            const int BeforeMs = 1000;
            const double Beside = 3;
            var offs = new List<(double, double)>();
            var involved = InvolvedIn(attack);
            foreach (var (host, guest) in involved == null ? _bodies.Value : involved.SelectMany(who => _bodiesByName.Value[who]))
                for (int i = FirstAtOrAfter(host, attack.T - BeforeMs); i < host.Count && host[i].T <= attack.T; i++)
                {
                    double x = host[i].Num(0), y = host[i].Num(1);
                    int next = FirstAtOrAfter(guest, host[i].T);
                    if (next == 0 || next == guest.Count || Math.Sqrt(Math.Pow(x - attack.Num(2), 2) + Math.Pow(y - attack.Num(3), 2)) > Beside) continue;
                    Rec from = guest[next - 1], to = guest[next];
                    if (to.T - from.T > LongestSampleGapMs) continue;
                    double part = (host[i].T - from.T) / (double)(to.T - from.T);
                    double offX = from.Num(0) + part * (to.Num(0) - from.Num(0)) - x, offY = from.Num(1) + part * (to.Num(1) - from.Num(1)) - y;
                    if (Math.Sqrt(offX * offX + offY * offY) <= UnitsPerMs * LongestTripMs) offs.Add((offX, offY));
                }
            return offs;
        }

        // Whose it was and whom it struck. Null: an attack without an owner, so anybody.
        private HashSet<string>? InvolvedIn(Rec attack)
        {
            const int StruckMs = 1000;
            if (attack.F[0] == "-") return null;
            var who = new HashSet<string> { attack.F[0] };
            foreach (var game in new[] { _host, _guest })
                foreach (var h in Between(game.InOrder("hit"), attack.T - StruckMs, attack.T + StruckMs))
                    if (h.F[2] == attack.F[0]) who.Add(h.Key);
            return who;
        }

        // The same with the own Magma Bomb, which follows its target and so has no line: it burst at an enemy 0.35 s before the host's, and a blow threw that enemy on meanwhile, with the
        // host's bomb after it (playthrough-earth 2026-12-29_20-50-34, 120.4 s). Measured by that enemy: both struck it, and the bursts are as far apart as its two places are.
        private bool OwnBombMetTheSameOneEarlier(Rec h, Rec g, double within)
        {
            const int AtOnceMs = 50;
            if (h.F[0] != "w" + _guest.Slot || h.F[1] != "MagmaBombDash" || g.T > h.T) return false;
            HashSet<string> Struck(Recording game, long t) => Between(game.InOrder("hit"), t, t + AtOnceMs).Where(r => r.F[2] == h.F[0]).Select(r => r.Key).ToHashSet();
            return Struck(_host, h.T).Intersect(Struck(_guest, g.T)).Where(who => who[0] == 'e').Any(who =>
                PlaceAt(_host.InOrder("ene", who[1..]), h.T) is var (hostX, hostY) && PlaceAt(_guest.InOrder("ene", who[1..]), g.T) is var (guestX, guestY)
                && Math.Sqrt(Math.Pow(h.Num(2) - g.Num(2) - (hostX - guestX), 2) + Math.Pow(h.Num(3) - g.Num(3) - (hostY - guestY), 2)) <= within);
        }

        // A shot of the guest's own wizard bursts at once at whom it meets on its own screen. The host's copy came there up to 0.1 s later, and in between a blow had pushed that knight
        // on: 3.3 units along the way of the shot (spells-chaos 2026-12-29_02-37-35, 43.7 s; 2 units in runs before, which BodiesOffBy explained), or 0.3 units aside, so that it flew
        // on beside the knight and burst 2.8 units further (02-44-11, 45.0 s). Only if both bursts struck the same enemy, both shots flew on one line and the host's further on it, and the
        // guest's enemy stood on the way that the host's went and had left meanwhile.
        private bool OwnShotMetTheSameOneEarlier(Rec h, Rec g)
        {
            const int AtOnceMs = 50;
            const double OnTheLine = 0.3, OnItsWay = 0.5, Pushed = 0.2;
            if (h.F[0] != "w" + _guest.Slot || g.T > h.T || h.T - g.T > LongestTripMs) return false;
            if (LastStep(_host, h) is not var (hostX, hostY) || LastStep(_guest, g) is not var (wayX, wayY)) return false;
            double x = h.Num(2) - g.Num(2), y = h.Num(3) - g.Num(3);
            if (hostX * wayX + hostY * wayY < 0.99 || x * wayX + y * wayY <= 0 || Math.Abs(x * wayY - y * wayX) > OnTheLine) return false;
            HashSet<string> Struck(Recording game, long t) =>
                Between(game.InOrder("hit"), t, t + AtOnceMs).Where(r => r.F[2] == h.F[0]).Select(r => r.Key).ToHashSet();
            foreach (string who in Struck(_host, h.T).Intersect(Struck(_guest, g.T)).Where(who => who[0] == 'e'))
            {
                var there = _host.InOrder("ene", who[1..]);
                if (LastAt(there, h.T) is not { } hostAt || LastAt(_guest.InOrder("ene", who[1..]), g.T + AtOnceMs) is not { } guestAt) continue;
                if (Off(hostAt, guestAt) >= Pushed && (Between(there, g.T - LongestTripMs, h.T).Any(r => Off(r, guestAt) <= OnItsWay) || ThrownPast(who, h, g, guestAt))) return true;
            }
            return false;

            static Rec? LastAt(List<Rec> path, long t) => path.FindLast(r => r.T <= t) is { } at && t - at.T <= SampleMs ? at : null;
            static double Off(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(0) - b.Num(0), 2) + Math.Pow(a.Num(1) - b.Num(1), 2));

            // Which way the shot flew that ended in this burst: "went" says where it was in the frame before. It is written in the frame of the burst, 1 to 3 ms after it: within 2 ms the rule missed
            // two such bursts (spells-chaos 2026-12-29_15-46-46, 45.7 s, and 2026-12-30_22-16-10, 45.5 s).
            static (double X, double Y)? LastStep(Recording game, Rec burst)
            {
                const double Step = 1.5;
                foreach (var end in game.OfItsFrame(game.InOrder("went"), burst.T).Where(r => r.Key[0] == 'p'))
                {
                    double x = burst.Num(2) - end.Num(0), y = burst.Num(3) - end.Num(1), step = Math.Sqrt(x * x + y * y);
                    if (step > 0.1 && step <= Step) return (x / step, y / step);
                }
                return null;
            }
        }

        private static string NameOf(Rec body) => (body.Kind == "wiz" ? "w" : "e") + body.Key;

        // Another player's wizard acted while the guest's game stood still in one long frame. Its copy begins after that frame, where the host's
        // is by then: a dash that goes 2 units in it bursts there (relics-duel-10 2026-12-28_03-15-40, 38.1 s: a garbage collection of the test, 73 ms).
        // No later than that frame explains, and off by no more than the host's wizard went meanwhile.
        // An enemy goes on in a long frame of the host: a mimic bit as it began, and the news of it went out after it, with where it was by then
        // (playthrough-loop 2026-12-28_08-48-59, 1686.3 s: a frame of 346 ms, 1.9 units).
        private bool BegunInALongFrame(Rec h, Rec g, double distance)
        {
            bool enemy = h.F[0].StartsWith('e');
            if (enemy ? !HeldUp(h.T, g.T, _host) : !h.F[0].StartsWith('w') || h.F[0] == "w" + _guest.Slot || !HeldUp(h.T, g.T, _guest)) return false;
            var path = _host.InOrder(enemy ? "ene" : "wiz", h.F[0][1..]);
            return PlaceAt(path, h.T) is var (fromX, fromY) && PlaceAt(path, g.T) is var (toX, toY) && Apart(h, g, toX - fromX, toY - fromY) <= distance;
        }

        // That game stood still in one long frame, and that is why the guest began this so late.
        private bool HeldUp(long onHost, long onGuest, Recording game)
        {
            double frame = onGuest <= onHost ? 0 : game.LongestFrame(onHost, onGuest);
            return frame > _rules["feel"].FrameMs && onGuest - onHost <= frame + RoundTrip(onHost) + TwoFramesMs;
        }

        private static (double X, double Y)? PlaceAt(List<Rec> path, long t)
        {
            int next = FirstAtOrAfter(path, t);
            if (next == 0 || next == path.Count || path[next].T - path[next - 1].T > LongestSampleGapMs) return null;
            Rec from = path[next - 1], to = path[next];
            double part = (t - from.T) / (double)Math.Max(1, to.T - from.T);
            return (from.Num(0) + part * (to.Num(0) - from.Num(0)), from.Num(1) + part * (to.Num(1) - from.Num(1)));
        }

        // Whether the guest's own wizard is held by a dialogue at this moment, and until when. long.MaxValue: the
        // recording or the scene ends first.
        private bool ReadingUntil(long t, out long until) => ReadingUntil(_guest, t, out until);

        private static bool ReadingUntil(Recording game, long t, out long until)
        {
            var own = game.InOrder("wst", game.Slot);
            int next = FirstAtOrAfter(own, t);
            until = next == own.Count || game.Of("scene").Any(s => s.T > t && s.T <= own[next].T) ? long.MaxValue : own[next].T;
            return next > 0 && own[next - 1].F[0] == "Paused";
        }

        // A fireball draws its trail of smoke from 0.07 s after it was made, in the first frame after that. It is let go at that very moment, so one that hits point-blank
        // does so a step of the physics later: it has a trail on one screen and none on the other, whichever had its frame first (moments 2026-12-28_12-33-32, 29.2 and
        // 172.2 s). The other screen must show the same ball, and its hit at most a frame later than the trail was due.
        // Each is written down some way into its frame, so two whole ones can read as 37 ms (stun-edge 2026-12-30_21-57-39, 49.2 s: the smoke 0.3 ms, the blast 3 ms into theirs).
        // From the trail to the hit there are two pictures. With slow ones that is more than 35 ms (tap-edge 2026-12-29_16-15-33, 35.6 s: 46 ms, the longest took 30).
        // A long frame of the screen that shows it can begin before the trail is due and end long after. The trail comes as it ends (tap-edge 2026-12-30_07-08-47, 72.5 s: a frame
        // of 114 ms, 156 ms after the ball). The other screen gets no more time for its hit by that.
        private static bool HitBeforeItsTrail(Rec smoke, Recording shown, Recording other)
        {
            const int DueMs = 70;
            double drawn = shown.OfItsFrame(shown.Feel("frameMs"), smoke.T).Select(r => r.Num(1)).DefaultIfEmpty(0).Max();
            const int LatestMs = 120, TwoFramesMs = 35, TwoSlowOnesMs = 60, SameBallMs = 500, FrameMs = 20, ChargedMs = 2000, IntoItMs = 4;
            if (smoke.F[0] != "SmokeEmitter") return false;
            // The game's time stands still within a picture, so the 0.07 s count from the beginning of the one in which the ball is made, and the ball is written down some way into it: the trail can come sooner
            // by that picture. 57 ms after the ball, with pictures of 12 ms (landing-press+fps120 2027-01-01_09-22-38, 46.9 s); in kept recordings at 120 pictures a second 24 of 397 came before 60 ms. Never more than FrameMs.
            bool Due(Rec ball) => smoke.T - ball.T >= DueMs - Math.Clamp(shown.LongestFrame(ball.T, smoke.T) + IntoItMs, DueMs - 60, FrameMs);
            int SeenMs = (int)Math.Clamp(2 * shown.LongestFrame(smoke.T, smoke.T + TwoFramesMs) + IntoItMs, TwoFramesMs, TwoSlowOnesMs);
            static bool Hits(Recording recording, Rec ball, long from, long to) =>
                Between(recording.InOrder("hit"), from, to).Any(r => r.F[2] == ball.F[0]);
            // A blow on a wizard is the host's to say: a guest writes down only what it shows of it, first how it takes it and a frame later the number.
            bool Shows(Recording guest, Recording host, Rec ball, long from, long to) =>
                Between(host.InOrder("hit"), ball.T, ball.T + SameBallMs).Any(r => r.F[2] == ball.F[0] && r.Key.StartsWith("w", StringComparison.Ordinal)
                    && Between(guest.InOrder("wst", r.Key[1..]), from, to).Any(w => w.F[0] == "Hurt")
                    && Between(guest.InOrder("dmg", r.Key), from, to + SeenMs).Any(d => d.F[0] == r.F[0]));
            // At a wall it hits nobody, and only its blast tells the end: 99 ms after the ball on the host, which showed the trail, and 83 ms on the guest (stun-edge
            // 2026-12-30_18-14-48, 38.7 s). Both must burst at one spot, or one a single step of the physics further on in its flight, 0.32 units at 16 units a second: so it is each time
            // at ice that the other screen's ball has broken already (landing-press, eight runs since 28 Dec; 2026-12-30_19-08-28, 42.2 s, was the first without a trail there).
            const double FromTheHand = 1.5, SameSpot = 0.3, OneStep = 0.34, Beside = 0.05;
            static double Far(Rec a, Rec c) => Math.Sqrt(Math.Pow(a.Num(1) - c.Num(1), 2) + Math.Pow(a.Num(2) - c.Num(2), 2));
            // The blast is written after all that it breaks in the same picture. At three blocks of ice that is up to 7 ms (landing-press 2027-01-02_15-52-51, 47.7 s: the first spark 38 ms after the trail, the blast 42).
            // So the first spark of fire at what it strikes counts for the picture of the blast, if it is at the blast's side and no more than BreakingMs older.
            const int BreakingMs = 8;
            const double AtTheBlast = 1;
            bool BurstIn(Rec blast, long to) => blast.T <= to || Between(shown.InOrder("snd"), blast.T - BreakingMs, to).Any(s => s.F[0] == "ImpactFire" && Far(s, blast) <= AtTheBlast);
            bool BothBurst(long from, long to, long otherFrom, long otherTo) => Between(shown.InOrder("cos"), from, to + BreakingMs).Any(c => c.F[0] == "FireExplosion" && BurstIn(c, to) && Far(c, smoke) <= FromTheHand
                && Between(other.InOrder("cos"), otherFrom, otherTo).Any(o => o.F[0] == c.F[0] && (Far(o, c) <= SameSpot || OneStepOn(c, o))));
            // The flight goes from the burst of fire in the hand to the farther blast. The nearer one can be a single step from the hand, which says little of the way
            // (moments-1 2026-12-31_02-48-05, 27.7 s: 0.32 and 0.64 units, a knight stood right before the wizard).
            bool OneStepOn(Rec blast, Rec its) => Far(blast, its) <= OneStep && Between(shown.InOrder("cos"), smoke.T - LatestMs, blast.T).Any(hand => hand.F[0] == "FireBurst"
                && Far(hand, smoke) <= FromTheHand && Math.Max(Far(hand, blast), Far(hand, its)) is > OneStep and var way
                && Math.Abs((blast.Num(1) - hand.Num(1)) * (its.Num(2) - hand.Num(2)) - (blast.Num(2) - hand.Num(2)) * (its.Num(1) - hand.Num(1))) / way <= Beside);
            // The signature's ball is charged in the hand first, so its trail is due at once as it is let go, with a burst of fire (moments-4 2026-12-29_01-40-28, 191.3 s).
            // It can also come one picture later, 33 ms after the hand, as long as the ball has not gone further than one step of the physics (moments-random 2026-12-31_03-45-31, 106.3 s).
            bool InTheHand(Rec hand) => smoke.T - hand.T <= FrameMs || smoke.T - hand.T <= TwoFramesMs && Far(hand, smoke) <= OneStep;
            // That is its first one: the next ball of a volley has its own 0.3 s later (spells-fire 2026-12-30_23-02-56, 231.3 s).
            const double AtTheHand = 1;
            Rec? LetGo(Recording recording, Rec ball, long from, long to) => Between(recording.InOrder("cos"), from, to).FirstOrDefault(c => c.F[0] == "FireBurst"
                && Math.Abs(c.Num(1) - smoke.Num(1)) <= AtTheHand && Math.Abs(c.Num(2) - smoke.Num(2)) <= AtTheHand && c.T - ball.T > LatestMs);
            if (shown.Of("prj").Where(b => b.F[1] == "Fireball" && b.T < smoke.T - LatestMs && smoke.T - b.T <= ChargedMs).Any(b => LetGo(shown, b, smoke.T - TwoFramesMs, smoke.T) is { } here && InTheHand(here)
                && Hits(shown, b, smoke.T, smoke.T + SeenMs) && other.Of("prj").Any(g => g.F[0] == b.F[0] && g.F[1] == b.F[1] && Math.Abs(g.T - b.T) <= SameBallMs
                    && LetGo(other, g, here.T - SameBallMs, here.T + SameBallMs) is { } there && Hits(other, g, there.T, there.T + FrameMs + FrameMs)))) return true;
            return shown.Of("prj").Where(b => b.F[1] == "Fireball" && Due(b) && (smoke.T - b.T <= LatestMs || smoke.T - drawn <= b.T + DueMs))
                .Any(b => other.Of("prj").Any(g =>
                {
                    long due = g.T + Math.Min(smoke.T - b.T, LatestMs) + FrameMs;
                    return g.F[0] == b.F[0] && g.F[1] == b.F[1] && Math.Abs(g.T - b.T) <= SameBallMs
                        && (BothBurst(smoke.T, smoke.T + SeenMs, g.T, due) || (Hits(shown, b, smoke.T, smoke.T + SeenMs) || Shows(shown, other, g, smoke.T, smoke.T + SeenMs)
                            // The host's word can be a frame or two sooner than the ball here, which bursts by itself then (moments-versus 2026-12-29_02-31-43, 75.4 s).
                            || Shows(shown, other, g, smoke.T - SeenMs, smoke.T) && Between(shown.InOrder("cos"), smoke.T, smoke.T + SeenMs)
                                .Any(c => c.F[0] == "FireExplosion" && Math.Abs(c.Num(1) - smoke.Num(1)) <= 1 && Math.Abs(c.Num(2) - smoke.Num(2)) <= 1))
                        && (Hits(other, g, g.T, due) || Shows(other, shown, b, g.T, due)));
                }));
        }

        // Ice of a moment on the host that broke on both screens, at one place.
        private bool IceBrokeOnBoth(long frozen, Func<Rec, bool> there)
        {
            const int SeenMs = 50, SameBreakMs = 500;
            const double SamePlace = 2;
            return Between(_host.InOrder("snd"), frozen, frozen + SeenMs).Any(broke => broke.F[0] == "IceBreak" && there(broke)
                && Between(_guest.InOrder("snd"), broke.T - SameBreakMs, broke.T + SameBreakMs).Any(b => b.F[0] == "IceBreak"
                    && Math.Abs(b.Num(1) - broke.Num(1)) <= SamePlace && Math.Abs(b.Num(2) - broke.Num(2)) <= SamePlace));
        }

        // One blow freezes an enemy and the next, a frame later, strikes it out of the ice: Hurt, Frozen, Idle, Chase and Hurt again in 34 ms, by the game's own rules
        // (moments-3 2026-12-29_12-19-53, 142.1 s: two of the Phantom Knights). The guest shows how the ice breaks and the blow, and one glimpse is all the rest is.
        private bool StruckOutOfTheIce(List<Rec> way, Rec blow, List<Rec> guest)
        {
            const int SameBlowMs = 100;
            const double AtIt = 2;
            int ice = way.FindIndex(r => r.F[0] == "Frozen");
            return ice >= 0 && blow.F[0] == "Hurt" && !way.Exists(r => r.F[0] == "Dead") && way.FindIndex(r => r.F[0] == "Hurt") < ice
                && guest.Exists(g => g.F[0] == "Hurt" && Math.Abs(g.T - blow.T) <= SameBlowMs)
                && IceBrokeOnBoth(way[ice].T, broke => PlaceAt(_host.InOrder("ene", blow.Key), broke.T) is not { } at
                    || Math.Abs(at.X - broke.Num(1)) <= AtIt && Math.Abs(at.Y - broke.Num(2)) <= AtIt);
        }

        // The stars of a blow that kills: the enemy is hurt and dead within a frame or two, and the stars go with the first state.
        // The guest may hear of the death at once and never see the hurt. As many such enemies as stars, each dead there too.
        // Dead in the very next picture counts too where the one of the blow was slow: it was drawn once with its stars all the same (a pinata, rooms-air-2 at 120 pictures a second,
        // 2026-12-31_12-00-18, 45.1 s, and 15-23-44, 52.0 s: 39 and 37 ms, pictures of 41 and 42).
        // Or the same blow freezes it: hurt and frozen in one frame, so the host drew the stars in no picture (moments-random 2026-12-29_03-12-18, 286.6 s).
        private bool StarsOfTheDying(Rec stars)
        {
            const int SeenMs = 35, SameDeathMs = 500;
            if (stars.F[0] != "StunEffect") return false;
            bool EndsIn(Rec hurt, string state, Func<long, bool> soon) => hurt.F[0] == "Hurt"
                && _host.InOrder("est", hurt.Key).Any(d => d.F[0] == state && d.T >= hurt.T && soon(d.T))
                && _guest.InOrder("est", hurt.Key).Any(d => d.F[0] == state && Math.Abs(d.T - hurt.T) <= SameDeathMs);
            bool Dies(Rec hurt) => EndsIn(hurt, "Dead", d => d - hurt.T <= SeenMs || _host.AtMostAFrame(hurt.T, d)) || EndsIn(hurt, "Frozen", d => _host.SameFrame(hurt.T, d));
            int dying = _host.OfItsFrame(_host.InOrder("est"), stars.T).Where(Dies).Select(r => r.Key).Distinct().Count();
            return dying >= _host.OfItsFrame(_host.InOrder("cos"), stars.T).Count(r => r.F[0] == "StunEffect") && dying > 0;
        }

        // A coffin slams the floor as its picture has come to the half, with a crater and dust. Killed in that moment the game still slams on the screen whose last picture had come to it:
        // 0.51 on the host against 0.48 on the guest, both dead with it (rooms-ice-1 at 120 pictures a second, 2026-12-31_11-18-37, 24.2 s; rooms-air-2, 16-09-27, 46.2 s).
        // Only in the frame in which the host's died, at its place, and if the copy died in the same drawing just before it would have slammed.
        private bool SlamOfTheDying(Rec effect)
        {
            const string Drawing = "AttackDown";
            const double SlamAt = 0.5, JustBefore = 0.45, ItsPlace = 0.75;
            const int SameDeathMs = 500, ShownWithinMs = 100;
            if (effect.F[0] != "FloorCrater" && effect.F[0] != "DustEmitter") return false;
            double? LastOf(Recording game, string id, long dead) => Between(game.InOrder("pic", "e" + id), dead, dead + ShownWithinMs).FirstOrDefault(p => p.F[0] == Drawing)?.Num(2);
            return _host.OfItsFrame(_host.InOrder("est"), effect.T).Where(d => d.F[0] == "Dead").Any(dead => PrefabOf(dead.Key, dead.T) == "Coffin"
                && _host.InOrder("ene", dead.Key).FindLast(e => e.T <= effect.T) is { } lies && Math.Abs(effect.Num(1) - lies.Num(0)) <= ItsPlace && Math.Abs(effect.Num(2) - lies.Num(1)) <= ItsPlace
                && LastOf(_host, dead.Key, dead.T) >= SlamAt
                && _guest.InOrder("est", dead.Key).Find(d => d.F[0] == "Dead" && Math.Abs(d.T - dead.T) <= SameDeathMs) is { } there
                && LastOf(_guest, dead.Key, there.T) is >= JustBefore and < SlamAt);
        }

        // A golem's walk has its first step at a quarter of its picture, with dust and a heavy sound. It struck in that very frame on the host, and the guest's came to its blow after a walk that was two
        // frames shorter: 265 ms of the picture there, 233 ms here (memory-floors 2027-01-01_05-40-37, 128.2 s). Only the step in the last frame of a walk, where the sound says that it is one, and only
        // if the other screen's golem ended the same walk less than two frames before that step, to do the same next, at the same place.
        private bool StepAtTheEndOfAWalk(Rec dust, Recording with, Recording without)
        {
            const double ItsPlace = 0.75;
            const int TwoFramesMs = 35, SameEndMs = 250;
            if (dust.F[0] != "DustEmitter" || !with.OfItsFrame(with.InOrder("snd"), dust.T).Any(s => s.F[0] == "HeavyFootstep" && Near(s, 1))) return false;
            return with.Of("pic").Where(p => p.Key.StartsWith("e", StringComparison.Ordinal) && p.F[0].StartsWith("Run", StringComparison.Ordinal) && with.AtMostAFrame(Math.Min(p.T, dust.T), Math.Max(p.T, dust.T))).Any(walk =>
            {
                string id = walk.Key.Substring(1);
                if (PlaceOf(with, walk.T) is not { } stands || !Near(stands, 0) || NextOf(with, walk.T) is not { } next) return false;
                return without.InOrder("pic", walk.Key).Exists(p => p.F[0] == walk.F[0] && Math.Abs(p.T - walk.T) <= SameEndMs && walk.Num(3) - p.Num(3) is > 0 and <= TwoFramesMs
                    && PlaceOf(without, p.T) is { } there && Near(there, 0) && NextOf(without, p.T)?.F[0] == next.F[0]);

                Rec? PlaceOf(Recording game, long at) => game.InOrder("ene", id).FindLast(e => e.T <= at);
                Rec? NextOf(Recording game, long at) => game.InOrder("est", id).FindLast(e => e.T <= at);
            });
            bool Near(Rec r, int x) => Math.Abs(dust.Num(1) - r.Num(x)) <= ItsPlace && Math.Abs(dust.Num(2) - r.Num(x + 1)) <= ItsPlace;
        }

        // A slide makes dust in each step of the physics. One that ends in a pit after a single frame has a step in it or not, by chance: 21 of
        // 63 had no dust on the host itself (recordings of 2026-12-27). The other game must show the same slide, as short, and the fall. The slide
        // that has the dust may be a step longer when it is the guest's (17 and 25 ms in relics-duel-4 2026-12-28, the host's 7 ms).
        private bool DustOfAFrame(Rec dust, Recording with, Recording without, int longest)
        {
            const int FrameMs = 12, SameSlideMs = 500;
            if (dust.F[0] != "DustEmitter") return false;
            static bool Slides(Recording recording, string wizard, int atMost, Func<long, long, bool> then)
            {
                var states = recording.InOrder("wst", wizard);
                return Enumerable.Range(1, Math.Max(0, states.Count - 1)).Any(i => states[i - 1].F[0] == "PlayerSlide" && states[i].F[0] == "Fall"
                    && states[i].T - states[i - 1].T <= atMost && then(states[i - 1].T, states[i].T));
            }
            return with.Of("wst").Select(r => r.Key).Distinct().Any(wizard => Slides(with, wizard, longest, (from, to) => dust.T >= from && dust.T <= to)
                && Slides(without, wizard, FrameMs, (from, _) => Math.Abs(from - dust.T) <= SameSlideMs));
        }

        // The host's wizard dashed over a pit and slid for one frame. The copy began that dash after a long frame of the guest's game (HeldUp),
        // caught up and fell right out of the dash: no slide, no dust (relics-duel-10 2026-12-28_03-15-40, 38.3 s). Without a long frame it depends on
        // whether the end of the dash or the look for the pit comes first in that frame (relics-duel-4 2026-12-28_21-47-17, 173.3 s): then only if
        // both fell at the same spot.
        private bool DustOfASkippedSlide(Rec dust)
        {
            const int FrameMs = 20, SameFallMs = 100;
            const double SameSpot = 0.1;
            if (dust.F[0] != "DustEmitter") return false;
            // The last place written down in the beginning of the fall, where the wizard stays. A copy can fly past the edge by a picture's way, 0.8 units, and is where the host's
            // fell in the next one (relics-duel-14 2026-12-29_23-03-07, 82.4 s; relics-duel-16 23-03-28, 64.4 s). A line between two places still has the way of the dash in it: the guest's row came 57 ms after the
            // fall, and that made 0.2 units of none (relics-duel-4 2026-12-28_23-24-10, 72.5 s).
            static (double X, double Y)? InTheFall(List<Rec> path, long fell) =>
                path.FindLast(r => r.T >= fell && r.T <= fell + LongestSampleGapMs && r.F.Length > 3 && r.F[3] == "Fall") is { } row ? (row.Num(0), row.Num(1)) : PlaceAt(path, fell + FrameMs);
            bool FellThere(string wizard, long there, long here) => InTheFall(_host.InOrder("wiz", wizard), there) is var (x, y) && InTheFall(_guest.InOrder("wiz", wizard), here) is var (u, v)
                && Math.Abs(x - u) <= SameSpot && Math.Abs(y - v) <= SameSpot;
            foreach (string wizard in _host.Of("wst").Select(r => r.Key).Distinct().Where(w => w != _guest.Slot))
            {
                var there = _host.InOrder("wst", wizard);
                var here = _guest.InOrder("wst", wizard);
                for (int i = 1; i + 1 < there.Count; i++)
                {
                    if (there[i - 1].F[0] != "Dash" || there[i].F[0] != "PlayerSlide" || there[i + 1].F[0] != "Fall" || !_host.AtMostAFrame(there[i].T, there[i + 1].T)
                        || dust.T < there[i].T || dust.T > there[i + 1].T) continue;
                    for (int k = 1; k < here.Count; k++)
                        if (here[k - 1].F[0] == "Dash" && here[k].F[0] == "Fall" && Math.Abs(here[k].T - there[i + 1].T) <= SameFallMs
                            && (HeldUp(there[i - 1].T, here[k - 1].T, _guest) || FellThere(wizard, there[i + 1].T, here[k].T))) return true;
                }
            }
            return false;
        }

        // When everybody falls in the same moment, the first of them still gets a ghost, as the others had not fallen yet. It finds
        // nobody to follow and goes two or three frames later, before the host has told of it. All wizards must be down
        // that soon, and none may get up again: a ghost beside somebody who lies there with an item is there to stay.
        private bool GhostOfALostRun(Rec ghost)
        {
            const int SeenMs = 35, RowMs = 150;
            if (!ghost.F[0].StartsWith("Ghost.")) return false;
            long sceneEnds = _host.Of("scene").Select(s => s.T).Where(t => t > ghost.T).DefaultIfEmpty(long.MaxValue).Min();
            var bodies = _host.InOrder("wiz").Where(r => r.T >= ghost.T - RowMs && r.T < sceneEnds).GroupBy(r => r.Key).ToList();
            return bodies.Count > 1
                && bodies.All(b => b.Any(r => r.T <= ghost.T + SeenMs && r.F[3] == "Dead") && b.Where(r => r.T > ghost.T + SeenMs).All(r => r.F[3] == "Dead"));
        }

        // A wizard's effects come in the frame of its attack. The guest's own wizard acts at once, and takes its shot or thing back when the host
        // had stopped the cast; a burst of particles that is out cannot be taken back.
        // A blow of its own that the guest shows at once and the host refused (CastIntoAStun) has its sparks and flash a frame or two later.
        // The channel of air of a dash goes on by itself and bursts again about 0.14 s later. The guest takes it away once the host's word about the
        // press is here (RefusedThings), so only on a line that is slower than that can the burst come first.
        private bool OfAStoppedCast(Rec effect)
        {
            if (OfAHelperTakenBack(effect) || WentWithItsThing().Contains(effect) || OfAStrokeTheLateWordEnded(effect) || DeedOfALancerTakenBack(effect)) return true;
            const int BlowMs = 35, ChannelMs = 200;
            string own = "w" + _guest.Slot;
            if (By(effect, ShownBeforeTheBlow(effect)) || By(effect, WaveOfTheHeldDash(effect)) || By(effect, UnderAStrikeTakenBack(effect))) return true;
            // Whom such a stroke hit is seen as long as the slow motion lasts.
            if (_guest.OfItsFrame(_guest.InOrder("hit"), effect.T).Any(hit => hit.F[^1] == own)
                && Between(_guest.InOrder("atk"), effect.T - LongestSlowMs, effect.T).Any(a => a.F[0] == own && OvertakenByTheBlow(a))) return true;
            return _guest.Of("atk").Any(a => a.F[0].StartsWith('w') && _guest.NotBefore(effect.T, a.T) && effect.T <= a.T + ChannelMs
                && ((_guest.NotAfter(effect.T, a.T) || WrittenWithIt(effect, a)) && (OfAThingTakenBack(a) || WithAShotTakenBack(a))
                    // A friend's copy too, if the press had been passed on before the host's word (stun-edge-versus 2026-12-28_16-12-35, 52.5 s: a trail of
                    // smoke after 62 ms, the shot out after 65). For how long such a shot may be seen is judged with the shot.
                    || (a.F[0] == own || WithAShotTakenBack(a)) && OfAnUnmadeShotUntilItWentOut(effect, a)
                    || a.F[0] == own && _guest.OfItsFrame(_guest.InOrder("atk"), effect.T).Contains(a) && OvertakenByTheBlow(a)
                    || effect.T <= a.T + BlowMs && LandedBeforeTheWordOfItsFall(a)
                    || a.F[0] == own && (effect.T <= a.T + BlowMs || a.F[1] == "Dash" && effect.F[0] == "AirWaveShockwave" && effect.T <= a.T + RoundTrip(a.T) + BlowMs) && CastIntoAStun(a.T)));
        }

        // A thing that a cast sets down strikes again and again (kind "again"), and what it shows comes with that strike, not with the cast's first. The host's wizard died before its Dragon Stomp, the copy on
        // another guest's screen stomped 24 ms later and was taken back 6 ms after that. Its crack and its wave came 1 ms after the stomp's strike, at its place, but in a slow frame 16 ms after the cast's first
        // (moments-1 2026-12-31_21-08-17, 42.8 s; 7 ms in the two laps after it, which were known). Only in the frame of such a strike, where it struck, and only if that thing was taken back.
        private bool UnderAStrikeTakenBack(Rec effect)
        {
            const double Same = 0.05;
            return _guest.OfItsFrame(_guest.InOrder("again"), effect.T).Any(a => a.F[0].StartsWith('w') && Off(effect, 1, a, 2) <= Same && OfAThingTakenBack(a));
        }

        // The effect of a strike came 6 ms after it, at its place, with its two sounds between them: one frame, in which the game was slow (cast-back-sword
        // 2026-12-29_15-43-10, 12.4 s). So not a longer time, but the same place and no pause in what the recorder wrote from the one to the other.
        private bool WrittenWithIt(Rec effect, Rec attack)
        {
            const int NoPauseMs = 5, FrameMs = 16;
            const double Same = 0.05;
            if (effect.T < attack.T || effect.T - attack.T >= FrameMs || Off(effect, 1, attack, 2) > Same) return false;
            long last = attack.T;
            foreach (var r in _guest.Records.Where(r => r.T > attack.T && r.T <= effect.T).OrderBy(r => r.T))
            {
                if (r.T - last > NoPauseMs) return false;
                last = r.T;
            }
            return true;
        }

        // What comes in the moment of a strike that the host's enemy never made: dust, a crack in the floor, the circle before a blast. The guest
        // takes them back with it. Only for as short a sight as the strike itself, and close to it.
        // What was made at the end of a frame goes in the next one, "after 0.00 s", as in OfAThingTakenBack: 11 ms on the clock on the wall (attack-meets-3 2026-12-30_17-45-23, 20.0 s). Only a warning that was itself gone by the next frame.
        private bool OfAStrikeTakenBack(long at, double x, double y, Rec? warning = null)
        {
            const int SameMomentMs = 10; // the seconds are written with two digits
            const double CloseBy = 5;
            bool wentAtOnce = warning != null && EndOf(_guest, warning) is { } end && _guest.AtMostAFrame(warning.T, end.T);
            return _guest.Of("gone").Any(gone => !gone.Key.StartsWith('w') && gone.F.Length > 5 && gone.Num(2) * 1000 <= EnemyShownMs
                && (at >= MadeAt(gone, gone.Num(2) * 1000) - SameMomentMs || wentAtOnce && _guest.AtMostAFrame(at, gone.T)) && at <= gone.T + SameMomentMs
                && Math.Sqrt(Math.Pow(gone.Num(4) - x, 2) + Math.Pow(gone.Num(5) - y, 2)) <= CloseBy);
        }

        // A Ball Lightning goes off at the end of its flight. Where that is at the edge of a wall, one step of the physics more or less
        // makes it touch the wall, with a spark, or stop just short of it. The same casts in one game do both. So a spark at the place of a
        // ball's end, where the other screen's ball of then ended just beside that place.
        private bool OfABallThatTouched(Rec spark, Recording with, Recording without)
        {
            const string End = "BallLightningEnd";
            const int SameEndMs = 500;
            const double OnIt = 0.02, Beside = 0.15;
            double Off(Rec sound) => Math.Max(Math.Abs(sound.Num(1) - spark.Num(1)), Math.Abs(sound.Num(2) - spark.Num(2)));
            return with.WithinAFrameOf(with.InOrder("snd"), spark.T).Any(s => s.F[0] == End && Off(s) <= OnIt)
                && Between(without.InOrder("snd"), spark.T - SameEndMs, spark.T + SameEndMs).Any(s => s.F[0] == End && Off(s) > OnIt && Off(s) <= Beside);
        }

        // A thrown sword turns when its time is up, and where that is goes by the pictures: up to a unit farther or nearer, also between two casts of one game.
        // Where the wall begins just there, the one that comes a step farther touches it, with a spark at its place (Projectile.HandleWallCollision, and it turns
        // all the same). So: a spark exactly where the enhanced sword parted in two, and the other screen's of then parted a step or two nearer to its wizard.
        private static bool OfASwordThatTouched(Rec spark, Recording with, Recording without)
        {
            const string Sword = "SwordThrow";
            const int TogetherMs = 20, SameTurnMs = 300;
            const double OnIt = 0.02, Steps = 0.7, FromTheHand = 3; // a step of the physics is 0.32 long
            // In a long frame it touches the wall, goes back a few steps and parts only then (refused-sweep-air 2026-12-28_23-28-18, 115.1 s: 62 ms, three steps).
            const double StepsInAMs = 0.032;
            const int LongMs = 100;
            double back = StepsInAMs * with.HeldUp(spark.T - LongMs, spark.T + TogetherMs);
            double Off(Rec sword) => Math.Sqrt(Math.Pow(sword.Num(2) - spark.Num(1), 2) + Math.Pow(sword.Num(3) - spark.Num(2), 2));
            foreach (var turned in with.WithinAFrameOf(with.InOrder("prj"), spark.T))
            {
                if (turned.F[1] != Sword || turned.F[0][0] != 'w' || Off(turned) > OnIt + back) continue;
                var wizard = without.InOrder("wiz", turned.F[0].Substring(1)).LastOrDefault(w => w.T <= spark.T);
                if (wizard == null) continue;
                double Way(double x, double y) => Math.Sqrt(Math.Pow(x - wizard.Num(0), 2) + Math.Pow(y - wizard.Num(1), 2));
                double far = Way(spark.Num(1), spark.Num(2));
                if (Off(turned) > OnIt && Way(turned.Num(2), turned.Num(3)) is var ends && (ends >= far || ends <= FromTheHand)) continue;
                if (Between(without.InOrder("prj"), spark.T - SameTurnMs, spark.T + SameTurnMs).Any(s => s.F[1] == Sword && s.F[0] == turned.F[0]
                    && Off(s) is > OnIt and <= Steps && Way(s.Num(2), s.Num(3)) is > FromTheHand and var there && there < far)) return true;
            }
            return false;
        }

        // As its sound (OfABlowOfTheGuestsOnly): the red flash of the wizard or enemy that was struck, and the spark beside it.
        private bool LookOfABlowOfTheGuestsOnly(string name, Rec effect)
        {
            const double OnTheBody = 2;
            if (name != "HitSparkEmitter" && !name.StartsWith("Flash.", StringComparison.Ordinal)) return false;
            if (By(effect, AtALikenessGoneOnTheHost(effect, name))) return true;
            return BlowsOfTheGuestsOnly(effect.T).Any(struck => name == "Flash." + struck
                || name == "HitSparkEmitter" && _guest.InOrder(struck[0] == 'w' ? "wiz" : "ene", struck.Substring(1)).LastOrDefault(w => w.T <= effect.T) is Rec at
                    && Math.Abs(at.Num(0) - effect.Num(1)) <= OnTheBody && Math.Abs(at.Num(1) - effect.Num(2)) <= OnTheBody);
        }

        // While a super knight leaps it has armour, and does not flash when it is struck. A blow that met it 0.1 s before the armour went on the host came on the
        // guest in the very frame after that (playthrough-air 2026-12-28_11-33-23, 159.6 s; the damage was the same). Only right after the armour went on
        // the guest, with the same blow of the same one on the host shortly before it went there.
        private bool StruckAsItsArmourWent(string name, Rec flash)
        {
            const int JustMs = 50, BeforeMs = 150, SameBlowMs = 200;
            if (!name.StartsWith("Flash.e", StringComparison.Ordinal)) return false;
            string id = name[7..];
            const double OnTheBody = 2;
            Rec? Went(Recording game, long from, long to) => Between(game.InOrder("cos"), from, to).LastOrDefault(c => c.F[0] == "ArmorDissipateEffect"
                && Math.Abs(c.Num(1) - flash.Num(1)) <= OnTheBody && Math.Abs(c.Num(2) - flash.Num(2)) <= OnTheBody);
            if (Went(_guest, flash.T - JustMs, flash.T) == null || Went(_host, flash.T - SameBlowMs, flash.T + SameBlowMs) is not { } there) return false;
            return _guest.OfItsFrame(_guest.InOrder("hit", "e" + id), flash.T).Any(g =>
                Between(_host.InOrder("hit", "e" + id), Math.Max(there.T - BeforeMs, flash.T - SameBlowMs), there.T).Any(h => h.F[0] == g.F[0] && h.F[2] == g.F[2]));
        }

        // The parts of a blob fly apart from one place, and for a moment nothing hurts them, but what touches one still makes it flash. Which of them a shot touches
        // is a matter of a tenth of a unit (playthrough-lightning 2026-12-28_14-49-34, 557.6 s: another part on the host). Only one that has just split off and lost nothing.
        // And the other way round: a fire arc burst as it killed the blob, and its blast coloured both parts in the next frame. The guests heard of the parts 150 ms later, when the
        // blast was over (playthrough-loop 2026-12-29_21-47-35, 415.5 s).
        private bool OfAPartThatHadJustSplitOff(string name, Rec flash, Recording game)
        {
            const int JustMs = 300;
            if (!name.StartsWith("Flash.e", StringComparison.Ordinal)) return false;
            string id = name[7..];
            return Between(game.InOrder("esp", id), flash.T - JustMs, flash.T).Any(e => e.F[0] == "BlobMini")
                && !game.OfItsFrame(game.InOrder("hit", "e" + id), flash.T).Any();
        }

        // A shot of the guest's own wizard that the host never had flies until the guest knows, with its smoke, and goes out, which for a fire
        // ball is a blast to look at. Only beside where it was cast, and no later than it went out (kind "back").
        private bool OfAnUnmadeShotUntilItWentOut(Rec effect, Rec attack)
        {
            const int WrittenMs = 5, AgeMs = 30; // the age is written with two digits
            const double Beside = 2;
            return Math.Abs(effect.Num(1) - attack.Num(2)) <= Beside && Math.Abs(effect.Num(2) - attack.Num(3)) <= Beside
                && _guest.Of("back").Any(back => back.Key == attack.F[0] && effect.T <= back.T + WrittenMs && OffItsMaking(back, back.Num(1) * 1000, attack.T) <= AgeMs);
        }

        // The other way round than below, with the same exceptions that can apply.
        // The guest's wizard seemed to take a healing orb and the host's did not: it lies there again, with the sparkle and the sound of a new one
        // (moments-random 2026-12-29_01-12-12, 281.3 s).
        private bool OfAnOrbThatIsBack(Rec seen) => seen.F[0] is "SparkleAura" or "HealSpawn"
            && Between(_guest.InOrder("back"), seen.T - 5, seen.T + 5).Any(b => b.Key == "loot" && b.F[0] == "Health");

        private void GuestOnly(Rule rule, string name, List<Rec> host, List<Rec> guest)
        {
            const int DustStepsMs = 35; // a step of the physics and a frame
            bool reported = false;
            foreach (var g in guest.Where(r => Time.Steady(r.T, rule.WithinMs)))
            {
                string scene = _guest.Of("scene").LastOrDefault(s => s.T <= g.T)?.F[0] ?? "";
                if (rule.OwnPractice.Contains($"{scene}/{name}") || rule.OwnPractice.Contains($"{scene}/{name}@{g.F[1]},{g.F[2]}")) continue;
                if (rule.AfterDialogue.Contains($"{scene}/{name}@{g.F[1]},{g.F[2]}")) continue;
                if (name == "HitSparkEmitter" && OfABallThatTouched(g, _guest, _host)) continue;
                int i = FirstAtOrAfter(host, g.T - rule.WithinMs);
                bool only = (i == host.Count || host[i].T > g.T + rule.WithinMs)
                    && !By(g, OfAStrokeThatALongFrameKept(g)) && !By(g, SecondRingOfAStoppedCast(g)) && !By(g, EffectDueInAStandstill(g, host)) && !By(g, GustOverInALongFrame(g, _guest, _host, 1.5), "GustOverInALongFrame") && !By(g, CrackAtTheEdgeOfAPit(name, g, _guest, _host)) && !By(g, TendrilTooShortForDrops(g, _guest, _host)) && !By(g, TipOfABoltTooShortThere(g, _guest, _host)) && !By(g, TipBetweenTwoOnOnePoint(g, _guest, _host)) && !By(g, SparkAtTheReachOfAHammer(g, _guest, _host)) && !By(g, HeldEffect(g)) && !By(g, BeganAtALie(g)) && !By(g, OfAShotThatStruckBeforeTheWord(g)) && !By(g, OfAThrowBeforeTheWord(g)) && !By(g, OfAPartThatHadJustSplitOff(name, g, _guest)) && !By(g, OfAPartThatHadJustSplitOff(name, g, _guest)) && !By(g, GotFastAsItWasStruck(name, g)) && !By(g, HitBeforeItsTrail(g, _guest, _host)) && !By(g, OfAnOrbThatIsBack(g)) && !By(g, BlowOfAFamiliarThatTheHostsFlewPast(g)) && !By(g, name == "HitSparkEmitter" && OfASwordThatTouched(g, _guest, _host)) && !By(g, RefusedDealOfTheTest(g)) && !By(g, WalksOnAirAtTheEdge(g)) && !By(g, OfAStoppedCast(g)) && !By(g, OfACastThatTheBlowMetAsItBegan(g)) && !By(g, LookOfABlowOfTheGuestsOnly(name, g)) && !By(g, SplashOfABlowThatTheHostsMissed(g)) && !By(g, HitOnItsWayToWhereItWasPut(g)) && !By(g, OfAStateCutAsItBegan(g)) && !By(g, StruckAsItsArmourWent(name, g)) && !By(g, LookOfOneThatLivedLonger(name, g)) && !By(g, OfAStrikeTakenBack(g.T, g.Num(1), g.Num(2))) && !By(g, DustOfAFrame(g, _guest, _host, DustStepsMs)) && !By(g, AtItsWorkAsTheBlowCame(g, false)) && !By(g, LeftAsItsCastEnded(g))
                    && !host.Any(h => h.T <= g.T && g.T <= DueAfterABreak(h.T) + rule.WithinMs) && !By(g, SaidByTheStep("cos", name, g, false)) && !By(g, OfADrillMadeOnceMore("cos", g));
                only = only && !By(g, AtTheWallAsItsFlightWasOver(g, _guest, _host));
                only = only && !By(g, AtAWallThatTheOthersBeganPast(g, _guest, _host));
                only = only && !By(g, PuffAsTheWordTookItsWind(name, g));
                only = only && !By(g, StunOverAsTheNextBlowCame(g));
                only = only && !By(g, StunOverBeforeTheWordOfItsDeath(g));
                only = only && !By(g, FieldOfAFriendsCastThatTheBlowMet(g));
                only = only && !By(g, FieldOfAnOwnCastThatTheBlowMet(g));
                only = only && !By(g, BlowOfAShotThatTheHostsFlewPast(g)) && !By(g, name == "DustEmitter" && OwnDashUntilTheFallWasTold(g), "OwnDashUntilTheFallWasTold") && !By(g, DustOfASlideBeforeTheBlow(g)) && !By(g, StepAtTheEndOfAWalk(g, _guest, _host), "StepAtTheEndOfAWalk") && !By(g, OwnDashUntilTheDeathWasTold(g));
                if (only && !reported)
                    Report("cos", g.T, $"effect {name} at {g.F[1]}, {g.F[2]} in {scene} was shown on the guest, on the host not within {Words.Sec(rule.WithinMs)}");
                reported = only;
            }
        }

        // Effects are cosmetic: the guest must show each kind, not each single one.
        private void Effects(Rule rule)
        {
            const int DustFrameMs = 12;
            foreach (var (name, host, guest) in Groups("cos", r => r.F[0]))
            {
                if (Array.IndexOf(rule.Ignore, name) >= 0) continue;
                bool reported = false;
                foreach (var h in host.Where(r => Time.Steady(r.T, rule.WithinMs)))
                {
                    string scene = _host.Of("scene").LastOrDefault(s => s.T <= h.T)?.F[0] ?? "";
                    if (rule.OwnPractice.Contains($"{scene}/{name}") || rule.OwnPractice.Contains($"{scene}/{name}@{h.F[1]},{h.F[2]}")) continue;
                    if (name == "HitSparkEmitter" && OfABallThatTouched(h, _host, _guest)) continue;
                    if (rule.AfterDialogue.Contains($"{scene}/{name}@{h.F[1]},{h.F[2]}") && ReadingUntil(h.T, out long read)
                        && (read > Time.End || guest.Any(r => r.F[1] == h.F[1] && r.F[2] == h.F[2] && r.T >= h.T - rule.WithinMs && r.T <= read + rule.WithinMs))) continue;
                    if (By(h, TrailOfABallThatBeganBehind(h))) continue;
                    if (By(h, SparkUnderABreakingShield(name, h))) continue;
                    if (By(h, FlashOfOneThatWasGoneAlive(name, h, guest))) continue;
                    int i = FirstAtOrAfter(guest, h.T - rule.WithinMs);
                    bool missing = (i == guest.Count || guest[i].T > DueAfterABreak(h.T) + rule.WithinMs) && !By(h, SlamOfTheDying(h)) && !By(h, StepAtTheEndOfAWalk(h, _host, _guest), "StepAtTheEndOfAWalk") && !By(h, AtTheEndOfAnAttackThatWoundUpLonger(h, 1)) && !By(h, GustOverInALongFrame(h, _host, _guest, 1.5), "GustOverInALongFrame") && !By(h, CrackAtTheEdgeOfAPit(name, h, _host, _guest)) && !By(h, TendrilTooShortForDrops(h, _host, _guest)) && !By(h, TipOfABoltTooShortThere(h, _host, _guest)) && !By(h, SparkAtTheReachOfAHammer(h, _host, _guest)) && !By(h, OfInterrupted(h)) && !By(h, OfAPartThatHadJustSplitOff(name, h, _host)) && !By(h, OfAShotThatBrokeInTheHand(h)) && !By(h, OfACastInTheFrameOfItsFall(h)) && !By(h, name == "HitSparkEmitter" && OfASwordThatTouched(h, _host, _guest)) && !By(h, HitBeforeItsTrail(h, _host, _guest)) && !By(h, StarsOfTheDying(h)) && !OfAFrame(h) && !By(h, name == "ArmorDissipateEffect" && OfOneThatDiedAtOnce(h), "OfOneThatDiedAtOnce") && !By(h, ArmourOffAndOnAtOnce(h)) && !By(h, TipBetweenTwoOnOnePoint(h, _host, _guest)) && !By(h, DustOfAFrame(h, _host, _guest, DustFrameMs)) && !By(h, DustOfASkippedSlide(h)) && !By(h, GhostOfALostRun(h)) && !By(h, ThrownBackOnTheHostOnly(name, h)) && !By(h, DueAsTheBlowCame(h)) && !By(h, AtItsWorkAsTheBlowCame(h, true)) && !By(h, SaidByTheStep("cos", name, h, true)) && !By(h, OfAStrikeOfTheDying(h));
                    missing = missing && !By(h, AtTheWallAsItsFlightWasOver(h, _host, _guest));
                    missing = missing && !By(h, AtAWallThatTheOthersBeganPast(h, _host, _guest));
                    missing = missing && !By(h, EndOfAnOwnShotThatWasOverHere(h));
                    if (missing && !reported)
                        Report("cos", h.T, $"effect {name} was shown on the host, guest never showed it within {Words.Sec(rule.WithinMs)}");
                    reported = missing;
                }
                GuestOnly(rule, name, host, guest);
            }
            ArenaPortals(rule);
            RisePortals(rule);
        }

        // The last boss leaves through a portal where he fell and gets up in the middle. The guest's copy had slid there before, and both were in the middle, up to 9.9 units off, which no
        // rule saw (26 of 82 falls in the runs of 2026-12-29). Only where the guest had a portal of his rise at all: without one the rule above speaks.
        private void RisePortals(Rule rule)
        {
            const double WhereHeLay = 0.3, SameSpot = 1; // the recorder writes one of two within a tenth of a second and half a unit
            const int JustMs = 300;
            static bool Near(Rec portal, double x, double y, double far) => Math.Abs(portal.Num(1) - x) <= far && Math.Abs(portal.Num(2) - y) <= far;
            foreach (var boss in _host.Of("ene").GroupBy(r => r.Key))
            {
                Rec? before = null;
                foreach (var now in boss)
                {
                    var lay = before;
                    before = now;
                    if (lay == null || now.F[3] != "Intro" || lay.F[3] == "Intro" || !Time.Steady(now.T, rule.WithinMs)) continue;
                    if ((_host.Of("scene").LastOrDefault(s => s.T <= now.T)?.F[0] ?? "") != "FinalBossLevel") continue;
                    double x = lay.Num(0), y = lay.Num(1);
                    if (!Between(_host.InOrder("cos"), now.T - JustMs, now.T).Any(c => c.F[0] == "SpawnPortal" && Near(c, x, y, WhereHeLay))) continue;
                    var there = Between(_guest.InOrder("cos"), now.T - JustMs, DueAfterABreak(now.T) + rule.WithinMs).Where(c => c.F[0] == "SpawnPortal").ToList();
                    if (there.Count == 0 || there.Any(c => Near(c, x, y, SameSpot))) continue;
                    Report("cos", now.T, $"the last boss left through a portal at {lay.F[0]}, {lay.F[1]} on the host, where he had fallen; on the guest the nearest of his was at {there[0].F[1]}, {there[0].F[2]}");
                }
            }
        }

        // The portal through which the arena gives an arcana is told by the sound of that arcana in its frame, and stands on the same spot everywhere. On guests it was up to 2.9 units
        // beside the host's in every match, and no rule looked at the place of an effect (landing-press-versus 2026-12-28_16-24-16, 48.5 s).
        private void ArenaPortals(Rule rule)
        {
            const double SameSpot = 0.3;
            // A portal is what the recorder writes where the game opens one (SpawnPortal.Spawn): its picture, or "hid" where it left that out beside another one. Its sound "Teleport" says
            // nothing: a Chaos Lunge, a Chaos Dash and others sound the same, and one in the frame of the arena's arcana was taken for a portal 7.8 units from it (spells-versus-chaos-guest
            // 2027-01-01_22-59-14, 55.7 s).
            // The host's needs the sound of the arcana within a frame only: that frame can take longer between the two than a frame of the recording may (18 ms: moments-random-versus
            // 2026-12-30_11-42-09, 22.4 s). A portal too many in the host's list hides nothing, as it still has to stand where the guest's does.
            static List<Rec> Of(Recording game, bool isHost) => game.Of("cos").Concat(game.Of("hid")).Where(c => c.F[0] == "SpawnPortal"
                && (game.Of("scene").LastOrDefault(s => s.T <= c.T)?.F[0] ?? "").StartsWith("PvP", StringComparison.Ordinal)
                && (isHost ? game.WithinAFrameOf(game.InOrder("snd"), c.T) : game.OfItsFrame(game.InOrder("snd"), c.T)).Any(s => s.F[0] == "DropSpell")).ToList();
            var host = Of(_host, true);
            var guest = Of(_guest, false);
            foreach (var g in guest.Where(r => Time.Steady(r.T, rule.WithinMs)))
            {
                var there = host.Where(h => h.T <= g.T + rule.WithinMs && g.T <= DueAfterABreak(h.T) + rule.WithinMs).ToList();
                if (there.Any(h => Math.Abs(h.Num(1) - g.Num(1)) <= SameSpot && Math.Abs(h.Num(2) - g.Num(2)) <= SameSpot)) continue;
                Report("cos", g.T, there.Count == 0 ? $"the guest saw a portal for an arcana at {g.F[1]}, {g.F[2]}, on the host there was none"
                    : $"the portal of an arcana stood at {g.F[1]}, {g.F[2]} on the guest, on the host at {there[0].F[1]}, {there[0].F[2]}");
            }
            // And one that the guest does not have at all: the rule of all effects is content with any other portal of that time. One that the guest has elsewhere is told above.
            foreach (var h in Of(_host, false).Where(r => Time.Steady(r.T, rule.WithinMs)))
            {
                bool InTime(Rec g) => h.T <= g.T + rule.WithinMs && g.T <= DueAfterABreak(h.T) + rule.WithinMs;
                if (!_guest.Of("snd").Any(s => s.F[0] == "DropSpell" && InTime(s)) || guest.Any(InTime) || _guest.Of("cos").Concat(_guest.Of("hid")).Any(g => g.F[0] == "SpawnPortal" && InTime(g)
                    && Math.Abs(h.Num(1) - g.Num(1)) <= SameSpot && Math.Abs(h.Num(2) - g.Num(2)) <= SameSpot)) continue;
                Report("cos", h.T, $"the host saw a portal for an arcana at {h.F[1]}, {h.F[2]}, on the guest there was none");
            }
        }
    }
}
