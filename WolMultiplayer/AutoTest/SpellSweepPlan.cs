#if DEBUG
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // spells-*: which form of an arcana hurts nobody by itself, and where a jump comes down. Until 28 December one form that hit was enough for the whole arcana: the ordinary
    // Thunder Drop, Earth Jump and Chaos Drop landed up to three units behind the knight in nearly every run, and the line was green.
    // Uses no Unity type: unit tests.
    internal static class SpellSweepPlan
    {
        // Arcana, form or "" for each, why it takes no health. A form that is not here has to hit.
        private static readonly string[][] NoDamage =
        {
            new[] { "UseMagSphere", "", "its field only draws shots in" },
            new[] { "UseWindDefense", "", "it only helps its wizard: evasion, speed, no falls" },
            new[] { "ChaosDash", "", "two portals, pictures only" },
            new[] { "Berserk", "normal", "only the upgraded one bursts" },
            new[] { "UseAquaCooling", "normal", "only the upgraded one bursts" },
            new[] { Meteors, "normal", "its few meteors fall where the dice say" },
        };
        private const string EnemiesOnly = "VinePullDash", Meteors = "SummonMeteorStrike";

        /// <param name="form">normal, empowered or ultimate.</param>
        /// <returns>"" = it has to hit.</returns>
        internal static string WhyNoDamage(string id, string form, bool versus) =>
            versus && id == EnemiesOnly ? "it takes hold of enemies only, as in the original game"
                : NoDamage.Where(n => n[0] == id && (n[1] == "" || n[1] == form)).Select(n => n[2]).FirstOrDefault() ?? "";

        /// <summary>It may hit, so the step waits for it, but does not have to: another form does.</summary>
        internal static bool ByChance(string id, string form) => id == Meteors && form == "normal";

        /// <summary>
        /// How far from its wizard it strikes, where the target has to stand until then. Null: it flies or is swung, and hits anywhere on the way. The jumps: SetJumpVars and
        /// OnEnter of each. The others pass over whoever stands nearer: a knight that walked up to the wizard was hit by nobody, on either screen (kept runs of 27 and 28 December).
        /// </summary>
        internal static float? LandsAt(string id) => id switch
        {
            "SummonShark" => 6f, // it comes up where the bait lands and stays there
            "UseThunderDrop" => 5.5f,
            "UseChaosDrop" => 5f,
            "UseEarthJump" => 4.5f,
            "UseShockSpear" => 1.6f, // hit at 1.1 to 2.1 units, not at 0.9
            "UseWaterBlast" => 2.5f, // the blast comes 2.4 to 2.75 units on; nearer than about 1.2 it is luck
            "UseWindSlam" => 7f, // it leaps six units, over whoever is nearer, and the slam runs on from there (spells-air 2026-12-28_22-24-15, 132.8 s: four of five hit nobody)
            "FrostWingDash" => 4.5f, // the dash ends 5.1 units on, and its shards fly back from there in a fan with a gap in the middle: 4 was the edge
            _ => null,
        };

        /// <summary>
        /// Its blow comes where the dash began, after the wizard has gone. In versus the other wizard goes there, not after the caster: from 1 s on it ran away from the likeness of
        /// ice, which bursts after 1.5 s, and was hit by nobody (spells-versus-water-host 2026-12-29_16-01-59, 65.4 s). The upgraded dash leaves a second likeness where it ends.
        /// </summary>
        internal static bool StrikesWhereItBegan(string id, string form) => id == "IceDash" && form == "normal";

        /// <summary>
        /// When a script may press for the first time. The guest makes its arcana ready by itself, a moment before the host does, and the host's older word "no charge left" still
        /// comes in between. A press in those 0.2 s was a cast on the host alone: the host had its charges already (spells-versus-water-guest 2026-12-29_16-02-00, Aqua Prison,
        /// 119.5 s; 06-47-58, 118.7 s). A person sees that it is not ready. After a second it presses all the same: a charge that never comes back must not stay hidden.
        /// </summary>
        internal static bool MayPress(int charges, int most, float waitedSec) => charges >= most || waitedSec > 1f;
    }
}
#endif
