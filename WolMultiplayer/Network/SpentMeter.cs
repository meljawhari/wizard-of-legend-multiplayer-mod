namespace WolMultiplayer.Network
{
    // Guest: a wizard has used its signature on this screen, and the host's news may still be from before that.
    // Such news would fill the meter again, and a button that is still held would start the signature once more.
    // No Unity types: the unit tests link this file.
    internal sealed class SpentMeter
    {
        // Inputs until the host has surely acted on one it received: about a quarter of a second.
        internal const int ActedOnAfter = 15;
        // Further apart than any delay: the player joined again and counts from the start.
        internal const int FarApart = 120;

        private const int Soon = 120; // inputs: two seconds

        private bool _wasFull, _spent, _everSpent;
        private ushort _spentSeq;
        // Ready here and not on the host. For a moment that is the button press on its way; what lasts is a mistake.
        internal const float OnlyHereSec = 0.5f;

        private float _onlyHereSince = -1f;

        /// <summary>Whether the host's news is too old to say anything about this wizard's meter.</summary>
        /// <param name="full">the signature could be used here now</param>
        /// <param name="newest">the newest input of that player on this screen</param>
        /// <param name="applied">the newest input the news includes</param>
        internal bool IsOld(bool full, ushort newest, ushort applied)
        {
            if (_wasFull && !full)
            {
                _spent = _everSpent = true;
                _usedThere = _ranOutThere = false;
                _spentSeq = newest;
            }
            _wasFull = full;
            int since = unchecked((short)(applied - _spentSeq));
            _spent &= since < ActedOnAfter && since > -FarApart;
            _everSpent &= since < Soon;
            return _spent;
        }

        /// <summary>The news has just filled the meter, and the signature can be used before the next news comes.</summary>
        internal void Filled() => _wasFull = true;

        /// <summary>
        /// This wizard has just used its signature here, so its meter was full, also if no news has been read since Clear. The next news was from before the use, filled the
        /// meter again, and the signature looked ready for half a second more (spells-versus-air-guest 2026-12-29_23-34-34, 66.1 s).
        /// </summary>
        internal void Used() => _wasFull = true;

        /// <summary>
        /// The news has been taken over, with this much in the meter. A full one is ready in the next frame here, also when the host's wizard was
        /// not yet (its meter was full a frame before it was ready): pressed at once, the spent meter was filled again by the next news and the
        /// signature stayed ready here until it was taken back, with the sound of one that runs out (PlayerOverdriveExpire).
        /// </summary>
        internal void Took(float meter, ushort applied)
        {
            if (meter >= 100f)
            {
                _usesAtFull = _uses;
                if (!_filled) _filledAt = applied;
                Filled();
            }
            else _ranOutThere = true;
            _filled = meter >= 100f;
        }

        private bool _filled;
        private ushort _filledAt; // the newest input that the host had met when it first said so

        /// <summary>The host's wizard met this press after its meter was full, so there it was for the signature.</summary>
        internal bool IsForSignature(ushort press)
        {
            int since = unchecked((short)(press - _filledAt));
            return _wasFull && (_usedThere || since > 0 && since < FarApart);
        }

        private bool _knowsUses, _uses, _usedThere;

        /// <summary>
        /// The host's wizard has used its signature, and no news showed this screen its full meter. Only the newest news of a frame is read, and
        /// a button that is down uses the signature one or two frames after the meter is full. The copy cast the ordinary arcana
        /// (slam-lands-versus 2026-12-28_12-10-51, every signature of the host). Asked with every news, after IsOld.
        /// </summary>
        /// <param name="uses">changes with each use on the host</param>
        /// <param name="full">the signature could be used here now</param>
        internal bool MissedFull(bool uses, bool full)
        {
            bool used = _knowsUses && uses != _uses;
            _knowsUses = true;
            _uses = uses;
            return used && !full && !_spent;
        }

        /// <summary>Filled after MissedFull: whatever button is down, or comes, is the one that used it.</summary>
        internal void FilledForUse()
        {
            Filled();
            _filled = _usedThere = true;
        }

        /// <summary>Hardly anything fills a meter that fast, so this is worth a line in the log.</summary>
        internal bool IsSoonAfterSpent(ushort applied)
        {
            int since = unchecked((short)(applied - _spentSeq));
            return _everSpent && since >= 0 && since < Soon;
        }

        /// <summary>
        /// This news is left aside, but whether the host's signature is ready still counts. A ready one that runs out by itself looks like a use here (IsOld), and one that was filled anew on the host in that
        /// quarter of a second was taken for the old one: no flash and no sound of it on the guest (relics-12 2026-12-31_09-08-51, 132.4 s; relics-duel-6 2026-12-31_10-30-38, 154.0 s).
        /// </summary>
        internal void LeftAside(bool full) => _ranOutThere |= !full;

        private bool _ranOutThere; // since this one was used, news said that the host's is not full
        private bool _usesAtFull; // what the host said of its uses when this meter was last filled by its news

        /// <summary>
        /// The host's meter is full, this one was used a moment ago, and the host's wizard has not used its own since both were full: it is the same signature.
        /// Asked after MissedFull and before Took. Not if the host's ran out by itself in that moment and was filled anew: that one has just been earned, and the guests' wizards
        /// were given it without its sound (refused-sweep-water 2026-12-28_23-21-05, 273.2 s).
        /// </summary>
        internal bool IsGivenBack(ushort applied) => IsSoonAfterSpent(applied) && _uses == _usesAtFull && !_ranOutThere;

        /// <summary>Whether the host has said for a while that a signature that is ready here is not. Asked with every news.</summary>
        internal bool IsMistaken(bool readyHere, bool readyOnHost, float now)
        {
            if (!readyHere || readyOnHost) _onlyHereSince = -1f;
            else if (_onlyHereSince < 0f) _onlyHereSince = now;
            return _onlyHereSince >= 0f && now - _onlyHereSince >= OnlyHereSec;
        }

        internal void Clear()
        {
            _wasFull = _spent = _everSpent = _filled = _knowsUses = _uses = _usedThere = _usesAtFull = _ranOutThere = false;
            _onlyHereSince = -1f;
        }
    }
}
