using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;
using Column = LevelSummary.PlayerStatRef;

namespace WolMultiplayer
{
    // The level summary has a column for each of two players, the results of a run a row. Here both
    // list everybody in the session. For up to two players they look as the game made them; with more,
    // a name above each row of the results tells whose it is.
    //
    // Both run inside the game's own steps, and the level summary has stopped the time by then: an error
    // there would leave everybody standing still. So all objects of the game are looked up in one go
    // (Extend); if one is missing, its two columns or rows stay as they are.
    [ModFeature]
    internal static class EveryoneSummary
    {
        private const int GameSlots = 2; // what the game has room for

        // Of the screen: the columns, and the panel behind them that starts at 0.28.
        private const float ColumnsLeft = 0.5f, ColumnsRight = 0.9f, PanelRight = 0.92f;
        private const float WideLeft = 0.49f, WideRight = 0.97f, WidePanelRight = 0.98f; // for four

        private const int SmallestName = 20; // font size; the game's is 38
        private const float NameRoom = 0.95f; // of its column or row
        private const int RefitFrames = 10;   // the game's canvas follows a new window size a frame or so later

        // What is open and fitted to the window as it is now.
        private static LevelSummary? _levelOpen;
        private static DeathSummaryUI? _resultsOpen;
        private static int _width, _height, _refits;
        private static ChaosLang _language;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(996, "summaries fit the window", Refit);

        // Names and rows are fitted to the screen's shape, which can change while they are shown.
        private static void Refit()
        {
            if (Screen.width != _width || Screen.height != _height || TextManager.currentLanguage != _language)
            {
                _language = TextManager.currentLanguage;
                _width = Screen.width;
                _height = Screen.height;
                _refits = RefitFrames;
            }
            if (_refits == 0) return;
            _refits--;
            if (_levelOpen != null && _levelOpen.gameObject.activeInHierarchy)
            {
                var columns = ColumnsOf(_levelOpen);
                AsTheGameMadeThem(columns);
                for (int slot = GameSlots; slot < columns.Length; slot++) SameFont(columns[slot], columns[1]);
                FitNames(_levelOpen);
                FitLabels(_levelOpen);
                FitRows(_levelOpen);
            }
            if (_resultsOpen != null) RefitRows(_resultsOpen);
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(EveryoneSummary), name);
            h.Patch(AccessTools.Method(typeof(LevelSummary), "SetValues"),
                prefix: Own(nameof(AddColumns)), transpiler: Own(nameof(ValuesPerSlot)));
            h.Patch(AccessTools.Method(typeof(LevelSummary), "DetermineWinner"), prefix: Own(nameof(WinnerPrefix)));
            h.Patch(AccessTools.Method(typeof(LevelSummary), "Activate"), postfix: Own(nameof(ArrangeColumns)));

            h.Patch(AccessTools.Method(typeof(DeathSummaryUI), "Activate"), prefix: Own(nameof(ArrangeRows)));
            h.Patch(AccessTools.Method(Row, "LoadPlayer"), postfix: Own(nameof(LoadOtherRows)));
            h.Patch(AccessTools.Method(typeof(DeathSummaryUI), "Deactivate"), postfix: Own(nameof(HideRowNames)));
        }

        private static List<int> Present()
        {
            var slots = new List<int>();
            foreach (var wizard in GameController.activePlayers) slots.Add(wizard.playerID);
            slots.Sort();
            return slots;
        }

        /// <summary>False: something was missing. The copies are gone again and the log says what it was.</summary>
        private static bool Extend(string what, Action<List<Transform>> add)
        {
            var copies = new List<Transform>();
            try
            {
                add(copies);
                return true;
            }
            catch (Exception e)
            {
                foreach (var copy in copies)
                {
                    copy.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(copy.gameObject);
                }
                Plugin.Log.LogWarning($"[Summary] The {what} shows two players only: {e}");
                return false;
            }
        }

        private static T Need<T>(Transform parent, string path) where T : Component
        {
            var place = parent.Find(path);
            var found = place != null ? place.GetComponent<T>() : null;
            if (found == null) throw new InvalidOperationException($"no {typeof(T).Name} at {parent.name}/{path}");
            return found!;
        }

        private static bool BeyondGame() => Array.Exists(GameController.activePlayers, p => p.playerID >= GameSlots);

        // ---- level summary ----

        // Of the summary that has all columns; no panel: it could not be extended.
        private static RectTransform? _panel;

        private static readonly FieldInfo Columns = AccessTools.Field(typeof(LevelSummary), "playerStatRefs");

        private static Column[] ColumnsOf(LevelSummary summary) => (Column[])Columns.GetValue(summary);

