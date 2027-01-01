using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using LiteNetLib;

namespace WolMultiplayer.Baseline
{
    internal static class Clock
    {
        [DllImport("kernel32.dll")] private static extern bool QueryPerformanceCounter(out long count);
        [DllImport("kernel32.dll")] private static extern bool QueryPerformanceFrequency(out long perSecond);
        [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long created, out long ended, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        private static readonly double PerMs = Frequency() / 1000.0;

        private static long Frequency() { QueryPerformanceFrequency(out long f); return f; }

        // The same number in every program on this PC.
        internal static double Ms { get { QueryPerformanceCounter(out long now); return now / PerMs; } }

        internal static double CpuMs
        {
            get { GetProcessTimes(GetCurrentProcess(), out _, out _, out long kernel, out long user); return (kernel + user) / 10000.0; }
        }
    }

    // What the mod hands to LiteNetLib by kind of message, and what LiteNetLib sends in the end.
    internal static class Traffic
    {
        private static readonly long[] Bytes = new long[256], Count = new long[256];
        private static NetManager? _net;
        private static long _packets0, _bytes0;
        internal static int ListenPort, ConnectPort;

        internal static void Patch(Harmony harmony)
        {
            Prefix(harmony, AccessTools.Method(typeof(NetManager), "Start", new[] { typeof(int) }), nameof(OnStart));
            Prefix(harmony, AccessTools.Method(typeof(NetManager), "Connect",
                new[] { typeof(string), typeof(int), typeof(LiteNetLib.Utils.NetDataWriter) }), nameof(OnConnect));
            Prefix(harmony, AccessTools.Method(typeof(NetPeer), "SendInternal"), nameof(OnSend));
        }

        private static void Prefix(Harmony harmony, MethodBase method, string prefix) =>
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(Traffic), prefix));

        // Only the ports of this lane change. Port 0 is a guest's own, any will do.
        private static void OnStart(NetManager __instance, ref int port)
        {
            if (port != 0) port = ListenPort;
            __instance.EnableStatistics = true;
            _net = __instance;
        }

        private static void OnConnect(ref int port) => port = ConnectPort;

        private static void OnSend(byte[] data, int start, int length)
        {
            if (length < 1) return;
            lock (Bytes) { Bytes[data[start]] += length; Count[data[start]]++; }
        }

        internal static void Begin()
        {
            lock (Bytes) { Array.Clear(Bytes, 0, 256); Array.Clear(Count, 0, 256); }
            _packets0 = _net?.Statistics.PacketsSent ?? 0;
            _bytes0 = _net?.Statistics.BytesSent ?? 0;
        }

