using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: a ball of Current Burst that meets somebody springs back and sends lightning at them, five strikes and more, as its flight back
    // ends. In spells-lightning 2026-12-27 22-42-31 the host's met a knight in the last frames of its flight. The guest's had missed and was
    // over when the word came (ArcanaMeets), so the knight lost health there without anything to be seen. Now what the host's makes is
    // made without the ball, from where that one would be. Damage is the host's.
    // The same for four others, as far as they show something after a touch (package WATERGAP):
    //   Water Ball       the signature's bursts where it is and at each further hit; the ordinary one shows nothing but its hits, see HitLooks
    //   Boulder          it cracks at each hit
    //   Charged Arrow    a whirl of air at each hit, and the last one shakes the picture
    //   Chaos Ball       the small balls around it go for whom it met. They fly on for 0.75 s after it, so here the same ones turn back
    //   Chaos Pillar     one that meets somebody with its last blow strikes on six times and more. A guest's that had met nobody was over 40 ms before
    //                    the host's touched two enemies with it, and they lost health for 0.7 s with no pillar there (spells-chaos
    //                    2026-12-28_06-16-24, 159.4 s). The game leaves the object there for a second after its end, so it goes on in the same place
    //   Chaos Beam, Chaos Circle  the same: they lie there for a second and more after their end, and burn on
    //   Wind Falcon      dives at whom it met five times and more; the signature's calls five that do. One that had met nobody was over at the wall, and they
    //                    struck there with nothing to be seen. The signature's calls its five at a wall too, but those fly back at nobody: they go
    //   Lightning Sword  the four swords and more that it calls around whom it touched. It is there for a quarter of a second
    //   Chaos Lunge      its marks, which spark for a second and a half
    // What each of them does at its end it has done here already, at the end of its own flight, so that does not come a second time.
    [ModFeature]
    internal static class LateBursts
    {
        private const float LongestAgo = 0.3f; // and the round trip: the own ball is that much ahead of the host's
        private const float KeptSec = 10f; // longer than any round trip
        internal const float BackSpeed = 0.125f; // CurrentBurst.OnTargetHit

        private sealed class Ball
        {
            public Vector2 Back; // from where it meets somebody to where its lightning begins
            public float BackSec;
            public string Category = "", Id = "";
            public int Level, Hits;
            public bool Ultimate;
        }

        // What it would have shown had it met this one at this place. How many things that were.
        private delegate int Sequel(Vector2 at, Entity target);

        private static readonly SpentShots<Sequel> _spent = new SpentShots<Sequel>();
        private static readonly LaterList<Transform?> _later = new LaterList<Transform?>(); // null: it needs nobody

        private static AccessTools.FieldRef<CurrentBurst, Transform> Met = null!;
        private static AccessTools.FieldRef<CurrentBurst, string> Category = null!, Id = null!;
        private static AccessTools.FieldRef<CurrentBurst, int> Level = null!, Hits = null!;
        private static AccessTools.FieldRef<CurrentBurst, bool> Ultimate = null!;

        private static AccessTools.FieldRef<WaterBallProjectile, bool> WaterMet = null!, WaterFlies = null!, WaterUltimate = null!;
        private static AccessTools.FieldRef<WaterBallProjectile, int> WaterHits = null!;
        private static AccessTools.FieldRef<WaterBallProjectile, float> WaterPause = null!, WaterSlower = null!;
        private static AccessTools.FieldRef<ExplodingBoulder, bool> BoulderMet = null!, BoulderFlies = null!;
        private static AccessTools.FieldRef<ExplodingBoulder, int> BoulderHits = null!;
        private static AccessTools.FieldRef<ExplodingBoulder, float> BoulderPause = null!;
        private static AccessTools.FieldRef<WindArcherChargedArrow, bool> ArrowMet = null!;
        private static AccessTools.FieldRef<WindArcherChargedArrow, int> ArrowHits = null!;
        private static AccessTools.FieldRef<WindArcherChargedArrow, float> ArrowPause = null!;
        private static AccessTools.FieldRef<ChaosBall, bool> ChaosMet = null!, IsMain = null!, Homes = null!;
        private static AccessTools.FieldRef<ChaosBall, List<ChaosBall>?> Small = null!;
        private static System.Reflection.MethodInfo WaterBurst = null!, SetColliders = null!, GoFor = null!;
        private const float BoulderSpeed = 3f, ArrowSpeed = 5f; // once they have met somebody, in their OnTargetHit

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "late lightning", Tick); // the word is followed at 651

        private static void Patch(Harmony h)
        {
            Met = AccessTools.FieldRefAccess<CurrentBurst, Transform>("targetTrans");
            Category = AccessTools.FieldRefAccess<CurrentBurst, string>("skillCat");
            Id = AccessTools.FieldRefAccess<CurrentBurst, string>("skillID");
            Level = AccessTools.FieldRefAccess<CurrentBurst, int>("skillLv");
            Hits = AccessTools.FieldRefAccess<CurrentBurst, int>("hitCount");
            Ultimate = AccessTools.FieldRefAccess<CurrentBurst, bool>("skillUlt");
            WaterMet = AccessTools.FieldRefAccess<WaterBallProjectile, bool>("targetHit");
            WaterFlies = AccessTools.FieldRefAccess<WaterBallProjectile, bool>("released");
            WaterUltimate = AccessTools.FieldRefAccess<WaterBallProjectile, bool>("isUltimate");
            WaterHits = AccessTools.FieldRefAccess<WaterBallProjectile, int>("currentCharge");
            WaterPause = AccessTools.FieldRefAccess<WaterBallProjectile, float>("hitDelay");
            WaterSlower = AccessTools.FieldRefAccess<WaterBallProjectile, float>("slowDownMultiplier");
            BoulderMet = AccessTools.FieldRefAccess<ExplodingBoulder, bool>("targetHit");
            BoulderFlies = AccessTools.FieldRefAccess<ExplodingBoulder, bool>("released");
            BoulderHits = AccessTools.FieldRefAccess<ExplodingBoulder, int>("currentCharge");
            BoulderPause = AccessTools.FieldRefAccess<ExplodingBoulder, float>("hitDelay");
            ArrowMet = AccessTools.FieldRefAccess<WindArcherChargedArrow, bool>("targetHit");
            ArrowHits = AccessTools.FieldRefAccess<WindArcherChargedArrow, int>("hitCount");
            ArrowPause = AccessTools.FieldRefAccess<WindArcherChargedArrow, float>("hitDelay");
            ChaosMet = AccessTools.FieldRefAccess<ChaosBall, bool>("targetHit");
            IsMain = AccessTools.FieldRefAccess<ChaosBall, bool>("isMain");
            Homes = AccessTools.FieldRefAccess<ChaosBall, bool>("homingStarted");
            Small = AccessTools.FieldRefAccess<ChaosBall, List<ChaosBall>?>("subProjList");
            WaterBurst = Method(typeof(WaterBallProjectile), "CreateWaterBurst");
            SetColliders = Method(typeof(ChaosBall), "EnableColliders");
            GoFor = Method(typeof(ChaosBall), "InitHoming");
            // A wall ends these two as a meeting does: the game marks them as having met somebody, and takes their way from them.
            h.Patch(Method(typeof(WaterBallProjectile), "HandleWallCollision"), prefix: new HarmonyMethod(typeof(LateBursts), nameof(WaterAtWall)));
            h.Patch(Method(typeof(ExplodingBoulder), "HandleWallCollision"), prefix: new HarmonyMethod(typeof(LateBursts), nameof(BoulderAtWall)));
            WaterWall = AccessTools.FieldRefAccess<WaterBallProjectile, bool>("hitWall");
            BoulderWall = AccessTools.FieldRefAccess<ExplodingBoulder, bool>("hitWall");
            Before(typeof(CurrentBurst), nameof(Ends));
            Before(typeof(WaterBallProjectile), nameof(WaterEnds));
            Before(typeof(ExplodingBoulder), nameof(BoulderEnds));
            Before(typeof(WindArcherChargedArrow), nameof(ArrowEnds));
            Before(typeof(ChaosBall), nameof(ChaosEnds));
            Before(typeof(ChaosLunge), nameof(LungeEnds));
            LungeCategory = AccessTools.FieldRefAccess<ChaosLunge, string>("skillCat");
            LungeId = AccessTools.FieldRefAccess<ChaosLunge, string>("skillID");
            LungeLevel = AccessTools.FieldRefAccess<ChaosLunge, int>("skillLv");

            PillarMet = AccessTools.FieldRefAccess<ChaosPillar, bool>("targetHit");
            PillarOver = AccessTools.FieldRefAccess<ChaosPillar, bool>("attackComplete");
            PillarPicture = AccessTools.FieldRefAccess<ChaosPillar, Animator>("anim");
            PillarSparks = AccessTools.FieldRefAccess<ChaosPillar, ParticleSystem>("chaosEmitter");
            PillarSound = Method(typeof(ChaosPillar), "HandleAudio");
            h.Patch(Method(typeof(ChaosPillar), "StopAttack"), prefix: new HarmonyMethod(typeof(LateBursts), nameof(PillarEnds)));

            BeamMet = AccessTools.FieldRefAccess<ChaosBeam, bool>("targetHit");
            BeamBurns = AccessTools.FieldRefAccess<Beam, bool>("beamActive");
            BeamWide = AccessTools.FieldRefAccess<ChaosBeam, float>("expandedWidth");
            BeamThick = AccessTools.FieldRefAccess<Beam, float>("beamThickness");
            BeamReach = AccessTools.FieldRefAccess<Beam, float>("currentMaxRange");
            BeamMost = AccessTools.FieldRefAccess<Beam, float>("maxRange");
            BeamPicture = AccessTools.FieldRefAccess<Beam, SpriteRenderer>("beamSprite");
            BeamTip = AccessTools.FieldRefAccess<Beam, Transform>("beamTipTrans");
            BeamRoot = AccessTools.FieldRefAccess<Beam, GameObject>("beamStartObj");
            BeamSparks = AccessTools.FieldRefAccess<ChaosBeam, ParticleSystem>("lightningEmitter");
            h.Patch(Method(typeof(ChaosBeam), "StopBeam"), prefix: new HarmonyMethod(typeof(LateBursts), nameof(BeamEnds)));

            CircleMet = AccessTools.FieldRefAccess<ChaosCircle, bool>("targetHit");
            CircleOver = AccessTools.FieldRefAccess<ChaosCircle, bool>("attackComplete");
            CirclePicture = AccessTools.FieldRefAccess<ChaosCircle, Animator>("anim");
            CircleSparks = AccessTools.FieldRefAccess<ChaosCircle, ParticleSystem>("chaosEmitter");
            h.Patch(Method(typeof(ChaosCircle), "HandleAudio"), prefix: new HarmonyMethod(typeof(LateBursts), nameof(CircleEnds)));

            SwordMet = AccessTools.FieldRefAccess<LightningSword, Transform?>("targetTrans");
            SwordWay = AccessTools.FieldRefAccess<LightningSword, Vector2>("atkVec");
            SwordAttack = AccessTools.FieldRefAccess<LightningSword, Attack>("attack");
            AttackOwner = AccessTools.FieldRefAccess<ComponentBase, Entity>("entityScript");
            h.Patch(Method(typeof(LightningSword), "OnDestroy"), prefix: new HarmonyMethod(typeof(LateBursts), nameof(SwordEnds)));

            void Before(Type type, string mine) => h.Patch(Method(type, "ResetProjectile"), prefix: new HarmonyMethod(typeof(LateBursts), mine));
        }

        // In a frame of their own: with those above they would be too many for one.
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () =>
            {
                FalconBlows = AccessTools.FieldRefAccess<WindFalcon, int>("maxHits");
                IsCalled = AccessTools.FieldRefAccess<WindFalcon, bool>("skipInitialAirBurst");
                var ends = new HarmonyMethod(typeof(LateBursts), nameof(FalconEnds));
                h.Patch(Method(typeof(WindFalcon), "ResetProjectile"), prefix: ends);
                h.Patch(Method(typeof(WindFalcon), "HandleWallCollision"), prefix: ends);
            };
        }

        private static AccessTools.FieldRef<ChaosPillar, bool> PillarMet = null!, PillarOver = null!;
        private static AccessTools.FieldRef<ChaosPillar, Animator> PillarPicture = null!;
        private static AccessTools.FieldRef<ChaosPillar, ParticleSystem> PillarSparks = null!;
        private static System.Reflection.MethodInfo PillarSound = null!;

        private static void PillarEnds(ChaosPillar __instance)
        {
            if (PillarMet(__instance) || !NetManager.IsConnected || NetManager.IsHost) return;
            int caster = ArcanaMeets.CasterOf(__instance);
            if (caster >= 0) PillarSpent(caster, __instance);
        }

        private static void PillarSpent(int caster, ChaosPillar pillar)
        {
            Vector2 at = pillar.transform.position;
            _spent.Add(KeyOf(Catcher.ChaosPillar, caster), at.x, at.y, 0f, 0f, Time.time, (where, target) => GoesOn(pillar, target), AttackDice.SeedOf(pillar));
        }

        // As ChaosPillar.Update when it begins to strike.
        private static int GoesOn(ChaosPillar pillar, Entity target)
        {
            if (pillar == null) return 0;
            PillarOver(pillar) = false;
            PillarPicture(pillar).Play("Burst", -1, 0f);
            var sparks = PillarSparks(pillar);
            if (sparks != null)
            {
                var emission = sparks.emission;
                emission.enabled = true;
                sparks.Play();
            }
            PillarSound.Invoke(pillar, new object[] { true });
            ArcanaMeets.MeetsByWord(Catcher.ChaosPillar, pillar, target);
            return 1;
        }

        private static AccessTools.FieldRef<ChaosBeam, bool> BeamMet = null!;
        private static AccessTools.FieldRef<Beam, bool> BeamBurns = null!;
        private static AccessTools.FieldRef<ChaosBeam, float> BeamWide = null!;
        private static AccessTools.FieldRef<Beam, float> BeamThick = null!, BeamReach = null!, BeamMost = null!;
        private static AccessTools.FieldRef<Beam, SpriteRenderer> BeamPicture = null!;
        private static AccessTools.FieldRef<Beam, Transform> BeamTip = null!;
        private static AccessTools.FieldRef<Beam, GameObject> BeamRoot = null!;
        private static AccessTools.FieldRef<ChaosBeam, ParticleSystem> BeamSparks = null!;

        private static void BeamEnds(ChaosBeam __instance)
        {
            if (BeamMet(__instance) || !NetManager.IsConnected || NetManager.IsHost) return;
            int caster = ArcanaMeets.CasterOf(__instance);
            if (caster >= 0) BeamSpent(caster, __instance);
        }

        private static void BeamSpent(int caster, ChaosBeam beam)
        {
            Vector2 at = beam.transform.position;
            _spent.Add(KeyOf(Catcher.ChaosBeam, caster), at.x, at.y, 0f, 0f, Time.time, (where, target) => BurnsOn(beam, target), AttackDice.SeedOf(beam));
        }

        // What ChaosBeam.Hide took away, given back.
        private static int BurnsOn(ChaosBeam beam, Entity target)
        {
            if (beam == null) return 0;
            BeamBurns(beam) = true;
            BeamThick(beam) = BeamWide(beam);
            BeamReach(beam) = BeamMost(beam);
            BeamPicture(beam).enabled = true;
            BeamTip(beam).gameObject.SetActive(true);
            BeamRoot(beam).SetActive(true);
            BeamSparks(beam).Play();
            ArcanaMeets.MeetsByWord(Catcher.ChaosBeam, beam, target);
            return 1;
        }

        private static AccessTools.FieldRef<ChaosCircle, bool> CircleMet = null!, CircleOver = null!;
        private static AccessTools.FieldRef<ChaosCircle, Animator> CirclePicture = null!;
        private static AccessTools.FieldRef<ChaosCircle, ParticleSystem> CircleSparks = null!;

        // The game ends it in the middle of FixedUpdate, and stops its sound just after that.
        private static void CircleEnds(ChaosCircle __instance, bool __0)
        {
            if (__0 || !CircleOver(__instance) || CircleMet(__instance) || !NetManager.IsConnected || NetManager.IsHost) return;
            int caster = ArcanaMeets.CasterOf(__instance);
            if (caster >= 0) CircleSpent(caster, __instance);
        }

        private static void CircleSpent(int caster, ChaosCircle circle)
        {
            Vector2 at = circle.transform.position;
            // The picture that dissolves begins only with the next step of the animator: this is still the one of a circle that burns.
            int picture = CirclePicture(circle).GetCurrentAnimatorStateInfo(0).shortNameHash;
            _spent.Add(KeyOf(Catcher.ChaosCircle, caster), at.x, at.y, 0f, 0f, Time.time, (where, target) => BurnsOn(circle, picture, target), AttackDice.SeedOf(circle));
        }

        private static int BurnsOn(ChaosCircle circle, int picture, Entity target)
        {
            if (circle == null) return 0;
            CircleOver(circle) = false;
            CirclePicture(circle).Play(picture, -1, 0f);
            CircleSparks(circle).Play();
            ArcanaMeets.MeetsByWord(Catcher.ChaosCircle, circle, target);
            return 1;
        }

        private static AccessTools.FieldRef<LightningSword, Transform?> SwordMet = null!;
        private static AccessTools.FieldRef<LightningSword, Vector2> SwordWay = null!;

        private static AccessTools.FieldRef<LightningSword, Attack> SwordAttack = null!;
        private static AccessTools.FieldRef<ComponentBase, Entity> AttackOwner = null!;

        private static void SwordEnds(LightningSword __instance)
        {
            if (!ReferenceEquals(SwordMet(__instance), null) || !NetManager.IsConnected || NetManager.IsHost) return;
            int caster = ArcanaMeets.CasterOf(__instance);
            if (caster >= 0) SwordSpent(caster, __instance);
        }

        private static void SwordSpent(int caster, LightningSword sword)
        {
            Vector2 at = sword.transform.position, way = SwordWay(sword);
            _spent.Add(KeyOf(Catcher.LightningSword, caster), at.x, at.y, 0f, 0f, Time.time, (where, target) =>
            {
                // The sword is gone. Its end makes the way longer, which is the distance of the others.
                SwordWay(sword) = way;
                // Its hit method asks its attack for the numbers of the other swords, and an attack without an owner looks for the one who
                // strikes by its own place in the scene, which it no longer has. It is given the wizard who cast.
                var wizards = GameController.playerScripts;
                if (wizards == null || caster >= wizards.Length || wizards[caster] == null) return 0;
                AttackOwner(SwordAttack(sword)) = wizards[caster];
                ArcanaMeets.MeetsByWord(Catcher.LightningSword, sword, target);
                return 1;
            });
        }

        private static AccessTools.FieldRef<ChaosLunge, string> LungeCategory = null!, LungeId = null!;
        private static AccessTools.FieldRef<ChaosLunge, int> LungeLevel = null!;

        // It can mark more than one, so also one that has met somebody.
        private static void LungeEnds(ChaosLunge __instance)
        {
            int caster = CasterOf(__instance, false);
            if (caster >= 0) LungeSpent(caster, __instance);
        }

        private static void LungeSpent(int caster, ChaosLunge lunge)
        {
            string category = LungeCategory(lunge), id = LungeId(lunge);
            int level = LungeLevel(lunge) + 1; // as in its OnTargetEntHit
            var by = lunge.parentEntity;
            Remember(Catcher.Lunge, caster, lunge, (at, target) =>
            {
                if (target.dotManager == null) return 0;
                LungeMarks.Begin(target, category, id, level, by);
                return 1;
            });
        }

        private static AccessTools.FieldRef<WindFalcon, int> FalconBlows = null!;
        private static AccessTools.FieldRef<WindFalcon, bool> IsCalled = null!; // one of the five

        // Also before a wall: the game turns its way round there, and the signature's calls its five, before it ends. The ordinary one comes here twice then.
        private static void FalconEnds(WindFalcon __instance)
        {
            int caster = CasterOf(__instance, ArcanaMeets.FalconMet(__instance) > 0);
            if (caster < 0 || _spent.HasMark(KeyOf(Catcher.Falcon, caster), Time.time, KeptSec, AttackDice.SeedOf(__instance))) return;
            FalconSpent(caster, __instance);
        }

        private static void FalconSpent(int caster, WindFalcon falcon)
        {
            bool five = ArcanaMeets.CallsFive(falcon);
            int number = AttackDice.SeedOf(falcon), blows = FalconBlows(falcon);
            float speed = falcon.moveSpeed;
            Vector2 way = falcon.moveVector;
            var info = falcon.attackBox.atkInfo;
            var by = falcon.parentEntity;
            Remember(Catcher.Falcon, caster, falcon, (at, target) =>
            {
                if (by == null) return 0;
                var back = new List<WindFalcon>(); // those that it called at the wall
                if (five)
                    foreach (var one in UnityEngine.Object.FindObjectsOfType<WindFalcon>())
                        if (IsCalled(one) && !ArcanaMeets.FalconDives(one) && ReferenceEquals(one.parentEntity, by)) back.Add(one);
                // As UseWindFalcon makes it, with the number that it had: what it calls and where that turns goes by it, as on the host.
                var again = (WindFalcon)Projectile.CreateProjectile(by, WindFalcon.Prefab, at, Globals.GetRotationQuaternion(way), null);
                if (number != 0) AttackDice.Renumber(again, number);
                again.attackBox.SetAttackInfo(info, -1);
                again.moveVector = way;
                again.moveSpeed = speed;
                again.disableOnHit = ArcanaMeets.CallsFive(again) = five;
                FalconBlows(again) = blows;
                ArcanaMeets.MeetsByWord(Catcher.Falcon, again, target); // the signature's is over with that
                if (!five) return 1;
                int called = 0;
                foreach (var one in UnityEngine.Object.FindObjectsOfType<WindFalcon>())
                {
                    if (!IsCalled(one) || !ArcanaMeets.FalconDives(one) || !ReferenceEquals(one.parentEntity, by)) continue;
                    int its = AttackDice.SeedOf(one);
                    var same = back.Find(old => AttackDice.SeedOf(old) == its);
                    if (same != null)
                    {
                        back.Remove(same);
                        same.ResetProjectile();
                    }
                    called++;
                }
                return called;
            });
        }

        private static System.Reflection.MethodInfo Method(Type type, string name) =>
            AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name);

        private static void OnSceneLoaded(string scene) => Clear();

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone() => _spent.ForgetOld(Time.time - KeptSec);

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _spent.Clear();
            _later.Clear();
        }

        // One that has met somebody ends too, and nothing is missing then.
        private static int CasterOf(Projectile shot, bool met) =>
            met || !NetManager.IsConnected || NetManager.IsHost ? -1 : ArcanaMeets.CasterOf(shot); // also an enemy's of which the host tells (TargetCaught.Enemy)

        // What tells apart whose of which kind it was.
        private static int KeyOf(Catcher by, int caster) => (int)by * (TargetCaught.Enemy + 1) + caster; // an enemy's has the highest number of all

        private static void Remember(Catcher by, int caster, Projectile shot, Sequel sequel)
        {
            Vector2 at = shot.transform.position, way = shot.moveVector.normalized;
            // Of several that are over, the word's number picks one; one of another number, or of a pool, is told by its place as before.
            _spent.Add(KeyOf(by, caster), at.x, at.y, way.x, way.y, Time.time, sequel, mark: ArcanaMeets.SeedNumber(shot));
        }

        // Each of these is apart from what it remembers: a method with such a lambda makes garbage as soon as it is entered.
        private static void Ends(CurrentBurst __instance)
        {
            // One that has met somebody comes here twice: before its lightning and after it. The one it met can be gone by then.
            int caster = CasterOf(__instance, !ReferenceEquals(Met(__instance), null));
            if (caster >= 0) BurstSpent(caster, __instance);
        }

        private static void WaterEnds(WaterBallProjectile __instance)
        {
            int caster = CasterOf(__instance, WaterMet(__instance) || !WaterFlies(__instance));
            if (caster >= 0) WaterSpent(caster, __instance);
        }

        private static AccessTools.FieldRef<WaterBallProjectile, bool> WaterWall = null!;
        private static AccessTools.FieldRef<ExplodingBoulder, bool> BoulderWall = null!;

        // One that reaches a wall and has met nobody is over for the host's word from here on.
        private static void WaterAtWall(WaterBallProjectile __instance)
        {
            if (!WaterWall(__instance)) WaterEnds(__instance);
        }

        private static void BoulderAtWall(ExplodingBoulder __instance)
        {
            if (!BoulderWall(__instance)) BoulderEnds(__instance);
        }

        private static void BoulderEnds(ExplodingBoulder __instance)
        {
            int caster = CasterOf(__instance, BoulderMet(__instance) || !BoulderFlies(__instance));
            if (caster >= 0) BoulderSpent(caster, __instance);
        }

        private static void ArrowEnds(WindArcherChargedArrow __instance)
        {
            int caster = CasterOf(__instance, ArrowMet(__instance));
            if (caster >= 0) ArrowSpent(caster, __instance);
        }

        private static void ChaosEnds(ChaosBall __instance)
        {
            // The small ones and the needles are of the same type and have none.
            if (!IsMain(__instance) || !(Small(__instance) is List<ChaosBall> small) || small.Count == 0) return;
            int caster = CasterOf(__instance, ChaosMet(__instance));
            if (caster >= 0) ChaosSpent(caster, __instance, small);
        }

        private static void BurstSpent(int caster, CurrentBurst shot)
        {
            var ball = new Ball
            {
                Back = -shot.moveVector * (shot.moveSpeed * BackSpeed * shot.flyTime), BackSec = shot.flyTime,
                Category = Category(shot), Id = Id(shot), Level = Level(shot), Hits = Hits(shot), Ultimate = Ultimate(shot)
            };
            Remember(Catcher.CurrentBurst, caster, shot, (at, target) =>
            {
                Sparks(at);
                Later(ball, at + ball.Back, target.hurtBoxTransform);
                return 1;
            });
        }

        // As WaterBallProjectile.OnTargetHit and FixedUpdate.
        private static void WaterSpent(int caster, WaterBallProjectile ball)
        {
            int hits = WaterUltimate(ball) ? WaterHits(ball) : 0;
            float pause = WaterPause(ball), speed = ball.moveSpeed, slower = WaterSlower(ball);
            Vector2 way = ball.moveVector;
            var info = ball.attackBox.atkInfo; // its end puts another in this place
            Remember(Catcher.WaterBall, caster, ball, (at, target) =>
            {
                float drift = speed > 0.5f && !(target is Player named && MeetsWhom.MeansPot(named.playerID, caster)) && (target.health.ignoreGrab || target.health.IgnoreKnockback) ? speed * slower : speed;
                return Beats(hits, pause, at, way * drift, (place, beat) =>
                {
                    // The ball is gone, but this method only reads what it was given.
                    if (ball == null) return;
                    ball.moveVector = way;
                    ball.attackBox.atkInfo = info;
                    WaterBurst.Invoke(ball, new object[] { place, beat == 0 ? 3.5f : 2.5f });
                });
            });
        }

        // As ExplodingBoulder.OnTargetHit and FixedUpdate.
        private static void BoulderSpent(int caster, ExplodingBoulder boulder)
        {
            int hits = BoulderHits(boulder);
            float pause = BoulderPause(boulder);
            Vector2 way = boulder.moveVector;
            Remember(Catcher.Boulder, caster, boulder, (at, target) => Beats(hits, pause, at, way * BoulderSpeed,
                (place, beat) => SoundManager.PlayWithDistAndSPR("PopSnap", place, 1f)));
        }

        // As WindArcherChargedArrow.OnTargetHit, FixedUpdate and CreateSpinEffect.
        private static void ArrowSpent(int caster, WindArcherChargedArrow arrow)
        {
            int hits = ArrowHits(arrow);
            float pause = ArrowPause(arrow);
            Vector2 way = arrow.moveVector;
            Remember(Catcher.ChargedArrow, caster, arrow, (at, target) => Beats(hits, pause, at, way * ArrowSpeed, (place, beat) =>
            {
                PoolManager.GetPoolItem<ParticleEffect>("SpinningAirBurst").Emit(1, place, null, Globals.GetRotationVector(way), 0f, null, null);
                if (beat > 0 && beat == hits - 1) CameraController.ShakeCamera(0.25f, false);
            }));
        }

        // As ChaosBall.OnTargetHit. The end of the big one has just sent them straight on, at twice their speed (ResetSubProjList).
        private static void ChaosSpent(int caster, ChaosBall ball, List<ChaosBall> around)
        {
            var small = new List<ChaosBall>();
            var speeds = new List<float>();
            foreach (var one in around)
            {
                if (one == null) continue;
                small.Add(one);
                speeds.Add(one.moveSpeed);
            }
            Vector2 way = ball.moveVector;
            Remember(Catcher.ChaosBall, caster, ball, (at, target) =>
            {
                int turned = 0;
                for (int i = 0; i < small.Count; i++)
                {
                    var one = small[i];
                    if (one == null || !one.gameObject.activeInHierarchy) continue; // over as well
                    one.moveSpeed = speeds[i];
                    IsMain(one) = Homes(one) = false;
                    SetColliders.Invoke(one, new object[] { false }); // until it sets off
                    GoFor.Invoke(one, new object[] { target, target.hurtBoxTransform, at, way, true });
                    turned++;
                }
                return turned;
            });
        }

        // The first at once, the others one pause apart, while it drifts on.
        private static int Beats(int count, float pause, Vector2 at, Vector2 speed, Action<Vector2, int> show)
        {
            for (int i = 0; i < count; i++)
            {
                int beat = i;
                Vector2 place = at + speed * (pause * beat);
                if (beat == 0) show(place, 0);
                else _later.Add(Time.time + pause * beat, null, () => show(place, beat));
            }
            return Mathf.Max(0, count);
        }

        // So long ago the own one can have ended of which a word speaks now. A host whose game stood still says all of it afterwards, later by as long.
        private static float AgoSec(float wordLate) => LongestAgo + Mathf.Max(0, NetManager.LastRttMs) / 1000f + wordLate + HostsWord.Longer(LongestAgo);

        /// <summary>The host's met this one at this place. -1: none ended near there a moment ago. Else how many things follow here.</summary>
        internal static int Show(Catcher by, int caster, Vector2 at, float reach, float wordLate, Entity target, int thing)
        {
            if (_spent.Count == 0 || target.hurtBoxTransform == null) return -1;
            var sequel = _spent.Take(KeyOf(by, caster), at.x, at.y, reach, Time.time, AgoSec(wordLate), thing);
            return sequel == null ? -1 : sequel(at, target);
        }

        /// <summary>How many of this wizard's ended a moment ago.</summary>
        internal static int Ended(Catcher by, int caster, float wordLate) =>
            _spent.CountOf(KeyOf(by, caster), Time.time, AgoSec(wordLate));

        /// <summary>How far beside this place the one flew that Show would take. float.MaxValue: none.</summary>
        internal static float Nearest(Catcher by, int caster, Vector2 at, float reach, float wordLate) => _spent.Count == 0 ? float.MaxValue
            : _spent.Nearest(KeyOf(by, caster), at.x, at.y, reach, Time.time, AgoSec(wordLate));

        /// <summary>The very one that the word names is over here, though it may still be seen: a Water Ball bursts on at the wall that stopped it.</summary>
        internal static bool IsOver(Catcher by, int caster, int thing, float wordLate) =>
            _spent.HasMark(KeyOf(by, caster), Time.time, AgoSec(wordLate), thing);

