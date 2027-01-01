using System;
using System.Globalization;

namespace WolMultiplayer.Baseline
{
    // The parts of the probe that need no game. Times are milliseconds of the PC's own counter,
    // which all games on it share.

    // One situation to measure, e.g. "room-120", "floor50-free", "fight90-free", "room-120-d200", "room-120-l5":
    // place (with a number: at least so many enemies on the floor), frame rate cap, and a line with a round trip in ms (d) or loss in percent (l).
    // "-parts" at the end: where the time of a picture goes. "-look": what is on the screen. Both cost time themselves, so such a phase is
    // never read as how fast the game is.
    internal sealed class Phase
    {
        internal string Name = "", Place = "";
        internal int Fps = -1;      // -1 = no cap
        internal int Enemies;       // floors: at least this many
        internal int RoundTripMs, LossPct;
        internal bool Parts, Look;

        internal bool OnFloor => Place == "floor" || Place == "fight";
        internal bool BadLine => RoundTripMs > 0 || LossPct > 0;

        internal string LineProfile => "{\"seed\":1,\"base\":{\"delayMs\":" + RoundTripMs / 2 + ",\"lossPct\":" + LossPct + "}}";

        internal static Phase Parse(string name)
        {
            string[] parts = name.Split('-');
            if (parts.Length < 2 || parts.Length > 3) throw new FormatException("not a phase: " + name);
            var phase = new Phase { Name = name, Place = parts[0] };
            if (phase.Place.StartsWith("floor") || phase.Place.StartsWith("fight") && phase.Place != "fight")
            {
                phase.Enemies = Number(phase.Place.Substring(5));
                phase.Place = phase.Place.Substring(0, 5);
            }
            else if (phase.Place != "room" && phase.Place != "fight" && phase.Place != "versus")
                throw new FormatException("unknown place: " + name);
            if (parts[1] != "free") phase.Fps = Number(parts[1]);
            if (parts.Length == 3 && parts[2] == "parts") phase.Parts = true;
            else if (parts.Length == 3 && parts[2] == "look") phase.Look = true;
            else if (parts.Length == 3)
            {
                int value = Number(parts[2].Substring(1));
                if (parts[2][0] == 'd') phase.RoundTripMs = value;
                else if (parts[2][0] == 'l') phase.LossPct = value;
                else throw new FormatException("unknown line: " + name);
            }
            return phase;
        }

        private static int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    // What every wizard does while it is measured: steps in a small square, one blow at each full second.
    // The host can so tell how late a press arrives without anything added to it.
    internal sealed class ScriptedInput
    {
        internal const int PressEveryMs = 1000, HoldMs = 100, StepMs = 250;
        internal bool Down { get; private set; }
        internal bool Held { get; private set; }
        internal bool Up { get; private set; }
        internal float MoveX { get; private set; }
        internal float MoveY { get; private set; }
        private long _second = -1;

        // Once per frame.
        internal void Step(double ms, bool active)
        {
            long now = (long)ms, second = now / PressEveryMs;
            bool was = Held;
            if (active && _second >= 0 && second != _second) Held = true;
            else if (!active || now % PressEveryMs >= HoldMs) Held = false;
            Down = Held && !was;
            Up = was && !Held;
            _second = second;

            long side = now / StepMs % 4;
            MoveX = !active ? 0f : side == 0 ? 1f : side == 2 ? -1f : 0f;
            MoveY = !active ? 0f : side == 1 ? 1f : side == 3 ? -1f : 0f;
        }

        internal static double PressDelay(double ms) => ms % PressEveryMs;
    }

    // The aim carries the time: y marks it, x is the time. Both versions send the aim as two floats.
    internal static class Stamp
    {
        internal const float Mark = 0.25f;
        private const double Range = 4194304;   // 2^22 ms; a float holds it exactly
        internal static float Of(double ms) => (float)(Math.Floor(ms % Range) / (2 * Range));
        internal static double Age(double nowMs, float x)
        {
            double age = nowMs % Range - x * 2 * Range;
            return age < -Range / 2 ? age + Range : age;
        }
    }

    internal sealed class Samples
    {
        private readonly float[] _values;
        internal int Count { get; private set; }
        internal int Lost { get; private set; }     // more than there is room for

        internal Samples(int room) { _values = new float[room]; }

        internal void Clear() { Count = 0; Lost = 0; }

        internal void Add(double value)
        {
            if (Count < _values.Length) _values[Count++] = (float)value;
            else Lost++;
        }

        internal double Mean
        {
            get
            {
                double sum = 0;
                for (int i = 0; i < Count; i++) sum += _values[i];
                return Count == 0 ? 0 : sum / Count;
            }
        }

        internal void Sort() => Array.Sort(_values, 0, Count);

        // Before Sort, of times that follow one another: the longest ones, in their order, each with when it was over: "1250:9.1,1502:8.8". Something that
        // comes again and again is seen by the time between them.
        internal string Longest(int most)
        {
            var picked = new bool[Count];
            for (int n = 0; n < most; n++)
            {
                int best = -1;
                for (int i = 0; i < Count; i++) if (!picked[i] && (best < 0 || _values[i] > _values[best])) best = i;
                if (best < 0) break;
                picked[best] = true;
            }
            var text = new System.Text.StringBuilder();
            double at = 0;
            for (int i = 0; i < Count; i++)
            {
                at += _values[i];
                if (picked[i]) text.Append(text.Length > 0 ? "," : "").AppendFormat(CultureInfo.InvariantCulture, "{0:0}:{1:0.0}", at, _values[i]);
            }
            return text.ToString();
        }

        // After Sort. The value that a share p of all samples does not exceed.
        internal double Percentile(double p) =>
            Count == 0 ? 0 : _values[Math.Max(0, (int)Math.Ceiling(p * Count) - 1)];
    }

    // Adds up times by name: "name:times a picture:ms a picture,...", the longest first.
    internal sealed class Tally
    {
        private sealed class Entry { internal long Ticks; internal int Calls; }
        private readonly System.Collections.Generic.Dictionary<string, Entry> _all = new System.Collections.Generic.Dictionary<string, Entry>();

        internal void Clear() => _all.Clear();

        internal void Add(string name, long ticks)
        {
            if (!_all.TryGetValue(name, out var entry)) _all[name] = entry = new Entry();
            entry.Ticks += ticks;
            entry.Calls++;
        }

        internal string Text(int pictures, double ticksPerMs, int most)
        {
            var names = new System.Collections.Generic.List<string>(_all.Keys);
            names.Sort((a, b) => _all[a].Ticks != _all[b].Ticks ? _all[b].Ticks.CompareTo(_all[a].Ticks) : string.CompareOrdinal(a, b));
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < names.Count && i < most; i++)
                text.Append(i > 0 ? "," : "").AppendFormat(CultureInfo.InvariantCulture, "{0}:{1:0.##}:{2:0.####}", names[i],
                    _all[names[i]].Calls / (double)Math.Max(1, pictures), _all[names[i]].Ticks / ticksPerMs / Math.Max(1, pictures));
            return text.ToString();
        }
    }
}
