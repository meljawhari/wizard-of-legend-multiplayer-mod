#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>Test builds: which static lists grow. What such a list holds is never garbage. Uses no Unity type.</summary>
    internal sealed class HeldThings
    {
        private readonly List<FieldInfo> _fields;
        private readonly Dictionary<FieldInfo, int> _first = new Dictionary<FieldInfo, int>();

        internal HeldThings(IEnumerable<FieldInfo> fields) { _fields = fields.ToList(); }

        internal static IEnumerable<FieldInfo> ListsOf(IEnumerable<Type> types) => types.Where(type => !type.ContainsGenericParameters)
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(field => !field.IsLiteral && Holds(field.FieldType));

        private static bool Holds(Type type) => type.IsArray ? Holds(type.GetElementType()!)
            : type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type) && (typeof(ICollection).IsAssignableFrom(type) || type.GetProperty("Count") != null);

        /// <summary>All that the lists hold now, and those that grew most since the first look, "Type.list 40 (+30)", separated by commas.</summary>
        internal int Look(out string grew, int most = 8)
        {
            int all = 0;
            var more = new List<KeyValuePair<FieldInfo, int>>();
            var now = new Dictionary<FieldInfo, int>();
            foreach (var field in _fields)
            {
                int count = CountOf(field.GetValue(null), 2);
                all += count;
                now[field] = count;
                if (!_first.TryGetValue(field, out int before)) _first[field] = before = count;
                if (count > before) more.Add(new KeyValuePair<FieldInfo, int>(field, count - before));
            }
            grew = string.Join(", ", more.OrderByDescending(one => one.Value).Take(most)
                .Select(one => $"{one.Key.DeclaringType!.Name}.{one.Key.Name} {now[one.Key]} (+{one.Value})").ToArray());
            return all;
        }

        /// <summary>For each list that names something gone, itself or in an object of the mod: "Type.list" and how many entries do.</summary>
        internal Dictionary<string, int> Gone(Func<object, bool> isGone)
        {
            var gone = new Dictionary<string, int>();
            foreach (var field in _fields)
            {
                int count = GoneIn(field.GetValue(null), 2, isGone);
                if (count > 0) gone[field.DeclaringType!.Name + "." + field.Name] = count;
            }
            return gone;
        }

        private sealed class SameObject : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object? a, object? b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object one) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(one);
        }

        /// <summary>For each list the things in it that are gone. Named weakly: this keeps none of them.</summary>
        internal Dictionary<string, List<WeakReference>> Remember(Func<object, bool> isGone)
        {
            var all = new Dictionary<string, List<WeakReference>>();
            foreach (var field in _fields)
            {
                var things = new HashSet<object>(new SameObject());
                EachGone(field.GetValue(null), 2, isGone, things.UnionWith);
                if (things.Count > 0) all[field.DeclaringType!.Name + "." + field.Name] = things.Select(one => new WeakReference(one)).ToList();
            }
            return all;
        }

        /// <summary>For each list how many entries name one of the things that it held then, gone already, and of which kinds these are, "Shot 40, Rogue 2".</summary>
        /// <param name="isBody">what weighs so much that a few of them are too many</param>
        /// <param name="bodies">gets how many entries of each list name such a one</param>
        internal Dictionary<string, KeyValuePair<int, string>> StillThere(Dictionary<string, List<WeakReference>> then, Func<object, bool> isGone, Func<object, bool>? isBody = null, Dictionary<string, int>? bodies = null)
        {
            var still = new Dictionary<string, KeyValuePair<int, string>>();
            foreach (var field in _fields)
            {
                string name = field.DeclaringType!.Name + "." + field.Name;
                if (!then.TryGetValue(name, out var weak)) continue;
                var known = new HashSet<object>(weak.Select(one => one.Target).Where(one => one != null)!, new SameObject());
                int count = 0, heavy = 0;
                var kinds = new Dictionary<string, int>();
                EachGone(field.GetValue(null), 2, isGone, entry =>
                {
                    if (!(entry.FirstOrDefault(known.Contains) is object one)) return;
                    count++;
                    if (isBody != null && entry.Exists(any => known.Contains(any) && isBody(any))) heavy++;
                    kinds.TryGetValue(one.GetType().Name, out int before);
                    kinds[one.GetType().Name] = before + 1;
                });
                if (heavy > 0 && bodies != null) bodies[name] = heavy;
                if (count > 0) still[name] = new KeyValuePair<int, string>(count, string.Join(", ", kinds.OrderByDescending(kind => kind.Value).Take(3).Select(kind => $"{kind.Key} {kind.Value}").ToArray()));
            }
            return still;
        }

        private static int GoneIn(object? held, int deep, Func<object, bool> isGone)
        {
            int count = 0;
            EachGone(held, deep, isGone, _ => count++);
            return count;
        }

        // Tells of each entry that names something gone what that is.
        private static void EachGone(object? held, int deep, Func<object, bool> isGone, Action<List<object>> tell)
        {
            if (deep == 0 || held == null || held is string || held is Delegate || !(held is IEnumerable all)) return;
            try // as in CountOf: the network's thread may write to it
            {
                foreach (object? one in all)
                    if (one is DictionaryEntry pair) Of(pair.Key, pair.Value);
                    else if (one != null && one.GetType() is Type type && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                        Of(type.GetProperty("Key")!.GetValue(one, null), type.GetProperty("Value")!.GetValue(one, null));
                    else Of(null, one);
            }
            catch (Exception) { }

            void Of(object? key, object? value)
            {
                var gone = new List<object>();
                Names(key, isGone, gone);
                Names(value, isGone, gone);
                if (gone.Count > 0) tell(gone);
                else EachGone(value, held is Array ? deep : deep - 1, isGone, tell);
            }
        }

        private static void Names(object? one, Func<object, bool> isGone, List<object> gone)
        {
            if (one == null) return;
            if (isGone(one)) { gone.Add(one); return; }
            var type = one.GetType();
            if (type.IsPrimitive || type.IsEnum || type.Namespace?.StartsWith("WolMultiplayer", StringComparison.Ordinal) != true || one is IEnumerable || one is Delegate) return;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (!field.FieldType.IsValueType && field.GetValue(one) is object inside && isGone(inside)) gone.Add(inside);
        }

        // With the lists in a list. An array has its size for good: only the lists in it count.
        private static int CountOf(object? held, int deep)
        {
            if (held is Delegate handlers) return handlers.GetInvocationList().Length;
            if (deep == 0 || held == null || held is string || !(held is IEnumerable)) return 0;
            int count = held is Array ? 0 : held is ICollection list ? list.Count : (int)(held.GetType().GetProperty("Count")?.GetValue(held, null) ?? 0);
            if (!MayHoldLists(held.GetType())) return count;
            // The network's thread adds to some of the mod's lists meanwhile, under a lock that this does not take: it must not make that thread wait. Then the list's own number has to do.
            int inside = 0;
            try
            {
                foreach (object? inner in held is IDictionary pairs ? pairs.Values : (IEnumerable)held)
                    if (inner != null) inside += CountOf(inner, held is Array ? deep : deep - 1);
            }
            catch (Exception) { return count; }
            return count + inside;
        }

        // Numbers, texts and the like need not be looked at one by one. StickNotes._new, of a struct, was, and the network's thread wrote to it (playthrough-lightning
        // 2026-12-29_20-55-26: "Collection was modified").
        private static bool MayHoldLists(Type type)
        {
            if (_mayHold.TryGetValue(type, out bool may)) return may;
            Type? of = type.IsArray ? type.GetElementType() : null;
            for (Type? t = type; t != null && of == null; t = t.BaseType)
                if (t.IsGenericType) of = t.GetGenericArguments().Last(); // of a dictionary: its values
            return _mayHold[type] = of == null || !of.IsValueType && of != typeof(string);
        }

        private static readonly Dictionary<Type, bool> _mayHold = new Dictionary<Type, bool>();
    }

    /// <summary>
    /// When to look at the lists, and when again at what was gone then. The sweep (GoneThings) leaves what went in the last two of its rounds, so one look measures only how fierce the last minute was:
    /// 246 shots stood in AttackDice._owners as the last fight of playthrough-loop 2026-12-30_14-56-02 went on, and all were let go of right after. A level load empties
    /// most lists and would hide one that never lets go: then the first look is taken anew.
    /// </summary>
    internal sealed class LaterLook
    {
        internal enum Due { Nothing, First, Again }

        internal const float AgainSec = 2.5f * Network.GoneSweep.RoundSec;
        private const float FrameSec = 0.1f; // the sweep goes through one list a frame: a standstill counts as one frame

        internal const float SettledSec = 30f; // of play in a level before the first look: as it begins nothing is gone yet, and a list that keeps in this scene only would pass

        private bool _wanted, _looked;
        private float _here, _ran; // of play in this level, and since the first look

        internal void Want() => _wanted = true;

        /// <summary>Every frame.</summary>
        internal Due Frame(float sec, bool loads, bool stands)
        {
            if (loads)
            {
                _looked = false;
                _here = 0f;
            }
            if (loads || stands) return Due.Nothing;
            sec = Math.Min(sec, FrameSec);
            _here += sec;
            if (!_wanted || _here < SettledSec) return Due.Nothing;
            if (!_looked)
            {
                _looked = true;
                _ran = 0f;
                return Due.First;
            }
            _ran += sec;
            if (_ran < AgainSec) return Due.Nothing;
            _wanted = _looked = false;
            return Due.Again;
        }
    }
}
#endif
