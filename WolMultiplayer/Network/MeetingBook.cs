using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Guest: whom the arcana met on this screen, until the host has said the same (ArcanaMeets). Uses no Unity type.
    internal sealed class MeetingBook
    {
        internal enum Answer
        {
            New,      // it did not happen here
            Known,    // it did
            OtherHere // here it met somebody else, and it meets only one
        }

        internal sealed class Meeting
        {
            public Catcher By;
            public byte Caster;
            public CastId Cast;    // of a thing that flies: not known
            public int Thing;      // the number of one that stands, as in TargetCaught
            public int Mark;       // picks it when the word has the same number, see ArcanaMeets.SeedNumber
            public int Target;
            public object? Who = null, Whom = null; // for the caller
            public float At;
            public float X, Y;     // where the arcana was then, as in TargetCaught
            public float WhomX, WhomY; // where the one it met stood then
            public int Clock;      // for the caller: its blows before this touch started them anew
            public bool Silent = false; // for the caller: its sound waits for the host's word
            public object? Before = null; // for the caller: how it flew before this touch
        }

        internal const float ForgetSec = 2f;
        private const float OldSec = 10f; // longer than any patience

        private readonly List<Meeting> _open = new List<Meeting>(); // the host has not said it yet; oldest first

        private readonly List<Meeting> _lapsed = new List<Meeting>(); // the host has not said it in time

        internal int Count => _open.Count;
        internal Meeting Last => _open[_open.Count - 1];

        /// <summary>One number for wizards and enemies.</summary>
        internal static int KeyOf(byte wizard, ushort enemyId) => wizard != TargetCaught.Enemy ? wizard : 0x100 + enemyId;

        private const float Near = 1f; // no need to move it

        /// <summary>
        /// How far the host's thing was from this one as each met somebody. False: near enough. An enemy that a blow throws is seen later
        /// here, so a guest's arrow met it where it had stood, and went on hitting beside it (spells-air 2026-12-27_21-52-33, 20.6 s).
        /// </summary>
        internal static bool MetElsewhere(Meeting here, TargetCaught word, out float dx, out float dy)
        {
            dx = word.X - here.X;
            dy = word.Y - here.Y;
            return dx * dx + dy * dy > Near * Near;
        }

        /// <summary>The host names another one of several alike that were sent together. One without a number is never another.</summary>
        internal static bool IsAnother(Meeting here, TargetCaught word) => here.Mark != 0 && word.Thing != 0 && here.Mark != word.Thing;

        /// <summary>The host's word about this very thing names somebody else than the one that it touches here now.</summary>
        /// <param name="isIt">Whether the word is about this thing, by its number or as it was found.</param>
        internal static bool IsForAnother(TargetCaught word, Catcher by, int caster, int touched, bool isIt) =>
            isIt && word.By == by && word.Caster == caster && word.Target != TargetCaught.Nobody && KeyOf(word.Target, word.EnemyId) != touched;

        /// <summary>
        /// How much shorter the flight of a shot is by being put where the host's met somebody: the time that it needs for that way, less than nothing if it is put back.
        /// A Water Ball was put on by a yard of its flight and still flew its whole time, and struck once more than the host's (moments-random 2026-12-30_16-17-16, 61.5 s).
        /// </summary>
        internal static float SkippedSec(float dx, float dy, float wayX, float wayY, float speed)
        {
            double way = System.Math.Sqrt(wayX * wayX + wayY * wayY);
            return way < 1e-4 || speed < 0.1f ? 0f : (float)((dx * wayX + dy * wayY) / way / speed);
        }

        /// <summary>Where one is by now that left a place some time ago, along one direction. Back: a negative speed.</summary>
        internal static float GoneOn(float from, float way, float speed, float ago) => from + way * speed * System.Math.Max(0f, ago);

        /// <summary>
        /// The host's word names a shot by its number, and this one has another number. The word can be here before the copy of the one that it means is made: a Wind Falcon
        /// touches somebody in the frame after its cast. One that has met somebody already is never the one meant. One that still flies can be, if the two
        /// screens number their casts differently, but only when the right one has had time to come.
        /// </summary>
        /// <param name="waited">How long the word is here, in seconds.</param>
        internal static bool MayBeMeant(int here, int meant, bool free, float waited) =>
            here == 0 || meant == 0 || here == meant || free && waited >= ToComeSec;

        internal const float ToComeSec = 0.25f;

        /// <summary>
        /// A cast makes several of them, or the last cast's is still there, and each has the same number on every screen (none comes from a pool). So the word about one is never
        /// for another that is here already. A friend's Earth Rebound began 64 to 88 ms late here: the word about its second rock was here before that rock, the first one, which had met
        /// its target already, took it, and one or two of the three rocks burst as the wizard landed (soak-versus-4p 2026-12-30_08-25-10, 1802.3 s, on all three guests).
        /// </summary>
        internal static bool HasOwnNumber(Catcher by) =>
            by == Catcher.ReboundRock || by == Catcher.Rogue || by == Catcher.Falcon;

        internal const float SlideSec = 0.25f; // the game's (Player.SlideState)

        /// <summary>The host's wizard began to slide, and the word of that is here. How long this screen's still has to slide: a friend's copy runs behind the host by the way of the
        /// word and slides all of it. The own wizard is ahead by the round trip, and would have slid so much of it by now.</summary>
        internal static float SlideLeft(bool own, float tripSec) => own ? System.Math.Max(0f, SlideSec - System.Math.Max(0f, tripSec)) : SlideSec;

        private const int MostBolts = 5;

        /// <summary>Piercing Shock, whose stream is there already: whether one more that it met, the met-th, makes a bolt more.</summary>
        internal static bool AddsBolt(int met, bool upgraded, bool signature) => !signature && met + (upgraded ? 1 : 0) <= MostBolts;

        internal void Met(Meeting meeting) => _open.Add(meeting);

        /// <summary>Whether the host can still name another one than this met here. Longer than its patience nobody waits, whatever cannot be undone yet.</summary>
        internal bool IsAsked(object who, float now, float patienceSec) => _open.Exists(m => ReferenceEquals(m.Who, who) && now - m.At < patienceSec);

        /// <summary>A cast begins under the name of one that never was. The host's word is about this one, so whom that one met has no name any more (its number is 0).</summary>
        internal void NamedAgain(int caster, CastId cast)
        {
            foreach (var all in new[] { _open, _lapsed, _done })
                foreach (var one in all)
                    if (one.Caster == caster && one.Cast.Equals(cast)) one.Cast.Number = 0;
        }

#if DEBUG
        /// <summary>For the test: whether this cast has met somebody here already, and the host's word about it is still to be done.</summary>
        internal bool Has(TargetCaught word) => _open.Exists(m => IsSame(m, word));
#endif

        /// <summary>The host's word. each: this arcana does something for each one it meets.
        /// within: many of them stand about at once, and the one meant is the nearest to the host's place and no farther from it.
        /// itself: a meeting of one with another number is never the one meant.</summary>
        internal Answer Hear(TargetCaught word, bool each, out Meeting? here, float within = float.MaxValue, bool itself = false)
        {
            bool IsSame(Meeting m, TargetCaught of) => MeetingBook.IsSame(m, of) && !(itself && IsAnother(m, of));
            int target = KeyOf(word.Target, word.EnemyId);
            // Of several of one kind, the one with the host's number: of those that fly, the place says nothing here.
            int found = -1;
            if (word.Thing != 0)
            {
                found = _open.FindIndex(m => IsSame(m, word) && m.Target == target && Closest.Same(m.Mark, word.Thing));
                if (found < 0 && !each) found = _open.FindIndex(m => IsSame(m, word) && Closest.Same(m.Mark, word.Thing));
            }
            if (found >= 0) { }
            else if (within == float.MaxValue)
            {
                found = _open.FindIndex(m => IsSame(m, word) && m.Target == target);
                if (found < 0 && !each) found = _open.FindIndex(m => IsSame(m, word));
            }
            else found = Closest.IndexOf(_open, m => IsSame(m, word) && (!each || m.Target == target), m => Far(m, word), within);
            var answer = found >= 0 && _open[found].Target == target ? Answer.Known : Answer.OtherHere;
            here = found >= 0 ? _open[found] : null;
            if (found < 0) return Answer.New;
            _open.RemoveAt(found);
            return answer;
        }

        /// <summary>The host's word about one that is gone here. True: this screen had seen the same meeting before that, so there is nothing to do and nothing to take back.</summary>
        internal bool HeardOfGone(TargetCaught word)
        {
            int target = KeyOf(word.Target, word.EnemyId);
            int found = _open.FindIndex(m => IsSame(m, word) && m.Target == target && Closest.Same(m.Mark, word.Thing));
            if (found < 0) found = _open.FindIndex(m => IsSame(m, word) && m.Target == target && !IsAnother(m, word));
            if (found < 0) return false;
            _open.RemoveAt(found);
            return true;
        }

        /// <summary>The host's met nobody. True: it met somebody here. takeBack as in Unsaid; what it cannot undo yet is asked again there.</summary>
        internal bool HeardNobody(TargetCaught word, float now, System.Func<Meeting, bool> takeBack)
        {
            _nobody.RemoveAll(one => now - one.Value >= ForgetSec);
            _nobody.Add(new KeyValuePair<TargetCaught, float>(word, now));
            bool any = false;
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                if (!IsSame(_open[i], word)) continue;
                any = true;
                if (takeBack(_open[i])) _open.RemoveAt(i);
            }
            // A long dash is over on the host only after the patience: undone already, but where the wizard stands is still wrong.
            return _lapsed.RemoveAll(m => IsSame(m, word)) > 0 || any;
        }

        // The casts of which the host has said so, and when.
        private readonly List<KeyValuePair<TargetCaught, float>> _nobody = new List<KeyValuePair<TargetCaught, float>>();

        /// <summary>The word was here first: a friend's copy ran behind, and touches somebody only now. The host's has gone past, so this one does too. That word had found no touch to undo
        /// and was lost, and the copy struck on until the patience was over (arcana-meets-versus-2 2026-12-30_11-47-52, 34.4 s).</summary>
        internal bool GoesPast(TargetCaught touch, float now) => _nobody.Exists(one => now - one.Value < ForgetSec && IsSame(one.Key, touch));

        private static double Far(Meeting m, TargetCaught word) =>
            Closest.Between(m.Thing, word.Thing, System.Math.Sqrt((m.X - word.X) * (m.X - word.X) + (m.Y - word.Y) * (m.Y - word.Y)));

        private static bool IsSame(TargetCaught one, TargetCaught other) => one.By == other.By && one.Caster == other.Caster && one.Cast.Equals(other.Cast)
            && (one.By != Catcher.FreezingLunge || one.Thing == other.Thing);

        private static bool IsSame(Meeting m, TargetCaught word) => m.By == word.By && m.Caster == word.Caster && m.Cast.Equals(word.Cast)
            && (m.By != Catcher.FreezingLunge || m.Thing == word.Thing); // each lunge meets one

        /// <summary>
        /// Those that the host has not said within that time. takeBack: undoes one; false = not yet, ask again.
        /// </summary>
        internal void Unsaid(float now, float patienceSec, System.Func<Meeting, bool> takeBack)
        {
            for (int i = 0; i < _open.Count;)
            {
                float age = now - _open[i].At;
                if (age >= patienceSec && (takeBack(_open[i]) || age >= patienceSec + ForgetSec))
                {
                    _lapsed.Add(_open[i]);
                    _open.RemoveAt(i);
                }
                else i++;
            }
            _lapsed.RemoveAll(m => now - m.At >= patienceSec + ForgetSec);
        }

        // Those that the word has done here before the copy came so far. Its own touch of the same one is still to come.
        private readonly List<Meeting> _done = new List<Meeting>();

        /// <summary>The word has done it here. Only for an arcana that does something for each one it meets.</summary>
        internal void Done(TargetCaught word, object who, float now)
        {
            _done.RemoveAll(m => now - m.At >= ForgetSec);
            _done.Add(new Meeting { By = word.By, Caster = word.Caster, Cast = word.Cast, Target = KeyOf(word.Target, word.EnemyId), Who = who, At = now });
        }

        /// <summary>Whether the word has done this one already. Each word stands for one touch.</summary>
        internal bool WasDone(Catcher by, int caster, CastId cast, int target, object who, float now)
        {
            int found = _done.FindIndex(m => now - m.At < ForgetSec && m.By == by && m.Caster == caster && m.Cast.Equals(cast) && m.Target == target
                && ReferenceEquals(m.Who, who));
            if (found < 0) return false;
            _done.RemoveAt(found);
            return true;
        }

        /// <summary>Without those that no word can mean any more: the others let go only when the next one comes, which may be a round away. Those that still wait for
        /// their word stay: Unsaid ends them.</summary>
        internal void ForgetOld(float now)
        {
            _lapsed.RemoveAll(m => now - m.At >= OldSec);
            _done.RemoveAll(m => now - m.At >= OldSec);
        }

        internal void Clear()
        {
            _open.Clear();
            _lapsed.Clear();
            _done.Clear();
            _nobody.Clear();
        }
    }
}
