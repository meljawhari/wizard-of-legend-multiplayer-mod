using System.IO;

namespace WolMultiplayer.Network
{
    internal struct ShotTarget
    {
        internal const byte Knight = 0, Missile = 1, Lancer = 2, Archer = 3, Orb = 4, CloudMissile = 5, CloudOver = 6, KnightRun = 7, FanOver = 8, WaveHunts = 9, KnightOver = 10, KnightSide = 11, Bomb = 12, Dragon = 13, CloudMade = 14, Mage = 15, Clone = 16, BombBursts = 17, Strike = 18, Wave = 19, Vine = 20, Rock = 21, FanStream = 22, FanBack = 23, CloneStop = 24, Nobody = 0xFE, Enemy = 0xFF;

        public byte Caster;    // the wizard whose it is; WaveHunts: which wave of the attack
        public byte Kind;      // a phantom knight, lancer, archer or orb, or a homing missile, also one of the ultimate's cloud
        public byte Index;     // which one of the cast; CloudOver, CloudMade, FanOver: how many missiles or bolts there were, or are by now; WaveHunts: the number of the enemy's state
        public ushort Cast;    // which cast, see HunterNumbers.Cast; of a cloud and its missiles CloudCount.First; WaveHunts: 0
        public byte Round;     // which of its picks, for those that pick again and again; Knight: how many strikes are still to come, KnightRun: SharedRun.RoundOf; Archer: see ShotTargetWire.Pick; KnightOver: see SharedRun.Progress; KnightSide: how many it has left, this strike too; WaveHunts: from which step on; CloudMade: the place in the circle of the last one
        public byte Target;    // the wizard it goes for, or Enemy; all that look for somebody also Nobody: the host's found none; KnightRun: which way it runs on, see SharedRun.Way; KnightSide: see StrikeSides
        public float X, Y;     // Orb: where it was as it picked; Mage: where it stands; Clone: where its dash began; CloneStop: where it stopped; BombBursts: there; Lancer: where it jumps to; Archer: where it stands as it picked. Only these have them, see HasPlace
        public byte Way;       // Orb, Mage: which way it goes or shoots, SharedRun.Way

        internal bool HasPlace => Kind == Orb || Kind == Lancer || Kind == Archer || Kind == Mage || Kind == Clone || Kind == CloneStop || Kind == BombBursts;

        /// <summary>Is it about this one? A signature needs no cooldown, so the phantoms of two casts can be there at once, numbered alike.</summary>
        internal bool IsOfCloud => Kind == CloudMade || Kind == CloudOver;

        internal bool IsAbout(byte caster, ushort cast, byte index) => Caster == caster && Cast == cast && Index == index;

        /// <summary>FanOver: which bolts of the ball sent lightning back to it, one bit each. In the place of Round and EnemyId.</summary>
        internal int Streams
        {
            get => Round << 16 | EnemyId;
            set
            {
                Round = (byte)(value >> 16);
                EnemyId = (ushort)value;
            }
        }

        public byte AtLast;    // CloudMade, CloudOver: CloudCount.AtLast
        public int HostMs;     // CloudMade: the host's clock as it made the missile
        public ushort EnemyId; // 0 unless it is an enemy; WaveHunts: whose wave; KnightRun: where it stands, see SharedRun.Pack, PackFixed; KnightSide: which way it runs on, see SharedRun.Way; CloudMade, CloudOver: CloudCount.Last
    }

    // ShotTarget 0x47, host to guests: whom a phantom or a homing missile of a cast goes for, see ShotTargetSync and
    // PhantomTargetSync. Kind 6: the cloud of the caster has ended, 7: a run of a knight has ended (KnightRuns), 8: the ball of the caster's
    // Thunder Fan has ended (FanShots). In these wizard is the caster, but for 7. 9: an earth wave of an enemy hunts another one (EarthWaves);
    // 0xFF is then neither a wizard nor told who. In the round of an archer 0x80 says that it dashes nearer first. 10: a knight is gone before its last strike, 11: to which side one strikes, 0 to 3, and in place of the enemy id which way it runs on (KnightRuns).
    // 12: the bomb of Magma Bomb Dash, 13: a dragon of Aqua Dragon or Dragon Grade. In these index is the cast and round which one of it (HunterSync).
    // 14: the caster's cloud has made another missile. 15: where a mage of the Phantom Mage dash stands and which way it shoots (PhantomMages).
    // 16: where a dash of a clone began and which way it goes, round is which of its dashes, 0: where it was made and which way it slides first (CloneDashes).
    // 17: the bomb of Magma Bomb Dash bursts, and where; index and round as 12.
    // 18: whom a look of Tele Strike found, index is which look of the cast; 19, 20, 21: whom the signature of Ice Wave, Vine Pull Dash and Grasping Earth took, index is which of them, round how
    // many. An enemy without a number has the id 0xFF00 + the way to it (Heading, ReachWords, InReach).
    // 22: a bolt of the caster's Thunder Fan has just sent lightning back to its ball, where it was in doubt whether it would; index is which bolt, from 0 (FanShots).
    // 23: a bolt of the caster's enhanced Thunder Fan has just sent lightning back to its wizard; index is which bolt, FanCount.FirstOf and on (FanLightning).
    // 24: where a clone stopped after a dash or a slide, round is which stop (CloneStops, CloneDashes).
    // A lancer, archer, orb, missile, bomb, dragon or earth wave of the host that finds nobody says so: wizard 0xFE. A phantom then ends.
    //   [u8 caster][u8 kind][u8 index][u8 cast][u8 round][u8 wizard or 0xFF enemy or 0xFE nobody][u16 enemy id], orb, lancer, archer, mage, clone (16, 24) and bursting bomb: [f32 x][f32 y][u8 way],
    //   a cloud's next missile: [i32 the host's clock in ms]
    // Uses no Unity type.
    internal static class ShotTargetWire
    {
        private const int MaxSlot = 3, MaxWave = 7;
        private const byte Nearer = 0x80; // an archer picks five times at most

