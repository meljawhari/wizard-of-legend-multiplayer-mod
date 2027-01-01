using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // moments-random-fight 2026-12-31_14-36-58, all times as recorded there but for the first digits.
    internal static class NotDueYetTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string rule, string kind, Func<string, bool> isIt)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && isIt(m.Text)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        // The enemy stands rooted and poisoned from 36.894 s on. longer: by how much the guest's first slow motion is longer; dies: when the guest's copy goes.
        [Test]
        private static void AStatusThatWasNotOverByTheGamesClock()
        {
            foreach (var (what, longer, secondSlow, dies, clean) in new[]
            {
                ("as recorded", 0.084, true, 42.401, true),
                ("as long as the host's, and still not over", 0.0, false, 42.401, false),
                ("it lived on long enough", 0.084, true, 43.300, false),
                ("no slow motion after it", 0.084, false, 42.401, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind is "edie" or "est" or "hp" or "ene" && e.Key is "3" or "e3" && e.T > Session.T0 + 42300);
                    side.RemoveAll(e => e.Kind == "slow");
                }
                Slow(s.Host, 39.635, 41.118);
                Slow(s.Host, 41.751, 42.629);
                Slow(s.Guest, 39.604, 41.087 + longer);
                if (secondSlow) Slow(s.Guest, 41.726, 42.586);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(36.0, "num", "e3", "Movement.dashSpeedStat", "5.00"));
                    side.Add(New(36.894, "num", "e3", "Movement.dashSpeedStat", "0.00"));
                    foreach (double tick in new[] { 37.483, 38.968 }) Hurts(side, tick);
                }
                Hurts(s.Host, 41.749);
                s.Host.Add(New(41.819, "num", "e3", "Movement.dashSpeedStat", "5.00"));
                s.Host.Add(New(42.381, "edie", "3"));
                s.Guest.Add(New(dies, "edie", "3"));
                Check(what, clean, s, "NumberWasNotDueYet", "num", text => text.Contains("dashSpeed"));
                Check(what + ", its sound", clean, s, "SoundWasNotDueYet", "snd", text => text.Contains("PoisonEffect"));
            }

            void Slow(List<Ev> side, double from, double to)
            {
                side.Add(New(from, "slow", "-", "1"));
                side.Add(New(to, "slow", "-", "0"));
            }

            void Hurts(List<Ev> side, double t)
            {
                side.Add(New(t, "hit", "e3", "5", "0", "w0"));
                side.Add(New(t, "snd", (90000 + (int)(t * 10)).ToString(), "PoisonEffect", "3.54", "39.88", "1", "0", "0", "-1.00", "1.00"));
            }
        }

        // A swing goes forth and back, and the host has no row of the far end.
        [Test]
        private static void AWizardsPlaceInALongPictureOfTheHost()
        {
            foreach (var (what, frame, hostsX, clean) in new[]
            {
                ("as recorded", 103, 9.76, true),
                ("no long frame", 20, 9.76, false),
                ("the host's stroke was elsewhere", 103, 8.40, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind is "wiz" or "wst" or "atk" && (e.Key == "0" || e.F.Length > 0 && e.F[0] == "w0"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(47, "wst", "0", "UseFrostSwing", "UseFrostSwing"));
                    for (double t = 47.05; t < 54; t += 0.05)
                        if (t < 49.9 || t > 50.14) Stands(side, t, 8.2, 37.6);
                }
                Stands(s.Guest, 50.092, 9.77, 36.0);
                s.Guest.Add(New(50.108, "atk", "90001", "w0", "UseFrostSwing", "9.77", "36.90"));
                s.Host.Add(New(50.119, "atk", "90002", "w0", "UseFrostSwing", Session.N(hostsX), "36.91"));
                s.Host.Add(New(50.129, "feel", "-", "hitchMs", frame + ".00"));
                Check(what, clean, s, "HostsStrokeSaysTheSame", "wiz", _ => true);
            }

            void Stands(List<Ev> side, double t, double x, double y) => side.Add(New(t, "wiz", "0", Session.N(x), Session.N(y), "500", "UseFrostSwing", "1", "ForehandRight"));
        }

        // The own wizard's new outfit is on here first, and a message from before is still on its way.
        [Test]
        private static void TheOldHealthOfAWizardWithANewOutfit()
        {
            foreach (var (what, old, back, outfit, clean) in new[]
            {
                ("as recorded", "1", 50.875, true, true),
                ("a health that the host's never had", "7", 50.875, true, false),
                ("it stays", "1", 51.900, true, false),
                ("no other outfit", "1", 50.875, false, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "hp" && e.Key == "w1" || e.Kind == "wear" && e.Key == "1" || e.Kind == "dead");
                Has(s.Host, 45, "1");
                Has(s.Guest, 45.03, "1");
                Has(s.Guest, 50.704, "250");
                Has(s.Guest, 50.818, old);
                Has(s.Guest, back, "250");
                Has(s.Host, 50.848, "250");
                if (outfit)
                {
                    s.Guest.Add(New(50.751, "wear", "1", "Level", "BoltRailBasic"));
                    s.Host.Add(New(50.926, "wear", "1", "Level", "BoltRailBasic"));
                }
                Check(what, clean, s, "OldHealthUntilTheHostHadTheOutfit", "hp", _ => true);
            }

            void Has(List<Ev> side, double t, string health) => side.Add(New(t, "hp", "w1", health));
        }

        // moments-random 2026-12-31_14-49-19, 143.4 s.
        [Test]
        private static void AFamiliarThatWentJustAfterItsShot()
        {
            foreach (var (what, aims, goes, hostGoes, clean) in new[]
            {
                ("as recorded", 50.540, 50.774, 50.734, true),
                ("it had aimed long enough", 50.440, 50.774, 50.734, false),
                ("the host's stayed", 50.540, 50.774, 52.0, false),
                ("it never aimed", 58.0, 50.774, 50.734, false),
            })
            {
                var s = new Session();
                s.Host.Add(New(50.453, "warn", "93001", "e98", "AimLine", "-3.79", "39.99"));
                s.Host.Add(New(50.716, "snd", "93002", "ChargedArrowShoot", "-3.79", "39.99", "1", "0", "0", "-1.00", "1.07"));
                s.Host.Add(New(hostGoes, "hst", "h98", "Dead"));
                s.Guest.Add(New(aims, "warn", "93001", "e98", "AimLine", "-3.79", "39.98"));
                s.Guest.Add(New(goes, "hst", "h98", "Dead"));
                Check(what, clean, s, "ShotJustBeforeItsFamiliarWent", "snd", text => text.Contains("ChargedArrowShoot"));
            }
        }

        // moments-random 2026-12-31_14-49-19, 61.9 s.
        [Test]
        private static void AnEnemyThatCameAsARelicWent()
        {
            foreach (var (what, went, relic, clean) in new[]
            {
                ("as recorded", 38.02, "-DamageUpNoEnemyKnockback", true),
                ("long before", 30.02, "-DamageUpNoEnemyKnockback", false),
                ("another relic", 38.02, "-EnhanceDash", false),
            })
            {
                var s = new Session();
                Dove(s.Host, 37.990, "0.00");
                Dove(s.Guest, 38.042, "1.00");
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(went, "item", "2", relic));
                Check(what, clean, s, "CameAsTheRelicWent", "num", text => text.Contains("ignoreKnockback"));
            }

            void Dove(List<Ev> side, double t, string value)
            {
                side.Add(New(t, "esp", "77", "Dove", "10.00", "0.00"));
                side.Add(New(t + 0.01, "ene", "77", "10.00", "0.00", "1", "Fly", "1", "FlyRight"));
                side.Add(New(t + 0.16, "num", "e77", "Health.ignoreKnockbackVarStat", value));
                side.Add(New(t + 3.55, "edie", "77"));
            }
        }
    }
}
