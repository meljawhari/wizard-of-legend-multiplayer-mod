using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // "Paused" above every other wizard whose player has the pause menu open. PauseSync enables
    // it only while there is something to show, and not while the own menu covers the screen. Nor does it lie on a talk,
    // a summary or the large map, like the names (OffscreenIndicators.Covered).
    internal sealed class PauseHud : MonoBehaviour
    {
        private const string Label = "Paused";

        private static readonly Color TextColor = new Color(0.96f, 0.93f, 0.84f);

        private GUIStyle? _style;

#if DEBUG
        internal static int DrawnFrames; // frames with at least one label on screen
#endif

        private void Awake() => useGUILayout = false;

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || LoadingScreen.loading) return;
            var players = GameController.playerScripts;
            var camera = Camera.main;
            if (players == null || camera == null) return;
            int own = InputCapture.LocalSlot;
            if (own >= players.Length || OffscreenIndicators.Covered(players[own])) return;

            _style ??= new GUIStyle
            {
                font = ChaosBundle.Get<Font>("Assets/Fonts/MunroSmall.ttf"),
                alignment = TextAnchor.LowerCenter,
            };
            int size = 10 * Mathf.Max(2, Mathf.RoundToInt(Screen.height / 360f)); // the pixel font is sharp in steps of 10
            _style.fontSize = size;

            for (int slot = 0; slot < NetManager.MaxSlots && slot < players.Length; slot++)
            {
                if (slot == own || !(OffscreenIndicators.PausedPlace(camera, slot, size) is Vector2 at)) continue;
                if (EquipmentPanel.Hides(new ScreenBox(at.x - 1.6f * size, at.y - 1.2f * size, at.x + 1.6f * size, at.y))) continue;
                Draw(new Rect(at.x - 100f, at.y - 2f * size, 200f, 2f * size), size / 10f);
#if DEBUG
                // The words stand at the bottom middle of a box of 200 pixels.
                Vector2 words = _style.CalcSize(new GUIContent(Label));
                AutoTest.LayoutWatch.Drew("paused", slot, new Rect(Mathf.Round(at.x - words.x * 0.5f), at.y - words.y, words.x, words.y));
                DrawnFrames++;
#endif
            }
        }

        private void Draw(Rect rect, float shadow)
        {
            _style!.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), Label, _style);
            _style.normal.textColor = TextColor;
            GUI.Label(rect, Label, _style);
        }
    }
}
