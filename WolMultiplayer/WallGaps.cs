using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some arcana make several things side by side and leave out the place where a wall stands: the seven orbs of the signature Chaos Beam, the wall of the signature Vacuum Shot, the
    // four chess pieces. Each screen looked for itself, from where the wizard stands on it, so at a wall one had a thing more. Besides, a place that was left out did not count for the
    // dice: every orb behind it got the breadth, the time and the way of its neighbour, and its number, by which the host's words about a touch are known.
    // Now a place left out counts, and near a wall the host says of each place whether it is empty, as for the caltrops of a boulder (BoulderRing) and with the same words. A guest takes
    // one back that the host has not, and makes one that it left out.
    // The four shadows of the signature Chaos Drop are always made, but one in a wall strikes in another way: there the guest's is told which.
    // What else asks whether a place is free: coverage/wall-checks.tsv.
    [ModFeature]
    internal static class WallGaps
    {
        private const float WordSec = 2f;
        private const float Near = 1f; // so far a wizard may be aside on two screens; without a wall that near nobody needs a word
        private const string Kind = "place at a wall";

        private sealed class Row
        {
            public MethodInfo Makes = null!;
            public FieldInfo Made = null!; // where the arcana keeps the last one
            public FieldInfo? Place;       // of the first argument, if that is not a place itself
        }

        private sealed class Gap
        {
            public Player.SkillState Arcana = null!;
            public Row Row = null!;
            public object[] Args = null!;
            public object? Before;
            public Component? Made;
            public Vector2 At, Way;
            public int Cast, Nth, Seed;
            public bool Free, Told, IsNear, IsSignature;
            public float Since;
        }

        private struct Cast
        {
            public int Seed, Next;
        }

        private static readonly Dictionary<MethodBase, Row> _rows = new Dictionary<MethodBase, Row>();
        private static readonly Dictionary<Player.SkillState, Cast> _casts = new Dictionary<Player.SkillState, Cast>();
        private static readonly List<Gap> _open = new List<Gap>(); // guest: of these the host's word can still come
        private static Gap? _now, _again; // the place that is asked about right now, and the one that is filled by the host's word

        private static readonly AccessTools.FieldRef<Player.UseChaosDrop, ChaosDropClone> Shadow = AccessTools.FieldRefAccess<Player.UseChaosDrop, ChaosDropClone>("currentDC");
        private static readonly FieldInfo[] Struck = new[] { "curDrop", "curHado", "curPillar" }.Select(made => AccessTools.DeclaredField(typeof(ChaosDropClone), made)).ToArray();
        private static readonly AccessTools.FieldRef<Player.SkillState, Vector2> Way = AccessTools.FieldRefAccess<Player.SkillState, Vector2>("inputVector");
        private static readonly AccessTools.FieldRef<ChaosClone, FSM?> Does = AccessTools.FieldRefAccess<ChaosClone, FSM?>("fsm");
        private static readonly AccessTools.FieldRef<ChaosDropClone, bool> InAWall = AccessTools.FieldRefAccess<ChaosDropClone, bool>("forceDrop");

#if DEBUG
        /// <summary>For the wall-gaps steps: this screen finds a wall at that place of each cast. -1: nowhere.</summary>
        internal static int WallAt = -1;
        /// <summary>What this screen has at each place of the last cast.</summary>
        internal static readonly SortedDictionary<int, Component> Filled = new SortedDictionary<int, Component>();
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(654, "places at a wall", Tick); // the news is delivered at 650

        private static void Patch(Harmony h)
        {
            Watch(h, typeof(Player.UseChaosBeam), "CreateChaosBeamOrb", "currentCB", null);
            Watch(h, typeof(Player.ShootVacuumShot), "CreateVacuumShot", "currentVS", null);
            Watch(h, typeof(Player.UseChessPiece), "CreateChessPiece", "currentCP", "spawnVector");
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosDrop), "CreateDropClone"), postfix: new HarmonyMethod(typeof(WallGaps), nameof(ShadowMade)));
        }

        private static void Watch(Harmony h, Type arcana, string makes, string made, string? place)
        {
            var method = AccessTools.DeclaredMethod(arcana, makes) ?? throw new MissingMethodException(arcana.Name, makes);
            _rows[method] = new Row
            {
                Makes = method,
                Made = AccessTools.DeclaredField(arcana, made) ?? throw new MissingFieldException(arcana.Name, made),
                Place = place == null ? null : AccessTools.Field(method.GetParameters()[0].ParameterType, place) ?? throw new MissingFieldException(arcana.Name, place),
            };
            // The postfix comes before the finalizer of AttackDice, which looks whether this use of the dice made anything.
            h.Patch(method, prefix: new HarmonyMethod(typeof(WallGaps), nameof(Asks)), postfix: new HarmonyMethod(typeof(WallGaps), nameof(HasMade)),
                transpiler: new HarmonyMethod(typeof(WallGaps), nameof(AsksUs)), finalizer: new HarmonyMethod(typeof(WallGaps), nameof(HasAsked)), ilmanipulator: null);
        }

        private static IEnumerable<CodeInstruction> AsksUs(IEnumerable<CodeInstruction> code)
        {
            var check = AccessTools.Method(typeof(Globals), "CheckCircle", new[] { typeof(Vector3), typeof(float), typeof(LayerMask) });
            var all = code.ToList();
            var asks = all.Where(one => one.opcode == OpCodes.Call && Equals(one.operand, check)).ToList();
            if (asks.Count != 1) throw new InvalidOperationException($"it looks for a wall {asks.Count} times, not once");
            asks[0].operand = AccessTools.Method(typeof(WallGaps), nameof(HasRoom));
            return all;
        }

        private static void OnSceneLoaded(string scene) => Forget();
        private static void OnSessionEnd() => Forget();

        // Versus makes all wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            GoneThings.LetGoOf(_casts);
