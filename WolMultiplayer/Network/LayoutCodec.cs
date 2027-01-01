using System.Collections.Generic;
using System.Text;

namespace WolMultiplayer.Network
{
    // LayoutData wire codec. No Unity, BepInEx or Harmony types: the unit tests link this file.
    public struct LayoutRecord
    {
        public string Name;
        public int RowOffset;
        public int ColOffset;
        public int Direction;  // MapDirections cast to int
        public bool IsRoom;
    }

    public static class LayoutSerializer
    {
        private const int RecordHeader = 1 + 4 + 4 + 4 + 2; // a record without its name

        public static byte[] Serialize(List<LayoutRecord> records)
        {
            int size = 4;
            foreach (var r in records)
            {
                size += RecordHeader + Encoding.UTF8.GetByteCount(r.Name);
            }

            var buf = new byte[size];
            int pos = 0;

            Write4(buf, ref pos, records.Count);
            foreach (var r in records)
            {
                var nameBytes = Encoding.UTF8.GetBytes(r.Name);
                buf[pos++] = (byte)(r.IsRoom ? 1 : 0);
                Write4(buf, ref pos, r.RowOffset);
                Write4(buf, ref pos, r.ColOffset);
                Write4(buf, ref pos, r.Direction);
                Write2(buf, ref pos, (ushort)nameBytes.Length);
                System.Buffer.BlockCopy(nameBytes, 0, buf, pos, nameBytes.Length);
                pos += nameBytes.Length;
            }

            return buf;
        }

        public static List<LayoutRecord> Deserialize(byte[] data)
        {
            var records = new List<LayoutRecord>();
            int pos = 0;

            if (data.Length < 4) throw new System.IO.EndOfStreamException();
            int count = Read4(data, ref pos);
            // Wire-safety cap: real dungeons generate hundreds of placements; a
            // hostile/corrupt count would otherwise walk far past the buffer.
            if (count < 0 || count > 50000)
                throw new System.IO.InvalidDataException($"LayoutData record count out of range: {count}");
            for (int i = 0; i < count; i++)
            {
                if (data.Length - pos < RecordHeader) throw new System.IO.EndOfStreamException();
                var r = new LayoutRecord();
                r.IsRoom     = data[pos++] == 1;
                r.RowOffset  = Read4(data, ref pos);
                r.ColOffset  = Read4(data, ref pos);
                r.Direction  = Read4(data, ref pos);
                // MapDirections: none (the start room) or exactly one of west, east, south, north.
                if (r.Direction != 0 && r.Direction != 1 && r.Direction != 2 && r.Direction != 4 && r.Direction != 8)
                    throw new System.IO.InvalidDataException($"LayoutData direction out of range: {r.Direction}");
                int nameLen  = Read2(data, ref pos);
                if (nameLen > data.Length - pos)
                    throw new System.IO.InvalidDataException($"LayoutData name length out of range: {nameLen}");
                r.Name       = Encoding.UTF8.GetString(data, pos, nameLen);
                pos += nameLen;
                records.Add(r);
            }

            return records;
        }

        static void Write4(byte[] buf, ref int pos, int v)
        {
            var b = System.BitConverter.GetBytes(v);
            System.Buffer.BlockCopy(b, 0, buf, pos, 4);
            pos += 4;
        }

        static void Write2(byte[] buf, ref int pos, ushort v)
        {
            var b = System.BitConverter.GetBytes(v);
            System.Buffer.BlockCopy(b, 0, buf, pos, 2);
            pos += 2;
        }

        static int Read4(byte[] data, ref int pos)
        {
            int v = System.BitConverter.ToInt32(data, pos);
            pos += 4;
            return v;
        }

        static int Read2(byte[] data, ref int pos)
        {
            int v = System.BitConverter.ToUInt16(data, pos);
            pos += 2;
            return v;
        }
    }
}
