using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class CompareTests
    {
        internal static long At(double seconds) => Session.T0 + (long)(seconds * 1000);

        private static readonly Dictionary<string, Rule> Default = Rules.Load(); // reading the file takes longer than most tests

        private static Comparer Compare(Session s, long? from = null)
        {
            var host = Recording.Parse(s.HostText(), "host"); // read once for both, as for several guests: no comparison may change a recording
            WithItself(s, host);
            return Read(host, s, from);
        }

        // Recording.Parse reads most numbers by itself: each must be what double.Parse makes of it, to the last bit, and what that refuses is refused.
        [Test]
        private static void ANumberIsReadAsDoubleParseReadsIt()
        {
            var random = new Random(3);
            var all = new List<string> { "0", "-0", "-0.0", "0.1", "-12.50", "007", "999999999999999", "9999999999999999", "0.000000000000001", "0.0000000000000001", "123456789.123456", "1e5", "+1", " 1", "1 ", "",
                "-", ".", "-.5", ".5", "5.", "1.2.3", "--1", "1,5", "NaN", "Infinity", "0x1", "1-" };
            for (int i = 0; i < 20000; i++)
                all.Add(((random.NextDouble() - 0.5) * Math.Pow(10, random.Next(13))).ToString("F" + random.Next(7), CultureInfo.InvariantCulture));
            int plain = 0;
            foreach (string text in all)
            {
                bool any = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value);
                if (!Rec.Plain(text, out double own)) continue; // double.Parse is asked
                plain++;
                if (!any || BitConverter.DoubleToInt64Bits(own) != BitConverter.DoubleToInt64Bits(value)) T.Check(false, $"\"{text}\" is {value:R}, not {own:R}");
            }
            T.Check(plain > 15000, "most are read so: " + plain);
        }

        // One host's recording is compared with several guests', and here with itself too.
        [Test]
        private static void AComparisonChangesNoRecording()
        {
            var s = new Session(150);
            s.Guest.RemoveAll(e => e.T % 7 == 0 && e.Kind != "hdr"); // plenty is missing, so that many rules look for a reason
            Recording host = Recording.Parse(s.HostText(), "host"), guest = Recording.Parse(s.GuestText(), "guest"), other = Recording.Parse(new Session(0, 5).GuestText(), "guest");
            string Kinds(Recording r) => string.Join("|", r.Records.Select(x => x.Kind).Distinct().Select(k => k + ":" + string.Join(",", r.Of(k).Select(x => x.Index)) + ":" + string.Join(",", r.InOrder(k).Select(x => x.Index))
                + ":" + string.Join(",", r.ByKey(k).Select(b => b.Key + "=" + b.Value.Count))));
            string All(Recording r) => string.Join("\n", r.Records.Select(x => x.T + " " + x.Index + " " + x.Kind + " " + x.Key + " " + string.Join(" ", x.F))) + Kinds(r);
            string hosts = All(host), guests = All(guest);
            var first = new Comparer(host, guest, Default);
            new Comparer(host, other, Default);
            var again = new Comparer(host, guest, Default);
            T.Check(hosts == All(host), "the host's recording is as it was");
            T.Check(guests == All(guest), "the guest's recording is as it was");
            string Says(Comparer c) => string.Join("\n", c.Mismatches.Select(m => m.Kind + " " + m.T + " " + c.Sentence(m))) + string.Join(" ", c.Tallies.Select(t => t.Kind + " " + t.Host + " " + t.Guest + " " + t.Mismatches));
            T.Check(first.Mismatches.Count > 3, "something to report: " + first.Mismatches.Count);
            T.Check(Says(first) == Says(again), "the same again");
        }

        private static Comparer Read(Recording host, Session s, long? from = null) => new Comparer(host, Recording.Parse(s.GuestText(), "guest"), Default, from);

        // The first few sessions of every test: each screen compared with itself. A rule that takes something from one side without a look at the other makes
        // a difference where there is none (versus-match-air 2026-12-28_15-48-07, 122.8 s: a run that both screens showed). Not with what only one of the two
        // games can say, that it took something back, and not what is said of each game alone.
        private const int MostWithItself = 4;

        private static void WithItself(Session s, Recording hosts)
        {
            if (T.WithItselfDone++ >= MostWithItself) return;
            if (s.Guest.Exists(e => e.Kind == "wipe")) return; // only a guest takes a picture back
            foreach (bool host in new[] { true, false })
            {
                var mirrored = s.Mirrored(host);
                if (mirrored.Host.Exists(e => e.Kind is "back" or "gone" or "xtra" or "hush")) continue;
                var c = Read(host && mirrored.Scenario == s.Scenario ? hosts : Recording.Parse(mirrored.HostText(), "host"), mirrored);
                var wrong = c.Mismatches.FindAll(m => m.Kind != "feel");
                T.Check(wrong.Count == 0, $"the {(host ? "host" : "guest")} with itself: " + string.Join(" | ", wrong.Take(5).Select(m => m.Kind + " " + c.Sentence(m))));
            }
        }

        private static void Clean(Session s, string what, long? from = null) => Clean(Compare(s, from), what);

        private static void Clean(Comparer c, string what)
        {
            T.Check(c.Mismatches.Count == 0, $"{what}: {c.Mismatches.Count} false alarm(s): "
                + string.Join(" | ", c.Mismatches.Take(5).Select(m => m.Kind + " " + c.Sentence(m))));
        }

        // Changes one thing on the guest's side; the first mismatch must be of this kind and say this.
        private static void Caught(string kind, Action<List<Ev>> change, params string[] says)
        {
            foreach (int jitter in new[] { 0, 150 })
            {
                var s = new Session(jitter) { GuestClockOffset = -3_600_000 };
                change(s.Guest);
                var c = Compare(s);
                if (c.Mismatches.Count == 0) { T.Check(false, $"{kind} (jitter {jitter}): not caught"); continue; }
                string text = c.Sentence(c.Mismatches[0]);
                if (jitter == 0) T.Notes.Add($"{kind}: {text}");
                T.Check(c.Mismatches[0].Kind == kind, $"jitter {jitter}: expected {kind}, got {c.Mismatches[0].Kind}: {text}");
                foreach (string part in says) T.Check(text.Contains(part), $"jitter {jitter}: \"{part}\" is not in: {text}");
            }
        }

        private static Ev Find(List<Ev> list, string kind, string key, double after, string? first = null) =>
            list.Where(e => e.Kind == kind && e.Key == key && e.T >= At(after) && (first == null || e.F[0] == first))
                .OrderBy(e => e.T).First();

        private static Ev New(double t, string kind, string key, params string[] f) =>
            new Ev { T = At(t), Kind = kind, Key = key, F = f };

        private static void Slow(List<Ev> list, double from, double to, string ms)
        {
            foreach (var e in list.Where(e => e.Kind == "feel" && e.T >= At(from) && e.T < At(to))) e.F = new[] { "frameMs", ms };
        }

        // Which way the wizards look.
        [Test]
        private static void ALookTheOtherWayIsCaughtWhenItLasts()
        {
            static void Turn(List<Ev> guest, string slot, double from, double to)
            {
                foreach (var e in guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(from) && e.T <= At(to))) e.F[4] = "3";
            }
            Caught("wiz", guest => Turn(guest, "0", 45, 46), "slot 0", "looking left (Run)", "the host right (Run)");
            Caught("wiz", guest => Turn(guest, "1", 45, 46.5), "slot 1", "looking left");
            var s = new Session(0);
            Turn(s.Guest, "0", 45, 45.2);
            Turn(s.Guest, "1", 50, 50.2);
            Clean(s, "as long as news takes");
            // The host's turned too, a quarter of a second earlier.
            s = new Session(0);
            Turn(s.Host, "0", 45, 46);
            Turn(s.Guest, "0", 45.25, 46.25);
            Clean(s, "the same turn a little later");
        }

        // moments-versus 2026-12-28_13-28-24, 79.7 s: turned round by every blow of a whirl, and sampled by turns.
        [Test]
        private static void ALookThatTheHostsPicturesTellIsNoOther()
        {
            foreach (var (what, clip, left, every, clean) in new[]
            {
                ("turned by every blow", "HurtRight", "1", 0.1, true), ("pictures to the same side as the samples", "HurtRight", "0", 0.1, false),
                ("other pictures", "RunRight", "1", 0.1, false), ("only once", "HurtRight", "1", 5.0, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= At(45) && e.T <= At(46.5))) e.F = e.F.Take(5).Append("HurtRight").ToArray();
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= At(45) && e.T <= At(46.5))) e.F[4] = "3";
                for (double at = 45; at < 46.6; at += every) s.Host.Add(New(at, "pic", "w0", clip, "0.00", "0.13", "33", "50", left, "250"));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("looking")) != clean, $"{what}: clean should be {clean}");
            }
        }

        // The own wizard turns ahead of the host's, by up to a round trip.
        [Test]
        private static void TheOwnWizardMayLookAnotherWayForARoundTripLonger()
        {
            foreach (var (slot, clean) in new[] { ("1", true), ("0", false) })
            {
                var s = new Session(0);
                s.SlowerMs = 300; // counted as LongestTripMs, 250
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(45) && e.T <= At(45.45))) e.F[4] = "3";
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("looking")) != clean, $"slot {slot}: clean should be {clean}");
            }
        }

        [Test]
        private static void ALongFrameMayHoldALookBack()
        {
            foreach (var (frame, clean) in new[] { (400, true), (0, false) })
            {
                var s = new Session(0);
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= At(45) && e.T <= At(45.5))) e.F[4] = "3";
                if (frame > 0) s.Guest.Add(New(45.2, "feel", "-", "hitchMs", frame.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("looking")) != clean, $"frame of {frame} ms: clean should be {clean}");
            }
        }

        // Of enemies only runs from now on know it, and it is counted for the present.
        [Test]
        private static void EnemiesThatLookAnotherWayAreCounted()
        {
            var s = new Session(0);
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "ene")) e.F = e.F.Append("1").ToArray();
            T.Check(Compare(s).EnemiesFacingApart.Count == 0, "all the same");
            foreach (var e in s.Guest.Where(e => e.Kind == "ene" && e.Key == "3" && e.T >= At(38) && e.T <= At(39))) e.F[4] = "0";
            var c = Compare(s);
            Clean(c, "counted only");
            T.Check(c.EnemiesFacingApart.Count == 1 && c.EnemiesFacingApart.Values.First().Times == 1, "one enemy, once");
            T.Check(Compare(new Session(0)).EnemiesFacingApart.Count == 0, "recordings without it");
        }

        private static void Shows(List<Ev> screen, string slot, double from, double to, string clip, string? state = null)
        {
            foreach (var e in screen.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(from) && e.T <= At(to)))
            {
                if (e.F.Length == 5) e.F = e.F.Append("").ToArray();
                e.F[5] = clip;
                if (state != null) e.F[3] = state;
            }
        }

        private static Session WithPictures()
        {
            var s = new Session(0);
            foreach (var screen in new[] { s.Host, s.Guest })
                foreach (string slot in new[] { "0", "1" }) Shows(screen, slot, 0, 200, "RunRight");
            return s;
        }

        [Test]
        private static void AnotherPictureInTheSameStateIsAMismatch()
        {
            Clean(WithPictures(), "the same");
            var s = WithPictures();
            Shows(s.Guest, "0", 45, 46, "RunUp");
            Shows(s.Guest, "0", 50, 50.2, "IdleRight");
            Shows(s.Guest, "0", 52, 52.2, "");
            Clean(s, "another side, no longer than news takes, or no picture for a moment");
            s = WithPictures();
            Shows(s.Guest, "0", 52, 53, "");
            T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("shows the picture -")), "no picture for a second"); // a recording has "-" there, and nobody saw that wizard

            foreach (var (slot, to, caught) in new[] { ("0", 45.25, false), ("0", 45.45, true), ("1", 45.25, false), ("1", 45.7, true) })
            {
                s = WithPictures();
                Shows(s.Guest, slot, 45, to, "BackhandRight");
                var c = Compare(s);
                T.Check((c.Mismatches.Count == 1) == caught, $"slot {slot} until {to}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
                if (caught) T.Check(c.Mismatches[0].Kind == "wiz" && c.Sentence(c.Mismatches[0]).Contains($"slot {slot}: guest shows the picture Backhand for")
                                    && c.Mismatches[0].Text.EndsWith("the host Run (both Run)"), c.Sentence(c.Mismatches[0]));
            }
        }

        // landing-cut-versus 2026-12-31_20-28-22, 25.2 s: the test held the guest's copy in its fall.
        [Test]
        private static void ThePictureOfACastThatATestHoldsIsNotJudged()
        {
            foreach (var (slot, from, to, clean) in new[] { ("0", 44.9, 46.5, true), ("0", 45.2, 46.5, false), ("0", 44.9, 45.2, false), ("1", 44.9, 46.5, false), ("", 0.0, 0.0, false) })
            {
                var s = WithPictures();
                Shows(s.Guest, "0", 45, 45.7, "BackhandRight");
                if (slot != "") s.Guest.Add(New(from, "apart", "cast", slot, "1"));
                if (slot != "") s.Guest.Add(New(to, "apart", "cast", slot, "0"));
                var c = Compare(s);
                T.Check((c.Mismatches.Count == 0) == clean, $"slot {slot} held from {from} to {to}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // The host's wizard is in another state all along: that is a mismatch of the states, not one more of the picture.
        [Test]
        private static void ThePictureOfAnotherStateIsCounted()
        {
            var s = WithPictures();
            Shows(s.Guest, "0", 45, 46, "GetRight", "Paused");
            var c = Compare(s);
            Clean(c, "counted only");
            T.Check(c.OtherPictures.Count == 1 && c.OtherPictures["wizard: guest Get (Paused), host Run (Run)"].Times == 1, string.Join(" | ", c.OtherPictures));
            // Once the host's comes to that state too, its picture counts.
            Shows(s.Host, "0", 45, 46, "RunRight", "Paused");
            c = Compare(s);
            T.Check(c.OtherPictures.Count == 0 && c.Mismatches.Count == 1 && c.Mismatches[0].Text.EndsWith("the host Run (both Paused)"), "in the same state");
        }

        [Test]
        private static void AnEnemysPictureIsJudgedToo()
        {
            var s = new Session(0);
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "ene")) e.F = e.F.Concat(new[] { "1", "HurtRight" }).ToArray();
            Clean(s, "the same");
            foreach (var e in s.Guest.Where(e => e.Kind == "ene" && e.Key == "3" && e.T >= At(38) && e.T <= At(39))) e.F[5] = "ThrowRight";
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Kind == "ene" && c.Mismatches[0].Text.Contains("guest shows the picture Throw"), string.Join(" | ", c.Mismatches.Select(c.Sentence)));
        }

        // How far and how fast. The limits here are those of the test.
        private static Comparer ComparePictures(Session s, Action<Rule>? limit = null)
        {
            var rules = Rules.Load();
            limit?.Invoke(rules["pic"]);
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
        }

        private static Ev OnePicture(Session s) => s.Guest.First(e => e.Kind == "pic" && e.Key == "w0" && e.T >= At(45));

        private static void PictureLimit(string what, Action<Rule> limit, Action<Session> within, Action<Session> beyond, string says)
        {
            var s = new Session(0);
            within(s);
            Clean(ComparePictures(s, limit), what + ", within");
            s = new Session(0);
            beyond(s);
            var c = ComparePictures(s, limit);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Kind == "pic" && c.Mismatches[0].Text.Contains(says),
                $"{what}, beyond: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            Clean(ComparePictures(s, r => (r.BeginMs, r.StartMs, r.SpeedPercent, r.JudgeAgain, r.JudgeHelpers) = (0, 0, 0, false, false)), what + ", measured only");
        }

        [Test]
        private static void PicturesThatBeginLate() => PictureLimit("begun after the state", r => r.BeginMs = 60,
            s => OnePicture(s).F[4] = "330", // 60 ms later
            s => OnePicture(s).F[4] = "300", "the picture Forehand began");

        [Test]
        private static void PicturesThatBeginElsewhere() => PictureLimit("start", r => r.StartMs = 90,
            s => { var p = OnePicture(s); (p.F[1], p.F[2]) = ("0.20", "1.15"); }, // the whole is 390 / 0.95 ms long
            s => { var p = OnePicture(s); (p.F[1], p.F[2]) = ("0.25", "1.20"); }, "began at 0.25 of its length on the guest, at 0.00 on the host, 103 ms apart");

        // A big ghoul strikes out of its wind-up: the game plays the same picture from 0.55, which one screen saw as another one and the other not.
        [Test]
        private static void ABigGhoulStrikesOutOfItsWindUp()
        {
            Clean(ComparePictures(Struck("GhoulLarge", 0.33, "0.55")), "its strike");
            T.Check(ComparePictures(Struck("Archer", 0.33, "0.55")).Mismatches.Any(m => m.Text.Contains("began at 0.33 of its length on the guest, at 0.55 on the host")), "another enemy");
            T.Check(ComparePictures(Struck("GhoulLarge", 0.33, "0.50")).Mismatches.Any(m => m.Text.Contains("at 0.50 on the host")), "from another place");
            T.Check(ComparePictures(Struck("GhoulLarge", 0.33, "0.55", "Idle")).Mismatches.Any(m => m.Text.Contains("at 0.55 on the host")), "without a wind-up before it");

            static Session Struck(string who, double guestFrom, string hostFrom, string before = "AttackRight1")
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(50, "esp", "900", who, "1.00", "2.00"));
                    screen.Add(New(50, "est", "900", "Attack"));
                    if (screen == s.Guest) screen.Add(New(51.4, "pic", "e900", "AttackRight1", Session.N(guestFrom), "0.93", "300", "300"));
                    else
                    {
                        screen.Add(New(51.08, "pic", "e900", before, "0.33", "0.59", "130", "130"));
                        screen.Add(New(51.28, "pic", "e900", "AttackRight1", hostFrom, "0.95", "200", "200"));
                    }
                    screen.Add(New(52, "edie", "900"));
                }
                return s;
            }
        }

        // swap-press-versus 2026-12-28_16-45-56, 43.9 s: the landing of a Wind Slam, set back by a hair on the guest's screen and by less on the host's.
        [Test]
        private static void APictureThatIsHeldWhereItWasBeganWithItsFirstPiece()
        {
            foreach (var (what, from, to, second, wholeFrom, whole, clean, longFrame) in new[]
            {
                ("as recorded", "0.30", "0.63", "0.60", "0.30", 458, true, 0), ("set back further", "0.30", "0.90", "0.60", "0.30", 458, false, 0),
                ("set on", "0.30", "0.50", "0.60", "0.30", 458, false, 0), ("the other began elsewhere", "0.10", "0.63", "0.60", "0.30", 458, false, 0),
                ("the other was shorter", "0.30", "0.63", "0.60", "0.30", 300, false, 0),
                // swap-press 2026-12-28_19-33-57, 37.2 s: a long frame took away the time for which the picture is held.
                ("shorter by a long frame", "0.30", "0.63", "0.60", "0.30", 357, true, 75), ("shorter by more than the long frame", "0.30", "0.63", "0.60", "0.30", 300, false, 75),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = new Session();
                    foreach (var screen in new[] { s.Host, s.Guest })
                    {
                        bool two = screen == s.Host == onHost;
                        double end = two ? 50 : 50.15; // where the whole one is as late as the second piece
                        screen.Add(New(end - 0.55, "wst", "1", "UseWindSlam", "UseWindSlam"));
                        screen.Add(New(two ? end - 0.48 : end - 0.475, "pic", "w1", "FallRight", "1.00", "2.98", "99", "115", "0", "50"));
                        if (two) screen.Add(New(end - 0.298, "pic", "w1", "GroundSlamDown", from, to, "165", "182", "0", "500"));
                        screen.Add(two ? New(end, "pic", "w1", "GroundSlamDown", second, "1.03", "282", "298", "0", "500")
                            : New(end, "pic", "w1", "GroundSlamDown", wholeFrom, "1.03", whole.ToString(), "475", "0", "500"));
                        if (longFrame > 0 && !two) screen.Add(New(end - 0.13, "feel", "-", "hitchMs", longFrame.ToString()));
                        screen.Add(New(end, "wst", "1", "Idle", "-"));
                    }
                    foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                    var told = ComparePictures(s, r => r.StartMs = 50).Mismatches.FindAll(m => m.Text.Contains("of its length"));
                    T.Check(told.Count == 0 == clean, $"{what}, in two on the {(onHost ? "host" : "guest")}: should be {(clean ? "fine" : "told")}: {told.FirstOrDefault()?.Text}");
                }
        }

        // floor-places 2026-12-28_19-35-42, 123.3 s.
        [Test]
        private static void AWalkThatBeganOutOfSightIsAsFarOnAsItsState()
        {
            foreach (var (what, seen, from, clean) in new[] { ("as recorded", "-", "0.90", true), ("in sight", "Idle", "0.90", false), ("further on than its state is old", "-", "0.40", false) })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool host = screen == s.Host;
                    screen.Add(New(40, "esp", "900", "Pinata", "1.00", "2.00"));
                    screen.Add(New(host ? 49.997 : 50.134, "est", "900", "Roam"));
                    screen.Add(New(50.1, "ene", "900", "1.00", "2.00", "365", "Roam", "3", seen));
                    screen.Add(New(51.175, "pic", "e900", "Move", host ? from : "0.00", "6.36", "1010", "1025", "1.00", "167"));
                    screen.Add(New(53, "edie", "900"));
                }
                bool told = ComparePictures(s, r => r.StartMs = 50).Mismatches.Any(m => m.Text.Contains("the picture Move began at"));
                T.Check(told != clean, $"{what}: should be {(clean ? "fine" : "told")}");
            }
        }

        // fault-dropout-8s-on-death-rejoin 2026-12-28_02-26-48, 39.0 s: 232 and 99 ms on the host, 331 on the guest.
        [Test]
        private static void TheTwistersStrokeInTwoPiecesLastsAsLongAsBoth()
        {
            foreach (var (what, who, state, before, whole, clean) in new[]
            {
                ("both together", "AirBoss", "AirBossTwisterSlide", "FlyingForehand", 331, true), ("longer than both", "AirBoss", "AirBossTwisterSlide", "FlyingForehand", 540, false),
                ("another attack", "AirBoss", "AirBossDash", "FlyingForehand", 331, false), ("another enemy", "Archer", "AirBossTwisterSlide", "FlyingForehand", 331, false),
                ("one piece", "AirBoss", "AirBossTwisterSlide", "Idle", 331, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    double late = screen == s.Host ? 0 : 0.35, began = 51.6 + late - whole / 1000.0; // the guest shows it a little later, so it meets the second piece
                    screen.Add(New(50, "esp", "900", who, "1.00", "2.00"));
                    screen.Add(New(screen == s.Host ? 51.2 : began, "est", "900", state));
                    if (screen == s.Host) screen.Add(New(51.5, "pic", "e900", before, "0.00", "0.34", "232", "232"));
                    screen.Add(screen == s.Host ? New(51.6, "pic", "e900", "FlyingForehand", "0.00", "0.62", "99", "99") : New(51.6 + late, "pic", "e900", "FlyingForehand", "0.00", "0.62", whole.ToString(), whole.ToString()));
                    screen.Add(New(51.83 + late, "pic", "e900", "FlyingBackhandAlt", "0.00", "0.62", "232", "232"));
                    screen.Add(New(53, "edie", "900"));
                }
                bool told = ComparePictures(s, r => (r.LastsMs, r.WithinMs) = (200, 600)).Mismatches.Any(m => m.Text.Contains("the picture FlyingForehand lasted"));
                T.Check(told != clean, $"{what}: should be {(clean ? "fine" : "told")}");
            }
        }

        // ground-aims 2026-12-30_06-26-33, 156.3 s: 473 ms on the guest and 231 on the host, with a guest's frame of 199 ms in it.
        [Test]
        private static void APictureMayStandForAsLongAsOneLongFrame()
        {
            foreach (var (what, ms, frame, frameAt, onHost, clean) in new[]
            {
                ("as recorded", 473, 199, 51.5, false, true), ("no long frame", 473, 0, 51.5, false, false), ("longer than the frame explains", 640, 199, 51.5, false, false),
                ("the frame was before it", 473, 199, 51.0, false, false), ("the frame was the host's", 473, 199, 51.5, true, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    int its = screen == s.Host ? 231 : ms;
                    screen.Add(New(50, "esp", "900", "ThunderRogue", "1.00", "2.00"));
                    screen.Add(New(51.0, "est", "900", "ThunderRogueThunderDrop"));
                    screen.Add(New(51.3, "pic", "e900", "RunRight", "0.00", "0.44", "300", "300", "0.00", "683"));
                    screen.Add(New(51.3 + its / 1000.0, "pic", "e900", "Stealth", "0.00", "1.73", its.ToString(), its.ToString(), "0.00", "133"));
                    screen.Add(New(52.0 + its / 1000.0, "pic", "e900", "Crouch", "0.00", "1.40", "700", "700", "0.00", "500"));
                    screen.Add(New(54, "edie", "900"));
                }
                if (frame > 0) (onHost ? s.Host : s.Guest).Add(New(frameAt + 0.05, "feel", "-", "hitchMs", frame.ToString()));
                foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
                var told = ComparePictures(s, r => (r.LastsMs, r.WithinMs) = (200, 600)).Mismatches.Where(m => m.Text.Contains("the picture Stealth lasted")).ToList();
                T.Check(told.Count == 0 == clean, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // own-kicks 2026-12-30_00-07-29, 18.9 s: the shot met the second piece at 0.50 on the host, and on the guest the stroke had just begun anew.
        [Test]
        private static void TheTwistersStrokeInTwoPiecesOnBothMayBeginElsewhere()
        {
            foreach (var (what, who, state, clip, firstFrom, from, first, second, clean) in new[]
            {
                ("as recorded", "AirBoss", "AirBossTwisterSlide", "FlyingForehand", "0.00", "0.50", 232, 99, true), ("longer than the guest's", "AirBoss", "AirBossTwisterSlide", "FlyingForehand", "0.00", "0.50", 232, 199, false),
                ("another attack", "AirBoss", "AirBossDash", "FlyingForehand", "0.00", "0.50", 232, 99, false), ("another enemy", "Archer", "AirBossTwisterSlide", "FlyingForehand", "0.00", "0.50", 232, 99, false),
                ("another picture", "AirBoss", "AirBossTwisterSlide", "FlyingBackhand", "0.00", "0.50", 232, 99, false), ("set on elsewhere", "AirBoss", "AirBossTwisterSlide", "FlyingForehand", "0.00", "0.80", 232, 99, false),
                ("the first one begun elsewhere", "AirBoss", "AirBossTwisterSlide", "FlyingForehand", "0.20", "0.50", 232, 99, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool hosts = screen == s.Host;
                    int one = hosts ? first : 182, two = hosts ? second : 149;
                    screen.Add(New(50, "esp", "900", who, "1.00", "2.00"));
                    screen.Add(New(51.2, "est", "900", state));
                    screen.Add(New(51.25 + one / 1000.0, "pic", "e900", clip, hosts ? firstFrom : "0.00", "0.34", one.ToString(), one.ToString(), "0.00", "683"));
                    screen.Add(New(51.25 + (one + two) / 1000.0, "pic", "e900", clip, hosts ? from : "0.00", "0.62", two.ToString(), two.ToString(), "0.00", "683"));
                    screen.Add(New(51.25 + (one + two + 232) / 1000.0, "pic", "e900", "FlyingBackhandAlt", "0.00", "0.62", "232", "232", "0.00", "683"));
                    screen.Add(New(53, "edie", "900"));
                }
                var c = ComparePictures(s, r => (r.StartMs, r.WithinMs) = (50, 600));
                bool told = c.Mismatches.Any(m => m.Text.Contains("the picture " + clip + " began at")), excused = c.Excused.Any(e => e.Rule == "BothSetBackByTheTwister");
                T.Check(told != clean && excused == clean, $"{what}: should be {(clean ? "fine" : "told")}, excused {excused}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // boss-sync-last2 2026-12-28_12-54-20, 12.6 s: 249 and 216 ms on the host, where the picture of a single drawing seemed to go back, 464 on the guest.
        [Test]
        private static void TheDashAlongTheDragonLineInTwoPiecesLastsAsLongAsBoth()
        {
            foreach (var (what, who, state, clip, whole, clean) in new[]
            {
                ("as recorded", "FinalBoss", "FireBossDragonLine", "DashRight", 464, true), ("the fire boss", "FireBoss", "FireBossDragonLine", "DashRight", 464, true),
                ("longer than both", "FinalBoss", "FireBossDragonLine", "DashRight", 680, false), ("another attack", "FinalBoss", "FireBossFireDash", "DashRight", 464, false),
                ("another enemy", "Archer", "FireBossDragonLine", "DashRight", 464, false), ("another picture", "FinalBoss", "FireBossDragonLine", "RunRight", 464, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    int ms = screen == s.Host ? 465 : whole;
                    double end = (screen == s.Host ? 51.251 : 51.441) + ms / 1000.0; // the guest shows it as much later as recorded, so it meets the second piece
                    screen.Add(New(50, "esp", "900", who, "1.00", "2.00"));
                    screen.Add(New(end - ms / 1000.0, "est", "900", state));
                    if (screen == s.Host) screen.Add(New(51.5, "pic", "e900", clip, "0.00", "1.04", "249", "249", "0.00", "17"));
                    screen.Add(screen == s.Host ? New(51.716, "pic", "e900", clip, "1.00", "1.00", "216", "216", "0.00", "17") : New(end, "pic", "e900", clip, "0.00", "1.00", whole.ToString(), whole.ToString(), "0.00", "17"));
                    screen.Add(New(end + 0.43, "pic", "e900", "SlideRight", "0.00", "0.86", "430", "430", "0.00", "500"));
                    screen.Add(New(53, "edie", "900"));
                }
                var told = ComparePictures(s, r => (r.LastsMs, r.WithinMs) = (200, 600)).Mismatches.Where(m => m.Text.Contains(" lasted ")).ToList();
                T.Check(told.Count > 0 != clean, $"{what}: should be {(clean ? "fine" : "told")}");
            }
        }

        // attack-meets-2 2026-12-31_04-12-23, 231.1 s: the test lets the host's fire boss dash 0.4 s longer and the guest's 0.2 s late.
        [Test]
        private static void TheDashThatTheTestSetsApartIsJudgedWithoutThat()
        {
            const string Said = "the fire boss dashes late and slides early";
            foreach (var (what, who, state, word, hosts, guests, lines, clean) in new[]
            {
                ("as recorded", "FireBoss", "FireBossDragonLine", Said, 1156, 944, 1, true), ("the run before", "FireBoss", "FireBossDragonLine", Said, 1147, 926, 1, true),
                ("the guest's shorter still", "FireBoss", "FireBossDragonLine", Said, 1156, 900, 1, false), ("the guest's longer", "FireBoss", "FireBossDragonLine", Said, 944, 1156, 1, false),
                ("the test said nothing", "FireBoss", "FireBossDragonLine", "", 1156, 944, 1, false), ("it said something else", "FireBoss", "FireBossDragonLine", "somebody is out of reach", 1156, 944, 1, false),
                ("the second line after the word", "FireBoss", "FireBossDragonLine", Said, 1156, 944, 2, false), ("another attack", "FireBoss", "FireBossFireDash", Said, 1156, 944, 1, false),
                ("another boss", "FinalBoss", "FireBossDragonLine", Said, 1156, 944, 1, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    int ms = screen == s.Host ? hosts : guests;
                    double begins = screen == s.Host ? 51.62 : 51.65, end = begins + ms / 1000.0;
                    screen.Add(New(50, "esp", "900", who, "1.00", "2.00"));
                    if (screen == s.Guest && word != "") screen.Add(New(50.1, "apart", "step", "1", "1", word));
                    if (lines == 2)
                    {
                        screen.Add(New(50.5, "est", "900", state));
                        screen.Add(New(51, "est", "900", "Idle"));
                    }
                    screen.Add(New(begins, "est", "900", state));
                    screen.Add(New(end, "pic", "e900", "DashDown", "0.00", "1.00", ms.ToString(), ms.ToString(), "0.00", "500"));
                    screen.Add(New(end + 0.43, "pic", "e900", "SlideDown", "0.00", "0.86", "430", "430", "0.00", "500"));
                    screen.Add(New(54, "edie", "900"));
                }
                var c = ComparePictures(s, r => (r.LastsMs, r.WithinMs) = (200, 600));
                bool told = c.Mismatches.Any(m => m.Text.Contains(" lasted ")), excused = c.Excused.Any(e => e.Rule == "DashesApartByTheTest");
                T.Check(told != clean && excused == clean, $"{what}: should be {(clean ? "fine" : "told")}, excused {excused}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // fault-jitter-50-versus 2026-12-28, 80.9 s: the guest's copy struck with the wrong hand for 82 ms, then the player's word came and turned it round.
        [Test]
        private static void AStrokeThatIsTurnedRoundIsJudgedByItsBeginning()
        {
            foreach (var (what, other, from, to, ms, second, clean) in new[]
            {
                ("turned round", "ForehandDown", "0.10", "0.23", 80, "0.23", true), ("began elsewhere", "ForehandDown", "0.00", "0.23", 80, "0.23", false),
                ("after long", "ForehandDown", "0.10", "0.23", 200, "0.23", false), ("goes on elsewhere", "ForehandDown", "0.10", "0.23", 80, "0.30", false),
                ("no stroke", "RunDown", "0.10", "0.23", 80, "0.23", false),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = new Session(0);
                    foreach (var screen in new[] { s.Host, s.Guest })
                    {
                        bool turned = screen == (onHost ? s.Host : s.Guest);
                        if (turned) screen.Add(New(51.16, "pic", "w2", other, from, to, ms.ToString(), ms.ToString()));
                        // Longer on the other screen, so that the length of the picture is known.
                        screen.Add(turned ? New(51.3, "pic", "w2", "BackhandDown", second, "0.43", "140", "140") : New(51.52, "pic", "w2", "BackhandDown", "0.10", "0.70", "420", "420"));
                    }
                    bool told = ComparePictures(s, r => r.StartMs = 50).Mismatches.Any(m => m.Text.Contains("the picture Backhand began at"));
                    T.Check(told != clean, $"{what}, {(onHost ? "host" : "guest")}: should be {(clean ? "fine" : "told")}");
                }
        }

        // The same run, 82.4 s: the host turned Backhand into Forehand after a frame and the blow came before its second stroke; the guest showed Forehand and then that one.
        [Test]
        private static void TheShortPartWithTheWrongHandIsNotTheSecondStroke()
        {
            foreach (string begins in new[] { "0.10", "0.25" })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.Add(New(46, "pic", "w2", "BackhandRight", "0.10", "0.90", "400", "400")); // how long it is
                s.Host.Add(New(51.02, "pic", "w2", "BackhandRight", "0.10", "0.13", "17", "17"));
                s.Host.Add(New(51.12, "pic", "w2", "ForehandRight", "0.13", "0.33", "100", "100"));
                s.Guest.Add(New(51.22, "pic", "w2", "ForehandRight", begins, "0.53", "215", "215"));
                s.Guest.Add(New(51.29, "pic", "w2", "BackhandRight", "0.30", "0.46", "80", "80"));
                bool told = ComparePictures(s, r => r.StartMs = 50).Mismatches.Any(m => m.Text.Contains("the picture Backhand began at"));
                T.Check(told == (begins != "0.10"), $"the guest's from {begins}: told {told}");
            }
        }

        // relics-15 2026-12-28, 17.9 s: the guest's own wizard stood 0.08 further on than the host's, over the edge of a pit.
        [Test]
        private static void APuffOverAPitWhereOnlyOneOfTheTwoStandsIsNotJudged()
        {
            foreach (var (what, name, here, there, puff, clean) in new[]
            {
                ("at the edge", "AirWalkEmitter", "-6.01", "-5.93", "-6.50", true), ("on the same tile", "AirWalkEmitter", "-6.21", "-6.13", "-6.50", false),
                ("further apart", "AirWalkEmitter", "-6.11", "-5.93", "-6.50", false), ("another effect", "Glitter", "-6.01", "-5.93", "-6.50", false),
                ("somewhere else", "AirWalkEmitter", "-6.01", "-5.93", "-9.50", false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1");
                    foreach (double t in new[] { 49.9, 50, 50.1 }) screen.Add(New(t, "wiz", "1", "0.00", screen == s.Host ? there : here, "500", "Idle", "2"));
                }
                s.Guest.Add(New(50, "cos", "900", name, "-0.50", puff));
                bool told = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains(name));
                T.Check(told != clean, $"{what}: should be {(clean ? "fine" : "told")}");
            }
        }

        // step-ways-versus 2026-12-31_11-02-30: the host closed the book in its own room, 5 s before the guest came to it out of its own.
        [Test]
        private static void WhatPassesIsJudgedFromTheMomentOnThatBothAreInOneRoom()
        {
            foreach (var (what, at, together, told) in new[]
            {
                ("before the guest is there", 15.0, 20.0, false), ("the portal it comes out of", 19.9, 20.0, true), ("after it came", 22.0, 20.0, true), ("the guest is there already", 15.0, 10.0, true),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T < At(together));
                s.Host.Add(New(at, "cos", "900", "SpawnPortal", "1.00", "2.00"));
                bool said = Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("SpawnPortal"));
                T.Check(said == told, $"{what}: should be {(told ? "told" : "left out")}");
            }
        }

        // room-npcs: the host refuses the deal that the guest's banker is already glad about.
        [Test]
        private static void TheSignOfADealThatTheTestHasRefusedIsNotJudged()
        {
            foreach (var (what, slot, sign, said, left) in new[]
            {
                ("announced", "1", "AwwYis", 50.05, 0), ("not announced", "1", "AwwYis", 0.0, 1), ("another sign", "1", "SparkleAura", 50.05, 1),
                ("another guest", "2", "AwwYis", 50.05, 1), ("long after", "1", "AwwYis", 52.0, 1), ("before", "1", "AwwYis", 49.8, 1),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "cos", "900", "AwwYis", "1.00", "2.00"));
                if (said > 0) s.Host.Add(New(said, "apart", "trade", slot, "1", sign));
                var c = Compare(s);
                T.Check(c.Mismatches.Count(m => m.Text.Contains("AwwYis")) == left && c.HeldBackByTheTest.Count == 1 - left, $"{what}: {c.Mismatches.Count} judged instead of {left}");
                T.Check(c.Excused.Any(e => e.Rule == "RefusedDealOfTheTest" && e.Times == 1) == (left == 0), $"{what}: counted if left out, and only then");
            }
        }

        [Test]
        private static void TheHealthOfADealThatTheTestHasRefusedIsNotJudged()
        {
            foreach (var (what, slot, said, back, left) in new[]
            {
                ("announced", "1", 50.05, 50.3, 0), ("not announced", "1", 0.0, 50.3, 1), ("another guest", "2", 50.05, 50.3, 1), ("it stays", "1", 50.05, 53.0, 1),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.Add(New(20, "hp", "w1", "500"));
                s.Guest.Add(New(50, "hp", "w1", "400"));
                s.Guest.Add(New(back, "hp", "w1", "500"));
                if (said > 0) s.Host.Add(New(said, "apart", "trade", slot, "1", "SparkleAura"));
                T.Check(Compare(s).Mismatches.Count(m => m.Text.Contains("400")) == left, what);
            }
        }

        // moments-random 2026-12-29_14-07-29, 91.1 s.
        [Test]
        private static void HealthThatComesBeforeItsOutfitIsNotJudged()
        {
            foreach (var (what, shown, wornThere, back, then, left) in new[]
            {
                ("it waits for the outfit", "100", 50.13, 50.12, "550", 0), ("without a new outfit", "100", 0.0, 50.12, "550", 1), ("the outfit comes later", "100", 50.3, 50.12, "550", 1),
                ("it stays", "100", 50.13, 50.5, "550", 1), ("more than the host's", "600", 50.13, 50.12, "550", 1), ("another health with the outfit", "100", 50.13, 50.12, "300", 2),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.Add(New(20, "hp", "w0", "75"));
                s.Host.Add(New(50, "hp", "w0", "550"));
                if (wornThere > 0) s.Host.Add(New(50, "wear", "0", "Pink", "Arc,Dash,Fan,-,-,-"));
                s.Guest.Add(New(50.015, "hp", "w0", shown));
                s.Guest.Add(New(back, "hp", "w0", then));
                if (wornThere > 0) s.Guest.Add(New(wornThere, "wear", "0", "Pink", "Arc,Dash,Fan,-,-,-"));
                var c = Compare(s);
                int n = c.Mismatches.Count(m => m.Text.Contains(shown) || m.Text.Contains("300"));
                T.Check(left == 0 ? n == 0 : n >= left, $"{what}: {n} told");
            }
        }

        // The loading screen came up over ghouls that had stood there for a minute, and the recorder looked at them anew.
        [Test]
        private static void ThePictureOfOneThatStoodThereAlreadyBeganBefore()
        {
            Clean(ComparePictures(Standing("97.90", "100.25"), r => r.StartMs = 50), "both had gone on for long");
            foreach (var (guest, host) in new[] { ("0.40", "100.25"), ("97.90", "0.10"), ("0.10", "0.40") })
            {
                var c = ComparePictures(Standing(guest, host), r => r.StartMs = 50);
                T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains($"the picture Idle began at {guest} of its length"), $"{guest}/{host}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
            // One that comes right after another began there.
            var after = Standing("1.90", "3.25");
            foreach (var screen in new[] { after.Host, after.Guest }) screen.Add(New(50, "pic", "e900", "Hurt", "0.00", "1.00", "400", "400"));
            T.Check(ComparePictures(after, r => r.StartMs = 50).Mismatches.Any(m => m.Text.Contains("the picture Idle began at 1.90")), "after another picture");

            static Session Standing(string guest, string host)
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    double from = double.Parse(screen == s.Guest ? guest : host, System.Globalization.CultureInfo.InvariantCulture);
                    screen.Add(New(48, "esp", "900", "Ghoul", "1.00", "2.00"));
                    screen.Add(New(48, "est", "900", "Idle"));
                    screen.Add(New(51, "pic", "e900", "Idle", FormattableString.Invariant($"{from:0.00}"), FormattableString.Invariant($"{from + 2:0.00}"), "1000", "1000"));
                    screen.Add(New(51, "edie", "900"));
                }
                return s;
            }
        }

        // helpers-2 2026-12-30_07-24-00, 87.6 s: the host's water minion had stood there for 76 ms when the recorder first saw it, the guest's copy began anew just then.
        [Test]
        private static void TheFirstPictureOfAMinionMayBeUnderWayAlready()
        {
            Clean(ComparePictures(Called(0.17, 51.511, 51.509), r => r.StartMs = 50), "begun 74 ms apart");
            Told(Called(0.17, 51.511, 51.709), "begun 274 ms apart");
            Told(Called(0.17, 51.511, 51.509, before: true), "not the first on the host");
            Told(Called(0.17, 51.511, 51.509, clip: "Attack"), "an attack");
            Told(Called(0.17, 51.511, 51.509, key: "e900"), "an enemy");

            static void Told(Session s, string what)
            {
                var c = ComparePictures(s, r => r.StartMs = 50);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("began at 0.00 of its length on the guest, at 0.17 on the host")), $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }

            static Session Called(double hostFrom, double hostSaw, double guestSaw, bool before = false, string clip = "Idle", string key = "h16409")
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    double from = screen == s.Host ? hostFrom : 0, at = screen == s.Host ? hostSaw : guestSaw;
                    if (before) screen.Add(New(at - 1, "pic", key, "Walk", "0.00", "1.00", "450", "450", "0.00", "450"));
                    screen.Add(New(at + 0.27, "pic", key, clip, FormattableString.Invariant($"{from:0.00}"), FormattableString.Invariant($"{from + 0.6:0.00}"), "270", "270", "0.00", "450"));
                }
                return s;
            }
        }

        // A boss that every screen creates itself: the guest's has its id, and with it its first state, only when the host's word for it comes.
        // The recorder follows its picture from the beginning all the same.
        [Test]
        private static void TheEntranceOfABossThatGetsItsIdLater()
        {
            Clean(ComparePictures(WithEntrance("0.03", 990)), "the same");
            var c = ComparePictures(WithEntrance("0.08", 990 - 60));
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("the picture Intro began at 0.08 of its length on the guest, at 0.02 on the host"),
                string.Join(" | ", c.Mismatches.Select(c.Sentence)));

            Session WithEntrance(string from, int ms)
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool guest = screen == s.Guest;
                    double named = guest ? 50.07 : 50;
                    screen.Add(New(named, "esp", "900", "IceBoss", "1.00", "2.00"));
                    screen.Add(New(named, "est", "900", "Intro"));
                    string shown = (guest ? ms : 990).ToString();
                    screen.Add(New(51, "pic", "e900", "Intro", guest ? from : "0.02", "0.87", shown, shown));
                    screen.Add(New(51.4, "pic", "e900", "Cast", "0.60", "0.94", "400", "400"));
                    screen.Add(New(51.4, "edie", "900"));
                }
                return s;
            }
        }

        // moved-aside 2026-12-29_22-18-19, 162.4 s: a knight was hit just before a frame of 225 ms, whose length the engine told with the frame after it.
        [Test]
        private static void APictureMayComeAtTheEndOfAFrameWhoseLengthIsToldLater()
        {
            foreach (var (what, told, toldAt, wrote, fine) in new[]
            {
                ("as it was", 225, 50.337, false, true), ("no long frame is told", 0, 50.337, false, false), ("a shorter one is told", 121, 50.337, false, false),
                ("a long one, much later", 225, 50.9, false, false), ("the game went on writing, and the long one came after it", 225, 50.48, true, false),
            })
            {
                var s = new Session(0);
                if (wrote) s.Guest.RemoveAll(e => e.T > At(50.24) && e.T < At(50.465));
                else s.Guest.RemoveAll(e => e.T > At(50) && e.T < At(50.224)); // it stood still
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    double seen = screen == s.Guest ? 50.224 : 50.002;
                    screen.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    screen.Add(New(50, "est", "900", "Hurt"));
                    if (screen == s.Guest && told > 0) screen.Add(New(toldAt, "feel", "-", "hitchMs", told.ToString()));
                    for (int ms = 17; wrote && screen == s.Guest && ms < 224; ms += 17) screen.Add(New(50 + ms / 1000.0, "feel", "-", "offDist", "0.03"));
                    screen.Add(New(seen + 0.25, "pic", "e900", "Hurt", "0.00", "1.00", "250", "250"));
                    screen.Add(New(50.6, "edie", "900"));
                }
                string? found = Compare(s).Mismatches.Find(m => m.Kind == "pic" && m.Text.Contains("ms after Hurt"))?.Text;
                T.Check((found == null) == fine, $"{what}: {found ?? "nothing"}");
            }
        }

        // attack-meets 2026-12-28_04-33-27, 88.1 s: small blobs came out of others in a frame of 115 ms of the host.
        [Test]
        private static void APictureThatBeginsInALongFrameIsFirstSeenFurtherOn()
        {
            // seenAfter: ms after its state, over: when the long frame was over
            foreach (var (what, frame, over, seenAfter, from, fine) in new[]
            {
                ("made at the beginning of the frame", 115, 115, 115, "0.33", true), ("at its end", 115, 15, 15, "0.33", true),
                ("no long frame", 0, 115, 115, "0.33", false), ("a frame too short for it", 70, 70, 70, "0.33", false),
                ("the frame came later", 115, 160, 15, "0.33", false), ("it was over before the state began", 115, -10, 5, "0.33", false),
                ("further than the frame", 115, 115, 115, "0.70", false),
                // 0.33 of 235 ms is 77.6; written to the hundredth it can be 75.2
                ("as long as the frame but for the digits", 76, 76, 76, "0.33", true), ("a frame shorter than the digits leave open", 74, 74, 74, "0.33", false),
            })
                foreach (bool inGuest in new[] { false, true })
                {
                    var s = new Session(0);
                    foreach (var screen in new[] { s.Host, s.Guest })
                    {
                        bool late = (screen == s.Guest) == inGuest;
                        double seen = 50 + (late ? seenAfter : 10) / 1000.0;
                        screen.Add(New(50, "esp", "900", "BlobMini", "1.00", "2.00"));
                        screen.Add(New(50, "est", "900", "Hurt"));
                        if (late && frame > 0) screen.Add(New(50 + over / 1000.0, "feel", "-", "hitchMs", frame.ToString()));
                        string shown = (late ? 235 * (1 - double.Parse(from, System.Globalization.CultureInfo.InvariantCulture)) : 235).ToString("0");
                        screen.Add(New(seen + int.Parse(shown) / 1000.0, "pic", "e900", "Hurt", late ? from : "0.00", "1.00", shown, shown));
                        screen.Add(New(50.6, "edie", "900"));
                    }
                    foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                    var c = ComparePictures(s, r => r.BeginMs = 0);
                    bool said = c.Mismatches.Any(m => m.Text.Contains("the picture Hurt began at"));
                    T.Check(said != fine, $"{what}, {(inGuest ? "guest" : "host")}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
                }
        }

        // helpers 2026-12-28_06-17-01, 65.0 s: a frame of 107 ms of the host, in which a minion went over from its blow to its standing picture.
        [Test]
        private static void AHelpersPictureTooIsFirstSeenFurtherOnAfterALongFrame()
        {
            foreach (var (what, frame, frameOver, blowUntil, from, fine) in new[]
            {
                ("as it was", 107, 0, 0, "0.13", true), ("no long frame", 0, 0, 0, "0.13", false), ("a frame too short for it", 70, 0, 0, "0.18", false),
                ("the frame came later", 107, 60, 0, "0.13", false), ("nothing was there before it", 107, 0, -200, "0.13", false),
                ("it appeared in that frame", 107, 0, -201, "0.13", true), ("it appeared before that frame", 107, 0, -202, "0.13", false),
                ("in the frame before it", 107, 0, -203, "0.13", true), ("two frames before it", 107, 0, -204, "0.13", false), ("in the frame before a short one", 70, 0, -205, "0.18", false),
                // spells-water 2026-12-30_10-07-34, 107.3 s: written down 22 ms after its end, for the next frame was long in between.
                ("written down in the frame after it", 107, -22, 0, "0.13", true), ("two frames after it", 107, -60, 0, "0.13", false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool late = screen == s.Host;
                    screen.Add(New(50 + (late ? blowUntil : 0) / 1000.0, "pic", "h900", "Attack", "0.00", "0.90", "100", "100"));
                    if (late && frame > 0) screen.Add(New(50 + frameOver / 1000.0, "feel", "-", "hitchMs", frame.ToString()));
                    if (blowUntil < -200) screen.Add(New(blowUntil switch { -201 => 49.95, -203 => 49.892, -204 => 49.87, -205 => 49.929, _ => 49.8 }, "min", "900", "Skeleton", "3.00", "4.00"));
                    screen.Add(New(50.26, "pic", "h900", "Idle", late ? from : "0.00", late ? "0.60" : "0.47", "260", "260"));
                    screen.Add(New(50.36, "pic", "h900", "Run", "0.00", "0.20", "100", "100"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.BeginMs = 0);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("the picture Idle began at")) != fine, $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // An enemy that stands: one drawing, that goes round 60 times a second. Found on the host in its first round and on the guest in its seventh.
        [Test]
        private static void HowFarAPictureOfOneDrawingIsNobodySees()
        {
            var s = new Session(0);
            Walk(s.Host);
            Walk(s.Guest, 46, 46.5);
            foreach (var p in s.Host.Concat(s.Guest).Where(e => e.Kind == "pic" && e.F[0] == "RunRight"))
                (p.F[0], p.F[1], p.F[2]) = ("IdleRight", p.T == At(47) ? "6.46" : "0.96", Session.N(6.46 + double.Parse(p.F[3], System.Globalization.CultureInfo.InvariantCulture) / 16.7));
            Clean(ComparePictures(s), "one drawing");
        }

        // held-casts raises the arm of the guest's own wizard slowly until the second press and says so. A charge then steps back to the
        // picture that it holds later there than on the host.
        [Test]
        private static void AStepBackInAnArmThatTheTestSlowsDownIsNoRestart()
        {
            foreach (var (what, told, at, hostSteps, from, clip, fine) in new[]
            {
                ("said", "1", 45.0, true, "0.20", "ChargeUp", true), ("not said", "", 45.0, true, "0.20", "ChargeUp", false),
                ("another wizard", "0", 45.0, true, "0.20", "ChargeUp", false), ("said long before", "1", 43.5, true, "0.20", "ChargeUp", false),
                ("the host's never stepped back", "1", 45.0, false, "0.20", "ChargeUp", false), ("the host's step was too small to be seen", "1", 45.0, false, "0.20", "ChargeUp", true), ("the same, not said", "", 45.0, false, "0.20", "ChargeUp", false), ("to another place", "1", 45.0, true, "0.05", "ChargeUp", false),
                ("another picture", "1", 45.0, true, "0.20", "ForehandUp", false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.T >= At(44) && e.T <= At(48) && (e.Kind == "pic" && e.Key == "w1" || e.Kind == "wst" && e.Key == "1"));
                    screen.Add(New(45, "wst", "1", "ShootBallLightning", "ShootBallLightning"));
                }
                void Pic(List<Ev> screen, double until, string start, string shown, int ms) =>
                    screen.Add(New(until, "pic", "w1", clip, start, shown, ms.ToString(), ms.ToString()));
                if (hostSteps)
                {
                    Pic(s.Host, 45.15, "0.00", "0.27", 150);
                    Pic(s.Host, 46.05, "0.20", "0.20", 900);
                }
                else Pic(s.Host, 46.05, "0.00", what == "the host's never stepped back" ? "0.24" : "0.20", 1050); // the game puts it to 0.20 in every frame while it is held, so one that never stepped back stands further on
                Pic(s.Guest, 45.53, "0.00", "0.24", 530);
                Pic(s.Guest, 46.05, from, from, 520);
                if (told != "") s.Guest.Add(New(at, "apart", "arm", told, "1"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = ComparePictures(s).Mismatches.Where(m => m.Text.Contains("began again on the guest")).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {found.Count}");
            }
        }

        // The same step, on the host 0.3 s late because its game stood still in a long frame; the guest's arm is so slow that its picture has no step.
        [Test]
        private static void AChargeStepsBackLateAfterALongFrame()
        {
            foreach (var (what, frameAt, ms, clip, guestFrom, fine) in new[]
            {
                ("as in the run", 45.40, 310, "ChargeUp", 45.0, true), ("no long frame", 0.0, 0, "ChargeUp", 45.0, false), ("a shorter one", 45.40, 60, "ChargeUp", 45.0, false),
                ("long before", 45.20, 310, "ChargeUp", 45.0, false), ("afterwards", 45.60, 310, "ChargeUp", 45.0, false), ("another picture", 45.40, 310, "ForehandUp", 45.0, false),
                ("the guest's was there long before", 45.40, 310, "ChargeUp", 44.7, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                    screen.RemoveAll(e => e.T >= At(44) && e.T <= At(48) && e.Kind == "pic" && e.Key == "w1");
                void Pic(List<Ev> screen, double from, double until, string start, string shown) =>
                    screen.Add(New(until, "pic", "w1", clip, start, shown, Session.N((until - from) * 1000), Session.N((until - from) * 1000)));
                Pic(s.Host, 45.0, 45.43, "0.00", "0.78");
                Pic(s.Host, 45.43, 46.05, "0.20", "0.20");
                Pic(s.Guest, guestFrom, 46.05, "0.00", "0.20");
                if (ms > 0) s.Host.Add(New(frameAt, "feel", "-", "hitchMs", Session.N(ms)));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = ComparePictures(s).Mismatches.Where(m => m.Text.Contains("began again on the host")).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {found.Count}");
            }
        }

        // The museum's demonstration goes on every 5 s from when each screen loaded it.
        [Test]
        private static void WhatATutorialRepeatsNeedNotComeInTheSameMoment()
        {
            const string X = "81.00", Spark = "-19.88", Start = "-19.38";
            foreach (var (what, shift, scene, x, fine) in new[]
            {
                ("half a round apart", 2.4, "Tutorial", X, true), ("on another floor", 2.4, "Floor1", X, false),
                ("at another place", 2.4, "Tutorial", "70.00", false), ("never on the guest", 100.0, "Tutorial", X, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "scene" && e.F[0] == "Floor1")) e.F = new[] { scene };
                for (int round = 0; round < 3; round++)
                    foreach (var (screen, t) in new[] { (s.Host, 45 + round * 5.0), (s.Guest, 45 + round * 5.0 + shift) })
                    {
                        if (t > 90) continue;
                        screen.Add(New(t, "cos", "900", "OverdriveEffects", x, Spark));
                        screen.Add(New(t, "snd", "900", "PlayerOverdriveActivate", x, Spark, "1", "0"));
                        screen.Add(New(t, "snd", "901", "FireBlastODStart", x, Start, "1", "0"));
                    }
                s.Host.ByTime();
                s.Guest.ByTime();
                var kinds = Compare(s).Mismatches.Where(m => m.Kind is "cos" or "snd").ToList();
                T.Check((kinds.Count == 0) == fine, $"{what}: {string.Join(" | ", kinds.Select(m => m.Text))}");
                if (what == "never on the guest") T.Check(kinds.Any(m => m.Kind == "cos") && kinds.Count(m => m.Kind == "snd") == 2, "all three are missed");
            }
        }

        // moments-random 2026-12-29_03-12-18, 85.7 s: the own signature sounded for 36 ms, until the word that the host's wizard was frozen.
        [Test]
        private static void TheSoundOfARefusedCastThatWasCutOff()
        {
            foreach (var (what, cutName, cutAfterMs, saysMs, state, fine) in new[]
            {
                ("as in the run", "PlayerOverdriveActivate", 36, 36, "Frozen", true), ("nothing cut it off", "", 0, 0, "Frozen", false),
                ("another sound was cut off", "EarthWheel", 36, 36, "Frozen", false), ("one that began at another time", "PlayerOverdriveActivate", 36, 136, "Frozen", false),
                ("the host's wizard was free", "PlayerOverdriveActivate", 36, 36, "Idle", false), ("heard to its end", "PlayerOverdriveActivate", 900, 900, "Frozen", false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "snd", "900", "PlayerOverdriveActivate", "0.00", "0.00", "0", "0"));
                if (cutName != "") s.Guest.Add(New(50 + cutAfterMs / 1000.0, "hush", "w1", cutName, (saysMs / 1000.0).ToString("F2", System.Globalization.CultureInfo.InvariantCulture)));
                s.Host.Add(New(50.03, "wst", "1", state, "-"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Kind == "snd").ToList();
                T.Check((told.Count == 0) == fine, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // clear-view-versus-4p 2027-01-02_03-43-12, 51.0 s: the clap of a friend's nova was heard from the frame before one of 44 ms on, and was cut off 25 ms into that one, "after 0.02 s".
        [Test]
        private static void ASoundThatWasCutOffInTheMiddleOfALongFrame()
        {
            foreach (var (what, frameMs, startedMs, fine) in new[]
            {
                ("as in the run", 44.49, 0, true), ("no long frame", 0.0, 0, false), ("it began before that", 44.49, -60, false), ("it began after the cut", 44.49, 70, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50 + startedMs / 1000.0, "snd", "900", "ThunderClap", "0.00", "0.00", "0", "0"));
                s.Guest.Add(New(50.047, "hush", "w1", "ThunderClap", "0.02", "1.56", "0"));
                if (frameMs > 0) s.Guest.Add(New(50.066, "feel", "-", "slowMs", Session.N(frameMs)));
                s.Host.Add(New(50.03, "wst", "1", "Hurt", "-"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Kind == "snd").ToList();
                T.Check((told.Count == 0) == fine, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1729.2 s: a lancer came and went in one frame, its portal with it.
        [Test]
        private static void ThePortalThatWentWithItsLancer()
        {
            foreach (var (what, name, x, sec, atMs, fine) in new[]
            {
                ("as it should be", "ChaosPortal", "24.80", "0.02", 20, true), ("it stayed", "", "24.80", "0.02", 20, false), ("another picture went", "ChaosLightningBurst", "24.80", "0.02", 20, false),
                ("one elsewhere went", "ChaosPortal", "21.26", "0.02", 20, false), ("one of another time went", "ChaosPortal", "24.80", "0.02", 300, false), ("seen to its end", "ChaosPortal", "24.80", "1.50", 1500, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "cos", "9001", "ChaosPortal", "24.80", "-22.14", "0.01", "90", "4-4-4-4", "Actor"));
                s.Guest.Add(New(50, "cos", "9002", "PhantomLancer.0", "24.80", "-23.14", "1.00", "90", "2-2-4-2", "Actor"));
                s.Guest.Add(New(50.02, "gone", "w1", "PhantomLancer", "UsePhantomLancers", "0.02", "1"));
                if (name != "") s.Guest.Add(New(50 + atMs / 1000.0, "wipe", "w1", name, x, "-22.14", sec));
                s.Guest.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check((told.Count == 0) == fine && !told.Any(m => m.Text.Contains("PhantomLancer")), $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
            var two = new Session(0);
            foreach (string number in new[] { "9001", "9002" }) two.Guest.Add(New(50, "cos", number, "ChaosPortal", number == "9001" ? "24.80" : "21.26", "-22.14", "0.01", "90", "4-4-4-4", "Actor"));
            two.Guest.Add(New(50.02, "wipe", "w1", "ChaosPortal", "24.80", "-22.14", "0.02"));
            two.Guest.ByTime();
            T.Check(Compare(two).Mismatches.Any(m => m.Kind == "cos"), "one word is no reason for two portals");
        }

        // The same run, 939.6 s: the circle under a storm that went two frames after it had come.
        [Test]
        private static void TheCircleThatWentWithItsStorm()
        {
            foreach (var (what, gone, endMs, fine) in new[] { ("as in the run", true, 36, true), ("the storm stayed", false, 36, false), ("the circle stayed longer", true, 400, false) })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "atk", "9100", "w1", "SummonBlizzard", "32.74", "-30.04"));
                s.Guest.Add(New(50, "warn", "9200", "-", "CastingCircle", "32.74", "-30.04"));
                if (gone) s.Guest.Add(New(50.035, "gone", "w1", "Blizzard", "SummonBlizzard", "0.03", "1"));
                s.Guest.Add(New(50 + endMs / 1000.0, "went", "w9200", "32.74", "-30.04"));
                s.Guest.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Kind == "warn").ToList();
                T.Check((told.Count == 0) == fine, $"{what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // The guest shows the flash and spark of its own blow on a wizard at once. Where the host's copy just missed, only the guest has them.
        [Test]
        private static void TheFlashAndSparkOfABlowThatTheHostNeverCounted()
        {
            foreach (var (what, struck, hostCounts, hit, fine) in new[]
            {
                ("missed by the host", "w0", false, true, true), ("counted by the host", "w0", true, true, false),
                ("the guest never struck", "w0", false, false, false), ("another wizard flashed", "w1", false, true, false),
            })
            {
                var s = new Session(0);
                var there = s.Guest.Last(e => e.Kind == "wiz" && e.Key == "0" && e.T <= At(50));
                string x = there.F[0], y = there.F[1];
                if (hit) s.Guest.Add(New(50, "hit", "w0", "5", "0", "w1"));
                if (hostCounts) s.Host.Add(New(50, "hit", "w0", "5", "0", "w1"));
                s.Guest.Add(New(50, "cos", "900", "Flash." + struck, x, y));
                s.Guest.Add(New(50, "cos", "901", "HitSparkEmitter", x, y));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                if (what == "another wizard flashed") T.Check(found.Count == 1 && found[0].Contains("Flash.w1"), $"{what}: {string.Join(" | ", found)}");
                else T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // chest-sync 2026-12-28_03-39-49, 31.0 s: the host's wizard struck at a mimic that was just jumping back. On the guest it was still in reach.
        [Test]
        private static void TheFlashOfAnEnemyThatTheHostNeverStruck()
        {
            foreach (var (what, struck, hostCounts, hit, fine) in new[]
            {
                ("missed by the host", "e3", false, true, true), ("counted by the host, who showed no flash", "e3", true, true, false),
                ("the guest never struck", "e3", false, false, false), ("another enemy flashed", "e4", false, true, false),
            })
            {
                var s = new Session(0);
                var there = s.Guest.Last(e => e.Kind == "ene" && e.Key == "3" && e.T <= At(38));
                if (hit) s.Guest.Add(New(38, "hit", "e3", "8", "0", "w0"));
                if (hostCounts) s.Host.Add(New(38, "hit", "e3", "8", "0", "w0"));
                s.Guest.Add(New(38, "cos", "900", "Flash." + struck, there.F[0], there.F[1]));
                if (hit) s.Guest.Add(New(38, "cos", "901", "HitSparkEmitter", there.F[0], there.F[1]));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
                T.Check(fine ? found.Count == 0 : found.Any(t => t.Contains("Flash." + struck)), $"{what}: {string.Join(" | ", found)}");
            }
        }

        // last-boss-3 2026-12-28_03-39-25, 53.5 s: the orbs of the ultimate fired a quarter of a second early on guests.
        [Test]
        private static void AnEnemyThatStrikesSoonerInItsAttack()
        {
            foreach (var (what, guestMs, guestStateEnds, fine) in new[]
            {
                ("as long", 990, false, true), ("within the limit", 800, false, true), ("sooner", 730, false, false), ("later", 1250, false, false),
                ("sooner, as another state began", 730, true, true),
            })
            {
                var s = new Session(0);
                foreach (var (side, ms) in new[] { (s.Host, 990), (s.Guest, guestMs) })
                {
                    double strikes = 36 + ms / 1000.0;
                    side.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    side.Add(New(36, "est", "3", "Attack"));
                    if (side == s.Guest && guestStateEnds) side.Add(New(strikes, "est", "3", "Idle"));
                    side.Add(New(strikes, "pic", "e3", "Chargeup", "0.00", "2.00", ms.ToString(), ms.ToString()));
                    side.Add(New(strikes + 0.7, "pic", "e3", "Attack", "0.00", "1.00", "700", "700"));
                    side.ByTime();
                }
                var found = Compare(s).Mismatches.Where(m => m.Text.Contains(" lasted ")).Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // attack-meets 2026-12-28_10-19-07, 576.6 s.
        [Test]
        private static void ADashThatTheFireBossSetsOn()
        {
            const string Combo = "FireBossFireCombo";
            foreach (var (what, clip, hostFrom, guestFrom, guestMs, onHost, onGuest, fine) in new[]
            {
                ("as recorded", "DashRight", "0.50", "0.00", 0, Combo, Combo, true), ("the other way round", "DashRight", "0.00", "0.50", 0, Combo, Combo, true),
                ("from 0 for longer", "DashRight", "0.50", "0.00", 100, Combo, Combo, false), ("elsewhere", "DashRight", "0.70", "0.00", 0, Combo, Combo, false),
                ("another picture", "Kick", "0.50", "0.00", 0, Combo, Combo, false), ("another attack on the host", "DashRight", "0.50", "0.00", 0, "FireBossHeelDrop", Combo, false),
                ("another attack on the guest", "DashRight", "0.50", "0.00", 0, Combo, "FireBossHeelDrop", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, from, ms, attack) in new[] { (s.Host, hostFrom, 0, onHost), (s.Guest, guestFrom, guestMs, onGuest) })
                {
                    side.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    side.Add(New(36, "est", "3", attack));
                    side.Add(New(36.02, "pic", "e3", clip, from, from, ms.ToString(), "17", "0.00"));
                    // Says how long this picture is: 448 ms.
                    side.Add(New(40, "pic", "e3", clip, "0.00", "2.00", "896", "896", "0.00"));
                    side.ByTime();
                }
                var found = ComparePictures(s, r => r.StartMs = 50).Mismatches.Where(m => m.Text.Contains("of its length on the guest")).Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // The scenario moments says which cell begins; without that a difference names none.
        [Test]
        private static void ADifferenceNamesTheMomentItIsIn()
        {
            foreach (var (what, cells, expected) in new[]
            {
                ("no such scenario", new (double, string)[0], ""), ("the cell before it", new[] { (35.0, "shot.strike.blow.guest"), (45.0, "leap.strike.death.host") }, " [moment shot.strike.blow.guest]"),
                ("only a later one", new[] { (45.0, "leap.strike.death.host") }, ""),
            })
            {
                var s = new Session(0);
                foreach (var (at, name) in cells) s.Host.Add(New(at, "apart", "moment", "0", "1", name));
                s.Host.Add(New(40, "snd", "900", "Thud", "29.00", "-11.05", "1", "0"));
                s.Host.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Count > 0, what + ": a sound that the guest has not");
                T.Check(c.Mismatches.All(m => c.Sentence(m).EndsWith(m.Text + expected)), $"{what}: {c.Sentence(c.Mismatches[0])}");
            }
        }

        // attack-meets 2026-12-28_09-59-50, 72.8 s: 679 against 463 ms, 200 of them by the test.
        [Test]
        private static void AWindUpThatATestMadeLonger()
        {
            foreach (var (what, enemy, more, guestMs, fine) in new[]
            {
                ("as recorded", "3", "200", 679, true), ("not told", "", "0", 679, false), ("another enemy", "4", "200", 679, false),
                ("still too long", "3", "200", 900, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, ms) in new[] { (s.Host, 463), (s.Guest, guestMs) })
                {
                    double rolls = 36 + ms / 1000.0;
                    side.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    side.Add(New(36, "est", "3", "Attack"));
                    if (side == s.Guest && enemy != "") side.Add(New(36, "apart", "windup", enemy, more));
                    side.Add(New(rolls, "pic", "e3", "Windup", "0.00", "2.00", ms.ToString(), ms.ToString()));
                    side.Add(New(rolls + 0.7, "pic", "e3", "Roll", "0.00", "1.00", "700", "700"));
                    side.ByTime();
                }
                var found = Compare(s).Mismatches.Where(m => m.Text.Contains(" lasted ")).Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // A Ball Lightning that ends at the edge of a wall touches it on one screen and stops just short of it on another.
        [Test]
        private static void ASparkOfABallThatTouchedAWallOnOneScreenOnly()
        {
            foreach (var (what, sound, spot, there, onGuest, fine) in new[]
            {
                ("the host's touched", "BallLightningEnd", "-11.05", "-11.13", false, true), ("the guest's touched", "BallLightningEnd", "-11.05", "-11.13", true, true),
                ("both ended on the wall", "BallLightningEnd", "-11.05", "-11.05", false, false), ("they ended apart", "BallLightningEnd", "-11.05", "-11.60", false, false),
                ("no ball ended there", "BallLightningEnd", "-11.60", "-11.13", false, false), ("another sound", "Thud", "-11.05", "-11.13", false, false),
            })
            {
                var s = new Session(0);
                var (with, without) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                with.Add(New(50, "snd", "900", sound, "29.00", spot, "1", "0"));
                with.Add(New(50, "cos", "900", "HitSparkEmitter", "29.00", "-11.05"));
                without.Add(New(49.96, "snd", "900", sound, "29.00", there, "1", "0"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // refused-sweep-air 2026-12-28_10-13-25, 101.0 s: a thrown sword that turns at the edge of a wall touches it on one screen and turns a step short of it on another.
        [Test]
        private static void ASparkOfASwordThatTurnedAtAWallOnOneScreenOnly()
        {
            foreach (var (what, name, by, spot, there, onGuest, fine) in new[]
            {
                ("the guest's touched", "SwordThrow", "w1", "48.85", "48.65", true, true), ("the host's touched", "SwordThrow", "w1", "48.85", "48.25", false, true),
                ("both turned there", "SwordThrow", "w1", "48.85", "48.85", true, false), ("the other came farther", "SwordThrow", "w1", "48.85", "49.17", true, false),
                ("they turned far apart", "SwordThrow", "w1", "48.85", "47.90", true, false), ("no sword turned there", "SwordThrow", "w1", "48.60", "48.25", true, false),
                ("another shot", "WindBall", "w1", "48.85", "48.65", true, false), ("one just thrown", "SwordThrow", "w1", "48.85", "40.00", true, false),
                ("another wizard's", "SwordThrow", "w0", "48.85", "48.65", true, false),
            })
            {
                var s = new Session(0);
                var (with, without) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var side in new[] { with, without }) side.Add(New(49.9, "wiz", "1", "0.00", "38.00", "500", "SwordThrow", "0", "BackhandUp"));
                with.Add(New(50, "prj", "900", "w1", name, "0.00", spot));
                with.Add(New(50, "cos", "900", "HitSparkEmitter", "0.00", "48.85"));
                without.Add(New(50.05, "prj", "900", by, name, "0.00", there));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // refused-sweep-air 2026-12-28_23-28-18, 115.1 s: it touched the wall and went back three steps in one frame of 62 ms before it parted.
        [Test]
        private static void ASwordThatTouchedInALongFrameHasGoneBackSince()
        {
            foreach (var (what, turned, frameMs, fine) in new[]
            {
                ("as in the run", "47.89", 62, true), ("no long frame", "47.89", 0, false), ("farther back than it flies in that time", "45.00", 62, false), ("beyond the wall", "49.81", 62, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.9, "wiz", "1", "0.00", "38.00", "500", "SwordThrow", "0", "BackhandUp"));
                s.Guest.Add(New(50, "prj", "900", "w1", "SwordThrow", "0.00", turned));
                s.Guest.Add(New(50, "cos", "900", "HitSparkEmitter", "0.00", "48.85"));
                if (frameMs > 0) s.Guest.Add(New(50, "feel", "-", "hitchMs", frameMs + ".00"));
                s.Host.Add(New(50.05, "prj", "900", "w1", "SwordThrow", "0.00", "48.65"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // moments-random 2026-12-28_23-41-47, 138.1 s.
        [Test]
        private static void AFamiliarThatTheHostMadeTwiceInOneFrameIsNoAttack()
        {
            foreach (var (what, name, end, twice, fine) in new[]
            {
                ("as in the run", "EarthChargeFamiliar", 50.017, true, true), ("the only one", "EarthChargeFamiliar", 50.017, false, false),
                ("it stayed", "EarthChargeFamiliar", 51.0, true, false), ("something else", "UseEarthAxe", 50.017, true, false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(50, "atk", "900", "w0", name, "0.00", "40.50"));
                s.Host.Add(New(end, "went", "a900", "0.00", "40.50"));
                if (twice)
                {
                    s.Host.Add(New(50.001, "atk", "901", "w0", name, "0.00", "40.50"));
                    s.Guest.Add(New(50.1, "atk", "900", "w0", name, "0.00", "40.50"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // refused-sweep-air 2026-12-28_23-28-18, 190.3 s: Sonic Boom changes hands every 0.05 s.
        [Test]
        private static void APictureThatTheHostPlayedBetweenItsSamplesIsNoOther()
        {
            foreach (bool played in new[] { true, false })
            {
                var s = WithPictures();
                Shows(s.Guest, "1", 45, 45.7, "BackhandRight");
                if (played)
                    for (double t = 44.9; t < 46; t += 0.1) s.Host.Add(New(t, "pic", "w1", "BackhandRight", "0.00", "0.20", "50", "50", "0.00", "250"));
                s.Host.ByTime();
                var told = Compare(s).Mismatches.Where(m => m.Kind == "wiz" && m.Text.Contains("the picture Backhand")).ToList();
                T.Check(told.Count == (played ? 0 : 1), $"played {played}: {string.Join(" | ", told.Select(m => m.Text))}");
            }
        }

        // moments-3 2026-12-28_23-26-28, 76.1 s: a blow ended a beam one frame and three after the hands had gone on.
        [Test]
        private static void HandsHeldUpAsLongInABeamAreNoOtherSpeed()
        {
            foreach (var (what, state, to, ms, clean) in new[]
            {
                ("as in the run", "UseAquaBeam", "0.70", 1044, true), ("held for less", "UseAquaBeam", "0.90", 1044, false), ("in another cast", "UseFireBeam", "0.70", 1044, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, cast, end, lasted) in new[] { (s.Host, "UseAquaBeam", "0.63", 1011), (s.Guest, state, to, ms) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1");
                    side.Add(New(49.7, "wst", "1", cast, cast));
                    side.Add(New(50 + lasted / 1000.0, "pic", "w1", "PBAoEUp", "0.60", end, lasted.ToString(), lasted.ToString(), "0.00", "500"));
                    side.ByTime();
                }
                PictureExcused(what, s, "LetGoAFrameApart", clean);
            }
        }

        // playthrough-earth 2026-12-29_20-50-34, 152.1 s.
        [Test]
        private static void AFlameOfAFireOrbMayMissTheFarEndOfItsWay()
        {
            foreach (var (what, name, thrownThere, atTheHand, after, fine) in new[]
            {
                ("as it was", "UseFireOrbBasic", true, false, 0.145, true), ("the flame itself is missing", "UseFireOrbBasic", false, false, 0.145, false),
                ("the strike with which it is thrown", "UseFireOrbBasic", true, true, 0.0, false), ("another arcana", "UseWindBall", true, false, 0.145, false),
                ("long after it, and no picture was long", "UseFireOrbBasic", true, false, 0.83, false),
            })
                foreach (bool onGuest in new[] { false, true })
                {
                    var s = new Session(0);
                    var (with, without) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                    with.Add(New(50, "prj", "900", "w1", "FlameReturner", "0.45", "45.99"));
                    if (thrownThere) without.Add(New(50.01, "prj", "900", "w1", "FlameReturner", "0.45", "45.99"));
                    with.Add(New(50 + after, "atk", "900", "w1", name, "0.45", atTheHand ? "45.99" : "48.99"));
                    s.Host.ByTime();
                    s.Guest.ByTime();
                    var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                    T.Check((found.Count == 0) == fine, $"{what}, guest {onGuest}: {string.Join(" | ", found.Select(m => m.Text))}");
                }
        }

        // The same run, 120.4 s: the own bomb burst 0.35 s before the host's, and its target was thrown on meanwhile.
        [Test]
        private static void TheOwnBombMayBurstEarlierAtTheSameEnemy()
        {
            foreach (var (what, who, struck, burstX, fine) in new[]
            {
                ("as it was", "w1", "e900", "253.07", true), ("a friend's", "w0", "e900", "253.07", false), ("another enemy", "w1", "e901", "253.07", false),
                ("the host's is not at that enemy", "w1", "e900", "257.07", false),
            })
            {
                var s = new Session(0);
                void Burst(List<Ev> side, double at, string x, string y, string enemy, string ex, string ey)
                {
                    side.Add(New(at, "atk", "900", who, "MagmaBombDash", x, y));
                    side.Add(New(at + 0.001, "hit", enemy, "14", "0", who));
                    foreach (double t in new[] { at - 0.04, at + 0.04 }) side.Add(New(t, "ene", "900", ex, ey, "81", "Hurt", "3", "Hurt"));
                }
                Burst(s.Guest, 50, "249.95", "-334.62", "e900", "250.75", "-335.20");
                Burst(s.Host, 50.35, burstX, "-336.59", struck, "253.75", "-337.21");
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // refused-sweep-fire 2026-12-28_11-27-35, 215.6 s.
        [Test]
        private static void AFlameThatTouchedTheWallAsItTurnedMayStrikeAnewOnOneScreenOnly()
        {
            foreach (var (what, name, spark, there, onGuest, fine) in new[]
            {
                ("the host's got there", "UseFlameReturner", "48.99", "48.99", false, true), ("the guest's got there", "UseFlameReturner", "48.99", "48.80", true, true),
                ("no touch here", "UseFlameReturner", "47.00", "48.99", false, false), ("no touch there", "UseFlameReturner", "48.99", "47.00", false, false),
                ("another arcana", "UseWindBall", "48.99", "48.99", false, false),
            })
            {
                var s = new Session(0);
                var (with, without) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                with.Add(New(50, "cos", "900", "HitSparkEmitter", "0.45", spark));
                with.Add(New(50.001, "atk", "900", "w1", name, "0.45", "48.99"));
                without.Add(New(50.05, "cos", "900", "HitSparkEmitter", "0.45", there));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // spells-versus-chaos-host 2026-12-28_13-48-42, 23.9 s: the guest let go as its stun ended, and the host's copy ran a moment.
        [Test]
        private static void ARunOnTheHostUntilTheReleaseCameIsNoFault()
        {
            // what, the release after the guest's stun ended (ms), when the host's run ends after the release came, clean
            foreach (var (what, after, stops, clean) in new[]
                { ("let go as the stun ended", 4, 0, true), ("a little before", -40, 0, true), ("long after", 150, 0, false),
                  ("the run goes on after the release came", 4, 80, false), ("no release", 9999, 0, false) })
            {
                var s = new Session(0) { TripMs = 30 }; // a short line: the run is too long to be let off for the stun alone
                long idle = Find(s.Host, "wst", "1", 50, "Idle").T + 200; // between two casts of the made-up session
                Ev State(long at, string state) => new Ev { T = at, Kind = "wst", Key = "1", F = new[] { state, "-" } };
                Ev Stick(long at, string x, string seq) => new Ev { T = at, Kind = "stick", Key = "1", F = new[] { x, "0.00", seq } };
                long freed = idle + 30, came = idle + 200;
                s.Host.AddRange(new[] { State(idle - 180, "Hurt"), State(idle, "Idle"), State(idle + 9, "Run"), State(came + stops, "Idle") });
                s.Guest.AddRange(new[] { State(freed - 180, "Hurt"), State(freed, "Idle") });
                s.Guest.Add(Stick(freed - 400, "-1.00", "800"));
                if (after != 9999)
                {
                    s.Guest.Add(Stick(freed + after, "0.00", "806"));
                    s.Host.Add(Stick(came, "0.00", "806"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "wst").ToList();
                // A run that goes on meets the wizard's next one in the made-up session, which the comparer pairs it with: there
                // only the rule is asked.
                bool ruled = c.Excused.Any(e => e.Rule == "RanUntilTheReleaseCame");
                T.Check(ruled == clean && (stops > 0 || (found.Count == 0) == clean),
                    $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // versus-match-air 2026-12-28_15-48-07, 122.8 s: both ran for 50 ms and stopped with the release. The rule above took the host's run away, and the guest's was left over.
        [Test]
        private static void ARunOnBothScreensUntilTheReleaseIsOneRun()
        {
            foreach (int trip in new[] { 0, 7, 30 })
            {
                var s = new Session(0) { TripMs = 30 };
                long idle = Find(s.Host, "wst", "1", 50, "Idle").T + 200;
                foreach (var (list, at) in new[] { (s.Host, idle), (s.Guest, idle + trip) })
                {
                    foreach (var (after, state) in new[] { (-280, "Hurt"), (0, "Idle"), (17, "Run"), (67, "Idle") })
                        list.Add(new Ev { T = at + after, Kind = "wst", Key = "1", F = new[] { state, "-" } });
                }
                s.Guest.Add(new Ev { T = idle + 58, Kind = "stick", Key = "1", F = new[] { "0.00", "0.00", "806" } });
                s.Host.Add(new Ev { T = idle + 67, Kind = "stick", Key = "1", F = new[] { "0.00", "0.00", "806" } });
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(!c.Excused.Any(e => e.Rule == "RanUntilTheReleaseCame"), $"{trip} ms apart: the host's run was left out");
                Clean(c, $"{trip} ms apart");
            }
        }

        // The same run, 86.6 s: the next Sword Storm was cast while the last swords of the one before were still coming.
        [Test]
        private static void OneSwordThatTheNextStormForgotIsNoFault()
        {
            // what, seconds of the swords that only the host has, whether the storm is cast again, clean
            foreach (var (what, swords, again, clean) in new[]
                { ("one, as the next begins", new[] { 52.0 }, true, true), ("two", new[] { 51.96, 52.0 }, true, false),
                  ("no new cast", new[] { 52.0 }, false, false), ("long before the next", new[] { 51.0 }, true, false) })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(50.5, "wst", "1", "UseChaosSwordStorm", "UseChaosSwordStorm"));
                    screen.Add(New(50.9, "wst", "1", "Idle", "-"));
                    if (again)
                    {
                        screen.Add(New(52, "wst", "1", "UseChaosSwordStorm", "UseChaosSwordStorm"));
                        screen.Add(New(52.4, "wst", "1", "Idle", "-"));
                    }
                }
                foreach (double at in swords) s.Host.Add(New(at, "atk", "900", "w1", "UseChaosSwordStorm", "30.66", "-22.64"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check((found.Count == 0) == clean, $"{what}: {found.Count}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // spells-versus-chaos-host 2026-12-28_21-59-52: each sword of the guest came 30 ms later, and in a dense rain the one without a partner was not the forgotten one.
        [Test]
        private static void InADenseRainTheForgottenSwordIsStillFound()
        {
            // what, which swords the guest lacks (52.0 = the frame of the next storm), clean
            foreach (var (what, lacks, clean) in new[] { ("the last", new[] { 40 }, true), ("one in the middle", new[] { 12 }, false), ("the last and one more", new[] { 12, 40 }, false) })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    foreach (double at in new[] { 49.7, 52 })
                    {
                        screen.Add(New(at, "wst", "1", "UseChaosSwordStorm", "UseChaosSwordStorm"));
                        screen.Add(New(at + 0.25, "wst", "1", "Idle", "-"));
                    }
                    for (int i = 0; i < 80; i++)
                        if (screen == s.Host || Array.IndexOf(lacks, i) < 0)
                            screen.Add(New(50 + i * 0.05 + (screen == s.Host ? 0 : 0.03), "atk", (900 + i).ToString(), "w1", "UseChaosSwordStorm", (24 + i % 7).ToString(), "-22.00"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk" && m.Text.Contains("not within")).ToList();
                T.Check((found.Count == 0) == clean, $"{what}: {found.Count}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // playthrough-air 2026-12-28_11-33-23, 225.4 s: the guest's arrow was at its end just before its last turn.
        [Test]
        private static void AnArrowThatEndedFurtherOnDoesNotTurnThereOnceMore()
        {
            foreach (var (what, endAt, endX, turnAt, sound, end, fine) in new[]
            {
                ("as it was", 49.97, "358.86", 49.92, "", true, true), ("the guest's went less far", 49.97, "358.60", 49.92, "", true, false),
                ("it met another shot", 49.97, "358.86", 49.92, "ImpactNegate", true, false), ("it did not end", 49.97, "358.86", 49.92, "", false, false),
                ("it had not turned before", 49.97, "358.86", 49.5, "", true, false), ("it ended much earlier", 49.7, "358.86", 49.65, "", true, false),
                ("a step too far on", 49.97, "359.40", 49.92, "", true, false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(50, "cos", "900", "SpinningAirBurst", "358.64", "-252.50"));
                s.Host.Add(New(50, "atk", "900", "-", "WindArcherChargedArrow", "358.64", "-252.50"));
                s.Host.Add(New(50.002, "cos", "901", "WindWallHitEffect", "358.68", "-252.51"));
                s.Guest.Add(New(turnAt, "cos", "900", "SpinningAirBurst", "358.52", "-252.46"));
                if (end) s.Guest.Add(New(endAt, "cos", "901", "WindWallHitEffect", endX, "-252.56"));
                if (sound != "") s.Guest.Add(New(endAt, "snd", "900", sound, endX, "-252.56", "1", "1", "0"));
                Sort(s);
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // moments-random-fight 2026-12-30_09-21-49, 108.2 s: the wall came first on the host. In soak-versus-4p 2026-12-29_07-31-13, 549.7 s, it is the host that turned once more.
        [Test]
        private static void TheLastTurnOfAnAirChannelsArrowMayComeOrNotAtTheWall()
        {
            foreach (bool onHost in new[] { false, true })
                foreach (var (what, strikeAt, x, endsThere, endX, alsoThere, fine) in new[]
                {
                    ("as it was", 50.023, "101.89", true, "101.93", false, true), ("well before the wall", 49.95, "101.89", true, "101.93", false, false),
                    ("not at the wall", 50.023, "101.40", true, "101.93", false, false), ("the other arrow never ended", 50.023, "101.89", false, "101.93", false, false),
                    ("it ended elsewhere", 50.023, "101.89", true, "103.00", false, false), ("the other screen struck as often, elsewhere", 50.023, "101.89", true, "101.93", true, false),
                })
                {
                    var s = new Session(0);
                    var (more, less) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    foreach (var side in new[] { more, less }) side.Add(New(49.6, "atk", "900", "w0", "AirChannelDash", "100.00", "95.00"));
                    more.Add(New(strikeAt, "atk", "901", "w0", "AirChannelDash", x, "100.00"));
                    more.Add(New(50.023, "cos", "902", "WindWallHitEffect", "101.89", "100.05"));
                    if (endsThere) less.Add(New(50, "cos", "902", "WindWallHitEffect", endX, "100.05"));
                    if (alsoThere) less.Add(New(50, "atk", "901", "w0", "AirChannelDash", "108.00", "100.00"));
                    Sort(s);
                    var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                    T.Check((found.Count == 0) == fine, $"{what}, more on the {(onHost ? "host" : "guest")}: {string.Join(" | ", found.Select(m => m.Text))}");
                }
        }

        private static void Sort(Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
        }

        // The same run, 159.6 s: a super knight in its leap, struck as its armour went.
        [Test]
        private static void AKnightThatIsStruckAsItsArmourGoesFlashesOnOneScreenOnly()
        {
            foreach (var (what, armourHere, armourThere, blowThere, fine) in new[]
            {
                ("as it was", 50.0, 50.06, 49.96, true), ("it had no armour on the guest", 0, 50.06, 49.96, false),
                ("its armour was long gone", 49.8, 50.06, 49.96, false), ("the host's was struck after its armour", 50.0, 49.94, 49.96, false),
                ("no armour on the host", 50.0, 0, 49.96, false), ("it was struck two pictures before", 50.0, 50.06, 49.96, false),
            })
            {
                var s = new Session(0);
                foreach (var (screen, armour, blow) in new[] { (s.Host, armourThere, blowThere), (s.Guest, armourHere, 50.001) })
                {
                    if (armour > 0) screen.Add(New(armour, "cos", "900", "ArmorDissipateEffect", "376.00", "-279.00"));
                    screen.Add(New(blow, "hit", "e900", "8", "0", "w0"));
                }
                s.Guest.Add(New(what.EndsWith("before") ? 50.021 : 50.001, "cos", "901", "Flash.e900", "376.00", "-278.49"));
                Sort(s);
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("Flash.e900")).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // The same run, 209.7 s: the test put the wizards 18 units from a dove that flew.
        [Test]
        private static void ADoveIsGoneSoonerOnOneScreenAsAWizardIsPutElsewhere()
        {
            foreach (var (what, prefab, state, putAt, putX, longer, fine) in new[]
            {
                ("as it was", "Dove", "Fly", 50.0, "18.50", 11, true), ("nobody was put elsewhere", "Dove", "Fly", 0, "18.50", 11, false),
                ("long before", "Dove", "Fly", 49.0, "18.50", 11, false), ("close by", "Dove", "Fly", 50.0, "9.00", 11, false),
                ("much further", "Dove", "Fly", 50.0, "30.00", 11, false), ("another enemy", "Ghoul", "Fly", 50.0, "18.50", 11, false),
                ("it did not fly", "Dove", "Hurt", 50.0, "18.50", 11, false), ("it stayed for much longer", "Dove", "Fly", 50.0, "18.50", 40, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(48, "esp", "900", prefab, "0.00", "0.00"));
                    screen.Add(New(49, "est", "900", state));
                    int steps = 20 + (screen == s.Host ? longer : 0);
                    for (int i = 0; i <= steps; i++) screen.Add(New(48 + i * 0.1, "ene", "900", "0.00", "0.00", "1", state, "1", "Fly"));
                    screen.Add(New(48.05 + steps * 0.1, "edie", "900"));
                }
                if (putAt > 0) s.Host.Add(New(putAt, "apart", "wizard", "7", "1", "1.00", "0.00", putX, "0.00"));
                Sort(s);
                var found = Compare(s).Mismatches.Where(m => m.Kind is "ene" or "edie" && m.Text.Contains("900")).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Kind + " " + m.Text))}");
            }
        }

        // The same run, 290.4 s: an orb that was woken in a frame of 74 ms of the host.
        [Test]
        private static void ThePictureOfOneThatIsWokenInALongFrameIsFirstSeenFurtherOn()
        {
            foreach (var (what, frame, wakes, from, fine) in new[]
            {
                ("as it was", 74, true, "0.03", true), ("no long frame", 0, true, "0.03", false), ("it was not woken then", 74, false, "0.03", false),
                ("further than the frame", 74, true, "0.09", false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool late = screen == s.Host;
                    screen.Add(New(48, "esp", "900", "OrbRevolveFamiliar", "1.00", "2.00"));
                    if (wakes) screen.Add(New(50, "wake", "900"));
                    screen.Add(New(late ? 50.012 : 50.116, "est", "900", "Roam")); // so near that the host's picture counts as of this state
                    if (late && frame > 0) screen.Add(New(50, "feel", "-", "hitchMs", frame.ToString()));
                    screen.Add(New(51.6, "pic", "e900", "Idle", late ? from : "0.00", late ? "0.84" : "0.80", "1600", "1600"));
                    screen.Add(New(52, "edie", "900"));
                }
                Sort(s);
                var c = ComparePictures(s, r => r.BeginMs = 0);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("the picture Idle began at")) != fine, $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // versus-match-chaos 2027-01-01_06-52-30, 72.6 s: the frame after the long one worked for 25 ms before it woke the ghoul. The row about the long one comes with the waking, and is put back to its end.
        [Test]
        private static void OneThatIsWokenLateInTheFrameAfterALongOne()
        {
            foreach (var (what, told, from, fine) in new[] { ("as recorded", 51.613, "0.23", true), ("further than the frame", 51.613, "0.33", false), ("told long before", 51.5, "0.23", false) })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool late = screen == s.Guest;
                    screen.Add(New(48, "esp", "900", "Ghoul", "1.00", "2.00"));
                    if (late)
                    {
                        screen.RemoveAll(e => e.T > Session.T0 + (long)(1000 * told) - 142 && e.T < Session.T0 + (long)(1000 * told) - 25);
                        screen.Add(New(told - 0.142, "feel", "-", "snapDist", "0.17"));
                        screen.Add(New(told - 0.025, "feel", "-", "snapDist", "0.17"));
                        screen.Add(New(told, "feel", "-", "hitchMs", "117.19"));
                    }
                    screen.Add(New(late ? 51.617 : 51.5, "wake", "900"));
                    screen.Add(New(late ? 51.628 : 51.513, "est", "900", "Chase"));
                    screen.Add(New(late ? 51.647 : 51.517, "pic", "e900", "IdleDown", late ? from : "0.03", late ? from == "0.23" ? "0.28" : "0.38" : "0.06", late ? "26" : "17", late ? "30" : "17", "0.00", "517"));
                    screen.Add(New(52.6, "pic", "e900", "IdleDown", "0.00", "0.97", "500", "500", "0.00", "517")); // says how long the picture is
                    screen.Add(New(53, "edie", "900"));
                }
                Sort(s);
                var c = ComparePictures(s, r => r.BeginMs = 0);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("the picture Idle began at")) != fine, $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}; {string.Join(", ", c.Excused.Select(e => e.Rule))}");
            }
        }

        // The game sets such a picture back in every frame while a boss winds up. On the guest one frame of it ran on as the boss fell
        // (last-boss-3 2026-12-28_03-02-17, 57.1 s).
        [Test]
        private static void HowFastAPictureOfOneDrawingGoesIsNobodySees()
        {
            Clean(ComparePictures(Winds(431, "25.86")), "one drawing");
            var c = ComparePictures(Winds(431, "1.05"));
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("the picture IdleArmsCrossed went 4.27 times through in a second on the guest, 0.00 on the host"),
                "of several drawings: " + string.Join(" | ", c.Mismatches.Select(c.Sentence)));

            // The first one tells how long the picture is, the second is the one that stood still on the host.
            Session Winds(int ms, string rounds)
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(50, "esp", "900", "FinalBoss", "1.00", "2.00"));
                    screen.Add(New(50, "est", "900", "Ready"));
                    screen.Add(New(50.431, "pic", "e900", "IdleArmsCrossed", "0.00", rounds, ms.ToString(), ms.ToString()));
                    screen.Add(New(51.248, "pic", "e900", "IdleArmsCrossed", "0.00", screen == s.Guest ? "0.99" : "0.00", "232", "248"));
                    screen.Add(New(51.3, "edie", "900"));
                }
                return s;
            }
        }

        // A shot of the guest's own wizard that the host never had flies with its smoke until the guest knows, and goes out in a blast.
        [Test]
        private static void TheEffectsOfAShotThatWasTakenBack()
        {
            foreach (var (what, back, x, at, fine) in new[]
            {
                ("taken back", "w1", "1.20", 50.08, true), ("never taken back", "", "1.20", 50.08, false), ("another wizard's", "w0", "1.20", 50.08, false),
                ("somewhere else", "w1", "9.00", 50.08, false), ("after it went out", "w1", "1.20", 50.15, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "atk", "777", "w1", "ShootFireball", "1.00", "2.00"));
                s.Guest.Add(New(at, "cos", "900", "Glitter", x, "2.00"));
                if (back != "") s.Guest.Add(New(50.08, "back", back, "Fireball", "0.08", "there"));
                s.Guest.ByTime();
                T.Check(GuestOnlyCaught(s) != fine, what);
            }
        }

        // cast-back-seekers 2026-12-30_00-38-31, 12.5 s, and cast-back-minions 00-42-34, 13.1 s: a blow stopped the host's cast, and the guest's helpers went out at its word.
        [Test]
        private static void HelpersOfAStoppedCastThatWereTakenBack()
        {
            foreach (var (what, who, name, shown, made, words, x, fine) in new[]
            {
                ("taken back", "w1", "LightningMinion", "0.16", "1", 2, "1.00", true), ("never taken back", "w1", "LightningMinion", "0.16", "1", 0, "1.00", false),
                ("one of the two stayed", "w1", "LightningMinion", "0.16", "1", 1, "1.00", false), ("another wizard's", "w0", "LightningMinion", "0.16", "1", 2, "1.00", false),
                ("another thing", "w1", "ThunderSeeker", "0.16", "1", 2, "1.00", false), ("it had ended by itself", "w1", "LightningMinion", "0.16", "0", 2, "1.00", false),
                ("there for two seconds", "w1", "LightningMinion", "2.00", "1", 2, "1.00", false), ("a flash elsewhere", "w1", "LightningMinion", "0.16", "1", 2, "9.00", false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "cos", "900", "LightningHitEffect", x, "2.00"));
                s.Guest.Add(New(50, "min", "1", "LightningMinionPlayer1", "1.00", "1.00"));
                s.Guest.Add(New(50, "min", "2", "LightningMinionPlayer1", "1.00", "2.00"));
                for (int i = 0; i < words; i++) s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "gone", who, name, "UseLightningMinion", shown, made));
                s.Guest.ByTime();
                T.Check(!Compare(s).Mismatches.Any(m => m.Kind is "min" or "cos") == fine, what);
            }
        }

        // fault-lossy-5 2026-12-30_00-18-43, 69.8 s: the guest's own wizard shook at two pillars that held the host's.
        [Test]
        private static void AGuestsOwnWizardThatShakesAlone()
        {
            foreach (var (what, who, own, host, fine) in new[]
            {
                ("as in the run", "w1", "17", "0", false), ("thrown to and fro on both", "w1", "17", "9", true), ("a few steps", "w1", "5", "0", true), ("calm", "w1", "0", "0", true),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(50, "move", who, "6.00", host, "0.02", "0.00", "20", "0", "0", "0", "6.00"));
                s.Guest.Add(New(50, "move", who, "6.00", own, "0.08", "0.00", "20", "0", "0", "0", "6.00"));
                T.Check(!Compare(s).Mismatches.Any(m => m.Kind == "move" && m.Text.Contains("own wizard")) == fine, what);
            }
        }

        // fault-wan-200+fps120 2027-01-01_10-58-16, 62.6 s
        [Test]
        private static void ACopyThatTremblesWhereItRunsOnTheSpot()
        {
            foreach (var (what, longest, there, goesOn, state, clean) in new[]
            {
                ("as in the run", "0.02", 43.05, 0.0, "Run", true), ("steps that are seen", "0.06", 43.05, 0.0, "Run", false), ("its player runs on", "0.02", 43.05, 0.2, "Run", false),
                ("at another place", "0.02", 43.6, 0.0, "Run", false), ("it only stands", "0.02", 43.05, 0.0, "Idle", false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move" || e.Kind == "wiz" && e.T > Session.T0 + 49000 && e.T < Session.T0 + 52000);
                for (int t = 40; t < 60; t++)
                {
                    s.Host.Add(New(t, "move", "w0", "8.00", "0", "0.00", "0.00", "20", "0", "0", "0", "0.00"));
                    s.Guest.Add(New(t + 0.1, "move", "w0", "8.00", t == 51 ? "17" : "0", t == 51 ? longest : "0.00", "0.00", "20", "0", "0", "0", "0.00"));
                }
                for (int i = 0; i < 9; i++)
                {
                    s.Host.Add(New(50.15 + i * 0.1, "wiz", "0", Session.N(1.95 + i * goesOn), Session.N(there), "90", state, "3", "RunRight"));
                    s.Guest.Add(New(50.2 + i * 0.1, "wiz", "0", "1.88", i % 2 == 0 ? "43.08" : "43.11", "90", state, "3", "RunRight"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: {c.Mismatches.FirstOrDefault(m => m.Kind == "move")?.Text}");
                T.Check(c.Excused.Any(e => e.Rule == "TremblesWhereBothRunOnTheSpot") == clean, what);
                T.Check(c.Motions[0].Copy.Seconds >= 15, $"{what}: that second counts for all else: {c.Motions[0].Copy}");
            }
        }

        // cast-back-sword 2026-12-29_15-43-10, 12.4 s: strike, sound, effect in one frame, 6 ms from the first to the last.
        [Test]
        private static void TheEffectOfATakenBackStrikeInASlowFrame()
        {
            foreach (var (what, at, between, x, gone, fine) in new[]
            {
                ("as in the run", 50.006, 50.003, "1.00", true, true), ("nothing written between", 50.006, 0, "1.00", true, false), ("another place", 50.006, 50.003, "1.50", true, false),
                ("never taken back", 50.006, 50.003, "1.00", false, false), ("a frame later", 50.017, 50.003, "1.00", true, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "atk", "777", "w1", "UseLightningSword", "1.00", "2.00"));
                if (between > 0) s.Guest.Add(New(between, "feel", "-", "offDist", "1.02"));
                s.Guest.Add(New(at, "cos", "900", "Glitter", x, "2.00"));
                if (gone) s.Guest.Add(New(50.19, "gone", "w1", "LightningSword", "UseLightningSword", "0.19", "1"));
                s.Guest.ByTime();
                T.Check(GuestOnlyCaught(s) != fine, what);
            }
        }

        // stun-edge-versus 2026-12-28_16-12-35, 52.5 s: the third screen's copy cast a fireball that the host refused a moment later. Its smoke began before the shot went out.
        [Test]
        private static void TheTrailOfAFriendsShotThatWasTakenBack()
        {
            foreach (var (what, shot, back, at, fine) in new[]
            {
                ("as in the run", true, "there", 50.062, true), ("never taken back", true, "", 50.062, false), ("it had flown its whole way", true, "ended", 50.062, false),
                ("after it went out", true, "there", 50.09, false), ("a strike without a shot", false, "there", 50.062, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "atk", "777", "w0", "ShootFireball", "1.00", "2.00"));
                if (shot) s.Guest.Add(New(50.003, "prj", "778", "w0", "Fireball", "1.00", "2.00"));
                s.Guest.Add(New(at, "cos", "900", "Glitter", "1.00", "2.00"));
                if (back != "") s.Guest.Add(New(50.07, "back", "w0", "Fireball", "0.07", back));
                s.Guest.ByTime();
                T.Check(GuestOnlyCaught(s) != fine, what);
            }
        }

        // stun-edge-versus 2026-12-28_17-33-58, 31.7 s: the word that the fireball never was came in a frame of 88 ms and was written down at its end. The frames count the
        // ball 0.07 s old, the clock on the wall 0.134 s.
        [Test]
        private static void AShotTakenBackAtTheEndOfALongFrame()
        {
            foreach (var (what, frameEnds, frameMs, age, at, fine) in new[]
            {
                ("as in the run", 50.149, "88.28", "0.07", 50.06, true), ("no long frame", 0, "", "0.07", 50.06, false),
                ("the long frame was over before", 50.120, "88.28", "0.07", 50.06, false), ("it began after the word", 50.230, "88.28", "0.07", 50.06, false),
                ("another ball, made later", 50.149, "88.28", "0.02", 50.06, false), ("smoke after it went out", 50.149, "88.28", "0.07", 50.145, false),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "atk", "777", "w1", "ShootFireball", "1.00", "2.00"));
                s.Guest.Add(New(at, "cos", "900", "Glitter", "1.00", "2.00"));
                s.Guest.Add(New(50.134, "back", "w1", "Fireball", age, "there"));
                if (frameMs != "") s.Guest.Add(New(frameEnds, "feel", "-", "hitchMs", frameMs));
                s.Guest.ByTime();
                T.Check(GuestOnlyCaught(s) != fine, what);
            }
        }

        // stun-edge lets the blow come after the press was passed on: the third screen's copy starts the dash before it can know.
        [Test]
        private static void ACopyThatDashedBeforeTheHeldBlow()
        {
            foreach (var (what, wizard, from, shift, fine) in new[]
            {
                ("said", "0", 49.95, 3.0, true), ("not said", "", 49.95, 3.0, false), ("of another wizard", "1", 49.95, 3.0, false),
                ("said long before", "0", 47.0, 3.0, false), ("further than any dash", "0", 49.95, 40.0, false),
            })
            {
                var s = new Session(0);
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= At(50) && e.T <= At(50.2)))
                    e.F[1] = Session.N(double.Parse(e.F[1], System.Globalization.CultureInfo.InvariantCulture) + shift);
                if (wizard != "")
                {
                    s.Host.Add(New(from, "apart", "press", wizard, "1"));
                    s.Host.Add(New(from + 0.08, "apart", "press", wizard, "0"));
                }
                s.Host.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "wiz").Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // stun-edge 2026-12-29_15-53-31, 37.2 s: the press was held for 115 ms, and for so long the player's own dash went on. Places and times are the recording's.
        [Test]
        private static void AnOwnDashIntoTheHeldBlow()
        {
            var home = new[] { 2.7, 3.86, 2.16, 1.73, 0.01 };
            foreach (var (what, wizard, heldFrom, state, hurtMs, off, clean) in new[]
            {
                ("as it was", "1", -115, "Dash", 16, home, true), ("another dash", "1", -115, "IceDash", 16, home, true),
                ("nobody held the press", "", -115, "Dash", 16, home, false), ("another wizard's press", "0", -115, "Dash", 16, home, false),
                ("held long before", "1", -3000, "Dash", 16, home, false), ("no dash", "1", -115, "ShootFireball", 16, home, false),
                ("the blow was heard too late", "1", -115, "Dash", 120, home, false), ("no blow here", "1", -115, "Dash", 0, home, false),
                ("further than it can have come", "1", -115, "Dash", 16, new[] { 2.7, 7.5, 4.0, 1.7, 0.01 }, false),
                ("it stays there", "1", -115, "Dash", 16, new[] { 2.7, 3.86, 3.86, 3.86, 3.86 }, false),
                ("it goes on", "1", -115, "Dash", 16, new[] { 2.7, 3.86, 4.2, 4.6, 0.01 }, false),
                ("it comes home too slowly", "1", -115, "Dash", 16, new[] { 2.7, 3.86, 3.8, 3.7, 3.6, 3.5, 3.4, 3.3, 3.2 }, false),
            })
            {
                var s = new Session { TripMs = 5 }; // as between games on one computer
                long blow = At(50);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                s.Guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > blow - 40 && e.T < blow + 33 * off.Length);
                Replace(s.Host, "1", blow, (0, "Hurt"), (300, "Idle"));
                Replace(s.Guest, "1", blow - 85, hurtMs == 0 ? new[] { (0, state), (400, "Idle") } : new[] { (0, state), (85 + hurtMs, "Hurt"), (400, "Idle") });
                for (int i = 0; i < off.Length; i++) s.Guest.Add(New(50 + (i * 33 - 16) / 1000.0, "wiz", "1", Session.N(5 + off[i]), "5.00", "100", i == 0 ? state : "Hurt", "1"));
                if (wizard != "")
                {
                    s.Host.Add(New(50 + heldFrom / 1000.0, "apart", "press", wizard, "1"));
                    s.Host.Add(New(50 + (heldFrom < -1000 ? heldFrom + 100 : 0) / 1000.0, "apart", "press", wizard, "0"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "wiz").Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == clean, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // stun-edge 2026-12-30_07-10-35, 39.5 s: held for 177 ms by a host in long frames. The dash was over here and its slide had begun as the blow came.
        [Test]
        private static void AHeldPressMayOutlastTheDash()
        {
            foreach (var (what, wizard, state, then, struck, clean) in new[]
            {
                ("as it was", "1", "Dash", "PlayerSlide", true, true), ("nobody held the press", "", "Dash", "PlayerSlide", true, false),
                ("another wizard's press", "0", "Dash", "PlayerSlide", true, false), ("no dash", "1", "ShootFireball", "PlayerSlide", true, false),
                ("a cast after the dash", "1", "Dash", "ShootFireball", true, false), ("no blow here", "1", "Dash", "PlayerSlide", false, false),
            })
            {
                var s = new Session { TripMs = 5 };
                long blow = At(50);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                s.Guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > blow - 140 && e.T < blow + 150);
                Replace(s.Host, "1", blow - 146, (146, "Hurt"), (429, "Idle"));
                Replace(s.Guest, "1", blow - 146, struck ? new[] { (0, state), (139, then), (157, "Hurt"), (424, "Idle") } : new[] { (0, state), (139, then), (424, "Idle") });
                foreach (var (ms, off, shows) in new[] { (-128, 0.77, state), (-79, 2.71, state), (-15, 4.66, state), (-5, 5.05, then), (14, 5.09, "Hurt"), (60, 3.40, "Hurt"), (93, 0.6, "Hurt"), (126, 0.01, "Hurt") })
                    s.Guest.Add(New(50 + ms / 1000.0, "wiz", "1", Session.N(5 + off), "5.00", "100", shows, "1"));
                if (wizard != "")
                {
                    s.Host.Add(New(50 - 0.177, "apart", "press", wizard, "1"));
                    s.Host.Add(New(50, "apart", "press", wizard, "0"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind is "wst" or "wiz").Select(m => m.Text).ToList();
                T.Check((found.Count == 0) == clean, $"{what}: {string.Join(" | ", found)}");
            }
        }

        // stun-edge plays one stun at a quarter of its speed on the guests' screens and says so.
        [Test]
        private static void AStunThatTheTestSlowsDownIsNotJudgedBySpeed()
        {
            foreach (var (what, slot, from, to, clip, rounds, fine) in new[]
            {
                ("said", "0", -1.0, 1.0, "HurtRight", "0.30", true), ("not said", "", 0.0, 0.0, "HurtRight", "0.30", false),
                ("another wizard", "1", -1.0, 1.0, "HurtRight", "0.30", false), ("over before", "0", -3.0, -1.0, "HurtRight", "0.30", false),
                ("over in the middle of it", "0", -1.0, -0.1, "HurtRight", "0.30", false), ("never over", "0", -1.0, -9.0, "HurtRight", "0.30", false),
                ("another picture", "0", -1.0, 1.0, "ForehandRight", "0.30", false), ("faster", "0", -1.0, 1.0, "HurtRight", "2.00", false),
            })
            {
                var s = new Session(0);
                var here = OnePicture(s);
                var there = s.Host.First(e => e.Kind == "pic" && e.Key == "w0" && e.T >= At(45));
                here.F[0] = there.F[0] = clip;
                here.F[2] = rounds;
                double at = (here.T - At(0)) / 1000.0;
                if (slot != "") s.Guest.Add(New(at + from, "apart", "stun", slot, "1"));
                if (slot != "" && to > from) s.Guest.Add(New(at + to, "apart", "stun", slot, "0"));
                bool told = ComparePictures(s).Mismatches.Any(m => m.Text.Contains("times through in a second"));
                T.Check(told != fine, what);
            }
        }

        // cast-back slows a cast down on the host's screen, cast-cut on the guest's, and that screen says so.
        [Test]
        private static void ACastThatTheTestSlowsDownIsNotJudgedBySpeed()
        {
            foreach (bool onHost in new[] { false, true })
                foreach (var (what, slot, from, to, slower, fine) in new[]
                {
                    ("said", "0", -1.0, 0.02, true, true), ("not said", "", 0.0, 0.0, true, false), ("another wizard", "1", -1.0, 1.0, true, false),
                    ("over before", "0", -3.0, -1.0, true, false), ("over in the middle of it", "0", -1.0, -0.1, true, false), ("never over", "0", -1.0, -9.0, true, false),
                    ("begun in the middle of it", "0", -0.1, 1.0, true, false), ("the other screen is the slower one", "0", -1.0, 1.0, false, false),
                })
                {
                    var s = new Session(0);
                    var guests = OnePicture(s);
                    var hosts = s.Host.First(e => e.Kind == "pic" && e.Key == "w0" && e.T >= At(45));
                    (onHost == slower ? hosts : guests).F[2] = "0.30";
                    var screen = onHost ? s.Host : s.Guest;
                    double at = ((onHost ? hosts : guests).T - At(0)) / 1000.0;
                    if (slot != "") screen.Add(New(at + from, "apart", "cast", slot, "1"));
                    if (slot != "" && to > from) screen.Add(New(at + to, "apart", "cast", slot, "0"));
                    screen.ByTime();
                    bool told = ComparePictures(s).Mismatches.Any(m => m.Text.Contains("times through in a second"));
                    T.Check(told != fine, $"{what}, {(onHost ? "host" : "guest")}");
                }
        }

        [Test]
        private static void PicturesOfAnotherSpeed()
        {
            PictureLimit("slower", r => r.SpeedPercent = 20, s => OnePicture(s).F[2] = "0.77", s => OnePicture(s).F[2] = "0.72", "times through in a second on the guest");
            PictureLimit("faster", r => r.SpeedPercent = 20, s => OnePicture(s).F[2] = "1.18", s => OnePicture(s).F[2] = "1.23", "times through in a second on the guest");
            // An earth mage that throws, and one whose rock broke in its hand (rooms-earth-1 2026-12-28_01-13-14, 93.0 s): one frame more or less says nothing.
            var mage = new Session(0);
            foreach (var one in new[] { OnePicture(mage), mage.Host.First(e => e.Kind == "pic" && e.Key == "w0" && e.T >= At(45)) }) (one.F[2], one.F[3], one.F[4]) = ("1.05", "520", "520");
            Clean(ComparePictures(mage), "both throw");
            OnePicture(mage).F[2] = "0.11";
            T.Check(ComparePictures(mage).Mismatches.Any(m => m.Text.Contains("went 0.21 times through in a second on the guest, 2.02 on the host")), "one does not");
            // Held still for longer on one screen, so slower on the whole: its hand is not.
            OnePicture(mage).F[3] = "580";
            Clean(ComparePictures(mage), "not equally long");
            // Of a few frames nobody can tell.
            var s = new Session(0);
            var p = OnePicture(s);
            (p.F[2], p.F[3]) = ("0.10", "199");
            Clean(ComparePictures(s, r => r.SpeedPercent = 20), "too short");
        }

        // A walk that goes on for 2 s on both screens, and begins again on one of them.
        private static void Walk(List<Ev> screen, params double[] restarts)
        {
            double from = 45;
            screen.RemoveAll(e => e.Kind == "pic" && e.Key == "w0" && e.T >= At(44) && e.T <= At(48)); // one picture at a time
            foreach (double to in restarts.Append(47))
            {
                int ms = (int)Math.Round((to - from) * 1000);
                screen.Add(new Ev { T = At(to), Kind = "pic", Key = "w0", F = new[] { "RunRight", "0.00", Session.N(ms / 1000.0), ms.ToString(), ms.ToString() } });
                from = to;
            }
            screen.ByTime();
        }

        [Test]
        private static void PicturesThatBeginAgain()
        {
            PictureLimit("again", r => r.JudgeAgain = true, s => { Shake(s.Host, 46); Shake(s.Guest, 46.25); }, s => { Shake(s.Host); Shake(s.Guest, 46); },
                "the picture Shake began again on the guest, on the host it went on");
            var other = new Session(0);
            Shake(other.Host, 46);
            Shake(other.Guest);
            var c = ComparePictures(other, r => r.JudgeAgain = true);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("began again on the host, on the guest it went on"), "on the host only");
            T.Check(c.Clips["other wizards"].AgainOnHost == 1 && c.Clips["other wizards"].AgainOnGuest == 0, "counted by screen");

            // The game begins a walk anew with each turn: once is no fault, twice in a second is one.
            var turned = new Session(0);
            Walk(turned.Host);
            Walk(turned.Guest, 46);
            Clean(ComparePictures(turned), "a turn");
            turned = new Session(0);
            Walk(turned.Host);
            Walk(turned.Guest, 45.8, 46.4);
            T.Check(ComparePictures(turned).Mismatches.Count(m => m.Text.Contains("the picture Run began again on the guest")) == 2, "a walk that stutters");

            // Aqua Beam sets its picture to 0.6 as it has come to 0.62 of a second. Whatever else is set back is told.
            foreach (var (what, clip, from, onHost, onGuest, again, unseen) in new[]
            {
                ("as recorded", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, true), ("as far as it comes", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, true), ("farther than it comes", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false), ("to another place", "PBAoEUp", "0.61", "UseAquaBeam", "UseAquaBeam", 0, false),
                ("from farther", "PBAoEUp", "0.55", "UseAquaBeam", "UseAquaBeam", 0, false), ("another picture", "Shake", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                ("another cast on the guest", "PBAoEUp", "0.60", "UseAquaBeam", "UseWaterBall", 0, false), ("another cast on the host", "PBAoEUp", "0.60", "UseWaterBall", "UseAquaBeam", 0, false),
                ("twice", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 1, false),
                ("after a long frame from 0.70", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, true), ("after a long frame from 0.80", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                ("without a long frame from 0.70", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                // moments-random 2026-12-31_20-12-31, 24.0 s: a picture of some 20 ms.
                ("without a long frame from 0.64", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, true), ("without a long frame from 0.65", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                // moments-random 2026-12-31_01-53-58, 24.2 s, and the two casts of soak-coop-3p 2026-12-30_08-35-52, 1283.1 s.
                ("slow frame, from 0.65", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, true), ("slow frame, from 0.72", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                ("slow frame long before, from 0.65", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false), ("slow frame of the host, from 0.65", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                // moments-random 2026-12-31_16-02-11, 24.3 s: from 0.67 there, of a picture of 0.5 s; the one here lasts a second.
                ("slow frame, a picture sooner, from 0.66", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, true), ("slow frame, two pictures sooner, from 0.66", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 0, false),
                ("once in each of two casts", "PBAoEUp", "0.60", "UseAquaBeam", "UseAquaBeam", 1, true),
            })
            {
                var set = new Session(0);
                Shake(set.Host);
                Shake(set.Guest, again == 0 ? new[] { 45.62 } : new[] { 45.62, 46.0 });
                var later = set.Guest.First(e => e.Kind == "pic" && e.F[0] == "Shake" && e.T > At(45.7));
                (later.F[1], later.F[2]) = (from, "3.40"); // half a second long, as in the game
                // spells-water 2026-12-28_15-02-52, 245.5 s: 0.63.
                if (what.Contains("comes")) set.Guest.Last(e => e.Kind == "pic" && e.F[0] == "Shake" && e.T < later.T).F[2] = what.StartsWith("as") ? "0.63" : "0.66";
                if (what.Contains("long frame")) set.Guest.Last(e => e.Kind == "pic" && e.F[0] == "Shake" && e.T < later.T).F[2] = what[^4..];
                if (what.StartsWith("after")) set.Guest.Add(New(45.6, "feel", "-", "hitchMs", "55"));
                if (what.StartsWith("slow"))
                {
                    set.Guest.Last(e => e.Kind == "pic" && e.F[0] == "Shake" && e.T < later.T).F[2] = what[^4..];
                    (what.Contains("host") ? set.Host : set.Guest).Add(New(what.Contains("before") ? 45.3 : what.Contains("two pictures sooner") ? 45.565 : what.Contains("sooner") ? 45.589 : 45.604, "feel", "-", "slowMs", "33.56"));
                    if (what.Contains("sooner")) for (double t = 45.50; t < 45.585; t += 0.014) set.Guest.Add(New(t, "feel", "-", "frameMs", "16.70")); // else a silence before the row would take it (Recording.AsTheyEnded)
                }
                foreach (var (list, cast) in new[] { (set.Host, onHost), (set.Guest, onGuest) })
                {
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "Shake")) e.F[0] = clip;
                    list.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T >= At(44) && e.T <= At(48));
                    list.Add(New(44.9, "wst", "0", cast, cast));
                    if (what.StartsWith("once")) list.AddRange(new[] { New(45.8, "wst", "0", "Idle", "-"), New(45.82, "wst", "0", cast, cast) });
                    list.ByTime();
                }
                if (what.StartsWith("once"))
                {
                    var second = set.Guest.Last(e => e.Kind == "pic" && e.F[0] == clip && e.T > later.T);
                    (second.F[1], later.F[2]) = ("0.60", "0.62");
                }
                var told = ComparePictures(set, r => r.JudgeAgain = true).Mismatches;
                T.Check(told.Any(m => m.Text.Contains("began again")) != unseen, $"Aqua Beam, {what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }

            // The lightning boss sets GroundSlam to 0.5 as his net strikes (attack-meets 2026-12-28_09-59-50, 659.2 s: from 0.53).
            const string Net = "LightningBossShockNet";
            foreach (var (what, clip, before, from, onHost, onGuest, again, unseen) in new[]
            {
                ("as recorded", "GroundSlam", "0.53", "0.50", Net, Net, 0, true), ("to another place", "GroundSlam", "0.53", "0.52", Net, Net, 0, false),
                ("two frames on", "GroundSlam", "0.55", "0.50", Net, Net, 0, true), ("from farther", "GroundSlam", "0.56", "0.50", Net, Net, 0, false), ("another picture", "Stand", "0.53", "0.50", Net, Net, 0, false),
                ("another attack on the guest", "GroundSlam", "0.53", "0.50", Net, "LightningBossShrinkBox", 0, false),
                ("another attack on the host", "GroundSlam", "0.53", "0.50", "LightningBossShrinkBox", Net, 0, false), ("twice", "GroundSlam", "0.53", "0.50", Net, Net, 1, false),
            })
            {
                var set = new Session(0);
                Shake(set.Host);
                Shake(set.Guest, again == 0 ? new[] { 45.62 } : new[] { 45.62, 46.0 });
                var parts = set.Guest.Where(e => e.Kind == "pic" && e.F[0] == "Shake").ToList();
                parts[0].F[2] = before;
                (parts[1].F[1], parts[1].F[2]) = (from, "3.40");
                foreach (var (list, attack) in new[] { (set.Host, onHost), (set.Guest, onGuest) })
                {
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "Shake")) (e.Key, e.F[0]) = ("e3", clip);
                    list.Add(New(44.9, "est", "3", attack));
                    list.ByTime();
                }
                var told = ComparePictures(set, r => r.JudgeAgain = true).Mismatches;
                T.Check(told.Any(m => m.Text.Contains("GroundSlam began again") || m.Text.Contains("Stand began again")) != unseen, $"Shock Net, {what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }

            // A laser orb rests for one frame between its flight and its attack (attack-meets-4 2026-12-30_16-23-56, 42.6 s).
            foreach (var (what, restMs, playedMs, next, after, later, unseen) in new[]
            {
                ("as recorded", 23, 0, "Attack", "Attack", 0.29, true), ("in a state of its own", 23, 0, "Attack", "Hurt", 0.29, false), ("it rested on", 300, 280, "Attack", "Attack", 0.29, false),
                ("two drawings", 40, 23, "Attack", "Attack", 0.29, false), ("the copy's picture went on beyond it", 23, 0, "Attack", "Attack", 0.05, false),
            })
            {
                var set = new Session(0);
                foreach (var list in new[] { set.Host, set.Guest }) list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                double rest = 45.62, over = rest + restMs / 1000.0;
                set.Host.Add(New(43.9, "est", "3", "Move"));
                set.Host.Add(New(rest - 0.001, "est", "3", "Idle"));
                set.Host.Add(New(rest, "pic", "e3", "Idle", "0.00", "0.85", "1700", "1720", "0.01", "2000"));
                set.Host.Add(New(over - 0.001, "est", "3", next));
                set.Host.Add(New(over, "pic", "e3", "Idle", "0.00", "0.00", playedMs.ToString(), restMs.ToString(), "0.00", "2000"));
                set.Guest.Add(New(43.9, "est", "3", "Move"));
                set.Guest.Add(New(rest + later, "est", "3", after));
                set.Guest.Add(New(rest + 0.307, "pic", "e3", "Idle", "0.00", "0.98", "2000", "2020", "0.00", "2000"));
                set.Host.ByTime();
                set.Guest.ByTime();
                var told = ComparePictures(set, r => r.JudgeAgain = true).Mismatches;
                T.Check(told.Any(m => m.Text.Contains("Idle began again")) != unseen, $"a rest of one drawing, {what}: {string.Join(" | ", told.Select(m => m.Text))}");
            }

            void Shake(List<Ev> screen, params double[] restarts)
            {
                Walk(screen, restarts);
                foreach (var e in screen.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) e.F[0] = "Shake";
            }
        }

        // attack-meets 2026-12-28_12-19-07, 702.5 s: it holds the states of enemies back for 0.2 s, and the picture of two orbs began again 0.3 s later on the guest.
        [Test]
        private static void APictureThatBeginsAgainAsMuchLaterAsTheTestSays()
        {
            foreach (var (what, name, from, to, here, clean) in new[]
            {
                ("as recorded", "late", 44.0, 47.0, 46.02, true), ("not said", "", 0.0, 0.0, 46.02, false), ("over before", "late", 44.0, 45.5, 46.02, false),
                ("never over", "late", 44.0, 0.0, 46.02, false), ("later than it says", "late", 44.0, 47.0, 46.5, false), ("not on the guest", "late", 44.0, 47.0, 0.0, false),
                ("before the host's", "late", 44.0, 47.0, 45.22, false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at) in new[] { (s.Host, 45.62), (s.Guest, here) })
                {
                    Walk(list, at > 0 ? new[] { at } : new double[0]);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("e3", "Shake");
                    list.Add(New(44.9, "est", "3", "Idle"));
                }
                if (name != "") s.Guest.Add(New(from, "apart", name, "200", "1"));
                if (to > 0) s.Guest.Add(New(to, "apart", name, "200", "0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "AsLateAsTheTest") == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // attack-meets-2 2026-12-29_12-35-53, 357.1 s: the state of a laser orb was held for 0.2 s and began 17 ms before the test said that it was over, its picture 1 ms after that.
        [Test]
        private static void APictureOfAStateThatTheTestHeldMayFollowItsEnd()
        {
            foreach (var (what, enemy, heldState, held, state, over, clean) in new[]
            {
                ("as recorded", "3", "Shake", 45.742, 45.941, 45.958, true), ("the state itself just after the end", "3", "Shake", 45.742, 45.941, 45.935, true),
                ("nothing was held", "", "", 0.0, 45.941, 45.958, false), ("another enemy", "4", "Shake", 45.742, 45.941, 45.958, false),
                ("another state", "3", "Attack", 45.742, 45.941, 45.958, false), ("held after the end", "3", "Shake", 45.95, 45.941, 45.958, false), ("begun before it was held", "3", "Shake", 45.742, 45.941, 45.7, false),
                ("held longer than it says", "3", "Shake", 45.65, 45.941, 45.958, false), ("the picture long after its state", "3", "Shake", 45.742, 45.90, 45.92, false),
                ("no new state", "3", "Shake", 45.742, 0.0, 45.958, false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at, enters) in new[] { (s.Host, 45.638, 45.638), (s.Guest, 45.959, state) })
                {
                    Walk(list, at);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("e3", "Shake");
                    list.Add(New(44.9, "est", "3", "Shake"));
                    if (enters > 0) list.Add(New(enters, "est", "3", "Shake"));
                }
                s.Guest.Add(New(44, "apart", "late", "200", "1"));
                s.Guest.Add(New(over, "apart", "late", "200", "0"));
                if (enemy != "") s.Guest.Add(New(held, "held", enemy, heldState));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && (!clean || c.Excused.Any(e => e.Rule == "AsLateAsTheTest")), $"{what}: {rows.Count} {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // attack-meets-4 2026-12-30_00-29-04, 30.6 s: the news of the last boss's grab was held for 0.36 s, and his second stroke began a second after it on both screens.
        [Test]
        private static void APictureAsLongAfterAHeldStateIsTheTests()
        {
            foreach (var (what, heldState, state, picture, over, clean) in new[]
            {
                ("as recorded", "Shake", 44.96, 45.998, 44.96, true), ("nothing was held", "", 44.96, 45.998, 44.96, false), ("another state was held", "Attack", 44.96, 45.998, 44.96, false),
                ("the picture later than its state", "Shake", 44.96, 46.1, 44.96, false), ("the state later than the news", "Shake", 45.2, 46.238, 44.96, false), ("it never says the end", "Shake", 44.96, 45.998, 0.0, false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at, enters) in new[] { (s.Host, 45.638, 44.6), (s.Guest, picture, state) })
                {
                    Walk(list, at);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("e3", "Shake");
                    list.Add(New(43, "est", "3", "Idle"));
                    list.Add(New(enters, "est", "3", "Shake"));
                }
                s.Guest.Add(New(44.6, "apart", "news", "0", "1"));
                if (over > 0) s.Guest.Add(New(over, "apart", "news", "0", "0"));
                if (heldState != "") s.Guest.Add(New(44.68, "held", "3", heldState));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && (!clean || c.Excused.Any(e => e.Rule == "AsLateAsTheTest")), $"{what}: {rows.Count} {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // attack-meets 2026-12-28_16-14-50, 98.0 s: a super blob's second jump, 0.36 s later on a guest whose frames took 0.1 s.
        [Test]
        private static void APictureThatBeginsAgainLaterByLongFrames()
        {
            foreach (var (what, frame, here, again, clean) in new[]
            {
                ("as recorded", 144, 45.98, true, true), ("no long frame", 17, 45.98, true, false), ("later than that frame", 144, 46.12, true, false),
                ("without a new state", 144, 45.98, false, false), ("not on the guest", 144, 0.0, true, false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at) in new[] { (s.Host, 45.62), (s.Guest, here) })
                {
                    Walk(list, at > 0 ? new[] { at } : new double[0]);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("e3", "Attack");
                    list.Add(New(44.9, "est", "3", "Attack"));
                    if (at > 0 && again) list.Add(New(at, "est", "3", "Attack"));
                }
                s.Guest.Add(New(45.8, "feel", "-", "frameMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "LateInLongFrames") == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // helpers-4 2026-12-30_22-51-35, 69.4 s: between two strikes of a knight the host drew one picture of its run, the guest none: it stood still for 499 ms just then.
        [Test]
        private static void AStrikeAfterOneDrawingThatTheGuestLostInALongFrame()
        {
            foreach (var (what, frame, here, drawingMs, state, clean) in new[]
            {
                ("as recorded", 499, 46.17, 17, "Attack", true), ("no long frame", 17, 46.17, 17, "Attack", false), ("later than that frame", 499, 46.5, 17, "Attack", false),
                ("the host's enemy ran for a while", 499, 46.17, 60, "Attack", false), ("in another state on the host", 499, 46.17, 17, "Stagger", false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                Ev Pic(string clip, double from, double to) => new Ev { T = At(to), Kind = "pic", Key = "e3", F = new[] { clip, "0.00", Session.N(to - from), ((int)Math.Round((to - from) * 1000)).ToString(), ((int)Math.Round((to - from) * 1000)).ToString() } };
                double again = 45.62 + drawingMs / 1000.0;
                double next = here > 46.4 ? 47.3 : 46.56; // the strike after it, which was nearer to the guest's; it must not be that one's partner
                s.Host.AddRange(new[] { Pic("Attack", 45, 45.62), Pic("RunRight", 45.62, again), Pic("Attack", again, next), Pic("RunRight", next, next + 0.017), Pic("Attack", next + 0.017, 47.9), New(44.9, "est", "3", "Attack"), New(45.62, "est", "3", "Surround"), New(again, "est", "3", state),
                    New(next, "est", "3", "Surround"), New(next + 0.017, "est", "3", "Attack") });
                s.Guest.AddRange(new[] { Pic("Attack", 45, here), Pic("Attack", here, next), Pic("RunRight", next, next + 0.017), Pic("Attack", next + 0.017, 47.9), New(44.9, "est", "3", "Attack"), New(here, "est", "3", "Attack"),
                    New(next, "est", "3", "Surround"), New(next + 0.017, "est", "3", "Attack"), New(here, "feel", "-", "frameMs", frame.ToString()) });
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again on the guest")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "LateInLongFrames") == clean, $"{what}: {rows.Count} {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // store-stock 2026-12-30_21-08-39, 40.4 s: a mimic shook 379 ms later on a guest that had a frame of 514 ms. It is in one state all the while.
        [Test]
        private static void AMimicThatShakesLaterByALongFrame()
        {
            foreach (var (what, who, clip, state, frame, here, clean) in new[]
            {
                ("as recorded", "MimicEnemyLarge", "Shake", "Idle", 514, 45.999, true), ("no long frame", "MimicEnemyLarge", "Shake", "Idle", 17, 45.999, false),
                ("later than that frame", "MimicEnemyLarge", "Shake", "Idle", 514, 46.5, false), ("another enemy", "Knight", "Shake", "Idle", 514, 45.999, false),
                ("another picture", "MimicEnemyLarge", "Attack", "Idle", 514, 45.999, false), ("not as it waits", "MimicEnemyLarge", "Shake", "Attack", 514, 45.999, false),
                ("not on the guest", "MimicEnemyLarge", "Shake", "Idle", 514, 0.0, false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at) in new[] { (s.Host, 45.62), (s.Guest, here) })
                {
                    Walk(list, at > 0 ? new[] { at } : new double[0]);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("e3", clip);
                    foreach (var e in list.Where(e => e.Kind == "esp" && e.Key == "3")) e.F[0] = who;
                    list.Add(New(43, "est", "3", state));
                }
                s.Guest.Add(New(45.98, "feel", "-", "frameMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "LateInLongFrames") == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // helpers-1 2026-12-30_08-36-42, 110.5 s: a lightning minion rests for a frame each second. The guest's recorder waited 0.79 s for the disk, and showed the second rest that much later.
        [Test]
        private static void AHelperThatRestsAgainLaterByALongFrame()
        {
            foreach (var (what, frame, here, state, clean) in new[]
            {
                ("as recorded", 797, 46.569, "Idle", true), ("no long frame", 17, 46.569, "Idle", false), ("later than that frame", 200, 46.569, "Idle", false),
                ("in another state", 797, 46.569, "MoveToEnemy", false), ("not on the guest", 797, 0.0, "Idle", false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at) in new[] { (s.Host, 46.0), (s.Guest, here) })
                {
                    Walk(list, at > 0 ? new[] { at } : new double[0]);
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.Key == "w0" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("h50", "Idle");
                    list.Add(New(45, "hst", "h50", "Idle"));
                    if (at > 0) list.Add(New(at, "hst", "h50", ReferenceEquals(list, s.Guest) ? state : "Idle"));
                    list.Add(New(at > 0 ? at + 0.016 : 45.5, "hst", "h50", "FollowParent"));
                }
                s.Guest.Add(New(46.569, "feel", "-", "frameMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "LateInLongFrames") == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}; excused: {string.Join(" ", c.Excused.Select(e => e.Rule))}");
            }
        }

        // attack-meets 2026-12-28_16-14-50, 556.0 s: the test kept the resting earth boss still on the host, and his copy flexed once more.
        [Test]
        private static void ABossThatTheTestKeepsStillMayRestOnOnTheGuest()
        {
            foreach (var (what, enemy, from, to, state, clean) in new[]
            {
                ("as recorded", "3", 44.95, 46.5, "Idle", true), ("not said", "", 0.0, 0.0, "Idle", false), ("over before", "3", 44.95, 45.1, "Idle", false),
                ("never over", "3", 44.95, 0.0, "Idle", false), ("another boss", "4", 44.95, 46.5, "Idle", false), ("in an attack", "3", 44.95, 46.5, "Attack", false),
            })
            {
                var s = new Session(0);
                foreach (var (list, at) in new[] { (s.Host, new double[0]), (s.Guest, new[] { 45.62 }) })
                {
                    Walk(list, at);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("e3", "Flex");
                    list.Add(New(44.9, "est", "3", state));
                }
                if (enemy != "") s.Host.Add(New(from, "apart", "still", enemy, "1"));
                if (to > 0) s.Host.Add(New(to, "apart", "still", enemy, "0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "StoodStillOnTheHost") == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        // attack-meets-2 2026-12-29_01-03-09, 187.6 s: the air boss was kept still in his taunt, and his copy ended it.
        [Test]
        private static void ABossThatTheTestKeepsStillMayGoOnToAnotherPictureOnTheGuest()
        {
            foreach (var (what, enemy, to, state, clean) in new[]
            {
                ("as recorded", "3", 48.0, "Idle", true), ("not said", "", 0.0, "Idle", false), ("over before", "3", 45.2, "Idle", false),
                ("another boss", "4", 48.0, "Idle", false), ("in an attack", "3", 48.0, "Attack", false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest })
                    foreach (var e in list.Where(e => e.Kind == "ene" && e.Key == "3" && e.T >= At(44) && e.T <= At(49)))
                        e.F = new[] { e.F[0], e.F[1], e.F[2], state, "1", list == s.Guest && e.T >= At(46) && e.T <= At(47) ? "TauntEnd" : "Taunt" };
                if (enemy != "")
                {
                    s.Host.Add(New(45, "apart", "still", enemy, "1"));
                    s.Host.Add(New(to, "apart", "still", enemy, "0"));
                    s.Host.ByTime();
                }
                var rows = Compare(s).Mismatches.Where(m => m.Text.Contains("TauntEnd")).Select(m => m.Text).ToList();
                T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");
            }
        }

        // landing-press 2026-12-28_13-22-10, 27.9 s: the test keeps the guest's wizard falling 0.3 s longer, and it flew 12 units back 0.35 s after the host's.
        [Test]
        private static void AWizardThatTheTestKeepsFallingFliesBackThatMuchLater()
        {
            foreach (var (what, name, slot, from, to, back, clean) in new[]
            {
                ("as recorded", "fall", "1", 44.0, 46.5, 45.97, true), ("not said", "", "1", 0.0, 0.0, 45.97, false), ("over before", "fall", "1", 44.0, 45.5, 45.97, false),
                ("never over", "fall", "1", 44.0, 0.0, 45.97, false), ("for too long", "fall", "1", 43.0, 46.5, 45.97, false), ("another wizard", "fall", "0", 44.0, 46.5, 45.97, false),
                ("later than it says", "fall", "1", 44.0, 46.5, 46.3, false),
            })
            {
                var s = new Session(1);
                foreach (var (list, at) in new[] { (s.Host, 45.62), (s.Guest, back) })
                {
                    Walk(list, at);
                    list.RemoveAll(e => e.Key == "w1" && e.Kind == "pic");
                    foreach (var e in list.Where(e => e.Kind == "pic" && e.Key == "w0" && e.F[0] == "RunRight")) (e.Key, e.F[0]) = ("w1", "HurtUp");
                    list.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T >= At(44) && e.T <= At(48));
                    for (double t = 44; t <= 48; t += 0.05) list.Add(New(t, "wiz", "1", t < at ? "-6.00" : "6.00", "38.00", "500", "Idle", "2"));
                }
                if (name != "") s.Guest.Add(New(from, "apart", name, slot, "300", "1"));
                if (to > 0) s.Guest.Add(New(to, "apart", name, slot, "300", "0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                int picture = c.Mismatches.Count(m => m.Text.Contains("Hurt began again")), place = c.Mismatches.Count(m => m.Text.Contains("guest shows it at (-6.00"));
                T.Check((picture == 0) == clean && (place == 0) == clean, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "AsLateAsTheTest") == clean && (!clean || c.Excused.Any(e => e.Rule == "FallsLonger")), $"{what}: {string.Join(", ", c.Excused.Select(e => e.Rule))}");
            }
        }

        // The same run, 377.7 and 379.0 s: the test took one of three arrows off the bow of the guest's archer.
        [Test]
        private static void AnArrowThatTheTestTookAwayIsNotJudged()
        {
            foreach (var (what, told, enemy, shots, left) in new[] { ("announced", 50.05, "3", 1, 0), ("not announced", 0.0, "3", 1, 2), ("long before", 49.0, "3", 1, 2), ("of another enemy", 50.05, "5", 1, 2), ("two", 50.05, "3", 2, 2) })
            {
                var s = new Session(0);
                for (int i = 0; i < shots; i++)
                {
                    s.Host.Add(new Ev { T = At(50.001) + 40 * i, Kind = "prj", Key = "90" + i, F = new[] { "e3", "FireArrow", "300.00", "300.00" } });
                    s.Host.Add(new Ev { T = At(50.201) + 40 * i, Kind = "atk", Key = "90" + i, F = new[] { "e3", "FlameArcherFireArrow", "300.00", "300.00" } });
                }
                if (told > 0) s.Guest.Add(New(told, "apart", "taken", enemy, "1"));
                int judged = Compare(s).Mismatches.Count(m => m.Text.Contains("FireArrow"));
                T.Check(judged == left, $"{what}: {judged} judged instead of {left}");
            }
        }

        // The same run, 395.2 s: a coffin leapt on the host while the test kept the news back; and 376.7 s: an archer dashed off as it appeared, before its first sample.
        [Test]
        private static void ACopyStandsWhereTheLastNewsOrItsSpawnLeftIt()
        {
            foreach (var (what, held, spawnY, guestY, clean) in new[]
            {
                ("held", true, 9.0, 3.0, true), ("not held", false, 9.0, 3.0, false), ("held, but elsewhere", true, 9.0, 8.0, false),
                ("where it appeared", false, 3.0, 3.0, true), ("elsewhere than that", false, 3.0, 9.0, false),
            })
            {
                var s = new Session(0);
                bool spawned = spawnY < 9;
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(spawned ? 51.9 : 50, "esp", "900", "Coffin", "1.00", N(spawnY)));
                    list.Add(New(spawned ? 51.9 : 50, "est", "900", "Idle"));
                    for (int i = spawned ? 20 : 1; i < 60; i++)
                    {
                        double y = list == s.Host ? i < 18 ? 3 : -3 : i < 23 ? (i < 18 ? 3 : guestY) : -3;
                        if (!spawned || list == s.Guest || i > 20) list.Add(New(50 + i * 0.1, "ene", "900", "1.00", N(y), "50", "Idle", "2", "Idle"));
                    }
                    list.Add(New(56, "edie", "900"));
                }
                if (held) s.Guest.Add(New(51.75, "apart", "news", "0", "1"));
                if (held) s.Guest.Add(New(52.35, "apart", "news", "0", "0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var rows = Compare(s).Mismatches.Where(m => m.Text.Contains("units from where the host had it")).ToList();
                T.Check((rows.Count == 0) == clean, $"{what}: {string.Join(" | ", rows.Select(m => m.Text))}");
            }
            static string N(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        // The earth minion walks with its standing picture, and the game begins it anew with each stop, also with one of a single frame
        // (chest-sync 2026-12-28_03-09-05, 53.2 s: 9.4 units in that second on both screens).
        [Test]
        private static void AMinionThatStopsForAFrameOnItsWay()
        {
            foreach (var (hostWay, guestWay, glides, clip, clean) in new[]
                     {
                         ("9.41", "9.38", "491", "Idle", true), ("9.41", "0.20", "491", "Idle", false), ("0.20", "9.38", "491", "Idle", false),
                         ("9.41", "9.38", "0", "Idle", false), ("9.41", "9.38", "491", "Form", false)
                     })
            {
                var s = new Session(0);
                foreach (var (from, ms) in new[] { (45.0, 700), (45.7, 900) }) s.Host.Add(Picture(from, ms));
                s.Guest.Add(Picture(45, 1600));
                s.Host.Add(New(46.4, "move", "h610", hostWay, "0", "0.30", "0.00", "46", glides, "0", "1"));
                s.Guest.Add(New(46.4, "move", "h610", guestWay, "0", "0.30", "0.00", "16", glides, "0", "0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var rows = ComparePictures(s).Mismatches.Where(m => m.Kind == "pic").ToList();
                T.Check(rows.Count == (clean ? 0 : 1) && rows.All(m => m.Text.Contains($"the picture {clip} began again on the host")), $"{hostWay}, {guestWay}, {glides}, {clip}: {rows.Count} rows");

                Ev Picture(double from, int ms) =>
                    New(from + ms / 1000.0, "pic", "h610", clip, "0.00", Session.N(ms / 350.0), ms.ToString(), ms.ToString());
            }
        }

        // Twice in a second: no slide lasts long enough to be told, and its way with the standing picture tells (helpers 2026-12-28_05-20-47, 303.0 s).
        [Test]
        private static void AMinionThatStopsTwiceInASecond()
        {
            foreach (var (what, hostStood, guestStood, clean) in new[]
                     {
                         ("both went with it", "1.93", "1.91", true), ("the host's went with another picture", "0.40", "1.91", false),
                         ("the guest's did", "1.93", "0.40", false), ("neither", "0.00", "0.00", false),
                         ("just over and just under a unit", "1.01", "0.86", true), ("less than a unit on both", "0.95", "0.86", false)
                     })
            {
                var s = new Session(0);
                foreach (var (from, ms) in new[] { (45.0, 987), (45.987, 187), (46.174, 381) }) s.Host.Add(Picture(from, ms));
                s.Guest.Add(Picture(45, 1557));
                s.Host.Add(New(46.9, "move", "h610", "1.93", "0", "0.00", "0.00", "84", "0", "0", "2", hostStood));
                s.Guest.Add(New(46.9, "move", "h610", "1.91", "0", "0.00", "0.00", "79", "0", "0", "0", guestStood));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                int rows = ComparePictures(s).Mismatches.Count(m => m.Kind == "pic");
                T.Check(rows == (clean ? 0 : 2), $"{what}: {rows} rows");

                Ev Picture(double from, int ms) => New(from + ms / 1000.0, "pic", "h610", "Idle", "0.00", Session.N(ms / 516.0), ms.ToString(), ms.ToString());
            }
        }

        // The same in its last second, whose row never comes (helpers 2026-12-28_04-43-16, 132.1 s: a wind minion's time was up 0.6 s later).
        [Test]
        private static void AMinionThatStopsForAFrameInItsLastSecond()
        {
            foreach (var (what, rowAt, hostWay, guestWay, clean) in new[]
                     {
                         ("both went along", 45.35, "10.60", "10.94", true), ("the host's stood", 45.35, "0.20", "10.94", false),
                         ("the guest's stood", 45.35, "10.60", "0.20", false), ("too long ago", 44.5, "10.60", "10.94", false)
                     })
            {
                var s = new Session(0);
                foreach (var (from, ms) in new[] { (45.0, 700), (45.7, 600) }) s.Host.Add(Picture(from, ms));
                s.Guest.Add(Picture(45, 1300));
                s.Host.Add(New(rowAt, "move", "h610", hostWay, "0", "0.00", "0.00", "42", "696", "0", "0"));
                s.Guest.Add(New(rowAt, "move", "h610", guestWay, "0", "0.00", "0.00", "31", "1308", "0", "0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                T.Check(ComparePictures(s).Mismatches.Any(m => m.Kind == "pic") != clean, what);

                Ev Picture(double from, int ms) => New(from + ms / 1000.0, "pic", "h610", "Idle", "0.00", Session.N(ms / 183.0), ms.ToString(), ms.ToString());
            }
        }

        // The last frame of a picture was long, and the recorder writes at the end of its work: that made the picture 60 ms late (rooms-earth-1
        // 2026-12-28_01-13-14, 119.8 s, a dove).
        [Test]
        private static void ALongFrameAtItsEndMakesNoPictureLate()
        {
            var s = new Session(0);
            Walk(s.Host, 46);
            Walk(s.Guest, 46);
            var last = s.Guest.First(e => e.Kind == "pic" && e.F[0] == "RunRight" && e.T == At(47));
            foreach (var screen in new[] { s.Host, s.Guest }) screen.Add(New(45.99, "wst", "0", "Taunt", "-"));
            last.T += 62;
            s.Guest.Add(New(47.07, "feel", "-", "frameMs", "66.18"));
            foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
            Clean(ComparePictures(s), "the end was late");
        }

        [Test]
        private static void PicturesOfHelpers()
        {
            void Helper(Session s, List<Ev> screen, double to, int ms, string clip)
            {
                screen.Add(new Ev { T = At(to), Kind = "pic", Key = "h50", F = new[] { clip, "0.00", "1.00", ms.ToString(), ms.ToString() } });
                screen.ByTime();
            }
            PictureLimit("helper", r => r.JudgeHelpers = true,
                s => { Helper(s, s.Host, 46, 800, "AttackRight"); Helper(s, s.Guest, 46.2, 800, "AttackRight"); Helper(s, s.Guest, 47, 590, "Idle"); },
                s => Helper(s, s.Guest, 47, 610, "AttackUp"), "helper 50: the guest shows the picture Attack for 0.6 s, the host never does");
            // Without that limit: only where the guest's helper has a later picture, so that it was there all the while (spells-chaos 2026-12-28_07-10-15).
            foreach (bool later in new[] { false, true })
            {
                var s = new Session(0);
                Helper(s, s.Host, 47, 800, "Idle");
                if (later) foreach (var side in new[] { s.Host, s.Guest }) Helper(s, side, 50, 400, "AttackRight");
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                T.Check(ComparePictures(s, r => r.JudgeHelpers = false).Mismatches.Count(m => m.Text.Contains("the host shows the picture Idle")) == (later ? 1 : 0), $"later one: {later}");
            }
            // The row says what the helper did on both screens; a recording without its states says nothing of them.
            foreach (bool known in new[] { false, true })
            {
                var s = new Session(0);
                Helper(s, s.Guest, 47, 610, "AttackUp");
                if (known)
                {
                    s.Host.Add(New(46.3, "hst", "h50", "Follow"));
                    foreach (string state in new[] { "Idle", "Attack" }) s.Guest.Add(New(state == "Idle" ? 40 : 46.4, "hst", "h50", state));
                    foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                }
                var c = ComparePictures(s, r => r.JudgeHelpers = true);
                T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("(its states: host Follow ") == known && (!known || c.Mismatches[0].Text.Contains("; guest Idle ") && c.Mismatches[0].Text.Contains(", Attack ")),
                    $"states known: {known}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // spells-lightning 2026-12-29_14-41-11, 284.8 s: a minion stood for one frame between following and going for an enemy.
        [Test]
        private static void AStateOfAHelperBetweenTwoSendingsIsNotShown()
        {
            foreach (var (what, lasts, guestStands, guestGoesOn, wrong) in new[]
                { ("as recorded", 0.016, false, true, false), ("longer than a sending", 0.08, false, true, true), ("the guest had it too", 0.016, true, true, true), ("the guest never went on", 0.016, false, false, true),
                  ("two between", -0.018, false, true, false), ("two between, longer than a sending", -0.06, false, true, true) }) // helpers-1 2026-12-30_06-37-20, 83.1 s
            {
                var s = new Session(0);
                void Shows(List<Ev> screen, double to, int ms) => screen.Add(new Ev { T = At(to), Kind = "pic", Key = "h50", F = new[] { "Idle", "0.00", (ms / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), ms.ToString(), ms.ToString() } });
                Shows(s.Host, 46, 800);
                Shows(s.Host, 46.7, 700);
                Shows(s.Guest, 46.7, 1500);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool guest = side == s.Guest;
                    side.Add(New(45.2, "hst", "h50", "FollowParent"));
                    if (!guest || guestStands) side.Add(New(46, "hst", "h50", "Idle"));
                    if (!guest || guestGoesOn) side.Add(New(46 + System.Math.Abs(lasts), "hst", "h50", lasts < 0 && guest ? "Attack" : "MoveToEnemy"));
                    if (lasts < 0 && !guest) side.Add(New(46.015 - lasts, "hst", "h50", "Attack"));
                    side.ByTime();
                }
                var c = ComparePictures(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("helper 50: the picture Idle began again on the host")) == wrong, $"{what}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        [Test]
        private static void HowEvenlyACopyMovesStandsBesideTheOriginal()
        {
            var s = new Session(0);
            foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
            for (int t = 43; t < 53; t++)
            {
                s.Host.Add(New(t, "move", "w0", "8.00", "0", "0.00", "0.00", "4", "0", "0", "0"));
                s.Guest.Add(New(t, "move", "w0", "8.00", "2", "0.10", "0.50", "30", t == 45 ? "400" : "0", "0", "1"));
                s.Guest.Add(New(t, "move", "w1", "8.00", "0", "0.00", "0.00", "4", "0", "0", "0"));
            }
            s.Guest.Add(New(44, "feel", "-", "turnTakenBack", "0"));
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Kind == "move" && c.Mismatches[0].Text.Contains("120 steps back a minute, 0 where"), c.Mismatches.FirstOrDefault()?.Text ?? "no mismatch");
            T.Check(c.Motions.Count == 1, "sums (the host has none of slot 1)");
            var (_, copy, original) = c.Motions[0];
            T.Check(copy.Backs == 20 && copy.GlideMs == 400 && copy.Restarts == 10 && copy.ToString().StartsWith("120 steps back a minute (longest 0.10), 30 % uneven, longest jump 0.50"), copy.ToString());
            T.Check(original.Backs == 0 && original.Seconds == 10, original.ToString());
            T.Check(c.TurnsTakenBack == 1, "turns taken back");
        }

        // attack-meets-2 2026-12-29_01-03-09: the air boss's vortex drew two wizards who stood still through its middle, back and forth.
        [Test]
        private static void SecondsInWhichAWizardIsThrownToAndFroSayNothingAboutTheCopy()
        {
            foreach (var (what, played, shown, clean) in new[] { ("thrown on both", "9", "14", true), ("trembles only as a copy", "0", "9", false), ("a little where it is played", "2", "9", false) })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int t = 43; t < 63; t++)
                {
                    bool tossed = t < 53;
                    s.Host.Add(New(t, "move", "w0", "8.00", tossed ? played : "0", "0.30", "0.00", "4", "0", "0", "0"));
                    s.Guest.Add(New(t + 0.4, "move", "w0", "8.00", tossed ? shown : "0", "0.30", "0.00", "4", "0", "0", "0"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "ThrownToAndFro") == clean && c.Motions[0].Original.Seconds >= 8, $"{what}: {c.Motions[0].Original}");
            }
        }

        // attack-meets-2 2026-12-29_13-55-44: in the vortex the wizard turned with nearly every frame on its player's screen, which counts no step back.
        [Test]
        private static void ThrownToAndFroWithoutAnySteadyWayIsThrownToo()
        {
            foreach (var (what, way, jump, uneven, stood, clean) in new[]
            {
                ("no steady way, picture stands", "6.60", "0.00", "-1", "6.60", true), ("a steady way", "6.60", "0.00", "40", "6.60", false),
                ("hardly moves", "0.90", "0.00", "-1", "0.90", false), ("its own steps", "6.60", "0.00", "-1", "0.00", false),
                ("one jump", "6.60", "6.30", "-1", "6.60", false), ("an old recording", "6.60", "0.00", "-1", "", false)
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int t = 43; t < 63; t++)
                {
                    bool tossed = t < 53;
                    string[] played = { "move", "w0", tossed ? way : "8.00", "1", "0.09", tossed ? jump : "0.00", tossed ? uneven : "4", "50", "0", "0", tossed ? stood : "0.00" };
                    s.Host.Add(New(t, played[0], played[1], stood == "" ? played[2..^1] : played[2..]));
                    s.Guest.Add(New(t + 0.1, "move", "w0", "9.70", tossed ? "12" : "0", "0.41", "0.00", "40", "0", "0", "0", tossed ? "9.70" : "0.00"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "ThrownToAndFro") == clean, what);
            }
        }

        // moments-versus 2026-12-29_14-00-43: Void Shift put a wizard at five places in half a second, the same on both screens.
        [Test]
        private static void ASecondInWhichTheGamePutsAWizardElsewhereOnBothScreensDoesNotSayHowEvenItGoes()
        {
            foreach (var (what, way, played, shown, later, clean) in new[]
            {
                ("on both", "43.00", "7.23", "7.12", 0.1, true), ("only the copy jumps", "43.00", "0.00", "7.12", 0.1, false), ("the copy jumps further", "43.00", "4.00", "7.12", 0.1, false),
                ("small ones", "6.00", "1.00", "1.00", 0.1, false), ("at another time", "43.00", "7.23", "7.12", 1.5, false),
                ("a long way of its own besides", "60.00", "7.23", "7.12", 0.1, false), ("an enemy", "43.00", "7.23", "7.12", 0.1, false)
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int t = 40; t < 115; t += 3)
                {
                    s.Host.Add(New(t, "move", what == "an enemy" ? "e7" : "w0", way, "0", "0.00", played, "100", "0", "0", "2", "0.00"));
                    s.Guest.Add(New(t + later, "move", what == "an enemy" ? "e7" : "w0", way, "0", "0.00", shown, "160", "0", "0", "1", "0.00"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "PutByTheGameOnBoth") == clean, what);
                var copy = c.Motions.Single().Copy;
                T.Check(copy.Seconds > 15 && copy.Restarts == copy.Seconds, $"{what}: the rest of those seconds counts: {copy}");
            }
        }

        // moved-aside 2026-12-29_02-18-48: the test puts a knight 6 units on, and its copy glides there in four frames.
        [Test]
        private static void ASecondInWhichATestPutAnEnemyElsewhereDoesNotSayHowEvenItGoes()
        {
            foreach (var (what, whose, before, clean) in new[]
                { ("put in that second", "7", 0.4, true), ("another one was put", "8", 0.4, false), ("put before that", "7", 1.7, false), ("nobody was put", "", 0.0, false) })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int t = 40; t < 115; t += 3)
                {
                    if (whose != "") s.Host.Add(New(t - before, "apart", "put", whose, "1"));
                    s.Host.Add(New(t, "move", "e7", "6.00", "0", "0.00", "5.60", "100", "0", "17", "2", "0.00"));
                    s.Guest.Add(New(t + 0.1, "move", "e7", "6.00", "0", "0.00", "1.64", "136", "0", "50", "1", "0.00"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "PutElsewhereInThatSecond") == clean, what);
                var copy = c.Motions.Single(m => m.Whose.StartsWith("enemies")).Copy;
                T.Check(copy.Seconds == 21 && copy.TreadMs == 1050 && copy.Jump == 1.64, $"{what}: the rest of those seconds counts: {copy}");
            }
        }

        // spike-turned 2026-12-31_17-40-22, five laps: the copy of a wizard begins each strike in another direction, and is turned in its middle.
        [Test]
        private static void ASecondInWhichATestLetACopyBeTurnedDoesNotSayHowEvenItGoes()
        {
            foreach (var (what, whose, before, clean) in new[]
                { ("turned in that second", "1", 0.4, true), ("another one was turned", "0", 0.4, false), ("turned before that", "1", 1.7, false), ("nobody was turned", "", 0.0, false) })
            {
                var s = new Session(1);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int t = 40; t < 115; t += 3)
                {
                    if (whose != "") s.Host.Add(New(t - before, "apart", "turned", whose, "1"));
                    s.Host.Add(New(t, "move", "w1", "4.70", "0", "0.00", "0.00", "129", "0", "0", "0", "0.00"));
                    s.Guest.Add(New(t + 0.1, "move", "w1", "4.20", "0", "0.00", "0.00", "105", "0", "0", "0", "0.04"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "TurnedByTheTestInThatSecond") == clean, what);
            }
        }

        // enemies-super-1 2026-12-28_03-12-33: a super rogue vanished 377 units away, and that second alone weighed more than all its steps.
        [Test]
        private static void SomebodyWhoVanishesFarAwayDoesNotMoveUnevenlyForIt()
        {
            foreach (var (jump, clean) in new[] { ("376.74", true), ("5.00", false) })
            {
                var s = new Session(0);
                foreach (var (side, percent) in new[] { (s.Host, "44"), (s.Guest, "95") })
                {
                    side.RemoveAll(e => e.Kind == "move");
                    for (int i = 0; i < 30; i++) side.Add(New(45 + i * 0.5, "move", "w0", "8.00", "0", "0.00", "0.00", "4", "0", "0", "0"));
                    side.Add(New(52.2, "move", "w0", "391.00", "0", "0.00", jump, percent, "0", "0", "0"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"jump of {jump}: clean should be {clean}: {c.Mismatches.FirstOrDefault()?.Text}");
                T.Check(c.Motions[0].Copy.Jump > 4 && c.Motions[0].Copy.Seconds == c.Motions[0].Original.Seconds, $"the jump itself is still told: {c.Motions[0].Copy.Jump}, {c.Motions[0].Copy.Seconds} s, {c.Motions[0].Original.Seconds} s");
            }
        }

        // relics-duel-15 2026-12-28_03-47-54: in seven seconds of 72 a blow stopped the host's wizard at once and threw it back, which says nothing about
        // evenness there (-1) and 200 % and more for the copy. What a second does say still counts, and so does a copy that shakes all the time.
        [Test]
        private static void ASecondThatSaysNothingAboutEvennessIsNotAnEvenOne()
        {
            foreach (var (what, thrown, copyIn, copyElse, clean) in new[]
            {
                ("thrown in some seconds", "-1", 160, 95, true), ("those were even where it is played", "0", 160, 95, false),
                ("the copy shakes in all others", "-1", 160, 125, false), ("the copy says nothing there either", "-1", -1, 95, true), ("and shakes in the others", "-1", -1, 125, false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int i = 0; i < 40; i++)
                {
                    bool isThrown = i % 10 == 0;
                    s.Host.Add(New(43 + i * 0.5, "move", "w0", isThrown ? "5.60" : "2.50", "0", "0.00", "0.00", isThrown ? thrown : "95", "0", "0", "0"));
                    s.Guest.Add(New(43 + i * 0.5, "move", "w0", isThrown ? "7.00" : "2.50", "0", "0.00", "0.00", (isThrown ? copyIn : copyElse).ToString(), "0", "0", "0"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
            }
        }

        // relics-duel-11 2026-12-28_03-47-26, 144.7 s, and relics-duel-6 of 03-51-27, 179.6 s: the guest's wizard was 70 ms late on its way back.
        [Test]
        private static void ABlowRightAfterTheLandingMeetsALateFlightHere()
        {
            foreach (var (what, late, frame, before, clean) in new[]
            {
                ("a long frame in the fall", 150, "73.00", "TeleToLoc", true), ("no long frame", 150, "17.00", "TeleToLoc", false),
                ("later than the frame explains", 230, "73.00", "TeleToLoc", false), ("not on its way back", 150, "73.00", "Slash", false),
            })
            {
                var s = new Session();
                long t = At(50);
                Replace(s.Host, "1", t, (0, "Fall"), (1000, before), (1200, "Idle"), (1266, "Hurt"), (1500, "Idle"));
                Replace(s.Guest, "1", t, (30, "Fall"), (1000 + late, before), (1280, "Hurt"), (1510, "Idle"));
                s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 400).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // departure 2026-12-30_22-59-11, 99.7 s: the guest that came back had its wizard 0.7 s after the host's, and its size is written half a second later.
        [Test]
        private static void TheFirstSizeCountsFromWhenTheBodyWasSeen()
        {
            foreach (var (what, late, value, clean) in new[]
            {
                ("1.2 s: there after 0.7 s", 1200, "1.00", true), ("1.6 s: there after 1.1 s", 1600, "1.00", false), ("never", 0, "", false), ("another size", 1200, "0.50", false),
            })
            {
                var s = new Session();
                s.Host.Add(new Ev { T = At(12), Kind = "sign", Key = "w1", F = new[] { "Size", "1.00" } });
                if (value != "") s.Guest.Add(new Ev { T = At(50) + late, Kind = "sign", Key = "w1", F = new[] { "Size", value } });
                s.Host.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > At(42) && e.T < At(50));
                s.Guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T < At(50) + Math.Max(0, late - 500));
                var rows = Compare(s, from: At(46)).Mismatches.Where(m => m.Kind == "sign").ToList();
                T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}, {rows.FirstOrDefault()?.Text}");
            }
        }

        // chest-sync 2027-01-01_01-26-42, second recording: a dove was gone on the guest before its size could be written down.
        [Test]
        private static void ABodyThatWasGoneBeforeItsSizeCouldBeWritten()
        {
            foreach (var (what, firstLook, gone, value, clean) in new[]
            {
                ("as recorded", 50.51, 51.03, "", true), ("0.9 s after the first look", 50.51, 51.41, "", false), ("another size", 50.01, 51.03, "0.50", false), ("no look at it at all", -1.0, 51.03, "", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    double last = side == s.Guest ? gone : 53;
                    side.Add(New(50, "esp", "900", "Dove", "1.00", "2.00"));
                    side.Add(New(50, "est", "900", "Idle"));
                    for (double t = 50; t < last; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "1", "Idle", "1", "Idle"));
                    side.Add(New(last, "edie", "900"));
                    if (side == s.Host || firstLook > 0) side.Add(New(side == s.Host ? 50 : firstLook, "sign", "e900", "Layer.Actor", "1.00"));
                }
                s.Host.Add(New(50.49, "sign", "e900", "Size", "1.00"));
                if (value != "") s.Guest.Add(New(50.6, "sign", "e900", "Size", value));
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "sign" && m.Text.Contains("Size")).ToList();
                T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}, {rows.FirstOrDefault()?.Text}");
            }
        }

        // boss-sync-last1 2027-01-01_12-32-05, second recording: a guest came back, and four orbs died on its screen before its loading screen had lifted.
        [Test]
        private static void AnEnemyThatDiedBehindTheLoadingScreenHadNoLooks()
        {
            foreach (var (what, came, gone, lifts, look, hostsVeil, clean) in new[]
            {
                ("as recorded", 50.0, 52.0, 53.0, "", false, true), ("it died after the screen had lifted", 50.0, 54.5, 53.0, "", false, false), ("it still lives", 50.0, 0.0, 53.0, "", false, false),
                ("there was no loading screen", 50.0, 52.0, 0.0, "", false, false), ("it was there before the loading screen", 48.0, 52.0, 53.0, "", false, false),
                ("a look was written down, another one", 50.0, 52.0, 53.0, "Layer.Air", false, false), ("only the host's was up", 50.0, 52.0, 53.0, "", true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    double last = gone > 0 ? gone : 57;
                    side.Add(New(came, "esp", "900", "LaserOrb", "1.00", "2.00"));
                    side.Add(New(came, "est", "900", "Idle"));
                    for (double t = came; t < last; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "1", "Idle", "1", "Idle"));
                    if (gone > 0) side.Add(New(last, "edie", "900"));
                }
                s.Host.Add(New(came + 0.1, "sign", "e900", "Layer.Actor", "1.00"));
                if (look != "") s.Guest.Add(New(came + 0.1, "sign", "e900", look, "1.00"));
                if (lifts > 0)
                {
                    var dark = hostsVeil ? s.Host : s.Guest;
                    dark.Add(New(49.5, "veil", "-", "1"));
                    dark.Add(New(lifts, "veil", "-", "0"));
                }
                var rows = Compare(s).Mismatches.Where(m => m.Kind == "sign" && m.Text.Contains("Layer.Actor")).ToList();
                T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}, {rows.FirstOrDefault()?.Text}");
            }
        }

        // relics-duel-7 2026-12-28_03-51-27, 64.3 s.
        [Test]
        private static void ASizeThatStoodJustHalfASecondBetweenTwoFalls()
        {
            foreach (var (what, hostBack, guestBack, size, clean) in new[]
            {
                ("447 and 464 ms", 447, 464, "1.00", true), ("back for long", 447, 800, "1.00", false), ("back for a moment", 200, 200, "1.00", false),
                ("it stays so", 447, 464, "stays", false), ("written down on both", 447, 464, "both", true),
            })
            {
                var s = new Session();
                long t = At(50);
                Replace(s.Host, "1", t, (0, "Fall"), (1300, "TeleToLoc"), (1300 + hostBack, "Fall"), (3000, "TeleToLoc"), (3200, "Idle"));
                Replace(s.Guest, "1", t, (30, "Fall"), (1320, "TeleToLoc"), (1320 + guestBack, "Fall"), (3020, "TeleToLoc"), (3220, "Idle"));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(new Ev { T = At(49), Kind = "sign", Key = "w1", F = new[] { "Size", "0.00" } });
                if (size == "both")
                    foreach (var (ms, value) in new[] { (110, "1.00"), (1150, "0.00") }) s.Host.Add(new Ev { T = t + 1300 + hostBack + ms, Kind = "sign", Key = "w1", F = new[] { "Size", value } });
                s.Guest.Add(new Ev { T = t + 1320 + guestBack + 67, Kind = "sign", Key = "w1", F = new[] { "Size", "1.00" } });
                if (size != "stays") s.Guest.Add(new Ev { T = t + 1320 + guestBack + 1126, Kind = "sign", Key = "w1", F = new[] { "Size", "0.00" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "sign") != clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // last-cast 2026-12-30_07-46-13, 33.6 s: it died in the second fall, and the recording ended with it.
        [Test]
        private static void ASizeThatOnlyOneScreenCouldWriteBeforeTheEnd()
        {
            foreach (var (what, leftMs, slowMs, clean) in new[]
            {
                ("389 ms left beside the slow motion", 1261, 872, true), ("as long without slow motion", 1261, 0, false), ("499 ms", 1499, 1000, true), ("500 ms", 1500, 1000, false),
            })
            {
                var s = new Session();
                long end = s.Guest.Max(e => e.T), dead = end - leftMs, t = dead - 1300 - 450 - 350;
                foreach (var (side, late) in new[] { (s.Host, 0), (s.Guest, 20) })
                {
                    side.RemoveAll(e => e.T > t + 1000 && (e.Kind == "wst" && e.Key == "1" || e.Kind == "pic" && e.Key == "w1"));
                    Replace(side, "1", t, (late, "Fall"), (1300 + late, "TeleToLoc"), (1750 + late, "Fall"), (2100, "Dead"));
                    side.Add(new Ev { T = t - 1000, Kind = "sign", Key = "w1", F = new[] { "Size", "0.00" } });
                    if (slowMs > 0)
                        foreach (var (ms, on) in new[] { (5, "1"), (5 + slowMs, "0") }) side.Add(new Ev { T = dead + ms, Kind = "slow", Key = "-", F = new[] { on } });
                }
                s.Host.Add(new Ev { T = t + 1750 + 149, Kind = "sign", Key = "w1", F = new[] { "Size", "1.00" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "sign") != clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // last-cast 2027-01-01_23-08-22, 36.3 s: the same death, and the recording goes on. Times in ms after the death.
        [Test]
        private static void ASizeThatTheSlowMotionOfTheDeathPutOff()
        {
            foreach (var (what, writtenMs, slowMs, endsIn, clean) in new[]
            {
                ("568 ms beside the slow motion", 1441, 873, "Dead", true), ("whole 0.2 s later than it could be", 1641, 873, "Dead", false), ("without slow motion", 1441, 0, "Dead", false),
                ("the fall ended standing, which makes it whole just the same", 1441, 873, "Idle", true), ("never whole", -1, 873, "Dead", false),
            })
            {
                var s = new Session();
                long end = s.Guest.Max(e => e.T), dead = end - 5000, t = dead - 1300 - 450 - 350;
                foreach (var (side, late) in new[] { (s.Host, 0), (s.Guest, 20) })
                {
                    side.RemoveAll(e => e.T > t + 1000 && (e.Kind == "wst" && e.Key == "1" || e.Kind == "pic" && e.Key == "w1"));
                    Replace(side, "1", t, (late, "Fall"), (1300 + late, "TeleToLoc"), (1750 + late, "Fall"), (2100, endsIn));
                    side.Add(new Ev { T = t - 1000, Kind = "sign", Key = "w1", F = new[] { "Size", "0.00" } });
                    if (slowMs > 0)
                        foreach (var (ms, on) in new[] { (5, "1"), (5 + slowMs, "0") }) side.Add(new Ev { T = dead + ms, Kind = "slow", Key = "-", F = new[] { on } });
                }
                s.Host.Add(new Ev { T = dead - 80, Kind = "sign", Key = "w1", F = new[] { "Size", "1.00" } });
                if (writtenMs > 0) s.Guest.Add(new Ev { T = dead + writtenMs, Kind = "sign", Key = "w1", F = new[] { "Size", "1.00" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "sign") != clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // last-cast 2027-01-02_01-47-58, 36.0 s and 02-30-34, 35.9 s: back from a pit for about half a second, in the next one, and dead. One screen wrote its size as it began to shrink (0.99), or whole just
        // before, the other nothing until after the slow motion of the death. Times in ms after the first end of a fall.
        [Test]
        private static void ASizeComesFromTheWizardsStateNotFromWhenItWasWritten()
        {
            foreach (var (what, host, guest, clean) in new[]
            {
                ("the first step of the shrinking on one screen", new[] { (710, "0.99"), (1450, "1.00") }, new[] { (1400, "1.00") }, true),
                ("written on the guest only, before it fell again", new[] { (1450, "1.00") }, new[] { (547, "0.99"), (1400, "1.00") }, true),
                ("a tenth less on one screen", new[] { (1450, "0.90") }, new[] { (1400, "1.00") }, false),
                ("the guest's stays small", new[] { (710, "0.99"), (1450, "1.00") }, System.Array.Empty<(int, string)>(), false),
                ("the guest's is whole long after", new[] { (1450, "1.00") }, new[] { (6000, "1.00") }, false),
                ("the guest's is small again long after", new[] { (1450, "1.00") }, new[] { (1400, "1.00"), (3500, "0.00") }, false),
            })
            {
                var s = new Session();
                long end = s.Guest.Max(e => e.T), t = end - 8000;
                foreach (var (side, late, sizes) in new[] { (s.Host, 0, host), (s.Guest, 20, guest) })
                {
                    side.RemoveAll(e => e.T > t - 3000 && (e.Kind == "wst" && e.Key == "1" || e.Kind == "pic" && e.Key == "w1"));
                    Replace(side, "1", t - 1400, (late, "Fall"), (1400 + late, "TeleToLoc"));
                    side.AddRange(new[] { State(t + 450 + late, "1", "Fall"), State(t + 850 + late, "1", "Dead"), State(t + 2300 + late, "1", "Idle") });
                    side.Add(new Ev { T = t - 500, Kind = "sign", Key = "w1", F = new[] { "Size", "0.00" } });
                    side.AddRange(sizes.Select(z => new Ev { T = t + z.Item1 + late, Kind = "sign", Key = "w1", F = new[] { "Size", z.Item2 } }));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "sign") != clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "sign")?.Text}");
            }
        }

        // last-cast 2027-01-02_02-30-34, 35.9 s, by its own times: on the host "Dead" and "Fall" were written in the same look as the second fall began, and only the guest had a size between the falls.
        [Test]
        private static void ASizeBetweenTwoFallsIsNotOnlyOnesWhereADeathAndAFallComeInOneLook()
        {
            foreach (var (what, last, clean) in new[] { ("as recorded", "1.00", true), ("the guest's stays a tenth less", "0.90", false) })
            {
                var s = new Session();
                long t = s.Guest.Max(e => e.T) - 8000;
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.T > t - 3000 && (e.Kind == "wst" && e.Key == "1" || e.Kind == "pic" && e.Key == "w1"));
                Replace(s.Host, "1", t - 1359, (0, "Fall"), (1359, "TeleToLoc"));
                s.Host.AddRange(new[] { State(t + 215, "1", "Idle"), State(t + 431, "1", "Dead"), State(t + 431, "1", "Fall"), State(t + 811, "1", "Dead"), State(t + 1955, "1", "Idle") });
                Replace(s.Guest, "1", t - 1348, (0, "Fall"), (1360, "TeleToLoc"));
                s.Guest.AddRange(new[] { State(t + 211, "1", "Idle"), State(t + 459, "1", "Fall"), State(t + 824, "1", "Dead"), State(t + 1967, "1", "Idle") });
                foreach (var (side, sizes) in new[] { (s.Host, new[] { (-480, "0.00"), (2171, "1.00") }), (s.Guest, new[] { (-235, "0.00"), (559, "0.99"), (2149, last) }) })
                    side.AddRange(sizes.Select(z => new Ev { T = t + z.Item1, Kind = "sign", Key = "w1", F = new[] { "Size", z.Item2 } }));
                foreach (var (side, from, to) in new[] { (s.Host, 816, 1692), (s.Guest, 829, 1704) })
                    side.AddRange(new[] { new Ev { T = t + from, Kind = "slow", Key = "-", F = new[] { "1" } }, new Ev { T = t + to, Kind = "slow", Key = "-", F = new[] { "0" } } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "sign") != clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "sign")?.Text}");
            }
        }

        // Against the same body on its own screen: smooth 2026-12-28_00-26-02 had 49 steps back a minute where the host had 14.
        [Test]
        private static void ACopyMayMoveOnlySoMuchWorseThanTheOriginal()
        {
            foreach (var (what, seconds, backs, own, uneven, ownUneven, clean) in new[]
            {
                ("29 more a minute", 30, 19, 5, 0, 0, true), ("32 more", 30, 21, 5, 0, 0, false), ("as bad where it is played", 30, 40, 40, 0, 0, true),
                ("4 steps in all", 6, 4, 0, 0, 0, true), ("5 steps in all", 6, 5, 0, 0, 0, false),
                ("20 points more uneven", 30, 0, 0, 90, 70, true), ("21 points more", 30, 0, 0, 91, 70, false),
                ("too few seconds to say", 19, 0, 0, 100, 0, true), ("20 seconds", 20, 0, 0, 100, 0, false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "move");
                for (int i = 0; i < seconds; i++)
                    foreach (var (side, steps, percent) in new[] { (s.Guest, backs, uneven), (s.Host, own, ownUneven) })
                        side.Add(New(45 + i * 0.5, "move", "w0", "8.00", (steps / seconds + (i < steps % seconds ? 1 : 0)).ToString(), "0.00", "0.00", percent.ToString(), "0", "0", "0"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
            }
        }

        // 0 or 1 step of the body in a frame at 144, 3 or 4 at 30: 61 and 13 % uneven at one speed.
        [Test]
        private static void ACopyInAGameWithMoreFramesIsMoreUnevenByItself()
        {
            foreach (var (what, hostFps, guestFps, uneven, clean) in new[]
            {
                ("boss-sync 2026-12-28_02-11-06, if it were longer", "30", "144", 80, true), ("worse than the rates make it", "30", "144", 99, false),
                ("the same rate", "144", "144", 51, false), ("the copy in the game with fewer frames", "144", "30", 51, false), ("not held", "", "", 51, false), ("only one is known", "30", "", 51, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, held, percent) in new[] { (s.Host, hostFps, 30), (s.Guest, guestFps, uneven) })
                {
                    side.RemoveAll(e => e.Kind == "move");
                    if (held != "") side.Insert(0, new Ev { T = side[0].T, Kind = "feel", Key = "-", F = new[] { "heldFps", held } });
                    for (int i = 0; i < 30; i++) side.Add(New(45 + i * 0.5, "move", "w0", "8.00", "0", "0.00", "0.00", percent.ToString(), "0", "0", "0"));
                }
                var found = Compare(s).Mismatches;
                T.Check(found.Any(m => m.Kind == "move") != clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        [Test]
        private static void EffectsThatOnlyTheGuestShowsAreJudged()
        {
            var s = new Session(0);
            foreach (double t in new[] { 45, 45.1, 55 }) s.Guest.Add(New(t, "cos", "1", "Glitter", "1.00", "2.00"));
            foreach (var list in new[] { s.Host, s.Guest }) list.Add(New(50, "cos", "2", "Glitter", "1.00", "2.00"));
            var c = Compare(s);
            T.Check(c.Mismatches.Count(m => m.Kind == "cos") == 2, $"one for each run of them: {c.Mismatches.Count(m => m.Kind == "cos")}");
        }

        private static bool GuestOnlyCaught(Session s) => Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Glitter"));

        private static Session Glitter(double at, params (bool Guest, Ev Record)[] also)
        {
            var s = new Session(0);
            foreach (var (guest, record) in also) (guest ? s.Guest : s.Host).Add(record);
            s.Guest.Add(New(at, "cos", "900", "Glitter", "1.00", "2.00"));
            return s;
        }

        // A joiner, and a guest that still is at the title screen: what is shown while either game is loading, or has been in the scene
        // for less than the time an effect may come late, is not judged in either direction.
        [Test]
        private static void WhatAGuestShowsOnItsWayInIsNotJudged()
        {
            T.Check(!GuestOnlyCaught(Glitter(46, (true, New(45, "scene", "-", "Elsewhere")))), "in another scene than the host: judged");
            T.Check(!GuestOnlyCaught(Glitter(6, (false, New(5, "scene", "-", "Title")))), "as it connects: judged");
        }

        [Test]
        private static void TheEffectsOfACastThatTheGuestTookBackAreNotJudged()
        {
            var attack = (true, New(50, "atk", "900", "w1", "UseEarthAxe", "1.00", "2.00"));
            var back = (true, New(50.1, "gone", "w1", "EarthAxe", "UseEarthAxe", "0.10", "1"));
            T.Check(!GuestOnlyCaught(Glitter(50, attack, back)), "taken back: judged");
            T.Check(GuestOnlyCaught(Glitter(50, attack)), "not taken back: not caught");
            T.Check(GuestOnlyCaught(Glitter(50.05, attack, back)), "another moment than the cast: not caught");
        }

        // The guest's own wizard dashes, and the host's was hit just before: its sparks at once, and on a slow line the channel of air bursts once
        // more before the guest knows of it.
        [Test]
        private static void TheSecondBurstOfADashThatTheHostRefused()
        {
            foreach (var (name, skill, later, trip, refused, clean) in new[]
            {
                ("AirWaveShockwave", "Dash", 140, 100, true, true), ("AirWaveShockwave", "Dash", 140, -40, true, false),
                ("AirWaveShockwave", "Dash", 140, 100, false, false), ("AirWaveShockwave", "Dash", 250, 300, true, false),
                ("AirWaveShockwave", "Swing", 140, 100, true, false), ("Glitter", "Dash", 140, 100, true, false), ("Glitter", "Dash", 16, -40, true, true),
            })
            {
                var s = new Session(0);
                s.SlowerMs = trip; // on top of the line's own, which is short
                s.Guest.Add(New(50, "atk", "900", "w1", skill, "1.00", "2.00"));
                if (refused)
                {
                    s.Host.Add(New(50.002, "wst", "1", "Hurt", "-"));
                    s.Guest.Add(New(50.018, "wst", "1", "Hurt", "-"));
                }
                s.Guest.Add(New(50 + later / 1000.0, "cos", "900", name, "1.00", "2.00"));
                var found = Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "cos" && m.Text.Contains(name));
                T.Check((found == null) == clean, $"{name} {later} ms after a {skill}, trip {trip}, refused {refused}: clean should be {clean} {found?.Text}");
            }
        }

        // The dust of a slide into a pit, the other way round.
        [Test]
        private static void TheDustOfAShortSlideThatOnlyTheGuestShows()
        {
            foreach (var (guestMs, hostMs, clean) in new[] { (25, 7, true), (9, 9, true), (45, 7, false), (25, 30, false), (25, -1, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "cos" && e.F[0] == "DustEmitter");
                void Slide(List<Ev> side, int ms)
                {
                    if (ms < 0) return;
                    side.Add(new Ev { T = At(50.15), Kind = "wst", Key = "0", F = new[] { "PlayerSlide", "-" } });
                    side.Add(new Ev { T = At(50.15) + ms, Kind = "wst", Key = "0", F = new[] { "Fall", "-" } });
                }
                Slide(s.Host, hostMs);
                Slide(s.Guest, guestMs);
                s.Guest.Add(new Ev { T = At(50.15) + 8, Kind = "cos", Key = "900", F = new[] { "DustEmitter", "1.00", "2.00" } });
                var found = Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "cos");
                T.Check((found != null) != clean, $"guest slid {guestMs} ms, host {hostMs} ms: clean should be {clean} {found?.Text}");
            }
        }

        // Every number over a hit is the host's.
        // A speed that glides back after a slow is read at other moments on each screen.
        [Test]
        private static void ValuesReadAlongTheSameRampAreNoDifference()
        {
            double[] guest = { 2.55, 2.58, 2.99, 4.57 };
            foreach (var (what, before, end, host, clean) in new[]
            {
                ("the same ramp", "12.60", "9.00", new[] { 2.52, 2.57, 3.19 }, true),
                ("it ends elsewhere on the guest", "12.60", "8.00", new[] { 2.52, 2.57, 3.19 }, false),
                ("it came from elsewhere on the guest", "11.00", "9.00", new[] { 2.52, 2.57, 3.19 }, false),
                ("the host's number did not glide", "12.60", "9.00", new[] { 2.52 }, false),
            })
            {
                var s = new Session();
                void Add(List<Ev> list, double at, string value) => list.Add(New(at, "num", "w0", "Movement.moveSpeedStat", value));
                Add(s.Host, 12, "9.00");
                Add(s.Guest, 12, "9.00");
                Add(s.Host, 43.8, "12.60");
                Add(s.Guest, 43.99, before);
                for (int i = 0; i < host.Length; i++) Add(s.Host, 44.85 + i * 0.26, Session.N(host[i]));
                for (int i = 0; i < guest.Length; i++) Add(s.Guest, 44.78 + i * 0.26, Session.N(guest[i]));
                Add(s.Host, 44.85 + host.Length * 0.26, "9.00");
                Add(s.Guest, 44.78 + guest.Length * 0.26, end);
                if (end != "9.00") Add(s.Guest, 46.5, "9.00");
                var found = Compare(s).Mismatches.Where(m => m.Kind == "num").ToList();
                T.Check(clean == (found.Count == 0), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        [Test]
        private static void NumbersOverAHitAreCompared()
        {
            Session With(params Ev[] guest)
            {
                var s = new Session(150);
                s.Host.AddRange(new[] { New(50, "dmg", "e4", "35", "1", "0"), New(50.1, "dmg", "e4", "35", "0", "0"), New(50.2, "dmg", "w1", "-1", "0", "1") });
                s.Guest.AddRange(guest);
                return s;
            }
            Ev crit = New(50.2, "dmg", "e4", "35", "1", "0"), plain = New(50.15, "dmg", "e4", "35", "0", "0"), guard = New(50.3, "dmg", "w1", "-1", "0", "1");
            void Says(Session s, string text)
            {
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Kind == "dmg" && c.Sentence(c.Mismatches[0]).Contains(text),
                    $"\"{text}\": {string.Join(" | ", c.Mismatches.Select(m => c.Sentence(m)))}");
            }
            Clean(With(crit, plain, guard), "all there, two in the other order");
            Says(With(plain, guard), "enemy 4 (Knight): the host shows the number 35 (critical) over a hit, the guest none");
            Says(With(crit, plain, guard, New(51, "dmg", "e4", "12", "0", "0")), "guest shows the number 12 over a hit, the host shows none");
            Says(With(New(50.2, "dmg", "e4", "23", "0", "0"), plain, guard), "guest shows the number 23 over a hit, the host 35 (critical)");
            Says(With(crit, plain, New(50.3, "dmg", "w1", "9", "0", "2")), "wizard in slot 1: guest shows the number 9 over a hit, the host \"Guard\"");
            Says(With(crit, New(50.2, "dmg", "e4", "35", "0", "3"), guard), "the host 35 in another color");
            var late = Compare(With(crit, New(50.8, "dmg", "e4", "35", "0", "0"), guard));
            T.Check(late.Mismatches.Count == 2, "too late: missing at one time and too much at the other");
        }

        [Test]
        private static void HitsThatTheGuestWorkedOutAreCounted()
        {
            var s = new Session();
            s.Host.AddRange(new[]
            {
                New(50, "hit", "e4", "35", "1", "w1"), New(51, "hit", "e4", "20", "0", "w1"), New(52, "hit", "e4", "20", "0", "w0"),
                New(53, "hit", "w1", "8", "0", "e4"), New(54, "hit", "w0", "9", "0", "w1")
            });
            s.Guest.AddRange(new[]
            {
                New(49.9, "hit", "e4", "23", "0", "w1"), New(50.9, "hit", "e4", "20", "0", "w1"), New(55, "hit", "e4", "20", "0", "w1"),
                New(52.1, "hit", "e4", "21", "0", "w0")
            });
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 0, "nobody saw them");
            T.Check(c.NumbersNotShown.Count == 2, "own and others");
            OwnNumbers own = c.NumbersNotShown[0], other = c.NumbersNotShown[1];
            T.Check(own.Guest == 3 && own.Host == 3 && own.NeverCounted == 1 && own.OtherAmount == 1 && own.OtherCritical == 1 && own.NotSeen == 1, own.ToString());
            T.Check(other.Guest == 2 && other.Host == 2 && other.NeverCounted == 0 && other.OtherAmount == 1 && other.OtherCritical == 0 && other.NotSeen == 0, other.ToString());
        }

        [Test]
        private static void FallingFrameRateIsCaught()
        {
            Caught("feel", g => Slow(g, 40, 60, "30.00"), "the guest's game ran at 33 frames per second");
            var both = new Session();
            Slow(both.Host, 45, 60, "120.00");
            Slow(both.Guest, 45, 60, "120.00");
            T.Check(Compare(both).Mismatches.Count(m => m.Kind == "feel") == 2, "slow together: both are reported");
        }

        // run-restore 2026-12-28_13-52-24: 12 frames on the host, 58 on the guest beside it. It was put off as a victim of a busy computer.
        [Test]
        private static void FewFramesSayWhoseFaultTheyAre()
        {
            foreach (var (spent, says) in new[]
            {
                (("714.51", "autotest 675.3, sync recorder 13.4"), ": the test's own script took 675 ms of each second. The guest's ran at 58 meanwhile"),
                (("300.00", "enemy stream 250, autotest 20"), ": the mod took 280 ms of each second (enemy stream 250, autotest 20). The guest's ran at 58 meanwhile"),
                (("90.00", "autotest 60, sync recorder 13.4"), "(limit 40). The guest's ran at 58 meanwhile"),
                (("90.00", ""), "(limit 40). The guest's ran at 58 meanwhile"),
            })
            {
                var s = new Session();
                Slow(s.Host, 40, 60, "80.00");
                Slow(s.Guest, 40, 60, "17.20");
                s.Host.Add(New(50, "feel", "-", "modMsPerSec", spent.Item1, spent.Item2));
                s.Host.Add(New(30, "feel", "-", "modMsPerSec", "999.00", "autotest 999")); // before it
                string text = Compare(s).Mismatches.Single(m => m.Kind == "feel").Text;
                T.Check(text.EndsWith(says), text);
            }
        }

        // O719: the test's texts of each frame and the recorder's look at the numbers. A warning, no row.
        [Test]
        private static void MuchGarbageOfTheTestIsNamed()
        {
            foreach (var (made, windows, says) in new[]
            {
                ("autotest 1100, sync recorder 130, enemy sync 900", 3, "the test's own code made 1100 KB of garbage a second in the host's game (limit 400)"),
                ("the game at a test's blow 311, autotest 180", 3, ""),
                ("enemy sync 900, autotest 296, sync recorder 201", 3, "the recorder made 201 KB of garbage a second in the host's game (limit 200)"),
                ("autotest 296, sync recorder 94", 5, ""), ("enemy sync 900", 5, ""), ("", 5, ""), ("autotest 1100", 2, ""),
            })
            {
                var s = new Session();
                for (int i = 0; i < windows; i++) s.Host.Add(New(20 + 10 * i, "feel", "-", "garbageKBps", "2000.00", made, "1900.00"));
                var found = Compare(s);
                var named = found.Warnings.Where(w => w.Contains("garbage a second")).ToList();
                T.Check(found.Mismatches.Count == 0 && named.Count == (says == "" ? 0 : 1) && named.All(w => w.StartsWith(says)), made + ": " + string.Join("; ", named));
            }
        }

        // boss-sync 2026-12-28_02-10-46 (-TargetFps 144,30): "the guest's game ran at 30 frames per second", as the test had asked for.
        [Test]
        private static void AGameIsJudgedByTheRateThatItIsHeldAt()
        {
            foreach (var (held, ms, clean) in new[]
            {
                ("30", "33.40", true), ("30", "49.00", true), ("30", "51.00", false), ("50", "29.00", true), ("50", "31.00", false),
                ("60", "24.00", true), ("60", "26.00", false), ("144", "24.00", true), ("144", "26.00", false), ("0", "26.00", false), ("", "33.40", false),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = new Session();
                    var one = onHost ? s.Host : s.Guest;
                    Slow(one, 40, 60, ms);
                    if (held != "") one.Insert(0, new Ev { T = one[0].T, Kind = "feel", Key = "-", F = new[] { "heldFps", held } });
                    var found = Compare(s).Mismatches;
                    T.Check(found.Count == (clean ? 0 : 1) && found.All(m => m.Kind == "feel"), $"held at {held}, {ms} ms, host {onHost}: {found.FirstOrDefault()?.Text}");
                }
            var other = new Session();
            Slow(other.Guest, 40, 60, "33.40");
            other.Host.Insert(0, new Ev { T = other.Host[0].T, Kind = "feel", Key = "-", F = new[] { "heldFps", "30" } });
            T.Check(Compare(other).Mismatches.Count == 1, "it was the other game that was held");
        }

        [Test]
        private static void ShortStallIsNoFall()
        {
            var s = new Session();
            Slow(s.Host, 40, 44, "300.00");
            Slow(s.Guest, 50, 70, "20.00");
            Clean(s, "a stall of 4 s, and 50 frames per second");
        }

        // The loading screen is not recorded; the slow frames on both sides of it are not one long stretch.
        [Test]
        private static void SlowFramesAroundLoadingAreNoFall()
        {
            var s = new Session();
            Slow(s.Host, 63, 66.5, "120.00");
            Slow(s.Host, 72, 75, "120.00");
            s.Host.RemoveAll(e => e.Kind == "feel" && e.T > At(66.5) && e.T < At(72));
            Clean(s, "slow only next to the loading screen");
            Slow(s.Host, 72, 84, "120.00");
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "feel"), "slow after loading: not caught");
        }

        // It dialed again: its recording begins in the host's scene, but behind the loading screen.
        [Test]
        private static void RecordingThatBeginsWhileLoadingWorks()
        {
            foreach (bool loads in new[] { true, false })
            {
                var s = new Session { ConnectedAt = 36 };
                s.Guest.RemoveAll(e => e.T < At(44) && !(e.Kind is "hp" or "num" or "gold" or "item" or "run" or "esp" or "est" or "feel"));
                foreach (var e in s.Guest) if (e.T < At(44) && e.Kind != "feel") e.T = At(44);
                s.Guest.RemoveAll(e => e.Kind == "feel" && e.T < At(loads ? 44 : 36));
                s.Guest.Add(New(36, "scene", "-", "Floor1"));
                if (loads) Clean(s, "still loading");
                else T.Check(Compare(s).Mismatches.Count > 0, "8 s without anybody on the screen: not caught");
            }
        }

        // The host leaves a floor while the guest still loads it. On the next one the same ids are other enemies.
        [Test]
        private static void FloorTheGuestNeverSawIsLeftOut()
        {
            var s = new Session();
            s.Host.Add(New(24, "scene", "-", "Floor1"));
            s.Host.Add(New(26, "esp", "1", "Golem", "70.00", "0.00"));
            s.Guest.Add(New(25, "scene", "-", "Floor1"));
            var played = s.Guest.Where(e => e.Kind == "feel" && e.T > At(25) && e.T < At(32)).ToList();
            s.Guest.RemoveAll(played.Contains);
            Clean(s, "the guest never saw the floor");
            s.Guest.AddRange(played);
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "esp" && m.Text.Contains("Golem")), "the guest was there without the enemy: not caught");
        }

        // ---- no false alarms ------------------------------------------------------------------------

        [Test]
        private static void CleanPairPasses() => Clean(new Session(), "clean pair");

        [Test]
        private static void EveryKindIsCompared()
        {
            foreach (var t in Compare(new Session()).Tallies)
            {
                T.Check(t.Host > 0 && t.Guest > 0, $"{t.Kind}: the test session has none");
                T.Check(t.Compared == (t.Kind != "plat"), $"{t.Kind}: compared = {t.Compared}");
            }
        }

        [Test]
        private static void JitterIsNoMismatch()
        {
            for (int seed = 1; seed <= 40; seed++) Clean(new Session(150, seed), $"150 ms jitter, seed {seed}");
        }

        [Test]
        private static void ClockOffsetIsNoMismatch()
        {
            foreach (long offset in new[] { -86_400_000L, -4000, -300, 0, 300, 4000, 86_400_000 })
                for (int seed = 1; seed <= 5; seed++)
                    Clean(new Session(150, seed) { GuestClockOffset = offset, EstimateErrorMs = 60 }, $"offset {offset} ms, seed {seed}");
        }

        // Enemy states travel in samples 50 ms apart.
        [Test]
        private static void EnemyStateShorterThanASampleMayBeMissing()
        {
            foreach (var (seconds, clean) in new[] { (0.028, true), (0.080, false) })
            {
                var s = new Session();
                long attack = Find(s.Host, "est", "4", 40, "Attack").T;
                s.Host.Add(new Ev { T = attack - (long)(seconds * 1000), Kind = "est", Key = "4", F = new[] { "Surround" } });
                if (clean) Clean(s, "a state of 28 ms");
                else T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est"), "a missing state of 80 ms was not caught");
            }
        }

        // chest-sync 2026-12-27_16-23-16, 89.4 s: the guest's game stood still for 910 ms, and what was due in that frame came after it.
        [Test]
        private static void AStateDueInALongFrameComesAfterIt()
        {
            // name, frame (ms) that ends at 52.95 and in whose recording, when the guest enters the state, is the host the late one
            foreach (var (name, frame, inGuest, entered, hostLate, clean) in new[]
            {
                ("as recorded", 910, true, 52.95, false, true), ("a little after it", 910, true, 53.4, false, true),
                ("no long frame", 0, true, 52.95, false, false), ("the other game had it", 600, false, 52.95, false, false),
                // attack-meets-1 2026-12-31_02-33-36, 20.5 s: what began in the host's own long frame could not be told sooner (ToldAfterAStand). With 600 ms it had 0.33 s for that.
                ("the host had it as the state began", 910, false, 52.95, false, true), ("the same, and the guest later than its word", 910, false, 53.1, false, false),
                ("too late after it", 910, true, 53.6, false, false), ("only a slow frame", 200, true, 52.95, false, false),
                ("too short to explain it", 300, true, 52.95, false, false), ("the host's late", 910, false, 52.95, true, true),
                ("never", 910, true, 0, false, false)
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01, "est", "900", "Roam"));
                    list.Add(New(56, "edie", "900"));
                }
                (hostLate ? s.Guest : s.Host).Add(New(52.02, "est", "900", "Idle"));
                if (entered > 0) (hostLate ? s.Host : s.Guest).Add(New(entered, "est", "900", "Idle"));
                if (frame > 0) (inGuest ? s.Guest : s.Host).Add(New(52.95, "feel", "-", "hitchMs", frame.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{name}: clean should be {clean}");
            }
        }

        // The same frame: two hops of a dove began and ended in it, and the guest only showed the end.
        [Test]
        private static void AStepOverInALongFrameMayBeMissing()
        {
            // name, frame, in whose recording, when the hop began, the state after it
            foreach (var (name, frame, inGuest, hop, then, clean) in new[]
            {
                ("as recorded", 910, true, 52.1, "Attack", true), ("no long frame", 0, true, 52.1, "Attack", false),
                ("the host's frame", 910, false, 52.1, "Attack", false), ("began before it", 910, true, 51.8, "Attack", false),
                ("went on after it", 910, true, 52.9, "Attack", false), ("ended as it began", 910, true, 52.1, "Idle", true),
                ("ended as it began, no long frame", 0, true, 52.1, "Idle", false)
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01, "est", "900", "Idle"));
                    list.Add(New(56, "edie", "900"));
                }
                s.Host.Add(New(hop, "est", "900", "Roam"));
                s.Host.Add(New(hop + 0.15, "est", "900", then));
                if (then == "Idle") s.Guest.Add(New(52.916, "est", "900", "Roam"));
                s.Guest.Add(New(Math.Max(hop + 0.17, 52.95), "est", "900", then));
                if (frame > 0) (inGuest ? s.Guest : s.Host).Add(New(52.95, "feel", "-", "hitchMs", frame.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{name}: clean should be {clean}");
            }
        }

        // helpers 2026-12-28_09-55-30, 542.4 s, a knight that is hit again and again: a frame of 184 ms had the guest's Chase 237 ms after the host's.
        [Test]
        private static void AStateThatALongFrameHeldUpKeepsItsPartner()
        {
            var host = new (int At, string State)[]
            {
                (0, "Hurt"), (310, "Chase"), (354, "Surround"), (381, "Attack"), (569, "Hurt"), (946, "Chase"), (1083, "Surround"), (1110, "Attack"), (1128, "Hurt"),
                (1361, "Hurt"), (1650, "Chase"), (1809, "Surround"), (1826, "Attack"), (1862, "Hurt"), (2137, "Chase"), (2249, "Surround"), (2266, "Attack"),
                (2630, "Hurt"), (2900, "Chase"), (2981, "Surround"), (2997, "Attack"), (3429, "Hurt")
            };
            var guest = new (int At, string State)[]
            {
                (52, "Hurt"), (417, "Chase"), (450, "Surround"), (522, "Attack"), (622, "Hurt"), (1040, "Chase"), (1177, "Surround"), (1193, "Hurt"),
                (1400, "Hurt"), (1887, "Chase"), (1915, "Attack"), (1943, "Hurt"), (2374, "Chase"), (2410, "Surround"), (2426, "Attack"),
                (2676, "Hurt"), (3001, "Chase"), (3149, "Attack"), (3536, "Hurt")
            };
            foreach (var (name, frames, without, clean) in new[]
            {
                ("as recorded", true, -1, true), ("the guest never chased", true, 1887, false), ("nor the time before", true, 1040, false)
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(49, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(49.01, "est", "900", "Idle"));
                    list.Add(New(56, "edie", "900"));
                }
                foreach (var (at, state) in host) s.Host.Add(New(50 + at / 1000.0, "est", "900", state));
                foreach (var (at, state) in guest)
                    if (at != without) s.Guest.Add(New(50 + at / 1000.0, "est", "900", state));
                if (frames)
                    foreach (var (at, ms) in new[] { (1887, 184), (2107, 82), (2346, 52), (2374, 156), (2658, 72), (2943, 74), (3144, 122), (3395, 159) })
                        s.Guest.Add(New(50 + at / 1000.0, "feel", "-", "hitchMs", ms.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{name}: clean should be {clean}: " + string.Join(" | ", Compare(s).Mismatches.Select(m => m.Text)));
            }
        }

        // versus-match-chaos 2026-12-28_09-12-47, 85.7 s, a ghoul: its Chase of 50 ms had the guest's 264 ms later, after a frame of 118 ms and one of 92 ms.
        [Test]
        private static void AShortStateThatALongFrameHeldUpWasSent()
        {
            var host = new (int At, string State)[]
            {
                (0, "Hurt"), (216, "Chase"), (266, "Surround"), (281, "Hurt"), (381, "Hurt"), (695, "Chase"), (828, "Hurt"), (1044, "Surround"), (1060, "Attack"), (1971, "Hurt")
            };
            var guest = new (int At, string State)[]
            {
                (19, "Hurt"), (480, "Chase"), (512, "Hurt"), (933, "Chase"), (993, "Hurt"), (1221, "Surround"), (1238, "Attack"), (2017, "Hurt")
            };
            foreach (var (name, second, clean) in new[] { ("as recorded", "Hurt", true), ("attacks instead", "Attack", false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(49, "esp", "900", "Ghoul", "1.00", "2.00"));
                    list.Add(New(49.01, "est", "900", "Idle"));
                    list.Add(New(56, "edie", "900"));
                }
                foreach (var (at, state) in host) s.Host.Add(New(50 + at / 1000.0, "est", "900", state));
                foreach (var (at, state) in guest) s.Guest.Add(New(50 + at / 1000.0, "est", "900", at == 993 ? second : state));
                foreach (var (at, ms) in new[] { (279, 118), (478, 92), (512, 136), (588, 64), (801, 155), (933, 137), (992, 61), (1164, 131) })
                    s.Guest.Add(New(50 + at / 1000.0, "feel", "-", "hitchMs", ms.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{name}: clean should be {clean}: " + string.Join(" | ", Compare(s).Mismatches.Select(m => m.Text)));
            }
        }

        // playthrough-rush 2026-12-27_16-12-59_L4, 224.3 and 224.6 s: the host's game had frames of 201, 89, 57, 82 and 146 ms.
        // The copies were through with their casts before the host's wizards were.
        [Test]
        private static void ACopyAheadOfAHostWithLongFramesMayPause()
        {
            foreach (var (name, frames, idle, clean) in new[]
            {
                ("as recorded", new[] { 201, 89, 57, 82, 146 }, 0.174, true), ("no long frames", new int[0], 0.174, false),
                ("short ones", new[] { 45, 45 }, 0.174, false), ("a pause longer than the frame", new[] { 60, 60 }, 0.174, false)
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "wst" && e.Key == "0");
                s.Host.Add(New(53.653, "wst", "0", "ShootFireArc", "-"));
                s.Host.Add(New(54.601, "wst", "0", "AirSpinBasic", "-"));
                s.Host.Add(New(55.081, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(53.641, "wst", "0", "ShootFireArc", "-"));
                s.Guest.Add(New(54.504 - idle, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(54.504, "wst", "0", "AirSpinBasic", "-"));
                s.Guest.Add(New(54.972, "wst", "0", "Idle", "-"));
                AddFrames(s, frames);
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "wst");
                T.Check(found.Count == 0 == clean, $"between two casts, {name}: {found.Count}, {found.FirstOrDefault()?.Text}");
            }
            foreach (var (name, frames, runs, stops, clean) in new[]
            {
                ("as recorded", new[] { 201, 89, 57, 82, 146 }, 54.713, 0.077, true), ("no long frames", new int[0], 54.713, 0.077, false),
                ("not enough of them", new[] { 60, 57 }, 54.713, 0.077, false), ("the host's ran already", new[] { 201, 89, 57, 82, 146 }, 54.5, 0.077, false),
                ("it stood for long", new[] { 201, 89, 57, 82, 146 }, 54.813, 0.177, false)
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "wst" && e.Key == "0");
                s.Host.Add(New(54.290, "wst", "0", "WindSlashBasic", "-"));
                s.Host.Add(New(runs, "wst", "0", "Run", "-"));
                s.Host.Add(New(55.165, "wst", "0", "ShootFireArc", "-"));
                s.Guest.Add(New(54.044, "wst", "0", "WindSlashBasic", "-"));
                s.Guest.Add(New(54.431, "wst", "0", "Run", "-"));
                s.Guest.Add(New(54.579, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(54.579 + stops, "wst", "0", "Run", "-"));
                s.Guest.Add(New(55.148, "wst", "0", "ShootFireArc", "-"));
                AddFrames(s, frames);
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "wst");
                T.Check(found.Count == 0 == clean, $"in a run, {name}: {found.Count}, {found.FirstOrDefault()?.Text}");
            }

            static void AddFrames(Session s, int[] frames)
            {
                double[] at = { 54.220, 54.298, 54.352, 54.559, 54.621 };
                for (int i = 0; i < frames.Length; i++)
                {
                    if (frames[i] > 50) s.Host.Add(New(at[i], "feel", "-", "hitchMs", frames[i].ToString()));
                    s.Host.Add(New(at[i] + 0.001, "feel", "-", "frameMs", frames[i].ToString()));
                }
            }
        }

        // The guest hears of enemy states every 50 ms: Idle, 8 ms of Roam, Idle again is one Idle there.
        [Test]
        private static void ABreakTooShortToHearOfIsNone()
        {
            foreach (var (ms, clean) in new[] { (8, true), (400, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01, "est", "900", "Idle"));
                    list.Add(New(56, "edie", "900"));
                }
                s.Host.Add(New(52, "est", "900", "Roam"));
                s.Host.Add(New(52 + ms / 1000.0, "est", "900", "Idle"));
                s.Guest.Add(New(52.05, "est", "900", "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"a break of {ms} ms: clean should be {clean}");
            }
        }

        // The host sends enemy states at the first frame after 50 ms, so 86 ms of one can go unsent with 65 ms frames.
        [Test]
        private static void AStateTooShortToBeSentMayBeMissing()
        {
            foreach (var (ms, frame, slowHost, clean) in new[] { (86, "65", true, true), (86, "17", true, false), (86, "65", false, false), (130, "65", true, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01, "est", "900", "Chase"));
                    list.Add(New(52 + ms / 1000.0, "est", "900", "Attack"));
                    list.Add(New(56, "edie", "900"));
                }
                Slow(slowHost ? s.Host : s.Guest, 51.5, 52.5, frame);
                s.Host.Add(New(52, "est", "900", "Surround"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{ms} ms, frames of {frame} ms, on the host {slowHost}: clean should be {clean}");
            }
        }

        // Four blows, the second and third 28 ms apart: the guest hears of enemy states every 50 ms and shows three.
        // One that is missing beyond that, or without such a pair, is a mismatch.
        [Test]
        private static void TwoBlowsAtOnceMayLookLikeOne()
        {
            foreach (var (gap, shown, clean) in new[] { (28, 3, true), (28, 2, false), (90, 3, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "est", "4", 40, "Attack").T - 1100; // it goes on to Chase at -500
                void Blow(List<Ev> side, long at) => side.Add(new Ev { T = at, Kind = "est", Key = "4", F = new[] { "Hurt" } });
                foreach (long at in new long[] { 0, 110, 110 + gap, 230 + gap }) Blow(s.Host, t + at);
                foreach (long at in new long[] { 40, 160, 290 }.Take(shown)) Blow(s.Guest, t + at);
                if (clean) Clean(s, "two blows 28 ms apart");
                else T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est"), $"gap {gap} ms, {shown} of 4 shown: not caught");
            }
        }

        // A guest's enemy may show one flinch for two blows close together: one message of the host, or a copy that first ends its
        // attack. Every flinch still has to follow the last of its blows, and the health has to be the host's.
        [Test]
        private static void OneFlinchMayStandForBlowsCloseTogether()
        {
            // name, the host's blows, the guest's flinches, both ms after 52 s
            foreach (var (name, blows, flinches, clean) in new[]
            {
                ("two 110 ms apart, the flinch after the second", new[] { 0, 110 }, new[] { 160 }, true),
                ("three of which two share one", new[] { 0, 130, 260 }, new[] { 40, 300 }, true),
                ("no flinch after the second", new[] { 0, 110 }, new[] { 40 }, false),
                ("400 ms apart are two", new[] { 0, 400 }, new[] { 440 }, false),
                ("too long after them", new[] { 0, 110 }, new[] { 450 }, false),
                ("four over 390 ms are not one", new[] { 0, 130, 260, 390 }, new[] { 420 }, false),
                ("a flinch that the host has no blow for", new[] { 0 }, new[] { 40, 120 }, false),
                ("no flinch at all", new[] { 0, 110 }, new int[0], false),
                ("a flinch before any blow, taken for the first", new[] { 0, 110 }, new[] { -300, 40, 160 }, false),
                ("two flinches before any blow", new[] { 0, 110 }, new[] { -450, -250, 160 }, false),
                ("a flinch before the only blow", new[] { 0 }, new[] { -300, 40 }, false),
                ("two 190 ms apart", new[] { 0, 190 }, new[] { 230 }, true),
                ("two 250 ms apart are two", new[] { 0, 250 }, new[] { 290 }, false),
                ("a flinch 20 ms before its blow is the two clocks", new[] { 0, 110, 220 }, new[] { -20, 270 }, true),
                ("40 ms before is not", new[] { 0, 110, 220 }, new[] { -40, 270 }, false)
            })
            {
                var s = Flinches(blows, flinches);
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{name}: clean should be {clean}");
            }
        }

        // Ice instead of a flinch: moments-random-fight 2026-12-31_04-05-26, 108.2 s. A freeze is no flinch, though.
        [Test]
        private static void OneFreezeMayStandForBlowsCloseTogether()
        {
            foreach (var (name, blows, freezes, clean) in new[]
            {
                ("five, of which the first two share one", new[] { 0, 119, 235, 354, 566 }, new[] { 110, 190, 362, 569 }, true),
                ("no freeze after the last", new[] { 0, 119, 235 }, new[] { 110, 130 }, false),
                ("one for two 400 ms apart", new[] { 0, 400 }, new[] { 440 }, false),
                ("none at all", new[] { 0, 110 }, new int[0], false)
            })
            {
                var s = Flinches(blows, freezes, "Frozen");
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"{name}: clean should be {clean}");
            }
            var other = Flinches(new[] { 0, 110 }, new int[0], "Frozen");
            other.Guest.Add(New(52.16, "est", "900", "Hurt"));
            T.Check(Compare(other).Mismatches.Any(m => m.Kind == "est"), "a flinch passed for two freezes");
        }

        // LateAttack: the copy finishes its attack between the two blows. What follows is judged as any state is.
        [Test]
        private static void AnAttackOfTheCopyBetweenTwoBlowsIsNoOtherFlinch()
        {
            var s = Flinches(new[] { 0, 110 }, new[] { 160 });
            s.Host.Add(New(52.06, "est", "900", "Attack"));
            s.Guest.Add(New(52.1, "est", "900", "Attack"));
            T.Check(!Compare(s).Mismatches.Any(m => m.Kind == "est"), "one flinch after the attack was reported");
        }

        [Test]
        private static void OneFlinchForTwoBlowsNeedsTheSameHealth()
        {
            var s = Flinches(new[] { 0, 110 }, new[] { 160 });
            s.Host.Add(New(52.005, "hp", "e900", "90"));
            s.Host.Add(New(52.115, "hp", "e900", "80"));
            s.Guest.Add(New(52.16, "hp", "e900", "90"));
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est"), "health that is not the host's after the flinch was not caught");
        }

        // spells-water 2026-12-28_17-18-59, 41.3 s: a dummy with 1 health left keeps it, and health is written only when it changes.
        [Test]
        private static void HealthThatNoBlowChangesIsKnownFromBefore()
        {
            foreach (var (theirs, clean) in new[] { ("1", true), ("6", false), ("", false) })
            {
                var s = Flinches(new[] { 0, 100, 200, 300, 400 }, new[] { 23, 223, 322, 473 });
                s.Host.Add(New(51.9, "hp", "e900", "1"));
                if (theirs != "") s.Guest.Add(New(51.92, "hp", "e900", theirs));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"the guest's has '{theirs}': clean should be {clean}");
            }
        }

        // While the guest's screen stands still, blows that lie further apart end up in one flinch.
        [Test]
        private static void BlowsWhileTheGuestStandsStillMayBeOneFlinch()
        {
            foreach (var (frame, clean) in new[] { (500, true), (0, false) })
            {
                var s = Flinches(new[] { 0, 126, 251, 377 }, new[] { 580 });
                if (frame > 0) s.Guest.Add(New(52.57, "feel", "-", "hitchMs", frame.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"frame of {frame} ms: clean should be {clean}");
            }
        }

        [Test]
        private static void TheBlowThatKillsNeedsNoFlinch()
        {
            foreach (var (dies, clean) in new[] { (true, true), (false, false) })
            {
                var s = Flinches(new[] { 0, 300 }, new[] { 40 });
                foreach (var list in new[] { s.Host, s.Guest }) list.Add(New(dies ? 52.31 : 53.5, "est", "900", "Dead"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"dies of it {dies}: clean should be {clean}");
            }
        }

        private static Session Flinches(int[] blows, int[] flinches, string state = "Hurt")
        {
            var s = new Session();
            foreach (var list in new[] { s.Host, s.Guest })
            {
                list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                list.Add(New(50.01, "est", "900", "Idle"));
                list.Add(New(56, "edie", "900"));
            }
            foreach (int at in blows) s.Host.Add(New(52 + at / 1000.0, "est", "900", state));
            foreach (int at in flinches) s.Guest.Add(New(52 + at / 1000.0, "est", "900", state));
            return s;
        }

        // The own wizard acts at once; the host refuses what comes after a blow. 60 ms each way.
        [Test]
        private static void OwnCastIntoAStunMayBeMissing()
        {
            foreach (var (slot, blow, clean) in new[] { ("1", 30, true), ("1", 200, false), ("1", 0, false), ("0", 30, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Idle").T + 100;
                Ev State(long at, string state) => new Ev { T = at, Kind = "wst", Key = slot, F = new[] { state, "-" } };
                s.Guest.Add(State(t, "WaterState"));
                if (blow > 0)
                {
                    s.Host.Add(State(t + blow, "Hurt"));
                    s.Guest.Add(State(t + blow + 60, "Hurt"));
                }
                if (clean) Clean(s, "a cast that met a blow on the host");
                else T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst"), $"slot {slot}, blow after {blow} ms: not caught");
            }
            // moments-random 2026-12-29_01-12-12, 209.0 s: the wizard went into a pit.
            foreach (var (onHost, onGuest, after, clean) in new[] { ("Fall", "Fall", -26, true), ("Fall", "Fall", 36, true), ("Fall", "Fall", 250, false), ("Hurt", "Fall", 36, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "1", 50, "Idle").T + 100;
                Ev State(long at, string state) => new Ev { T = at, Kind = "wst", Key = "1", F = new[] { state, "-" } };
                s.Guest.Add(State(t, "WaterState"));
                s.Host.Add(State(t + after, onHost));
                s.Guest.Add(State(t + after + 80, onGuest));
                s.Host.ByTime();
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst" && m.Text.Contains("WaterState")) != clean, $"{onHost} and {onGuest}, {after} ms after the press");
            }
        }

        // fault-jitter-50-versus 2026-12-29_15-18-56, 76.4 s: on a line of 60 +- 50 ms each way the press took much longer than the news of the blow.
        [Test]
        private static void OwnCastWhosePressTookLongerThanTheNewsMayBeRefused()
        {
            // the blow so long after the press, the news of it so long on its way, the usual round trip, the answer to that press (0 = none)
            foreach (var (what, slot, blow, news, trip, answer, clean) in new[]
            {
                ("the press was still on its way", "1", 118, 49, 165, 199, true),
                ("nobody knows how long it took", "1", 118, 49, 165, 0, false),
                ("it was there before the blow", "1", 150, 17, 165, 199, false),
                ("a host that lets it lie", "1", 118, 49, 60, 199, false),
                ("a short line, a frame of each game", "1", 52, 6, 12, 40, true), // relics-duel-11 2026-12-30_12-44-25, 18.1 s
                ("a short line, a host that lets it lie", "1", 52, 6, 12, 70, false),
                ("a short line, it was there before the blow", "1", 70, 6, 12, 40, false),
                ("a friend's wizard", "0", 118, 49, 165, 199, false),
            })
            {
                var s = new Session { TripMs = trip };
                long t = Find(s.Host, "wst", slot, 50, "Idle").T + 100;
                Ev State(long at, string state) => new Ev { T = at, Kind = "wst", Key = slot, F = new[] { state, "-" } };
                if (trip == 12) Find(s.Guest, "wst", slot, 50, "Idle").T = t - 100; // it stood up from a blow: then the own wizard is not ahead
                s.Guest.Add(State(t, "WindSlashBasic"));
                s.Host.Add(State(t + blow, "Hurt"));
                s.Guest.Add(State(t + blow + news, "Hurt"));
                if (answer > 0) s.Guest.Add(new Ev { T = t + answer, Kind = "feel", Key = "-", F = new[] { "hostDelayMs", answer + ".00" } });
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "wst" && m.Text.Contains("WindSlashBasic"));
                T.Check((found == null) == clean, $"{what}: clean should be {clean} {found?.Text}");
            }
        }

        // relics-duel-16 2027-01-02_00-31-13, 18.4 s: the guest's dash began in a frame of 31 ms, so its input left late; the host had it one frame before the blow.
        [Test]
        private static void OwnDashThatTheHostReadAFrameBeforeTheBlowMayBeRefused()
        {
            // the input left and was there so long after the press, its number there (the guest's is 449), when the blow came, the guest's frame, how late the press was answered here
            foreach (var (what, slot, sent, read, number, blow, frame, late, clean) in new[]
            {
                ("as it was", "1", 20, 40, "449", 55, 31, "0.00", true),
                ("two frames after the host had it", "1", 20, 40, "449", 75, 31, "0.00", false),
                ("the host never had it", "1", 20, 0, "449", 55, 31, "0.00", false),
                ("another input", "1", 20, 40, "450", 55, 31, "0.00", false),
                ("the host let it lie", "1", 20, 85, "449", 100, 31, "0.00", false),
                ("the input of a later frame", "1", 40, 50, "449", 64, 17, "0.00", false),
                ("pressed in an earlier frame", "1", 20, 40, "449", 55, 31, "17.00", false),
                ("no blow on the host", "1", 20, 40, "449", 0, 31, "0.00", false),
                ("a friend's wizard", "0", 20, 40, "449", 55, 31, "0.00", false),
            })
            {
                var s = new Session { TripMs = 13 };
                long t = Find(s.Host, "wst", slot, 50, "Idle").T + 100;
                Ev Row(long at, string kind, string key, params string[] f) => new Ev { T = at, Kind = kind, Key = key, F = f };
                Find(s.Guest, "wst", slot, 50, "Idle").T = t - 100;
                s.Guest.Add(Row(t, "wst", slot, "Dash", "Dash"));
                s.Guest.Add(Row(t + 16, "feel", "-", "inputDelayMs", late));
                s.Guest.Add(Row(t + sent, "stick", slot, "1.00", "0.00", "449"));
                s.Guest.Add(Row(t + 2 + frame, "feel", "-", frame > 25 ? "slowMs" : "frameMs", frame + ".00"));
                s.Guest.Add(Row(t + (blow == 0 ? 55 : blow) + 11, "wst", slot, "Hurt", "-"));
                if (read > 0) s.Host.Add(Row(t + read, "stick", slot, "1.00", "0.00", number));
                if (blow > 0) s.Host.Add(Row(t + blow, "wst", slot, "Hurt", "-"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "wst" && m.Text.Contains("Dash"));
                T.Check((found == null) == clean, $"{what}: clean should be {clean} {found?.Text}");
            }
        }

        // relics-duel-3 2027-01-02_10-58-21, 26.7 s: two wizards dashed at each other. The guest's dash began a frame of 74 ms, and the word of the host's blow was there before that frame, and with
        // it the input, had left. So the wizard was struck in the frame of its own dash, and no row says how late the press was answered here. The times are those of the recording.
        [Test]
        private static void OwnDashWhoseInputLeftAfterTheBlowMayBeRefused()
        {
            // the blow on the host, its input there and that input's number (the guest's is 958), the blow on the guest, the frame of the dash, the host's answer and how long it took, what
            // stopped both, how long the wizard had been free
            foreach (var (what, slot, blow, read, number, here, frame, answer, took, stop, free, clean) in new[]
            {
                ("as it was", "1", 69, 79, "958", 68, 74, 104, 91, "Hurt", 395, true),
                ("a parry", "1", 69, 79, "958", 68, 74, 104, 91, "PlayerParry", 395, true),
                ("a pit", "1", 69, 79, "958", 68, 74, 104, 91, "Fall", 395, true),
                ("the host never had it", "1", 69, 0, "958", 68, 74, 104, 91, "Hurt", 395, false),
                ("another input", "1", 69, 79, "959", 68, 74, 104, 91, "Hurt", 395, false),
                ("the host let it lie", "1", 69, 130, "958", 68, 74, 104, 91, "Hurt", 395, false),
                ("the host had it long before the blow", "1", 69, 20, "958", 68, 74, 104, 91, "Hurt", 395, false),
                ("no blow on the host", "1", 0, 79, "958", 68, 74, 104, 91, "Hurt", 395, false),
                ("the guest's frame was none", "1", 69, 79, "958", 68, 9, 104, 91, "Hurt", 395, false),
                ("the long frame began after the dash", "1", 69, 79, "958", 68, 66, 104, 91, "Hurt", 395, false),
                ("pressed in an earlier frame", "1", 69, 79, "958", 68, 74, 104, 130, "Hurt", 395, false),
                ("nobody knows when it was pressed", "1", 69, 79, "958", 68, 74, 0, 0, "Hurt", 395, false),
                ("it had only just got free", "1", 69, 79, "958", 68, 74, 104, 91, "Hurt", 10, false),
                ("a friend's wizard", "0", 69, 79, "958", 68, 74, 104, 91, "Hurt", 395, false),
            })
            {
                var s = new Session { TripMs = 13 };
                long t = Find(s.Host, "wst", slot, 50, "Idle").T + 400;
                Ev Row(long at, string kind, string key, params string[] f) => new Ev { T = at, Kind = kind, Key = key, F = f };
                Find(s.Guest, "wst", slot, 50, "Idle").T = t - free;
                s.Guest.Add(Row(t, "wst", slot, "Dash", "Dash"));
                s.Guest.Add(Row(t + here, "wst", slot, stop, "-"));
                s.Guest.Add(Row(t + here, "stick", slot, "1.00", "0.00", "958"));
                // the frame after it, which tells of it once the game has done its part
                s.Guest.Add(Row(t + 74, "hit", "w0", "16", "0", "w1"));
                s.Guest.Add(Row(t + 76, "snd", "68", "ImpactAir", "-0.27", "-0.65", "1", "0", "0", "-1.00", "0.91"));
                s.Guest.RemoveAll(r => r.Kind == "feel" && r.F[0] == "frameMs" && Math.Abs(r.T - t) < 1000); // it ran at 120
                s.Guest.RemoveAll(r => r.Kind == "ene" && r.T > t && r.T < t + 78); // nothing is written in the middle of a frame that stands
                foreach (int at in new[] { -180, -73, 112, 219 }) s.Guest.Add(Row(t + at, "feel", "-", "frameMs", "8.60"));
                s.Guest.Add(Row(t + 78, "feel", "-", frame > 50 ? "hitchMs" : "frameMs", frame + ".00"));
                if (answer > 0) s.Guest.Add(Row(t + answer, "feel", "-", "hostDelayMs", took + ".00"));
                if (read > 0) s.Host.Add(Row(t + read, "stick", slot, "1.00", "0.00", number));
                if (blow > 0) s.Host.Add(Row(t + blow, "wst", slot, stop, "-"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "wst" && m.Text.Contains("Dash"));
                T.Check((found == null) == clean, $"{what}: clean should be {clean} {found?.Text}");
            }
        }

        // relics-duel-1 2026-12-28_14-49-41, 123.6 s: the press reached the host while its game stood in a frame of 61 ms, and the blow was decided in the
        // frame that ended it. The burst of the guest's dash is out by then.
        [Test]
        private static void OwnDashThatWaitedInALongFrameOfTheHostMayBeRefused()
        {
            // the long frame (ms) and when it ended after the press; 0 = none
            foreach (var (frame, ended, clean) in new[] { (61, 71, true), (0, 0, false), (55, 100, false), (61, 150, false), (61, -5, false) })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "atk", "900", "w1", "Dash", "1.00", "2.00"));
                s.Guest.Add(New(50.016, "cos", "900", "AirWaveShockwave", "1.00", "2.00"));
                if (frame > 0) s.Host.Add(New(50 + ended / 1000.0, "feel", "-", "hitchMs", frame.ToString()));
                s.Host.Add(New(50.068, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(50.069, "wst", "1", "Hurt", "-"));
                var found = Compare(s).Mismatches.FirstOrDefault(m => m.Kind == "cos" && m.Text.Contains("AirWaveShockwave"));
                T.Check((found == null) == clean, $"a frame of {frame} ms that ended {ended} ms after the press: clean should be {clean} {found?.Text}");
            }
        }

        // relics-duel-10 2026-12-27_23-49-28, 56.7 s: the guest dashed, and the host's wizard had parried a blow before the press was there.
        [Test]
        private static void OwnDashIntoAParryMayBeMissing()
        {
            // whose wizard, what stopped the host's and how long after the dash began here, what stopped the guest's
            foreach (var (slot, onHost, after, onGuest, clean) in new[]
                { ("1", "PlayerParry", 18, "PlayerParry", true), ("1", "PlayerParry", 18, "", false), ("1", "", 18, "PlayerParry", false),
                  ("1", "PlayerParry", 300, "PlayerParry", false), ("1", "Hurt", 18, "PlayerParry", false), ("0", "PlayerParry", 18, "PlayerParry", false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Idle").T + 100;
                Ev State(long at, string state) => new Ev { T = at, Kind = "wst", Key = slot, F = new[] { state, "-" } };
                s.Guest.Add(new Ev { T = t, Kind = "atk", Key = "900", F = new[] { "w" + slot, "Dash", "1.00", "2.00" } });
                if (onHost != "") s.Host.Add(State(t + after, onHost));
                if (onGuest != "") s.Guest.Add(State(t + after + 20, onGuest));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "atk") != clean, $"slot {slot}, {onHost} after {after} ms, {onGuest} here: clean should be {clean}");
            }
        }

        // relics-duel-11 2026-12-27_23-51-19, 143.1 s: the host's game stood still for 747 ms, in which a stun ended.
        [Test]
        private static void AWizardsStateDueInALongFrameComesAfterIt()
        {
            foreach (var (slot, frame, onHost, late, clean) in new[]
                { ("1", 747, true, 650, true), ("0", 747, true, 650, true), ("1", 0, true, 650, false), ("1", 747, false, 650, false),
                  ("1", 200, true, 650, false), ("1", 747, true, 1300, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Idle").T + 100;
                Ev State(long at, string state) => new Ev { T = at, Kind = "wst", Key = slot, F = new[] { state, "-" } };
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.Key == slot && e.T >= t);
                    list.Add(State(t, "Hurt"));
                }
                s.Guest.Add(State(t + 260, "Idle"));
                s.Host.Add(State(t + 260 + late, "Idle"));
                if (frame > 0) (onHost ? s.Host : s.Guest).Add(new Ev { T = t + 900, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"slot {slot}, frame of {frame} ms {(onHost ? "on the host" : "here")}, {late} ms late: clean should be {clean}");
            }
        }

        // stun-edge-versus 2027-01-01_07-19-09, 16.5 s, the times of the recording: the player cast, a light blow ended that on its own screen 22 ms after the host's, in a long frame, and the host
        // refuses a press from before the blow. Said by the test, or short enough by itself; what stays after the blow, or has no blow, is told.
        [Test]
        private static void ACastThatALightBlowEndedInALongFrame()
        {
            // wizard; from when to when the test says that it held the press; the cast on the guest; its blow; the end of that stun; the host's blow
            foreach (var (what, slot, heldFrom, heldTo, cast, blow, free, hosts, clean) in new[]
            {
                ("as it was", "1", 0, 172, 23, 113, 162, 91, true),
                ("a friend's", "0", 0, 172, 23, 113, 162, 91, true),
                ("nobody held the press, 68 ms before the blow", "1", -1, 0, 23, 113, 162, 91, false),
                ("nobody held it, and the blow came at once", "1", -1, 0, 85, 113, 162, 91, true),
                ("nobody held it, a friend's", "0", -1, 0, 50, 113, 162, 91, false),
                ("held long before", "1", -3000, -2900, 23, 113, 162, 91, false),
                ("it stayed half a second after the host's blow", "1", 0, 172, 23, 600, 649, 91, false),
                ("no blow on the host", "1", 0, 172, 23, 113, 162, -1, false),
                ("no blow here", "1", 0, 172, 23, -1, 400, 91, false),
            })
            {
                var s = new Session { TripMs = 5 };
                long t = At(50);
                Replace(s.Host, slot, t, hosts < 0 ? new[] { (-90, "Idle") } : new[] { (-90, "Idle"), (hosts, "Hurt"), (171, "Idle") });
                Replace(s.Guest, slot, t, blow < 0 ? new[] { (-90, "Idle"), (cast, "ShootFireball"), (free, "Idle") } : new[] { (-90, "Idle"), (cast, "ShootFireball"), (blow, "Hurt"), (free, "Idle") });
                s.Guest.Add(new Ev { T = t + 133, Kind = "feel", Key = "-", F = new[] { "slowMs", "29.96" } });
                if (heldFrom != -1)
                {
                    s.Host.Add(new Ev { T = t + heldFrom, Kind = "apart", Key = "press", F = new[] { slot, "1" } });
                    s.Host.Add(new Ev { T = t + heldTo, Kind = "apart", Key = "press", F = new[] { slot, "0" } });
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}; {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "wst").Select(c.Sentence))}");
            }
        }

        // versus-match 2026-12-28_06-09-32, 253.3 s: the guest showed a blow after a frame of 131 ms, and its stun was over 7 ms later.
        [Test]
        private static void AStunOverInALongFrameMayBeAGlimpse()
        {
            // The host's wizard, and the guest's, in ms.
            var host = new (int At, string State)[] { (0, "AirSpinBasic"), (99, "Hurt"), (150, "Idle"), (165, "Hurt"), (216, "Idle"), (232, "Run"), (265, "Hurt"), (315, "Idle"), (332, "Run"), (414, "Idle"), (546, "Hurt"), (596, "Idle") };
            var guest = new (int At, string State)[] { (7, "AirSpinBasic"), (108, "Hurt"), (157, "Idle"), (172, "Run"), (173, "Hurt"), (224, "Idle"), (241, "Run"), (397, "Hurt"), (404, "Idle"), (553, "Hurt"), (602, "Idle") };
            // frame of the guest, by how much longer the host's stun lasted
            foreach (var (frame, longer, clean) in new[] { (131, 0, true), (0, 0, false), (110, 0, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Idle").T + 100;
                void Put(List<Ev> list, (int At, string State)[] states, int stun)
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T >= t);
                    foreach (var (at, state) in states.Where(p => stun == 0 || p.At != 332 && p.At != 414))
                        list.Add(new Ev { T = t + at + (at == 315 ? stun : 0), Kind = "wst", Key = "0", F = new[] { state, state == "AirSpinBasic" ? state : "-" } });
                    list.ByTime();
                }
                Put(s.Host, host, longer);
                Put(s.Guest, guest, 0);
                if (frame > 0) s.Guest.Add(new Ev { T = t + 404, Kind = "feel", Key = "-", F = new[] { "frameMs", frame.ToString() } });
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "wst") != clean,
                    $"frame of {frame} ms, the host's stun {longer} ms longer: clean should be {clean}; {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // The guest fires four, 100 ms apart, and hears 130 ms late that a blow has stopped the host's after two.
        // The first one reached the host well before the blow, so without any on the host that one is a mismatch.
        [Test]
        private static void OnlyTheLastBeforeTheBlowMayBeMissing()
        {
            foreach (var (fired, state, clean) in new[] { (2, "Hurt", true), (2, "Dead", true), (0, "Hurt", false), (0, "Dead", false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "1", 50, "Idle").T + 100;
                Ev Arc(long at) => new Ev { T = at, Kind = "prj", Key = "900", F = new[] { "w1", "FireArc", "1.00", "2.00" } };
                Ev Blow(long at) => new Ev { T = at, Kind = "wst", Key = "1", F = new[] { state, "-" } };
                for (int i = 0; i < 4; i++) s.Guest.Add(Arc(t + i * 100));
                for (int i = 0; i < fired; i++) s.Host.Add(Arc(t + 100 + i * 100));
                s.Host.Add(Blow(t + 210));
                s.Guest.Add(Blow(t + 340));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, $"host fired {fired} before {state}: clean should be {clean}");
            }
        }

        // The own wizard runs on until it hears that the host's was stopped. Round trips in a session: 40 to 140 ms.
        // A line that takes seconds explains no more than 250 ms do.
        [Test]
        private static void OwnWizardMayRunOnForARoundTrip()
        {
            foreach (var (slot, off, ms, slower, clean) in new[]
                { ("1", 2.2, 250, 0, true), ("1", 2.2, 900, 0, false), ("1", 4.0, 250, 0, false), ("0", 2.2, 250, 0, false),
                  ("1", 4.0, 250, 2000, true), ("1", 5.0, 250, 2000, false), ("1", 4.0, 900, 2000, false) })
            {
                var s = new Session { SlowerMs = slower };
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(50) && e.T < At(50) + ms)) e.F[0] = Session.N(5 + off);
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"slot {slot}, {off} units for {ms} ms, {slower} ms slower: clean should be {clean}");
            }
        }

        // spells-chaos 2026-12-29_02-37-35, 105.2 s: the own dash began 54 ms before the host's copy of it, and a signature then slowed the time down on both.
        [Test]
        private static void OwnDashMayBeAheadInSlowMotion()
        {
            foreach (var (what, slot, hostSlow, guestSlow, hostGoes, further, cast, clean) in new[]
            {
                ("as recorded", "1", true, true, true, 0.0, "ChaosDash", true), ("a friend's", "0", true, true, true, 0.0, "ChaosDash", false),
                ("no slow motion", "1", false, false, true, 0.0, "ChaosDash", false), ("slow on the guest only", "1", false, true, true, 0.0, "ChaosDash", false),
                ("the host's never comes there", "1", true, true, false, 0.0, "ChaosDash", false), ("further than a dash goes", "1", true, true, true, 3.0, "ChaosDash", false),
                ("no cast", "1", true, true, true, 0.0, "Idle", false),
            })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz" && e.Key == slot)) (e.F[0], e.F[1], e.F[3]) = ("4.00", "5.00", "Idle");
                void Path(List<Ev> side, params (double T, double X, string State)[] path)
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T > At(49.98) && e.T < At(51.02));
                    foreach (var (t, x, state) in path) side.Add(New(t, "wiz", slot, Session.N(x), "5.00", "100", state, "1"));
                    foreach (var e in side.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(51.02))) e.F[0] = Session.N(path[^1].X);
                    side.ByTime();
                }
                double end = 11 + further;
                Path(s.Guest, (50, 4, cast), (50.033, 5.9, cast), (50.083, 8.5 + further, cast), (50.2, 8.56 + further, cast), (50.31, 8.61 + further, cast), (50.41, 8.66 + further, cast),
                    (50.53, 8.83 + further, cast), (50.65, 9.6 + further, cast), (50.75, end, "Idle"), (50.9, end, "Idle"), (51, end, "Idle"));
                Path(s.Host, (50.054, 4, cast), (50.07, 4.49, cast), (50.19, 4.54, cast), (50.3, 4.59, cast), (50.42, 4.64, cast), (50.53, hostGoes ? 4.95 : 4.64, cast), (50.65, hostGoes ? 5.9 : 4.64, cast),
                    (50.75, hostGoes ? 7.43 + further : 4.64, cast), (50.85, hostGoes ? 9.74 + further : 4.64, cast), (50.9, hostGoes ? 10.5 + further : 4.64, cast), (51, end, "Idle"));
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow");
                if (hostSlow) { s.Host.Add(New(50.054, "slow", "-", "1")); s.Host.Add(New(50.93, "slow", "-", "0")); }
                if (guestSlow) { s.Guest.Add(New(50.083, "slow", "-", "1")); s.Guest.Add(New(50.96, "slow", "-", "0")); }
                var c = Compare(s);
                var told = c.Mismatches.Where(m => m.Kind == "wiz").ToList();
                T.Check(told.Count == 0 == clean, $"{what}: {told.Count} rows, {told.FirstOrDefault()?.Text}; {string.Join(" | ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // spells-chaos 2026-12-29_02-37-35, 43.7 s, and 02-44-11, 45.0 s: the own shot met a knight that a blow was pushing on; the host's copy met it further on.
        [Test]
        private static void OwnShotMayMeetTheSameEnemyEarlier()
        {
            foreach (var (what, owner, guestStrikes, hostStrikes, pushed, aside, back, wentMs, clean) in new[]
            {
                ("as recorded", "w1", "e3", "e3", 3.3, 0.0, false, 2, true), ("pushed aside a little", "w1", "e3", "e3", 0.3, 0.0, false, 2, true),
                ("a friend's shot", "w0", "e3", "e3", 3.3, 0.0, false, 2, false), ("it struck nobody here", "w1", "", "e3", 3.3, 0.0, false, 2, false),
                ("another one on the host", "w1", "e3", "e2", 3.3, 0.0, false, 2, false), ("nothing pushed it", "w1", "e3", "e3", 0.0, 0.0, false, 2, false),
                ("on another line", "w1", "e3", "e3", 3.3, 1.0, false, 2, false), ("the host's burst before it", "w1", "e3", "e3", 3.3, 0.0, true, 2, false),
                ("written 3 ms after it (2026-12-30_22-16-10, 45.5 s)", "w1", "e3", "e3", 3.3, 0.0, false, 3, true), ("in the next frame", "w1", "e3", "e3", 3.3, 0.0, false, 17, false),
            })
            {
                var s = new Session();
                foreach (var (side, when) in new[] { (s.Host, 38.04), (s.Guest, 38.15) })
                    foreach (var e in side.Where(e => e.Kind == "ene" && e.Key == "3")) (e.F[0], e.F[1]) = (e.T < At(when) ? "5.00" : Session.N(5 + pushed), "0.00");
                double at = back ? 0.4 : 6.9;
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "cos"); // the old form: places are not judged with it
                foreach (var (side, t, x, y, who) in new[] { (s.Host, 38.11, at, 0.9 + aside, hostStrikes), (s.Guest, 38, 3.6, 0.9, guestStrikes) })
                {
                    side.Add(New(t, "atk", "900", owner, "UseChaosWeaponsFire", Session.N(x), Session.N(y)));
                    side.Add(New(t, "cos", "9000", "FireExplosion", Session.N(x), Session.N(y), "0.00", "0", "4-4-4-4", "Effect"));
                    side.Add(New(t + wentMs / 1000.0, "went", "p900", Session.N(x - 0.8), Session.N(y)));
                    if (who != "") side.Add(New(t + 0.015, "hit", who, "5", "0", owner));
                    side.ByTime();
                }
                var told = Compare(s).Mismatches.Where(m => m.Kind is "atk" or "cos").ToList();
                T.Check(told.Count == 0 == clean, $"{what}: {told.Count} rows, {told.FirstOrDefault()?.Text}");
            }
        }

        // spells-chaos 2026-12-29_02-44-11, 67.5 s: a fan of phantom arrows flew 9 degrees another way, since a blow had just begun to push the knight that they aimed at.
        [Test]
        private static void TheEndsOfAFanOfArrowsMayLieElsewhere()
        {
            foreach (var (what, turned, hostToo, effect, clean) in new[]
            {
                ("as recorded", 9, true, "ChaosLightningBurst", true), ("much further another way", 40, true, "ChaosLightningBurst", false),
                ("the host shot none", 9, false, "ChaosLightningBurst", false), ("not on the way of an arrow", -30, true, "ChaosLightningBurst", false), ("another effect", 9, true, "FireExplosion", false),
            })
            {
                var s = new Session();
                foreach (var (side, by, shoots) in new[] { (s.Host, 0, hostToo), (s.Guest, turned, true) })
                {
                    side.RemoveAll(e => e.Kind == "cos"); // the old form: places are not judged with it
                    if (shoots)
                    {
                        side.Add(New(50, "prj", "900", "w1", "PhantomArrow", "0.00", "39.00", "2-2-4-2", "Effect"));
                        side.Add(New(50.03, "turn", "p900", (turned < 0 ? 0 : by).ToString(), "1.00"));
                    }
                    double way = by * Math.PI / 180;
                    side.Add(New(50.3, "cos", "9000", effect, Session.N(12 * Math.Cos(way)), Session.N(39 + 12 * Math.Sin(way)), "2.00", "90", "4-4-4-2", "Effect"));
                    side.ByTime();
                }
                var c = Compare(s);
                var told = c.Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("units apart")).ToList();
                T.Check(told.Count == 0 == clean, $"{what}: {told.Count} rows, {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // tutorial-path 2026-12-27_16-39-34, 58.7 s: one frame of the host took 315 ms, in which its wizard ran no further than in 110. The guest's
        // own wizard ran on and was put right by 2.7 units 270 ms after that frame.
        [Test]
        private static void OwnWizardMayBeAheadAfterALongFrameOfTheHost()
        {
            // slot, how far, for how long, the frame, in whose recording, how long it was over
            foreach (var (slot, off, ms, frame, inGuest, over, clean) in new[]
                { ("1", 2.7, 250, 315, false, 50, true), ("1", 2.7, 250, 0, false, 50, false), ("1", 2.7, 250, 200, false, 50, false),
                  ("1", 2.7, 250, 315, true, 50, false), ("0", 2.7, 250, 315, false, 50, false), ("1", 2.7, 900, 315, false, 50, false),
                  ("1", 5.5, 250, 315, false, 50, false), ("1", 2.7, 250, 315, false, 700, false) })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(50) && e.T < At(50) + ms)) e.F[0] = Session.N(5 + off);
                if (frame > 0) (inGuest ? s.Guest : s.Host).Add(new Ev { T = At(50) - over, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean,
                    $"slot {slot}, {off} units for {ms} ms, frame of {frame} ms {(inGuest ? "here" : "on the host")}, over for {over} ms: clean should be {clean}");
            }
        }

        // playthrough-loop 2026-12-28_07-03-33, 1289.4 s: the host's game stood still for 970 ms. Its guests' wizards ran on, the friend's copy too.
        [Test]
        private static void EveryWizardMayRunOnWhileTheHostsGameIsFrozen()
        {
            foreach (var (slot, off, ms, frame, clean) in new[]
                { ("0", 4.9, 800, 970, true), ("1", 4.9, 800, 970, true), ("0", 4.9, 800, 400, false), ("0", 4.9, 800, 0, false), ("0", 15.0, 800, 970, false),
                  ("1", 15.0, 800, 970, false), ("0", 4.9, 2500, 970, false), ("1", 4.9, 2500, 970, false) })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(50) && e.T < At(50) + ms)) e.F[0] = Session.N(5 + off);
                if (frame > 0) s.Host.Add(New(50.7, "feel", "-", "hitchMs", frame.ToString()));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"slot {slot}, {off} units for {ms} ms, frame of {frame} ms: clean should be {clean}");
            }
        }

        // playthrough-hard 2026-12-28_07-15-55, 1117.7 s: slow motion began amid a volley, 0.19 s later on the guest.
        [Test]
        private static void TheOtherHandInSlowMotion()
        {
            foreach (var (picture, hostSlow, guestSlow, clean) in new[]
                { ("BackhandRight", true, true, true), ("BackhandRight", false, false, false), ("AttackRight", true, true, false), ("BackhandRight", true, false, false) })
            {
                var s = WithPictures();
                Shows(s.Host, "0", 45, 45.6, "ForehandRight");
                Shows(s.Guest, "0", 45, 45.6, picture);
                foreach (var (side, from, slow) in new[] { (s.Host, 44.9, hostSlow), (s.Guest, 45.05, guestSlow) })
                    if (slow)
                    {
                        side.Add(New(from, "slow", "-", "1"));
                        side.Add(New(from + 0.88, "slow", "-", "0"));
                    }
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{picture}, slow on the host {hostSlow}, on the guest {guestSlow}: clean should be {clean}");
            }
        }

        // moments-random-fight 2026-12-30_09-12-03, 276.5 s: a blow between two Meteor Strikes. The time went on for 34 ms on the host and 148 ms on the guest.
        [Test]
        private static void TwoSignaturesWithABlowBetweenAreOneSlowMotionOrTwo()
        {
            foreach (var (what, pause, second, clean) in new[] { ("as recorded", 0.148, 0.872, true), ("the time went on for long", 0.4, 0.62, false), ("the second is missing", 0.148, 0.0, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow");
                void Slow(List<Ev> side, double from, double sec)
                {
                    if (sec <= 0) return;
                    side.Add(New(from, "slow", "-", "1"));
                    side.Add(New(from + sec, "slow", "-", "0"));
                }
                Slow(s.Host, 50, 0.957);
                Slow(s.Host, 50.991, 0.878);
                Slow(s.Guest, 50.015, 0.867);
                Slow(s.Guest, 50.882 + pause, second);
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "slow").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join("; ", found)}");
            }
        }

        // The same run, 93.8 s, and 09-21-49, 91.2 s: the Vacuum Shot of an Air Trap and a Fire Bounce of the hand, 33 ms apart on the host, and 39 ms the other way round on the player's own screen.
        [Test]
        private static void AnOwnCastMayComeBeforeTheShotOfATrap()
        {
            foreach (var (what, slot, hostGap, guestGap, arcana, clean) in new[]
            {
                ("as recorded", "1", 0.033, 0.039, "AirTrapDash", true), ("a friend's screen", "2", 0.033, 0.039, "AirTrapDash", false), ("long after it", "1", 0.3, 0.039, "AirTrapDash", false),
                ("both of the hand", "1", 0.033, 0.039, "FireBounceBasic", false),
            })
            {
                var s = new Session(0);
                void Shot(List<Ev> side, double at, int number, string cast, string name, string x, string y)
                {
                    side.Add(New(at, "atk", number.ToString(), "w" + slot, cast, x, y));
                    side.Add(New(at + 0.001, "prj", number.ToString(), "w" + slot, name, x, y, "4-4-4-4", "Actor"));
                }
                foreach (var (side, trap, own) in new[] { (s.Host, 50.0, 50.0 + hostGap), (s.Guest, 50.041, 50.041 - guestGap) })
                {
                    side.Add(New(49.9, "wst", slot, "FireBounceBasic", "FireBounceBasic"));
                    side.Add(New(50.9, "wst", slot, "Idle", "-"));
                    Shot(side, trap, 9000, arcana, "VacuumShot", "-2.17", "40.37");
                    Shot(side, own, 9001, "FireBounceBasic", "FireBounce", "-0.37", "39.78");
                    side.ByTime();
                }
                var found = Compare(s).Mismatches.Where(m => m.Text.Contains("the other way round")).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join("; ", found)}");
            }
        }

        // moments-random 2026-12-29_15-24-56, 35.6 s: the fan of five of a Frost Fan, and Multi Shot slowed the time down after its fourth shot on its player's screen, after its second on the host.
        [Test]
        private static void AFanThatASlowMotionMetIsComparedShotByShot()
        {
            string Told(double slowSec, string fourth = "11.80")
            {
                var s = new Session(0);
                string[] x = { "11.08", "11.30", "11.54", "11.80", "12.06" }, y = { "32.90", "33.05", "33.13", "33.15", "33.10" };
                void Shots(List<Ev> list, double[] at, bool isGuest)
                {
                    for (int i = 0; i < at.Length; i++)
                    {
                        list.Add(New(at[i], "atk", (20 + i).ToString(), "w2", "UseFrostFan", isGuest && i == 3 ? fourth : x[i], y[i]));
                        list.Add(New(at[i], "prj", (20 + i).ToString(), "w2", "FrostFanProjectile", isGuest && i == 3 ? fourth : x[i], y[i], "4-4-4-4", "Effect"));
                    }
                }
                foreach (var (list, from) in new[] { (s.Host, 64.237), (s.Guest, 64.206) })
                {
                    list.Add(New(from, "wst", "2", "UseFrostFan", "UseFrostFan"));
                    list.Add(New(65.92, "wst", "2", "Idle", "-"));
                }
                Shots(s.Host, new[] { 64.355, 64.374, 64.918, 65.432, 65.582 }, false);
                Shots(s.Guest, new[] { 64.326, 64.342, 64.375, 64.392, 64.841 }, true);
                foreach (var (list, from) in new[] { (s.Host, 64.365), (s.Guest, 64.396) })
                {
                    list.Add(New(from, "slow", "-", "1"));
                    list.Add(New(from + slowSec, "slow", "-", "0"));
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Text.Contains("UseFrostFan")).Select(m => m.Text));
            }

            T.Check(Told(1.484) == "", $"put off by the slow motion: {Told(1.484)}");
            T.Check(Told(1.484, "14.80") != "", "the fourth flew from elsewhere");
        }

        // Only the stroke that slow motion found under way: 0.35 s later both have long gone on.
        [Test]
        private static void TheOtherHandLaterInSlowMotionIsAFault()
        {
            foreach (var (from, clean) in new[] { (45.0, true), (45.5, false) })
            {
                var s = WithPictures();
                Shows(s.Host, "0", from, from + 0.35, "ForehandRight");
                Shows(s.Guest, "0", from, from + 0.35, "BackhandRight");
                foreach (var (side, at) in new[] { (s.Host, 44.9), (s.Guest, 45.05) })
                {
                    side.Add(New(at, "slow", "-", "1"));
                    side.Add(New(at + 0.95, "slow", "-", "0"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "wiz") != clean, $"from {from}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // The same run, 316.5 s: the last of a volley at 0.30, then another spell with the same hand at 0.10. The host's came 0.4 s and 0.25 s later.
        [Test]
        private static void TwoStrokesWithOneHandAfterALongFrame()
        {
            foreach (var (frame, secondToo, clean) in new[] { (300, true, true), (0, true, false), (300, false, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "pic" && e.Key == "w0" && e.T >= At(48) && e.T <= At(52));
                void Stroke(List<Ev> side, double began, string from, string to, int ms) => side.Add(New(began + ms / 1000.0, "pic", "w0", "ForehandRight", from, to, ms.ToString(), ms.ToString()));
                Stroke(s.Guest, 49.6, "0.30", "1.13", 340);
                Stroke(s.Guest, 50.0, "0.10", "0.95", 350);
                Stroke(s.Host, 50.0, "0.30", "0.78", 200);
                if (secondToo) Stroke(s.Host, 50.25, "0.10", "0.95", 350);
                if (frame > 0) s.Host.Add(New(49.9, "feel", "-", "frameMs", frame.ToString()));
                var c = ComparePictures(s, r => r.StartMs = 50);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("of its length")) != clean, $"a frame of {frame} ms, both strokes {secondToo}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // The same run, 76.0 s: two arrows drawn 133 ms apart and the first one put away, on a guest that shows an enemy's things 0.1 s later.
        [Test]
        private static void TheSecondOfTwoArrowsIsNotTheFirstOne()
        {
            foreach (bool there in new[] { true, false })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.1) })
                {
                    side.Add(New(45 + late, "esp", "900", "Archer", "1.00", "2.00"));
                    for (int i = 0; i < 60; i++) side.Add(New(45.1 + i * 0.05 + late, "est", "900", i % 2 == 0 ? "Chase" : "Surround"));
                    foreach (var (at, state) in new[] { (50.0, "Attack"), (50.06, "Dash"), (50.13, "Attack") }) side.Add(New(at + late, "est", "900", state));
                    side.Add(New(50.01 + late, "prj", "8000", "e900", "BaseArrow", "1.00", "2.00"));
                    if (side == s.Host || there) side.Add(New(50.143 + late, "prj", "8001", "e900", "BaseArrow", "1.20", "2.00"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "prj") != there, $"the second one there {there}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // The same run, 77.5 s: an archer amid the wizard that it aims at.
        [Test]
        private static void AnAimLineWithoutAWay()
        {
            foreach (var (what, wizard, warning, clean) in new[]
                { ("stands on it", 0.0, "AimLine", true), ("stands beside it", 3.0, "AimLine", false), ("another warning", 0.0, "Arrow", false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    foreach (var e in side.Where(e => e.Kind == "wiz"))
                        (e.F[0], e.F[1], e.F[3]) = (Session.N(100 + (e.Key == "0" ? wizard : 40)), "100.00", "Idle");
                    bool host = side == s.Host;
                    double at = host ? 49.99 : 50.07;
                    side.Add(New(45, "esp", "900", "Archer", "100.00", "100.00"));
                    side.Add(New(at, "warn", "8000", "e900", warning, "100.00", "100.00"));
                    side.Add(New(at + 0.03, "turn", "w8000", host ? "0" : "100", "-"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "warn") != clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
            }
        }

        // ground-aims 2026-12-28_22-48-25, 163.6 s: the news of an archer was held back, and its copy aimed at the wizard that was left. That one stands along 100 degrees.
        [Test]
        private static void AnAimThatBeganLateAsTheNewsWasHeld()
        {
            foreach (var (what, who, until, wizardX, wizardY, warning, clean) in new[]
            {
                ("as in the run", "900", 50.2, 98.95, 105.9, "AimLine", true), ("news of another", "901", 50.2, 98.95, 105.9, "AimLine", false), ("not held", "", 0.0, 98.95, 105.9, "AimLine", false),
                ("over before", "900", 49.0, 98.95, 105.9, "AimLine", false), ("at no wizard", "900", 50.2, 95.0, 95.0, "AimLine", false), ("another warning", "900", 50.2, 98.95, 105.9, "Arrow", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, began, way) in new[] { (s.Host, 49.99, "0"), (s.Guest, 50.07, "100") })
                {
                    foreach (var e in side.Where(e => e.Kind == "wiz")) (e.F[0], e.F[1], e.F[3]) = (Session.N(wizardX), Session.N(wizardY), "Idle");
                    side.Add(New(45, "esp", "900", "Archer", "100.00", "100.00"));
                    side.Add(New(began, "warn", "8000", "e900", warning, "100.00", "100.00"));
                    side.Add(New(began + 0.03, "turn", "w8000", way, "-"));
                }
                if (who != "")
                {
                    s.Guest.Add(New(48.5, "apart", "news", who, "1"));
                    s.Guest.Add(New(until, "apart", "news", who, "0"));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "warn") != clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
                T.Check(c.Excused.Any(e => e.Rule == "AimsLateAsTheNewsWasHeld" && e.Times == 1) == clean, what + ": counted if excused, and only then");
            }
        }

        // The same run, 734.9 s: the test put the wizards elsewhere as an archer began to aim. The host's points along 0 degrees, the guest's along 100.
        [Test]
        private static void AnAimAtOneThatTheTestPutsElsewhere()
        {
            foreach (var (what, at, key, x, y, toX, toY, clean) in new[]
            {
                ("put as it began", 50.0, "wizard", 109.0, 100.0, 98.0, 111.0, true), ("the guest's was the earlier one", 50.0, "wizard", 98.0, 111.0, 109.0, 100.0, true),
                ("the test did not say so", 0.0, "", 0.0, 0.0, 0.0, 0.0, false), ("it said something else", 50.0, "put", 109.0, 100.0, 98.0, 111.0, false),
                ("put a tenth later", 50.1, "wizard", 109.0, 100.0, 98.0, 111.0, false), ("the host's never aimed there", 50.0, "wizard", 100.0, 80.0, 98.0, 111.0, false),
                ("the guest's aims at a third place", 50.0, "wizard", 109.0, 100.0, 100.0, 80.0, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, began, way) in new[] { (s.Host, 49.99, "0"), (s.Guest, 50.07, "100") })
                {
                    side.Add(New(45, "esp", "900", "Archer", "100.00", "100.00"));
                    side.Add(New(began, "warn", "8000", "e900", "AimLine", "100.00", "100.00"));
                    side.Add(New(began + 0.03, "turn", "w8000", way, "-"));
                }
                if (key != "") s.Host.Add(New(at, "apart", key, "0", "1", Session.N(x), Session.N(y), Session.N(toX), Session.N(toY)));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "warn") != clean, $"{what}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Select(c.Sentence))}");
                T.Check(c.Excused.Any(e => e.Rule == "AimsAsATargetIsPutElsewhere" && e.Times == 1) == clean, what + ": counted if excused, and only then");
            }
        }

        // relics-duel-2 2026-12-27_14-05-49, 26.2 s: two wizards dash at each other. The blow stops the host's 20 ms after its dash
        // began, the guest's goes on for a round trip, and a dash is four times as fast as a run.
        [Test]
        private static void OwnDashMayRunOnForARoundTrip()
        {
            foreach (var (dash, hurt, slot, off, ms, clean) in new[]
                { (true, true, "1", 4.0, 100, true), (true, true, "1", 12.0, 100, false), (true, true, "1", 4.0, 900, false),
                  (false, true, "1", 4.0, 100, false), (true, false, "1", 4.0, 100, false), (true, true, "0", 4.0, 100, false) })
            foreach (var (name, end) in new[] { ("Dash", "Hurt"), ("IceDash", "Fall"), ("PoisonDash", "Frozen") }) // moments-1 2026-12-28_13-24-09, 78.3 s
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= At(50) && e.T < At(50) + ms)) e.F[0] = Session.N(5 + off);
                if (dash) s.Guest.Add(new Ev { T = At(50) - 50, Kind = "wst", Key = slot, F = new[] { name, name } });
                if (hurt) s.Host.Add(new Ev { T = At(50) - 30, Kind = "wst", Key = slot, F = new[] { end, "-" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{name}, {end}, dash {dash}, blow {hurt}, slot {slot}, {off} units for {ms} ms: clean should be {clean}");
            }
        }

        // relics-duel-4 2026-12-28_02-06-47, 48.0 s: the blow, then a frame of 68 ms on the host, and the news of the blow after it.
        [Test]
        private static void ACopysDashMayRunOnThroughALongFrameOfTheHost()
        {
            foreach (var (what, frame, off, state, hurtHere, clean) in new[]
            {
                ("the frame explains it", "68.00", 2.3, "Dash", 68, true), ("no long frame", "17.00", 2.3, "Dash", 68, false),
                ("further than a dash gets", "68.00", 6.0, "Dash", 68, false), ("no dash", "68.00", 2.3, "Run", 68, false),
                ("it was hit long after that frame", "68.00", 2.3, "Dash", 300, false), ("never hit here", "68.00", 2.3, "Dash", 0, false),
            })
            {
                var s = new Session();
                long blow = At(50);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                Replace(s.Host, "0", blow - 34, (0, "Dash"), (34, "Hurt"), (300, "Idle"));
                Replace(s.Guest, "0", blow - 34, hurtHere == 0 ? new[] { (18, state), (400, "Idle") } : new[] { (18, state), (34 + hurtHere, "Hurt"), (400, "Idle") });
                s.Guest.Add(New(50 + (hurtHere == 0 ? 68 : hurtHere) / 1000.0, "wiz", "0", Session.N(5 + off), "5.00", "100", "Hurt", "1"));
                s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > blow).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{what}: clean should be {clean}");
            }
        }

        // moments-random-versus 2026-12-31_01-57-21, 90.6 s: the test's fall in the host's Bubble Dash, in a frame of 98 ms there; a friend's copy was 2.7 units further by then.
        [Test]
        private static void ACopysDashMayRunOnUntilTheFallWasTold()
        {
            foreach (var (what, frame, off, state, hostState, fallsMs, rests, clean) in new[]
            {
                ("as recorded", "98.00", 2.7, "BubbleDash", "BubbleDash", 28, 0.0, true),
                ("no long frame", "17.00", 2.7, "BubbleDash", "BubbleDash", 28, 0.0, false),
                ("further than a dash gets", "98.00", 9.0, "BubbleDash", "BubbleDash", 28, 0.0, false),
                ("no dash", "98.00", 2.7, "Run", "Run", 28, 0.0, false),
                ("another dash on the host", "98.00", 2.7, "BubbleDash", "Dash", 28, 0.0, false),
                ("it fell long after the word", "98.00", 2.7, "BubbleDash", "BubbleDash", 200, 0.0, false),
                ("never fell here", "98.00", 2.7, "BubbleDash", "BubbleDash", 0, 0.0, false),
                ("it lies elsewhere", "98.00", 2.7, "BubbleDash", "BubbleDash", 28, 1.0, false),
            })
            {
                var s = new Session();
                long fall = At(50);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                Replace(s.Host, "0", fall - 126, (0, hostState), (126, "Fall"), (500, "Idle"));
                Replace(s.Guest, "0", fall - 126, fallsMs == 0 ? new[] { (20, state), (500, "Idle") } : new[] { (20, state), (126 + fallsMs, "Fall"), (500, "Idle") });
                s.Guest.Add(New(50 + (fallsMs == 0 ? 10 : fallsMs - 18) / 1000.0, "wiz", "0", Session.N(5 + off), "5.00", "100", state, "1"));
                s.Guest.Add(New(50 + (fallsMs + 2) / 1000.0, "wiz", "0", Session.N(5 + rests), "5.00", "100", "Fall", "1"));
                s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > fall).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{what}: clean should be {clean}");
            }
        }

        // relics-duel-1 2026-12-28_14-49-41, 114.3 s: the guest struck the host's wizard 33 ms into its dash, and the copy dashed on until it heard.
        [Test]
        private static void ACopysDashMayRunOnUntilTheNewsOfTheBlow()
        {
            foreach (var (what, off, state, hostState, hurtMs, trip, striker, clean) in new[]
            {
                ("the news explains it", 2.3, "Dash", "Dash", 95, 40, "w1", true),
                ("not the guest's own blow", 2.3, "Dash", "Dash", 95, 40, "w0", false),
                ("no blow of the guest", 2.3, "Dash", "Dash", 95, 40, "", false),
                ("the news came at once", 2.3, "Dash", "Dash", 36, 40, "w1", false),
                ("later than a round trip and a repeat", 2.3, "Dash", "Dash", 340, 0, "w1", false),
                ("further than a dash gets", 6.0, "Dash", "Dash", 95, 40, "w1", false),
                ("no dash here", 2.3, "Run", "Dash", 95, 40, "w1", false),
                ("no dash on the host", 2.3, "Dash", "Run", 95, 40, "w1", false),
                ("never hit here", 2.3, "Dash", "Dash", 0, 40, "w1", false),
            })
            {
                var s = new Session { SlowerMs = trip };
                long blow = At(50);
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                Replace(s.Host, "0", blow - 34, (0, hostState), (34, "Hurt"), (300, "Idle"));
                Replace(s.Guest, "0", blow - 34, hurtMs == 0 ? new[] { (0, state), (400, "Idle") } : new[] { (0, state), (hurtMs, "Hurt"), (400, "Idle") });
                s.Guest.Add(New(50 + (hurtMs == 0 ? 95 : hurtMs) / 1000.0 - 0.034, "wiz", "0", Session.N(5 + off), "5.00", "100", "Hurt", "1"));
                if (striker != "") s.Guest.Add(New(49.983, "hit", "w0", "15", "0", striker));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{what}: clean should be {clean}");
            }
        }

        // relics-duel-8 2026-12-28_00-03-53, 46.2 s: two wizards dash at each other, and the host's parries before the press of its player is there.
        [Test]
        private static void OwnDashMayRunOnIntoAParry()
        {
            foreach (var (state, off, clean) in new[] { ("PlayerParry", 4.0, true), ("PlayerParry", 12.0, false), ("Run", 4.0, false) })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == "1" && e.T >= At(50) && e.T < At(50) + 100)) e.F[0] = Session.N(5 + off);
                s.Guest.Add(new Ev { T = At(50) - 50, Kind = "wst", Key = "1", F = new[] { "Dash", "Dash" } });
                s.Host.Add(new Ev { T = At(50) - 30, Kind = "wst", Key = "1", F = new[] { state, "-" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{state}, {off} units: clean should be {clean}");
            }
        }

        // relics-duel-10 2026-12-28_03-15-40, 68.2 s: thrown back in the frame of the blow, so no row has the place where it was struck.
        [Test]
        private static void WhereABlowStruckIsAPlaceOfThatWizard()
        {
            foreach (var (what, who, flashAt, clean) in new[]
                { ("struck there", "Flash.w0", 5.8, true), ("struck where the rows are", "Flash.w0", 5.0, false), ("another was struck there", "Flash.w1", 5.8, false) })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                s.Guest.Add(New(50.03, "wiz", "0", "6.90", "5.00", "100", "Hurt", "1"));
                s.Host.Add(New(50, "cos", "900", who, Session.N(flashAt), "5.00"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wiz") != clean, $"{what}: clean should be {clean}");
            }
        }

        // relics-duel-10 2026-12-28_03-15-40, 38.1 s: the host's wizard dashed over a pit while the guest's game stood still for 73 ms. The copy's
        // dash began where the host's was by then, and it fell without a slide.
        [Test]
        private static void ADashBegunInALongFrameOfTheGuestStartsFurtherOn()
        {
            foreach (var (what, slot, frame, off, late, slideMs, clean) in new[]
            {
                ("the frame explains it", "0", "76.00", 2.5, 72, 18, true), ("no long frame", "0", "17.00", 2.5, 72, 18, false),
                ("somewhere else", "0", "76.00", -2.5, 72, 18, false), ("much later than that frame", "0", "76.00", 2.5, 300, 18, false),
                ("the own wizard", "1", "76.00", 2.5, 72, 18, false), ("a slide that could be seen", "0", "76.00", 2.5, 72, 60, false),
            })
            {
                var s = new Session();
                long began = At(50);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "cos" && e.F[0] == "DustEmitter" || e.Kind == "wiz" && e.Key == slot && e.T > began - 100 && e.T < began + 1000);
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var (ms, x) in new[] { (-50, 5.0), (0, 5.0), (72, 7.5), (130, 9.5), (600, 9.5), (900, 9.5) })
                        side.Add(new Ev { T = began + ms, Kind = "wiz", Key = slot, F = new[] { Session.N(x), "5.00", "100", "Dash", "1" } });
                Replace(s.Host, slot, began, (0, "Dash"), (130, "PlayerSlide"), (130 + slideMs, "Fall"), (900, "Idle"));
                Replace(s.Guest, slot, began, (late, "Dash"), (170, "Fall"), (900, "Idle"));
                s.Host.Add(new Ev { T = began, Kind = "atk", Key = "900", F = new[] { "w" + slot, "Dash", "5.00", "6.00" } });
                s.Guest.Add(new Ev { T = began + late, Kind = "atk", Key = "900", F = new[] { "w" + slot, "Dash", Session.N(5 + off), "6.00" } });
                s.Host.Add(new Ev { T = began + 140, Kind = "cos", Key = "901", F = new[] { "DustEmitter", "9.50", "5.00" } });
                s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= began + late).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                var found = Compare(s).Mismatches.Where(m => m.Kind is "atk" or "cos").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // relics-duel-4 2026-12-28_21-47-17, 173.3 s: no long frame, and yet only the host's wizard slid for a frame before it fell into the pit.
        [Test]
        private static void ASlideOfOneFrameAtTheSameSpotMayBeMissing()
        {
            foreach (var (what, off, slideMs, clean) in new[] { ("the same spot", 0.02, 17, true), ("it fell elsewhere", 0.8, 17, false), ("a slide that could be seen", 0.02, 60, false) })
            {
                var s = new Session();
                long began = At(50);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "cos" && e.F[0] == "DustEmitter" || e.Kind == "wiz" && e.Key == "0" && e.T > began - 100 && e.T < began + 1000);
                    foreach (var (ms, x) in new[] { (-50, 5.0), (0, 5.0), (72, 7.5), (130, 9.5), (600, 9.5), (900, 9.5) })
                        side.Add(new Ev { T = began + ms, Kind = "wiz", Key = "0", F = new[] { Session.N(x + (side == s.Guest && ms >= 130 ? off : 0)), "5.00", "100", "Dash", "1" } });
                }
                Replace(s.Host, "0", began, (0, "Dash"), (130, "PlayerSlide"), (130 + slideMs, "Fall"), (900, "Idle"));
                Replace(s.Guest, "0", began, (12, "Dash"), (160, "Fall"), (900, "Idle"));
                s.Host.Add(new Ev { T = began + 140, Kind = "cos", Key = "901", F = new[] { "DustEmitter", "9.50", "5.00" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: clean should be {clean}");
            }
        }

        // relics-duel-4 2026-12-28_23-24-10, 72.5 s: the guest wrote the place down 30 ms before the fall and 57 after it.
        [Test]
        private static void TheSpotOfAFallIsWhereTheWizardFellAndNotOnTheWayThere()
        {
            foreach (var (what, lies, clean) in new[] { ("the same spot", 9.5, true), ("it fell elsewhere", 8.9, false) })
            {
                var s = new Session();
                long began = At(50);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "cos" && e.F[0] == "DustEmitter" || e.Kind == "wiz" && e.Key == "0" && e.T > began - 100 && e.T < began + 1000);
                    foreach (var (ms, x, state) in side == s.Guest ? new[] { (-50, 5.0, "Idle"), (0, 5.0, "Dash"), (130, 8.6, "Dash"), (217, lies, "Fall"), (600, lies, "Fall"), (900, lies, "Idle") }
                        : new[] { (-50, 5.0, "Idle"), (0, 5.0, "Dash"), (130, 9.5, "PlayerSlide"), (147, 9.5, "Fall"), (600, 9.5, "Fall"), (900, 9.5, "Idle") })
                        side.Add(new Ev { T = began + ms, Kind = "wiz", Key = "0", F = new[] { Session.N(x), "5.00", "100", state, "1" } });
                }
                Replace(s.Host, "0", began, (0, "Dash"), (130, "PlayerSlide"), (147, "Fall"), (900, "Idle"));
                Replace(s.Guest, "0", began, (12, "Dash"), (160, "Fall"), (900, "Idle"));
                s.Host.Add(new Ev { T = began + 140, Kind = "cos", Key = "901", F = new[] { "DustEmitter", "9.50", "5.00" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: clean should be {clean}");
            }
        }

        // relics-duel-11 2026-12-28_03-16-18, 67.4 s: struck on both screens in the frame in which the own wizard dashed here.
        [Test]
        private static void ABlowMayComeALittleSoonerByTheGuestsClock()
        {
            foreach (var (hostLater, clean) in new[] { (3, true), (10, true), (40, false) })
            {
                var s = new Session();
                long t = At(50);
                s.Guest.Add(new Ev { T = t, Kind = "atk", Key = "900", F = new[] { "w1", "Dash", "1.00", "2.00" } });
                s.Guest.Add(new Ev { T = t + 1, Kind = "cos", Key = "900", F = new[] { "WindTrail", "-200.00", "0.00" } });
                Replace(s.Guest, "1", t, (0, "Dash"), (2, "Hurt"), (400, "Idle"));
                Replace(s.Host, "1", t, (2 + hostLater, "Hurt"), (400, "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, $"{hostLater} ms later on the host: clean should be {clean}");
            }
        }

        // relics-duel-6 2026-12-28_00-00-44, 113.9 s, and relics-duel-8, 132.8 s: a dash ends over a pit, and its slide lasts one frame.
        [Test]
        private static void ASlideOfOneFrameMayHaveNoDust()
        {
            foreach (var (hostMs, guestMs, guestThen, clean) in new[]
                { (9, 8, "Fall", true), (30, 8, "Fall", false), (9, 30, "Fall", false), (9, 8, "Idle", false), (9, -1, "Fall", false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "cos" && e.F[0] == "DustEmitter");
                void Slide(List<Ev> side, int ms, string then)
                {
                    if (ms < 0) return;
                    side.Add(new Ev { T = At(50), Kind = "wst", Key = "0", F = new[] { "PlayerSlide", "-" } });
                    side.Add(new Ev { T = At(50) + ms, Kind = "wst", Key = "0", F = new[] { then, "-" } });
                }
                Slide(s.Host, hostMs, "Fall");
                Slide(s.Guest, guestMs, guestThen);
                s.Host.Add(new Ev { T = At(50) + 8, Kind = "cos", Key = "900", F = new[] { "DustEmitter", "1.00", "2.00" } });
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, $"slides of {hostMs} and {guestMs} ms, then {guestThen}: clean should be {clean}");
            }
        }

        // Somebody's words end and the menu opens in the same frame: the wizard is let go and held again there.
        [Test]
        private static void OneWindowAfterAnotherIsOnePause()
        {
            foreach (bool onGuest in new[] { true, false })
                foreach (var (ms, clean) in new[] { (0, true), (1, true), (80, false) })
                {
                    var s = new Session();
                    foreach (var side in new[] { s.Guest, s.Host })
                    {
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(49) && e.T < At(51.5));
                        side.Add(New(49.2, "wst", "0", "Idle", "-"));
                        side.Add(New(49.5, "wst", "0", "Paused", "-"));
                        side.Add(New(51.4, "wst", "0", "Idle", "-"));
                    }
                    var twice = onGuest ? s.Guest : s.Host;
                    twice.Add(New(50.5, "wst", "0", "Idle", "-"));
                    twice.Add(New(50.5 + ms / 1000.0, "wst", "0", "Paused", "-"));
                    if (clean) Clean(s, "two windows in a row");
                    else T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst"), "a pause that ended for 80 ms was not caught");
                }
        }

        // A wizard that stops for a frame between two actions, or starts for a frame, on one screen only.
        [Test]
        private static void WizardStateOfAFewFramesMayDiffer()
        {
            foreach (bool onGuest in new[] { true, false })
                foreach (var (ms, clean) in new[] { (28, true), (80, false) })
                {
                    var s = new Session();
                    var side = onGuest ? s.Guest : s.Host;
                    long idle = Find(side, "wst", "0", 50, "Idle").T;
                    side.Add(new Ev { T = idle + 60, Kind = "wst", Key = "0", F = new[] { "Run", "-" } });
                    side.Add(new Ev { T = idle + 60 + ms, Kind = "wst", Key = "0", F = new[] { "Idle", "-" } });
                    if (clean) Clean(s, "a wizard state of 28 ms");
                    else T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst"), "a wizard state of 80 ms was not caught");
                }
        }

        // The attack itself must arrive, however short the pause before it was.
        // Hurt, Idle, Run, Idle on both screens, the first Idle for a frame. The guest's lies nearer to the
        // host's second Idle than the host's own first one does, which must not make it count on one side only.
        [Test]
        private static void AGlimpseBelongsToItsNearestCounterpart()
        {
            var s = new Session();
            foreach (var (list, idle, run, idle2) in new[] { (s.Host, 50.004, 50.020, 50.178), (s.Guest, 50.044, 50.059, 50.162) })
            {
                list.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) && e.T < At(51.5));
                list.Add(New(49.73, "wst", "1", "Hurt", "-"));
                list.Add(New(idle, "wst", "1", "Idle", "-"));
                list.Add(New(run, "wst", "1", "Run", "-"));
                list.Add(New(idle2, "wst", "1", "Idle", "-"));
            }
            var states = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
            T.Check(states.Count == 0, $"{states.Count} false alarm(s): {states.FirstOrDefault()?.Text}");
        }

        // Blows close together, and the wizard stands for a moment after each. The late copy's second standing is
        // the host's first long one, although the copy's first is nearer in time.
        [Test]
        private static void ALateCopysGlimpseIsNotPairedWithWhatCameLater()
        {
            foreach (bool missing in new[] { false, true })
            {
                var s = new Session();
                void Put(List<Ev> list, params (double At, string State)[] states)
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(49) && e.T < At(51.5));
                    foreach (var (at, state) in states) list.Add(New(at, "wst", "0", state, "-"));
                }
                Put(s.Host, (50.350, "Hurt"), (50.558, "Idle"), (50.567, "Run"), (50.601, "Hurt"), (50.682, "Idle"), (50.737, "Hurt"), (50.940, "Idle"));
                if (missing) Put(s.Guest, (50.391, "Hurt"), (51.003, "Idle"));
                else Put(s.Guest, (50.391, "Hurt"), (50.615, "Idle"), (50.642, "Hurt"), (50.756, "Idle"), (50.775, "Hurt"), (51.003, "Idle"));
                var states = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
                T.Check(states.Count > 0 == missing, missing ? "missing blows were not caught" : $"false alarm: {states.FirstOrDefault()?.Text}");
            }
        }

        // A boss begins an attack and dies a moment later, which removes the attack; the guest goes to the death at
        // once. An ordinary enemy's projectile stays, and what a boss began earlier was seen.
        [Test]
        private static void WhatADyingBossJustBeganNeedNotBeShown()
        {
            foreach (var (name, began, clean) in new[] { ("IceBoss", 50.975, true), ("IceBoss", 50.7, false), ("Mage", 50.975, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.RemoveAll(e => (e.Kind is "est" or "ene" or "edie" && e.Key == "2" || e.Key == "e2") && e.T > At(49));
                    foreach (var e in list.Where(e => e.Kind == "esp" && e.Key == "2")) e.F[0] = name;
                    list.Add(New(49.5, "est", "2", "Idle"));
                    if (list == s.Host)
                    {
                        list.Add(New(began, "est", "2", "IceLanceState"));
                        list.Add(New(began + 0.001, "prj", "901", "e2", "IceLance", "20.00", "0.00"));
                        list.Add(New(began + 0.001, "cos", "901", "IcicleFormEffect", "20.00", "0.00"));
                    }
                    list.Add(New(51, "est", "2", "Dead"));
                    list.Add(New(51.002, "edie", "2"));
                }
                foreach (string kind in new[] { "prj", "cos" })
                    T.Check(Compare(s).Mismatches.All(m => m.Kind != kind) == clean, $"{name}, {kind} at {began} s: " + (clean ? "false alarm" : "not caught"));
            }
        }

        // boss-sync-last3 2026-12-28_04-08-23, 18.0 s: a laser orb began to charge as the last boss fell, and vanished with him.
        [Test]
        private static void WhatAnOrbBeganAsItsBossFellNeedNotBeShown()
        {
            foreach (var (what, boss, began, falls, clean) in new[]
            {
                ("as in the run", "FinalBoss", 50.96, true, true), ("long before", "FinalBoss", 50.7, true, false),
                ("the boss lives on", "FinalBoss", 50.96, false, false), ("with an ordinary enemy", "Mage", 50.96, true, false),
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.RemoveAll(e => (e.Kind is "est" or "ene" or "edie" && e.Key == "2" || e.Key == "e2") && e.T > At(49));
                    list.Add(New(49, "esp", "900", boss, "1.00", "2.00"));
                    list.Add(New(49.1, "est", "900", "Idle"));
                    list.Add(New(49.5, "est", "2", "Idle"));
                    if (list == s.Host)
                    {
                        list.Add(New(began, "est", "2", "Attack"));
                        list.Add(New(began + 0.001, "cos", "901", "ChaosChargeEffect", "20.00", "0.00"));
                        list.Add(New(began + 0.001, "snd", "900", "EnemyCast", "20.00", "0.00", "1", "0"));
                    }
                    if (falls) list.Add(New(50.98, "est", "900", "Dead"));
                    list.Add(New(51.002, "edie", "2"));
                }
                foreach (string kind in new[] { "cos", "snd" })
                    T.Check(Compare(s).Mismatches.All(m => m.Kind != kind) == clean, $"{what}, {kind}: " + (clean ? "false alarm" : "not caught"));
            }
        }

        // A dove turns twice and flies off. The copy is 100 ms late and is removed so soon after the last turn
        // that this one is a glimpse, but it is still the host's last turn. One turn too few is caught.
        [Test]
        private static void ALateCopysLastTurnIsPairedInOrder()
        {
            foreach (bool missing in new[] { false, true })
            {
                var s = new Session();
                foreach (var (list, turns, end) in new[] { (s.Host, new[] { 50.654, 50.803, 50.952 }, 51.034),
                                                           (s.Guest, missing ? new[] { 50.750, 51.046 } : new[] { 50.750, 50.907, 51.046 }, 51.081) })
                {
                    list.RemoveAll(e => (e.Kind is "est" or "ene" or "edie" && e.Key == "2" || e.Key == "e2") && e.T > At(49));
                    list.Add(New(49.5, "est", "2", "Idle"));
                    foreach (double at in turns) list.Add(New(at, "est", "2", "Roam"));
                    list.Add(New(end, "edie", "2"));
                }
                var states = Compare(s).Mismatches.Where(m => m.Kind == "est").ToList();
                T.Check(states.Count > 0 == missing, missing ? "a missing turn was not caught" : $"false alarm: {states.FirstOrDefault()?.Text}");
            }
        }

        // The host's wizard runs for two frames while standing. The guest only sees that it stands anew.
        [Test]
        private static void GoingOnAfterAGlimpseOfTheOtherSideIsNoMismatch()
        {
            foreach (var (ran, clean) in new[] { (0.026, true), (0.4, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                    list.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) && e.T < At(51.5));
                s.Host.Add(New(49.6, "wst", "1", "Idle", "-"));
                s.Host.Add(New(50.6, "wst", "1", "Run", "-"));
                s.Host.Add(New(50.6 + ran, "wst", "1", "Idle", "-"));
                s.Guest.Add(New(49.65, "wst", "1", "Idle", "-"));
                s.Guest.Add(New(50.65 + ran, "wst", "1", "Idle", "-"));
                bool none = Compare(s).Mismatches.All(m => m.Kind != "wst");
                T.Check(none == clean, $"ran for {ran} s: " + (none ? "not caught" : "false alarm"));
            }
        }

        [Test]
        private static void ABodyThatIsHitFlashesOnBothScreens()
        {
            foreach (var (what, body, at, clean) in new[] { ("the same", "w1", 20.4, true), ("another body", "e7", 20.4, false), ("much later", "w1", 24.0, false) })
            {
                var s = new Session();
                s.Host.Add(New(20, "cos", "901", "Flash.w1", "1.00", "0.00"));
                s.Guest.Add(New(at, "cos", "901", "Flash." + body, "1.00", "0.00"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "cos") == clean, what + ": " + (clean ? "false alarm" : "not caught"));
            }
        }

        [Test]
        private static void OnlyTheMerchantsOfTheOwnSaveMayArriveAlone()
        {
            var s = new Session();
            s.Host.Add(New(20, "cos", "901", "SpawnPortal", "1.00", "0.00"));
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos"), "a wizard's portal in the hub: not caught");

            s = new Session();
            s.Host.Add(New(20, "cos", "903", "TeleportEffect", "-14.00", "8.00"));
            Clean(s, "a merchant of the own save arrived");
            s.Host.Add(New(23, "cos", "904", "TeleportEffect", "0.00", "0.00"));
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos"), "a wizard arrived in the hub: not caught");
        }

        [Test]
        private static void AnEffectOfADialogueMayWaitForTheGuestsReader()
        {
            const double Read = 58, Late = 57.9;
            foreach (var (what, name, y, shown, readOn, clean) in new[]
            {
                ("shown at the end of the reading", "SparkleEffect", "74.50", Late, true, true),
                ("still reading at the end", "SparkleEffect", "74.50", 0.0, false, true),
                ("read, but never shown", "SparkleEffect", "74.50", 0.0, true, false),
                ("another place", "SparkleEffect", "101.00", Late, true, false),
                ("another effect", "SpawnPortal", "74.50", Late, true, false),
            })
            {
                var s = new Session();
                foreach (var events in new[] { s.Host, s.Guest })
                {
                    foreach (var scene in events.Where(e => e.Kind == "scene")) scene.F[0] = "Ending";
                    events.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(45));
                }
                s.Host.Add(New(50, "cos", "901", name, "0.00", y));
                s.Guest.Add(New(48, "wst", "1", "Paused", "-"));
                if (readOn) s.Guest.Add(New(Read, "wst", "1", "Idle", "-"));
                if (shown > 0) s.Guest.Add(New(shown, "cos", "901", name, "0.00", y));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "cos") == clean, what + ": clean should be " + clean);
            }
        }

        [Test]
        private static void ARingOnTopOfAPortalIsTold()
        {
            // guest-leaves-3p 2027-01-01_12-41-14, 25.2 s: on the host only; the mod sets a wizard down with one of the two (SetDownBeside).
            foreach (var (guest, clean) in new[] { (false, false), (true, true) })
            {
                var s = new Session();
                foreach (var events in new[] { s.Host, s.Guest }) events.Add(New(20, "cos", "901", "SpawnPortal", "1.00", "0.00"));
                s.Host.Add(New(20, "cos", "902", "TeleportEffect", "1.00", "0.00"));
                if (guest) s.Guest.Add(New(20, "cos", "902", "TeleportEffect", "1.00", "0.00"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "cos") == clean, $"on the guest too: {guest}");
            }
        }

        // versus-match-air 2026-12-27_13-30-19, 308.6 s, and last-boss 13-51-38, 43.0 s.
        [Test]
        private static void AFallStopsTheTimeOnTheHostFirst()
        {
            foreach (var (what, falls, guestAt, hostAt, clean) in new[]
            {
                ("the next blow, begun before the guest heard of the fall", true, 50.11, 0.0, true),
                ("the same without a fall", false, 50.11, 0.0, false),
                ("begun long after it", true, 50.4, 0.0, false),
                ("over on the host only when the time went on", true, 50.08, 50.98, true),
                ("as late without a fall", false, 50.08, 50.98, false),
            })
            {
                var s = new Session();
                foreach (var (list, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.T > At(49) || e.Kind == "slow"); // slow motion: TheLastMomentOfACastInSlowMotion
                    list.Add(New(49.5, "wst", "0", "Idle", "-"));
                    list.Add(New(49.5, "wst", "1", "Idle", "-"));
                    list.Add(New(50 + late, "wst", "1", "WindSlashBasic", "-"));
                    if (falls) list.Add(New(50.07 + late, "wst", "0", "Dead", "-"));
                }
                s.Guest.Add(New(guestAt, "wst", "1", "AirSpinBasic", "-"));
                if (hostAt > 0) s.Host.Add(New(hostAt, "wst", "1", "AirSpinBasic", "-"));
                bool none = Compare(s).Mismatches.All(m => m.Kind != "wst");
                T.Check(none == clean, what + (none ? ": not caught" : ": false alarm"));
            }
        }

        // fault-lossy-5 2026-12-27_15-53-46, 73.8 s, and playthrough-rush 16-12-59, 226.9 s and 349.6 s: a death slows the time down. On one
        // screen a cast was over just before that, on the other its last moment took half a second.
        [Test]
        private static void TheLastMomentOfACastInSlowMotion()
        {
            foreach (var (what, slot, hostBegan, hostSlow, guestSlow, hostEnds, guestEnds, clean) in new[]
            {
                ("over on the guest just before the host's time slowed down", "1", 49.6, 50.03, 50.09, 50.6, 50.0, true),
                ("another wizard's", "0", 49.6, 50.0, 50.13, 50.62, 50.1, true),
                ("the other way round", "1", 49.6, 50.03, 50.09, 50.0, 50.6, true),
                ("without slow motion", "1", 49.6, 0.0, 0.0, 50.6, 50.0, false),
                ("only the host's is slow", "1", 49.6, 50.03, 0.0, 50.6, 50.0, false),
                ("over long before it", "1", 49.6, 50.4, 50.45, 50.6, 50.0, false),
                ("both were slow already", "1", 49.6, 49.9, 49.95, 50.6, 50.0, false),
                ("over only after the slow motion", "1", 49.6, 50.03, 50.09, 51.2, 50.0, false),
                ("another cast on the host, begun later", "1", 49.9, 50.03, 50.09, 50.6, 50.0, false),
                ("over in the first slow frame", "1", 49.6, 50.0, 50.021, 50.594, 50.036, true),
                ("the same, but the host's time slowed down later", "1", 49.6, 50.03, 50.021, 50.594, 50.036, false),
                ("the same, later than so little puts off", "1", 49.6, 50.015, 50.021, 50.594, 50.036, false),
                ("over two frames later", "1", 49.6, 50.0, 50.021, 50.614, 50.056, false),
            })
            {
                var s = new Session();
                foreach (var (list, began, slow, ends) in new[] { (s.Host, hostBegan, hostSlow, hostEnds), (s.Guest, 49.6, guestSlow, guestEnds) })
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.T > At(49) || e.Kind == "slow");
                    list.Add(New(49.3, "wst", "0", "Idle", "-"));
                    list.Add(New(49.3, "wst", "1", "Idle", "-"));
                    list.Add(New(began, "wst", slot, "ShootFireArc", "-"));
                    list.Add(New(ends, "wst", slot, "Run", "-"));
                    if (slow == 0) continue;
                    list.Add(New(slow, "slow", "-", "1"));
                    list.Add(New(slow + 0.87, "slow", "-", "0"));
                }
                bool none = Compare(s).Mismatches.All(m => m.Kind != "wst");
                T.Check(none == clean, what + (none ? ": not caught" : ": false alarm"));
            }
        }

        // moments-random 2026-12-29_03-12-18, 59.2 s: Flame Returner had begun its picture once more on the host as another wizard's signature slowed the time down.
        [Test]
        private static void AVolleysLastPictureInSlowMotion()
        {
            foreach (var (what, hostGame, hostClock, guestGame, guestClock, slow, clean) in new[]
            {
                ("as in the run", 352, 977, 364, 387, true, true), ("the pictures were not stretched", 977, 977, 364, 387, true, false),
                ("stretched by less than it was late", 652, 977, 364, 387, true, false), ("nothing was slow", 352, 977, 364, 387, false, false),
            })
            {
                var s = new Session();
                foreach (var (list, ends, from, game, clock) in new[] { (s.Host, 50.685, 50.008, hostGame, hostClock), (s.Guest, 50.0, 49.981, guestGame, guestClock) })
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.T > At(49) || e.Kind == "slow" || e.Kind == "pic" && e.Key == "w1" && e.T > At(49));
                    list.Add(New(49.1, "wst", "1", "Run", "-"));
                    list.Add(New(49.232, "wst", "1", "UseFlameReturner", "UseFlameReturner"));
                    list.Add(New(ends, "wst", "1", "Idle", "-"));
                    list.Add(New(ends + 0.001, "pic", "w1", "ForehandRight", "0.30", "1.00", game.ToString(), clock.ToString(), "1.00", "500"));
                    if (!slow) continue;
                    list.Add(New(from, "slow", "-", "1"));
                    list.Add(New(from + 0.877, "slow", "-", "0"));
                }
                bool none = Compare(s).Mismatches.All(m => m.Kind != "wst");
                T.Check(none == clean, what + (none ? ": not caught" : ": false alarm"));
            }
        }

        // last-boss-3 2026-12-28_04-31-08, 74.3 s: the same, and the friend's copy ran for 71 ms before the end of the fight stopped it.
        [Test]
        private static void ARunForAMomentAfterACastInSlowMotion()
        {
            foreach (var (what, castEnds, idle, slow, clean) in new[]
            {
                ("as it was", 50.05, 50.12, true, true), ("without slow motion", 50.05, 50.12, false, false), ("ran for longer", 50.05, 50.2, true, false), ("the cast was over long before", 49.8, 49.87, true, false),
            })
            {
                var s = new Session();
                foreach (var (list, slowAt) in new[] { (s.Host, 50.0), (s.Guest, 50.06) })
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.T > At(49) || e.Kind == "slow");
                    list.Add(New(49.3, "wst", "0", "Idle", "-"));
                    list.Add(New(49.3, "wst", "1", "Idle", "-"));
                    list.Add(New(49.7, "wst", "0", "AirSpinBasic", "-"));
                    if (!slow) continue;
                    list.Add(New(slowAt, "wst", "1", "Dead", "-")); // whose fall it was
                    list.Add(New(slowAt, "slow", "-", "1"));
                    list.Add(New(slowAt + 0.87, "slow", "-", "0"));
                }
                s.Host.Add(New(50.9, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(castEnds, "wst", "0", "Run", "-"));
                s.Guest.Add(New(idle, "wst", "0", "Idle", "-"));
                bool none = Compare(s).Mismatches.All(m => m.Kind != "wst");
                T.Check(none == clean, what + (none ? ": not caught" : ": false alarm: " + string.Join("; ", Compare(s).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text))));
            }
        }

        // Two blows, the second a frame after the first. The guest's short one is the nearest to the host's long one.
        [Test]
        private static void TwoBlowsInARowAreNoMismatch()
        {
            var s = new Session();
            foreach (var (list, first, second) in new[] { (s.Host, 50.421, 50.432), (s.Guest, 50.426, 50.445) })
            {
                list.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) && e.T < At(51.5));
                list.Add(New(first, "wst", "1", "Hurt", "-"));
                list.Add(New(second, "wst", "1", "Hurt", "-"));
                list.Add(New(50.7, "wst", "1", "Idle", "-"));
            }
            T.Check(Compare(s).Mismatches.All(m => m.Kind != "wst"), "false alarm");
            s.Guest.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.F[0] == "Hurt" && e.T > At(50.4) && e.T < At(50.5));
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst"), "the guest never saw the blows: not caught");
        }

        // Wizard 0 stands from 49.5 to 50.0 s; enemy 3 of the first floor from 31 s on.
        [Test]
        private static void FlickeringIsCaughtAndOneGlimpseIsNot()
        {
            void Toggle(List<Ev> list, string kind, string key, double from, int times, string back, string to)
            {
                for (int i = 0; i < times; i++)
                {
                    list.Add(New(from + i * 0.06, kind, key, to, "-"));
                    list.Add(New(from + i * 0.06 + 0.03, kind, key, back, "-"));
                }
            }
            foreach (var (kind, key, at) in new[] { ("wst", "0", 49.6), ("est", "3", 38.0) })
                foreach (int times in new[] { 1, 5 })
                    foreach (string sides in new[] { "guest", "host", "both" })
                    {
                        var s = new Session();
                        if (sides != "host") Toggle(s.Guest, kind, key, at + 0.02, times, "Idle", "Run");
                        if (sides != "guest") Toggle(s.Host, kind, key, at, times, "Idle", "Run");
                        var found = Compare(s).Mismatches;
                        bool caught = found.Count == 1 && found[0].Kind == kind && found[0].Text.Contains(sides + " flickered");
                        T.Check(times == 1 || sides == "both" ? found.Count == 0 : caught,
                            $"{kind}, {times} times on {sides}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                    }
        }

        [Test]
        private static void FlickeringOnBothSidesIsCaughtOnlyWhereItIsMore()
        {
            void Toggle(List<Ev> list, string kind, string key, double from, int times)
            {
                for (int i = 0; i < times; i++)
                {
                    list.Add(New(from + i * 0.06, kind, key, "Run", "-"));
                    list.Add(New(from + i * 0.06 + 0.03, kind, key, "Idle", "-"));
                }
            }
            foreach (var (kind, key, at) in new[] { ("wst", "0", 49.6), ("est", "3", 38.0) })
                foreach (var (more, less, flickers) in new[] { (4, 3, false), (4, 2, true), (5, 2, true) })
                    foreach (string side in new[] { "guest", "host" })
                    {
                        var s = new Session();
                        Toggle(s.Guest, kind, key, at + 0.02, side == "guest" ? more : less);
                        Toggle(s.Host, kind, key, at, side == "host" ? more : less);
                        var found = Compare(s).Mismatches;
                        bool caught = found.Count == 1 && found[0].Kind == kind && found[0].Text.Contains(side + " flickered");
                        T.Check(flickers ? caught : found.Count == 0,
                            $"{kind}, {more} times on the {side}, {less} on the other: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                    }
        }

        [Test]
        private static void OnlyAStallMaySwallowAShortStep()
        {
            foreach (string missingOn in new[] { "guest", "host" })
                foreach (var (what, step, lasts, frame, early, clean) in new[]
                {
                    ("a stall", "Run", 90, "72.00", 0, true),
                    ("no stall", "Run", 90, "9.00", 0, false),
                    ("a stall too short for it", "Run", 90, "30.00", 0, false),
                    ("a long step", "Run", 180, "150.00", 0, false),
                    ("a longer run, all of it in the frame", "Run", 130, "150.00", 0, true),
                    ("a longer run, longer than the frame", "Run", 130, "118.00", 0, false),
                    ("a longer cast", "WaterState", 130, "150.00", 0, false),
                    ("a blow", "Hurt", 90, "72.00", 0, false),
                    ("it went on without the step", "Run", 90, "72.00", 80, false),
                })
                {
                    var s = new Session();
                    List<Ev> shown = missingOn == "guest" ? s.Host : s.Guest, other = missingOn == "guest" ? s.Guest : s.Host;
                    var cast = Find(shown, "wst", "0", 50, "FireballState");
                    var idle = Find(shown, "wst", "0", (cast.T - Session.T0) / 1000.0, "Idle");
                    shown.Add(new Ev { T = idle.T - lasts, Kind = "wst", Key = "0", F = new[] { step, "-" } });
                    Find(other, "wst", "0", (idle.T - Session.T0) / 1000.0 - 0.1, "Idle").T = idle.T - early;
                    other.Where(e => e.Kind == "feel" && e.T > cast.T + 150).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                    var found = Compare(s).Mismatches;
                    T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"),
                        $"{what}, missing on the {missingOn}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // The same moment with the copy ahead. As recorded it was so by 2 ms (its jump began at 374.734 s, the host's at 374.736), not by 30, and stood for 161 ms beside a host's frame of 136.
        [Test]
        private static void ACopyThatWasAheadStandsForThatMuchLonger()
        {
            foreach (var (what, step, aheadMs, frame, clean) in new[]
            {
                ("as recorded", "Idle", 2, "136.33", true), ("further ahead", "Idle", 30, "136.33", true), ("a frame too short for it", "Idle", 30, "120.00", false),
                ("further ahead than two copies are", "Idle", 90, "90.00", false), ("a run", "Run", 30, "136.33", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(48) && e.T < At(53));
                foreach (var (side, at) in new[] { (s.Host, 49.6), (s.Guest, 49.6 - aheadMs / 1000.0) }) side.Add(New(at, "wst", "0", "UseEarthJump", "UseEarthJump"));
                s.Guest.Add(New(49.85, "wst", "0", step, "-"));
                foreach (var (side, at) in new[] { (s.Host, 50.0), (s.Guest, 50.011) })
                {
                    side.Add(New(at, "wst", "0", "UseCreepingTendril", "UseCreepingTendril"));
                    side.Add(New(at + 0.6, "wst", "0", "Idle", "-"));
                }
                s.Host.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > At(49.5) && e.T < At(50.6));
                s.Host.Add(New(50.006, "feel", "-", "frameMs", frame));
                s.Host.Add(New(50.006, "feel", "-", "hitchMs", frame)); // the recorder writes both for so long a frame
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var said = Compare(s).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // versus-match 2026-12-28_01-06-41, 278.5 s: begun and ended in one frame, so no picture had it.
        [Test]
        private static void AStateThatWasNeverDrawnIsNoGlimpse()
        {
            foreach (var (lasts, flickers) in new[] { (1, false), (2, false), (17, true) })
                foreach (string side in new[] { "guest", "host" })
                {
                    var s = new Session();
                    for (int i = 0; i < 5; i++)
                    {
                        long t = Session.T0 + 49600 + i * 60;
                        var list = side == "guest" ? s.Guest : s.Host;
                        list.Add(new Ev { T = t, Kind = "wst", Key = "0", F = new[] { "Run", "-" } });
                        list.Add(new Ev { T = t + lasts, Kind = "wst", Key = "0", F = new[] { "Idle", "-" } });
                    }
                    var found = Compare(s).Mismatches;
                    T.Check(flickers ? found.Count == 1 && found[0].Text.Contains(side + " flickered") : found.Count == 0, $"{lasts} ms on the {side}: {found.Count} {found.FirstOrDefault()?.Text}");
                }
        }

        // versus-match 2026-12-28_01-06-41, 264.0 s: two blows 33 ms apart, then a long frame of the host, and its news of the second blow after it.
        [Test]
        private static void AGuestMayStandBeforeABlowThatALongFrameHeldBack()
        {
            foreach (var (what, frame, stands, second, state, clean) in new[]
            {
                ("the frame explains it", "89.00", 67, 122, "Idle", true),
                ("no long frame", "17.00", 67, 122, "Idle", false),
                ("it stood longer than the frame", "80.00", 100, 125, "Idle", false),
                ("the blow is later than the frame", "70.00", 67, 180, "Idle", false),
                ("it did something else", "120.00", 110, 130, "WaterState", false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Idle"), (400, "Hurt"), (433, "Hurt"), (560, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (406, "Hurt"), (433 + second - stands, state), (433 + second, "Hurt"), (560 + second, "Idle"));
                s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > t + 433).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // fault-lossy-5 2026-12-29_17-17-30: at 81.0 s both first copies of the word were lost, at 78.3 s the first copy for the first of two blows in one frame.
        [Test]
        private static void AStunWhoseWordWasLostMayBeMissing()
        {
            foreach (var (what, how, late, more, clean) in new[]
            {
                ("over", "over", 135, 0, true), ("nobody says why", "", 135, 0, false), ("the word came in time", "over", 32, 0, false),
                ("the host's was not free yet", "over", 70, 0, false), ("another blow's number", "over!", 135, 0, false), ("too often", "over", 135, 5, false),
                ("passed", "passed", 62, 0, true), ("no blow passed it", "passed!", 62, 0, false),
            })
            {
                bool twins = how == "passed"; // one of these alone was no mismatch before either: in the run three of them were
                var s = new Session { TripMs = 60 };
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                // Blows in a row, as from a boss's ball: with one missing, the others are paired with their neighbours.
                var states = new List<(int, string)> { (0, "Idle"), (17, "Run") };
                var here = new List<(int, string)>(states);
                for (int i = 0, at = 100; i < 5; i++, at += i % 2 == 0 ? 131 : 260)
                {
                    bool lost = i == 2;
                    s.Host.Add(new Ev { T = t + at, Kind = "blow", Key = "0", F = new[] { (i + 1).ToString(), "stuns" } });
                    states.Add((at, "Hurt"));
                    if (lost && twins)
                    {
                        s.Host.Add(new Ev { T = t + at + 1, Kind = "blow", Key = "0", F = new[] { "90", "stuns" } });
                        states.Add((at + 1, "Hurt"));
                    }
                    states.AddRange(new[] { (at + 81, "Idle"), (at + 97, "Run") });
                    if (!lost || twins) here.AddRange(new[] { (at + 32, "Hurt"), (at + 113, "Idle"), (at + 129, "Run") });
                    if (lost && how.Length > 1) s.Guest.Add(new Ev { T = t + at + late, Kind = "blow", Key = "0", F = new[] { how == "over!" ? "77" : "3", how.TrimEnd('!') } });
                    if (!lost) s.Guest.Add(new Ev { T = t + at + 32, Kind = "blow", Key = "0", F = new[] { (i + 1).ToString(), "stuns" } });
                }
                for (int i = 0; i < more; i++)
                {
                    s.Host.Add(new Ev { T = t - 9000 + i, Kind = "blow", Key = "1", F = new[] { (50 + i).ToString(), "stuns" } });
                    s.Guest.Add(new Ev { T = t - 8800 + i, Kind = "blow", Key = "1", F = new[] { (50 + i).ToString(), "over" } });
                }
                Replace(s.Host, "0", t, states.ToArray());
                Replace(s.Guest, "0", t, here.ToArray());
                s.Host.ByTime();
                s.Guest.ByTime();
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what} ({how}): {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // versus-match 2026-12-28_18-54-18, 254.6 s: both blows were shown in one frame, as a long one of the guest was over.
        [Test]
        private static void AGuestShowsTwoBlowsOfOneLongFrameTogether()
        {
            foreach (var (what, frame, apart, between, clean) in new[]
            {
                ("as in the run", "100.00", 0, "Idle", true), ("no long frame", "17.00", 0, "Idle", false), ("in two frames", "100.00", 30, "Idle", false),
                ("it stood for longer than the frame", "55.00", 0, "Idle", false),
            })
                foreach (string slot in new[] { "0", "1" })
                {
                    var s = new Session();
                    long t = Find(s.Host, "wst", slot, 50, "Run").T;
                    Replace(s.Host, slot, t, (0, "Idle"), (400, "Hurt"), (424, between), (491, "Hurt"), (541, "Idle"), (590, "Hurt"), (640, "Idle"), (900, "Run"));
                    Replace(s.Guest, slot, t, (0, "Idle"), (492 - apart, "Hurt"), (492, "Hurt"), (539, "Idle"), (590, "Hurt"), (639, "Idle"), (900, "Run"));
                    var longOne = s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 492).MinBy(e => e.T)!;
                    (longOne.T, longOne.F) = (t + 492, new[] { "frameMs", frame });
                    s.Guest.ByTime();
                    var found = Compare(s).Mismatches;
                    if (clean || what != "in two frames") T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}, slot {slot}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // moments-3 2026-12-28_19-04-37, shot.press.grab.guest: the blow took the shot from the hand on the host; here it had struck before the word came.
        [Test]
        private static void AShotMayStrikeBeforeTheWordOfTheBlowThatStoppedIt()
        {
            foreach (var (what, hostHurt, guestHurt, burst, guestHit, hostHit, at, clean) in new[]
            {
                ("as in the run", 17, 31, 29, true, false, "2.00", true), ("the host's shot was out", 90, 104, 60, true, false, "2.00", false),
                ("long after the word", 17, 31, 100, true, false, "2.00", false), ("it struck nobody here", 17, 31, 29, false, false, "2.00", false),
                ("the host's struck too", 17, 31, 29, true, true, "2.00", false), ("elsewhere", 17, 31, 29, true, false, "9.00", false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool isHost = side == s.Host;
                    int cast = isHost ? 0 : -70;
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && Math.Abs(e.T - Session.T0 - 50000) < 1500);
                    side.Add(At0(cast, "wst", "1", "ShootFireball", "ShootFireball"));
                    side.Add(At0(cast, "atk", "900", "w1", "ShootFireball", "1.00", "2.00"));
                    side.Add(At0(cast, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                    side.Add(At0(isHost ? hostHurt : guestHurt, "wst", "1", "Hurt", "-"));
                    if (isHost ? hostHit : guestHit) side.Add(At0(burst, "hit", "e4", "50", "0", "w1"));
                }
                s.Guest.Add(At0(burst, "cos", "900", "FireExplosion", "1.00", at));
                s.Guest.Add(At0(burst, "snd", "900", "BlazingBlitzEnd", "1.00", at, "1", "0", "0"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var found = Compare(s).Mismatches;
                foreach (string kind in new[] { "cos", "snd" }) T.Check(found.Any(m => m.Kind == kind) != clean, $"{what}, {kind}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // versus-match 2026-12-28_04-11-52, 198.9 s: the news of a blow came in a long frame of the guest, and the next blow right after that frame.
        [Test]
        private static void ABlowShownAfterALongFrameMayBeFollowedByTheNextAtOnce()
        {
            foreach (var (what, frame, first, second, between, clean) in new[]
            {
                ("the frame explains it", "167.00", 80, 119, "Idle", true),
                ("no long frame", "17.00", 80, 119, "Idle", false),
                ("later than the frame", "70.00", 80, 119, "Idle", false),
                ("the host's did something else", "167.00", 80, 119, "WaterState", false),
            })
                foreach (string slot in new[] { "0", "1" }) // a copy and the guest's own
                {
                    var s = new Session();
                    long t = Find(s.Host, "wst", slot, 50, "Run").T;
                    Replace(s.Host, slot, t, (0, "Run"), (400, "Hurt"), (452, between), (515, "Hurt"), (566, "Idle"));
                    Replace(s.Guest, slot, t, (0, "Run"), (400 + first, "Hurt"), (400 + second, "Hurt"), (566, "Idle"));
                    s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 400 + first).MinBy(e => e.T)!.T = t + 400 + first;
                    s.Guest.First(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T == t + 400 + first).F = new[] { "frameMs", frame };
                    var found = Compare(s).Mismatches;
                    T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}, slot {slot}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // versus-match 2026-12-28_04-11-52, 251.3 s: right after a stun a run of 66 ms, all of it in one long frame of the guest.
        [Test]
        private static void AStepRightAfterAStunMayBeLostInALongFrame()
        {
            foreach (var (what, frame, step, clean) in new[]
            {
                ("the frame explains it", "104.55", "Run", true), ("no long frame", "17.00", "Run", false), ("it did something else", "17.00", "WaterState", false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Run"), (198, "Hurt"), (248, "Idle"), (265, step), (331, "Idle"), (447, "Hurt"), (497, "Idle"));
                Replace(s.Guest, "0", t, (0, "Run"), (197, "Hurt"), (246, "Idle"), (451, "Hurt"), (500, "Idle"));
                var ends = s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 300).MinBy(e => e.T)!;
                (ends.T, ends.F) = (t + 351, new[] { "frameMs", frame });
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // versus-match 2026-12-28_05-10-35, 326.9 s: it stood, ran for 66 ms and stood again, the run in one frame of the guest of 122 ms. What it did after the run
        // is what the guest's was in all along.
        [Test]
        private static void OneThatCameBackFromALostStepNeverLeft()
        {
            foreach (var (what, frame, after, clean) in new[]
            {
                ("the frame explains it", "122.00", "Idle", true), ("no long frame", "17.00", "Idle", false), ("it went on to something else", "122.00", "WaterState", false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Run"), (100, "Idle"), (432, "Run"), (498, after), (631, "Hurt"), (681, "Idle"));
                Replace(s.Guest, "0", t, (0, "Run"), (103, "Idle"), (640, "Hurt"), (690, "Idle"));
                var ends = s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 440).MinBy(e => e.T)!;
                (ends.T, ends.F) = (t + 540, new[] { "frameMs", frame });
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // versus-match 2026-12-28_05-10-35, 304.6 s: what lies within one long frame of the other game could not be shown there.
        [Test]
        private static void WhatOneLongFrameHidIsNoFlicker()
        {
            foreach (string side in new[] { "guest", "host" })
                foreach (var (what, frame, clean) in new[] { ("one frame hid two of them", 150, true), ("no long frame", 0, false), ("a frame that hid none", 20, false) })
                {
                    var s = new Session();
                    List<Ev> shown = side == "guest" ? s.Guest : s.Host, other = side == "guest" ? s.Host : s.Guest;
                    for (int i = 0; i < 3; i++)
                    {
                        shown.Add(New(49.6 + i * 0.06, "wst", "0", "Run", "-"));
                        shown.Add(New(49.63 + i * 0.06, "wst", "0", "Idle", "-"));
                    }
                    if (frame > 0) other.Add(New(49.74, "feel", "-", "hitchMs", frame.ToString()));
                    var found = Compare(s).Mismatches;
                    T.Check(clean ? found.Count == 0 : found.Any(m => m.Text.Contains(side + " flickered")), $"{what}, {side}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // A strike is judged by the body that made it or that it struck. Until package LASTBOSS any other that stood near and was off explained it too.
        [Test]
        private static void OnlyTheBodiesOfAnAttackExplainWhereItIs()
        {
            foreach (var (what, off, struck, clean) in new[]
            {
                ("its owner was off", "901", "", true), ("another enemy was", "902", "", false), ("the one that it struck was", "902", "e902", true),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    for (int ms = -1200; ms <= 1200; ms += 100)
                        foreach (string id in new[] { "901", "902" })
                            side.Add(new Ev { T = At(50) + ms, Kind = "ene", Key = id, F = new[] { Session.N(side == s.Guest && id == off && ms < 0 ? 7 : 5), "5.00", "50", "Attack" } });
                    if (struck != "") side.Add(New(50.1, "hit", struck, "8", "0", "e901"));
                }
                s.Host.Add(New(50, "atk", "900", "e901", "Bite", "5.00", "5.50"));
                s.Guest.Add(New(50.02, "atk", "900", "e901", "Bite", "7.00", "5.50"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // playthrough-loop 2026-12-28_08-48-59, 1686.3 s: a mimic bit as a frame of 346 ms began on the host, and the news of it went out after that frame.
        [Test]
        private static void AnEnemyGoesOnInALongFrameOfTheHost()
        {
            foreach (var (what, frame, off, clean) in new[] { ("the frame explains it", 346, 2.0, true), ("no long frame", 0, 2.0, false), ("somewhere else", 346, -2.0, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    for (int ms = -1200; ms <= 1200; ms += 100)
                        side.Add(new Ev { T = At(50) + ms, Kind = "ene", Key = "901", F = new[] { Session.N(ms <= 0 ? 5 : 7), "5.00", "50", "Attack" } });
                if (frame > 0) s.Host.Add(New(50.35, "feel", "-", "frameMs", frame.ToString()));
                s.Host.Add(New(50, "atk", "900", "e901", "Bite", "5.00", "5.50"));
                s.Guest.Add(New(50.37, "atk", "900", "e901", "Bite", Session.N(5 + off), "5.50"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // An earth axe that is told in flight where the host's comes down (the mod's AxeLanding).
        [Test]
        private static void WhatTurnsInFlightStrikesWhereItTurnedTo()
        {
            foreach (var (what, bend, clean) in new[]
            {
                ("it turned", new[] { "EarthAxe", "25.01", "-28.98", "22.99", "-30.50" }, true), ("it did not", null, false),
                ("another one did", new[] { "EarthAxe", "27.00", "-28.98", "22.99", "-30.50" }, false),
                ("it turned to a wrong place", new[] { "EarthAxe", "25.01", "-28.98", "28.00", "-30.50" }, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(50, "atk", "901", "w0", "EarthAxe", "22.99", "-30.50"));
                s.Guest.Add(New(50.02, "atk", "901", "w0", "EarthAxe", "25.00", "-28.98"));
                if (bend != null) s.Guest.Add(New(50.05, "bend", "w0", bend));
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "atk"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // throws-land 2026-12-30_11-08-05, 82.6 s: the test gives the guest's ball a wrong place and holds the word back until it is about to land. The circle goes along.
        [Test]
        private static void ACircleGoesWithItsBallWhereTheTestSaidSo()
        {
            foreach (var (what, lied, to, clean) in new[]
            {
                ("the test said so", 50.02, "23.65", true), ("nobody said so: a player saw it at the wrong place", -1.0, "23.65", false),
                ("said much earlier", 49.0, "23.65", false), ("it went to a wrong place", 50.02, "28.90", false),
            })
            {
                var s = new Session();
                s.Host.Add(New(50, "warn", "901", "-", "CastingCircle", "0.00", "23.65"));
                s.Host.Add(New(50, "atk", "902", "-", "ThrownFireball", "0.00", "23.65"));
                if (lied > 0) s.Guest.Add(New(lied, "apart", "lied", "1", "1"));
                s.Guest.Add(New(50.02, "atk", "902", "-", "ThrownFireball", "0.28", "25.90"));
                s.Guest.Add(New(50.02, "warn", "901", "-", "CastingCircle", "0.28", "25.90"));
                s.Guest.Add(New(50.5, "bend", "-", "ThrownFireball", "0.28", "25.90", "0.00", to));
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "warn"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // versus-match 2026-12-28_01-06-41, 47.4 s: pressed 0.1 s too early for the own cooldown, and the host's wizard cast.
        [Test]
        private static void TheOwnWizardMayStandUntilTheHostCastsItsPress()
        {
            foreach (var (what, slot, stands, own, state, clean) in new[]
            {
                ("its press is repeated", "1", 320, 500, "Idle", true),
                ("a copy has no such press", "0", 320, 500, "Idle", false),
                ("it stood for too long", "1", 220, 500, "Idle", false),
                ("it cast before the host", "1", 320, 440, "Idle", false),
                ("it did not stand", "1", 320, 500, "WaterState", false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                Replace(s.Host, slot, t, (0, "Run"), (450, "FireballState"), (1200, "Idle"));
                Replace(s.Guest, slot, t, (0, "Run"), (stands, state), (own, "FireballState"), (1200, "Idle"));
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wst" && e.F[0] == "FireballState")) e.F[1] = "UseFireball"; // which skill
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // versus-match-lightning 2026-12-28_14-23-00, 103.2 and 106.9 s.
        [Test]
        private static void WhatPassedWhileNothingCameIsNoFault()
        {
            // Silent from "from" to 37.5 s, around a friend who is free on the host alone from 37.4 s for 66 ms.
            foreach (var (what, silent, clean) in new[] { ("all of it", "250.00", true), ("too short to be a break", "90.00", false), ("began after the wizard was let go", "95.00", false) })
                T.Check((LetGo("wst", "0", 66, -1, 17, s => s.Guest.Add(New(37.5, "feel", "-", "lineSilentMs", silent)), "Hurt") == "") == clean, "let go, " + what);
            T.Check(LetGo("wst", "0", 66, -1, 17, s => s.Guest.Add(New(37.42, "feel", "-", "lineSilentMs", "250.00")), "Hurt") != "", "let go, the news came before it was caught again");

            // A friend casts for 82 ms and dies; nothing came for 140 ms.
            foreach (var (what, silent, struck, then, clean) in new[]
            {
                ("never arrived", "140.00", false, "Dead", true), ("no silence", "90.00", false, "Dead", false),
                ("it made a shot", "140.00", true, "Dead", false), ("stopped by a blow, not dead", "140.00", false, "Hurt", false),
            })
            {
                var s = new Session();
                double at = Find(s.Host, "wst", "0", 50, "Idle").T / 1000.0 + 0.1;
                s.Host.Add(New(at, "wst", "0", "UseEarthAxe", "UseEarthAxe"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(at) && e.T < At(at + 1.5));
                    side.Add(New(at + 0.082, "wst", "0", then, "-"));
                    side.Add(New(at + 0.6, "wst", "0", "Idle", "-"));
                }
                if (struck) s.Host.Add(New(at + 0.05, "atk", "900", "w0", "EarthAxe", "1.00", "1.00"));
                s.Guest.Add(New(at + 0.1, "feel", "-", "lineSilentMs", silent));
                var c = Compare(s);
                bool ruled = c.Excused.Any(e => e.Rule == "GoneBeforeAnythingCame");
                var missed = c.Mismatches.Where(m => m.Kind == "wst" && m.Text.Contains("UseEarthAxe")).ToList();
                T.Check(ruled == clean && (missed.Count == 0) == clean, $"{what}: {ruled} {missed.FirstOrDefault()?.Text}");
            }
        }

        // spells-chaos 2026-12-28_14-18-23, 79.0 s: stunned, frozen 15 ms later, stunned again. The guest's one news carried the freeze.
        [Test]
        private static void AStateIsPairedWithItsOwnAndNotPassedOver()
        {
            static bool Clean((double At, string State)[] host, (double At, string State)[] guest)
            {
                var s = new Session(0);
                foreach (var (screen, states) in new[] { (s.Host, host), (s.Guest, guest) })
                {
                    screen.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    screen.Add(New(50, "est", "900", "Idle"));
                    foreach (var (at, state) in states) screen.Add(New(at, "est", "900", state));
                    screen.Add(New(54, "edie", "900"));
                }
                return !Compare(s).Mismatches.Any(m => m.Kind == "est");
            }

            var freeze = new[] { (52.032, "Frozen"), (52.083, "Hurt"), (53.0, "Chase") };
            T.Check(Clean(new[] { (52.0, "Hurt"), (52.015, "Frozen"), (52.080, "Hurt"), (53.0, "Chase") }, freeze), "a stun of 15 ms before the freeze");
            T.Check(!Clean(new[] { (52.0, "Attack"), (52.4, "Frozen"), (53.0, "Chase") }, new[] { (52.03, "Frozen"), (52.42, "Attack"), (53.0, "Chase") }), "the other way round");
            T.Check(!Clean(new[] { (52.0, "Hurt"), (52.5, "Chase"), (53.0, "Attack") }, freeze), "a freeze that the host never had");
        }

        [Test]
        private static void ASilentLineIsToldAndExcusesNothing()
        {
            foreach (var (ms, told) in new[] { ("280.00", true), ("90.00", false) })
            {
                var s = new Session();
                s.Guest.Add(New(50, "feel", "-", "lineSilentMs", ms));
                var c = Compare(s);
                Clean(c, "only told");
                T.Check(c.Warnings.Exists(w => w.Contains("nothing came from the host")) == told, ms);
            }
        }

        // versus-result 2026-12-28_02-39-19: the line was gone for 3 s as the round ended.
        [Test]
        private static void ABreakOfTheLineExcusesOnlyWhatItHeldUp()
        {
            foreach (var (what, silent, did, shown, clean) in new[]
            {
                ("shown when the line is back", "3026.00", 42.0, 45.1, true), ("just on its way as the line went", "3026.00", 41.93, 45.1, true),
                ("no break", "90.00", 42.0, 45.1, false), ("a few lost messages", "700.00", 44.4, 47.1, false),
                ("never shown", "3026.00", 42.0, -1, false), ("long after the line was back", "3026.00", 42.0, 47.3, false),
                ("done after the break, as late as the round was", "3026.00", 45.2, 48.3, false), ("done long before the break", "3026.00", 41.0, 45.1, false),
            })
                foreach (string kind in new[] { "cos", "slow", "run" })
                {
                    var s = new Session();
                    s.Guest.Add(New(45, "feel", "-", "lineSilentMs", silent));
                    void Did(List<Ev> side, double t)
                    {
                        if (t < 0) return;
                        if (kind == "cos") side.Add(New(t, "cos", "77", "VictoryTitle.draw", "512.00", "384.00"));
                        else if (kind == "run") side.Add(New(t, "run", "versus", "0"));
                        else side.AddRange(new[] { New(t, "slow", "-", "1"), New(t + 0.87, "slow", "-", "0") });
                    }
                    if (kind == "run") foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(38, "run", "versus", "1"));
                    Did(s.Host, did);
                    Did(s.Guest, shown);
                    var found = Compare(s).Mismatches;
                    T.Check(found.Any(m => m.Kind == kind) != clean, $"{kind}, {what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
                }
        }

        // versus-result 2026-12-28_03-16-30: the fanfare came when the line was back, and the token's sound is 3.2 s after it on each screen.
        [Test]
        private static void ASoundThatTheLineHeldUpIsDueWhenItIsBack()
        {
            foreach (var (what, silent, did, heard, clean) in new[]
            {
                ("heard when the line is back", "3026.00", 42.0, 45.1, true), ("no break", "90.00", 42.0, 45.1, false),
                ("never heard", "3026.00", 42.0, -1, false), ("long after the line was back", "3026.00", 42.0, 47.3, false),
                ("made after the break", "3026.00", 45.2, 48.3, false), ("made long before the break", "3026.00", 41.0, 45.1, false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(45, "feel", "-", "lineSilentMs", silent));
                s.Host.Add(Heard(did, "FloorVictory"));
                if (heard > 0) s.Guest.Add(Heard(heard, "FloorVictory"));
                Judge(s, what, clean);
            }

            foreach (var (what, silent, token, reset, clean) in new[]
            {
                ("as late as the title", "3026.00", 48.3, -1, true), ("at the reset that cut the result", "3026.00", 47.3, 47.4, true),
                ("the result was cut without it", "3026.00", -1, 47.4, false), ("never", "3026.00", -1, -1, false),
                ("long after the reset", "3026.00", 49.6, 47.4, false), ("later than the title was", "3026.00", 50.5, -1, false),
                ("no break", "90.00", 48.3, -1, false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(45, "feel", "-", "lineSilentMs", silent));
                s.Host.Add(New(42, "cos", "77", "VictoryTitle.draw", "512.00", "384.00"));
                s.Guest.Add(New(45.1, "cos", "77", "VictoryTitle.draw", "512.00", "384.00"));
                s.Host.Add(Heard(45.2, "SwordDraw"));
                if (token > 0) s.Guest.Add(Heard(token, "SwordDraw"));
                if (reset > 0) foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(reset, "cos", "78", "RoundTitle.ready", "512.00", "384.00"));
                Judge(s, "the token, " + what, clean);
            }

            static void Judge(Session s, string what, bool clean)
            {
                var found = Compare(s).Mismatches;
                T.Check(found.Any(m => m.Kind == "snd") != clean, $"{what}: clean should be {clean}: {found.FirstOrDefault(m => m.Kind == "snd")?.Text}");
            }
        }

        // versus-result 2026-12-28_02-41-44, 62.5 s.
        [Test]
        private static void TheFallenStandUpBeforeTheResetIsHeard()
        {
            foreach (var (what, arena, first, again, clean) in new[]
            {
                ("the reset is heard a little later", true, 470, 650, true), ("not in the arena", false, 470, 650, false),
                ("a whole round behind", true, 470, 1300, false), ("late the first time too", true, 700, 850, false),
            })
            {
                var s = arena ? InTheArena() : new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (-90, "Dead"), (0, "Idle"));
                Replace(s.Guest, "0", t, (-60, "Dead"), (first, "Idle"), (again, "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}");
            }
        }

        // Swing, step, blow. The other copy swings late and is hit without the step. Wizard 1 is the guest's own.
        [Test]
        private static void OnlyALateCopyMayBeHitBeforeAStep()
        {
            foreach (var (what, slot, missingOn, step, late, lasts, clean) in new[]
            {
                ("a short step", "0", "guest", "Run", 90, 80, true),
                ("a short step", "0", "host", "Run", 90, 80, true),
                ("the own swing", "1", "host", "WindSlashBasic", 150, 160, true),
                ("the own swing, too little late", "1", "host", "WindSlashBasic", 90, 160, false),
                ("the own swing, on the other side", "1", "guest", "WindSlashBasic", 150, 160, false),
                ("not late", "0", "guest", "Run", 0, 80, false),
                ("too little late", "0", "guest", "Run", 20, 95, false),
                ("later than the latency", "0", "guest", "Run", 240, 80, false),
                ("a long step", "0", "guest", "Run", 150, 130, false),
                ("another blow", "0", "guest", "Hurt", 90, 80, false),
            })
            {
                var s = new Session { SlowerMs = 40 };
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool missing = side == (missingOn == "guest" ? s.Guest : s.Host);
                    int blow = 400 + lasts, first = missing ? late : 0;
                    var states = new List<(int, string)> { (0, "Idle"), (100 + first, "WindSlashBasic") };
                    if (!missing) states.Add((500, step));
                    states.Add((100 + blow, "Frozen"));
                    states.Add((1200, "Idle"));
                    Replace(side, slot, t, states.ToArray());
                }
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"),
                    $"{what}, slot {slot}, missing on the {missingOn}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                int own = Compare(s).OwnActionsCutOff.Count;
                T.Check(own == (clean && slot == "1" ? 1 : 0), $"{what}, slot {slot}: {own} own actions counted");
            }
        }

        // versus-match-chaos 2026-12-28_07-48-49, 116.1 s: the guest's own swing was over just before a blow. The host's game had stood still as it began.
        [Test]
        private static void AFrameOfTheHostHoldsUpItsSwing()
        {
            foreach (var (what, frameMs, endsMs, clean) in new[] { ("as recorded", 142, 255, true), ("no long frame", 5, 255, false), ("one long before", 142, 60, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "1", 50, "Run").T;
                Replace(s.Guest, "1", t, (0, "Idle"), (100, "WindSlashBasic"), (500, "Idle"), (600, "Hurt"), (1200, "Idle"));
                Replace(s.Host, "1", t, (0, "Idle"), (260, "WindSlashBasic"), (652, "Hurt"), (1200, "Idle"));
                s.Host.Add(New((t - Session.T0 + endsMs) / 1000.0, "feel", "-", "hitchMs", frameMs.ToString()));
                s.Host.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "wst");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // The same recording, 137.1 s: a walk began in a long frame of the host, which was written down 9 ms after the picture.
        [Test]
        private static void APictureThatBeganInALongFrameMayComeWithItsEnd()
        {
            foreach (var (frameMs, clean) in new[] { (113, true), (20, false) })
            {
                var s = new Session(0);
                var picture = OnePicture(s);
                long began = picture.T - long.Parse(picture.F[4]);
                picture.F[4] = (long.Parse(picture.F[4]) - 90).ToString(); // 90 ms later on the guest
                s.Guest.Add(new Ev { T = began + 99, Kind = "feel", Key = "-", F = new[] { "hitchMs", frameMs.ToString() } });
                s.Guest.ByTime();
                T.Check(ComparePictures(s, r => (r.BeginMs, r.StartMs) = (50, 0)).Mismatches.Any(m => m.Text.Contains("the picture Forehand began")) != clean, $"a frame of {frameMs} ms");
            }
        }

        // Swing, cast, blow, and the host's wizard never cast: its press came later than the states before it.
        [Test]
        private static void APressThatWasHeldUpMayMeetTheBlow()
        {
            foreach (var (what, slot, answerMs, others, held, clean) in new[]
            {
                ("the answer took much longer", "1", 160, 6, "", true),
                ("it took as long as always", "1", 85, 6, "", false),
                ("nobody knows what is usual", "1", 160, 2, "", false),
                ("a friend's wizard", "0", 160, 6, "", false),
                ("the test held it back", "1", 0, 0, "1", true),
                ("and a friend's", "0", 0, 0, "0", true),
                ("it held back another's", "0", 0, 0, "1", false),
            })
            {
                var s = new Session { SlowerMs = 40 };
                var run = Find(s.Host, "wst", slot, 50, "Run");
                double at = (run.T - Session.T0) / 1000.0;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    var states = new List<(int, string)> { (0, "Idle"), (100 + (host ? 60 : 0), "WindSlashBasic") };
                    if (!host) states.Add((500, "ShootFireArc"));
                    states.Add((660, "Hurt"));
                    states.Add((1200, "Idle"));
                    Replace(side, slot, run.T, states.ToArray());
                }
                for (int i = 0; i < others; i++) s.Guest.Add(New(at - 10 + i, "feel", "-", "hostDelayMs", "80.00"));
                if (answerMs > 0) s.Guest.Add(New(at + 0.49 + answerMs / 1000.0, "feel", "-", "hostDelayMs", answerMs + ".00"));
                if (held != "")
                {
                    s.Host.Add(New(at + 0.45, "apart", "press", held, "1"));
                    s.Host.Add(New(at + 0.66, "apart", "press", held, "0"));
                }
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // The host's wizard stood or walked for a moment between two casts or after a blow; the copy went straight on.
        [Test]
        private static void ACopyMayGoPastAShortStep()
        {
            foreach (var (what, slot, step, before, lasts, late, copyShows, off, clean) in new[]
            {
                ("between two casts", "0", "Idle", "FireballState", 80, 80, "", 0.0, true),
                ("after a blow", "0", "Run", "Hurt", 80, 80, "", 0.0, true),
                ("a longer step", "0", "Run", "FireballState", 130, 80, "", 0.0, false),
                ("the copy was not late", "0", "Run", "FireballState", 80, 0, "", 0.0, false),
                ("at another place afterwards", "0", "Run", "FireballState", 80, 80, "", 3.0, false),
                ("a cast is missing", "0", "WindSlashBasic", "FireballState", 80, 80, "", 0.0, false),
                ("the copy did something else", "0", "Run", "FireballState", 80, 80, "PlayerSlide", 0.0, false),
                ("the own wizard", "1", "Idle", "FireballState", 80, 80, "", 0.0, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    string between = side == s.Host ? step : copyShows;
                    int lag = side == s.Host ? 0 : late;
                    var states = new List<(int, string)> { (0, "Idle"), (100 + lag, before) };
                    if (between != "") states.Add((500 + lag, between));
                    states.Add((500 + lasts + lag, "ShootFireArc"));
                    states.Add((1200, "Idle"));
                    Replace(side, slot, t, states.ToArray());
                }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot && e.T >= t + 500 && e.T < t + 1000)) Shift(e, off);
                PassedOver(s, "wst", what, clean);
            }
        }

        // versus-match 2026-12-28_06-29-34, 159.9 s: a frame of 127 ms in the stroke before it, and the 116 ms of running after it were over by then.
        [Test]
        private static void ACopyMayGoPastAStepAsLongAsTheFrameThatHeldItUp()
        {
            foreach (var (what, lasts, frame, frameAt, clean) in new[]
            {
                ("as recorded", 116, 127, 110, true), ("no long frame", 116, 0, 0, false), ("a longer step", 140, 127, 110, false),
                ("a usual frame", 116, 40, 110, false), ("the frame came after it", 116, 127, 900, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Idle"), (100, "FireballState"), (500, "Run"), (500 + lasts, "ShootFireArc"), (1200, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (225, "FireballState"), (640, "ShootFireArc"), (1200, "Idle"));
                if (frame > 0) s.Guest.Add(new Ev { T = t + 100 + frameAt, Kind = "feel", Key = "-", F = new[] { "frameMs", frame.ToString() } });
                PassedOver(s, "wst", what, clean);
            }
        }

        private static void WstRow(Session s, string what, bool clean)
        {
            var found = Compare(s).Mismatches;
            T.Check(clean ? found.Count == 0 : found.Any(m => m.Kind == "wst"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
        }

        // versus-match 2026-12-28_08-05-29, 41.4 s: a cast right after a stun, and 50 ms later the next blow.
        [Test]
        private static void ACastThatABlowEndsBeforeTheHostsWordMayBeMissing()
        {
            foreach (var (what, slot, stood, lasts, struck, clean) in new[]
            {
                ("as recorded", "0", 31, 50, false, true), ("it had struck", "0", 31, 50, true, false), ("the word had come", "0", 31, 90, false, false),
                ("it did not come out of a stun", "0", 120, 50, false, false), ("the own wizard", "1", 31, 50, false, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                int cast = 450 + stood, blow = cast + lasts;
                Replace(s.Host, slot, t, (0, "Idle"), (400, "Hurt"), (450, "Idle"), (cast, "FireballState"), (blow, "Hurt"), (blow + 280, "Idle"));
                Replace(s.Guest, slot, t, (0, "Idle"), (400, "Hurt"), (450, "Idle"), (blow, "Hurt"), (blow + 280, "Idle"));
                Find(s.Host, "wst", slot, (t + cast - Session.T0) / 1000.0, "FireballState").F = new[] { "FireballState", "Fireball" };
                if (struck)
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(new Ev { T = t + cast + 30, Kind = "atk", Key = "9001", F = new[] { "w" + slot, "Fireball", "1.00", "1.00" } });
                WstRow(s, what, clean);
            }
        }

        // The signature, pressed on the guest just before the blow was seen there, on a line of 120 ms. The host's wizard was hit, and cast out of the stun.
        [Test]
        private static void ASignatureThatOutlastsABlowShowsNoStun()
        {
            foreach (var (what, stun, guests, clean) in new[]
            {
                ("it went on", 130, new[] { (0, "Idle"), (390, "Tornado"), (1000, "Idle") }, true),
                ("another arcana", 130, new[] { (0, "Idle"), (390, "Tornado"), (1000, "Idle") }, false),
                ("the guest never cast", 130, new[] { (0, "Idle") }, false),
                ("the blow stopped it there", 130, new[] { (0, "Idle"), (390, "Tornado"), (420, "Hurt"), (670, "Idle") }, false),
                ("a stun too long for that", 320, new[] { (0, "Idle"), (390, "Tornado"), (1000, "Idle") }, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "1", 50, "Run").T;
                Replace(s.Host, "1", t, (0, "Idle"), (400, "Hurt"), (400 + stun, "Tornado"), (1000 + stun, "Idle"));
                Replace(s.Guest, "1", t, guests);
                s.Guest.RemoveAll(e => e.Kind == "clk");
                s.Guest.Add(new Ev { T = t, Kind = "clk", Key = "", F = new[] { "0", "120" } }); // there and back
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var cast in side.Where(e => e.Kind == "wst" && e.F[0] == "Tornado")) cast.F = what == "another arcana" ? new[] { "Tornado", "SummonTornado" } : new[] { "Tornado", "SummonTornado", "signature" };
                WstRow(s, what, clean);
            }
        }

        // versus-match 2026-12-28_08-05-29, 68.7 s: it stood between two blows for 98 ms, all of them in one frame of the host.
        [Test]
        private static void AStepWithinALongFrameOfTheHostMayBeMissing()
        {
            foreach (var (what, state, stood, frame, ends, clean) in new[]
            {
                ("as recorded", "Idle", 98, 98, 0, true), ("no long frame", "Idle", 98, 0, 0, false), ("it stood before the frame too", "Idle", 170, 98, 0, false),
                ("a frame that was over before", "Idle", 98, 98, -60, false), ("a cast", "FireballState", 98, 98, 0, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Idle"), (400, "Hurt"), (614, state), (614 + stood, "Hurt"), (900, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (410, "Hurt"), (618 + stood, "Hurt"), (905, "Idle"));
                if (frame > 0) s.Host.Add(new Ev { T = t + 614 + stood + 1 + ends, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                WstRow(s, what, clean);
            }
        }

        // moments-random 2026-12-30_06-42-42, 343.7 s: the host's wizard went from one cast into the next in a frame of 136 ms, and a friend's copy stood in between.
        [Test]
        private static void ACopyMayStandThroughALongFrameOfTheHost()
        {
            foreach (var (what, state, sooner, stood, frame, ends, clean) in new[]
            {
                ("as recorded", "Idle", 54, 161, 136, 0, true), ("no long frame", "Idle", 54, 161, 0, 0, false), ("a frame too short for it", "Idle", 54, 161, 45, 0, false),
                ("it stood before the frame too", "Idle", 54, 260, 136, 0, false), ("a run", "Run", 54, 161, 136, 0, false), ("a frame that was over before", "Idle", 54, 161, 136, -80, false), ("another cast", "Tornado", 54, 161, 136, 0, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Idle"), (400, "FireballState"), (900, "Hurt"), (1200, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (400 - sooner, "FireballState"), (860 - stood, state), (860, "Hurt"), (1160, "Idle"));
                if (frame > 0) s.Host.Add(new Ev { T = t + 906 + ends, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                WstRow(s, what, clean);
            }
        }

        // moments-random 2026-12-30_20-19-53, 84.2 s: a stand of one picture in slow motion, 50 ms on the clock.
        [Test]
        private static void AStandOfOnePictureInSlowMotion()
        {
            foreach (var (what, state, stood, later, hostSlow, guestSlow, onGuest, played, clean) in new[]
            {
                ("as recorded", "Idle", 50, 7, 500, 500, false, 13, true), ("on the guest", "Idle", 50, 7, 500, 500, true, 13, true), ("no slow motion", "Idle", 60, 7, 0, 0, false, 13, false),
                ("more than one picture of the game", "Idle", 60, 7, 500, 500, false, 34, false), ("nobody knows how fast it was", "Idle", 60, 7, 500, 500, false, -1, false),
                ("it was over before", "Idle", 60, 7, 150, 150, false, 13, false), ("it stood for longer", "Idle", 80, 7, 500, 500, false, 13, false), ("the next step came late", "Idle", 60, 70, 500, 500, false, 13, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                var (here, there) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow");
                Replace(here, "0", t, (0, "Idle"), (400, "FireballState"), (900 - stood, state), (900, "Hurt"), (1200, "Idle"));
                Replace(there, "0", t, (0, "Idle"), (400, "FireballState"), (900 + later, "Hurt"), (1200 + later, "Idle"));
                if (played >= 0) here.Add(new Ev { T = t + 901, Kind = "pic", Key = "w0", F = new[] { "IdleDown", "0.00", "0.80", played.ToString(), (stood + 1).ToString(), "0.00", "17" } });
                foreach (var (list, ms) in new[] { (s.Host, hostSlow), (s.Guest, guestSlow) })
                {
                    if (ms == 0) continue;
                    list.Add(new Ev { T = t + 600, Kind = "slow", Key = "-", F = new[] { "1" } });
                    list.Add(new Ev { T = t + 600 + ms, Kind = "slow", Key = "-", F = new[] { "0" } });
                }
                WstRow(s, what, clean);
            }
        }

        // versus-match 2026-12-28_08-05-29, 163.6 s: a frame of 145 ms put off two strokes by 111 ms, and the host's 100 ms of running were over before the second was.
        [Test]
        private static void ACopyMayHoldItsPoseAfterAStrokeThatALongFramePutOff()
        {
            foreach (var (what, frame, ran, stood, blow, clean) in new[]
            {
                ("as recorded", 145, 100, 115, 0, true), ("no long frame", 0, 100, 115, 0, false), ("a frame too short for it", 60, 100, 115, 0, false),
                ("it ran for longer", 145, 160, 80, 0, false), ("it held the pose for longer", 145, 100, 300, 0, false), ("the blow came late too", 145, 100, 115, 60, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                int hurt = 748 + ran + stood;
                Replace(s.Host, "0", t, (0, "Idle"), (301, "FireballState"), (400, "FireballState"), (748, "Run"), (748 + ran, "Idle"), (hurt, "Hurt"), (hurt + 50, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (412, "FireballState"), (511, "FireballState"), (hurt + 13 + blow, "Hurt"), (hurt + 63 + blow, "Idle"));
                if (frame > 0) s.Guest.Add(new Ev { T = t + 396, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                WstRow(s, what, clean);
            }
        }

        // playthrough-air 2026-12-28_09-57-31, 601.0 s: the same without a blow after it. The frame put off two strokes, and the host's wizard ran and then stood.
        [Test]
        private static void ACopyMayGoFromALateStrokeToStanding()
        {
            foreach (var (what, frame, ran, stands, clean) in new[]
            {
                ("as recorded", 176, 115, 183, true), ("no long frame", 0, 115, 183, false), ("a frame too short for it", 60, 115, 183, false),
                ("it ran for longer", 176, 190, 200, false), ("it held the pose for longer", 176, 115, 300, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Idle"), (301, "FireballState"), (500, "FireballState"), (897, "Run"), (897 + ran, "Idle"), (1400, "Hurt"), (1450, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (437, "FireballState"), (633, "FireballState"), (897 + stands, "Idle"), (1410, "Hurt"), (1460, "Idle"));
                if (frame > 0) s.Guest.Add(new Ev { T = t + 421, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                WstRow(s, what, clean);
            }
        }

        // playthrough-air 2026-12-28_09-57-31, 448.0 and 548.6 s: a stop of 65 ms within a run, and a run of 132 ms with another run 333 ms after it.
        [Test]
        private static void AStopWithinARunAndTheRunAfterALostOneMayFallIntoALongFrame()
        {
            foreach (var (frame, clean) in new[] { ("168.00", true), ("40.00", false) })
                foreach (bool stop in new[] { true, false })
                {
                    var s = new Session();
                    long t = Find(s.Host, "wst", "0", 50, "Run").T;
                    if (stop)
                    {
                        Replace(s.Host, "0", t, (0, "Idle"), (283, "Run"), (367, "Idle"), (432, "Run"), (581, "Idle"), (846, "FireballState"), (1446, "Idle"));
                        Replace(s.Guest, "0", t, (0, "Idle"), (297, "Run"), (583, "Idle"), (849, "FireballState"), (1449, "Idle"));
                    }
                    else
                    {
                        Replace(s.Host, "0", t, (0, "Run"), (99, "Idle"), (283, "Run"), (415, "Idle"), (748, "Run"), (864, "FireballState"), (1464, "Idle"));
                        Replace(s.Guest, "0", t, (0, "Run"), (112, "Idle"), (747, "Run"), (863, "FireballState"), (1463, "Idle"));
                    }
                    var ends = s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 400).MinBy(e => e.T)!;
                    (ends.T, ends.F) = (t + 456, new[] { "frameMs", frame });
                    s.Guest.ByTime();
                    WstRow(s, $"{(stop ? "a stop" : "a run")}, a frame of {frame} ms", clean);
                }
        }

        // versus-match 2026-12-28_08-05-29, 223.5 s: 98 ms of running and the blow after it, all in one frame of the guest of 169 ms.
        [Test]
        private static void AStepAndTheBlowAfterItMayBothFallIntoALongFrame()
        {
            foreach (var (what, frame, step, clean) in new[] { ("as recorded", "168.84", "Run", true), ("no long frame", "17.00", "Run", false), ("a cast", "168.84", "WaterState", false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Run"), (200, "Hurt"), (251, "Idle"), (317, step), (415, "Hurt"), (465, "Idle"));
                Replace(s.Guest, "0", t, (0, "Run"), (196, "Hurt"), (246, "Idle"), (449, "Hurt"), (464, "Idle"));
                var ends = s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 300).MinBy(e => e.T)!;
                (ends.T, ends.F) = (t + 450, new[] { "frameMs", frame });
                WstRow(s, what, clean);
            }
        }

        // versus-match 2026-12-28_07-04-07, 283.6 s: the guest's wizard struck once more while the host's game stood still in one frame, at whose end the blow was.
        [Test]
        private static void AStrokeWithinALongFrameOfTheHostThatABlowEnds()
        {
            foreach (var (what, frame, blowMs, doing, clean) in new[]
            {
                ("as recorded", 123, 51, "ShockTouchBasic", true), ("no long frame", 0, 51, "ShockTouchBasic", false), ("a frame that began after it", 30, 51, "ShockTouchBasic", false),
                ("the blow came much later", 123, 200, "ShockTouchBasic", false), ("the host's never began that cast", 123, 51, "Run", false),
            })
            {
                var s = new Session();
                long t = At(50);
                Replace(s.Host, "0", t, (-100, doing), (42, "Hurt"), (800, "Idle"));
                Replace(s.Guest, "0", t, (-100, "ShockTouchBasic"), (blowMs, "Hurt"), (800, "Idle"));
                s.Guest.Add(New(50, "atk", "900", "w0", "ShockTouchBasic", "3.00", "4.00"));
                if (frame > 0) s.Host.Add(New(50.044, "feel", "-", "hitchMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "atk");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // playthrough-earth 2026-12-28_14-19-06, 699.5 s: the second flame of a volley, on its guest's screen alone, as the way out stopped everybody.
        [Test]
        private static void TheLastFlameBeforeEverybodyIsStopped()
        {
            foreach (var (what, began, hosts, stopped, kind, clean) in new[]
            {
                ("as recorded", -219, "ShootFireArc", -4, "Paused", true), ("the host's had time for it", -240, "ShootFireArc", -4, "Paused", false),
                ("the host's never began that cast", -219, "Idle", -4, "Paused", false), ("something else ended it", -219, "ShootFireArc", -4, "Idle", false),
                ("the host's was stopped long after it", -219, "ShootFireArc", 200, "Paused", false),
            })
            {
                var s = new Session();
                long t = At(50);
                Replace(s.Host, "0", t, (began, hosts), (stopped, kind), (900, "Idle"));
                Replace(s.Guest, "0", t, (-232, "ShootFireArc"), (12, kind), (900, "Idle"));
                s.Guest.Add(New(50, "atk", "900", "w0", "ShootFireArc", "3.00", "4.00"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                T.Check(Compare(s).Mismatches.Exists(m => m.Kind == "atk") != clean, $"{what}: clean should be {clean}");
            }
        }

        // versus-match-chaos 2026-12-28_09-12-47, 261.8 s: the frame was written down 26 ms after the blow that came at its end.
        [Test]
        private static void TheLongFrameMayBeWrittenDownWellAfterTheBlowAtItsEnd()
        {
            foreach (var (what, frame, blow, clean) in new[] { ("as recorded", 175, 63, true), ("no long frame", 0, 63, false), ("a blow before the stroke", 175, -20, false), ("a frame that began after it", 80, 63, false) })
            {
                var s = new Session();
                long t = At(50);
                Replace(s.Host, "0", t, (-90, "ShockTouchBasic"), (blow, "Hurt"), (800, "Idle"));
                Replace(s.Guest, "0", t, (-90, "ShockTouchBasic"), (68, "Hurt"), (800, "Idle"));
                s.Guest.Add(New(50, "atk", "900", "w0", "ShockTouchBasic", "3.00", "4.00"));
                if (frame > 0) s.Host.Add(New(50.089, "feel", "-", "hitchMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                T.Check(Compare(s).Mismatches.Exists(m => m.Kind == "atk") != clean, $"{what}: clean should be {clean}");
            }
        }

        // The same run, 115.2 s: the guest's own wizard cast after a stun while the host's game stood still, and the next blow came as that went on.
        [Test]
        private static void AnOwnCastWhileTheHostStoodStillMayBeMissing()
        {
            foreach (var (what, slot, frame, blow, clean) in new[]
                { ("as recorded", "1", 162, 116, true), ("no long frame", "1", 0, 116, false), ("the blow came later", "1", 162, 160, false),
                  ("a short frame", "1", 60, 116, false), ("a friend's wizard", "0", 162, 116, false) })
            {
                var s = new Session();
                long t = At(50);
                Replace(s.Host, slot, t, (-244, "Hurt"), (blow, "Hurt"), (900, "Idle"));
                Replace(s.Guest, slot, t, (-231, "Hurt"), (-17, "Idle"), (0, "UseEarthAxe"), (blow + 1, "Hurt"), (900, "Idle"));
                if (frame > 0) s.Host.Add(New(50.108, "feel", "-", "hitchMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                T.Check(Compare(s).Mismatches.Exists(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}");
            }
        }

        // The same run, 232.5 s: as a round began the host's game stood still for 0.5 s after the first of the wizards, and the guests showed all of them in one frame.
        [Test]
        private static void WizardsThatComeTogetherWaitForTheHostsLongFrames()
        {
            foreach (var (what, first, second, together, late, clean) in new[]
            {
                ("as recorded", 289, 366, true, 623, true), ("the host's game ran", 0, 0, true, 623, false), ("not all in one frame", 289, 366, false, 623, false),
                ("much later than those frames", 289, 366, true, 1200, false), ("only the first of them", 289, 0, true, 900, false),
            })
            {
                var s = new Session();
                long t = At(50);
                foreach (var (slot, on) in new[] { ("0", 0), ("1", 543) })
                {
                    Replace(s.Host, slot, t, (on, "Idle"));
                    Replace(s.Guest, slot, t, (slot == "1" && !together ? late - 30 : late, "Idle"));
                    foreach (var list in new[] { s.Host, s.Guest }) list.Add(State(t - 90, slot, "Paused"));
                }
                if (first > 0) s.Host.Add(New(50.302, "feel", "-", "hitchMs", first.ToString()));
                if (second > 0) s.Host.Add(New(50.543, "feel", "-", "hitchMs", second.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Exists(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(!clean || c.Excused.Any(e => e.Rule == "ComeTogether"), $"{what}: counted");
            }
        }

        // versus-result 2026-12-31_17-12-54, 47.9 s: the host's frames were long, but no stalls, and the guest showed all when it had heard of the last.
        [Test]
        private static void WizardsThatComeTogetherWaitForTheLastOfTheHosts()
        {
            foreach (var (what, frame, last, late, together, clean) in new[]
            {
                ("as recorded", 208, 254, 528, true, true), ("the host's game ran", 0, 254, 528, true, false), ("not all in one frame", 208, 254, 528, false, false),
                ("later than that frame", 208, 254, 760, true, false), ("the last was up before that frame", 208, 20, 528, true, false), ("the last came after the guest's", 208, 700, 528, true, false),
            })
            {
                var s = new Session();
                long t = At(50);
                foreach (var (slot, on) in new[] { ("0", 0), ("1", last) })
                {
                    Replace(s.Host, slot, t, (on, "Idle"));
                    Replace(s.Guest, slot, t, (slot == "1" && !together ? late - 30 : late, "Idle"));
                    foreach (var list in new[] { s.Host, s.Guest }) list.Add(State(t - 90, slot, "Dead"));
                }
                if (frame > 0) s.Host.Add(New(50.254, "feel", "-", "hitchMs", frame.ToString()));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Exists(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}: " + string.Join(" | ", c.Mismatches.Select(m => m.T + " " + m.Text)));
                T.Check(!clean || c.Excused.Any(e => e.Rule == "ComeTogether"), $"{what}: counted");
            }
        }

        // versus-match-chaos 2026-12-28_07-10-44, 39.9 s: a ghoul changed between chasing and surrounding on the host, and two guests showed it a little later.
        [Test]
        private static void AGuestMayShowTheHostsFlicker()
        {
            foreach (var (what, hostChanges, guestChanges, clean) in new[] { ("as often", 7, 7, true), ("less often", 7, 5, true), ("more often", 7, 9, false), ("only the guest", 0, 7, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(49, "esp", "900", "Ghoul", "3.00", "4.00"));
                    side.Add(New(49.01, "est", "900", "Surround"));
                    int changes = side == s.Host ? hostChanges : guestChanges;
                    double from = side == s.Host ? 51 : 51.07, step = 0.232 / Math.Max(changes - 1, 1);
                    for (int i = 0; i < changes; i++) side.Add(New(from + i * step, "est", "900", i % 2 == 0 ? "Chase" : "Surround"));
                    if (changes == 0) side.Add(New(51.232, "est", "900", "Chase"));
                    side.Add(New(53, "est", "900", "Attack"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "est");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-fire 2026-12-31_02-10-42, 255.4 s: slow motion lay at another part of the attack on each screen. A blow ended the host's 304 ms into its picture, a second one came 50 ms later, and the
        // guest's copy sounded one moment before it heard of the first, and its picture came 18 ms further.
        [Test]
        private static void ASwingStruckOutAtTheSamePictureMayBeHeard()
        {
            foreach (var (what, hostsPicture, seen, hears, longOne, clean) in new[]
            {
                ("as recorded", "304", true, 0.001, false, true), ("the guest's next picture was a long one", "305", true, 0.001, true, true),
                ("the host's was struck long before its swing", "200", true, 0.001, false, false), ("the host's had swung already", "400", true, 0.001, false, false),
                ("the guest never saw a blow", "304", false, 0.001, false, false), ("the guest's went on for long", "304", true, 0.120, false, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(29, "esp", "900", "Knight", "3.00", "4.00"));
                    side.Add(Heard(30, "KnightAttack", "3.00"));
                    side.Add(New(49.6, "ene", "900", "3.00", "4.00", "50", "Attack", "3", "AttackRight"));
                }
                s.Host.Add(New(49.583, "est", "900", "Attack"));
                s.Host.Add(New(49.964, "hit", "e900", "4", "0", "w1"));
                s.Host.Add(New(49.964, "est", "900", "Hurt"));
                s.Host.Add(New(49.966, "pic", "e900", "AttackRight", "0.00", "0.41", hostsPicture, "382", "1.00", "750"));
                s.Host.Add(New(50.014, "hit", "e900", "14", "0", "w0"));
                s.Host.Add(New(50.014, "est", "900", "Hurt"));
                s.Guest.Add(New(49.652, "est", "900", "Attack"));
                if (seen) s.Guest.Add(New(49.95, "hit", "e900", "4", "0", "w1"));
                s.Guest.Add(Heard(50, "KnightAttack", "3.00"));
                s.Guest.Add(New(50 + hears, "est", "900", "Hurt"));
                if (longOne) s.Guest.Add(New(50.079, "feel", "-", "hitchMs", "57.14"));
                s.Guest.Add(New(50.019 + (longOne ? 0.048 : hears > 0.1 ? hears : 0), "pic", "e900", "AttackRight", "0.00", "0.43", "322", "350", "1.00", "750"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "snd");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-chaos 2026-12-28_06-33-36, 24.9 s: both saw the blow in the frame in which the knight's swing was due to sound.
        [Test]
        private static void ASwingStruckOutInTheFrameOfItsSoundMayBeHeard()
        {
            foreach (var (what, blowAt, both, before, x, name, clean) in new[]
            {
                ("as recorded", 0.0, true, "Attack", "3.00", "KnightAttack", true), ("struck long before", -0.1, true, "Attack", "3.00", "KnightAttack", false),
                ("never struck on the host", 0.0, false, "Attack", "3.00", "KnightAttack", false), ("it did not attack there", 0.0, true, "Chase", "3.00", "KnightAttack", false),
                ("somebody else's", 0.0, true, "Attack", "9.00", "KnightAttack", false), ("another sound", 0.0, true, "Attack", "3.00", "MeteorLoop", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.Add(Heard(30, name, x));
                    side.Add(New(49.6, "est", "900", host ? before : "Attack"));
                    side.Add(New(49.6, "ene", "900", "3.00", "4.00", "50", "Attack", "3", "AttackRight"));
                    if (!host || both) side.Add(New(50 + blowAt - 0.002, "hit", "e900", "5", "0", "w1"));
                    if (!host || both) side.Add(New(50 + blowAt + (host ? 0 : 0.05), "est", "900", "Hurt"));
                }
                s.Guest.Add(Heard(50, name, x));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "snd");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // playthrough 2026-12-28_14-43-34, 470.2 s: a long frame of the host held the news of a blow, and the guest's mage let its fireball fly before it came.
        [Test]
        private static void ACopyGoesOnWithItsAttackWhileALongFrameHoldsTheBlow()
        {
            foreach (var (what, frame, state, heardAt, hurtAt, x, clean) in new[]
            {
                ("as recorded", 114, "NeutralMageAttack", 50.11, 50.13, "3.00", true), ("no long frame", 17, "NeutralMageAttack", 50.11, 50.13, "3.00", false),
                ("another attack there", 114, "Chase", 50.11, 50.13, "3.00", false), ("the host's had come that far", 114, "NeutralMageAttack", 49.9, 50.13, "3.00", false),
                ("later than the frame explains", 114, "NeutralMageAttack", 50.11, 50.3, "3.00", false), ("somebody else's", 114, "NeutralMageAttack", 50.11, 50.13, "9.00", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.Add(Heard(30, "MageFireballRelease", x));
                    side.Add(New(29, "esp", "900", "Mage", "3.00", "4.00"));
                    side.Add(New(host ? 49.5 : 49.56, "est", "900", host ? state : "NeutralMageAttack"));
                    side.Add(New(49.6, "ene", "900", "3.00", "4.00", "50", "NeutralMageAttack", "3", "Charging"));
                    side.Add(New(host ? 50 : hurtAt, "est", "900", "Hurt"));
                }
                s.Host.Add(New(50.12, "feel", "-", "frameMs", frame.ToString()));
                s.Guest.Add(Heard(heardAt, "MageFireballRelease", x));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "snd");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-chaos 2026-12-28_09-06-21, 83.1 s: a Chaos Eraser took hold of the knight in that frame, which is no hit, and the host's stood for a moment.
        [Test]
        private static void ASwingEndedByAGripInTheFrameOfItsSoundMayBeHeard()
        {
            foreach (var (what, gripAt, idleMs, began, heardAfter, struck, clean) in new[]
            {
                ("as recorded", -0.005, 1, 49.67, 0.016, false, true), ("without standing", -0.005, 0, 49.67, 0.016, false, true), ("taken long before", -0.1, 1, 49.67, 0.016, false, false),
                ("it had stood there for longer", -0.005, 30, 49.67, 0.016, false, false), ("the guest's was ahead", -0.005, 1, 49.5, 0.016, false, false), ("the guest's went on", -0.005, 1, 49.67, 0.1, false, false), ("it was struck", -0.005, 1, 49.67, 0.016, true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.Add(Heard(30, "KnightAttack", "3.00"));
                    side.Add(New(29, "esp", "900", "Knight", "3.00", "4.00"));
                    side.Add(New(host ? 49.6 : began, "est", "900", "Attack"));
                    side.Add(New(49.6, "ene", "900", "3.00", "4.00", "50", "Attack", "3", "AttackRight"));
                    if (host && idleMs > 0) side.Add(New(50 + gripAt - idleMs / 1000.0, "est", "900", "Idle"));
                    side.Add(New(host ? 50 + gripAt : 50 + heardAfter, "est", "900", "Hurt"));
                }
                if (struck) s.Host.Add(New(50, "hit", "e900", "5", "0", "w1"));
                s.Guest.Add(Heard(50, "KnightAttack", "3.00"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "snd");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-chaos 2026-12-28_09-06-21, 187.1 s: a pillar of the host's lancers just missed a knight that the guest's met, and only that one went on to its strong blow.
        [Test]
        private static void ThePillarThatMetSomebodyOnTheGuestOnlyStrikesOnceMore()
        {
            foreach (var (what, guestMet, hostMet, hostStood, x, metAt, by, clean) in new[]
            {
                ("as recorded", true, false, true, 3.0, 50.088, "UsePhantomLancers", true), ("it met somebody as it came up", true, false, true, 3.0, 50.006, "UsePhantomLancers", true), ("and so did the host's", true, true, true, 3.0, 50.006, "UsePhantomLancers", false), ("it met nobody here either", false, false, true, 3.0, 50.088, "UsePhantomLancers", false), ("the host's met it too", true, true, true, 3.0, 50.088, "UsePhantomLancers", false),
                ("the host had no pillar", true, false, false, 3.0, 50.088, "UsePhantomLancers", false), ("the second is elsewhere", true, false, true, 3.4, 50.088, "UsePhantomLancers", false),
                ("the blow was long before", true, false, true, 3.0, 50.03, "UsePhantomLancers", false), ("another arcana", true, false, true, 3.0, 50.088, "UseChaosWard", false),
            })
            {
                var s = new Session();
                if (hostStood) s.Host.Add(Strikes(50, 3.1, by));
                s.Guest.Add(Strikes(50.005, 3, by));
                s.Guest.Add(Strikes(50.104, x, by));
                if (guestMet) s.Guest.Add(New(metAt, "hit", "e900", "5", "0", "w0"));
                if (hostMet) s.Host.Add(New(metAt, "hit", "e900", "5", "0", "w0"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "atk");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }

            Ev Strikes(double t, double at, string by) => Strike(t, at, 4, "w0", by);
        }

        // spells-versus-chaos-guest 2027-01-01_22-38-28, 150.7 s: the same with other lancers around the same wizard, whose hits lay in that tenth of a second. The host's pillar struck on, so it had met nobody.
        [Test]
        private static void ThePillarThatMetSomebodyOnTheGuestOnlyBesideOthers()
        {
            foreach (var (what, hostsX, hostsBlows, hostsLast, guestMet, both, by, clean) in new[]
            {
                ("as recorded", 3.0, 4, false, true, false, "w1", true), ("the host's struck only once", 3.0, 1, false, true, false, "w1", false),
                ("the host's met somebody too, and its last blow lay elsewhere", 3.0, 1, true, true, false, "w1", false), ("the host's stood elsewhere", 3.3, 4, false, true, false, "w1", false),
                ("the host had none", 3.0, 0, false, true, false, "w1", false), ("it struck for no reason: the hits were the others'", 3.0, 4, false, false, false, "w1", false),
                ("another one struck for no reason at the same moment", 3.0, 4, false, true, true, "w1", false), ("a friend's", 3.0, 4, false, true, false, "w2", false),
            })
            {
                var s = new Session();
                // Another lancer a little beside it, whose pillar met that wizard on both screens while this one came up, and was over.
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    double late = side == s.Host ? 0.033 : 0;
                    side.Add(Strike(49.934 + late, 3.9, 4, by, "UsePhantomLancers"));
                    side.Add(New(50.016 + late, "hit", "w0", "5", "0", by));
                    side.Add(Strike(50.032 + late, 3.9, 4, by, "UsePhantomLancers"));
                }
                s.Guest.Add(Strike(50, 3, 4, by, "UsePhantomLancers"));
                s.Guest.Add(Beat(50.099, 3));
                if (guestMet) s.Guest.Add(New(50.099, "hit", "w0", "5", "0", by));
                s.Guest.Add(Strike(50.099, 3, 4, by, "UsePhantomLancers"));
                if (hostsBlows > 0) s.Host.Add(Strike(50.033, hostsX, 4, by, "UsePhantomLancers"));
                for (int i = 0; i < hostsBlows; i++) s.Host.Add(Beat(50.132 + i * 0.12, hostsX));
                if (hostsLast) { s.Host.Add(New(50.132, "hit", "w0", "5", "0", by)); s.Host.Add(Strike(50.132, 5.5, 4, by, "UsePhantomLancers")); }
                if (both)
                {
                    // Nothing was hit by this one, and it is the one that the hit could be taken for.
                    s.Guest.Add(Strike(49.99, 2, 4, by, "UsePhantomLancers"));
                    s.Guest.Add(Beat(50.098, 2));
                    s.Guest.Add(Strike(50.098, 2, 4, by, "UsePhantomLancers"));
                    s.Host.Add(Strike(50.023, 2, 4, by, "UsePhantomLancers"));
                    for (int i = 0; i < 4; i++) s.Host.Add(Beat(50.131 + i * 0.12, 2));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "atk");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }

            Ev Beat(double t, double at) => New(t, "snd", "9007", "ChaosStormEnd", Session.N(at), "4.00", "1", "0", "0", "-1.00", "1.00");
        }

        // versus-duel-4p 2026-12-27_12-11-53, 82.4 s: a swing, 55 ms of standing, the next cast. The copy began the swing 36 ms late, so 5 ms
        // before the next cast would have been left for standing.
        [Test]
        private static void ACopyALittleLateMayGoPastAShortStep()
        {
            foreach (var (what, lateMs, nextMs, clean) in new[]
            {
                ("as recorded", 36, 488, true), ("not late: it had 55 ms for it", 0, 502, false), ("it cut the swing short", 36, 450, false),
                ("it held the swing for too long", 20, 502, false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Idle"), (100, "WindSlashBasic"), (547, "Idle"), (602, "ShootFireArc"), (1200, "Idle"));
                Replace(s.Guest, "0", t, (0, "Idle"), (100 + lateMs, "WindSlashBasic"), (100 + nextMs, "ShootFireArc"), (1200, "Idle"));
                PassedOver(s, "wst", what, clean);
            }
        }

        // The message that named an enemy's short step was lost.
        [Test]
        private static void AnEnemysShortStepMayBeLost()
        {
            foreach (var (what, step, lasts, late, off, clean) in new[]
            {
                ("a short chase", "Chase", 80, 0.08, 0.0, true),
                ("a longer chase", "Chase", 130, 0.08, 0.0, false),
                ("the copy was not late", "Chase", 80, 0.0, 0.0, false),
                ("at another place afterwards", "Chase", 80, 0.08, 1.0, false),
                ("an attack is missing", "Attack", 80, 0.08, 0.0, false),
                ("a boss stands still", "Idle", 80, 0.08, 0.0, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(50, "esp", "900", "Ghoul", "1.00", "2.00"));
                    side.Add(New(50.01, "est", "900", "Idle"));
                    side.Add(New(52, "est", "900", "Surround"));
                    double lag = side == s.Host ? 0 : late;
                    side.Add(New(53 + lag, "est", "900", "Lunge"));
                    if (side == s.Host) side.Add(New(54, "est", "900", step));
                    side.Add(New(54 + lasts / 1000.0 + lag, "est", "900", "Recover"));
                    side.Add(New(56, "edie", "900"));
                    for (double t = 50.05; t < 56; t += 0.1)
                        side.Add(New(t, "ene", "900", Session.N(side == s.Guest && t > 54 && t < 55 ? 1 + off : 1), "2.00", "55", "Lunge"));
                }
                PassedOver(s, "est", what, clean);
            }
        }

        // rooms-lightning-2 2026-12-27_22-53-27, 85.7 s: the guest's card opened later, and the host's lancer had chased by then.
        [Test]
        private static void AStepFromBeforeTheGuestsCardOpenedMayBeMissing()
        {
            foreach (var (what, step, attacks, guestWakes, wakeRows, first, clean) in new[]
            {
                ("as recorded", "Chase", 51.38, 51.47, true, "Attack", true),
                ("nobody wrote down when it got up", "Chase", 51.38, 51.47, false, "Attack", false),
                ("it was up in time", "Chase", 51.38, 51.30, true, "Attack", false),
                ("it got up too late", "Chase", 51.38, 51.80, true, "Attack", false),
                ("an attack is missing", "Lunge", 51.38, 51.47, true, "Attack", false),
                ("it did something else first", "Chase", 51.38, 51.47, true, "Roam", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.Add(New(40, "wake", "900")); // the number was another enemy's on an earlier floor
                    side.Add(New(50, "esp", "900", "Lancer", "1.00", "2.00"));
                    side.Add(New(50.01, "est", "900", "Idle"));
                    if (host) side.Add(New(51.24, "est", "900", step));
                    if (wakeRows) side.Add(New(host ? 51.241 : guestWakes, "wake", "900"));
                    if (!host && first != "Attack") side.Add(New(guestWakes + 0.01, "est", "900", first));
                    side.Add(New(host ? attacks : Math.Max(attacks, guestWakes) + 0.08, "est", "900", "Attack"));
                    side.Add(New(56, "edie", "900"));
                    for (double t = 50.05; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "55", "Lunge"));
                }
                PassedOver(s, "est", what, clean);
            }
        }

        // The late rogue chased for 12 ms where the host's chased for 85, too late to be paired with it, and left out the step after it.
        [Test]
        private static void ALateCopyMayShowPartOfTheShortSteps()
        {
            foreach (var (what, shows, lastsMs, late, clean) in new[]
            {
                ("the first of two", "Chase", 12, 0.19, true),
                ("another one", "Roam", 12, 0.19, false),
                ("an attack", "Attack", 60, 0.19, false),
                ("it was not late before", "Chase", 12, 0.02, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    double lag = host ? 0 : late;
                    side.Add(New(50, "esp", "900", "Rogue", "1.00", "2.00"));
                    side.Add(New(50.01, "est", "900", "Idle"));
                    side.Add(New(53 + lag, "est", "900", "Lunge"));
                    double at = host ? 54 : 54.21;
                    side.Add(New(at, "est", "900", host ? "Chase" : shows));
                    if (host) side.Add(New(54.085, "est", "900", "Surround"));
                    side.Add(New(at + (host ? 95 : lastsMs) / 1000.0, "est", "900", "Recover"));
                    side.Add(New(56, "edie", "900"));
                    for (double t = 50.05; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "55", "Lunge"));
                }
                PassedOver(s, "est", what, clean);
            }
        }

        // Seen once: the own cast took 0.36 s, on the host 0.24 s. This line is slow (90 ms), so it takes more here.
        [Test]
        private static void LengthOfOwnCastsIsCompared()
        {
            Session With(int longer)
            {
                var s = new Session();
                foreach (var end in s.Guest.Where(e => e.Kind == "wst" && e.Key == "1" && e.F[0] == "Idle" && e.T > At(40)).Take(longer)) end.T += 220;
                return s;
            }
            var none = Compare(With(0));
            T.Check(none.Mismatches.Count == 0 && none.OwnCasts > 20 && none.OwnCastsOfOtherLength.Count == 0, $"as long: {none.OwnCastsOfOtherLength.Count} of {none.OwnCasts}");
            var one = Compare(With(1));
            T.Check(one.Mismatches.Count == 0 && one.OwnCastsOfOtherLength.Count == 1, $"one: {one.OwnCastsOfOtherLength.Count}");
            T.Check(one.OwnCastsOfOtherLength.All(c => c.Guest - c.Host is > 200 and < 240), "by how much");
            var many = Compare(With(8));
            T.Check(many.Mismatches.Count == 1 && many.Mismatches[0].Kind == "wst" && many.Mismatches[0].Text.StartsWith("8 of "),
                $"often: {string.Join(" | ", many.Mismatches.Select(m => m.Text))}");
        }

        // Issue 221: an own cast was once seen to last 0.36 s instead of 0.24 s. A sweep casts each arcana two or three times: one that is off
        // every time would be too few among a hundred others.
        [Test]
        private static void AnArcanaThatIsOffEveryTimeIsReported()
        {
            foreach (var (what, off, clean) in new[] { ("both casts of it", 2, false), ("one of the two", 1, true) })
            {
                var s = new Session { TripMs = 20 }; // both games on one computer
                for (int i = 0; i < 2; i++)
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        double at = 44.1 + 10 * i, length = side == s.Guest && i < off ? 0.36 : 0.24;
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(at - 0.6) && e.T < At(at + 1));
                        side.Add(New(at, "wst", "1", "UseRockThrow", "UseRockThrow"));
                        side.Add(New(at + length, "wst", "1", "Idle", "-"));
                    }
                var c = Compare(s);
                var said = c.Mismatches.Where(m => m.Text.StartsWith("every cast of UseRockThrow by the own wizard (2)")).ToList();
                T.Check(c.OwnCastsOfOtherLength.Count == off, $"{what}: {c.OwnCastsOfOtherLength.Count} off of {c.OwnCasts}");
                T.Check(said.Count == (clean ? 0 : 1) && (!clean || c.Mismatches.All(m => !m.Text.StartsWith("every cast"))),
                    $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // tap-edge 2026-12-29_11-56-16: the test ended casts on one screen, and the wizard stood there before the next one.
        [Test]
        private static void ACastThatTheTestEndedIsLeftOut()
        {
            foreach (bool onHost in new[] { false, true })
                foreach (var (what, slot, off, there, clean) in new[] { ("said", "1", -0.001, true, true), ("not said", "", 0.0, true, false), ("another wizard", "0", -0.001, true, false),
                    ("long before", "1", -0.1, true, false), ("only after it", "1", 0.05, true, false), ("said by the other screen", "1", -0.001, false, false) })
                {
                    var s = new Session { TripMs = 20 };
                    var (cuts, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    for (int i = 0; i < 2; i++)
                    {
                        double at = 44.1 + 10 * i;
                        foreach (var side in new[] { s.Host, s.Guest })
                        {
                            side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(at - 0.6) && e.T < At(at + 1.5));
                            side.Add(New(at, "wst", "1", "UseRockThrow", "UseRockThrow"));
                            side.Add(New(at + (side == cuts ? 0.1 : 0.45), "wst", "1", "Idle", "-"));
                        }
                        if (slot != "") (there ? cuts : other).Add(New(at + 0.1 + off, "apart", "end", slot, "1"));
                    }
                    foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                    var c = Compare(s);
                    T.Check(c.OwnCastsOfOtherLength.Count == (clean ? 0 : 2), $"{what}, {(onHost ? "host" : "guest")}: {c.OwnCastsOfOtherLength.Count} off of {c.OwnCasts}");
                }
        }

        // The same, and the next cast follows at once: on the other screen it follows the first one directly.
        [Test]
        private static void StandingThatTheTestBeganIsLeftOut()
        {
            foreach (bool onHost in new[] { false, true })
                foreach (var (what, slot, clean) in new[] { ("said", "1", true), ("not said", "", false), ("another wizard", "0", false) })
                {
                    var s = new Session { TripMs = 20 };
                    var cuts = onHost ? s.Host : s.Guest;
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(43.5) && e.T < At(45.6));
                        side.Add(New(44.1, "wst", "1", "ShootFireball", "ShootFireball"));
                        if (side == cuts) side.Add(New(44.6, "wst", "1", "Idle", "-"));
                        side.Add(New(44.69, "wst", "1", "UseRockThrow", "UseRockThrow"));
                        side.Add(New(45.1, "wst", "1", "Idle", "-"));
                    }
                    if (slot != "") cuts.Add(New(44.599, "apart", "end", slot, "1"));
                    cuts.ByTime();
                    var told = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
                    T.Check(told.Count == 0 == clean, $"{what}, {(onHost ? "host" : "guest")}: {string.Join(" | ", told.Select(m => (m.T - At(0)) + " " + m.Text))}");
                }
        }

        // fall-cast 2026-12-28_19-12-50: a fall cut each volley after 0.15 s on the host, and 0.2 s later on the guest, whose wizard falls with the host's
        // word. Later than the word needs is a fault, and so is a volley that goes on for longer and ends by itself.
        [Test]
        private static void ACastThatIsCutEndsWithTheHostsWord()
        {
            foreach (var (what, cut, later, clean) in new[] { ("falls with the word", "Fall", 0.2, true), ("struck with the word", "Hurt", 0.2, true),
                ("falls much later", "Fall", 0.5, false), ("ends by itself, as late", "Idle", 0.2, false) })
            {
                var s = new Session { TripMs = 200 };
                for (int i = 0; i < 2; i++)
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        bool own = side == s.Guest;
                        double at = 44.1 + 10 * i;
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(at - 0.6) && e.T < At(at + 1.5));
                        side.Add(New(own ? at - 0.11 : at, "wst", "1", "ShootFireArc", "ShootFireArc"));
                        side.Add(New(at + 0.15 + (own ? later : 0), "wst", "1", cut, "-"));
                        if (cut != "Idle") side.Add(New(at + 1.2, "wst", "1", "Idle", "-"));
                    }
                var c = Compare(s);
                T.Check(c.OwnCastsOfOtherLength.Count == (clean ? 0 : 2), $"{what}: {c.OwnCastsOfOtherLength.Count} off of {c.OwnCasts}");
                T.Check(c.Mismatches.Any(m => m.Text.StartsWith("every cast of ShootFireArc")) == !clean, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        private static void Shift(Ev position, double by) =>
            position.F[1] = Session.N(double.Parse(position.F[1], System.Globalization.CultureInfo.InvariantCulture) + by);

        private static void PassedOver(Session s, string kind, string what, bool clean)
        {
            var c = Compare(s);
            T.Check(clean ? c.Mismatches.Count == 0 : c.Mismatches.Any(m => m.Kind == kind), $"{what}: {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            T.Check(c.StepsPassedOver.Count == (clean ? 1 : 0), $"{what}: {c.StepsPassedOver.Count} steps counted");
        }

        // spells-chaos 2026-12-27_17-09-53, 23.7 s: a knight at the edge of its distance, over before it could be sent twice.
        [Test]
        private static void AnEnemyMayFlickerBetweenTwoSendings()
        {
            foreach (var (what, state, stepMs, clean) in new[]
                { ("as recorded", "Surround", 10, true), ("for longer, a warning", "Surround", 25, true), ("between other states", "Lunge", 10, false) })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = new Session();
                    var list = onHost ? s.Host : s.Guest;
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
                    for (int i = 0; i < 4; i++)
                    {
                        list.Add(New(38 + 2 * i * stepMs / 1000.0, "est", "3", state));
                        list.Add(New(38 + (2 * i + 1) * stepMs / 1000.0, "est", "3", "Chase"));
                    }
                    var found = Compare(s).Mismatches;
                    T.Check(clean && onHost ? found.Count == 0 : found.Count == 1 && found[0].Text.Contains("flickered"),
                        $"{what}, on the {(onHost ? "host" : "guest")}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // helpers 2026-12-27_19-17-52, 128.0 s: a knight for which Chase finds no way and GoBack a target, 32 changes in 0.28 s.
        [Test]
        private static void AnEnemyTornBetweenChaseAndGoBackIsOnlyAWarning()
        {
            // The host's enemy is in Chase from 37 s on, changes from 38 s on and is in "after" from then on. The guest is in "shows"
            // from 38.06 s on (neither: from just before the burst) and in "ends" 40 ms after the host.
            foreach (var (what, state, stepMs, changes, after, shows, ends, clean) in new[]
            {
                ("as recorded", "GoBack", 10, 28, "Chase", "GoBack", "Chase", true),
                ("each just short enough", "GoBack", 49, 8, "Chase", "GoBack", "Chase", true),
                ("0.5 s in all", "GoBack", 25, 21, "GoBack", "GoBack", "GoBack", true),
                ("1.9 s in all", "GoBack", 17, 111, "GoBack", "GoBack", "GoBack", true), // 5.1 s in moments-random-fight 2026-12-29_07-06-55, 291.5 s
                ("1.9 s, the guest shows neither", "GoBack", 17, 111, "GoBack", "Attack", "GoBack", false),
                ("another state in turn", "Lunge", 10, 28, "Chase", "Chase", "Chase", false),
                ("another state after it", "GoBack", 10, 28, "Attack", "GoBack", "Attack", true),
                ("the guest shows neither", "GoBack", 10, 28, "Chase", "Attack", "Chase", false),
                ("the guest ends in the other one", "GoBack", 10, 28, "Chase", "GoBack", "GoBack", false),
                ("the guest does not end in what comes after", "GoBack", 10, 28, "Attack", "GoBack", "Chase", false),
            })
            {
                var c = Torn(stepMs, changes, state, after, shows, ends);
                Judge(c, clean, changes, what);
            }

            // States of 50 ms are not this fault. A guest may lack them for another reason up to one frame of the host longer, and not beyond.
            foreach (var (stepMs, missed) in new[] { (50, false), (70, true) })
            {
                var slow = Torn(stepMs, 8, "GoBack", "Chase", "GoBack", "Chase");
                T.Check(slow.Warnings.Count == 0 && slow.Mismatches.Any(m => m.Kind == "est") == missed,
                    $"{stepMs} ms each: {slow.Warnings.Count} warnings, {slow.Mismatches.Count} mismatches");
            }

            // Three changes are nothing: neither a mismatch nor worth a warning.
            var few = Torn(10, 3, "GoBack", "GoBack", "Chase", "GoBack");
            T.Check(few.Warnings.Count == 0 && few.Mismatches.Count == 0, $"three changes: {few.Warnings.Count} warnings, {few.Mismatches.FirstOrDefault()?.Text}");

            // Only on the host.
            var s = new Session();
            foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
            for (int i = 0; i < 28; i++) s.Guest.Add(New(38 + i * 0.01, "est", "3", i % 2 == 0 ? "GoBack" : "Chase"));
            Judge(Compare(s), false, 28, "on the guest");

            // Two of them with a slow frame between them are one; more than a second apart they are two.
            foreach (var (apart, warnings) in new[] { (0.9, 1), (1.1, 2) })
            {
                s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
                foreach (double from in new[] { 38, 38.28 + apart })
                    for (int i = 0; i < 28; i++) s.Host.Add(New(from + i * 0.01, "est", "3", i % 2 == 0 ? "GoBack" : "Chase"));
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 0 && c.Warnings.Count == warnings,
                    $"two, {apart} s apart: {c.Warnings.Count} warnings, {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }

            static Comparer Torn(int stepMs, int changes, string state, string after, string shows, string ends)
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
                for (int i = 0; i < changes; i++) s.Host.Add(New(38 + i * stepMs / 1000.0, "est", "3", i % 2 == 0 ? state : "Chase"));
                double over = 38 + changes * stepMs / 1000.0;
                if (after != (changes % 2 == 0 ? "Chase" : state)) s.Host.Add(New(over, "est", "3", after));
                if (shows != "Chase") s.Guest.Add(New(shows == "Attack" ? 37.97 : 38.06, "est", "3", shows));
                s.Guest.Add(New(over + 0.04, "est", "3", ends)); // again if it is the same: each is a state of its own for the host
                return Compare(s);
            }

            static void Judge(Comparer c, bool clean, int changes, string what)
            {
                bool warned = c.Warnings.Count == 1 && c.Warnings[0].Contains("enemy 3") && c.Warnings[0].Contains("between Chase and GoBack") && c.Warnings[0].Contains("38.0 s");
                T.Check(clean ? c.Mismatches.Count == 0 && warned : c.Warnings.Count == 0 && c.Mismatches.Any(m => m.Text.Contains("flickered")),
                    $"{what} ({changes}): {string.Join(" | ", c.Warnings)}; {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // crowd-cost 2027-01-02_02-28-05, 41.1 s: a rogue for which Chase finds no path goes back for a picture and on, twice, each time over within 50 ms.
        [Test]
        private static void ShortBurstsOfGoBackAreOneGlimpseEach()
        {
            var twice = new[] { 41.112, 41.361 };
            foreach (var (what, bursts, stepMs, other, settles, guest, clean) in new[]
            {
                ("as recorded", twice, 16, "GoBack", "Chase", "Chase", true),
                ("each over just within two sendings", twice, 33, "GoBack", "Chase", "Chase", true),
                ("longer than two sendings, each turn shorter", twice, 45, "GoBack", "Chase", "Chase", true),
                ("each turn longer than two sendings", new[] { 41.112 }, 130, "GoBack", "Chase", "Chase", false),
                ("four of them in a second", new[] { 41.112, 41.361, 41.6, 41.85 }, 16, "GoBack", "Chase", "Chase", true),
                ("another state in turn", twice, 16, "Lunge", "Chase", "Chase", false),
                ("the host's stays back, the guest's does not", twice, 16, "GoBack", "GoBack", "Chase", false),
                ("the guest's is in neither all the while", twice, 16, "GoBack", "Chase", "Idle", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(40, "est", "900", "Chase"));
                if (guest != "Chase") s.Guest.Add(New(40.5, "est", "900", guest));
                foreach (double from in bursts)
                {
                    for (int i = 0; i < 3; i++) s.Host.Add(New(from + i * stepMs / 1000.0, "est", "900", i % 2 == 0 ? other : "Chase"));
                    s.Host.Add(New(from + 3 * stepMs / 1000.0, "est", "900", "Chase"));
                    // The guest hears of a new number and enters the chase anew.
                    if (guest == "Chase") s.Guest.Add(New(from + 3 * stepMs / 1000.0 + 0.04, "est", "900", "Chase"));
                }
                if (settles != "Chase") s.Host.Add(New(42.5, "est", "900", settles));
                if (guest != "Chase") s.Guest.Add(New(43, "est", "900", "Chase"));
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 0 == clean, $"{what}: clean should be {clean}: {c.Mismatches.FirstOrDefault()?.Text}");
            }

            // 52.6 s there: a picture of Surround before it; and 118.3 s: three short ones and the one picture of Surround before the attack.
            foreach (var (what, host) in new[]
            {
                ("Surround before it", new[] { (41.0, "Surround"), (41.017, "Chase"), (41.033, "GoBack"), (41.049, "Chase"), (41.066, "GoBack"), (41.082, "Chase"),
                    (41.73, "Surround"), (41.746, "Chase"), (41.78, "Surround"), (41.796, "Attack") }),
                ("three and a Surround", new[] { (41.0, "GoBack"), (41.016, "Chase"), (41.431, "GoBack"), (41.447, "Chase"), (41.497, "GoBack"), (41.513, "Chase"),
                    (41.928, "Surround"), (41.944, "Attack") }),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(40, "est", "900", "Chase"));
                foreach (var (at, state) in host) s.Host.Add(New(at, "est", "900", state));
                s.Guest.Add(New(host[^1].Item1 + 0.05, "est", "900", "Attack"));
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 0, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }

            // On one guest alone it is the guest's own.
            var one = new Session();
            foreach (var side in new[] { one.Host, one.Guest }) side.Add(New(40, "est", "900", "Chase"));
            foreach (double from in twice)
                for (int i = 0; i < 4; i++) one.Guest.Add(New(from + i * 0.016, "est", "900", i % 2 == 0 ? "GoBack" : "Chase"));
            T.Check(Compare(one).Mismatches.Any(m => m.Text.Contains("guest flickered")), $"only on the guest: {Compare(one).Mismatches.FirstOrDefault()?.Text}");
        }

        // clear-view-4p 2027-01-02_04-07-12, 75.7 s: an archer goes back for 55 ms in the middle of its chase; no message has that, only the new chase, which the guest's enters anew.
        [Test]
        private static void ALoneGoBackThatNoMessageToldIsNoStepOutOfOrder()
        {
            foreach (var (what, back, ms, anew, clean) in new[]
            {
                ("as recorded", "GoBack", 55, 0.07, true), ("over within two sendings", "GoBack", 90, 0.07, true), ("long enough to be told", "GoBack", 150, 0.07, false), ("another state", "Lunge", 55, 0.07, false),
                ("the guest's anew long after it", "GoBack", 55, 0.4, false),
            })
            {
                var s = new Session();
                foreach (var (at, state) in new[] { (75.107, "Chase"), (75.174, "GoBack"), (75.207, "Chase"), (75.223, "GoBack"), (75.257, "Chase"), (75.378, "GoBack"), (75.411, "Chase") })
                    s.Host.Add(New(at, "est", "900", state));
                double on = 75.56 + ms / 1000.0;
                s.Host.Add(New(75.56, "est", "900", back));
                s.Host.Add(New(on, "est", "900", "Chase"));
                s.Host.Add(New(75.984, "est", "900", "Hurt"));
                foreach (var (at, state) in new[] { (75.173, "Chase"), (75.239, "GoBack"), (75.288, "GoBack"), (75.339, "Chase"), (75.455, "GoBack"), (75.487, "Chase") })
                    s.Guest.Add(New(at, "est", "900", state));
                s.Guest.Add(New(on + anew, "est", "900", "Chase"));
                s.Guest.Add(New(76.144, "est", "900", "Hurt"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "est").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // relic-kinds-2 2026-12-29_07-01-16, 166.0 s: in a long one the guest has to be in one of the two all the while, not only at some time.
        [Test]
        private static void OutOfTheTwoInTheMiddleOfALongOneIsWrong()
        {
            foreach (var (what, meanwhile, clean) in new[] { ("all the while", "Chase", true), ("out of it for 0.2 s", "Attack", false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
                for (int i = 0; i < 100; i++) s.Host.Add(New(38 + i * 0.017, "est", "3", i % 2 == 0 ? "GoBack" : "Chase"));
                s.Guest.Add(New(38.06, "est", "3", "GoBack"));
                s.Guest.Add(New(38.9, "est", "3", meanwhile));
                s.Guest.Add(New(39.1, "est", "3", "GoBack"));
                s.Guest.Add(New(39.74, "est", "3", "Chase"));
                T.Check(Compare(s).Mismatches.Count == 0 == clean, $"{what}: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // memory-floors 2026-12-29_22-47-12, 143.5 and 144.6 s: a knight went to and fro, was struck, and began again 0.9 s after the blow. Only a blow that both screens show parts the two.
        [Test]
        private static void ABlowPartsTwoOfThem()
        {
            foreach (var (what, between, guestShowsIt, guestStands, clean) in new[]
            {
                ("as recorded", "Hurt", true, "GoBack", true), ("the guest shows no blow", "Hurt", false, "GoBack", false), ("no blow, but another state that both show", "Idle", true, "GoBack", true), ("one that the guest lacks", "Idle", false, "GoBack", false),
                ("the guest shows neither of the two", "Hurt", true, "Attack", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Chase"));
                for (int i = 0; i < 6; i++) s.Host.Add(New(38 + i * 0.0165, "est", "3", i % 2 == 0 ? "GoBack" : "Chase"));
                s.Guest.Add(New(38.05, "est", "3", guestStands));
                s.Host.Add(New(38.099, "est", "3", between));
                if (guestShowsIt) s.Guest.Add(New(38.139, "est", "3", between));
                s.Host.Add(New(38.5, "est", "3", "GoBack"));
                s.Guest.Add(New(38.586, "est", "3", guestStands));
                for (int i = 0; i < 10; i++) s.Host.Add(New(39.034 + i * 0.0165, "est", "3", i % 2 == 0 ? "Chase" : "GoBack"));
                foreach (var (side, at) in new[] { (s.Host, 39.2), (s.Guest, 39.264) }) side.Add(New(at, "est", "3", "Hurt"));
                var c = Compare(s);
                T.Check(clean ? c.Mismatches.Count == 0 && c.Warnings.Count(w => w.Contains("between Chase and GoBack")) == 2 : c.Mismatches.Any(m => m.Text.Contains("flickered")),
                    $"{what}: {c.Warnings.Count} warnings, {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // playthrough-fire 2026-12-29_05-45-24, 496.1 s: a mage's Attack only looks whether it may strike, and sends it back to Chase. That of others is a blow.
        [Test]
        private static void AMageAtTheEdgeOfItsReachIsOnlyAWarning()
        {
            foreach (var (what, who, stepMs, changes, clean) in new[]
            {
                ("as recorded", "SkeletonMage (3)", 24, 7, true), ("a summoner", "Summoner", 28, 10, true), ("longer than ever seen", "SkeletonMage (3)", 34, 10, false),
                ("a knight", "Knight", 24, 7, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(36, "esp", "3", who, "1.00", "2.00"));
                    side.Add(New(37, "est", "3", "Chase"));
                }
                for (int i = 0; i < changes; i++) s.Host.Add(New(38 + i * stepMs / 1000.0, "est", "3", i % 2 == 0 ? "Attack" : "Chase"));
                double over = 38 + changes * stepMs / 1000.0;
                s.Host.Add(New(over, "est", "3", "NeutralMageAttack"));
                s.Guest.Add(New(over + 0.06, "est", "3", "NeutralMageAttack"));
                var c = Compare(s);
                T.Check(clean ? c.Mismatches.Count == 0 && c.Warnings.Count(w => w.Contains("between Chase and Attack")) == 1 : c.Mismatches.Any(m => m.Text.Contains("flickered")),
                    $"{what}: {c.Warnings.Count} warnings, {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // ground-aims 2026-12-29_20-21-48, 38.7 s: a mage that finds no other place is Idle for 1 ms, in no picture. With a picture of it, it is one state more.
        [Test]
        private static void AStateOfAnEnemyThatWasInNoPictureIsNoGlimpse()
        {
            foreach (var (idleMs, clean) in new[] { (1, true), (17, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "MageAttack"));
                int at = 38000;
                foreach (var (state, ms) in new[] { ("Reposition", 16), ("Idle", idleMs), ("Reposition", 15), ("Idle", 17), ("Attack", 0) })
                {
                    s.Host.Add(New(at / 1000.0, "est", "3", state));
                    at += ms;
                }
                s.Guest.Add(New(38.15, "est", "3", "Attack"));
                T.Check(Compare(s).Mismatches.Count == 0 == clean, $"Idle for {idleMs} ms: clean should be {clean}: {Compare(s).Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // playthrough 2026-12-29_05-40-33, 90.2 s: a rogue comes out of a stun, is on its way to strike and is hit again, 34 ms before its death.
        [Test]
        private static void ABlowThatTheGuestShowsCanEndAWay()
        {
            foreach (var (what, shows, clean) in new[] { ("as recorded", true, true), ("the guest never shows the blow", false, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37.6, "est", "3", "Hurt"));
                foreach (var (ms, state) in new[] { (0, "Chase"), (17, "Surround"), (33, "Attack"), (49, "Hurt"), (83, "Dead") }) s.Host.Add(New(38 + ms / 1000.0, "est", "3", state));
                s.Guest.Add(New(38.06, "est", "3", "Chase"));
                if (shows) s.Guest.Add(New(38.078, "est", "3", "Hurt"));
                s.Guest.Add(New(38.1, "est", "3", "Dead"));
                T.Check(!Compare(s).Mismatches.Any(m => m.Text.Contains("flickered")) == clean, $"{what}: clean should be {clean}");
            }
        }

        // enemies-super-2 2026-12-27_23-48-04, 133.2 s: a summoner with a wall behind it cannot flee and goes on to its next attack.
        [Test]
        private static void ASummonerThatCannotFleeDoesNotFlicker()
        {
            string[] real = { "Flee", "Idle", "Chase", "Attack" };
            foreach (var (what, steps, ms, guestAttacks, clean) in new[]
            {
                ("as recorded", real, 15, true, true), ("100 ms in all", real, 25, true, true), ("104 ms in all", real, 26, true, false),
                ("the guest does not show what comes after", real, 15, false, false),
                ("another order", new[] { "Flee", "Chase", "Idle", "Attack" }, 15, true, true),
                ("one of them twice", new[] { "Flee", "Idle", "Chase", "Idle", "Attack" }, 15, true, false),
                ("again from the beginning", new[] { "Flee", "Idle", "Flee", "Idle", "Chase", "Attack" }, 15, true, false),
                ("a blow on the way", new[] { "Flee", "Idle", "Hurt", "Attack" }, 15, true, false),
                ("other states", new[] { "GoBack", "Idle", "Reposition", "Surround" }, 15, true, true),
            })
            {
                var c = Way(steps, ms, guestAttacks, true);
                T.Check(clean ? c.Mismatches.Count == 0 : c.Mismatches.Count > 0, $"{what}: {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
            T.Check(Way(real, 15, true, false).Mismatches.Any(m => m.Text.Contains("flickered")), "on the guest only: not caught");

            static Comparer Way(string[] steps, int ms, bool otherAttacks, bool onHost)
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "SummonShootOrbs"));
                var (shows, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                for (int i = 0; i < steps.Length; i++) shows.Add(New(38 + i * ms / 1000.0, "est", "3", steps[i]));
                shows.Add(New(38 + steps.Length * ms / 1000.0, "est", "3", "NeutralMageAttack"));
                if (otherAttacks) other.Add(New(38.14, "est", "3", "NeutralMageAttack"));
                return Compare(s);
            }
        }

        // rooms-ice-1 2026-12-27_22-40-30, 175.5 and 176.1 s: a mage goes from Idle through Chase and GoBack to Idle, and again 0.6 s later.
        [Test]
        private static void SomeWaysForwardWithinASecondAreNoFlicker()
        {
            foreach (var (ways, clean) in new[] { (2, true), (3, true), (4, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Idle"));
                for (int i = 0; i < ways; i++)
                {
                    double at = 38 + i * 0.3;
                    s.Host.Add(New(at, "est", "3", "Chase"));
                    s.Host.Add(New(at + 0.009, "est", "3", "GoBack"));
                    s.Host.Add(New(at + 0.017, "est", "3", "Idle"));
                    s.Guest.Add(New(at + 0.09, "est", "3", "Idle"));
                }
                var c = Compare(s);
                T.Check(clean ? c.Mismatches.Count == 0 : c.Mismatches.Any(m => m.Text.Contains("flickered")), $"{ways}: {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // smooth 2026-12-28_00-02-09, 60.7 s: a knight between Chase and Surround eight times within 126 ms, then in Surround.
        [Test]
        private static void AnEnemyTornBetweenChaseAndSurroundIsOnlyAWarning()
        {
            foreach (var (what, stepMs, changes, shows, warnings, clean) in new[]
            {
                ("as recorded", 18, 7, "Surround", 1, true), ("over within two sendings", 14, 7, "Surround", 0, true),
                ("0.264 s in all", 24, 11, "Surround", 1, true), ("0.312 s in all", 24, 13, "Surround", 0, false),
                ("0.504 s in all, and the guest ends as the host", 24, 21, "Surround", 1, true), ("the guest stays in the other one", 18, 7, "Chase", 0, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Hurt"));
                for (int i = 0; i <= changes; i++) s.Host.Add(New(38 + i * stepMs / 1000.0, "est", "3", i % 2 == 0 ? "Chase" : "Surround"));
                s.Guest.Add(New(38.09, "est", "3", "Chase"));
                if (shows != "Chase") s.Guest.Add(New(38.2 + (stepMs * changes > 500 ? 0.35 : 0), "est", "3", shows));
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 0 == clean && c.Warnings.Count(w => w.Contains("between Chase and Surround")) == warnings,
                    $"{what}: {c.Warnings.Count} warnings, {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // versus-match-chaos 2027-01-01_05-29-39, 77.5 s: a ghoul between Chase and Surround for 80 ms, then its attack, which a blow cut after 40 ms.
        [Test]
        private static void ABlowCanCutTheAttackThatAShortToAndFroLedTo()
        {
            (int, string)[] seen = { (0, "Surround"), (20, "Chase"), (40, "Surround"), (83, "Attack"), (116, "Hurt") };
            foreach (var (what, states, hurt, clean) in new[]
            {
                ("as recorded, two blows at once", seen.Append((117, "Hurt")).ToArray(), true, true),
                ("one blow", seen, true, true),
                ("the guest shows no blow", seen, false, false),
                ("no blow: it chases again", new[] { (0, "Surround"), (20, "Chase"), (40, "Surround"), (80, "Attack"), (120, "Chase") }, false, false),
                ("longer than two sendings", new[] { (0, "Surround"), (40, "Chase"), (80, "Surround"), (120, "Attack"), (160, "Hurt") }, true, false),
                ("another state in between", new[] { (0, "Surround"), (20, "Idle"), (40, "Surround"), (80, "Attack"), (120, "Hurt") }, true, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) { side.Add(New(37, "est", "3", "Hurt")); side.Add(New(37.5, "est", "3", "Chase")); }
                foreach (var (ms, state) in states) s.Host.Add(New(38 + ms / 1000.0, "est", "3", state));
                s.Guest.Add(New(38.10, "est", "3", "Surround"));
                s.Guest.Add(New(38.12, "est", "3", hurt ? "Hurt" : "Chase"));
                var c = Compare(s);
                // Without the blow on the guest it is that one which is told.
                T.Check(clean ? c.Mismatches.Count == 0 : c.Mismatches.Any(m => m.Text.Contains(hurt || states != seen ? "flickered" : "entered Hurt, guest never did")), $"{what}: {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // versus-match-chaos 2026-12-28_09-12-47, 42.7 s: the burst ended in Chase, and 0.2 s later the host's ghoul went into Surround and the guest's after it.
        [Test]
        private static void AfterSuchABurstTheGuestMayGoOnWithTheHost()
        {
            foreach (var (what, during, goesOn, clean) in new[] { ("as recorded", "Chase", true, true), ("in the other one all the time", "Surround", true, false), ("the host's did not go on", "Chase", false, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Hurt"));
                foreach (var (ms, state) in new[] { (0, "Surround"), (18, "Chase"), (67, "Surround"), (84, "Chase"), (117, "Surround"), (166, "Chase") })
                    s.Host.Add(New(38 + ms / 1000.0, "est", "3", state));
                if (goesOn) s.Host.Add(New(38.365, "est", "3", "Surround"));
                s.Guest.Add(New(38.086, "est", "3", during));
                if (during != "Surround") s.Guest.Add(New(38.45, "est", "3", "Surround"));
                T.Check(Compare(s).Mismatches.Exists(m => m.Kind == "est") != clean, $"{what}: clean should be {clean}");
            }
        }

        // versus-match-chaos 2027-01-02_05-46-41, 172.6 s: the burst ended in a Chase of 55 ms, which the guest showed 7 ms after the host's had gone on. Times of client2, after the clocks were laid together.
        [Test]
        private static void TheLastOfSuchABurstMayBeShorterThanItsWay()
        {
            foreach (var (what, shown, next, chase, goesOn, clean) in new[]
            {
                ("as recorded", "Chase", "Surround", 172.734, 172.787, true), ("it never showed that Chase of 55 ms", "Surround", "Surround", 172.734, 172.787, true),
                ("it went on to something else", "Chase", "GoBack", 172.734, 172.787, false), ("long after the host's", "Chase", "Surround", 173.4, 173.45, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) { side.Add(New(165, "est", "3", "Hurt")); side.Add(New(166, "est", "3", "Chase")); }
                foreach (var (at, state) in new[] { (172.537, "Surround"), (172.547, "Chase"), (172.580, "Surround"), (172.589, "Chase"), (172.617, "Surround"), (172.635, "Chase"), (172.655, "Surround"),
                    (172.672, "Chase"), (172.727, "Surround"), (172.787, "Attack"), (173.555, "Surround") })
                    s.Host.Add(New(at, "est", "3", state));
                foreach (var (at, state) in new[] { (172.611, "Chase"), (172.676, "Surround"), (chase, shown), (goesOn, next), (goesOn + 0.058, "Attack"), (173.62, "Surround") })
                    s.Guest.Add(New(at, "est", "3", state));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                var found = c.Mismatches.Where(m => m.Kind == "est").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        [Test]
        private static void TwoBurstsOfSurroundWithinASecondAreTheHostsToo()
        {
            foreach (var (apart, clean) in new[] { (1.2, true), (0.5, true) }) // the second was told until 2027-01-02: the guest shows a part of both, in order (ToAndFroTests)
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Hurt"));
                foreach (double from in new[] { 38, 38.126 + apart })
                {
                    for (int i = 0; i < 8; i++) s.Host.Add(New(from + i * 0.018, "est", "3", i % 2 == 0 ? "Chase" : "Surround"));
                    s.Guest.Add(New(from + 0.09, "est", "3", "Chase"));
                    s.Guest.Add(New(from + 0.2, "est", "3", "Surround"));
                }
                T.Check(Compare(s).Mismatches.Count == 0 == clean, $"{apart} s apart: clean should be {clean}");
            }
        }

        // smooth 2026-12-28_00-49-45, 53.1 and 77.1 s: a ghoul between the two for 131 ms after a stun, which ended later than that on the guest.
        [Test]
        private static void ABurstMayBeOverBeforeTheGuestHasIt()
        {
            foreach (var (what, meanwhile, late, shows, clean) in new[]
            {
                ("as recorded", "Hurt", 0.019, "Surround", true), ("as recorded, the second", "Hurt", 0.066, "Surround", true),
                ("just in time", "Hurt", 0.49, "Surround", true), ("too late", "Hurt", 0.51, "Surround", false),
                ("in another state meanwhile", "Attack", 0.019, "Surround", false), ("then in the other one", "Hurt", 0.019, "Chase", false),
                ("then in neither", "Hurt", 0.019, "Attack", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(37, "est", "3", "Hurt"));
                if (meanwhile != "Hurt") s.Guest.Add(New(37.9, "est", "3", meanwhile));
                for (int i = 0; i <= 11; i++) s.Host.Add(New(38 + i * 0.012, "est", "3", i % 2 == 0 ? "Chase" : "Surround"));
                s.Guest.Add(New(38.132 + late, "est", "3", shows));
                var c = Compare(s);
                T.Check(!c.Mismatches.Any(m => m.Text.Contains("flickered")) == clean && (c.Mismatches.Count == 0) == clean
                        && c.Warnings.Count(w => w.Contains("between Chase and Surround 11 times")) == (clean ? 1 : 0),
                    $"{what}: {c.Warnings.Count} warnings, {c.Mismatches.Count} mismatches: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // enemies-super-2 2026-12-27_23-48-04, 110.0 s: the guest's game got no time from the computer for 1077 ms. The three hits of that time came
        // in the frame after it, with the right numbers; its wizard's stun was over later, and an enemy that had teleported still stood where it was.
        [Test]
        private static void WhatALongFrameHeldBackComesAfterIt()
        {
            // Also those that the one line for the long frame stands for.
            static IEnumerable<Mismatch> Judged(Session s) => Compare(s) is var c ? c.Mismatches.Concat(c.InHoles) : throw new Exception();
            // the frame, in whose recording, how long after its end the guest shows it, the last number there (0: none)
            foreach (var (what, frame, inGuest, after, last, clean) in new[]
            {
                ("as recorded", 1077, true, 0.01, 10, true), ("no long frame", 0, true, 0.01, 10, false),
                ("the host's frame", 1077, false, 0.01, 10, false), ("too late after it", 1077, true, 0.7, 10, false),
                ("another number", 1077, true, 0.01, 11, false), ("one is missing", 1077, true, 0.01, 0, false),
            })
            {
                var s = new Session();
                foreach (double at in new[] { 52.18, 52.31, 52.35 }) s.Host.Add(New(at, "dmg", "w1", "10", "0", "x"));
                foreach (int n in new[] { 10, 10, last }.Where(n => n > 0)) s.Guest.Add(New(53.08 + after, "dmg", "w1", n.ToString(), "0", "x"));
                if (frame > 0) (inGuest ? s.Guest : s.Host).Add(New(53.08, "feel", "-", "hitchMs", frame.ToString()));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "dmg").ToList();
                T.Check(found.Count == 0 == clean, $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }

            // moments-3 2026-12-29_12-29-25, 299.8 s: the host showed it just before that frame began, and the news was on the way.
            foreach (var (what, beforeMs, frame, number, clean) in new[]
            {
                ("as recorded", 29, 1508, 12, true), ("long before it", 150, 1508, 12, false), ("no long frame", 29, 0, 12, false),
                ("another number", 29, 1508, 13, false), ("never", 29, 1508, 0, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(53.08 - 1.508 - beforeMs / 1000.0, "dmg", "w1", "12", "0", "x"));
                if (number > 0) s.Guest.Add(New(53.06, "dmg", "w1", number.ToString(), "0", "x"));
                if (frame > 0) s.Guest.Add(New(53.08, "feel", "-", "hitchMs", frame.ToString()));
                T.Check(!Compare(s).Mismatches.Any(m => m.Kind == "dmg") == clean, $"news on the way, {what}: clean should be {clean}");
            }

            foreach (var (what, frame, stun, hostLate, clean) in new[]
            {
                ("as recorded", 1077, 53.09, false, true), ("no long frame", 0, 53.09, false, false), ("too late after it", 1077, 53.7, false, false),
                ("never", 1077, 0.0, false, false), ("the host stood still and is late", 1077, 53.09, true, true)
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50, "wst", "7", "Idle", "-"));
                var (early, late) = hostLate ? (s.Guest, s.Host) : (s.Host, s.Guest);
                early.Add(New(52.31, "wst", "7", "Hurt", "-"));
                early.Add(New(52.56, "wst", "7", "Idle", "-"));
                if (stun > 0)
                {
                    late.Add(New(stun, "wst", "7", "Hurt", "-"));
                    late.Add(New(stun + 0.1, "wst", "7", "Idle", "-"));
                }
                if (frame > 0) late.Add(New(53.08, "feel", "-", "hitchMs", frame.ToString()));
                var found = Judged(s).Where(m => m.Kind == "wst").ToList();
                T.Check(found.Count == 0 == clean, $"stun, {what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }

            // The host's enemy teleports 8 units at 52.58 s; the guest's stands at its old place until then.
            foreach (var (what, frame, until, clean) in new[]
                { ("as recorded", 1077, 53.16, true), ("no long frame", 0, 53.16, false), ("too long after it", 1077, 53.5, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50, "esp", "900", "SuperMage", "1.00", "2.00"));
                for (int i = 1; i <= 50; i++)
                {
                    double at = 50 + i * 0.1;
                    s.Host.Add(New(at, "ene", "900", at < 52.58 ? "1.00" : "9.00", "2.00", "900", "Chase"));
                    if (frame == 0 || at <= 52 || at > 53.1) s.Guest.Add(New(at + 0.02, "ene", "900", at + 0.02 <= until ? "1.00" : "9.00", "2.00", "900", "Chase"));
                }
                if (frame > 0) s.Guest.Add(New(53.08, "feel", "-", "hitchMs", frame.ToString()));
                var found = Judged(s).Where(m => m.Kind == "ene").ToList();
                T.Check(found.Count == 0 == clean, $"place, {what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // landing-press-versus 2026-12-28_16-24-16, 48.5 s: 1.2 units beside the host's.
        [Test]
        private static void ThePortalOfAnArcanaStandsOnTheSameSpot()
        {
            foreach (var (what, scene, x, sound, onHost, clean) in new[]
            {
                ("the same spot", "PvPArena", "24.00", true, true, true), ("beside it", "PvPArena", "25.16", true, true, false),
                ("under one that a wizard put down", "PvPArena", "24.00", true, false, false), ("another portal", "PvPArena", "25.16", false, true, true),
                ("not in the arena", "Ice", "25.16", true, true, true),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Last(e => e.Kind == "scene" && e.T <= At(48)).F = new[] { scene };
                    // Another one, so that the kind itself is no difference.
                    side.Add(New(48.4, "cos", "5", "SpawnPortal", "37.60", "-19.20"));
                    side.Add(New(48.5, "snd", "6", "DropSpell", "0.00", "0.00", "0", "0", "0"));
                }
                if (onHost) s.Host.Add(New(48.5, "cos", "6", "SpawnPortal", "24.00", "-14.50"));
                if (!sound) s.Guest.RemoveAll(r => r.Kind == "snd" && r.F[0] == "DropSpell");
                s.Guest.Add(New(48.5, "cos", "6", "SpawnPortal", x, "-14.50"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check(found.Count == 0 == clean, $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // moments-random-versus 2026-12-30_11-42-09, 45.7 s.
        [Test]
        private static void AScytheRingsOnWhereTheHostsWasStopped()
        {
            foreach (var (what, sound, cast, struckAt, ringsAt, slow, crackles, clean) in new[]
            {
                ("as recorded", "ChaosLightningCrackle", "UseChaosScytheBasic", 48.501, 48.58, false, 1, true), ("struck later", "ChaosLightningCrackle", "UseChaosScytheBasic", 48.56, 48.58, false, 1, false),
                ("not struck", "ChaosLightningCrackle", "UseChaosScytheBasic", 0.0, 48.58, false, 1, false), ("in slow motion", "ChaosLightningCrackle", "UseChaosScytheBasic", 48.501, 49.18, true, 1, true),
                ("as late without it", "ChaosLightningCrackle", "UseChaosScytheBasic", 48.501, 49.18, false, 1, false),
                ("another sound", "ChaosWarble", "UseChaosScytheBasic", 48.501, 48.58, false, 1, false), ("another arcana", "ChaosLightningCrackle", "UseChaosLunge", 48.501, 48.58, false, 1, false),
                ("one crackle more", "ChaosLightningCrackle", "UseChaosScytheBasic", 48.501, 48.58, false, 2, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48.0, "wst", "1", cast, cast));
                    if (slow) side.Add(New(48.54, "slow", "-", "1"));
                    side.Add(New(48.5, "atk", "9001", "w1", cast, "25.47", "-29.44"));
                }
                if (struckAt > 0) s.Host.Add(New(struckAt, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(48.517, "wst", "1", "Hurt", "-"));
                for (int i = 0; i < crackles; i++) s.Guest.Add(New(ringsAt + 0.04 * i, "snd", (9001 + i).ToString(), sound, "25.45", "-29.30", "1", "0", "0"));
                s.Host.ByTime();
                s.Guest.ByTime();
                int found = Compare(s).Mismatches.Count(m => m.Text.Contains("sound " + sound));
                T.Check(found == 0 == clean, $"{what}: {found} mismatches");
            }
        }

        // moments-random-versus 2026-12-30_11-42-09, 32.1 s.
        [Test]
        private static void IceBeginsAPictureAnewThatHadHardlyBegun()
        {
            foreach (var (what, slowAt, ice, hostsIce, clip, clean) in new[]
            {
                ("as recorded", 45.0, true, true, "HurtDown", true), ("slow only after the blow", 45.1, true, true, "HurtDown", false), ("never slow", 0.0, true, true, "HurtDown", false),
                ("the host's did not freeze", 45.0, true, false, "HurtDown", false), ("no ice", 45.0, false, false, "HurtDown", false), ("another picture", 45.0, true, true, "ForehandUp", false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.T >= At(44) && e.T <= At(48) && (e.Kind == "pic" && e.Key == "w1" || e.Kind == "wst" && e.Key == "1"));
                    screen.Add(New(45.014, "wst", "1", "Hurt", "-"));
                    if (screen == s.Guest ? ice : hostsIce) screen.Add(New(45.364, "wst", "1", "Frozen", "-"));
                }
                if (slowAt > 0) s.Host.Add(New(slowAt, "slow", "-", "1"));
                s.Host.Add(New(46.5, "pic", "w1", clip, "0.00", "0.45", "116", "1486"));
                s.Guest.Add(New(45.366, "pic", "w1", clip, "0.00", "0.08", "36", "352"));
                s.Guest.Add(New(46.5, "pic", "w1", clip, "0.00", "0.38", "94", "1134"));
                s.Host.ByTime();
                s.Guest.ByTime();
                int found = ComparePictures(s, r => r.JudgeAgain = true).Mismatches.Count(m => m.Text.Contains("began again on the guest"));
                T.Check(found == 0 == clean, $"{what}: {found}");
            }
        }

        // moments-random-versus 2026-12-30_11-42-09, 22.4 s: the host's arcana sounded 18 ms before its portal stood, in one long frame.
        [Test]
        private static void TheHostsPortalMayComeLateInItsFrame()
        {
            foreach (var (what, x, early, clean) in new[] { ("as recorded", "36.00", 0.018, true), ("beside it", "33.00", 0.018, false), ("long after", "36.00", 0.3, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Last(e => e.Kind == "scene" && e.T <= At(48)).F = new[] { "PvPArena" };
                    side.Add(New(48.5 - (side == s.Host ? early : 0), "snd", "6", "DropSpell", "0.00", "0.00", "0", "0", "0"));
                    string place = side == s.Host ? x : "36.00";
                    side.Add(New(48.5, "snd", "7", "Teleport", place, "-28.50", "1", "0", "0"));
                    side.Add(New(48.5, "cos", "6", "SpawnPortal", place, "-28.50"));
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check(found.Count == (clean ? 0 : 1), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // playthrough-air 2026-12-29_21-23-36, 1162.9 s: he fell at -0.04, 149.95 and got up at 0, 147. On the guest both portals were in the middle.
        [Test]
        private static void TheLastBossLeavesFromWhereHeFell()
        {
            foreach (var (what, scene, x, y, clean) in new[]
            {
                ("where he fell", "FinalBossLevel", "-9.90", "146.90", true), ("in the middle", "FinalBossLevel", "0.00", "147.00", false),
                ("another room", "IceBossLevel", "0.00", "147.00", true), ("none at all: the rule of all effects", "FinalBossLevel", "", "", true),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Last(e => e.Kind == "scene" && e.T <= At(48)).F = new[] { scene };
                    side.Add(New(48.4, "ene", "900", "-9.91", "146.93", "1", "Dead", "0"));
                    side.Add(New(48.5, "ene", "900", "0.00", "147.00", "1", "Intro", "0"));
                }
                s.Host.Add(New(48.45, "cos", "5", "SpawnPortal", "-9.91", "146.93"));
                if (x != "") s.Guest.Add(New(48.45, "cos", "5", "SpawnPortal", x, y));
                int found = Compare(s).Mismatches.Count(m => m.Text.Contains("the last boss left"));
                T.Check(found == (clean ? 0 : 1), $"{what}: {found} mismatches");
            }
        }

        // The recorder leaves out a portal's picture beside another one of a moment ago and writes "hid" with its place.
        [Test]
        private static void APortalJustAfterAnotherIsToldByWhatTheRecorderLeftOut()
        {
            foreach (var (what, x, guests, clean) in new[]
            {
                ("the same spot", "36.00", "cos", true), ("another spot", "35.00", "cos", false), ("none there", "", "cos", false),
                ("left out on both", "36.00", "hid", true), ("the guest's left out one elsewhere", "35.00", "hid", false), ("the guest's left out one, none on the host", "", "hid", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Last(e => e.Kind == "scene" && e.T <= At(48)).F = new[] { "PvPArena" };
                    side.Add(New(48.4, "cos", "5", "SpawnPortal", "37.00", "-16.50"));
                    side.Add(New(48.484, "snd", "6", "DropSpell", "0.00", "0.00", "0", "0", "0"));
                }
                s.Guest.Add(New(48.484, guests, guests == "hid" ? "-" : "6", "SpawnPortal", "36.00", "-16.50"));
                if (x != "") s.Host.Add(New(48.484, "hid", "-", "SpawnPortal", x, "-16.50"));
                var found = Compare(s).Mismatches.Where(m => m.Text.Contains("portal")).ToList();
                T.Check(found.Count == (clean ? 0 : 1), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-versus-chaos-guest 2027-01-01_22-59-14, 55.7 s: the sound of the guest's own Chaos Lunge signature, in the frame of the arena's arcana, was taken for a portal.
        [Test]
        private static void ASoundOfTeleportingIsNoPortal()
        {
            foreach (var (what, guests, lunge, hostsLunge, clean) in new[]
            {
                ("as recorded", "18.00", "23.25", 0.033, true), ("the arena's portal elsewhere on the guest", "12.00", "23.25", 0.033, false),
                ("the arena's portal missing on the guest", "", "23.25", 0.033, false), ("the arena's portal missing, the lunge at its spot", "", "18.00", 0.033, false),
                ("the lunge's sound elsewhere on the host", "18.00", "20.00", 0.033, true),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Last(e => e.Kind == "scene" && e.T <= At(48)).F = new[] { "PvPArena" };
                    // Another one, so that the kind itself is no difference.
                    side.Add(New(48.2, "cos", "5", "SpawnPortal", "37.00", "-19.00"));
                    side.Add(New(48.5, "snd", "7", "DropSpell", "0.00", "0.00", "0", "0", "0", "-1.00", "1.00"));
                    string place = side == s.Host ? "18.00" : guests;
                    if (place == "") continue;
                    side.Add(New(48.5, "snd", "8", "Teleport", place, "-16.50", "1", "0", "0", "-1.00", "1.00"));
                    side.Add(New(48.5, "cos", "6", "SpawnPortal", place, "-16.50"));
                }
                s.Guest.Add(New(48.498, "snd", "6", "Teleport", lunge, "-22.00", "1", "0", "0", "-1.00", "1.04"));
                s.Host.Add(New(48.5 + hostsLunge, "snd", "6", "Teleport", "23.25", "-22.00", "1", "0", "0", "-1.00", "0.98"));
                s.Host.ByTime();
                s.Guest.ByTime();
                // One that is missing altogether is told by the rule of all effects as well.
                var found = Compare(s).Mismatches.Where(m => m.Kind == "cos").ToList();
                T.Check(found.Count == 0 == clean && (guests == "" || found.Count == (clean ? 0 : 1)), $"{what}: {found.Count} mismatches: {string.Join(" / ", found.Select(m => m.Text))}");
                T.Check(found.All(m => !m.Text.Contains("23.25")), $"{what}: the lunge was taken for a portal");
            }
        }

        // spells-chaos 2026-12-27_17-09-53, 96.2 s: four lunges touch a knight in one frame, and its marks are numbered in another order.
        [Test]
        private static void EffectsOfOneFrameMayHaveAnotherOrder()
        {
            foreach (var (what, levels, apart, clean) in new[]
            {
                ("another order", new[] { 2, 4, 4, 4 }, 0.0, true), ("another level", new[] { 2, 4, 4, 2 }, 0.0, false),
                ("one is missing", new[] { 2, 4, 4 }, 0.0, false), ("one after the other", new[] { 2, 4, 4, 4 }, 0.05, false),
                ("one look of the recorder", new[] { 2, 4, 4, 4 }, 0.001, true), ("one look, another level", new[] { 2, 4, 4, 2 }, 0.001, false),
            })
            {
                var s = new Session();
                int[] host = { 4, 4, 2, 4 };
                for (int i = 0; i < 4; i++) s.Host.Add(New(38 + i * apart, "num", "e3", $"sts.ChaosLungeDotEffect.{5 + i}", Session.N(host[i])));
                for (int i = 0; i < levels.Length; i++) s.Guest.Add(New(38.05 + i * apart, "num", "e3", $"sts.ChaosLungeDotEffect.{5 + i}", Session.N(levels[i])));
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Count > 0 && found.All(m => m.Kind == "num"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-chaos 2026-12-29_02-06-53, 187.9 s: a mark on another enemy had been taken back, so the guest's numbers were two higher, and the order of one frame differed.
        [Test]
        private static void MarksAreNotKnownByTheirNumbers()
        {
            foreach (string body in new[] { "e3", "w1" })
                foreach (var (what, levels, after, clean) in new[]
                {
                    ("as recorded", new[] { 4, 4, 2 }, 4, true), ("another level", new[] { 4, 4, 4 }, 4, false), ("one is missing", new[] { 4, 4 }, 4, false),
                    ("one too many", new[] { 4, 4, 2, 4 }, 4, false), ("the last is another one", new[] { 4, 4, 2 }, 2, false), ("the last is missing", new[] { 4, 4, 2 }, 0, false),
                })
                {
                    var s = new Session();
                    void Marks(List<Ev> side, double at, int first, params int[] marks)
                    {
                        for (int i = 0; i < marks.Length; i++) side.Add(New(at, "num", body, $"sts.ChaosLungeDotEffect.{first + i}", Session.N(marks[i])));
                    }
                    Marks(s.Host, 38, 18, 4, 4, 2);
                    Marks(s.Host, 38.3, 21, 4);
                    Marks(s.Guest, 38.05, 20, levels);
                    if (after > 0) Marks(s.Guest, 38.35, 20 + levels.Length, after);
                    var found = Compare(s).Mismatches;
                    T.Check(clean ? found.Count == 0 : found.Count > 0 && found.All(m => m.Kind == "num"), $"{body}, {what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // spells-chaos 2026-12-29_02-44-11, 197.4 s: a knight that stood on the one it hunted stepped over it and back, and each turn began its picture anew.
        [Test]
        private static void APictureThatBeginsAnewAsTheBodyTurnsToAndFro()
        {
            const string InALongFrame = "it had walked on before, but the guest stood still until then", AfterALongFrame = "it had walked on before, and the guest had stood still before it", OnceMore = "the guest turned once more after its long frame";
            foreach (var (what, cameTo, turns, runs, onGuest, clean) in new[]
                { ("as recorded", 0.02, true, false, true, true), ("it walked on after 0.5 s", 0.65, true, false, true, true), ("the guest drew it a frame later", 0.86, true, false, true, true), ("it had walked on before", 1.18, true, false, true, false), ("it ran elsewhere meanwhile", 0.02, true, true, true, false), ("the host's went on", 1.31, true, false, true, false), ("the host's looked one way", 0.02, false, false, true, false), ("again on the host only", 0.02, true, false, false, false),
                  // moments-random 2026-12-30_20-39-04, 63.6 s: a frame of the guest that had begun in time, of 116 ms there. The turn was in the picture after it, 23 ms later.
                  (InALongFrame, 1.18, true, false, true, true), (AfterALongFrame, 1.18, true, false, true, false), (OnceMore, 1.18, true, false, true, false) })
            {
                var s = new Session(0);
                foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
                {
                    Walk(list);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    list.Add(New(43, "est", "3", "Chase"));
                    int n = 0;
                    foreach (var e in list.Where(e => e.Kind == "ene" && e.Key == "3").ToList()) e.F = new[] { runs ? Session.N(30 + 6 * (e.T - At(44)) / 1000.0) : "30.00", "0.00", e.F[2], "Chase", turns && n++ % 2 == 0 ? "1" : "3", "RunRight" };
                    if (guest == onGuest) // once alone is for TurnedOnce
                        foreach (double end in new[] { 44.4, 44.45, 44.5 }) list.Add(New(end, "pic", "e3", "RunRight", "0.00", "0.04", "33", "50", "1.00", "750"));
                    list.Add(New(45, "pic", "e3", "RunRight", "0.00", Session.N(guest == onGuest ? 0.6 : cameTo), guest == onGuest ? "483" : "983", guest == onGuest ? "500" : "1000", "0.48", "750"));
                    list.ByTime();
                }
                if (what == InALongFrame) s.Guest.Add(New(44.478, "feel", "-", "hitchMs", "400.00"));
                if (what == AfterALongFrame) s.Guest.Add(New(44.3, "feel", "-", "hitchMs", "190.00"));
                if (what == OnceMore) s.Guest.Add(New(44.46, "feel", "-", "hitchMs", "350.00"));
                s.Guest.ByTime();
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "TurnedToAndFro") == (clean || what == OnceMore), $"{what}: {rows.Count} rows, {string.Join(" | ", c.Mismatches.Select(m => m.Text))}; {string.Join(" | ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // spells-earth+fps120 2026-12-31_22-51-41, 205.0 s: a knight slid to its place for the first 0.2 s of its walk, 0.42 in all, and then turned there in nearly every frame.
        [Test]
        private static void AKnightThatSlidToItsPlaceAndThenTurnedToAndFroThere()
        {
            foreach (var (what, slides, until, turnsUntil, cameTo, onGuest, clean) in new[]
                { ("as recorded", 0.42, 44.2, 99.0, 0.02, true, true), ("it stood there all along", 0.0, 44.2, 99.0, 0.02, true, true),
                  ("it still slid as its picture began again", 1.3, 44.7, 99.0, 0.02, true, false), ("it went on all the while", 6.0, 45.0, 99.0, 0.02, true, false),
                  ("it no longer turned", 0.42, 44.2, 44.05, 0.02, true, false), ("the host's picture had truly gone on", 0.42, 44.2, 99.0, 1.18, true, false),
                  ("on the host only", 0.42, 44.2, 99.0, 0.02, false, false) })
            {
                var s = new Session(0);
                foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
                {
                    Walk(list);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    list.Add(New(43, "est", "3", "Chase"));
                    int n = 0;
                    foreach (var e in list.Where(e => e.Kind == "ene" && e.Key == "3").ToList())
                    {
                        double part = Math.Max(0, Math.Min(1, (At(until) - e.T) / (double)(At(until) - At(44))));
                        e.F = new[] { "30.00", Session.N(slides * part), e.F[2], "Chase", e.T <= At(turnsUntil) && n++ % 2 == 0 ? "1" : "3", "RunRight" };
                    }
                    if (guest == onGuest)
                        foreach (double end in new[] { 44.4, 44.45, 44.5 }) list.Add(New(end, "pic", "e3", "RunRight", "0.00", "0.04", "33", "50", "1.00", "750"));
                    list.Add(New(45, "pic", "e3", "RunRight", "0.00", Session.N(guest == onGuest ? 0.6 : cameTo), guest == onGuest ? "483" : "983", guest == onGuest ? "500" : "1000", "0.48", "750"));
                    list.ByTime();
                }
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "TurnedToAndFro") == clean, $"{what}: {rows.Count} rows, {string.Join(" | ", c.Mismatches.Select(m => m.Text))}; {string.Join(" | ", c.Excused.Select(e => e.Rule))}");
            }
        }

        // spells-chaos 2027-01-01_10-36-43, 196.3 and 197.7 s: turned in every picture on the host, and the guest heard the same side many times on end. Here for longer than either limit.
        [Test]
        private static void AKnightWhoseTurnsAreHeardFromOneSideOnly()
        {
            foreach (var (what, left, lasts, slides, clean) in new[]
                { ("as recorded, for longer", "0.50", 0.05, 0.1, true), ("the host's looked one way", "0.00", 0.05, 0.1, false), ("each run of the host's lasted", "0.50", 0.2, 0.1, false),
                  ("the host's went somewhere", "0.50", 0.05, 2.0, false) })
            {
                var s = new Session(0);
                foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
                {
                    Walk(list);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    list.Add(New(43, "est", "3", "Chase"));
                    foreach (var e in list.Where(e => e.Kind == "ene" && e.Key == "3").ToList())
                        e.F = new[] { "30.00", Session.N(slides * Math.Max(0, Math.Min(1, (e.T - At(44)) / (double)(At(45) - At(44))))), e.F[2], "Chase", "3", "RunRight" };
                    if (guest) list.Add(New(45, "pic", "e3", "RunRight", "0.00", "2.67", "1983", "2000", "1.00", "750"));
                    else
                    {
                        list.Add(New(44.4, "pic", "e3", "RunRight", "0.00", "1.87", "1383", "1400", "1.00", "750"));
                        for (double t = 44.4 + lasts; t < 45.01; t += lasts) list.Add(New(t, "pic", "e3", "RunRight", "0.00", Session.N((lasts - 0.017) / 0.75), ((int)(lasts * 1000) - 17).ToString(), ((int)(lasts * 1000)).ToString(), left, "750"));
                    }
                    for (double t = 45.05; t < 45.3; t += 0.05) list.Add(New(t, "pic", "e3", "RunRight", "0.00", "0.04", "33", "50", "0.50", "750"));
                    list.ByTime();
                }
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again on the host") || m.Text.Contains("another side")).ToList();
                T.Check((rows.Count == 0) == clean, $"{what}: {rows.Count} rows, {string.Join(" | ", c.Mismatches.Select(m => m.Text))}; {string.Join(" | ", c.Excused.Select(e => e.Rule))}");
            }
        }

        // spells-water 2026-12-29_04-10-02, 136.3 s: at the end of its room a knight turned back and hunted again in every frame of the host.
        [Test]
        private static void APictureThatBeginsAnewWithEachStateOfTheHosts()
        {
            foreach (var (what, everySec, until, other, sooner, clean) in new[]
                { ("as recorded", 0.017, 44.5, "GoBack", 0.0, true), ("the host's changed seldom", 0.2, 44.5, "GoBack", 0.0, false), ("it was over long before", 0.017, 44.0, "GoBack", 0.0, false), ("it was hurt in between", 0.017, 44.5, "Hurt", 0.0, false),
                  // moments-random 2026-12-29_16-50-47, 246.8 s: the picture before had only two drawings, and this one's state came a frame after that began.
                  ("two drawings before it", 0.017, 44.5, "GoBack", 0.027, true), ("two drawings, and over long before", 0.017, 44.0, "GoBack", 0.027, false) })
            {
                var s = new Session(0);
                foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
                {
                    Walk(list);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    list.Add(New(43, "est", "3", "Chase"));
                    int n = 0;
                    if (!guest) for (double t = 43.5; t < until; t += everySec) list.Add(New(t, "est", "3", n++ % 2 == 0 ? other : "Chase"));
                    if (guest) // once alone is for TurnedOnce
                        foreach (double end in new[] { 44.4, 44.46 - sooner, 44.52 - sooner })
                        {
                            list.Add(New(end, "pic", "e3", "RunRight", "0.00", "0.04", "33", end < 44.42 ? "900" : end < 44.45 ? "33" : "60", "0.00", "750"));
                            list.Add(New(end - 0.015, "est", "3", "Chase")); // the picture comes in the next frame
                        }
                    list.Add(New(45.5, "pic", "e3", "RunRight", "0.00", guest ? "1.28" : "2.00", guest ? "963" : "1983", guest ? "980" : "2000", "0.00", "750"));
                    list.ByTime();
                }
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                int rows = c.Mismatches.Count(m => m.Text.Contains("began again"));
                T.Check((rows == 0) == clean && c.Excused.Any(e => e.Rule == "BeganAnewWithEachState") == clean, $"{what}: {rows} rows, {string.Join(" | ", c.Mismatches.Select(m => m.Text))}; {string.Join(" | ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // spells-chaos 2026-12-29_02-06-53, 188.2 s: in slow motion a flinch had come one drawing far when the next blow began it anew.
        [Test]
        private static void APictureThatBeginsAnewAtItsFirstDrawing()
        {
            foreach (var (what, played, again, clean) in new[] { ("as recorded", 8, true, true), ("it had come further", 60, true, false), ("the host's had no second blow", 8, false, false) })
            {
                var s = new Session(0);
                foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
                {
                    Walk(list);
                    list.RemoveAll(e => e.Kind is "est" or "pic" && e.Key is "3" or "e3");
                    list.Add(New(44, "est", "3", "Hurt"));
                    if (guest || again) list.Add(New(44.38, "est", "3", "Hurt"));
                    if (guest) list.Add(New(44.4, "pic", "e3", "Hurt", "0.00", Session.N(played / 250.0), played.ToString(), "380", "1.00", "250"));
                    list.Add(New(45, "pic", "e3", "Hurt", "0.00", "1.40", "350", guest ? "600" : "980", "1.00", "250"));
                    list.ByTime();
                }
                var c = ComparePictures(s, r => r.JudgeAgain = true);
                var rows = c.Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check((rows.Count == 0) == clean && c.Excused.Any(e => e.Rule == "BeganAnewAtItsFirstDrawing") == clean, $"{what}: {rows.Count} rows, {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // moments-3 2026-12-28_13-36-38, 94.8 and 106.5 s: two marks that were taken back, and the numbers of all after them.
        [Test]
        private static void MarksThatWereTakenBackDoNotShiftTheOthers()
        {
            foreach (var (what, lasts, level, clean) in new[] { ("taken back", 0.27, 2, true), ("another level after it", 0.27, 1, false), ("they stayed", 3, 2, false) })
            {
                var s = new Session();
                void Marks(List<Ev> side, double at, double sec, int first, params int[] levels)
                {
                    for (int i = 0; i < levels.Length; i++)
                    {
                        side.Add(New(at, "num", "e3", $"sts.ChaosLungeDotEffect.{first + i}", Session.N(levels[i])));
                        side.Add(New(at + sec, "num", "e3", $"sts.ChaosLungeDotEffect.{first + i}", "0"));
                    }
                }
                Marks(s.Guest, 36, lasts, 5, 4, 4);
                Marks(s.Host, 38, 3, 5, 2, 4, 4);
                Marks(s.Guest, 38.05, 3, 7, level, 4, 4);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    var sorted = side.OrderBy(e => e.T).ToList();
                    side.Clear();
                    side.AddRange(sorted);
                }
                var found = Compare(s).Mismatches;
                T.Check(found.Count == 0 == clean, $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // Host: swing, sound after 200 ms, struck in the next frame. The copy's began later, and the same blow ends it before its sound. The blow says that the host's
        // had sounded, so the copy sounds then: one that does not is a fault (spells-chaos 2026-12-28_07-10-15, 20.1 and 22.8 s; last-shots 07-54-50, 266.9 s).
        [Test]
        private static void ASwingStruckOutJustAfterItsSoundIsHeardOnTheGuestToo()
        {
            foreach (bool heard in new[] { true, false })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.Add(Heard(30, "KnightAttack", "3.00"));
                    side.Add(New(host ? 49.8 : 49.876, "est", "900", "Attack"));
                    side.Add(New(49.7, "ene", "900", "3.00", "4.00", "50", "Attack", "3", "AttackRight"));
                    side.Add(New(host ? 50.016 : 50.046, "est", "900", "Hurt"));
                }
                s.Host.Add(Heard(50, "KnightAttack", "3.00"));
                if (heard) s.Guest.Add(Heard(50.046, "KnightAttack", "3.00"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var found = Compare(s).Mismatches.FindAll(m => m.Kind == "snd");
                T.Check(found.Count == 0 == heard, $"heard {heard}: {found.FirstOrDefault()?.Text}");
            }
        }

        // Ghouls that went nearly straight up looked away for a frame, twice in a second (versus-match-chaos 2026-12-28_07-10-44, 65.6 s).
        [Test]
        private static void AnEnemyThatTurnsAwayAndBackAtOnceBeginsItsWalkAnew()
        {
            foreach (var (what, awayMs, flag, state, onHost, clean) in new[]
            {
                ("away and back", 33, "0.00", "", true, true), ("within a frame", 300, "1.00", "", true, true), ("it looked away for long", 200, "0.00", "", true, false),
                ("a new state began it", 33, "0.00", "Chase", true, false), ("the guest's flickers", 33, "0.00", "", false, false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.RemoveAll(e => e.Key == "e900");
                    list.Add(New(44, "est", "900", "Chase"));
                    list.Add(New(44, "ene", "900", "3.00", "4.00", "50", "Chase", "3", "RunRight"));
                }
                var (one, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                one.Add(Picture(45, 700, "1.00"));
                one.Add(Picture(45.7, awayMs, flag));
                one.Add(Picture(45.7 + awayMs / 1000.0, 1300 - awayMs, "1.00"));
                other.Add(Picture(45, 2000, "1.00"));
                if (state != "") one.Add(New(45.7, "est", "900", state));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var rows = ComparePictures(s).Mismatches.Where(m => m.Text.Contains("began again")).ToList();
                T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}, {rows.Count} rows");

                Ev Picture(double from, int ms, string side) =>
                    New(from + ms / 1000.0, "pic", "e900", "RunRight", "0.00", Session.N(ms / 667.0), ms.ToString(), ms.ToString(), side);
            }
        }

        // Nobody has a wizard that was taken away. What it was like says nothing until the next one is there, and then that one is judged.
        [Test]
        private static void WhatAWizardIsLikeCountsFromWhenItIsHere()
        {
            foreach (var (what, gone, value, clean) in new[]
            {
                ("the new one is the same", true, "4.00", true), ("the new one is different", true, "5.00", false),
                ("the new one has none", true, "", false), ("it was here all the time", false, "4.00", false),
            })
            {
                var s = new Session();
                s.Host.Add(New(12, "num", "w0", "s.Dash.cooldown", "4.00"));
                s.Host.Add(New(12, "sign", "w0", "Size", "1.00"));
                if (value != "") s.Guest.Add(New(53.2, "num", "w0", "s.Dash.cooldown", value));
                s.Guest.Add(New(gone ? 53.2 : 12, "sign", "w0", "Size", "1.00"));
                if (gone) foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > At(42) && e.T < At(53));
                var found = Compare(s, from: At(46)).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Count > 0 && found.All(m => m.Kind == "num"), $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // What one sees on a body: there on both, gone on both. A picture that comes for less than the limit is not judged.
        [Test]
        private static void SignsComeAndGoOnBothScreens()
        {
            foreach (string key in new[] { "w0", "w1", "e3" })
                foreach (var (what, on, off, clean) in new[]
                {
                    ("a little later", 38.3, 42.3, true), ("never", 0.0, 0.0, false), ("too late", 40.5, 42.3, false), ("it stays", 38.3, 0.0, false),
                })
                {
                    var s = new Session();
                    s.Host.Add(New(38, "sign", key, "Charged", "1"));
                    s.Host.Add(New(42, "sign", key, "Charged", "0"));
                    if (on > 0) s.Guest.Add(New(on, "sign", key, "Charged", "1"));
                    if (off > 0) s.Guest.Add(New(off, "sign", key, "Charged", "0"));
                    var found = Compare(s).Mismatches;
                    T.Check(clean ? found.Count == 0 : found.Count > 0 && found.All(m => m.Kind == "sign"), $"{key}, {what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
            var own = new Session();
            own.Guest.Add(New(38, "sign", "e3", "Outline", "1"));
            T.Check(Compare(own).Mismatches.Any(m => m.Kind == "sign"), "a sign that only the guest shows: not caught");
        }

        // A warning tells a player where not to stand: the same one on both, at the same place and in time.
        [Test]
        private static void WarningsAreTheSameOnBothScreens()
        {
            foreach (var (what, t, x, clean) in new[]
            {
                ("the same", 40.3, "200.50", true), ("elsewhere", 40.3, "204.00", false), ("too late", 41.5, "200.00", false), ("never", 0.0, "", false),
            })
            {
                var s = new Session();
                s.Host.Add(New(40, "warn", "1", "-", "CastingCircle", "200.00", "200.00"));
                if (t > 0) s.Guest.Add(New(t, "warn", "1", "-", "CastingCircle", x, "200.00"));
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Count > 0 && found.All(m => m.Kind == "warn" && m.Text.Contains("warning CastingCircle")),
                    $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
            var only = new Session();
            only.Guest.Add(New(40, "warn", "1", "-", "AimLine", "200.00", "200.00"));
            T.Check(Compare(only).Mismatches.Any(m => m.Kind == "warn"), "a warning of nothing on the guest: not caught");
        }

        // Blow after blow, and between them the wizard stands and runs for a moment. The copy is about 100 ms late, so
        // its run is nearer to the host's next one. Without one of the blows or with a run too long it is caught.
        [Test]
        private static void AFlurryOfBlowsIsPairedAsAWhole()
        {
            foreach (string fault in new[] { "", "blow", "run" })
            {
                var s = new Session { SlowerMs = 40 };
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Hurt"), (0, "Hurt"), (94, "Idle"), (102, "Run"), (128, "Hurt"), (205, "Idle"), (213, "Run"), (255, "Hurt"),
                    (328, "Idle"), (336, "Run"), (361, "Hurt"), (361, "Hurt"), (487, "Hurt"), (614, "Hurt"), (689, "Idle"), (697, "Run"), (738, "Hurt"),
                    (813, "Idle"), (821, "Run"), (863, "Hurt"), (939, "Idle"), (948, "Run"));
                var copy = new List<(int At, string State)> { (106, "Hurt"), (106, "Hurt"), (198, "Idle"), (207, "Run"), (216, "Hurt"), (298, "Idle"), (306, "Run"), (382, "Hurt"),
                    (448, "Hurt"), (448, "Hurt"), (557, "Hurt"), (670, "Idle"), (678, "Run"), (695, "Hurt"), (777, "Idle"), (786, "Run"), (796, "Hurt"),
                    (878, "Idle"), (887, "Run"), (966, "Hurt"), (1050, "Idle"), (1058, "Run") };
                if (fault == "blow") copy.RemoveAll(c => c.At is 557 or 695);
                if (fault == "run") copy.RemoveAll(c => c.At is 382 or 448 or 557);
                Replace(s.Guest, "0", t, copy.ToArray());
                var found = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
                T.Check(found.Count == 0 == (fault == ""), $"fault '{fault}': {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // Two blows at once on both screens: neither lacks one, so the later blows are not taken for them, and the
        // short standing that the late copy cannot show is seen for what it is.
        [Test]
        private static void BlowsThatBothShowAreNotSpare()
        {
            foreach (bool missing in new[] { false, true })
            {
                var s = new Session { SlowerMs = 40 };
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Hurt"), (0, "Hurt"), (129, "Hurt"), (205, "Idle"), (255, "Hurt"), (328, "Idle"), (336, "Run"), (379, "Hurt"), (505, "Hurt"), (589, "Run"));
                if (missing) Replace(s.Guest, "0", t, (104, "Hurt"), (104, "Hurt"), (228, "Hurt"), (589, "Run"));
                else Replace(s.Guest, "0", t, (104, "Hurt"), (104, "Hurt"), (228, "Hurt"), (303, "Hurt"), (384, "Idle"), (392, "Run"), (472, "Hurt"), (611, "Hurt"), (703, "Run"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
                T.Check(found.Count > 0 == missing, missing ? "missing blows were not caught" : $"false alarm: {found.FirstOrDefault()?.Text}");
            }
        }

        // Three blows in a row, the second shown late after a long frame: no time was left for the steps before the third. They are
        // left out, and the third blow is not taken for a missing one because a later Run fits as well.
        [Test]
        private static void ABlowIsPairedWithItsOwnAndNotAStepWithALaterOne()
        {
            foreach (var (what, third, clean) in new[] { ("all blows shown", true, true), ("the third is missing", false, false) })
            {
                var s = new Session { SlowerMs = 0 };
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Hurt"), (115, "Hurt"), (378, "Idle"), (387, "Run"), (445, "Hurt"), (710, "Idle"), (718, "Run"), (1200, "Idle"));
                var shown = new List<(int, string)> { (37, "Hurt"), (230, "Hurt"), (486, "Hurt"), (756, "Idle"), (765, "Run"), (1240, "Idle") };
                if (!third) shown.RemoveAt(2);
                Replace(s.Guest, "0", t, shown.ToArray());
                s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 230).MinBy(e => e.T)!.F = new[] { "frameMs", "61.00" };
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}");
            }
        }

        // Six blows, two of them right after another one, then an attack and the next blow. The guest shows four.
        [Test]
        private static void AfterMergedBlowsTheRestStillFits()
        {
            foreach (var (what, gap, attacks, clean) in new[] { ("merged", 30, true, true), ("not close together", 90, true, false), ("no attack", 30, false, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Hurt"), (gap, "Hurt"), (150, "Hurt"), (150 + gap, "Hurt"), (300, "Hurt"), (450, "Hurt"), (560, "Slash"), (640, "Hurt"), (1200, "Idle"));
                var shown = new List<(int, string)> { (20, "Hurt"), (170, "Hurt"), (320, "Hurt"), (470, "Hurt"), (580, "Slash"), (660, "Hurt"), (1220, "Idle") };
                if (!attacks) shown.RemoveAll(x => x.Item2 == "Slash");
                Replace(s.Guest, "0", t, shown.ToArray());
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}");
            }
        }

        // Enemy states are sent every 50 ms: of blows closer together the guest shows one, and a chase that short not at all.
        // The blows before and after it are then one series there (spells-fire, 2026-12-27, a knight at 41 s).
        [Test]
        private static void BlowsOnBothSidesOfAStepThatTheGuestPassedOver()
        {
            foreach (var (what, lost, clean) in new[] { ("merged", new int[0], true), ("more blows before the step are missing than were close together", new[] { 592, 704 }, false), ("one after it is missing", new[] { 982 }, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    side.Add(New(50.01, "est", "900", "Surround"));
                    var states = side == s.Host
                        ? new[] { (0, "Hurt"), (125, "Hurt"), (167, "Hurt"), (184, "Hurt"), (269, "Hurt"), (295, "Hurt"), (428, "Hurt"), (564, "Hurt"), (644, "Hurt"), (846, "Chase"), (895, "Hurt"), (954, "Hurt"), (1218, "Chase") }
                        : new[] { (9, "Hurt"), (177, "Hurt"), (224, "Hurt"), (335, "Hurt"), (486, "Hurt"), (592, "Hurt"), (704, "Hurt"), (923, "Hurt"), (982, "Hurt"), (1282, "Chase") };
                    foreach (var (at, state) in states)
                        if (side == s.Host || !lost.Contains(at)) side.Add(New(54 + at / 1000.0, "est", "900", state));
                    side.Add(New(58, "edie", "900"));
                    for (double t = 50.05; t < 58; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "55", "Hurt"));
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "est").ToList();
                T.Check(found.Count == 0 == clean, $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // boss-sync-last1 2026-12-27_17-33-07, an orb at 8.3 s: struck again and again, two blows in 16 ms each time, which the guest
        // shows as one. The guest came back late, and the blows before that are none of those that it may lack.
        [Test]
        private static void BlowsBeforeTheGuestHadACopyAreNoneThatItLacks()
        {
            foreach (var (allThere, clean) in new[] { (true, true), (false, false) })
            {
                var s = new Session();
                var ofHost = new[] { 0, 427, 1650, 1667, 3251, 5251, 5267, 6648, 6665, 8280, 8296 };
                var ofGuest = new[] { 1085, 1731, 1756, 3327, 5342, 6752, 8383 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(side == s.Host ? 50 : 51.085, "esp", "900", "LaserOrb", "1.00", "2.00"));
                    foreach (int at in side == s.Host ? ofHost : ofGuest)
                        if (side == s.Host || allThere || at is not (5342 or 6752)) side.Add(New(50 + at / 1000.0, "est", "900", "Chase")); // it was "Idle"; standing anew needs no partner any more (StandsAnew)
                    foreach (double t in new[] { 59.9, 61.0 }) side.Add(New(t, "est", "900", t < 60 ? "Attack" : "Idle"));
                    side.Add(New(62, "edie", "900"));
                    for (double t = side == s.Host ? 50.05 : 51.15; t < 62; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "55", "Idle"));
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "est" && m.T > At(52)).ToList(); // the start is another matter
                T.Check(clean == (found.Count == 0), $"clean should be {clean}: {found.FirstOrDefault()?.Text}");
            }
        }

        // spells-earth 2026-12-27_17-08-48, a knight at 309.8 s: the host's walked for 50 ms between two blows, and the guest
        // never heard of it. The guest's step 162 ms before is the one before that, late, and not a sign that it did hear.
        // One that lasted 120 ms is missed all the same.
        [Test]
        private static void AStepThatWasNeverSentIsNotTakenForItsNeighbour()
        {
            foreach (var (lasted, clean) in new[] { (50, true), (120, false) })
            {
                var s = new Session();
                var ofHost = new[] { (0, "Hurt"), (198, "Chase"), (240, "Hurt"), (436, "Chase"), (436 + lasted, "Hurt"), (900, "Chase") };
                var ofGuest = new[] { (43, "Hurt"), (274, "Chase"), (274, "Hurt"), (451 + lasted, "Hurt"), (960, "Chase") };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    side.Add(New(50.01, "est", "900", "Surround"));
                    foreach (var (at, state) in side == s.Host ? ofHost : ofGuest) side.Add(New(54 + at / 1000.0, "est", "900", state));
                    side.Add(New(58, "edie", "900"));
                    for (double t = 50.05; t < 58; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "55", "Hurt"));
                }
                T.Check(clean != Compare(s).Mismatches.Any(m => m.Kind == "est"), $"{lasted} ms: clean should be {clean}");
            }
        }

        // The own wizard: Idle and Run after a stun, and Idle again just before the next blow, which the host's
        // wizard met while it still ran.
        [Test]
        private static void TheOwnWizardMayStandStillJustBeforeABlow()
        {
            foreach (var (what, slot, hit, clean) in new[] { ("own", "1", 280, true), ("another's", "0", 280, false), ("own, long before the blow", "1", 480, false) })
            {
                var s = new Session { SlowerMs = 0 };
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                Replace(s.Host, slot, t, (0, "Hurt"), (120, "Idle"), (128, "Run"), (hit - 30, "Hurt"), (900, "Idle"));
                Replace(s.Guest, slot, t, (0, "Hurt"), (140, "Idle"), (148, "Run"), (212, "Idle"), (hit, "Hurt"), (920, "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}");
            }
        }

        // A long frame on the host makes the pause before a new round longer, and two blows on an enemy go out as one.
        [Test]
        private static void TheHostsLongFramesCount()
        {
            foreach (var (frame, clean) in new[] { ("75.00", true), ("9.00", false) })
            {
                var s = InTheArena();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Slash"), (300, "Paused"), (420, "Idle"), (900, "Run"));
                Replace(s.Guest, "0", t, (0, "Slash"), (450, "Idle"), (900, "Run"));
                foreach (var side in new[] { s.Host, s.Guest })
                    side.AddRange(new[] { (-500, "40"), (440, "100") }.Select(x => new Ev { T = t + x.Item1, Kind = "hp", Key = "w0", F = new[] { x.Item2 } }));
                s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= t + 300).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"paused, frame {frame}: clean should be {clean}");

                s = new Session();
                var hurt = Find(s.Host, "est", "2", 44, "Attack");
                long at = hurt.T + 100;
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (int ms in side == s.Host ? new[] { 0, 70 } : new[] { 40 })
                        side.Add(new Ev { T = at + ms, Kind = "est", Key = "2", F = new[] { "Hurt" } });
                s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= at).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"two blows, frame {frame}: clean should be {clean}");
            }
        }

        // An enemy's attack at a place on each screen. Nobody stands near 200, 200.
        private static Ev Strike(double t, double x, double y, string owner = "-", string name = "FlameMageFirePillar") =>
            New(t, "atk", "0", owner, name, Session.N(x), Session.N(y));

        [Test]
        private static void MisplacedAttack()
        {
            foreach (var (off, clean) in new[] { (0.0, true), (1.4, true), (1.7, false), (6.0, false) })
                foreach (string owner in new[] { "-", "e3", "w0" })
                {
                    var s = new Session();
                    s.Host.Add(Strike(50, 200, 200, owner));
                    s.Guest.Add(Strike(50.1, 200, 200 + off, owner));
                    var found = Compare(s).Mismatches;
                    T.Check(clean ? found.Count == 0 : found.Count == 1 && found[0].Kind == "atk",
                        $"{off} units off, owner {owner}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                }
        }

        // fault-lossy-5 11-06-03, 61.7 s: a wizard ran past an archer at close range. "way" in degrees.
        private static Ev Shot(double t, double way, string owner = "e3") =>
            New(t, "atk", "0", owner, "ThunderArcherShockArrow", "200.00", "200.00",
                Session.N(Math.Cos(way * Math.PI / 180)), Session.N(Math.Sin(way * Math.PI / 180)));

        [Test]
        private static void AnArrowFliesTheHostsWay()
        {
            foreach (var (host, guest, clean) in new[] { (0.0, 0.0, true), (90, 78, true), (-175, 175, true), (90, 70, false), (-170, 170, false), (0, 180, false) })
            {
                var s = new Session();
                s.Host.Add(Shot(50, host));
                s.Guest.Add(Shot(50.12, guest));
                var found = Compare(s).Mismatches;
                T.Check(clean ? found.Count == 0 : found.Count == 1 && found[0].Kind == "atk" && found[0].Text.Contains("another way"),
                    $"{host} and {guest} degrees: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // A player steps aside from the line, so an arrow beside it is a fault even where both screens show the same.
        [Test]
        private static void AnArrowFliesWhereItsLinePointed()
        {
            T.WithItselfDone = MostWithItself; // it is said of each game alone
            Ev WithLine(double t, double line)
            {
                var shot = Shot(t, 0);
                return New(t, "atk", "0", shot.F.Concat(new[] { Session.N(Math.Cos(line * Math.PI / 180)), Session.N(Math.Sin(line * Math.PI / 180)) }).ToArray());
            }
            foreach (var (host, guest, wrong) in new[] { (0.0, 0.0, 0), (10, -10, 0), (0, 40, 1), (40, 0, 1), (40, 40, 2) })
            {
                var s = new Session();
                s.Host.Add(WithLine(50, host));
                s.Guest.Add(WithLine(50.12, guest));
                var found = Compare(s).Mismatches;
                T.Check(found.Count == wrong && found.All(m => m.Kind == "atk" && m.Text.Contains("off the line")),
                    $"lines {host} and {guest} degrees off: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        [Test]
        private static void EachArrowIsComparedWithItsOwnArcher()
        {
            var s = new Session();
            foreach (var (owner, host, guest) in new[] { ("e2", 0, 90), ("e3", 90, 0) })
            {
                s.Host.Add(Shot(50, host, owner));
                s.Guest.Add(Shot(50.1, guest, owner));
            }
            T.Check(Compare(s).Mismatches.Count(m => m.Kind == "atk") == 2, "two archers that swapped their ways");
        }

        [Test]
        private static void AWayThatIsNoNumberIsRefused()
        {
            var s = new Session();
            s.Host.Add(New(50, "atk", "0", "e3", "ThunderArcherShockArrow", "200.00", "200.00", "x", "0.00"));
            bool refused = false;
            try { Compare(s); }
            catch (BadInputException) { refused = true; }
            T.Check(refused, "a way that is no number was taken");
        }

        [Test]
        private static void AttackMayBeOffAsFarAsItsTargetIs()
        {
            // Wizard 0 walks past at up to 14 units a second; its copy on the guest is 150 ms behind.
            foreach (var (extra, clean) in new[] { (0.0, true), (0.5, true), (3.5, false), (5.0, false), (-5.0, false) })
            {
                var s = new Session();
                foreach (var e in s.Guest) if (e.Kind == "wiz" && e.Key == "0") e.T += 150;
                Ev Nearest(List<Ev> list) => list.Where(e => e.Kind == "wiz" && e.Key == "0").OrderBy(e => Math.Abs(e.T - At(45.0))).First();
                Ev h = Nearest(s.Host), g = Nearest(s.Guest);
                double x = g.Num(0) - h.Num(0), y = g.Num(1) - h.Num(1), apart = Math.Sqrt(x * x + y * y);
                T.Check(apart > 1.6, $"the wizard is only {apart:0.0} units off, this shows nothing");
                s.Host.Add(Strike(45, h.Num(0), h.Num(1)));
                s.Guest.Add(Strike(45, g.Num(0) + extra * x / apart, g.Num(1) + extra * y / apart));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check(found.Count == (clean ? 0 : 1), $"{extra} units further than its target: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // Rows of a run of 2026-12-27: a rogue's four quick strikes, the first 3.8 units off on the guest. That one was near enough to the
        // host's last, with what the wizard beside it was off, so each was taken for the next and the last was left, 0.52 s from the first.
        [Test]
        private static void AMisplacedAttackIsNotTakenForTheNextOfItsSeries()
        {
            var places = new[] { (X: 0.0, Y: 2.94), (X: 0.0, Y: -2.50), (X: 0.0, Y: -2.50), (X: 0.0, Y: -2.50) };
            foreach (var (first, last, expected) in new[] { (-0.90, 3, 1), (2.60, 3, 0), (-0.90, 2, 1) })
            {
                var s = new Session();
                // Nobody else is near them. The wizard stands beside them, its copy 0.47 units off.
                foreach (var (list, y) in new[] { (s.Host, -3.0), (s.Guest, -2.53) })
                    foreach (var e in list.Where(e => e.Kind == "wiz" && e.Key == "1" && e.T > At(43) && e.T < At(47))) (e.F[0], e.F[1]) = ("300.00", Session.N(300 + y));
                for (int i = 0; i < places.Length; i++) s.Host.Add(Strike(45 + i * 0.149, 300 + places[i].X, 300 + places[i].Y));
                // With one strike less none is misplaced for certain: one is missing.
                for (int i = 0; i <= last; i++) s.Guest.Add(Strike(45.076 + i * 0.149, 300, 300 + (i == 0 ? first : -2.36)));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check(found.Count == expected, $"first strike at {first}, {last + 1} strikes on the guest: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
                if (expected == 1) T.Check(found[0].Text.Contains(last < 3 ? "on the host, on the guest not within" : "(300.00, 302.94) on the host, at (300.00, 299.10) on the guest"), $"another strike is named: {found[0].Text}");
            }
        }

        // Rows of last-boss 2026-12-27_19-49-45: a shield that falls fast, read by each copy at another moment.
        [Test]
        private static void AShieldThatFallsFastIsReadAtOtherMoments()
        {
            double[] host = { 630, 606, 566, 518, 472, 442, 418, 406 };
            foreach (var (what, guest, clean) in new[]
            {
                ("falls alike", new double[] { 630, 614, 574, 526, 486, 448, 428, 406 }, true),
                ("back and forth", new double[] { 630, 574, 614, 526, 574, 486, 526, 406 }, false),
                ("below what the host had", new double[] { 630, 314, 304, 296, 286, 278, 268, 406 }, false),
            })
            {
                var s = new Session();
                for (int i = 0; i < host.Length; i++)
                {
                    s.Host.Add(New(45 + i * 0.256, "num", "e4", "shield", Session.N(host[i])));
                    s.Guest.Add(New(44.977 + i * 0.256, "num", "e4", "shield", Session.N(guest[i])));
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "num").ToList();
                T.Check(clean ? found.Count == 0 : found.Count > 0, $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // The first enemy of a floor that was long there does not make it a floor still loading.
        [Test]
        private static void AFightThatBeginsLateIsJudgedFromItsFirstMoment()
        {
            // comes: when the first enemy is there, on the host and on the guest. The guest's screen is gone at 34.5 s, the later of the two.
            foreach (var (onHost, onGuest, strike, judged) in new[] { (45.0, 45.0, 45.8, true), (45.0, 45.0, 40.0, true), (31.5, 45.0, 45.8, false), (31.5, 35.0, 35.8, false), (31.5, 35.0, 45.8, true) })
            {
                var s = new Session();
                foreach (var (list, scene, comes) in new[] { (s.Host, 28.5, onHost), (s.Guest, 32.0, onGuest) })
                {
                    bool OfAnEnemy(Ev e) => e.Kind is "esp" or "est" or "ene" or "edie" || e.Key.StartsWith('e') || (e.F.Length > 0 && e.F[0].StartsWith('e')) || e.Kind == "atk";
                    list.RemoveAll(e => e.T > At(28) && e.T < At(66) && OfAnEnemy(e));
                    list.RemoveAll(e => e.Kind == "feel" && e.T > At(scene) && e.T < At(scene + 2.5));
                    list.Add(New(comes, "esp", "9", "Knight", "300.00", "300.00"));
                }
                s.Host.Add(Strike(strike, 300, 300));
                s.Guest.Add(Strike(strike + 0.05, 304, 300));
                s.Host.Add(New(strike, "dmg", "w1", "35", "0", "0"));
                s.Host.Add(New(strike, "cos", "9", "Sparkle", "300.00", "300.00"));
                s.Host.Add(New(strike, "prj", "9", "e9", "Arrow", "300.00", "300.00"));
                var found = Compare(s).Mismatches.Select(m => m.Kind).ToList();
                foreach (string kind in new[] { "atk", "dmg", "cos", "prj" })
                    T.Check(found.Contains(kind) == judged, $"{kind} at {strike} s, first enemy at {onHost} s on the host and {onGuest} s on the guest: {(judged ? "not caught" : "judged while loading")}");
            }
        }

        [Test]
        private static void RainOfAttacks()
        {
            // The same rain in any order fits; another rain over the same ground does not.
            for (int seed = 1; seed <= 20; seed++)
                foreach (bool same in new[] { true, false })
                {
                    var random = new Random(seed);
                    var places = Enumerable.Range(0, 12).Select(_ => (X: 200 + random.NextDouble() * 12, Y: 200 + random.NextDouble() * 12)).ToList();
                    var s = new Session();
                    for (int i = 0; i < places.Count; i++)
                    {
                        s.Host.Add(Strike(45 + i * 0.1, places[i].X, places[i].Y));
                        var at = same ? places[i ^ 1] : (X: 200 + random.NextDouble() * 12, Y: 200 + random.NextDouble() * 12);
                        s.Guest.Add(Strike(45.08 + i * 0.1, at.X, at.Y));
                    }
                    int found = Compare(s).Mismatches.Count(m => m.Kind == "atk");
                    T.Check(same ? found == 0 : found > 0, $"seed {seed}, {(same ? "same" : "another")} rain: {found} mismatches");
                }
        }

        [Test]
        private static void AttackPlacesThatAreNotSyncedAreListed()
        {
            var ignored = Rules.Load()["atk"].Ignore;
            foreach (string name in ignored)
            {
                var s = new Session();
                s.Host.Add(Strike(50, 200, 200, "w0", name));
                s.Guest.Add(Strike(50, 220, 200, "w0", name));
                Clean(s, name);
            }
            string? root = AppContext.BaseDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "coverage", "not-synced.tsv"))) root = Path.GetDirectoryName(root);
            if (root == null) { T.Check(false, "coverage/not-synced.tsv not found"); return; }
            var listed = File.ReadAllLines(Path.Combine(root, "coverage", "not-synced.tsv"))
                .Select(l => l.Split('\t')).Where(p => p[0] == "attack-place").Select(p => p[1]).ToList();
            T.Check(listed.OrderBy(x => x).SequenceEqual(ignored.OrderBy(x => x)),
                $"rules.default.json leaves out {string.Join(", ", ignored)}; coverage/not-synced.tsv lists {string.Join(", ", listed)}");
        }

        [Test]
        private static void FlickeringHealthIsCaughtAndOneGlimpseIsNot()
        {
            foreach (int times in new[] { 1, 10 })
            {
                var s = new Session();
                for (int i = 0; i < times; i++)
                {
                    s.Guest.Add(New(50 + i * 0.06, "hp", "w1", "33"));
                    s.Guest.Add(New(50.03 + i * 0.06, "hp", "w1", "80"));
                }
                var found = Compare(s).Mismatches;
                T.Check(found.Count == (times == 1 ? 0 : 1) && found.All(m => m.Text.Contains("flickered")),
                    $"{times} times: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        [Test]
        private static void MissingAttackAfterAGlimpseIsCaught()
        {
            var s = new Session();
            long idle = Find(s.Host, "wst", "0", 50, "Idle").T;
            s.Host.Add(new Ev { T = idle + 20, Kind = "wst", Key = "0", F = new[] { "FireballState", "Fireball" } });
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst"), "the missing second attack was not caught");
        }

        // spells-fire of 2026-12-27, 91.2 s: made at 156 and 149 ms, trail at 230, hit at 239 and 220.
        [Test]
        private static void AFireballThatHitsAsItsTrailBeginsHasNoneOnOneScreen()
        {
            foreach (var (what, trailMs, hostHitMs, guestHitMs, guestBall, clean) in new[]
            {
                ("as in the run", 74, 83, 64, true, true),
                ("point-blank, 29.2 s of moments 2026-12-28_12-33-32", 67, 83, 75, true, true), // its ball was made at -7
                ("a frame later than that", 67, 83, 85, true, false),
                ("the guest's flew on without a trail", 74, 83, 200, true, false),
                ("the guest's hit nothing", 74, 83, -1, true, false),
                ("the host's flew on with its trail", 74, 300, 64, true, false),
                ("smoke of something else", 400, 409, 64, true, false),
                ("no such ball on the guest", 74, 83, 64, false, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(trailMs, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Host.Add(At0(hostHitMs, "hit", "e4", "20", "0", "w0"));
                if (guestBall) s.Guest.Add(At0(-7, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                if (guestHitMs >= 0) s.Guest.Add(At0(guestHitMs, "hit", "e4", "20", "0", "w0"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
            // The other way round, 172.2 s of moments: the trail is the guest's.
            foreach (var (hostHitMs, clean) in new[] { (83, true), (200, false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                foreach (var (side, hit) in new[] { (s.Host, hostHitMs), (s.Guest, 83) })
                {
                    side.Add(At0(0, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                    side.Add(At0(hit, "hit", "e4", "20", "0", "w0"));
                }
                s.Guest.Add(At0(67, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"the guest's trail, the host's hit at {hostHitMs}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
            // tap-edge 2026-12-30_07-08-47, 72.5 s: the trail was due within a long frame of the host's and came as that ended.
            foreach (var (what, trailMs, frame, guestHitMs, clean) in new[]
            {
                ("a long frame", 156, "113.53", 86, true), ("none was long", 156, "17.40", 86, false), ("it began after the trail was due", 156, "60.00", 86, false),
                ("the guest's flew on without a trail", 156, "113.53", 150, false), ("the guest's hit nothing", 156, "113.53", -1, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(trailMs, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Host.Add(At0(trailMs + 2, "feel", "-", "frameMs", frame));
                s.Host.Add(At0(trailMs + 45, "hit", "e4", "50", "0", "w1"));
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                if (guestHitMs >= 0) s.Guest.Add(At0(guestHitMs, "hit", "e4", "50", "0", "w1"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
            // stun-edge 2026-12-30_18-14-48, 38.7 s: it burst at a wall, where it hits nobody.
            foreach (var (what, blastMs, guestBlastMs, guestY, clean) in new[] { ("at a wall", 99, 83, "2.44", true), ("the guest's flew on without a trail", 99, 150, "2.44", false),
                ("the guest's burst elsewhere", 99, 83, "3.10", false), ("the guest's never burst", 99, -1, "2.44", false), ("the host's flew on for long", 180, 83, "2.44", false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(82, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Host.Add(At0(blastMs, "cos", "901", "FireExplosion", "1.28", "2.44"));
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                if (guestBlastMs >= 0) s.Guest.Add(At0(guestBlastMs, "cos", "901", "FireExplosion", "1.28", guestY));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
            // landing-press+fps120 2027-01-01_09-22-38, 46.9 s: the ball was made late in its picture, and the trail came sooner by that.
            foreach (var (what, trailMs, frame, guestBlastMs, clean) in new[]
            {
                ("made late in a picture of 12 ms", 57, "12.37", 62, true), ("in one of 8 ms", 57, "8.30", 62, false), ("sooner than a picture", 52, "12.37", 62, false),
                ("sooner than any picture makes it", 48, "40.00", 62, false), ("the guest's flew on without a trail", 57, "12.37", 95, false), ("the guest's never burst", 57, "12.37", -1, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(41, "feel", "-", "frameMs", frame));
                s.Host.Add(At0(trailMs, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Host.Add(At0(80, "cos", "901", "FireExplosion", "1.28", "2.44"));
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                if (guestBlastMs >= 0) s.Guest.Add(At0(guestBlastMs, "cos", "901", "FireExplosion", "1.28", "2.44"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
            // stun-edge 2026-12-30_21-57-39, 49.2 s: the trail on the guest alone, two whole frames before its blast; the host's burst in the frame in which it was due.
            foreach (var (what, blastMs, hostBlastMs, clean) in new[] { ("two whole frames", 103, 80, true), ("three", 118, 80, false), ("the host's flew on without a trail", 103, 130, false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                foreach (var (side, blast) in new[] { (s.Host, hostBlastMs), (s.Guest, blastMs) })
                {
                    side.Add(At0(0, "prj", "900", "w1", "Fireball", "-4.38", "6.40"));
                    side.Add(At0(blast - 20, "cos", "901", "FireBurst", "-4.10", "6.52"));
                    side.Add(At0(blast, "cos", "902", "FireExplosion", "-4.10", "6.84"));
                }
                s.Guest.Add(At0(66, "cos", "900", "SmokeEmitter", "-4.38", "6.40"));
                s.Guest.Add(At0(95, "feel", "-", "frameMs", "17.40"));
                s.Host.ByTime();
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, what);
            }
            // landing-press 2027-01-02_15-52-51, 47.7 s: the blast is written after the ice that it breaks, 42 ms after the trail; its picture's first spark of fire came 38 ms after it.
            foreach (var (what, sparkMs, sparkX, sparkOf, blastMs, guestMs, clean) in new[]
            {
                ("after the ice that it breaks", 98, "0.00", "ImpactFire", 102, 77, true), ("no spark before it", -1, "0.00", "ImpactFire", 102, 77, false),
                ("the spark is too late as well", 101, "0.00", "ImpactFire", 102, 77, false), ("a picture after the spark", 95, "0.00", "ImpactFire", 112, 77, false),
                ("the spark is elsewhere", 98, "2.00", "ImpactFire", 102, 77, false), ("the sound of something else", 98, "0.00", "Shatter", 102, 77, false),
                ("the guest's flew on without a trail", 98, "0.00", "ImpactFire", 102, 110, false), ("the guest's never burst", 98, "0.00", "ImpactFire", 102, -1, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w1", "Fireball", "-0.08", "46.33"));
                s.Host.Add(At0(28, "feel", "-", "frameMs", "16.86"));
                s.Host.Add(At0(60, "cos", "900", "SmokeEmitter", "-0.08", "46.33"));
                s.Host.Add(At0(78, "cos", "901", "FireBurst", "0.20", "46.45"));
                foreach (var side in new[] { s.Host, s.Guest }) // the ice breaks on both, so that only the trail is asked about
                    if (sparkMs >= 0) side.Add(At0(side == s.Host ? sparkMs : 74, "snd", "87", sparkOf, sparkX, "47.75", "1", "0", "0", "-1.00", "1.00"));
                s.Host.Add(At0(blastMs, "cos", "902", "FireExplosion", "0.20", "47.09"));
                s.Host.Add(At0(80, "feel", "-", "frameMs", "17.64"));
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "-0.08", "46.32"));
                s.Guest.Add(At0(59, "cos", "901", "FireBurst", "0.20", "46.44"));
                if (guestMs >= 0) s.Guest.Add(At0(guestMs, "cos", "902", "FireExplosion", "0.20", "46.77"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
            // landing-press 2026-12-30_19-08-28, 42.2 s: the guest's burst one step of the physics sooner on the same way.
            foreach (var (what, handX, x, y, guestMs, clean) in new[] { ("a step sooner", "0.20", "0.20", "46.64", 77, true), ("a step aside", "0.20", "0.52", "46.96", 77, false),
                ("more than a step", "0.20", "0.20", "46.56", 77, false), ("another way", "-0.40", "0.20", "46.64", 77, false), ("it flew on without a trail", "0.20", "0.20", "46.64", 110, false),
                ("no fire in the hand", "", "0.20", "46.64", 77, false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w1", "Fireball", "-0.08", "46.21"));
                s.Host.Add(At0(74, "cos", "900", "SmokeEmitter", "-0.08", "46.21"));
                if (handX != "") s.Host.Add(At0(76, "cos", "901", "FireBurst", handX, "46.32"));
                if (handX != "") s.Guest.Add(At0(58, "cos", "901", "FireBurst", handX, "46.31"));
                s.Host.Add(At0(100, "cos", "902", "FireExplosion", "0.20", "46.96"));
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "-0.08", "46.19"));
                s.Guest.Add(At0(guestMs, "cos", "902", "FireExplosion", x, y));
                s.Host.ByTime();
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, what);
            }
            // moments-1 2026-12-31_02-48-05, 27.7 s: the knight stood so near that the guest's burst a single step from the hand, and the host's one step further on.
            foreach (var (what, x, y, hostX, hostY, hostMs, clean) in new[]
            {
                ("a step from the hand", "0.00", "39.22", "0.00", "39.54", 83, true), ("the host's a step aside", "0.00", "39.22", "0.30", "39.30", 83, false),
                ("both within a step of the hand", "0.00", "39.22", "0.30", "39.00", 83, false), ("the host's flew on without a trail", "0.00", "39.22", "0.00", "39.54", 130, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(-11, "prj", "900", "w1", "Fireball", "-0.28", "38.78"));
                s.Host.Add(At0(55, "cos", "901", "FireBurst", "0.00", "38.90"));
                s.Host.Add(At0(hostMs - 11, "cos", "902", "FireExplosion", hostX, hostY));
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "0.28", "38.78"));
                s.Guest.Add(At0(82, "cos", "900", "SmokeEmitter", "0.28", "38.78"));
                s.Guest.Add(At0(82, "cos", "901", "FireBurst", "0.00", "38.90"));
                s.Guest.Add(At0(99, "cos", "902", "FireExplosion", x, y));
                s.Host.ByTime();
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, what);
            }
            // tap-edge 2026-12-29_16-15-33, 35.6 s: slow pictures between the guest's trail and its hit.
            foreach (var (what, hitMs, frame, clean) in new[] { ("a slow picture", 111, "29.72", true), ("none was slow", 111, "17.40", false), ("later than two slow ones", 130, "29.72", false),
                ("a break is no reason", 160, "200.00", false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Guest.Add(At0(0, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                s.Guest.Add(At0(65, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Guest.Add(At0(hitMs, "hit", "e4", "20", "0", "w1"));
                s.Guest.Add(At0(101, "feel", "-", "frameMs", frame));
                s.Host.Add(At0(38, "prj", "900", "w1", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(123, "hit", "e4", "20", "0", "w1"));
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, what);
            }
            // moments-versus 2026-12-28_13-28-24, 63.6 s: at a wizard. The guest writes down what it shows of the host's blow.
            foreach (var (what, shownMs, size, clean) in new[] { ("at a wizard", 52, "50", true), ("later than the trail was due", 90, "50", false), ("another blow", 52, "8", false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(66, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Host.Add(At0(83, "hit", "w2", "50", "0", "w0"));
                s.Guest.Add(At0(0, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                s.Guest.Add(At0(shownMs, "wst", "2", "Hurt", "-"));
                s.Guest.Add(At0(shownMs + 9, "dmg", "w2", size, "0", "2"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, what);
            }
            // moments-versus 2026-12-29_02-31-43, 75.4 s: the host's word was a frame sooner than the trail of the guest's own ball, which then burst.
            foreach (var (what, shownMs, burstMs, clean) in new[] { ("the word before the trail", 50, 82, true), ("the ball flew on", 50, 200, false), ("long before", 20, 82, false) })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(At0(0, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                s.Host.Add(At0(83, "hit", "w2", "50", "0", "w0"));
                s.Guest.Add(At0(shownMs, "wst", "2", "Hurt", "-"));
                s.Guest.Add(At0(66, "cos", "900", "SmokeEmitter", "1.00", "2.00"));
                s.Guest.Add(At0(shownMs + 17, "dmg", "w2", "50", "0", "2"));
                s.Guest.Add(At0(burstMs, "cos", "901", "FireExplosion", "1.03", "2.10"));
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, what);
            }
        }

        // playthrough-fire of 2026-12-27, 377.0 s: a wind knight hit 50 ms into its slash, whose swirl had shown after 19 ms. Both
        // guests' copies went through the slash within one frame. Since version 305 a copy shows that too, so it is reported.
        [Test]
        private static void TheFirstFrameOfAnAttackCutAtOnceIsNotExcused()
        {
            var s = new Session();
            foreach (var (side, slash, blow) in new[] { (s.Host, 50, 50.05), (s.Guest, 50.094, 50.095) })
            {
                side.Add(New(48, "esp", "900", "WindKnight", "1.00", "2.00"));
                side.Add(New(48.01, "est", "900", "Idle"));
                side.Add(New(50, "ene", "900", "1.00", "2.00", "280", "Idle"));
                side.Add(New(slash, "est", "900", "Slash"));
                side.Add(New(blow, "est", "900", "Hurt"));
            }
            s.Host.Add(New(50.019, "cos", "0", "WindTwirlEffect", "1.60", "4.00"));
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos"), "the swirl is missed");
        }

        // playthrough-air 2026-12-28_07-58-39, 502.0 s: when a bird hops or stands is rolled on each screen, and so is when its picture begins.
        [Test]
        private static void PicturesOfADoveBeginWhenItLikes()
        {
            foreach (var (enemy, picture, clean) in new[] { ("Dove", "Hop", true), ("Dove (5)", "Idle", true), ("Dove", "Fly", false), ("Knight", "Hop", false), ("Knight", "Idle", false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", enemy, "1.00", "2.00"));
                    side.Add(New(48.01, "est", "900", "Stand"));
                    side.Add(New(50.98, "est", "900", "Peck"));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 50.98 ? "Stand" : "Peck"));
                    side.Add(New(51.4, "pic", "e900", picture, side == s.Guest ? "0.10" : "0.70", side == s.Guest ? "0.40" : "1.00", "300", side == s.Guest ? "320" : "400"));
                }
                var c = ComparePictures(s, r => (r.BeginMs, r.StartMs) = (50, 50));
                T.Check(c.Mismatches.Any(m => m.Kind == "pic" && m.Text.Contains("the picture " + picture)) != clean, $"{enemy}, {picture}: {c.Mismatches.FirstOrDefault()?.Text}");
                T.Check(!clean || c.Excused.Any(e => e.Rule == "RolledByABird"), $"{enemy}, {picture}: counted");
            }
            // How fast it goes is not rolled.
            var slow = new Session(0);
            foreach (var side in new[] { slow.Host, slow.Guest })
            {
                side.Add(New(48, "esp", "900", "Dove", "1.00", "2.00"));
                side.Add(New(48.01, "est", "900", "Stand"));
                side.Add(New(51.4, "pic", "e900", "Hop", "0.00", side == slow.Guest ? "0.40" : "0.90", "400", "400"));
            }
            T.Check(ComparePictures(slow, r => r.SpeedPercent = 20).Mismatches.Any(m => m.Text.Contains("the picture Hop went")), "a hop at half the speed");
        }

        // playthrough-loop 2026-12-28_09-57-30, 1601 s: a portal inside the floor.
        [Test]
        private static void WhatNobodySawBehindTheLoadingScreenOfAPortal()
        {
            foreach (var (what, hostAt, guestAt, clean) in new[] { ("as in the run", 51.0, 51.03, true), ("no loading screen", 0.0, 0.0, false), ("only on the guest", 0.0, 51.03, false), ("long over", 49.5, 49.53, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    double at = side == s.Host ? hostAt : guestAt;
                    if (at > 0) side.AddRange(new[] { New(at, "veil", "-", "1"), New(at + 0.45, "veil", "-", "0") });
                    side.Add(New(48, "esp", "900", "Knight", "1.00", "2.00"));
                    side.Add(New(48.01, "est", "900", "Stand"));
                    side.Add(New(side == s.Host ? 51.2 : 51.46, "est", "900", "Peck"));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 51.2 ? "Stand" : "Peck"));
                    side.Add(New(51.8, "pic", "e900", "Bow", "0.10", "0.70", "300", "310")); // since 51.49
                }
                var c = ComparePictures(s, r => (r.BeginMs, r.StartMs) = (50, 50));
                T.Check(c.Mismatches.Any(m => m.Kind == "pic" && m.Text.Contains("the picture Bow began")) != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
                T.Check(c.Excused.Any(e => e.Rule == "BehindTheLoadingScreen") == clean, $"{what}: counted");
            }
        }

        // playthrough-loop 2026-12-29_21-47-35, 415.5 s: the blast that killed the blob coloured its parts on the host alone.
        [Test]
        private static void APartOfABlobMayFlashOnTheHostOnlyAsItSplitsOff()
        {
            foreach (var (what, prefab, late, hurt, clean) in new[] { ("as in the run", "BlobMini", 0.017, false, true), ("half a second later", "BlobMini", 0.5, false, false),
                ("another enemy", "Knight", 0.017, false, false), ("it was hurt", "BlobMini", 0.017, true, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50, "esp", "900", prefab, "1.00", "2.00"));
                if (hurt) s.Host.Add(New(50 + late, "hit", "e900", "10", "0", "w1"));
                s.Host.Add(New(50 + late, "cos", "7001", "Flash.e900", "1.10", "2.10"));
                var c = ComparePictures(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Flash.e900")) != clean, $"{what}: {string.Join("; ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "OfAPartThatHadJustSplitOff") == clean, $"{what}: counted");
            }
        }

        // playthrough-lightning 2026-12-28_14-49-34, 557.6 s, and three times in the loop: a part of a blob, 30 to 240 ms after the split.
        [Test]
        private static void APartOfABlobMayFlashOnTheGuestOnlyAsItSplitsOff()
        {
            foreach (var (what, prefab, late, hurt, clean) in new[] { ("as in the run", "BlobMini", 0.03, false, true), ("half a second later", "BlobMini", 0.5, false, false),
                ("another enemy", "Knight", 0.03, false, false), ("it was hurt", "BlobMini", 0.03, true, false), ("it was hurt two pictures later", "BlobMini", 0.03, true, true) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50, "esp", "900", prefab, "1.00", "2.00"));
                if (hurt) s.Guest.Add(New(50 + late + (clean ? 0.02 : 0), "hit", "e900", "10", "0", "w1"));
                s.Guest.Add(New(50 + late, "cos", "7001", "Flash.e900", "1.10", "2.10"));
                var c = ComparePictures(s);
                // One that was hurt is for the rules about hits that only the guest's own player saw.
                if (!hurt) T.Check(c.Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("Flash.e900")) != clean, $"{what}: {string.Join("; ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "OfAPartThatHadJustSplitOff") == clean, $"{what}: counted");
            }
        }

        // playthrough-hard 2026-12-28, 712.9 s: a dove flew off on the host as the portal's screen came up, and the guest's stood still behind it, from 1 ms before it on.
        [Test]
        private static void AnEnemyWithoutAPictureInTheFrameInWhichTheLoadingScreenComes()
        {
            foreach (var (what, veil, clean) in new[] { ("as in the run", 51.001, true), ("40 ms before it", 51.04, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.AddRange(new[] { New(side == s.Host ? 50.96 : veil, "veil", "-", "1"), New(51.45, "veil", "-", "0") });
                    side.Add(New(48, "esp", "900", "Dove", "1.00", "2.00"));
                    for (double t = 48.1; t < 51; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "26", "Idle", "3", "Idle"));
                    if (side == s.Guest) for (double t = 51; t < 51.45; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "26", "Idle", "3", "-"));
                }
                var c = ComparePictures(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("shows the picture -")) != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
                T.Check(c.Excused.Any(e => e.Rule == "BehindTheLoadingScreen") == clean, $"{what}: counted");
            }
        }

        // Two screens with an enemy in this state from 50.2 s on, and one picture of it that ended at 50.6 s. Fields of "pic" from the second on.
        private static Session OnePictureOfAnEnemy(string enemy, string state, string clip, string[] host, string[] guest)
        {
            var s = new Session(0);
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.Add(New(48, "esp", "900", enemy, "1.00", "2.00"));
                side.Add(New(49, "est", "900", "Stand"));
                side.Add(New(50.2, "est", "900", state));
                for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 50.2 ? "Stand" : state));
                side.Add(New(50.6, "pic", "e900", new[] { clip }.Concat(side == s.Host ? host : guest).ToArray()));
            }
            return s;
        }

        private static void PictureExcused(string what, Session s, string rule, bool clean)
        {
            var c = ComparePictures(s, r => (r.StartMs, r.SpeedPercent, r.OtherSideMs) = (50, 20, 100));
            T.Check(c.Mismatches.Any(m => m.Kind == "pic") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: counted");
        }

        // playthrough-loop 2026-12-28_10-42-21, 1327.6 s: an earth boss's hook that turned in its middle.
        [Test]
        private static void TurnedJustBeforeTheHalfAndJustAfterItIsNoOtherSide()
        {
            foreach (var (what, host, guest, clean) in new[] { ("as in the run", "0.48", "0.62", true), ("one never turned", "0.00", "0.62", false), ("turned much earlier", "0.10", "0.90", false) })
                PictureExcused(what, OnePictureOfAnEnemy("EarthBoss", "EarthBossRockThrow", "Hook2Right", new[] { "0.00", "1.00", "363", "363", host, "363" },
                    new[] { "0.00", "1.00", "363", "363", guest, "363" }), "TurnedOnBoth", clean);
        }

        // moments-random 2026-12-29_16-50-47, 84.9 s: a knight ran to the right and then to the left, for 75 ms on the host and 145 on the guest.
        [Test]
        private static void ARunThatTurnedOnBothScreensIsNoOtherSide()
        {
            foreach (var (what, host, guest, clean) in new[] { ("as in the run", "0.41", "0.73", true), ("one never turned", "0.00", "0.73", false), ("turned much earlier", "0.05", "0.95", false) })
                PictureExcused(what, OnePictureOfAnEnemy("Knight", "Chase", "RunRight", new[] { "0.00", "0.20", "183", "183", host, "2000" },
                    new[] { "0.00", "0.20", "199", "199", guest, "2000" }), "TurnedOnBoth", clean);
        }

        // rooms-ice-1 2026-12-28_14-13-52, 75.3 s: a frost spirit killed one frame after its charge on the host, two frames after it on the guest.
        [Test]
        private static void AHeldChargeLetGoAFrameApartIsNoOtherSpeed()
        {
            foreach (var (what, enemy, host, guest, ms, clean) in new[]
            {
                ("as in the run", "FrostZoneEnemy", "0.09", "0.18", 713, true), ("the other way round", "FrostZoneEnemy", "0.18", "0.09", 713, true), ("let go three frames sooner", "FrostZoneEnemy", "0.00", "0.27", 713, false),
                ("killed a frame later", "FrostZoneEnemy", "0.09", "0.27", 729, true), ("held for longer", "FrostZoneEnemy", "0.09", "0.18", 755, false),
                ("it was not held", "FrostZoneEnemy", "0.90", "0.45", 713, false), ("another enemy", "Knight", "0.09", "0.18", 713, false),
            })
                PictureExcused(what, HeldCharge(enemy, (2, host, 713), (2, guest, ms)), "LetGoAFrameApart", clean);
        }

        // attack-meets-1 2026-12-30_23-38-59, 44.2 s: the test let the guest's game sleep across the moment in which the charge is let go.
        [Test]
        private static void AHeldChargeLetGoWhileTheTestLetTheGameSleepIsNoOtherSpeed()
        {
            foreach (var (what, enemy, napAt, nap, guestTo, clean) in new[]
            {
                ("as in the run", "FrostZoneEnemy", 50.364, "165", "0.94", true), ("no nap", "FrostZoneEnemy", 0d, "", "0.94", false), ("it was over long before", "FrostZoneEnemy", 50.250, "165", "0.94", false),
                ("another enemy", "Knight", 50.364, "165", "0.94", false), ("too short for it", "FrostZoneEnemy", 50.490, "50", "0.94", false),
            })
            {
                var s = HeldCharge(enemy, (15, "0.00", 498), (16, guestTo, 536));
                if (napAt > 0) s.Guest.Add(New(napAt, "apart", "nap", "1", nap));
                s.Guest.ByTime();
                PictureExcused(what, s, "LetGoInTheNapOfTheTest", clean);
            }
        }

        // rooms-ice-1 2026-12-28_16-06-07, 77.4 s: the picture began a frame later after the attack on the guest, and the death came four and seven frames after the charge.
        [Test]
        private static void AChargeIsHeldFromTheBeginningOfTheAttack()
        {
            foreach (var (what, hostAfter, hostTo, hostMs, guestAfter, guestTo, guestMs, clean) in new[]
            {
                ("as in the run", 2, "0.39", 707, 18, "0.63", 718, true), ("its picture began with the attack", 2, "0.39", 707, 2, "0.63", 718, false),
                ("let go three frames sooner", 2, "0.39", 707, 18, "0.81", 718, false), ("it went on for more than one round", 2, "0.90", 807, 18, "1.40", 850, false),
            })
                PictureExcused(what, HeldCharge("FrostZoneEnemy", (hostAfter, hostTo, hostMs), (guestAfter, guestTo, guestMs)), "LetGoAFrameApart", clean);
        }

        // playthrough-rush 2026-12-29_01-56-21, 247.7 s: a fire boss killed as it had just let go of its wind-up, 65 ms on the host and 115 on the guests.
        [Test]
        private static void AWindUpLetGoAFrameApartIsNoOtherSpeed()
        {
            foreach (var (what, state, clip, guestTo, guestMs, clean) in new[]
            {
                ("as in the run", "FireBossFlareFade", "BackhandRight", "0.23", 349, true), ("let go four frames sooner", "FireBossFlareFade", "BackhandRight", "0.30", 349, false),
                ("it went twice as fast", "FireBossFlareFade", "BackhandRight", "0.60", 366, false), ("an attack that holds no picture", "FireBossDragonArc", "BackhandRight", "0.23", 349, false),
                ("another picture of it", "FireBossFlareFade", "PointRight", "0.23", 349, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, after, to, ms) in new[] { (s.Host, 1, "0.13", 331), (s.Guest, 16, guestTo, guestMs) })
                {
                    side.Add(New(48, "esp", "900", "FireBoss", "1.00", "2.00"));
                    side.Add(New(48.01, "est", "900", "Idle"));
                    side.Add(New(50, "est", "900", state));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 50 ? "Idle" : state));
                    side.Add(New(50 + (after + 350) / 1000.0, "pic", "e900", clip, "0.00", to, ms.ToString(), "350", "0.00", "500"));
                }
                PictureExcused(what, s, "LetGoAFrameApart", clean);
            }
        }

        // after: how long after its attack the picture began
        private static Session HeldCharge(string enemy, (int After, string To, int Ms) host, (int After, string To, int Ms) guest)
        {
            var s = new Session(0);
            foreach (var (side, one) in new[] { (s.Host, host), (s.Guest, guest) })
            {
                side.Add(New(48, "esp", "900", enemy, "1.00", "2.00"));
                side.Add(New(48.01, "est", "900", "Idle"));
                side.Add(New(50, "est", "900", "Attack"));
                for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 50 ? "Idle" : "Attack"));
                side.Add(New(50 + (one.After + one.Ms) / 1000.0, "pic", "e900", "Charge", "0.00", one.To, one.Ms.ToString(), one.Ms.ToString(), "0.00", "183"));
            }
            return s;
        }

        // playthrough-loop 2026-12-28_10-42-21, 1855.2 s: killed as it let go.
        [Test]
        private static void AFrameOfAPictureThatWasHeldStillIsNoOtherSpeed()
        {
            foreach (var (what, enemy, guest, clean) in new[] { ("as in the run", "e", "0.03", true), ("half of it", "e", "0.50", false) })
                PictureExcused(what, OnePictureOfAnEnemy("FrostMage", "Attack", "PBAoE", new[] { "0.00", "0.00", "580", "580", "0.00", "700" },
                    new[] { "0.00", guest, "580", "580", "0.00", "700" }), "JustBeganToGo", clean);
            // rooms-lightning-1 2026-12-28_22-13-38, 139.1 s: a frame is a larger part of a shorter picture.
            foreach (var (went, ms, clean) in new[] { ("0.04", "417", true), ("0.04", "700", false), ("0.08", "417", false) })
                PictureExcused(went + " of " + ms, OnePictureOfAnEnemy("ThunderKnight", "ThunderKnightThunderBoom", "Forehand", new[] { "0.00", "0.00", "451", "480", "0.00", ms },
                    new[] { "0.00", went, "452", "561", "0.00", ms }), "JustBeganToGo", clean);
        }

        // rooms-fire-2 2026-12-31_17-38-09, 140.7 s: a big ghoul killed while the game held its stroke. Its health was gone a picture before the end on the host.
        [Test]
        private static void APictureThatIsHeldOnBothScreensHasNoSpeed()
        {
            foreach (var (what, enemy, clip, hostTo, guestTo, clean) in new[]
            {
                ("as in the run", "GhoulLarge", "AttackRight2", "0.57", "0.58", true), ("the other way round", "GhoulLarge", "AttackRight2", "0.58", "0.57", true),
                ("another enemy", "ThunderKnight", "Forehand", "0.57", "0.58", true), ("it went on for the guest", "GhoulLarge", "AttackRight2", "0.57", "0.65", false),
                ("it went on for the host", "GhoulLarge", "AttackRight2", "0.70", "0.58", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, to, ms, goneMs) in new[] { (s.Host, hostTo, 223, 11), (s.Guest, guestTo, 245, 0) })
                {
                    side.Add(New(48, "esp", "900", enemy, "1.00", "2.00"));
                    side.Add(New(48.01, "est", "900", "Idle"));
                    side.Add(New(50, "est", "900", "Attack"));
                    for (double t = 48.1; t < 50.3; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 50 ? "Idle" : "Attack"));
                    double end = 50.05 + ms / 1000.0;
                    side.Add(New(end - goneMs / 1000.0, "hp", "e900", "0"));
                    side.Add(New(end, "est", "900", "Dead"));
                    side.Add(New(end, "pic", "e900", clip, "0.55", to, ms.ToString(), ms.ToString(), "1.00", "500"));
                    side.Add(New(end, "edie", "900"));
                }
                var c = ComparePictures(s, r => (r.StartMs, r.SpeedPercent, r.OtherSideMs) = (50, 25, 100));
                T.Check(c.Mismatches.Any(m => m.Kind == "pic") != clean, $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // The same run, 1108.3 and 1124.6 s: the tremor of an earth lancer.
        [Test]
        private static void ThePictureThatATremorPutsToItsEndMayBeginThere()
        {
            foreach (var (what, state, from, ms, clean) in new[]
            {
                ("as in the run", "EarthLancerTremorLance", "1.00", "350", true), ("another attack", "EarthLancerDrill", "1.00", "350", false),
                ("in its middle", "EarthLancerTremorLance", "0.50", "350", false), ("much shorter", "EarthLancerTremorLance", "1.00", "200", false), ("ends elsewhere", "EarthLancerTremorLance", "1.00", "350", false),
            })
                PictureExcused(what, OnePictureOfAnEnemy("EarthLancer", state, "PointUp", new[] { "0.00", "1.35", "350", "350", "0.00", "250" },
                    new[] { from, what == "ends elsewhere" ? "1.80" : "1.35", ms, ms, "0.00", "250" }), "PutToItsEndByTheTremor", clean);
            // 2026-12-28_13-56-09, 1614.4 s: a picture of a second.
            foreach (var (end, clean) in new[] { ("1.18", true), ("1.21", false) })
                PictureExcused("ends at " + end, OnePictureOfAnEnemy("EarthLancer", "EarthLancerTremorLance", "PointUp", new[] { "0.00", "1.13", "215", "234", "0.00", "1000" },
                    new[] { "1.00", end, "248", "266", "0.00", "1000" }), "PutToItsEndByTheTremor", clean);
            // enemies-earth 2026-12-29_19-55-09, 49.4 s: it ran for a frame between its blow and this one, on the host 18 ms before the state of the picture.
            foreach (var (what, state, clean) in new[] { ("after a run of one frame", "EarthLancerTremorLance", true), ("another attack after a run of one frame", "EarthLancerDrill", false) })
            {
                var run = OnePictureOfAnEnemy("EarthLancer", state, "PointUp", new[] { "0.00", "1.62", "722", "737", "1.00", "1000" }, new[] { "1.00", "1.63", "695", "714", "1.00", "1000" });
                foreach (var (side, began) in new[] { (run.Host, 737), (run.Guest, 714) })
                {
                    long at = At(50.6) - began;
                    side.RemoveAll(e => e.Kind == "est" && e.F[0] == state);
                    side.Add(new Ev { T = at - 20, Kind = "est", Key = "900", F = new[] { "Chase" } });
                    side.Add(new Ev { T = at - 2, Kind = "est", Key = "900", F = new[] { state } });
                    side.Add(new Ev { T = at, Kind = "pic", Key = "e900", F = new[] { "RunRight", "0.00", "0.00", "0", "18", "1.00", "750" } });
                }
                PictureExcused(what, run, "PutToItsEndByTheTremor", clean);
            }
        }

        // last-shots 2026-12-29_01-26-37, 164.5 s: two arrows went out in the frame that made them, and that frame was a long one.
        [Test]
        private static void AShotThatWentOutWithinALongFrameWasNotSeen()
        {
            foreach (var (what, made, shown, clean) in new[]
            {
                ("as in the run, at the end of the frame", 50.065, "0.00", true), ("at its beginning", 50.001, "0.00", true),
                ("another one, before the frame", 49.9, "0.00", false), ("seen for longer", 49.8, "0.20", false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(made, "prj", "900", "e900", "Arrow", "1.00", "2.00"));
                s.Guest.Add(New(made, "atk", "901", "-", "WindZoneAttack", "1.00", "2.00"));
                s.Guest.Add(New(50.066, "back", "e900", "Arrow", shown, "0.00"));
                s.Guest.Add(New(50.066, "feel", "-", "hitchMs", "65.94"));
                var c = Compare(s);
                foreach (string kind in new[] { "prj", "atk" })
                    T.Check(c.Mismatches.Any(m => m.Kind == kind) != clean, $"{what}, {kind}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // The same run, 1426.1 s: the wave of a wind knight's slash that the guest took back at once hurts at its front edge.
        [Test]
        private static void WhatAWaveThatWasTakenBackHurtWithIsExcusedAtItsEdge()
        {
            foreach (var (what, x, name, shown, clean) in new[]
            {
                ("as in the run", "1.87", "WindKnightWindSlash", "0.02", true), ("too far ahead", "2.50", "WindKnightWindSlash", "0.02", false),
                ("another attack there", "1.87", "KnightAttack", "0.02", false), ("seen for longer", "1.87", "WindKnightWindSlash", "0.20", false), ("it struck two pictures later", "1.87", "WindKnightWindSlash", "0.02", false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(50, "prj", "900", "e900", "WindSlash", "1.00", "2.00"));
                s.Guest.Add(New(what.StartsWith("it struck") ? 50.02 : 50, "atk", "901", "-", name, x, "2.00"));
                s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "back", "e900", "WindSlash", shown, "0.10"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "atk") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // room-npcs of 2026-12-27: the guest was busy for half a second, and its doves hopped once where the host's hopped three times.
        [Test]
        private static void HopsOfADoveAreOnlyCounted()
        {
            foreach (var (what, enemy, hops, guestEnd, guestEndsAt, guestX, clean) in new[]
            {
                ("as in the run", "Dove", 1, "", 0.0, "1.00", true),
                ("another enemy", "Knight", 1, "", 0.0, "1.00", false),
                ("both flew off", "Dove", 1, "Fly", 54.1, "1.00", true),
                ("only the host's flew off", "Dove", 1, "Idle", 54.0, "1.00", false),
                ("the guest's flew off much later", "Dove", 1, "Fly", 55.5, "1.00", false),
                ("it stands elsewhere", "Dove", 1, "", 0.0, "5.00", false),
                ("the guest's never hop", "Dove", 0, "", 0.0, "1.00", false),
            })
            {
                var s = new Session();
                int birds = hops == 0 ? 10 : 1;
                for (int i = 0; i < birds; i++)
                {
                    string id = (900 + i).ToString();
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(New(48, "esp", id, enemy, "1.00", "2.00"));
                        side.Add(New(48.01, "est", id, "Idle"));
                        for (double t = 48.1; t < 56; t += 0.1) side.Add(New(t, "ene", id, side == s.Guest && t > 52 ? guestX : "1.00", "2.00", "31", "Idle"));
                    }
                    for (int hop = 0; hop < 3; hop++) s.Host.Add(New(52 + hop * 0.15, "est", id, "Roam"));
                    s.Host.Add(New(52.45, "est", id, "Idle"));
                    for (int hop = 0; hop < hops; hop++) s.Guest.Add(New(52.4, "est", id, "Roam"));
                    if (hops > 0) s.Guest.Add(New(52.6, "est", id, "Idle"));
                }
                if (guestEnd != "")
                {
                    s.Host.Add(New(54, "est", "900", "Fly"));
                    s.Guest.Add(New(guestEndsAt, "est", "900", guestEnd));
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind is "est" or "ene") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // fault-dropout-8s-on-death-rejoin of 2026-12-27: in a long run the missing hops of a few seconds are a small part of all.
        [Test]
        private static void DovesThatStandStillForAWhileAreReported()
        {
            foreach (var (what, stillFrom, clean) in new[] { ("all the time as on the host", 999, true), ("for eight seconds", 60, false) })
            {
                var s = new Session();
                for (int bird = 0; bird < 10; bird++)
                {
                    string id = (900 + bird).ToString();
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(New(1, "esp", id, "Dove", "1.00", "2.00"));
                        for (double t = 2 + bird * 0.05; t < 110; t += 1.5)
                        {
                            if (side == s.Guest && t >= stillFrom && t < stillFrom + 8) continue;
                            side.Add(New(t, "est", id, "Roam"));
                            side.Add(New(t + 0.15, "est", id, "Idle"));
                        }
                    }
                }
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "est") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // floor-places of 2026-12-27, 130.9 s: a pinata hurt and dead 2 ms later. rooms-air-2 2026-12-31_15-23-44, 52.0 s: dead in the next picture, and the one of the blow took 42 ms.
        [Test]
        private static void StarsOfAnEnemyThatDiesAtOnceMayBeMissing()
        {
            foreach (var (what, deadMs, guestDeadMs, stars, slowMs, clean) in new[]
            {
                ("as in the run", 2, 103, 1, 0, true),
                ("it was stunned for a while", 300, 310, 1, 0, false),
                ("it never died on the guest", 2, -1, 1, 0, false),
                ("it died much later on the guest", 2, 900, 1, 0, false),
                ("somebody else was stunned too", 2, 103, 2, 0, false),
                ("in the next picture, a slow one", 37, 43, 1, 42, true),
                ("as long, in several pictures", 37, 43, 1, 0, false),
                ("some pictures after a slow one", 90, 96, 1, 42, false),
                ("in the next picture, but it lived on on the guest", 37, -1, 1, 42, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "est", "900", "Hurt"));
                for (int i = 0; i < stars; i++) s.Host.Add(At0(0, "cos", "90" + (i + 1), "StunEffect", (-200 + i) + ".00", "0.00"));
                s.Host.Add(At0(deadMs, "est", "900", "Dead"));
                if (slowMs > 0) s.Host.Add(At0(slowMs, "feel", "-", "slowMs", slowMs + ".00"));
                if (guestDeadMs >= 0) s.Guest.Add(At0(guestDeadMs, "est", "900", "Dead"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // memory-floors 2027-01-01_05-40-37, 128.2 s: a golem's first step came in the frame in which it struck, and the guest's struck two frames before that step.
        [Test]
        private static void TheStepThatEndsAGolemsWalkMayBeMissing()
        {
            foreach (var (what, clip, sound, hostMs, guestMs, guestX, next, stepMs, clean) in new[]
            {
                ("as in the run", "RunRight", "HeavyFootstep", "265", "233", "-199.95", "Attack", 2, true),
                ("the copy had walked as far", "RunRight", "HeavyFootstep", "265", "265", "-199.95", "Attack", 2, false),
                ("the copy ended its walk long before", "RunRight", "HeavyFootstep", "265", "200", "-199.95", "Attack", 2, false),
                ("no step", "RunRight", "ImpactEarth", "265", "233", "-199.95", "Attack", 2, false),
                ("another picture", "AttackDown", "HeavyFootstep", "265", "233", "-199.95", "Attack", 2, false),
                ("the copy stood elsewhere", "RunRight", "HeavyFootstep", "265", "233", "-198.00", "Attack", 2, false),
                ("the copy did something else", "RunRight", "HeavyFootstep", "265", "233", "-199.95", "Idle", 2, false),
                ("a step in the middle of the walk", "RunRight", "HeavyFootstep", "265", "233", "-199.95", "Attack", -150, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                foreach (var (screen, ms, x, then, at) in new[] { (s.Host, hostMs, "-200.00", "Attack", 0), (s.Guest, guestMs, guestX, next, 72) })
                {
                    screen.Add(At0(-3000, "esp", "900", "NeutralGolem", x, "0.00"));
                    screen.Add(At0(at - 285, "est", "900", "Chase"));
                    screen.Add(At0(at, "ene", "900", x, "0.00", "68", "Chase", "1", "RunRight"));
                    screen.Add(At0(at, "est", "900", then));
                    screen.Add(At0(at + 4, "pic", "e900", clip, "0.00", "0.24", ms, ms, "0.00", "1017"));
                }
                s.Host.Add(At0(stepMs, "cos", "901", "DustEmitter", "-200.00", "0.00"));
                s.Host.Add(At0(stepMs, "snd", "902", sound, "-200.00", "0.00", "1", "0", "0"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // rooms-air-2 at 120 pictures a second, 2026-12-31_16-09-27, 46.2 s; rooms-ice-1 11-18-37, 24.2 s.
        [Test]
        private static void SlamOfACoffinThatDiesWithItMayBeMissing()
        {
            foreach (var (what, prefab, effect, x, hostAt, guestAt, slamMs, guestDeadMs, clean) in new[]
            {
                ("as in the run", "Coffin", "FloorCrater", "-200.00", "0.51", "0.48", 4, -36, true), ("its dust", "Coffin", "DustEmitter", "-200.00", "0.51", "0.48", 4, -36, true),
                ("the copy had come to it too", "Coffin", "FloorCrater", "-200.00", "0.51", "0.52", 4, -36, false), ("the copy was far behind", "Coffin", "FloorCrater", "-200.00", "0.51", "0.30", 4, -36, false),
                ("the host's slammed long before", "Coffin", "FloorCrater", "-200.00", "0.60", "0.48", -200, -36, false), ("elsewhere", "Coffin", "FloorCrater", "-198.00", "0.51", "0.48", 4, -36, false),
                ("the copy lived on", "Coffin", "FloorCrater", "-200.00", "0.51", "0.48", 4, 900, false), ("another enemy", "Ghoul", "FloorCrater", "-200.00", "0.51", "0.48", 4, -36, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                foreach (var (screen, at, deadMs) in new[] { (s.Host, hostAt, 0), (s.Guest, guestAt, guestDeadMs) })
                {
                    screen.Add(At0(-3000, "esp", "900", prefab, "-200.00", "0.00"));
                    screen.Add(At0(-1000, "ene", "900", "-200.00", "0.00", "190", "Attack", "1", "AttackDown"));
                    screen.Add(At0(deadMs, "est", "900", "Dead"));
                    screen.Add(At0(deadMs + 5, "pic", "e900", "AttackDown", "0.00", at, "960", "960", "1.00", "2000"));
                }
                s.Host.Add(At0(slamMs, "cos", "901", effect, x, "0.00"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // moments-random 2026-12-29_03-12-18, 286.6 s: one blow stuns and freezes, and the stars are over in the frame in which they began.
        [Test]
        private static void StarsOfAnEnemyFrozenByTheSameBlowMayBeMissing()
        {
            foreach (var (what, frozenMs, guestFrozenMs, clean) in new[]
            {
                ("as in the run", 1, 44, true), ("it was stunned for two pictures", 33, 60, false), ("it never froze on the guest", 1, -1, false),
            })
            {
                var s = new Session();
                Ev At0(int ms, string kind, string key, params string[] f) => New(50 + ms / 1000.0, kind, key, f);
                s.Host.Add(At0(0, "est", "900", "Hurt"));
                s.Host.Add(At0(0, "cos", "901", "StunEffect", "-200.00", "0.00"));
                s.Host.Add(At0(frozenMs, "est", "900", "Frozen"));
                if (guestFrozenMs >= 0) s.Guest.Add(At0(guestFrozenMs, "est", "900", "Frozen"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // last-shots 2026-12-28_02-55-11, 385.4 s: frozen and struck out of the ice 16 ms later. The guest only showed how it broke, until package FROZENAGAIN.
        [Test]
        private static void IceOfAMomentIsMissedOnTheGuest()
        {
            foreach (var (what, brokeMs, there, x, clean) in new[]
            {
                ("broken at once", 16, true, "0.00", false), ("there long enough to be told", 200, true, "0.00", false),
                ("no ice broke on the guest", 16, false, "0.00", false), ("another ice broke there", 16, true, "9.00", false),
            })
            {
                var s = new Session();
                s.Host.Add(New(50, "cos", "900", "FrozenOverlay", "-200.00", "0.00"));
                s.Host.Add(New(50 + brokeMs / 1000.0, "snd", "900", "IceBreak", "0.00", "-0.30", "1", "0"));
                if (there) s.Guest.Add(New(50.03 + brokeMs / 1000.0, "snd", "900", "IceBreak", x, "0.00", "1", "0"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // run-over-wait of 2026-12-28, 33.1 s: both wizards fell in one frame, and the first had a ghost for a moment.
        [Test]
        private static void TheGhostOfALostRunMayBeMissing()
        {
            foreach (var (what, otherFallsMs, upMs, clean) in new[]
            {
                ("both fell at once", 2, -1, true),
                ("the other fell a second later", 1000, -1, false),
                ("the other never fell", -1, -1, false),
                ("the other got up again with an item", 2, 2000, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wiz" && e.T >= At(60) && e.T < At(69)); // until the next floor
                    for (int ms = 0; ms < 6000; ms += 100)
                        for (int slot = 0; slot < 2; slot++)
                        {
                            bool dead = slot == 0 || (otherFallsMs >= 0 && ms + 5 >= otherFallsMs && (upMs < 0 || ms < upMs));
                            side.Add(New(60.005 + ms / 1000.0, "wiz", slot.ToString(), "0.00", "0.00", dead ? "0" : "100", dead ? "Dead" : "Idle", "1"));
                        }
                }
                s.Host.Add(New(60.004, "cos", "901", "Ghost.-", "0.00", "0.00"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: {c.Mismatches.FirstOrDefault(m => m.Kind == "cos")?.Text}");
            }
        }

        // The guest made one homing missile more than the host and ended it when it heard of that.
        [Test]
        private static void AShotThatTheGuestTookBackInTimeIsCounted()
        {
            foreach (var (what, shownSec, name, clean) in new[]
            {
                ("in time", 0.3, "HomingMissile", true),
                ("seen too long", 1.5, "HomingMissile", false),
                ("another shot", 0.3, "Fireball", false),
                ("never taken back", -1, "HomingMissile", false),
                ("it had ended by itself", 0.3, "HomingMissile", false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(50, "prj", "900", "w0", "HomingMissile", "1.00", "2.00"));
                string there = what == "it had ended by itself" ? "ended" : "there";
                if (shownSec > 0) s.Guest.Add(New(50 + shownSec, "back", "w0", name, Session.N(shownSec), there));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "prj") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
                T.Check(c.ShotsTakenBack.Count == (clean ? 1 : 0), $"{what}: {c.ShotsTakenBack.Count} shots counted");
            }
        }

        // enemies-wind of 2026-12-27, 110.1 s: a blow ended the volley of the host's enemy, and the guests' copies had fired once more.
        [Test]
        private static void OnlyTheArrowsOfAnEnemyThatWentOutAgainAreCounted()
        {
            foreach (var (what, wentOut, from, clean) in new[]
            {
                ("both went out", 2, "e900", true), ("one flew on", 1, "e900", false), ("those of another enemy went out", 2, "e901", false),
            })
            {
                var s = new Session();
                foreach (string x in new[] { "1.00", "2.00" }) s.Guest.Add(New(50, "prj", "900", "e900", "Arrow", x, "2.00"));
                for (int i = 0; i < wentOut; i++) s.Guest.Add(New(50.04, "back", from, "Arrow", "0.04", "0.00"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "prj") != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // What a player could have seen of it stays a difference.
        [Test]
        private static void AnEnemyShotThatWasSeenOrHadFlownStaysADifference()
        {
            foreach (var (what, shown, flown, clean) in new[] { ("gone at once", "0.00", "0.00", true), ("at the limit", "0.05", "1.00", true),
                                                                ("seen too long", "0.06", "0.00", false), ("flown away", "0.03", "1.20", false) })
            {
                var s = new Session();
                s.Guest.Add(New(50, "prj", "900", "e900", "IceArrow", "1.00", "2.00"));
                s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "back", "e900", "IceArrow", shown, flown));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, what);
            }
        }

        // helpers 2026-12-28_04-43-16, 277.6 s: the test let the guest hear of the death 0.1 s late, and the shot was there for 70 ms.
        [Test]
        private static void AShotOfOneWhoseDeathTheTestHeldBackMayBeThereThatMuchLonger()
        {
            foreach (var (what, shown, from, to, ms, key, clean, flown) in new[]
                     {
                         ("held back", "0.07", 45.0, 55.0, "100", "death", true, "1.80"), ("flown further than any shot can", "0.07", 45.0, 55.0, "100", "death", false, "3.00"), ("too long even so", "0.17", 45.0, 55.0, "100", "death", false, "1.80"),
                         ("not said", "0.07", 0.0, 0.0, "", "", false, "1.80"), ("over before", "0.07", 45.0, 49.0, "100", "death", false, "1.80"),
                         ("never over", "0.07", 45.0, 0.0, "100", "death", false, "1.80"), ("only later", "0.07", 51.0, 55.0, "100", "death", false, "1.80"),
                         ("said of too much", "0.17", 45.0, 55.0, "900", "death", false, "1.80"), ("something else", "0.07", 45.0, 55.0, "100", "stun", false, "1.80")
                     })
            {
                var s = new Session();
                if (from > 0) s.Guest.Add(New(from, "apart", key, ms, "1"));
                if (to > 0) s.Guest.Add(New(to, "apart", key, ms, "0"));
                s.Guest.Add(New(50, "prj", "900", "e900", "FireMinionProjectile", "1.00", "2.00"));
                s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "back", "e900", "FireMinionProjectile", shown, flown));
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, what);
            }
        }

        // last-shots 19-04-23, 49.6 s: the frost archer turned as it began; the guest had drawn one shard, 43 ms before it heard.
        [Test]
        private static void AShardDrawnForAMomentAndNotedAsGoneIsNoDifference()
        {
            foreach (bool noted in new[] { true, false })
            {
                var s = new Session();
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.05) })
                    for (int i = 0; i < 5; i++) side.Add(New(49.1 + 0.1 * i + late, "prj", (80 + i).ToString(), "e900", "IceArrow", "0.12", "4.00"));
                s.Guest.Add(New(49.582, "prj", "85", "e900", "IceArrow", "0.12", "3.95"));
                if (noted) s.Guest.Add(New(49.625, "back", "e900", "IceArrow", "0.04", "0.00"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "prj") != noted, $"noted: {noted}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // fault-lossy-5 of 2026-12-27, 72.3 s: frozen on the host after the fourth shot, on a guest 64 ms later and 13 ms after a fifth.
        [Test]
        private static void AShotOfAFrozenWizardMustBeTakenBack()
        {
            foreach (bool back in new[] { true, false })
            {
                var s = new Session(slot: 2);
                long t = Find(s.Host, "wst", "1", 50, "Run").T;
                foreach (var (side, late) in new[] { (s.Host, 0), (s.Guest, 64) })
                {
                    side.RemoveAll(e => e.Kind == "prj" && e.F[0] == "w1" && e.T >= t && e.T < t + 1500);
                    Replace(side, "1", t, (0, "Idle"), (100, "ShootFireArc"), (600 + late, "Frozen"));
                    side.Add(New((t + 500 - Session.T0) / 1000.0, "prj", "0", "w1", "FireArc", "1.00", "2.00"));
                }
                s.Guest.Add(New((t + 651 - Session.T0) / 1000.0, "prj", "0", "w1", "FireArc", "1.00", "2.00"));
                if (back) s.Guest.Add(New((t + 664 - Session.T0) / 1000.0, "back", "w1", "FireArc", "0.013"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "prj") != back, $"taken back: {back}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // A volley every 150 ms, on the guest at first 190 ms later: nearer to the host's next one.
        [Test]
        private static void ALateVolleyIsNotTakenForTheNextOne()
        {
            foreach (int lost in new[] { -1, 9 })
            {
                var s = new Session();
                for (int volley = 0; volley < 20; volley++)
                    for (int arrow = 0; arrow < 3; arrow++)
                    {
                        s.Host.Add(New(50 + volley * 0.15, "prj", "0", "-", "IceArrow", "1.00", "2.00"));
                        if (volley != lost) s.Guest.Add(New(50 + volley * 0.15 + (volley < 3 ? 0.19 : 0.16), "prj", "0", "-", "IceArrow", "1.00", "2.00"));
                    }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "prj").ToList();
                T.Check(found.Count == (lost < 0 ? 0 : 3), $"volley {lost} lost: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // 0.13 s apart and 0.12 s late: each is nearer to the host's next one. The lost one is named at its own time.
        [Test]
        private static void ALostVolleyOfAFastSeriesIsNamedAtItsTime()
        {
            var s = new Session();
            foreach (var e in s.Guest.Where(e => e.Kind == "est")) e.T += 100;
            for (int volley = 0; volley < 20; volley++)
            {
                s.Host.Add(New(50 + volley * 0.13, "prj", "0", "-", "IceArrow", "1.00", "2.00"));
                if (volley != 19) s.Guest.Add(New(50.12 + volley * 0.13, "prj", "0", "-", "IceArrow", "1.00", "2.00"));
            }
            var found = Compare(s).Mismatches.Where(m => m.Kind == "prj").ToList();
            T.Check(found.Count == 1 && found[0].T == At(50 + 19 * 0.13), $"{found.Count} mismatches: {found.FirstOrDefault()?.T - At(50)} ms after the first volley");
        }

        [Test]
        private static void AVolleyBeyondTheLimitIsCaught()
        {
            var s = new Session();
            foreach (var (list, at) in new[] { (s.Host, 50.0), (s.Guest, 52.5) })
                for (int volley = 0; volley < 5; volley++) list.Add(New(at + volley * 0.15, "prj", "0", "-", "IceArrow", "1.00", "2.00"));
            T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj"), "2.5 s late: not caught");
        }

        // A dove that leaves the floor far from everybody is gone one frame after it enters "Fall".
        [Test]
        private static void AStateOfTheLastFrameMayBeMissing()
        {
            foreach (var (ms, clean) in new[] { (10, true), (400, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01, "est", "900", "Idle"));
                    list.Add(New(52, "est", "900", "Roam"));
                    list.Add(New(54 + ms / 1000.0, "edie", "900"));
                }
                s.Host.Add(New(54, "est", "900", "Fall"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est") != clean, $"gone after {ms} ms: clean should be {clean}");
                s.Guest.Add(New(54.01, "est", "900", "Fall"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "est"), $"gone after {ms} ms, shown on both: false alarm");
            }
        }

        private static Ev State(long at, string slot, string state) => new Ev { T = at, Kind = "wst", Key = slot, F = new[] { state, "-" } };

        private static void Replace(List<Ev> side, string slot, long from, params (int Ms, string State)[] states)
        {
            // The pictures belonged to the states that go.
            side.RemoveAll(e => (e.Kind == "wst" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T >= from - 100 && e.T < from + 1500);
            side.AddRange(states.Select(s => State(from + s.Ms, slot, s.State)));
        }

        // Another player's volley: the host fires four, the blow comes one shot sooner on the guest. The guest's
        // are all a little late, so the host's first one is the furthest from any of them.
        [Test]
        private static void TheBlowTakesTheLastShotOfAnyVolley()
        {
            foreach (var (hurt, gap, flies, clean) in new[] { ("Hurt", 16, 5, true), ("Dead", 16, 5, true), ("Hurt", 16, 400, false), ("Hurt", 300, 5, false), ("Run", 16, 5, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev Arc(long at, int i) => new Ev { T = at, Kind = "prj", Key = "90" + i, F = new[] { "w0", "FireArc", "1.00", "2.00" } };
                for (int i = 0; i < 4; i++) s.Host.Add(Arc(t + i * 100, i));
                for (int i = 0; i < 3; i++) s.Guest.Add(Arc(t + 80 + i * 100, i));
                s.Host.Add(State(t + 300 + gap, "0", hurt));
                s.Host.Add(new Ev { T = t + 300 + gap, Kind = "hit", Key = "w0", F = new[] { "5", "0", "e1" } });
                s.Host.Add(new Ev { T = t + 300 + gap + flies, Kind = "went", Key = "p903", F = new[] { "1.00", "2.00" } });
                s.Guest.Add(State(t + 320 + gap, "0", hurt));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, $"{hurt} {gap} ms after the last shot, which is gone {flies} ms after that: clean should be {clean}");
            }
        }

        // Measured: a wizard that stops and starts. What lasts a little over 50 ms on one screen and a little less
        // on the other is a glimpse only there, and what is left does not fit. A cast in between is a real difference.
        [Test]
        private static void AGlimpseOnOneSideOnlyKeepsTheOrder()
        {
            foreach (bool differs in new[] { false, true })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Hurt"), (204, "Idle"), (214, "Run"), (272, "Idle"), (344, "Run"), (378, "Idle"), (483, "Run"), (543, "Idle"), (830, "Slash"), (1100, "Idle"));
                Replace(s.Guest, "0", t, (118, "Hurt"), (329, "Idle"), (341, "Run"), (392, "Idle"), (456, "Run"), (482, "Idle"), (592, differs ? "Slash" : "Run"), (650, "Idle"), (948, "Slash"), (1200, "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") == differs, $"differs {differs}");
            }
        }

        // The guest's own wizard goes from the stun into its next swing; the host's walks for a moment between them.
        [Test]
        private static void OwnWizardNeedNotShowAShortWalkAfterAStun()
        {
            foreach (var (slot, walk, slower, clean) in new[] { ("1", 100, 100, true), ("0", 100, 100, false), ("1", 420, 100, false), ("1", 420, 2000, false) })
            {
                var s = new Session { SlowerMs = slower };
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                Replace(s.Host, slot, t, (0, "Hurt"), (200, "Run"), (200 + walk, "Slash"), (900, "Idle"));
                Replace(s.Guest, slot, t + 40, (0, "Hurt"), (200, "Slash"), (900, "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"slot {slot}, {walk} ms, {slower} ms slower: clean should be {clean}");
            }
        }

        // A third swing that a blow ends at once on the host. One that lasted is a mismatch, and so is one that
        // only the guest shows.
        [Test]
        private static void ASwingThatABlowEndsAtOnceMayBeMissing()
        {
            foreach (var (lasted, onHost, clean) in new[] { (9, true, true), (120, true, false), (120, false, false) })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                var three = new[] { (0, "Run"), (100, "Slash"), (290, "Slash"), (480, "Slash"), (480 + lasted, "Hurt"), (900, "Idle") };
                var two = new[] { (0, "Run"), (209, "Slash"), (392, "Slash"), (573, "Hurt"), (900, "Idle") };
                Replace(s.Host, "0", t, onHost ? three : two);
                Replace(s.Guest, "0", t, onHost ? two : three);
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{lasted} ms, on the host {onHost}: clean should be {clean}");
            }
        }

        private static Session InTheArena()
        {
            var s = new Session();
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "scene" && e.F[0] == "Floor1")) e.F[0] = "PvPArena";
            return s;
        }

        [Test]
        private static void PausedForAMomentAtARematch()
        {
            foreach (var (arena, ms, healed, clean) in new[] { (true, 60, true, true), (true, 160, true, false), (true, 60, false, false), (false, 60, true, false) })
            {
                var s = arena ? InTheArena() : new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Slash"), (300, "Paused"), (300 + ms, "Idle"), (900, "Run"));
                Replace(s.Guest, "0", t, (0, "Slash"), (330, "Idle"), (900, "Run"));
                foreach (var side in healed ? new[] { s.Host, s.Guest } : new List<Ev>[0])
                    side.AddRange(new[] { (-500, "40"), (340, "100") }.Select(x => new Ev { T = t + x.Item1, Kind = "hp", Key = "w0", F = new[] { x.Item2 } }));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"arena {arena}, {ms} ms, healed {healed}: clean should be {clean}");
            }
        }

        // fallen-press-versus 2026-12-27_16-31-38, 30.8 s: slot 0 had won unhurt; the health came back to the one who had fallen.
        [Test]
        private static void PausedForAMomentAfterAnUnhurtWin()
        {
            foreach (var (what, arena, healedAt, clean) in new[]
            {
                ("the other gets up as the pause ends", true, 360, true), ("nobody gets health back", true, -1, false),
                ("the other gets some later", true, 800, false), ("not in the arena", false, 360, false),
            })
            {
                var s = arena ? InTheArena() : new Session();
                long t = Find(s.Host, "wst", "0", 50, "Run").T;
                Replace(s.Host, "0", t, (0, "Slash"), (300, "Paused"), (360, "Idle"), (900, "Run"));
                Replace(s.Guest, "0", t, (0, "Slash"), (330, "Idle"), (900, "Run"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(new Ev { T = t - 500, Kind = "hp", Key = "w1", F = new[] { "40" } });
                    if (healedAt >= 0) side.Add(new Ev { T = t + healedAt, Kind = "hp", Key = "w1", F = new[] { "100" } });
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "wst") != clean, $"{what}: clean should be {clean}");
            }
        }

        // Its kind has 50, the host gave it 25. The guest hears that before or after it first records where it stands.
        [Test]
        private static void ANewEnemyMayHaveTheHealthOfItsKindUntilTheHostsFirstNews()
        {
            foreach (var (news, stands, clean, frameMs) in new[] { (97, 115, true, 0), (61, 15, true, 0), (110, 15, false, 0), (300, 115, false, 0), (0, 115, false, 0), (110, 15, true, 104), (300, 115, false, 104) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e900" : "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "Orb", "1.00", "2.00"));
                    for (int ms = stands; ms < 3000; ms += 100) side.Add(E(t + ms, "ene", "1.00", "2.00", "25", "Idle"));
                    side.Add(E(t + 3000, "edie"));
                }
                s.Host.Add(E(t, "hp", "25"));
                s.Guest.Add(E(t, "hp", "50"));
                if (news > 0) s.Guest.Insert(s.Guest.FindIndex(e => e.T > t + news), E(t + news, "hp", "25"));
                if (frameMs > 0) s.Guest.Insert(s.Guest.FindIndex(e => e.T > t + news + 10), new Ev { T = t + news + 10, Kind = "feel", Key = "-", F = new[] { "frameMs", frameMs.ToString() } });
                var found = Compare(s).Mismatches.Where(m => m.Kind == "hp").ToList();
                T.Check(found.Count > 0 != clean, $"news after {news} ms, a frame of {frameMs}, stands after {stands}: clean should be {clean}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // last-shots-2+fps120 2026-12-31_19-51-39, 303.2 s. The news of an enemy that came during play carries its health (O910), so it has it from the start.
        [Test]
        private static void AnEnemyThatCameDuringPlayHasTheHostsHealthAtOnce()
        {
            foreach (var (id, own, clean) in new[] { ("16484", "140", false), ("16484", "5", true), ("16383", "140", true) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e" + id : id, F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "Rogue", "1.00", "2.00"));
                    for (int ms = 15; ms < 3000; ms += 100) side.Add(E(t + ms, "ene", "1.00", "2.00", "5", "Idle"));
                    side.Add(E(t + 3000, "edie"));
                }
                s.Host.Add(E(t, "hp", "5"));
                s.Guest.Add(E(t, "hp", own));
                if (own != "5") s.Guest.Insert(s.Guest.FindIndex(e => e.T > t + 60), E(t + 60, "hp", "5"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "hp") != clean, $"{id} with {own} for 60 ms: clean should be {clean}");
            }
        }

        // rooms-earth-1 2026-12-27_15-36-56: a Dove's copy is gone in the frame it dies, and enemies killed 26 ms before the
        // host loads the next floor are never heard of by the guest.
        [Test]
        private static void TheHealthOfADyingEnemyNeedNotReachZero()
        {
            // dies: the guest's copy dies. paused, scene: ms after the death at which the host pauses its wizards and enters a scene.
            foreach (var (dies, paused, scene, clean) in new[]
                     { (true, 0, 0, true), (false, 0, 0, false), (false, 66, 280, true), (false, 300, 540, false), (false, 26, 0, false),
                       // rooms-air-2 2026-12-29_16-33-04: 74 ms after the last blow. A copy dies up to 0.15 s late.
                       (false, 99, 380, true), (false, 200, 480, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e900" : "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "Orb", "1.00", "2.00"));
                    for (int ms = 0; ms < 3000; ms += 100) side.Add(E(t + ms, "ene", "1.00", "2.00", "25", "Idle"));
                    side.Add(E(t, "hp", "25"));
                    if (scene > 0) side.Add(New((t + 3000 + scene - At(0)) / 1000.0, "scene", "-", "Ice"));
                }
                s.Host.Add(E(t + 3000, "hp", "0"));
                s.Host.Add(E(t + 3025, "edie"));
                if (dies) s.Guest.Add(E(t + 3040, "edie"));
                if (paused > 0) s.Host.Add(new Ev { T = t + 3000 + paused, Kind = "wst", Key = "0", F = new[] { "Paused", "-" } });
                var found = Compare(s).Mismatches.Where(m => m.Kind == "hp").ToList();
                T.Check(found.Count > 0 != clean, $"dies {dies}, paused {paused}, scene {scene}: clean should be {clean}");
            }
        }

        // playthrough-lightning 2026-12-27_12-26-45, enemy 16753: at 0 for 1.3 s, 25 again 24 ms before it was gone.
        [Test]
        private static void AnEnemyMayGetItsHealthBackInTheMomentItVanishes()
        {
            // back: ms before its death at which the host's enemy has its health back. zero: whether the guest hears of the 0.
            foreach (var (back, zero, clean) in new[] { (24, true, true), (1500, true, false), (24, false, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e900" : "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "Orb", "1.00", "2.00"));
                    side.Add(E(t, "hp", "25"));
                    if (side == s.Host || zero) side.Add(E(t + 500, "hp", "0"));
                    side.Add(E(t + 4000, "edie"));
                }
                s.Host.Add(E(t + 4000 - back, "hp", "25"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "hp").ToList();
                T.Check(found.Count > 0 != clean, $"back {back} ms before its death, the guest at 0 {zero}: clean should be {clean}");
            }
        }

        // playthrough-hard 2026-12-27_15-12-29, 160.2 s: the orb was hit as it appeared and burst in the same moment, 6 of its 25
        // health gone. A blow that kills leaves none, and the guest must show that.
        [Test]
        private static void AnOrbMayBurstBeforeItsHealthArrives()
        {
            foreach (var (left, before, dies, clean) in new[] { ("19", 8, true, true), ("19", 1500, true, false), ("0", 8, true, true), ("0", 8, false, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e900" : "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "Orb", "1.00", "2.00"));
                    side.Add(E(t, "hp", "25"));
                    if (dies || side == s.Host) side.Add(E(t + 4000, "edie")); // a copy that lives on must show the 0
                }
                s.Host.Add(E(t + 4000 - before, "hp", left));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "hp") != clean, $"{left} left {before} ms before its death, dies on the guest: {dies}: clean should be {clean}");
            }
        }

        // playthrough-earth 2026-12-27_14-10-38, 899.7 s: the parts of a blob have 35 for a moment, then the host's 65. The host's have 35 later.
        [Test]
        private static void TheFirstHealthOfANewEnemySaysNothingAboutTheOrder()
        {
            foreach (var (second, clean) in new[] { ("65", true), ("80", false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e900" : "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "BlobMini", "1.00", "2.00"));
                    side.Add(E(t + 700, "hp", "45"));
                    side.Add(E(t + 900, "hp", "35"));
                    side.Add(E(t + 3000, "edie"));
                }
                s.Host.Add(E(t, "hp", "65"));
                s.Guest.Add(E(t, "hp", "35"));
                s.Guest.Add(E(t + 60, "hp", second));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "hp") != clean, $"then {second}: clean should be {clean}");
            }
        }

        // playthrough-earth 2026-12-27_14-10-38, 355.2 s: a knight is off the ground as it is killed. The numbers are read four
        // times a second, so only one side has that.
        [Test]
        private static void ANumberFromTheLastMomentOfAnEnemyMayBeMissing()
        {
            foreach (var guests in new[] { false, true })
                foreach (var (before, clean) in new[] { (100, true), (450, true), (700, false), (2500, false) })
                {
                    var s = new Session();
                    long t = At(50);
                    Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "num" ? "e900" : "900", F = f };
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(E(t, "esp", "Knight", "1.00", "2.00"));
                        side.Add(E(t, "num", "airborneStat", "0"));
                        side.Add(E(t + 8000, "edie"));
                    }
                    (guests ? s.Guest : s.Host).Add(E(t + 8000 - before, "num", "airborneStat", "1"));
                    T.Check(Compare(s).Mismatches.Any(m => m.Kind == "num") != clean, $"{before} ms before its death, the guest's {guests}: clean should be {clean}");
                }
        }

        // enemies-super-1 13-03-26, 126.5 s: a summoned rogue has 5. The guest's had 150, then 180 for the difficulty, then 5.
        [Test]
        private static void ANewEnemyMayShowTwoHealthsUntilTheHostsFirstNews()
        {
            foreach (var (news, clean) in new[] { (71, true), (160, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = kind == "hp" ? "e900" : "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t, "esp", "Rogue", "1.00", "2.00"));
                    for (int ms = 15; ms < 3000; ms += 100) side.Add(E(t + ms, "ene", "1.00", "2.00", "5", "Idle"));
                    side.Add(E(t + 3000, "edie"));
                }
                s.Host.Add(E(t, "hp", "5"));
                s.Guest.Add(E(t, "hp", "150"));
                s.Guest.Add(E(t + 19, "hp", "180"));
                s.Guest.Add(E(t + news, "hp", "5"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "hp") != clean, $"news after {news} ms: clean should be {clean}");
            }
        }

        // enemies-super-1 13-03-26, 42.3 s: the super archer laid an arrow on its bow and went on to another attack after 8 ms.
        [Test]
        private static void AnArrowThatWasOnlyLaidOnTheBowMayBeMissing()
        {
            foreach (var (left, clean) in new[] { (8, true), (900, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t - 5000, "esp", "SuperArcher", "1.00", "2.00"));
                    side.Add(E(t - 20, "est", "Attack"));
                    side.Add(E(t + left, "est", "SuperArcherSpreadShot"));
                }
                s.Host.Add(E(t, "prj", "e900", "ArrowLarge", "1.00", "2.00"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, $"left after {left} ms: clean should be {clean}");
            }
        }

        // attack-meets 2026-12-28_16-14-50, 344.1 s: both screens laid the arrow on the bow, and on the host the next attack began in the same millisecond. The one of the
        // two that was written first came first.
        [Test]
        private static void AnArrowLaidOnTheBowInTheMillisecondOfTheNextAttack()
        {
            foreach (var (stateFirst, there, clean) in new[] { (false, true, true), (false, false, true), (true, false, false), (true, true, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t - 5000, "esp", "SuperArcher", "1.00", "2.00"));
                    side.Add(E(t - 20, "est", "Attack"));
                }
                var (arrow, strafe) = (E(t, "prj", "e900", "ArrowLarge", "1.00", "2.00"), E(t, "est", "SuperArcherStrafeShot"));
                s.Host.AddRange(stateFirst ? new[] { strafe, arrow } : new[] { arrow, strafe });
                if (there) s.Guest.Add(E(t, "prj", "e900", "ArrowLarge", "1.00", "2.00"));
                s.Guest.Add(E(t + 2, "est", "SuperArcherStrafeShot"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, $"the attack first: {stateFirst}, on the guest: {there}: clean should be {clean}");
            }
        }

        // enemies-super 2026-12-27_17-12-55, 31.6 s: a super archer strafes twice. The third arrow came 499 ms before the
        // second strafe on the host and 510 ms on the guest, and so counted there alone.
        [Test]
        private static void AnArrowThatAStrafeShootsCountsWhateverComesNext()
        {
            foreach (bool allThere in new[] { true, false })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = "900", F = f };
                foreach (var (side, late) in new[] { (s.Host, 0), (s.Guest, 11) })
                {
                    side.Add(E(t - 5000, "esp", "SuperArcher", "1.00", "2.00"));
                    side.Add(E(t - 20, "est", "SuperArcherStrafeShot"));
                    for (int n = 0; n < 5; n++)
                        if (side == s.Host || allThere || n != 4) side.Add(E(t + 100 * n - late, "prj", "e900", "BaseArrow", n + ".00", "2.00"));
                    side.Add(E(t + 699, "est", "SuperArcherStrafeShot"));
                }
                T.Check(allThere != Compare(s).Mismatches.Any(m => m.Kind == "prj"), $"all there: {allThere}");
            }
        }

        // playthrough-rush 2026-12-27_15-05-05, 481.2 s: the archer fell 418 ms after it had drawn, on the guest 522 ms.
        // playthrough-loop of the same time, 162.4 s: an ordinary archer fell 39 ms after it had drawn, and no guest showed the arrow.
        [Test]
        private static void ADrawnArrowCountsOnBothScreensOrOnNone()
        {
            foreach (var (arrow, onHost, onGuest, shown, clean) in new[] { ("ArrowLarge", 418, 522, true, true), ("ArrowLarge", 522, 418, true, true),
                ("BaseArrow", 39, 39, false, true), ("BaseArrow", 900, 900, true, true), ("BaseArrow", 900, 900, false, false) })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = "900", F = f };
                foreach (var (side, left) in new[] { (s.Host, onHost), (s.Guest, onGuest) })
                {
                    side.Add(E(t - 5000, "esp", "Archer", "1.00", "2.00"));
                    side.Add(E(t - 20, "est", "Attack"));
                    if (side == s.Host || shown) side.Add(E(t, "prj", "e900", arrow, "1.00", "2.00"));
                    side.Add(E(t + left, "est", "Dead"));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != clean, $"{arrow} {onHost}/{onGuest} ms, on the guest {shown}: clean should be {clean}");
            }
        }

        // playthrough-fire 2026-12-27_17-30-53, 519.8 s: the guest had drawn an arrow 0.4 s before the one that flew on both. That
        // one was taken for the drawn one, and left out on the host alone.
        [Test]
        private static void AnArrowThatFliesIsNotTakenForOneThatWasDrawnBefore()
        {
            foreach (bool there in new[] { true, false })
            {
                var s = new Session();
                long t = At(50);
                Ev E(long at, string kind, params string[] f) => new Ev { T = at, Kind = kind, Key = "900", F = f };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(E(t - 5000, "esp", "Archer", "1.00", "2.00"));
                    foreach (var (at, state) in new[] { (-20, "Attack"), (60, "Hurt"), (360, "Attack"), (1200, "Hurt") }) side.Add(E(t + at, "est", state));
                    if (side == s.Guest) side.Add(E(t, "prj", "e900", "BaseArrow", "1.00", "2.00"));
                    if (side == s.Host || there) side.Add(E(t + 382, "prj", "e900", "BaseArrow", "1.00", "2.00"));
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "prj") != there, $"it flew on the guest: {there}");
            }
        }

        // A blow lands as a spell goes off: only one screen shows the projectile.
        [Test]
        private static void ProjectileOfAnInterruptedSpellMayBeMissing()
        {
            foreach (var (ms, both, flies, clean) in new[] { (30, true, 5, true), (30, true, 400, false), (120, true, 5, false), (30, false, 5, false) })
            {
                var s = new Session();
                long fired = s.Guest.First(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Spark" && e.T > At(50)).T;
                s.Guest.RemoveAll(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Spark" && e.T == fired);
                foreach (var side in both ? new[] { s.Host, s.Guest } : new[] { s.Host })
                {
                    long at = s.Host.Where(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Spark").OrderBy(e => Math.Abs(e.T - fired)).First().T;
                    side.Add(new Ev { T = at + ms, Kind = "wst", Key = "0", F = new[] { "Hurt", "-" } });
                }
                var its = s.Host.Where(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Spark").OrderBy(e => Math.Abs(e.T - fired)).First();
                s.Host.Add(new Ev { T = its.T + ms, Kind = "hit", Key = "w0", F = new[] { "5", "0", "e1" } });
                s.Host.Add(new Ev { T = its.T + ms + flies, Kind = "went", Key = "p" + its.Key, F = new[] { "1.00", "2.00" } });
                int found = Compare(s).Mismatches.Count(m => m.Kind == "prj");
                T.Check(found == (clean ? 0 : 1), $"blow {ms} ms after the projectile, on both {both}, gone {flies} ms after it: {found} mismatches");
            }
        }

        // An effect that belongs to such a spell may be missing with its projectile, but not without it.
        [Test]
        private static void EffectOfAnInterruptedSpellGoesWithItsProjectile()
        {
            foreach (bool shown in new[] { false, true })
            {
                var s = new Session();
                Ev Spark(List<Ev> list, double after) => list.Where(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Spark" && e.T > At(after)).OrderBy(e => e.T).First();
                long at = Spark(s.Host, 50).T;
                if (!shown) s.Guest.Remove(Spark(s.Guest, 50));
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(new Ev { T = at + 30, Kind = "wst", Key = "0", F = new[] { "Hurt", "-" } });
                s.Host.Add(new Ev { T = at + 30, Kind = "hit", Key = "w0", F = new[] { "5", "0", "e1" } });
                s.Host.Add(new Ev { T = at + 32, Kind = "went", Key = "p" + Spark(s.Host, 50).Key, F = new[] { "1.00", "2.00" } });
                s.Host.Add(new Ev { T = at + 1, Kind = "cos", Key = "905", F = new[] { "Burst", "1.00", "2.00" } });
                int found = Compare(s).Mismatches.Count(m => m.Kind == "cos");
                T.Check(found == (shown ? 1 : 0), $"projectile shown {shown}: {found} mismatches");
            }
        }

        [Test]
        private static void PlatinumMayDiffer()
        {
            var s = new Session();
            foreach (var g in s.Guest.Where(e => e.Kind == "gold")) g.F[1] = "77";
            Clean(s, "own platinum");
        }

        [Test]
        private static void RecordingThatStartsMidSceneWorks()
        {
            var s = new Session(150);
            s.Host.RemoveAll(e => e.T < At(45));
            s.Guest.RemoveAll(e => e.T < At(45.4));
            Clean(s, "ring recording");
            s.Guest.RemoveAll(e => e.Kind == "item" && e.F[0] == "-Boots");
            T.Check(Compare(s).Mismatches.Count == 1, "ring recording: the missing item is still caught");
        }

        [Test]
        private static void GuestThatStopsEarlyIsComparedUntilThen()
        {
            var s = new Session(150);
            s.Guest.RemoveAll(e => e.T > At(62));
            Clean(s, "guest recording ends at 62 s");
            var slow = new Session(150);
            slow.Guest.RemoveAll(e => e.T > At(67));
            slow.Host.RemoveAll(e => e.T > At(75));
            Clean(slow, "guest still loading at the end");
        }

        [Test]
        private static void GuestThatJoinsOnAFloorWorks()
        {
            // Connects at 5 s and arrives only on the first floor.
            var s = new Session(150);
            s.Guest.RemoveAll(e => e.T < At(32) && e.F.FirstOrDefault() != "Title");
            Clean(s, "late joiner");
        }

        // It lost the connection on the floor and dials again from there: its recording begins in the
        // host's scene, which joining then loads once more.
        private static Session Rejoined(double joinLoadsAt)
        {
            var s = new Session(150) { ConnectedAt = 36 };
            // It is given what is there; what has passed it never sees.
            long built = At(joinLoadsAt + 0.1);
            s.Guest.RemoveAll(e => e.T < built && !(e.Kind is "hp" or "gold" or "item" or "run" or "esp" or "est"));
            foreach (var e in s.Guest) if (e.T < built) e.T = built;
            s.Guest.Add(New(36, "scene", "-", "Floor1"));
            s.Guest.Add(New(joinLoadsAt, "scene", "-", "Floor1"));
            return s;
        }

        [Test]
        private static void GuestThatJoinsFromTheSameSceneWorks()
        {
            foreach (double loads in new[] { 36.3, 39 })
            {
                var s = Rejoined(loads);
                Clean(s, $"joined again, loaded at {loads}");
                var time = Compare(s).Time;
                T.Check(time.Start == At(loads) && time.End > At(90), $"compared from {time.Start} to {time.End}, loaded at {At(loads)}");
            }
        }

        // menus-hub 2026-12-29_15-10-51: it dialed again from the title screen while the host was in the hub, and 6.6 s later the host went to the title screen
        // itself. The two were paired, though the guest had long left its own, and "nothing to compare" was left of the hub that both were in.
        [Test]
        private static void TheTitleScreenBeforeJoiningIsNotTheOneTheHostComesToLater()
        {
            foreach (double begins in new[] { 9, 9.2 })
            {
                var s = new Session(150) { ConnectedAt = begins };
                Find(s.Host, "scene", "-", 28.5).F[0] = "Title";
                Find(s.Guest, "scene", "-", 5).T = At(begins);
                Find(s.Guest, "scene", "-", 8).T = At(9.3);
                s.Guest.First(e => e.Kind == "scene" && e.F[0] == "Floor1").F[0] = "Title";
                Clean(s, $"dialed again from the title screen at {begins}");
                var time = Compare(s).Time;
                T.Check(time.Start == At(9.3) && time.End > At(90), $"compared from {time.Start} to {time.End}, joined at {At(9.3)}");
                Find(s.Guest, "hp", "w1", 38).F[0] = "41";
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "hp"), "a wrong number after it was not caught");
            }
        }

        // swing-turn 2027-01-01_02-52-53: the guest was in the hub 1.4 s before the host, behind its loading screen, began to record. "Never arrived there", 0.0 s compared.
        private static Session InTheHubFirst(double hub, string name = "PlayerRoom")
        {
            var s = new Session(150) { ConnectedAt = hub - 0.7 };
            s.Host.First(e => e.Kind == "scene").F[0] = "-";
            s.Guest.First(e => e.Kind == "scene").F[0] = "-";
            s.Guest.First(e => e.Kind == "scene").T = At(hub - 0.7);
            var there = s.Guest.First(e => e.Kind == "scene" && e.F[0] == "PlayerRoom");
            (there.T, there.F[0]) = (At(hub), name);
            return s;
        }

        [Test]
        private static void TheGuestMayBeInTheHubBeforeTheHostRecords()
        {
            foreach (double hub in new[] { -1.4, -15, 1 })
            {
                var s = InTheHubFirst(hub);
                var time = Compare(s).Time;
                T.Check(time.Start <= At(1) && time.End > At(90), $"in the hub at {hub}: compared from {time.Start} to {time.End}");
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "scene"), $"in the hub at {hub}: a scene is said to differ");
                Find(s.Guest, "hp", "w1", 38).F[0] = "41";
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "hp"), $"in the hub at {hub}: a wrong number after it was not caught");
            }
            // In another place, or there longer before the host than a load may take: not together before the next floor, as ever.
            foreach (var s in new[] { InTheHubFirst(-1.4, "Floor9"), InTheHubFirst(-19) })
                T.Check(Compare(s).Time.Start >= At(25), $"compared from {Compare(s).Time.Start}, before they were in one place");
            var gone = InTheHubFirst(-1.4, "Title");
            gone.Guest.RemoveAll(e => e.Kind == "scene" && e.T > At(0));
            T.Check(Compare(gone).Mismatches.Any(m => m.Kind == "scene" && m.Text.Contains("never arrived there")), "a guest that never arrives was not caught");
        }

        // moments-random-menus-versus 2026-12-30_13-56-40: the first line of a guest that had dialed again stood 8.4 s before the second, in the time of its last session.
        [Test]
        private static void AFirstLineOfAnotherClockIsNotTheBeginning()
        {
            foreach (var (early, begins) in new[] { (8.4, true), (1.0, false) })
            {
                var s = Rejoined(36.3);
                var plain = Compare(s).Time.Start;
                long first = s.Guest.Where(e => e.Kind != "hdr").Min(e => e.T);
                foreach (var e in s.Guest.Where(e => e.Kind == "hdr")) e.T = first - (long)(early * 1000);
                var c = Compare(s);
                T.Check(!begins || c.Time.Start >= first, $"{early} s before the rest: compared from {c.Time.Start}, the guest was there from {first}, and without it from {plain}");
            }
        }

        // moments-random-menus 2026-12-31_21-12-43, 261.3 and 265.9 s: the beaten boss goes once its player has read the farewell, and under the own menu nobody reads.
        [Test]
        private static void ABeatenBossWaitsForThePlayerUnderTheMenu()
        {
            Session Won(double opens = 52, double closes = 58, string who = "1", double goes = 58.1, double x = 0, bool title = true)
            {
                var s = new Session(150);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    if (title) screen.Add(New(51, "cos", "901", "VictoryTitle", "640.00", "360.00", "-", "-", "-", "-"));
                    screen.Add(New(opens, "apart", "menu", who, "1"));
                    screen.Add(New(closes, "apart", "menu", who, "0"));
                }
                s.Host.Add(New(53.5, "cos", "902", "DustEmitter", "0.00", "45.00", "-", "-", "-", "-"));
                s.Guest.Add(New(goes, "cos", "903", "DustEmitter", x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "45.00", "-", "-", "-", "-"));
                return s;
            }
            bool Told(Session s) => Compare(s).Mismatches.Any(m => m.Kind == "cos" && m.Text.Contains("DustEmitter"));
            T.Check(!Told(Won()), "the farewell under the own menu is told");
            T.Check(Told(Won(title: false)), "nothing was won");
            T.Check(Told(Won(who: "0")), "the menu was another one's");
            T.Check(Told(Won(goes: 62)), "it went long after the menu closed");
            T.Check(Told(Won(x: 3)), "it went at another place");
            T.Check(Told(Won(opens: 40, closes: 45)), "the menu had been closed before");
        }

        [Test]
        private static void SceneLoadedAgainLaterIsNotJoining()
        {
            var s = Rejoined(36.3);
            Find(s.Guest, "scene", "-", 36.1).T = At(60);
            var c = Compare(s);
            T.Check(c.Mismatches.Count > 0 && c.Mismatches[0].Kind == "scene", "a scene loaded again in the middle of play was not caught");
        }

        // ---- one seeded mismatch per rule -----------------------------------------------------------

        [Test]
        private static void WrongHp() => Caught("hp", g => Find(g, "hp", "e2", 39).F[0] = "41",
            "enemy 2 (Knight)", "guest hp 41, host never had 41", "host had");

        [Test]
        private static void MissingHp() => Caught("hp", g => g.Remove(Find(g, "hp", "w1", 38)),
            "wizard in slot 1: host hp 80, guest never showed 80 within 1.0 s (guest had 100 until 79.", "s, then 50)");

        [Test]
        private static void HpInWrongOrder() => Caught("hp",
            g => g.Add(New(39.8, "hp", "w1", "100")), "guest hp 100, host never had 100");

        [Test]
        private static void MissingDeath() => Caught("dead", g => g.Remove(Find(g, "dead", "w0", 0)),
            "At 90.0 s wizard in slot 0: died on the host, on the guest not within 1.0 s");

        [Test]
        private static void LateDeath() => Caught("dead", g => Find(g, "dead", "w0", 0).T = At(92.5),
            "wizard in slot 0: died on the host, on the guest 2.5 s later (limit 1.0 s)");

        [Test]
        private static void DeathOnlyOnGuest() => Caught("dead", g => g.Add(New(50, "dead", "w1")),
            "wizard in slot 1: died on the guest, on the host not within");

        [Test]
        private static void MissingEnemyDeath() => Caught("edie", g => g.Remove(Find(g, "edie", "3", 40)),
            "enemy 3 (Archer): was removed as dead on the host");

        [Test]
        private static void LateState() => Caught("wst", g =>
        {
            foreach (var e in g.Where(e => e.Kind == "wst" && e.Key == "0" && e.T > At(50) && e.T < At(51.9))) e.T += 700;
        }, "At 50.0 s wizard in slot 0: host entered Run, guest", "0.5 s");

        [Test]
        private static void MissingState() => Caught("est", g => g.Remove(Find(g, "est", "4", 40, "Attack")),
            "enemy 4 (Knight): host entered Attack, guest never did");

        [Test]
        private static void SwappedStates() => Caught("wst", g =>
        {
            var run = Find(g, "wst", "0", 50, "Run");
            var fire = Find(g, "wst", "0", 50, "FireballState");
            (run.F, fire.F) = (fire.F, run.F);
        }, "wizard in slot 0:", "in a different order");

        [Test]
        private static void OwnDialogueIsNoDifferenceWhereEverybodyReadsForItself()
        {
            foreach (string scene in new[] { "Tutorial", "Ending", "Epilogue", "Floor1" })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "scene" && e.F[0] == "Floor1")) e.F[0] = scene;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(45) && e.T < At(56));
                    side.Add(New(45.5, "wst", "0", "Idle", "-"));
                    side.Add(New(54, "wst", "0", "Run", "-"));
                }
                s.Guest.Add(New(47, "wst", "0", "Paused", "-"));
                s.Guest.Add(New(50, "wst", "0", "Idle", "-"));
                var found = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
                T.Check(found.Count > 0 == (scene == "Floor1"), scene);
            }
        }

        [Test]
        private static void WrongState() => Caught("est", g => Find(g, "est", "4", 40, "Attack").F[0] = "Jump",
            "host entered Attack, guest entered Jump instead");

        [Test]
        private static void WrongMusic()
        {
            Caught("mus", g => g.RemoveAll(e => e.Kind == "mus" && e.F[0] == "Boss"), "At 86.0 s the guest's music was \"Ice\" for longer than 8.0 s, the host's \"Boss\"");
            Caught("mus", g => Find(g, "mus", "-", 60, "Ice").F[0] = "", "the guest's music was silence");
            var s = new Session();
            s.Guest.Add(New(50, "mus", "-", "Boss"));
            s.Guest.Add(New(55, "mus", "-", "Earth"));
            Clean(s, "other music for a moment");
        }

        private static Ev Heard(double t, string name, string x = "3.00", string y = "4.00", string placed = "1") => New(t, "snd", "900", name, x, y, placed, "0");

        // What the comparison says about sounds, and nothing else may be wrong.
        private static string SoundsOf(Session s)
        {
            var c = Compare(s);
            foreach (var m in c.Mismatches) T.Check(m.Kind is "snd" or "stay", $"{m.Kind}: {m.Text}");
            return string.Join(" / ", c.Mismatches.Select(m => m.Text));
        }

        private static void FailsOnce(string kind, string says, Action<Session> change)
        {
            var s = new Session(100);
            change(s);
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Kind == kind && c.Mismatches[0].Text.Contains(says), $"\"{says}\" is not the one mismatch: "
                + string.Join(" / ", c.Mismatches.Select(m => m.Text)));
            T.Check(c.Warnings.Count == 0, $"{says}: it warns as well");
        }

        // The names of onlyWarn (rules.default.json), and what sounds twice.
        private static void WarnsOnce(string says, Action<Session> change)
        {
            var s = new Session(100);
            change(s);
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 0, $"{says}: {c.Mismatches.FirstOrDefault()?.Text}");
            T.Check(c.Warnings.Count == 1 && c.Warnings[0].Contains(says), $"\"{says}\" is not the one warning: {string.Join(" / ", c.Warnings)}");
        }

        [Test]
        private static void SoundsOfOneScreenOnly()
        {
            FailsOnce("snd", "sound Shatter: 1 of the host's 1 had none on the guest", s => s.Host.Add(New(50, "snd", "900", "Shatter", "3.00", "4.00", "1", "0")));
            WarnsOnce("sound LightFootstep: 1 of the host's 1 had none on the guest", s => s.Host.Add(Heard(50, "LightFootstep")));
            FailsOnce("snd", "sound Shatter: 2 of the guest's 2 had none on the host", s =>
            {
                s.Guest.Add(New(50, "snd", "900", "Shatter", "3.00", "4.00", "1", "0"));
                s.Guest.Add(New(55, "snd", "901", "Shatter", "3.00", "4.00", "1", "0"));
            });
            var own = new Session();
            own.Guest.Add(New(50, "snd", "900", "MenuMove", "3.00", "4.00", "0", "0"));
            Clean(own, "a menu's sound");
            T.Check(Compare(own).Warnings.Count == 0, "a menu's sound is the player's own");
            var other = new Session();
            other.Host.Add(New(50, "snd", "900", "MimicHurt1", "3.00", "4.00", "1", "0"));
            other.Guest.Add(New(50.1, "snd", "900", "MimicHurt2", "3.00", "4.00", "1", "0"));
            Clean(other, "each screen takes any of the numbers");
            T.Check(Compare(other).Warnings.Count == 0, "each screen takes any of the numbers");
        }

        [Test]
        private static void ASoundPlayedTwice()
        {
            void Shatter(List<Ev> list, double t, string key, string x) => list.Add(New(t, "snd", key, "Shatter", x, "4.00", "1", "0"));
            WarnsOnce("sound Shatter: played twice within 0.4 s at one place on the guest, 1 time(s)", s =>
            {
                Shatter(s.Host, 50, "900", "3.00");
                Shatter(s.Guest, 50, "900", "3.00");
                Shatter(s.Guest, 50.2, "901", "3.50");
            });
            // Two of one moment, one of them the host's own wizard's and so without a place: as many as here.
            var alike = new Session();
            alike.Host.Add(Heard(50, "Shatter"));
            alike.Host.Add(Heard(50, "Shatter", "0.00", "0.00", "0"));
            alike.Guest.Add(Heard(50, "Shatter"));
            alike.Guest.Add(Heard(50.1, "Shatter"));
            T.Check(Compare(alike).Warnings.Count == 0, "as many as on the host");
            foreach (string clean in new[] { "the host had two as well", "at two places", "one after the other" })
            {
                var s = new Session();
                Shatter(s.Host, 50, "900", "3.00");
                Shatter(s.Guest, 50, "900", "3.00");
                if (clean == "the host had two as well") Shatter(s.Host, 50.3, "901", "3.00");
                Shatter(s.Guest, clean == "one after the other" ? 50.8 : 50.2, "901", clean == "at two places" ? "9.00" : "3.00");
                T.Check(Compare(s).Warnings.Count == 0, $"{clean}: {string.Join(" / ", Compare(s).Warnings)}");
            }
        }

        [Test]
        private static void ASoundThatStays()
        {
            FailsOnce("stay", "sound AquaBeamLoop went on on the guest for longer than 5.0 s", s =>
            {
                s.Guest.Add(New(44, "stay", "AquaBeamLoop", "1"));
                s.Guest.Add(New(52, "stay", "AquaBeamLoop", "0"));
            });
            var brief = new Session();
            brief.Guest.Add(New(44, "stay", "AquaBeamLoop", "1"));
            brief.Guest.Add(New(47, "stay", "AquaBeamLoop", "0"));
            Clean(brief, "a loop that ends a little late");
        }

        [Test]
        private static void ThingsThatMoveByThemselvesSoundOnEachScreen()
        {
            foreach (var (scene, name, x, fine) in new[]
            {
                ("PlayerRoom", "DoorOpen", "4.00", false), ("PvP", "WoodCreakShort", "0.00", false), ("Tutorial", "CrowdMurmur", "0.00", true), ("Earth", "CrowdMurmur", "0.00", false), ("PlayerRoom", "Broom", "9.00", true),
                ("PlayerRoom", "DoorOpen", "5.00", false), ("Earth", "DoorOpen", "4.00", false), ("Earth", "Broom", "9.00", false),
            })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                    foreach (var e in list.Where(e => e.Kind == "scene" && e.T < At(52) && e.F[0] == "Floor1")) e.F[0] = scene;
                s.Host.Add(Heard(50, name, x, "-11.00"));
                T.Check((SoundsOf(s) == "") == fine, $"{name} at {x} in {scene}: {SoundsOf(s)}");
            }
        }

        // Closing the menu of the relic chest or of the loadouts says "you have something new", to whoever chose it. What a friend picks up has its place.
        [Test]
        private static void TheOwnMenuOfTheRoomSaysWhatIsNew()
        {
            foreach (var (scene, name, placed, fine) in new[] { ("PlayerRoom", "Powerup", "0", true), ("PvP", "Powerup", "0", true),
                ("PlayerRoom", "Powerup", "1", false), ("Earth", "Powerup", "0", false), ("PlayerRoom", "DoorOpen", "0", false), ("PlayerRoom", "BookClose", "0", false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                    foreach (var e in list.Where(e => e.Kind == "scene" && e.T < At(52) && e.F[0] == "Floor1")) e.F[0] = scene;
                string at = placed == "0" ? "0.00" : "4.00";
                s.Host.Add(Heard(50, name, at, at, placed));
                T.Check((SoundsOf(s) == "") == fine, $"{name}, placed {placed}, in {scene}: {SoundsOf(s)}");
            }
        }

        // The recorder says which sounds the own equipment panel made. The same sound of anything else is judged, and one of the panel is no answer to it.
        [Test]
        private static void TheOwnEquipmentPanelIsHeardByItsPlayerOnly()
        {
            foreach (string name in new[] { "MenuOpen", "MenuClose" })
                foreach (bool onHost in new[] { true, false })
                    foreach (var (own, other, fine) in new[] { ("1", "", true), ("0", "", false), ("", "", false), ("0", "0", true), ("0", "1", false), ("1", "1", true) })
                    {
                        Ev Panel(double t, string mark) => mark == "" ? Heard(t, name, "0.00", "0.00", "0") : New(t, "snd", "900", name, "0.00", "0.00", "0", "0", mark);
                        var s = new Session();
                        (onHost ? s.Host : s.Guest).Add(Panel(50, own));
                        if (other != "") (onHost ? s.Guest : s.Host).Add(Panel(50.1, other));
                        T.Check((SoundsOf(s) == "") == fine, $"{name}, {(onHost ? "host" : "guest")} first, marks '{own}' and '{other}': {SoundsOf(s)}");
                    }
        }

        // menus-versus: a round begins while one player's panel is open. Each bar closes as it gets its wizard, which both screens have, and the own one before it.
        [Test]
        private static void ANewRoundClosesThePanelsOfBothScreens()
        {
            foreach (var (onHost, onGuest, fine) in new[] { ("10", "0", true), ("0", "10", true), ("0", "0", true), ("1", "0", false), ("0", "1", false) })
            {
                var s = new Session();
                foreach (var (list, marks) in new[] { (s.Host, onHost), (s.Guest, onGuest) })
                    foreach (char mark in marks) list.Add(New(50, "snd", "900", "MenuClose", "0.00", "0.00", "0", "0", mark.ToString()));
                T.Check((SoundsOf(s) == "") == fine, $"host {onHost}, guest {onGuest}: {SoundsOf(s)}");
            }
        }

        [Test]
        private static void ASoundOfALongFrameIsNotJudged()
        {
            foreach (var (frame, after, fine) in new[] { (1500, 1.0, true), (1500, 4.0, false), (600, 1.0, false) })
            {
                var s = new Session();
                s.Host.Add(New(48, "feel", "-", "hitchMs", frame.ToString()));
                s.Host.Add(Heard(48 + after, "Shatter"));
                var sounds = Compare(s).Mismatches.Where(m => m.Kind == "snd").ToList();
                T.Check((sounds.Count == 0) == fine, $"{after} s after a frame of {frame} ms: {sounds.Count} mismatches");
            }
        }

        [Test]
        private static void ACoinThatWasTakenBackTakesItsSoundWithIt()
        {
            foreach (var (what, sound, at, kind, fine) in new[]
            {
                ("a gem", "Gem", 50.0, "Platinum", true), ("a coin", "Coin", 50.0, "Gold", true), ("health", "Powerup", 50.0, "Health", true),
                ("something else came back", "Gem", 50.0, "Gold", false), ("another moment", "Gem", 50.2, "Platinum", false), ("another sound", "Shatter", 50.0, "Gold", false),
            })
            {
                var s = new Session();
                s.Guest.Add(Heard(at, sound, "0.00", "0.00", "0"));
                s.Guest.Add(New(50.4, "back", "loot", kind, "0.40"));
                T.Check((SoundsOf(s) == "") == fine, $"{what}: {SoundsOf(s)}");
            }
        }

        [Test]
        private static void AShotThatWasTakenBackTakesItsSoundWithIt()
        {
            foreach (var (after, fine) in new[] { (0.0, true), (0.1, true), (0.4, false) })
            {
                var s = new Session();
                s.Guest.Add(New(50, "prj", "9001", "w0", "Arrow", "300.00", "300.00"));
                s.Guest.Add(New(50, "back", "w0", "Arrow", "0.00", "there"));
                s.Guest.Add(Heard(50 + after, "Shatter"));
                T.Check((SoundsOf(s) == "") == fine, $"{after} s after it: {SoundsOf(s)}");
            }
        }

        [Test]
        private static void AWaveThatWasTakenBackTakesItsSoundWithIt()
        {
            foreach (var (what, at, x, shown, fine) in new[]
            {
                ("its snap", 50.0, "0.00", "0.05", true), ("before the wave", 49.9, "0.00", "0.05", false), ("after it", 50.1, "0.00", "0.05", false),
                ("somewhere else", 50.0, "9.00", "0.05", false), ("a wave that was there for longer", 50.0, "0.00", "0.06", false),
            })
            {
                var s = new Session();
                s.Guest.Add(Heard(at, "WindSnap", "0.00", "0.00", "0"));
                s.Guest.Add(New(50.05, "gone", "-", "AirWaveColumn", "WindKnightWindLunge", shown, "1", x, "0.00"));
                T.Check((SoundsOf(s) == "") == fine, $"{what}: {SoundsOf(s)}");
            }
        }

        // A state that a test kept back on the guest on purpose is short there or not at all. No other one, and not for longer than the hold.
        [Test]
        private static void AStateThatTheTestHeldBackMayBeMissing()
        {
            foreach (var (what, enemy, state, at, fine) in new[]
            {
                ("held", "900", "Attack", 50.15, true), ("nothing was held", "", "", 0, false), ("another enemy", "901", "Attack", 50.15, false),
                ("another state", "900", "Chase", 50.15, false), ("too late", "900", "Attack", 50.8, false), ("before it", "900", "Attack", 49.9, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(48, "esp", "900", "Rogue", "1.00", "2.00"));
                    screen.Add(New(48, "est", "900", "Chase"));
                    if (screen == s.Host) screen.Add(New(50, "est", "900", "Attack"));
                    if (screen == s.Guest && enemy != "") screen.Add(New(at, "held", enemy, state));
                    screen.Add(New(50.3, "est", "900", "Hurt"));
                    screen.Add(New(51, "est", "900", "Dead"));
                    screen.Add(New(51, "edie", "900"));
                }
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var said = Compare(s).Mismatches.Where(m => m.Kind == "est").ToList();
                T.Check(said.Count == 0 == fine, $"{what}: {string.Join(" | ", said.Select(m => m.Text))}");
            }
        }

        // The same of where its attack begins: a mimic leaps (2026-12-28_23-41-39, 340.3 s).
        [Test]
        private static void AnAttackThatTheTestHeldBackBeginsElsewhere()
        {
            foreach (var (what, enemy, held, late, y, fine) in new[]
            {
                ("held", "900", 50.07, 0.22, "4.43", true), ("nothing was held", "", 0, 0.22, "4.43", false), ("another enemy", "901", 50.07, 0.22, "4.43", false),
                ("held only later", "900", 50.4, 0.22, "4.43", false), ("held long before", "900", 49, 0.22, "4.43", false), ("further than it can leap", "900", 50.07, 0.22, "1.35", false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(50, "atk", "361", "e900", "NeutralMimicAttack", "0.00", "6.35"));
                s.Guest.Add(New(50 + late, "atk", "370", "e900", "NeutralMimicAttack", "0.00", y));
                if (enemy != "") s.Guest.Add(New(held, "held", enemy, "Attack"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var said = Compare(s).Mismatches.Where(m => m.Kind == "atk").ToList();
                T.Check(said.Count == 0 == fine, $"{what}: {string.Join(" | ", said.Select(m => m.Text))}");
            }
        }

        // The guest's own cast goes off, and the host's wizard was hit before the press could get there.
        [Test]
        private static void AnAttackOfOneScreenTakesItsSoundWithIt()
        {
            foreach (var (what, attack, after, fine) in new[] { ("its sound", true, 0.01, true), ("a later one", true, 0.4, false), ("no attack", false, 0.01, false) })
            {
                var s = new Session();
                s.Host.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) && e.T < At(51.5));
                s.Guest.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) && e.T < At(51.5));
                foreach (var (list, late) in new[] { (s.Host, 0.0), (s.Guest, 0.06) })
                {
                    list.Add(New(50 + late, "wst", "1", "Hurt", "-"));
                    list.Add(New(50.6 + late, "wst", "1", "Idle", "-"));
                }
                if (attack) s.Guest.Add(Strike(50.02, 300, 300, "w1", "WindSlashBasic"));
                s.Guest.Add(Heard(50.02 + after, "Shatter"));
                var c = Compare(s);
                T.Check(c.Mismatches.All(m => m.Kind != "atk"), $"{what}: the attack");
                T.Check(c.Mismatches.All(m => m.Kind != "snd") == fine, $"{what}: {string.Join(" / ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        private static void Enemy2(List<Ev> list, params (double At, string State)[] states)
        {
            list.RemoveAll(e => (e.Kind is "est" or "ene" or "edie" && e.Key == "2" || e.Key == "e2") && e.T > At(49));
            for (double t = 49.1; t < states[states.Length - 1].At; t += 0.1) list.Add(New(t, "ene", "2", "20.00", "0.00", "55", states[0].State));
            foreach (var (at, state) in states) list.Add(New(at, "est", "2", state));
            list.Add(New(states[states.Length - 1].At + 0.002, "edie", "2"));
        }

        // Copies show a blow at once; the host's copy missed.
        [Test]
        private static void ABlowOfTheGuestsCopyMayBeHeard()
        {
            foreach (var (what, sound, after, hostHits, fine) in new[]
            {
                ("the blow", "ImpactAir", 0.0, false, true), ("the host's landed too", "ImpactAir", 0.0, true, false),
                ("another moment", "ImpactAir", 0.1, false, false), ("another sound", "Shatter", 0.0, false, false),
                ("a critical one", "ImpactPhysicalHeavy", 0.0, false, false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(50, "hit", "e2", "10", "0", "w0"));
                if (hostHits) s.Host.Add(New(50.05, "hit", "e2", "10", "0", "w0"));
                s.Guest.Add(Heard(50 + after, sound));
                T.Check((SoundsOf(s) == "") == fine, $"{what}: {SoundsOf(s)}");
            }
        }

        // moments-random 2026-12-30_06-54-01, 145.0 s: an own lunge met a knight here only, and on the host a ball of fire of the same wizard's minion did, for as much.
        [Test]
        private static void ABlowOfTheGuestsCopyIsNoneOfAnotherElement()
        {
            foreach (var (what, theirs, x, fine) in new[]
            {
                ("as recorded", "ImpactFire", "20.00", true), ("the same blow, and it was not heard", "", "20.00", false), ("a fire somewhere else", "ImpactFire", "26.00", false),
                ("only its critical sound", "ImpactPhysicalHeavy", "20.00", false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(50, "hit", "e2", "4", "0", "w0"));
                s.Guest.Add(Heard(50, "ImpactChaos", "20.00", "0.00"));
                s.Host.Add(New(50.016, "hit", "e2", "4", "0", "w0"));
                if (theirs != "") foreach (var side in new[] { s.Host, s.Guest }) side.Add(Heard(50.016, theirs, x, "0.00"));
                var said = Compare(s).Mismatches.Where(m => m.Text.Contains("ImpactChaos")).Select(m => m.Text).ToList();
                T.Check(said.Count == 0 == fine, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // The host's enemy was in a state for so short that no message told of it.
        [Test]
        private static void AStateTooShortToBeToldTakesItsSoundWithIt()
        {
            foreach (var (what, lasted, x, told, fine) in new[]
            {
                ("without a place", 0.017, "", false, false),
                ("17 ms", 0.017, "20.00", false, true), ("not at all", 0.0, "20.00", false, true), ("long enough", 0.2, "20.00", false, false),
                ("somewhere else", 0.017, "30.00", false, false), ("the guest had it too", 0.017, "20.00", true, false),
            })
            {
                var s = new Session();
                Enemy2(s.Host, (49.05, "Idle"), (51, "Attack"), (51 + lasted, "Dead"));
                if (told) Enemy2(s.Guest, (49.05, "Idle"), (51, "Attack"), (51 + lasted, "Dead"));
                else Enemy2(s.Guest, (49.05, "Idle"), (51 + lasted, "Dead"));
                s.Host.Add(x == "" ? Heard(51, "Shatter", "0.00", "0.00", "0") : Heard(51, "Shatter", x, "0.00"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "snd") == fine, $"{what}: {string.Join(" / ", Compare(s).Mismatches.Select(m => m.Text))}");
            }
        }

        // The host's enemy died in its attack; the guest's got further before the news was there.
        [Test]
        private static void WhatADyingEnemyStillDidOnTheGuestIsNoFault()
        {
            foreach (var (what, sound, x, state, fine) in new[]
            {
                ("later in it than the host's came", 51.25, "20.00", "Attack", true), ("just after its death there", 51.6, "20.00", "Attack", true),
                ("the host's came as far", 51.1, "20.00", "Attack", false), ("long after", 52.4, "20.00", "Attack", false),
                ("somewhere else", 51.25, "30.00", "Attack", false), ("in another state", 51.25, "20.00", "Shoot", false),
            })
            {
                var s = new Session();
                Enemy2(s.Host, (49.05, "Idle"), (51, "Attack"), (51.2, "Dead"));
                Enemy2(s.Guest, (49.05, "Idle"), (51, state), (51.3, "Dead"));
                s.Guest.Add(Heard(sound, "Shatter", x, "0.00"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "snd") == fine, $"{what}: {string.Join(" / ", Compare(s).Mismatches.Select(m => m.Text))}");
            }
        }

        // boss-sync 2026-12-28_03-25-01, 16.3 s: the boss died as her sword swung, and on the guest it still touched an ice block.
        [Test]
        private static void TheSwordOfADyingBossReachesFurther()
        {
            foreach (var (what, sound, name, x, state, fine) in new[]
            {
                ("at the sword's reach", 51.25, "ImpactIce", "25.50", "IceBossIceSword", true), ("further", 51.25, "ImpactIce", "26.50", "IceBossIceSword", false),
                ("another sound", 51.25, "Shatter", "25.50", "IceBossIceSword", false), ("another attack", 51.25, "ImpactIce", "25.50", "IceBossIceLance", false),
                ("the host's came as far", 51.1, "ImpactIce", "25.50", "IceBossIceSword", false),
            })
            {
                var s = new Session();
                Enemy2(s.Host, (49.05, "Idle"), (51, state), (51.2, "Dead"));
                Enemy2(s.Guest, (49.05, "Idle"), (51, state), (51.3, "Dead"));
                s.Guest.Add(Heard(sound, name, x, "0.00"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "snd") == fine, $"{what}: {string.Join(" / ", Compare(s).Mismatches.Select(m => m.Text))}");
            }
        }

        [Test]
        private static void RecordingsWithoutSoundAreJudgedAsBefore()
        {
            var s = new Session();
            s.Guest.RemoveAll(e => e.Kind is "snd" or "mus" or "stay");
            Clean(s, "a guest's recording from before");
            T.Check(Compare(s).Warnings.Count == 0, "and no warnings");
        }

        [Test]
        private static void PositionDrift() => Caught("wiz", g =>
        {
            foreach (var e in g.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T > At(45))) e.F[1] = Session.N(e.Num(1) + 40);
        }, "At 45.", "wizard in slot 0: guest shows it at", "units from where the host had it", "limit 1.5");

        [Test]
        private static void EnemyPositionDrift() => Caught("ene", g =>
        {
            foreach (var e in g.Where(e => e.Kind == "ene" && e.Key == "3" && e.T > At(37))) e.F[0] = Session.N(e.Num(0) + 9);
        }, "enemy 3 (Archer): guest shows it at");

        [Test]
        private static void OwnWizardMayBeFurtherOff()
        {
            // 1.8 units beside a wizard that stands still: too far for slot 0, allowed for the guest's own.
            foreach (string slot in new[] { "0", "1" })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == slot)) e.F[0] = "6.80";
                T.Check(Compare(s).Mismatches.Count > 0 == (slot == "0"), $"slot {slot}: wrong limit used");
            }
        }

        [Test]
        private static void WizardMissingOnGuest() => Caught("wiz",
            g => g.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > At(50)), "wizard in slot 0: host shows it, guest does not");

        [Test]
        private static void GhostEnemyOnGuest() => Caught("ene", g =>
        {
            for (double t = 55; t < 60; t += 0.1) g.Add(New(t, "ene", "1", "10.00", "0.00", "55", "Idle"));
        }, "enemy 1 (Archer): guest shows it, host does not");

        // blow-owner 2026-12-27_17-32-13, 38.8 s: the host's knight lived 26 ms, between two samples of its place, the guest's 60 ms.
        [Test]
        private static void AnEnemyThatDiesBetweenTwoSamplesWasThere()
        {
            foreach (var (hostLived, sameId, expected) in new[] { (0.026, true, false), (0.026, false, true), (0.6, true, true) })
            {
                var s = new Session();
                void Lives(List<Ev> side, double from, double until, string id)
                {
                    side.Add(New(from, "esp", id, "Knight", "10.00", "0.00"));
                    side.Add(New(from, "est", id, "Idle"));
                    side.Add(New(until, "edie", id));
                }
                Lives(s.Host, 50, 50 + hostLived, sameId ? "77" : "78");
                Lives(s.Guest, 50.02, 50.05 + hostLived, "77");
                s.Guest.Add(New(50.04, "ene", "77", "10.00", "0.00", "200", "Idle"));
                bool reported = Compare(s).Mismatches.Exists(m => m.Text == "enemy 77 (Knight): guest shows it, host does not");
                T.Check(reported == expected, $"host's lived {hostLived} s, same id {sameId}: {string.Join("; ", Compare(s).Mismatches.Select(m => m.Text))}");
            }
        }

        // playthrough-loop 2026-12-27_14-10-38, 1153.4 s: the host's game drew one frame of 3.2 s. The guest's went on, and all
        // enemies and wizards were "not shown by the host". Without that frame it is a fault.
        [Test]
        private static void OneLongFrameHidesNobody()
        {
            foreach (string frame in new[] { "3000.00", "40.00" })
            {
                var s = new Session();
                s.Host.RemoveAll(e => e.T > At(60) && e.T < At(63) && e.Kind is "wiz" or "ene" or "feel");
                s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= At(63)).MinBy(e => e.T)!.F = new[] { "frameMs", frame };
                bool reported = Compare(s).Mismatches.Exists(m => m.Text.Contains("guest shows it, host does not"));
                T.Check(reported == (frame == "40.00"), $"a frame of {frame} ms: reported {reported}, {string.Join("; ", Compare(s).Mismatches.Select(m => m.Text))}");
            }
        }

        // by-hand 2026-12-27_18-00-34, 154.9 s: the test moved the host's wizard 84 units, and the host's game drew nothing for 579 ms.
        // The guest could not hear of it sooner. If the host's game ran on, or the guest is late after it too, it is a fault.
        [Test]
        private static void NobodyHearsOfAMoveBeforeTheHostsLongFrameIsOver()
        {
            const long From = 60000, Over = 60600;
            foreach (var (wrote, late, clean) in new[] { (false, 100, true), (true, 100, false), (false, 600, false) })
            {
                var s = new Session();
                foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "wiz" && e.Key == "0")) { e.F[0] = "5.00"; e.F[1] = "5.00"; }
                s.Host.RemoveAll(e => e.T > At(60) && e.T < At(60) + Over - From && (!wrote || e.Kind == "wiz"));
                foreach (var e in s.Host.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= At(60) + Over - From)) e.F[0] = "90.00";
                foreach (var e in s.Guest.Where(e => e.Kind == "wiz" && e.Key == "0" && e.T >= At(60) + Over - From + late)) e.F[0] = "90.00";
                if (wrote) s.Host.Add(new Ev { T = At(60) + 400, Kind = "feel", Key = "-", F = new[] { "frameMs", "16.00" } });
                var wrong = Compare(s).Mismatches.Where(m => m.Kind == "wiz").Select(m => m.Text).ToList();
                T.Check(wrong.Count == 0 == clean, $"wrote {wrote}, guest {late} ms late: clean should be {clean}: {string.Join("; ", wrong)}");
            }
        }

        [Test]
        private static void MissingSpawn() => Caught("esp",
            g => g.RemoveAll(e => (e.Kind is "esp" or "est" or "ene" or "edie" && e.Key == "5") || e.Key == "e5"),
            "At 42.0 s enemy 5 (Archer) appeared on the host, guest never spawned it");

        // attack-meets-2 2026-12-29_01-03-09, 349.5 s: the last boss made five orbs, and 0.23 s later the test left his room.
        [Test]
        private static void AnEnemyMadeAsItsLevelEndsNeedNotBeOnTheOtherScreen()
        {
            foreach (var (what, onHost, born, seen, clean) in new[]
            {
                ("as recorded", true, 68.27, 68.3, true), ("on the guest only", false, 68.27, 68.3, true), ("long before", true, 67.5, 68.3, false),
                ("the next level's", true, 68.6, 68.7, false), ("in the middle of play", true, 50.0, 50.1, false),
            })
            {
                var s = new Session(0);
                var list = onHost ? s.Host : s.Guest;
                double shift = onHost ? 0 : (s.Guest.Last(e => e.Kind == "scene").T - At(68.5)) / 1000.0;
                if (what == "in the middle of play") shift = 0;
                list.Add(New(born + shift, "esp", "77", "LaserOrb", "1.76", "149.02"));
                list.Add(New(seen + shift, "est", "77", "Idle"));
                list.ByTime();
                var wrong = Compare(s).Mismatches.Where(m => m.Text.Contains("enemy 77")).Select(m => m.Text).ToList();
                T.Check(wrong.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join("; ", wrong)}");
            }
        }

        // attack-meets-3 2026-12-30_21-14-14, 26.8 s: the parts of a super blob came 9 ms before the screen went dark, and 318 ms before the next level was there.
        [Test]
        private static void ALevelEndsAsItsScreenGoesDark()
        {
            foreach (var (what, born, dark, light, clean) in new[]
            {
                ("as recorded", 68.1, 68.11, 68.9, true), ("not dark yet for long", 67.9, 68.3, 68.9, false), ("dark, and light again in the same level", 68.1, 68.11, 68.2, false),
            })
            {
                var s = new Session(0);
                s.Host.Add(New(born, "esp", "77", "Blob", "1.76", "149.02"));
                s.Host.Add(New(born, "est", "77", "Hurt"));
                s.Host.Add(New(dark, "veil", "-", "1"));
                s.Host.Add(New(light, "veil", "-", "0"));
                s.Host.ByTime();
                var wrong = Compare(s).Mismatches.Where(m => m.Text.Contains("enemy 77")).Select(m => m.Text).ToList();
                T.Check(wrong.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join("; ", wrong)}");
            }
        }

        [Test]
        private static void MissingSpawnDuringLoading() => Caught("esp",
            g => g.RemoveAll(e => e.T > At(60) && ((e.Kind is "esp" or "est" or "ene" or "edie" && e.Key == "2") || e.Key == "e2")),
            "At 69.0 s enemy 2 (Archer) appeared on the host");

        [Test]
        private static void WrongEnemy() => Caught("esp", g => Find(g, "esp", "5", 40).F[0] = "Golem",
            "enemy 5: host spawned Archer, guest spawned Golem");

        [Test]
        private static void ExtraMinion() => Caught("min", g => g.Add(New(46.8, "min", "2", "Skeleton", "0.00", "0.00")),
            "minion Skeleton appeared on the guest, on the host not within 2.0 s");

        [Test]
        private static void MissingProjectile() => Caught("prj", g => g.Remove(g.First(e => e.Kind == "prj" && e.F[0] == "e2")),
            "enemy 2 (Knight): projectile Arrow appeared on the host, on the guest");

        [Test]
        private static void ReorderedProjectiles() => Caught("prj", g =>
        {
            var fire = g.First(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Fireball" && e.T > At(50));
            var spark = g.First(e => e.Kind == "prj" && e.F[0] == "w0" && e.F[1] == "Spark" && e.T > fire.T);
            (fire.F, spark.F) = (spark.F, fire.F);
        }, "wizard in slot 0: host fired Fireball before Spark, guest showed them the other way round");

        [Test]
        private static void MissingCosmetic() => Caught("cos", g => g.RemoveAll(e => e.Kind == "cos" && e.T > At(50) && e.T < At(56)),
            "effect Smoke was shown on the host, guest never showed it within 2.0 s");

        [Test]
        private static void WrongHealthForAMoment() => Caught("hp",
            g => { g.Add(New(55, "hp", "w1", "33")); g.Add(New(55.1, "hp", "w1", "80")); }, "guest hp 33, host never had 33");

        [Test]
        private static void WrongHealthForOneFrameIsFine()
        {
            var s = new Session(0);
            s.Guest.Add(New(55, "hp", "w1", "33"));
            s.Guest.Add(New(55.016, "hp", "w1", "80"));
            T.Check(Compare(s).Mismatches.Count == 0, "one frame of another value was reported");
        }

        [Test]
        private static void GoldOffByOne() => Caught("gold", g => Find(g, "gold", "1", 45).F[0] = "21",
            "the purse: host gold 20, guest never showed 20 within 1.0 s (guest had 10 until 46.", ", then 21)");

        // attack-meets 2026-12-28_03-37-30: it keeps the news of enemies back on the guest until a copy has struck, and lets a turret there shoot once more.
        [Test]
        private static void WhileATestHoldsTheNewsBackEnemiesMayDiffer()
        {
            foreach (var (what, from, to, name, fine) in new[]
            {
                ("held", 51.8, 52.6, "news", true), ("not said", 0.0, 0.0, "", false), ("over before", 50.5, 51.7, "news", false), ("later", 52.4, 53.0, "news", false),
                ("never over", 51.8, 0.0, "news", false), ("too long", 50.0, 53.0, "news", false), ("something else", 51.8, 52.6, "stun", false),
            })
                foreach (string kind in new[] { "est", "pic", "cos", "hp", "wst" })
                {
                    var s = new Session(0);
                    foreach (var list in new[] { s.Host, s.Guest })
                    {
                        list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                        list.Add(New(50.01, "est", "900", "Roam"));
                        list.Add(New(56, "edie", "900"));
                    }
                    if (kind == "est") s.Host.Add(New(52.02, "est", "900", "Idle"));
                    if (kind == "pic")
                        foreach (var list in new[] { s.Host, s.Guest }) list.Add(New(52.6, "pic", "e900", "Attack", "0.00", list == s.Host ? "0.10" : "0.50", "500", "500"));
                    if (kind == "cos") s.Guest.Add(New(52.05, "cos", "900", "Glitter", "1.00", "2.00"));
                    if (kind == "hp") s.Guest.Add(New(52.05, "hp", "w1", "33"));
                    if (kind == "wst") s.Guest.Add(New(52.05, "wst", "1", "Jump", "300"));
                    if (name != "") s.Guest.Add(New(from, "apart", name, "0", "1"));
                    if (to > 0) s.Guest.Add(New(to, "apart", name, "0", "0"));
                    var c = Compare(s);
                    bool judged = !fine || kind is "hp" or "wst";
                    T.Check(c.Mismatches.Any(m => m.Kind == kind) == judged, $"{what}, {kind}: judged should be {judged}");
                    T.Check(c.HeldBackByTheTest.Count == (judged ? 0 : 1), $"{what}, {kind}: {c.HeldBackByTheTest.Count} listed");
                    if (kind == "cos") T.Check(c.Excused.Any(e => e.Rule == "HeldEffect" && e.Times == 1) == !judged, $"{what}: counted if left out, and only then");
                }
        }

        // boss-last-blow 2026-12-30_00-28-20, 17.4 s: the boss's fall is kept back on the guest, the wizards fall meanwhile, and the slow motion lasts from theirs to the end of his.
        [Test]
        private static void AFallThatATestHoldsBackSlowsTheGuestThatMuchLater()
        {
            foreach (var (what, held, until, ends, fine) in new[]
            {
                ("held", "900", 60.72, 61.55, true), ("not said", "", 60.72, 61.55, false), ("another one's", "901", 60.72, 61.55, false), ("of all", "0", 60.72, 61.55, false),
                ("over before he fell here", "900", 60.3, 61.55, false), ("never over", "900", 0.0, 61.55, false),
                ("slow for too long after it", "900", 60.72, 62.2, false), ("over before it", "900", 60.72, 60.4, false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    bool host = list == s.Host;
                    double fell = host ? 60.0 : 60.7;
                    list.Add(New(55, "esp", "900", "AirBoss", "1.00", "2.00"));
                    list.Add(New(55.01, "est", "900", "Idle"));
                    list.Add(New(fell, "est", "900", "Dead"));
                    list.Add(New(host ? 60.004 : 60.1, "slow", "-", "1"));
                    list.Add(New(host ? 60.93 : ends, "slow", "-", "0"));
                }
                if (held != "") s.Guest.Add(New(59.95, "apart", "news", held, "1"));
                if (held != "" && until > 0) s.Guest.Add(New(until, "apart", "news", held, "0"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "slow") != fine, $"{what}: judged should be {!fine}. {string.Join(" | ", c.Mismatches.Select(m => m.Kind + " " + m.Text))}");
                if (fine) T.Check(!c.Mismatches.Any(m => m.Kind == "est") && c.HeldBackByTheTest.Count >= 2, $"{what}: his state is let off too, and both are listed");
            }
        }

        // ground-aims 2026-12-28_08-10-22: it holds back where one enemy aims, and the ice boss goes on beside that one.
        [Test]
        private static void WhereATestHoldsBackOneEnemysAimOnlyThatOneMayDiffer()
        {
            foreach (string held in new[] { "900", "90", "901" })
                foreach (string kind in new[] { "pic", "cos" })
                {
                    var s = new Session(0);
                    foreach (var list in new[] { s.Host, s.Guest })
                    {
                        list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                        list.Add(New(50.01, "est", "900", "Roam"));
                        if (kind == "pic") list.Add(New(52.6, "pic", "e900", "Attack", "0.00", list == s.Host ? "0.10" : "0.50", "500", "500"));
                        list.Add(New(56, "edie", "900"));
                    }
                    if (kind == "cos") s.Guest.Add(New(52.05, "cos", "900", "Glitter", "1.00", "2.00"));
                    s.Guest.Add(New(51.8, "apart", "news", held, "1"));
                    s.Guest.Add(New(52.6, "apart", "news", held, "0"));
                    var c = Compare(s);
                    bool judged = held != "900" || kind == "cos";
                    T.Check(c.Mismatches.Any(m => m.Kind == kind) == judged && c.HeldBackByTheTest.Count == (judged ? 0 : 1), $"{held}, {kind}: judged should be {judged}");
                }
        }

        // ground-aims 2026-12-28_08-10-22, 81.8 s: the hands of the ice boss go up fast at the end, and the host's last frame of that took 101 ms.
        [Test]
        private static void APictureThatEndedInALongFrameWasSeenLastBeforeIt()
        {
            foreach (var (what, frame, onHost, at, fine) in new[]
            {
                ("a long frame", "101", true, 52.603, true), ("none", "17", true, 52.603, false), ("on the other screen", "101", false, 52.603, false),
                ("long before its end", "101", true, 52.3, false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01, "est", "900", "Roam"));
                    list.Add(New(52.603, "pic", "e900", "Attack", "0.00", list == s.Host ? "0.54" : "0.90", list == s.Host ? "729" : "778", list == s.Host ? "842" : "795"));
                    foreach (double t in new[] { 52.1, 52.3, 52.603, 52.8 }) list.Add(New(t, "feel", "-", "frameMs", t == at && onHost == (list == s.Host) ? frame : "17"));
                    list.Add(New(56, "edie", "900"));
                    var inOrder = list.OrderBy(e => e.T).ToList(); // as a game writes them
                    list.Clear();
                    list.AddRange(inOrder);
                }
                T.Check(Compare(s).Mismatches.Any(m => m.Text.Contains("times through in a second")) == !fine, $"{what}: should be {(fine ? "fine" : "told")}");
            }
        }

        [Test]
        private static void OneShotMoreThatTheTestAnnouncesIsNotJudged()
        {
            foreach (var (what, told, enemy, shots, left) in new[] { ("announced", 50.0, "3", 1, 0), ("not announced", 0.0, "3", 1, 2), ("long before", 49.0, "3", 1, 2), ("of another enemy", 50.0, "4", 1, 1), ("two", 50.0, "3", 2, 2) })
            {
                var s = new Session(0);
                for (int i = 0; i < shots; i++)
                {
                    s.Guest.Add(new Ev { T = At(50.001) + 40 * i, Kind = "atk", Key = "90" + i, F = new[] { "-", "NeutralTurretFireball", "300.00", "300.00" } });
                    s.Guest.Add(new Ev { T = At(50.001) + 40 * i, Kind = "prj", Key = "90" + i, F = new[] { "e3", "EnemyFireball", "300.00", "300.00" } });
                }
                if (told > 0) s.Guest.Add(New(told, "apart", "shot", enemy, "1"));
                int judged = Compare(s).Mismatches.Count(m => m.Text.Contains("NeutralTurretFireball") || m.Text.Contains("EnemyFireball"));
                T.Check(judged == left, $"{what}: {judged} judged instead of {left}");
            }
        }

        // The same run, 538.1 s: an orb had been idle for 68 ms when it died. Its copy shows each state 90 ms late and dies at once.
        [Test]
        private static void ALastStateShorterThanItsWayIsNotMissed()
        {
            foreach (var (lag, lasted, clean) in new[] { (90, 68, true), (90, 200, false), (0, 40, true) })
            {
                var s = new Session(0);
                foreach (var e in s.Guest.Where(e => e.Kind == "est")) e.T += lag;
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(50, "esp", "900", "Knight", "1.00", "2.00"));
                    list.Add(New(50.01 + (list == s.Guest ? lag / 1000.0 : 0), "est", "900", "Roam"));
                    list.Add(New(53, "edie", "900"));
                }
                s.Host.Add(New(53 - lasted / 1000.0, "est", "900", "Idle"));
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "est" && m.Text.Contains("enemy 900")) != clean, $"{lasted} ms with copies {lag} ms late: clean should be {clean}");
            }
        }

        // The same run, 414.8 and 148.3 s: a picture of one frame before the real one, on one screen only.
        [Test]
        private static void APictureOfASingleFrameIsNoPartner()
        {
            Clean(ComparePictures(With(1, 17)), "one frame");
            T.Check(ComparePictures(With(1, 60)).Mismatches.Any(m => m.Kind == "pic"), "four frames");
            T.Check(ComparePictures(With(3, 17)).Mismatches.Any(m => m.Kind == "pic"), "a flicker");

            // The guest's boss turns to the other side first, and that one begins as the host's right one does.
            Clean(ComparePictures(Turned(17)), "turned for a frame");
            T.Check(ComparePictures(Turned(60)).Mismatches.Any(m => m.Kind == "pic"), "turned for four");

            // A standing picture, which the guest begins anew so often before the attack comes.
            Session With(int glimpses, int ms) => Boss(guest =>
            {
                var all = new List<Ev> { Shown("Idle", 50, guest ? 51 : 51.4, 0) };
                double at = 51;
                for (int i = 0; guest && i < glimpses; i++) all.Add(Shown("Idle", at, at += ms / 1000.0, 0));
                all.Add(Shown("Backhand", guest ? at : 51.4, 52, 0));
                return all;
            });

            Session Turned(int ms) => Boss(guest => guest
                ? new List<Ev> { Shown("Idle", 50, 51, 0), Shown("BackhandUp", 51, 51 + ms / 1000.0, 0), Shown("BackhandDown", 51 + ms / 1000.0, 52, 0.5) }
                : new List<Ev> { Shown("Idle", 50, 51, 0), Shown("BackhandDown", 51, 52, 0.5) });

            Session Boss(Func<bool, List<Ev>> pictures)
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(50, "esp", "900", "AirBoss", "1.00", "2.00"));
                    screen.Add(New(50, "est", "900", "Ready"));
                    screen.AddRange(pictures(screen == s.Guest));
                    screen.Add(New(52.5, "edie", "900"));
                }
                return s;
            }

            Ev Shown(string clip, double from, double to, double start)
            {
                string ms = Math.Round((to - from) * 1000).ToString("0");
                return New(to, "pic", "e900", clip, Session.N(start), Session.N(start + (to - from) * 0.5), ms, ms);
            }
        }

        // room-npcs 2026-12-27_19-26-19: the test lost a guest's trade, so that its purse was empty until the next floor.
        [Test]
        private static void AnAnnouncedPurseIsNotJudgedAndAnyOtherIs()
        {
            Comparer With(double back, string value, bool twice = false, bool announced = true, bool ends = true)
            {
                var s = new Session(0);
                string was = s.Guest.Where(e => e.Kind == "gold" && e.Key == "1" && e.T <= At(54)).OrderBy(e => e.T).Last().F[0];
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "gold" && e.Key == "1" && e.T > At(54));
                void Shows(double from, double to) { s.Guest.Add(New(from, "gold", "1", value, "0")); s.Guest.Add(New(from + 0.5, "gold", "1", value, "7")); s.Guest.Add(New(to, "gold", "1", was, "7")); }
                Shows(55, back);
                if (twice) Shows(back + 3, back + 6);
                if (announced) s.Host.Add(New(55.05, "apart", "gold", "999", "1"));
                if (announced && ends) s.Host.Add(New(60, "apart", "gold", "999", "0"));
                return Compare(s);
            }
            var c = With(60.2, "999");
            Clean(c, "announced");
            T.Check(c.PurseApart.Count == 1, "it is listed");
            void Judged(Comparer other, int left, string what)
            {
                T.Check(other.Mismatches.Any(m => m.Kind == "gold"), what + ": not caught");
                T.Check(other.PurseApart.Count == left, $"{what}: {other.PurseApart.Count} left out");
            }
            Judged(With(60.2, "999", announced: false), 0, "not announced");
            Judged(With(60.2, "999", ends: false), 0, "without an end");
            Judged(With(63, "999"), 0, "longer than announced");
            Judged(With(60.2, "998"), 0, "another value");
            Judged(With(60.2, "999", twice: true), 1, "once more later");
        }

        [Test]
        private static void OtherStage() => Caught("run", g => Find(g, "run", "stage", 60).F[0] = "1",
            "the run: host stage 2, guest never showed 2 within 2.0 s");

        // wall-places lies to the guest about its places and says so: only what an attack shows just then is left out.
        [Test]
        private static void AttacksOfAToldLieAreNotJudged()
        {
            Comparer With(double? lied)
            {
                var s = new Session(0);
                s.Host.Add(New(50, "atk", "900", "w1", "UseAirWave", "9.95", "1.60"));
                s.Guest.Add(New(50, "atk", "900", "w1", "UseAirWave", "6.18", "1.60"));
                if (lied is double at) s.Guest.Add(New(at, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            T.Check(With(null).Mismatches.Any(m => m.Kind == "atk"), "without a word of it: caught");
            Clean(With(49.9), "told");
            T.Check(With(45).Mismatches.Any(m => m.Kind == "atk"), "a lie long before: caught");
        }

        // wall-places 2026-12-29_15-02-53, 17.35 s: a storm's strikes at the end of the time that is not judged, 40 ms earlier on the guest: before the end there and after it on the host.
        [Test]
        private static void StrikesAtTheEndOfAToldLieHavePartners()
        {
            Comparer With(bool isBeside)
            {
                var s = new Session(0);
                for (int i = 0; i < 6; i++)
                {
                    s.Host.Add(New(50.62, "atk", (900 + i).ToString(), "w1", "SummonMeteorStrike", (i * 4).ToString(), "1.60"));
                    s.Guest.Add(New(50.58, "atk", (900 + i).ToString(), "w1", "SummonMeteorStrike", (i * 4 + (isBeside ? 1.75 : 0)).ToString(System.Globalization.CultureInfo.InvariantCulture), "1.60"));
                }
                s.Guest.Add(New(50, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            Clean(With(false), "the same strikes");
            T.Check(With(true).Mismatches.Any(m => m.Kind == "atk"), "strikes beside the host's: caught");
        }

        // wall-places-versus 2026-12-29_17-19-32, 22.1 and 22.7 s: the next signature slowed the time down 30 ms earlier on the host, and the last strikes of the storm before came
        // 0.6 s later there: in the time around the lie on the host only.
        [Test]
        private static void TheLastStrikesOfAStormInTheNextSlowMotion()
        {
            Comparer With(bool isSlow)
            {
                var s = new Session(0);
                foreach (var (all, from) in new[] { (s.Host, 50.200), (s.Guest, 50.230) })
                {
                    all.RemoveAll(e => e.Kind == "slow");
                    if (!isSlow) continue;
                    all.Add(New(from, "slow", "-", "1"));
                    all.Add(New(from + 0.9, "slow", "-", "0"));
                }
                for (int i = 0; i < 3; i++)
                {
                    s.Host.Add(New(50.82, "atk", (900 + i).ToString(), "w1", "SummonMeteorStrike", (i * 4).ToString(), "1.60"));
                    s.Guest.Add(New(50.21, "atk", (900 + i).ToString(), "w1", "SummonMeteorStrike", (i * 4).ToString(), "1.60"));
                }
                s.Guest.Add(New(50.85, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            Clean(With(true), "put off by the slow motion");
            T.Check(With(false).Mismatches.Any(m => m.Kind == "atk"), "without one: caught");
        }

        // wall-places 2026-12-29_19-40-32, 53.4 s: the storm of the host was 0.25 s behind by then, so of one pair only the guest's half lay in the time around the lie.
        [Test]
        private static void AStormThatIsAQuarterSecondBehindAtTheEdgeOfALie()
        {
            Comparer With(bool isGone)
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow"); // that would put them off too
                void Both(double host, double guest, string key, string at)
                {
                    s.Host.Add(New(host, "atk", key, "w1", "SummonMeteorStrike", at, "-4.33"));
                    if (guest > 0) s.Guest.Add(New(guest, "atk", key, "w1", "SummonMeteorStrike", at, "-4.33"));
                }
                Both(50.80, 50.55, "900", "6.00");
                Both(51.30, isGone ? 0 : 51.05, "901", "6.00"); // the next at that place
                s.Guest.Add(New(50, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            Clean(With(false), "a quarter of a second behind");
            T.Check(With(true).Mismatches.Any(m => m.Kind == "atk"), "the next one is missing: caught");
        }

        // The first strike of a storm comes down at the lied middle. On one screen it was within reach of another strike whose partner lay beyond
        // the edge of the time around the lie, took that one and stayed; on the other it was left out.
        [Test]
        private static void ALiedStrikeTakesNoOthersPartner()
        {
            Comparer With(bool isGone)
            {
                var s = new Session(0);
                void Both(double host, double guest, string key, string hosts, string guests)
                {
                    s.Host.Add(New(host, "atk", key, "w1", "SummonMeteorStrike", hosts, "1.60"));
                    if (guest > 0) s.Guest.Add(New(guest, "atk", key, "w1", "SummonMeteorStrike", guests, "1.60"));
                }
                Both(50.61, 50.61, "900", "32.50", "30.75"); // at the lie, 1.75 units apart
                Both(50.74, isGone ? 0 : 50.80, "901", isGone ? "40.00" : "30.00", "30.00");
                s.Guest.Add(New(50, "apart", "lied", "1", "1"));
                s.Guest.Add(New(50.03, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            Clean(With(false), "nothing is missing");
            T.Check(With(true).Mismatches.Any(m => m.Kind == "atk"), "a strike that is missing: caught");
        }

        // wall-places-versus 2026-12-29_19-05-55, 84.3 s: the first of two blows took the partner of the second, which found the first one's too far away.
        [Test]
        private static void ALiedBlowThatTookAnothersPartnerMovesOn()
        {
            Comparer With(bool isGone)
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "slow");
                void Blow(List<Ev> side, double t, string key, string at) => side.Add(New(t, "atk", key, "w1", "UseWaterBlast", at, "0.00"));
                Blow(s.Host, 50.05, "900", "40.00");
                Blow(s.Host, 50.65, "901", "41.00"); // beyond the lied time
                Blow(s.Guest, 50, "900", "38.70");
                if (!isGone) Blow(s.Guest, 50.55, "901", "40.10");
                s.Guest.Add(New(50, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            Clean(With(false), "each has its partner");
            T.Check(With(true).Mismatches.Any(m => m.Kind == "atk"), "the second is missing: caught");
        }

        // wall-places 2026-12-29_19-40-32, 62.7 s: the strike at the lied place has none and is left out. Moved on, it stood for its neighbour, and that for the other half of the lied one.
        [Test]
        private static void TheStrikeAtTheLiedPlaceItselfMovesNobodyOn()
        {
            var s = new Session(0);
            foreach (var (side, at, key) in new[] { (s.Host, "3.50", "900"), (s.Guest, "1.75", "900"), (s.Host, "2.60", "901"), (s.Guest, "2.60", "901") })
                side.Add(New(key == "900" ? 50 : 50.55, "atk", key, "w1", "SummonMeteorStrike", at, "0.00"));
            s.Guest.Add(New(50, "apart", "lied", "1", "1"));
            var c = Compare(s);
            Clean(c, "each stands for itself");
            T.Check(c.HeldBackByTheTest.Count > 0, "both halves of the lied one are left out");
        }

        // One stood for another that points elsewhere, and both were then judged.
        [Test]
        private static void ALiedBlowIsNoPartnerOfOneThatPointsElsewhere()
        {
            Comparer At(double t)
            {
                var s = new Session(0);
                s.Host.Add(New(t + 0.05, "atk", "900", "w1", "UseWaterBlast", "40.00", "-17.49", "1", "0"));
                s.Guest.Add(New(t, "atk", "900", "w1", "UseWaterBlast", "39.00", "-17.49", "0", "1"));
                s.Guest.Add(New(50, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            Clean(At(50), "both began at the lie");
            T.Check(At(52).Mismatches.Any(m => m.Kind == "atk"), "two seconds later: caught");
        }

        // wall-places 2026-12-29_15-02-53: the first look of a Meteor Strike at 19.3 s, one burn mark more at 63.6 s, the 24 splashes that a wave half as long did not have at 78.6 s.
        // Half a second later a storm that had stayed with the old middle still rained beside the host's: that is judged.
        [Test]
        private static void WhatBeganAtAToldLieIsNotJudged()
        {
            Comparer With(string kind, double? lied, int onGuest, double beside)
            {
                var s = PlacesTests.Newer();
                string[] At(double x) => kind == "cos" ? new[] { "MeteorStrike", x.ToString(System.Globalization.CultureInfo.InvariantCulture), "100", "1", "0", "4-4-4-4", "Effect" }
                    : new[] { "AquaPrisonImpact", x.ToString(System.Globalization.CultureInfo.InvariantCulture), "1", "1", "0", "0", "-1.00", "1.00" };
                for (int i = 0; i < 24; i++) s.Host.Add(New(50.03, kind, (7000 + i).ToString(), At(i * 5)));
                for (int i = 0; i < onGuest; i++) s.Guest.Add(New(50, kind, (7000 + i).ToString(), At(i * 5 + beside)));
                if (lied is double at) s.Guest.Add(New(at, "apart", "lied", "1", "1"));
                return Compare(s);
            }
            foreach (var (kind, onGuest, beside) in new[] { ("cos", 24, 1.75), ("snd", 8, 0.0) })
            {
                T.Check(With(kind, null, onGuest, beside).Mismatches.Any(m => m.Kind == kind), kind + ", without a word of it: caught");
                Clean(With(kind, 49.99, onGuest, beside), kind + ", told");
                T.Check(With(kind, 49.5, onGuest, beside).Mismatches.Any(m => m.Kind == kind), kind + ", half a second after a lie: caught");
            }
        }

        [Test]
        private static void ClockStandsElsewhere() => Caught("run", g => Find(g, "run", "floorTime", 60).F[0] = "3151",
            "the run: host floorTime 3150, guest never showed 3150");

        // Somebody who came in the middle of the floor and sees only what was opened since.
        [Test]
        private static void PartOfTheMapMissing() => Caught("run", g =>
        {
            foreach (var e in g.Where(e => e.Kind == "run" && e.Key == "mapOpen" && e.T > At(60))) e.F[0] = Math.Max(0, e.Num(0) - 6).ToString("0");
        }, "the run: host mapOpen 60, guest never showed 60");

        // The numbers of a floor go on from one moment to the next; the guest hears of them four times a second.
        [Test]
        private static void MapOpenedInFewerSteps()
        {
            var s = new Session(150);
            s.Guest.RemoveAll(e => e.Kind == "run" && e.Key == "mapOpen" && e.Num(0) % 9 != 0 && e.Num(0) != 60);
            Clean(s, "fewer steps");
        }

        [Test]
        private static void SlowMotionOnOneScreen() => Caught("slow", g => g.RemoveAll(e => e.Kind == "slow" && e.T < At(55)),
            "At 50.2 s the host's game was slowed down for 0.9 s, the guest's not");

        [Test]
        private static void SlowMotionThatStays() => Caught("slow", g => Find(g, "slow", "-", 50.5).T = At(54),
            "At 50.2 s the host's game was slowed down for 0.9 s, the guest's not as long");

        // spells-fire 2026-12-27_16-10-44, 300.8 s: two signatures at once; on the host the time went on for 9 ms between them.
        [Test]
        private static void TwoSlowMotionsWithoutAPauseAreOne()
        {
            foreach (var (pause, clean) in new[] { (0.009, true), (0.2, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.RemoveAll(e => e.Kind == "slow" && e.T > At(55));
                    list.Add(New(60, "slow", "-", "1"));
                    list.Add(New(61.2, "slow", "-", "0"));
                }
                s.Host.Add(New(60.6, "slow", "-", "0"));
                s.Host.Add(New(60.6 + pause, "slow", "-", "1"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "slow") == clean, $"{pause} s between them: clean should be {clean}");
            }
        }

        // moments-random-refused 2026-12-28_15-34-31, 88.9 s: 45 ms on the host, 34 on the guest.
        [Test]
        private static void TwoSlowMotionsThatAreOneOnTheOtherScreenOnly()
        {
            foreach (var (what, hostPause, guestPause, ends, clean) in new[]
            {
                ("as it was", 0.045, 0.034, 61.75, true), ("two on both", 0.082, 0.045, 61.75, true), ("a real pause", 0.3, 0.034, 61.75, false), ("the guest's was over long before", 0.045, 0.034, 61.0, false),
            })
            {
                var s = new Session();
                foreach (var (list, pause, end) in new[] { (s.Host, hostPause, 61.75), (s.Guest, guestPause, ends) })
                {
                    list.RemoveAll(e => e.Kind == "slow" && e.T > At(55));
                    list.AddRange(new[] { New(60, "slow", "-", "1"), New(60.86, "slow", "-", "0"), New(60.86 + pause, "slow", "-", "1"), New(end, "slow", "-", "0") });
                }
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "slow") == clean, what);
            }
        }

        // The same run, 230.7 s: the time slowed down 3 swords later on the guest's screen, and the next ones came half a second apart.
        [Test]
        private static void AStrikeThatSlowMotionPutsOffIsTheSame()
        {
            foreach (var (what, slow, slowOnGuest, x, clean) in new[]
            {
                ("as it was", true, 50.05, "5", true), ("without slow motion", false, 0.0, "5", false), ("only the host's was slow", true, 0.0, "5", false),
                ("at another place", true, 50.05, "12", false), ("both slowed down together", true, 50.006, "5", false),
            })
            {
                var s = new Session();
                foreach (var (list, slowAt) in new[] { (s.Host, slow ? 50.0 : 0.0), (s.Guest, slowOnGuest) })
                {
                    list.RemoveAll(e => e.Kind is "slow" or "atk" && e.T > At(49) && e.T < At(53));
                    if (slowAt == 0) continue;
                    list.AddRange(new[] { New(slowAt, "slow", "-", "1"), New(slowAt + 0.87, "slow", "-", "0") });
                }
                foreach (var (n, guestAt, hostAt, hostX, guestX) in new[] { ("9001", 50.02, 50.53, x, "5"), ("9002", 50.04, 50.60, "9", "9") })
                {
                    s.Guest.Add(New(guestAt, "atk", n, "w1", "UseChaosSwordStorm", guestX, "5"));
                    s.Host.Add(New(hostAt, "atk", n, "w1", "UseChaosSwordStorm", hostX, "5"));
                }
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "atk") == clean, what);
            }
        }

        // The same run, 275.9 s: the guest's time was slow for 0.2 s less, so its cast was over 60 ms before the blow that ended the host's.
        [Test]
        private static void ACastThatOnlyOneSlowMotionLetsEnd()
        {
            foreach (var (what, hostSlow, blow, cast, clean) in new[]
            {
                ("as it was", 1.73, 51.95, "ShootFireArc", true), ("both were as long", 1.53, 51.95, "ShootFireArc", false), ("the blow came long after", 1.73, 52.4, "ShootFireArc", false), ("another cast", 1.73, 51.95, "UseIceDagger", false),
            })
            {
                var s = new Session();
                foreach (var (list, ms, name) in new[] { (s.Host, hostSlow, cast), (s.Guest, 1.53, "ShootFireArc") })
                {
                    list.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) || e.Kind == "slow");
                    list.Add(New(49.3, "wst", "1", "Idle", "-"));
                    list.Add(New(50, "wst", "1", name, "-"));
                    list.AddRange(new[] { New(50.01, "slow", "-", "1"), New(50.01 + ms, "slow", "-", "0") });
                    list.Add(New(blow, "wst", "1", "Hurt", "-"));
                    list.Add(New(blow + 0.3, "wst", "1", "Idle", "-"));
                }
                s.Guest.Add(New(51.72, "wst", "1", "Idle", "-"));
                T.Check(Compare(s).Mismatches.All(m => m.Kind != "wst") == clean, what);
            }
        }

        [Test]
        private static void SlowMotionOfTheGuestAlone()
        {
            Caught("slow", g => { g.Add(New(60, "slow", "-", "1")); g.Add(New(60.5, "slow", "-", "0")); }, "At 60.0 s the guest's game was slowed down for 0.5 s");
            var s = new Session(150);
            s.Guest.RemoveAll(e => e.Kind == "slow" && e.T > At(55));
            Clean(s, "a parry's twentieth of a second");
        }

        [Test]
        private static void ExtraItem() => Caught("item", g => g.Add(New(50, "item", "1", "+Mask")),
            "At 50.0 s wizard in slot 1: got item Mask on the guest, not on the host within");

        // Wizard 1 fires 8 arcs; the other screen counts a little later, or one charge comes back too few.
        [Test]
        private static void WrongChargesAreCaught()
        {
            foreach (bool wrong in new[] { false, true })
            {
                var s = new Session();
                foreach (var (list, late) in new[] { (s.Host, 0.0), (s.Guest, 0.08) })
                {
                    list.Add(New(12 + late, "chg", "1", "ShootFireArc", "8"));
                    for (int i = 1; i <= 8; i++) list.Add(New(50 + i * 0.1 + late, "chg", "1", "ShootFireArc", (8 - i).ToString()));
                    list.Add(New(53 + late, "chg", "1", "ShootFireArc", wrong && list == s.Guest ? "2" : "1"));
                    list.Add(New(56 + late, "chg", "1", "ShootFireArc", "8"));
                }
                var found = Compare(s).Mismatches;
                T.Check(wrong ? found.Count == 2 && found.All(m => m.Kind == "chg") : found.Count == 0,
                    $"wrong {wrong}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // The host still has the arcana the wizard came with, while the guest loads and then has none.
        [Test]
        private static void ArcanaThatWereNeverThereAreNoCharges()
        {
            foreach (bool later in new[] { false, true })
            foreach (bool wrong in new[] { false, true })
            {
                var s = new Session();
                s.Host.Add(New(50, "chg", "1", "FireDash", "1"));
                s.Host.Add(New(50.9, "chg", "1", "FireDash", wrong ? "2" : "0"));
                if (later)
                {
                    s.Host.Add(New(55, "chg", "1", "FireDash", "1"));
                    s.Guest.Add(New(55.05, "chg", "1", "FireDash", "1"));
                }
                var found = Compare(s).Mismatches;
                T.Check(found.Count > 0 == wrong && found.All(m => m.Kind == "chg"), $"got later {later}, wrong {wrong}: {found.FirstOrDefault()?.Text}");
            }
        }

        // Numbers beside health. The guest hears of a change a little later, and both may pass through a value for a moment.
        [Test]
        private static void NumbersOfWizardsAreCompared()
        {
            foreach (string what in new[] { "same", "other armor", "added twice", "status missing", "modifier missing", "kept after removal" })
            {
                var s = new Session();
                foreach (var (list, late) in new[] { (s.Host, 0.0), (s.Guest, 0.1) })
                {
                    bool guest = list == s.Guest;
                    list.Add(New(12 + late, "num", "w1", "armor", "0.00"));
                    list.Add(New(45 + late, "num", "w1", "armor", guest && what == "other armor" ? "0.20" : guest && what == "added twice" ? "0.60" : "0.30"));
                    if (!(guest && what == "added twice")) list.Add(New(45.1 + late, "num", "w1", "maxShield", "0.00"));
                    if (!(guest && what == "status missing"))
                    {
                        list.Add(New(46 + late, "num", "w1", "sts.Burn", "2.00"));
                        list.Add(New(51 + late, "num", "w1", "sts.Burn", "0.00"));
                    }
                    if (!(guest && what == "modifier missing"))
                    {
                        list.Add(New(47 + late, "num", "w1", "s.Dash.damage", "4.00"));
                        if (!(guest && what == "kept after removal")) list.Add(New(57 + late, "num", "w1", "s.Dash.damage", "0.00"));
                    }
                    list.Add(New(60 + late, "num", "w1", "speed", guest ? "7.00" : "8.00")); // gone again at once
                    list.Add(New(60.2 + late, "num", "w1", "speed", "6.00"));
                }
                var found = Compare(s).Mismatches;
                T.Check(what == "same" ? found.Count == 0 : found.Count > 0 && found.All(m => m.Kind == "num"),
                    $"{what}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // A step that sets one screen apart and that no rule knows of excuses nothing. The difference close to it names it.
        [Test]
        private static void ADifferenceNamesTheStepThatSetTheScreenApart()
        {
            foreach (var (what, steps, names) in new[]
            {
                ("none", new (double, string)[0], ""), ("just before", new[] { (49.0, "a wall") }, "a wall"), ("the nearer of two", new[] { (46.0, "a wall"), (49.0, "an orb") }, "an orb"),
                ("long before", new[] { (40.0, "a wall") }, ""), ("long after", new[] { (52.0, "a wall") }, ""),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "item", "1", "+Mask"));
                foreach (var (at, step) in steps) s.Guest.Add(New(at, "apart", "step", "1", "1", step));
                Sort(s);
                var found = Compare(s).Mismatches.Where(m => m.Kind == "item").ToList();
                T.Check(found.Count == 1 && found[0].Text.Contains("got item Mask") && (names == "" ? !found[0].Text.Contains("apart") : found[0].Text.EndsWith(": " + names + "]")),
                    $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // How fast a dove flies is counted and printed; everything else of an enemy is judged, also how fast others are.
        [Test]
        private static void NumbersOfEnemiesAreComparedOrCounted()
        {
            foreach (var (enemy, name) in new[] { ("Dove", "Movement.moveSpeedStat"), ("Dove (5)", "Movement.moveSpeedStat"), ("Dove (5)", "sts.Burn"), ("Knight (5)", "Movement.moveSpeedStat"), ("Dove", "sts.Burn"), ("Knight", "Movement.moveSpeedStat"), ("Knight", "sts.Burn"), ("Knight", "shield") })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var r in side.Where(r => r.Kind == "esp" && r.Key == "1")) r.F[0] = enemy;
                s.Host.Add(New(36, "num", "e1", name, "1.00"));
                s.Host.ByTime();
                var c = Compare(s);
                bool counted = enemy.StartsWith("Dove") && name.StartsWith("Movement.");
                T.Check(counted ? c.Mismatches.Count == 0 && c.EnemyNumbersApart.Count == 1
                                : c.Mismatches.Count > 0 && c.Mismatches.All(m => m.Kind == "num") && c.EnemyNumbersApart.Count == 0,
                    $"{enemy} {name}: {c.Mismatches.Count} mismatches, {c.EnemyNumbersApart.Count} counted: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // An enemy that falls into a pit as it appears is read on one side only, or before the host's news of it.
        [Test]
        private static void NumbersOfAnEnemyThatWasThereForAMomentAreNotJudged()
        {
            foreach (double lives in new[] { 0.3, 5.0 })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    list.Add(New(36, "esp", "900", "Knight", "3.00", "0.00"));
                    list.Add(New(36 + lives, "edie", "900"));
                }
                s.Host.Add(New(36.05, "num", "e900", "Health.healthStat", "200.00"));
                s.Host.ByTime();
                var found = Compare(s).Mismatches.Where(m => m.Kind == "num").ToList();
                T.Check(found.Count > 0 == (lives > 2), $"there for {lives} s: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        // moments-random-fight 2026-12-29_14-46-28, 267.4 s: the relic that lowers the most health of enemies.
        [Test]
        private static void TheMostHealthOfAnEnemyIsToldAsAWholeNumber()
        {
            foreach (var (onHost, onGuest, wrong) in new[] { ("121.25", "121.00", false), ("121.99", "121.00", false), ("121.25", "122.00", true), ("121.25", "120.00", true), ("121.00", "121.25", true) })
            {
                var s = new Session();
                foreach (var (list, now) in new[] { (s.Host, onHost), (s.Guest, onGuest) })
                {
                    list.Add(New(36, "esp", "900", "Knight", "3.00", "0.00"));
                    list.Add(New(36.05, "num", "e900", "Health.healthStat", "175.00"));
                    list.Add(New(38, "num", "e900", "Health.healthStat", now));
                    list.Add(New(44, "edie", "900"));
                    list.ByTime();
                }
                var found = Compare(s).Mismatches.Where(m => m.Kind == "num").ToList();
                T.Check(found.Count > 0 == wrong, $"{onHost} on the host, {onGuest} on the guest: {found.FirstOrDefault()?.Text}");
            }
        }

        // A statue on one wall pillar, a pit that the other screen does not have.
        [Test]
        private static void FloorLooksDifferent() => Caught("til", g => Find(g, "til", "272,-256", 31).F[3] = "Wall=c0",
            "the floor looks different on the guest in 1 of 2 squares, first at 272, -256 (Wall in 1)");

        [Test]
        private static void FloorTerrainDiffers() => Caught("til", g => Find(g, "til", "272,-256", 31).F[2] = "terrain=c0",
            "in 1 of 2 squares, first at 272, -256 (terrain in 1)");

        [Test]
        private static void FloorLayerDrawnOnOneSide() => Caught("til", g =>
        {
            foreach (string key in new[] { "256,-256", "272,-256" })
            {
                var square = Find(g, "til", key, 31);
                square.F = square.F.Concat(new[] { "FloorDoodad=d0" }).ToArray();
            }
        }, "in 2 of 2 squares, first at 256, -256 (FloorDoodad in 2)");

        // As recorded before the layers had numbers of their own.
        [Test]
        private static void OldFloorRecords()
        {
            foreach (bool wrong in new[] { false, true })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var square in side.Where(e => e.Kind == "til")) square.F = new[] { square.F[0], square.F[1], "a0" };
                if (wrong) Find(s.Guest, "til", "272,-256", 31).F[2] = "c0";
                var found = Compare(s).Mismatches;
                T.Check(wrong ? found.Count == 1 && found[0].Text.Contains("(some layer in 1)") : found.Count == 0,
                    $"wrong {wrong}: {found.Count} mismatches: {found.FirstOrDefault()?.Text}");
            }
        }

        [Test]
        private static void PartOfTheFloorMissing() => Caught("til", g => g.Remove(Find(g, "til", "256,-256", 66)),
            "the floor looks different on the guest in 1 of 2 squares, first at 256, -256 (tiles on one side only in 1)");

        [Test]
        private static void FloorNeverBuilt() => Caught("til", g => g.RemoveAll(e => e.Kind == "til" && e.T > At(60)),
            "the host built a floor, the guest never did");

        [Test]
        private static void MissingLoot() => Caught("loot", g => g.Remove(Find(g, "loot", "103", 40)),
            "drop 103 (Relic Boots) fell on the host, on the guest not within 2.0 s");

        [Test]
        private static void OtherLoot() => Caught("loot", g => Find(g, "loot", "101", 40).F[1] = "0",
            "drop 101 (Gold 2) on the host is drop 101 (Gold 0) on the guest");

        [Test]
        private static void LootElsewhere() => Caught("loot", g => Find(g, "loot", "103", 40).F[2] = "7.60",
            "drop 103 (Relic Boots) lies at 7.00, 4.00 on the host, at 7.60, 4.00 on the guest");

        [Test]
        private static void LootOnlyOnGuest() => Caught("loot", g => g.Add(New(50, "loot", "9", "Gold", "0", "0.00", "0.00")),
            "drop 9 (Gold 0) fell on the guest, the host has no such drop");

        [Test]
        private static void LootStaysOnGuest() => Caught("loot", g => g.Remove(Find(g, "lgon", "101", 40)),
            "drop 101 (Gold 2) was gone on the host, on the guest not within");

        [Test]
        private static void LootGoneOnGuestOnly() => Caught("loot", g => g.Add(New(55, "lgon", "103")),
            "drop 103 (Relic Boots) was gone on the guest, on the host not within");

        // Taken on the host before it was sent; and told to somebody who came later.
        [Test]
        private static void ShortLivedAndOldLootIsNoMismatch()
        {
            var s = new Session(150);
            s.Guest.RemoveAll(e => e.Key == "104");
            s.Host.Add(New(3, "loot", "90", "Platinum", "", "1.00", "1.00"));
            s.Guest.Add(New(14, "loot", "90", "Platinum", "", "1.00", "1.00"));
            Clean(s, "loot");
        }

        [Test]
        private static void LootThatIsGoneAppears() => Caught("loot", g => g.Add(New(60, "loot", "101", "Gold", "2", "3.00", "4.00")),
            "At 60.0 s drop 101 (Gold 2) fell on the guest, on the host it was gone 15.");

        // The host's drop 91 goes before the guest has loaded the first floor.
        [Test]
        private static void GoneLootToldWhileLoadingMustGoAtOnce()
        {
            foreach (bool removed in new[] { true, false })
            {
                var s = new Session();
                s.Host.Add(New(20, "loot", "91", "Gold", "0", "1.00", "1.00"));
                s.Guest.Add(New(20.02, "loot", "91", "Gold", "0", "1.00", "1.00"));
                s.Host.Add(New(31, "lgon", "91"));
                s.Guest.Add(New(33.6, "loot", "91", "Gold", "0", "1.00", "1.00"));
                if (removed) s.Guest.Add(New(33.7, "lgon", "91"));
                int found = Compare(s).Mismatches.Count(m => m.Kind == "loot");
                T.Check(found == (removed ? 0 : 1), $"removed {removed}: {found} mismatches");
            }
        }

        [Test]
        private static void ItemMissedWhileLoading() => Caught("item", g => g.RemoveAll(e => e.Kind == "item" && e.F[0] == "+Anchor"),
            "At 32.0 s wizard in slot 0: got item Anchor on the host");

        [Test]
        private static void ItemMissingAfterJoining()
        {
            var s = new Session(150);
            s.Host.Add(New(3, "item", "0", "+Cape"));
            var c = Compare(s);
            T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("host has item Cape, guest has none"), "not caught");
            s.Guest.Add(New(8.1, "item", "0", "+Cape"));
            Clean(s, "item handed over when joining");
        }

        // host-counts 2026-12-29_15-16-01, 21.1 to 45.8 s: the test lets relics collect, go and come on the guest's screen alone, and says from when until when.
        [Test]
        private static void RelicsThatATestKeepsApartAreJudgedAtTheEnd()
        {
            foreach (var (what, slot, relic, ends, back, fine) in new[]
            {
                ("as it was", "1", "Mask", 45.0, 44.0, true), ("the rows come just after it", "1", "Mask", 45.0, 45.1, true), ("not said", "", "Mask", 45.0, 44.0, false), ("of another wizard", "0", "Mask", 45.0, 44.0, false),
                ("another relic", "1", "Cape", 45.0, 44.0, false), ("never put right", "1", "Mask", 45.0, 0.0, false), ("put right long after the end", "1", "Mask", 45.0, 55.0, false),
                ("without an end", "1", "Mask", 0.0, 44.0, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.Add(New(20, "item", "1", "+Mask"));
                    screen.Add(New(20, "num", "w1", "Health.armorStat", "0.04"));
                }
                s.Guest.Add(New(40, "item", "1", "-Mask"));
                s.Guest.Add(New(40.2, "num", "w1", "Health.armorStat", "0.00"));
                if (back > 0)
                {
                    s.Guest.Add(New(back, "item", "1", "+Mask"));
                    s.Guest.Add(New(back + 0.1, "num", "w1", "Health.armorStat", "0.04"));
                }
                if (slot != "") s.Host.Add(New(39.9, "apart", "relic", slot, "1", relic));
                if (slot != "" && ends > 0) s.Host.Add(New(ends, "apart", "relic", slot, "0", relic));
                Sort(s);
                var found = Compare(s).Mismatches.Where(m => m.Kind is "item" or "num").ToList();
                T.Check((found.Count == 0) == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        [Test]
        private static void ItemsArriveOnceTheFloorIsBuiltAgain()
        {
            // A guest that comes back to a floor has its wizards only after the floor was built.
            var s = new Session(150);
            s.Host.Add(New(3, "item", "0", "+Cape"));
            long back = s.Guest.FindLast(e => e.Kind == "scene")!.T;
            s.ConnectedAt = (back - Session.T0) / 1000.0;
            s.Guest.RemoveAll(e => e.T < back || (e.Kind == "item" && e.F[0] == "+Boots"));
            Ev Late(string slot, string item) => new Ev { T = back + 2500, Kind = "item", Key = slot, F = new[] { item } };
            s.Guest.Add(Late("0", "+Anchor"));
            s.Guest.Add(Late("1", "+Boots"));
            T.Check(Compare(s).Mismatches.Count(m => m.Kind == "item") == 1, "the missing cape was not caught");
            s.Guest.Add(Late("0", "+Cape"));
            T.Check(Compare(s).Mismatches.All(m => m.Kind != "item"), "items that came with the wizards were reported");
        }

        [Test]
        private static void ValuesResetWhileLoadingAreNoMismatch()
        {
            // The guest builds its wizards anew: full health and no items until the host's values arrive.
            var s = new Session(150);
            s.Guest.Add(New(67.5, "item", "1", "-Boots"));
            s.Guest.Add(New(68.2, "item", "1", "+Boots"));
            s.Guest.Add(New(67.5, "hp", "w1", "100"));
            s.Guest.Add(New(68.2, "hp", "w1", "80"));
            Clean(s, "reset while loading");
        }

        [Test]
        private static void WrongScene() => Caught("scene", g => Find(g, "scene", "-", 60).F[0] = "Floor9", "guest loaded Floor9");

        [Test]
        private static void SceneNeverLoaded() => Caught("scene", g => g.RemoveAll(e => e.T > At(66) && e.Kind != "wiz"),
            "host loaded Floor2, guest never did");

        [Test]
        private static void GuestNeverArrives() => Caught("scene", g => g.RemoveAll(e => e.Kind == "scene" && e.T > At(5)),
            "host is in PlayerRoom, guest is in Title and never arrived there");

        [Test]
        private static void WrongRoom() => Caught("room", g => Find(g, "room", "-", 50).F[0] = "Room7", "Room7");

        // ---- --from ---------------------------------------------------------------------------------

        // Compares the tail only. says == null: the difference is over by then and must be ignored.
        private static void Tail(string kind, Action<List<Ev>> change, string? says, double from = 52)
        {
            foreach (int jitter in new[] { 0, 150 })
            {
                var s = new Session(jitter) { GuestClockOffset = 40_000 };
                change(s.Guest);
                T.Check(Compare(s).Mismatches.Count > 0, $"{kind}: the whole recording should not match");
                if (says == null) { Clean(s, $"{kind} over before the start", At(from)); continue; }
                var c = Compare(s, At(from));
                string text = c.Mismatches.Count == 0 ? "no mismatch" : c.Sentence(c.Mismatches[0]);
                if (jitter == 0) T.Notes.Add($"{kind}: {text}");
                T.Check(c.Mismatches.Count > 0 && c.Mismatches[0].Kind == kind && text.Contains(says), $"jitter {jitter}: \"{says}\" is not in: {text}");
            }
        }

        // The clock can go back a little, and several records can have the same time.
        [Test]
        private static void ListsAndLongestFramesAreAsReadOneByOne()
        {
            var random = new Random(3);
            for (int n = 0; n < 40; n++)
            {
                var text = new System.Text.StringBuilder("WOLREC 1\n0\thdr\t-\thost\t0\t1\t8\tx\tx\n");
                long t = 100;
                for (int i = 0; i < n; i++)
                    text.Append($"{t += random.Next(-30, 60)}\tfeel\t{random.Next(3)}\t{(random.Next(4) == 0 ? "hitchMs" : "frameMs")}\t{random.Next(100)}.5\n");
                var r = Recording.Parse(text.ToString(), "host");
                T.Check(r.InOrder("feel").SequenceEqual(r.Records.Where(x => x.Kind == "feel").OrderBy(x => x.T)), $"{n} records in order");
                T.Check(r.InOrder("feel", "1").SequenceEqual(r.Records.Where(x => x.Kind == "feel" && x.Key == "1").OrderBy(x => x.T)), $"{n} records, those of one");
                T.Check(r.Of("hp").Count == 0 && r.InOrder("feel", "9").Count == 0, "none");
                for (int i = 0; i < 100; i++)
                {
                    long from = random.Next(0, 900), to = from + random.Next(-50, 200);
                    var told = r.Feel("hitchMs"); // these go by their own rows, and a sample that repeats one says nothing
                    double longest = told.Where(x => x.T >= from && x.T - x.Num(1) <= to).Select(x => x.Num(1)).DefaultIfEmpty(0).Max();
                    foreach (var x in r.Records.Where(x => x.Kind == "feel" && x.F[0] == "frameMs" && x.T >= from && !told.Exists(o => o.F[1] == x.F[1])))
                    {
                        longest = Math.Max(longest, x.Num(1));
                        if (x.T >= to) break;
                    }
                    T.Check(r.LongestFrame(from, to) == longest, $"{n} records, from {from} to {to}: {r.LongestFrame(from, to)} instead of {longest}");
                }
            }
        }

        [Test(Long = true)]
        private static void TailOfACleanPairIsClean()
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                var s = new Session(150, seed) { EstimateErrorMs = 60 };
                Recording host = Recording.Parse(s.HostText(), "host"), guest = Recording.Parse(s.GuestText(), "guest");
                for (double from = 0; from < 97; from += 0.7)
                {
                    try { Clean(new Comparer(host, guest, Default, At(from)), $"seed {seed}, from {from:0.0} s"); }
                    catch (BadInputException e) { T.Check(false, $"seed {seed}, from {from:0.0} s: {e.Message}"); }
                }
            }
        }

        [Test]
        private static void TailIgnoresWhatIsOver()
        {
            Tail("hp", g => { g.Add(New(45, "hp", "w1", "33")); g.Add(New(49, "hp", "w1", "80")); }, null);
            Tail("gold", g => { g.Add(New(47, "gold", "1", "999", "0")); g.Add(New(49.5, "gold", "1", "30", "0")); }, null, 50.05);
            Tail("item", g => { g.Add(New(45, "item", "0", "+Mask")); g.Add(New(49, "item", "0", "-Mask")); }, null);
            Tail("wiz", g => g.RemoveAll(e => e.Kind == "wiz" && e.Key == "0" && e.T > At(45) && e.T < At(49)), null);
            Tail("wst", g => g.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(45) && e.T < At(49)), null);
            Tail("dead", g => g.Add(New(46, "dead", "w1")), null);
            // Enemy 2 dies at 48 s with the wrong health; it is gone by the start.
            Tail("hp", g => Find(g, "hp", "e2", 47).F[0] = "7", null);
            Tail("scene", g => { g.Add(New(45, "scene", "-", "Title")); g.Add(New(47, "scene", "-", "Floor1")); g.Add(New(47.5, "loot", "102", "Health", "", "5.00", "4.00")); }, null, 60);
        }

        [Test]
        private static void TailCatchesWhatIsWrongAtTheStart()
        {
            Tail("hp", g => g.Add(New(45, "hp", "w1", "33")), "At 52.0 s wizard in slot 1: guest hp 33, host never had 33 within 1.0 s (host had 80)");
            Tail("hp", g => { g.Add(New(45, "hp", "w1", "33")); g.Add(New(52.4, "hp", "w1", "80")); }, "At 52.0 s wizard in slot 1: guest hp 33");
            Tail("hp", g => g.Remove(Find(g, "hp", "w1", 38)), "At 52.0 s wizard in slot 1: guest hp 100");
            Tail("hp", g => g.Add(New(49, "hp", "e4", "12")), "At 50.0 s enemy 4 (Knight): guest hp 12", 50);
            Tail("gold", g => { foreach (var e in g.Where(e => e.Kind == "gold" && e.Key == "1")) e.F[0] = (e.Num(0) + 1).ToString(); }, "At 53.0 s the purse: guest gold 51", 53);
            Tail("item", g => g.RemoveAll(e => e.Kind == "item" && e.F[0] == "+Anchor"), "At 52.0 s wizard in slot 0: guest has no item Anchor, host has it");
            Tail("item", g => g.Add(New(45, "item", "0", "+Mask")), "At 52.0 s wizard in slot 0: guest has item Mask, host has none");
            Tail("loot", g => g.RemoveAll(e => e.Key == "103" && e.Kind == "loot"), "At 55.0 s drop 103 (Relic Boots) lies on the host, not on the guest", 55);
            Tail("loot", g => g.RemoveAll(e => e.Key == "101" && e.Kind == "lgon"), "At 52.0 s drop 101 (Gold 2) lies on the guest, not on the host");
            Tail("esp", g => Find(g, "esp", "5", 40).F[0] = "Golem", "At 50.0 s enemy 5: host spawned Archer, guest spawned Golem", 50);
            Tail("scene", g =>
            {
                g.RemoveAll(e => e.T > At(45) && e.Kind != "wiz");
                g.Add(New(45, "scene", "-", "Title"));
            }, "At 52.0 s host is in Floor1, guest is in Title and never arrived there");
        }

        [Test]
        private static void TailCatchesEnemiesAndWizardsOnOneSide()
        {
            // Enemy 2 dies on the host at 48 s and lives on at the guest; then the other way round.
            Tail("ene", g =>
            {
                g.RemoveAll(e => e.T > At(47.9) && e.T < At(60) && ((e.Kind is "est" or "edie" && e.Key == "2") || e.Key == "e2"));
                for (double t = 48; t < 60; t += 0.1) g.Add(New(t, "ene", "2", "20.00", "0.00", "25", "Chase"));
            }, "enemy 2 (Knight): guest shows it, host does not");
            Tail("ene", g => g.RemoveAll(e => e.Kind == "ene" && e.Key == "4" && e.T > At(46) && e.T < At(60)),
                "enemy 4 (Knight): host shows it, guest does not", 48);

            foreach (bool onGuest in new[] { false, true })
            {
                var s = new Session();
                (onGuest ? s.Guest : s.Host).RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(45));
                (onGuest ? s.Guest : s.Host).Add(New(45, "wst", "0", "Dead", "-"));
                var c = Compare(s, At(52));
                T.Check(c.Mismatches.Any(m => m.Kind == "dead" && m.T == At(52) && m.Text ==
                    (onGuest ? "wizard in slot 0: alive on the host, dead on the guest" : "wizard in slot 0: dead on the host, alive on the guest")), "dead at the start");
            }
        }

        [Test]
        private static void TailWithAnOpenSceneChangeIsNoMatch()
        {
            // The host loads the second floor at 68.5 s, the guest never does. After 11 s it may still be loading, after 31 s not.
            foreach (double end in new[] { 80, 100 })
            {
                var s = new Session();
                s.Host.RemoveAll(e => e.T > At(end));
                s.Guest.RemoveAll(e => e.T > At(end) || (e.T > At(66) && e.Kind != "wiz"));
                try { T.Check(Compare(s, At(72)).Mismatches.FirstOrDefault()?.Kind == "scene" && end == 100, $"end {end}: must be a scene mismatch only once the wait is over"); }
                catch (BadInputException) { T.Check(end == 80, $"end {end}: refused"); }
            }
        }

        [Test]
        private static void TailStillCatchesLaterMismatches() =>
            Tail("dead", g => g.Remove(Find(g, "dead", "w0", 0)), "At 90.0 s wizard in slot 0: died on the host");

        // ---- the program itself ---------------------------------------------------------------------

        private static (int Code, string Text) Run(params string[] args)
        {
            var output = new StringWriter();
            return (Program.Run(args, output), output.ToString());
        }

        [Test]
        private static void ADifferenceIsToldWithTheBuildItBelongsTo()
        {
            string dir = Directory.CreateTempSubdirectory("SyncCompare").FullName;
            try
            {
                string Told(bool worn, bool wrong)
                {
                    var s = new Session();
                    if (worn)
                        foreach (var screen in new[] { s.Host, s.Guest })
                        {
                            screen.Add(New(30, "wear", "0", "Hope", "Arc,Dash,Fan,-,-,-"));
                            screen.Add(New(30, "wear", "1", "Rogue", "Ball,Dash,Orb,-,-,-"));
                            screen.Add(New(60, "wear", "1", "Venture", "Ball,Dash,Orb,-,-,-"));
                        }
                    if (wrong)
                        foreach (double t in new[] { 50.5, 61.5, 63.5 }) s.Host.Add(New(t, "item", "0", "+Mask" + t));
                    File.WriteAllText(Path.Combine(dir, "host"), s.HostText());
                    File.WriteAllText(Path.Combine(dir, "guest"), s.GuestText());
                    return Run(Path.Combine(dir, "host"), Path.Combine(dir, "guest")).Text;
                }
                string text = Told(worn: true, wrong: true);
                T.Check(text.Contains("  The wizards wore then: slot 0: Hope, Arc,Dash,Fan,-,-,-, relics Anchor Mask50.5 / slot 1: Rogue, Ball,Dash,Orb,-,-,-, relics Boots"), text);
                T.Check(text.Contains("Mismatches by what the wizards wore and carried:") && text.Contains("slot 1: Venture"), text);
                T.Check(!Told(worn: true, wrong: false).Contains("wore"), "nothing is wrong");
                T.Check(!Told(worn: false, wrong: true).Contains("wore"), "an older recording");
            }
            finally { Directory.Delete(dir, true); }
        }

        // Newer recordings of test builds say beside a long frame what the computer and the mod did in it.
        [Test]
        private static void ALongFrameIsToldWithItsCauses()
        {
            string dir = Directory.CreateTempSubdirectory("SyncCompare").FullName;
            try
            {
                foreach (bool causes in new[] { true, false })
                {
                    var s = new Session();
                    void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                    Add("hitchMs", "910.00");
                    if (causes)
                    {
                        Add("hitchGc", "1.00", "412");
                        Add("hitchModMs", "3.40", "enemy sync");
                        Add("hitchSendMs", "2.20", "enemy stream", "1.90");
                        Add("hitchLogMs", "264.40", "no stage", "263.80");
                        Add("hitchCpuMs", "31.00");
                        Add("hitchBusyPct", "97.60", "88");
                        Add("hitchFaults", "5021.00");
                    }
                    File.WriteAllText(Path.Combine(dir, "host"), s.HostText());
                    File.WriteAllText(Path.Combine(dir, "guest"), s.GuestText());
                    string text = Run(Path.Combine(dir, "host"), Path.Combine(dir, "guest")).Text;
                    T.Check(text.Contains("The guest's game stood still in one long frame: 1, 910 ms at"), "the frame\n" + text);
                    T.Check(text.Contains(": garbage collections 1 (memory 412 MB), the mod's stages 3 ms (most: enemy sync), "
                                          + "2 ms in sending (longest 2 ms, enemy stream), 264 ms in writing the log (longest 264 ms, no stage), main thread ran 31 ms, "
                                          + "computer 98 % busy, memory 88 % full, 5021 pages of memory fetched") == causes
                            && text.Contains("garbage") == causes, $"causes {causes}\n{text}");
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        // What a long frame explains is not told as a difference, so the frame itself must not come from the mod.
        [Test]
        private static void ALongFrameByTheModIsAMismatch()
        {
            // name, when it ends, the mod's stages (ms), the slowest, its time, the main thread (ms), mismatch, warning
            foreach (var (name, end, mod, stage, its, cpu, wrong, warns) in new[]
            {
                ("the mod ran", 52.95, "160.00", "enemy sync", "150.00", "200.00", true, false),
                ("older recording", 52.95, "160.00", "enemy sync", null, "200.00", true, false),
                ("just under the limit", 52.95, "149.00", "enemy sync", "140.00", "200.00", false, false),
                ("its stage had to wait", 52.95, "600.00", "enemy sync", "590.00", "20.00", true, false),
                ("it waited for a lock or a file", 52.95, "200.00", "enemy stream", "199.00", "0.00", true, false),
                ("the test's input slept", 52.95, "153.00", "scripted input", "150.00", "0.00", false, false), // late-release-arcana-stall-versus 2026-12-29_17-44-55
                ("a stage of the tests", 52.95, "600.00", "autotest", "590.00", "240.00", false, false),
                ("a stage of the tests, older", 52.95, "600.00", "feel: walk", null, "240.00", false, true), // told: how long the mod's other stages took is not known
                ("the same, too short for the mod", 52.95, "140.00", "feel: walk", null, "150.00", false, false),
                ("the mod beside a stage of the tests", 52.95, "600.00", "autotest", "400.00", "610.00", true, false),
                ("the game ran", 52.95, "3.00", "enemy sync", "2.00", "700.00", false, true),
                ("the game ran too long", 52.95, "3.00", "enemy sync", "2.00", "1000.00", true, false),
                ("the test ran too long", 52.95, "900.00", "autotest", "890.00", "1000.00", false, true),
                ("the frame after it was the long one", 52.95, "1600.00", "enemy sync", "1590.00", "1700.00", false, true),
                ("behind the loading screen", 69.6, "600.00", "enemy sync", "590.00", "700.00", false, false),
                ("no causes", 52.95, null, "", null, "", false, true),
            })
                foreach (bool guest in new[] { true, false })
                {
                    var s = new Session();
                    var list = guest ? s.Guest : s.Host;
                    list.Add(New(end, "feel", "-", "hitchMs", "910.00"));
                    if (mod != null)
                    {
                        list.Add(New(end, "feel", "-", its == null ? new[] { "hitchModMs", mod, stage } : new[] { "hitchModMs", mod, stage, its }));
                        list.Add(New(end, "feel", "-", "hitchCpuMs", cpu));
                    }
                    var c = Compare(s);
                    T.Check(c.Mismatches.Any(m => m.Kind == "feel" && (m.Text.Contains("the mod itself ran") || m.Text.Contains("because it worked"))) == wrong && c.Mismatches.Count == (wrong ? 1 : 0),
                        $"{name}, guest {guest}: " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                    T.Check(c.Warnings.Count == (warns ? 1 : 0), $"{name}, guest {guest}: " + string.Join(" | ", c.Warnings));
                }
        }

        // A stage that only test builds have is not the mod's part, and one that players have never counts as the test's.
        [Test]
        private static void TheStagesThatOnlyTestsHaveAreListed()
        {
            string? root = AppContext.BaseDirectory;
            while (root != null && !Directory.Exists(Path.Combine(root, "WolMultiplayer", "AutoTest"))) root = Path.GetDirectoryName(root);
            T.Check(root != null, "needs the repository");
            var tests = new HashSet<string>();
            var players = new HashSet<string>();
            string[] recording = { "sync recorder", "save problem key" }; // the recording itself, which a player can switch on
            foreach (string file in Directory.GetFiles(Path.Combine(root!, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)) continue;
                var debug = new Stack<bool>();
                foreach (string line in File.ReadLines(file).Select(l => l.Trim()))
                {
                    if (line.StartsWith("#if")) debug.Push(line == "#if DEBUG");
                    else if (line.StartsWith("#else")) { debug.Pop(); debug.Push(false); }
                    else if (line.StartsWith("#endif")) debug.Pop();
                    foreach (System.Text.RegularExpressions.Match stage in System.Text.RegularExpressions.Regex.Matches(line, "Pump\\.Add\\([^,\"]+, \"([^\"]+)\""))
                        (debug.Contains(true) || file.Contains("AutoTest") ? tests : players).Add(stage.Groups[1].Value);
                }
            }
            T.Check(tests.Count > 10 && players.Count > 50, $"{tests.Count} and {players.Count} stages found");
            T.Check(!tests.Except(Recording.TestStages).Any(), "only tests have these stages, they belong into Recording.TestStages: " + string.Join(", ", tests.Except(Recording.TestStages)));
            T.Check(!players.Intersect(Recording.TestStages).Except(recording).Any(), "players have these stages too: " + string.Join(", ", players.Intersect(Recording.TestStages).Except(recording)));
        }

        // held-casts-versus 2026-12-29_20-09-29, 10.6 s: the first wizard was made on a full computer. The recording cannot tell that from a stage that waits for a lock or a file, so
        // how little the main thread ran in the mod's stages is told and excuses nothing.
        [Test]
        private static void ThatTheModOnlyWaitedIsNoExcuse()
        {
            foreach (var (name, ran, cpu, busy, others) in new[]
            {
                ("an older recording", "", "234.38", "100.00", "13.77"),
                ("on a full computer", "78.13", "234.38", "100.00", "13.77"),
                ("for a lock or a file, 200 ms", "0.00", "234.38", "30.00", "1.00"),
                ("the same on a full computer", "0.00", "234.38", "100.00", "13.77"),
            })
            {
                var s = new Session();
                void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                Add("hitchMs", "520.87");
                Add("hitchGc", "0.00", "123");
                Add("hitchModMs", "200.00", "player state", "190.00");
                if (ran != "") Add("hitchModCpuMs", ran);
                Add("hitchCpuMs", cpu);
                Add("hitchBusyPct", busy, "78");
                Add("hitchOthersMs", others);
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Text.Contains("the mod itself ran"), name + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
            }
        }

        // Only what Windows said of the thread excuses such a wait: ready, and no processor free.
        // last-shots-1 2026-12-30_15-42-24, 19.7 s: the test's nap ran inside a stage of the mod.
        [Test]
        private static void ANapOfTheTestInAStageOfTheModIsNotTheModsWork()
        {
            foreach (var (name, long_, at, slot, asked, excused) in new[]
            {
                ("as in the run", 257, 52.694, "1", "250", true), ("the mod took longer than that", 420, 52.531, "1", "250", false), ("not said", 257, 0.0, "1", "250", false),
                ("said for a shorter one", 257, 52.694, "1", "100", false), ("said for a longer one", 257, 52.694, "1", "500", false), ("said earlier", 257, 52.0, "1", "250", false),
                ("another game's", 257, 52.694, "2", "250", false),
            })
            {
                var s = new Session();
                if (at > 0) s.Guest.Add(New(at, "apart", "nap", slot, asked));
                void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                Add("hitchMs", long_ + ".15");
                Add("hitchGc", "0.00", "145");
                Add("hitchModMs", long_ - 5 + ".50", "enemy sync", long_ - 7 + ".83");
                Add("hitchModCpuMs", "0.00");
                Add("hitchCpuMs", "0.00");
                Add("hitchBusyPct", "89.97", "77");
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Count(m => m.Text.Contains("the mod itself ran")) == (excused ? 0 : 1) && c.Excused.Any(e => e.Rule == "NapOfTheTestInAStageOfTheMod") == excused,
                    name + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
            }
        }

        [Test]
        private static void AStageWithoutAProcessorIsNotTheModsWork()
        {
            foreach (var (name, ready, stage, busy, worked, excused) in new[]
            {
                ("ready nearly all the time", "180.00", "broken props", "100.00", "15.63", true),
                ("ready for a moment", "30.00", "broken props", "100.00", "15.63", false),
                ("a computer with room", "180.00", "broken props", "60.00", "15.63", false),
                ("it worked for most of it", "180.00", "broken props", "100.00", "140.63", false),
                ("the test's stage was ready", "180.00", "autotest", "100.00", "15.63", false),
                ("it waited for a lock", "", "", "100.00", "0.00", false),
            })
            {
                var s = new Session();
                void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                Add("hitchMs", "360.63");
                Add("hitchGc", "0.00", "150");
                Add("hitchModMs", "240.00", "broken props", "235.00");
                Add("hitchModCpuMs", worked);
                if (ready != "") Add("hitchReadyMs", ready, stage);
                else Add("hitchWaitMs", "200.00", "broken props", "37.00");
                if (ready == "")
                {
                    Add("hitchSaveMs", "190.00", "broken props", "188.00");
                    Add("hitchBesideMs", "150.00", "scan.exe 150, build.exe 20");
                    Add("hitchThreadsMs", "12.00", "9 pages from the disk, 340 MB more in use");
                }
                Add("hitchCpuMs", "78.00");
                Add("hitchBusyPct", busy, "81");
                var c = Compare(s);
                T.Check(c.Mismatches.Count == 0 == excused && c.Excused.Any(e => e.Rule == "NoProcessorForAStageOfTheMod") == excused,
                    name + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                string note = Recording.Parse(s.GuestText(), "guest").CauseOf(Session.T0 + (long)Math.Round(52.95 * 1000));
                T.Check(ready != "" || note.Contains("it waited in the stage broken props for a lock or another thread"), note);
                T.Check(ready != "" || note.Contains("190 ms in writing the game's save (longest 188 ms, broken props)") && note.Contains("other programs ran (ms): scan.exe 150, build.exe 20")
                    && note.Contains("the game's other threads 12 ms, 9 pages from the disk, 340 MB more in use"), note);
            }
        }

        // moments-random-fight 2026-12-30_06-19-51, 29.8 s: fifteen relics in one picture of 141 ms, which is no long frame yet.
        [Test]
        private static void WhatTheModWorksInOnePictureHasALimit()
        {
            foreach (var (name, worked, stage, its, collected, rush, wrong) in new[]
            {
                ("as it was", "125.00", "relics of the others", "133.22", "", false, true),
                ("the most that was seen besides", "62.50", "enemy sync", "66.88", "", false, false),
                ("a stage of the tests", "125.00", "autotest", "120.00", "", false, false),
                ("a garbage collection", "125.00", "relics of the others", "133.22", "100.00", false, false),
                ("the game opens its portal", "125.00", "message handlers", "133.22", "", true, false),
                ("an older recording", "", "relics of the others", "133.22", "", false, false),
            })
                foreach (bool guest in new[] { true, false })
                {
                    var s = new Session();
                    var list = guest ? s.Guest : s.Host;
                    void Add(params string[] fields) => list.Add(New(52.95, "feel", "-", fields));
                    Add("hitchMs", "141.09");
                    if (collected != "") Add("hitchGcMs", collected, stage);
                    Add("hitchModMs", "134.86", stage, its);
                    if (worked != "") Add("hitchModCpuMs", worked);
                    Add("hitchCpuMs", "125.00");
                    if (rush) foreach (var both in new[] { s.Host, s.Guest }) both.Add(New(52.95, "run", "bossRush", "1"));
                    var c = Compare(s);
                    T.Check(c.Mismatches.Count(m => m.Text.Contains("mod worked for 125 ms in one picture")) == (wrong ? 1 : 0) && c.Mismatches.Count == (wrong ? 1 : 0),
                        $"{name}, guest {guest}: " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                    T.Check(c.Excused.Any(e => e.Rule == "TheGameOpensThePortalOfTheBossRush") == rush, name + ", the rule");
                }
        }

        // playthrough-loop 2026-12-28_09-57-30, 934.3 s on the third screen: 267 MB were collected while the mod read the input.
        [Test]
        private static void AGarbageCollectionInAStageOfTheModIsNotTheModsWork()
        {
            // the stage that it fell into, its time, the memory (MB), the mod's stages (ms), the main thread (ms), mismatch
            foreach (var (name, stage, its, mb, mod, cpu, wrong) in new[]
            {
                ("as it was", "input capture", "290.60", "267", "291.00", "203.00", false),
                ("the mod ran longer than one takes", "input capture", "490.00", "267", "491.00", "480.00", true),
                ("a small memory", "input capture", "290.60", "40", "291.00", "203.00", true),
                ("a short stage", "names", "12.00", "267", "291.00", "203.00", true),
                ("none", null, "", "267", "291.00", "203.00", true),
            })
            {
                var s = new Session();
                void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                Add("hitchMs", "503.00");
                Add("hitchGc", stage == null ? "0.00" : "1.00", mb);
                if (stage != null) Add("hitchGcMs", its, stage);
                Add("hitchModMs", mod, "input capture", "290.60");
                Add("hitchCpuMs", cpu);
                var c = Compare(s);
                T.Check(c.Mismatches.Count(m => m.Text.Contains("the mod itself ran")) == (wrong ? 1 : 0) && c.Mismatches.Count == (wrong ? 1 : 0),
                    name + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "CollectedInAStageOfTheMod") == !wrong, name + ", the rule");
            }
        }

        // at-rest-2-versus 2026-12-31_00-06-57, 58.5 s: 142 MB were collected on a full computer, 320 ms for 125 ms of work.
        [Test]
        private static void AGarbageCollectionOnAFullComputerTakesLonger()
        {
            foreach (var (name, frame, gc, held, wrong) in new[]
            {
                ("as it was", "327.84", "1.00", "251.96", false),
                ("the sleeping thread woke in time: the stage waited for a file", "327.84", "1.00", "1.40", true),
                ("it was held up, but perhaps before the stage", "560.00", "1.00", "251.96", true),
                ("nothing was collected", "327.84", "0.00", "251.96", true),
                ("an older recording", "327.84", "1.00", "", true),
            })
            {
                var s = new Session();
                void Add(params string[] fields) => s.Guest.Add(New(52.95, "feel", "-", fields));
                Add("hitchMs", frame);
                Add("hitchGc", gc, "142");
                if (gc != "0.00") Add("hitchGcMs", "320.31", "pings and emotes");
                Add("hitchModMs", "321.39", "pings and emotes", "320.31");
                Add("hitchModCpuMs", gc != "0.00" ? "125.00" : "31.25"); // more work without a collection is told by itself
                Add("hitchCpuMs", "125.00");
                Add("hitchBusyPct", "100.00", "86");
                if (held != "") Add("hitchOthersMs", held);
                var c = Compare(s);
                T.Check(c.Mismatches.Count(m => m.Text.Contains("the mod itself ran")) == (wrong ? 1 : 0) && c.Mismatches.Count == (wrong ? 1 : 0),
                    name + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
                T.Check(c.Excused.Any(e => e.Rule == "CollectedInAStageOfTheMod") == !wrong, name + ", the rule");
            }
        }

        // playthrough-earth 2026-12-28_10-19-24, 802.0 s: a lancer's dash is one drawing of 17 ms.
        [Test]
        private static void TheSpeedOfASingleDrawingIsNotCompared()
        {
            foreach (string whole in new[] { "17", "340", "0", "" }) // "": an older recording
            {
                var s = new Session();
                foreach (var (screen, to) in new[] { (s.Host, "0.00"), (s.Guest, "4.95") })
                {
                    screen.Add(New(50, "esp", "900", "Lancer", "1.00", "2.00"));
                    screen.Add(New(51.4, "pic", "e900", whole == "" ? new[] { "Dash", "0.00", to, "248", "265", "0.00" } : new[] { "Dash", "0.00", to, "248", "265", "0.00", whole }));
                    screen.Add(New(52, "edie", "900"));
                }
                var c = ComparePictures(s, r => r.SpeedPercent = 25);
                T.Check(c.Mismatches.Count(m => m.Text.Contains("times through in a second")) == (whole == "17" ? 0 : 1),
                    $"{whole}: " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
            }
        }

        // helpers 2026-12-27_21-22-05, 64.8 s: two frames of 0.28 s in a row on the guest. Each is written down in the frame after it, the first
        // so only when the second was over: 282 ms at 79249, 285 ms at 79324, 64 ms at 79335. The knight walked on the host in the first.
        // The guest's pictures there: 78974, 79249, 79324, 79335. So the second frame ended at 79249, at the row of the first (the test had 79271 until 2026-12-29).
        [Test]
        private static void OfTwoLongFramesInARowEachIsWhereItWas()
        {
            Recording Of(params (long At, string Ms)[] rows)
            {
                var s = new Session();
                foreach (var (at, ms) in rows)
                {
                    s.Guest.Add(new Ev { T = at, Kind = "feel", Key = "-", F = new[] { "hitchMs", ms } });
                    s.Guest.Add(new Ev { T = at, Kind = "feel", Key = "-", F = new[] { "hitchCpuMs", ms == "285.09" ? "20.00" : "10.00" } });
                }
                return Recording.Parse(s.GuestText(), "guest");
            }
            long t = At(50);
            var real = Of((t + 249, "282.86"), (t + 324, "285.09"), (t + 335, "63.72"));
            T.Check(real.Stalls.Count == 2 && real.Stalls[1] == (t - 36, t + 249) && real.Stalls[0] == (t - 319, t - 37),
                string.Join(", ", real.Stalls.Select(s => $"{s.From - t} to {s.To - t}")));
            T.Check(real.CauseOf(real.Stalls[0].To).Contains("ran 10 ms") && real.CauseOf(real.Stalls[1].To).Contains("ran 20 ms"), "each with its own causes");
            var apart = Of((t, "300.00"), (t + 400, "300.00"));
            T.Check(apart.Stalls.SequenceEqual(new[] { (t - 300, t), (t + 100, t + 400) }), "frames between them: nothing changes");
        }

        // versus-match-chaos 2026-12-30_00-37-58, 110.4 to 111.1 s: the computer was full. The frame of 254 ms ended at 821 and was written 123 ms later, for the game caught up with its steps first.
        // The next one, of 224, ended 11 ms before its own row. Measured from the row of the one before it seemed to lie too close, and was put there, 117 ms too early.
        [Test]
        private static void ALongFrameIsMeasuredFromTheEndOfTheOneBeforeAndNotFromItsRow()
        {
            var s = new Session();
            long t = At(50);
            s.Guest.RemoveAll(e => e.T > t + 400 && e.T < t + 1140);
            foreach (int at in new[] { 407, 440, 491, 574, 576, 622, 821, 836, 842, 873, 890, 909, 946, 1050, 1064, 1104, 1122 })
                s.Guest.Add(new Ev { T = t + at, Kind = "feel", Key = "-", F = new[] { "offDist", "0.03" } });
            foreach (var (at, ms) in new[] { (407, "113.72"), (575, "129.64"), (944, "254.16"), (1061, "223.84"), (1105, "58.00") })
                s.Guest.Add(new Ev { T = t + at, Kind = "feel", Key = "-", F = new[] { "hitchMs", ms } });
            long EndOf(string ms) => Recording.Parse(s.GuestText(), "guest").Feel("hitchMs").Single(r => r.F[1] == ms).T - t;
            T.Check(EndOf("254.16") == 821, $"the frame that was written late: {EndOf("254.16")}");
            T.Check(EndOf("223.84") == 1061, $"the one after it: {EndOf("223.84")}");
        }

        // ground-aims 2026-12-30_06-26-33, 201.2 s: the recorder's memory was cleared in a frame of 105 ms, 6 ms after it had begun, and what the recorder wrote right after that ended the silence 13 ms before
        // the frame. Its own row was right. The frame seemed to be over sooner, and TurnedAsALongFrameEnded (Sides.cs), made for just that moment, found 31 ms beside it.
        [Test]
        private static void AFrameInWhichTheGameWroteBeforeItsEndKeepsItsRow()
        {
            foreach (var (what, ms, row, end) in new[] { ("as recorded", "104.60", 231, 231L), ("one that began and ended with the silence", "93.00", 231, 216L), ("one that began sooner", "115.00", 231, 216L),
                ("only a few ms of it had rows (versus-match-chaos 2026-12-30_00-37-58, 95.6 s)", "97.80", 220, 216L) })
            {
                var s = new Session();
                long t = At(50);
                s.Guest.RemoveAll(e => e.T > t && e.T < t + 300);
                foreach (int at in new[] { 20, 40, 57, 74, 91, 107, 123, 216, 229, 232, 247, 264, 281 }) s.Guest.Add(new Ev { T = t + at, Kind = "feel", Key = "-", F = new[] { "offDist", "0.03" } });
                s.Guest.Add(new Ev { T = t + row, Kind = "feel", Key = "-", F = new[] { "hitchMs", ms } });
                long found = Recording.Parse(s.GuestText(), "guest").Feel("hitchMs").Single(r => r.F[1] == ms).T - t;
                T.Check(found == end, $"{what}: {found}");
            }
        }

        // playthrough-hard 2026-12-29_21-17-38, 694.6 s: 530 to 551 was the silence between two usual frames; the slow one had 551 and 563 in it and ended at its own row.
        [Test]
        private static void ASilenceBetweenTwoUsualFramesIsNoSlowFrame()
        {
            foreach (var (what, wrote, end) in new[] { ("as it was", new[] { 513, 530, 551, 563, 571, 576, 588 }, 576L), ("a real silence", new[] { 513, 530, 557, 563, 571, 576, 588 }, 557L) })
            {
                var s = new Session();
                long t = At(50);
                s.Guest.RemoveAll(e => e.T > t + 500 && e.T < t + 600);
                foreach (int at in wrote) s.Guest.Add(new Ev { T = t + at, Kind = "feel", Key = "-", F = new[] { "offDist", "0.03" } });
                foreach (var e in s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs")) e.F = new[] { "frameMs", "17.15" }; // 60 pictures a second
                s.Guest.Add(new Ev { T = t + 576, Kind = "feel", Key = "-", F = new[] { "slowMs", "28.79" } });
                long found = Recording.Parse(s.GuestText(), "guest").Feel("slowMs").Single(r => r.F[1] == "28.79").T - t;
                T.Check(found == end, $"{what}: {found}");
            }
        }

        // relics-duel-9 2026-12-30_19-34-32, 119.5 s (151816 and on): the game wrote in the middle of a frame of 29.6 ms, and the frame was put on the silence of 33 ms before it.
        [Test]
        private static void ASlowFrameInWhichTheGameWroteStaysAtItsRow()
        {
            foreach (var (what, began, end) in new[] { ("as it was", 516, 547L), ("nothing begins where it began", 512, 512L) })
            {
                var s = new Session();
                long t = At(50);
                s.Host.RemoveAll(e => e.T > t + 460 && e.T < t + 600);
                foreach (int at in new[] { 471, 483, began, 535, 545, 547, 563, 580 }) s.Host.Add(new Ev { T = t + at, Kind = "feel", Key = "-", F = new[] { "offDist", "0.03" } });
                foreach (var e in s.Host.Where(e => e.Kind == "feel" && e.F[0] == "frameMs")) e.F = new[] { "frameMs", "17.15" };
                s.Host.Add(new Ev { T = t + 547, Kind = "feel", Key = "-", F = new[] { "slowMs", "29.63" } });
                var game = Recording.Parse(s.HostText(), "host");
                long found = game.Feel("slowMs").Single(r => r.F[1] == "29.63").T - t;
                T.Check(found == end, $"{what}: {found}");
                T.Check(game.AtMostAFrame(t + began, t + 546) == (end == 547), $"{what}: a slide from its beginning to its end");
            }
        }

        // The rules for a long frame hold from 50 ms on: how much of the time that is has its line, and too much of it a warning.
        [Test]
        private static void AGameThatAlwaysHasLongFramesIsAWarning()
        {
            foreach (var (what, frames, warns) in new[] { ("now and then", 20, false), ("nearly always", 150, true) })
                foreach (bool guest in new[] { true, false })
                {
                    var s = new Session();
                    var side = guest ? s.Guest : s.Host;
                    for (int i = 0; i < frames; i++) side.Add(New(35 + 0.15 * i, "feel", "-", "hitchMs", "100.00"));
                    side.ByTime();
                    var c = Compare(s);
                    T.Check(c.OverLongFrames.Count == 1 && c.OverLongFrames[0].Frames == frames && Math.Abs(c.OverLongFrames[0].Ms - 100 * frames) < 1, $"{what}, guest {guest}: counted");
                    T.Check(c.Warnings.Exists(w => w.Contains("so this comparison says little") && w.StartsWith(guest ? "the guest's" : "the host's")) == warns, $"{what}, guest {guest}: {string.Join(" | ", c.Warnings)}");
                }
            T.Check(Compare(new Session()).OverLongFrames.Count == 0, "none");
        }

        // A recorder that stops writing something takes away what a rule goes by.
        [Test]
        private static void WhatARecordingDoesNotSayIsAWarning()
        {
            foreach (bool guest in new[] { true, false })
            {
                string who = guest ? "the guest's" : "the host's";
                var s = new Session();
                (guest ? s.Guest : s.Host).RemoveAll(e => e.Kind == "turn");
                T.Check(Compare(s).Warnings.Count(w => w.StartsWith(who) && w.Contains("has no \"turn\"")) == 1, who + " without turn");
                s = new Session();
                var pic = (guest ? s.Guest : s.Host).FindLast(e => e.Kind == "pic")!;
                pic.F = pic.F[..5];
                T.Check(Compare(s).Warnings.Count(w => w.StartsWith(who) && w.Contains("mirrored")) == 1, who + " without the mirrored part");
            }
            T.Check(Compare(new Session()).Warnings.Count == 0, "a recording of today");
        }

        // moments-4 2026-12-29_01-30-53, 260.9 s: the test had let that game stand still.
        [Test]
        private static void OnlyTheHoleThatTheTestMadeIsLeftOut()
        {
            foreach (var (what, onHost, slot, at, asked, left) in new[]
            {
                ("the guest's own", false, "1", 44.505, "1500", true), ("the host's own", true, "0", 44.505, "1500", true), ("two naps in it", false, "1", 44.505, "750", true),
                ("not said", false, "1", 0.0, "1500", false), ("much longer than said", false, "1", 44.505, "1100", false), ("said earlier", false, "1", 42.0, "1500", false),
                ("said for later", false, "1", 46.5, "1500", false), ("another game's", false, "2", 44.505, "1500", false), ("said by the other game", true, "1", 44.505, "1500", false),
            })
            {
                var s = new Session();
                (onHost ? s.Host : s.Guest).Add(New(46, "feel", "-", "hitchMs", "1505.00"));
                if (at > 0)
                    for (int i = 0; i < (asked == "750" ? 2 : 1); i++) (what == "said by the other game" ? s.Guest : onHost ? s.Host : s.Guest).Add(New(at + 0.75 * i, "apart", "nap", slot, asked));
                s.Host.ByTime();
                s.Guest.ByTime();
                s.Guest.Add(Strike(46.1, 300, 300, "e3"));
                var c = Compare(s);
                T.Check(c.Mismatches.Count(m => m.Kind == "feel") == (left ? 0 : 1), $"{what}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                T.Check(c.InHoles.Count == 1 && c.Warnings.Exists(w => w.Contains("the test wanted it") && w.Contains("atk 1")) == left, what + ": told all the same");
            }
        }

        // moments-random 2026-12-29_01-12-12, 281.3 s.
        [Test]
        private static void AnOrbThatIsBackSparklesOnTheGuestAlone()
        {
            foreach (var (what, kind, at, clean) in new[] { ("as in the run", "Health", 50.0, true), ("a coin", "Gold", 50.0, false), ("another moment", "Health", 50.3, false) })
            {
                var s = new Session();
                s.Guest.Add(New(at, "back", "loot", kind, "1.51"));
                s.Guest.Add(New(50, "cos", "900", "SparkleAura", "1.00", "2.00"));
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "cos") != clean, what);
            }
        }

        // moments-4 2026-12-29_01-40-28, 191.3 s: the signature's ball is held for a while.
        [Test]
        private static void ABallLetGoAtItsTargetHasATrailOnOneScreen()
        {
            // The next ball of its volley: spells-fire 2026-12-30_23-02-56, 231.3 s.
            foreach (var (what, burst, hostHitMs, guestHitMs, next, clean) in new[]
                { ("as in the run", true, 710, 712, false, true), ("no burst", false, 710, 712, false, false), ("the host's flew on", true, 900, 712, false, false), ("the guest's hit later", true, 710, 900, false, false),
                  ("the next ball comes at once", true, 710, 712, true, true), ("only the next one hit at once on the host", true, 1000, 712, true, false) })
            {
                var s = new Session();
                foreach (var (side, hit) in new[] { (s.Host, hostHitMs), (s.Guest, guestHitMs) })
                {
                    side.Add(New(50, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                    if (burst) side.Add(New(50.68, "cos", "901", "FireBurst", "1.00", "2.00"));
                    if (next) side.Add(New(50.98, "cos", "903", "FireBurst", "1.00", "2.00"));
                    side.Add(New(50 + hit / 1000.0, "hit", "e4", "20", "0", "w0"));
                }
                s.Guest.Add(New(50.697, "cos", "902", "SmokeEmitter", "1.00", "2.00"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // moments-random 2026-12-31_03-45-31, 106.3 s: two pictures from the hand to the smoke, and the ball had hardly moved.
        [Test]
        private static void TheSmokeOfAChargedBallComesInTheSecondPictureToo()
        {
            foreach (var (what, smokeAt, x, hostHit, clean) in new[]
                { ("as recorded", 50.713, "1.13", 50.699, true), ("the ball had gone further", 50.713, "1.50", 50.699, false), ("three pictures", 50.730, "1.13", 50.699, false),
                  ("the host's flew on", 50.713, "1.13", 50.9, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(50, "prj", "900", "w0", "Fireball", "1.00", "2.00"));
                    side.Add(New(50.68, "cos", "901", "FireBurst", "1.00", "2.00"));
                    side.Add(New(side == s.Host ? hostHit : smokeAt + 0.001, "hit", "e4", "20", "0", "w0"));
                }
                s.Guest.Add(New(smokeAt, "cos", "902", "SmokeEmitter", x, "2.00"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Text.Contains("SmokeEmitter")) != clean, $"{what}: {c.Mismatches.FirstOrDefault()?.Text}");
            }
        }

        // moments-4 2026-12-29_01-40-28, 66.7 s.
        [Test]
        private static void ACastInTheFrameOfItsFallIsNotMissed()
        {
            foreach (var (what, fallsAfter, x, guestFalls, told) in new[]
                { ("in its frame", 0.005, "100.00", true, false), ("a while later", 0.1, "100.00", true, true), ("elsewhere", 0.005, "130.00", true, true), ("the guest shows no fall", 0.005, "100.00", false, true) })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.Kind is "wst" or "wiz" && e.Key == "0" && e.T > Session.T0 + 48000 && e.T < Session.T0 + 53000);
                    for (int i = 0; i < 50; i++) screen.Add(New(48.02 + 0.1 * i, "wiz", "0", "100.00", "100.00", "100", "Idle", "1"));
                }
                s.Host.Add(New(50, "wst", "0", "FlameShieldDash", "FlameShieldDash"));
                s.Host.Add(New(50 + fallsAfter, "wst", "0", "Dead", "-"));
                if (guestFalls) s.Guest.Add(New(50.02, "wst", "0", "Dead", "-"));
                s.Host.Add(New(50.002, "cos", "900", "FlameShield", x, "100.00"));
                s.Host.Add(New(50.65, "cos", "901", "FireBurst", x, "100.00"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = Compare(s);
                foreach (string effect in new[] { "FlameShield", "FireBurst" }) T.Check(c.Mismatches.Any(m => m.Text.Contains(effect + " was shown")) == told, $"{what}: {effect}");
            }
        }

        // playthrough-air 2026-12-28_08-49-00, 102.4 s: one frame of 2362 ms, and 45 rows about what the guest could not show in it.
        [Test]
        private static void OneLineStandsForAllThatDiffersBecauseAScreenShowedNothing()
        {
            foreach (var (what, kind, ms, onHost, folded) in new[]
            {
                ("a long frame of the guest", "hitchMs", "1400.00", false, true), ("of the host", "hitchMs", "1400.00", true, true), ("a shorter one", "hitchMs", "950.00", false, false),
                ("nothing came: DueAfterABreak judges", "lineSilentMs", "1400.00", false, false),
            })
                foreach (double at in new[] { 44.9, 46.3, 46.6 }) // it ends at 46.0
                {
                    var s = new Session();
                    (onHost ? s.Host : s.Guest).Add(New(46, "feel", "-", kind, ms));
                    s.Guest.Add(Strike(at, 300, 300, "e3"));
                    s.Guest.Add(Strike(at + 0.01, 320, 300, "e3"));
                    var c = Compare(s);
                    string told = $"{what}, {at}: " + string.Join(" | ", c.Mismatches.Select(m => m.Kind + " " + c.Sentence(m)));
                    if (folded && at < 46.5)
                        T.Check(c.Mismatches.Count == 1 && c.Mismatches[0].Kind == "feel" && c.Mismatches[0].Text.Contains("2 difference(s)") && c.Mismatches[0].Text.Contains("atk 2") && c.InHoles.Count == 2, told);
                    else T.Check(c.Mismatches.Count(m => m.Kind == "atk") == 2 && c.Mismatches.All(m => m.Kind != "feel") && c.InHoles.Count == 0, told);
                }
            var quiet = new Session();
            quiet.Guest.Add(New(46, "feel", "-", "hitchMs", "1400.00"));
            var fine = Compare(quiet);
            Clean(fine, "nothing differs");
            T.Check(fine.Warnings.Any(w => w.Contains("stood still for 1400 ms") && w.Contains("Nothing differs")), string.Join(" | ", fine.Warnings));
        }

        [Test]
        private static void NewsThatWaitedInTheModIsNamed()
        {
            foreach (var (what, to, frame, silent, held, named) in new[]
            {
                ("it ran", 46.5, 0, 0, false, true), ("not for a second", 45.8, 0, 0, false, false), ("it stood still", 46.5, 1300, 0, false, false),
                ("nothing came", 46.5, 0, 1300, false, false), ("the test held it", 46.5, 0, 0, true, false),
            })
            {
                var s = new Session();
                s.Guest.RemoveAll(e => e.Kind == "ene" && e.T > At(45) && e.T < At(to));
                if (frame > 0) s.Guest.Add(New(46.4, "feel", "-", "hitchMs", frame.ToString()));
                if (silent > 0) s.Guest.Add(New(46.4, "feel", "-", "lineSilentMs", silent.ToString()));
                if (held) s.Guest.Add(New(45, "apart", "news", "0", "1"));
                if (held) s.Guest.Add(New(46.4, "apart", "news", "0", "0"));
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "feel" && m.Text.Contains("they waited in the mod")) == named, $"{what}: " + string.Join(" | ", c.Mismatches.Select(c.Sentence)));
            }
            var both = new Session(); // the host's enemies stood too
            foreach (var list in new[] { both.Host, both.Guest }) list.RemoveAll(e => e.Kind == "ene" && e.T > At(45) && e.T < At(46.5));
            T.Check(!Compare(both).Mismatches.Any(m => m.Text.Contains("waited in the mod")), "nothing moved on the host");
        }

        [Test]
        private static void ManyLongFramesAreAWarning()
        {
            foreach (int count in new[] { Comparer.MostStalls, Comparer.MostStalls + 1 })
            {
                var s = new Session();
                for (int i = 0; i < count; i++) s.Guest.Add(New(45 + 3 * i, "feel", "-", "hitchMs", "300.00"));
                // These do not count: too short, and behind the loading screen.
                s.Guest.Add(New(60, "feel", "-", "hitchMs", "200.00"));
                s.Guest.Add(New(68, "feel", "-", "hitchMs", "900.00"));
                var c = Compare(s);
                Clean(c, count + " long frames");
                string told = count + ": " + string.Join(" | ", c.Warnings);
                T.Check(c.Warnings.Any(w => w.Contains($"game stood still in {count} long frame(s) in play without a recorded cause")), told);
                T.Check(c.Warnings.Any(w => w.Contains($"guest's (slot 1) game stood still {count} times in play, {300 * count} ms")) == count > Comparer.MostStalls
                    && c.Warnings.Count == (count > Comparer.MostStalls ? 2 : 1), told);
            }
        }

        private static string Attacks(Session s) => string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text));

        // No rule judged an attack that only one screen has. Six faults of the mod hid behind that (package ONLYONE).
        [Test]
        private static void AnAttackThatOnlyOneScreenHasIsAMismatch()
        {
            foreach (bool onHost in new[] { true, false })
                foreach (string owner in new[] { "-", "e3", "w1", "w" })
                {
                    var s = new Session();
                    (onHost ? s.Host : s.Guest).Add(Strike(47, 300, 300, owner));
                    string told = Attacks(s);
                    T.Check(told.Contains("attack FlameMageFirePillar at (300.00, 300.00) on the " + (onHost ? "host, on the guest" : "guest, on the host") + " not within 2.0 s"),
                        $"{owner} on the {(onHost ? "host" : "guest")}: {told}");
                }
            // One too few in a quick series, wherever it is.
            for (int without = 0; without < 5; without++)
            {
                var s = new Session();
                for (int i = 0; i < 5; i++)
                {
                    s.Host.Add(Strike(50 + 0.15 * i, 300, 300));
                    if (i != without) s.Guest.Add(Strike(50.1 + 0.15 * i, 300, 300));
                }
                T.Check(Attacks(s).Split('|').Length == 1 && Attacks(s).Contains("on the host, on the guest not"), $"without {without}: {Attacks(s)}");
            }
        }

        [Test]
        private static void AnAttackThatIsOnlyLateIsNotMissing()
        {
            foreach (double late in new[] { -1.9, 0.8, 1.9, 2.1 })
            {
                var s = new Session();
                s.Host.Add(Strike(50, 300, 300));
                s.Guest.Add(Strike(50 + late, 300, 300));
                T.Check((Attacks(s) == "") == Math.Abs(late) < 2, $"{late} s late: {Attacks(s)}");
            }
            // While one of them loads, nobody can say.
            var loading = new Session();
            loading.Host.Add(Strike(31.5, 300, 300));
            T.Check(Attacks(loading) == "", "the guest still loads: " + Attacks(loading));
        }

        // attack-meets 2026-12-27_19-51-41: the same blow of a super blob, once with its owner and once without.
        [Test]
        private static void AnAttackCanHaveAnOwnerOnOneScreenOnly()
        {
            foreach (var (x, owner, same) in new[] { (300.2, "-", true), (303, "-", false), (300.2, "e4", false) })
            {
                var s = new Session();
                s.Host.Add(Strike(50, 300, 300, "e3"));
                s.Guest.Add(Strike(50.1, x, 300, owner));
                T.Check((Attacks(s) == "") == same, $"at {x} of {owner}: {Attacks(s)}");
            }
        }

        private const string Knight = "77";

        private static Session WithAKnight(Action<List<Ev>, double> host, Action<List<Ev>, double> guest)
        {
            var s = new Session();
            host(s.Host, 50);
            guest(s.Guest, 50.1);
            foreach (var list in new[] { s.Host, s.Guest })
            {
                list.Add(New(45, "esp", Knight, "Knight", "300.00", "300.00", "100"));
                list.Add(New(45, "est", Knight, "Idle"));
            }
            return s;
        }

        // spells-earth 2026-12-28_05-02-54, 315.5 s: the sweep put a knight back in the frame in which it had begun its swing.
        [Test]
        private static void AKnightThatTheTestPutElsewhereAsItStruck()
        {
            foreach (var (what, id, after, strikesY, fine) in new[]
            {
                ("as it was", Knight, 0.002, 296.0, true), ("nobody put it", "", 0.0, 296.0, false), ("another one was put", "78", 0.002, 296.0, false),
                ("put before the swing", Knight, -0.02, 296.0, false), ("a frame later", Knight, 0.03, 296.0, false), ("the guest's strikes at a third place", Knight, 0.002, 304.0, false),
            })
            {
                var s = WithAKnight((host, t) =>
                {
                    host.Add(New(t - 0.01, "ene", Knight, "300.00", "299.00", "100", "Idle", "2"));
                    host.Add(New(t, "est", Knight, "Attack"));
                    host.Add(Strike(t, 300, 300, "e" + Knight, "NeutralKnightAttack"));
                    if (id != "") host.Add(New(t + after, "apart", "put", id, "1"));
                    host.Add(New(t + 0.05, "ene", Knight, "300.00", "295.00", "100", "Attack", "2"));
                }, (guest, t) =>
                {
                    guest.Add(New(t, "est", Knight, "Attack"));
                    guest.Add(Strike(t, 300, strikesY, "e" + Knight, "NeutralKnightAttack"));
                });
                T.Check((Attacks(s) == "") == fine, $"{what}: {Attacks(s)}");
            }
        }

        // helpers 2026-12-27_18-56-20: hit 8 to 50 ms after each beginning, again and again. The guest is told of the blow only.
        [Test]
        private static void AnAttackCutAtItsBeginningIsNotMissing()
        {
            // enemies-flame 2026-12-27_12-51-10: a lancer threw 2 ms after it had begun to stab.
            foreach (var (cutAfter, struckAfter, then, fine) in new[] { (0.008, 0.0, "Hurt", true), (0.05, 0.001, "Hurt", true), (0.002, 0.0, "Dash", true),
                (0.08, 0.0, "Hurt", false), (0.08, 0.0, "Dash", false), (0.04, 0.02, "Hurt", false) })
            {
                var s = WithAKnight((host, t) =>
                {
                    host.Add(New(t, "est", Knight, "Attack"));
                    host.Add(Strike(t + struckAfter, 300, 300, "e" + Knight, "NeutralKnightAttack"));
                    host.Add(New(t + cutAfter, "est", Knight, then));
                }, (guest, t) => guest.Add(New(t, "est", Knight, then)));
                T.Check((Attacks(s) == "") == fine, $"written {struckAfter} s after its beginning, {then} after {cutAfter}: {Attacks(s)}");
            }
        }

        // fault-jitter-50-versus 2026-12-27_10-47-26: a friend's third swing, 65 ms before a blow. The guest's copy began it later and was hit before the strike.
        [Test]
        private static void AFriendsStrikeThatTheBlowForestalledIsNotMissing()
        {
            foreach (var (began, slot, fine) in new[] { (0.16, 0, true), (0.05, 0, false), (0.16, 1, false) })
            {
                var s = new Session();
                foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > At(49) && e.T < At(52));
                foreach (var (list, at) in new[] { (s.Host, 50.0), (s.Guest, 50 + began) })
                {
                    list.Add(New(at, "wst", "0", "WindSlashBasic", "WindSlashBasic"));
                    list.Add(New(50.25, "wst", "0", "Hurt", "-"));
                }
                s.Host.Add(Strike(50.12, 300, 300, "w" + slot, "WindSlashBasic"));
                T.Check((Attacks(s) == "") == fine, $"of slot {slot}, begun {began} s later: {Attacks(s)}");
            }
        }

        // spells-lightning 2026-12-28_09-32-50, 56.9 s: seven beats on the guest, six on the host, each 0.116 or 0.133 s after the one before.
        [Test]
        private static void TheLastBeatOfAShockBoomerangMayComeOnOneScreenOnly()
        {
            static string Says(int onHost, int onGuest, Action<List<Ev>, List<Ev>>? change = null, double guestStep = 0.117)
            {
                var s = new Session();
                foreach (var (list, beats, step) in new[] { (s.Host, onHost, 0.126), (s.Guest, onGuest, guestStep) })
                {
                    list.Add(New(50, "prj", "900", "w0", "ShockBoomerang", "12.00", "38.00"));
                    for (int i = 0; i < beats; i++)
                    {
                        double t = 50.1 + i * step;
                        list.Add(Strike(t - 0.003, 9, 39, "w0", "UseShockBoomerang"));
                        list.Add(New(t, "prj", (901 + i).ToString(), "w0", "ShockLine", "9.00", "38.00"));
                        list.Add(Strike(t + 0.014, 9, 38, "w0", "UseShockBoomerang"));
                    }
                }
                change?.Invoke(s.Host, s.Guest);
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind is "atk" or "prj").Select(m => m.Kind + " " + m.Text));
            }

            T.Check(Says(6, 6) == "", $"as many: {Says(6, 6)}");
            T.Check(Says(6, 7) == "", $"one more on the guest: {Says(6, 7)}");
            T.Check(Says(7, 6) == "", $"one more on the host: {Says(7, 6)}");
            T.Check(Says(6, 8).Contains("ShockLine"), "two more on the guest");
            T.Check(Says(8, 6).Contains("ShockLine"), "two more on the host");
            T.Check(Says(1, 2).Contains("ShockLine"), "a flight of a single beat says nothing about the time");
            T.Check(Says(6, 7, (h, g) => g.Find(e => e.Kind == "prj" && e.Key == "907")!.F[0] = "w1").Contains("ShockLine"), "another wizard's");
            T.Check(Says(6, 7, (h, g) => h.RemoveAll(e => e.Key == "900" && e.Kind == "prj")).Contains("ShockLine"), "no such flight on the host");
            T.Check(Says(6, 7, guestStep: 0.3).Contains("ShockLine"), "beats that are not in time with the host's");
        }

        // moments-random-versus 2026-12-30_18-10-31, 347.5 s: the second boomerang was home a step earlier on one guest, so of the last beat its own strike is missing there.
        // moments-random 2026-12-29_09-07-32, 121.7 s: a last strike by itself, after the lines had ended.
        [Test]
        private static void TheLastStrikeOfOneOfTheTwoBoomerangsMayComeOnOneScreenOnly()
        {
            static string Says(double lastAt, Action<List<Ev>, List<Ev>>? change = null, bool swapped = false)
            {
                var s = new Session();
                var (with, without) = swapped ? (s.Guest, s.Host) : (s.Host, s.Guest);
                foreach (var list in new[] { with, without })
                {
                    list.Add(New(49.8, "prj", "899", "w0", "ShockBoomerang", "12.00", "38.00"));
                    list.Add(New(50, "prj", "900", "w0", "ShockBoomerang", "12.00", "38.00"));
                    for (int i = 0; i < 5; i++)
                    {
                        double t = 50.1 + i * 0.12;
                        list.Add(New(t, "prj", (901 + i).ToString(), "w0", "ShockLine", (9 + i).ToString() + ".00", "38.00"));
                        list.Add(Strike(t - 0.002, 9 + i, 38, "w0", "UseShockBoomerang"));
                        list.Add(Strike(t + 0.014, 9 + i, 38, "w0", "UseShockBoomerang"));
                        if (i % 2 == 1) list.Add(Strike(t + 0.015, 9 + i, 42, "w0", "UseShockBoomerang"));
                    }
                }
                with.Add(Strike(lastAt, 13, 42, "w0", "UseShockBoomerang"));
                with.Add(New(50.82, "went", "p899", "13.00", "38.00"));
                with.Add(New(50.82, "went", "p900", "13.00", "42.00"));
                without.Add(New(50.59, "went", "p899", "13.00", "38.00"));
                without.Add(New(50.59, "went", "p900", "13.00", "42.00"));
                change?.Invoke(with, without);
                foreach (var list in new[] { with, without }) list.ByTime();
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind is "atk" or "prj").Select(m => m.Kind + " " + m.Text));
            }
            static void Without(List<Ev> list, double from, double to) => T.Check(list.Remove(list.Find(e => e.Kind == "atk" && e.T - Session.T0 >= from * 1000 && e.T - Session.T0 <= to * 1000)!), "there is one to take out");

            foreach (bool swapped in new[] { false, true })
            {
                T.Check(Says(50.593, swapped: swapped) == "", $"in the last beat: {Says(50.593, swapped: swapped)}");
                T.Check(Says(50.72, swapped: swapped) == "", $"after the last line: {Says(50.72, swapped: swapped)}");
                T.Check(Says(50.593, (_, w) => w.RemoveAll(e => e.Kind == "went"), swapped) != "", "nothing says that the two were home");
                T.Check(Says(50.593, (_, w) => { w.RemoveAll(e => e.Kind == "went" && e.Key == "p900"); w.Add(New(51.2, "went", "p900", "13.00", "42.00")); }, swapped) != "", "it flew on and struck nothing");
                T.Check(Says(50.593, (_, w) => Without(w, 50.55, 50.62), swapped) != "", "two strikes are missing");
                T.Check(Says(50.593, (_, w) => Without(w, 50.2, 50.25), swapped) != "", "one of a beat before is missing too");
                T.Check(Says(50.593, (_, w) => w.RemoveAll(e => e.Key == "903" && e.Kind == "prj"), swapped) != "", "a line in between is missing");
            }
        }

        // moments-random-versus 2026-12-30_18-10-31, 346.5 s: a signature slowed the game down in the last beats, and the first strike of the one that only the host had was 1010 ms from the
        // one that was left without a partner. The pairs are by time, so that is the strike furthest from the other screen's.
        [Test]
        private static void ALastBeatInSlowMotionIsLetOffAsAWhole()
        {
            static string Says(int more)
            {
                var s = new Session();
                foreach (var (list, beats) in new[] { (s.Host, 4 + more), (s.Guest, 4) })
                {
                    list.Add(New(50, "prj", "900", "w0", "ShockBoomerang", "12.00", "38.00"));
                    foreach (double t in new[] { 50.1, 50.23, 50.36, 51.21, 51.38, 51.5 }.Take(beats))
                    {
                        double late = list == s.Guest && t > 51 ? 0.03 : 0;
                        list.Add(New(t + late, "prj", (int)(t * 100) + "", "w0", "ShockLine", "9.00", "38.00"));
                        list.Add(Strike(t + late - 0.002, 9, 38, "w0", "UseShockBoomerang"));
                        list.Add(Strike(t + late + 0.013, 9, 38, "w0", "UseShockBoomerang"));
                        list.Add(Strike(t + late + 0.014, 9, 38, "w0", "UseShockBoomerang"));
                    }
                }
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind is "atk" or "prj").Select(m => m.Kind + " " + m.Text));
            }

            T.Check(Says(0) == "", $"as many: {Says(0)}");
            T.Check(Says(1) == "", $"one beat more: {Says(1)}");
            T.Check(Says(2).Contains("UseShockBoomerang"), "two beats more");
        }

        // spells-lightning 2026-12-28_12-39-13, 56.3 s: the third strike of the beat that only the guest had came two frames after its line.
        [Test]
        private static void TheStrikesOfAnExtraBeatMayTakeTwoFrames()
        {
            static string Says(double third)
            {
                var s = new Session();
                foreach (var (list, beats) in new[] { (s.Host, 6), (s.Guest, 7) })
                {
                    list.Add(New(50, "prj", "900", "w0", "ShockBoomerang", "12.00", "38.00"));
                    for (int i = 0; i < beats; i++)
                    {
                        double t = 50.1 + i * 0.12;
                        list.Add(New(t, "prj", (901 + i).ToString(), "w0", "ShockLine", "9.00", "38.00"));
                        list.Add(Strike(t - 0.002, 9, 39, "w0", "UseShockBoomerang"));
                        list.Add(Strike(t + third, 9, 38, "w0", "UseShockBoomerang"));
                    }
                }
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind is "atk" or "prj").Select(m => m.Kind + " " + m.Text));
            }

            T.Check(Says(0.031) == "", $"two frames after the line: {Says(0.031)}");
            T.Check(Says(0.06).Contains("UseShockBoomerang"), "a strike long after the line is not the beat's");
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1464.4 s: the host's drill met somebody as the guest's dash was over.
        [Test]
        private static void ADrillMadeOnceMoreForALateTouchIsNotJudged()
        {
            foreach (var (what, said, slot, x, clean) in new[]
            {
                ("as in the run", true, "3", "8.26", true), ("nothing was said", false, "3", "8.26", false), ("another wizard's", true, "2", "8.26", false), ("another place", true, "3", "18.26", false),
            })
            {
                var s = new Session(0);
                if (said) s.Guest.Add(New(50, "apart", "drill", x, "-19.91", slot));
                s.Guest.Add(Strike(50.001, 8.26, -20.16, "w3", "UseEarthDrill"));
                bool isClean = !Compare(s).Mismatches.Any(m => m.Text.Contains("UseEarthDrill"));
                T.Check(isClean == clean, $"{what}: {(isClean ? "nothing" : "it")} was told");
            }
        }

        // moments-random 2026-12-29_13-17-58, 164.2 s: a refused Vine Dash.
        [Test]
        private static void DrillsOfARefusedCastThatWentOutAreNotJudged()
        {
            foreach (var (what, key, sec, there, left) in new[]
            {
                ("gone after 50 ms", "w1", "0.05", "1", 0), ("there for a second", "w1", "1.00", "1", 1), ("it had ended by itself", "w1", "0.05", "0", 1), ("another wizard's", "w0", "0.05", "1", 1),
            })
            {
                var s = new Session(0);
                s.Guest.Add(New(50, "prj", "900", "w1", "EarthDrillProjectile", "0.96", "38.36", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50 + double.Parse(sec, System.Globalization.CultureInfo.InvariantCulture), "gone", key, "EarthDrillProjectile", "VineDash", sec, there));
                int n = Compare(s).Mismatches.Count(m => m.Text.Contains("EarthDrill"));
                T.Check(n == left, $"{what}: {n} told");
            }
        }

        // moments-random 2026-12-29_14-07-22, 318.4 s: a line of a dash that a blow cut, and the host has one too.
        [Test]
        private static void ALineThatWentOutAndThatTheHostHasIsThatLine()
        {
            foreach (var (host, guest, left) in new[] { (1, 1, 0), (0, 1, 0), (1, 2, 0), (2, 1, 1) })
            {
                var s = new Session(0);
                for (int i = 0; i < host; i++) s.Host.Add(New(50.04, "prj", (900 + i).ToString(), "w2", "ShockLine", "2.17", "37.65", "4-4-4-4", "Effect"));
                for (int i = 0; i < guest; i++) s.Guest.Add(New(50, "prj", (900 + i).ToString(), "w2", "ShockLine", "2.17", "37.65", "4-4-4-4", "Effect"));
                s.Guest.Add(New(50.12, "gone", "w2", "ShockLine", "LightningDash", "0.12", "1"));
                int n = Compare(s).Mismatches.Count(m => m.Text.Contains("ShockLine"));
                T.Check(n == left, $"{host} on the host, {guest} on the guest: {n} told");
            }
        }

        // moments-random 2026-12-29_14-07-22, 283.1 s, and three more: the slide ends 26 ms sooner on the host, and the press comes 24 ms later than on its player's screen.
        [Test]
        private static void OneThatIsFreeBeforeThePressComesStandsUntilThen()
        {
            string Says(double ahead, double trip, bool onHost, string before = "PlayerSlide", string cast = "UseChaosLunge")
            {
                var s = new Session(0);
                var (first, second) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                foreach (var list in new[] { first, second }) list.Add(New(40, "wst", "2", "Idle", "-"));
                first.Add(New(49.7, "wst", "2", before, "-"));
                first.Add(New(50 - ahead, "wst", "2", "Idle", "-"));
                first.Add(New(50 + trip, "wst", "2", cast, cast));
                second.Add(New(49.73, "wst", "2", "PlayerSlide", "-"));
                second.Add(New(50, "wst", "2", "UseChaosLunge", "UseChaosLunge"));
                foreach (var (list, t) in new[] { (first, 50 + trip), (second, 50.0) }) list.Add(New(t + 0.4, "wst", "2", "Idle", "-"));
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text));
            }

            foreach (bool onHost in new[] { true, false })
            {
                T.Check(Says(0.032, 0.095, onHost) == "", $"until the press came, on the host: {onHost}: {Says(0.032, 0.095, onHost)}");
                T.Check(Says(0.032, 0.2, onHost).Contains("Idle"), $"the cast is too late, on the host: {onHost}");
                T.Check(Says(0.12, 0.05, onHost).Contains("Idle"), $"it was free long before, on the host: {onHost}");
                T.Check(Says(0.032, 0.095, onHost, cast: "UseIonSpike") != "", $"another cast, on the host: {onHost}");
            }
        }

        // moments-random 2026-12-29_13-27-49, 86.2 s: Shock Nova, let go early.
        [Test]
        private static void AChargedPictureIsPutOnAsTheButtonIsLetGo()
        {
            string Says(string cast = "UseShockNova", string end = "0.83", double held = 0)
            {
                var s = new Session(0);
                foreach (var (list, at) in new[] { (s.Host, 50.027), (s.Guest, 50.0) }) list.Add(New(at, "wst", "2", cast, cast));
                s.Host.Add(New(50.061, "pic", "w2", "PointDown", "0.00", "0.03", "17", "32", "1", "500"));
                s.Host.Add(New(50.427, "pic", "w2", "PointDown", "0.00", "0.83", "348", "366", "1", "500"));
                s.Guest.Add(New(50.092 - held, "pic", "w2", "PointDown", "0.00", "0.15", "74", ((int)(90 - held * 1000)).ToString(), "1", "500"));
                s.Guest.Add(New(50.392 - held, "pic", "w2", "PointDown", "0.30", end, "281", "300", "1", "500"));
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text));
            }

            T.Check(Says() == "", "let go early: " + Says());
            T.Check(Says(cast: "UseShockWhip").Contains("Point"), "an arcana that is not charged");
            T.Check(Says(end: "0.60").Contains("Point"), "it ends elsewhere");
            T.Check(Says(held: 0.05).Contains("Point"), "held for much less");
        }

        // moments-random 2026-12-30_06-54-01, 82.8 s: the host's cast waited for the end of a frame of 95 ms, and its button went up as soon after as on the other screens.
        [Test]
        private static void AChargedPictureIsHeldForLessAfterALongFrame()
        {
            foreach (var (what, frameMs, before, onHost, heldMs, clean) in new[]
            {
                ("as recorded", 94.58, 19, true, 51, true), ("no long frame", 0, 19, true, 51, false), ("long before the cast", 94.58, 80, true, 51, false),
                ("on the other screen", 94.58, 19, false, 51, false), ("longer than the frame explains", 94.58, 19, true, 160, false),
            })
            {
                var s = new Session(0);
                foreach (var list in new[] { s.Host, s.Guest }) list.Add(New(50, "wst", "2", "UseShockNova", "UseShockNova"));
                s.Host.Add(New(50.037, "pic", "w2", "PointDown", "0.00", "0.03", "17", "34", "1", "500"));
                s.Host.Add(New(50.332, "pic", "w2", "PointDown", "0.30", "0.83", "283", "295", "1", "500"));
                s.Guest.Add(New(50.034, "pic", "w2", "PointDown", "0.00", "0.03", "17", "32", "1", "500"));
                s.Guest.Add(New(50.322 + heldMs / 1000.0, "pic", "w2", "PointDown", "0.00", "0.81", (273 + heldMs).ToString(), (288 + heldMs).ToString(), "1", "500"));
                if (frameMs > 0) (onHost ? s.Host : s.Guest).Add(New(50 - before / 1000.0, "feel", "-", "hitchMs", Session.N(frameMs)));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var said = Compare(s).Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text).ToList();
                T.Check(said.Count == 0 == clean, $"{what}: {string.Join(" | ", said)}");
            }
        }

        // moments-random 2026-12-29_14-07-22, 140.8 s: both turned to the other side for one frame, and the guest had one glimpse more somewhere else.
        [Test]
        private static void AGlimpseOnBothScreensKeepsItsPartner()
        {
            // spells-lightning 2026-12-29_18-17-40, 139.0 s: that one frame was a long one on the guest (longMs), and the host had the glimpse more.
            static string Says(string guestFrom, int longMs = 0, bool onRecord = true)
            {
                var s = new Session();
                if (longMs > 0)
                {
                    s.Host.Add(New(40.02, "pic", "w0", "PointRight", "0.20", "0.20", "0", "19", "1", "500"));
                    s.Host.Add(New(50.016, "pic", "w0", "PointRight", "0.20", "0.20", "0", "16", "1", "500"));
                    s.Host.Add(New(50.646, "pic", "w0", "PointRight", "0.00", "1.03", "613", "630", "1", "500"));
                    s.Guest.Add(New(49.98 + longMs * 0.001, "pic", "w0", "PointRight", "0.20", "0.20", "0", longMs.ToString(), "1", "500"));
                    s.Guest.Add(New(50.667, "pic", "w0", "PointRight", guestFrom, "1.03", "597", (687 - longMs).ToString(), "1", "500"));
                    if (onRecord) s.Guest.Add(New(49.98 + longMs * 0.001, "feel", "-", "hitchMs", (longMs - 1).ToString()));
                    Sort(s);
                    return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text));
                }
                s.Guest.Add(New(40.02, "pic", "w0", "PointRight", "0.20", "0.20", "0", "20", "1", "500"));
                foreach (var (list, early) in new[] { (s.Host, 0.0), (s.Guest, 0.018) })
                {
                    list.Add(New(50.017 - early, "pic", "w0", "PointRight", "0.20", "0.20", "0", "16", "1", "500"));
                    list.Add(New(50.761 - early, "pic", "w0", "PointRight", early > 0 ? guestFrom : "0.00", "1.03", "728", "744", "1", "500"));
                }
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text));
            }

            T.Check(Says("0.00") == "", $"the same on both: {Says("0.00")}");
            T.Check(Says("0.70").Contains("Point"), $"one that begins elsewhere is told: {Says("0.70")}");
            T.Check(Says("0.00", 73) == "", $"one drawing in a long frame: {Says("0.00", 73)}");
            T.Check(Says("0.00", 73, false) != "", "it stood for as long without a long frame");
            T.Check(Says("0.00", 24, false) == "", $"a little longer than usual, which is not on record (soak-coop-3p 2026-12-29_07-31-13, 1726.4 s): {Says("0.00", 24, false)}");
            T.Check(Says("0.70", 73) != "", "in a long frame, and what follows begins elsewhere");
        }

        // playthrough-earth 2026-12-29_20-50-34, 590.3 s: the friend's screen drew the first place of a Tumbling Fist, the host's was at the held one already.
        [Test]
        private static void ATumblingFistIsHeldFromItsFirstUpdate()
        {
            foreach (var (what, cast, hostFrom, guestFrom, guestTo, clean) in new[]
            {
                ("as recorded", "SummonTumbleFist", "0.60", "0.45", "0.60", true), ("the other way round", "SummonTumbleFist", "0.45", "0.60", "0.60", true),
                ("another cast", "UseWaterWall", "0.60", "0.45", "0.60", false), ("from another place", "SummonTumbleFist", "0.60", "0.30", "0.60", false),
                ("not held on the guest", "SummonTumbleFist", "0.60", "0.45", "0.85", false),
            })
            {
                var s = new Session(0);
                foreach (var (list, from, to) in new[] { (s.Host, hostFrom, "0.60"), (s.Guest, guestFrom, guestTo) })
                {
                    list.RemoveAll(e => (e.Kind == "wst" && e.Key == "0") || (e.Kind == "pic" && e.Key == "w0"));
                    list.Add(New(49.99, "wst", "0", cast, cast));
                    list.Add(New(50.3, "pic", "w0", "BackhandRight", from, to, "290", "300", "0", "500"));
                    list.Add(New(50.7, "wst", "0", "Idle", "-"));
                }
                Sort(s);
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "pic" && m.Text.Contains("Backhand")) != clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "HeldFromItsFirstUpdate") == clean, $"{what}: counted");
            }
        }

        // soak-coop-3p 2026-12-29_07-31-13, 1401.3 s: the host's kick touched the enemy in the frame in which it began.
        [Test]
        private static void AKickThatStrikesAsItBeginsIsPutOnAtOnce()
        {
            foreach (var (what, cast, hostFrom, guestFrom, hostStrikes, guestStrikes, clean) in new[]
            {
                ("as recorded", "UseVineJump", "0.40", "0.10", 0.032, 0.05, true), ("the other way round", "UseVineJump", "0.10", "0.40", 0.05, 0.032, true),
                ("it struck nobody on the host", "UseVineJump", "0.40", "0.10", 0, 0.05, false), ("nobody on the guest", "UseVineJump", "0.40", "0.10", 0.032, 0, false),
                ("the guest's struck much later", "UseVineJump", "0.40", "0.10", 0.032, 0.2, false), ("another cast", "UseShatterStone", "0.40", "0.10", 0.032, 0.05, false),
                ("from another place", "UseVineJump", "0.40", "0.00", 0.032, 0.05, false),
            })
            {
                var s = new Session(0);
                foreach (var (list, from, strikes) in new[] { (s.Host, hostFrom, hostStrikes), (s.Guest, guestFrom, guestStrikes) })
                {
                    list.RemoveAll(e => (e.Kind == "wst" && e.Key == "0") || (e.Kind == "pic" && e.Key == "w0"));
                    list.Add(New(49.7, "wst", "0", cast, cast));
                    if (strikes > 0) list.Add(New(50 + strikes, "hit", "e900", "35", "0", "w0"));
                    list.Add(New(50.133, "pic", "w0", "KickRight", from, "0.57", "116", "133", "0", "270"));
                    list.Add(New(50.2, "wst", "0", "Idle", "-"));
                }
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(48, "esp", "900", "Knight", "1.00", "2.00"));
                Sort(s);
                var c = Compare(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "pic" && m.Text.Contains("Kick")) != clean, $"{what}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "StruckAsItsKickBegan") == clean, $"{what}: counted");
            }
        }

        // spells-lightning 2026-12-28_12-39-13, 81.6 s: the guest drew the slam once from its beginning before the cast put it to 0.3.
        [Test]
        private static void ACastsFirstPictureMayBeDrawnOnceOnOneScreenBeforeItIsStartedAnew()
        {
            static string Says(bool onHost, string from = "0.00", string gameMs = "16", double gap = 0)
            {
                var s = new Session();
                var (with, without) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                without.Add(New(52.1, "pic", "w0", "GroundSlamDown", "0.30", "1.00", "394", "1100", "0", "500"));
                with.Add(New(51.03, "pic", "w0", "GroundSlamDown", from, "0.03", gameMs, "30", "0", "500"));
                with.Add(New(52.1, "pic", "w0", "GroundSlamDown", "0.30", "1.00", "394", ((int)Math.Round(1070 - gap * 1000)).ToString(), "0", "500"));
                return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text));
            }

            foreach (bool onHost in new[] { false, true })
            {
                T.Check(Says(onHost) == "", $"drawn once, on the host: {onHost}: {Says(onHost)}");
                T.Check(Says(onHost, gameMs: "100") != "", $"there for longer, on the host: {onHost}");
                T.Check(Says(onHost, from: "0.10") != "", $"not from its beginning, on the host: {onHost}");
                T.Check(Says(onHost, gap: 0.3) != "", $"not started anew at once, on the host: {onHost}");
            }
        }

        // Stunned from 37.0 to 37.9 s, and on some screens let go for a moment at 37.4 s. What the comparison says about that.
        private static string LetGo(string kind, string key, int onHostMs, int onGuestMs, double frameMs = 17, Action<Session>? change = null, string stun = "Frozen", string step = "")
        {
            var s = new Session();
            foreach (var (list, ms) in new[] { (s.Host, onHostMs), (s.Guest, onGuestMs) })
            {
                Slow(list, 36, 39, frameMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
                list.RemoveAll(e => e.Kind == kind && e.Key == key && e.T > At(36.5) && e.T < At(38.5));
                void State(double at, string name) => list.Add(kind == "wst" ? New(at, kind, key, name, "-") : New(at, kind, key, name));
                State(37, stun);
                if (ms >= 0) State(37.4, step != "" ? step : kind == "wst" ? "Idle" : "Chase");
                State(37.4 + Math.Max(ms, 0) / 1000.0, stun);
                State(37.9, "Idle");
            }
            change?.Invoke(s);
            return string.Join(" | ", Compare(s).Mismatches.Where(m => m.Text.Contains("let it go for")).Select(m => m.Kind + " " + m.Text));
        }

        // ground-aims 2026-12-28_09-40-14, 96.8 and 179.2 s, and 10-12-43, 109.4 s: 17, 16 and 85 ms between two times in the ice, on the guest only.
        [Test]
        private static void ABodyFreeBetweenTwoStunsOnOneScreenIsCaughtIfItWasDrawn()
        {
            foreach (var (kind, key, who) in new[] { ("wst", "0", "wizard in slot 0"), ("est", "3", "enemy 3") })
                foreach (string stun in new[] { "Frozen", "Hurt" })
                    foreach (var (ms, frameMs, drawn) in new[] { (85, 17, true), (17, 17, true), (16, 17, true), (10, 8.9, true), (10, 33, false), (2, 17, false), (1, 17, false), (0, 17, false), (2, 3, false) })
                    {
                        string says = LetGo(kind, key, -1, ms, frameMs, null, stun);
                        T.Check(says.Contains($"guest let it go for {ms} ms between {stun} and {stun}") == drawn && (says == "") != drawn && (!drawn || says.StartsWith(kind + " " + who)),
                            $"{who}, {stun}, {ms} ms on the guest, frames of {frameMs} ms: {says}");
                    }
            // One picture of a friend that is missing on the guest is one lost message, and PassedOver lets that go.
            foreach (var (ms, drawn) in new[] { (85, true), (16, false), (2, false) })
            {
                string says = LetGo("wst", "0", ms, -1);
                T.Check(says.Contains($"host let it go for {ms} ms") == drawn && (says == "") != drawn, $"a friend, {ms} ms on the host: {says}");
            }
        }

        // last-shots-2 2026-12-30_21-20-17, 264.1 s: free for 85 ms, all of it one frame of the host's; the next blow was the first thing of the frame after it. Neither row may be left.
        [Test]
        private static void AFriendFreeForOneLongFrameOfTheHostIsNoFault()
        {
            foreach (var (what, key, ms, frame, ends, clean) in new[]
            {
                ("as recorded", "0", 85, 85, 81, true), ("the blow in that very frame", "0", 85, 86, 87, true), ("no long frame", "0", 85, 0, 81, false),
                ("a picture after it", "0", 100, 85, 81, false), ("the frame began later", "0", 85, 60, 81, false),
            })
            {
                string rows = "";
                string says = LetGo("wst", key, ms, -1, change: s =>
                {
                    s.Host.RemoveAll(e => e.Kind == "wst" && e.Key == key && e.T == At(36.5)); // LetGo took the guest's away, 20 ms later
                    if (frame > 0) s.Host.Add(New(37.4 + ends / 1000.0, "feel", "-", "hitchMs", frame.ToString()));
                    rows = string.Join(" | ", Compare(s).Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text));
                }, stun: "Hurt");
                T.Check((says == "") == clean && (rows == "") == clean, $"{what}: clean should be {clean} {says} / {rows}");
            }
        }

        // spells-versus-water-guest 2026-12-29_23-29-41, 56.3 s: free for 61 ms; the guest was hit again 7 ms after the host's, in a frame of 73 ms that ended 12 ms later.
        [Test]
        private static void AFriendFreeWhileTheGuestStoodStillIsNoFault()
        {
            foreach (var (what, kind, key, frame, ends, clean) in new[]
            {
                ("as recorded", "wst", "0", 73, 80, true), ("no long frame", "wst", "0", 0, 80, false), ("it began after the word was there", "wst", "0", 50, 80, false),
                ("over before the blow", "wst", "0", 73, 60, false),
            })
            {
                string says = LetGo(kind, key, 61, -1, change: s =>
                {
                    s.Guest.Where(e => e.Kind == kind && e.Key == key).Single(e => e.T == At(37.4)).T += 61 + 7;
                    if (frame > 0) s.Guest.Add(New(37.4 + ends / 1000.0, "feel", "-", "hitchMs", frame.ToString()));
                }, stun: "Hurt");
                T.Check((says == "") == clean, $"{what}: clean should be {clean} {says}");
            }
        }

        // spells-versus-water-guest 2026-12-29_23-21-55, 53.8 s: the host stood still for 419 ms in a held arcana, whose rest was over 0.3 s later there.
        [Test]
        private static void ACastTakenBackAfterAStandstillOfTheHostIsNoFault()
        {
            foreach (var (what, slot, frame, late, lasted, skill, clean) in new[]
            {
                ("as recorded", "1", 419, 315, 135, "BubbleState", true), ("no standstill", "1", 0, 315, 135, "BubbleState", false), ("one that explains less", "1", 200, 315, 135, "BubbleState", false),
                ("it stayed", "1", 419, 315, 500, "BubbleState", false), ("another arcana", "1", 419, 315, 135, "FireballState", false), ("a friend", "0", 419, 315, 135, "BubbleState", false),
            })
            {
                var s = new Session();
                long t = Find(s.Host, "wst", slot, 50, "Run").T;
                Replace(s.Host, slot, t, (0, "Idle"), (100, "BubbleState"), (300 + late, "Idle"), (1450, "Run"));
                Replace(s.Guest, slot, t, (0, "Idle"), (100, "BubbleState"), (300, "Idle"), (823, skill), (823 + lasted, "Idle"), (1450, "Run"));
                foreach (var side in new[] { s.Host, s.Guest })
                    foreach (var cast in side.Where(e => e.Kind == "wst" && e.Key == slot && e.F[0] is "BubbleState" or "FireballState")) cast.F = new[] { cast.F[0], "Bubble" };
                if (frame > 0) s.Host.Add(new Ev { T = t + 600, Kind = "feel", Key = "-", F = new[] { "hitchMs", frame.ToString() } });
                var found = Compare(s).Mismatches.Where(m => m.Kind == "wst").ToList();
                T.Check(clean == (found.Count == 0), $"{what}: clean should be {clean}: {string.Join(" | ", found.Select(m => m.Text))}");
            }
        }

        // fault-jitter-50-versus 2026-12-29_15-18-56, 77.2 s: the blow before came after 49 ms, the next one after 66.
        [Test]
        private static void AFriendFreeWhileTheWordWasOnItsWayIsNoFault()
        {
            foreach (var (what, kind, key, free, trip, clean) in new[]
            {
                ("a slow line", "wst", "0", 34, 215, true), ("a quick line", "wst", "0", 34, 20, false), ("quicker than the blow", "wst", "0", 34, 180, false),
                ("free for longer", "wst", "0", 60, 215, false),
            })
            {
                string says = LetGo(kind, key, free, -1, change: s =>
                {
                    s.TripMs = trip;
                    var states = s.Guest.Where(e => e.Kind == kind && e.Key == key).ToList();
                    states.Single(e => e.T == At(37)).T += 49;
                    states.Single(e => e.T == At(37.4)).T += free + 66;
                });
                T.Check((says == "") == clean, $"{what}: clean should be {clean} {says}");
            }
        }

        // moments-random-refused 2026-12-28_15-34-31, 77.1 s: after a long frame the guest let the enemy go 14 ms after the host's was caught again.
        [Test]
        private static void AnEnemyLetGoLateIsTheSameFreedom()
        {
            foreach (var (what, from, to, name, clean) in new[]
            {
                ("as it was", 37.199, 37.385, "Chase", true), ("over long before", 37.0, 37.2, "Chase", false), ("another state", 37.199, 37.385, "Surround", false),
            })
            {
                string says = LetGo("est", "3", -1, 39, 71, s => s.Host.AddRange(new[] { New(from, "est", "3", name), New(to, "est", "3", "Hurt") }), "Hurt");
                T.Check(says == "" == clean, what + ": " + says);
            }
        }

        // clear-view-4p 2027-01-02_02-34-50, 75.1 s: free on the host for 149 ms, caught again in a frame of 157 ms of the guest, which then let it go for 29 ms.
        [Test]
        private static void AFreedomThatALongFrameOfTheGuestCutToAGlimpseIsTheHosts()
        {
            foreach (var (what, state, from, to, frameEnds, frame, freeMs, clean) in new[]
            {
                ("as recorded", "Chase", 37.175, 37.324, 37.352, 157, 29, true),
                ("shown in the first picture after the frame", "Chase", 37.175, 37.324, 37.398, 157, 29, true),
                ("shown long after the frame", "Chase", 37.175, 37.324, 37.33, 157, 29, false),
                ("the guest had no long frame", "Chase", 37.175, 37.324, 37.398, 0, 29, false),
                ("the frame began after the host had caught it", "Chase", 37.175, 37.324, 37.398, 45, 29, false),
                ("the frame was over before", "Chase", 37.175, 37.324, 37.30, 157, 29, false),
                ("another state", "Surround", 37.175, 37.324, 37.398, 157, 29, false),
                ("free for longer on the guest", "Chase", 37.175, 37.324, 37.398, 157, 85, false),
                ("the host's was held all along", "", 0.0, 0.0, 37.398, 157, 29, false),
            })
            {
                string says = LetGo("est", "3", -1, freeMs, 17, s =>
                {
                    if (state != "") s.Host.AddRange(new[] { New(from, "est", "3", state), New(to, "est", "3", "Hurt") });
                    if (frame > 0) s.Guest.Add(New(frameEnds, "feel", "-", "hitchMs", frame.ToString()));
                }, "Hurt");
                T.Check(says == "" == clean, $"{what}: clean should be {clean} {says}");
            }
        }

        // versus-match 2026-12-28_01-06-41, 48.4 s: a friend's copy was hit later, and the next blow came before its stun was over. And 08-05-29, 68.7 s: the
        // host's game stood still while its wizard was free, and could tell nobody.
        [Test]
        private static void AFriendFreeOnTheHostThatNoCopyCouldShowIsNoDifference()
        {
            // The first stun begins as much later on the guest, the second one does not.
            string Late(int ms, int free) => LetGo("wst", "0", free, -1, 17, s => s.Guest.Find(e => e.Kind == "wst" && e.Key == "0" && e.T == At(37))!.T += ms, "Hurt");
            T.Check(Late(40, 33) == "", "hit 40 ms later, free for 33 ms");
            T.Check(Late(0, 85) != "", "hit at the same time, free for 85 ms");
            // By the clocks 4 ms before the host's: spells-versus-chaos-guest 2026-12-28_15-16-01, 137.2 s.
            T.Check(Late(-4, 15) == "", "a frame, and the clocks 4 ms off");
            T.Check(Late(-4, 40) != "", "more than a frame, and the clocks 4 ms off");
            T.Check(Late(-40, 15) != "", "hit long before the host's");
            foreach (var (frame, began, fine) in new[] { (84, 1, true), (60, 25, false) })
                T.Check((LetGo("wst", "0", 85, -1, 17, s => s.Host.Add(New(37.485, "feel", "-", "hitchMs", frame.ToString()))) == "") == fine, $"a frame of the host of {frame} ms, begun {began} ms after it was let go");
            T.Check(LetGo("wst", "0", -1, 85, 17, s => s.Guest.Add(New(37.485, "feel", "-", "hitchMs", "84"))) != "", "the guest's own long frame showed it free all that time");
        }

        // 108 enemies in the runs of 2026-12-28, up to 49 ms (smooth 00-31-21: 47 ms): the host's went on for one to three pictures, and no message says so.
        [Test]
        private static void AnEnemyFreeOnTheHostBetweenTwoSendingsIsNoDifference()
        {
            foreach (var (ms, frameMs, fine) in new[] { (16, 17, true), (49, 17, true), (66, 17, true), (67, 17, false), (120, 17, false), (60, 8, false) })
                T.Check((LetGo("est", "3", ms, -1, frameMs, null, "Hurt") == "") == fine, $"{ms} ms on the host, frames of {frameMs} ms");
        }

        [Test]
        private static void ABodyFreeOnBothScreensOrOnTheOwnOneIsNotToldAsFreeOnOne()
        {
            foreach (var (kind, key) in new[] { ("wst", "0"), ("est", "3") })
            {
                T.Check(LetGo(kind, key, 85, 50) == "", $"{kind}: free on both, not as long");
                T.Check(LetGo(kind, key, 85, 85, 17, s => { foreach (var e in s.Guest.Where(e => e.Kind == kind && e.Key == key && e.T > At(36.5) && e.T < At(38.5))) e.T += 100; }) == "", $"{kind}: free on both, later");
                T.Check(LetGo(kind, key, -1, 17, 17, s => s.Guest.RemoveAll(e => e.Kind == kind && e.Key == key && e.T == At(37))) == "", $"{kind}: not caught before");
                // One long frame of either game: this one drew nothing in it, or the other one could not show it.
                foreach (bool onHost in new[] { true, false })
                    T.Check(LetGo(kind, key, -1, 40, 17, s => (onHost ? s.Host : s.Guest).Add(New(37.5, "feel", "-", "hitchMs", "150"))) == "", $"{kind}: within a long frame, host {onHost}");
                T.Check(LetGo(kind, key, -1, 40, 17, s => s.Guest.Add(New(37.42, "feel", "-", "hitchMs", "150"))) != "", $"{kind}: a long frame that ended before the second stun hides nothing");
            }
            T.Check(LetGo("wst", "1", -1, 85) == "", "the guest's own wizard is bound by other rules");
            T.Check(LetGo("wst", "0", -1, 85, 17, null, "Hurt", "Fall") == "", "a fall is not being free");
            T.Check(LetGo("wst", "0", -1, 85, 17, null, "Hurt", "Run") != "", "running is");
        }

        // plat-store: each buys alone, and the merchant shows the spell to the buyer.
        [Test]
        private static void ASpellShownToItsBuyerIsNobodyElses()
        {
            foreach (var (left, owner, fine) in new[] { ("480", "w", true), ("500", "w", false), ("480", "w0", false) })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = new Session();
                    foreach (var list in new[] { s.Host, s.Guest }) list.RemoveAll(e => e.Kind == "gold");
                    var buyer = onHost ? s.Host : s.Guest;
                    buyer.Add(New(48, "gold", "0", "0", "500"));
                    buyer.Add(New(50.07, "gold", "0", "0", left));
                    buyer.Add(Strike(50, 300, 300, owner, "ShootFireball"));
                    T.Check((Attacks(s) == "") == fine, $"{owner} with {left} left on the {(onHost ? "host" : "guest")}: {Attacks(s)}");
                }
        }

        // enemies-thunder 2026-12-27_18-41-22, 142.6 s: the host's rogue died before its strike, and the guest's struck 1 ms before it heard of that.
        [Test]
        private static void ACopysAttackBeforeTheNewsOfTheBlowIsNotOneTooMany()
        {
            const string Name = "ThunderRogueTeleStrike";
            foreach (var (owner, state, behind, x, fine) in new[]
            {
                ("-", Name, 0.12, 300, true), ("e" + Knight, "Attack", 0.12, 300, true), ("-", "Attack", 0.12, 300, false), ("e" + Knight, "Attack", 0.4, 300, false),
                ("e" + Knight, "Attack", -0.02, 300, false),
                ("-", Name, 0.12, 301, true), ("-", Name, 0.12, 303, false) // another one of its kind stood there
            })
            {
                var s = WithAKnight((host, t) =>
                {
                    host.Add(New(t, "est", Knight, state));
                    host.Add(New(t + 0.3, "est", Knight, "Hurt"));
                }, (guest, t) =>
                {
                    guest.Add(New(t, "est", Knight, state));
                    guest.Add(New(t, "ene", Knight, "300.00", "300.00", "100", state));
                    guest.Add(Strike(t + 0.2 + behind - 0.001, x, 300, owner, Name));
                    guest.Add(New(t + 0.2 + behind, "est", Knight, "Hurt"));
                });
                T.Check((Attacks(s) == "") == fine, $"{owner} in {state}, {behind} s behind, at {x}: {Attacks(s)}");
            }
            // The host's was not cut: it went on by itself, and the copy struck once more (the blob spitter).
            var own = WithAKnight((host, t) => { host.Add(New(t, "est", Knight, Name)); host.Add(New(t + 0.3, "est", Knight, "Chase")); }, (guest, t) =>
            {
                guest.Add(New(t, "est", Knight, Name));
                guest.Add(Strike(t + 0.3, 300, 300, "-", Name));
                guest.Add(New(t + 0.31, "est", Knight, "Chase"));
            });
            T.Check(Attacks(own) != "", "the host's attack ended by itself");
        }

        [Test]
        private static void AShotThatWasTakenBackTakesItsAttackWithIt()
        {
            foreach (var (shown, x, there, fine) in new[] { ("0.00", "300.00", "there", true), ("0.00", "304.00", "there", false), ("1.90", "300.00", "there", false),
                ("0.00", "300.00", "ended", false) })
            {
                var s = new Session();
                s.Guest.Add(Strike(50, 300, 300, "w0", "UseFireMinion"));
                s.Guest.Add(New(50, "prj", "9001", "w0", "FireMinionProjectile", x, "300.00"));
                s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "back", "w0", "FireMinionProjectile", shown, there));
                T.Check((Attacks(s) == "") == fine, $"shown for {shown} s at {x}, {there}: {Attacks(s)}");
            }
        }

        [Test]
        private static void AThingThatWasTakenBackTakesItsAttacksWithIt()
        {
            foreach (var (what, at, name, owner, shown, fine) in new[]
            {
                ("its throw", 50.0, "EarthAxe", "w1", "0.20", true),
                ("its strike", 50.15, "UseEarthAxe", "w1", "0.20", true),
                ("a strike after it was gone", 50.4, "UseEarthAxe", "w1", "0.20", false),
                ("one before it", 49.8, "UseEarthAxe", "w1", "0.20", false),
                ("somebody else's", 50.0, "EarthAxe", "w2", "0.20", false),
                ("another thing", 50.0, "IceChakram", "w1", "0.20", false),
                ("seen too long", 50.0, "EarthAxe", "w1", "1.90", false),
                ("it had ended by itself", 50.0, "EarthAxe", "w1", "0.20", false),
            })
            {
                var s = new Session();
                s.Guest.Add(Strike(at, 300, 300, owner, name));
                string there = what == "it had ended by itself" ? "0" : "1";
                s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "gone", "w1", "EarthAxe", "UseEarthAxe", shown, there));
                T.Check((Attacks(s) == "") == fine, $"{what}: {Attacks(s)}");
            }
        }

        // late-release-arcana 2026-12-28_10-45-59, 31.8 s: the release came late, and the copy began a second Circle Strike, which the mod ended after 68 ms.
        [Test]
        private static void ACastTooManyThatTheModEndedIsLeftOut()
        {
            foreach (var (what, wizard, onHost, first, ended, skill, playerToo, fine) in new[]
            {
                ("the guest's on the host", "1", true, "CircleStrike", 0.07, "CircleStrike", false, true), ("the host's on the guest", "0", false, "CircleStrike", 0.07, "CircleStrike", false, true),
                ("nothing said that it ended", "1", true, "CircleStrike", 0.0, "CircleStrike", false, false), ("after long", "1", true, "CircleStrike", 0.6, "CircleStrike", false, false),
                ("another arcana ended", "1", true, "CircleStrike", 0.07, "UseWaterBounce", false, false), ("nothing before it", "1", true, "Dash", 0.07, "CircleStrike", false, false),
                ("on its player's own screen", "1", false, "CircleStrike", 0.07, "CircleStrike", false, false), ("its player cast it too", "1", true, "CircleStrike", 0.07, "CircleStrike", true, false),
                ("another had ended two pictures before", "1", true, "CircleStrike", -0.02, "CircleStrike", false, false),
            })
            {
                var s = new Session();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    screen.RemoveAll(e => e.Kind == "wst" && e.Key == wizard && e.T > At(49) && e.T < At(52));
                    screen.Add(New(50, "wst", wizard, first, first));
                    screen.Add(New(50.001, "atk", "700", "w" + wizard, first, "0.00", "0.90"));
                    bool extra = screen == (onHost ? s.Host : s.Guest);
                    if (extra || playerToo)
                    {
                        screen.Add(New(50.25, "wst", wizard, "CircleStrike", "CircleStrike"));
                        screen.Add(New(50.251, "atk", "701", "w" + wizard, "CircleStrike", "0.00", "0.90"));
                    }
                    if (extra && ended != 0) screen.Add(New(50.25 + ended, "xtra", "w" + wizard, skill));
                    screen.Add(New(extra ? 50.25 + (ended > 0 ? ended : 0.07) : 50.4, "wst", wizard, "Idle", "-"));
                    var inOrder = screen.OrderBy(e => e.T).ToList(); // as a game writes them
                    screen.Clear();
                    screen.AddRange(inOrder);
                }
                var found = Compare(s).Mismatches.FindAll(m => m.Text.Contains("CircleStrike"));
                T.Check(found.Count == 0 == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Kind + " " + m.Text))}");
            }
        }

        // late-release-stall 2026-12-29_23-19-21, 10.4 to 11.0 s: the guest's game stood still for 400 ms as he let go. The host's copy began another swing, which waited and never struck.
        [Test]
        private static void ASwingBegunWhileTheTestHeldItsPlayerIsLeftOut()
        {
            foreach (var (what, nap, slot, saidByHost, ended, strikes, fine) in new[]
            {
                ("as recorded", 400, "1", false, 0.516, false, true), ("the test held nobody", 0, "1", false, 0.516, false, false), ("another player", 400, "0", false, 0.516, false, false),
                ("said by the other game", 400, "1", true, 0.516, false, false), ("it struck", 400, "1", false, 0.516, true, false), ("held for shorter", 100, "1", false, 0.516, false, false),
                ("it ended long after", 400, "1", false, 1.1, false, false), ("nothing said that it ended", 400, "1", false, 0.0, false, false),
            })
            {
                var s = new Session();
                foreach (var screen in new[] { s.Host, s.Guest })
                {
                    bool onHost = screen == s.Host;
                    screen.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > At(49) && e.T < At(52));
                    screen.Add(New(onHost ? 50.0 : 49.96, "wst", "1", "WindSlashBasic", "WindSlashBasic"));
                    screen.Add(New(50.1, "atk", "700", "w1", "WindSlashBasic", "0.00", "0.90"));
                    if (nap > 0 && onHost == saidByHost) screen.Add(New(50.096, "apart", "nap", slot, nap.ToString()));
                    if (onHost) screen.Add(New(50.199, "wst", "1", "WindSlashBasic", "WindSlashBasic"));
                    if (onHost && strikes) screen.Add(New(50.3, "atk", "701", "w1", "WindSlashBasic", "0.00", "0.90"));
                    if (onHost && ended > 0) screen.Add(New(50 + ended, "xtra", "w1", "WindSlashBasic"));
                    screen.Add(New(50 + (ended > 0 ? ended : 0.516), "wst", "1", "Idle", "-"));
                    var inOrder = screen.OrderBy(e => e.T).ToList(); // as a game writes them
                    screen.Clear();
                    screen.AddRange(inOrder);
                }
                var found = Compare(s).Mismatches.FindAll(m => m.Text.Contains("WindSlashBasic"));
                T.Check(found.Count == 0 == fine, $"{what}: {string.Join(" | ", found.Select(m => m.Kind + " " + m.Text))}");
            }
        }

        // rooms-air-2 2026-12-27_22-43-25, 176.2 s: a blob that the dead blob spitter of the host never spat.
        [Test]
        private static void ABlobThatWasTakenBackTakesItsTwoRecordsWithIt()
        {
            foreach (var (what, shown, blobs, later, fine) in new[]
            {
                ("gone at once", "0.01", 1, 0, true), ("seen too long", "0.10", 1, 0, false), ("another one beside it", "0.01", 2, 0, false), ("never taken back", "", 1, 0, false),
                ("one that was made 30 ms later", "0.01", 1, 30, false),
            })
            {
                var s = new Session();
                for (int i = 0; i < blobs; i++)
                {
                    s.Guest.Add(Strike(50, 300, 300 + 10 * i, "-", "NeutralBlobSpit"));
                    s.Guest.Add(Strike(50.001, 304, 302 + 10 * i, "-", "ThrownMiniBlob"));
                }
                if (shown != "")
                    s.Guest.Add(New(50 + later / 1000.0 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "gone", "-", "ThrownMiniBlob", "NeutralBlobSpit", shown, "1"));
                T.Check((Attacks(s) == "") == fine, $"{what}: {Attacks(s)}");
            }
        }

        // rooms-earth-1 2026-12-28_02-15-49, 241.7 s: a zone enemy that was dead on the host struck in the frame in which the guest heard of it.
        [Test]
        private static void AWaveThatWasTakenBackTakesOnlyItsOwnRecordsWithIt()
        {
            foreach (var (what, shown, y, waves, later, fine) in new[]
            {
                ("gone at once", "0.00", "349.00", 1, 0, true), ("a frame later", "0.02", "349.00", 1, 0, true), ("its frame was drawn late", "0.02", "349.00", 1, -18, true),
                ("seen too long", "0.10", "349.00", 1, 0, false), ("another wave stays", "0.00", "349.00", 2, 0, false), ("elsewhere", "0.00", "351.00", 1, 0, false), ("made 30 ms later", "0.00", "349.00", 1, 30, false),
            })
            {
                var s = new Session();
                for (int i = 0; i < 2 * waves; i++) s.Guest.Add(Strike(50 + i / 1000.0, 300 + i / 2, 349.5 - i / 2, "-", "EarthZoneAttack"));
                s.Guest.Add(New(50.003 + later / 1000.0 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "gone", "-", "SpikeWave", "EarthZoneAttack", shown, "1", "300.00", y));
                T.Check((Attacks(s) == "") == fine, $"{what}: {Attacks(s)}");
            }
        }

        [Test]
        private static void TheDustOfAStrikeThatWasTakenBackGoesWithIt()
        {
            foreach (var (what, shown, x, later, fine) in new[]
            {
                ("gone at once", "0.00", "1.00", 0.0, true), ("a frame later", "0.02", "1.00", 0.0, true), ("seen too long", "0.10", "1.00", 0.0, false),
                ("elsewhere", "0.00", "9.00", 0.0, false), ("dust of later", "0.00", "1.00", 0.1, false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(50 + later, "cos", "900", "Glitter", "1.00", "2.00"));
                s.Guest.Add(New(50 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "gone", "-", "VortexTrap", "WindArcherWindTrap", shown, "1", x, "2.00"));
                T.Check(GuestOnlyCaught(s) != fine, what);
            }
        }

        // attack-meets-3 2026-12-30_17-45-23, 20.0 s: a zone enemy's bomb went 11 ms after its circle came, "after 0.00 s", still in that frame or the next.
        [Test]
        private static void TheCircleOfABombThatWasTakenBackGoesWithIt()
        {
            foreach (var (what, circleAt, shown, x, wentAt, fine) in new[]
            {
                ("one ms before", 50.053, "0.00", "1.00", 50.060, true), ("as recorded", 50.043, "0.00", "1.00", 50.060, true), ("two frames before", 50.020, "0.00", "1.00", 50.060, false),
                ("after it", 50.080, "0.00", "1.00", 50.090, false), ("the bomb was there for long", 50.043, "0.10", "1.00", 50.060, false), ("the circle stayed two frames", 50.043, "0.00", "1.00", 50.077, false), ("a circle that never went", 50.043, "0.00", "1.00", -1, false),
                ("elsewhere", 50.043, "0.00", "9.00", 50.060, false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(circleAt, "warn", "2", "-", "CastingCircle", "1.00", "2.00"));
                if (wentAt > 0) s.Guest.Add(New(wentAt, "went", "w2", "1.00", "2.00"));
                s.Guest.Add(New(50.054, "gone", "-", "ShockBomb", "ThunderZoneAttack", shown, "1", x, "2.00"));
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "warn") != fine, what);
            }
        }

        // attack-meets-4 2026-12-30_20-24-46, 373.9 s: the last boss's beams came and were taken back in one frame of 31.94 ms, and the recording was silent for 31 ms before it too.
        [Test]
        private static void TheLinesOfBeamsTakenBackInALongFrameGoWithThem()
        {
            foreach (var (what, frame, shown, lines, fine) in new[]
            {
                ("as recorded", "31.94", "0.00", 1, true), ("no long frame", "", "0.00", 1, false), ("the beams were there for long", "31.94", "0.10", 1, false), ("a line that stayed", "31.94", "0.00", 2, false),
            })
            {
                var s = new Session();
                s.Guest.RemoveAll(e => e.T > At(50.300) && e.T < At(50.500));
                foreach (double t in new[] { 50.333, 50.349, 50.366 }) s.Guest.Add(New(t, "feel", "-", "offDist", "0.00"));
                for (int i = 0; i < lines; i++)
                {
                    s.Guest.Add(New(50.397, "warn", (2 + i).ToString(), "-", "AimLine", "1.00", "2.00"));
                    s.Guest.Add(New(i == 0 ? 50.424 : 50.6, "went", "w" + (2 + i), "1.00", "2.00"));
                }
                s.Guest.Add(New(50.423, "feel", "-", "collections", "129.00"));
                s.Guest.Add(New(50.424, "gone", "-", "ChaosBeamOrb", "FinalBossChaosBeam", shown, "1", "1.00", "2.00"));
                if (frame != "") s.Guest.Add(New(50.429, "feel", "-", "slowMs", frame));
                foreach (double t in new[] { 50.446, 50.462, 50.479 }) s.Guest.Add(New(t, "feel", "-", "offDist", "0.00"));
                s.Guest.ByTime();
                T.Check(Compare(s).Mismatches.Any(m => m.Kind == "warn") != fine, what);
            }
        }

        // attack-meets 2026-12-27_20-17-19, 167.8 s: the vortex was a tornado 5 ms after it began.
        [Test]
        private static void AVortexThatIsATornadoAtOnceIsNotMissing()
        {
            foreach (var (name, after, fine) in new[] { ("AirBossVortex", 0.005, true), ("AirBossVortex", 0.1, false), ("FlameMageFirePillar", 0.005, false) })
            {
                var s = new Session();
                s.Host.Add(Strike(50, 300, 300, "-", name));
                s.Host.Add(Strike(50 + after, 300, 300, "-", name));
                s.Guest.Add(Strike(50.02 + after, 300, 300, "-", name));
                T.Check((Attacks(s) == "") == fine, $"{name}, the next {after} s later: {Attacks(s)}");
            }
        }

        [Test]
        private static void ProgramReportsAndExits()
        {
            string dir = Directory.CreateTempSubdirectory("SyncCompare").FullName;
            try
            {
                string Save(string name, string text) { File.WriteAllText(Path.Combine(dir, name), text); return Path.Combine(dir, name); }
                var good = new Session(150);
                var bad = new Session(150, slot: 2);
                bad.Guest.RemoveAll(e => e.Kind == "dead" && e.Key == "w0");
                string host = Save("host.wolrec", good.HostText()), one = Save("one.wolrec", good.GuestText()), two = Save("two.wolrec", bad.GuestText());

                var (code, text) = Run(host, one);
                T.Check(code == 0 && text.TrimEnd().EndsWith("RESULT: MATCH"), $"match: exit {code}\n{text}");
                (code, text) = Run(host, one, two);
                T.Check(code == 1 && text.Contains("RESULT: MISMATCH - guest in slot 2: At 90.0 s wizard in slot 0: died on the host"), $"mismatch: exit {code}\n{text}");
                T.Notes.Add(text);

                string rules = Save("rules.json", "{ \"dead\": { \"compare\": false } }");
                T.Check(Run(host, two, "--rules", rules).Code == 0, "a rule can be switched off");
                rules = Save("rules2.json", "{ \"hp\": { \"withinMs\": 20 } }");
                T.Check(Run(host, one, "--rules", rules).Code == 1, "a limit can be changed");

                string At2(double seconds) => At(seconds).ToString();
                T.Check(Run(host, two, "--from", At2(80)).Code == 1, "--from before the mismatch");
                const string Line = "  dead  At 90.0 s wizard in slot 0: died on the host";
                T.Check(Run(host, two, "--all").Text.Contains(Line) && !Run(host, two).Text.Contains(Line), "--all lists the mismatches");
                T.Check(Run(host, two, "--from", At2(93)).Code == 0, "--from after the mismatch");
                T.Check(Run(host, two, "--to", At2(88)).Code == 0, "--to before the mismatch");
                T.Check(Run(host, two, "--to", At2(95)).Code == 1, "--to after the mismatch");
                T.Check(Run(host, one, "--to", At2(500)).Text == Run(host, one).Text, "--to after the end changes something");

                void Refused(string why, string says, params string[] args)
                {
                    var (c, t) = Run(args);
                    T.Check(c == 2 && t.Contains(says), $"{why}: exit {c}, {t}");
                }
                Refused("no guest", "usage", host);
                Refused("missing file", "nothere", host, Path.Combine(dir, "nothere.wolrec"));
                Refused("two hosts", "not a guest recording", host, host);
                Refused("swapped", "not a host recording", one, host);
                Refused("other file", "not a sync recording", host, Save("x.txt", "hello\n"));
                Refused("bad number", "line 3: bad \"hp\"", host, Save("n.wolrec", "WOLREC 1\n1\thdr\t-\tguest\t1\tv\t8\ts\tu\n2\thp\tw0\tNaN\n"));
                Refused("no clock", "no clk record", host, Save("c.wolrec", "WOLREC 1\n1\thdr\t-\tguest\t1\tv\t8\ts\tu\n"));
                Refused("other protocol", "protocol 9", host, Save("p.wolrec", good.GuestText().Replace("1.2.0\t8", "1.2.0\t9")));
                Refused("no common time", "nothing to compare", host, Save("t.wolrec",
                    "WOLREC 1\n9000000\thdr\t-\tguest\t1\tv\t8\ts\tu\n9000000\tclk\t-\t0\t40\n"));
                Refused("from after the end", "nothing in common", host, one, "--from", At2(200));
                Refused("from just before the end", "nothing to compare", host, one, "--from", At2(99));
                Refused("from after the end, with a mismatch before", "nothing in common", host, two, "--from", At2(200));
                Refused("one guest ends before from", "nothing in common", host, one,
                    Save("early.wolrec", string.Join("\n", good.GuestText().Split('\n').Take(1500)) + "\n"), "--from", At2(80));
                Refused("from without a time", "--from needs", host, one, "--from");
                Refused("to without a time", "--to needs", host, one, "--to");
                Refused("to just after the start", "nothing to compare", host, one, "--to", At2(1));
                Refused("from in words", "--from needs", host, one, "--from", "late");
                Refused("unknown rule", "no rule \"hpp\"", host, one, "--rules", Save("r.json", "{ \"hpp\": {} }"));
                Refused("misspelt limit", "within", host, one, "--rules", Save("r2.json", "{ \"hp\": { \"within\": 1 } }"));

                string cut = good.GuestText();
                Refused("cut short", "cut.wolrec: the recording was cut short", host, Save("cut.wolrec", cut.Substring(0, cut.Length - 9)));
                Refused("host cut short", "h.wolrec: the recording was cut short", Save("h.wolrec", good.HostText().Replace("\tend\t-\n", "\tinv\t-\ta\tb\n")), one);
                string cutBad = bad.GuestText();
                T.Check(Run(host, Save("cut2.wolrec", cutBad.Substring(0, cutBad.Length - 9))).Code == 1, "a difference counts more than a cut end");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
