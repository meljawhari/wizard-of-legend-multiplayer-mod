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
    // late-release          in the hub, a basic arcana
    // late-release-versus   in the arena
    // late-release-stall    a basic arcana again, the guest alone, whose game stands still for 0.4 s as it lets go. The host's copy begins another swing meanwhile: it waits, and the
    //                       release ends it (began-too-many-in-silence). It must not strike, for somebody would lose health by a blow that its player never made. Also -versus.
    //                       Without the fix (SwingPatience.Waits: without its part for silent) no-swing-too-many fails with more on the host, nothing else.
    // late-release-arcana-stall  the two arcana again, but the guest's game stands still for 0.15 s as it lets go, as in a garbage
    //                       collection: its release leaves only then. The test holds nothing down. The host's wizard must not begin
    //                       another cast meanwhile, for one that has fired stays, and its player never saw it. Also -versus.
    //                       Without the fix (PlayerStateSync.RepeatWaits: return false) no-swing-too-many and none-begun-too-many fail, with more
    //                       on the host. Without its second part (NetManager.MayBeUp: only IsSilent) none-begun-too-many fails.
    // late-release-arcana   in the hub, Water Bounce and then Circle Strike, which cast again while held and take a charge
    //                       for each cast; late-release-arcana-versus in the arena
    // Water Bounce fires a moment after its cast begins. Circle Strike is out at once and is undone as long as its vortex
    // runs. In the hub's place late-release-arcana uses an empty room: there, after the series of Circle Strike with nobody
    // near, more follow with a knight in reach of each wizard. The extra vortex has then struck once when it goes (the test
    // holds its end back for that, as a later release would).
    // A held button swings again and again. Both players let go just before the next swing of their own wizard would begin.
    // On the other screen the button is up a moment too late, and the swing begins there: the test holds the button down for
    // that. It must end again before it strikes. Without that the other screen shows a swing that never happened, and on
    // the host it also hits.
    //
    // Without the fix: in Network/NetManager.cs, EndExtraCasts, begin with "return;".
    // Expected then: began-too-many passes, no-swing-too-many fails with more on the other screen; late-release-arcana
    // also fails charges-back.
    [Scenario("late-release")]
    [Scenario("late-release-versus")]
    [Scenario("late-release-stall")]
    [Scenario("late-release-stall-versus")]
    [Scenario("late-release-arcana")]
    [Scenario("late-release-arcana-versus")]
    [Scenario("late-release-arcana-stall")]
    [Scenario("late-release-arcana-stall-versus")]
    internal sealed class LateReleaseProof : SweepSession, IAutoTestScenario
    {
        private const float EarlySec = 0.05f;   // before the next swing; it strikes some 0.09 s after its beginning
        private const float LeastDownSec = 0.05f; // before that the animation may still be the one before
        private const int StallMs = 150, LongStallMs = 400; // the second is longer than SwingPatience.WaitSec and a swing
        private const float LimitSec = 150f /* twelve series, with the pauses of their arcana 80 s and more */, SettleSec = 1f;

        private static bool _go;
        private static int[] _skills = { 0 };   // button and slot; 0 is the basic arcana of the default loadout, with a combo
        private static readonly string[] Arcana = { "UseWaterBounce", "CircleStrike" };
        private readonly bool _arcana, _reach; // _reach: the last series have a knight beside the wizard
        private readonly bool _stall, _guestOnly;
        private readonly int PerSkill, Series;
        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const float LaterSec = 0.06f;    // the vortex strikes with its first physics step, and again 0.125 s later
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("LateRelease", true, 0);
        private BossRoomEventHandler? _room;
        private readonly Enemy?[] _knights = new Enemy?[2];
        private readonly float[] _madeAt = { -1f, -1f };
        private readonly int[,] _begun = new int[2, 2], _struck = new int[2, 2]; // on this screen: wizard's slot, arcana
        private readonly int[] _missing = new int[2]; // most charges missing as a series began, on this screen
        private readonly float[] _lastBegun = new float[2];
        private readonly Player?[] _watched = new Player?[2];
        private static LateReleaseProof? _self;
        private sealed class Vortex
        {
            public int Slot;
            public bool Done; // it has run its time
            public readonly Dictionary<Enemy, int> Hits = new Dictionary<Enemy, int>();
        }

        private readonly Dictionary<AquaVortex, Vortex> _vortices = new Dictionary<AquaVortex, Vortex>();
        private readonly Dictionary<Attack, Vortex> _attacks = new Dictionary<Attack, Vortex>();
        private static AquaVortex? _awoken;
        private int _series;
        private bool _down;
        private float _nextAt, _downAt;
        private string _guestSaid = "";

        public LateReleaseProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _go = false;
            _self = this;
            _arcana = test.ScenarioName.Contains("-arcana");
            _skills = _arcana ? new[] { 2, 3 } : new[] { 0 };
            PerSkill = _arcana ? 4 : 6;
            _stall = test.ScenarioName.Contains("-stall");
            _guestOnly = _stall && !_arcana;
            _reach = _arcana && !Versus && !_stall;
            Series = PerSkill * (_skills.Length + (_reach ? 1 : 0));
            if (_arcana)
            {
                GuestClaims.BelieveAll = true;
                // A Circle Strike is executed as it begins, also one that is undone: it counts when its vortex has run its time.
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(AquaVortex), nameof(AquaVortex.Awake)),
                    postfix: new HarmonyMethod(typeof(LateReleaseProof), nameof(Awoken)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player.CircleStrikeState), nameof(Player.CircleStrikeState.CreateAquaVortex)),
                    postfix: new HarmonyMethod(typeof(LateReleaseProof), nameof(VortexMade)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(AquaVortex), nameof(AquaVortex.FixedUpdate)),
                    postfix: new HarmonyMethod(typeof(LateReleaseProof), nameof(VortexRuns)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Attack), nameof(Attack.ExecuteAttack)),
                    postfix: new HarmonyMethod(typeof(LateReleaseProof), nameof(Touched)));
                if (_reach)
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(PlayerStateSync), "EndExtraCast"),
                        prefix: new HarmonyMethod(typeof(LateReleaseProof), nameof(NotYet)));
            }
            if (!_stall) F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.OwesCast)),
                postfix: new HarmonyMethod(typeof(LateReleaseProof), nameof(UpTooLate)));
            InputCapture.SetScriptedProvider(Poll);
        }

        private static void Awoken(AquaVortex __instance) => _awoken = __instance;

        private static void VortexMade(Player.CircleStrikeState __instance)
        {
            int slot = __instance.parent.playerID;
            if (!_go || _self == null || _awoken == null || slot < 0 || slot >= 2) return;
            var vortex = new Vortex { Slot = slot };
            _self._vortices[_awoken] = vortex;
            _self._attacks[_awoken.attack] = vortex;
            _self._madeAt[slot] = Time.unscaledTime;
        }

        private static void VortexRuns(AquaVortex __instance, bool ___hitComplete)
        {
            if (___hitComplete && _self != null && _self._vortices.TryGetValue(__instance, out var vortex) && !vortex.Done)
            {
                vortex.Done = true;
                _self._struck[vortex.Slot, 1]++;
            }
        }

        private static void Touched(Attack __instance, Collider2D __0)
        {
            if (_self == null || !_self._attacks.TryGetValue(__instance, out var vortex)) return;
            var enemy = __0.GetComponentInParent<Enemy>();
            if (enemy == null) return;
            vortex.Hits.TryGetValue(enemy, out int hits);
            vortex.Hits[enemy] = hits + 1;
        }

        // The release is not there yet: the extra Circle Strike runs on until its vortex has struck.
        private static bool NotYet(int __0)
        {
            var wizards = GameController.playerScripts;
            return !(_go && _self != null && __0 >= 0 && __0 < 2 && wizards != null && wizards[__0] != null
                && wizards[__0].fsm.currentState is Player.CircleStrikeState && Time.unscaledTime - _self._madeAt[__0] < LaterSec);
        }

        // On the other screen the button stays down during the first swing.
        private static void UpTooLate(int __0, string __1, ref bool __result)
        {
            if (!_go || __0 == InputCapture.LocalSlot) return;
            int skill = PlayerStateSync.CastingSlot(__0);
            if (Array.IndexOf(_skills, skill) >= 0 && __1 == InputCapture.GameplayActions[skill]
                && WolMultiplayer.AttackDice.CastsSincePress(__0, skill) == 1) __result = true;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (_reach) yield return Load(RoomScene);
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            Order("go");
            yield return Within(LimitSec, () => _series >= Series && Said().Length == SaidLength && Said()[0] >= Series);
            yield return Wait(SettleSec);
            _guestSaid = GuestSays();
        }

        // Series; for each wizard and arcana: begun, struck, level; for each wizard: the most charges missing.
        private int SaidLength => 1 + 2 * _skills.Length * 3 + 2;

        private int[] Said() => Numbers(GuestSays());

        private static int[] Numbers(string said)
        {
            string[] words = said.Split(',');
            return words.All(w => int.TryParse(w, out _)) ? words.Select(int.Parse).ToArray() : new int[0];
        }

        private string Seen()
        {
            string seen = _series.ToString();
            for (int slot = 0; slot < 2; slot++)
                for (int i = 0; i < _skills.Length; i++)
                    seen += $",{_begun[slot, i]},{_struck[slot, i]},{Wizard(slot).assignedSkills[_skills[i]].currentLevel}";
            for (int slot = 0; slot < 2; slot++) seen += $",{_missing[slot]}";
            return seen;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            for (int slot = 0; slot < 2; slot++) Watch(slot, Wizard(slot));
            if (_skills.Any(skill => Wizard(0).assignedSkills[skill] == null || Wizard(Guest).assignedSkills[skill] == null)) return;
            if (_arcana && !(Has(Wizard(0)) && Has(Wizard(Guest))))
            {
                if (isNew && !Has(Own)) Equip();
                return;
            }
            _go = true;
            if (_reach)
            {
                KeepKnightsAlive(_survive, true);
                if (Test.IsHostRole) HoldKnights();
            }
            Answer(order, Seen());
        }

        // Host: from the series with a knight in reach on, it stands a step in front of its wizard, where the vortex comes.
        private void HoldKnights()
        {
            int[] guest = Said();
            for (int slot = 0; slot < 2; slot++)
            {
                int series = slot == 0 ? _series : guest.Length == SaidLength ? guest[0] : 0;
                if (series < PerSkill * _skills.Length) continue;
                Vector3 place = Wizard(slot).transform.position + Vector3.up;
                var knight = _knights[slot];
                if (knight == null)
                {
                    knight = _knights[slot] = Enemy.Spawn("Knight", place, Level.levelContainer, false, true, false, true, false);
                    HarmlessEnemy.Make(knight); // it does not strike
                }
                EnemyPlaces.Put(knight, place);
            }
        }

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_reach && _room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private void Watch(int slot, Player wizard)
        {
            if (_watched[slot] == wizard) return;
            _watched[slot] = wizard;
            wizard.skillEnterEventHandlers += skill =>
            {
                int i = Index(wizard, skill);
                if (!_go || i < 0) return;
                _begun[slot, i]++;
                // The game takes the charge after this, so the first cast of a series finds what the last one left.
                if (_arcana && Time.unscaledTime - _lastBegun[slot] > 1f)
                    _missing[slot] = Mathf.Max(_missing[slot], skill.cooldownRef.MaxChargeCount - skill.cooldownRef.chargeCount);
                _lastBegun[slot] = Time.unscaledTime;
            };
            wizard.skillExecEventHandlers += skill =>
            {
                int i = Index(wizard, skill);
                if (_go && i >= 0 && !(skill is Player.CircleStrikeState)) _struck[slot, i]++;
            };
        }

        private static int Index(Player wizard, Player.SkillState skill) =>
            Array.FindIndex(_skills, s => ReferenceEquals(skill, wizard.assignedSkills[s]));

        private static bool Has(Player wizard) =>
            Enumerable.Range(0, _skills.Length).All(i => PlayerConfigSync.Is(wizard.assignedSkills[_skills[i]], new RunArcana { Id = Arcana[i] }));

        private static void Equip()
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < _skills.Length; i++) Wardrobe.Put(arcana, _skills[i], new RunArcana { Id = Arcana[i] });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private InputState Poll()
        {
            var state = new InputState();
            if (!_go || GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return state;
            float now = Time.unscaledTime;
            int skill = _skills[Mathf.Min(_series / PerSkill, _skills.Length - 1)]; // the knight's series are of the last one
            string button = InputCapture.GameplayActions[skill];
            state.AimVector = Vector2.up;
            if (_guestOnly && Test.IsHostRole)
            {
                _series = Series;
                return state;
            }
            var swing = Own.assignedSkills[skill];
            if (_down)
            {
                bool swings = ReferenceEquals(Own.fsm.currentState, swing);
                bool held = swings ? now - _downAt < LeastDownSec || UntilFree(Own, swing) > EarlySec : now < _nextAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                if (held) return state;
                // Before the release is sent.
                if (_stall && !Test.IsHostRole) LaneLink.Nap(_guestOnly ? LongStallMs : StallMs);
                _down = false;
                _series++;
                // For an arcana one charge is back after this, but not two.
                _nextAt = now + (_arcana ? swing.cooldownRef.MaxTime * 1.4f : 0.6f);
                return state;
            }
            if (_series >= Series || now < _nextAt || !IsFree(Own)) return state;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _downAt = now;
            _nextAt = now + 0.1f; // the swing must have begun by then
            return state;
        }

        // Until this cast can be cut short (s). Before its animation has begun: long.
        private static float UntilFree(Player wizard, Player.SkillState cast)
        {
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            bool done = cast is Player.MeleeAttackState melee ? melee.attackExecuted : cast.skillExecuted;
            return !done ? 1f : (cast.cancelThreshold - shown.normalizedTime) * shown.length;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int[] here = Numbers(Seen()), there = Numbers(_guestSaid);
            if (there.Length != here.Length)
            {
                Test.Fail("no-swing-too-many", $"the guest's answer is '{_guestSaid}'");
                return;
            }
            string all = $"series, then begun, struck and level of the host's and of the guest's wizard, then charges missing: "
                + $"host {Seen()}, guest {_guestSaid}";
            bool enough = here[0] >= Series && there[0] >= Series, same = true, level = true, tooMany = true;
            string counts = "";
            for (int i = 0; i < _skills.Length; i++)
            {
                int host = 1 + i * 3, guest = 1 + _skills.Length * 3 + i * 3; // where begun of each wizard's arcana is
                enough &= (_guestOnly || here[host] >= PerSkill) && there[guest] >= PerSkill;
                same &= here[host + 1] == there[host + 1] && here[guest + 1] == there[guest + 1];
                level &= here[host + 2] == there[host + 2] && here[guest + 2] == there[guest + 2];
                // If the other screen began no swing too many, nothing was tested.
                int onHost = here[guest] - there[guest], onGuest = there[host] - here[host];
                tooMany &= onHost >= PerSkill / 2 && onGuest >= PerSkill / 2;
                counts += $"{onHost} on the host, {onGuest} on the guest; ";
            }
            Check("no-swing-too-many", enough && same, all);
            Check("same-level", level, all); // its damage depends on it
            // With a stall the fix is that the other screen begins none too many.
            if (!_stall) Check("began-too-many", tooMany, counts);
            else if (_guestOnly) Check("began-too-many-in-silence", here[4] - there[4] >= PerSkill / 2, counts); // without them nothing was tested
            else
            {
                int[] more = Enumerable.Range(0, _skills.Length).Select(i => 1 + _skills.Length * 3 + i * 3).Select(guest => here[guest] - there[guest]).ToArray();
                Check("none-begun-too-many", enough && more.All(m => m == 0),
                    "the host's copy of the guest's wizard began more casts than its player: " + string.Join(", ", more.Select(m => m.ToString()).ToArray()));
            }
            if (_reach)
            {
                // Those that never ran out are the extra ones that went.
                var gone = _vortices.Values.Where(vortex => !vortex.Done).ToList();
                var hit = gone.Where(vortex => vortex.Hits.Count > 0).ToList();
                string what = $"{gone.Count} extra vortices went, {hit.Count} of them had struck, at most "
                    + $"{(hit.Count == 0 ? 0 : hit.Max(vortex => vortex.Hits.Values.Max()))} times";
                Check("extra-struck-once", hit.Count >= PerSkill / 2 && hit.All(vortex => vortex.Hits.Values.All(times => times == 1)), what);
            }
            if (_arcana) Check("charges-back", here.Skip(here.Length - 2).Concat(there.Skip(there.Length - 2)).All(missing => missing == 0), all);
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }
    }
}
#endif
