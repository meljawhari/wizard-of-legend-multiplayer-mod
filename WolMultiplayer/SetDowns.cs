using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What a wizard sets down stands there for a while: a mine, a ward, a trap. Each screen set it down at its own wizard, and one in motion stands up to 1.2 units
    // elsewhere on another screen. The wizard is put right afterwards; the thing stayed, and went off a step beside where the player saw it.
    // Now the host says where each began (ShotEvent.SetDown), and a guest's goes there: at once if nobody has seen it yet, else it slides (SetDownShift).
    // One that has gone off stays. The place is free of walls and pits, for the host's stands there.
    // Its number is that of the cast, and which one of the cast it is: not every one of them has dice of its own.
    // Not here: what an enemy sets down (GroundAims, IceDecoys), the block of Frost Block with its traps, which are gone after half a second,
    // and what comes to be where a shot ends, as its end is told. Vortex Orbitals come here once they fly off (OrbitalFlights).
    [ModFeature]
    internal static class SetDowns
    {
        private const float WaitSec = 2f, RemembersSec = 3f;

        private sealed class Thing
        {
            public Component It = null!;
            public ShotPlace Key; // without a place
            public Vector2 Began;
            public float At;
            public bool IsTold; // host: the guests know; guest: the host's word was here
            public readonly SetDownShift Shift = new SetDownShift();
            public Vector2 Moved;
        }

        private static readonly List<Thing> _things = new List<Thing>(); // of the host: those that no guest knows of yet
        private static readonly EarlyNews<ShotPlace> _early = new EarlyNews<ShotPlace>(WaitSec);
        private static AirSlideTrap? _airTrap; // made in the OnExit that runs
        private static Player.UseThunderAnchor? _anchors; // its ExecuteSkill runs
        private static Player.FireMineDash? _mines; // its OnEnter runs, and makes one or several

        private static readonly AccessTools.FieldRef<Player.ProjectileAttackState, Projectile> NewShot = AccessTools.FieldRefAccess<Player.ProjectileAttackState, Projectile>("newProjectile");
        private static readonly AccessTools.FieldRef<Player.BaseWardState, Ward> NewWard = AccessTools.FieldRefAccess<Player.BaseWardState, Ward>("currentWard");
        private static readonly AccessTools.FieldRef<Player.PoisonDash, PoisonBomb> NewBomb = AccessTools.FieldRefAccess<Player.PoisonDash, PoisonBomb>("currentPB");
        private static readonly AccessTools.FieldRef<Player.IceDashState, IceDecoy> NewDecoy = AccessTools.FieldRefAccess<Player.IceDashState, IceDecoy>("currentID");
        private static readonly AccessTools.FieldRef<Player.UseFlameTrap, FlameTrap> NewTrap = AccessTools.FieldRefAccess<Player.UseFlameTrap, FlameTrap>("currentFT");

        private static readonly AccessTools.FieldRef<Player.SummonShark, SharkBait> NewBait = AccessTools.FieldRefAccess<Player.SummonShark, SharkBait>("currentSB");
        private static readonly AccessTools.FieldRef<Player.UseChaosCluster, ChaosCluster> NewCluster = AccessTools.FieldRefAccess<Player.UseChaosCluster, ChaosCluster>("currentCC");
        private static readonly AccessTools.FieldRef<Player.SummonBlizzardState, Blizzard> NewBlizzard = AccessTools.FieldRefAccess<Player.SummonBlizzardState, Blizzard>("currentSB");
        private static readonly AccessTools.FieldRef<Player.UseVoidShift, VoidShift[]> Shifts = AccessTools.FieldRefAccess<Player.UseVoidShift, VoidShift[]>("vsArray");
        private static readonly AccessTools.FieldRef<Player.UseVoidShift, int> ShiftCount = AccessTools.FieldRefAccess<Player.UseVoidShift, int>("vsIndexCount");

        private static readonly AccessTools.FieldRef<Player.UseCircleBurner, CircleBurner> NewBurner = AccessTools.FieldRefAccess<Player.UseCircleBurner, CircleBurner>("currentCB");
        private static readonly AccessTools.FieldRef<Player.SlicingFieldDash, SlicingBarrageField> NewField = AccessTools.FieldRefAccess<Player.SlicingFieldDash, SlicingBarrageField>("currentSF");

        private static readonly AccessTools.FieldRef<Player.UseChessPiece, ChessPiece> NewPiece = AccessTools.FieldRefAccess<Player.UseChessPiece, ChessPiece>("currentCP");
        private static readonly AccessTools.FieldRef<Player.UsePlantBarrage, PlantBarrage> NewCactus = AccessTools.FieldRefAccess<Player.UsePlantBarrage, PlantBarrage>("currentPB");
        private static readonly AccessTools.FieldRef<DragonBreath, Vector2> BreathFrom = AccessTools.FieldRefAccess<DragonBreath, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<DragonBreath, bool> BreathWentOff = AccessTools.FieldRefAccess<DragonBreath, bool>("blastCompleted");
        private static readonly AccessTools.FieldRef<DragonBreath, bool> BreathIsOver = AccessTools.FieldRefAccess<DragonBreath, bool>("destroyQueued");
        private static int _piece; // how many of the four its cast has come to

        private static readonly AccessTools.FieldRef<Blizzard, bool> BlizzardIsOver = AccessTools.FieldRefAccess<Blizzard, bool>("queuedForDestroy");
        private static readonly AccessTools.FieldRef<VoidShift, bool> ShiftOpened = AccessTools.FieldRefAccess<VoidShift, bool>("detonateQueued");
        private static readonly AccessTools.FieldRef<BoltClaymore, bool> ClaymoreWentOff = AccessTools.FieldRefAccess<BoltClaymore, bool>("detonated");
        private static readonly AccessTools.FieldRef<AirSlideTrap, bool> AirTrapWentOff = AccessTools.FieldRefAccess<AirSlideTrap, bool>("detonated");
        private static readonly AccessTools.FieldRef<FlameTrap, bool> FlameTrapWentOff = AccessTools.FieldRefAccess<FlameTrap, bool>("targetHit");
        private static readonly AccessTools.FieldRef<Ward, bool> WardIsOver = AccessTools.FieldRefAccess<Ward, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<PoisonBomb, bool> PoisonIsOver = AccessTools.FieldRefAccess<PoisonBomb, bool>("poisonComplete");

        private static readonly AccessTools.FieldRef<PlantBarrage, bool> CactusIsOver = AccessTools.FieldRefAccess<PlantBarrage, bool>("destroyQueued");

        // Places that they keep.
        private static readonly AccessTools.FieldRef<PlantBarrage, Vector2> CactusFrom = AccessTools.FieldRefAccess<PlantBarrage, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<PlantBarrage, Vector2> CactusTo = AccessTools.FieldRefAccess<PlantBarrage, Vector2>("endPosition");
        private static readonly AccessTools.FieldRef<Ward, Vector2> WardPlace = AccessTools.FieldRefAccess<Ward, Vector2>("spawnPosition");
        private static readonly AccessTools.FieldRef<FlameTrap, Vector2> TrapPlace = AccessTools.FieldRefAccess<FlameTrap, Vector2>("currentPosition");
        private static readonly AccessTools.FieldRef<ShockNova, Vector2> NovaPlace = AccessTools.FieldRefAccess<ShockNova, Vector2>("spawnPosition");
        private static readonly AccessTools.FieldRef<ShockNova, List<Vector2>> NovaRing = AccessTools.FieldRefAccess<ShockNova, List<Vector2>>("circlePositionList");
        private static readonly AccessTools.FieldRef<ShockNova, CastingCircle> NovaCircle = AccessTools.FieldRefAccess<ShockNova, CastingCircle>("castingCircle");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> ThrownFrom = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> ThrownTo = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<PoisonBomb, PoisonCircle> Cloud = AccessTools.FieldRefAccess<PoisonBomb, PoisonCircle>("poisonCircle");

#if DEBUG
        /// <summary>For helpers: what was set down on this screen in the last seconds, oldest first; of each also where it began and how far a guest's was moved since.</summary>
        internal static IEnumerable<KeyValuePair<Component, Vector2[]>> Now
        {
            get { foreach (var one in _things) yield return new KeyValuePair<Component, Vector2[]>(one.It, new[] { one.Began, one.Moved }); }
        }

        internal static float AgeOf(Component thing) => _things.Find(one => ReferenceEquals(one.It, thing)) is Thing found ? Time.unscaledTime - found.At : 0f;
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(653, "things set down", Tick); // after the places of shots (652)

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SetDowns), name);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileAttackState), "CreateProjectile"), postfix: Own(nameof(ShotMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.BaseWardState), "CreateWard"), postfix: Own(nameof(WardMade))); // that of the Chaos Ward calls it
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.PoisonDash), "CreatePoisonBomb"), postfix: Own(nameof(BombMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.IceDashState), "CreateIceDecoy"), postfix: Own(nameof(DecoyMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlameTrap), "CreateFlameTrap"), postfix: Own(nameof(TrapMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.FireMineDash), "OnEnter"), prefix: Own(nameof(MinesBegin)), finalizer: Own(nameof(MinesEnd)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "CreateProjectile"), postfix: Own(nameof(MineMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonShark), "ExecuteSkill"), postfix: Own(nameof(BaitMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosCluster), "ExecuteSkill"), postfix: Own(nameof(ClusterMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonBlizzardState), "CreateBlizzard"), postfix: Own(nameof(BlizzardMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseVoidShift), "CreateVoidShift"), postfix: Own(nameof(ShiftsMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseCircleBurner), "ExecuteSkill"), postfix: Own(nameof(BurnerMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShockNova), "CreateShockNova"), postfix: Own(nameof(NovaMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SlicingFieldDash), "OnEnter"), postfix: Own(nameof(FieldMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChessPiece), "ExecuteSkill"), prefix: Own(nameof(PiecesBegin)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChessPiece), "CreateChessPiece"), postfix: Own(nameof(PieceMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UsePlantBarrage), "CreatePlantBarrage"), postfix: Own(nameof(CactusMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseDragonBreath), "CreateDragonBreath"), postfix: Own(nameof(BreathMade)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(DragonBreath), "Start"), postfix: Own(nameof(BreathBegins)));
            // These are kept in no field.
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThunderAnchor), "ExecuteSkill"), prefix: Own(nameof(AnchorBegins)), finalizer: Own(nameof(AnchorEnds)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ThunderAnchor), "ThrowToTargetVector"), postfix: Own(nameof(AnchorThrown)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(AirSlideTrap), "Initialize"), postfix: Own(nameof(AirTrapBegins)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.AirTrapDash), "OnExit"), prefix: Own(nameof(DashEnds)), postfix: Own(nameof(DashEnded)));
        }

        private static void OnSceneLoaded(string scene) => Forget();
        private static void ForgetGone() => ForgetOld(); // versus loads no scene (GoneThings)
        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            _things.Clear();
            _early.Clear();
            _airTrap = null;
            _mines = null;
            _anchors = null;
            _piece = 0;
        }

        private static void ShotMade(Player.ProjectileAttackState __instance)
        {
            var shot = NewShot(__instance);
            if (shot is BoltClaymore || shot is AirSentry) Made(__instance, shot);
        }

        private static void WardMade(Player.BaseWardState __instance) => Made(__instance, NewWard(__instance));
        private static void BombMade(Player.PoisonDash __instance) => Made(__instance, NewBomb(__instance));
        private static void DecoyMade(Player.IceDashState __instance) => Made(__instance, NewDecoy(__instance));
        private static void TrapMade(Player.UseFlameTrap __instance) => Made(__instance, NewTrap(__instance));

        private static void MinesBegin(Player.FireMineDash __instance) => _mines = __instance;
        private static void MinesEnd() => _mines = null;
        private static void MineMade(Projectile? __result)
        {
            if (_mines != null && __result is FireMine) Made(_mines, __result);
        }

        // These are thrown, and what lasts comes to be where they land: the shark, the clusters, the lightning. The word is here before that.
        private static void BaitMade(Player.SummonShark __instance) => Made(__instance, NewBait(__instance));
        private static void ClusterMade(Player.UseChaosCluster __instance) => Made(__instance, NewCluster(__instance));
        private static void AnchorBegins(Player.UseThunderAnchor __instance)
        {
            if (NetManager.IsConnected || NetManager.IsHost) _anchors = __instance;
        }

        private static void AnchorEnds() => _anchors = null;
        private static void AnchorThrown(ThunderAnchor __instance)
        {
            if (_anchors != null) Made(_anchors, __instance);
        }

        private static void BlizzardMade(Player.SummonBlizzardState __instance) => Made(__instance, NewBlizzard(__instance));

        // These strike again and again for 0.7 s and more.
        private static void BurnerMade(Player.UseCircleBurner __instance) => Made(__instance, NewBurner(__instance));
        private static void NovaMade(Player.UseShockNova __instance, ShockNova __result) => Made(__instance, __result);
        private static void FieldMade(Player.SlicingFieldDash __instance)
        {
            var field = NewField(__instance);
            if (!_things.Exists(one => ReferenceEquals(one.It, field))) Made(__instance, field); // a dash that makes none still has the last one's
        }

        // It stands before its wizard for 0.7 s and strikes six times. One whose wizard was just carried along stood 1.2 units beside the host's: 19 of its 30 hits on a guest's
        // screen never were one (clear-view-4p 2027-01-02_00-26-27, 51.3 s).
        private static void BreathMade(Player.UseDragonBreath __instance, DragonBreath __result) => Made(__instance, __result);

        // That of a Dragon Grade is kept nowhere: known by whose it is as it begins, before anybody has seen it.
        private static void BreathBegins(DragonBreath __instance)
        {
            if (!NetManager.SessionActive || _things.Exists(one => ReferenceEquals(one.It, __instance))) return;
            int slot = WizardCategory.SlotOf(__instance.attack?.atkInfo?.skillCategory, NetManager.MaxSlots);
            var wizard = slot >= 0 && slot < GameController.playerScripts.Length ? GameController.playerScripts[slot] : null;
            if (wizard != null && wizard.assignedSkills.FirstOrDefault(arcana => arcana is Player.UseDragonGrade) is Player.SkillState grade) Made(grade, __instance);
        }

        // Four in a row, but none where a wall stands, and that a screen decides by itself: so each goes by its place in the row.
        private static void PiecesBegin() => _piece = 0;
        private static void PieceMade(Player.UseChessPiece __instance)
        {
            if (!NetManager.IsConnected && !NetManager.IsHost) return;
            int nth = _piece++;
            var piece = NewPiece(__instance);
            if (!_things.Exists(one => ReferenceEquals(one.It, piece))) Made(__instance, piece, nth);
        }

        // It hops to and fro for two seconds and more. The small one of the greater cast circles it, wherever it is.
        private static void CactusMade(Player.UsePlantBarrage __instance, bool __2)
        {
            if (!__2) Made(__instance, NewCactus(__instance));
        }

        // The entrance hangs on its wizard, or on the exit of the one before. The exits are thrown and stay.
        private static void ShiftsMade(Player.UseVoidShift __instance)
        {
            var shifts = Shifts(__instance);
            for (int i = 0; shifts != null && i < ShiftCount(__instance) && i < shifts.Length; i++)
                if (shifts[i] != null) Made(__instance, shifts[i].exitVS);
        }

        private static void DashEnds() => _airTrap = null;
        private static void AirTrapBegins(AirSlideTrap __instance) => _airTrap = __instance;

        private static void DashEnded(Player.AirTrapDash __instance)
        {
            if (_airTrap != null) Made(__instance, _airTrap);
            _airTrap = null;
        }

        private static void Made(Player.SkillState arcana, Component? thing, int nth = -1)
        {
            if (thing == null || !CastOf(arcana, out var key)) return;
            ForgetOld();
            foreach (var one in _things)
                if (one.Key.IsSameCast(key)) key.Heading = (byte)(one.Key.Heading + 1);
            if (nth >= 0) key.Heading = (byte)nth;
            Add(new Thing { It = thing, Key = key }, true);
        }

        /// <summary>The word about what this arcana makes now, still without a place. False if nobody else knows this cast.</summary>
        internal static bool CastOf(Player.SkillState arcana, out ShotPlace key)
        {
            key = default;
            if (!NetManager.SessionActive || arcana.parent == null) return false;
            var cast = AttackDice.LastCast(arcana.parent.playerID, Array.IndexOf(arcana.parent.assignedSkills, arcana));
            if (!cast.IsKnown) return false;
            key = new ShotPlace { What = ShotEvent.SetDown, By = (byte)arcana.parent.playerID, Enemy = cast.Press, Number = cast.Number, State = (byte)cast.Skill };
            return true;
        }

        /// <summary>The place that it has now, under this name, is the host's to say. What is left of the way of an earlier word about it no longer counts.</summary>
        internal static void Follow(Component thing, ShotPlace key)
        {
            if (!NetManager.SessionActive) return;
            ForgetOld();
            var before = _things.Find(one => ReferenceEquals(one.It, thing));
            if (before != null) _things.Remove(before);
            Add(new Thing { It = thing, Key = key, Moved = before?.Moved ?? Vector2.zero }, false);
        }

        private static void ForgetOld() => _things.RemoveAll(one => Time.unscaledTime - one.At > RemembersSec);

        private static void Add(Thing made, bool unseen)
        {
            made.Began = made.It.transform.position;
            made.At = Time.unscaledTime;
            _things.Add(made);
            if (!NetManager.IsHost && _early.TryTake(Time.time, news => news.IsSetDown(made.Key), out var word)) Go(made, word, unseen);
        }

        /// <summary>Guest: the host's word.</summary>
        internal static void Hear(ShotPlace news)
        {
            var thing = _things.Find(one => news.IsSetDown(one.Key));
            if (thing == null) _early.Add(news, Time.time);
            else if (!thing.IsTold) Go(thing, news, false);
        }

        // One that lies still where it was put may have been moved since by the host's word about a wall (WallReach, WallPlaces). The others are on their way.
        private static bool LiesStill(Component thing) => thing is Ward || thing is FlameTrap || thing is Blizzard;

        private static Vector2 PlaceOf(Thing thing) => thing.It != null && LiesStill(thing.It) ? (Vector2)thing.It.transform.position : thing.Began;

        private static void Go(Thing thing, ShotPlace news, bool unseen)
        {
            thing.IsTold = true;
            if (thing.It == null) return;
            Vector2 way = new Vector2(news.X, news.Y) - PlaceOf(thing), from = thing.It.transform.position;
            // Shots end at a wall that they slide into, though the host's never met it.
            thing.Shift.Begin(way.x, way.y, unseen || Physics2D.Linecast(from, from + way, ChaosCollisions.layerAllWallAndObst).collider != null);
            if (thing.Shift.Goes) ThrottledLog.Info("set-down", $"[SetDown] P{news.By}: {thing.It.GetType().Name} is {way.magnitude:F2} from the host's");
            if (unseen) Slide(thing, 0f);
        }

        private static void Tick()
        {
            foreach (var thing in _things)
            {
                if (thing.Shift.Goes) Slide(thing, Time.deltaTime);
                if (!NetManager.IsHost || thing.IsTold) continue;
                thing.IsTold = true; // only now, after the words about walls of the same cast (WallPlaces)
                var word = thing.Key;
                var at = PlaceOf(thing);
                word.X = at.x;
                word.Y = at.y;
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(word));
            }
        }

        private static void Slide(Thing thing, float seconds)
        {
            thing.Shift.Step(seconds, out float x, out float y);
            if (thing.It == null || !thing.It.gameObject.activeInHierarchy || HasGoneOff(thing.It)) return;
            var by = new Vector2(x, y);
            Move(thing.It, by);
            thing.Moved += by;
        }

        // Then its burst has begun or is being shown, at the place that it had.
        private static bool HasGoneOff(Component thing)
        {
            switch (thing)
            {
                case BoltClaymore claymore: return ClaymoreWentOff(claymore) || claymore.flagForReset;
                case Projectile shot: return shot.flagForReset;
                case AirSlideTrap trap: return AirTrapWentOff(trap);
                case FlameTrap trap: return FlameTrapWentOff(trap);
                case Ward ward: return WardIsOver(ward);
                case PoisonBomb bomb: return PoisonIsOver(bomb);
                case Blizzard blizzard: return BlizzardIsOver(blizzard);
                case VoidShift shift: return ShiftOpened(shift);
                case PlantBarrage cactus: return CactusIsOver(cactus);
                case VortexOrbital orbital: return OrbitalFlights.IsOver(orbital);
                case DragonBreath breath: return BreathWentOff(breath) || BreathIsOver(breath);
                case IceDecoy decoy: return decoy.fsm?.currentStateName == "Dead";
                default: return false;
            }
        }

        private static void Move(Component thing, Vector2 by)
        {
            BodyMoves.By(thing.transform, thing.GetComponent<Rigidbody2D>(), by);
            if (thing is Ward ward) WardPlace(ward) += by;
            else if (thing is FlameTrap trap) TrapPlace(trap) += by;
            else if (thing is ShockNova nova)
            {
                NovaPlace(nova) += by;
                nova.centerStrikePosition += (Vector3)by;
                var ring = NovaRing(nova);
                for (int i = 0; ring != null && i < ring.Count; i++) ring[i] += by;
                if (NovaCircle(nova) is CastingCircle circle && circle != null) circle.transform.position += (Vector3)by; // the game takes it from its store
            }
            else if (thing is PlantBarrage cactus)
            {
                CactusFrom(cactus) += by;
                CactusTo(cactus) += by; // as long a way as the host's (WallReach, whose word comes first)
            }
            else if (thing is DragonBreath breath) BreathFrom(breath) += by; // it pulls towards there
            else if (thing is ChessPiece piece) piece.landingPosition += by;
            if (thing.GetComponent<ThrownItem>() is ThrownItem thrown && thrown != null)
            {
                ThrownFrom(thrown) += by;
                if (!ThrowLanding.IsTold(thrown)) ThrownTo(thrown) += by; // else that is the host's place already
                AxeLanding.CountsToTheEnd(thrown, bringsBody: false);
            }
            MoveCloud(thing, by);
        }

        /// <summary>The cloud of a poison bomb lies beside it, from the game's store.</summary>
        internal static void MoveCloud(Component thing, Vector2 by)
        {
            if (thing is PoisonBomb bomb && Cloud(bomb) is PoisonCircle cloud && cloud != null) cloud.transform.position += (Vector3)by;
        }
    }
}
