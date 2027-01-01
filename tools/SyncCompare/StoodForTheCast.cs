using System;
using System.Collections.Generic;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The own stun of a player was over a tenth of a second later than the host's, and the player had pressed two buttons by then. The host's wizard dashed that much sooner, and the
        // second cast begins there only when its player's own screen has begun it: until then it stands. On its player's screen the one follows the other (stun-edge-versus
        // 2026-12-30_13-33-51, 46.2, 52.2 and 58.1 s: 120 to 150 ms, ahead by 110; the step two-buttons). Nobody can tell the host of that cast sooner. Only if all that they did since the
        // same blow is the same, the host's was ahead before it stood, and it stood no longer than that and the way of the news. On its player's screen the slide can last a picture longer than
        // the host's, and the cast comes that much later (2026-12-30_16-26-56, 28.6 s: 133 ms = 91 ahead, 17 of the slide, 25 of the news). That much is counted, of one picture at most.
        // How far it was ahead is also said by the time from the blow to the dash on each screen, and that needs no common clock. The clocks of two recordings can lie a frame or two apart:
        // it was ahead by 54 ms and the news took 78, or by 83 and 49 (2026-12-30_21-04-14, 40.7 s). And the news of the cast needs up to three frames: it goes out in the frame after
        // the cast, is read in the host's next one, and the wizard casts in that or in the one after it. 64 tries of 30 December without any clock: 39 of 25 to 37 ms, 17 of 40 to 52, 8 of 58 to 77.
        private bool StoodUntilItsPlayersCastCame(List<Rec> there, Rec stood, List<Rec> here)
        {
            const int LongestMs = 250;
            if (stood.Key != _guest.Slot.ToString() || stood.F[0] != "Idle") return false;
            int i = IndexIn(there, stood);
            if (i < 1 || i + 1 >= there.Count) return false;
            var (next, before) = (there[i + 1], there[i - 1]);
            if (next.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall" or "Idle" or "Run") return false;
            double news = RoundTrip(next.T) + Math.Max(TwoFramesMs, _host.LongestFrame(stood.T, next.T) + _guest.LongestFrame(stood.T, next.T)); // a frame of each
            int own = here.FindLastIndex(r => r.F[0] == next.F[0] && r.T <= next.T && next.T - r.T <= LongestMs);
            if (own < 1 || here[own - 1].F[0] != before.F[0]) return false;
            // A dash and its slide are one way: a picture that the one is shorter the other is longer (21-04-14, 40.7 s: 132 + 266 ms, the host's 150 + 247).
            int way = before.F[0] == "PlayerSlide" && i > 1 && own > 1 && there[i - 2].F[0] == "Dash" && here[own - 2].F[0] == "Dash" ? 2 : 1;
            long ahead = here[own - way].T - there[i - way].T;
            long slide = here[own].T - here[own - way].T - (stood.T - there[i - way].T);
            if (slide > _guest.LongestFrame(here[own - way].T, here[own].T) + 1) return false; // written in whole milliseconds
            for (int a = i - 1, b = own - 1; a >= 0 && b >= 0 && there[a].F[0] == here[b].F[0]; a--, b--)
                if (there[a].F[0] == "Hurt")
                {
                    double word = news + Math.Max(TwoFramesMs / 2, _guest.LongestFrame(here[own].T, next.T));
                    long byBlow = Math.Max(ahead, here[own - way].T - here[b].T - (there[i - way].T - there[a].T));
                    return byBlow > 0 && Math.Abs(there[a].T - here[b].T) <= news && next.T - here[own].T - (byBlow - ahead) <= word
                        && next.T - stood.T <= Math.Min(LongestMs, byBlow + Math.Max(0, slide) + word);
                }
            return false;
        }

        // A fireball draws its trail of smoke 0.07 s after it was made, if it has struck nobody by then. The same step holds back the host's answer to a press, but not its places: the own
        // wizard is led after the host's until its dash is repeated, and so its ball began 0.5 units further on. It struck the same dummy after 82 ms, the host's after 132 (stun-edge
        // 2026-12-30_16-25-16, 46.8 s). In a game the answer and the places come in one message. Only for that ball, in that step, and if both strike the same one first.
        private bool TrailOfABallThatBeganBehind(Rec smoke)
        {
            const string Held = "the host's word on a press is heard late";
            const int DueMs = 70, StepMs = 2000, SameBallMs = 250, LatestMs = 120, HitMs = 100;
            const double AtTheBall = 0.1, LeastOff = 0.25, MostOff = 1;
            if (smoke.F[0] != "SmokeEmitter") return false;
            var said = _guest.InOrder("apart").FindLast(r => r.Key == "step" && r.F.Length > 2 && r.F[1] == "1" && r.F[2] == Held && r.T <= smoke.T && smoke.T - r.T <= StepMs);
            if (said == null) return false;
            string who = "w" + said.F[0];
            bool IsBall(Rec r) => r.F[0] == who && r.F[1] == "Fireball";
            var ball = _host.Of("prj").FindLast(r => IsBall(r) && r.T <= smoke.T && smoke.T - r.T <= LatestMs && Math.Abs(r.Num(2) - smoke.Num(1)) <= AtTheBall && Math.Abs(r.Num(3) - smoke.Num(2)) <= AtTheBall);
            var its = ball == null ? null : _guest.Of("prj").Find(r => IsBall(r) && Math.Abs(r.T - ball.T) <= SameBallMs);
            if (ball == null || its == null) return false;
            double off = Math.Sqrt(Math.Pow(ball.Num(2) - its.Num(2), 2) + Math.Pow(ball.Num(3) - its.Num(3), 2));
            if (off < LeastOff || off > MostOff) return false;
            Rec? First(Recording of, long from) => of.InOrder("hit").Find(r => r.T >= from && r.F[2] == who);
            var (there, here) = (First(_host, ball.T), First(_guest, its.T));
            return there != null && here != null && there.Key == here.Key && here.T - its.T <= DueMs + _guest.LongestFrame(its.T, here.T)
                && there.T >= smoke.T && there.T - smoke.T <= HitMs;
        }
    }
}