        private static void AddColumns(LevelSummary __instance, GameObject ___p2StatsObj)
        {
            if (ColumnsOf(__instance).Length >= NetManager.MaxSlots || !BeyondGame()) return;
            var columns = new Column[NetManager.MaxSlots];
            ColumnsOf(__instance).CopyTo(columns, 0);
            AsTheGameMadeThem(columns); // else the copies would begin with the rows as they were moved for two
            _panel = null;
            bool all = Extend("level summary", copies =>
            {
                for (int slot = GameSlots; slot < columns.Length; slot++)
                {
                    var copy = CopyOf(___p2StatsObj, $"P{slot + 1}StatNumbers");
                    copies.Add(copy);
                    columns[slot] = new Column
                    {
                        buildName = Need<Text>(copy, "Title"),
                        baseStat = Need<Text>(copy, "Value"),
                        pvpStat = Need<Text>(copy, "ValuePvp"),
                        totalStat = Need<Text>(copy, "ValueTotal"),
                        crownAnim = Need<Animator>(copy, "Crown"),
                    };
                }
                _panel = Need<RectTransform>(__instance.transform, "Backdrop");
            });
            for (int slot = GameSlots; !all && slot < columns.Length; slot++) columns[slot] = Unseen(__instance);
            Columns.SetValue(__instance, columns);
        }

        // The game writes a column for everybody present, so there must be one.
        private static Column Unseen(LevelSummary summary)
        {
            var text = new GameObject("Unseen", typeof(RectTransform)).AddComponent<Text>();
            text.gameObject.SetActive(false);
            text.transform.SetParent(summary.transform, false);
            return new Column { buildName = text, baseStat = text, pvpStat = text, totalStat = text };
        }

        private static Transform CopyOf(GameObject model, string name)
        {
            var copy = UnityEngine.Object.Instantiate(model, model.transform.parent, false);
            copy.name = name;
            return copy.transform;
        }

