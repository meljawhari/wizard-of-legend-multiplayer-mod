using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A Fire Arc and a returning fire orb make a small fire at each one that they strike, and fly on. Where only the host's struck, the blow came with its word (HitLooks, WizardHitSync),
    // with the number, the spark and the sound, but without that fire: a friend's orb was home already on the guest (moments-random 2026-12-31_03-45-31, 94.1 s).
    // The game calls OnTargetHit just before it strikes the same blow, so the host tells of the fire with it. The place goes along: it is where the orb was.
    // The copy's own fire can still come: the word waits for it as HitLooks does. Which fire is meant the word says itself, by the shot and the how manieth time it strikes this one (BurstBook).
    // A copy that strikes after that shows nothing more: that fire was there.
    // For things that break: PropSync.BurstOfAnArc.
    // Not for the wizard who shows fire arcs in the tutorial's museum: each screen plays him for itself, from when it loaded the museum. To a guest that came later the numbers of
    // the host's arcs said nothing, and it showed their fires beside those of its own (tutorial-path 2027-01-02_09-57-35, 84 on the host, 126 on the guest).
    [ModFeature]
    internal static class BlowBursts
    {
        private struct Waiting
        {
            public Health Struck;
            public int Whom;
            public Vector3? At; // none: where that one is by then, and nowhere if it is gone
            public BlowBurst Burst;
            public float Since;
        }

        private static readonly EarlyNews<Waiting> _waiting = new EarlyNews<Waiting>();
        private static readonly BurstBook _book = new BurstBook();
        private static Health? _struck; // host: whom the blow that follows in this frame strikes
        private static BlowBurst _burst;
        private static int _frame = -1;

        /// <summary>Guest: fires shown by the host's word.</summary>
        internal static int ShownForHost { get; private set; }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(651, "fires of blows", Tick);

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(FireArc), nameof(FireArc.OnTargetHit)), prefix: new HarmonyMethod(typeof(BlowBursts), nameof(ArcStrikes)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FlameReturner), nameof(FlameReturner.OnTargetHit)), prefix: new HarmonyMethod(typeof(BlowBursts), nameof(OrbStrikes)));
        }

        private static void OnSceneLoaded(string scene) => Clear();

        // A match in versus makes its wizards anew for each round and loads no scene.
        private static void ForgetGone()
        {
            _waiting.Drop(next => next.At == null && GoneThings.IsGone(next.Struck)); // one with a place is shown there in the next picture
            if (_struck is Health struck && GoneThings.IsGone(struck)) _struck = null;
        }

        private static void OnSessionEnd()
        {
            Clear();
            ShownForHost = 0;
        }

        private static void Clear()
        {
            _waiting.Clear();
            _book.Clear();
            _struck = null;
            _burst = default(BlowBurst);
            _frame = -1;
        }

        private static bool ArcStrikes(FireArc __instance, Entity __0) => ArcBursts.MayBurst(__instance, __0) && (IsShownEverywhere(__instance) || Strikes(BlowBurst.FireArc, __instance, __0));

        private static bool IsShownEverywhere(FireArc arc) => arc.parentEntity is NpcWizard;

        private static bool OrbStrikes(FlameReturner __instance, Collider2D __0) =>
            Strikes(BlowBurst.FireOrb, __instance, __0 != null ? __0.GetComponentInParent<Entity>() : null);

        private static bool Strikes(byte kind, Projectile shot, Entity? target)
        {
            if (!NetManager.SessionActive || target == null || target.health == null) return true; // nobody: PropSync calls it for a thing that broke
            int id = AttackDice.SeedOf(shot), whom = target.health.GetInstanceID();
            if (id == 0)
            {
                ThrottledLog.Info("burst-unnumbered", $"[Bursts] A {shot.GetType().Name} without a number struck: its fire is not told", burst: 1);
                return true;
            }
            if (!NetManager.IsHost) return _book.ShowsOwn(id, whom, Time.time, NameOf(target.health)); // by its number too: the word can come when its object is gone
            Vector2 off = shot.transform.position - HitLooks.PlaceOf(target.health);
            _struck = target.health;
            _burst = BlowBurst.Of(kind, off.x, off.y, id, _book.Strikes(id, whom, Time.time));
            _frame = Time.frameCount;
            return true;
        }

        // No number of an object of the game is near these.
        private static int ByNumber(int enemy) => int.MaxValue - enemy;

        private static int? NameOf(Health struck)
        {
            var boss = HitLooks.BossOf(struck);
            var enemy = boss != null ? boss : struck.GetComponent<EnemyNetId>();
            return enemy == null || enemy.Id < 0 ? (int?)null : ByNumber(boss != null ? enemy.Id | HitLooks.OnPartner : enemy.Id);
        }

        /// <summary>Host: the fire of the blow that is just struck at this one. It belongs to one blow only.</summary>
        internal static BlowBurst Take(Health struck)
        {
            if (_frame != Time.frameCount || !ReferenceEquals(_struck, struck)) return default(BlowBurst);
            _struck = null;
            return _burst;
        }

        /// <summary>Guest: as the game's own OnTargetHit.</summary>
        internal static void Show(Vector3 body, BlowBurst burst)
        {
            if (burst.Kind == BlowBurst.None) return;
            int sparks = burst.Kind == BlowBurst.FireArc ? 4 : 5;
            FireExplosion.SpawnExplosion(body + new Vector3(burst.OffX, burst.OffY), 0.5f, 0.5f, sparks, sparks);
            ShownForHost++;
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.BlowBursts");
#endif
        }

        /// <summary>Guest: the host's blow on this one is shown now.</summary>
        /// <param name="since">When its word came.</param>
        internal static void Told(Health struck, BlowBurst burst, float since, Vector3? at = null)
        {
            if (burst.Kind != BlowBurst.None) _waiting.Add(new Waiting { Struck = struck, Whom = struck.GetInstanceID(), At = at, Burst = burst, Since = since }, Time.unscaledTime);
        }

        /// <summary>Guest: the same at an enemy whose object is gone: nothing here strikes it any more, so nothing is waited for.</summary>
        internal static void ToldOfGone(int enemy, BlowBurst burst, Vector3 at)
        {
            if (burst.Kind != BlowBurst.None && !_book.WasShown(burst.Shot, ByNumber(enemy), burst.Nth, Time.time)) Show(at, burst);
        }

        private static void Tick()
        {
            if (_waiting.Count > 0) _waiting.Show(Time.unscaledTime, IsDone);
        }

        private static bool IsDone(Waiting next)
        {
            float now = Time.unscaledTime;
            bool gone = next.Struck == null;
            if (gone && next.At == null) return true;
            int whom = next.Whom;
            if (_book.WasShown(next.Burst.Shot, whom, next.Burst.Nth, Time.time)) return true;
            if (!gone && OwnActionPrediction.Played.Waited(next.Since, now) < HitLooks.WaitSec) return false;
            _book.ShownByWord(next.Burst.Shot, whom, next.Burst.Nth, Time.time);
            Show(next.At ?? HitLooks.PlaceOf(next.Struck!), next.Burst);
            return true;
        }
    }
}
