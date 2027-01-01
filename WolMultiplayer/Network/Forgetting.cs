using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    internal static class Forgetting
    {
        /// <summary>Takes out what counted only until before that time. Returns how many went.</summary>
        internal static int Old<TKey, T>(Dictionary<TKey, T> all, Func<T, float> until, float before)
        {
            List<TKey>? gone = null;
            foreach (var one in all)
                if (until(one.Value) < before) (gone ??= new List<TKey>()).Add(one.Key);
            return Without(all, gone);
        }

        /// <summary>Takes out those whose key is gone. Returns how many went.</summary>
        internal static int Keys<TKey, T>(Dictionary<TKey, T> all, Func<TKey, bool> isGone)
        {
            List<TKey>? gone = null;
            foreach (var one in all)
                if (isGone(one.Key)) (gone ??= new List<TKey>()).Add(one.Key);
            return Without(all, gone);
        }

        private static int Without<TKey, T>(Dictionary<TKey, T> all, List<TKey>? gone)
        {
            if (gone == null) return 0;
            foreach (var key in gone) all.Remove(key);
            return gone.Count;
        }
    }
}
