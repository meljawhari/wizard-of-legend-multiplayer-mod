#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // The random player's list (moments-random): what each wizard does and what happens to it, made from a seed before anything is played.
    // Uses no Unity type and no random numbers but its own, so that a seed gives the same list everywhere: unit tests.

    /// <summary>Tap to Signature are buttons, Walk is the stick; Pause is the menu of the wizard's own game; the rest the host does to the wizard, by MomentHooks from Blow on.</summary>
    internal enum DeedKind { Tap, Hold, Dash, Signature, Walk, PickUp, Pause, Blow, Scratch, Freeze, Death, Fall, Grab }

    internal enum MomentForm { Coop, Fight, Versus, Refused }

    internal sealed class MomentDeed
    {
        internal int At;      // ms since the stretch began
        internal int Wizard;
        internal DeedKind Kind;
        internal int What;    // the button of a Tap or Hold, the direction of a Walk in degrees
        internal int For;     // ms

        internal int End => At + For;

        /// <summary>Which finger it needs: a button, or -1 for the stick. null: none.</summary>
        internal int? Finger(int signatureButton)
        {
            switch (Kind)
            {
                case DeedKind.Tap:
                case DeedKind.Hold: return What;
                case DeedKind.Dash: return MomentPlan.DashButton;
                case DeedKind.Signature: return signatureButton;
                case DeedKind.Walk: return -1;
                default: return null;
            }
        }
    }

    /// <summary>From one quiet point to the next.</summary>
    internal sealed class MomentStretch
    {
        internal int Number;
        // By wizard: for each button a number that the scenario turns into an arcana, then the button of the signature.
        internal readonly List<int[]> Arms = new List<int[]>();
        internal readonly List<int> Foes = new List<int>(); // numbers again; Fight only
        internal readonly List<RandomBuild> Builds = new List<RandomBuild>(); // by wizard: outfit and relics, by name. None: nobody is given any
        internal readonly List<MomentDeed> Deeds = new List<MomentDeed>();

        internal int EndMs => Deeds.Count == 0 ? 0 : Deeds.Max(d => d.End);
        internal int SignatureButton(int wizard) => Arms[wizard][MomentPlan.Buttons];

        /// <summary>The same with these deeds only. The first begins at once, and the times between them stay.</summary>
        internal MomentStretch With(IEnumerable<MomentDeed> deeds)
        {
            var other = new MomentStretch { Number = Number };
            other.Arms.AddRange(Arms);
            other.Foes.AddRange(Foes);
            other.Builds.AddRange(Builds);
            var kept = deeds.OrderBy(d => d.At).ToList(); // keeps the order of equal ones
            int early = kept.Count == 0 ? 0 : kept[0].At - MomentPlan.FirstMs;
            other.Deeds.AddRange(kept.Select(d => new MomentDeed { At = d.At - early, Wizard = d.Wizard, Kind = d.Kind, What = d.What, For = d.For }));
            return other;
        }

        /// <summary>The same without this relic of this wizard. relic null: without any.</summary>
        internal MomentStretch Without(int wizard, string? relic)
        {
            var other = With(Deeds);
            var build = new RandomBuild { Outfit = Builds[wizard].Outfit };
            build.Relics.AddRange(Builds[wizard].Relics.Where(id => relic != null && id != relic));
            other.Builds[wizard] = build;
            return other;
        }

        /// <summary>What can be left out of it.</summary>
        internal int Size => Deeds.Count + Builds.Sum(build => build.Relics.Count);

        /// <summary>A line for each part, never with '|'.</summary>
        internal string Write(char lineEnd = '\n')
        {
            var lines = new List<string> { "stretch " + N(Number) };
            for (int w = 0; w < Arms.Count; w++) lines.Add($"arms {w} {string.Join(" ", Arms[w].Select(N).ToArray())}");
            for (int w = 0; w < Builds.Count; w++) lines.Add($"build {w} {Builds[w]}");
            if (Foes.Count > 0) lines.Add("foes " + string.Join(" ", Foes.Select(N).ToArray()));
            foreach (var d in Deeds) lines.Add($"do {N(d.At)} {d.Wizard} {d.Kind} {N(d.What)} {N(d.For)}");
            return string.Join(lineEnd.ToString(), lines.ToArray());
        }

        private static string N(int number) => number.ToString(CultureInfo.InvariantCulture);
    }

    internal sealed class MomentPlan
    {
        internal const int Buttons = 6, DashButton = 1, FirstArcana = 2; // 0 is the basic arcana
        internal const int StretchMs = 6000, QuietMs = 1500, FirstMs = 100;
        internal const int Stretches = 26;      // some 5 minutes, with putting on the arcana
        internal const int NearMs = 50;         // three frames
        internal const int NearOfHundred = 50;  // so many deeds come within 0 to 3 frames of another
        internal const int GapMs = 50;          // before the same finger is used again
        internal const int Numbers = 10000;     // an arcana with a higher number is one that works step by step (moments-random-refused)
        private const int MostDeaths = 2, Degrees = 360, FoeCount = 3;

        internal int Seed;
        internal MomentForm Form;
        internal readonly List<MomentStretch> All = new List<MomentStretch>();

        // How often each kind comes, of the sum.
        private static readonly int[] Weights = MakeWeights();

        private static int[] MakeWeights()
        {
            var weights = new int[Enum.GetValues(typeof(DeedKind)).Length];
            void Set(DeedKind kind, int weight) => weights[(int)kind] = weight;
            Set(DeedKind.Tap, 32);
            Set(DeedKind.Hold, 12);
            Set(DeedKind.Dash, 14);
            Set(DeedKind.Signature, 7);
            Set(DeedKind.Walk, 10);
            Set(DeedKind.PickUp, 2);
            Set(DeedKind.Pause, 2);
            Set(DeedKind.Blow, 9);
            Set(DeedKind.Scratch, 3);
            Set(DeedKind.Freeze, 4);
            Set(DeedKind.Death, 2);
            Set(DeedKind.Fall, 3);
            Set(DeedKind.Grab, 2);
            return weights;
        }

        internal static MomentPlan Make(int seed, int wizards, MomentForm form, int stretches = Stretches)
        {
            var dice = new MomentDice(seed);
            var plan = new MomentPlan { Seed = seed, Form = form };
            for (int i = 1; i <= stretches; i++) plan.All.Add(MakeStretch(dice, i, wizards, form));
            return plan;
        }

        /// <summary>Another build for each wizard in each stretch. Not in the plan of a seed itself, because the names of the relics are the game's.</summary>
        internal void Dress(BuildDeck deck)
        {
            for (int i = 0; i < All.Count; i++)
            {
                All[i].Builds.Clear();
                All[i].Builds.AddRange(deck.Round(i));
            }
        }

        private const int PairMs = 900; // of each wizard every second one: its cast before is over
        internal const int Pairs = 6;
        internal const int LeastHeldMs = 120, MostHeldMs = 350; // the steps of an arcana begin about 0.1 s after its press

        /// <summary>
        /// moments-random-refused: a guest casts, and the host looks at the press only when it strikes that wizard, some steps of the cast later. So it refuses a cast that
        /// its player already sees. Without holding the press, on one computer the word was there within 20 ms, before the first step: 2 or 3 of 78 casts had begun theirs. All arcana but the basic one and the dash work step by step. In the lists of MakeStretch that came less than once in a hundred stretches.
        /// </summary>
        internal static MomentPlan MakeRefused(int seed, int wizards, int stretches = Stretches)
        {
            var dice = new MomentDice(seed);
            var plan = new MomentPlan { Seed = seed, Form = MomentForm.Refused };
            for (int i = 1; i <= stretches; i++)
            {
                var stretch = new MomentStretch { Number = i };
                var left = new List<int>[wizards]; // the buttons that this wizard has not used
                for (int w = 0; w < wizards; w++)
                {
                    var arms = Enumerable.Range(0, Buttons + 1).Select(b => dice.Below(Numbers) + (b >= FirstArcana ? Numbers : 0)).ToArray();
                    arms[Buttons] = FirstArcana + dice.Below(Buttons - FirstArcana);
                    stretch.Arms.Add(arms);
                    left[w] = Enumerable.Range(FirstArcana, Buttons - FirstArcana).ToList();
                }
                for (int pair = 0; pair < Pairs; pair++)
                {
                    int wizard = 1 + (pair + i) % (wizards - 1), at = FirstMs + 300 + pair * PairMs + dice.Below(100);
                    int button = left[wizard][dice.Below(left[wizard].Count)];
                    left[wizard].Remove(button);
                    bool signs = button == stretch.SignatureButton(wizard);
                    stretch.Deeds.Add(new MomentDeed { At = at + LeastHeldMs + dice.Below(MostHeldMs - LeastHeldMs + 1), Wizard = wizard, Kind = DeedKind.Blow });
                    stretch.Deeds.Add(new MomentDeed { At = at, Wizard = wizard, Kind = signs ? DeedKind.Signature : DeedKind.Tap, What = signs ? 0 : button, For = 60 + dice.Below(60) });
                }
                var inOrder = stretch.Deeds.OrderBy(d => d.At).ToList();
                stretch.Deeds.Clear();
                stretch.Deeds.AddRange(inOrder);
                plan.All.Add(stretch);
            }
            return plan;
        }

        /// <summary>In the refused form: the cast that this blow refuses. null: its press was left out as the list was shortened.</summary>
        internal static MomentDeed? CastOf(MomentStretch stretch, MomentDeed blow) =>
            stretch.Deeds.LastOrDefault(d => d.Wizard == blow.Wizard && d.Finger(0) != null && d.At <= blow.At && blow.At - d.At <= MostHeldMs);

        private static MomentStretch MakeStretch(MomentDice dice, int number, int wizards, MomentForm form)
        {
            var stretch = new MomentStretch { Number = number };
            for (int w = 0; w < wizards; w++)
            {
                var arms = new int[Buttons + 1];
                for (int i = 0; i < Buttons; i++) arms[i] = dice.Below(Numbers);
                arms[Buttons] = FirstArcana + dice.Below(Buttons - FirstArcana);
                stretch.Arms.Add(arms);
            }
            if (form == MomentForm.Fight)
                for (int i = 0; i < FoeCount; i++) stretch.Foes.Add(dice.Below(Numbers));

            var deeds = stretch.Deeds;
            int line = FirstMs;
            MomentDeed? last = null;
            while (true)
            {
                bool near = last != null && dice.Below(100) < NearOfHundred;
                int at;
                // Near its beginning, or near the moment in which it lets go.
                if (near) at = (last!.For > 0 && dice.Below(2) == 0 ? last.End : last.At) + dice.Below(NearMs + 1);
                else at = line += 120 + dice.Below(680);
                if (at >= StretchMs)
                {
                    if (near) { last = null; continue; }
                    break;
                }
                int wizard = near && dice.Below(2) == 0 ? last!.Wizard : dice.Below(wizards);
                for (int tries = 0; tries < 8; tries++)
                {
                    var deed = MakeDeed(dice, at, wizard);
                    if (!Fits(deed, stretch, form, wizards)) continue;
                    deeds.Add(deed);
                    last = deed;
                    break;
                }
            }
            var inOrder = deeds.OrderBy(d => d.At).ToList();
            deeds.Clear();
            deeds.AddRange(inOrder);
            return stretch;
        }

        private static MomentDeed MakeDeed(MomentDice dice, int at, int wizard)
        {
            var deed = new MomentDeed { At = at, Wizard = wizard, Kind = (DeedKind)dice.Weighted(Weights) };
            switch (deed.Kind)
            {
                case DeedKind.Tap:
                case DeedKind.Hold:
                    int button = dice.Below(Buttons - 1);
                    deed.What = button >= DashButton ? button + 1 : button; // the dash is a kind of its own
                    deed.For = deed.Kind == DeedKind.Tap ? 30 + dice.Below(60) : 200 + dice.Below(1300);
                    break;
                case DeedKind.Dash: deed.For = 30 + dice.Below(60); break;
                case DeedKind.Signature: deed.For = 60 + dice.Below(400); break;
                case DeedKind.Walk:
                    deed.What = dice.Below(Degrees);
                    deed.For = 150 + dice.Below(550);
                    break;
                case DeedKind.Pause:
                    deed.For = 300 + dice.Below(400);
                    break;
            }
            deed.For = Math.Min(deed.For, StretchMs - deed.At);
            return deed;
        }

        private static bool Fits(MomentDeed deed, MomentStretch stretch, MomentForm form, int wizards)
        {
            int Count(DeedKind kind) => stretch.Deeds.Count(d => d.Kind == kind);
            switch (deed.Kind)
            {
                case DeedKind.Pause: // in versus the world goes on behind a menu
                    if (form == MomentForm.Versus || Count(DeedKind.Pause) > 0) return false;
                    break;
                case DeedKind.PickUp:
                    if (form == MomentForm.Versus) return false; // nothing lies there
                    break;
                case DeedKind.Death: // never the last but one: the round or the run would be over
                    if (Count(DeedKind.Death) >= Math.Min(MostDeaths, wizards - (form == MomentForm.Versus ? 2 : 1))) return false;
                    if (stretch.Deeds.Any(d => d.Kind == DeedKind.Death && d.Wizard == deed.Wizard)) return false;
                    break;
            }
            int button = stretch.SignatureButton(deed.Wizard);
            var finger = deed.Finger(button);
            return finger == null || !stretch.Deeds.Any(d => d.Wizard == deed.Wizard && d.Finger(button) == finger && d.At < deed.End + GapMs && deed.At < d.End + GapMs);
        }

        // -- The file ----------------------------------------------------------------------------

        internal static string Write(int seed, MomentForm form, IEnumerable<MomentStretch> stretches) =>
            $"moments {seed.ToString(CultureInfo.InvariantCulture)} {form}\n" + string.Join("\n", stretches.Select(s => s.Write()).ToArray()) + "\n";

        /// <summary>Lines that begin with # and empty ones are left out. Throws on anything else that it does not know.</summary>
        internal static MomentPlan Read(string text)
        {
            var plan = new MomentPlan();
            MomentStretch? stretch = null;
            foreach (string raw in text.Split('\n', ';'))
            {
                string line = raw.Trim();
                if (line == "" || line[0] == '#') continue;
                string[] p = line.Split(' ');
                int Number(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
                if (p[0] == "moments")
                {
                    plan.Seed = Number(1);
                    plan.Form = (MomentForm)Enum.Parse(typeof(MomentForm), p[2]);
                }
                else if (p[0] == "stretch") plan.All.Add(stretch = new MomentStretch { Number = Number(1) });
                else if (stretch == null) throw new FormatException("before the first stretch: " + line);
                else if (p[0] == "arms" && p.Length == Buttons + 3 && Number(1) == stretch.Arms.Count) stretch.Arms.Add(Enumerable.Range(2, Buttons + 1).Select(Number).ToArray());
                else if (p[0] == "build" && p.Length >= 3 && Number(1) == stretch.Builds.Count && Number(1) < stretch.Arms.Count) stretch.Builds.Add(RandomBuild.Read(p.Skip(2)));
                else if (p[0] == "foes") stretch.Foes.AddRange(Enumerable.Range(1, p.Length - 1).Select(Number));
                else if (p[0] == "do" && p.Length == 6 && Number(2) < stretch.Arms.Count)
                    stretch.Deeds.Add(new MomentDeed { At = Number(1), Wizard = Number(2), Kind = (DeedKind)Enum.Parse(typeof(DeedKind), p[3]), What = Number(4), For = Number(5) });
                else throw new FormatException("not a line of a list: " + line);
            }
            return plan;
        }
    }

    /// <summary>Random numbers that are the same on every computer and in every version of .NET (xorshift, 32 bits).</summary>
    internal sealed class MomentDice
    {
        private uint _state;

        internal MomentDice(int seed)
        {
            _state = unchecked((uint)seed * 2654435761u ^ 0x9E3779B9u); // seeds side by side give lists that are not alike
            if (_state == 0) _state = 1;
            for (int i = 0; i < 8; i++) Below(2);
        }

        internal int Below(int count)
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (int)(_state % (uint)count);
        }

        internal int Weighted(int[] weights)
        {
            int left = Below(weights.Sum());
            for (int i = 0; ; i++)
                if ((left -= weights[i]) < 0) return i;
        }
    }

    /// <summary>The hands of one wizard: turns its deeds into buttons, frame by frame. However long a frame is, no press is left out: each is down in one frame at least.</summary>
    internal sealed class MomentHands
    {
        private readonly List<MomentDeed> _waiting, _down = new List<MomentDeed>();
        private readonly int _signature;
        private HashSet<int> _before = new HashSet<int>();

        internal readonly HashSet<int> Held = new HashSet<int>(), Pressed = new HashSet<int>(), Released = new HashSet<int>();
        internal int? Way { get; private set; } // degrees
        internal bool AtRest => _waiting.Count == 0 && _down.Count == 0 && Held.Count == 0;

        internal MomentHands(MomentStretch stretch, int wizard)
        {
            _signature = stretch.SignatureButton(wizard);
            _waiting = stretch.Deeds.Where(d => d.Wizard == wizard && d.Finger(_signature) != null).ToList();
        }

        internal void Step(int ms)
        {
            _down.RemoveAll(d => d.End <= ms);
            Held.Clear();
            foreach (var deed in _down) if (deed.Finger(_signature) is int down && down >= 0) Held.Add(down);
            for (int i = 0; i < _waiting.Count; i++)
            {
                var deed = _waiting[i];
                if (deed.At > ms) continue;
                int finger = deed.Finger(_signature)!.Value;
                // Two presses of one button within a long frame: up for a frame first.
                if (finger >= 0 && (_before.Contains(finger) || !Held.Add(finger))) continue;
                if (finger < 0 && _down.Any(d => d.Kind == DeedKind.Walk)) continue;
                _down.Add(deed);
                _waiting.RemoveAt(i--);
            }
            Pressed.Clear();
            Pressed.UnionWith(Held.Where(b => !_before.Contains(b)));
            Released.Clear();
            Released.UnionWith(_before.Where(b => !Held.Contains(b)));
            _before = new HashSet<int>(Held);
            var walk = _down.FirstOrDefault(d => d.Kind == DeedKind.Walk);
            Way = walk?.What;
        }
    }

    /// <summary>
    /// Makes a stretch that fails shorter while it still fails: one half, the other half, each wizard alone, then smaller and smaller parts left out, and the relics of each wizard.
    /// Ask Next, play it, tell Say; Next is null when Best cannot be made shorter.
    /// </summary>
    internal sealed class MomentShortener
    {
        internal const int Plays = 5, Enough = 3; // the game is not the same twice: a fault counts if it is there in 3 of 5

        internal MomentStretch Best { get; private set; }
        internal int Tried { get; private set; }
        private readonly HashSet<string> _known = new HashSet<string>();
        private readonly Queue<MomentStretch> _next = new Queue<MomentStretch>();
        private readonly int _most;
        private int _parts = 2;
        private bool _relicsTold;
        private MomentStretch? _asked;

        internal MomentShortener(MomentStretch failing, int most = 80)
        {
            Best = failing.With(failing.Deeds);
            _most = most;
            Fill();
        }

        /// <summary>null: play it once more.</summary>
        internal static bool? Fails(int failed, int played) => failed >= Enough ? true : played - failed > Plays - Enough ? false : (bool?)null;

        internal MomentStretch? Next()
        {
            if (_asked != null) return _asked;
            if (Tried >= _most) return null;
            while (true)
            {
                while (_next.Count > 0)
                {
                    var one = _next.Dequeue();
                    if (one.Deeds.Count > 0 && one.Size < Best.Size && _known.Add(one.Write())) return _asked = one;
                }
                if (_parts < Best.Deeds.Count)
                {
                    _parts = Math.Min(2 * _parts, Best.Deeds.Count);
                    Fill();
                }
                else if (!_relicsTold)
                {
                    // Every deed that is left is needed. Which of the relics?
                    _relicsTold = true;
                    for (int w = 0; w < Best.Builds.Count; w++)
                        foreach (string relic in Best.Builds[w].Relics) _next.Enqueue(Best.Without(w, relic));
                }
                else return null;
            }
        }

        internal void Say(bool fails)
        {
            if (_asked == null) throw new InvalidOperationException("nothing was asked");
            Tried++;
            if (fails)
            {
                Best = _asked;
                _parts = Math.Max(2, Math.Min(_parts - 1, Best.Deeds.Count));
                Fill();
            }
            _asked = null;
        }

        private void Fill()
        {
            _next.Clear();
            _relicsTold = false;
            var deeds = Best.Deeds;
            var parts = Enumerable.Range(0, _parts).Select(i => deeds.Skip(i * deeds.Count / _parts).Take((i + 1) * deeds.Count / _parts - i * deeds.Count / _parts).ToList()).ToList();
            if (_parts == 2) foreach (var part in parts) _next.Enqueue(Best.With(part));
            for (int w = 0; w < Best.Arms.Count; w++) _next.Enqueue(Best.With(deeds.Where(d => d.Wizard == w))); // known ones are not asked again
            for (int w = 0; w < Best.Builds.Count; w++) _next.Enqueue(Best.Without(w, null));
            foreach (var part in parts) _next.Enqueue(Best.With(deeds.Where(d => !part.Contains(d))));
        }
    }

    /// <summary>What a quiet point says, from two looks half a second apart.</summary>
    internal static class MomentVerdict
    {
        // What happened stands in the first look only. What is there counts if it is so in both: things that go on by themselves end a little apart.
        private static readonly string[] Happened = { "R3 ", " was stunned ", " made after the word", " exception " };

        internal static List<string> Lasting(IEnumerable<string> first, IEnumerable<string> second)
        {
            var later = new HashSet<string>(second.Select(Kind));
            return first.Where(p => Happened.Any(h => p.IndexOf(h, StringComparison.Ordinal) >= 0) || later.Contains(Kind(p)))
                .Concat(second.Where(p => p.IndexOf(" exception ", StringComparison.Ordinal) >= 0)).Distinct().ToList();
        }

        /// <summary>The problem without its numbers: the same fault has others in the next play. A wizard, a guest and an enemy keep theirs.</summary>
        internal static string Kind(string problem)
        {
            var words = problem.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string bare = words[i].Trim(',', ':', ';', '!');
                if (float.TryParse(bare, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && (i == 0 || words[i - 1] != "guest")) words[i] = "#";
            }
            return string.Join(" ", words);
        }

        internal static bool SameFault(IEnumerable<string> a, IEnumerable<string> b) => a.Select(Kind).Intersect(b.Select(Kind)).Any();
    }
}
#endif
