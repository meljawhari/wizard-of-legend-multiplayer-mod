using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // The sides of a thing that the rule of its kind does not look at (coverage/aspects.tsv has every kind and side). Those that no run has shown yet, and
    // those where some difference is usual, are counted and told in a warning. Judged are "lit", how many effects and sounds there were, and how long a big text stood.
    internal sealed partial class Comparer
    {
        private const int LoudField = 6, HighField = 7;
        private const double LoudPart = 0.25, HighPart = 0.35; // the game rolls most sounds from 0.9 to 1.1, some from 0.8 to 1.2

        // An effect that goes on until somebody ends it: one that stays on one screen, or never was there, or two flames where the other has one.
        private void EffectsThatGoOn(Rule rule)
        {
            if (_host.Of("lit").Count == 0 || _guest.Of("lit").Count == 0) return;
            foreach (var (name, hostAll, guestAll) in Groups("lit"))
            {
                var (host, guest) = (RolledHere(rule, name, Numbers(hostAll), _host), RolledHere(rule, name, Numbers(guestAll), _guest));
                WithoutAfterDialogue(rule, name, host, guest);
                bool told = false;
                Apart("lit", rule, host, guest, (h, g) => (h ?? "0") == (g ?? "0"), (from, h, g) => (h ?? "0") != "0" && (g ?? "0") != "0"
                    ? $"effect {name} went on {h} times on the host and {g} times on the guest for longer than {Words.Sec(rule.WithinMs)}" : (g ?? "0") != "0"
                    ? $"effect {name} went on on the guest for longer than {Words.Sec(rule.WithinMs)}, on the host none did"
                    : $"effect {name} went on on the host for longer than {Words.Sec(rule.WithinMs)}, on the guest none did",
                    (from, to) => By((name, from), ShortOnesSeenAtOtherMoments(name, from, to, rule.WithinMs)),
                    (t, what) => { told = true; Report("lit", t, what); });
                if (!told) OnWhomTheyGoOn(rule, name, hostAll, guestAll);
            }
        }

        // There is a record too where only the bodies changed (LitEffects.cs). How many there are goes by the others alone.
        private static List<Rec> Numbers(List<Rec> all) => all.Where((r, i) => i == 0 || r.F[0] != all[i - 1].F[0]).ToList();

        // As many on each screen, but on whom? Of two flames the one goes out on the host and the other on the guest. The recorder writes the wizard or enemy that each hangs on, "?" for one on
        // nobody (LitEffects.cs). Each body is judged by itself: in a full room the others come and go every second, and each screen looks at a moment of its own, so that all of them together are
        // never alike for long, and an aura that went on for ten seconds on another enemy than on the host was not told.
        private void OnWhomTheyGoOn(Rule rule, string name, List<Rec> host, List<Rec> guest)
        {
            if (host.Concat(guest).Any(r => r.F[0] != "0" && r.F.Length < 2)) return; // a recording from before package RECORDWHOSE
            var screens = new[] { (Name: "host", All: host, On: ByBody(host)), (Name: "guest", All: guest, On: ByBody(guest)) };
            foreach (string body in screens[0].On.Keys.Union(screens[1].On.Keys).ToList())
                foreach (var (more, less) in new[] { (screens[0], screens[1]), (screens[1], screens[0]) })
                {
                    var (there, here) = (more.On.GetValueOrDefault(body) ?? new List<Rec>(), less.On.GetValueOrDefault(body) ?? new List<Rec>());
                    // An effect that a message plays at a place hangs on nobody there. So nothing is told if the other screen had as many of those at every look since.
                    bool MayBeOneOnNobody(long from, long to) => less.All.Select(r => r.T).Where(t => t > from + LookMs && t <= to).Append(from + LookMs).All(t =>
                        less.All.LastOrDefault(r => r.T <= t) is Rec look && Bodies(look).Count(b => b == Nobody) >= Many(StateAt(there, t)) - Many(StateAt(here, t)));
                    Apart("lit", rule, there, here, (m, l) => Many(m) <= Many(l), (from, m, l) => Many(l) == 0
                        ? $"effect {name} went on on the {more.Name} on {Entity(body, from)} for longer than {Words.Sec(rule.WithinMs)}, on the {less.Name} it did not"
                        : $"effect {name} went on {m} times on the {more.Name} on {Entity(body, from)} for longer than {Words.Sec(rule.WithinMs)}, on the {less.Name} {l} times",
                        (from, to) => By((name, from), ShortOnesSeenAtOtherMoments(name, from, to, rule.WithinMs)) || By((name, body, from), MayBeOneOnNobody(from, to)));
                }

            static int Many(string? times) => int.Parse(times ?? "0", CultureInfo.InvariantCulture);
            // None is on: the recorder writes "-" for an empty field, and that is no body. A short drill that only the host's looks met left a "-" on its side alone for 31 s
            // (attack-meets-2 2026-12-31_13-57-59, 101.3 s).
            static string[] Bodies(Rec look) => look.F.Length < 2 || look.F[0] == "0" ? Array.Empty<string>() : look.F[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // For each body how many hang on it, where that changes.
            static Dictionary<string, List<Rec>> ByBody(List<Rec> all)
            {
                var (found, before) = (new Dictionary<string, List<Rec>>(), new Dictionary<string, int>());
                foreach (var look in all)
                {
                    var now = Bodies(look).Where(b => b != Nobody).GroupBy(b => b).ToDictionary(g => g.Key, g => g.Count());
                    foreach (string body in now.Keys.Union(before.Keys).Where(b => now.GetValueOrDefault(b) != before.GetValueOrDefault(b)))
                    {
                        if (!found.TryGetValue(body, out var its)) found[body] = its = new List<Rec>();
                        its.Add(new Rec { T = look.T, Index = look.Index, Kind = look.Kind, Key = look.Key, F = new[] { now.GetValueOrDefault(body).ToString(CultureInfo.InvariantCulture) } });
                    }
                    before = now;
                }
                return found;
            }
        }

        private const string Nobody = "?";
        private const int LookMs = 1100; // the recorder looks once a second, each screen at a moment of its own

        // The crowd of the ending hums, claps and laughs as each screen rolls it (EmoteRandomizer), and who hums has notes over it for a second. By chance there were some at each look for five
        // seconds on one screen and never on the other (host-leaves-credits 2026-12-29_14-32-21, 35.1 s). The notes of the broom, the jukebox and of ghosts that dance are in other scenes.
        private static List<Rec> RolledHere(Rule rule, string name, List<Rec> all, Recording game) =>
            all.FindAll(r => r.F[0] == "0" || !rule.Rolled.Contains($"{SceneAt(game, r.T)}/{name}"));

        // The recorder counts what is on once a second, each screen at a moment of its own. Notes that last about a second come and go in between: every one of the crowd in the tutorial's wake-up
        // room began at the same place and moment on all three screens, and yet two of them never had the same number at once for 5 s (tutorial-path-3p 2026-12-29_16-18-09, 84.3 s).
        // So: each of the name that began on one screen began on the other, and none is left over on either: at one look, then or soon after, there were no more than had only just begun.
        // One that the recorder left out (kind "hid") began all the same, and of two at one spot within a moment it writes the second not at all: two minions shot fireballs side by side, whose smoke lasts
        // for a quarter of a second, 66 ms apart on the host and in one picture on the guest. All 36 balls were there on both screens (spells-fire 2026-12-31_02-10-42, 39.0 s).
        // In a step that holds the states of enemies back on the guest it begins as much later there (AsLongAfterAHeldBeginning), and a shot that ended too soon here never lit the one that its
        // partner did (ItsShotWasOverByThen).
        private bool ShortOnesSeenAtOtherMoments(string name, long from, long to, int withinMs)
        {
            const int Least = 3, BeforeMs = 1000, TogetherMs = 250, JustMs = 650, LeftOutMs = 100; // SyncRecorder.SameEffectInterval
            const double SamePlace = 0.5;
            List<Rec> Begun(Recording game, long a, long b) => Between(game.InOrder("cos"), a, b).Concat(Between(game.InOrder("hid"), a, b))
                .Where(c => c.F[0] == name && c.F.Length > 2).OrderBy(c => c.T).ToList();
            bool Beside(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2)) <= SamePlace;
            bool AllIn(Recording one, Recording other)
            {
                var there = Begun(other, from - BeforeMs - LongestHeldMs, to + LongestHeldMs);
                var here = Begun(one, from - BeforeMs, to);
                Rec? partnered = null; // the last one that had a partner of its own
                return here.Count >= Least && here.All(h =>
                {
                    int i = there.FindIndex(o => Math.Abs(o.T - h.T) <= TogetherMs && Beside(o, h));
                    if (i < 0) i = there.FindIndex(o => Beside(o, h) && (one == _host ? AsLongAfterAHeldBeginning(h.T, o.T) : AsLongAfterAHeldBeginning(o.T, h.T)));
                    if (i < 0) return partnered != null && h.T - partnered.T <= LeftOutMs && Beside(partnered, h) || ItsShotWasOverByThen(one, other, h, TogetherMs);
                    there.RemoveAt(i);
                    partnered = h;
                    return true;
                });
            }
            // A screen whose looks all fell between them writes nothing at all: that it saw none is a look too. Both wizards cast a field a second, 16 ms apart; the host's looks came between the
            // casts and the guest's just after one, eight times (swing-turn 2026-12-31_09-42-46, 134.4 s).
            bool SawNone(Recording game) => (game.InOrder("lit", name).FindLast(l => l.T <= from) is not { } last || last.F[0] == "0")
                && Between(game.InOrder("lit", name), from, to + withinMs).All(l => l.F[0] == "0");
            bool NoneLeftOver(Recording game) => SawNone(game) || Between(game.InOrder("lit", name), from, to + withinMs).Any(l => l.Num(0) <= Begun(game, l.T - JustMs, l.T).Count);
            return AllIn(_host, _guest) && AllIn(_guest, _host) && NoneLeftOver(_host) && NoneLeftOver(_guest);
        }

        private const int LongestHeldMs = 500; // the steps hold a state back for 0.2 s, and the line adds its own

        // A step of attack-meets lets each state of an enemy begin 0.2 s later on the guest and names it there (kind "held"). What the enemy does in it comes that much later, 245 to 267 ms with the
        // line: the glow of each laser orb and of each of the last boss's erasers (attack-meets-4 2027-01-01_17-16-21, 185.4 s). Only if both began as long after that very state.
        private bool AsLongAfterAHeldBeginning(long host, long guest)
        {
            const int FramesMs = 40, StateMs = 1500; // he sends the erasers out 0.5 s after his state began, and they glow 0.15 s later
            if (guest <= host || guest - host > LongestHeldMs) return false;
            return Between(_guest.InOrder("held"), guest - StateMs - LongestHeldMs, guest).Any(held =>
                _guest.InOrder("est", held.Key).Find(s => s.T >= held.T) is { } here && here.F[0] == held.F[0] && here.T - held.T <= LongestHeldMs && here.T <= guest + FramesMs
                && _host.InOrder("est", held.Key).FindLast(s => s.T <= held.T) is { } there && there.F[0] == held.F[0]
                && here.T - there.T <= LongestHeldMs && host - there.T is >= -FramesMs and <= StateMs && Math.Abs(guest - here.T - (host - there.T)) <= FramesMs);
        }

        // An eraser lights its glow once, 0.15 s after it set off, and a touch before that takes it back with the glow unlit (ChaosEraser.FixedUpdate). The guest's boss was held back, so its
        // second eraser was in a wizard after 0.07 s and the host's after 0.24 s: a glow on the host only (the same run, 186.2 s). Only for what lies on the way of a strike whose partner
        // set off from the same place, as it should, and was gone younger than this one was then.
        private bool ItsShotWasOverByThen(Recording one, Recording other, Rec glow, int togetherMs)
        {
            const int FlightMs = 1000;
            const double SameStart = 0.5;
            static (double, double) At(Rec r, int place) => (r.Num(place), r.Num(place + 1));
            bool AtOnceOrHeld(Rec a, Rec b) => Math.Abs(a.T - b.T) <= togetherMs || (one == _host ? AsLongAfterAHeldBeginning(a.T, b.T) : AsLongAfterAHeldBeginning(b.T, a.T));
            return Between(one.InOrder("atk"), glow.T - FlightMs, glow.T).Any(its => its.F.Length > 3
                && EndOf(one, its) is { } end && end.T >= glow.T && OnTheWay(At(its, 2), At(glow, 1), At(end, 0))
                && Between(other.InOrder("atk"), its.T - LongestHeldMs, its.T + LongestHeldMs).Any(o => o.F.Length > 3 && o.F[1] == its.F[1]
                    && Math.Abs(o.Num(2) - its.Num(2)) <= SameStart && Math.Abs(o.Num(3) - its.Num(3)) <= SameStart && AtOnceOrHeld(its, o)
                    && EndOf(other, o) is { } over && over.T - o.T < glow.T - its.T));
        }

        // What comes once a dialogue has been read (rule "cos", afterDialogue) goes on later on the screen that reads for longer. That it comes there "cos" judges, and here for how long it
        // goes on: the sparkle of the winner's relic,
        // which the last boss holds up after its speech (SpawnBosses), began on the host, and the guest read on (host-leaves-ending 2026-12-29_14-33-10, 41.3 s; altar-while-reading 14-59-03, 29.9 s).
        private void WithoutAfterDialogue(Rule rule, string name, List<Rec> host, List<Rec> guest)
        {
            var places = _rules["cos"].AfterDialogue;
            if (!places.Any(p => p.Contains($"/{name}@"))) return;
            bool IsOne(Recording game, Rec lit) => lit.F[0] != "0" && Between(game.InOrder("cos"), lit.T - LookMs, lit.T)
                .Any(c => c.F[0] == name && places.Contains($"{SceneAt(game, c.T)}/{name}@{c.F[1]},{c.F[2]}"));
            foreach (var (first, other, reader, firstGame) in new[] { (host, guest, _guest, _host), (guest, host, _host, _guest) })
                foreach (var one in first.Where(r => IsOne(firstGame, r)).ToList())
                {
                    if (firstGame == _guest && HadItBefore(one) is Rec theirs)
                    {
                        Lengths(one, Ended(first, one), Ended(_host.InOrder("lit", name), theirs));
                        first.Remove(one);
                        continue;
                    }
                    if (!ReadingUntil(reader, one.T, out long read)) continue;
                    var later = other.Find(r => r.T >= one.T && r.T <= (read > Time.End ? Time.End : read + _rules["cos"].WithinMs + LookMs) && IsOne(reader, r));
                    if (later != null) Lengths(one, Ended(first, one), Ended(other, later));
                    first.Remove(one);
                    if (later != null) other.Remove(later);
                }

            // Who comes back sees the speech from its beginning, and the relic after it: the host's had been there half a minute before that guest was in the scene
            // (drop-ending 2026-12-29_15-43-51, 76.0 s).
            Rec? HadItBefore(Rec one) => _guest.Of("scene").LastOrDefault(s => s.T <= one.T) is Rec came
                ? _host.InOrder("lit", name).Find(h => h.T < came.T && IsOne(_host, h) && !_host.Of("scene").Any(s => s.T > h.T && s.T <= came.T)) : null;
            void Lengths(Rec one, long? there, long? here)
            {
                if (there is long a && here is long b && Math.Abs(a - b) > rule.WithinMs)
                    Report("lit", one.T, $"effect {name}, after a dialogue, went on for {Words.Sec((int)a)} on one screen and {Words.Sec((int)b)} on the other");
            }
            static long? Ended(List<Rec> all, Rec began) => all.Find(r => r.T > began.T && r.F[0] == "0")?.T - began.T;
        }

        // The first of the other screen that begins with it, at its place.
        private Rec? Beside(List<Rec> there, Rec r, int place, double distance) => Between(there, r.T - OneMomentMs, r.T + OneMomentMs)
            .Where(x => Math.Abs(x.Num(place) - r.Num(place)) <= distance && Math.Abs(x.Num(place + 1) - r.Num(place + 1)) <= distance).OrderBy(x => Math.Abs(x.T - r.T)).FirstOrDefault();

        // How long a shot, a helper or a warning was there, and where it ended (record "went", on the host since package ASPECTS).
        private void HowTheyLasted()
        {
            HowLongTextsStood();
            ThingsThatLasted();
        }

        // A big text across the screen that goes sooner on one screen is read by one player only.
        private void HowLongTextsStood()
        {
            const int TextMs = 1000;
            const double TextPart = 0.25;
            foreach (var (name, host, guest) in Groups("cos", r => r.F[0]))
                foreach (var h in host)
                {
                    if (EndOf(_host, h) is not { } there || Beside(guest, h, 1, _rules["cos"].Distance) is not { } g || EndOf(_guest, g) is not { } here) continue;
                    // A pause or a load on the way ends it at another time on each screen.
                    if (!Time.Steady(h.T, OneMomentMs) || !Time.Steady(there.T, OneMomentMs) || !Time.Steady(here.T, OneMomentMs)) continue;
                    long a = there.T - h.T, b = here.T - g.T;
                    if (Math.Abs(a - b) > Math.Max(TextMs, TextPart * Math.Max(a, b)))
                        Report("cos", h.T, $"text {name} stood {Words.Sec((int)a)} on the host and {Words.Sec((int)b)} on the guest");
                }
        }

        private static Rec? EndOf(Recording game, Rec began) => game.InOrder("went", began.Kind == "min" ? "m" + began.F[0] + "." + began.Key : began.Kind[..1] + began.Key).Find(w => w.T >= began.T);

        // Many strikes of one name in quick succession: the nth is where the host's nth is. Each for itself finds one that is near: the last of a super lancer's
        // 15 thrusts in 0.7 s came down up to 2 units beside the host's in most runs of a whole day, and nothing was said.
        private void SeriesInOrder()
        {
            // More than that are several streams side by side (75 and up: the lightning boss's drums, the air boss's arrows), whose order says nothing.
            const int Fewest = 5, Most = 30, QuickMs = 200;
            var found = new Differences();
            var rule = _rules["atk"];
            foreach (var (name, host, guest) in Groups("atk", r => (r.F[0].StartsWith("w", StringComparison.Ordinal) ? "w " : "") + r.F[1]))
            {
                var there = Series(guest);
                foreach (var h in Series(host))
                {
                    if (NearChange(h[0].T) || !Time.Steady(h[0].T, rule.WithinMs)) continue;
                    // One that a blow cut short, or two at once of which one screen lacks some, say nothing about the places.
                    var near = there.Where(g => g.Count == h.Count && Math.Abs(g[0].T - h[0].T) <= rule.WithinMs).ToList();
                    if (near.Count != 1) continue;
                    found.Pairs++;
                    double apart = Enumerable.Range(0, h.Count).Max(i => Apart(h[i], near[0][i]));
                    if (apart > rule.Distance) found.Add(name, string.Format(CultureInfo.InvariantCulture, "{0} strikes, one {1:0.0} units apart, from {2}", h.Count, apart, Clock(h[0].T)));
                }
            }
            Tell(found, "quick series of strikes some had one elsewhere than the host's of the same number");

            static List<List<Rec>> Series(List<Rec> all)
            {
                var series = new List<List<Rec>>();
                foreach (var r in all)
                {
                    if (series.Count == 0 || r.T - series[^1][^1].T > QuickMs || r.F[0] != series[^1][^1].F[0]) series.Add(new List<Rec>());
                    series[^1].Add(r);
                }
                return series.Where(s => s.Count >= Fewest && s.Count <= Most).ToList();
            }
        }

        // How loud and how high it was asked for, of one that is surely the same: the only one of its name in that moment, on both screens. The game rolls the pitch, most from 0.9 to 1.1 and
        // some from 0.8 to 1.2 (WoodBreak, Shatter, RockExplode: 0.80 to 1.20 in 60 runs of 2026-12-31).
        private void HowTheySounded()
        {
            foreach (var (name, host, guest) in Groups("snd", r => r.F[0]))
                foreach (var h in host.Where(h => h.F.Length > HighField && h.F[4] != "1" && Time.Steady(h.T, OneMomentMs)))
                {
                    var there = Between(guest, h.T - NoOtherMs, h.T + NoOtherMs);
                    if (there.Count() != 1 || Between(host, h.T - NoOtherMs, h.T + NoOtherMs).Count() != 1) continue;
                    var g = there.First();
                    if (g.F.Length <= HighField) continue;
                    Look(LoudField, "loudness", LoudPart);
                    Look(HighField, "pitch", HighPart);

                    void Look(int field, string what, double part)
                    {
                        if (h.F[field] == g.F[field] || h.F[field] == "-" || g.F[field] == "-") return;
                        double a = h.Num(field), b = g.Num(field);
                        if (a >= 0 && b >= 0 && Math.Abs(a - b) <= part * Math.Max(a, b)) return;
                        if (By(h, IsTheSoundOfTheOneBefore(h, g, host)) || By(h, name == "CrowdCheer", "LoudAsTheOwnPictureStands")) return; // EndingRoomEventHandler: by the height of each screen's own camera
                        Report("snd", h.T, $"sound {name} had the {what} {h.F[field]} on the host and {g.F[field]} on the guest");
                    }
                }
        }

        // As IsOfTheOneBefore of the effects: another one of the host's is nearer in time to the guest's only one, so that is its partner. A sound says too little of its place to go by that.
        private static bool IsTheSoundOfTheOneBefore(Rec h, Rec g, List<Rec> host) =>
            Between(host, g.T - NoOtherMs, g.T + NoOtherMs).Any(o => o != h && Math.Abs(o.T - g.T) < Math.Abs(h.T - g.T));

        // One effect or sound on the guest is enough for all of the host's within two seconds, so a guest that shows one five times over, or one of five, is found here.
        // What counts is a moment that a player notices: several of a name at one place within a tenth of a second are one. An enemy that is struck three
        // times in one frame cries out three times on the host and once on the guest, and in 22,766 cries of 38 runs only 38 had none on the guest.
        // Three counts have to agree, for each errs in its own way: all of them, the moments, and the moments that have none beside them on the other screen.
        // A blow every 0.1 s falls together or apart by a frame: the host's cries came 101 to 116 ms one after the other and were many moments, the guest's of the
        // same blows 99 and 100 ms and were one (spells-lightning 2026-12-29_18-37-24: 1459 and 1100 moments; with 80 ms 1978 and 1908, with 130 ms 986 and 963).
        // So what counts is asked twice, with two lengths of a moment, and both have to say it.
        private static readonly int[] MomentsMs = { 50, 100 };
        private const int PartnerMs = 1000, LeastMore = 6, FrameOrTwoMs = 50;
        private const double PartMore = 0.25, PartnerUnits = 3;

        private void HowMany(string kind)
        {
            if (_host.Of(kind).Count == 0 || _guest.Of(kind).Count == 0) return; // recorded before there was that kind
            var rule = _rules[kind];
            var open = new List<string>();
            var cutShort = kind == "snd" ? _host.InOrder("est").Concat(_guest.InOrder("est")).Where(d => d.F[0] == "Dead" && BeganJustBefore(d)).Select(d => d.T).ToList() : new List<long>();
            foreach (var (name, hosts, guests) in Groups(kind, r => kind == "snd" ? Recording.SoundFamily(r.F[0]) : r.F[0]))
            {
                if (rule.Ignore.Contains(name) || rule.OnlyWarn.Contains(name)) continue;
                List<Rec> here = Asked(_host, WithTheLeftOut(_host, hosts)), there = Asked(_guest, WithTheLeftOut(_guest, guests));
                if (name == EraserCrackle || name == EraserBurst)
                {
                    var mute = MuteErasers(_host).Concat(MuteErasers(_guest)).ToList();
                    here.RemoveAll(r => By(r, OfMuteErasers(r, mute)));
                    there.RemoveAll(r => By(r, OfMuteErasers(r, mute)));
                }
                if (name == HeldLightning && kind == "snd")
                {
                    var slowed = SlowedArms();
                    here.RemoveAll(r => By(r, BeforeTheSlowedArmWasUp(r, slowed)));
                }
                if (kind == "snd" && name == SpinOfAFireBoomerang)
                {
                    var held = ThrowsThatWereHeldBack();
                    here.RemoveAll(r => By(r, AfterTheHeldOneHadNoTime(r, held)));
                }
                if (kind == "snd" && name.StartsWith("Impact", StringComparison.Ordinal))
                {
                    var volleys = VolleysHeldUpByTheTest(name);
                    here.RemoveAll(r => By(r, OfAVolleyHeldUpByTheTest(r, volleys)));
                    there.RemoveAll(r => By(r, OfAVolleyHeldUpByTheTest(r, volleys)));
                }
                if (kind == "cos") here.RemoveAll(r => !guests.Exists(g => Near(g, r, PartnerUnits) && Math.Abs(g.T - r.T) <= PartnerMs) && OfAFrame(r));
                there.RemoveAll(OfAStrokeTheLateWordEnded);
                if (Math.Abs(here.Count - there.Count) < LeastMore) continue;
                // A sound of a state that was over before the next message is excused one by one (Sounds.cs), so it is no missing one here either. A super rogue called two rogues above a pit, three
                // times: each hid for 5 ms and fell, and guests heard of the fall alone (last-shots-1 at 120 pictures a second, 2026-12-31_16-08-43, 298.2 s: 9 and 3). Only one with none beside it.
                if (kind == "snd" && here.Count > there.Count)
                {
                    here.RemoveAll(r => !guests.Exists(g => Near(g, r, PartnerUnits) && Math.Abs(g.T - r.T) <= PartnerMs) && By(r, OfAStateTooShort(r, rule.WithinMs)));
                    if (Math.Abs(here.Count - there.Count) < LeastMore) continue;
                }
                // A puff that flies up with a shot stays when that is taken back, which each of them is excused for. In one match a player's screen threw four rings of ice that a blow had
                // stopped on the host, three puffs each, and the count called them twelve too many (versus-match-chaos 2027-01-01_06-12-12, 45.9 s). Only those with none beside them.
                if (kind == "cos" && there.Count > here.Count)
                {
                    there.RemoveAll(r => !hosts.Exists(h => Near(h, r, PartnerUnits) && Math.Abs(h.T - r.T) <= PartnerMs) && OfAStoppedCast(r));
                    if (Math.Abs(here.Count - there.Count) < LeastMore) continue;
                }
                if (kind == "snd" && there.Count > here.Count)
                {
                    there.RemoveAll(r => !hosts.Exists(h => Near(h, r, PartnerUnits) && Math.Abs(h.T - r.T) <= PartnerMs) && By(r, SoundOfACastThatTheTestHadRefused(r)));
                    if (Math.Abs(here.Count - there.Count) < LeastMore) continue;
                }
                bool onHost = here.Count > there.Count;
                List<Rec> more = new(), less = new(), alone = new();
                if (!Array.TrueForAll(MomentsMs, ms => TooMany(ms, false)) || MomentsMs.Count(ms => TooMany(ms, true)) < MomentsMs.Length) continue; // the second time without what the step says
                string text = $"{(kind == "cos" ? "effect" : "sound")} {name}: {(onHost ? more : less).Count} times on the host, {(onHost ? less : more).Count} on the guest; {alone.Count} of the {(onHost ? "host" : "guest")}'s had none beside them, the first at {Clock(alone[0].T)}";
                if (ThingsAreSetApart() || rule.OpenCounts.Contains(name.Split('.')[0])) open.Add(text);
                else Report(kind, alone[0].T, text);

                bool TooMany(int momentMs, bool asTheStepSays)
                {
                    more = Moments(onHost ? here : there, momentMs);
                    less = Moments(onHost ? there : here, momentMs);
                    alone = Alone(more, Moments(AllOf(onHost ? WithTheLeftOut(_guest, guests) : WithTheLeftOut(_host, hosts)), momentMs)); // also those at the edge of a stage that is loading
                    alone.RemoveAll(r => By(r, BeganAtALie(r))); // a way half as long has fewer pieces, each with its sound
                    if (!asTheStepSays) return Beyond(0);
                    return Beyond(alone.RemoveAll(r => By(r, SaidByTheStep(kind, name, r, onHost, momentMs == MomentsMs[^1])) || By(r, FellTogetherThere(kind, r, onHost, momentMs))));

                    bool Beyond(int said) => Math.Min(Math.Min(Math.Abs(here.Count - there.Count), more.Count - less.Count) - said, alone.Count) >= Math.Max(LeastMore, PartMore * (more.Count - said));
                }
            }
            if (open.Count > 0) Warnings.Add("one screen had more of (not judged): " + string.Join("; ", open.Take(8)) + (open.Count > 8 ? $"; {open.Count - 8} more" : ""));

            // One that the recorder left out as a repeat (kind "hid") was seen all the same.
            List<Rec> WithTheLeftOut(Recording from, List<Rec> all) =>
                kind != "cos" || all.Count == 0 ? all : all.Concat(from.InOrder("hid").Where(r => r.F[0] == all[0].F[0])).OrderBy(r => r.T).ToList();

            // A sound that goes on is recorded once a second (SoundsThatStay judges it).
            List<Rec> AllOf(List<Rec> all) => all.FindAll(r => !(kind == "snd" && r.F[4] == "1"));
            // Each screen is cut off at a loading stage by its own times: of a row of blows the guest's last ones counted and the host's, 0.15 s before them, did not, stage after
            // stage (hit-count 2026-12-28_21-51-09: 64 on both screens, 36 and 49 of them asked). So a partner is looked for among all of the other screen's.
            List<Rec> Asked(Recording from, List<Rec> all) => AllOf(all).FindAll(r => Time.Steady(r.T, rule.WithinMs) && !OfADecoration(rule, from, NameOf(r), r));
            string NameOf(Rec r) => kind == "snd" ? Recording.SoundFamily(r.F[0]) : r.F[0];
            bool HasPlace(Rec r) => kind != "snd" || r.F[3] == "1";
            bool Near(Rec a, Rec b, double units) => !HasPlace(a) || !HasPlace(b) || Math.Abs(a.Num(1) - b.Num(1)) <= units && Math.Abs(a.Num(2) - b.Num(2)) <= units;

            List<Rec> Moments(List<Rec> all, int momentMs)
            {
                var moments = new List<(Rec First, Rec Last)>();
                foreach (var r in all)
                {
                    int i = moments.FindLastIndex(m => Near(m.First, r, rule.Distance) && r.T - m.Last.T <= momentMs);
                    if (i < 0) moments.Add((r, r));
                    else moments[i] = (moments[i].First, r);
                }
                return moments.ConvertAll(m => m.First);
            }

            // Tests clear a room by killing whatever comes into it: an orb began to load its laser on the host and was dead in the next frame. The guest never has that
            // state (rooms-lightning-2 2026-12-28_15-05-25, 27.4 s).
            bool BeganJustBefore(Rec dead) => new[] { _host, _guest }.Any(from => from.InOrder("est", dead.Key).Exists(b => b.F[0] != "Dead" && b.T <= dead.T && dead.T - b.T <= FrameOrTwoMs));

            List<Rec> Alone(List<Rec> of, List<Rec> others)
            {
                var free = new List<Rec>(others);
                return of.FindAll(r =>
                {
                    if (cutShort.Exists(t => t >= r.T && t - r.T <= FrameOrTwoMs)) return false;
                    var partner = free.Where(o => Math.Abs(o.T - r.T) <= PartnerMs && Near(o, r, PartnerUnits)).OrderBy(o => Math.Abs(o.T - r.T)).FirstOrDefault();
                    if (partner != null) free.Remove(partner);
                    return partner == null;
                });
            }
        }

        // The game plays no clip again within 0.05 s of its last beginning (SoundManager.PlayAudio), whoever makes it. Two wizards dashed 273 ms apart on the host and 48 ms on the guest: each gust is on
        // both screens, and the second made no sound there (feel-100 2026-12-31_04-41-14, feel-200 05-01-26: 60 and 30 times). Of an effect both are shown, and counted as one moment here (WindTrail). So one may
        // be missing if it came with an attack that the other screen has too, and there within that moment of another one of the kind that did sound or show. Later than the silence it needs its own.
        // An attack names itself when it can strike ("atk"), and only the first dashes of a kind did: 24 of 60 had a state alone (feel-100 05-05-33). So the states of the wizards ("wst") are asked too.
        // A shot sounds at its end too ("went"): four wizards shot arcs of fire at one enemy, 48 on every screen, and 13 of their ends sounded on the host, 20 and 24 on two guests (own-hud-4p at 120
        // pictures a second 2026-12-31_17-13-11, 16.2 s).
        private bool FellTogetherThere(string kind, Rec one, bool onHost, int momentMs)
        {
            const int SilentMs = 60; // the game's 50 ms go by its own clock, that of the recording is up to a frame's work off
            var (here, there) = onHost ? (_host, _guest) : (_guest, _host);
            return new[] { "atk", "wst", "went" }.Any(by =>
            {
                var did = here.OfItsFrame(here.InOrder(by), one.T).Select(r => Deed(here, r)).Where(d => d is { } a && Apart(one, a) <= PartnerUnits).OrderBy(d => Math.Abs(d!.Value.T - one.T)).FirstOrDefault();
                if (did is not { } deed) return false;
                var same = Deeds(by, deed.T - PartnerMs, deed.T + PartnerMs).Where(d => d.Who == deed.Who && d.What == deed.What && Math.Abs(d.X - deed.X) <= PartnerUnits && Math.Abs(d.Y - deed.Y) <= PartnerUnits)
                    .OrderBy(d => Math.Abs(d.T - deed.T)).Take(1).ToList();
                return same.Count == 1 && Deeds(by, same[0].T - momentMs, same[0].T + momentMs).Any(other => other.What == deed.What && other.Who != deed.Who
                    && Has(other) && (Math.Abs(other.T - same[0].T) <= SilentMs || Has(same[0])));
            });

            IEnumerable<(long T, string Who, string What, double X, double Y)> Deeds(string by, long from, long to) => Between(there.InOrder(by), from, to).Select(r => Deed(there, r)).Where(d => d != null).Select(d => d!.Value);
            bool Has((long T, string Who, string What, double X, double Y) with) => new[] { kind, "hid" }.Any(k => (k == kind || kind == "cos") && there.OfItsFrame(there.InOrder(k), with.T).Any(r => r.F[0] == one.F[0] && Apart(r, with) <= PartnerUnits));

            static (long T, string Who, string What, double X, double Y)? Deed(Recording game, Rec r)
            {
                if (r.Kind == "went")
                    return r.Key.StartsWith("p", StringComparison.Ordinal) && r.F.Length > 1 && game.InOrder("prj", r.Key[1..]).FindLast(p => p.T <= r.T) is { } shot && shot.F.Length > 1
                        ? (r.T, shot.F[0], shot.F[1], r.Num(0), r.Num(1)) : null;
                if (r.Kind == "atk") return r.F.Length > 3 ? (r.T, r.F[0], r.F[1], r.Num(2), r.Num(3)) : null;
                return r.F.Length > 1 && r.F[1] is not ("" or "-") && PlaceAt(game.InOrder("wiz", r.Key), r.T) is var (x, y) ? (r.T, "w" + r.Key, r.F[1], x, y) : null;
            }
            static double Apart(Rec r, (long T, string Who, string What, double X, double Y) from) => Math.Sqrt(Math.Pow(r.Num(1) - from.X, 2) + Math.Pow(r.Num(2) - from.Y, 2));
        }

        // helpers lets a minion strike later on the guest's screen and says so (kind "apart", "step"). The host's five shots of a water minion meet the enemies in one frame, and the game plays
        // the sound of a blow once; the guest's come when the enemies have been thrown back, meet them one after the other, and each is heard (helpers-1 2026-12-30_06-37-20, 104.1 s:
        // 26 and 36 times, with fewer blows on the guest). Only a volley of which the guest shows no more blows than the host, and in which each sound of the guest's has its blow.
        private List<(long From, long To)> VolleysHeldUpByTheTest(string name)
        {
            const int VolleyMs = 1200;
            var said = _guest.InOrder("apart").FindAll(r => r.Key == "step" && r.F.Length > 2 && r.F[1] == "1" && r.F[2] == "the minion strikes later");
            var volleys = new List<(long From, long To)>();
            for (int i = 0; i < said.Count; i++)
            {
                long from = said[i].T, to = i + 1 < said.Count ? Math.Min(from + VolleyMs, said[i + 1].T) : from + VolleyMs;
                int Blows(Recording game) => Between(game.InOrder("hit"), from, to).Count(r => r.F.Length > 2 && r.F[2] == "w" + said[i].F[0]);
                int heard = Between(_guest.InOrder("snd"), from, to).Count(r => Recording.SoundFamily(r.F[0]) == name);
                int blows = Blows(_guest);
                if (blows > 0 && blows <= Blows(_host) && heard <= blows) volleys.Add((from, to));
            }
            return volleys;
        }

        private static bool OfAVolleyHeldUpByTheTest(Rec sound, List<(long From, long To)> volleys) => volleys.Exists(v => sound.T >= v.From && sound.T <= v.To);

        private sealed class Differences
        {
            internal readonly Dictionary<string, (int Times, string First)> All = new Dictionary<string, (int, string)>();
            internal int Pairs;

            internal void Add(string what, string first) => All[what] = All.TryGetValue(what, out var so) ? (so.Times + 1, so.First) : (1, first);
        }

        private void Tell(Differences found, string what)
        {
            if (found.All.Count == 0) return;
            Warnings.Add($"of {found.Pairs} {what} (host here, guest there; not judged): "
                + string.Join("; ", found.All.OrderByDescending(d => d.Value.Times).Take(8).Select(d => $"{d.Key} {d.Value.Times}x ({d.Value.First})")) + (found.All.Count > 8 ? $"; {found.All.Count - 8} more" : ""));
        }
    }
}