        // packets=, bytes=, types=Name:count:bytes,...
        internal static void Report(StringBuilder line, Type? names)
        {
            line.Append("\tpackets=").Append((_net?.Statistics.PacketsSent ?? 0) - _packets0)
                .Append("\tbytes=").Append((_net?.Statistics.BytesSent ?? 0) - _bytes0).Append("\ttypes=");
            lock (Bytes)
                for (int i = 0; i < 256; i++)
                    if (Count[i] > 0)
                        line.Append(names != null && Enum.IsDefined(names, (byte)i) ? Enum.GetName(names, (byte)i) : "0x" + i.ToString("X2"))
                            .Append(':').Append(Count[i]).Append(':').Append(Bytes[i]).Append(',');
        }
    }

    // Reaches the mod by name only, so that both versions are read in the same way.
    internal sealed class ModAccess
    {
        private const string Root = "WolMultiplayer.";
        private readonly Assembly _mod;
        private readonly Type _net;
        private readonly FieldInfo _remoteInputs, _aim, _pressed;
        private readonly PropertyInfo _slot, _connected, _peers, _state;
        private readonly FieldInfo? _steamApi;
        internal readonly Type? MessageNames;
        internal static long PumpTicks;
        private static long _pumpStart;

        internal ModAccess(bool ours, Harmony harmony)
        {
            _mod = Find();
            _net = Need(_mod.GetType(Root + "Network.NetManager"), "NetManager");
            Type input = Need(_mod.GetType(Root + "Network.InputState"), "InputState");
            MessageNames = _mod.GetType(Root + "Network.MsgType");
            _remoteInputs = Need(AccessTools.Field(_net, "RemoteInputs"), "RemoteInputs");
            _aim = Need(AccessTools.Field(input, "AimVector"), "AimVector");
            _pressed = Need(AccessTools.Field(input, "PressedButtons"), "PressedButtons");
            _slot = Need(AccessTools.Property(_net, "OwnSlot"), "OwnSlot");
            _connected = Need(AccessTools.Property(_net, "IsConnected"), "IsConnected");
            _peers = Need(AccessTools.Property(_net, "PeerSlotCount"), "PeerSlotCount");
            _state = Need(AccessTools.Property(_net, "State"), "State");
            _steamApi = CloseSteam(ours);

            // The mod's own work per frame. Its patches inside the game's methods are not in it.
            harmony.Patch(Need(AccessTools.Method(Need(_mod.GetType(Root + "Plugin"), "Plugin"), "LateUpdate"), "LateUpdate"),
                new HarmonyMethod(typeof(ModAccess), nameof(PumpStarts)), new HarmonyMethod(typeof(ModAccess), nameof(PumpEnds)));
        }

        private static Assembly Find()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "WolMultiplayer") return a;
            throw new InvalidOperationException("the mod is not loaded");
        }

        private static TFound Need<TFound>(TFound? found, string name) where TFound : class =>
            found ?? throw new InvalidOperationException(name + " not found in the mod");

        // Our version offers Steam invites. It gets to Steam through SteamInvites.Ready() alone, which
        // answers no for good once _quitting is set. Upstream has nothing of the kind.
        private FieldInfo? CloseSteam(bool ours)
        {
            Type? invites = _mod.GetType(Root + "SteamInvites");
            if (!ours)
            {
                if (invites != null) throw new InvalidOperationException("this is not upstream: it has Steam invites");
                return null;
            }
            FieldInfo closed = Need(AccessTools.Field(Need(invites, "SteamInvites"), "_quitting"), "SteamInvites._quitting");
            FieldInfo api = Need(AccessTools.Field(invites, "_api"), "SteamInvites._api");
            if (api.GetValue(null) != null) throw new InvalidOperationException("Steam was in use before it could be closed");
            closed.SetValue(null, true);
            if (!(bool)closed.GetValue(null)) throw new InvalidOperationException("Steam could not be closed");
            // As in every test: the player's Steam name is not asked for, so it is in no log or picture.
            Need(AccessTools.Field(Need(_mod.GetType(Root + "PlayerNames"), "PlayerNames"), "_steamName"), "PlayerNames._steamName")
                .SetValue(null, "");
            return api;
        }

        // The mod loads the pictures of its connection display from the folder beside it. One that cannot be read is empty, or small and not 32 wide.
        internal string Pictures()
        {
            Type display = Need(_mod.GetType(Root + "ConnectionHud"), "ConnectionHud");
            UnityEngine.Object shown = Need(UnityEngine.Object.FindObjectOfType(display), "the connection display");
            var pictures = (UnityEngine.Texture2D?[])Need(AccessTools.Field(display, "_icons"), "ConnectionHud._icons").GetValue(shown);
            int good = 0;
            foreach (var picture in pictures) if (picture != null && picture.width == 32 && picture.height == 32) good++;
            return good + " of " + pictures.Length;
        }

        internal Assembly Mod => _mod;
        internal bool SteamUntouched => _steamApi == null || _steamApi.GetValue(null) == null;

        internal int OwnSlot => (int)_slot.GetValue(null, null);
        internal bool Connected => (bool)_connected.GetValue(null, null);
        internal int Guests => (int)_peers.GetValue(null, null);
        internal string State => _state.GetValue(null, null).ToString();

        internal void Host() => Need(AccessTools.Method(_net, "StartHost", new Type[0]), "StartHost").Invoke(null, null);
        internal void Join() => Need(AccessTools.Method(_net, "StartClient", new[] { typeof(string) }), "StartClient")
            .Invoke(null, new object[] { "127.0.0.1" });

        internal UnityEngine.Vector2 Aim(int slot) => (UnityEngine.Vector2)_aim.GetValue(Input(slot));
        internal bool Pressed(int slot, string button) => ((HashSet<string>)_pressed.GetValue(Input(slot))).Contains(button);
        private object Input(int slot) => ((Array)_remoteInputs.GetValue(null)).GetValue(slot);

        private static void PumpStarts()
        {
            FrameParts.PumpStarts();
            _pumpStart = Stopwatch.GetTimestamp();
        }

        private static void PumpEnds()
        {
            PumpTicks += Stopwatch.GetTimestamp() - _pumpStart;
            FrameParts.PumpEnds();
        }
    }

    // Everything measured between Begin and End of one phase.
    internal sealed class PhaseMeter
    {
        private readonly Samples _frames = new Samples(60000), _ages = new Samples(180000), _presses = new Samples(600);
        private double _start, _last, _cpu, _probeMs, _allocated;
        private long _used, _pump, _liveBefore;
        private int _collections;
        internal bool Open { get; private set; }
        internal int Frames => _frames.Count;

        // Before Begin, so that the cleaning up is not measured.
        internal void Prepare() { GC.Collect(); _liveBefore = GC.GetTotalMemory(false); }

        internal void Begin()
        {
            _frames.Clear(); _ages.Clear(); _presses.Clear();
            _probeMs = _allocated = 0;
            _pump = ModAccess.PumpTicks;
            _collections = GC.CollectionCount(0);
            _used = GC.GetTotalMemory(false);
            Traffic.Begin();
            _cpu = Clock.CpuMs;
            _start = _last = -1;
            Open = true;
        }

        internal void Frame(double now)
        {
            if (_last < 0) _start = now;   // the first frame only starts the clock
            else _frames.Add(now - _last);
            _last = now;
            long used = GC.GetTotalMemory(false);
            if (used > _used) _allocated += used - _used;
            _used = used;
        }

        internal void Input(double now, UnityEngine.Vector2 aim, bool pressed)
        {
            if (aim.y == Stamp.Mark) _ages.Add(Stamp.Age(now, aim.x));
            if (pressed) _presses.Add(ScriptedInput.PressDelay(now));
        }

        internal void ProbeTook(double ms) => _probeMs += ms;

        internal string End(Type? messageNames)
        {
            Open = false;
            double seconds = (_last - _start) / 1000, cpu = Clock.CpuMs - _cpu;
            int frames = Math.Max(1, _frames.Count);
            long pump = ModAccess.PumpTicks - _pump;
            var line = new StringBuilder();
            void Put(string key, double value) =>
                line.Append('\t').Append(key).Append('=').Append(value.ToString("0.####", CultureInfo.InvariantCulture));

            line.Append("\tslowest=").Append(_frames.Longest(24));
            _frames.Sort(); _ages.Sort(); _presses.Sort();
            Put("seconds", seconds);
            Put("frames", _frames.Count);
            Put("framesLost", _frames.Lost);
            Put("frameMs", _frames.Mean);
            Put("frameP99", _frames.Percentile(0.99));
            Put("frameMax", _frames.Percentile(1));
            Put("cpuPerFrame", cpu / frames);
            Put("modPerFrame", pump * 1000.0 / Stopwatch.Frequency / frames);
            Put("probePerFrame", _probeMs / frames);
            Put("allocKBps", _allocated / 1024 / Math.Max(0.001, seconds));
            Put("collections", GC.CollectionCount(0) - _collections);
            Traffic.Report(line, messageNames);
            Put("ages", _ages.Count);
            Put("ageMs", _ages.Mean);
            Put("ageP99", _ages.Percentile(0.99));
            Put("presses", _presses.Count);
            Put("pressMs", _presses.Mean);
            Put("pressMax", _presses.Percentile(1));
            GC.Collect();
            Put("liveKB", (GC.GetTotalMemory(false) - _liveBefore) / 1024.0);
            return line.ToString();
        }
    }
}
