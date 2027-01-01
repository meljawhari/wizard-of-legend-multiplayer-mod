using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // One screen is a few hundredths of a second ahead in a cast or a series, and a signature slows the time down: what each screen had left of it then comes far apart by the clock.
    // All of these go by what was measured on both screens before the slow motion, never by a longer limit (moments-random 2026-12-30_20-19-53).
    internal sealed partial class Comparer
    {
        // Three meteors fell in the first 40 ms of the slow motion on their player's own screen, which was up to 50 ms ahead in that shower, and 0.55 to 0.65 s later on the host, each at the very
        // same place (119.7 s). PutOffBySlowMotion goes by how far apart the two slow motions began, 15 ms, and PutOffAsTheCopyWasBehind knows only a copy behind the host's.
        // The strike before it in the same series says how far behind the host was.
        private bool PutOffAsTheHostWasBehind(Rec h, Rec g, List<Rec> host, List<Rec> guest, Rule rule)
        {
            const int SeriesMs = 2000;
            if (h.T <= g.T || Apart(h, g) > rule.Distance || h.F[1] == "UseChaosSwordStorm") return false; // a storm goes by its cast, which says more (SwordPutOffAsTheHostsStormWasBehind)
            for (int i = IndexIn(guest, g) - 1; i >= 0 && g.T - guest[i].T <= SeriesMs; i--)
            {
                var before = guest[i];
                if (host.Find(x => x.T > before.T && x.T <= before.T + MostBehindMs && Apart(x, before) <= rule.Distance) is not { } its) continue;
                long behind = its.T - before.T;
                // In the first frames of it the time of the game has as good as stood still.
                return _slowHost.Value.Any(s => h.T >= s.From && h.T <= s.From + s.Ms + _rules["wst"].GlimpseMs && g.T + behind > s.From && h.T - s.From <= MostTimes * (g.T + behind - s.From)
                    && _slowGuest.Value.Any(f => Math.Abs(f.From - s.From) <= SameStepMs && g.T <= f.From + _rules["wst"].GlimpseMs));
            }
            return false;
        }

        // The wizard stood between a cast and the next for a few frames of a slow motion: 50 ms by the clock, two of the game's (84.2 s). A copy that had less of the cast behind it as the
        // time slowed down was still in it when the next one began there. By the game's time it had not yet had as much of the cast as the other took.
        // It can have stood up in the last frames before that as well, if the other's cast had not lasted as long by the time it slowed down there (moments-random-fight 2026-12-31_01-03-25, 268.8 s: 519 and 501 ms).
        private bool StoodAsTheOthersCastWentOn(List<Rec> here, Rec stand, List<Rec> there, bool onHost)
        {
            int i = IndexIn(here, stand);
            if (stand.F[0] != "Idle" || i < 1 || i + 1 >= here.Count || !IsCast(here[i - 1]) || !IsCast(here[i + 1])) return false;
            Rec cast = here[i - 1], next = here[i + 1];
            int k = there.FindIndex(r => r.F[0] == next.F[0] && Math.Abs(r.T - next.T) <= SameStepMs);
            if (k < 1 || there[k - 1].F[0] != cast.F[0] || Math.Abs(there[k - 1].T - cast.T) > SameStepMs) return false;
            var (mine, its) = onHost ? (_slowHost.Value, _slowGuest.Value) : (_slowGuest.Value, _slowHost.Value);
            double less = GameMs(mine, cast.T, stand.T) - GameMs(its, there[k - 1].T, there[k].T);
            // The time slowed down in the middle of both casts, and what the other one had less of it by then is all that it is short of.
            return less > 0 && mine.Exists(s => cast.T < s.From && next.T <= s.From + s.Ms && its.Exists(o => Math.Abs(o.From - s.From) <= SameStepMs && there[k - 1].T < o.From
                && (stand.T > s.From || stand.T - cast.T > o.From - there[k - 1].T)
                && there[k].T > o.From && there[k].T <= o.From + o.Ms && less <= s.From - cast.T - (o.From - there[k - 1].T)));
        }

        // The slow motion of a wizard's own signature ended 102 ms later on the host, and the cast after it began 120 ms later there. A blow of the host then met the one still in that cast and the
        // other through with it (338.0 s). By how much later it ended, if the cast before ran through that end on both and the next followed it: only for so long is the other one late by it.
        private double LaterOutOfASlowMotion(List<Rec> shown, int cast, List<Rec> other, int its, bool otherIsHost)
        {
            // It may stand on the way into the next cast here, not there.
            int before = cast > 0 && shown[cast - 1].F[0] == "Idle" ? cast - 2 : cast - 1;
            if (before < 0 || its < 1 || !IsCast(shown[cast]) || !IsCast(shown[before]) || other[its - 1].F[0] != shown[before].F[0]) return 0;
            var (mine, theirs) = otherIsHost ? (_slowGuest.Value, _slowHost.Value) : (_slowHost.Value, _slowGuest.Value);
            foreach (var s in mine)
            {
                long end = s.From + s.Ms;
                if (shown[before].T > end || shown[before + 1].T <= end) continue;
                foreach (var o in theirs)
                    if (Math.Abs(o.From - s.From) <= SameStepMs && other[its - 1].T <= o.From + o.Ms && other[its].T > o.From + o.Ms) return Math.Min(Math.Max(0, o.From + o.Ms - end), SameStepMs);
            }
            return 0;
        }

        // Tectonic Drill asks in every frame whether its sound still runs. The game has so many sources for all sounds and gives one away when they are used up, on each screen after another number
        // of sounds. The wheel whose source was given away begins its sound anew: 3.3 s after the first, in the frame of four other sounds (46.0 s). Only if a wheel of that throw was still there and
        // ended about there: it had met somebody and stood. A Twister asks for its hum in every step as well (PlayIfNotPlaying): 2.1 s after the first, among some twenty other sounds
        // (moments-random-fight 2026-12-31_02-17-51, 121.5 s).
        private bool WheelSoundTakenUpAgain(Recording game, string name, Rec sound)
        {
            const int LongestMs = 10000, FirstSoundMs = 100;
            const double AtIt = 1.5;
            string? of = name == "Drill" ? "UseEarthWheel" : name == "TornadoLoop" ? "UseTwister" : null;
            if (of == null || sound.F.Length < 5 || sound.F[4] != "1") return false;
            return Between(game.InOrder("atk"), sound.T - LongestMs, sound.T - SameStepMs).Any(a => a.F[1] == of && EndOf(game, a) is { } went && went.T > sound.T
                && Math.Abs(went.Num(0) - sound.Num(1)) <= AtIt && Math.Abs(went.Num(1) - sound.Num(2)) <= AtIt
                && Between(game.InOrder("snd"), a.T, a.T + FirstSoundMs).Any(first => first.F[0] == name && first.F[4] == "1"));
        }
    }
}
