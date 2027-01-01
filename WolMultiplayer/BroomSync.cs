using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // The brooms that sweep the own room, one of them, and the tutorial's, nine, roll which way, how fast and how long each time that they set off. The host says
    // when one sets off, from where and with which dice; a guest's broom waits for that. Nobody can use or touch them.
    // Which way: the game draws one of those of sixteen in which nothing stands, and looks for that on its own screen. With one way more or less free there, the same dice gave another
    // way: the guest's broom swept north and the host's south, up to 7 units apart, until it set off again (held-casts 2026-12-31_02-00-25, 128 s: one time of 38). So the host says the way.
    // Whoever has just joined hears of it before its game has made the notes that a broom hums. Setting off then failed in the
    // middle (layout-versus-4, 2026-12-27_16-57-15), so the news waits for them.
    [ModFeature]
    internal static class BroomSync
    {
        private const string IdleName = "Idle", RoamName = "Roam";

        private static readonly Dictionary<int, BroomNpc> _brooms = new Dictionary<int, BroomNpc>();
        private const int MostWaiting = 32;
        private static BroomRoam? _told; // guest: the roam that starts now
        private static readonly FieldInfo WayOf = AccessTools.Field(AccessTools.Inner(typeof(BroomNpc), "BroomRoamState"), "moveVector");
        private static int _seed;

        private const string Notes = "MusicNoteEmitter";
        private const float WaitSec = 2.5f; // the host's broom is soon elsewhere
        private static readonly EarlyNews<BroomRoam> _waiting = new EarlyNews<BroomRoam>(WaitSec, MostWaiting);

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.BroomRoam, (from, data) => Hear(BroomRoamWire.Read(data)));
            Pump.Add(653, "brooms", Tick);
        }

        private static void OnSessionEnd() => _waiting.Clear();

        internal static void Hear(BroomRoam roam)
        {
            _waiting.Drop(before => before.Broom == roam.Broom);
            _waiting.Add(roam, Time.unscaledTime);
        }

        private static void Tick()
        {
            if (_waiting.Count == 0) return;
            if (PoolManager.pools.ContainsKey(Notes) || PoolManager.pools.ContainsKey(Notes + "Pool")) // as the game looks for it
                _waiting.Show(Time.unscaledTime, Show);
            else _waiting.Show(Time.unscaledTime, roam => false);
        }

#if DEBUG
        /// <summary>How many roams this screen has shown, and any broom of this room.</summary>
        internal static int Shown { get; private set; }

        internal static bool AnyBroom(out int broom, out Vector2 at)
        {
            foreach (var pair in _brooms)
            {
                broom = pair.Key;
                if (!IsThere(broom)) continue;
                at = pair.Value.transform.position;
                return true;
            }
            broom = 0;
            at = Vector2.zero;
            return false;
        }
#endif

        private static bool IsThere(int broom) => _brooms.TryGetValue(broom, out var it) && it != null && it.fsm != null;

        private static void OnSceneLoaded(string scene) => _brooms.Clear(); // before their Start

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(BroomSync), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(BroomNpc), "Start"), postfix: Own(nameof(Stands)));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(BroomNpc), "BroomIdleState"), "Update"), prefix: Own(nameof(MayLeave)));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(BroomNpc), "BroomRoamState"), "OnEnter"),
                prefix: Own(nameof(SetsOff)), finalizer: Own(nameof(SetOff)));
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Stands(BroomNpc __instance)
        {
            var at = __instance.transform.position;
            _brooms[PlaceSeed.Of("broom", at.x, at.y)] = __instance;
        }

        private static bool MayLeave() => !IsGuest;

        private sealed class Setting
        {
            public Random.State Dice;
            public BroomRoam Roam;
        }

        private static void SetsOff(State<BroomNpc> __instance, out object? __state)
        {
            __state = null;
            if (_told == null && (!NetManager.SessionActive || !NetManager.IsHost)) return;
            Vector2 at = __instance.parent.transform.position;
            var roam = _told ?? new BroomRoam { X = at.x, Y = at.y, Seed = ++_seed * 7919 + Time.frameCount };
            __state = new Setting { Dice = Random.state, Roam = roam };
            Random.InitState(roam.Seed);
            if (_told == null || __instance.parent.sweepDirOverride != Vector2.zero) return;
            __instance.parent.sweepDirOverride = new Vector2(roam.WayX, roam.WayY);
            Random.Range(0, 2); // the draw of the way, which the game leaves out if it is given: how fast and how long are the next two
        }

        private static void SetOff(State<BroomNpc> __instance, object? __state)
        {
            if (!(__state is Setting set)) return;
            Random.state = set.Dice;
            if (_told != null) return;
            var way = (Vector2)WayOf.GetValue(__instance);
            if (way == Vector2.zero) return; // nowhere to go: it stands on, on every screen
            foreach (var pair in _brooms)
            {
                if (!ReferenceEquals(pair.Value, __instance.parent)) continue;
                set.Roam.Broom = pair.Key;
                set.Roam.WayX = way.x;
                set.Roam.WayY = way.y;
                NetManager.SendMsg(MsgType.BroomRoam, BroomRoamWire.Write(set.Roam));
            }
        }

        private static bool Show(BroomRoam roam)
        {
            if (!IsThere(roam.Broom)) return false;
            var broom = _brooms[roam.Broom];
            broom.fsm.ChangeState(IdleName, false);
            broom.transform.position = new Vector3(roam.X, roam.Y, broom.transform.position.z);
            var body = broom.GetComponent<Rigidbody2D>();
            if (body != null) body.position = new Vector2(roam.X, roam.Y);
            _told = roam;
            var itsOwn = broom.sweepDirOverride;
            try { broom.fsm.ChangeState(RoamName, false); }
            finally
            {
                _told = null;
                broom.sweepDirOverride = itsOwn;
            }
#if DEBUG
            Shown++;
#endif
            return true;
        }
    }
}
