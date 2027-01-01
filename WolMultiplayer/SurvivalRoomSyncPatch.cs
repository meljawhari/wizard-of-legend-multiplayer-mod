using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Survival rooms gate their doors on EnemyFactory.AllEnemiesCleared(). On a guest the
    // factories are suppressed (the host owns their enemies), so that check would never pass and
    // the doors would stay locked for good.
    //
    // So "are all spawners cleared?" is the host's decision. The host relays each cleared wave and
    // the guest feeds that answer into its own SurvivalRoom.Update, which then runs the game's
    // real Disable()/EnableNextRooms() logic itself.
    //
    // One SurvivalRoom component is one wave. Its order only counts within its own room and a
    // floor can have several such rooms, so waves are named by a key: their index in SpawnData, or
    // below zero, made of room and order, for those that come with a room (there can be several)
    // or that an exit room creates.
    //
    // A floor has no exit portal until its guardian is beaten. The guardian's wave, and with it the
    // gates, the chest and the portal, only comes into being when somebody presses Interact in the
    // circle of the exit room. Only the host sees that press, so it tells the guests to set off
    // their circle too, with a key of its own in the same message.
    //
    // A room that locks pulls the other wizards to the one who set it off. Who that is and where
    // it stood is the host's answer (SurvivalPull); guests pull nobody by themselves.
    //
    // Only the host sets a room off, and only the host starts it over when everybody in it has died.
    // A guest keeps the host's word for each room and makes its own rooms follow. Somebody who joins is
    // told of every room that was set off: their screen catches up through the cleared waves, without
    // sound, which closes the gates of a running fight and makes the chest and the exit of a won one.
    [ModFeature]
    internal static class SurvivalRoomSync
    {
        private const int WavesPerRoom = 100;
        private const float RetrySec = 0.25f; // a room is not there yet

        private static readonly Dictionary<int, int> _keys = new Dictionary<int, int>(); // by instance id
        // Host: waves already relayed (each is sent once).
        private static readonly HashSet<int> _hostRelayed = new HashSet<int>();
        // Guest: waves the host reported cleared. May be filled before the floor is generated, so
        // only the host's order to load the next one empties it.
        private static readonly HashSet<int> _clientCleared = new HashSet<int>();
        // Guest, kept as long: rooms the host set off, and those of them set off before this guest saw the floor.
        private static readonly HashSet<int> _clientStarted = new HashSet<int>();
        private static readonly HashSet<int> _clientEarly = new HashSet<int>();
        private static bool _guardianCalled, _guardianEarly;

        /// <summary>Guest: the host's exit portal was there when this guest joined (ExitsAtRest).</summary>
        internal static bool HostsExitStands { get; private set; }
        private static bool _follow; // guest: a room may not be as the host has it
        private static float _nextLook;

        private static readonly MethodInfo ActivateRoom = AccessTools.Method(typeof(SurvivalRoom), "Activate");
        private static readonly MethodInfo UpdateRoom = AccessTools.Method(typeof(SurvivalRoom), "Update");
        private static readonly MethodInfo ResetRooms = AccessTools.Method(typeof(SurvivalRoom), "ResetSurvivalRooms");
        private static readonly AccessTools.FieldRef<SurvivalRoom, SurvivalRoom[]> Waves =
            AccessTools.FieldRefAccess<SurvivalRoom, SurvivalRoom[]>("survivalRooms");
        private static readonly AccessTools.FieldRef<SurvivalRoom, EnemyFactory[]> Spawners =
            AccessTools.FieldRefAccess<SurvivalRoom, EnemyFactory[]>("enemyFactories");
        private static readonly AccessTools.FieldRef<SurvivalRoom, Player> Trigger =
            AccessTools.FieldRefAccess<SurvivalRoom, Player>("targetPlayer");

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        public static void Reset()
        {
            _keys.Clear();
            _hostRelayed.Clear();
            _follow = true;
        }

        internal static readonly FieldInfo PulledTo = AccessTools.Field(typeof(Player), "reqTeleLocation");
        private static bool _locking; // inside SurvivalRoom.Activate
        private static int _pulling; // guest: inside the pull that the host told, the same number as FlightOf
        /// <summary>The flight of this wizard that begins now, as CameDown counts: 0, or 1 and the number of the room's pull, which on the host is counted right after its beginning.</summary>
        internal static int FlightOf(int slot) => _locking ? 1 + (byte)(_pulls[slot] + 1) : _pulling;
        // They last as long as the connection, not only for a floor: both sides count from 0.
        private static readonly byte[] _pulls = new byte[NetManager.MaxSlots]; // host
        private static readonly PullsMet _ownPulls = new PullsMet(); // guest

        /// <summary>Host: the number of the last pull of this wizard, 0 = none yet.</summary>
        internal static byte PullsOf(int slot) => _pulls[slot];

        /// <summary>Guest: the last pull that the own wizard has behind it.</summary>
        internal static byte PullsBehind() => _ownPulls.Behind;

        // Before the wizard reads its buttons: in the frame in which it lands they still do nothing.
        private static void BeforeOwnUpdate(Player __instance)
        {
            if (IsGuest && __instance.playerID == NetManager.OwnSlot)
                _ownPulls.Look(PlayerStateSync.IsFlyingBack(NetManager.OwnSlot));
        }

        private static void OnPeerLeft(int slot) => _pulls[slot] = 0;

        private static void OnSessionEnd()
        {
            System.Array.Clear(_pulls, 0, _pulls.Length);
            _pulling = 0;
            _ownPulls.Clear();
        }

#if DEBUG
        // Host: as a room does it.
        internal static void PullForTest(Player wizard)
        {
            _locking = true;
            try { wizard.RequestTeleportMoveToLocation(wizard.transform.position, false); }
            finally { _locking = false; }
        }
#endif
        private static bool _resetting; // guest: by the host's word

        internal static void GuestLeaveFloor()
        {
            _clientCleared.Clear();
            _clientStarted.Clear();
            _clientEarly.Clear();
            _guardianCalled = _guardianEarly = HostsExitStands = false;
        }

        internal static void Bind(SurvivalRoom room, int key) => _keys[room.GetInstanceID()] = key;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.SurvivalPull, OnPull);
            Pump.Add(659, "survival rooms", () => GuestTick());
        }

        private static void Patch(Harmony h)
        {
            h.Patch(ActivateRoom,
                prefix: new HarmonyMethod(typeof(SurvivalRoomSync), "LockPrefix"),
                postfix: new HarmonyMethod(typeof(SurvivalRoomSync), "LockPostfix"),
                finalizer: new HarmonyMethod(typeof(SurvivalRoomSync), "LockFinalizer"));
            h.Patch(AccessTools.Method(typeof(SurvivalRoom), "OnTriggerEnter2D"),
                prefix: new HarmonyMethod(typeof(SurvivalRoomSync), "EnterPrefix"));
            h.Patch(ResetRooms,
                prefix: new HarmonyMethod(typeof(SurvivalRoomSync), "ResetPrefix"),
                postfix: new HarmonyMethod(typeof(SurvivalRoomSync), "ResetPostfix"));
            h.Patch(AccessTools.Method(typeof(Player), "RequestTeleportMoveToLocation"),
                prefix: new HarmonyMethod(typeof(SurvivalRoomSync), "PullPrefix"),
                postfix: new HarmonyMethod(typeof(SurvivalRoomSync), "PullPostfix"));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "Update"),
                prefix: new HarmonyMethod(typeof(SurvivalRoomSync), nameof(BeforeOwnUpdate)));
            h.Patch(AccessTools.Method(typeof(MiniBossActivationCircle), "Activate"),
                postfix: new HarmonyMethod(typeof(SurvivalRoomSync), "CircleActivatePostfix"));
            h.Patch(AccessTools.Method(typeof(MiniBossActivationCircle), "Update"),
                postfix: new HarmonyMethod(typeof(SurvivalRoomSync), "CircleUpdatePostfix"));
        }

        private static void LockPrefix(SurvivalRoom __instance, out bool __state)
        {
            _locking = true;
            __state = !__instance.triggered;
        }

        private static void LockPostfix(SurvivalRoom __instance, bool __state)
        {
            if (__state && __instance.order == 0) Tell(SurvivalNews.Started, KeyOf(__instance));
        }

        private static void LockFinalizer() => _locking = false;

        private static bool EnterPrefix() => !IsGuest;

        private static bool ResetPrefix() => _resetting || !IsGuest;

        private static void ResetPostfix(SurvivalRoom __instance)
        {
            if (IsGuest) return;
            foreach (var wave in Waves(__instance))
            {
                int key = KeyOf(wave);
                _hostRelayed.Remove(key);
                Tell(SurvivalNews.Reset, key);
            }
        }

        // Host.
        private static void Tell(SurvivalNews news, int key)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            NetManager.SendMsg(MsgType.SurvivalCleared, Message(news, key));
            Plugin.Log.LogInfo($"[SurvivalSync] host relayed {news}, wave {key}");
        }

        private static byte[] Message(SurvivalNews news, int key) =>
            System.BitConverter.GetBytes(SurvivalWire.Pack(news, key));

        private static bool PullPrefix() => !_locking || !NetManager.IsConnected || NetManager.IsHost;

        private static void PullPostfix(Player __instance)
        {
            if (!_locking || !NetManager.IsConnected || !NetManager.IsHost) return;
            if (__instance.fsm == null || __instance.fsm.currentStateName != "TeleToLoc") return; // a dead one stays
            var to = (Vector2)PulledTo.GetValue(__instance);
            int slot = __instance.playerID;
            if (slot == NetManager.OwnSlot || NetManager.IsSlotConnected(slot)) _pulls[slot]++; // nobody else would hear of it
            NetManager.SendMsg(MsgType.SurvivalPull, new RoomPull { Slot = (byte)slot, X = to.x, Y = to.y, Number = _pulls[slot], Faces = (byte)__instance.facingDirection,
                Blow = WizardHitSync.LastBlow(slot), FromX = __instance.transform.position.x, FromY = __instance.transform.position.y }.Write());
            Plugin.Log.LogInfo($"[SurvivalSync] slot {__instance.playerID} pulled to {to}");
        }

        internal static void OnPull(int sender, byte[] data)
        {
            var pull = RoomPull.Read(data, NetManager.MaxSlots);
            if (pull.Slot == NetManager.OwnSlot) _ownPulls.Hear(pull.Number); // also when it cannot fly: then that pull is behind it
            Player? wizard = LoadingScreen.loading ? null : GameController.playerScripts[pull.Slot];
            // The host has looked whether there is room for it.
            if (wizard == null) return;
            // A blow is told at once and overtakes this message. The host's wizard was struck out of its flight in the frame in which that began, and lay there in sight. Here it
            // lay first and flew then, out of sight for a quarter of a second (soak-coop-3p 2026-12-30_16-33-58, 797.8 s, both guests). Only the sound of the flight is left.
            if (WizardHitSync.PulledAfter(pull.Slot, pull.Blow))
            {
                SoundManager.PlayAudioWithDistance("FallRecover", new Vector2(pull.FromX, pull.FromY), null, 24f, -1f, 1f, false);
                Plugin.Log.LogInfo($"[SurvivalSync] slot {pull.Slot} was struck on the host right after this pull: it stays where it lies");
                return;
            }
            // It stood in the doorway, and the game may have noticed the pit there in this very frame: the fall would begin in
            // the next one, in the middle of the flight. The host's wizard flew.
            if (wizard.fsm != null && wizard.fsm.queuedState == "Fall") wizard.fsm.QueueChangeState(string.Empty, false);
            // Its run had turned it once more here, and it flew with its side to us, on the host with its face (playthrough-fire 2026-12-28_15-03-34, 688.6 s, both guests).
            wizard.facingDirection = (FacingDirection)pull.Faces;
            BeginPlaces.GoThere(wizard, new Vector2(pull.FromX, pull.FromY), "pull");
            _pulling = 1 + pull.Number;
            try { wizard.RequestTeleportMoveToLocation(new Vector2(pull.X, pull.Y), false); }
            finally { _pulling = 0; }
        }

        private static void CircleActivatePostfix()
        {
            if (!NetManager.IsConnected) return;
            Tell(SurvivalNews.GuardianCalled, 0);
            Plugin.Log.LogInfo("[SurvivalSync] guardian of the exit room called");
        }

        // Guest: the call can arrive before the floor is ready, so it is looked up, not acted on
        // when it comes in.
        private static void CircleUpdatePostfix(MiniBossActivationCircle __instance)
        {
            if (!IsGuest || !_guardianCalled || Called(__instance)) return;
            if (LoadingScreen.loading || SpawnSync.ClientGenActive || NetManager.PendingSceneName != null) return;
            var activate = AccessTools.Method(typeof(MiniBossActivationCircle), "Activate");
            if (!_guardianEarly)
            {
                activate.Invoke(__instance, null);
                return;
            }
            // Before this guest came: the circle has long gone out.
            PropSync.Quietly(() => activate.Invoke(__instance, null));
            var picture = __instance.GetComponent<Animator>();
            if (picture != null) ExitsAtRest.Finish(picture);
            foreach (var sparks in __instance.GetComponentsInChildren<ParticleSystem>()) sparks.Clear();
            // The altar behind it broke then. Its break takes two seconds by the game's clock, with slams, sparks and rocks, and ends with it out of sight; put out of sight, it does not go on.
            var altar = MiniBossAltar.currentMiniBossAltar;
            if (altar != null) altar.gameObject.SetActive(false);
        }

        private static bool GuardianIsCalled()
        {
            var circle = MiniBossActivationCircle.currentMiniBossActivationCircle;
            return circle != null && Called(circle);
        }

        internal static bool Called(MiniBossActivationCircle circle) =>
            (bool)AccessTools.Field(typeof(MiniBossActivationCircle), "miniBossActivated").GetValue(circle);

        private static int KeyOf(SurvivalRoom room) =>
            _keys.TryGetValue(room.GetInstanceID(), out int key) ? key : ~(PlaceOf(room) * WavesPerRoom + room.order);

        // The guest builds the host's rooms in the host's order. 0 = not on a generated floor.
        private static int PlaceOf(SurvivalRoom room)
        {
            var rooms = Level.GridRoomTupleList;
            for (int i = 0; i < rooms.Count; i++)
                if (rooms[i].Second != null && room.transform.IsChildOf(rooms[i].Second.transform)) return i + 1;
            return 0;
        }

        // Any SurvivalCleared message.
        public static void ClientMarkCleared(int packed)
        {
            int key = SurvivalWire.KeyOf(packed);
            var news = SurvivalWire.NewsOf(packed);
            switch (news)
            {
                case SurvivalNews.Cleared:
                    _clientCleared.Add(key);
                    break;
                case SurvivalNews.Started:
                    _clientStarted.Add(key);
                    if (!FloorLootSync.GuestFloorReady) _clientEarly.Add(key);
                    break;
                case SurvivalNews.Reset:
                    _clientCleared.Remove(key);
                    _clientStarted.Remove(key);
                    _clientEarly.Remove(key);
                    break;
                case SurvivalNews.GuardianCalled:
                    _guardianCalled = true;
                    _guardianEarly = !FloorLootSync.GuestFloorReady;
                    break;
                case SurvivalNews.ExitStands:
                    HostsExitStands = true;
                    break;
            }
            _follow = true;
            _nextLook = 0f;
            Plugin.Log.LogInfo($"[SurvivalSync] host says {news}, wave {key}");
        }

        // Host: the rooms remember it themselves, also what happened before anyone joined.
        internal static void SendClearedTo(int slot)
        {
            void Send(SurvivalNews news, int key) =>
                NetManager.SendToSlot(slot, MsgType.SurvivalCleared, Message(news, key));

            if (ExitsAtRest.Stands) Send(SurvivalNews.ExitStands, 0);
            if (GuardianIsCalled()) Send(SurvivalNews.GuardianCalled, 0);
            foreach (var room in SceneLook.All<SurvivalRoom>())
            {
                if (room.order == 0 && room.triggered) Send(SurvivalNews.Started, KeyOf(room));
                if (room.roomCleared) Send(SurvivalNews.Cleared, KeyOf(room));
            }
        }

        // ---- guest: the own rooms follow the host's ----

        private static void GuestTick()
        {
            if (!_follow || !IsGuest || !FloorLootSync.GuestFloorReady || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + RetrySec;
            int found = 0;
            foreach (var room in UnityEngine.Object.FindObjectsOfType<SurvivalRoom>())
            {
                if (room.order != 0) continue;
                int key = KeyOf(room);
                bool started = _clientStarted.Contains(key);
                if (!room.triggered && !IsReady(room)) continue;
                if (started) found++;
                if (started && !room.triggered) SetOff(room, _clientEarly.Contains(key));
                else if (!started && Running(room) != null) StartOver(room);
            }
            _follow = found < _clientStarted.Count;
        }

        // The Start of all its waves has run.
        private static bool IsReady(SurvivalRoom room) =>
            Waves(room) != null && System.Array.TrueForAll(Waves(room), wave => Spawners(wave) != null);

        private static SurvivalRoom? Running(SurvivalRoom room) =>
            Waves(room) == null ? null : System.Array.Find(Waves(room), wave => wave.triggered && !wave.roomCleared);

        private static void SetOff(SurvivalRoom room, bool quiet)
        {
            // The game pulls the others to this wizard; here nobody is pulled, but it reads the place.
            var wizards = GameController.activePlayers;
            if (wizards.Length > 0) Trigger(room) = wizards[0];
            if (quiet) PropSync.Quietly(() => CatchUp(room));
            else ActivateRoom.Invoke(room, new object?[] { null, null });
            Plugin.Log.LogInfo($"[SurvivalSync] room of wave {KeyOf(room)} locked{(quiet ? $", quietly; {(Running(room) != null ? "the fight goes on" : "already won")}" : "")}");
        }

        // The game goes through one wave per frame, with the sounds and effects of the last one.
        private static void CatchUp(SurvivalRoom room)
        {
            ActivateRoom.Invoke(room, new object?[] { null, null });
            for (var wave = Running(room); wave != null && _clientCleared.Contains(KeyOf(wave)); wave = Running(room))
            {
                UpdateRoom.Invoke(wave, null);
                wave.StopAllCoroutines(); // the victory sound, which comes a moment later
            }
        }

        private static void StartOver(SurvivalRoom room)
        {
            _resetting = true;
            try { ResetRooms.Invoke(room, null); }
            finally { _resetting = false; }
            Plugin.Log.LogInfo($"[SurvivalSync] room of wave {KeyOf(room)} starts over");
        }

#if DEBUG
        // Waves that have a key in common, so that clearing one would clear the others: none.
        internal static string DebugSharedKeys()
        {
            var seen = new HashSet<int>();
            var shared = new List<string>();
            foreach (var room in UnityEngine.Object.FindObjectsOfType<SurvivalRoom>())
                if (!seen.Add(KeyOf(room))) shared.Add($"{KeyOf(room)}: order {room.order} at {room.transform.position}");
            return string.Join("; ", shared.ToArray());
        }

        // The waves whose room counts as cleared on this side, as "order@x,y", for comparing host
        // and guest. Read from the rooms, so an answer that reached no room, or the wrong one, shows.
        internal static string DebugCleared()
        {
            var waves = new List<string>();
            foreach (var room in UnityEngine.Object.FindObjectsOfType<SurvivalRoom>())
            {
                if (!room.roomCleared) continue;
                Vector3 at = room.transform.position;
                waves.Add($"{room.order}@{Mathf.RoundToInt(at.x)},{Mathf.RoundToInt(at.y)}");
            }
            if (GuardianIsCalled()) waves.Add("guardian");
            waves.Sort(string.CompareOrdinal);
            return string.Join(" ", waves.ToArray());
        }
#endif

        // Postfix on SurvivalRoom.CheckSpawners:
        //  - Host: when a wave genuinely clears, relay it once.
        //  - Guest: override the result with the host's authoritative answer.
        internal static void CheckSpawnersPostfix(SurvivalRoom __instance, ref bool __result)
        {
            if (!NetManager.IsConnected) return;

            int key = KeyOf(__instance);
            if (NetManager.IsHost)
            {
                if (__result && _hostRelayed.Add(key)) Tell(SurvivalNews.Cleared, key);
            }
            else
            {
                __result = _clientCleared.Contains(key);
            }
        }
    }
}
