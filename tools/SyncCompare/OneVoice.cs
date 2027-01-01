using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // All Magma Bombs of a screen share one source for the sound of their orbs: only the first of several plays it, from its own place (the game's MagmaBomb.HandleAudio). Two wizards dashed
        // together; the guest's own bomb formed 56 ms before the friend's, on the host both in one frame, the friend's first: 1.6 units apart (soak-versus-4p 2026-12-30_15-26-47, 1189.1 s).
        // Only if on both screens an orb formed at both places in that moment. Its smoke says so, also the one that the recorder left out beside another.
        private bool OneVoiceForTwoOrbs(Rec h, Rec g)
        {
            const string Loop = "IgnitionOrbLoop", Smoke = "SmokeSmallEmitter";
            const int TogetherMs = 100;
            const double SmokeAbove = 2, AtIt = 0.5;
            return h.F[0] == Loop && g.F[0] == Loop && new[] { _host, _guest }.All(game => new[] { h, g }.All(sound => Forms(game, sound)));
            bool Forms(Recording game, Rec sound) => Between(game.InOrder("cos"), sound.T - TogetherMs, sound.T + TogetherMs).Concat(Between(game.InOrder("hid"), sound.T - TogetherMs, sound.T + TogetherMs))
                .Any(s => s.F[0] == Smoke && Math.Abs(s.Num(1) - sound.Num(1)) <= AtIt && Math.Abs(s.Num(2) - SmokeAbove - sound.Num(2)) <= AtIt);
        }
    }
}
