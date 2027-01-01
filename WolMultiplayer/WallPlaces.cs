using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Three arcana ask the game for a place some units away, and get their own place back if a wall is too near there (Globals.GetFailSafeLinecastVector). A
    // wizard stands up to a tenth of a unit elsewhere on another screen, and at the edge of a wall that turns the answer over. The great meteor storm then had
    // a cloud of 18 meteors more or less, and all the dice after it were others: 39 meteors on the player's screen alone and 57 on the host's alone (moments-random-refused
    // 2026-12-28_15-34-31, seed 2, 70 to 74 s). A trap of Flame Trap came down on its wizard instead of units away, and a boulder a unit beside.
    // So the host says for each of these places whether a wall was there (ShotEvent.WallPlaces). Nothing waits for that: what stands already is put right.
    [ModFeature]
    internal static class WallPlaces
    {
        private const float RemembersSec = 5f; // a storm lasts about two

        private sealed class Cast
        {
            public Player.SkillState Arcana = null!;
            public int Slot;
            public CastId Id;
            public float At;
            public int Free;  // bit n: no wall at the nth place, by this screen
            public int? Told; // the same by the host
            public int Asked;
            public readonly List<Vector2> From = new List<Vector2>(), Far = new List<Vector2>();
            public readonly List<FlameTrap?> Traps = new List<FlameTrap?>();
            // Of a storm
            public object? Steps;
            public int Seed, Struck, Way;
            public bool FarOne, Ordered;
            public readonly Dictionary<int, MeteorRainCloud> Clouds = new Dictionary<int, MeteorRainCloud>();
#if DEBUG
            public readonly HashSet<string> Astray = new HashSet<string>();
#endif
            public readonly List<int> Left = new List<int>(); // the numbers of the places in the game's list

            public bool IsFree(int n) => ((Told ?? Free) >> n & 1) != 0;
        }

        private static Cast? _now; // it asks at this moment
        private static readonly List<Cast> _casts = new List<Cast>();
        private static readonly List<KeyValuePair<float, ShotPlace>> _told = new List<KeyValuePair<float, ShotPlace>>(); // before the cast began here

#if DEBUG
        internal static int Corrected; // places that the host's word turned over, for wall-places
        internal static int InTime;    // places that this screen took otherwise, but the host's word was there first: nothing to put right
        internal static readonly HashSet<string> Wrong = new HashSet<string>(); // the casts of both: arcana, wizard and number
        internal static int Lie = 0;   // these bits are turned over by this screen, as if its wizard stood a little elsewhere
#endif

        private static readonly Type Storm = typeof(Player.SummonMeteorStrikeState).GetNestedTypes(AccessTools.all).First(t => t.Name.StartsWith("<CreateMeteorStorm>"));
        private static FieldInfo Of(string name) => AccessTools.Field(Storm, name) ?? throw new MissingFieldException(Storm.Name, name);
        private static readonly FieldInfo Stage = Of("$PC"), WayNow = Of("<i>__1"), Middle = Of("givenPosition"), Ahead = Of("givenVector"), Places = Of("<locList>__0"), Its = Of("$this");
        private static readonly MethodInfo MakeCloud = AccessTools.DeclaredMethod(typeof(Player.SummonMeteorStrikeState), "CreateMeteorCloud");
        private static readonly AccessTools.FieldRef<Player.SummonMeteorStrikeState, MeteorRainCloud> NewCloud =
            AccessTools.FieldRefAccess<Player.SummonMeteorStrikeState, MeteorRainCloud>("curMeteorCloud");
        private static readonly AccessTools.FieldRef<Player.UseFlameTrap, FlameTrap> NewTrap = AccessTools.FieldRefAccess<Player.UseFlameTrap, FlameTrap>("currentFT");
        private static readonly AccessTools.FieldRef<FlameTrap, Vector2> TrapPlace = AccessTools.FieldRefAccess<FlameTrap, Vector2>("currentPosition");
        private static readonly AccessTools.FieldRef<Player.UseThrowBoulder, Vector2> RisesFrom = AccessTools.FieldRefAccess<Player.UseThrowBoulder, Vector2>("spawnPosition");
        private static readonly AccessTools.FieldRef<Player.UseThrowBoulder, Vector2> RisesTo = AccessTools.FieldRefAccess<Player.UseThrowBoulder, Vector2>("throwPosition");

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_meteors, (cloud, _) => cloud == null);
            // After AttackDice and CastMakers have said whose work this is: a cloud that is made up for belongs to the same cast.
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(WallPlaces), name) { priority = Priority.Last };
            h.Patch(AccessTools.DeclaredMethod(Storm, "MoveNext"), prefix: Own(nameof(StormStep)), transpiler: Own(nameof(AskHere)), finalizer: Own(nameof(Done)), ilmanipulator: null);
            h.Patch(MakeCloud, postfix: Own(nameof(CloudMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MeteorRainCloud), "CreateMeteorRain"), postfix: Own(nameof(MeteorMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlameTrap), "ExecuteSkill"), prefix: Own(nameof(Begins)), postfix: Own(nameof(Tell)), transpiler: Own(nameof(AskHere)), finalizer: Own(nameof(Done)), ilmanipulator: null);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlameTrap), "CreateFlameTrap"), postfix: Own(nameof(TrapMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThrowBoulder), "OnEnter"), prefix: Own(nameof(Begins)), postfix: Own(nameof(Tell)), transpiler: Own(nameof(AskHere)), finalizer: Own(nameof(Done)), ilmanipulator: null);
        }

        // The meteors that each cloud has let go of: if the cloud moves or goes, so do those that have not struck yet.
        private static readonly Dictionary<MeteorRainCloud, List<MeteorRain>> _meteors = new Dictionary<MeteorRainCloud, List<MeteorRain>>();
        private static readonly AccessTools.FieldRef<MeteorRainCloud, MeteorRain> NewMeteor = AccessTools.FieldRefAccess<MeteorRainCloud, MeteorRain>("curMeteorRain");
        private static readonly AccessTools.FieldRef<MeteorRain, bool> HasStruck = AccessTools.FieldRefAccess<MeteorRain, bool>("destroyQueued");

        private static void MeteorMade(MeteorRainCloud __instance)
        {
            if (!NetManager.SessionActive || NetManager.IsHost) return;
            if (!_meteors.TryGetValue(__instance, out var all))
            {
                foreach (var gone in _meteors.Keys.Where(cloud => cloud == null).ToList()) _meteors.Remove(gone);
                _meteors[__instance] = all = new List<MeteorRain>();
            }
            all.Add(NewMeteor(__instance));
        }

        internal static List<MeteorRain> InTheAir(MeteorRainCloud cloud) =>
            _meteors.TryGetValue(cloud, out var all) ? all.FindAll(meteor => meteor != null && !HasStruck(meteor)) : new List<MeteorRain>();

        private static void OnSceneLoaded(string scene) => Forget();
        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            _casts.RemoveAll(one => GoneThings.IsGone(one.Arcana));
            if (_now != null && GoneThings.IsGone(_now.Arcana)) _now = null;
        }

        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
