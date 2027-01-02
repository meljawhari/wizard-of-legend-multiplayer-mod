using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // How far the pictures of wizards, enemies and helpers are, and how fast they go (kind "pic", one record for each picture once it is over,
    // see LookWatch.cs of the mod). Which picture it is, is judged in Facing.cs. A limit of 0 in the rules measures and does not judge.
    // Where the limits come from: PROGRESS, package PICLIMITS.
    internal sealed partial class Comparer
    {
        private const int ClipJoinMs = 40;        // a picture follows the one before it within this
        private const int StateToClipMs = 1000;   // a later picture is not the one that the state began with
        private const int SpeedOverMs = 200;      // the speed of a shorter one is that of a few frames
        private const int SameLongMs = 50;        // many do not go evenly (a mage holds its hand still until it throws), so only those shown equally long are compared
        private const int LengthOverMs = 100;     // how long a picture is, is told by those that were shown for so long
        private const int FrameWrittenMs = 100;   // the recorder writes the longest frame down so often
        private const int WalkAgainMs = 1000;     // the game begins a walk anew with each turn, and a turn back at once need not reach a guest. Not twice in this time
        private const int MoveRowMs = 1100;       // "move" comes once a second, and up to a long frame later
        // Of one screen. The other's may be a little shorter: 1.01 units on the host, 0.86 and 0.90 on the guests (playthrough-air 2026-12-28_09-57-31, 919.2 s).
        private const double GoesUnits = 1, GoesTooUnits = 0.8;
        private const int StoodWayAt = 8;         // of "move"
        private const int LongMs = 90;            // a frame in which something can pass unseen
        // The game's attacks whose WindupUpdate puts this one picture back to its beginning in each frame, whatever else is the case (iltool: all that call Play or
        // PlayDirectional there with a fixed name and 0). Those that choose between two pictures or go by the clock are not in it.
        private static readonly HashSet<string> HeldWhileWindingUp = new()
        {
            "AirBossPressureWave PBAoE", "EarthArcherPoisonBomb Throw", "EarthArcherVineWave GroundSlam", "EarthKnightReflectShield ChargeAlt", "EarthMageEarthWave Forehand",
            "FinalBossFireAttack Backhand", "FinalBossLightningAttack GroundSlam", "FireBossFlareFade Backhand", "FireBossVacuumExplosion Stomp", "FlameArcherFireBoomerang Backhand",
            "FlameArcherThrowFlame Throw", "FlameKnightCombustionWave SwordPlant", "FlameKnightFireWall Charge", "FlameKnightFlameShield ChargeAlt", "FlameRogueFireBlast Backhand",
            "FrostArcherIceTrap Throw", "FrostKnightIceField Charge", "FrostMageFrostBlast PBAoE", "IceBossBlizzard Point", "IceBossWaterBarrage Backhand",
            "ThunderArcherThunderAnchor Throw", "WindLancerWindFlurry AttackWindUp", "WindLancerWindLance AttackWindUp", "WindRogueWindShuriken Backhand"
        };

        // The mages' volleys (Mage.BaseSpreadShotState).
        private static readonly HashSet<string> Volleys = new()
        {
            "NeutralMageAttack", "FlameMageFireArc", "FlameMageIgnitionOrb", "FrostMageIceShard", "WindMageMultiShot", "SuperMageAttack", "SuperMageCircleAttack", "SuperMageQuickShot",
            "EarthMageShootRock"
        };

        // Attacks of enemies that put their picture neither to its half nor to its end as they strike (the same picture in OnEnter and ExecuteSkill; iltool). For LetGoAsItWasHit.
        private static readonly Dictionary<string, double> PutElsewhere = new Dictionary<string, double>
            { { "ThunderKnightThunderBoom Forehand", 0.8 }, { "EarthBossPoisonBomb Clap", 0.75 } };

        private static readonly Dictionary<string, double> ChargedAndPutOn = new Dictionary<string, double>
            { { "UseShockNova", 0.3 }, { "UseCoiledVine", 0.3 }, { "UseGraspingEarth", 0.3 }, { "UseFrostBlock", 0.35 } };

        // The six basic arcana whose swing can be held (NegMeleeState), and where each puts its picture as it is let go (animStartTime; iltool). One puts it to 0.
        private static readonly Dictionary<string, double> SwungAndPutOn = new Dictionary<string, double>
            { { "UseLightningFistBasic", 0.2 }, { "UseChaosScytheBasic", 0.2 }, { "UseAirStreakBasic", 0.15 }, { "FlameStrikeBasic", 0.12 }, { "UseIceChargeSwordBasic", 0.08 } };
        private const string SwungFromItsBeginning = "UseEarthAxeBasic";
        // Mortal Coil puts its picture back to 0.1 in each frame until its orbs strike, and then to 0.3 (Player.UseMortalCoil.Update; iltool). No other arcana holds a picture
        // elsewhere than at 0 and then goes on in the same one.
        private static readonly Dictionary<string, (double At, double PutTo)> HeldAndPutOn = new Dictionary<string, (double, double)> { { "UseMortalCoil", (0.1, 0.3) } };
        private const int StillMs = 20;           // a shorter one is a single drawing: how far it is, how fast it goes and that it begins again, nobody sees

        /// <summary>One picture, from its beginning to its end.</summary>
        private const int AFewPicturesMs = 60;

        private sealed class Shown
        {
            internal readonly Rec R;
            internal readonly string Clip;        // without its side
            internal long Began;
            internal bool Again;                  // the same picture, from the start again
            internal string State = "";           // that it began in
            internal long AfterState = -1;        // ms after that state began, -1 = not known
            internal bool Follows;                // the picture before it was there until it began
            internal bool IsFirst;                // no picture of this body before it was seen
            internal string Next = "", In = "";   // the picture after it, if the body was in one state all through, and that state

            internal Shown(Rec r)
            {
                R = r;
                Clip = WithoutSide(r.F[0]);
                Began = r.T - (long)r.Num(4);
            }

            internal double From => R.Num(1);
            // Before the first look at it the picture had already gone through: the loading screen came up, and the recorder looked anew after it
            // (playthrough-air 2026-12-28_08-49-00, 87.6 s: ghouls that had stood there for 100 rounds). How it began is not known.
            internal bool WasThereAlready => !Follows && From > 1;
            internal double GameMs => R.Num(3);
            internal double WholeMs => R.F.Length > 6 ? R.Num(6) : 0; // 0 = not known
            internal double Rounds => R.Num(2) - R.Num(1);
            internal double PerSec => Rounds / GameMs * 1000;
        }

        /// <summary>What the pictures of some bodies differed by.</summary>
        internal sealed class ClipTimes
        {
            internal int Pairs, AgainOnGuest, AgainOnHost, OnlyGuest, OnlyHost;
            internal readonly List<double> LateMs = new(), StartMs = new(), SpeedPct = new();
            internal int Sided;                                             // of pictures with a side
            internal readonly List<double> OtherSideMs = new(), TurnMs = new(); // whole ones to another side; walking or standing, beyond "turnMs"
            internal readonly List<double> PartMs = new();                  // the same side for the most part, and mirrored for so much longer than the host's

            private static string Spread(List<double> all, string format)
            {
                if (all.Count == 0) return "-";
                var sorted = all.OrderBy(x => x).ToList();
                string At(double part) => sorted[(int)Math.Min(sorted.Count - 1, part * sorted.Count)].ToString(format, System.Globalization.CultureInfo.InvariantCulture);
                return $"{At(0.5)} / {At(0.95)} / {At(0.99)} / {At(1)}";
            }

            public override string ToString() =>
                $"{Pairs} on both; begun after its state, apart by {Spread(LateMs, "0")} ms (half / 95 % / 99 % / most); start apart by {Spread(StartMs, "0")} ms; "
                + $"speed apart by {Spread(SpeedPct, "0")} %; begun again only on the guest {AgainOnGuest}, only on the host {AgainOnHost}"
                + $"; {Sided} with a side, {OtherSideMs.Count} to another one than on the host, {TurnMs.Count} turned too late or not, for {Spread(TurnMs, "0")} ms more than allowed, {PartMs.Count} to another side for a part, for {Spread(PartMs, "0")} ms"
                + (OnlyGuest + OnlyHost > 0 ? $"; helper's picture only on the guest {OnlyGuest}, only on the host {OnlyHost}" : "");
        }

        internal readonly SortedDictionary<string, ClipTimes> Clips = new(StringComparer.Ordinal);

        private void ClipTimesOf(Rule rule)
        {
            const double WrittenTo = 0.01;
            // Ms of the game's time for the whole of a picture, by body and picture: the fastest that was seen.
            var lengths = new Dictionary<(string, string), double>();
            foreach (var r in _host.Of("pic").Concat(_guest.Of("pic")))
            {
                var p = new Shown(r);
                // A lancer's dash is set back to its beginning in each frame, on every screen, and its only drawing lasts 17 ms. So its speed was 0, or 20 rounds
                // a second, by the frames (playthrough-earth 2026-12-28_10-19-24, 802.0 s). Newer recordings say how long a picture is.
                if (p.WholeMs is > 0 and <= StillMs) lengths[Body(p)] = p.WholeMs;
                if (p.GameMs < LengthOverMs || p.Rounds < 0.01) continue;
                double ms = p.GameMs / p.Rounds;
                if (!lengths.TryGetValue(Body(p), out double known) || ms < known) lengths[Body(p)] = ms;
            }
            foreach (var body in Groups("pic"))
            {
                bool own = body.Key == "w" + _guest.Slot;
                var host = Plays(_host, body.Host);
                var guest = Plays(_guest, body.Guest);
                PutPartsTogether(body.Key, host, _host, guest, _guest, rule.WithinMs);
                PutPartsTogether(body.Key, guest, _guest, host, _host, rule.WithinMs);
                TellAnotherPace(body.Key, host, guest.FindAll(g => Judged(g)), rule.WithinMs);
                string whose = own ? "own wizard" : body.Key[0] == 'w' ? "other wizards" : body.Key[0] == 'e' ? "enemies" : "helpers";
                if (!Clips.TryGetValue(whose, out var sum)) Clips[whose] = sum = new ClipTimes();
                var hsOf = host.ToLookup(p => p.Clip).ToDictionary(p => p.Key, p => p.ToList());
                var gsOf = guest.ToLookup(p => p.Clip).ToDictionary(p => p.Key, p => p.ToList());
                foreach (string clip in host.Concat(guest).Select(p => p.Clip).Distinct().ToList())
                {
                    var hs = new List<Shown>(hsOf.GetValueOrDefault(clip) ?? new());
                    var gs = new List<Shown>(gsOf.GetValueOrDefault(clip) ?? new());
                    var turnedOnHost = hs.FindAll(h => TurnedAsItsComboBegan(body.Key, h, hs, gs, true));
                    var turnedOnGuest = gs.FindAll(g => TurnedAsItsComboBegan(body.Key, g, gs, hs, false));
                    hs.RemoveAll(h => By(h.R, turnedOnHost.Contains(h), "TurnedAsItsComboBegan"));
                    gs.RemoveAll(g => By(g.R, turnedOnGuest.Contains(g), "TurnedAsItsComboBegan"));
                    List<Shown> fellOnHost = LandedFromAShortFall(body.Key, hs, _host, gs, _guest, rule.WithinMs), fellOnGuest = LandedFromAShortFall(body.Key, gs, _guest, hs, _host, rule.WithinMs);
                    hs.RemoveAll(h => By(h.R, fellOnHost.Contains(h), "LandedFromAShortFall"));
                    gs.RemoveAll(g => By(g.R, fellOnGuest.Contains(g), "LandedFromAShortFall"));
                    List<Shown> backOnHost = hs.FindAll(h => SetBackALittle(h, hs, gs, _host, _guest)), backOnGuest = gs.FindAll(g => SetBackALittle(g, gs, hs, _guest, _host));
                    hs.RemoveAll(h => By(h.R, backOnHost.Contains(h), "SetBackALittle"));
                    gs.RemoveAll(g => By(g.R, backOnGuest.Contains(g), "SetBackALittle"));
                    WithoutGlimpses(hs, gs, _guest, rule.WithinMs);
                    WithoutGlimpses(gs, hs, _host, rule.WithinMs);
                    List<Shown> hostOnce = hs.FindAll(h => DrawnOnceBeforeItsRestart(h, hs)), guestOnce = gs.FindAll(g => DrawnOnceBeforeItsRestart(g, gs));
                    var onceOnHost = hostOnce.FindAll(h => !gs.Exists(g => (guestOnce.Contains(g) || RestartAlike(h, hs, g, gs)) && Math.Abs(g.Began - h.Began) <= rule.WithinMs));
                    var onceOnGuest = guestOnce.FindAll(g => !hs.Exists(h => (hostOnce.Contains(h) || RestartAlike(h, hs, g, gs)) && Math.Abs(g.Began - h.Began) <= rule.WithinMs));
                    hs.RemoveAll(h => By(h.R, onceOnHost.Contains(h), "DrawnOnceBeforeItsRestart"));
                    gs.RemoveAll(g => By(g.R, onceOnGuest.Contains(g), "DrawnOnceBeforeItsRestart"));
                    Shown? hostRuns = StillRuns(_host, host, clip, gs, rule.WithinMs), guestRuns = StillRuns(_guest, guest, clip, hs, rule.WithinMs);
                    var pairs = Pairing.InOrder(And(hs, hostRuns), And(gs, guestRuns), p => p.Began, rule.WithinMs);
                    var withoutRecord = pairs.FindAll(p => p.Host == hostRuns || p.Guest == guestRuns);
                    pairs.RemoveAll(p => p.Host == hostRuns || p.Guest == guestRuns);
                    foreach (var (h, g) in pairs)
                        if (Judged(g) && !By(g.R, BegunByAWordOfTheFlicker(body.Key, h, g, gs, rule.WithinMs), "BegunByAWordOfTheFlicker")) Pair(body.Key, own, h, g);
                    Sides(rule, body.Key, own, clip, hs, gs, pairs, Judged, sum);
                    var paired = new HashSet<Shown>(pairs.Concat(withoutRecord).SelectMany(p => new[] { p.Host, p.Guest }));
                    var guestAlone = gs.FindAll(p => !paired.Contains(p));
                    var hostAlone = hs.FindAll(p => !paired.Contains(p));
                    foreach (var g in guestAlone) Alone(g, hs, guestAlone, IsLoneGlimpse(g, gs), true);
                    foreach (var h in hostAlone) Alone(h, gs, hostAlone, IsLoneGlimpse(h, hs), false);
                }

                void Pair(string key, bool isOwn, Shown h, Shown g)
                {
                    const int LongEndMs = 50; // three frames
                    sum.Pairs++;
                    // A bird hops or stands when each screen rolls it (Dove, in Comparer.cs), so its picture begins at any moment. How fast it goes, where the
                    // bird is and when it flies off are judged.
                    bool rolled = key[0] == 'e' && g.Clip is "Hop" or "Idle" && PrefabOf(key.Substring(1), g.Began) == "Dove";
                    if (h.AfterState >= 0 && g.AfterState >= 0 && h.State == g.State)
                    {
                        long apart = Math.Abs(h.AfterState - g.AfterState);
                        if (!rolled) sum.LateMs.Add(apart);
                        if (rule.BeginMs > 0 && apart > rule.BeginMs + LongFrames(h, g) && !By(g.R, rolled, "RolledByABird")
                            && !By(g.R, key[0] == 'e' && BehindTheLoadingScreen(g.Began, g.Began), "BehindTheLoadingScreen")
                            && !By(g.R, GotUpAsSoon(key, h, g, rule.BeginMs))
                            && !By(g.R, AsLongAfterItWasMade(key, h, g, rule.BeginMs)))
                            Report("pic", g.Began, $"{Whose(key, g.Began)}: the picture {g.Clip} began {g.AfterState} ms after {g.State} did on the guest, {h.AfterState} ms on the host (limit {rule.BeginMs})");
                    }
                    // An enemy's attack goes from one picture to the next as it strikes: a laser orb charged for 0.73 s on guests and for 0.99 s on the host, and
                    // no blow of it was too far off to be another's (last-boss-3 2026-12-28_03-39-25, 53.5 s).
                    if (rule.LastsMs > 0 && key[0] == 'e' && g.Next != "" && g.Next == h.Next && g.In == h.In && Math.Abs(h.GameMs - g.GameMs) > rule.LastsMs
                        && !By(g.R, SetBackByTheTwister(key, h, g), "SetBackByTheTwister") && !By(g.R, StoodInALongFrame(h, g), "StoodInALongFrame")
                        && !By(g.R, SetToItsEndByTheDragonLine(key, h, g), "SetToItsEndByTheDragonLine")
                        && !By(g.R, DashesApartByTheTest(key, h, g), "DashesApartByTheTest")
                        && !By(g.R, WoundUpSlower(key, h, g, rule.LastsMs)))
                        Report("pic", g.Began, $"{Whose(key, g.Began)}: in {g.In} the picture {g.Clip} lasted {g.GameMs:0} ms before {g.Next} on the guest, {h.GameMs:0} ms on the host (limit {rule.LastsMs} apart)");
                    if (LengthOf(g) is double length && length > StillMs)
                    {
                        double start = Math.Abs(h.From - g.From) * length;
                        bool wasThere = h.WasThereAlready && g.WasThereAlready, strikes = StrikesOutOfItsWindUp(key, h) || StrikesOutOfItsWindUp(key, g) || StrikesOutOfItsWindUp(key, g, SkippedByALongFrame(g)) || StrikesOutOfItsWindUp(key, h, SkippedByTheHost(h, length));
                        if (!rolled && !wasThere && !strikes) sum.StartMs.Add(start);
                        // The kick with which a wizard dies is there for a picture or two before it lies (moments-1 2026-12-30_20-57-11, 60.9 s: 12 ms on the host, 52 on the guest).
                        bool kick = g.Clip.StartsWith("Kick", StringComparison.Ordinal) && StateThen(_host, h) == "Dead" && StateThen(_guest, g) == "Dead" && Math.Max(h.GameMs, g.GameMs) <= AFewPicturesMs;
                        if (rule.StartMs > 0 && start > rule.StartMs && !By(g.R, kick, "KickOfTheDying") && !By(g.R, PairedWithItsSecondPart(key, h, g, host, guest), "PairedWithItsSecondPart") && !By(g.R, RaisedInALongFrame(key, h, g), "RaisedInALongFrame") && !By(g.R, BothSetBackByTheTwister(key, h, g), "BothSetBackByTheTwister") && !By(g.R, TremorCameAsSoon(key, h, g)) && !By(g.R, StruckInItsFirstDrawings(key, h, g)) && !By(g.R, BeganOutOfSight(key, h, g, length)) && !By(g.R, WasUnderWayWhenFirstSeen(key, h, g, length)) && !By(g.R, rolled, "RolledByABird") && !By(g.R, wasThere, "WasThereAlready") && !By(g.R, HeldBeforeItWasPutOn(h, g, length)) && !By(g.R, PutOnInTheLongFrameItWasHeldIn(h, g)) && !By(g.R, HeldForLessAfterALongFrame(h, g)) && !By(g.R, PutOnAsItWasLetGo(h, g)) && !By(g.R, PutToItsEndByTheTremor(h, g), "PutToItsEndByTheTremor") && !By(g.R, PutOnByItsStrokes(h, g), "PutOnByItsStrokes") && !By(g.R, KilledAsItsBallFlew(h, g), "KilledAsItsBallFlew") && !By(g.R, PutOnByTheScythe(body.Key, h, g) && EndsAlike(h, g), "PutOnByTheScythe") && !By(g.R, StateCutAsItBegan(g), "StateCutAsItBegan") && !By(g.R, strikes, "StrikesOutOfItsWindUp") && !By(g.R, SetOnByFireCombo(key, h, g)) && !By(g.R, FirstSeenAfterALongFrame(h, g, start - WrittenTo * length)) && !By(g.R, FlowedOnInALongFrame(key, h, g, length)) && !By(g.R, HeldWhereItWas(h, g, length)) && !By(g.R, NextToItsOwn(h, g, length)) && !By(g.R, StruckAsItsKickBegan(h, g)) && !By(g.R, HeldFromItsFirstUpdate(h, g)) && !By(g.R, SecondSwingOfAFrame(h, g, length), "SecondSwingOfAFrame") && !By(g.R, PutBackInsideALongFrame(h, g, host, guest), "PutBackInsideALongFrame") && !By(g.R, TurnedRound(h, g, length)) && !By(g.R, SeenForOneDrawing(h, g), "SeenForOneDrawing") && !By(g.R, SeenFromItsStartInALongerWindUp(key, h, g), "SeenFromItsStartInALongerWindUp") && !By(g.R, PutOnSoonAfter(h, g), "PutOnSoonAfter") && !By(g.R, HitAsAChargedOneWasPutOn(h, g), "HitAsAChargedOneWasPutOn") && !By(g.R, HeldAsLong(h, g, SameLongMs), "HeldAsLong"))
                            Report("pic", g.Began, FormattableString.Invariant($"{Whose(key, g.Began)}: the picture {g.Clip} began at {g.From:0.00} of its length on the guest, at {h.From:0.00} on the host, {start:0} ms apart (limit {rule.StartMs})"));
                    }
                    if (LengthOf(g) <= StillMs) return;
                    if (h.GameMs < SpeedOverMs || g.GameMs < SpeedOverMs || Math.Abs(h.GameMs - g.GameMs) > SameLongMs) return;
                    double fast = PerSecUntilItsHealthWasGone(h, _host), here = PerSecUntilItsHealthWasGone(g, _guest);
                    double most = Math.Max(Math.Abs(fast), Math.Abs(here));
                    // The first frame of a picture can count for its time and not yet move it.
                    double frame = Math.Max(_host.LongestFrame(h.Began, h.Began + 1), _guest.LongestFrame(g.Began, g.Began + 1));
                    // One that ended in a long frame was seen last before it, and what it did meanwhile is not in its number: the ice boss's hands stand until just
                    // before the end and then go fast (ground-aims 2026-12-28_08-10-22, 81.8 s: a frame of 101 ms on the host, 0.54 instead of 0.90).
                    double lost = Math.Abs(fast) < Math.Abs(here) ? _host.LongestFrame(h.R.T - 1, h.R.T) : _guest.LongestFrame(g.R.T - 1, g.R.T);
                    double Percent(double frame) => most < 0.001 ? 0 : Math.Max(0, Math.Abs(fast - here) / most - frame / Math.Min(h.GameMs, g.GameMs)) * 100;
                    double percent = Percent(frame);
                    if (By(g.R, lost >= LongEndMs && lost > frame && rule.SpeedPercent > 0 && percent > rule.SpeedPercent && Percent(lost) <= rule.SpeedPercent, "EndedInALongFrame")) percent = Percent(lost);
                    sum.SpeedPct.Add(percent);
                    if (rule.SpeedPercent > 0 && percent > rule.SpeedPercent && !By(g.R, JustBeganToGo(h, g), "JustBeganToGo") && !By(g.R, LookedAtItsSpeedApart(key, h, g), "LookedAtItsSpeedApart") && !By(g.R, TheHostsStoodAsItTurned(key, h, g), "TheHostsStoodAsItTurned") && !By(g.R, HeldAsLong(h, g, StillMs), "HeldAsLong") && !By(g.R, HeldFromItsFirstUpdate(h, g)) && !By(g.R, LetGoAFrameApart(h, g), "LetGoAFrameApart") && !By(g.R, LetGoInTheNapOfTheTest(h, g), "LetGoInTheNapOfTheTest") && !By(g.R, HitAsItStruck(h, g), "HitAsItStruck") && !By(g.R, StruckAgainUnseen(key, h, g), "StruckAgainUnseen") && !By(g.R, PutToItsEndByTheTremor(h, g), "PutToItsEndByTheTremor") && !By(g.R, PutOnByItsStrokes(h, g), "PutOnByItsStrokes") && !By(g.R, PutOnByTheScythe(body.Key, h, g) && EndsAlike(h, g), "PutOnByTheScythe") && !By(g.R, LandedAsItWasHit(h, g), "LandedAsItWasHit") && !By(g.R, LetGoAsItWasHit(h, g), "LetGoAsItWasHit") && !By(g.R, HeldSwingHitAsItWasLetGo(key, h, g)) && !By(g.R, SwingLetGoInALongFrame(key, h, g)) && !By(g.R, VolleyHeldInALongFrame(key, h, g)) && !By(g.R, VolleyHeldUntilItsDeathWasKnown(key, h, g)) && !By(g.R, TremorCameAsSoon(key, h, g)) && !By(g.R, SlowedByTheTest(key, g, here < fast)) && !By(g.R, CastSlowedByTheTest(key, h, g, here < fast)))
                        Report("pic", g.Began, FormattableString.Invariant($"{Whose(key, g.Began)}: the picture {g.Clip} went {here:0.00} times through in a second on the guest, {fast:0.00} on the host (limit {rule.SpeedPercent} % apart)"));
                }

                // Out of sight no picture is looked at ("-" in "ene"). A pinata walked off out of sight, and each screen first saw it as its own camera came by: the host
                // 153 ms after that, 150 ms into its walk, the guest after 16 ms at its beginning (floor-places 2026-12-28_19-35-42, 123.3 s). Only if the
                // picture was as far on as the state was old, on both screens.
                bool BeganOutOfSight(string key, Shown h, Shown g, double length)
                {
                    return key[0] == 'e' && h.State == g.State && Fits(h, _host) && Fits(g, _guest);
                    bool Fits(Shown p, Recording game) => p.AfterState >= 0 && Math.Abs(p.From * length - p.AfterState) <= rule.StartMs
                        && game.InOrder("ene", key[1..]).LastOrDefault(e => e.T < p.Began) is Rec last && last.F.Length > 5 && last.F[5] == "-";
                }

                // The recorder follows a minion of a wizard from when it has its id. By then it stands there for some frames, and how many is another number on each screen: 0.17 on the host
                // and 0.00 on the guest, whose copy had begun anew with the host's first state (helpers-2 2026-12-30_07-24-00, 87.6 s). What counts is when it began, reckoned back
                // from how far it was. Of 4894 such first pictures in the recordings of 29 and 30 December 98 in 100 began within 158 ms of the host's, half within 40.
                bool WasUnderWayWhenFirstSeen(string key, Shown h, Shown g, double length)
                {
                    const int LateMs = 150;
                    double Start(Shown one) => one.Began - one.From * length;
                    return key[0] == 'h' && g.Clip == "Idle" && (h.IsFirst && h.From > 0 || g.IsFirst && g.From > 0) && Math.Abs(Start(h) - Start(g)) <= LateMs;
                }

                // A frost mage holds its hand still at the first drawing and lets go. Killed in that moment, it had gone on for one frame on the guests and not
                // on the host (playthrough-loop 2026-12-28_10-42-21, 1855.2 s: 0.03 and 0.00 of the picture in 0.58 s).
                // A frame is a larger part of a shorter picture: 0.04 of a thunder knight's 417 ms (rooms-lightning-1 2026-12-28_22-13-38, 139.1 s).
                // Neither need have stood quite still: a big ghoul's stroke is put back to its half by the game until its wind-up is over, and showed 0.02 of itself on the host and 0.03 on the
                // guest in a quarter of a second. On the host its health was gone 11 ms before the end, which were taken off, and that made 0.00 and 0.12 times a second
                // (rooms-fire-2 2026-12-31_17-38-09, 140.7 s). Whatever went no further than a frame on both screens was held on both.
                bool JustBeganToGo(Shown h, Shown g)
                {
                    const double AFrame = 0.03, AFrameMs = 17, Rounded = 0.005; // a frame at 60 pictures a second
                    double part = g.WholeMs > 0 && h.WholeMs == g.WholeMs ? Math.Max(AFrame, AFrameMs / g.WholeMs) : AFrame;
                    return body.Key[0] == 'e' && Math.Max(Math.Abs(h.Rounds), Math.Abs(g.Rounds)) <= part + Rounded;
                }

                // The frost spirit of a room puts its picture back to the beginning in each frame until its charge is over (FrostZoneAttackState). Killed just after that, it
                // had gone on for one frame on the host and for two on the guest (rooms-ice-1 2026-12-28_14-13-52, 75.3 s: 16 and 33 ms of 183, after 0.7 s on both).
                // How long it was held is what the game counts, and that must be the same; by how much the end was apart comes on top (15-10-31, 82.7 s: one
                // frame and three, held for 697 and 680 ms). The game counts from the beginning of the attack, and the picture can begin a frame after that on one
                // screen (16-06-07, 77.4 s: let go 638 and 621 ms after it, killed four and seven frames later). Once let go the picture goes at its own pace,
                // so how much of it was seen says when it was let go, however long ago that was.
                // Many attacks of enemies hold their picture like that while they wind up (HeldWhileWindingUp): a fire boss killed 65 and 115 ms after it let go
                // (playthrough-rush 2026-12-29_01-56-21, 247.7 s: held for 267 and 250 ms).
                bool LetGoAFrameApart(Shown h, Shown g)
                {
                    double there = h.Rounds * h.WholeMs, here = g.Rounds * g.WholeMs;
                    bool isWizard = body.Key[0] == 'w';
                    Rec? AttackOf(Recording game, Shown one) => game.InOrder(isWizard ? "wst" : "est", body.Key[1..]).FindLast(s => s.T <= one.Began);
                    Rec? theirs = AttackOf(_host, h), ours = AttackOf(_guest, g);
                    if (theirs == null || ours == null || theirs.F[0] != ours.F[0]) return false;
                    double LetGo(Shown one, Rec attack, double went) => one.Began - attack.T + one.GameMs - went;
                    // A wizard holds its hands up in a beam, and a blow ended that a frame and three after they went on (moments-3 2026-12-28_23-26-28, 76.1 s:
                    // 0.63 and 0.70 of the picture, held for 996 and 994 ms).
                    if (isWizard && !(h.From > 0 && h.From == g.From)) return false;
                    return (isWizard || h.From == 0 && g.From == 0) && h.WholeMs > 0 && h.WholeMs == g.WholeMs && there >= 0 && here >= 0
                        && Math.Max(there, here) <= h.WholeMs
                        && Math.Abs(LetGo(h, theirs, there) - LetGo(g, ours, here)) <= StillMs && (isWizard || body.Key[0] == 'e'
                            && (g.Clip == "Charge" && PrefabOf(body.Key[1..], g.Began) == "FrostZoneEnemy" || HeldWhileWindingUp.Contains($"{ours.F[0]} {g.Clip}")));
                }

                // The same, and the test let the guest's game stand still across the moment in which its picture is let go (FrostZoneEnemy-ice-doomed-stood, attack-meets-1
                // 2026-12-30_23-38-59, 44.2 s: 0.94 of the picture in one frame of 171 ms, and the spirit was dead in the next; the host's was killed before it let go).
                // Somewhere in that frame it was let go, so the host's may lie anywhere in it. Only if the picture ended with the nap.
                bool LetGoInTheNapOfTheTest(Shown h, Shown g)
                {
                    if (body.Key[0] != 'e' || g.Clip != "Charge" || PrefabOf(body.Key[1..], g.Began) != "FrostZoneEnemy" || h.From != 0 || g.From != 0 || h.Rounds < 0 || g.Rounds < 0 || Math.Max(h.Rounds, g.Rounds) > 1) return false;
                    if (_guest.InOrder("apart", "nap").FindLast(n => n.F[0] == _guest.Slot && n.T > g.Began && n.T < g.R.T) is not { } nap || Math.Abs(g.R.T - nap.T - nap.Num(1)) > 2 * StillMs) return false;
                    Rec? theirs = _host.InOrder("est", body.Key[1..]).FindLast(s => s.T <= h.Began), ours = _guest.InOrder("est", body.Key[1..]).FindLast(s => s.T <= g.Began);
                    if (theirs == null || ours == null || theirs.F[0] != ours.F[0]) return false;
                    double there = h.Began - theirs.T + h.GameMs - h.Rounds * h.WholeMs, here = g.Began - ours.T + g.GameMs - g.Rounds * g.WholeMs;
                    return there >= here - StillMs && there <= here + nap.Num(1) + StillMs;
                }

                // Each end is written to the hundredth, so of a picture of a second two ends 50 ms apart can be written 60 ms apart (playthrough-loop 2026-12-28_13-56-09,
                // 1614.4 s: 1.13 and 1.18).
                bool EndsAlike(Shown h, Shown g) => (Math.Abs(h.R.Num(2) - g.R.Num(2)) - 0.01) * h.WholeMs <= SameLongMs;

                // An earth lancer puts its picture back to the beginning in each frame until its tremor comes, and then to its end
                // (EarthLancerTremorLanceState). Which of the two the recorder takes for its beginning goes by the frames. It must last as long and end at the same place
                // (playthrough-loop 2026-12-28_10-42-21, 1108.3 and 1124.6 s, one guest each). It had run for one frame between two attacks on the host, and the rule did
                // not see which state the picture was of (enemies-earth 2026-12-29_19-51-50, 58.4 s, and 19-55-09, 49.4 s).
                bool PutToItsEndByTheTremor(Shown h, Shown g) => g.Clip == "Point" && SameStateThen(h, g) && StateThen(_guest, g) == "EarthLancerTremorLance"
                    && Math.Min(h.From, g.From) == 0 && Math.Max(h.From, g.From) == 1 && Math.Abs(h.GameMs - g.GameMs) <= SameLongMs
                    && EndsAlike(h, g);

                // A swing of Lightning Fist whose button stays down holds its picture at 0 and puts it to 0.20 as it is let go. The recorder takes that for the beginning if it had
                // stood for no longer than 50 ms (PictureStart), and a hold of about that long lies on this side or on that by a frame: 65 ms of the game's time here and 82 on the
                // host (moments-random 2026-12-29_11-49-32, 249.2 s). Both must have stood still first, about as long, which the time that is left over tells, and end alike.
                // The game does that with each swing that can be held (NegMeleeState.HandleHoldButton), also where the held picture is another one than the swing's: Air Streak
                // went from Forehand into PBAoE (soak-coop-3p 2026-12-29_22-02-08, 1415.7 s: 0.15 and 0.00).
                bool HeldBeforeItWasPutOn(Shown h, Shown g, double length)
                {
                    const double LeastMs = 30;
                    if (body.Key[0] != 'w' || h.Again != g.Again) return false;
                    string? Swing(Recording game, Shown one) => game.InOrder("wst", body.Key[1..]).LastOrDefault(r => r.T <= one.Began)?.F[0];
                    if (Swing(_host, h) is not string swing || swing != Swing(_guest, g) || !SwungAndPutOn.TryGetValue(swing, out double putTo)) return false;
                    double Held(Shown one) => one.GameMs - (one.R.Num(2) - putTo) * length;
                    return Math.Min(h.From, g.From) == 0 && Math.Max(h.From, g.From) == putTo
                        && Held(h) >= LeastMs && Held(g) >= LeastMs && Math.Abs(h.GameMs - g.GameMs) <= SameLongMs && EndsAlike(h, g);
                }

                // The recorder takes a jump in the first two frames of a picture for its beginning (PictureStart). Mortal Coil's was held for 117 ms on the guest, seven frames, and for 126 on
                // the host, two frames, for one of them lasted 108.5 ms: "0.10 and 0.30" (swing-turn-versus 2026-12-30_07-57-40, 122.1 s, the only one of 1288 in 499 recordings). Held
                // about as long and ending alike, and the whole hold on the screen that seems ahead was that long frame and the one in which the picture came.
                bool PutOnInTheLongFrameItWasHeldIn(Shown h, Shown g)
                {
                    if (body.Key[0] != 'w' || StateThen(_guest, g) is not string cast || StateThen(_host, h) != cast || !HeldAndPutOn.TryGetValue(cast, out var hold) || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    var (ahead, other, game) = h.From > g.From ? (h, g, _host) : (g, h, _guest);
                    if (ahead.From != hold.PutTo || other.From != hold.At) return false;
                    double Held(Shown one) => one.GameMs - (one.R.Num(2) - hold.PutTo) * one.WholeMs;
                    return Math.Abs(Held(h) - Held(g)) <= SameLongMs && EndsAlike(h, g) && game.Hitches(ahead.Began, ahead.Began + StillMs).Any(r =>
                        r.T - r.Num(1) >= ahead.Began - StillMs && r.Num(1) <= Held(ahead) + StillMs && r.Num(1) >= Held(ahead) - StillMs);
                }

                // The long frame can also come between the cast and the picture: a frame of 59 ms began with the cast on the guest's own screen, so the picture was first drawn at its end and was held for
                // 67 ms instead of 117, and the coil struck as long after the cast as on the host (spells-chaos 2027-01-01_11-02-53, 57.3 s). That frame, from the cast to the picture, must have taken
                // what is missing of the hold.
                bool HeldForLessAfterALongFrame(Shown h, Shown g)
                {
                    if (body.Key[0] != 'w' || h.WholeMs <= 0 || h.WholeMs != g.WholeMs || !EndsAlike(h, g)) return false;
                    Rec? CastOf(Recording game, Shown one) => game.InOrder("wst", body.Key[1..]).FindLast(r => r.T <= one.Began);
                    if (CastOf(_host, h) is not { } there || CastOf(_guest, g) is not { } here || there.F[0] != here.F[0] || !HeldAndPutOn.TryGetValue(here.F[0], out var hold)) return false;
                    var (ahead, other, game, cast, otherCast) = h.From > g.From ? (h, g, _host, there, here) : (g, h, _guest, here, there);
                    if (ahead.From != hold.PutTo || other.From != hold.At) return false;
                    double Since(Shown one) => (one.R.Num(2) - hold.PutTo) * one.WholeMs;
                    double missing = other.GameMs - Since(other) - (ahead.GameMs - Since(ahead)), rounded = 0.01 * ahead.WholeMs;
                    return Math.Abs(ahead.R.T - Since(ahead) - cast.T - (other.R.T - Since(other) - otherCast.T)) <= SameLongMs
                        && game.Hitches(ahead.Began - StillMs, cast.T + StillMs).Any(r => Math.Abs(r.T - ahead.Began) <= StillMs && r.T - r.Num(1) >= cast.T - StillMs && missing <= r.Num(1) + rounded);
                }

                // The same for the four that are charged: one let go early held its picture for 90 ms on its player's screen and for a frame or two more on the others, and only the
                // first counts as a new picture there (moments-random 2026-12-29_13-27-49, 86.2 s, Shock Nova: 0.30 and 0.00). Held about as long since the cast, and ending alike.
                // The cast puts the picture back to 0 after its first drawing. A game with 120 pictures a second had gone for 8 ms by then, and the recorder takes a picture
                // that is set back by less than 0.02 of its length, 10 ms here, for one that goes on (LookWatch.Back): one picture from the cast on there, two on the host (clear-view-versus-4p+fps120
                // 2027-01-02_02-21-00, 50.2 s: let go 118 ms after the cast and 82). So it began again, or with the cast itself.
                bool PutOnAsItWasLetGo(Shown h, Shown g)
                {
                    if (body.Key[0] != 'w' || Math.Min(h.From, g.From) != 0 || h.WholeMs <= 0 || h.WholeMs != g.WholeMs || !EndsAlike(h, g)) return false;
                    Rec? CastOf(Recording game, Shown one) => game.InOrder("wst", body.Key[1..]).FindLast(r => r.T <= one.Began);
                    if (CastOf(_host, h) is not { } there || CastOf(_guest, g) is not { } here || there.F[0] != here.F[0]) return false;
                    bool FromTheCastOn(Shown one, Rec cast) => one.Again || one.Began - cast.T <= StillMs;
                    if (!FromTheCastOn(h, there) || !FromTheCastOn(g, here)) return false;
                    if (!ChargedAndPutOn.TryGetValue(here.F[0], out double puts) || Math.Max(h.From, g.From) != puts || h.R.Num(2) < puts || g.R.Num(2) < puts) return false;
                    double Held(Shown one, Rec cast) => one.R.T - (one.R.Num(2) - puts) * one.WholeMs - cast.T;
                    double apart = Held(h, there) - Held(g, here);
                    // The cast can have waited for the end of a long frame on the one that held it for less, while the button was down already: that much of the hold is missing there
                    // (moments-random 2026-12-30_06-54-01, 82.8 s: a frame of 95 ms on the host, held for 67 ms and 118).
                    const int NextFrameMs = 34;
                    var (game, cast) = apart < 0 ? (_host, there) : (_guest, here);
                    double waited = game.Feel("hitchMs").FindAll(r => r.T <= cast.T && cast.T - r.T <= NextFrameMs).Select(r => r.Num(1)).DefaultIfEmpty(0).Max();
                    return Math.Abs(apart) <= SameLongMs + waited;
                }

                // The flame spirit of a room holds its picture and puts it to the half at each stroke. Which of the two the recorder takes for the beginning goes by the frames
                // here too. It must last about as long, as the last one ends with the attack, and end at the same place (playthrough-loop 2026-12-28_11-33-22, 1736.9 to 1737.9 s).
                bool PutOnByItsStrokes(Shown h, Shown g) => g.Clip.StartsWith("Attack", StringComparison.Ordinal) && body.Key[0] == 'e'
                    && Math.Min(h.From, g.From) == 0 && Math.Max(h.From, g.From) == 0.5
                    // The stroke before it can have ended in a long frame, and this one is shorter by it (playthrough 2026-12-28_12-19-09, 672.9 s: 107 ms).
                    && Math.Abs(h.GameMs - g.GameMs) <= SameLongMs + Math.Max(StillMs, Math.Max(_host.LongestFrame(h.Began - SameLongMs, h.Began), _guest.LongestFrame(g.Began - SameLongMs, g.Began)))
                    && EndsAlike(h, g) && PrefabOf(body.Key[1..], g.Began) == "FlameZoneEnemy";

                // Between two balls it holds the picture for about five frames only, so the recorder takes the half for the beginning once the next ball flies (PictureStart). Killed in the
                // very frame of that ball the picture was still at 0 on one guest, and had gone on for a frame on the host (enemies-flame 2027-01-01_21-56-13, 85.2 s: 0.00 to 0.00 after
                // 66 ms, 0.50 to 0.53 after 83). Held equally long, over with the attack on both screens, and both have thrown the ball just then: one that it did not throw stays red here.
                bool KilledAsItsBallFlew(Shown h, Shown g)
                {
                    const double Half = 0.5, Near = 1;
                    if (body.Key[0] != 'e' || g.Clip != "Attack" || Math.Min(h.From, g.From) != 0 || Math.Max(h.From, g.From) != Half || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    var (held, put) = h.From == 0 ? (h, g) : (g, h);
                    double since = put.Rounds * put.WholeMs;
                    return held.Rounds == 0 && since >= 0 && since <= 2 * StillMs && Math.Abs(put.GameMs - since - held.GameMs) <= StillMs
                        && PrefabOf(body.Key[1..], g.Began) == "FlameZoneEnemy" && EndedAsItThrew(_host, h) && EndedAsItThrew(_guest, g);

                    bool EndedAsItThrew(Recording game, Shown one)
                    {
                        string id = body.Key[1..];
                        if (!game.InOrder("est", id).Exists(s => s.F[0] == "Dead" && Math.Abs(s.T - one.R.T) <= StillMs)) return false;
                        if (game.InOrder("ene", id).FindLast(e => e.T <= one.R.T) is not { } at) return false;
                        return game.InOrder("snd").Exists(s => s.F[0] == "FireballCast" && s.T <= one.R.T && one.R.T - s.T <= (one == held ? StillMs : since + 2 * StillMs)
                            && Math.Abs(s.Num(1) - at.Num(0)) <= Near && Math.Abs(s.Num(2) - at.Num(1)) <= Near);
                    }
                }

                // The state in which it was held. Shown.State says nothing if the state before was there for a frame only: a mage went over into its volley 15 ms after another
                // state, an earth spirit woke for 10 ms (rooms-earth-2 2026-12-29_16-53-24, 206.5 and 231.8 s), and neither rule asked any further.
                string StateThen(Recording game, Shown one) => game.InOrder(body.Key[0] == 'w' ? "wst" : "est", body.Key[1..]).FindLast(s => s.T <= one.Began + ClipJoinMs)?.F[0] ?? "";
                bool SameStateThen(Shown h, Shown g) => StateThen(_host, h) == StateThen(_guest, g);

                // The end of a long to and fro between Chase and GoBack (TornBursts): each state begins the walk anew, the host's picture stands at its first drawing all that while
                // and begins again only later, as the enemy turns. The guest's, which hears of a state now and then, begins with its last one, and took that later beginning for
                // partner (clear-view-4p 2027-01-02_03-03-03, 46.6 s: 0 ms after Chase on the guest, 100 on the host). Only if the guest's begins once more by the host's one.
                bool BegunByAWordOfTheFlicker(string key, Shown h, Shown g, List<Shown> gs, int withinMs)
                {
                    const int QuickMs = 40, Changes = 4, NewsMs = 150; // two frames; a sending and the way
                    if (key[0] != 'e' || StateThen(_host, h) != "Chase" || StateThen(_guest, g) != "Chase" || g.AfterState < 0 || g.AfterState > QuickMs || h.AfterState <= g.AfterState) return false;
                    var states = _host.InOrder("est", key.Substring(1));
                    long over = h.Began - h.AfterState;
                    int i = states.FindLastIndex(s => s.T <= over);
                    if (i < Changes || Math.Abs(g.Began - g.AfterState - over) > NewsMs) return false;
                    for (int n = i; n > i - Changes; n--)
                        if (states[n].T - states[n - 1].T > QuickMs || !(states[n].F[0] == "Chase" && states[n - 1].F[0] == "GoBack" || states[n].F[0] == "GoBack" && states[n - 1].F[0] == "Chase")) return false;
                    return gs.Exists(o => o.Began > g.Began && Math.Abs(o.Began - h.Began) <= withinMs);
                }

                // All spirits of rooms hold it at the beginning until they strike, and those of flame and earth put it to the half then (ZoneAttackState.Update, ExecuteAttack). A blow
                // met one of flame as it struck: on the host in the very frame, on the guest in the next (attack-meets-1 2026-12-29_02-25-55, 173.7 s: 0.00 and 0.53 of it, held for
                // 596 ms on both). It must have been held equally long, and have struck no more than two frames before the blow.
                // A mage holds its hand so until its balls fly, and puts it to the end then (BaseSpreadShotState.ExecuteSkill). Killed two frames after that on the host and in the very
                // frame on the guest, held for 694 and 699 ms (rooms-earth-2 2026-12-29_14-25-36, 257.7 s: 1.07 and 0.00 of it).
                // An earth mage does the same with its rock (moments-random-fight 2026-12-29_18-57-21, 266.6 s). Whether both threw it is judged by its burst of air and its sound.
                bool HitAsItStruck(Shown h, Shown g)
                {
                    bool volley = SameStateThen(h, g) && Volleys.Contains(StateThen(_guest, g));
                    if (g.Clip != "Attack" && !volley || body.Key[0] != 'e' || h.From != 0 || g.From != 0 || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    var (held, struck) = h.Rounds < g.Rounds ? (h, g) : (g, h);
                    double since = (struck.Rounds - (volley ? 1 : 0.5)) * struck.WholeMs;
                    return held.Rounds == 0 && since >= 0 && since <= 2 * StillMs && Math.Abs(struck.GameMs - since - held.GameMs) <= StillMs
                        && (volley || PrefabOf(body.Key[1..], g.Began) is "FlameZoneEnemy" or "EarthZoneEnemy");
                }

                // Four arcana that are charged hold it at the beginning and put it on as they strike (HandleHoldButton, ExecuteSkill: animExecTime). The host's wizard was hit
                // in the very frame in which its Shock Nova struck, and the guest's own, 38 ms ahead, had struck 51 ms before (moments-3 2026-12-29_13-17-12, 42.9 s: 0.00 and
                // 0.36 of it, held for 299 and 301 ms). Held equally long, and it must have struck no more than 60 ms before the blow.
                bool HitAsAChargedOneStruck(Shown h, Shown g)
                {
                    if (body.Key[0] != 'w' || h.From != 0 || g.From != 0 || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    string? Cast(Recording game, Shown one) => game.InOrder("wst", body.Key[1..]).FindLast(r => r.T <= one.Began)?.F[0];
                    if (Cast(_host, h) is not string cast || cast != Cast(_guest, g) || !ChargedAndPutOn.TryGetValue(cast, out double puts)) return false;
                    var (held, struck) = h.Rounds < g.Rounds ? (h, g) : (g, h);
                    double since = (struck.Rounds - puts) * struck.WholeMs;
                    return held.Rounds == 0 && since >= 0 && since <= 3 * StillMs && (HeldAlikeUntilTheBlow(h, g, struck, struck.GameMs - since - held.GameMs) || HeldSinceTheCast(h, g, struck, since)) && HitThen(_host, h) && HitThen(_guest, g);
                }

                // The own wizard casts at once, the host's when it hears of the press, and one blow ends both: the own one is held for longer by that much, and can be let go and put on while the
                // host's still waits (clear-view-versus-4p+fps120 2027-01-01_23-15-03, 52.0 s: cast 27 ms sooner, held for 61 ms and 26; clear-view-versus-4p 23-42-21, 50.1 s: 34, 50 and 0).
                // How much sooner it cast the states say, not the pictures. That the blow came later explains nothing here: cast at the same time and held for longer stays a difference.
                bool HeldAlikeUntilTheBlow(Shown h, Shown g, Shown struck, double longerMs)
                {
                    if (Math.Abs(longerMs) <= StillMs) return true;
                    if (longerMs < 0 || struck != g || body.Key != "w" + _guest.Slot) return false;
                    return HeldCast(_host, h) is { } there && HeldCast(_guest, g) is { } here && longerMs <= there.T - here.T + StillMs;
                }

                // The same by the clock since each screen's own cast, for what the recorder makes of the time between the two goes by the frames: the cast puts its picture back after the first
                // drawing, which ends one piece and begins another, or, if it had gone for under 10 ms, does not (LookWatch.Back). So one Shock Nova of 82, 67 and 82 ms from cast to blow
                // had pieces of 42, 18 and 68 (clear-view-versus-4p+fps120 2027-01-02_04-33-56, 71.8 s: it went off on every screen, and the blow came before or after the one drawing of that).
                // The one that was put on may have been held for longer by as much as it cast sooner, whosever wizard it is: the blow ended both. One that was held for longer and NOT put on
                // stays a difference, and so does a picture with a gap between it and its cast.
                bool HeldSinceTheCast(Shown h, Shown g, Shown struck, double since)
                {
                    var (held, its, other) = struck == h ? (g, _host, _guest) : (h, _guest, _host);
                    if (HeldCast(its, struck) is not { } cast || HeldCast(other, held) is not { } otherCast || !FromItsCastOn(its, struck, cast) || !FromItsCastOn(other, held, otherCast)) return false;
                    double longer = struck.R.T - since - cast.T - (held.R.T - otherCast.T);
                    return longer >= -StillMs && longer <= Math.Max(0, otherCast.T - cast.T) + StillMs && HitThen(_host, h) && HitThen(_guest, g);

                    bool FromItsCastOn(Recording game, Shown one, Rec cast) => one.Began - cast.T <= StillMs
                        || game.InOrder("pic", body.Key).Exists(r => WithoutSide(r.F[0]) == one.Clip && r.Num(1) == 0 && r.Num(3) <= AFewPicturesMs && Math.Abs(r.T - one.Began) <= StillMs && Math.Abs(r.T - (long)r.Num(4) - cast.T) <= StillMs);
                }

                // The guest's own Shock Nova went off on its screen; the host's was hit in a frame of 81 ms before it had. So the host's was held for longer and never put on, and the word of the blow took
                // the guest's nova back (clear-view-versus-4p 2027-01-02_05-06-31, 73.6 s: held for 104 and 136 ms, 0.30 and 0.00). The mod cannot know of that blow before its word is there. Only the own
                // wizard's, only if what that very cast had made was told as taken back with the blow, no later after it went off than that word takes, and the host's was held for longer by no more than a
                // long frame of its game explains.
                bool WentOffOnlyHere(Shown h, Shown g, Shown struck, double since)
                {
                    if (struck != g || body.Key != "w" + _guest.Slot || HeldCast(_host, h) is not { } there || HeldCast(_guest, g) is not { } here || since < 0 || since > RoundTrip(here.T) + 2 * StillMs) return false;
                    if (!_guest.InOrder("gone", body.Key).Exists(r => r.F.Length > 3 && r.F[1] == here.F[0] && r.F[3] == "1" && r.T >= here.T && Math.Abs(r.T - g.R.T) <= StillMs)) return false;
                    double frame = _host.LongestFrame(there.T, h.R.T), more = h.R.T - there.T - (g.R.T - since - here.T);
                    return frame > _rules["feel"].FrameMs && more > 0 && more <= frame;
                }

                Rec? HeldCast(Recording game, Shown one) => game.InOrder("wst", body.Key[1..]).FindLast(r => r.F[0].StartsWith("Use", StringComparison.Ordinal) && r.T <= one.Began + StillMs);

                // A frost lancer's leap holds its picture at the beginning until it lands, and then puts it to its end. A blow met it just as it landed, a frame sooner on
                // one screen than on the other (the same run, 1106.4 s). On the screen where it landed it stood at its end for up to two frames (rooms-ice-1
                // 2026-12-28_16-06-07, 174.1 s: 31 ms), and on the other it must not have been in the air for longer than it was there.
                bool LandedAsItWasHit(Shown h, Shown g)
                {
                    const double AtItsEndMs = 35, RoundedMs = 3; // of 517, written with two digits
                    double less = Math.Min(h.Rounds, g.Rounds), more = Math.Max(h.Rounds, g.Rounds);
                    return body.Key[0] == 'e' && g.Clip == "JumpAlt" && h.From == 0 && g.From == 0 && less < 0.005 && more >= 1 && h.WholeMs > 0 && (more - 1) * h.WholeMs <= AtItsEndMs
                        && InTheAir(less == h.Rounds ? h : g) <= InTheAir(less == h.Rounds ? g : h) + StillMs + RoundedMs
                        && PrefabOf(body.Key[1..], g.Began) == "FrostLancer" && HitThen(_host, h) && HitThen(_guest, g);
                }

                // Most attacks of enemies put their picture back to its beginning in each frame of the wind-up, and to its half or its end as they strike. Hit in that
                // moment, one screen's was still held and the other's was put on, a few frames before (last-shots 2026-12-29_01-26-37, ten times: 0.00 and 1.03 of a
                // wind rogue's, 0.00 and 0.63 of a frost archer's). It must have been held for as long on both.
                bool LetGoAsItWasHit(Shown h, Shown g)
                {
                    const double PutOnMs = 70, Rounded = 0.005; // a death waits for the copy's attack for up to three frames more (LateAttack.ComesFirst). A leap has its own rule, LandedAsItWasHit.
                    // So does a wizard's Shock Nova, which puts it to a third (moments-versus 2026-12-29_03-08-54, 80.7 s: struck in that frame on the host, in the next on the guest).
                    if (body.Key[0] == 'w') return HitAsAChargedOneStruck(h, g) || SameStateThen(h, g) && h.From == 0 && g.From == 0 && h.WholeMs > 0 && h.WholeMs == g.WholeMs && Math.Abs(Math.Min(h.Rounds, g.Rounds)) <= Rounded
                        && Math.Abs(h.GameMs - g.GameMs) <= StillMs && HitThen(_host, h) && HitThen(_guest, g);
                    if (body.Key[0] != 'e' || g.Clip == "JumpAlt" || !SameStateThen(h, g) || h.From != 0 || g.From != 0 || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    var held = h.Rounds <= g.Rounds ? h : g;
                    var letGo = held == h ? g : h;
                    if (Math.Abs(held.Rounds) > Rounded) return false;
                    // A thunder knight puts its sword to 0.8 with its boom: killed in that frame on the host and two later on the guest, 0.00 and 0.88 (rooms-lightning-2
                    // 2026-12-29_17-33-28, 313.0 s).
                    double since = (PutElsewhere.TryGetValue($"{StateThen(_guest, g)} {g.Clip}", out double part) ? new[] { 0, part } : new[] { 0, 0.5, 1 }).Where(put => letGo.Rounds >= put - Rounded).Min(put => letGo.Rounds - put) * letGo.WholeMs;
                    // One that died: the copy goes on until its attack has lasted as long as the host's, and one step and two frames more (EnemyStateSync.FrameSec). A frost archer
                    // struck in the host's last frame and two frames before that on the guest, and 0.67 was put on by the end (last-shots 2026-12-29_04-27-19, 194.3 s: 513 and 562 ms).
                    // Not for longer than SameLongMs: beyond that they are not compared here.
                    bool waited = letGo == g && DiedThen(_host, h) && DiedThen(_guest, g);
                    // The same with a blow, if the host's struck late, in a long frame, and was hit in it: the copy, which had struck in time, goes on until its attack has lasted as long as the
                    // host's. A wind rogue was hit as it threw after a frame of 111 ms, and its copy's arm went on for 85 ms (last-shots 2026-12-30_21-26-58, 55.2 s: 0.00 and 1.17).
                    double frame = letGo == g ? _host.LongestFrame(h.R.T - ClipJoinMs, h.R.T) : 0, late = held.GameMs - (letGo.GameMs - since);
                    if (frame >= LongMs && since <= frame && late > 0 && late <= frame && HitThen(_host, h) && HitThen(_guest, g)) return true;
                    return (since <= PutOnMs || waited) && Math.Abs(letGo.GameMs - since - held.GameMs) <= SameLongMs && HitThen(_host, h) && HitThen(_guest, g);
                }

                static double InTheAir(Shown leap) => leap.GameMs - Math.Max(0, leap.Rounds - 1) * leap.WholeMs;

                bool DiedThen(Recording game, Shown one) => body.Key[0] == 'e' && game.InOrder("edie", body.Key[1..]).Exists(s => Math.Abs(s.T - one.R.T) <= StillMs);

                // Or in the frame before, also where that was a slow one: the blow stood 41 ms before the end of the picture, and 39 of them were one frame (last-shots 2026-12-30_22-49-46, 17.7 s:
                // a wind rogue that was hit right after its throw on both screens, 0.00 and 1.04).
                bool HitThen(Recording game, Shown one) => game.InOrder(body.Key[0] == 'w' ? "wst" : "est", body.Key[1..]).Exists(s => IsBlow(s) && (Math.Abs(s.T - one.R.T) <= StillMs
                    || s.T < one.R.T && game.InSlowFrames(s.T, one.R.T) > 0 && game.AtMostAFrame(s.T, one.R.T)));

                // See CutAsItBegan.
                bool StateCutAsItBegan(Shown g) => body.Key[0] == 'e' && _guest.InOrder("est", body.Key[1..]).FindLast(s => s.T <= g.Began) is { } state && CutAsItBegan(body.Key[1..], state);

                // A rogue had just begun its second swing on the host when a blow ended that, 32 ms later. No guest had begun it when it heard of the blow, and
                // its first is the one that the host's first is like (playthrough-air 2026-12-28_13-56-11, 952.4 s, both guests).
                bool SecondSwingOfAFrame(Shown h, Shown g, double length)
                {
                    const int TwoFramesMs = 35;
                    return body.Key[0] == 'e' && h.GameMs <= TwoFramesMs && HitThen(_host, h) && HitThen(_guest, g)
                        && hsOf[g.Clip].Exists(o => o != h && o.Began < h.Began && h.Began - o.R.T <= TwoFramesMs && Math.Abs(o.From - g.From) * length <= rule.StartMs && Math.Abs(o.Began - g.Began) <= rule.WithinMs);
                }

                // The host lost time in long frames, and so the second of two strokes with one hand came as the host's first: each has its like on the other
                // screen (playthrough-hard 2026-12-28_07-15-55, 316.5 s: the last of a volley at 0.30, the spell after it at 0.10).
                bool NextToItsOwn(Shown h, Shown g, double length)
                {
                    const int AroundMs = 1000;
                    if (whose is not ("own wizard" or "other wizards")) return false;
                    double lost = Math.Max(_host.LongestFrame(g.Began - AroundMs, g.Began), _guest.LongestFrame(g.Began - AroundMs, g.Began));
                    if (lost < LongMs) return false;
                    bool Alike(Shown a, Shown b) => Math.Abs(a.From - b.From) * length <= rule.StartMs && Math.Abs(a.Began - b.Began) <= rule.WithinMs + lost;
                    return hsOf[g.Clip].Exists(o => o != h && Alike(o, g)) && gsOf[g.Clip].Exists(o => o != g && Alike(o, h));
                }

                // The air boss's twister slide plays its stroke anew once it is past a third, or sets it on to the half with the shot, by the frame in which that is
                // seen (AirBossTwisterSlide.ExecuteSkill). So one screen has it in two pieces and another in one, and both pieces together lasted as long
                // (fault-dropout-8s-on-death-rejoin 2026-12-28_02-26-48, 39.0 s: 232 and 99 ms on the host, 331 on the guest).
                bool SetBackByTheTwister(string key, Shown h, Shown g)
                {
                    return key[0] == 'e' && g.In == "AirBossTwisterSlide" && g.Clip == "FlyingForehand" && PrefabOf(key[1..], g.Began) == "AirBoss" && TogetherAsLong(h, g);
                }

                // One long frame, and the picture stood for as long as that. Only on the screen on which it lasted longer, and no more over the limit than the frame was longer than others
                // (ground-aims 2026-12-30_06-26-33, 156.3 s: a guest's frame of 199 ms, beside the 100 ms for which the test held a thunder rogue's place back: 473 ms and 231).
                bool StoodInALongFrame(Shown h, Shown g)
                {
                    var (game, longer) = g.GameMs > h.GameMs ? (_guest, g) : (_host, h);
                    return Math.Abs(h.GameMs - g.GameMs) - rule.LastsMs <= game.HeldUp(longer.Began, longer.R.T) - UsualFrameMs;
                }

                // In two pieces on both screens, the second ones meet: the host's shot came just before the stroke was past a third and set it on to the half, the guest's just after it had
                // begun anew, so there the piece began at 0 and was set on 50 ms later (own-kicks 2026-12-30_00-07-29, 18.9 s: 232 and 99 ms on the host, 182 and 149 on the guest).
                bool BothSetBackByTheTwister(string key, Shown h, Shown g)
                {
                    if (key[0] != 'e' || h.In != "AirBossTwisterSlide" || g.In != h.In || g.Clip != "FlyingForehand" || PrefabOf(key[1..], g.Began) != "AirBoss") return false;
                    return First(host, h) is { } hosts && First(guest, g) is { } guests && Math.Abs(hosts.GameMs + h.GameMs - guests.GameMs - g.GameMs) <= rule.StartMs;

                    static bool From(Shown one, double at) => Math.Abs(one.From - at) < 0.03;
                    static Shown? First(List<Shown> all, Shown second)
                    {
                        int i = all.IndexOf(second);
                        return second.Again && i > 0 && all[i - 1].Clip == second.Clip && From(all[i - 1], 0) && (From(second, 0) || From(second, 0.5)) ? all[i - 1] : null;
                    }
                }

                // The fire boss and the last one stand with their picture Dash for a while and then run along their dragon line with the same one, which the game sets to
                // its end (FireBossDragonLineState.PlayAnim). It is there after a single drawing of 17 ms, and whether it seems to go back depends on how far
                // past its end it was seen (boss-sync-last2 2026-12-28_12-54-20, 12.6 s: 249 and 216 ms on the host, 464 on the guest).
                bool SetToItsEndByTheDragonLine(string key, Shown h, Shown g) =>
                    key[0] == 'e' && g.In == "FireBossDragonLine" && g.Clip == "Dash" && PrefabOf(key[1..], g.Began) is "FireBoss" or "FinalBoss" && TogetherAsLong(h, g);

                // While a wizard lands from a Wind Slam or a Water Slam, the game sets the picture back to 0.6 of its length in every frame from the one in which it is
                // past that. The recorder writes that down as a second piece if it went back by more than 0.02, which hangs on the frames: 0.30 to 0.63 and then 0.60 on the
                // guest, 0.30 to its end in one piece on the host, and that held still for as long (swap-press-versus 2026-12-28_16-45-56, 43.9 s: 165 and 282 ms, 458 ms).
                // Nobody sees 15 ms. So the start of the first piece counts, if the second goes on where that one was and both together lasted as long.
                // The picture is held until 0.25 s after the landing. A long frame just then takes that away: the picture is over earlier, and by no more than the frame
                // (swap-press 2026-12-28_19-33-57, 37.2 s: 464 ms on the host, 374 on the guest with a frame of 75 ms).
                bool HeldWhereItWas(Shown h, Shown g, double length)
                {
                    if (h.Again == g.Again || body.Key[0] != 'w') return false; // an enemy's stroke that goes out of its wind-up looks alike (ABigGhoulStrikesOutOfItsWindUp)
                    var (all, second, whole) = h.Again ? (host, h, g) : (guest, g, h);
                    int i = all.IndexOf(second);
                    if (i < 1 || all[i - 1].Clip != second.Clip || !second.Follows) return false;
                    var first = all[i - 1];
                    double back = (first.R.Num(2) - second.From) * length, longer = first.GameMs + second.GameMs - whole.GameMs;
                    // The long frame lies on the screen that had it for less.
                    var (shorter, from, to) = longer > 0 ? (h.Again ? _guest : _host, whole.Began, whole.R.T) : (h.Again ? _host : _guest, first.Began, second.R.T);
                    double lost = shorter.HeldUp(from, to);
                    return back >= 0 && back <= StillMs && Math.Abs(first.From - whole.From) * length <= rule.StartMs
                        && Math.Abs(longer) - lost <= rule.StartMs && Math.Abs(first.Began - whole.Began) <= rule.WithinMs;
                }

                // Thunder Drop plays its landing from 0.20, then from 0.375, then from 0.60, each time a frame or two after the picture was there already. Which of these steps back
                // the recorder writes down as a new piece hangs on the frames (LookWatch.Back): 0.20 and 0.38 on the host, 0.20 and 0.60 on the guest, and the later ones were compared
                // (no-aim-versus 2026-12-30_10-20-06, 38.0 s; one piece more on the host in swing-turn 2026-12-30_06-14-23, 142.6 s; three more there are not explained by it and are told). Nobody sees 25 ms. Such a piece is left
                // out where the other screen has none that begins there, and only if the picture lasted as long on both in all, ended alike, and a slow frame of the other game went over the
                // moment at which it was set back (45 ms there, 238 in swing-turn): without one both would have seen the step. PutBackInsideALongFrame is asked first.
                bool SetBackALittle(Shown piece, List<Shown> here, List<Shown> there, Recording ours, Recording theirs)
                {
                    const double Like = 0.02, EndsLike = 0.05;
                    const int SlowMs = 25, TogetherMs = 20;
                    int i = here.IndexOf(piece);
                    if (body.Key[0] != 'w' || !GoesOn(here, i) || there.Exists(t => Math.Abs(t.From - piece.From) < Like && Math.Abs(t.Began - piece.Began) <= rule.WithinMs)) return false;
                    while (GoesOn(here, i)) i--;
                    var first = here[i];
                    var (ms, last) = Whole(here, i);
                    return there.Exists(t =>
                    {
                        if (Math.Abs(t.From - first.From) >= Like || Math.Abs(t.Began - first.Began) > rule.WithinMs) return false;
                        var (theirMs, theirLast) = Whole(there, there.IndexOf(t));
                        long moment = t.Began + piece.Began - first.Began;
                        bool slow = new[] { "slowMs", "hitchMs" }.Any(k => theirs.Feel(k).Exists(f => f.Num(1) >= SlowMs && f.T >= moment - TogetherMs && f.T - f.Num(1) <= moment + TogetherMs));
                        if (!slow || Math.Abs(last.R.Num(2) - theirLast.R.Num(2)) > EndsLike || PutBackInsideALongFrame(ours == _host ? piece : t, ours == _host ? t : piece, ours == _host ? here : there, ours == _host ? there : here)) return false;
                        return Math.Abs(ms - theirMs) <= rule.StartMs + (ms < theirMs ? ours.HeldUp(first.Began, last.R.T) : theirs.HeldUp(t.Began, theirLast.R.T));
                    });

                    static bool GoesOn(List<Shown> all, int at)
                    {
                        const double BackMs = 30;
                        if (at < 1 || !all[at].Again || !all[at].Follows || all[at].WholeMs <= 0) return false;
                        double back = (all[at - 1].R.Num(2) - all[at].From) * all[at].WholeMs;
                        return all[at].From > all[at - 1].From + Like && back >= 0 && back <= BackMs;
                    }

                    static (double Ms, Shown Last) Whole(List<Shown> all, int from)
                    {
                        double ms = all[from].GameMs;
                        for (from++; from < all.Count && GoesOn(all, from); from++) ms += all[from].GameMs;
                        return (ms, all[from - 1]);
                    }
                }

                // A swing that is held is drawn once where it strikes and then goes back to 0. A blow in just that moment left the
                // single drawing alone on one screen and the next one beside it on the other: 0.00 and 0.20 (soak-versus-4p 2026-12-29_22-02-09, 1766.4 s: 0 and 52 ms; soak-coop-3p
                // 2026-12-29_07-31-13, 1743.3 s). One drawing says nothing about where a picture began. The other is as good as
                // that, or is the like of what followed the drawing.
                bool SeenForOneDrawing(Shown h, Shown g)
                {
                    const double GoneMs = 52; // three frames
                    if (body.Key[0] != 'w') return false;
                    return One(h, hsOf[h.Clip], _host, g) || One(g, gsOf[g.Clip], _guest, h);

                    bool One(Shown drawn, List<Shown> its, Recording game, Shown other) => drawn.GameMs <= StillMs && OneDrawing(drawn, game)
                        && (other.GameMs <= GoneMs && other.From == 0 && HitThen(_host, h) && HitThen(_guest, g) || RestartOf(drawn, its) is { } next && Math.Abs(next.From - other.From) < 0.02 && Math.Abs(next.GameMs - other.GameMs) <= SameLongMs);
                }

                // The kick of a Vine Jump begins at 0.10 and is put to 0.40 as it hits (OnKickHit), two frames later or three. The recorder takes the first for the beginning in
                // one case and the second in the other (soak-versus-4p 2026-12-29_22-02-09, 72.6 s: 0.10 to 0.57 and 0.40 to 0.63, both in 132 ms). How long it went on before it was put
                // on is what the numbers leave over: no longer than a start may be apart, and both must last as long and end alike.
                bool PutOnSoonAfter(Shown h, Shown g)
                {
                    if (body.Key[0] != 'w' || g.Clip != "Kick" || StateThen(_guest, g) != "UseVineJump" || StateThen(_host, h) != "UseVineJump" || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    var (put, early) = h.From > g.From ? (h, g) : (g, h);
                    double before = early.GameMs - (early.R.Num(2) - put.From) * early.WholeMs;
                    return early.R.Num(2) >= put.From && before <= rule.StartMs + 0.01 * early.WholeMs && Math.Abs(h.GameMs - g.GameMs) <= SameLongMs && EndsAlike(h, g);
                }

                // HitAsAChargedOneStruck, where it had been held for so short a time that the recorder took the place where it was put for its beginning: a blow met a Shock Nova in the
                // third frame after the button, held for 34 ms on the host, and on the guest for that long and then put on for two frames (soak-versus-4p 2026-12-29_07-31-13, 57.8 s: 0.00
                // and 0.30; moments-random-versus 2026-12-29_08-32-19, 241.8 s, where the blow was ice and the picture then stood). Not for a held swing: that stands at
                // its place first and goes back to 0 then, so one that stands there was not let go (SeenForOneDrawing).
                bool HitAsAChargedOneWasPutOn(Shown h, Shown g)
                {
                    if (body.Key[0] != 'w' || Math.Min(h.From, g.From) != 0 || h.WholeMs <= 0 || h.WholeMs != g.WholeMs) return false;
                    var (held, struck) = h.From < g.From ? (h, g) : (g, h);
                    if (HeldCast(_host, h)?.F[0] is not string cast || cast != HeldCast(_guest, g)?.F[0] || !ChargedAndPutOn.TryGetValue(cast, out double puts) || struck.From != puts || held.Rounds != 0) return false;
                    double since = struck.Rounds * struck.WholeMs;
                    if (WentOffOnlyHere(h, g, struck, since)) return MetByABlow(_host, h) && MetByABlow(_guest, g);
                    return since <= 3 * StillMs && (HeldAlikeUntilTheBlow(h, g, struck, struck.GameMs - since - held.GameMs) || HeldSinceTheCast(h, g, struck, since)) && MetByABlow(_host, h) && MetByABlow(_guest, g);

                    // Ice holds the picture until it is off.
                    bool MetByABlow(Recording game, Shown one) => HitThen(game, one) || game.InOrder("wst", body.Key[1..]).Exists(s => s.F[0] == "Frozen" && s.T >= one.Began && s.T <= one.R.T);
                }

                // An arcana whose button stays down holds its picture at 0 and puts it to a place of its own as it is let go. How long it was held is then what the numbers leave over, however
                // the picture ended, and only that is the same on both screens. Where the picture "began" goes by whether the hold was shorter than 50 ms of the game's time (PictureStart),
                // and its pace by how much of it was the hold. In one soak (soak-versus-4p 2026-12-29_22-02-09): 74.9 s a Shock Nova, held for 88 and 144 ms; 488.4 s a Lightning Fist, 86 and
                // 36 ms, for slow motion came between; 740.7 s, let go within a frame of 398 ms on the host; 1337.3 s an Earth Axe, 430 and 414 ms, struck two frames and four after it.
                // Held as long to within the limit, or let go here while one long frame lasted there.
                bool HeldAsLong(Shown h, Shown g, double withinMs)
                {
                    if (body.Key[0] != 'w' || h.WholeMs <= 0 || h.WholeMs != g.WholeMs || StateThen(_host, h) is not string cast || cast != StateThen(_guest, g)) return false;
                    if (!ChargedAndPutOn.TryGetValue(cast, out double puts) && !SwungAndPutOn.TryGetValue(cast, out puts) && cast != SwungFromItsBeginning) return false;
                    double? Hold(Shown one)
                    {
                        if (one.From != 0 && one.From != puts) return null;
                        if (one.From == 0 && one.Rounds == 0) return null; // it was not let go: for how long it would have been held nobody knows
                        double held = one.GameMs - (one.R.Num(2) - puts) * one.WholeMs;
                        return one.R.Num(2) >= puts && held >= -StillMs && (held <= StillMs || !HeldBefore(one)) ? held : null;
                    }
                    // The hold was a picture of its own, before this one: there is none in this one, and what is left over is a picture that stood still.
                    // One frame before it is only the beginning of the cast, and the hold comes after that (74.9 s: 19 ms, then 144). Nor is it a hold if it went on all the while: a Shock Nova's
                    // picture goes until the cast puts it back to 0 and holds it there, for 24, 27 and 45 ms with three or four games on one computer. What followed was held for 83 ms on the
                    // host and 82 on its player's screen, and for 64 and 64 (clear-view-4p+fps120 2027-01-01_23-23-04, 63.1 and 63.3 s, and 23-27-14, 51.4 s).
                    Shown? Before(Shown one) => one.From == puts && (host.Contains(one) ? host : guest) is var all && all.IndexOf(one) is > 0 and int i
                        && all[i - 1] is { From: 0 } before && before.GameMs > StillMs && before.Clip == one.Clip && Math.Abs(before.R.T - one.Began) <= StillMs ? before : null;
                    bool HeldBefore(Shown one) => Before(one) is { } before && before.GameMs - before.Rounds * before.WholeMs > StillMs;
                    if (Hold(h) is not double there || Hold(g) is not double here) return false;
                    // Where it went before the hold, both must end alike as well, or as far apart as the long frame in which the shorter one ended (63.3 s: 0.87 and 1.00, a frame of 59 ms).
                    if ((Before(h) ?? Before(g)) != null && !EndsAlike(h, g))
                    {
                        double cut = h.R.Num(2) < g.R.Num(2) ? _host.LongestFrame(h.R.T - 1, h.R.T) : _guest.LongestFrame(g.R.T - 1, g.R.T);
                        if (cut < SameLongMs || Math.Abs(h.R.Num(2) - g.R.Num(2)) * h.WholeMs > cut + StillMs) return false;
                    }
                    if (Math.Round(Math.Abs(there - here)) <= withinMs) return true; // whole milliseconds, as they are written
                    var (longer, game, most, least) = there > here ? (h, _host, there, here) : (g, _guest, here, there);
                    double due = longer.Began + least;
                    return game.Feel("hitchMs").Exists(r => due >= r.T - r.Num(1) - StillMs && due <= r.T && longer.Began + most <= r.T + SameLongMs);
                }

                // One screen has it in two pieces, the other in one.
                bool TogetherAsLong(Shown h, Shown g)
                {
                    double Whole(List<Shown> all, Shown one)
                    {
                        int i = all.IndexOf(one);
                        return one.GameMs + (one.Again && i > 0 && all[i - 1].Clip == one.Clip ? all[i - 1].GameMs : 0);
                    }
                    return h.Again != g.Again && Math.Abs(Whole(host, h) - Whole(guest, g)) <= rule.LastsMs;
                }

                // Which hand a wizard strikes with is its player's to say. Where that word comes after the stroke began, the stroke is turned round and goes on
                // where it was (CastHands.Show), so its second part begins in the middle. It is judged by where the first part began: the
                // other screen must have a stroke of the same hand that began there (fault-jitter-50-versus 2026-12-28, 80.9 and 82.4 s).
                bool TurnedRound(Shown h, Shown g, double length)
                {
                    if (body.Key[0] != 'w' || OtherHand(h.Clip) == "") return false;
                    bool Fits(double from, Shown o) => Math.Abs(from - o.From) * length <= rule.StartMs;
                    if (FirstPart(guest, g) is Shown wrongHere && Fits(wrongHere.From, h) || FirstPart(host, h) is Shown wrongThere && Fits(wrongThere.From, g)) return true;
                    // Or one of the two is itself the short part with the wrong hand, and the stroke is that of the other hand on the other screen.
                    return Turned(host, h, guest) || Turned(guest, g, host) || SideOfItsWay(host, h, g, _guest) || SideOfItsWay(guest, g, h, _host);

                    // The same with the same hand: a friend's swing goes the way that its player's went, and where that word comes after the stroke began it is seen from another side from then on,
                    // as far as it was, or put back to just before its strike (SwingWays.PlayOn). Mostly the first part meets the other screen's stroke. In a long frame that one began as much
                    // later, and with the word, so the second part met it (playthrough 2026-12-30_14-26-02, 779.8 s: 192 ms on the host; playthrough-hard, 162.9 s: 109).
                    bool SideOfItsWay(List<Shown> all, Shown one, Shown whole, Recording itsGame)
                    {
                        const double SamePlace = 0.04; // a frame
                        const int WaitsMs = 200, JustMs = 35, SwingsMs = 400; // SwingPatience; two frames; the two swings before it, by whose long frame this one is late
                        int i = all.IndexOf(one);
                        if (i < 1 || !one.Follows || all[i - 1].Clip != one.Clip || all[i - 1].R.F[0] == one.R.F[0]) return false;
                        var (first, game) = (all[i - 1], all == host ? _host : _guest);
                        double ended = first.R.Num(2);
                        if (first.R.T - first.Began > WaitsMs || one.From <= first.From || one.From > ended + SamePlace) return false;
                        if (game.InOrder("wst", body.Key[1..]).Exists(s => s.T > first.Began + StillMs && s.T <= one.Began - StillMs)) return false; // another cast
                        if (one.From < ended - SamePlace && !Between(game.InOrder("atk"), one.Began - JustMs, one.Began + JustMs).Any(a => a.F[0] == body.Key)) return false;
                        double lost = itsGame.HeldUpInAll(first.Began - SwingsMs, whole.Began);
                        return lost >= LongMs && Fits(first.From, whole) && whole.R.F[0] == one.R.F[0] && whole.Began > first.Began && whole.Began - first.Began <= lost + StillMs;
                    }

                    bool Turned(List<Shown> all, Shown first, List<Shown> others)
                    {
                        int i = all.IndexOf(first);
                        return i + 1 < all.Count && FirstPart(all, all[i + 1]) == first
                            && others.Exists(o => o.Clip == all[i + 1].Clip && Fits(first.From, o) && Math.Abs(o.Began - first.Began) <= rule.WithinMs);
                    }
                }

                // The part with the other hand, if this one goes on in the middle of the same cast where that one ended.
                Shown? FirstPart(List<Shown> all, Shown one)
                {
                    const double SamePlace = 0.04; // a frame
                    const int WordMs = 150;
                    int i = all.IndexOf(one);
                    if (i < 1 || !one.Follows || all[i - 1].Clip != OtherHand(one.Clip)) return null;
                    var first = all[i - 1];
                    bool sameCast = !(all == host ? _host : _guest).InOrder("wst", body.Key[1..]).Exists(s => s.T > first.Began + StillMs && s.T <= one.Began - StillMs);
                    return sameCast && first.R.T - first.Began <= WordMs && one.From > first.From && Math.Abs(one.From - first.R.Num(2)) <= SamePlace ? first : null;
                }

                // The kick of a Vine Jump begins at 0.10, and the first one it touches puts it to 0.40 (UseVineJump.OnKickHit of the game). With somebody close by that is in the frame
                // of its beginning on one screen and one or two later on the other, as in the game for one player (soak-coop-3p 2026-12-29_07-31-13, 1401.3 s: 81 ms of the picture).
                // Only from these two places, only in that cast, and only if the kick struck at once on both.
                bool StruckAsItsKickBegan(Shown h, Shown g)
                {
                    const int StrikesMs = 100; // two frames until it touches, two more until the blow counts, and a slower one
                    const double Begins = 0.1, Struck = 0.4;
                    return body.Key[0] == 'w' && h.Clip.StartsWith("Kick", StringComparison.Ordinal) && (h.From == Begins && g.From == Struck || h.From == Struck && g.From == Begins)
                        && InCast(_host, h, "UseVineJump") && InCast(_guest, g, "UseVineJump") && Strikes(_host, h) && Strikes(_guest, g);

                    bool Strikes(Recording game, Shown one) => Between(game.InOrder("hit"), one.Began, one.Began + StrikesMs).Any(r => r.Key != body.Key && r.F[2] == body.Key);
                }

                // A plain Tumbling Fist begins its picture at 0.45, and from the wizard's next update until the punch the game puts it to 0.60 in every frame
                // (SummonTumbleFistState.HandleWindup). So 0.45 is drawn once or never, by the frames, as in the game for one player (playthrough-earth 2026-12-29_20-50-34, 590.3 s).
                // Only in that cast, only between these two places, and only if both were held at 0.60. The way from 0.45 also counts as speed, beside none.
                bool HeldFromItsFirstUpdate(Shown h, Shown g)
                {
                    const double Begins = 0.45, Held = 0.6;
                    return body.Key[0] == 'w' && h.Clip.StartsWith("Backhand", StringComparison.Ordinal) && (h.From == Begins && g.From == Held || h.From == Held && g.From == Begins)
                        && h.R.Num(2) == Held && g.R.Num(2) == Held && InCast(_host, h, "SummonTumbleFist") && InCast(_guest, g, "SummonTumbleFist");
                }

                bool InCast(Recording game, Shown one, string cast)
                {
                    var states = game.InOrder("wst", body.Key[1..]);
                    return LastAt(states, one.Began + StillMs) is >= 0 and int at && states[at].F[0] == cast;
                }

                static string OtherHand(string clip) =>
                    clip.StartsWith("Forehand", StringComparison.Ordinal) ? "Backhand" + clip[8..] : clip.StartsWith("Backhand", StringComparison.Ordinal) ? "Forehand" + clip[8..] : "";

                // A big ghoul draws back in its stroke from 0.33 on, and as it strikes the game plays the same picture from 0.55 (GhoulLargeAttackState.ExecuteSkill).
                // It is about there by then. So one screen sees two pictures and the other only one, by the frames (playthrough-loop 2026-12-28_08-48-59, 754.5 s).
                bool StrikesOutOfItsWindUp(string key, Shown one, bool unseen = false) => (one.Again || unseen) && one.From == 0.55 && key[0] == 'e'
                    && one.Clip.StartsWith("AttackRight", StringComparison.Ordinal) && PrefabOf(key[1..], one.Began) == "GhoulLarge";

                // The guest stood still for so long that it never saw the first of the two (playthrough-loop 2026-12-28_11-33-22, 1491.1 s: 97 ms).
                // The host too, but only in one frame that is as long as all of the first one lasts (playthrough-air 2026-12-30_15-03-18, 898.9 s: 182 ms, it lasts 110). With frames of 94 and 86 ms
                // it is not proven, and stays red (playthrough-loop 2026-12-30_14-56-02, 1582.0 s).
                // The game makes up for such a frame in the one after it, so its picture is seen at the end of that one.
                bool SkippedByTheHost(Shown one, double length) => _host.Feel("hitchMs").Exists(r => r.Num(1) >= (0.55 - 0.33) * length && r.T <= one.Began + StillMs && _host.AtMostAFrame(Math.Min(r.T, one.Began), one.Began));
                bool SkippedByALongFrame(Shown one) => Between(_guest.Feel("hitchMs"), one.Began - StillMs, one.Began + StillMs).Any(r => r.Num(1) >= LongMs);

                // The game sets PBAoE to 0.6 in the middle of an Aqua Beam, as it has come to 0.62: seen as a restart or not, by the frames that each game
                // drew (refused-sweep-water 2026-12-28_08-12-59, 116.1 s). Only there, on both screens in that cast, once, and by less than a drawing lasts.
                // After a long frame of that game the picture has gone on by as much before the game looks at it (moments-random-fight 2026-12-31_01-03-25, 27.4 s: a frame of 55 ms, from 0.70).
                // Also after a slow one of 25 to 50 ms (moments-random 2026-12-31_01-53-58, 24.2 s: of 34 ms, from 0.65). And once in each cast: in soak-coop-3p 2026-12-30_08-35-52, 1283.1 s, a second
                // one began 0.6 s after the first had been put back.
                // The game's own mark is 0.6, and it looks once in each picture (UseBaseBeam.HandleHoldButton, iltool). The whole lasts 0.5 s: a picture of 17.5 to 22 ms, which is no slow one for
                // the recorder, can come from just before the mark to 0.64 (moments-random 2026-12-31_20-12-31, 24.0 s; the other guest's came to 0.63). 0.65 needs a slow one on record.
                bool SetOnByAquaBeam(Shown one, bool onGuest)
                {
                    const double SetTo = 0.6, LooksAt = 0.62, Rounded = 0.005, Farthest = 0.04; // both numbers are written with two digits (spells-water 2026-12-28_15-02-52, 245.5 s: 0.63)
                    const string Beam = "UseAquaBeam";
                    var all = onGuest ? guest : host;
                    int i = all.IndexOf(one);
                    if (i < 1 || body.Key[0] != 'w' || one.Clip != "PBAoE" || Math.Abs(one.From - SetTo) > Rounded) return false;
                    double back = all[i - 1].R.Num(2) - one.From;
                    Rec? CastOf(Recording its, long at) => its.InOrder("wst", body.Key[1..]).FindLast(s => s.T <= at);
                    bool Casts(Recording its) => CastOf(its, one.Began)?.F[0] == Beam;
                    var game = onGuest ? _guest : _host;
                    double comes = back - (LooksAt - SetTo) - 2 * Rounded; // beyond where the game looks for it
                    // The row of a slow frame stands at the beginning of the next one, in which the picture goes on by as much. The game looks at it in the one after that, and the recorder sees it as that
                    // one ends: up to a frame more than AtMostAFrame (moments-random 2026-12-31_16-02-11, 24.3 s: 35 ms long, from 0.67, seen 31 ms after the row).
                    bool byALongFrame = game.Feel("hitchMs").Concat(game.Feel("slowMs")).Any(r => comes * LengthOf(one) <= r.Num(1) && r.T <= one.Began + StillMs
                        && game.AtMostAFrame(Math.Min(r.T, one.Began), Math.Max(Math.Min(r.T, one.Began), one.Began - UsualFrameMs)));
                    return back >= 0 && (back <= Farthest + Rounded && (back - 2 * Rounded) * LengthOf(one) <= StillMs || byALongFrame) && Casts(_host) && Casts(_guest)
                        && !all.Exists(o => o != one && o.Again && Math.Abs(o.Began - one.Began) <= WalkAgainMs && CastOf(game, o.Began) == CastOf(game, one.Began));
                }

                // PutOnAsItStrikes. The lightning boss plays GroundSlam anew from 0.5 as he strikes with his Shock Net. By then it has come to 0.50 to 0.53, by the frames of each game: seen
                // as a restart or not (attack-meets 2026-12-28_09-59-50, 659.2 s). Only there, in that attack on both screens, once, and by two frames at most: the strike goes by
                // the steps of the physics and the picture by the frames (attack-meets-4 2026-12-30_15-44-35, 208.6 s: 0.55 of 683 ms, in frames of 22 ms).
                bool SetBackByShockNet(Shown one, bool onGuest)
                {
                    const double Rounded = 0.005, Farthest = 0.05; // both numbers are written with two digits
                    const int TwoFramesMs = 34;
                    var all = onGuest ? guest : host;
                    int i = all.IndexOf(one);
                    string? AttackThen(Recording game) => game.InOrder("est", body.Key[1..]).FindLast(s => s.T <= one.Began)?.F[0];
                    if (i < 1 || body.Key[0] != 'e' || AttackThen(onGuest ? _guest : _host) is not string attack || !PutOnAsItStrikes.TryGetValue(attack, out var put)) return false;
                    if (one.Clip != put.Clip || Math.Abs(one.From - put.To) > Rounded || all[i - 1].Clip != one.Clip) return false;
                    double back = all[i - 1].R.Num(2) - one.From;
                    return back >= 0 && back <= Farthest + Rounded && (back - 2 * Rounded) * LengthOf(one) <= TwoFramesMs && AttackThen(onGuest ? _host : _guest) == attack
                        && !all.Exists(o => o != one && o.Again && Math.Abs(o.Began - one.Began) <= WalkAgainMs);
                }

                // Whether a walk begins again for the first time in a while.
                bool TurnedOnce(Shown one, List<Shown> alone) =>
                    (one.Clip.StartsWith("Run", StringComparison.Ordinal) || one.Clip.StartsWith("Walk", StringComparison.Ordinal))
                    && !alone.Exists(o => o != one && o.Again && Math.Abs(o.Began - one.Began) <= WalkAgainMs);

                // An enemy of the host's that turned away and back while the guest's game stood still in one long frame: both turns begin its walk anew, and the
                // guest can show neither (versus-match-chaos 2026-12-28_06-38-42, 159.5 s: 33 ms to the other side, a frame of 113 ms).
                bool TurnedInALongFrame(Shown one, List<Shown> alone)
                {
                    const int SendMs = 50;
                    return whose == "enemies" && alone.Exists(turn => turn.Again && (turn == one || one.Began >= turn.R.T && one.Began - turn.R.T <= ClipJoinMs)
                        && _guest.Feel("hitchMs").Exists(r => r.T >= turn.R.T && r.T - r.Num(1) <= turn.Began + SendMs));
                }

                // The game begins the walk of an enemy anew with each turn. The host's turned away and back between two messages, or within one frame: the side is
                // the same before and after, and only how far the walk is differs (versus-match-chaos 2026-12-28_07-10-44, 65.6 and 124.8 s: ghouls that went nearly
                // straight up). A new state begins it too, and that one a guest hears of.
                bool TurnedAndBack(Shown one)
                {
                    const int SendMs = 50;
                    if (whose != "enemies" || !(one.Clip.StartsWith("Run", StringComparison.Ordinal) || one.Clip.StartsWith("Walk", StringComparison.Ordinal))) return false;
                    if (_host.InOrder("est", body.Key[1..]).Exists(s => Math.Abs(s.T - one.Began) <= SendMs)) return false;
                    int i = host.IndexOf(one);
                    bool SameSide(int a, int b) => a >= 0 && b < host.Count && host[a].R.F[0] == host[b].R.F[0] && SideFlag(host[a]) == SideFlag(host[b]);
                    return SameSide(i - 1, i) || SameSide(i - 1, i + 1) && (IsShort(i) || AwayBetweenTwoMessages(i)) || i > 0 && SameSide(i - 2, i) && (IsShort(i - 1) || AwayBetweenTwoMessages(i - 1));
                    // Right below the next place of its way the game turns an enemy to and fro in each step (Entity.FaceTarget asks which x is the smaller), and the recorder does not see a run begin anew
                    // that has only just begun. So one such picture of a ghoul lasted 83 ms and was 0.02 far instead of 0.10, but it had looked away for half of that only, and no message told of it: all
                    // three guests showed the run to the one side (versus-match-chaos 2027-01-01_19-42-22, 31.2 s). What counts is how long it looked away from the side before and after it.
                    bool AwayBetweenTwoMessages(int k)
                    {
                        if (k < 1 || SideFlag(host[k - 1]) is not { } before || host[k].R.F.Length <= LeftField) return false;
                        double left = host[k].R.Num(LeftField);
                        return (host[k].R.T - host[k].Began) * (before ? 1 - left : left) <= SendMs;
                    }
                    // The part of the time that it was mirrored, since SIDES: the frame of the turn itself counts for the side before it. A knight below its target looked to the left for two frames,
                    // and 0.03 before that was another side than 0.00 after it (relic-kinds-2 2026-12-30_18-50-36, 123.4 s).
                    static bool? SideFlag(Shown p) => p.R.F.Length > LeftField ? p.R.Num(LeftField) > Mostly : null;
                    // Between two messages, or in one long frame of the host and the drawing after it (spells-lightning 2026-12-30_15-50-32, 291.5 s: 113 ms, with a frame of 101).
                    bool IsShort(int k) => host[k].GameMs <= SendMs || host[k].R.T - host[k].Began <= Math.Max(SendMs, _host.LongestFrame(host[k].Began, host[k].R.T) + UsualFrameMs);
                }

                // A minion that walks with its standing picture (the earth one has no other). The game begins it anew with each stop, also with one of a
                // single frame between two ways, which no message tells. Only while it goes along like that on both screens: their ways are
                // compared by themselves (chest-sync 2026-12-28_03-09-05, 53.2 s).
                bool StoppedForAMoment(Shown one) =>
                    whose == "helpers" && one.Clip.StartsWith("Idle", StringComparison.Ordinal) && (GoesStanding(_host, one, GoesUnits) && GoesStanding(_guest, one, GoesTooUnits)
                        || GoesStanding(_host, one, GoesTooUnits) && GoesStanding(_guest, one, GoesUnits));

                // The row of the second that it began in. One whose time is up within that second has none: then the one before tells
                // (helpers 2026-12-28_04-43-16, 132.1 and 403.5 s).
                bool GoesStanding(Recording game, Shown one, double units)
                {
                    var rows = game.InOrder("move", body.Key);
                    var second = rows.Find(r => r.T >= one.Began) ?? rows.LastOrDefault();
                    if (second == null || Math.Abs(second.T - one.Began) > MoveRowMs) return false;
                    // Its way with a standing picture. Before IDLERATE only a slide of more than 0.3 s without a break was told, and a minion that stops
                    // for a moment twice in a second has none (helpers 2026-12-28_05-20-47, 303.0 s).
                    return second.F.Length > StoodWayAt ? second.Num(StoodWayAt) >= units : second.Num(0) >= units && second.Num(5) > 0;
                }

                // In the slow motion of a signature a knight's flinch had come 8 ms of its 250 far in 378 ms, and a second blow began it anew. On the host the same blow did
                // so too, but its picture was still at the very beginning and the recorder saw nothing begin again (spells-chaos 2026-12-29_02-06-53, 188.2 s). Only
                // if the picture had not come further than one drawing, and the state began anew on the other screen as well.
                bool FrozeAtItsFirstDrawing(Shown one, bool onGuest) => whose != "enemies" && whose != "helpers" && one.Clip.StartsWith("Hurt", StringComparison.Ordinal)
                    && FrozeWithAPictureJustBegun(body.Key[1..], one.Began, onGuest, rule.WithinMs);

                bool BeganAnewAtItsFirstDrawing(Shown one, bool onGuest)
                {
                    if (whose != "enemies" || one.State is null or "") return false;
                    var before = (onGuest ? guest : host).FindLast(o => o != one && o.Began < one.Began);
                    if (before == null || before.Clip != one.Clip || before.GameMs > StillMs || before.From * one.WholeMs > StillMs || one.Began - before.R.T > ClipJoinMs) return false;
                    var states = (onGuest ? _host : _guest).InOrder("est", body.Key[1..]);
                    return states.Exists(s => s.F[0] == one.State && Math.Abs(s.T - one.Began) <= rule.WithinMs && states.FindLast(b => b.T < s.T)?.F[0] == one.State);
                }

                // An enemy that stands on the one it hunts steps over it and back in each step. The game turns it by which side that one is on, and each turn begins its picture anew
                // (Entity.PlayAnimOnFaceDirChange), so it stands at its first drawing. In play its reach stops it before that; the tests take the reach away (HarmlessEnemy). The host
                // does so by itself, so it is not our correction of its place. The host's turned faster than the recorder can tell, the guest's 20 times a second with the news (spells-chaos 2026-12-29_02-44-11, 197.4 and 199.3 s).
                // Or it turned so for the first 0.3 s and then walked on (moments-random 2026-12-28_22-57-42, 67.4 s). Only as long as the host's picture had stood, by what is missing of
                // its time, and as the news takes, and only if the host's enemy stayed in its place and looked both ways.
                bool TurnedToAndFro(Shown one, bool onGuest)
                {
                    if (whose != "enemies" || !onGuest) return false;
                    const int SendMs = 50, FrameMs = 17;
                    const double InItsPlace = 0.3; // three steps
                    var over = host.Find(o => o.Clip == one.Clip && o.Began <= one.Began - rule.WithinMs && o.R.T >= one.Began + rule.WithinMs);
                    if (over == null || over.WholeMs <= 0) return false;
                    double stood = over.GameMs - over.Rounds * over.WholeMs;
                    // A knight slid on for 0.2 s after a blow before it stood on its place, 0.42 in all, and then turned there for a second (spells-earth+fps120 2026-12-31_22-51-41, 205.0 s). So its place
                    // may also be the one where it stood at last: since before this very beginning, and it must have looked both ways there.
                    var places = Between(_host.InOrder("ene", body.Key[1..]), over.Began, over.Began + (long)stood).ToList();
                    var atLast = places;
                    while (atLast.Count > 1 && !Stays(atLast)) atLast = atLast.Skip(1).ToList();
                    bool Stays(List<Rec> all) => all.Max(r => r.Num(0)) - all.Min(r => r.Num(0)) <= InItsPlace && all.Max(r => r.Num(1)) - all.Min(r => r.Num(1)) <= InItsPlace;
                    // The guest draws what it heard in its next frame (moments-random 2026-12-29_16-41-53, 64.9 s: the seventh and last time, 5 ms later than that allowed).
                    // Or in a long frame of its own that had begun before that: what it heard meanwhile is in the picture after that one (moments-random 2026-12-30_20-39-04, 63.6 s: 111 ms, and the next frame took 25).
                    long latest = over.Began + (long)(stood + RoundTrip(one.Began)) + SendMs + FrameMs;
                    return stood > StillMs && (one.Began <= latest || _guest.InOneFrame(latest, one.Began - 2 * FrameMs))
                        && places.Count > 0 && (Stays(places) || atLast.Count > 1 && atLast[0].T < one.Began && atLast.Where(r => r.F.Length > 4).Select(r => r.F[4]).Distinct().Count() > 1)
                        && Between(_host.InOrder("ene", body.Key[1..]), over.Began - SampleMs, over.R.T).Where(r => r.F.Length > 4).Select(r => r.F[4]).Distinct().Count() > 1;
                }

                // At the end of its room the game lets a knight that hunts turn back and hunt again in every frame, for as long as the wizard stands out of reach. Each of those states begins the
                // walk anew, so on the host it stands at its first drawing and the recorder sees nothing begin again. The guest hears of the states 20 times a second and shows two or three
                // drawings between two of them (spells-water 2026-12-29_04-10-02, 136.3 s). Only for such a state of the host's, just heard of, with the same one two entries before it.
                bool BeganAnewWithEachState(Shown one, bool onGuest)
                {
                    if (whose != "enemies" || !onGuest) return false;
                    const int SendMs = 50, QuickMs = 40; // two frames
                    // A state that came a frame after the picture before began counts as that one's too, and is not told for this one (moments-random 2026-12-29_16-50-47, 246.8 s: two
                    // drawings, then the next state). So the state that the guest entered last, if that was just now.
                    var entered = _guest.InOrder("est", body.Key[1..]).FindLast(s => s.T <= one.Began);
                    string state = one.State != "" || entered == null || one.Began - entered.T > QuickMs ? one.State : entered.F[0];
                    if (state is not ("Chase" or "GoBack" or "Surround")) return false;
                    var states = _host.InOrder("est", body.Key[1..]);
                    int i = states.FindLastIndex(s => s.T <= one.Began && s.F[0] == state);
                    return i >= 2 && one.Began - states[i].T <= SendMs + RoundTrip(one.Began) + QuickMs + UsualFrameMs // drawn in the next frame (playthrough-earth 2026-12-30_08-59-33, 143.9 s: 102 ms)
                        && InTheNextFrame(states[i - 1].T, states[i].T) && InTheNextFrame(states[i - 2].T, states[i - 1].T)
                        && states[i - 1].F[0] != state && states[i - 1].F[0] is ("Chase" or "GoBack" or "Surround") && states[i - 2].F[0] == state;
                    // The host's frames of 42 and 48 ms made the next state come 48 and 52 ms after (moments-random 2026-12-30_16-17-16, 59.9 and 167.9 s).
                    bool InTheNextFrame(long from, long to) => to - from <= Math.Max(QuickMs, _host.LongestFrame(from, to) + UsualFrameMs);
                }

                // A test held the news of a state back (kinds "apart", "news", and "held"), and its attack goes on that much later, long after the news flows again: the last boss's second
                // stroke began again a second after his grab on both screens, 0.36 s later on the guest (attack-meets-4 2026-12-30_00-29-04, 30.6 s). Only in that very state, and only if the
                // picture began again as long after it on both.
                bool AsLongAfterAHeldState(Shown one, bool onGuest)
                {
                    const int FramesMs = 40, LongestHeldMs = 2500; // the same attack, and not one of another step: he makes that grab six times in this test (attack-meets-4 2026-12-30_11-24-05, 366.4 s)
                    string id = body.Key[1..];
                    Rec? In(Recording game, long t) => game.InOrder("est", id).FindLast(s => s.T <= t);
                    var there = (onGuest ? host : guest).FindAll(o => o.Again && o.Clip == one.Clip && In(onGuest ? _host : _guest, o.Began) is { } its
                        && In(onGuest ? _guest : _host, one.Began) is { } mine && its.F[0] == mine.F[0] && Math.Abs(its.T - mine.T) <= LongestHeldMs && Math.Abs(o.Began - its.T - (one.Began - mine.T)) <= FramesMs);
                    if (there.Count != 1) return false;
                    var (h, g) = onGuest ? (there[0], one) : (one, there[0]);
                    if (g.Began < h.Began || !(In(_guest, g.Began) is { } state)) return false;
                    return LateSinceAHeldState(id, In(_host, h.Began)!, state, FramesMs) && Math.Abs(g.Began - h.Began - (state.T - In(_host, h.Began)!.T)) <= FramesMs;
                }

                // A test lets the states of enemies begin so much later on the guest (kind "apart", "late"), and a picture that begins again with one does too. Only
                // if it does so on both screens, once on each about then, and no later than the test says beyond the limit.
                bool AsLateAsTheTest(Shown one, bool onGuest)
                {
                    if (whose != "enemies")
                        return body.Key[0] == 'w' && FallsLonger(body.Key[1..], one.Began) is double longer && PairWithin(longer + rule.WithinMs);
                    if (AsLongAfterAHeldState(one, onGuest)) return true;
                    var said = _guest.InOrder("apart").FindAll(r => r.Key == "late");
                    int at = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= one.Began);
                    if (at < 0 || at + 1 >= said.Count || said[at + 1].Num(1) != 0 || one.Began > said[at + 1].T && !HeldUntilThen(said[at], said[at + 1])) return false;
                    return PairWithin(said[at].Num(0) + rule.WithinMs);

                    // The test holds the state, and its picture is drawn a frame later. By then the test can have said that it is over: a laser orb's Idle began 17 ms before that
                    // and its picture 1 ms after it (attack-meets-2 2026-12-29_12-35-53, 357.1 s). Only if this very state was held (kind "held") before the end, for no longer than said.
                    bool HeldUntilThen(Rec from, Rec to)
                    {
                        const int TwoFramesMs = 40;
                        if (one.State == "" || one.AfterState < 0 || one.AfterState > TwoFramesMs) return false;
                        long began = one.Began - one.AfterState;
                        return _guest.InOrder("held", body.Key[1..]).Any(h => h.F[0] == one.State && h.T >= from.T && h.T <= to.T && began >= h.T && began - h.T <= from.Num(0) + StillMs);
                    }

                    bool PairWithin(double most)
                    {
                        List<Shown> Near(List<Shown> all) => all.FindAll(o => o.Again && o.Clip == one.Clip && Math.Abs(o.Began - one.Began) <= most);
                        var there = Near(onGuest ? host : guest);
                        return there.Count == 1 && Near(onGuest ? guest : host).Count == 1 && (onGuest ? one.Began >= there[0].Began : there[0].Began >= one.Began);
                    }
                }

                // The second of two like states of the host's a frame or two apart was held, the first was not. The host's picture had only begun when it began anew, and the recorder saw nothing.
                bool TornByTheTest(Shown one, bool onGuest)
                {
                    const int TwoFramesMs = 40;
                    return whose == "enemies" && onGuest && one.State != "" && one.AfterState is >= 0 and <= TwoFramesMs
                        && FirstOfTwoTornByTheTest(body.Key[1..], one.State, one.Began - one.AfterState) is { } first
                        && host.Exists(o => o.Again && o.Clip == one.Clip && Math.Abs(o.Began - first.T) <= TwoFramesMs);
                }

                // The guest's game had frames of 0.1 s and more for a while, and the state with which the picture begins again came that much later there: a super blob's second
                // jump, 358 ms (attack-meets 2026-12-28_16-14-50, 98.0 s). No more over the limit than the longest of those frames.
                bool LateInLongFrames(Shown one, bool onGuest)
                {
                    // Also a helper, which has the same state again each second: then the host's before it counts, not the nearest. The recorder of the guest had waited 0.79 s for the disk
                    // (helpers-1 2026-12-30_08-36-42, 110.5 s).
                    const int TwoFramesMs = 40;
                    bool helper = whose == "helpers";
                    // A mimic that waits as a chest shakes by the host's word, in one state all the while: the guest was in a frame of 514 ms as it came, and shook 379 ms later
                    // (store-stock 2026-12-30_21-08-39, 40.4 s).
                    bool shakes = whose == "enemies" && one.Clip == "Shake" && Body(one).Item1.StartsWith("MimicEnemy", StringComparison.Ordinal);
                    string StateOf(Shown o, bool ofGuest)
                    {
                        if (shakes) return (ofGuest ? _guest : _host).InOrder("est", body.Key[1..]).FindLast(s => s.T <= o.Began)?.F[0] is "Idle" ? "Idle" : "";
                        if (!helper && !ofGuest && AfterOneDrawing(o)) return _host.InOrder("est", body.Key[1..]).FindLast(s => s.T <= o.Began + ClipJoinMs)?.F[0] ?? ""; // Plays gives the state to that drawing
                        if (!helper) return o.State ?? "";
                        var game = ofGuest ? _guest : _host; // the first of them: a frame later it follows its wizard again
                        return game.InOrder("hst", body.Key).Find(s => s.T >= o.Began - TwoFramesMs && game.NotAfter(s.T, o.Began))?.F[0] ?? "";
                    }
                    string state = StateOf(one, onGuest);
                    if (whose != "enemies" && !helper || state == "") return false;
                    var there = Nearest(!onGuest, one);
                    if (there == null || !ReferenceEquals(Nearest(onGuest, there), one)) return false;
                    var (h, g) = onGuest ? (there, one) : (one, there);
                    return g.Began > h.Began && g.Began - h.Began - rule.WithinMs <= _guest.LongestFrame(h.Began, g.Began);
                    // Between two strikes of a knight lies one drawing of another picture. The guest's was lost in its long frame, so there the strike began again, and on the host it was a new
                    // picture (helpers-4 2026-12-30_22-51-35, 69.4 s: 0.5 s in which both games stood still). Only one before the guest's: the next strike, 0.96 s on, was nearer.
                    bool AfterOneDrawing(Shown o)
                    {
                        int i = host.IndexOf(o);
                        return i > 1 && whose == "enemies" && host[i - 1].R.T - host[i - 1].Began <= StillMs && host[i - 2].Clip == o.Clip && o.Began - host[i - 1].R.T <= TwoFramesMs
                            && host[i - 1].Began - host[i - 2].R.T <= TwoFramesMs;
                    }
                    Shown? Nearest(bool onGuests, Shown to) => (onGuests ? guest : host).FindAll(o => (o.Again || !onGuests && o.Began <= to.Began && AfterOneDrawing(o)) && o.Clip == one.Clip && StateOf(o, onGuests) == state
                        && (!helper || (onGuests ? o.Began >= to.Began : o.Began <= to.Began))).OrderBy(o => Math.Abs(o.Began - to.Began)).FirstOrDefault();
                }

                // attack-meets keeps a boss still on the host until its attack begins, and says so (kind "apart", "still"). He rests, and his copy goes on
                // to the next pose when the first is over (2026-12-28_16-14-50, 556.0 s: the earth boss flexed once more).
                bool StoodStillOnTheHost(Shown one)
                {
                    return whose == "enemies" && _guest.InOrder("est", body.Key[1..]).FindLast(s => s.T <= one.Began)?.F[0] == "Idle"
                        && KeptStillOnTheHost(body.Key[1..], one.Began, rule.WithinMs);
                }

                // Between two ways and its attack an enemy can rest for a single frame, and the rest begins its hovering picture anew: no time passes in that drawing. A rest so short is
                // not told, and the copy goes from the same picture into the same attack (attack-meets-4 2026-12-30_16-23-56, 42.6 s: a laser orb, 23 ms). Only if the copy's
                // next state is what followed on the host, and its picture lasted until then.
                bool RestedForOneDrawing(Shown one, List<Shown> others)
                {
                    const int TwoFramesMs = 40;
                    if (whose != "enemies" || one.GameMs > 0 || !OneDrawing(one, _host)) return false;
                    var its = _host.InOrder("est", body.Key[1..]);
                    int rest = its.FindLastIndex(s => _host.NotAfter(s.T, one.Began) && s.F[0] == "Idle");
                    if (rest < 0 || rest + 1 >= its.Count || one.Began - its[rest].T > StillMs || Math.Abs(its[rest + 1].T - one.R.T) > StillMs) return false;
                    var next = _guest.InOrder("est", body.Key[1..]).Find(s => s.T >= its[rest].T);
                    return next != null && next.F[0] == its[rest + 1].F[0]
                        && others.Exists(o => o.Clip == one.Clip && o.Began <= one.Began - rule.WithinMs && Math.Abs(o.R.T - next.T) <= TwoFramesMs);
                }

                // The other screen showed the same picture all through, or (a helper, whose pictures no sample tells) never.
                void Alone(Shown one, List<Shown> others, List<Shown> alone, bool glimpse, bool onGuest)
                {
                    if (glimpse || !Judged(one)) return;
                    string screen = onGuest ? "guest" : "host", other = onGuest ? "host" : "guest";
                    if (one.Again && !(LengthOf(one) <= StillMs) && others.Exists(o => o.Began <= one.Began - rule.WithinMs && o.R.T >= one.Began + rule.WithinMs) && !By(one.R, SetOnByAquaBeam(one, onGuest)) && !By(one.R, SetBackByShockNet(one, onGuest)) && !By(one.R, BeganAgainUnseen(body.Key, one, others, onGuest)) && !By(one.R, !onGuest && RestedForOneDrawing(one, others))
                        && !By(one.R, (onGuest ? host : guest).FindAll(o => o.Again && o.Clip == one.Clip && Math.Abs(o.R.Num(1) - one.R.Num(1)) < 0.05 && PutBackLateInSlowMotion(body.Key, onGuest ? o : one, onGuest ? one : o)).Count == 1, "PutBackLateInSlowMotion")
                        && !By(one.R, StrokePutOffBySlowMotion(body.Key, one, onGuest ? guest : host, onGuest ? host : guest, onGuest), "PutOffBySlowMotion"))
                    {
                        if (onGuest) sum.AgainOnGuest++; else sum.AgainOnHost++;
                        if (rule.JudgeAgain && !By(one.R, OneMoreStrokeAsItsLightningEnded(one, onGuest ? guest : host, others)) && !By(one.R, StrokePutBackToItsHalf(body.Key, one, onGuest ? guest : host, onGuest ? host : guest)) && !By(one.R, HeldAtItsHalf(body.Key, one, onGuest ? guest : host, onGuest ? host : guest)) && !By(one.R, (onGuest ? guest : host).Exists(o => o != one && o.Began < one.Began && SetToItsArrowsAfterALongFrame(body.Key, o, one, onGuest ? host : guest, onGuest ? _guest : _host, out _)), "SetToItsArrowsAfterALongFrame") && !By(one.R, HeldAnewAfterALongFirstDrawing(body.Key, one, onGuest ? guest : host, onGuest ? host : guest, onGuest)) && !By(one.R, BeganAnewAtItsFirstDrawing(one, onGuest)) && !By(one.R, FrozeAtItsFirstDrawing(one, onGuest)) && !By(one.R, TurnedToAndFro(one, onGuest)) && !(!onGuest && By(one.R, BeganAgainAsItTurnedEachTime(body.Key, one, others))) && !By(one.R, BeganAnewWithEachState(one, onGuest)) && !By(one.R, AsLateAsTheTest(one, onGuest)) && !By(one.R, TornByTheTest(one, onGuest)) && !By(one.R, BeganAgainAsItStoodAnew(body.Key, one.Clip, one.Began, onGuest)) && !By(one.R, LateInLongFrames(one, onGuest)) && !(onGuest && By(one.R, BeganAgainAfterTheHostStoodStill(one, host))) && !By(one.R, FlinchedAtTheSameBlow(one, others, onGuest)) && !By(one.R, PutOnLateInLongFrames(body.Key, one, host, guest, onGuest, rule.WithinMs)) && !By(one.R, FlinchedAnewInLongFrames(body.Key, one, others, onGuest)) && !(onGuest && By(one.R, StoodStillOnTheHost(one))) && !By(one.R, TurnedOnce(one, alone)) && !By(one.R, StoppedForAMoment(one)) && !(!onGuest && whose == "helpers" && By(one.R, BegunByAStateBetweenTwoSendings(body.Key, one.Began, rule.WithinMs))) && !(!onGuest && (By(one.R, TurnedInALongFrame(one, alone)) || By(one.R, TurnedAndBack(one)))) && !(onGuest && own && By(one.R, SteppedBackInASlowedArm(body.Key, one, others))) && !By(one.R, SteppedBackAfterALongFrame(one, others, onGuest ? _guest : _host, rule.WithinMs)))
                            Report("pic", one.Began, $"{Whose(body.Key, one.Began)}: the picture {one.Clip} began again on the {screen}, on the {other} it went on{StatesOf(body.Key, one.Began, one.R.T)}");
                    }
                    if (whose != "helpers" || one.R.T - one.Began < 2 * rule.WithinMs) return;
                    if (others.Exists(o => o.Began <= one.R.T + rule.WithinMs && o.R.T >= one.Began - rule.WithinMs)) return;
                    if (onGuest) sum.OnlyGuest++; else sum.OnlyHost++;
                    // One that its time or its end cut off has no record. With a later one it was there all the while.
                    if (rule.JudgeHelpers || !onGuest && guest.Exists(g => g.Began >= one.R.T + rule.WithinMs))
                        Report("pic", one.Began, $"{Whose(body.Key, one.Began)}: the {screen} shows the picture {one.Clip} for {Words.Sec(one.R.T - one.Began)}, the {other} never does{StatesOf(body.Key, one.Began, one.R.T)}");
                }
            }

            double? LengthOf(Shown p) => lengths.TryGetValue(Body(p), out double ms) ? ms : null;
            (string, string) Body(Shown p) => (p.R.Key[0] switch { 'w' => "wizard", 'e' => _hostSpawns[p.R.Key[1..]].FirstOrDefault()?.F[0] ?? p.R.Key, _ => p.R.Key }, p.Clip);
            bool Judged(Shown p) => Time.Steady(p.Began, rule.WithinMs) && !NearChange(p.Began);
            // The picture of a state that begins in a long frame comes in the next one.
            double LongFrames(Shown h, Shown g) =>
                Math.Max(LongFrame(_host, h), LongFrame(_guest, g));
            // The recorder writes a frame down as it ends, a few ms after the picture of that very frame (versus-match-chaos 2026-12-28_07-48-49, 137.1 s).
            // Two of them one after the other hold it up for as long as both: a portal took two wizards along, and the guest had frames of 148 and 144 ms from then on
            // (playthrough 2026-12-30_14-26-02, 530.0 s: 222 ms, on the host 17).
            static double LongFrame(Recording game, Shown p) =>
                Math.Max(game.LongestFrame(p.Began - p.AfterState, p.Began), game.HeldUpInAll(p.Began - p.AfterState, p.Began));
            // A picture that is put up in a long frame is as far on by the end of it as the whole frame was long, and nobody sees it before: twenty small blobs
            // came out of others in one of 115 ms, some at its beginning and some at its end, and all their pictures were 77 ms on as they were first
            // seen (attack-meets 2026-12-28_04-33-27, 88.1 s). Only the frame in which the state began, and no more than it was long.
            // Of a helper no states are recorded. The picture before it was there in the frame before, so it is that frame in which it came
            // (helpers 2026-12-28_06-17-01, 65.0 s: 56 ms on after a frame of 107 ms). Or a helper came in that frame (kind "min", which has numbers of its own;
            // playthrough-air 2026-12-28_10-42-22, 800.3 s: 102 ms on after a frame of 99 ms).
            // Made in the frame before the long one its picture has gone on by all of that as it is first drawn: two wind minions came 0.7 ms before one of 81 ms
            // (spells-air 2026-12-29_13-29-29, 247.3 s: 64 ms on). As for enemies, no more than one frame.
            // Both beginnings are written to the hundredth, so the way between them is known to a hundredth of the picture's length: fourteen blobs were 0.16 of 517 ms
            // on after a frame of 81.91 ms, which makes 82.7 (attack-meets-1 2026-12-28_18-11-44, 99.0 s). "start" is the least that it can have been.
            // The recorder writes a picture down as the frame after the long one ends: 22 ms later, as many blows were shown in it (spells-water 2026-12-30_10-07-34, 107.3 s: 0.35 of 450 ms
            // on after a frame of 189 ms).
            bool FirstSeenAfterALongFrame(Shown h, Shown g, double start)
            {
                var (on, game) = h.From > g.From ? (h, _host) : (g, _guest);
                if (on.R.Key[0] == 'h')
                    return on.Follows && start <= game.LongFrameToldAt(on.Began, StillMs) || game.Feel("hitchMs").Exists(r => start <= r.Num(1) + (on.Follows ? 0 : StillMs) && (Math.Abs(r.T - on.Began) <= StillMs || r.T < on.Began && game.AtMostAFrame(r.T, on.Began))
                        && (on.Follows || game.InOrder("min").Exists(m => m.T <= on.Began && m.T >= r.T - r.Num(1) - StillMs)));
                if (WokenInALongFrame(on, game, start)) return true;
                if (h.AfterState < 0 || g.AfterState < 0 || h.State != g.State && !(on == h ? DrawnAsItsStateWasOver(g, _guest, h.State) : DrawnAsItsStateWasOver(h, _host, g.State))) return false;
                long state = on.Began - on.AfterState;
                // A crowd that comes at once makes the game write on for a while after the long part of that frame, and the next one is slow too: ten small blobs were first drawn 39 ms after it,
                // and 16 of those belong to it (attack-meets-3 2026-12-30_18-53-53, 105.3 s). As for helpers, no more than one frame after its end, and only the first picture of all.
                // The halt can come in the middle of such a crowd: of 22 small blobs of one frame of 139 ms nine were made before the 107 ms in which the computer stood still and thirteen after it, and
                // the next picture put all of them on alike (attack-meets-3 2027-01-01_06-28-06, 104.9 s). So a first picture may also belong to what was written on after the halt without a break.
                return game.Feel("hitchMs").Exists(r => start <= r.Num(1)
                    && (Math.Abs(r.T - on.Began) <= StillMs || on.IsFirst && r.T < on.Began && game.AtMostAFrame(game.WroteOnUntil(r.T), on.Began)) && (state <= r.T || on.IsFirst && state <= game.WroteOnUntil(r.T)) && (state >= r.T - r.Num(1) - StillMs
                        // The state came with another long frame just before it: three small blobs that a big one left, 65 ms and then 126 (playthrough-lightning 2026-12-30_15-21-53, 756.9 s).
                        || on.AfterState - game.HeldUpInAll(state, on.Began) <= StillMs));
            }
            // Two dozen small blobs were made stunned in one frame of 165 ms on the host and one of 221 ms on the guest. There that stun was over in the next frame, the first that drew them, so their
            // picture of it lasted for that one drawing and seemed to belong to the state after it (attack-meets-3 2026-12-31_18-47-59, 105.5 s: 0.47 and 0.00). Only the first picture of all.
            bool DrawnAsItsStateWasOver(Shown one, Recording its, string state)
            {
                var states = its.InOrder("est", one.R.Key[1..]);
                int now = states.FindLastIndex(s => s.T <= one.Began + ClipJoinMs);
                return one.R.Key[0] == 'e' && one.IsFirst && one.GameMs <= StillMs && now > 0 && states[now - 1].F[0] == state && Math.Abs(states[now].T - one.Began) <= StillMs;
            }
            // An enemy that is woken has its first picture then, whatever its state (playthrough-air 2026-12-28_11-33-23, 290.4 s: an orb, 58 ms on after a frame of 74 ms).
            // The picture goes on by the length of the frame before, and that is told as the next one begins. The frame's own row is put back to its end (AsTheyEnded), and what the game did before it woke
            // the enemy lay between the two: 29 and 21 ms (versus-match-chaos 2027-01-01_06-52-30, 72.6 s, and 06-51-27, 98.6 s: ghouls, 96 and 118 ms on after frames of 117 and 139).
            bool WokenInALongFrame(Shown on, Recording game, double start) => on.R.Key[0] == 'e'
                && game.InOrder("wake", on.R.Key[1..]).Exists(w => Math.Abs(w.T - on.Began) <= StillMs
                    && (start <= game.LongFrameToldAt(w.T, StillMs) || game.Feel("hitchMs").Exists(r => start <= r.Num(1) && Math.Abs(r.T - w.T) <= StillMs)));
            // What a helper did meanwhile on both screens, so that the row says it. The states of wizards and enemies are compared by themselves.
            string StatesOf(string key, long from, long to)
            {
                if (key[0] != 'h' || _host.InOrder("hst", key).Count == 0 && _guest.InOrder("hst", key).Count == 0) return "";
                string On(Recording game)
                {
                    var all = game.InOrder("hst", key);
                    var told = all.FindAll(s => s.T > from - 500 && s.T <= to);
                    if (all.FindLast(s => s.T <= from - 500) is { } before) told.Insert(0, before);
                    return told.Count == 0 ? "none" : string.Join(", ", told.Take(8).Select(s => $"{s.F[0]} {Clock(s.T)}")) + (told.Count > 8 ? ", ..." : "");
                }
                return $" (its states: host {On(_host)}; guest {On(_guest)})";
            }
            string Whose(string key, long t) => key[0] == 'h' ? $"helper {key[1..]}" : Entity(key, t);
        }

        // The same step, seen as late as a long frame of that game lasted: it ran on past that point meanwhile. The other screen's picture had begun so long before the step only by that
        // (held-casts 2026-12-29_16-13-29, 31.7 s: a frame of 309 ms on the host just after the cast had begun). Only the first drawing after the frame.
        private static bool SteppedBackAfterALongFrame(Shown one, List<Shown> others, Recording game, double withinMs)
        {
            const int NextFrameMs = 60;
            if (one.R.Key[0] != 'w' || !one.Clip.StartsWith("Charge", StringComparison.Ordinal)) return false;
            return game.Feel("hitchMs").Exists(f => f.T <= one.Began && one.Began - f.T <= NextFrameMs
                && others.Exists(o => o.Clip == one.Clip && o.R.T >= one.Began && o.Began > one.Began - f.Num(1) - withinMs));
        }

        // A charge grows to a point of its picture and steps a little back to the one that it holds, on every screen. held-casts raises the arm
        // of the guest's own wizard slowly until the second press and says so (kind "apart"): the step then comes later there. Only the step
        // that the host took too, to the same place, earlier in the same cast. Its picture had run on by less than the recorder tells (0.02) at 120 pictures a second, so no
        // step was seen there: but it stood at that very place, where only the game puts it (held-casts+fps120 2026-12-31_14-37-24, 44.1 s, and 08-57-12, 29.6 s).
        private bool SteppedBackInASlowedArm(string key, Shown shown, List<Shown> host)
        {
            const int CastMs = 1000, FrameOfStateMs = 50, HeldMs = 200;
            const double SamePlace = 0.02, Rounded = 0.005;
            if (!shown.Clip.StartsWith("Charge", StringComparison.Ordinal)) return false;
            var said = _guest.InOrder("apart").LastOrDefault(r => r.Key == "arm" && "w" + r.Num(0).ToString("0") == key && r.T <= shown.Began);
            if (said == null || shown.Began - said.T > CastMs) return false;
            var state = _guest.InOrder("wst", key.Substring(1)).LastOrDefault(r => r.T <= shown.Began);
            return state != null && said.T >= state.T - FrameOfStateMs
                && host.Exists(h => (h.Again || StoodThere(h)) && h.Began >= state.T - FrameOfStateMs - _rules["wst"].WithinMs && h.Began <= shown.Began && (StoodThere(h) || Math.Abs(h.From - shown.From) <= SamePlace));

            bool StoodThere(Shown h) => h.Clip == shown.Clip && h.From < shown.From - SamePlace && Math.Abs(h.R.Num(2) - shown.From) <= Rounded && h.GameMs - (h.R.Num(2) - h.From) * h.WholeMs >= HeldMs;
        }

        // As the fire boss begins his combo he plays Dash from 0, and each step of physics sets it to 0.5 while he runs. Whether one falls before the first drawing
        // is up to each game (attack-meets 2026-12-28_10-19-07, 576.6 s). Only there, in that attack on both screens, and only where 0 was a single drawing.
        private bool SetOnByFireCombo(string key, Shown host, Shown guest)
        {
            const double SetTo = 0.5, Rounded = 0.005;
            const string Combo = "FireBossFireCombo";
            var (first, set) = host.From < guest.From ? (host, guest) : (guest, host);
            bool Runs(Recording game, Shown one) => game.InOrder("est", key[1..]).FindLast(s => s.T <= one.Began)?.F[0] == Combo;
            return key[0] == 'e' && host.Clip == guest.Clip && host.Clip.StartsWith("Dash", StringComparison.Ordinal) && first.From <= Rounded
                && Math.Abs(set.From - SetTo) <= Rounded && first.R.Num(3) <= StillMs && Runs(_host, host) && Runs(_guest, guest);
        }

        // attack-meets lets one attack wind up longer on the guest, and says for how long (kind "apart"). Without that time it must be as long as the host's.
        private bool WoundUpSlower(string key, Shown host, Shown guest, double limit)
        {
            const int FrameOfStateMs = 50;
            var said = _guest.InOrder("apart").Find(r => r.Key == "windup" && "e" + r.Num(0).ToString("0") == key && Math.Abs(guest.Began - r.T) <= FrameOfStateMs);
            return said != null && Math.Abs(host.GameMs - (guest.GameMs - said.Num(1))) <= limit;
        }

        // attack-meets (FireBoss-line-slides-first) lets the fire boss dash 0.4 s longer on the host and 0.2 s late on the guest, so that his copy slides first, and says so (kind "apart",
        // "step"). So the host's dash is 0.2 s longer by the test alone: 944 and 1156 ms, 944 and 1143, 926 and 1147 in three runs (attack-meets-2 2026-12-31_04-12-23, 231.1 s), where 729 and
        // 745 are usual. That sat on the limit of 200. Only his first dragon line after the word, and only if no more than two frames are left without what the test does.
        private bool DashesApartByTheTest(string key, Shown host, Shown guest)
        {
            const int HostsLongerMs = 400, GuestsLaterMs = 200, FramesMs = 40, WithinMs = 5000;
            if (key[0] != 'e' || guest.In != "FireBossDragonLine" || host.In != guest.In || guest.Clip != "Dash" || PrefabOf(key[1..], guest.Began) != "FireBoss") return false;
            var said = _guest.InOrder("apart").FindLast(r => r.Key == "step" && r.F.Length > 2 && r.F[1] == "1" && r.T <= guest.Began);
            if (said == null || said.F[2] != "the fire boss dashes late and slides early" || guest.Began - said.T > WithinMs) return false;
            if (_guest.InOrder("est", key[1..]).FindAll(s => s.F[0] == guest.In && s.T >= said.T && s.T <= guest.R.T).Count != 1) return false;
            return Math.Abs(host.GameMs - HostsLongerMs - (guest.GameMs - GuestsLaterMs)) <= FramesMs;
        }

        // stun-edge plays one stun slower on the guests' screens, and says from when until when (kind "apart"). Only a stun that lies within.
        private bool SlowedByTheTest(string key, Shown shown, bool slower)
        {
            if (!slower || key[0] != 'w' || shown.Clip != "Hurt") return false;
            var said = _guest.InOrder("apart").FindAll(r => r.Key == "stun" && "w" + r.Num(0).ToString("0") == key);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= shown.Began);
            return begin >= 0 && begin + 1 < said.Count && said[begin + 1].Num(1) == 0 && shown.R.T <= said[begin + 1].T;
        }

        // cast-back plays a guest's cast at a tenth of its speed on the host's screen, so that the blow comes before the throw, and cast-cut the host's
        // on the guest's (cast-back-versus 2026-12-28_11-08-46, 16.1 s). That screen says from when until when. Only a picture of it that lies within.
        private bool CastSlowedByTheTest(string key, Shown host, Shown guest, bool guestIsSlower)
        {
            const int FrameMs = 50; // the test and the recorder do not look at the same moment of a frame
            if (key[0] != 'w') return false;
            var (game, shown) = guestIsSlower ? (_guest, guest) : (_host, host);
            var said = game.InOrder("apart").FindAll(r => r.Key == "cast" && "w" + r.Num(0).ToString("0") == key);
            int begin = said.FindLastIndex(r => r.Num(1) == 1 && r.T <= shown.Began + FrameMs);
            return begin >= 0 && begin + 1 < said.Count && said[begin + 1].Num(1) == 0 && shown.R.T <= said[begin + 1].T + FrameMs;
        }

        // One that was there for a single frame between two others, and only on this screen: nobody sees it, and it must not take the partner of the next one.
        // A boss that turned to one side for a frame (attack-meets 2026-12-28_03-37-30, 414.8 s), a standing picture between two attacks (148.3 s).
        // Several of them close together are a flicker, which one does see. Those stay.
        // One that both screens show is the other's partner. A fist that turned to the other side stood at 0.20 for one frame on both and then began anew; one glimpse more elsewhere,
        // and the guest's was taken away and not the host's, which then took the partner of the next one (moments-random 2026-12-29_14-07-22, 140.8 s).
        private static void WithoutGlimpses(List<Shown> here, List<Shown> there, Recording theirs, int withinMs)
        {
            foreach (var one in here.FindAll(o => IsLoneGlimpse(o, here) && !HasItsLike(o, here, there, theirs, withinMs)).OrderBy(p => p.R.T - p.Began).ToList())
                if (here.Count > there.Count) here.Remove(one);
        }

        private const int LikeWithinMs = 50; // three frames
        // There the frame can be a long one: 73 ms beside 17 here (spells-lightning 2026-12-29_18-17-40, 139.0 s). It is still one drawing.
        // A swing that is held stands where it begins for one drawing and then goes to 0. With that on both screens the two belong together however late the guest is, within the
        // limit for pictures (soak-coop-3p 2026-12-29_22-02-08, 640.3 s: 61 ms). In a frame of 52 ms it still has not moved in the game's time (251.5 s).
        private static bool HasItsLike(Shown one, List<Shown> here, List<Shown> there, Recording theirs, int withinMs) =>
            GoesBackAtOnce(one, here) && there.Exists(t => Math.Abs(t.Began - one.Began) <= withinMs && Math.Abs(t.From - one.From) < 0.02 && t.GameMs <= StillMs && OneDrawing(t, theirs) && GoesBackAtOnce(t, there)) ||
            EndedBetween(there, one.R.T - LikeWithinMs - StillMs, one.R.T + LikeWithinMs + StillMs + (long)theirs.LongestFrame(one.Began, one.R.T)).Any(t => OneDrawing(t, theirs) && Math.Abs(t.From - one.From) < 0.02 && Math.Abs(t.Began - one.Began) <= LikeWithinMs);

        // One without any time of the game was there for a single drawing, however long that was (soak-coop-3p 2026-12-30_08-35-52, 981.9 s: 26 ms).
        // A frame of 26 or 33 ms is not told as a slow one, but the longest of each tenth of a second is on record (the same run, 438.9 s and 640.3 s).
        private static bool OneDrawing(Shown one, Recording game) => one.GameMs == 0 && one.R.T - one.Began <= LikeWithinMs || game.AtMostAFrame(one.Began, one.R.T) || one.R.T - one.Began <= game.LongestFrame(one.Began, one.R.T);

        private static bool GoesBackAtOnce(Shown one, List<Shown> ofItsClip) =>
            one.R.Key[0] == 'w' && one.From > 0.005 && RestartOf(one, ofItsClip) is { From: <= 0.005 };

        // A cast sets its wizard's picture going and the game starts it anew a moment later: a signature that is held sets it on to 0.3. Both can fall into one
        // frame on one screen and into two on another, which then has drawn the first picture once (spells-lightning 2026-12-28_12-39-13, 81.6 s: GroundSlam,
        // the guest's own wizard). Without this the single drawing took the partner of the picture that followed it.
        private static bool DrawnOnceBeforeItsRestart(Shown one, List<Shown> ofItsClip) =>
            one.R.Key[0] == 'w' && one.From < 0.005 && one.GameMs <= StillMs && ofItsClip.Exists(o => o != one && Math.Abs(o.Began - one.R.T) <= 1);

        // Two drawings here and three there, and then both go on from the same place: each piece has its partner (soak-coop-3p 2026-12-29_22-02-08, 1354.3 s, Shock Nova:
        // 32 ms on the guest and 72 on the host, then 0.30 on both). The piece of 32 ms alone was taken away, and its restart took the partner of the first.
        private static bool RestartAlike(Shown h, List<Shown> hs, Shown g, List<Shown> gs) =>
            h.From < 0.005 && g.From < 0.005 && RestartOf(h, hs) is { } there && RestartOf(g, gs) is { } here && Math.Abs(there.From - here.From) < 0.02;

        private static Shown? RestartOf(Shown one, List<Shown> ofItsClip) => ofItsClip.Find(o => o != one && o.Began > one.Began && Math.Abs(o.Began - one.R.T) <= StillMs);

        private static bool IsLoneGlimpse(Shown one, List<Shown> ofItsClip) =>
            one.R.T - one.Began <= StillMs
            && !EndedBetween(ofItsClip, one.R.T - WalkAgainMs - StillMs, one.R.T + WalkAgainMs + StillMs).Any(o => o != one && o.R.T - o.Began <= StillMs && Math.Abs(o.Began - one.Began) <= WalkAgainMs);

        // Pictures stand in the order in which they ended.
        private static IEnumerable<Shown> EndedBetween(List<Shown> all, long from, long to)
        {
            int lo = 0, hi = all.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (all[mid].R.T < from) lo = mid + 1; else hi = mid;
            }
            for (; lo < all.Count && all[lo].R.T <= to; lo++) yield return all[lo];
        }

        private static List<Shown> Plays(Recording game, List<Rec> rows)
        {
            var all = rows.OrderBy(r => r.T).Select(r => new Shown(r)).ToList();
            var states = all.Count == 0 || all[0].R.Key[0] == 'h' ? new List<Rec>() : game.InOrder(all[0].R.Key[0] == 'w' ? "wst" : "est", all[0].R.Key[1..]);
            int s = -1, last = -1; // last: the state of the picture before
            if (all.Count > 0) all[0].IsFirst = true;
            for (int i = 0; i < all.Count; i++)
            {
                // Its time is counted from frame to frame, but the record is written at the end of the work of its last frame, which can be long.
                // The picture before it was over when that was written down.
                if (i > 0 && all[i].Began > all[i - 1].R.T && all[i].Began - all[i - 1].R.T <= ClipJoinMs + game.LongestFrame(all[i].R.T, all[i].R.T + FrameWrittenMs))
                    all[i].Began = all[i - 1].R.T;
                all[i].Follows = i > 0 && Math.Abs(all[i].Began - all[i - 1].R.T) <= ClipJoinMs;
                all[i].Again = i > 0 && all[i - 1].R.F[0] == all[i].R.F[0] && Math.Abs(all[i].Began - all[i - 1].R.T) <= ClipJoinMs;
                // The recorder writes down the state at once, and the picture as the frame shows it.
                while (s + 1 < states.Count && states[s + 1].T <= all[i].Began + ClipJoinMs) s++;
                if (i > 0 && s >= 0 && s == last && all[i].Clip != all[i - 1].Clip && all[i].Began - all[i - 1].R.T <= ClipJoinMs)
                    (all[i - 1].Next, all[i - 1].In) = (all[i].Clip, states[s].F[0]);
                last = s;
                if (s < 0) continue;
                long after = Math.Max(0, all[i].Began - states[s].T);
                // Only the first one of a state belongs to its beginning.
                if (after > StateToClipMs || (i > 0 && all[i - 1].Began + ClipJoinMs >= states[s].T)) continue;
                (all[i].State, all[i].AfterState) = (states[s].F[0], after);
            }
            return all;
        }
    }
}
