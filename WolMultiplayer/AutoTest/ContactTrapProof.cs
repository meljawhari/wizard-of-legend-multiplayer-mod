#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // contact-traps / contact-traps-versus: two of each kind of trap that goes off when somebody steps on it, far from everything, on both screens. On one of
    // each pair somebody steps on the host's screen only, on the other on the guest's only, as when the two have a wizard a few centimetres apart at the edge.
    //   host-steps    the traps of the first kind of step went off, on both screens (on the host: that the test itself works)
    //   guest-steps   those of the second went off nowhere
    //   once-each     none went off twice
    //   stepped-on    this screen's own steps did touch each of its traps: without that the three above say nothing
    // Without the fix (ContactTraps) host-steps and guest-steps fail on the guest.
    [Scenario("contact-traps", -1)]
    [Scenario("contact-traps-versus", 2)]
    internal sealed class ContactTrapProof : HubScenario
    {
        private const float StepAt = 1.5f, OffAt = 1.7f, DoneAt = 4f; // the longest turn of these ends later
        private static readonly string[] Hazards = { "HazardEarth", "HazardFire", "HazardSpikeWall" };

        private sealed class Trap
        {
            public string Name = "";
            public Component Body = null!;
            public bool ByHost, Was, Touched;
            public int Times;
        }

        private readonly List<Trap> _traps = new List<Trap>();
        private readonly List<Foot> _feet = new List<Foot>();
        // Hears of a touch as the trap itself does.
        private sealed class Foot : MonoBehaviour
        {
            internal Trap On = null!;
            private void OnTriggerEnter2D(Collider2D other)
            {
                if (On.Body == null || !other.transform.IsChildOf(On.Body.transform)) return;
                // Not the flames or the gas of the trap, but what sets it off.
                var plate = On.Body is Hazard ? (Collider2D)AccessTools.Field(typeof(Hazard), "activationCollider").GetValue(On.Body) : null;
                if (plate == null || other == plate) On.Touched = true;
            }
        }

        private float _from;
        private bool _stepped;

        public ContactTrapProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2) { }

        protected override void Begin(float now)
        {
            _from = now;
            for (int pair = 0; pair < 2; pair++)
            {
                for (int i = 0; i < Hazards.Length; i++)
                {
                    var hazard = Make(ChaosBundle.Get("Assets/Prefabs/Environment/Hazard/" + Hazards[i] + ".prefab"), Hazards[i], i, pair).GetComponent<Hazard>();
                    hazard.activationType = Hazard.ActivationType.Trigger; // before its Start
                    Add(Hazards[i], hazard, pair);
                }
                var spikes = Make(ChaosBundle.Get("Assets/Prefabs/Environment/FloorSpike.prefab"), "FloorSpike", Hazards.Length, pair).GetComponent<FloorSpike>();
                spikes.mode = FloorSpike.FloorSpikeMode.Trigger;
                Add("FloorSpike", spikes, pair);
                var ice = Make(IceTrap.Prefab, "IceTrap", Hazards.Length + 1, pair).GetComponent<IceTrap>();
                ice.armTime = 0.1f;
                ice.duration = 30f;
                ice.attackAllies = true;
                Add("IceTrap", ice, pair);
            }
        }

        private static GameObject Make(Object prefab, string name, int column, int row)
        {
            // The same place on every screen: news find a trap by it.
            return (GameObject)Object.Instantiate(prefab, new Vector3(column * 20f, 600f + row * 20f, 0f), Quaternion.identity);
        }

        private void Add(string name, Component body, int pair) => _traps.Add(new Trap { Name = name, Body = body, ByHost = pair == 0 });

        protected override bool Act(float now)
        {
            float t = now - _from;
            foreach (var trap in _traps)
            {
                bool goes = GoesOff(trap.Body);
                if (goes && !trap.Was) trap.Times++;
                trap.Was = goes;
            }
            if (t >= StepAt && !_stepped)
            {
                _stepped = true;
                foreach (var trap in _traps)
                    if (trap.ByHost == IsHost) Step(trap);
            }
            if (t >= OffAt && _feet.Count > 0)
            {
                foreach (var foot in _feet) Object.Destroy(foot.gameObject);
                _feet.Clear();
            }
            if (t < DoneAt) return false;

            string missing = Names(x => x.ByHost && x.Times == 0), wrong = Names(x => !x.ByHost && x.Times > 0), twice = Names(x => x.Times > 1);
            string untouched = Names(x => x.ByHost == IsHost && !x.Touched && !(IsHost && x.Times > 0));
            Check("stepped-on", untouched == "" && _traps.Count > 1, untouched == "" ? $"{_traps.Count / 2} traps" : "never touched here: " + untouched);
            Check("host-steps", missing == "", missing == "" ? $"{_traps.Count / 2} traps went off" : "did not go off: " + missing);
            Check("guest-steps", wrong == "", wrong == "" ? "nothing went off" : "went off: " + wrong);
            Check("once-each", twice == "", twice == "" ? "none twice" : "went off again: " + twice);
            foreach (var trap in _traps)
                if (trap.Body != null) Object.Destroy(trap.Body.gameObject);
            return true;
        }

        private string Names(System.Predicate<Trap> which)
        {
            var names = new List<string>();
            foreach (var trap in _traps)
                if (which(trap)) names.Add(trap.Name);
            return string.Join(", ", names.ToArray());
        }

        private static bool GoesOff(Component trap)
        {
            if (trap == null) return false;
            if (trap is Hazard) return (bool)AccessTools.Field(typeof(Hazard), "hazardTriggered").GetValue(trap);
            if (trap is IceTrap) return (bool)AccessTools.Field(typeof(IceTrap), "explodeCompleted").GetValue(trap);
            return DecorationPrefabs.StateOf((FloorSpike)trap) != FloorSpike.FloorSpikeState.Disabled;
        }

        // The feet of a wizard, without the wizard: the traps know them by name.
        private void Step(Trap trap)
        {
            Vector2 at = trap.Body.transform.position;
            var wizard = GameController.playerScripts[NetManager.OwnSlot];
            var foot = new GameObject("AllyFloorContact") { layer = wizard.floorContact.layer };
            foot.transform.position = at + new Vector2(5f, 0f);
            foot.AddComponent<Rigidbody2D>().isKinematic = true;
            var shape = foot.AddComponent<CircleCollider2D>();
            shape.radius = 0.4f;
            shape.isTrigger = wizard.floorContact.GetComponent<Collider2D>().isTrigger;
            foot.GetComponent<Rigidbody2D>().position = at;
            var hears = foot.AddComponent<Foot>();
            hears.On = trap;
            _feet.Add(hears);
        }
    }
}
#endif
