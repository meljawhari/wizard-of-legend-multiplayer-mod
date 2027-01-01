using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // The pieces of a wave and what strikes once more (record "again": owner, name, place, number of the piece), judged where it is surely the same wave: the only one of its owner and name within
    // 1.5 s, begun within 0.3 s on both screens. Until then each piece looked for one of its number within the time of a strike, and 12 rows in 60 whole runs of 2026-12-31 were none of a fault:
    // four waves in slow motion or beside a long frame, the last piece of a cast that a blow or its own end stopped, a refused one, and an ice wave that hunts a wizard (item WAVEPIECES).
    internal sealed partial class Comparer
    {
        private const int PieceField = 4, MayLack = 1;

        // They come up where each screen shows whom they hunt (InReach.cs of the mod): moments-random-versus 2026-12-31_15-08-59, 66.4 s, 1.7 units.
        private static readonly HashSet<string> _huntingWaves = new HashSet<string> { "SummonIceWave" };

        // It goes on at a third of its speed at each target that cannot be carried off, and arcana-meets makes the host miss one on purpose: the guest's slows down there and takes it back
        // (ArcanaMeets.cs; arcana-meets-2 2026-12-31_12-46-23, 491.8 s: 2.7 units). That the slowing is the host's is what that test asks.
        private static readonly HashSet<string> _slowingWaves = new HashSet<string> { "UseDragonStomp" };

        private void WavePieces()
        {
            if (_host.Of("again").Count == 0 || _guest.Of("again").Count == 0) return;
            double limit = _rules["atk"].Distance;
            foreach (var (_, host, guest) in Groups("again", r => r.F[0] + " " + r.F[1]))
            {
                if (IsLancersWave((host.Count > 0 ? host : guest)[0])) continue; // LancerWaves
                var theirs = Waves(guest);
                foreach (var ours in Waves(host))
                {
                    long at = ours[0].T;
                    var near = theirs.FindAll(v => Math.Abs(v[0].T - at) <= AloneMs);
                    if (near.Count != 1 || Math.Abs(near[0][0].T - at) > BegunMs || !Time.Steady(at, AloneMs)) continue;
                    var there = near[0];
                    string name = $"wave {ours[0].F[1]}{(ours[0].F[0] == "-" ? "" : " of " + ours[0].F[0])}";
                    long from = Math.Min(at, there[0].T), to = Math.Max(ours[^1].T, there[^1].T);
                    foreach (var piece in ours)
                    {
                        var same = there.FindAll(x => x.F[PieceField] == piece.F[PieceField]);
                        if (same.Count == 0 || same.Min(x => Apart(piece, x)) is var off && off <= limit) continue;
                        if (By(piece, _huntingWaves.Contains(piece.F[1]), "PieceOfAHuntingWave") || By(piece, _slowingWaves.Contains(piece.F[1]), "PieceOfASlowingWave")) continue;
                        Report("again", piece.T, string.Format(CultureInfo.InvariantCulture, "{0}: piece {1} came up {2:0.0} units from the host's (limit {3:0.0})", name, piece.F[PieceField], off, limit));
                        break; // once a wave
                    }
                    int hosts = Numbers(ours), guests = Numbers(there);
                    if (Math.Abs(hosts - guests) <= MayLack || By(ours[0], InSlowMotion(from, to), "WaveInSlowMotion") || By(ours[0], InALongFrame(from, to), "WaveThroughALongFrame")
                        || By(ours[0], CutShort(ours[0].F[0], from, to), "WaveCutShort")
                        || By(ours[0], WaveAheadOfHeldNews(ours, there))
                        || By(ours[0], _huntingWaves.Contains(ours[0].F[1]), "PieceOfAHuntingWave")) continue;
                    Report("again", at, $"{name} had {hosts} pieces on the host and {guests} on the guest");
                }
            }

            static int Numbers(List<Rec> wave) => wave.Select(r => r.F[PieceField]).Distinct().Count();

            // From the first to the last with no gap, and with no other wave before or behind. After a silence a piece of a lower number begins another cast: two Dragon Stomps 1.507 s apart on the host
            // and 1.500 on the guest were two waves there and one here, "10 pieces on the host and 12 on the guest" (spells-earth+fps120 2026-12-31_21-57-32, 219.4 s).
            static List<List<Rec>> Waves(List<Rec> all)
            {
                var waves = new List<List<Rec>>();
                foreach (var r in all)
                {
                    if (waves.Count == 0 || r.T - waves[^1][^1].T is var silent && (silent > AloneMs || silent > BegunMs && r.Num(PieceField) < waves[^1][^1].Num(PieceField))) waves.Add(new List<Rec>());
                    waves[^1].Add(r);
                }
                return waves;
            }
        }

        // Its wizard was struck, or the guest took back what the host had refused: both screens stop where they are.
        private bool CutShort(string owner, long from, long to)
        {
            const int NewsMs = 300;
            if (!owner.StartsWith('w')) return false;
            return new[] { _host, _guest }.Any(game => Between(game.InOrder("blow", owner[1..]), from - NewsMs, to + NewsMs).Any()
                || new[] { "gone", "back" }.Any(kind => Between(game.InOrder(kind), from - NewsMs, to + NewsMs).Any(r => r.Key == owner)));
        }
    }
}
