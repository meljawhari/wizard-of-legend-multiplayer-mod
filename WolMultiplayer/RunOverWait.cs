using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The summary after a run, for a guest. The host decides where everybody goes next, so a guest
    // who confirms keeps the summary and reads "Waiting for the host" on it; the summary closes when
    // the host moves on. On the host only its own buttons count, although a guest's presses reach it
    // too. Meanwhile Cancel still goes to the title screen, which leaves the session,
    // and the pause menu opens, which the game otherwise refuses once everyone is dead.
    [ModFeature]
    internal static class RunOverWait
    {
        internal const string WaitingText = "Waiting for the host";

        private static readonly FieldInfo Stats = AccessTools.Field(typeof(DeathSummaryUI), "stats");
        private static readonly FieldInfo ConfirmImage = AccessTools.Field(typeof(DeathSummaryUI), "confirmButtonImage");
        private static readonly FieldInfo TitleLine = AccessTools.Field(typeof(DeathSummaryUI), "statTopDivider");

        private static bool _open;             // a guest's summary
        private static string? _confirmText;   // the game's own words, while ours are shown
        private static Vector2 _confirmPlace;  // and where they stand

        internal static bool Waiting => _confirmText != null;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(AccessTools.Inner(typeof(DeathSummaryUI), "<ShowDeathSummary>c__Iterator0"), "MoveNext"),
                transpiler: new HarmonyMethod(typeof(RunOverWait), nameof(SummaryTranspiler)));
            h.Patch(AccessTools.Method(typeof(GameController), "Update"),
                transpiler: new HarmonyMethod(typeof(RunOverWait), nameof(PauseTranspiler)));
            h.Patch(AccessTools.Method(typeof(DeathSummaryUI), "Activate"),
                prefix: new HarmonyMethod(typeof(RunOverWait), nameof(BeforeSummary)));
            h.Patch(AccessTools.Method(typeof(GameController), "LoadLevel"),
                prefix: new HarmonyMethod(typeof(RunOverWait), nameof(BeforeLoad)));
        }

        private static void BeforeSummary()
        {
            // Also when the connection has just ended: the title screen that follows closes it.
            _open = NetManager.SessionActive && !NetManager.HostsSession;
            if (NetManager.IsConnected) PutMenuAbove();
        }

        // Alone, the game never shows the pause menu and the summary together. Online a guest may open
        // the menu here, and the world does not wait for a host who has it open when the run ends.
        private static void PutMenuAbove()
        {
            Transform menu = GameUI.pauseMenu.transform, summary = GameUI.deathSummary.transform;
            if (menu.GetSiblingIndex() > summary.GetSiblingIndex()) return;
            menu.SetSiblingIndex(summary.GetSiblingIndex());
            Plugin.Log.LogInfo("[Run] The pause menu was below the run summary; it is above it now");
        }

        // The host moves on, or the session is over: close the summary wherever it is, as the game
        // does after a choice.
        private static void BeforeLoad()
        {
            if (!_open) return;
            _open = false;
            DeathSummaryUI summary = GameUI.deathSummary;
            summary.StopAllCoroutines();
            if (Waiting)
            {
                Text label = ConfirmLabel();
                label.text = _confirmText;
                label.rectTransform.anchoredPosition = _confirmPlace;
                _confirmText = null;
            }
            AccessTools.Method(typeof(DeathSummaryUI), "Deactivate").Invoke(summary, new object[] { 1f });
            AccessTools.Method(typeof(DeathSummaryUI), "ResetStats").Invoke(summary, null);
            foreach (object build in (Array)AccessTools.Field(typeof(DeathSummaryUI), "playerRefs").GetValue(summary))
                Traverse.Create(build).Method("SetVisible", false).GetValue();
            GameController.ClearLevelStats(true);
        }

        private static IEnumerable<CodeInstruction> SummaryTranspiler(IEnumerable<CodeInstruction> code) =>
            Replace(code, AccessTools.Method(typeof(ChaosInputDevice), "GetButtonDown"), nameof(Chosen), 2);

        private static IEnumerable<CodeInstruction> PauseTranspiler(IEnumerable<CodeInstruction> code) =>
            Replace(code, AccessTools.Method(typeof(GameController), "AllPlayersDead"), nameof(PauseRefused), 3);

        // Throws when the game's code has changed, so that the patch is not applied at all.
        private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> code, MethodInfo call, string ours, int expected)
        {
            var result = new List<CodeInstruction>(code);
            int found = 0;
            foreach (var instruction in result)
            {
                if (!Equals(instruction.operand, call)) continue;
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(RunOverWait), ours);
                found++;
            }
            if (found != expected) throw new InvalidOperationException($"{call.Name}: {found} calls, expected {expected}");
            return result;
        }

        // The summary asks this for every wizard and frame, for Confirm and for Cancel.
        private static bool Chosen(ChaosInputDevice device, string button)
        {
            if (NetManager.IsConnected && GameUI.pauseMenu != null && GameUI.pauseMenu.paused) return false;
            // "Resume" closes the menu with the same press, a moment before the summary looks.
            if (NetManager.IsConnected && Time.frameCount == PauseMenuSettingsPatch.ClosedFrame) return false;
            if (NetManager.IsConnected && device.playerID != InputCapture.LocalSlot) return false;
            if (!device.GetButtonDown(button)) return false;
            if (!IsGuest || button != "Confirm") return true;
            ShowWaiting();
            return false;
        }

        private static void ShowWaiting()
        {
            if (Waiting) return;
            Text label = ConfirmLabel();
            _confirmText = label.text;
            _confirmPlace = label.rectTransform.anchoredPosition;
            label.text = WaitingText;
            KeepOnScreen(label);
            ((Image)ConfirmImage.GetValue(GameUI.deathSummary)).enabled = false;
            SoundManager.PlayConfirmAudio();
        }

        // Our line is longer than the game's word. It ends as far from the right edge as the summary begins from the left one.
        private static void KeepOnScreen(Text label)
        {
            var screen = (RectTransform)label.canvas.rootCanvas.transform;
            RectTransform title = ((Image)TitleLine.GetValue(GameUI.deathSummary)).rectTransform, place = label.rectTransform;
            float margin = screen.InverseTransformPoint(title.TransformPoint(title.rect.min)).x - screen.rect.xMin;
            float left = place.rect.xMin + (place.rect.width - label.preferredWidth) * Text.GetTextAnchorPivot(label.alignment).x;
            float end = screen.InverseTransformPoint(place.TransformPoint(new Vector3(left + label.preferredWidth, 0f))).x;
            float over = end - (screen.rect.xMax - margin);
            if (over > 0f) place.position -= screen.TransformVector(new Vector3(over, 0f));
        }

        private static Text ConfirmLabel() => ((Dictionary<string, Text>)Stats.GetValue(GameUI.deathSummary))["confirm"];

        // Who has the menu open when the run ends must be able to close it.
        private static bool PauseRefused() =>
            GameController.AllPlayersDead() && !IsGuest && !(NetManager.IsConnected && GameUI.pauseMenu.paused);
    }
}
