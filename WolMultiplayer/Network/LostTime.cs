using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The game counts at most a third of a second of a frame, however long it took. A game that stood still for 1.55 s in one frame was 1.2 s behind the others from there
    /// on with every clock that each screen counts itself: cooldowns, buffs, waits of relics, statuses (moments-1 2026-12-28_13-24-09, 311.6 s). See LostTimeSync.
    /// </summary>
    internal static class LostTime
    {
        internal const float LeastSec = 0.1f, MostSec = 60f; // for longer nobody waits (Standstill)

        /// <summary>The time of the game that a frame did not count, 0 = none to speak of.</summary>
        internal static float Of(float realSec, float scale, float countedSec)
        {
            float lost = realSec * scale - countedSec; // in slow motion less, in a pause none
            return lost >= LeastSec ? Math.Min(lost, MostSec) : 0f;
        }

        /// <summary>
        /// How far a clock is set on after a long frame, below 0: back. In the frame that lasted so long things go on after the standstill: the words of the others that waited are read,
        /// and what they tell of begins then. The engine counts of the frame what it counts, also for a clock that began at its end. realSec: since it began, or since the word of it
        /// came. countedSec: what the game has counted of that. A clock that ran before is set on by all that was lost: on a guest. The host's own count, so there lostSec is 0 and
        /// only one that began late in the frame is set back. Then every screen gives the whole time to what begins, and nobody has to know of the others' frames.
        /// movedSec: so far it has been set on already, for the long frame before this one.
        /// (moments-2 2026-12-29_20-35-16, 266.8 s: a slowing of 2.25 s was over after 0.75 s; stood-clocks 23-02-55: one was over on the host 0.34 s too early.)
        /// </summary>
        internal static float Since(float lostSec, float realSec, float countedSec, float movedSec = 0f) => Math.Min(lostSec, realSec - countedSec - movedSec);

        /// <summary>
        /// Host: how much earlier the cooldown of a guest's arcana is over. It begins as the cast ends, and an end that falls into a long frame is seen only after it, up to all that was
        /// counted of the frame too late. The guest's own went on, was ready again, and the host refused the cast: tap-edge-versus 2026-12-29_23-43-02, 156.6 s, a frame of 195 ms.
        /// When in the frame the cast should have ended nobody knows, so the host gives way by all of it. A press waits for a tenth of a second
        /// (PressQueue), and most of that goes to ordinary pictures and the way (cooldown-edge: 80 to 91 ms). So from three pictures on a frame counts.
        /// </summary>
        internal static float SoonerFor(float frameSec) => frameSec >= SlowPicture ? frameSec : 0f;

        private const float SlowPicture = 0.05f;

        /// <summary>
        /// The host's game lost this much, and a clock here has run for ranSec. The host's goes on for so much longer. One that began here while the host's game stood still
        /// begins there only after it.
        /// </summary>
        internal static float Longer(float ranSec, float lostSec) => Math.Max(0f, Math.Min(ranSec, lostSec));

        /// <summary>
        /// Two clocks of one thing, the second of which begins as the first is over: the posts of the lightning boss's box go out, and after a pause the box strikes. A standstill can be longer
        /// than what was left of the first. The rest of it is the second one's, which begins only in the next frame and would have run since then.
        /// </summary>
        /// <param name="overAt">When the first should have been over, in the time of the game's clocks.</param>
        internal static float OfTheNext(float overAt, float begunAt, float lasts) => Math.Max(0f, Math.Min(begunAt - overAt, lasts));

        /// <summary>How long such a thing has been there: while the second clock runs, the first one's whole time belongs to it.</summary>
        internal static float RanInAll(float ranSec, float firstSec, bool firstIsOver) => firstIsOver ? firstSec + ranSec : ranSec;

        /// <summary>
        /// How far a cooldown is set on here, below 0: back. Many begin only in the middle or at the end of their cast, so one that has not begun yet is late by as much, and of one that
        /// began while the host's game stood still the cast had perhaps begun before. castAgo: when that cast began (s), null = not known. ran: how long the cooldown has run,
        /// null = it has not begun. held: it begins as its player lets go, which no game's clock says.
        /// (moments-3 2026-12-29_04-24-58: a guest's game stood still in the middle of a Sonic Boom, and showed 1.23 s too much.)
        /// </summary>
        internal static float OfACooldown(bool hosts, float lostSec, float? castAgo, float? ran, bool held)
        {
            if (held && ran == null) return 0f;
            if (!hosts) return lostSec;
            return -Longer(Math.Max(ran ?? 0f, held ? 0f : castAgo ?? 0f), lostSec);
        }

        private const int FewInputs = 3, LongFrameMs = 430; // the engine counts 333 of a frame, and less than LeastSec more is not worth a word

        /// <summary>Host: so long nothing came from a guest's game, and it sent only so many inputs meanwhile. A line that lost some shows in their numbers.</summary>
        internal static bool GuestsGameStood(int silentMs, int inputs) => silentMs >= LongFrameMs && inputs <= FewInputs;

        internal enum Told { NotMet, Counts, OnceItBegins }

        /// <summary>
        /// Guest: the host says how long an arcana has to rest yet. sameCast: after the cast that this screen saw last, too. If not, that cast is perhaps one that the host has not met
        /// yet. toCome: the game has yet to begin the cooldown here, as the cast goes on (stood-clocks 2026-12-29_05-13-11: a Sonic Boom that waits for its button) or what it
        /// made is still out (LateCooldowns). Begun now, it would be begun a second time then, and whole.
        /// </summary>
        internal static Told WhatTheHostSays(bool sameCast, bool toCome, bool ready, float restsHere, float told)
        {
            if (toCome && ready) return sameCast ? Told.OnceItBegins : Told.NotMet;
            return sameCast || ready || restsHere < told ? Told.Counts : Told.NotMet;
        }

        /// <summary>
        /// Guest: what is to be taken off a clock that the game has begun, null = it has not begun it yet. said: the clock that the host's word began, which is not the game's, 0 = none.
        /// endsIn: by the host's word, null = it said nothing and owed is taken off.
        /// </summary>
        internal static float? TakesOff(bool runs, int clock, int said, float left, float? endsIn, float owed) =>
            !runs || clock == said ? (float?)null : endsIn != null ? left - Math.Max(0f, endsIn.Value) : owed;

        /// <summary>
        /// A status that ticks: how many ticks this game missed, at most those that are left, and what is left until the next. They do not come all at once afterwards.
        /// </summary>
        internal static int MissedTicks(float lostSec, float everySec, int left, ref float nextSec)
        {
            int missed = 0;
            nextSec -= lostSec;
            while (nextSec < 0f && missed < left && everySec > 0f)
            {
                nextSec += everySec;
                missed++;
            }
            nextSec = Math.Max(nextSec, 0f);
            return missed;
        }
    }

    /// <summary>
    /// What began since the frame before. The mod looks once in each frame, after the game's own work in it (Plugin.LateUpdate). So what the game begins in a frame has been looked at
    /// already as that frame turns out to be the long one: only the next look sees it. The words of the others are read after the look. (stood-clocks 2026-12-30_06-19-09: a status
    /// that began on the host as its standstill ended was forgotten in the same frame, and over 0.34 s too early.)
    /// </summary>
    internal sealed class NewOnes<T> where T : class
    {
        private HashSet<T> _sinceTheLook = new HashSet<T>(), _before = new HashSet<T>();

        internal int Count => _sinceTheLook.Count + _before.Count;

        internal void Add(T one) => _sinceTheLook.Add(one);

        /// <summary>A part of the frame that has just ended is perhaps not its own.</summary>
        internal bool Has(T one) => _sinceTheLook.Contains(one) || _before.Contains(one);

        internal bool CameSinceTheLook(T one) => _sinceTheLook.Contains(one);

        /// <summary>This frame's look is over.</summary>
        internal void Looked()
        {
            var old = _before;
            old.Clear();
            _before = _sinceTheLook;
            _sinceTheLook = old;
        }

        internal void Clear()
        {
            _sinceTheLook.Clear();
            _before.Clear();
        }
    }

    /// <summary>
    /// While a level loads every game stands still again and again, each for as long as its computer needs. The clocks need only agree when everybody goes in: the host
    /// says with its Go how much its own missed, and a guest makes up for the difference, never for its own first. A buff would end over there that goes on for the host.
    /// </summary>
    internal sealed class LoadClocks
    {
        private float _host;
        private int _told, _settled, _load; // numbers of loads; 0 = none, or one that nobody announced
        private bool _through;

        /// <summary>What this game has not counted of the load so far.</summary>
        internal float Own { get; private set; }

        internal void Begin()
        {
            Own = 0f;
            _through = false;
        }

        internal void Add(float lost) => Own = Math.Min(Own + lost, LostTime.MostSec);

        /// <summary>Guest: the host goes in. Said more than once, and perhaps before this level stands here.</summary>
        internal void HostGoesIn(int load, float lost)
        {
            if (load <= _told) return;
            _told = load;
            _host = lost;
        }

        /// <summary>Guest: this screen goes in, too.</summary>
        internal void GoesIn(int load)
        {
            _load = load;
            _through = true;
        }

        /// <summary>Guest: so far this screen's clocks are behind the host's, below 0 ahead of them. Once for each load; 0 as long as one of the two is not in.</summary>
        internal float Behind()
        {
            if (!_through || _load <= _settled || _load != _told) return 0f;
            _settled = _load;
            return Own - _host;
        }
    }
}
