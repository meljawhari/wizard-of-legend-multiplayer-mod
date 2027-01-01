using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// One wizard's presses and its hit stun. The game ignores a press during the stun, and the stun ends
    /// a little later on a guest than on the host. A spell cast right after it would be missing there, so
    /// the host says which inputs its wizard met while it was stunned.
    /// </summary>
    internal sealed class StunnedInput
    {
        internal const int Known = 32; // inputs, about half a second; further apart: the player joined again

        /// <summary>
        /// The word about one button that is up again reaches further back. A tap waits for up to PressQueue.LoneTapMs while the wizard here is in another cast, and as it goes up the count
        /// jumps to the newest input, some 40 after the press: the word was gone in the next frame, and with it the only message that had it, if that one was sent at all (stun-edge-versus
        /// 2026-12-30_09-19-12, signature-let-go). A standstill of the host that drops the presses lasts two seconds or more (PressQueue.AllAreOld), 120 inputs. The wire has a byte. Not for a button that is still down: the wizard can yet cast with that press, and nobody may take that cast back.
        /// </summary>
        internal const int LetGoKnown = 250;

        internal enum Fate
        {
            Works,
            Wait,       // the host has not said yet
            Ignored,    // the host's wizard was stunned
            EndsStun,   // the host's wizard is free already
            CutShort    // own wizard: the host's cast and was hit out of it by the blow shown here
        }

        /// <summary>
        /// The signature is the one arcana that the game begins out of a stun, while its button is down (Player.HandleOverdrive); ice holds it back. Such a
        /// press works although it was met in a stun. The guests were told that it did nothing: they swallowed it, or took the cast back, and
        /// the host's strikes were seen by the host alone (refused-sweep-earth 2026-12-28_03-29-11, 123.7 s). instead: a relic heals with the full meter.
        /// </summary>
        internal static bool SignatureEndsIt(string state, string? queued, bool ready, bool buttonDown, bool airborne, int hp, bool instead) =>
            state == "Hurt" && !IceWins(queued) && ready && buttonDown && !airborne && hp > 0 && !instead;

        /// <summary>
        /// Host: a stun begins. Whether something came of a button's last press here, or may still. A signature begins out of the stun only while its button is down: one that was let go
        /// already, while the wizard was in another cast, counted too, so nobody was told and its ball flew on on both guests' screens for 0.7 s (moments-random-versus
        /// 2026-12-29_21-53-22, 81.0 s). The basic arcana is never taken back: a press of it asks for the next blow.
        /// </summary>
        internal static bool SomethingComesOf(bool basic, bool readySignature, bool buttonDown, int casts) => basic || casts > 0 || readySignature && buttonDown;

        /// <summary>
        /// The game puts a wizard into ice in the next frame, and a signature pressed in that one took the place of the ice: it flew on the host while the others showed
        /// the ice for 1.2 s (moments 2026-12-28_12-33-32, 510.6 s). Now the ice comes first, on every screen.
        /// </summary>
        internal static bool IceWins(string? queued) => queued == "Frozen";

        /// <summary>
        /// Host: a press that meets the wizard like this does nothing. Not only a stun: also one that is about to begin, death, a fall and the way back from it. The
        /// guests were told that such a press had worked, so they kept its shots and its cooldown (moments 2026-12-28_12-33-32, shot.press.freeze, .death and .fall).
        /// </summary>
        internal static bool TakesNoPress(string state, string? queued) => IsHelpless(state) || queued != null && IsHelpless(queued);

        /// <summary>
        /// Guest, own wizard: a press that comes now meets a stun. Ice begins only in the wizard's next frame, and a press in that very frame was neither a cast nor one that
        /// met a stun, so nobody kept it: the host's wizard was out of the ice already and cast, and its player saw no Chaos Sword Storm at all, only its cooldown refusing
        /// the next one 1.9 s later (moments-random-fight 2026-12-29_19-04-59, 236.5 s).
        /// </summary>
        internal static bool MeetsStun(string state, string? queued) => state == "Hurt" || state == "Frozen" || queued == "Hurt" || queued == "Frozen";

        /// <summary>
        /// Guest: the stun ends now, by the host's word. A blow that breaks the ice lets the wizard out of it only at the beginning of its next frame. If that word was here in the same
        /// frame, the way out was still to come: it led from standing to standing, and used up the wizard's turn. A press in that frame did nothing at all, and nobody
        /// kept it, for there was no stun: the host's wizard cast a Flak Field that its player never saw (soak-versus-4p 2026-12-30_08-25-10, 976.0 s). What else waits, new ice or a fall, still comes.
        /// </summary>
        internal static bool IsWayOut(string? queued, string free) => queued == free;

        private static bool IsHelpless(string state) => state == "Hurt" || state == "Frozen" || state == "Dead" || state == "Fall" || state == "TeleToLoc";

        /// <summary>
        /// Guest, own wizard: it is in its signature, and now comes a blow that the host's had before it met that press. Out of that stun the host's
        /// wizard casts all the same, so the blow does not stop this one. press: of that cast. met: the newest input the host's had met at the blow.
        /// cut: the blow ended this very cast there. Else the press itself can be the newest one: it had arrived, the blow came before the wizard's turn, and in that turn
        /// the signature began out of the stun (OrdersTests). follows: the host says just that (HitOutcome.SignatureFollows). The newest input alone does not tell: another
        /// one mostly arrives between the press and the wizard's turn, and both guests stunned the cast and made it a second time (moments-random-fight
        /// 2026-12-29_14-46-28, 420.9 s: 21 balls of chaos twice).
        /// </summary>
        internal static bool SignatureOutlasts(bool inSignature, ushort press, ushort met, bool freezes, bool cut, bool follows) =>
            inSignature && press != 0 && !freezes && (follows && !cut || (short)(press - met) > (cut ? 0 : -1));

        /// <summary>The host's wizard had not met this press when the blow came. press: 0 = not known. met: see SignatureOutlasts.</summary>
        internal static bool PressedAfter(ushort press, ushort met) => press != 0 && (short)(press - met) > 0;

        private bool _any, _hitHere;
        private ushort _metAtHit;

        /// <summary>The newest input the host's wizard has met.</summary>
        internal ushort Newest { get; private set; }

        /// <summary>Bit n: that one was stunned when it met the input n before the newest.</summary>
        internal uint Stunned { get; private set; }

        /// <summary>
        /// Host: the wizard meets this input, and those since the last one, stunned or not. What it does
        /// with the same input in later frames says nothing about a press.
        /// </summary>
        internal void Record(ushort seq, bool stunned)
        {
            int ahead = (short)(seq - Newest);
            if (_any && ahead == 0) return;
            if (!_any || ahead < 0 || ahead >= Known) Stunned = stunned ? 1u : 0u;
            else Stunned = (Stunned << ahead) | (stunned ? (1u << ahead) - 1u : 0u);
            Newest = seq;
            _any = true;
        }

        /// <summary>
        /// Host: a stun begins, and the wizard has begun no cast with this press, which it had met before: it was in the middle of another cast then, and the button
        /// was still down. On its player's own screen that other cast can have ended a frame sooner, and the press began one that nobody here ever made. So the press
        /// counts as met in the stun: it is taken back there and its cost is given back (moments-random 2026-12-28_22-25-18, 151.6 s: a Water Minion's cooldown of 12 s
        /// ran on its player's screen alone). One that is not recorded yet is marked by Record.
        /// </summary>
        internal void BeganNothing(ushort press)
        {
            int behind = (short)(Newest - press);
            if (_any && press != 0 && behind >= 0 && behind < Known) Stunned |= 1u << behind;
        }

        // For each button the press with which it began nothing though another button of the same input counts; 0 = none.
        private readonly ushort[] _nothing = new ushort[InputState.Skills];
        private readonly int[] _saidFor = new int[InputState.Skills]; // host: for how many inputs after that press

        /// <summary>
        /// Host: a stun begins. Two buttons can go down with one input, and the game takes one of them. That the other began nothing was said of the whole input, so
        /// the one that had cast was taken back too: the arrows of an Air Channel Dash were gone on both guests and flew on on the host (moments-random-fight
        /// 2026-12-29_07-06-55, 394.7 s). Such a word names its button now.
        /// </summary>
        /// <param name="presses">The last press of each button, 0 = none, or it was left out.</param>
        /// <param name="counts">Bit n: something came of button n's press, or may still: it has cast, or is the basic arcana's or a signature's that is ready.</param>
        /// <param name="nothing">Bit n: button n has begun nothing with its press.</param>
        /// <param name="letGo">Bit n: button n is up.</param>
        internal void StunBegins(ushort[] presses, int counts, int nothing, int letGo = 0)
        {
            for (int skill = 0; skill < _nothing.Length; skill++)
            {
                ushort press = presses[skill];
                if (press == 0 || (nothing & 1 << skill) == 0) continue;
                bool shared = false;
                for (int other = 0; other < _nothing.Length; other++) shared |= other != skill && presses[other] == press && (counts & 1 << other) != 0;
                bool up = (letGo & 1 << skill) != 0;
                if (shared || up) BeganNothingHere(press, skill, up);
                if (!shared) BeganNothing(press);
            }
        }

        /// <summary>Host: this button's press was a cast on its player's own screen, and nothing came of it here, though the wizard was in no stun (UnansweredPress).</summary>
        /// <param name="letGo">Its button is up.</param>
        internal void BeganNothingHere(ushort press, int skill, bool letGo)
        {
            _nothing[skill] = press;
            _saidFor[skill] = letGo ? LetGoKnown : Known;
        }

        /// <summary>What StunBegins and BeganNothingHere say of single buttons, eight bits for each: 0 = nothing, else 1 + how many inputs before the newest that press was.</summary>
        internal ulong ByButton
        {
            get
            {
                ulong all = 0;
                for (int skill = 0; skill < _nothing.Length; skill++)
                {
                    int behind = (short)(Newest - _nothing[skill]);
                    if (_any && _nothing[skill] != 0 && behind >= 0 && behind < _saidFor[skill]) all |= (ulong)(behind + 1) << 8 * skill;
                }
                return all;
            }
        }

        private bool BeganNothingAlone(ushort press, int skill)
        {
            if (!_any || press == 0 || skill < 0 || skill >= _nothing.Length || _nothing[skill] != press) return false;
            int behind = (short)(Newest - press);
            return behind >= 0 && behind < LetGoKnown; // the host says it for as long as it holds
        }

        /// <summary>
        /// Guest: the host says that nothing came of this button's press. The question for one arcana: Of knows the input only, and that can hold another button.
        /// </summary>
        internal bool Refuses(ushort press, int skill) => Of(press, false) == Fate.Ignored || BeganNothingAlone(press, skill);

        /// <summary>Guest: the host's word about this press has come and gone.</summary>
        internal bool IsPast(ushort press) => _any && (short)(Newest - press) >= LetGoKnown;

        /// <summary>Guest: the host's Newest, Stunned and ByButton.</summary>
        internal void Hear(ushort newest, uint stunned, ulong byButton = 0)
        {
            for (int skill = 0; skill < _nothing.Length; skill++)
            {
                int behind = (int)(byButton >> 8 * skill & 255) - 1;
                _nothing[skill] = behind < 0 ? (ushort)0 : (ushort)(newest - behind);
            }
            Newest = newest;
            Stunned = stunned;
            // No hit yet, an old one, or one from before the player joined again. The numbers wrap.
            if (!_any || Math.Abs((int)(short)(newest - _metAtHit)) >= Known) _metAtHit = (ushort)(newest - Known);
            _any = true;
        }

        /// <summary>
        /// Guest: a hit stuns the wizard on this screen. met: the newest input the host's wizard had met then.
        /// </summary>
        internal void Hit(ushort met)
        {
            if ((short)(met - _metAtHit) > 0) _metAtHit = met; // hits can arrive in another order
            _hitHere = true;
        }

        /// <summary>Guest: a press that was left out here may still become a cast: the host has not said yet, or its wizard casts it and the copy does so with the next word. casts: it is in that one.</summary>
        internal bool MayComeAfterAll(ushort press, bool casts) => _any && (casts || (short)(Newest - press) < 0);

        /// <summary>Guest: the host's wizard has met this press, and by the last news it does not cast with it. casts: it is in a cast, that one or another.</summary>
        internal bool LeftItOut(ushort press, bool casts)
        {
            int behind = (short)(Newest - press);
            return _any && !casts && behind >= 0 && behind < Known;
        }

        /// <summary>
        /// Guest: a blow comes so late that by the last news the host's wizard is out of that stun already. met: the newest input it had met at the blow. Its first
        /// copies were lost. It stunned for a frame, and that ended whatever the wizard here had begun meanwhile, as the host's had (OrdersTests).
        /// </summary>
        internal bool IsOver(ushort met) => _any && (Stunned & 1) == 0 && (short)(Newest - met) > 0;

        /// <summary>
        /// Guest: the host's wizard is free after the last hit shown here, so the stun ends here too. True once for each hit: a scene can
        /// stun a wizard as well, and there the screens are not in step.
        /// </summary>
        internal bool EndsWithHost(bool hostFree)
        {
            if (!_hitHere || !hostFree || (short)(Newest - _metAtHit) <= 0) return false;
            _hitHere = false;
            return true;
        }

        /// <summary>
        /// Guest: by the last news the host's wizard is in its stun. hostFree: it stands or walks. An attack is neither, but the input
        /// that began it was not met in a stun.
        /// </summary>
        internal bool HostIsStunned(bool hostFree) => _any && !hostFree && (Stunned & 1) != 0;

        // A copy that has seen all of its stun keeps it for so long at most. The next word or the next blow takes one trip.
        internal const float LongerSec = CopiedCast.LateSec;
        private const float SameStunSec = 0.1f; // it asks in every frame
        private float _longerSince, _askedAt = float.NegativeInfinity;

        /// <summary>
        /// Guest: the stun of a copy is over by its own clock. True: it stays stunned, for by the last news the host's wizard still is. Else it
        /// stood between two blows that follow each other without a pause on the host, when the news of the second took longer
        /// (fault-jitter-50-versus 2026-12-28_02-03-53, 75.9 s: 66 ms).
        /// </summary>
        internal bool StaysLonger(bool hostFree, float now)
        {
            if (!HostIsStunned(hostFree)) return false;
            if (now - _askedAt > SameStunSec) _longerSince = now;
            _askedAt = now;
            return now - _longerSince < LongerSec;
        }

        /// <summary>
        /// Guest: what an input does to its copy of another player's wizard, all its buttons together (of one: Refuses). blowToCome: the host's wizard was stunned before the host
        /// had this press, and the news of that blow is not here yet. With jitter the press can be the faster one, and the copy cast what the
        /// host's never did (fault-jitter-50-versus 2026-12-28_02-03-53, 71.4 and 81.2 s). The host's word about the press ends the waiting.
        /// castThere: the press is for the signature, and the host's wizard casts it. The blow of the same frame did not cut it short.
        /// </summary>
        internal Fate Of(ushort seq, bool stunnedHere, bool blowToCome = false, bool castThere = false)
        {
            int behind = (short)(Newest - seq);
            if (!_any || behind >= Known) return Fate.Works;
            // The stun can also end a moment earlier here: the last word counts until the next one.
            // It can also be from before the blow: the host says each input's fate once, and none came between the last word and
            // the blow. The copy cast then, free a little sooner than the host's (versus-match 2026-12-27_22-10-06, 274.9 and 300.5 s).
            if (behind < 0) return stunnedHere || blowToCome || (Stunned & 1) != 0 || (short)(Newest - _metAtHit) <= 0 ? Fate.Wait : Fate.Works;
            if ((Stunned & (1u << behind)) != 0) return Fate.Ignored;
            if (!stunnedHere) return Fate.Works;
            // Free at this press, but hit after it: that cut the cast short on the host.
            return castThere || (short)(seq - _metAtHit) > 0 ? Fate.EndsStun : Fate.Ignored;
        }

        /// <summary>
        /// Guest: what a press on the own wizard does that met a stun here. It is about a round trip ahead
        /// of the host's answer, but a wizard that is free already will be free when the press arrives.
        /// </summary>
        internal Fate OfOwn(ushort seq, int skill, bool stunnedHere)
        {
            if (BeganNothingAlone(seq, skill)) return Fate.Ignored;
            int behind = (short)(Newest - seq);
            if (_any && behind >= 0)
            {
                if (behind < Known && (Stunned & (1u << behind)) != 0) return Fate.Ignored;
                if (!stunnedHere || behind >= Known) return Fate.Works;
                return (short)(seq - _metAtHit) > 0 ? Fate.EndsStun : Fate.CutShort;
            }
            if ((Stunned & 1) != 0 || (short)(Newest - _metAtHit) <= 0) return Fate.Wait;
            return stunnedHere ? Fate.EndsStun : Fate.Works;
        }
    }
}
