#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // attack-meets: SuperArcher-leap-straight   a super archer backs off from a wizard straight above or below it, who is so little aside that the host's way tells a guest nothing of it. Forwards or
    //                               backwards, and which way it turns, hangs on that little. It leaps with the same picture to the same side on both screens. Without the fix
    //                               (SuperArcherStrafe.SameWay: leave out "__result =" on the host) the host's leaps backwards and turns left, the guest's forwards and to the right
    internal sealed partial class AttackMeetsProof
    {
        private const string LeapCase = "SuperArcher-leap-straight";
        private const float LeapFrom = 1.5f, LittleAside = 0.00003f, UntoldAside = 0.5f / (128f * 100f); // half a step of what goes out (EnemyWire, HoldScale)
        private static readonly Dictionary<int, string> _leaps = new Dictionary<int, string>(); // by the number of its state
        private static Vector2 _leapWay; // host: as the game worked it out
        private static bool _leapsAside;

        private static void NoteLeaps()
        {
            _leaps.Clear();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyStateSync), nameof(EnemyStateSync.HostStrafes)), prefix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(LeapIsFound)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(SuperArcher.SuperArcherStrafeState), nameof(SuperArcher.SuperArcherStrafeState.ExecuteSkill)), postfix: new HarmonyMethod(typeof(AttackMeetsProof), nameof(ArcherLeapt)));
        }

        // The way, and bit 0 of the kind: sideways.
        private static void LeapIsFound(Vector2 __1, byte __2)
        {
            _leapWay = __1;
            _leapsAside = (__2 & 1) != 0;
        }

        // The picture was asked for in this call, and is there when the frame is drawn. By the same conditions as the game's.
        private static void ArcherLeapt(SuperArcher ___parent, bool ___useStrafe, bool ___targetLinesActive)
        {
            if (___targetLinesActive || !EnemyStateSync.StateNumber(___parent.fsm, out _, out byte state) || _leaps.ContainsKey(state)) return;
            _leaps[state] = (___useStrafe || ___parent.isFacingRight ? "forwards" : "backwards") + " " + (___parent.isFacingRight ? "right" : "left");
        }

        private static string LeapsNow() => _leaps.Count == 0 ? "none" : string.Join("/", _leaps.Select(one => one.Key + ":" + one.Value).ToArray());

        private IEnumerator TryLeap()
        {
            yield return UntilMet(LeapCase, TryLeapOnce);
        }

        private IEnumerator TryLeapOnce(Attempt attempt)
        {
            Enemy enemy = null!;
            yield return Spawned("SuperArcher", made => enemy = made);
            string state = StateOf(enemy, typeof(SuperArcher.SuperArcherStrafeState));
            _leaps.Clear();
            _leapWay = Vector2.zero;
            // Where a wall is behind it, it leaps over the wizard, and the sides are the other way round.
            float side = attempt.Number % 2 == 1 ? -1f : 1f;
            Vector2 from = (Vector2)enemy.transform.position + LeapFrom * (_up.y >= 0f ? Vector2.down : Vector2.up);
            HostPlaces.Put(Wizard(0), from);
            var target = enemy.UpdateTargetInfo(-1f, false);
            if (target != null && target.transform != null)
            {
                float off = target.transform.position.x - enemy.transform.position.x; // what it aims at need not be the middle of the wizard
                HostPlaces.Put(Wizard(0), new Vector2(from.x - off + side * LittleAside, from.y));
                target = enemy.UpdateTargetInfo(-1f, false);
            }
            byte number = 0;
            if (target != null && state != "") enemy.fsm.ChangeState(state, true);
            bool began = target != null && enemy.fsm.currentState is SuperArcher.SuperArcherStrafeState && EnemyStateSync.StateNumber(enemy.fsm, out _, out number);
            Vector2 way = _leapWay;
            bool aside = _leapsAside;
            yield return Until(AttackSec, () => !began || _leaps.ContainsKey(number));
            yield return Wait(ShownSec);
            string here = began && _leaps.TryGetValue(number, out string leapt) ? leapt : "none";
            Order(LeaveSay, LeapCase);
            yield return Until(LimitSec, () => GuestSays() != "");
            string there = GuestSays().Split('/').Select(one => one.Split(':')).Where(one => one.Length == 2 && one[0] == number.ToString()).Select(one => one[1]).FirstOrDefault() ?? "none";
            string numbers = string.Format(CultureInfo.InvariantCulture, "its way on the host was {0:E2} aside ({1}); it leapt {2} on the host, {3} on the guest", way.x, aside ? "sideways" : "back", here, there);
            // It shoots against its way, so it turns left for a way that goes a little to the right.
            if (!began || aside || here == "none" || there == "none" || way.x <= 0f || way.x >= UntoldAside)
            {
                attempt.Miss("it did not back off straight enough, and to the side that gets lost: " + numbers);
                yield break;
            }
            Tell(LeapCase, here == there && _fault == "", $"{numbers} {_fault}");
        }
    }
}
#endif
