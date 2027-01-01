using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // An enemy's attack that sounded and was over before a message could tell of it (ToldHowever.cs): the same enemy must enter it on the guest.
    internal static class ToldHoweverTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // playthrough-earth 2026-12-29_05-41-22, 260.07 s: an orb wound up for 16 ms on the host alone. Another one that wound up 0.6 s later let the missing sound pass.
        [Test]
        private static void AnAttackThatWasHeardIsEnteredByTheSameEnemy()
        {
            foreach (var (what, prefab, sound, x, lasted, enteredAt, before, clean) in new[]
            {
                ("as recorded", "OrbChargeFamiliar", "LaserOrbWindup", "1.00", 0.016, 0.0, "Idle", false), ("told", "OrbChargeFamiliar", "LaserOrbWindup", "1.00", 0.016, 50.05, "Idle", true),
                ("told only a second later", "OrbChargeFamiliar", "LaserOrbWindup", "1.00", 0.016, 51.0, "Idle", false),
                ("not heard", "OrbChargeFamiliar", "EnemyFireball", "1.00", 0.016, 0.0, "Idle", true), ("somebody else's sound", "OrbChargeFamiliar", "LaserOrbWindup", "5.00", 0.016, 0.0, "Idle", true),
                ("a wizard's spin beside a knight", "Knight", "StandardSpin", "1.00", 0.016, 0.0, "Idle", true), ("a lancer", "Lancer", "LancerAttackWindup", "1.00", 0.016, 0.0, "Chase", false),
                // playthrough-air 2026-12-30_15-03-18, 416.88 s: killed 14 ms after it began. The sound was in no list here, so its being missing was excused.
                ("a thunder zone enemy", "ThunderZoneEnemy", "DrillShort", "1.00", 0.014, 0.0, "Idle", false), ("told", "ThunderZoneEnemy", "DrillShort", "1.00", 0.014, 50.05, "Idle", true),
                ("a drill far from it", "ThunderZoneEnemy", "DrillShort", "5.00", 0.014, 0.0, "Idle", true), ("a flame zone enemy", "FlameZoneEnemy", "VacuumExplosionForm", "1.00", 0.014, 0.0, "Idle", false),
                ("a wind zone enemy", "WindZoneEnemy", "TornadoStart", "1.00", 0.014, 0.0, "Idle", false), ("an earth zone enemy", "EarthZoneEnemy", "BlobCharge", "1.00", 0.014, 0.0, "Idle", false),
                ("a wind minion of an enemy", "WindMinion", "WindCircle", "1.00", 0.014, 0.0, "MoveToEnemy", false), ("a wizard's, which has no name", "", "WindCircle", "1.00", 0.014, 0.0, "MoveToEnemy", false),
                ("told", "", "WindCircle", "1.00", 0.014, 50.05, "MoveToEnemy", true), ("a chaos minion's sparks", "", "ChaosBlobChargeEffect", "1.00", 0.014, 0.0, "Idle", false),
                ("right after its leap, of which the blow speaks", "Lancer", "LancerAttackWindup", "1.00", 0.016, 0.0, "NeutralLancerLeapAttack", true),
            })
            {
                var s = new Session();
                Ev Made(double t, string key, string at) => sound.EndsWith("Effect", StringComparison.Ordinal) ? New(t, "cos", key, sound, at, "3.00", "1.00", "90", "4-4-4-4", "Effect")
                    : New(t, "snd", key, sound, at, "2.00", "1", "0", "0", "-1.00", "1.00");
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    if (prefab != "") side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", before));
                    side.Add(New(49.9, "ene", "900", "1.00", "2.00", "31", "Idle"));
                    side.Add(Made(50.6, "9001", "9.00"));
                }
                s.Host.Add(New(50, "est", "900", "Attack"));
                s.Host.Add(Made(50, "9000", x));
                s.Host.Add(New(50 + lasted, "est", "900", "Hurt"));
                if (enteredAt > 0) s.Guest.Add(New(enteredAt, "est", "900", "Attack"));
                s.Guest.Add(New(Math.Max(50.05, enteredAt) + 0.016, "est", "900", "Hurt"));
                foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Text.Contains("was heard (") || m.Text.Contains("was seen (")).Select(m => m.Text).ToList();
                T.Check(found.Count == (clean ? 0 : 1), $"{what}: {string.Join(" | ", found)}");
            }
        }
    }
}
