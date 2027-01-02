using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    /// <summary>An enemy of the host's that goes to and fro between its states of walking, and a guest that shows what each message said.</summary>
    internal static class ToAndFroTests
    {
        private static readonly string[] Walks = { "Chase", "Surround", "GoBack" };

        private static List<string> Rows(IEnumerable<(long At, string State)> host, IEnumerable<(long At, string State)> guest)
        {
            var s = new Session();
            foreach (var (side, all) in new[] { (s.Host, host), (s.Guest, guest) })
            {
                side.AddRange(all.Select(x => new Ev { T = Session.T0 + x.At, Kind = "est", Key = "900", F = new[] { x.State } }));
                side.ByTime();
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Kind == "est").Select(m => m.Text).ToList();
        }

        private static List<(long At, string State)> States(string all) =>
            all.Split(' ').Select(x => x.Split(':')).Select(x => (long.Parse(x[0]), x[1] switch { "C" => "Chase", "S" => "Surround", "G" => "GoBack", var other => other })).ToList();

        // versus-match-chaos 2027-01-02_06-55-02, enemies 16411 and 16403, the host and client2 as recorded.
        private const string FirstHost = "53531:S 53545:Attack 54312:C 54378:S 54420:C 54511:S 54523:C 54565:S 54576:C 54598:S 54618:C 54642:S 54652:C 54662:S 54676:C 54781:S 54794:C 54813:S 54825:C 54845:S "
            + "54856:C 54894:S 54919:Attack 55700:C";
        private const string FirstGuest = "53612:Attack 54382:C 54481:C 54586:C 54633:C 54680:C 54733:C 54884:C 54927:C 54979:Attack 55760:C";
        private const string SecondHost = "55149:C 55467:S 55517:C 55537:S 55547:C 55577:S 55608:C 55642:S 55675:C 55696:S 55717:C 55748:S 55760:C 55840:S 55850:C 55860:S 55908:C 55921:S 55954:Attack 56700:C";
        private const string SecondGuest = "55216:C 55531:S 55607:C 55668:C 55707:S 55775:C 55826:C 55923:S 55987:S 56021:Attack 56760:C";

        [Test]
        private static void APartOfTheHostsTurnsIsWhatAGuestCanShow()
        {
            foreach (var (what, host, guest, clean) in new[]
            {
                ("the first, as recorded", FirstHost, FirstGuest, true), ("the second, as recorded", SecondHost, SecondGuest, true),
                ("a state that the host's never had", FirstHost, FirstGuest.Replace("54680:C", "54680:G"), false),
                ("the attack after it missing", SecondHost, SecondGuest.Replace(" 56021:Attack", ""), false),
                ("the attack after it late", FirstHost, FirstGuest.Replace("54979:Attack", "55600:Attack"), false),
                ("another attack among them", SecondHost, SecondGuest.Replace("55775:C", "55775:Lunge"), false),
            })
            {
                var found = Rows(States("50000:C " + host), States("50060:C " + guest));
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }

        // Entered(what the host's was in, when): a guest that takes the newest message in each of its pictures, and enters what it says if its number is new.
        private static List<(long At, string State, int Of)> Shown(Random random, List<(long At, string State)> host, int sendMs, int jitterMs)
        {
            const int PictureMs = 8, LostOneIn = 20;
            long until = host[^1].At + 400;
            var news = new List<(long Here, int Of)>();
            bool lost = false;
            for (long sent = host[0].At; sent < until; sent += sendMs)
            {
                lost = !lost && random.Next(LostOneIn) == 0;
                if (!lost) news.Add((sent + 20 + random.Next(jitterMs + 1), host.FindLastIndex(x => x.At <= sent)));
            }
            var shown = new List<(long, string, int)>();
            int last = -1;
            for (long at = host[0].At + random.Next(PictureMs); at < until + 200; at += random.Next(8) == 0 ? 3 * PictureMs : PictureMs)
            {
                int newest = news.Where(n => n.Here <= at).Select(n => n.Of).DefaultIfEmpty(-1).Max();
                if (newest > last) shown.Add((at, host[last = newest].State, newest));
            }
            return shown;
        }

        // What the host's enemy did: a chase, some turns of 8 to 110 ms, one that lasts, turns again, an attack, turns once more, a second attack, and a chase to the end.
        private static (List<(long At, string State)> All, int Long, int Attack, int Next) Span(Random random)
        {
            var all = new List<(long, string)> { (40000, "Hurt"), (40600, "Chase") };
            long at = 42000;
            string now = "Chase", other = Walks[1 + random.Next(2)];
            void Turn(int ms)
            {
                now = now == "Chase" ? other : "Chase";
                all.Add((at, now));
                at += ms;
            }
            void Turns(int least) { for (int left = least + random.Next(18); left > 0; left--) Turn(8 + random.Next(103)); }
            void Strike(int ms) { all.Add((at, "Attack")); at += ms; }
            Turns(3);
            Turn(650 + random.Next(300));
            int lasts = all.Count - 1;
            Turns(3);
            Strike(300);
            int attack = all.Count - 1;
            Turns(4);
            Strike(900);
            int next = all.Count - 1;
            all.Add((at, "Chase"));
            return (all, lasts, attack, next);
        }

        [Test]
        private static void ManySpansAndABrokenCopyOfEach()
        {
            // The mod sends 20 times a second (EnemyTrack.SendInterval); a line that sends more often is no harder.
            foreach (var (sendMs, jitterMs) in new[] { (50, 20), (17, 60) })
                {
                    int leftOut = 0;
                    for (int seed = 1; seed <= 60; seed++)
                    {
                        var random = new Random(seed);
                        var (host, lasts, attack, next) = Span(random);
                        var guest = Shown(random, host, sendMs, jitterMs);
                        string other = host.Exists(x => x.State == "GoBack") ? "Surround" : "GoBack";
                        List<string> Judge(IEnumerable<(long At, string State, int Of)> copy) => Rows(host, copy.Select(x => (x.At, x.State)));

                        var right = Judge(guest);
                        T.Check(right.Count == 0, $"{sendMs} ms, seed {seed}: {string.Join(" | ", right)}");

                        var amongThem = guest.FindAll(x => x.Of > 1 && x.Of < next && x.Of != attack && x.Of != lasts);
                        var odd = amongThem[random.Next(amongThem.Count)];
                        // Without it the copy is in another state only if it was in another one before: else nobody sees that one is missing.
                        bool seen = guest.FindLast(x => x.Of < lasts).State != host[lasts].State;
                        if (seen) leftOut++;
                        foreach (var (what, broken) in new (string, IEnumerable<(long, string, int)>)[]
                        {
                            ("a state that the host's never had", guest.Select(x => x == odd ? (x.At, other, x.Of) : x)),
                            ("the one that lasted left out", guest.Where(x => x.Of != lasts)),
                            ("the next state late", guest.Where(x => x.Of <= next).Select(x => x.Of == next ? (x.At + 700, x.State, x.Of) : x).Concat(guest.Where(x => x.Of > next))),
                            ("the next state missing", guest.Where(x => x.Of != next)),
                            ("an attack swallowed", guest.Where(x => x.Of != attack)),
                        })
                            T.Check(Judge(broken).Count > 0 || what.Contains("lasted") && !seen, $"{sendMs} ms, seed {seed}: {what}: not told");
                    }
                    T.Check(leftOut >= 30, $"{sendMs} ms: only {leftOut} spans in which the one that lasted could be missed");
                }
        }

        [Test]
        private static void WhatIsNoToAndFroStaysAsItWas()
        {
            foreach (var (what, host, guest, clean) in new[]
            {
                ("the guest's own to and fro", "50000:C 52000:Attack", "50060:C 50500:S 50520:C 50540:S 50560:C 50580:S 50600:C 52060:Attack", false),
                ("more turns than the host's", "50000:C 50500:S 50530:C 52000:Attack", "50060:C 50540:S 50560:C 50580:S 50600:C 50620:S 50640:C 50660:S 50680:C 52060:Attack", false),
                ("still struck all the while", "49000:C 50000:Hurt 50500:C 50540:S 50580:C 50620:S 50660:C 50700:S 50740:C 50780:S 50820:C 50860:S 50900:C 50940:S 50980:C 51020:S 51060:C 51100:S 51140:Attack",
                    "49060:C 50060:Hurt 51200:Attack", false),
                ("an attack in turn", "50000:C 50500:Attack 50530:C 50560:Attack 50590:C 50620:Attack 50650:C 52000:Idle", "50060:C 50700:C 52060:Idle", false),
            })
            {
                var found = Rows(States(host), States(guest));
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            }
        }
    }
}
