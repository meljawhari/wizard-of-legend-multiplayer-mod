using System;
using System.Net;
using LiteNetLib.Layers;

namespace WolMultiplayer.Network
{
    // Host. LiteNetLib puts a message together that came in parts, and believes the number of parts that a packet claims:
    // each one reserves half a megabyte, also for somebody who has not joined. A guest's largest message
    // (MsgPolicy.HostInboundMax) has three parts. This sees every packet before the library does. It runs on
    // the library's receiving thread.
    //
    // The parts of a larger message arrive as single messages that nothing accepts. They are not dropped, because
    // then the library would wait for them and hold back everything after them.
    internal sealed class FragmentGuard : PacketLayerBase
    {
        internal const int MostParts = 4;
        // A guest's messages are put together one after the other. So few numbers bound what is left unfinished.
        private const int GroupMask = 15;

        // The library's format: [property 5 bits, connection 2 bits, in parts 1 bit][u16 sequence][u8 channel], in parts also
        // [u16 group][u16 part][u16 parts]. Merged: any number of [u16 size][packet] after the first byte.
        private const int PropertyMask = 0x1F, Merged = 12, InParts = 0x80, GroupAt = 4, PartsAt = 8, PartsHeader = 10;
        private const byte NoMessage = 0xFF; // MsgPolicy refuses it

        internal FragmentGuard() : base(0) { }

        public override void ProcessOutBoundPacket(IPEndPoint endPoint, ref byte[] data, ref int offset, ref int length) { }

        public override void ProcessInboundPacket(IPEndPoint endPoint, ref byte[] data, ref int offset, ref int length)
        {
            if (!Tame(data, length)) length = 0; // the library ignores it
        }

        // False: no packet that the library makes.
        internal static bool Tame(byte[] data, int length)
        {
            if (length < 1) return false;
            if ((data[0] & PropertyMask) != Merged)
            {
                TameOne(data, 0, length);
                return true;
            }
            for (int at = 1; at < length;)
            {
                if (at + 2 > length) return false;
                int size = BitConverter.ToUInt16(data, at);
                at += 2;
                if (size == 0 || size > length - at || (data[at] & PropertyMask) == Merged) return false;
                TameOne(data, at, size);
                at += size;
            }
            return true;
        }

        private static void TameOne(byte[] data, int at, int size)
        {
            if ((data[at] & InParts) == 0 || size < PartsHeader) return; // too short: the library refuses it
            if (BitConverter.ToUInt16(data, at + PartsAt) > MostParts)
            {
                data[at] &= InParts - 1;
                data[at + GroupAt] = NoMessage;
                return;
            }
            data[at + GroupAt] &= GroupMask;
            data[at + GroupAt + 1] = 0;
        }
    }
}
