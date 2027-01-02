using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Methods of an enemy or helper that nothing in the game's code calls: their pictures do. One that bursts or sounds goes by where the body stands at that moment. In life that is the host's
    // place. A death shows at once and the body is drawn behind, so what the picture of a death lets off came from beside: a water minion 1.6 units off (spells-versus-water-host
    // 2027-01-01_22-33-27, 211.7 s). DeathPictures.Marks has those; every other one is here with the reason.
    internal static class PictureCalls
    {
        private const string Alive = "of a picture of its life: the body is at the host's place then";
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "Shark::EmitWaterDropCircle", Alive },
            { "Shark::ChompBiteEffect", Alive },
            { "Snowman::SpawnArmsAndFaceEffect", "as it is built, and it stands" },
            { "LightningBoss::DropHammerEffect", Alive },
            { "Coffin::Land", Alive },
            { "FlameZoneEnemy::PlayFootstep", Alive },
            { "MimicEnemy::PlayChompEffect", Alive },
            { "MovingStatue::EmitFootstepDust", Alive },
            { "Pinata::PlayDeathEffect", "begins a show of lights that goes on for a while: it goes by the body, which glides to the host's place" },
            { "Pinata::PlayRunEffect", Alive },
            { "SuperCoffin::StompEffect", Alive },
            { "SuperCoffin::CatchBlock", Alive },
            { "ThunderZoneEnemy::EmitSpark", Alive },
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var types = game.GetTypes().ToList();
            var called = new HashSet<string>(types.SelectMany(type => type.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(step => step.Operand).OfType<MethodReference>().Select(m => m.Name));
            var found = new HashSet<string>(types.Where(IsEntity).SelectMany(type => type.Methods
                .Where(m => m.HasBody && !m.IsVirtual && !m.IsConstructor && !called.Contains(m.Name) && Shows(m)).Select(m => $"{type.Name}::{m.Name}")));
            const BindingFlags all = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var marks = new HashSet<string>();
            if (mod.GetType("WolMultiplayer.DeathPictures")?.GetField("Marks", all)?.GetValue(null) is IDictionary rows)
                foreach (DictionaryEntry row in rows) marks.Add($"{((Type)row.Key).Name}::{row.Value}");
            Console.WriteLine($"{found.Count} bursts and sounds that only a picture of an enemy or helper lets off, {marks.Count} of them of its death");
            var faults = found.Where(one => !marks.Contains(one) && !Left.ContainsKey(one))
                .Select(one => $"{one}: only a picture calls it. Of a death: WolMultiplayer/DeathPictures.cs, else tools/PatchCheck/PictureCalls.cs with the reason").ToList();
            faults.AddRange(Left.Keys.Concat(marks).Where(one => !found.Contains(one)).Select(one => $"{one} is called by the game's code, or shows nothing: take it out of DeathPictures or tools/PatchCheck/PictureCalls.cs"));
            faults.AddRange(Left.Keys.Where(marks.Contains).Select(one => $"{one} is in DeathPictures: take it off the list in tools/PatchCheck/PictureCalls.cs"));
            if (marks.Count == 0) faults.Add("DeathPictures.Marks names nothing: tools/PatchCheck/PictureCalls.cs asks nothing");
            return faults;
        }

        private static readonly string[] Unitys = { "Awake", "Start", "Update", "FixedUpdate", "LateUpdate" };

        private static bool Shows(MethodDefinition method) => !Unitys.Contains(method.Name) && !method.Name.StartsWith("On", StringComparison.Ordinal)
            && method.Body.Instructions.Any(step => step.Operand is MethodReference call && (call.Name.StartsWith("Emit", StringComparison.Ordinal) || call.Name.StartsWith("Play", StringComparison.Ordinal) || call.Name == "StartCoroutine"));

        private static bool IsEntity(TypeDefinition type)
        {
            for (var one = type; one != null; one = one.BaseType as TypeDefinition)
                if (one.Name == "Entity") return true;
            return false;
        }
    }
}
