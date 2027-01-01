using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    /// <summary>
    /// Which stretch of time a host and a guest recording have in common, and where in it the two may
    /// differ because one copy was still loading. Built from the scene records.
    /// </summary>
    internal sealed class Timeline
    {
        internal long Start, End;
        internal readonly List<(long T, string Text)> SceneMismatches = new List<(long, string)>();
        /// <summary>The comparison begins at the moment asked for, and what holds then must already be right.</summary>
        internal readonly bool JudgesStateAtStart;

        private readonly List<(long From, long To)> _loading = new List<(long, long)>();
        private readonly List<(long Host, long Guest)> _floors = new List<(long, long)>();  // when each entered it
        private readonly Copy _host, _guest;
        private readonly int _sceneMs, _aroundMs, _settleMs;

        /// <param name="to">nothing after this moment is judged: the guest's line was cut then, and its screen went on by itself until it noticed</param>
        internal Timeline(Recording host, Recording guest, Rule rule, long? from, long? to = null)
        {
            _sceneMs = rule.WithinMs;
            _aroundMs = rule.IgnoreAroundMs;
            _settleMs = rule.SettleMs;
            _host = new Copy(host);
            _guest = new Copy(guest);
            Start = Math.Max(host.First, guest.First);
            End = Math.Min(host.Last, guest.Last);
            if (to < End) End = Math.Max(Start, to.Value);
            FindTheirMeeting(host, guest);

            if (from >= End)
                throw new BadInputException($"{guest.Name}: the recordings have nothing in common from {from} on (host ends at {host.Last}, guest at {guest.Last})");
            long together = Start, end = End;
            bool same = FollowScenes(host, guest, together);
            SceneMismatches.RemoveAll(m => m.T > to);
            if (from == null || from <= Start) return;

            if (!same && SceneMismatches.Count > 0 && SceneMismatches[^1].T < from)
            {
                // They parted before the moment asked for. What counts is whether they are together from then on.
                SceneMismatches.Clear();
                _loading.Clear();
                _floors.Clear();
                Start = from.Value;
                End = end;
                FollowScenes(host, guest, together);
            }
            SceneMismatches.RemoveAll(m => m.T < from || m.T > to);
            Start = Math.Max(Start, from.Value);
            JudgesStateAtStart = Start == from;
        }

        // Walks through the scenes of both from Start on. False when they part; the last mismatch says where.
        private bool FollowScenes(Recording host, Recording guest, long together)
        {
            var hs = host.Of("scene").ToList();
            var gs = guest.Of("scene").ToList();
            int h = hs.FindLastIndex(r => r.T <= Start);
            int g = gs.FindLastIndex(r => r.T <= Start);
            // A recording that begins in the middle of a scene does not know its name.
            bool unknown = h < 0 || g < 0;
            bool joined = !unknown && hs[h].F[0] == gs[g].F[0];
            if (!joined && FindJoin(hs, gs, h, g, out int hostScene, out int guestScene))
            {
                if (!(unknown && hostScene > h)) Start = Math.Max(Start, gs[guestScene].T);
                h = hostScene;
                g = guestScene;
                Pair(hs[h], gs[g]);
            }
            else if (!joined && !unknown)
            {
                bool never = End - Math.Max(hs[h].T, together) > _sceneMs;
                if (never)
                    SceneMismatches.Add((Start, $"host is in {hs[h].F[0]}, guest is in {gs[g].F[0]} and never arrived there"));
                End = Start;
                return !never;
            }

            else if (joined && LoadsAgainToJoin(hs, gs, h, g, guest.First))
            {
                g++;
                Start = Math.Max(Start, gs[g].T);
                Pair(hs[h], gs[g]);
            }

            // After dialing again the recording can begin behind the loading screen of the scene it names.
            else if (joined && g == 0 && _guest.Loads(gs[g].T)) Pair(hs[h], gs[g]);
            else if (joined) _floors.Add((hs[h].T, gs[g].T));

            for (h++, g++; h < hs.Count || g < gs.Count; h++, g++)
            {
                if (h < hs.Count && g < gs.Count)
                {
                    string want = hs[h].F[0], got = gs[g].F[0];
                    long first = Math.Min(hs[h].T, gs[g].T), lag = gs[g].T - hs[h].T;
                    if (want != got)
                    {
                        SceneMismatches.Add((first, $"host loaded {want}, guest loaded {got}"));
                        End = Math.Min(End, first);
                        return false;
                    }
                    if (Math.Abs(lag) > _sceneMs)
                        SceneMismatches.Add((first, $"{want} was loaded {Words.Lag(lag)} than on the host (limit {Words.Sec(_sceneMs)})"));
                    Pair(hs[h], gs[g]);
                    continue;
                }
                // Only one side got there. Near the end of the recording the other may just still be loading.
                var only = h < hs.Count ? hs[h] : gs[g];
                bool missing = End - only.T > _sceneMs;
                if (missing)
                    SceneMismatches.Add((only.T, h < hs.Count
                        ? $"host loaded {only.F[0]}, guest never did"
                        : $"guest loaded {only.F[0]}, host never did"));
                End = Math.Min(End, only.T - _aroundMs);
                return !missing;
            }
            return true;
        }

        // A guest may dial from the scene the host is in, for example after it lost the connection there.
        // Joining loads that scene once more, on the guest only.
        private bool LoadsAgainToJoin(List<Rec> hs, List<Rec> gs, int h, int g, long sessionStart)
        {
            if (g != 0 || gs.Count < 2 || gs[1].F[0] != gs[0].F[0] || gs[1].T - sessionStart > _sceneMs) return false;
            bool hostToo = h + 1 < hs.Count && hs[h + 1].F[0] == gs[1].F[0] && Math.Abs(hs[h + 1].T - gs[1].T) <= _sceneMs;
            return !hostToo;
        }

        private void Pair(Rec host, Rec guest)
        {
            _floors.Add((host.T, guest.T));
            // A guest is told of the host's enemies, so they can be late on it only.
            bool withEnemies = _host.BuiltWithEnemies(host.T) || _guest.BuiltWithEnemies(guest.T);
            _loading.Add((Math.Min(host.T, guest.T) - _aroundMs,
                          Math.Max(_host.Ready(host.T, withEnemies), _guest.Ready(guest.T, withEnemies)) + _settleMs));
        }

        /// <summary>Which of the scenes that both went through this copy was in at t. Enemy ids start again in each.</summary>
        internal int Floor(bool onHost, long t) =>
            Math.Max(0, _floors.FindLastIndex(f => (onHost ? f.Host : f.Guest) <= t));

        /// <summary>False when the copy was taken to the next scene before it had built this one.</summary>
        internal bool WasBuilt(bool onHost, int floor) =>
            floor >= _floors.Count || (onHost ? _host.Played(_floors[floor].Host) : _guest.Played(_floors[floor].Guest));

        private sealed class Copy
        {
            private readonly List<long> _scenes, _spawns, _frames;

            internal Copy(Recording r)
            {
                List<long> Times(IEnumerable<Rec> records) => records.Select(x => x.T).OrderBy(t => t).ToList();
                _scenes = Times(r.Of("scene"));
                _spawns = Times(r.Of("esp"));
                _frames = Times(r.Of("feel").Where(x => x.F[0] == "frameMs"));
            }

            private long Left(long scene) => _scenes.FirstOrDefault(t => t > scene, long.MaxValue);

            internal bool Loads(long scene) => Built(scene) - scene > 1000;

            private long Built(long scene) => _frames.FirstOrDefault(t => t > scene, scene);

            // Frame times are not recorded behind the loading screen. At the end of the recording it may still load.
            internal bool Played(long scene)
            {
                long left = Left(scene);
                return left == long.MaxValue || _frames.Any(t => t > scene && t < left);
            }

            // False when the first enemies came well after the loading screen was gone: a fight that began in play is judged from its first
            // moment. In 1542 loads of 747 host recordings of 2026-12-27 a floor's own enemies are there before the screen is gone or at most 0.5 s later, those
            // of a fight more than 1.0 s later, nearly all 2 s and more. Older recordings have a frame from behind the loading screen, so they do not say when it was gone.
            internal bool BuiltWithEnemies(long scene)
            {
                const int AfterTheScreenMs = 1000;
                long first = _spawns.FirstOrDefault(t => t >= scene, long.MaxValue);
                return !Loads(scene) || first < Left(scene) && first - Built(scene) <= AfterTheScreenMs;
            }

            // A scene record is written before the floor is built. The floor is ready when the loading screen
            // is gone and its first group of enemies is there, if it is built with any.
            internal long Ready(long scene, bool withEnemies)
            {
                const int SameGroupMs = 500, LongestBuildMs = 40000;
                long left = Left(scene);
                if (!Played(scene)) return left;
                if (!withEnemies) return Built(scene);
                int i = _spawns.FindIndex(t => t >= scene);
                if (i < 0 || _spawns[i] - scene > LongestBuildMs || _spawns[i] >= left) return Built(scene);
                while (i + 1 < _spawns.Count && _spawns[i + 1] - _spawns[i] <= SameGroupMs) i++;
                return Math.Max(Built(scene), _spawns[i]);
            }
        }

        // The guest's first scene, beginning with the one it is in, that is the one the host is in, has just left or is about to enter.
        private bool FindJoin(List<Rec> hs, List<Rec> gs, int h, int g, out int hostScene, out int guestScene)
        {
            // First without what it had left before the host came there. Dialing again from the title screen while the host is in the hub, the guest's title screen
            // was taken for the one that the host came to 6.6 s later, and nothing was left to compare. Only if the guest's recording began after the
            // host's, by 9 ms, so in two runs of five (menus-hub 2026-12-29_15-10-51 and 2026-12-27_17-02-52).
            return Joins(hs, gs, h, g, true, out hostScene, out guestScene) || Joins(hs, gs, h, g, false, out hostScene, out guestScene);
        }

        private bool Joins(List<Rec> hs, List<Rec> gs, int h, int g, bool waited, out int hostScene, out int guestScene)
        {
            for (guestScene = Math.Max(g, 0); guestScene < gs.Count; guestScene++)
            {
                var arrived = gs[guestScene];
                int now = hs.FindLastIndex(r => r.T <= arrived.T);
                // The guest can be there before the host's recording begins: the host records only once its patches are in, the last of them behind its loading
                // screen. Its first line then names no scene ("-"), and the one that it came to next was not looked at (swing-turn 2027-01-01_02-52-53: 0.0 s compared).
                if (now < 0 && hs.Count > 0 && hs[0].F[0] == "-") now = 0;
                foreach (int k in new[] { now, now - 1, now + 1 })
                {
                    if (k < Math.Max(h, 0) || k >= hs.Count || hs[k].F[0] != arrived.F[0]) continue;
                    long away = k > now ? hs[k].T - arrived.T : k < now ? arrived.T - hs[now].T : 0;
                    if (away > _sceneMs) continue;
                    if (waited && k > now && guestScene + 1 < gs.Count && gs[guestScene + 1].T <= hs[k].T) continue;
                    hostScene = k;
                    return true;
                }
            }
            hostScene = -1;
            return false;
        }

        /// <summary>
        /// Between which moments the other copy may show what this one showed at t. Wider than t +- tol when
        /// one of them was still loading at the time.
        /// </summary>
        internal (long Lo, long Hi) Reach(long t, long tol)
        {
            long lo = t - tol, hi = t + tol;
            foreach (var (a, b) in _loading)
                if (a <= t + tol && b >= t - tol) { lo = Math.Min(lo, a - tol); hi = Math.Max(hi, b + tol); }
            return (lo, hi);
        }

        internal bool Covers((long Lo, long Hi) reach) => reach.Lo >= Start && reach.Hi <= End;

        /// <summary>For things that pass: true when both copies were in the scene all the time around t.</summary>
        internal bool Steady(long t, long tol) =>
            t - tol >= Start && t + tol <= End && t + tol > _met && !_loading.Any(l => l.From <= t + tol && l.To >= t - tol);

        // Each begins in its own room, and until the guest is let into the host's there are two rooms of one name: the host's book was closed at 4.7 s, and the guest came at
        // 10.1 s (step-ways-versus 2026-12-31_11-02-30, shots-meet 23-15-26). What passes is judged from just before the guest's wizard stands on both screens, so
        // the portal it comes out of (0.1 s before) is. In a recording that has no such moment in the first room everything is judged as before.
        private long _met = long.MinValue;

        private void FindTheirMeeting(Recording host, Recording guest)
        {
            const string OwnRoom = "PlayerRoom";
            const int PortalMs = 500;
            if (guest.Slot == "") return;
            long met = long.MaxValue;
            foreach (var game in new[] { host, guest })
            {
                var first = game.Of("wiz").FirstOrDefault(w => w.Key == guest.Slot);
                if (first == null || game.Of("scene").LastOrDefault(s => s.T <= first.T)?.F[0] != OwnRoom) return;
                met = Math.Min(met, first.T);
            }
            _met = met - PortalMs;
        }
    }

    internal static class Words
    {
        internal static string Sec(long ms) =>
            (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";

        internal static string Lag(long guestMinusHost) =>
            Sec(Math.Abs(guestMinusHost)) + (guestMinusHost > 0 ? " later" : " earlier");
    }
}
