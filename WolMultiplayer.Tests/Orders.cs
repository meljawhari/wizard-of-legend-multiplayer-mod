// Tries a moment in every order in which its messages can arrive.
//
// A moment is played by a small program that asks at each fork what happens: Any for what is free (how many frames lie between two events), Line for what
// the line does to one message. The first answer to Line is the quiet one. All answers to Any are tried, with every set of at most `most` messages that
// fare otherwise. The quiet ones come first, so the first order that fails is one with the fewest troubles, and its text says all that is needed to play it again.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace WolMultiplayer.Tests
{
    internal sealed class Orders
    {
        /// <summary>Plays it once. null = all is well, else what is wrong at the end.</summary>
        internal delegate string? Moment(Orders way);

        private struct Fork
        {
            public string What;
            public int Number;
            public string[] Answers;
            public bool Free;
        }

        private readonly KeyValuePair<int, int>[] _given; // fork and answer, all others 0
        private readonly List<Fork> _forks = new List<Fork>();
        private int _next;

        private Orders(KeyValuePair<int, int>[] given) { _given = given; }

        internal int Any(string what, params string[] answers) => Ask(what, 0, answers, true);

        /// <summary>number: which message of its kind.</summary>
        internal int Line(string what, int number, string[] answers) => Ask(what, number, answers, false);

        private int Ask(string what, int number, string[] answers, bool free)
        {
            int answer = _next < _given.Length && _given[_next].Key == _forks.Count ? _given[_next++].Value : 0;
            _forks.Add(new Fork { What = what, Number = number, Answers = answers, Free = free });
            return answer;
        }

        /// <summary>How many messages fare otherwise than well.</summary>
        internal int Troubles => _given.Count(g => g.Key < _forks.Count && !_forks[g.Key].Free);

        public override string ToString()
        {
            var said = new List<string>();
            for (int i = 0; i < _forks.Count; i++)
            {
                var fork = _forks[i];
                int answer = _given.Where(g => g.Key == i).Select(g => g.Value).FirstOrDefault();
                if (fork.Free) said.Add($"{fork.What}: {fork.Answers[answer]}");
                else if (answer != 0) said.Add($"{fork.What} {fork.Number}: {fork.Answers[answer]}");
            }
            return string.Join(", ", said) + $"  [{string.Join(" ", _given.Select(g => g.Key + "=" + g.Value))}]";
        }

        private const int Together = 2048; // played side by side before anybody waits for the slowest of them

        /// <summary>Returns the first failing order as text, or null, and how many were played.</summary>
        /// <param name="parts">The search is cut into so many, and this is number `part`, from 0. Each plays the orders without trouble, which are few, and its share
        /// of those with one trouble, with all that follow from them. Together they play what one search plays.</param>
        internal static string? Try(Moment moment, int most, out int played, int threads = 1, int part = 0, int parts = 1)
        {
            played = 0;
            var now = new List<KeyValuePair<int, int>[]> { new KeyValuePair<int, int>[0] };
            for (int troubles = 0; now.Count > 0; troubles++)
            {
                var later = new List<KeyValuePair<int, int>[]>();
                for (int from = 0; from < now.Count;) // it grows by the free ones
                {
                    int first = from, count = Math.Min(Together, now.Count - from);
                    from += count;
                    var ways = new Orders[count];
                    var wrongs = new string?[count];
                    var free = new List<KeyValuePair<int, int>[]>[count];
                    var trouble = new List<KeyValuePair<int, int>[]>[count];
                    void One(int i)
                    {
                        var given = now[first + i];
                        var way = ways[i] = new Orders(given);
                        if ((wrongs[i] = Play(moment, way)) != null) return;
                        // What to try after this one: the same, with one more fork behind its last.
                        List<KeyValuePair<int, int>[]> its = free[i] = new List<KeyValuePair<int, int>[]>(), more = trouble[i] = new List<KeyValuePair<int, int>[]>();
                        var forks = way._forks;
                        for (int fork = given.Length == 0 ? 0 : given[given.Length - 1].Key + 1; fork < forks.Count; fork++)
                        {
                            if (!forks[fork].Free && troubles == most) continue;
                            for (int answer = 1; answer < forks[fork].Answers.Length; answer++)
                            {
                                var next = new KeyValuePair<int, int>[given.Length + 1];
                                given.CopyTo(next, 0);
                                next[given.Length] = new KeyValuePair<int, int>(fork, answer);
                                (forks[fork].Free ? its : more).Add(next);
                            }
                        }
                    }
                    if (threads == 1) for (int i = 0; i < count; i++) One(i);
                    else Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads }, One);
                    T.GoesOn();
                    for (int i = 0; i < count; i++) // in their order, so the first failure is the same in every run
                    {
                        played++;
                        if (wrongs[i] != null) return $"{wrongs[i]}  <-  {ways[i]}";
                        now.AddRange(free[i]);
                        later.AddRange(trouble[i]);
                    }
                }
                now = troubles == 0 && parts > 1 ? later.Where((_, i) => i % parts == part).ToList() : later;
            }
            return null;
        }

        private static string? Play(Moment moment, Orders way)
        {
            try { return moment(way); }
            catch (Exception e) { return e.ToString(); }
        }

        /// <summary>Plays the order in the brackets of a failure once more, to look at it.</summary>
        internal static string? Again(Moment moment, string brackets) => moment(new Orders(brackets.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(g => g.Split('=')).Select(g => new KeyValuePair<int, int>(int.Parse(g[0]), int.Parse(g[1]))).ToArray()));

        /// <param name="threads">Several orders at once; 0: as many as this test may use (T.Threads). 1 for a class of the mod with a buffer that all its calls share.</param>
        internal static void AllAreWell(string name, Moment moment, int most, int threads = 0)
        {
            // By hand, for a longer search: ORDERS_MORE=1 tries one trouble more in every moment. That takes many minutes.
            if (int.TryParse(Environment.GetEnvironmentVariable("ORDERS_MORE"), out int more)) most += more;
            string? wrong = Try(moment, most, out int played, threads > 0 ? threads : T.Threads, T.Part, T.Parts);
            T.Check(wrong == null, $"{name}, order {played}: {wrong}");
            T.Check(wrong != null || played > 1, $"{name}: only one order");
        }
    }

    /// <summary>What is under way between two games. Half steps: 2n is before the wizards have their turn in frame n, 2n+1 between them and the mod.</summary>
    internal sealed class Wire
    {
        // Sent by the mod in frame n. The quiet answer is there before the mod's turn in the next frame.
        private static readonly string[] Unsafe = { "", "a half frame sooner", "one frame late", "three frames late", "twice", "lost", "lost with the three after it" };
        private static readonly int[] Steps = { 3, 2, 5, 9, 3, 0, 0 };
        private static readonly string[] UnsafeBefore = Unsafe.Where(a => a != "a half frame sooner").ToArray(); // the quiet ones come that soon too
        private static readonly string[] Safe = { "", "a half frame sooner", "one frame late", "three frames late" };

        private struct Parcel { public int At; public Action Open; }
        private readonly List<Parcel> _parcels = new List<Parcel>();
        private readonly string _name;
        private readonly bool _reliable;
        private int _sent, _last, _goneTo;
        internal bool BeforeWizards; // all of them arrive there, half a frame sooner

        internal Wire(string name, bool reliable = false) { _name = name; _reliable = reliable; }

        /// <summary>asks: this one is part of the moment; else it goes the quiet way.</summary>
        internal void Send(Orders way, int frame, bool asks, Action open)
        {
            int answer = asks && _sent >= _goneTo ? way.Line(_name, _sent, _reliable ? Safe : BeforeWizards ? UnsafeBefore : Unsafe) : 0;
            if (BeforeWizards && !_reliable && answer > 0) answer++;
            _sent++;
            if (Unsafe[answer] == "lost with the three after it") _goneTo = _sent + 3;
            if (Unsafe[answer] == "lost" || _sent <= _goneTo) return;
            int at = 2 * frame + Steps[answer] - (BeforeWizards && Steps[answer] > 2 ? 1 : 0);
            if (_reliable) at = _last = Math.Max(at, _last); // it never overtakes
            _parcels.Add(new Parcel { At = at, Open = open });
            if (Unsafe[answer] == "twice") _parcels.Add(new Parcel { At = at + 3, Open = open });
        }

        internal void Arrive(int step)
        {
            for (int i = 0; i < _parcels.Count; i++)
            {
                if (_parcels[i].At > step) continue;
                var open = _parcels[i].Open;
                _parcels.RemoveAt(i--);
                open();
            }
        }
    }
}
