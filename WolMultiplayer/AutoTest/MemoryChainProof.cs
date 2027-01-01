#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Do wizards that the game has destroyed stay in memory, and who keeps them? Each has some 3 MB with it: all its arcana with their numbers. A soak says so only after half an hour, and by
    // the first list alone (HeldWalk); this takes some minutes, and goes from each old wizard back to every root (HeldGraph).
    //   memory-rounds   versus: the arena makes all wizards anew for each round, without a scene load. Eight rounds in which the bots cast all they have, a minion among it
    //   memory-floors   co-op: a floor with fights, the next one, everybody dies, back in the hub, three times over
    // At the end the wizards stand still for longer than the mod may keep what is gone (GoneSweep: 60 s). Then every screen says:
    //   note old-wizards      how many of the wizards that were are still in memory after a collection
    //   note old-wizards-by   for each root: how many of them it reaches by itself, and for how many more it takes others on the way; with one way
    //   note old-wizards-link by which way one old wizard keeps another, and how often
    //   note memory-round     MB in use after a collection, and the original's list of texts, before each round or floor
    //   note gone-but-named   at the end, for each list: how many entries name something that the game has destroyed
    //   hats-on               every wizard gets a hat (a relic) in each round or on each floor, and wears it on this screen
    //   minions-came          each round made a helper on this screen: the recorder's list of their pictures is empty by itself where there are none
    //   lists-let-go          no list of the mod or its recorder, nor the game's of hats, has more than a few of those by then, and no attack of a pool names one
    //   last-ones-let-go      the game's last burst, explosion, stream and whip (GoneThings): the test names destroyed ones there before each round, and at the end none is named.
    //                         The same for the arcana that a run's notes of a player name, and for whose a card was. Without the fix (GoneThings.LetGoOfTheLast: return at once): all four,
    //                         and in memory-rounds both notes
    //   old-wizards-gone      no more of them than one round has: a number that looks like an address keeps one now and then
    [Scenario("memory-rounds", 8)]
    [Scenario("memory-floors", 3)]
    internal sealed class MemoryChainProof : SoakSession
    {
        private const float FightSec = 12f, StandSec = 85f, CountSec = 150f, RoundSec = 20f;
        private const string Count = "count", Hats = "hats";
        private const float HatsSec = 8f;
        private const int MostNamed = 5;

        private readonly int _rounds;
        private readonly OldWizards _wizards;
        private string _did = "";
        private int _number;
        private int _mostGone; // names of destroyed things in the mod's lists, and attacks that name one, at most as a round ended
        private Dictionary<string, int> _gone = new Dictionary<string, int>(); // the same per list, at the end
        private int _attacksGone;
        private string[]? _lastNamed; // at the end
        private float _hatsFrom; // 0: nobody is putting one on
        private int _hatRounds, _hatsOn;
        private const int MinionButton = 2;
        private readonly HashSet<int> _minions = new HashSet<int>(); // the numbers that the host gave them
        private static readonly System.Reflection.FieldInfo Hat = HarmonyLib.AccessTools.Field(typeof(HeadgearItem), "curHeadgear");

        private static bool WearsAHat(Player? wizard) => wizard != null && wizard.inventory.itemDict.TryGetValue(GradCap.staticID, out var relic)
            && Hat.GetValue(relic) is Headgear hat && hat != null && hat.gameObject.activeInHierarchy && hat.GetComponentInChildren<SpriteRenderer>() is SpriteRenderer picture && picture.enabled;

        public MemoryChainProof(IScenarioHost test, int rounds) : base(test, test.ScenarioName == "memory-rounds")
        {
            _rounds = rounds;
            _wizards = new OldWizards(test.Note);
            _bot.Everything = true;
            GuestClaims.BelieveAll = true;
            Plugin.BeforeForgetting = CountGone;
            GoneSample.Put();
        }

        // In co-op a level load lets go of all that went with the last level, so between two rounds there is nothing left to see, and a count that is always 0 proves nothing.
        // Behind the loading screen it holds nobody up. In versus no level is loaded in a match, and there the count between the rounds sees what waits for its 40 s.
        private void CountGone() => _mostGone = Math.Max(_mostGone, AttackMemory.CountGone() + HeldMemory.Gone().Where(IsMods).Sum(one => one.Value));

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus) yield return Load(Arena.Scene);
            for (int round = 0; round < _rounds; round++)
            {
                if (Versus) yield return Bell();
                yield return Do("round");
                if (Versus) yield return Do(Hats);
                if (Versus) yield return Round(FightSec);
                else
                {
                    foreach (int floor in new[] { 0, 1 })
                    {
                        yield return Load(GameController.levelNameList[(round + floor) % GameController.levelNameList.Count]);
                        yield return Until("free-to-walk", 15f, () => !AnyPaused());
                        yield return Do(Hats);
                        for (int group = 0; group < 2; group++) yield return FightNearest(FightSec);
                    }
                    yield return EndRun(round);
                }
            }
            yield return Do("round");
            yield return Wait(StandSec);
            yield return Do(Count);
        }

        // On every screen, and then goes on.
        private IEnumerator Do(string what)
        {
            int number = ++_number;
            Say.Dress = number + "|" + what;
            yield return Until(what, what == Count ? CountSec : RoundSec, () => _me.Dressed == number && EveryGuest(guest => guest.Dressed == number));
        }

        protected override void EachFrame()
        {
            _wizards.See();
            foreach (var one in EnemyStateSync.Puppets)
                if (one != null && one.Entity != null && !(one.Entity is Enemy)) _minions.Add(one.Id);
            var orders = Test.IsHostRole ? Say : LaneLink.Host;
            if (orders == null || orders.Dress == "" || orders.Dress == _did) return;
            string[] order = orders.Dress.Split('|');
            if (order[1] == Count)
            {
                _bot.LetGo(); // it names the wizard that it fought last
                _lastNamed ??= GoneThings.GoneOnesNamed();
                if (_attacksGone == 0 && _gone.Count == 0) Test.Note("gone-but-named", $"attacks {_attacksGone = AttackMemory.CountGone()}, " +
                    string.Join(", ", (_gone = HeldMemory.Gone()).OrderByDescending(one => one.Value).Select(one => $"{one.Key} {one.Value}").ToArray()));
                if (!_wizards.Counted()) return;
            }
            else if (order[1] == Hats)
            {
                if (_hatsFrom == 0f)
                {
                    _hatsFrom = Time.unscaledTime;
                    if (Versus && GameController.playerScripts[InputCapture.LocalSlot] is Player own && own != null)
                    {
                        var hand = own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
                        Wardrobe.Put(hand, MinionButton, new RunArcana { Id = HelpersPlan.Fire });
                        PlayerConfigSync.GiveArcana(own, hand, new RunArcana { Id = "" });
                        PlayerConfigSync.Hurry();
                    }
                    // In versus nobody tells a guest of a relic that comes in the middle of a match.
                    if (Versus || Test.IsHostRole)
                        foreach (int slot in Party())
                            if (GameController.playerScripts[slot] is Player bare && bare != null && !bare.inventory.ContainsItem(GradCap.staticID)) bare.inventory.AddItem(GradCap.staticID, false, true);
                }
                bool on = Party().All(slot => WearsAHat(GameController.playerScripts[slot]));
                if (!on && Time.unscaledTime < _hatsFrom + HatsSec) return;
                _hatsFrom = 0f;
                _hatRounds++;
                if (on) _hatsOn++;
                else Test.Note("hat-missing", $"{order[0]}: on the head of " + string.Join(", ", Party().Where(slot => WearsAHat(GameController.playerScripts[slot])).Select(slot => slot.ToString()).ToArray()) + " only");
            }
            else
            {
                Test.Note("memory-round", $"{order[0]}: {GC.GetTotalMemory(true) >> 20} MB, {_wizards.Seen} wizards so far");
                HeldMemory.TellTexts();
                GoneSample.NameGoneOnes();
                CountGone();
            }
            _did = orders.Dress;
            _me.Dressed = int.Parse(order[0]);
        }

        protected override void Judge(bool isHost)
        {
            Decide("bot-fought", BotAttacks > 0, $"{BotAttacks} attacks by this copy's wizard");
            Decide("wizards-made-anew", _wizards.Were >= _rounds * (Versus ? 2 : 1), $"{_wizards.Were} were destroyed in {_rounds} rounds");
            // The thread's own time. One of fifty: a collection of memory can fall into a part.
            Decide("forgetting-takes-no-time", GoneThings.Parts > 0 && GoneThings.LongParts * 50 <= GoneThings.Parts,
                $"{GoneThings.Rounds} rounds, {GoneThings.LongParts} of {GoneThings.Parts} parts took over a millisecond, the longest {GoneThings.LongestMs:F2} ms{(GoneThings.Longest == "" ? "" : ": " + GoneThings.Longest)}");
            if (Versus) Decide("minions-came", _minions.Count >= _rounds, $"{_minions.Count} helpers here in {_rounds} rounds");
            // Longer than any list may keep what is gone. A helper that ends by itself while they stand can still be named.
            var kept = _gone.Where(IsMods).Where(one => one.Value > MostNamed).Select(one => $"{one.Key} {one.Value}").ToList();
            if (_attacksGone > MostNamed) kept.Add($"attacks at rest {_attacksGone}");
            // The game's list of hats loses whoever is gone. Who comes back in the next round wears his all the same, on every screen.
            Decide("hats-on", _hatRounds >= _rounds && _hatsOn == _hatRounds, $"everybody wore a hat here in {_hatsOn} of {_hatRounds} rounds or floors");
            // The look must have found the one that the test put there itself. How many of the mod's wait at a moment is chance: 4 in memory-floors 2026-12-30_12-06-08.
            bool sees = _gone.TryGetValue(GoneSample.Name, out int samples) && samples == 1;
            Decide("lists-let-go", sees && kept.Count == 0, !sees ? "the look does not find the destroyed thing that the test itself put into a list" : kept.Count == 0 ? $"{_mostGone} names of destroyed things at most before they were let go of, and no list has over {MostNamed} at the end"
                : $"over {MostNamed} names of destroyed things after {StandSec:F0} s of rest: " + string.Join(", ", kept.ToArray()));
            Decide("last-ones-let-go", _lastNamed != null && _lastNamed.Length == 0, _lastNamed == null ? "it was never looked at" : _lastNamed.Length == 0 ? "no destroyed one is named there" : "still named: " + string.Join(", ", _lastNamed));
            Decide("old-wizards-gone", _wizards.Left >= 0 && _wizards.Left <= Guests + 1, $"{_wizards.Left} of {_wizards.Were} destroyed wizards are still in memory, {Guests + 1} at most{(_wizards.Holders == "" ? "" : ", held by " + _wizards.Holders)}");
        }

        // The recorder's are among the mod's, and one is not, but the mod lets go of it.
        private static bool IsMods(KeyValuePair<string, int> list) => list.Key.StartsWith("mod ", StringComparison.Ordinal)
            || list.Key == "game Headgear._equippedHeadgearList";

        private void Decide(string check, bool good, string detail)
        {
            if (good) Test.Pass(check, detail);
            else Test.Fail(check, detail);
        }
    }

    /// <summary>One destroyed thing in a list, for the test to find: a look that finds nothing proves nothing.</summary>
    internal static class GoneSample
    {
        private sealed class Sample : MonoBehaviour { } // one of the engine's own classes does not count (HeldMemory.Gone)

        private static readonly List<MonoBehaviour> _one = new List<MonoBehaviour>();
        internal const string Name = "tools GoneSample._one";

        /// <summary>A destroyed one in each field of the game that names the last of its kind.</summary>
        internal static void NameGoneOnes()
        {
            foreach (var last in GoneThings.LastOnes)
            {
                if (last == null) continue;
                var here = new GameObject("LastOneSample");
                here.SetActive(false); // it does not wake up
                last.SetValue(null, here.AddComponent(last.FieldType));
                UnityEngine.Object.DestroyImmediate(here);
            }
        }

        internal static void Put()
        {
            _one.Clear();
            var here = new GameObject("GoneSample");
            _one.Add(here.AddComponent<Sample>());
            UnityEngine.Object.DestroyImmediate(here);
        }
    }
}
#endif
