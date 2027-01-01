using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The grid of moments throws an ice lance at a wizard on the host alone, to hold it (kind "apart", key "lance"). The guests hear of the hold and have no lance.
    // So of each such lance the host's records are left out here, before anything is compared: the attack and the shot themselves, and at most one of each sound
    // and effect that a lance makes, along its way and in its time, unless the guest had the same. Any other thing that only the host shows is told as ever.
    internal sealed class TestLance
    {
        private const int ThrownMs = 40, TwinMs = 300, EndsMs = 500, StandsMs = 3000; // it flew for 264 ms when it met nobody (moments 2026-12-28_12-33-32, 366.8 s)
        private const double Beside = 1, Before = 1.5, Along = 6; // units from where it was thrown; it flies downwards
        private const string Attack = "FrostLancerIceLance", Shot = "IceLance";
        private static readonly string[] AtOnce = { "IceFormQuick", "IcicleFormEffect" };
        // ExplosionShort: another wizard's earth wave can burst on it.
        // Reflect: a wizard with the relic that throws shots back (moments-random 2026-12-29_00-15-02, 290.7 s). The guests see that shield break by the host's word.
        private const string Thrower = "ReflectEffect";
        private static readonly string[] Later = { "ImpactNegate", Thrower, "ImpactReflect", "IcicleBreakEffect", "IceExplode", "ExplosionShort" };
        private static readonly string[] Breaks = { "IcicleBreakEffect", "IceExplode" };

        internal readonly Recording Host;
        internal readonly int Thrown, LeftOut;

        internal TestLance(Recording host, Recording guest)
        {
            Host = host;
            var gone = new HashSet<Rec>();
            foreach (var said in host.InOrder("apart", "lance"))
            {
                var lance = host.Of("atk").Find(r => r.F[1] == Attack && r.F[0] == "-" && r.T >= said.T && r.T <= said.T + ThrownMs && !gone.Contains(r));
                if (lance == null) continue;
                Thrown++;
                gone.Add(lance);
                double x = lance.Num(2), y = lance.Num(3);
                long ends = EndsAfter(host, said.T, x, y);
                bool back = false; // it was thrown back, and breaks wherever that takes it
                void One(string kind, string name, int nameAt, long withinMs)
                {
                    var one = host.Of(kind).Find(r => r.F[nameAt] == name && r.T >= said.T && r.T <= said.T + withinMs && !gone.Contains(r)
                        && (back && Breaks.Contains(name) || Math.Abs(r.Num(nameAt + 1) - x) <= Beside && r.Num(nameAt + 2) - y is <= Before and >= -Along));
                    // A shot of a wizard that met the lance: the guest is told of its end, and sounds it too (344.6 s of that run).
                    if (one != null && !guest.Of(kind).Exists(g => g.F[nameAt] == name && Math.Abs(g.T - one.T) <= TwinMs && Math.Abs(g.Num(nameAt + 1) - one.Num(nameAt + 1)) <= Beside
                        && Math.Abs(g.Num(nameAt + 2) - one.Num(nameAt + 2)) <= Before)) back |= gone.Add(one) && name == Thrower;
                }
                One("prj", Shot, 1, ThrownMs);
                foreach (string name in AtOnce.Concat(Later))
                    foreach (string kind in new[] { "snd", "cos" })
                        One(kind, name, 0, AtOnce.Contains(name) ? ThrownMs : ends);
            }
            LeftOut = gone.Count;
            if (gone.Count == 0) return;
            Host = new Recording { Name = host.Name, Role = host.Role, Slot = host.Slot, Protocol = host.Protocol, First = host.First, Last = host.Last, Complete = host.Complete };
            foreach (var r in host.Records)
                if (!gone.Contains(r)) Host.Records.Add(new Rec { T = r.T, Index = Host.Records.Count, Kind = r.Kind, Key = r.Key, F = r.F });
        }

        // How long after the throw its last sound can come. The recorder says when a shot is gone, a few ms after that sound. One that carries somebody into a wall stands there for
        // 0.4 s more and broke after 583 and 562 ms (moments-random-versus 2026-12-29_21-38-30, 142.3 and 322.2 s). Without that record: as long as one flies.
        private static long EndsAfter(Recording host, long thrown, double x, double y)
        {
            var shot = host.Of("prj").Find(r => r.F[1] == Shot && r.F[0] == "-" && r.T >= thrown && r.T <= thrown + ThrownMs && Math.Abs(r.Num(2) - x) <= Beside && Math.Abs(r.Num(3) - y) <= Before);
            var gone = shot == null ? null : host.InOrder("went", "p" + shot.Key).FirstOrDefault(r => r.T >= shot.T && r.T <= shot.T + StandsMs);
            return Math.Max(EndsMs + SlowMs(host, thrown), gone == null ? 0 : gone.T - thrown);
        }

        // A signature began in the same moment: the game went slower for 0.9 s, and the lance with it (moments-2 2026-12-28_13-30-48, 168.6 s).
        private static int SlowMs(Recording host, long thrown)
        {
            var slow = host.Of("slow");
            int from = slow.FindIndex(r => r.F[0] == "1" && r.T >= thrown - ThrownMs && r.T <= thrown + EndsMs);
            int to = from < 0 ? -1 : slow.FindIndex(from, r => r.F[0] == "0");
            return to < 0 ? 0 : (int)(slow[to].T - slow[from].T);
        }

        public override string ToString() => $"Left out of the host's recording: {LeftOut} records of the {Thrown} lances that the test threw there alone";
    }
}
