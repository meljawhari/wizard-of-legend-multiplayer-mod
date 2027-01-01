using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Traps that are switched on and off as a group (HazardRoom): by invisible switches on the floor
    // of four rooms, and by the fight of a survival room. Every use of a switch turns the group over, so a
    // screen that missed one, or a player who joins later, would have it the wrong way round for good.
    // So only the host switches. It sends the list of the groups that are on whenever one changes and to
    // everybody who joins (MsgType.HazardRooms); a guest makes its own groups match one list after the other, each in
    // a picture of its own: what went on and off again at once has had its spikes out (TrapNews).
    [ModFeature]
    internal static class HazardRoomSync
    {
        private const float RetrySec = 0.25f; // a group is not there yet

        private static readonly AccessTools.FieldRef<HazardRoom, bool> IsOn =
            AccessTools.FieldRefAccess<HazardRoom, bool>("isActivated");
        private static readonly AccessTools.FieldRef<HazardRoom, bool> IsShut =
            AccessTools.FieldRefAccess<HazardRoom, bool>("shutdown");
        private static readonly AccessTools.FieldRef<HazardRoom, Dictionary<Hazard.ActivationType, List<Hazard>>> Hazards =
            AccessTools.FieldRefAccess<HazardRoom, Dictionary<Hazard.ActivationType, List<Hazard>>>("hazardDict");

        // A timed trap that is switched on waits until its clock (TrapClockSync) begins a round, and looks at it in each step of the physics.
        private static readonly AccessTools.FieldRef<Hazard, Hazard.ActivationState> RoundAt =
            AccessTools.FieldRefAccess<Hazard, Hazard.ActivationState>("currentState");
        private static readonly AccessTools.FieldRef<Hazard, bool> HasBegun = AccessTools.FieldRefAccess<Hazard, bool>("stateCleared");
        private static readonly AccessTools.FieldRef<Hazard, bool> ShowsNext = AccessTools.FieldRefAccess<Hazard, bool>("queueStateChange");
        private static readonly AccessTools.FieldRef<Hazard, bool> IsPrimary = AccessTools.FieldRefAccess<Hazard, bool>("isGlobalAltPrimary");

        // host: each with the step of the physics in which it was so
        private static readonly Queue<KeyValuePair<float, List<TrapGroup>>> _toSend = new Queue<KeyValuePair<float, List<TrapGroup>>>();

        // guest
        private static readonly TrapNews _news = new TrapNews();
        private static readonly List<HazardRoom> _shown = new List<HazardRoom>(); // switched on here
        private static bool _switching;
        private static bool _quiet; // it happened before this guest saw the floor
        private static float _nextLook;

#if DEBUG
        internal static int StatLoud, StatQuiet; // switched on this floor
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.HazardRooms, (from, data) =>
            {
                _news.Hear(HazardRoomWire.Read(data));
                _nextLook = 0f;
                _quiet |= !FloorLootSync.GuestFloorReady;
            });
            WorldReplay.Served += (connId, slot) =>
                NetManager.SendToSlot(slot, MsgType.HazardRooms, HazardRoomWire.Write(SwitchedOn()));
            Pump.Add(658, "trap groups", () => Tick());
        }

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(HazardRoom), "HazardTriggered"),
                prefix: new HarmonyMethod(typeof(HazardRoomSync), nameof(SwitchPrefix)),
                postfix: new HarmonyMethod(typeof(HazardRoomSync), nameof(SwitchPostfix)));

        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (SceneManager.GetActiveScene().name == scene) NewFloor();
        }

        // The rooms are thrown away and built anew: a guest looked for what broke in the first ones (chest-sync 2026-12-30_20-19-09).
        private static void OnLayoutAgain() => NewFloor();

        private static void NewFloor()
        {
            _shown.Clear();
#if DEBUG
            StatLoud = StatQuiet = 0;
#endif
            _toSend.Clear();
            if (IsGuest) _news.Reopen();
            _quiet = true;
            if (Hosting) NetManager.SendMsg(MsgType.HazardRooms, HazardRoomWire.Write(new List<TrapGroup>()));
        }

        private static void OnSessionEnd()
        {
            _news.Clear();
            _shown.Clear();
            _toSend.Clear();
        }

        private static bool SwitchPrefix() => _switching || !IsGuest;

        private static void SwitchPostfix()
        {
            if (Hosting) _toSend.Enqueue(new KeyValuePair<float, List<TrapGroup>>(Time.fixedTime, SwitchedOn()));
        }

        private static void Tick()
        {
            if (Hosting)
            {
                // After the next step of the physics the traps have looked at their clock.
                while (_toSend.Count > 0 && Time.fixedTime > _toSend.Peek().Key)
                {
                    var on = _toSend.Dequeue().Value;
                    for (int i = 0; i < on.Count; i++) on[i] = WithRounds(on[i]);
                    NetManager.SendMsg(MsgType.HazardRooms, HazardRoomWire.Write(on));
                    ThrottledLog.Info("trap-groups", $"[Traps] {on.Count} trap groups are on.");
                }
            }
            else if (IsGuest && FloorLootSync.GuestFloorReady && (_news.IsOpen || _news.HasMore) && Time.unscaledTime >= _nextLook)
            {
                _news.Next(_quiet);
                bool complete = Show();
                if (complete) _news.Done();
                // A group that is not there yet is waited for, unless more has happened since.
                if (!complete && !_news.HasMore) _nextLook = Time.unscaledTime + RetrySec;
            }
        }

        // The game keeps the state in the groups, so what was switched before anybody joined counts too.
        private static List<TrapGroup> SwitchedOn()
        {
            var on = new List<TrapGroup>();
            var rooms = Level.GridRoomTupleList;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i].Second == null) continue;
                var groups = rooms[i].Second.GetComponentsInChildren<HazardRoom>(true);
                for (int k = 0; k < groups.Length; k++)
                    if (IsOn(groups[k]) && HasTraps(groups[k]) && on.Count < HazardRoomWire.MaxGroups)
                        on.Add(new TrapGroup { Room = (ushort)i, Index = (byte)k });
            }
            return on;
        }

        // Empty until its Start has run, and in many survival rooms for good.
        private static bool HasTraps(HazardRoom group) => Hazards(group).Count > 0;

        private static HazardRoom? Find(TrapGroup wanted)
        {
            var rooms = Level.GridRoomTupleList;
            if (wanted.Room >= rooms.Count || rooms[wanted.Room].Second == null) return null;
            var groups = rooms[wanted.Room].Second.GetComponentsInChildren<HazardRoom>(true);
            return wanted.Index < groups.Length && HasTraps(groups[wanted.Index]) ? groups[wanted.Index] : null;
        }

        // Which clock of TrapClock it goes by. -1: none, or it is no timed trap.
        internal static int ClockOf(Hazard trap)
        {
            if (trap == null || trap.activationType != Hazard.ActivationType.Timer) return -1;
            switch (trap.timerType)
            {
                case Hazard.TimerType.Global: return 0;
                case Hazard.TimerType.GlobalAlt: return IsPrimary(trap) ? 1 : 2;
                case Hazard.TimerType.GRapidAlt: return IsPrimary(trap) ? 3 : 4;
                default: return -1;
            }
        }

        private static TrapGroup WithRounds(TrapGroup wanted)
        {
            var group = Find(wanted);
            if (group == null) return wanted;
            foreach (var traps in Hazards(group).Values)
                foreach (var trap in traps)
                    if (ClockOf(trap) is int clock && clock >= 0) wanted.Begun(clock, (int)RoundAt(trap));
            return wanted;
        }

        // The clock had often turned just before the switch, and here the switch was first: a guest saw a wall of fire a whole round
        // before the host's came (playthrough-earth 2026-12-28_10-19-24, 517.3 s). So they begin here only if the host's did.
        private static void Begin(HazardRoom group, TrapGroup wanted)
        {
            foreach (var traps in Hazards(group).Values)
                foreach (var trap in traps)
                {
                    int clock = ClockOf(trap);
                    if (clock < 0 || wanted.RoundOf(clock) == 0) continue;
                    RoundAt(trap) = (Hazard.ActivationState)wanted.RoundOf(clock);
                    HasBegun(trap) = ShowsNext(trap) = true;
                }
        }

        // False: not all of them are there yet.
        private static bool Show()
        {
            var on = new List<HazardRoom>();
            bool complete = true;
            foreach (var wanted in _news.Wanted)
            {
                var group = Find(wanted);
                if (group != null) on.Add(group);
                else complete = false;
            }
            foreach (var group in _shown)
                if (group != null && !on.Contains(group)) Switch(group, false);
            TrapClockSync.ShowNow();
            foreach (var group in on)
            {
                if (_shown.Contains(group)) continue;
                Switch(group, true);
                if (!_quiet) Begin(group, _news.Wanted.Find(w => Find(w) == group));
            }
            _shown.Clear();
            _shown.AddRange(on);
            if (complete) _quiet = false;
            return complete;
        }

        // The game's method turns the group over. Its flags are set first, because here a survival room or
        // a switch may have changed them without effect.
        private static void Switch(HazardRoom group, bool on)
        {
            IsOn(group) = !on;
            IsShut(group) = false;
            _switching = true;
            try
            {
                if (_quiet) PropSync.Quietly(() => group.HazardTriggered(true));
                else group.HazardTriggered(true);
            }
            finally { _switching = false; }
            ThrottledLog.Info("trap-group", $"[Traps] Trap group at {(Vector2)group.transform.position} switched {(on ? "on" : "off")}{(_quiet ? ", quietly" : "")}.");
#if DEBUG
            if (_quiet) StatQuiet++;
            else StatLoud++;
#endif
        }
    }
}
