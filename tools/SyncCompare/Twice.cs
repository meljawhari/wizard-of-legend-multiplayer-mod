using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Two sounds of one name beside each other on the guest, and one on the host ("played twice" in Sounds.cs): when that is no sound too many. One of the two must have its
    // reason in the recordings, and without that one the guest may not have more than the host.
    internal sealed partial class Comparer
    {
        /// <param name="beside">The guest's sounds of that name at that place, from this one on.</param>
        /// <param name="hosts">How many the host had.</param>
        private bool TwiceWithAReason(string name, Rec sound, List<Rec> beside, int hosts) =>
            By(sound, OneOfACastThatABlowCut(name, beside, hosts)) || By(sound, OneOfABlowOfTheGuestsOnly(name, beside, hosts)) || By(sound, OneOfABlowThatTheHostStruckInSilence(name, beside, hosts));

        // Two wizards dash at each other. The guest's own one dashes at once; on the host it was struck before its press came, and never did. So the second gust is that of its
        // own dash, cut off at once, and the first the other wizard's (relics-duel-11 2026-12-29_22-56-13, 18.3 s, ten times; relics-duel-16, 18.4 s, the own one first).
        // Who carries the right relic parries that blow instead (relics-duel-11, 56.3 s). And the host's can have begun that cast too and been struck before it sounded
        // (soak-versus-4p 2026-12-29_22-02-09, 26.4 and 1018.4 s: two frames after its beginning).
        private bool OneOfACastThatABlowCut(string name, List<Rec> beside, int hosts)
        {
            const double Same = 0.5, OnTheBody = 1;
            string slot = _guest.Slot;
            var here = _guest.InOrder("wst", slot);
            return beside.Count - beside.Count(OfTheCut) <= hosts;

            bool OfTheCut(Rec sound)
            {
                // What it made in the frame of the sound, at its place; or beside the own body.
                if (!_guest.OfItsFrame(_guest.InOrder("atk"), sound.T).Any(a => a.F[0] == "w" + slot && Math.Abs(a.Num(2) - sound.Num(1)) <= Same && Math.Abs(a.Num(3) - sound.Num(2)) <= Same)
                    && !(PlaceAt(_guest.InOrder("wiz", slot), sound.T) is var (x, y) && Math.Abs(x - sound.Num(1)) <= OnTheBody && Math.Abs(y - sound.Num(2)) <= OnTheBody)) return false;
                int i = here.FindLastIndex(s => s.T <= sound.T);
                if (i < 0 || i + 1 == here.Count || here[i].F[1] == "-" || !Struck(here[i + 1]) || here[i + 1].T - here[i].T > LongestTripMs) return false;
                var there = Between(_host.InOrder("wst", slot), here[i].T - LongestTripMs, here[i + 1].T + LongestTripMs).ToList();
                var blow = there.Where(Struck).OrderBy(s => Math.Abs(s.T - here[i + 1].T)).FirstOrDefault();
                if (blow == null) return false;
                var cast = there.LastOrDefault(s => s.T < blow.T && s.F[0] == here[i].F[0]);
                // It is the one that the blow cut, and it had not sounded, nor had one before it that could be this cast.
                return cast == null || ReferenceEquals(there[there.IndexOf(blow) - 1], cast) && !Between(_host.InOrder("snd"), cast.T, blow.T).Any(s => s.F[0] == name);
            }
            static bool Struck(Rec state) => state.F[0] is "Hurt" or "Frozen" or "Dead" or "PlayerParry";
        }

        // The own blows sound at once, and so do those of a friend's copy. The host's game stood still for 0.4 s, and the cast that struck twice here was cut there
        // (soak-versus-4p 2026-12-29_22-02-09, 677.0 s). Such blows are counted by themselves (the kind "hit").
        private bool OneOfABlowOfTheGuestsOnly(string name, List<Rec> beside, int hosts) => beside.Count - beside.Count(s => OfABlowOfTheGuestsOnly(name, s)) <= hosts;

        // The game plays no sound again within 0.05 s, wherever it is. Two that are struck 49 ms after one another on the host sound once there, and 52 ms apart on the guest
        // twice (relics-duel-14 2026-12-29_23-03-07, 147.1 s); so do two of one picture there that are struck in two here (rooms-earth-2 2026-12-29_22-52-42, 31.9 s).
        // Each such blow of the host's explains one sound, if the guest shows it too, beside the sound.
        private bool OneOfABlowThatTheHostStruckInSilence(string name, List<Rec> beside, int hosts)
        {
            const int SilentForMs = 50, ShownMs = 50;
            const double Beside = 2;
            if (!name.StartsWith("Impact", StringComparison.Ordinal)) return false;
            var heard = Between(_host.InOrder("snd"), beside[0].T - LongestTripMs, beside[^1].T + LongestTripMs).Where(s => s.F[0].StartsWith("Impact", StringComparison.Ordinal)).ToList();
            foreach (var one in heard.Where(s => s.F[0] == name && AtOnePlace(s, beside[0], true)))
            {
                // With another sound of a blow in its frame the blow was of another kind, and not silent.
                var atOnce = _host.OfItsFrame(_host.InOrder("hit"), one.T).Where(Alike).Select(hit => hit.Key).Distinct().ToList();
                var after = Between(_host.InOrder("hit"), one.T, one.T + SilentForMs).Where(Alike).Select(hit => hit.Key).Distinct().Except(atOnce).ToList();
                // One of those in its frame was heard, if there is any: the sound can be of something that is no hit (two that burst right after it: rooms-earth-2).
                int silent = Shown(after) + Math.Max(0, Shown(atOnce) - 1);
                bool Alike(Rec hit) => !_host.OfItsFrame(heard, hit.T).Any(s => s.F[0] != name);
                int Shown(List<string> struck) => struck.Count(who => beside.Any(s => ShownBeside(who, s)));
                if (silent > 0 && beside.Count - silent <= hosts) return true;
            }
            return false;

            bool ShownBeside(string who, Rec sound) => new[] { ("dmg", who), ("edie", who[1..]) }.Any(told => Between(_guest.InOrder(told.Item1, told.Item2), sound.T - ShownMs, sound.T + ShownMs).Any())
                && _guest.InOrder(who[0] == 'w' ? "wiz" : "ene", who[1..]) is var way
                && (way.Count == 0 // what is no enemy and still has a number, as in soak-versus-4p 2026-12-29_22-02-09, 1092.8 s: its place is written down nowhere
                    || Between(way, sound.T - LongestSampleGapMs, sound.T).LastOrDefault() is { } at && Math.Abs(at.Num(0) - sound.Num(1)) <= Beside && Math.Abs(at.Num(1) - sound.Num(2)) <= Beside);
        }
    }
}
