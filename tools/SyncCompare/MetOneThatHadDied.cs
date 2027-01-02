using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A Vacuum Flame or a Wind Ball opens at whom it touches, and that gives its attack new data. The guest's own flies off before the host's. Its enemy had died on the host by then, but the word
        // of that came 4 ms after the touch; the mod took the touch back and the flame flew on as the host's did (clear-view-4p 2027-01-02_00-57-04, 64.9 s). Had the word been there, it would have
        // gone past (ArcanaMeets, EnemyStateSync.IsDeadOnHost), so a word that was there, or that is later than the line, is no reason.
        // No arcana is named. The recording has to say all of it: the strike is new data of a shot that was flying, of the guest's own wizard; the nearest of those it struck was that enemy; and it was
        // taken back, for it went far from where it opened and ended where the host's did, whose data stayed the same.
        private bool MetOneThatHadDiedThere(Rec strike)
        {
            const double AtTheBody = 1.3;
            if (TakenBackAndFlownOn(strike) == null) return false;
            var struck = StruckAsItOpened(strike).Select(e => (e.Id, Off: Length(e.At.X - strike.Num(2), e.At.Y - strike.Num(3)))).OrderBy(e => e.Off).ToList();
            if (struck.Count == 0 || struck[0].Off > AtTheBody) return false;
            return _host.InOrder("edie", struck[0].Id).Find(d => d.T <= strike.T) is { } died
                && _guest.InOrder("edie", struck[0].Id).Find(d => d.T >= strike.T) is { } heard
                && heard.T - died.T <= RoundTrip(strike.T) / 2 + TwoFramesMs + _host.HeldUpInAll(died.T, heard.T) + _guest.HeldUpInAll(died.T, heard.T);
        }

        // The same touch at one that lived on both. The own wizard acts at once and stands where its player has it; the host's stood 0.7 units further up as it threw. Both flames flew the same way side by
        // side, the own one into a knight, the host's past it, and both opened at the same place 0.95 s later (clear-view-4p+fps120 2027-01-02_03-07-11, 77.9 s). A friend's copy waits for the word
        // (copiesWait in ArcanaMeets), so its strike is no such case. Besides what the other rule asks: the way of the host's led further past that enemy than the own one, by more than the places of the
        // recording are apart by themselves, and the host's wizard struck it there neither then nor a moment before or after.
        private bool MetOneThatTheHostsFlewPast(Rec strike)
        {
            const double AtTheBody = 1.3, Body = 0.75, FurtherBy = 0.3; // places are at the feet, a shot touches the body above them
            const long AtThatMomentMs = 200;
            if (TakenBackAndFlownOn(strike) is not { } ends) return false;
            (double x, double y) = (ends.Own.Num(0) - strike.Num(2), ends.Own.Num(1) - strike.Num(3));
            double way = Length(x, y);
            var struck = StruckAsItOpened(strike).Select(e => (e.Id, X: e.At.X, Y: e.At.Y + Body)).OrderBy(e => Length(e.X - strike.Num(2), e.Y - strike.Num(3))).ToList();
            if (struck.Count == 0) return false;
            var met = struck[0];
            if (Length(met.X - strike.Num(2), met.Y - strike.Num(3)) > AtTheBody) return false;
            if (Beside(ends.Hosts) - Beside(ends.Own) < FurtherBy) return false;
            if (_host.InOrder("edie", met.Id).Exists(d => d.T <= strike.T)) return false;
            return !Between(_host.InOrder("hit"), strike.T - AtThatMomentMs, strike.T + AtThatMomentMs).Any(h => h.Key == "e" + met.Id && h.F.Length > 2 && h.F[2] == strike.F[0]);

            // How far that one stood beside the line that leads to this end.
            double Beside(Rec end) => System.Math.Abs(x * (met.Y - end.Num(1)) - y * (met.X - end.Num(0))) / way;
        }

        private System.Collections.Generic.IEnumerable<(string Id, (double X, double Y) At)> StruckAsItOpened(Rec strike)
        {
            return _guest.Of("hit").Where(h => h.Key.StartsWith('e') && h.F.Length > 2 && h.F[2] == strike.F[0] && _guest.SameFrame(h.T, strike.T)).Select(h => h.Key[1..]).Distinct()
                .Select(id => (Id: id, At: PlaceAt(_guest.InOrder("ene", id), strike.T))).Where(e => e.At != null).Select(e => (e.Id, (e.At!.Value.X, e.At.Value.Y)));
        }

        // The own wizard's shot opened here, and flew on to where the host's ended, whose data stayed the same: the two ends.
        private (Rec Own, Rec Hosts)? TakenBackAndFlownOn(Rec strike)
        {
            if (strike.Kind != "atk" || strike.F[0] != "w" + _guest.Slot) return null;
            double near = _rules["atk"].Distance;
            bool IsIts(Rec a) => a != strike && a.F[0] == strike.F[0] && a.F[1] == strike.F[1];
            if (EndOf(_guest, strike) is not { } end || Far(strike, 2, end, 0) <= near) return null; // it stayed where it opened
            if (_guest.InOrder("atk").LastOrDefault(a => a.T < strike.T && IsIts(a)) is not { } flying
                || EndOf(_guest, flying) is not { } opened || !_guest.SameFrame(opened.T, strike.T)) return null;
            var hosts = Between(_host.InOrder("atk"), flying.T - SameStepMs, flying.T + SameStepMs).Where(h => IsIts(h) && Apart(h, flying) <= near).Select(h => EndOf(_host, h))
                .FirstOrDefault(there => there != null && System.Math.Abs(there.T - end.T) <= SameStepMs && Far(there, 0, end, 0) <= near);
            return hosts == null ? null : (end, hosts);
        }
    }
}
