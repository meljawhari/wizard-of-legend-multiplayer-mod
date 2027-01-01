using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The two anchors of a thunder archer send lightning at each other, the first three times, the other with it the last two, each for nearly half a second and long after the attack
    // that threw them is over. Before each time they ask whether the archer lives. A lightning that has begun goes on when it dies. A guest's anchors are a tenth of a second behind: an archer that died right after the host's
    // lightning had begun was dead here before it was due, so the guest saw none, and the host's went on for 0.45 s and could hurt (throws-land 2026-12-30_16-20-46, 80.1 s).
    // So the news of the death says how often they had (EnemyDeath.Pieces, which an archer needs for nothing else), and a guest's anchors make up for what they lack, in their own time.
    // The archer's health is gone here one message earlier than the news of its death comes: anchors that asked in between, 21 ms before it, were turned away for good (throws-land 2026-12-30_18-03-12, 27.9 s).
    // Those send it as the news comes. An anchor that is turned away stops its clock, and one whose clock has stopped takes itself away in the next step of the physics (ThunderAnchor.FixedUpdate),
    // so it was gone when the news came (last-shots-1 2026-12-30_19-10-09): until then it stands still. Not told: the anchors of a wizard that dies.
    // But a wizard can get up again as its anchor lands. A guest's own anchor lies a few frames before the host's: its wizard was still dead then, by 23 ms, so it stayed silent for good, and struck
    // five times for everybody else (moments-1 2026-12-30_20-57-11, 55.6 s). So that one asks again when the news is here (MayAsk).
    [ModFeature]
    internal static class AnchorBeats
    {
        private sealed class Anchor
        {
            public ThunderAnchor It = null!;
            public Health Of = null!;
            public int Beats;
            public int Late; // 1: it leaves the first time out
            public float TurnedAwayAt;
            public bool TurnedAway; // guest: it asked, and its archer had no health left; nothing said yet that the host's had begun
        }

        private struct Told
        {
            public Health Of;
            public int Beats;
        }

        private const float WaitSec = 0.3f; // for the news of a death whose blow was here first

        private static readonly List<Anchor> _anchors = new List<Anchor>();
        private static readonly List<Told> _told = new List<Told>(); // guest: of archers that have died

        private static readonly AccessTools.FieldRef<ThunderAnchor, bool> BeginsLater = AccessTools.FieldRefAccess<ThunderAnchor, bool>("startDelayed");

        private static readonly MethodInfo Shoot = AccessTools.DeclaredMethod(typeof(ThunderAnchor), "ShootLightningStream");

        private struct Asking
        {
            public ThunderAnchor It;
            public Health Of;
            public float Since;
        }

        private static readonly List<Asking> _asking = new List<Asking>(); // guest: of wizards that are dead here
        private static bool _asksAgain;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(653, "anchors that wait", LetGo); // after the deaths (620)

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(AnchorBeats), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderArcher.ThunderArcherThunderAnchorState), "CreateThunderAnchor"), postfix: Own(nameof(Thrown)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderAnchor), "FixedUpdate"), prefix: Own(nameof(MayStep)));
            h.Patch(Shoot, prefix: Own(nameof(MayAsk)), transpiler: Own(nameof(AsksForLife)));
        }

        private static void OnSessionEnd()
        {
            _anchors.Clear();
            _told.Clear();
            _asking.Clear();
            _asksAgain = false;
        }

        // An anchor that is gone counts on until its archer is gone or throws again: it can be over on the host while a guest's still has one to come.
        private static void ForgetGone()
        {
            _anchors.RemoveAll(one => one.Of == null);
            _told.RemoveAll(one => one.Of == null);
        }

        private static void Thrown(ThunderAnchor __result, ThunderArcher ___parent)
        {
            if (!NetManager.IsConnected || __result == null || ___parent == null || ___parent.health == null) return;
            var thrower = ___parent.health;
            _anchors.RemoveAll(one => one.Of == null || ReferenceEquals(one.Of, thrower) && (one.It == null || one.Beats > 0)); // those of its throw before
            _anchors.Add(new Anchor { It = __result, Of = thrower });
        }

        private static IEnumerable<CodeInstruction> AsksForLife(IEnumerable<CodeInstruction> code)
        {
            var health = AccessTools.PropertyGetter(typeof(Health), nameof(Health.CurrentHealthValue));
            int found = 0;
            foreach (var one in code)
            {
                if (!Equals(one.operand, health))
                {
                    yield return one;
                    continue;
                }
                found++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(AnchorBeats), nameof(LifeFor)));
            }
            if (found != 1) throw new System.InvalidOperationException($"an anchor asks {found} times whether its thrower lives, not once");
        }

        // Guest: one that was turned away does nothing until the news of the death is here. An archer whose object is gone has none to come.
        private static bool MayStep(ThunderAnchor __instance)
        {
            return !NetManager.IsConnected || !_anchors.Exists(a => a.TurnedAway && ReferenceEquals(a.It, __instance));
        }

        // Guest: turned away, the anchor of a wizard would stop its clock. So it does not ask yet.
        private static bool MayAsk(ThunderAnchor __instance, Health ___parentHealth)
        {
            if (_asksAgain || !NetManager.IsConnected || NetManager.IsHost || ___parentHealth == null || ___parentHealth.CurrentHealthValue > 0 || !(___parentHealth.entityScript is Player)) return true;
            if (!_asking.Exists(one => ReferenceEquals(one.It, __instance))) _asking.Add(new Asking { It = __instance, Of = ___parentHealth, Since = Time.unscaledTime });
            return false;
        }

        private static void AskAgain()
        {
            if (!NetManager.IsConnected) return; // MayAsk lets them ask by themselves then
            for (int i = _asking.Count - 1; i >= 0; i--)
            {
                var one = _asking[i];
                bool gone = one.It == null || one.Of == null;
                bool up = !gone && one.Of!.CurrentHealthValue > 0;
                if (!gone && !up && OwnActionPrediction.Played.Waited(one.Since, Time.unscaledTime) < WaitSec) continue;
                _asking.RemoveAt(i);
                if (gone) continue;
                if (up) ThrottledLog.Info("anchor-rises", "[Shots] an anchor strikes after all: its wizard got up as it landed");
                _asksAgain = true;
                try { Shoot.Invoke(one.It, null); }
                finally { _asksAgain = false; }
            }
        }

        // Not in the step of the physics: after a frame in which the game stood still, that comes before the news which came meanwhile.
        private static void LetGo()
        {
            AskAgain();
            foreach (var one in _anchors)
                if (one.TurnedAway && (one.Of == null || OwnActionPrediction.Played.Waited(one.TurnedAwayAt, Time.unscaledTime) >= WaitSec)) one.TurnedAway = false;
        }

        private static int LifeFor(Health thrower, ThunderAnchor anchor)
        {
            int left = thrower.CurrentHealthValue;
            if (!NetManager.IsConnected || !(_anchors.Find(a => ReferenceEquals(a.It, anchor)) is Anchor one)) return left;
            one.Late = BeginsLater(anchor) ? 1 : 0;
            if (left <= 0)
            {
                if (NetManager.IsHost || !_told.Exists(t => ReferenceEquals(t.Of, thrower) && one.Beats + one.Late < t.Beats))
                {
                    one.TurnedAway = !NetManager.IsHost && !_told.Exists(t => ReferenceEquals(t.Of, thrower));
                    one.TurnedAwayAt = Time.unscaledTime;
                    return left;
                }
                ThrottledLog.Info("anchor-beat", "[EnemySync] an anchor sends the lightning that the host's had begun before its archer died");
                left = 1;
            }
            one.TurnedAway = false;
            one.Beats++;
            return left;
        }

        /// <summary>Host: how often the anchors that this archer threw last had begun their lightning.</summary>
        internal static byte Made(Health thrower)
        {
            int most = 0;
            foreach (var one in _anchors)
                if (ReferenceEquals(one.Of, thrower)) most = Mathf.Max(most, one.Beats == 0 ? 0 : one.Beats + one.Late);
            return WireFit.Byte("beats of an anchor", most);
        }

        /// <summary>Guest: the news of its death, which can come more than once.</summary>
        internal static void Heard(Health thrower, int beats)
        {
            if (thrower == null || _told.Exists(t => ReferenceEquals(t.Of, thrower))) return;
            _told.RemoveAll(t => t.Of == null);
            _told.Add(new Told { Of = thrower, Beats = beats });
            foreach (var one in _anchors.ToArray())
                if (one.TurnedAway && one.It != null && ReferenceEquals(one.Of, thrower)) Shoot.Invoke(one.It, null); // it asks again, and LifeFor knows the word now
        }
    }
}