#if DEBUG
            InTime = 0;
            Wrong.Clear();
#endif
            _casts.Clear();
            _told.Clear();
            _meteors.Clear();
            _now = null;
        }

        private static IEnumerable<CodeInstruction> AskHere(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            var all = code.ToList();
            void Instead(string of, Func<MethodInfo, bool> old, string mine)
            {
                var calls = all.Where(one => one.opcode == OpCodes.Call && one.operand is MethodInfo method && old(method)).ToList();
                if (calls.Count != 1) throw new InvalidOperationException($"{original.DeclaringType!.Name}.{original.Name} calls {of} {calls.Count} times, not once");
                calls[0].operand = AccessTools.Method(typeof(WallPlaces), mine);
            }
            Instead("GetFailSafeLinecastVector", m => m.Name == "GetFailSafeLinecastVector", nameof(PlaceFrom));
            if (original.DeclaringType == Storm)
            {
                Instead("Shuffle", m => m.Name == "Shuffle", nameof(Order));
                Instead("RandBool", m => m.Name == "get_RandBool", nameof(TwoAtOnce));
            }
            return all;
        }

        private static Cast? NewCast(Player.SkillState arcana)
        {
            int slot = arcana.parent != null ? arcana.parent.playerID : -1;
            if (!NetManager.SessionActive || slot < 0 || slot >= NetManager.MaxSlots) return null;
            _casts.RemoveAll(one => Time.unscaledTime - one.At > RemembersSec);
            _told.RemoveAll(one => Time.unscaledTime - one.Key > RemembersSec);
            var cast = new Cast { Arcana = arcana, Slot = slot, At = Time.unscaledTime };
            _casts.Add(cast);
            return cast;
        }

        /// <summary>A cast begins under the name of one that never was. The host's word is about this one.</summary>
        internal static void NamedAgain(int slot, CastId cast) => _casts.RemoveAll(one => one.Slot == slot && one.Id.Equals(cast));

        // Not before the cast has its number: a boulder gets that inside OnEnter.
        private static void Name(Cast cast)
        {
            if (cast.Id.IsKnown) return;
            cast.Id = AttackDice.LastCast(cast.Slot, Array.IndexOf(cast.Arcana.parent.assignedSkills, cast.Arcana));
            if (NetManager.IsHost) return;
            int at = _told.FindIndex(one => one.Value.IsWallsOf((byte)cast.Slot, cast.Id.Press, cast.Id.Number));
            if (at < 0) return;
            cast.Told = _told[at].Value.Walls;
            _told.RemoveAt(at);
        }

        private static void Begins(Player.SkillState __instance) => _now = NewCast(__instance);

        // No state of Harmony's: AttackDice has patches with one on the same methods, in a class of its own.
        private static void Done() => _now = null;

        private static void Tell(Player.SkillState __instance)
        {
            if (_now == null || !ReferenceEquals(_now.Arcana, __instance)) return;
            Name(_now);
            if (NetManager.IsHost) Send(_now);
        }

        private static void Send(Cast cast) => NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
        {
            What = ShotEvent.WallPlaces, By = (byte)cast.Slot, Enemy = cast.Id.Press, Number = cast.Id.Number, State = (byte)cast.Free, Heading = (byte)(cast.Free >> 8)
        }));

        private static bool HasRoom(Vector2 from, Vector2 way, float far, LayerMask walls, int nth)
        {
            bool free = Globals.GetFailSafeLinecastVector(from, way, far, walls) != from;
#if DEBUG
            if ((Lie >> nth & 1) != 0)
            {
                free = !free;
                Diagnostics.SyncRecorder.PlacesLied();
            }
#endif
            return free;
        }

        // Instead of Globals.GetFailSafeLinecastVector: the place that far away, or the first one if a wall is there.
        private static Vector2 PlaceFrom(Vector2 from, Vector2 way, float far, LayerMask walls)
        {
            var cast = _now;
            if (cast == null) return Globals.GetFailSafeLinecastVector(from, way, far, walls);
            Name(cast);
            int nth = cast.Steps != null ? cast.Way : cast.Asked++;
            if (HasRoom(from, way, far, walls, nth)) cast.Free |= 1 << nth;
            else cast.Free &= ~(1 << nth);
            var there = Globals.GetLinecastVector(from, from + way * far, walls);
            while (cast.From.Count <= nth) { cast.From.Add(from); cast.Far.Add(there); }
#if DEBUG
            if (cast.Told != null && (cast.Free >> nth & 1) != (cast.Told.Value >> nth & 1))
            {
                InTime++;
                Wrong.Add(NameOf(cast));
            }
#endif
            cast.FarOne = true;
            // AttackDice counts the steps in which something was rolled or made. So this one counts with a cloud and without.
            if (cast.Steps != null) _ = UnityEngine.Random.value;
            return cast.IsFree(nth) ? there : from;
        }

        /// <summary>Guest: the host's word.</summary>
        internal static void Hear(ShotPlace news)
        {
            var cast = _casts.Find(one => one.Id.IsKnown && news.IsWallsOf((byte)one.Slot, one.Id.Press, one.Id.Number));
            if (cast == null)
            {
                _told.Add(new KeyValuePair<float, ShotPlace>(Time.unscaledTime, news));
                return;
            }
            int before = cast.Told ?? cast.Free;
            cast.Told = news.Walls;
            if (cast.Steps != null) return; // its next step does it
            for (int nth = 0; nth < cast.From.Count; nth++)
            {
                if ((before >> nth & 1) == (news.Walls >> nth & 1)) continue;
                Vector2 at = cast.IsFree(nth) ? cast.Far[nth] : cast.From[nth];
                if (cast.Arcana is Player.UseThrowBoulder boulder)
                {
                    RisesFrom(boulder) = at; // it is moved between the two in every step until it is thrown
                    RisesTo(boulder) = at + Vector2.up;
                }
                else if (nth < cast.Traps.Count && cast.Traps[nth] is FlameTrap trap && trap != null)
                {
                    trap.transform.position = at;
                    TrapPlace(trap) = at;
                }
                Note(cast, nth);
            }
        }

