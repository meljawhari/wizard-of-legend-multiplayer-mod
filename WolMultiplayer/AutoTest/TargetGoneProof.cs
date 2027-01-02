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
    // target-gone, target-gone-versus (2 instances): an enemy goes for something that is no wizard, and that is gone on the guest as the attack begins there (EnemyTarget.StandIn).
    //   <enemy>-<state>   the guest's copy begins the attack without an error, and turns the way the host's does, at the place where the thing was
    // On the host the thing is still there: the guest shows the attack a little later. The copy gets its lost target in the test (Lost), as its own look around would find a wizard.
    // A lancer and a blob read it at once (Enemy.AttackStateRotational), a super lancer in his hundred lances and a wind archer in states of their own; a rogue looks first and then does not turn.
    // The host's word names a place for what has no number since HELPERASAIM3, so the guest has to forget that word (Lost): else the lost thing is never asked for.
    // Without the fix (EnemySyncPatch.cs, StandIn: begin with "return;"): the lancer's and the super lancer's fail by the error, and the rogue's by the way it turns.
    // The wind archer's fails then only if GroundAims does not patch its volley either: that repair lets it ask for the place noted with the target, and no body.
    // A blob asks for that place by itself, so it needs neither. Its step shows that it leaps to that place; it fails if Refresh gives a copy whose target is gone the nearest wizard.
    // aim-<enemy>-minion, aim-<enemy>-thing: on the host an enemy goes for a minion of the guest's wizard, or for something that has no number (as a stone wall or a decoy has none),
    // and it is there on both screens. The guest's copy had a wizard before. It has to begin the attack at the same one, and find the same one when it looks around.
    // Without the fix (EnemySyncPatch.cs, EnemyTarget.Name: begin with "return SlotOf(entity);" after the two that it sets) the copy begins it at the wizard.
    [Scenario("target-gone")]
    [Scenario("target-gone-versus")]
    internal sealed class TargetGoneProof : SweepSession, IAutoTestScenario
    {
        private struct Case
        {
            public string Enemy;
            public Type State;
            public bool Turns; // its attack is turned to the target as it begins
            public string Name => $"{Enemy}-{State.Name}";
        }

        private static readonly Case[] Cases =
        {
            new Case { Enemy = "Lancer", State = typeof(Lancer.LancerAttackStateRotational), Turns = true },
            new Case { Enemy = "Rogue", State = typeof(Rogue.RogueAttackState), Turns = true },
            new Case { Enemy = "Blob", State = typeof(Blob.BlobAttackState), Turns = true },
            new Case { Enemy = "SuperLancer", State = typeof(SuperLancer.SuperLancerHundredLanceState) },
            new Case { Enemy = "WindArcher", State = typeof(WindArcher.WindArcherWindVolleyState) },
        };

        private const string Room = "IceBossLevel", Ready = "ready";
        private const float LimitSec = 20f, ShownSec = 1.5f, SettleSec = 1f, SameWay = 10f;
        private static readonly Vector2 Beside = new Vector2(1.2f, 1.6f);

        private static int _id = -1;        // guest: the enemy whose target is lost
        private static Type? _state;
        private static TargetInfo? _lost;   // guest: what it goes for; its object is destroyed
        private static string _began = "";  // guest: how the attack began: errors, how often it was given a target that is gone, the way of the attack
        private static int _faults, _given;
        private GameObject? _thing;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("TargetGone", true, 0);

        private struct Goal
        {
            public string Enemy;
            public Type State;
            public bool Minion; // else a thing without a number
            public string Name => $"aim-{Enemy}-{(Minion ? "minion" : "thing")}";
        }

        private static readonly Goal[] Goals =
        {
            new Goal { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState), Minion = true },
            new Goal { Enemy = "Lancer", State = typeof(Lancer.LancerAttackStateRotational), Minion = true },
            new Goal { Enemy = "BlobRoller", State = typeof(BlobRoller.BlobRollState) },
            new Goal { Enemy = "Rogue", State = typeof(Rogue.RogueAttackState) },
        };

        private const string Thing = "TargetThing", Nobody = "nobody";
        private const float MinionSec = 60f;
        private const int MinionHealth = 1000;
        private static int _goalId = -1;      // guest: the enemy whose target is asked for
        private static Type? _goalState;
        private static string _goal = "";     // guest: whom it began the attack at, and whom it finds when it looks
        private static Enemy? _held;          // host: goes for this one only
        private static TargetInfo? _heldGoal;
        private GameObject? _ally;            // guest

        // What a target is called on every screen.
        private static string NameOf(TargetInfo? info)
        {
            if (info?.transform == null) return Nobody;
            if (info.entity is Player wizard) return "wizard" + wizard.playerID;
            var id = info.entity != null ? info.entity.GetComponent<EnemyNetId>() : null;
            return id != null ? "number" + id.Id : info.transform.name;
        }

        private static void HoldsGoal(Enemy __instance, ref TargetInfo? __result)
        {
            if (_held == null || !ReferenceEquals(__instance, _held)) return;
            __instance.closestTargetInfo = _heldGoal;
            __result = _heldGoal;
        }

        private const float LateSec = 1f;
        private static float _askedAt; // guest: when the host asked what its copy went for

        private static void HadAWizard(EnemyNetId puppet)
        {
            if (puppet.Id != _goalId || _goal != "") return;
            EnemyTarget.Set(puppet.Entity, Entity.GetTargetInfoFromObject(Wizard(0).gameObject, Vector2.Distance(Wizard(0).transform.position, puppet.transform.position)));
        }

        private static void BeganAt(FSM __instance)
        {
            if (_goalId < 0 || _goal != "" || !EnemyStateSync.TryGetEnemy(_goalId, out var enemy) || enemy == null || !ReferenceEquals(enemy.fsm, __instance)
                || _goalState?.IsInstanceOfType(__instance.currentState) != true) return;
            string at = NameOf(enemy.closestTargetInfo);
            _goal = at + " " + NameOf(enemy.UpdateTargetInfo(-1f, false));
        }

        private static bool IsStunned(Enemy? enemy) => enemy != null && enemy.fsm?.currentStateName == "Hurt";

        private static GameObject MakeThing(Vector2 at)
        {
            var thing = new GameObject(Thing);
            thing.transform.position = at;
            GameController.allies.Add(thing);
            return thing;
        }

        private static void TakeAway(GameObject? thing)
        {
            if (thing == null) return;
            GameController.allies.Remove(thing);
            UnityEngine.Object.Destroy(thing);
        }

        private static BasicMinion? CallMinion(Vector2 at)
        {
            var arcana = Wizard(Guest).skillsDict.Values.OfType<Player.UseBaseMinion>().FirstOrDefault(m => m.skillID == HelpersPlan.EarthMinion);
            if (arcana == null) return null;
            arcana.summonDuration = MinionSec;
            arcana.summonHealth = MinionHealth;
            arcana.spawnLocation = at;
            return arcana.SummonMinion();
        }

        // What each does at its end. A roller rolls until something stops it: for 22 s, or into a pit after 1.9 s (2026-12-30_20-30-20, 20-32-01), so nothing waits for its end, and it may be
        // dead at any moment. A lancer and a rogue are through after half a second and go on after their goal; a rogue on top of a thing without a body turns with every picture. So the thing
        // is put down as the attack begins, farther off than a rogue comes with it, and is gone as soon as the guest has answered.
        private IEnumerator TryGoal(Goal one)
        {
            Vector2 at = (Wizard(0).transform.position + Wizard(Guest).transform.position) / 2f;
            var enemy = Enemy.Spawn(one.Enemy, at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(enemy);
            enemy.health.deathProof.AddMod(_survive);
            // On both screens, as a cast is: called by the host alone the guest's comes a second later, when its own cast has not come (MinionPairs.CreateSec).
            // Beside its own wizard, as a cast puts it: from farther off it leaps to him at once, and on a guest that stood still for 110 ms call and leap were one frame, so it began
            // where the leap ended (BasicMinion.Start; target-gone-versus 2026-12-31_04-20-18, 60.5 s).
            Vector2 called = (Vector2)Wizard(Guest).transform.position + Beside;
            if (one.Minion) Order("call", "-", "-", "-", Number(called.x), Number(called.y));
            var minion = one.Minion ? CallMinion(called) : null;
            yield return Within(LimitSec, () => enemy == null || EnemyStateSync.HasId(enemy) && enemy.fsm?.currentState != null && (minion == null || EnemyStateSync.HasId(minion)));
            yield return Wait(SettleSec);

            int id = enemy != null && enemy.GetComponent<EnemyNetId>() is EnemyNetId netId && netId != null ? netId.Id : -1;
            string state = "", wanted = Nobody, there = "nothing";
            GameObject? thing = null;
            if (id >= 0)
            {
                state = AttackMeetsProof.StateOf(enemy!, one.State);
                enemy!.enemySkillUseInProgress = true;
                GameController.enemies.Remove(enemy.gameObject); // the minion is only to stand there, not to strike it out of its attack
                Vector2 place = (Vector2)enemy.transform.position + 2f * Beside;
                if (!one.Minion) thing = MakeThing(place);
                Order("aim", id.ToString(), one.State.FullName, minion != null ? minion.GetComponent<EnemyNetId>().Id.ToString() : "-", Number(place.x), Number(place.y));
                yield return Until("armed-" + one.Name, LimitSec, () => GuestSays() == Ready);

                // Not in the frame in which the minion strikes it: by itself one that is stunned begins no attack, and the guest never heard of a stun of 1 ms, so it showed no stars
                // (trial 2026-12-31_01-37-20, 87.1 s).
                yield return Until("free-" + one.Name, LimitSec, () => !IsStunned(enemy));

                var goal = minion != null ? minion.gameObject : thing;
                if (state != "" && goal != null && enemy != null && enemy.fsm?.currentState != null)
                {
                    _heldGoal = Entity.GetTargetInfoFromObject(goal, Vector2.Distance(goal.transform.position, enemy.transform.position));
                    _held = enemy;
                    enemy.closestTargetInfo = _heldGoal;
                    wanted = NameOf(_heldGoal);
                    enemy.fsm.ChangeState(state, true);
                    enemy.anim.Update(0f);
                }
                float until = Time.time + ShownSec;
                yield return Within(LimitSec, () => Time.time >= until || enemy == null || enemy.fsm?.currentState == null || enemy.fsm.currentStateName != state);
                Order("aimed");
                yield return Until("told-" + one.Name, LimitSec, () => GuestSays() != "");
                there = GuestSays();
            }
            _held = null;
            _heldGoal = null;
            TakeAway(thing);
            Order("rest");
            if (minion != null) minion.DestroyMinion(); // without health alone it goes on
            yield return Wait(SettleSec); // as in Try
            if (enemy != null)
            {
                if (id >= 0) EnemyStateSync.HostSayItIsGone(id);
                UnityEngine.Object.Destroy(enemy.gameObject);
            }
            yield return Wait(SettleSec);

            string detail = $"the host's goes for {wanted}; the guest's copy began at and then finds: {there}";
            if (wanted == Nobody) Test.Fail(one.Name, "nothing was tested: the host's enemy has no such state or no goal");
            else if (there == "nothing") Test.Fail(one.Name, "nothing was tested: the guest's copy did not begin it");
            else if (there == wanted + " " + wanted) Test.Pass(one.Name, detail);
            else Test.Fail(one.Name, detail);
        }

        public TargetGoneProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _id = _goalId = -1;
            _goal = "";
            _held = null;
            if (test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Enemy), nameof(Enemy.UpdateTargetInfo)), postfix: new HarmonyMethod(typeof(TargetGoneProof), nameof(HoldsGoal)));
                return;
            }
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyTarget), "Refresh"), prefix: new HarmonyMethod(typeof(TargetGoneProof), nameof(HadAWizard)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FSM), nameof(FSM.ChangeState)), postfix: new HarmonyMethod(typeof(TargetGoneProof), nameof(BeganAt)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyTarget), "Refresh"), prefix: new HarmonyMethod(typeof(TargetGoneProof), nameof(Lost)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FSM), nameof(FSM.ChangeState)), finalizer: new HarmonyMethod(typeof(TargetGoneProof), nameof(Began)));
        }

        private static void Lost(EnemyNetId puppet)
        {
            if (puppet.Id == _id && _began == "" && _lost != null && puppet.Target >= NetManager.MaxSlots)
            {
                if (_lost.hurtBoxTransform == null) _given++;
                puppet.Target = EnemyWire.NoTarget;
                EnemyTarget.Set(puppet.Entity, _lost);
            }
        }

        // Also when it threw: the error goes on to the mod's own handling.
        private static void Began(FSM __instance, Exception? __exception)
        {
            if (_id < 0 || _began != "" || !EnemyStateSync.TryGetEnemy(_id, out var enemy) || enemy == null || !ReferenceEquals(enemy.fsm, __instance) || _state?.IsInstanceOfType(__instance.currentState) != true) return;
            _began = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", __exception == null ? "whole" : __exception.GetType().Name, _given, Way(enemy));
        }

        // A blob's attack is never turned (0 on both screens, whatever it goes for): it leaps.
        private static string Way(Enemy enemy)
        {
            if (enemy.attack == null) return "-";
            Vector2 leap = enemy.movement.dashVector;
            float way = enemy is Blob ? Mathf.Atan2(leap.y, leap.x) * Mathf.Rad2Deg : enemy.attack.transform.eulerAngles.z;
            return way.ToString("F1", CultureInfo.InvariantCulture);
        }

        public override Func<IEnumerable<string>> StepNames => () => Cases.Select(c => c.Name).Concat(Goals.Select(g => g.Name));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Bell();
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            foreach (var one in Cases) yield return Only(one.Name, () => Try(one));
            foreach (var one in Goals) yield return Only(one.Name, () => TryGoal(one));
        }

        private IEnumerator Try(Case one)
        {
            Vector2 at = (Wizard(0).transform.position + Wizard(Guest).transform.position) / 2f;
            var enemy = Enemy.Spawn(one.Enemy, at, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(enemy);
            enemy.health.deathProof.AddMod(_survive);
            yield return Within(LimitSec, () => EnemyStateSync.HasId(enemy) && enemy.fsm?.currentState != null);
            yield return Wait(SettleSec);
            string state = AttackMeetsProof.StateOf(enemy!, one.State);
            // From now on it begins nothing by itself.
            enemy!.enemySkillUseInProgress = true;
            Vector2 goal = (Vector2)enemy.transform.position + Beside;
            Order("arm", enemy.GetComponent<EnemyNetId>().Id.ToString(), one.State.FullName, Number(goal.x), Number(goal.y));
            yield return Until("armed-" + one.Name, LimitSec, () => GuestSays() == Ready);

            var thing = new GameObject("TargetGone");
            thing.transform.position = goal;
            enemy.closestTargetInfo = Entity.GetTargetInfoFromObject(thing, Beside.magnitude);
            string way = "-";
            if (state != "")
            {
                enemy.fsm.ChangeState(state, true);
                // This comes after the animators ran: in the next frame the attack still read the picture of the run, 1.4 times through, took that for its own end and was over after
                // 16 ms, so the guest never heard of it (lancer and rogue, 2026-12-30_11-04-24 and _11-06-13). The game itself changes a state before they run.
                way = Way(enemy);
                enemy.anim.Update(0f);
            }
            yield return Wait(ShownSec);
            Order("say");
            yield return Until("told-" + one.Name, LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split(' ');
            yield return Wait(SettleSec); // its attack is over on both screens: one went to Idle on the host just as it was taken away (2026-12-30_19-39-32, 25.8 s)
            UnityEngine.Object.Destroy(thing);
            Order("rest");
            EnemyStateSync.HostSayItIsGone(enemy.GetComponent<EnemyNetId>().Id);
            UnityEngine.Object.Destroy(enemy.gameObject);
            yield return Wait(SettleSec);

            string problem = state == "" ? "the host's has no such state, so nothing is tested"
                : there.Length != 4 ? "the guest's copy did not begin it"
                : there[0] != "whole" ? "it threw as it began on the guest"
                : there[1] == "0" ? "its target was not gone on the guest, so nothing is tested"
                : there[3] != "0" ? $"{there[3]} errors in the guest's messages and stages"
                : one.Turns && !(way != "-" && there[2] != "-" && Mathf.Abs(Mathf.DeltaAngle(Number(way), Number(there[2]))) <= SameWay) ? "it turns another way" : "";
            string detail = $"the host's attack points to {way}; guest {string.Join(" ", there)} (how it began, targets that were gone, where it points, errors)";
            if (problem == "") Test.Pass(one.Name, detail);
            else Test.Fail(one.Name, $"{problem} ({detail})");
        }

        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            // On both screens: the comparison reads that number too.
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy != null) KeepAlive(enemy.health, _survive, true);
            if (Test.IsHostRole) return;
            if (order[1] == "arm")
            {
                int id = int.Parse(order[2]);
                if (isNew)
                {
                    _began = "";
                    _state = typeof(Enemy).Assembly.GetType(order[3]);
                    _thing = new GameObject("TargetGone");
                    _thing.transform.position = new Vector3(Number(order[4]), Number(order[5]), 0f);
                    _lost = Entity.GetTargetInfoFromObject(_thing, Beside.magnitude);
                    UnityEngine.Object.Destroy(_thing); // at the end of this frame
                    _faults = NetManager.HandlerFaults;
                    _given = 0;
                    Diagnostics.SyncRecorder.StepApart("what an enemy goes for is gone on this screen only");
                    return;
                }
                if (_thing != null || !EnemyStateSync.TryGetEnemy(id, out _)) return;
                _id = id;
                Answer(order, Ready);
            }
            else if (order[1] == "aim")
            {
                int id = int.Parse(order[2]);
                if (isNew)
                {
                    _goal = "";
                    _goalId = -1;
                    _goalState = typeof(Enemy).Assembly.GetType(order[3]);
                    if (order[4] == "-") _ally = MakeThing(new Vector2(Number(order[5]), Number(order[6])));
                }
                if (!EnemyStateSync.TryGetEnemy(id, out var goer) || goer == null || order[4] != "-" && EnemyStateSync.EntityOf(int.Parse(order[4])) == null) return;
                GameController.enemies.Remove(goer.gameObject); // as on the host
                _goalId = id;
                Answer(order, Ready);
            }
            else if (order[1] == "call")
            {
                if (isNew) CallMinion(new Vector2(Number(order[5]), Number(order[6])));
            }
            else if (order[1] == "aimed")
            {
                // The question can be here before the enemy's state: the minion had struck the lancer out of its attack after 32 ms, and the guest's copy began it just after the answer "nothing"
                // (trial 2026-12-30_23-45-00, lap 3).
                if (isNew) _askedAt = now;
                if (_goal != "" || now - _askedAt >= LateSec) Answer(order, _goal == "" ? "nothing" : _goal);
            }
            else if (order[1] == "say") Answer(order, _began == "" ? "nothing" : $"{_began} {NetManager.HandlerFaults - _faults}");
            else
            {
                _id = _goalId = -1;
                TakeAway(_ally);
                _ally = null;
            }
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
