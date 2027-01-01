#if DEBUG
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
    // wave-gaps (2 instances): something that can break stands in the way of a wizard's wave on one screen only, as when it breaks there earlier or later than on the other.
    //   there-<arcana>-<co-op|versus>   a crate of the host's breaks as the wave begins, and on the guest's screen something still stands there: the guest's piece must come up all the same
    //   empty-<arcana>-<..>             the crate stands on the host's screen only: the guest's piece must not stay
    // Arcana: churning and vortex leave a piece out, combustion blasts before it (cast by the host's wizard); churning-own is cast by the guest's, whose screen is ahead of the host's.
    // What counts is where pieces stood for at least ShownSec, by the way from the first: whether one stood at the place in question, and how far the wave came.
    // churning-own, empty: the guest's own wave does not wait. It has the piece until the host's word is back, a round trip after the cast (0.25 and 0.29 s measured on a line of 200 ms), and then has to take it back:
    // up to TakenBackSec counts as gone. One that is never taken back stands for as long as is looked, about a second.
    // combustion, there: the guest goes by the word only if it is here in time, else its wave has blasted already. So for that one only the fact is written down.
    // Without the fix: in WaveGaps.cs, Has, "return free;" after "if (!NetManager.SessionActive) return free;": all steps fail but there-combustion-*.
    [Scenario("wave-gaps")]
    internal sealed class WaveGapsProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string Skill2 = "Skill2", Other = "WaveGapsTest";
        private const int ArcanaSlot = 2, InTheWay = 3; // which piece
        private const float ReadySec = 12f, RunSec = 12f, HoldSec = 0.1f, RetrySec = 1.5f, SeeSec = 1.2f, BlastSec = 3f, ShownSec = 0.12f, FlameSec = 0.04f, TakenBackSec = 0.4f; // a Combustion Wave blasts at its end; each of its flames before that is up for 0.06 s
        private const int Churning = 0, ChurningOwn = 1, Vortex = 2, Combustion = 3;
        private static readonly string[] Names = { "churning", "churning-own", "vortex", "combustion" };

        private static readonly AccessTools.FieldRef<Wave, int> Up = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, Transform[]> Pool = AccessTools.FieldRefAccess<Wave, Transform[]>("wavePoolTrans");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Last = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<Wave, float> Spacing = AccessTools.FieldRefAccess<Wave, float>("calculatedSpacing");

        private readonly BoolVarStatMod _survive = new BoolVarStatMod(Other, true, 0);
        private readonly HashSet<int> _before = new HashSet<int>();
        private readonly Dictionary<int, float> _shown = new Dictionary<int, float>(); // tenths of a unit from the start, and for how long
        private readonly List<GameObject> _things = new List<GameObject>();
        private Wave? _wave;
        private Vector2 _from, _way;
        private float _place, _step, _foundAt, _pressAt, _releaseAt;
        private bool _found, _over, _cast, _held;
        private int _done, _kind;
        private BossRoomEventHandler? _room;

        public WaveGapsProof(IScenarioHost test) : base(test, false)
        {
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
        }

        private static string NameOfStep(int kind, bool there, bool versus) => (there ? "there-" : "empty-") + Names[kind] + (versus ? "-versus" : "-co-op");

        private static IEnumerable<string> AllSteps() =>
            from versus in new[] { false, true } from kind in Enumerable.Range(0, Names.Length) from there in new[] { true, false } select NameOfStep(kind, there, versus);

        public override System.Func<IEnumerable<string>> StepNames => AllSteps;

        private static string ArcanaOf(int kind) => kind == Vortex ? Player.UseVortexWave.staticID : kind == Combustion ? Player.UseCombustionWave.staticID : Player.SummonChurningEarth.staticID;
        private static bool IsOfKind(int kind, Wave wave) => kind == Vortex ? wave is VortexWave : kind == Combustion ? wave is CombustionWave : wave is ChurningEarth;
        private static int CasterOf(int kind) => kind == ChurningOwn ? Guest : 0;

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
                for (int kind = 0; kind < Names.Length; kind++)
                    foreach (bool there in new[] { true, false })
                        yield return Only(NameOfStep(kind, there, versus), () => GapStep(kind, there, versus));
            }
            GameController.TogglePvpMode(false);
        }

        private IEnumerator GapStep(int kind, bool there, bool versus)
        {
            int caster = CasterOf(kind);
            PlaceEverywhere(Wizard(caster), Middle + 5f * Vector2.left);
            PlaceEverywhere(Wizard(caster == 0 ? Guest : 0), Middle + 5f * Vector2.left + 4f * Vector2.down);
            string which = kind + "/" + (there ? 1 : 0);
            Order("arm", which);
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            var problems = new List<string>();
            bool nothing = false;
            if (!HostSays("ready") || GuestSays() != "ready") problems.Add("not ready on both screens");
            Order("go", which);
            yield return Within(RunSec, () => _over && GuestSays() != "");
            string its = GuestSays(), own = _over ? Result() : "";
            if (own == "" || its == "") problems.Add($"no wave on {(own == "" ? "the host" : "the guest")}");
            else
            {
                string[] here = own.Split('/'), other = its.Split('/');
                // What the host has to do.
                if (here[0] != (there ? "there" : "empty")) nothing = true;
                bool written = there && kind == Combustion;
                bool tookBack = !there && kind == ChurningOwn && float.Parse(other[2], CultureInfo.InvariantCulture) <= TakenBackSec;
                if (!written && !tookBack && other[0] != here[0]) problems.Add(there ? "the guest's left a piece out" : "the guest's has a piece where the host's has none");
                if (!written && Mathf.Abs(int.Parse(here[1]) - int.Parse(other[1])) > 5f * _step) problems.Add("it came further on one screen");
            }
            string name = NameOfStep(kind, there, versus), detail = $"on the host {own}; on the guest {its}; piece {InTheWay} at {_place:F1}, a piece every {_step:F1}";
            if (nothing) problems.Insert(0, "NOTHING WAS TESTED: the host's wave did not do its part");
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            Order("rest", which);
            yield return Wait(4.5f); // a Churning Earth stays for four seconds
        }

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        // order: number, stage, which arcana / whether it is there
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            string[] which = order[2].Split('/');
            int kind = int.Parse(which[0]), caster = CasterOf(kind);
            bool there = which[1] == "1";
            bool casts = Test.IsHostRole == (caster == 0);
            switch (order[1])
            {
                case "arm":
                    if (isNew) Arm(kind, casts);
                    if (!IsFree(Wizard(0)) || !IsFree(Wizard(Guest))) return;
                    if (PlayerConfigSync.ArcanaOf(Wizard(caster).assignedSkills[ArcanaSlot]).Id != ArcanaOf(kind)) return;
                    Wizard(caster).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "go":
                    if (_over) return;
                    _cast = casts && !_found;
                    Follow(kind, there);
                    if (_over) Answer(order, Result());
                    break;
                case "rest":
                    if (!isNew) return;
                    _cast = false;
                    ClearAway();
                    break;
            }
        }

        private void ClearAway()
        {
            foreach (var thing in _things)
                if (thing != null) Object.Destroy(thing);
            _things.Clear();
        }

        private void Arm(int kind, bool casts)
        {
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _kind = kind;
            ClearAway();
            _shown.Clear();
            _wave = null;
            _found = _over = _cast = false;
            _before.Clear();
            foreach (var wave in SceneThings.All<Wave>()) _before.Add(wave.GetInstanceID());
            if (!casts) return;
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, ArcanaSlot, new RunArcana { Id = ArcanaOf(kind) });
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private void Follow(int kind, bool there)
        {
            if (!_found)
            {
                _wave = SceneThings.All<Wave>().FirstOrDefault(w => !_before.Contains(w.GetInstanceID()) && IsOfKind(kind, w));
                if (_wave == null || Spacing(_wave) <= 0f || _wave.moveVector == Vector2.zero) return;
                _found = true;
                _foundAt = Time.time;
                _way = _wave.moveVector.normalized;
                _step = Spacing(_wave);
                _from = Last(_wave) - Up(_wave) * _step * _way;
                _place = InTheWay * _step;
                if (Up(_wave) < InTheWay) PutInTheWay(_from + _place * _way, there); // else it is too late, and the host's shows it
            }
            if (_wave != null)
                foreach (var piece in Pool(_wave).Where(piece => piece != null && piece.gameObject.activeSelf))
                {
                    int along = Mathf.RoundToInt(10f * Vector2.Dot((Vector2)piece.position - _from, _way));
                    _shown.TryGetValue(along, out float shown);
                    _shown[along] = shown + Time.deltaTime;
                }
            if (Time.time > _foundAt + (kind == Combustion ? BlastSec : SeeSec)) _over = true;
        }

        private void PutInTheWay(Vector2 at, bool there)
        {
            Diagnostics.SyncRecorder.StepApart("something stands in the way of the wave on one screen only");
            if (Test.IsHostRole)
            {
                // The game's own crate, on the layer that stops a wave.
                var crate = Object.Instantiate(Icicle.Prefab, at, Quaternion.identity, Level.levelContainer).GetComponent<Destructible>();
                _things.Add(crate.gameObject);
                var bodies = crate.GetComponentsInChildren<Collider2D>();
                foreach (var body in bodies) body.gameObject.layer = LayerMask.NameToLayer("Obstacle");
                // Its body stands beside its place, and a Vortex looks at a spot of 0.05 only.
                crate.transform.position += (Vector3)(at - (Vector2)bodies.First("the body of the crate").bounds.center);
                if (there) crate.Break();
                else if (crate.health != null) KeepAlive(crate.health, _survive, true);
            }
            else if (there)
            {
                // No crate of the game's: PropSync would break it with the host's word, sooner or later than this wave comes by.
                var block = new GameObject(Other) { layer = LayerMask.NameToLayer("Obstacle") };
                block.transform.position = at;
                block.AddComponent<CircleCollider2D>().radius = 0.3f;
                _things.Add(block);
            }
        }

        // Of this screen: whether a piece stood at the place, how far the furthest was, in tenths of a unit, and for how many seconds one stood at the place.
        private string Result()
        {
            bool blasts = _kind == Combustion;
            bool IsThere(int along) => blasts ? along > 10f * _place - 4f * _step : Mathf.Abs(along - 10f * _place) <= 4f * _step;
            float least = blasts ? FlameSec : ShownSec, atPlace = _shown.Where(one => IsThere(one.Key)).Select(one => one.Value).DefaultIfEmpty(0f).Max();
            string seconds = atPlace.ToString("F2", CultureInfo.InvariantCulture);
            var stood = _shown.Where(one => one.Value >= least).Select(one => one.Key).ToList();
            return (atPlace >= least ? "there/" : "empty/") + (stood.Count == 0 ? 0 : stood.Max()) + "/" + seconds;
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
