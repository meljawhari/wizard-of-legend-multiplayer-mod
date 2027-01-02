#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // floor-build (2 instances, suite scaling): does the game build floors with more rooms than it was made for (GroupBalance.cs: one more By Group for three or four wizards, two with Harder)?
    // It lays its rooms at random and begins a floor anew when there is no place left. All five areas, with the game's number for two wizards, one and two more, in turn.
    //   built-<rooms>   every floor was built with all its rooms, for the guest too, and none that was built in one go took over 30 s. One begun anew has the time of each try: with 14 rooms,
    //                   which only a host who chooses them gets, one in 185 was begun three times and took 30.2 s (2027-01-01_23-49-58)
    //   in-time-<rooms> the longest of all floors, tries included, until everybody is in: a guest gives its floor up after GuestFloor.TimeLimit and goes to the title screen. Nothing else
    //                   gives up sooner: the host and the guest wait for each other (ArrivalGate, ArriveTogether) only from when they are ready themselves, the line counts as lost after 5 s
    //                   without a word, which a loading game goes on sending, a game that hangs after 60 s, and who joins meanwhile waits on. The game itself begins anew without an end
    //   anew-by-group   the game did not begin the floors with one more room anew more often than chance makes of its usual rate
    //   building-time   of the floors built in one go, those do not take over 1.5 s longer than the floors with the game's number in the same area
    // Both bounds, and what they can still find: FloorRule.cs.
    // Both limits were set before anything was measured. Two more rooms do not keep them (2027-01-01_19-23-37: 5 of 42 begun anew, 2.4 s longer), so By Group gives four wizards one,
    // and two are only for a host who chooses them: for those only built-<rooms> is asked, and the rest is noted.
    // Read the "measured" notes: floors, times begun anew, seconds, rooms and enemies for each number.
    [Scenario("floor-build")]
    internal sealed class FloorBuildProof : SoakSession
    {
        private const float MostSec = 30f, LookSec = 1f, TotalSec = 1500f;
        private const int Laps = 12, LeastOfEach = 30;
        private static readonly int ByGroup = (int)BalanceTable.Of(BalanceValue.Rooms, BalanceTable.ByGroup, BalanceTable.MostPlayers);
        private static readonly int MostMore = (int)BalanceTable.Of(BalanceValue.Rooms, BalanceTable.More, BalanceTable.MostPlayers);
        private static readonly string[] Areas = { "Ice", "Earth", "Fire", "Air", "Lightning" };

        private sealed class Sum
        {
            public int Floors, Anew, Unbuilt, Enemies;
            public float Sec, Longest, LongestOnce;
            public readonly Dictionary<string, List<double>> Once = Areas.ToDictionary(area => area, _ => new List<double>()); // begun once
        }

        private static int _more, _starts;
        private static float _begun;
        private readonly Sum[] _sums = Enumerable.Range(0, MostMore + 1).Select(_ => new Sum()).ToArray();
        private int _rooms; // the game's own number

        public FloorBuildProof(IScenarioHost test) : base(test, false)
        {
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LayoutGenerator), "SetGenerationVars"), postfix: new HarmonyMethod(typeof(FloorBuildProof), nameof(Begins)));
        }

        // Also when the game begins anew.
        private static void Begins(ref int ___roomsRemaining)
        {
            if (_starts++ == 0) _begun = Time.realtimeSinceStartup;
            else
            {
                float limit = 1.75f * Traverse.Create(typeof(LevelGenerator)).Field("failsafeTime").GetValue<float>(); // the game has not counted this try into it yet, or a fifth of it
                Plugin.Log.LogInfo($"[AUTOTEST] begun anew after {Time.time - _startedAt:F1} s (the game allows about {limit:F1} s), {_left} rooms were missing");
            }
            _startedAt = Time.time;
            _roomsOfGame = ___roomsRemaining;
            ___roomsRemaining += _more;
        }

        private static int _roomsOfGame, _left;
        private static float _startedAt;

        protected override void EachFrame() => _left = LeftToBuild();

        private static int LeftToBuild() => (int)RoomsLeft.GetValue(null);
        private static readonly System.Reflection.FieldInfo RoomsLeft = AccessTools.Field(typeof(LayoutGenerator), "roomsRemaining");

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            float end = Time.unscaledTime + TotalSec;
            for (int lap = 0; lap < Laps; lap++)
            {
                yield return Load(ScenarioGates.HubScene); // the stages count anew here, as in a run: over 100 in a row a guest refuses (WireRead.MostStages)
                foreach (string area in Areas)
                    for (int more = 0; more <= MostMore && Time.unscaledTime < end; more++) yield return Build(area, more);
            }
        }

        private IEnumerator Build(string area, int more)
        {
            _more = more;
            _starts = 0;
            yield return Until("free-to-load", 30f, () => !LoadingScreen.loading && GameController.queuedLevelName == string.Empty);
            GameController.LoadLevel(area);
            yield return Until("building", LoadTimeoutSec, () => _starts > 0);
            yield return Until("everybody-in-" + area, LoadTimeoutSec, () => EverybodyIn(area));
            float sec = Time.realtimeSinceStartup - _begun;
            _rooms = _roomsOfGame;
            yield return Wait(LookSec); // both recordings have the floor's numbers then: the host's had missed three floors (2027-01-01_20-42-08)
            var sum = _sums[more];
            sum.Floors++;
            if (_starts > 1) sum.Anew++;
            else sum.Once[area].Add(sec);
            sum.Sec += sec;
            sum.Longest = Mathf.Max(sum.Longest, sec);
            if (_starts == 1) sum.LongestOnce = Mathf.Max(sum.LongestOnce, sec);
            if (Traverse.Create(typeof(LayoutGenerator)).Field("roomsRemaining").GetValue<int>() > 0) sum.Unbuilt++;
            sum.Enemies += Level.totalEnemyCount;
            Plugin.Log.LogInfo($"[AUTOTEST] floor {area} +{more}: begun {_starts} time(s), {sec:F1} s, {Level.totalEnemyCount} enemies");
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host waits for the guest at every floor
            for (int more = 0; more <= MostMore; more++)
            {
                var sum = _sums[more];
                int rooms = _rooms + more;
                float mean = sum.Floors == 0 ? 0f : sum.Sec / sum.Floors;
                Test.Note("measured", $"rooms={rooms} floors={sum.Floors} begun-anew={sum.Anew} seconds={mean:F2} longest={sum.Longest:F1} enemies={(sum.Floors == 0 ? 0f : sum.Enemies / (float)sum.Floors):F1}");
                string detail = $"{sum.Floors} floors, {sum.Unbuilt} with rooms missing, the longest took {sum.Longest:F1} s, in one go {sum.LongestOnce:F1} s";
                if (sum.Floors < LeastOfEach) Test.Fail("built-" + rooms, "nothing was tested, too few: " + detail);
                else if (sum.Unbuilt == 0 && sum.LongestOnce <= MostSec) Test.Pass("built-" + rooms, detail);
                else Test.Fail("built-" + rooms, detail);
                string limit = $"{sum.Floors} floors, the longest took {sum.Longest:F1} s with all its tries, a guest gives up after {GuestFloor.TimeLimit:F0} s";
                if (sum.Floors > 0 && sum.Longest < GuestFloor.TimeLimit) Test.Pass("in-time-" + rooms, limit);
                else Test.Fail("in-time-" + rooms, limit);
            }
            var most = _sums[ByGroup];
            var least = _sums[0];
            if (most.Floors == 0 || least.Floors == 0) return; // built-* has failed
            string anew = $"{most.Anew} of {most.Floors} begun anew, {least.Anew} of {least.Floors} with the game's own number";
            int bound = FloorRule.AnewByChance(most.Floors, least.Anew, least.Floors);
            if (most.Anew <= bound) Test.Pass("anew-by-group", $"{anew}, at most {bound}");
            else Test.Fail("anew-by-group", $"{anew}, at most {bound}");
            if (!FloorRule.Longer(least.Once, most.Once, out double longer, out double unsure)) Test.Fail("building-time", "nothing was tested, no area has two floors of each number that were built in one go");
            else if (FloorRule.InTime(longer, unsure)) Test.Pass("building-time", $"{longer:F2} s longer, give or take {unsure:F2}");
            else Test.Fail("building-time", $"{longer:F2} s longer, give or take {unsure:F2}: over {FloorRule.LongerSec} s, and not by chance");
        }
    }
}
#endif