#if DEBUG
        /// <summary>For the test: the one that this word means has ended here, as Show would find it. Not any of the kind: one that an
        /// earlier cast left, or another of the same cast, met nobody too.</summary>
        internal static bool HasEnded(Catcher by, int caster, Vector2 at, float reach, float wordLate, int thing) =>
            _spent.Has(KeyOf(by, caster), at.x, at.y, reach, Time.time, AgoSec(wordLate), thing);
#endif

        private static void Later(Ball ball, Vector2 from, Transform target) =>
            _later.Add(Time.time + ball.BackSec, target, () => Strike(ball, from, target));

        private static readonly Predicate<Transform?> IsGone = target => !ReferenceEquals(target, null) && target == null;

        private static void Tick()
        {
            if (_later.Count > 0) _later.Tick(Time.time, IsGone);
        }

        private static void Sparks(Vector2 at) => PoolManager.GetPoolItem<ParticleEffect>("LightningHitEffect").Emit(5, at, null, null, 0f, null, null);

        // As CurrentBurst.ResetProjectile and FireLightningStream.
        private static void Strike(Ball ball, Vector2 from, Transform target)
        {
            LightningBurst.CreateBurst(from, string.Empty, string.Empty, 1, 0.5f, false);
            Sparks(from);
            SoundManager.PlayAudioWithDistance("LightningBurst", from, null, 24f, -1f, 0.9f, false);
            CameraController.ShakeCamera(0.25f, false);
            var stream = Globals.ChaosInst<LightningStream>(LightningStream.Prefab, null, from);
            stream.targetTrans = target;
            stream.attack.SetAttackInfo(ball.Category, ball.Id, ball.Level, ball.Ultimate);
            stream.hitCount = ball.Hits;
        }
    }
}
