#if DEBUG
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // parry / parry-versus: the host's wizard runs into a blow and parries it. Two more blows land while the parry runs,
    // and an item guards them. Every screen shows three guarded blows and one parry.
    // Without the fix (WizardHitSync: Parried when the wizard is parrying after the hit) the guest shows three parries.
    // parry-shown: the parry has its large spark and its short stop of the game on every screen, once.
    // Without the fix (WizardHitSync, ShowParry: begin with "return;") the guest shows neither.
    // bursts-at-the-hosts-place (guest): the relics' answer to the parry comes from where the host's does, though this screen shows
    // the wizard two units beside it as the news arrives. Without the fix (WizardHitSync.AnswerParry: leave out the line that sets origin.position) it is two units off.
    [Scenario("parry", -1)]
    [Scenario("parry-versus", 2)]
    internal sealed class ParryProof : HubScenario
    {
        private const string Parry = "PlayerParry";
        private const float RunAt = 2f, DoneAt = 6f;
        private const float BetweenSec = 0.08f; // a parry lasts 0.25 s and more
        private const int Blows = 3;

        private static readonly AccessTools.FieldRef<Player, bool> ParryActive = AccessTools.FieldRefAccess<Player, bool>("parryActive");
        private static int _parries, _guarded, _sparks, _stops;
        private const float Aside = 2f, SamePlace = 0.5f, NearWizard = 1.5f;
        private static readonly StageFile _hostsPlace = new StageFile("parry-place");
        private static Vector2? _answeredAt;
        private static Vector2 _struckAt;
        private float _from, _nextBlow;
        private int _dealt;
        private bool _outside; // a blow came when the parry was over

        public ParryProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2)
        {
            _parries = _guarded = _sparks = _stops = 0;
            _answeredAt = null;
            _struckAt = Vector2.zero;
            if (IsHost) _hostsPlace.Clear();
            else F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WizardHitSync), "GuestReceive"),
                prefix: new HarmonyMethod(typeof(ParryProof), nameof(PutAside)), postfix: new HarmonyMethod(typeof(ParryProof), nameof(PutBack)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitSparkEmitter), "EmitSingle"),
                postfix: new HarmonyMethod(typeof(ParryProof), nameof(Sparks)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(TimeScaleController), "SetTimeScaleDelayOverRealTime"),
                postfix: new HarmonyMethod(typeof(ParryProof), nameof(Stops)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.ParryState), "OnEnter"),
                postfix: new HarmonyMethod(typeof(ParryProof), nameof(Parries)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), "AnnounceTakeDamageEnter"),
                postfix: new HarmonyMethod(typeof(ParryProof), nameof(Struck)) { priority = Priority.Last });
        }

        private static void PutAside(WizardHit hit, out Vector3? __state)
        {
            __state = null;
            if (!IsHosts(GameController.playerScripts[hit.Slot]) || (hit.Flags & HitFlags.Parried) == 0) return;
            var body = GameController.playerScripts[0].transform;
            __state = body.position;
            body.position += Vector3.up * Aside;
            WolMultiplayer.Diagnostics.SyncRecorder.WizardPut(0, __state.Value, body.position); // the spark is drawn at the wizard, so it goes aside too
        }

        private static void PutBack(Vector3? __state)
        {
            if (!(__state is Vector3 before)) return;
            var body = GameController.playerScripts[0].transform;
            WolMultiplayer.Diagnostics.SyncRecorder.WizardPut(0, body.position, before); // what was drawn between the two words was drawn aside
            body.position = before;
        }

        private static void Answers(AttackInfo info, Vector2 way)
        {
            _struckAt = info.targetPosition;
            _answeredAt = GameController.playerScripts[0].attackOriginTrans.position;
        }

        private static void Sparks(HitSparkType __0) { if (__0 == HitSparkType.Large) _sparks++; }

        private static void Stops() => _stops++;

        private static bool IsHosts(Player? wizard) => wizard != null && wizard.playerID == 0;

        private static void Parries(Player ___parent)
        {
            if (IsHosts(___parent)) _parries++;
        }

        private static void Struck(Player ___playerEntity, bool ___guardNextAtk)
        {
            if (IsHosts(___playerEntity) && ___guardNextAtk) _guarded++;
        }

        protected override void Begin(float now)
        {
            _from = now;
            // What the relic for parries does.
            GameController.playerScripts[0].SetParryCheckStatus(new BoolVarStatMod("ParryProof", true, 0), true);
            GameController.playerScripts[0].parryEventHandlers += Answers;
        }

        protected override void Drive(InputState state)
        {
            if (IsHost && _dealt == 0 && Time.unscaledTime - _from > RunAt) state.MoveVector = Vector2.right;
        }

        protected override bool Act(float now)
        {
            if (IsHost && _dealt < Blows)
            {
                var wizard = GameController.playerScripts[0];
                bool first = _dealt == 0;
                if (first ? wizard.fsm.currentStateName == "Run" && ParryActive(wizard) : now >= _nextBlow)
                {
                    _outside |= !first && wizard.fsm.currentStateName != Parry;
                    if (!first) wizard.health.GuardNextAtk = true; // as the item does
                    Strike(wizard);
                    _dealt++;
                    _nextBlow = now + BetweenSec;
                }
            }
            if (now - _from < DoneAt) return false;

            if (IsHost) Check("blows-during-the-parry", _dealt == Blows && !_outside, $"{_dealt} of {Blows} dealt, one came after the parry: {_outside}");
            Check("one-parry", _parries == 1 && _guarded == Blows, $"{_guarded} guarded blows, {_parries} parries");
            string here = _answeredAt is Vector2 at ? F(at.x) + " " + F(at.y) : "";
            if (IsHost) _hostsPlace.Write(here);
            else
            {
                string[] there = _hostsPlace.Read().Split(' ');
                if (there.Length < 2 && now - _from < DoneAt + 10f) return false;
                Check("bursts-at-the-hosts-place", there.Length == 2 && _answeredAt is Vector2 own
                    && Vector2.Distance(own, new Vector2(Number(there[0]), Number(there[1]))) < SamePlace, $"here {here}, on the host {string.Join(" ", there)}");
            }
            // The spark of a parry is drawn from there. This blow leaves it out, as most of the tests' do (TestBlows). Only the host draws it by the blow.
            if (IsHost) Check("blow-names-the-struck", _answeredAt is Vector2 origin && Vector2.Distance(origin, _struckAt) < NearWizard,
                $"the blow says {F(_struckAt.x)} {F(_struckAt.y)}, the wizard was at {here}");
            Check("parry-shown", _sparks == 1 && _stops == 1, $"{_sparks} large sparks, the game stopped {_stops} times");
            return true;
        }

        private static string F(float value) => value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        private static void Strike(Player wizard)
        {
            var by = GameController.playerScripts[1];
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "ParryProof", damage = 1, attackingVector = Vector2.left,
                knockbackVector = Vector2.left, attackerPosition = wizard.transform.position + Vector3.right,
            }, by);
        }
    }
}
#endif
