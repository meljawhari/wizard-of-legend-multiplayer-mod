using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The other players at the top right, one below the other by slot: name, portrait, health and how far the
    // signature arcana is charged. Every row is a small copy of the game's own health bar and lies on that bar's
    // canvas, so it is drawn, covered and hidden together with it. The own wizard has the bar itself (OwnStatusBar).
    [ModFeature]
    internal static class FriendBars
    {
        private const int NameSize = 10, SmallestName = 7;
        private const float NameRefreshSec = 0.5f;
        private const float LowBlinksPerSec = 3f;

        internal sealed class Row
        {
            internal int Slot = -1;
            internal RectTransform Place = null!;
            internal Text Name = null!;
            internal Image Back = null!, Portrait = null!, Hurt = null!, Health = null!, Charge = null!;
            internal string Whole = ""; // the name before it was fitted
            internal float FittedAt;    // the scale of the letters then: a row can be made before its canvas has the size of the window
            internal int Outfit = -1;
        }

        private static readonly List<Row> _rows = new List<Row>();
        private static readonly bool[] _there = new bool[NetManager.MaxSlots];
        private static readonly int[] _slots = new int[NetManager.MaxSlots];
        private static int _shown;
        private static float _namesDue;
        private static int _fittedFor; // letters are a little wider or narrower in another window

        /// <summary>The rows in use, from the top.</summary>
        internal static IEnumerable<Row> Shown
        {
            get
            {
                for (int i = 0; i < _shown && i < _rows.Count; i++)
                    if (_rows[i].Place != null) yield return _rows[i];
            }
        }

        /// <summary>The health bar of this player without the name, in screen pixels, y down. Null = it is not shown.</summary>
        internal static ScreenBox? FrameOf(int slot)
        {
            for (int i = 0; i < _shown && i < _rows.Count; i++)
            {
                Row row = _rows[i];
                if (row.Slot == slot && row.Place != null && row.Back.isActiveAndEnabled && row.Back.canvas.enabled)
                    return OwnStatusBar.OnScreen(row.Back.rectTransform, row.Back.canvas);
            }
            return null;
        }

        /// <summary>In screen pixels, y down, with what is above it and, in versus, the scores beside it. Null = nobody is shown.</summary>
        internal static ScreenBox? Box
        {
            get
            {
                ScreenBox? all = null;
                foreach (var row in Shown)
                {
                    if (!row.Back.isActiveAndEnabled || !row.Back.canvas.enabled) continue;
                    ScreenBox box = OwnStatusBar.OnScreen(row.Place, row.Back.canvas);
                    if (VersusScore.BoxOf(row.Slot) is ScreenBox score) box = box.With(score);
                    all = new ScreenBox(all is ScreenBox above ? Mathf.Min(above.Left, box.Left) : box.Left, 0f, box.Right, box.Bottom);
                }
                return all;
            }
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(746, "friend bars", () =>
        {
            // The session ends in stage 700, and until the title screen SessionActive is true and the others still stand there.
            if (NetManager.SessionActive && NetManager.State != ConnectionState.Idle) Tick();
            else if (_rows.Count > 0) OnSessionEnd();
        });

        // The bar is the game's own again.
        private static void OnSessionEnd()
        {
            foreach (var row in _rows)
            {
                if (row.Place == null) continue;
                Object.Destroy(row.Portrait.material);
                Object.Destroy(row.Place.gameObject);
            }
            _rows.Clear();
            _shown = 0;
        }

        private static void Tick()
        {
            var bars = GameController.playerStatusBars;
            var wizards = GameController.playerScripts;
            if (bars == null || bars[0] == null || wizards == null) return;
            for (int slot = 0; slot < _there.Length; slot++)
                _there[slot] = slot < wizards.Length && wizards[slot] != null && wizards[slot].health != null
                    && wizards[slot].gameObject.activeInHierarchy;
            _shown = FriendRows.Others(_there, InputCapture.LocalSlot, _slots);
            if (_fittedFor != Screen.width)
            {
                _fittedFor = Screen.width;
                _namesDue = Time.unscaledTime + 0.1f; // once the canvas has followed
                foreach (var row in _rows) row.Whole = "";
            }
            bool names = Time.unscaledTime >= _namesDue;
            if (names) _namesDue = Time.unscaledTime + NameRefreshSec;
            for (int i = 0; i < _shown; i++)
            {
                if (i == _rows.Count) _rows.Add(NewRow(bars[0], i));
                else if (_rows[i].Place == null) _rows[i] = NewRow(bars[0], i);
                Show(_rows[i], _slots[i], wizards[_slots[i]], names);
            }
            for (int i = 0; i < _rows.Count; i++)
                if (_rows[i].Place != null && _rows[i].Place.gameObject.activeSelf != i < _shown)
                    _rows[i].Place.gameObject.SetActive(i < _shown);
        }

        private static void Show(Row row, int slot, Player wizard, bool names)
        {
            if (names || row.Slot != slot) FitName(row, PlayerNames.Of(slot));
            row.Slot = slot;
            if (row.Outfit != wizard.outfitColorIndex)
            {
                row.Outfit = wizard.outfitColorIndex;
                row.Portrait.material.SetFloat("_PaletteIndex", row.Outfit);
            }

            float health = Mathf.Clamp01(wizard.health.HealthPercentage);
            row.Health.fillAmount = health;
            row.Hurt.fillAmount = health;
            bool low = health > 0f && health <= PlayerStatusBar.healthBlinkThreshold;
            row.Back.color = row.Portrait.color = low
                ? Color.Lerp(Color.white, Color.red, Mathf.PingPong(Time.time * 2f * LowBlinksPerSec, 1f)) : Color.white;

            // As the game does with a full one (PlayerStatusBar.HandleOverdrive).
            row.Charge.fillAmount = wizard.OverdrivePercentage;
            row.Charge.color = new Color(1f, 1f, 1f, wizard.overdriveReady ? 0.4f + Mathf.PingPong(Time.time * 2.5f, 0.6f) : 1f);
        }

        private static void FitName(Row row, string name)
        {
            float scale = row.Name.pixelsPerUnit;
            if (row.Whole == name && row.FittedAt == scale) return;
#if DEBUG
            if (row.Whole == name) Plugin.Log.LogInfo($"[Layout] the name of slot {row.Slot} is fitted again: scale {row.FittedAt}, now {scale}");
#endif
            row.Whole = name;
            row.FittedAt = scale;
            row.Name.text = NameFit.Fit(name, NameSize, SmallestName, row.Place.sizeDelta.x, (text, size) =>
            {
                row.Name.fontSize = size;
                row.Name.text = text;
                return row.Name.preferredWidth;
            }, out int fitted);
            row.Name.fontSize = fitted;
        }

        private static Row NewRow(PlayerStatusBar own, int index)
        {
            var row = new Row { Place = new GameObject("FriendBar" + index, typeof(RectTransform)).GetComponent<RectTransform>() };
            row.Place.gameObject.layer = own.gameObject.layer;
            row.Place.SetParent(own.transform, false);

            var source = (RectTransform)own.transform.Find("HealthBar");
            Vector2 size = source.rect.size;
            var bar = (RectTransform)((GameObject)Object.Instantiate(source.gameObject)).transform;
            bar.SetParent(row.Place, false);
            row.Back = Part<Image>(bar, "StatusBarBG");
            row.Portrait = Part<Image>(bar, "PlayerPortrait");
            row.Portrait.material = Object.Instantiate(row.Portrait.material);
            row.Hurt = Part<Image>(bar, "HPBarHurtFill");
            row.Health = Part<Image>(bar, "HPBarHurtFill/HPBarFill");
            row.Charge = Part<Image>(bar, "OverdriveBarFill");

            Rect frame = row.Back.rectTransform.rect;
            Vector3 frameScale = row.Back.rectTransform.localScale;
            var corner = new Vector2(1f, 1f); // everything counts from the top right
            row.Place.anchorMin = row.Place.anchorMax = row.Place.pivot = corner;
            row.Place.sizeDelta = new Vector2(frame.width * frameScale.x * FriendRows.Scale, FriendRows.Height(frame.height * frameScale.y));
            row.Place.anchoredPosition = new Vector2(-FriendRows.Right, -FriendRows.TopOf(index, frame.height * frameScale.y));

            // The frame of the bar ends where the row ends.
            bar.anchorMin = bar.anchorMax = corner;
            bar.sizeDelta = size;
            bar.localScale = new Vector3(FriendRows.Scale, FriendRows.Scale, 1f);
            Vector3 end = row.Back.rectTransform.localPosition + Vector3.Scale(frame.max, frameScale);
            bar.localPosition = new Vector3(-end.x * FriendRows.Scale, -FriendRows.NameLine - end.y * FriendRows.Scale, 0f);

            // The numbers of the own bar become the name; these letters also know the signs of other languages.
            row.Name = Part<Text>(bar, "HPText");
            row.Name.font = ChaosBundle.Get<Font>("Assets/Fonts/MunroSmall.ttf");
            row.Name.alignment = TextAnchor.LowerLeft;
            row.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            row.Name.verticalOverflow = VerticalWrapMode.Overflow;
            row.Name.resizeTextForBestFit = false;
            row.Name.supportRichText = false;
            row.Name.text = "";
            var line = row.Name.rectTransform;
            line.SetParent(row.Place, false);
            line.localScale = Vector3.one;
            line.anchorMin = new Vector2(0f, 1f);
            line.anchorMax = line.pivot = corner;
            line.sizeDelta = new Vector2(0f, FriendRows.NameLine);
            line.anchoredPosition = Vector2.zero;
            return row;
        }

        private static T Part<T>(Transform bar, string path) where T : Component => bar.Find(path).GetComponent<T>();
    }
}