        // SetValues adds up in five new int[2], used by player number.
        private static IEnumerable<CodeInstruction> ValuesPerSlot(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            int changed = 0;
            for (int i = 0; i + 1 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldc_I4_2 || code[i + 1].opcode != OpCodes.Newarr) continue;
                code[i].opcode = OpCodes.Ldc_I4;
                code[i].operand = NetManager.MaxSlots;
                changed++;
            }
            if (changed != 5) throw new InvalidOperationException($"{changed} arrays of two found, expected 5");
            return code;
        }

        // The game compares the first two only; ArrangeColumns does it for everybody.
        private static bool WinnerPrefix() => !BeyondGame();

        private static void ArrangeColumns(LevelSummary __instance, bool ___activated, ref bool ___crownAnimPlayed,
            GameObject ___p2StatsObj)
        {
            if (!___activated) return;
            _levelOpen = __instance;
            AsTheGameMadeThem(ColumnsOf(__instance));
            if (ColumnsOf(__instance).Length > GameSlots) PlaceColumns(__instance, ref ___crownAnimPlayed, ___p2StatsObj);
            FitNames(__instance);
            FitLabels(__instance);
            FitRows(__instance);
            // Its canvas was switched off until now and still has the size of the window it was last shown in.
            _refits = RefitFrames;
        }

        private static void PlaceColumns(LevelSummary summary, ref bool crownAnimPlayed, GameObject p2Stats)
        {
            var columns = ColumnsOf(summary);
            var present = Present();
            if (_panel == null)
            {
                p2Stats.SetActive(present.Contains(1)); // the game hides it with more than two
                if (BeyondGame()) crownAnimPlayed = true;  // it would compare the first two
                return;
            }
            bool wide = present.Count > 3;
            float left = wide ? WideLeft : ColumnsLeft;
            float width = ((wide ? WideRight : ColumnsRight) - left) / Mathf.Max(present.Count, GameSlots);
            _panel.anchorMax = new Vector2(wide ? WidePanelRight : PanelRight, _panel.anchorMax.y);
            for (int slot = 0; slot < columns.Length; slot++)
            {
                var column = (RectTransform)columns[slot].buildName.transform.parent;
                int place = present.IndexOf(slot);
                column.gameObject.SetActive(place >= 0);
                if (place < 0) continue;
                column.anchorMin = new Vector2(left + place * width, column.anchorMin.y);
                column.anchorMax = new Vector2(left + (place + 1) * width, column.anchorMax.y);
                if (slot >= GameSlots) SameFont(columns[slot], columns[1]);
            }
            if (!BeyondGame()) return;
            crownAnimPlayed = true; // the game's own comes for the first two
            CrownWinners(columns, present);
        }

        // The game changes the font with the language, but only for the texts it knows.
        private static void SameFont(Column to, Column from)
        {
            void Copy(Text a, Text b)
            {
                a.font = b.font;
                a.fontSize = b.fontSize;
                a.lineSpacing = b.lineSpacing;
            }
            Copy(to.buildName, from.buildName);
            Copy(to.baseStat, from.baseStat);
            Copy(to.pvpStat, from.pvpStat);
            Copy(to.totalStat, from.totalStat);
        }

        // The players' own names (PlayerNames) can be far wider than "Player 1", also with two columns only:
        // each gets the size of the column heading and is made smaller, then cut, until it fits its column.
        private static void FitNames(LevelSummary summary)
        {
            var place = summary.transform.Find("StatTexts/Title");
            var heading = place != null ? place.GetComponent<Text>() : null;
            if (heading == null) return;
            var columns = ColumnsOf(summary);
            foreach (int slot in Present())
            {
                if (slot >= columns.Length) continue;
                var name = columns[slot].buildName;
                name.fontSize = heading.fontSize;
                if (!NetManager.IsConnected) continue;
                name.text = PlayerNames.Of(slot); // whole again: the window may have grown
                var column = (RectTransform)name.transform.parent;
                FitName(name, Mathf.Min(name.rectTransform.rect.width, column.rect.width), SmallestName);
            }
        }

        // ---- names of the rows ----

        private const float LabelMargin = 8f; // free on both sides, in units of the canvas
        private const int SmallestLabel = 14;

        // A name of a row (or several, one a line) as the game made it, and as it is shown.
        private sealed class Label
        {
            public Text Text = null!;
            public int Size, ShownSize;
            public float Spacing, ShownSpacing;
            public Vector2 Place;
        }

        private static readonly List<Label> _labels = new List<Label>();

        // The columns for three and four begin further left than the game's, and the longest German name of a row ran into the
        // numbers. Such a name moves to the left, and if that is not enough its letters get smaller. The rows stay beside their numbers.
        private static void FitLabels(LevelSummary summary)
        {
            var texts = summary.transform.Find("StatTexts");
            if (texts == null) return;
            var present = Present();
            bool crowded = _panel != null && present.Count > GameSlots;
            float left = 0f, right = 0f;
            if (crowded)
            {
                float unit = _panel!.lossyScale.x;
                left = Edge(_panel, false) + LabelMargin * unit;
                right = Edge((RectTransform)ColumnsOf(summary)[present[0]].buildName.transform.parent, false) - LabelMargin * unit;
            }
            foreach (var text in texts.GetComponentsInChildren<Text>(true))
            {
                var label = AsTheGameMadeIt(text);
                if (crowded && right > left && text.text.Length > 0) Fit(label, left, right);
                label.ShownSize = text.fontSize;
                label.ShownSpacing = text.lineSpacing;
            }
        }

        private static Label AsTheGameMadeIt(Text text)
        {
            _labels.RemoveAll(l => l.Text == null);
            var label = _labels.Find(l => l.Text == text);
            if (label == null) _labels.Add(label = new Label { Text = text, Place = text.rectTransform.anchoredPosition });
            // Size and spacing change with the language; what is not as it was left here is the game's.
            if (text.fontSize != label.ShownSize) label.Size = text.fontSize;
            if (text.lineSpacing != label.ShownSpacing) label.Spacing = text.lineSpacing;
            text.fontSize = label.Size;
            text.lineSpacing = label.Spacing;
            text.rectTransform.anchoredPosition = label.Place;
            return label;
        }

        private static void Fit(Label label, float left, float right)
        {
            var text = label.Text;
            var place = text.rectTransform;
            if (LabelFit.Scale(left, right, WidthOf(text)) < 1f)
            {
                LineHeights(text, out float first, out float last);
                while (text.fontSize > SmallestLabel && LabelFit.Scale(left, right, WidthOf(text)) < 1f) text.fontSize--;
                LineHeights(text, out float smallFirst, out float smallLast);
                if (first != last && smallFirst != smallLast)
                {
                    text.lineSpacing *= (last - first) / (smallLast - smallFirst);
                    LineHeights(text, out smallFirst, out _);
                }
                place.anchoredPosition += new Vector2(0f, (first - smallFirst) * place.localScale.y);
            }
            float width = WidthOf(text), middle = MiddleOf(text, width);
            place.anchoredPosition += new Vector2((LabelFit.Middle(left, right, middle, width) - middle) / place.parent.lossyScale.x, 0f);
        }

        private static float WidthOf(Text text) => text.preferredWidth * text.transform.lossyScale.x;

        private static float MiddleOf(Text text, float width)
        {
            float left = Edge(text.rectTransform, false), right = Edge(text.rectTransform, true);
            switch (text.alignment)
            {
                case TextAnchor.UpperLeft: case TextAnchor.MiddleLeft: case TextAnchor.LowerLeft: return left + width / 2f;
                case TextAnchor.UpperRight: case TextAnchor.MiddleRight: case TextAnchor.LowerRight: return right - width / 2f;
                default: return (left + right) / 2f;
            }
        }

        private static float Edge(RectTransform place, bool right)
        {
            var corners = new Vector3[4];
            place.GetWorldCorners(corners);
            return corners[right ? 2 : 0].x;
        }

        // ---- the rows in a wide and low window ----

        private const float BottomMargin = 0.06f; // of the panel's height, below the middle of the last row

        // The game's texts as it made them, before anything is measured. Only the first two columns: the others are copied from the second.
        private static void AsTheGameMadeThem(Column[] columns)
        {
            for (int slot = 0; slot < GameSlots; slot++)
                foreach (var text in RowsOf(columns[slot])) AsTheGameMadeIt(text);
        }

        private static Text[] RowsOf(Column column) => new[] { column.baseStat, column.pvpStat, column.totalStat };

        // Five rows are the lines of one text, as high as the window is wide. The PvP bonus after a boss and the total hang on the height of the
        // window. At 21:9 the bonus lay on the gold (playthrough-hard 2026-12-28_07-15-55), also in the game itself with two on one screen.
        private static void FitRows(LevelSummary summary)
        {
            var names = summary.transform.Find("StatTexts");
            var panel = summary.transform.Find("Backdrop") as RectTransform;
            if (names == null || panel == null) return;
            var named = new Text[3];
            for (int i = 0; i < named.Length; i++)
            {
                var row = names.Find(new[] { "Value", "ValuePvp", "ValueTotal" }[i]);
                if (row == null || (named[i] = row.GetComponent<Text>()) == null) return;
            }
            var groups = new List<Text[]> { named };
            var columns = ColumnsOf(summary);
            foreach (int slot in Present())
            {
                if (slot >= columns.Length || !columns[slot].baseStat.gameObject.activeInHierarchy) continue;
                var rows = RowsOf(columns[slot]);
                foreach (var text in rows) Shown(AsTheGameMadeIt(text));
                groups.Add(rows);
            }
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            float bottom = Mathf.Lerp(corners[0].y, corners[1].y, BottomMargin);
            int lines = LinesOf(named[0]);
            RowHeights(named[0], lines, out float first, out float last);
            RowHeights(named[1], 1, out float bonus, out _);
            RowHeights(named[2], 1, out float total, out _);
            bool hasBonus = named[1].gameObject.activeInHierarchy;
            if (!RowPlaces.Squeeze(-first, -last, lines, hasBonus ? -bonus : (float?)null, -total, -bottom, out float step, out float size)) return;
            foreach (var rows in groups)
            {
                if (size < 1f)
                    foreach (var text in rows) text.fontSize = Mathf.Max(1, Mathf.FloorToInt(text.fontSize * size));
                RowHeights(rows[0], lines, out float top, out float end);
                if (top > end) rows[0].lineSpacing *= step * (lines - 1) / (top - end);
                MoveRow(rows[0], lines, first);
                if (hasBonus) MoveRow(rows[1], 1, first - lines * step);
                MoveRow(rows[2], 1, first - (lines + (hasBonus ? 1 : 0)) * step);
                foreach (var text in rows) Shown(AsItIs(text));
            }
        }

        private static Label AsItIs(Text text) => _labels.Find(l => l.Text == text);

        private static void Shown(Label label)
        {
            label.ShownSize = label.Text.fontSize;
            label.ShownSpacing = label.Text.lineSpacing;
        }

        private static void MoveRow(Text text, int lines, float height)
        {
            RowHeights(text, lines, out float now, out _);
            var place = text.rectTransform;
            place.anchoredPosition += new Vector2(0f, (height - now) / place.parent.lossyScale.y);
        }

        private static int LinesOf(Text text) => text.text.TrimEnd().Split('\n').Length;

        // How high the middle of the first and of the last line is, in the world. Of zeros in the same place: the dash of who has no bonus sits elsewhere in its line.
        private static void RowHeights(Text text, int lines, out float first, out float last)
        {
            var zeros = new string[lines];
            for (int i = 0; i < lines; i++) zeros[i] = "0";
            LineHeights(text, string.Join("\n", zeros), out first, out last);
            first = text.transform.TransformPoint(0f, first, 0f).y;
            last = text.transform.TransformPoint(0f, last, 0f).y;
        }

        // How high the first letters of the first and the last line stand, in the text's own units.
        private static void LineHeights(Text text, out float first, out float last) => LineHeights(text, text.text, out first, out last);

        private static void LineHeights(Text text, string words, out float first, out float last)
        {
            var letters = new TextGenerator();
            letters.Populate(words, text.GetGenerationSettings(text.rectTransform.rect.size));
            float HeightOf(int line)
            {
                int at = 4 * letters.lines[line].startCharIdx;
                return at + 3 < letters.vertexCount ? (letters.verts[at].position.y + letters.verts[at + 2].position.y) / 2f / text.pixelsPerUnit : 0f;
            }
            first = last = 0f;
            if (letters.lineCount == 0) return;
            first = HeightOf(0);
            last = HeightOf(letters.lineCount - 1);
        }

