using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // How long a shot, a helper, a strike or a warning was there, and where it ended (record "went"), judged where it is surely the same one on both screens (package ASPECTSTOLD).
    // Until then each was compared with the nearest of its name, and in 785 runs thousands of neighbours were taken for one another: a whirlpool "ended 203 units apart". So nobody read
    // the warnings, and a ball of lightning that hung at an icicle for 0.94 s on the host and for 0.08 s on the guest stood among them (at-rest-1 2026-12-31_01-36-10, 48.6 s).
    internal sealed partial class Comparer
    {
        private const int ColourField = 4, AloneMs = 1500, BegunMs = 300, EndedMs = 300, AfterAStepMs = 12000, NewsMs = 100;
        private const double LastedPart = 0.2, EndedApart = 3, OnItsWizard = 1.5, UnitsAMs = 0.041;

        private sealed class Pair
        {
            public Rec Host = null!, Guest = null!, HostsEnd = null!, GuestsEnd = null!;
        }

        /// <summary>Those that have no other of their name and owner near them on either screen, began together, and whose end both recordings know. The shots of a volley begin in one
        /// frame at one place: they are one another's by their order, if both screens have as many.</summary>
        private IEnumerable<Pair> SurelyTheSame(string kind)
        {
            foreach (var (_, host, guest) in Groups(kind, r => kind == "min" ? r.F[0] : r.F[0] + " " + r.F[1]))
            {
                var theirs = Volleys(guest);
                foreach (var ours in Volleys(host))
                {
                    long at = ours[0].T;
                    if (!Time.Steady(at, AloneMs)) continue;
                    var near = theirs.FindAll(v => Math.Abs(v[0].T - at) <= AloneMs);
                    if (near.Count != 1 || near[0].Count != ours.Count || Math.Abs(near[0][0].T - at) > BegunMs) continue;
                    var its = kind == "min" ? near[0] : ByPlace(ours, near[0]);
                    for (int i = 0; i < ours.Count; i++)
                        if (EndOf(_host, ours[i]) is { } there && EndOf(_guest, its[i]) is { } here && Time.Steady(there.T, OneMomentMs) && Time.Steady(here.T, OneMomentMs))
                            yield return new Pair { Host = ours[i], Guest = its[i], HostsEnd = there, GuestsEnd = here };
                }
            }

            // Two rooms' spirits can strike in one moment, and the guest has them in the other order (rooms-fire-2 at 120 pictures a second, 2026-12-31_16-17-24, 212.7 s: two Flame Zones,
            // 10.5 units apart). Only if each has one of its own at its place there; else the order says it, and a difference stays one.
            static List<Rec> ByPlace(List<Rec> ours, List<Rec> theirs)
            {
                const int Place = 2;
                if (!ours.Where((r, i) => Far(r, Place, theirs[i], Place) > EndedApart).Any()) return theirs;
                var left = new List<Rec>(theirs);
                var its = new List<Rec>();
                foreach (var one in ours)
                {
                    var nearest = left.OrderBy(r => Far(one, Place, r, Place)).First();
                    if (Far(one, Place, nearest, Place) > EndedApart) return theirs;
                    left.Remove(nearest);
                    its.Add(nearest);
                }
                return its;
            }

            // Only those with no other one near them.
            static List<List<Rec>> Volleys(List<Rec> all)
            {
                var volleys = new List<List<Rec>>();
                foreach (var r in all)
                {
                    if (volleys.Count == 0 || r.T - volleys[^1][0].T > OneMomentMs) volleys.Add(new List<Rec>());
                    volleys[^1].Add(r);
                }
                return volleys.Where((v, i) => (i == 0 || v[0].T - volleys[i - 1][^1].T > AloneMs) && (i + 1 == volleys.Count || volleys[i + 1][0].T - v[^1].T > AloneMs)).ToList();
            }
        }

        private void ThingsThatLasted()
        {
            if (_host.Of("went").Count == 0 || _guest.Of("went").Count == 0) return;
            foreach (string kind in new[] { "prj", "min", "warn", "atk" })
            {
                var set = new Differences();
                foreach (var one in SurelyTheSame(kind))
                {
                    long from = Math.Min(one.Host.T, one.Guest.T), to = Math.Max(one.HostsEnd.T, one.GuestsEnd.T);
                    string name = kind == "min" ? "helper " + one.Host.F[0] : $"{(kind == "prj" ? "projectile" : kind == "atk" ? "attack" : "warning")} {one.Host.F[1]}{(one.Host.F[0] == "-" ? "" : " of " + one.Host.F[0])}";
                    long hostsEnd = BrokeInTheHand(kind, one) ?? one.HostsEnd.T, there = hostsEnd - one.Host.T, here = one.GuestsEnd.T - one.Guest.T;
                    double off = Math.Sqrt(Math.Pow(one.HostsEnd.Num(0) - one.GuestsEnd.Num(0), 2) + Math.Pow(one.HostsEnd.Num(1) - one.GuestsEnd.Num(1), 2));
                    set.Pairs++;
                    for (int i = ColourField; kind == "prj" && i <= ColourField + 1 && i < one.Host.F.Length && i < one.Guest.F.Length; i++)
                        if (one.Host.F[i] != one.Guest.F[i] && !By(one.Host, i == ColourField && NewHereAndUsedThere(one), "NewHereAndUsedThere"))
                            Report(kind, one.Host.T, $"{name} had the {(i == ColourField ? "colour" : "layer")} {one.Host.F[i]} on the host and {one.Guest.F[i]} on the guest");
                    if (kind == "atk" && EndsWithItsShot(one)) continue; // told as that
                    // The game makes the pieces of such a wall, switches them off and then on one after another. Which of them the recorder still sees off is by the frame: of the 16 of one wall
                    // none, one, two or all were there for long, from wall to wall on one screen as well (rooms-fire-1, 2026-12-31_10-29-33 and 16-14-23). Its loop and its hits are compared.
                    if (kind == "atk" && By(one.Host, one.Host.F[1] == "HazardFireWall", "PieceOfAFireWall")) continue;
                    if (kind == "atk" && By(one.Host, IsLancersWave(one.Host), "PieceOfALancersWave")) continue; // the wave is judged as a whole (LancerWaves.cs)
                    if (kind == "atk" && By(one.Host, SeenOffBeforeItCameUp(one))) continue; // the pieces are judged one by one (WavePieces.cs)
                    string text = Math.Abs(hostsEnd - one.GuestsEnd.T) > EndedMs && Math.Abs(there - here) > Math.Max(EndedMs, LastedPart * Math.Max(there, here))
                            && !By(one.Host, InSlowMotion(from, to), "LastedIntoTheSlowMotion") && !By(one.Host, InALongFrame(from, to), "LastedThroughALongFrame")
                            && !By(one.Host, InTheWallAsItsFlightWasOver(kind, one), "InTheWallAsItsFlightWasOver")
                        ? $"{name} was there for {Words.Sec(there)} on the host and for {Words.Sec(here)} on the guest"
                        // A line goes with its body, and the place of a strike with a shot of its own is that shot's.
                        // All the last boss's orbs ended with him, on the guest 0.06 s younger, and in that time each flies 2.5 units: 3.1 in 76 ms (last-boss 2026-12-31_10-22-49, 34.0 s).
                        : off > EndedApart + (Math.Abs(there - here) <= NewsMs ? UnitsAMs * Math.Abs(there - here) : 0) && kind != "warn" && !(kind == "atk" && HasAShot(one)) && !By(one.Host, OnItsOwnWizard(one), "EndedOnItsWizard") && !By(one.Host, EndedElsewhereForACause(kind, one), "EndedElsewhereForACause") && !By(one.Host, CoilBehindAsTheLastBossDied(one), "CoilBehindAsTheLastBossDied") && !By(one.Host, InALongFrame(from, to), "EndedThroughALongFrame")
                            ? string.Format(CultureInfo.InvariantCulture, "{0} ended at ({1}, {2}) on the host, {3:0.0} units away on the guest", name, one.HostsEnd.F[0], one.HostsEnd.F[1], off) : "";
                    if (text == "" || By(one.Host, MetHimHereOnly(one), "ThingThatMetHimHereOnly")) continue;
                    // A step that sets the screens apart does it to see what the mod makes of it, and asks for the end itself.
                    if (SetApartBefore(from, to)) set.Add(name, $"{text} at {Clock(one.Host.T)}");
                    else Report(kind, one.Host.T, text);
                }
                Tell(set, "things of one name after a step that set the screens apart some lasted longer or ended elsewhere");
            }
        }

        // Each ice boss has 35 orbs of his own and takes them in turn. The colour is read as one is taken, before its animation has drawn: a new one is still as the game made it (alpha 3 of 4), a used
        // one as its last flight left it (4). The boss of a guest that came back is new, and the host's has begun again with his first (boss-sync 2027-01-01_09-36-05, 6.7 s: 20 before the
        // recording and 15 in it). Only the alpha, and only if the paler screen has shown none but new ones so far, no more than there are, and the other one only used ones since its first.
        private bool NewHereAndUsedThere(Pair one)
        {
            const int OrbsOfABoss = 35;
            if (one.Host.F[1] != "WaterBarrage") return false;
            bool newHere = one.Guest.F[ColourField].EndsWith("-3", StringComparison.Ordinal);
            string made = (newHere ? one.Guest : one.Host).F[ColourField], used = (newHere ? one.Host : one.Guest).F[ColourField];
            if (!made.EndsWith("-3", StringComparison.Ordinal) || used != made[..^1] + "4") return false;
            var its = UpTo(newHere ? _guest : _host, newHere ? one.Guest : one.Host);
            var others = UpTo(newHere ? _host : _guest, newHere ? one.Host : one.Guest);
            int first = others.IndexOf(used);
            return its.Count <= OrbsOfABoss && its.TrueForAll(c => c == made) && others.Take(first).All(c => c == made) && others.Skip(first).All(c => c == used);

            // In the order in which they were written: those of one ring have one moment.
            static List<string> UpTo(Recording game, Rec orb)
            {
                var all = game.InOrder("prj").FindAll(r => r.T <= orb.T && r.F.Length > ColourField && r.F[1] == orb.F[1]);
                return all.Take(IndexIn(all, orb) + 1).Select(r => r.F[ColourField]).ToList();
            }
        }

        // The pieces of every other wave are made, switched off and switched on one after another as well. The guest's recorder saw the first of an ice wave off 8 ms before it came up, the host's looked 2 ms
        // after that: "there for 1.3 s and for 0.0 s" (at-rest-4 at 120 pictures a second, 2027-01-01_09-30-35, 32.6 s). In 900 recordings it was so for 20 of 228 on hosts and 22 of 312 on guests.
        // Only if the one that seems gone came up after that look, and the same piece came up on the other screen before its end was seen there.
        private bool SeenOffBeforeItCameUp(Pair one)
        {
            const int LookMs = 60, NextMs = 100, PieceAt = 4, Place = 2;
            bool hosts = one.HostsEnd.T - one.Host.T < one.GuestsEnd.T - one.Guest.T;
            var (shortGame, shortOne, shortEnd) = hosts ? (_host, one.Host, one.HostsEnd) : (_guest, one.Guest, one.GuestsEnd);
            var (longGame, longOne, longEnd) = hosts ? (_guest, one.Guest, one.GuestsEnd) : (_host, one.Host, one.HostsEnd);
            if (shortEnd.T - shortOne.T > LookMs) return false;
            Rec? CameUp(Recording game, Rec made) => Between(game.InOrder("again"), made.T, made.T + NextMs)
                .FirstOrDefault(r => r.F.Length > PieceAt && r.F[0] == made.F[0] && r.F[1] == made.F[1] && r.Num(PieceAt) > 0 && Far(r, Place, made, Place) <= OnItsWizard);
            return CameUp(shortGame, shortOne) is { } here && CameUp(longGame, longOne) is { } there && here.F[PieceAt] == there.F[PieceAt] && here.T >= shortEnd.T && there.T <= longEnd.T;
        }

        private bool SetApartBefore(long from, long to) =>
            ThingsAreSetApart() || _host.Of("apart").Concat(_guest.Of("apart")).Any(r => r.T >= from - AfterAStepMs && r.T <= to + EndedMs);

        // The last of its pictures is stretched twenty times as the round or the fight is won, and only on the screen where one was left (versus-match 2026-12-31_04-30-09, 227.8 s: 0.76 s for 0.42).
        private bool InSlowMotion(long from, long to) =>
            _slowHost.Value.Concat(_slowGuest.Value).Any(s => s.From <= to && s.From + s.Ms >= from);

        private bool InALongFrame(long from, long to)
        {
            const double LongMs = 100;
            return _host.Feel("hitchMs").Concat(_guest.Feel("hitchMs")).Any(f => f.Num(1) >= LongMs && f.T >= from && f.T - f.Num(1) <= to);
        }

        // The host's broke in the hand as the blow came, the guest's flew until the word (DroppedShots.cs); an arrow of a sentry flies at the enemy as each screen shows it (SentryArrows.cs).
        private bool EndedElsewhereForACause(string kind, Pair one) => kind == "prj"
            && (Dropped().Exists(d => ReferenceEquals(d.Host, one.Host) || ReferenceEquals(d.Guest, one.Guest)) || AimsAtTheEnemyAsShownHere(one.Host, one.Guest));

        // The same end is written down at two moments. The host's ball broke in the hand at the blow, and the game takes what is left of it away a second later; the guest's, thrown a moment before the word, is
        // written down as gone when the mod takes it back (HasGoneOut of the mod's EndRecorder): a Vacuum Flame "for 1.1 s on the host and for 0.2 s on the guest" (clear-view-4p 2027-01-01_19-49-39, 60.9 s).
        // So the host's counts until the blow. Only for that pair, and only if the guest's really went with the word: one that fades there too, or that stays, is measured as it was.
        private long? BrokeInTheHand(string kind, Pair one)
        {
            const int WithTheWordMs = 35;
            return kind == "prj" && Dropped().Find(d => ReferenceEquals(d.Host, one.Host) && ReferenceEquals(d.Guest, one.Guest)) is { } dropped
                && one.GuestsEnd.T >= dropped.Back && one.GuestsEnd.T - dropped.Back <= WithTheWordMs ? dropped.Broke : (long?)null;
        }

        // An Ice Lance that comes to a wall stays in it for 0.35 s and only then bursts; one whose flight is over bursts where it is. Over just before a wall it met that in its last picture on one
        // screen only: "for 0.9 s on the host and for 0.5 s on the guest", and 5 s later the other way about (step-ways-3p at 120 pictures a second, 2027-01-02_06-02-57, 39.3 and 44.4 s). The spark of
        // that moment has its rule (OwnShots.cs), and this is the same lance: only with that spark, by all that rule asks, that long before its end and at the same place, and only if that time is the whole difference.
        private bool InTheWallAsItsFlightWasOver(string kind, Pair one)
        {
            const int InTheWallMs = 350, AFewPicturesMs = 50;
            const double AtIt = 1.5;
            if (kind != "prj" || one.Host.F[1] != "IceLance") return false;
            long hosts = one.HostsEnd.T - one.Host.T, guests = one.GuestsEnd.T - one.Guest.T;
            if (Math.Abs(Math.Abs(hosts - guests) - InTheWallMs) > AFewPicturesMs) return false;
            var (here, there, end) = hosts > guests ? (_host, _guest, one.HostsEnd) : (_guest, _host, one.GuestsEnd);
            long met = end.T - InTheWallMs;
            return Between(here.InOrder("cos"), met - AFewPicturesMs, met + AFewPicturesMs).Any(spark => Far(spark, 1, end, 0) <= AtIt && AtTheWallAsItsFlightWasOver(spark, here, there));
        }

        // The guest's own shot is ahead of the host's: it met a wizard here that had dashed on when the host's came by, and the host's flew on (memory-rounds 2026-12-31_14-47-09, 57.9 s: gone after
        // 0.4 s and 0.8, both with 0.35 s of fading). How often that may be PromisesNotKept judges.
        private bool MetHimHereOnly(Pair one)
        {
            const int SameBlowMs = 150;
            string own = "w" + _guest.Slot;
            if (one.Host.Kind is "min" or "warn" || one.Guest.F[0] != own || one.HostsEnd.T - one.Host.T <= one.GuestsEnd.T - one.Guest.T) return false;
            bool Its(Rec hit) => hit.F.Length > 2 && hit.F[2] == own;
            return Between(_guest.InOrder("hit"), one.Guest.T, one.GuestsEnd.T).Any(r => Its(r) && !Between(_host.InOrder("hit"), r.T - SameBlowMs, r.T + SameBlowMs).Any(h => Its(h) && h.Key == r.Key));
        }

        // The strike of a shot goes where the shot goes.
        private bool EndsWithItsShot(Pair one) =>
            new[] { (_host, one.Host, one.HostsEnd), (_guest, one.Guest, one.GuestsEnd) }.All(x => Between(x.Item1.InOrder("prj"), x.Item2.T - OneMomentMs, x.Item2.T + OneMomentMs)
                .Any(p => p.F[0] == x.Item2.F[0] && EndOf(x.Item1, p) is { } end && Math.Abs(end.T - x.Item3.T) <= OneMomentMs && Far(end, 0, x.Item3, 0) < 1));

        private bool HasAShot(Pair one) =>
            new[] { (_host, one.Host), (_guest, one.Guest) }.All(x => Between(x.Item1.InOrder("prj"), x.Item2.T - OneMomentMs, x.Item2.T + OneMomentMs).Any(p => p.F[0] == x.Item2.F[0]));

        // A whirl or a shield is where its wizard is, whose place "wiz" judges: an own wizard is ahead of the host's.
        private bool OnItsOwnWizard(Pair one)
        {
            if (one.Host.Kind == "min" || one.Host.F[0].Length != 2 || one.Host.F[0][0] != 'w') return false;
            string slot = one.Host.F[0][1..];
            return new[] { (_host, one.HostsEnd), (_guest, one.GuestsEnd) }.All(x =>
                Between(x.Item1.InOrder("wiz", slot), x.Item2.T - OneMomentMs, x.Item2.T + OneMomentMs).OrderBy(w => Math.Abs(w.T - x.Item2.T)).FirstOrDefault() is { } at
                && Math.Sqrt(Math.Pow(at.Num(0) - x.Item2.Num(0), 2) + Math.Pow(at.Num(1) - x.Item2.Num(1), 2)) <= OnItsWizard);
        }
    }
}
