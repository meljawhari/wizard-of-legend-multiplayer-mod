#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // crowd-cost (4 instances, suite scaling): what a quarter and half as many enemies again (GroupBalance.cs: By Group for three and for four wizards) cost the host and the line.
    // A big room's eight enemies stay all the time, and two and two more come and go: 8, 10, 12, then 12, 10, 8, twelve rounds. So what else the computer does meanwhile hits all: with two long
    // turns of each, twelve cost -1.1 to +2.1 ms more than eight in eight plays. In all of those one or two had come down in a pit beside the party and were dead at once (2027-01-02_01-50-45:
    // 7, 9 and 11 lived). Now each comes where there is floor, whoever falls is replaced, and a round in which one was missing does not count. The wizards stand: what bots do is the same work whatever the number is.
    // No blow shoves them, on any screen: shoved to one spot at a wall all four took every blow for two minutes, 32 hits a second beside 7, and that came to 288 kbit/s
    // beside 208, with 8 as with 12 enemies (2027-01-02_02-01-29 and 02-08-07). Put back
    // before each part they still fell into the pits, and were put elsewhere in the middle of their way out (02-24-44, 105.1 s). The note "sent" says which messages the bytes of the measured parts are.
    // The host collects its garbage before each part, not in it: it does so by itself every 20 to 30 s, and three times that fell into the twelve (2027-01-01_21-27-11, the only long pictures).
    // Each long picture is a line "[Crowd]" in the log. The checks are for twelve, the notes "measured" for all three.
    //   frame-work   the host's main thread works at most a tenth longer in a picture, or under 1 ms more: the median of the twelve differences within a round, each of two median pictures (CrowdRule.cs)
    //   frame-rate   the host's pictures are at most a tenth longer
    //   long-pictures  at most a fifth more of them over 50 ms, or one more a minute
    //   traffic      a guest gets at most half as much again, and under 256 kbit/s
    [Scenario("crowd-cost")]
    internal sealed class CrowdCostProof : SoakSession
    {
        private const string FightScene = "IceBossLevel";
        private const int Ladders = 12, MostLadders = 16, LongMs = 50, MostKbit = 256;
        private const float PartSec = 2.3f, ComeSec = 1.3f, RestSec = 0.4f, SettleSec = 2f, Distance = 4f, MostLonger = 1.1f, MostTraffic = 1.5f, MostLongMore = 1.2f;
        private static readonly int[] Counts = { 8, 10, 12 }; // the game's, x1.25, x1.5
        private static readonly string[] Kinds = { "Knight", "Rogue", "Archer", "Lancer" };

        private sealed class Sum
        {
            public double Sec, Bytes, Made;
            public int Pictures, Long, Collections, Lived;
            public readonly long[] Sent = new long[256]; // bytes, by the kind of message, without what the line adds
            public readonly List<double> Work = new List<double>(); // ms, the median picture of each round
        }

        private readonly Sum[] _sums = { new Sum(), new Sum(), new Sum() };
        private readonly int[] _full = new int[NetManager.MaxSlots];
        private readonly List<Enemy> _crowd = new List<Enemy>();
        private static Sum? _now;
        private readonly List<double> _works = new List<double>(); // of the part that runs, each picture
        private readonly double[] _round = new double[3];
        private int _missing, _left; // pictures of this round in which one of them was dead, and rounds that did not count by it
        private readonly BoolVarStatMod _firm = new BoolVarStatMod("CrowdCost", true, 0);
        private double _cpu;
        private long _used;
        private int _collections, _before;
        private LiteNetLib.NetManager? _line;

        public CrowdCostProof(IScenarioHost test) : base(test, false)
        {
            _now = null;
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(UdpTransport), "SendToPeer"), prefix: new HarmonyMethod(typeof(CrowdCostProof), nameof(Sends)));
        }

        // Also from the line's own thread.
        private static void Sends(MsgType type, byte[] data)
        {
            if (_now is Sum now) System.Threading.Interlocked.Add(ref now.Sent[(byte)type], data.Length + 1);
        }

        private LiteNetLib.NetManager? Line()
        {
            object? transport = AccessTools.Field(typeof(NetManager), "_transport").GetValue(null);
            if (transport is HostTransports) transport = AccessTools.Field(typeof(HostTransports), "_direct").GetValue(transport);
            return transport is UdpTransport ? AccessTools.Field(typeof(UdpTransport), "_net").GetValue(transport) as LiteNetLib.NetManager : null;
        }

        protected override void EachFrame()
        {
            KeepBossAway(FightScene);
            if (ActiveScene.Name == FightScene)
                foreach (int slot in Party())
                    if (GameController.playerScripts[slot] is Player stands && stands.health != null && !stands.health.ignoreKnockbackVarStat.CurrentValue)
                        stands.health.ignoreKnockbackVarStat.AddMod(_firm);
            if (!Test.IsHostRole) return;
            long used = GC.GetTotalMemory(false), made = Math.Max(0, used - _used); // a collection takes some away
            int collections = GC.CollectionCount(0) - _collections;
            _used = used;
            _collections += collections;
            int near = collections + _before; // the time of a long picture is told one picture later
            _before = collections;
            double cpu = ThreadClock.NowMs, worked = cpu - _cpu;
            _cpu = cpu;
            foreach (int slot in Party())
                if (GameController.playerScripts[slot] is Player wizard && wizard.health != null && !wizard.IsDead)
                {
                    _full[slot] = Math.Max(_full[slot], wizard.health.CurrentHealthValue);
                    wizard.health.CurrentHealthValue = _full[slot];
                }
            // Their number stays: the host gives them back what the bots took, and the guests hear of both as of any blow.
            foreach (var enemy in _crowd)
                if (enemy != null && enemy.health.CurrentHealthValue > 0) enemy.health.CurrentHealthValue = (int)enemy.health.healthStat.ModifiedValue;
            if (_now == null) return;
            if (_crowd.Any(IsGone)) _missing++;
            _now.Lived += _crowd.Count(enemy => !IsGone(enemy));
            _now.Pictures++;
            _now.Sec += Time.unscaledDeltaTime;
            _works.Add(worked);
            _now.Made += made;
            _now.Collections += collections;
            if (1000f * Time.unscaledDeltaTime <= LongMs) return;
            _now.Long++;
            Plugin.Log.LogInfo($"[Crowd] long picture: {Counts[Array.IndexOf(_sums, _now)]} enemies, {1000f * Time.unscaledDeltaTime:F0} ms, collections {near}, main thread {worked:F0} ms");
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            ThreadClock.Measure();
            _line = Line();
            if (_line != null) _line.EnableStatistics = true; // off by itself: it counted nothing (2027-01-01_20-39-34)
            yield return Load(FightScene);
            yield return Until("wizards-free", 30f, () => GameController.playerScripts[0].fsm.currentStateName != "Paused");
            Vector3 centre = GameController.playerScripts[0].transform.position;
            foreach (int slot in Party())
                HostPlaces.Put(GameController.playerScripts[slot], centre + 1.5f * (Quaternion.Euler(0f, 0f, 90f * slot) * Vector3.right));
            for (int round = 0; round < MostLadders && _sums[0].Work.Count < Ladders; round++)
            {
                _missing = 0;
                for (int i = 0; i < Counts.Length; i++) yield return Part(round % 2 == 0 ? i : Counts.Length - 1 - i, centre);
                if (_missing > 0) _left++;
                else
                    for (int i = 0; i < Counts.Length; i++) _sums[i].Work.Add(_round[i]);
            }
            SendAway(0);
            yield return Until("all-gone", 20f, () => !LivingEnemies().Any());
            yield return Wait(SettleSec);
        }

        private IEnumerator Part(int which, Vector3 centre)
        {
            GC.Collect();
            yield return Wait(RestSec); // nobody comes in the frame that the collection made long
            SendAway(Counts[which]);
            for (int i = 0; i < Counts[which]; i++)
            {
                if (i < _crowd.Count && !IsGone(_crowd[i])) continue;
                int more = i - Counts[0]; // who comes later stands between the others
                float angle = 2f * Mathf.PI * (more < 0 ? i : 2 * more + 0.5f) / Counts[0];
                Vector2 at = centre + Distance * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                var enemy = Enemy.Spawn(Kinds[i % Kinds.Length], Ground.Near(at) ?? (Vector2)centre, Level.levelContainer, false, true, false, true, false);
                if (i < _crowd.Count) _crowd[i] = enemy;
                else _crowd.Add(enemy);
            }
            yield return Wait(ComeSec);
            ulong before = Sent();
            _works.Clear();
            _now = _sums[which];
            yield return Wait(PartSec);
            _now.Bytes += Sent() - before;
            _round[which] = CrowdRule.Median(_works);
            _now = null;
        }

        private static bool IsGone(Enemy enemy) => enemy == null || enemy.health.CurrentHealthValue <= 0;

        private void SendAway(int left)
        {
            while (_crowd.Count > left)
            {
                var enemy = _crowd[_crowd.Count - 1];
                _crowd.RemoveAt(_crowd.Count - 1);
                if (enemy != null) enemy.health.TakeDamage(new AttackInfo { damage = 9999 }, GameController.playerScripts[0]);
            }
        }

        private ulong Sent() => _line == null ? 0UL : (ulong)_line.Statistics.BytesSent;

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // measured on the host
            Sum a = _sums[0], b = _sums[2];
            if (_sums.Any(s => s.Pictures == 0 || s.Bytes <= 0 || s.Work.Count < Ladders || s.Work.Any(ms => ms <= 0)))
            {
                Test.Fail("measured", $"nothing was tested: {a.Pictures} and {b.Pictures} pictures, {a.Bytes} and {b.Bytes} bytes, {a.Work.Count} whole rounds, {_left} in which an enemy was missing");
                return;
            }
            if (_left > 0) Test.Note("left-out", $"{_left} rounds in which an enemy was missing");
            double Kbit(Sum s) => s.Bytes * 8 / 1000 / s.Sec / Guests;
            double frameA = 1000 * a.Sec / a.Pictures, frameB = 1000 * b.Sec / b.Pictures;
            for (int i = 0; i < Counts.Length; i++)
            {
                var s = _sums[i];
                Test.Note("measured", $"enemies={Counts[i]} lived={s.Lived / (double)s.Pictures:F2} picture={1000 * s.Sec / s.Pictures:F2}ms work={CrowdRule.Median(s.Work):F2}ms more={CrowdRule.More(a.Work, s.Work):F2}ms over-{LongMs}ms={s.Long} of {s.Pictures} collections={s.Collections} " +
                    $"garbage={s.Made / 1024 / s.Sec:F0}KB/s to-each-guest={Kbit(s):F0}kbit/s");
                double One(long bytes) => bytes * 8 / 1000.0 / s.Sec / Guests;
                Test.Note("sent", $"enemies={Counts[i]} kbit/s to each guest: " + string.Join(", ", s.Sent.Select((bytes, type) => new { bytes, type }).Where(one => one.bytes > 0)
                    .OrderByDescending(one => one.bytes).Take(12).Select(one => $"{(MsgType)one.type} {One(one.bytes):F1}").ToArray()) + $", the line itself {Kbit(s) - One(s.Sent.Sum()):F1}");
            }
            Check("frame-work", !CrowdRule.CostsTooMuch(a.Work, b.Work), $"{CrowdRule.Median(a.Work):F2} ms, with half as many again {CrowdRule.More(a.Work, b.Work):F2} ms more; each round " +
                string.Join(", ", a.Work.Select((ms, round) => $"{ms:F2}>{b.Work[round]:F2}").ToArray()));
            Check("frame-rate", frameB <= frameA * MostLonger, $"{frameA:F2} ms a picture, then {frameB:F2}");
            double longA = 60 * a.Long / a.Sec, longB = 60 * b.Long / b.Sec;
            Check("long-pictures", longB <= Math.Max(longA * MostLongMore, longA + 1), $"{longA:F1} a minute over {LongMs} ms, then {longB:F1}");
            Check("traffic", Kbit(b) <= MostTraffic * Kbit(a) && Kbit(b) <= MostKbit, $"{Kbit(a):F0} kbit/s to each guest, then {Kbit(b):F0}");
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