#if DEBUG
        /// <summary>For the tests: what does not fit in the summary that is open; "" = everything fits, null = none is open.</summary>
        internal static string? TooWide()
        {
            if (_levelOpen == null || !_levelOpen.gameObject.activeInHierarchy) return null;
            var wrong = new List<string>();
            var columns = ColumnsOf(_levelOpen);
            var present = Present();
            float first = float.MaxValue;
            foreach (int slot in present)
            {
                var column = (RectTransform)columns[slot].buildName.transform.parent;
                first = Mathf.Min(first, Edge(column, false));
                float room = Edge(column, true) - Edge(column, false), width = WidthOf(columns[slot].buildName);
                if (width > room) wrong.Add($"name \"{columns[slot].buildName.text}\" is {width:F0} wide, its column {room:F0}");
            }
            foreach (var text in _levelOpen.transform.Find("StatTexts").GetComponentsInChildren<Text>())
            {
                float width = WidthOf(text), right = MiddleOf(text, width) + width / 2f;
                if (right > first) wrong.Add($"\"{text.text.Split('\n')[0]}\" ends at {right:F0}, the first column begins at {first:F0}");
            }
            return string.Join("; ", wrong.ToArray());
        }

        /// <summary>For the tests: another language, as if the open summary had been opened in it. A change of the language empties the numbers of the
        /// first two columns, which the game fills only as it opens it. No player can get there: the pause menu does not open over the summary.</summary>
        internal static void SetLanguage(ChaosLang language)
        {
            if (TextManager.currentLanguage == language) return; // it would take the fitted sizes away, and nothing would fit them again
            var numbers = new List<KeyValuePair<Text, string>>();
            if (_levelOpen != null)
                foreach (var column in ColumnsOf(_levelOpen))
                    foreach (var text in RowsOf(column)) numbers.Add(new KeyValuePair<Text, string>(text, text.text));
            TextManager.SetLanguage(language);
            foreach (var number in numbers) number.Key.text = number.Value;
        }

        /// <summary>For the tests: rows of the open summary that touch, leave the panel or are not beside their numbers; as above.</summary>
        internal static string? RowsWrong(out bool hasBonus)
        {
            hasBonus = false;
            if (_levelOpen == null || !_levelOpen.gameObject.activeInHierarchy) return null;
            var wrong = new List<string>();
            var names = _levelOpen.transform.Find("StatTexts");
            var bonusRow = names.Find("ValuePvp").GetComponent<Text>();
            hasBonus = bonusRow.gameObject.activeInHierarchy;
            var corners = new Vector3[4];
            ((RectTransform)_levelOpen.transform.Find("Backdrop")).GetWorldCorners(corners);
            float[] HeightsOf(Text[] rows, bool bonus)
            {
                int lines = LinesOf(rows[0]);
                RowHeights(rows[0], lines, out float top, out float end);
                var all = new List<float>();
                for (int i = 0; i < lines; i++) all.Add(Mathf.Lerp(top, end, i / (float)Mathf.Max(1, lines - 1)));
                foreach (var single in bonus ? new[] { rows[1], rows[2] } : new[] { rows[2] })
                {
                    RowHeights(single, 1, out float at, out _);
                    all.Add(at);
                }
                return all.ToArray();
            }
            float letter = 0f;
            var beside = HeightsOf(new[] { names.Find("Value").GetComponent<Text>(), bonusRow, names.Find("ValueTotal").GetComponent<Text>() }, hasBonus);
            var columns = ColumnsOf(_levelOpen);
            foreach (int slot in Present())
            {
                var rows = RowsOf(columns[slot]);
                letter = LetterOf(rows[0]);
                var at = HeightsOf(rows, hasBonus);
                if (at.Length != beside.Length) { wrong.Add($"slot {slot} has {at.Length} rows, not {beside.Length}"); continue; }
                for (int i = 0; i < at.Length; i++)
                {
                    if (Mathf.Abs(at[i] - beside[i]) > letter / 2f) wrong.Add($"slot {slot}, row {i}: {at[i]:F0}, its name {beside[i]:F0}");
                    if (i > 0 && at[i - 1] - at[i] < 1.1f * letter) wrong.Add($"slot {slot}, rows {i - 1} and {i}: {at[i - 1] - at[i]:F0} apart, letters of {letter:F0}");
                }
                if (at[at.Length - 1] - letter / 2f < corners[0].y) wrong.Add($"slot {slot}: the total is below the panel");
            }
            for (int i = 1; i < beside.Length; i++)
                if (beside[i - 1] - beside[i] < 1.1f * letter) wrong.Add($"names of rows {i - 1} and {i}: {beside[i - 1] - beside[i]:F0} apart, letters of {letter:F0}");
            return string.Join("; ", wrong.ToArray());
        }

        private static float LetterOf(Text text)
        {
            var letters = new TextGenerator();
            letters.Populate("0", text.GetGenerationSettings(text.rectTransform.rect.size));
            return letters.vertexCount < 4 ? 0f : Mathf.Abs(letters.verts[0].position.y - letters.verts[2].position.y) / text.pixelsPerUnit * text.transform.lossyScale.y;
        }

        /// <summary>For the tests: every column must add up, and only this wizard may have the bonus; "" = right, null = none is open.</summary>
        internal static string? NumbersWrong(int winner)
        {
            if (_levelOpen == null || !_levelOpen.gameObject.activeInHierarchy) return null;
            var wrong = new List<string>();
            int amount = (int)AccessTools.Field(typeof(LevelSummary), "pvpPointAmount").GetValue(_levelOpen);
            foreach (int slot in Present())
            {
                var column = ColumnsOf(_levelOpen)[slot];
                int sum = slot == winner ? amount : 0;
                foreach (string line in column.baseStat.text.Split('\n')) sum += int.Parse(line.Split(' ')[0]);
                if (column.totalStat.text != Math.Max(0, sum).ToString()) wrong.Add($"slot {slot}: total {column.totalStat.text}, not {Math.Max(0, sum)}");
                if (column.pvpStat.text != (slot == winner ? amount.ToString() : "--")) wrong.Add($"slot {slot}: bonus {column.pvpStat.text}");
            }
            return string.Join("; ", wrong.ToArray());
        }
