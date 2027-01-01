using System;
using System.Net;
using System.Security.Cryptography;

namespace WolMultiplayer.Network
{
    // Anybody can write a false sender address on a UDP packet. So the host answers a first request only with a number
    // made of the address and a secret, and does nothing else for it: no connection, no place, no wrong password noted.
    // The guest asks again with the number, which nobody can do who does not receive at that address.
    internal sealed class AddressProof
    {
        internal const int Bytes = 8;
        private const long PeriodMs = 30000; // good for this period and the next one

        private readonly HMACSHA1 _hash;

        internal AddressProof()
        {
            var secret = new byte[20];
            RandomNumberGenerator.Create().GetBytes(secret);
            _hash = new HMACSHA1(secret);
        }

        internal byte[] For(IPAddress address, long nowMs) => Of(address, nowMs / PeriodMs);

        internal bool IsRight(byte[] proof, IPAddress address, long nowMs) =>
            Same(proof, Of(address, nowMs / PeriodMs)) || Same(proof, Of(address, nowMs / PeriodMs - 1));

        private byte[] Of(IPAddress address, long period)
        {
            byte[] who = address.GetAddressBytes();
            var text = new byte[8 + who.Length];
            BitConverter.GetBytes(period).CopyTo(text, 0);
            who.CopyTo(text, 8);
            var proof = new byte[Bytes];
            Array.Copy(_hash.ComputeHash(text), proof, Bytes);
            return proof;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
