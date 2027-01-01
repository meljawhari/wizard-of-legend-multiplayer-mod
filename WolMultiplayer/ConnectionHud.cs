using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The small display in the top right corner during a game: a guest's latency, on the host the number of
    // players, each with a signal icon (the host's shows its slowest guest). At the title screen the
    // lobby window says all that.
    [ModFeature]
    internal sealed class ConnectionHud : MonoBehaviour
    {
        private const byte ShowSetting = 14;
        private const float RefreshSec = 0.5f;

        // Pixels on a screen 1080 high; it grows and shrinks with the game's own display. It fills the corner itself,
        // with a border only on its two free sides. The list of friends (FriendBars) begins below it, on a 4:3 screen
        // only 36 pixels down.
        private const float ReferenceHeight = 1080f;
        private const float PadX = 10f, PadY = 4f, Icon = 16f, Gap = 8f, Border = 2f, Dot = 10f;
        private const int FontSize = 16, SmallestFont = 10;

        private static readonly Color FillColor = new Color(0.10f, 0.09f, 0.16f, 0.88f);
        private static readonly Color BorderColor = new Color(0.85f, 0.80f, 0.62f, 0.90f);
        private static readonly Color TextColor = new Color(0.96f, 0.93f, 0.84f);
        private static readonly Color Unknown = new Color(0.6f, 0.8f, 1f);
        // Weak, medium, strong; the dots stand in for missing icon files.
        private static readonly string[] IconFiles = { "wifi_weak.png", "wifi_medium.png", "wifi_strong.png" };
        private static readonly Color[] DotColors =
            { new Color(1f, 0.45f, 0.45f), new Color(1f, 0.85f, 0.30f), new Color(0.45f, 1f, 0.45f) };

        // Where it was drawn in this frame or the last. Names over wizards stay clear of it.
        private static ScreenBox _box;
        private static int _drawnFrame = -1;
        internal static ScreenBox? Box => Time.frameCount - _drawnFrame <= 1 ? _box : (ScreenBox?)null;

        private readonly GUIContent _content = new GUIContent();
        private readonly Texture2D?[] _icons = new Texture2D?[IconFiles.Length];
        private GUIStyle? _style;
        private Vector2 _textSize;
        private int _shownFont;
        private int _tier; // -1 = not known
        private float _due;

        private static void Init(ConfigFile cfg)
        {
            Settings.Register(new SettingDef
            {
                Id = ShowSetting, Section = "Network", Key = "ConnectionDisplay", Owner = SettingOwner.Personal,
                Kind = SettingKind.Bool, Default = true,
                Label = "Connection Display", Help = "Shows your delay to the host in the top right corner. The host sees the number of players.",
            });
            // Enabled only in a game: OnGUI reads gameplay types, see OffscreenIndicators.
            var hud = BepInEx.Bootstrap.Chainloader.ManagerObject.AddComponent<ConnectionHud>();
            hud.enabled = false;
            Pump.Add(745, "connection display", () =>
                hud.enabled = NetManager.IsConnected && !TitleScreenPatch.IsOpen && Settings.GetBool(ShowSetting));
        }

        private void Awake()
        {
            useGUILayout = false;
            string folder = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? ".", "WolHud");
            for (int i = 0; i < IconFiles.Length; i++) _icons[i] = Load(Path.Combine(folder, IconFiles[i]));
        }

        private static Texture2D? Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.LoadImage(File.ReadAllBytes(path));
                texture.filterMode = FilterMode.Point; // keeps pixel art crisp
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[HUD] Could not load an icon: {e.Message}");
                return null;
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var players = GameController.playerScripts;
            int own = SessionLoadout.OwnSlot;
            if (players == null || own >= players.Length || OffscreenIndicators.Covered(players[own])) return;

            float scale = Screen.height / ReferenceHeight;
            Measure(Mathf.Max(SmallestFont, Mathf.RoundToInt(FontSize * scale)));

            float icon = Icon * scale, border = Mathf.Max(1f, Mathf.Round(Border * scale));
            float width = Mathf.Round(2f * PadX * scale + icon + Gap * scale + _textSize.x);
            float height = Mathf.Round(2f * PadY * scale + Mathf.Max(icon, _textSize.y));
            float x = Screen.width - width;
            const float y = 0f;
            var frame = new Rect(x - border, y, width + border, height + border);
            _box = new ScreenBox(frame.xMin, frame.yMin, frame.xMax, frame.yMax);
            if (EquipmentPanel.Hides(_box)) return;
            _drawnFrame = Time.frameCount;
            Fill(frame, BorderColor);
#if DEBUG
            AutoTest.LayoutWatch.Drew("ping", -1, frame);
#endif
            Fill(new Rect(x, y, width, height), FillColor);

            var place = new Rect(x + PadX * scale, y + (height - icon) * 0.5f, icon, icon);
            Texture2D? picture = _tier >= 0 ? _icons[_tier] : null;
            if (picture != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(place, picture, ScaleMode.ScaleToFit, true);
            }
            else
            {
                float inset = (Icon - Dot) * 0.5f * scale;
                Fill(new Rect(place.x + inset, place.y + inset, Dot * scale, Dot * scale), _tier >= 0 ? DotColors[_tier] : Unknown);
            }
            GUI.color = Color.white;
            GUI.Label(new Rect(place.xMax + Gap * scale, y, _textSize.x + 4f, height), _content, _style!);
        }

        // The text is built twice a second, not with every frame.
        private void Measure(int fontSize)
        {
            if (Time.unscaledTime < _due && fontSize == _shownFont) return;
            _due = Time.unscaledTime + RefreshSec;
            _shownFont = fontSize;
            _style ??= new GUIStyle
            {
                font = ChaosBundle.Get<Font>("Assets/Fonts/MunroSmall.ttf"),
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = TextColor },
            };
            _style.fontSize = fontSize;

            int delay = -1;
            if (NetManager.IsHost)
            {
                for (int slot = 1; slot < NetManager.MaxSlots; slot++) delay = Mathf.Max(delay, NetManager.RttOfSlot(slot));
                _content.text = NetManager.PeerSlotCount + 1 + " players";
            }
            else
            {
                delay = NetManager.LastRttMs;
                _content.text = delay < 0 ? "-- ms" : delay + " ms";
            }
            _tier = delay < 0 ? -1 : delay < 60 ? 2 : delay < 130 ? 1 : 0;
            _textSize = _style.CalcSize(_content);
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }
    }
}
