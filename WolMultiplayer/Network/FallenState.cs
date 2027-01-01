using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // No Unity, BepInEx or Harmony types in this file: the unit tests link it.
    //
    // Host -> guests, at once when somebody falls or becomes a ghost, and 20 times a second while a wizard is dead or a soul lies around: everything
    // a guest needs to show the fallen. Each message is complete, so a lost one does not matter
    // and somebody who has just joined needs nothing else. One that was overtaken on its way is
    // left out (StreamOrder): it would take back a soul that a ghost has collected, and the next
    // one would show that once more.
    //   [u16 number][u8 run over][f32 run time in s][u16 souls taken so far][u8 n]  n x [u8 slot][u8 how][f32 x, y][u16 souls][u8 watched slot]
    //                [u8 m]  m x [u8 number in the soul pool][f32 x, y]
    internal enum Fallen : byte
    {
        Lying,   // no way up before the next floor
        Ghost,   // x, y, souls and the watched slot belong to the ghost
        HasItem, // may get up with an item
        GettingUp
    }

    internal struct FallenWizard
    {
        public byte Slot;
        public Fallen How;
        public float X, Y;
        public ushort Souls;
        public byte Watched;
    }

    internal struct SoulSpot
    {
        public byte Number;
        public float X, Y;
    }

    /// <summary>
    /// Host: when the next message is due. As soon as somebody falls, becomes a ghost or gets up, and else 20 times a second. A ghost appears on the guests with
    /// the first message about it. That came up to 0.05 s late, and one whose player holds a direction flies 17 units a second: it was 2.6 to 3.1 units behind for as long as it
    /// flew, and so were its emotes (moments-random 2026-12-29_14-07-22, 62 s).
    /// </summary>
    internal sealed class FallenBeat
    {
        internal const float IntervalSec = 0.05f;

        /// <summary>
        /// For so long after the last one is up, the guests are told that nobody lies there any more. The news goes unreliably, and a guest is only thrown out after
        /// NetManager.LivenessTimeoutMs of silence: one second of it was not enough, and a break of the line over just that second left souls that nobody could take.
        /// </summary>
        internal const float EmptySec = 6f;
        private float _next;
        private int _told;

        /// <summary>For IsDue: how one of them is. Of all of them together: or.</summary>
        internal static int Of(int slot, Fallen how) => ((int)how + 1) << (3 * slot);

        internal bool IsDue(float now, int how)
        {
            if (now < _next && how == _told) return false;
            _next = now + IntervalSec;
            _told = how;
            return true;
        }
    }

    internal sealed class FallenState
    {
        internal const int MaxWizards = 4;
        internal const int MaxSouls = 64;
        internal const byte Nobody = 255;

        internal ushort Number;
        internal bool RunOver;
        internal float RunTime; // for the summary
        internal ushort Taken;  // souls that were taken in this session, each once: two ghosts at one soul count one each

        /// <summary>
        /// Guest: how many souls were dropped onto a ghost and taken between two messages, so that they never lay here. By what the ghosts have it cannot be told: two ghosts
        /// that touch one soul in the same frame have both one more (playthrough-earth 2026-12-30_14-49-56, 125.5 and 271.2 s: a soul was shown that there never was).
        /// </summary>
        /// <param name="gained">What the ghosts have more than before.</param>
        /// <param name="vanished">Souls that lay here and are gone.</param>
        internal static int NeverLay(ushort takenBefore, ushort taken, int gained, int vanished) =>
            Math.Max(0, Math.Min(gained, (ushort)(taken - takenBefore)) - vanished);
        internal readonly List<FallenWizard> Wizards = new List<FallenWizard>();
        internal readonly List<SoulSpot> Souls = new List<SoulSpot>();

        /// <summary>
        /// Host: whom a ghost will follow that has not chosen yet. The game chooses in Ghost.Start, a frame after the ghost is made, and the first message
        /// goes out before that. It named nobody, and the camera of the fallen player went to a friend, back and to the friend again. The same choice as the
        /// game's (the last living one) and Spectate.WatchedDeadPrefix's (the next one if that one's player is away).
        /// </summary>
        /// <param name="slot">Whose ghost it is; the answer if nobody else lives.</param>
        internal static byte WillFollow(int slot, Func<int, bool> lives, Func<int, bool> isAway)
        {
            int last = -1;
            for (int other = 0; other < MaxWizards; other++)
                if (other != slot && lives(other)) last = other;
            if (last < 0) return (byte)slot;
            for (int step = 0; step < MaxWizards; step++)
            {
                int other = (last + step) % MaxWizards;
                if (other != slot && lives(other) && !isAway(other)) return (byte)other;
            }
            return (byte)last;
        }

        /// <summary>
        /// Host: this ghost has all the souls that it needs, and leaves one to another that does not. The game was made for one ghost, which takes every soul it touches:
        /// one whose player did not get up yet took 44, and the friend behind it stayed at 4 of 5 (spectate-3p 2026-12-29_18-23-33). More than enough do nothing in the game.
        /// </summary>
        /// <param name="lacks">How many each other ghost still needs.</param>
        internal static bool LeavesSouls(int souls, int needed, IEnumerable<int> lacks)
        {
            if (souls < needed) return false;
            foreach (int more in lacks)
                if (more > 0) return true;
            return false;
        }

        internal bool IsEmpty => !RunOver && Wizards.Count == 0 && Souls.Count == 0;

        internal byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Number);
                w.Write(RunOver);
                w.Write(RunTime);
                w.Write(Taken);
                w.Write((byte)Wizards.Count);
                foreach (var f in Wizards)
                {
                    w.Write(f.Slot);
                    w.Write((byte)f.How);
                    w.Write(f.X);
                    w.Write(f.Y);
                    w.Write(f.Souls);
                    w.Write(f.Watched);
                }
                w.Write((byte)Souls.Count);
                foreach (var s in Souls)
                {
                    w.Write(s.Number);
                    w.Write(s.X);
                    w.Write(s.Y);
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        // Throws on anything the host would not send.
        internal static FallenState Deserialize(byte[] data)
        {
            var state = new FallenState();
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                state.Number = r.ReadUInt16();
                state.RunOver = r.ReadBoolean();
                state.RunTime = ReadFinite(r);
                state.Taken = r.ReadUInt16();
                int wizards = r.ReadByte();
                if (wizards > MaxWizards) throw new InvalidDataException($"FallenState with {wizards} wizards");
                for (int i = 0; i < wizards; i++)
                {
                    var f = new FallenWizard
                    {
                        Slot = r.ReadByte(), How = (Fallen)r.ReadByte(),
                        X = ReadFinite(r), Y = ReadFinite(r),
                        Souls = r.ReadUInt16(), Watched = r.ReadByte(),
                    };
                    if (f.Slot >= MaxWizards || f.How > Fallen.GettingUp
                        || (f.Watched >= MaxWizards && f.Watched != Nobody))
                        throw new InvalidDataException($"FallenState wizard {f.Slot}/{f.How}/{f.Watched}");
                    state.Wizards.Add(f);
                }
                int souls = r.ReadByte();
                if (souls > MaxSouls) throw new InvalidDataException($"FallenState with {souls} souls");
                for (int i = 0; i < souls; i++)
                    state.Souls.Add(new SoulSpot { Number = r.ReadByte(), X = ReadFinite(r), Y = ReadFinite(r) });
                if (ms.Position != ms.Length) throw new InvalidDataException("FallenState is too long");
            }
            return state;
        }

        private static float ReadFinite(BinaryReader r)
        {
            float value = r.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("FallenState number is not finite");
            return value;
        }
    }
}
