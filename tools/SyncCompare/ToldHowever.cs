using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The host tells of an enemy's attack that has sounded, however short it was (EnemyStateSync.ShowsAtOnce, ShowedMore). The order of states (est) lets one shorter than its glimpse pass,
    // and a sound counts as heard if one of its kind came within two seconds: 222 rushing orbs in 63 runs of 2026-12-29 wound up on the host alone, and not one row told of it.
    // So each such attack is looked for by itself: the same enemy on the guest must have entered it.
    internal sealed partial class Comparer
    {
        // Whose attack makes which sound; a wizard's spin sounds like that of an orb. PatchCheck (Unheard.cs) looks up that the sound of each enemy's swing is here, and each one that begins
        // with an attack which guests are told of however short. One that is missing here is excused by OfAStateTooShort, and nobody hears of it: so the drill of a thunder zone enemy
        // was on the host's screen alone without a row (playthrough-air 2026-12-30_15-03-18, 416.88 s). The last one is no sound: a big chaos minion begins with sparks only.
        private static readonly Dictionary<string, string[]> ToldHoweverShort = new Dictionary<string, string[]>
        {
            ["LaserOrbWindup"] = new[] { "OrbShoot", "OrbCharge" }, ["StandardSpin"] = new[] { "OrbMetal" }, ["MovingStatueRoar"] = new[] { "MovingStatue" },
            ["LancerAttackWindup"] = new[] { "Lancer" }, ["MimicAttack"] = new[] { "Mimic" }, ["GhoulAttack"] = new[] { "Ghoul" }, ["KnightAttack"] = new[] { "Knight", "Lancer" },
            ["RogueAttack"] = new[] { "Rogue" }, ["BlobAttack"] = new[] { "Blob" }, ["StandardHeavySwing"] = new[] { "MovingStatue", "SuperKnight", "SuperLancer" },
            ["DrillShort"] = new[] { "ThunderZone" }, ["VacuumExplosionForm"] = new[] { "FlameZone" }, ["BlobCharge"] = new[] { "EarthZone", "WindZone" }, ["TornadoStart"] = new[] { "WindZone" },
            ["WindCircle"] = new[] { "WindMinion" }, ["LightningPinball"] = new[] { "OrbMetal" }, [ChargesUp] = new[] { "ChaosMinion" },
        };

        private const string ChargesUp = "ChaosBlobChargeEffect";
        private static readonly string[] Attacks = { "Attack", "Burst", "SelfDestruct" }; // the last two: a metal orb's

        private static bool IsToldHoweverShort(string prefab, string state, string sound) =>
            Attacks.Contains(state) && ToldHoweverShort.TryGetValue(sound, out var whose) && whose.Any(one =>
                prefab == "" ? one.EndsWith("Minion", StringComparison.Ordinal) : prefab.Contains(one, StringComparison.Ordinal)); // a wizard's helper is recorded without a name (esp)

        private void ShortAttacksThatSounded(Life h, Life g)
        {
            const int SendMs = 50, WithinMs = 500, StillCountsMs = 300; // the last: LateAttack.LongestShortSec
            const double AtItsBody = 1, AtItsHands = 1.5; // the second: where a big chaos minion's sparks are
            for (int i = 0; i + 1 < h.States.Count; i++)
            {
                var (its, next) = (h.States[i], h.States[i + 1]);
                if (!Attacks.Contains(its.F[0]) || Attacks.Contains(next.F[0]) || next.T - its.T > SendMs || g.Seen && its.T < g.From || !Time.Steady(its.T, WithinMs)) continue;
                // Then the blow speaks of the attack before (LetOffBefore.StillCounts).
                if (i > 0 && h.States[i - 1].F[0] is "Lunge" or "Dash" or "DiagonalDash" && its.T - h.States[i - 1].T <= StillCountsMs
                    || i > 0 && h.States[i - 1].F[0].EndsWith("Attack", StringComparison.Ordinal)) continue;
                var at = _host.InOrder("ene", h.Id).LastOrDefault(p => p.T <= next.T);
                var sound = at == null ? null : _host.InOrder("snd").Concat(_host.InOrder("cos")).FirstOrDefault(s => s.T >= its.T && s.T <= next.T && (s.Kind == "cos" ? s.F[0] == ChargesUp : s.F[3] == "1") && IsToldHoweverShort(h.Prefab, its.F[0], s.F[0])
                    && Math.Abs(s.Num(1) - at.Num(0)) <= AtItsBody && Math.Abs(s.Num(2) - at.Num(1)) <= (s.Kind == "cos" ? AtItsHands : AtItsBody));
                if (sound == null || OfANeighbour(h, sound, its) || StoodStillFor(its, WithinMs)) continue;
                if (g.States.Any(s => Attacks.Contains(s.F[0]) && Math.Abs(s.T - its.T) <= WithinMs)) continue;
                Report("est", its.T, $"{Enemy(h.Id, h.From)}: attacked for {next.T - its.T} ms on the host and was {(sound.Kind == "cos" ? "seen" : "heard")} ({sound.F[0]}), and the guest's never did");
            }
        }

        // Another one beside it entered its attack in that time too: whose sound it was cannot be told.
        private bool OfANeighbour(Life h, Rec sound, Rec its) => _lives.Any(pair => pair.Item1 is { } other && other != h && other.From <= sound.T && other.To >= sound.T
            && other.States.FindLast(s => s.T <= sound.T) is { } state && Attacks.Contains(state.F[0]) && state.T >= its.T - 1000
            && _host.InOrder("ene", other.Id).LastOrDefault(p => p.T <= sound.T) is { } at && Math.Abs(sound.Num(1) - at.Num(0)) <= 1 && Math.Abs(sound.Num(2) - at.Num(1)) <= 1);
    }
}
