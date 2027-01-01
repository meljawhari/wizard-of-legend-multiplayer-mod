using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the places at which the host's enemies aimed and the copies here have not yet (GroundAims.cs), in the order in which
    /// they came. Uses no Unity type.
    /// </summary>
    internal sealed class ToldAims
    {
        internal const float KeepSec = 5f; // then the number of the state may mean another one
        internal const int Most = 64;

        private struct Told
        {
            public ShotPlace News;
            public float Until;
        }
        private readonly List<Told> _told = new List<Told>();

        internal void Add(ShotPlace news, float now)
        {
            _told.RemoveAll(t => now >= t.Until);
            if (_told.Count >= Most) _told.RemoveAt(0);
            _told.Add(new Told { News = news, Until = now + KeepSec });
        }

        /// <summary>Whether the place is here for the aim with that number. Somebody who joined in the middle of a shower counts
        /// from its first arrow, but only hears of the later ones: the first that is not over counts.</summary>
        internal bool Has(int enemy, byte state, int number) => IndexOf(enemy, state, number) >= 0;

        internal bool Take(int enemy, byte state, int number, out ShotPlace news)
        {
            int at = IndexOf(enemy, state, number);
            news = at < 0 ? default(ShotPlace) : _told[at].News;
            if (at < 0) return false;
            _told.RemoveAt(at);
            return true;
        }

        // Asked in every frame of an attack, so without a lambda.
        private int IndexOf(int enemy, byte state, int number)
        {
            for (int i = 0; i < _told.Count; i++)
                if (_told[i].News.Enemy == enemy && _told[i].News.State == state && _told[i].News.Number >= number) return i;
            return -1;
        }

        internal void Clear() => _told.Clear();
    }

    /// <summary>
    /// How often an ordinary enemy has aimed in its state, counted alike on every screen. One that follows its target with its aim
    /// asks in every frame or step: that is one aim, and the newest word is the right one for it.
    /// </summary>
    internal struct Aimed
    {
        private const float ApartSec = 0.1f;
        private const int ApartFrames = 3; // a long frame does not make two aims of one

        private byte _state, _count;
        private float _at;
        private int _frame;

        /// <summary>It aims now: which aim of the state with that number this is, from 1 on.</summary>
        internal byte Next(byte state, float now, int frame)
        {
            if (_count == 0 || state != _state) _count = 1;
            else if (now - _at >= ApartSec && frame - _frame >= ApartFrames && _count < byte.MaxValue) _count++;
            _state = state;
            _at = now;
            _frame = frame;
            return _count;
        }
    }

    /// <summary>
    /// Host: a mage's volley aims as its state begins and once more in the next frame, before its first shot. When the message about the state left between the two,
    /// a guest knew the first aim alone and laid out all shots by it: three ice shards 5 degrees beside the host's, at a wizard that a blow threw past the mage
    /// (enemies-frost 2026-12-29_23-21-55, 110.2 s). So the second look keeps the first aim: whatever message tells of the state then has the aim of its shots.
    /// Uses no Unity type.
    /// </summary>
    internal struct AimOfVolley
    {
        private Aimed _aims;
        private byte _state, _number;
        private int _at;
        private float _x, _y;

        /// <summary>Whether this look belongs to the aim before it, which x and y are then. An aim at somebody else is a new one, and so is one later in the state.</summary>
        /// <param name="at">A number for whom it aims at.</param>
        internal bool Keeps(byte state, float now, int frame, int at, ref float x, ref float y)
        {
            bool begun = _number != 0 && state == _state;
            byte number = _aims.Next(state, now, frame);
            if (begun && number == _number && at == _at)
            {
                x = _x;
                y = _y;
                return true;
            }
            _state = state;
            _number = number;
            _at = at;
            _x = x;
            _y = y;
            return false;
        }
    }

    /// <summary>
    /// An archer changes its mind as it draws, and the state after that tells how far the arrow was (VolleyGoal). Nearly every skill of an archer begins so. Its aim
    /// had no place then, and each screen aimed by its own wizards: the vines of an earth archer came up 10 degrees elsewhere on both guests (playthrough-hard
    /// 2026-12-28_15-11-25, 121.2 s). So the aim goes along in the place, which that word leaves free; its length tells what sort it is.
    /// </summary>
    internal static class AimBesideVolley
    {
        private const float Unit = 100f; // places go in steps of 1/128

        /// <param name="number">AimWait.Point or AimWait.Strafe</param>
        /// <param name="kind">of a strafe</param>
        internal static float LengthOf(byte number, byte kind) => number == AimWait.Strafe ? Unit * (2 + kind) : Unit;

        /// <summary>Whether this place tells an aim of that sort.</summary>
        internal static bool Tells(float x, float y, byte number, out byte kind)
        {
            int units = (int)System.Math.Round(System.Math.Sqrt(x * x + y * y) / Unit);
            kind = (byte)System.Math.Max(0, System.Math.Min(byte.MaxValue, units - 2));
            return number == AimWait.Strafe ? units >= 2 : units == 1;
        }
    }

    /// <summary>
    /// Guest: a copy is about to aim, and waits for the host's place. It can be ahead of it: the host's game stood still for a moment
    /// (ground-aims 2026-12-27_18-27-24: an arrow 0.275 s after the one before it instead of 0.2), or the message was lost at first.
    /// </summary>
    internal struct AimWait
    {
        private int _what; // the state and the number of the aim + 1, 0 = none yet
        private float _since;

        /// <summary>How long the copy has waited for this place.</summary>
        internal float Waited(byte state, int number, float now)
        {
            int what = What(state, number);
            if (what != _what)
            {
                _what = what;
                _since = now;
            }
            return now - _since;
        }

        /// <summary>Whether the copy asked for this place before it aimed. Only tests want to know.</summary>
        internal bool IsFor(byte state, int number) => _what == What(state, number);

        private static int What(byte state, int number) => (state << 8 | number & 0xFF) + 1;

        /// <summary>An attack that aims as it begins does begin in the end, as the host's has.</summary>
        /// <param name="blow">A blow that has come after it waits too.</param>
        /// <param name="waited">Since the news could have been shown. All that holds a change of state counts from there, so that
        /// together they hold it no longer than one alone.</param>
        internal static bool MayBegin(bool here, bool blow, float waited) =>
            here || waited >= (blow ? LateAttack.LongestSec : ShotCount.LongestSec);

        /// <summary>An attack that aims later goes on without that aim. What it makes there comes when the place does.</summary>
        /// <param name="stopped">So often did this kind of enemy wait for nothing that it waits no more on this floor.</param>
        internal static bool GivesUp(float waited, bool stopped) => stopped || waited >= ShotCount.LongestSec;

        /// <summary>Host: whether the way an enemy aims may take the place of what its state tells so far: of nothing, or of an earlier aim.
        /// A super archer aims in general as its strafe begins, and picks the way of the strafe right after that: once aims at wizards were told too, that way
        /// was never told any more, and its arrows flew 7 degrees off on one guest (enemies-super-1 2026-12-28_07-21-07, 31.0 s).</summary>
        internal static bool MayTellAim(byte told, byte aim) => told == 0 || told == aim || told == Point && aim == Strafe;

        internal const byte Point = 2, Strafe = 5; // EnemyStateEntry.GoalNumber

        /// <summary>
        /// Whether what ends the attack waits until the copy has aimed. Without a place the copy never aims: the host's may have
        /// ended before that, and a circle where nothing hurts is worse than none.
        /// </summary>
        /// <param name="here">The host's place is here, so the attack did come off.</param>
        /// <param name="due">It is not here, but the copy is about to aim, and the host's attack ended by itself or after it had come off.</param>
        /// <param name="blow">A blow or a death ends it.</param>
        /// <param name="waited">Since the end could have been shown.</param>
        internal static bool ComesFirst(bool here, bool due, bool blow, float waited) =>
            (here || due) && waited < (blow ? LateAttack.LongestSec : ShotCount.LongestSec);

        /// <summary>
        /// The place comes only after the blow that ended the attack here. What the host's enemy made is on its way all the same: it is
        /// a thing of its own, and no blow takes it back. So it is made here too, while the host's can still hurt.
        /// </summary>
        /// <param name="lies">It lies there and hurts for two seconds and more. The others strike once, 0.4 s or later after the aim.</param>
        /// <param name="ended">Since the attack ended here, or went on without that aim.</param>
        internal static bool StillHurts(bool lies, float ended) => ended < (lies ? 1.5f : 0.3f);
    }
}
