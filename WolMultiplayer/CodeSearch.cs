using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// Finds the methods of the game that call something. Harmony takes a method apart for that, with all that it names: about 0.1 s for a twentieth of the wizards'
    /// code, and hardly any of it calls what is looked for. So the bytes are read first, and only what calls it is taken apart. The only place that may ask
    /// Harmony for the code of whole classes (CodeSearchTests).
    /// </summary>
    internal sealed class CodeSearch
    {
        private readonly Func<MethodBase, bool> _wanted;
        private readonly Dictionary<Module, Dictionary<int, bool>> _known = new Dictionary<Module, Dictionary<int, bool>>();
        private readonly List<int> _called = new List<int>();

        // For the log and the harness: methods looked at, and those of them that were taken apart.
        internal int Looked { get; private set; }
        internal int Opened { get; private set; }
        /// <summary>Taken apart because its bytes or a name in them could not be read.</summary>
        internal int Unread { get; private set; }

        internal CodeSearch(Func<MethodBase, bool> wanted) { _wanted = wanted; }

        /// <summary>Whether it calls something that is wanted. Nothing is taken apart. True also if its bytes could not be read.</summary>
        internal bool Calls(MethodInfo method)
        {
            var code = method.GetMethodBody()?.GetILAsByteArray();
            return code != null && MayCall(method, code);
        }

        /// <summary>Its instructions, or null if it calls nothing that is wanted.</summary>
        internal List<CodeInstruction>? Open(MethodInfo method)
        {
            var code = method.GetMethodBody()?.GetILAsByteArray();
            if (code == null) return null; // a delegate's methods have none of their own
            Looked++;
            if (!MayCall(method, code)) return null;
            Opened++;
            return PatchProcessor.GetOriginalInstructions(method);
        }

#if DEBUG
        private const int MostOpened = 60; // 40 of 1473 and 10 of 635 call what is looked for (2026-12-31_20-49-58)

        /// <summary>Whoever takes apart much more than it finds is slow again: the line fails the run, like a patch that did not apply.</summary>
        internal static void Judge()
        {
            foreach (var one in new[] { new KeyValuePair<string, CodeSearch>("WallReach", WallReach.Search), new KeyValuePair<string, CodeSearch>("PoolUses", PoolUses.Search) })
            {
                var search = one.Value;
                string how = $"{search.Opened} of {search.Looked} methods taken apart, {search.Unread} of them because they could not be read";
                if (search.Opened > 0 && search.Opened <= MostOpened) Plugin.Log.LogInfo($"[Patch] {one.Key} searched: {how}");
                else Plugin.Log.LogError($"[Patch] Deferred patch FAILED: CodeSearch: {one.Key}: {how}; expected 1 to {MostOpened}");
            }
        }
#endif

        private bool MayCall(MethodInfo method, byte[] code)
        {
            if (!_known.TryGetValue(method.Module, out var known)) _known[method.Module] = known = new Dictionary<int, bool>();
            _called.Clear();
            bool all = CodeTokens.Read(code, _called);
            foreach (int token in _called)
            {
                if (!known.TryGetValue(token, out bool wanted))
                {
                    try { wanted = _wanted(method.Module.ResolveMethod(token, Of(method.DeclaringType), method.IsGenericMethod ? method.GetGenericArguments() : null)); }
                    catch (Exception) { all = false; continue; } // then Harmony looks
                    known[token] = wanted;
                }
                if (wanted) return true;
            }
            if (!all) Unread++;
            return !all;
        }

        private static Type[]? Of(Type? type) => type != null && type.IsGenericType ? type.GetGenericArguments() : null;
    }
}
