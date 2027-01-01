using System.IO;

namespace WolMultiplayer.Network
{
    internal struct AttackTouch
    {
        public byte Slot;     // the wizard that was touched; AttackTouchWire.Thing: something that is no wizard, only of an enemy's state
        public float X, Y;    // where the attack was
        public string Skill;  // the game's skill id of the attack
        public byte Arrow;    // which one of a fan of arrows, from 1 on; from ArrowNumbers.Single on: which one of an attack that shoots them one by one; 0 = no such arrow
        public ushort Number; // of the news about an arrow (RepeatedNews); which chaos ball, pillar, circle, beam, eraser or thrown sword of the last boss (AttackTouchSync.NumberOf); with which dash the air boss's tornado touched (DashOf); else 0
        public ushort Owner;  // the enemy whose state the attack belongs to, its id + 1; 0 = told by the place of the attack
        public byte State;    // the number of that state of the enemy; of a big chaos ball: how many of that attack the host's boss had let go of (HasLetGo); of a wind archer's trap, which has no owner here: which way its shot goes (Heading)
    }

    // AttackTouch 0x3C, host to guests: an attack in the last boss's arena, an arrow of the air boss, or an enemy's attack
    // that goes on differently once it has touched somebody, has touched a wizard, see AttackTouchSync.
    //   [u16 number][u8 slot][f32 x][f32 y][str skill][u8 arrow][u16 owner][u8 state]
    // An arrow whose state is not 0 was ended early by a wizard's blow, see IsEnd.
    // Reliable; for an arrow unreliable, three times within 0.1 s: it is gone after 0.2 s, and a lost message comes again after 0.25 s.
    // Uses no Unity type.
    internal static class AttackTouchWire
    {
        private const int MaxSlot = 3;
        internal const byte Thing = 255;
        private const int MaxSkill = 64;
        internal const int MostArrows = 254; // the game's fan has 7, the air boss's rail in his last form dozens

