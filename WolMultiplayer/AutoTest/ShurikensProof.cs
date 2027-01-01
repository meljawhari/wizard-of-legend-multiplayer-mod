#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // shurikens-apart (2 instances): the shurikens of the rogues, made by the test alike on both screens and thrown by nobody, with hits between wizards off and on.
    //   taken-out-<co-op|versus>   a blade takes the wind rogue's on its way out, on the host's screen only: the guest's must end there too
    //   taken-back-<co-op|versus>  the same once it has turned and comes back
    //   own-misses-<co-op|versus>  the blade of the guest's own wizard takes it on the guest's screen only: it must fly on there and end where the host's does
    //   waits-<co-op|versus>       the flame rogue's touches the host's wizard on the guest's screen only and stands still there for the host's word. It must not turn meanwhile, and
    //                              fly on the way that it had. The host's says how far one turns in that time: if it hardly does, nothing was tested
    // Without the fix: in ShotsMeet.cs, IsKnown, add "&& !(shot is WindShuriken)": taken-* and own-misses-* fail, the guest's flies on, or is gone at the blade.
    // Without the fix: in FriendShots.cs begin MayTurnOn with "return true;": waits-* fail, the guest's flies on another way.
    [Scenario("shurikens-apart")]
    internal sealed class ShurikensProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel", Ready = "ready";
        private const string Apart = "a shuriken meets something on one screen only";
        private const int Back = 1, OwnMisses = 2, Waits = 3;
        private static readonly string[] Names = { "taken-out", "taken-back", "own-misses", "waits" };
        private const int SeedOfTheTest = 91000;
        private const float ReadySec = 12f, FliesSec = 8f;
        private const float MeetsAfter = 2f, BackAfter = 1f; // units, from its start and from where it turned
        private const float Near = 1.6f, LaterSec = 0.5f; // of the host's end; the word waits up to a second for a copy that does not come there
        private const float TurnsAtLeast = 4f, TurnsAtMost = 1.5f; // degrees: of the host's in the time of a wait, and of the guest's while it stands
        private const float StoodSec = 0.06f;
        private static readonly MethodInfo Negates = AccessTools.DeclaredMethod(typeof(NegateProjectiles), "OnTriggerEnter2D");
        private static readonly MethodInfo Execute = AccessTools.Method(typeof(Attack), "ExecuteAttack");
        private static readonly AccessTools.FieldRef<NegateProjectiles, bool> IsOn = AccessTools.FieldRefAccess<NegateProjectiles, bool>("initialized");

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("ShurikensApart", true, 0);
        private BossRoomEventHandler? _room;
        private Shuriken? _shot;
        private int _kind, _done;
        private Vector2 _from, _last, _turnedAt, _way;
        private float _born, _lived, _metAt, _stood, _turned;
        private bool _flew, _met, _wentOn;
        private string _mine = "";

        public ShurikensProof(IScenarioHost test) : base(test, false) => GuestClaims.BelieveAll = true;

        private static string NameOfStep(int kind, bool versus) => Names[kind] + (versus ? "-versus" : "-co-op");

        public override Func<IEnumerable<string>> StepNames => () => new[] { false, true }.SelectMany(versus => Enumerable.Range(0, Names.Length).Select(kind => NameOfStep(kind, versus)));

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
                for (int nth = 0; nth < Names.Length; nth++)
                {
                    int kind = nth;
                    string name = NameOfStep(kind, versus);
                    yield return Only(name, () => UntilMet(name, attempt => Step(attempt, name, kind)));
                }
            }
            GameController.TogglePvpMode(false);
        }

        private Vector2 Middle => _room!.transform.Find("BossSpawnPosition").position;
        private Vector2 Start(int kind) => Middle + new Vector2(-4f, kind == Waits ? -2f : 1f);

        private IEnumerator Step(Attempt attempt, string name, int kind)
        {
            // The host's wizard is whom they fly at. The other one stands out of the way of both.
            PlaceEverywhere(Wizard(0), Middle + (kind == Waits ? new Vector2(2f, 4f) : new Vector2(-5f, -4f)));
            PlaceEverywhere(Wizard(Guest), Middle + new Vector2(6f, -5f));
            yield return AllQuiet(attempt);
            if (attempt.Missed != null) yield break;
            Order("arm", kind.ToString(), Number(Start(kind).x), Number(Start(kind).y));
            yield return Within(ReadySec, () => HostSays(Ready) && GuestSays() == Ready);
            Order("go", kind.ToString(), Number(Start(kind).x), Number(Start(kind).y));
            yield return Within(FliesSec, () => _mine != "" && GuestSays() != "");
            string here = _mine, there = GuestSays(), detail = $"on the host {here}, on the guest {there}";
            if (here == "" || there == "")
            {
                attempt.Miss($"one of the two never ended: {detail}");
                yield break;
            }
            Report host = Report.Of(here), guest = Report.Of(there);
            if (kind == OwnMisses ? !guest.Met : !host.Met)
            {
                attempt.Miss($"no blade took it as planned: {detail}");
                yield break;
            }
            if (kind == Waits && (!guest.Met || guest.Stood < StoodSec || host.Turned < TurnsAtLeast))
            {
                attempt.Miss($"it did not stand still at the wizard, or the host's hardly turned in that time: {detail}");
                yield break;
            }
            var problems = new List<string>();
            if (Vector2.Distance(host.End, guest.End) > Near) problems.Add($"they ended {Vector2.Distance(host.End, guest.End):F2} units apart");
            // The own one stood for a round trip and is put where the host's is by then, and one that waits flies as much longer.
            if (guest.Lived - host.Lived > LaterSec) problems.Add("the guest's flew on");
            if (host.Lived - guest.Lived > LaterSec) problems.Add("the guest's was over too soon");
            if (kind == Waits && guest.Turned > TurnsAtMost) problems.Add($"the guest's turned {guest.Turned:F1} degrees while it stood still");
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
        }

        // -- Both copies -------------------------------------------------------------------------

        private static string Number(float number) => number.ToString("F2", CultureInfo.InvariantCulture);

        private struct Report
        {
            public Vector2 End;
            public float Lived, Stood, Turned;
            public bool Met;

            public static Report Of(string text)
            {
                var n = text.Split(' ').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                return new Report { End = new Vector2(n[0], n[1]), Lived = n[2], Met = n[3] > 0f, Stood = n[4], Turned = n[5] };
            }
        }

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.All<BossRoomEventHandler>().FirstOrDefault();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // order: number, stage, which kind, where it begins
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _kind = int.Parse(order[2]);
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    if (_shot != null) UnityEngine.Object.Destroy(_shot.gameObject);
                    _shot = null;
                    _mine = "";
                    _flew = _met = _wentOn = false;
                    _stood = _turned = 0f;
                }
                if (IsFree(Wizard(0)) && IsFree(Wizard(Guest))) Answer(order, Ready);
                return;
            }
            if (isNew) Make(new Vector2(float.Parse(order[3], CultureInfo.InvariantCulture), float.Parse(order[4], CultureInfo.InvariantCulture)), SeedOfTheTest + int.Parse(order[0]));
            if (_mine != "" || !_flew) return;
            if (_shot != null && _shot.gameObject.activeInHierarchy)
            {
                _lived = Time.time - _born;
                _last = _shot.transform.position;
                if (_kind == Waits) FollowWait(_shot);
                else if (!_met && Test.IsHostRole == (_kind != OwnMisses)) Take((WindShuriken)_shot);
                return;
            }
            Diagnostics.SyncRecorder.StepOver(Apart);
            _mine = string.Join(" ", new[] { _last.x, _last.y, _lived, _met ? 1f : 0f, _stood, _turned }.Select(Number).ToArray());
            Answer(order, _mine);
        }

        // As WindRogueWindShurikenState.CreateWindShuriken and FlameRogueFireShurikenState.ExecuteSkill do it, but of nobody.
        private void Make(Vector2 at, int seed)
        {
            _shot = _kind == Waits
                ? (Shuriken)UnityEngine.Object.Instantiate(FireShuriken.Prefab, at, Quaternion.identity).GetComponent<FireShuriken>()
                : UnityEngine.Object.Instantiate(WindShuriken.Prefab, at, Quaternion.identity).GetComponent<WindShuriken>();
            _shot.attackBox.SetAttackInfo(Enemy.globalEnemySkillCategory, _kind == Waits ? "FlameRogueFireShuriken" : "WindRogueWindShuriken", 1, false);
            _shot.moveVector = Vector2.right;
            _shot.targetTrans = Wizard(0).hurtBoxTransform;
            _shot.destroyOnDisable = true;
            AttackDice.Renumber(_shot, seed); // Give alone only labels it: no word of the host's would find it (rehearsal 2026-12-30_16-16-24)
            _from = _last = _turnedAt = at;
            _born = Time.time;
            _flew = true;
        }

        // A blade that is on this screen only.
        private void Take(WindShuriken shot)
        {
            if (WindShurikens.TurnsOf(shot) == 0) _turnedAt = _last;
            bool now = _kind == Back ? WindShurikens.TurnsOf(shot) == 1 && Vector2.Distance(_last, _turnedAt) >= BackAfter : Vector2.Distance(_last, _from) >= MeetsAfter;
            if (!now) return;
            Diagnostics.SyncRecorder.StepApart(Apart);
            var stone = UnityEngine.Object.Instantiate(BoulderShield.Prefab.transform.Find("NegateProjectiles").gameObject, shot.transform.position, Quaternion.identity);
            var blade = stone.GetComponent<NegateProjectiles>();
            IsOn(blade) = true;
            blade.reflect = false;
            blade.skillCategory = "ShurikensApart";
            blade.parentObject = Own.gameObject;
            Negates.Invoke(blade, new object[] { shot.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == shot.transform, "the shuriken's own collider") });
            UnityEngine.Object.Destroy(stone);
            // On the host it is taken away. On the guest it is out of sight until the host's word could be here.
            _met = Test.IsHostRole ? shot.forcedReturn : !shot.rigidbody2D.simulated;
        }

        // Guest: it touches the host's wizard here, wherever that one stands. Host: how far one turns in the same time.
        private void FollowWait(Shuriken shot)
        {
            if (!_met)
            {
                if (Vector2.Distance(_last, _from) < MeetsAfter) return;
                _met = true;
                _metAt = Time.time;
                _way = shot.moveVector;
                if (Test.IsHostRole) return;
                Diagnostics.SyncRecorder.StepApart(Apart);
                Execute.Invoke(shot.attackBox, new object[] { Wizard(0).hurtBoxTransform.GetComponent<Collider2D>() });
                return;
            }
            if (_wentOn) return;
            float since = Time.time - _metAt;
            if (Test.IsHostRole) _wentOn = since >= FriendTouch.WaitSec;
            else if (!shot.updateVelocity) _stood = since;
            else _wentOn = true;
            // In the picture in which it flies on it has turned by a step or two of the physics already, as it should.
            if (Test.IsHostRole || !_wentOn) _turned = Vector2.Angle(_way, shot.moveVector);
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int steps = StepNames().Count(Test.Wants) * Test.Times;
            if (_done == steps) Test.Pass("all-tried", $"{_done} steps");
            else Test.Fail("all-tried", $"{_done} steps of {steps}");
        }
    }
}
#endif
