// Diagnostics/StatRecorder.cs: which numbers of wizards and enemies are written to a sync recording.
using System.Linq;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Tests
{
    internal static class StatMemoryTests
    {
        [Test]
        private static void ANumberIsWrittenWhenItChanges()
        {
            var memory = new StatMemory();
            memory.Begin();
            T.Check(memory.Changed("Health.armorStat", 0f), "a number is written when first seen, also 0");
            T.Check(!memory.Changed("sts.Burn", 0f) && !memory.Changed("s.Dash.damage", 0f), "0 of a status or modifier is the same as no record");
            T.Check(memory.Changed("sts.Burn", 2f) && memory.Changed("s.Dash.damage", -0.5f), "first values");
            T.Equal(0, memory.Gone().Count, "all seen");

            memory.Begin();
            T.Check(!memory.Changed("Health.armorStat", 0.001f), "below the two decimals of a recording");
            T.Check(memory.Changed("Health.armorStat", 0.25f), "changed");
            var gone = memory.Gone();
            T.Check(gone.OrderBy(n => n).SequenceEqual(new[] { "s.Dash.damage", "sts.Burn" }), "status and modifier ended: " + string.Join(",", gone));

            memory.Begin();
            T.Check(!memory.Changed("sts.Burn", 0f), "ended once");
            T.Check(memory.Changed("sts.Burn", 2f), "and again");
        }

        // fault-dropout-8s-on-death-rejoin 2026-12-29_15-26-45: a relic takes 0.9 of the push of Wind Slash, whose three strokes push 4, 5 and 7.
        [Test]
        private static void WhatARelicDoesIsReadAtOneLevelWhateverTheLastStroke()
        {
            T.Equal(2, TellingLevel.Of(new System.Collections.Generic.List<float> { 4f, 5f, 7f }), "the strongest stroke");
            T.Equal(1, TellingLevel.Of(new System.Collections.Generic.List<float> { 0f, -8f, 3f }), "one that multiplies shows nothing at 0");
            T.Equal(0, TellingLevel.Of(new System.Collections.Generic.List<int> { 9 }), "the only one");
            T.Equal(1, TellingLevel.Of(new System.Collections.Generic.List<int> { 9, 12, 12 }), "the first of two alike");
            var mixed = new System.Collections.Generic.List<bool> { true, false, true };
            T.Equal(1, TellingLevel.Of(mixed, set: true), "switched on shows where it is off");
            T.Equal(0, TellingLevel.Of(mixed, set: false), "switched off shows where it is on");
            T.Equal(0, TellingLevel.Of(new System.Collections.Generic.List<bool> { true, true }, set: true), "all alike");

            // The level that the last cast left is asked for in one place only: as a record of its own.
            string source = System.IO.File.ReadAllText(System.IO.Path.Combine(SuiteTests.Root()!, "WolMultiplayer/Diagnostics/StatRecorderGame.cs"));
            T.Equal(1, System.Text.RegularExpressions.Regex.Matches(source, @"\bcurrentLevel\b").Count, "uses of currentLevel in the recorder");
        }

        [Test]
        private static void ASignIsWrittenWhenItComesAndWhenItGoes()
        {
            var memory = new StatMemory(allFromNone: true);
            memory.Begin();
            T.Check(!memory.Changed("Charged", 0f), "not there is the same as no record");
            T.Check(memory.Changed("Charged", 1f), "there");
            T.Equal(0, memory.Gone().Count, "still there");
            memory.Begin();
            T.Equal("Charged", string.Join(",", memory.Gone().ToArray()), "gone with what it was on");
            memory.Begin();
            T.Equal(0, memory.Gone().Count, "gone once");
        }

        // Each way to come by a robe: some scenario says so, the gate asks for the host's wizard and a guest's, and a record of it fits its line.
        [Test]
        private static void EveryWayToComeByARobeIsAskedFor()
        {
            string folder = SuiteTests.Root()!;
            string[] Lines(string file) => System.IO.File.ReadAllLines(System.IO.Path.Combine(folder, "coverage/" + file));
            var said = System.IO.Directory.GetFiles(System.IO.Path.Combine(folder, "WolMultiplayer/AutoTest"), "*.cs")
                .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(f), "OutfitWays\\.Worn\\(\\w+, \"(\\w+)\"").Cast<System.Text.RegularExpressions.Match>())
                .Select(m => m.Groups[1].Value).Distinct().ToArray();
            T.Equal(10, said.Length, "ways: " + string.Join(", ", said));
            var wanted = said.SelectMany(w => new[] { "Outfit" + w + "-guest", "Outfit" + w + "-host" }).OrderBy(n => n).ToArray();
            T.Equal(string.Join(", ", wanted), string.Join(", ", Lines("cues.tsv").Where(l => l.StartsWith("Outfit")).Select(l => l.Split('\t')[0]).OrderBy(n => n).ToArray()), "coverage/cues.tsv");
            var shown = Lines("shown-by.tsv").Select(l => l.Split('\t')).Where(p => p[0] == "cue" && p[1].StartsWith("Outfit")).ToList();
            T.Equal(string.Join(", ", wanted), string.Join(", ", shown.Select(p => p[1]).OrderBy(n => n).ToArray()), "coverage/shown-by.tsv");
            foreach (var row in shown)
            {
                string way = row[1].Split('-')[0], pattern = row[4].Substring("way ".Length);
                bool Fits(string wizard) => System.Text.RegularExpressions.Regex.IsMatch(wizard + " " + way + " 5", pattern);
                bool host = row[1].EndsWith("-host");
                T.Check(row[4].StartsWith("way ") && Fits("w0") == host && Fits("w1") != host && Fits("w2") != host, row[1] + ": " + row[4]);
            }
        }

        [Test]
        private static void ABigTextHasTheSameNameInEveryLanguage()
        {
            var german = new System.Collections.Generic.Dictionary<string, string> { ["pvp-ready"] = "Bereit", ["pvp-round"] = "Runde", ["pvp-finalRound"] = "Letzte Runde", ["pvp-fight"] = "Kampf",
                ["pvp-double"] = "Beide", ["pvp-victory"] = "Sieg", ["pvp-winner"] = "gewinnt", ["bossRoom-victory"] = "Sieg", ["bossRoom-comboAnnounce"] = " Treffer",
                ["gameController-stageTitle"] = "Ebene", ["stageTitle-Hub"] = "Platz" };
            string Name(string text) => BigTexts.NameOf(text, key => german.TryGetValue(key, out string? says) ? says : key + " not found");
            foreach (var (text, name) in new[] { ("Bereit", "RoundTitle.ready"), ("Runde 3", "RoundTitle.3"), ("Letzte Runde", "RoundTitle.final"), ("Kampf", "FightTitle"), ("Beide", "VictoryTitle.draw"),
                ("Sieg", "VictoryTitle"), ("Ebene 1-2", "StageTitle.1-2"), ("Platz", "StageTitle.Hub"), ("12 Treffer", "HitCount.12"), ("something else", "StageTitle.other") })
                T.Equal(name, Name(text), text);
            T.Equal("WinnerTitle", Name("Runde 3 gewinnt"), "a player who is called like a text, and is not named");
        }

        [Test]
        private static void WhatRecordingCosts()
        {
            var cost = new RecorderCost(1000000); // 1000 ticks a millisecond
            T.Check(cost.ToString().StartsWith("0 frames, 0.000 ms each"), "nothing yet: " + cost);
            for (int i = 0; i < 9; i++) cost.Turn(100);
            cost.Turn(1100);
            cost.Look(900, 3 * 1024);
            cost.Look(300, -5000); // collected meanwhile
            cost.Between(500);
            T.Equal("10 frames, 0.200 ms each (longest 1.100); of it 2 looks, 0.600 ms each (longest 0.900), 0.120 ms for each frame, 1.5 KB each; "
                + "besides 1 records from the game's own methods, 0.050 ms for each frame", cost.ToString(), "the line in the log");
        }

        [Test]
        private static void TheFlashOfBlowsDoesNotStay()
        {
            var flash = new LastingFlash();
            bool stayed = false;
            // A blow every 50 ms for 3 s, 60 frames a second. Each one's end takes the colour off, whoever put it on.
            var ends = new System.Collections.Generic.List<float>();
            bool on = false;
            float next = 0f;
            for (float now = 0f; now < 3f; now += 1f / 60f)
            {
                if (ends.RemoveAll(e => e <= now) > 0) on = false;
                flash.Seen(on, now);
                stayed |= flash.Stays;
                if (now < next) continue;
                next = now + 0.05f;
                on = true;
                ends.Add(now + 0.1f);
            }
            T.Check(!stayed, "blows");
            flash.Seen(false, 10f);
            flash.Seen(true, 10.1f);
            flash.Seen(true, 10.43f);
            T.Check(!flash.Stays, "one frame that took very long");
            flash.Seen(true, 10.7f);
            T.Check(flash.Stays, "in hiding, or left behind");
            flash.Seen(false, 10.8f);
            T.Check(!flash.Stays, "over");
        }

        // Without a line there the gate never asks for it.
        [Test]
        private static void EverySignAndWarningIsInTheListOfCues()
        {
            string folder = SuiteTests.Root()!, code = System.IO.Path.Combine(folder, "WolMultiplayer/Diagnostics/");
            string signs = System.IO.File.ReadAllText(code + "BodySigns.cs"), texts = System.IO.File.ReadAllText(code + "BigTexts.cs"), hooks = System.IO.File.ReadAllText(code + "RecorderHooks.cs");
            var cues = System.IO.File.ReadAllLines(System.IO.Path.Combine(folder, "coverage/cues.tsv")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
            T.Check(cues.All(c => c.Length == 2 && c[1].Length > 0), "a name and what one sees");
            string Array(string name) => System.Text.RegularExpressions.Regex.Match(signs, name + @" =\s*\{(.*?)\};", System.Text.RegularExpressions.RegexOptions.Singleline).Groups[1].Value;
            string[] Find(string text, string pattern) => System.Text.RegularExpressions.Regex.Matches(text, pattern).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
            var written = Find(signs, "Put\\(write, \"(\\w+)\"").Concat(Find(Array("OfRelics"), @"typeof\((\w+)\)"))
                .Concat(Find(signs, "\"(\\w+)\\.(?:\"|\\{)"))
                .Concat(Find(hooks, @"(?:new\[\] \{ |, |^ *)typeof\((\w+)\)(?=,| \})")).Concat(Find(hooks, "PutOn\\(__instance, __\\d, \"(\\w+)\"")).Concat(Find(hooks, "Warned\\([^\"\n]*\"(\\w+)\""))
                .Concat(Find(System.IO.File.ReadAllText(code + "SyncRecorder.cs"), "EffectShown\\(\\w+, \"(\\w+)\\.\""))
                .Concat(Find(texts, "\"(\\w+Title|HitCount)[\".]"))
                .Concat(Find(hooks, "\\? \"(\\w+Line)\"")).Concat(Find(hooks, @"typeof\((\w+)\), " + NameInSource.Said() + @", postfix: ""GroundWarns""")).Distinct().ToArray();
            T.Check(written.Length >= 45, "found only " + string.Join(", ", written));
            T.Equal("", string.Join(", ", written.Except(cues.Select(c => c[0])).ToArray()), "not in coverage/cues.tsv");
        }

        // A hook whose own method is missing says so only in the game, and then every run fails.
        [Test]
        private static void EveryHookOfTheRecorderHasItsMethod()
        {
            string hooks = System.IO.File.ReadAllText(System.IO.Path.Combine(SuiteTests.Root()!, "WolMultiplayer/Diagnostics/RecorderHooks.cs"));
            var named = System.Text.RegularExpressions.Regex.Matches(hooks, @"\bHook\(typeof\([\w.<>]+\), (?:""\.\w+""|" + NameInSource.Said() + @")((?:, (?:\w+: )?""\w+"")+)\)").Cast<System.Text.RegularExpressions.Match>()
                .SelectMany(m => System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, @"""(\w+)""").Cast<System.Text.RegularExpressions.Match>()).Select(m => m.Groups[1].Value).Distinct().ToArray();
            T.Check(named.Length >= 40, "found only " + named.Length);
            T.Equal("", string.Join(", ", named.Where(n => !System.Text.RegularExpressions.Regex.IsMatch(hooks, @"static \w+\?? " + n + @"\(")).ToArray()), "no such method in RecorderHooks.cs");
        }

        // A laser orb as recorded in boss-sync-last2 2026-12-28_01-28-48: seconds after its attack began, size.
        private static readonly float[] OrbAt = { 0f, 0.07f, 0.13f, 0.18f, 0.26f, 0.33f, 0.4f, 0.45f, 0.53f, 0.6f, 0.71f, 0.75f, 0.76f, 0.83f, 0.9f, 0.98f, 1.06f, 1.13f, 1.24f, 1.33f, 1.43f, 1.51f, 1.56f };
        private static readonly float[] OrbSize = { 1f, 1.12f, 1.23f, 1.25f, 1.13f, 1f, 1.12f, 1.21f, 1.24f, 1.13f, 1.08f, 1.12f, 1.42f, 1.16f, 0.8f, 0.66f, 0.56f, 0.53f, 0.55f, 0.61f, 0.72f, 0.79f, 1f };

        private static float OrbSizeAt(float sec)
        {
            if (sec <= 0f || sec >= OrbAt[OrbAt.Length - 1]) return 1f;
            int i = 1;
            while (OrbAt[i] < sec) i++;
            return OrbSize[i - 1] + (OrbSize[i] - OrbSize[i - 1]) * (sec - OrbAt[i - 1]) / (OrbAt[i] - OrbAt[i - 1]);
        }

        // It lay to the left for one frame of 101 ms, then a blow turned it, and it lay to the right for 70 more (soak-versus-4p 2026-12-29_22-02-09, 518.7 s).
        [Test]
        public static void TheTimeOfAFrameBelongsToTheSideThatWasDrawnInIt()
        {
            var side = new ShownSide();
            side.Look(true); // as the picture begins
            side.Look(false);
            float left = side.LeftSec(0.101f);
            side.Look(false);
            left += side.LeftSec(0.070f);
            T.Check(System.Math.Abs(left - 0.101f) < 0.0001f, "the first frame was to the left: " + left);
            side.Look(true);
            T.Check(side.Left && side.LeftSec(0.05f) == 0f, "it turned only now");
            side.Look(null);
            T.Check(side.Left && side.LeftSec(0.05f) == 0.05f, "out of sight it keeps its side");
        }

        // An earth lancer's picture lies at a quarter from the first update on. That comes in the frame in which the picture begins, or up to two later.
        [Test]
        public static void APictureThatIsPutSomewhereAtOnceBeginsThere()
        {
            const float Long = 0.676f, Frame = 1f / 60f;
            T.Check(PictureStart.IsPut(1, 0f, 0.25f, Long, Frame), "in the next frame");
            T.Check(PictureStart.IsPut(2, 0.02f, 0.25f, Long, Frame), "in the one after it");
            T.Check(!PictureStart.IsPut(3, 0.05f, 0.25f, Long, Frame), "later it is a jump");
            T.Check(PictureStart.Jumps(0f, 0.3f, 0.5f, Frame), "let go after a charge");
            T.Check(!PictureStart.Jumps(0f, 0.04f, 0.5f, Frame) && !PictureStart.Jumps(0f, 0.3f, 0.5f, 0.15f) && !PictureStart.Jumps(0.3f, 0f, 0.5f, Frame), "it only goes on, in a long frame too, or begins again");
            T.Check(!PictureStart.IsPut(1, 0f, Frame / Long, Long, Frame), "it only goes on");
            T.Check(!PictureStart.IsPut(1, 0f, 0.15f / Long, Long, 0.15f), "in a long frame");
            T.Check(!PictureStart.IsPut(1, 0.25f, 0.25f, Long, Frame), "held");
            T.Check(!PictureStart.IsPut(1, 0f, 0.25f, 0f, Frame), "of no length");
            // A flame zone enemy's lies at 0 for a frame or three until it throws again, which puts it to the middle.
            T.Check(PictureStart.IsPut(3, 0f, 0.5f, Long, Frame, 2 * Frame), "it has stood still until then");
            T.Check(!PictureStart.IsPut(4, 0f, 0.5f, Long, Frame, 0.051f), "for longer than a start may be off");
            T.Check(!PictureStart.IsPut(3, 0f, Frame / Long, Long, Frame, 2 * Frame), "it begins to move");
            // A boss's Ready, held at 0 through its wind-up: soak-coop-3p 2026-12-30_08-35-52, 871.4 s, and playthrough-lightning 2026-12-29_20-55-26, 982.9 s.
            T.Check(!PictureStart.IsPut(2, 0f, 0.5f, 1f, 0.082f, 0.138f) && !PictureStart.IsPut(2, 0f, 0.5f, 1f, 0.053f, 0.089f), "held for long, in two long frames");
            T.Check(PictureStart.IsPut(2, 0f, 0.5f, 1f, Frame, Frame) && PictureStart.IsPut(1, 0f, 0.5f, 1f, 0.138f, 0f), "held for one frame, or put on in the first one");
        }

        [Test]
        public static void ASizeCountsOnceItStays()
        {
            var size = new LastingSize();
            size.Seen(1f, false, 10f);
            size.Seen(1f, false, 10.49f);
            T.Equal(0f, size.Value, "not long enough yet");
            size.Seen(1f, false, 10.5f);
            T.Equal(1f, size.Value, "stays");
            foreach (float frame in new[] { 1 / 144f, 1 / 60f, 1 / 20f })
                for (float at = 0f; at < 6f; at += frame)
                {
                    size.Seen(OrbSizeAt(at % 2f), false, 20f + at);
                    T.Equal(1f, size.Value, "an orb that attacks, at " + at);
                }
            // One that is really larger is written down, also if it pulsed there, and so is one that came back wrong.
            size.Seen(2f, false, 40f);
            size.Seen(2.005f, false, 40.5f);
            T.Equal(2.005f, size.Value, "larger");
            size.Seen(0.5f, false, 41f);
            size.Seen(0.5f, false, 41.49f);
            T.Equal(2.005f, size.Value, "smaller, not yet");
            size.Seen(0.5f, false, 41.5f);
            T.Equal(0.5f, size.Value, "smaller");
            // The last step of a movement is small: what stays is where it ended.
            size.Seen(0.992f, false, 42f);
            size.Seen(1f, false, 42.02f);
            size.Seen(1f, false, 42.6f);
            T.Equal(1f, size.Value, "the end of the movement");
            size.Seen(0.5f, false, 43f);
            size.Seen(0.5f, false, 43.5f);
            // A wizard that lies in a pit for a while and then shrinks: the first small step is no size of its own.
            var fallen = new LastingSize();
            for (float at = 0f; at < 2f; at += 0.007f)
            {
                fallen.Seen(at < 1f ? 1f : System.Math.Max(0f, 1f - 1.5f * (at - 1f) * (at - 1f)), false, 60f + at);
                T.Check(at < 0.51f || System.Math.Abs(1f - fallen.Value) < 0.001f, "begins to shrink, at " + at);
            }
            for (float at = 2f; at < 2.6f; at += 0.016f) fallen.Seen(0f, false, 60f + at);
            T.Equal(0f, fallen.Value, "is gone");
            // One that never quite rests is written down too.
            for (float at = 0f; at < 1f; at += 0.016f) fallen.Seen(0.5f + 0.002f * (float)System.Math.Sin(at * 40f), false, 70f + at);
            T.Check(System.Math.Abs(fallen.Value - 0.5f) < 0.01f, "trembles at half its size");
            // Held in the middle by ice, for however long, and in a pause, in which the game's time stands still.
            for (float at = 50f; at < 53f; at += 0.1f) size.Seen(1.3f, true, at);
            size.Seen(1.3f, false, 53f);
            for (int i = 0; i < 100; i++) size.Seen(1.3f, false, 53.4f);
            T.Equal(0.5f, size.Value, "held, then paused");
        }

        // O719: put together once, and the same names as before.
        [Test]
        private static void TheNamesOfAnArcanaAreKept()
        {
            var names = new SkillNames("UseDash");
            T.Check(names.Cooldown == "s.UseDash.cooldown" && names.MaxCharges == "s.UseDash.maxCharges" && names.Level == "s.UseDash.level", "its own numbers");
            T.Check(names.Mod("cooldown") == "s.UseDash.cooldown.mod" && ReferenceEquals(names.Mod("damage"), names.Mod("damage")), "what is done to them");
        }
    }
}
