#if DEBUG
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // chest-sync, last floor: five trap groups of the game, each with one fire far from everything, in the first
    // room of the floor. Few rooms have such groups, so every instance adds its own here. The switches
    // lie under a wizard, who presses them at once:
    //   0 the host's wizard, 1 the first guest's wizard, 2 pressed twice: on and off again, 3 no switch,
    //   4 a switch on the guests' screens only.
    // On the host 0 and 1 burn. Whatever a guest's own switches do, it must show the same.
    internal sealed class TrapSwitchRig
    {
        internal const string Mark = "trap groups ";
        internal const string Expected = "11000";
        internal const int SwitchedOn = 2;

        private const float StartedSec = 0.5f; // after that the groups have run Start and know their fire
        private static readonly int[] Switches = { 1, 1, 2, 0, 0 };

        private readonly List<HazardRoom> _groups = new List<HazardRoom>();
        private readonly List<Hazard> _fires = new List<Hazard>();
        private float _madeAt;
        private bool _pressed;

        // Every frame while the wizards stand on the last floor.
        internal void Tick(float now)
        {
            if (_groups.Count == 0 || _groups[0] == null) { Build(now); return; }
            if (_pressed || now - _madeAt < StartedSec) return;
            _pressed = true;
            for (int i = 0; i < _groups.Count; i++)
            {
                int count = i == 4 && !NetManager.IsHost ? 1 : Switches[i];
                Vector2 at = GameController.playerScripts[i == 1 ? 1 : 0].transform.position;
                for (int k = 0; k < count; k++) Make("HazardTrigger", at, _groups[i].transform);
            }
        }

        private void Build(float now)
        {
            _groups.Clear();
            _fires.Clear();
            _pressed = false;
            _madeAt = now;
            Transform room = Level.GridRoomTupleList[0].Second.transform;
            for (int i = 0; i < Switches.Length; i++)
            {
                Vector2 at = (Vector2)room.position + new Vector2(i * 10f, 600f);
                var group = Make("HazardRoom", at, room).GetComponent<HazardRoom>();
                var fire = Make("HazardFire", at, group.transform).GetComponent<Hazard>();
                fire.activationType = Hazard.ActivationType.Timer;
                fire.timerType = Hazard.TimerType.Global;
                _groups.Add(group);
                _fires.Add(fire);
            }
        }

        private static GameObject Make(string name, Vector2 at, Transform parent) =>
            (GameObject)Object.Instantiate(ChaosBundle.Get("Assets/Prefabs/Environment/Hazard/" + name + ".prefab"), at, Quaternion.identity, parent);

        // Read from the fires, not from what HazardRoomSync knows: 1 = burns.
        internal string Describe()
        {
            string state = "";
            if (_pressed)
                foreach (var fire in _fires) state += fire.activationType == Hazard.ActivationType.Disabled ? "0" : "1";
            return Mark + state;
        }
    }
}
#endif
