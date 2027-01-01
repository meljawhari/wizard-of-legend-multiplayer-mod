namespace WolMultiplayer.Network
{
    /// <summary>
    /// When the host says what is in the shared purse, and when a guest takes it. The host said so only after its own purse had changed. A guest whose purse changed alone (a cast that only
    /// that screen saw cost two gold) stayed wrong until the host's next change, and with it what counts by the gold: Armor Up With Gold was 0.14 on the host and 0.13 on both guests
    /// (moments-random 2026-12-29_13-49-11, purse 336 and 338 from 146.3 s to the end). So the host says it again from time to time. Such a repeated word may have left before
    /// the host heard of what the guest has just paid, so it only counts for a purse that has been left alone. No Unity type: the unit tests link this file.
    /// </summary>
    internal sealed class PurseWord
    {
        internal const float SettleSec = 0.5f; // by then the guests' relics have done the same
        internal const float RepeatSec = 10f, LeftAloneSec = 3f;

        private int _gold, _debt;
        private float _changedAt, _toldAt;
        private bool _told = true, _known;

        internal void Clear()
        {
            _told = true;
            _known = false;
            _gold = _debt = 0;
            _changedAt = _toldAt = 0f;
        }

        /// <summary>Host: a guest's purse has changed and this one has not.</summary>
        internal void TellAgain() => _told = false;

        /// <summary>Both, in every frame. Loading counts as a change: relics work then, not at the same time on every screen.</summary>
        internal void See(int gold, int debt, bool loading, float now)
        {
            bool changed = !_known || gold != _gold || debt != _debt;
            if (changed) _told = false;
            if (changed || loading) _changedAt = now;
            _known = true;
            _gold = gold;
            _debt = debt;
        }

        /// <summary>Host: whether to say it now. repeated: the guests have heard it before.</summary>
        internal bool Tells(float now, out bool repeated)
        {
            repeated = _told;
            if (!_known || now - _changedAt < SettleSec || _told && now - _toldAt < RepeatSec) return false;
            _told = true;
            _toldAt = now;
            return true;
        }

        /// <summary>Guest: whether this word counts.</summary>
        internal bool Takes(bool repeated, float now) => !repeated || _known && now - _changedAt >= LeftAloneSec;
    }
}
