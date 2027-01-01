using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    /// <summary>
    /// Relics that are worn on the head (a shark's mask, a graduate's cap). The game reads each from its bundle as the first of its kind is put on, and stands still for about 0.1 s. Alone that is in
    /// the moment in which one takes the relic; in a session it was in the middle of a fight, whenever a friend took one (moments-random 2026-12-30_20-19-53, 28.0 s). So they are read behind the
    /// first loading screen of a session, in the background, and kept.
    /// </summary>
    [ModFeature]
    internal static class HeadgearAhead
    {
        internal const string Folder = "assets/prefabs/headgear/";

        private static AccessTools.FieldRef<AssetBundle>? _bundle;

        internal static readonly ReadAhead<AssetBundleRequest, GameObject> Reader = new ReadAhead<AssetBundleRequest, GameObject>(
            name => _bundle!().LoadAssetAsync(name, typeof(GameObject)), job => job.isDone, job => job.asset as GameObject);

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(995, "headgear ahead", Tick);

        private static void Tick()
        {
            if (Reader.IsThrough) return;
            bool nobodyPlays = NetManager.SessionActive && LoadingScreen.loading;
            if (Reader.Asked == 0)
            {
                if (!nobodyPlays) return;
                _bundle ??= AccessTools.StaticFieldRefAccess<AssetBundle>(AccessTools.Field(typeof(ChaosBundle), "coreBundle"));
                if (_bundle() == null) return;
                var names = new List<string>();
                foreach (string name in _bundle().GetAllAssetNames())
                    if (name.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) names.Add(name);
                Reader.Ask(names);
            }
            if (!Reader.Tick(nobodyPlays)) return;
            Plugin.Log.LogInfo($"[Headgear] {Reader.Kept} of {Reader.Asked} read ahead.");
        }
    }
}
