using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Relics that count casts. ODIncreaseOnUse makes the signature stronger with each use. DamageUpWithDash makes everything
    // stronger with each dash (5 %, at most 15 %), until another arcana ends. A guest counts as soon as its own wizard casts,
    // also a cast that the host then refuses: such a use of the signature stayed counted until the run ended, and such a dash
    // until the next cast (relics-duel-15 of 2026-12-27, 144 s: a blow met the wizard on the host just before the dash). The
    // host decides the damage, so only the number in the relic's description was wrong. Now the host's count wins
    // (MsgType.SignatureBonus) once no cast can be on its way any more. In versus the game does not count the signature.
    [ModFeature]
    internal static class SignatureBonusSync
    {
        private const float SendSec = 1f, LookEverySec = 0.1f;

        private static readonly MethodInfo Bonus = AccessTools.PropertyGetter(typeof(ODIncreaseOnUse), "DamageModValue");
        private static readonly MethodInfo SetBonus = AccessTools.PropertySetter(typeof(ODIncreaseOnUse), "DamageModValue");
        private static readonly MethodInfo Add = AccessTools.Method(typeof(ODIncreaseOnUse), "ApplyDamageMod");
        private static readonly FieldInfo Signature = AccessTools.Field(typeof(ODIncreaseOnUse), "signatureSkill");
        private static readonly AccessTools.FieldRef<DamageUpWithDash, NumVarStatMod> DashBonus =
            AccessTools.FieldRefAccess<DamageUpWithDash, NumVarStatMod>("damageMod");

        // One for each relic of each wizard; times are unscaled.
        private struct Count
        {
            public float CastAt;            // it last counted a cast here
            public float Sent, SendAt;      // host
            public float Told, ToldAt;      // guest: the host's news
        }

        private static float _nextLook;
        private static readonly Count[,] _counts = new Count[NetManager.MaxSlots, SignatureBonus.Relics];

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.SignatureBonus, (from, data) => Hear(SignatureBonus.Read(data)));
            Pump.Add(664, "signature bonus", () => Tick());
            Forget();
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(ODIncreaseOnUse), "OnSkillUse"), postfix: new HarmonyMethod(typeof(SignatureBonusSync), nameof(UsePostfix)));
            h.Patch(AccessTools.Method(typeof(DamageUpWithDash), "OnSkillExit"), postfix: new HarmonyMethod(typeof(SignatureBonusSync), nameof(CastPostfix)));
        }

        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                for (int relic = 0; relic < SignatureBonus.Relics; relic++)
                    _counts[slot, relic] = new Count { CastAt = float.MinValue, ToldAt = float.MinValue };
        }

        private static void UsePostfix(ODIncreaseOnUse __instance, Player.SkillState __0)
        {
            if (__0 != null && __0.isUltimate) Counted(__instance.parentPlayer, SignatureBonus.Signature);
        }

        private static void CastPostfix(DamageUpWithDash __instance) => Counted(__instance.parentPlayer, SignatureBonus.Dashes);

        private static void Counted(Player? wizard, byte relic)
        {
            if (wizard != null && wizard.playerID >= 0 && wizard.playerID < NetManager.MaxSlots)
                _counts[wizard.playerID, relic].CastAt = Time.unscaledTime;
        }

        private static bool Counts => !LoadingScreen.loading && !RunRestore.Waiting;

        private static void Hear(SignatureBonus host)
        {
            if (NetManager.IsHost || host.Slot >= NetManager.MaxSlots) return;
            _counts[host.Slot, host.Relic].Told = host.Bonus;
            _counts[host.Slot, host.Relic].ToldAt = Time.unscaledTime;
        }

        private static void Tick()
        {
            if (!NetManager.IsConnected || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + LookEverySec;
            if (!Counts || GameController.activePlayers == null) return;
            foreach (Player wizard in GameController.activePlayers)
            {
                if (wizard == null || wizard.playerID < 0 || wizard.playerID >= NetManager.MaxSlots || wizard.inventory == null) continue;
                foreach (Item item in wizard.inventory.itemDict.Values)
                {
                    Compare(wizard.playerID, item);
                    Inventory? parts = RunRestore.PartsOf(item);
                    if (parts == null) continue;
                    foreach (Item part in parts.itemDict.Values) Compare(wizard.playerID, part);
                }
            }
        }

        private static void Compare(int slot, Item item)
        {
            var signature = item as ODIncreaseOnUse;
            var dashes = item as DamageUpWithDash;
            if (signature == null && dashes == null) return;
            byte relic = signature != null ? SignatureBonus.Signature : SignatureBonus.Dashes;
            float here = signature != null ? BonusOf(signature) : BonusOf(dashes!), now = Time.unscaledTime;
            var count = _counts[slot, relic];
            if (NetManager.IsHost)
            {
                if (now < count.SendAt && !SignatureBonus.Differs(here, count.Sent)) return;
                _counts[slot, relic].Sent = here;
                _counts[slot, relic].SendAt = now + SendSec;
                NetManager.SendMsg(MsgType.SignatureBonus, new SignatureBonus { Slot = (byte)slot, Relic = relic, Bonus = here }.Write());
                return;
            }
            if (!SignatureBonus.HostCounts(here, count.Told, now - count.CastAt, now - count.ToldAt)) return;
            if (signature != null) Take(signature, here, count.Told);
            else DashBonus(dashes!).modValue = count.Told;
            Plugin.Log.LogInfo($"[Relic] {item.ID} of P{slot}: {here:F2} here, {count.Told:F2} on the host, which counts");
        }

        private static void Take(ODIncreaseOnUse relic, float here, float host)
        {
            object signature = Signature.GetValue(relic);
            // The game takes the old bonus off the arcana and puts the new one on. Before the first use there is none to change.
            if (signature != null) Add.Invoke(relic, new[] { true, signature, host - here });
            else SetBonus.Invoke(relic, new object[] { host });
        }

        internal static float BonusOf(ODIncreaseOnUse relic) => (float)Bonus.Invoke(relic, null);
        internal static float BonusOf(DamageUpWithDash relic) => DashBonus(relic).modValue;

#if DEBUG
        /// <summary>The relic itself, also as a part of a group relic.</summary>
        internal static T? RelicOf<T>(Player? wizard) where T : Item
        {
            if (wizard == null || wizard.inventory == null) return null;
            foreach (Item relic in wizard.inventory.itemDict.Values)
            {
                if (relic is T found) return found;
                Inventory? parts = RunRestore.PartsOf(relic);
                if (parts == null) continue;
                foreach (Item part in parts.itemDict.Values)
                    if (part is T inside) return inside;
            }
            return null;
        }
#endif
    }
}
