namespace WolMultiplayer.Network
{
    // Several coroutines of one arcana that share its clocks (StormTurns.cs): only the newest works, those before it stand back for as long as it does. No Unity types.
    internal sealed class NewestSteps
    {
        private object? _newest;
        private int _at; // the picture in which it was here last

        /// <param name="begins">Its first step: it is the newest from now on.</param>
        /// <param name="picture">The number of the picture. The one that is not the newest can be asked first in a picture, so the newest may have been here in the one before.</param>
        internal bool MayWork(object steps, bool begins, int picture)
        {
            if (!begins && !ReferenceEquals(steps, _newest) && _newest != null && picture - _at <= 1) return false;
            _newest = steps;
            _at = picture;
            return true;
        }

        internal void Forget() => _newest = null;

        /// <summary>Its wizard is gone, or it has ended: it would keep both in memory until the next storm.</summary>
        internal void ForgetIf(System.Func<object, bool> isGone)
        {
            if (_newest != null && isGone(_newest)) _newest = null;
        }
    }
}
