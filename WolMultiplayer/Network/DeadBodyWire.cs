using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // DeadBody 0x6A, host to guests: where the body of an enemy that has just died is, and how fast it slides. See FallenBodies.cs. Uses no Unity type.
    //   [u16 enemy][f32 x][f32 y][i16 x][i16 y] the last two its speed in 1/100 unit a second
    internal struct DeadBody
    {
        private const float Fastest = 300f;

        public ushort Id;
        public float X, Y, SpeedX, SpeedY;

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Id);
                w.Write(X);
                w.Write(Y);
                w.Write(Hundredths(SpeedX));
                w.Write(Hundredths(SpeedY));
                return ms.ToArray();
            }
        }

        private static short Hundredths(float speed) => (short)Math.Round(WireFit.Within("speed of a dead body", speed, -Fastest, Fastest) * 100f);

        internal static DeadBody Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var body = new DeadBody { Id = r.ReadUInt16(), X = WireRead.Finite(r), Y = WireRead.Finite(r), SpeedX = r.ReadInt16() / 100f, SpeedY = r.ReadInt16() / 100f };
                if (ms.Position != ms.Length) throw new InvalidDataException("dead body: bytes left over");
                return body;
            }
        }
    }

    /// <summary>Host: when to say where a dead body is. Ten times a second while it moves or was last told to slide, and at the end in any case: something may have
    /// pushed the guest's alone.</summary>
    internal sealed class BodyNews
    {
        internal const float EverySec = 0.1f, SlidesSec = 0.5f; // game time; after that it lies still
        internal const float Moved = 0.05f;

        private readonly float _until;
        private float _next, _x, _y;
        private bool _slides; // so the guests were told

        internal BodyNews(float now, float x, float y, float speedX, float speedY, float forSec = SlidesSec)
        {
            _until = now + forSec;
            _next = now + EverySec;
            _x = x;
            _y = y;
            _slides = IsFast(speedX, speedY);
        }

        private static bool IsFast(float x, float y) => Math.Abs(x) + Math.Abs(y) > Moved;

        internal bool IsOver { get; private set; }

        internal bool IsDue(float now, float x, float y, float speedX, float speedY)
        {
            if (IsOver || now < _next) return false;
            _next = now + EverySec;
            IsOver = now >= _until;
            if (!IsOver && !_slides && Math.Abs(x - _x) + Math.Abs(y - _y) <= Moved) return false;
            _x = x;
            _y = y;
            _slides = IsFast(speedX, speedY);
            return true;
        }
    }
}
