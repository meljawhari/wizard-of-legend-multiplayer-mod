using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Hits go over the unreliable stream, each a few times. As a reliable message a lost one held up all
    // that followed, and a guest's wizard fell over up to a second after the hit (measured at 5 % loss),
    // or seconds after a break in the connection, when the host's had long walked on. A hit that does not
    // arrive within RepeatSec is not worth showing any more: HP, death and position come with PlayerState.
    internal sealed class HitNews : RepeatedNews
    {
        // After the first time. LiteNetLib puts what is sent within 15 ms into one packet.
        internal static readonly float[] RepeatSec = { 0.03f, 0.1f, 0.3f };

        internal HitNews() : base(RepeatSec) { }

        /// <summary>Host: numbers the hit and returns the message, which has to be sent at once.</summary>
        internal byte[] Add(WizardHit hit, float now) => Add(number =>
        {
            hit.Number = number;
            if (Stops(hit))
            {
                _held[hit.Slot] = number;
                _untold[hit.Slot] = now;
            }
            return WizardHitWire.Write(hit);
        }, now);

        /// <summary>
        /// Host: so long after a blow that stunned or froze, its number goes out once more, reliably (LastBlows). Later than its last copy, and than a guest keeps a hit for a
        /// wizard that lies there still (HeldHits). The hit itself is no news any more then, but its number is in the name of each cast that follows, and a guest that
        /// missed all copies, in a break of the line or while it loaded, knew none of them by its name until that wizard's next stun.
        /// </summary>
        internal const float TellSec = 0.9f;

        private readonly Dictionary<int, float> _untold = new Dictionary<int, float>(); // host: slot, and when its last blow was

        /// <summary>Host: the numbers that are to be told to all now, by slot, 0 = nothing about this one; null = none at all.</summary>
        internal ushort[]? ToTell(float now, int slots)
        {
            if (_untold.Count == 0) return null;
            ushort[]? numbers = null;
            for (int slot = 0; slot < slots; slot++)
            {
                if (!_untold.TryGetValue(slot, out float at) || now - at < TellSec) continue;
                _untold.Remove(slot);
                (numbers ??= new ushort[slots])[slot] = LastBlow(slot);
            }
            return numbers;
        }

        internal static bool Holds(WizardHit hit) => (hit.Flags & HitFlags.Stunned) != 0 || (hit.Effects & HitOutcome.Freeze) != 0;

        /// <summary>
        /// It took the wizard out of whatever it was casting: stunned, frozen, or into a parry. Such a hit has a number that every screen knows, and casts are counted from it
        /// (SwingCount, CastCount): one screen may have begun a cast just before it that another had not. A parry did not count, and it is the one after which a button that is
        /// still down goes on (Player.ParryState.FixedUpdate): the host's Flame Cross had one swing fewer before it, and made up for that one after its player had let go
        /// (playthrough-earth 2026-12-30_14-49-56, 348.7 s).
        /// </summary>
        internal static bool Stops(WizardHit hit) => Holds(hit) || (hit.Flags & HitFlags.Parried) != 0;

        /// <summary>The number of the newest hit that stopped this wizard here (Stops), 0 = none.</summary>
        internal ushort LastBlow(int slot) => _held.TryGetValue(slot, out ushort last) ? last : (ushort)0;

        /// <summary>
        /// Guest: the last blow of this wizard, from before it joined, or one whose news may have been lost (ToTell). One that has come here meanwhile is newer. Without it a guest who came back named every
        /// cast of a wizard that had ever been stunned otherwise than the host, whose copy struck with the other hand until the next stun
        /// (fault-dropout-8s-on-death-rejoin 2026-12-29_15-26-45, slot 2 from 107.6 to 111.0 s).
        /// </summary>
        internal void Told(int slot, ushort number)
        {
            if (IsToCome(slot, number)) _held[slot] = number;
        }

        /// <summary>Guest: the host's wizard had this blow before a press that is here already, and it was not shown yet. blow: 0 = none.</summary>
        internal bool IsToCome(int slot, ushort blow) => blow != 0 && (!_held.TryGetValue(slot, out ushort last) || (short)(blow - last) > 0);

        private readonly Dictionary<int, ushort> _held = new Dictionary<int, ushort>(), _thawed = new Dictionary<int, ushort>();

        /// <summary>
        /// Guest: a hit that stops the wizard, or breaks the ice, about to be shown. False when a later one was shown already: the first
        /// copy of this one was lost. The host's wizard is in what the later one did, and shown now, the wizard here would stay frozen.
        /// </summary>
        internal bool StillHolds(WizardHit hit)
        {
            bool stops = Stops(hit);
            if (!stops && (hit.Flags & HitFlags.Thaws) == 0) return true;
            if (IsAfter(_held, hit) || IsAfter(_thawed, hit)) return false;
            if (stops && _pulled.TryGetValue(hit.Slot, out ushort before) && (short)(hit.Number - before) <= 0) return false;
            // Apart: LastBlow is only what stopped the wizard.
            (stops ? _held : _thawed)[hit.Slot] = hit.Number;
            return true;
        }

        private readonly Dictionary<int, ushort> _turned = new Dictionary<int, ushort>(); // guest: the newest hit that said where the wizard looks

        /// <summary>
        /// Guest: a hit as it came is about to be shown: whether the wizard looks where it says. False when a later one, or the pull of a room, has said it already: the first copy of this one was
        /// lost. Its stun was left out then (StillHolds), but it still turned the wizard, which lay to the wrong side for 0.12 s, until CopyFacing turned it back
        /// (fault-lossy-5-versus 2027-01-02_12-14-43, 65.2 s: two blows of one frame, the first of them 30 ms after the second).
        /// </summary>
        internal bool StillTurns(WizardHit hit)
        {
            if (!Stops(hit) && !WizardHit.TurnsWhomItHits(hit.Flags)) return true; // it turns nobody
            if (IsAfter(_turned, hit) || _pulled.TryGetValue(hit.Slot, out ushort before) && (short)(hit.Number - before) <= 0) return false;
            _turned[hit.Slot] = hit.Number;
            return true;
        }

        private readonly Dictionary<int, ushort> _pulled = new Dictionary<int, ushort>(); // guest: the last blow before the host's wizard flew off

        /// <summary>
        /// Guest: a room has pulled this wizard to a place, and before is the last blow that had stopped the host's until then, 0 = none. That one, and any older one, stops it no more, should
        /// its news come only now. True if a later blow has stopped it here already: this blow overtook the pull, and the host's wizard flies no more.
        /// A parry counts as a blow does: it is a state of its own and ends the flight as well (Stops). A hit that only breaks the ice does not: it is no news of what the wizard does, and
        /// one from after the pull still has to break the ice of a later blow.
        /// </summary>
        internal bool PulledAfter(int slot, ushort before)
        {
            bool struck = _held.TryGetValue(slot, out ushort last) && (before == 0 || (short)(last - before) > 0);
            if (before == 0) return struck;
            _pulled[slot] = before;
            Told(slot, before);
            return struck;
        }

        private static bool IsAfter(Dictionary<int, ushort> shown, WizardHit hit) =>
            shown.TryGetValue(hit.Slot, out ushort last) && (short)(hit.Number - last) < 0;

        internal override void Clear()
        {
            base.Clear();
            _held.Clear();
            _untold.Clear();
            _thawed.Clear();
            _pulled.Clear();
            _turned.Clear();
        }
    }
}
