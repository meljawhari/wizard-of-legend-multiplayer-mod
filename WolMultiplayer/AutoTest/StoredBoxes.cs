#if DEBUG
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// The game strikes with boxes out of a pool of sixty (AttackGeneric). One that lies in the pool with its box on takes itself, at its next use, for one that still strikes: the game logs
    /// "recycled" and nobody puts it away again. It strikes whoever comes into it until the scene ends.
    /// </summary>
    internal static class StoredBoxes
    {
        private static readonly AccessTools.FieldRef<AttackGeneric, bool> NeverUsed = AccessTools.FieldRefAccess<AttackGeneric, bool>("initReset");
        private static AttackGeneric[] _boxes = new AttackGeneric[0];

        internal static int Looked { get; private set; }

        internal static bool IsOn(AttackGeneric one) => one.GetComponent<CircleCollider2D>() is CircleCollider2D circle && circle != null && circle.enabled
            || one.GetComponent<BoxCollider2D>() is BoxCollider2D box && box != null && box.enabled;

        /// <summary>What lies there with its box on, or "".</summary>
        internal static string Wrong()
        {
            Looked = 0;
            if (_boxes.Length == 0 || _boxes[0] == null)
            {
                var any = GameController.Instance;
                if (any == null) return "";
                _boxes = RefusedAttacks.Stored(any.gameObject).Where(one => one != null).Select(one => one.GetComponent<AttackGeneric>()).Where(one => one != null).ToArray();
            }
            int wrong = 0;
            foreach (var one in _boxes)
            {
                if (one == null || NeverUsed(one)) continue;
                Looked++;
                if (!one.gameObject.activeSelf && IsOn(one)) wrong++;
            }
            return wrong == 0 ? "" : $"{wrong} of {_boxes.Length} attacks of the pool were put away with their box on: each strikes for good from its next use on";
        }
    }
}
#endif
