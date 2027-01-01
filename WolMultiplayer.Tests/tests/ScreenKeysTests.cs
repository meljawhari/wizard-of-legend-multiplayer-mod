// The keys of the on-screen keyboard for controllers.
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer;
using Kind = WolMultiplayer.ScreenKeys.KeyKind;
using Outcome = WolMultiplayer.ScreenKeys.Outcome;

namespace WolMultiplayer.Tests
{
    internal static class ScreenKeysTests
    {
        private static ScreenKeys Text(int max = 20) => new ScreenKeys(false, max, null, false);
        private static ScreenKeys Address(bool ok = false) => new ScreenKeys(true, 40, c => char.IsDigit(c) || c == '.', ok);

        // Goes to a key as a player does, by single steps; fails if the steps do not lead there.
        private static bool Go(ScreenKeys keys, Func<ScreenKeys.Key, bool> wanted)
        {
            for (int page = 0; page < keys.Pages; page++)
            {
                for (int down = 0; down < keys.Rows; down++, keys.Move(0, 1))
                    for (int right = 0; right < 10; right++, keys.Move(1, 0))
                        if (wanted(keys.Focused)) return true;
                if (keys.Pages == 1) break;
                string none = "";
                for (int i = 0; i < 50 && keys.Focused.Kind != Kind.Page; i++) { keys.Move(1, 0); if (i % 10 == 9) keys.Move(0, 1); }
                keys.Press(ref none);
            }
            return false;
        }

        private static string Type(ScreenKeys keys, string what)
        {
            string text = "";
            foreach (char c in what)
                T.Check(Go(keys, k => k.Letter == c && k.Kind != Kind.Page) && keys.Press(ref text) == Outcome.Changed, $"'{c}' can be typed");
            return text;
        }

        [Test]
        private static void EveryCharacterOfAUsKeyboardCanBeTyped()
        {
            string all = new string(Enumerable.Range(32, 95).Select(i => (char)i).ToArray());
            T.Equal(all, Type(Text(200), all), "typed");
            T.Equal("192.168.20.7", Type(Address(), "192.168.20.7"), "an address");
            T.Check(Address().Keys.All(k => k.Kind != Kind.Letter || char.IsDigit(k.Letter) || k.Letter == '.'), "an address has no other keys");
        }

        [Test]
        private static void TheKeysDoWhatTheySay()
        {
            var keys = Text(3);
            string text = "ab";
            Go(keys, k => k.Letter == 'c');
            T.Equal(Outcome.Changed, keys.Press(ref text), "third letter");
            T.Equal(Outcome.Refused, keys.Press(ref text), "no room for a fourth");
            T.Equal("abc", text, "text");
            Go(keys, k => k.Kind == Kind.Delete);
            for (int i = 0; i < 3; i++) T.Equal(Outcome.Changed, keys.Press(ref text), "delete");
            T.Check(keys.Press(ref text) == Outcome.Refused && text == "", "nothing left to delete");
            Go(keys, k => k.Kind == Kind.Cancel);
            T.Equal(Outcome.Cancelled, keys.Press(ref text), "cancel");
            Go(keys, k => k.Kind == Kind.Ok);
            T.Equal(Outcome.Done, keys.Press(ref text), "ok");
            var picky = new ScreenKeys(false, 20, char.IsDigit, false);
            T.Check(picky.Press(ref text) == Outcome.Refused && text == "", "a letter where only digits are taken");
        }

        [Test]
        private static void ItStartsWhereTheNextPressIsWanted()
        {
            T.Equal(Kind.Ok, Address(ok: true).Focused.Kind, "a remembered address only has to be confirmed");
            T.Equal("1", Address().Focused.Label, "a new address");
            T.Equal("q", Text().Focused.Label, "a new text");
        }

        // From every key, in every direction: always on some key, and back again by the opposite step.
        [Test]
        private static void StepsLeadEverywhereAndBack()
        {
            foreach (var make in new Func<ScreenKeys>[] { () => Text(), () => Address() })
            {
                var keys = make();
                for (int page = 0; page < keys.Pages; page++)
                {
                    foreach (var from in keys.Keys.ToList())
                    {
                        foreach (int step in new[] { -1, 1 })
                        {
                            keys.Focus(from);
                            keys.Move(step, 0);
                            T.Check(keys.Focused != from && keys.Focused.Row == from.Row, "sideways from " + from.Label);
                            keys.Move(-step, 0);
                            T.Check(keys.Focused == from, "and back to " + from.Label);
                            keys.Move(0, step);
                            T.Check(keys.Focused.Row != from.Row, "up or down from " + from.Label);
                            for (int i = 1; i < keys.Rows; i++) keys.Move(0, step);
                            T.Check(keys.Focused == from, "once around to " + from.Label);
                        }
                    }
                    if (keys.Pages == 1) break;
                    string none = "";
                    keys.Focus(keys.Keys.First(k => k.Kind == Kind.Page));
                    T.Equal(Outcome.Moved, keys.Press(ref none), "next page");
                    T.Check(keys.Focused.Kind == Kind.Page && keys.Page == (page + 1) % keys.Pages, "stays on the page key");
                }
            }
        }

        [Test]
        private static void NoKeyLiesOnAnotherOrOutside()
        {
            foreach (var keys in new[] { Text(), Address() })
                foreach (var key in keys.Keys)
                {
                    T.Check(key.X >= 0f && key.X + key.Width <= keys.Columns, key.Label + " is on the keyboard");
                    T.Check(!keys.Keys.Any(o => o != key && o.Row == key.Row && o.X < key.X + key.Width && key.X < o.X + o.Width), key.Label + " is free");
                }
        }
    }
}
