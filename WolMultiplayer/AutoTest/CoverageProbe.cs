#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    // ── Changed-line coverage probe (DEBUG BUILDS ONLY) ──────────────────────
    //
    // Mechanism (ROADMAP §8, DECISION-LOG #2): every changed branch/method of a
    // feature diff drops a cheap tag adjacent to the change; the tag set is
    // declared in the item's scenario file; run-autotest.ps1 aggregates the
    // fired tags across instances/runs and enforces the >=95% floor.
    //
    // CHANNEL DECISION (made before writing the probe, per ROADMAP F1 step 3):
    // tags ride the BepInEx log as "[AUTOTEST-COVERAGE] role=<r> tag=<t>" lines.
    // Rejected the fixed-file alternative because the mod cannot know the
    // harness run directory ($stamp is harness-side), while the harness already
    // rotates and greps every instance's LogOutput.log. Each tag is logged ONCE
    // per process (HashSet gate) so high-frequency sites stay quiet.
    //
    // Callers are main-thread only (input handlers, scenario ticks) — no lock.
    internal static class CoverageProbe
    {
        private static readonly Dictionary<string, int> Hits = new Dictionary<string, int>();

        // Set once by AutoTestRunner construction ("host" or "client").
        internal static string Role = "unset";

        internal static void Hit(string tag)
        {
            int before = Times(tag);
            Hits[tag] = before + 1;
            if (before > 0) return;
            Plugin.Log.LogInfo($"[AUTOTEST-COVERAGE] role={Role} tag={tag}");
        }

        internal static int Times(string tag) => Hits.TryGetValue(tag, out int times) ? times : 0;

        // Summary line so a run with ZERO hits still leaves an aggregatable mark.
        internal static void Dump()
        {
            List<string> sorted = new List<string>(Hits.Keys);
            sorted.Sort();
            Plugin.Log.LogInfo($"[AUTOTEST-COVERAGE] role={Role} summary count={sorted.Count} tags={string.Join(",", sorted.ToArray())}");
        }
    }
}
#endif
