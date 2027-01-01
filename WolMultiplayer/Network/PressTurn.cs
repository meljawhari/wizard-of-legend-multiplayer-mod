namespace WolMultiplayer.Network
{
    /// <summary>What the turn of a press hangs on: another player's wizard on this screen. Without types of the game, so that the tests ask in the mod's own order.</summary>
    internal interface IPressTaker
    {
        /// <summary>Guest: what became of this press on the host. signature: the button, if the press is for it, else -1.</summary>
        StunnedInput.Fate FateOf(ushort seq, ushort blow, int signature);
        byte Loadout { get; }
        bool IsFallen { get; }
        bool FliesBack { get; }
        bool IsStunned { get; }
        bool EndsItsStun(int signature);
        ushort LastBlow { get; }
        /// <summary>Host: the same, 0 if that was longer ago than any press from before it can be on its way.</summary>
        ushort RecentBlow { get; }
        /// <summary>A cast with this button is next.</summary>
        void Casts(int skill);
        int ColdRestMs(int skill);
        bool OwesShots(int shots);
        /// <summary>True: all is made, and the press comes in this same frame, or the cast would go on for one more.</summary>
        bool FireNow();
        /// <summary>casts: how many its player's own wizard had made with the last press of this button as it went up. See PressTurn.IsStillToCast.</summary>
        bool IsStillToCast(int skill, int casts);
        /// <summary>An arcana that is held was cast on the player's own screen, and is not begun here. but: not this button. inTheAir: only one that lifts the wizard.</summary>
        bool HeldIsToCome(int but, bool inTheAir);
        /// <summary>Guest: see PlayerStateSync.DoesNothing.</summary>
        bool DoesNothing(int idle, ushort seq);
    }

    internal static class PressTurn
    {
        /// <summary>
        /// The wizard here is busy and has not made all casts that its player saw with that press, so the button stays down for it. casting: the button of the arcana that it casts, -1 = none.
        /// slides: out of a dash; the game takes a button that is down as the slide ends, and none that went up before. begun: casts here with that press. casts: 0 = its player made none since the blow or parry that it met.
        /// One was enough for a press, and a slide did not count (refused-cold 2026-12-29_22-56-35 and refused-cold-versus 22-58-17: a dash held through a Fireball and let go as the second had
        /// begun, and a Fireball tapped right after the slide, were missing on the host, which was one to four frames behind).
        /// </summary>
        internal static bool IsStillToCast(int casting, bool slides, int skill, int begun, int casts) =>
            casts > 0 && (begun == 0 ? casting >= 0 || slides : begun < casts && (slides || casting >= 0 && casting != skill)); // its own casts in a row: CastsOwed

        /// <summary>
        /// A held arcana comes before a later press that did nothing on its player's screen. begun: its casts here with that press. waits: here it would have begun, and waits for the word.
        /// casting: the wizard here is in a cast. nextBegun: its next cast has begun on its player's own screen.
        /// Of the second cast and later ones too: an arcana that is held through a dash is cast again as the slide ends, and a lower button tapped right after was down at the end of
        /// the slide here and came out in its place. In a cast nothing has to wait for that: there the later press waits for its own word (HeldCasts.Waits).
        /// </summary>
        internal static bool HeldIsToCome(int begun, bool waits, bool casting, bool nextBegun) => begun == 0 ? waits || nextBegun : nextBegun && !casting;

        /// <summary>Whether the wizard sees the next input of the queue in this frame. False: it waits. fate: what it is to do with the press. input: what the wizard sees.</summary>
        internal static bool Comes(PressQueue presses, IPressTaker wizard, InputState input, bool host, int nowMs, int gameMs, out StunnedInput.Fate fate)
        {
            // Made as a ghost, for the ghost here: nothing that holds up a wizard concerns it. The host says of every press that a fallen wizard met that it did
            // nothing, and with that no other guest saw an emote or the dance of a friend's ghost (moments-random 2026-12-28_21-48-08, 120.1 s).
            if (presses.NextByFallen && wizard.IsFallen)
            {
                fate = StunnedInput.Fate.Works;
                return true;
            }
            fate = host || !presses.NextPresses ? StunnedInput.Fate.Works : wizard.FateOf(presses.NextSeq, presses.NextBlow, presses.NextSignature);
            if (fate == StunnedInput.Fate.Wait) return false;
            if (fate != StunnedInput.Fate.Ignored && presses.WaitsForLoadout(wizard.Loadout, nowMs)) return false;
            if (host && !wizard.IsStunned && presses.WasCutByBlow(wizard.RecentBlow)) // in the stun the press comes, and does nothing there
            {
                fate = StunnedInput.Fate.Ignored;
                return true;
            }
            if (presses.WaitsForLanding(wizard.FliesBack, nowMs)) return false;
            if (host && presses.WaitsForStun(wizard.IsStunned && !(presses.NextSigns && wizard.EndsItsStun(presses.NextCast)), wizard.LastBlow, nowMs)) return false;
            if (presses.NextCast >= 0) wizard.Casts(presses.NextCast);
            // On a guest too: the copy of the host's wizard refused a press that came some ms before the end of its cooldown here, stood for 0.1 s
            // and cast then (versus-match 2026-12-28_01-06-41, 283.9 s, all three guests).
            // The signature has a meter, no cooldown. A dash that met its cooldown at home is a plain one here too (ColdDashes): nothing to wait for.
            if (presses.NextCast >= 0 && !presses.NextPlain && (host || !presses.NextSigns) && presses.WaitsForCooldown(wizard.ColdRestMs(presses.NextCast), nowMs)) return false;
            if (fate == StunnedInput.Fate.Works && presses.NextShots > 0 && presses.WaitsForShot(wizard.OwesShots(presses.NextShots), nowMs) && !wizard.FireNow()) return false;
            int tapped = presses.NextEndsTap;
            if (tapped >= 0 && presses.WaitsForCast(wizard.IsStillToCast(tapped, presses.NextEndsCasts), gameMs))
            {
                presses.OthersGoUp(input);
                return false;
            }
            if (fate == StunnedInput.Fate.Works && presses.WaitsForHeld(presses.NextSigns ? wizard.HeldIsToCome(presses.NextSignature, true) : wizard.HeldIsToCome(presses.NextIdle, false), gameMs)) return false;
            if (!host && wizard.DoesNothing(presses.NextIdle, presses.NextSeq)) fate = StunnedInput.Fate.Ignored;
            return true;
        }
    }
}
