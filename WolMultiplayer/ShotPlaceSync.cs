using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some shots end where a wizard or an enemy is at that moment. While somebody is thrown about, a tenth of a second
    // makes 3 units, so each screen saw them elsewhere:
    //   a chaos sword (the last boss's spear, UseChaosSwordSummon) sticks in somebody, and a second later its cluster falls on them;
    //   an orb of the ice boss's Water Barrage is let go at the wizard as shown, and bursts at whom it touches;
    //   the lance of a wind lancer drags the first one along and bursts at the second (last-shots 2026-12-27_16-54-07, 148.8 s:
    //   the guest's met nobody else, flew on and burst 9 units away);
    //   a thunder lancer whose piercing shock met somebody follows it with a stream of lightning from where its dash ends
    //   (enemies-thunder 2026-12-27_18-16-03: the guest's copies met nobody and showed none while the host's hurt two wizards,
    //   or made it 2.7 units short).
    //   a turret (EnemyTurret) follows a wizard until the frame in which it shoots, and each screen's shot at where it saw the wizard.
    // Now the host says where, and a guest's shot waits for that: a sword stays stuck, an orb flies through wizards and stops
    // at a wall, and so does a lance. Without the host's word it ends by itself a little later. An orb also flies past what can be broken:
    // an icicle can stand here a moment longer than on the host. If something stops it all the same, it waits as long as the host's can
    // still be flying (ground-aims 2026-12-27_19-21-58: it stopped beside the boss as it was let go, waited 0.27 s and burst there, while
    // the host's flew on and burst 9 units away).
    // The dragon of Shock Dragon rises where its flight ends, a physics step earlier or later on each screen, and comes down at somebody near
    // there: 0.3 to 3 units apart in every spells-lightning. A guest's stays up until the host's word is there. The eight of the signature come
    // down around their wizard, alike everywhere.
    // The lightning of Electric Aura strikes on a guest's screen only at the host's word, see AuraStrikes.
    // A turret's shot does not wait: the host's way is mostly here before it, and if not, the ball turns to it as soon as it comes.
    [ModFeature]
    internal static class ShotPlaceSync
    {
        private const float WaitSec = 2f;    // the news can be here before the guest's shot is so far
        private const float LanceWaitSec = 0.5f; // the lancer's next one must not take it
        private const int MostWaiting = 64;

        private sealed class Shot
        {
            public Projectile It = null!;
            public byte Number;     // as ShotPlace.Number
            public byte Touched;    // host: the wizards at whom an orb ended, a bit for each slot
            public bool IsBall;     // guest: of a turret, and the host's way was not here yet
            public ushort Enemy;    // whose lance or ball it is; of a dragon the number of the press
            public byte By = ShotPlace.Boss; // of a dragon: the wizard
            public Vector2? Place;  // guest: the host's word. A sword's cluster or a dragon falls here
            public Vector2 From;    // guest: where an orb or a ball was let go
            public int LetGoIn;     // in which picture that was
            public ShotPlace? LetGo; // guest: the host's word of an orb that is let go
            public float FliesUntil; // guest: when its flight is over at the latest
            public float WaitUntil; // guest: its end came without the host's word
            public bool AtWall;     // guest: that end was a wall. Its spark is seen once it is known where it ends
        }

        private static readonly List<Shot> _shots = new List<Shot>(); // the bosses'; oldest first
        private static readonly List<Shot> _arcana = new List<Shot>(); // guest: swords of wizards that are about to go off
        private static readonly EarlyNews<ShotPlace> _waiting = new EarlyNews<ShotPlace>(WaitSec, MostWaiting);
        private static readonly SharedSearch<ChaosSwordProjectile> _swords = new SharedSearch<ChaosSwordProjectile>(() => UnityEngine.Object.FindObjectsOfType<ChaosSwordProjectile>());
        private static byte _nextSword, _nextOrb;
        private static IceBoss? _caster; // of the last Water Barrage
        private static bool _applying;
        private static Shot? _leaves; // guest: the ball that a turret makes now, if the host's way is not here yet
        private static bool _touches; // guest: a lance has met somebody just now

        private static readonly AccessTools.FieldRef<Player.UsePiercingShock, LightningStrike?[]> Flashes =
            AccessTools.FieldRefAccess<Player.UsePiercingShock, LightningStrike?[]>("lightStrikesArr");
        private const string Shock = "ThunderLancerPiercingShock";
        private static readonly FieldInfo Strike = AccessTools.Field(typeof(ThunderLancer.ThunderLancerPiercingShockState), "currentLStrike");
        private static readonly MethodInfo Stream = AccessTools.DeclaredMethod(typeof(ThunderLancer.ThunderLancerPiercingShockState), "CreateLightStream");
        private static readonly AccessTools.FieldRef<Enemy.SkillState, Vector2> Way = AccessTools.FieldRefAccess<Enemy.SkillState, Vector2>("targetVector");

#if DEBUG
        /// <summary>Where the clusters of swords fell and the orbs and lances burst on this screen, while it is not null.</summary>
        internal static List<Vector2>? Places = null;
        /// <summary>Guest, for boss-sync: the orb with this number stops as soon as it is let go, and the word of where the host's burst
        /// is not heard before so many seconds have passed. So many did.</summary>
        internal static int StopsOrb = -1;
        internal static int Stopped;
        /// <summary>Guest, for attack-meets: the host's word of every second orb is not heard before the picture after it was let go here.</summary>
        internal static bool HearsLate;
        private const float DeafSec = 0.4f; // longer than HostsWord.PatienceSec, and less late than the 0.5 s that the comparison allows
#endif

#if DEBUG
        internal static byte BurstTouched; // the wizards that the orb touched that bursts now, for ground-aims
#endif

        [System.Diagnostics.Conditional("DEBUG")]
        private static void NotePlace(Vector2 at)
        {
#if DEBUG
            Places?.Add(at);
#endif
        }

        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> Sticks = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> Follows = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("followTarget");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, bool> WentOff = AccessTools.FieldRefAccess<ChaosSwordProjectile, bool>("detonateCompleted");
        private static readonly AccessTools.FieldRef<ChaosSwordProjectile, ChaosSwordSummon> Cluster = AccessTools.FieldRefAccess<ChaosSwordProjectile, ChaosSwordSummon>("currentCS");
        private static readonly AccessTools.FieldRef<WaterBarrage, bool> Released = AccessTools.FieldRefAccess<WaterBarrage, bool>("released");
        private static readonly AccessTools.FieldRef<Projectile, bool> Points = AccessTools.FieldRefAccess<Projectile, bool>("isPointedAtMoveVector");

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.ShotPlace, (from, data) =>
            {
                var news = ShotPlaceWire.Read(data);
                if (news.What == ShotEvent.SeekerLeaps)
                {
                    SeekerSync.ShowLeap(new Vector2(news.X, news.Y), new Vector2(news.DirX, news.DirY));
                    return;
                }
                if (news.What == ShotEvent.BossAims)
                {
                    EnemyStateSync.HearAim(news);
                    return;
                }
                if (news.IsAim)
                {
                    GroundAims.Hear(news);
                    return;
                }
                if (news.What == ShotEvent.CaltropLands)
                {
                    CaltropLanding.Hear(news);
                    return;
                }
                if (news.What == ShotEvent.WallPlaces)
                {
                    WallPlaces.Hear(news);
                    return;
                }
                if (news.What == ShotEvent.Reached)
                {
                    WallReach.Hear(news);
                    return;
                }
                if (news.What == ShotEvent.SetDown)
                {
                    SetDowns.Hear(news);
                    return;
                }
                if (news.What == ShotEvent.MinionStrikes)
                {
                    MinionStrikes.Hear(news);
                    return;
                }
                if (news.What == ShotEvent.MimicShakes)
                {
                    MimicShake.Show(news.Enemy, news.X);
                    return;
                }
                if (news.What == ShotEvent.DummyGoesHome)
                {
                    TrainingDummies.Show(news);
                    return;
                }
                if (news.What == ShotEvent.AuraStrikes)
                {
                    _strikes.Add(news, Time.time, HostsWord.PatienceSec);
                    return;
                }
                _waiting.Add(news, Time.time, news.What >= ShotEvent.LanceBursts && news.What < ShotEvent.DragonDrops ? LanceWaitSec : WaitSec);
                if (news.What == ShotEvent.SwordGoesOff) _swords.Soon();
            });
            Pump.Add(652, "places of shots", Tick); // after the touches (651), which make a sword stick
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ShotPlaceSync), name);
            yield return () =>
            {
                h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossSuperSpearState), "ExecuteSkill"), prefix: Own(nameof(SpearsBegin)));
                h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossSuperSpearState), "CreateChaosSword"), postfix: Own(nameof(SpearMade)));
                h.Patch(AccessTools.DeclaredMethod(typeof(ChaosSwordProjectile), "ResetProjectile"), prefix: Own(nameof(SwordMayEnd)));
                h.Patch(AccessTools.DeclaredMethod(typeof(ChaosSwordProjectile), "Detonate"), prefix: Own(nameof(SwordMayGoOff)), postfix: Own(nameof(SwordWentOff)));
                h.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossWaterBarrageState), "OnEnter"), prefix: Own(nameof(OrbsBegin)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.DeclaredMethod(typeof(IceBoss.IceBossWaterBarrageState), "CreateWaterBarrage"), postfix: Own(nameof(OrbMade)));
                h.Patch(AccessTools.DeclaredMethod(typeof(WaterBarrage), "Release"), prefix: Own(nameof(OrbAims)));
                h.Patch(AccessTools.DeclaredMethod(typeof(WaterBarrage), "ResetProjectile"), prefix: Own(nameof(OrbMayBurst)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleCollision"), prefix: Own(nameof(OrbTouches)));
                h.Patch(AccessTools.DeclaredMethod(typeof(WindLancer.WindLancerWindLanceState), "CreateWindLance"), postfix: Own(nameof(LanceMade)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.DeclaredMethod(typeof(WindLance), "GrabTargetOnContact"), prefix: Own(nameof(LanceMeets)), finalizer: Own(nameof(LanceMet)));
                h.Patch(AccessTools.DeclaredMethod(typeof(WindLance), "ResetProjectile"), prefix: Own(nameof(LanceMayBurst)));
                h.Patch(AccessTools.DeclaredMethod(typeof(ThunderLancer.ThunderLancerPiercingShockState), "OnTargetHit"), prefix: Own(nameof(ShockMeets)));
                h.Patch(Stream, postfix: Own(nameof(StreamMade)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePiercingShock), "CreateLightningStrike"), postfix: Own(nameof(FlashMade)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockDragon), "CreateDragon"), postfix: Own(nameof(DragonMade)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseDragonGrade), "CreateCircuit"), prefix: Own(nameof(GradeBegins)), finalizer: Own(nameof(GradeEnds)));
                h.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "Init"), postfix: Own(nameof(DragonBegins)));
                h.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "HandleWallCollision"), prefix: Own(nameof(DragonMayMeetWall)), postfix: Own(nameof(DragonMetWall)));
                h.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), "Update"), prefix: Own(nameof(DragonMayDrop)), postfix: Own(nameof(DragonDrops)));
                h.Patch(AccessTools.DeclaredMethod(typeof(EnemyTurret.TurretAttackState), "CreateProjectile"), prefix: Own(nameof(TurretShoots)), postfix: Own(nameof(BallMade)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseElectricAura), "CreateGroundShock"), prefix: Own(nameof(AuraStrikes)));
                h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseElectricAura), "OnSkillUse"), prefix: Own(nameof(AuraLooks)));
            };
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _shots.Clear();
            _arcana.Clear();
            _waiting.Clear();
            _strikes.Clear();
            _blows.Clear();
            _caster = null;
            _leaves = null;
