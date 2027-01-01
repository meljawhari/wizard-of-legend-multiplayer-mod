#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.AutoTest
{
    // For the enemies-* scenarios. Uses no Unity type: unit tests.
    internal static class EnemyLivesRules
    {
        /// <summary>What is wrong with an enemy that was on the guest's screen, null = nothing.</summary>
        /// <param name="left">It is not on that screen any more.</param>
        /// <param name="hosts">Those that lived on the host.</param>
        /// <param name="hostLost">Those that the host announced after they had left: a guest has one until it hears that.</param>
        internal static string? OnlyHere(string kind, int id, bool left, ICollection<int> hosts, ICollection<int> hostLost)
        {
            if (hosts.Contains(id)) return null;
            if (!hostLost.Contains(id)) return $"{kind} {id} is only here";
            return left ? null : $"{kind} {id} is still here, gone on the host";
        }

        /// <summary>Why the last health of a wizard cannot be compared yet, null = it can. A guest reads the host's report up to
        /// half a second after it is written, and must not have shown the next loss of health by then.</summary>
        /// <param name="hunters">Enemies of the floor that have come and still fight. Between two blows of theirs there can be half a second, and the next takes
        /// health on every screen after the report (enemies-frost 2026-12-29_23-21-55: "P0 ends with 425, the host's with 455").</param>
        /// <param name="statuses">That run on this wizard: poison and fire go on taking health after the enemy's death.</param>
        /// <param name="sameSec">For how long the health has not changed.</param>
        /// <param name="steadySec">For how long it must not have.</param>
        internal static string? Restless(int hunters, int statuses, float sameSec, float steadySec) =>
            hunters > 0 ? $"{hunters} enemies of the floor still fight" : statuses > 0 ? $"{statuses} statuses run" : sameSec < steadySec ? "its health has just changed" : null;

        /// <summary>Whether a fight may end now that all has been seen. An attack is let run to its end; but one that begins again tells that the one before is
        /// over. A blob, a coffin and a mimic go from blow to blow, and were let run for all of 45 s each (enemies-creatures-1 2026-12-28_14-54-07).</summary>
        /// <param name="attacks">It is in one of its attacks.</param>
        /// <param name="stateSec">For how long; 0 in the frame in which it begins.</param>
        /// <param name="begunAgain">It was in this one before.</param>
        internal static bool MayEnd(bool attacks, float stateSec, bool begunAgain, float stuckSec) =>
            !attacks || stateSec >= stuckSec || (begunAgain && stateSec == 0f);

        /// <summary>Whether an enemy that is gone comes again to show the rest of its attacks. A thunder rogue followed its strike into a pit after a second
        /// (enemies-thunder 2026-12-28_16-21-25). One that somebody killed does not: nobody but the test may strike here, and the check says who it was.</summary>
        /// <param name="dead">It died; one that only vanished is a fault.</param>
        /// <param name="lives">With this one.</param>
        internal static bool ComesAgain(int missing, bool dead, bool fell, bool byAnother, int lives, int mostLives) =>
            missing > 0 && dead && (fell || !byAnother) && lives < mostLives;

        /// <summary>Whether the host may strike the enemy now. A state that has only just begun would end before a guest hears of it.</summary>
        /// <param name="takesHelpers">The blow kills it, and the death of a super enemy takes its helpers along: theirs count too. Of the up to 18 of a super
        /// summoner one was always in a new state, and it was never struck (enemies-super-2 2026-12-28_13-56-51), so only for a while.</param>
        internal static bool MayStrike(float itsStateSec, IEnumerable<float> othersStateSec, float shownSec, bool takesHelpers, float waitedSec, float mostSec)
        {
            if (itsStateSec < shownSec) return false;
            if (!takesHelpers || waitedSec >= mostSec) return true;
            foreach (float sec in othersStateSec)
                if (sec < shownSec) return false;
            return true;
        }
    }
}
#endif
