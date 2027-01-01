using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A ball of Chaos Basic that has come to a stand strikes once more if it has room. The host says whether his has. If that word takes longer than the ball stands, a guest's goes by its
        // own walls, and is ended as soon as the word says otherwise (the mod's RoomForStroke; stopped-ball 2026-12-30_12-33-57, 38.4 s). The guest writes "over" then: whose, what, and where the
        // host's stood. That excuses the one stroke of this wizard and arcana that began there and ended with that word, and nothing that went on.
        // The same with a boomerang whose host's was over on its way out: the own one had turned by then and struck as it did (soak-versus-4p 2026-12-30_08-25-10, 1758.4 s). It hovers where it
        // turned, and that place is written.
        private bool EndedByTheLateWord(Rec stroke)
        {
            const double There = 1; // two screens have a wizard up to a quarter of a unit apart, and what it threw at a wall a little more
            if (stroke.Kind != "atk" || EndOf(_guest, stroke) is not { } end) return false;
            return _guest.InOrder("over", stroke.F[0]).Exists(word => word.F[0] == stroke.F[1] && word.T >= stroke.T && (Math.Abs(word.T - end.T) <= TwoFramesOfABlowMs || end.T > word.T && _guest.AtMostAFrame(word.T, end.T))
                && Math.Abs(word.Num(1) - stroke.Num(2)) <= There && Math.Abs(word.Num(2) - stroke.Num(3)) <= There);
        }

        // A Phantom Lancer leaps 0.13 to 0.5 s after it has come, with dust and a sound, or vanishes with a flash and a crackle at its portal if it finds nobody (cast-back-lancers-versus
        // 2026-12-30_13-24-01, 16.9 s, 9 ms before the word). The host's wizard was hit before it called them, and the word was there 0.05 s after the leap: the player had seen
        // it (cast-back-lancers 2026-12-30_12-50-46, 12.7 s). Only at the place of a lancer that went with that word, between its coming and its going.
        private bool DeedOfALancerTakenBack(Rec shown)
        {
            const int SameMs = 20;
            const int SoonestMs = 100; // the flash with which it comes is not meant
            const double SamePlace = 0.1, PortalAbove = 1;
            bool leaps = shown.F[0] is "DustEmitter" or "StandardJump";
            if (!leaps && shown.F[0] is not ("ChaosLightningBurst" or "ChaosLightningCrackle")) return false;
            double above = leaps ? 0 : PortalAbove;
            return WentWithItsThing().Any(lancer => lancer.F[0].StartsWith("PhantomLancer.", StringComparison.Ordinal) && lancer.T + SoonestMs <= shown.T
                && Math.Abs(shown.Num(1) - lancer.Num(1)) <= SamePlace && Math.Abs(shown.Num(2) - above - lancer.Num(2)) <= SamePlace
                && _guest.Of("gone").Any(word => word.F[0] == "PhantomLancer" && word.T >= shown.T && OffItsMaking(word, word.Num(2) * 1000, lancer.T) <= SameMs));
        }

        // The burst and the sound of such a stroke: they come in the frame in which it begins, beside it.
        private bool OfAStrokeTheLateWordEnded(Rec shown)
        {
            const double Beside = 1.5; // the burst is shown 1.25 units ahead of the stroke
            string arcana = shown.F[0] switch { "DashAirBurst" or "ChaosBurst" or "ChaosBall" => "UseChaosBasic", "IceSolidify" or "IcicleBreakEffect" => "UseIceBoomerang", _ => "" };
            if (arcana == "") return false;
            return _guest.InOrder("atk").Any(stroke => stroke.F[1] == arcana && _guest.AtMostAFrame(Math.Min(stroke.T, shown.T), Math.Max(stroke.T, shown.T))
                && Math.Abs(stroke.Num(2) - shown.Num(1)) <= Beside && Math.Abs(stroke.Num(3) - shown.Num(2)) <= Beside && EndedByTheLateWord(stroke));
        }
    }
}
