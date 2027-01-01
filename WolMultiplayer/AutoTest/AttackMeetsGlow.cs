#if DEBUG
using System.Collections;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // attack-meets: whether the last boss glows on as he falls between his second form and his third.
    //   FinalBoss-glow-stays       he stands for 0.1 s before the killing blow, and the guest's copy takes that stance late, so that it stands for less than the 0.08 s in which the glow fades in.
    //                              He glows on both screens while he gets up. Without the fix (LastBossPuppet.Falls: return at once) the copy lies there dark
    //   FinalBoss-glow-goes-out    he stands for about 0.04 s, and the copy hears of his fall late and stands for longer than 0.08 s. He is dark on both screens. Without the fix the copy glows,
    //                              and here the host does too, as he gets up in the frame after his fall and the game forgets to put it out
    // Each try needs his second form, so the room is loaded anew.
    internal sealed partial class AttackMeetsProof
    {
        private const string GlowStays = "FinalBoss-glow-stays", GlowGoesOut = "FinalBoss-glow-goes-out", GlowArm = "glow-arm", GlowSay = "glow-say";
        private const float StandsLong = 0.095f, StandsShort = 0.03f, GlowHeldSec = 0.065f, StanceHeldSec = 0.4f, GlowSeenAfter = 0.4f, TooLateBy = 0.03f, OneMoreMessage = 0.06f, FadesInSec = BossForms.GlowFadesInMs / 1000f;

        // On each screen, in every frame.
        private sealed class GlowWatch
        {
            private string _state = "";
            private float _stoodAt = -1f, _fellAt = -1f;
            internal float Stood = -1f;
            internal bool Before;
            internal string Look = "-";

            internal bool Stands => _stoodAt >= 0f && _fellAt < 0f;
            internal float StandsFor => Time.time - _stoodAt;

            internal void See(FinalBoss boss)
            {
                string now = boss.fsm.currentStateName;
                if (now != _state)
                {
                    if (now == BossForms.Stance)
                    {
                        _stoodAt = Time.time;
                        _fellAt = -1f;
                    }
                    else if (_state == BossForms.Stance && (now == BossForms.Fall || now == BossForms.Entrance))
                    {
                        _fellAt = Time.time;
                        Stood = _fellAt - _stoodAt;
                    }
                    else if (_fellAt < 0f) _stoodAt = -1f;
                    _state = now;
                }
                if (_state != BossForms.Stance && _fellAt < 0f) Before = IsLit(boss);
                // Before he draws himself up, which has a glow of its own after some 1.6 s.
                if (_fellAt >= 0f && Look == "-" && Time.time - _fellAt >= GlowSeenAfter) Look = IsLit(boss) ? "glows" : "dark";
            }

            private static bool IsLit(FinalBoss boss) => boss.spriteRenderer.material.GetColor("_OutlineColor").a > 0f;

            internal string Says() => Stood.ToString("F3", CultureInfo.InvariantCulture) + " " + Look;
        }

        private GlowWatch? _glowWatch;

        // Guest. True: the order is one of these.
        private bool ObeyGlow(string[] order, bool isNew)
        {
            if (order[1] != GlowArm && order[1] != GlowSay) return false;
            if (order[1] == GlowSay)
            {
                if (isNew)
                {
                    EnemyStateSync.HoldsStates = false;
                    EnemyStateSync.HoldsOnly = null;
                    EnemyStateSync.HoldsFor = EnemyStateSync.UsualHold;
                }
                Answer(order, _glowWatch == null ? "- -" : _glowWatch.Says());
                return true;
            }
            if (!(FightingBoss() is FinalBoss his)) return true;
            bool stays = order[2] == GlowStays;
            if (isNew)
            {
                _glowWatch = new GlowWatch();
                _partOf = null;
                MakeThirdForm(his); // as the host's room says at the start of a real run
                EnemyStateSync.HoldsFor = stays ? StanceHeldSec : GlowHeldSec; // for the first: until the news of his fall has waited as long as it may (LongestWait), so that he falls at once. With 0.26 s he stood for 116 to 150 ms in most tries
                EnemyStateSync.HoldsOnly = stays ? BossForms.Stance : null;
                EnemyStateSync.HoldsStates = stays;
                Diagnostics.SyncRecorder.StepApart("the copy of the last boss stands shorter or longer than the host's");
            }
            _glowWatch!.See(his);
            if (!stays) EnemyStateSync.HoldsStates = _glowWatch.Stands;
            Answer(order, Ready);
            return true;
        }

        private static void MakeThirdForm(FinalBoss his)
        {
            his.superModeAvailable = true;
            AccessTools.Field(typeof(FinalBossRoomEventHandler), "superModeAvailable").SetValue(SceneThings.One<BossRoomEventHandler>(), true);
        }

        private IEnumerator TryGlow(string name)
        {
            yield return UntilMet(name, attempt => TryGlowOnce(name, attempt));
        }

        private IEnumerator TryGlowOnce(string name, Attempt attempt)
        {
            bool stays = name == GlowStays;
            if (EverybodyIn(LastRoom)) yield return Load("AirBossLevel");
            yield return MeetBoss(name, LastRoom);
            if (!(_boss is FinalBoss his)) yield break;
            MakeThirdForm(his);
            yield return Until(RestSec, () => AtRest(his));
            his.fsm.ChangeState(DeadState, false);
            bool second = false, ready = false, killed = false;
            yield return Until(RestSec, () => second = !his.chaosMode && his.fsm.currentState is FinalBoss.FinalBossReadyState);
            Order(GlowArm, name);
            yield return Until(LimitSec, () => ready = GuestSays() == Ready);
            // His armor is off after an attack, and the glow with it. Then he takes his stance again.
            var watch = new GlowWatch();
            yield return Until(RestSec, () =>
            {
                watch.See(his);
                if (!second || !ready) return true;
                if (!watch.Stands || watch.Before || watch.StandsFor < (stays ? StandsLong : StandsShort)) return false;
                if (watch.StandsFor > (stays ? StandsLong + OneMoreMessage : StandsShort + TooLateBy)) return false; // the next time
                if (!(EnemyStateSync.IdOf(his.fsm) is EnemyNetId its) || !its.Span.IsTold) return false;
                // He lies there for one frame, and a message has to tell of him then: it goes out at the end of this frame (Plugin.LateUpdate). If the next one only says that he gets up, the copy makes its stance as long as his was, and both glow without the fix too.
                if (stays && !EnemyTrack.IsDue(EnemyStateSync.SinceSend, Time.unscaledDeltaTime)) return false;
                his.fsm.ChangeState(DeadState, false);
                watch.See(his);
                return killed = true;
            });
            yield return Until(FallSec, () =>
            {
                watch.See(his);
                return !killed || watch.Look != "-";
            });
            yield return Wait(ShownSec);
            Order(GlowSay);
            yield return Until(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            if (!killed || said.Length < 2 || said[1] == "-")
            {
                attempt.Miss(!second ? "his second form never came" : !ready ? "the guest was not ready" : !killed ? "he never stood without a glow before" : "the guest did not see him fall out of that stance");
                yield break;
            }
            float there = float.Parse(said[0], CultureInfo.InvariantCulture);
            string numbers = string.Format(CultureInfo.InvariantCulture, "he stood {0:F0} ms on the host and {1:F0} ms on the guest, the glow takes {2}; as he got up: {3} on the host, {4} on the guest",
                watch.Stood * 1000f, there * 1000f, BossForms.GlowFadesInMs, watch.Look, said[1]);
            if (watch.Stood >= FadesInSec != stays || there >= FadesInSec == stays)
            {
                attempt.Miss("the two did not stand for different times: " + numbers);
                yield break;
            }
            Tell(name, watch.Look == (stays ? "glows" : "dark") && said[1] == watch.Look && _fault == "", $"{numbers} {_fault}");
        }
    }
}
#endif
