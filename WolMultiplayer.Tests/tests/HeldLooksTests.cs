using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldLooksTests
    {
        private static HeldLooks With(List<string> shown, params string[] looks)
        {
            var held = new HeldLooks();
            for (int i = 0; i < looks.Length; i++)
            {
                string look = looks[i];
                held.Add(() => shown.Add(look), 1f + 0.2f * i);
                held.Bounced(i + 1);
            }
            return held;
        }

        [Test]
        private static void ASplashShowsWithTheHostsWord()
        {
            var shown = new List<string>();
            var held = With(shown, "first", "second");
            T.Equal(0, shown.Count, "nothing before the word");
            held.Told(1, true);
            T.Equal("first", string.Join(" ", shown.ToArray()), "the first alone");
            held.Told(2, true);
            held.Told(2, true);
            T.Equal("first second", string.Join(" ", shown.ToArray()), "each once");
        }

        // spells-water 2026-12-29_02-07-45, 232.0 s: the copy struck an icicle that the host's never touched.
        [Test]
        private static void OneThatTheHostsNeverHadIsNotShown()
        {
            var shown = new List<string>();
            var held = With(shown, "wrong", "after it");
            held.Told(1, false);
            held.Told(2, true);
            held.End(true);
            held.Tick(9f, 1f);
            T.Equal(0, shown.Count, "neither that one nor what followed it");
        }

        [Test]
        private static void AtTheEndOnlyTheLastBounceShows()
        {
            var shown = new List<string>();
            With(shown, "one that no word came for", "the last").End(true);
            T.Equal("the last", string.Join(" ", shown.ToArray()), "it struck the same wall");
            shown.Clear();
            var held = With(shown, "elsewhere");
            held.End(false);
            T.Check(shown.Count == 0 && held.Count == 0, "the host's ended elsewhere");
        }

        [Test]
        private static void AGrazeShowsWithoutAWordAndALostOneNever()
        {
            var shown = new List<string>();
            var held = new HeldLooks();
            held.Add(() => shown.Add("graze"), 1f);
            held.Tick(1.01f, 1f);
            T.Equal(0, shown.Count, "the bounce may still be counted");
            held.Tick(1.1f, 1f);
            T.Equal(1, shown.Count, "it did not bounce");
            held = With(shown, "no word");
            held.Tick(1.5f, 1f);
            held.Tick(2.1f, 1f);
            T.Check(shown.Count == 1 && held.Count == 0, "too late to show");
        }
    }
}
