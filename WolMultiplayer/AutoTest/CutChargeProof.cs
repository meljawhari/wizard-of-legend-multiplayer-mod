#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WolMultiplayer.AutoTest
{
    // cut-charge   The familiar of a relic goes away with its relic, in the middle of its attack, on the host. The guest hears of both a little later.
    //   no-line-<owner>    in the frame in which it winds up: that is to be heard on both screens, and no line of a charge is up on either, not for one frame
    //   line-<owner>       as its line has been up for a frame: it is up on both screens. Without the fix (LateAttack.ChargeSteps: WindsUp also with the line) the guest shows none
    //   no-start-<owner>   before it was close enough: it does not wind up on either screen. The guest's may be gone before it was seen in that attack: nothing of it is owed to anybody
    // Each with every such relic.
    // Without the fix: in EnemyStateSync.NoteAttack "charge ? true" for Began, and "winds ? (byte)0" for the steps. Expected then: all four fail, no-line-* with lines and no-start-* with starts, on the guest only.
    [Scenario("cut-charge")]
    internal sealed class CutChargeProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Ready = "ready", There = "there", Saw = "saw ";
        private const float LimitSec = 20f, AfterSec = 1f, PreySide = 2f, AwaySide = 7f;

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("CutCharge", true, 0);
        private BossRoomEventHandler? _room;
        private Enemy? _knight;
        private string _mine = "";
        private float _wentAt = -1f;
        private bool _attacked, _wasThere;

        public CutChargeProof(IScenarioHost test) : base(test, false) => GuestClaims.BelieveAll = true;

        private const string Begun = "begun", WithLine = "line", Before = "before"; // when it goes
        private static readonly string[] Moments = { Begun, WithLine, Before };

        private static string NameOfStep(string moment, int owner) => (moment == Begun ? "no-line-" : moment == WithLine ? "line-" : "no-start-") + NameOf(owner);

        public override Func<IEnumerable<string>> StepNames => () => Moments.SelectMany(moment => new[] { Guest, 0 }.Select(owner => NameOfStep(moment, owner)));

        private static List<string> Relics() => LootManager.completeItemDict.Values.OfType<ChargeFamiliarItem>().Select(relic => relic.ID).OrderBy(id => id, StringComparer.Ordinal).ToList();

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            foreach (string moment in Moments)
                foreach (int owner in new[] { Guest, 0 })
                    yield return Only(NameOfStep(moment, owner), () => Step(moment, owner));
        }

        private IEnumerator Step(string moment, int owner)
        {
            string name = NameOfStep(moment, owner), last = "";
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            var wrong = new List<string>();
            var relics = Relics();
            int good = 0;
            foreach (string relic in relics)
            {
                HostPlaces.Put(Wizard(owner), middle);
                HostPlaces.Put(Wizard(owner == 0 ? Guest : 0), middle + AwaySide * Vector2.left);
                Order("arm", owner.ToString(), moment, relic);
                yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
                if (!HostSays(Ready) || GuestSays() != Ready)
                {
                    wrong.Add($"{relic}: nothing was tested, a familiar or a relic of the last one is still there");
                    break; // the others would only wait as long
                }
                Order("go", owner.ToString(), moment, relic);
                LootManager.DropItem(Wizard(owner).transform.position, 1, relic, false, 0f);
                var drop = SceneThings.All<ItemDrop>().FirstOrDefault(one => one.itemID == relic);
                yield return Wait(0.05f);
                if (drop != null) drop.OnInteract(Wizard(owner));
                // With an enemy close by it attacks in its first frame, and would be gone before the guest had heard of it.
                yield return Within(LimitSec, () => HostSays(There) && GuestSays() == There);
                if (!HostSays(There) || GuestSays() != There)
                {
                    wrong.Add($"{relic}: nothing was tested, the familiar did not come on both screens");
                    break;
                }
                yield return Wait(0.5f);
                _knight = Enemy.Spawn("Knight", middle + PreySide * Vector2.right, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(_knight);
                yield return Within(LimitSec, () => _mine != "" && GuestSays().StartsWith(Saw, StringComparison.Ordinal));
                last = $"host '{_mine}', guest '{GuestSays()}'";
                string host = Saw + "it attack, lines 0, starts " + (moment == Before ? "0" : "1"), guest = GuestSays();
                bool isGood = moment == WithLine ? new[] { _mine, guest }.All(says => says.StartsWith(Saw + "it attack", StringComparison.Ordinal) && !says.Contains("lines 0") && says.EndsWith("starts 1", StringComparison.Ordinal))
                    : _mine == host && (moment == Begun ? guest == host : guest.EndsWith("lines 0, starts 0", StringComparison.Ordinal));
                if (isGood) good++;
                else wrong.Add($"{relic}: {last}");
                Order("rest", owner.ToString(), moment, relic);
                yield return Within(LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
                if (_knight != null) _knight.health.TakeDamage(new AttackInfo { skillID = "CutChargeTest", damage = 99999 });
                _knight = null;
                yield return Wait(0.5f);
            }
            if (good > 0 && good == relics.Count) Test.Pass(name, $"{good} relics, the last: {last}");
            else Test.Fail(name, $"{good} of {relics.Count} relics right; " + string.Join("; ", wrong.ToArray()));
        }

        // Two of these relics become one for the whole group, with one familiar after the other: that goes first, and then what is left of the steps before
        // (trial of WARNSDASH: from the second relic on nothing was taken away, two familiars came, and at last none).
        private static void TakeAll()
        {
            foreach (int slot in new[] { 0, Guest })
                foreach (string relic in new[] { ChargeFamiliarGroupItem.staticID }.Concat(Relics()))
                    if (Wizard(slot).inventory.ContainsItem(relic)) Wizard(slot).inventory.RemoveItem(relic, true, false);
        }

        private static bool HasNone => new[] { 0, Guest }.All(slot => new[] { ChargeFamiliarGroupItem.staticID }.Concat(Relics()).All(relic => !Wizard(slot).inventory.ContainsItem(relic)));

        public new void Tick(float now)
        {
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false; // nobody walks through the door here
            base.Tick(now);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (order.Length < 5 || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            KeepKnightsAlive(_survive, order[1] != "rest"); // on both screens: the comparison reads that number too
            if (order[1] == "rest")
            {
                Answer(order, Ready);
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    TakeAll();
                    _mine = "";
                    _attacked = _wasThere = false;
                    _wentAt = -1f;
                    FamiliarCharge.Lines = FamiliarCharge.Charges = FamiliarCharge.Went = 0;
                    FamiliarCharge.GoesAsItBegins = Test.IsHostRole && order[3] == Begun;
                    FamiliarCharge.GoesWithLine = Test.IsHostRole && order[3] == WithLine;
                    FamiliarCharge.GoesBefore = Test.IsHostRole && order[3] == Before;
                }
                if (HasNone && IsFree(Wizard(0)) && IsFree(Wizard(Guest)) && !SceneThings.All<ChargeFamiliar>().Any()) Answer(order, Ready);
                return;
            }
            bool isThere = false;
            foreach (var familiar in SceneThings.All<ChargeFamiliar>())
            {
                isThere |= familiar.fsm?.currentStateName != "Dead";
                _attacked |= familiar.fsm?.currentState is ChargeFamiliar.AttackState;
            }
            _attacked |= FamiliarCharge.Went > 0;
            if (isThere && !_wasThere)
            {
                _wasThere = true;
                Answer(order, There);
            }
            // It is over when it was there and has gone, with a second for what may still come.
            if (!isThere && _wasThere && _wentAt < 0f) _wentAt = now;
            if (_wentAt < 0f || now - _wentAt < AfterSec || _mine != "") return;
            _mine = $"{Saw}it {(_attacked || FamiliarCharge.Charges > 0 ? "attack" : "only fly")}, lines {FamiliarCharge.Lines}, starts {FamiliarCharge.Charges}";
            Answer(order, _mine);
        }

        protected override void Judge(bool isHost) => FamiliarCharge.GoesBefore = FamiliarCharge.GoesAsItBegins = FamiliarCharge.GoesWithLine = false;
    }
}
#endif