#if DEBUG
        private static string NameOf(Cast cast) => $"{cast.Arcana.skillID}-{cast.Slot}-{cast.Id.Press}-{cast.Id.Number}";
#endif

        private static void Note(Cast cast, int nth)
        {
#if DEBUG
            Corrected++;
            Wrong.Add(NameOf(cast));
#endif
            ThrottledLog.Info("wall-places", $"[AttackDice] P{cast.Slot}: {cast.Arcana.skillID}, place {nth}: {(cast.IsFree(nth) ? "no wall" : "a wall")} there on the host, unlike here");
        }

        private static void TrapMade(Player.UseFlameTrap __instance)
        {
            if (_now == null || _now.Asked == 0) return; // an upgraded one has one more, under its wizard
            while (_now.Traps.Count < _now.Asked - 1) _now.Traps.Add(null);
            _now.Traps.Add(NewTrap(__instance));
        }

        // ---- the great meteor storm ----

        private static void StormStep(object __instance)
        {
            _now = null;
            if (!NetManager.SessionActive) return;
            int stage = (int)Stage.GetValue(__instance);
            var cast = _casts.Find(one => ReferenceEquals(one.Steps, __instance));
            if (stage == 0 && cast == null)
            {
                cast = NewCast((Player.SummonMeteorStrikeState)Its.GetValue(__instance));
                if (cast == null) return;
                cast.Steps = __instance;
                Name(cast);
                cast.Seed = AttackRolls.OfWizard(cast.Slot, cast.Id.Press, cast.Id.Number, "storm").Seed;
                Vector2 middle = (Vector2)Middle.GetValue(__instance), ahead = (Vector2)Ahead.GetValue(__instance);
                // All at once and before the first cloud, so that the word is early: the storm needs a frame for each way.
                for (int way = 0; way < StormOrder.Ways; way++)
                {
                    Vector2 to = Globals.GetRotatedCircleVector(StormOrder.Ways, way, ahead);
                    cast.From.Add(middle);
                    cast.Far.Add(Globals.GetLinecastVector(middle, middle + to * FarOff, ChaosCollisions.layerAllWall));
                    if (HasRoom(middle, to, FarOff, ChaosCollisions.layerAllWall, way)) cast.Free |= 1 << way;
                }
                if (NetManager.IsHost) Send(cast);
            }
            if (cast == null) return;
            cast.At = Time.unscaledTime;
            cast.FarOne = false;
            cast.Way = stage == 0 ? 0 : (int)WayNow.GetValue(__instance) + 1;
            _now = cast;
            if (stage != 0 && Places.GetValue(__instance) is List<Vector2> places) PutRight(cast, places);
        }

        private const float FarOff = 10f; // the game's

        // Before the next step: what the host's word says of the ways that are done.
        private static void PutRight(Cast cast, List<Vector2> places)
        {
            while (cast.Left.Count > places.Count) cast.Left.RemoveAt(0); // struck since
            if (cast.Told == null) return;
            for (int way = 0; way < StormOrder.Ways && way < cast.Way; way++)
            {
                int number = StormOrder.NumberOf(way, true);
                bool stands = cast.Clouds.TryGetValue(number, out var cloud);
                if (stands == cast.IsFree(way)) continue;
                Note(cast, way);
                if (stands)
                {
                    if (cloud != null)
                    {
                        foreach (var meteor in InTheAir(cloud)) CastThings.End(meteor);
                        CastThings.End(cloud);
                    }
                    cast.Clouds.Remove(number);
                    int at = cast.Left.IndexOf(number);
                    if (at < 0) continue;
                    cast.Left.RemoveAt(at);
                    places.RemoveAt(at);
                    continue;
                }
                int place = cast.Ordered ? StormOrder.PlaceFor(cast.Seed, number, cast.Left) : cast.Left.Count;
                int now = cast.Way;
                cast.Way = way;
                cast.FarOne = true;
                AttackDice.Aside(() => MakeCloud.Invoke(cast.Arcana, new object[] { cast.Far[way], MeteorsOfACloud, true, true }));
                cast.Way = now;
                cast.FarOne = false;
                cast.Left.RemoveAt(cast.Left.Count - 1); // CloudMade put it at the end
                cast.Left.Insert(place, number);
                places.Insert(place, cast.Far[way]);
            }
        }

        private const int MeteorsOfACloud = 12; // the game's

        private static void CloudMade(Player.SummonMeteorStrikeState __instance)
        {
            var cast = _now;
            if (cast?.Steps == null) return;
            int number = StormOrder.NumberOf(cast.Way, cast.FarOne);
            var cloud = NewCloud(__instance);
            cast.Clouds[number] = cloud;
            cast.Left.Add(number);
            AttackDice.Give(cloud, AttackRolls.OfThing(cast.Seed, number).Seed); // it rolls first in Start
        }

        // Instead of the game's shuffle.
        private static void Order(IList<Vector2> places)
        {
            var cast = _now;
            if (cast?.Steps == null || cast.Left.Count != places.Count)
            {
                Chaos.ListExtensions.ListExtension.Shuffle(places);
                return;
            }
            var where = new Dictionary<int, Vector2>();
            for (int i = 0; i < places.Count; i++) where[cast.Left[i]] = places[i];
            var order = StormOrder.Of(cast.Seed, cast.Left);
            cast.Left.Clear();
            cast.Left.AddRange(order);
            for (int i = 0; i < places.Count; i++) places[i] = where[order[i]];
            cast.Ordered = true;
        }

        private static bool TwoAtOnce() => _now?.Steps == null ? Globals.RandBool : StormOrder.Twice(_now.Seed, _now.Struck++);

        /// <summary>
        /// Guest: the host's word has moved the middle of a storm that has begun (WallReach). The clouds that are made and their places in the game's list
        /// were set out from the old one; what comes later reads the new one. A cloud far off stands where its way meets a wall, and from the new middle that is not
        /// as far beside as the middle itself: moved by the same step, one stood 4 units short of the host's (wall-places-versus 2026-12-29_15-04-25).
        /// </summary>
        internal static void MiddleMoved(Player.SkillState arcana, Vector2 old, Vector2 right, Action<Transform, Vector2> move)
        {
            var cast = _casts.FindLast(one => ReferenceEquals(one.Arcana, arcana) && one.Steps != null);
            if (cast == null) return;
            var ahead = (Vector2)Ahead.GetValue(cast.Steps);
            var before = cast.Far.ToArray();
            for (int way = 0; way < cast.From.Count; way++)
            {
                cast.From[way] = right;
                cast.Far[way] = Globals.GetLinecastVector(right, right + Globals.GetRotatedCircleVector(StormOrder.Ways, way, ahead) * FarOff, ChaosCollisions.layerAllWall);
            }
            Vector2 Step(int cloud) => StormOrder.FarWayOf(cloud) is int way && way >= 0 && way < before.Length ? cast.Far[way] - before[way] : right - old;
            foreach (var cloud in cast.Clouds)
                if (cloud.Value != null && cloud.Value.gameObject.activeInHierarchy) move(cloud.Value.transform, Step(cloud.Key));
            if (!(Places.GetValue(cast.Steps) is List<Vector2> places)) return;
            while (cast.Left.Count > places.Count) cast.Left.RemoveAt(0); // struck since
            for (int i = 0; i < places.Count; i++) places[i] += i < cast.Left.Count ? Step(cast.Left[i]) : right - old;
        }

