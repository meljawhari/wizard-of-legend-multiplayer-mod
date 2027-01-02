using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>Is this still the shot that a cast made, so that the host's word may take it back?</summary>
    internal static class SameShot
    {
        /// <summary>
        /// A magnetic sphere and a shield that throws shots back leave a shot without an owner (MagSphere.HandleBiasMoveVector, Projectile.OnReflect). It is the same shot all the same,
        /// and one that the host never made has to go: a guest's fire ball flew on for 0.8 s and burst (soak-versus-4p 2026-12-30_15-26-47, 1009.9 s). Only one of a pool
        /// can have ended meanwhile and fly again for somebody else; the owner tells that.
        /// </summary>
        internal static bool IsStill(bool active, bool itsMakers, bool ofAPool) => active && (itsMakers || !ofAPool);
    }

    /// <summary>
    /// Guest: the last shots of one wizard on this screen, and which of them the host's wizard never fired, because it had
    /// fallen by then. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class UnfiredShots<T> where T : class
    {
        private readonly int _most;
        private const float LongestSec = 2f; // the numbers of the inputs wrap, and no fall is news for longer
        internal const int OfARelic = -1;    // made by a relic as the cast did its work
        internal const int AsItBegan = -3;   // made as the cast began: the host's has it too, however it was cut. Only one that never began there has not
        internal const int OfItsEnd = -2;    // left by the cast as it ended: the host's leaves it too, whatever cut it short
        internal const int NearInputs = 6;   // 0.1 s: two screens fire the same shot at about the same input

        private struct Shot
        {
            public T It;
            public int Skill, Left;
            public ushort Input, Press;
            public CastId Cast;
            public int Index; // in its cast, from 0; or OfARelic, OfItsEnd
            public float At;
        }

        private readonly List<Shot> _shots = new List<Shot>();

        // In 2 s. Sonic Boom's signature makes 36 shots and Aero Ripple's as many: with room for the 24 of a volley, a guest who was further ahead than that when the host's
        // word of the cut came had the first of them forgotten, and they flew on.
        internal const int MostShots = 128;

        /// <summary>most: how many it remembers. The oldest is forgotten for a new one, and is never taken back then.</summary>
        internal UnfiredShots(int most = MostShots) => _most = most;

        /// <summary>
        /// skill: its place among the arcana, or -1. left: the charges left with this shot, -1 = it does not count any.
        /// cast, index: which shot of which cast, CastId.None for one that goes off by itself.
        /// input: the newest one the wizard here has met. press: that with the press of this arcana, 0 = not known.
        /// </summary>
        internal void Fired(T it, int skill, int left, ushort input, ushort press, float now, CastId cast = default(CastId), int index = 0)
        {
            _shots.RemoveAll(s => ReferenceEquals(s.It, it) || now - s.At > LongestSec); // the game uses its projectiles again
            if (_shots.Count == _most) _shots.RemoveAt(0);
            _shots.Add(new Shot { It = it, Skill = skill, Left = left, Input = input, Press = press, At = now, Cast = cast, Index = index });
        }

        /// <summary>With the floor its shots are gone: none of them can be taken back.</summary>
        internal void Forget(Predicate<T> isGone) => _shots.RemoveAll(s => isGone(s.It));

        /// <summary>Those too old to be taken back. Fired does so too, but the list of a wizard that fires no more would name them, and their wizard, for good.</summary>
        internal void ForgetOld(float now) => _shots.RemoveAll(s => now - s.At > LongestSec);

        internal int Count => _shots.Count;

        /// <summary>
        /// A blow cut this cast short on the host, which had made so many shots by then. Those beyond are certain.
        /// andLater: also those of the casts that a held button began here after it, while the blow was on its way.
        /// acted: the cast had done its work on the host. If not, no relic added anything to it there.
        /// </summary>
        internal List<T> BeyondTheCut(CastId cast, int made, float now, bool andLater = false, bool acted = true)
        {
            var unfired = new List<T>();
            if (!cast.IsKnown) return unfired;
            _shots.RemoveAll(s =>
            {
                if (now - s.At > LongestSec || !(s.Cast.Equals(cast) && (s.Index == OfARelic ? !acted : s.Index >= made) || andLater && s.Cast.IsLaterThan(cast))) return false;
                unfired.Add(s.It);
                return true;
            });
            return unfired;
        }

        /// <summary>The same for one that only has to be found: it can still be taken back. Null: none.</summary>
        internal T? FindOfCast(CastId cast, float now, Predicate<T> which)
        {
            if (!cast.IsKnown) return null;
            foreach (var s in _shots) if (now - s.At <= LongestSec && s.Cast.Equals(cast) && which(s.It)) return s.It;
            return null;
        }

        /// <summary>Those of exactly this cast that are like this, whatever number they have in it.</summary>
        internal List<T> OfCast(CastId cast, float now, Predicate<T> which)
        {
            var found = new List<T>();
            if (!cast.IsKnown) return found;
            _shots.RemoveAll(s =>
            {
                if (now - s.At > LongestSec || !s.Cast.Equals(cast) || !which(s.It)) return false;
                found.Add(s.It);
                return true;
            });
            return found;
        }

        /// <summary>
        /// The host's wizard met this press in a stun: it made nothing of the cast that the press began here. Only the first cast:
        /// a button that is held can make the host's wizard cast with the same press once it is free.
        /// </summary>
        internal List<T> OfPress(int skill, ushort press, float now, bool later = false, int number = 1)
        {
            // Asked in every frame for some seconds after a refusal: nothing is made where nothing is found.
            var unfired = _none;
            for (int i = 0; i < _shots.Count; i++)
            {
                var s = _shots[i];
                if (now - s.At > LongestSec || !s.Cast.IsKnown || s.Cast.Skill != skill || s.Cast.Press != press || (s.Cast.Number != number && !later)) continue;
                if (unfired == _none) unfired = new List<T>();
                unfired.Add(s.It);
                _shots.RemoveAt(i--);
            }
            return unfired;
        }

        /// <summary>When the one that was made as number made leaves, if they leave in this order. One after them all keeps its number.</summary>
        internal static int PlaceIn(int[] order, int made)
        {
            int place = Array.IndexOf(order, made);
            return place < 0 ? made : place;
        }

        /// <summary>Those of which this is true, whatever their cast.</summary>
        internal List<T> Take(Predicate<T> which, float now)
        {
            var taken = _none;
            for (int i = 0; i < _shots.Count; i++)
            {
                if (now - _shots[i].At > LongestSec || !which(_shots[i].It)) continue;
                if (taken == _none) taken = new List<T>();
                taken.Add(_shots[i].It);
                _shots.RemoveAt(i--);
            }
            return taken;
        }

        private static readonly List<T> _none = new List<T>(0); // nothing is ever added to it

        /// <summary>
        /// The host's wizard has fallen, and had met the input "met" by then. chargesThere: what an arcana had left. Only what
        /// is certain: a shot too many is better than one that hits without being visible.
        /// </summary>
        internal List<T> NotOnTheHost(ushort met, bool own, Func<int, int> chargesThere, float now)
        {
            var unfired = new List<T>();
            foreach (var shot in _shots)
            {
                if (now - shot.At > LongestSec) continue;
                bool pressCameTooLate = shot.Press != 0 && (short)(shot.Press - met) > 0;
                int ahead = (short)(shot.Input - met);
                // The host still had the charge of this shot.
                bool volleyEnded = shot.Left >= 0 && shot.Skill >= 0 && ahead >= -NearInputs && chargesThere(shot.Skill) > shot.Left;
                // The own wizard fires at the input at which the host's would have. A copy can be later than that.
                bool fellBefore = own && ahead > NearInputs;
                if (pressCameTooLate || volleyEnded || fellBefore) unfired.Add(shot.It);
            }
            _shots.Clear();
            return unfired;
        }
    }

    /// <summary>One cast of a wizard, by the same name on every screen: the input with the press, and which cast since then.</summary>
    internal struct CastId
    {
        public int Skill;
        public ushort Press; // 0 = not known
        public byte Number;  // from 1; it starts over after 255 (Numbers.InAByte)

        internal bool IsKnown => Press != 0 && Number != 0;
        internal bool Equals(CastId other) => Skill == other.Skill && Press == other.Press && Number == other.Number;

        /// <summary>With the same press of the same button.</summary>
        internal bool IsLaterThan(CastId other) =>
            IsKnown && Skill == other.Skill && Press == other.Press && unchecked((sbyte)(Number - other.Number)) > 0;

        /// <summary>
        /// Guest, a friend's wizard that has struck its swing of a held button: its next one is owed, for the host's wizard had struck that before a blow cut it in this cast.
        /// struckThere: the cut one had struck too.
        /// </summary>
        internal bool OwesNext(CastId cut, bool struckThere) => cut.IsLaterThan(this) && (struckThere || cut.Number != Numbers.InAByte(Number + 1));

        /// <summary>With the same press or a later one of the same button. False if one of them is not known.</summary>
        internal bool ComesAfter(CastId other) =>
            IsLaterThan(other) || IsKnown && other.IsKnown && Skill == other.Skill && unchecked((short)(Press - other.Press)) > 0;
    }

    /// <summary>
    /// Guest, a friend's wizard: the host tells of a cast that a fall or death cut short, more than once. A screen that never showed the cast has to begin the cooldown
    /// all the same, once.
    /// </summary>
    internal sealed class PaidCasts
    {
        private CastId _last;

        internal bool Owes(CastId cut, CastId begunHere)
        {
            if (!cut.IsKnown || cut.Equals(_last)) return false;
            _last = cut;
            return !cut.Equals(begunHere) && !begunHere.ComesAfter(cut);
        }
    }

    /// <summary>Host: a cast that something cut short, and how far it was.</summary>
    internal struct CutCast
    {
        public CastId Cast;  // not known = there was none
        public byte Made;    // the shots that it had made, or WizardHit.GoesOn
        public byte Held;    // besides them, those that it still held: they ended in the hand, as the game ends one
        public float HeldX, HeldY; // with Held: where the first of those ended, see HandBursts
        public bool Fired;   // it had done its work: thrown, fired, struck
        public ushort Begun; // of a fall, a pull or a death: the newest press with which the wizard had begun a cast (NeverCast.NeverBegan)
        public ushort Met;   // of a fall, a pull or a death: the newest input that the wizard had met then, also if it cut no cast. The row's own count runs on. 0 = not known
        public float X, Y;   // of a fall, a pull or a death: where the wizard was then, or what it held (DashEndPlace). A blow says it itself (WizardHit.CutX)

        /// <summary>
        /// Nothing of this cast is there on the host. Only the first with its press: a held button can begin another with the same one.
        /// </summary>
        internal bool MadeNothing => StruckNothing && Cast.Number == 1;

        /// <summary>The same of any cast with its press. For a strike of the basic arcana that is as sure: what each of them makes is known by its number.</summary>
        internal bool StruckNothing => Cast.IsKnown && Made == 0 && !Fired;

        /// <summary>Guest: what that cast has begun for its wizard here is to end. Not if this screen has not come to it either: what runs is then from a cast before, or a later one.</summary>
        internal bool EndsBuff(bool workedHere, CastId lastHere) => MadeNothing && workedHere && lastHere.Equals(Cast);
    }

    // How many shots the last cast of one wizard that fired has made on this screen.
    internal sealed class ShotsOfCast
    {
        private CastId _cast;
        private int _made, _dropped;

        /// <summary>Returns which one of the cast it is, from 0.</summary>
        internal int Next(CastId cast)
        {
            if (!_cast.Equals(cast)) _made = _dropped = 0;
            _cast = cast;
            return _made++;
        }

        internal int MadeBy(CastId cast) => cast.IsKnown && _cast.Equals(cast) ? _made : 0;

        /// <summary>So many of them never left the hand, see HeldShots.</summary>
        internal void Drop(CastId cast, int shots)
        {
            if (cast.IsKnown && _cast.Equals(cast)) _dropped = shots;
        }

        /// <summary>So many of them end in the hand: those dropped, and stillHeld that are about to be.</summary>
        internal int HeldBy(CastId cast, int stillHeld = 0) => MadeBy(cast) - LeftBy(cast, stillHeld);

        /// <summary>How many of them there are besides those dropped, and stillHeld that are about to be.</summary>
        internal int LeftBy(CastId cast, int stillHeld = 0) => System.Math.Max(0, MadeBy(cast) - (cast.IsKnown && _cast.Equals(cast) ? _dropped : 0) - stillHeld);
    }
}
