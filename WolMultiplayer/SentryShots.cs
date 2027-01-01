using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An Air Sentry flies for a second, looks ten times for enemies, shoots one of its arrows at each, and throws the rest in all directions at its end. The host says each
    // arrow, from where and at whom, and the end (Rebound, told apart by the seed of the sentry's dice). A guest's never looks by itself: it shoots as the word comes, and
    // its end waits for the host's. See SentryWords for why. The game's own look does the shooting, with the word's targets in place of those in reach.
    [ModFeature]
    internal static class SentryShots
    {
        private const float KeptSec = 15f;       // longer than one stands
        private const float EndWaitSec = 0.75f;  // the own sentry of a guest is over a round trip before the word is here

        private sealed class Sentry
        {
            public AirSentry It = null!;
            public int Id, Before;
            public float Born, EndsSince = -1f;
            public bool Looks, IsOver, MayEnd;
            public int HeldAfter = -1; // guest: of this look
            public float StandsUntil;  // guest: the host is silent; 0: it flies
            public HostsWord.Flight Flight;
            public int Left;           // host: at its end
            public readonly SentryWords Words = new SentryWords();         // guest
            public readonly List<GameObject> Aims = new List<GameObject>(); // host: of this look
        }

        private static readonly List<Sentry> _sentries = new List<Sentry>();
        private static readonly AccessTools.FieldRef<AirSentry, int> Held = AccessTools.FieldRefAccess<AirSentry, int>("sentryCount");
        private static readonly AccessTools.FieldRef<AirSentry, GameObject[]> Orbs = AccessTools.FieldRefAccess<AirSentry, GameObject[]>("sentryObjArr");
        private static readonly AccessTools.FieldRef<AirSentry, ChaosQuickStopwatch> Clock = AccessTools.FieldRefAccess<AirSentry, ChaosQuickStopwatch>("targetStopwatch");

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_sentries, sentry => sentry.It == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SentryShots), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), "Start"), postfix: Own(nameof(Started)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), "Update"), prefix: Own(nameof(Looks)), postfix: Own(nameof(HasLooked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), "ResetProjectile"), prefix: Own(nameof(Ends)));
        }

#if DEBUG
        internal static int LeftAtEnd = -1, EndsUnsaid; // for crate-shot: what the last one still held as it ended here; ends without the host's word
        internal static int HeldBy(AirSentry it) => Held(it);
        internal static readonly List<Vector2> From = new List<Vector2>(); // for crate-shot, which empties it: where each arrow left that was thrown at somebody
