using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Button prompts and item descriptions are for the player whose wizard stands there. The game
    // shows them for any wizard, because in local co-op all players look at one screen. In a session
    // only the own wizard brings them up. Who stands where is left alone: the host needs it to let
    // the others buy, pick up and leave.
    [ModFeature]
    internal static class OwnPrompts
    {

        // For what somebody else touches. The game fetches a prompt on every touch, and its pool gives them out in
        // turn: soon the one that the own wizard is looking at, which then goes to the other's shelf and vanishes.
        private static OverheadPrompt? _spare;

        private static bool _othersTouch; // inside the trigger method of a thing somebody else touches

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () =>
            {
                // The host reads the others' presses here, so these methods must run for every wizard.
                foreach (Type shared in new[]
                         { typeof(StoreItem), typeof(ItemDrop), typeof(SkillDrop), typeof(NextLevelLoader), typeof(MiniBossActivationCircle) })
                    h.Patch(AccessTools.Method(shared, nameof(MiniBossActivationCircle.OnTriggerStay2D)),
                        prefix: Of(nameof(TouchPrefix)), finalizer: Of(nameof(TouchFinalizer)));
            };
            yield return () =>
            {
                // These two listen only to the wizard who came first.
                foreach (Type first in new[] { typeof(NextLevelLoader), typeof(MiniBossActivationCircle) })
                {
                    h.Patch(AccessTools.Method(first, nameof(MiniBossActivationCircle.OnTriggerStay2D)), prefix: Of(nameof(OwnFirstPrefix)));
                    h.Patch(AccessTools.Method(first, nameof(MiniBossActivationCircle.Update)), prefix: Of(nameof(AnyPressPrefix)));
                }
            };
            yield return () =>
            {
                // Each player uses these on the own screen only (NpcOwnershipPatch), but another wizard
                // would show the prompt and keep the own one from using them.
                foreach (Type own in new[]
                         { typeof(SpellBookNpc), typeof(LoadoutNpc), typeof(WardrobeNpc), typeof(MimicNpc), typeof(TrophyShelf) })
                    h.Patch(AccessTools.Method(own, nameof(TrophyShelf.OnTriggerStay2D)),
                        prefix: new HarmonyMethod(typeof(NpcOwnershipPatch), nameof(NpcOwnershipPatch.NpcTriggerPrefix)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(OverheadPrompt), nameof(OverheadPrompt.DisplayPrompt)), prefix: Of(nameof(DisplayPrefix)));
                h.Patch(AccessTools.Method(typeof(StoreItem), nameof(StoreItem.ToggleItemInfo)), prefix: Of(nameof(ItemInfoPrefix)));
                h.Patch(AccessTools.Method(typeof(StoreItem), nameof(StoreItem.RemoveShopper)), postfix: Of(nameof(RemoveShopperPostfix)));
            };
        }

        private static HarmonyMethod Of(string name) => new HarmonyMethod(typeof(OwnPrompts), name);

        private static bool IsOther(Player? wizard) =>
            NetManager.SessionActive && wizard != null && wizard.playerID != InputCapture.LocalSlot;

        private static void TouchPrefix(MonoBehaviour __instance, Collider2D __0)
        {
            Transform body = __0.transform.parent;
            _othersTouch = body != null && IsOther(body.GetComponent<Player>());
            if (!_othersTouch) return;
            if (PromptOf(__instance) != null) return; // the own wizard's
            if (_spare == null) _spare = UnityEngine.Object.Instantiate(OverheadPrompt.Prefab).GetComponentInChildren<OverheadPrompt>(true); // it switches itself off as it wakes
            SetPrompt(__instance, _spare);
        }

        private static void TouchFinalizer(MonoBehaviour __instance)
        {
            if (!_othersTouch) return;
            _othersTouch = false;
            if (ReferenceEquals(PromptOf(__instance), _spare)) SetPrompt(__instance, null);
        }

        // The five classes each have a field of their own for it.
        private static OverheadPrompt? PromptOf(MonoBehaviour thing) => thing switch
        {
            StoreItem shelf => shelf.overHeadPrompt,
            PickupItem drop => drop.overHeadPrompt,
            NextLevelLoader exit => exit.overHeadPrompt,
            _ => ((MiniBossActivationCircle)thing).overHeadPrompt
        };

        private static void SetPrompt(MonoBehaviour thing, OverheadPrompt? prompt)
        {
            switch (thing)
            {
                case StoreItem shelf: shelf.overHeadPrompt = prompt; break;
                case PickupItem drop: drop.overHeadPrompt = prompt; break;
                case NextLevelLoader exit: exit.overHeadPrompt = prompt; break;
                default: ((MiniBossActivationCircle)thing).overHeadPrompt = prompt; break;
            }
        }

        private const float UseReach = 2f; // the game lets go of a wizard who is further away

        private static bool CanUse(Player? wizard) => wizard != null && !wizard.IsDead && wizard.IsAvailable;

        private static bool Used(MonoBehaviour thing) => thing is MiniBossActivationCircle circle
            ? SurvivalRoomSync.Called(circle)
            : ((NextLevelLoader)thing).portalEntered;

        // The own wizard takes the place of a friend who came first, so the game shows the prompt here.
        private static void OwnFirstPrefix(MonoBehaviour __instance, Collider2D __0, ref Player? ___player)
        {
            if (___player == null || !IsOther(___player)) return;
            Player? wizard = Player.CheckForPlayer(__0);
            if (CanUse(wizard) && !IsOther(wizard) && !Used(__instance)) ___player = null;
        }

        // Host: whoever stands there and presses Interact is the one the game asks right after this.
        private static void AnyPressPrefix(MonoBehaviour __instance, ref Player? ___player)
        {
            if (!NetManager.HostsSession || ___player == null || Used(__instance)) return;
            foreach (Player wizard in GameController.activePlayers)
            {
                if (!CanUse(wizard) || wizard.inputDevice == null
                    || Vector2.Distance(wizard.transform.position, __instance.transform.position) > UseReach
                    || !wizard.inputDevice.GetButtonDown("Interact")) continue;
                ___player = wizard;
                return;
            }
        }

        // Also the prompts above a wizard's own head: a charged arcana, getting up again.
        private static bool DisplayPrefix(Transform ___targetTransform) =>
            !_othersTouch && !(NetManager.SessionActive && ___targetTransform != null && IsOther(___targetTransform.GetComponent<Player>()));

        private static void ItemInfoPrefix(StoreItem __instance, ref bool __0)
        {
            if (__0 && NetManager.SessionActive && !OwnShops(__instance)) __0 = false;
        }

        // The game takes the description away when the last shopper leaves.
        private static void RemoveShopperPostfix(StoreItem __instance, Player __0)
        {
            if (!NetManager.SessionActive || __0 == null || IsOther(__0)) return;
            __instance.CurrentOverheadPrompt = null;
            __instance.ToggleItemInfo(false);
        }

        private static bool OwnShops(StoreItem shelf)
        {
            foreach (Player shopper in shelf.shoppers)
                if (shopper != null && !IsOther(shopper)) return true;
            return false;
        }

