using System;
using System.Collections.Generic;

namespace WolMultiplayer
{
    /// <summary>
    /// The keys of the on-screen keyboard: where each is, which one is chosen, and what pressing it does to the text.
    /// No Unity types: the unit tests link this file. OnScreenKeyboard shows it.
    /// </summary>
    internal sealed class ScreenKeys
    {
        internal enum KeyKind { Letter, Page, Space, Delete, Cancel, Ok }
        internal enum Outcome { Changed, Moved, Refused, Cancelled, Done }

        internal sealed class Key
        {
            public KeyKind Kind;
            public string Label = "";
            public char Letter;
            public float X, Width; // the whole keyboard is Columns wide
            public int Row;
        }

        // Every character of a US keyboard, over three pages.
        private static readonly string[][] TextPages =
        {
            new[] { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-" },
            new[] { "1234567890", "QWERTYUIOP", "ASDFGHJKL'", "ZXCVBNM,.-" },
            new[] { "!@#$%^&*()", "-_=+[]{}\\|", ";:'\",.<>/?", "`~" },
        };
        private static readonly string[] PageNames = { "abc", "ABC", "#+=" };
        private static readonly string[][] AddressPages = { new[] { "123", "456", "789", ".0" } };

        private readonly string[][] _pages;
        private readonly int _maxLength;
        private readonly Func<char, bool>? _accept;
        private readonly List<List<Key>> _rows = new List<List<Key>>();
        private float _wantedX; // going up and down past a short row leads back to the same column

        internal float Columns { get; }
        internal int Page { get; private set; }
        internal int Pages => _pages.Length;
        internal Key Focused { get; private set; } = null!;
        internal IEnumerable<Key> Keys
        {
            get { foreach (var row in _rows) foreach (var key in row) yield return key; }
        }
        internal int Rows => _rows.Count;

        /// <param name="startAtOk">There is a text already that only has to be confirmed.</param>
        internal ScreenKeys(bool address, int maxLength, Func<char, bool>? accept, bool startAtOk)
        {
            _pages = address ? AddressPages : TextPages;
            Columns = address ? 6f : 10f;
            _maxLength = maxLength;
            _accept = accept;
            Build();
            var last = _rows[_rows.Count - 1];
            Focus(startAtOk ? last[last.Count - 1] : _rows[address ? 0 : 1][0]);
        }

        private void Build()
        {
            _rows.Clear();
            float width = _pages.Length > 1 ? 1f : 2f;
            foreach (string letters in _pages[Page])
            {
                var row = new List<Key>();
                foreach (char letter in letters)
                    row.Add(new Key { Kind = KeyKind.Letter, Letter = letter, Label = letter.ToString(), Width = width });
                AddRow(row);
            }
            var actions = new List<Key>();
            if (_pages.Length > 1)
            {
                actions.Add(new Key { Kind = KeyKind.Page, Label = PageNames[(Page + 1) % _pages.Length] });
                actions.Add(new Key { Kind = KeyKind.Space, Label = "Space", Letter = ' ' });
            }
            actions.Add(new Key { Kind = KeyKind.Delete, Label = "Delete" });
            actions.Add(new Key { Kind = KeyKind.Cancel, Label = "Cancel" });
            actions.Add(new Key { Kind = KeyKind.Ok, Label = "OK" });
            foreach (var key in actions) key.Width = 2f;
            AddRow(actions);
        }

        private void AddRow(List<Key> row)
        {
            float x = 0f;
            foreach (var key in row)
            {
                key.X = x;
                key.Row = _rows.Count;
                x += key.Width;
            }
            _rows.Add(row);
        }

        internal void Focus(Key key)
        {
            Focused = key;
            _wantedX = key.X + key.Width * 0.5f;
        }

        /// <summary>One step; past the edge it goes on at the other side.</summary>
        internal void Move(int right, int down)
        {
            if (right != 0)
            {
                var row = _rows[Focused.Row];
                Focus(row[(row.IndexOf(Focused) + right + row.Count) % row.Count]);
            }
            if (down != 0) Focused = Nearest(_rows[(Focused.Row + down + _rows.Count) % _rows.Count], _wantedX);
        }

        private static Key Nearest(List<Key> row, float x)
        {
            Key best = row[0];
            foreach (var key in row)
                if (Math.Abs(key.X + key.Width * 0.5f - x) < Math.Abs(best.X + best.Width * 0.5f - x)) best = key;
            return best;
        }

        /// <summary>Presses the chosen key.</summary>
        internal Outcome Press(ref string text)
        {
            switch (Focused.Kind)
            {
                case KeyKind.Ok: return Outcome.Done;
                case KeyKind.Cancel: return Outcome.Cancelled;
                case KeyKind.Page:
                    Page = (Page + 1) % _pages.Length;
                    Build();
                    Focused = _rows[_rows.Count - 1][0]; // the same key, with its new name
                    return Outcome.Moved;
                case KeyKind.Delete:
                    if (text.Length == 0) return Outcome.Refused;
                    text = text.Substring(0, text.Length - 1);
                    return Outcome.Changed;
                default:
                    if (text.Length >= _maxLength || (_accept != null && !_accept(Focused.Letter))) return Outcome.Refused;
                    text += Focused.Letter;
                    return Outcome.Changed;
            }
        }
    }
}
