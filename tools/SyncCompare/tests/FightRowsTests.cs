// What moments-random-fight 2026-12-30_20-34-44 had that was no difference anybody could see (O599), and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class FightRowsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static List<string> Rows(Session s, string kind, string says)
        {
            foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == kind && m.Text.Contains(says)).Select(m => m.Text).ToList();
        }

        private static void Check(string what, bool clean, List<string> rows) => T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows)}");

        // 131.0 s: the arrow went 17 ms before the slow motion, and the copy stood 48 ms further back in the draw. Both died in it.
        [Test]
        private static void AnArrowJustBeforeTheSlowMotionInWhichItsArcherDied()
        {
            foreach (var (what, slow, drawn, after, clip, struck, clean, late) in new[]
            {
                ("as recorded", true, 649, 17, "AttackWindUpUp", false, true, 0), ("the draw ends a frame later, as an earth mage's", true, 649, 17, "AttackWindUpUp", false, true, 18), ("three frames later", true, 649, 17, "AttackWindUpUp", false, false, 50), ("time went on as usual", false, 649, 17, "AttackWindUpUp", false, false, 0), ("the copy had drawn it", true, 705, 17, "AttackWindUpUp", false, false, 0),
                ("the host's lived on", true, 649, 120, "AttackWindUpUp", false, false, 0), ("the copy did something else", true, 649, 17, "HurtUp", false, false, 0), ("the arrow struck", true, 649, 17, "AttackWindUpUp", true, false, 0),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "slow");
                    side.Add(New(48, "esp", "900", "FrostArcher", "1.00", "2.00"));
                    side.Add(New(48.1, "est", "900", "Stand"));
                    side.Add(New(host ? 49.291 : 49.362, "est", "900", "Attack"));
                    double dead = host ? 50.188 : 50.193;
                    side.Add(New(dead, "est", "900", "Dead"));
                    side.Add(New(dead + 0.001, "hp", "e900", "0"));
                    for (double t = 48.1; t < 54; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 49.3 ? "Stand" : t < dead ? "Attack" : "Dead"));
                    if (host) side.Add(New(50.006 + late / 1000.0, "pic", "e900", "AttackWindUpUp", "0.00", "2.99", "697", "714", "1.00", "183"));
                    side.Add(host ? New(dead + 0.002, "pic", "e900", "AttackReleaseUp", "0.40", "0.50", after.ToString(), "184", "1.00", "183")
                        : New(dead + 0.002, "pic", "e900", clip, "0.00", "2.82", drawn.ToString(), "816", "1.00", "183"));
                    if (!slow) continue;
                    side.Add(New(host ? 50.022 : 50.027, "slow", "-", "1"));
                    side.Add(New(host ? 50.9 : 50.905, "slow", "-", "0"));
                }
                s.Host.Add(New(50.005, "atk", "990", "e900", "FrostArcherAttack", "1.00", "2.00"));
                if (struck) s.Host.Add(New(50.1, "hit", "w0", "8", "0", "e900"));
                Check(what, clean, Rows(s, "atk", "FrostArcherAttack"));
            }
        }

        // 196.1 s: in Chaos Drop nobody sees where the wizard is until it comes down.
        [Test]
        private static void WhereAWizardIsThatNobodySees()
        {
            foreach (var (what, cast, guestHides, hostBack, clean) in new[]
            {
                ("as recorded", "UseChaosDrop", 49.55, 52.0, true), ("the guest shows it", "UseChaosDrop", -1, 52.0, false), ("the host shows it again", "UseChaosDrop", 49.55, 50.4, false),
                ("another leap", "UseEarthDrop", 49.55, 52.0, false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => (e.Kind is "wst" or "wiz") && e.Key == "1" && e.T > Session.T0 + 47000 && e.T < Session.T0 + 54000);
                    side.Add(New(47.01, "wst", "1", "Idle", "-"));
                    side.Add(New(host ? 49.435 : 49.4, "wst", "1", cast, cast));
                    side.Add(New(52.1, "wst", "1", "Idle", "-"));
                    for (double t = 47.02; t < 54; t += 0.1) side.Add(New(t, "wiz", "1", !host && t is > 50.5 and < 51.5 ? "6.60" : "3.00", "2.00", "100", t is > 49.42 and < 52.1 ? cast : "Idle", "1"));
                    if (!host && guestHides < 0) continue;
                    side.Add(New(host ? 49.6 : guestHides, "sign", "w1", "Hidden", "1.00"));
                    side.Add(New(host ? hostBack : 52.02, "sign", "w1", "Hidden", "0.00"));
                }
                Check(what, clean, Rows(s, "wiz", "units from where the host had it"));
            }
        }
    }
}
