// ShotEnds.cs: where the same shot ended on both screens. A warning, so what is asked is whether it is told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class ShotEndsTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double ms, string kind, string key, params string[] f) => new Ev { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static void Shot(List<Ev> screen, string id, string who, double at, double ends, double x, double y = 0)
        {
            screen.Add(New(at, "prj", id, who, "Test", "0.00", "0.00", "4-4-4-4", "Air"));
            screen.Add(New(ends, "went", "p" + id, Session.N(x), Session.N(y)));
        }

        private static string Told(Action<Session> happens)
        {
            var s = new Session(0);
            happens(s);
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null);
            T.Check(!c.Mismatches.Any(m => m.Text.Contains("in their order")), "it is not judged");
            return c.Warnings.Find(w => w.Contains("shots in their order")) ?? "";
        }

        [Test]
        private static void AShotThatEndedElsewhereIsTold()
        {
            foreach (var (x, told) in new[] { (12.0, false), (9.1, false), (8.9, true) })
            {
                string line = Told(s => { Shot(s.Host, "900", "e5", 0, 500, 12); Shot(s.Guest, "901", "e5", 20, 520, x); });
                T.Check((line != "") == told && (!told || line.Contains("e5 Test 1x")), $"{x}: {line}");
            }
        }

        // Nearest at its birth, each of these is compared with its neighbour: they come every 40 ms, and the guest's are 30 ms late.
        [Test]
        private static void AQuickSeriesIsPairedInItsOrder()
        {
            foreach (int wrong in new[] { -1, 3 })
            {
                string line = Told(s =>
                {
                    for (int i = 0; i < 8; i++)
                    {
                        Shot(s.Host, "90" + i, "e5", 40 * i, 40 * i + 500, 12, 4 * i);
                        Shot(s.Guest, "91" + i, "e5", 40 * i + 30, 40 * i + 530, i == wrong ? 6 : 12, 4 * i);
                    }
                });
                T.Check(wrong < 0 ? line == "" : line.Contains("of 8 shots") && line.Contains("e5 Test 1x"), $"{wrong}: {line}");
            }
        }

        [Test]
        private static void OnlyWhatIsSurelyTheSameIsAsked()
        {
            string line = Told(s =>
            {
                Shot(s.Host, "900", "e5", 0, 500, 12); Shot(s.Host, "902", "e5", 0, 500, 12, 8); // two at once, and one here
                Shot(s.Guest, "901", "e5", 0, 500, 12, 8);
                Shot(s.Host, "904", "e5", 3000, 3500, 12); Shot(s.Guest, "905", "e5", 3000, 3500, 5);
            });
            T.Check(line.Contains("of 1 shots") && line.Contains("1 not surely the same") && line.Contains("e5 Test 1x"), line);
        }

        [Test]
        private static void TwoThatChangedPlacesShowTheSame()
        {
            foreach (double other in new[] { 8.0, 4.0 }) // 4: the second one is not where the first one of the host's was
            {
                string line = Told(s =>
                {
                    Shot(s.Host, "900", "e5", 0, 500, 12); Shot(s.Host, "902", "e5", 0, 500, 12, 8);
                    Shot(s.Guest, "901", "e5", 0, 500, 12, other); Shot(s.Guest, "903", "e5", 0, 500, 12);
                });
                T.Check((line == "") == (other == 8), $"{other}: {line}");
            }
        }

        // The own wizard's shot touches somebody here whom the host's misses. Its neighbours stay told: another's shot, a touch that ended nothing, and a host's that ended first.
        [Test]
        private static void AnOwnTouchThatOnlyThisScreenSawIsLeftOut()
        {
            foreach (var (what, who, touch, hostEnds, told) in new[]
                     {
                         ("own touch", "w1", 300, 700, false), ("48 ms before its end", "w1", 252, 700, false), ("76 ms before its end", "w1", 224, 700, true),
                         ("no touch", "w1", -1, 700, true), ("another's shot", "w2", 300, 700, true), ("the host's ended first", "w1", 300, 200, true),
                     })
            {
                string line = Told(s =>
                {
                    Shot(s.Host, "900", who, 0, hostEnds, hostEnds / 50.0);
                    Shot(s.Guest, "901", who, 0, 300, hostEnds == 200 ? 10 : 6);
                    Shot(s.Host, "902", "e5", 5000, 5500, 12); Shot(s.Guest, "903", "e5", 5000, 5500, 5); // so there is a line
                    if (touch >= 0) s.Guest.Add(New(touch, "hit", "e7", "20", who, "Test"));
                });
                T.Check(line.Contains(who + " Test 1x") == told && line.Contains((told ? 0 : 1) + " that touched somebody here only"), $"{what}: {line}");
            }
        }

        // At 40 pictures a second a frame is 25 ms. What belongs to one picture or the next is asked by the frames that the recording holds, not by a number of ms.
        [Test]
        private static void ASlowPictureKeepsTogetherWhatIsOfIt()
        {
            foreach (var (what, slowMs, told) in new[] { ("a usual frame", 0, true), ("a frame of 120 ms", 120, false) })
            {
                string line = Told(s =>
                {
                    if (slowMs > 0) s.Guest.Add(New(300, "feel", "f", "hitchMs", Session.N(slowMs)));
                    Shot(s.Host, "900", "w1", 0, 700, 14); Shot(s.Guest, "901", "w1", 0, 300, 6);
                    s.Guest.Add(New(200, "hit", "e7", "20", "w1", "Test"));
                });
                T.Check(line.Contains("w1 Test 1x") == told, $"the touch 100 ms before its end, {what}: {line}");
            }
            foreach (var (what, slowMs, sure) in new[] { ("two usual frames", 0, false), ("one frame of 40 ms", 40, true) })
            {
                string line = Told(s =>
                {
                    if (slowMs > 0) s.Guest.Add(New(40, "feel", "f", "slowMs", Session.N(slowMs)));
                    foreach (int at in new[] { -32, -16, 0 }) s.Guest.Add(New(at, "hit", "e9", "20", "w0", "Test")); // the pictures before it were usual ones: else the slow one is taken to be there
                    Shot(s.Host, "900", "e5", 0, 500, 12); Shot(s.Host, "902", "e5", 0, 500, 12, 8);
                    Shot(s.Guest, "901", "e5", 2, 500, 5); Shot(s.Guest, "903", "e5", 36, 500, 12, 8);
                });
                T.Check(line.Contains("e5 Test 1x") == sure, $"two of one throw 34 ms apart, {what}: {line}");
            }
        }

        [Test]
        private static void WhatTheTestMovedIsLeftOutAndALongFrameIsNamed()
        {
            foreach (var (what, row, moved, slow) in new[]
                     {
                         ("a wizard is put elsewhere", New(200, "apart", "wizard", "0", "1", "0", "0", "5", "0"), 1, 0), ("before the shot", New(-100, "apart", "wizard", "0", "1", "0", "0", "5", "0"), 0, 0),
                         ("a step sets the screens apart", New(-1000, "apart", "step", "1", "1", "an arrow is late"), 0, 0), ("a menu", New(200, "apart", "menu", "1", "1"), 0, 0),
                         ("the room is cleared", New(450, "hit", "e7", "9999", "w0", "Test"), 1, 0), ("cleared before", New(400, "hit", "e7", "9999", "w0", "Test"), 0, 0), ("a usual blow", New(450, "hit", "e7", "20", "w0", "Test"), 0, 0),
                         ("a long frame", New(300, "feel", "f", "hitchMs", "90"), 0, 1),
                     })
            {
                string line = Told(s =>
                {
                    s.Host.Add(row);
                    Shot(s.Host, "900", "e5", 0, 500, 12); Shot(s.Guest, "901", "e5", 0, 500, 5);
                    Shot(s.Host, "902", "e6", 9000, 9500, 12); Shot(s.Guest, "903", "e6", 9000, 9500, 5);
                });
                T.Check(line.Contains("e5 Test 1x") == (moved == 0) && line.Contains(moved + " while the test moved") && line.Contains("in a step that") == what.StartsWith("a step") && line.Contains($"({slow} beside a long frame"), $"{what}: {line}");
            }
        }
    }
}
