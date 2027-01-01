#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: who keeps what in memory. Goes from each root through all that hangs on it; what two roots hold counts for the first.
    /// The sizes are reckoned from the fields (64 bit: 8 bytes for a reference, 16 before each object), so they say which is large, not how
    /// large to the byte. Uses no Unity type.
    /// </summary>
    internal sealed class HeldWalk
    {
        internal enum Kind
        {
            Plain, // look into it
            Live,  // an object of the scene: a root of its own, whoever names it
            Dead   // one that the game has destroyed, and that somebody still names
        }

        internal sealed class Share
        {
            public string Root = "";
            public int Objects, Dead;
            public long Bytes;
            public readonly Dictionary<string, int> DeadTypes = new Dictionary<string, int>();
        }

        /// <summary>How much of each root and of each class there was at one moment. Keeps nothing of what it counted.</summary>
        internal sealed class Census
        {
            internal readonly Dictionary<string, long[]> Roots = new Dictionary<string, long[]>(), Classes = new Dictionary<string, long[]>(); // objects, bytes

            /// <summary>What there is more of than before, the most bytes first: "Tile 500 (+200), 40 KB more".</summary>
            internal static IEnumerable<string> More(Dictionary<string, long[]> before, Dictionary<string, long[]> now, int most) =>
                now.Select(one =>
                    {
                        before.TryGetValue(one.Key, out var then);
                        return new { one.Key, Objects = one.Value[0], New = one.Value[0] - (then == null ? 0 : then[0]), Bytes = one.Value[1] - (then == null ? 0 : then[1]) };
                    })
                    .Where(one => one.Bytes > 0).OrderByDescending(one => one.Bytes).Take(most)
                    .Select(one => $"{one.Key} {one.Objects} ({(one.New < 0 ? "" : "+")}{one.New}), {one.Bytes >> 10} KB more");
        }

        internal Census Count()
        {
            var all = new Census();
            foreach (var share in _shares.Values) all.Roots[share.Root] = new[] { share.Objects, share.Bytes };
            foreach (var one in _classes) all.Classes[one.Key.ToString()] = one.Value;
            return all;
        }

        private sealed class Same : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object one) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(one);
        }

        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private readonly Func<object, Kind> _kindOf;
        private readonly long _until;
        private readonly Dictionary<object, bool> _seen = new Dictionary<object, bool>(new Same());
        private readonly Dictionary<Type, FieldInfo[]> _fields = new Dictionary<Type, FieldInfo[]>();
        private readonly Dictionary<Type, int> _sizes = new Dictionary<Type, int>();
        private readonly Dictionary<Type, long[]> _classes = new Dictionary<Type, long[]>();
        private readonly Stack<object> _open = new Stack<object>();
        private readonly Dictionary<string, Share> _shares = new Dictionary<string, Share>();

        /// <summary>The time was up: what is left was not looked at.</summary>
        internal bool CutShort { get; private set; }

        internal IEnumerable<Share> Shares => _shares.Values;

        internal HeldWalk(Func<object, Kind> kindOf, int limitMs)
        {
            _kindOf = kindOf;
            _until = Stopwatch.GetTimestamp() + limitMs * Stopwatch.Frequency / 1000;
        }

        /// <param name="live">It is an object of the scene itself, so look into it.</param>
        internal void From(string root, object? held, bool live = false)
        {
            if (held == null || CutShort) return;
            if (!_shares.TryGetValue(root, out var share)) _shares[root] = share = new Share { Root = root };
            if (live)
            {
                if (_seen.ContainsKey(held)) return;
                _seen[held] = true;
                Look(held, share);
            }
            else Meet(held, share);
            int count = 0;
            while (_open.Count > 0)
            {
                if ((++count & 255) == 0 && Stopwatch.GetTimestamp() > _until)
                {
                    CutShort = true;
                    _open.Clear();
                    return;
                }
                Look(_open.Pop(), share);
            }
        }

        private void Meet(object? one, Share share)
        {
            // What the runtime itself keeps, for as long as the game runs.
            if (one == null || one is MemberInfo || one is Assembly || one is Module || one is Pointer || one is System.Threading.Thread) return;
            if (one.GetType().IsValueType) { In(one, share); return; }
            if (_seen.ContainsKey(one)) return;
            var kind = one is string ? Kind.Plain : _kindOf(one);
            if (kind == Kind.Live) return;
            _seen[one] = true;
            if (kind == Kind.Dead)
            {
                share.Dead++;
                string name = one.GetType().Name;
                share.DeadTypes.TryGetValue(name, out int before);
                share.DeadTypes[name] = before + 1;
            }
            _open.Push(one);
        }

        private void Look(object one, Share share)
        {
            long before = share.Bytes;
            LookInto(one, share);
            if (!_classes.TryGetValue(one.GetType(), out var count)) _classes[one.GetType()] = count = new long[2];
            count[0]++;
            count[1] += share.Bytes - before;
        }

        private void LookInto(object one, Share share)
        {
            share.Objects++;
            if (one is string text) { share.Bytes += 22 + 2 * text.Length; return; }
            if (one is Array many)
            {
                var of = many.GetType().GetElementType()!;
                share.Bytes += 32 + (long)many.Length * SizeIn(of);
                if (HoldsNothing(of)) return;
                foreach (object? inner in many) Meet(inner, share);
                return;
            }
            share.Bytes += 16 + FieldsOf(one.GetType()).Sum(field => SizeIn(field.FieldType));
            In(one, share);
        }

        private void In(object one, Share share)
        {
            foreach (var field in FieldsOf(one.GetType()))
                if (!HoldsNothing(field.FieldType)) Meet(field.GetValue(one), share);
        }

        private static bool HoldsNothing(Type type) => type.IsPrimitive || type.IsEnum || type.IsPointer || type == typeof(decimal) || type == typeof(DateTime);

        private FieldInfo[] FieldsOf(Type type)
        {
            if (_fields.TryGetValue(type, out var known)) return known;
            var all = new List<FieldInfo>();
            for (Type? t = type; t != null; t = t.BaseType) all.AddRange(t.GetFields(Own));
            return _fields[type] = all.ToArray();
        }

        // In the object that has such a field, or in an array.
        private int SizeIn(Type type)
        {
            if (!type.IsValueType) return 8;
            if (_sizes.TryGetValue(type, out int known)) return known;
            int size = type.IsEnum ? 4 : type == typeof(bool) || type == typeof(byte) || type == typeof(sbyte) ? 1 : type == typeof(char) || type == typeof(short) || type == typeof(ushort) ? 2
                : type == typeof(long) || type == typeof(ulong) || type == typeof(double) || type == typeof(IntPtr) || type == typeof(UIntPtr) ? 8 : type.IsPrimitive ? 4
                : FieldsOf(type).Sum(field => SizeIn(field.FieldType));
            return _sizes[type] = size;
        }
    }
}
#endif
