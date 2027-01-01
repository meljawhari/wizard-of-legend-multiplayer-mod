using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>Whom a shot has met in its present flight. Uses no Unity type.</summary>
    internal sealed class MetOnce<TShot, TTarget> where TShot : class where TTarget : class
    {
        private readonly Dictionary<TShot, List<TTarget>> _met = new Dictionary<TShot, List<TTarget>>();

        /// <summary>False: it has met this one before.</summary>
        internal bool First(TShot shot, TTarget target)
        {
            if (!_met.TryGetValue(shot, out var all)) _met[shot] = all = new List<TTarget>();
            foreach (var one in all)
                if (ReferenceEquals(one, target)) return false;
            all.Add(target);
            return true;
        }

        /// <summary>It is thrown anew.</summary>
        internal void Thrown(TShot shot) => _met.Remove(shot);

        internal void Clear() => _met.Clear();

        internal void Forget(System.Predicate<object> isGone)
        {
            foreach (var shot in new List<TShot>(_met.Keys))
                if (isGone(shot!)) _met.Remove(shot);
        }
    }
}
