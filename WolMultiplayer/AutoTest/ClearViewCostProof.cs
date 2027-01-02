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
    // clear-view-cost (4 instances, suite scaling): what the outlines cost each screen. Twenty enemies, who strike nobody, walk after four wizards, who cast nothing and are put now here, now there, with the option at Off and at Players and Enemies in turn, four
    // times each and not always Off first, so that what else the computer does meanwhile, and what only the beginning costs, hits both. Nobody dies. The limits were set before the first run.
    //   outlines-own-time   the mod's own work for them: at most 200 microseconds a picture
    //   outlines-garbage    it leaves no more than a byte a picture, measured over thousands of drawings in one frame: the memory in use is told in blocks of some KB, and other threads use some
    //                       too. What the drawing makes is in each of several such bursts, what others make is not, so the smallest counts. And the whole game not over a twentieth more
    //   outlines-work       the main thread works at most a tenth longer in a picture, or under half a millisecond more: what the engine does to draw them is in it
    //   outlines-first-drawing  no single drawing works longer than 4 ms, the first ones of new enemies and the switching on too: what is made for them then is no long picture.
    //                           And none makes more pictures than EdgeRules.MostAtOnce: 24 at once were 6.2 ms
    //   outlines-frames     a picture is at most a twentieth longer, and at most a fifth more of them, or one a minute, take over 50 ms
    // Each half begins with a collection of garbage on every screen, before it is measured. Of 32 long pictures in the first two plays 31 were the game's own collections: one every 20 to 28 s,
    // the guests in step with each other, so halves of 17 s beat against them, and one coincidence counted three times. How many fell into each half is in the note "measured".
    // Not measured: what the graphics card does. The frame rate is the one that the harness allows.
    [Scenario("clear-view-cost")]
    internal sealed class ClearViewCostProof : SoakSession
    {
        private const string FightScene = "IceBossLevel";
        private const int Crowd = 20, Turns = 4, Moves = 5, Bursts = 6, LeastBursts = 3, InBurst = 5000, LongMs = 50, MostOwnUs = 200, LeastEdges = Crowd / 2; // a picture, on average: the enemies take turns to be out of sight
        private const float TurnSec = 15f, SettleSec = 2f, MostWork = 1.1f, MostWorkMs = 0.5f, MostFrame = 1.05f, MostGarbage = 1.05f, MostLong = 1.2f, MostAtOnceMs = 4f;
        private static readonly string[] Kinds = { "Knight", "Rogue", "Archer", "Lancer", "SkeletonMage", "FrostKnight", "WindArcher", "ThunderLancer", "EarthMage", "FlameRogue" };

        private sealed class Sum
        {
            public double Sec, WorkMs, Bytes, OwnTicks, OwnBytes;
            public int Pictures, Long, Edges, Collections;
        }

        private readonly StageFile _order = new StageFile("clear-view-cost");
        private readonly Sum[] _sums = { new Sum(), new Sum() };
        private readonly int _before;
        private BossRoomEventHandler? _room;
        private Vector2 _middle;
        private string _seen = "";
        private int _which = -1, _next = -1, _collections, _collectionsBefore, _edgesInBurst, _drawings, _makings, _mostMade, _madeBefore;
        private double _longestMs, _longestWorked, _mostWorked;
        private readonly List<long> _bursts = new List<long>();
        private double _cpu;
        private bool _crowd;
        private float _side = 1f;
        private long _used, _ownTicks, _ownBytes, _workedBefore;

        public ClearViewCostProof(IScenarioHost test) : base(test, false)
        {
            _before = Settings.GetInt(ClearView.SettingId);
            ThreadClock.Measure();
            EdgeWatch.Watching = false; // it would be measured too
            if (test.IsHostRole) _order.Clear();
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(FightScene);
            yield return Until("wizards-free", 30f, () => _room != null && GameController.playerScripts[0].fsm.currentStateName != "Paused");
            _middle = SpellSweepProof.OpenPlace(_room!.transform.Find("BossSpawnPosition").position);
            foreach (int slot in Party()) PlaceEverywhere(GameController.playerScripts[slot], _middle + new Vector2(1.5f * slot, 0f));
            _crowd = true;
            for (int turn = 0; turn < Turns; turn++)
                for (int half = 0; half < 2; half++)
                {
                    int which = turn % 2 == 0 ? half : 1 - half;
                    _order.Write($"set {which} {turn}");
                    Fill(Crowd);
                    Move();
                    yield return Wait(SettleSec);
                    _order.Write($"measure {which} {turn}");
                    for (int i = 0; i < Moves; i++)
                    {
                        Move();
                        if (turn == Turns - 1 && half == 0 && i == Moves / 2) Fill(Crowd + 1); // one more comes while it is measured, and gets an outline made for it
                        yield return Wait(TurnSec / Moves);
                    }
                }
            for (int i = 0; i < Bursts; i++)
            {
                _order.Write("burst " + i);
                yield return Wait(1.5f);
            }
            _order.Write("rest");
            _crowd = false;
            yield return Wait(1f);
        }

        // So the crowd keeps walking.
        private void Move()
        {
            _side = -_side;
            foreach (int slot in Party()) PlaceEverywhere(GameController.playerScripts[slot], _middle + new Vector2(_side * 4f, 1.5f * (slot - 0.5f * Guests)));
        }

        private void Fill(int crowd)
        {
            int there = LivingEnemies().Count();
            for (int i = there; i < crowd; i++)
            {
                float angle = 2f * Mathf.PI * i / Crowd;
                Vector2 at = _middle + new Vector2(6f * Mathf.Cos(angle), 3f * Mathf.Sin(angle));
                HarmlessEnemy.Make(Enemy.Spawn(Kinds[i % Kinds.Length], Ground.Near(at) ?? _middle, Level.levelContainer, false, true, false, true, false));
            }
        }

        protected override void EachFrame()
        {
            if (_room == null && ActiveScene.Name == FightScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            if (Test.IsHostRole && _crowd) KeepAll();
            double cpu = FrameCauses.ThreadCpuMs(), worked = cpu - _cpu;
            long used = GC.GetTotalMemory(false), made = used - _used, ownTicks = ClearView.Ticks - _ownTicks, ownBytes = ClearView.Garbage - _ownBytes;
            _cpu = cpu;
            _used = used;
            _ownTicks = ClearView.Ticks;
            _ownBytes = ClearView.Garbage;
            int collections = GC.CollectionCount(0) - _collections, madeNow = ClearView.Made - _madeBefore;
            _madeBefore = ClearView.Made;
            if (ownTicks > 0 && collections == 0) Longest(ownTicks * 1e3 / System.Diagnostics.Stopwatch.Frequency, (ClearView.WorkedUs - _workedBefore) / 1000.0, madeNow); // a collection is no work of the drawing, in whosever time it comes
            _workedBefore = ClearView.WorkedUs;
            if (_which >= 0)
            {
                var sum = _sums[_which];
                sum.Pictures++;
                sum.Sec += Time.unscaledDeltaTime;
                sum.WorkMs += worked;
                sum.Bytes += Math.Max(0, made); // a collection takes some away
                sum.OwnTicks += ownTicks;
                sum.OwnBytes += ownBytes;
                sum.Edges += ClearView.Shown;
                sum.Collections += collections;
                if (1000f * Time.unscaledDeltaTime > LongMs)
                {
                    sum.Long++;
                    Plugin.Log.LogInfo($"[Outlines] long picture: outlines={(_which == 0 ? "off" : "on")} {1000f * Time.unscaledDeltaTime:F0} ms, main thread {worked:F0} ms, collections {collections + _collectionsBefore}, outlines made {madeNow}, drawing {ownTicks * 1e3 / System.Diagnostics.Stopwatch.Frequency:F2} ms");
                }
            }
            _collections = GC.CollectionCount(0);
            _collectionsBefore = collections; // the time of a long picture is told one picture later
            if (_next >= 0) Settings.Set(ClearView.SettingId, ClearView.Choices[_next]);
            _next = -1;
            string order = _order.Read();
            if (order == _seen) return;
            _seen = order;
            string[] words = order.Split(' ');
            _which = words[0] == "measure" ? int.Parse(words[1]) : -1;
            if (words[0] == "burst")
            {
                Settings.Set(ClearView.SettingId, ClearView.Choices[3]);
                long bytes = ClearView.BytesOf(InBurst);
                _edgesInBurst = ClearView.Shown;
                if (bytes >= 0) _bursts.Add(bytes);
            }
            if (words[0] != "set") return;
            GC.Collect();
            _next = words[1] == "0" ? 0 : 3; // a frame later: the drawing that makes all outlines at once would be left out with the collection
        }

        // The limit is for what the drawing works. On a full computer another program can have the processor in the middle of it: told beside it, by the clock on the wall.
        private void Longest(double ms, double worked, int made)
        {
            _drawings++;
            if (made > 0) _makings++;
            if (worked > _mostWorked)
            {
                _mostWorked = worked;
                _mostMade = made;
            }
            if (ms <= _longestMs) return;
            _longestMs = ms;
            _longestWorked = worked;
        }

        // Their number stays, and nobody of the party falls.
        private void KeepAll()
        {
            foreach (int slot in Party())
                if (GameController.playerScripts[slot] is Player wizard && !wizard.IsDead) wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
            foreach (var enemy in LivingEnemies()) enemy.health.CurrentHealthValue = (int)enemy.health.healthStat.ModifiedValue;
        }

        protected override void Judge(bool isHost)
        {
            Settings.Set(ClearView.SettingId, ClearView.Choices[_before]);
            Sum off = _sums[0], on = _sums[1];
            if (off.Pictures == 0 || on.Pictures == 0 || off.Edges > 0 || on.Edges < LeastEdges * on.Pictures || off.WorkMs <= 0)
            {
                Test.Fail("outlines-work", $"nothing was tested: {off.Pictures} and {on.Pictures} pictures, {on.Edges} edges with the option on, {off.Edges} with it off; at least {LeastEdges} a picture are needed, and none");
                return;
            }
            for (int i = 0; i < 2; i++)
            {
                var sum = _sums[i];
                Test.Note("measured", $"outlines={(i == 0 ? "off" : "on")} picture={1000 * sum.Sec / sum.Pictures:F2}ms work={sum.WorkMs / sum.Pictures:F2}ms over-{LongMs}ms={sum.Long} of {sum.Pictures} collections={sum.Collections} garbage={sum.Bytes / sum.Pictures:F0} bytes a picture, pictures of edges={(double)sum.Edges / sum.Pictures:F1}");
            }
            double ownUs = on.OwnTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency / on.Pictures, ownBytes = _bursts.Count == 0 ? double.MaxValue : (double)_bursts.Min() / InBurst;
            Check("outlines-own-time", on.OwnTicks > 0 && ownUs <= MostOwnUs, $"{ownUs:F0} microseconds a picture, limit {MostOwnUs}");
            Check("outlines-first-drawing", _drawings >= on.Pictures / 2 && _makings > 0 && _mostWorked > 0 && _mostWorked <= MostAtOnceMs && ClearView.MostMadeAtOnce <= EdgeRules.MostAtOnce, $"{_mostWorked:F2} ms of work at most in one of {_drawings} drawings ({_mostMade} outlines made in it; {_makings} drawings made some, {ClearView.Made} in all), limit {MostAtOnceMs}; at most {ClearView.MostMadeAtOnce} made in one drawing, allowed {EdgeRules.MostAtOnce}; the longest by the clock {_longestMs:F2}, of which it worked {_longestWorked:F2}");
            double bytesOff = off.Bytes / off.Pictures, bytesOn = on.Bytes / on.Pictures;
            Check("outlines-garbage", _bursts.Count >= LeastBursts && _edgesInBurst > 0 && ownBytes <= 1 && bytesOn <= bytesOff * MostGarbage, $"{ownBytes:F2} bytes a picture of their own ({_bursts.Count} bursts of {InBurst} drawings with {_edgesInBurst} edges: {string.Join(" ", _bursts.Select(one => one.ToString()).ToArray())}); beside other threads {on.OwnBytes / on.Pictures:F0}; the whole game {bytesOff:F0}, with them {bytesOn:F0}");
            double workOff = off.WorkMs / off.Pictures, workOn = on.WorkMs / on.Pictures;
            Check("outlines-work", on.Edges > 0 && workOn <= Math.Max(workOff * MostWork, workOff + MostWorkMs), $"{workOff:F2} ms a picture, with them {workOn:F2}");
            double frameOff = 1000 * off.Sec / off.Pictures, frameOn = 1000 * on.Sec / on.Pictures, longOff = 60 * off.Long / off.Sec, longOn = 60 * on.Long / on.Sec;
            Check("outlines-frames", on.Edges > 0 && frameOn <= frameOff * MostFrame && longOn <= Math.Max(longOff * MostLong, longOff + 1),
                $"{frameOff:F2} ms a picture, with them {frameOn:F2}; over {LongMs} ms {longOff:F1} a minute, with them {longOn:F1}");
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
