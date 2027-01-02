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

        // Arcana, and the thing of it that goes with its wizard by a clock of its own, longer than the cast. Found in the game's code: whatever an arcana makes that takes its place
        // from the wizard in every frame and is not let go as the cast ends. Chaos Weapons too, but the next step waits for the end of that buff (EndsBuffs).
        // The same for what goes with whom the arcana hit: the step puts that one back too, and in versus it is the other wizard.
        // WentAlong finds one that is missing here.
        private static readonly string[][] Followers =
        {
            new[] { "UseMagSphere", "MagSphere" }, // spells-versus-lightning-guest 2027-01-01_13-44-51, 154.1 s: its glass broke 4.5 units apart
            new[] { "UseVoltSplinter", "VoltSplinterProjectile" }, // ten seconds (spells-lightning 2026-12-30_10-44-02, 165.3 s)
            new[] { "UseElectricAura", "ElectricAura" },
            new[] { "UseAeroRing", "AeroRing" },
            new[] { "UseVortexOrbital", "VortexOrbital" },
            new[] { "SummonBoulderShield", "BoulderShield" },
            new[] { "UseIceChakram", "IceChakram" },
            new[] { "UseWhirlingAxe", "WhirlingAxe" },
            new[] { "UseFrostSurf", "Surfboard" }, // bursts as the cast ends, and is gone a second later
            new[] { "UseExplosiveCharge", "FireBomb" }, // on whom it hit, its fuse burns 0.75 s on (spells-versus-fire-host 2027-01-02_08-07-50, 123.7 s)
            new[] { "UseIonSpike", "IonSpike" }, // the spike that a hit calls goes with whom was hit until it has struck
            new[] { "FlameShieldDash", "FlameShield" },
            new[] { "UseAquaDragon", "AquaDragon" },
            new[] { "UseAquaBlitz", "WaterBlast" }, // the shield of the upgraded one dissolves for a second after the cast (spells-versus-water-host 2027-01-01_21-29-39)
            new[] { "UseDragonGrade", "AquaDragon" },
        };
        private const float LongestPressSec = 4f; // and the longest burning
        internal const float LongestFollowerSec = 14f;

        // What looks for somebody by itself and then flies at him. The targets are put back too, 10 units in one frame, and the guest sees that up to 0.1 s later: a missile that set off in
        // between flew at the old place there and at the new one on the host (spells-fire 2027-01-01_18-56-58, 112.4, 112.7 and 260.2 s). All kinds of the game, with the reason for each that
        // is not here: coverage/put-back.tsv.
        internal static readonly string[] Hunters =
        {
            "HomingMissile", "MagmaBomb", "ShockDragon", "WindFalcon", "AirSentry",
            "FlameSeeker", "IceSeeker", "EarthSeeker", "ThunderSeeker", "WindSeeker",
            "PhantomArcher", "PhantomKnight", "PhantomLancer", "PhantomOrb", "PhantomRogue",
            "Arrow", "ShockDart", "ShockSpear", "ThunderOrbProjectile", "WaterBounceProjectile", // on to the next one
            "AquaPrisonProjectile", "BallLightning", "ChaosEraser", // they hold whom they caught
        };

        /// <summary>The cloud of a poison whose last blow has come: it goes with whom it was on for 1.5 s more (spells-versus-chaos-host 2027-01-01_21-31-57, 137.8 s).</summary>
        internal const string FadingPoison = "PoisonEffect";

        /// <summary>
        /// All kinds that a step looks for while it rests. They are noted at the title screen (SceneThings): a search for each took 60 to 220 ms in all, ten times a second, just as the wizards were free
        /// again, and the guest let go of its stick in that one long picture (29.6, 31.4 and 34.6 s of spells-versus-water-host 2027-01-01_21-29-39).
        /// </summary>
        internal static string[] LookedFor => Hunters.Concat(Followers.Select(f => f[1])).Concat(new[] { FadingPoison }).Distinct().ToArray();

        /// <summary>The kinds that this test looks for all the time.</summary>
        internal static string[] LookedForBy(string scenario) => scenario.StartsWith("spells-", System.StringComparison.Ordinal) ? LookedFor : new string[0];

        internal static string[] FollowsItsWizard(string id) => Followers.Where(f => f[0] == id).Select(f => f[1]).ToArray();

        /// <summary>How long a step waits at most until everything of its casts is over.</summary>
        internal static float RestSec(params string[] ids) => ids.Any(id => FollowsItsWizard(id).Length > 0) ? LongestFollowerSec : LongestPressSec;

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
