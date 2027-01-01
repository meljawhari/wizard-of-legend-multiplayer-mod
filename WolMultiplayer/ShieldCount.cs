using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The shield of the earth knight and that of a relic throw back a number of shots and break. Every screen counted those that it saw, and
    // a shot can miss the shield on one of them: the last boss's fight of playthrough-fire 2026-12-27_21-11-43, 1040.3 s, broke a wizard's shield on the
    // guests only. So the host counts and says when one breaks (ShotMet). A guest's shield still throws back and flashes, but never
    // runs out by itself. It stands until it has thrown back what the host's had: a super archer's arrow came 25 ms after the word that the shield was
    // broken, and went through to the wizard (playthrough-air 2026-12-28_10-42-22, 700.4 s). Its time and the fall of its owner end it on each screen, as before.
    [ModFeature]
    internal static class ShieldCount
    {
        private const float WaitSec = 1.5f, JoinerSec = 10f; // longer than ShotsMeet waits for a shot. The shield can still be to come: an enemy is shown later, a joiner builds up the run

        private static readonly EarlyNews<ShotMet> _news = new EarlyNews<ShotMet>(WaitSec);
        private static readonly MethodInfo Break = AccessTools.DeclaredMethod(typeof(ReflectShield), "Reset");

        private static readonly AccessTools.FieldRef<ReflectShield, bool> IsBroken = AccessTools.FieldRefAccess<ReflectShield, bool>("waitingForRefresh");
        private static readonly AccessTools.FieldRef<ReflectShield, bool> IsOver = AccessTools.FieldRefAccess<ReflectShield, bool>("markedForDestroy");
        private static readonly AccessTools.FieldRef<ReflectShield, int> BackIn = AccessTools.FieldRefAccess<ReflectShield, int>("refreshStopwatchID");

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            WorldReplay.Served += (connId, slot) => TellJoiner(slot);
            Pump.Add(652, "shields", Tick); // the news is delivered at 650
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ShieldCount), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(ReflectShield), "ReflectShieldHit"), postfix: Own(nameof(HasThrownBack)));
            h.Patch(Break, prefix: Own(nameof(Breaks)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthKnight.EarthKnightReflectShieldState), "OnExit"), prefix: Own(nameof(Stopped)));
        }

        private static void OnSessionEnd() => _news.Clear();

        private static void HasThrownBack(ReflectShield __instance)
        {
            if (IsGuest && __instance.useReflectCount) __instance.availableReflectCount++;
        }

        private static void Breaks(ReflectShield __instance, bool ___markedForDestroy)
        {
            if (!NetManager.IsHost || !NetManager.IsConnected || ___markedForDestroy || !__instance.useReflectCount || __instance.availableReflectCount > 0) return;
            if (Describe(__instance, 0f, out var news)) NetManager.SendMsg(MsgType.ShotMet, ShotMetWire.Write(news));
        }

        // A blow or death that reaches an earth knight while it raises its shield takes the shield along, with no sight of it breaking. A guest's copy
        // is in that state a few frames longer or shorter, and had raised its own by then: it stayed, or broke later with a sight that the host did
        // not have (rooms-earth-1 2026-12-28_01-13-14, 324.6 s, the knight dead 18 ms after the shield began on the host and 63 ms on the guest).
        private static void Stopped(EarthKnight.EarthKnightReflectShieldState __instance, ReflectShield ___currentRS)
        {
            if (!NetManager.IsHost || !NetManager.IsConnected || __instance.WindupCheck || ___currentRS == null) return;
            if (!Describe(___currentRS, 0f, out var news)) return;
            news.Kind = ShotMetKind.ShieldGone;
            NetManager.SendMsg(MsgType.ShotMet, ShotMetWire.Write(news));
        }

        private static bool Describe(ReflectShield shield, float backSec, out ShotMet news)
        {
            news = new ShotMet { Kind = ShotMetKind.ShieldBreaks, BackSec = Mathf.Clamp(backSec, 0f, ShotMet.LongestSec) };
            return ShotsMeet.NameOwner(shield.parentEntity, ref news);
        }

        private static void TellJoiner(int slot)
        {
            foreach (var shield in SceneLook.All<ReflectShield>())
            {
                if (!IsBroken(shield)) continue;
                float left = ChaosStopwatch.GetRemainingTime(BackIn(shield));
                if (left > 0f && Describe(shield, left, out var news)) NetManager.SendToSlot(slot, MsgType.ShotMet, ShotMetWire.Write(news));
            }
        }

        /// <summary>Guest: the host's shield broke.</summary>
        internal static void Hear(ShotMet news)
        {
            _news.Add(news, Time.time, news.BackSec > 0f ? JoinerSec : WaitSec);
            _shields.Soon();
        }

        private static readonly SharedSearch<ReflectShield> _shields = new SharedSearch<ReflectShield>(() => Object.FindObjectsOfType<ReflectShield>());

        private static void Tick()
        {
            if (!IsGuest || _news.Count == 0) return;
            _shields.Frame(Time.time);
            _news.Show(Time.time, Show, Lost);
        }

        private static void Lost(ShotMet news) => ThrottledLog.Info("shield", $"[Shield] none here to break, of {news.Wizard}, enemy {news.EnemyId}");

        private static readonly AccessTools.FieldRef<ReflectShield, ChaosQuickStopwatch> RisenFor =
            AccessTools.FieldRefAccess<ReflectShield, ChaosQuickStopwatch>("durationStopwatch");
        private static readonly AccessTools.FieldRef<EarthKnight.EarthKnightReflectShieldState, ReflectShield> Raised =
            AccessTools.FieldRefAccess<EarthKnight.EarthKnightReflectShieldState, ReflectShield>("currentRS");

        // A shield is seen and heard only from its Start, a frame after it is made.
        private static bool HasRisen(ReflectShield shield) => RisenFor(shield) != null;

        /// <summary>
        /// Guest: an earth knight's copy has made its shield and it has not started yet. A blow that ends the attack in this frame takes it away
        /// before anybody saw or heard it, and the host's was there (playthrough-lightning 2026-12-28_12-22-49, 807.7 s, both guests).
        /// </summary>
        internal static bool StillRises(IState? state) =>
            state is EarthKnight.EarthKnightReflectShieldState raising && Raised(raising) != null && !HasRisen(Raised(raising));

        private static bool Show(ShotMet news)
        {
            var owner = ShotsMeet.OwnerOf(news);
            if (owner == null || ShotsMeet.HasToThrowBack(owner)) return false;
            foreach (var shield in _shields.Look(Time.time))
            {
                if (shield == null || !ReferenceEquals(shield.parentEntity, owner) || !HasRisen(shield) || IsBroken(shield) || IsOver(shield)) continue;
                AutoTestHit();
                if (news.Kind == ShotMetKind.ShieldGone)
                {
                    Object.Destroy(shield.gameObject);
                    return true;
                }
                if (news.BackSec <= 0f)
                {
                    Break.Invoke(shield, null);
                    return true;
                }
                // Broken before this screen joined: without the effect, and back when the host's is.
                float usual = shield.refreshTime;
                shield.refreshTime = news.BackSec;
                try { PropSync.Quietly(() => Break.Invoke(shield, null)); }
                finally { shield.refreshTime = usual; }
                return true;
            }
            return false;
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private static void AutoTestHit()
        {
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.ShieldCount");
#endif
        }
    }
}
