using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // Whether what both screens showed or played in one moment was at one place. The rules of each kind look at names and moments: a portal that stood
    // up to 2.9 units beside the host's in nearly every versus match passed them all until somebody looked for it (package LANDS2).
    internal sealed partial class Comparer
    {
        private const int OneMomentMs = 300;

        // Told is only what has no partner at its place on either screen: one of each, in one moment. If one screen has none at all, that is for the kind's own
        // rule. "place" is the index of x in the fields.
        private void Places(string kind, int place, Func<Rec, string> nameOf)
        {
            var rule = _rules[kind];
            if (rule.Distance <= 0) return;
            // Recordings from before package BYSPOT hold one effect of a name in a tenth of a second, wherever it was, and each screen may have written another one.
            if (kind == "cos" && !_host.Of("cos").Concat(_guest.Of("cos")).All(r => r.F.Length > LayerField)) return;
            foreach (var (name, host, guest) in Groups(kind, nameOf))
            {
                string plain = name[(name.IndexOf(' ') + 1)..];
                if (rule.Ignore.Contains(plain) || rule.AnyPlace.Contains(plain)) continue;
                if (kind == "cos") guest.RemoveAll(g => By(g, TipOfAStrikeThatWentOn(g)));
                var alone = guest.FindAll(g => Time.Steady(g.T, rule.WithinMs) && !NearChange(g.T) && HasPlace(g) && !(kind == "cos" && (By(g, EndOfABlizzardsIcicle(g, _guest)) || By(g, BeforeAThingThatBrokeOnBoth(g, _guest))))
                    && !Around(host, g, rule.WithinMs).Any(h => !HasPlace(h) || Off(h, g) <= rule.Distance));
                if (kind == "cos") alone.RemoveAll(g => LeftOutBeside(_host, g) || By(g, EndOfADartThatPassedOnTheHost(g, _guest)) || By(g, EndOfAnOwnShotAtARisingStone(g, _guest)));
                if (kind == "cos") alone.RemoveAll(g => By(g, SparkOfTheHeldDash(name, g)));
                alone.RemoveAll(g => By(g, OfAThrowBeforeTheWord(g)) || By(g, OfAStrokeThatALongFrameKept(g)) || By(g, OnOneThatWasGoneThere(kind, name, g, place))
                    || kind is "cos" or "snd" && By(g, AtALikenessGoneOnTheHost(g, name)));
                if (kind == "snd") alone.RemoveAll(g => By(g, CrackOfABolasAtAWallAsItsTimeRanOut(g, _guest, _host)));
                if (alone.Count == 0) continue;
                var hosts = host.FindAll(h => HasPlace(h) && !(kind == "cos" && (By(h, EndOfABlizzardsIcicle(h, _host)) || By(h, BeforeAThingThatBrokeOnBoth(h, _host))))
                    && !Around(guest, h, rule.WithinMs).Any(g => !HasPlace(g) || Off(h, g) <= rule.Distance));
                if (kind == "cos") hosts.RemoveAll(h => LeftOutBeside(_guest, h) || By(h, EndOfADartThatPassedOnTheHost(h, _host)) || By(h, EndOfAnOwnShotAtARisingStone(h, _host)));
                if (kind == "snd") hosts.RemoveAll(h => By(h, CrackOfABolasAtAWallAsItsTimeRanOut(h, _host, _guest)));
                // Several darts of one volley end so, each beside another one's spark: the three of 2027-01-01_02-46-41 (96.4 s) were paired crosswise, 5.0 units apart instead of 1.9 to 2.5.
                // Not if the last spark of a dart beside them is then left on one screen alone: that one is missing on the other, and nothing else would say so. Beside them only: a false end in the next volley, 2.4 s later,
                // kept three darts that were alike from being let off (2027-01-01_22-21-27, 96.5 and 98.8 s).
                if (kind == "cos")
                {
                    var darts = OneToOne(host.FindAll(HasPlace), guest.FindAll(HasPlace), EndOfADartFromWhereItsTargetWasThen);
                    var leftHere = hosts.FindAll(r => !darts.Exists(d => d.Host == r) && IsTheEndOfAnOwnDart(_host, r));
                    var leftThere = alone.FindAll(r => !darts.Exists(d => d.Guest == r) && IsTheEndOfAnOwnDart(_guest, r));
                    darts.RemoveAll(d => leftHere.Exists(r => Math.Abs(d.Host.T - r.T) <= OneMomentMs) != leftThere.Exists(r => Math.Abs(d.Host.T - r.T) <= OneMomentMs));
                    hosts.RemoveAll(r => By(r, darts.Exists(d => d.Host == r), nameof(EndOfADartFromWhereItsTargetWasThen)));
                    alone.RemoveAll(r => By(r, darts.Exists(d => d.Guest == r), nameof(EndOfADartFromWhereItsTargetWasThen)));
                }
                hosts.RemoveAll(h => By(h, HasItsPartnerAlongAFlightBack(h, guest.FindAll(HasPlace), true, place)));
                alone.RemoveAll(g => By(g, HasItsPartnerAlongAFlightBack(g, host.FindAll(HasPlace), false, place)));
                // The sparks of one blow belong together, however far the body was off, and not to the spark of another blow beside it.
                if (plain == "HitSparkEmitter")
                    foreach (var h in hosts.ToList())
                        if (alone.Find(g => Math.Abs(g.T - h.T) <= OneMomentMs && OnTheSameStruckBody(h, g)) is { } its && By(h, BesideABodyThatIsOff(h, its, place, rule.Distance)))
                        {
                            hosts.Remove(h);
                            alone.Remove(its);
                        }
                var pairs = Pairing.ByPlace(hosts, alone, r => r.T, Off, OneMomentMs);
                pairs.RemoveAll(p => kind == "cos" && By(p.Host, EndsOfAShotOutOfSight(p.Host, p.Guest))
                    || By(p.Host, OfAnAxeLeftBehind(plain, p.Host, p.Guest))
                    || By(p.Host, OfTwoFiresThatMetLater(p.Host, p.Guest, place))
                    || kind == "cos" && By(p.Host, SparksOfADashThatAPitEnded(plain, p.Host, p.Guest, Off(p.Host, p.Guest)))
                    || kind == "cos" && By(p.Host, ArrowsThatBrokeAsTheWordCame(plain, p.Host, p.Guest, Off(p.Host, p.Guest)))
                    || kind == "cos" && By(p.Host, ArrowsWhoseFlightHadALongFrame(plain, p.Host, p.Guest))
                    || By(p.Host, BesideABodyThatIsOff(p.Host, p.Guest, place, rule.Distance))
                    || By(p.Host, EachHasItsPartnerBesideABody(p.Host, p.Guest, place))
                    || kind == "cos" && By(p.Host, EndOfAShotThatBeganAsFarOff(p.Host, p.Guest, rule.Distance))
                    || By(p.Host, FurtherOnItsWayAsItWoundUpLonger(p.Host, p.Guest, place, rule.Distance))
                    || kind == "cos" && By(p.Host, CrumbledInItsFall(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, IceOfAGuardTooShortToBeSeen(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, EndOfAShurikenThatSteeredAtTheOwnWizard(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, EndOfADartFromWhereItsTargetWasThen(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, TouchAndEndBeforeTheWordOfTheNextTouch(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, BothBeforeOneThingThatTheyStruck(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, BurstsOfArcsAtTwoEnemies(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, EndsOfTwoArcsThatMetSomebody(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, EndedAtWhatWasGoneOnTheOther(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, OfABlowAtAWizardJustPut(p.Host, p.Guest))
                    || kind == "cos" && (By(p.Host, PuffsOfASwirlThatABlowEnded(p.Host, p.Guest, rule.Distance)) || By(p.Host, EndOfASplinterRoundItsWizard(p.Host, p.Guest)) || By(p.Host, EndOfASpinnerRoundItsWizard(p.Host, p.Guest)))
                    || By(p.Host, RocksRoundADashingWizard(p.Host, p.Guest, kind))
                    || kind == "cos" && By(p.Host, AtAWizardPutAsideByTheTest(p.Host, p.Guest, place, rule.Distance))
                    || kind == "cos" && By(p.Host, PortalOfOneThatTheTestMovedAsItCame(p.Host, p.Guest))
                    || By(p.Host, BothRanIntoIt(kind, plain, p.Host, p.Guest, place))
                    || kind == "snd" && By(p.Host, OfStarsLeftOutOnBoth(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, OneVoiceForTwoOrbs(p.Host, p.Guest))
                    || kind is "cos" or "snd" && By(p.Host, EndOfAChargeInALongFrame(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, OnTwoBodiesOfOneBurst(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, HeardWithTheNextOwnBlow(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, CoilsMirroredAsTheLastBossTurned(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, CoilCutOnItsWayAsTheLastBossLeft(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, OtherPillarsOfTheSameRow(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, ArrowThatFlewOnInALongFrame(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, OfOneOnItsWayToWhereTheTestPutIt(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, OfAWizardOnItsWayToWhereTheTestPutIt(p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, WeaponLetGoAsItCaughtUp(p.Host, p.Guest))
                    || kind is "cos" or "snd" && By(p.Host, BrokeOnOneThatWasGoneThere(plain, p.Host, p.Guest, place))
                    || kind is "cos" or "snd" && By(p.Host, BlowsOfTwoDashesThatCrossed(plain, p.Host, p.Guest))
                    || By(p.Guest, BeganAtALie(p.Guest))
                    || By(p.Host, SoulThatNeverLay(p.Host, p.Guest)) || By(p.Host, CrackleOfAStrikeThatIsJudged(p.Host, p.Guest)) || By(p.Host, JudgedWithWhatItBelongsTo(p.Host, p.Guest)) || By(p.Host, OnTheWayOfTheSameShot(p.Host, p.Guest)) || By(p.Host, DiesOnTheHostsWay(p.Host, p.Guest, rule.Distance)) || By(p.Host, SetsOffOnTheHostsWay(p.Host, p.Guest, rule.Distance))
                    || By(p.Host, FlashedOnTheWayOfAShot(kind, plain, p.Host, p.Guest))
                    || kind == "snd" && By(p.Host, EachAtItsArrowThatBrokeAnIcicle(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, SnowOfALanceThatFlewOnInALongFrame(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, SmokeOfAFireballThatFlewOnInALongFrame(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, SmokeAsTheBallLeftTheHand(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, SmokeOfAFlameStillInTheHandThere(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, SmokeOfAnArcMadeAtAWall(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, DropOfAFlightInALongFrame(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, DropsRoundABallThatABlowEnded(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, AuraOfARelicThatLiesAtOnePlace(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, WaterFetchedFromTheCastBefore(p.Host, p.Guest, rule.Distance))
                    || kind == "cos" && By(p.Host, EndOfTheMuseumsBlastInALongFrame(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, LeavesOfABolasAtAWallAsItsTimeRanOut(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, LeavesOfABolasWhoseTimeWasUpInALongFrame(p.Host, p.Guest, rule.Distance))
                    || kind == "snd" && By(p.Host, rule.Trails.Contains(plain) && AlongItsWay(host, p.Host, p.Guest, rule.Distance))
                    || kind == "snd" && rule.Trails.Contains(plain) && By(p.Host, PastTheHostsLastOne(host, p.Guest))
                    || kind == "snd" && By(p.Host, OnWhatOneOfTheWeaponsBroke(p.Host, false) && OnWhatOneOfTheWeaponsBroke(p.Guest, true))
                    || kind == "cos" && By(p.Host, DropOfTheIceBosssRingInALongFrame(p.Host, p.Guest))
                    || kind == "cos" && By(p.Host, TwirlOfASlashThatTheTestHeld(p.Host, p.Guest, place))
                    || kind == "cos" && By(p.Guest, OwnShotThatTheHostsMissed(p.Host, p.Guest))
                    || kind is "cos" or "snd" && By(p.Host, EndOfAnOwnShotThatWasOverHere(p.Host))
                    || kind == "cos" && By(p.Guest, BlastOfTheOwnBallThatFlewOnThere(p.Host, p.Guest))
                    || kind == "cos" && (By(p.Host, OverAGhostOnItsWay(p.Host, p.Guest)) || By(p.Host, WhereAnOwnShotMetTheSameOne(p.Host, p.Guest)) || By(p.Host, EndsOfAFanOfArrows(p.Host, p.Guest)) || By(p.Host, EndOfAMissileThatHadStruck(p.Host, p.Guest)) || By(p.Host, EndOfASpinner(p.Host, p.Guest)) || By(p.Host, CracklesAroundTheLastBoss(p.Host, p.Guest)) || By(p.Host, SparkOfTheOtherOfTwoShots(p.Host, p.Guest)) || By(p.Host, WhereSuchAnArrowEnds(p.Host, p.Guest)) || By(p.Host, ForAVictory(p.Host, p.Guest))
                        || By(p.Host, rule.Trails.Contains(plain) && AlongItsWay(host, p.Host, p.Guest, rule.Distance))
                        || By(p.Host, EndOfAShotAsFastAsAFrame(p.Host, p.Guest))
                        || rule.Trails.Contains(plain) && By(p.Host, BetweenItsLastOneAndItsEnd(p.Host, p.Guest))
                        || rule.Trails.Contains(plain) && By(p.Host, EachOnTheWayOfABallOfBoth(p.Host, p.Guest))
                        || By(p.Host, WavesOfTheSameGusts(p.Host, p.Guest))
                        || By(p.Host, rule.Scattered.Contains(plain) && RoundOneAtItsPlace(p.Host, p.Guest))));
                if (pairs.Count == 0) continue;
                bool open = kind is "snd" or "prj" && ThingsAreSetApart() || rule.OpenPlaces.Contains(plain) || rule.OnlyWarn.Contains(plain);
                foreach (var (h, g) in open ? pairs.Take(1) : pairs)
                {
                    string text = string.Format(CultureInfo.InvariantCulture, "{0} {1}: at ({2}, {3}) on the host, at ({4}, {5}) on the guest, {6:0.0} units apart (limit {7:0.0#})",
                        Noun(kind), name, h.F[place], h.F[place + 1], g.F[place], g.F[place + 1], Off(h, g), rule.Distance);
                    if (open) Warn(h.T, $"{text}, {pairs.Count} time(s)");
                    else Report(kind, h.T, text);
                }
            }

            // The nearest in time first, and each only once.
            static List<(Rec Host, Rec Guest)> OneToOne(List<Rec> host, List<Rec> guest, Func<Rec, Rec, bool> same)
            {
                var all = (from h in host from g in guest where Math.Abs(h.T - g.T) <= OneMomentMs && same(h, g) orderby Math.Abs(h.T - g.T) select (Host: h, Guest: g)).ToList();
                var pairs = new List<(Rec Host, Rec Guest)>();
                foreach (var one in all)
                    if (!pairs.Exists(p => p.Host == one.Host || p.Guest == one.Guest)) pairs.Add(one);
                return pairs;
            }

            // That screen had it too, at this place: its recorder left it out because one of the name stood close by, and said so.
            bool LeftOutBeside(Recording game, Rec r) => Between(game.InOrder("hid"), r.T - OneMomentMs, r.T + OneMomentMs)
                .Any(o => o.F[0] == r.F[0] && Math.Sqrt(Math.Pow(o.Num(1) - r.Num(1), 2) + Math.Pow(o.Num(2) - r.Num(2), 2)) <= rule.Distance);

            // The stars over one that is stunned have a sound of their own. Of two at once the recorder leaves out one, with its sound, and it was another one on each screen: it says so of
            // the stars alone, which stand over the body (versus-match-chaos 2026-12-30_00-37-58, 97.2 s: four stunned by one blow, three and two of them written). Only if each
            // screen says that it left out the stars which belong to the other one's sound.
            bool OfStarsLeftOutOnBoth(Rec h, Rec g)
            {
                return h.F[0] == "StunEffect" && g.F[0] == h.F[0] && LeftOut(_host, h, _guest) && LeftOut(_guest, g, _host);
                bool LeftOut(Recording here, Rec sound, Recording there)
                {
                    const double Over = 0.05, Highest = 3;
                    var stars = here.OfItsFrame(here.InOrder("cos"), sound.T)
                        .FirstOrDefault(c => c.F[0] == sound.F[0] && Math.Abs(c.Num(1) - sound.Num(1)) <= Over && c.Num(2) - sound.Num(2) is > 0 and <= Highest);
                    return stars != null && LeftOutBeside(there, stars);
                }
            }

            // The gust of a dash sends a wave every 0.05 s for 0.2 s, so three or four by the frames, and of two gusts at once the recorder leaves out other waves on each screen.
            // Each of the two must lie on the way of a gust that the other screen has as well, from the same place (relics-duel-4 2026-12-28_23-24-10, 120.3 s). Where a gust goes is
            // told by the turn of its strike: without that, the wave of one gust passed for one of the other.
            bool WavesOfTheSameGusts(Rec h, Rec g)
            {
                const string Wave = "AirWaveShockwave";
                const int GustMs = 250, TogetherMs = 150;
                const double Length = 6, Beside = 0.5, Degrees = 10;
                return kind == "cos" && nameOf(h) == Wave && nameOf(g) == Wave && OfAGustOfBoth(h, _host, _guest) && OfAGustOfBoth(g, _guest, _host);
                bool OfAGustOfBoth(Rec wave, Recording here, Recording there) => Between(here.InOrder("atk"), wave.T - GustMs, wave.T)
                    .Any(a => a.F[1] == "Dash" && OnItsWay(here, a, wave) && Between(there.InOrder("atk"), a.T - TogetherMs, a.T + TogetherMs)
                        .Any(b => b.F[0] == a.F[0] && b.F[1] == "Dash" && Math.Sqrt(Math.Pow(b.Num(2) - a.Num(2), 2) + Math.Pow(b.Num(3) - a.Num(3), 2)) <= rule.Distance));
                bool OnItsWay(Recording here, Rec a, Rec wave)
                {
                    if (wave.F.Length < 5 || !double.TryParse(wave.F[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double turn)) return false;
                    var goes = Between(here.InOrder("turn", "a" + a.Key), a.T, a.T + TogetherMs).FirstOrDefault();
                    if (goes == null || !double.TryParse(goes.F[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double ahead)
                        || Math.Abs(Math.IEEERemainder(turn + 180 - ahead, 360)) > Degrees) return false;
                    double way = (turn + 180) * Math.PI / 180, x = wave.Num(1) - a.Num(2), y = wave.Num(2) - a.Num(3); // a wave is turned against its way
                    double along = x * Math.Cos(way) + y * Math.Sin(way);
                    return along >= -Beside && along <= Length && Math.Abs(x * Math.Sin(way) - y * Math.Cos(way)) <= Beside;
                }
            }

            // One of them is at the same place on both screens, and these came with it, no farther from it than the game throws them.
            bool RoundOneAtItsPlace(Rec h, Rec g)
            {
                const double Thrown = 2.1;
                return With(_host, h).Any(a => With(_guest, g).Any(b => Off(a, b) <= rule.Distance));
                IEnumerable<Rec> With(Recording game, Rec r) => game.OfItsFrame(game.InOrder(kind), r.T)
                    .Where(o => o != r && nameOf(o) == nameOf(r) && Off(o, r) <= Thrown);
            }

            // What hangs on one wizard or enemy is compared by its place on it. Where that stood is for the rule of the bodies.
            double Off(Rec h, Rec g)
            {
                int at = kind == "cos" && OnOneBody(h, g) ? BodyField + 1 : place;
                return Math.Sqrt(Math.Pow(h.Num(at) - g.Num(at), 2) + Math.Pow(h.Num(at + 1) - g.Num(at + 1), 2));
            }
            bool HasPlace(Rec r) => kind != "snd" || r.F[3] == "1" && r.F[4] != "1";
            static string Noun(string kind) => kind switch { "min" => "helper", "prj" => "shot", "cos" => "effect", _ => "sound" };
            static IEnumerable<Rec> Around(List<Rec> all, Rec r, int ms) => Between(all, r.T - ms, r.T + ms);
        }

        // attack-meets lets a thunder rogue's strike go on to its end on the guest although the host's has met a wizard, and says so at that moment (kind "apart",
        // "strike"). There the line ends in a tip, five units from the host's (2026-12-28_22-39-49, 28.1 s). One tip each time.
        private readonly HashSet<Rec> _struckOnOnce = new HashSet<Rec>();

        private bool TipOfAStrikeThatWentOn(Rec g)
        {
            if (g.F[0] != "LightningTip") return false;
            var said = _guest.InOrder("apart").Find(r => r.Key == "strike" && _guest.AtMostAFrame(Math.Min(r.T, g.T), Math.Max(r.T, g.T)));
            if (said == null || !_struckOnOnce.Add(said)) return false;
            HeldBackByTheTest.Add(g.T);
            return true;
        }

        // A splinter of Volt Splinter that misses its next target flies on for 3.75 s through every wall, in the original game too, and sparks where its time is up: 155 units from the arena on the host
        // and 135 on the guest (spells-lightning 2026-12-29_18-17-40, 159.2 s). A screen is 30 units wide. Only at the end of such a shot of both, far from every wizard on both.
        private static Rec? EndOfAShotOutOfSight(Rec effect, Recording game)
        {
            const int EndsWithinMs = 60, FliesMs = 3700, LongestMs = 15000;
            const double Unseen = 50, AtItsEnd = 4; // the end is written with the place of the frame before: 3.6 units in one of 0.1 s (soak-versus-4p 2026-12-30_08-25-10, 798.1 s)
            double Off(Rec r, int x) => Math.Sqrt(Math.Pow(r.Num(x) - effect.Num(1), 2) + Math.Pow(r.Num(x + 1) - effect.Num(2), 2));
            var wizards = game.InOrder("wiz").Where(w => w.T <= effect.T).GroupBy(w => w.Key).Select(w => w.Last()).ToList();
            if (wizards.Count == 0 || !wizards.TrueForAll(w => Off(w, 0) > Unseen)) return null;
            return Between(game.InOrder("prj"), effect.T - LongestMs, effect.T - FliesMs)
                .FirstOrDefault(p => EndOf(game, p) is { } end && Math.Abs(end.T - effect.T) <= EndsWithinMs && Off(end, 0) <= AtItsEnd);
        }

        // Both flew out, and about the same way. Each screen's splinter goes on to where the next wizard stands there, and a guest's is put right from 15 degrees on (FlightLog.SameWay): over the
        // 134 units of its 3.75 s that is up to 37 units (soak-versus-4p 2026-12-30_08-25-10, 630.7 s). One that flew out elsewhere, or on one screen only, is still told.
        private bool EndsOfAShotOutOfSight(Rec h, Rec g)
        {
            const double Degrees = 20;
            return EndOfAShotOutOfSight(h, _host) is { } there && EndOfAShotOutOfSight(g, _guest) is { } here && there.F[0] == here.F[0] && there.F[1] == here.F[1]
                && Math.Abs(Math.IEEERemainder(Way(there, h) - Way(here, g), 360)) <= Degrees;
            static double Way(Rec shot, Rec end) => Math.Atan2(end.Num(2) - shot.Num(3), end.Num(1) - shot.Num(2)) * 180 / Math.PI;
        }

        // A thrown hammer bursts where its time is up, 9.55 or 9.85 units from where it was thrown: a step of the physics more or less by chance, from throw to throw on any screen (54 of 58
        // flights in ten recordings of step-ways; the other four met a wall). A wall right there gave it a spark in that last step on the guest, at the place of the burst that both screens show (step-ways-versus 2026-12-29_16-07-55, 65.2 s).
        // Only at a burst of both that lies no further apart than such a step, and only if neither hammer was stopped short of its reach.
        private static bool SparkAtTheReachOfAHammer(Rec spark, Recording here, Recording there)
        {
            const string Hammer = "UseHammerThrow";
            const int LongestMs = 400, ShortestMs = 150;
            const double AtIt = 0.05, OneStep = 0.35, Reach = 9.5;
            return spark.F[0] == "HitSparkEmitter" && here.OfItsFrame(here.InOrder("atk"), spark.T).Any(burst => Off(burst, spark.Num(1), spark.Num(2)) <= AtIt
                && IsAtItsReach(here, burst) && Between(there.InOrder("atk"), burst.T - SameStepMs, burst.T + SameStepMs)
                    .Any(other => other.F[0] == burst.F[0] && Off(other, burst.Num(2), burst.Num(3)) <= OneStep && IsAtItsReach(there, other)));

            static double Off(Rec attack, double x, double y) => Math.Sqrt(Math.Pow(attack.Num(2) - x, 2) + Math.Pow(attack.Num(3) - y, 2));
            static bool IsAtItsReach(Recording game, Rec burst) => burst.F[1] == Hammer && Between(game.InOrder("atk"), burst.T - LongestMs, burst.T - ShortestMs)
                .LastOrDefault(a => a.F[0] == burst.F[0] && a.F[1] == Hammer) is { } thrown && Off(thrown, burst.Num(2), burst.Num(3)) >= Reach;
        }

        // The game ends a line of lightning in a tip, half a unit before its end, if the line is longer than that. An empowered Piercing Shock strikes from where its dash
        // ended up to the wall. The knight in its way stood a little elsewhere on each screen, and so did the wizard: 0.06 units from the wall on the host, and 0.55 on the guest
        // (spells-lightning 2026-12-29_18-37-24, 45.5 s). Only the tip of the same bolt of both, begun no further apart than one step of that dash, and only if
        // the other's was too short for one.
        private const string BoltTip = "LightningTip", BoltTrail = "LightningSectionedTrail";

        private bool TipOfABoltTooShortThere(Rec tip, Recording here, Recording there)
        {
            const int BoltMs = 500;
            const double Half = 0.5, ToAWall = 0.1, OneStep = 1;
            if (tip.F[0] != BoltTip) return false;
            foreach (var (cast, from) in Bolts(here, tip.T - BoltMs, tip.T))
            {
                double x = tip.Num(1) - from.Num(1), y = tip.Num(2) - from.Num(2), long_ = Math.Sqrt(x * x + y * y);
                double wayX = cast.Num(2) - from.Num(1), wayY = cast.Num(3) - from.Num(2), back = Math.Sqrt(wayX * wayX + wayY * wayY); // it begins 0.25 units before the wizard's hand
                if (back < 0.01 || long_ > OneStep || Math.Abs(x * wayY - y * wayX) / back > ToAWall) continue;
                double endX = tip.Num(1) - wayX / back * Half, endY = tip.Num(2) - wayY / back * Half;
                if (Bolts(there, cast.T - SameStepMs, cast.T + SameStepMs).Any(o => o.Cast.F[0] == cast.F[0] && o.Cast.F[1] == cast.F[1]
                    && Math.Sqrt(Math.Pow(o.From.Num(1) - from.Num(1), 2) + Math.Pow(o.From.Num(2) - from.Num(2), 2)) <= OneStep
                    && Math.Sqrt(Math.Pow(o.From.Num(1) - endX, 2) + Math.Pow(o.From.Num(2) - endY, 2)) <= Half)) return true;
            }
            return false;

            static IEnumerable<(Rec Cast, Rec From)> Bolts(Recording game, long from, long to) => Between(game.InOrder("cos"), from, to).Where(c => c.F[0] == BoltTrail)
                .SelectMany(c => game.OfItsFrame(game.InOrder("atk"), c.T)
                    .Where(a => a.F[1] == "UsePiercingShock" && Math.Abs(a.Num(2) - c.Num(1)) <= Half && Math.Abs(a.Num(3) - c.Num(2)) <= Half).Take(1).Select(a => (a, c)));
        }

        // The game drops the icicles of a blizzard at random within it, on each screen its own, and they hurt nobody: the blizzard does, and `atk` says where that is.
        // The effect that ends one is that of other ice too, whose place counts. It lies where the icicle came down, up to a second before.
        private static bool EndOfABlizzardsIcicle(Rec effect, Recording game)
        {
            const int StandsMs = 1500;
            const double There = 0.1, Beside = 0.5; // the recorder leaves out what is so close to the one before it, and writes "hid" for what is further from it
            return effect.F[0] == "IcicleFloorBreakEffect" && (Has("cos", There) || Has("hid", There) || Has("cos", Beside));

            bool Has(string kind, double off) => Between(game.InOrder(kind), effect.T - StandsMs, effect.T)
                .Any(i => i.F[0] == "BlizzardIcicle" && Math.Abs(i.Num(1) - effect.Num(1)) <= off && Math.Abs(i.Num(2) - effect.Num(2)) <= off);
        }

        // The flash of an attack that lies elsewhere for the reason in OwnShotMetTheSameOneEarlier (spells-chaos 2026-12-29_02-44-11, 45.0 s): it comes with that attack, at its place.
        private bool WhereAnOwnShotMetTheSameOne(Rec h, Rec g)
        {
            return With(_host, h).Any(a => With(_guest, g).Any(b => a.F[0] == b.F[0] && a.F[1] == b.F[1] && OwnShotMetTheSameOneEarlier(a, b)));
            static IEnumerable<Rec> With(Recording game, Rec effect) => game.OfItsFrame(game.InOrder("atk"), effect.T)
                .Where(a => Math.Abs(a.Num(2) - effect.Num(1)) < 0.05 && Math.Abs(a.Num(3) - effect.Num(2)) < 0.05);
        }

        // A homing missile that touched somebody flies straight on from there (HomingMissile.OnTargetHit of the game). It came round in a bow and met the wizard, which a blow was
        // throwing, some hundredths of a second sooner on one screen: 12 degrees made 1.7 units at the wall, 7 units on (spells-versus-fire-host 2026-12-29_20-29-30, 78.5 s). Only the
        // ends of the same missile, begun at one and the same place, only if both had struck the same one, and no further than that apart.
        private bool EndOfAMissileThatHadStruck(Rec h, Rec g)
        {
            const int FliesMs = 5000, EndsWithinMs = 60, TogetherMs = 150;
            const double Beside = 1, SamePlace = 0.05, Farthest = 2.5;
            if (h.F[0] is not ("HitSparkEmitter" or "FireExplosion") || g.F[0] != h.F[0] || Apart(h, g, 1) > Farthest) return false;
            return Ending(_host, h).Any(a => Ending(_guest, g).Any(b => a.F[0] == b.F[0] && Math.Abs(a.T - b.T) <= TogetherMs && Apart(a, b, 2) <= SamePlace
                && StruckBy(_host, a, h.T).Intersect(StruckBy(_guest, b, g.T)).Any()));

            static double Apart(Rec a, Rec b, int at) => Math.Sqrt(Math.Pow(a.Num(at) - b.Num(at), 2) + Math.Pow(a.Num(at + 1) - b.Num(at + 1), 2));
            static IEnumerable<Rec> Ending(Recording game, Rec end) => Between(game.InOrder("prj"), end.T - FliesMs, end.T).Where(p => p.F[1] == "HomingMissile"
                && EndOf(game, p) is { } went && Math.Abs(went.T - end.T) <= EndsWithinMs && Math.Sqrt(Math.Pow(went.Num(0) - end.Num(1), 2) + Math.Pow(went.Num(1) - end.Num(2), 2)) <= Beside);
            // A guest hears of a friend's strike by its number (dmg).
            static IEnumerable<string> StruckBy(Recording game, Rec shot, long until) => Between(game.InOrder("hit"), shot.T, until).Where(r => r.F[2] == shot.F[0])
                .Concat(Between(game.InOrder("dmg"), shot.T, until)).Select(r => r.Key).Where(k => k != shot.F[0]);
        }

        // Phantom archers aim at the enemy where it stands on that screen. A blow had just begun to push the knight, 0.3 units further on the host, and the whole fan of arrows flew 9 degrees
        // another way: 12 units on, at the wall, the outermost burst of each screen has none of the other's near it (spells-chaos 2026-12-29_02-44-11, 67.5 s). Only if each lies on
        // the way of an arrow that the other screen shot too, from the same place and no further another way than a shot may.
        // Each arrow ends with a spark as well, and that had only the limit of 1.5 units, which 8 degrees are at the wall (spells-chaos 2027-01-01_11-06-55, 69.5 s: the fan 5 to 6 degrees round, sparks
        // 1.2 units apart; 1.4 in 05-35-32 and 10-36-43). Sparks come from much else, so each of those must lie where its arrow ended, in that very moment. The nearest of the other screen can be that of the next arrow of the fan. The crackle there is OnTheWayOfTheSameShot.
        private bool EndsOfAFanOfArrows(Rec h, Rec g)
        {
            const string Arrow = "PhantomArrow";
            const int FlightMs = 1000, TogetherMs = 150;
            const double Beside = 0.5, AheadOfIt = 1; // the arrow is counted at its middle, and the spark is at its head
            bool mark = h.F[0] == "HitSparkEmitter";
            return (h.F[0] == "ChaosLightningBurst" || mark) && OfAnArrowOfBoth(_host, h, _guest, false) && OfAnArrowOfBoth(_guest, g, _host, true);

            bool OfAnArrowOfBoth(Recording here, Rec burst, Recording there, bool onGuest) => Between(here.InOrder("prj"), burst.T - FlightMs, burst.T)
                .Where(a => a.F[1] == Arrow && EndsAt(here, a, burst))
                .Any(a => Between(there.InOrder("prj"), a.T - TogetherMs, a.T + TogetherMs).Any(b => b.F[0] == a.F[0] && b.F[1] == Arrow
                    && Apart(a, b) <= _rules["prj"].Distance && TurnOf(there, b) is { } other && other.F[0] != Unsaid && (onGuest ? SameTurn(b, a, _rules["prj"]) : SameTurn(a, b, _rules["prj"]))));
            bool EndsAt(Recording here, Rec arrow, Rec burst)
            {
                if (TurnOf(here, arrow) is not { } turn || turn.F[0] == Unsaid) return false;
                double way = turn.Num(0) * Math.PI / 180, x = burst.Num(1) - arrow.Num(2), y = burst.Num(2) - arrow.Num(3);
                return x * Math.Cos(way) + y * Math.Sin(way) > 0 && Math.Abs(x * Math.Sin(way) - y * Math.Cos(way)) <= Beside
                    && (!mark || EndOf(here, arrow) is { } end && Math.Abs(end.T - burst.T) <= StillMs && Units(end, 0, burst, 1) <= AheadOfIt);
            }
        }

        // The air boss's rail arrow flies some 100 units a second, 1.7 in one frame, and bursts where it is in the frame in which it meets the wall: both on the same way, 1.5 units one
        // behind the other (attack-meets-2 2026-12-29_12-01-23, 199.5 s; LANEQ3 12-25-38, 145.5 s: 1.7). Only the end of one enemy's attack with the same way on both screens, and no further along that
        // way than it flies in one frame there.
        private bool EndOfAShotAsFastAsAFrame(Rec h, Rec g)
        {
            const int FliesMs = 3000, TogetherMs = 150;
            const double FrameMs = 20, LongMs = 200, Beside = 0.3, SameWay = 2, Behind = 2.5; // Behind: frames; the arrow's own last place is not where it bursts
            if (h.F[0] is not ("WindBurstEffect" or "WindWallHitEffect")) return false;
            var there = Ends(_host, h);
            return Ends(_guest, g).Any(b => there.Any(a => a.Shot.F[0] == b.Shot.F[0] && a.Shot.F[1] == b.Shot.F[1] && a.Blow == b.Blow && Math.Abs(a.Shot.T - b.Shot.T) <= TogetherMs
                && Math.Abs(a.Way - b.Way) <= SameWay && OneFrame(a.Way * Math.PI / 180, Math.Min(a.Speed, b.Speed) * FrameMs)));

            bool OneFrame(double way, double step)
            {
                double x = g.Num(1) - h.Num(1), y = g.Num(2) - h.Num(2);
                return Math.Abs(x * Math.Cos(way) + y * Math.Sin(way)) <= step && Math.Abs(x * Math.Sin(way) - y * Math.Cos(way)) <= Beside;
            }

            // How fast: from where its blow began to where it was last, in the time between.
            List<(Rec Shot, string Blow, double Way, double Speed)> Ends(Recording game, Rec burst)
            {
                var ends = new List<(Rec, string, double, double)>();
                foreach (var gone in game.OfItsFrame(game.InOrder("went"), burst.T).Where(w => w.Key.StartsWith('p')))
                {
                    var shot = Between(game.InOrder("prj", gone.Key[1..]), gone.T - FliesMs, gone.T).LastOrDefault(p => !p.F[0].StartsWith('w'));
                    var blow = Between(game.InOrder("went"), gone.T - 1, gone.T + 1).Where(w => w.Key.StartsWith('a') && w.F[0] == gone.F[0] && w.F[1] == gone.F[1])
                        .Select(w => Between(game.InOrder("atk", w.Key[1..]), gone.T - FliesMs, gone.T).LastOrDefault()).FirstOrDefault(a => a != null);
                    if (shot == null || blow == null || gone.T - blow.T < LongMs || TurnOf(game, shot) is not { } turn || turn.F[0] == Unsaid) continue;
                    double speed = Math.Sqrt(Math.Pow(gone.Num(0) - blow.Num(2), 2) + Math.Pow(gone.Num(1) - blow.Num(3), 2)) / (gone.T - blow.T);
                    if (Math.Sqrt(Math.Pow(gone.Num(0) - burst.Num(1), 2) + Math.Pow(gone.Num(1) - burst.Num(2), 2)) <= Behind * speed * FrameMs) ends.Add((shot, blow.F[1], turn.Num(0), speed));
                }
                return ends;
            }
        }

        // The spinner of an Air Spin flies around its wizard, once in half a second. A blow ends the cast, and the effect is where the spinner was just then: some
        // frames later it is on the other side (versus-match-lightning 2026-12-28_18-56-13, 48.6 and 162.5 s). Only if both screens had it, around one wizard.
        private bool EndOfASpinner(Rec h, Rec g)
        {
            const int FliesMs = 1000;
            const double Round = 3;
            const string Twirl = "WindTwirlSmallEffect", Dust = "DustEmitter"; // at one place, one after the other
            return h.F[0] is Twirl or Dust && Who(_host, h).Intersect(Who(_guest, g)).Any();

            static IEnumerable<string> Who(Recording game, Rec end) =>
                game.OfItsFrame(game.InOrder("cos"), end.T).Any(t => t.F[0] == Twirl && t.F[1] == end.F[1] && t.F[2] == end.F[2])
                    ? Between(game.InOrder("prj"), end.T - FliesMs, end.T).Where(p => p.F[0].StartsWith('w') && p.F[1] == Spinner
                        && PlaceAt(game.InOrder("wiz", p.F[0][1..]), end.T) is var (x, y) && Math.Pow(end.Num(1) - x, 2) + Math.Pow(end.Num(2) - y, 2) <= Round * Round).Select(p => p.F[0])
                    : Array.Empty<string>();
        }

        // A summoner's charging familiar whirls up dust where its charge is over by the clock. The guest stood still for 130 ms just then (the recorder's own memory was cleared away),
        // and its familiar, at 40 units a second, was seen where it had been before that: 7.1 units back (playthrough-loop 2026-12-29_21-47-35, 1149.6 s; the other guest had it
        // 1.1 back). Only dust above one enemy on both screens, the guest's on the way that the host's had come, and no further back than the long frame and the usual delay make.
        // The sound of that end comes in the same step, at the body itself: three of one summoner were heard 3.7 to 4.4 units back after a frame of 171 ms (enemies-people-2 2027-01-02_07-49-49, 80.0 s).
        private bool EndOfAChargeInALongFrame(Rec h, Rec g)
        {
            const double DustAbove = 1, Beside = 0.5;
            const int BackMs = 400, UsuallyMs = 100;
            if (h.F[0] is not ("DustEmitter" or "TornadoEnd")) return false;
            double above = h.F[0] == "DustEmitter" ? DustAbove : 0;
            double held = _guest.HeldUp(g.T - BackMs, g.T + StillMs);
            if (held <= _rules["feel"].FrameMs) return false;
            return _hostSpawns.Any(spawns => PrefabOf(spawns.Key, h.T) == "OrbChargeFamiliar" && Under(_host, spawns.Key, h, h.T, h.T)
                && Under(_host, spawns.Key, g, h.T - (long)held - UsuallyMs, h.T)
                && _guest.InOrder("est", spawns.Key).FindLast(s => s.T <= g.T)?.F[0] == "Attack");

            // Whether it was right under the dust at some time between the two.
            bool Under(Recording game, string enemy, Rec dust, long from, long to)
            {
                const int StepMs = 5;
                for (long t = from; t <= to; t += StepMs)
                    if (PlaceAt(game.InOrder("ene", enemy), t) is var (x, y) && Math.Pow(dust.Num(1) - x, 2) + Math.Pow(dust.Num(2) - above - y, 2) <= Beside * Beside) return true;
                return false;
            }
        }

        // Two shots that meet knock once each where they are, but only one of them makes the spark. On the guest that is the one whose end the host tells of, on the host
        // whichever the game asked first, and long shots are up to 3 units apart in that moment (playthrough-rush 2026-12-29_01-04-47, 243.5 s, and 02-10-51, 313.6 s). Only if the
        // host has the knock of both in that frame, the guest's spark is at the one and the host's at the other, and the guest has the knock beside its spark.
        private bool SparkOfTheOtherOfTwoShots(Rec h, Rec g)
        {
            const double SparkAt = 0.35;
            if (h.F[0] != "HitSparkEmitter") return false;
            List<Rec> Knocks(Recording game, long t) => game.OfItsFrame(game.InOrder("snd"), t).Where(s => s.F[0] == "ImpactNegate").ToList();
            bool At(Rec knock, Rec spark) => Math.Pow(knock.Num(1) - spark.Num(1), 2) + Math.Pow(knock.Num(2) - spark.Num(2), 2) <= SparkAt * SparkAt;
            var both = Knocks(_host, h.T);
            return both.Any(one => At(one, h) && !At(one, g)) && both.Any(other => At(other, g) && !At(other, h)) && Knocks(_guest, g.T).Any(k => At(k, g));
        }

        // While the last boss gets ready, five flashes crackle around it, each at a point within 1.5 units that the game rolls (FinalBossReadyState.Update): two of them
        // can be 3 units apart (playthrough-rush 2026-12-29_01-56-21, 439.6 s: 2.0). They hurt nobody. Only if it gets ready on both screens and both lie in that circle.
        private bool CracklesAroundTheLastBoss(Rec h, Rec g)
        {
            const double Rolled = 1.5, Slack = 0.2, HandsAbove = 1; // Boss.attackOriginTrans, above its place
            return h.F[0] == "ChaosLightningBurst" && In(_host, h) && In(_guest, g);

            bool In(Recording game, Rec flash) => _hostSpawns.Any(spawns => PrefabOf(spawns.Key, flash.T) == "FinalBoss"
                && game.InOrder("est", spawns.Key).FindLast(s => s.T <= flash.T)?.F[0] == "Ready"
                && PlaceAt(game.InOrder("ene", spawns.Key), flash.T) is var (x, y)
                && Math.Pow(flash.Num(1) - x, 2) + Math.Pow(flash.Num(2) - y - HandsAbove, 2) <= Math.Pow(Rolled + Slack, 2));
        }

        // StageTitleUI.AnnounceVictory throws confetti in the middle of the own screen and 2.5 units to each side of it. That of chests, balloons and relics has a place.
        private bool ForAVictory(Rec h, Rec g)
        {
            const double Side = 2.5, Slack = 0.05;
            return h.F[0] == "ConfettiEffect" && InARow(_host, h) && InARow(_guest, g);

            static bool InARow(Recording game, Rec one)
            {
                var row = game.OfItsFrame(game.InOrder("cos"), one.T).Where(c => c.F[0] == one.F[0] && Math.Abs(c.Num(2) - one.Num(2)) <= Slack).ToList();
                bool At(double x) => row.Exists(c => Math.Abs(c.Num(1) - x) <= Slack);
                return row.Exists(c => Math.Abs(c.Num(1) - one.Num(1)) <= 2 * Side + Slack && At(c.Num(1) - Side) && At(c.Num(1) + Side));
            }
        }

        // What a flying thing leaves behind again and again, after a time that each screen rolls: it lies elsewhere along the flight, and may not lie beside it.
        // So it counts from the line between any two of the host's in that moment.
        // Sounds too: an Exploding Boulder drills anew every 0.2 s by a clock that ran on while it was charged, at 20 units a second that is up to 4 units. The guest drilled within 20 ms of the host's
        // three times, 1.6 to 1.8 units further back: it had heard of the throw 65 ms later, in a frame of 50 ms (throws-land 2026-12-30_07-29-49, 59.6 to 60.1 s).
        private static bool AlongItsWay(List<Rec> host, Rec h, Rec g, double distance)
        {
            const double Longest = 15; // half a second of the fastest, a Chaos Eraser of the last boss: 30 units a second
            var near = Between(host, h.T - OneMomentMs, h.T + OneMomentMs).ToList();
            return near.Exists(a => near.Exists(b => !ReferenceEquals(a, b) && FromLine(a, b) <= distance));

            double FromLine(Rec a, Rec b)
            {
                double x = b.Num(1) - a.Num(1), y = b.Num(2) - a.Num(2), length = Math.Sqrt(x * x + y * y);
                if (length < 0.01 || length > Longest) return double.MaxValue;
                double toX = g.Num(1) - a.Num(1), toY = g.Num(2) - a.Num(2), along = (toX * x + toY * y) / length;
                return along < 0 || along > length ? double.MaxValue : Math.Abs(toX * y - toY * x) / length;
            }
        }

        // The last crackle of a flight has no other after it to draw that line to, but the flight ends somewhere: a Chaos Ball's was 1.5 units further on the guest, between
        // the host's last one and the wall (attack-meets-2 2026-12-29_12-25-38, 365.4 s).
        private bool BetweenItsLastOneAndItsEnd(Rec h, Rec g)
        {
            const int NextMs = 200; // they come every 0.15 s
            const double Beside = 0.2;
            return Between(_host.InOrder("went"), h.T, h.T + NextMs).Any(end =>
            {
                double x = end.Num(0) - h.Num(1), y = end.Num(1) - h.Num(2), length = Math.Sqrt(x * x + y * y), toX = g.Num(1) - h.Num(1), toY = g.Num(2) - h.Num(2);
                if (!end.Key.StartsWith('p') || length < 0.01) return false;
                double along = (toX * x + toY * y) / length;
                return along >= 0 && along <= length && Math.Abs(toX * y - toY * x) / length <= Beside;
            });
        }

        // Two big balls of the last boss are under way at once, and each screen marks their ways every 0.15 s, at moments of its own. So the last mark of one ball on the host was paired with a mark of the other
        // ball on the guest, 0.4 s before (attack-meets-4 2026-12-30_22-20-18, 192.2 and 192.9 s: 12.6 and 35.2 units), and the two rules above look round the host's of the pair only. Here each mark is asked
        // for itself: it lies on the way of a ball that the other screen has too, from where it was shot to where it went, while it flew there, and that screen has a mark of its own on that way not
        // more than a step further on or back. The end is where the recorder saw the ball last, and a mark is as far ahead of that as it flies in a picture or two: the guest's last one, a moment before the end
        // that both balls had at one place, lay 0.6 units past it (2027-01-01_10-03-34, 296.8 s). Only one that came as its own screen's ball ended there. A ball that leaves no marks on one screen, or flies another way there, is told.
        private bool EachOnTheWayOfABallOfBoth(Rec h, Rec g)
        {
            const string Ball = "ChaosBall";
            const int FlightMs = 4000;
            const double Beside = 0.2, Step = 6; // 30 units a second, and a frame more than 0.15 s: 5.4 on the host
            return Marked(_guest, h) && Marked(_host, g);

            bool Marked(Recording other, Rec mark) => Between(other.InOrder("prj"), mark.T - FlightMs, mark.T + OneMomentMs).Where(p => p.F[1] == Ball).Any(shot =>
                Between(other.InOrder("went"), shot.T, shot.T + FlightMs).FirstOrDefault(w => w.Key == "p" + shot.Key) is { } end && mark.T <= end.T + OneMomentMs
                && Along(shot, end, mark, EndedThere(other == _host ? _guest : _host, mark)) is { } here
                && Between(other.InOrder("cos"), mark.T - OneMomentMs, mark.T + OneMomentMs).Any(c => c.F[0] == mark.F[0] && Along(shot, end, c, 0) is { } there && Math.Abs(there - here) <= Step));

            static double EndedThere(Recording game, Rec mark)
            {
                const int TwoFramesMs = 34;
                const double TwoFrames = 1;
                return Between(game.InOrder("went"), mark.T, mark.T + TwoFramesMs).Any(w => w.Key[0] == 'p' && Math.Sqrt(Math.Pow(w.Num(0) - mark.Num(1), 2) + Math.Pow(w.Num(1) - mark.Num(2), 2)) <= TwoFrames) ? TwoFrames : 0;
            }

            static double? Along(Rec shot, Rec end, Rec mark, double past)
            {
                double x = end.Num(0) - shot.Num(2), y = end.Num(1) - shot.Num(3), length = Math.Sqrt(x * x + y * y), toX = mark.Num(1) - shot.Num(2), toY = mark.Num(2) - shot.Num(3);
                if (length < 0.01) return null;
                double along = (toX * x + toY * y) / length;
                return along >= -Beside && along <= length + Beside + past && Math.Abs(toX * y - toY * x) / length <= Beside ? along : null;
            }
        }

        // These scenarios hold a blow, a press or news back on one screen, put a wizard, a boss or a shot elsewhere there, or spoil the network. What then sounds or flies
        // somewhere else is their purpose, and only some of them write down when. Their own steps say what must be the same in the end.
        private bool ThingsAreSetApart() => _host.Of("hdr").FirstOrDefault()?.F is { Length: > 4 } hdr && System.Text.RegularExpressions.Regex.IsMatch(hdr[4],
            "^(refused-sweep-|moments|shots-apart|rebound|arcana-meets|attack-meets|caught|swing-turn|late-release|crossing|swap-press|ground-aims|fault-)");

        private const int LayerField = 6, BodyField = 7; // the wizard or enemy that it hangs on, and its place on that; most effects hang on none

        private static bool OnOneBody(Rec h, Rec g) => h.F.Length > BodyField + 2 && g.F.Length > BodyField + 2 && h.F[BodyField] == g.F[BodyField];

        // A crate that a wizard runs into flashes and knocks where that wizard is, and it breaks once. Two ran into it from two sides in one moment: the guest's own
        // blow counts at once on its screen, and on the host's the other wizard was there first (both-at-once 2026-12-28_18-33-46, 24.0 s). Only then: the
        // guest's is at its own wizard, the host's at another one, both wizards were there on both screens, and one thing broke between them at one place.
        private bool BothRanIntoIt(string kind, string name, Rec h, Rec g, int place)
        {
            const double Reach = 0.6, Between = 2.5, SamePlace = 0.1;
            const int BreaksWithinMs = 50, StepMs = 25;
            if (!(kind == "cos" && name == "HitSparkEmitter" || kind == "snd" && name == "ImpactPhysicalLight")) return false;
            if (!Is(_guest, _guest.Slot, g, g.T)) return false;
            string? other = _host.Of("wiz").Select(r => r.Key).Distinct().FirstOrDefault(slot => slot != _guest.Slot && Is(_host, slot, h, h.T));
            return other != null && Around(_host, _guest.Slot, g, h.T) && Around(_guest, other, h, g.T)
                && Broken(_host, h.T).Any(a => Broken(_guest, g.T).Any(b => b.F[0] == a.F[0] && Apart(a, 1, b, 1) <= SamePlace));

            bool Is(Recording game, string slot, Rec spark, long t) => PlaceAt(game.InOrder("wiz", slot), t) is var (x, y)
                && Math.Sqrt(Math.Pow(x - spark.Num(place), 2) + Math.Pow(y - spark.Num(place + 1), 2)) <= Reach;
            bool Around(Recording game, string slot, Rec spark, long t)
            {
                for (long at = t - OneMomentMs; at <= t + OneMomentMs; at += StepMs) if (Is(game, slot, spark, at)) return true;
                return false;
            }
            IEnumerable<Rec> Broken(Recording game, long t) => game.Of("cos").Where(r => Math.Abs(r.T - t) <= BreaksWithinMs && r.F[0].Contains("Break")
                && Apart(r, 1, h, place) <= Between && Apart(r, 1, g, place) <= Between);
            static double Apart(Rec a, int ofA, Rec b, int ofB) => Math.Sqrt(Math.Pow(a.Num(ofA) - b.Num(ofB), 2) + Math.Pow(a.Num(ofA + 1) - b.Num(ofB + 1), 2));
        }

        // parry shows the host's wizard two units aside on the guest's screen while the news of the parry is read there, and says so (kind "apart", "wizard"; 2026-12-29_15-18-00, 12.3 s).
        // The spark is drawn at the wizard. Without that way it has to be where the host's is. Only what came between that word and the one that the wizard is back: drawing the spark took
        // 7 ms in one run (parry-versus 2026-12-29_17-11-25, 16.6 s), so no fixed time tells it.
        private bool AtAWizardPutAsideByTheTest(Rec h, Rec g, int place, double distance)
        {
            const int BackAtMostMs = 1000;
            const double SamePlace = 0.02;
            var puts = _guest.InOrder("apart").FindAll(r => r.Key == "wizard" && r.F.Length > 5);
            bool BackAfter(Rec r) => puts.Find(b => b.T >= r.T && b != r && b.F[0] == r.F[0]) is { } back && g.T <= back.T && back.T - r.T <= BackAtMostMs
                && Math.Abs(back.Num(4) - r.Num(2)) <= SamePlace && Math.Abs(back.Num(5) - r.Num(3)) <= SamePlace;
            return puts.Exists(r => g.T >= r.T && BackAfter(r)
                && Math.Sqrt(Math.Pow(g.Num(place) - r.Num(4), 2) + Math.Pow(g.Num(place + 1) - r.Num(5), 2)) <= distance
                && Math.Sqrt(Math.Pow(g.Num(place) - r.Num(4) + r.Num(2) - h.Num(place), 2) + Math.Pow(g.Num(place + 1) - r.Num(5) + r.Num(3) - h.Num(place + 1), 2)) <= distance);
        }

        // The game sets a joining wizard on a free place beside another one, by chance, with a portal there. coop-move-smoke moved it to its start line 16 ms later and said so (kind "apart", "wizard"). The guest
        // heard of the wizard only after that and showed portal and wizard where it had been put (2027-01-01_12-36-13, 10.1 s: 1.7 units apart; 0.3 to 1.7 in the other runs).
        // The host's portal must be where that word has it from and the guest's where it has it to, and the wizard must be new on the guest and stand there.
        private bool PortalOfOneThatTheTestMovedAsItCame(Rec h, Rec g)
        {
            const int JustMs = 50, StandsMs = 200, NewMs = 1000;
            const double SamePlace = 0.05;
            if (h.F[0] != "SpawnPortal") return false;
            bool At(Rec r, int x, double atX, double atY) => Math.Abs(r.Num(x) - atX) <= SamePlace && Math.Abs(r.Num(x + 1) - atY) <= SamePlace;
            return Between(_host.InOrder("apart"), h.T, h.T + JustMs).Any(put => put.Key == "wizard" && put.F.Length > 5 && g.T >= h.T
                && At(h, 1, put.Num(2), put.Num(3)) && At(g, 1, put.Num(4), put.Num(5))
                && !Between(_guest.InOrder("wiz", put.F[0]), g.T - NewMs, g.T - 1).Any()
                && Between(_guest.InOrder("wiz", put.F[0]), g.T, g.T + StandsMs).FirstOrDefault() is { } stands && At(stands, 0, put.Num(4), put.Num(5)));
        }

        // A wizard whom a tornado threw at 34 units a second cast a Fire Arc: on the guest, 55 ms later, he was 1.8 units behind. Its first blast is beside a body that is off (below).
        // The arc then flew the same way on both screens, and its last blast was 1.6 units off for the same reason, 0.75 s later and far from any body (fault-lossy-5
        // 2026-12-29_20-02-05, 73.2 s). Only the end of the same wizard's shot, as far off and to the same side as its beginning, and only if that was beside such a body.
        private bool EndOfAShotThatBeganAsFarOff(Rec h, Rec g, double distance)
        {
            const int FliesMs = 3000, TogetherMs = 150;
            const double AtItsEnd = 1, AsFar = 0.5;
            var there = Ended(_host, h);
            return Ended(_guest, g).Any(b => there.Any(a => a.F[0] == b.F[0] && a.F[1] == b.F[1] && Math.Abs(a.T - b.T) <= TogetherMs
                && Apart(g.Num(1) - h.Num(1) - (b.Num(2) - a.Num(2)), g.Num(2) - h.Num(2) - (b.Num(3) - a.Num(3))) <= AsFar && BesideABodyThatIsOff(a, b, 2, distance)));

            static double Apart(double x, double y) => Math.Sqrt(x * x + y * y);

            static List<Rec> Ended(Recording game, Rec blast) => game.OfItsFrame(game.InOrder("went"), blast.T)
                .Where(w => w.Key.StartsWith('p') && Apart(w.Num(0) - blast.Num(1), w.Num(1) - blast.Num(2)) <= AtItsEnd)
                .Select(w => Between(game.InOrder("prj", w.Key[1..]), w.T - FliesMs, w.T).LastOrDefault(p => p.F[0].StartsWith('w'))).OfType<Rec>().ToList();
        }

        // Whoever is struck flashes in that frame, on each screen, and the spark is at the same point of the body.
        // A dash that a held blow cut struck an enemy on the guest alone, and that spark was taken for the one of the blow: 2.2 units apart (stun-edge 2026-12-30_16-33-01, 41.0 s).
        private bool OnTheSameStruckBody(Rec h, Rec g)
        {
            const double SamePoint = 0.3, OnIt = 3;
            List<Rec> Struck(Recording game, Rec spark) => game.OfItsFrame(game.InOrder("cos"), spark.T).Where(c => c.F[0].StartsWith("Flash.", StringComparison.Ordinal)
                && Math.Abs(c.Num(1) - spark.Num(1)) <= OnIt && Math.Abs(c.Num(2) - spark.Num(2)) <= OnIt).ToList();
            var here = Struck(_guest, g);
            return Struck(_host, h).Any(a => here.Any(b => b.F[0] == a.F[0]
                && Math.Abs(h.Num(1) - a.Num(1) - g.Num(1) + b.Num(1)) <= SamePoint && Math.Abs(h.Num(2) - a.Num(2) - g.Num(2) + b.Num(2)) <= SamePoint));
        }

        // It was as far from a wizard or an enemy here as there, and that body itself was not at one place on both screens in that moment: how far that
        // may be is for the rule of the bodies.
        private bool BesideABodyThatIsOff(Rec h, Rec g, int place, double distance)
        {
            const double Beside = 3;
            // The stars over a stunned boss hang 3.25 units above it. A blow ended its dash after 49 ms, when it was 1.7 units apart on two screens (playthrough-rush
            // 2026-12-29_02-10-51, 438.9 s). So far away only what is at the same point of the body on both.
            const double Above = 4, SamePoint = 0.1;
            const int FrameMs = 20;
            const double Leap = 5;
            return _bodies.Value.Any(b => Moments(_host, b.Host, h.T).Any(there => Length(h.Num(place) - there.X, h.Num(place + 1) - there.Y) is var far && far <= Above
                && Moments(_guest, b.Guest, g.T).Any(here => Length(g.Num(place) - here.X - (h.Num(place) - there.X), g.Num(place + 1) - here.Y - (h.Num(place + 1) - there.Y)) <= (far <= Beside ? distance : SamePoint)))
                || Moments(_host, b.Host, h.T).Any(there => Length(h.Num(place) - there.X, h.Num(place + 1) - there.Y) <= SamePoint) && StoodStill(b.Guest));

            // The way between two entries is taken as even, and so a copy that had not set out yet was 1.6 units on its way: a test put its wizard 5 units over into the zone that charges the signature,
            // and the word of the chime was played one picture before the copy went there (signature-zone 2027-01-01_10-46-44, 29.3 s). Only at the very point of its last two entries, and only if the host's
            // was at the very point of that body as well.
            bool StoodStill(List<Rec> path)
            {
                int next = FirstAtOrAfter(path, g.T);
                return next >= 2 && next < path.Count && path[next].T - path[next - 2].T <= LongestSampleGapMs
                    && At(path[next - 1]) && At(path[next - 2]);

                bool At(Rec entry) => Length(g.Num(place) - entry.Num(0), g.Num(place + 1) - entry.Num(1)) <= SamePoint;
            }

            // A body is written down before or after what it does in a frame, and one that flies back out of a pit goes 60 units a second.
            static IEnumerable<(double X, double Y)> Moments(Recording game, List<Rec> path, long t)
            {
                // Struck in that very frame it flashes, and that names its place. A leap slams its target down at 60 units a second and lets it bounce, all between two entries
                // of the body (landing-cut-versus 2026-12-29_01-24-56, 40.6 s: struck 2.5 units higher on the guest, one frame before the host's).
                if (path.Count > 0)
                    foreach (var flash in game.OfItsFrame(game.InOrder("cos"), t).Where(c => c.F[0] == "Flash." + (path[0].Kind == "wiz" ? "w" : "e") + path[0].Key))
                        yield return (flash.Num(1), flash.Num(2));
                for (int off = -FrameMs; off <= FrameMs; off += FrameMs)
                    if (PlaceAt(path, t + off) is { } at) yield return at;
                // Between two entries it can have leapt, and nobody knows when: a wizard that is called to its friends takes its shield along
                // (playthrough-fire 2026-12-28_15-03-34, 734.3 s: 56 units).
                int after = FirstAtOrAfter(path, t);
                if (after == 0 || after == path.Count) yield break;
                Rec a = path[after - 1], b = path[after];
                if (Length(a.Num(0) - b.Num(0), a.Num(1) - b.Num(1)) < Leap) yield break;
                yield return (a.Num(0), a.Num(1));
                yield return (b.Num(0), b.Num(1));
            }
            static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
        }
    }
}
