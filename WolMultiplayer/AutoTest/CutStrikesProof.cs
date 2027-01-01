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
    // cut-strikes (2 instances): a Tele Strike is ended just after it met somebody, before a strike has come, as when the host's blow ends a guest's own cast.
    //   cut-<host|guest>-<co-op|versus>   the caster's screen ends the cast in the frame after the touch: no line of lightning may begin at 0, 0, the place of a strike that never came
    // It is cut by the test itself: a blow of the host's comes at that very moment only by chance (moments-2 2026-12-31_23-54-18, once).
    // Without the fix: in InReach.cs, StrikesEnd, "return;" as its first line: all four steps fail.
    //   met-UseFlameWolf-<co-op|versus>   the host's Flame Wolf meets somebody at once and its wizard is frozen in the next picture. The guest's copy touches nobody by itself, and the ice comes while the
    //                      word of the meeting still waits for that touch: its burst is seen all the same. Without the fix: in LateMeets.cs let WolfBurst begin with "return;".
    [Scenario("cut-strikes")]
    internal sealed class CutStrikesProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Skill2 = "Skill2", Other = "CutStrikesTest"; // a wide, empty room, whose middle is far from 0, 0
        private const int ArcanaSlot = 2;
        private const float ReadySec = 12f, RunSec = 12f, HoldSec = 0.1f, RetrySec = 1.5f, SeeSec = 0.5f, Before = 3f;

        private static CutStrikesProof? _test;
        private static readonly AccessTools.FieldRef<Player.TeleStrikeState, bool> HasMet = AccessTools.FieldRefAccess<Player.TeleStrikeState, bool>("targetHit");
        private static readonly System.Reflection.FieldInfo Rows = AccessTools.Field(typeof(Player.TeleStrikeState), "tshList");
        private static readonly System.Reflection.FieldInfo RowTo = AccessTools.Field(AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars"), "nextPos");

        private readonly BoolVarStatMod _survive = new BoolVarStatMod(Other, true, 0);
        private float _cutAt, _pressAt, _releaseAt;
        private bool _armed, _cast, _held;
        private int _done, _caster, _owed, _astray, _lines; // _owed: strikes that had not come as it was cut
        private BossRoomEventHandler? _room;

        public CutStrikesProof(IScenarioHost test) : base(test, false)
        {
            _test = this;
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(CutStrikesProof), name) { priority = Priority.First };
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "Update"), prefix: Own(nameof(Cut)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SectionedTrailEmitter), "Emit"), postfix: Own(nameof(Drawn)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FlameBurst), "CreateBurst", new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float), typeof(bool) }), postfix: Own(nameof(WolfBursts)));
        }

        private static string NameOfStep(int caster, bool versus) => "cut-" + NameOf(caster) + (versus ? "-versus" : "-co-op");

        private static IEnumerable<string> AllSteps() => new[] { false, true }.SelectMany(versus => new[] { NameOfStep(0, versus), NameOfStep(Guest, versus), NameOfWolf(versus) });

        public override Func<IEnumerable<string>> StepNames => AllSteps;

        private Vector2 Middle => _room!.transform.Find("BossSpawnPosition").position;

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (bool versus in new[] { false, true })
            {
                if (versus)
                {
                    GameController.TogglePvpMode(true); // the guest follows
                    yield return Wait(1f);
                }
                foreach (int caster in new[] { 0, Guest })
                    yield return Only(NameOfStep(caster, versus), () => CutStep(caster, versus));
                yield return Only(NameOfWolf(versus), () => WolfStep(versus));
            }
            GameController.TogglePvpMode(false);
        }

        private const string Wolf = "UseFlameWolf", WolfArm = "wolf-arm", WolfGo = "wolf-go";
        private const float WolfAhead = 1.4f, WaitsSec = 0.05f, IceSec = 0.6f; // WaitsSec: as long as the word waits for the copy's own touch (LateMeets.JustBegan)
        private const int WolfTries = 4;

        private static readonly AccessTools.FieldRef<Player.UseFlameWolf, bool> WolfMet = AccessTools.FieldRefAccess<Player.UseFlameWolf, bool>("targetHit");
        private bool _wolf, _wolfRuns, _iced;
        private float _wolfAt = -1f, _icedAt = -1f;
        private int _bursts;

        private static string NameOfWolf(bool versus) => "met-" + Wolf + (versus ? "-versus" : "-co-op");

        private static void WolfBursts()
        {
            if (_test is CutStrikesProof me && me._wolfRuns) me._bursts++;
        }

        // The time from the cast to the ice decides whether the word still waited; a slow picture can be longer than that, so it is tried again.
        private IEnumerator WolfStep(bool versus)
        {
            string name = NameOfWolf(versus), said = "";
            bool tested = false;
            for (int attempt = 0; attempt < WolfTries && !tested; attempt++)
            {
                Vector2 from = Middle + Vector2.left;
                yield return Within(ReadySec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                PlaceEverywhere(Wizard(0), from);
                PlaceEverywhere(Wizard(Guest), versus ? from + WolfAhead * Vector2.right : from + 6f * Vector2.left);
                Order(WolfArm, "0");
                yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
                Enemy? knight = null;
                if (!versus)
                {
                    knight = Enemy.Spawn("Knight", from + WolfAhead * Vector2.right, Level.levelContainer, false, true, false, true, false);
                    HarmlessEnemy.Make(knight);
                    knight.health.deathProof.AddMod(_survive);
                    knight.GetComponent<Rigidbody2D>().constraints = RigidbodyConstraints2D.FreezeAll;
                    yield return Within(2f, () => EnemyStateSync.HasId(knight));
                }
                yield return Wait(0.3f);
                Order(WolfGo, "0");
                yield return Within(RunSec, () => _icedAt > 0f && GuestSays() != "");
                said = GuestSays();
                tested = _iced && _bursts == 1 && said.StartsWith("True/", StringComparison.Ordinal);
                Order("rest", "0");
                if (knight != null) knight.health.deathProof.RemoveMod(_survive);
                if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = Other, damage = 99999 });
                yield return Wait(1.5f);
            }
            string detail = $"frozen here in the picture after the meeting {_iced}, bursts here {_bursts}; guest: {said} (the ice came while the word waited, bursts, seconds from the cast to the ice)";
            if (tested && said.Split('/')[1] == "1") Test.Pass(name, detail);
            else Test.Fail(name, (tested ? "" : "NOTHING WAS TESTED: the host's wolf met nobody, or the ice came too late on the guest; ") + detail);
            _done++;
        }

        private void RunWolf(string[] order)
        {
            var wizard = Wizard(0);
            bool runs = wizard.fsm.currentState is Player.UseFlameWolf;
            if (runs && _wolfAt < 0f) _wolfAt = Time.time;
            if (Test.IsHostRole && runs && !_iced && WolfMet((Player.UseFlameWolf)wizard.fsm.currentState))
            {
                _iced = true;
                _cast = false;
                var by = Wizard(Guest);
                wizard.health.invulnerable = false;
                wizard.health.TakeDamage(new AttackInfo
                {
                    entity = by, skillID = Other, damage = 1, attackerPosition = by.transform.position, elementType = ElementType.Water, freezeChance = 1e6f, freezeDuration = IceSec,
                }, by, true); // true: the chance is not lessened
            }
            if (_icedAt < 0f && _wolfAt > 0f && !runs) _icedAt = Time.time;
            if (!Test.IsHostRole && _icedAt > 0f && Time.time > _icedAt + SeeSec)
                Answer(order, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}/{1}/{2:F3}", _icedAt - _wolfAt < WaitsSec, _bursts, _icedAt - _wolfAt));
        }

        private IEnumerator CutStep(int caster, bool versus)
        {
            Vector2 from = Middle + Vector2.left;
            PlaceEverywhere(Wizard(caster), from);
            PlaceEverywhere(Wizard(caster == 0 ? Guest : 0), versus ? from + Before * Vector2.right : from + 6f * Vector2.left);
            string who = caster.ToString();
            Order("arm", who);
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("not ready on both screens");
            Enemy? knight = null;
            if (!versus)
            {
                knight = Enemy.Spawn("Knight", from + Before * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(knight);
                knight.health.deathProof.AddMod(_survive);
                knight.GetComponent<Rigidbody2D>().constraints = RigidbodyConstraints2D.FreezeAll;
                yield return Within(2f, () => EnemyStateSync.HasId(knight));
                yield return Wait(0.3f); // the guest shows it too
            }
            Order("go", who);
            string Said() => caster == 0 ? _cutAt > 0f && Time.time > _cutAt + SeeSec ? Result() : "" : GuestSays();
            yield return Within(RunSec, () => Said() != "");
            string said = Said();
            if (said == "") problems.Add("NOTHING WAS TESTED: the cast met nobody");
            else
            {
                string[] parts = said.Split('/');
                if (parts[0] == "0") problems.Add("NOTHING WAS TESTED: every strike had come before the cast was cut");
                if (parts[1] != "0") problems.Add($"{parts[1]} lines of lightning began at 0, 0");
            }
            string name = NameOfStep(caster, versus), detail = $"strikes that never came / lines from 0, 0 / lines: {said}";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            Order("rest", who);
            if (knight != null) knight.health.deathProof.RemoveMod(_survive);
            if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = Other, damage = 99999 });
            yield return Wait(1.5f);
        }

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // order: number, stage, caster
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            int caster = int.Parse(order[2]);
            bool casts = Test.IsHostRole == (caster == 0);
            switch (order[1])
            {
                case WolfArm:
                case "arm":
                    _wolf = order[1] == WolfArm;
                    if (isNew) Arm(caster, casts);
                    if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                    if (PlayerConfigSync.ArcanaOf(Wizard(caster).assignedSkills[ArcanaSlot]).Id != (_wolf ? Wolf : "TeleStrike")) return;
                    Wizard(caster).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "go":
                    _armed = casts;
                    _cast = casts && _cutAt == 0f;
                    if (casts && _cutAt > 0f && Time.time > _cutAt + SeeSec) Answer(order, Result());
                    break;
                case WolfGo:
                    if (isNew)
                    {
                        _wolfRuns = true;
                        if (!Test.IsHostRole)
                        {
                            ArcanaMeets.Blind = 0;
                            Diagnostics.SyncRecorder.StepApart("the wolf of the guest's copy touches nobody by itself: the host's word is all it has");
                        }
                        _cast = casts;
                    }
                    RunWolf(order);
                    break;
                case "rest":
                    ArcanaMeets.Blind = -1;
                    _armed = _cast = _wolfRuns = false;
                    break;
            }
        }

        private string Result() => $"{_owed}/{_astray}/{_lines}";

        private void Arm(int caster, bool casts)
        {
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _caster = caster;
            _cutAt = 0f;
            _owed = _astray = _lines = 0;
            _armed = _cast = _wolfRuns = _iced = false;
            _wolfAt = _icedAt = -1f;
            _bursts = 0;
            if (!casts) return;
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, ArcanaSlot, new RunArcana { Id = _wolf ? Wolf : "TeleStrike" });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private static bool Cut(Player.TeleStrikeState __instance)
        {
            if (!(_test is CutStrikesProof me) || !me._armed || me._cutAt > 0f || !HasMet(__instance) || __instance.parent != Wizard(me._caster)) return true;
            foreach (object row in (IList)Rows.GetValue(__instance))
                if ((Vector2)RowTo.GetValue(row) == Vector2.zero) me._owed++;
            me._cutAt = Time.time;
            Diagnostics.SyncRecorder.StepApart("the cast is ended on the caster's screen only");
            __instance.parent.fsm.ChangeState(__instance.parent.fsm.defaultStateName);
            return false;
        }

        private static void Drawn(Vector2 __0)
        {
            if (!(_test is CutStrikesProof me) || !me._armed) return;
            me._lines++;
            if (__0 == Vector2.zero) me._astray++;
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(Skill2);
            }
            else if (_held) state.HeldButtons.Add(Skill2);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + HoldSec;
                state.PressedButtons.Add(Skill2);
                state.HeldButtons.Add(Skill2);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int steps = AllSteps().Count(Test.Wants) * Test.Times;
            if (_done == steps) Test.Pass("all-tried", $"{_done} steps");
            else Test.Fail("all-tried", $"{_done} steps of {steps}");
        }
    }
}
#endif
