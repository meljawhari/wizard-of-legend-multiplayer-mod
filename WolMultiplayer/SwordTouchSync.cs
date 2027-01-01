using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The swords of UseChaosSwordSummon fly out as a fan. Each sticks to the first enemy or wall that it touches and calls
    // a cluster of swords there two seconds later. Each screen decided the touch by itself: in the sweeps of 2026-12-27 one
    // grazed the enemy on the guest and flew on to the wall on the host, and the clusters fell 5.6 units apart. Now the
    // host's touch counts. A guest's sword sticks at once, as it always did, and moves when the host's word is another.
    // Close by a sword touches in its first frame, and a friend's cast is about 40 ms behind on a guest: the word was there before the swords, nobody kept it, and
    // one that the target was thrown out of the way of flew on to a wall (soak-versus-4p 2026-12-30_08-25-10, 112.3 s: 12 units further). So such a word waits.
    [ModFeature]
    internal static class SwordTouchSync
    {

        private sealed class Sword
        {
            public ChaosSwordProjectile It = null!;
            public byte Caster, Index;
            public ushort Cast;
            public bool Told;       // guest: the host's word is here
            public float WaitUntil; // guest: its flight is over, it touched nothing and the host has not said a word
        }

        private static readonly List<Sword> _swords = new List<Sword>(); // oldest first
        private static readonly EarlyNews<SwordTouch> _early = new EarlyNews<SwordTouch>(); // guest: about swords that are not here yet
        private static byte _next;
        private static bool _applying;

        private static readonly MethodInfo Touch = AccessTools.DeclaredMethod(typeof(ChaosSwordProjectile), "OnTargetHit");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> Sticks = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> Follows = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("followTarget");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> Ended = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, Entity?> StuckTo = AccessTools.FieldRefAccess<ChaosSwordProjectile, Entity?>("hitEntity");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, GameObject> Blade = AccessTools.FieldRefAccess<ChaosSwordProjectile, GameObject>("bladeObj");

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.SwordTouch, (from, data) => Hear(SwordTouchWire.Read(data)));
            Pump.Add(652, "swords that stick", Tick); // the news is delivered at 650
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SwordTouchSync), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosSwordSummon), "ExecuteSkill"), prefix: Own(nameof(CastBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosSwordSummon), "CreateChaosSword"), postfix: Own(nameof(Created)));
            h.Patch(Touch, prefix: Own(nameof(Touches)), postfix: Own(nameof(Touched)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosSwordProjectile), "ResetProjectile"), prefix: Own(nameof(MayEnd)));
        }

        private static void OnSceneLoaded(string scene) => _early.Clear();
        private static void OnSessionEnd()
        {
            _swords.Clear();
            _early.Clear();
#if DEBUG
            WordsFirst = 0;
#endif
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone() => _swords.RemoveAll(s => s.It == null);

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void CastBegins() => _next = 0;

        private static void Created(Player.UseChaosSwordSummon __instance, ChaosSwordProjectile __result)
        {
            _swords.RemoveAll(s => s.It == null);
            if (NetManager.SessionActive) _swords.Add(new Sword { It = __result, Caster = (byte)__instance.parent.playerID, Cast = AttackDice.CastNumber(__instance), Index = _next++ });
        }

        private static Sword? Of(ChaosSwordProjectile it) => _swords.Find(s => ReferenceEquals(s.It, it));

        /// <summary>A sword of a wizard's cast, the cast, and which one of it.</summary>
        internal static bool IsOfArcana(ChaosSwordProjectile it, out byte caster, out ushort cast, out byte index)
        {
            var sword = Of(it);
            caster = sword != null ? sword.Caster : (byte)0;
            cast = sword != null ? sword.Cast : (ushort)0;
            index = sword != null ? sword.Index : (byte)0;
            return sword != null;
        }

        internal static bool IsStuck(Projectile shot) => shot is ChaosSwordProjectile sword && Sticks(sword);

        // Guest: after the host's word the sword's own touches no longer count.
        private static bool Touches(ChaosSwordProjectile __instance, out bool __state)
        {
            __state = Sticks(__instance);
            return !IsGuest || _applying || Of(__instance)?.Told != true;
        }

        private static void Touched(ChaosSwordProjectile __instance, Entity? __0, bool __state)
        {
            if (__state || !NetManager.IsHost || !Sticks(__instance)) return;
            var wizard = __0 as Player;
            var enemy = __0 != null ? __0.GetComponent<EnemyNetId>() : null;
            if (__0 != null && wizard == null && enemy == null) return; // a crate: every screen has its own
            Tell(__instance, wizard != null ? (byte)wizard.playerID : enemy != null ? SwordTouch.Enemy : SwordTouch.Wall, enemy);
        }

        private static void Tell(ChaosSwordProjectile it, byte target, EnemyNetId? enemy = null)
        {
            var sword = Of(it);
            if (sword == null) return;
            Vector2 at = it.transform.position;
            NetManager.SendMsg(MsgType.SwordTouch, SwordTouchWire.Write(new SwordTouch
            {
                Caster = sword.Caster, Index = sword.Index, Cast = sword.Cast, Target = target, EnemyId = enemy != null ? (ushort)enemy.Id : (ushort)0, X = at.x, Y = at.y
            }));
        }

        // Its flight is over. The game asks again in every frame until it may end.
        private static bool MayEnd(ChaosSwordProjectile __instance)
        {
            // The host has no word for a sword of a cast that it refused: it stood still for 0.3 s before it went (refused-sweep-chaos 2026-12-28_08-18-23, 184.5 s).
            if (Ended(__instance) || Sticks(__instance) || ShotTakeBack.IsEnding(__instance)) return true;
            if (NetManager.IsHost) Tell(__instance, SwordTouch.Nothing);
            var sword = IsGuest ? Of(__instance) : null;
            if (sword == null || sword.Told) return true;
            if (sword.WaitUntil == 0f)
            {
                HostsWord.StandStill(__instance);
                HostsWord.StopBlow(__instance);
            }
            return !HostsWord.IsAwaited(ref sword.WaitUntil);
        }

#if DEBUG
        internal static int WordsFirst; // for the tests: words that were here before their sword, and found it
#endif

        private static void Hear(SwordTouch touch)
        {
            if (!Show(touch)) _early.Add(touch, Time.time);
        }

        private static void Tick()
        {
            if (_early.Count == 0) return;
            _early.Show(Time.time, touch =>
            {
                if (!Show(touch)) return false;
#if DEBUG
                WordsFirst++;
#endif
                return true;
            }, NotHere);
        }

        private static void NotHere(SwordTouch touch) => ThrottledLog.Info("sword-touch", $"[Sword] P{touch.Caster} has no sword {touch.Index} that still flies", burst: 5);

        // False: it is not made here yet.
        private static bool Show(SwordTouch touch)
        {
            var sword = _swords.FindLast(s => touch.IsAbout(s.Caster, s.Cast, s.Index) && !s.Told && s.It != null);
            if (sword == null) return false;
            if (Ended(sword.It))
            {
                NotHere(touch);
                return true;
            }
            sword.Told = true;
            var it = sword.It;
            HostsWord.BlowAgain(it);
            var target = TargetOf(touch);
            if (touch.Target == SwordTouch.Nothing)
            {
                LetGo(it);
                it.transform.position = new Vector3(touch.X, touch.Y, it.transform.position.z); // it had stuck to one that the host's flew past, 11 units before that one's end
                it.ResetProjectile();
                return true;
            }
            if (Sticks(it) && (target != null ? StuckTo(it) == target : !Follows(it))) return true; // here too
            LetGo(it);
            it.transform.position = new Vector3(touch.X, touch.Y, it.transform.position.z);
            _applying = true;
            try { Touch.Invoke(it, new object?[] { target }); }
            finally { _applying = false; }
            Blade(it).SetActive(touch.Target != SwordTouch.Wall); // a wall hides it
            return true;
        }

        private static void LetGo(ChaosSwordProjectile it)
        {
            Sticks(it) = false;
            Follows(it) = false;
            StuckTo(it) = null;
            AttackDice.Again(it, "OnTargetHit"); // the host's rolled once
        }

        // Also one that this touch killed: the news of its death was here first.
        private static Entity? TargetOf(SwordTouch touch)
        {
            if (touch.Target == SwordTouch.Enemy) return EnemyStateSync.EntityOrFallen(touch.EnemyId);
            var wizards = GameController.playerScripts;
            return wizards != null && touch.Target < wizards.Length ? wizards[touch.Target] : null;
        }
    }
}
