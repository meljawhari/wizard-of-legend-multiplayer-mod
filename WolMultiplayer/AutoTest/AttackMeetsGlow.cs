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
    // Both screens watch from before he takes his stance. Until 1207 they began in the middle of it, once the guest had answered: the test read 33 ms where the boss had stood for 82, which is over the
    // limit, and called it a fault that he glowed (attack-meets-4 2027-01-01_14-03-30). Now the host's own time of the state decides when the blow falls, the number that the mod goes by has to agree with what
    // the test saw, and a try in which either screen is near the limit is none: the picture alone could make it the one or the other. Each is named with its numbers, and after Attempt.Most of them the step fails.
    internal sealed partial class AttackMeetsProof
    {
        private const string GlowStays = "FinalBoss-glow-stays", GlowGoesOut = "FinalBoss-glow-goes-out", GlowArm = "glow-arm", GlowSay = "glow-say";
        private const float StandsLong = 0.095f, StandsShort = 0.03f, GlowHeldSec = 0.1f, StanceHeldSec = 0.4f, GlowSeenAfter = 0.4f, TooLateBy = 0.03f, OneMoreMessage = 0.06f, NearTheLimit = 0.01f, ToldApart = 0.025f, FadesInSec = BossForms.GlowFadesInMs / 1000f;

        // On each screen, in every frame.
        private sealed class GlowWatch
        {
            private string _state = "";
            private float _stoodAt = -1f, _fellAt = -1f;
            internal float Stood = -1f;
            internal int TooLong; // how many of his stances were passed over on the host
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
                        Stood = -1f;
                        Look = "-";
                        if (_state == BossForms.Entrance) Before = false; // what he drew himself up with is over by then: in all runs the mod found no glow there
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
        private string[]? _glowOrder; // the one that _glowWatch belongs to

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
            if (!ReferenceEquals(order, _glowOrder)) // not isNew: he may have been missing in that picture
            {
                _glowOrder = order;
                _glowWatch = new GlowWatch();
                _partOf = null;
                MakeThirdForm(his); // as the host's room says at the start of a real run
                EnemyStateSync.HoldsFor = stays ? StanceHeldSec : GlowHeldSec; // for the first: until the news of his fall has waited as long as it may (LongestWait), so that he falls at once. With 0.065 s he stood for 67 to 83 ms there in 8 of 10 tries at 60 pictures a second, too near the limit (2027-01-01_15-48)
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
            bool second = false, ready = false, killed = false, passed = false;
            int told = -1;
            // While he lies there and gets up, so that both screens see his stance from its first picture on.
            Order(GlowArm, name);
            var watch = new GlowWatch();
            yield return Until(LimitSec, () =>
            {
                watch.See(his);
                return ready = GuestSays() == Ready;
            });
            // His armor is off after an attack, and the glow with it. Then he takes his stance again.
            yield return Until(RestSec, () =>
            {
                watch.See(his);
                if (!ready) return true;
                second |= !his.chaosMode && his.fsm.currentState is FinalBoss.FinalBossReadyState;
                if (!watch.Stands) passed = false;
                if (!second || !watch.Stands || watch.Before || !(EnemyStateSync.IdOf(his.fsm) is EnemyNetId its)) return false;
                float stands = Time.time - its.StateSince; // what the message will say, if he falls now
                if (stands < (stays ? StandsLong : StandsShort)) return false;
                if (stands > (stays ? StandsLong + OneMoreMessage : StandsShort + TooLateBy)) // the next time
                {
                    if (!passed) watch.TooLong++;
                    passed = true;
                    return false;
                }
                if (!its.Span.IsTold) return false;
                // He lies there for one frame, and a message has to tell of him then: it goes out at the end of this frame (Plugin.LateUpdate). If the next one only says that he gets up, the copy makes its stance as long as his was, and both glow without the fix too.
                if (stays && !EnemyTrack.IsDue(EnemyStateSync.SinceSend, Time.unscaledDeltaTime)) return false;
                his.fsm.ChangeState(DeadState, false);
                told = EnemyStateSync.InMs(its.Span.Before);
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
                attempt.Miss(!ready ? "the guest was not ready" : !second ? "his second form never came" : !killed ? $"he never stood without a glow before, or never fell in time ({watch.TooLong} of his stances were passed over)" : "the guest did not see him fall out of that stance");
                yield break;
            }
            float there = float.Parse(said[0], CultureInfo.InvariantCulture);
            string numbers = string.Format(CultureInfo.InvariantCulture, "he stood {0:F0} ms on the host (told: {5}) and {1:F0} ms on the guest, the glow takes {2}; as he got up: {3} on the host, {4} on the guest; try {6} of {7}, {8} stances passed over",
                watch.Stood * 1000f, there * 1000f, BossForms.GlowFadesInMs, watch.Look, said[1], told, attempt.Number, attempt.Of, watch.TooLong);
            // A long picture can do that once. A mod that counts wrongly does it each time, and the last try is judged.
            bool toldRight = Mathf.Abs(told / 1000f - watch.Stood) <= ToldApart;
            if (!toldRight && attempt.Again("the time that was told is not the one that he stood for: " + numbers)) yield break;
            if (toldRight && (Mathf.Abs(told / 1000f - FadesInSec) < NearTheLimit || Mathf.Abs(there - FadesInSec) < NearTheLimit))
            {
                attempt.Miss("one of the two stood for nearly as long as the glow takes: " + numbers);
                yield break;
            }
            if (toldRight && (told >= BossForms.GlowFadesInMs != stays || there >= FadesInSec == stays))
            {
                attempt.Miss("the two did not stand for different times: " + numbers);
                yield break;
            }
            Tell(name, watch.Look == (stays ? "glows" : "dark") && said[1] == watch.Look && toldRight && _fault == "", $"{numbers}{(toldRight ? "" : "; the time that was told is wrong")} {_fault}");
        }
    }
}
#endif
