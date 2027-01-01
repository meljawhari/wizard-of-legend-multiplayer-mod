// FightLeftOver.cs: single frames of two long fights (moments-random-fight 2026-12-30_09-12-03 and 09-21-49), each with its numbers and with neighbours that stay told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class FightLeftOverTests
    {
        private const int At = 50000;
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double ms, string kind, string key, params string[] f) => new Ev { T = Session.T0 + At + (long)ms, Kind = kind, Key = key, F = f };
        private static string[] Look(string name, double x, double y) => new[] { name, Session.N(x), Session.N(y), "1.00", "90", "4-4-4-4", "Actor" };
        private static string[] Heard(string name, double x, double y) => new[] { name, Session.N(x), Session.N(y), "1", "0", "0" };

        [ThreadStatic] private static string? _excused; // the rules that took something away: which one, when a neighbour is not told

        private static List<string> Told(Session s, string kinds, int withinMs = 1500)
        {
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                foreach (var e in screen.Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray(); // else places are not
                screen.Add(New(-4000, "snd", "9", "Step", "0.00", "0.00", "1", "0", "0")); // else sounds are not compared
                screen.ByTime();
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
            _excused = string.Join(" ", ((System.Collections.IDictionary)typeof(Comparer).GetField("_excused", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(c)!).Keys.Cast<string>());
            return c.Mismatches.Where(m => kinds.Split(' ').Contains(m.Kind) && Math.Abs(m.T - Session.T0 - At) < withinMs).Select(m => $"{m.Kind} {m.Text}").ToList();
        }

        private static void Quiet(List<string> told, string what) => T.Check(told.Count == 0, $"{what}: {string.Join(" | ", told)}");
        private static void Red(List<string> told, string what) => T.Check(told.Count > 0, $"{what}: nothing told, taken away by {_excused}");

        // ---- the standstill (09-21-49, 286.5 to 292.0 s) ----

        private static readonly (int Ms, double X, double Y)[] Strikes = { (531, 11.75, 35.04), (564, 10.27, 38.32), (747, 9.28, 36.52) };

        // The guest stands still for "stood" ms from 0 on; "late" is what it showed then of the host's strikes: which, and how much later than it had been due there.
        private static Session Stood(int stood, params (int Which, int Later, double Off)[] late)
        {
            var s = new Session(0);
            int n = 900;
            foreach (var (ms, x, y) in Strikes) s.Host.Add(New(ms, "atk", (n++).ToString(), "w0", "UsePhantomKnightsUlt", Session.N(x), Session.N(y)));
            s.Guest.Add(New(stood, "feel", "-", "hitchMs", stood.ToString()));
            foreach (var (which, later, off) in late)
                s.Guest.Add(New(Strikes[which].Ms + stood + later, "atk", (n++).ToString(), "w0", "UsePhantomKnightsUlt", Session.N(Strikes[which].X + off), Session.N(Strikes[which].Y)));
            return s;
        }

        private static readonly (int, int, double)[] AllLate = { (0, 570, -0.07), (1, 620, -0.01), (2, 570, 0.01) };

        [Test]
        private static void StrikesDueInALongStandstillComeAfterIt()
        {
            Quiet(Told(Stood(5535, AllLate), "atk", 10000), "each once and in order");
            Red(Told(Stood(2500, AllLate), "atk", 10000), "a standstill of 2.5 s");
        }

        [Test]
        private static void StrikesAfterAStandstillAreStillCounted()
        {
            Red(Told(Stood(5535, AllLate[0], AllLate[2]), "atk", 10000), "the middle one never came");
            Red(Told(Stood(5535, AllLate[0], (0, 600, 0.05), AllLate[1], AllLate[2]), "atk", 10000), "the first came twice");
            Red(Told(Stood(5535, (0, 570, 3), AllLate[1], AllLate[2]), "atk", 10000), "the first came 3 units beside its place");
            Red(Told(Stood(5535, (0, 900, 0), (1, 100, 0), (2, 1100, 0)), "atk", 10000), "the second came before the first");
            Red(Told(Stood(5535, (0, 2500, 0), (1, 2500, 0), (2, 2500, 0)), "atk", 10000), "all came 2.5 s too late");
        }

        // ---- a shot that broke on one who was dead on the host (09-12-03, 32.3 s) ----

        private static Session Broke(int deadBefore = 90, double hostsY = 37.6, bool struck = true)
        {
            var s = new Session(0);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                bool host = screen == s.Host;
                foreach (int ms in new[] { -200, -50, 25 }) screen.Add(New(ms, "ene", "900", "6.34", "36.57", "1", "Attack", "3", "Idle"));
                screen.Add(New(-460, "prj", host ? "801" : "802", "w1", "FrostFanProjectile", host ? "-2.01" : "-2.00", "37.39", "4-4-4-4", "Effect"));
                screen.Add(New(host ? -deadBefore : 30, "est", "900", "Dead"));
                screen.Add(New(host ? -deadBefore : 30, "hp", "e900", "0"));
                screen.Add(New(host ? -deadBefore : 30, "edie", "900"));
            }
            if (struck) s.Guest.Add(New(0, "hit", "e900", "1", "0", "w1"));
            s.Guest.Add(New(2, "cos", "810", Look("IcicleBreakEffect", 5.50, 37.49)));
            s.Host.Add(New(90, "cos", "811", Look("IcicleBreakEffect", 7.41, hostsY)));
            return s;
        }

        [Test]
        private static void AShotBreaksOnOneWhoseDeathIsOnItsWay()
        {
            Quiet(Told(Broke(), "cos", 1000), "dead on the host 90 ms before");
            Red(Told(Broke(deadBefore: 400), "cos", 1000), "dead for 0.4 s");
            Red(Told(Broke(hostsY: 40), "cos", 1000), "the host's broke off that way");
            Red(Told(Broke(struck: false), "cos", 1000), "it struck nobody");
        }

        // ---- the second ring of drops (37.9 s) ----

        private static Session Drops(bool blow = true, int second = 14, double x = 2.81)
        {
            var s = new Session(0);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                screen.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && Math.Abs(e.T - Session.T0 - At) < 300); // it walks elsewhere in the made-up session
                foreach (int ms in new[] { -41, -1, 15 }) screen.Add(New(ms, "wiz", "1", "2.17", "36.75", "485", "UseAquaCooling", "2", "GroundSlamDown"));
            }
            s.Guest.Add(New(-40, "wst", "1", "UseAquaCooling", "UseAquaCooling"));
            s.Host.Add(New(-10, "wst", "1", "UseAquaCooling", "UseAquaCooling"));
            s.Guest.Add(New(0, "cos", "821", Look("WaterDropEmitter", 2.17, 38.60)));
            s.Guest.Add(New(second, "cos", "822", Look("WaterDropEmitter", x, 38.37)));
            if (blow)
            {
                s.Host.Add(New(-5, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(8, "wst", "1", "Hurt", "-"));
            }
            return s;
        }

        [Test]
        private static void DropsOfACastThatABlowStoppedGoOnForAFrame()
        {
            Quiet(Told(Drops(), "cos", 1000), "a second ring 14 ms after the first");
            Red(Told(Drops(blow: false), "cos", 1000), "no blow");
            Red(Told(Drops(second: 90), "cos", 1000), "90 ms after the first");
            Red(Told(Drops(x: 12), "cos", 1000), "far from the first");
        }

        // ---- the last pictures of the dead (268.3 s) ----

        private static Session Knight(int guestsGame = 235, bool dead = true, double hp = 0)
        {
            var s = new Session(0);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                bool host = screen == s.Host;
                int end = host ? 11 : 49, gone = host ? 0 : 6;
                screen.Add(New(-600, "ene", "900", "3.00", "3.00", "60", "Chase", "3", "RunRight"));
                screen.Add(New(gone, "hp", "e900", Session.N(hp)));
                if (dead)
                {
                    screen.Add(New(end, "est", "900", "Dead"));
                    screen.Add(New(end + 1, "edie", "900"));
                }
                screen.Add(host ? New(end, "pic", "e900", "RunRight", "0.00", "0.10", "261", "277", "0.00", "2400")
                                : New(end, "pic", "e900", "RunRight", "0.00", "0.14", guestsGame.ToString(), guestsGame.ToString(), "0.00", "750"));
            }
            return s;
        }

        [Test]
        private static void ASlowedPictureIsComparedUntilTheHealthIsGone()
        {
            Quiet(Told(Knight(), "pic", 1000), "43 ms at full speed on the guest, 11 on the host");
            Red(Told(Knight(hp: 20), "pic", 1000), "it had health left");
            Red(Told(Knight(dead: false), "pic", 1000), "it did not die");
        }

        // ---- Piercing Shock's strokes (177.9 s) ----

        // When each picture ended, how much of it was shown and how long it was there. The guest's last began before the host's last but one had ended.
        private static readonly (int End, double To, int Game, int Real)[] Hosts = { (-1224, 0.60, 151, 170), (-1059, 0.60, 151, 165), (-878, 0.63, 165, 181), (-144, 0.61, 154, 734), (337, 1.00, 352, 481) },
            Guests = { (-1222, 0.63, 166, 180), (-1038, 0.63, 166, 184), (-857, 0.63, 165, 181), (219, 1.02, 360, 1076) },
            TwoMore = { (-1224, 0.60, 151, 170), (-1059, 0.60, 151, 165), (-878, 0.63, 165, 181), (-600, 0.61, 154, 278), (-144, 0.61, 154, 456), (337, 1.00, 352, 481) };

        private static Session Shock((int End, double To, int Game, int Real)[] hosts, string state = "UsePiercingShock", double from = 0.30)
        {
            var s = new Session(0);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                screen.Add(New(-2500, "wst", "2", state, state));
                screen.Add(screen == s.Host ? New(-1394, "pic", "w2", "ForehandRight", "0.10", "0.63", "265", "1007", "1.00", "500") : New(-1402, "pic", "w2", "ForehandRight", "0.10", "0.63", "267", "992", "1.00", "500"));
                foreach (var (end, to, game, real) in screen == s.Host ? hosts : Guests)
                    screen.Add(New(end, "pic", "w2", "ForehandRight", Session.N(from), Session.N(to), game.ToString(), real.ToString(), "1.00", "500"));
                screen.Add(New(screen == s.Host ? 335 : 217, "wst", "2", "Idle", "-"));
            }
            return s;
        }

        [Test]
        private static void PiercingShockMayBeginItsStrokeOnceMore()
        {
            Quiet(Told(Shock(Hosts), "pic", 2500), "a frame before its lightning ended");
            Red(Told(Shock(TwoMore), "pic", 2500), "two more");
            Red(Told(Shock(Hosts, state: "UseAquaBeam"), "pic", 2500), "another spell");
            Red(Told(Shock(Hosts, from: 0.10), "pic", 2500), "from another point of the picture");
        }

        // The host's one more was ended by a blow (moments-random-fight 2026-12-31_04-05-26, 165.7 s); hurtHost, hurtGuest: when it came there, 0 for never.
        private static Session ShockUntilABlow(int hurtHost, int hurtGuest, bool twoMore = false)
        {
            var strokes = (twoMore ? TwoMore : Hosts).ToArray();
            strokes[^1] = (337, 0.85, 273, 481);
            var s = Shock(strokes);
            s.Host.RemoveAll(r => r.Kind == "wst" && r.Key == "2" && r.F[0] == "Idle");
            if (hurtHost != 0) s.Host.Add(New(hurtHost, "wst", "2", "Hurt", "-"));
            if (hurtGuest != 0) s.Guest.Add(New(hurtGuest, "wst", "2", "Hurt", "-"));
            return s;
        }

        [Test]
        private static void ABlowMayEndTheStrokeThatPiercingShockBeganOnceMore()
        {
            Quiet(Told(ShockUntilABlow(335, 340), "pic", 2500), "the same blow after the guest's had run out");
            Red(Told(ShockUntilABlow(335, 0), "pic", 2500), "no blow on the guest");
            Red(Told(ShockUntilABlow(0, 340), "pic", 2500), "no blow on the host");
            Red(Told(ShockUntilABlow(335, 340, twoMore: true), "pic", 2500), "two more");
            Quiet(Told(ShockUntilABlow(335, 340), "wst", 2500), "it stood until the same blow");
            Red(Told(ShockUntilABlow(335, 0), "wst", 2500), "it stood and no blow came");
            Red(Told(ShockUntilABlow(335, 340, twoMore: true), "wst", 2500), "it stood and lacks two strokes");
        }

        // As above, but the next cast ended it (2026-12-31_15-42-47, 167.7 s): the guest stood, the host's was in the stroke that it had more.
        [Test]
        private static void ACastMayEndTheStrokeThatPiercingShockBeganOnceMore()
        {
            Quiet(Told(UntilACast("MagmaBombDash", "MagmaBombDash"), "wst", 2500), "it stood until the same dash");
            Red(Told(UntilACast("MagmaBombDash", "UseEarthDrill"), "wst", 2500), "another cast on each");
            Red(Told(UntilACast("MagmaBombDash", "MagmaBombDash", twoMore: true), "wst", 2500), "it lacks two strokes");
            Red(Told(UntilACast("Run", "Run"), "wst", 2500), "it ran on");

            static Session UntilACast(string onHost, string onGuest, bool twoMore = false)
            {
                var s = ShockUntilABlow(0, 0, twoMore);
                foreach (var screen in new[] { s.Host, s.Guest }) screen.RemoveAll(e => e.Kind == "slow"); // it had ended before the dash
                s.Host.Add(New(335, "wst", "2", onHost, onHost == "Run" ? "-" : onHost));
                s.Guest.Add(New(340, "wst", "2", onGuest, onGuest == "Run" ? "-" : onGuest));
                return s;
            }
        }

        // ---- the sound of a blow that was due in the frame in which its enemy died (191.3 s) ----

        private static Session Blow(int frame = 163, double hostsPicture = 0.64, string name = "KnightAttack", bool dies = true)
        {
            var s = new Session(0);
            s.Host.Add(New(100, "feel", "-", "hitchMs", frame.ToString()));
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                bool host = screen == s.Host;
                int end = host ? 131 : 179;
                foreach (int ms in new[] { -200, -11, 74 }) screen.Add(New(ms, "ene", "900", "-2.16", "41.98", "165", "Attack", "0", "AttackUp"));
                if (dies)
                {
                    screen.Add(New(end - 5, "est", "900", "Dead"));
                    screen.Add(New(end, "edie", "900"));
                }
                screen.Add(New(end, "pic", "e900", "AttackUp", "0.00", Session.N(host ? hostsPicture : 0.71), host ? "803" : "889", host ? "931" : "892", "0.00", "1250"));
            }
            s.Guest.Add(New(0, "snd", "830", Heard(name, -2.16, 41.98)));
            return s;
        }

        [Test]
        private static void ASoundDueInTheFrameOfItsDeathIsMissing()
        {
            Quiet(Told(Blow(), "snd", 1000), "a frame of 163 ms");
            Red(Told(Blow(frame: 20), "snd", 1000), "no long frame");
            Red(Told(Blow(hostsPicture: 0.25), "snd", 1000), "its picture was far from that point");
            Red(Told(Blow(dies: false), "snd", 1000), "it did not die");
        }

        // ---- a shot whose time was up at a wall of ice (09-21-49, 29.3 s) ----

        private static Session Wall(double guestsEnd = 9.97, bool broke = true, string shot = "FrostFanProjectile")
        {
            var s = new Session(0);
            s.Host.Add(New(-800, "prj", "841", "w1", "FrostFanProjectile", "-2.32", "37.91", "4-4-4-4", "Effect"));
            s.Guest.Add(New(-910, "prj", "842", "w1", shot, "-2.32", "37.91", "4-4-4-4", "Effect"));
            s.Host.Add(New(0, "snd", "843", Heard("ImpactIce", 10.00, 39.75)));
            s.Host.Add(New(0, "cos", "844", Look("IcicleBreakEffect", 10.00, 39.40)));
            if (broke) s.Guest.Add(New(8, "cos", "845", Look("IcicleBreakEffect", 10.00, 39.40)));
            s.Host.Add(New(10, "went", "p841", "10.00", "39.70"));
            s.Guest.Add(New(-12, "went", "p842", Session.N(guestsEnd), "39.70"));
            return s;
        }

        [Test]
        private static void AShotWhoseTimeWasUpAtTheWallMakesNoSound()
        {
            Quiet(Told(Wall(), "snd", 1000), "gone at the same place a step before");
            Red(Told(Wall(guestsEnd: 9), "snd", 1000), "gone a unit before");
            Red(Told(Wall(broke: false), "snd", 1000), "what it met did not break on the guest");
            Red(Told(Wall(shot: "IceLance"), "snd", 1000), "another shot");
        }

        // moments-random-fight 2026-12-31_02-17-51, 84.4 s, and 2026-12-31_02-18-57, 65.5 s: a Fire Bounce that met something just as it came down.
        [Test]
        private static void ALeapThatWasOverAsItBegan()
        {
            // overMs: how long the leap lasted; there, when: where and when the other screen's ball burst, seen from the landing
            foreach (var (what, overMs, over, there, when, bursts, name, clean) in new[]
            {
                ("in the same frame, 84.4 s", 1, 0.0, 0.51, 33, true, "FireBounce", true), ("an icicle, 65.5 s", 67, 1.25, 0.14, -86, true, "FireBounce", true),
                ("it leapt on", 200, 4.0, 0.51, 33, true, "FireBounce", false), ("the other screen's did not burst", 1, 0.0, 0.51, 33, false, "FireBounce", false),
                ("it burst elsewhere there", 1, 0.0, 2.5, 33, true, "FireBounce", false), ("it burst long before there", 1, 0.0, 0.51, -400, true, "FireBounce", false),
                ("another shot", 1, 0.0, 0.51, 33, true, "FlameWolf", false),
            })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = new Session(0);
                    var (leapt, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    leapt.Add(New(0, "snd", "840", Heard("FireArrowStart", -4, 39)));
                    leapt.Add(New(0, "atk", "841", "-", name, "0.12", "42.36", "0", "1"));
                    leapt.Add(New(overMs, "snd", "842", Heard("ImpactFire", -4 + over, 39)));
                    if (bursts) other.Add(New(when, "snd", "843", Heard("ImpactFire", -4 + there, 39)));
                    var attacks = Told(s, "atk", 2000);
                    if (clean) Quiet(attacks, what); else Red(attacks, what);
                    if (name != "FireBounce") continue;
                    var sounds = Told(s, "snd", 2000).FindAll(t => t.Contains("FireArrowStart"));
                    if (clean) Quiet(sounds, what + ", its sound"); else Red(sounds, what + ", its sound");
                }
        }
    }
}
