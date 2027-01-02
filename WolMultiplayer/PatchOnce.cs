using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;

namespace WolMultiplayer
{
    // The patches of a session took nine seconds of work, all in the moment in which somebody joins a friend. Two thirds of it were not needed:
    // - Harmony puts a method together anew for each patch. Several features patch the same one (Player.FixedUpdate: nine times), 2664 times for 1945 methods.
    //   Here the patches of all features are written down first, and then each method is put together once, with all of them.
    // - For each method Harmony has three made: the patched one, a copy of the original and a link between them. The last two are for hooks that other mods set with
    //   MonoMod. Here only the first is made. If another mod does hook such a method, it goes over to Harmony's own way first (GiveWay), with the same result as always.
    // Only methods that the queue of the session's patches is the first to patch are treated so. All others are Harmony's, as before.
    // In the game's own Mono, without the game: 9.2 s before, 3.3 now.
    internal static class PatchOnce
    {
        private static readonly Dictionary<MethodBase, Patcher> _own = new Dictionary<MethodBase, Patcher>();
        private static readonly IDictionary? Detours = AccessTools.Field(typeof(Detour), "_DetourMap")?.GetValue(null) as IDictionary;
        private static readonly IDictionary? Hooks = AccessTools.Field(typeof(ILHook), "_Map")?.GetValue(null) as IDictionary;
        private static readonly Action<MethodBase, ILContext>? Manipulate = FindManipulate();
        private static Action<MethodBase, Action>? _later; // not null: patches are written down only
        private static bool _listens;
        private static readonly Harmony Nobody = new Harmony(PluginInfo.GUID + ".once"); // adds no patch of its own

        /// <summary>False with a version of Harmony that is built in another way: each method is still put together once, but in Harmony's own way.</summary>
        internal static bool Fits => Detours != null && Hooks != null && Manipulate != null;

        /// <summary>What do patches is only written down. later: gets each method the first time, and what puts it together.</summary>
        internal static void While(Action work, Action<MethodBase, Action> later)
        {
            var before = _later;
            _later = later;
            PatchManager.ResolvePatcher += Resolve;
            try { work(); }
            finally
            {
                PatchManager.ResolvePatcher -= Resolve;
                _later = before;
            }
        }

        /// <summary>Of so many methods only the patched one was made.</summary>
        internal static int Light
        {
            get
            {
                int light = 0;
                foreach (var patcher in _own.Values) if (patcher.IsLight) light++;
                return light;
            }
        }

        private static Action<MethodBase, ILContext>? FindManipulate()
        {
            var method = typeof(HarmonyManipulator).GetMethod("Manipulate", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(MethodBase), typeof(ILContext) }, null);
            return method == null ? null : (Action<MethodBase, ILContext>)Delegate.CreateDelegate(typeof(Action<MethodBase, ILContext>), method);
        }

        private static void Resolve(object sender, PatchManager.PatcherResolverEventArgs wanted)
        {
            if (wanted.MethodPatcher?.GetType() != typeof(ManagedMethodPatcher)) return; // a method of the engine, or another mod's way
            var own = new Patcher(wanted.Original);
            _own[wanted.Original] = own;
            wanted.MethodPatcher = own;
        }

        private static bool IsHooked(MethodBase method) => Detours!.Contains(method) || Hooks!.Contains(method);

        private static void Listen()
        {
            if (_listens) return;
            _listens = true;
            Detour.OnDetour += (_, from, __) => GiveWay(from);
            ILHook.OnDetour += (_, from, __) => GiveWay(from);
        }

        // Another mod sets a hook there.
        private static bool GiveWay(MethodBase method)
        {
            if (method != null && _own.TryGetValue(method, out var own)) own.GoOver();
            return true;
        }

        private sealed class Patcher : ManagedMethodPatcher
        {
            private bool _waits, _stock;
            private NativeDetour? _way;
            private MethodInfo? _made;
            private ILContext? _context; // holds what the code of a patch refers to

            internal Patcher(MethodBase original) : base(original) { }

            internal bool IsLight => _way != null;

            public override MethodBase DetourTo(MethodBase replacement)
            {
                if (_later != null)
                {
                    if (!_waits) _later(Original, PutTogether);
                    _waits = true;
                    return null!; // Harmony takes it for "no new method"
                }
                _waits = false;
                if (!_stock && Fits && !IsHooked(Original))
                    try { return MakeOne(); }
                    catch (Exception) { } // a patch that does not fit throws again below, and there Harmony says what was wrong
                _stock = true;
                LetGo();
                return base.DetourTo(replacement);
            }

            private void PutTogether()
            {
                if (!_waits) return; // somebody else patched it meanwhile, and that took all of them in
                var later = _later;
                _later = null;
                try { Nobody.CreateProcessor(Original).Patch(); } // without a new patch: what is written down
                finally { _later = later; }
            }

            private MethodBase MakeOne()
            {
                ILContext context;
                MethodInfo made;
                using (var copy = CopyOriginal())
                {
                    context = new ILContext(copy.Definition) { ReferenceBag = RuntimeILReferenceBag.Instance };
                    context.Invoke(il => Manipulate!(Original, il));
                    made = copy.Generate();
                }
                if (context.IsReadOnly) context.Dispose();
                else context.MakeReadOnly();
                DetourHelper.Pin(made);
                var start = DetourHelper.GetNativeStart(made); // compiles it: what does not work throws before the old one goes
                LetGo();
                _made = made;
                _context = context;
                Listen();
                _way = new NativeDetour(Original, start, new NativeDetourConfig { SkipILCopy = true });
                return made;
            }

            private void LetGo()
            {
                _way?.Dispose();
                _way = null;
                _context?.Dispose();
                _context = null;
                if (_made != null) DetourHelper.Unpin(_made);
                _made = null;
            }

            internal void GoOver()
            {
                if (_stock || _way == null) return;
                _stock = true;
                LetGo();
                base.DetourTo(null!);
            }
        }
    }
}
