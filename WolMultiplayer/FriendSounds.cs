using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game plays most sounds by their distance from the middle of the screen, but not what a wizard hears of itself: a
    // heal, a coin, a potion, ice, its overdrive. At one computer everybody is on one screen, so nobody notices. Here the others
    // may be at the far end of the floor, and their coins and heals sounded as if they were one's own. So these sounds of
    // another wizard go by the distance too, as its spells do. The own wizard's stay as they are.
    [ModFeature]
    internal static class FriendSounds
    {
        private const float Reach = 24f; // SoundManager.standardMaxDistance

        // Whose sound it is now, if it is somebody else's.
        private static Transform? _other;

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(FriendSounds), name);
            var parts = new List<Action>
            {
                () =>
                {
                    h.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayAudio)), prefix: Own(nameof(ByDistance)));
                }
            };

            void Of(string prefix, Type type, params string[] names)
            {
                foreach (string each in names)
                {
                    string name = each;
                    parts.Add(() =>
                    {
                        var methods = AccessTools.GetDeclaredMethods(type).FindAll(m => m.Name == name);
                        if (methods.Count == 0) throw new MissingMethodException(type.Name, name);
                        foreach (var method in methods) h.Patch(method, prefix: Own(prefix), finalizer: Own(nameof(Over)));
                    });
                }
            }
            Of(nameof(OfWizard), typeof(Player), nameof(Player.ForceOverdriveExpire), nameof(Player.HandleOverdrive), nameof(Player.HandleHealthRegen), nameof(Player.PickUpSkill), nameof(Player.RemoveSkill), nameof(Player.ShowEmote));
            Of(nameof(OfState), typeof(Player.DeadState), nameof(Player.DeadState.HandleResurrect));
            Of(nameof(OfState), typeof(Player.PlayerFrozenState), nameof(Player.PlayerFrozenState.OnEnter), nameof(Player.PlayerFrozenState.Update));
            Of(nameof(OfState), typeof(Player.UseFrostSurf), nameof(Player.UseFrostSurf.OnLanding));
            Of(nameof(OfState), typeof(Player.ChargeState), nameof(Player.ChargeState.OnEnter));
            Of(nameof(OfState), typeof(Player.ShootEarthShotgun), nameof(Player.ShootEarthShotgun.ShootShotgun));
            Of(nameof(OfState), typeof(Player.ShootLaserBeamState), nameof(Player.ShootLaserBeamState.OnEnter));
            Of(nameof(OfState), typeof(Player.UseFrostPunch), nameof(Player.UseFrostPunch.OnEnter));
            Of(nameof(OfHealth), typeof(Health), nameof(Health.RestoreHealth), "set_CurrentShieldValue");
            Of(nameof(OfInventory), typeof(Inventory), nameof(Inventory.AddItem));
            Of(nameof(OfOverdrive), typeof(OverdriveEffects), nameof(OverdriveEffects.Burst));
            Of(nameof(OfDash), typeof(JustFrameDashListener), nameof(JustFrameDashListener.Update));
            Of(nameof(OfRelic), typeof(RainbowTrail), nameof(RainbowTrail.Activate));
            Of(nameof(OfRelic), typeof(UnicornMask), nameof(UnicornMask.Activate));
            Of(nameof(OfRelic), typeof(HealOnStartZeroGold), nameof(HealOnStartZeroGold.OnLoadComplete));
            Of(nameof(OfRelic), typeof(GoldOnKillStreak), nameof(GoldOnKillStreak.HandleKillEvent));
            Of(nameof(OfTouch), typeof(Gold), nameof(Gold.OnTriggerStay2D));
            Of(nameof(OfTouch), typeof(Platinum), nameof(Platinum.OnTriggerStay2D));
            Of(nameof(OfTouch), typeof(ManaPowerup), nameof(ManaPowerup.OnTriggerStay2D));
            Of(nameof(OfTouch), typeof(HealthPowerup), nameof(HealthPowerup.OnTriggerEnter2D));
            Of(nameof(OfGhost), typeof(SoulPowerup), nameof(SoulPowerup.OnTriggerStay2D));
            Of(nameof(OfTouch), typeof(OverdriveRegenZone), nameof(OverdriveRegenZone.OnTriggerEnter2D));
            Of(nameof(OfKeeper), typeof(MecanimEvents), nameof(MecanimEvents.PlayAudio));
            foreach (var shelf in new[] { typeof(StoreItem), typeof(ItemStoreItem), typeof(SkillStoreItem), typeof(HealStoreItem) })
                Of(nameof(OfBuyer), shelf, nameof(StoreItem.Buy));
            Of(nameof(OfBuyer), typeof(FreePurchaseChance), nameof(FreePurchaseChance.OnBuyEvent)); // the horn; guests play it without the purchase (FreePurchase.Show)
            return parts;
        }

        /// <summary>For a sound that the mod plays in the game's place.</summary>
        internal static void Play(string name, Player? wizard, float volume = -1f)
        {
            var before = _other;
            Begin(wizard);
            try { SoundManager.PlayAudio(name, 1f, false, -1f, volume); }
            finally { _other = before; }
        }

        internal static void Play(string name, Ghost ghost)
        {
            var before = _other;
            Begin(ghost);
            try { SoundManager.PlayAudio(name, 1f, false, -1f, -1f); }
            finally { _other = before; }
        }

        /// <summary>For what somebody else makes this thing do.</summary>
        internal static void Play(string name, Transform thing)
        {
            var before = _other;
            _other = NetManager.SessionActive ? thing : null;
            try { SoundManager.PlayAudio(name, 1f, false, -1f, -1f); }
            finally { _other = before; }
        }

        private static void Begin(Player? wizard) =>
            _other = NetManager.SessionActive && wizard != null && wizard.playerID != InputCapture.LocalSlot ? wizard.transform : null;

        private static void Begin(Ghost? ghost)
        {
            Begin(ghost != null ? ghost.parentPlayer : null);
            if (_other != null) _other = ghost!.transform;
        }

        // __state: whose sounds it was before, so that one of these methods can call another.
        private static void OfWizard(Player __instance, out Transform? __state)
        {
            __state = _other;
            Begin(__instance);
        }

        private static void OfState(object __instance, out Transform? __state)
        {
            __state = _other;
            Begin(__instance is State<Player> own ? own.parent : __instance is State<Entity> any ? any.parent as Player : null);
        }

        private static void OfHealth(Player ___playerEntity, out Transform? __state)
        {
            __state = _other;
            Begin(___playerEntity);
        }

        private static void OfInventory(Entity ___parentEntity, out Transform? __state)
        {
            __state = _other;
            Begin(___parentEntity as Player);
        }

        private static void OfOverdrive(OverdriveEffects __instance, out Transform? __state)
        {
            __state = _other;
            if (!NetManager.SessionActive) return; // the search below is only for playing together
            Begin(__instance.GetComponentInParent<Player>());
        }

        private static void OfDash(Player ___player, out Transform? __state)
        {
            __state = _other;
            Begin(___player);
        }

        private static void OfRelic(Item __instance, out Transform? __state)
        {
            __state = _other;
            if (!NetManager.SessionActive) return; // the search below is only for playing together
            Begin(__instance.SetParentAsPlayer() ? __instance.parentPlayer : null);
        }

        private static void OfTouch(Collider2D __0, out Transform? __state)
        {
            __state = _other;
            if (!NetManager.SessionActive) return; // the search below is only for playing together
            Begin(PickupSyncPatch.CollectorFromCollider(__0));
        }

        // A ghost is heard from where it floats, not from where its wizard lies.
        private static void OfGhost(Collider2D __0, out Transform? __state)
        {
            __state = _other;
            if (!NetManager.SessionActive) return; // the search below is only for playing together
            Begin(__0.GetComponentInParent<Ghost>());
        }

        // The wardrobe's doors, for example, that open for a friend (RoomKeepers).
        private static void OfKeeper(MecanimEvents __instance, out Transform? __state)
        {
            __state = _other;
            if (!NetManager.SessionActive) return; // the search below is only for playing together
            var npc = __instance.GetComponentInParent<Npc>();
            if (npc != null && RoomKeepers.IsFriends(npc)) _other = npc.transform;
        }

        private static void OfBuyer(Player __0, out Transform? __state)
        {
            __state = _other;
            Begin(__0);
        }

        private static void Over(Transform? __state) => _other = __state;

        // What already goes by the distance has a volume below 1. As the game does it: too far away is not played at all, and in a
        // boss room everything is heard.
        private static bool ByDistance(string __0, ref float __4, ref AudioSource? __result)
        {
            ShopSounds.Played(__0);
            if (_other == null || SoundManager.inBossScene || (__4 >= 0f && __4 < 1f)) return true;
            float heard = SoundManager.GetPercentageVolume(_other, Reach);
            if (heard <= 0f)
            {
#if DEBUG
                Diagnostics.SoundRecorder.TooFar(__0, _other.position);
#endif
                __result = null;
                return false;
            }
            __4 = __4 < 0f ? heard : __4 * heard;
            return true;
        }

#if DEBUG
        /// <summary>Where the sound comes from that is being played: another wizard's place. Null: no wizard's, or the own.</summary>
        internal static Vector2? Place => _other != null ? (Vector2?)_other.position : null;
#endif
    }
}
