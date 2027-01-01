using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace SyncCompare
{
    /// <summary>The files or arguments cannot be used (exit code 2).</summary>
    internal sealed class BadInputException : Exception
    {
        public BadInputException(string message) : base(message) { }
    }

    /// <summary>Limits for one kind of record. README.md explains each number.</summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class Rule
    {
        public bool Compare { get; set; } = true;
        /// <summary>Names whose differences are told as warnings and do not fail the run. PROGRESS.md (package SOUNDCAL) says why, for each.</summary>
        public string[] OnlyWarn { get; set; } = Array.Empty<string>();
        public int FacesMs { get; set; }
        public int WithinMs { get; set; }
        public int IgnoreAroundMs { get; set; }
        public int SettleMs { get; set; }
        public int AbsentMs { get; set; }
        public double Distance { get; set; }
        public double OwnDistance { get; set; }
        public double Degrees { get; set; }
        public double SizePercent { get; set; }  // of "prj", "atk" and "warn", as Degrees
        public int GlimpseMs { get; set; }
        public int InterruptedMs { get; set; }
        public double FrameMs { get; set; }
        // Of "pic". 0 or false: measured, not judged.
        public int BeginMs { get; set; }
        public int StartMs { get; set; }
        public int TurnMs { get; set; }         // later than on the host one that walks or stands may turn
        public int OtherSideMs { get; set; }    // it may look to another side beyond that
        public int LastsMs { get; set; }        // of an enemy's, until the next one of the same attack
        public int SpeedPercent { get; set; }
        public bool JudgeAgain { get; set; }
        public bool JudgeHelpers { get; set; }
        // Of "move": how much worse a copy may move than the same bodies where they are played. 0: measured, not judged.
        public int BacksMore { get; set; }      // steps back a minute
        public int LeastBacks { get; set; }     // fewer of them in all are not judged
        public int UnevenMore { get; set; }     // points of the percentage
        public int LeastHits { get; set; }      // of the guest's own, or how many of them the host never had is not judged
        public double NeverOnWizardsPercent { get; set; }
        public double NeverOnEnemiesPercent { get; set; }
        public int LeastSeconds { get; set; }   // of seconds in motion on both screens, or unevenness is not judged
        public string[] Ignore { get; set; } = Array.Empty<string>();
        /// <summary>Names whose place is not compared (Places.cs). README.md says why, for each.</summary>
        public string[] AnyPlace { get; set; } = Array.Empty<string>();
        /// <summary>What a flying thing leaves behind at rolled moments: its place counts along the flight (AlongItsWay).</summary>
        public string[] Trails { get; set; } = Array.Empty<string>();
        // Names of which the game throws some round one at a fixed place, by each screen's dice, as decoration: the stunning shield's sparkles.
        public string[] Scattered { get; set; } = Array.Empty<string>();
        /// <summary>Names that stand somewhere else now and then for a reason that is not known yet, or that a test sets apart: a warning. README.md, "Open places".</summary>
        public string[] OpenPlaces { get; set; } = Array.Empty<string>();
        /// <summary>Of "cos" and "snd": names that one screen may have more often (Aspects.cs, HowMany): a warning. README.md says why, for each.</summary>
        public string[] OpenCounts { get; set; } = Array.Empty<string>();
        // "enemy/number"
        public string[] CountOnEnemies { get; set; } = Array.Empty<string>();
        public string[] OwnPractice { get; set; } = Array.Empty<string>();
        // Of "cos" and "snd", as "scene/name@x,y": what something there shows over and over, each screen's from when it loaded the scene.
        // The other screen shows the same at the same place within CycleMs.
        public string[] Cycle { get; set; } = Array.Empty<string>();
        public int CycleMs { get; set; }
        /// <summary>Scene and name of effects that each screen rolls for itself there.</summary>
        public string[] Rolled { get; set; } = Array.Empty<string>();
        public string[] AfterDialogue { get; set; } = Array.Empty<string>();
        public string[] OwnDialogueScenes { get; set; } = Array.Empty<string>();
    }

    internal static class Rules
    {
        private static readonly JsonSerializerOptions Json =
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        /// <summary>The default rules, with the values given in the file (if any) put over them.</summary>
        internal static Dictionary<string, Rule> Load(string? path = null)
        {
            string defaults = Path.Combine(AppContext.BaseDirectory, "rules.default.json");
            var rules = Read(defaults);
            if (path != null)
                foreach (var (kind, changes) in Read(path))
                {
                    if (rules[kind] is not JsonObject rule)
                        throw new BadInputException($"{path}: there is no rule \"{kind}\"");
                    if (changes is not JsonObject values)
                        throw new BadInputException($"{path}: \"{kind}\" must be an object");
                    foreach (var (name, value) in values) rule[name] = value?.DeepClone();
                }
            try { return rules.Deserialize<Dictionary<string, Rule>>(Json)!; }
            catch (JsonException e) { throw new BadInputException($"{path ?? defaults}: {e.Message}"); }
        }

        private static JsonObject Read(string path)
        {
            try
            {
                return JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                       ?? throw new BadInputException($"{path}: must be a JSON object");
            }
            catch (JsonException e) { throw new BadInputException($"{path}: {e.Message}"); }
        }
    }
}
