using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The drills of earth (Drill Fan, the signature of Earth Drill, Vine Dash, a relic). One that touches somebody or a wall starts
    // again from a standstill, bores ten times, and bursts where it is then. Every screen decided by itself whom it touched. In
    // spells-earth 2026-12-27 17-08-48 the host's stayed in a knight and burst there; on the guest the knight was
    // thrown clear a moment later, the drill flew on and burst at the wall, 6 units away.
    // So the host says where each touched something and where it was over. A guest's touches count until the first word about
    // that drill, from then on the host's do. At its end a guest's stands still until the host's is over too; without a word it
    // ends by itself a little later. Each is told apart by the seed of its dice, which all screens share (AttackDice).
    [ModFeature]
    internal static class DrillSync
    {
        private const float WaitSec = 1f;    // the word can be here before the guest's own exists
        private const float ForgetSec = 10f; // words can still come, and the test still asks, when one is over
        private const int MostWaiting = 256; // a fan of seven that all bore has 77

        private sealed class Drill
        {
            public EarthDrillProjectile It = null!;
            public int Id;
            public float Born, WaitUntil; // guest: when its end came without the host's word
            public bool Told, Over;
            public readonly FlightLog Log = new FlightLog();
        }

        private static readonly List<Drill> _drills = new List<Drill>();
        private static readonly EarlyNews<DrillNews> _waiting = new EarlyNews<DrillNews>(WaitSec, MostWaiting);
        private static readonly List<DrillNews> _frame = new List<DrillNews>(); // host: to be sent at the end of this frame
        private static bool _applying;

        private static readonly AccessTools.FieldRef<EarthDrillProjectile, bool> Touched = AccessTools.FieldRefAccess<EarthDrillProjectile, bool>("targetHit");
        private static readonly AccessTools.FieldRef<EarthDrillProjectile, bool> Bored = AccessTools.FieldRefAccess<EarthDrillProjectile, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<EarthDrillProjectile, Collider2D> Edge = AccessTools.FieldRefAccess<EarthDrillProjectile, Collider2D>("attackCollider");
        private static readonly System.Reflection.MethodInfo Touch = AccessTools.DeclaredMethod(typeof(EarthDrillProjectile), "OnTargetHit");

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.Drill, (from, data) =>
            {
                foreach (var news in DrillWire.Read(data)) _waiting.Add(news, Time.time);
            });
            Pump.Add(651, "drills", Tick); // the news is delivered at 650
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_drills, drill => drill.It == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(DrillSync), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthDrillProjectile), "Start"), postfix: Own(nameof(Started)));
            h.Patch(Touch, prefix: Own(nameof(MayTouch)), postfix: Own(nameof(HasTouched)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthDrillProjectile), "ResetProjectile"), prefix: Own(nameof(MayEnd)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _drills.Clear();
            _waiting.Clear();
            _frame.Clear();
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static Drill? Of(EarthDrillProjectile it) => _drills.Find(d => ReferenceEquals(d.It, it) && !d.Over);

        private static void Started(EarthDrillProjectile __instance)
        {
            if (!NetManager.SessionActive) return;
            _drills.RemoveAll(d => d.It == null && Time.time - d.Born > ForgetSec);
            int id = AttackDice.SeedOf(__instance);
            if (id != 0) _drills.Add(new Drill { It = __instance, Id = id, Born = Time.time });
        }

        private static void Tell(Drill drill, bool ends)
        {
            if (!NetManager.IsHost) return;
            Vector2 at = drill.It.transform.position;
            DrillWire.Add(_frame, new DrillNews { Drill = drill.Id, Ends = ends, X = at.x, Y = at.y });
            if (_frame.Count == DrillWire.Most) Send();
        }

        private static void Send()
        {
            if (_frame.Count == 0) return;
            NetManager.SendMsg(MsgType.Drill, DrillWire.Write(_frame));
            _frame.Clear();
        }

        /// <summary>It has touched somebody and bores there: it is not over yet.</summary>
        internal static bool Bores(Projectile shot) => shot is EarthDrillProjectile drill && Touched(drill) && !Bored(drill);

        private static bool MayTouch(EarthDrillProjectile __instance) => _applying || !IsGuest || !(Of(__instance)?.Told ?? false);

        private static void HasTouched(EarthDrillProjectile __instance)
        {
            var drill = NetManager.IsHost ? Of(__instance) : null;
            if (drill != null) Tell(drill, false);
        }

        private static bool MayEnd(EarthDrillProjectile __instance)
        {
            // While it bores the game's own method does nothing.
            if (!__instance.forcedReturn && Touched(__instance) && !Bored(__instance)) return true;
            var drill = Of(__instance);
            if (drill == null) return true;
            if (IsGuest && !__instance.forcedReturn && HostsWord.IsAwaited(ref drill.WaitUntil))
            {
                HostsWord.StandStill(__instance);
                Edge(__instance).enabled = false;
                return false;
            }
            Tell(drill, true);
            Vector2 at = __instance.transform.position;
            drill.Log.Turned(at.x, at.y, 0);
            drill.Over = true;
            return true;
        }

        private static void End(EarthDrillProjectile it)
        {
            it.forcedReturn = true;
            it.ResetProjectile();
        }

        private static void Tick()
        {
            if (NetManager.IsHost) Send();
            if (!IsGuest || _waiting.Count + _drills.Count == 0) return;
            _waiting.Show(Time.time, Show, news => Missed(news, "unknown here"));
            foreach (var drill in _drills)
                if (!drill.Over && drill.WaitUntil > 0f && drill.It != null && !HostsWord.IsAwaited(ref drill.WaitUntil)) End(drill.It);
        }

        private static void Missed(DrillNews news, string why)
        {
            if (news.Ends) ThrottledLog.Info("drill", $"[Drill] The one that ended at ({news.X:F1}, {news.Y:F1}) is {why}", burst: 5);
        }

        private static bool Show(DrillNews news)
        {
            var drill = _drills.Find(d => d.Id == news.Drill);
            if (drill == null) return false;
            if (drill.Over || drill.It == null) Missed(news, "gone already");
            else Show(drill, news);
            return true;
        }

        private static void Show(Drill drill, DrillNews news)
        {
            var it = drill.It;
            var at = new Vector2(news.X, news.Y);
            float off = Vector2.Distance(it.transform.position, at);
            if (off > FlightLog.Near) ThrottledLog.Info("drill", $"[Drill] {(news.Ends ? "Ends" : "Touches")} at ({at.x:F1}, {at.y:F1}), here it was {off:F1} away", burst: 5);
            it.rigidbody2D.position = at;
            it.transform.position = new Vector3(at.x, at.y, it.transform.position.z);
            if (news.Ends)
            {
                End(it);
                return;
            }
            drill.Told = true;
            drill.WaitUntil = 0f;
            it.updateVelocity = true;
            Edge(it).enabled = true; // off while it stood still at its end (MayEnd)
            _applying = true;
            try { Touch.Invoke(it, new object?[] { null }); }
            finally { _applying = false; }
        }

#if DEBUG
        /// <summary>The drills that still are or were in this room, by number; the place of a turn is the one of the end.</summary>
        internal static IEnumerable<KeyValuePair<int, FlightLog>> Logs
        {
            get { foreach (var drill in _drills) yield return new KeyValuePair<int, FlightLog>(drill.Id, drill.Log); }
        }
#endif
    }
}
