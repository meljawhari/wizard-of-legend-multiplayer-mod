#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // group-balance (2, 3 or 4 instances) and group-balance-versus: what the host option "Group Balance" gives a group of this size (GroupBalance.cs).
    // The same boss twice, first with Original, then By Group; with two wizards also with Harder, as By Group is the game's own for them.
    //   <preset>-boss-health   the fire boss has the game's health times 1 / 1.5 / 2, and every guest shows it
    //   <preset>-boss-form     the health that a later form sets, as the last boss's do, is that form's times the same, and the first one's comes back with it
    //   <preset>-small-boss    the same for a small boss
    //   <preset>-boss-stun     seven blows hold it as long as the game's own rule says with 1 / 0.9 / 0.83 of its time, and a guest's copy comes out of it when the host's does
    //   <preset>-chest         of a chest with one relic and one with one arcana there come 1 / 2 / 2 of each, no two alike, and they lie on every screen. Gold 1 / 1.5 / 2
    //   <preset>-floor         a floor has 0 / 1 / 1 rooms more than the game asked for (Harder for two: 1), all of them built, and the groups of its rooms 1 / 1.25 / 1.5 times the enemies
    // In versus nothing of it may happen, whatever is chosen: the same health and loot with Original and with Harder.
    // The numbers stand here once more, so that a wrong one in BalanceTable is noticed.
    //
    // Without the fix: in GroupBalance.cs, Works => false. Expected then: with three and four, and with Harder for two, every check but Original's fails.
    // Without the fix: versus is kept out twice, by the scene (the arena is no level of a run: no wizards are counted) and by "!GameController.pvp" in Works. Without both versus-same fails.
    [Scenario("group-balance")]
    [Scenario("group-balance-versus")]
    internal sealed class GroupBalanceProof : SweepSession, IAutoTestScenario
    {
        private const string BossScene = "FireBossLevel", FloorScene = "Ice", Kind = "Knight";
        private const string RelicChest = "TreasureChestMiniBossRush", ArcanaChest = "TreasureChestBossRush"; // one relic and 175 gold; one arcana: each time
        private const int ChestGold = 175, FormHealth = 1750, FormPriority = 5, Blows = 7, HoldMost = 2;
        private const float LimitSec = 20f, IntroSec = 30f, StunSec = 8f, BetweenSec = 0.1f, LandSec = 1.5f;
        private const string None = "none";
        private const float CoopGold = 1.1f, GoldRounding = 2f; // the game gives two a tenth more and rounds it up (193), the mod rounds once after it
        private const string SmallBoss = "SuperKnight";
        private static readonly string[] MoreFloors = { FloorScene, "Earth", "Fire" }; // a floor can have no group at all (2027-01-01_19-59-06)

        // By the number of wizards.
        private sealed class Expected
        {
            public readonly int Preset, Rooms, Loot;
            public readonly float Boss, Number, Stun, Gold;
            public Expected(int preset, float boss, float number, int rooms, float stun, int loot, float gold)
            {
                Preset = preset; Boss = boss; Number = number; Rooms = rooms; Stun = stun; Loot = loot; Gold = gold;
            }
        }

        private static Expected GamesOwn => new Expected(BalanceTable.Original, 1f, 1f, 0, 1f, 1, 1f);

        private Expected[] Turns => Guests == 1 ? new[] { GamesOwn, new Expected(BalanceTable.Scaled, 1f, 1f, 0, 1f, 1, 1f), new Expected(BalanceTable.Harder, 1.25f, 1.25f, 1, 0.9f, 1, 1f) }
            : Guests == 2 ? new[] { GamesOwn, new Expected(BalanceTable.Scaled, 1.5f, 1.25f, 1, 0.9f, 2, 1.5f) }
            : new[] { GamesOwn, new Expected(BalanceTable.Scaled, 2f, 1.5f, 1, 0.83f, 2, 2f) };

        // One blow as the game counts it, before the mod changes anything.
        private struct Hold
        {
            public float At, Each, Most, Grows;
        }

        private static readonly List<Hold> _holds = new List<Hold>();
        private static readonly List<int> _gold = new List<int>();
        private static readonly List<EnemyGroupRule.Group> _groups = new List<EnemyGroupRule.Group>(); // in the order in which the game places them
        private static EnemyGroupRule.Group? _outer, _group; // the one that is being placed, and the one of this call
        private static bool _hooked;
        private static int _roomsGame, _roomsAsked, _starts;
        private static readonly AccessTools.FieldRef<object, float> Each = AccessTools.FieldRefAccess<float>(typeof(Boss.BossHurtState), "baseHurtDuration");
        private static readonly AccessTools.FieldRef<object, float> Most = AccessTools.FieldRefAccess<float>(typeof(Boss.BossHurtState), "maxHurtDuration");
        private static readonly AccessTools.FieldRef<object, float> Grows = AccessTools.FieldRefAccess<float>(typeof(Boss.BossHurtState), "durationIncreaseMultiplier");

        private readonly int[] _full = new int[NetManager.MaxSlots];
        private float _bossHealth, _smallHealth;
        private bool _hurt;
        private float _hurtFrom, _hurtTo, _longest;
        private long _outAtMs; // by the host's clock: the boss came out of its last stun on this screen
        private int _good;

        public GroupBalanceProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
        }

        // Once a level is there: a hook on LootManager starts that class, which loads its relics (tools/PatchCheck/StartsTheGame.cs).
        private static void Hook()
        {
            _hooked = true;
            HarmonyMethod Own(string name, int priority) => new HarmonyMethod(typeof(GroupBalanceProof), name) { priority = priority };
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.DeclaredMethod(typeof(Boss.BossHurtState), "HandleDurationIncrease"), prefix: Own(nameof(Struck), Priority.First));
            h.Patch(AccessTools.Method(typeof(LootManager), "DropGold"), prefix: Own(nameof(GoldFalls), Priority.Last));
            var rooms = AccessTools.DeclaredMethod(typeof(LayoutGenerator), "SetGenerationVars");
            h.Patch(rooms, postfix: Own(nameof(RoomsOfTheGame), Priority.First));
            h.Patch(rooms, postfix: Own(nameof(RoomsWithOurs), Priority.Last));
            var group = AccessTools.DeclaredMethod(typeof(EnemyDecorator), "PlaceEnemyGroup");
            h.Patch(group, prefix: Own(nameof(GroupOfTheGame), Priority.First));
            h.Patch(group, prefix: Own(nameof(GroupWithOurs), Priority.Last));
            h.Patch(group, finalizer: Own(nameof(GroupIsPlaced), Priority.Last));
        }

        protected override string? CannotRun => Guests >= 1 && Guests <= 3 ? null : "this test is for two to four wizards";

        private static void Struck(object __instance, bool __0)
        {
            if (__0) _holds.Clear();
            _holds.Add(new Hold { At = Time.time, Each = Each(__instance), Most = Most(__instance), Grows = Grows(__instance) });
        }

        private static void GoldFalls(int __1) => _gold.Add(__1);

        private static void RoomsOfTheGame(int ___roomsRemaining)
        {
            _roomsGame = ___roomsRemaining;
            _starts++;
            _groups.Clear();
        }

        private static void RoomsWithOurs(int ___roomsRemaining) => _roomsAsked = ___roomsRemaining;

        // Before the mod's own hook: what the game wants, and whether the mod counts it as a part of the group that is being placed (EnemyGroupRule).
        private static void GroupOfTheGame(EnemyDecorator.EnemyGroup __1, out bool __state)
        {
            _group = new EnemyGroupRule.Group { Games = __1?.EnemyList.Count ?? 0, Within = _outer, LeftOut = (bool)AccessTools.Field(typeof(GroupBalance), "_placing").GetValue(null) };
            __state = _outer == null;
            if (__state) _outer = _group;
        }

        private static void GroupWithOurs(EnemyDecorator.EnemyGroup __1)
        {
            if (_group == null || _group.Games == 0) return;
            _group.Kinds = __1.EnemyList.Select(kind => kind.ToString()).ToArray();
            _groups.Add(_group);
        }

        private static void GroupIsPlaced(bool __state)
        {
            if (__state) _outer = null;
        }

        private static long HostMs => NetManager.LocalClockMs + NetManager.HostClockOffsetMs;

        // -- Every screen --------------------------------------------------------------------------

        protected override void EachFrame()
        {
            _longest = Mathf.Max(_longest, Time.unscaledDeltaTime);
            var boss = Versus ? null : AttackMeetsProof.FightingBoss();
            bool hurt = boss != null && boss.fsm.currentStateName == "Hurt";
            if (hurt && !_hurt) _hurtFrom = Time.time;
            if (!hurt && _hurt)
            {
                _hurtTo = Time.time;
                _outAtMs = HostMs;
            }
            _hurt = hurt;
            if (!Test.IsHostRole || !ScriptRuns) return;
            foreach (int slot in Party()) // the boss strikes them meanwhile, and a dead one would be one fewer
                if (Wizard(slot) is Player wizard && wizard.health != null && !wizard.IsDead)
                {
                    _full[slot] = Math.Max(_full[slot], wizard.health.CurrentHealthValue);
                    wizard.health.CurrentHealthValue = _full[slot];
                }
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            switch (order[1])
            {
                case "watch":
                    if (isNew)
                    {
                        _outAtMs = 0;
                        _longest = 0f;
                    }
                    if (AttackMeetsProof.FightingBoss() != null) Answer(order, "ready");
                    break;
                case "say-stun":
                    if (_outAtMs != 0) Answer(order, $"{_outAtMs} {Mathf.CeilToInt(1000f * _longest)}");
                    break;
                case "say-loot":
                    Answer(order, Lying());
                    break;
            }
        }

        // Relics and arcana on the floor of this screen, by name.
        private static string Lying()
        {
            var names = SceneThings.All<PickupItem>().Select(item => item is ItemDrop relic ? "relic:" + relic.itemID : item is SkillDrop arcana ? "arcana:" + arcana.skillID : "")
                .Where(name => name != "").OrderBy(name => name, StringComparer.Ordinal).ToArray();
            return names.Length == 0 ? None : string.Join(" ", names);
        }

        private bool AllSay(Predicate<string> right) => Party().TrueForAll(slot => slot == 0 || right(GuestSays(slot)));

        // -- The host's script -----------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            int before = Settings.GetInt(GroupBalance.PresetId);
            Say.Settled = true;
            if (Versus) yield return NothingInVersus();
            else
            {
                foreach (var turn in Turns)
                {
                    string name = BalanceTable.Presets[turn.Preset].Replace(" ", "");
                    Settings.Set(GroupBalance.PresetId, turn.Preset);
                    yield return Load(ScenarioGates.HubScene); // the enemies of every floor are stronger than those before, and begin anew here
                    if (!_hooked) Hook();
                    yield return Load(BossScene);
                    yield return MeetBoss();
                    yield return Health(name, turn);
                    Form(name, turn);
                    yield return Stun(name, turn);
                    yield return Small(name, turn);
                    yield return Chest(name, turn);
                    yield return Floor(name, turn);
                }
            }
            Settings.Set(GroupBalance.PresetId, before);
        }

        private void Tell(string name, bool right, string detail)
        {
            if (right) { _good++; Test.Pass(name, detail); }
            else Test.Fail(name, detail);
        }

        private IEnumerator MeetBoss()
        {
            yield return Until("free", LimitSec, () => Party().TrueForAll(slot => IsFree(Wizard(slot))));
            var room = SceneThings.One<BossRoomEventHandler>();
            HostPlaces.PutQuietly(Wizard(0), (Vector2)room.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            yield return Until("boss-fights", IntroSec, () => AttackMeetsProof.FightingBoss() != null);
        }

        private IEnumerator Health(string name, Expected turn)
        {
            var boss = AttackMeetsProof.FightingBoss()!;
            float health = boss.health.healthStat.ModifiedValue;
            if (turn.Preset == BalanceTable.Original) _bossHealth = health;
            int id = boss.GetComponent<EnemyNetId>().Id;
            bool Shown() => EveryGuest(g => g.World.Enemies.TryGetValue(id, out var seen) && seen.MaxHp == (int)health);
            yield return Within(LimitSec, Shown);
            Tell(name + "-boss-health", _bossHealth > 0f && Mathf.Abs(health - turn.Boss * _bossHealth) < 1f && Shown(),
                $"{health}, expected {_bossHealth} x {turn.Boss}; {Guests} guests {(Shown() ? "show it" : "do not show it")}");
        }

        private void Form(string name, Expected turn)
        {
            var stat = AttackMeetsProof.FightingBoss()!.health.healthStat;
            float before = stat.ModifiedValue;
            var form = new NumVarStatMod("GroupBalanceForm", FormHealth, FormPriority, VarStatModType.Override, false);
            stat.AddMod(form);
            float there = stat.ModifiedValue;
            stat.RemoveMod(form);
            Tell(name + "-boss-form", Mathf.Abs(there - turn.Boss * FormHealth) < 1f && Mathf.Abs(stat.ModifiedValue - before) < 1f,
                $"{there}, expected {FormHealth} x {turn.Boss}; then {stat.ModifiedValue} again, before it {before}");
        }

        private IEnumerator Small(string name, Expected turn)
        {
            var small = Enemy.Spawn(SmallBoss, (Vector2)Wizard(0).transform.position + 3f * Vector2.up, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(small);
            yield return Wait(0.5f); // Enemy.Start sets the health
            float health = small.health.healthStat.ModifiedValue;
            if (turn.Preset == BalanceTable.Original) _smallHealth = health;
            Tell(name + "-small-boss", _smallHealth > 0f && Mathf.Abs(health - turn.Boss * _smallHealth) < 1f, $"{health}, expected {_smallHealth} x {turn.Boss}");
            UnityEngine.Object.Destroy(small.gameObject);
            yield return Wait(0.5f);
        }

        private IEnumerator Stun(string name, Expected turn)
        {
            string check = name + "-boss-stun";
            Order("watch");
            yield return Until("guests-ready", LimitSec, () => AllSay(says => says == "ready"));
            var boss = AttackMeetsProof.FightingBoss()!;
            // It can be hurt in its rest. Sent there out of an attack that had just begun, its armor broke on a guest's screen and not on the host's, as no attack of the game ends
            // (2027-01-01_20-17-17, 0.07 s after a heel drop began): only before its first attack, or else its own rest.
            if (boss.fsm.currentStateName == "Ready") boss.fsm.ChangeState("Idle", true);
            yield return Until("boss-at-rest", LimitSec, () => EnemyKept.Rests(boss));
            _longest = 0f;
            _outAtMs = 0;
            _holds.Clear();
            for (int blow = 0; blow < Blows; blow++)
            {
                yield return Wait(BetweenSec);
                boss.health.CurrentHealthValue = (int)boss.health.healthStat.ModifiedValue; // who loses a third of it in one stun breaks free
                var by = Wizard(blow % (Guests + 1));
                boss.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillCategory = by.skillCategory, skillID = "GroupBalance", damage = 1, canHitStun = true, hitStunDurationModifier = 1f,
                    attackerPosition = by.transform.position,
                }, by);
            }
            yield return Within(StunSec, () => _outAtMs != 0);
            long here = _outAtMs;
            if (here == 0 || _holds.Count != Blows)
            {
                Tell(check, false, $"nothing was tested: {_holds.Count} of {Blows} blows held it, and it came out of its stun {(here == 0 ? "never" : "once")}");
                yield break;
            }
            // The game's rule (Boss.BossHurtState.HandleDurationIncrease), with the part of its time that this group has.
            float left = 0f;
            for (int i = 0; i < _holds.Count; i++)
            {
                var hold = _holds[i];
                left = i == 0 ? turn.Stun * hold.Each
                    : Mathf.Min(turn.Stun * hold.Most, left - (hold.At - _holds[i - 1].At) + hold.Grows * turn.Stun * hold.Each / (i + 1));
            }
            float expected = _holds[Blows - 1].At + left - _holds[0].At, was = _hurtTo - _holds[0].At;
            float pictures = HoldMost * _longest;
            bool right = Mathf.Abs(was - expected) <= pictures;
            Order("say-stun");
            yield return Within(LimitSec, () => AllSay(says => says != ""));
            string guests = "";
            foreach (int slot in Party())
            {
                if (slot == 0) continue;
                string[] said = GuestSays(slot).Split(' ');
                if (said.Length < 2) { right = false; guests += $"; guest {slot} saw no end of it"; continue; }
                var limit = TimeLimit.OfTheStream().And("two pictures there", 2f * int.Parse(said[1])).And("one picture here", 1000f * _longest);
                long late = long.Parse(said[0]) - here;
                right &= limit.Holds(late);
                guests += $"; guest {slot} {late} ms after it ({limit})";
            }
            Tell(check, right, $"{was:F3} s, expected {expected:F3} s within {pictures:F3} (x{turn.Stun} of {_holds[0].Each:F2} s for the first blow, most {_holds[0].Most:F2}){guests}");
        }

        private IEnumerator Chest(string name, Expected turn)
        {
            _gold.Clear();
            string before = Lying();
            Vector2 at = (Vector2)Wizard(0).transform.position;
            LootManager.DropLoot(RelicChest, at);
            LootManager.DropLoot(ArcanaChest, at);
            yield return Wait(LandSec);
            string here = Lying();
            Order("say-loot");
            yield return Within(LimitSec, () => AllSay(says => says == here));
            string[] things = here.Split(' ');
            int relics = things.Count(thing => thing.StartsWith("relic:", StringComparison.Ordinal)), arcana = things.Count(thing => thing.StartsWith("arcana:", StringComparison.Ordinal));
            int gold = _gold.Count == 0 ? 0 : _gold[0];
            bool right = before == None && relics == turn.Loot && arcana == turn.Loot && things.Distinct().Count() == things.Length
                && Mathf.Abs(gold - turn.Gold * ChestGold * CoopGold) <= GoldRounding && AllSay(says => says == here);
            string guests = string.Join(", ", Party().Where(slot => slot != 0).Select(slot => GuestSays(slot)).ToArray());
            Tell(name + "-chest", right, $"{relics} relics and {arcana} arcana, expected {turn.Loot} of each: {here}; gold {gold}, expected {turn.Gold * ChestGold * CoopGold} within {GoldRounding}; before it {before}; guests: {guests}");
        }

        private IEnumerator Floor(string name, Expected turn)
        {
            _starts = 0;
            yield return Load(FloorScene);
            int left = Traverse.Create(typeof(LayoutGenerator)).Field("roomsRemaining").GetValue<int>();
            Tell(name + "-rooms", _starts > 0 && _roomsAsked == _roomsGame + turn.Rooms && left <= 0,
                $"the game asked for {_roomsGame}, then {_roomsAsked}, expected {turn.Rooms} more; {left} not built; built {_starts} time(s)");
            for (int i = 1; i < MoreFloors.Length && _groups.Count == 0; i++) yield return Load(MoreFloors[i]);
            var whole = _groups.Where(group => group.Within == null).ToList();
            Tell(name + "-enemies", whole.Count > 0 && _groups.TrueForAll(group => EnemyGroupRule.IsRight(group, turn.Number)), whole.Count == 0 ? "nothing was tested: no group of enemies on three floors"
                : $"{whole.Sum(group => group.Games)} of the game, {whole.Sum(group => group.Kinds.Length)} now in {whole.Count} groups, expected x{turn.Number} in each: {EnemyGroupRule.Say(_groups)}");
        }

        // -- Versus -----------------------------------------------------------------------------------

        private IEnumerator NothingInVersus()
        {
            var seen = new List<string>();
            foreach (int preset in new[] { BalanceTable.Original, BalanceTable.Harder })
            {
                Settings.Set(GroupBalance.PresetId, preset);
                if (preset != BalanceTable.Original)
                {
                    Settings.Set(GroupBalance.LootId, BalanceTable.More);
                    Settings.Set(GroupBalance.GoldId, BalanceTable.More);
                }
                yield return Load(Arena.Scene);
                if (!_hooked) Hook();
                yield return Bell();
                _gold.Clear();
                Vector2 at = (Vector2)Wizard(0).transform.position;
                LootManager.DropLoot(RelicChest, at);
                LootManager.DropLoot(ArcanaChest, at);
                yield return Wait(LandSec);
                int things = Lying().Split(' ').Count(thing => thing != None);
                var knight = Enemy.Spawn(Kind, at + 3f * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                yield return Wait(LandSec);
                seen.Add($"{things} things, {(_gold.Count == 0 ? 0 : _gold[0])} gold, a knight with x{GroupBalance.HealthFactor(knight)} {knight.health.healthStat.ModifiedValue} health");
                knight.health.TakeDamage(new AttackInfo { damage = 9999 }, Wizard(0));
            }
            Tell("versus-same", seen[0] == seen[1] && (seen[0].StartsWith("2 things, 175 gold", StringComparison.Ordinal) || seen[0].StartsWith("2 things, 193 gold", StringComparison.Ordinal)), $"Original: {seen[0]}; the most of everything: {seen[1]}");
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host compares what the guests show
            int all = Versus ? 1 : 7 * Turns.Length;
            if (_good == all) Test.Pass("all-steps", $"{_good} of {all}");
            else Test.Fail("all-steps", $"only {_good} of {all} were good");
        }
    }
}
#endif
