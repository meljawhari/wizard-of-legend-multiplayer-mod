using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The relic that puts up a new potion where one has sold (HealRestock) does so with a few sparkles. Purchases for gold run on the host only, and the shelf that a guest sees keeps its potion:
    // nothing changed there, so nothing was told, and no guest saw the sparkles (store-stock 2026-12-30_21-08-39, 37.7 s).
    // The host's word about the purchase says whether a new one came (PickupSyncPatch.KindStoreBuy).
    [ModFeature]
    internal static class PotionBack
    {
        private const int Sparkles = 5; // as in HealRestock.OnBuyEvent
        private static bool _came; // host: with the purchase that runs now

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.Method(typeof(HealRestock), nameof(HealRestock.OnBuyEvent)), postfix: new HarmonyMethod(typeof(PotionBack), nameof(After)));

        // Also after SharedRelics.PotionOnce has kept a second wizard's relic from it: that one has made none in this place.
        private static void After(HealStoreItem __0, HealStoreItem ___newHealItem)
        {
            if (NetManager.IsHost && __0 != null && ___newHealItem != null && ___newHealItem != __0 && ___newHealItem.transform.position == __0.transform.position) _came = true;
        }

        private static void OnSessionEnd() => _came = false;

        internal static void Begins() => _came = false;

        /// <summary>Host: whether a new potion stands where the one stood that has just been sold.</summary>
        internal static bool TakeCame()
        {
            bool came = _came;
            _came = false;
            return came;
        }

        /// <summary>Guest: only a seller's potion comes back.</summary>
        internal static void Show(Player? buyer)
        {
            if (buyer == null) return;
            var shelf = ShopSounds.ShelfNear(buyer, float.MaxValue, one => one is HealStoreItem && one.parentNpc != null);
            if (shelf != null) PoolManager.GetPoolItem<ParticleEffect>("SparkleAura").Emit(Sparkles, shelf.transform.position, null, null, 0f, null, null);
        }
    }
}
