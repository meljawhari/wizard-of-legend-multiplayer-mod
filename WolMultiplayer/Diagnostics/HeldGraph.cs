#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: who names whom, for every root and not only for the first. HeldWalk counts what two roots hold for the first of them, and that named the wrong list once
    /// (AttackDice, package MEMLEAK): what hangs together by a chain stood under whichever name came first. Here each thing knows all that name it, so one can go from an old wizard back to every root.
    /// Done in parts, a few milliseconds in each picture, so that a session goes on. Uses no Unity type.
    /// </summary>
    internal sealed class HeldGraph
    {
        private sealed class Same : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object one) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(one);
        }

        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private readonly Func<object, HeldWalk.Kind> _kindOf;
        private readonly Func<object, bool>? _leaveOut;
        private readonly Dictionary<object, int> _numbers = new Dictionary<object, int>(new Same());
        private readonly List<object> _things = new List<object>();   // a root is the string of its name, in a box of its own
        private readonly List<bool> _isRoot = new List<bool>();
        private readonly List<int> _firstEdge = new List<int>();      // of those that name it; -1 = nobody
        private readonly List<int> _edgeFrom = new List<int>(), _edgeNext = new List<int>();
        private readonly List<string> _edgeBy = new List<string>();
        private readonly Dictionary<Type, FieldInfo[]> _fields = new Dictionary<Type, FieldInfo[]>();
        private readonly Dictionary<string, int> _roots = new Dictionary<string, int>();
        private int _next;

        internal int Things => _things.Count;
        internal int Edges => _edgeFrom.Count;

        internal HeldGraph(Func<object, HeldWalk.Kind> kindOf, Func<object, bool>? leaveOut = null)
        {
            _kindOf = kindOf;
            _leaveOut = leaveOut;
        }

        /// <summary>A static field, or live = a thing that the game itself keeps, whoever names it.</summary>
        internal void Root(string name, object? held, bool live = false)
        {
            if (held == null) return;
            if (!_roots.TryGetValue(name, out int root))
            {
                _roots[name] = root = _things.Count;
                Put(new Named(name), true);
            }
            if (live) Edge(root, held, "", true);
            else Meet(root, held, "");
        }

        private sealed class Named
        {
            internal readonly string Name;
            internal Named(string name) { Name = name; }
        }

        /// <summary>Goes on for so long. True: all was looked at.</summary>
        internal bool Step(int ms)
        {
            long until = Stopwatch.GetTimestamp() + ms * Stopwatch.Frequency / 1000;
            for (int done = 1; _next < _things.Count; done++)
            {
                if ((done & 63) == 0 && Stopwatch.GetTimestamp() > until) return false;
                int at = _next++;
                if (!_isRoot[at]) LookInto(at, _things[at]);
            }
            return true;
        }

        private void LookInto(int at, object one)
        {
            if (one is string) return;
            if (one is Array many)
            {
                if (!HoldsNothing(many.GetType().GetElementType()!))
                    foreach (object? inner in many) Meet(at, inner, "[]");
                return;
            }
            In(at, one, "");
        }

        private void In(int at, object one, string before)
        {
            foreach (var field in FieldsOf(one.GetType()))
                if (!HoldsNothing(field.FieldType)) Meet(at, field.GetValue(one), before == "" ? field.Name : before);
        }

        private void Meet(int from, object? one, string by)
        {
            if (one == null || one is string || one is MemberInfo || one is Assembly || one is Module || one is Pointer || one is System.Threading.Thread) return;
            if (one.GetType().IsValueType) { In(from, one, by); return; }
            if (_leaveOut != null && _leaveOut(one)) return;
            // One of the scene is a root of its own: whoever names it does not keep it.
            if (_kindOf(one) != HeldWalk.Kind.Live) Edge(from, one, by, false);
        }

        private void Edge(int from, object to, string by, bool live)
        {
            if (!_numbers.TryGetValue(to, out int at))
            {
                _numbers[to] = at = _things.Count;
                Put(to, false);
            }
            _edgeFrom.Add(from);
            _edgeBy.Add(by);
            _edgeNext.Add(_firstEdge[at]);
            _firstEdge[at] = _edgeFrom.Count - 1;
        }

        private void Put(object one, bool isRoot)
        {
            _things.Add(one);
            _isRoot.Add(isRoot);
            _firstEdge.Add(-1);
        }

        /// <summary>How one thing is held.</summary>
        internal sealed class Way
        {
            /// <summary>The root, or one of the others that were asked for, from which it is reached; and the way there, by the shortest one.</summary>
            internal string From = "", By = "";
            internal bool ByAnother;
            internal int Other = -1;
        }

        /// <summary>All roots and all others of <paramref name="asked"/> from which this one is reached without passing one of the others.</summary>
        internal List<Way> WaysTo(object one, ICollection<object> asked)
        {
            var ways = new List<Way>();
            if (!_numbers.TryGetValue(one, out int start)) return ways;
            var others = new HashSet<int>();
            foreach (var other in asked) if (_numbers.TryGetValue(other, out int number)) others.Add(number);
            var seen = new Dictionary<int, int> { { start, -1 } }; // thing -> the edge by which we came to it, which leads on towards the one
            var towards = new Dictionary<int, int>();
            var open = new Queue<int>();
            open.Enqueue(start);
            while (open.Count > 0)
            {
                int at = open.Dequeue();
                if (at != start && (_isRoot[at] || others.Contains(at)))
                {
                    ways.Add(new Way { From = NameOf(at), By = Tell(at, seen, towards), ByAnother = !_isRoot[at], Other = _isRoot[at] ? -1 : at });
                    continue;
                }
                for (int edge = _firstEdge[at]; edge >= 0; edge = _edgeNext[edge])
                {
                    int from = _edgeFrom[edge];
                    if (seen.ContainsKey(from)) continue;
                    seen[from] = edge;
                    towards[from] = at;
                    open.Enqueue(from);
                }
            }
            return ways;
        }

        internal int NumberOf(object one) => _numbers.TryGetValue(one, out int number) ? number : -1;

        private string NameOf(int at) => _things[at] is Named root ? root.Name : _things[at].GetType().Name;

        private const int MostTold = 14;

        private string Tell(int from, Dictionary<int, int> seen, Dictionary<int, int> towards)
        {
            var parts = new List<string> { NameOf(from) };
            for (int at = from; towards.TryGetValue(at, out int to); at = to)
            {
                string by = _edgeBy[seen[at]];
                parts.Add((by == "" ? "" : "." + by + " ") + Short(_things[to].GetType()));
            }
            if (parts.Count > MostTold) parts = parts.Take(MostTold / 2).Concat(new[] { "(" + (parts.Count - MostTold) + " more)" }).Concat(parts.Skip(parts.Count - MostTold / 2)).ToList();
            return string.Join(" > ", parts.ToArray());
        }

        private static string Short(Type type) => type.IsNested && type.DeclaringType != null ? type.DeclaringType.Name + "/" + type.Name : type.Name;

        private static bool HoldsNothing(Type type) => type.IsPrimitive || type.IsEnum || type.IsPointer || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime);

        private FieldInfo[] FieldsOf(Type type)
        {
            if (_fields.TryGetValue(type, out var known)) return known;
            var all = new List<FieldInfo>();
            for (Type? t = type; t != null; t = t.BaseType) all.AddRange(t.GetFields(Own));
            return _fields[type] = all.ToArray();
        }
    }
}
#endif
