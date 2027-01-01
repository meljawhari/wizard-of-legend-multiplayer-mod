#if DEBUG
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // own-hud / -3p / -4p, in the hub, and own-hud-versus / -4p, in a round. Every guest takes a basic arcana of its
    // own and everybody casts. On each screen the bars on the left must show the own arcana, cooldown, health and
    // relics and open the own equipment menu on that side; on the right the list must have all others, by slot, with
    // the health and the charge that the host gives to them, and a full charge must be marked and go again. In the hub the level summary and the results of a run must list everybody, from left to right and
    // from top to bottom, each with the numbers, name and arcana that this test gave to that player. With
    // more than two, the level summary is first opened with one of its objects renamed: it must then still
    // open with the game's two columns, and wait for the button.
    [Scenario("own-hud", 1)]
    [Scenario("own-hud-3p", 2)]
    [Scenario("own-hud-4p", 3)]
    [Scenario("own-hud-versus", Versus + 1)]
    [Scenario("own-hud-versus-4p", Versus + 3)]
    internal sealed class OwnHudProof : HubScenario
    {
        private const int Versus = 1000;
        private const int Arcana = 2; // the slot that is cast
        private const float TapSec = 1.5f, TapsUntil = 6f;
        private const float BarAt = 7f;
        private const float NumbersAt = BarAt + Picture.HoldSec + 1f, NumbersSeenAt = NumbersAt + 3f;
        private const float FullAt = NumbersSeenAt + 2f, FullSeenAt = FullAt + 3f;
        private const float EmptyAt = FullSeenAt + Picture.HoldSec + 1f, EmptySeenAt = EmptyAt + 3f;
        private const float MenuAt = EmptySeenAt + 2f, MenuSeenAt = MenuAt + 2f;
        private const float MenuOffAt = MenuSeenAt + Picture.HoldSec + 1f, MenuGoneAt = MenuOffAt + 1.5f;
        private const float BrokenAt = MenuOffAt + 3f, BrokenSeenAt = BrokenAt + 3f, BrokenOffAt = BrokenSeenAt + 1f;
        private const float SummaryAt = BrokenOffAt + 3f, SummarySeenAt = SummaryAt + 3f;
        private const float SummaryOffAt = SummarySeenAt + Picture.HoldSec + 1f;
        private const float ResultsAt = SummaryOffAt + 3f, ResultsSeenAt = ResultsAt + 14f;
        private const float ResultsOffAt = ResultsSeenAt + Picture.HoldSec + 1f;

        private const byte NameId = 11;
        private const string Renamed = "Backdrop";

        private static readonly string[] Basics = { "WindSlashBasic", "AirSpinBasic", "WaterArcBasic", "AirDartBasic" };

        private readonly Queue<KeyValuePair<float, Action>> _steps = new Queue<KeyValuePair<float, Action>>();
        private float _nextTap = 1f;
        private int _menuTaps;
        private string? _held;
        private float _longestCooldown;
        private string _nameBefore = "";

        public OwnHudProof(IScenarioHost host, int arg) : base(host, arg % Versus, versus: arg >= Versus)
        {
            void At(float t, Action step) => _steps.Enqueue(new KeyValuePair<float, Action>(t, step));
            At(BarAt, CheckBar);
            At(NumbersSeenAt, () => CheckList("friends-health-and-charge", slot => HealthOf(slot), slot => ChargeOf(slot)));
            At(FullSeenAt, () =>
            {
                CheckList("friends-full-charge", slot => HealthOf(slot), slot => 1f);
                Picture.Take("own-hud-charged");
            });
            At(EmptySeenAt, () => CheckList("friends-charge-gone", slot => 1f, slot => 0f));
            At(MenuSeenAt, CheckMenu);
            At(MenuGoneAt, () => Check("own-menu-closed", EquipmentPanel.Box == null, "after the second press"));
            if (arg >= Versus)
            {
                At(MenuGoneAt + 1f, () => Settings.Set(NameId, _nameBefore));
                return; // no summary there
            }
            if (Guests > 1)
            {
                At(BrokenAt - 1f, () => Rename(Renamed, "NotThere"));
                At(BrokenAt, OpenSummary);
                At(BrokenSeenAt, CheckBroken);
                At(BrokenOffAt, MendSummary);
            }
            At(SummaryAt, OpenSummary);
            At(SummarySeenAt, CheckSummary);
            At(SummaryOffAt, CloseSummary);
            At(ResultsAt, () => GameUI.deathSummary.Activate(0.5f));
            At(ResultsSeenAt, CheckResults);
            At(ResultsOffAt, CloseResults);
            At(ResultsOffAt, () => Settings.Set(NameId, _nameBefore));
        }

        private static int OwnSlot => InputCapture.LocalSlot;
        private static Player Own => GameController.playerScripts[OwnSlot];
        private static LowerHUD Bar => GameUI.P1Hud; // on every screen

        // What the host gives to each wizard, different for each and never low.
        private static float HealthOf(int slot) => 0.4f + 0.1f * slot;
        private static float ChargeOf(int slot) => 0.2f + 0.2f * slot;

        protected override void Begin(float now)
        {
            _nameBefore = Settings.GetString(NameId);
            Settings.Set(NameId, NameOf(OwnSlot));
            if (OwnSlot == 0) return;
            // Both, as everywhere in the game: the bar does not follow AssignSkillSlot by itself.
            Own.AssignSkillSlot(0, Basics[OwnSlot], false, false);
            Own.lowerHUD.cooldownUI.RefreshEntries();
        }

        protected override void Drive(InputState state)
        {
            float t = Time.unscaledTime - PhaseStart;
            if (_held != null)
            {
                state.ReleasedButtons.Add(_held);
                _held = null;
                return;
            }
            if (t < TapsUntil && t >= _nextTap)
            {
                _nextTap = t + TapSec;
                _held = "Skill" + Arcana;
            }
            else if ((_menuTaps == 0 && t >= MenuAt) || (_menuTaps == 1 && t >= MenuOffAt))
            {
                _menuTaps++;
                _held = "EquipMenu";
            }
            if (_held == null) return;
            state.AimVector = Vector2.right;
            state.PressedButtons.Add(_held);
            state.HeldButtons.Add(_held);
        }

        protected override bool Act(float now)
        {
            float t = now - PhaseStart;
            if (t < BarAt && Bar.player == Own && ShowsCooldown(Entry(Arcana)))
                _longestCooldown = Mathf.Max(_longestCooldown, Own.assignedSkills[Arcana].cooldownRef.RemainingTime);
            if (IsHost && t >= NumbersAt && t < MenuAt) GiveNumbers(t);
            if (t >= FullAt && t < FullSeenAt) WatchMarks();
            if (_steps.Count > 0 && t >= _steps.Peek().Key) _steps.Dequeue().Value();
            return _steps.Count == 0;
        }

        private void GiveNumbers(float t)
        {
            foreach (var wizard in GameController.activePlayers)
            {
                if (wizard == null) continue;
                float health = t < EmptyAt ? HealthOf(wizard.playerID) : 1f;
                wizard.health.CurrentHealthValue = Mathf.RoundToInt(health * wizard.health.healthStat.ModifiedValue);
                wizard.OverdriveProgress = t < FullAt ? 100f * ChargeOf(wizard.playerID) : t < EmptyAt ? 100f : 0f;
            }
        }

        // A full one pulses: its color must be seen bright and faint.
        private readonly Vector2[] _marked = { Vector2.right, Vector2.right, Vector2.right, Vector2.right }; // least and most
        private void WatchMarks()
        {
            foreach (var row in FriendBars.Shown)
            {
                if (!GameController.playerScripts[row.Slot].overdriveReady) continue;
                float alpha = row.Charge.color.a;
                _marked[row.Slot] = new Vector2(Mathf.Min(_marked[row.Slot].x, alpha), Mathf.Max(_marked[row.Slot].y, alpha));
            }
        }

        // The others from top to bottom by slot, with name, health and charge; and the own bars on the left.
        private void CheckList(string name, Func<int, float> health, Func<int, float> charge)
        {
            const float Near = 0.02f;
            string shown = "";
            int next = 0, count = 0;
            float above = float.MaxValue;
            bool right = true;
            foreach (var row in FriendBars.Shown)
            {
                if (next == OwnSlot) next++;
                float y = row.Place.position.y;
                bool full = charge(row.Slot) >= 1f, pulsed = _marked[row.Slot].x < 0.6f && _marked[row.Slot].y > 0.8f;
                right &= row.Slot == next && y < above && row.Name.text == NameOf(row.Slot) && row.Place.gameObject.activeInHierarchy
                    && Mathf.Abs(row.Health.fillAmount - health(row.Slot)) < Near && Mathf.Abs(row.Charge.fillAmount - charge(row.Slot)) < Near
                    && (full ? pulsed : row.Charge.color.a == 1f);
                shown += $"[{row.Slot} {row.Name.text} health {row.Health.fillAmount:F2}/{health(row.Slot):F2} charge {row.Charge.fillAmount:F2}/{charge(row.Slot):F2}"
                    + $" alpha {row.Charge.color.a:F2}, seen {_marked[row.Slot].x:F2}-{_marked[row.Slot].y:F2}] ";
                above = y;
                next++;
                count++;
            }
            Check(name, right && count == Guests, $"{count} of {Guests}: {shown}");
            var own = Traverse.Create(GameController.playerStatusBars[0]);
            float ownHealth = own.Field("HPBarFill").GetValue<Image>().fillAmount, ownCharge = own.Field("overdriveBarFill").GetValue<Image>().fillAmount;
            Check("own-" + name, Mathf.Abs(ownHealth - health(OwnSlot)) < Near && Mathf.Abs(ownCharge - charge(OwnSlot)) < Near,
                $"health {ownHealth:F2}/{health(OwnSlot):F2} charge {ownCharge:F2}/{charge(OwnSlot):F2}");
        }

        private static Traverse Entry(int slot) =>
            Traverse.Create(((Array)Traverse.Create(Bar.cooldownUI).Field("cooldownEntries").GetValue()).GetValue(slot));

        // An arcana with several charges fills its border while a charge comes back and shows no time.
        // The game's remainingCD stays 0 for those.
        private static bool ShowsCooldown(Traverse entry) =>
            entry.Field("currentState").GetValue().ToString() == "Cooldown" && entry.Field("skillBorder").GetValue<Image>().fillAmount < 1f;

        private void CheckBar()
        {
            string shown = "";
            bool arcana = Bar.player == Own && Own.lowerHUD == Bar;
            for (int i = 0; arcana && i < Own.assignedSkills.Length; i++)
            {
                var skill = Own.assignedSkills[i];
                if (skill == null) continue;
                var icon = Entry(i).Field("skillIcon").GetValue<Image>();
                bool same = icon.sprite == IconManager.GetSkillIcon(skill.skillID) && Entry(i).Field("skillState").GetValue() == skill;
                shown += $"{skill.skillID}={same} ";
                arcana &= same;
            }
            Check("own-bar-arcana", arcana && Own.assignedSkills[0].skillID == Basics[OwnSlot],
                $"slot {OwnSlot}, bar of {SlotOf(Bar.player)}: {shown}");
            Check("own-bar-cooldown", _longestCooldown > 0f, $"up to {_longestCooldown:F2}s on arcana {Arcana}");

            var health = GameController.playerStatusBars[0];
            Check("own-bar-health", OwnStatusBar.HolderOf(health) == Own, $"health bar of {SlotOf(OwnStatusBar.HolderOf(health))}");
            int relics = health.itemStatusBar.itemWindow.playerID;
            Check("own-bar-relics", relics == OwnSlot && PlayerStatusBar.ItemWindows[OwnSlot] == health.itemStatusBar.itemWindow,
                $"relics of {relics}");

            Check("own-bars-left", OwnStatusBar.Box is ScreenBox at && at.Right < Screen.width * 0.5f
                && Bar.cooldownUI.transform.position.x < GameUI.P2Hud.cooldownUI.transform.position.x, $"health at {OwnStatusBar.Box?.Left:F0}-{OwnStatusBar.Box?.Right:F0}");
            var second = GameController.playerStatusBars[1];
            Check("no-bars-of-others", GameUI.P2Hud.player == null && !Traverse.Create(GameUI.P2Hud).Field("hudObj").GetValue<GameObject>().activeInHierarchy
                && OwnStatusBar.HolderOf(second) == null && !second.gameObject.activeInHierarchy,
                $"arcana of {SlotOf(GameUI.P2Hud.player)}, health of {SlotOf(OwnStatusBar.HolderOf(second))}");

            var panels = new[] { CharacterSelectUI.P1CharacterSelectUI, CharacterSelectUI.P2CharacterSelectUI };
            Check("no-join-panel", !Array.Exists(panels, p => p.gameObject.activeInHierarchy), "in the hub with everybody there");
            // The bar with the arcana, and the two panels that ask somebody to join.
            foreach (string menu in new[] { "CooldownUI", "PlayerCharacterSelectUI", "CharacterSelectUI" }) CoverageProbe.Hit("menu." + menu);
            Picture.Take("own-hud");
        }

        private static int SlotOf(Player? wizard) => wizard == null ? -1 : wizard.playerID;

        private void CheckMenu()
        {
            bool open = Traverse.Create(Bar).Field("equipMenuActive").GetValue<bool>();
            var reader = Traverse.Create(Bar).Field("equipMenu").Field("player").GetValue<Player>();
            Check("own-menu", open && reader == Own, $"open={open} of {SlotOf(reader)}");
            Check("own-menu-left", EquipmentPanel.Box is ScreenBox at && at.Left + at.Right < Screen.width, $"at {EquipmentPanel.Box?.Left:F0}-{EquipmentPanel.Box?.Right:F0}");
            CoverageProbe.Hit("menu.EquipMenu");
            Picture.Take("own-menu");
        }

        private static string NameOf(int slot) => "Tester" + slot;

        // What each player is given: 100, 200... damage with basic arcana, 10, 20... with the others.
        private static int BasicOf(int slot) => (slot + 1) * 100;
        private static int SpellOf(int slot) => (slot + 1) * 10;
        private static int EnemiesOf(int slot) => slot + 1;

        // Only on the host: the guests must get the numbers from there.
        private void OpenSummary()
        {
            if (!IsHost) return;
            foreach (var wizard in GameController.activePlayers)
            {
                void Give(PlayerEndStats.Stat stat, int value) =>
                    wizard.stats.ModifyValue(stat, value - wizard.stats.GetStatValue(stat, false));
                Give(PlayerEndStats.Stat.Basic, BasicOf(wizard.playerID));
                Give(PlayerEndStats.Stat.Spell, SpellOf(wizard.playerID));
                Give(PlayerEndStats.Stat.Enemies, EnemiesOf(wizard.playerID));
                Give(PlayerEndStats.Stat.Taken, 0);
                Give(PlayerEndStats.Stat.Spent, 0);
            }
            GameController.levelSummary.Activate(string.Empty);
        }

        private static List<LevelSummary.PlayerStatRef> VisibleColumns()
        {
            var columns = Traverse.Create(GameController.levelSummary).Field("playerStatRefs").GetValue<LevelSummary.PlayerStatRef[]>();
            var visible = new List<LevelSummary.PlayerStatRef>(columns);
            visible.RemoveAll(c => !c.buildName.gameObject.activeInHierarchy);
            visible.Sort((a, b) => a.buildName.transform.position.x.CompareTo(b.buildName.transform.position.x));
            return visible;
        }

        // Nobody spent gold, which gives the full bonus; no damage taken gives neither points nor a loss.
        private static bool IsColumnOf(LevelSummary.PlayerStatRef column, int slot)
        {
            var amounts = Traverse.Create(GameController.levelSummary);
            int enemies = EnemiesOf(slot) * amounts.Field("enemiesDefeatedMulti").GetValue<int>();
            int total = BasicOf(slot) + SpellOf(slot) + enemies + amounts.Field("goldBonusAmount").GetValue<int>();
            return column.buildName.text == NameOf(slot) && column.totalStat.text == total.ToString()
                && column.baseStat.text.StartsWith($"{BasicOf(slot)}\n{SpellOf(slot)}\n{enemies} ({EnemiesOf(slot)})\n");
        }

        private void CheckColumns(string name, int expected)
        {
            var columns = VisibleColumns();
            bool right = columns.Count == expected;
            string shown = "";
            for (int i = 0; i < columns.Count; i++)
            {
                bool own = IsColumnOf(columns[i], i);
                right &= own;
                var title = columns[i].buildName;
                shown += $"[{title.text} {columns[i].baseStat.text.Replace('\n', ' ')} = {columns[i].totalStat.text}, right={own}, "
                    + $"{title.fontSize}pt of {title.rectTransform.rect.width:F0}] ";
            }
            Check(name, right, $"{columns.Count} columns: {shown}");
        }

        private void CheckSummary()
        {
            CheckColumns("level-summary-everyone", Guests + 1);
            Picture.Take("level-summary");
        }

        private static void Rename(string from, string to) => GameController.levelSummary.transform.Find(from).name = to;

        private void CheckBroken()
        {
            CheckColumns("broken-summary-two-columns", 2);
            // The game's own Update reads Confirm only then.
            bool waits = Traverse.Create(GameController.levelSummary).Field("activated").GetValue<bool>();
            Check("broken-summary-waits", waits, $"activated={waits}");
        }

        // As a new summary: with the game's own two columns.
        private static void MendSummary()
        {
            CloseSummary();
            Rename("NotThere", Renamed);
            var columns = Traverse.Create(GameController.levelSummary).Field("playerStatRefs");
            var two = new LevelSummary.PlayerStatRef[2];
            Array.Copy(columns.GetValue<LevelSummary.PlayerStatRef[]>(), two, 2);
            columns.SetValue(two);
        }

        // As when the next level loads, which does not happen here.
        private static void CloseSummary()
        {
            TimeScaleController.Pause(false);
            GameController.PauseAllPlayers(false);
            AccessTools.Method(typeof(LevelSummary), "Reset").Invoke(GameController.levelSummary, null);
            GameController.levelSummary.gameObject.SetActive(false);
        }

        private void CheckResults()
        {
            var rows = new List<Traverse>();
            foreach (object row in (Array)Traverse.Create(GameUI.deathSummary).Field("playerRefs").GetValue())
                if (Traverse.Create(row).Field("outfitImage").GetValue<Image>().enabled) rows.Add(Traverse.Create(row));
            rows.Sort((a, b) => PlaceOf(b).position.y.CompareTo(PlaceOf(a).position.y));

            bool everyone = rows.Count == Guests + 1, names = true;
            string shown = "";
            for (int i = 0; i < rows.Count; i++)
            {
                var icon = rows[i].Field("skillIcons").GetValue<Image[]>()[0].sprite;
                bool own = i < Basics.Length && icon == IconManager.GetSkillIcon(Basics[i]);
                everyone &= own;
                var label = PlaceOf(rows[i]).Find("Skills/Name");
                string name = label != null && label.gameObject.activeInHierarchy ? label.GetComponent<Text>().text : "";
                names &= name == (Guests > 1 ? NameOf(i) : ""); // with two it looks as the game made it
                shown += $"[{name} {(icon != null ? icon.name : "no arcana")}, right={own}] ";
            }
            Check("results-everyone", everyone, $"{rows.Count} rows: {shown}");
            Check("results-names", names, shown);
            string ends = "";
            bool fit = true;
            foreach (var row in rows)
            {
                float right = EveryoneSummary.RightOfRow(PlaceOf(row), out float limit, out float unit);
                fit &= right <= limit;
                ends += $"{(limit - right) / unit:F1} ";
            }
            Check("results-fit", fit, $"free to the right of each row, in units of the canvas: {ends}at {Screen.width}x{Screen.height}");
            CoverageProbe.Hit("menu.DeathSummaryUI");
            Picture.Take("results");
        }

        private static Transform PlaceOf(Traverse row) => row.Field("objTrans").GetValue<Transform>();

        private static void CloseResults()
        {
            var summary = GameUI.deathSummary;
            summary.StopAllCoroutines();
            AccessTools.Method(typeof(DeathSummaryUI), "Deactivate").Invoke(summary, new object[] { 1f });
            AccessTools.Method(typeof(DeathSummaryUI), "ResetStats").Invoke(summary, null);
        }
    }
}
#endif
