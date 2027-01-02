using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // How an effect looks (size, turn, colour, layer), judged where it is surely the same one on both screens: the only one of its name near there in that moment, and the recorder left none out
    // beside it (kind "hid"). With the nearest in time 11,784 of 905,686 pairs looked different, most of them neighbours. Of 162,951 that are alone about 20 names and sides differed at all, in
    // 785 runs of 30 and 31 December, and each was looked at (package ASPECTSTOLD2): what is left is below, with its reason.
    internal sealed partial class Comparer
    {
        private const string Spark = "HitSparkEmitter";
        private const int NoOtherMs = 600;
        private const double NoOtherUnits = 4, SizePart = 0.1, TurnDegrees = 15;
        private static readonly string[] _looks = { "size", "turn", "colour", "layer" };

        // The test does something to one screen alone in that very moment (attack-meets-2 2026-12-31_14-53-24, 130.2 s: an arrow is taken by a blade there).
        private bool AtAStepApart(long t)
        {
            const int StepMs = 1000;
            return new[] { _host, _guest }.Any(game => Between(game.InOrder("apart"), t - StepMs, t + StepMs).Any());
        }

        // What says nothing about what a player sees, by name and side.
        private static readonly Dictionary<string, string> _looksOfTheirOwn = new Dictionary<string, string>
        {
            ["WindTwirlSmallEffect turn"] = "rolled by the game (Random.Range), or none given: then it keeps that of its last use, in the original too",
            ["WindTwirlEffect turn"] = "as WindTwirlSmallEffect",
            ["AirVortex turn"] = "rolled by the game, 0 to 360",
            ["SpinningCircleBurst turn"] = "rolled by AirSentry and WindArrowBall, none given by three others",
            ["ChaosPortal turn"] = "rolled by the game (Player/ChaosDashState.SpawnTeleportEffect, 0 to 360)",
            ["ChaosPortal size"] = "read before its picture has begun: what its last use left",
            ["SpawnPortal size"] = "as ChaosPortal",
            ["SpawnPortal colour"] = "as ChaosPortal",
            ["FallingLeafEmitter colour"] = "rolled by the game between two greens",
            ["FallingLeafBurstEmitter colour"] = "rolled by the game between two greens",
            ["WaterHitEffect colour"] = "faint where its caller asks for it; one that names no look keeps that of its last use, in the original too (WaterHitEffect.SetRotation)",
            ["WaterDropTrailEmitter turn"] = "from the end of a tendril to its target, some hundredths of a unit: the angle of nothing (CreepingTendril.OnDestroy)",
        };

        private static bool LooksAlike(Rec h, Rec g, int look)
        {
            string a = h.F[3 + look], b = g.F[3 + look];
            return a == b || a != "-" && b != "-" && (look == 0 && Math.Abs(h.Num(3) - g.Num(3)) <= SizePart * Math.Abs(h.Num(3))
                || look == 1 && Math.Abs((h.Num(4) - g.Num(4) + 540) % 360 - 180) <= TurnDegrees);
        }

        private void EffectLooks()
        {
            Dictionary<string, List<Rec>> LeftOut(Recording game) => game.InOrder("hid").GroupBy(r => r.F[0]).ToDictionary(g => g.Key, g => g.ToList());
            Dictionary<string, List<Rec>> hosts = LeftOut(_host), guests = LeftOut(_guest);
            foreach (var (name, host, guest) in Groups("cos", r => r.F[0]))
            {
                // Flash.<body>: the recorder measures the first picture of that body, a shadow or an aiming line.
                if (name.StartsWith("Flash.", StringComparison.Ordinal)) continue;
                foreach (var h in host.Where(h => h.F.Length > LayerField && Time.Steady(h.T, OneMomentMs)))
                {
                    var there = Near(guest, h);
                    if (there.Count != 1 || there[0].F.Length <= LayerField || Near(host, h).Count != 1 || Hidden(hosts, h) || Hidden(guests, h)) continue;
                    var g = there[0];
                    if (IsOfTheOneBefore(h, g, host))
                    {
                        By(h, true, "IsOfTheOneBefore");
                        if (OwnOfItInSlowMotion(h, guest) is not { } own) continue;
                        g = own;
                    }
                    for (int i = 0; i < _looks.Length; i++)
                    {
                        string a = h.F[3 + i], b = g.F[3 + i];
                        if (LooksAlike(h, g, i)) continue;
                        if (_looksOfTheirOwn.ContainsKey(name + " " + _looks[i])) By(h, true, "LooksOfItsOwn");
                        else if (By(h, AnotherOneAtThisSpot(h, g)) || By(h, name == Spark && !BothKeepLooks && BodyBeside(_host, h) != BodyBeside(_guest, g), "SparkOfAnotherBody")
                            || By(h, _looks[i] == "turn" && !BothKeepLooks && SparkOfAnotherArrow(h, g), "SparkOfAnotherArrow") || By(h, AtAStepApart(h.T), "LooksAtAStepApart")) continue;
                        else Report("cos", h.T, $"effect {name} at ({h.F[1]}, {h.F[2]}) had the {_looks[i]} {a} on the host and {b} on the guest");
                    }
                }
            }

            // The guest's one lies where another one of the host's was, and nearer to that in time too, so it is not this one's. The air boss let two arrows go, 0.77 s and 4.5 units apart, and both burst at a wizard.
            // The second killed it, and the slow motion of that held the guest's arrow on its way for 0.63 s. 0.6 s around the host's second burst there was only the guest's first, 3.2 units aside and 597 ms
            // before, turned 148 degrees and not 172 (fault-wan-200 at 120, 2027-01-02_12-22-05, 95.8 s).
            bool IsOfTheOneBefore(Rec h, Rec g, List<Rec> host)
            {
                double spot = _rules["cos"].Distance;
                return OffBy(h, g) > spot && Between(host, g.T - NoOtherMs, g.T + NoOtherMs).Any(o => o != h && OffBy(o, g) <= spot && Math.Abs(o.T - g.T) < Math.Abs(h.T - g.T));
            }

            // Its own one then, if slow motion put that off and there is but one: its look is judged as ever.
            Rec? OwnOfItInSlowMotion(Rec h, List<Rec> guest)
            {
                var own = Between(guest, h.T - LongestSlowMs, h.T + LongestSlowMs)
                    .Where(x => x.F.Length > LayerField && OffBy(h, x) <= _rules["cos"].Distance && PutOffBySlowMotion(h.T, x.T)).ToList();
                return own.Count == 1 ? own[0] : null;
            }

            static double OffBy(Rec a, Rec b) => Math.Sqrt(Math.Pow(a.Num(1) - b.Num(1), 2) + Math.Pow(a.Num(2) - b.Num(2), 2));

            // Two bodies struck in one moment at one place: a recorder without the kind "also" writes the first spark only, red on a wizard and white on an enemy, and each screen had another one first
            // (moments-random 2026-12-31_14-49-19, 340.4 s).
            static string BodyBeside(Recording game, Rec spark) => Between(game.InOrder("cos"), spark.T - OneMomentMs, spark.T + OneMomentMs)
                .Where(r => game.SameFrame(r.T, spark.T) && r.F[0].StartsWith("Flash.", StringComparison.Ordinal)).OrderBy(r => Math.Abs(r.Index - spark.Index)).FirstOrDefault()?.F[0] ?? "";
            static List<Rec> Near(List<Rec> all, Rec r) => Between(all, r.T - NoOtherMs, r.T + NoOtherMs)
                .Where(x => Math.Abs(x.Num(1) - r.Num(1)) <= NoOtherUnits && Math.Abs(x.Num(2) - r.Num(2)) <= NoOtherUnits).ToList();
            static bool Hidden(Dictionary<string, List<Rec>> leftOut, Rec r) => leftOut.TryGetValue(r.F[0], out var all) && Near(all, r).Count > 0;
        }
    }
}
