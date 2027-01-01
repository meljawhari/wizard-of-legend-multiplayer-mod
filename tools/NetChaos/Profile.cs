using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetChaos
{
    // A fault profile file. The format is described in README.md. Reading is strict: a misspelled
    // name is an error, not a fault that silently never happens.
    internal sealed class Profile
    {
        // The moments the game reports (PLAN 2.7).
        internal static readonly string[] Moments =
            { "mid-load", "boss-start", "purchase", "death", "round-end", "scene-loaded", "cutscene-start" };

        public int Seed { get; init; }
        public LinkSettings Base { get; init; } = new LinkSettings();
        public Rule[] Rules { get; init; } = Array.Empty<Rule>();

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        internal static Profile Parse(string json)
        {
            Profile? profile;
            try { profile = JsonSerializer.Deserialize<Profile>(json, Json); }
            catch (JsonException e) { throw new InvalidDataException("Bad profile: " + e.Message); }
            if (profile == null || profile.Base == null || profile.Rules == null)
                throw new InvalidDataException("Bad profile: null is not allowed.");

            profile.Base.Validate("base");
            for (int i = 0; i < profile.Rules.Length; i++)
            {
                string where = $"rule {i + 1}";
                if (profile.Rules[i] == null) throw new InvalidDataException($"Bad profile: {where} is null.");
                profile.Rules[i].Validate(where);
            }
            return profile;
        }

        // One line, for the log.
        public override string ToString() => JsonSerializer.Serialize(this, Json);
    }

    // Values left out keep what applied before (0 in "base"). toHost and toGuest override one direction.
    internal sealed class LinkSettings
    {
        public double? DelayMs { get; init; }
        public double? JitterMs { get; init; }
        public double? LossPct { get; init; }
        public double? DupPct { get; init; }
        public double? ReorderPct { get; init; }
        public double? BandwidthKbps { get; init; }
        public LinkSettings? ToHost { get; init; }
        public LinkSettings? ToGuest { get; init; }

        internal void Validate(string where)
        {
            Range(DelayMs, 60000, "delayMs");
            Range(JitterMs, 60000, "jitterMs");
            Range(LossPct, 100, "lossPct");
            Range(DupPct, 100, "dupPct");
            Range(ReorderPct, 100, "reorderPct");
            Range(BandwidthKbps, 1e6, "bandwidthKbps");
            foreach (var side in new[] { ToHost, ToGuest })
            {
                if (side == null) continue;
                if (side.ToHost != null || side.ToGuest != null)
                    throw new InvalidDataException($"Bad profile: {where} has a direction inside a direction.");
                side.Validate(where);
            }

            void Range(double? value, double max, string name)
            {
                if (value < 0 || value > max)
                    throw new InvalidDataException($"Bad profile: {name} in {where} must be from 0 to {max}.");
            }
        }
    }

    internal sealed class Rule
    {
        public string? On { get; init; }
        public double? AtMs { get; init; }
        public RuleAction? Action { get; init; }

        internal void Validate(string where)
        {
            if ((On == null) == (AtMs == null))
                throw new InvalidDataException($"Bad profile: {where} needs either \"on\" or \"atMs\".");
            if (On != null && !Profile.Moments.Contains(On))
                throw new InvalidDataException($"Bad profile: unknown moment \"{On}\" in {where}. Known: {string.Join(", ", Profile.Moments)}.");
            if (AtMs < 0) throw new InvalidDataException($"Bad profile: atMs in {where} is negative.");
            if (Action == null) throw new InvalidDataException($"Bad profile: {where} has no action.");
            if ((Action.DropoutMs == null) == (Action.Set == null))
                throw new InvalidDataException($"Bad profile: the action of {where} needs either \"dropoutMs\" or \"set\".");
            if (Action.ForMs != null && Action.Set == null)
                throw new InvalidDataException($"Bad profile: \"forMs\" in {where} belongs to \"set\".");
            if (Action.DropoutMs <= 0 || Action.ForMs <= 0)
                throw new InvalidDataException($"Bad profile: the duration in {where} must be above 0.");
            Action.Set?.Validate(where);
        }
    }

    internal sealed class RuleAction
    {
        public double? DropoutMs { get; init; }
        public LinkSettings? Set { get; init; }
        public double? ForMs { get; init; }
    }
}
