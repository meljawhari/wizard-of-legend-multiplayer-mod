using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The picture with which the game marks a blow of water or lightning, beside its sound and in the same call (Health.TakeDamage). The other elements have none of their own.
        private static readonly Dictionary<string, string> SplashOfABlow = new() { ["WaterHitEffect"] = "ImpactWater", ["LightningHitEffect"] = "ImpactLightning" };

        // An own shot runs as far ahead of the host's as the line is long, and a friend is shown where he was that long ago. He was being knocked away: here the shot met him, and as the
        // host's came to that place he was out of its way (moments-random-versus 2027-01-01_21-30-29, 274.0 s: 0.5 units further). The sound, the spark and the flash of such a blow are
        // known (OfABlowOfTheGuestsOnly, LookOfABlowOfTheGuestsOnly); this is the splash beside them. Only of an own blow that the host never had, at the place of its sound in that
        // frame, with the same attack on the host; and only if he was somewhere else there at that point of it, and had been where the guest shows him shortly before.
        private bool SplashOfABlowThatTheHostsMissed(Rec splash)
        {
            const double OnePlace = 0.1, OutOfTheWay = 0.3;
            const int TripMs = 200, FliesMs = 3000, StepMs = 5;
            if (_guest.Slot == "0" || !SplashOfABlow.TryGetValue(splash.F[0], out var sound)) return false;
            string own = "w" + _guest.Slot;
            if (!_guest.OfItsFrame(_guest.InOrder("snd"), splash.T).Any(s => s.F[0] == sound && Away(s.Num(1) - splash.Num(1), s.Num(2) - splash.Num(2)) <= OnePlace)) return false;
            var missed = BlowsOfTheGuestsOnly(splash.T).ToHashSet();
            return _guest.OfItsFrame(_guest.InOrder("hit"), splash.T).Any(blow => blow.F[2] == own && missed.Contains(blow.Key) && WasOutOfItsWay(blow));

            bool WasOutOfItsWay(Rec blow)
            {
                string kind = blow.Key[0] == 'w' ? "wiz" : "ene", id = blow.Key[1..];
                if (PlaceAt(_guest.InOrder(kind, id), blow.T) is not var (x, y)) return false;
                var path = _host.InOrder(kind, id);
                double Off(long t) => PlaceAt(path, t) is var (hostX, hostY) ? Away(hostX - x, hostY - y) : double.NaN;
                foreach (var mine in Between(_guest.InOrder("atk"), blow.T - FliesMs, blow.T).Where(a => a.F[0] == own))
                {
                    if (_guest.InOrder("went", "a" + mine.Key).Find(w => w.T >= mine.T) is { } end && end.T < blow.T) continue;
                    var its = Between(_host.InOrder("atk"), mine.T - TripMs, mine.T + TripMs).Where(a => a.F[0] == own && a.F[1] == mine.F[1]
                        && Away(a.Num(2) - mine.Num(2), a.Num(3) - mine.Num(3)) <= _rules["atk"].Distance).OrderBy(a => Math.Abs(a.T - mine.T)).FirstOrDefault();
                    if (its == null) continue;
                    long there = its.T + blow.T - mine.T; // the same point of its flight
                    if (Off(there) >= OutOfTheWay && Enumerable.Range(1, TripMs / StepMs).Any(back => Off(there - back * StepMs) <= OnePlace)) return true;
                }
                return false;
            }
        }
    }
}
