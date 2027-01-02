// DroppedShots.cs: the host's wizard is hit with its shot still in its hand, and the guest, a moment ahead, has thrown its own.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class DroppedShotTests
    {
        private const int At = 50000;
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double ms, string kind, string key, params string[] f) => new Ev { T = Session.T0 + At + (long)ms, Kind = kind, Key = key, F = f };

        private static List<string> Told(Session s, string also = "-")
        {
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                foreach (var e in screen.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
                screen.Add(New(-3000, "snd", "9", "Step", "0.00", "0.00", "1", "0", "0")); // else sounds are not compared
                screen.ByTime();
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
            return c.Mismatches.Where(m => (m.Kind is "prj" or "cos" or "snd" || m.Kind == also) && Math.Abs(m.T - Session.T0 - At) < 1000).Select(m => $"{m.Kind} {m.Text}").ToList();
        }

        private static string[] Look(string name, string x, string y) => new[] { name, x, y, "1.00", "90", "4-4-4-4", "Actor" };
        private static string[] Heard(string name, string x, string y) => new[] { name, x, y, "1", "0", "0" };

        // The times of cast-back-ball 2026-12-29_14-14-22 from 12.3 s on. backAt 0: the guest never took it back. endsAt: when the host's was gone.
        private static Session Shot(string name = "Fireball", bool hostMadeIt = true, bool blow = true, int endsAt = 281, int backAt = 295, string how = "there", string hostsX = "0.42")
        {
            var s = new Session(0);
            if (hostMadeIt)
            {
                s.Host.Add(New(58, "prj", "901", "w1", name, hostsX, "1.48"));
                s.Host.Add(New(endsAt, "went", "p901", hostsX, "1.48"));
            }
            s.Guest.Add(New(12, "prj", "902", "w1", name, "0.42", "1.48"));
            if (blow)
            {
                s.Host.Add(New(269, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(304, "wst", "1", "Hurt", "-"));
            }
            if (backAt > 0)
            {
                s.Guest.Add(New(backAt, "back", "w1", name, Session.N((backAt - 12) / 1000.0), how));
                s.Guest.Add(New(backAt + 21, "went", "p902", "0.70", "-5.44"));
            }
            return s;
        }

        // soak-versus-4p 2026-12-30_08-25-10, 801.7 s, a friend's copy: it lifts its rock as the host stands still for 410 ms. The host's wizard lifts its own at the end of that, and is hit after 82 ms.
        // One guest's copy threw at a wall beside the hand, where the rock broke, the other's flew until it was taken back.
        [Test]
        private static void ACopyThrewWhileTheHostStoodStill()
        {
            foreach (var (what, frame, blowAt, back, x, clean) in new[]
            {
                ("it broke at the wall", 410.56, 414, false, "28.96", true), ("it was taken back", 410.56, 414, true, "28.96", true),
                ("the host did not stand still", 0.0, 414, false, "28.96", false), ("the host did not stand still, and it was taken back", 0.0, 414, true, "28.96", false),
                ("the host's had the time to throw", 410.56, 600, false, "28.96", false), ("the sound of something else", 410.56, 414, false, "40.00", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == "2");
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "snd" && e.T > Session.T0 + At - 88 && e.T < Session.T0 + At + 316);
                if (frame > 0) s.Host.RemoveAll(e => e.T > Session.T0 + At - 88 && e.T < Session.T0 + At + 316);
                if (frame > 0) s.Host.Add(New(323, "feel", "-", "hitchMs", Session.N(frame)));
                s.Host.Add(New(332, "wst", "2", "UseThrowBoulder", "UseThrowBoulder"));
                s.Host.Add(New(332, "atk", "900", "w2", "UseThrowBoulder", "28.62", "-17.77"));
                s.Host.Add(New(332, "prj", "900", "w2", "Boulder", "28.62", "-17.77"));
                s.Host.Add(New(blowAt, "wst", "2", "Hurt", "-"));
                s.Host.Add(New(blowAt + 17, "went", "p900", "28.62", "-17.77"));
                s.Guest.Add(New(0, "wst", "2", "UseThrowBoulder", "UseThrowBoulder"));
                s.Guest.Add(New(0, "atk", "901", "w2", "UseThrowBoulder", "28.96", "-17.57"));
                s.Guest.Add(New(0, "prj", "901", "w2", "Boulder", "28.96", "-17.57"));
                s.Guest.Add(New(182, "atk", "902", "w2", "UseThrowBoulder", "28.96", "-16.57"));
                s.Guest.Add(New(183, "snd", "903", Heard("ThrowBoulder", x, "-16.57")));
                s.Guest.Add(New(183, "cos", "904", Look("RockBurstDirectionalEffect", x, "-16.67")));
                if (back) s.Guest.Add(New(blowAt + 5, "back", "w2", "Boulder", "0.41", "there"));
                s.Guest.Add(New(back ? blowAt + 23 : 200, "went", "p901", back ? "23.96" : "28.96", "-16.57"));
                s.Guest.Add(New(blowAt + 2, "wst", "2", "Hurt", "-"));
                var told = Told(s, "atk");
                T.Check(told.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", told)}");
            }
        }

        [Test]
        private static void AShotThatTheHostsWizardDroppedIsTheOneThatTheGuestTookBack()
        {
            // The mod names all that a wizard holds or loses by a blow in HeldShots: the comparison goes by no name.
            foreach (string name in new[] { "Fireball", "IceLance", "Boulder", "EarthHammer", "AirDart", "AirSpinner" })
            {
                var told = Told(Shot(name));
                T.Check(told.Count == 0, $"{name}: {string.Join(" | ", told)}");
            }
            foreach (var (what, s) in new[]
            {
                ("the host's flew on", Shot(endsAt: 800)), ("the host's had ended before the blow", Shot(endsAt: 200)), ("no blow came", Shot(blow: false)),
                ("the host's was made elsewhere", Shot(hostsX: "9.42")),
            })
                T.Check(Told(s).Exists(m => m.StartsWith("prj", StringComparison.Ordinal)), what + ": is told");
            T.Check(Told(Shot(hostMadeIt: false)).Count == 0, "the host never had one: as before");
            // soak-versus-4p 2026-12-30_15-26-47, 90.2 s: a dart breaks for 0.25 s after the blow.
            foreach (var (name, endsAt, blow, told) in new[] { ("AirDart", 575, true, false), ("Fireball", 575, true, true), ("AirDart", 700, true, true), ("AirDart", 575, false, true) })
                T.Check(Told(Shot(name, endsAt: endsAt, blow: blow)).Exists(m => m.StartsWith("prj", StringComparison.Ordinal)) == told, $"{name} gone at {endsAt} ms, blow {blow}: told should be {told}");
            // The same run, 1435.0 s: it was breaking already as the word came. In the last two it broke at the word, or the host's flew on for longer.
            foreach (var (name, endsAt, wentAt, told) in new[] { ("AirDart", 440, 444, false), ("Boulder", 440, 444, true), ("AirDart", 700, 555, true), ("AirDart", 540, 444, true) })
            {
                var s = Shot(name, endsAt: endsAt, blow: false);
                s.Guest.Find(e => e.Kind == "went").T = Session.T0 + At + wentAt;
                T.Check(Told(s).Exists(m => m.StartsWith("prj", StringComparison.Ordinal)) == told, $"{name} gone at {endsAt} on the host and {wentAt} ms here: told should be {told}");
            }
        }

        // moments-random-versus 2026-12-30_23-32-58, 134.6 s: a dropped Wind Ball breaks at the blow, and the game takes it away a second later.
        [Test]
        private static void ADroppedBallThatFadesForASecond()
        {
            foreach (string name in new[] { "WindBall", "WaterBallProjectile", "VacuumFlame", "BlazingComboProjectile" })
                T.Check(Told(Shot(name, endsAt: 1264)).Count == 0, name + ": " + string.Join(" | ", Told(Shot(name, endsAt: 1264))));
            var flew = Shot("WindBall", endsAt: 1264);
            flew.Host.Find(e => e.Kind == "went")!.F = new[] { "5.42", "8.48" };
            foreach (var (what, s) in new[]
            {
                ("a ball of fire does not fade", Shot(endsAt: 1264)), ("the host's flew on", flew), ("gone too early for its second", Shot("WindBall", endsAt: 900)),
                ("gone too late", Shot("WindBall", endsAt: 1400)), ("no blow", Shot("WindBall", endsAt: 1264, blow: false)), ("no word took it back", Shot("WindBall", endsAt: 1264, backAt: 0)),
                ("the word took it back before the blow", Shot("WindBall", endsAt: 1264, backAt: 200)), ("made elsewhere", Shot("WindBall", endsAt: 1264, hostsX: "9.42")),
            })
            {
                if (what == "no word took it back") s.Guest.RemoveAll(e => e.Kind == "prj"); // made on the host alone
                T.Check(Told(s).Exists(m => m.StartsWith("prj", StringComparison.Ordinal)), what + ": is told");
            }
        }

        // clear-view-4p 2027-01-01_19-49-39, 60.9 s: how long the two were there. The tests above do not ask it: their made up session has a slow motion just then.
        [Test]
        private static void ADroppedBallWasThereUntilTheBlow()
        {
            foreach (var (what, name, endsAt, blow, hostsX, wentAt, told) in new[]
            {
                ("as recorded", "VacuumFlame", 1264, true, "0.42", 298, false), ("the other ball that is written down at once", "WindBall", 1264, true, "0.42", 298, false),
                ("one that fades on both screens", "WaterBallProjectile", 1264, true, "0.42", 1290, false),
                ("one that fades on both screens and stays here", "WaterBallProjectile", 1264, true, "0.42", 2400, true),
                ("the guest's stayed after the word", "VacuumFlame", 1264, true, "0.42", 600, true), ("the guest's stayed for long", "VacuumFlame", 1264, true, "0.42", 2400, true),
                ("no blow", "VacuumFlame", 1264, false, "0.42", 298, true), ("the host's ended later than it fades", "VacuumFlame", 1500, true, "0.42", 298, true),
                ("the host's had left the hand", "VacuumFlame", 1264, true, "4.42", 298, true), ("a shot that does not fade", "Boulder", 1264, true, "0.42", 298, true),
            })
            {
                var c = Lasted(name, endsAt, blow, hostsX, wentAt, back: true);
                T.Check(c.Exists(m => m.Contains("was there for")) == told, $"{what}: told should be {told}: {string.Join(" | ", c)}");
            }
            T.Check(Lasted("VacuumFlame", 1264, true, "0.42", 298, back: false).Exists(m => m.Contains("was there for 1.2 s on the host and for 0.3 s on the guest")), "no word took it back: it is told");

            static List<string> Lasted(string name, int endsAt, bool blow, string hostsEndX, int wentAt, bool back)
            {
                var s = Shot(name, endsAt: endsAt, blow: blow);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "slow");
                s.Host.Find(e => e.Kind == "went" && e.Key == "p901")!.F = new[] { hostsEndX, "1.48" };
                var went = s.Guest.Find(e => e.Kind == "went" && e.Key == "p902")!;
                went.T = Session.T0 + At + wentAt;
                went.F = new[] { "0.52", "0.48" };
                if (!back) s.Guest.RemoveAll(e => e.Kind == "back");
                return Told(s);
            }
        }

        // Which shots the mod's recorder writes down as gone while the game still keeps them: each is one that the comparison knows to fade, or no wizard ever drops it from its hand.
        [Test]
        private static void EachShotThatIsWrittenDownAtOnceIsKnownToFade()
        {
            var neverInTheHand = new HashSet<string> { "ChaosEraser", "FlameBuster" }; // their arcana drop nothing as they end (tools/PatchCheck/InTheHand.cs)
            string? folder = AppDomain.CurrentDomain.BaseDirectory;
            const string File = "WolMultiplayer/Diagnostics/EndRecorder.cs";
            while (folder != null && !System.IO.File.Exists(System.IO.Path.Combine(folder, File))) folder = System.IO.Path.GetDirectoryName(folder);
            T.Check(folder != null, File + " is not there");
            if (folder == null) return;
            string source = System.IO.File.ReadAllText(System.IO.Path.Combine(folder, File));
            int from = source.IndexOf("bool HasGoneOut(", StringComparison.Ordinal);
            string body = from < 0 ? "" : source.Substring(from, source.IndexOf(';', from) - from);
            var kinds = System.Text.RegularExpressions.Regex.Matches(body, @"shot is (\w+) \w+").Select(m => m.Groups[1].Value).ToList();
            T.Check(kinds.Count >= 4, $"only {kinds.Count} kinds found in HasGoneOut: {string.Join(" ", kinds)}");
            foreach (string kind in kinds.Where(k => !neverInTheHand.Contains(k)))
                T.Check(Told(Shot(kind, endsAt: 1264)).Count == 0, $"{kind} is written down as gone at once: name it in FadesForASecond (DroppedShots.cs), or here if no wizard drops it");
            foreach (string kind in neverInTheHand) T.Check(kinds.Contains(kind), kind + " is not in HasGoneOut any more: take it out here");
        }

        // The same run, 169.3 s: the time stood still for everybody, then the word of the blow took the guest's Twister back. The host never made one.
        [Test]
        private static void TimeThatStoodStillIsNoTimeThatAShotWasSeenFor()
        {
            foreach (var (what, here, there, back, fine) in new[]
            {
                ("both stood still", true, true, true, true), ("nobody did", false, false, true, false),
                ("only the guest did", true, false, true, false), ("only the host did", false, true, true, false), ("never taken back", true, true, false, false),
            })
            {
                var s = new Session(0);
                foreach (var screen in new[] { s.Guest, s.Host }) screen.RemoveAll(e => e.Kind == "slow"); // the made up session has one of its own just then
                s.Guest.Add(New(0, "prj", "902", "w1", "Twister", "0.42", "1.48"));
                foreach (var (stands, screen) in new[] { (here, s.Guest), (there, s.Host) })
                {
                    if (!stands) continue;
                    screen.Add(New(-13, "slow", "-", "1"));
                    screen.Add(New(857, "slow", "-", "0"));
                }
                if (back) s.Guest.Add(New(800, "back", "w1", "Twister", "0.80", "there"));
                T.Check(Told(s).Exists(m => m.StartsWith("prj", StringComparison.Ordinal)) != fine, what);
            }
        }

        [Test]
        private static void EachDroppedShotStandsForOne()
        {
            var s = Shot();
            s.Host.Add(New(60, "prj", "903", "w1", "Fireball", "0.42", "1.48"));
            s.Host.Add(New(281, "went", "p903", "0.42", "1.48"));
            T.Check(Told(s).Count == 1, "the host dropped two, the guest took back one");
            s.Guest.Add(New(14, "prj", "904", "w1", "Fireball", "0.42", "1.48"));
            s.Guest.Add(New(295, "back", "w1", "Fireball", "0.28", "there"));
            var told = Told(s);
            T.Check(told.Count == 0, "two and two: " + string.Join(" | ", told));
        }

        // moments-random-versus 2026-12-29_08-36-00, 126.5 s: the guest's took back a wave more than the host's wizard made, and the host's last one ended as the blow came.
        [Test]
        private static void AShotTooManyIsNotTheOneThatTheHostDropped()
        {
            foreach (bool extra in new[] { true, false })
            {
                var s = new Session(0);
                s.Host.Add(New(65, "prj", "901", "w1", "EarthCascade", "22.53", "-11.73"));
                s.Host.Add(New(131, "prj", "902", "w1", "EarthCascade", "22.84", "-11.86"));
                s.Host.Add(New(147, "wst", "1", "Hurt", "-"));
                s.Host.Add(New(165, "went", "p902", "22.84", "-11.86"));
                s.Guest.Add(New(32, "prj", "911", "w1", "EarthCascade", "22.51", "-11.73"));
                if (extra) s.Guest.Add(New(99, "prj", "912", "w1", "EarthCascade", "22.80", "-11.86"));
                s.Guest.Add(New(148, "prj", "913", "w1", "EarthCascade", "22.45", "-11.71"));
                s.Guest.Add(New(150, "back", "w1", "EarthCascade", "0.00", "there"));
                foreach (var screen in new[] { s.Host, s.Guest }) screen.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
                T.Check(c.ShotsTakenBack.Count == (extra ? 1 : 0), $"a surplus {extra}: {c.ShotsTakenBack.Count} that the host never had");
                T.Check(!c.Mismatches.Any(m => m.Kind == "prj"), $"a surplus {extra}: {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
            }
        }

        // cast-back-lance 2026-12-29_14-15-26, 12.5 s: the throw is heard and seen on the guest alone. And 2026-12-29_15-42-49, 12.5 s: the host's lance
        // breaks in the hand, and the guest's goes out without a sound, as the mod has it. One that is never taken back breaks at the wall.
        [Test]
        private static void TheThrowOfADroppedShotAndWhereItBroke()
        {
            Session Lance(Action<Session> add, bool back = true, bool throws = true)
            {
                var s = Shot("IceLance", backAt: back ? 295 : 0);
                s.Host.Add(New(272, "cos", "910", Look("IcicleBreakEffect", "0.42", "1.48")));
                s.Host.Add(New(273, "snd", "911", Heard("IceExplode", "0.42", "1.48")));
                if (!back) s.Guest.Add(New(296, "cos", "912", Look("IcicleBreakEffect", "0.70", "-5.00")));
                if (throws)
                {
                    s.Guest.Add(New(160, "snd", "914", Heard("IceSwordSwing", "0.42", "1.48")));
                    s.Guest.Add(New(175, "cos", "915", Look("SnowEmitter", "0.42", "-0.07")));
                    s.Guest.Add(New(176, "cos", "916", Look("IcicleBreakEffect", "0.42", "-0.07")));
                }
                add(s);
                return s;
            }
            var told = Told(Lance(s => { }));
            T.Check(told.Count == 0, string.Join(" | ", told));
            T.Check(Told(Lance(s => { }, back: false)).Exists(m => m.Contains("IceExplode")), "never taken back: the host's break is told");
            T.Check(Told(Lance(s => { }, back: false)).Exists(m => m.Contains("IceSwordSwing")), "never taken back: the throw is told");
            T.Check(Told(Lance(s => { }, back: false, throws: false)).Exists(m => m.Contains("units apart")), "never taken back: where it broke is told");
            foreach (var (what, add) in new (string, Action<Session>)[]
            {
                ("Rattle", s => s.Guest.Add(New(160, "snd", "920", Heard("Rattle", "9.00", "1.48")))),    // elsewhere
                ("Rattle", s => s.Guest.Add(New(330, "snd", "920", Heard("Rattle", "0.42", "1.48")))),    // after the word
                ("Rattle", s => s.Guest.Add(New(-20, "snd", "920", Heard("Rattle", "0.42", "1.48")))),    // before the shot
                ("Glitter", s => s.Guest.Add(New(330, "cos", "920", Look("Glitter", "0.42", "1.48")))),
                ("Glitter", s => s.Guest.Add(New(160, "cos", "920", Look("Glitter", "9.00", "1.48")))),
                ("Rattle", s => s.Host.Add(New(272, "snd", "920", Heard("Rattle", "9.00", "1.48")))),     // on the host: elsewhere
                ("Rattle", s => s.Host.Add(New(200, "snd", "920", Heard("Rattle", "0.42", "1.48")))),     // before the blow
                ("Rattle", s => s.Host.Add(New(330, "snd", "920", Heard("Rattle", "0.42", "1.48")))),     // after its shot was gone
                ("Glitter", s => s.Host.Add(New(272, "cos", "920", Look("Glitter", "9.00", "1.48")))),
            })
                T.Check(Told(Lance(add)).Exists(m => m.Contains(what)), what + ": is told");
        }
    }
}
