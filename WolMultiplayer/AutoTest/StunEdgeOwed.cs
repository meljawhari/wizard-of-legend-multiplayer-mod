#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // One of the last steps of stun-edge and stun-edge-versus: the first guest dashes with Thunder Dash, and the host hits its wizard in the first picture of that dash. The other
    // guest's screen was told that the press did nothing, as when the stun on its player's own screen ends a moment after the host's, and it hears of the blow before any news
    // of the cast. So its copy has the press and has not cast.
    //   owed-dash              the dash is begun there all the same, and its lightning strikes a quarter of a second later, as on the host, in each of three
    //   owed-dash-came-about   the press was left out there each time, and the host's wizard was hit out of the dash. Else nothing was tested
    // The recording has ended before (StunEdgeProof.cs, Unrecorded). Seen in moments-random-fight 2026-12-30_09-12-03, 61.5 s: no dash and no lightning on that guest's screen.
    // Without the fix: in Network/CastFirst.cs, IsOwed, return false. Expected then: owed-dash fails with no dash and no lightning, owed-dash-came-about passes.
    internal sealed partial class StunEdgeProof
    {
        private const string OwedGive = "owed-give", OwedCut = "owed-cut", OwedOver = "owed-over";
        private const int OwedLaps = 3;
        private static readonly RunArcana Thunder = new RunArcana { Id = "ThunderDash" };

        private static bool _leavesOut;       // the friend's screen: the press of that dash, and the news of the cast
        private static int _leftOut, _lightning;
        private bool _watchesOwed;
        private Player? _owedWatched;
        private int _owedDashes;
        private bool _owedStruck;

        private IEnumerator PlayOwed()
        {
            var wizard = Wizard(Guest);
            var told = new List<string>();
            int good = 0, cameAbout = 0;
            for (int i = 0; i < OwedLaps; i++)
            {
                yield return Within(LimitSec, () => IsFree(wizard));
                Order("arm"); // a new number
                Order(OwedGive);
                yield return Within(LimitSec, () => AllSay("ready"));
                bool ready = AllSay("ready");
                Order(OwedCut);
                yield return Within(LimitSec, () => _owedStruck);
                yield return Wait(2f * SettleSec);
                Order(OwedOver);
                yield return Within(LimitSec, () => AllAnswer);
                string host = _hostAnswer, friend = GuestSays(Friend); // dashes, lightning, presses left out
                told.Add($"{(ready ? "" : "not ready; ")}host {host}, other guest {friend}");
                string[] there = friend.Split(' ');
                if (!ready || !_owedStruck || !host.StartsWith("1 1 ") || there.Length != 3 || there[2] == "0") continue;
                cameAbout++;
                if (there[0] == "1" && there[1] == "1") good++;
            }
            string all = "dashes, bolts of lightning and presses left out: " + string.Join("; ", told.ToArray());
            Check("owed-dash-came-about", cameAbout == OwedLaps, all);
            Check("owed-dash", good == OwedLaps, all);
        }

        // True: the order was one of this step.
        private bool ObeyOwed(string[] order, bool isNew)
        {
            if (order[1] != OwedGive && order[1] != OwedCut && order[1] != OwedOver) return false;
            var wizard = Wizard(Guest);
            bool mine = InputCapture.LocalSlot == Guest;
            if (isNew) _hostAnswer = "";
            switch (order[1])
            {
                case OwedGive:
                    if (isNew) WatchOwed(wizard);
                    if (isNew && mine)
                    {
                        var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                        Wardrobe.Put(arcana, Dash, Thunder);
                        PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
                        PlayerConfigSync.Hurry();
                    }
                    if (!IsFree(wizard) || !PlayerConfigSync.Is(wizard.assignedSkills[Dash], Thunder)) break;
                    wizard.cooldownManager.ResetCooldowns();
                    AnswerNow(order, "ready");
                    break;
                case OwedCut:
                    if (isNew)
                    {
                        _owedDashes = _lightning = _leftOut = 0;
                        _owedStruck = false;
                        _leavesOut = InputCapture.LocalSlot == Friend;
                        _button = Dash;
                        _tapSec = TapSec;
                        _swingStunned = false;
                        _swing = mine;
                    }
                    if (wizard.fsm.currentStateName == "Hurt") _leavesOut = false;
                    if (!Test.IsHostRole || _owedStruck || !ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Dash])) break;
                    _owedStruck = true;
                    Strike();
                    break;
                case OwedOver:
                    if (!isNew) break;
                    _leavesOut = false;
                    AnswerNow(order, $"{_owedDashes} {_lightning} {_leftOut}");
                    break;
            }
            return true;
        }

        private void WatchOwed(Player wizard)
        {
            if (_owedWatched != wizard)
            {
                _owedWatched = wizard;
                wizard.skillEnterEventHandlers += skill =>
                {
                    if (ReferenceEquals(skill, wizard.assignedSkills[Dash])) _owedDashes++;
                };
            }
            if (_watchesOwed) return;
            _watchesOwed = true;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningStrike), nameof(LightningStrike.Start)), postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(CountLightning)));
            if (InputCapture.LocalSlot != Friend) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerStateSync), nameof(PlayerStateSync.DoesNothing)), postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(LeaveOut)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerStateSync), "CastWithHost"), prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(NoNewsYet)));
        }

        private static void CountLightning() => _lightning++;

        private static void LeaveOut(int slot, ref bool __result)
        {
            // Asked at every turn of this wizard's inputs. Only one with the press of the dash is meant.
            if (!_leavesOut || slot != Guest || ((PressQueue[])Queues.GetValue(null))[Guest].NextCast != Dash) return;
            Diagnostics.SyncRecorder.StepApart("a press is left out");
            __result = true;
            _leftOut++;
        }

        private static bool NoNewsYet(Player wizard) => !_leavesOut || wizard.playerID != Guest;
    }
}
#endif
