using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The practice dummies are the host's, as every enemy is: where they lie, their ice and flames, the numbers over them. Each screen used to have its own, and
    // friends who practised together saw different things. They are announced like the doves of the hub (SceneEnemySync). What no other enemy does is that a dummy
    // goes home, 2.5 s after the last blow or after a fall, with a portal at both ends and a number for all the damage: the host says when, from where and how much.
    // To give every screen its own again: Shared = false. Everything asks whether a dummy has a number of the host's (IsOwn).
    // The game lets a wizard push one along at half speed: online the same wizard was
    // slow on one screen, slipped past on another and was pulled back. So in a session wizards
    // walk through them, as the game itself allows while a dummy is being hit.
    [ModFeature]
    internal static class TrainingDummies
    {
        internal static readonly bool Shared = true;

        /// <summary>This screen's own: the host has not said that it has the same one.</summary>
        internal static bool IsOwn(TrainingDummy dummy) => !EnemyStateSync.HasId(dummy);

        private const string SolidLayer = "EnemyFloorContact";
        private const string PassableLayer = "IgnoreAllyEnemyFloorContact"; // walls still stop it

        // The game puts this layer back after each hit.
        private static readonly System.Reflection.FieldInfo RestoredLayer =
            AccessTools.Field(typeof(Enemy), "originalFloorContactLayermask");

        private static readonly AccessTools.FieldRef<TrainingDummy, bool> IsHome = AccessTools.FieldRefAccess<TrainingDummy, bool>("hasReset");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Enemy), "Start"),
                postfix: new HarmonyMethod(typeof(TrainingDummies), nameof(StartPostfix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(TrainingDummy), "Reset"),
                prefix: new HarmonyMethod(typeof(TrainingDummies), nameof(GoesHome)), finalizer: new HarmonyMethod(typeof(TrainingDummies), nameof(IsBack)));
        }

        private static bool _showing; // guest: the host's goes home

        // __0: with portals and the number; without them as it starts. A guest's asks in every frame once its own clock has run out.
        private static bool GoesHome(TrainingDummy __instance, bool __0, out Random.State? __state)
        {
            __state = null;
            if (!__0 || !NetManager.IsConnected || IsOwn(__instance)) return true;
            if (!NetManager.IsHost && !_showing) return false;
            var health = __instance.health.healthStat;
            float damage = health.ModifiedValue - health.CurrentValue;
            if (NetManager.IsHost)
            {
                Vector2 from = __instance.transform.position;
                Diagnostics.SyncRecorder.EnemyPut(__instance.GetComponent<EnemyNetId>().Id);
                EnemyStateSync.HostTell(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                {
                    What = ShotEvent.DummyGoesHome, By = ShotPlace.Boss, Enemy = (ushort)__instance.GetComponent<EnemyNetId>().Id, X = from.x, Y = from.y, DirX = damage
                }));
            }
            // To which side the number jumps is a throw of the game's dice.
            __state = Random.state;
            Random.InitState(Mathf.RoundToInt(damage));
            return true;
        }

        private static void IsBack(Random.State? __state)
        {
            if (__state != null) Random.state = __state.Value;
        }

        /// <summary>Guest: the host's dummy has gone home.</summary>
        internal static void Show(ShotPlace news)
        {
            if (LoadingScreen.loading || NetManager.PendingSceneName != null || !(EnemyStateSync.EntityOf(news.Enemy) is TrainingDummy dummy) || dummy == null) return;
            var body = dummy.transform;
            var shown = body.position;
            body.position = new Vector3(news.X, news.Y, shown.z);
            var health = dummy.health.healthStat;
            health.CurrentValue = health.ModifiedValue - news.DirX;
            _showing = true;
            try { dummy.Reset(true); }
            finally { _showing = false; }
            body.position = shown; // the stream moves it, at once (IsPutHome), and may be a moment behind
            IsHome(dummy) = true;
            _wentHome = news.Enemy;
            // A message of the stream that comes in the same frame is read before this word: about every third time at 60 fps, whatever the ping, as places go out every 50 ms.
            Vector2 home = dummy.myOrigin;
            bool shows = EnemyStateSync.LeaptJustNow(news.Enemy, (fromX, fromY, x, y) => DummyWay.IsHitThere(fromX, fromY, x, y, home.x, home.y), StreamFollowsSec);
            _wentHomeAt = shows ? -1f : Time.unscaledTime;
        }

        /// <summary>Guest: whether the host's was put home between these two places of the stream. It did not slide there.</summary>
        internal static bool IsPutHome(Entity? entity, Vector2 before, Vector2 place)
        {
            if (!(entity is TrainingDummy dummy)) return false;
            Vector2 home = dummy.myOrigin;
            bool told = _wentHomeAt >= 0f && Time.unscaledTime - _wentHomeAt <= StreamFollowsSec && EnemyStateSync.EntityOf(_wentHome) == dummy;
            bool put = DummyWay.IsPutHome(before.x, before.y, place.x, place.y, home.x, home.y)
                // Hit in the frame in which it went home, it never lay there for the stream, and the copy slid the whole way (signature-glow 2026-12-30_06-39-04, 70.2 s).
                || told && DummyWay.IsHitThere(before.x, before.y, place.x, place.y, home.x, home.y);
            if (put && told) _wentHomeAt = -1f;
            return put;
        }

        private const float StreamFollowsSec = 0.5f;
        private static ushort _wentHome;       // guest: the last one that the host said it of, until the stream shows it
        private static float _wentHomeAt = -1f;

        private static void StartPostfix(Enemy __instance)
        {
            if (__instance is TrainingDummy dummy && NetManager.IsConnected) SetSolid(dummy, false);
        }

        private static void OnPeerJoined(int slot) => Refresh();
        private static void OnPeerLeft(int slot) => Refresh();
        private static void OnWelcome(int ownSlot) => Refresh();
        private static void OnSessionEnd()
        {
            _showing = false;
            _wentHome = 0;
            _wentHomeAt = -1f;
            Refresh();
        }

        private static void Refresh()
        {
            var dummies = Object.FindObjectsOfType<TrainingDummy>();
            foreach (var dummy in dummies) SetSolid(dummy, !NetManager.IsConnected);
            if (dummies.Length > 0)
                Plugin.Log.LogInfo($"[Dummies] {dummies.Length}, {(NetManager.IsConnected ? "passable" : "solid")}");
        }

        private static void SetSolid(TrainingDummy dummy, bool solid)
        {
            if (dummy.floorContact == null) return;
            RestoredLayer.SetValue(dummy, LayerMask.NameToLayer(solid ? SolidLayer : PassableLayer));
            dummy.ToggleFloorContact(true);
        }
    }
}
