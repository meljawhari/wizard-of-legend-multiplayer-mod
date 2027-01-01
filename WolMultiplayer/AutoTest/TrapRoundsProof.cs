#if DEBUG
using System.Collections;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // trap-rounds
    // A group of traps in time with the fast clock (HazardFireWall, 1.5 s for a round) is switched on just as the clock turns, as a wizard who steps on
    // the switch can do. A trap waits for its next warning, so a guest that is one phase behind shows a round that the host never had.
    //   after-the-turn   the host switches right after the warning is over: both screens wait almost a round
    //   at-the-turn      right before it is over: a round begins on both screens or on neither
    //
    // Without the fix: in HazardRoomSync.cs, Show, leave out TrapClockSync.ShowNow() and the call of Begin.
    // Expected then: after-the-turn fails, in most tries.
    [Scenario("trap-rounds")]
    internal sealed class TrapRoundsProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel";
        private const int Tries = 8;
        private const float LimitSec = 10f, StartedSec = 0.5f, PhaseSec = 0.75f, LookSec = 0.6f, BeforeSec = 0.03f;

        private static readonly AccessTools.FieldRef<Hazard, Hazard.ActivationState> At =
            AccessTools.FieldRefAccess<Hazard, Hazard.ActivationState>("currentState");
        private static readonly System.Reflection.FieldInfo Phase = AccessTools.Field(typeof(Hazard), "gRapidAltPri");

        private HazardRoom? _group;
        private Hazard? _wall;
        private int _begun;  // rounds of this group on this screen
        private bool _was;
        private Hazard.ActivationState _phase;
        private float _turnedAt;

        public TrapRoundsProof(IScenarioHost test) : base(test, false) { }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            foreach (bool after in new[] { true, false })
            {
                int alike = 0, waited = 0;
                string seen = "";
                for (int i = 0; i < Tries; i++)
                {
                    Order("build", i.ToString(), after.ToString());
                    Build();
                    yield return Until("guest-built", LimitSec, () => GuestSays() == "built");
                    yield return Wait(StartedSec);
                    var ends = after ? Hazard.ActivationState.Activated : Hazard.ActivationState.Windup;
                    float at = after ? 0f : PhaseSec - BeforeSec;
                    yield return Until("clock-turned", LimitSec, () => _phase != ends);
                    yield return Until("clock-turned", LimitSec, () => _phase == ends && Time.time - _turnedAt >= at);
                    _group!.HazardTriggered(true);
                    yield return Wait(LookSec);
                    int here = _begun;
                    Order("count", i.ToString(), after.ToString());
                    yield return Within(LimitSec, () => GuestSays().StartsWith("rounds "));
                    if (GuestSays() == "rounds " + here) alike++;
                    if (here == 0) waited++;
                    seen += $"{here}/{GuestSays().Replace("rounds ", "")} ";
                }
                // If the host's had begun at once, the switch came too early and nothing was tested.
                bool good = alike == Tries && (!after || waited == Tries);
                string what = $"rounds begun on the host / the guest: {seen}";
                if (good) Test.Pass(after ? "after-the-turn" : "at-the-turn", what);
                else Test.Fail(after ? "after-the-turn" : "at-the-turn", what);
            }
        }

        protected override void Judge(bool isHost) { }

        // The same on both screens; the message names the room by its number.
        private void Build()
        {
            if (_group != null) Object.DestroyImmediate(_group.gameObject);
            _begun = 0;
            _was = false;
            var rooms = Level.GridRoomTupleList;
            if (rooms.Count == 0 || rooms[0].Second == null)
            {
                rooms.Clear();
                var room = new GameObject("trap-rounds room");
                // Each room of the game has these two, and its Start looks into them (Room.InitEntityLists).
                foreach (string part in new[] { "Enemies", "Interactables" }) new GameObject(part).transform.SetParent(room.transform, false);
                rooms.Add(new Tuple<TileGridSection, Room>(null!, room.AddComponent<Room>()));
            }
            var at = new Vector3(0f, 600f, 0f);
            _group = Make("HazardRoom", at, rooms[0].Second.transform).GetComponent<HazardRoom>();
            _wall = Make("HazardFireWall", at, _group.transform).GetComponent<Hazard>();
            _wall.activationType = Hazard.ActivationType.Timer;
            _wall.timerType = Hazard.TimerType.GRapidAlt;
            AccessTools.Field(typeof(Hazard), "isGlobalAltPrimary").SetValue(_wall, true);
        }

        private static GameObject Make(string name, Vector3 at, Transform parent) =>
            (GameObject)Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Hazard/" + name + ".prefab"), at, Quaternion.identity, parent);

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var phase = (Hazard.ActivationState)Phase.GetValue(null);
            if (phase != _phase) _turnedAt = Time.time;
            _phase = phase;
            // A round has begun with its warning, or with its fire if the warning was already over.
            bool runs = _wall != null && _wall.activationType == Hazard.ActivationType.Timer && At(_wall) != Hazard.ActivationState.Deactivated;
            if (runs && !_was) _begun++;
            _was = runs;
            if (Test.IsHostRole) return;
            switch (order[1])
            {
                case "build":
                    if (isNew) Build();
                    Answer(order, "built");
                    break;
                case "count": Answer(order, "rounds " + _begun); break;
            }
        }
    }
}
#endif
