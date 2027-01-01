namespace WolMultiplayer.Network
{
    // How long something waits for another screen's word. No Unity types.
    internal static class AwaitWord
    {
        /// <summary>
        /// The one patience, on top of the round trip. The own wizard casts that round trip ahead of the host's word. If the player's game stuttered at the press, it is ahead by
        /// that stutter too: 0.16 s were seen (helpers-1 2026-12-29_19-34-44). And the word is read and shown some frames after it was made. 0.15 s was too short for that.
        /// It is seen only when the word is late. Every other time that something waits is in coverage/patience.tsv with its reason (PatchCheck/Patient.cs).
        /// </summary>
        internal const float WaitSec = 0.25f;

        /// <param name="rttMs">Below 0: not known yet.</param>
        internal static float Patience(int rttMs) => WaitSec + System.Math.Max(0, rttMs) / 1000f;

        internal const float LongestSilenceSec = 5f; // a host that hangs is given up after a minute, and nothing is to hang in the air for that long

        /// <summary>
        /// By how much longer something waits because the host's game stands still, or stood still a moment ago. No word comes then about anything, so that none is here does not say that the
        /// host's missed. What was under way comes later on the host by as long as it stood still. No wait is changed by it that the host's silence does not touch.
        /// </summary>
        /// <param name="waitedSec">So long it has waited.</param>
        /// <param name="quietMs">So long nothing has come from the host's game, gapMs: how long its last silence was, sinceGapMs: how long ago that ended (NetManager.HostQuietMs).</param>
        internal static float Longer(float waitedSec, int quietMs, int gapMs, int sinceGapMs)
        {
            if (quietMs >= FriendTouch.QuietMs) return LongestSilenceSec;
            // Also what began up to that long after the silence: its cast was under way on the host.
            return gapMs >= FriendTouch.SilentMs && sinceGapMs - 1000f * waitedSec < gapMs ? System.Math.Min(LongestSilenceSec, gapMs / 1000f) : 0f;
        }

        /// <summary>A wait that was to last until then is over, also with what a silent host adds.</summary>
        internal static bool IsPast(float until, float now, float patience, System.Func<float, float> longer) => now >= until && now >= until + longer(now - until + patience);

        /// <summary>So long it has waited, without the time in which the host's game could say nothing.</summary>
        internal static float Waited(float sec, System.Func<float, float> longer) => System.Math.Max(0f, sec - longer(sec));

        /// <summary>Whether it still waits. Once the time is over it stays over: a wait does not begin anew.</summary>
        /// <param name="until">Until when; 0 = it begins to wait now.</param>
        internal static bool IsAwaited(ref float until, float now, float patience)
        {
            if (until == 0f) until = now + patience;
            return now < until;
        }

        /// <summary>
        /// The same for what asks in the game's own frame, which runs before the mod reads that frame's news. After a frame of 0.25 s the patience was over with the word lying there unread: a
        /// Blazing Blitz ended, and one look later the word named another target (arcana-meets-1+steps 2026-12-30_18-44-40, 80.4 s). So the wait lasts until the news has been read
        /// once after it. One frame longer, and only after a long one.
        /// </summary>
        /// <param name="readAt">When this game last read its news.</param>
        /// <param name="longer">HostsWord.Longer: by how much longer it waits after so many seconds, as the host's game stands still.</param>
        internal static bool IsAwaited(ref float until, float now, float patience, float readAt, System.Func<float, float>? longer = null)
        {
            bool waits = IsAwaited(ref until, now, patience);
            return waits || readAt < until && now - readAt > UnreadNews.StoodSec || longer != null && now < until + longer(now - until + patience);
        }
    }
}
