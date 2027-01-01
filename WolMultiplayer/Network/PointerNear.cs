namespace WolMultiplayer.Network
{
    /// <summary>
    /// How close the mouse pointer was to a wizard as its player's own cast asked. With Mouse Aim, Thunder Drop, Chaos Drop, Earth Jump and Lightning Sword stay on the spot if it
    /// is close, and a blow makes no step. Another screen asks some frames later, when the pointer can be elsewhere: 5.5 units or none. Only the game's two limits matter, so two bits
    /// say all: beside the look in InputState.Faces for a press, in InputState.Looks for the cast that Shot names (a button that was still down). Uses no Unity type.
    /// </summary>
    internal static class PointerNear
    {
        internal const byte Leap = 16, Step = 32;
        private const byte Mask = Leap | Step;
        private const float LeapSquare = 5f, StepLimit = 2.25f; // the game's: UseThunderDrop, UseChaosDrop, UseEarthJump, UseLightningSword; MeleeAttackState.minDistForMove
        private const float Between = 2.243f, Far = 7.5f;

        internal static byte Of(float distance) => (byte)((distance * distance < LeapSquare ? Leap : 0) | (distance < StepLimit ? Step : 0));

        internal static byte In(byte said) => (byte)(said & Mask);

        /// <summary>A distance for which the game decides the same.</summary>
        internal static float Distance(byte said) => (said & Leap) != 0 ? 0f : (said & Step) != 0 ? Between : Far;
    }
}
