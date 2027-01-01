using System;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer
{
    /// <summary>
    /// For what is looked for in the scene as somebody joins: one look for all features (OneLook). PatchCheck (Searching.cs) names a feature that
    /// tells a joiner something and searches by itself. Only scripts of the game, and only those that are switched on, as with FindObjectsOfType.
    /// </summary>
    internal static class SceneLook
    {
        private static readonly OneLook _look = new OneLook(Everything);

        private static object[] Everything()
        {
            Count();
            return Object.FindObjectsOfType<MonoBehaviour>();
        }

        internal static void Together(Action act)
        {
#if DEBUG
            int before = _searches;
            _look.Together(act);
            StatMostSearches = Math.Max(StatMostSearches, _searches - before);
#else
            _look.Together(act);
#endif
        }

        internal static T[] All<T>() where T : MonoBehaviour
        {
            if (_look.Shared) return _look.All<T>();
            Count();
            return Object.FindObjectsOfType<T>();
        }

        internal static T? One<T>() where T : MonoBehaviour
        {
            var all = All<T>();
            return all.Length > 0 ? all[0] : null;
        }

        /// <summary>For the log.</summary>
        internal static string Cost => $"{_look.Looks} look(s) of {_look.LookMs:0.0} ms at {_look.Things} things";
#if DEBUG
        private static int _searches;

        /// <summary>For the test: how often the scene was gone through within one Together, at most since the test set it to 0.</summary>
        internal static int StatMostSearches;
#endif

        [System.Diagnostics.Conditional("DEBUG")]
        private static void Count()
        {
#if DEBUG
            _searches++;
#endif
        }
    }
}