        /// <summary>The Round of an archer's word. nearer: it dashes nearer before it shoots at that one.</summary>
        internal static byte ArcherRound(byte pick, bool nearer) => (byte)(pick & ~Nearer | (nearer ? Nearer : 0));

        /// <summary>Which of its picks the word is about.</summary>
        internal static int Pick(ShotTarget word) => word.Kind == ShotTarget.Archer ? word.Round & ~Nearer : word.Round;

        internal static bool DashesNearer(ShotTarget word) => word.Kind == ShotTarget.Archer && (word.Round & Nearer) != 0;

        /// <summary>A word about one pick, on a screen whose phantom has picked so often. Below 0: it is too old.
        /// 0: it is about the pick that the phantom goes by now. Above 0: that pick is still to come here.</summary>
        internal static int Due(int picks, int round) => round.CompareTo(picks);

        /// <summary>The host's phantom found nobody at that pick: does one here that has picked so often end now? It does also
        /// after it has gone further than the host's ever will.</summary>
        internal static bool EndsNow(int picks, ShotTarget word) => Pick(word) <= picks;

        // Those that look for whom to go for and can find nobody. A knight says that it is gone, and there whether it had found nobody.
        private static bool MayFindNobody(byte kind) => kind >= ShotTarget.Missile && kind <= ShotTarget.CloudMissile
            || kind == ShotTarget.KnightOver || kind == ShotTarget.WaveHunts || kind == ShotTarget.Bomb || kind == ShotTarget.Dragon
            || kind >= ShotTarget.Strike && kind <= ShotTarget.Rock;

        /// <summary>
        /// Guest: an orb that began its dash at from, on the way (wayX, wayY), and is at (x, y) now. Where it would be had it begun where the host's did, on the
        /// host's way; the way becomes the host's.
        /// </summary>
        internal static void Follow(ShotTarget host, float fromX, float fromY, ref float x, ref float y, ref float wayX, ref float wayY)
        {
            double angle = host.Way * System.Math.PI / 128, turn = angle - System.Math.Atan2(wayY, wayX);
            float cos = (float)System.Math.Cos(turn), sin = (float)System.Math.Sin(turn), dx = x - fromX, dy = y - fromY;
            x = host.X + cos * dx - sin * dy;
            y = host.Y + sin * dx + cos * dy;
            wayX = (float)System.Math.Cos(angle);
            wayY = (float)System.Math.Sin(angle);
        }

        private const float MostBehindSec = 2f; // a missile of a cloud lives for 2.75 s

        /// <summary>How long ago by the host's clock something happened that the host's word gives the time of. The clock is measured, so it can be off a little.</summary>
        internal static float BehindSec(int hostMs, long nowMs) =>
            System.Math.Min(MostBehindSec, System.Math.Max(0, unchecked((int)nowMs - hostMs)) / 1000f);

        /// <summary>Guest: the host's word about just this missile of the caster's cloud, the newest one if a number was used twice. Null: there was none, as for those of the first circle.</summary>
        /// <param name="nth">Which missile of the own cloud, from 1.</param>
        internal static ShotTarget? AboutMissile(System.Collections.Generic.List<ShotTarget> words, byte caster, CloudCount own, int nth)
        {
            for (int i = words.Count - 1; i >= 0; i--)
                if (words[i].Kind == ShotTarget.CloudMade && words[i].Caster == caster && own.InOwn(words[i].Cast, words[i].EnemyId, words[i].AtLast, words[i].Index) == nth) return words[i];
            return null;
        }

        internal static byte[] Write(ShotTarget target)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(target.Caster);
                w.Write(target.Kind);
                w.Write(target.Index);
                w.Write(target.Cast);
                w.Write(target.Round);
                w.Write(target.Target);
                w.Write(target.EnemyId);
                if (target.HasPlace)
                {
                    w.Write(target.X);
                    w.Write(target.Y);
                    w.Write(target.Way);
                }
                if (target.IsOfCloud) w.Write(target.AtLast);
                if (target.Kind == ShotTarget.CloudMade) w.Write(target.HostMs);
                return ms.ToArray();
            }
        }

        internal static ShotTarget Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var target = new ShotTarget
                {
                    Caster = r.ReadByte(), Kind = r.ReadByte(), Index = r.ReadByte(), Cast = r.ReadUInt16(), Round = r.ReadByte(), Target = r.ReadByte(), EnemyId = r.ReadUInt16()
                };
                if (target.Caster > (target.Kind == ShotTarget.WaveHunts ? MaxWave : MaxSlot) || target.Kind > ShotTarget.CloneStop) throw new InvalidDataException($"shot {target.Kind} of slot {target.Caster}");
                if (target.Kind != ShotTarget.KnightRun && target.Target > MaxSlot && target.Target != ShotTarget.Enemy
                    && !(target.Target == ShotTarget.Nobody && MayFindNobody(target.Kind))) throw new InvalidDataException($"shot goes for slot {target.Target}");
                if (target.HasPlace)
                {
                    target.X = WireRead.Finite(r);
                    target.Y = WireRead.Finite(r);
                    target.Way = r.ReadByte();
                }
                if (target.IsOfCloud) target.AtLast = r.ReadByte();
                if (target.Kind == ShotTarget.CloudMade) target.HostMs = r.ReadInt32();
                if (ms.Position != ms.Length) throw new InvalidDataException("shot target: bytes left over");
                return target;
            }
        }
    }
}
