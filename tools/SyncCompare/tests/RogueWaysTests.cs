using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // soak-versus-4p 2026-12-30_15-26-47: which way the phantom rogues of a guest struck.
    internal static class RogueWaysTests
    {
        private const string Rogue = "UsePhantomRoguesBasic";

        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, Session s, string says)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            var found = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches
                .Where(m => m.Text.Contains(says)).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        // As the recorder wrote it until now, and as it does with a second look: the last way that is said of a strike counts.
        [Test]
        private static void AStrikeThatTheWordTurnedIsJudgedByItsLastWay()
        {
            foreach (var (what, second, clean) in new[] { ("looked at anew", "-78", true), ("not looked at anew", "", false), ("another way in the end", "40", false) })
            {
                var s = new Session(0);
                foreach (double t in new[] { 44.0, 45.5, 47.0, 50.0 })
                {
                    string id = ((int)(t * 10)).ToString();
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(t, "atk", id, "w0", Rogue, "3.00", "4.00"));
                    s.Host.Add(New(t + 0.034, "turn", "a" + id, "-78", "1.00"));
                    s.Guest.Add(New(t + 0.034, "turn", "a" + id, t == 50.0 ? "-" : "-78", "1.00"));
                }
                if (second != "") s.Guest.Add(New(50.066, "turn", "a500", second, "1.00"));
                Check(what, clean, s, Rogue);
            }
        }

        // 1575.6 s: the rogue of the guest's own wizard struck 47 degrees aside, 52 ms before the host's turned.
        [Test]
        private static void ASlashThatWasSeenBeforeTheWordCouldBeThere()
        {
            foreach (var (what, ahead, said, arcana, clean) in new[]
            {
                ("as recorded", 0.052, "19", Rogue, true), ("the word would have been in time", -0.06, "19", Rogue, false), ("the word said another way", 0.052, "60", Rogue, false),
                ("no word", 0.052, "", Rogue, false), ("another arcana", 0.052, "19", "UseFrostFan", false),
            })
            {
                var s = new Session(0) { TripMs = 80 };
                s.Host.Add(New(50, "atk", "990", "w1", arcana, "3.00", "4.00"));
                s.Host.Add(New(50.035, "turn", "a990", "19", "1.00"));
                s.Guest.Add(New(50 - ahead, "atk", "991", "w1", arcana, "3.05", "4.00"));
                s.Guest.Add(New(50.035 - ahead, "turn", "a991", "-28", "1.00"));
                if (said != "") s.Guest.Add(New(50.12, "late", "a991", said));
                Check(what, clean, s, arcana);
            }
        }

        // 724.3 s: it touched somebody on the guest's screen only.
        [Test]
        private static void AStrikeAtSomebodyWhomOnlyTheGuestsRogueMet()
        {
            foreach (var (what, only, onHost, clean) in new[] { ("as recorded", "a990", false, true), ("no word", "", false, false), ("another strike", "a77", false, false), ("the host's alone", "a990", true, false) })
            {
                var s = new Session(0);
                (onHost ? s.Host : s.Guest).Add(New(50, "atk", "990", "w1", Rogue, "3.00", "4.00"));
                if (only != "") s.Guest.Add(New(50.1, "only", only));
                Check(what, clean, s, Rogue);
            }
        }

        // spells-lightning 2026-12-30_16-01-41, 128.5 s: the host's knight looked back for its first three frames, long ones. The guest's never did.
        [Test]
        private static void AKnightThatTurnedLateInALongFrameOfTheHost()
        {
            foreach (var (what, frame, ends, left, clean) in new[]
            {
                ("as recorded", 98, 50.11, "0.83", true), ("no long frame", 0, 50.11, "0.83", false), ("one long after the picture", 98, 52.0, "0.83", false), ("far longer than the frame", 98, 50.11, "0.60", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "feel" && e.F[0] == "hitchMs");
                    side.Add(New(48, "esp", "900", "Knight", "3.00", "4.00"));
                    side.Add(New(51.078, "pic", "e900", "RunRight", "0.00", "0.62", "565", "1078", side == s.Host ? left : "1.00"));
                }
                if (frame > 0) s.Host.Add(New(ends, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, clean, s, "to another side");
            }
        }

        // soak-versus-4p 2026-12-30_15-26-47, 120.0 s: a mine goes over from one way to another by itself, and at a wall at once.
        [Test]
        private static void AMineThatTurnsByItself()
        {
            foreach (var (what, name, way, clean) in new[] { ("as recorded", "FireMine", "-", true), ("another way", "FireMine", "20", false), ("another shot", "Test", "-", false) })
            {
                var s = new Session(0);
                foreach (double t in new[] { 44.0, 45.5, 47.0, 50.0 })
                {
                    string id = ((int)(t * 10)).ToString();
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(t, "prj", id, "w0", name, "3.00", "4.00", "4-4-4-4", "Actor"));
                    s.Host.Add(New(t + 0.036, "turn", "p" + id, "90", "1.00"));
                    s.Guest.Add(New(t + 0.032, "turn", "p" + id, t == 50.0 ? way : "90", "1.00"));
                }
                Check(what, clean, s, name);
            }
        }
    }
}
