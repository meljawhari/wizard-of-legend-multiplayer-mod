using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The refused-sweep scenarios and the grid (moments) hold a press of the guest back on the host until a blow has come, for each arcana, and say from when until when
    // (kind "apart", key "press"). The guests show that cast at once and take it back at the host's word, so from the press to the word a
    // guest has things that the host never had. Those are left out here, before anything is compared, and counted in the report. What is left out has all of this:
    //   it is of the wizard whose press was held, or has no owner and is near that wizard
    //   it began between the press and the word
    //   the host has none like it at that moment
    // Two things follow of it later, and are left out too: a strike that the guest took back in the very frame in which it came, and the sound and burst
    // with which a thing of the cast ends, in that moment and at that place.
    // A shot, a helper or a strike that is still there half a second after the word is told (Stayed): its record only says that it began.
    // Everything else that is still there after the word or comes later, and nearly all that only the host shows, is judged as in every other run.
    internal sealed class RefusedCasts
    {
        // No other test is judged more mildly by this. The grid holds presses in the same way (MomentsProof.HoldThePress), and so does the random player's form that
        // is made of refused casts (MomentsRandomProof.HoldThePress), but none of its others. cast-back-spinner keeps its one press back until
        // the blow, and says so in the same way. So do weapons-back-unbegun and speed-per-rest, with the press of a basic cast, cast-rest with that of its first arcana,
        // and statuses-back with those of three dashes.
        private static bool HoldsPresses(string scenario) => System.Text.RegularExpressions.Regex.IsMatch(scenario, @"^(refused-sweep-|(cast-back-spinner|weapons-back-unbegun|speed-per-rest|cast-rest|statuses-back)(-versus)?$|moments(-\d|-rooms|-versus|-random-refused)?$)");
        // This one lets the host's wizard cast so slowly that the blow comes before the throw, and gives the blow only once the guest shows the field: for that moment the guest
        // has to have it. The host says so too (kind "apart", key "cast"). Only shots, strikes, effects and sounds are left out there: the host's wizard casts as well,
        // so its states and places are judged. The other cast-back scenarios need none of this.
        // So do cast-back-hammer, -swords, -nova and -combo, whose hammer, swords, strokes and fist the guest has to have first.
        // last-cast keeps the host's wizard in a cast until the guest's copy is past it, says so in the same way, and cuts it then.
        // cast-back-storm holds the storm of the host's wizard back until the blow: the guest opens its first swords before the word is there (2026-12-30_11-14-12, 12.4 s). A storm
        // that goes on after the word is told.
        private static bool SlowsACast(string scenario) => System.Text.RegularExpressions.Regex.IsMatch(scenario, "^(cast-back-flak|(cast-back-(hammer|swords|nova|combo|storm)|last-cast)(-versus)?)$");
        private const int WordMs = 100;       // the word came 11 to 91 ms after the blow (PROGRESS, package SWEEPCOMPARE)
        private const int LatestWordMs = 500; // after a long hold the test lets the host answer up to 0.45 s later. What went out then says when
        private const int UsualTripMs = 40;  // more than a round trip between games on one computer (3 to 16 ms in the logs); WordMs was measured there
        private const int FrameMs = 20;
        private const int LedHomeMs = 200;    // LedBack glides for 0.1 s, once the first news after the dash is there
        private const int EndsMs = 1000;      // the longest end, Chaos Eraser's
        private const int AtItsEndMs = 100;   // sound and burst of an end
        private const int StaysMs = 500;      // no longer than the test itself lets a thing stay (RefusedSweepProof: ThingsAfterSec)
        private const int TwinMs = 250;
        private const int SampleMs = 120;     // places are recorded every 100 ms
        private const double TwinPlace = 1.5, Reach = 15;
        private const int SampledMs = 300;    // numbers are looked at four times a second
        private const double Parked = -200;   // where the game keeps what it has made in advance: seen by nobody
        private const string MeterRanOut = "PlayerOverdriveExpire";

        private sealed class Held
        {
            public string Slot = "", Skill = "";
            public bool Slowed;  // the host's wizard cast it too, slower
            public bool Carried; // and stood where it was, while each fist that it throws takes the guest's three units along: cast-back-combo
            public bool Stunned; // else the test itself had the press refused, without a blow
            public long From, Blow, Word, FirstOut; // From: the guest's press. FirstOut: when the first thing went out, 0 = nothing did
            public double X, Y;
            public bool TookBack => FirstOut > 0;
            public readonly List<Rec> Made = new List<Rec>(); // shots, helpers and strikes that were left out
        }

        internal readonly Recording Host, Guest;
        /// <summary>How many records of each kind were left out.</summary>
        internal readonly SortedDictionary<string, int> LeftOut = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>The effects and sounds among them that came after the word, as the end of something.</summary>
        internal readonly SortedDictionary<string, int> LeftOutAfter = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>What of a refused cast did not go out, and until when it was there.</summary>
        internal readonly List<(Rec What, long Until)> Stayed = new List<(Rec, long)>();
        internal int Casts;
        /// <summary>Of the casts that the host refused and had nothing of: whose, and from the press until the wizard is home again.</summary>
        internal readonly List<(string Slot, long From, long Until)> Spans = new();
        /// <summary>The longest time from a blow to the first thing that went out.</summary>
        internal long LongestToTheWord;

        private readonly Dictionary<Rec, (int X, double Dx, double Dy)> _carried = new();

        internal RefusedCasts(Recording host, Recording guest)
        {
            (Host, Guest) = (host, guest);
            if (host.Of("hdr")[0].F is not { Length: > 4 } hdr || !HoldsPresses(hdr[4]) && !SlowsACast(hdr[4])) return;
            var all = SlowsACast(hdr[4]) ? FindSlowed(host, guest) : Find(host, guest);
            Casts = all.Count;
            if (Casts == 0) return;

            var gone = new HashSet<Rec>();
            var moved = new Dictionary<Rec, long>();
            var twins = new HashSet<Rec>();
            foreach (var held in all.Where(h => !h.Slowed)) Spans.Add((held.Slot, held.From, held.Word + LedHomeMs));
            foreach (var held in all)
            {
                foreach (var r in guest.Records)
                    if (guest.NotBefore(r.T, held.From) && r.T <= held.Word + FrameMs && IsOfTheCast(guest, held, r) && !HasTwin(host, guest, held.Slot, r, twins))
                    {
                        gone.Add(r);
                        if (r.Kind is "prj" or "min" or "atk" && OwnerOf(r) == held.Slot) held.Made.Add(r);
                    }
                var ends = Ends(held, guest);
                foreach (var r in guest.Records)
                    if (r.Kind is "cos" or "snd" && r.T > held.Word + FrameMs && r.T <= held.Word + EndsMs && (IsAnEnd(ends, r) || IsTheRockOfTheLeap(held, r)) && IsOfTheCast(guest, held, r) && !HasTwin(host, guest, held.Slot, r, twins) && gone.Add(r))
                        LeftOutAfter[r.Kind] = LeftOutAfter.GetValueOrDefault(r.Kind) + 1;
                // No blow ends that cast on the guest's screen either: it goes through its picture, and then the wizard is free again as the host's was all the time.
                if (!held.Stunned && guest.InOrder("wst", held.Slot).Find(r => r.T > held.From && !IsCast(r)) is { } free && free.F[0] == "Idle" && free.T <= held.Word + EndsMs
                    && !EndsTheCastBeforeToo(host, guest, held, free)) gone.Add(free);
                // The guest's cast was over before the blow, the host's was not.
                if (held.Slowed && guest.InOrder("wst", held.Slot).Find(r => r.T > held.From) is { } over && over.F[0] is "Idle" or "PlayerSlide" && over.T <= held.Blow) gone.Add(over);
                if (held.TookBack) LongestToTheWord = Math.Max(LongestToTheWord, held.FirstOut - held.Blow);
                foreach (var made in held.Made)
                    if (guest.Of("went").Count > 0 && Went(guest, made) is var went && (went?.T ?? guest.Last) > held.Word + StaysMs) Stayed.Add((made, went?.T ?? guest.Last));
                // No blow ends that dash either: the guest's own wizard is led back once it is over (OwnActionPrediction.MovedAlone). So is it after a leap, by its way and not by
                // its name: Earth Jump had taken it 2.2 units along by then (moments-versus 2026-12-29_12-29-44, 174.6 s).
                if (!held.Stunned && guest.Slot.ToString() == held.Slot && (held.Skill.Contains("Dash") || TookItsWizardAlong(held, guest)))
                {
                    gone.UnionWith(guest.InOrder("wiz", held.Slot).Where(r => r.T > held.Word && r.T <= held.Word + LedHomeMs));
                    gone.UnionWith(DustOnItsWayHome(held, guest).Where(r => !HasTwin(host, guest, held.Slot, r, twins)));
                }
                if (held.Stunned && (!held.Slowed || held.Carried) && guest.Slot.ToString() == held.Slot && TookItsWizardAlong(held, guest)) gone.UnionWith(OnItsWayHome(held, guest));
                if (held.Slowed) continue;
                Values(held, guest, gone, moved);
                SlowMotion(held, guest, gone);
            }
            TakenBackAtOnce(all, guest, gone);
            Guest = Without(guest, gone, moved);

            // The test lets the meter of the host's wizard run out in the frame of the blow, or no blow would stop a signature. On the guest the cast has used it up.
            var ranOut = host.Of("snd").Where(r => r.F[0] == MeterRanOut && all.Exists(held => Math.Abs(r.T - held.Blow) <= FrameMs
                && !guest.Of("snd").Exists(g => g.F[0] == MeterRanOut && g.T >= r.T - TwinMs && g.T <= held.Word + EndsMs)));
            var onlyThere = new HashSet<Rec>(ranOut.Concat(all.SelectMany(held => NotWritten(held, host, guest, gone))));
            if (onlyThere.Count > 0) Host = Without(host, onlyThere, new Dictionary<Rec, long>());
        }

        private static bool TookItsWizardAlong(Held held, Recording guest) => guest.InOrder("wiz", held.Slot).Exists(r => r.T >= held.From && r.T <= held.Word + FrameMs && FromHome(held, r) > 1);

        private static double FromHome(Held held, Rec body) => Math.Sqrt(Math.Pow(body.Num(0) - held.X, 2) + Math.Pow(body.Num(1) - held.Y, 2));

        // A blow ends the leap where the guest's own wizard has come to by then, and from there it is led home. The host had stood still for 78 ms in the frame of its blow, so
        // the leap had gone 4 units, and it was home 0.2 s later (refused-sweep-earth 2026-12-29_12-52-25, 118.7 s). Only as long as each place is nearer than the one before.
        private static IEnumerable<Rec> OnItsWayHome(Held held, Recording guest)
        {
            var stun = guest.InOrder("wst", held.Slot).Find(r => r.T > held.From && r.F[0] is ("Hurt" or "Frozen"));
            if (stun == null || stun.T > held.Word + LedHomeMs) yield break;
            double off = double.MaxValue;
            foreach (var body in guest.InOrder("wiz", held.Slot).Where(r => r.T >= stun.T && r.T <= stun.T + LedHomeMs))
            {
                if (FromHome(held, body) >= off) yield break;
                off = FromHome(held, body);
                yield return body;
            }
        }

        // A dash ends in a slide, and that raises dust where the wizard is, also while it is led home: until 0.2 s after the word (moments-versus 2027-01-01_05-29-38, 185.4 s). Only in the slide
        // right after that dash, which began before the word was there, and only under the wizard.
        private static IEnumerable<Rec> DustOnItsWayHome(Held held, Recording guest)
        {
            const double Under = 1;
            var states = guest.InOrder("wst", held.Slot);
            int i = states.FindIndex(r => r.T > held.From);
            if (i < 0 || states[i].F[0] != "PlayerSlide" || states[i].T > held.Word + FrameMs) return new List<Rec>();
            long until = Math.Min(i + 1 < states.Count ? states[i + 1].T : guest.Last, states[i].T + StaysMs);
            return guest.Of("cos").Where(r => r.F[0] == "DustEmitter" && r.T > held.Word + FrameMs && r.T <= until
                && guest.InOrder("wiz", held.Slot).FindLast(w => w.T <= r.T) is { } body
                && Math.Abs(body.Num(0) - r.Num(1)) <= Under && Math.Abs(body.Num(1) - r.Num(2)) <= Under).ToList();
        }

        // The recorder writes an effect of one name down once in 0.1 s (SyncRecorder). The guest's stands under the one of the refused cast then.
        private static IEnumerable<Rec> NotWritten(Held held, Recording host, Recording guest, HashSet<Rec> gone)
        {
            const int OnceInMs = 100;
            return host.Of("cos").Where(r => r.T >= held.From && r.T <= held.Word + OnceInMs
                && guest.Of("cos").Exists(g => gone.Contains(g) && g.F[0] == r.F[0] && r.T - g.T >= -FrameMs && r.T - g.T <= OnceInMs + FrameMs)
                && !guest.Of("cos").Exists(g => !gone.Contains(g) && g.F[0] == r.F[0] && Math.Abs(g.T - r.T) <= TwinMs));
        }

        // A storm of swords goes on after the word, and each of its strikes goes out as it comes ("gone" in the same frame; the time that says how long
        // it was there counts from the first use of the same object). Each "gone" stands for one strike.
        private static void TakenBackAtOnce(List<Held> all, Recording guest, HashSet<Rec> gone)
        {
            const int LongestMs = 3000;
            var used = new HashSet<Rec>();
            foreach (var strike in guest.InOrder("atk").Where(r => !gone.Contains(r) && all.Exists(held => r.F[0] == "w" + held.Slot && r.T > held.Word && r.T <= held.Word + LongestMs)))
            {
                var back = guest.InOrder("gone", strike.F[0]).Find(g => guest.SameFrame(g.T, strike.T) && g.F[1] == strike.F[1]
                    && (g.F.Length < 4 || g.F[3] == "1") && !used.Contains(g));
                if (back == null) continue;
                used.Add(back);
                gone.Add(strike);
            }
        }

        private static bool IsParked(Rec r, int x) => r.Num(x) == Parked && r.Num(x + 1) == 0;

        // The host's word is as much longer on its way as the line of the run is longer than between games on one computer (run-autotest.ps1 -LatencyMs).
        private static int LongerMs(Recording guest)
        {
            var trips = guest.Of("clk").Select(r => r.Num(1)).Where(ms => ms >= 0).OrderBy(ms => ms).ToList();
            return trips.Count == 0 ? 0 : (int)Math.Max(0, trips[trips.Count / 2] - UsualTripMs) / 2;
        }

        private static List<Held> Find(Recording host, Recording guest)
        {
            int wordMs = WordMs + LongerMs(guest), latestWordMs = LatestWordMs + LongerMs(guest);
            var all = new List<Held>();
            var said = host.InOrder("apart").FindAll(r => r.Key == "press");
            for (int i = 0; i + 1 < said.Count; i++)
            {
                var (from, to) = (said[i], said[i + 1]);
                if (from.Num(1) != 1 || to.Num(1) != 0 || to.F[0] != from.F[0]) continue;
                string slot = from.F[0];
                // Without a blow (in the grid also ice, death or a fall) nothing was refused, and nothing is left out. The blow can have been written down a frame and more before the
                // end of the hold (24 ms, the first cast of refused-sweep-water 2026-12-28_08-12-59, 24.7 s).
                var hurt = host.InOrder("wst", slot).Find(s => s.F[0] is ("Hurt" or "Frozen" or "Dead" or "Fall") && s.T >= from.T && s.T <= to.T + FrameMs);
                // The cells "then-refused" of the grid have the second press of the cell refused without one.
                var cell = host.InOrder("apart").FindLast(r => r.Key == "moment" && r.T <= from.T);
                bool byTheTest = cell != null && cell.F[2].Contains(".then-refused.") && said.Exists(r => r.T >= cell.T && r.T < from.T);
                // The blow came one frame after the hold: the host's wizard had begun and done nothing yet, and the guests had gone on with that press all the time that it was held
                // (moments-3 2026-12-29_01-30-36, shot.press.grab.guest: Piercing Shock, 17 ms on the host, had leapt 4 units on the screens of both guests).
                var begun = hurt != null ? null : host.InOrder("wst", slot).Find(s => IsCast(s) && host.NotBefore(s.T, to.T) && s.T <= to.T + FrameMs);
                var cut = begun == null ? null : host.InOrder("wst", slot).Find(s => s.T > begun.T);
                if (cut != null && cut.F[0] is ("Hurt" or "Frozen" or "Dead" or "Fall") && cut.T - begun!.T <= FrameMs) hurt = cut;
                else begun = null;
                long last = begun != null ? hurt!.T : to.T;
                if (hurt == null && !byTheTest) continue;
                // Nor is the slide at the end of the cast before it, which the host has too (moments-versus 2026-12-28_23-31-32, 182.9 s).
                // The host held the press while the wizard still cast its signature: that one is not it (moments-3 2026-12-28_23-26-28, 150.6 s).
                bool HostCastsIt(Rec cast) => host.InOrder("wst", slot).Exists(s => s != begun && s.F[0] == cast.F[0] && s.T >= from.T - FrameMs && s.T <= to.T + wordMs);
                var press = guest.InOrder("wst", slot).Find(r => r.T >= from.T - FrameMs && r.T <= to.T + wordMs && IsCast(r) && r.F[0] != "PlayerSlide" && !HostCastsIt(r) && (begun == null || r.F[0] == begun.F[0]));
                var body = press == null ? null : guest.InOrder("wiz", slot).FindLast(r => r.T <= press.T);
                if (press == null || body == null) continue; // the guest showed no cast that the host's did not
                var word = guest.InOrder("gone").Concat(guest.InOrder("back")).Where(r => r.Key == "w" + slot && r.T >= to.T && r.T <= to.T + latestWordMs)
                    .Select(r => r.T).DefaultIfEmpty(0).Min();
                all.Add(new Held { Stunned = hurt != null, Slot = slot, Skill = press.F[0], From = press.T, Blow = Math.Min(hurt?.T ?? to.T, to.T), Word = Math.Max(word, last + wordMs), FirstOut = word, X = body.Num(0), Y = body.Num(1) });
            }
            return all;
        }

        private static List<Held> FindSlowed(Recording host, Recording guest)
        {
            int wordMs = WordMs + LongerMs(guest);
            var all = new List<Held>();
            var said = host.InOrder("apart").FindAll(r => r.Key == "cast");
            for (int i = 0; i + 1 < said.Count; i++)
            {
                var (from, to) = (said[i], said[i + 1]);
                if (from.Num(1) != 1 || to.Num(1) != 0 || to.F[0] != from.F[0]) continue;
                string slot = from.F[0];
                // Or it dies in it: the copy slid out of its Water Dash 102 ms before the death that ended the host's (last-cast-versus 2026-12-30_07-47-55, 60.4 s).
                var hurt = host.InOrder("wst", slot).Find(s => s.F[0] is "Hurt" or "Dead" && s.T >= from.T && s.T <= to.T + FrameMs);
                // Not the stun itself: a cast that was cut after 25 ms (cast-back-nova 2026-12-30_12-32-44, 12.7 s).
                var theirs = host.InOrder("wst", slot).FindLast(s => s.T <= from.T + FrameMs && (hurt == null || s.T < hurt.T));
                if (hurt == null || theirs == null || !IsCast(theirs)) continue;
                var press = guest.InOrder("wst", slot).FindLast(r => r.F[0] == theirs.F[0] && Math.Abs(r.T - theirs.T) <= TwinMs);
                var body = press == null ? null : guest.InOrder("wiz", slot).FindLast(r => r.T <= press.T);
                if (press == null || body == null) continue;
                var word = guest.InOrder("gone").Concat(guest.InOrder("back")).Where(r => r.Key == "w" + slot && r.T >= hurt.T - FrameMs && r.T <= hurt.T + wordMs)
                    .Select(r => r.T).DefaultIfEmpty(0).Min();
                var held = new Held { Stunned = true, Slowed = true, Slot = slot, Skill = press.F[0], From = press.T, Blow = hurt.T, Word = Math.Max(word, hurt.T + wordMs), FirstOut = word,
                    X = body.Num(0), Y = body.Num(1) };
                held.Carried = held.Skill == "UseBlazingCombo" && TookItsWizardAlong(held, guest)
                    && host.InOrder("wiz", slot).Where(w => w.T >= held.From && w.T <= held.Word).All(w => FromHome(held, w) <= 1);
                all.Add(held);
            }
            return all;
        }

        internal static string OwnerOf(Rec made) => made.Kind == "min" ? made.F[0][(made.F[0].LastIndexOf("Player", StringComparison.Ordinal) + "Player".Length)..] : made.F[0].TrimStart('w');

        internal static string NameOf(Rec made) => made.Kind switch { "min" => "minion " + made.F[0], "prj" => "projectile " + made.F[1], _ => "attack " + made.F[1] };

        // "went" has the kind and number of the record that it ends (EndRecorder of the mod).
        private static Rec? Went(Recording guest, Rec made) =>
            guest.InOrder("went", made.Kind == "min" ? "m" + made.F[0] + "." + made.Key : made.Kind[0] + made.Key).Find(r => r.T >= made.T);

        // When and where something of that cast went out or was over: by its own word, or by that of the mod, which has no place. Then it is where it was made.
        private static List<(long T, double X, double Y)> Ends(Held held, Recording guest)
        {
            var ends = held.Made.Select(m => Went(guest, m)).OfType<Rec>().Select(w => (w.T, w.Num(0), w.Num(1))).ToList();
            foreach (var back in guest.InOrder("gone", "w" + held.Slot).Concat(guest.InOrder("back", "w" + held.Slot)).Where(r => r.T >= held.Blow && r.T <= held.Word + EndsMs))
                foreach (var made in held.Made.Where(m => m.F[1] == back.F[0] || back.Kind == "gone" && m.F[1] == back.F[1] || m.Kind == "min" && m.F[0].StartsWith(back.F[0], StringComparison.Ordinal)))
                    ends.Add((back.T, made.Num(made.Kind == "min" ? 1 : 2), made.Num(made.Kind == "min" ? 2 : 3)));
            return ends;
        }

        private static bool IsAnEnd(List<(long T, double X, double Y)> ends, Rec r) =>
            ends.Exists(e => Math.Abs(r.T - e.T) <= AtItsEndMs && (r.Kind == "snd" && r.F[3] == "0" || Close(r.Num(1) - e.X, r.Num(2) - e.Y)));

        // As the leap begins, the game orders the burst of the rock that it jumps from for 0.75 s later (UseEarthJump.StartJump). Rock and burst are particles, which
        // nobody can take back; without the burst the rock would only vanish.
        private static bool IsTheRockOfTheLeap(Held held, Rec r)
        {
            const int BurstMs = 750, LateMs = 50; // it came 762 and 762 ms after the press (moments-versus 2026-12-28_12-30-43, 72.2 s)
            return held.Skill == "UseEarthJump" && r.Kind == "cos" && r.F[0] is ("RockMedDebrisEmitter" or "RockDebrisEmitter")
                && r.T - held.From >= BurstMs - FrameMs && r.T - held.From <= BurstMs + LateMs && Close(r.Num(1) - held.X, r.Num(2) - held.Y);
        }

        // The refused cast followed another one without a free moment between, so the guest has one end for both (moments-3 2026-12-28_13-36-38, 141.4 s).
        private static bool EndsTheCastBeforeToo(Recording host, Recording guest, Held held, Rec free) =>
            guest.InOrder("wst", held.Slot).FindLast(r => r.T < held.From) is { } before && IsCast(before)
            && host.InOrder("wst", held.Slot).Exists(h => h.F[0] == free.F[0] && Math.Abs(h.T - free.T) <= TwinMs);

        private static bool IsCast(Rec state) => !(state.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall" or "Idle" or "Run");

        private static bool IsOfTheCast(Recording guest, Held held, Rec r)
        {
            string wizard = "w" + held.Slot;
            bool Near(int x) => IsParked(r, x) || Math.Abs(r.Num(x) - held.X) <= Reach && Math.Abs(r.Num(x + 1) - held.Y) <= Reach;
            if (held.Slowed && (r.Kind is "wst" or "pic" || r.Kind == "wiz" && !held.Carried)) return false;
            switch (r.Kind)
            {
                case "atk": case "prj": case "warn": return r.F[0] == wizard || r.F[0] == "-" && Near(2);
                case "min": return r.F[0].EndsWith("Player" + held.Slot, StringComparison.Ordinal);
                case "cos": return Near(1);
                case "snd": return r.F[3] == "0" || Near(1);
                case "wst": return r.Key == held.Slot && IsCast(r);
                case "wiz": return r.Key == held.Slot;
                // One that began with that cast and was over by the word: after a refused dash the wizard stood there and looked the other way (refused-sweep-chaos
                // 2026-12-28_22-31-04, 30.9 s). One from before it is judged.
                case "pic": return r.Key == wizard && guest.NotBefore(r.T - (long)r.Num(4), held.From);
                default: return false;
            }
        }

        // The host shows the same: something from before that goes on, or the blow itself. Each of the host's answers for one.
        private bool HasTwin(Recording host, Recording guest, string slot, Rec r, HashSet<Rec> taken)
        {
            if (r.Kind is "wiz" or "pic") return false; // where it stood is compared again from the word on
            // First one in the same place: the orbs of a Chaos Cluster lay where the host's lay, and one was held against an earlier orb by its side of the wizard
            // (moments-versus 2026-12-29_13-51-36, 168.2 s).
            bool besideToo = false;
            Rec? Twin() => (r.Kind == "wst" ? host.InOrder("wst", r.Key) : host.InOrder(r.Kind)).Find(h => Math.Abs(h.T - r.T) <= TwinMs && !taken.Contains(h) && Alike(h, r));
            var twin = Twin();
            if (twin == null)
            {
                besideToo = true;
                twin = Twin();
            }
            if (twin == null) return false;
            taken.Add(twin);
            return true;

            bool Alike(Rec h, Rec g) => g.Kind switch
            {
                "wst" => h.F[0] == g.F[0],
                "snd" => Recording.SoundFamily(h.F[0]) == Recording.SoundFamily(g.F[0]) && (h.F[3] != g.F[3] || At(h, g, 1)),
                "atk" or "prj" or "warn" => h.F[0] == g.F[0] && h.F[1] == g.F[1] && At(h, g, 2),
                _ => h.F[0] == g.F[0] && At(h, g, 1),
            };

            // At one place, or at one side of the wizard: the refused cast can have carried the guest's away.
            bool At(Rec h, Rec g, int x)
            {
                if (Close(h.Num(x) - g.Num(x), h.Num(x + 1) - g.Num(x + 1))) return true;
                if (!besideToo) return false;
                foreach (var there in Bodies(host, h.T))
                    foreach (var here in Bodies(guest, g.T))
                    {
                        double dx = there.Num(0) - here.Num(0), dy = there.Num(1) - here.Num(1);
                        if (!Close(h.Num(x) - g.Num(x) - dx, h.Num(x + 1) - g.Num(x + 1) - dy)) continue;
                        // So it is compared by its side of the wizard. Where the wizard stood is judged from the word on.
                        _carried[g] = (x, dx, dy);
                        return true;
                    }
                return false;
            }

            // Where it stood just then. A blow sets the guest's back in the same frame, so both places count.
            IEnumerable<Rec> Bodies(Recording game, long t) => game.InOrder("wiz", slot).Where(b => Math.Abs(b.T - t) <= SampleMs);
        }

        private static bool Close(double x, double y) => Math.Abs(x) <= TwinPlace && Math.Abs(y) <= TwinPlace;

        // Numbers, signs and charges of that wizard: only what they are once the word is there counts. One that never went back is told.
        private static void Values(Held held, Recording guest, HashSet<Rec> gone, Dictionary<Rec, long> moved)
        {
            foreach (string kind in new[] { "num", "sign", "chg" })
                foreach (var one in guest.InOrder(kind).Where(r => (r.Key == held.Slot || r.Key == "w" + held.Slot) && guest.NotBefore(r.T, held.From) && r.T <= held.Word + SampledMs)
                             .GroupBy(r => (r.Key, r.F[0])))
                {
                    var last = one.Last();
                    gone.UnionWith(one.Where(r => r != last));
                    if (last.T < held.Word) moved[last] = held.Word;
                }
        }

        // The slow motion of a signature that was over by the word. One that goes on after it is told.
        private static void SlowMotion(Held held, Recording guest, HashSet<Rec> gone)
        {
            var slow = guest.InOrder("slow");
            for (int i = 0; i + 1 < slow.Count; i++)
                if (slow[i].Num(0) != 0 && slow[i + 1].Num(0) == 0 && guest.NotBefore(slow[i].T, held.From) && slow[i + 1].T <= held.Word + FrameMs)
                    gone.UnionWith(new[] { slow[i], slow[i + 1] });
        }

        private string[] BesideTheHostsWizard(Rec r)
        {
            if (!_carried.TryGetValue(r, out var by)) return r.F;
            var fields = (string[])r.F.Clone();
            fields[by.X] = FormattableString.Invariant($"{r.Num(by.X) + by.Dx:0.00}");
            fields[by.X + 1] = FormattableString.Invariant($"{r.Num(by.X + 1) + by.Dy:0.00}");
            return fields;
        }

        private Recording Without(Recording from, HashSet<Rec> gone, Dictionary<Rec, long> moved)
        {
            foreach (var r in gone) LeftOut[r.Kind] = LeftOut.GetValueOrDefault(r.Kind) + 1;
            var to = new Recording { Name = from.Name, Role = from.Role, Slot = from.Slot, Protocol = from.Protocol, First = from.First, Last = from.Last, Complete = from.Complete };
            foreach (var r in from.Records)
                if (!gone.Contains(r))
                    to.Records.Add(new Rec { T = moved.GetValueOrDefault(r, r.T), Index = to.Records.Count, Kind = r.Kind, Key = r.Key, F = BesideTheHostsWizard(r) });
            return to;
        }

        public override string ToString() => $"Left out as shown of the {Casts} casts that the test had the host refuse: "
            + (LeftOut.Count == 0 ? "nothing" : string.Join(", ", LeftOut.Select(k => $"{k.Key} {k.Value}")))
            + $"; of these after the word, as the end of something: {(LeftOutAfter.Count == 0 ? "none" : string.Join(", ", LeftOutAfter.Select(k => $"{k.Key} {k.Value}")))}"
            + $"; not taken back: {Stayed.Count}; the first went out at most {LongestToTheWord} ms after the blow";
    }
}
