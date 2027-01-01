using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The signature of Whirling Axe ends the axes that still circle its wizard. When the host refuses that signature, its axe circles on, and hits, while the
    // guests saw none until the next cast (refused-sweep-earth 2026-12-28_08-23-47, 260.0 to 262.7 s, both guests). So on guests the old ones end only once the
    // host's word can no longer come, and are the arcana's again if it does.
    [ModFeature]
    internal static class OldAxes
    {
        private const float WordSec = 1f; // a guest takes nothing back later than that

        private struct Kept
        {
            public Player.UseWhirlingAxe Arcana;
            public WhirlingAxe? First;
            public List<WhirlingAxe> Others;
            public float Until;
        }

        private static readonly AccessTools.FieldRef<Player.UseWhirlingAxe, WhirlingAxe?> First = AccessTools.FieldRefAccess<Player.UseWhirlingAxe, WhirlingAxe?>("primaryWA");
        private static readonly AccessTools.FieldRef<Player.UseWhirlingAxe, List<WhirlingAxe>> Others = AccessTools.FieldRefAccess<Player.UseWhirlingAxe, List<WhirlingAxe>>("axeList");
        private static readonly AccessTools.FieldRef<WhirlingAxe, WhirlingAxe.OnDeadEventHandler?> WhenOver =
            AccessTools.FieldRefAccess<WhirlingAxe, WhirlingAxe.OnDeadEventHandler?>("onDeadEventHandlers");
        private static readonly AccessTools.FieldRef<WhirlingAxe, int> Life = AccessTools.FieldRefAccess<WhirlingAxe, int>("lifeStopwatchID");

        /// <summary>The axes that circle for this arcana. Its cooldown begins as the first of them ends.</summary>
        internal static IEnumerable<WhirlingAxe> Of(Player.SkillState arcana)
        {
            if (!(arcana is Player.UseWhirlingAxe axes)) yield break;
            var first = First(axes);
            if (first != null) yield return first;
            foreach (var axe in Others(axes))
                if (axe != null && axe != first) yield return axe;
        }

        /// <summary>The clocks of how long they circle.</summary>
        internal static IEnumerable<int> Clocks(Player.SkillState arcana)
        {
            foreach (var axe in Of(arcana)) yield return Life(axe);
        }

        private static readonly List<Kept> _kept = new List<Kept>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(98, "axes from before", EndThoseOver);

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWhirlingAxe), "OnEnter"),
            prefix: new HarmonyMethod(typeof(OldAxes), nameof(Begins)));

        // They need no end here: the game makes them as children of what the wizard is in, not in a pool, so they are gone with the old scene. And one that
        // outlived it would end by itself: with the wizard that it circles, or after its few seconds (WhirlingAxe.IdleState).
        private static void OnSceneLoaded(string scene) => _kept.Clear();

        private static void OnSessionEnd()
        {
            foreach (var one in _kept) End(one);
            _kept.Clear();
        }

        private static void Begins(Player.UseWhirlingAxe __instance)
        {
            if (!__instance.isUltimate || !NetManager.IsConnected || NetManager.IsHost) return;
            var others = Others(__instance).FindAll(axe => axe != null);
            if (First(__instance) == null && others.Count == 0) return;
            _kept.Add(new Kept { Arcana = __instance, First = First(__instance), Others = others, Until = Time.unscaledTime + WordSec });
            First(__instance) = null;
            Others(__instance).Clear();
        }

        /// <summary>Guest: the host's wizard never made this cast. Its own axes have been taken back.</summary>
        internal static void PutBack(Player.SkillState arcana)
        {
            int i = _kept.FindLastIndex(one => ReferenceEquals(one.Arcana, arcana));
            if (i < 0) return;
            var kept = _kept[i];
            _kept.RemoveAt(i);
            First(kept.Arcana) = kept.First;
            Others(kept.Arcana).Clear();
            Others(kept.Arcana).AddRange(kept.Others);
        }

        private static void EndThoseOver()
        {
            for (int i = _kept.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < _kept[i].Until) continue;
                End(_kept[i]);
                _kept.RemoveAt(i);
            }
        }

        private static void End(Kept kept)
        {
            foreach (var axe in kept.Others)
                if (axe != null) axe.Reset();
            if (kept.First == null) return;
            WhenOver(kept.First) = null; // it would end the new ones too, and begin the cooldown
            kept.First.Reset();
        }
    }
}
