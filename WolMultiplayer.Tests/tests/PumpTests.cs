// PluginPump.cs, class Pump: the mod's per-frame stages.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.Tests
{
    internal static class PumpTests
    {
        private static string[] Errors() => Plugin.Log.Drain().Where(l => l.StartsWith("error")).ToArray();

        // The pump is static and keeps its stages, so this is the only test that adds any.
        [Test]
        private static void AFailingStageStopsNoOtherStage()
        {
            var ran = new List<string>();
            UnityEngine.Time.unscaledTime = 100f;
            Pump.Add(30, "last", () => ran.Add("last"));
            Pump.Add(20, "broken", () => { ran.Add("broken"); throw new InvalidOperationException("boom"); });
            Pump.Add(10, "first", () => ran.Add("first"));
            Pump.Add(20, "broken too", () => { ran.Add("broken too"); throw new ArgumentException("bang"); });

            Pump.Run();
            T.Equal("first,broken,broken too,last", string.Join(",", ran), "all ran, by order, equal orders as added");
            var errors = Errors();
            T.Check(errors.Length == 2 && errors[0].Contains("'broken'") && errors[0].Contains("boom")
                    && errors[1].Contains("'broken too'"), "each failure is logged under its stage: " + string.Join(" | ", errors));

            // Every frame fails: the log must not be flooded, and must say how much it left out.
            ran.Clear();
            UnityEngine.Time.unscaledTime = 101f;
            Pump.Run();
            Pump.Run();
            T.Equal(8, ran.Count, "still running");
            T.Equal(0, Errors().Length, "quiet within the interval");
            UnityEngine.Time.unscaledTime = 103f;
            Pump.Run();
            errors = Errors();
            T.Check(errors.Length == 2 && errors[0].Contains("(2 more"), "reported again with the count: " + string.Join(" | ", errors));
            Pump.Run();
            UnityEngine.Time.unscaledTime = 105f;
            Pump.Run();
            UnityEngine.Time.unscaledTime = 107f;
            Pump.Run();
            errors = Errors();
            T.Check(errors[0].Contains("(1 more") && !errors[2].Contains("more"), "one left out, then none: " + string.Join(" | ", errors));
        }

        // Without the mod a scripted wizard still has to hear its script: `alone` 2026-12-29_16-06-49 stood still, as nobody asked for its presses any more.
        [Test]
        private static void AScriptIsStillHeardWithTheModAtRest()
        {
            var stages = (System.Collections.IList)typeof(Pump).GetField("_stages", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
            var others = new List<object>();
            foreach (var stage in stages) others.Add(stage);
            stages.Clear();
            try
            {
                PumpStages.Register(() => { });
                int played = 0, rest = 0;
                Pump.Add(0, "autotest", () => played++); // the plugin's own
                Pump.Add(500, "of the mod", () => rest++);
                Pump.KeepOnly(AutoTest.AloneSheet.StagesOfAScript);
                int asked = InputCapture.Asked, sent = InputCapture.Sent;
                Pump.Run();
                T.Equal("1 1 1 0", $"{played} {InputCapture.Sent - sent} {InputCapture.Asked - asked} {rest}", "the scenario, its presses taken over, the next ones asked for, and nothing else");
                bool refused = false;
                try { Pump.KeepOnly("autotest", "a stage that was renamed"); }
                catch (ArgumentException) { refused = true; }
                T.Check(refused, "a name that is no stage");
            }
            finally
            {
                stages.Clear();
                foreach (var stage in others) stages.Add(stage);
            }
        }

        [Test]
        private static void ABadMessageDoesNotLoseTheRest()
        {
            var queue = new Queue<byte[]>(new[] { new byte[] { 1 }, new byte[0], new byte[] { 3 } });
            var applied = new List<int>();
            Pump.Drain("drain test", () => queue.Count > 0 ? queue.Dequeue() : null, d => applied.Add(d[0]));
            T.Equal("1,3", string.Join(",", applied), "the messages around the bad one");
            T.Equal(0, queue.Count, "queue emptied");
            T.Equal(1, Errors().Length, "the bad one is logged");
        }
    }
}
