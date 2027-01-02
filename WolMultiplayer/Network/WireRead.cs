using System;
using System.IO;
using System.Text;

namespace WolMultiplayer.Network
{
    // Checked reads for messages from the other side. Uses no Unity type.
    internal static class WireRead
    {
        internal static float Finite(BinaryReader r)
        {
            float value = r.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("not a finite number");
            return value;
        }

        // The stages of a run count from 1 again with each loop, so no player comes near it.
        internal const int MostStages = 100;

        // A number of something, from 0 to max.
        internal static int Count(BinaryReader r, int max)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > max) throw new InvalidDataException("run progress out of range: " + n);
            return n;
        }

        // Any string written by BinaryWriter. A length that is no number or below zero is bad data like any other;
        // BinaryReader.ReadString throws a FormatException or IOException there. Nothing else in the mod calls it.
        internal static string Text(BinaryReader r)
        {
            try { return r.ReadString(); }
            catch (Exception e) when (e is FormatException || (e is IOException && !(e is EndOfStreamException)))
            {
                throw new InvalidDataException(e.Message);
            }
        }

        // A string written by BinaryWriter of at most max bytes; max is below 128, so its length is one byte.
        internal static string Name(BinaryReader r, int max)
        {
            int length = r.ReadByte();
            if (length > max) throw new InvalidDataException($"name of {length} bytes");
            byte[] bytes = r.ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
