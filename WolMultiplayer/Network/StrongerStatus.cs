namespace WolMultiplayer.Network
{
    // A wizard that is slowed, burns, or is shocked, poisoned or rooted already: a weaker one of that kind does nothing at all, a stronger or equal one begins anew (DoTManager.AddDot).
    // Each screen asked its own copy. The stronger one ends a little sooner on one of them, and of a weaker one that came in between only one had anything: the own wizard was
    // slower than the host's, or faster, for as long as that lasts, 2.5 s at most, and was pulled back. So the host's blow says what it did there.
    internal static class StrongerStatus
    {
        internal enum Way { AsUsual, Nothing, InItsPlace }

        /// <summary>Guest: what the status of a blow does here. without: the kinds that did nothing on the host. runs: the level that runs here, below 0 = none.
        /// isNewest: no later blow was shown yet; the stronger one can be a later one's.</summary>
        internal static Way Of(HitOutcome kind, HitOutcome without, int runs, int comes, bool isNewest) =>
            kind == HitOutcome.None ? Way.AsUsual
            : (without & kind) != 0 ? Way.Nothing
            : runs > comes && isNewest ? Way.InItsPlace : Way.AsUsual;

        internal static HitOutcome OutcomeOf(StatusKind? kind) =>
            kind == StatusKind.Burn ? HitOutcome.Burn : kind == StatusKind.Slow ? HitOutcome.Slow : kind == StatusKind.Shock ? HitOutcome.Shock
            : kind == StatusKind.Poison ? HitOutcome.Poison : kind == StatusKind.Chaos ? HitOutcome.Chaos : kind == StatusKind.Root ? HitOutcome.Root : HitOutcome.None;
    }
}
