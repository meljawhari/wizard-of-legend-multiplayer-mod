using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What only one screen shows because death or a blow cut the attack short a moment later or sooner on it.
    internal sealed partial class Comparer
    {
        // A super lancer sets down its circles ring by ring. The test struck down the whole room as the host's second ring came, 115 ms into the attack: it stood for one frame.
        // The guests began the attack 79 ms later and heard of the death at once, so there it was 48 ms old and never came to that ring (playthrough-rush
        // 2026-12-29_03-16-23, 137.9 s: two circles, both guests). Only a warning beside an enemy that died within a glimpse of it, and only if the
        // same attack of the copy ended in death before it was as old.
        private bool OlderThanTheCopysAttackEverWas(Rec warning)
        {
            const double BesideIt = 12; // the outermost ring is 11 from where it stood, in 738 circles of 29 December (one 7.6 away: playthrough-rush 2026-12-29_20-21-10, 141.8 s)
            if (warning.Kind != "warn") return false;
            long glimpse = _rules["est"].GlimpseMs, within = _rules["est"].WithinMs;
            // A frame of 62 ms lay between the last ring and the death (the same run, the other guest: 65 ms).
            foreach (var dead in Between(_host.InOrder("est"), warning.T, warning.T + within).Where(r => r.F[0] == "Dead" && r.T - warning.T - LostInAFrame(warning.T, r.T) <= glimpse))
            {
                if (warning.F[0] != "-" && warning.F[0] != "e" + dead.Key) continue;
                if (!(_host.InOrder("ene", dead.Key).LastOrDefault(r => r.T <= dead.T) is { } at)
                    || Math.Sqrt(Math.Pow(at.Num(0) - warning.Num(2), 2) + Math.Pow(at.Num(1) - warning.Num(3), 2)) > BesideIt) continue;
                if (!(Attack(_host, dead) is { } its) || its.T > warning.T) continue;
                foreach (var copy in Between(_guest.InOrder("est", dead.Key), dead.T - within, dead.T + within).Where(r => r.F[0] == "Dead"))
                    if (Attack(_guest, copy) is { } same && same.F[0] == its.F[0] && copy.T - same.T < warning.T - its.T) return true;
            }
            return false;

            double LostInAFrame(long from, long to) => Math.Max(0, _host.HeldUp(from, to) - UsualFrameMs);

            // The state that it died in, from its beginning on: the recorder says a state again now and then.
            Rec? Attack(Recording game, Rec dead)
            {
                var states = game.InOrder("est", dead.Key).FindAll(r => r.T <= dead.T && r != dead);
                if (states.Count == 0 || IsBlow(states[^1])) return null;
                int i = states.Count - 1;
                while (i > 0 && states[i - 1].F[0] == states[i].F[0]) i--;
                return states[i];
            }
        }

        // An earth mage's rock was out for 58 ms on the host when its room was struck down. The copies had begun the attack 86 and 92 ms later, and their health was gone when they were 128 ms into the
        // 161 of its wind-up (playthrough-lightning 2026-12-30_15-21-53, 833.4 s: twelve rows). Only if it struck nobody, the host's died in that attack within a glimpse and a frame, and the
        // copy died in the same attack, its health gone before it was as old as the host's was when it struck.
        private bool StruckAsItsCopyWasDying(Rec attack) => DeathAfterItsLastStrike(attack) != null;

        private Rec? DeathAfterItsLastStrike(Rec attack)
        {
            if (attack.Kind != "atk" || !attack.F[0].StartsWith('e')) return null;
            string id = attack.F[0].Substring(1);
            List<Rec> here = _host.InOrder("est", id), there = _guest.InOrder("est", id);
            int i = here.FindLastIndex(s => s.T <= attack.T);
            if (i < 0 || i + 1 >= here.Count || IsBlow(here[i]) || here[i + 1].F[0] != "Dead") return null;
            Rec began = here[i], dead = here[i + 1];
            if (Between(_host.InOrder("hit"), attack.T, dead.T).Any(h => h.F[2] == attack.F[0])) return null;
            int copy = there.FindLastIndex(s => s.F[0] == began.F[0] && Math.Abs(s.T - began.T) <= _rules["est"].WithinMs);
            if (copy < 0 || copy + 1 >= there.Count || there[copy + 1].F[0] != "Dead") return null;
            if (DiedYoungerInSlowMotion(id, attack, dead, there[copy + 1])) return dead;
            if (dead.T - attack.T > _rules["est"].GlimpseMs + LongestHostFrame(attack.T, dead.T)) return null;
            return Between(_guest.InOrder("hp", "e" + id), there[copy].T, there[copy + 1].T).Any(hp => hp.Num(0) == 0 && hp.T - there[copy].T < attack.T - began.T) ? dead : null;
        }

        // The same while time goes slowly, for which the pictures say how much of the enemy's own time went by: a frost archer let its arrow go 17 ms before the slow motion of a signature, and its
        // copies stood 70 ms further back in the draw. Both died 0.17 s later: 17 ms of its time on the host, and the copies had drawn for 649 and 610 ms of the 697 that the host's needed
        // (moments-random-fight 2026-12-30_20-34-44, 131.0 s, both guests). An earth mage plays the stroke with which it throws its rock from its end on, so there the draw is over a frame after
        // the throw (2026-12-30_20-48-26, 90.7 s, both guests: seven rows each).
        private bool DiedYoungerInSlowMotion(string id, Rec attack, Rec dead, Rec copyDead)
        {
            const int PlayedField = 3;
            bool Slow(Lazy<List<(long From, long Ms)>> slow, long t) => slow.Value.Any(s => t >= s.From && t <= s.From + s.Ms);
            Rec? EndedAt(Recording game, long t) => game.InOrder("pic", "e" + id).Find(p => game.SameFrame(p.T, t)) ?? game.InOrder("pic", "e" + id).Find(p => p.T > t && game.AtMostAFrame(t, p.T));
            return Slow(_slowHost, dead.T) && Slow(_slowGuest, copyDead.T)
                && EndedAt(_host, attack.T) is { } drawn && EndedAt(_host, dead.T) is { } after && EndedAt(_guest, copyDead.T) is { } copy
                && WithoutSide(copy.F[0]) == WithoutSide(drawn.F[0]) && after.Num(PlayedField) <= _rules["est"].GlimpseMs && copy.Num(PlayedField) < drawn.Num(PlayedField);
        }

        // What such a strike threw, showed and sounded: at its place, in its frame or in that in which its enemy died. Asked only of what the guest has none of: a copy goes on to
        // the host's last step after its death (LateAttack), and then both have the shot (last-shots-2 2026-12-30_19-57-39, 31.1 s: the host's was left out, and the guest's stood alone).
        private bool OfAStrikeOfTheDying(Rec what)
        {
            const double ItsPlace = 0.25; // the rock had flown for 0.14
            int x = what.Kind == "prj" ? 2 : 1;
            return Between(_host.InOrder("atk"), what.T - _rules["est"].WithinMs, what.T + SameStepMs).Any(attack => Math.Abs(attack.Num(2) - what.Num(x)) <= ItsPlace && Math.Abs(attack.Num(3) - what.Num(x + 1)) <= ItsPlace
                && (what.Kind != "prj" || what.F[0] == attack.F[0]) && DeathAfterItsLastStrike(attack) is { } dead && (_host.SameFrame(attack.T, what.T) || _host.SameFrame(dead.T, what.T)));
        }

        // As the fire boss begins his combo he plays Dash from its beginning, to the side that he looks to. The first step of physics turns him to the wizard and plays it
        // from the half. On the host both came in one frame, on the guest the first was drawn for one (attack-meets-2 2026-12-29_02-57-07, 445.0 s: down for
        // 21 ms, then right for 13 ms; on the host right for 16 ms, and a blow ended it on both). So the second one is what is compared, with its side. Only if the
        // other screen has the second one and no first.
        private bool TurnedAsItsComboBegan(string key, Shown first, List<Shown> here, List<Shown> there, bool onHost)
        {
            const string Combo = "FireBossFireCombo";
            const double SetTo = 0.5, Rounded = 0.005;
            bool IsFirst(Shown one) => one.From <= Rounded;
            bool IsSet(Shown one) => Math.Abs(one.From - SetTo) <= Rounded;
            long within = _rules["pic"].WithinMs;
            return key[0] == 'e' && first.Clip == "Dash" && IsFirst(first) && first.R.T - first.Began <= TwoFramesMs
                && (onHost ? _host : _guest).InOrder("est", key[1..]).FindLast(s => s.T <= first.Began)?.F[0] == Combo
                && here.Exists(next => IsSet(next) && Math.Abs(next.Began - first.R.T) <= StillMs)
                && there.Exists(o => IsSet(o) && Math.Abs(o.Began - first.Began) <= within)
                && !there.Exists(o => IsFirst(o) && Math.Abs(o.Began - first.Began) <= within);
        }
    }
}
