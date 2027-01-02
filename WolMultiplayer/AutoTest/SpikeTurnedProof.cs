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
    // spike-turned          in the wide room of the ice boss
    // spike-turned-versus   in the arena
    // One wizard taps Earth Spike, each time a quarter further round: right, down, left, up. On the other screen the word of the way is held back until HideSec after a strike began
    // there, as when it is late, and the copy begins it a quarter further (LooksOn), so each strike is turned in its middle (SwingWays.Turn). Which ways and how many: SpikeTurnedPlan.
    //   turned-<caster>   on the other screen each strike that was turned goes off in its new direction: with the spike's own picture for the side and a burst of rock to the right and left,
    //                     without both up and down, as the game does it. At least Enough were turned to a side and Enough away from one.
    // Without the fix (SwingWays.TurnWhatItHolds, leave out NewDirection): both turned-* fail, "it went off as in the direction from before".
    [Scenario("spike-turned")]
    [Scenario("spike-turned-versus")]
    internal sealed class SpikeTurnedProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Spike = "EarthSpikeBasic", Ready = "ready";
        private const float ReadySec = 10f, LimitSec = 40f, HideSec = 0.01f, TapSec = 0.1f, TurnAfterSec = 0.15f;

        // HideSec: only the frame in which the strike begins. The recorder looks two frames later which way its attack has, and that has to be the right one by then
        // (rehearsal 2026-12-30_22-26-16, 0.05 s: "turned 90 degrees another way").
        // TurnAfterSec: so long after a strike began its wizard looks on to the next way. In quick pictures the copy began the strike when it had already done so, and was turned by two
        // quarters, from a side to a side (2026-12-31_06-21-08, 120 pictures: 0 to 2 of them went away from a side). The strikes are 0.28 s apart and more.
        private static SpikeTurnedProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("SpikeTurned", true, 0);
        private BossRoomEventHandler? _room;
        private int _caster, _begun, _toSide, _fromSide, _wrong, _lookedOn, _hid, _turnedBefore;
        private bool _plays, _down, _asks, _strikes, _burst, _picture;
        private float _hiddenUntil, _beganAt;
        private Vector2 _before; // the way in which the copy began
        private string _first = "";

        public SpikeTurnedProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            _running = this;
            InputCapture.SetScriptedProvider(Poll);
            HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(SpikeTurnedProof), name);
            var spike = typeof(Player.EarthSpikeBasic);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(spike, nameof(Player.EarthSpikeBasic.OnEnter)), prefix: Mine(nameof(Begins)), postfix: Mine(nameof(Begun)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(spike, nameof(Player.EarthSpikeBasic.ExecuteAttack)), prefix: Mine(nameof(GoesOff)), postfix: Mine(nameof(WentOff)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), nameof(ParticleEffect.Emit)), prefix: Mine(nameof(Bursts)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Chaos.AnimatorExtensions.AnimationExtension), nameof(Chaos.AnimatorExtensions.AnimationExtension.PlayDirectional), new[] { typeof(Animator), typeof(string), typeof(int), typeof(float) }),
                prefix: Mine(nameof(Shows)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosInputDevice), nameof(ChaosInputDevice.GetAimVector)), postfix: new HarmonyMethod(typeof(SpikeTurnedProof), nameof(LooksOn)) { priority = Priority.Last });
            foreach (var told in AccessTools.GetDeclaredMethods(typeof(NetManager)).Where(method => method.Name == nameof(NetManager.SwingTold)))
                F4Patches.Harmony.Patch(told, prefix: Mine(nameof(IsHidden)));
        }

        // -- The strikes on this screen ----------------------------------------------------------

        private static bool IsCopy(Player.SkillState spike) => _running is SpikeTurnedProof me && me._plays && spike.parent.playerID == me._caster && me._caster != InputCapture.LocalSlot;

        private static void Begins(Player.EarthSpikeBasic __instance)
        {
            if (!IsCopy(__instance)) return;
            _running!._hiddenUntil = Time.time + HideSec;
            _running._asks = true;
        }

        private static void Begun(Player.EarthSpikeBasic __instance)
        {
            if (_running is not SpikeTurnedProof me) return;
            me._asks = false;
            if (!me._plays || __instance.parent.playerID != me._caster) return;
            me._begun++;
            me._beganAt = Time.unscaledTime;
            me._before = __instance.inputVector;
        }

        // The copy looks a quarter further as it begins, like one whose input is ahead of the word. A basic arcana asks the input device itself (MovementCheck).
        private static void LooksOn(ref Vector2 __result)
        {
            if (_running is not SpikeTurnedProof me || !me._asks) return;
            me._lookedOn++;
            Diagnostics.SyncRecorder.StrikeTurned(me._caster);
            float x = __result.x, y = __result.y;
            SpikeTurnedPlan.Quarter(ref x, ref y);
            __result = new Vector2(x, y);
        }

        private static bool IsHidden(int __0, ref bool __result)
        {
            if (_running is not SpikeTurnedProof me || !me._plays || __0 != me._caster || Time.time >= me._hiddenUntil) return true;
            me._hid++;
            __result = false;
            return false;
        }

        private static void GoesOff(Player.EarthSpikeBasic __instance)
        {
            if (!IsCopy(__instance)) return;
            _running!._strikes = true;
            _running._burst = _running._picture = false;
        }

        private static void Bursts(ParticleEffect __instance)
        {
            if (_running is SpikeTurnedProof me && me._strikes && __instance is RockBurstDirectionalEffect) me._burst = true;
        }

        // Only the spike's own picture is begun this way inside of ExecuteAttack.
        private static void Shows(string __1)
        {
            if (_running is SpikeTurnedProof me && me._strikes && __1.StartsWith("Attack", StringComparison.Ordinal)) me._picture = true;
        }

        private static bool ToSide(Vector2 way) => Globals.GetPrimaryDirection(way, false, false) is FacingDirection.Left or FacingDirection.Right;

        private static void WentOff(Player.EarthSpikeBasic __instance)
        {
            if (_running is not SpikeTurnedProof me || !me._strikes) return;
            me._strikes = false;
            bool side = ToSide(__instance.inputVector), was = ToSide(me._before);
            me.Test.Note("strike", $"{me._begun}: began {me._before}, struck {__instance.inputVector}, burst {me._burst}, picture for the side {me._picture}");
            if (side != was)
            {
                if (side) me._toSide++;
                else me._fromSide++;
            }
            if (me._burst == side && me._picture == side) return;
            me._wrong++;
            if (me._first == "") me._first = $"began {me._before}, struck {__instance.inputVector}, burst {me._burst}, picture for the side {me._picture}";
        }

        // -- Host --------------------------------------------------------------------------------

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));
        private static string NameOfStep(int caster) => "turned-" + NameOf(caster);
        public override Func<IEnumerable<string>> StepNames => () => new[] { 0, Guest }.Select(NameOfStep);

        protected override void Judge(bool isHost) => _plays = false;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return Until("wizards-free", 30f, () => AllFree);
            foreach (int slot in new[] { 0, Guest })
            {
                int caster = slot;
                yield return Only(NameOfStep(caster), () => Step(caster));
            }
        }

        private IEnumerator Step(int caster)
        {
            var arena = Versus ? PvpMatchEnd.Controller : null;
            Vector2 middle = arena != null ? 0.5f * (VersusPlaces.Of(arena, 0) + VersusPlaces.Of(arena, Guest)) : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(caster), middle);
            PlaceEverywhere(Wizard(Guest - caster), middle + 7f * Vector2.down);
            string[] what = { caster.ToString() };
            Order("arm", what);
            yield return Within(ReadySec, () => HostSays(Ready) && GuestSays() == Ready);
            Order("go", what);
            yield return Within(LimitSec, () => Done && GuestSays() != "" && AllFree);
            yield return Wait(0.3f);
            string said = caster == 0 ? GuestSays() : Seen();
            string[] n = said.Split(';');
            string wrong = n.Length != 8 || int.Parse(n[1]) < SpikeTurnedPlan.Enough || int.Parse(n[2]) < SpikeTurnedPlan.Enough ? "nothing was tested, too few strikes were turned"
                : n[3] != "0" ? "it went off as in the direction from before" : "";
            said = $"the copy: {said}; each: strikes, turned to a side, turned away from one, wrong, the first wrong one; how often the aim was asked for as one began, the word was held back, the mod turned a swing";
            if (wrong == "") Test.Pass(NameOfStep(caster), said);
            else Test.Fail(NameOfStep(caster), $"{wrong} ({said})");
        }

        // -- Both --------------------------------------------------------------------------------

        private bool Done => _begun >= SpikeTurnedPlan.StrikesEach;
        private string Seen() => $"{_begun};{_toSide};{_fromSide};{_wrong};{_first.Replace(';', ',')};{_lookedOn};{_hid};{SwingWays.Turned - _turnedBefore}";

        // order: number, stage, slot of the caster
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (isNew)
            {
                _caster = int.Parse(order[2]);
                _plays = order[1] == "go";
                _begun = _toSide = _fromSide = _wrong = _lookedOn = _hid = 0;
                _turnedBefore = SwingWays.Turned;
                _first = "";
                _hiddenUntil = 0f;
                if (order[1] == "arm" && !Wears(Own)) Equip();
            }
            if (order[1] == "arm")
            {
                if (AllFree && Wears(Wizard(0)) && Wears(Wizard(Guest))) Answer(order, Ready);
            }
            else if (Done && IsFree(Wizard(_caster)) && !Test.IsHostRole) Answer(order, Seen());
        }

        private static bool Wears(Player wizard) => wizard.assignedSkills[0] != null && wizard.assignedSkills[0].skillID == Spike;

        private static void Equip()
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, 0, new RunArcana { Id = Spike });
            PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        // One press is one strike, however long it is held (rehearsal 2026-12-30_22-00-58: one strike in 40 s). The next strike has the next way.
        private InputState Poll()
        {
            var state = new InputState();
            if (_caster != InputCapture.LocalSlot || Own == null) return state;
            string button = InputCapture.GameplayActions[0];
            bool holds = _plays && !Done && Time.unscaledTime % (2f * TapSec) < TapSec;
            int way = _begun > 0 && Time.unscaledTime - _beganAt < TurnAfterSec ? _begun - 1 : _begun;
            state.AimVector = new Vector2(SpikeTurnedPlan.X(way), SpikeTurnedPlan.Y(way));
            if (holds)
            {
                state.HeldButtons.Add(button);
                if (!_down) state.PressedButtons.Add(button);
            }
            else if (_down) state.ReleasedButtons.Add(button);
            _down = holds;
            return state;
        }

        protected override void EachFrame()
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == Room) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }
    }
}
#endif