#if DEBUG
            foreach (int place in Filled.Where(one => one.Value == null).Select(one => one.Key).ToArray()) Filled.Remove(place);
#endif
        }

        private static void Forget()
        {
            _casts.Clear();
            _open.Clear();
            _now = _again = null;
#if DEBUG
            Filled.Clear();
#endif
        }

        // The next place of this cast. Null: its cast has no dice, so nothing tells its places apart.
        private static Gap? Next(Player.SkillState arcana)
        {
            if (!NetManager.SessionActive) return null;
            int cast = AttackDice.SeedOfCast(arcana);
            if (cast == 0) return null;
            if (!_casts.TryGetValue(arcana, out var known) || known.Seed != cast)
            {
                known = new Cast { Seed = cast };
#if DEBUG
                Filled.Clear();
#endif
            }
            var gap = new Gap { Arcana = arcana, Cast = cast, Nth = known.Next, Seed = AttackDice.NumberFrom(arcana, Kind, known.Next), Since = Time.time, Way = Way(arcana), IsSignature = arcana.isUltimate };
            known.Next++;
            _casts[arcana] = known;
            return gap;
        }

        private static void Asks(Player.SkillState __instance, MethodBase __originalMethod, object[] __args)
        {
            if (!NetManager.IsConnected && !NetManager.IsHost) return;
            _now = _again ?? Next(__instance);
            if (_now == null) return;
            _now.Row = _rows[__originalMethod];
            _now.Before = _now.Row.Made.GetValue(__instance);
            _now.Args = (object[])__args.Clone();
        }

        // In place of Globals.CheckCircle. True: nothing stands there.
        private static bool HasRoom(Vector3 at, float radius, LayerMask layers)
        {
            var gap = _now;
            if (gap != null && gap == _again) return true;
            bool free = Globals.CheckCircle(at, radius, layers);
            if (gap == null) return free;
            gap.IsNear = !free || !Globals.CheckCircle(at, radius + Near, layers);
#if DEBUG
            if (WallAt >= 0)
            {
                gap.IsNear = true;
                free &= gap.Nth != WallAt;
            }
#endif
            gap.At = at;
            gap.Free = free;
            if (NetManager.IsHost) Tell(gap);
            else if (gap.IsNear && ThrowLanding.IsNotThrown(gap.Seed))
            {
                gap.Told = true;
                gap.Free = false;
            }
            // One that the host has and this screen would leave out is made at the host's place: Tick, in this frame.
            return gap.Free;
        }

        private static void Tell(Gap gap)
        {
            if (gap.IsNear)
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound
                { Flight = gap.Seed, Target = Rebound.Nobody, EnemyId = gap.Free ? Rebound.Stop : Rebound.NotThrown, X = gap.At.x, Y = gap.At.y }));
        }

        private static void HasMade(Player.SkillState __instance)
        {
            var gap = _now;
            if (gap == null) return;
            object? made = gap.Row.Made.GetValue(__instance);
            gap.Made = ReferenceEquals(made, gap.Before) ? null : made as Component;
            if (ReferenceEquals(gap.Made, null)) AttackDice.CountsAllTheSame(__instance);
#if DEBUG
            if (!ReferenceEquals(gap.Made, null)) Filled[gap.Nth] = gap.Made;
#endif
            if (IsGuest && !gap.Told && gap.IsNear && gap != _again) _open.Add(gap);
        }

        private static void HasAsked() => _now = null;

        private static void Tick()
        {
            if (!IsGuest || _open.Count == 0) return;
            for (int i = 0; i < _open.Count; i++) // the maker below adds none
            {
                var gap = _open[i];
                if (ThrowLanding.IsNotThrown(gap.Seed)) Settle(gap, null);
                else if (ThrowLanding.TakePlace(gap.Seed) is Vector2 place) Settle(gap, place);
            }
            _open.RemoveAll(gap => gap.Told || Time.time - gap.Since > WordSec);
        }

        // place: where the host has one, null: it left this place empty.
        private static void Settle(Gap gap, Vector2? place)
        {
            gap.Told = true;
            if (place != null == gap.Free) return;
            if (gap.Made is ChaosDropClone shadow)
            {
                if (shadow != null) StrikeAs(shadow, place == null);
            }
            else if (place == null) TakeBack(gap);
            else MakeAt(gap, place.Value);
        }

        // It chooses as it starts. Until it has struck it can begin anew.
        private static void StrikeAs(ChaosDropClone shadow, bool inAWall)
        {
            InAWall(shadow) = inAWall;
            var fsm = Does(shadow);
            if (fsm?.currentState == null || fsm.currentStateName == "Dead" || Struck.Any(made => made.GetValue(shadow) != null)) return;
            fsm.ChangeState(inAWall ? "Drop" : "Hado", false);
        }

        private static void TakeBack(Gap gap)
        {
            var made = gap.Made;
            if (made == null) return;
            int slot = gap.Arcana.parent.playerID;
            ThrottledLog.Info("gap-back", $"[WallGaps] P{slot}: {made.GetType().Name} {gap.Nth} of {gap.Arcana.skillID} is taken back, the host has none there", burst: 5);
            if (made is Projectile shot)
            {
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(slot, made.GetType().Name, gap.Arcana.skillID, Time.time - gap.Since, true);
                ShotTakeBack.NeverWas(shot);
            }
            else RefusedThings.TakeBackOne(slot, made);
#if DEBUG
            Filled.Remove(gap.Nth);
#endif
        }

        private static void MakeAt(Gap gap, Vector2 place)
        {
            var arcana = gap.Arcana;
            // Its next cast has begun: what the arcana knows is of that one. Or the wizard is gone.
            if (arcana.parent == null || AttackDice.SeedOfCast(arcana) != gap.Cast) return;
            if (gap.Row.Place != null)
            {
                object first = gap.Args[0];
                gap.Row.Place.SetValue(first, place);
                gap.Args[0] = first;
            }
            else gap.Args[0] = place;
            // The cast can be over by now.
            bool isSignature = arcana.isUltimate;
            var way = Way(arcana);
            _again = gap;
            arcana.isUltimate = gap.IsSignature;
            Way(arcana) = gap.Way;
            try { AttackDice.AsUse(arcana, gap.Row.Makes.Name, gap.Nth, () => gap.Row.Makes.Invoke(arcana, gap.Args)); }
            finally
            {
                _again = null;
                arcana.isUltimate = isSignature;
                Way(arcana) = way;
            }
            ThrottledLog.Info("gap-late", $"[WallGaps] P{arcana.parent.playerID}: {arcana.skillID} makes its number {gap.Nth} at {place} too, as on the host", burst: 5);
        }

        // Three positions, then whether it strikes as one in a wall does, and whether it is one of the four.
        private static void ShadowMade(Player.UseChaosDrop __instance, bool __3, bool __4)
        {
            if (!__4) return;
            var gap = Next(__instance);
            if (gap == null) return;
            var shadow = Shadow(__instance);
            Vector2 at = shadow.transform.position;
            gap.Made = shadow;
            gap.At = at;
            gap.Free = !__3;
            gap.IsNear = !gap.Free || !Globals.CheckCircle(at, ShadowsRadius + Near, ChaosCollisions.layerAllWall);
#if DEBUG
            if (WallAt >= 0) gap.IsNear = true;
            if (WallAt == gap.Nth)
            {
                gap.Free = false;
                InAWall(shadow) = true;
            }
            Filled[gap.Nth] = shadow;
#endif
            if (NetManager.IsHost) Tell(gap);
            else if (gap.IsNear) _open.Add(gap);
        }

        private const float ShadowsRadius = 0.25f; // as UseChaosDrop.OnEnter

#if DEBUG
        /// <summary>Whether this shadow strikes as one in a wall does, null: not as it was told.</summary>
        internal static bool? StrikesInAWall(ChaosDropClone shadow) =>
            Does(shadow)?.currentStateName == (InAWall(shadow) ? "Hado" : "Drop") ? (bool?)null : InAWall(shadow);
#endif
    }
}
