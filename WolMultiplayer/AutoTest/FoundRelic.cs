#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Host: this wizard finds a relic, as from the floor: with the notice and its sound here, as the guests show it. Seven tests did this by themselves, six without
    /// the notice, and the comparison heard a sound on the guests only (both-at-once 2026-12-28_18-33-46). PatchCheck (Scripted.cs) keeps it the only way.
    /// </summary>
    internal static class FoundRelic
    {
        internal static void Give(int slot, string id)
        {
            GameController.playerScripts[slot].inventory.AddItem(id, showNotice: true, ignoreMax: true);
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindItem, (byte)slot, w => w.Write(id));
        }

        /// <summary>
        /// Host: something falls to the floor, a relic and an arcana with their sound, as LootManager.DropItem and DropSkill do. ItemSpawner alone is silent on the host, and
        /// every guest who was there heard it (late-join-replay 2026-12-29_00-50-09, 13.5 s).
        /// </summary>
        internal static PickupItem Drop(ItemSpawner.PoolType kind, UnityEngine.Vector2 at, string id, bool flies)
        {
            var item = GameController.itemSpawner.SpawnItem(kind, at, flies, flies ? 1f : 0f, id, false, false, flies, false);
            if (kind == ItemSpawner.PoolType.SkillDrop) SoundManager.PlayAudio("DropSpell", 1f, false, -1f, -1f);
            if (kind == ItemSpawner.PoolType.ItemDrop) SoundManager.PlayAudio("DropItem", 1f, false, -1f, -1f);
            return item;
        }

        /// <summary>
        /// Host: of these relics of a test the wizard has this one, or none (""). One that it has already stays: guests hear a moment later that a relic is gone, so one taken
        /// and given anew in the same frame is refused there, without the notice and its sound (both-at-once 2026-12-28_21-33-24, 218.8 s).
        /// </summary>
        internal static void Only(int slot, string wanted, params string[] ofTheTest)
        {
            var inventory = GameController.playerScripts[slot].inventory;
            foreach (string id in ofTheTest)
                if (id != wanted && inventory.ContainsItem(id)) inventory.RemoveItem(id, true, false);
            if (wanted != "" && !inventory.ContainsItem(wanted)) Give(slot, wanted);
        }
    }
}
#endif
