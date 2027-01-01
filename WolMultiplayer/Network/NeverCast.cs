namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a press that the host's wizard met in a stun, with which the wizard here cast more than once: its button was held, and
    /// it began again after a blow. The first of those casts goes at once (the host never made it). The later ones may be the host's
    /// too, which casts with a held button once it is free, so they go only when the host's wizard has had that chance: it stands free,
    /// has met the input at which the wizard here was out of that arcana, and was never seen casting it (refused-sweep-lightning
    /// 2026-12-28_07-01-34: the second nova of a refused Shock Nova struck on its player's screen).
    /// </summary>
    internal sealed class NeverCast
    {
        /// <summary>
        /// Guest: a blow or death ended what the host's wizard did as it had met the input "met", and a later strike of a held button had begun here with the input "beganAt". That is six inputs back at most,
        /// a tenth of a second, and no cast is over by then: so the host's was still in it, and then the word names it (ended), or had never begun it. The input with the press can be met
        /// all the same: an orb of fire flew for 0.84 s and struck, whose wizard had died on the host 36 ms after the press, before its cast (soak-coop-3p 2026-12-30_08-35-52, 1847.8 s).
        /// </summary>
        internal static bool WasNot(CastId here, CastId ended, ushort beganAt, ushort met) =>
            here.IsKnown && beganAt != 0 && !here.Equals(ended) && (short)(met - beganAt) <= UnfiredShots<object>.NearInputs
            && !(ended.IsKnown && (short)(ended.Press - here.Press) > 0); // a dash with a later press may have cut it short there

        /// <summary>
        /// Guest: the word of a blow, a death, a fall and a pull names the newest press with which the host's wizard had begun a cast (begun, 0 = not known). With a later one it never
        /// began any, however long ago that is. Not by the inputs in between: a dash is over within six of them, and one that ended over a pit lost its wind on the guests (steps-cut-2
        /// 2026-12-30_13-45-21), while a host that met nine at once kept an orb that never was (fallen-press-versus 2026-12-30_13-49-42).
        /// A held basic arcana strikes on with one press: those later strikes go by the inputs.
        /// </summary>
        internal static bool NeverBegan(CastId here, CastId ended, ushort begun, ushort beganAt, ushort met) =>
            here.IsKnown && begun != 0 && !here.Equals(ended)
            && ((short)(here.Press - begun) > 0 || here.Skill == 0 && here.Number > 1 && WasNot(here, ended, beganAt, met));

        /// <summary>
        /// Guest: a word named this cast, or a later one of the same press, as the one that a blow cut (named): so the host's wizard did begin it. A second blow within a tenth of a second finds
        /// that wizard stunned and names none, and by its inputs the strike seemed never to have begun: a Shock Touch stood for 1.0 s on the host and 0.04 s on two guests
        /// (versus-match-lightning 2026-12-31_12-49-54, 109.6 s).
        /// </summary>
        internal static bool WasNamed(CastId here, CastId named) =>
            here.IsKnown && named.IsKnown && here.Skill == named.Skill && here.Press == named.Press && here.Number <= named.Number;

        /// <summary>Host: the newest press among the last casts of a wizard, as seen from the input that it has met. None, or too long ago to be told by a number: one long ago.</summary>
        internal static ushort NewestPress(System.Collections.Generic.IEnumerable<CastId> last, ushort met)
        {
            if (met == 0) return 0;
            const int LongAgo = -30000, JustAhead = 60; // further ahead than a second: the numbers have gone round since
            int newest = LongAgo;
            foreach (var cast in last)
            {
                int since = (short)(cast.Press - met);
                if (cast.IsKnown && since <= JustAhead && since > newest) newest = since;
            }
            ushort press = (ushort)(met + newest);
            return press == 0 ? ushort.MaxValue : press; // 0 says that nothing is known
        }

        private struct Watched
        {
            public ushort Press, OutAt;
            public int Casts;
            public bool Out, Done;
        }

        // The newest refused press of each button, and the one before: it can still be waited for when the next is refused.
        private readonly Watched[] _newest = new Watched[InputState.Skills], _before = new Watched[InputState.Skills];

        /// <summary>
        /// With each news of the host's wizard. press: number of the last press of this button, casts: those begun here with it.
        /// refused: the host's met it in a stun. hostCasts, hostFree: the host's wizard casts this arcana, or stands or walks. met:
        /// the newest input it has met. here: the wizard here is casting this arcana. inputHere: the newest input here. Returns the
        /// press whose later casts go now, or 0.
        /// </summary>
        internal ushort Look(int skill, ushort press, int casts, bool refused, bool hostCasts, bool hostFree, ushort met, bool here, ushort inputHere)
        {
            if (refused && press != 0 && press != _newest[skill].Press)
            {
                _before[skill] = _newest[skill];
                _newest[skill] = new Watched { Press = press };
            }
            ushort none = Look(ref _before[skill], press, casts, hostCasts, hostFree, met, here, inputHere);
            // One a call: should both be due, the newer one comes with the next.
            return none != 0 ? none : Look(ref _newest[skill], press, casts, hostCasts, hostFree, met, here, inputHere);
        }

        private static ushort Look(ref Watched one, ushort press, int casts, bool hostCasts, bool hostFree, ushort met, bool here, ushort inputHere)
        {
            if (one.Press == 0 || one.Done) return 0;
            if (press == one.Press && casts > one.Casts) one.Casts = casts;
            if (hostCasts) one.Done = true; // what was cast here later is the host's as well
            else if (here) one.Out = false;
            else if (!one.Out)
            {
                one.Out = true;
                one.OutAt = inputHere;
            }
            else if (hostFree && (short)(met - one.OutAt) >= 0)
            {
                one.Done = true;
                if (one.Casts > 1) return one.Press;
            }
            return 0;
        }
    }
}
