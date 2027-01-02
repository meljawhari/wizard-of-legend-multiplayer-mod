using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A new cast of the Sword Storm empties the game's list of the swords that still hang in the air (SpawnSwords), and a cast comes before the falling in a picture. So whatever was due in a
        // long picture that ends with the cast never falls there. The host had one of 72 ms; the guest, whose pictures were short, let two swords of the old storm fall in that time, one of them
        // 18 ms before the host's cast, so BetweenTheTwoCasts did not know it (spells-versus-chaos-host at 120 pictures, 2027-01-02_09-17-18, 89.39 s; the row stood at 92.4 s, at the end of
        // the next storm, for pairs by time move on by one).
        // The last sword that the other screen let fall says how much later the old storm was here. Only those after it, up to this screen's cast, and only if each was due there in that picture or later.
        private bool DueInThePictureOfTheCast(Rec sword, bool onHost)
        {
            const int StormMs = 5000; // as long as NewStorm looks back
            const int AFrameMs = 25; // NotBefore says whether the two are of one picture
            if (NewStorm(sword, onHost) is not { } hosts) return false;
            var (shown, other) = onHost ? (_host, _guest) : (_guest, _host);
            Rec? Near(Recording game) => game.InOrder("wst", sword.F[0][1..]).Where(r => r.F[0] == hosts.F[0] && Math.Abs(r.T - hosts.T) <= _rules["wst"].WithinMs).MinBy(r => Math.Abs(r.T - hosts.T));
            if (Near(shown) is not { } its || Near(other) is not { } others || !shown.NotAfter(sword.T, its.T)) return false;
            // Recording puts the row of a long picture where the silence ends, and the cast is written right after that.
            var picture = other.SlowFrames(others.T - AFrameMs, others.T).Where(r => other.NotBefore(r.T, others.T)).MaxBy(r => r.Num(1));
            if (picture == null) return false;
            bool OfTheStorm(Rec r) => r.F[0] == sword.F[0] && r.F[1] == sword.F[1];
            var last = Between(other.InOrder("atk"), others.T - StormMs, others.T).LastOrDefault(OfTheStorm);
            if (last == null) return false;
            var same = Between(shown.InOrder("atk"), its.T - StormMs, its.T).LastOrDefault(r => OfTheStorm(r) && Apart(r, last) <= _rules["atk"].Distance && Math.Abs(r.T - last.T) <= _rules["wst"].WithinMs);
            return same != null && sword.T > same.T && sword.T - (same.T - last.T) >= picture.T - picture.Num(1);
        }
    }
}
