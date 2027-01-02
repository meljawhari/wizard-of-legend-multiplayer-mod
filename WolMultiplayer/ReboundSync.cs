using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Arcana that turn in flight: boomerangs, and shots that go on to the next target from the one they touched. Every
    // screen decided by itself where that was.
    //   A boomerang turns when its time is up, at a wall, and Ice Boomerang also just behind the first one it touches. In
    //     spells-water 2026-12-27 15-05-27 one touched a knight on the host only and turned 8 units further on on the guest; in
    //     spells-lightning 13-16-53 a frame of 70 ms carried the host's Shock Boomerang 2 units further out.
    //   A shot that misses on one screen does not go on to the next target there. Not seen in a run; it is the same fault.
    //   The water shot bounces off what stands in its way, and that can break by it. In rebound 2026-12-27 15-59-53 the icicle was
    //     gone on the guest before its shot got there: that one flew on to the wall behind, another way, and was over too soon.
    //   A crate or an icicle also counts as a touch, and the shot goes on from it to the next target. That was told to nobody: in
    //     17-35-31 the host's went from an icicle to two more knights, the guest's off the wall behind it and away. Now it is told as a bounce.
    //   The boomerang of a flame archer flies back until the archer catches it, or until the body of one that died is gone, and bursts there. The copy dies later, and
    //     the word of the turn had put its boomerang ahead already: it flew on for 0.21 s and burst 2.8 units further (last-shots 2026-12-29_01-26-37, 77.1 s, three
    //     tries of three). So the host says where it burst, too. A wizard's boomerangs come back to a body that stays.
    //   What a wall shows (spark, sound, the explosion of a relic) came only from the guest's own copy at that wall. A boomerang that had turned a unit before it, or a spear that
    //     was over at a knight whom only the guest's touched, showed nothing: in rebound 2026-12-29_07-22-31 all five spears at walls. So the host's word says that a wall was there.
    //   A dart or a spear is at the wall a quarter of a second after its touch, long before a missing word was noticed (AnswerSec). With a knight half a unit beside the wizard that
    //     throws, two of the five darts of a friend's volley turned back at it on the guest, and flew past it to the other wall on the host (spells-lightning 2026-12-29_22-27-16,
    //     241.4 s; 17 units between their ends). The word about a friend's shot comes a frame or two after its copy's own touch. So a copy waits for it only briefly, and then flies on
    //     from there as if it had not touched. Whatever hit a wall after a touch without a word does not end yet, the own shot neither: the host also says where its own ended.
    //   A splinter that finds nobody to go on to goes back to its wizard. Each screen looked for itself, and the word had only a heading. In spells-lightning 2026-12-30_06-52-24, 152.8 s, the
    //     host's went home from a knight and circled on; the guest's had touched the same knight, found another one, and flew straight on for 3.7 s: its last flash was 142 units away.
    //     So the word about a touch says that too (Way 0), and what it met there breakable is told also if it goes home from it.
    //   A guest's splinter that touched one which the host's did not went on from there, and passed the next one without a touch, since the word was late by then. It flew straight on
    //     until the touch was refused, half a second and 16 units later, out of the room (rebound-2 2026-12-30_08-25-10, 119.3 s). So once the word is late it turns home, as it flew
    //     before that touch. If the word comes after all, it is where it would have been.
    // So the host says where each turned. A guest's acts at once, as it always did, and is put right when the host's word is
    // another. Each is told apart by the seed of its dice, which all screens share (AttackDice).
    // TargetCaughtSync holds a guest's until the word comes. That suits what stays on its target; here it would be a stop in
    // the middle of every flight, and a boomerang whose time was up touched nobody.
    [ModFeature]
    internal static class ReboundSync
    {
        private const float WaitSec = 1f;   // the word can be here before the guest's own exists
        private const float AnswerSec = 0.5f; // on top of the round trip
        private const float ForgetSec = 10f;  // the host's word can still name one that is over, and tests ask for it
        private const int MostWaiting = 64;
        private const float FriendsAnswerSec = 0.1f; // for a friend's dart or spear: its copy flies when the host's word does, so no round trip
        private const float LateSec = 0.05f;  // on top of the round trip: a few frames
        private const float OffTheWall = 0.25f; // so that it does not touch the same wall again
        private const float BodyRadius = 0.5f, JustPutSec = 0.1f; // so far from a wall is a water shot that meets it; a few steps
        private const float SinceTheWall = 2.5f; // what it flies in a long frame, and its own size

        private sealed class Flight
        {
            public Projectile It = null!;
            public int Id;
            public float Born;
            public Rebound? TurnAt; // guest: the host's word, until it turns
            public byte TurnedWay;  // of a fire archer's boomerang: the way it flew as it turned
            public readonly FlightLog Log = new FlightLog();
            public bool MayShow;         // the host's word put it at its target, and it has not struck there yet
            public bool Touching;        // guest: the game is just working on an own touch
            public bool Ended;           // guest: that touch was its last
            public bool Rests;           // guest: over by an own touch, see Rest
            public bool Told;            // host: its end is told
            public bool LastTouchTold;   // host: an orb ended at the one it touched last, and that word is out
            public bool MetSomething;    // an orb: a touch or a wall ended it, not its time
            public bool FlewPast;        // guest: a friend's orb met somebody and flew on, to wait for the host's word
            public bool ByTime;          // guest: only its time ended an orb, and no word has asked for the burst that it made then
            public Vector2 OverAt;       // guest: where an orb was over
            public bool Over;            // nothing holds its end back
            public bool HostIsOver;      // guest: the host's has ended at a wall, and this one is on its way there
            public float EndUntil;       // guest: so long it waits for the word about the host's end, 0: it does not yet
            public bool EndShown;        // guest: a wizard's dart or spear rests after its time was up, and its end was shown, see ShowsItsEnd
            public bool Unseen;          // guest: such a one was taken away, see GoesUnseen
            public ParticleSystem? Glow; // of such a dart: it fades out by itself
            public Vector3 GlowAt;
            public float RestUntil;      // when its flight would have been over without that touch
            public FlightEnd? End;       // of a water shot; the host's: null once it is told
            public Vector2? Thing;       // what the last bounce was off, if that was no wall
            public byte EndWall;         // guest: the host's ended at a wall, which lies that way. 0: it did not
            public Vector2 StruckAt;     // where the own copy last struck a wall or a crate
            public float StruckTime = float.MinValue;
            public int Flies;            // guest: an arrow's picture as it flew, before it broke
            public float FliesFast = 1f;
            public bool EndSpark;        // guest: the wall that ended the host's showed its spark only
            public Vector2 SparkAt;      // where a wall was counted last and showed its spark, with no bounce since
            public float SparkTime = float.MinValue;
            public bool TurnsAtWall;     // a wall has ended its way out, and it turns in its next Update
            public Vector2 ShownAt;      // guest: the wall of the host's word was shown here
            public float ShownTime = float.MinValue;
            public float Nose;           // so far before its middle is what touches walls
            public Vector2 PutAt;        // guest: where the host's word about a bounce put it last
            public float PutTime = float.MinValue;
            public readonly HeldLooks Looks = new HeldLooks(); // guest: of a friend's water shot
            public readonly List<Component> Hidden = new List<Component>();
            public Before? WasOnItsWay;  // guest: a splinter that turned home since the host's word is late, and how it flew
            public readonly Dictionary<int, Before> Befores = new Dictionary<int, Before>(); // guest: by the number of the own touch that followed
        }

        private static readonly Type[] Boomerangs =
        {
            typeof(ShockBoomerang), typeof(IceBoomerang), typeof(EarthBoomerang), typeof(FlameReturner), typeof(SwordThrowProjectile), typeof(FireBoomerang)
        };
        private static readonly Type[] Chains =
        {
            typeof(ShockDart), typeof(ThunderOrbProjectile), typeof(VoltSplinterProjectile), typeof(WaterBounceProjectile), typeof(ShockSpear)
        };

        // Those of them that only vanish at their end. The burst of the thunder orb is all that is seen of its blow, so it does not wait: see BurstAfterwards.
        private static readonly Type[] Vanish = { typeof(ShockDart), typeof(VoltSplinterProjectile), typeof(WaterBounceProjectile), typeof(ShockSpear) };

        // They fly straight from one to the next, fast, and are over soon.
        private static bool IsStraight(Projectile? it) => it is ShockDart || it is ShockSpear;

        private static readonly List<Flight> _flights = new List<Flight>();
        private static readonly EarlyNews<Rebound> _waiting = new EarlyNews<Rebound>(WaitSec, MostWaiting);
        private static readonly List<Projectile> _bounced = new List<Projectile>(); // in this frame
        private static bool _applying;

        private static readonly AccessTools.FieldRef<Projectile, int> Count = AccessTools.FieldRefAccess<Projectile, int>("ricochetCounter");
        private static readonly AccessTools.FieldRef<ShockBoomerang, Transform?> Partner = AccessTools.FieldRefAccess<ShockBoomerang, Transform?>("otherTrans");
        private static readonly AccessTools.FieldRef<SwordThrowProjectile, SwordThrowProjectile?> Shadow =
            AccessTools.FieldRefAccess<SwordThrowProjectile, SwordThrowProjectile?>("empoweredSTP");
        private static readonly AccessTools.FieldRef<VoltSplinterProjectile, bool> HasHit = AccessTools.FieldRefAccess<VoltSplinterProjectile, bool>("targetHit");
        private static readonly AccessTools.FieldRef<VoltSplinterProjectile, bool> Orbits = AccessTools.FieldRefAccess<VoltSplinterProjectile, bool>("isOrbiting");
        private static readonly AccessTools.FieldRef<ThunderOrbProjectile, bool> OrbIsOver = AccessTools.FieldRefAccess<ThunderOrbProjectile, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<ThunderOrbProjectile, bool> HasBurst = AccessTools.FieldRefAccess<ThunderOrbProjectile, bool>("burstCreated");
        private static readonly AccessTools.FieldRef<WaterBounceProjectile, Vector2> ImpactPoint = AccessTools.FieldRefAccess<WaterBounceProjectile, Vector2>("impactPoint");
        private static readonly AccessTools.FieldRef<FlameReturner, bool> QuickArc = AccessTools.FieldRefAccess<FlameReturner, bool>("quickArc");
        private static readonly AccessTools.FieldRef<FlameReturner, float> ReturnBias = AccessTools.FieldRefAccess<FlameReturner, float>("returnBias");
        private static readonly AccessTools.FieldRef<ShockDart, bool> DartHasHit = AccessTools.FieldRefAccess<ShockDart, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ShockSpear, bool> SpearHasHit = AccessTools.FieldRefAccess<ShockSpear, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ShockSpear, bool> SpearIsStronger = AccessTools.FieldRefAccess<ShockSpear, bool>("ricochetCalled");
        private static readonly AccessTools.FieldRef<ShockSpear, Entity?> SpearsLast = AccessTools.FieldRefAccess<ShockSpear, Entity?>("lastHitEntity");
        private static readonly AccessTools.FieldRef<ShockSpear, Vector2> SpearsPlace = AccessTools.FieldRefAccess<ShockSpear, Vector2>("targetHitPosition");
        private static readonly AccessTools.FieldRef<ShockSpear, int> SpearsLevel = AccessTools.FieldRefAccess<ShockSpear, int>("ricochetAtkLevel");
        private static readonly AccessTools.FieldRef<ShockSpear, ParticleEffect?> SpearsGlow = AccessTools.FieldRefAccess<ShockSpear, ParticleEffect?>("lightningEmitter");
        private static readonly System.Reflection.MethodInfo SetMode = AccessTools.DeclaredMethod(typeof(ShockSpear), "SetMode");
        private static readonly System.Reflection.MethodInfo Strike = AccessTools.DeclaredMethod(typeof(Attack), "ExecuteAttack");
        private static readonly System.Reflection.MethodInfo Splash = AccessTools.DeclaredMethod(typeof(WaterBounceProjectile), "OnImpact"); // where it touched, and the way there
        private static readonly System.Reflection.MethodInfo Burst = AccessTools.DeclaredMethod(typeof(ThunderOrbProjectile), "CreateBurst");
        private static readonly System.Reflection.MethodInfo Collide = AccessTools.DeclaredMethod(typeof(Projectile), "HandleCollision");

        /// <summary>Whether the host says each touch of such a shot here.</summary>
        internal static bool Tells(Projectile shot) => Array.IndexOf(Chains, shot.GetType()) >= 0 || Array.IndexOf(Boomerangs, shot.GetType()) >= 0;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.Rebound, (from, data) =>
            {
                var turn = ReboundWire.Read(data);
                if (RailWord.Is(turn))
                {
                    RailBursts.Hear(turn);
                    return;
                }
                if (turn.IsLeap || turn.IsThrow) AxeLanding.Hear(turn);
                else if (turn.IsStop || turn.IsNotThrown) ThrowLanding.Hear(turn);
                else if (turn.IsAxe) AxeSticks.Hear(turn);
                else if (turn.IsLanding || turn.IsRow) CoffinBlocks.Hear(turn);
                else if (turn.IsEnd) PropSync.EndsAt(turn);
                else if (turn.IsLastWall) LastWalls.Hear(turn);
                else if (turn.IsEndedHere) FarBursts.Hear(turn);
                else if (turn.IsRoom) RoomForStroke.Hear(turn);
                else _waiting.Add(turn, Time.time);
            });
            Pump.Add(651, "rebounds", Tick); // the news is delivered at 650
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            GoneThings.Sweep(_bounced, shot => shot == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ReboundSync), name);
            foreach (var each in Boomerangs)
            {
                var type = each;
                yield return () =>
                {
                    h.Patch(AccessTools.DeclaredMethod(type, "Start"), postfix: Own(nameof(Started)));
                    h.Patch(AccessTools.DeclaredMethod(type, "Update"), prefix: Own(nameof(MayTurn)), postfix: Own(nameof(HasTurned)));
                };
            }
            foreach (var each in Chains)
            {
                var type = each;
                yield return () =>
                {
                    h.Patch(AccessTools.DeclaredMethod(type, "Start"), postfix: Own(nameof(Started)));
                    // The spear has none of its own. None of the others' calls the base one, so a touch is told once.
                    h.Patch(AccessTools.DeclaredMethod(type, "HandleCollision") ?? Collide, prefix: Own(nameof(Touches)), postfix: Own(nameof(Touched)));
                };
            }
            foreach (var each in Vanish)
            {
                var type = each;
                yield return () => h.Patch(AccessTools.DeclaredMethod(type, "ResetProjectile"), prefix: Own(nameof(MayEnd)));
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ThunderOrbProjectile), "ResetProjectile"), prefix: Own(nameof(OrbEnds)));
            yield return () => PatchRest(h);
        }

        private static void PatchRest(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ReboundSync), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(FireBoomerang), "ResetProjectile"), prefix: Own(nameof(Bursts)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Attack), "CheckCollision"), postfix: Own(nameof(MayStrike)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockSpear), "HandleEntityCollision"), prefix: Own(nameof(Sparks)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WaterBounceProjectile), "OnCollisionEnter2D"), postfix: Own(nameof(Bounces)));
            h.Patch(Splash, prefix: Own(nameof(MaySplash)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WaterBounceProjectile), "LateUpdate"), postfix: Own(nameof(HasBounced)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Arrow), "Start"), postfix: Own(nameof(Started)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Arrow), "ResetProjectile"), prefix: Own(nameof(ArrowMayGoOn)), postfix: Own(nameof(ArrowWentOn)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            foreach (var flight in _flights)
                if (flight.Rests && flight.It != null) UnityEngine.Object.Destroy(flight.It.gameObject);
            _flights.Clear();
            _waiting.Clear();
            _bounced.Clear();
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static float Deadline => IsGuest ? Time.time + AnswerSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f : 0f;
        private static bool IsFriends(Projectile it) => IsGuest && IsStraight(it) && it.parentEntity is Player wizard && wizard.playerID != NetManager.OwnSlot;
        private static float DeadlineOf(Flight flight) => IsFriends(flight.It)
            ? Time.time + FriendsAnswerSec : Deadline;
        // The clock for what waits for the host's word. While nothing comes from the host, that there is none about a touch says nothing: the clock is behind then (AwaitWord.Longer).
        private static float HeardTime => IsGuest ? Time.time - HostsWord.Longer(FriendsAnswerSec) : Time.time; // the shortest of these waits, so that no other is made longer than it has to be
        private static float Late => Time.time + LateSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f;
        private static byte WayOf(Projectile it) => Heading.Of(it.moveVector.x, it.moveVector.y);

        private static void Started(Projectile __instance)
        {
            if (!NetManager.SessionActive || (__instance is Arrow arrow && !arrow.useHoming)) return;
            _bounced.Remove(__instance);
            int id = AttackDice.SeedOf(__instance);
            if (id == 0 || Of(__instance) != null) return;
            var flight = new Flight { It = __instance, Id = id, Born = Time.time };
            // It strikes eight times a second on its way back. The guest's turned 0.4 units further out and struck once more
            // (spells-lightning 2026-12-28_08-04-12, 56.7 s). Such a step is a thirtieth of a second of its flight.
            if (__instance is ShockBoomerang) flight.Log.NearTurn = FlightLog.NearBeats;
            flight.Log.Reflects = __instance is WaterBounceProjectile;
            if (flight.Log.Reflects) flight.End = new FlightEnd();
            if (__instance.wallCollider != null) flight.Nose = Vector2.Distance(__instance.wallCollider.transform.position, __instance.transform.position);
            _flights.Add(flight);
        }

        private static Flight? Of(Projectile it) => _flights.Find(f => ReferenceEquals(f.It, it));

        // -- Boomerangs --------------------------------------------------------------------------

        private static void MayTurn(Projectile __instance, out bool __state)
        {
            __state = !__instance.boomerangReturning;
            if (!__state || !IsGuest) return;
            // It flew on since the host's word came, by 2 units in a frame of 58 ms (rebound 2026-12-27 18-03-20).
            var flight = Of(__instance);
            if (flight?.TurnAt == null) return;
            Place(__instance, flight.TurnAt.Value);
            // A fire archer's bends round from the way it flew, the others go straight home. With the way of its own it went 6 units aside (playthrough-hard 2026-12-30_14-26-02, 434.5 s).
            if (__instance is FireBoomerang && flight.TurnAt.Value.Way != 0) __instance.moveVector = VectorOf(flight.TurnAt.Value.Way);
            flight.TurnAt = null;
        }

        private static void HasTurned(Projectile __instance, bool __state)
        {
            if (!__state || !__instance.boomerangReturning) return;
            var flight = Of(__instance);
            if (flight == null) return;
            Vector2 at = __instance.transform.position;
            // The host's always comes back, sooner or later: there is nothing to refuse.
            byte way = __instance is FireBoomerang ? WayOf(__instance) : (byte)0;
            flight.TurnedWay = way;
            flight.Log.Turned(at.x, at.y, way);
            TellTurn(flight, way);
        }

        private static Vector2 VectorOf(byte way)
        {
            Heading.Read(way, out float x, out float y);
            return new Vector2(x, y);
        }

        // Guest: it had turned by itself, and has bent round since. So it is turned by as much as the host's flew another way as it turned.
        private static void BendAsHosts(Flight flight, byte way)
        {
            if (way == 0 || flight.TurnedWay == 0) return;
            var now = flight.It.moveVector;
            Heading.Bend(flight.TurnedWay, way, now.x, now.y, out float x, out float y);
            flight.It.moveVector = new Vector2(x, y);
            flight.TurnedWay = way;
        }

        private static void Bursts(FireBoomerang __instance)
        {
            if (!NetManager.IsHost || Of(__instance) is not { } flight) return;
            TellGone(flight);
        }

        // An orb that met nobody bursts where its time is up, after a fifth of a second. No word said so. A guest's that had met an enemy which the host's flew past was over
        // by then, and the burst of the host's, with its damage, was seen by no guest (soak-coop-3p 2026-12-30_08-35-52, 1321.3, 1324.7 and 1344.2 s, 3 to 4.6 units apart).
        // The orb without the upgrade ends at whom it touches, and that was not told either: Touches asks for a ricochet, and PropSync leaves the orb to this class (Tells).
        private static void OrbEnds(ThunderOrbProjectile __instance)
        {
            if (_flights.Count == 0 || OrbIsOver(__instance) || !(Of(__instance) is Flight flight)) return;
            Vector2 at = __instance.transform.position;
#if DEBUG
            flight.Log.EndedAt(at.x, at.y);
#endif
            if (NetManager.IsHost)
            {
                if (!flight.Told && FlightEnd.TellsOrbsEnd(HasBurst(__instance), flight.LastTouchTold)) TellGone(flight);
                flight.Told = true;
                return;
            }
            flight.OverAt = at;
            flight.MetSomething |= __instance.flagForReset || HasBurst(__instance);
            flight.ByTime = !flight.MetSomething;
        }

        // Guest: the host's orb is over at the place of this word, by its time or at somebody who is not named.
        private static void OrbIsGone(Flight flight, ThunderOrbProjectile orb, Rebound word)
        {
            if (!FlightEnd.BurstsThereToo(flight.MetSomething || flight.FlewPast, word.X - flight.OverAt.x, word.Y - flight.OverAt.y)) return;
            flight.MetSomething = flight.FlewPast = false; // once
            BurstsAt(flight, orb, word);
        }

        // Guest: a friend's orb waits for the word about whom it met. Its time was up 2 ms before that word, so it burst there, and once more as the word came
        // (moments-random-fight 2026-12-31_02-18-57, 249.5 s).
        private static bool HasShownIt(Flight flight, Rebound word)
        {
            if (!FlightEnd.IsThatBurst(flight.ByTime, word.X - flight.OverAt.x, word.Y - flight.OverAt.y)) return false;
            flight.ByTime = false; // one burst answers one word
            flight.MetSomething = true; // the host's may go on from there and be over elsewhere
            ThrottledLog.Info("rebound", $"[Rebound] The orb's time was up at ({flight.OverAt.x:F1}, {flight.OverAt.y:F1}) just before the host's word of that burst", burst: 5);
            return true;
        }

        private static void TellGone(Flight flight)
        {
            if (!NetManager.IsHost) return;
            var word = Word(flight, 0, null, 0);
            word.EnemyId = Rebound.Gone;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
        }

        // Guest: the host's arrow found nobody to go on to. One that has not looked yet flies to its own end and then looks for nobody.
        private static void ArrowIsOver(Arrow arrow)
        {
            if (arrow.useHoming) arrow.useHoming = false;
            else if (arrow.gameObject.activeInHierarchy && !Breaks(arrow)) arrow.ResetProjectile();
        }

        private static readonly AccessTools.FieldRef<Arrow, bool> Breaks = AccessTools.FieldRefAccess<Arrow, bool>("waitingForReset"), FullLight = AccessTools.FieldRefAccess<Arrow, bool>("fullLight"),
            SlowsDown = AccessTools.FieldRefAccess<Arrow, bool>("startSpeedDecrement");
        private static readonly AccessTools.FieldRef<Arrow, Light> LightOf = AccessTools.FieldRefAccess<Arrow, Light>("light");
        private const float ArrowsSpeed = 32f, ArrowsLight = 8f; // as in the game

        // Guest: the host's arrow goes for a second one, whether or not there is somebody in reach of this one. As Arrow.ResetProjectile does it.
        // The own wizard's is a round trip ahead: with nobody in reach here it breaks already as the word comes, and is whole again then.
        private static void ArrowGoesOn(Arrow arrow, byte way)
        {
            if (!arrow.gameObject.activeInHierarchy) return;
            if (Breaks(arrow))
            {
                Breaks(arrow) = arrow.flagForReset = false;
                if (Of(arrow) is Flight flight && flight.Flies != 0)
                {
                    arrow.anim.speed = flight.FliesFast;
                    arrow.anim.Play(flight.Flies, 0, 0f);
                }
                ThrottledLog.Info("rebound", "[Rebound] An arrow that broke here flies on with the host's", burst: 5);
            }
            arrow.useHoming = false;
            arrow.TargetsHitList.Clear();
            FullLight(arrow) = SlowsDown(arrow) = false;
            LightOf(arrow).range = 0f;
            LightOf(arrow).intensity = ArrowsLight;
            arrow.moveSpeed = ArrowsSpeed;
            arrow.RefreshFlightTime(false);
            FlyOn(arrow, way);
        }

        internal static bool Follows(Projectile it) => Of(it) != null;

        /// <summary>A blade or a shield sent it back (ShotsMeet). False: it is none of these.</summary>
        internal static bool TurnedBack(Projectile it)
        {
            if (!Follows(it)) return false;
            HasTurned(it, true);
            return true;
        }

        // -- The arrow of the signature, which goes for a second target when its flight is over ---

        private static void ArrowMayGoOn(Arrow __instance, out bool __state)
        {
            __state = __instance.useHoming;
            if (IsGuest && !Breaks(__instance) && __instance.anim != null && Of(__instance) is Flight flight)
            {
                flight.Flies = __instance.anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
                flight.FliesFast = __instance.anim.speed;
            }
        }

        private static void ArrowWentOn(Arrow __instance, bool __state)
        {
            if (!__state || _applying) return;
            var flight = Of(__instance);
            if (flight == null) return;
            if (__instance.nextTargetInfo == null)
            {
                TellGone(flight); // a guest's could find somebody at the edge of its reach, and flew on for half a second and more
                return;
            }
            Vector2 at = __instance.transform.position;
            byte way = WayOf(__instance);
            flight.Log.Turned(at.x, at.y, way, Deadline);
            TellTurn(flight, way);
        }

        // -- Shots that go on from the one they touched ------------------------------------------

        // False: this touch does not count.
        private static bool Touches(Projectile __instance, Collider2D __0, out KeyValuePair<Flight, Entity>? __state)
        {
            __state = null;
            Diagnostics.TurnRecorder.Touches(__instance);
            bool goesOn = __instance.ricochet && __instance.ricochetAmount > 0;
            if (_applying || !goesOn && !(__instance is ThunderOrbProjectile)) return true;
            var flight = Of(__instance);
            if (flight == null || !goesOn && !AsksFirst(flight) || __0 == null || __0.transform.parent == null || __instance.IsParentObject(__0.gameObject)) return true;
            var target = __0.GetComponentInParent<Entity>();
            // Else a wall, or a dummy that only this screen has.
            if (target == null || (!(target is Player) && !(target is Destructible) && target.GetComponent<EnemyNetId>() == null)) return true;
            if (!MayCount(flight, target))
            {
                flight.Log.Repeats++;
                flight.FlewPast |= AsksFirst(flight); // if the word finds it over, that burst is still to be shown
                return false;
            }
            _nth = WireFit.Byte("hits of a rebound", Count(__instance) + 1); // the game counts from 0 again after the last
            __state = new KeyValuePair<Flight, Entity>(flight, target);
            if (IsGuest && !(target is Destructible))
            {
                flight.Befores[_nth] = Now(__instance);
#if DEBUG
                if (flight.Log.SpeedBefore == 0f) flight.Log.SpeedBefore = __instance.moveSpeed;
                if (TouchesAtTheEnd)
                {
                    var last = flight.Befores[_nth];
                    last.Until = Time.time;
                    flight.Befores[_nth] = last;
                }
#endif
                flight.Touching = true;
                flight.RestUntil = flight.Befores[_nth].Until; // now: at its end _nth can be another one's
            }
            return true;
        }

        /// <summary>What a flight goes back to when the host's never touched whom this one did.</summary>
        private struct Before
        {
            public byte Way;
            public Vector2 At;
            public float Since;
            public float Until; // when its flight would have been over
            public int Count;
            public GameObject[] Hit;
            public bool OnItsWay; // a splinter that went for somebody, not home
            public float Speed, FlyTime; // a touch makes some faster, and gives them less time from then on
            public bool HasHit; // a dart or spear that had touched somebody before
            public Entity? Last; // the spear: that one, and where
            public Vector2 LastAt;
            public bool NoReflect, NoNegate, NoCollisions; // the spear
#if DEBUG
            public bool Walls; // whether they stopped it
#endif
        }

        // A friend's Thunder Orb burst at whoever stood in its way on this screen, as it left the hand: an enemy that had died on the host 14 to 48 ms before, or a wizard whom the host's
        // flew past. Its burst was seen there, and again where the host's was (soak-versus-4p 2026-12-30_15-26-47, 1161.4 s, on every guest; some 20 rows of playthrough-earth 14-49-56).
        // Its picture is late anyhow, and the host's word about each touch and about its end comes a frame or two later. So it flies on and bursts by that word. The own one bursts at once.
        private static bool AsksFirst(Flight flight) => flight.It is ThunderOrbProjectile orb && orb.parentEntity is Player wizard && FlightEnd.OrbAsksFirst(IsGuest, wizard.playerID, NetManager.OwnSlot);

        // False: another touch by itself does not count. Things that break are not asked about.
        private static bool MayCount(Flight flight, Entity target)
        {
            if (!IsGuest || KeyOf(target) is not int whom) return true;
            return !AsksFirst(flight) && !flight.Rests && !flight.Ended && !flight.HostIsOver && !flight.Log.IsDone(whom) && !flight.Log.IsTooSoon(whom, Time.time) && !flight.Log.HasToWait(HeardTime);
        }

        // Then the attack does not strike either: no spark, flash or sound of a blow that most likely the host does not have. A shot that the host's word put at
        // its target may show that hit, once.
        private static void MayStrike(Attack __instance, Collider2D __0, ref bool __result)
        {
            if (!__result || _flights.Count == 0 || !IsGuest) return;
            var flight = OfAttack(__instance);
            if (flight == null || !AsksFirst(flight) && (!flight.It.ricochet || flight.It.ricochetAmount <= 0)) return;
            var target = __0.GetComponentInParent<Entity>();
            if (target is Destructible)
            {
                if (!LooksWait(flight)) return;
                flight.Looks.Add(() => StrikeAfterwards(__instance, __0), Time.time);
                __result = false;
                return;
            }
            if (target == null || MayCount(flight, target)) return;
            if (flight.MayShow && KeyOf(target) is int whom && flight.Log.IsDone(whom)) flight.MayShow = false;
            else
            {
                flight.Log.Repeats++;
                __result = false;
            }
        }

        // -- What a friend's water shot shows at a wall or a thing, see HeldLooks. The own one shows it at once.

        private static bool LooksWait(Flight flight) => IsGuest && !_applying && !flight.Over && flight.It is WaterBounceProjectile
            && !(flight.It.parentEntity is Player wizard && wizard.playerID == NetManager.OwnSlot);

        // The whole blow, which leaves a thing standing that is not the own wizard's to break (PropSync.HitPrefix). If the host's word broke it meanwhile, that has shown the hit.
        private static void StrikeAfterwards(Attack attack, Collider2D at)
        {
            if (attack == null || at == null || !at.gameObject.activeInHierarchy || !at.enabled) return;
            if (at.GetComponentInParent<Destructible>() is Destructible prop && !prop.destroyed) Strike.Invoke(attack, new object[] { at });
        }

        // The shot turns and plays its bounce at once.
        private static bool MaySplash(WaterBounceProjectile __instance, Vector2 __0, Vector2 __1)
        {
            if (_flights.Count == 0 || !(Of(__instance) is Flight flight) || !LooksWait(flight)) return true;
            Vector3 towards = Globals.GetRotationVector(-__1);
            Vector2 splash = __0 - 0.25f * __instance.rigidbody2D.velocity.normalized, sound = __instance.transform.position;
            __instance.anim.Play("Bounce", -1, 0f);
            __instance.transform.localEulerAngles = towards;
            flight.Looks.Add(() =>
            {
                PoolManager.GetPoolItem<WaterHitEffect>().EmitSingle(1, (Vector3)splash, null, towards, 0f, null);
                SoundManager.PlayAudioWithDistance("ImpactWater", sound, null, 24f, -1f, 1f, false);
            }, Time.time);
            return false;
        }

        /// <summary>At a wall (WallContacts). True: its spark waits too, and what else the game does there is done.</summary>
        internal static bool SparkWaits(Projectile it)
        {
            if (!(it is WaterBounceProjectile) || !(Of(it) is Flight flight)) return false;
            // The host's word has just put it off this wall, counted it and shown it.
            if (IsGuest && Time.time - flight.PutTime < JustPutSec && Vector2.Distance(it.transform.position, flight.PutAt) < FlightLog.Near) return true;
            if (!LooksWait(flight))
            {
                if (flight.StruckTime == Time.time) return false; // it bounces in this very step
                flight.SparkAt = it.transform.position;
                flight.SparkTime = Time.time;
                return false;
            }
            Vector2 at = it.transform.position;
            flight.Looks.Add(() => StruckWallAt(it, at), Time.time);
            if (++Count(it) >= it.ricochetAmount) HostsWord.EndFlight(it);
            return true;
        }

        // -- What a wall shows ------------------------------------------------------------------

        /// <summary>A shot meets a wall (WallContacts). True: the host's word has just shown that here, and the game has nothing more to do there.</summary>
        internal static bool WasShown(Projectile it, Collider2D wall)
        {
            if (_flights.Count == 0 || it is WaterBounceProjectile || !(Of(it) is Flight flight)) return false;
            Vector2 at = it.transform.position;
            if (IsGuest && Time.time - flight.ShownTime < JustPutSec && Vector2.Distance(at, flight.ShownAt) < FlightLog.Near) return true;
            flight.SparkAt = at;
            flight.SparkTime = Time.time;
            flight.TurnsAtWall = !it.boomerangReturning;
            flight.Log.Walls++;
            // A thing with a wall inside, as a tree: PropSync says that.
            if (NetManager.IsHost && EndsAtWalls(it) && wall.GetComponentInParent<Destructible>() == null)
            {
                var word = Word(flight, 0, null, WayOf(it));
                word.EnemyId = Rebound.AtWall;
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
            }
            return false;
        }

        private static bool EndsAtWalls(Projectile it) => !it.goThroughWalls && !(it is WaterBounceProjectile) && Array.IndexOf(Chains, it.GetType()) >= 0
            && !(it is ThunderOrbProjectile orb && HasBurst(orb));

        private static void TellTurn(Flight flight, byte way)
        {
            if (!NetManager.IsHost) return;
            var word = Word(flight, 0, null, way);
            if (flight.TurnsAtWall) word.EnemyId = Rebound.AtWall;
            flight.TurnsAtWall = false;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
        }

        private static bool HasStruck(Flight flight, Rebound word) =>
            FlightEnd.StruckItself(flight.SparkAt.x - word.X, flight.SparkAt.y - word.Y, Time.time - flight.SparkTime);

        // The host's boomerang, or arrow with a second target, turned at a wall.
        private static void TurnedAtWall(Flight flight, Rebound word)
        {
            if (flight.It is FlameReturner fire && QuickArc(fire)) // as in its HandleWallCollision
            {
                QuickArc(fire) = false;
                ReturnBias(fire) = 10f;
            }
            if (HasStruck(flight, word)) return;
            ShowWall(flight, new Vector2(word.X, word.Y), new Vector2(word.X, word.Y));
        }

        // The host's shot ended at a wall, or the thunder orb burst there.
        private static void EndedAtWall(Flight flight, Rebound word)
        {
            var it = flight.It;
            var orb = it as ThunderOrbProjectile;
            bool isOrb = it is ThunderOrbProjectile;
            // An orb can go on from a wall, so where it was counts. The others are over at any wall, but one that this one met after a touch that the host's never had was another one.
            bool struck = isOrb ? HasStruck(flight, word) : flight.SparkTime > float.MinValue && !(IsStraight(it) && flight.Log.Waits);
            bool over = it == null || it.flagForReset || flight.Rests || flight.Ended || isOrb && OrbIsOver(orb!);
            if (!FlightEnd.ShowsWall(struck, over, flight.Log.Waits || flight.Log.WentBack > 0))
            {
                flight.HostIsOver = !isOrb; // whom it touches from now on, the host's never did
                return;
            }
            Vector2 at = new Vector2(word.X, word.Y);
            Heading.Read(word.Way, out float x, out float y);
            ThrottledLog.Info("rebound", $"[Rebound] The host's {flight.It.GetType().Name} ended at a wall at ({at.x:F1}, {at.y:F1}), shown here too", burst: 5);
            flight.Over = true;
            if (it != null) Place(it, word);
            if (isOrb)
            {
                flight.ShownAt = at;
                flight.ShownTime = Time.time;
                flight.Log.Walls++;
                if (!HasShownIt(flight, word))
                {
                    HasBurst(orb!) = false;
                    Burst.Invoke(it, new object[] { at });
                }
                ExplodesAt(it, at);
            }
            else ShowWall(flight, at, at + flight.Nose * new Vector2(x, y));
            if (it != null) it.ResetProjectile();
        }

        private static void ShowWall(Flight flight, Vector2 at, Vector2 spark)
        {
            var it = flight.It;
            flight.ShownAt = at;
            flight.ShownTime = Time.time;
            StruckWallAt(it, spark);
            if (!string.IsNullOrEmpty(it.impactAudioID)) SoundManager.PlayAudioWithDistance(it.impactAudioID, at, null, 24f, -1f, 1f, false);
            flight.Log.Walls++;
        }

        // What the game shows as a shot meets a wall: the spark, and with the relic for that an explosion where the shot is.
        internal static void StruckWallAt(Projectile? it, Vector2 at)
        {
            PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle(HitSparkType.Small, at, at, null, null, 0f);
            ExplodesAt(it, at);
        }

        private static void ExplodesAt(Projectile? it, Vector2 at)
        {
            if (it == null || Projectile.globalProjectileWallCollisionEvents == null) return;
            var place = it.transform.position;
            it.transform.position = new Vector3(at.x, at.y, place.z);
            try { Projectile.globalProjectileWallCollisionEvents.Invoke(it); }
            finally { it.transform.position = place; }
        }

        private static Flight? OfAttack(Attack attack)
        {
            foreach (var flight in _flights)
                if (flight.It != null && ReferenceEquals(flight.It.attackBox, attack)) return flight;
            return null;
        }

        // As Rebound.Whom. Null: nobody whom the screens share.
        private static int? KeyOf(Entity target) =>
            target is Player || target.GetComponent<EnemyNetId>() != null ? WhomOf(target).Whom : (int?)null;

        private static Before Now(Projectile it)
        {
            Vector2 speed = it.rigidbody2D.velocity;
            return new Before
            {
                // The water shot is not driven by its moveVector, see FlyOn.
                Way = it is WaterBounceProjectile ? Heading.Of(speed.x, speed.y) : WayOf(it),
                At = it.transform.position, Since = Time.time,
                Until = Time.time + ChaosStopwatch.GetRemainingTime(it.flyStopwatchID),
                Count = Count(it), Hit = it.TargetsHitList.ToArray(), OnItsWay = it is VoltSplinterProjectile splinter && HasHit(splinter),
                Speed = it.moveSpeed, FlyTime = it.flyTime,
                HasHit = it is ShockDart dart ? DartHasHit(dart) : it is ShockSpear spear && SpearHasHit(spear),
                Last = it is ShockSpear last ? SpearsLast(last) : null, LastAt = it is ShockSpear there ? SpearsPlace(there) : Vector2.zero,
                NoReflect = it.ignoreReflect, NoNegate = it.ignoreNegate, NoCollisions = it.ignoreProjectileCollisions,
#if DEBUG
                Walls = WallsStop(it)
#endif
            };
        }

        // What a touch made of it, taken back. The game makes a dart faster at its first touch, for a shorter time, the spear faster, unseen, stronger and free of walls. That stayed when the
        // touch was refused: a dart ended up to 3.4 units further on than the host's (spells-lightning 2026-12-30_13-36-15, 248.6 s).
        // coverage/goes-back.tsv has all that a touch changes; PatchCheck reads the game for it.
        private static void IsAsBefore(Projectile it, Before was)
        {
            it.moveSpeed = was.Speed;
            it.flyTime = was.FlyTime;
            Count(it) = was.Count;
            it.flagForReset = false;
            it.TargetsHitList.Clear();
            it.TargetsHitList.AddRange(was.Hit);
            if (it is ShockDart dart) DartHasHit(dart) = was.HasHit;
            if (!(it is ShockSpear spear)) return;
            SpearsLast(spear) = was.Last;
            SpearsPlace(spear) = was.LastAt;
            if (was.HasHit || !SpearHasHit(spear)) return;
            SpearHasHit(spear) = false;
            SetMode.Invoke(spear, new object[] { "Flying" });
            spear.ignoreReflect = was.NoReflect;
            spear.ignoreNegate = was.NoNegate;
            spear.ignoreProjectileCollisions = was.NoCollisions;
            if (spear.projectileLight != null) spear.projectileLight.SetActive(true);
            if (SpearsGlow(spear) is ParticleEffect glow && glow != null && spear.wallCollider != null) // as in its Start
            {
                // Stop has taken this away: the glow goes out once the spear is gone. Without it, it lay there until the next floor (rebound-3 2026-12-31_03-39-21, up to 99 s).
                glow.reqFollowTrans = true;
                glow.Play(10f, spear.wallCollider.transform.position, null, null, spear.wallCollider.transform, null, 0f, true);
            }
            if (!SpearIsStronger(spear)) return;
            SpearIsStronger(spear) = false;
            if (spear.attackBox != null) spear.attackBox.ChangeAttackInfoLevel(SpearsLevel(spear) - 1);
        }

        // It used to end here. But the host's flies on, a splinter around its wizard for up to 3.75 s, and what that one touched next was not shown
        // (rebound 2026-12-27 23-51-12, 225.2 s). Now it goes on as before that touch and touches nobody by itself until the host's word.
        private static void GoesBack(Flight flight)
        {
            var it = flight.It;
#if DEBUG
            string wallsWere = $"over {flight.Over}, resting {flight.Rests}, walls {WallsStop(it)}";
#endif
            Wake(flight);
            bool known = flight.Befores.TryGetValue(flight.Log.FirstRefused, out var was);
            flight.Befores.Clear();
            flight.WasOnItsWay = null;
            float left = known ? was.Until - Time.time : 0f;
            ThrottledLog.Info("rebound", $"[Rebound] A {it.GetType().Name} touched somebody here only, {(left > 0f ? "it goes back" : "it ends")}", burst: 5);
            if (known) IsAsBefore(it, was);
            if (known && IsStraight(it)) FliesAsBefore(it, was);
#if DEBUG
            if (known)
            {
                flight.Log.IsBack(it.moveSpeed, WallsStop(it));
                if (!WallsStop(it))
                    Plugin.Log.LogWarning($"[Rebound] {it.name} {flight.Id} flies on through walls: before its touch they stopped it: {was.Walls}; as the touch was refused: {wallsWere}; "
                        + $"{it.wallCollider.name} active {it.wallCollider.gameObject.activeInHierarchy}, enabled {it.wallCollider.enabled}, touched {Time.time - was.Since:0.000} s ago, had {left:0.000} s left, frame {Time.deltaTime * 1000f:0} ms");
            }
#endif
            if (left <= 0f)
            {
                if (known && AwaitsItsEnd(flight))
                {
                    flight.Log.WentBack++;
                    flight.Rests = true;
                    Rest(flight);
                    return;
                }
                flight.Over = true; // no word is awaited any more
                it.ResetProjectile();
                return;
            }
            flight.Log.WentBack++;
            ChaosStopwatch.Refresh(it.flyStopwatchID, left);
            if (it is VoltSplinterProjectile splinter)
            {
                HasHit(splinter) = was.OnItsWay;
                Orbits(splinter) = false; // it flies home first
            }
            FlyOn(it, was.Way);
        }

        // The touch of a friend's dart is refused after a tenth of a second, and it can have been right: the host's touched that one 0.145 s later and ended there. The guest's had flown past and was over
        // 12 ms before that word came, 1.9 units further on (spells-lightning 2026-12-30_13-36-15, 252.4 s). The host tells of every end of a dart or spear. So one that went back, and has not
        // heard of its host's since, waits unseen for that word when its time is up, and is over there.
        private static bool AwaitsItsEnd(Flight flight)
        {
            if (flight.EndShown) return HeardTime < flight.EndUntil;
            if (!IsFriends(flight.It) || !flight.Log.Lost || flight.HostIsOver) return false; // the own one has waited long enough by then
            if (flight.EndUntil == 0f) flight.EndUntil = Deadline;
            return HeardTime < flight.EndUntil;
        }

        // Guest: the word about its touch is late, so most likely the host's did not touch that one and is still on its way around its wizard. Then this one flies there too.
        private static void TurnsHome(Flight flight, VoltSplinterProjectile it)
        {
            if (flight.Rests || flight.Ended || flight.Over || flight.WasOnItsWay != null || !HasHit(it)) return;
            int late = flight.Log.FirstLate(HeardTime);
            if (late == 0 || !flight.Befores.TryGetValue(late, out var was) || was.OnItsWay) return;
            flight.WasOnItsWay = Now(it);
            HasHit(it) = false;
            Orbits(it) = false; // it flies home first
        }

        // The word came after all.
        private static void IsOnItsWayAgain(Flight flight, VoltSplinterProjectile it)
        {
            if (flight.WasOnItsWay is not Before was || flight.Log.FirstLate(HeardTime) > 0) return;
            flight.WasOnItsWay = null;
            HasHit(it) = true;
            Orbits(it) = false;
            FliesAsBefore(it, was);
            FlyOn(it, was.Way);
        }

        // Where it would be by now without that touch, but not behind a wall: it meets that one by itself then.
        private static void FliesAsBefore(Projectile it, Before was)
        {
            Heading.Read(was.Way, out float x, out float y);
            var way = new Vector2(x, y);
            float far = FlightLog.FlownSince(it.moveSpeed, was.Since, was.Until, Time.time);
            var wall = Physics2D.Raycast(was.At, way, far + SinceTheWall, ChaosCollisions.layerAllWallAndObst);
            if (wall.collider != null) far = Mathf.Min(far, Mathf.Max(0f, wall.distance - 1f));
            Vector2 at = was.At + far * way;
            it.transform.position = new Vector3(at.x, at.y, it.transform.position.z);
        }

        // A touch can be the last: the fifth of a splinter. It was over then on the guest. But the host's had touched the other knight, and that word came to
        // one that was gone (rebound 2026-12-28_09-20-17, two of twelve splinters). So its end waits for the host's word about that touch: until then it
        // lies there unseen and touches nobody. If the word is the same it ends as always, a round trip later at most. The blow itself shows at once.
        private static bool MayEnd(Projectile __instance)
        {
            if (_flights.Count == 0 || !(Of(__instance) is Flight flight)) return true;
            if (NetManager.IsHost)
            {
#if DEBUG
                flight.Log.EndedAt(__instance.transform.position.x, __instance.transform.position.y, Count(__instance), __instance.ricochetAmount);
#endif
                if (flight.End != null)
                {
                    byte wall = WallAtEnd(__instance);
                    var word = Word(flight, 0, null, wall);
                    if (wall == 0 && Time.time - flight.SparkTime < JustPutSec) word.EnemyId = Rebound.Spark;
                    NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
                }
                // A wall has been told already, and the last touch is told as such. Else its time was up: a guest's may have gone another way.
                // Not a thunder archer's bolt: it goes on to nobody, and whom it hits PropSync tells. This word took the guest's away while it still lay on the bow.
                else if (IsStraight(__instance) && __instance.parentEntity is Player && !flight.Told && flight.SparkTime == float.MinValue && Count(__instance) < __instance.ricochetAmount) TellGone(flight);
                flight.Told = true;
                flight.End = null;
                return true;
            }
            if (flight.EndShown)
            {
                if ((flight.Over || !IsGuest) && !flight.Unseen) GoesUnseen(flight);
                return false;
            }
#if DEBUG
            if (flight.Unseen) flight.Log.EndedAgain++;
#endif
            if (_applying || !IsGuest || flight.Over)
            {
#if DEBUG
                flight.Log.EndedAt(__instance.transform.position.x, __instance.transform.position.y, Count(__instance), __instance.ricochetAmount);
#endif
                return true;
            }
            if (flight.Rests) return false;
            if (__instance.destroyOnDisable && FlightEnd.WaitsForWord(IsStraight(__instance) && IsGuest && __instance.parentEntity is Player, flight.Touching || flight.Ended || flight.Log.Waits, flight.Log.Lost,
                flight.HostIsOver || flight.SparkTime > float.MinValue || __instance.flagForReset, Count(__instance) < __instance.ricochetAmount))
            {
                ShowsItsEnd(flight);
                return false;
            }
            if (!flight.Touching && !flight.Log.Waits && flight.SparkTime == float.MinValue && AwaitsItsEnd(flight))
            {
                flight.Rests = true;
                return false;
            }
            if (flight.End != null)
            {
                if (flight.End.MayEnd(FlightEnd.WaitsUntil(Deadline, Time.time, flight.Born, __instance.flyTime)))
                {
                    EndsThere(flight);
                    return true;
                }
                flight.RestUntil = Mathf.Max(flight.RestUntil, flight.Born + __instance.flyTime);
                flight.Rests = true;
                return false;
            }
            if (!flight.Touching && (!(flight.Ended || IsStraight(__instance)) || !flight.Log.Waits))
            {
#if DEBUG
                flight.Log.EndedAt(__instance.transform.position.x, __instance.transform.position.y, Count(__instance), __instance.ricochetAmount);
#endif
                return true;
            }
            flight.Rests = true;
            return false;
        }

        private static readonly AccessTools.FieldRef<Projectile, int> LifeOf = AccessTools.FieldRefAccess<Projectile, int>("lifeStopwatchID");
        private static readonly AccessTools.FieldRef<ShockDart, ParticleSystem?> GlowOf = AccessTools.FieldRefAccess<ShockDart, ParticleSystem?>("lightPartSys");
        private static bool IsOwn(Projectile it) => IsGuest && it.parentEntity is Player wizard && wizard.playerID == NetManager.OwnSlot;

        // The own dart is ahead of the host's word. The host's touched a wizard 1.5 units before the end of its flight, turned and flew on; the guest's had passed that place, and was over when the
        // word came (rebound-1 2026-12-30_19-01-29, 7.3 units along). The host tells of every end of a dart or spear, so this one waits for that word. Its end is seen and heard at once, as always
        // (as in ShockDart and ShockSpear.ResetProjectile), and it waits unseen. If the word is that it touched somebody, it flies on from there.
        // A friend's as well: the host's came to an icicle in its last step, which gives it its whole time anew, and the guest's was gone when that word came (rebound-1 2026-12-31_03-15-03).
        private static void ShowsItsEnd(Flight flight)
        {
            var it = flight.It;
            flight.EndShown = flight.Rests = true;
            flight.EndUntil = Deadline;
            Vector3 at = it.transform.position;
#if DEBUG
            flight.Log.EndedAt(at.x, at.y);
#endif
            if (it is ShockDart dart)
            {
                if (GlowOf(dart) != null)
                {
                    flight.Glow = GlowOf(dart)!;
                    flight.GlowAt = flight.Glow.transform.localPosition;
                    flight.Glow.Stop();
                    flight.Glow.transform.SetParent(null);
                }
                PoolManager.GetPoolItem<ParticleEffect>("LightningHitEffect").Emit(5, at, null, null, 0f, null);
                SoundManager.PlayWithDistAndSPR("LightningBurst", at, 1.25f);
            }
            else
            {
                PoolManager.GetPoolItem<ParticleEffect>("LightningHitEffect").Emit(20, at, null, null, 0f, null);
                SoundManager.PlayAudioWithDistance("IonSpike", (Vector2)at, null, 24f, -1f, 1f, false);
            }
            Rest(flight);
        }

        // The host's is over too, or its word is missed. What the end shows has been shown.
        private static void GoesUnseen(Flight flight)
        {
            var it = flight.It;
            // EndShown stays: Unity takes it away only after the frame. Its own Update can still come before that, finds its time over and ends it once more; the burst was then seen a second
            // time, where the host's word had put it (spells-lightning 2026-12-31_03-29-32, 63.2 s: three of five darts).
            flight.Unseen = true;
            flight.Over = true;
            ChaosStopwatch.Stop(it.flyStopwatchID);
            ChaosStopwatch.Stop(LifeOf(it));
            if (flight.Glow != null) UnityEngine.Object.Destroy(flight.Glow.gameObject, 0.25f);
            UnityEngine.Object.Destroy(it.gameObject);
        }

        private static void EndsThere(Flight flight)
        {
            flight.Over = true;
            flight.It.transform.position = new Vector3(flight.End!.X, flight.End.Y, flight.It.transform.position.z);
            if (flight.EndWall == 0)
            {
                flight.Looks.Drop(); // the host's struck nothing there
                // The last wall is counted, with its spark, up to a step before the shot can bounce off it, and the shot is over then: no splash, only that spark.
                if (flight.EndSpark && !FlightEnd.StruckItself(flight.SparkAt.x - flight.End.X, flight.SparkAt.y - flight.End.Y, Time.time - flight.SparkTime))
                    StruckWallAt(flight.It, flight.It.transform.position);
                flight.EndSpark = false;
                return;
            }
            byte way = flight.EndWall;
            flight.EndWall = 0;
            bool itself = FlightEnd.StruckItself(flight.StruckAt.x - flight.End.X, flight.StruckAt.y - flight.End.Y, Time.time - flight.StruckTime, flight.Looks.Count > 0);
            flight.Looks.End(itself);
            if (!itself) SplashAtTheEnd(flight.It, way);
        }

        // Host: the wall that ended it was struck in this very step. The game ends it before HasBounced runs, so no word about a bounce goes out.
        private static byte WallAtEnd(Projectile it)
        {
            if (!(it is WaterBounceProjectile water) || !_bounced.Contains(it)) return 0;
            // A crate or an icicle: the game sets impactPoint only at a wall.
            Vector2 towards = (Of(it)?.Thing is Vector2 thing ? thing : ImpactPoint(water)) - (Vector2)it.transform.position;
            return Heading.Of(towards.x, towards.y);
        }

        // The word ends the guest's copy as it comes by that place, a little before it would have struck the wall, and splash, spark and sound were missing
        // (spells-water 2026-12-29_02-07-45, 232.0 s).
        private static void SplashAtTheEnd(Projectile it, byte way)
        {
            Heading.Read(way, out float x, out float y);
            var towards = new Vector2(x, y);
            Vector2 at = it.transform.position;
            var wall = Physics2D.Raycast(at, towards, SinceTheWall, ChaosCollisions.layerAllWallAndObst);
            Splash.Invoke(it, new object[] { wall.collider != null ? wall.point : at + OffTheWall * towards, towards }); // the flight is over: not held (LooksWait)
            if (wall.collider != null && wall.collider.GetComponentInParent<Destructible>() != null)
                PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle(HitSparkType.Small, at, at, null, null, 0f);
            else StruckWallAt(it, at);
        }

        // The host's word that a water shot is over, and where. The same word as that of a boomerang that turned, which a water shot never does.
        private static void ToldEnd(Flight flight, Rebound turn)
        {
            if (!flight.End!.IsTold)
            {
                flight.EndWall = turn.Way;
                flight.EndSpark = turn.IsSpark;
            }
            flight.End.Told(turn.X, turn.Y, Time.time);
            if (flight.Rests) EndNow(flight);
        }

        private static void EndNow(Flight flight)
        {
            EndsThere(flight);
            flight.It.ResetProjectile();
        }

        private static void Rest(Flight flight)
        {
            if (flight.It.rigidbody2D != null) flight.It.rigidbody2D.simulated = false;
            foreach (var part in flight.It.GetComponentsInChildren<Component>())
                switch (part)
                {
                    case Renderer look when look.enabled:
                        look.enabled = false;
                        flight.Hidden.Add(look);
                        break;
                    case Light light when light.enabled:
                        light.enabled = false;
                        flight.Hidden.Add(light);
                        break;
                }
        }

        private static void Wake(Flight flight)
        {
            flight.Ended = false;
            flight.End?.GoesOn();
            if (!flight.Rests) return;
            flight.Rests = false;
            var it = flight.It;
            if (flight.EndShown)
            {
                flight.EndShown = false;
                flight.EndUntil = 0f;
#if DEBUG
                flight.Log.FlewOn++;
#endif
                if (flight.Glow != null)
                {
                    flight.Glow.transform.SetParent(it.transform);
                    flight.Glow.transform.localPosition = flight.GlowAt;
                    flight.Glow.Play();
                    flight.Glow = null;
                }
            }
            if (it.rigidbody2D != null) it.rigidbody2D.simulated = true;
            foreach (var part in flight.Hidden)
                if (part is Renderer look) look.enabled = true;
                else if (part is Light light) light.enabled = true;
            flight.Hidden.Clear();
            it.flagForReset = false;
            float left = flight.RestUntil - Time.time;
            if (left > 0f) ChaosStopwatch.Refresh(it.flyStopwatchID, left);
        }

        /// <summary>The cast that it belongs to never was (ShotTakeBack): it need not wait for a word.</summary>
        internal static void LetGo(Projectile it)
        {
            if (Of(it) is Flight flight) flight.Over = true;
        }

        // The spear's lightning from the one it touched before. The game calls it apart from the touch, for the same hit, and right after it: by then
        // that one counts as touched. Until package LIGHTNING2 the guest's first spark was refused for that, and the second one was only the
        // first: no lightning from the one to the other (spells-lightning 2026-12-28_08-04-12, 97.2 s).
        private static bool Sparks(ShockSpear __instance, Entity __0)
        {
            if (__0 == null || !(Of(__instance) is Flight flight)) return true;
            int? whom = KeyOf(__0);
            if (!_applying && !(whom is int own && flight.Log.SparksFor(own)) && !MayCount(flight, __0)) return false;
            if (whom != null && __instance.ricochetAmount > 0) flight.Log.Sparks++;
            return true;
        }

        private static byte _nth;

        private static void Touched(Projectile __instance, KeyValuePair<Flight, Entity>? __state)
        {
            if (__state == null) return;
            var flight = __state.Value.Key;
            var target = __state.Value.Value;
            if (__instance is ThunderOrbProjectile && ChaosStopwatch.Check(__instance.flyStopwatchID))
            {
                flight.MetSomething = true;
                flight.LastTouchTold = !(target is Destructible);
            }
            bool home = GoesHome(__instance, _nth);
            byte way = home ? (byte)0 : WayOf(__instance);
            flight.Log.Rolled = __instance is ShockDart && __instance.nextTargetInfo == null; // no other shot rolls its way on; off a thing too
            if (target is Destructible)
            {
                // Its body can meet the thing in the same step: once for both.
                if (__instance is WaterBounceProjectile)
                {
                    Bounces(__instance);
                    flight.Thing = target.hurtBoxTransform != null ? target.hurtBoxTransform.position : target.transform.position;
                }
                else if (home || GoesOn(__instance)) TellBounce(flight, way);
                return;
            }
            var touch = Word(flight, _nth, target, way);
            if (flight.Log.IsTooSoon(touch.Whom, Time.time)) flight.Log.TooSoon++;
            flight.Log.Touched(_nth, touch.Whom, way, DeadlineOf(flight), Late);
            flight.Log.Struck(touch.Whom, Time.time);
            flight.Log.Touches++;
            flight.Touching = false;
            flight.Ended = IsGuest && (__instance.flagForReset || ChaosStopwatch.Check(__instance.flyStopwatchID));
            if (NetManager.IsHost) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(touch));
        }

        // A splinter that has just touched its nth one and found nobody to go on to.
        private static bool GoesHome(Projectile it, int nth) => it is VoltSplinterProjectile splinter && !HasHit(splinter) && !it.flagForReset && nth < it.ricochetAmount;

        /// <summary>Guest: the splinter goes on to somebody, or home to its wizard, as the host's did after the touch of this word.</summary>
        /// <param name="until">When its flight was to be over before that touch: only one that goes on gets its whole time anew.</param>
        private static void GoesAsHosts(Flight flight, VoltSplinterProjectile it, bool on, float until)
        {
            if (HasHit(it) != on)
            {
                flight.Log.Homeward++;
                float left = on ? it.flyTime : until - Time.time;
                if (left > 0f) ChaosStopwatch.Refresh(it.flyStopwatchID, left);
                else HostsWord.EndFlight(it); // it is over in its next Update
                HasHit(it) = on;
            }
            Orbits(it) = false; // it flies home first
            if (!on) it.TargetsHitList.Clear(); // as the game does then
        }

        // Guest: this one has touched another since the touch of the host's word. If that one is refused, it goes on as the host's did, not as it did itself.
        private static void WentAsHosts(Flight flight, Rebound turn)
        {
            foreach (int nth in new List<int>(flight.Befores.Keys))
            {
                var was = flight.Befores[nth];
                if (nth <= turn.Nth || was.OnItsWay == (turn.Way != 0)) continue;
                flight.Log.Homeward++;
                was.OnItsWay = turn.Way != 0;
                if (turn.Way != 0) was.Way = turn.Way;
                else if (flight.Befores.TryGetValue(turn.Nth, out var then)) was.Until = then.Until;
                if (turn.Way == 0) was.Hit = new GameObject[0];
                flight.Befores[nth] = was;
            }
        }

        private static bool GoesOn(Projectile it) => !it.flagForReset && Count(it) < it.ricochetAmount && !ChaosStopwatch.Check(it.flyStopwatchID)
            && (it.nextTargetInfo != null || !(it is VoltSplinterProjectile)); // that one goes back to its wizard

        // -- The water shot at a wall, and every shot at a thing that breaks -----------------------

        private static void Bounces(Projectile __instance)
        {
            if (!NetManager.SessionActive) return;
            if (!_bounced.Contains(__instance)) _bounced.Add(__instance);
            if (!(Of(__instance) is Flight flight)) return;
            flight.Thing = null;
            flight.StruckAt = __instance.transform.position;
            flight.StruckTime = Time.time;
            flight.SparkTime = float.MinValue;
        }

        // The game counts the wall in another callback of the same step. A shot that is over by now has not bounced.
        private static void HasBounced(Projectile __instance)
        {
            if (_bounced.Count == 0 || !_bounced.Remove(__instance)) return;
            var flight = Of(__instance);
            Vector2 speed = __instance.rigidbody2D.velocity;
            if (flight != null) TellBounce(flight, Heading.Of(speed.x, speed.y));
        }

        private static void TellBounce(Flight flight, byte way)
        {
            if (way == 0 && !(flight.It is VoltSplinterProjectile)) return;
            Vector2 at = flight.It.transform.position;
            flight.Log.Bounced(at.x, at.y, way);
            flight.Looks.Bounced(flight.Log.Bounces.Length);
            if (!NetManager.IsHost) return;
            var word = Word(flight, WireFit.Byte("bounces of a shot", flight.Log.Bounces.Length), null, way);
            word.EnemyId = WireFit.Byte("targets of a shot", Count(flight.It), Rebound.MostCounted);
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
        }

        // -- The host's word ---------------------------------------------------------------------

        private static void Tell(Flight flight, byte nth, Entity? target, byte way)
        {
            if (NetManager.IsHost) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(Word(flight, nth, target, way)));
        }

        private static Rebound Word(Flight flight, byte nth, Entity? target, byte way)
        {
            Vector2 at = flight.It.transform.position;
            var word = WhomOf(target);
            word.Flight = flight.Id;
            word.Nth = nth;
            word.X = at.x;
            word.Y = at.y;
            word.Way = way;
            return word;
        }

        private static Rebound WhomOf(Entity? target)
        {
            var wizard = target as Player;
            return new Rebound
            {
                Target = target == null ? Rebound.Nobody : wizard != null ? (byte)wizard.playerID : Rebound.Enemy,
                EnemyId = target == null || wizard != null ? (ushort)0 : (ushort)target.GetComponent<EnemyNetId>().Id
            };
        }

        private static void Tick()
        {
            for (int i = _flights.Count - 1; i >= 0; i--)
                if (_flights[i].It == null && Time.time - _flights[i].Born > ForgetSec && !_flights[i].Log.Waits) _flights.RemoveAt(i);
            if (!IsGuest) return;
            _waiting.Show(Time.time, Show, turn => Missed(turn, "unknown here"));
            foreach (var flight in _flights)
            {
                if (flight.Looks.Count > 0 && !flight.Rests && flight.Looks.Tick(Time.time, AnswerSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f) is int shown && shown > 0 && flight.It != null)
                    ThrottledLog.Info("rebound-graze", $"[Rebound] {flight.It.name} touched a wall or a thing and was not counted as bounced: shown all the same ({shown}), it is at ({flight.It.transform.position.x:F1}, {flight.It.transform.position.y:F1}), {flight.Log.Bounces.Length} bounces", burst: 5);
                if (flight.End != null && flight.It != null && !flight.Over && !flight.Rests && flight.End.IsDue(flight.It.transform.position.x, flight.It.transform.position.y, Time.time))
                {
                    EndNow(flight);
                    continue;
                }
                if (flight.It is VoltSplinterProjectile splinter && splinter != null)
                {
#if DEBUG
                    Strays(flight, splinter);
#endif
                    TurnsHome(flight, splinter);
                }
                if (!flight.Log.IsRefused(HeardTime) || flight.It == null)
                {
                    if (!flight.Rests || flight.It == null) continue;
                    if (flight.Log.Waits || AwaitsItsEnd(flight) || flight.End != null && flight.End.Waits(HeardTime))
                    {
                        if (flight.Hidden.Count == 0) Rest(flight);
                        continue;
                    }
                    flight.Over = true;
                    flight.It.ResetProjectile();
                    continue;
                }
                // It ended in this very frame, where the host's did. Unity takes it away only after the frame, with its colliders off already, and nothing is given back to it (rebound-3 2026-12-30_20-31-15).
                if (flight.Over) continue;
                if (flight.Log.FirstRefused > 0)
                {
                    GoesBack(flight);
                    continue;
                }
                ThrottledLog.Info("rebound", $"[Rebound] A {flight.It.GetType().Name} turned here only, it ends", burst: 5);
                flight.It.ResetProjectile();
            }
        }

        private static void Missed(Rebound turn, string why) =>
            ThrottledLog.Info("rebound", $"[Rebound] The one that turned at ({turn.X:F1}, {turn.Y:F1}) is {why}", burst: 5);

        private static bool Show(Rebound turn)
        {
            if (WindShurikens.Show(turn) || SentryShots.Show(turn) || FalconTurns.Show(turn) || MissilesPast.Show(turn) || WeaponsGo.Show(turn)) return true;
            var flight = _flights.Find(f => f.Id == turn.Flight);
            if (flight == null) return false;
#if DEBUG
            if (TimeIsUpFirst && turn.Nth > 0 && flight.It is ThunderOrbProjectile early && early != null && !OrbIsOver(early))
            {
                Place(early, turn);
                early.ResetProjectile();
            }
#endif
            if (turn.IsAtWall && Array.IndexOf(Chains, flight.It.GetType()) >= 0 && !(flight.It is WaterBounceProjectile)) EndedAtWall(flight, turn);
            else if (flight.It is ThunderOrbProjectile orb && (orb == null || OrbIsOver(orb)))
            {
                if (turn.IsGone) OrbIsGone(flight, orb!, turn);
                else BurstAfterwards(flight, orb!, turn);
            }
            else if (flight.It is Arrow arrow && turn.IsGone)
            {
                if (arrow != null) ArrowIsOver(arrow);
            }
            else if (flight.It != null && turn.IsGone)
            {
                Place(flight.It, turn);
                flight.Over = true;
                flight.It.ResetProjectile();
            }
            else if (flight.It != null && flight.End != null && turn.Nth == 0) ToldEnd(flight, turn);
            else if (flight.It != null)
            {
                Show(flight, turn);
                if (turn.IsAtWall) TurnedAtWall(flight, turn);
            }
            else if (!turn.IsGone)
            {
                flight.Log.ToldAfterwards(turn);
                Missed(turn, "gone already");
            }
            return true;
        }

        // The orb of the upgraded Thunder Orb goes on from the one it touched and bursts at each. A burst is its whole blow, picture and sound: if the last one waited for
        // the host's word, every cast would strike a round trip late, for the few whose last touch was another one. So it bursts at once, and if the
        // host's touched somebody else, or went on, it bursts there too when the word comes. The orb itself is over, the game's CreateBurst needs only what it was given.
        // That is so for the own wizard's. A friend's waits for the word: AsksFirst.
        private static void BurstAfterwards(Flight flight, ThunderOrbProjectile orb, Rebound turn)
        {
#if DEBUG
            flight.Log.After.Add(turn.Whom);
#endif
            if (flight.Log.Told(turn, out _, out _) == FlightFix.Touch && !HasShownIt(flight, turn)) BurstsAt(flight, orb, turn);
        }

        private static void BurstsAt(Flight flight, ThunderOrbProjectile orb, Rebound turn)
        {
            ThrottledLog.Info("rebound", $"[Rebound] The orb is over here, it bursts at ({turn.X:F1}, {turn.Y:F1}) too", burst: 5);
            flight.Log.Afterwards++;
            HasBurst(orb) = false;
            Burst.Invoke(orb, new object[] { new Vector2(turn.X, turn.Y) });
        }

        private static void Show(Flight flight, Rebound turn)
        {
            var it = flight.It;
            var splinter = it as VoltSplinterProjectile;
            if (turn.IsBounce && turn.Way == 0 && splinter == null) return; // only a splinter goes home
            var fix = flight.Log.Told(turn, out float dx, out float dy);
            if (splinter != null) IsOnItsWayAgain(flight, splinter);
            if (splinter != null && turn.Nth > 0 && !turn.IsBounce && fix == FlightFix.None) WentAsHosts(flight, turn);
            if (turn.IsBounce) flight.Looks.Told(turn.Nth, fix != FlightFix.Bounce);
            else if (fix == FlightFix.Touch) flight.Looks.Drop(); // it flew elsewhere since
            if (flight.Rests || flight.Ended)
            {
                if (!FlightLog.Wakes(fix, turn.IsBounce)) return;
                Wake(flight);
            }
            if (fix == FlightFix.None) return;
            ThrottledLog.Info("rebound", $"[Rebound] {it.GetType().Name} {fix} at ({turn.X:F1}, {turn.Y:F1})", burst: 5);
            float until = Time.time + ChaosStopwatch.GetRemainingTime(it.flyStopwatchID);
            if (fix == FlightFix.Steer && !turn.IsBounce && flight.Befores.TryGetValue(turn.Nth, out var before)) until = before.Until;
            _applying = true;
            try
            {
                switch (fix)
                {
                    case FlightFix.Shift:
                        Move(it.transform, dx, dy);
                        // What turned with it.
                        if (it is ShockBoomerang shock && Partner(shock) != null) Move(Partner(shock)!, dx, dy);
                        if (it is SwordThrowProjectile sword && Shadow(sword) != null) Move(Shadow(sword)!.transform, dx, dy);
                        if (it is FireBoomerang) BendAsHosts(flight, turn.Way);
                        else FlyOn(it, turn.Way);
                        break;
                    case FlightFix.Turn:
                        Place(it, turn);
                        if (it is Arrow arrow) ArrowGoesOn(arrow, turn.Way);
                        else if (ShotsMeet.TakesBack(it)) HasTurned(it, true);
                        else
                        {
                            HostsWord.EndFlight(it); // it turns in its next Update
                            flight.TurnAt = turn;
#if DEBUG
                            if (LongFrameMs > 0) System.Threading.Thread.Sleep(LongFrameMs);
#endif
                        }
                        break;
                    case FlightFix.Steer when it is FireBoomerang:
                        BendAsHosts(flight, turn.Way);
                        break;
                    case FlightFix.Steer:
                        // Since its own touch, which was elsewhere if the one it struck stood elsewhere here: counted from the host's place a dart went two units too far.
                        var left = !turn.IsBounce && flight.Log.Rolled && flight.Befores.TryGetValue(turn.Nth, out var own) ? own.At
                            : turn.IsBounce ? new Vector2(flight.Log.BouncedX, flight.Log.BouncedY) : new Vector2(turn.X, turn.Y);
                        float flown = Vector2.Distance(it.transform.position, left);
                        Heading.Read(turn.Way, out float x, out float y);
                        it.transform.position = new Vector3(turn.X + x * flown, turn.Y + y * flown, it.transform.position.z);
                        if (turn.IsBounce) Count(it) = turn.EnemyId;
                        FlyOn(it, turn.Way);
                        if (splinter != null) GoesAsHosts(flight, splinter, turn.Way != 0, until);
                        break;
                    case FlightFix.Touch:
                        Place(it, turn);
                        var target = TargetOf(turn);
                        Count(it) = turn.Nth - 1;
                        it.flagForReset = false;
                        if (target != null && target.hurtBoxCollider != null)
                        {
                            flight.Log.Struck(turn.Whom, Time.time);
                            flight.MayShow = true;
                            it.HandleCollision(target.hurtBoxCollider);
                            flight.Log.Touches++;
                            flight.MetSomething |= it is ThunderOrbProjectile && ChaosStopwatch.Check(it.flyStopwatchID); // over with it, while the host's may go on
                            if (it is ShockSpear spear) spear.HandleEntityCollision(target);
                        }
                        else
                        {
                            // Gone at once as it died, like a seeker. An orb's burst is its whole blow (BurstAfterwards), and needs nobody.
                            Count(it) = turn.Nth;
                            if (it is ThunderOrbProjectile burst)
                            {
                                HasBurst(burst) = false;
                                Burst.Invoke(burst, new object[] { new Vector2(turn.X, turn.Y) });
                                HasBurst(burst) = false; // as OnRicochet: it bursts at its end too
                            }
                        }
                        FlyOn(it, turn.Way);
                        if (splinter != null && !it.flagForReset && turn.Nth < it.ricochetAmount) GoesAsHosts(flight, splinter, turn.Way != 0, until);
#if DEBUG
                        TouchedByWord?.Invoke(it, target);
#endif
                        break;
                    case FlightFix.Bounce:
                        Heading.Read(turn.Way, out float awayX, out float awayY);
                        Vector2 came = it.rigidbody2D.velocity.normalized;
                        it.transform.position = new Vector3(turn.X + awayX * OffTheWall, turn.Y + awayY * OffTheWall, it.transform.position.z);
                        Count(it) = turn.EnemyId;
                        _bounced.Remove(it);
                        flight.PutAt = it.transform.position;
                        flight.PutTime = Time.time;
                        // As the game does where they go on. The water shot has one time for its whole flight.
                        if (!(it is WaterBounceProjectile) && turn.Way != 0) ChaosStopwatch.Refresh(it.flyStopwatchID, it.flyTime);
                        FlyOn(it, turn.Way);
                        if (splinter != null) GoesAsHosts(flight, splinter, turn.Way != 0, until);
                        // The splash and its sound come with the touch, and that has not happened here: the copy was behind the host's when the word came
                        // (moments 2026-12-28_12-33-32, 239.6, 644.0 and 712.6 s, both guests).
                        if (it is WaterBounceProjectile)
                        {
                            var wall = Physics2D.Raycast(new Vector2(turn.X, turn.Y), new Vector2(-awayX, -awayY), SinceTheWall, ChaosCollisions.layerAllWallAndObst);
                            if (wall.collider != null) SplashAt(it, wall);
                            else
                            {
                                FlightLog.TowardsWall(came.x, came.y, awayX, awayY, out float wallX, out float wallY);
                                var towards = new Vector2(wallX, wallY);
                                Splash.Invoke(it, new object[] { new Vector2(turn.X, turn.Y) + OffTheWall * towards, towards });
                            }
                        }
                        break;
                }
            }
            finally { _applying = false; }
        }

        // The host's word says where the shot was at the end of that frame, up to 1.4 units from the wall on its new way. So the wall is back along it, and the splash
        // and its sound, which the game plays where the shot is, belong there (spells-water 2026-12-29_01-36-27, 92.6 and 96.8 s: 1.6 and 1.7 units beside).
        // A wall that can be struck shows a spark too, which comes with the touch.
        private static void SplashAt(Projectile it, RaycastHit2D wall)
        {
            var place = it.transform.position;
            it.transform.position = new Vector3(wall.point.x, wall.point.y, place.z);
            Splash.Invoke(it, new object[] { wall.point, -wall.normal });
            it.transform.position = place;
            if (wall.collider.GetComponentInParent<Destructible>() == null)
            {
                StruckWallAt(it, wall.point + BodyRadius * wall.normal);
                return;
            }
            var struck = wall.collider.GetComponentInParent<Health>();
            if (struck != null && struck.showHitSpark)
                PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle(HitSparkType.Small, wall.point + 0.2f * wall.normal, wall.point, null, null, 0f);
        }

        private static void Move(Transform what, float dx, float dy) => what.position += new Vector3(dx, dy, 0f);

        private static void Place(Projectile it, Rebound turn) => it.transform.position = new Vector3(turn.X, turn.Y, it.transform.position.z);

        internal static void FlyOn(Projectile it, byte way)
        {
            if (way == 0) return; // a boomerang finds its way back
            Heading.Read(way, out float x, out float y);
            it.moveVector = new Vector2(x, y);
            it.isPointedAtMoveVector = false;
            if (it.attackBox != null) it.attackBox.knockbackOverwriteVector = it.moveVector;
            it.rigidbody2D.velocity = it.moveVector * it.moveSpeed; // the water shot is not driven by its moveVector
        }

        // Also one that this touch killed: the news of its death was here first.
        private static Entity? TargetOf(Rebound turn)
        {
            if (turn.Target == Rebound.Enemy) return EnemyStateSync.EntityOrFallen(turn.EnemyId);
            var wizards = GameController.playerScripts;
            return wizards != null && turn.Target < wizards.Length ? wizards[turn.Target] : null;
        }

