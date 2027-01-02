#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // clone-coin   a wizard with a Chaos Clone Dash, of the host and of the guest, dashes between two coins, and between two pieces of platinum, that lie where its clones come to rest.
    //              Read in the game: each clone slides off aslant at first (ChaosClone.InitFSM begins with Slide), rests 1.9 units ahead of the wizard's start and to its side (heard in the recording of
    //              2026-12-30_15-58-43: their second dash begins there), and dashes to its wizard 0.3 s after the cast. A piece flies by itself to a wizard within 3 units (PickupItem.FixedUpdate,
    //              autoPickup), and that place is 2.7 from the start: in that run the wizard had the coins before it dashed. So here the pieces lie still, on both screens.
    //              The game counts them for whatever is tagged as a player, so the clones take them.
    //   coin-<owner>, gem-<owner>   what the host has counted in this floor the guest has too, and it went to the clone there as well, not to the wizard
    // Co-op only: nothing lies on the floor of an arena but cards, and those are taken with the button.
    // Without the fix: in PickupSyncPatch.OwnerOf "return CollectorFromCollider(col);" and in RelayGoldCollected and RelayPlatCollected first "if (OwnerOf(touched) == null) return;": all four
    // fail, the guest has none of them. The purse says nothing here, as GoldBalance puts it right after a while; the sum of the floor and the platinum it does not.
    [Scenario("clone-coin")]
    internal sealed class CloneCoinProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel", Coin = "coin", Gem = "gem", Ready = "ready";
        private const int DashSlot = 1;
        private const float LimitSec = 20f, SettleSec = 0.8f, TapSec = 0.05f, AfterSec = 4f;
        private const float CloneAt = 1.9f;  // units, ahead of the wizard's start and to each side: there its clones rest
        private static int _byClones, _all; // host: what was taken since the step began
        private int _caster = -1, _goldBefore, _gemsBefore, _platBefore, _endsBefore;
        private bool _go, _pressed;
        private float _releaseAt = -1f;

        public CloneCoinProof(IScenarioHost test) : base(test, false)
        {
            GuestClaims.BelieveAll = true; // each wizard is given the dash
            InputCapture.SetScriptedProvider(Poll);
            if (!test.IsHostRole) return;
            foreach (var type in new[] { typeof(Gold), typeof(Platinum) })
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Platinum.OnTriggerStay2D)), prefix: new HarmonyMethod(typeof(CloneCoinProof), nameof(Touches)),
                    postfix: new HarmonyMethod(typeof(CloneCoinProof), nameof(Touched)));
        }

        private static bool IsTaken(PickupItem item) => item is Gold coin ? coin.isCollected : ((Platinum)item).isCollected;
        private static void Touches(PickupItem __instance, out bool __state) => __state = IsTaken(__instance);
        private static void Touched(PickupItem __instance, Collider2D __0, bool __state)
        {
            if (__state || !IsTaken(__instance)) return;
            _all++;
            if (__0.GetComponentInParent<ChaosClone>() != null) _byClones++;
        }

        private static string NameOfStep(string what, int caster) => $"{what}-{NameOf(caster)}";
        public override Func<IEnumerable<string>> StepNames => () => new[] { Coin, Gem }.SelectMany(what => new[] { 0, Guest }.Select(caster => NameOfStep(what, caster)));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            Order("shut"); // before anybody stands in the middle: the boss came and struck both wizards (15-58-43)
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = SpellSweepProof.OpenPlace(SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position);
            foreach (string what in new[] { Coin, Gem })
                foreach (int caster in new[] { 0, Guest })
                    yield return Only(NameOfStep(what, caster), () => UntilMet(NameOfStep(what, caster), attempt => Step(attempt, what, caster, middle)));
            Order("rest");
        }

        private IEnumerator Step(Attempt attempt, string what, int caster, Vector2 middle)
        {
            foreach (var left in SceneThings.All<PickupItem>())
                if (left.gameObject.activeSelf) left.Disable();
            Vector2 start = middle + 2f * CloneAt * Vector2.left;
            HostPlaces.Put(Wizard(caster), start);
            HostPlaces.Put(Wizard(Guest - caster), middle + 6f * Vector2.down);
            yield return Wait(SettleSec);
            Order("arm", caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            _all = _byClones = 0;
            foreach (float side in new[] { CloneAt, -CloneAt })
            {
                var item = FoundRelic.Drop(what == Coin ? ItemSpawner.PoolType.Gold : ItemSpawner.PoolType.Platinum, start + new Vector2(CloneAt, side), "", flies: false);
                item.autoPickup = false;
                if (item is Gold coin) coin.SetValue(CoinType.Bronze);
            }
            yield return Wait(SettleSec); // they lie on the guest's screen too
            int before = _all;
            Order("go", caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(AfterSec, () => _all >= 2);
            yield return Wait(2f * SettleSec); // until they are gone from both floors, and the clones too
            Order("count", caster.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => GuestSays() != "");
            string here = Counted(), there = GuestSays();
            string detail = $"{_all} taken on the host, {_byClones} of them by clones; gold, platinum, own platinum, and to whom (c: to its clone, w: to the wizard itself): host {here}, guest {there}";
            if (before > 0 || _byClones == 0)
            {
                attempt.Miss($"{(before > 0 ? "somebody had them before the dash" : _all == 0 ? "nobody came to them" : "no clone took anything")}; {detail}");
                yield break;
            }
            string[] host = here.Split(' '), guest = there.Split(' ');
            bool same = guest.Length == 4 && host[0] == guest[0] && host[1] == guest[1] && host[2] == guest[2];
            string due = caster + "c";
            bool toClone = guest.Length == 4 && guest[3].Split(',').Count(end => end == due) == _byClones && host[3].Split(',').Count(end => end == due) == _byClones;
            string name = NameOfStep(what, caster);
            if (same && toClone) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // Since the arming. "1c": it went to a clone of wizard 1; "1w": to that wizard itself.
        private string Counted()
        {
            var ends = FloorLootSync.CoinEnds.Skip(_endsBefore).Select(end => end.Taker + (end.ToClone ? "c" : "w")).ToArray();
            return $"{GameController.levelGold - _goldBefore} {GameController.levelPlat - _gemsBefore} {Player.platWallet.balance - _platBefore} {(ends.Length == 0 ? "nobody" : string.Join(",", ends))}";
        }

        // Both screens, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order[1] == "rest" || Wizard(0) == null || Wizard(Guest) == null) return;
            if (SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room && room != null)
            {
                room.GetComponent<Collider2D>().enabled = false; // the boss must not come
                if (order[1] == "shut") Answer(order, Ready);
            }
            if (order[1] == "shut") return;
            foreach (var item in FloorLootSync.CoinsNow().Values) item.autoPickup = false; // they lie still
            int caster = int.Parse(order[2], CultureInfo.InvariantCulture);
            var wizard = Wizard(caster);
            if (order[1] == "arm")
            {
                _go = _pressed = false;
                _caster = caster;
                if (!IsFree(wizard)) return;
                if (wizard.assignedSkills[DashSlot]?.skillID != Player.ChaosCloneDash.staticID)
                {
                    wizard.AssignSkillSlot(DashSlot, Player.ChaosCloneDash.staticID, false, false);
                    return;
                }
                wizard.cooldownManager.ResetCooldowns();
                _goldBefore = GameController.levelGold;
                _gemsBefore = GameController.levelPlat;
                _platBefore = Player.platWallet.balance;
                _endsBefore = FloorLootSync.CoinEnds.Count;
                Answer(order, Ready);
            }
            else if (order[1] == "go") _go = true;
            else if (isNew && !Test.IsHostRole) Answer(order, Counted());
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            string button = InputCapture.GameplayActions[DashSlot];
            float now = Time.unscaledTime;
            if (_releaseAt >= 0f)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                state.MoveVector = Vector2.right;
                if (!held) _releaseAt = -1f;
            }
            else if (_go && !_pressed && _caster == InputCapture.LocalSlot && Own != null && IsFree(Own))
            {
                _pressed = true;
                state.MoveVector = Vector2.right;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _releaseAt = now + TapSec;
            }
            return state;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
