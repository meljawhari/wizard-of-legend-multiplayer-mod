using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The ball of a Water Dash strikes seven times by its own clock, one every 62.5 ms, and goes out with the last. A strike at a wall splashes and sparks (WaterBallProjectile.FixedUpdate,
        // hitWall). In the ice boss's hall it comes to the wall in the very step of its last strike, and which of the two is first is each screen's luck: moments-2 2026-12-30_13-18-06,
        // 36.7 and 41.1 s (ended at 11.71 without a splash on the host, at 11.90 with one on the guest; in the same test it is the other way round between two guests). It bursts in the next
        // picture on every screen, and nobody is hit by it. So one splash is let pass on the screen whose ball came further, if the other one's flew as long and was less than a step behind.
        // A Water Ball that is held and let go strikes from its first touch on, one beat every 62.5 ms counted in the steps of the physics, until its flight is over. That is another clock, asked
        // in every picture (Projectile.Update). In moments-random 2026-12-30_16-17-16, 61.5 s, the sixth beat after the touch was due after 375 ms: the host's flight ended after 368, those of
        // the guests after 380 and 410. (The mod's own part in the 410 is repaired: ArcanaMeets.FliesAsLong.) Only the host's strikes hurt. So one strike more is let pass, if the end of both
        // flights lies within two frames of that beat and all other strikes of the flight are there. Its burst at the end is four more on every screen.
        private readonly Dictionary<Rec, Rec> _ballBeats = new Dictionary<Rec, Rec>();

        private bool LastBeatOfAWaterBall(Rec attack, bool onHost)
        {
            const string Strike = "UseWaterBall", Ball = "WaterBall";
            const int BurstAtEnd = 4, LeastTouches = 3, TwoFramesMs = 40;
            const double BeatMs = 62.5;
            if (attack.F[1] != Strike) return false;
            var (here, there) = onHost ? (_host, _guest) : (_guest, _host);
            var pairs = Pairing.InOrder(Balls(here), Balls(there), r => r.T, _rules["prj"].WithinMs);
            var (mine, its) = pairs.Find(p => p.Item1.T <= attack.T && End(here, p.Item1) is { } end && attack.T <= end.T);
            if (mine == null || its == null || End(here, mine) is not { } over || End(there, its) is not { } itsOver) return false;
            List<Rec> more = StrikesOf(here, attack.F[0], mine, over), less = StrikesOf(there, attack.F[0], its, itsOver);
            int beats = less.Count - BurstAtEnd; // the touch and those after it
            if (more.Count != less.Count + 1 || beats < LeastTouches) return false;
            double due = beats * BeatMs;
            if (Math.Abs(itsOver.T - less[0].T - due) > TwoFramesMs || Math.Abs(over.T - more[0].T - due) > TwoFramesMs) return false;
            if (_ballBeats.TryGetValue(mine, out var one)) return ReferenceEquals(one, attack);
            _ballBeats[mine] = attack;
            return true;

            List<Rec> Balls(Recording game) => game.InOrder("prj").Where(r => r.F[0] == attack.F[0] && r.F[1] == Ball).ToList();
            static Rec? End(Recording game, Rec ball) => game.InOrder("went", "p" + ball.Key).Find(w => w.T >= ball.T);
            // Its attack is written down in the picture in which the ball is made, too, just before or after its own line.
            static List<Rec> StrikesOf(Recording game, string wizard, Rec ball, Rec end) =>
                game.InOrder("atk").Where(a => a.F[0] == wizard && a.F[1] == Strike && a.T > ball.T && !game.AtMostAFrame(ball.T, a.T) && a.T <= end.T).ToList();
        }

        // A mage's fifth fireball was due on the host just as its game stood still for 109 ms, and in that frame it went on to its next state. The guest's copy made the ball by its own clock, and the
        // news of that state burst it 2 ms later, in the same frame (last-shots-2 2026-12-30_22-20-53, 57.1 s): it was in no picture. Only if the ball was gone with that frame, and if the copy
        // went over to what the host's was in by then, and only for the balls that the host's had not made in that attack. One that stays for a picture is a difference.
        private bool MadeAsTheNewsOfItsEndCame(Rec made)
        {
            const double AtIt = 0.1;
            if (made.Kind == "atk") // it names no owner: by the shot of that moment and place
                return made.F[0] == "-" && _guest.OfItsFrame(_guest.InOrder("prj"), made.T).Any(shot => Off(shot, 2, made, 2) <= AtIt && MadeAsTheNewsOfItsEndCame(shot));
            if (made.Kind != "prj" || !made.F[0].StartsWith('e') || EndOf(_guest, made) is not { } end || !_guest.AtMostAFrame(made.T, end.T)) return false;
            List<Rec> here = _guest.InOrder("est", made.F[0][1..]), there = _host.InOrder("est", made.F[0][1..]);
            int g = here.FindIndex(r => r.T >= made.T);
            if (g < 1 || _guest.DrewBetween(made.T, here[g].T)) return false;
            int h = there.FindLastIndex(r => r.T <= here[g].T);
            return h >= 1 && there[h].F[0] == here[g].F[0] && there[h - 1].F[0] == here[g - 1].F[0] && here[g].T - there[h].T <= LongestTripMs
                && ShotsIn(_guest, here[g - 1].T, made.T) > ShotsIn(_host, there[h - 1].T, there[h].T);

            int ShotsIn(Recording game, long from, long to) => Between(game.InOrder("prj"), from, to).Count(r => r.F[0] == made.F[0] && r.F[1] == made.F[1]);
        }

        private bool SplashOfTheLastBeat(string name, Rec sound, bool onHost)
        {
            const string Splash = "ImpactWater", Ball = "WaterBall";
            const double AtIt = 0.1, OneStep = 0.5, SameStart = 0.5;
            const double StepOfTheDash = 0.39, StepOfTheBall = 0.25;
            const int TogetherMs = 250, SameLifeMs = 40, TwoBeatsMs = 100;
            if (name != Splash) return false;
            var (here, there) = onHost ? (_host, _guest) : (_guest, _host);
            return here.InOrder("prj").Any(ball =>
            {
                if (ball.F[1] != Ball || ball.T > sound.T || EndOf(here, ball) is not { } end || end.T < sound.T || !here.AtMostAFrame(sound.T, end.T) || Off(end, 0, sound, 1) > AtIt) return false;
                // the strike before it was at the wall already: then the other screen's should have had one too
                if (here.InOrder("snd").Any(s => s.F[0] == Splash && s.T < sound.T && sound.T - s.T <= TwoBeatsMs && Off(s, 1, sound, 1) <= AtIt)) return false;
                var other = there.InOrder("prj").Where(o => o.F[1] == Ball && o.F[0] == ball.F[0] && Math.Abs(o.T - ball.T) <= TogetherMs && Off(o, 2, ball, 2) <= SameStart)
                    .OrderBy(o => Math.Abs(o.T - ball.T)).FirstOrDefault();
                if (other == null || EndOf(there, other) is not { } its || Math.Abs(its.T - other.T - (end.T - ball.T)) > SameLifeMs) return false;
                // A stun cut the dash short just after it began. The ball flies from where the dash leaves the wizard, and a step of the dash (39 units a second, so 0.39) had come before the stun on one screen only.
                // With one of the ball (0.25) that is more than the two of the ball that OneStep allows (cut-place-versus+fps120 2027-01-01_09-11-17, 58.4 s: 0.54). Splash and spark must both be here and no spark there.
                if (Off(its, 0, end, 0) > OneStep)
                    return Off(its, 0, end, 0) <= StepOfTheDash + StepOfTheBall && Off(its, 0, ball, 2) < Off(end, 0, ball, 2)
                        && CutAtOnce(here, ball) && CutAtOnce(there, other) && Sparked(here, end, sound.T) && !Sparked(there, its, its.T - SameLifeMs);
                if (Off(its, 0, ball, 2) < Off(end, 0, ball, 2)) return true;
                // It came as far, and the wall was asked only after its last strike (moments-2 2027-01-01_02-37-51, 59.1 s: both ended at 11.94). The game makes the splash and a spark in one go,
                // so both must be there on the one screen and both be missing on the other: with a spark and no splash the sound was lost.
                return Off(its, 0, ball, 2) <= Off(end, 0, ball, 2) + AtIt && Sparked(here, end, sound.T) && !Sparked(there, its, its.T - SameLifeMs);
            });

            // A whole Water Dash takes 130 ms and more.
            static bool CutAtOnce(Recording game, Rec ball)
            {
                const int JustBegunMs = 30;
                var states = game.InOrder("wst", ball.F[0][1..]);
                int dash = states.FindLastIndex(s => s.T <= ball.T && s.F[0] == "WaterDash");
                return dash >= 0 && dash + 1 < states.Count && states[dash + 1].T >= ball.T && states[dash + 1].T - states[dash].T <= JustBegunMs;
            }

// The spark comes with the splash, and at 120 pictures a second that is the picture before the one in which the ball is gone. So: from the splash on here, in the last two pictures there.
            static bool Sparked(Recording game, Rec end, long from) => Between(game.InOrder("cos"), from, end.T + 5).Any(c => c.F[0] == "HitSparkEmitter" && Off(c, 1, end, 0) <= AtIt);

            static Rec? EndOf(Recording game, Rec shot) => game.InOrder("went", "p" + shot.Key).Find(w => w.T >= shot.T);
        }
    }
}
