// Network/LaterList.cs
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LaterListTests
    {
        [Test]
        private static void EachComesOnceWhenItIsDue()
        {
            var list = new LaterList<int>();
            var done = new List<string>();
            list.Add(1f, 0, () => done.Add("a"));
            list.Add(2f, 0, () => done.Add("b"));
            list.Tick(0.9f, _ => false);
            T.Equal(0, done.Count, "too early");
            list.Tick(1f, _ => false);
            list.Tick(1.5f, _ => false);
            T.Equal("a", string.Join(" ", done), "the first, once");
            list.Tick(3f, _ => false);
            T.Equal("a b", string.Join(" ", done), "then the second");
            T.Equal(0, list.Count, "nothing is left");
        }

        [Test]
        private static void WhatWasToComeOfOneThatIsCutShortDoesNot()
        {
            var list = new LaterList<int>();
            var done = new List<string>();
            list.Add(1f, 1, () => done.Add("blow of 1"));
            list.Add(1f, 2, () => done.Add("blow of 2"));
            list.Add(5f, 1, () => done.Add("1 goes out"), ends: true);
            list.Tick(0.5f, who => who == 1);
            T.Equal("1 goes out", string.Join(" ", done), "what puts out comes at once");
            list.Tick(6f, _ => false);
            T.Equal("1 goes out blow of 2", string.Join(" ", done), "the other's goes on, and the first's is gone for good");
        }
    }
}