#if DEBUG
            BurstTouched = 0;
#endif
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static Shot? Of(Projectile it) => _shots.Find(s => ReferenceEquals(s.It, it));

        private static void Add(Projectile it, byte number)
        {
            _shots.RemoveAll(s => s.It == null || ReferenceEquals(s.It, it)); // the ice boss uses its orbs again
            if (NetManager.SessionActive) _shots.Add(new Shot { It = it, Number = number });
        }

        private static void Tell(ShotEvent what, byte by, byte number, Vector2 at, ushort enemy = 0, bool atWall = false, byte state = 0) =>
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace { What = what, By = by, Number = number, Enemy = enemy, X = at.x, Y = at.y, AtWall = atWall, State = state }));

        private static bool IsAtWall(Projectile shot) => ReferenceEquals(WallContacts.AtWall, shot);

        // Guest: the host's burst at a wall. The game shows a spark there before (Projectile.HandleWallCollision), and what the host's word ends here never
        // came to the wall: seven orbs of a barrage burst without one (attack-meets 2026-12-28_05-09-56, 256.9 s).
        private static void SparkAtWall(Shot shot, ShotPlace news)
        {
            if (news.AtWall) SparkOf(shot);
        }

        private static void SparkOf(Shot shot)
        {
            Vector3 at = shot.It.wallCollider != null ? shot.It.wallCollider.transform.position : shot.It.transform.position;
            PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)0, at, at, null, null, 0f);
        }

        // ---- swords ----

        private static void SpearsBegin() => _nextSword = 0;

        private static void SpearMade(ChaosSwordProjectile ___currentCS, FSM ___fsm)
        {
            if (___currentCS == null) return;
            Add(___currentCS, _nextSword++);
            // The count begins anew with each throw: the number of the state tells the throws apart.
            if (Of(___currentCS) is Shot spear && EnemyStateSync.StateNumber(___fsm, out _, out byte state)) spear.Enemy = state;
        }

        // One that is stuck in somebody. In a wall every screen has it at the same place.
        private static bool Named(ChaosSwordProjectile sword, out byte by, out ushort cast, out byte number)
        {
            by = ShotPlace.Boss;
            cast = 0;
            number = 0;
            if (!Sticks(sword) || !Follows(sword) || WentOff(sword)) return false;
            var shot = Of(sword);
            if (shot == null)
            {
                if (!SwordTouchSync.IsOfArcana(sword, out by, out ushort of, out number)) return false;
                cast = of;
                return true;
            }
            cast = shot.Enemy;
            number = shot.Number;
            return true;
        }

        private static Shot StateOf(ChaosSwordProjectile sword)
        {
            var shot = Of(sword) ?? _arcana.Find(s => ReferenceEquals(s.It, sword));
            if (shot != null) return shot;
            _arcana.RemoveAll(s => s.It == null);
            _arcana.Add(shot = new Shot { It = sword });
            return shot;
        }

        private static bool SwordMayEnd(ChaosSwordProjectile __instance) => MayGoOff(__instance);

        // The game also calls it by itself, when the one it is stuck in is dead or gone.
        private static bool SwordMayGoOff(ChaosSwordProjectile __instance, out ShotPlace? __state)
        {
            __state = null;
            if (!MayGoOff(__instance)) return false;
            if (NetManager.SessionActive && Named(__instance, out byte by, out ushort cast, out byte number))
                __state = new ShotPlace { By = by, Enemy = cast, Number = number };
            return true;
        }

        private static bool MayGoOff(ChaosSwordProjectile sword)
        {
            if (!IsGuest || !Named(sword, out _, out _, out _) || ShotTakeBack.IsEnding(sword)) return true;
            var shot = StateOf(sword);
            if (shot.WaitUntil == 0f) _swords.Soon(); // the news may be here already
            return shot.Place != null || !HostsWord.IsAwaited(ref shot.WaitUntil);
        }

        private static void SwordWentOff(ChaosSwordProjectile __instance, ShotPlace? __state)
        {
            var cluster = Cluster(__instance);
            if (__state == null || !WentOff(__instance) || cluster == null) return;
            if (NetManager.IsHost) Tell(ShotEvent.SwordGoesOff, __state.Value.By, __state.Value.Number, cluster.transform.position, __state.Value.Enemy);
            else if (StateOf(__instance).Place is Vector2 at) cluster.transform.position = new Vector3(at.x, at.y, cluster.transform.position.z);
            NotePlace(cluster.transform.position);
        }

        // By owner, cast and number, which one sword has (of a wizard's casts the number comes again after 256, seconds apart at the least).
        private static bool ShowSword(ShotPlace news)
        {
            var at = new Vector2(news.X, news.Y);
            ChaosSwordProjectile? best = null;
            float least = float.MaxValue;
            foreach (var sword in _swords.Look(Time.time))
            {
                if (!Named(sword, out byte by, out ushort cast, out byte number) || !news.IsSwordOf(by, cast, number)) continue;
                float away = Vector2.Distance(sword.transform.position, at);
                if (away >= least) continue;
                least = away;
                best = sword;
            }
            if (best == null) return false;
            StateOf(best).Place = at;
            best.ResetProjectile();
            return true;
        }

        // ---- orbs ----

        private static void OrbsBegin(IceBoss ___parent)
        {
            _nextOrb = 0;
            _caster = ___parent;
            if (IsGuest) TakeRing(); // of the cast before
        }

        /// <summary>The boss does something else, so all orbs have been let go. When he falls, the game leaves the ring as it is.</summary>
        internal static bool BarrageIsOver(IceBoss boss) =>
            !(boss.fsm.currentState is IceBoss.IceBossWaterBarrageState) && !EnemyTrack.Interrupts(boss.fsm.currentStateName);

        internal static bool Circles(WaterBarrage orb) => !Released(orb);

        // Guest: whoever comes back in the middle of a barrage begins it late, and it is over before the last orbs are let go.
        // They would circle around the boss until he needs them again, and never hurt anybody.
        private static void TakeRing()
        {
            foreach (var shot in _shots.FindAll(s => s.It is WaterBarrage && s.It != null && Circles((WaterBarrage)s.It)))
            {
                shot.It.gameObject.SetActive(false);
                _shots.Remove(shot);
                // The next barrage has an orb of that number too.
                _waiting.Drop(news => (news.What == ShotEvent.OrbAims || news.What == ShotEvent.OrbBursts) && news.Number == shot.Number);
                ThrottledLog.Info("orb-ring", $"[Shots] orb {shot.Number} was not let go before the barrage was over; it is taken away", burst: 5);
            }
        }

        // A number that no orb gets is no harm, one that the pool had no orb for must be counted.
        private static void OrbMade(WaterBarrage ___currentWB)
        {
            byte number = _nextOrb++;
            if (___currentWB != null) Add(___currentWB, number);
        }

        private static void OrbAims(WaterBarrage __instance, ref Vector3 __0)
        {
            var shot = NetManager.SessionActive ? Of(__instance) : null;
            if (shot == null) return;
            Vector2 from = __instance.transform.position;
            // Each screen's ring turns by its own pictures. A wizard who stands on the ring itself is so close to the orb that a small difference there was 30 degrees of its way, and 5.5 units
            // at the wall (attack-meets-4 2027-01-01_07-51-36, 142.6 s). So the word says both from where it goes and to where.
            if (NetManager.IsHost)
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.OrbAims, By = ShotPlace.Boss, Number = shot.Number, X = __0.x, Y = __0.y, DirX = from.x, DirY = from.y }));
            else if (shot.LetGo is ShotPlace word)
            {
                __0 = new Vector3(word.X, word.Y, __0.z);
                from = new Vector2(word.DirX, word.DirY);
                __instance.rigidbody2D.position = from;
                __instance.transform.position = new Vector3(from.x, from.y, __instance.transform.position.z);
            }
            shot.From = from;
            shot.LetGoIn = Time.frameCount;
            shot.FliesUntil = Time.time + __instance.flyTime;
        }

        /// <summary>Guest: an orb that is on its way does not end at what can be broken. If the host's did, its word comes.</summary>
        internal static bool FliesPast(Projectile shot, Collider2D wall) =>
            shot is WaterBarrage orb && IsGuest && Released(orb) && Of(orb) != null && wall.GetComponentInParent<Destructible>() != null;

        private static bool OrbTouches(Projectile __instance) =>
            !(__instance is WaterBarrage orb) || !IsGuest || !Released(orb) || Of(orb) == null;

        /// <summary>Host: the game has just let this shot touch that wizard.</summary>
        internal static void NoteTouched(Projectile? it, int slot)
        {
            if (it is WaterBarrage orb && orb.flagForReset && Released(orb) && Of(orb) is Shot shot) shot.Touched = ShotPlace.WithTouch(shot.Touched, slot);
        }

        // The orbs of the great barrage burst into twelve shards. Whom the orb has touched, none of them touches for a moment (Attack.attackHistory). The guest's orb
        // touches nobody, so one shard of every ring ended at once at that wizard, with a sound and without hurting, and the host's flew on to the wall
        // (15 runs of ground-aims, 2026-12-29: within 0.04 s after 901 of 1049 rings beside the guest's wizard, on the host after 19).
        private static void NoteTouches(WaterBarrage orb, ShotPlace news)
        {
#if DEBUG
            BurstTouched = news.State;
#endif
            for (int slot = 0; slot <= 3; slot++)
                if (news.HasTouched(slot) && TargetCaughtSync.WizardAt(slot) is Player wizard) TargetCaughtSync.NoteTouch(orb, wizard);
        }

        private static bool OrbMayBurst(WaterBarrage __instance)
        {
            var shot = NetManager.SessionActive && Released(__instance) ? Of(__instance) : null;
            if (shot == null) return true;
            if (MustWait(shot)) return false;
            __instance.updateVelocity = true; // for its next use
            Vector2 at = __instance.transform.position;
            if (NetManager.IsHost) Tell(ShotEvent.OrbBursts, ShotPlace.Boss, shot.Number, at, atWall: IsAtWall(__instance), state: shot.Touched);
#if DEBUG
            if (NetManager.IsHost) BurstTouched = shot.Touched;
#endif
            NotePlace(at);
            _shots.Remove(shot);
            return true;
        }

        /// <summary>
        /// Guest: a shot that is at a wall here, and whose end the host has not told yet. The game shows the spark first and then ends the shot: the spark was
        /// where this screen's touched, and the burst 1.5 units aside, where the host's did (attack-meets-2 2026-12-29_01-03-09, 233.7 s).
        /// </summary>
        internal static bool WaitsAtWall(Projectile it)
        {
            var shot = IsGuest && !_applying && (it is WindLance || it is WaterBarrage orb && Released(orb)) ? Of(it) : null;
            if (shot == null || !MustWait(shot)) return false;
            shot.AtWall = true;
            return true;
        }

        // It stops where it is until the host says where it ends.
        private static bool MustWait(Shot shot)
        {
            if (!IsGuest || _applying) return false;
            // The host's orb can fly on, however early this one was stopped.
            if (shot.WaitUntil == 0f) shot.WaitUntil = Time.time + ShotPlaceWire.WaitSec(shot.FliesUntil - Time.time, HostsWord.PatienceSec);
            if (!HostsWord.IsAwaited(ref shot.WaitUntil)) return false;
            HostsWord.StandStill(shot.It);
            return true;
        }

        private static void Burst(Projectile shot)
        {
            _applying = true;
            try { shot.ResetProjectile(); }
            finally { _applying = false; }
        }

        private static bool ShowOrb(ShotPlace news)
        {
            bool bursts = news.What == ShotEvent.OrbBursts;
            var shot = _shots.FindLast(s => s.It != null && s.It is WaterBarrage one && s.Number == news.Number && (!bursts || Released(one)));
            if (shot == null) return false;
            var orb = (WaterBarrage)shot.It;
#if DEBUG
            if (bursts && news.Number == StopsOrb && Time.time < shot.FliesUntil - orb.flyTime + DeafSec) return false;
#endif
            if (bursts)
            {
                orb.transform.position = new Vector3(news.X, news.Y, orb.transform.position.z);
                SparkAtWall(shot, news);
                NoteTouches(orb, news); // before its shards are there
                Burst(orb);
                return true;
            }
#if DEBUG
            if (HearsLate && news.Number % 2 == 1 && (!Released(orb) || shot.LetGoIn >= Time.frameCount)) return false;
#endif
            shot.LetGo = news;
            if (!Released(orb) || shot.WaitUntil > 0f) return true;
            Vector2 at = orb.transform.position;
            if (!ShotPlaceWire.LetGo(news, shot.From.x, shot.From.y, ref at.x, ref at.y, out float wayX, out float wayY)) return true;
            shot.From = new Vector2(news.DirX, news.DirY);
            SetOnItsWay(orb, at, new Vector2(wayX, wayY));
            orb.attackBox.knockbackOverwriteVector = orb.moveVector;
            return true;
        }

        // A shot that is on its way: it goes on as if it had been let go at that place.
        private static bool TurnTo(Shot shot, Vector2 to)
        {
            var it = shot.It;
            Vector2 at = it.transform.position;
            if (!ShotPlaceWire.Turn(shot.From.x, shot.From.y, to.x, to.y, ref at.x, ref at.y, out float wayX, out float wayY)) return false;
            SetOnItsWay(it, at, new Vector2(wayX, wayY));
            return true;
        }

        private static void SetOnItsWay(Projectile it, Vector2 at, Vector2 way)
        {
            it.moveVector = way;
            Points(it) = false;
            it.rigidbody2D.position = at;
            it.transform.position = new Vector3(at.x, at.y, it.transform.position.z);
            Diagnostics.TurnRecorder.TurnedByTheWord(it);
        }

        // ---- lances ----

        private static readonly AccessTools.FieldRef<WindLance, Collider2D> Point = AccessTools.FieldRefAccess<WindLance, Collider2D>("attackCol");

        private static void LanceMade(WindLance ___currentWL, Enemy ___parent)
        {
            var id = NetManager.SessionActive && ___currentWL != null ? EnemyStateSync.IdOf(___parent.fsm) : null;
            if (id == null || id.Id < 0) return;
            _shots.RemoveAll(s => s.It is WindLance && s.Enemy == id.Id); // one that was called off
            _shots.Add(new Shot { It = ___currentWL!, Enemy = (ushort)id.Id });
        }

        // On a guest it does not end at whom it meets there.
        private static void LanceMeets() => _touches = IsGuest;
        private static void LanceMet() => _touches = false;

        private static bool LanceMayBurst(WindLance __instance)
        {
            var shot = NetManager.SessionActive ? Of(__instance) : null;
            if (shot == null) return true;
            if (IsGuest && _touches && !_applying) return false;
            if (MustWait(shot)) return false;
            Vector2 at = __instance.transform.position;
            if (NetManager.IsHost) Tell(ShotEvent.LanceBursts, ShotPlace.Boss, 0, at, shot.Enemy, IsAtWall(__instance));
            NotePlace(at);
            _shots.Remove(shot);
            return true;
        }

        private static bool ShowLance(ShotPlace news)
        {
            // Before the lancer has thrust it is not dangerous yet.
            var shot = _shots.Find(s => s.It is WindLance lance && lance != null && s.Enemy == news.Enemy && Point(lance) != null && Point(lance).enabled);
            if (shot == null) return false;
            shot.It.transform.position = new Vector3(news.X, news.Y, shot.It.transform.position.z);
            SparkAtWall(shot, news);
            Burst(shot.It);
            return true;
        }

        // ---- streams ----

        // The game decides by the touch whether the stream follows. On a guest that is the host's to say.
        private static bool ShockMeets() => !IsGuest;

        private static void StreamMade(ThunderLancer.ThunderLancerPiercingShockState __instance, Vector2 __0)
        {
            if (!NetManager.SessionActive) return;
            NotePlace(__0);
            // Its sound hangs on the first picture of an animation that is changed in the same frame: now and then it was left out, and always when
            // the stream came with the host's word.
            var strike = Strike.GetValue(__instance) as LightningStrike;
            if (strike != null) strike.playAudio = false;
            SoundManager.PlayWithDistAndSPR("Shockwave", __0, 1f);
            var id = NetManager.IsHost ? EnemyStateSync.IdOf(__instance.fsm) : null;
            if (id == null || id.Id < 0) return;
            Vector2 way = Way(__instance);
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
            {
                What = ShotEvent.StreamGoesOn, By = ShotPlace.Boss, Enemy = (ushort)id.Id, X = __0.x, Y = __0.y, DirX = way.x, DirY = way.y
            }));
        }

        // A wizard's Piercing Shock begins with the same flash, and its sound hangs on the same picture. Here the game leaves it out nearly always: it was heard at
        // 13 of 184 on kept recordings, by one player and not by the other (spells-lightning 2026-12-28_09-32-50, 44.7 s). The spell has sounds of its own.
        private static void FlashMade(Player.UsePiercingShock __instance, int __0)
        {
            if (!NetManager.SessionActive) return;
            var flash = Flashes(__instance)[__0];
            if (flash != null) flash.playAudio = false;
        }

        private static bool ShowStream(ShotPlace news)
        {
            var lancer = EnemyStateSync.EntityOrFallen(news.Enemy);
            if (lancer == null || lancer.fsm == null || !lancer.fsm.HasState(Shock)
                || !(lancer.fsm.GetState(Shock) is ThunderLancer.ThunderLancerPiercingShockState state)) return false;
            Vector2 own = Way(state);
            Way(state) = new Vector2(news.DirX, news.DirY);
            try { Stream.Invoke(state, new object[] { new Vector2(news.X, news.Y) }); }
            finally { Way(state) = own; }
            return true;
        }

        // ---- dragons ----

        private static readonly AccessTools.FieldRef<ShockDragon, bool> Rose = AccessTools.FieldRefAccess<ShockDragon, bool>("riseCompleted");
        private static readonly AccessTools.FieldRef<ShockDragon, bool> HasArrived = AccessTools.FieldRefAccess<ShockDragon, bool>("arcCompleted");
        private static readonly AccessTools.FieldRef<ShockDragon, bool> Rises = AccessTools.FieldRefAccess<ShockDragon, bool>("riseStarted");
        private static readonly AccessTools.FieldRef<ShockDragon, int> Turn = AccessTools.FieldRefAccess<ShockDragon, int>("dropStopwatchID"); // a signature's: 0.15 s after the one before it

        private static Player.UseDragonGrade? _grade; // makes its two now
        private static int _ofGrade;

        // Of a signature's eight each picks its target by itself as it comes down. Until package VERSUSMOMENTS they were left out here: the seventh went for one wizard on
        // the host and for another, 9 units away, on the guest (moments-versus 2026-12-28_23-31-32, 122.9 s).
        private static void DragonMade(Player.UseShockDragon __instance, ShockDragon ___currentSD, int __1)
        {
            bool signature = __instance.isUltimate;
            Note(___currentSD, __instance, number => signature ? ShotPlace.OfSignature(number, __1) : number);
        }

        private static void GradeBegins(Player.UseDragonGrade __instance)
        {
            _grade = __instance;
            _ofGrade = 0;
        }

        private static void GradeEnds() => _grade = null;

        private static void DragonBegins(ShockDragon __instance)
        {
            if (_grade == null) return;
            int which = _ofGrade++;
            Note(__instance, _grade, number => ShotPlace.OfDragonGrade(number, which));
        }

        private static void Note(ShockDragon dragon, Player.SkillState arcana, System.Func<byte, byte> number)
        {
            if (!NetManager.SessionActive || dragon == null) return;
            var wizard = arcana.parent;
            var cast = AttackDice.LastCast(wizard.playerID, System.Array.IndexOf(wizard.assignedSkills, arcana));
            if (!cast.IsKnown) return;
            _shots.RemoveAll(s => s.It == null); // those that were taken back
            _shots.Add(new Shot { It = dragon, By = (byte)wizard.playerID, Enemy = cast.Press, Number = number(cast.Number) });
        }

        // Guest: it waits at the end of its rise. Without the word it comes down where this screen would have it.
        private static bool DragonMayDrop(ShockDragon __instance, out Shot? __state)
        {
            __state = NetManager.SessionActive && !Rose(__instance) ? Of(__instance) : null;
            // Those of a signature come down in turn. The host's has: no turn is left to wait for.
            if (__state != null && IsGuest && __state.Place != null && Rises(__instance) && Turn(__instance) != 0) ChaosStopwatch.Stop(Turn(__instance));
            if (__state == null || !IsGuest || __state.Place != null || !Rises(__instance)
                || !ChaosStopwatch.Check(Turn(__instance)) || !Chaos.AnimatorExtensions.AnimationExtension.AnimPlayed(__instance.anim, 1f)) return true;
            // One that touches a wall in its first turn rises there, any later one goes through the walls. Thrown a hand's breadth beside the host's, the own one
            // touched and the host's flew on: its word came long after the usual wait, and the own dragon struck 0.9 s before the host's, elsewhere (moments-random
            // 2026-12-28_23-41-47, 87.1 s). So such a one waits for as long as the whole flight takes.
            float longer = MetAWall(__instance) ? Turns(__instance) * TurnLength(__instance) / Mathf.Max(1f, __instance.moveSpeed) : 0f;
            return !AwaitWord.IsAwaited(ref __state.WaitUntil, Time.time, HostsWord.PatienceSec + longer, HostsWord.ReadAt) && Time.time >= __state.WaitUntil + HostsWord.Longer(Time.time - __state.WaitUntil + HostsWord.PatienceSec);
        }

        private static readonly AccessTools.FieldRef<ShockDragon, bool> MetAWall = AccessTools.FieldRefAccess<ShockDragon, bool>("useParentPosition");
        private static readonly AccessTools.FieldRef<ShockDragon, int> Turns = AccessTools.FieldRefAccess<ShockDragon, int>("arcMaxCount");
        private static readonly AccessTools.FieldRef<ShockDragon, float> TurnLength = AccessTools.FieldRefAccess<ShockDragon, float>("arcRange");

        private static void DragonDrops(ShockDragon __instance, Shot? __state)
        {
            if (__state == null || !Rose(__instance)) return;
            _shots.Remove(__state);
            Vector3 at = __instance.transform.position;
            if (NetManager.IsHost) Tell(ShotEvent.DragonDrops, __state.By, __state.Number, at, __state.Enemy);
            else if (__state.Place is Vector2 told) __instance.transform.position = at = new Vector3(told.x, told.y, at.z);
            NotePlace(at);
        }

        // Host: it rises right there, in its first turn. A guest's own, a hand's breadth beside it, passed the corner of that wall, flew on and turned; the word that the host's came down was the
        // first that it heard, and it struck 0.27 s after the host's, with a turn too many (swing-turn 2026-12-31_09-42-46, 41.7 s; six times in one run). So the wall is told as well.
        private static void DragonMetWall(ShockDragon __instance, bool __state)
        {
            if (!NetManager.SessionActive || !NetManager.IsHost || __state || !HasArrived(__instance) || !(Of(__instance) is Shot shot)) return;
            Tell(ShotEvent.DragonAtWall, shot.By, shot.Number, __instance.transform.position, shot.Enemy);
        }

        // Guest: and the other way about. A friend's dragon touched the corner on this screen alone and rose there, while the host's flew past it and turned with a blow that was never seen here
        // (swing-turn 2026-12-31_18-26-56 at 120 pictures, 89.0 s). A friend's flies as late behind the host's as the word of the wall comes, so it rises by that word and by no touch of its own.
        // The own one is ahead of every word, and rises at once.
        private static bool DragonMayMeetWall(ShockDragon __instance, out bool __state)
        {
            __state = HasArrived(__instance);
            return __state || !IsGuest || !(Of(__instance) is Shot shot) || shot.By == NetManager.OwnSlot;
        }

        // Guest: one that rises already, at a wall or at the end of its flight, is left where it is.
        private static bool ShowDragonAtWall(ShotPlace news)
        {
            if (!(_shots.Find(s => s.It is ShockDragon one && one != null && news.IsDragonOf(s.By, s.Enemy, s.Number))?.It is ShockDragon dragon)) return false;
            ThrottledLog.Info("dragon-wall", $"[Shots] The Shock Dragon of P{news.By} meets the host's wall {Vector2.Distance(dragon.transform.position, new Vector2(news.X, news.Y)):F1} units from there"
                + (HasArrived(dragon) ? ", and rises already" : ""), burst: 5);
            if (HasArrived(dragon)) return true;
            dragon.transform.position = new Vector3(news.X, news.Y, dragon.transform.position.z);
            dragon.rigidbody2D.position = new Vector2(news.X, news.Y);
            dragon.rigidbody2D.velocity = Vector2.zero;
            MetAWall(dragon) = true;
            HasArrived(dragon) = true;
            return true;
        }

        private static bool ShowDragon(ShotPlace news)
        {
            var shot = _shots.Find(s => s.It is ShockDragon dragon && dragon != null && news.IsDragonOf(s.By, s.Enemy, s.Number));
            if (shot == null) return false;
            shot.Place = new Vector2(news.X, news.Y);
            // The host's touched a wall in its first turn and has come down; this one missed that wall and flies its whole way. It rises now, or it would strike half a second
            // after the host's (moments-random 2026-12-29_14-07-22, 86.5 s).
            HasArrived((ShockDragon)shot.It) = true;
            return true;
        }

        // ---- Electric Aura ----

        // With the last blow of the basic arcana it strikes at the nearest enemy within 6 units, if there is one. That one stands right there and is thrown about by the
        // blows: a tenth of a second turned the lightning by 21 and 23 degrees (spells-lightning 2026-12-28_08-04-12, 109.4 and 114.7 s), and a guest saw it strike
        // at a knight 4.5 units away who on the host had been flung to 6.1, so nothing struck and nobody was hurt there (2026-12-29_14-41-11, 247.9 s; 07-16-56, 247.7 s).
        // So a guest never asks who is near: it strikes when the host's word is there, and only then, the own wizard too. The damage comes with the same word.
        private static readonly AuraBlows _blows = new AuraBlows();
        private static readonly EarlyNews<ShotPlace> _strikes = new EarlyNews<ShotPlace>(WaitSec, MostWaiting);
        private static readonly Action<Player.UseElectricAura, Vector2, Vector2> StrikeAt = (Action<Player.UseElectricAura, Vector2, Vector2>)Delegate.CreateDelegate(
            typeof(Action<Player.UseElectricAura, Vector2, Vector2>), AccessTools.DeclaredMethod(typeof(Player.UseElectricAura), "CreateGroundShock"));

        private static void AuraStrikes(Player.UseElectricAura __instance, Vector2 __0, Vector2 __1)
        {
            if (!NetManager.SessionActive || !NetManager.IsHost || __instance.parent == null) return;
            byte slot = (byte)__instance.parent.playerID;
            var cast = AttackDice.LastCast(slot, BasicButton);
            Tell(ShotEvent.AuraStrikes, slot, cast.Number, __1 - __0, cast.Press);
        }

        private static bool AuraLooks(Player.UseElectricAura __instance, Player.SkillState __0)
        {
            if (!IsGuest || __instance.parent == null) return true;
            if (!(__0 is Player.MeleeAttackState blow) || !blow.isBasic || blow.HitsRemaining != 0) return false;
            byte slot = (byte)__instance.parent.playerID;
            var cast = AttackDice.LastCast(slot, BasicButton);
            Vector2 at = __instance.parent.transform.position;
            _blows.Came(slot, cast.Press, cast.Number, at.x, at.y);
            return false;
        }

        private static bool ShowAura(ShotPlace news)
        {
            if (!_blows.Take(news, out float x, out float y)) return false;
            StrikeWith(news, new Vector2(x, y));
            return true;
        }

        // The blow never came here: cut off, or cast with another number. It strikes from where its wizard stands.
        private static void ShowAuraAnyway(ShotPlace news)
        {
            var wizard = GameController.playerScripts[news.By];
            if (wizard != null) StrikeWith(news, wizard.transform.position);
        }

        private static void StrikeWith(ShotPlace news, Vector2 from)
        {
            var wizard = GameController.playerScripts[news.By];
            if (wizard == null || !(Arcana(wizard) is Player.UseElectricAura aura)) return;
            StrikeAt(aura, from, from + new Vector2(news.X, news.Y));

            static Player.SkillState? Arcana(Player wizard) => wizard.skillsDict.TryGetValue(Player.UseElectricAura.staticID, out var arcana) ? arcana : null;
        }

        private const int BasicButton = 0;

        // ---- turrets ----

        private static readonly AccessTools.FieldRef<EnemyTurret, float> EyeOffset = AccessTools.FieldRefAccess<EnemyTurret, float>("eyeOffsetMultipler");

        // It aims in the same update, and gives the ball its way right after this.
        private static void TurretShoots(EnemyTurret.TurretAttackState __instance, ref Vector2 ___shootVector)
        {
            _leaves = null;
            if (!NetManager.SessionActive || !EnemyStateSync.StateNumber(__instance.fsm, out int id, out byte state) || id < 0) return;
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                    { What = ShotEvent.TurretShoots, By = ShotPlace.Boss, Number = state, Enemy = (ushort)id, X = ___shootVector.x, Y = ___shootVector.y }));
                return;
            }
            Vector2? told = null;
            _waiting.Drop(news =>
            {
                if (!news.IsBallOf(id, state)) return false;
                told = new Vector2(news.X, news.Y);
                return true;
            });
            if (told == null)
            {
                _leaves = new Shot { IsBall = true, Enemy = (ushort)id, Number = state };
                return;
            }
            ___shootVector = told.Value;
            var turret = __instance.parent;
            turret.turretIris.localPosition = told.Value * EyeOffset(turret); // the ball comes out of it
        }

        private static void BallMade(Projectile __result)
        {
            var ball = _leaves;
            _leaves = null;
            if (ball == null) return;
            _shots.RemoveAll(s => s.It == null || s.IsBall && s.Enemy == ball.Enemy); // the one before had its time
            ball.It = __result;
            ball.From = __result.transform.position;
            _shots.Add(ball);
        }

        // The word came after the ball had left: it goes on where it would be by now, had it left that way.
        private static bool ShowBall(ShotPlace news)
        {
            var shot = _shots.Find(s => s.IsBall && news.IsBallOf(s.Enemy, s.Number));
            if (shot == null) return false;
            _shots.Remove(shot);
            if (shot.It == null || !shot.It.gameObject.activeInHierarchy) return true;
            TurnTo(shot, shot.From + new Vector2(news.X, news.Y));
            return true;
        }

        private static bool ShowPlace(ShotPlace news) =>
            news.What == ShotEvent.TurretShoots ? ShowBall(news) : news.What == ShotEvent.SwordGoesOff ? ShowSword(news) : news.What == ShotEvent.LanceBursts ? ShowLance(news)
            : news.What == ShotEvent.StreamGoesOn ? ShowStream(news) : news.What == ShotEvent.DragonDrops ? ShowDragon(news)
            : news.What == ShotEvent.DragonAtWall ? ShowDragonAtWall(news) : ShowOrb(news);

        private static void Tick()
        {
            if (_strikes.Count > 0) _strikes.Show(Time.time, ShowAura, ShowAuraAnyway);
            if (_waiting.Count + _shots.Count + _arcana.Count == 0) return;
            _swords.Frame(Time.time);
            _waiting.Show(Time.time, ShowPlace, news =>
                ThrottledLog.Info("shot-place", $"[Shots] {news.What} {news.Number} of {news.By}, enemy {news.Enemy}: no such shot here", burst: 5));
            if (!IsGuest) return;
#if DEBUG
            if (StopsOrb >= 0 && _shots.Find(s => s.Number == StopsOrb && s.WaitUntil == 0f && s.It is WaterBarrage one && one != null && Released(one)) is Shot stopped)
            {
                stopped.It.ResetProjectile(); // what a wall does
                Stopped++;
            }
#endif
            if (_caster != null && BarrageIsOver(_caster))
            {
                _caster = null;
                TakeRing();
            }
            EndTheWaiting(_shots);
            EndTheWaiting(_arcana);
        }

        private static bool IsOver(Shot shot) => shot.WaitUntil > 0f && !HostsWord.IsAwaited(ref shot.WaitUntil);

        private static void EndTheWaiting(List<Shot> shots)
        {
            if (!shots.Exists(IsOver)) return;
            foreach (var shot in shots.ToArray())
            {
                if (!IsOver(shot)) continue;
                if ((shot.It is WaterBarrage || shot.It is WindLance) && shot.It != null)
                {
                    if (shot.AtWall) SparkOf(shot);
                    Burst(shot.It);
                }
                else if (shot.It is ChaosSwordProjectile sword && shot.It != null && !WentOff(sword)) sword.ResetProjectile();
                shots.Remove(shot);
            }
        }
    }
}
