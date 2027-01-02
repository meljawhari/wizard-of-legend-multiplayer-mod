using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // Which way a shot, a strike or a warning is turned and how large it is (kind "turn": "a", "p" or "w" and the number of the record of atk, prj
    // or warn it belongs to, degrees, size; "-": not said; "cut": something met it or steered it before it was looked at twice, and the way is the one until then; "unsent": it had no way yet, a second record tells once it is thrown, and the last one counts). Judged with the pair that atk, prj and warn find. Older recordings have none.
    internal sealed partial class Comparer
    {
        private const string Unsaid = "-";
        private const double LeastSize = 0.01;

        private Dictionary<(Recording, string), Rec>? _turns;

        /// <summary>How far apart they were on the two screens, by kind: also what is within the limits.</summary>
        internal readonly SortedDictionary<string, List<double>> TurnedBy = new(StringComparer.Ordinal), SizedBy = new(StringComparer.Ordinal);

        /// <summary>Pairs whose direction could not be judged, by kind: only one screen says it, or none does (over within two frames, or it turns by itself).</summary>
        internal readonly SortedDictionary<string, (int One, int None)> TurnUnsaid = new(StringComparer.Ordinal);

        private static bool Says(Rec? turn) => turn != null && turn.F[0] != Unsaid;

        // What lay still on the host's screen each time, at three moments or more. Of a ball that spins or a shot that homes it is chance on either screen
        // (a Fire Arc: 99.8 % turning on hosts, 99.7 % on guests, in the recordings of 2026-12-28), and one volley shows too little: the five shurikens of the
        // fire boss lay still on one host and turned on another. So a shot of a volley is only judged by volleys: single shurikens lay still on every host.
        private const int StillMoments = 3;
        private HashSet<(string, string, bool)>? _still;

        private bool InAVolley(Rec made)
        {
            return _host.WithinAFrameOf(_host.InOrder(made.Kind), made.T).Any(o => o != made && o.F[0] == made.F[0] && o.F[1] == made.F[1]);
        }

        // Nobody knows whether it would have gone on turning by itself, so it is no proof that its kind lies still: a flame that touched somebody after 16 ms had a way on the host, and
        // the guest's, which touched nobody yet, turned as they all do (moments-random 2026-12-28_22-49-51, 64.0 s).
        private static bool WasCut(Rec? turn) => turn != null && turn.F.Length > 2 && turn.F[2] is "cut" or "unsent";

        // Its way is given only later, as with the small balls around a Chaos Ball: a picture earlier on one screen than on the other. That is not turning
        // (attack-meets-4 2026-12-29_15-09-22, 179.3 s).
        private static bool HadNoWayYet(Rec turn) => turn.F.Length > 2 && turn.F[2] == "unsent";

        // The game bends their way a little in each step of its physics, into an arc (SwordThrowProjectile.FixedUpdate, ShockDragon.FixedUpdate): whether two looks a frame apart call that still is
        // chance on either screen (turning: Sword Throw 400 of 1466, Shock Dragon 385 of 622, counted on 2026-12-29), and a run with few of them can have only still ones on the host's (spells-air
        // 2026-12-29_02-43-39, 235.3 s; moments-random 2026-12-28_13-31-11, 86.6 s: all three). Which way they fly is still compared, where both screens say it.
        // A mine of Fire Mine Dash goes over from one way to another in its first 0.75 s, at once where it touches a wall (FireMine.FixedUpdate, HandleWallCollision): "-" for 2 of 213 on hosts and 20 of
        // 503 on guests, counted on 2026-12-30 (soak-versus-4p 15-26-47, ten rows).
        // It turns after the one that it goes for, so whether two looks at it say one way goes by how he moves. In a whole sweep some turn on the host too, and then nothing is asked; in a part of one
        // all nine lay still there by chance (spells-fire 2027-01-01_19-27-02, 42.5 and 42.9 s: a knight that was being thrown; the ends 0.3 units apart).
        private static readonly HashSet<string> Homes = new(StringComparer.Ordinal) { "HomingMissile" };
        private static readonly HashSet<string> FliesAnArc = new(StringComparer.Ordinal) { "SwordThrow", "ShockDragon", "FireMine" };

        // It lay still on the host's screen, as each of its kind there does, and on the guest's it was turning. One that was over before the second
        // look has no record.
        private bool UnsaidHere(Rec h, Rec g)
        {
            if (h.Kind == "prj" && Homes.Contains(h.F[1])) return false;
            if (h.Kind == "prj" && FliesAnArc.Contains(h.F[1]) || !Says(TurnOf(_host, h)) || WasCut(TurnOf(_host, h)) || TurnOf(_guest, g) is not { } here || Says(here) || HadNoWayYet(here)) return false;
            _still ??= new[] { "atk", "prj", "warn" }.SelectMany(_host.Of).Where(r => TurnOf(_host, r) is { } turn && !WasCut(turn)).GroupBy(r => (r.Kind, r.F[1], InAVolley(r)))
                .Where(all => all.All(r => Says(TurnOf(_host, r))) && all.Select(r => r.T / 1000).Distinct().Count() >= StillMoments).Select(all => all.Key).ToHashSet();
            return _still.Contains((h.Kind, h.F[1], InAVolley(h))) && !By(g, MakerWasStopped(g, here)) && !By(g, LongFrameBetweenTheLooks(g, here)) && !By(g, OfTheClosingFan(h, g));
        }

        // The rogue of a guest's own wizard is ahead of the host's by the way there, and its slash is to be seen 0.05 s after the turn. The guest writes down that the host's word of the way came after
        // that, and which way it was (kind "late"; soak-versus-4p 2026-12-30_15-26-47, 1575.6 s: 47 degrees, the host's turned 52 ms later). Only if that was the host's way, and only if the word
        // could not be there in time: one that the mod sends or takes up late is a fault.
        private bool SeenBeforeTheWordOfItsWay(Rec h, Rec g)
        {
            const int SeenAfterMs = 45, SameWay = 3, ToldMs = 34; // RogueTurns.BlowSec; whole degrees on both sides; a frame until it is sent and one until it is taken up
            return g.F[1] == "UsePhantomRoguesBasic" && TurnOf(_host, h) is { } way && Says(way)
                && _guest.InOrder("late", "a" + g.Key).Exists(word => Math.Abs(Math.IEEERemainder(word.Num(0) - way.Num(0), 360)) <= SameWay)
                && h.T + RoundTrip(h.T) / 2 + ToldMs >= g.T + SeenAfterMs;
        }

        // It touched somebody on the guest's screen only, and struck there. The guest heard that the host's met nobody, writes that down (kind "only"), and has nothing to take back with
        // (the same run, 724.3 s). The word belongs to this one strike.
        private bool OfARogueThatMetHereOnly(Rec g)
        {
            return g.F[1] == "UsePhantomRoguesBasic" && _guest.InOrder("only", "a" + g.Key).Count > 0;
        }

        // The five beams of the Aqua Beam's signature close to the middle one by themselves, a step with each step of the physics (UseAquaBeam.UpdateBeamVector), about a
        // degree in the first one and twice that in the next. So whether the outer ones "lay still" from look to look is up to the frame
        // (moments-random 2026-12-29_01-55-47, 30.2 s). Where a beam begins says which way it points: 1.25 units before its wizard. The middle one must lie still.
        private bool OfTheClosingFan(Rec h, Rec g)
        {
            const int Beams = 5;
            const double SamePlace = 0.3; // 14 degrees at that distance, and the limit is 15
            List<Rec> Fan(Recording game, Rec of) => Between(game.InOrder("atk"), of.T - 20, of.T + 20).Where(r => r.F[0] == of.F[0] && r.F[1] == of.F[1]).OrderBy(r => int.Parse(r.Key)).ToList();
            if (h.Kind != "atk" || h.F[1] != "UseAquaBeam" || !h.F[0].StartsWith("w", StringComparison.Ordinal)) return false;
            List<Rec> there = Fan(_host, h), here = Fan(_guest, g);
            // Its own one on the host by the order: where the guest's say no way, any of the five may have been taken for it (moments-random 2026-12-29_04-32-57, 206.5 s).
            int at = here.IndexOf(g);
            return there.Count == Beams && here.Count == Beams && at != Beams / 2
                && Math.Abs(there[at].Num(2) - g.Num(2)) <= SamePlace && Math.Abs(there[at].Num(3) - g.Num(3)) <= SamePlace;
        }

        // A blow stopped its maker here between the two looks: the game ends a fireball that still hangs in the air, and puts the box of a slash back.
        private bool MakerWasStopped(Rec made, Rec look) => made.F[0].Length > 1
            && _guest.InOrder(made.F[0][0] == 'w' ? "wst" : "est", made.F[0][1..]).Exists(s => s.T >= made.T && s.T <= look.T && s.F[0] is "Hurt" or "Dead" or "Frozen");

        // The recorder looks twice, a frame apart. Both games stood still for 0.45 s, the host's after its two looks at a knight's strike and the guest's between them: by the second the
        // sword was in full swing (helpers-2 2026-12-29_17-27-24, 117.8 s: said 490 ms after the strike began, 34 as a rule).
        private bool LongFrameBetweenTheLooks(Rec made, Rec look)
        {
            const int AsARuleMs = 50, LongMs = 100;
            double longest = _guest.LongestFrame(made.T, look.T);
            return longest >= LongMs && look.T - made.T >= longest && look.T - made.T <= longest + AsARuleMs;
        }

        // The lightning that a Current Burst leaves aims at the body that it struck, and each screen draws where to (LightningLine). An enemy thrown at 17 units a second flew right over where it begins: the host's
        // line was 0.04 units long, 64 degrees up, the guest's 1.6 units, 2 degrees (spells-lightning 2026-12-30_16-01-41, 253.3 s). So each must point to its own line's end, the same enemy must lie at both, and
        // the host's must have come by the guest's place a moment ago, or come there yet.
        // The same with a wizard whom a Wind Ball dragged along at 14 units a second: 149 degrees on the host, 136 and 125 on the guests, two units away (moments-random-versus
        // 2027-01-01_17-06-38, 151.7 s).
        private bool StreamAtOneThatFliesOverIt(Rec h, Rec g)
        {
            const int DrawnMs = 40, AgoMs = 300;
            const double Sure = 4, NoWay = 0.1, Body = 1, OnIt = 0.4, Passed = 0.75; // a line is drawn to the middle of the body, one unit over where the enemy stands
            if (h.Kind != "atk" || h.F[1] != "UseCurrentBurst" || TurnOf(_host, h) is not { } there || TurnOf(_guest, g) is not { } here || there.F[0] == Unsaid || here.F[0] == Unsaid) return false;
            return Ends(_host, h, there).Any(a => Ends(_guest, g, here).Any(b => a.Who == b.Who && (a.Who[0] == 'w' ? CameBy(_host, a.Who[1..], h.T, b.X, b.Y)
                : Between(_host.InOrder("ene", a.Who), h.T - AgoMs, h.T + AgoMs).Any(e => Reach(e.Num(0) - b.X, e.Num(1) + Body - b.Y) <= Passed))));

            static double Reach(double x, double y) => Math.Sqrt(x * x + y * y);
            List<(string Who, double X, double Y)> Ends(Recording game, Rec stream, Rec turn) => LinesDrawn(game, stream.T, stream.T + DrawnMs)
                .Where(c => Reach(c.Num(1) - stream.Num(2), c.Num(2) - stream.Num(3)) is var far && (far <= NoWay || PointsAlong(turn.Num(0), c.Num(1) - stream.Num(2), c.Num(2) - stream.Num(3))))
                .SelectMany(c => game.ByKey("ene").Keys.Where(id => Between(game.InOrder("ene", id), c.T - 2 * DrawnMs, c.T + DrawnMs).Any(e => Reach(e.Num(0) - c.Num(1), e.Num(1) + Body - c.Num(2)) <= OnIt))
                    .Concat(game.ByKey("wiz").Keys.Where(slot => IsThere(game, slot, c)).Select(slot => "w" + slot))
                    .Select(id => (id, c.Num(1), c.Num(2)))).ToList();
            // Between two looks at him, which are 0.12 s apart.
            static bool IsThere(Recording game, string slot, Rec line) => Enumerable.Range(0, 13).Any(i => PlaceAt(game.InOrder("wiz", slot), line.T - 2 * DrawnMs + 10 * i) is var (x, y)
                && Reach(x - line.Num(1), y + WizardsMiddle - line.Num(2)) <= OnIt);
            static bool CameBy(Recording game, string slot, long t, double x, double y) => Between(game.InOrder("wiz", slot), t - AgoMs, t + AgoMs).Any(w => Reach(w.Num(0) - x, w.Num(1) + WizardsMiddle - y) <= Passed);
            static bool PointsAlong(double degrees, double x, double y) => Math.Abs((degrees - Math.Atan2(y, x) * 180 / Math.PI + 540) % 360 - 180) <= Sure;
        }

        // The lightning of a wizard's Thunder Anchor goes from the anchor to its own wizard, and follows him from stroke to stroke. The test put him 4 units aside for its next cast while the last one struck:
        // he was there at once on the host, and 1.2 units on his way on his own screen, 16 degrees (moments-1 2027-01-01_23-47-40, 349.8 s). From half a unit away it needs no more than a blow that
        // throws him in just that picture: 29 and 51 degrees (soak-versus-4p 2026-12-30_15-26-47, 232.8 and 234.3 s). Of 2301 such lines in 88 runs of these days 2280 were alike to a degree. Where he
        // stands is compared by itself. Only if both anchors stand at one place, each line ends at him where that screen has him and the stroke points along it, and the guest's place lies on
        // the way that the host's went within a moment.
        private bool LineToItsOwnWizard(Rec h, Rec g)
        {
            const int DrawnMs = 40, AgoMs = 300, StepMs = 10;
            const double OnePlace = 0.3, Sure = 4, Written = 0.03, OnIt = 0.4, OnHisWay = 0.4; // whole degrees, and places of two digits
            if (h.Kind != "atk" || h.F[1] != "UseThunderAnchor" || g.F[1] != h.F[1] || h.F[0] != g.F[0] || !h.F[0].StartsWith('w') || Apart(h, g) > OnePlace) return false;
            string slot = h.F[0][1..];
            if (!EndsAtHim(_host, h).Any()) return false;
            var way = Between(_host.InOrder("wiz", slot), h.T - AgoMs, h.T + AgoMs);
            return EndsAtHim(_guest, g).Any(end => way.Zip(way.Skip(1)).Any(step =>
                FromTheWay(step.First.Num(0), step.First.Num(1), step.Second.Num(0), step.Second.Num(1), end.Num(1), end.Num(2) - WizardsMiddle) <= OnHisWay));

            IEnumerable<Rec> EndsAtHim(Recording game, Rec stroke) => TurnOf(game, stroke) is not { } turn || !Says(turn) ? Enumerable.Empty<Rec>()
                : LinesDrawn(game, stroke.T, stroke.T + DrawnMs).Where(c => PointsAlong(turn, c.Num(1) - stroke.Num(2), c.Num(2) - stroke.Num(3)) && IsHe(game, c));
            static bool PointsAlong(Rec turn, double x, double y)
            {
                double far = Math.Sqrt(x * x + y * y), degrees = turn.Num(0) * Math.PI / 180;
                return far > Written && Between(Math.Cos(degrees), Math.Sin(degrees), x, y) <= Sure + Math.Atan(Written / far) * 180 / Math.PI;
            }
            bool IsHe(Recording game, Rec line)
            {
                for (long t = line.T - 2 * DrawnMs; t <= line.T + DrawnMs; t += StepMs)
                    if (PlaceAt(game.InOrder("wiz", slot), t) is var (x, y) && Math.Sqrt(Math.Pow(x - line.Num(1), 2) + Math.Pow(y + WizardsMiddle - line.Num(2), 2)) <= OnIt) return true;
                return false;
            }
        }

        private string StillOnHostOnly(Rec h) => $"was turned to {TurnOf(_host, h)!.F[0]} degrees on the host, and went on turning on the guest";

        private Rec? TurnOf(Recording game, Rec of)
        {
            if (_turns == null)
            {
                _turns = new Dictionary<(Recording, string), Rec>();
                foreach (var file in new[] { _host, _guest })
                    foreach (var r in file.Of("turn")) _turns[(file, r.Key)] = r;
                TakeTheWayAfterTheWord(_turns);
            }
            return _turns.GetValueOrDefault((game, of.Kind[0] + of.Key));
        }

        // helpers sends the shots of one attack of a guest's minion off another way, to see them turned back by the host's word, and each of them says which way it flew after that (kind "apart",
        // "went": number of the shot, its way then, by how much the test had turned it, whose it is, number of the attack; helpers-1 2026-12-30_09-10-51). That way is judged in place of the
        // one at its appearance, as any other. Only if it lies back by just as much: a shot that the mod left as it was, or that flew elsewhere from the first, is judged by what was seen.
        private void TakeTheWayAfterTheWord(Dictionary<(Recording, string), Rec> turns)
        {
            const double SameTurnBack = 3; // both ways are whole degrees
            const int AtOnceMs = 500;
            foreach (var said in _guest.Of("apart"))
            {
                if (said.Key != "went" || said.F.Length < 5 || !turns.TryGetValue((_guest, "p" + said.F[0]), out var seen) || !Says(seen)) continue;
                var shot = _guest.Of("prj").FirstOrDefault(r => r.Key == said.F[0]);
                if (shot == null || shot.F[0] != said.F[3] || said.T < shot.T || said.T - shot.T > AtOnceMs) continue;
                if (Math.Abs(Math.IEEERemainder(seen.Num(0) - said.Num(1) - said.Num(2), 360)) > SameTurnBack) continue;
                var after = (string[])seen.F.Clone();
                after[0] = said.F[1];
                turns[(_guest, seen.Key)] = new Rec { T = seen.T, Index = seen.Index, Kind = seen.Kind, Key = seen.Key, F = after };
                By(shot, SentAsideByTheTest(shot));
            }
        }

        private static bool SentAsideByTheTest(Rec _) => true; // its name stands in the list of what was left out

        private double? TurnApart(Rec h, Rec g)
        {
            if (!(TurnOf(_host, h) is Rec a && TurnOf(_guest, g) is Rec b) || a.F[0] == Unsaid || b.F[0] == Unsaid) return null;
            double off = Math.Abs(a.Num(0) - b.Num(0)) % 360;
            return Math.Min(off, 360 - off);
        }

        // The host's frame of 172 ms fell between a ghoul's strike and the recorder's first look at it: said 202 ms after the strike began, 34 as a rule, and by then its claws were in
        // full swing (0 degrees, 90 before). The guest had looked in time (rooms-earth-2 2026-12-29_19-35-30, 125.1 s). Of 7030 of these strikes in the recordings of 28 and 29 December
        // that was the only one that did not lie at 90. So it is nothing else only if each other strike of its kind lay, on both screens, as the one that was looked at in time.
        private bool LookedAtInFullSwing(Rec h, Rec g, Rule rule)
        {
            const int AsARuleMs = 50, LongMs = 100, Moments = 3;
            bool Late(Recording game, Rec made, Rec look)
            {
                double longest = game.LongestFrame(made.T, look.T);
                return longest >= LongMs && look.T - made.T >= longest && look.T - made.T <= longest + AsARuleMs;
            }
            if (h.Kind != "atk" || h.F[0].Length < 2 || h.F[0][0] != 'e' || TurnApart(h, g) == null) return false;
            Rec there = TurnOf(_host, h)!, here = TurnOf(_guest, g)!;
            bool late = Late(_host, h, there);
            if (late == Late(_guest, g, here) || (late ? here.T - g.T : there.T - h.T) > AsARuleMs) return false;
            double way = (late ? here : there).Num(0);
            var others = new[] { _host, _guest }.SelectMany(game => game.Of("atk").Where(r => r != h && r != g && r.F[1] == h.F[1])
                .Select(r => (r.T, Look: TurnOf(game, r), InTime: TurnOf(game, r) is { } look && look.T - r.T <= AsARuleMs))).Where(o => o.InTime).ToList();
            return others.Select(o => o.T / 1000).Distinct().Count() >= Moments
                && others.All(o => Says(o.Look) && Math.Abs(Math.IEEERemainder(o.Look!.Num(0) - way, 360)) <= rule.Degrees);
        }

        // By how many percent the smaller one falls short of the larger.
        private double? SizeApart(Rec h, Rec g)
        {
            if (!(TurnOf(_host, h) is Rec a && TurnOf(_guest, g) is Rec b) || a.F[1] == Unsaid || b.F[1] == Unsaid) return null;
            double most = Math.Max(a.Num(1), b.Num(1));
            return most < LeastSize ? 0 : 100 * (1 - Math.Min(a.Num(1), b.Num(1)) / most);
        }

        // An arrow of an archer has its way in its own record.
        private double Turned(Rec h, Rec g)
        {
            const int WithWay = 6; // a shot (prj) has its colour and layer there
            if (h.Kind == "atk" && h.F.Length >= WithWay && g.F.Length >= WithWay) return Between(h.Num(4), h.Num(5), g.Num(4), g.Num(5));
            return TurnApart(h, g) ?? 0;
        }

        // The one that is turned most alike comes first. Else the first within the limit was taken: of a fan that opens 14 degrees from shot to shot the
        // neighbour, and the report said 14 where all were alike (attack-meets 2026-12-28_07-00-00).
        // And one that says its way comes before one that says none, by however much they differ within the limit: that counted half a degree, so a lance at -158 degrees took the neighbour
        // that said nothing for its own, which lay at -159 (ground-aims 2026-12-29_21-19-48, 78.2 s: "went on turning on the guest").
        private double OffBy(Rec h, Rec g) => Math.Round(Turned(h, g)) + Math.Round(SizeApart(h, g) ?? 0) + (Says(TurnOf(_host, h)) == Says(TurnOf(_guest, g)) ? 0 : OnlyOneSays);

        private const double OnlyOneSays = 1000;

        private bool SameTurn(Rec h, Rec g, Rule rule) => Turned(h, g) <= rule.Degrees && SameSize(h, g, rule);

        private bool SameSize(Rec h, Rec g, Rule rule) => (SizeApart(h, g) ?? 0) <= rule.SizePercent;

        private void NoteTurn(string kind, Rec h, Rec g)
        {
            void Add(SortedDictionary<string, List<double>> to, double? off)
            {
                if (off == null) return;
                if (!to.TryGetValue(kind, out var all)) to[kind] = all = new List<double>();
                all.Add(off.Value);
            }
            if (TurnApart(h, g) == null)
            {
                var (one, none) = TurnUnsaid.GetValueOrDefault(kind);
                TurnUnsaid[kind] = Says(TurnOf(_host, h)) || Says(TurnOf(_guest, g)) ? (one + 1, none) : (one, none + 1);
            }
            Add(TurnedBy, TurnApart(h, g));
            Add(SizedBy, SizeApart(h, g));
        }

        private string OtherSize(Rec h, Rec g, Rule rule) => string.Format(CultureInfo.InvariantCulture,
            "was {0} large on the host, {1} on the guest (limit {2:0} %)", TurnOf(_host, h)!.F[1], TurnOf(_guest, g)!.F[1], rule.SizePercent);

        // Shots are paired in the order of time. Of a fan the shots leave in one moment, and which of them is first says nothing: each host's
        // may take any of the guest's that came as much later as its own, one each, and as many as possible must find theirs.
        private void ShotsTurned(List<(Rec Host, Rec Guest)> pairs, Func<long, string> what)
        {
            const int SameMomentMs = 50;
            var rule = _rules["prj"];
            var hostOf = new Dictionary<Rec, (Rec Host, Rec Guest)>();
            // In order of the guest's time, each with its place in the list: of equals the first of that comes first.
            var byTime = pairs.Select((p, i) => (Pair: p, At: i)).OrderBy(p => p.Pair.Guest.T).ToList();
            var guests = byTime.ConvertAll(p => p.Pair.Guest);
            IEnumerable<(Rec Host, Rec Guest)> SameMoment(Rec guest)
            {
                int first = FirstAtOrAfter(guests, guest.T - SameMomentMs), next = FirstAtOrAfter(guests, guest.T + SameMomentMs + 1);
                return byTime.GetRange(first, next - first).OrderBy(p => p.At).Select(p => p.Pair);
            }
            bool Place((Rec Host, Rec Guest) p, HashSet<Rec> tried)
            {
                foreach (var other in SameMoment(p.Guest).OrderBy(o => OffBy(p.Host, o.Guest)).ThenBy(o => o.Guest != p.Guest).ToList())
                {
                    if (!SameTurn(p.Host, other.Guest, rule) || !tried.Add(other.Guest) || hostOf.TryGetValue(other.Guest, out var had) && !Place(had, tried)) continue;
                    hostOf[other.Guest] = p;
                    return true;
                }
                return false;
            }
            var said = pairs.FindAll(p => TurnOf(_host, p.Host) != null && TurnOf(_guest, p.Guest) != null);
            var left = said.OrderBy(p => !SameTurn(p.Host, p.Guest, rule)).Where(p => !Place(p, new HashSet<Rec>())).ToList();
            foreach (var (g, p) in hostOf)
            {
                NoteTurn("prj", p.Host, g);
                if (UnsaidHere(p.Host, g) && Time.Steady(p.Host.T, rule.WithinMs) && !NearChange(p.Host.T)) Report("prj", p.Host.T, $"{what(p.Host.T)} and {StillOnHostOnly(p.Host)}");
            }
            foreach (var p in left)
            {
                if (!Time.Steady(p.Host.T, rule.WithinMs) || NearChange(p.Host.T)) continue;
                NoteTurn("prj", p.Host, p.Guest);
                if (SameSize(p.Host, p.Guest, rule) && (By(p.Host, AimsAtTheEnemyAsShownHere(p.Host, p.Guest)) || By(p.Host, BouncedBeforeTheLook(p.Host, p.Guest)) || By(p.Host, SetsOffAtTheSameOneCloseBy(p.Host, p.Guest, rule)) || By(p.Host, ArrowAtOneThrownCloseBy(p.Host, p.Guest)))) continue;
                Report("prj", p.Host.T, what(p.Host.T) + (SameSize(p.Host, p.Guest, rule) || Turned(p.Host, p.Guest) > rule.Degrees
                    ? string.Format(CultureInfo.InvariantCulture, " and flew {0:0} degrees another way on the guest than on the host (limit {1:0})", Turned(p.Host, p.Guest), rule.Degrees)
                    : " and " + OtherSize(p.Host, p.Guest, rule)));
            }
        }

        // A wizard's phantom knight strikes up, down, left or right, by where its target stands. A sweep put that enemy back for the next cast 10 ms after the guest's knight had struck and 15 ms before
        // the host's did: to the left on the guest, downwards on the host (spells-chaos 2027-01-01_10-36-43, 72.3 s). Only the same strike of the same knight at the same enemy, with the test's word
        // between the two (the news of it takes a moment to the guest), and only if each struck to the side where the enemy stood on its own screen.
        private bool KnightStruckAsItsTargetWasPutElsewhere(Rec h, Rec g)
        {
            const int NewsMs = 50;
            if (!h.F[0].StartsWith('w') || StrikeOf(_host, h) is not { } there || StrikeOf(_guest, g) is not { } here) return false;
            if (there.Key != here.Key || there.F[3] != here.F[3] || there.F[4] != here.F[4] || !there.F[4].StartsWith('e')) return false;
            string id = there.F[4][1..];
            return Between(_host.InOrder("apart"), g.T - NewsMs, h.T).Any(put => put.Key == "put" && put.F[0] == id) && StruckToIt(_host, h, id) && StruckToIt(_guest, g, id);

            // Kind "knt": the knight, what it does, place, strikes left, target.
            static Rec? StrikeOf(Recording game, Rec strike) => game.InOrder("knt").Find(r => r.F[0] == "hits" && game.SameFrame(r.T, strike.T) && r.F[1] == strike.F[2] && r.F[2] == strike.F[3]);

            // A strike to the left has the turn 0, one downwards 90.
            bool StruckToIt(Recording game, Rec strike, string enemy)
            {
                if (TurnOf(game, strike) is not { } turn || turn.F[0] == Unsaid) return false;
                var body = game.InOrder("ene", enemy).Where(r => Math.Abs(r.T - strike.T) <= SampleMs).OrderBy(r => Math.Abs(r.T - strike.T)).FirstOrDefault();
                if (body == null) return false;
                double x = body.Num(0) - strike.Num(2), y = body.Num(1) - strike.Num(3);
                double side = Math.Abs(x) > Math.Abs(y) ? x >= 0 ? 180 : 0 : y > 0 ? 270 : 90;
                return Math.Abs(Math.IEEERemainder(turn.Num(0) - side, 360)) <= 1;
            }
        }

        /// <summary>For the report: how many there were, and half, 95 % and all of them were at most so far apart.</summary>
        internal static string Spread(List<double> all)
        {
            var sorted = all.OrderBy(x => x).ToList();
            string At(double part) => sorted[Math.Min(sorted.Count - 1, (int)(part * sorted.Count))].ToString("0", CultureInfo.InvariantCulture);
            return $"{sorted.Count}, by {At(0.5)}/{At(0.95)}/{At(1)}";
        }
    }
}
