using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What follows from a copy being a little behind the host's, as always, when something else falls into just that little.
    internal sealed partial class Comparer
    {
        private const int MostBehindMs = 200;
        private const int LeastTimes = 20; // slower than usual at least 20 times; 28 was measured

        // How much of the game's own time went by, as far as the recorded slow motions let it.
        private static double GameMs(List<(long From, long Ms)> slow, long from, long to) =>
            to - from - slow.Sum(s => Math.Max(0, Math.Min(to, s.From + s.Ms) - Math.Max(from, s.From)) * (1 - 1.0 / LeastTimes));

        // The own wizard cast its Sword Storm 35 ms before the host's did. As the time slowed down, the host had two swords left that had fallen here just before, and they came 507 and
        // 590 ms later there (moments-random-versus 2026-12-30_16-54-51, 303.3 s). By the time of the game since each screen's own cast they fell together. The limit grows by nothing but
        // what the host's storm was behind, times what the slow motion makes of it.
        private bool SwordPutOffAsTheHostsStormWasBehind(Rec h, Rec g, Rule rule)
        {
            const string Storm = "UseChaosSwordStorm";
            const int RainMs = 5000;
            if (h.F[1] != Storm || g.F[1] != Storm || h.F[0] != "w" + _guest.Slot || Apart(h, g) > rule.Distance) return false;
            if (Cast(_host, h) is not { } its || Cast(_guest, g) is not { } mine) return false;
            long behind = its.T - mine.T, later = h.T - g.T;
            if (behind <= 0 || behind > MostBehindMs || later <= rule.WithinMs || later > rule.WithinMs + behind * LeastTimes) return false;
            if (!_slowHost.Value.Any(s => h.T > s.From && h.T <= s.From + s.Ms && g.T + behind >= s.From && g.T <= s.From + SameFrameMs)) return false;
            return Math.Abs(GameMs(_slowHost.Value, its.T, h.T) - GameMs(_slowGuest.Value, mine.T, g.T)) <= TwoFramesMs;

            static Rec? Cast(Recording game, Rec sword) => game.InOrder("wst", sword.F[0][1..]).LastOrDefault(r => r.F[0] == Storm && r.T <= sword.T && sword.T - r.T <= RainMs);
        }

        // The host's wizard fell into a pit just as the own one had begun to dash. The own one is given a moment to fall by itself before it is made to (OwnFall.Grace), and it dashed on for that
        // (the same run, 96.7 s: 3.5 units, and the way back 77 ms after the host's fall). 0 if it did not dash into the host's fall.
        private double WaitedToFall(Rec g, int within)
        {
            if (g.Key != _guest.Slot) return 0;
            var mine = _guest.InOrder("wst", g.Key);
            int dash = mine.FindLastIndex(r => r.T <= g.T);
            if (dash < 0 || !IsDash(mine[dash]) || dash + 1 >= mine.Count || mine[dash + 1].F[0] != "Fall") return 0;
            return _host.InOrder("wst", g.Key).Exists(r => r.F[0] == "Fall" && r.T >= mine[dash].T && r.T <= g.T && mine[dash + 1].T - r.T <= within)
                ? WolMultiplayer.Network.OwnFall.Grace * 1000 : 0;
        }

        // A kick of the fire boss killed a wizard and that slowed the time down, 17 ms later. The copies were 80 to 95 ms behind, as in the kicks before, so they made the same kick
        // in the slow motion, 0.64 to 0.69 s later (soak-coop-3p 2026-12-30_08-35-52, 105.0, 566.0 and 566.9 s). PutOffBySlowMotion goes by how far apart the two slow motions began, and those
        // were 10 to 15 ms apart: the death is shown at once by the host's word. So: how much of its way the copy had left as the time slowed down here, times what that makes of it.
        private bool PutOffAsTheCopyWasBehind(long hostT, long guestT, long behind)
        {
            const int MostTimes = 40; // as in PutOffBySlowMotion
            if (behind <= 0 || behind > MostBehindMs || guestT <= hostT) return false;
            return _slowGuest.Value.Any(s => guestT >= s.From && guestT <= s.From + s.Ms + _rules["wst"].GlimpseMs && hostT + behind > s.From
                && guestT - s.From <= MostTimes * (hostT + behind - s.From)
                && _slowHost.Value.Any(f => Math.Abs(f.From - s.From) <= SameStepMs && hostT <= f.From));
        }

        // The air boss's Gale Blast puts its picture back to the half as it strikes. The host's struck 22 ms before a wizard died and that slowed the time down. The copies had begun that attack 80 and
        // 112 ms later, so they struck in the slow motion, 0.72 and 0.81 s later, with their fan of arrows (soak-coop-3p 2026-12-30_16-33-58, 75.8 s). The attack says how far behind they were.
        private bool PutBackLateInSlowMotion(string key, Shown h, Shown g) =>
            key[0] == 'e' && StateIn(_host, key, h) is { } there && StateIn(_guest, key, g) is { } here && there.F[0] == here.F[0] && PutOffAsTheCopyWasBehind(h.Began, g.Began, here.T - there.T);

        // The attack before it in the same series says how far behind the copy was: the nearest that came here at its place without a slow motion.
        private bool KickPutOffAsTheCopyWasBehind(Rec h, Rec g, List<Rec> host, List<Rec> guest, Rule rule)
        {
            const int SeriesMs = 2000;
            if (SwordPutOffAsTheHostsStormWasBehind(h, g, rule)) return true;
            for (int i = IndexIn(host, h) - 1; i >= 0 && h.T - host[i].T <= SeriesMs; i--)
            {
                var before = host[i];
                if (guest.Find(x => x.T > before.T && x.T <= before.T + MostBehindMs && Apart(before, x) <= rule.Distance) is { } copy)
                    return PutOffAsTheCopyWasBehind(h.T, g.T, copy.T - before.T);
            }
            return false;
        }

        // A rogue got up out of its card, ran, and a blow ended its attack after 126 ms, before it had moved. The guest had frames of 54 to 72 ms, its rogue got up while that attack ran, and the
        // blow, which is shown at once, came 97 ms later: it never came to the attack (playthrough-lightning 2026-12-29_20-55-26, 574.0 s). Unlike HitAsItWoke it had done more than that on the host.
        // Only if the copy woke after the attack had begun, had done nothing before the same blow, that came as soon as a long frame let it, and if the attack hurt nobody.
        private bool HitBeforeTheCopyWokeUp(string id, long began)
        {
            const int BriefMs = 150;
            var states = _host.InOrder("est", id);
            int i = states.FindLastIndex(r => r.T <= began);
            if (i < 0 || i + 1 >= states.Count || IsBlow(states[i]) || !IsBlow(states[i + 1]) || states[i + 1].T - states[i].T > BriefMs) return false;
            var (step, blow) = (states[i], states[i + 1]);
            int within = _rules["est"].WithinMs;
            if (_host.InOrder("wake", id).FindLast(r => r.T <= step.T) is not { } up || _guest.InOrder("wake", id).Find(r => r.T >= up.T && r.T <= up.T + within) is not { } late) return false;
            if (late.T < step.T || Between(_guest.InOrder("est", id), up.T, late.T - 1).Any()) return false;
            var first = _guest.InOrder("est", id).Find(r => r.T >= late.T);
            return first != null && first.F[0] == blow.F[0] && Math.Abs(first.T - blow.T) <= within && first.T - late.T <= _rules["est"].GlimpseMs + _guest.HeldUp(late.T, first.T)
                && !new[] { _host, _guest }.Any(game => Between(game.InOrder("hit"), step.T, first.T).Any(hit => hit.F[2] == "e" + id));
        }

        // Thunder Drop puts its last picture back from 0.44 to 0.38 of its length. The host's frame of 56 ms went over that moment, so its recorder saw one picture going on, and its beginning
        // was held against that of the guest's second one (no-aim 2026-12-30_11-43-56, 23.0 s). Only if the two of the one screen are as long together as the one of the other, begin and end like it,
        // and if a long frame there lay over the moment and is longer than what the picture was put back by.
        private bool PutBackInsideALongFrame(Shown h, Shown g, List<Shown> host, List<Shown> guest)
        {
            return Covers(_host, h, g, guest) || Covers(_guest, g, h, host);
            static bool Covers(Recording game, Shown one, Shown second, List<Shown> others)
            {
                const double Alike = 0.05;
                const int TogetherMs = 20;
                int at = others.IndexOf(second);
                if (at < 1 || !second.Follows || others[at - 1] is not { } before || before.R.F[0] != second.R.F[0] || one.R.F[0] != second.R.F[0]) return false;
                double back = (before.R.Num(2) - second.From) * one.WholeMs;
                long moment = one.Began + (long)before.R.Num(4);
                return back > 0 && Math.Abs(before.From - one.From) <= Alike && Math.Abs(second.R.Num(2) - one.R.Num(2)) <= Alike
                    && Math.Abs(before.GameMs + second.GameMs - one.GameMs) <= TogetherMs && game.HeldUp(moment - TogetherMs, moment + TogetherMs) > 0
                    && game.Feel("hitchMs").Exists(f => f.Num(1) >= back && f.T >= moment - TogetherMs && f.T - f.Num(1) <= moment + TogetherMs);
            }
        }

        // The gust of a dash blows for 0.2 s of the game's steps and sends its waves between the pictures. In a guest's frame of 274 ms all of those steps came before the next picture, so the gust
        // was over without a wave; its trail, its sound and its blow were there (stun-edge 2026-12-30_11-50-54, 36.2 s). Only if the other screen has the same dash at the same place with its
        // trail, and that trail lies in a frame as long as the gust.
        private static bool GustOverInALongFrame(Rec wave, Recording here, Recording there, double distance)
        {
            const int GustMs = 200, TrailMs = 100;
            if (wave.F[0] != "AirWaveShockwave") return false;
            return Between(here.InOrder("atk"), wave.T - GustMs - TrailMs, wave.T).Any(a => a.F[0].StartsWith('w') && a.F[1] == "Dash"
                && Between(there.InOrder("atk"), a.T - MostBehindMs, a.T + MostBehindMs).Any(b => b.F[0] == a.F[0] && b.F[1] == "Dash" && Off(a, 2, b, 2) <= distance
                    && Between(there.InOrder("cos"), b.T, b.T + TrailMs).Any(trail => trail.F[0] == "WindTrail" && Off(b, 2, trail, 1) <= distance
                        && there.Feel("hitchMs").Exists(f => f.Num(1) >= GustMs && trail.T <= f.T && trail.T >= f.T - f.Num(1)))));
            static double Off(Rec a, int i, Rec b, int j) => Math.Sqrt(Math.Pow(a.Num(i) - b.Num(j), 2) + Math.Pow(a.Num(i + 1) - b.Num(j + 1), 2));
        }
    }
}
