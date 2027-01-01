#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.AutoTest
{
    // Counts the wizards that the game has destroyed and that are still in memory, and says who keeps them. It names them weakly itself: in the first run the test's own list stood among
    // the roots (memory-floors 2026-12-29_22-47-12). The count was taken before that list was there, but the list hid which others hold all of them.
    internal sealed class OldWizards
    {
        private const int SliceMs = 30, MostTold = 30, MostInAVerdict = 8;

        private readonly Action<string, string> _note;
        private readonly List<WeakReference> _seen = new List<WeakReference>();
        private List<WeakReference> _old = new List<WeakReference>();
        private HeldGraph? _graph;
        private float _from;
        private bool _told;

        internal int Seen => _seen.Count;
        internal int Left { get; private set; } = -1;
        internal int Were { get; private set; }
        internal string Holders { get; private set; } = ""; // type and field, and how many each holds

        internal OldWizards(Action<string, string> note) { _note = note; }

        /// <summary>In every frame.</summary>
        internal void See()
        {
            var wizards = GameController.playerScripts;
            for (int slot = 0; wizards != null && slot < wizards.Length; slot++)
                if (wizards[slot] != null && !_seen.Exists(one => ReferenceEquals(one.Target, wizards[slot]))) _seen.Add(new WeakReference(wizards[slot]));
        }

        /// <summary>In every frame until it is true: a part each time, so that a session goes on.</summary>
        internal bool Counted()
        {
            if (_told) return true;
            if (_graph == null)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                long used = GC.GetTotalMemory(true);
                _old = _seen.Where(IsOld).ToList();
                Were = _seen.Count(one => !(one.Target is Player wizard) || wizard == null);
                Left = _old.Count;
                _note("old-wizards", $"{Left} of {Were} that the game has destroyed are still in memory; {used >> 20} MB in use");
                _from = Time.realtimeSinceStartup;
                _graph = HeldMemory.Graph(one => one is IAutoTestScenario || one is OldWizards);
                return false;
            }
            if (!_graph.Step(SliceMs)) return false;
            Tell(_graph);
            _graph = null; // it named everything
            return _told = true;
        }

        private static bool IsOld(WeakReference one) => one.Target is Player wizard && wizard == null;

        private void Tell(HeldGraph graph)
        {
            _note("old-wizards-graph", $"{graph.Things} things, {graph.Edges} names, {Time.realtimeSinceStartup - _from:F0} s");
            var old = _old.Select(one => one.Target).Where(one => one != null).ToList();
            var ways = new Dictionary<int, List<HeldGraph.Way>>();
            int nobody = 0;
            foreach (var wizard in old)
                if (graph.NumberOf(wizard) is int number && number >= 0) ways[number] = graph.WaysTo(wizard, old);
                else nobody++;
            var by = new Dictionary<string, HashSet<int>>();
            var all = new Dictionary<string, HashSet<int>>();
            var one = new Dictionary<string, string>();
            foreach (var pair in ways)
                foreach (var way in pair.Value.Where(w => !w.ByAnother))
                {
                    Put(by, way.From, pair.Key);
                    if (!one.TryGetValue(way.From, out string before) || way.By.Length < before.Length) one[way.From] = way.By;
                }
            // From there on by the others.
            foreach (var root in by)
            {
                var open = new Queue<int>(root.Value);
                foreach (int start in root.Value) Put(all, root.Key, start);
                while (open.Count > 0)
                {
                    int at = open.Dequeue();
                    foreach (var pair in ways)
                        if (pair.Value.Exists(w => w.Other == at) && all[root.Key].Add(pair.Key)) open.Enqueue(pair.Key);
                }
            }
            Holders = string.Join("; ", by.OrderByDescending(r => all[r.Key].Count).Take(MostInAVerdict).Select(r => $"{r.Key} {all[r.Key].Count}").ToArray());
            foreach (var root in by.OrderByDescending(r => all[r.Key].Count).ThenByDescending(r => r.Value.Count).Take(MostTold))
                _note("old-wizards-by", $"{root.Key}: {root.Value.Count} by itself, {all[root.Key].Count - root.Value.Count} more through those: {one[root.Key]}");
            foreach (var link in ways.SelectMany(pair => pair.Value).Where(w => w.ByAnother).GroupBy(w => w.By).OrderByDescending(g => g.Count()).Take(MostTold))
                _note("old-wizards-link", $"{link.Count()} times {link.Key}");
            var held = new HashSet<int>(all.Values.SelectMany(those => those));
            _note("old-wizards-roots", $"{held.Count} of {Left} hang on the roots named here, {nobody} were met nowhere");
        }

        private static void Put(Dictionary<string, HashSet<int>> all, string root, int which)
        {
            if (!all.TryGetValue(root, out var those)) all[root] = those = new HashSet<int>();
            those.Add(which);
        }
    }
}
#endif
