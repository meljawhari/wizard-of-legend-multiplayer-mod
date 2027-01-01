// Shared helpers for feeding decoders bad input.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WolMultiplayer.Tests
{
    // Runs a decoder on many bad inputs. A decoder may return or throw InvalidDataException /
    // EndOfStreamException, within a second of computing. Anything else thrown is collected by type.
    internal sealed class Hostile
    {
        private const int LimitMs = 1000;
        private readonly Dictionary<string, string> _wrong = new Dictionary<string, string>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();

        internal void Run(Action decode, string what)
        {
            double before = Wait.ComputedMs();
            try { decode(); }
            catch (InvalidDataException) { }
            catch (EndOfStreamException) { }
            catch (Exception e)
            {
                string type = e.GetType().Name;
                if (!_wrong.ContainsKey(type)) _wrong[type] = what;
                _counts[type] = _counts.TryGetValue(type, out int n) ? n + 1 : 1;
            }
            double took = Wait.ComputedMs() - before;
            if (took > LimitMs) T.Check(false, $"{what}: took {took:0} ms");
        }

        internal bool Any => _wrong.Count > 0;

        public override string ToString() =>
            string.Join(", ", _wrong.Select(w => $"{_counts[w.Key]}x {w.Key} (first: {w.Value})"));

        internal static IEnumerable<(byte[] Data, string What)> Random(int seed, int rounds, int maxLength)
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < rounds; i++)
            {
                var data = new byte[rng.Next(maxLength + 1)];
                rng.NextBytes(data);
                yield return (data, $"seed {seed} round {i}");
            }
        }

        // A valid frame with a few bytes overwritten: gets much further into a decoder than noise.
        internal static IEnumerable<(byte[] Data, string What)> Mutated(int seed, int rounds, byte[] valid)
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < rounds; i++)
            {
                var data = (byte[])valid.Clone();
                for (int n = rng.Next(1, 5); n > 0; n--) data[rng.Next(data.Length)] = (byte)rng.Next(256);
                yield return (data, $"seed {seed} mutation {i}");
            }
        }

        internal static byte[] With(byte[] valid, int offset, int value)
        {
            var data = (byte[])valid.Clone();
            BitConverter.GetBytes(value).CopyTo(data, offset);
            return data;
        }

        internal static byte[] Cut(byte[] data, int length) => data.Take(length).ToArray();
    }
}
