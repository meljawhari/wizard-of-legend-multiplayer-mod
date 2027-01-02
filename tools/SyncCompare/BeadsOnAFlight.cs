using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // A thing in flight that begins its sound anew as soon as the last one is over (LoopSounds.cs has the table) leaves the places of its sounds like beads on a string. Where they lie
    // is each screen's own: a guest's can lie midway between two of the host's although it flies just there. See "trails" and "beads" in README.md.
    internal sealed partial class Comparer
    {
        // After the host's last one there is no other to draw a line to (AlongItsWay). The guest's may lie on along the host's last way, as far as that flew in the time between: the boomerang of
        // enemies-flame 2027-01-01_13-44-48 0.72 units further after 49 ms. Of 16 such of 1 January none lay further than that, and 0.26 units beside the way at most.
        // Only within the time of one sound more: after that the host's would have sounded again.
        private static bool PastTheHostsLastOne(List<Rec> host, Rec g)
        {
            const double Beside = 0.5, Further = 0.3; // Further: a picture at 16 units a second
            int last = host.FindLastIndex(r => r.T <= g.T);
            if (last < 1 || last + 1 < host.Count && host[last + 1].T - host[last].T <= OneMomentMs) return false;
            Rec a = host[last - 1], b = host[last];
            long beat = b.T - a.T, since = g.T - b.T;
            double x = b.Num(1) - a.Num(1), y = b.Num(2) - a.Num(2), length = Math.Sqrt(x * x + y * y), toX = g.Num(1) - b.Num(1), toY = g.Num(2) - b.Num(2);
            if (beat <= 0 || beat > OneMomentMs || since > beat || length < 0.01) return false;
            double along = (toX * x + toY * y) / length;
            return along >= 0 && along <= length * since / beat + Further && Math.Abs(toX * y - toY * x) / length <= Beside;
        }

        // A warning, so that the next sound of this kind is seen before a red row comes of it. Half a step is the limit if the host's own lie twice the limit apart, and a copy is up to 0.74 units
        // beside the way (22 recordings of 1 January), which makes it 1.75 times. Only from a flight while no other of its kind was under way.
        private void BeadsTooFarApart(Rule rule)
        {
            const double Times = 1.75, OnTheWay = 1.5;
            if (rule.Distance <= 0) return;
            foreach (string both in rule.Beads)
            {
                string sound = both[..both.IndexOf('/')], shot = both[(both.IndexOf('/') + 1)..];
                if (rule.Trails.Contains(sound) || rule.AnyPlace.Contains(sound)) continue;
                var beads = _host.InOrder("snd").FindAll(r => r.F[0] == sound && r.F[3] == "1" && r.F[4] != "1");
                if (beads.Count < 2) continue;
                var flights = _host.InOrder("prj").Where(p => p.F[1] == shot).Select(p => (From: p, To: _host.InOrder("went", "p" + p.Key).Find(w => w.T >= p.T))).Where(f => f.To != null).ToList();
                bool In((Rec From, Rec? To) f, Rec r) => r.T >= f.From.T && r.T <= f.To!.T;
                bool onlyIts = beads.All(b => flights.Exists(f => In(f, b))); // else another thing sounds so too, and only those on the straight way are the shot's
                (Rec A, Rec B, double Step) worst = (beads[0], beads[0], 0);
                int times = 0;
                foreach (var f in flights.Where(f => flights.Count(o => o.From.T <= f.To!.T && o.To!.T >= f.From.T) == 1))
                {
                    double whole = Far(f.From.Num(2), f.From.Num(3), f.To!.Num(0), f.To.Num(1));
                    var its = beads.FindAll(b => In(f, b) && (onlyIts || Far(f.From.Num(2), f.From.Num(3), b.Num(1), b.Num(2)) + Far(b.Num(1), b.Num(2), f.To.Num(0), f.To.Num(1)) <= whole + OnTheWay));
                    for (int i = 1; i < its.Count; i++)
                    {
                        double step = Far(its[i - 1].Num(1), its[i - 1].Num(2), its[i].Num(1), its[i].Num(2));
                        if (step <= rule.Distance * Times) continue;
                        times++;
                        if (step > worst.Step) worst = (its[i - 1], its[i], step);
                    }
                }
                if (times > 0)
                    Warn(worst.A.T, string.Format(CultureInfo.InvariantCulture, "sound {0}: the host's own lie up to {1:0.0} units apart in the flight of one {2} ({3} ms, {4} time(s)), so a guest's in the right place can be more than {5:0.0#} from each",
                        sound, worst.Step, shot, worst.B.T - worst.A.T, times, rule.Distance));
            }

            static double Far(double x, double y, double toX, double toY) => Math.Sqrt((toX - x) * (toX - x) + (toY - y) * (toY - y));
        }
    }
}
