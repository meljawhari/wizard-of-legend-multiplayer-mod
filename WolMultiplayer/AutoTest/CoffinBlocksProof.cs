#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // coffin-blocks (2 instances): the blocks that a super coffin throws (CoffinBlocks)
    //   row-free            three rows of hopping blocks: on both screens the same blocks, each comes down as often and at the same places
    //   row-guest-blocked   in the way of the first row stands something on the guest only: its block must go on all the same, as the host's does
    //   row-host-blocked    the same on the host only: the guest's row must end where the host's does
    //   row-other-way       as the guest's coffin throws, it sees all wizards on its other side: its row must go the host's way all the same, from the first block's first landing on
    //   ...-late            these three once more, with every word of the host 0.12 s late: the guest's may come down once more than the host's then
    //   ring-of-a-dead-one  the coffin is killed in its jump after its lid is off: it lands all the same, and its six blocks fly the same ways on both
    // Without the fix: in CoffinBlocks.cs, Lands: "return true" at once: row-guest-blocked* and row-host-blocked* fail: a row is
    // longer on one screen than on the other. In CoffinBlocks.cs, Thrown: return at once: row-other-way fails. ThrowLanding tells where each hop goes, so that alone hides it: here its word counts
    // only as the block is about to land, as if it had come late. Then each hop sets out the other way, 5 units off, and is turned in flight. In AttackDice.cs, IsLeaving: return false: ring-of-a-dead-one fails, no block of the guest's is one of the host's.
    [Scenario("coffin-blocks")]
    internal sealed class CoffinBlocksProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Coffin = "SuperCoffin", Row = "SuperCoffinBlockBounce", Jump = "SuperCoffinJumpAttack", Ready = "ready", None = "none";
        private const string Free = "row-free", GuestBlocked = "row-guest-blocked", HostBlocked = "row-host-blocked", OtherWay = "row-other-way", Ring = "ring-of-a-dead-one";
        private const float LimitSec = 20f, RowSec = 4.5f, RingSec = 6f, AfterSec = 1.5f, LateSec = 0.12f, SamePlace = 0.3f, BodyRadius = 0.3f, HalfAHop = 1.25f, OutOfTheWay = 4f, Pushed = 0.05f;
        private const int Rows = 3, RingBlocks = 5, LeastHops = 4, Tries = 3;

        // RingBlocks: it throws six, and the game takes the last one away as the coffin dies (SuperCoffinDeadState, currentCB).

        private static CoffinBlocksProof? _running;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("CoffinBlocks", true, 0), _noSkills = new BoolVarStatMod("CoffinBlocks", true, 0);
        private readonly Dictionary<int, List<Vector2>> _landed = new Dictionary<int, List<Vector2>>(); // of this step, by the seed of the block
        private bool _blocks;   // on this screen something is to stand in the way of the first row
        private int _blocked;   // the block it was put before
        private GameObject? _obstacle;
        private bool _mirrors;  // guest: its coffin is to see the wizards on its other side as it throws
        private static readonly List<KeyValuePair<int, KeyValuePair<Vector3, Vector2>>> _stood = new List<KeyValuePair<int, KeyValuePair<Vector3, Vector2>>>(); // slot, its place here and the host's last word
        private readonly Dictionary<int, Vector2> _setOutFor = new Dictionary<int, Vector2>(); // the goal of each block's flight, as it began
        private float _setOutBy;        // how far at most that was from where it came down, from a block's second landing on
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> GoalOf = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private int _wentOn, _ended, _otherWay; // guest: CoffinBlocks' counts as the step began

        public CoffinBlocksProof(IScenarioHost test) : base(test, false)
        {
            _running = this;
            // Inside the block's own landing, so not for one that still waits for the host's word.
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "OnLanding"), prefix: new HarmonyMethod(typeof(CoffinBlocksProof), nameof(Landed)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "InitThrow"), postfix: new HarmonyMethod(typeof(CoffinBlocksProof), nameof(HopsOnFrom)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SuperCoffin.SuperCoffinBlockBounceState), "ExecuteSkill"),
                prefix: new HarmonyMethod(typeof(CoffinBlocksProof), nameof(Mirror)), finalizer: new HarmonyMethod(typeof(CoffinBlocksProof), nameof(PutBack)));
        }

        // Only while it looks for whom to throw at: what it finds there is what a screen finds that heard of a wizard's step too late.
        private static void Mirror(SuperCoffin ___parent)
        {
            if (_running == null || !_running._mirrors || !EnemyStateSync.HasId(___parent)) return;
            Vector2 middle = ___parent.transform.position;
            for (int slot = 0; slot <= Guest; slot++)
            {
                var it = Wizard(slot).transform;
                Vector2 told = PlayerStateSync.LastStreamPos[slot]; // it aims there (EnemyTarget.InfoOf)
                _stood.Add(new KeyValuePair<int, KeyValuePair<Vector3, Vector2>>(slot, new KeyValuePair<Vector3, Vector2>(it.position, told)));
                it.position = new Vector3(2f * middle.x - it.position.x, 2f * middle.y - it.position.y, it.position.z);
                PlayerStateSync.LastStreamPos[slot] = 2f * middle - told;
            }
        }

        private static void PutBack()
        {
            foreach (var one in _stood)
            {
                Wizard(one.Key).transform.position = one.Value.Key;
                PlayerStateSync.LastStreamPos[one.Key] = one.Value.Value;
            }
            _stood.Clear();
        }

        // Both copies: it hops on from elsewhere than it came down. The log says so, for a blow that is off.
        private static void HopsOnFrom(ThrownItem __instance)
        {
            if (_running == null || !(__instance is ThrownCoffinBlock block) || !_running._landed.TryGetValue(AttackDice.SeedOf(block), out var places)) return;
            _running._setOutFor[AttackDice.SeedOf(block)] = GoalOf(block);
            Vector2 at = block.transform.position, by = at - places[places.Count - 1];
            if (by.magnitude <= Pushed) return;
            string who = string.Join(" ", Enumerable.Range(0, Guest + 1).Select(slot => $"P{slot} {(Vector2)Wizard(slot).transform.position}").ToArray());
            Plugin.Log.LogInfo($"[AUTOTEST] coffin-blocks: after blow {places.Count} a block was moved by ({by.x:F2}, {by.y:F2}) to {at} before it hopped on; {who}");
        }

        private static void Landed(ThrownItem __instance)
        {
            if (_running == null || !(__instance is ThrownCoffinBlock block)) return;
            int id = AttackDice.SeedOf(block);
            if (id == 0) return;
            if (!_running._landed.TryGetValue(id, out var places)) _running._landed[id] = places = new List<Vector2>();
            else if (_running._setOutFor.TryGetValue(id, out var goal)) _running._setOutBy = Mathf.Max(_running._setOutBy, Vector2.Distance(goal, block.transform.position));
            places.Add(block.transform.position);
            if (_running._blocks) _running.PutInTheWay(block, id);
        }

        // The first to come down is that of the middle row. It has not looked yet whether the way is free.
        private void PutInTheWay(ThrownCoffinBlock block, int id)
        {
            _blocks = false;
            _blocked = id;
            Vector2 at = block.transform.position, way = block.jumpVector.normalized;
            _obstacle = new GameObject("InTheWay") { layer = LayerMask.NameToLayer("Obstacle") };
            _obstacle.transform.position = at + HalfAHop * way;
            _obstacle.AddComponent<CircleCollider2D>().radius = BodyRadius;
            Vector2 goal = at + 2f * HalfAHop * way;
            if (Vector2.Distance(block.GetLineCastTargetPosition(at, goal), goal) < SamePlace) Test.Fail("obstacle", $"the way of the block from {at} to {goal} is still free");
        }

        private void Begin(bool blocks, bool late, bool mirrors = false)
        {
            _mirrors = mirrors;
            _landed.Clear();
            _blocks = blocks;
            _blocked = 0;
            if (_obstacle != null) UnityEngine.Object.Destroy(_obstacle);
            CoffinBlocks.HoldSec = late ? LateSec : 0f;
            _wentOn = CoffinBlocks.StatWentOn;
            _ended = CoffinBlocks.StatEnded;
            _otherWay = CoffinBlocks.StatOtherWay;
            _setOutFor.Clear();
            _setOutBy = 0f;
            ThrowLanding.AtTheLastMoment = mirrors && !late;
        }

        // Both copies. Nobody walks through the door here, and the boss must not come: her ice would stand in the way of the blocks.
        public new void Tick(float now)
        {
            if (SceneManager.GetActiveScene().name == Room && SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler door)
                door.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", 30f, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            yield return Only(Free, () => Step(Free, middle, false));
            foreach (bool late in new[] { false, true })
                foreach (string who in new[] { GuestBlocked, HostBlocked, OtherWay }) yield return Only(NameOfStep(who, late), () => Step(who, middle, late));
            yield return Only(Ring, () => Step(Ring, middle, false));
        }

        private static string NameOfStep(string who, bool late) => who + (late ? "-late" : "");
        public override Func<IEnumerable<string>> StepNames => () => new[] { Free, Ring }.Concat(new[] { false, true }.SelectMany(late => new[] { GuestBlocked, HostBlocked, OtherWay }.Select(who => NameOfStep(who, late))));

        private IEnumerator Step(string who, Vector2 middle, bool late)
        {
            for (int slot = 0; slot <= Guest; slot++) HostPlaces.PutQuietly(Wizard(slot), middle + new Vector2(slot, 0f));
            Order("arm", who, late ? "late" : "");
            Begin(who == HostBlocked, false);
            yield return Until("guest-ready", LimitSec, () => GuestSays() == Ready);
            Enemy.PreventSkills(typeof(SuperCoffin), _noSkills, true); // only what the test asks for
            var coffin = (SuperCoffin)Enemy.Spawn(Coffin, middle + 6f * Vector2.right, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(coffin); // its ordinary attack throws a block too, which counted as one of the row
            yield return Within(3f, () => EnemyStateSync.HasId(coffin) && coffin.fsm != null && coffin.fsm.currentState != null);
            yield return Wait(1f); // the guest has it too
            if (who == Ring) yield return KillInItsJump(coffin);
            else
            {
                coffin.UpdateTargetInfo(-1f, false);
                coffin.fsm.ChangeState(Row, true);
                if (who == OtherWay)
                {
                    // The coffin has aimed. The blows throw the wizards along the row, and one that slides against a block between two hops pushes it aside, on this screen or on that one.
                    // With the word late the block came down half a unit off then, once (rehearsal of 2026-12-30_16-48-59). That is not what this step asks.
                    yield return Within(LimitSec, () => _landed.Count == Rows);
                    for (int slot = 0; slot <= Guest; slot++) HostPlaces.Put(Wizard(slot), middle + new Vector2(slot, OutOfTheWay));
                }
                yield return Wait(RowSec);
                coffin.health.TakeDamage(new AttackInfo { skillID = "CoffinBlocksTest", damage = 99999 });
            }
            yield return Wait(AfterSec);
            Enemy.PreventSkills(typeof(SuperCoffin), _noSkills, false);
            Order("say", who);
            yield return Within(LimitSec, () => GuestSays() != "");
            string says = GuestSays(), wrong = says == "" ? "the guest says nothing" : Compare(who, late, says);
            string name = NameOfStep(who, late), detail = $"host {Written()}; guest {says}";
            if (wrong == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{wrong} ({detail})");
        }

        private IEnumerator KillInItsJump(SuperCoffin coffin)
        {
            bool struck = false;
            for (int i = 0; i < Tries && !struck; i++)
            {
                Test.Moments.Forget();
                coffin.UpdateTargetInfo(-1f, false);
                coffin.fsm.ChangeState(Jump, true);
                yield return Within(RingSec, () =>
                {
                    if (!(coffin.fsm.currentState is SuperCoffin.SuperCoffinJumpAttackState jump)) return true;
                    if (!CoffinJump.LandsAnyway(jump)) return false;
                    coffin.health.TakeDamage(new AttackInfo { skillID = "CoffinBlocksTest", damage = 99999 });
                    return struck = true;
                });
            }
        }

        private string Compare(string who, bool late, string says)
        {
            string[] parts = says.Split(' ');
            int wentOn = int.Parse(parts[0], CultureInfo.InvariantCulture), ended = int.Parse(parts[1], CultureInfo.InvariantCulture), otherWay = int.Parse(parts[2], CultureInfo.InvariantCulture);
            float setOutBy = float.Parse(parts[3], CultureInfo.InvariantCulture);
            var there = new Dictionary<int, Vector2[]>();
            foreach (string one in parts.Skip(4).Where(p => p != None))
            {
                string[] row = one.Split(':');
                there[int.Parse(row[0], CultureInfo.InvariantCulture)] = row[1].Split('/').Select(Place).ToArray();
            }
            int blocks = who == Ring ? RingBlocks : Rows;
            if (_landed.Count != blocks) return $"{_landed.Count} blocks on the host, not {blocks}";
            if (there.Count != blocks || _landed.Keys.Any(id => !there.ContainsKey(id))) return $"{there.Count} blocks on the guest, {_landed.Keys.Count(there.ContainsKey)} of them the host's";
            if (who == GuestBlocked && wentOn == 0) return "no block of the guest went on by the host's word, so nothing stood in its way";
            if (who == GuestBlocked && _landed.Values.First("a coffin that has landed").Count < LeastHops) return "the host's first row was too short to prove anything";
            if (who == HostBlocked && (_blocked == 0 || _landed[_blocked].Count >= LeastHops)) return "the host's first row went on";
            foreach (var row in _landed)
            {
                var guests = there[row.Key];
                bool cut = who == HostBlocked && row.Key == _blocked;
                int more = guests.Length - row.Value.Count;
                if (more != 0 && !(cut && late && more == 1)) return $"a block came down {row.Value.Count} times on the host, {guests.Length} times on the guest";
                // The word that the row ends there finds the guest's in flight already, at least when it is late: it is taken away then.
                int same = cut && ended > 0 ? row.Value.Count - 1 : row.Value.Count;
                for (int i = 0; i < same; i++)
                    if (Vector2.Distance(row.Value[i], guests[i]) > SamePlace) return $"blow {i + 1} of a block at {row.Value[i]} on the host, at {guests[i]} on the guest";
            }
            if (who == OtherWay && !late && setOutBy > HalfAHop) return $"a block of the guest set out for a place {setOutBy} units away from where the host's came down";
            if (who == OtherWay && otherWay != Rows) return $"{otherWay} blocks of the guest were thrown another way, not {Rows}, so nothing was tested";
            if (who == OtherWay && _landed.Values.First("a coffin that has thrown").Count < LeastHops) return "the host's row was too short to prove anything";
            return "";
        }

        private string Written() => _landed.Count == 0 ? None : string.Join(" ", _landed.Select(row => row.Key.ToString(CultureInfo.InvariantCulture) + ":" + string.Join("/", row.Value.Select(p =>
            p.x.ToString("F2", CultureInfo.InvariantCulture) + "," + p.y.ToString("F2", CultureInfo.InvariantCulture)).ToArray())).ToArray());

        private static Vector2 Place(string text)
        {
            string[] xy = text.Split(',');
            return new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            for (int slot = 0; slot <= Guest; slot++)
                if (Wizard(slot) != null) KeepAlive(Wizard(slot).health, _survive, true);
            if (Test.IsHostRole || !isNew) return;
            if (order[1] == "arm")
            {
                Begin(order[2] == GuestBlocked, order[3] == "late", order[2] == OtherWay);
                Answer(order, Ready);
            }
            else Answer(order, $"{CoffinBlocks.StatWentOn - _wentOn} {CoffinBlocks.StatEnded - _ended} {CoffinBlocks.StatOtherWay - _otherWay} {_setOutBy.ToString("F2", CultureInfo.InvariantCulture)} {Written()}");
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
