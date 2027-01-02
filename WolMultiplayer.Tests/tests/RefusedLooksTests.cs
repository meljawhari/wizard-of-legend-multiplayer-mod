// A look that the game begins with a cast and that nobody takes back with a refused one stays on one screen only: the gust of air of a dash, clear-view-versus-who 2027-01-02_03-09-16,
// 44.8 s. The recorder writes down every kind of effect that the game has. So each kind that it knows is one that RefusedLooks ends, or has a reason here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.Tests
{
    internal static class RefusedLooksTests
    {
        private static readonly Dictionary<string, string> Otherwise = new Dictionary<string, string>
        {
            { "AnimEffect", "ended too, as the pictures in RefusedLooks.End; its subclasses are of many kinds, so it is no class that Stands" },
            { "DustEmitter", "a few grains that have been seen and fade by themselves, out of the wizard's own emitter, which pours the dust of its steps too" },
            { "SpawnPortal", "no cast shows it: a wizard that comes through a door, or back" },
            { "MeteorStrike", "a thing of the cast: RefusedThings takes it back" },
            { "BlizzardIcicle", "a thing of the cast: RefusedThings takes it back, as CastMakers names it" },
            { "FireExplosion", "not taken back yet, and an item of its own (coverage/shown-by-casts.tsv): it burns out by itself in a part of a second" },
            { "CursedAura", "only goods in a shop and what lies on the floor have it" },
            { "PoisonCircle", "a bomb or a trap shows it as it bursts, long after its cast, and the bomb is taken back before" },
            { "MiniBossAura", "only enemies have it" },
            { "Arcana", "the card of an enemy or of an arcana on the floor, no cast" },
            { "OverdriveEffects", "sparks of the wizard's own emitter as a signature begins: they have been seen and fade by themselves" },
        };

        private static List<string> Written(string recorder) => Regex.Matches(recorder, @"Hook\(typeof\((\w+)\), " + NameInSource.Said() + @", postfix: ""EffectShown""\)").Cast<Match>()
            .Select(m => m.Groups[1].Value).Distinct().ToList();

        private static List<string> Ended(string looks)
        {
            var stands = Regex.Match(looks, @"bool Stands\(Component\? effect\) =>([^;]*);");
            return Regex.Matches(stands.Groups[1].Value, @"effect is (\w+)").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
        }

        private static List<string> Faults(string recorder, string looks)
        {
            var written = Written(recorder);
            var ended = Ended(looks);
            var faults = written.Where(kind => !ended.Contains(kind) && !Otherwise.ContainsKey(kind)).Select(kind => kind + ": nobody takes it back with a refused cast, and no reason is given").ToList();
            // Noted as it begins, and ended in its own way.
            faults.AddRange(ended.Where(kind => !Regex.IsMatch(looks, @"h\.Patch\(AccessTools\.DeclaredMethod\(typeof\(" + kind + @"\)")).Select(kind => kind + ": never noted"));
            faults.AddRange(ended.Where(kind => !Regex.IsMatch(looks, @"else if \(look\.Effect is " + kind + @"\b")).Select(kind => kind + ": RefusedLooks.End does not know how"));
            return faults;
        }

        [Test]
        private static void EveryEffectGoesWithARefusedCastOrHasAReason()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string recorder = File.ReadAllText(Path.Combine(root, "WolMultiplayer/Diagnostics/RecorderHooks.cs")), looks = File.ReadAllText(Path.Combine(root, "WolMultiplayer/RefusedLooks.cs"));
            T.Check(Written(recorder).Count >= 15, $"only {Written(recorder).Count} kinds of effects were found in the recorder");
            T.Equal("", string.Join("\n", Faults(recorder, looks).ToArray()), "effects that stay after a refused cast");
            T.Equal("", string.Join(" ", Otherwise.Keys.Except(Written(recorder)).ToArray()), "reasons for effects that the recorder does not write");
            // The word of a refused cast is where the gust was forgotten.
            // What goes on until somebody stops it, and the spark of a blow: on a guest's screen until 2027-01-02 (clear-view-versus-4p 05-06-31, 47.8, 50.1 and 73.7 s).
            T.Check(Regex.IsMatch(looks, @"DeclaredMethod\(typeof\(ParticleEffect\), " + NameInSource.Said("Play") + @"\), postfix: Own\(nameof\(GoesOn\)\)"), "RefusedLooks does not hear of ParticleEffect.Play");
            T.Check(Regex.IsMatch(looks, @"DeclaredMethod\(typeof\(Attack\), " + NameInSource.Said("ExecuteAttack") + @"\), prefix: Own\(nameof\(Strikes\)\), finalizer: Own\(nameof\(HasStruck\)\)"), "RefusedLooks does not know what strikes");
            T.Check(Regex.IsMatch(looks, @"if \(!wasPlain && look\.Due <= 0f && !IsWorn\(slot, particles\)\)\s*\{\s*Wipe\("), "RefusedLooks.TakeBack leaves particles that have been seen");
            T.Check(Regex.IsMatch(looks, @"if \(!wasPlain && Stands\(look\.Effect\)\) Wipe\("), "RefusedLooks.TakeBack leaves what Stands");
        }

        [Test]
        private static void AnEffectThatNobodyEndsIsFound()
        {
            const string Recorder = "Hook(typeof(Gust), \"Blow\", postfix: \"EffectShown\");";
            const string Patch = "h.Patch(AccessTools.DeclaredMethod(typeof(Gust), \"Blow\")", Rule = "bool Stands(Component? effect) => effect is Gust;", End = "else if (look.Effect is Gust) End();";
            T.Equal(0, Faults(Recorder, Patch + Rule + End).Count, "as it should be");
            T.Equal(1, Faults(Recorder, "").Count, "in no list");
            T.Equal(1, Faults(Recorder, Rule + End).Count, "never noted");
            T.Equal(1, Faults(Recorder, Patch + Rule).Count, "noted, and not ended");
        }
    }
}
