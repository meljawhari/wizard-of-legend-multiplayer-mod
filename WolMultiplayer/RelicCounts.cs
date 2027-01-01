using System;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What relics collect during a run (health for each blow taken, damage for each defeated enemy, guards that are left ...), and the level of the outfit that grows with
    // defeated enemies. Every screen counts for itself, by the hits, heals and deaths that it shows. A guest that once counted one more or one less, or whose wizard took a blow while it
    // was loading, had another maximum health, armour or damage than on the host for the rest of the run: only who joined was told (RunRestore).
    // Now the host says each of them half a second after a change and every 10 s again (RelicCount 0x66). A guest takes it only if its own has not changed for 3 s:
    // it may have counted what the host has yet to hear of, or the other way round. The same clock as for the shared purse (PurseWord).
    // Not here: what has a word of its own (RelicMemory.HasItsOwnWord).
    [ModFeature]
    internal static class RelicCounts
    {
        private const float LookEverySec = 0.25f;
        private static readonly ToldAgain _counts = new ToldAgain();
        private static readonly System.Collections.Generic.Dictionary<string, string> _said = new System.Collections.Generic.Dictionary<string, string>(); // guest: the host's last word of each
        private static float _nextLook;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.RelicCount, (from, data) => Hear(RelicCount.Read(data)));
            Pump.Add(665, "relic counts", () => Tick());
        }

        private static void OnSessionEnd()
        {
            _counts.Clear();
            _said.Clear();
            _nextLook = 0f;
        }

        private static bool Loading => LoadingScreen.loading || RunRestore.Waiting;

        private static string KeyOf(int slot, string relic) => slot + "/" + relic;

        private static void Tick()
        {
            float now = Time.unscaledTime;
            if (!NetManager.IsConnected || now < _nextLook || GameController.playerScripts == null) return;
            _nextLook = now + LookEverySec;
            _counts.BeginRound();
            for (int slot = 0; slot < NetManager.MaxSlots && slot < GameController.playerScripts.Length; slot++)
            {
                Player? wizard = GameController.playerScripts[slot];
                if (wizard == null || wizard.inventory == null || !SessionLoadout.HasStarted(wizard)) continue;
                if (wizard.equippedOutfit != null && OwnOutfit.LevelOf(wizard) is float) Look(wizard, slot, RelicCount.Outfit, null, now);
                foreach (Item relic in wizard.inventory.itemDict.Values)
                {
                    if (RelicMemory.Remembers(relic)) Look(wizard, slot, relic.ID, relic, now);
                    Inventory? parts = RunRestore.PartsOf(relic);
                    if (parts == null) continue;
                    foreach (Item part in parts.itemDict.Values)
                        if (RelicMemory.Remembers(part)) Look(wizard, slot, part.ID, part, now);
                }
            }
            _counts.EndRound();
        }

        private static void Look(Player wizard, int slot, string id, Item? relic, float now)
        {
            string key = KeyOf(slot, id), memory = MemoryOf(wizard, relic);
            _counts.See(key, memory, Loading, now);
            if (NetManager.IsHost && _counts.Tells(key, now))
                NetManager.SendMsg(MsgType.RelicCount, new RelicCount { Slot = (byte)slot, Relic = id, Memory = memory }.Write());
        }

        // relic: null = the outfit.
        private static string MemoryOf(Player wizard, Item? relic) => relic != null ? RelicMemory.Of(relic, wizard.playerID)
            : OwnOutfit.LevelOf(wizard) is float level ? level.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "";

        /// <summary>Guest: this relic had gone on this screen alone and was put on again, with what it had as the host's list of relics was made. It goes on with the host's last word.</summary>
        internal static void GivenBack(Player wizard, string id)
        {
            if (!_said.TryGetValue(KeyOf(wizard.playerID, id), out string memory)) return;
            Item? relic = RelicStrikes.RelicOf(wizard, id);
            if (relic != null && RelicMemory.Remembers(relic) && !RelicCount.Same(RelicMemory.Of(relic, wizard.playerID), memory)) RelicMemory.PutRight(relic, wizard.playerID, memory);
        }

        private static void Hear(RelicCount host)
        {
            if (!NetManager.IsHost && host.Slot < NetManager.MaxSlots && LootManager.completeItemDict.ContainsKey(host.Relic)) _said[KeyOf(host.Slot, host.Relic)] = host.Memory;
            Player? wizard = GameController.playerScripts != null && host.Slot < GameController.playerScripts.Length ? GameController.playerScripts[host.Slot] : null;
            if (NetManager.IsHost || Loading || wizard == null || wizard.equippedOutfit == null || !SessionLoadout.HasStarted(wizard)) return;
            Item? relic = host.Relic == RelicCount.Outfit ? null : RelicStrikes.RelicOf(wizard, host.Relic);
            if (host.Relic != RelicCount.Outfit && (relic == null || !RelicMemory.Remembers(relic))) return; // the list of relics says so soon
            string here = MemoryOf(wizard, relic);
            if (RelicCount.Same(here, host.Memory) || !_counts.Takes(KeyOf(host.Slot, host.Relic), here, Time.unscaledTime)) return;
            if (relic != null) RelicMemory.PutRight(relic, host.Slot, host.Memory);
            else if (float.TryParse(host.Memory, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float level)) OwnOutfit.SetLevel(wizard, level);
            Plugin.Log.LogInfo($"[Relic] {(relic != null ? relic.ID : "the outfit")} of P{host.Slot}: {here} here, {ThrottledLog.Printable(host.Memory, RelicCount.LongestMemory)} on the host, which counts");
        }

#if DEBUG
        /// <summary>What a relic of this wizard has collected here, for tests.</summary>
        internal static string Of(Player wizard, string id) => RelicStrikes.RelicOf(wizard, id) is Item relic ? RelicMemory.Of(relic, wizard.playerID) : "no relic";
#endif
    }
}