#endif

        private static void OnSceneLoaded(string scene) => _sentries.Clear();
        private static void OnSessionEnd()
        {
            _sentries.Clear();
#if DEBUG
            LeftAtEnd = -1;
            EndsUnsaid = 0;
            From.Clear();
#endif
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static Sentry? Of(AirSentry it) => _sentries.Find(s => ReferenceEquals(s.It, it));

        private static void Started(AirSentry __instance)
        {
            int id = NetManager.SessionActive ? AttackDice.SeedOf(__instance) : 0;
            _sentries.RemoveAll(s => s.It == null && Time.time - s.Born > KeptSec);
            if (id != 0) _sentries.Add(new Sentry { It = __instance, Id = id, Born = Time.time });
        }

        private static void Looks(AirSentry __instance)
        {
            if (!(Of(__instance) is Sentry sentry)) return;
            sentry.Before = Held(__instance);
            sentry.Aims.Clear();
            sentry.HeldAfter = -1;
            sentry.Looks = true;
            if (!IsGuest) return;
            WaitForTheHost(sentry);
            // The game looks when this clock has stopped.
            var clock = Clock(__instance);
            if (sentry.Words.Any) clock.IsRunning = false;
            else if (!clock.IsRunning) clock.IsRunning = true;
        }

        // While nothing comes from the host its sentry most likely stands still, and no arrow of it is told of. This one flew on alone to the end of its way, and what it
        // still held went off there, at once and at nobody (moments-4 2026-12-31_11-31-00, 345.2 s: seven arrows, the host's still threw six at the knight on its way).
        private static void WaitForTheHost(Sentry sentry)
        {
            const float More = 2f * FriendTouch.QuietMs / 1000f;
            int quietMs = NetManager.HostQuietMs(out _, out _);
            if (sentry.StandsUntil == 0f)
            {
                if (quietMs < FriendTouch.SilentMs || sentry.IsOver || sentry.EndsSince >= 0f) return;
                sentry.Flight = HostsWord.FlightOf(sentry.It);
                sentry.StandsUntil = Time.time + More;
                HostsWord.StandStill(sentry.It, More);
                HostsWord.StopBlow(sentry.It);
                ThrottledLog.Info("sentry-waits", $"[Sentry] stands still: nothing came from the host for {quietMs} ms", burst: 5);
            }
            else if (quietMs >= FriendTouch.QuietMs)
            {
                HostsWord.Lengthen(sentry.It, Time.time + More - sentry.StandsUntil);
                sentry.StandsUntil = Time.time + More;
            }
            else
            {
                HostsWord.BlowAgain(sentry.It);
                HostsWord.GoOn(sentry.It, sentry.Flight, sentry.StandsUntil);
                sentry.StandsUntil = 0f;
            }
        }

        // Its end waits so long for the host's word, and longer while the host cannot have said it.
        private static bool HasWaited(Sentry sentry)
        {
            if (sentry.EndsSince < 0f || Time.time - sentry.EndsSince < EndWaitSec) return false;
            int quietMs = NetManager.HostQuietMs(out int gapMs, out int sinceGapMs);
            return FriendTouch.WhenOver(quietMs, gapMs, sinceGapMs, Mathf.RoundToInt(1000f * (Time.time - sentry.Born))) == FriendTouch.Unanswered.FliesOn;
        }

        /// <summary>From AttackDice.OneTarget, inside the sentry's look: those in reach, in the order in which it shoots at them.</summary>
        internal static void InReach(AirSentry it, List<GameObject> targets)
        {
            if (!(Of(it) is Sentry sentry)) return;
            if (IsGuest) TakeTheHosts(sentry, targets);
            else sentry.Aims.AddRange(targets);
            for (int i = 0; i < targets.Count && Held(it) > i; i++)
                Diagnostics.SyncRecorder.SentryAims(OrbAt(it, Held(it) - 1 - i), targets[i]);
        }

        private static void TakeTheHosts(Sentry sentry, List<GameObject> targets)
        {
            var inReach = new List<GameObject>(targets);
            targets.Clear();
            var due = sentry.Words.Take();
            if (due.Count == 0) return;
            var orbs = Orbs(sentry.It);
            int held = Mathf.Min(due[0].Nth, orbs.Length);
            if (held != Held(sentry.It)) ThrottledLog.Info("sentry-shots", $"[Sentry] holds {held} arrows as the host's does, not {Held(sentry.It)}", burst: 5);
            Held(sentry.It) = held;
            foreach (var word in due)
            {
                var target = TargetOf(word, inReach);
                int orb = held - 1 - targets.Count; // which one the game takes for this shot
                if (target == null || orb < 0)
                {
                    ThrottledLog.Info("sentry-shots", "[Sentry] an arrow of the host's flies at nobody who is here", burst: 5);
                    continue;
                }
                var at = new Vector3(word.X, word.Y, OrbAt(sentry.It, orb).z);
                if (orbs[orb] != null && SentryWords.IsOfThatOrb(Vector2.Distance(at, orbs[orb].transform.position))) orbs[orb].transform.position = at;
#if DEBUG
                From.Add(OrbAt(sentry.It, orb));
#endif
                targets.Add(target);
            }
            sentry.HeldAfter = Mathf.Max(0, due[due.Count - 1].Nth - 1);
        }

        private static Vector3 OrbAt(AirSentry it, int orb)
        {
            var orbs = Orbs(it);
            return orbs != null && orb >= 0 && orb < orbs.Length && orbs[orb] != null ? orbs[orb].transform.position : it.transform.position;
        }

        private static void HasLooked(AirSentry __instance)
        {
            if (!(Of(__instance) is Sentry sentry)) return;
            sentry.Looks = false;
            if (IsGuest)
            {
                if (sentry.HeldAfter >= 0) Hold(sentry, sentry.HeldAfter);
                bool waited = HasWaited(sentry);
                if (sentry.IsOver || sentry.Words.Ends < 0 && !waited) return;
                if (waited && sentry.Words.Ends < 0) ThrottledLog.Info("sentry-shots", "[Sentry] ends without the host's word", burst: 5);
                sentry.MayEnd = true;
                __instance.ResetProjectile();
                return;
            }
            if (!NetManager.IsHost || !NetManager.IsConnected) return;
            for (int i = 0; i < sentry.Before - Held(__instance) && i < sentry.Aims.Count; i++)
            {
                Vector2 at = OrbAt(__instance, sentry.Before - 1 - i);
#if DEBUG
                From.Add(at);
#endif
                var word = new Rebound { Flight = sentry.Id, Nth = (byte)(sentry.Before - i), Target = Rebound.Nobody, X = at.x, Y = at.y, Way = SentryWords.Shoots };
                var target = sentry.Aims[i] == null ? null : sentry.Aims[i].GetComponentInParent<Entity>();
                if (target is Player wizard) word.Target = (byte)wizard.playerID;
                else if (target != null && target.GetComponent<EnemyNetId>() is EnemyNetId id && id.Id >= 0)
                {
                    word.Target = Rebound.Enemy;
                    word.EnemyId = (ushort)id.Id;
                }
                else if (sentry.Aims[i] != null) word.EnemyId = Nameless.WayTo(at, sentry.Aims[i]);
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
            }
            if (sentry.IsOver) TellEnd(sentry); // it ended in this look: after its arrows
        }

        private static void TellEnd(Sentry sentry)
        {
            Vector2 at = sentry.It.transform.position;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound
            {
                Flight = sentry.Id, Nth = (byte)sentry.Left, Target = Rebound.Nobody, X = at.x, Y = at.y, Way = SentryWords.Over
            }));
        }

        private static bool Ends(AirSentry __instance)
        {
            if (!NetManager.IsConnected || !(Of(__instance) is Sentry sentry) || sentry.IsOver) return true;
            // The host has no word for one of a cast that it refused: it stood for 0.75 s more and then threw its arrows (refused-sweep-air 2026-12-29_17-08-41, 126.1 s).
            if (ShotTakeBack.IsEnding(__instance))
            {
                sentry.IsOver = true;
                Hold(sentry, 0);
                return true;
            }
            if (NetManager.IsHost)
            {
                sentry.IsOver = true;
                sentry.Left = Held(__instance);
#if DEBUG
                LeftAtEnd = sentry.Left;
#endif
                if (!sentry.Looks) TellEnd(sentry);
                return true;
            }
            if (sentry.MayEnd)
            {
                sentry.IsOver = true;
                if (sentry.Words.Ends >= 0) Hold(sentry, sentry.Words.Ends);
#if DEBUG
                else EndsUnsaid++;
                LeftAtEnd = Held(__instance);
#endif
                return true;
            }
            if (sentry.EndsSince < 0f)
            {
                sentry.EndsSince = Time.time;
                __instance.moveSpeed = 0f; // it has come as far as it goes, or to a wall
            }
            return false;
        }

        // Orbs that it holds no more are not to be seen, also of an arrow that found nobody here.
        private static void Hold(Sentry sentry, int arrows)
        {
            var orbs = Orbs(sentry.It);
            Held(sentry.It) = Mathf.Min(arrows, orbs.Length);
            for (int i = Held(sentry.It); i < orbs.Length; i++)
                if (orbs[i] != null) orbs[i].SetActive(false);
        }

        /// <summary>Guest, from ReboundSync: the host's word. False: it is not about a sentry that is here.</summary>
        internal static bool Show(Rebound word)
        {
            var sentry = _sentries.Find(s => s.Id == word.Flight);
            if (sentry == null) return false;
            sentry.Words.Hear(word);
            return true;
        }

        private static GameObject? TargetOf(Rebound word, List<GameObject> inReach)
        {
            // Something without an id of the mod's: who of those in reach here that have none either is that way.
            if (word.Target == Rebound.Nobody) return Nameless.Find((byte)word.EnemyId, new Vector2(word.X, word.Y), inReach);
            var wizards = GameController.playerScripts;
            Entity? target = word.Target == Rebound.Enemy ? EnemyStateSync.EntityOrFallen(word.EnemyId)
                : wizards != null && word.Target < wizards.Length ? wizards[word.Target] : null;
            return target == null ? null : target.gameObject;
        }
    }
}
