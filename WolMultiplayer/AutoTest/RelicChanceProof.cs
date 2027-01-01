#if DEBUG
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // relic-chance (2 instances, in the hub). Both wizards carry the relic that swaps an arcana after a
    // few uses and the one that takes something away after a hit.
    //   1. Each player casts until the own arcana is swapped.
    //   2. The host hits its own wizard, on which both relics of the second kind take an arcana.
    // Every screen writes down what each arcana slot of both wizards held, one after the other. The
    // two lists must be the same: a screen that rolls for itself shows one arcana too many. The guest's
    // own chance to lose something is zero, so what it loses came from the host.
    //   3. The host lets the guest's RandomDisasters strike (the relic itself waits for a level) until
    //      all five kinds have come. Both screens note every meteor, boulder, blizzard, wave and bolt:
    //      as many of each kind, in the same places. The moments are compared by SyncCompare ("atk").
    //   4. The guest's wizard carries PlatFinderItem. Both screens show it parts of the map, the guest five hundred
    //      (a roll of its own would show about ten "!"), the host until it has found three times. Both screens must
    //      have shown three "!" over that wizard.
    //   5. Each screen gives the guest's wizard the relics of ShortBonuses one by one, starts their bonus and takes the relic
    //      away while it runs. The wizard's numbers must be as before. Without the fix: let ShortBonuses.Leaves begin with
    //      "return;". Expected then: bonus-goes-with-* fails for all five.
    //      The same for the critical chance of EmpowerBasicItem, which lasts as long as the relic. Without the fix: let
    //      ShortBonuses.TakesItsCritical do nothing. Expected then: bonus-goes-with-EmpowerBasicItem fails.
    //      Afterwards the end of the bonus comes all the same and must be no error. Without the fix: let ShortBonuses.HasItsWizard return true.
    //      Expected then: ends-without-* fails for CritAfterEvade and DamageOnStageLoad.
    //      The guest's screen then gives that wizard ReplaceNonCursedRelics beside a plain relic. The plain one must go, and the guest must pick none
    //      in its place (the host's list brings them). Without the fix: in RunRestore.NoNewRelic leave out _replacing. Expected then: guest-picks-no-relic fails.
    //   6. The host's wizard carries WindAuraItem, and wizards can hurt each other. The game's field then also picks the wizard that carries it, and that
    //      gust has no way to go: it stays. The guest has this wizard three hundredths of a unit elsewhere while it shows a gust. Each must go the
    //      same way on both screens, and at least one must have stayed. Without the fix: in RelicStrikes.ShowField work the way out from
    //      carrier.transform.position again. Expected then: gusts-go-the-same-way fails.
    [Scenario("relic-chance", 1)]
    internal sealed class RelicChanceProof : HubScenario
    {
        private const int Cast = 2; // the arcana slot
        private const int FirstExtra = 4;
        private const int Unlocked = 6;
        private const float TapSec = 1f, SettleSec = 3f, HitAgainSec = 4f, LimitSec = 150f;
        private const float StrikeSec = 1.5f, StrikesLimitSec = 90f;
        private const float SamePlace = 1f; // the blizzard and the wave move from the first frame on

        private readonly List<string>[,] _held;
        private readonly StageFile[] _files = { new StageFile("relic-chance-0"), new StageFile("relic-chance-1") };
        private string? _tap;
        private float _nextTap, _nextHit;
        private float _doneSince = -1f, _swappedSince = -1f;

        private static readonly System.Type[] Kinds =
            { typeof(MeteorStrike), typeof(BoulderDrop), typeof(Blizzard), typeof(PressureWave), typeof(ThunderBlast) };
        private readonly StageFile[] _strikeFiles = { new StageFile("relic-strikes-0"), new StageFile("relic-strikes-1") };
        private readonly List<Vector2>[] _strikes = Kinds.Select(k => new List<Vector2>()).ToArray();
        private static RelicChanceProof? _running;
        private float _strikesSince = -1f, _nextStrike, _lastStrike;
        private const int Finds = 3, GuestReveals = 500, AlertEmote = 2;
        private readonly StageFile[] _findFiles = { new StageFile("relic-finds-0"), new StageFile("relic-finds-1") };
        private float _findsSince = -1f, _countSince = -1f;
        private int _alerts;

        public RelicChanceProof(IScenarioHost host, int guests) : base(host, guests)
        {
            _held = new List<string>[guests + 1, FirstExtra + 2];
            for (int slot = 0; slot <= guests; slot++)
                for (int i = 0; i < _held.GetLength(1); i++) _held[slot, i] = new List<string>();
            _files[IsHost ? 0 : 1].Clear();
            _strikeFiles[IsHost ? 0 : 1].Clear();
            _findFiles[IsHost ? 0 : 1].Clear();
            _gustFiles[IsHost ? 0 : 1].Clear();
        }

        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        protected override void Begin(float now)
        {
            AccessTools.Field(typeof(LoseArcanaRelicOnHurtChance), "stealChance").SetValue(null, IsHost ? 1f : 0f);
            _running = this;
            foreach (var kind in Kinds)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(kind, kind == typeof(MeteorStrike) ? "Initialize" : "Start"),
                    postfix: new HarmonyMethod(typeof(RelicChanceProof), nameof(NoteStrike)));

            // Only here: which arcana are unlocked is each player's own.
            var own = Wizard(InputCapture.LocalSlot);
            var spare = own.skillsDict.Values
                .Where(s => !s.isBasic && !s.isDash && !own.assignedSkills.Contains(s))
                .OrderBy(s => s.skillID, System.StringComparer.Ordinal).ToList();
            for (int i = 0; i < 2; i++) own.AssignSkillSlot(FirstExtra + i, spare[i].skillID, false, false);
            foreach (var skill in spare.Skip(2).Take(Unlocked)) skill.isUnlocked = true;

            for (int slot = 0; slot <= Guests; slot++)
            {
                var carried = Wizard(slot).inventory;
                // With nothing else to take, it is an arcana.
                foreach (string id in carried.itemDict.Values.Where(r => !r.isCursed).Select(r => r.ID).ToArray())
                    carried.RemoveItem(id, false, false);
                carried.AddItem(RandomSkillAfterUse.staticID, false, true);
                carried.AddItem(LoseArcanaRelicOnHurtChance.staticID, false, true);
                if (slot == 1) carried.AddItem(RandomDisasters.staticID, false, true);
            }
        }

        protected override void Drive(InputState state)
        {
            if (_tap != null)
            {
                state.ReleasedButtons.Add(_tap);
                _tap = null;
                return;
            }
            if (Time.unscaledTime < _nextTap || _held[InputCapture.LocalSlot, Cast].Count > 1) return;
            _nextTap = Time.unscaledTime + TapSec;
            _tap = "Skill" + Cast;
            state.AimVector = Vector2.right;
            state.PressedButtons.Add(_tap);
            state.HeldButtons.Add(_tap);
        }

        protected override bool Act(float now)
        {
            if (_gustsSince >= 0f) return ActGusts(now);
            if (_findsSince >= 0f) return ActFinds(now);
            if (_strikesSince >= 0f)
            {
                if (ActStrikes(now)) BeginFinds(now);
                return false;
            }
            WriteDown();
            bool swapped = true, lost = true;
            for (int slot = 0; slot <= Guests; slot++)
            {
                swapped &= _held[slot, Cast].Count > 1;
                lost &= Losses(slot) > 0;
            }
            if (!swapped) _swappedSince = -1f;
            else if (_swappedSince < 0f) _swappedSince = now;
            if (IsHost && swapped && !lost && now - _swappedSince > SettleSec && now >= _nextHit)
            {
                _nextHit = now + HitAgainSec;
                Wizard(0).health.TakeDamage(new AttackInfo { skillID = "RelicChanceTest", damage = 1 });
            }

            if (!swapped || !lost) _doneSince = -1f;
            else if (_doneSince < 0f) _doneSince = now;
            bool settled = _doneSince >= 0f && now - _doneSince > SettleSec;
            if (settled) _files[IsHost ? 0 : 1].Write(Everything());
            string other = settled ? _files[IsHost ? 1 : 0].Read() : "";
            if (other == "" && now - PhaseStart < LimitSec) return false;

            for (int slot = 0; slot <= Guests; slot++)
            {
                Check($"swapped-once-P{slot}", _held[slot, Cast].Count(id => id != "") == 2, Of(slot, Cast));
                Check($"lost-once-P{slot}", Losses(slot) == 1, $"{Losses(slot)} arcana lost");
            }
            Check("same-on-both-screens", other == Everything(), $"here {Everything()}, there {(other == "" ? "nothing" : other)}");
            AccessTools.Field(typeof(LoseArcanaRelicOnHurtChance), "stealChance").SetValue(null, 0f);
            // From here on only the relic's own; an arcana may have thrown meteors before.
            foreach (var places in _strikes) places.Clear();
            _strikesSince = now;
            _nextStrike = now + SettleSec; // the guest gets here a moment later
            return false;
        }

        // Where each strike begins. Meteors come from a pool and are used again, so they have no Start of their own.
        private static void NoteStrike(Component __instance) =>
            _running!._strikes[System.Array.IndexOf(Kinds, __instance.GetType())].Add(__instance.transform.position);

        private bool ActStrikes(float now)
        {
            bool all = _strikes.All(places => places.Count > 0), late = now - _strikesSince > StrikesLimitSec;
            if (IsHost)
            {
                for (int slot = 0; slot <= Guests; slot++) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                if (!all && !late)
                {
                    if (now < _nextStrike) return false;
                    _nextStrike = now + StrikeSec;
                    _lastStrike = now;
                    var relic = Wizard(1).inventory.itemDict[RandomDisasters.staticID];
                    AccessTools.Method(typeof(RandomDisasters), "SpawnDisaster").Invoke(relic, null);
                    return false;
                }
                if (now - _lastStrike < SettleSec) return false; // the second boulder, the slow message
                _strikeFiles[0].Write(Strikes());
            }
            string other = _strikeFiles[IsHost ? 1 : 0].Read();
            bool noAnswer = now - _strikesSince > StrikesLimitSec + 2f * SettleSec + 10f;
            if (other == "" && !noAnswer) return false;
            string own = Strikes();
            _strikeFiles[IsHost ? 0 : 1].Write(own);
            Check("all-disasters", all, own);
            Check("same-disasters", SameStrikes(own, other), $"here {own}, there {(other == "" ? "nothing" : other)}");
            return true;
        }

        private void BeginFinds(float now)
        {
            _findsSince = now;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(EmoteEmitter), "Emit"),
                postfix: new HarmonyMethod(typeof(RelicChanceProof), nameof(NoteEmote)));
            Wizard(1).inventory.AddItem(PlatFinderItem.staticID, false, true);
        }

        private static void NoteEmote(EmoteType __0, Vector3? __2)
        {
            if ((int)__0 == AlertEmote && __2 is Vector3 at && Vector2.Distance(at, Wizard(1).transform.position) < 2f) _running!._alerts++;
        }

        private bool ActFinds(float now)
        {
            if (_countSince < 0f)
            {
                if (now - _findsSince < SettleSec) return false; // the other screen has the relic too
                var relic = Wizard(1).inventory.itemDict[PlatFinderItem.staticID];
                var reveal = AccessTools.Method(typeof(PlatFinderItem), "OnMinimapReveal");
                if (IsHost)
                    for (int i = 0; i < 5000 && _alerts < Finds; i++) reveal.Invoke(relic, new object[] { true });
                else
                {
                    Diagnostics.SyncRecorder.StepApart("rooms are revealed another number of times");
                    for (int i = 0; i < GuestReveals; i++) reveal.Invoke(relic, new object[] { true });
                }
                _countSince = now;
                return false;
            }
            if (now - _countSince < 2f * SettleSec) return false; // the host's news
            _findFiles[IsHost ? 0 : 1].Write(_alerts.ToString());
            string other = _findFiles[IsHost ? 1 : 0].Read();
            if (other == "" && now - _findsSince < 60f) return false;
            Check("same-finds", _alerts == Finds && other == Finds.ToString(), $"{_alerts} marks here, {(other == "" ? "no count" : other)} there, expected {Finds}");
            foreach (var relic in ShortBonuses.Relics) CheckBonus(relic);
            CheckCritical();
            if (!IsHost) CheckPicks();
            BeginGusts(now);
            return false;
        }

        private const float GustsSec = 20f, SameWay = 0.05f, Hair = 0.03f;
        private const int EnoughGusts = 3;
        private readonly StageFile[] _gustFiles = { new StageFile("relic-gusts-0"), new StageFile("relic-gusts-1") };
        private readonly List<Vector2> _gusts = new List<Vector2>(); // the way of each, or zero
        private float _gustsSince = -1f, _gustsOver = -1f;

        private void BeginGusts(float now)
        {
            _gustsSince = now;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AirChannel), "Start"), postfix: new HarmonyMethod(typeof(RelicChanceProof), nameof(NoteGust)));
            if (IsHost) GameController.TogglePvpMode(true); // the guest follows
            else F4Patches.Harmony.Patch(AccessTools.Method(typeof(RelicStrikes), "ShowField"),
                prefix: new HarmonyMethod(typeof(RelicChanceProof), nameof(StandAHairOff)), finalizer: new HarmonyMethod(typeof(RelicChanceProof), nameof(StandAgain)));
            Wizard(0).inventory.AddItem(WindAuraItem.staticID, false, true);
        }

        private static void NoteGust(AirChannel __instance)
        {
            if (__instance.attack.atkInfo != null && __instance.attack.atkInfo.skillID == WindAuraItem.staticID) _running!._gusts.Add(__instance.targetVector);
        }

        private static void StandAHairOff(Player __0, out Vector3 __state)
        {
            __state = __0.transform.position;
            __0.transform.position = __state + Hair * Vector3.down;
        }

        private static void StandAgain(Player __0, Vector3 __state) => __0.transform.position = __state;

        private bool ActGusts(float now)
        {
            bool enough = _gusts.Count >= EnoughGusts && _gusts.Contains(Vector2.zero);
            if (IsHost)
            {
                for (int slot = 0; slot <= Guests; slot++) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                if (now - _gustsSince < SettleSec) return false; // the guest has the relic too
                if (_gustsOver < 0f)
                {
                    var field = Wizard(0).GetComponentInChildren<WindField>();
                    bool over = enough || field == null || now - _gustsSince > GustsSec;
                    if (field != null) AccessTools.Field(typeof(WindField), "atkChance").SetValue(field, over ? 0f : 1f);
                    if (!over) return false;
                    _gustsOver = now;
                }
                if (now - _gustsOver < SettleSec) return false; // the last ones are on their way
                _gustFiles[0].Write(Ways());
            }
            string other = _gustFiles[IsHost ? 1 : 0].Read();
            if (other == "" && now - _gustsSince < GustsSec + 2f * SettleSec + 10f) return false;
            _gustFiles[IsHost ? 0 : 1].Write(Ways());
            if (IsHost) GameController.TogglePvpMode(false);
            Check("gusts", enough, $"{_gusts.Count}, of which {_gusts.Count(way => way == Vector2.zero)} stayed at their wizard: {Ways()}");
            if (other == "") other = "none";
            string[] here = Ways().Split(' '), there = other.Split(' ');
            Check("gusts-go-the-same-way", _gusts.Count > 0 && other != "none" && here.Length == there.Length && !here.Where((way, i) => Vector2.Distance(At(way), At(there[i])) > SameWay).Any(),
                $"here {Ways()}, there {other}");
            return true;
        }

        private string Ways() => _gusts.Count == 0 ? "none" : string.Join(" ", _gusts.Select(way =>
            way.x.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "," + way.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).ToArray());

        // All in one frame: a coroutine runs at once up to its first wait, and nothing else can change a number in between.
        private void CheckBonus(System.Type type)
        {
            var wizard = Wizard(1);
            string id = (string)AccessTools.Field(type, "staticID").GetValue(null);
            // The true: one of them is cursed (DamageOnStageLoad), and the game keeps those otherwise (2026-12-28_15-59-31: "still there").
            if (wizard.inventory.ContainsItem(id)) wizard.inventory.RemoveItem(id, true, true);
            string before = Numbers();
            wizard.inventory.AddItem(id, false, true);
            var relic = wizard.inventory.itemDict[id];
            string without = Numbers();
            var start = AccessTools.GetDeclaredMethods(type).Only(m => typeof(System.Collections.IEnumerator).IsAssignableFrom(m.ReturnType), "the coroutine of " + type.Name);
            wizard.StartCoroutine((System.Collections.IEnumerator)start.Invoke(relic, null));
            string with = Numbers();
            wizard.inventory.RemoveItem(id, true, true);
            string after = Numbers();
            Check("bonus-goes-with-" + id, with != without && after == before,
                with == without ? "the bonus did not begin" : after == before ? "gone with the relic"
                    : "still there: " + string.Join(", ", after.Split('\n').Except(before.Split('\n')).ToArray()));
            if (!ShortBonuses.EndsLater.Contains(type)) return;
            // What the coroutine that still runs calls as the seconds are over.
            string said = "";
            var ends = AccessTools.DeclaredMethod(type, "SetModStatus");
            try { ends.Invoke(relic, ends.GetParameters().Select(_ => (object)false).ToArray()); }
            catch (System.Reflection.TargetInvocationException e) { said = e.InnerException!.GetType().Name; }
            Check("ends-without-" + id, said == "" && Numbers() == before, said == "" ? "nothing happened" : said);
        }

        // In one frame, and put back in it: nothing is sent in the starting room.
        private void CheckPicks()
        {
            var inventory = Wizard(1).inventory;
            string plain = CritChanceUp.staticID, replaces = ReplaceNonCursedRelics.staticID;
            var carried = inventory.itemDict.Keys.ToArray();
            inventory.AddItem(plain, false, true);
            inventory.AddItem(replaces, false, true);
            var left = inventory.itemDict.Keys.ToArray();
            inventory.RemoveItem(replaces, true, true);
            foreach (string id in inventory.itemDict.Keys.ToArray())
                if (!carried.Contains(id)) inventory.RemoveItem(id, true, true);
            foreach (string id in carried) if (!inventory.ContainsItem(id)) inventory.AddItem(id, false, true);
            Check("guest-picks-no-relic", left.Contains(replaces) && !left.Contains(plain) && !left.Except(carried).Any(id => id != replaces),
                $"carried {string.Join(" ", carried)}, then {string.Join(" ", left)}");
        }

        private void CheckCritical()
        {
            var inventory = Wizard(1).inventory;
            string id = EmpowerBasicItem.staticID;
            if (inventory.ContainsItem(id)) inventory.RemoveItem(id, false, true);
            string before = Numbers();
            inventory.AddItem(id, false, true);
            string with = Numbers();
            inventory.RemoveItem(id, false, true);
            string after = Numbers();
            Check("bonus-goes-with-" + id, with != before && after == before,
                with == before ? "the relic changed nothing" : after == before ? "gone with the relic"
                    : "still there: " + string.Join(", ", after.Split('\n').Except(before.Split('\n')).ToArray()));
        }

        private static string Numbers() => string.Join("\n", WizardLook.Capture(2).Split('\n')
            .Where(l => l.StartsWith("P1.stats") || l.StartsWith("P1.arcana")).OrderBy(l => l, System.StringComparer.Ordinal).ToArray());

        private string Strikes() => string.Join("|", _strikes.Select(places => string.Join(" ", places.Select(at =>
            at.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "," +
            at.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).ToArray())).ToArray());

        private static bool SameStrikes(string one, string two)
        {
            string[] a = one.Split('|', ' '), b = two.Split('|', ' ');
            if (string.Join("|", one.Split('|').Select(k => k.Split(' ').Length.ToString()).ToArray())
                != string.Join("|", two.Split('|').Select(k => k.Split(' ').Length.ToString()).ToArray())) return false;
            for (int i = 0; i < a.Length; i++)
                if ((a[i] == "") != (b[i] == "") || (a[i] != "" && Vector2.Distance(At(a[i]), At(b[i])) > SamePlace)) return false;
            return true;
        }

        private static Vector2 At(string place)
        {
            string[] parts = place.Split(',');
            return new Vector2(float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                               float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        }

        private void WriteDown()
        {
            for (int slot = 0; slot <= Guests; slot++)
                for (int i = 0; i < _held.GetLength(1); i++)
                {
                    var wizard = Wizard(slot);
                    if (wizard == null) continue;
                    var list = _held[slot, i];
                    string id = wizard.assignedSkills[i] != null ? wizard.assignedSkills[i].skillID : "";
                    if (list.Count == 0 ? id != "" : list[list.Count - 1] != id) list.Add(id);
                }
        }

        private int Losses(int slot) => Enumerable.Range(0, _held.GetLength(1)).Sum(i => _held[slot, i].Count(id => id == ""));

        private string Of(int slot, int i) => string.Join(">", _held[slot, i].Select(id => id == "" ? "none" : id).ToArray());

        private string Everything() => string.Join("; ", Enumerable.Range(0, Guests + 1).Select(slot =>
            $"P{slot} " + string.Join(" ", Enumerable.Range(0, _held.GetLength(1)).Select(i => Of(slot, i)).ToArray())).ToArray());
    }
}
#endif
