// What stayed red in versus-match 2026-12-30_14-17-43 (O592), and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class MatchRestTests
    {
        private static Ev New(int ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 90000 + ms, Kind = kind, Key = key, F = f };

        private static List<string> Rows(Session s, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
        }

        // 70.4 s: a friend's wizard. The copy's last strike was 163 ms behind after a long frame, so it never ran before the blow; of the two later runs one was left out as a glimpse.
        [Test]
        private static void ALagDoesNotMakeALaterRunTheCounterpart()
        {
            foreach (var (what, lastStrike, struck, clean) in new[] { ("as in the run", 478, true, true), ("the guest lacks the blow", 478, false, false) })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 88000);
                foreach (var (at, state) in new[] { (0, "Idle"), (16, "ShockTouchBasic"), (115, "ShockTouchBasic"), (215, "ShockTouchBasic"), (315, "ShockTouchBasic"), (661, "Run"), (728, "Hurt"), (944, "Idle"),
                    (960, "Run"), (1010, "Hurt"), (1225, "Idle") })
                    s.Host.Add(New(at, "wst", "0", state, state[0] == 'S' ? state : "-"));
                foreach (var (at, state) in new[] { (12, "Idle"), (56, "ShockTouchBasic"), (275, "ShockTouchBasic"), (377, "ShockTouchBasic"), (lastStrike, "ShockTouchBasic"), (741, "Hurt"), (956, "Idle"),
                    (971, "Run"), (1022, "Hurt"), (1240, "Idle") })
                    if (struck || at != 741) s.Guest.Add(New(at, "wst", "0", state, state[0] == 'S' ? state : "-"));
                s.Guest.Add(New(315, "feel", "-", "frameMs", "132.26"));
                var found = Rows(s, "wst");
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // 46.7 s: slot 0's spinner on slot 1's screen.
        [Test]
        private static void AShotThatWentInTheNextFrameWasOverWithTheBlow()
        {
            foreach (var (what, went, frame, number, clean) in new[]
            {
                ("as in the run", 43, "42.41", "94", true), ("gone at once", 10, "17.00", "94", true), ("it went on for some frames", 43, "", "94", false),
                ("it flew on", 400, "42.41", "94", false), ("another blow", 43, "42.41", "95", false),
            })
            {
                var s = new Session(0);
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 88000);
                    foreach (var e in side) if (e.Kind == "wiz" && e.Key == "0") (e.F[0], e.F[1]) = ("10.69", "-31.47"); // the spinner is made beside it each time
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 80000);
                    for (int i = 0; i < 3; i++) // what the arcana leaves when nothing stops it
                    {
                        int at = -8000 + 2000 * i;
                        side.Add(New(at, "wst", "0", "AirSpinBasic", "AirSpinBasic"));
                        side.Add(New(at + 110, "prj", (900 + i).ToString(), "w0", "AirSpinner", "10.69", "-30.97", "4-4-4-2", "Actor"));
                        side.Add(New(at + 900, "wst", "0", "Idle", "-"));
                        side.Add(New(at + 1500, "went", "p" + (900 + i), "10.69", "-30.97"));
                    }
                    side.Add(New(-1000, "wst", "0", "Idle", "-"));
                    side.Add(New(host ? 0 : -28, "wst", "0", "AirSpinBasic", "AirSpinBasic"));
                    side.Add(New(host ? 108 : 103, "blow", "0", host ? "94" : number, "stuns"));
                    side.Add(New(host ? 108 : 103, "wst", "0", "Hurt", "-"));
                    side.Add(New(360, "wst", "0", "Idle", "-"));
                }
                s.Host.Add(New(108, "hit", "w0", "6", "0", "w1"));
                s.Guest.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T > Session.T0 + 90060 && e.T < Session.T0 + 90170);
                if (frame == "") for (int t = 70; t < 170; t += 16) s.Guest.Add(New(t, "feel", "-", "frameMs", "16.00"));
                else
                {
                    s.Guest.RemoveAll(e => e.T > Session.T0 + 90103 && e.T < Session.T0 + 90103 + went); // the game writes nothing in the middle of a frame
                    s.Guest.Add(New(103 + went, "feel", "-", "slowMs", frame));
                }
                s.Guest.Add(New(102, "prj", "12", "w0", "AirSpinner", "10.69", "-30.97", "4-4-4-2", "Actor"));
                s.Guest.Add(New(103 + went, "went", "p12", "10.69", "-30.97"));
                var found = Rows(s, "prj").FindAll(r => r.Contains("AirSpinner"));
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}
