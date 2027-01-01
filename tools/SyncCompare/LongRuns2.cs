using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // What playthrough-fire 2026-12-28_18-25-11 and -hard 18-30-35 (version 636) showed and is no fault of the mod: each bound to its cause on record.
    internal sealed partial class Comparer
    {
        private const int OneFrameMs = 17, TwoOfThemMs = 35;

        private static double Off(Rec a, int ax, Rec b, int bx) => Math.Sqrt(Math.Pow(a.Num(ax) - b.Num(bx), 2) + Math.Pow(a.Num(ax + 1) - b.Num(bx + 1), 2));

        // A pillar of the last boss strikes once more, and stronger, as it ends. The host's boss died in the frames in which that was due there, and the guest heard of
        // the death 52 ms after its own pillar had struck (fire, 1085.2 s). Only between those two moments, of an attack that both screens have, and if the host's
        // blow was not due before the death.
        // His beams, pillars and circles count that blow from their first touch, and the word of a touch overtakes the news of his attacks, which wait for their turn: the copy's was touched as it
        // was made, the host's a tenth of a second later. So there it is due as long after a blow on the host as it came after its first here, if the host's stood until he fell
        // (boss-sync-last3 2026-12-30_19-52-16, 20.4 s: 467 ms after the beam here; the host's stood for 541 and was gone 34 ms after his death).
        private bool StruckOnceMoreBeforeTheNews(Rec attack)
        {
            const int AttackMs = 3000;
            return _guestSpawns.Any(spawns =>
            {
                List<Rec> there = _host.InOrder("est", spawns.Key), here = _guest.InOrder("est", spawns.Key);
                var began = here.FindLast(s => s.F[0] == attack.F[1] && s.T <= attack.T);
                if (began == null || attack.T - began.T > AttackMs) return false;
                var theirs = there.FindLast(s => s.F[0] == began.F[0] && Math.Abs(s.T - began.T) <= SameStepMs);
                if (theirs == null) return false;
                Rec? died = there.Find(s => s.F[0] == "Dead" && s.T > theirs.T), heard = here.Find(s => s.F[0] == "Dead" && s.T > began.T);
                return died != null && heard != null && attack.T <= heard.T && attack.T >= died.T && heard.T - died.T <= SameStepMs
                    && (attack.T - began.T + theirs.T >= died.T - TwoOfThemMs || TouchedLaterThere(attack, died))
                    && Between(_guest.InOrder("atk"), began.T, attack.T - 1).Any(a => a.F[1] == attack.F[1])
                    && Between(_host.InOrder("atk"), theirs.T, died.T).Any(a => a.F[1] == attack.F[1]);
            });
        }

        private bool TouchedLaterThere(Rec attack, Rec died)
        {
            const double Still = 0.05;
            var first = Between(_guest.InOrder("atk"), attack.T - 1000, attack.T - 1).LastOrDefault(a => a.F[1] == attack.F[1] && Apart(a, attack) <= Still);
            if (first == null) return false;
            var twins = Between(_host.InOrder("atk"), first.T - SameStepMs, died.T).Where(a => a.F[1] == attack.F[1] && Apart(a, attack) <= Still).ToList();
            return twins.Count == 1 && EndOf(_host, twins[0]) is { } end && end.T >= died.T
                && Between(_host.InOrder("hit"), twins[0].T, died.T).Any(h => h.T + attack.T - first.T >= died.T - TwoOfThemMs);
        }

        // A sound is due in the last frames of an attack, and on the other screen that attack was over by then: an archer's drawing sound after 0.26 s, where the host's
        // attack lasted 0.252 (fire, 881.7 s); an air boss that a blow stopped 31 ms after its swing on the host and just before it on one guest (hard, 979.9 s);
        // its tornado, which lived 31 ms on the host and 22 on a guest, with the sound of the second frame (983.5 s).
        // Only if the other one did not last longer than until that sound, counted from the attack or from what it made at that place, and only a sound that the other
        // screen has in that attack of such an enemy at another time, or one of those two of the air boss, which he may make once in a fight.
        // Or one blow ended it on both screens at once, and the guest had begun it later, as the news of a state takes longer than that of a blow: the sound was due in the
        // very frame of the blow there, and came long before it here (the air boss's swing as it stands: playthrough-rush 2026-12-29_01-46-54, 318.2 s, 282 and 283 ms).
        private bool DueAsItsAttackEnded(Rec sound, Recording shown, Recording other)
        {
            const double SamePlace = 0.1, AtTheEnemy = 4.5; // the boss's stroke sounds 3.6 units from it
            if (sound.F[3] != "1") return false;
            foreach (var spawns in _hostSpawns)
            {
                List<Rec> here = shown.InOrder("est", spawns.Key), there = other.InOrder("est", spawns.Key);
                int i = here.FindLastIndex(s => s.T < sound.T);
                if (i < 0 || i + 1 >= here.Count || IsBlow(here[i])) continue;
                if (shown.InOrder("ene", spawns.Key).LastOrDefault(p => p.T <= sound.T) is not { } at || Off(at, 0, sound, 1) > AtTheEnemy) continue;
                int o = there.FindLastIndex(s => s.F[0] == here[i].F[0] && Math.Abs(s.T - here[i].T) <= SameStepMs);
                if (o < 0 || o + 1 >= there.Count || there[o + 1].F[0] != here[i + 1].F[0]) continue;
                if (!HasSoundOf(other, PrefabOf(spawns.Key, here[i].T), here[i].F[0], sound, AtTheEnemy)) continue;
                long due = sound.T - here[i].T, lastedHere = here[i + 1].T - here[i].T, lastedThere = there[o + 1].T - there[o].T;
                if (here[i + 1].F[0] == "Hurt" && Math.Abs(here[i + 1].T - there[o + 1].T) <= OneFrameMs && lastedThere <= due + OneFrameMs && lastedHere > lastedThere + TwoOfThemMs) return true;
                if (here[i + 1].T - sound.T > TwoOfThemMs) continue;
                if (there[o + 1].T - there[o].T <= sound.T - here[i].T && there[o + 1].T - there[o].T < here[i + 1].T - here[i].T) return true;
                Rec? Made(Recording game, Rec from, Rec to) => Between(game.InOrder("atk"), from.T, to.T).FirstOrDefault(a => a.F[1] == here[i].F[0] && Off(a, 2, sound, 1) <= SamePlace);
                if (Made(shown, here[i], here[i + 1]) is { } made && made.T < sound.T && Made(other, there[o], there[o + 1]) is { } same
                    && there[o + 1].T - same.T < sound.T - made.T) return true;
            }
            return false;
        }

        private static readonly string[] OnceInAFight = { "AirBoss Idle HeavySwing", "AirBoss AirBossTornadoDash TornadoLoop" };

        private bool HasSoundOf(Recording game, string prefab, string state, Rec sound, double near)
        {
            if (OnceInAFight.Contains($"{prefab} {state} {sound.F[0]}")) return true;
            var sounds = game.InOrder("snd").FindAll(s => s.F[0] == sound.F[0]);
            return _hostSpawns.Any(spawns =>
            {
                var states = game.InOrder("est", spawns.Key);
                return Enumerable.Range(0, Math.Max(0, states.Count - 1)).Any(i => states[i].F[0] == state && PrefabOf(spawns.Key, states[i].T) == prefab
                    && Between(sounds, states[i].T, states[i + 1].T).Any(s => game.InOrder("ene", spawns.Key).LastOrDefault(p => p.T <= s.T) is { } at && Off(at, 0, s, 1) <= near));
            });
        }

        // The portal of a boss room has this sound in its animation, at a point that the animation passes in none of 517 others on record. The host's first frame with it
        // took 195 ms, and the engine let the sound go off (hard, 1006.0 s). Only if both screens have the portal and that frame is on record.
        private bool OfAPortalInALongFrame(string name, Rec sound, Recording shown, Recording other)
        {
            const int RisesMs = 300;
            const string Rises = "TeleportEffect";
            if (name != "ExitPortal") return false;
            return Between(shown.InOrder("cos"), sound.T - RisesMs, sound.T).Any(c => c.F[0] == Rises && shown.HeldUp(c.T, sound.T + OneFrameMs) >= LongMs
                && Between(other.InOrder("cos"), c.T - SameStepMs, c.T + SameStepMs).Any(o => o.F[0] == Rises && Off(o, 1, c, 1) == 0));
        }

        // An exit portal shines whenever a wizard comes into its zone. A friend's copy whose swing began in a frame of 94 ms was carried 0.5 units further than the host's wizard, out of the zone. The
        // mod put it back within half a second, and the portal shone once more, on that screen only (held-casts 2026-12-31_16-31-43, 142.0 s). Only for a portal that both screens have
        // heard before, after such a frame, for a copy that was out there and is coming back, and while the wizard itself never was as far from the portal as its copy comes in.
        private bool OfAPortalItsCopyHadLeft(string name, Rec sound, Recording shown, Recording other)
        {
            const int AfterMs = 1000, StepMs = 150, LongFrameMs = 60;
            const double Near = 2, Back = 0.1;
            if (name != "PortalShine") return false;
            bool Heard(Recording game) => game.InOrder("snd").Any(s => s.T < sound.T - AfterMs && s.F[0] == name && Off(s, 1, sound, 1) == 0);
            if (!Heard(shown) || !Heard(other) || shown.HeldUp(sound.T - AfterMs, sound.T) < LongFrameMs) return false;
            return shown.Of("wiz").Select(r => r.Key).Distinct().Any(slot =>
            {
                var copy = Between(shown.InOrder("wiz", slot), sound.T - AfterMs, sound.T + StepMs).ToList();
                var own = Between(other.InOrder("wiz", slot), sound.T - AfterMs, sound.T + StepMs).ToList();
                if (copy.Count == 0 || own.Count == 0) return false;
                double comesIn = Off(copy.OrderBy(r => Math.Abs(r.T - sound.T)).First(), 0, sound, 1), farthest = copy.Max(r => Off(r, 0, sound, 1));
                return farthest <= Near && farthest - comesIn >= Back && own.All(r => Off(r, 0, sound, 1) < comesIn);
            });
        }

        // Two wizards struck one crate within 20 ms, and the first blow broke it: another one here than there (hard, 741.0 s: wind on the host, fire and wind on the
        // guest). Only at a thing that broke on both screens in that moment, with the sound of the host's blow on both.
        private bool OnWhatAnotherBlowBrokeOnTheHost(string name, Rec sound)
        {
            const double SamePlace = 0.1;
            if (!name.StartsWith("Impact", StringComparison.Ordinal)) return false;
            bool Here(Rec r) => Off(r, 1, sound, 1) <= SamePlace;
            Rec? Broke(IEnumerable<Rec> effects) => effects.FirstOrDefault(c => c.F[0].EndsWith("BreakEffect", StringComparison.Ordinal) && Here(c));
            IEnumerable<string> Blows(Recording game, Rec broke) => game.OfItsFrame(game.InOrder("snd"), broke.T)
                .Where(s => s.F[0] != name && s.F[0].StartsWith("Impact", StringComparison.Ordinal) && Here(s)).Select(s => s.F[0]);
            return Broke(_guest.OfItsFrame(_guest.InOrder("cos"), sound.T)) is { } here && Broke(Between(_host.InOrder("cos"), sound.T - SameStepMs / 4, sound.T + SameStepMs / 4)) is { } there
                && Blows(_host, there).Intersect(Blows(_guest, here)).Any();
        }

        // As the time of the chaos weapons is over, all that are left fly off in one moment, each from its own place around the wizard, and which of them comes first to an icicle
        // is a matter of one frame: the host's was broken by ice and earth, the guest's by fire and earth (step-ways 2026-12-29_03-31-33, 208.1 s). Only at a thing that broke on
        // both screens, was struck on both, and with several weapons of one wizard let go just before on both.
        private bool OnWhatOneOfTheWeaponsBroke(Rec sound, bool onGuest)
        {
            const int FlyMs = 500, Several = 3; // they flew for 0.35 s
            const double Beside = 0.5, SamePlace = 0.1;
            static bool IsBlow(Rec s) => s.F[0].StartsWith("Impact", StringComparison.Ordinal);
            if (!IsBlow(sound)) return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            IEnumerable<Rec> Broke(IEnumerable<Rec> effects) => effects.Where(c => c.F[0].EndsWith("BreakEffect", StringComparison.Ordinal));
            IEnumerable<string> LetGo(Recording game, long t) => Between(game.InOrder("atk"), t - FlyMs, t).Where(a => a.F[1].StartsWith("UseChaosWeapons", StringComparison.Ordinal))
                .GroupBy(a => a.F[0]).Where(g => g.Count() >= Several).Select(g => g.Key);
            return Broke(here.OfItsFrame(here.InOrder("cos"), sound.T)).Where(c => Off(c, 1, sound, 1) <= Beside).Any(c =>
                Broke(Between(there.InOrder("cos"), c.T - SameStepMs, c.T + SameStepMs)).Where(o => o.F[0] == c.F[0] && Off(o, 1, c, 1) <= SamePlace).Any(o =>
                    there.OfItsFrame(there.InOrder("snd"), o.T).Any(s => IsBlow(s) && Off(o, 1, s, 1) <= Beside)
                    && LetGo(here, c.T).Intersect(LetGo(there, o.T)).Any()));
        }

        // A lightning blow leaves a shock on a thing of the room, and the shock breaks it with the next frame. Only the host rolls that (EnemyStatusSync.MayRoll), so the guest's stands until
        // the host's word is there, and what else its wizard has let go strikes it once more: the ice and the earth weapon met two icicles that the lightning weapon had struck on both screens
        // (spells-chaos 2026-12-31_00-37-43, 56.2 s), and the air weapon a candelabrum (at-rest-8-versus 2026-12-31_00-34-13, 63.5 s). Only at a thing with that lightning blow on both screens, that broke of nothing but the shock on the host, and on the guest right after this blow.
        private bool StruckOnceMoreBeforeItsShock(string name, Rec sound)
        {
            const double SamePlace = 0.1, Beside = 0.6; // the debris of a candelabrum flies from 0.55 above where it is struck
            const string Lightning = "LightningHitEffect", Impact = "Impact";
            if (!name.StartsWith(Impact, StringComparison.Ordinal) || name == "ImpactLightning") return false;
            // What the recorder left out beside another one (kind "hid") was there all the same.
            static IEnumerable<Rec> Shown(Recording game, long from, long to) => Between(game.InOrder("cos"), from, to).Concat(Between(game.InOrder("hid"), from, to));
            bool Broke(Rec c) => (c.F[0].EndsWith("BreakEffect", StringComparison.Ordinal) || c.F[0].EndsWith("DebrisEmitter", StringComparison.Ordinal)) && Off(c, 1, sound, 1) <= Beside;
            bool Struck(Rec c) => c.F[0] == Lightning && Off(c, 1, sound, 1) <= SamePlace;
            if (!Shown(_guest, sound.T - SameStepMs, sound.T - 1).Any(Struck)) return false;
            return Shown(_host, sound.T - SameStepMs, sound.T + SameStepMs).Where(Struck).Any(blow =>
                Shown(_host, blow.T + 1, blow.T + TwoOfThemMs).Where(Broke).OrderBy(c => c.T).FirstOrDefault() is { } broke
                && !Between(_host.InOrder("snd"), blow.T, broke.T).Any(s => s.F[0].StartsWith(Impact, StringComparison.Ordinal) && s.F[0] != "ImpactLightning" && Off(s, 1, sound, 1) <= SamePlace)
                && Shown(_guest, sound.T, broke.T + SameStepMs).Any(c => c.F[0] == broke.F[0] && Off(c, 1, broke, 1) <= SamePlace));
        }

        // A guest's copy of a running enemy runs on until it hears otherwise. The host stood still in a frame of 148 ms, in which its ghoul was struck dead and thrown aside
        // (hard, 223.5 s): the copy was straight ahead on the way of the host's last two places. No further than that frame was long at the pace it had.
        private bool RanOnThroughALongFrame(List<Rec> hs, Rec at)
        {
            const double Aside = 0.3;
            int next = hs.FindIndex(h => h.T >= at.T);
            if (next < 2) return false;
            Rec before = hs[next - 2], last = hs[next - 1];
            double frame = _host.HeldUp(last.T, hs[next].T), far = Off(last, 0, before, 0), ms = last.T - before.T;
            if (frame < LongMs || far == 0 || ms <= 0 || last.F.Length < 4 || last.F[3] != before.F[3] || at.F[3] != last.F[3]) return false;
            double x = (last.Num(0) - before.Num(0)) / far, y = (last.Num(1) - before.Num(1)) / far, dx = at.Num(0) - last.Num(0), dy = at.Num(1) - last.Num(1);
            double on = dx * x + dy * y;
            return Math.Abs(dx * y - dy * x) <= Aside && on > 0 && on <= far / ms * (frame + StillMs);
        }

        // The guest's game was overloaded for two seconds, with 17 frames of 55 to 250 ms, and its copy of a friend cast each arcana late: of the short steps between
        // two casts it missed one and showed another as standing (fire, 542.0 and 543.2 s). Only a short step between the same two casts on both
        // screens, and only while the guest's long frames took up at least half of the second around it.
        private bool BetweenCastsInManyLongFrames(List<Rec> shown, Rec step, List<Rec> other)
        {
            const int ShortMs = 250, AroundMs = 500, AtLeast = 4;
            int i = shown.IndexOf(step);
            if (!IsStep(step) || i < 1 || i + 1 >= shown.Count || CastsAround(shown, i) is not { } casts || casts.Next.T - step.T > 2 * ShortMs || shown[i + 1].T - step.T > ShortMs) return false;
            if (!HasCast(other, casts.Before) || !HasCast(other, casts.Next)) return false;
            var frames = _guest.Feel("hitchMs").FindAll(f => f.T >= step.T - AroundMs && f.T - f.Num(1) <= step.T + AroundMs);
            return frames.Count >= AtLeast && frames.Sum(f => Math.Min(f.T, step.T + AroundMs) - Math.Max(f.T - f.Num(1), step.T - AroundMs)) >= AroundMs;
        }

        private static bool IsStep(Rec state) => state.F[0] is "Idle" or "Run";
        private bool HasCast(List<Rec> all, Rec cast) => all.Exists(s => s.F[0] == cast.F[0] && Math.Abs(s.T - cast.T) <= _rules["wst"].WithinMs);

        private static (Rec Before, Rec Next)? CastsAround(List<Rec> all, int i)
        {
            int before = i, next = i;
            while (before >= 0 && IsStep(all[before])) before--;
            while (next < all.Count && IsStep(all[next])) next++;
            return before < 0 || next == all.Count || IsBlow(all[before]) || IsBlow(all[next]) ? null : (all[before], all[next]);
        }

        // The host began a guest's cast 100 ms late, in a frame of 103 ms. So its next cast followed at once, where the guest's own wizard had run for 50 ms between the two
        // (hard, 129.4 s). Only a step no longer than the other's cast was late, and that no later than the frame was long.
        private bool MadeUpForALateCast(List<Rec> shown, Rec step, List<Rec> other, Recording otherGame)
        {
            int i = shown.IndexOf(step);
            if (!IsStep(step) || i < 1 || i + 1 >= shown.Count || IsStep(shown[i - 1]) || IsBlow(shown[i - 1]) || IsStep(shown[i + 1]) || IsBlow(shown[i + 1])) return false;
            int its = other.FindIndex(s => s.F[0] == shown[i - 1].F[0] && s.T > shown[i - 1].T && s.T - shown[i - 1].T <= SameStepMs);
            if (its < 0 || its + 1 >= other.Count || other[its + 1].F[0] != shown[i + 1].F[0] || Math.Abs(other[its + 1].T - shown[i + 1].T) > SameStepMs) return false;
            long late = other[its].T - shown[i - 1].T;
            double frame = otherGame.HeldUp(shown[i - 1].T, other[its].T);
            return frame >= _rules["feel"].FrameMs && late <= frame + OneFrameMs && shown[i + 1].T - step.T <= late;
        }

        // The host's game stood still for 507 ms, and its copy of the guest's wizard cast as much later. Each next press was there already, so it went from cast to cast without a
        // pause and was still 115 ms late two seconds on; the guest's own had stood for 75 ms between two of them (swing-turn 2026-12-30_10-39-03, 120.2 and 122.1 s).
        // Only a pause no longer than the other's cast before it was late.
        private bool MadeUpForACarriedDelay(List<Rec> shown, Rec step, List<Rec> other, Recording otherGame)
        {
            int i = shown.IndexOf(step);
            if (!IsStep(step) || i < 1 || i + 1 >= shown.Count || IsStep(shown[i - 1]) || IsStep(shown[i + 1]) || IsBlow(shown[i + 1])) return false;
            int its = CarriedDelay(shown, i - 1, other, otherGame, out long late);
            int next = its + 1;
            while (its >= 0 && next < other.Count && IsStep(other[next])) next++;
            return its >= 0 && next < other.Count && other[next].F[0] == shown[i + 1].F[0] && other[next].T - other[its + 1].T <= OneFrameMs && other[next].T >= shown[i + 1].T
                && shown[i + 1].T - step.T <= late;
        }

        // Which cast of the other screen is this one, if it came late there because that game stood still, at this cast or at one before it from which that wizard went on without
        // a pause. -1: none, or the delay grew since, or was longer than the frame.
        private int CarriedDelay(List<Rec> shown, int cast, List<Rec> other, Recording otherGame, out long late)
        {
            const int StoodMs = 200, CastsBack = 6;
            late = 0;
            if (IsStep(shown[cast]) || IsBlow(shown[cast])) return -1;
            int its = other.FindIndex(s => s.F[0] == shown[cast].F[0] && s.T > shown[cast].T && s.T - shown[cast].T <= _rules["wst"].WithinMs + TwoOfThemMs), found = its;
            if (its < 0) return -1;
            late = other[its].T - shown[cast].T;
            long atMost = late;
            for (int back = 0; back < CastsBack; back++)
            {
                double stood = otherGame.HeldUp(shown[cast].T, other[its].T);
                if (stood >= StoodMs) return other[its].T - shown[cast].T <= stood + TwoOfThemMs ? found : -1;
                long casted = other[its].T;
                do cast--; while (cast >= 0 && IsStep(shown[cast]));
                do its--; while (its >= 0 && IsStep(other[its]));
                if (cast < 0 || its < 0 || IsBlow(shown[cast]) || shown[cast].F[0] != other[its].F[0] || other.Exists(s => IsStep(s) && s.T > other[its].T && s.T < casted - OneFrameMs)) return -1;
                long before = other[its].T - shown[cast].T;
                if (before < atMost - OneFrameMs) return -1;
                atMost = Math.Max(atMost, before);
            }
            return -1;
        }

        // The host's wizard was that much behind, so at the time of this swing it still made the one before, to the other side; its own came later, as long and to the same side
        // (swing-turn 2026-12-30_10-39-03, 120.3 s).
        private bool SwungLaterByACarriedDelay(string slot, Shown g, Func<Shown, bool> looksTheSame)
        {
            var here = _guest.InOrder("wst", slot);
            int cast = here.FindLastIndex(s => s.T <= g.Began + StillMs);
            return cast >= 0 && CarriedDelay(here, cast, _host.InOrder("wst", slot), _host, out long late) >= 0
                && _host.InOrder("pic", "w" + slot).Exists(r => new Shown(r) is var p && p.Clip == g.Clip && Math.Abs(p.Began - g.Began - late) <= TwoOfThemMs
                    && Math.Abs(p.R.T - p.Began - (g.R.T - g.Began)) <= TwoOfThemMs && looksTheSame(p));
        }

        // The second of two swings of a kind began on the guest while the host's game stood still in one long frame; there it began in the first frame after that
        // (swing-turn 2026-12-30_10-39-03, 119.8 s: 304 ms later).
        private bool BeganAgainAfterTheHostStoodStill(Shown one, List<Shown> host)
        {
            const int StoodMs = 200;
            return one.R.Key[0] == 'w' && _host.Feel("hitchMs").Exists(f => f.Num(1) >= StoodMs && f.T >= one.Began && f.T - f.Num(1) <= one.Began
                && host.Exists(o => o.Again && o.Clip == one.Clip && Math.Abs(o.Began - f.T) <= TwoOfThemMs));
        }

        // A wizard flinches anew with each blow, on every screen. In a long frame of one of them that is seen late, or not at all: the blow comes in it, and its picture begins again
        // as it ends (soak-versus-4p 2026-12-29_22-02-09, 778.9 s: a frame of 683 ms; 1830.5 s: 397 ms), or two blows come within one, and the recorder saw one picture all through,
        // whose rounds are fewer than its time (1236.7 s: 1.13 of 250 ms in 601 ms).
        // The rounds say it without a long frame too: forty blows came one frame after the other, so the picture stood at its beginning at every look, 0.00 rounds in 600 ms
        // (moments-random-versus 2026-12-30_23-32-58, 78.1 s).
        // Only for the very blow that this picture began with, told on both screens, and no later than the frame that held it up. Without a long frame and with all its rounds it is a fault.
        private bool FlinchedAtTheSameBlow(Shown one, List<Shown> others, bool onGuest)
        {
            const int HeldMs = 200, LostMs = 100;
            if (one.R.Key[0] != 'w' || one.Clip != "Hurt") return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            string slot = one.R.Key[1..];
            bool Held(Recording game, long blow, long began) => began >= blow - StillMs && began - blow <= game.LongestFrame(blow, Math.Max(blow, began)) + TwoOfThemMs;
            var blow = here.InOrder("blow", slot).FindLast(b => b.T <= one.Began + StillMs);
            var its = blow == null ? null : there.InOrder("blow", slot).Find(b => b.F[0] == blow.F[0]);
            if (its == null || !Held(here, blow!.T, one.Began)) return false;
            if (others.Exists(o => o.Clip == one.Clip && o.Began <= its.T && o.R.T >= its.T && o.WholeMs > 0 && o.GameMs - o.Rounds * o.WholeMs >= LostMs)) return true;
            // If the next frame is a long one too, this one counts as over so much earlier: 39 ms before the blow at 778.9 s.
            if (Math.Max(here.LongestFrame(blow.T, one.Began), there.LongestFrame(its.T - HeldMs, its.T + TwoOfThemMs)) < HeldMs) return false;
            // At 778.9 s the next blow came 74 ms later: the new picture is too short to count, but the one before it ended with this blow. That one can be missing among
            // the others: of its 758 ms the frame took 683, and 42 ms of the game's time are a glimpse. So the recording is asked.
            return others.Exists(o => o.Clip == one.Clip && o.Again && Held(there, its.T, o.Began))
                || there.InOrder("pic", one.R.Key).Exists(r => WithoutSide(r.F[0]) == one.Clip && Math.Abs(r.T - its.T) <= TwoOfThemMs);
        }

        // A body that is struck anew flinches from the beginning, and if the recorder did not look at that moment, it goes on with the picture of before: a knight was struck three
        // times around a frame of 134 ms, and the host's picture went 0.20 rounds in 226 ms (moments-random 2026-12-31_00-53-32, 140.5 s). Only if a blow lies in it from which on it
        // went as far as it says, and the other screen has that blow too. The other's picture must be as fast as it should be, or be explained in the same way.
        private bool StruckAgainUnseen(string key, Shown h, Shown g)
        {
            const int LostMs = 100;
            if (h.Clip != "Hurt" || !(h.WholeMs > 0) || !(g.WholeMs > 0)) return false;
            List<Rec> Blows(Recording game) => key[0] == 'w' ? game.InOrder("blow", key[1..]) : game.InOrder("est", key[1..]).FindAll(s => s.F[0] == "Hurt");
            bool Same(Rec one, Rec other) => key[0] == 'w' ? one.F[0] == other.F[0] : Math.Abs(one.T - other.T) <= SameStepMs / 2;
            bool Lost(Shown p) => p.GameMs - p.Rounds * p.WholeMs >= LostMs;
            bool Again(Shown p, Recording game, Recording other) => Lost(p) && Blows(game).Exists(b => b.T > p.Began + StillMs && b.T <= p.R.T
                && Math.Abs(p.R.T - b.T - p.Rounds * p.WholeMs) <= TwoOfThemMs && Blows(other).Exists(o => Same(b, o)));
            bool host = Again(h, _host, _guest), guest = Again(g, _guest, _host);
            return (host || guest) && (host || !Lost(h)) && (guest || !Lost(g));
        }

        // The host's wizard stood for 50 ms between two casts, just long enough to count. The guest's copy began the second one 32 ms after that wizard had begun to stand
        // (hard, 434.2 s): what was left to be shown is shorter than what counts. Only if the copy did the cast before for as long as the host's: one that is cut short is a fault.
        private bool LessThanAGlimpseLeft(List<Rec> shown, Rec step, List<Rec> other)
        {
            int glimpse = _rules["wst"].GlimpseMs, i = shown.IndexOf(step);
            if (!IsStep(step) || i < 1 || i + 1 >= shown.Count || IsStep(shown[i - 1]) || IsStep(shown[i + 1]) || shown[i + 1].T - step.T > glimpse + OneFrameMs) return false;
            int next = other.FindIndex(s => s.T > step.T && s.F[0] == shown[i + 1].F[0]);
            return next > 0 && other[next].T - step.T < glimpse && other[next - 1].F[0] == shown[i - 1].F[0] && Math.Abs(other[next - 1].T - shown[i - 1].T) <= SameStepMs
                && other[next].T - other[next - 1].T >= step.T - shown[i - 1].T;
        }

        // The host's game took 106 ms for one picture right after a wizard had begun a row of casts, so the guests heard of the first that much later, and the whole row came later there. A blow
        // ended the last of them 14 ms before it would have been over; the host's was over, and stood until that blow (moments-random-fight 2026-12-31_01-03-25, 182.7 s, both guests). Only a row
        // that is the same on both, without a stand in it, that is no later than that picture took and two frames, and a last cast that lasted less long than the host's.
        private bool StoodAfterARowThatALongFrameHeldUp(List<Rec> host, Rec stand, List<Rec> guest)
        {
            int i = host.IndexOf(stand);
            if (stand.F[0] != "Idle" || i < 1 || i + 1 >= host.Count || !IsCast(host[i - 1]) || !IsBlow(host[i + 1])) return false;
            int k = guest.FindIndex(r => r.F[0] == host[i + 1].F[0] && Math.Abs(r.T - host[i + 1].T) <= SameStepMs);
            if (k < 1 || guest[k - 1].F[0] != host[i - 1].F[0] || guest[k].T - guest[k - 1].T >= stand.T - host[i - 1].T) return false;
            long late = guest[k - 1].T - host[i - 1].T;
            int h = i - 1, g = k - 1;
            while (h > 0 && g > 0 && IsCast(host[h - 1]) && host[h - 1].F[0] == guest[g - 1].F[0]) (h, g) = (h - 1, g - 1);
            return late > 0 && _host.Feel("hitchMs").Exists(f => f.T > host[h].T && f.T <= guest[g].T + UsualFrameMs && late <= f.Num(1) + 2 * UsualFrameMs);
        }

        // Blow after blow met a knight on the host while its frames took 62 to 137 ms, and it flinched anew each time, as on the guests. No frame showed the picture at its
        // beginning, so the recorder saw one picture: 726 ms of the game's time, and only 260 ms further on (fire, 390.4 s).
        private bool FlinchedAnewInLongFrames(string key, Shown one, List<Shown> others, bool onGuest)
        {
            const int LostMs = 100;
            if (key[0] != 'e' || one.Clip != "Hurt" || !onGuest) return false;
            var began = _guest.InOrder("est", key[1..]).FindLast(s => s.T <= one.Began + StillMs);
            return began != null && began.F[0] == "Hurt" && one.Began - began.T <= TwoOfThemMs
                && _host.InOrder("est", key[1..]).Exists(s => s.F[0] == "Hurt" && Math.Abs(s.T - began.T) <= SameStepMs / 2 && _host.HeldUp(s.T - LongMs, s.T + LongMs) >= _rules["feel"].FrameMs
                    && others.Exists(o => o.Began <= s.T && o.R.T >= s.T && o.WholeMs > 0 && o.GameMs - o.Rounds * o.WholeMs >= LostMs));
        }

        // An attack puts its picture on again at a point of its own while the state goes on: a big ghoul's second stroke, 381 ms later in a game that had frames of 165, 212 and
        // 134 ms just before (fire, 511.4 s). As LateInLongFrames, with the state in which it is. Only that stroke: no other attack is known to do so late in itself.
        private bool PutOnLateInLongFrames(string key, Shown one, List<Shown> host, List<Shown> guest, bool onGuest, int withinMs)
        {
            if (key[0] != 'e' || one.State != "" || !(one.From is 0.33 or 0.55) || !one.Clip.StartsWith("AttackRight", StringComparison.Ordinal) || PrefabOf(key[1..], one.Began) != "GhoulLarge") return false;
            Rec? In(Recording game, Shown p) => game.InOrder("est", key[1..]).FindLast(s => s.T <= p.Began);
            var (mine, theirs) = onGuest ? (_guest, _host) : (_host, _guest);
            Rec? state = In(mine, one);
            if (state == null || IsBlow(state)) return false;
            bool Same(Shown o) => o.Again && o.R.F[0] == one.R.F[0] && o.From == one.From;
            Shown? Nearest(List<Shown> all, Shown to) => all.FindAll(Same).OrderBy(o => Math.Abs(o.Began - to.Began)).FirstOrDefault();
            var there = Nearest(onGuest ? host : guest, one);
            if (there == null || !ReferenceEquals(Nearest(onGuest ? guest : host, there), one) || In(theirs, there)?.F[0] != state.F[0]) return false;
            var (h, g) = onGuest ? (there, one) : (one, there);
            return g.Began > h.Began && g.Began - h.Began - withinMs <= _guest.LongestFrame(h.Began, g.Began);
        }

        // The last boss swings its scythe with the picture held at the beginning in each frame of the wind-up, and puts the same one to the half for the stroke, like the
        // flame spirit of PutOnByItsStrokes. All of the wind-up lay in a frame of 88 ms on the host, so there only the half was seen (hard, 1061.2 s; air 1194 s).
        private bool PutOnByTheScythe(string key, Shown h, Shown g)
        {
            const string Scythe = "FinalBossSuperScythe";
            bool Swings(Recording game, Shown p) => game.InOrder("est", key[1..]).FindLast(s => s.T <= p.Began)?.F[0] == Scythe;
            return key[0] == 'e' && g.Clip is "Forehand" or "Backhand" && Math.Min(h.From, g.From) == 0 && Math.Max(h.From, g.From) == 0.5
                && Math.Abs(h.GameMs - g.GameMs) <= SameLongMs && Swings(_host, h) && Swings(_guest, g);
        }

        // The museum of the tutorial shows a fire blast every 5 s that turns by its own clock for 2 s, and leaves three puffs of smoke where it ends. No player
        // has a part in it. A long frame just as it ends leaves it at the turn of the frame before (tutorial-path-3p 2026-12-29_16-18-09, 29.6 s: 409 ms, 20 degrees short).
        // So: at the show's own place, in the frame after a long one, and all three puffs as far from its middle as on the other screen: turned, and nothing else.
        private bool EndOfTheMuseumsBlastInALongFrame(Rec h, Rec g)
        {
            const string Smoke = "SmokeEmitter", Museum = "Tutorial";
            const double X = 81, Y = -19.38, Reach = 5.5, AsFar = 0.1;
            const int LongMs = 100, NextFrameMs = 30, TogetherMs = 150, Puffs = 3;
            if (h.F[0] != Smoke || g.F[0] != Smoke || Math.Abs(h.T - g.T) > TogetherMs || SceneAt(_host, h.T) != Museum || SceneAt(_guest, g.T) != Museum) return false;
            static double Out(Rec puff) => Math.Sqrt(Math.Pow(puff.Num(1) - X, 2) + Math.Pow(puff.Num(2) - Y, 2));
            static bool AfterALongFrame(Recording game, Rec puff) => game.Feel("hitchMs").Exists(r => r.Num(1) >= LongMs && Math.Abs(r.T - puff.T) <= NextFrameMs);
            static List<double> All(Recording game, Rec puff) => game.OfItsFrame(game.InOrder("cos"), puff.T)
                .Where(c => c.F[0] == Smoke && Out(c) <= Reach).Select(Out).OrderBy(far => far).ToList();
            if (!AfterALongFrame(_host, h) && !AfterALongFrame(_guest, g)) return false;
            var (there, here) = (All(_host, h), All(_guest, g));
            return Out(h) <= Reach && Out(g) <= Reach && there.Count == Puffs && here.Count == Puffs && there.Zip(here).All(p => Math.Abs(p.First - p.Second) <= AsFar);
        }
    }
}
