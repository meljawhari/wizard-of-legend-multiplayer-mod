#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // ── corrupt-fuzz: a session survives hostile frames (DEBUG ONLY) ────────
    //
    // BOTH instances feed a battery of malformed frames into their OWN real
    // NetManager.DispatchMsg, the entry the transports hand received bytes to,
    // then after a soak assert:
    //   1. handler-faults           : NetManager.HandlerFaults rose by exactly
    //                                 the number of frames expected to throw
    //                                 (DispatchMsg catches, so a counter is the
    //                                 only way to see it)
    //   2. hostile-loot-not-applied : applied-loot total unchanged
    //   guests: bad-state-refused   : a truncated PlayerState is not applied
    //   3. pump-alive-post-fuzz     : this Tick still runs and the session is
    //                                 still connected on both ends
    //   4. every-type-refused-cleanly : then every message type gets payloads that are empty, too
    //                                 short or full of 0xFF. Whatever its reader or its stage in the
    //                                 pump throws must be "this message is bad" (end of stream, invalid
    //                                 data), never an error from deeper in the game, and must come from that
    //                                 type's own reader or stage. Each type first announces that one (Announce)
    // The gate and the decoders are tested without the game in
    // WolMultiplayer.Tests; this is the part that needs a running session.
    // The unknown-kind tag is REQUIRED coverage (guests only: the host's gate
    // refuses those frames before they reach the loot reader).
    internal sealed class CoopCorruptFuzz : IAutoTestScenario
    {
        private const float WaitPeerTimeoutSec = 90f;
        private const float PostFuzzSoakSec = 6f;
        // Only the 4 byte InputState throws in its handler. Every other frame is refused by the
        // gate or dropped by its reader.
        private const int ExpectedHandlerFaults = 1;

        private readonly IScenarioHost _host;
        private enum Phase { Boot, WaitPeer, Injected, EveryType, Done }
        private Phase _phase = Phase.Boot;
        private float _phaseAt;
        private int _faultsBefore;
        private int _appliedBefore, _lootSent;
        private bool _badStateRefused; // guest

        // Not sent: what ends or begins a session, what starts a level or steers the harness, and the parts of a
        // world, which are read while a level is built (their readers have unit tests).
        private static readonly MsgType[] NotSent =
        {
            MsgType.Hello, MsgType.Welcome, MsgType.Reject, MsgType.Leave, MsgType.HostLeft, MsgType.Ping, MsgType.Pong,
            MsgType.RoomTransition, MsgType.BiomeOrder, MsgType.LayoutData, MsgType.SpawnData, MsgType.TerrainData,
            MsgType.DriveGo, MsgType.DumpRequest,
        };
        private static readonly byte[][] Malformed = { new byte[0], Filled(1), Filled(3), Filled(64) };
        private static readonly List<string> _deep = new List<string>(); // errors that no reader raises on purpose
        private static int _refused;
        private static MsgType _sending;
        private static string _provokes = ""; // the error that _sending may cause, by the name in the log
        private readonly Queue<MsgType> _types = new Queue<MsgType>();

        public string[] RequiredTags => new[] { "F7.apply.unknown-kind-dropped" };
        public string[] ResidueTags => new string[0];

        public CoopCorruptFuzz(IScenarioHost host)
        {
            _host = host;
        }

        public void Tick(float now)
        {
            switch (_phase)
            {
                case Phase.Boot:
                    Plugin.Log.LogInfo($"[AUTOTEST] scenario={_host.ScenarioName} role={(_host.IsHostRole ? "host" : "client")} started");
                    // Transport bootstrap (verbatim sibling pattern): pluggable
                    // scenarios bypass the legacy phase machine, so they own
                    // starting the session.
                    if (_host.IsHostRole) NetManager.StartHost();
                    else NetManager.StartClient(Plugin.HostIP.Value);
                    _phaseAt = now;
                    _phase = Phase.WaitPeer;
                    break;

                case Phase.WaitPeer:
                    // Role-split join gate, identical to coop-move-smoke's proven
                    // condition: PeerSlotCount is a HOST-side registry; clients
                    // learn membership via their assigned slot instead.
                    bool joined = _host.IsHostRole
                        ? NetManager.PeerSlotCount >= 1
                        : NetManager.OwnSlot >= 1 && NetManager.IsConnected;
                    if (joined)
                    {
                        Plugin.Log.LogInfo("[AUTOTEST] PASS peer-connected injecting hostile frame battery");
                        _appliedBefore = PickupSyncPatch.StatAppliedTotal;
                        _faultsBefore = NetManager.HandlerFaults;
                        Plugin.Log.LogInfo("[AUTOTEST] note provokes 0x01 len=4"); // read by scripts/run-autotest.ps1
                        InjectBattery();
                        Plugin.Log.LogInfo("[AUTOTEST] note battery injected");
                        _phaseAt = now;
                        _phase = Phase.Injected;
                    }
                    else if (now - _phaseAt > WaitPeerTimeoutSec)
                    {
                        _host.Fail("peer-connected", $"no peer within {WaitPeerTimeoutSec}s");
                        _host.Finish();
                        _phase = Phase.Done;
                    }
                    break;

                case Phase.Injected:
                    if (now - _phaseAt < PostFuzzSoakSec) return;
                    int faults = NetManager.HandlerFaults - _faultsBefore;
                    if (faults == ExpectedHandlerFaults)
                        _host.Pass("handler-faults", $"{faults}, as expected");
                    else
                        _host.Fail("handler-faults", $"expected {ExpectedHandlerFaults}, got {faults} (see the [Net] and [Pump] errors)");

                    if (!_host.IsHostRole)
                    {
                        if (_badStateRefused) _host.Pass("bad-state-refused", "a truncated PlayerState was not applied");
                        else _host.Fail("bad-state-refused", "a truncated PlayerState was read without an error");
                    }

                    int appliedDelta = PickupSyncPatch.StatAppliedTotal - _appliedBefore;
                    _host.None("hostile-loot-not-applied", appliedDelta, _lootSent, "hostile loot messages were applied");

                    // Reaching this line at all proves the pump still ticks.
                    if (NetManager.IsConnected)
                        _host.Pass("pump-alive-post-fuzz", $"session alive {PostFuzzSoakSec}s after battery (both roles)");
                    else
                        _host.Fail("pump-alive-post-fuzz", "session dropped during/after fuzz window");

                    _appliedBefore = PickupSyncPatch.StatAppliedTotal;
                    ListenForFaults();
                    foreach (MsgType type in Enum.GetValues(typeof(MsgType)))
                        if (Array.IndexOf(NotSent, type) < 0) _types.Enqueue(type);
                    _host.Note("every-type", $"{_types.Count} types; not sent: {string.Join(", ", Array.ConvertAll(NotSent, t => t.ToString()))}");
                    _phaseAt = now;
                    _phase = Phase.EveryType;
                    break;

                case Phase.EveryType:
                    // One type at a time, so that an error in the pump can be told from the others.
                    if (now - _phaseAt < BetweenTypesSec) return;
                    _phaseAt = now;
                    if (_types.Count > 0)
                    {
                        _sending = _types.Dequeue();
                        lock (_deep) _provokes = FaultOf(_sending);
                        // Read by scripts/run-autotest.ps1. An error anywhere else still fails the run.
                        if (_provokes != "") Plugin.Log.LogInfo("[AUTOTEST] note provokes " + _provokes);
                        foreach (byte[] payload in Malformed) Dispatch(_sending, (byte[])payload.Clone());
                        return;
                    }
                    if (_deep.Count == 0 && _refused > 0) _host.Pass("every-type-refused-cleanly", $"{_refused} refused by their readers");
                    else _host.Fail("every-type-refused-cleanly", $"{_refused} refused by their readers; " + string.Join("; ", _deep.ToArray()));
                    int applied = PickupSyncPatch.StatAppliedTotal - _appliedBefore;
                    if (applied == 0 && NetManager.IsConnected) _host.Pass("alive-after-every-type", "connected, no loot applied");
                    else _host.Fail("alive-after-every-type", $"connected={NetManager.IsConnected}, {applied} loot messages applied");
                    F4Patches.UnpatchAll();
                    _host.Finish();
                    _phase = Phase.Done;
                    break;
            }
        }

        private const float BetweenTypesSec = 0.2f;

        private static byte[] Filled(int length)
        {
            var bytes = new byte[length];
            for (int i = 0; i < length; i++) bytes[i] = 0xFF;
            return bytes;
        }

        // Where the reader of a type refuses it. "": the type is not let in here, or its reader drops bad ones without
        // an error in the log (LootEvent, what ends in the enemies' stages, PvpChoice).
        private static string FaultOf(MsgType type)
        {
            var from = NetManager.IsHost ? Sender.Guest : Sender.Host;
            if (!Array.Exists(Malformed, m => MsgPolicy.Allow(type, NetManager.IsHost, from, m.Length, true)
                                              && MsgPolicy.AllowPayload(type, NetManager.IsHost, m, true))) return "";
            if (NetManager.HasHandler(type)) return "handler " + type;
            switch (type)
            {
                case MsgType.InputState: return InputFault;
                case MsgType.PlayerState: return "player state";
                case MsgType.PvpMode: return "pvp mode";
                case MsgType.PvpSkillDrop: return "pvp skill drops";
                case MsgType.SkillPickup: return "skill pickups";
                case MsgType.WizardHit: return "wizard hits";
                default: return "";
            }
        }

        private const string InputFault = "0x01 len=";

        // A handler's error is caught by DispatchMsg, one in the pump by Pump.
        private static void ListenForFaults()
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), "HandleMsg"),
                finalizer: new HarmonyMethod(typeof(CoopCorruptFuzz), nameof(HandlerFinalizer)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Pump), "Fault"),
                postfix: new HarmonyMethod(typeof(CoopCorruptFuzz), nameof(FaultPostfix)));
        }

        private static void HandlerFinalizer(Exception __exception)
        {
            if (__exception != null) Heard(InputFault, __exception);
        }

        private static void FaultPostfix(string __0, Exception __1) => Heard(__0, __1);

        // The handlers may run on the network's thread.
        private static void Heard(string where, Exception e)
        {
            lock (_deep)
            {
                if (where == _provokes && (e is EndOfStreamException || e is InvalidDataException)) _refused++;
                else _deep.Add($"{_sending} in {where}: {e.GetType().Name} {e.Message}");
            }
        }

        // Every frame below is byte-level hostile: out-of-range kind indexes,
        // truncated known-kind payloads, bad slots, unknown MsgType bytes.
        private void InjectBattery()
        {
            var loot = (byte kind, byte slot, byte[] tail) =>
            {
                var all = new byte[2 + tail.Length];
                all[0] = kind; all[1] = slot;
                for (int i = 0; i < tail.Length; i++) all[2 + i] = tail[i];
                _lootSent++;
                Dispatch(MsgType.LootEvent, all);
            };

            // Unknown kinds: pre-fix these indexed _appliedByKind[200/255] → crash.
            loot(200, 0, new byte[0]);
            loot(255, 255, new byte[0]);
            loot(0, 0, new byte[0]);
            // Known kinds with truncated payloads: pre-guard these threw
            // EndOfStreamException into the unguarded drain loop.
            loot((byte)PickupSyncPatch.KindGold, 0, new byte[0]);
            loot((byte)PickupSyncPatch.KindHeal, 1, new byte[] { 0x01 });
            loot((byte)PickupSyncPatch.KindItem, 9, new byte[] { 0x41 });
            loot((byte)PickupSyncPatch.KindBanker, 0, new byte[] { 0xFF });
            // Valid-shape frames aimed at nonexistent slots are NOT in this
            // battery: an applicable frame legitimately mutates state (that is
            // coop-loot-pickup's proven territory). Every frame here must be
            // hostile so the unchanged-applied-total assertion stays exact.
            loot((byte)PickupSyncPatch.KindPlat, 9, new byte[0]);
            // A shop's no to nobody, and to somebody without a wizard: only worth hearing at its moment, so it is dropped.
            loot(PickupSyncPatch.KindShopAnswer, 9, new byte[0]);
            loot(PickupSyncPatch.KindShopAnswer, 1, new byte[] { 1, 2, 3 });
            loot(PickupSyncPatch.KindMeterHeal, 9, new byte[0]); // a heal of nobody
            loot(PickupSyncPatch.KindZone, 9, new byte[0]); // nobody in the zone

            Dispatch(MsgType.InputState, new byte[] { 0xFF, 0x00, 0x01, 0x02 });
            Dispatch((MsgType)0x7F, new byte[] { 0xDE, 0xAD });
            // The host never applies PlayerState (its gate refuses it). On a guest the frame would
            // reach the reader through the pump, where a real one 1/60 s later may replace it, so
            // the reader is called here and the queued copy is taken out again.
            var badState = new byte[] { 0x01 };
            NetManager.DispatchForTest(MsgType.PlayerState, badState);
            if (_host.IsHostRole) return;
            NetManager.ConsumePendingPlayerState();
            try { PlayerStateSync.ClientApply(badState); }
            catch (System.IO.EndOfStreamException) { _badStateRefused = true; } // what the pump stage would catch and log
            catch (System.IO.InvalidDataException) { _badStateRefused = true; }
        }

        private static void Dispatch(MsgType type, byte[] data) => NetManager.DispatchForTest(type, data);
    }
}
#endif
