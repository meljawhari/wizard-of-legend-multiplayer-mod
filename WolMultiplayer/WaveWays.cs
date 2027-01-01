using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some waves turn towards somebody, a little with each piece, from where the last piece came up. So a small difference between the screens grows:
    // a wave passes on the other side of whom it hunts, and comes back another way.
    //   - The signature of Ice Wave carries the enemy along that it goes for: 6 units apart in the end (spells-water 2026-12-29_12-09-08, 214.4 s).
    //   - The ice that the ice boss dashes behind: up to 3.7 units (playthrough-rush 2026-12-29_03-47-30, 111.3 s). Its last quarter is in IceDashEnd.
    //   - The rocks of an earth mage: up to 1.4 units (attack-meets-1 2026-12-28_21-24-42, 467.9 s). Those of the earth boss's leap and the pressure waves of the
    //     air boss steer the same way.
    // Whom they hunt was the host's to say (AttackDice, EarthWaves, EnemyTarget), their way was not. Now the host says where its pieces came up and which way
    // the wave goes, ten times a second at most, and a guest's makes up half of what is missing with each of its next pieces, as the dragons do (DragonFlight).
    // The heading is told with its length: where a wave turns round it goes in steps of a third, and one that passes its wizard a piece later than the host's went on in
    // steps of half a unit (attack-meets-1 2026-12-29_13-40-33: 0.28 units apart at the ninth piece, 0.50 at the tenth).
    // Others come up where a body is that dashes: the trails of fire of the fire boss, the earth rogue's rocks, the flame rogue's fire. A copy that sets off a tenth of a second late, after a long
    // picture or in slow motion, is taken along to where the host's body is by now, and its trail began 3.2 to 3.9 units further on: the fire burnt where a guest saw none (own-kicks
    // 2026-12-30_18-04-26, 65.8, 71.4 and 73.9 s; so in each run before). The host says where each piece came up, and a guest's come up there. One that is not told yet comes up at the copy, as before.
    // The waves of a wizard that go straight are told as well. A copy that casts a little behind the host's has the whole wave beside the host's: an Ice Wave met a wall on both guests that the host's passed by,
    // 0.7 units aside, and the game sends one more wave back from each wall (soak-coop-3p 2026-12-29_07-31-13, 1141.7 s). Half of what is missing is made up with each piece, so by the fifth it is gone.
    // Not a wizard's own fire dash: a copy of a wizard follows its player in another way.
    // Not the rocks of Grasping Earth: they go straight at whom they are for and end there, never more than 0.7 units apart in 145 casts.
    // tools/PatchCheck (Waves.cs) knows all code of the game that makes a wave steer.
    [ModFeature]
    internal static class WaveWays
    {
        private const int StepMs = 50;   // a piece; both screens count the same, whatever it is
        private const float Part = 0.5f; // of what is missing, in each piece
        private const float Same = 0.0001f; // of a turn or a length: what reckoning leaves
        private const float WorthTelling = 0.5f; // in the log
        private const float EverySec = 0.09f;
        private const float EarlySec = 1f;

        private sealed class Going
        {
            public Wave It = null!;
            public int Number;
            public float ToldAt = -1f; // host
            public readonly DragonFlight Way = new DragonFlight(Part);
        }

        private static readonly List<Going> _all = new List<Going>();
        private static readonly TrailPlaces _trails = new TrailPlaces();
        private static readonly EarlyNews<WavePlace> _early = new EarlyNews<WavePlace>(EarlySec, 64); // of waves that are not here yet
        private static readonly AccessTools.FieldRef<Wave, int> Pieces = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Last = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Heads = AccessTools.FieldRefAccess<Wave, Vector2>("homingVector");
        private static readonly AccessTools.FieldRef<Wave, bool> Steering = AccessTools.FieldRefAccess<Wave, bool>("homing");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Moves = AccessTools.FieldRefAccess<Wave, Vector2>("moveVector");
        private static readonly AccessTools.FieldRef<Wave, float> StepLength = AccessTools.FieldRefAccess<Wave, float>("calculatedSpacing");
        private static readonly AccessTools.FieldRef<Wave, Transform?> GoesWith = AccessTools.FieldRefAccess<Wave, Transform?>("spawnTransform");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => NetManager.Handle(MsgType.WaveWay, (from, data) => Hear(WaveWayWire.Read(data)));

        // Every kind of wave calls this one for each piece.
        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_all, wave => wave.It == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(Wave), "ActivateWave"),
                prefix: new HarmonyMethod(typeof(WaveWays), nameof(ComesUp)), postfix: new HarmonyMethod(typeof(WaveWays), nameof(HasComeUp)));
        }

        private static void OnSceneLoaded(string scene) => OnSessionEnd();

        private static void OnSessionEnd()
        {
            _all.Clear();
            _trails.Clear();
            _early.Clear();
        }

        private static bool IsLed(Wave wave) => !(wave is GraspingEarthWave) && GoesWith(wave) == null && (Steering(wave) || WavesMeet.IsWizards(wave));

        // A straight wave goes by the way itself: the other is only reckoned for one that hunts. It is compared as it comes over the wire, or the rounding would turn it.
        private static Vector2 HeadingOf(Wave wave)
        {
            if (Steering(wave)) return Heads(wave);
            Vector2 way = Moves(wave);
            float turn = SharedRun.Way(way.x, way.y) * Mathf.PI / 128f;
            return WaveWayWire.LengthOf(WaveWayWire.PaceOf(way.magnitude)) * new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
        }

        private static void Head(Wave wave, Vector2 way)
        {
            if (Steering(wave)) Heads(wave) = way;
            else Moves(wave) = way;
        }

        /// <summary>It comes up where the body of this enemy is.</summary>
        internal static Enemy? LaidBy(Wave wave) => GoesWith(wave) is Transform body && body != null ? body.GetComponent<Enemy>() : null;

        // Without a body to go with, a wave comes up one step from its last place. So that is put one step before the host's, in the way that the pieces go: a blow of them pushes that way.
        // The first piece keeps the way that its maker gave it.
        private static Transform? PutWhereTheHostsCameUp(Wave wave)
        {
            if (LaidBy(wave) == null) return null;
            int number = WavesMeet.Number(wave);
            if (number == 0 || !_trails.Place(number, Pieces(wave) + 1, out float x, out float y)) return null;
            var body = GoesWith(wave);
            var place = new Vector2(x, y);
            if (Pieces(wave) > 0) Moves(wave) = (place - Last(wave)).normalized;
            Last(wave) = place - Moves(wave) * StepLength(wave);
            GoesWith(wave) = null;
            return body;
        }

        // Guest: the next piece comes up from the last one, so that is where it is set right.
        private static void ComesUp(Wave __instance, out Transform? __state)
        {
            __state = null;
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            __state = PutWhereTheHostsCameUp(__instance);
            if (__state != null || !IsLed(__instance) || !(Of(__instance) is Going one)) return;
            Vector2 at = Last(__instance), way = HeadingOf(__instance);
            float heads = Mathf.Atan2(way.y, way.x);
            one.Way.Is(Pieces(__instance) * StepMs / 1000f, at.x, at.y, heads, way.magnitude);
            one.Way.Step(out float x, out float y, out float turn, out float longer);
            Last(__instance) = at + new Vector2(x, y);
            if (Mathf.Abs(turn) > Same || Mathf.Abs(longer) > Same) Head(__instance, Mathf.Max(0f, way.magnitude + longer) * new Vector2(Mathf.Cos(heads + turn), Mathf.Sin(heads + turn)));
            if (x * x + y * y > WorthTelling * WorthTelling)
                ThrottledLog.Info("wave-way", $"[Sync] Piece {Pieces(__instance)} of wave {one.Number} is moved {Mathf.Sqrt(x * x + y * y):0.0} units towards the host's way.");
        }

        private static Going? Of(Wave wave)
        {
            var known = _all.Find(one => ReferenceEquals(one.It, wave));
            if (known != null) return known;
            int number = WavesMeet.Number(wave);
            if (number == 0) return null;
            _all.RemoveAll(one => one.It == null || !one.It.gameObject.activeInHierarchy);
            known = new Going { It = wave, Number = number };
            _all.Add(known);
            while (_early.TryTake(Time.time, place => place.Number == number, out var told)) known.Way.Hears(AtThatAge(told));
            return known;
        }

        private static void HasComeUp(Wave __instance, Transform? __state)
        {
            if (__state is Transform body) GoesWith(__instance) = body;
            if (!NetManager.IsConnected || !NetManager.IsHost) return;
            if (LaidBy(__instance) != null)
            {
                int number = WavesMeet.Number(__instance);
                Vector2 up = Last(__instance);
                if (number != 0) NetManager.SendMsg(MsgType.WaveWay, WaveWayWire.Write(new WavePlace { Number = number, Step = (ushort)Pieces(__instance), X = up.x, Y = up.y }));
                return;
            }
            if (!IsLed(__instance) || !(Of(__instance) is Going one) || Time.time - one.ToldAt < EverySec) return;
            one.ToldAt = Time.time;
            Vector2 at = Last(__instance), way = HeadingOf(__instance);
            NetManager.SendMsg(MsgType.WaveWay, WaveWayWire.Write(new WavePlace
            {
                Number = one.Number, Step = (ushort)Pieces(__instance), X = at.x, Y = at.y, Way = SharedRun.Way(way.x, way.y), Pace = WaveWayWire.PaceOf(way.magnitude)
            }));
        }

        private static void Hear(WavePlace place)
        {
            if (_all.FindLast(one => one.It != null && one.Number == place.Number) is Going known)
                known.Way.Hears(AtThatAge(place));
            else if (place.Pace != 0) _early.AddForgettingOldest(place, Time.time);
            else _trails.Hears(place.Number, place.Step, place.X, place.Y, Time.time);
        }

        private static DragonPlace AtThatAge(WavePlace place) => new DragonPlace
        {
            AgeMs = (ushort)Mathf.Min(place.Step * StepMs, ushort.MaxValue), X = place.X, Y = place.Y, Way = place.Way, Pace = WaveWayWire.LengthOf(place.Pace)
        };

#if DEBUG
        /// <summary>For the test: a guest has heard of this wave, which is not here yet.</summary>
        internal static bool IsAwaited(int number) => _early.Has(place => place.Number == number);
#endif
    }
}
