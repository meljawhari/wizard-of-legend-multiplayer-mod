#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Enemies that die on the host while a guest's game stands still for one long frame (rooms-earth-2 2026-12-29_20-23-38, 236.8 s).
    //   Lancer-dies-before-its-blow, Knight-...   killed just before its blow sounds, and the guest's copy, a little behind, comes to that moment in the long frame: it
    //                           strikes on neither screen. Without the fix: in EnemyStream.cs, FrameFor, give back "frame": 0 on the host, 1 on the guest
    //   Ghoul-thrown-body       thrown and killed on its way: the guest's body flies on from where it is. Without the fix: in EnemyDeath.cs, LastWay.Passed, give back
    //                           "frameSec": it is 2 units further in one picture
    internal sealed partial class LastShotsProof
    {
        private const string NoStrike = "-dies-before-its-blow", BodyCase = "Ghoul-thrown-body", Thrown = "Ghoul", NapAtBlow = "nap-at-blow", NapAtThrow = "nap-at-throw";
        private static readonly string[] Strikers = { "Lancer", "Knight" };
        private const int BlowNapMs = 180, ThrowNapMs = 250;
        private const float NapBefore = 0.1f; // the copy is about 0.07 s behind, so the news of the death comes in that frame
        private const float ThrownSpeed = 25f, ThrownSec = 0.06f, LeastSpeed = 12f; // units a second, as the barrel threw the ghoul
        private const float MostInAPicture = 1.5f; // a glide goes at twice the body's speed at most: 0.8 in a sixtieth of a second

        private static readonly AccessTools.FieldRef<Enemy, float> BlowSoundsAt = AccessTools.FieldRefAccess<Enemy, float>("attackAnimAudioPlayTime");

        private readonly Dictionary<string, List<string>> _longTries = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _longWrong = new HashSet<string>();
        private string _napFor = "";   // guest: the moment that it still waits for
        private bool _napped, _glided; // guest
        private Enemy? _body;          // guest
        private Vector2 _bodyAt;
        private float _bodyStep;

        // Seconds until the picture of its blow comes to the sound; -1: it does not show that picture yet.
        private static float UntilItSounds(Enemy enemy)
        {
            if (!(enemy.fsm.currentState is Enemy.AttackState) || enemy.anim == null || enemy.anim.speed <= 0f) return -1f;
            var clips = enemy.anim.GetCurrentAnimatorClipInfo(0);
            if (clips.Length == 0 || !clips[0].clip.name.Contains("Attack")) return -1f;
            return Mathf.Max(0f, BlowSoundsAt(enemy) - enemy.anim.GetAnimTime()) * clips[0].clip.length / enemy.anim.speed;
        }

        // True: the order is one of these.
        private bool ObeyLong(string[] order, bool isNew)
        {
            if (isNew && (order[1] == NapAtBlow || order[1] == NapAtThrow))
            {
                _blows = 0;
                _napped = _glided = false;
                _body = null;
                _bodyStep = 0f;
                _napFor = Test.IsHostRole ? "" : order[1];
                if (!Test.IsHostRole) Diagnostics.SyncRecorder.StepApart(order[1]);
            }
            if (!Test.IsHostRole) LookForTheMoment();
            switch (order[1])
            {
                case NapAtBlow:
                case NapAtThrow: Answer(order, "ready"); return true;
                case "mimic-shows": Answer(order, MimicShows()); return true;
                case "struck": Answer(order, $"{_blows} {(_napped ? 1 : 0)}"); return true;
                case "flown": Answer(order, string.Format(CultureInfo.InvariantCulture, "{0:F2} {1} {2}", _bodyStep, _napped ? 1 : 0, _glided ? 1 : 0)); return true;
                default: return false;
            }
        }

        private void LookForTheMoment()
        {
            if (_body != null)
            {
                Vector2 at = _body.transform.position;
                _bodyStep = Mathf.Max(_bodyStep, Vector2.Distance(at, _bodyAt));
                _bodyAt = at;
                _glided |= EnemyStateSync.Gliding.Any(one => one.NetId != null && ReferenceEquals(one.NetId.Entity, _body));
            }
            if (_napFor == "") return;
            foreach (var enemy in LivingEnemies().OfType<Enemy>().ToList())
            {
                if (enemy.fsm?.currentState == null) continue;
                bool blow = _napFor == NapAtBlow;
                if (blow ? !(UntilItSounds(enemy) is float left && left >= 0f && left <= NapBefore) : enemy.fsm.currentStateName != Stun) continue;
                _napFor = "";
                _napped = true;
                if (!blow)
                {
                    _body = enemy;
                    _bodyAt = enemy.transform.position;
                }
                LaneLink.Nap(blow ? BlowNapMs : ThrowNapMs);
                return;
            }
        }

        private void Tried(string step, string said, bool good)
        {
            if (!_longTries.TryGetValue(step, out var tries)) _longTries[step] = tries = new List<string>();
            tries.Add(said);
            if (!good) _longWrong.Add(step);
        }

        private IEnumerator TryNoStrike(string who, int before)
        {
            yield return TakePlaces();
            var enemy = Wake(who, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order(NapAtBlow);
            yield return Until("guest-waits-for-the-blow", LimitSec, () => GuestSays() == "ready");
            _blows = 0;
            bool killed = false;
            if (Lives(enemy) && enemy.UpdateTargetInfo(-1f, false) != null)
            {
                yield return BeginAsInGame(enemy, "Attack");
                yield return Within(LimitSec, () =>
                {
                    if (!Lives(enemy) || enemy.fsm.currentStateName != "Attack" || _blows > 0) return true;
                    float left = UntilItSounds(enemy);
                    if (left < 0f || left > JustBefore + Time.deltaTime) return false;
                    killed = IsTold(enemy);
                    Blow(enemy);
                    return true;
                });
            }
            yield return Wait(ShownSec);
            int here = _blows;
            Order("struck");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split(' ');
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            bool came = killed && here == 0 && there.Length == 2 && there[1] == "1";
            if (!came && Repeats(who + NoStrike, before))
            {
                yield return TryNoStrike(who, before + 1);
                yield break;
            }
            Tried(who + NoStrike, $"{here} / {there[0]}" + (came ? "" : " (no try)"), came && there[0] == "0");
        }

        private IEnumerator TryBody(int before)
        {
            yield return TakePlaces();
            var enemy = Wake(Thrown, Beside);
            HarmlessEnemy.Make(enemy);
            yield return Wait(AwakeSec);
            Order(NapAtThrow);
            yield return Until("guest-waits-for-the-throw", LimitSec, () => GuestSays() == "ready");
            float speed = 0f;
            if (Lives(enemy))
            {
                enemy.fsm.ChangeState(Stun, true);
                enemy.rigidbody2D.velocity = ThrownSpeed * _up;
                yield return Wait(ThrownSec);
                if (Lives(enemy))
                {
                    speed = enemy.rigidbody2D.velocity.magnitude;
                    Blow(enemy);
                }
            }
            yield return Wait(2f * ShownSec);
            Order("flown");
            yield return Until("guest-measured", LimitSec, () => GuestSays() != "");
            string[] there = GuestSays().Split(' ');
            if (Lives(enemy)) Blow(enemy);
            yield return Wait(ShownSec);
            bool came = speed >= LeastSpeed && there.Length == 3 && there[1] == "1" && there[2] == "1";
            if (!came && Repeats(BodyCase, before))
            {
                yield return TryBody(before + 1);
                yield break;
            }
            Tried(BodyCase, there[0] + (came ? "" : string.Format(CultureInfo.InvariantCulture, " (no try: speed {0:F1}, guest {1})", speed, string.Join(" ", there))),
                came && float.Parse(there[0], CultureInfo.InvariantCulture) <= MostInAPicture);
        }

        private void JudgeLong()
        {
            foreach (string step in Strikers.Select(who => who + NoStrike).Concat(new[] { BodyCase }))
                Sum(step, step == BodyCase ? $"longest way of the body in one picture on the guest (at most {MostInAPicture} units): " : "blows that sounded, host / guest: ",
                    _longTries.TryGetValue(step, out var tries) ? tries : new List<string>(), _longWrong.Contains(step));
        }
    }
}
#endif