#endif

        private static void FitName(Text name, float width, int smallest)
        {
            if (width <= 0f) return; // not laid out: better too wide than one letter
            string whole = name.text;
            name.text = NameFit.Fit(whole, name.fontSize, smallest, width * NameRoom, (text, size) =>
            {
                name.fontSize = size;
                name.text = text;
                return name.preferredWidth;
            }, out int fitted);
            name.fontSize = fitted;
        }

        internal static int LastWinners { get; private set; } // bit n = slot n; for the map (MapPieces)

        private static void OnSessionEnd()
        {
            LastWinners = 0;
            _levelOpen = null;
            _resultsOpen = null;
        }

        // Unity's null: a summary that went with its scene, with all that it names.
        private static void ForgetGone()
        {
            if (_levelOpen == null) _levelOpen = null;
            if (_resultsOpen == null) _resultsOpen = null;
        }

        // Every run starts in the own room.
        private static void OnSceneLoaded(string scene)
        {
            if (scene == "PlayerRoom") LastWinners = 0;
        }

        // As the game does for two: the best total gets the crown and a token, all of them at a draw.
        private static void CrownWinners(Column[] columns, List<int> present)
        {
            LastWinners = 0;
            int Total(int slot) => int.Parse(columns[slot].totalStat.text);
            int best = 0;
            foreach (int slot in present) best = Mathf.Max(best, Total(slot));
            if (present.Count < 2) return;
            foreach (int slot in present)
            {
                if (Total(slot) != best) continue;
                LastWinners |= 1 << slot;
                RunData.GiveWinToken(slot);
                columns[slot].crownAnim.Play("CrownSpawn");
            }
        }

        // ---- results of a run ----

        // In units of the summary's canvas, which is about 270 high.
        private const float CardsTop = 29f, CardsWidth = 176f; // within "Skills"
        private const int RowNameSize = 10; // the pixel font is sharp in steps of 10
        private const float RowNameHeight = 12f;
        private const float BesideCards = 50f;    // free to the right of them
        private const float ShrinkForName = 0.9f; // a row gives up this much of its height...
        private const float LowerForName = 2.5f;  // ...and moves down, so that row and name are centred

        private const string RowName = "Name";

        // DeathSummaryUI.PlayerBuildRefs is private.
        private static readonly Type Row = AccessTools.Inner(typeof(DeathSummaryUI), "PlayerBuildRefs");
        private static readonly FieldInfo Rows = AccessTools.Field(typeof(DeathSummaryUI), "playerRefs");
        private static readonly FieldInfo Images = AccessTools.Field(typeof(DeathSummaryUI), "allImages");
        private static readonly FieldInfo ImageCount = AccessTools.Field(typeof(DeathSummaryUI), "imageCount");

        private static Text? _rowNameModel; // found together with everything for the rows

        private static Transform PlaceOf(object row) => (Transform)AccessTools.Field(Row, "objTrans").GetValue(row);

        private static float _rowScale = 1f; // of each row, before it is shrunk to the screen

        private static void ArrangeRows(DeathSummaryUI __instance)
        {
            _resultsOpen = __instance;
            _rowScale = 1f;
            if (((Array)Rows.GetValue(__instance)).Length < NetManager.MaxSlots && BeyondGame()) AddRows(__instance);
            var rows = (Array)Rows.GetValue(__instance);
            if (rows.Length <= GameSlots)
            {
                foreach (object two in rows) Fit((RectTransform)PlaceOf(two), 1f);
                return;
            }
            var present = Present();
            int count = Mathf.Max(present.Count, GameSlots);
            bool names = count > GameSlots;
            float scale = (float)GameSlots / count * (names ? ShrinkForName : 1f);
            _rowScale = scale;
            for (int place = 0; place < present.Count; place++)
            {
                // The row keeps its size, which places the pictures in it, and shrinks as a whole.
                var row = (RectTransform)PlaceOf(rows.GetValue(present[place]));
                float middle = 1f - (place + 0.5f) / count;
                row.anchorMin = new Vector2(0f, middle - 0.5f / GameSlots);
                row.anchorMax = new Vector2(1f, middle + 0.5f / GameSlots);
                row.anchoredPosition = new Vector2(0f, names ? -LowerForName : 0f);
                Fit(row, scale);
            }
        }

        private const float BesideRow = 6f; // free to the right of it, in units of the canvas

        // The game's row of seven arcana is wider than its place on a 4:3 screen. It shrinks as a whole until it fits;
        // on wider screens it keeps this scale.
        private static void Fit(RectTransform row, float scale)
        {
            row.localScale = new Vector3(scale, scale, 1f);
            if (!NetManager.SessionActive) return;
            float right = RightOfRow(row, out float limit, out float unit);
            float shrink = ScreenEdge.Shrink(row.position.x, right, limit - BesideRow * unit);
            if (shrink < 1f) row.localScale = new Vector3(scale * shrink, scale * shrink, 1f);
        }

        /// <summary>Where the row's arcana end; limit = the right side of the screen, unit = one unit of the canvas.</summary>
        internal static float RightOfRow(Transform row, out float limit, out float unit)
        {
            Canvas? canvas = null;
            for (Transform at = row; at != null; at = at.parent)
            {
                var one = at.GetComponent<Canvas>();
                if (one != null) canvas = one; // the outermost counts
            }
            var corners = new Vector3[4]; // the third is the upper right one
            float right = float.MinValue;
            foreach (var part in Need<Transform>(row, "Skills").GetComponentsInChildren<Image>(true))
            {
                part.rectTransform.GetWorldCorners(corners);
                right = Mathf.Max(right, corners[2].x);
            }
            unit = 1f;
            limit = float.MaxValue;
            if (canvas == null) return right;
            ((RectTransform)canvas.transform).GetWorldCorners(corners);
            limit = corners[2].x;
            unit = canvas.transform.lossyScale.x;
            return right;
        }

        private static void AddRows(DeathSummaryUI summary)
        {
            var old = (Array)Rows.GetValue(summary);
            var rows = Array.CreateInstance(Row, NetManager.MaxSlots);
            old.CopyTo(rows, 0);
            var images = new List<Image>((Image[])Images.GetValue(summary)); // what the summary hides when it closes
            var model = PlaceOf(old.GetValue(GameSlots - 1)).gameObject;
            bool all = Extend("list of results", copies =>
            {
                _rowNameModel = Need<Text>(summary.transform, "RunStats/Stage/Title");
                foreach (object row in old) Need<Transform>(PlaceOf(row), "Skills");
                for (int slot = GameSlots; slot < rows.Length; slot++)
                {
                    var copy = CopyOf(model, "Player" + slot);
                    copies.Add(copy);
                    rows.SetValue(RowOf(copy), slot);
                    images.AddRange(copy.GetComponentsInChildren<Image>());
                }
            });
            if (!all) return;
            Rows.SetValue(summary, rows);
            Images.SetValue(summary, images.ToArray());
            ImageCount.SetValue(summary, images.Count);
        }

        private static object RowOf(Transform copy)
        {
            object row = Activator.CreateInstance(Row, true);
            AccessTools.Field(Row, "objTrans").SetValue(row, copy);
            AccessTools.Field(Row, "outfitImage").SetValue(row, WithOwnMaterial(Need<Image>(copy, "Outfit/OutfitImage")));
            AccessTools.Field(Row, "outfitSparkle").SetValue(row, Need<Image>(copy, "Outfit/OutfitEnhanced"));
            Fill(row, "skillIcons", i => Need<Image>(copy, $"Skills/Skill{i}/SkillIcon"));
            Fill(row, "skillBGs", i => Need<Image>(copy, $"Skills/Skill{i}/SkillBG"));
            Fill(row, "itemIcons", i => Need<Image>(copy, $"Items/Item{i}/ItemIcon"));
            Fill(row, "itemBGs", i => WithOwnMaterial(Need<Image>(copy, $"Items/Item{i}/ItemBG")));
            return row;
        }

        private static void Fill(object row, string field, Func<int, Image> at)
        {
            var images = (Image[])AccessTools.Field(Row, field).GetValue(row);
            for (int i = 0; i < images.Length; i++) images[i] = at(i);
        }

        // Colours are set on the material, which a copy shares with its model.
        private static Image WithOwnMaterial(Image image)
        {
            image.material = new Material(image.material);
            return image;
        }

        // The name appears together with the row, above its arcana.
        private static void ShowRowName(object row, int slot)
        {
            var present = Present();
            if (present.Count <= GameSlots || !present.Contains(slot)) return;
            var cards = PlaceOf(row).Find("Skills");
            var model = _rowNameModel!;
            var old = cards.Find(RowName);
            var name = (old != null ? old : CopyOf(model.gameObject, RowName)).GetComponent<Text>();
            name.transform.SetParent(cards, false);
            name.gameObject.SetActive(true);
            name.font = model.font; // depends on the language
            name.fontSize = RowNameSize;
            name.alignment = TextAnchor.LowerLeft;
            PlaceRowName(row, name, slot);
        }

        private static void PlaceRowName(object row, Text name, int slot)
        {
            // The letters keep their size while the row shrinks.
            float scale = PlaceOf(row).localScale.x;
            var place = name.rectTransform;
            place.anchorMin = place.anchorMax = place.pivot = Vector2.zero;
            place.anchoredPosition = new Vector2(0f, CardsTop);
            place.sizeDelta = new Vector2(CardsWidth * scale + BesideCards, RowNameHeight);
            place.localScale = new Vector3(1f / scale, 1f / scale, 1f);
            name.text = PlayerNames.Of(slot);
            FitName(name, place.rect.width, name.fontSize); // cut only: the pixel font keeps its size
        }

        private static void RefitRows(DeathSummaryUI summary)
        {
            var rows = (Array)Rows.GetValue(summary);
            for (int slot = 0; slot < rows.Length; slot++)
            {
                object row = rows.GetValue(slot);
                Fit((RectTransform)PlaceOf(row), _rowScale);
                var name = PlaceOf(row).Find("Skills/" + RowName);
                if (name != null && name.gameObject.activeSelf) PlaceRowName(row, name.GetComponent<Text>(), slot);
            }
        }

        // The game hides only the pictures.
        private static void HideRowNames(DeathSummaryUI __instance)
        {
            _resultsOpen = null;
            foreach (object row in (Array)Rows.GetValue(__instance))
            {
                var name = PlaceOf(row).Find("Skills/" + RowName);
                if (name != null) name.gameObject.SetActive(false);
            }
        }

        // The game loads the first two, one after the other.
        private static void LoadOtherRows(object __instance, bool win)
        {
            var rows = (Array)Rows.GetValue(GameUI.deathSummary);
            if (rows.Length <= GameSlots) return;
            ShowRowName(__instance, Array.IndexOf(rows, __instance));
            if (__instance != rows.GetValue(GameSlots - 1)) return;
            for (int slot = GameSlots; slot < rows.Length; slot++)
                AccessTools.Method(Row, "LoadPlayer").Invoke(rows.GetValue(slot), new object[] { GameController.playerScripts[slot], win });
        }
    }
}
