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
    // fresh-drill (2 instances): the drill of an earth lancer strikes nothing until it turns, though its box is on in the prefab: its first picture switches it off. Eight drills
    // are made one after the other upon an icicle that nothing breaks, and none may touch it; then the last one turns, and must.
    //   new-drill     as in a fight: the host makes them in Update, before the pictures of the frame are moved on, the guest in the mod's stages, after that
    //                 Without the fix: in FreshStrikes.cs, Patch, leave out the line with MayTouch. Expected then: the guest's drills touch it before they turn.
    //   late-control  the host makes them after the pictures too, and has no repair for that: some of its drills must touch the icicle early, or new-drill proves nothing
    // The orders are obeyed in the mod's stages. The test once made the host's drills there for new-drill as well: the first broke the icicle on the host, and nothing was
    // left to strike on either screen (2026-12-29_16-25-39 and _16-26-03).
    [Scenario("fresh-drill")]
    internal sealed class FreshDrillProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", New = "new-drill", Late = "late-control", Ready = "ready";
        private const int Drills = 8; // not every frame has a step of physics at its beginning
        private const float LimitSec = 20f, EachSec = 0.3f, TurnsSec = 1f;

        // The host's own way: enemies make their attacks in Update.
        private sealed class InUpdate : MonoBehaviour
        {
            internal static bool Due;

            private void Update()
            {
                if (!Due) return;
                Due = false;
                _running?.Make();
            }
        }

        private static FreshDrillProof? _running;

        private Destructible? _icicle;
        private EarthDrill? _drill;
        private GameObject? _maker;
        private Vector2 _place;
        private int _asked, _made, _over, _early, _touched;
        private bool _turns, _said;
        private float _next;
        private string _seen = "";

        public FreshDrillProof(IScenarioHost test) : base(test, false)
        {
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), nameof(Attack.ExecuteAttack)), prefix: new HarmonyMethod(typeof(FreshDrillProof), nameof(Touches)));
        }

        private static void Touches(Attack __instance, Collider2D col)
        {
            var test = _running;
            if (test == null || test._drill == null || test._icicle == null || !ReferenceEquals(__instance, test._drill.attack) || !col.transform.IsChildOf(test._icicle.transform)) return;
            if (test._turns) test._touched++;
            else test._early++;
        }

        // Nobody walks through the door here, and the boss must not come.
        public new void Tick(float now)
        {
            if (SceneManager.GetActiveScene().name == Room && SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler door)
                door.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        public override Func<IEnumerable<string>> StepNames => () => new[] { New, Late };

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Room);
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            Vector2 middle = Middle;
            foreach (string who in new[] { New, Late }) yield return Only(who, () => Step(who, middle));
        }

        private static Vector2 Middle => SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;

        private IEnumerator Step(string who, Vector2 middle)
        {
            for (int slot = 0; slot <= Guest; slot++) HostPlaces.PutQuietly(Wizard(slot), middle + new Vector2(slot, -4f)); // out of the drill's reach
            Order("arm", who);
            yield return Until("armed", LimitSec, () => HostSays(Ready) && GuestSays() == Ready);
            Order("make", who);
            yield return Within(LimitSec, () => _seen != "" && GuestSays() != "");
            // the drills made while the icicle stood, how often they touched it before one turned, and after
            string here = _seen, there = GuestSays(), detail = $"host {here}; guest {there} (drills upon the icicle, touches before one turned, touches after)";
            int[] host = Numbers(here), guest = Numbers(there);
            string wrong = host.Length != 3 || guest.Length != 3 ? "a screen says nothing"
                : host[0] != Drills || guest[0] != Drills ? "the icicle did not stand under every drill, so nothing is tested"
                : host[2] < 1 || guest[2] < 1 ? "a drill that turned did not touch the icicle, so nothing is tested"
                : guest[1] > 0 ? "a new drill of the guest's touched the icicle before it turned"
                : who == New && host[1] > 0 ? "a new drill of the host's touched the icicle before it turned"
                : who == Late && host[1] < 1 ? "none of the drills that were made late touched the icicle early, so new-drill proves nothing" : "";
            if (wrong == "") Test.Pass(who, detail);
            else Test.Fail(who, $"{wrong} ({detail})");
        }

        private static int[] Numbers(string said) => said == "" ? new int[0] : said.Split(' ').Select(int.Parse).ToArray();

        // -- Both copies -------------------------------------------------------------------------

        private void Clear()
        {
            InUpdate.Due = false;
            if (_drill != null) UnityEngine.Object.Destroy(_drill.gameObject);
            if (_icicle != null) UnityEngine.Object.Destroy(_icicle.gameObject);
            if (_maker != null) UnityEngine.Object.Destroy(_maker);
            _drill = null;
            _icicle = null;
        }

        private void Make()
        {
            if (_drill != null) UnityEngine.Object.Destroy(_drill.gameObject);
            _drill = UnityEngine.Object.Instantiate(EarthDrill.Prefab, _place, Quaternion.identity).GetComponent<EarthDrill>();
            _drill.attack.SetAttackInfo(Enemy.globalEnemySkillCategory, "EarthLancerDrillCharge", 1, false);
            _made++;
            if (_icicle != null && !_icicle.destroyed) _over++;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            string stage = order[1];
            if (stage == "arm")
            {
                if (!isNew) return;
                Clear();
                _place = Middle;
                _icicle = UnityEngine.Object.Instantiate(Icicle.Prefab, _place, Quaternion.identity).GetComponent<Destructible>();
                _icicle.health.invulnerable = true; // a broken one has no box to touch, and the host's word would break the guest's
                _maker = new GameObject("DrillsInUpdate");
                _maker.AddComponent<InUpdate>();
                _asked = _made = _over = _early = _touched = 0;
                _turns = _said = false;
                _seen = "";
                _next = now + EachSec;
                Answer(order, Ready);
                return;
            }
            if (stage != "make" || _said || now < _next || _made < _asked) return;
            if (_asked < Drills)
            {
                _asked++;
                _next = now + EachSec;
                if (Test.IsHostRole && order[2] == New) InUpdate.Due = true;
                else
                {
                    Make();
                    if (Test.IsHostRole) Diagnostics.SyncRecorder.DrillMadeLate(_place); // its strike is the test's, and the guest has none
                }
            }
            else if (!_turns)
            {
                _next = now + TurnsSec;
                _turns = true;
                _drill!.Activate();
            }
            else
            {
                _said = true;
                _seen = $"{_over} {_early} {_touched}";
                Clear();
                Answer(order, _seen);
            }
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
