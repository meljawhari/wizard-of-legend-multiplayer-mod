using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A relic sometimes gives a purchase for nothing, with confetti, a pop and a horn over the buyer. Purchases for gold run
    // on the host only, so a guest whose purchase was free saw and heard nothing of it, and none of the others did.
    // The host's word about a purchase says whether it was (PickupSyncPatch.KindStoreBuy), and guests play the game's own show.
    [ModFeature]
    internal static class FreePurchase
    {
        private static readonly AccessTools.FieldRef<float> Chance =
            AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(FreePurchaseChance), "activateChance"));
        private static readonly System.Reflection.MethodInfo OnBuy = AccessTools.Method(typeof(FreePurchaseChance), "OnBuyEvent");
        private static bool _wasFree; // host: the purchase that runs now

        private static void Patch(Harmony h) =>
            h.Patch(OnBuy,
                prefix: new HarmonyMethod(typeof(FreePurchase), nameof(Before)), postfix: new HarmonyMethod(typeof(FreePurchase), nameof(After)));

        private static void Before(int __2, out int __state) => __state = __2;

        private static void After(int __2, int __state)
        {
            if (__state > 0 && __2 == 0) _wasFree = true;
        }

        internal static void Begins() => _wasFree = false;

        /// <summary>Host: whether the relic paid for the purchase that has just been made.</summary>
        internal static bool TakeWasFree()
        {
            bool free = _wasFree;
            _wasFree = false;
            return free;
        }

        internal static void Show(Player? buyer)
        {
            if (buyer == null || !(LootManager.completeItemDict.TryGetValue(FreePurchaseChance.staticID, out Item item) && item is FreePurchaseChance relic)) return;
            float chance = Chance();
            Chance() = 2f; // the host has rolled
            try { OnBuy.Invoke(relic, new object?[] { buyer, null, 1 }); }
            finally { Chance() = chance; }
#if DEBUG
            Shown++;
#endif
        }

#if DEBUG
        internal static int Shown { get; private set; }
#endif
    }
}
