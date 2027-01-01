using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What a random run of moments showed (moments-random 2026-12-29_11-49-32), each with its cause in the recordings.
    internal sealed partial class Comparer
    {
        // What a ghost shows over itself. The own ghost may be 1.5 units ahead of the host's (Spectate.OwnGhostSlack), and that one goes on between two words about it: 2.0 units
        // as it was on its way to another wizard (121.6 s). Only while somebody has fallen.
        private static readonly string[] GhostSays = { "AwwYis", "Heart", "Hum", "Laugh", "No" };

        private bool OverAGhostOnItsWay(Rec h, Rec g)
        {
            const int FallenMs = 60000;
            const double SlackAndAStep = 2.5;
            return h.Kind == "cos" && Array.IndexOf(GhostSays, h.F[0]) >= 0 && Math.Sqrt(Math.Pow(h.Num(1) - g.Num(1), 2) + Math.Pow(h.Num(2) - g.Num(2), 2)) <= SlackAndAStep
                && new[] { _host, _guest }.All(game => Between(game.InOrder("cos"), h.T - FallenMs, h.T).Any(c => c.F[0].StartsWith("Ghost.", StringComparison.Ordinal)));
        }

        // A summoned archer drew its bow and was gone 13 ms later on the host, before it showed where it aims; the guests heard of it a frame after their line had come (99.2 s).
        // Only a helper whose last picture on the host was no longer than a glimpse, and that neither screen has shown since.
        private bool AimOfAHelperThatWasGoneAtOnce(Rec line)
        {
            if (line.Kind != "warn" || !line.F[0].StartsWith('e')) return false;
            string its = "h" + line.F[0].Substring(1);
            long within = _rules["est"].WithinMs, glimpse = _rules["est"].GlimpseMs;
            var last = _host.InOrder("pic", its).LastOrDefault();
            return last != null && last.Num(4) < glimpse && Math.Abs(last.T - line.T) <= within
                && !_guest.InOrder("pic", its).Exists(r => r.T > line.T + glimpse) && !new[] { _host, _guest }.Any(game => game.InOrder("move", its).Exists(r => r.T > line.T + within));
        }

        // The signature Water Ball strikes every 62.5 ms from its first touch (WaterBallProjectile.hitDelay) and bursts into four as its flight is over, which is another clock.
        // The host's burst 8 ms before its eighth strike was due; the guests' came in the very frame of the burst (53.2 s). Only the strike in the frame of the guest's burst,
        // only if the host's struck once less, and only if the next one was not due yet as it burst there.
        private bool StruckOnceMoreAsItBurst(Rec strike)
        {
            const int NextMs = 150;
            const double BeatMs = 62.5;
            if (strike.Kind != "atk" || strike.F[1] != "UseWaterBall") return false;
            // Its strikes one by one, and then the burst.
            (List<Rec> Beats, List<Rec> Burst)? Ball(Recording game, long near, int within, int inBurst)
            {
                var all = game.InOrder("atk").Where(r => r.F[0] == strike.F[0] && r.F[1] == strike.F[1]).ToList();
                int at = all.FindIndex(r => Math.Abs(r.T - near) <= within && all.Count(o => o.T >= r.T && game.SameFrame(r.T, o.T)) == inBurst);
                if (at < 1) return null;
                int first = at;
                while (first > 0 && all[first].T - all[first - 1].T <= NextMs) first--;
                return (all.GetRange(first, at - first), all.GetRange(at, inBurst));
            }
            const int Burst = 4;
            if (Ball(_guest, strike.T, 0, Burst + 1) is not { } here || !ReferenceEquals(here.Burst[0], strike)) return false;
            return Ball(_host, strike.T, _rules["atk"].WithinMs, Burst) is { } there && there.Beats.Count > 0 && there.Beats.Count == here.Beats.Count
                && there.Beats[0].T + there.Beats.Count * BeatMs > there.Burst[0].T;
        }

        // A test puts an enemy elsewhere at once, and the guests' copy goes there in some frames (Moves.cs). A knight went so through ice that a guest had left on the floor,
        // and was hit on both guests' screens (176.9 s). Its health is the host's. Only the spark of such a hit, and only if the host's was not hit.
        // The same for a wizard of another player that the test puts elsewhere (versus).
        private bool HitOnItsWayToWhereItWasPut(Rec spark)
        {
            const int GlidesMs = 300;
            if (spark.Kind != "cos" || spark.F[0] != "HitSparkEmitter") return false;
            return _guest.OfItsFrame(_guest.InOrder("hit"), spark.T).Any(hit => hit.Key != "w" + _guest.Slot
                && _host.InOrder("apart", hit.Key[0] == 'w' ? "wizard" : "put").Any(put => hit.Key[1..] == put.Num(0).ToString("0") && put.T <= spark.T && put.T >= spark.T - GlidesMs
                    && !Between(_host.InOrder("hit", hit.Key), put.T, spark.T + GlidesMs).Any()));
        }
    }
}
