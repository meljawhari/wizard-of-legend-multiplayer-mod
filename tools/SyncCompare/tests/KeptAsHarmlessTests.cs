// KeptAsHarmless.cs: each rule with the case that it is for, and with near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class KeptAsHarmlessTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };
        private static string N(double v) => Session.N(v);

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted, of {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        // The host's wizard (slot 0) and the guest's own (1) stand still from 71 s on, in the places given.
        private static Session Standing(double x0, double y0, double x1, double y1)
        {
            var s = new Session(0);
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.RemoveAll(e => e.T > Session.T0 + 71000 && (e.Key is "0" or "1" && e.Kind is "wst" or "wiz" || e.Kind is "pic" or "move" or "prj" or "cos" or "atk" or "went" or "snd" or "hit" or "dmg"));
                for (double t = 71; t < 98; t += 0.1)
                {
                    side.Add(New(t, "wiz", "0", N(x0), N(y0), "100", "Idle", "1"));
                    side.Add(New(t, "wiz", "1", N(x1), N(y1), "100", "Idle", "1"));
                }
                side.Add(New(71, "wst", "0", "Idle", "-"));
                side.Add(New(71, "wst", "1", "Idle", "-"));
            }
            return s;
        }

        [Test]
        private static void AWhipMayLashAtOneMoreBeforeTheHostsWord()
        {
            void Case(string what, bool clean, int more = 2, double there = 3, bool hostHit = false, bool number = false, string whip = "1")
            {
                var s = Standing(3, 2, 9, 2);
                int id = 900;
                void Lash(List<Ev> side, double t, double x) => side.Add(New(t, "atk", (id++).ToString(), "w" + whip, "UseShockWhip", N(x), "2.00"));
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    side.Add(New(90 + late, "wst", whip, "UseShockWhip", "UseShockWhip"));
                    for (int i = 0; i < 4; i++) Lash(side, 90 + late + i * 0.1, whip == "1" ? 8 : 4);
                    side.Add(New(90.6 + late, "wst", whip, "Idle", "-"));
                }
                for (int i = 0; i < more; i++) Lash(s.Guest, 90.13 + i * 0.1, there);
                if (hostHit) s.Host.Add(New(90.1, "hit", "w0", "10", "0", "w1"));
                if (number) s.Guest.Add(New(90.25, "dmg", "w0", "10", "0", "0"));
                Check(what, clean, s, "WhippedOneMoreBeforeTheWord", "atk");
            }
            Case("two lashes at one more", true);
            Case("a third one", false, more: 3);
            Case("nobody stands there", false, there: 14);
            Case("the host's touched that one too", false, hostHit: true);
            Case("a number came", false, number: true);
            Case("a friend's copy, which waits for the word", false, there: 9, whip: "0");
        }

        [Test]
        private static void AChargeMayStrikeOneThatHadJustDiedOnTheHost()
        {
            void Case(string what, bool clean, int died = -20, int news = 25, double beside = 1, bool hostDashed = true)
            {
                var s = Standing(3, 2, 9, 2);
                foreach (var (side, dead) in new[] { (s.Host, died), (s.Guest, news) })
                {
                    side.Add(New(80, "esp", "777", "Ghoul", "3.00", N(2 + beside)));
                    for (double t = 80; t < 90.1 + dead / 1000.0; t += 0.1) side.Add(New(t, "ene", "777", "3.00", N(2 + beside), "10", "Idle", "1"));
                    side.Add(New(90.1 + dead / 1000.0, "edie", "777"));
                }
                if (hostDashed)
                {
                    s.Host.Add(New(90.09, "wst", "0", "UseExplosiveCharge", "UseExplosiveCharge"));
                    s.Host.Add(New(90.09, "atk", "901", "w0", "UseExplosiveCharge", "3.00", "2.00"));
                    s.Host.Add(New(90.4, "wst", "0", "Idle", "-"));
                }
                s.Guest.Add(New(90.07, "wst", "0", "UseExplosiveCharge", "UseExplosiveCharge"));
                s.Guest.Add(New(90.07, "atk", "902", "w0", "UseExplosiveCharge", "3.00", "2.00"));
                s.Guest.Add(New(90.1, "atk", "903", "w0", "UseExplosiveCharge", "3.00", "2.00"));
                s.Guest.Add(New(90.4, "wst", "0", "Idle", "-"));
                Check(what, clean, s, "ChargedAtOneThatHadJustDied", "atk");
            }
            Case("dead there, not here yet", true);
            Case("long dead there", false, died: -160);
            Case("the news came long after", false, news: 120);
            Case("beside the body", false, beside: 2.5);
            Case("the host never dashed", false, hostDashed: false);
        }

        [Test]
        private static void AFlameMayOpenAtOneThatHadJustDiedOnTheHost()
        {
            void Case(string what, bool clean, int died = -25, int? news = 4, bool flewOn = true, bool nearerAlive = false, double endsAt = 15, string owner = "1", double beside = 0.8, bool struck = true)
            {
                var s = Standing(3, 2, 3, 8);
                void Foe(List<Ev> side, string id, double x, int? dead)
                {
                    side.Add(New(80, "esp", id, "Ghoul", N(x), "8.00"));
                    for (double t = 80; t < 90.1 + (dead ?? 3000) / 1000.0; t += 0.1) side.Add(New(t, "ene", id, N(x), "8.00", "10", "Idle", "1"));
                    if (dead != null) side.Add(New(90.1 + dead.Value / 1000.0, "edie", id));
                }
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    Foe(side, "777", 6 + beside, side == s.Host ? died : news);
                    if (nearerAlive) Foe(side, "778", 6.2, null);
                }
                void Atk(List<Ev> side, double t, string id, double x) => side.Add(New(t, "atk", id, "w" + owner, "UseVacuumFlame", N(x), "8.00"));
                Atk(s.Host, 90.0, "901", 4);
                s.Host.Add(New(90.9, "went", "a901", "15.00", "8.00"));
                Atk(s.Host, 90.9, "902", 15);
                Atk(s.Guest, 89.99, "911", 4);
                s.Guest.Add(New(90.1, "went", "a911", "6.00", "8.00"));
                Atk(s.Guest, 90.1, "912", 6);
                if (struck) s.Guest.Add(New(90.101, "hit", "e777", "10", "0", "w" + owner));
                if (nearerAlive) s.Guest.Add(New(90.101, "hit", "e778", "10", "0", "w" + owner));
                s.Guest.Add(New(90.88, "went", "a912", flewOn ? N(endsAt) : "6.00", "8.00"));
                Atk(s.Guest, 90.88, "913", 15);
                Check(what, clean, s, "MetOneThatHadDiedThere", "atk");
            }
            Case("dead there, the word right after the touch", true);
            Case("alive on the host", false, died: 300, news: 320);
            Case("the word was here already", false, died: -60, news: -20);
            Case("the word came later than the line", false, died: -25, news: 400);
            Case("it stood where it opened: not taken back", false, flewOn: false);
            Case("it flew on elsewhere", false, endsAt: 10);
            Case("one that lives was nearer", false, nearerAlive: true);
            Case("it struck nobody there", false, struck: false);
            Case("the dead one lay beside it", false, beside: 2.5);
            Case("a friend's screen", false, owner: "0");
        }

        [Test]
        private static void AFlameMayOpenAtOneThatTheHostsFlewPast()
        {
            // Both fly to the right. The enemy's body is 0.75 above its feet; the own flame flies at 8, the host's further up.
            void Case(string what, bool clean, double hostsY = 8.7, double feet = 7, bool flewOn = true, double endsAt = 15, string owner = "1", bool struck = true, int? hostStruck = null, int? died = null)
            {
                var s = Standing(3, 2, 3, 8);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(80, "esp", "777", "Ghoul", "6.30", N(feet)));
                    for (double t = 80; t < 93; t += 0.1) side.Add(New(t, "ene", "777", "6.30", N(feet), "10", "Idle", "1"));
                    if (died != null) side.Add(New(90.1 + died.Value / 1000.0, "edie", "777"));
                }
                void Atk(List<Ev> side, double t, string id, double x, double y) => side.Add(New(t, "atk", id, "w" + owner, "UseVacuumFlame", N(x), N(y)));
                Atk(s.Host, 90.0, "901", 4, hostsY);
                s.Host.Add(New(90.9, "went", "a901", "15.00", N(hostsY)));
                Atk(s.Host, 90.9, "902", 15, hostsY);
                if (hostStruck != null) s.Host.Add(New(90.1 + hostStruck.Value / 1000.0, "hit", "e777", "10", "0", "w" + owner));
                Atk(s.Guest, 89.99, "911", 4, 8);
                s.Guest.Add(New(90.1, "went", "a911", "6.00", "8.00"));
                Atk(s.Guest, 90.1, "912", 6, 8);
                if (struck) s.Guest.Add(New(90.101, "hit", "e777", "10", "0", "w" + owner));
                s.Guest.Add(New(90.88, "went", "a912", flewOn ? N(endsAt) : "6.00", "8.00"));
                Atk(s.Guest, 90.88, "913", 15, 8);
                Check(what, clean, s, "MetOneThatTheHostsFlewPast", "atk");
            }
            Case("the host's flew past further up", true);
            Case("both flew the same way: the host's had to touch it too", false, hostsY: 8);
            Case("the host's flew nearer to it", false, hostsY: 7.6);
            Case("the host's struck it as well", false, hostStruck: 40);
            Case("it was dead on the host", false, died: -60);
            Case("it stood where it opened: not taken back", false, flewOn: false);
            Case("it flew on elsewhere", false, endsAt: 10);
            Case("it struck nobody there", false, struck: false);
            Case("the one that it struck stood too far off", false, feet: 5.5);
            Case("a friend's screen, whose copy has to wait", false, owner: "0");
        }

        [Test]
        private static void TheHumOfTheLastSplintersMayBeginOnceMore()
        {
            void Case(string what, bool clean, int endsAfter = 40, bool guestHadIt = true)
            {
                var s = Standing(3, 2, 9, 2);
                Ev Hum(string id, double t) => New(t, "snd", id, "LightningPinball", "3.00", "2.00", "1", "1", "0", "-1.00", "-1.00");
                foreach (var (side, late) in new[] { (s.Host, 0.0), (s.Guest, 0.02) })
                {
                    side.Add(New(85 + late, "prj", "950", "w0", "VoltSplinterProjectile", "3.00", "2.00", "4-4-4-4", "Effect"));
                    side.Add(New(side == s.Host ? 87.7 + endsAfter / 1000.0 : 87.68, "went", "p950", "3.00", "2.00"));
                    if (guestHadIt || side == s.Host) side.Add(Hum("951", 85 + late));
                }
                s.Host.Add(Hum("952", 87.7));
                Check(what, clean, s, "HumOfTheLastSplinters", "snd");
            }
            Case("cut off at once", true);
            Case("a splinter circles on", false, endsAfter: 300);
            Case("the guest never had it", false, guestHadIt: false);
        }

        // spells-lightning 2027-01-02_08-01-27, 337.5 s, in its own times: five of the host's six ended 14 ms before its hum began again and the sixth 2 ms after it, 5.2 s after the cast. The guest's six ended in one picture.
        [Test]
        private static void TheHumBetweenTheLastTwoSplintersMayBeginOnceMore()
        {
            foreach (bool onHost in new[] { true, false })
            {
                void Case(string what, bool clean, int stoppedBefore = 14, int endsAfter = 2, bool otherHadIt = true, string stoppedBy = "w0", bool others = true)
                {
                    var s = Standing(3, 2, 9, 2);
                    var (shown, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    Ev Hum(string id, double t) => New(t, "snd", id, "LightningPinball", "3.00", "2.00", "1", "1", "0", "-1.00", "-1.00");
                    foreach (var side in new[] { shown, other })
                    {
                        double cast = side == shown ? 80 : 80.025;
                        for (int i = 0; i < 6; i++)
                        {
                            bool last = i == 5;
                            if (!last && !others) continue;
                            side.Add(New(cast, "prj", (950 + i).ToString(), last ? "w0" : stoppedBy, "VoltSplinterProjectile", N(3 + i * 0.1), "3.00", "4-4-4-4", "Effect"));
                            side.Add(New(side == other ? 85.244 : last ? 85.233 + endsAfter / 1000.0 : 85.233 - stoppedBefore / 1000.0, "went", "p" + (950 + i), N(3 + i * 0.1), "3.00"));
                        }
                        if (side == shown || otherHadIt) side.Add(Hum("961", cast + 0.001));
                    }
                    shown.Add(Hum("962", 85.233));
                    Check($"{what}, {(onHost ? "host" : "guest")}", clean, s, "HumOfTheLastSplinters", "snd");
                }
                Case("as recorded", true);
                Case("the last one circles on", false, endsAfter: 300);
                Case("the last one circles on for a few pictures", false, endsAfter: 90);
                Case("the others had ended long before", false, stoppedBefore: 200);
                Case("there was no other", false, others: false);
                Case("the other screen never had the hum", false, otherHadIt: false);
                Case("another wizard's splinters had ended", false, stoppedBy: "w1");
            }
        }

        [Test]
        private static void ABossMayStandWhereTheHostsBeganItsRushAsTimeSlowedDown()
        {
            void Case(string what, bool clean, bool slow = true, double stands = 3, double comes = 90.45)
            {
                var s = Standing(3, 2, 9, 2);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(80, "esp", "777", "AirBoss", "3.00", "20.00"));
                    for (int i = 0; i < 170; i++)
                    {
                        double t = 80 + i * 0.1;
                        double x = side == s.Host ? t < 89.99 ? 3 : 6 : t < 89.99 ? 3 : t < comes ? stands : 6;
                        side.Add(New(t, "ene", "777", N(x), "20.00", "900", "Rush", "1"));
                    }
                    if (!slow) continue;
                    side.Add(New(89.98, "slow", "-", "1"));
                    side.Add(New(90.9, "slow", "-", "0"));
                }
                Check(what, clean, s, "StoodAsTimeSlowedDown", "ene");
            }
            Case("a third of a second in slow motion", true);
            Case("nearly the whole of it: fault-dropout-8s-on-death-rejoin 2026-12-31_13-29-43, 54.5 s", true, comes: 90.75);
            Case("only after it was over", false, comes: 91.35);
            Case("time went on as always", false, slow: false);
            Case("the host's never stood there", false, stands: 0);
            Case("it never came", false, comes: 99);
        }

        [Test]
        private static void APieceMayBePushedBeforeItJumpsToItsPlace()
        {
            void Case(string what, bool clean, double lands = 8, double pushed = 3)
            {
                var s = Standing(3, 2, 9, 2);
                foreach (var (side, x, to) in new[] { (s.Host, 3.0, 8.0), (s.Guest, 3 + pushed, lands) })
                {
                    side.Add(New(90, "atk", "901", "w0", "StalwartDefenders", N(x), "5.00"));
                    side.Add(New(90, "atk", "902", "-", "ChessPiece", N(to), "5.00"));
                }
                Check(what, clean, s, "JumpsToTheSamePlace", "atk");
            }
            Case("pushed, and lands where it should", true);
            Case("lands elsewhere", false, lands: 9);
            Case("came from too far away", false, pushed: 6);
        }

        [Test]
        private static void TheOwnWizardMayKeepItsSideAfterAStun()
        {
            void Case(string what, bool clean, bool stun = true, int hostStep = 33, double turns = 90.5, bool back = false)
            {
                var s = Standing(3, 2, 9, 2);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 88000);
                    double step = 90.017 + (host ? hostStep : 0) / 1000.0;
                    side.Add(New(89, "wst", "1", stun ? "Hurt" : "UseProbe", "-"));
                    side.Add(New(90, "wst", "1", "Idle", "-"));
                    if (host) side.Add(New(90.017, "wst", "1", "Run", "-"));
                    if (host) side.Add(New(step, "wst", "1", "Idle", "-"));
                    side.Add(New(90, "pic", "w1", "HurtRight", "0.00", "4.00", "1000", "1000", "0.00", "250"));
                    side.Add(New(90.017, "pic", "w1", "IdleRight", "0.00", "1.00", "17", "17", "0.00", "17"));
                    if (host) side.Add(New(step, "pic", "w1", "RunRight", "0.00", "0.04", hostStep.ToString(), hostStep.ToString(), "1.00", "850"));
                    double kept = turns - 90.017, left = Math.Max(0, (91.2 - turns) / (91.2 - 90.017));
                    long ms = (long)Math.Round((91.2 - step) * 1000);
                    side.Add(New(91.2, "pic", "w1", "IdleRight", "0.00", "60.00", ms.ToString(), ms.ToString(), host ? "1.00" : N(left), "17"));
                    side.Add(New(91.2, "wst", "1", "UseProbe", "UseProbe"));
                    for (double t = 88; t < 97.9; t += 0.1)
                    {
                        string way = t < 90.03 ? "1" : host || t >= turns - 0.2 && !(back && t > 90.9) ? "3" : "1";
                        side.Add(New(t, "wiz", "1", "9.00", "2.00", "100", t < 90 ? "Hurt" : "Idle", way, t < 90 ? "HurtRight" : "IdleRight"));
                    }
                }
                Check(what, clean, s, "KeptItsSideAfterAStun", "pic");
            }
            Case("one step of the host's after a stun", true);
            Case("no stun", false, stun: false);
            Case("the host's ran on", false, hostStep: 120);
            Case("turned very late", false, turns: 90.9);
            Case("turned back", false, back: true);
        }
    }
}
