using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>The network library's own two threads run above the game's priority, like ours (NetThread.RaisePriority). Each enters its method once.</summary>
    [ModFeature]
    internal static class LineThreads
    {
        private static void Patch(Harmony h)
        {
            var raise = new HarmonyMethod(typeof(LineThreads), nameof(Raise));
            h.Patch(AccessTools.Method(typeof(LiteNetLib.NetManager), "UpdateLogic"), prefix: raise); // sends
            h.Patch(AccessTools.Method(AccessTools.TypeByName("LiteNetLib.NetSocket"), "ReceiveLogic"), prefix: raise); // takes from the socket
        }

        // On the library's threads: no Unity calls.
        private static void Raise()
        {
            bool raised = NetThread.RaisePriority();
            Plugin.Log.LogInfo($"[Net] A thread of the network library {(raised ? "runs above the game's priority" : "keeps the game's priority")}.");
        }
    }
}
