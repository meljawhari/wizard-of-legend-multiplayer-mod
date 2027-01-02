using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: the card that brings an enemy opens at the latest when the enemy is hit on the host, or shortly after it got up there, at once if it attacks (CardWait).
    // The card goes by its animation, which a slow computer shows slower: until then the enemy could not be seen, and its numbers waited.
    [ModFeature]
    internal static class CardOpening
    {
        private sealed class Lying
        {
            public EnemyNetId Puppet = null!;
            public readonly CardWait Wait = new CardWait();
        }

        private static readonly List<Lying> _lying = new List<Lying>();

        // After the enemies' states have come (620): not inside its walk through them, because getting up can add others.
        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(621, "cards that open", Tick);

        private static void OnSceneLoaded(string scene) => OnSessionEnd();
        private static void ForgetGone() => GoneThings.LetGoOf(_laid);
        private static void OnSessionEnd()
        {
            _lying.Clear();
            _laid.Clear();
        }

        // The game has 15 cards and lays the oldest again. One that still shows how it opened gives the time of that picture until the engine has moved
        // the pictures on, so it counted as laid out already, and its enemy came 0.65 s early. The game lays cards in an Update, the mod with the news in its
        // LateUpdate (Pump), so the next Update still finds the old picture (CardWait.MayAskPicture).
        private static readonly Dictionary<Arcana, int> _laid = new Dictionary<Arcana, int>();

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Arcana), nameof(Arcana.Spawn)), postfix: new HarmonyMethod(typeof(CardOpening), nameof(Laid)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Arcana), nameof(Arcana.Update)), prefix: new HarmonyMethod(typeof(CardOpening), nameof(ShowsItself)));
        }

        private static void Laid(Arcana __instance) => _laid[__instance] = Time.frameCount;

        private static bool ShowsItself(Arcana __instance) => !_laid.TryGetValue(__instance, out int frame) || CardWait.MayAskPicture(frame, Time.frameCount);

        /// <summary>A card brings this one, which has its id.</summary>
        internal static void Brought(EnemyNetId puppet)
        {
            if (!puppet.gameObject.activeInHierarchy) _lying.Add(new Lying { Puppet = puppet });
        }

        private static void Tick()
        {
            List<EnemyNetId>? late = null;
            for (int i = _lying.Count - 1; i >= 0; i--)
            {
                var one = _lying[i];
                bool lies = one.Puppet != null && !one.Puppet.HostDead && !one.Puppet.gameObject.activeInHierarchy;
                if (lies && !one.Wait.IsLate(EnemyStateSync.NewestState(one.Puppet!.Id), EnemyStateSync.IsBusy(one.Puppet), Time.unscaledTime)) continue;
                _lying.RemoveAt(i);
                if (lies) (late ??= new List<EnemyNetId>()).Add(one.Puppet!);
            }
            if (late != null) Open(late, "it got up on the host");
        }

        /// <summary>The host's was hit, so it stands there. Not for one that lies there for another reason than its card.</summary>
        internal static void WasHit(int enemy)
        {
            int i = _lying.FindIndex(one => one.Puppet != null && one.Puppet.Id == enemy);
            if (i < 0) return;
            var puppet = _lying[i].Puppet;
            _lying.RemoveAt(i);
            if (!puppet.HostDead && !puppet.gameObject.activeInHierarchy) Open(new List<EnemyNetId> { puppet }, "it was hit on the host");
        }

        // The search through everything there is comes once for all of them. A super summoner's thirteen orbs opened in one frame, with 26 searches, and that frame was 127 ms
        // long (enemies-super-2 2026-12-29_16-59-54, 94.3 s).
        private static void Open(List<EnemyNetId> puppets, string why)
        {
            var cards = Object.FindObjectsOfType<Arcana>();
            var big = Object.FindObjectsOfType<MultiCard>();
            foreach (var puppet in puppets)
            {
                if (puppet == null) continue;
                Plugin.Log.LogInfo($"[EnemySync] the card of enemy {puppet.Id} opens now: {why}");
                var enemy = puppet.gameObject;
                foreach (var card in cards)
                    if (card.objRef == enemy && !card.flipPlayed) Flip(card);
                foreach (var card in big)
                    if (card.objRef == enemy) Summon(card);
                enemy.SetActive(true);
            }
        }

        // As the end of Arcana.Update.
        private static void Flip(Arcana card)
        {
            card.spawnPlayed = card.flipPlayed = true;
            var effect = card.animEffect;
            if (effect != null)
            {
                effect.ignoreAnimCheck = false;
                effect.PlayAnim("SummonEntity", 0f);
            }
            SoundManager.PlayAudioWithDistance("Teleport", (Vector2)card.transform.position, null, 24f, -1f, 1f, false);
            CameraController.ShakeCamera(1f, false);
        }

        // The cards of a big enemy: each shows its last picture, and none is laid out any more. As Card.Update.
        private static void Summon(MultiCard all)
        {
            all.enabled = false;
            foreach (var card in all.cards)
            {
                if (card == null || card.flipPlayed) continue;
                card.spawnPlayed = card.flipPlayed = true;
                var picture = card.anim;
                picture.speed = 1f;
                picture.Play("Summon", -1, 0f);
            }
        }
    }
}
