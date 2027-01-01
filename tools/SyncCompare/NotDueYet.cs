using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // Over all of it a signature slows the game down to an eighth. Measured at a poison that ticks every 1485 ms: 2781 ms with 1483 ms of slow motion in between (moments-random-fight 2026-12-31_14-36-58).
        private const double SlowSpeed = 0.125;

        // GameMs takes the slowest part for the whole; here whole stretches are added up, with their end, in which the time comes back. Of one that is cut off this says too much, not too little.
        private static double GameMsWithTheRamp(List<(long From, long Ms)> slow, long from, long to) =>
            to - from - (1 - SlowSpeed) * slow.Sum(s => (double)Math.Max(0, Math.Min(to, s.From + s.Ms) - Math.Max(from, s.From)));

        // What an enemy has for a while (a root, a poison) ends by each screen's own game clock. On one guest the slow motion of a signature was 84 ms longer, and the next one began before the
        // root was over: the last tenth of a second of it would have taken 0.9 s. The enemy was killed after 0.6 s, and the comparison said that it had never walked again
        // (moments-random-fight 2026-12-31_14-36-58, 77.8 s). Both began together, a slow motion was in between, and by its clock the guest's had less time than the host's had needed.
        private bool WasNotDueYet(long hostFrom, long hostTo, long guestFrom, long? guestDied) =>
            guestDied is long died && died > hostTo && Math.Abs(hostFrom - guestFrom) <= SameStepMs && _slowGuest.Value.Any(s => s.From < died && s.From + s.Ms > guestFrom)
            && GameMsWithTheRamp(_slowGuest.Value, guestFrom, died) < GameMsWithTheRamp(_slowHost.Value, hostFrom, hostTo);

        // A number of an enemy that went back on the host. held: what the guest shows until the end.
        private bool NumberWasNotDueYet(List<Rec> host, int h, List<Rec> guest, int field, long? guestDied) =>
            h > 0 && guest.Count > 0 && guest[^1].Num(field) == host[h - 1].Num(field) && WasNotDueYet(host[h - 1].T, host[h].T, guest[^1].T, guestDied);

        // The sound of such a status, as each time that poison hurts: from the one before it on both screens. Whose it is says the hit in the same frame.
        private bool SoundWasNotDueYet(string name, Rec sound)
        {
            const double SamePlace = 0.5;
            Rec? Before(Recording game, long until) => game.InOrder("snd").FindLast(s => s.F[0] == name && s.T < until
                && Math.Abs(s.Num(1) - sound.Num(1)) <= SamePlace && Math.Abs(s.Num(2) - sound.Num(2)) <= SamePlace);
            if (Before(_host, sound.T) is not { } hosts) return false;
            return _host.OfItsFrame(_host.InOrder("hit"), sound.T).Any(hit => hit.Key.StartsWith('e')
                && _guest.InOrder("edie", hit.Key[1..]).Find(d => d.T > sound.T) is { } dies && Before(_guest, dies.T) is { } guests && WasNotDueYet(hosts.T, sound.T, guests.T, dies.T));
        }

        // Three strokes of a Frost Swing, forth and back. The host stood in a picture of 103 ms at the far end, so its rows have only what came before and after, and the guest's wizard was "1.6
        // units away" (moments-random-fight 2026-12-31_14-36-58, 65.0 s). The next stroke on both screens says where the wizard was: at the same place, on the host in that picture.
        private bool HostsStrokeSaysTheSame(string wizard, Rec g)
        {
            const int FramesMs = 40;
            const double SamePlace = 0.1, Reach = 1.5;
            var stroke = _guest.InOrder("atk").Find(a => a.F[0] == "w" + wizard && a.T >= g.T);
            if (stroke == null || stroke.T - g.T > FramesMs || Off(stroke, g.Num(0), g.Num(1)) > Reach) return false;
            var hosts = Between(_host.InOrder("atk"), stroke.T - SameStepMs, stroke.T + SameStepMs).FirstOrDefault(a => a.F[0] == stroke.F[0] && a.F[1] == stroke.F[1]
                && Off(a, stroke.Num(2), stroke.Num(3)) <= SamePlace);
            return hosts != null && _host.Feel("hitchMs").Exists(f => f.Num(1) >= LongMs && hosts.T >= f.T - f.Num(1) && _host.NotAfter(hosts.T, f.T)
                && !Between(_host.InOrder("wiz", wizard), (long)(f.T - f.Num(1)), hosts.T).Any());

            static double Off(Rec attack, double x, double y) => Math.Sqrt(Math.Pow(attack.Num(2) - x, 2) + Math.Pow(attack.Num(3) - y, 2));
        }

        // The guest's own wizard put on another outfit, which fills up its health. The host's message about its place was from before it had that outfit, with 1 health, and stood there for 57 ms
        // (moments-random-fight 2026-12-31_14-36-58, 232.8 s). Only the health that the host has just then, only between the full one of the new outfit here and there, and no longer than the way takes.
        private bool OldHealthUntilTheHostHadTheOutfit(Rec health, List<Rec> host, List<Rec> guest)
        {
            const int WayMs = 200;
            int g = IndexIn(guest, health);
            if (g < 1 || g + 1 >= guest.Count || guest[g + 1].Num(0) != guest[g - 1].Num(0) || guest[g + 1].T - guest[g - 1].T > WayMs) return false;
            int h = host.FindLastIndex(r => r.T <= health.T);
            if (h < 0 || h + 1 >= host.Count || host[h].Num(0) != health.Num(0) || host[h + 1].Num(0) != guest[g + 1].Num(0) || host[h + 1].T > guest[g + 1].T) return false;
            Rec? Worn(Recording game, long near) => Between(game.InOrder("wear", _guest.Slot), near - WayMs, near + WayMs).FirstOrDefault();
            return Worn(_guest, guest[g - 1].T) is { } mine && Worn(_host, host[h + 1].T) is { } its && its.F.SequenceEqual(mine.F) && mine.T < its.T;
        }

        // The other way round than ShotAsItsFamiliarWent: the host's familiar shot 18 ms before it went with its relic. The guests' copies had begun to aim 0.09 s later, as copies do, and went before
        // their shot was due (moments-random 2026-12-31_14-49-19, 143.4 s). Only from the place of the line with which both aimed, and if the copy had aimed for less long than the host's had as it shot.
        private bool ShotJustBeforeItsFamiliarWent(Rec sound)
        {
            const int TogetherMs = 20, NewsMs = 100, LongestMs = 1000;
            const double SamePlace = 0.2;
            foreach (var line in Between(_host.InOrder("warn"), sound.T - LongestMs, sound.T).Where(l => l.F[0].StartsWith('e') && l.F[1] == "AimLine" && Far(l, 2, sound, 1) <= SamePlace))
            {
                string who = "h" + line.F[0][1..];
                Rec? Went(Recording game, long from, long to) => game.InOrder("hst", who).Find(s => s.F[0] == "Dead" && s.T >= from && s.T <= to);
                if (Went(_host, sound.T, sound.T + NewsMs) is not { } there || !_host.AtMostAFrame(sound.T, there.T) || Went(_guest, there.T - TogetherMs, there.T + NewsMs) is not { } here) continue;
                if (Between(_guest.InOrder("warn"), here.T - LongestMs, here.T).Any(l => l.F[0] == line.F[0] && l.F[1] == line.F[1] && Far(l, 2, line, 2) <= SamePlace
                    && here.T - l.T < sound.T - line.T + TogetherMs)) return true;
            }
            return false;
        }

        // A relic that gives something to each enemy that appears was taken off just as two doves came: a guest had drawn a picture in between, the host had not, so there they cannot be
        // knocked back for all of their three seconds (moments-random 2026-12-31_14-49-19, 61.9 s; the test takes all relics off in the frame of a cast). Only this number, only if it never
        // changed on either screen, and only of one that came within a tenth of a second of that relic's end on both.
        private bool CameAsTheRelicWent(string unit, List<Rec> host, List<Rec> guest, Life? there, Life? here)
        {
            const string Relic = "-DamageUpNoEnemyKnockback";
            const int JustMs = 100;
            return unit == "Health.ignoreKnockbackVarStat" && there != null && here != null && there.Seen && here.Seen && host.Count == 1 && guest.Count == 1
                && Went(_host, there.From) && Went(_guest, here.From);

            static bool Went(Recording game, long t) => Between(game.InOrder("item"), t - JustMs, t + JustMs).Any(r => r.F[0] == Relic);
        }
    }
}
