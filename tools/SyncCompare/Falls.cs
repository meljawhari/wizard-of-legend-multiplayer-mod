using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // A wizard falls into a pit: what the two screens show of it, picture by picture. In relics-duel two wizards strike each other into the same pit again and again.
    internal sealed partial class Comparer
    {
        // The game shrinks who falls for 0.3 s, 0.05 s after the fall began, and puts the body below the floor after half of that at the latest (Entity.FallState). A long
        // picture that begins before that moment and ends after the fall skips it: the game sets the size to nothing and looks at the layer no more. So nobody sees the body
        // on the wrong layer (relics-duel-11 2026-12-29_22-56-13, 18.9 s: 193 ms, from 202 to 395 ms of the fall; the sign of the other screen came too, "Actor 0").
        /// <param name="without">The screen that never had it.</param>
        private static bool FellInOneLongPicture(Rec sign, Recording shown, Recording without)
        {
            const int HalfMs = 200, OverMs = 350;
            if (sign.Key[0] != 'w' || !(sign.F[0] == "Layer.SubFloor" && sign.Num(1) == 1 || sign.F[0] == "Layer.Actor" && sign.Num(1) == 0)) return false;
            string slot = sign.Key.Substring(1);
            return FallAt(shown) is { } there && FallAt(without) is { } fall && Math.Abs(there.T - fall.T) <= SameStepMs
                && without.Hitches(fall.T + OverMs - StillMs, fall.T + HalfMs + StillMs).Any(frame => frame.T >= fall.T + OverMs - StillMs && frame.T - frame.Num(1) <= fall.T + HalfMs + StillMs
                    && frame.T - frame.Num(1) >= fall.T && !without.InOrder("wst", slot).Exists(s => s.T > fall.T && s.T < frame.T));

            // The fall that this sign belongs to, on either screen.
            Rec? FallAt(Recording game) => game.InOrder("wst", slot).FindLast(s => s.T <= sign.T) is { } last && last.F[0] == "Fall" && sign.T - last.T <= SignOfAFallMs ? last : null;
        }

        // A room had pulled the guest's wizard in, and its player let go of the stick just as it landed. The host's copy had landed already, and until the release was there it took one step: 50 ms, 0.3 units
        // (memory-floors 2027-01-01_08-22-13, 33.5 s). The guest's glided after it. Only the guest's own wizard, only the first step right after a flight that both had, as short as a release is under way, and only if
        // the guest's landed in that moment too and then stood.
        private bool SteppedAsItLanded(List<Rec> there, Rec step, List<Rec> here)
        {
            const int AtOnceMs = 35, StepMs = 70, LandedMs = 70, StandsMs = 300;
            int i = IndexIn(there, step);
            if (step.F[0] != "Run" || step.Key != _guest.Slot || i < 2 || i + 1 >= there.Count) return false;
            if (there[i - 1].F[0] != "Idle" || there[i - 2].F[0] != "TeleToLoc" || there[i + 1].F[0] != "Idle" || step.T - there[i - 1].T > AtOnceMs || there[i + 1].T - step.T > StepMs) return false;
            int flew = here.FindLastIndex(s => s.F[0] == "TeleToLoc" && Math.Abs(s.T - there[i - 2].T) <= _rules["wst"].WithinMs);
            return flew >= 0 && flew + 1 < here.Count && here[flew + 1].F[0] == "Idle" && Math.Abs(here[flew + 1].T - there[i - 1].T) <= LandedMs
                && (flew + 2 >= here.Count || here[flew + 2].T - here[flew + 1].T >= StandsMs);
        }

        private const int SignOfAFallMs = 700; // the fall, a long picture, and the next look at the body

        // The game plays no sound again within 0.05 s. Two wizards that fell 33 ms after one another sound once on the host and, 82 ms apart, twice on the guest
        // (relics-duel-11, 18.5 s). Whose fall it is the wizards' states say, so these two sounds are judged by them: a wizard that falls twice is a difference.
        private static readonly Dictionary<string, string> StateThatSounds = new Dictionary<string, string> { ["Fall"] = "Fall", ["FallRecover"] = "TeleToLoc" };

        /// <summary>The guest's sound and the next one like it are of two wizards.</summary>
        private bool OfTwoWizards(string name, Rec sound)
        {
            if (!StateThatSounds.TryGetValue(name, out string? state)) return false;
            return _guest.Of("wst").Where(s => s.F[0] == state && s.T >= sound.T - StillMs && s.T <= sound.T + TwiceMs).GroupBy(s => s.Key).ToList() is var wizards
                && wizards.Count > 1 && wizards.All(one => one.Count() == 1);
        }

        // A wizard's fall takes more than a second, so no player's own can begin again within 0.4 s.
        private void FellTwice()
        {
            foreach (var (name, state) in StateThatSounds)
                foreach (string slot in _guest.Of("wst").Select(s => s.Key).Distinct())
                {
                    List<Rec> here = Begun(_guest), there = Begun(_host);
                    for (int i = 1; i < here.Count; i++)
                    {
                        if (here[i].T - here[i - 1].T > TwiceMs || !Time.Steady(here[i].T, TwiceMs) || Between(there, here[i - 1].T - TwiceMs, here[i].T + TwiceMs).Count() != 1) continue;
                        Report("snd", here[i].T, $"wizard in slot {slot} {(state == "Fall" ? "fell into a pit" : "came back from a pit")} twice within {Words.Sec(TwiceMs)} on the guest, and once on the host");
                        break;
                    }
                    List<Rec> Begun(Recording game) => game.InOrder("wst", slot).FindAll(s => s.F[0] == state);
                }
        }
    }
}