#if DEBUG
        // For tests: how far it has gone from its first touch that the host has not confirmed.
        private static void Strays(Flight flight, Projectile it)
        {
            if (flight.Rests || flight.Over) return;
            int late = flight.Log.FirstLate(HeardTime);
            if (late > 0 && flight.Befores.TryGetValue(late, out var was) && !was.OnItsWay) flight.Log.Strayed = Mathf.Max(flight.Log.Strayed, Vector2.Distance(was.At, it.transform.position));
        }

        /// <summary>For tests: its number, also once it is over. 0: not one of these.</summary>
        internal static int IdOf(Projectile it) => Of(it)?.Id ?? 0;

        private static bool WallsStop(Projectile it) => it.wallCollider == null || it.wallCollider.enabled;

        /// <summary>For tests: a guest's shot touches somebody at the very end of its flight.</summary>
        internal static bool TouchesAtTheEnd;

        /// <summary>For tests: a guest's orb runs out of time where the host's touched somebody, just before the word about that.</summary>
        internal static bool TimeIsUpFirst;

        /// <summary>For tests: a guest's frame lasts this much longer when it is told that a boomerang turned.</summary>
        internal static int LongFrameMs;

        /// <summary>For tests: this one has just touched somebody by the host's word.</summary>
        internal static Action<Projectile, Entity?>? TouchedByWord;

        /// <summary>For tests: this one is still in the air.</summary>
        internal static bool Flies(int id) => _flights.Exists(f => f.Id == id && f.It != null);

        /// <summary>The flights of this type that still are or were in this room, by number.</summary>
        internal static IEnumerable<KeyValuePair<int, FlightLog>> LogsOf(Type type)
        {
            foreach (var flight in _flights)
                if (flight.It is object && flight.It.GetType() == type) yield return new KeyValuePair<int, FlightLog>(flight.Id, flight.Log);
        }
#endif
    }
}
