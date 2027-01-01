using System;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The game makes the ball of a Blazing Combo and throws it 0.08 s later; only the throw gives it its attack, and that is what a recording has as the third one of the cast. The host's
        // met a blade after 0.047 s, still in the hand, and burst there. A guest's met the same one 0.03 to 0.05 s later, just after its throw: it burst too, with the same light and sound,
        // one attack more in the recording (moments-random-versus 2026-12-30_11-42-09, 167.8 s, on both guests).
        // Only if both screens had the ball of that very cast, the host's was over before it could be thrown, and this one within so short a time after its throw that it had not gone anywhere.
        private bool ThrownAsTheHostsWasOver(Rec stroke)
        {
            const string Ball = "BlazingComboProjectile", Arcana = "UseBlazingCombo";
            const int ThrownMs = 80, SameCastMs = 300, OverMs = 60; // the game's; a guest runs behind by a round trip and a long frame; three frames
            if (stroke.Kind != "atk" || stroke.F[1] != Arcana) return false;
            string who = stroke.F[0];
            bool IsBall(Rec r) => r.F[0] == who && r.F[1] == Ball;
            if (_guest.InOrder("prj").FindLast(r => IsBall(r) && r.T <= stroke.T) is not { } mine || !_guest.AtMostAFrame(mine.T + ThrownMs, stroke.T) || !_guest.NotBefore(stroke.T, mine.T + ThrownMs)) return false;
            if (EndOf(_guest, mine) is not { } end || end.T < stroke.T || end.T - stroke.T > OverMs) return false;
            if (_host.InOrder("prj").Find(r => IsBall(r) && Math.Abs(r.T - mine.T) <= SameCastMs) is not { } hosts || EndOf(_host, hosts) is not { } over) return false;
            return over.T < hosts.T + ThrownMs;
        }
    }
}
