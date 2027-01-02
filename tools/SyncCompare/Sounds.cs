using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // What a player hears (WolMultiplayer/Diagnostics/SoundRecorder.cs). A sound is recorded also where it is too far away to be heard, so it does not
    // matter that every player hears from the middle of their own screen. Recordings from before have none of it.
    internal sealed partial class Comparer
    {
        // The guest hears its own action at once and the host's word of it a round trip later. Two so close together at one place, where the host had
        // no such two, are one sound played twice.
        internal const int TwiceMs = 400;
        private const double SamePlace = 1.5;

        private void Warn(long t, string text) => Warnings.Add($"{text} (first at {Clock(t)})");

        // The ice of a wizard is over by itself after half a second. The host's next blow came 50 ms before that and found it frozen; on the guest both fell into one long frame, which ended the ice
        // first: it broke, and the blow froze the wizard again in the next picture (rehearsal of ground-aims 2027-01-01_09-06-05, 366.0 s, a frame of 84 ms). Only if the host's blow came within that frame
        // and into the ice, and if the guest's wizard was frozen before and again at once.
        private bool IceThatWasOverInTheFrameOfTheNextBlow(string name, Rec sound)
        {
            const int SameFrameMs = 34;
            if (name != "IceBreak") return false;
            double held = _guest.LongFrameToldAt(sound.T, SameFrameMs); // the game goes on by its length in the picture after it
            if (held <= 0) return false;
            return _guest.Of("wst").Where(r => r.F[0] == "Idle" && Math.Abs(r.T - sound.T) <= SameFrameMs).Any(thawed =>
            {
                var here = _guest.InOrder("wst", thawed.Key);
                int i = IndexIn(here, thawed);
                if (i < 1 || i + 1 >= here.Count || here[i - 1].F[0] != "Frozen" || here[i + 1].F[0] != "Frozen" || here[i + 1].T - thawed.T > SameFrameMs) return false;
                var there = _host.InOrder("wst", thawed.Key);
                int blow = there.FindLastIndex(r => r.F[0] == "Frozen" && r.T <= sound.T + SameFrameMs);
                return blow >= 1 && there[blow - 1].F[0] == "Frozen" && there[blow].T >= sound.T - held - SameFrameMs;
            });
        }

        // One line for each name, with how often: the same cause makes the same difference again and again.
        private void Sounds(Rule rule)
        {
            if (_host.Of("snd").Count == 0 || _guest.Of("snd").Count == 0) return;
            FellTwice();
            SoundsCutOff(rule);
            foreach (var (name, everyHost, everyGuest) in Groups("snd", r => Recording.SoundFamily(r.F[0])))
            {
                var host = everyHost.FindAll(r => !By(r, OfTheOwnPanel(r)));
                var guest = everyGuest.FindAll(r => !By(r, OfTheOwnPanel(r)));
                if (Array.IndexOf(rule.Ignore, name) >= 0) continue;
                bool warns = Array.IndexOf(rule.OnlyWarn, name) >= 0;
                void Tell(long t, string text)
                {
                    if (warns) Warn(t, text);
                    else Report("snd", t, text);
                }
                var due = _breaks.Value.Count == 0 ? null : host.ConvertAll(h => (Sound: h, By: SoundDue(h) + rule.WithinMs));
                bool Near(List<Rec> there, Rec r)
                {
                    if (due != null)
                        return due.Any(d => ReferenceEquals(there, guest) ? ReferenceEquals(d.Sound, r) && guest.Any(g => Answers(d.Sound, d.By, g)) : Answers(d.Sound, d.By, r));
                    int i = FirstAtOrAfter(there, r.T - rule.WithinMs);
                    return i < there.Count && there[i].T <= r.T + rule.WithinMs;
                }
                bool Answers(Rec h, long by, Rec g) => g.T >= h.T - rule.WithinMs && g.T <= by;
                bool Judged(Recording from, Rec r) => Time.Steady(r.T, rule.WithinMs) && !OfADecoration(rule, from, name, r) && !StoodStillFor(r, rule.WithinMs);
                foreach (var (there, here, from) in new[] { (guest, host, _host), (host, guest, _guest) })
                    foreach (var r in here) By(r, Time.Steady(r.T, rule.WithinMs) && !OfADecoration(rule, from, name, r) && !Near(there, r) && StoodStillFor(r, rule.WithinMs), "StoodStillFor");
                var judgedHost = host.FindAll(r => Judged(_host, r));
                var judgedGuest = guest.FindAll(r => Judged(_guest, r));
                var missing = judgedHost.FindAll(r => !Near(guest, r) && !By(r, EndOfAnOwnShotThatWasOverHere(r)) && !By(r, OfInterrupted(r)) && !By(r, WheelSoundTakenUpAgain(_host, name, r)) && !By(r, OfAShotThatBrokeInTheHand(r)) && !By(r, AtTheEndOfAnAttackThatWoundUpLonger(r, 1)) && !By(r, OfAnAttackOfOneScreen(r, true)) && !By(r, OfAStateTooShort(r, rule.WithinMs)) && !By(r, OfAnAttackThatDeathCutSooner(r, rule.WithinMs)) && !By(r, OfOneThatDiedAtOnce(r)) && !By(r, LastStepOfASeeker(r, true)) && !By(r, IceReadyAsItsMakerWasStruck(r)) && !By(r, OnWoodThatItBroke(r)) && !By(r, OfASpinnerCutOffAsItCame(name, r)) && !By(r, ThrownBackOnTheHostOnly(name, r)) && !By(r, StruckBeforeTheNewsOfItsDeath(name, r, true))
                    && !By(r, SoundWasNotDueYet(name, r)) && !By(r, ShotJustBeforeItsFamiliarWent(r)) && !By(r, VoiceOfOneThatWasGoneAlive(name, r)) && !By(r, DueAsItsAttackEnded(r, _host, _guest)) && !By(r, OfAShotWhoseTimeWasUp(name, r)) && !By(r, DueAsTheBlowCame(r)) && !By(r, OfAPortalInALongFrame(name, r, _host, _guest)) && !By(r, OnWhatOneOfTheWeaponsBroke(r, false))
                    && !By(r, OfAStateThatABlowCutSooner(r)) && !By(r, BrokenByAFootOnOneScreen(name, r, false)) && !By(r, KnockOfASwingThatAHitStopped(name, r, false)) && !By(r, BrokenByAnotherShotOnOneScreen(name, r, false)) && !By(r, AtItsWorkAsTheBlowCame(r, true)) && !By(r, SaidByTheStep("snd", name, r, true)) && !By(r, SplashOfTheLastBeat(name, r, true)) && !By(r, HumOfTheLastSplinters(name, r, true)) && !By(r, LeapThatWasOverAsItBegan(r, true)));
                var extra = judgedGuest.FindAll(r => !Near(host, r) && !By(r, ShownBeforeTheBlow(r)) && !By(r, OfAnAttackOfOneScreen(r, false)) && !By(r, EndOfADashThatTheTestLetRunOut(r)) && !By(r, OfWhatWasUndone(r)) && !By(r, OfAThrowBeforeTheWord(r)) && !By(r, OfAStrokeThatALongFrameKept(r)) && !By(r, CutOffWithItsCast(r)) && !By(r, OfAShotThatStruckBeforeTheWord(r)) && !By(r, OfOneThatLivedLonger(r)) && !By(r, LastStepOfASeeker(r, false)) && !By(r, OfOneThatWasHurtLater(r)) && !By(r, SoundedBehindTheLoadingScreen(r))
                    && !By(r, OfABlowOfTheGuestsOnly(name, r)) && !By(r, OfASwingCutOffAsItSounded(name, r)) && !By(r, SwungBeforeTheWordOfTheBlow(name, r)) && !By(r, OfAStateCutAsItBegan(r)) && !By(r, RangOnAfterTheHostsWasStopped(name, r)) && !By(r, OnOneThatDashedPast(name, r)) && !By(r, GrazedByAnOwnShotBesideTheHosts(name, r)) && !By(r, GotFastAsItWasStruck(name, r))
                    && !By(r, OfADragonThatItGlidedThrough(name, r)) && !By(r, HumOfAClaymoreThatWaitedForTheWord(name, r)) && !By(r, IceThatWasOverInTheFrameOfTheNextBlow(name, r))
                    && !By(r, DueInTheFrameOfItsDeath(name, r)) && !By(r, DueAsItsMakerDied(r)) && !By(r, ShotAsItsFamiliarWent(r)) && !By(r, StruckBeforeTheNewsOfItsDeath(name, r, false))
                    && !By(r, DueAsItsAttackEnded(r, _guest, _host)) && !By(r, OfAPortalInALongFrame(name, r, _guest, _host)) && !By(r, OfAPortalItsCopyHadLeft(name, r, _guest, _host)) && !By(r, OnWhatAnotherBlowBrokeOnTheHost(name, r)) && !By(r, OnWhatOneOfTheWeaponsBroke(r, true)) && !By(r, StruckOnceMoreBeforeItsShock(name, r))
                    && !By(r, BrokenByAFootOnOneScreen(name, r, true)) && !By(r, KnockOfASwingThatAHitStopped(name, r, true)) && !By(r, BrokenByAnotherShotOnOneScreen(name, r, true)) && !By(r, AtItsWorkAsTheBlowCame(r, false)) && !By(r, LeftAsItsCastEnded(r))
                    && !By(r, PhantomStruckOneThatHadDied(r)) && !By(r, SaidByTheStep("snd", name, r, false)) && !By(r, SplashOfTheLastBeat(name, r, false)) && !By(r, HumOfTheLastSplinters(name, r, false))
                    && !By(r, BittenBeforeTheNewsOfItsDeath(name, r)) && !By(r, OfACastThatTheBlowMetAsItBegan(r)) && !By(r, OfADrillMadeOnceMore("snd", r)) && !By(r, WheelSoundTakenUpAgain(_guest, name, r)) && !By(r, LeapThatWasOverAsItBegan(r, false)) && !By(r, StunOverAsTheNextBlowCame(r)) && !By(r, StunOverBeforeTheWordOfItsDeath(r)));
                // As many as the host had around then are not too many: two that fell together there can come apart here. Only a warning:
                // two blows of one moment on the host can be told one after the other.
                var twice = judgedGuest.FindAll(r => HasTwin(guest, r) && !Between(host, r.T - rule.WithinMs, r.T + rule.WithinMs).Any(h => HasTwin(host, h))
                    && Between(guest, r.T, r.T + TwiceMs).Count(g => AtOnePlace(g, r)) > Between(host, r.T - rule.WithinMs, r.T + rule.WithinMs).Count(h => AtOnePlace(h, r, true)) && !By(r, OfTwoWizards(name, r))
                    && !TwiceWithAReason(name, r, Between(guest, r.T, r.T + TwiceMs).Where(g => AtOnePlace(g, r)).ToList(), Between(host, r.T - rule.WithinMs, r.T + rule.WithinMs).Count(h => AtOnePlace(h, r, true))));
                if (missing.Count > 0)
                    Tell(missing[0].T, $"sound {name}: {missing.Count} of the host's {judgedHost.Count} had none on the guest within {Words.Sec(rule.WithinMs)}");
                if (extra.Count > 0)
                    Tell(extra[0].T, $"sound {name}: {extra.Count} of the guest's {judgedGuest.Count} had none on the host within {Words.Sec(rule.WithinMs)}");
                if (twice.Count > 0)
                    Warn(twice[0].T, $"sound {name}: played twice within {Words.Sec(TwiceMs)} at one place on the guest, {twice.Count} time(s), and once on the host");
            }
        }

        // own-kicks keeps the word about a touch of the air boss's tornado from the guest until his copy's dash is over, and says so at that moment (kind "apart", "dash"). The touch cut the
        // host's dash short, so only the copy's ends with a blast (own-kicks 2026-12-29_21-04-04, 37.4 s). That one sound, on his way from
        // the place written down before it to the one after (he flies 4 units between two: 2026-12-29_22-50-46, 38.0 s), while both are in that attack.
        private bool EndOfADashThatTheTestLetRunOut(Rec sound)
        {
            const string Attack = "AirBossTornadoDash", Blast = "WindBlastDeep";
            const double Beside = 0.5;
            if (sound.F[0] != Blast) return false;
            bool AtOnce(long a, long b) => _guest.AtMostAFrame(Math.Min(a, b), Math.Max(a, b));
            return _guest.InOrder("apart").Any(said =>
            {
                string id = said.Num(0).ToString("0", CultureInfo.InvariantCulture);
                return said.Key == "dash" && AtOnce(said.T, sound.T) && ReferenceEquals(_guest.InOrder("snd").Find(s => s.F[0] == Blast && AtOnce(said.T, s.T)), sound)
                    && new[] { _host, _guest }.All(game => game.InOrder("est", id).FindLast(s => s.T <= sound.T)?.F[0] == Attack)
                    && _guest.InOrder("ene", id).FindLast(p => p.T <= sound.T) is { } from && (_guest.InOrder("ene", id).Find(p => p.T > sound.T) ?? from) is var to
                    && OffTheWay(sound.Num(1), sound.Num(2), from.Num(0), from.Num(1), to.Num(0), to.Num(1)) <= Beside;
            });
        }

        // The test puts an enemy elsewhere (kind "apart", "put") just as it has made a sound at its old place, and its copy glides there in a few frames. The guest's sound came from it on that way
        // (spells-fire 2026-12-30_20-52-59, 201.6 s: a knight's swing 18 ms before it was put 3.4 units back, and 2.2 units back on the guest). Attacks: PutElsewhereByTheTest.
        // Only the sound of that enemy, in the two frames before it was put, and only on the straight way between its two places.
        // The other way round too: it burned 14 ms after it was put on the host, and 11 ms before that on the guest, still at the old place (2026-12-30_23-02-56, 236.0 s, 4.9 units apart).
        private bool OfOneOnItsWayToWhereTheTestPutIt(Rec h, Rec g)
        {
            const int TwoFramesMs = 35, GlidesMs = 300;
            const double OnIt = 0.5;
            return _host.InOrder("apart", "put").Where(put => Math.Abs(put.T - h.T) <= TwoFramesMs && Math.Abs(g.T - put.T) <= GlidesMs).Any(put =>
            {
                var path = _host.InOrder("ene", put.Num(0).ToString("0", CultureInfo.InvariantCulture));
                var (before, after) = (path.LastOrDefault(r => r.T <= Math.Min(h.T, put.T)), path.Find(r => r.T > put.T));
                var its = h.T <= put.T ? before : after; // where it was as it sounded
                return before != null && after != null && Math.Sqrt(Math.Pow(h.Num(1) - its!.Num(0), 2) + Math.Pow(h.Num(2) - its.Num(1), 2)) <= OnIt
                    && OffTheWay(g.Num(1), g.Num(2), before.Num(0), before.Num(1), after.Num(0), after.Num(1)) <= OnIt;
            });
        }

        private static double OffTheWay(double x, double y, double fromX, double fromY, double toX, double toY)
        {
            double wayX = toX - fromX, wayY = toY - fromY, length = wayX * wayX + wayY * wayY;
            double part = length == 0 ? 0 : Math.Max(0, Math.Min(1, ((x - fromX) * wayX + (y - fromY) * wayY) / length));
            return Math.Sqrt(Math.Pow(x - fromX - part * wayX, 2) + Math.Pow(y - fromY - part * wayY, 2));
        }

        // The own cast sounds at once, and the host refused it. The mod cut that very sound off at the host's word and says so (kind "hush", with how long it was heard).
        // The game can also have taken its source for the next sound; that is said in the same way.
        // Only if the host's wizard was struck or frozen around the press, and only up to half a second: longer, and a player has heard all of it.
        // (moments-random 2026-12-29_03-12-18, 85.7 s: a signature 36 ms before the word that its wizard was frozen.)
        private bool CutOffWithItsCast(Rec sound)
        {
            const int SameMs = 20, LongestMs = 500;
            return _guest.Of("hush").Exists(cut => cut.F[0] == sound.F[0] && cut.Num(1) * 1000 <= LongestMs && sound.T <= cut.T && OffItsMaking(cut, cut.Num(1) * 1000, sound.T) <= SameMs
                && _host.InOrder("wst", cut.Key.TrimStart('w')).Exists(s => s.F[0] is "Hurt" or "Frozen" or "Dead" or "Fall" && Math.Abs(s.T - sound.T) <= LongestMs));
        }

        // What the line held up is due when it is back: see DueAfterABreak. The end of a round goes on from its title by each game's own clock, so its later
        // sound (the token, 3.2 s after the title) is as late as the title was. But the reset of the arena ends it all, and then the sound is due at once.
        // (versus-result 2026-12-28_03-16-30, 47.1 and 50.4 s.)
        private const string TokenSound = "SwordDraw", ResultTitle = "VictoryTitle.", NextRoundTitle = "RoundTitle.ready";
        private const int TokenAfterTitleMs = 4000;

        private long SoundDue(Rec sound)
        {
            long due = DueAfterABreak(sound.T);
            if (sound.F[0] != TokenSound) return due;
            var title = _host.InOrder("cos").LastOrDefault(c => c.T <= sound.T && c.F[0].StartsWith(ResultTitle, StringComparison.Ordinal));
            if (title == null || sound.T - title.T > TokenAfterTitleMs || DueAfterABreak(title.T) == title.T) return due;
            var shown = _guest.InOrder("cos").FirstOrDefault(c => c.T >= title.T && c.F[0] == title.F[0]);
            if (shown == null || shown.T > DueAfterABreak(title.T) + _rules["cos"].WithinMs) return due;
            long late = shown.T + sound.T - title.T;
            var next = _guest.InOrder("cos").FirstOrDefault(c => c.T > shown.T && c.F[0] == NextRoundTitle);
            return Math.Max(due, next == null ? late : Math.Min(late, next.T));
        }

        // Copies show the spark and sound of a blow at once, and the host's word gives only the number. Where the host's copy just missed,
        // that is one sound too many. The kind "hit" counts these. The second sound of a critical one comes only by the host's word.
        private bool OfABlowOfTheGuestsOnly(string name, Rec sound) =>
            name.StartsWith("Impact", StringComparison.Ordinal) && name != "ImpactPhysicalHeavy" && (BlowsOfTheGuestsOnly(sound.T).Any() || OfAnotherBlowThanTheHosts(name, sound))
            || OfABolasThatMetHereOnly(name, sound)
            || By(sound, AtALikenessGoneOnTheHost(sound, name));

        // The crack with which a Poison Bolas winds itself round somebody. The own one does it at its own touch; the host's flew past him by a few tenths of a unit
        // (moments-random-versus 2026-12-30_19-09-33, 171.9 s, slot 2). A friend's copy waits for the word (ArcanaMeets), so there it stays a row.
        // Only with an own bolas in the air, beside the one whom the own blow of that frame struck, and only if the host never had that blow.
        private bool OfABolasThatMetHereOnly(string name, Rec sound)
        {
            const int FliesMs = 2500;
            const double OnTheBody = 2;
            string own = "w" + _guest.Slot;
            return name == "VineWhip" && Between(_guest.InOrder("prj"), sound.T - FliesMs, sound.T).Any(p => p.F[0] == own && p.F[1] == "PoisonBolasProjectile")
                && _guest.OfItsFrame(_guest.InOrder("hit"), sound.T).Any(g => g.F.Length > 2 && g.F[2] == own && BlowsOfTheGuestsOnly(sound.T).Contains(g.Key)
                    && _guest.InOrder(g.Key[0] == 'w' ? "wiz" : "ene", g.Key[1..]).LastOrDefault(w => w.T <= sound.T) is Rec at
                    && Math.Abs(at.Num(0) - sound.Num(1)) <= OnTheBody && Math.Abs(at.Num(1) - sound.Num(2)) <= OnTheBody);
        }

        // An own lunge touched a knight at the very end of its flight here and not on the host, and the mod took that back at the host's word. But 16 ms later a fire ball of the
        // same wizard's minion met that knight on the host, for as much, and the two counted as one blow (moments-random 2026-12-30_06-54-01, 145.0 s). They sound
        // unlike: the host's blow of that pair must have made the sound of another element at that place, and none of this name just then.
        private bool OfAnotherBlowThanTheHosts(string name, Rec sound)
        {
            const double SamePlace = 0.5;
            bool Here(Rec s) => s.F[0].StartsWith("Impact", StringComparison.Ordinal) && s.F[0] != "ImpactPhysicalHeavy" && Math.Abs(s.Num(1) - sound.Num(1)) <= SamePlace && Math.Abs(s.Num(2) - sound.Num(2)) <= SamePlace;
            return _guest.OfItsFrame(_guest.InOrder("hit"), sound.T).Any(g =>
            {
                if (_hostsOfBlows == null || !_hostsOfBlows.TryGetValue(g, out var h) || h.F[2] == "-") return false;
                var theirs = _host.OfItsFrame(_host.InOrder("snd"), h.T).Where(Here).ToList();
                return theirs.Count > 0 && theirs.TrueForAll(s => s.F[0] != name)
                    && !Between(_host.InOrder("snd"), Math.Min(h.T, sound.T) - SameBlowMs, Math.Max(h.T, sound.T) + SameBlowMs).Any(s => Here(s) && s.F[0] == name);
            });
        }

        private const int SameBlowMs = 500;
        private Dictionary<Rec, Rec>? _hostsOfBlows; // by the guest's

        // A knight was struck on both screens in the very frame in which its swing was due to sound: the host's no longer did, and a copy goes on until it
        // hears of that (spells-chaos 2026-12-28_06-33-36, 24.9 and 125.3 s). Only that frame, and only if both saw the blow.
        // What only takes hold of it, as a Chaos Eraser does, is no hit that is written down, and the host's stands for a moment first. Then the guest's must have
        // heard within two frames and not have begun before the host's (09-06-21, 83.1 s: after slow motion, in which a copy is hardly behind).
        private bool OfASwingCutOffAsItSounded(string name, Rec sound)
        {
            const int FrameMs = 20, TwoFramesMs = 35;
            if (!name.EndsWith("Attack", StringComparison.Ordinal)) return false;
            return _hostSpawns.Any(e => TakenHoldOf(e.Key) || DueInALongFrame(e.Key) || StruckAtTheSamePicture(e.Key)) || Between(_guest.InOrder("hit"), sound.T - FrameMs, sound.T).Select(g => g.Key).Where(k => k[0] == 'e').Distinct().Any(key =>
            {
                string id = key[1..];
                var states = _host.InOrder("est", id);
                int blow = states.FindIndex(s => s.F[0] == "Hurt" && Math.Abs(s.T - sound.T) <= FrameMs);
                return blow > 0 && states[blow - 1].F[0] == "Attack" && Between(_host.InOrder("hit"), sound.T - FrameMs, sound.T + FrameMs).Any(h => h.Key == key)
                    && _guest.InOrder("est", id).FindLast(s => s.T <= sound.T)?.F[0] == "Attack" && StoodThere(id);
            });

            bool StoodThere(string id) => _guest.InOrder("ene", id).FindLast(e => e.T <= sound.T) is { } body
                && Math.Abs(body.Num(0) - sound.Num(1)) <= SamePlace && Math.Abs(body.Num(1) - sound.Num(2)) <= SamePlace;

            // The host drew no picture while the swing was due, and in the next one its knight was struck (playthrough-air 2026-12-28_10-42-22, 945.0 s: a
            // frame of 204 ms). When it was due is known to a frame only (earth 2026-12-28_13-09-36, 64.1 s).
            bool DueInALongFrame(string id)
            {
                if (!StoodThere(id) || _guest.InOrder("est", id).FindLast(s => s.T <= sound.T) is not { } copy || copy.F[0] != "Attack") return false;
                var states = _host.InOrder("est", id);
                int began = states.FindLastIndex(s => s.F[0] == "Attack" && Math.Abs(s.T - copy.T) <= SameStepMs);
                if (began < 0 || began + 1 >= states.Count || states[began + 1] is var blow && blow.F[0] != "Hurt") return false;
                long due = states[began].T + sound.T - copy.T;
                return _host.Feel("hitchMs").Exists(f => due <= f.T && due >= f.T - f.Num(1) - FrameMs && blow.T >= f.T - f.Num(1) && blow.T <= f.T + TwoFramesMs);
            }

            // Slow motion began and ended at another part of the attack on each screen, and a second blow came 50 ms after the first, so neither the times nor the last blow say it. The pictures do:
            // a blow ended the host's attack at 304 ms of its picture, one frame before the swing sounds, and the guest's copy sounded, heard of that blow in the next moment and ended at 322
            // (spells-fire 2026-12-31_02-10-42, 255.4 s, and 2026-12-29_07-14-24, 106.3 s, where the guest's next picture took 57 ms).
            bool StruckAtTheSamePicture(string id)
            {
                if (!StoodThere(id)) return false;
                List<Rec> here = _host.InOrder("est", id), there = _guest.InOrder("est", id);
                int copy = there.FindLastIndex(s => s.T <= sound.T);
                if (copy < 0 || there[copy].F[0] != "Attack" || copy + 1 >= there.Count || there[copy + 1].F[0] != "Hurt" || there[copy + 1].T - sound.T > TwoFramesMs) return false;
                int began = here.FindLastIndex(s => s.F[0] == "Attack" && Math.Abs(s.T - there[copy].T) <= SameStepMs);
                if (began < 0 || began + 1 >= here.Count || here[began + 1] is var blow && blow.F[0] != "Hurt") return false;
                bool Struck(Recording game, long from, long to) => Between(game.InOrder("hit"), from, to).Any(h => h.Key == "e" + id);
                if (!Struck(_host, blow.T - FrameMs, blow.T + FrameMs) || !Struck(_guest, there[copy].T, there[copy + 1].T)) return false;
                Rec? Ended(Recording game, long at) => game.WithinAFrameOf(game.InOrder("pic", "e" + id), at).FirstOrDefault(p => p.T >= at); // its row says how far the picture came that ends there
                return Ended(_host, blow.T) is { } h && (Ended(_guest, sound.T) ?? PictureThatTheWordEnded(id, there[copy + 1])) is { } g && h.F.Length > 3 && g.F.Length > 3 && h.F[0] == g.F[0] && h.F[0].StartsWith("Attack", StringComparison.Ordinal)
                    && g.Num(3) >= h.Num(3) && g.Num(3) - h.Num(3) <= FrameMs; // the copy's went on for the one picture in which it sounded
            }

            bool TakenHoldOf(string id)
            {
                List<Rec> here = _host.InOrder("est", id), there = _guest.InOrder("est", id);
                int blow = here.FindIndex(s => s.F[0] == "Hurt" && Math.Abs(s.T - sound.T) <= FrameMs), began = blow - 1;
                if (began > 0 && here[began].F[0] == "Idle" && _host.SameFrame(here[began].T, here[blow].T)) began--;
                int copy = there.FindLastIndex(s => s.T <= sound.T);
                if (blow >= 0 && Between(_host.InOrder("hit"), here[blow].T - FrameMs, here[blow].T + FrameMs).Any(h => h.Key == "e" + id)) return false; // it was struck
                return began >= 0 && here[began].F[0] == "Attack" && copy >= 0 && there[copy].F[0] == "Attack" && there[copy].T >= here[began].T
                    && copy + 1 < there.Count && there[copy + 1].F[0] == "Hurt" && there[copy + 1].T - sound.T <= TwoFramesMs && StoodThere(id);
            }
        }

        // The spinner of an Air Spin sounds from the step after the one that made it on, and a blow ends it with the cast. The guest's was made in the very frame in
        // which the news of that blow was there, the host's two frames before it (versus-match-chaos 2026-12-28_06-38-42, 136.2 s). Only if both screens
        // had the spinner and the blow, and the host's was over within a glimpse too. The word came 3 ms after the spinner, in a picture of 43 ms (2027-01-02_08-14-41, 206.0 s).
        private const string SpinSound = "StandardSpin", Spinner = "AirSpinner";

        private bool OfASpinnerCutOffAsItCame(string name, Rec sound)
        {
            if (name != SpinSound) return false;
            int glimpse = _rules["wst"].GlimpseMs;
            bool Struck(Recording game, Rec spinner, Func<Rec, bool> soon) => game.InOrder("wst", spinner.F[0].Substring(1)).Exists(s => s.F[0] == "Hurt" && s.T >= spinner.T && soon(s));
            bool Is(Rec r) => r.F[0].StartsWith('w') && r.F[1] == Spinner;
            return Between(_host.InOrder("prj"), sound.T - glimpse, sound.T).Any(h => Is(h)
                && Math.Abs(h.Num(2) - sound.Num(1)) <= SamePlace && Math.Abs(h.Num(3) - sound.Num(2)) <= SamePlace && Struck(_host, h, s => s.T - h.T <= glimpse)
                && Between(_guest.InOrder("prj"), h.T - SameStepMs, h.T + SameStepMs).Any(g => Is(g) && g.F[0] == h.F[0] && Struck(_guest, g, s => _guest.SameFrame(g.T, s.T))));
        }

        // Who was struck, at this moment, on the guest's screen and never on the host's.
        // Each of the host's answers one of the guest's: the last boss was struck twice within 0.5 s there and once on the host (playthrough-air 2026-12-28_10-42-22, 1124.3 s).

        private IEnumerable<string> BlowsOfTheGuestsOnly(long t)
        {
            _hostsOfBlows ??= Groups("hit", r => (r.Key, r.F[0], r.F[2]))
                .SelectMany(same => Pairing.InOrder(same.Item2, same.Item3, r => r.T, SameBlowMs)).ToDictionary(p => p.Guest, p => p.Host);
            return _guest.OfItsFrame(_guest.InOrder("hit"), t).Where(g => !_hostsOfBlows.ContainsKey(g)).Select(g => g.Key);
        }

        // On the host a blow stopped the cast before its shot had left the hand. Here that shot had flown and struck before the word of that blow could come: its smoke,
        // the burst and its sound were there already (moments-3 2026-12-28_19-04-37, shot.press.grab.guest: the ball struck 1.6 units away, 3 ms before the
        // word). Only if the host's wizard began the same cast and was struck in it at once, the shot struck somebody here, and nobody there.
        private bool OfAShotThatStruckBeforeTheWord(Rec r)
        {
            const int AtOnceMs = 50, TripMs = 200, FrameMs = 20;
            const double Beside = 3;
            return Between(_guest.InOrder("atk"), r.T - TripMs, r.T).Any(a =>
            {
                if (!a.F[0].StartsWith('w') || Math.Abs(a.Num(2) - r.Num(1)) > Beside || Math.Abs(a.Num(3) - r.Num(2)) > Beside) return false;
                string wizard = a.F[0], slot = wizard[1..];
                Rec? Struck(Recording game, Rec cast, int ms) => Between(game.InOrder("wst", slot), cast.T, cast.T + ms).FirstOrDefault(s => s.F[0] is "Hurt" or "Frozen");
                var there = Between(_host.InOrder("atk"), a.T - TripMs, a.T + TripMs).FirstOrDefault(h => h.F[0] == wizard && h.F[1] == a.F[1]);
                if (there == null || Struck(_host, there, AtOnceMs) == null || Struck(_guest, a, TripMs) is not { } word || r.T > word.T + FrameMs) return false;
                bool Shot(Recording game, Rec cast) => game.OfItsFrame(game.InOrder("prj"), cast.T).Any(p => p.F[0] == wizard);
                return Shot(_host, there) && Shot(_guest, a)
                    && Between(_guest.InOrder("hit"), a.T, word.T + FrameMs).Any(hit => hit.F[2] == wizard)
                    && !Between(_host.InOrder("hit"), there.T, there.T + _rules["cos"].WithinMs).Any(hit => hit.F[2] == wizard);
            });
        }

        // A shield on the host threw a shot of the guest's wizard back. On the guest's screen that shot had met the arrow that is met there too, and ended with it
        // (playthrough-air 2026-12-28_10-42-22, 700.4 s). Only beside the end of an own shot in a meeting that the host did not have.
        private bool ThrownBackOnTheHostOnly(string name, Rec thrown)
        {
            const int TogetherMs = 100;
            const double Near = 3;
            if (name is not ("ReflectEffect" or "ImpactReflect")) return false;
            bool Beside(Rec r, int x) => Math.Abs(r.Num(x) - thrown.Num(1)) <= Near && Math.Abs(r.Num(x + 1) - thrown.Num(2)) <= Near;
            bool Met(Recording game) => Between(game.InOrder("snd"), thrown.T - TogetherMs, thrown.T + TogetherMs).Any(s => s.F[0] == "ImpactNegate" && Beside(s, 1));
            return Met(_guest) && !Met(_host) && Between(_guest.InOrder("went"), thrown.T - TogetherMs, thrown.T + TogetherMs).Any(w => w.Key[0] == 'p' && Beside(w, 0)
                && _guest.InOrder("prj", w.Key[1..]).Exists(p => p.T <= w.T && p.F[0] == "w" + _guest.Slot));
        }

        // Another one of the name after it, at its place.
        private static bool HasTwin(List<Rec> all, Rec r)
        {
            for (int i = FirstAtOrAfter(all, r.T); i < all.Count && all[i].T <= r.T + TwiceMs; i++)
                if (!ReferenceEquals(all[i], r) && AtOnePlace(all[i], r)
                    && (all[i].T > r.T || i > IndexIn(all, r))) return true;
            return false;
        }

        // orUnplaced: what the host's own wizard does has no place there, and one here.
        private static bool AtOnePlace(Rec a, Rec b, bool orUnplaced = false) => a.F[3] != b.F[3] ? orUnplaced
            : Math.Abs(a.Num(1) - b.Num(1)) <= SamePlace && Math.Abs(a.Num(2) - b.Num(2)) <= SamePlace;

        // The own equipment opened or closed. Only that player hears it, so it neither needs an answer nor is one. Recordings from before do not say it.
        private static bool OfTheOwnPanel(Rec r) => r.F.Length > 5 && r.F[5] == "1";

        private static string SceneAt(Recording from, long t) => from.Of("scene").LastOrDefault(s => s.T <= t)?.F[0] ?? "";

        // Things that move by themselves, each screen's in its own time (a book, a door and a broom), and what opens for the one who uses it.
        private static bool OfADecoration(Rule rule, Recording from, string name, Rec r)
        {
            if (rule.OwnPractice.Length == 0) return false;
            string scene = from.Of("scene").LastOrDefault(s => s.T <= r.T)?.F[0] ?? "";
            return rule.OwnPractice.Contains($"{scene}/{name}") || rule.OwnPractice.Contains($"{scene}/{name}@{r.F[1]},{r.F[2]}");
        }

        // One of the two games did nothing for longer than half the limit. What fell into that time it plays late, or never.
        private bool StoodStillFor(Rec r, int withinMs) => _host.Stalls.Concat(_guest.Stalls)
            .Any(s => s.To - s.From > withinMs / 2 && r.T >= s.From - withinMs && r.T <= s.To + withinMs);

        // An attack that a blow or a message stopped on one screen only. That has been judged; its sound says nothing more.
        private const int AttackSoundMs = 150;

        private bool OfAnAttackOfOneScreen(Rec sound, bool onHost) =>
            _attacksOfOneScreen.Any(a => a.OnHost == onHost && sound.T >= a.T - 20 && sound.T <= a.T + AttackSoundMs);

        // An enemy's state that was over before the next message told the guest of it, with the sounds of its beginning: an orb that lived 17 ms
        // (rooms-earth-1 2026-12-28_01-35-12, 119.5 s), a lancer that was hit 33 ms after it struck, ice that broke at once (last-shots
        // 2026-12-28_01-50-35, 289.9 and 392.3 s).
        private bool OfAStateTooShort(Rec sound, int withinMs)
        {
            const int SendMs = 50;
            const double ItsPlace = 3;
            if (sound.F[3] != "1") return false;
            foreach (var spawns in _hostSpawns)
            {
                var states = _host.InOrder("est", spawns.Key);
                for (int i = 0; i + 1 < states.Count; i++)
                {
                    if (IsToldHoweverShort(spawns.First().F[0], states[i].F[0], sound.F[0])) continue; // guests hear of those
                    if (!_host.NotBefore(sound.T, states[i].T) || !_host.NotAfter(sound.T, states[i + 1].T) || states[i + 1].T - states[i].T > SendMs
                        || _guest.InOrder("est", spawns.Key).Any(g => g.F[0] == states[i].F[0] && Math.Abs(g.T - states[i].T) <= withinMs && !IsAnother(g, states[i]))) continue;
                    // One that was made 8 ms ago has no place on record yet but the one where it was made (last-shots-1 at 120 pictures a second, 2026-12-31_16-08-43, 298.2 s).
                    var made = spawns.LastOrDefault(s => s.T <= sound.T);
                    var at = _host.InOrder("ene", spawns.Key).LastOrDefault(p => p.T <= sound.T && (made == null || p.T >= made.T));
                    int x = at == null ? 1 : 0;
                    at ??= made;
                    if (at != null && at.F.Length > x + 1 && Math.Abs(at.Num(x) - sound.Num(1)) <= ItsPlace && Math.Abs(at.Num(x + 1) - sound.Num(2)) <= ItsPlace) return true;
                }
            }
            return false;

            // The copy of the same state a second before or after (spells-water 2026-12-30_07-50-03, 66.0 s: frozen for 17 ms, and struck by ice again and again).
            bool IsAnother(Rec g, Rec its) => _host.InOrder("est", g.Key).Any(s => s.F[0] == g.F[0] && s != its && Math.Abs(s.T - g.T) < Math.Abs(its.T - g.T));
        }

        // It died in this state on both screens, and here so soon after it began that it had not come to this sound: news of a death are shown at once, a state when its
        // turn comes. A thunder knight had its ball lightning in hand for 66 ms on the host; on the guest it began 76 ms later and died 16 ms after that, before its first
        // step (own-kicks 2026-12-29_19-14-06, 33.2 s).
        // A picture can take longer than that: the next one's began as the test cleared the room, and its copy had a picture of 52 ms between that state and its death (rooms-lightning-2
        // 2027-01-01_06-23-25, 129.1 s; 27 ms on the host). So one picture is enough, however long it took, for what the host's did in a later picture than the one it began in.
        private bool OfAnAttackThatDeathCutSooner(Rec sound, int withinMs)
        {
            const int FrameMs = 20;
            const double ItsPlace = 3;
            return sound.F[3] == "1" && _hostSpawns.Any(spawns =>
            {
                List<Rec> here = _host.InOrder("est", spawns.Key), there = _guest.InOrder("est", spawns.Key);
                int i = here.FindLastIndex(s => _host.NotBefore(sound.T, s.T));
                if (i < 0 || i + 1 >= here.Count || here[i].F[0] == "Dead" || here[i + 1].F[0] != "Dead") return false;
                int copy = there.FindIndex(s => s.F[0] == here[i].F[0] && Math.Abs(s.T - here[i].T) <= withinMs);
                return copy >= 0 && copy + 1 < there.Count && there[copy + 1].F[0] == "Dead" && (!_host.SameFrame(here[i].T, sound.T) && _guest.AtMostAFrame(there[copy].T, there[copy + 1].T)
                        || there[copy + 1].T - there[copy].T <= sound.T - here[i].T + FrameMs && there[copy + 1].T - there[copy].T < here[i + 1].T - here[i].T)
                    && _host.InOrder("ene", spawns.Key).LastOrDefault(p => p.T <= sound.T) is { } at
                    && (Math.Abs(at.Num(0) - sound.Num(1)) <= ItsPlace && Math.Abs(at.Num(1) - sound.Num(2)) <= ItsPlace || OfWhatItHadMade(sound, here[i], here[i + 1], there[copy], there[copy + 1]));
            });
        }

        // What the guest showed at once and the host then never had: a shot, or a coin that the host's wizard did not get.
        private bool OfWhatWasUndone(Rec sound)
        {
            const int BeforeMs = 50;
            if (ShotsTakenBack.Any(t => sound.T >= t - BeforeMs && sound.T <= t + AttackSoundMs)) return true;
            if (OfAStrikeTakenBack(sound.T, sound.Num(1), sound.Num(2))) return true; // a wind knight's wave: last-shots 2026-12-28_15-28-25, 511.7 s
            if (OfAnOrbThatIsBack(sound) || OfAStrokeTheLateWordEnded(sound) || DeedOfALancerTakenBack(sound)) return true;
            string kind = sound.F[0] switch { "Coin" or "CoinDebt" => "Gold", "Gem" => "Platinum", "Powerup" => "Health", _ => "" };
            return kind.Length > 0 && _guest.Of("back").Any(b => b.Key == "loot" && b.F[0] == kind && OffItsMaking(b, b.Num(1) * 1000, sound.T) <= BeforeMs);
        }

        // The host's enemy died in an attack, and the guest's got further with the same one before the news was here.
        private bool OfOneThatLivedLonger(Rec sound) => sound.F[3] == "1" && LivedLonger(sound, 600);

        // The same for what is seen, up to its death. A mage's lightning, whose far end belongs to the line that begins at the mage (playthrough-air
        // 2026-12-28_10-42-22, 534.9 s).
        private bool LookOfOneThatLivedLonger(string name, Rec effect)
        {
            const int DeathMs = 5;
            return LivedLonger(effect, DeathMs) || name == "LightningTip"
                && _guest.OfItsFrame(_guest.InOrder("cos"), effect.T).Any(line => line.F[0] == "LightningLine" && LivedLonger(line, DeathMs));
        }

        // The same for a blow, whose news was held by a long frame of the host: the copy went on with the attack that the host's had been struck out of.
        // A mage let its fireball fly 109 ms after that, 20 ms before the news of the blow (playthrough 2026-12-28_14-43-34, 470.2 s, a frame of 114 ms).
        private bool OfOneThatWasHurtLater(Rec sound)
        {
            const int FrameMs = 20, UsualMs = 100;
            const double ItsPlace = 3;
            return sound.F[3] == "1" && _hostSpawns.Any(spawns =>
            {
                List<Rec> here = _host.InOrder("est", spawns.Key), there = _guest.InOrder("est", spawns.Key);
                int copy = there.FindLastIndex(s => s.T <= sound.T);
                if (copy < 0 || copy + 1 >= there.Count || there[copy + 1].F[0] != "Hurt") return false;
                int blow = here.FindLastIndex(s => s.F[0] == "Hurt" && s.T <= there[copy + 1].T && s.T >= there[copy].T);
                if (blow < 1 || here[blow - 1].F[0] != there[copy].F[0]) return false;
                double frame = _host.LongestFrame(here[blow].T, there[copy + 1].T);
                if (frame <= _rules["feel"].FrameMs || there[copy + 1].T - here[blow].T > frame + UsualMs) return false;
                if (sound.T - there[copy].T < here[blow].T - here[blow - 1].T - FrameMs) return false; // the host's had come that far
                var at = _guest.InOrder("ene", spawns.Key).FindLast(p => p.T <= sound.T);
                return at != null && Math.Abs(at.Num(0) - sound.Num(1)) <= ItsPlace && Math.Abs(at.Num(1) - sound.Num(2)) <= ItsPlace;
            });
        }

        /// <param name="goesOnMs">So long after its death it can still come.</param>
        private bool LivedLonger(Rec what, int goesOnMs)
        {
            const int FrameMs = 20; // both games draw what is due in the next one
            // The ice boss's sword strikes further from her than anybody's body reaches: up to 5.6 in 34 strikes of 35 recordings.
            // (boss-sync 2026-12-28_03-25-01, 16.3 s: 3.5, in the one frame that she lived longer at 30 frames a second.)
            const string SwordState = "IceBossIceSword", SwordStrikes = "ImpactIce";
            const double SwordReach = 6;
            return _lives.Any(l =>
            {
                if (l.Host == null || l.Guest == null) return false;
                // The last boss dies several times.
                int there = l.Guest.States.FindLastIndex(s => s.F[0] == "Dead" && s.T >= what.T - goesOnMs && s.T <= what.T);
                if (there < 0) there = l.Guest.States.FindIndex(s => s.F[0] == "Dead" && s.T > what.T);
                if (there < 1) return false;
                int dead = l.Host.States.FindIndex(s => s.F[0] == "Dead" && Math.Abs(s.T - l.Guest.States[there].T) <= _rules["est"].WithinMs);
                if (dead < 1 || l.Host.States[dead - 1].F[0] != l.Guest.States[there - 1].F[0]) return false;
                long lasted = l.Host.States[dead].T - l.Host.States[dead - 1].T, since = what.T - l.Guest.States[there - 1].T;
                if (since < lasted - FrameMs && !(since >= 0 && AsFarInItsLastPicture(l.Host.Id, l.Host.States[dead].T, l.Guest.Id, l.Guest.States[there].T, what.T, FrameMs))) return false;
                var at = _guest.InOrder("ene", l.Guest.Id).LastOrDefault(p => p.T <= what.T);
                double itsPlace = what.F[0] == SwordStrikes && l.Guest.States[there - 1].F[0] == SwordState ? SwordReach : 3;
                return at != null && Math.Abs(at.Num(0) - what.Num(1)) <= itsPlace && Math.Abs(at.Num(1) - what.Num(2)) <= itsPlace;
            });
        }

        // By the clock on the wall the host's had been at it for longer, but its game had lost time in slow frames. How far each was tells the picture in which the host's died, by the game's time:
        // a super coffin lay there for 535 ms on the host, and its copy got up after 563, 64 ms before the news of the death (playthrough-hard 2026-12-30_14-26-02, 183.6 s).
        // Only in the very picture in which the copy died too: one of the same name before it says nothing (three real differences went with it, playthrough-fire 2026-12-30_14-35-48, 434.8 s).
        private bool AsFarInItsLastPicture(string hostId, long died, string guestId, long diedThere, long at, int frameMs)
        {
            Rec? Then(Recording game, string id, long t) => game.InOrder("pic", "e" + id).Find(p => p.T >= t && p.T - p.Num(4) <= t);
            double Into(Rec p, long t) => p.Num(4) <= 0 ? 0 : (t - (p.T - p.Num(4))) * p.Num(3) / p.Num(4);
            return Then(_host, hostId, died) is { } last && Then(_guest, guestId, diedThere) is { } its && at >= its.T - its.Num(4) && at <= its.T && last.F[0] == its.F[0] && Into(its, at) >= Into(last, died) - frameMs;
        }

        // The track that each game was asked for last. The album is each player's own and not recorded.
        private void Music(Rule rule)
        {
            if (_host.Of("mus").Count == 0 || _guest.Of("mus").Count == 0) return;
            Apart("mus", rule, _host.InOrder("mus"), _guest.InOrder("mus"), (h, g) => h == null || g == null || h == g, (from, h, g) =>
                $"the guest's music was {Track(g!)} for longer than {Words.Sec(rule.WithinMs)}, the host's {Track(h!)}");
            static string Track(string name) => Recording.Named(name) == "" ? "silence" : $"\"{name}\"";
        }

        // Sounds that go on although what made them is gone. If the same stays on the host, the game itself forgets it.
        private void SoundsThatStay(Rule rule)
        {
            foreach (var (name, host, guest) in Groups("stay"))
                Apart("stay", rule, host, guest, (h, g) => (h ?? "0") != "0" || (g ?? "0") == "0", (from, h, g) =>
                    $"sound {name} went on on the guest for longer than {Words.Sec(rule.WithinMs)} after what made it was gone, on the host it did not");
        }

        // Two values that last. Reported where they are not alike for longer than the limit, without a floor being loaded.
        private void Apart(string kind, Rule rule, List<Rec> host, List<Rec> guest, Func<string?, string?, bool> alike, Func<long, string?, string?, string> text,
            Func<long, long, bool>? excused = null, Action<long, string>? tell = null)
        {
            tell ??= (t, what) => Report(kind, t, what);
            var times = host.Concat(guest).Select(r => r.T).Append(Time.Start).Append(Time.End).Where(t => t >= Time.Start && t <= Time.End).Distinct().OrderBy(t => t).ToList();
            long? since = null;
            bool told = false;
            for (int i = 0; i + 1 < times.Count; i++)
            {
                string? h = StateAt(host, times[i]), g = StateAt(guest, times[i]);
                if (alike(h, g))
                {
                    since = null;
                    told = false;
                    continue;
                }
                // A load begins the time anew.
                const int StepMs = 250;
                for (long t = times[i]; t < times[i + 1] && !told; t += StepMs)
                {
                    if (!Time.Steady(t, 0)) { since = null; continue; }
                    since ??= t;
                    if (t - since < rule.WithinMs) continue;
                    if (excused != null && excused(since.Value, t)) { since = null; continue; } // looked at anew: what stays is told later
                    tell(since.Value, text(since.Value, h, g));
                    told = true;
                }
            }
        }

        private static string? StateAt(List<Rec> all, long t) => all.LastOrDefault(r => r.T <= t)?.F[0];
    }
}
