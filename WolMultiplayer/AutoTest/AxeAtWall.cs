#if DEBUG
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps axe-at-wall-<caster> of wall-places, on both screens: a wizard holds the button of the Earth Axe until its last swing throws the axe, at a wall to the right.
    // The guest's axe is thrown FurtherOn units ahead of where it should be, so that at some of the distances only one of the two sees the wall at its first look.
    internal sealed class AxeAtWall
    {
        internal const string Arcana = "UseEarthAxeBasic";
        internal const float FurtherOn = 0.4f;
        // The three swings carry the wizard about 1.7 units, the axe has flown 2.4 units at its first look, and it sees a wall one unit away.
        internal static readonly float[] Distances = { 4.3f, 4.5f, 4.7f, 4.9f, 5.1f, 5.3f, 5.5f, 5.7f };
        internal const float Farthest = 5.7f;
        private const float Reach = 1f; // it sees a wall so near, on every side
        internal const float Beside = Reach + 0.25f; // so no other wall may be there: beside one each axe ends at its first look (wall-places-versus+fps120 2027-01-01_10-38-53, 16 of 16)
        internal const float Above = 0.9f; // the axe flies so far above the wizard's place (38.90 over 38.00, -11.85 over -12.75): room beside the wizard alone was not enough
        internal const int Aimed = 2; // casts from where the wall lies just between what the two can see
        internal const float SamePlace = 1f; // FurtherOn and two or three steps of the physics; without the repair more than two units
        private const float FirstLookSec = 0.125f, LongestSwingsSec = 4f;
        private const int SwingSlot = 0;

        private static AxeAtWall? _running;
        private readonly bool _shifts;
        private Player? _wizard;
        private bool _go, _down, _pressed, _looked, _near;
        private float _releaseAt, _thrownAt, _lookedFrom;
        private EarthAxeBasic? _axe;

        internal string Said { get; private set; } = "";

        internal AxeAtWall(bool shifts)
        {
            _shifts = shifts;
            _running = this;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxeBasic), nameof(EarthAxeBasic.InitThrow)), postfix: new HarmonyMethod(typeof(AxeAtWall), nameof(Thrown)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxeBasic), nameof(EarthAxeBasic.FixedUpdate)), prefix: new HarmonyMethod(typeof(AxeAtWall), nameof(Flies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxeBasic), nameof(EarthAxeBasic.EndAttack)), prefix: new HarmonyMethod(typeof(AxeAtWall), nameof(Ends)));
        }

        internal static bool IsWorn(Player wizard) => PlayerConfigSync.Is(wizard.assignedSkills[SwingSlot], new RunArcana { Id = Arcana });

        internal static void Wear(Player own)
        {
            var arcana = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, SwingSlot, new RunArcana { Id = Arcana });
            PlayerConfigSync.GiveArcana(own, arcana, PlayerConfigSync.ArcanaOf(own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        internal void Arm(Player wizard)
        {
            _wizard = wizard;
            _go = _down = _pressed = false;
            _axe = null;
            Said = "";
        }

        internal void Go() => _go = true;

        /// <summary>This wizard is to throw, or still has the button down.</summary>
        internal bool IsAt(Player own) => (_go || _down) && own != null && own == _wizard;

        internal void Stop() => _go = _down = false;

        // The caster's own screen.
        internal void Press(InputState state, Player own, bool isFree, float now)
        {
            string button = InputCapture.GameplayActions[SwingSlot];
            if (_down)
            {
                _down = now < _releaseAt && _axe == null;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return;
            }
            if (!_go || _pressed || !isFree) return;
            _pressed = _down = true;
            _releaseAt = now + LongestSwingsSec;
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
        }

        private static void Thrown(EarthAxeBasic __instance)
        {
            var test = _running;
            if (test == null || !test._go || test._axe != null || test._wizard == null || __instance.attack.atkInfo?.skillCategory != test._wizard.skillCategory) return;
            test._axe = __instance;
            test._thrownAt = Time.fixedTime;
            test._looked = test._near = false;
            if (!test._shifts) return;
            Vector3 there = __instance.transform.position + FurtherOn * Vector3.right;
            __instance.transform.position = there;
            var body = __instance.GetComponent<Rigidbody2D>();
            if (body != null) body.position = there;
        }

        // Whether a wall is in reach as the game looks for the first time, asked as the game asks.
        private static void Flies(EarthAxeBasic __instance)
        {
            var test = _running;
            if (test == null || __instance != test._axe || test._looked || Time.fixedTime - test._thrownAt < FirstLookSec) return;
            test._looked = true;
            test._lookedFrom = __instance.transform.position.x;
            test._near = !Globals.CheckCircle(__instance.transform.position, Reach, ChaosCollisions.layerUpperWall);
        }

        private static void Ends(EarthAxeBasic __instance)
        {
            var test = _running;
            if (test == null || test._axe == null || __instance != test._axe || test.Said != "") return;
            test.Said = $"{__instance.transform.position.x.ToString("F2", CultureInfo.InvariantCulture)} {(test._near ? "near" : "past")} "
                + (test._looked ? test._lookedFrom.ToString("F2", CultureInfo.InvariantCulture) : Never);
        }

        private const string Never = "never";

        /// <summary>How far before the wall the next wizard is to stand, so that by the last two axes only the guest's sees it at its first look. null: one of them never looked.</summary>
        internal static float? Between(string host, string guest, float from)
        {
            string[] a = host.Split(' '), b = guest.Split(' ');
            if (a.Length != 4 || b.Length != 4 || a[3] == Never || b[3] == Never) return null;
            float middle = (float.Parse(a[3], CultureInfo.InvariantCulture) + float.Parse(b[3], CultureInfo.InvariantCulture)) / 2f - from + Reach;
            return Mathf.Clamp(middle, Distances[0], Farthest);
        }

        /// <summary>"" = the axes ended in the same place. edge: only one of the two saw the wall at its first look.</summary>
        internal static string Judge(string host, string guest, out bool edge)
        {
            string[] a = host.Split(' '), b = guest.Split(' ');
            edge = false;
            if (a.Length != 4 || b.Length != 4 || a[0] != "saw" || b[0] != "saw") return "no axe was thrown";
            if (a[3] == Never || b[3] == Never) return "an axe ended before its first look";
            edge = a[2] != b[2];
            float apart = Mathf.Abs(float.Parse(a[1], CultureInfo.InvariantCulture) - float.Parse(b[1], CultureInfo.InvariantCulture));
            return apart <= SamePlace ? "" : $"{apart.ToString("F2", CultureInfo.InvariantCulture)} units apart";
        }
    }
}
#endif
