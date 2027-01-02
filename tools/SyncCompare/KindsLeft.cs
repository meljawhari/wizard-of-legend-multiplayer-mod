using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Kinds of rows that were explained in every playthrough and still turned it red (package KINDSLEFT): each proven from the recording itself, never by a wider limit.
    internal sealed partial class Comparer
    {
        private static double Units(Rec a, int x, Rec b, int y) => Math.Sqrt(Math.Pow(a.Num(x) - b.Num(y), 2) + Math.Pow(a.Num(x + 1) - b.Num(y + 1), 2));

        // A soul fell onto a ghost and was taken before the host's next word (20 a second): it never lay on the guest's screen, which shows it come and go where that ghost is
        // (SpectatePatch.PlaceSouls; playthrough-earth 2026-12-30_14-49-56, 93.2 s and three more: 1.6 to 1.8 units from the host's). The glow of a soul and its burst are one frame
        // apart from nothing else. Only if somebody had fallen, the host's soul lay for no longer than a message and a frame, and the guest's glow, burst and spark are of one frame and one place.
        private bool SoulThatNeverLay(Rec h, Rec g)
        {
            const string Glow = "SparkleAura", Burst = "CursedAuraBurstEffect", Spark = "GenericSparkEmitter";
            const int MessageMs = 50, NewsMs = 250;
            const double SamePlace = 0.02, Drawn = 0.6, FromTheGhost = 2.5;
            if (h.Kind != "cos" || h.F[0] != g.F[0] || h.F[0] is not (Glow or Burst or Spark) || Units(h, 1, g, 1) > FromTheGhost) return false;
            static Rec? Of(IEnumerable<Rec> all, string name, Rec at, double near) => all.FirstOrDefault(c => c.F[0] == name && Units(c, 1, at, 1) <= near);
            Rec? InItsFrame(Recording game, string name, Rec at) => Of(game.OfItsFrame(game.InOrder("cos"), at.T), name, at, SamePlace);
            foreach (string name in new[] { Glow, Burst, Spark }) if (InItsFrame(_guest, name, g) == null) return false;
            long most = MessageMs + (long)_host.LongestFrame(h.T - MessageMs, h.T + MessageMs) + 1;
            var burst = h.F[0] == Burst ? h : Of(Between(_host.InOrder("cos"), h.T, h.T + most), Burst, h, Drawn) ?? InItsFrame(_host, Burst, h);
            if (burst == null || InItsFrame(_host, Spark, burst) == null || Of(Between(_host.InOrder("cos"), burst.T - most, burst.T), Glow, burst, Drawn) == null) return false;
            if (g.T < burst.T || g.T > burst.T + NewsMs) return false;
            return _host.Of("wst").Select(s => s.Key).Distinct().Any(slot => _host.InOrder("wst", slot).LastOrDefault(s => s.T <= h.T)?.F[0] == "Dead");
        }

        // Most bursts are heard and seen: the sound at the place of the effect, in one frame. How far apart the two screens' effects are is judged there, by some forty rules that say why (kind cos), and
        // the sound of the same burst only warned, for months, under a list of names whose cause nobody knew. Now it is judged once, with what it belongs to. Only if both screens have the same thing in
        // the frame of the sound, and the sound on the same side of it:
        //   an effect. Not the sprays that a dozen things share (dust, sparks, debris): they say nothing of what was heard, and no name that is only warned of itself.
        //   One that the recorder left out counts as well (kind hid) if the one beside which it did so stands there: that one's place is judged. A guest's crackle round the last boss had only such a
        //   burst (last-boss-3 2026-12-31_13-32-11, 61.7 s: every 30 ms one at a place that the game rolls).
        //   a strike of the same owner and skill (kind atk), at its very place: the whirl of a tornado, the slam of a lancer.
        //   the end of the same shot, no further apart than its end may be (WhereShotsEnded): the ball of a wizard that a blow stopped a frame later is over 1.6 units further on
        //   (moments-random-versus 2026-12-30_23-32-58, 28.6 s).
        private bool JudgedWithWhatItBelongsTo(Rec h, Rec g)
        {
            const double AtIt = 1, AtTheStrike = 0.02, AtTheEnd = 1, SameSide = 0.1; // the end is written in this frame or the next, with the place of the frame before: a Shock Volley bolt flies 0.8 units in it (spells-lightning 2026-12-30_13-36-15, 252.1 s)
            const int TogetherMs = 150, BesideMs = 101;
            const double Beside = 1.51;
            var rule = _rules["cos"];
            if (h.Kind != "snd" || h.F[0] != g.F[0]) return false;
            return rule.Distance > 0 && Both("cos", 1, AtIt, (a, b) => a.F[0] == b.F[0] && !a.F[0].EndsWith("Emitter", StringComparison.Ordinal) && !a.F[0].Contains('.')
                    && !rule.Ignore.Contains(a.F[0]) && !rule.AnyPlace.Contains(a.F[0]) && !rule.OpenPlaces.Contains(a.F[0]) && !rule.OnlyWarn.Contains(a.F[0]))
                || Both("atk", 2, AtTheStrike, (a, b) => a.F[0] == b.F[0] && a.F[1] == b.F[1] && Math.Abs(a.T - b.T) <= TogetherMs)
                || Units(h, 1, g, 1) <= EndsApart && Both("went", 0, AtTheEnd, OfTheSameShot);

            bool Both(string kind, int place, double near, Func<Rec, Rec, bool> isTheSame)
            {
                var here = With(_guest, g);
                return With(_host, h).Any(a => here.Any(b => isTheSame(a, b)
                    && (kind == "went" || Math.Abs(a.Num(place) - h.Num(1) - b.Num(place) + g.Num(1)) <= SameSide && Math.Abs(a.Num(place + 1) - h.Num(2) - b.Num(place + 1) + g.Num(2)) <= SameSide)));
                List<Rec> With(Recording game, Rec sound) => (kind == "went" ? Between(game.InOrder(kind), sound.T, sound.T + (long)game.LongestFrame(sound.T, sound.T + TogetherMs) + 1) : game.OfItsFrame(game.InOrder(kind), sound.T))
                    .Concat(kind == "cos" ? LeftOut(game, sound) : Enumerable.Empty<Rec>()).Where(r => Units(r, place, sound, 1) <= near).ToList();
            }

            // SyncRecorder.EffectShown: within SameEffectInterval of one of the name that it wrote, no further than SameEffectPlace from it.
            IEnumerable<Rec> LeftOut(Recording game, Rec sound) => game.OfItsFrame(game.InOrder("hid"), sound.T)
                .Where(o => Between(game.InOrder("cos"), o.T - BesideMs, o.T).Any(c => c.F[0] == o.F[0] && Units(c, 1, o, 1) <= Beside));

            bool OfTheSameShot(Rec a, Rec b) => a.Key[0] == 'p' && b.Key[0] == 'p' && Shot(_host, a) is { } there && Shot(_guest, b) is { } here && there.F[0] == here.F[0] && there.F[1] == here.F[1]
                && Math.Abs(there.T - here.T) <= TogetherMs;
            static Rec? Shot(Recording game, Rec end) => game.InOrder("prj", end.Key[1..]).LastOrDefault(p => p.T <= end.T);
        }

        // An arrow of a Phantom Archer breaks an icicle and flies on: a crackle without a burst, somewhere on its way. The archer aims at an enemy a few units off, so a hair between the screens turns the
        // fan by some degrees, and the same arrow breaks the icicle beside (spells-chaos 2026-12-31_00-37-43, 68.5 s: 1.6 units). Where the arrow ends is judged with itself (WhereShotsEnded). Only on the
        // way of the same shot on both screens, and no further apart than its ends may be.
        private bool OnTheWayOfTheSameShot(Rec h, Rec g)
        {
            const string Sound = "ChaosLightningCrackle";
            const int FliesMs = 500, TogetherMs = 150;
            const double Beside = 0.6; // an arrow breaks what its edge touches
            if (h.Kind != "snd" || h.F[0] != Sound || g.F[0] != Sound || Units(h, 1, g, 1) > EndsApart) return false;
            var here = Passing(_guest, g);
            return Passing(_host, h).Any(a => here.Any(b => a.Shot.F[0] == b.Shot.F[0] && a.Shot.F[1] == b.Shot.F[1] && Math.Abs(a.Shot.T - b.Shot.T) <= TogetherMs && Units(a.End, 0, b.End, 0) <= EndsApart));

            List<(Rec Shot, Rec End)> Passing(Recording game, Rec sound)
            {
                var all = new List<(Rec, Rec)>();
                foreach (var end in Between(game.InOrder("went"), sound.T, sound.T + FliesMs).Where(r => r.Key[0] == 'p'))
                    if (game.InOrder("prj", end.Key[1..]).LastOrDefault(p => p.T <= end.T) is { } shot && shot.T <= sound.T && FromTheWay(shot.Num(2), shot.Num(3), end.Num(0), end.Num(1), sound.Num(1), sound.Num(2)) <= Beside) all.Add((shot, end));
                return all;
            }
        }

        // A fan of fifteen such arrows flies through the icicles of a room, and each one that an arrow touches breaks with a crackle at the arrow. Where the archers aim differs by some degrees, and in which
        // picture an arrow is at an icicle by one or two: the same icicles broke on both screens, by other arrows or sooner than the other's, and a crackle without one of its own arrow near it was paired with
        // that of another (spells-chaos 2027-01-01_10-36-43, 67.1 s: 14.7 units; 04-44-41, 68.6 s: 12.2). Only if each screen's is at an arrow that the other shot too, from there and no further another way
        // than a shot may, and came as an icicle before that arrow broke, which broke on the other screen too.
        // The same arrow crackles once more where it meets a wall, with its spark and its burst. The fan 9 degrees round, that was 1.9 units beside the other screen's, and the two were paired with crackles at
        // icicles (spells-chaos 2027-01-02_06-10-53, 70.2 s: 5.3 units). So each of the two may lie at its icicle or at its wall. One whose time is over before a wall only bursts, without a sound: which of the
        // arrows get so far differs as well, so the other screen's has to have ended with a burst, heard or not.
        private bool EachAtItsArrowThatBrokeAnIcicle(Rec h, Rec g)
        {
            const string Sound = "ChaosLightningCrackle", Arrow = "PhantomArrow", Struck = "ImpactChaos", Breaks = "IcicleBreakEffect", Bursts = "ChaosLightningBurst", Spark = "HitSparkEmitter";
            const int FliesMs = 1000, TogetherMs = 150, BrokeWithinMs = 500;
            const double Beside = 0.6, PastItsEnd = 1.5, Ahead = 2, AtTheIcicle = 1, SameIcicle = 0.1, AtTheWall = 0.1, AheadOfIt = 1; // the arrow is counted at its middle, and bursts at its head
            return h.Kind == "snd" && h.F[0] == Sound && g.F[0] == Sound && AtOne(_host, h, _guest, false) && AtOne(_guest, g, _host, true);

            bool AtOne(Recording here, Rec sound, Recording there, bool onGuest) => BrokeOneOfBoth(here, sound, there) && OfAnArrowOfBoth(here, sound, there, onGuest, false)
                || MetAWall(here, sound) && OfAnArrowOfBoth(here, sound, there, onGuest, true);

            bool OfAnArrowOfBoth(Recording here, Rec sound, Recording there, bool onGuest, bool atItsEnd) =>
                Between(here.InOrder("prj"), sound.T - FliesMs, sound.T).Where(a => a.F[1] == Arrow && (atItsEnd ? EndedAt(here, a, sound) : OnItsWay(here, a, sound)) && TurnOf(here, a) is { } its && its.F[0] != Unsaid)
                    .Any(a => Between(there.InOrder("prj"), a.T - TogetherMs, a.T + TogetherMs).Any(b => b.F[0] == a.F[0] && b.F[1] == Arrow && Units(a, 2, b, 2) <= _rules["prj"].Distance
                        && TurnOf(there, b) is { } other && other.F[0] != Unsaid && (onGuest ? SameTurn(b, a, _rules["prj"]) : SameTurn(a, b, _rules["prj"]))
                        && (!atItsEnd || Burst(there, b))));

            static bool MetAWall(Recording game, Rec sound) => new[] { Bursts, Spark }.All(name => game.OfItsFrame(game.InOrder("cos"), sound.T).Any(c => c.F[0] == name && Units(c, 1, sound, 1) <= AtTheWall));

            static bool EndedAt(Recording game, Rec shot, Rec sound) => EndOf(game, shot) is { } end && Math.Abs(end.T - sound.T) <= StillMs && Units(end, 0, sound, 1) <= AheadOfIt;

            static bool Burst(Recording game, Rec shot) => EndOf(game, shot) is { } end
                && Between(game.InOrder("cos"), end.T - StillMs, end.T + StillMs).Any(c => c.F[0] == Bursts && Units(end, 0, c, 1) <= AheadOfIt);

            bool BrokeOneOfBoth(Recording here, Rec sound, Recording there) => here.OfItsFrame(here.InOrder("snd"), sound.T).Where(s => s.F[0] == Struck && Units(s, 1, sound, 1) <= Ahead)
                .Any(struck => here.OfItsFrame(here.InOrder("cos"), sound.T).Concat(here.OfItsFrame(here.InOrder("hid"), sound.T)).Where(i => i.F[0] == Breaks).Any(i => Units(i, 1, struck, 1) <= AtTheIcicle
                    && Broken(there, sound.T - BrokeWithinMs, sound.T + BrokeWithinMs).Any(o => Units(i, 1, o, 1) <= SameIcicle)));

            // One that the recorder left out as a repeat (kind "hid") broke all the same.
            static IEnumerable<Rec> Broken(Recording game, long from, long to) => Between(game.InOrder("cos"), from, to).Concat(Between(game.InOrder("hid"), from, to)).Where(r => r.F[0] == Breaks);

            static bool OnItsWay(Recording game, Rec shot, Rec sound)
            {
                if (Between(game.InOrder("went"), shot.T, shot.T + FliesMs).FirstOrDefault(w => w.Key == "p" + shot.Key && (w.T >= sound.T || game.AtMostAFrame(w.T, sound.T))) is not { } end) return false;
                double x = end.Num(0) - shot.Num(2), y = end.Num(1) - shot.Num(3), length = Math.Sqrt(x * x + y * y);
                if (length < 0.01) return false;
                double longer = (length + PastItsEnd) / length; // it is seen last a picture before it is over
                return FromTheWay(shot.Num(2), shot.Num(3), shot.Num(2) + x * longer, shot.Num(3) + y * longer, sound.Num(1), sound.Num(2)) <= Beside;
            }
        }

        // An enemy that dies in the middle of a leap flies some 20 units a second, and its copy is a few frames behind: the cry came 2.4 units back on the way that the host's had just taken
        // (leap-strike 2026-12-30_10-11-45, 72.3 s). Where an enemy is, is judged with itself within as long (kind ene). Only for the same enemy, dead within 0.1 s of the cry on both screens, and the cry where it lies.
        private bool DiesOnTheHostsWay(Rec h, Rec g, double distance)
        {
            const string Sound = "EnemyDead", Dead = "Dead";
            if (h.Kind != "snd" || Recording.SoundFamily(h.F[0]) != Sound || Recording.SoundFamily(g.F[0]) != Sound) return false;
            const int DyingMs = 100;
            foreach (string enemy in _host.Of("est").Select(s => s.Key).Distinct())
            {
                if (!DiesAt(_host, h) || !DiesAt(_guest, g)) continue;
                double x = h.Num(1), y = h.Num(2);
                foreach (var at in Between(_host.InOrder("ene", enemy), h.T - DyingMs - _rules["ene"].WithinMs, h.T).Reverse())
                {
                    if (FromTheWay(x, y, at.Num(0), at.Num(1), g.Num(1), g.Num(2)) <= distance) return true;
                    x = at.Num(0);
                    y = at.Num(1);
                }

                bool DiesAt(Recording game, Rec cry) => Between(game.InOrder("est", enemy), cry.T - DyingMs, cry.T + DyingMs).Any(s => s.F[0] == Dead)
                    && Between(game.InOrder("ene", enemy), cry.T - DyingMs, cry.T + DyingMs).Any(r => Units(r, 0, cry, 1) <= distance);
            }
            return false;
        }

        private static double FromTheWay(double fromX, double fromY, double toX, double toY, double x, double y)
        {
            double wayX = toX - fromX, wayY = toY - fromY, square = wayX * wayX + wayY * wayY;
            double part = square < 0.0001 ? 0 : Math.Clamp(((x - fromX) * wayX + (y - fromY) * wayY) / square, 0, 1);
            return Math.Sqrt(Math.Pow(x - fromX - part * wayX, 2) + Math.Pow(y - fromY - part * wayY, 2));
        }

        // A wizard that is called to its friends flies there, 90 units in 0.1 s, and the sound comes as it sets off. On a friend's screen its body, which goes by the host's places, had begun the way
        // before the state came: 13 units from where the host's set off, and right where the host's was one frame later (rooms-earth-1 2026-12-30_13-49-42, 57.6 s). Only for the same wizard,
        // in that state on both, and only on the way that the host's took in the first tenth of a second.
        private bool SetsOffOnTheHostsWay(Rec h, Rec g, double distance)
        {
            const string Sound = "FallRecover", Flight = "TeleToLoc";
            const int WayMs = 100, TogetherMs = 150;
            if (h.Kind != "snd" || h.F[0] != Sound || g.F[0] != Sound) return false;
            foreach (string slot in _host.Of("wst").Select(s => s.Key).Distinct())
            {
                if (!_host.OfItsFrame(_host.InOrder("wst", slot), h.T).Any(s => s.F[0] == Flight)
                    || !Between(_guest.InOrder("wst", slot), h.T - TogetherMs, h.T + TogetherMs).Any(s => s.F[0] == Flight && _guest.OfItsFrame(new List<Rec> { s }, g.T).Any())) continue;
                double x = h.Num(1), y = h.Num(2);
                foreach (var at in Between(_host.InOrder("wiz", slot), h.T, h.T + WayMs))
                {
                    if (FromTheWay(x, y, at.Num(0), at.Num(1), g.Num(1), g.Num(2)) <= distance) return true;
                    x = at.Num(0);
                    y = at.Num(1);
                }
            }
            return false;
        }

        // The lightning at the far end of a Chained Dash crackles six times where it struck. How far apart the two screens' strikes are is judged once, with the strike itself (kind atk); its sounds
        // counted the same thing six times more (playthrough-earth 2026-12-30_14-49-56, 981.2 and 1218.2 s). Only sounds at the very place of such a strike of the same wizard on each screen.
        private bool CrackleOfAStrikeThatIsJudged(Rec h, Rec g)
        {
            const string Strike = "ChainedDash";
            const int CracklesMs = 1000, TogetherMs = 150;
            const double SamePlace = 0.02;
            if (h.Kind != "snd" || h.F[0] != g.F[0] || h.F[0] is not ("BoltRailBasic" or "LightningBurst")) return false;
            Rec? Of(Recording game, Rec sound) => Between(game.InOrder("atk"), sound.T - CracklesMs, sound.T).LastOrDefault(a => a.F[1] == Strike && a.F[0].StartsWith('w') && Units(a, 2, sound, 1) <= SamePlace);
            return Of(_host, h) is { } there && Of(_guest, g) is { } here && there.F[0] == here.F[0] && Math.Abs(there.T - here.T) <= TogetherMs;
        }

        // Many blows at once: each ends the state before it after a frame or two, and what an enemy does between two of them (thaw, stand, strike) is as short. A message a guest gets of several blows shows
        // the last (playthrough-earth 2026-12-30_14-49-56, 887.5 s: three blobs, twelve blows in 0.6 s). Only if every one of these states of the host lies between two losses of health at most 80 ms
        // apart, there are at least four, and the guest's health went the same way: only values that the host had, and its last one of that time.
        private bool UnderABlowEveryFewFrames(string enemy, Rec first)
        {
            const int BlowsMs = 80, LeastBlows = 4, NewsMs = 250;
            var hosts = _host.InOrder("hp", "e" + enemy);
            var blows = Between(hosts, first.T - FlickerMs, first.T + FlickerMs).ToList();
            var glimpsed = Between(_host.InOrder("est", enemy), first.T, first.T + FlickerMs).ToList();
            var states = _host.InOrder("est", enemy);
            var shortOnes = glimpsed.Where(s => IndexIn(states, s) + 1 is int next && next < states.Count && states[next].T - s.T < _rules["est"].GlimpseMs).ToList();
            if (shortOnes.Count == 0 || blows.Count < LeastBlows) return false;
            foreach (var s in shortOnes)
            {
                var before = blows.LastOrDefault(b => _host.NotAfter(b.T, s.T));
                var after = blows.FirstOrDefault(b => !_host.NotAfter(b.T, s.T));
                if (before != null && before.Num(0) <= 0) continue; // the last blow ended it in this very frame
                if (before == null || after == null || after.T - before.T > BlowsMs) return false;
            }
            long from = blows[0].T, to = shortOnes[^1].T + BlowsMs;
            var losses = blows.Where(b => b.T <= to).ToList();
            var heard = Between(_guest.InOrder("hp", "e" + enemy), from, losses[^1].T + NewsMs).ToList();
            return heard.Count > 0 && heard.All(v => hosts.Any(b => b.F[0] == v.F[0])) && heard.Any(v => v.Num(0) <= losses[^1].Num(0));
        }

        // An orb of a boss strikes as it is made. The host's was known by its number already, the guest's not yet: one strike with two names. They are joined below, but the boss died in the next
        // frame, so the host's strikes had their reason to be alone and were gone before (playthrough-fire 2026-12-30_14-35-48, 1076.4 s: three and three, at the same places).
        // Only if the host has at least as many of that name around then, one of an enemy at this very place, and the guest makes one of the enemies in that frame.
        private bool KnownByItsNumberThere(Rec strike)
        {
            const int TogetherMs = 150;
            const double SamePlace = 0.1;
            if (strike.Kind != "atk" || strike.F[0] != "-") return false;
            List<Rec> Its(Recording game) => Between(game.InOrder("atk"), strike.T - TogetherMs, strike.T + TogetherMs).Where(a => a.F[1] == strike.F[1]).ToList();
            var hosts = Its(_host);
            return hosts.Count >= Its(_guest).Count && hosts.Any(a => a.F[0].StartsWith('e') && Units(a, 2, strike, 2) <= SamePlace)
                && _guest.OfItsFrame(_guest.InOrder("est"), strike.T).Any(s => s.F[0] == "Spawn");
        }

        // The shot that breaks a knight's shield is still thrown back by it on the host, with a spark at the edge of the shield. The guests hear that the shield broke, and show that at the same place;
        // for the one spark under it no word is sent (playthrough-earth 2026-12-30_14-49-56, 1005.4 s). Only a spark in the frame in which the shield breaks on the host, if the guest shows the breaking.
        private bool SparkUnderABreakingShield(string name, Rec spark)
        {
            const string Breaks = "ReflectShieldBreak";
            const int NewsMs = 300;
            const double Edge = 2.5, SamePlace = 0.5;
            if (name != "ReflectEffect") return false;
            return _host.OfItsFrame(_host.InOrder("snd"), spark.T).FirstOrDefault(s => s.F[0] == Breaks && Units(s, 1, spark, 1) <= Edge) is { } there
                && Between(_guest.InOrder("snd"), there.T, there.T + NewsMs).Any(s => s.F[0] == Breaks && Units(s, 1, there, 1) <= SamePlace);
        }
    }
}
