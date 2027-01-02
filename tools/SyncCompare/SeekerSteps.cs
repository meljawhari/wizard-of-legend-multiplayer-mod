using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A seeker's roll makes its sound by itself, as an event of the picture (PlaySeekerAudio; a wind seeker's only every other time). On a guest a seeker goes off when the
        // host's word comes, so in its last moment one of the two screens may get to one event more. Three ways, all on record (the third: StruckAsItsStepWasDue):
        // it was there longer than the other one ever was (helpers 2026-12-29_04-53-58, 135.0 s: 380 ms after it came, the host's went after 349), or
        // it turned once more and was gone before that could be told (helpers 2026-12-29_11-56-16, 135.0 s).
        private static readonly string[] StepsOfSeekers = { "WindCircle", "FlameLight", "EarthPebbleShort", "IceSeeker", "SparkLoopShort" };

        // A guest puts its seeker where the host's went off before it goes off itself (SeekerSync.StandAsOnHost), so there the end lies further on than the sound did, by the way that it flies in that
        // time: 0.54 units in 26 ms (helpers-1 2026-12-31_10-28-29, 39.6 s).
        // Why: above StepsOfSeekers. Only in the last 60 ms of a seeker that both screens have, and only its rolling sound.
        private bool LastStepOfASeeker(Rec sound, bool onHost)
        {
            const int EndsMs = 60, FrameMs = 20, TogetherMs = 250;
            const double AtIt = 0.5, FliesASecond = 10;
            if (Array.IndexOf(StepsOfSeekers, sound.F[0]) < 0) return false;
            var (here, there) = onHost ? (_host, _guest) : (_guest, _host);
            return Between(here.InOrder("went"), sound.T, sound.T + EndsMs).Any(end =>
            {
                if (!end.Key.StartsWith("m", StringComparison.Ordinal) || !end.Key.Contains("Seeker")) return false;
                double most = AtIt + (onHost ? 0 : FliesASecond * (end.T - sound.T) / 1000);
                if (Math.Abs(end.Num(0) - sound.Num(1)) > most || Math.Abs(end.Num(1) - sound.Num(2)) > most) return false;
                bool Is(Rec min) => "m" + min.F[0] + "." + min.Key == end.Key;
                var came = here.InOrder("min").LastOrDefault(m => Is(m) && m.T <= sound.T);
                var otherCame = came == null ? null : there.InOrder("min").FirstOrDefault(m => Is(m) && Math.Abs(m.T - came.T) <= TogetherMs);
                var otherEnd = otherCame == null ? null : there.InOrder("went", end.Key).FirstOrDefault(w => w.T >= otherCame.T);
                if (came == null || otherCame == null || otherEnd == null) return false;
                if (StruckAsItsStepWasDue(sound, here, end, there, otherEnd)) return true;
                if (sound.T - came.T > otherEnd.T - otherCame.T) return true;
                // Or in the very picture in which the other one went off: the step or the touch came first in it (clear-view-versus-who 2027-01-02_03-41-23, 80.5 s: 297 ms after it came and gone in
                // the next picture, and the host's went off after 299).
                if (sound.T - came.T > otherEnd.T - otherCame.T - FrameMs && end.T - sound.T <= FrameMs) return true;
                return Between(here.InOrder("pic"), sound.T, end.T + FrameMs).Any(r => r.Key.StartsWith("h", StringComparison.Ordinal) && TurnedInItsRoll(here, r)
                    && sound.T >= new Shown(r).Began && end.T - r.T <= FrameMs
                    && !there.InOrder("pic", r.Key).Exists(p => p.T <= otherEnd.T + FrameMs && TurnedInItsRoll(there, p)));
            });
        }

        // A wind seeker's step comes 26 to 36 ms after it turned to its target (47 of them in the runs kept since 29 December, on both screens). One that strikes about then has had the picture
        // with the step or has not, by one picture: struck 40 ms after its turn the host's had sounded it, 8 ms before, and the guest's after 41 ms had not (helpers-1 2026-12-31_21-06-25, 40.5 s).
        // The picture of that last roll is in no record, for the seeker is gone. But it began as the one before ended, and who struck is known by its number on both screens.
        private static bool StruckAsItsStepWasDue(Rec sound, Recording here, Rec end, Recording there, Rec otherEnd)
        {
            const int StepFromMs = 24, StepToMs = 40, StruckMs = 50, FrameMs = 20;
            if (sound.F[0] != "WindCircle") return false;
            return Between(here.InOrder("hst"), end.T - FrameMs, end.T).Any(dead =>
            {
                if (dead.F[0] != "Dead" || !(TurnedLast(here, dead) is long turned) || sound.T < turned + StepFromMs || sound.T > turned + StepToMs || dead.T > turned + StruckMs) return false;
                var otherDead = Between(there.InOrder("hst"), otherEnd.T - FrameMs, otherEnd.T).FirstOrDefault(d => d.Key == dead.Key && d.F[0] == "Dead");
                return otherDead != null && TurnedLast(there, otherDead) is long otherTurned && otherDead.T >= otherTurned + StepFromMs && otherDead.T <= otherTurned + StruckMs;
            });
        }

        // When a helper that dies began the picture that nobody recorded. Null: no roll before it is known.
        private static long? TurnedLast(Recording game, Rec dead)
        {
            var before = game.InOrder("pic", dead.Key).LastOrDefault(p => p.T <= dead.T);
            return before != null && new Shown(before).Clip == "Roll" ? before.T : null;
        }

        // This roll began as another one of the same seeker ended.
        private static bool TurnedInItsRoll(Recording game, Rec picture)
        {
            var roll = new Shown(picture);
            return roll.Clip == "Roll" && game.InOrder("pic", picture.Key).Exists(p => p.T < picture.T && game.SameFrame(p.T, roll.Began) && new Shown(p).Clip == "Roll");
        }
    }
}
