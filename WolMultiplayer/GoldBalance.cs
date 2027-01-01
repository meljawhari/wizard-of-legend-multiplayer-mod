using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Everybody shares one purse, and the host's counts. Guests get each gain and price from the host, but some
    // relics change the purse by themselves on every screen: one turns a share of the wizard's health into gold,
    // and that health can differ for a moment. So once the host's purse has settled, it also says what is in it,
    // and again from time to time, for a guest whose purse alone has changed (Network/PurseWord.cs).
    // The debt of the loan relic goes with it: it grows by a share at each floor, on every screen by itself.
    [ModFeature]
    internal static class GoldBalance
    {
        private static readonly MethodInfo Announce = AccessTools.Method(typeof(Wallet), "AnnounceDepositEvent");
        private static readonly PurseWord _word = new PurseWord();
        private static bool _early; // guest: came while this screen was loading
        private static int _earlyGold, _earlyDebt;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(663, "gold balance", () => Tick());

        private static void OnSessionEnd()
        {
            _word.Clear();
            _early = false;
        }

        /// <summary>Host: a guest's purse has changed and the host's has not.</summary>
        internal static void TellAgain() => _word.TellAgain();

        private static void Tick()
        {
            if (_early && !LoadingScreen.loading) Apply(_earlyGold, _earlyDebt, false);
            // Not HostsSession alone: it stays true until the title screen, and the session has ended before (host-leaves 2026-12-29_16-05-16).
            if (!NetManager.IsConnected && (!NetManager.HostsSession || NetManager.State == ConnectionState.Idle) || Player.goldWallet == null) return;
            float now = Time.unscaledTime;
            int gold = Player.goldWallet.balance, debt = Player.goldDebtWallet.balance;
            _word.See(gold, debt, LoadingScreen.loading, now);
            if (!NetManager.IsHost || !NetManager.HostsSession || !_word.Tells(now, out bool repeated)) return;
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindBalance, 0, w => { w.Write(gold); w.Write(debt); w.Write(repeated); });
        }

        // Guest. It comes in order with the gains and prices, so all of the host's are in the purse by now.
        internal static void Apply(int onHost, int debtOnHost, bool repeated)
        {
            if (NetManager.IsHost || onHost < 0 || debtOnHost < 0) return;
            if (repeated && (_early || LoadingScreen.loading || !_word.Takes(true, Time.unscaledTime))) return;
            var purse = Player.goldWallet;
            _early = purse == null || LoadingScreen.loading;
            _earlyGold = onHost;
            _earlyDebt = debtOnHost;
            if (_early) return;
            var owed = Player.goldDebtWallet;
            if (owed.balance != debtOnHost)
            {
                Plugin.Log.LogInfo($"[Loot] The debt was {owed.balance} here, on the host {debtOnHost}");
                if (owed.balance > debtOnHost) owed.Withdraw(owed.balance - debtOnHost); // the loan relic goes when nothing is left
                else owed.balance = debtOnHost;
            }
            if (purse!.balance == onHost) return;
            Plugin.Log.LogInfo($"[Loot] The purse had {purse.balance} gold here, on the host {onHost}");
            int more = onHost - purse.balance;
            if (more < 0) purse.Withdraw(-more);
            else
            {
                // Not Deposit: a relic that adds to each gain would add to this too.
                purse.balance = onHost;
                Announce.Invoke(purse, new object[] { more });
            }
        }
    }
}
