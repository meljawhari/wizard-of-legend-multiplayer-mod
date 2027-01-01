using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // attack-meets hits an enemy out of the attack that makes a wave, and holds the news of it back on the guest until the copy's wave has a piece more: what it asks is that this goes again
        // (EarthRogue-wave-late). Between that piece and the picture that shows the blow another one can come up, and at 120 pictures a second it did: 1 piece on the host, 3 on the guest, two of them
        // taken back in the frame in which the blow was shown, after 17 and 0 ms (attack-meets-1+fps120 2027-01-01_09-39-50, 239.8 s). Only an enemy's wave, if its maker was struck out of that very
        // attack on both screens, if the first piece too many came while the test held the news, and if as many as were too many went as the blow was shown. One that stays is told as before.
        private bool WaveAheadOfHeldNews(List<Rec> ours, List<Rec> there)
        {
            const int AttackMs = 1000;
            if (ours[0].F[0] != "-") return false;
            string attack = ours[0].F[1];
            double last = ours.Max(r => r.Num(PieceField));
            var ahead = there.FindAll(r => r.Num(PieceField) > last);
            if (ahead.Count == 0 || !WhileNewsIsHeld(ahead[0].T)) return false;
            return _host.ByKey("est").Any(enemy => StruckOutOf(_host, enemy.Key, ours) is { } there1 && StruckOutOf(_guest, enemy.Key, there) is { } shown && there1.F[0] == shown.F[0]
                && _guest.InOrder("gone").Count(r => r.Key == "-" && r.F.Length > 1 && r.F[1] == attack && _guest.SameFrame(r.T, shown.T)) >= ahead.Count);

            // The blow that ended the attack after the last piece of that wave.
            Rec? StruckOutOf(Recording game, string key, List<Rec> wave)
            {
                var states = game.InOrder("est", key);
                int at = states.FindLastIndex(s => s.F[0] == attack && s.T <= wave[0].T);
                return at >= 0 && at + 1 < states.Count && wave[0].T - states[at].T <= AttackMs && states[at + 1].F[0] is "Hurt" or "Frozen" or "Dead"
                    && (states[at + 1].T >= wave[^1].T || game.SameFrame(states[at + 1].T, wave[^1].T)) ? states[at + 1] : null;
            }
        }
    }
}
