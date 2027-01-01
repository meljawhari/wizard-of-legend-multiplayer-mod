using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // The ice wave of a frost lancer, judged as a whole (item WAVEPIECES). The game makes its six pieces at once, switches them off and then on one after another. Whether the recorder ever sees the first
    // of them off is by the frame, so how long one piece "was there" (0.0 or 1.6 s) says nothing: over 109 recordings of 2026-12-30 and 31 the first came up within 22 ms on hosts and on guests alike,
    // and was seen off in 126 of 169 waves here and in 49 of 182 there. What counts is which pieces came up, where and until when. Lancers strike in pairs and no owner stands in the record,
    // so a wave is followed from piece to piece (rooms-ice-1 at 120 pictures a second, 2026-12-31_22-57-55, 172.6 s: two waves that cross).
    internal sealed partial class Comparer
    {
        private const string LancersWave = "FrostLancerIceWave";

        private static bool IsLancersWave(Rec r) => r.F.Length > 1 && r.F[1] == LancersWave;

        private void LancerWaves()
        {
            double limit = _rules["atk"].Distance;
            // A recording from before this record has none, and says nothing.
            if (_host.Of("again").Count == 0 || _guest.Of("again").Count == 0) return;
            List<Rec> hostMade = _host.Of("atk").FindAll(IsLancersWave), guestMade = _guest.Of("atk").FindAll(IsLancersWave);
            var theirs = Followed(_guest.Of("again").FindAll(IsLancersWave));
            foreach (var ours in Followed(_host.Of("again").FindAll(IsLancersWave)))
            {
                var there = Partner(ours[0], theirs);
                if (there != null) theirs.Remove(there);
                long from = there == null ? ours[0].T : Math.Min(ours[0].T, there[0].T), to = there == null ? ours[^1].T : Math.Max(ours[^1].T, there[^1].T);
                if (!Judged(ours[0], from, to)) continue;
                if (there == null)
                {
                    // One that was never made there is a missing strike, which AttacksMissing tells.
                    if (guestMade.Exists(a => Begins(ours[0], a))) Report("again", from, $"wave {LancersWave} had {ours.Count} pieces on the host and 0 on the guest");
                    continue;
                }
                var off = ours.Zip(there, (a, b) => (Piece: a, By: Apart(a, b))).FirstOrDefault(p => p.By > limit);
                if (off.Piece != null)
                    Report("again", off.Piece.T, string.Format(CultureInfo.InvariantCulture, "wave {0}: piece {1} came up {2:0.0} units from the host's (limit {3:0.0})", LancersWave, off.Piece.F[PieceField], off.By, limit));
                long went = ours[^1].T - ours[0].T, here = there[^1].T - there[0].T;
                if (Math.Abs(ours.Count - there.Count) > MayLack) Report("again", from, $"wave {LancersWave} had {ours.Count} pieces on the host and {there.Count} on the guest");
                else if (Math.Abs(went - here) > EndedMs) Report("again", from, $"wave {LancersWave} went on for {Words.Sec(went)} on the host and for {Words.Sec(here)} on the guest");
            }
            foreach (var one in theirs)
                if (Judged(one[0], one[0].T, one[^1].T) && hostMade.Exists(a => Begins(one[0], a)))
                    Report("again", one[0].T, $"wave {LancersWave} had 0 pieces on the host and {one.Count} on the guest");
        }

        private bool Judged(Rec first, long from, long to) =>
            Time.Steady(from, AloneMs) && !By(first, InSlowMotion(from, to), "WaveInSlowMotion") && !By(first, InALongFrame(from, to), "WaveThroughALongFrame");

        private bool Begins(Rec first, Rec made) => Math.Abs(first.T - made.T) <= BegunMs && Far(first, 2, made, 2) <= EndedApart;

        private static List<Rec>? Partner(Rec first, List<List<Rec>> waves) =>
            waves.Where(w => Math.Abs(w[0].T - first.T) <= BegunMs && Far(first, 2, w[0], 2) <= EndedApart).OrderBy(w => Far(first, 2, w[0], 2)).FirstOrDefault();

        /// <summary>Each piece goes to the wave that has the one before it and leads nearest to its place. A wave goes straight on from its first two pieces.</summary>
        private static List<List<Rec>> Followed(List<Rec> pieces)
        {
            const double LongestStep = 2.5, FarthestAside = 6;
            var waves = new List<List<Rec>>();
            foreach (var r in pieces)
            {
                int nth = (int)r.Num(PieceField);
                var its = nth <= 1 ? null : waves.Where(w => (int)w[^1].Num(PieceField) == nth - 1 && r.T - w[^1].T <= BegunMs && OffTheWay(w, r) <= (w.Count < 2 ? LongestStep : FarthestAside))
                    .OrderBy(w => OffTheWay(w, r)).FirstOrDefault();
                if (its == null) waves.Add(new List<Rec> { r });
                else its.Add(r);
            }
            return waves;

            static double OffTheWay(List<Rec> wave, Rec r)
            {
                if (wave.Count < 2) return Far(wave[0], 2, r, 2);
                double On(int i) => wave[0].Num(i) + (wave[1].Num(i) - wave[0].Num(i)) * wave.Count;
                return Math.Sqrt(Math.Pow(On(2) - r.Num(2), 2) + Math.Pow(On(3) - r.Num(3), 2));
            }
        }
    }
}
