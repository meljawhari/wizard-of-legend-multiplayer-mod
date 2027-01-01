using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A player's game stood still with the button of the basic arcana down, for the computer had no time for it. No word came that the button is up, so the host's wizard went on
        // as with a held one and swung once more (tap-edge-versus 2026-12-31_18-32-39, 105.2 s: 553 ms, and all states after it "in a different order"). Only of that player's own
        // wizard, the same swing right after itself, begun in that very frame, and only if the player's screen had begun the first of the two before its game stood still.
        private bool SwungOnAsItsPlayersGameStood(Rec swing)
        {
            const int StoodMs = 200, WayMs = 100;
            if (swing.Key != _guest.Slot) return false;
            var here = _host.InOrder("wst", swing.Key);
            int at = here.IndexOf(swing);
            if (at < 1 || here[at - 1].F[0] != swing.F[0] || swing.F[0] is "Idle" or "Run") return false;
            var first = here[at - 1];
            return _guest.Feel("hitchMs").Any(f => f.Num(1) >= StoodMs && swing.T > f.T - f.Num(1) && swing.T <= f.T + WayMs
                && _guest.InOrder("wst", swing.Key).FindLast(r => r.T <= f.T - f.Num(1) + SameFrameMs) is { } last
                && last.F[0] == swing.F[0] && System.Math.Abs(last.T - first.T) <= WayMs);
        }

        // What that swing struck with.
        private bool OfASwingAsItsPlayersGameStood(Rec attack)
        {
            if (attack.F[0] != "w" + _guest.Slot) return false;
            var states = _host.InOrder("wst", _guest.Slot);
            int at = LastAt(states, attack.T);
            return at >= 0 && states[at].F[0] == attack.F[1] && SwungOnAsItsPlayersGameStood(states[at]);
        }
    }
}
