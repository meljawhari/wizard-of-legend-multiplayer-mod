// Stand-ins for what the linked mod sources take from Unity, BepInEx and Plugin.cs.
using System.Collections.Generic;
using WolMultiplayer.Tests;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime, deltaTime, timeScale = 1f; } // the pump's log throttle; the game's time

    // Only while a linked file needs it (InputState.cs).
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
    }
}

namespace WolMultiplayer
{
    internal static class Plugin
    {
        internal static readonly TestLog Log = new TestLog();
        internal static BepInEx.Configuration.ConfigEntry<int> MaxPlayers = null!; // Settings.cs

        // NetManager.cs; set by Session.
        internal static BepInEx.Configuration.ConfigEntry<bool>? UseUdp, FairnessInputDelay;
        internal static BepInEx.Configuration.ConfigEntry<int>? AutoTestListenPort, AutoTestConnectPort;
        internal static int MaxPlayersValue => MaxPlayers.Value;
    }

    // Collects instead of printing; the runner shows the lines only for a failing test.
    internal sealed class TestLog
    {
        public void LogInfo(object m) => Add("info ", m);
        public void LogWarning(object m) => Add("warn ", m);
        public void LogError(object m) => Add("error", m);
        public void LogDebug(object m) => Add("debug", m);

        private void Add(string level, object m)
        {
            var lines = Collected.Now.Log;
            lock (lines) lines.Add(level + " " + m);
        }

        internal string[] Drain()
        {
            var lines = Collected.Now.Log;
            lock (lines) { var a = lines.ToArray(); lines.Clear(); return a; }
        }
    }
}