        internal static byte[] Write(AttackTouch touch)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(touch.Number);
                w.Write(touch.Slot);
                w.Write(touch.X);
                w.Write(touch.Y);
                w.Write(touch.Skill);
                w.Write(touch.Arrow);
                w.Write(touch.Owner);
                w.Write(touch.State);
                return ms.ToArray();
            }
        }

        internal static AttackTouch Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var touch = new AttackTouch
                {
                    Number = r.ReadUInt16(), Slot = r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Skill = WireRead.Name(r, MaxSkill), Arrow = r.ReadByte(),
                    Owner = r.ReadUInt16(), State = r.ReadByte()
                };
                if (touch.Slot > MaxSlot && !IsThing(touch)) throw new InvalidDataException($"touch of slot {touch.Slot}");
                if (touch.Arrow > MostArrows) throw new InvalidDataException($"touch of arrow {touch.Arrow}");
                if (ms.Position != ms.Length) throw new InvalidDataException("touch: bytes left over");
                return touch;
            }
        }

        /// <summary>Which of the dashes of one state its tornado belongs to, from 1 on. The game makes it before it counts the dash.</summary>
        internal static ushort DashOf(int counted, bool goes) => (ushort)(goes ? counted : counted + 1);

        private const int Goes = 0x100; // beside the number: that dash had begun

        /// <summary>
        /// Host: with which dash it touched, and whether he was on his way. The touch ends the attack where it is: a copy that still wound up for the second dash never made it, and stood in
        /// that pose for 1.3 s while the host's slid (own-kicks 2026-12-29_19-14-06, 73.6 s: he touched 50 ms after he set off, and the copy was 0.1 s behind).
        /// </summary>
        internal static ushort Touched(int counted, bool goes) => (ushort)(DashOf(counted, goes) | (goes ? Goes : 0));

        /// <summary>Host: what the word about a touch of the tornado names. Once it has touched somebody the attack is over (`isOver`), and for the next wizard it is what was said of the first.
        /// 0: its dash was over, and it had touched nobody.</summary>
        internal static ushort DashToTell(bool isOver, ushort saidOfIt, int counted, bool goes, bool isOut) => isOver ? saidOfIt : isOut ? Touched(counted, goes) : (ushort)0;

        internal static ushort NumberIn(ushort told) => (ushort)(told & ~Goes);

        /// <summary>Guest: the tornado that touched on the host is still to come here. One whose dash is over here (it goes, but nothing is out) is not.</summary>
        internal static bool IsStillToCome(ushort told, int counted, bool goes, bool isOut) =>
            (told & Goes) != 0 ? counted < NumberIn(told) : told > DashOf(counted, goes) || told == DashOf(counted, goes) && !goes && !isOut;

        /// <summary>Guest, if it is not still to come: the dash with which the host's touched is over here, or he winds up for the next one already. Its tornado comes no nearer, so the word waits
        /// for nothing more. It waited for 0.25 s, the pause between two dashes is 0.18 s, and the copy made a tornado that the host's never had.</summary>
        internal static bool IsDashOver(ushort told, int counted, bool goes, bool isOut) => !isOut || NumberIn(told) < DashOf(counted, goes);

        internal static bool HadSetOff(ushort told) => (told & Goes) != 0;

        /// <summary>An enemy's attack has met a crate, a helper or the like, see AttackTouchSync.ByAnything. An arrow's word always names a wizard.</summary>
        internal static bool IsThing(AttackTouch touch) => touch.Slot == Thing && touch.Owner > 0 && touch.Arrow == 0;

        // An arrow that a wizard's blow ended early (ArrowEnds). An arrow belongs to no state, so these two bytes are free there:
        // state = 255 before it had touched anybody, else 1 + the strikes it still had; owner = the ms that it had spun.
        private const byte EndedInFlight = 255;

        internal static bool IsEnd(AttackTouch touch) => touch.Arrow > 0 && touch.State > 0;
        internal static bool HadTouched(AttackTouch end) => end.State != EndedInFlight;
        internal static byte EndOf(bool touched, int left) => touched ? WireFit.Byte("strikes an arrow had left", 1 + left, EndedInFlight - 1) : EndedInFlight;
        internal static ushort Ms(float sec) => WireFit.Ms("time an arrow spun", sec);

        /// <summary>
        /// Host: whether the end of an arrow is news. Not when it ended by itself, nor at a wall before it had touched anybody: the wall is
        /// there on every screen, and the word ended the guest's arrow one step before it, without the spark.
        /// </summary>
        /// <param name="left">Strikes that it had not made yet.</param>
        /// <param name="stopped">A blow has ended it.</param>
        /// <param name="timeOver">It has flown as long as it can.</param>
        internal static bool IsNews(bool touched, int left, bool stopped, bool timeOver, bool atWall) =>
            touched ? left > 0 : !atWall && (stopped || !timeOver);

        /// <summary>
        /// Host: whether the end of an arrow that a shield has thrown back is news. Another shot or a blade ended it in flight. What it touches from then on is no wizard
        /// whom it spins on, and the walls are there on every screen.
        /// </summary>
        internal static bool IsNewsOfOneThrownBack(bool touched, bool stopped, bool atWall) => !touched && stopped && !atWall;

        /// <summary>Guest: whether an arrow may end here without the host's word.</summary>
        internal static bool EndsByItself(bool touched, int left, bool stopped, bool timeOver, bool atWall) =>
            touched ? left == 0 : atWall || !stopped || timeOver;

        /// <summary>Guest: whether the arrow here is as far as the host's was. Never a strike more, and never one fewer.</summary>
        /// <param name="left">Strikes that the arrow here has not made yet.</param>
        /// <param name="due">It would make the next one now.</param>
        internal static bool EndsNow(AttackTouch end, int left, bool due, float ran)
        {
            int leftOnHost = end.State - 1;
            return left < leftOnHost || left == leftOnHost && (due || ran * 1000f >= end.Owner);
        }

        /// <summary>
        /// Whether a guest's copy of an enemy's attack, `dx`, `dy` beside the place where the host's touched, is to go on now:
        /// it has come within `reach` of that place, or `waited` seconds are over `grace` since it was here.
        /// </summary>
        internal static bool IsDue(float dx, float dy, float reach, float waited, float grace) =>
            dx * dx + dy * dy <= reach * reach || waited >= grace;

        /// <summary>From here on a number comes from the dice; those before it count the last boss's big chaos balls.</summary>
        internal const int ByDice = 0x8000;

        /// <summary>The number of an attack whose dice have this seed. 0: it has no dice.</summary>
        internal static int NumberOfDice(int seed) => seed == 0 ? 0 : (seed ^ (seed >> 16)) & (ByDice - 1) | ByDice;

        private static bool IsBigBall(int number) => number > 0 && number < ByDice;

        /// <summary>
        /// Guest: whether the word about the attack `told` can be about the one `here` (AttackTouchSync.NumberOf). A big chaos ball has its number on every screen,
        /// so a word with it is about that one alone, and a word without one is never about a big ball: the small balls have the same skill, and the
        /// host's word about a small one ended a big ball that flew by and had touched nobody.
        /// </summary>
        /// <param name="endsByIt">The one here ends by its touch and has a number (a small ball): then it is that one or none. In place of one that is not here yet or any more
        /// another one ended, which flew on for the host and could still hurt somebody.</param>
        internal static bool MayBe(int told, int here, bool endsByIt = false) =>
            IsBigBall(told) ? here == told : !IsBigBall(here) && (!endsByIt || told == 0 || here == 0 || here == told);

        /// <summary>
        /// Guest: whether the boss here has let go of as many big chaos balls as the host's had when one of them touched. A touch ends those that he still holds:
        /// shown before that, it ended balls that flew on for the host and could still hurt somebody.
        /// </summary>
        internal static bool HasLetGo(AttackTouch told, int here) => !IsBigBall(told.Number) || here >= told.State;

        /// <summary>The number of an enemy's arrow: which one (from 1 on) of its state with this number.</summary>
        internal static int ArrowKey(int enemy, byte state, byte nth) => (enemy & 0xFFFF) << 16 | state << 8 | nth;

        /// <summary>
        /// Whether an attack that strikes every `everySec` for `lastsSec`, at once and then again and again, has made its first strike. The game counts
        /// those to come, and the one that is due now with them.
        /// </summary>
        internal static bool HasStruck(int toCome, float lastsSec, float everySec) => toCome < (int)System.Math.Ceiling(lastsSec / everySec);

        private const float AheadSec = 0.25f; // a copy is behind the host's, seldom ahead of it

        /// <summary>
        /// How far a shot that flies along (wayX, wayY), of length 1 or 0, is from the place that lies (leftX, leftY) from it. If it has passed the place: how far
        /// beside it it flew. But not if it was there before the host's touched: then it is another one.
        /// </summary>
        /// <param name="waited">Seconds since the word came.</param>
        internal static float Beside(float leftX, float leftY, float wayX, float wayY, float speed, float waited)
        {
            float passed = -(leftX * wayX + leftY * wayY), most = System.Math.Max(0f, speed) * (AheadSec + System.Math.Max(0f, waited));
            float back = System.Math.Max(0f, System.Math.Min(passed, most));
            float x = leftX + wayX * back, y = leftY + wayY * back;
            return (float)System.Math.Sqrt(x * x + y * y);
        }

        /// <summary>
        /// Whether a shot that flies along (wayX, wayY), of length 1, is at the place that lies (leftX, leftY) from
        /// it, comes there within `step`, or has passed it. beside: how far beside the place its line goes.
        /// </summary>
        internal static bool IsThere(float leftX, float leftY, float wayX, float wayY, float step, out float beside)
        {
            beside = System.Math.Abs(leftX * wayY - leftY * wayX);
            return leftX * wayX + leftY * wayY <= step;
        }

        /// <summary>
        /// Guest: whether a shot that the host's word ends has still to fly on to the place where the host's touched. The enemy here is up to a fifth of a
        /// second late, five units of the way of the last boss's big chaos ball. After half a second it is put there: the word itself is kept for one.
        /// </summary>
        internal static bool MustCome(float leftX, float leftY, float wayX, float wayY, float step, float waited) =>
            waited < 0.5f && !IsThere(leftX, leftY, wayX, wayY, step, out _);
    }

    /// <summary>
    /// Numbers the air boss's arrows that come from no fan: those that he shoots at his balls of wind, and those of his rail. From Single on in each attack,
    /// told apart by its skill: a volley of the rail can go on while he does something else already.
    /// </summary>
    internal sealed class ArrowNumbers
    {
        /// <summary>The first one of these; those of a fan are below.</summary>
        internal const int Single = 17;

        private readonly System.Collections.Generic.Dictionary<string, int> _last = new System.Collections.Generic.Dictionary<string, int>();

        public void Begins(string skill) => _last.Remove(skill);

        /// <returns>0: it has shot too many.</returns>
        public int Next(string skill)
        {
            int next = _last.TryGetValue(skill, out int last) ? last + 1 : Single;
            if (next > AttackTouchWire.MostArrows) return 0;
            _last[skill] = next;
            return next;
        }

        public void Clear() => _last.Clear();

        /// <summary>
        /// Host: whether the game itself ends this arrow in flight, though its time is not up and nobody has struck it. One that he shoots at a ball of wind ends
        /// there, and the ball tells of that (ArrowBalls).
        /// </summary>
        internal static bool EndsAtItsBall(int number) => number >= Single;
    }

    /// <summary>How often the word about a touch of each attack had to be given to the nearest of several, as it named none by its number.</summary>
    internal sealed class GuessCount
    {
        private readonly System.Collections.Generic.SortedDictionary<string, int> _of = new System.Collections.Generic.SortedDictionary<string, int>(System.StringComparer.Ordinal);

        public bool Any => _of.Count > 0;

        /// <returns>All so far, as ToString says them.</returns>
        public string Add(string skill)
        {
            _of.TryGetValue(skill, out int times);
            _of[skill] = times + 1;
            return ToString();
        }

        public void Clear() => _of.Clear();

        public override string ToString()
        {
            var words = new System.Text.StringBuilder();
            foreach (var one in _of) words.Append(words.Length > 0 ? ", " : "").Append(one.Key).Append(' ').Append(one.Value);
            return words.ToString();
        }
    }

    /// <summary>Numbers the arrows that enemies let go: from 1 on in each attack. Several archers can shoot in turns.</summary>
    internal sealed class ArrowCount
    {
        private readonly System.Collections.Generic.Dictionary<int, int> _last = new System.Collections.Generic.Dictionary<int, int>(); // of each enemy

        /// <param name="attack">ArrowKey with 0 for which one.</param>
        /// <returns>The key of its next arrow, 0: it has shot too many.</returns>
        public int Next(int attack)
        {
            int enemy = attack >> 16;
            int key = _last.TryGetValue(enemy, out int last) && (last & ~0xFF) == attack ? last : attack;
            if ((key & 0xFF) == 0xFF) return 0;
            _last[enemy] = ++key;
            return key;
        }

        public void Clear() => _last.Clear();
    }
}
