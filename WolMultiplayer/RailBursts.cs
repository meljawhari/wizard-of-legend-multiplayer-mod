using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The last blow of Bolt Rail bursts at the first body that it touches, once: a blow of its own, and enhanced a circle with lightning to all in it. Which body is the
    // first is up to the physics of each screen. Where several stand close together the guests saw the burst two to three units beside the one that hurt
    // (soak-versus-4p 2026-12-30_08-25-10, 144.9, 956.9 and 979.6 s), and one at a boss that the host's blow had missed (soak-coop-3p 08-35-52, 1098.3 s).
    // So the host says where its rail burst (Rebound 0x4B), and a guest's bursts there and nowhere else. If the host's touches nobody no word comes, and nothing bursts.
    // The own wizard loses nothing that it feels: the rail, its strike with spark, sound and flash (HitEffects) and the jolt of the camera come at once. Only the burst waits for
    // the word, a round trip. At once and then once more elsewhere, as the last burst of a Thunder Orb does it (ReboundSync), would show a blow that hurts nobody.
    // The word can be here before a friend's copy has swung: then it waits for that swing, but not for long.
    [ModFeature]
    internal static class RailBursts
    {
        private const float SwingSec = 0.25f; // a copy that swings later than this, or not at all: it bursts all the same
        private const int Remembered = 16;    // rails: four wizards, and the last blow comes every two seconds at most
        private const float Radius = 2.5f, Size = 1.5f; // as the game's

        private static readonly EarlyNews<Rebound> _words = new EarlyNews<Rebound>(SwingSec); // guest
        private const float RememberedSec = 5f;
        private const float LateSec = 0.1f;   // a circle whose rail is gone here already: long enough to strike whoever stands in it

        private struct Swing
        {
            public int Number;
            public BoltRail Rail; // it goes by itself, with its picture or as the wizard is done with that swing
            public float At;      // Time.unscaledTime
        }
        private static readonly List<Swing> _swung = new List<Swing>(); // guest: the rails whose last blow has begun here

        private static readonly AccessTools.FieldRef<Player.MeleeAttackState, MeleeAttackObject> Rail =
            AccessTools.FieldRefAccess<Player.MeleeAttackState, MeleeAttackObject>("currentAttackObject");

        internal static readonly System.Reflection.FieldInfo BurstId = AccessTools.Field(typeof(Player.BoltRailBasic), "burstSkillID"); // static

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "rail bursts", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.BoltRailBasic), "HandleComboCount"), postfix: new HarmonyMethod(typeof(RailBursts), nameof(Swings)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BoltRail), "CheckCollision"), prefix: new HarmonyMethod(typeof(RailBursts), nameof(Touches)),
                postfix: new HarmonyMethod(typeof(RailBursts), nameof(Touched)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _words.Clear();
            _swung.Clear();
        }

        // The host's word of a blow comes a round trip after it.
        private static void ForgetGone() => _swung.RemoveAll(one => Time.unscaledTime - one.At > RememberedSec);

        // The game has marked the rail of the last blow. Each blow is a cast of its own, so this is the only rail with its number.
        private static void Swings(Player.BoltRailBasic __instance)
        {
            if (!(Rail(__instance) is BoltRail rail) || rail == null || !rail.addLightningBurst || !NetManager.SessionActive && !IsGuest) return;
            AttackDice.GiveFrom(__instance, rail, 0);
            if (!IsGuest) return;
            if (_swung.Count >= Remembered) _swung.RemoveAt(0);
            _swung.Add(new Swing { Number = AttackDice.SeedOf(rail), Rail = rail, At = Time.unscaledTime });
        }

        // __state: the host's bursts now.
        private static bool Touches(BoltRail __instance, Collider2D __0, ref bool ___collisionOccurred, out bool __state)
        {
            bool bursts = __instance.addLightningBurst && !___collisionOccurred;
            __state = bursts && NetManager.IsHost && NetManager.SessionActive;
            if (!bursts || !IsGuest) return true;
            var touched = __0 != null ? __0.GetComponentInParent<Entity>() : null;
            if (touched != null && !(touched is Player) && !(touched is Destructible) && touched.GetComponent<EnemyNetId>() == null) return true; // a dummy that only this screen has
            ___collisionOccurred = true;
            if (WizardOf(__instance.category) is Player own && own.playerID == NetManager.OwnSlot) CameraController.ShakeCamera(RailWord.Shake, false);
            return false;
        }

        private static void Touched(BoltRail __instance, Collider2D __0, bool __state)
        {
            if (!__state || !(WizardOf(__instance.category) is Player wizard)) return;
            Vector2 at = __0.transform.position;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(RailWord.Of(AttackDice.SeedOf(__instance), wizard.playerID, __instance.isEmpowered, at.x, at.y)));
        }

        internal static void Hear(Rebound word) => _words.Add(word, Time.time);

        private static void Tick()
        {
            if (_words.Count > 0) _words.Show(Time.time, HasSwung, lost: word => Burst(word, null));
        }

        private static bool HasSwung(Rebound word)
        {
            int swing = _swung.FindIndex(one => one.Number == word.Flight);
            if (swing < 0) return false;
            Burst(word, _swung[swing].Rail);
            return true;
        }

        private static Player? WizardOf(string? category)
        {
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && category != null && wizard.skillCategory == category) return wizard;
            return null;
        }

        // As BoltRail.CheckCollision. There the circle hangs under the rail and goes with it, however that ends. With no parent it stayed until the floor was left, and lightning
        // went to everybody who came by: 88 times that the host never had (spells-lightning 2026-12-30_15-50-32). The word comes a round trip after the own blow, so the rail can be gone.
        private static void Burst(Rebound word, BoltRail? rail)
        {
            int slot = RailWord.SlotOf(word);
            var wizard = TargetCaughtSync.WizardAt(slot);
            if (wizard == null) return;
            Vector2 at = new Vector2(word.X, word.Y);
            if (slot != NetManager.OwnSlot) CameraController.ShakeCamera(RailWord.Shake, false);
            var id = (string)BurstId.GetValue(null);
            if (RailWord.IsEnhanced(word))
            {
                var circle = Globals.ChaosInst<Attack>(Attack.CirclePrefab, rail != null ? rail.transform : null, at, null);
                if (rail == null) UnityEngine.Object.Destroy(circle.gameObject, LateSec);
                circle.GetComponent<CircleCollider2D>().radius = Radius;
                circle.SetAttackInfo(wizard.skillCategory, id, 2, false);
                circle.attackCollisionEventHandlers += whom => Chain(at, whom);
            }
            else LightningBurst.CreateBurst(at, wizard.skillCategory, id, 1, Size, false);
            ThrottledLog.Info("rail-burst", $"[Rebound] P{slot}'s Bolt Rail bursts at ({word.X:F1}, {word.Y:F1}), as the host's does", burst: 3);
        }

        // As BoltRail.CreateChain: only to be seen.
        private static void Chain(Vector2 from, Collider2D whom)
        {
            if (whom == null) return;
            Vector2 to = whom.transform.position;
            PoolManager.GetPoolItem<SectionedTrailEmitter>("LightningLine").Emit(from, to, -1, false, -1f, true, -1f, 0f, null, true, null);
            LightningBurst.CreateBurst(to, string.Empty, string.Empty, 1, 1f, false);
        }
    }
}
