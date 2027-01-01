using UnityEngine;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Names the swings of one wizard's basic arcana so that every screen gives the same swing the same name. A held button swings again
    /// and again, and after a blow the player's own screen has swung a few times more than the host's: so they are counted from the
    /// last press or the last blow that stunned the wizard, whichever came later, and both have a number that all screens know.
    /// </summary>
    internal struct SwingCount
    {
        internal const byte Mark = 0x80; // without OwnBeats.Mark, which has a meaning of its own for this bit
        private const int Low = 64;

        private ushort _press, _blow;
        private int _count;

        /// <summary>A swing begins. press: the input with the press, 0 = not known. blow: the number of the last hit that stunned it.</summary>
        internal ulong Next(ushort press, ushort blow)
        {
            if (press != _press || blow != _blow) _count = 0;
            _press = press;
            _blow = blow;
            _count++;
            return press == 0 ? 0UL : NameOf(press, blow, _count);
        }

        // The whole press and the whole blow (InputState.ShotMore), and the count in the six bits beside the mark (InputState.Shot): 64 swings are 6 s, a word is fresh for half a second.
        // With 64 names, that of a press 64 inputs after the last was the same: the word that the last input had said already is no news, so nobody heard the way of the new swing
        // (swing-turn 2026-12-29_22-38-59, 101.0 s: a Flame Swirl went down on the guest and up on the host). With a sum of 14 bits the 30th swing of a held button and the first after
        // a blow were still the same (ToldSwingsTests.TheFirstSwingAfterABlowIsNews).
        internal static ulong NameOf(ushort press, ushort blow, int count) => (ulong)(uint)(press << 16 | blow) << 8 | Mark | (uint)(count & Low - 1);

        /// <summary>
        /// The own wizard begins an arcana in the frame in which these buttons went down (bit = skill button): the press carries its aim, and it needs no name.
        /// Only the press of its own button. A signature held through a slide began in the frame in which another button went down and did nothing. Nobody was told its way,
        /// and the others took that of its press, 0.38 s old: a Blazing Blitz 18 degrees off (moments-random 2026-12-29_15-24-56, 152.3 s).
        /// </summary>
        internal static bool WentWithItsPress(int skill, int pressed) => skill < 0 ? pressed != 0 : (pressed & 1 << skill) != 0;

        internal static bool IsName(ulong word) => (word & (Mark | OwnBeats.Mark)) == Mark;
    }

    /// <summary>
    /// Which way the swings of another player's basic arcana went on that player's own screen (InputState.Shot). Each swing takes the
    /// aim of the moment in which it begins, and it begins a little later here: a player who turned in between saw it go one way,
    /// and it hurt on the other side. Not thread safe, as ToldShots.
    /// </summary>
    internal sealed class ToldSwings
    {
        internal const int FreshMs = 500; // of the game's time (NetManager.AimMs)
        private const int Remembered = 8;

        private struct Swing
        {
            public ulong Name;
            public Vector2 Way;
            public byte Near;
            public int At;
        }
        private readonly Swing[] _swings = new Swing[Remembered];
        private int _heard;
        private ulong _last;

        /// <summary>Every input names the last swing, so most of them say nothing new. word: also one that names no swing.</summary>
        /// <param name="near">How close the pointer was then (PointerNear), and whether there was no aim (PressLook.AtRest).</param>
        internal void Hear(ulong word, Vector2 way, int nowMs, byte near = 0)
        {
            if (word == _last) return;
            _last = word;
            if (SwingCount.IsName(word)) _swings[_heard++ & (Remembered - 1)] = new Swing { Name = word, Way = way, Near = near, At = nowMs };
        }

        internal bool IsNewest(ulong name) => name != 0 && name == _last;

        /// <param name="name">The swing of the wizard here, 0 = none.</param>
        internal bool Of(ulong name, int nowMs, out Vector2 way) => Of(name, nowMs, out way, out _);

        internal bool Of(ulong name, int nowMs, out Vector2 way, out byte near)
        {
            way = new Vector2();
            near = 0;
            if (name == 0) return false;
            for (int back = 1; back <= Remembered; back++)
            {
                var swing = _swings[(_heard - back) & (Remembered - 1)];
                if (swing.Name != name || unchecked(nowMs - swing.At) >= FreshMs) continue;
                way = swing.Way;
                near = swing.Near;
                return true;
            }
            return false;
        }
    }
}
