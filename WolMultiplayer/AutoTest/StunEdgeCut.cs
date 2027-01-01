#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The last step but one of stun-edge and stun-edge-versus: a cast that the host's wizard was hit out of, and that never began on the guests.
    // The host casts and is hit in that cast. Both guests look at no press until the blow is shown there, as when the press takes
    // longer than the news of the blow: their copy is stunned already and leaves that press out. Then the host casts the same once more:
    //   UseWindBall   its very first cast is cut. The next one must charge as long on every screen (1 s; the game's first one is full at once)
    //   SwordThrow    the signature, cut after its third blade. The next one must throw each blade to the same side on every screen
    //   never-began-<arcana>   that this came about: one cast and a blow on the host, none and the stun on both guests, and before it every
    //                          screen remembered the same (for the Wind Ball: no cast yet)
    //   next-cast-<arcana>     the next cast is the same
    // The screens differ on purpose here, so the recording ends before (Unrecorded in StunEdgeProof.cs).
    //
    // Without the fix: in LateShots.cs, EndCast, leave out the line with ArcanaMemory.CutThere. Expected then: both next-cast-* fail, with a ball that
    // is full at once on the guests, and with blades to the other sides; never-began-* pass.
    internal sealed partial class StunEdgeProof
    {
        private const int CutSlot = 2;
        private const string Ball = "UseWindBall", Blades = "SwordThrow";
        private const int CutAfterBlades = 3, LeastBlades = 3, Tries = 3; // odd, and not 1: after one the guests cannot know that it was the signature
        private const float HoldSec = 1.5f, KeepSec = 5f, NextSec = 3f;
        private const float SameChargeSec = 0.3f, LeastChargeSec = 0.7f;

        private static readonly System.Reflection.FieldInfo FlushedMs = AccessTools.Field(typeof(NetManager), "_flushedMs");
        private static readonly System.Reflection.PropertyInfo NowMs = AccessTools.Property(typeof(NetManager), "NowMs");
        private static readonly AccessTools.FieldRef<Player.SwordThrowState, SwordThrowProjectile> Blade =
            AccessTools.FieldRefAccess<Player.SwordThrowState, SwordThrowProjectile>("currentST");

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("StunEdgeCut", true, 0);
        private string _cutArcana = "";
        private int _begun;                   // casts of it on this screen
        private int _madeOfHost, _cutAfter;  // host: shots of its wizard
        private bool _cuts, _cut, _sawStun;
        private float _tapSec = TapSec;
        private bool _keepsPresses;           // guests
        private float _keptSince;
        private string _memoryBefore = "", _sides = "";
        private float _castAt, _fullAfter;

        private void WatchCut()
        {
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SwordThrowState), "CreateWindBoomerang"),
                postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(BladeMade)));
            if (Test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(KeepPresses)));
        }

        private static void BladeMade(Player.SwordThrowState __instance)
        {
            if (_running == null || __instance.parent == null || __instance.parent.playerID != 0) return;
            var blade = Blade(__instance);
            _running._sides += blade == null || !blade.useArc ? "0" : blade.positiveArc ? "+" : "-";
        }

        // Guests: no press is looked at until the host's wizard is stunned here. Not only once one has come: the network's thread could add it
        // between this look and the game's own.
        private static bool KeepPresses()
        {
            var test = _running;
            if (test == null || !test._keepsPresses) return true;
            if (Wizard(0) != null && Wizard(0).fsm.currentStateName == "Hurt")
            {
                test._sawStun = true;
                test._keepsPresses = false;
                return true;
            }
            if (Time.unscaledTime - test._keptSince > KeepSec)
            {
                test._keepsPresses = false;
                return true;
            }
            Diagnostics.SyncRecorder.StepApart("presses are met late");
            foreach (var input in NetManager.RemoteInputs) // as it does first
            {
                input.PressedButtons.Clear();
                input.ReleasedButtons.Clear();
            }
            FlushedMs.SetValue(null, (int)NowMs.GetValue(null, null)); // else it would think it had stood still, and leave the press out
            return false;
        }

        // -- Host --------------------------------------------------------------------------------

        private bool AllSay(string what) => HostSays(what) && GuestSays() == what && GuestSays(Friend) == what;
        private bool AllAnswer => _hostAnswer != "" && GuestSays() != "" && GuestSays(Friend) != "";
        private string _hostAnswer = "";

        private IEnumerator PlayCut()
        {
            foreach (string id in new[] { Ball, Blades })
            {
                bool ready = false, cameAbout = false;
                string all = "";
                // The first cast of the ball comes only once.
                for (int i = 0; i < (id == Ball ? 1 : Tries) && !cameAbout; i++)
                {
                    Test.Moments.Forget();
                    yield return Give(id);
                    ready = AllSay("ready");
                    Order("cut", id);
                    yield return Within(LimitSec, () => AllSay("watching"));
                    _button = CutSlot;
                    _tapSec = TapSec;
                    _swing = _cuts = true;
                    yield return Within(LimitSec, () => _cut);
                    yield return Wait(SettleSec);
                    _swing = _cuts = false;
                    Order("cut-over", id);
                    yield return Within(LimitSec, () => AllAnswer);
                    cameAbout = ready && CameAbout(id, _hostAnswer.Split(';'), GuestSays().Split(';'), GuestSays(Friend).Split(';'));
                    all += $"{(ready ? "" : "not ready, ")}casts;stunned;remembered before: host {_hostAnswer} (cut after {_cutAfter} shots), guest {GuestSays()}, other guest {GuestSays(Friend)}. ";
                }
                Check("never-began-" + id, cameAbout, all);

                yield return Give(id);
                ready = AllSay("ready");
                Order("next", id);
                yield return Within(LimitSec, () => AllSay("watching"));
                _button = CutSlot;
                _tapSec = id == Ball ? HoldSec : TapSec;
                _swing = true;
                yield return Within(LimitSec, () => !_swing);
                yield return Wait(NextSec);
                bool pressed = !_swing;
                _swing = false;
                Order("next-over", id);
                yield return Within(LimitSec, () => AllAnswer);
                string[] says = { _hostAnswer, GuestSays(), GuestSays(Friend) };
                bool same = id == Ball ? ChargedAlike(says) : says[0].Length >= LeastBlades && !says[0].Contains("0") && says.All(s => s == says[0]);
                Check("next-cast-" + id, ready && pressed && same, (ready ? "" : "not ready; ") + (pressed ? "" : "the host did not press; ")
                    + $"{(id == Ball ? "full after (s)" : "the side of each blade")}: host {says[0]}, guest {says[1]}, other guest {says[2]}");
                _tapSec = TapSec;
            }
        }

        private IEnumerator Give(string id)
        {
            yield return Until("free", LimitSec, () => IsFree(Wizard(0)));
            Order("arm"); // a new number
            Order("give", id);
            yield return Within(LimitSec, () =>
            {
                Wizard(0).OverdriveProgress = id == Blades ? 100f : 0f;
                return AllSay("ready");
            });
        }

        private bool CameAbout(string id, string[] host, params string[][] guests) =>
            host.Length == 3 && host[0] == "1" && host[1] == "stunned" && host[2] != "" && (id == Ball ? host[2] == "0" : _cutAfter > 1 && _cutAfter % 2 == 1)
            && guests.All(g => g.Length == 3 && g[0] == "0" && g[1] == "stunned" && g[2] == host[2]);

        private static bool ChargedAlike(string[] says)
        {
            var all = new List<float>();
            foreach (string one in says)
                if (float.TryParse(one, NumberStyles.Float, CultureInfo.InvariantCulture, out float sec)) all.Add(sec);
            return all.Count == says.Length && all[0] >= LeastChargeSec && all.All(sec => Mathf.Abs(sec - all[0]) <= SameChargeSec);
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        // -- Every screen ------------------------------------------------------------------------

        private static RunArcana CutArcana(string id) => new RunArcana { Id = id, Upgraded = id == Blades, Signature = id == Blades };

        // What this screen's copy of the host's wizard remembers of that arcana.
        private static string Remembered(string id)
        {
            var all = new List<RunMemory>();
            ArcanaMemory.Collect(Wizard(0), all);
            int which = id == Ball ? 6 : 7;
            return all.Where(one => one.Which == which).Select(one => one.Value.ToString("0.##", CultureInfo.InvariantCulture)).FirstOrDefault() ?? "";
        }

        private void AnswerNow(string[] order, string what)
        {
            if (Test.IsHostRole) _hostAnswer = what;
            Answer(order, what);
        }

        // True: the order was one of this step.
        private bool ObeyCut(string[] order, bool isNew, float now)
        {
            if (order[1] != "give" && order[1] != "cut" && order[1] != "cut-over" && order[1] != "next" && order[1] != "next-over") return false;
            string id = order[2];
            var hosts = Wizard(0);
            var arcana = hosts.assignedSkills[CutSlot];
            bool casts = arcana != null && ReferenceEquals(hosts.fsm.currentState, arcana);
            foreach (int slot in Party()) KeepAlive(Wizard(slot).health, _survive, true);
            if (isNew) _hostAnswer = "";
            switch (order[1])
            {
                case "give":
                    if (isNew && Test.IsHostRole && !PlayerConfigSync.Is(arcana, CutArcana(id))) Equip(CutArcana(id));
                    _cutArcana = id;
                    if (!IsFree(hosts) || !PlayerConfigSync.Is(hosts.assignedSkills[CutSlot], CutArcana(id)) || hosts.overdriveReady != (id == Blades)) break;
                    hosts.cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "cut":
                    if (isNew)
                    {
                        _begun = 0;
                        _cut = _sawStun = false;
                        _memoryBefore = Remembered(id);
                        _madeOfHost = LateShots.Made[0];
                        _keptSince = now;
                        _keepsPresses = !Test.IsHostRole;
                    }
                    if (Test.IsHostRole && _cuts && !_cut && casts && (id == Ball || LateShots.Made[0] - _madeOfHost >= CutAfterBlades))
                    {
                        _cutAfter = LateShots.Made[0] - _madeOfHost;
                        Strike(0);
                        _cut = true;
                        _sawStun = hosts.fsm.currentStateName == "Hurt";
                    }
                    Answer(order, "watching");
                    break;
                case "cut-over":
                    _keepsPresses = false;
                    AnswerNow(order, $"{_begun};{(_sawStun ? "stunned" : "no stun")};{_memoryBefore}");
                    break;
                case "next":
                    if (isNew)
                    {
                        _sides = "";
                        _castAt = 0f;
                        _fullAfter = -1f;
                    }
                    if (casts && _castAt == 0f) _castAt = now;
                    if (casts && _fullAfter < 0f && arcana is Player.ProjectileChargeAttackState ball && ball.fullyCharged) _fullAfter = now - _castAt;
                    Answer(order, "watching");
                    break;
                case "next-over":
                    AnswerNow(order, id == Blades ? (_sides == "" ? "none" : _sides)
                        : _castAt == 0f ? "no cast" : _fullAfter < 0f ? "never full" : _fullAfter.ToString("F2", CultureInfo.InvariantCulture));
                    break;
            }
            return true;
        }

        private static void Equip(RunArcana wanted)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++) arcana[i].Signature = false; // there is one signature only
            Wardrobe.Put(arcana, CutSlot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }
    }
}
#endif
