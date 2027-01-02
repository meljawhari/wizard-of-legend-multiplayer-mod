using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Ice Dash leaves a likeness of ice behind for 1.5 s, the bait of the shark and a frost rogue make one too. A blow breaks it, and then it
    // strikes back and freezes whoever broke it; one that nobody broke bursts at the end of its time. Every screen decided by its own copy
    // whether a blow had met it. In spells-water of 2026-12-27 (52.4 s) a knight broke the host's a third of a second after the dash. The guest's
    // knight missed it by a tenth of a unit: there the knight froze beside a whole likeness, which stood for a second more and burst.
    // Now only the host's can be broken. It says so, and the guest's breaks then, with the same blow back. How the blow looked and sounded comes with it (ThingHits); the game shows no number over one.
    // One that broke shortly before its time was up burst as well on the one screen and not on the other (clear-view-versus-who 2027-01-01_23-23-08, 23.2 s): the host decides that too (LastBurst).
    // The bait of the shark never breaks: it has 9999 health and goes when its time is up. The host tells of blows at it too (DecoyFell.Stands), or a guest would hear no critical one
    // (spells-water at 120 pictures a second, 2026-12-31_16-25-51, 202.1 s): those are left to the host's word (HitEffects.MayBeHeard).
    [ModFeature]
    internal static class IceDecoys
    {
        private const string DeadState = "Dead";
        private const string Gone = "DestroySelf"; // the mark at the end of its picture with which the game takes it away

        private static readonly List<IceDecoy> _here = new List<IceDecoy>();
        internal static List<IceDecoy> Here => _here; // some may be gone
        private static readonly EarlyNews<DecoyFell> _news = new EarlyNews<DecoyFell>(); // it can break before the guest's stands there
        private static BoolVarStatMod _survive = null!;
        private static readonly AccessTools.FieldRef<IceDecoy, int> ClockOf = AccessTools.FieldRefAccess<IceDecoy, int>("durationStopwatchID");
        private static readonly AccessTools.FieldRef<IceDecoy, bool> HasBurst = AccessTools.FieldRefAccess<IceDecoy, bool>("fadeQueued");

#if DEBUG
        /// <summary>For the test: how many broke on this screen, and where the last one struck back from.</summary>
        internal static int Broken;
        internal static Vector2 StruckFrom;
        internal static float Left(IceDecoy decoy) => ChaosStopwatch.GetRemainingTime(ClockOf(decoy));
        internal static void RunsLonger(IceDecoy decoy, float sec) => ChaosStopwatch.ReduceTimeRemaining(ClockOf(decoy), -sec);
        internal static IEnumerable<IceDecoy> Standing => _here.FindAll(d => d != null && d.fsm.currentStateName != DeadState);
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.DecoyFell, (from, data) =>
            {
                var news = DecoyFellWire.Read(data);
                news.Blows.HeardAt = Time.unscaledTime;
                _news.Add(news, Time.time);
            });
            Pump.Add(651, "ice decoys", Tick);
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_here, decoy => decoy == null);
            _survive = new BoolVarStatMod("WolMpHostBreaksDecoys", true, 0);
            h.Patch(AccessTools.DeclaredMethod(typeof(IceDecoy), "Start"), postfix: new HarmonyMethod(typeof(IceDecoys), nameof(Appeared)));
            h.Patch(AccessTools.DeclaredMethod(typeof(IceDecoy.DeadState), "OnEnter"), postfix: new HarmonyMethod(typeof(IceDecoys), nameof(Broke)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _here.Clear();
            _news.Clear();
        }

        private static void Appeared(IceDecoy __instance)
        {
            for (int i = _here.Count - 1; i >= 0; i--)
                if (_here[i] == null) _here.RemoveAt(i);
            _here.Add(__instance);
            if (NetManager.SessionActive) ThingHits.Watch(__instance.health);
            if (IsGuest) __instance.health.deathProof.AddMod(_survive); // a blow shows all that it shows, but does not break it
        }

        private static byte OwnerOf(IceDecoy decoy)
        {
            string? category = decoy.attack != null && decoy.attack.atkInfo != null ? decoy.attack.atkInfo.skillCategory : null;
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && category != null && wizard.skillCategory == category) return (byte)wizard.playerID;
            return DecoyFell.Nobody;
        }

        private static void Broke(IceDecoy ___parent)
        {
#if DEBUG
            Broken++;
            if (___parent.attack != null) StruckFrom = ___parent.attack.transform.position; // also on a guest, which the test asks
#endif
            if (!NetManager.IsHost || !NetManager.SessionActive) return;
            Vector2 at = ___parent.transform.position;
            var news = new DecoyFell { Owner = OwnerOf(___parent), X = at.x, Y = at.y, Number = AttackDice.SeedOf(___parent) };
            float? bursts = LastBurst.In(HasBurst(___parent), ChaosStopwatch.GetRemainingTime(ClockOf(___parent)), PictureOf(___parent));
            news.Bursts = bursts != null;
            news.BurstsIn = bursts ?? 0f;
            KeepTo(___parent, bursts);
            if (bursts != null) ThrottledLog.Info("ice-decoy-burst", $"[Decoy] one of P{news.Owner} broke at the end of its time and bursts too, in {news.BurstsIn:F2} s", burst: 5);
            if (___parent.health.lastAttack is AttackInfo blow)
            {
                news.Struck = true;
                news.FromX = blow.attackerPosition.x;
                news.FromY = blow.attackerPosition.y;
            }
            if (ThingHits.Of(___parent.health) is ThingHits.One hits) news.Blows = hits.Take(); // it has one health, so the blow with a number is the one that broke it
            NetManager.SendMsg(MsgType.DecoyFell, DecoyFellWire.Write(news));
        }

        // How long one that breaks now is still there. Its animator begins the picture only after this, so it is asked by its clip.
        private static float PictureOf(IceDecoy decoy)
        {
            if (decoy.anim == null || decoy.anim.runtimeAnimatorController == null || decoy.anim.speed <= 0f) return 0f;
            foreach (var clip in decoy.anim.runtimeAnimatorController.animationClips)
            {
                if (clip.name != DeadState) continue;
                foreach (var mark in clip.events)
                    if (mark.functionName == Gone) return mark.time / decoy.anim.speed;
                return clip.length / decoy.anim.speed;
            }
            return 0f;
        }

        // A broken one bursts after so long, or not at all.
        private static void KeepTo(IceDecoy decoy, float? bursts)
        {
            if (HasBurst(decoy)) return;
            if (bursts is float sec) ChaosStopwatch.ReduceTimeRemaining(ClockOf(decoy), ChaosStopwatch.GetRemainingTime(ClockOf(decoy)) - sec);
            else HasBurst(decoy) = true; // the game asks this before it lets one burst
        }

        private static readonly Func<DecoyFell, bool> Follows = Follow;
        private static readonly Action<DecoyFell> IsLost = news =>
            ThrottledLog.Info("ice-decoy", $"[Decoy] one of P{news.Owner} broke on the host and is not here at ({news.X:F1}, {news.Y:F1})", burst: 5);

        // Host: blows that broke nothing. One that breaks it takes its own along (Broke).
        private static void TellOfBlows()
        {
            foreach (var decoy in _here)
            {
                if (decoy == null || decoy.fsm == null || decoy.fsm.currentStateName == DeadState || decoy.health.CurrentHealthValue <= 0) continue;
                if (!(ThingHits.Of(decoy.health) is ThingHits.One hits) || !hits.Struck) continue;
                Vector2 at = decoy.transform.position;
                NetManager.SendMsg(MsgType.DecoyFell, DecoyFellWire.Write(new DecoyFell { Owner = OwnerOf(decoy), X = at.x, Y = at.y, Number = AttackDice.SeedOf(decoy), Stands = true, Blows = hits.Take() }));
            }
        }

        private static void Tick()
        {
            if (_here.Count > 0 && NetManager.IsHost && NetManager.SessionActive) TellOfBlows();
            if (_news.Count > 0) _news.Show(Time.time, Follows, IsLost);
        }

        // False: not yet.
        private static bool Follow(DecoyFell news)
        {
            var whole = new List<IceDecoy>();
            var places = new List<DecoyChoice.One>();
            foreach (var decoy in _here)
            {
                if (decoy == null || decoy.fsm == null || decoy.fsm.currentStateName == DeadState) continue;
                Vector2 at = decoy.transform.position;
                whole.Add(decoy);
                places.Add(new DecoyChoice.One { Owner = OwnerOf(decoy), X = at.x, Y = at.y, Number = AttackDice.SeedOf(decoy) });
            }
            int found = DecoyChoice.Find(places, news);
            if (found < 0) return false;
            var it = whole[found];
            if (news.Stands)
            {
                if (ThingHits.Of(it.health) is ThingHits.One struck) ThingHits.Show(struck, news.Blows);
                return true;
            }
            // As Health.TakeDamage. Its state reads from there where the blow came from.
            it.health.deathProof.RemoveMod(_survive.ID);
            it.health.lastAttack = news.Struck ? new AttackInfo { attackerPosition = new Vector2(news.FromX, news.FromY) } : null;
            it.health.CurrentHealthValue = 0;
            it.fsm.ChangeState(DeadState, false);
            KeepTo(it, news.Bursts ? news.BurstsIn : (float?)null);
            if (ThingHits.Of(it.health) is ThingHits.One hits)
            {
                hits.IsOver = true;
                ThingHits.Show(hits, news.Blows);
            }
            return true;
        }
    }
}
