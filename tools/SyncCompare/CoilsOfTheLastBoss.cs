using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The coils that the last boss throws (MortalCoilProjectile) belong to his body and come back to him. They end with the attack: as he leaves it, or as he dies.
    internal sealed partial class Comparer
    {
        private const string Coil = "MortalCoilProjectile", LastBoss = "FinalBoss";
        private const int CoilEndsMs = 35;          // the end of a shot is written down a picture after its sound, its sound up to a picture after the state
        private const double CoilsPlace = 0.05;     // sound and end of one coil, and its start on the two screens

        // He turned from the left in the picture in which he left the attack, and the host's coils ended mirrored at his body, on the side to which none of them flew (boss-sync-last2
        // 2027-01-01_14-31-21, 11.2 s: 10.7 to 28.2 units from the guest's, mirrored at his place within 0.64, in height within 0.34). Their sounds are heard there, and sparks are seen; nobody is hurt by it.
        // That his body turned over with the coils on it is read from the places: no picture of it is on record. Only if all of that is in both recordings.
        private bool CoilsMirroredAsTheLastBossTurned(Rec h, Rec g)
        {
            const double MirroredWithin = 0.7, HeightWithin = 0.5;
            if (h.F[0] != "EnemyDead" || g.F[0] != h.F[0] || Math.Abs(h.Num(2) - g.Num(2)) > HeightWithin) return false;
            if (CoilThatEnded(_host, h) is not { } hosts || CoilThatEnded(_guest, g) is not { } guests || hosts.F[0] != guests.F[0] || !IsOfTheLastBoss(hosts)) return false;
            string boss = hosts.F[0][1..];
            if (TurnedAsHeLeft(_host, boss, h.T) is not { } at || TurnedAsHeLeft(_guest, boss, g.T) == null) return false;
            double there = h.Num(1) - at, here = g.Num(1) - at, from = guests.Num(2) - at;
            return Math.Abs(there + here) <= MirroredWithin && here * from > 0 && there * from < 0;

            // Where he stood then; null: he did not leave such an attack in that picture, or turned neither from the left nor to it.
            static double? TurnedAsHeLeft(Recording game, string boss, long t)
            {
                const int State = 3, Facing = 4;
                const string Left = "3";
                var states = game.InOrder("est", boss);
                int left = states.FindLastIndex(s => s.T <= t);
                if (left < 1 || !game.AtMostAFrame(states[left].T, t) || states[left - 1].F[0] is not ("FinalBossChaosGrab" or "FinalBossSuperCoil") || states[left].F[0] == states[left - 1].F[0]) return null;
                var looks = game.InOrder("ene", boss);
                var before = looks.LastOrDefault(e => e.T < states[left].T);
                var after = looks.FirstOrDefault(e => e.T > states[left].T && e.T <= states[left].T + CoilEndsMs);
                if (before == null || after == null || before.F.Length <= Facing || after.F.Length <= Facing || before.F[State] != states[left - 1].F[0]) return null;
                return (before.F[Facing] == Left) != (after.F[Facing] == Left) ? before.Num(0) : null;
            }
        }

        // The coil whose end is heard, as it set out.
        private static Rec? CoilThatEnded(Recording game, Rec sound) => Between(game.InOrder("went"), sound.T, sound.T + CoilEndsMs)
            .Where(w => w.Key.StartsWith('p') && Far(w, 0, sound, 1) <= CoilsPlace)
            .Select(w => game.InOrder("prj", w.Key[1..]).LastOrDefault(p => p.T <= sound.T)).FirstOrDefault(p => p != null && p.F[1] == Coil);

        // He left the attack with a coil on its way, and the attack had run shorter on one screen than on the other: after somebody came back his states are shown about 0.15 s late, and a later one
        // can be less late. The same coil had flown less far there as it ended, and its sound is heard there (boss-sync-last2+fps120 2027-01-02_06-06-10, 10.8 s: set out 155 ms after the host's, ended
        // 59 ms after it, 2.9 units behind). The end of the shot is judged by how long each flew (ThingsThatLasted.cs); this is the same for its sound, which JudgedWithWhatItBelongsTo leaves to it only if both set out within 150 ms. Only the same coil by its start, on one line, as he
        // went from the same attack to the same state in that picture on both, and the one that flew shorter behind the other by no more than a coil flies in the difference and one picture.
        private bool CoilCutOnItsWayAsTheLastBossLeft(Rec h, Rec g)
        {
            if (h.F[0] != "EnemyDead" || g.F[0] != h.F[0]) return false;
            if (CoilThatEnded(_host, h) is not { } hosts || CoilThatEnded(_guest, g) is not { } guests || hosts.F[0] != guests.F[0] || !IsOfTheLastBoss(hosts) || Far(hosts, 2, guests, 2) > CoilsPlace) return false;
            if (Left(_host, h) is not { } there || Left(_guest, g) is not { } here || there != here) return false;
            long longer = (h.T - hosts.T) - (g.T - guests.T);
            return longer > 0 ? IsBehind(hosts, h, g, longer) : longer < 0 && IsBehind(hosts, g, h, -longer);

            // From which attack to what he went in that picture.
            (string From, string To)? Left(Recording game, Rec sound)
            {
                var states = game.InOrder("est", hosts.F[0][1..]);
                int to = states.FindLastIndex(s => s.T <= sound.T);
                return to < 1 || !game.AtMostAFrame(states[to].T, sound.T) || states[to - 1].F[0] is not ("FinalBossChaosGrab" or "FinalBossSuperCoil") || states[to].F[0] == states[to - 1].F[0]
                    ? null : (states[to - 1].F[0], states[to].F[0]);
            }

            static bool IsBehind(Rec start, Rec further, Rec shorter, long ms) =>
                BehindOnItsWay(start.Num(2), start.Num(3), further.Num(1), further.Num(2), shorter.Num(1), shorter.Num(2), ms);
        }

        // Whether the second end lies on the way from the start to the first one, no further back than a coil flies in that time and one picture.
        private static bool BehindOnItsWay(double fromX, double fromY, double endX, double endY, double otherX, double otherY, long ms)
        {
            const double UnitsPerMs = 0.035, BesideTheLine = 0.3;
            double way = Math.Sqrt((endX - fromX) * (endX - fromX) + (endY - fromY) * (endY - fromY));
            if (ms <= 0 || way <= 0) return false;
            double x = (endX - fromX) / way, y = (endY - fromY) / way, toX = otherX - fromX, toY = otherY - fromY, along = toX * x + toY * y;
            return Math.Abs(toX * y - toY * x) <= BesideTheLine && along >= 0 && along <= way && way - along <= UnitsPerMs * (ms + UsualFrameMs);
        }

        // He died with a coil on its way. The guest's had set out later, by the way of the news, and the death came on time: so it had flown less far (boss-sync-last3 2027-01-01_14-32-00, 19.7 s: 0.11 s
        // younger, 3.8 units). Only on the same line from the same start, and no further behind than it flies in that time and one picture.
        private bool CoilBehindAsTheLastBossDied(Pair one)
        {
            if (one.Host.Kind != "prj" || one.Host.F[1] != Coil || one.Guest.F[1] != Coil || one.Host.F[0] != one.Guest.F[0] || !IsOfTheLastBoss(one.Host) || Far(one.Host, 2, one.Guest, 2) > CoilsPlace) return false;
            if (DiedAt(_host, one.HostsEnd) is not { } there || DiedAt(_guest, one.GuestsEnd) is not { } here) return false;
            return BehindOnItsWay(one.Host.Num(2), one.Host.Num(3), one.HostsEnd.Num(0), one.HostsEnd.Num(1), one.GuestsEnd.Num(0), one.GuestsEnd.Num(1), (there - one.Host.T) - (here - one.Guest.T));

            long? DiedAt(Recording game, Rec end) => Between(game.InOrder("est", one.Host.F[0][1..]), end.T - CoilEndsMs, end.T).LastOrDefault(s => s.F[0] == "Dead")?.T;
        }

        private bool IsOfTheLastBoss(Rec shot) => shot.F[0].StartsWith('e') && _host.InOrder("esp", shot.F[0][1..]).Exists(s => s.F[0] == LastBoss);
    }
}
