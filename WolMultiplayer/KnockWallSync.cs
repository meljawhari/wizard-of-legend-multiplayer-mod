using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The earth boss raises a row of walls and punches them at a wizard. They live for 1.5 s. A blow sends one back, touching
    // somebody halves its speed and makes it harmless, enough blows break it, and at the end it bursts where it is. Each screen decided all that by itself: the
    // host's wizards struck one back while the guest's copy, 0.1 s behind, had just left and flew on with the others
    // (playthrough-rush 2026-12-27_20-50-56, 181.5 s: it burst 9 units from the host's).
    // Now the host says when a wall is struck, meets somebody, breaks and bursts, and where, and between that how it flies (WallCourse). A guest's wall does none of it by itself; without
    // the host's word it bursts a little later than it would.
    [ModFeature]
    internal static class KnockWallSync
    {
        private const float WaitSec = 0.5f; // longer than the game lets a guest's wall live, for the word of its end

        private sealed class Wall
        {
            public KnockbackWall It = null!;
            public ushort Enemy;
            public byte Number;
            public float Since;   // the wave's begin
            public bool Punched;  // by the boss: the first time that something sends it off
            public float PunchedAt;
            public bool Struck;   // guest: by the host's word
            public Vector2 SaidWay; // host: so it flew at its last word, and when that was
            public float SaidAt;
            public readonly WallStory Told = new WallStory();
        }

        // Of all waves whose walls still stand; the newest wave last.
        private static readonly List<Wall> _walls = new List<Wall>();
        private static bool _applying; // guest: this is the host's word
        private static BoolVarStatMod _survive = null!;

        private static readonly AccessTools.FieldRef<KnockbackWall, int> Life = AccessTools.FieldRefAccess<KnockbackWall, int>("lifeStopwatchID");
        private static readonly AccessTools.FieldRef<KnockbackWall, bool> HasBurst = AccessTools.FieldRefAccess<KnockbackWall, bool>("explosionSpawned");
        private static readonly AccessTools.FieldRef<KnockbackWall, bool> Flies = AccessTools.FieldRefAccess<KnockbackWall, bool>("isMoving");
        private static readonly AccessTools.FieldRef<KnockbackWall, ChaosQuickStopwatch> Trail = AccessTools.FieldRefAccess<KnockbackWall, ChaosQuickStopwatch>("emitTimer");

#if DEBUG
        /// <summary>Where the walls burst on this screen, by their number in the wave, while it is not null.</summary>
        internal static Dictionary<int, Vector2>? Places = null;
        /// <summary>Those of them that were broken instead.</summary>
        internal static readonly HashSet<int> Broken = new HashSet<int>();

        /// <summary>Guest: how far at most a wall was from the host's as it burst. The host's word puts it there, so where it bursts says nothing about its way.</summary>
        internal static float JumpedAtTheEnd;

        /// <summary>The wall with this number of the newest wave, once the boss has punched it.</summary>
        internal static KnockbackWall? Flying(int number)
        {
            var wall = Newest(number);
            return wall != null && wall.Punched ? wall.It : null;
        }

        /// <summary>The same, also while it only stands there.</summary>
        internal static KnockbackWall? Raised(int number) => Newest(number)?.It;

        private static Wall? Newest(int number) => _walls.FindLast(w => w.Number == number && w.It != null);
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) =>
            NetManager.Handle(MsgType.KnockWall, (from, data) => Hear(KnockWallWire.Read(data)));

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_walls, wall => wall.It == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(KnockWallSync), name);
            _survive = new BoolVarStatMod("WolMpHostBreaksWalls", true, 0);
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthBoss.EarthBossWallWaveState), "SummonWall"), postfix: Own(nameof(WaveMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnockbackWall.KnockbackWallHurtState), "OnEnter"), prefix: Own(nameof(MayBeStruck)));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnockbackWall), "WallStruck"), prefix: Own(nameof(MaySendOff)), postfix: Own(nameof(SentOff)));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnockbackWall), "OnImpact"), prefix: Own(nameof(MayMeet)), postfix: Own(nameof(Met)));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnockbackWall), "Break"), postfix: Own(nameof(Broke)));
            h.Patch(AccessTools.DeclaredMethod(typeof(KnockbackWall), "Update"), prefix: Own(nameof(BeforeUpdate)), postfix: Own(nameof(AfterUpdate)));
        }

        private static void OnSceneLoaded(string scene) => _walls.Clear();
        private static void OnSessionEnd() => _walls.Clear();

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static Wall? Of(KnockbackWall it)
        {
            foreach (var wall in _walls)
                if (ReferenceEquals(wall.It, it)) return wall;
            return null;
        }

        private static void WaveMade(EarthBoss.EarthBossWallWaveState __instance, List<KnockbackWall> ___wallList)
        {
            _walls.RemoveAll(w => w.It == null);
            var boss = NetManager.SessionActive ? EnemyStateSync.IdOf(__instance.parent.fsm) : null;
            if (boss == null) return;
            for (int i = 0; i < ___wallList.Count; i++)
            {
                var it = ___wallList[i];
                _walls.Add(new Wall { It = it, Enemy = (ushort)boss.Id, Number = (byte)i, Since = Time.time });
                if (!IsGuest) continue;
                it.lifeTime += WaitSec; // read in its Start, which is still to come
                it.health.deathProof.AddMod(_survive); // blows can break it, and only the host knows which hit
                it.destroyOnContact = false;
            }
        }

        // ---- host ----

        private static void Tell(Wall wall, KnockWall news)
        {
            wall.SaidWay = wall.It.rigidbody2D.velocity;
            wall.SaidAt = Time.time;
            var at = wall.It.transform.position;
            news.Enemy = wall.Enemy;
            news.Number = wall.Number;
            news.Age = Time.time - wall.Since;
            news.SincePunch = Time.time - wall.PunchedAt; // goes out only with a blow, a touch and its course, which come after it
            news.X = at.x;
            news.Y = at.y;
            NetManager.SendMsg(MsgType.KnockWall, KnockWallWire.Write(news));
        }

        // ---- both ----

        // A blow. The guest's shows everything else that a blow shows.
        private static bool MayBeStruck(KnockbackWall ___parent) => !IsGuest || Of(___parent) == null;

        // The guest's boss may punch only after the host's word came: that was later.
        private static bool MaySendOff(KnockbackWall __instance) => _applying || !IsGuest || !(Of(__instance) is Wall wall && wall.Struck);

        private static void SentOff(KnockbackWall __instance, Vector2 __0, string __1, int __2, float __3, bool __runOriginal)
        {
            if (!__runOriginal || __0 == Vector2.zero || !(Of(__instance) is Wall wall)) return;
            if (!wall.Punched)
            {
                wall.Punched = true;
                wall.PunchedAt = Time.time;
                // A blow right at the punch: before the wall flies a single step the wrong way, into somebody.
                if (IsGuest) Follow(wall);
            }
            else if (NetManager.IsHost)
                Tell(wall, new KnockWall { What = WallEvent.Struck, DirX = __0.x, DirY = __0.y, Category = __1, Damage = __2, Force = __3 });
        }

        private static bool MayMeet(KnockbackWall __instance) => !IsGuest || Of(__instance) == null;

        private static void Met(KnockbackWall __instance, bool __runOriginal)
        {
            if (!__runOriginal || !NetManager.IsHost || !(Of(__instance) is Wall wall)) return;
            var speed = __instance.rigidbody2D.velocity;
            Tell(wall, new KnockWall { What = WallEvent.Met, DirX = speed.x, DirY = speed.y });
        }

        private static void BeforeUpdate(KnockbackWall __instance, out bool __state)
        {
            __state = HasBurst(__instance);
            if (IsGuest && Of(__instance) is Wall wall) Follow(wall);
        }

        private static void Follow(Wall wall)
        {
            while (wall.Told.Next(Time.time - wall.Since, wall.Punched ? Time.time - wall.PunchedAt : (float?)null, out var news)) Show(wall, news);
        }

        private static void AfterUpdate(KnockbackWall __instance, bool __state)
        {
            if (__state || !(Of(__instance) is Wall wall)) return;
            if (HasBurst(__instance)) Ends(wall, WallEvent.Bursts);
            else if (NetManager.IsHost && wall.Punched) SayCourse(wall);
        }

        // What it met turned it in the physics steps before this Update.
        private static void SayCourse(Wall wall)
        {
            var way = wall.It.rigidbody2D.velocity;
            if (WallCourse.IsDue(wall.SaidWay.x, wall.SaidWay.y, way.x, way.y, Time.time - wall.SaidAt))
                Tell(wall, new KnockWall { What = WallEvent.Course, DirX = way.x, DirY = way.y });
        }

        // The game breaks it at the end of its time too, and the burst follows in the same Update.
        private static void Broke(KnockbackWall __instance)
        {
            if (ChaosStopwatch.Check(Life(__instance)) || !(Of(__instance) is Wall wall)) return;
            bool dust = Flies(__instance) && !Trail(__instance).IsRunning;
            if (NetManager.IsHost) LeaveDust(__instance, dust);
            Ends(wall, WallEvent.Broken, dust);
        }

        // A flying wall leaves a crack behind each time that this clock has run out, and a broken one some dust instead, in its next Update. The
        // clocks of two screens are never quite alike (attack-meets 2026-12-28_05-09-56, 441.5 s: dust on the guest only). So the host's word decides, and
        // it is kept to on the host too: the clock could run out before that Update.
        private static void LeaveDust(KnockbackWall it, bool dust)
        {
            if (dust) Flies(it) = true;
            Trail(it).IsRunning = !dust;
        }

        private static void Ends(Wall wall, WallEvent how, bool dust = false)
        {
            if (NetManager.IsHost) Tell(wall, new KnockWall { What = how, Dust = dust });
#if DEBUG
            if (Places != null)
            {
                Places[wall.Number] = wall.It.transform.position;
                if (how == WallEvent.Broken) Broken.Add(wall.Number);
            }
#endif
            _walls.Remove(wall);
        }

        // ---- guest ----

        private static void Hear(KnockWall news)
        {
            var wall = _walls.FindLast(w => w.Enemy == news.Enemy && w.Number == news.Number && w.It != null && WallStory.CanBeOf(Time.time - w.Since, news.Age));
            if (wall != null) wall.Told.Add(news);
            else Plugin.Log.LogInfo($"[KnockWall] wall {news.Number} of enemy {news.Enemy} is not here: {news.What}"); // came in the middle of it
        }

        private static void Correct(Wall wall, KnockWall news)
        {
            var it = wall.It;
            WallCourse.Now(news, Time.time - wall.PunchedAt - news.SincePunch, out float x, out float y);
            Vector2 own = it.transform.position, way = it.rigidbody2D.velocity;
            if (!WallCourse.Differs(own.x, own.y, way.x, way.y, x, y, news.DirX, news.DirY)) return;
            var at = new Vector3(x, y, it.transform.position.z);
            it.transform.position = at;
            it.rigidbody2D.position = at;
            it.rigidbody2D.velocity = new Vector2(news.DirX, news.DirY);
            ThrottledLog.Info("wall-course", $"[KnockWall] wall {wall.Number} was {Vector2.Distance(own, at):F1} units from the host's", burst: 5);
        }

        private static void Show(Wall wall, KnockWall news)
        {
            var it = wall.It;
            if (news.What == WallEvent.Course)
            {
                if (wall.Punched) Correct(wall, news);
                return;
            }
            var at = new Vector3(news.X, news.Y, it.transform.position.z);
#if DEBUG
            if (news.What == WallEvent.Bursts) JumpedAtTheEnd = Mathf.Max(JumpedAtTheEnd, Vector2.Distance(it.transform.position, at));
#endif
            it.transform.position = at;
            it.rigidbody2D.position = at;
            var way = new Vector2(news.DirX, news.DirY);
            if (news.HasWay && !wall.Punched) // this boss does not punch any more
            {
                wall.Punched = true;
                wall.PunchedAt = Time.time - news.SincePunch;
            }
            switch (news.What)
            {
                case WallEvent.Struck:
                    wall.Struck = true;
                    it.movement.EndMovement(); // as KnockbackWallHurtState.OnEnter
                    _applying = true;
                    try { it.WallStruck(way, news.Category!, news.Damage, news.Force); }
                    finally { _applying = false; }
                    break;
                case WallEvent.Met:
                    wall.Struck = true;
                    it.attack.collider.enabled = false; // as OnImpact
                    it.rigidbody2D.velocity = way;
                    break;
                case WallEvent.Bursts:
                    it.rigidbody2D.velocity = Vector2.zero;
                    ChaosStopwatch.Stop(Life(it)); // its Update, which comes now, ends it
                    break;
                case WallEvent.Broken:
                    it.health.deathProof.RemoveMod(_survive.ID);
                    it.fsm.ChangeState("Dead", false); // as Health.TakeDamage
                    it.rigidbody2D.velocity = Vector2.zero; // the host's blow stops it; it flew on unseen and left dust behind
                    LeaveDust(it, news.Dust);
                    break;
            }
        }
    }
}
