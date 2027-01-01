using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A shot whose flight is over just as it comes to a wall. The game asks the clock in Update and the wall in the physics step: with the clock first it only falls apart, with
    // the wall first there is a spark and the sound of the blow as well. A boulder of Throw Boulder flies half a second, 16 units, and a wall 16 units away was struck on the host
    // and on one guest; on the other the boulder was over a third of a unit before it (moments-versus 2026-12-29_03-12-04, 219.0 s of the recording; the other way about in
    // moments-random 2026-12-29_09-03-33, 312.8 s). So the host tells of each wall that a shot met with next to no time left, and a guest whose copy was over by then shows
    // spark and sound there. The other way about nothing can be done: the guest's spark has been seen when the host's boulder is over, and it hurts nobody.
    // Shots of which the host tells every wall are left to ReboundSync, things with a wall inside to PropSync.
    [ModFeature]
    internal static class LastWalls
    {
        // What they add to the game's own work at a wall is a mark that they were there. The others show more there, or nothing, and go on by themselves: LateBursts, ShotPlaceSync, DrillSync.
        private static readonly Type[] OnlyMark = { typeof(Arrow), typeof(ChargedArrow), typeof(WaterArcProjectile), typeof(PoisonBolasProjectile) };

        private static bool ShowsOnlyTheSpark(Projectile shot) => Array.IndexOf(OnlyMark, shot.GetType()) >= 0
            || AccessTools.Method(shot.GetType(), "HandleWallCollision").DeclaringType == typeof(Projectile);

        private static readonly AccessTools.FieldRef<Projectile, int> LifeClock = AccessTools.FieldRefAccess<Projectile, int>("lifeStopwatchID");
        private static readonly WallsAtTheEnd _walls = new WallsAtTheEnd();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "last walls", Tick); // the news is delivered at 650

        private static void OnSceneLoaded(string scene) => _walls.Clear();

        private static void OnSessionEnd() => _walls.Clear();

        /// <summary>A shot that ends at walls has come to one. Before the game's work, which ends its clock. Returns how much of its flight was left.</summary>
        internal static float Meets(Projectile shot)
        {
            if (!NetManager.IsHost && AttackDice.SeedOf(shot) is int id && id != 0) _walls.Struck(id, Time.time);
            float left = ChaosStopwatch.GetRemainingTime(shot.flyStopwatchID);
            return shot.lifeTime > 0f ? Mathf.Min(left, ChaosStopwatch.GetRemainingTime(LifeClock(shot))) : left;
        }

        /// <summary>Host: and the game has shown that.</summary>
        internal static void Met(Projectile shot, Collider2D wall, Vector2 at, float leftSec)
        {
            if (!NetManager.IsHost || !NetManager.SessionActive || !WallsAtTheEnd.IsTold(leftSec) || ReboundSync.Follows(shot) || !ShowsOnlyTheSpark(shot)) return;
            int id = AttackDice.SeedOf(shot);
            if (id == 0 || wall != null && wall.GetComponentInParent<Destructible>() != null) return;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = id, Target = Rebound.Nobody, EnemyId = Rebound.LastWall, X = at.x, Y = at.y }));
        }

        /// <summary>Where the game shows the spark.</summary>
        internal static Vector2 PlaceOf(Projectile shot) => (shot.wallCollider != null ? shot.wallCollider.transform : shot.transform).position;

        internal static void Hear(Rebound word) => _walls.Told(word.Flight, word.X, word.Y, Time.time);

        private static readonly Func<int, bool> IsOver = id => AttackDice.TryFindShot(id, out var shot) && (shot == null || !shot.gameObject.activeInHierarchy);

        private static void Tick()
        {
            if (_walls.Waiting == 0) return;
            while (_walls.TryTake(Time.time, IsOver, out var wall)) Show(AttackDice.GoneShot(wall.Shot), new Vector2(wall.X, wall.Y));
        }

        private static void Show(Projectile? shot, Vector2 at)
        {
            ReboundSync.StruckWallAt(shot, at);
            // Read from what the game has destroyed: only a name, which it keeps.
            string? sound = shot is object ? shot.impactAudioID : null;
            if (!string.IsNullOrEmpty(sound)) SoundManager.PlayAudioWithDistance(sound, at, null, 24f, -1f, 1f, false);
            ThrottledLog.Info("last-walls", $"[Shots] the host's {(shot is object ? shot.GetType().Name : "shot")} came to a wall at ({at.x:F1}, {at.y:F1}), the copy here was over just before: shown", burst: 5);
        }
    }
}
