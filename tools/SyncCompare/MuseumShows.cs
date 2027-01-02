using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // The tutorial's museum shows four things by itself, over and over: a figure that dashes in a zigzag, one that throws fire arcs at two dummies (NpcWizard.DashPracticeLoop and ArcanaPracticeLoop, set
    // going by MuseumTutorial), a signature (MuseumSignatureExample) and a card that turns up (MuseumTutorial.ArcanaDisplayLoop). Every screen plays them for itself from when it loaded the museum, and nobody
    // has a part in them. A guest that comes while the host is there sees them at other moments, so one dash of its zigzag was laid beside another one of the host's, 1.5 units from it: turned by 0 and by 104
    // (tutorial-path 2027-01-02_10-29-44, 6.4 s; 10-30-29, 6.6, 20.7, 24.2 and 27.7 s). Every other row of a show passed by chance alone, as long as the two were less than two seconds apart.
    // So: only while both are in the museum, and only if they did not load it together, what the shows make is taken out of both recordings and judged by the shows' own rounds:
    //   each thing has one of its name on the other screen no longer than one round before or after it, of the zigzag and the card at the same place, a puff of a dash also turned the same way;
    //   neither screen has more than one round and a quarter more of them (not asked of what a blow at a dummy shows and of the fire's own sound: NotCounted).
    // What the host says to all is compared as before: health, numbers and states of the dummies and the portals in which they come back. So is whatever lies near a wizard of a player that does more there than
    // walk, and everything if the screens loaded the museum together.
    internal sealed class MuseumShows
    {
        private const string Museum = "Tutorial";
        // Screens that load it together do so 8 to 72 ms apart (eleven recordings of 2026-12-29 to 2027-01-02).
        private const int TogetherMs = 500;
        // The last of the shows begins 2.3 s after the scene. Until then the one who came has none of it.
        private const int BegunMs = 3000;
        private const double SamePlace = 0.6; // the figure dashes from where it came to stand: up to 0.3 apart. Its next place is 1.5 away or more
        private const double SameTurn = 2, MorePart = 0.25;
        private const double NearAPlayer = 8;
        private const int ActedMs = 1000;
        private static readonly string[] OnlyWalks = { "Idle", "Run", "Paused" };

        // The sound that goes on with the signature's fire is silent on a screen whose player reads. And a dummy that is struck is the host's: a guest shows the blows of its own arcs and, by the host's word, those of the
        // host's that its own did not land (38 and 48 flashes on one of them in the run above). So how many there were is not asked of these.
        private const string GoesOn = "FireBlastODLoop";
        private static readonly string[] NotCounted = { "snd/" + GoesOn, "cos/Flash.e", "cos/HitSparkEmitter", "snd/ImpactFire" };

        private sealed record Show(string Name, int RoundMs, double Left, double Right, double Low, double High, bool Places, string[] Makes)
        {
            internal bool Has(string what, double x, double y) => x >= Left && x <= Right && y >= Low && y <= High
                && Array.Exists(Makes, m => m.EndsWith('*') ? what.StartsWith(m[..^1], StringComparison.Ordinal) : m == what);
        }

        private static readonly Show[] Shows =
        {
            new("dashes", 3600, 7, 17, -61, -51, true, new[] { "cos/DashAirBurst", "snd/StandardDash" }),
            new("fire arcs", 4300, 49, 64, -43, -30, false, new[] { "atk/ShootFireArc", "prj/FireArc", "cos/FireBurst", "cos/FireExplosion", "cos/SmokeEmitter", "cos/HitSparkEmitter", "cos/Flash.e*",
                "snd/FireArcStart", "snd/FireArcEnd", "snd/ImpactFire" }),
            new("signature", 5100, 74, 88, -27, -12, false, new[] { "cos/OverdriveEffects", "cos/SmokeEmitter", "snd/PlayerOverdriveActivate", "snd/FireBlastODStart", "snd/" + GoesOn }),
            new("card", 3050, 49, 51, -53, -50, true, new[] { "snd/CardSpawn" }),
        };

        private sealed record Seen(Rec R, Show Of, string What, double X, double Y);

        internal readonly Recording Host, Guest;
        /// <summary>What a show did on one screen and not on the other.</summary>
        internal readonly List<Mismatch> Wrong = new List<Mismatch>();
        /// <summary>For the report: what was judged by its own round.</summary>
        internal readonly List<string> Told = new List<string>();

        internal MuseumShows(Recording host, Recording guest)
        {
            (Host, Guest) = (host, guest);
            var (hostGone, guestGone) = (new HashSet<Rec>(), new HashSet<Rec>());
            foreach (var (from, to) in StaysApart(host, guest))
            {
                bool Alone(Seen s) => !Plays(host, s) && !Plays(guest, s);
                List<Seen> here = OfTheShows(host, from, to).FindAll(Alone), there = OfTheShows(guest, from, to).FindAll(Alone);
                Judge(here, there, from, to, "host", "guest");
                Judge(there, here, from, to, "guest", "host");
                HowMany(here, there);
                TakeOut(host, here, hostGone);
                TakeOut(guest, there, guestGone);
                Told.Add(FormattableString.Invariant($"The museum's shows, which each screen plays for itself from when it loaded the museum, by their own rounds from {Words.Sec(from - host.First)} to {Words.Sec(to - host.First)} (the two did not load it together): {here.Count} things on the host, {there.Count} on the guest"));
            }
            Host = Without(host, hostGone);
            Guest = Without(guest, guestGone);
        }

        // The stretches in which both were in the museum and had not come there together. A recording that begins in the museum does not say when that was: only that it was before.
        private static IEnumerable<(long From, long To)> StaysApart(Recording host, Recording guest)
        {
            foreach (var h in Stays(host))
                foreach (var g in Stays(guest))
                {
                    long from = Math.Max(h.From, g.From), to = Math.Min(h.To, g.To);
                    if (from >= to || !h.Loaded && !g.Loaded) continue;
                    if (h.Loaded && g.Loaded ? Math.Abs(h.From - g.From) > TogetherMs : true) yield return (from, to);
                }
        }

        private static IEnumerable<(long From, long To, bool Loaded)> Stays(Recording game)
        {
            var scenes = game.InOrder("scene");
            string before = "";
            for (int i = 0; i < scenes.Count; i++)
            {
                // The recorder names the scene twice as it begins.
                if (scenes[i].F[0] == Museum && before != Museum)
                    yield return (scenes[i].T, scenes.Find(s => s.T >= scenes[i].T && s.F[0] != Museum)?.T ?? game.Last, before != "");
                before = scenes[i].F[0];
            }
        }

        private static List<Seen> OfTheShows(Recording game, long from, long to)
        {
            var found = new List<Seen>();
            // "hid": one that the recorder left out beside another of its name.
            foreach (string kind in new[] { "atk", "prj", "cos", "hid", "snd" })
            {
                bool shot = kind is "atk" or "prj";
                foreach (var r in game.InOrder(kind))
                {
                    if (r.T < from || r.T >= to || shot && !(r.F[0] is "w" or "-")) continue; // a player's are of "w0", "w1" ...
                    string what = (kind == "hid" ? "cos" : kind) + "/" + r.F[shot ? 1 : 0];
                    double x = r.Num(shot ? 2 : 1), y = r.Num(shot ? 3 : 2);
                    if (Array.Find(Shows, s => s.Has(what, x, y)) is { } show) found.Add(new Seen(r, show, what, x, y));
                }
            }
            return found;
        }

        // A player's wizard dashes, strikes or is struck beside it: then it may be that wizard's.
        private static bool Plays(Recording game, Seen s)
        {
            foreach (var (slot, states) in game.ByKey("wst"))
                for (int i = 0; i < states.Count; i++)
                {
                    if (Array.IndexOf(OnlyWalks, states[i].F[0]) >= 0 || states[i].T > s.R.T + ActedMs || i + 1 < states.Count && states[i + 1].T < s.R.T - ActedMs) continue;
                    if (game.InOrder("wiz", slot).FindLast(w => w.T <= s.R.T + ActedMs) is { } at && Math.Abs(at.Num(0) - s.X) <= NearAPlayer && Math.Abs(at.Num(1) - s.Y) <= NearAPlayer) return true;
                }
            return false;
        }

        private static bool Alike(Seen a, Seen b) => a.What == b.What && a.Of == b.Of && (!a.Of.Places || Math.Abs(a.X - b.X) <= SamePlace && Math.Abs(a.Y - b.Y) <= SamePlace && SameWay(a.R, b.R));

        private static bool SameWay(Rec a, Rec b)
        {
            const int Turn = 4; // of "cos"
            if (a.Kind != "cos" || b.Kind != "cos" || a.F.Length <= Turn || b.F.Length <= Turn || a.F[Turn] == b.F[Turn]) return true;
            double off = Math.Abs(a.Num(Turn) - b.Num(Turn)) % 360;
            return Math.Min(off, 360 - off) <= SameTurn;
        }

        private void Judge(List<Seen> mine, List<Seen> other, long from, long to, string here, string there)
        {
            foreach (var all in mine.GroupBy(s => (s.Of, s.What)))
            {
                int round = all.Key.Of.RoundMs;
                var alone = all.Where(s => s.R.T >= from + BegunMs && (s.R.T + round <= to || s.R.T - round >= from + BegunMs) && !other.Exists(o => Math.Abs(o.R.T - s.R.T) <= round && Alike(s, o))).OrderBy(s => s.R.T).ToList();
                if (alone.Count == 0) continue;
                var first = alone[0];
                Tell(first, FormattableString.Invariant($"{Named(first.What)} at ({first.X:0.00}, {first.Y:0.00}), of the museum's show \"{first.Of.Name}\", was on the {here} and on the {there} not within a round of {Words.Sec(round)}: {alone.Count} of {all.Count()} had none"));
            }
        }

        private void HowMany(List<Seen> here, List<Seen> there)
        {
            foreach (var its in here.Concat(there).GroupBy(s => (s.Of, s.What)))
            {
                if (Array.Exists(NotCounted, n => its.Key.What.StartsWith(n, StringComparison.Ordinal))) continue;
                List<Seen> Of(List<Seen> all) => all.FindAll(s => s.Of == its.Key.Of && s.What == its.Key.What);
                var (a, b) = (Of(here), Of(there));
                int Round(List<Seen> all) => all.Select(s => all.Count(o => o.R.T >= s.R.T && o.R.T < s.R.T + its.Key.Of.RoundMs)).DefaultIfEmpty(0).Max();
                // One screen can be a round ahead, and how many arcs strike a dummy is dice. The calmer screen says how many a round has: on the other one that is what is in question.
                int more = Math.Abs(a.Count - b.Count), round = a.Count < b.Count ? Round(a) : Round(b);
                if (round > 0 && more > round && more > MorePart * Math.Max(a.Count, b.Count))
                    Tell(its.OrderBy(s => s.R.T).First(), $"{Named(its.Key.What)}, of the museum's show \"{its.Key.Of.Name}\": {a.Count} on the host, {b.Count} on the guest, and a round has {round}");
            }
        }

        private void Tell(Seen first, string text) => Wrong.Add(new Mismatch { T = first.R.T, Kind = first.What[..3], Text = text });

        private static string Named(string what) => (what[..3] switch { "cos" => "effect ", "snd" => "sound ", "prj" => "projectile ", _ => "attack " }) + what[4..];

        // With each what is written down of it later under its number. Numbers of attacks, shots and effects are each counted for themselves, and none comes twice before its end.
        private static void TakeOut(Recording game, List<Seen> its, HashSet<Rec> gone)
        {
            foreach (var s in its)
            {
                gone.Add(s.R);
                if (s.R.Kind is not ("atk" or "prj" or "cos")) continue;
                string number = s.R.Kind[..1] + s.R.Key;
                var end = game.InOrder("went", number).Find(r => r.T >= s.R.T);
                if (end != null) gone.Add(end);
                foreach (string kind in new[] { "turn", "way", "bend", "again" })
                    foreach (var r in game.InOrder(kind, number))
                        if (r.T >= s.R.T && (end == null || r.T <= end.T)) gone.Add(r);
            }
        }

        private static Recording Without(Recording game, HashSet<Rec> gone)
        {
            if (gone.Count == 0) return game;
            var left = new Recording { Name = game.Name, Role = game.Role, Slot = game.Slot, Protocol = game.Protocol, First = game.First, Last = game.Last, Complete = game.Complete };
            foreach (var r in game.Records)
                if (!gone.Contains(r)) left.Records.Add(new Rec { T = r.T, Index = left.Records.Count, Kind = r.Kind, Key = r.Key, F = r.F });
            return left;
        }
    }
}