#if DEBUG
        private static readonly AccessTools.FieldRef<MeteorRainCloud, Vector2> RainsAt = AccessTools.FieldRefAccess<MeteorRainCloud, Vector2>("currentPosition");

        /// <summary>For wall-places, in every frame, for a cloud is gone half a second after its last meteor. Those of every other way stand five units from the middle, wall or not, those far off
        /// where their way ends: one that stayed with an old middle does not. And a cloud's meteors fall round the place that it noted, not round where it stands.</summary>
        internal static void LookAtClouds(int slot)
        {
            var cast = _casts.FindLast(one => one.Slot == slot);
            if (cast?.Steps == null) return;
            var middle = (Vector2)Middle.GetValue(cast.Steps);
            foreach (var one in cast.Clouds)
            {
                if (one.Value == null || !one.Value.gameObject.activeInHierarchy) continue;
                Vector2 at = one.Value.transform.position;
                int far = StormOrder.FarWayOf(one.Key);
                if (far >= 0 ? Vector2.Distance(at, cast.Far[far]) > 0.3f : one.Key % 2 == 0 && Mathf.Abs((at - middle).magnitude - 5f) > 0.3f) cast.Astray.Add(" astray" + one.Key);
                if (RainsAt(one.Value) != Vector2.zero && Vector2.Distance(RainsAt(one.Value), at) > 0.3f) cast.Astray.Add(" rains-beside" + one.Key);
            }
        }

        /// <summary>For wall-places: where the things of this wizard's last cast of that kind stand or stood, in one line. The places are the wizard's own on each screen: only the numbers are the same.</summary>
        internal static string Stood(int slot)
        {
            var cast = _casts.FindLast(one => one.Slot == slot);
            if (cast == null) return "nothing";
            if (cast.Steps != null)
            {
                return "clouds " + string.Join(" ", cast.Clouds.Keys.OrderBy(n => n).Select(n => n.ToString()).ToArray())
                    + string.Concat(cast.Astray.ToArray());
            }
            var far = Enumerable.Range(0, cast.From.Count).Select(nth =>
            {
                Vector2 at = cast.Arcana is Player.UseThrowBoulder boulder ? RisesFrom(boulder) : cast.Traps[nth] is FlameTrap trap && trap != null ? (Vector2)trap.transform.position : cast.From[nth];
                return (at - cast.From[nth]).magnitude > 0.05f ? "far" : "near";
            });
            return cast.Arcana.skillID + " " + string.Join(" ", far.ToArray());
        }
#endif
    }
}
