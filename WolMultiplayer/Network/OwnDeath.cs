namespace WolMultiplayer.Network
{
    // Guest: whether the death the own wizard is in has already been counted in the save. A guest who
    // comes back gets a new wizard, which falls once more if the host's still lies there.
    // No Unity types: the unit tests link this file.
    internal sealed class OwnDeath
    {
        private bool _counted;

        /// <summary>The own wizard falls. True if this is a death to count.</summary>
        internal bool IsNew()
        {
            bool isNew = !_counted;
            _counted = true;
            return isNew;
        }

        /// <summary>The host shows the own wizard alive, so the next death is another one.</summary>
        internal void Alive() => _counted = false;
    }
}