#if DEBUG
        // An exit or a guardian's circle.
        internal static bool Shows(MonoBehaviour thing)
        {
            var prompt = PromptOf(thing);
            return prompt != null && prompt.gameObject.activeSelf;
        }

        internal static bool Shows(StoreItem shelf)
        {
            var box = shelf.infoBoxObj;
            return box != null ? box.activeSelf : shelf.itemText != null && shelf.itemText.enabled;
        }

        // For the scenarios: a description or prompt on this screen that is not for the own wizard.
        internal static string? Wrong()
        {
            foreach (StoreItem shelf in UnityEngine.Object.FindObjectsOfType<StoreItem>())
                if (Shows(shelf) && !OwnShops(shelf)) return $"description of {shelf.name}, which the own wizard does not look at";
            Player[] wizards = GameController.playerScripts;
            int own = InputCapture.LocalSlot;
            if (wizards == null || own >= wizards.Length || wizards[own] == null) return null;
            foreach (OverheadPrompt prompt in UnityEngine.Object.FindObjectsOfType<OverheadPrompt>())
            {
                var target = prompt.targetTransform;
                if (target == null) continue;
                if (target.GetComponent<Ghost>() != null) continue; // SpectatePatch
                float away = Vector2.Distance(target.position, wizards[own].transform.position);
                if (IsOther(target.GetComponent<Player>()) || away > PromptReach)
                    return $"button prompt at {target.name}, {away:F1} from the own wizard";
            }
            return null;
        }

        /// <summary>Whether a prompt above this wizard's head would be seen here.</summary>
        internal static bool ComesUpOver(Player wizard)
        {
            GameObject made = UnityEngine.Object.Instantiate(OverheadPrompt.Prefab);
            var prompt = made.GetComponentInChildren<OverheadPrompt>(true); // it switches itself off as it is made
            prompt.Initialize(wizard.transform, ChaosInputDevice.InputScheme.Keyboard, 0f, 0f);
            prompt.DisplayPrompt("Interact", false, true);
            bool shown = prompt.gameObject.activeSelf;
            made.SetActive(false);
            UnityEngine.Object.Destroy(made);
            return shown;
        }

        private const float PromptReach = 5f; // the largest trigger of the game's things, with room to spare
#endif
    }
}
