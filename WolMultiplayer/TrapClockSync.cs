using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Floor traps follow three cycles that the game counts in static fields, on each instance for
    // itself. Guests do not count: the host sends the phases whenever one changes, about three
    // times a second, so a trap that looks safe on a guest is safe.
    // Spikes that move by themselves need nothing: they come out once, 2.1 s after they appeared, and stay
    // out (PROGRESS "Floor traps").
    //   MsgType.TrapClock: [u8 global][u8 altPri][u8 altSec][u8 rapidPri][u8 rapidSec],
    //   each a Hazard.ActivationState. Or, only to who joins a level in play, TrapClock.ForJoiner.
    [ModFeature]
    internal static class TrapClockSync
    {
        private static byte[]? _sent;     // host
        private static byte[]? _received; // guest: not shown yet

        /// <summary>Guest: the host's traps were under way as it joined (TrapsUnderWay).</summary>
        internal static event System.Action<byte[]>? JoinerTold;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.TrapClock, (from, data) => GuestReceive(data));

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Hazard), "HandleGlobalTime"),
                prefix: new HarmonyMethod(typeof(TrapClockSync), nameof(CountPrefix)),
                postfix: new HarmonyMethod(typeof(TrapClockSync), nameof(CountPostfix)));
        }

        // Guest: shows the host's phases instead of counting.
        private static bool CountPrefix(
            ref Hazard.ActivationState ___globalState,
            ref Hazard.ActivationState ___globalAltPri, ref Hazard.ActivationState ___globalAltSec,
            ref Hazard.ActivationState ___gRapidAltPri, ref Hazard.ActivationState ___gRapidAltSec)
        {
            if (!NetManager.IsConnected || NetManager.IsHost) return true;
            if (_received == null) return false;
            ___globalState = (Hazard.ActivationState)_received[0];
            ___globalAltPri = (Hazard.ActivationState)_received[1];
            ___globalAltSec = (Hazard.ActivationState)_received[2];
            ___gRapidAltPri = (Hazard.ActivationState)_received[3];
            ___gRapidAltSec = (Hazard.ActivationState)_received[4];
            _received = null;
            return false;
        }

        /// <summary>Guest: what the host said about the clocks counts from now on, not from the next step of the physics.</summary>
        internal static void ShowNow()
        {
            if (_received != null) Count.Invoke(null, null);
        }

        private static readonly System.Reflection.MethodInfo Count = AccessTools.Method(typeof(Hazard), "HandleGlobalTime");

        private static void CountPostfix(
            Hazard.ActivationState ___globalState,
            Hazard.ActivationState ___globalAltPri, Hazard.ActivationState ___globalAltSec,
            Hazard.ActivationState ___gRapidAltPri, Hazard.ActivationState ___gRapidAltSec)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            if (_sent != null
                && _sent[0] == (byte)___globalState
                && _sent[1] == (byte)___globalAltPri && _sent[2] == (byte)___globalAltSec
                && _sent[3] == (byte)___gRapidAltPri && _sent[4] == (byte)___gRapidAltSec) return;
            _sent = new[]
            {
                (byte)___globalState, (byte)___globalAltPri, (byte)___globalAltSec,
                (byte)___gRapidAltPri, (byte)___gRapidAltSec
            };
            NetManager.SendMsg(MsgType.TrapClock, _sent);
        }

        private static void GuestReceive(byte[] data)
        {
            TrapClock.Check(data);
            if (data.Length == TrapClock.JoinerSize) JoinerTold?.Invoke(data);
            else _received = data;
        }

        // In a world that stands there is no next count. Who came in was told as the pause ended, and heard the traps wind up then, long after the host
        // (pause-alone 2026-12-30_11-10-46, 152.9 s). Told at once, it has their phase behind its loading screen, where the game shows it without the sound.
        private static void OnPeerJoined(int slot)
        {
            _sent = null; // the next count tells everybody
            NetManager.SendToSlot(slot, MsgType.TrapClock, Phases());
        }

        private static readonly System.Reflection.FieldInfo[] Clocks = System.Array.ConvertAll(new[] { "globalState", "globalAltPri", "globalAltSec", "gRapidAltPri", "gRapidAltSec" },
            name => AccessTools.Field(typeof(Hazard), name)); // in the order of the message

        /// <summary>What each clock says on this screen.</summary>
        internal static byte[] Phases() => System.Array.ConvertAll(Clocks, clock => (byte)(Hazard.ActivationState)clock.GetValue(null));

#if DEBUG
        /// <summary>pause-alone: a phase that none of them ever has, so that only the host's word can put it right.</summary>
        internal static void Forget()
        {
            foreach (var clock in Clocks) clock.SetValue(null, (Hazard.ActivationState)Unknown);
        }

        private const int Unknown = 9;
#endif

        private static void OnSessionEnd() => _sent = _received = null;
    }
}
