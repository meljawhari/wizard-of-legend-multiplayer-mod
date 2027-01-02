using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // How long a sound is heard. A guest cuts the sounds of a cast that the host's wizard never did (kind "hush"). What the host's had too must be heard to its end.
    // Until 31 Dec 2026 such a record only excused other rows: the swoosh of nearly every plain dash broke off after 33 to 79 ms on the guest, and no run was red.
    internal sealed partial class Comparer
    {
        private const int CutTooSoonMs = 150;     // less than that at the end of a sound nobody misses
        private const int SameStartMs = 30;       // equally long after the cast began, on both screens
        private const double AtItsShot = 0.05;
        private const double AtItsWizard = 3, SameWay = 0.6;

        private void SoundsCutOff(Rule rule)
        {
            foreach (var kind in _guest.InOrder("hush").Where(WasCutTooSoon).GroupBy(cut => cut.F[0]))
            {
                if (Array.IndexOf(rule.Ignore, kind.Key) >= 0) continue;
                var wrong = kind.Where(cut => HostsOf(cut, rule) != null).ToList();
                if (wrong.Count == 0) continue;
                string heard = string.Join(", ", wrong.Take(3).Select(cut => Words.Sec((long)Math.Round(cut.Num(1) * 1000))));
                Report("snd", wrong[0].T, $"sound {kind.Key}: {wrong.Count} of the guest's broke off with its cast, heard for {heard}, and the host's wizard did that cast with its sound");
            }
        }

        // hush: the wizard, the sound, how long it was heard, how much of it was left, 1 = the game needed its source for another sound. A record from before package SOUNDSCUT does not
        // say the last two, and is not judged: in three runs of moments-random the game had taken the source of PlayerOverdrive, and it looked like a cut of the mod's.
        private static bool WasCutTooSoon(Rec cut) => cut.F.Length > 3 && cut.F[3] != "1" && cut.Num(2) * 1000 >= CutTooSoonMs;

        /// <summary>The host's sound of the very cast whose sound was cut off here, or null.</summary>
        private Rec? HostsOf(Rec cut, Rule rule)
        {
            string slot = cut.Key.TrimStart('w');
            double heardMs = cut.Num(1) * 1000;
            var here = Between(_guest.InOrder("snd"), (long)MadeAt(cut, heardMs) - SameStartMs, cut.T + 1).Where(s => s.F[0] == cut.F[0] && OffItsMaking(cut, heardMs, s.T) <= SameStartMs && AtWizard(_guest, s, slot) != null)
                .OrderBy(s => OffItsMaking(cut, heardMs, s.T)).FirstOrDefault();
            if (here == null || !Time.Steady(here.T, rule.WithinMs) || CastOf(_guest, slot, here) is not { } cast || AtWizard(_guest, here, slot) is not { } way) return null;
            return Between(_host.InOrder("snd"), here.T - rule.WithinMs, here.T + rule.WithinMs + 1).FirstOrDefault(s => s.F[0] == cut.F[0] && AsLoud(s, here)
                && CastOf(_host, slot, s) is { } its && its.F[0] == cast.F[0] && Math.Abs((s.T - its.T) - (here.T - cast.T)) <= SameStartMs
                && AtWizard(_host, s, slot) is { } theirs && Apart(theirs.X - way.X, theirs.Y - way.Y) <= SameWay
                && !IsAnothersShot(s, slot) && !AnotherOfTheGuests(s, here, slot));
        }

        // A shot came with that sound, and only another wizard's: two stood 1.7 units from each other and threw fire arcs. A blow ended the volley of one on the host after the third arc, and
        // the guest took its fourth back with the sound. The first arc of the other was let go 17 ms from that moment of the cast and 0.5 units from that place beside the wizard
        // (last-boss-3 2027-01-01_11-44-35, 83.6 s).
        private bool IsAnothersShot(Rec hosts, string slot)
        {
            var with = Between(_host.InOrder("prj"), hosts.T - UsualFrameMs, hosts.T + UsualFrameMs + 1)
                .Where(p => _host.SameFrame(p.T, hosts.T) && p.F.Length > 3 && p.F[0].StartsWith('w') && Apart(p.Num(2) - hosts.Num(1), p.Num(3) - hosts.Num(2)) <= AtItsShot).ToList();
            return with.Count > 0 && with.TrueForAll(p => p.F[0] != "w" + slot);
        }

        // It was cast again at once, and the host's sound is that of the second cast, which goes on here.
        private bool AnotherOfTheGuests(Rec hosts, Rec cutOne, string slot) => Between(_guest.InOrder("snd"), hosts.T - TwiceMs, hosts.T + TwiceMs).Any(s =>
            !ReferenceEquals(s, cutOne) && s.F[0] == cutOne.F[0] && Math.Abs(s.T - hosts.T) < Math.Abs(cutOne.T - hosts.T) && AtWizard(_guest, s, slot) != null);

        // The state in which the wizard was. A struck or a free one casts nothing.
        private static Rec? CastOf(Recording game, string slot, Rec sound) =>
            game.InOrder("wst", slot).LastOrDefault(s => s.T <= sound.T + UsualFrameMs) is { } state && state.F[0] is not ("Hurt" or "Idle" or "Run" or "Fall" or "Dead" or "Frozen" or "PlayerSlide") ? state : null;

        private static double Apart(double x, double y) => Math.Sqrt(x * x + y * y);

        // From the wizard to the sound. Not by who stands nearest: in the leap of a Blazing Combo its ball was 2.1 units from its own wizard and 1.5 from the other one
        // (cast-back-combo 2026-12-31_20-20-26). Two who cast the same at one moment are told apart by that way: it is the same on both screens.
        private static (double X, double Y)? AtWizard(Recording game, Rec sound, string slot) =>
            sound.F.Length > 3 && sound.F[3] == "1" // else it was asked for without a place
                && PlaceAt(game.InOrder("wiz", slot), sound.T) is var (x, y) && Apart(sound.Num(1) - x, sound.Num(2) - y) <= AtItsWizard ? (sound.Num(1) - x, sound.Num(2) - y) : null;

        // How loud: the same arcana can sound twice, once by itself and once by what it made. "-1.00" or "-" says nothing of it, and is the same on both screens.
        private static bool AsLoud(Rec a, Rec b) => a.F.Length <= 6 || b.F.Length <= 6 || a.F[6] == b.F[6];
    }
}
