using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // Which small fires of fire orbs and Fire Arcs have been there, by the number of the shot, whom it struck and the how manieth time (an orb strikes on its way out and on its way back).
    // Not by time: a volley makes several within a second, and one that only this screen's struck was taken for the next one of the host's, whose fire was missing then.
    // The numbers of what enemies make come round, so a shot is known only for as long as it can fly (RecentWords, in the game's time). Uses no Unity type.
    internal sealed class BurstBook
    {
        private sealed class AtOne
        {
            public int Whom, Struck, Shown;
        }

        private readonly RecentWords<List<AtOne>> _shots = new RecentWords<List<AtOne>>();

        internal int Count => _shots.Count;

        private AtOne Of(int shot, int whom, float now)
        {
            if (!_shots.TryGet(shot, now, out var struck)) struck = new List<AtOne>(1);
            _shots.Say(shot, struck, now);
            var one = struck.Find(at => at.Whom == whom);
            if (one == null) struck.Add(one = new AtOne { Whom = whom });
            return one;
        }

        /// <summary>Host: this shot strikes this one. The how manieth time that is.</summary>
        internal int Strikes(int shot, int whom, float now) => ++Of(shot, whom, now).Struck;

        /// <summary>Guest: its own strikes. False: the host's word has shown that fire already.</summary>
        /// <param name="alsoBy">Another name of this one, which outlives its object.</param>
        internal bool ShowsOwn(int shot, int whom, float now, int? alsoBy = null)
        {
            var one = Of(shot, whom, now);
            if (++one.Struck <= one.Shown) return false;
            one.Shown = one.Struck;
            if (alsoBy is int number) ShownByWord(shot, number, one.Shown, now);
            return true;
        }

        /// <summary>Guest: whether the host's nth fire of this shot at this one has been there.</summary>
        internal bool WasShown(int shot, int whom, int nth, float now) => Of(shot, whom, now).Shown >= nth;

        internal void ShownByWord(int shot, int whom, int nth, float now)
        {
            var one = Of(shot, whom, now);
            if (nth > one.Shown) one.Shown = nth;
        }

        internal void Clear() => _shots.Clear();
    }
}
