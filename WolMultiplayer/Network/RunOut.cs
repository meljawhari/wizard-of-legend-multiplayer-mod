using System;
using System.IO;
using UnityEngine;

namespace WolMultiplayer.Network
{
    // A wizard runs out of the end of its cast if its stick is moved in the last part of it. The movement that is sent is only the
    // newest state: a touch shorter than the difference between the screens was over when the other wizard came to that part, or
    // two inputs arrived in one frame and the later one said "still". Then the other wizard stood out the cast while the player's
    // own had run off (playthrough, 429.2 s: run for 50 ms, on the host not at all). So the player's screen says out of which cast
    // it ran and which way, with every input until the next time, and the others let their copy run out of the same cast.
    internal struct RunOut
    {
        public CastId Cast; // Press 0 = none
        public Vector2 Way;

        internal bool Equals(RunOut other) => Cast.Equals(other.Cast) && Way.x == other.Way.x && Way.y == other.Way.y;

        /// <summary>The stick of a copy of the wizard: what was told, where the one that arrived says "still" and the copy has come as far.</summary>
        /// <param name="here">the cast that the copy is in</param>
        /// <param name="animTime">how far that is</param>
        /// <param name="runAt">from where the game lets a stick run out of it</param>
        internal Vector2 Stick(Vector2 arrived, CastId here, float animTime, float runAt) =>
            arrived.x == 0f && arrived.y == 0f && Cast.Press != 0 && Cast.Equals(here) && animTime >= runAt ? Way : arrived;

        internal void Write(BinaryWriter w)
        {
            if (Cast.Press == 0)
            {
                w.Write((byte)0);
                return;
            }
            w.Write((byte)(Cast.Skill + 1));
            w.Write(Cast.Press);
            w.Write(Cast.Number);
            WriteWay(w, Way);
        }

        /// <summary>A direction in two bytes. Exact where it matters: straight, and diagonal to both sides alike.</summary>
        internal static void WriteWay(BinaryWriter w, Vector2 way)
        {
            w.Write(Part(way.x));
            w.Write(Part(way.y));
        }

        internal static RunOut Read(BinaryReader r)
        {
            var run = new RunOut();
            int skill = r.ReadByte();
            if (skill == 0) return run;
            run.Cast = new CastId { Skill = skill - 1, Press = r.ReadUInt16(), Number = r.ReadByte() };
            run.Way = ReadWay(r);
            return run;
        }

        internal static Vector2 ReadWay(BinaryReader r)
        {
            float x = r.ReadSByte() / 127f, y = r.ReadSByte() / 127f;
            double length = Math.Sqrt(x * x + y * y);
            return length > 1.0 ? new Vector2((float)(x / length), (float)(y / length)) : new Vector2(x, y);
        }

        private static sbyte Part(float value) => (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, value)) * 127f);
    }
}
