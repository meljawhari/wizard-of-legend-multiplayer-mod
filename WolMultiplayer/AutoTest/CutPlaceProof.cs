#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cut-place / cut-place-versus   the host's wizard is hit in the middle of each arcana that leaves something at its place as it ends (the table of DashEndPlace). As the news
    //                 comes, the guest's copy stands 2.5 units aside, with what it holds, as a wizard in a dash stands elsewhere on each screen.
    //   leaves-<arcana>        it ends from where the host's wizard was. What it held is let go where the host's was: here that is another 2.5 units behind its wizard, as after a long
    //                          picture in the middle of a dash. Without it (DashEndPlace as before LUNGEBEHIND: the distance from the wizard is kept) those that hold something fail, 2.5 units apart.
    //                          Of a Bubble Dash there are as many bubbles on both screens as well. Without StepShots.MakeAsTheyEnd the guest has two or three more.
    //                          And the six of the ring have the same numbers, though the guest's dash makes two or three more on its way that are taken back: the host tells by them which
    //                          bubble has met somebody. Without LateShots.IsAtItsEnd in AttackDice.Begin the last number differs.
    //                          Those that were made count, without what was taken back: some burst at the other wizard in the same picture, on each screen others.
    //   leaves-falling-<arcana> the same when the host's wizard falls into a pit in the middle of a Frost Wing Dash
    //   leaves-iced-<arcana>    the same for those that count from the wizard, when a blow freezes it in the first picture: the ice ends the cast a picture later, and the host's wizard has gone on by then.
    //                          Without DashEndPlace.Told the host's ends 0.4 units and more further on than the guest's. Without StepShots.IceComes the host can have a bubble more.
    //   leaves-over-<arcana>   the same when the host's cast has let go of its thing by itself and runs on: the blow comes in that moment, and the guest's copy, which is made to hold its thing a little
    //                          longer, lets go of it where the host's did. Without DashEndPlace.KeepPlace it is at the host's wizard.
    //   Without the fix: take a row out of DashEndPlace.Leave, and the step of that arcana fails. Leave out the line with DashEndPlace.Cut in LateShots.EndByFall, and
    //   leaves-falling fails. Leave out the BodyMoves.By in DashEndPlace.ToThePlace, and those fail that hold something, 5 units apart.
    [Scenario("cut-place")]
    [Scenario("cut-place-versus")]
    internal sealed class CutPlaceProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel";
        private const int Dash = 1, Spell = 2;
        private const float LimitSec = 20f, SettleSec = 0.8f, TapSec = 0.03f, Apart = 2.5f, Near = 0.1f;
        private const int Tries = 3; // a guest whose picture was slow had not begun when the news came, or held nothing yet
        private const float LowerInTheRoom = 3f; // units: something that can be struck stands at the upper end of the room, and the last bubble just reached it on one screen
        private const float IntoIt = 0.08f; // s: the guest's copy has begun by then, and the shortest dash still runs
        private static readonly Vector2 Aside = new Vector2(0f, -2.5f);

        private static CutPlaceProof? _running;
        private string _mode = "";
        private Player.SkillState? _cast; // of the host's wizard, on this screen
        private bool _falls, _ices, _over, _pressed, _hurt, _patched, _isAside;
        private Vector2 _stood; // guest: the copy, before it was put aside. Host: where the blow with the ice met it
        private float _wentOn; // host: from there until the ice ended the cast
        private float _begunAt, _releaseAt = -1f;
        private int _endedIn = -1; // picture
        private bool _emptyHanded;
        private Vector2? _heldAt; // host: what it held, before the last step that had it
        private int _ahead; // guest: bubbles that its copy had made on the way beyond the host's when the news came
        private int _ring; // the numbers of the bubbles that it left as it ended, in one
        private int _bubbles, _backBefore; // made since the cast was ordered; taken back before it
        private string _left = ""; // where the wizard was as its arcana ended, and or what it held

        public CutPlaceProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            InputCapture.SetScriptedProvider(Poll);
        }

        // In a level, when the game's arcana have their data.
        private void Watch()
        {
            if (_patched) return;
            _patched = true;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(DashEndPlace), "Cut"), prefix: new HarmonyMethod(typeof(CutPlaceProof), nameof(StepAside)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(LateShots), "EndCast", new[] { typeof(Player), typeof(WizardHit), typeof(bool) }), prefix: new HarmonyMethod(typeof(CutPlaceProof), nameof(GoesAhead)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.BubbleDash), nameof(Player.BubbleDash.CreateBubbleProjectile)), postfix: new HarmonyMethod(typeof(CutPlaceProof), nameof(Bubble)));
            foreach (var type in LetGoEarly)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Player.FreezingLungeState.ExecuteSkill)), prefix: new HarmonyMethod(typeof(CutPlaceProof), nameof(Steps)) { priority = Priority.Last });
            foreach (var type in DashEndPlace.Leave.Keys)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Player.FreezingLungeState.OnExit)), prefix: new HarmonyMethod(typeof(CutPlaceProof), nameof(Ends)) { priority = Priority.Last },
                    finalizer: new HarmonyMethod(typeof(CutPlaceProof), nameof(StepBack)) { priority = Priority.Last });
        }

        // Host: where its thing is before each step. Guest: the copy stays at the step before it would let go, as one that is a picture behind.
        private static bool Steps(Player.SkillState __instance)
        {
            var test = _running;
            if (test == null || !test._over || test._mode != "cast" || !ReferenceEquals(__instance, test._cast) || !(DashEndPlace.HeldBy(__instance) is Component thing)) return true;
            if (test.Test.IsHostRole)
            {
                test._heldAt = thing.transform.position;
                return true;
            }
            if (test._begunAt == 0f) test._begunAt = Time.unscaledTime;
            if (Time.unscaledTime - test._begunAt < IntoIt) return true;
            SyncRecorder.StepApart("the cast of the copy stands still on this screen only, so that it still holds its thing");
            return false;
        }

        private static void Bubble(Player.SkillState __instance, BubbleProjectile ___currentBP)
        {
            if (_running == null || !ReferenceEquals(__instance, _running._cast)) return;
            _running._bubbles++;
            if (LateShots.IsAtItsEnd(__instance)) _running._ring = (_running._ring * 31 + (AttackDice.SeedOf(___currentBP) & 0xFFF)) & 0xFFFF;
        }

        // Guest: the news of the blow is here, and nobody has looked yet at what the cast made here. The copy goes on for some steps first, as the own dash of a guest is ahead of the host's.
        // Not in StepAside: by then the mod has taken back what was too much, and three bubbles more stayed (2026-12-29_23-00-26, 13 for 10).
        private static void GoesAhead(Player __0, WizardHit __1)
        {
            var test = _running;
            if (test == null || test._mode != "cast" || test._ahead != 0 || test.Test.IsHostRole || __0.playerID != 0 || __1.Cut == WizardHit.NoCast
                || !(test._cast is Player.BubbleDash dash) || !ReferenceEquals(__0.fsm.currentState, dash)) return;
            StepShots.CatchUp(__0, Dash, () => LateShots.SentBy(dash) < __1.Made + MoreOnTheWay);
            test._ahead = LateShots.SentBy(dash) - __1.Made;
        }

        // Guest: the mod has taken back what was too much, and nothing else of the news has been shown yet.
        private static void StepAside(Player wizard)
        {
            var test = _running;
            if (test == null || test._mode != "cast" || test._isAside || test.Test.IsHostRole || wizard.playerID != 0 || !ReferenceEquals(wizard.fsm.currentState, test._cast)) return;
            var thing = DashEndPlace.HeldBy(test._cast!);
            Vector2 its = thing != null ? (Vector2)thing.transform.position : Vector2.zero;
            test._emptyHanded = thing == null && DashEndPlace.Leave[test._cast!.GetType()] != "";
            test._isAside = true;
            test._stood = wizard.transform.position;
            if (test._ices) return; // the host's own step until the ice is what counts here, and the ice would show the wizard aside
            BodyMoves.By(wizard.transform, wizard.rigidbody2D, Aside);
            // One that hangs on the wizard has gone along.
            if (thing != null) BodyMoves.By(thing.transform, thing.GetComponent<Rigidbody2D>(), its + 2f * Aside - (Vector2)thing.transform.position);
        }

        // Both: after DashEndPlace has done its part, before the game does its own.
        private static void Ends(Player.SkillState __instance)
        {
            var test = _running;
            if (test == null || test._mode != "cast" || test._left != "" || !ReferenceEquals(__instance, test._cast) || !(test.Test.IsHostRole ? test._hurt : test._isAside)) return;
            var thing = DashEndPlace.HeldBy(__instance);
            Vector2 at = thing != null ? thing.transform.position : test._over && test._heldAt is Vector2 was ? was : (Vector2)__instance.parent.transform.position;
            test._endedIn = Time.frameCount;
            test._left = string.Join(",", new[] { at.x, at.y }.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());
        }

        private static void StepBack(Player.SkillState __instance)
        {
            var test = _running;
            if (test != null && test._ices && test._hurt && test._wentOn < 0f && ReferenceEquals(__instance, test._cast)) test._wentOn = Vector2.Distance(__instance.parent.transform.position, test._stood);
            if (test == null || !test._isAside || !ReferenceEquals(__instance, test._cast)) return;
            test._isAside = false;
            if (test._ices) return;
            // With the news of a fall the mod may have put it back already. Moved back once more, it fell 2.5 units further on: the sound of the fall was heard there
            // (2026-12-30_17-52-15, 53.6 s; the last fall of a run is not compared, and there had been one only).
            Vector2 at = __instance.parent.transform.position;
            if (Vector2.Distance(at, test._stood + Aside) > Vector2.Distance(at, test._stood)) return;
            BodyMoves.By(__instance.parent.transform, __instance.parent.rigidbody2D, -Aside);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            GuestClaims.BelieveAll = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            Vector2 middle = SpellSweepProof.OpenPlace(Versus ? 0.5f * (Vector2)(Wizard(0).transform.position + Wizard(Guest).transform.position)
                : (Vector2)SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position + LowerInTheRoom * Vector2.down);
            foreach (var type in DashEndPlace.Leave.Keys.OrderBy(type => type.Name, StringComparer.Ordinal)) yield return Only(NameOfStep(type, Hit), () => One(type, middle, Hit));
            foreach (var type in CountFromTheWizard) yield return Only(NameOfStep(type, Ices), () => One(type, middle, Ices));
            foreach (var type in LetGoEarly) yield return Only(NameOfStep(type, Over), () => One(type, middle, Over));
            yield return Only(NameOfStep(typeof(Player.FrostWingDash), Falls), () => One(typeof(Player.FrostWingDash), middle, Falls)); // the last one: it takes a while to come back
            Order("rest");
        }

        private const string Hit = "hit", Ices = "ices", Falls = "falls", Over = "over";
        private static readonly Type[] LetGoEarly = { typeof(Player.FreezingLungeState), typeof(Player.UseEarthDrill), typeof(Player.UsePiercingShock), typeof(Player.UseShieldCharge) };
        private static IEnumerable<Type> CountFromTheWizard => DashEndPlace.Leave.Where(one => one.Value == "").Select(one => one.Key).OrderBy(type => type.Name, StringComparer.Ordinal);
        private static string NameOfStep(Type type, string how) => (how == Falls ? "leaves-falling-" : how == Ices ? "leaves-iced-" : how == Over ? "leaves-over-" : "leaves-") + type.Name;
        public override Func<IEnumerable<string>> StepNames => () => DashEndPlace.Leave.Keys.Select(type => NameOfStep(type, Hit)).Concat(CountFromTheWizard.Select(type => NameOfStep(type, Ices)))
            .Concat(LetGoEarly.Select(type => NameOfStep(type, Over)))
            .Concat(new[] { NameOfStep(typeof(Player.FrostWingDash), Falls) });

        private IEnumerator One(Type type, Vector2 middle, string how)
        {
            string said = "";
            int tries = how == Ices ? IceTries : Tries;
            for (int nth = 1; nth <= tries; nth++)
            {
                yield return Try(type, middle, how, nth);
                said = GuestSays();
                if (how == Ices && _wentOn < Near) _left = ""; // no step of the physics between the blow and the ice: that shows nothing
                if (_left != "" && said != Nothing && !(how != Ices && type == typeof(Player.BubbleDash) && Read(said) is float[] now && now[4] <= 0f)) break; // a host that was slow had made all six
            }
            string name = NameOfStep(type, how), what = $"host {_left}, guest {said} (where the wizard or what it held was as it ended, bubbles, the numbers of its ring, how many more it had made on the way)";
            if (_left == "" || said == Nothing) what += $". The moment did not come in {tries} tries: look at the step first";
            if (how == Over && _left == "") what += "; the host's cast did not let go of its thing and run on";
            else if (how == Over && said == Nothing) what += "; the guest's copy held nothing as the word came";
            if (how == Ices && _wentOn < 0f) what += "; the ice did not end the cast";
            else if (how == Ices && _wentOn < Near) what += "; the host's wizard had not moved between the blow and the ice";
            else if (how == Ices && said == Nothing) what += "; the guest's copy had not begun as the word came";
            if (how == Ices) what += $"; the host's went on {_wentOn.ToString("F2", CultureInfo.InvariantCulture)} until the ice";
            if (how == Ices ? SamePlace(_left, said) : IsRight(_left, said, type == typeof(Player.BubbleDash))) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        private const string Nothing = "nothing"; // the moment never came there

        private IEnumerator Try(Type type, Vector2 middle, string how, int nth)
        {
            string number = nth.ToString(CultureInfo.InvariantCulture);
            Order("arm", type.Name, how, number);
            yield return Until("both-have-it", LimitSec, () => GuestSays() == "ready" && HostSays("ready"));
            for (int slot = 0; slot < 2; slot++)
            {
                Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                PlaceEverywhere(Wizard(slot), middle + slot * Apart * Vector2.up);
            }
            yield return Wait(SettleSec);
            Order("cast", type.Name, how, number);
            yield return Within(LimitSec, () => _left.Split(',').Length == Said);
            yield return Wait(SettleSec);
            Order("count", type.Name, how, number);
            yield return Within(LimitSec, () => GuestSays() != "");
        }

        private static bool SamePlace(string host, string guest) =>
            Read(host) is float[] here && Read(guest) is float[] there && Vector2.Distance(new Vector2(here[0], here[1]), new Vector2(there[0], there[1])) <= Near
                && here[2] == there[2] && here[3] == there[3];

        private const int IceTries = 8; // at 120 pictures a second every other one has no step of the physics
        private const int MoreOnTheWay = 3;
        private const int Said = 5; // numbers

        private static bool IsRight(string host, string guest, bool ahead)
        {
            float[]? here = Read(host), there = Read(guest);
            return here != null && there != null && Vector2.Distance(new Vector2(here[0], here[1]), new Vector2(there[0], there[1])) <= Near && here[2] == there[2] && here[3] == there[3]
                && (!ahead || there[4] > 0f); // else the step has shown nothing
        }

        private static float[]? Read(string said)
        {
            string[] parts = said.Split(',');
            return parts.Length == Said ? parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray() : null;
        }

        // Both copies, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            _mode = order[1];
            var wizard = Wizard(0);
            // In the picture after the end, when all that it left is there.
            if (_endedIn >= 0 && Time.frameCount > _endedIn)
            {
                _endedIn = -1;
                _left += "," + (_bubbles - (StepsCutProof.Back(0) - _backBefore)).ToString(CultureInfo.InvariantCulture) + "," + _ring.ToString(CultureInfo.InvariantCulture)
                    + "," + _ahead.ToString(CultureInfo.InvariantCulture);
            }
            switch (_mode)
            {
                case "arm":
                    Watch();
                    // Nobody walks through the door here, and the boss must not come (as in LandingCutProof).
                    if (!Versus && SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room && room != null) room.GetComponent<Collider2D>().enabled = false;
                    var made = wizard.skillsDict.Values.FirstOrDefault(skill => skill.GetType().Name == order[2]);
                    if (made == null || !IsFree(wizard) || BubblesOf(wizard) > 0) return; // those of the try before
                    if (!ReferenceEquals(wizard.assignedSkills[SlotOf(made)], made))
                    {
                        wizard.AssignSkillSlot(SlotOf(made), made.skillID, false, false);
                        return;
                    }
                    _cast = made;
                    _falls = order[3] == Falls;
                    _ices = order[3] == Ices;
                    _over = order[3] == Over;
                    _heldAt = null;
                    _wentOn = -1f;
                    _pressed = _hurt = _isAside = _emptyHanded = false;
                    _endedIn = -1;
                    _begunAt = 0f;
                    _left = "";
                    _bubbles = _ring = _ahead = 0;
                    _backBefore = StepsCutProof.Back(0);
                    for (int slot = 0; slot < 2; slot++) Wizard(slot).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "cast":
                    if (!Test.IsHostRole || _hurt || _cast == null || !ReferenceEquals(wizard.fsm.currentState, _cast)) return;
                    if (_begunAt == 0f) _begunAt = now;
                    if (_over ? _heldAt == null || DashEndPlace.HeldBy(_cast) != null : !_ices && now - _begunAt < IntoIt || DashEndPlace.Leave[_cast.GetType()] != "" && DashEndPlace.HeldBy(_cast) == null) return;
                    _hurt = true;
                    _stood = wizard.transform.position;
                    if (_falls) wizard.fsm.ChangeState("Fall", true);
                    else Blow(wizard, _ices);
                    break;
                case "count":
                    if (!Test.IsHostRole) Answer(order, _left == "" || _emptyHanded ? Nothing : _left);
                    break;
            }
        }

        private static int BubblesOf(Player wizard) => SceneThings.All<BubbleProjectile>().Count(one => one.gameObject.activeInHierarchy && ReferenceEquals(one.parentEntity, wizard));

        private static int SlotOf(Player.SkillState arcana) => arcana is Player.BaseDashState ? Dash : Spell;

        private static void Blow(Player wizard, bool ices)
        {
            var by = Wizard(Guest);
            wizard.health.invulnerable = false;
            // A Shield Charge and a Water Dash have a shield. A blow that it takes ends nothing, as in play: this one goes through.
            int through = 1 + 2 * wizard.health.CurrentShieldValue;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "CutPlace", damage = through, canHitStun = !ices, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
                elementType = ices ? ElementType.Water : ElementType.Neutral, freezeChance = ices ? 1e6f : 0f, freezeDuration = 0.3f,
            }, by);
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            if (_cast == null) return state;
            string button = InputCapture.GameplayActions[SlotOf(_cast)];
            if (_releaseAt >= 0f)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                if (!held) _releaseAt = -1f;
            }
            else if (Test.IsHostRole && _mode == "cast" && !_pressed && GameController.playerScripts != null && Own != null && IsFree(Own))
            {
                _pressed = true;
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
