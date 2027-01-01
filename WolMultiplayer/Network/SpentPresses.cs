namespace WolMultiplayer.Network
{
    /// <summary>
    /// Skills share their buttons with the menus (Space and A are Confirm and dash, B is Cancel and an
    /// arcana). A press made in a menu, or the one that closed it, belongs to the menu: the wizard does
    /// not see that button until it is let go and pressed anew.
    /// </summary>
    internal sealed class SpentPresses
    {
        private readonly bool[] _spent;
        private bool _menuBefore; // at the end of the last frame

        internal SpentPresses(int buttons) { _spent = new bool[buttons]; }

        /// <param name="menu">A menu has the input now. Menus see every press.</param>
        /// <param name="down">It goes down in this frame. One held since before the menu goes on without a gap.</param>
        internal bool IsSpent(int button, bool menu, bool down) => !menu && (_spent[button] || (_menuBefore && down));

        /// <summary>For each button, at the end of the frame; then <see cref="EndFrame"/>.</summary>
        internal void Follow(int button, bool menu, bool down, bool held)
        {
            if (down) _spent[button] = menu || _menuBefore;
            else if (!held) _spent[button] = false;
        }

        internal void EndFrame(bool menu) => _menuBefore = menu;
    }
}
