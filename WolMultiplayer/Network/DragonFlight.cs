using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct DragonPlace
    {
        public byte Caster, Number;
        public ushort Cast; // which one, see HunterNumbers
        public ushort AgeMs;              // since it was made
        public float X, Y;
        public byte Way;                  // SharedRun.Way
        public ushort CriedMs;            // how old the host's was when it last cried at a touch; 0: it has not yet. A wave has none
        public float Pace;                // how long the heading of a wave is (WaveWays). A dragon always flies as fast, so 0x62 does not carry it
    }

    /// <summary>Where the host's dragon burst.</summary>
    internal sealed class DragonEnd
    {
        /// <summary>A guest's dragon that would burst sooner than this, before the word, flies on; the clock of one that has run out cannot be set any more.</summary>
        internal const float NearSec = 0.1f;
        /// <summary>It flies on for as long at most. Its player's own is ahead of the word by the way there and back, and by a long picture.</summary>
        internal const float WaitSec = 0.4f;

        /// <summary>So long before its end a guest's touches nobody any more: it may take a step more than the host's, or many while it waits for the word. Longer than a step of the physics.</summary>
        internal const float LastSec = 0.05f;
        /// <summary>The host's word of the end also tells of a cry in so long before it. Longer than LastSec: the guest's may be behind.</summary>
        internal const float CryToldSec = 0.15f;
        /// <summary>The game lets a dragon cry no sooner again.</summary>
        internal const float CryRestSec = 3f;

        public byte Caster, Number;
        public ushort Cast;
        public bool Cried; // it touched somebody just before, and cried
        public float[] At = new float[0]; // x, y: itself, then the pieces of its body

        /// <summary>Guest: whether it strikes nobody any more. By its own time, without what was added.</summary>
        internal static bool IsPast(float left, float waited) => left - waited < LastSec;

        /// <summary>Guest: whether the host's last cry is still to be heard here.</summary>
        /// <param name="sinceOwnCry">since this one cried by its own touch</param>
        internal static bool CriesNow(bool told, float sinceOwnCry) => told && sinceOwnCry >= CryRestSec;

        /// <summary>A guest's gets so much time after the host's cry to touch by itself.</summary>
        internal const float CryAfterSec = 0.1f;
        /// <summary>A cry that is older is not made up any more: who joined later has never seen that touch.</summary>
        internal const float CryFreshSec = 1f;
        /// <summary>An own cry no longer than this before the host's is that one. The game lets a dragon cry every three seconds.</summary>
        internal const float SameCrySec = CryRestSec / 2f;

        /// <summary>Guest: whether a cry of the host's in the middle of the flight is still to be heard here. All three are ages of this dragon; 0 or less: no cry yet.</summary>
        internal static bool Owes(float hostCried, float ownCried, float age) =>
            hostCried > 0f && age >= hostCried + CryAfterSec && age <= hostCried + CryFreshSec && (ownCried <= 0f || ownCried < hostCried - SameCrySec);

        /// <summary>Guest: by how much its time to live has to be changed in this frame.</summary>
        /// <param name="told">whether the host's has burst: then its own time counts again</param>
        /// <param name="waited">what was added to its time already</param>
        /// <param name="hostSilentSec">by how much longer it waits because the host's game stands still</param>
        internal static float Longer(bool told, float left, float waited, float hostSilentSec = 0f) =>
            told ? -Math.Min(left, waited)
            : left < NearSec && waited < WaitSec + hostSilentSec ? Math.Min(NearSec - left, WaitSec + hostSilentSec - waited) : 0f;
    }

    // DragonFlight 0x62, host to guests, ten times a second as long as there are dragons, unreliable: where each one is, see DragonFlights.
    //   [u8 n] n x [u8 caster][u8 cast][u8 which one of it][u16 age in ms][f32 x][f32 y][u8 way][u16 how old it was in ms as it last cried at a touch, 0: never]
    // With 128 in the first byte: where one of them burst, in three frames on end.
    //   [u8 128 + n, 1 to 16; + 64: it cried just before] [u8 caster][u8 cast][u8 which one of it] n x [f32 x][f32 y]: itself, then the pieces of its body
    // Uses no Unity type.
    internal static class DragonFlightWire
    {
        internal const int Most = 64, MostPieces = 16;
        private const byte Burst = 128, Cry = 64;
        private const int MaxSlot = 3;

        internal static bool IsEnd(byte[] data) => data.Length > 0 && (data[0] & Burst) != 0;

        internal static byte[] WriteEnd(DragonEnd end)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int count = Math.Min(end.At.Length / 2, MostPieces);
                w.Write((byte)(Burst | (end.Cried ? Cry : 0) | count));
                w.Write(end.Caster);
                w.Write(end.Cast);
                w.Write(end.Number);
                for (int i = 0; i < 2 * count; i++) w.Write(end.At[i]);
                return ms.ToArray();
            }
        }

        internal static DragonEnd ReadEnd(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte first = r.ReadByte();
                int count = first & ~(Burst | Cry);
                if (count == 0 || count > MostPieces) throw new InvalidDataException($"a dragon of {count} places");
                var end = new DragonEnd { Cried = (first & Cry) != 0, Caster = r.ReadByte(), Cast = r.ReadUInt16(), Number = r.ReadByte(), At = new float[2 * count] };
                if (end.Caster > MaxSlot) throw new InvalidDataException($"dragon of slot {end.Caster}");
                for (int i = 0; i < 2 * count; i++) end.At[i] = WireRead.Finite(r);
                if (ms.Position != ms.Length) throw new InvalidDataException("dragon: bytes left over");
                return end;
            }
        }

        internal static byte[] Write(List<DragonPlace> all)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int count = Math.Min(all.Count, Most);
                w.Write((byte)count);
                for (int i = 0; i < count; i++)
                {
                    var one = all[i];
                    w.Write(one.Caster);
                    w.Write(one.Cast);
                    w.Write(one.Number);
                    w.Write(one.AgeMs);
                    w.Write(one.X);
                    w.Write(one.Y);
                    w.Write(one.Way);
                    w.Write(one.CriedMs);
                }
                return ms.ToArray();
            }
        }

        internal static List<DragonPlace> Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                int count = r.ReadByte();
                if (count == 0 || count > Most) throw new InvalidDataException($"{count} dragons");
                var all = new List<DragonPlace>(count);
                for (int i = 0; i < count; i++)
                {
                    var one = new DragonPlace
                    {
                        Caster = r.ReadByte(), Cast = r.ReadUInt16(), Number = r.ReadByte(), AgeMs = r.ReadUInt16(),
                        X = WireRead.Finite(r), Y = WireRead.Finite(r), Way = r.ReadByte(), CriedMs = r.ReadUInt16()
                    };
                    if (one.Caster > MaxSlot) throw new InvalidDataException($"dragon of slot {one.Caster}");
                    all.Add(one);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("dragons: bytes left over");
                return all;
            }
        }
    }

    /// <summary>
    /// Guest: the way of one dragon, or of one wave that steers (WaveWays). The host's word is older than what is seen here, so it is compared with where this one was at the same age, and
    /// what lay between them is made up over the next steps. So it does not lag behind. No Unity types: the unit tests link this file.
    /// </summary>
    internal sealed class DragonFlight
    {
        internal const float Part = 0.2f; // of what is still missing, in each physics step
        private readonly float _part;
        private const int Kept = 128;     // steps, 2.5 s

        private struct Point { public float Age, X, Y, Way, Pace; }

        private readonly List<Point> _was = new List<Point>();
        private readonly List<DragonPlace> _ahead = new List<DragonPlace>(); // the host's was made earlier than this one
        private float _x, _y, _turn, _longer, _newest = -1f;

        internal DragonFlight(float part = Part) => _part = part;

        /// <summary>In each step: where it is now and which way it flies, in radians.</summary>
        internal void Is(float age, float x, float y, float way, float pace = 0f)
        {
            if (_was.Count == Kept) _was.RemoveAt(0);
            _was.Add(new Point { Age = age, X = x, Y = y, Way = way, Pace = pace });
            for (int i = 0; i < _ahead.Count; i++)
                if (_ahead[i].AgeMs / 1000f <= age) Compare(_ahead[i]);
            _ahead.RemoveAll(w => w.AgeMs / 1000f <= age);
        }

        internal void Hears(DragonPlace host)
        {
            if (_was.Count > 0 && host.AgeMs / 1000f <= _was[_was.Count - 1].Age) Compare(host);
            else if (_ahead.Count < Kept) _ahead.Add(host);
        }

        private void Compare(DragonPlace host)
        {
            float age = host.AgeMs / 1000f;
            if (age <= _newest) return; // it overtook another
            int at = _was.FindLastIndex(p => p.Age <= age);
            if (at < 0) return;
            _newest = age;
            Point was = _was[at], next = at + 1 < _was.Count ? _was[at + 1] : was;
            float part = next.Age > was.Age ? (age - was.Age) / (next.Age - was.Age) : 0f;
            _x = host.X - (was.X + part * (next.X - was.X));
            _y = host.Y - (was.Y + part * (next.Y - was.Y));
            _longer = host.Pace - (was.Pace + part * (next.Pace - was.Pace));
            _turn = Turn((float)(host.Way * Math.PI / 128) - (was.Way + part * Turn(next.Way - was.Way)));
        }

        /// <summary>By how much to move and turn it in this step, in radians.</summary>
        internal void Step(out float x, out float y, out float turn) => Step(out x, out y, out turn, out _);

        /// <param name="longer">By how much its heading gets longer; below 0: shorter.</param>
        internal void Step(out float x, out float y, out float turn, out float longer)
        {
            longer = _longer * _part;
            _longer -= longer;
            x = _x * _part;
            y = _y * _part;
            turn = _turn * _part;
            _x -= x;
            _y -= y;
            _turn -= turn;
            // The next word is compared with a way on which this has been made up already.
            for (int i = 0; i < _was.Count; i++)
            {
                var p = _was[i];
                p.X += x;
                p.Y += y;
                p.Way += turn;
                p.Pace += longer;
                _was[i] = p;
            }
        }

        private static float Turn(float angle) => (float)(angle - 2 * Math.PI * Math.Round(angle / (2 * Math.PI)));
    }
}
