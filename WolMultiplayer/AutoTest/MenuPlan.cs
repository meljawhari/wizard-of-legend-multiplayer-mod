#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // What the players of moments-random-menus do while the level changes. No game type in here: unit tests (MenuPlanTests).

    internal enum MenuDeed
    {
        Pause, Equipment, Map, Wheel, // buttons
        Talk, Shop,                   // at a keeper of the own room: his first words; until his menu is open
        Leave, Join,                  // the guest's connection goes at the moment; it is back just before the level changes
    }

    /// <summary>Each screen has its own moment, except the first.</summary>
    internal enum MenuMoment
    {
        Before,  // so long before the host changes the level, or strikes the last blow
        Change,  // the frame in which the new level is there; the last enemy falls
        Loading, // so long after the loading screen came; after the fall
        Arrival, // so long after the loading screen went; when the fall is over
    }

    /// <summary>Where the wizards are. Each event of the test leads from one to the next.</summary>
    internal enum MenuPlace { Room, Floor, NextFloor, Fight, Won }

    internal sealed class MenuAct
    {
        internal int Wizard, Ms, HeldMs, Keeper;
        internal MenuDeed Deed;
        internal MenuMoment Moment;

        public override string ToString() => $"{Wizard} {Deed} {Moment} {Ms} {HeldMs} {Keeper}";

        internal static MenuAct Read(string text)
        {
            string[] words = text.Split(' ');
            if (words.Length != 6) throw new FormatException("no act of a menu test: " + text);
            return new MenuAct
            {
                Wizard = Number(words[0]), Deed = (MenuDeed)Enum.Parse(typeof(MenuDeed), words[1]), Moment = (MenuMoment)Enum.Parse(typeof(MenuMoment), words[2]),
                Ms = Number(words[3]), HeldMs = Number(words[4]), Keeper = Number(words[5]),
            };
        }

        internal static int Number(string word) => int.Parse(word, CultureInfo.InvariantCulture);
    }

    internal sealed class MenuEvent
    {
        internal int Number, Lap;
        internal MenuPlace From, To;
        internal List<MenuAct> Acts = new List<MenuAct>();

        internal bool ByBlow => To == MenuPlace.Won;
        internal MenuAct? Gone => Acts.FirstOrDefault(act => act.Deed == MenuDeed.Leave || act.Deed == MenuDeed.Join);

        /// <summary>The host waits so long until it changes the level: the earliest act has to begin before.</summary>
        internal float LeadSec(float usual) => Math.Max(usual, 0.5f + Acts.Where(act => act.Moment == MenuMoment.Before && act.Deed < MenuDeed.Leave).Select(act => act.Ms / 1000f).DefaultIfEmpty(0f).Max());

        /// <summary>Versus: who wins the round that a guest who has come back only watches. Not who wins the next one too, or the match could be over.</summary>
        internal int WinnerWithout(int guest, int wizards) => Enumerable.Range(0, wizards).First(w => w != guest && w != WinnerOf(Number + 1, wizards), "a winner besides the guest");

        /// <summary>Versus: who stands at the end of the round in which this event ends.</summary>
        internal static int WinnerOf(int number, int wizards) => number % wizards;

        /// <summary>One line. No '|' in it: that parts the orders.</summary>
        public override string ToString() => $"event {Number} {Lap} {From} {To};{string.Join(";", Acts.Select(act => act.ToString()).ToArray())}";

        internal static MenuEvent Read(string line)
        {
            string[] parts = line.Trim().Split(';'), head = parts[0].Split(' ');
            if (head.Length != 5 || head[0] != "event") throw new FormatException("no event of a menu test: " + line);
            return new MenuEvent
            {
                Number = MenuAct.Number(head[1]), Lap = MenuAct.Number(head[2]), From = (MenuPlace)Enum.Parse(typeof(MenuPlace), head[3]),
                To = (MenuPlace)Enum.Parse(typeof(MenuPlace), head[4]), Acts = parts.Skip(1).Where(p => p != "").Select(MenuAct.Read).ToList(),
            };
        }
    }

    internal static class MenuPlan
    {
        internal const int Laps = 5, Keepers = 4;
        /// <summary>From the first word to the open menu of a keeper it takes 2.3 s (menus-room 2026-12-29_16-47-00). With 0.6 s none opened, in 3 tries each run.</summary>
        internal const int ShopOpensMs = 4000;
        private static readonly MenuDeed[] Buttons = { MenuDeed.Pause, MenuDeed.Equipment, MenuDeed.Map, MenuDeed.Wheel };
        /// <summary>
        /// Not in versus: the large map. The game opens it on the floors of a run only (MinimapFullscreen.Update asks inTierScene), so neither in the room of versus
        /// nor in the arena: 12 tries, none open (2026-12-29_22-31-48). MenuMomentsProof fails if a scene of versus ever has one.
        /// </summary>
        internal static readonly MenuDeed[] NotInVersus = { MenuDeed.Map };
        internal static MenuDeed[] ButtonsIn(bool versus) => versus ? Buttons.Except(NotInVersus).ToArray() : Buttons;
        internal static readonly MenuMoment[] Moments = { MenuMoment.Before, MenuMoment.Change, MenuMoment.Loading, MenuMoment.Arrival };
        private static readonly MenuPlace[] Coop = { MenuPlace.Room, MenuPlace.Floor, MenuPlace.NextFloor, MenuPlace.Fight, MenuPlace.Won, MenuPlace.Room };
        private static readonly MenuPlace[] Arena = { MenuPlace.Room, MenuPlace.Fight, MenuPlace.Won, MenuPlace.Room };

        // Cards are dealt until none is left, then all of them again: so nothing is missing by chance.
        private sealed class Deck<T>
        {
            private readonly MomentDice _dice;
            private readonly T[] _cards;
            private readonly List<T> _left = new List<T>();

            internal Deck(MomentDice dice, IEnumerable<T> cards) { _dice = dice; _cards = cards.ToArray(); }

            /// <summary>One that will do. The others stay in the deck.</summary>
            internal T Next(Func<T, bool> will)
            {
                if (!_left.Any(will)) _left.AddRange(_cards);
                var good = _left.Where(will).ToList();
                T card = good[_dice.Below(good.Count)];
                _left.Remove(card);
                return card;
            }

            internal T Next() => Next(_ => true);
        }

        private struct Card
        {
            internal MenuDeed Deed;
            internal MenuMoment Moment;
        }

        private static IEnumerable<Card> Cards(IEnumerable<MenuDeed> deeds, params MenuMoment[] moments) =>
            deeds.SelectMany(deed => moments.Select(moment => new Card { Deed = deed, Moment = moment }));

        /// <summary>
        /// In every lap one guest leaves or comes back and one event has the same button from everybody (versus: in every second lap); at the fall somebody pauses. The others draw.
        /// </summary>
        internal static List<MenuEvent> Make(int seed, int wizards, bool versus)
        {
            var dice = new MomentDice(seed);
            var buttons = new Deck<Card>(dice, Cards(ButtonsIn(versus), Moments));
            var together = new Deck<Card>(dice, Cards(ButtonsIn(versus), MenuMoment.Change, MenuMoment.Loading, MenuMoment.Arrival));
            var atFall = new Deck<Card>(dice, Cards(new[] { MenuDeed.Pause }, Moments));
            var gone = new Deck<Card>(dice, Cards(new[] { MenuDeed.Leave }, Moments).Concat(Cards(new[] { MenuDeed.Join }, MenuMoment.Before)));
            // A keeper is gone with his room.
            var keepers = new Deck<Card>(dice, Cards(new[] { MenuDeed.Talk, MenuDeed.Shop }, MenuMoment.Before, MenuMoment.Loading));
            var guests = new Deck<int>(dice, Enumerable.Range(1, wizards - 1));
            var menus = new Deck<int>(dice, Enumerable.Range(0, Keepers));
            var way = versus ? Arena : Coop;
            var loads = Enumerable.Range(0, way.Length - 1).Where(i => way[i + 1] != MenuPlace.Won).ToArray();
            var leaves = new Deck<int>(dice, loads);
            var alike = new Deck<int>(dice, Enumerable.Range(0, way.Length - 1));
            var talks = new int[wizards];
            var all = new List<MenuEvent>();
            bool shopOpened = false; // the first keeper of a run is one: by the dice alone 4 of 400 runs in versus had none before the change
            for (int lap = 0; lap < Laps; lap++)
            {
                int left = leaves.Next();
                // A lap in versus is short: with it in each, a guest would hardly come to press something of its own.
                int same = versus && lap % 2 == 1 ? -1 : alike.Next(i => i != left);
                for (int i = 0; i + 1 < way.Length; i++)
                {
                    var one = new MenuEvent { Number = all.Count + 1, Lap = lap, From = way[i], To = way[i + 1] };
                    var free = Enumerable.Range(0, wizards).ToList();
                    void Give(int wizard, Card card)
                    {
                        free.Remove(wizard);
                        var act = Act(dice, wizard, card, menus);
                        if (act.Deed == MenuDeed.Shop && act.Moment == MenuMoment.Before)
                        {
                            if (!shopOpened) act.Ms = ShopOpensMs; // one at least in each run, whatever the dice say
                            shopOpened = true;
                        }
                        one.Acts.Add(act);
                    }

                    // Who has talked least: the host never leaves and would come to it more often.
                    int Talker()
                    {
                        var least = free.Where(w => talks[w] == free.Min(f => talks[f])).ToList();
                        int wizard = least[dice.Below(least.Count)];
                        talks[wizard]++;
                        return wizard;
                    }

                    if (i == left) Give(guests.Next(), gone.Next());
                    if (i == same)
                    {
                        var card = together.Next();
                        foreach (int wizard in free.ToList()) Give(wizard, card);
                    }
                    if (one.ByBlow && free.Count > 0) Give(free[dice.Below(free.Count)], atFall.Next());
                    // Who has left waits for nobody, but the host waits for that guest: no moment is "before" then.
                    bool waits = one.Gone?.Deed == MenuDeed.Join;
                    if (one.From == MenuPlace.Room && free.Count > 0)
                        for (int n = free.Count - 1; n > 0; n--) Give(Talker(), keepers.Next(c => waits ? c.Moment != MenuMoment.Before : shopOpened || c.Deed == MenuDeed.Shop && c.Moment == MenuMoment.Before));
                    while (free.Count > 0)
                        Give(free[dice.Below(free.Count)], buttons.Next(c => !waits || c.Moment != MenuMoment.Before));
                    all.Add(one);
                }
            }
            return all;
        }

        private static MenuAct Act(MomentDice dice, int wizard, Card card, Deck<int> menus)
        {
            // Every second one in the very frame.
            bool exact = dice.Below(2) == 0;
            int ms = card.Deed == MenuDeed.Join ? 100 * dice.Below(26)
                : card.Moment == MenuMoment.Before && card.Deed == MenuDeed.Shop ? (exact ? ShopOpensMs : 100 * dice.Below(31)) // open, or in the middle of the talk
                : card.Moment == MenuMoment.Before ? (exact ? 0 : 20 * dice.Below(31))
                : card.Moment == MenuMoment.Change ? (exact ? 0 : 20 * dice.Below(11))
                : card.Moment == MenuMoment.Loading ? 50 * dice.Below(41)
                : exact ? 0 : 50 * dice.Below(17);
            return new MenuAct
            {
                Wizard = wizard, Deed = card.Deed, Moment = card.Moment, Ms = ms,
                HeldMs = card.Deed == MenuDeed.Wheel ? 400 + 100 * dice.Below(12) : 0,
                Keeper = card.Deed == MenuDeed.Talk || card.Deed == MenuDeed.Shop ? menus.Next() : 0,
            };
        }

        internal static string Write(int seed, bool versus, IEnumerable<MenuEvent> events) =>
            $"menus seed {seed} {(versus ? "versus" : "coop")}\n" + string.Join("", events.Select(e => e + "\n").ToArray());

        internal static List<MenuEvent> Read(string text) =>
            text.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("event ", StringComparison.Ordinal)).Select(MenuEvent.Read).ToList();
    }

    /// <summary>What one screen shows after an event.</summary>
    internal sealed class MenuLook
    {
        internal int Slot;
        internal string Scene = "", Floor = "", Paused = "", State = "", Error = ""; // Paused: a digit for each wizard, 1 = its player has the pause menu open
        internal bool Loading, WorldPaused, OwnPause, Wheel;
        internal float Time = 1f;
        internal List<string> Open = new List<string>(); // as MenuUse.OpenNow: "pause", "equipment:P1"
        internal float[] Paths = new float[0];           // of every wizard, while all of them walk

        private const char Between = '~';

        internal string Write() => string.Join(Between.ToString(), new[]
        {
            Slot.ToString(CultureInfo.InvariantCulture), Scene, Floor, Paused, State, Clean(Error), Bit(Loading), Bit(WorldPaused), Bit(OwnPause), Bit(Wheel),
            Time.ToString("R", CultureInfo.InvariantCulture), string.Join(",", Open.ToArray()),
            string.Join(",", Paths.Select(p => p.ToString("F2", CultureInfo.InvariantCulture)).ToArray()),
        });

        internal static MenuLook Read(string text)
        {
            string[] w = text.Split(Between);
            if (w.Length != 13) throw new FormatException("no look of a menu test: " + text);
            return new MenuLook
            {
                Slot = MenuAct.Number(w[0]), Scene = w[1], Floor = w[2], Paused = w[3], State = w[4], Error = w[5], Loading = w[6] == "1", WorldPaused = w[7] == "1",
                OwnPause = w[8] == "1", Wheel = w[9] == "1", Time = float.Parse(w[10], CultureInfo.InvariantCulture),
                Open = w[11].Split(',').Where(o => o != "").ToList(),
                Paths = w[12].Split(',').Where(p => p != "").Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray(),
            };
        }

        private static string Bit(bool on) => on ? "1" : "0";
        private static string Clean(string text) => text.Replace(Between, ' ').Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ');
    }

    internal static class MenuVerdict
    {
        internal const float GetsOn = 1f; // units, in a walk of each way

        /// <summary>With the menus as the players left them: all screens know who pauses, a menu is on its own player's screen only, and time stands only if all pause.</summary>
        internal static List<string> WhileOpen(IList<MenuLook> screens, bool versus)
        {
            var wrong = Everywhere(screens);
            string paused = new string(screens.OrderBy(s => s.Slot).Select(s => s.OwnPause ? '1' : '0').ToArray());
            bool all = !versus && paused.IndexOf('0') < 0;
            foreach (var s in screens)
            {
                if (s.Paused != paused) wrong.Add($"P{s.Slot}'s screen says {s.Paused} of the pause menus, open are {paused}");
                foreach (string open in s.Open.Where(o => o.IndexOf(":P", StringComparison.Ordinal) >= 0 && !o.EndsWith(":P" + s.Slot, StringComparison.Ordinal)))
                    wrong.Add($"on P{s.Slot}'s screen lies a menu of somebody else: {open}");
                if (s.WorldPaused != all) wrong.Add($"the world {(s.WorldPaused ? "stands" : "runs")} for P{s.Slot}, pause menus open: {paused}");
                if (s.Time != (all ? 0f : 1f)) wrong.Add($"time runs at {s.Time.ToString(CultureInfo.InvariantCulture)} for P{s.Slot}, pause menus open: {paused}");
            }
            return wrong;
        }

        /// <summary>After every player has closed what was still open.</summary>
        internal static List<string> Closed(IList<MenuLook> screens)
        {
            var wrong = Everywhere(screens);
            foreach (var s in screens)
            {
                if (s.Open.Count > 0) wrong.Add($"still open on P{s.Slot}'s screen: {string.Join(" ", s.Open.ToArray())}");
                if (s.OwnPause || s.Paused.IndexOf('1') >= 0) wrong.Add($"P{s.Slot}'s screen still says {s.Paused} of the pause menus");
                if (s.Wheel) wrong.Add($"the wheel is still open on P{s.Slot}'s screen");
                if (s.WorldPaused || s.Time != 1f) wrong.Add($"time runs at {s.Time.ToString(CultureInfo.InvariantCulture)} for P{s.Slot}, the world {(s.WorldPaused ? "stands" : "runs")}");
            }
            return wrong;
        }

        /// <summary>Who of these got nowhere, on whose screen.</summary>
        internal static List<string> Walked(IList<MenuLook> screens, IEnumerable<int> walkers) =>
            (from s in screens from slot in walkers
             where slot >= s.Paths.Length || s.Paths[slot] < GetsOn
             select $"P{slot} is stuck on P{s.Slot}'s screen: walked {(slot < s.Paths.Length ? s.Paths[slot].ToString("F2", CultureInfo.InvariantCulture) : "nothing")}, {s.State} there").ToList();

        private static List<string> Everywhere(IList<MenuLook> screens)
        {
            var wrong = new List<string>();
            var first = screens[0];
            foreach (var s in screens)
            {
                if (s.Loading) wrong.Add($"P{s.Slot} is still loading");
                if (s.Scene != first.Scene || s.Floor != first.Floor) wrong.Add($"P{s.Slot} is in {s.Scene} {s.Floor}, P{first.Slot} in {first.Scene} {first.Floor}");
                if (s.Error != "") wrong.Add($"error on P{s.Slot}'s screen: {s.Error}");
            }
            return wrong;
        }
    }
}
#endif
