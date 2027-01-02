namespace WolMultiplayer.Network
{
    /// <summary>Guest: what ended a shot on the host that the host's word ends here. The game shows and sounds each in its own way.</summary>
    internal enum EndedBy
    {
        Touch,   // it met somebody, something or a stronger shot: Projectile.HandleCollision, with the sound of its blow
        Wall,    // the same with a spark: Projectile.HandleWallCollision
        Blade,   // a blade or a shield took it away: Projectile.ForceProjectileToReturn. Nothing of its own sounds but its ordinary end
        Nothing  // its time was up, or the host never had it
    }

    // A boulder that a Dragon Breath had taken away on the host sounded its blow on all guests (clear-view-4p 2027-01-01_19-47-57, 59.1 s): every end by the host's word was shown as a touch.
    // So whoever ends a shot has to say by what (PropSync.EndShot). No Unity types: the unit tests link this file.
    internal static class ShotEnding
    {
        /// <summary>The sound of its blow, and an arrow that breaks as one that struck. One that struck nothing falls on in pieces.</summary>
        internal static bool HasStruck(EndedBy by) => by == EndedBy.Touch || by == EndedBy.Wall;
        internal static bool Sparks(EndedBy by) => by == EndedBy.Wall;
        /// <summary>As the game marks it. A drill goes on in whom it has met unless it is marked so (EarthDrillProjectile.ResetProjectile).</summary>
        internal static bool IsForced(EndedBy by) => by == EndedBy.Blade;
        internal static EndedBy Of(ShotMetKind kind) => kind == ShotMetKind.Negated ? EndedBy.Blade : EndedBy.Touch;
    }
}
