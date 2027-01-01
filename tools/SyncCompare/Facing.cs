using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // How wizards and enemies look, beside where they are (kinds "wiz" and "ene"): which way, and with which picture.
    internal sealed partial class Comparer
    {
        private const int FacesField = 4, ClipField = 5; // of both kinds; older recordings lack one or both
        private static readonly string[] Ways = { "up", "right", "down", "left", "nowhere" };

        /// <summary>How often two screens differed for longer than news takes, and the longest time.</summary>
        internal readonly struct Differs
        {
            internal readonly int Times;
            internal readonly long Longest;
            private Differs(int times, long longest) => (Times, Longest) = (times, longest);
            internal Differs And(long lasted) => new(Times + 1, Math.Max(Longest, lasted));
            public override string ToString() => $"{Times} times, at most {Words.Sec(Longest)}";
        }

        // Counted until runs have shown what is usual.
        internal readonly SortedDictionary<string, Differs> EnemiesFacingApart = new(StringComparer.Ordinal); // by prefab
        // "wizard: guest Idle (Idle), host Run (Run)", in another state than the host's all along: "wst" and "est" judge that.
        internal readonly SortedDictionary<string, Differs> OtherPictures = new(StringComparer.Ordinal);

        private void Facing(string kind, Rule rule) => Differ(kind, rule, FacesField, r => r.F[FacesField], (first, there, lasted) =>
        {
            if (kind == "wiz")
                Report(kind, first.T, $"{Wizard(first.Key)}: guest shows it looking {Way(first)} ({first.F[3]}) for {Words.Sec(lasted)}, the host {Way(there)} ({there.F[3]})");
            else Count(EnemiesFacingApart, PrefabOf(first), lasted);
        }, also: kind == "wiz" ? HostLookedSo : null);

        // The samples are 0.1 s apart. In a whirl every blow, 0.05 s after the last, turned the wizard round: the host's samples all fell on one side and the
        // guest's on the other (moments-versus 2026-12-28_13-28-24, 79.7 s). The host's pictures say each turn, and tell that it did look so at that time.
        private bool HostLookedSo(Rec shown, long within) => shown.F.Length > ClipField && _host.InOrder("pic", "w" + shown.Key).Exists(r => r.F.Length > LeftField && r.Num(LeftField) is 0 or 1
            && r.T >= shown.T - within && r.T - r.Num(4) <= shown.T + within && Clip(shown) == WithoutSide(r.F[0]) && SideOf(_host, new Shown(r)) == Way(shown));

        // The same of the pictures themselves: each blast of Sonic Boom is the other hand's, 0.05 s after the last, and the samples of one screen all fell on one hand
        // (refused-sweep-air 2026-12-28_23-28-18, 190.3 s). How long each picture went on is for the rule "pic".
        private bool HostPlayedIt(Rec shown, long within) => _host.InOrder("pic", "w" + shown.Key).Exists(r => r.F.Length > LeftField && r.T >= shown.T - within
            && r.T - r.Num(4) <= shown.T + within && Clip(shown) == WithoutSide(r.F[0]));

        // A test keeps a boss still on the host until its attack begins, and says so (kind "apart", "still"). His rest does not go on there, and his copy's does: at seven
        // tenths of it the air boss ends his taunt (attack-meets-2 2026-12-29_01-03-09, 187.6 s).
        private bool KeptStillOnTheHost(string enemy, long t, long within)
        {
            var said = _host.InOrder("apart").FindAll(r => r.Key == "still" && r.Num(0).ToString("0") == enemy);
            int at = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= t);
            return at >= 0 && at + 1 < said.Count && said[at + 1].Num(1) == 0 && t <= said[at + 1].T + within;
        }

        // The host's earth boss came down 44 ms before the last wizard's death slowed the time down. The copies were 0.1 s behind, as always, so they fell on through that slow
        // motion and landed 0.8 and 1.1 s after the host's (fault-dropout-8s-on-death-rejoin 2026-12-29_16-41-25, 52.6 s). Only the picture that the host's had shown right
        // before in that attack, and only if the host's next one comes here as much later as that slow motion can make it.
        private bool StillBeforeItInSlowMotion(Rec shown, Rec there)
        {
            var host = _host.InOrder("ene", there.Key).FindAll(r => r.F.Length > ClipField && Clip(r) != "");
            int next = IndexIn(host, there);
            while (next > 0 && Clip(host[next - 1]) == Clip(there) && host[next - 1].F[3] == there.F[3]) next--;
            if (next < 1 || Clip(host[next - 1]) != Clip(shown) || host[next - 1].F[3] != shown.F[3]) return false;
            var after = _guest.InOrder("ene", shown.Key).Find(r => r.T > shown.T && r.F.Length > ClipField && Clip(r) != "" && Clip(r) != Clip(shown));
            return after != null && Clip(after) == Clip(there) && after.F[3] == there.F[3] && (PutOffBySlowMotion(host[next].T, after.T) || RestOfItInSlowMotion(shown, there));
        }

        // An archer had shot 0.2 s before a wizard's signature slowed the time down on both screens at once: the host's was through with that picture 35 ms before, its copy, 91 ms
        // behind as always, had 50 ms of it left, and they took 0.64 s (moments-random-fight 2026-12-30_09-12-03, 175.9 s). Here the two slow motions say nothing, but the pictures do:
        // the copy's may last on by what it had left when the time slowed down, that many times over.
        private bool RestOfItInSlowMotion(Rec shown, Rec there)
        {
            const int MostBehindMs = 200;
            Rec? Last(Recording game, long at) => game.InOrder("pic", "e" + shown.Key).FindLast(r => WithoutSide(r.F[0]) == Clip(shown) && r.T - r.Num(4) <= at);
            if (Last(_guest, shown.T) is not { } here || Last(_host, there.T) is not { } host) return false;
            double behind = here.T - here.Num(4) - (host.T - host.Num(4));
            return behind > 0 && behind <= MostBehindMs && _slowGuest.Value.Any(s => here.T >= s.From && here.T <= s.From + s.Ms && host.T + behind - s.From is > 0 and var left && here.T - s.From <= MostTimes * left
                && _slowHost.Value.Any(h => Math.Abs(h.From - s.From) <= SameStepMs && host.T <= h.From));
        }

        // In Chaos Drop nobody sees the wizard. Struck as it pressed, its own screen had written the state down after the blow, and the picture that no
        // one saw was another one (moments-versus 2026-12-29_03-12-04, 132.4 s). Only if it was hidden on both screens all that time.
        private bool HiddenOnBoth(string wizard, long from, long to) => HiddenInADrop(wizard, from, to) || new[] { _host, _guest }.All(game =>
        {
            var said = game.InOrder("sign", "w" + wizard).FindAll(r => r.F[0] == "Hidden");
            int at = said.FindLastIndex(r => r.T <= from);
            return at >= 0 && said[at].Num(1) == 1 && (at + 1 == said.Count || said[at + 1].T >= to);
        });

        // In Chaos Drop nobody sees the wizard from its first frame until it comes down, and its game goes on with the picture in which it stood. The host's turned it to where it aims
        // and no other screen did, its own neither (soak-versus-4p 2026-12-30_15-26-47, 1063.7, 1080.5, 1233.0 and 1778.4 s, all three guests). That it is hidden is looked at four times
        // a second, so the cast says from when on. The screens begin and end it a few frames apart: 20 and 35 ms (moments-random-fight 2026-12-30_20-34-44, 92.0 and 195.1 s).
        // Nor does anybody see where it is meanwhile (196.1 s of the same run: 2.2 units). Where it comes down is judged as before.
        private bool HiddenInADrop(string slot, long from, long to) => new[] { _host, _guest }.All(game =>
        {
            const int LookedAtEveryMs = 250, LagMs = 50;
            var states = game.InOrder("wst", slot);
            int cast = states.FindLastIndex(r => r.T <= from + LagMs);
            if (cast < 0 || states[cast].F[0] != "UseChaosDrop" || cast + 1 < states.Count && states[cast + 1].T < to - LagMs) return false;
            var said = game.InOrder("sign", "w" + slot).FindAll(r => r.F[0] == "Hidden" && r.T >= states[cast].T);
            return said.Count > 0 && said[0].Num(1) == 1 && said[0].T <= states[cast].T + LookedAtEveryMs + (long)game.LongestFrame(states[cast].T, states[cast].T + LookedAtEveryMs)
                && (said.Count == 1 || said[1].T >= to - LagMs);
        });

        // Where the samples tell since when two screens differ, that is the last one that was alike, and it can be from before the cast: one sample of the guest fell between the two casts, 34 ms
        // apart, so it had the old side and the host's beside it the new one (moments-random-fight 2026-12-31_02-17-51, 156.8 s: 159 and 170 ms). The difference began with the cast if
        // every sample before the first of the two looked to one side, on both screens.
        private long FromTheDropOn(string slot, long from, long to)
        {
            const int CastsApartMs = 50, SampleMs = 120;
            long Cast(Recording game) => game.InOrder("wst", slot).Find(r => r.T >= from && r.F[0] == "UseChaosDrop")?.T ?? long.MaxValue;
            long first = Math.Min(Cast(_host), Cast(_guest)), last = Math.Max(Cast(_host), Cast(_guest));
            if (last > to || last - first > CastsApartMs) return from;
            var before = new[] { _host, _guest }.Select(game => Between(game.InOrder("wiz", slot), from - SampleMs, first - 1).Select(Way).ToList()).ToList();
            return before.All(ways => ways.Count > 0) && before.SelectMany(ways => ways).Distinct().Count() == 1 ? last : from;
        }

        // A test holds the cast of this wizard on one screen and says from when until when (kind "apart", key "cast"). How long its pictures last is not judged there (CastSlowedByTheTest); that the held copy
        // still hangs in its fall while the host's has slammed is the same thing (landing-cut-versus 2026-12-31_20-28-22, 25.2 s: 0.3 s). Only a difference that lies within, and only this wizard.
        private bool HeldInItsCastByTheTest(string slot, long from, long to) => new[] { _host, _guest }.Any(game =>
        {
            const int FrameMs = 50;
            var said = game.InOrder("apart").FindAll(r => r.Key == "cast" && r.Num(0).ToString("0") == slot);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= from + FrameMs);
            return begin >= 0 && begin + 1 < said.Count && said[begin + 1].Num(1) == 0 && to <= said[begin + 1].T + FrameMs;
        });

        // A super rogue's clone stood for the first picture of its life on the host and then ran. The sample fell on just that picture, before the clone had been drawn once, so it had no clip yet ("-"). A step
        // kept the news from the guest then, whose clone stood for 0.4 s (last-shots-2 2027-01-01_08-07-16, 534.0 s; in all other tries the host's first sample came a picture later, and nothing was said).
        // What was not drawn yet differs from nothing: only if that is all that the host's has of this state there. How long each was in it is for the rule "est".
        private bool NotDrawnYetOnTheHost(Rec shown, long lasted, long within)
        {
            if (_host.InOrder("esp").Find(e => e.Key == shown.Key) is not { } made) return false;
            var there = Between(_host.InOrder("ene", shown.Key), shown.T - within, shown.T + lasted + within).Where(r => r.F.Length > ClipField && Clip(r) != "" && r.F[3] == shown.F[3]).ToList();
            return there.Count > 0 && there.TrueForAll(r => Clip(r) == "-" && r.T >= made.T && _host.AtMostAFrame(made.T, r.T));
        }

        private void Pictures(string kind, Rule rule)
        {
            Differ(kind, rule, ClipField, Clip, (first, there, lasted) =>
            {
                if (kind == "wiz" && By(first, OtherHandInSlowMotion(first, there))) return;
                if (kind == "wiz" && By(first, HiddenOnBoth(first.Key, first.T, first.T + lasted))) return;
                if (kind == "wiz" && By(first, HeldInItsCastByTheTest(first.Key, first.T, first.T + lasted))) return;
                if (kind == "ene" && By(first, BehindTheLoadingScreen(first.T, first.T + lasted))) return;
                if (kind == "ene" && By(first, StillBeforeItInSlowMotion(first, there))) return;
                if (kind == "ene" && By(first, NotDrawnYetOnTheHost(first, lasted, rule.WithinMs))) return;
                if (kind == "ene" && first.F[3] == "Idle" && By(first, KeptStillOnTheHost(first.Key, first.T, rule.WithinMs))) return;
                Report(kind, first.T, $"{(kind == "wiz" ? Wizard(first.Key) : Enemy(first.Key, first.T))}: guest shows the picture {Clip(first)} for {Words.Sec(lasted)}, the host {Clip(there)} (both {first.F[3]})");
            }, inSameState: true, also: kind == "wiz" ? HostPlayedIt : null);
            Differ(kind, rule, ClipField, Clip, (first, there, lasted) =>
                Count(OtherPictures, $"{(kind == "wiz" ? "wizard" : PrefabOf(first))}: guest {Clip(first)} ({first.F[3]}), host {Clip(there)} ({there.F[3]})", lasted), inSameState: false);
        }

        // Time goes slowly for 0.9 s as a boss dies, and that begins 0.1 to 0.2 s later on a guest: amid a volley one screen has let the next shot go, with the
        // other hand, and the other screen waits with it (playthrough-hard 2026-12-28_07-15-55, 1117.7 and 1133.4 s, and three times in two other runs).
        // Only a stroke between the two beginnings, or the one that was being made at the later of them.
        private bool OtherHandInSlowMotion(Rec shown, Rec there)
        {
            const int StrokeMs = 300;
            string here = Clip(shown), host = Clip(there);
            return (here, host) is ("Forehand", "Backhand") or ("Backhand", "Forehand") && _slowGuest.Value.Any(s => _slowHost.Value.Any(h => Math.Abs(h.From - s.From) <= _rules["slow"].WithinMs
                && shown.T >= Math.Min(h.From, s.From) - SampleMs && shown.T <= Math.Max(h.From, s.From) + StrokeMs));
        }

        private static string Clip(Rec r) => WithoutSide(r.F[ClipField]);

        // Without the way, which is judged by itself. "-" = the animator had not begun: judged like any other, for a body without a picture is seen (but not in the picture it was made in: NotDrawnYetOnTheHost).
        private static string WithoutSide(string clip)
        {
            foreach (string side in new[] { "Up", "Right", "Down", "Left" })
                if (clip.Length > side.Length && clip.EndsWith(side, StringComparison.Ordinal)) return clip[..^side.Length];
            return clip;
        }

        private static string Way(Rec r) => int.TryParse(r.F[FacesField], out int way) && way >= 0 && way < Ways.Length ? Ways[way] : r.F[FacesField];

        private static void Count(SortedDictionary<string, Differs> all, string key, long lasted) => all[key] = all.GetValueOrDefault(key).And(lasted);

        private string PrefabOf(Rec enemy) => PrefabOf(enemy.Key, enemy.T);

        private string PrefabOf(string id, long at) =>
            KindOf(_livesById.Value[id].FirstOrDefault(l => l.From <= at && l.To >= at)?.Prefab ?? "?");

        private readonly Lazy<ILookup<string, Life>> _livesById; // the host's enemies

        // A copy may look different for as long as news takes: the host's looked like that at some moment close by, or the difference
        // ends soon. Every sample is judged against all of the host's in the time around it.
        // inSameState: only samples whose state the host's had in that time too (true), or only the others (false).
        private void Differ(string kind, Rule rule, int field, Func<Rec, string> look, Action<Rec, Rec, long> found, bool? inSameState = null, Func<Rec, long, bool>? also = null)
        {
            foreach (var body in Groups(kind))
            {
                var host = body.Host.FindAll(r => r.F.Length > field && look(r) != "");
                bool own = kind == "wiz" && body.Key == _guest.Slot;
                Rec? first = null, last = null, there = null;
                foreach (var g in body.Guest.Where(r => r.F.Length > field && look(r) != ""))
                {
                    long trip = own ? (long)RoundTrip(g.T) : 0;
                    long within = rule.WithinMs + trip + Lost(_host, g.T) + Lost(_guest, g.T);
                    if (!Time.Steady(g.T, within) || NearChange(g.T)) { End(); continue; }
                    bool same = false, sameState = false;
                    int near = -1;
                    string looks = look(g);
                    // From the one before: it still looked like that then.
                    for (int i = Math.Max(0, FirstAtOrAfter(host, g.T - within) - 1); i < host.Count && host[i].T <= g.T + within; i++)
                    {
                        if (host[i].T < g.T - within - LongestSampleGapMs) continue;
                        if (same = look(host[i]) == looks) break; // whatever else there is, it is no difference
                        bool fits = host[i].F[3] == g.F[3];
                        // The one to name in the report is of the same state if there is one.
                        bool better = near < 0 || (inSameState == true && fits && !sameState)
                                      || ((inSameState != true || fits == sameState) && Math.Abs(host[i].T - g.T) < Math.Abs(host[near].T - g.T));
                        sameState |= fits;
                        if (better) near = i;
                    }
                    if (inSameState != null && inSameState != sameState) { End(); continue; }
                    if (same || near < 0 || also != null && also(g, within)) { End(); continue; }
                    if (first == null) (first, there) = (g, host[near]);
                    last = g;
                }
                End();

                void End()
                {
                    if (first != null && last!.T - first.T >= rule.FacesMs + (own ? (long)RoundTrip(first.T) : 0) + Lost(_host, first.T) + Lost(_guest, first.T))
                        found(first, there!, last.T - first.T);
                    first = last = null;
                }
            }
        }

        // What a game lost in a long frame around then: its wizard met its input that much later.
        private long Lost(Recording game, long t) =>
            game.Stalls.Where(s => t >= s.From - _rules["wiz"].WithinMs && t <= s.To + _rules["wiz"].WithinMs).Select(s => s.To - s.From).DefaultIfEmpty(0).Max();
    }
}
