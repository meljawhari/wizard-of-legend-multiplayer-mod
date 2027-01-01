using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The host's wizard is hit while it still holds its shot, and the game drops it. A guest who was a moment ahead has thrown its own by then, and takes it back at the
    // host's word (HeldShots of the mod, package MOMENTS754). So `back` does not always say that the host never had that shot: here both screens made one, and it ended on
    // both by the same blow. Left out of the comparison like one that never was, the host's stood alone (cast-back-ball 2026-12-29_14-14-22, 12.4 s).
    // The two are a pair. What can differ for that alone: the throw itself, which only the guest did, and that the host's shot breaks in the hand.
    internal sealed partial class Comparer
    {
        private sealed class DroppedShot
        {
            public Rec Host = null!, Guest = null!, HostsEnd = null!; // the shots, and when the host's went
            public long Back;                                        // the guest's went out
            public long Broke;                                       // the host's ended to the eye: HostsEnd, or the blow for one that fades
        }

        // These, thrown out of the hand, the game stops at once as they end, and takes away a second later (ResetProjectile of each). A Wind Ball that the host's wizard dropped was gone 995 ms after the blow
        // (moments-random-versus 2026-12-30_23-32-58, 134.6 s).
        private static readonly HashSet<string> FadesForASecond = new HashSet<string> { "WindBall", "WaterBallProjectile", "VacuumFlame", "BlazingComboProjectile" };

        private readonly List<DroppedShot> _dropped = new List<DroppedShot>();

        private List<DroppedShot> Dropped()
        {
            TakenBack(); // finds them
            return _dropped;
        }

        /// <summary>The host's shot that is the same one as this one, which the guest took back: made in the same cast, and gone with the blow that stopped it.</summary>
        private bool DroppedByTheHostsWizard(Rec shot, Rec back)
        {
            const int SameCastMs = 250, ClockMs = 15;
            const int AtTheBlowMs = 35; // the recorder looks once in a frame whether a shot is gone: 12 ms after the blow for the ball, 22 for the lance
            // A dart that ends breaks for 0.25 s before it is gone (AirDart.ResetProjectile of the game), on every screen: 306 ms after the blow on the host (soak-versus-4p
            // 2026-12-30_15-26-47, 90.3 s).
            const int BreaksMs = 250, TwoFramesMs = 60;
            bool isDart = shot.F[1] == "AirDart";
            long gone = isDart ? BreaksMs + TwoFramesMs : AtTheBlowMs;
            // The word of the blow can find it breaking already: it had ended by itself, as the host's had, and was gone sooner after the word than one that broke at it (the same run,
            // 1435.0 s: 149 ms after it, and 5 ms after the host's).
            var itsEnd = isDart ? _guest.InOrder("went", "p" + shot.Key).Find(w => w.T >= back.T && w.T - back.T < BreaksMs) : null;
            const int FadesMs = 1000;
            const double SameHand = 1.5;
            if (!shot.F[0].StartsWith('w')) return false;
            // The host's cast can begin at the end of a long frame that the friend's copy did not have: a boulder 415 ms after the copy's, 410 of them in one frame (soak-versus-4p 2026-12-30_08-25-10, 801.9 s).
            bool InTheSameCast(Rec h) => h.T - shot.T <= SameCastMs || h.T - shot.T - _host.HeldUp(shot.T, h.T) <= SameCastMs;
            foreach (var one in Between(_host.InOrder("prj"), shot.T - SameCastMs, shot.T + 1000).Where(h => InTheSameCast(h) && h.F[0] == shot.F[0] && h.F[1] == shot.F[1] && Apart(h, shot) <= SameHand
                         && !_dropped.Exists(d => ReferenceEquals(d.Host, h))).OrderBy(h => Math.Abs(h.T - shot.T)))
            {
                var end = _host.InOrder("went", "p" + one.Key).Find(w => w.T >= one.T);
                if (end == null) continue;
                // One that flew on for about as long and ended then would have gone from its place.
                bool fades = FadesForASecond.Contains(shot.F[1]) && Off(end, 0, one, 2) <= SameHand;
                Rec? BlowIn(long from, long to) => Between(_host.InOrder("wst", shot.F[0][1..]), from, to)
                    .FirstOrDefault(s => s.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall" && s.T >= one.T && back.T >= s.T - ClockMs && back.T <= s.T + LongestTripMs);
                var blow = BlowIn(end.T - gone, end.T) ?? (fades ? BlowIn(end.T - FadesMs - TwoFramesMs, end.T - FadesMs + TwoFramesMs) : null);
                if (!(blow != null || itsEnd != null && Math.Abs(end.T - itsEnd.T) <= TwoFramesMs) || IsAnothersPartner(one)) continue;
                _dropped.Add(new DroppedShot { Host = one, Guest = shot, HostsEnd = end, Back = back.T, Broke = blow != null && end.T - blow.T > gone ? blow.T : end.T });
                return true;
            }
            return false;

            // The guest's wizard sent a fourth wave of Earth Cascade before the word of the blow, and the host's third was gone with that blow: it is the guest's third, which
            // lay nearer (moments-random-versus 2026-12-29_08-36-00, 126.5 s). So the host must have as many at that place as the guest.
            bool IsAnothersPartner(Rec one)
            {
                const double AsNear = 0.1;
                double reach = Apart(one, shot) + AsNear;
                int Others(Recording game, Rec but, Func<DroppedShot, Rec> known) => Between(game.InOrder("prj"), one.T - SameCastMs, one.T + SameCastMs)
                    .Count(r => !ReferenceEquals(r, but) && r.F[0] == shot.F[0] && r.F[1] == shot.F[1] && Apart(one, r) <= reach && !_dropped.Exists(d => ReferenceEquals(known(d), r)));
                return Others(_guest, shot, d => d.Guest) > Others(_host, one, d => d.Host);
            }
        }

        // The sounds and looks of the throw, beside the hand: the host's wizard was hit before it threw, and what was heard and seen cannot be taken back.
        private bool OfAThrowBeforeTheWord(Rec r)
        {
            const double Beside = 2;
            return r.Kind is "cos" or "snd" && (r.Kind != "snd" || r.F[3] == "1")
                && Dropped().Exists(d => _guest.NotBefore(r.T, d.Guest.T) && _guest.NotAfter(r.T, d.Back) && Off(r, 1, d.Guest, 2) <= Beside);
        }

        // The same of a friend's copy whose stroke a long frame of the host's kept from the host's wizard (FirstKeptFromTheHost): its rock broke at the wall beside the hand at once, so there was nothing left to take
        // back when the word came (soak-versus-4p 2026-12-30_08-25-10, 801.7 s: the throw, its dust, and the rock 18 ms later).
        private bool OfAStrokeThatALongFrameKept(Rec r)
        {
            const int BesideMs = 35;
            const double Beside = 2.5; // the dust lies behind the wizard: 2.0 and 2.2 units from the rock
            return r.Kind is "cos" or "snd" && (r.Kind != "snd" || r.F[3] == "1")
                && Between(_guest.InOrder("atk"), r.T - BesideMs, r.T + BesideMs).Any(a => a.F[0].StartsWith('w') && a.F[0] != "w" + _guest.Slot && Off(r, 1, a, 2) <= Beside
                    && _guest.NotBefore(r.T, a.T) && FirstKeptFromTheHost(a) is { } first && a.T >= first.T);
        }

        // A shot that goes out at the host's word does so without burst and sound (ShotTakeBack.Finish and PropSync.Quietly of the mod), but the host's breaks in the hand as
        // always. So nobody on the guest hears that lance break (cast-back-lance 2026-12-29_15-42-49, 12.5 s).
        private bool OfAShotThatBrokeInTheHand(Rec h)
        {
            const int FramesMs = 35;
            const double InTheHand = 0.5;
            return h.Kind is "cos" or "snd" && (h.Kind != "snd" || h.F[3] == "1")
                && Dropped().Exists(d => h.T <= d.Broke && d.Broke - h.T <= FramesMs && h.T > d.Host.T && Off(h, 1, d.HostsEnd, 0) <= InTheHand && EndsWithTheBlow(h, d));

            // Not what it had made before the blow.
            bool EndsWithTheBlow(Rec r, DroppedShot d) => Between(_host.InOrder("wst", d.Host.F[0][1..]), r.T - FramesMs, r.T).Any(s => s.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall");
        }
    }
}
