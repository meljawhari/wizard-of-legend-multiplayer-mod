using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A thrown weapon was at the end of its flight just before a wall. On one screen it lay half a unit further on, met the wall in its last picture and sparked there; on the other it was
        // over without a spark (step-ways 2026-12-30_19-09-28, 130.7 s: a Chaos Weapon, 0.4 units; step-ways-versus 19-14-52, 143.9 s: an Ice Lance, 1.3). Only the spark, only of a cast that both
        // screens show and that flew as long on both, and only if nobody stood there and nobody was hit.
        private bool AtTheWallAsItsFlightWasOver(Rec spark, Recording here, Recording there)
        {
            const int SameCastMs = 150, AsLongMs = 34, LongestMs = 3000;
            const double AtIt = 1.5, Clear = 1.5;
            if (spark.F[0] != "HitSparkEmitter") return false;
            double Off(Rec r, int of) => Math.Sqrt(Math.Pow(r.Num(of) - spark.Num(1), 2) + Math.Pow(r.Num(of + 1) - spark.Num(2), 2));
            if (here.WithinAFrameOf(here.InOrder("hit"), spark.T).Any() || Between(there.InOrder("hit"), spark.T - SameCastMs, spark.T + SameCastMs).Any()) return false;
            foreach (string kind in new[] { "wiz", "ene" })
                foreach (string who in here.Of(kind).Select(r => r.Key).Distinct())
                    if (PlaceAt(here.InOrder(kind, who), spark.T) is var (x, y) && Math.Sqrt(Math.Pow(x - spark.Num(1), 2) + Math.Pow(y - spark.Num(2), 2)) <= Clear) return false;
            foreach (var end in here.OfItsFrame(here.InOrder("went"), spark.T).Where(r => r.Key.StartsWith('a') && Off(r, 0) <= AtIt))
            {
                var cast = Between(here.InOrder("atk"), end.T - LongestMs, end.T).LastOrDefault(a => a.Key == end.Key[1..]);
                if (cast == null || !cast.F[0].StartsWith('w')) continue;
                foreach (var twin in Between(there.InOrder("atk"), cast.T - SameCastMs, cast.T + SameCastMs).Where(a => a.F[0] == cast.F[0] && a.F[1] == cast.F[1]))
                    if (there.InOrder("went").Find(r => r.T >= twin.T && r.Key == "a" + twin.Key) is { } over && Math.Abs(over.T - twin.T - (end.T - cast.T)) <= AsLongMs && Off(over, 0) <= AtIt) return true;
            }
            return false;
        }

        // The shot of a guest's own wizard ends at its own touch and stays gone, even if the host's missed: its blast was seen already (FriendShots.cs of the mod
        // says why). A meeting with another shot is no such touch: there the own shot goes on until the host's word (ShotsMeet.cs), so one that ends is told. So its smoke and blast are there, and on the host's screen come those of the rest of its flight. Only for the own shot, only if it did touch
        // somebody as it ended on the guest's screen, and only for what lies at that end there, or on the further way here
        // (playthrough-rush 2026-12-28_21-39-29, 312.0 s). The blow is the host's in any case, and the health is judged by its own rule.
        private bool OwnShotThatTheHostsMissed(Rec h, Rec g)
        {
            const int EndsWithinMs = 60, SameCastMs = 400, LongestMs = 5000, SamePictureMs = 50;
            const double Beside = 1.5;
            string own = "w" + _guest.Slot;
            if (_guest.Slot == "0") return false;
            foreach (var mine in Between(_guest.InOrder("prj"), Math.Min(h.T, g.T) - LongestMs, Math.Max(h.T, g.T)).Where(p => p.F[0] == own))
            {
                if (EndOf(_guest, mine) is not { } end || !Touched(end)) continue;
                var near = Between(_host.InOrder("prj"), mine.T - SameCastMs, mine.T + SameCastMs).Where(p => p.F[0] == own && p.F[1] == mine.F[1] && Off(p, 2, mine, 2) <= Beside)
                    .OrderBy(p => Math.Abs(p.T - mine.T)).ToList();
                // Of several that one cast let go of at once, the one that began where this one did: the four shards of Frost Wing Dash begin within a unit of each other, and the
                // first of them flew elsewhere (moments-random-fight 2026-12-29_18-57-21, 306.9 s).
                var theirs = near.Count == 0 ? null : near.Where(p => Math.Abs(p.T - near[0].T) <= SamePictureMs).OrderBy(p => Off(p, 2, mine, 2)).First();
                if (theirs == null || EndOf(_host, theirs) is not { } there || there.T - theirs.T <= end.T - mine.T || Off(there, 0, end, 0) <= Beside) continue;
                if (Math.Abs(g.T - end.T) <= EndsWithinMs && Off(end, 0, g, 1) <= Beside && Math.Abs(h.T - there.T) <= EndsWithinMs && Off(there, 0, h, 1) <= Beside) return true;
                if (h.T - theirs.T > end.T - mine.T && h.T <= there.T + EndsWithinMs && FromTheWay(theirs, there, h) <= Beside) return true;
            }
            return ThrownAsTheTimeSlowedDown();

            // The slow motion fell into the throw. The guest's third shard of Frost Fan had left 41 ms before it and met an enemy; the host's left 0.6 s later, in it, and passed where that enemy had
            // died meanwhile (moments-random-fight 2026-12-31_18-38-05, 27.6 s: 3.7 units). Such a pair is told by where it began and where it flew, for the next shard begins 0.3 units beside it and
            // flies 15 degrees off; and how long the two flew says nothing there, so the way counts. Only the two ends: nothing on the way.
            bool ThrownAsTheTimeSlowedDown()
            {
                const double SamePlace = 0.15, SameWay = 5;
                foreach (var mine in Between(_guest.InOrder("prj"), g.T - LongestMs, g.T).Where(p => p.F[0] == own))
                {
                    if (EndOf(_guest, mine) is not { } end || !Touched(end) || Math.Abs(g.T - end.T) > EndsWithinMs || Off(end, 0, g, 1) > Beside) continue;
                    foreach (var theirs in Between(_host.InOrder("prj"), mine.T - LongestMs, mine.T + LongestMs).Where(p => p.F[0] == own && p.F[1] == mine.F[1] && Off(p, 2, mine, 2) <= SamePlace && PutOffBySlowMotion(p.T, mine.T)))
                        if (EndOf(_host, theirs) is { } there && Off(there, 0, theirs, 2) > Off(end, 0, mine, 2) + Beside && Turned(Way(theirs, there), Way(mine, end)) <= SameWay
                            && Math.Abs(h.T - there.T) <= EndsWithinMs && Off(there, 0, h, 1) <= Beside) return true;
                }
                return false;

                static double Way(Rec began, Rec ended) => Math.Atan2(ended.Num(1) - began.Num(3), ended.Num(0) - began.Num(2)) * 180 / Math.PI;
                static double Turned(double a, double b) => Math.Abs((a - b + 540) % 360 - 180);
            }
            bool Touched(Rec end) => Between(_guest.InOrder("hit"), end.T - EndsWithinMs, end.T + EndsWithinMs).Any(r => r.Key != own && r.F.Contains(own));
            static double Off(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));
            static double FromTheWay(Rec began, Rec ended, Rec effect)
            {
                double x = ended.Num(0) - began.Num(2), y = ended.Num(1) - began.Num(3), toX = effect.Num(1) - began.Num(2), toY = effect.Num(2) - began.Num(3), square = x * x + y * y;
                double along = square < 0.01 ? 0 : Math.Clamp((toX * x + toY * y) / square, 0, 1);
                return Math.Sqrt(Math.Pow(toX - along * x, 2) + Math.Pow(toY - along * y, 2));
            }
        }

        // A fireball's blast strikes everybody near, each with a spark on its own body. A friend's ball had killed the knight on the host first, and the copy of the guest's own ball flew on to the wall; here
        // the own ball burst on that knight, and the spark on another one, 2.9 units off, was compared with the one at the wall (memory-floors 2027-01-01_08-22-13, 53.5 s). A ball is written as gone 0.35 s
        // after it burst, so OwnShotThatTheHostsMissed never meets one: its explosion says when. Only the own ball, only if the host's copy of that cast burst later in its flight and elsewhere, with the
        // host's spark there, and only a spark on a body that the own wizard struck in that blast on this screen alone.
        private bool BlastOfTheOwnBallThatFlewOnThere(Rec h, Rec g)
        {
            const string Ball = "Fireball", Bursts = "FireExplosion", Spark = "HitSparkEmitter";
            const int BurstMs = 40, SameCastMs = 400, LongestMs = 2000;
            const double Beside = 1.5, SamePlace = 0.1, BlastUnits = 4;
            string own = "w" + _guest.Slot;
            if (_guest.Slot == "0" || h.F[0] != Spark || g.F[0] != Spark || !LookOfABlowOfTheGuestsOnly(g.F[0], g)) return false;
            if (!_guest.OfItsFrame(_guest.InOrder("hit"), g.T).Any(b => b.F.Length > 2 && b.F[2] == own)) return false;
            foreach (var mine in Between(_guest.InOrder("prj"), g.T - LongestMs, g.T).Where(p => p.F[0] == own && p.F[1] == Ball))
            {
                if (Burst(_guest, mine) is not { } here || Math.Abs(g.T - here.T) > BurstMs || Off(here, 1, g, 1) > BlastUnits) continue;
                var theirs = Between(_host.InOrder("prj"), mine.T - SameCastMs, mine.T + SameCastMs).Where(p => p.F[0] == own && p.F[1] == Ball && Off(p, 2, mine, 2) <= Beside)
                    .OrderBy(p => Math.Abs(p.T - mine.T)).FirstOrDefault();
                if (theirs != null && Burst(_host, theirs) is { } there && there.T - theirs.T > here.T - mine.T && Off(there, 1, here, 1) > Beside
                    && Math.Abs(h.T - there.T) <= BurstMs && Off(there, 1, h, 1) <= SamePlace) return true;
            }
            return false;

            static Rec? Burst(Recording game, Rec ball) => EndOf(game, ball) is { } end
                ? Between(game.InOrder("cos"), ball.T, end.T).FirstOrDefault(c => c.F[0] == Bursts && Off(c, 1, end, 0) <= SamePlace) : null;
            static double Off(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));
        }

        // The earth boss's stones come out of the floor one after the other and break what flies there. A guest's own shot is thrown some 60 ms before the host's copy of it, so it is that much
        // further when the same stone rises: two Fire Arcs ended 1.5 units further along (playthrough-hard 2026-12-30_14-26-02, 354.4 s). Only the own shot, thrown alike on both screens, and
        // only if it ended on each of them beside a stone that rose just then, and that rose at the same place on the other.
        private bool EndOfAnOwnShotAtARisingStone(Rec spark, Recording game)
        {
            const string Rises = "RockFormShort";
            const int EndsWithinMs = 60, SameCastMs = 200, JustRoseMs = 150, StonesApartMs = 300, LongestMs = 5000;
            const double Beside = 1.5, SamePlace = 0.1, SameWay = 5;
            if (_guest.Slot == "0") return false;
            string own = "w" + _guest.Slot;
            var other = ReferenceEquals(game, _host) ? _guest : _host;
            return Between(game.InOrder("prj"), spark.T - LongestMs, spark.T).Any(shot => shot.F[0] == own && EndOf(game, shot) is { } end && Math.Abs(end.T - spark.T) <= EndsWithinMs
                && Length(end, 0, spark, 1) <= Beside && AtAStone(game, end, other)
                && Between(other.InOrder("prj"), shot.T - SameCastMs, shot.T + SameCastMs).Any(its => its.F[0] == own && its.F[1] == shot.F[1] && Length(its, 2, shot, 2) <= Beside && Alike(shot, its)
                    && EndOf(other, its) is { } there && AtAStone(other, there, game)));

            bool AtAStone(Recording here, Rec end, Recording there) => Between(here.InOrder("snd"), end.T - JustRoseMs, end.T).Any(stone => stone.F[0] == Rises && Length(stone, 1, end, 0) <= Beside
                && Between(there.InOrder("snd"), stone.T - StonesApartMs, stone.T + StonesApartMs).Any(same => same.F[0] == Rises && Length(same, 1, stone, 1) <= SamePlace));
            bool Alike(Rec shot, Rec its) => TurnOf(game, shot) is { } a && TurnOf(other, its) is { } b && Says(a) && Says(b) && Math.Abs(Math.IEEERemainder(a.Num(0) - b.Num(0), 360)) <= SameWay;
            static double Length(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));
        }

        // LEFT-ON-PURPOSE 10: the own Thunder Orb bursts at once at whom it touches, and once more where the host's did. Its player hears of the enemy later than the host knows: it had died there,
        // was being thrown by a blow or had begun to evade everything, and the host's orb flew past (playthrough-earth 2026-12-30_14-49-56: 11 of 221 orbs). Only the own orb, only at one that its
        // burst struck here, only if the host's threw one too that did not burst there, and only if one of the three happened to that very one just before (or as the news of the throw came).
        // Not if it evaded by a roll of the dice, its chance below 1: that roll is the same on every screen (EvadeDice.cs of the mod), so another outcome is a fault.
        private bool OwnOrbAtOneThatWasGone(Rec burst)
        {
            const string Orb = "ThunderOrbBasic", Thrown = "ThunderOrbProjectile";
            const int StrikesWithinMs = 40, JustBeforeMs = 250, SoonAfterMs = 60, FliesMs = 400;
            const double Beside = 1.5;
            string own = "w" + _guest.Slot;
            if (_guest.Slot == "0" || burst.F[0] != own || burst.F[1] != Orb) return false;
            if (!Between(_host.InOrder("prj"), burst.T - FliesMs, burst.T + SoonAfterMs).Any(p => p.F[0] == own && p.F[1] == Thrown)) return false;
            if (Between(_host.InOrder("snd"), burst.T - JustBeforeMs, burst.T + JustBeforeMs).Any(r => r.F[0] == "ImpactEvade" && Off(r, 1) <= Beside && !SureThen(r.T))) return false;
            return Between(_guest.InOrder("hit"), burst.T - StrikesWithinMs, burst.T + StrikesWithinMs).Where(r => r.Key != own && r.F.Contains(own)).Select(r => r.Key).Distinct().Any(WasGone);

            bool WasGone(string whom)
            {
                // The host's orb struck it as well: what became of it then came from that (soak-versus-4p 2026-12-30_15-26-47, 1345.1 s, which hid the evade at 1344.9 s).
                if (Between(_host.InOrder("hit"), burst.T - StrikesWithinMs, burst.T + JustBeforeMs).Any(r => r.Key == whom && r.F.Contains(own))) return false;
                bool enemy = whom.StartsWith('e');
                return enemy && Between(_host.InOrder("edie"), burst.T - JustBeforeMs, burst.T + SoonAfterMs).Any(r => r.Key == whom[1..])
                    || Between(_host.InOrder(enemy ? "est" : "wst"), burst.T - JustBeforeMs, burst.T + SoonAfterMs).Any(r => r.Key == whom[1..] && r.F[0] is ("Hurt" or "Dead"))
                    || Between(_host.InOrder("num"), burst.T - JustBeforeMs, burst.T + SoonAfterMs).Any(r => r.Key == whom && r.F[0] == "Health.evadeStat" && r.Num(1) >= 1);
            }

            // Somebody whom the burst struck here evades everything then, as in a dash: no dice.
            bool SureThen(long t) => Between(_guest.InOrder("hit"), burst.T - StrikesWithinMs, burst.T + StrikesWithinMs).Any(r => r.F.Contains(own)
                && _host.InOrder("num").FindLast(n => n.T <= t && n.Key == r.Key && n.F[0] == "Health.evadeStat") is { } chance && chance.Num(1) >= 1);
            double Off(Rec r, int of) => Math.Sqrt(Math.Pow(r.Num(of) - burst.Num(2), 2) + Math.Pow(r.Num(of + 1) - burst.Num(3), 2));
        }

        // A dart of Shock Volley goes on from whom it touched to the next one, and a guest's own does so at once (ReboundSync.cs of the mod). Where the host's passed that
        // enemy by, it flew straight on, and its end is told only when the guest's is over as well: a flight takes a quarter of a second. So the two sparks at their ends lie
        // apart (spells-lightning 2026-12-29_18-37-24, 97.2 s: thrown alike, 16 degrees down, at a knight that a pull had moved). Only the own dart, only if both were thrown
        // the same way, the guest's struck an enemy or another wizard (spells-versus-lightning-guest 2026-12-29_20-30-51, 196.7 s) in its flight and left its way, and the host's kept to it. Whom the host's touched is told, so the other way round counts.
        // Each spark is looked at for itself: two such darts of one volley end within a tenth of a second (18-17-40, 97.8 s).
        private List<(Rec Host, Rec Guest)>? _turnedDarts; // where they ended

        // Why: above _turnedDarts.
        private bool EndOfADartThatPassedOnTheHost(Rec spark, Recording game)
        {
            const string Dart = "ShockDart";
            const int EndsWithinMs = 60, SameCastMs = 200;
            const double Beside = 1.5, SameWay = 5, OnItsWay = 1;
            _turnedDarts ??= Find().ToList();
            return _turnedDarts.Exists(d => (game == _host ? d.Host : d.Guest) is var end && Math.Abs(spark.T - end.T) <= EndsWithinMs && Off(end, 0, spark, 1) <= Beside);

            IEnumerable<(Rec, Rec)> Find()
            {
                string own = "w" + _guest.Slot;
                if (_guest.Slot == "0") yield break;
                foreach (var mine in _guest.InOrder("prj").Where(p => p.F[0] == own && p.F[1] == Dart))
                {
                    if (EndOf(_guest, mine) is not { } end || WayOf(_guest, mine) is not { } way || FromTheLine(mine, way, end) <= Beside
                        || !Between(_guest.InOrder("hit"), mine.T, end.T).Any(r => r.Key != own && r.F.Contains(own))) continue;
                    var theirs = Between(_host.InOrder("prj"), mine.T - SameCastMs, mine.T + SameCastMs).Where(p => p.F[0] == own && p.F[1] == mine.F[1] && Off(p, 2, mine, 2) <= Beside
                        && WayOf(_host, p) is { } its && Math.Abs(Math.IEEERemainder(its - way, 360)) <= SameWay).OrderBy(p => Math.Abs(p.T - mine.T)).FirstOrDefault();
                    if (theirs != null && EndOf(_host, theirs) is { } there && FromTheLine(theirs, WayOf(_host, theirs)!.Value, there) <= OnItsWay) yield return (there, end);
                }
            }

            double? WayOf(Recording game, Rec shot) => TurnOf(game, shot) is { } turn && turn.F[0] != Unsaid ? turn.Num(0) : null;
            static double Off(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));

            // From the half line on which it was thrown.
            static double FromTheLine(Rec shot, double degrees, Rec at)
            {
                double x = at.Num(0) - shot.Num(2), y = at.Num(1) - shot.Num(3), turn = degrees * Math.PI / 180, along = Math.Max(0, x * Math.Cos(turn) + y * Math.Sin(turn));
                return Math.Sqrt(Math.Pow(x - along * Math.Cos(turn), 2) + Math.Pow(y - along * Math.Sin(turn), 2));
            }
        }

        // The guest's waits unseen for the host's word, a quarter of a second at most, before it is taken away.
        private bool IsTheEndOfAnOwnDart(Recording game, Rec spark) => Between(game.InOrder("prj"), spark.T - 1000, spark.T).Any(p => p.F[0] == "w" + _guest.Slot && p.F[1] == "ShockDart"
            && EndOf(game, p) is { } end && end.T >= spark.T - 60 && end.T <= spark.T + (game == _guest ? 250 : 60)
            && (end.T > spark.T + 60 || Math.Sqrt(Math.Pow(end.Num(0) - spark.Num(1), 2) + Math.Pow(end.Num(1) - spark.Num(2), 2)) <= 1.5));

        // The own dart is thrown a little sooner here than on the host, and strikes the enemy where it stands on this screen. A blow was throwing that one: the host's dart met it a tenth of a second
        // later and 1.84 units further on. Both sprang back the same way from there, and their last sparks lay as far apart as the enemy had been, 1.67 units (spells-lightning 2026-12-30_17-33-18,
        // 95.3 s). Only the ends of one dart that struck the same enemy on both and flew on alike, as long and as far to the same side, to within what it flies in a frame; and only if the host's enemy
        // had been a moment before where the guest's was struck.
        // Since DOUBLEDREST the guest's dart, over and unseen, waits for the host's word and is then taken away at the host's place, without a second burst: four rows of 1.5 to 2.0 units, taken away
        // 97 to 134 ms after their spark (spells-lightning 2026-12-31_14-02-34, 32.9 to 37.7 s). So its end counts too if it lies just where the host's burst.
        // The flash of a blow is shown at the enemy, not at the dart, and an enemy that is struck at its edge has it beside the dart's line: of 200 flashes in 14 runs 185 lay within half a unit of it, 13 up
        // to one, the next at 1.4 (another dart's). A knight in the air had sunk 0.7 units since the volley began (2026-12-31_16-16-18, 38.5 s: 0.70 and 0.73 beside it, sparks 1.69 apart, blows 1.20).
        // So up to one unit, and beyond half a unit only if it is as far beside it on both screens.
        private bool EndOfADartFromWhereItsTargetWasThen(Rec h, Rec g)
        {
            const int EndsWithinMs = 60, SameCastMs = 200, AsLongMs = 35, BeforeMs = 250, StepMs = 10, WaitsMs = 250;
            const double Beside = 1.5, SameWay = 5, SameEnd = 0.7, OnTheWay = 0.5, BesideTheLine = 1, AsFarBeside = 0.25, Farthest = 3, JustThere = 0.05;
            if (_guest.Slot == "0" || g.F[0] != h.F[0]) return false;
            string own = "w" + _guest.Slot;
            return Ending(_guest, g).Any(mine => Ending(_host, h).Any(theirs => Math.Abs(mine.T - theirs.T) <= SameCastMs && Off(mine, 2, theirs, 2) <= Beside
                && WayOf(_guest, mine) is { } way && WayOf(_host, theirs) is { } its && Math.Abs(Math.IEEERemainder(its - way, 360)) <= SameWay
                && Touches(_guest, mine, g).Any(a => Touches(_host, theirs, h).Any(b => a.Enemy == b.Enemy && Off(a.Flash, 1, b.Flash, 1) <= Farthest && (Math.Max(a.FromLine, b.FromLine) <= OnTheWay || Math.Abs(a.FromLine - b.FromLine) <= AsFarBeside)
                    && Math.Abs((g.T - a.Flash.T) - (h.T - b.Flash.T)) <= AsLongMs
                    && Length(g.Num(1) - a.Flash.Num(1) - h.Num(1) + b.Flash.Num(1), g.Num(2) - a.Flash.Num(2) - h.Num(2) + b.Flash.Num(2)) <= SameEnd
                    && WasThere(a.Enemy, a.Flash.T, b.Flash.T)))));

            IEnumerable<Rec> Ending(Recording game, Rec spark) => Between(game.InOrder("prj"), spark.T - 1000, spark.T).Where(p => p.F[0] == own && p.F[1] == "ShockDart"
                && EndOf(game, p) is { } end && (Math.Abs(end.T - spark.T) <= EndsWithinMs && Off(end, 0, spark, 1) <= Beside || game == _guest && WaitedForTheWord(end)));

            bool WaitedForTheWord(Rec end) => end.T > g.T && end.T - g.T <= WaitsMs && Off(end, 0, h, 1) <= JustThere;

            // Its blow and the flash of it, on the way that it was thrown.
            IEnumerable<(string Enemy, Rec Flash, double FromLine)> Touches(Recording game, Rec dart, Rec spark) =>
                from hit in Between(game.InOrder("hit"), dart.T, spark.T - 1)
                where hit.Key.StartsWith('e') && hit.F.Contains(own) && PlaceAt(game.InOrder("ene", hit.Key[1..]), hit.T) is not null
                // One that the recorder left out beside another is said with its place (2026-12-31_23-56-45, 98.4 s).
                from flash in game.OfItsFrame(game.InOrder("cos"), hit.T).Concat(game.OfItsFrame(game.InOrder("hid"), hit.T))
                where flash.F[0] == spark.F[0] && PlaceAt(game.InOrder("ene", hit.Key[1..]), hit.T) is var (x, y) && Length(flash.Num(1) - x, flash.Num(2) - y) <= Beside
                let off = FromTheLine(dart, WayOf(game, dart)!.Value, flash.Num(1), flash.Num(2))
                where off <= BesideTheLine
                select (hit.Key[1..], flash, off);

            bool WasThere(string enemy, long here, long there) => PlaceAt(_guest.InOrder("ene", enemy), here) is var (x, y)
                && Enumerable.Range(0, BeforeMs / StepMs + 1).Any(back => PlaceAt(_host.InOrder("ene", enemy), there - back * StepMs) is var (atX, atY) && Length(atX - x, atY - y) <= OnTheWay);

            double? WayOf(Recording game, Rec shot) => TurnOf(game, shot) is { } turn && turn.F[0] != Unsaid ? turn.Num(0) : null;
            static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
            static double Off(Rec a, int ofA, Rec b, int ofB) => Length(a.Num(ofA) - b.Num(ofB), a.Num(ofA + 1) - b.Num(ofB + 1));
            static double FromTheLine(Rec shot, double degrees, double atX, double atY)
            {
                double x = atX - shot.Num(2), y = atY - shot.Num(3), turn = degrees * Math.PI / 180;
                return x * Math.Cos(turn) + y * Math.Sin(turn) < 0 ? double.MaxValue : Math.Abs(y * Math.Cos(turn) - x * Math.Sin(turn));
            }
        }
    }
}
