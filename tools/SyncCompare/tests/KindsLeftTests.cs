// KindsLeft.cs: each rule with the case that it is for, and with near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class KindsLeftTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static string N(double v) => Session.N(v);

        // clean: nothing of that kind is told that speaks of "about".
        private static void Check(string what, bool clean, Session s, string rule, string kind, string about)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            // else places are not judged
            foreach (var e in s.Host.Concat(s.Guest).Where(e => e.Kind == "cos" && e.F.Length == 3)) e.F = e.F.Concat(new[] { "1.00", "90", "4-4-4-4", "Default" }).ToArray();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && m.Text.Contains(about)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        [Test]
        private static void ASoulThatNeverLayIsShownAtItsGhost()
        {
            void Case(string what, bool clean, double lay = 0.018, double aside = 1.8, bool fallen = true, double guestLay = 0, bool taken = true)
            {
                var s = new Session(0);
                int id = 9000;
                void Puff(List<Ev> side, double t, string name, double x) => side.Add(New(t, "cos", (id++).ToString(), name, N(x), "2.00", "2.00", "90", "4-4-4-4", "Effect"));
                if (fallen) foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 48000 && e.T < Session.T0 + 56000);
                    side.Add(New(48, "wst", "0", "Dead", "-"));
                }
                Puff(s.Host, 50, "SparkleAura", 8.65);
                Puff(s.Host, 50 + lay, "CursedAuraBurstEffect", 8.48);
                Puff(s.Host, 50 + lay, "GenericSparkEmitter", 8.48);
                Puff(s.Guest, 50 + lay + 0.017, "SparkleAura", 8.65 - aside);
                if (taken) Puff(s.Guest, 50 + lay + 0.017 + guestLay, "CursedAuraBurstEffect", 8.65 - aside);
                if (taken) Puff(s.Guest, 50 + lay + 0.017 + guestLay, "GenericSparkEmitter", 8.65 - aside);
                Check(what, clean, s, "SoulThatNeverLay", "cos", "units apart");
            }
            Case("as in the run", true);
            Case("it lay there for two messages", false, lay: 0.2);
            Case("further from the host's than a ghost reaches", false, aside: 4);
            Case("nobody had fallen", false, fallen: false);
            Case("the guest showed it lying there", false, guestLay: 0.1);
        }

        [Test]
        private static void TheCrackleOfAStrikeIsJudgedWithIt()
        {
            void Case(string what, bool clean, bool strikes = true, double heard = 0, string who = "w0")
            {
                var s = new Session(0);
                int id = 9000;
                foreach (var (side, x, late) in new[] { (s.Host, 40.0, 0.0), (s.Guest, 42.2, 0.01) })
                {
                    if (strikes) side.Add(New(50 + late, "atk", (id++).ToString(), side == s.Guest ? who : "w0", "ChainedDash", N(x), "2.00"));
                    for (int i = 0; i < 4; i++) side.Add(New(50.016 + late + i * 0.115, "snd", (id++).ToString(), "BoltRailBasic", N(x + (side == s.Guest ? heard : 0)), "2.00", "1", "0", "0", "-1.00", "1.00"));
                }
                Check(what, clean, s, "CrackleOfAStrikeThatIsJudged", "snd", "BoltRailBasic");
            }
            Case("at the strike of each screen", true);
            Case("no such strike", false, strikes: false);
            Case("heard somewhere else than the guest's strike", false, heard: 0.5);
            Case("the strike of another wizard", false, who: "w1");
        }

        [Test]
        private static void AKnightsBreakingShieldHidesTheSparkUnderIt()
        {
            void Case(string what, bool clean, bool breaks = true, bool guestBreaks = true, double after = 0.001)
            {
                var s = new Session(0);
                s.Host.Add(New(50, "cos", "9000", "ReflectEffect", "348.84", "-349.55", "4.00", "-50", "3-3-4-4", "Effect"));
                foreach (var (side, late) in new[] { (s.Host, after), (s.Guest, 0.018) })
                    if (side == s.Host ? breaks : guestBreaks) side.Add(New(50 + late, "snd", "9001", "ReflectShieldBreak", "348.00", "-348.55", "1", "0", "0", "-1.00", "1.00"));
                Check(what, clean, s, "SparkUnderABreakingShield", "cos", "ReflectEffect");
            }
            Case("as in the run", true);
            Case("a shield that holds", false, breaks: false, guestBreaks: false);
            Case("the guest never showed it break", false, guestBreaks: false);
            Case("it broke at a later blow", false, after: 0.2);
        }

        [Test]
        private static void AnOrbThatStrikesAsItIsMadeHasItsNumberOnTheHostOnly()
        {
            void Case(string what, bool clean, double aside = 0, int hosts = 3, bool made = true, bool dies = true)
            {
                var s = new Session(0);
                for (int i = 0; i < 3; i++)
                {
                    string x = N(20 + 3 * i), orb = (16871 + i).ToString();
                    foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.016) })
                    {
                        side.Add(New(49.999 + late, "esp", orb, "ShockBlenderOrb", x, "2.00"));
                        if (made || side == s.Host) side.Add(New(50 + late, "est", orb, "Spawn"));
                        double end = dies ? 50.033 : 52;
                        side.Add(New(end + late, "est", orb, "Dead"));
                        side.Add(New(end + 0.001 + late, "edie", orb));
                    }
                    if (i < hosts) s.Host.Add(New(50, "atk", (9000 + i).ToString(), "e" + orb, "LightningBossShockBlender", x, "2.00"));
                    s.Guest.Add(New(50.016, "atk", (9000 + i).ToString(), "-", "LightningBossShockBlender", N(20 + 3 * i + aside), "2.00"));
                }
                if (dies) Check(what, clean, s, "KnownByItsNumberThere", "atk", "LightningBossShockBlender");
                else
                {
                    foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                    var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                    T.Check(!c.Mismatches.Any(m => m.Kind == "atk"), $"{what}: joined, none left alone: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "atk").Select(m => m.Text))}");
                }
            }
            Case("three and three", true);
            Case("orbs that live on: joined as before", true, dies: false);
            Case("one more than the host's", false, hosts: 2);
            Case("nothing was made in that frame", false, made: false);
        }

        [Test]
        private static void ManyBlowsAtOnceLeaveAnEnemyNoStateToShow()
        {
            void Case(string what, bool clean, double gap = 0.017, bool blows = true, bool wrongHealth = false, bool dies = false)
            {
                var s = new Session(0);
                const string Blob = "20900";
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(45, "esp", Blob, "BlobMini", "9.00", "2.00"));
                    for (double t = 45; t < 52.9; t += 0.1) side.Add(New(t, "ene", Blob, "9.00", "2.00", "60", "Idle", "1"));
                    side.Add(New(45, "est", Blob, "Idle"));
                    side.Add(New(45, "hp", "e" + Blob, "60"));
                    side.Add(New(53, "est", Blob, "Dead"));
                    side.Add(New(53, "edie", Blob));
                }
                string[] states = { "Hurt", "Frozen", "Idle", "Attack", "Frozen", "Hurt" };
                int hp = 60;
                for (int i = 0; i < states.Length; i++)
                {
                    s.Host.Add(New(50 + i * gap, "est", Blob, states[i]));
                    if (blows) s.Host.Add(New(50 + i * gap + 0.004, "hp", "e" + Blob, (hp = dies && i == states.Length - 1 ? 0 : hp - 5).ToString()));
                }
                if (dies)
                {
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Key == Blob && e.T >= Session.T0 + 52000 || e.Key == Blob && e.Kind == "ene" && e.T > Session.T0 + 50000);
                        double end = 50 + (states.Length - 1) * gap + (side == s.Host ? 0.005 : 0.025);
                        side.Add(New(end, "est", Blob, "Dead"));
                        side.Add(New(end, "edie", Blob));
                    }
                    s.Guest.Add(New(50 + (states.Length - 1) * gap + 0.02, "hp", "e" + Blob, "0"));
                    Check(what, clean, s, "UnderABlowEveryFewFrames", "est", "flickered");
                    return;
                }
                s.Host.Add(New(50 + states.Length * gap + 0.3, "est", Blob, "Idle"));
                if (blows) s.Host.Add(New(50 + states.Length * gap, "hp", "e" + Blob, (hp -= 5).ToString()));
                s.Guest.Add(New(50 + states.Length * gap + 0.02, "est", Blob, "Hurt"));
                s.Guest.Add(New(50 + states.Length * gap + 0.32, "est", Blob, "Idle"));
                if (blows) s.Guest.Add(New(50 + states.Length * gap + 0.02, "hp", "e" + Blob, (wrongHealth ? 7 : hp).ToString()));
                Check(what, clean, s, "UnderABlowEveryFewFrames", "est", "flickered");
            }
            Case("a blow in every frame", true);
            Case("the last one kills it", true, dies: true);
            Case("no blow at all", false, blows: false);
            Case("the guest's health is another one", false, wrongHealth: true);
        }
    }
}
