#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // blow-owner          the bots fight a few enemies; then the test fells some, by a known wizard each
    // blow-owner-versus   they fight each other in the arena
    // signature-zone      every wizard stands in the zone of the water arena that charges the signature
    // The game knows whose blow it is only for its own two players (BlowOwner.cs). Run them with four copies.
    //   wizard-N-hits      the blows of each wizard count as that wizard's
    //   wizard-N-meter     they charge its signature
    //   meter-taken-back   a guest whose own screen alone calls its signature ready loses it soon: only the host fills meters
    //   wizard-N-defeats   the outfit that grows with every defeated enemy, worn by all, has grown by this wizard's own
    //                      defeats only, and as much on every screen. No screen of a guest has seen the blows.
    //   burn-counts, nobody-counts   the same for an enemy that burns to death, and for one that nobody felled
    //   summoned-counts-nobody       an enemy that another had summoned counts for nobody, on no screen. Only the host's
    //                                copy knows of the summoner; the guests read it from the death (EnemyDeath.Summoned).
    //                                The relic that grows with defeats and the vampire set ask the same of the enemy.
    //   killed-as-it-appears         and for one whose appearance and death reach a guest in the same frame
    //   shared-relic, friends        on each screen: a relic that works for everybody while two carry it (SharedRelics.cs)
    //   wizard-N-zone      its meter rises there, and shows the same on every screen
    //   zoom               the camera shows the farthest wizard, not only the first two. The start places are too close together for that:
    //                      it needs 17.6 units, so the last wizard is put far outside the arena. Without the Postfix of CameraUntetherPatch
    //                      it fails on all four screens
    [Scenario("blow-owner")]
    [Scenario("blow-owner-versus")]
    [Scenario("signature-zone")]
    internal sealed class BlowOwnerProof : SoakSession, IAutoTestScenario
    {
        private const string FightScene = "IceBossLevel"; // always the same entrance, and empty
        private const string ZoneArena = "WaterRoom";
        private const string ZoneScenario = "signature-zone";
        private const float FightLimitSec = 120f;
        private const float SpawnDistance = 3f;
        private const float GrowsBy = 0.0025f; // the outfit, with each defeat
        private const float AttacksOverSec = 3f; // what the bots have cast must not hit the next enemy
        private const float SameGrowth = 0.0001f;
        private const float ZoneSec = 3f, AfterZoneSec = 1.5f;
        private const float OutsideStep = 0.6f;
        private const float SameCharge = 1f;
        private const float ZoomPerUnit = 0.42f, SameZoom = 0.2f;
        private const float ZoomsAt = 25f; // units above its place
        private const float BeforeFightSec = 6f;  // for the guests' own test
        private const float SettleSec = 1f;
        private const float TakenBackSec = 2f;    // by itself a full meter lasts longer

        private readonly string _growing = (string)AccessTools.Field(typeof(Outfit), "lvlStr").GetValue(null);
        private readonly bool _zone;
        private readonly float[] _meter = new float[NetManager.MaxSlots]; // the most each had
        private bool _dressed;

        public BlowOwnerProof(IScenarioHost test)
            : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal) || test.ScenarioName == ZoneScenario) =>
            _zone = test.ScenarioName == ZoneScenario;

        private static Player Wizard(int slot) => GameController.playerScripts[slot];

        protected override void EachFrame()
        {
            if (Versus || _dressed || Wizard(InputCapture.LocalSlot) == null) return;
            _dressed = true;
            Outfit.OutfitDict[_growing].unlocked = true; // in the sandbox save only
            Wizard(InputCapture.LocalSlot).EquipOutfit(_growing);
        }

        // Guest: fills its own meter on its own screen, as a fault would, and waits for the host's word to undo it.
        private float _freeSince = -1f, _readyAt = -1f, _goneAfter = -1f;
        private int _takenBack;
        private const string OwnMeter = "a guest calls its own signature ready";

        public new void Tick(float now)
        {
            base.Tick(now);
            if (Test.IsHostRole || _zone || _goneAfter >= 0f || SceneManager.GetActiveScene().name != (Versus ? Arena.Scene : FightScene)) return;
            var players = GameController.playerScripts;
            var own = players != null && !LoadingScreen.loading ? players[NetManager.OwnSlot] : null;
            if (own == null || (_freeSince < 0f && own.fsm.currentStateName != "Idle")) return;
            if (_freeSince < 0f) _freeSince = now;
            if (now - _freeSince < SettleSec) return;
            if (_readyAt < 0f)
            {
                _takenBack = OwnActionPrediction.StatTakenBack;
                if (own.overdriveReady) _readyAt = now;
                else
                {
                    Diagnostics.SyncRecorder.StepApart(OwnMeter, more: "snd/PlayerOverdrive,snd/PlayerOverdriveExpire,cos/OverdriveEffects");
                    own.OverdriveProgress = 100f; // the game calls it ready in its next frame
                }
            }
            else if (!own.overdriveReady)
            {
                _goneAfter = now - _readyAt;
                Diagnostics.SyncRecorder.StepOver(OwnMeter);
            }
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                if (_zone) PvpController.selectedRoomName = ZoneArena;
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
                if (_zone)
                {
                    yield return Zone();
                    yield break;
                }
            }
            else
            {
                yield return Load(FightScene);
                yield return Until("wizards-free", 30f, () => Wizard(0).fsm.currentStateName != "Paused");
                yield return Until("all-wear-it", 30f, () => Slots().All(s => Grown(s) > WorldView.GrowsNot && EveryGuest(g => GrownOn(g, s) > WorldView.GrowsNot)));
            }
            for (int slot = 0; slot <= Guests; slot++) Wizard(slot).OverdriveProgress = 0f;
            yield return Wait(BeforeFightSec);
            float until = Time.unscaledTime + FightLimitSec;
            Say.Mode = BotMode.Fight;
            yield return Until("fought", FightLimitSec + 5f, () => Fight() || Time.unscaledTime >= until);
            Say.Mode = BotMode.Idle;
            if (!Versus) yield return Defeats();
        }

        private bool Fight()
        {
            if (!Versus && !LivingEnemies().Any())
                for (int i = 0; i <= Guests; i++) Spawn(i);
            Heal();
            bool all = true;
            for (int slot = 0; slot <= Guests; slot++)
            {
                _meter[slot] = Mathf.Max(_meter[slot], Wizard(slot).OverdriveProgress);
                all &= Blows.DamageBy[slot] > 0 && _meter[slot] > 0f;
            }
            return all;
        }

        // Nobody falls.
        private void Heal()
        {
            foreach (int slot in Slots())
            {
                var health = Wizard(slot).health;
                health.CurrentHealthValue = (int)health.healthStat.ModifiedValue;
            }
        }

        private static Enemy Spawn(int beside) =>
            Enemy.Spawn("Knight", Wizard(beside).transform.position + SpawnDistance * Vector3.up, Level.levelContainer, false, true, false, true, false);

        // -- Whose defeat it is ------------------------------------------------------------------

        private IEnumerable<int> Slots() => Enumerable.Range(0, Guests + 1);

        private static float Grown(int slot) => OwnOutfit.LevelOf(Wizard(slot)) ?? WorldView.GrowsNot;
        private static float GrownOn(GuestReport guest, int slot) => guest.World.Wizards.TryGetValue(slot, out var body) ? body.Grown : WorldView.GrowsNot;

        private IEnumerator Defeats()
        {
            yield return Wait(AttacksOverSec);
            foreach (var left in LivingEnemies().ToList()) yield return Fell(left, "enemies-gone");
            for (int slot = 0; slot <= Guests; slot++) // each another number of them
                yield return Defeat($"wizard-{slot}-defeats", slot, slot + 1, target => Fell(target, "defeated", Wizard(slot)));
            yield return Defeat("burn-counts", Guests, 1, target => Burn(target, Wizard(Guests)));
            yield return Defeat("nobody-counts", -1, 1, target => Fell(target, "gone"));
            yield return Defeat("summoned-counts-nobody", -1, 1, target =>
            {
                target.summoned = true; // as a summoner does, on the host alone
                return Fell(target, "defeated", Wizard(1));
            });
            yield return KilledAsItAppears();
        }

        private IEnumerator Defeat(string check, int by, int times, Func<Enemy, IEnumerator> fell)
        {
            float[] expected = Expected(by, times);
            for (int i = 0; i < times; i++)
            {
                Heal();
                // A guest that still shows the one before would count as one that shows this one, which then fell after 26 ms.
                yield return Until("nobody-left", 15f, () => EveryGuest(g => g.World.Enemies.Count == 0));
                var target = Spawn(0);
                yield return Until("target-everywhere", 15f, () => EveryGuest(g => g.World.Enemies.Count > 0));
                yield return fell(target);
                yield return Until("target-gone-everywhere", 15f, () => EveryGuest(g => g.World.Enemies.Count == 0));
            }
            yield return Compare(check, expected, times);
        }

        private float[] Expected(int by, int times) => Slots().Select(s => Grown(s) + (s == by ? times * GrowsBy : 0f)).ToArray();

        // The guests' games stand still from before the enemy appears until after it has died.
        private IEnumerator KilledAsItAppears()
        {
            float[] expected = Expected(1, 1);
            Say.Stall = true;
            yield return Wait(0.3f); // a report is sent every 0.1 s
            var target = Spawn(0);
            yield return Wait(0.1f);
            yield return Fell(target, "defeated", Wizard(1));
            yield return Wait(1f);
            Say.Stall = false;
            yield return Until("target-gone-everywhere", 15f, () => EveryGuest(g => g.World.Enemies.Count == 0));
            yield return Compare("killed-as-it-appears", expected, 1);
        }

        private IEnumerator Compare(string check, float[] expected, int times)
        {
            yield return Wait(1f);
            var wrong = Slots().Where(s => Mathf.Abs(Grown(s) - expected[s]) > SameGrowth).Select(s => $"wizard {s} on the host's screen {Grown(s):F4}, not {expected[s]:F4}")
                .Concat(LaneLink.Guests.Values.SelectMany(g => Slots().Where(s => Mathf.Abs(GrownOn(g, s) - expected[s]) > SameGrowth)
                    .Select(s => $"wizard {s} on slot {g.Slot}'s screen {GrownOn(g, s):F4}, not {expected[s]:F4}"))).ToArray();
            Decide(check, wrong.Length == 0, wrong.Length == 0 ? $"{times} defeated, the same on every screen" : string.Join("; ", wrong));
        }

        private static IEnumerator Burn(Enemy target, Player by)
        {
            float next = 0f;
            yield return Until("burns", 20f, () =>
            {
                if (target.dotManager.ActiveDotCount > 0) return true;
                if (Time.unscaledTime < next) return false;
                next = Time.unscaledTime + 0.5f;
                target.health.CurrentHealthValue = (int)target.health.healthStat.ModifiedValue;
                target.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillCategory = by.skillCategory, skillID = "BurnReferee", damage = 1, elementType = ElementType.Fire,
                    burnChance = 100f, burnLevel = 1
                });
                return false;
            });
            target.health.CurrentHealthValue = 1;
            yield return Until("burnt", 20f, () => target == null || target.health.CurrentHealthValue <= 0);
        }

        // On each screen for itself, as the game does it when a relic is taken and put down.
        private void SharedRelic()
        {
            const string Gold = "GoldUp";
            int last = Guests;
            float Now() => LootManager.globalGoldModifier.CurrentValue;
            foreach (int slot in new[] { last - 1, last }) Wizard(slot).inventory.RemoveItem(Gold, true, false);
            float without = Now();
            foreach (int slot in new[] { last - 1, last }) Wizard(slot).inventory.AddItem(Gold, false, false);
            float with = Now();
            Wizard(last).inventory.RemoveItem(Gold, true, false);
            float one = Now();
            Wizard(last - 1).inventory.RemoveItem(Gold, true, false);
            Decide("shared-relic", with > without && one == with && Now() == without, $"{without} without, {with} with two, {one} with one, then {Now()}");

            string friend = BuffWithFriendship.staticID;
            int State() => (int)AccessTools.Field(typeof(BuffWithFriendship), "activeState").GetValue(Wizard(1).inventory.GetItem(friend));
            for (int slot = 1; slot <= last; slot++) Wizard(slot).inventory.AddItem(friend, false, false);
            int all = State();
            Wizard(last).inventory.RemoveItem(friend, true, false);
            int fewer = State();
            for (int slot = 2; slot < last; slot++) Wizard(slot).inventory.RemoveItem(friend, true, false);
            int alone = State();
            Wizard(1).inventory.RemoveItem(friend, true, false);
            Decide("friends", all == 3 && fewer == 3 && alone == 2, $"{all} with {last} carriers, {fewer} with one less, {alone} alone");
        }

        // -- The zone ----------------------------------------------------------------------------

        private IEnumerator Zone()
        {
            var zone = SceneThings.One<OverdriveRegenZone>();
            if (zone == null) { Abort("zone", $"there is none in {ZoneArena}"); yield break; }
            // Three of the four start places are in the zone, the last one is not.
            Vector2[] homes = Slots().Select(s => (Vector2)Wizard(s).transform.position).ToArray();
            Vector2 Outside(int slot) => homes[Guests] + new Vector2(OutsideStep * (slot - 1), 0f);
            foreach (int slot in Slots()) PlaceEverywhere(Wizard(slot), Outside(slot));
            yield return Wait(1f);
            foreach (int slot in Slots())
            {
                Wizard(slot).OverdriveProgress = 0f;
                yield return Until("meter-empty-everywhere", 10f, () => EveryGuest(g => ChargeOn(g, slot) < SameCharge));
                PlaceEverywhere(Wizard(slot), zone.GetComponent<Collider2D>().bounds.center);
                // What a guest shows is a moment old while the meter rises. The game keeps it for 0.75 s after the last
                // charge before it falls, so the highest value is the one that every screen must have shown.
                float highest = 0f;
                var shown = LaneLink.Guests.Values.ToDictionary(g => g.Slot, g => 0f);
                float leave = Time.unscaledTime + ZoneSec, end = leave + AfterZoneSec;
                bool left = false;
                yield return Until("zone-left", ZoneSec + AfterZoneSec + 5f, () =>
                {
                    if (!left && Time.unscaledTime >= leave)
                    {
                        left = true;
                        PlaceEverywhere(Wizard(slot), Outside(slot));
                    }
                    highest = Mathf.Max(highest, Wizard(slot).OverdriveProgress);
                    foreach (var g in LaneLink.Guests.Values) shown[g.Slot] = Mathf.Max(shown[g.Slot], ChargeOn(g, slot));
                    return Time.unscaledTime >= end;
                });
                float now = Wizard(slot).OverdriveProgress;
                Decide($"wizard-{slot}-zone", highest > 1f && now < highest && shown.Values.All(c => Mathf.Abs(c - highest) <= SameCharge),
                    $"up to {highest:F1}, on the guests' screens {string.Join(", ", shown.Values.Select(c => c.ToString("F1")).ToArray())}; {now:F1} after it left");
            }
            foreach (int slot in Slots()) PlaceEverywhere(Wizard(slot), homes[slot] + (slot == Guests ? ZoomsAt * Vector2.up : Vector2.zero)); // for the zoom
            yield return Wait(2f);
        }

        private static float ChargeOn(GuestReport guest, int slot) => guest.World.Wizards.TryGetValue(slot, out var body) ? body.Charge : -1f;

        private void Zoom()
        {
            Vector2 own = Wizard(InputCapture.LocalSlot).transform.position;
            float farthest = Slots().Where(s => Wizard(s) != null).Max(s => Vector2.Distance(own, Wizard(s).transform.position));
            float need = ZoomPerUnit * farthest, size = Camera.main.orthographicSize;
            Decide("zoom", need > CameraController.originalCameraSize + SameZoom && Mathf.Abs(size - need) <= SameZoom,
                $"{size:F2}, needed {need:F2} for {farthest:F1} units, {CameraController.originalCameraSize:F2} without a zoom");
        }

        protected override void Judge(bool isHost)
        {
            if (_zone) Zoom();
            else if (!Versus) SharedRelic();
            if (_zone) return;
            if (!isHost)
            {
                Decide("meter-taken-back", _goneAfter >= 0f && _goneAfter < TakenBackSec && OwnActionPrediction.StatTakenBack > _takenBack,
                    _readyAt < 0f ? "the meter never became ready here" : _goneAfter < 0f ? "it stayed ready"
                    : $"gone after {_goneAfter:F1} s, {OwnActionPrediction.StatTakenBack - _takenBack} taken back");
                return; // blows are decided on the host
            }
            for (int slot = 0; slot <= Guests; slot++)
            {
                Decide($"wizard-{slot}-hits", Blows.DamageBy[slot] > 0, $"{Blows.DamageBy[slot]} damage");
                Decide($"wizard-{slot}-meter", _meter[slot] > 0f, $"{_meter[slot]:F1} of the signature's 100");
            }
        }

        private void Decide(string check, bool good, string detail)
        {
            if (good) Test.Pass(check, detail);
            else Test.Fail(check, detail);
        }
    }
}
#endif
