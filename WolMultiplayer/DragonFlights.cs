using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A dragon of Aqua Dragon or Dragon Grade that finds nobody circles its wizard for eight seconds and bursts where it is then. No dice are in that:
    // each step goes by where the wizard and the dragon are and by its own clocks, so a little at the beginning was up to 7.8 units at the end (refused-sweep-water 2026-12-28_22-31-17, 150.0 and 150.3 s). Whom it goes for is in HunterSync, but nothing corrected its way.
    // Now the host says ten times a second where each one is, and a guest's flies there (DragonFlight). Also with somebody to go for.
    // That still left the last 0.3 s: the test put the enemies back 315 ms before the host's dragons burst, and 150 ms before the guest's, which are ahead and saw it later. So the host's had
    // turned towards them for twice as long, and the word of it came too late to be made up: 1.6 to 2.5 units apart (spells-water 2026-12-30_10-07-34, 281.8 and 282.1 s). Other tests had it
    // without such a jump (soak-versus-4p 2026-12-29_22-02-09, 532.6 s; what differed there is not traced). So the host says where each one burst, and the pieces of its body with it, and a guest's flies on until that word
    // is there (DragonEnd). The blows of a dragon are over as it bursts, but those of one that waits were not: in its last step it touched a wizard whom the host's, 0.3 units short of that, never
    // reached, and cried (moments-random-versus 2026-12-31_01-57-21, 41.2 s). So at its end a guest's touches nobody, and the word of the end says whether the host's did.
    // A dragon also cries at a thing that it breaks. The host's word broke a lamp post on a guest's screen while the guest's own dragon was still on its way there: it met nothing and was silent
    // (moments-random-versus 2027-01-01_17-06-38, 115.0 s). So that cry is owed, like the burst of an arc of fire (OwedBursts).
    // And it cries in the middle of its flight, and there a touch can be a graze: the host's two dragons brushed a knight with their heads, 1.4 units from his middle, and cried. On the guest the heads
    // just missed him and the bodies behind them struck, which the game lets happen in silence (moments-1 2027-01-02_01-33-23, 284.4 s). So the word of where each one is says when it last cried.
    [ModFeature]
    internal static class DragonFlights
    {
        private const float EverySec = 0.1f;

        private sealed class Flying
        {
            public AquaDragon It = null!;
            public Rigidbody2D Body = null!;
            public byte Caster, Number;
            public ushort Cast;
            public readonly DragonFlight Way = new DragonFlight();
            public float Waited;        // guest: seconds that were added to its clock
            public DragonEnd? End;      // guest: the host's has burst
            public bool IsPast;         // guest: it touches nobody any more
            public float CriedAt = -DragonEnd.CryRestSec; // at a touch
            public float CriedAge;      // how old it was then; 0: never
            public float HostCried;     // guest: how old the host's was
        }

        private static readonly List<Flying> _all = new List<Flying>();
        private static readonly List<DragonPlace> _places = new List<DragonPlace>(); // host
        private static readonly AccessTools.FieldRef<AquaDragon, Vector2> Heads = AccessTools.FieldRefAccess<AquaDragon, Vector2>("currentVector");
        private static readonly AccessTools.FieldRef<AquaDragon, int> Life = AccessTools.FieldRefAccess<AquaDragon, int>("lifeStopwatchID");
        private static readonly System.Type Hunting = AccessTools.Inner(typeof(AquaDragon), "AttackState"); // before those that look into it
        private static readonly AccessTools.FieldRef<AquaDragon, FSM?> States = AccessTools.FieldRefAccess<AquaDragon, FSM?>("fsm");
        private static readonly OwedBursts _owedCries = new OwedBursts();
        private static readonly System.Reflection.MethodInfo Strikes = AccessTools.DeclaredMethod(Hunting, "OnTargetHit");
        private static float _next;
#if DEBUG
        internal static int CriesTold; // for shots-apart: heard by the word
#endif
        private const int Tells = 3; // the word is not repeated when it is lost
        private static readonly List<KeyValuePair<int, byte[]>> _ends = new List<KeyValuePair<int, byte[]>>(); // host: how often still
        private static readonly AccessTools.FieldRef<AquaDragon, Attack> Blow = AccessTools.FieldRefAccess<AquaDragon, Attack>("attack");
        private static readonly System.Reflection.FieldInfo CryRests = AccessTools.Field(Hunting, "audioStopwatch");
        private static readonly AccessTools.FieldRef<AquaDragon, Tuple<Transform, Attack>[]> Pieces = AccessTools.FieldRefAccess<AquaDragon, Tuple<Transform, Attack>[]>("atkTransArr");

        // By the clock after which it bursts, not by the time since it was made: after a standstill of the host's game a guest sets that clock back (LostTimeSync),
        // and its dragon was half a second older than any word of the host's by the end. It flew on alone, up to 10 units (spells-water 2026-12-29_12-09-08, 144 to 147 s).
        // Null: that clock has not begun yet, or has run out.
        private static float? AgeOf(AquaDragon dragon) => ChaosStopwatch.entries.TryGetValue(Life(dragon), out var clock) ? LastingThings.Ran(clock) : null;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.DragonFlight, (from, data) =>
            {
                if (DragonFlightWire.IsEnd(data)) HearEnd(DragonFlightWire.ReadEnd(data));
                else Hear(DragonFlightWire.Read(data));
            });
            Pump.Add(604, "dragons", () => Tell());
            Pump.Add(653, "last flight of dragons", WaitForTheEnd); // the news is delivered at 650
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_all, dragon => dragon.It == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(AquaDragon), "FixedUpdate"), prefix: new HarmonyMethod(typeof(DragonFlights), nameof(Step)));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(AquaDragon), "DeadState"), "OnEnter"), prefix: new HarmonyMethod(typeof(DragonFlights), nameof(Bursts)));
            h.Patch(Strikes, prefix: new HarmonyMethod(typeof(DragonFlights), nameof(Touches)), postfix: new HarmonyMethod(typeof(DragonFlights), nameof(Touched)));
        }

        // The game cries at a touch, but not again so soon.
        private static void Touches(State<AquaDragon> __instance, out bool __state) => __state = CryRests.GetValue(__instance) is ChaosQuickStopwatch rests && !rests.IsRunning;

        private static void Touched(State<AquaDragon> __instance, bool __state)
        {
            if (__state && _all.Count > 0 && _all.Find(f => ReferenceEquals(f.It, __instance.parent)) is Flying one) HasCried(one);
        }

        private static void HasCried(Flying one)
        {
            one.CriedAt = Time.time;
            if (AgeOf(one.It) is float ran) one.CriedAge = ran + one.Waited;
        }

        // Guest: the host's touched somebody in the middle of its flight, and this one went by.
        private static void CriesAsTheHosts(Flying one)
        {
            HasCried(one);
            if (CryRests.GetValue(States(one.It)!.GetState("Attack")) is ChaosQuickStopwatch rests) rests.IsRunning = true; // as the game does it: a touch right after this is silent
            SoundManager.PlayWithDistAndSPR("AquaWhoosh", one.It.transform.position, 1f);
#if DEBUG
            CriesTold++;
#endif
        }

        // Guest, in each step of the physics. One whose clock is set back, as after a standstill of the host's game, strikes again.
        private static void EndBlows(Flying one)
        {
            if (!ChaosStopwatch.entries.TryGetValue(Life(one.It), out var clock)) return;
            bool past = DragonEnd.IsPast(clock.endTime - StandingThings.Now(), one.Waited);
            if (past == one.IsPast) return;
            one.IsPast = past;
            var head = Blow(one.It);
            if (head != null && head.collider != null) head.collider.enabled = !past;
            foreach (var piece in Pieces(one.It) ?? new Tuple<Transform, Attack>[0])
                if (piece != null && piece.Second != null && piece.Second.collider != null) piece.Second.collider.enabled = !past;
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.DragonFlights");
#endif
        }

        private static void OnSessionEnd()
        {
            _all.Clear();
            _places.Clear();
            _ends.Clear();
            _owedCries.Clear();
            _next = 0f;
#if DEBUG
            CriesTold = 0;
#endif
        }

        /// <summary>A cast has made this one.</summary>
        internal static void Follow(AquaDragon dragon, byte caster, ushort cast, byte number)
        {
            _all.RemoveAll(f => f.It == null);
            var body = dragon.GetComponent<Rigidbody2D>();
            if (body != null) _all.Add(new Flying { It = dragon, Body = body, Caster = caster, Cast = cast, Number = number });
        }

        // Before the game puts a splash where it is and where each piece is.
        private static void Bursts(State<AquaDragon> __instance)
        {
            var dragon = __instance.parent;
            if (dragon == null || !NetManager.SessionActive || !(_all.Find(f => ReferenceEquals(f.It, dragon)) is Flying one)) return;
            var pieces = Pieces(dragon) ?? new Tuple<Transform, Attack>[0];
            if (NetManager.IsHost)
            {
                var end = new DragonEnd { Caster = one.Caster, Cast = one.Cast, Number = one.Number, Cried = Time.time - one.CriedAt <= DragonEnd.CryToldSec, At = new float[2 * (1 + pieces.Length)] };
                for (int i = 0; i <= pieces.Length; i++)
                {
                    Vector2 at = (i == 0 ? dragon.transform : pieces[i - 1].First).position;
                    end.At[2 * i] = at.x;
                    end.At[2 * i + 1] = at.y;
                }
                _ends.Add(new KeyValuePair<int, byte[]>(Tells, DragonFlightWire.WriteEnd(end)));
                return;
            }
            if (one.End == null)
            {
                if (NetManager.IsConnected) ThrottledLog.Info("dragon-end", $"[Sync] a dragon of slot {one.Caster} bursts without the host's word of where");
                return;
            }
            if (DragonEnd.CriesNow(one.End.Cried, Time.time - one.CriedAt))
            {
                SoundManager.PlayWithDistAndSPR("AquaWhoosh", new Vector2(one.End.At[0], one.End.At[1]), 1f);
#if DEBUG
                CriesTold++;
#endif
            }
            // The pieces hang on it, so it goes first.
            for (int i = 0; i <= pieces.Length && 2 * i < one.End.At.Length; i++)
            {
                var thing = i == 0 ? dragon.transform : pieces[i - 1].First;
                thing.position = new Vector3(one.End.At[2 * i], one.End.At[2 * i + 1], thing.position.z);
            }
        }

        private static void HearEnd(DragonEnd end)
        {
            var one = _all.FindLast(f => f.It != null && f.Caster == end.Caster && f.Cast == end.Cast && f.Number == end.Number);
            if (one != null) one.End = end;
        }

        /// <summary>Guest: the host's word has broken something here with a blow of water.</summary>
        internal static void WaterBroke(Vector2 at)
        {
            if (_all.Count > 0) _owedCries.Owe(at.x, at.y, NearestHunter(at, out _), Time.time);
        }

        private static void CryAsOwed() => _owedCries.Look(Time.time, (x, y) => NearestHunter(new Vector2(x, y), out _), (x, y) =>
        {
            // With nobody it is as at a thing that breaks: the dragon looks for its target anew, and cries if it has not just done so.
            if (NearestHunter(new Vector2(x, y), out var one) <= OwedBursts.Passes) Strikes.Invoke(States(one!.It)!.currentState, new object?[] { null });
        });

        // How far off the head of the nearest one is that strikes what it meets.
        private static float NearestHunter(Vector2 at, out Flying? nearest)
        {
            nearest = null;
            float least = float.MaxValue;
            foreach (var one in _all)
            {
                if (one.It == null || one.IsPast || !Hunting.IsInstanceOfType(States(one.It)?.currentState)) continue;
                float away = Vector2.Distance(one.It.transform.position, at);
                if (away >= least) continue;
                least = away;
                nearest = one;
            }
            return least;
        }

        private static void WaitForTheEnd()
        {
            if (_owedCries.Any) CryAsOwed();
            if (_all.Count == 0 || !NetManager.IsConnected || NetManager.IsHost) return;
            foreach (var one in _all)
            {
                if (one.It == null || !ChaosStopwatch.entries.TryGetValue(Life(one.It), out var clock)) continue;
                float left = clock.endTime - StandingThings.Now(), longer = left > 0f ? DragonEnd.Longer(one.End != null, left, one.Waited, HostsWord.Longer(one.Waited)) : 0f;
                clock.endTime += longer;
                one.Waited += longer;
            }
        }

        private static void TellEnds()
        {
            for (int i = _ends.Count - 1; i >= 0; i--)
            {
                NetManager.SendMsg(MsgType.DragonFlight, _ends[i].Value);
                if (_ends[i].Key > 1) _ends[i] = new KeyValuePair<int, byte[]>(_ends[i].Key - 1, _ends[i].Value);
                else _ends.RemoveAt(i);
            }
        }

        private static void Tell()
        {
            if (_ends.Count > 0 && NetManager.IsHost && NetManager.SessionActive) TellEnds();
            if (_all.Count == 0 || !NetManager.IsHost || !NetManager.SessionActive || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + EverySec;
            _all.RemoveAll(f => f.It == null);
            _places.Clear();
            foreach (var one in _all)
            {
                if (!(AgeOf(one.It) is float age)) continue;
                Vector2 at = one.Body.position, way = Heads(one.It);
                _places.Add(new DragonPlace
                {
                    Caster = one.Caster, Cast = one.Cast, Number = one.Number, AgeMs = WireFit.Ms("age of a dragon", age),
                    X = at.x, Y = at.y, Way = SharedRun.Way(way.x, way.y),
                    CriedMs = one.CriedAge > 0f ? WireFit.Ms("age of a dragon at its cry", one.CriedAge) : (ushort)0
                });
            }
            if (_places.Count > 0) NetManager.SendMsg(MsgType.DragonFlight, DragonFlightWire.Write(_places));
        }

        private static void Hear(List<DragonPlace> places)
        {
            foreach (var place in places)
            {
                var one = _all.FindLast(f => f.It != null && f.Caster == place.Caster && f.Cast == place.Cast && f.Number == place.Number);
                if (one == null) continue;
                one.Way.Hears(place);
                one.HostCried = Mathf.Max(one.HostCried, place.CriedMs / 1000f);
            }
        }

        private static void Step(AquaDragon __instance)
        {
            if (_all.Count == 0 || !NetManager.IsConnected || NetManager.IsHost) return;
            var one = _all.Find(f => ReferenceEquals(f.It, __instance));
            if (one == null) return;
            EndBlows(one);
            if (!(AgeOf(__instance) is float ran)) return;
            float age = ran + one.Waited;
            if (DragonEnd.Owes(one.HostCried, one.CriedAge, age)) CriesAsTheHosts(one);
            Vector2 at = one.Body.position, way = Heads(__instance);
            one.Way.Is(age, at.x, at.y, Mathf.Atan2(way.y, way.x));
            one.Way.Step(out float x, out float y, out float turn);
            if (x != 0f || y != 0f) one.Body.position = at + new Vector2(x, y);
            if (turn != 0f) Heads(__instance) = Quaternion.Euler(0f, 0f, turn * Mathf.Rad2Deg) * way;
        }
    }
}
