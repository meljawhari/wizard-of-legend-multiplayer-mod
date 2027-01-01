namespace WolMultiplayer.Network
{
    // How a guest tells from two places of the stream that a practice dummy was put home. No Unity type: the unit tests link this file.
    internal static class DummyWay
    {
        internal const float Home = 0.05f; // the stream rounds places
        internal const float Away = 0.5f;  // further than a blow throws one between two messages just where home is

        internal static bool IsPutHome(float fromX, float fromY, float x, float y, float homeX, float homeY) =>
            IsWithin(Home, x - homeX, y - homeY) && !IsWithin(Away, fromX - homeX, fromY - homeY);

        /// <summary>The host has said that it put it home, and the stream shows it elsewhere already: a blow threw it from there before the next message was written.</summary>
        internal static bool IsHitThere(float fromX, float fromY, float x, float y, float homeX, float homeY) =>
            !IsWithin(Away, fromX - homeX, fromY - homeY) && !IsWithin(Away, x - fromX, y - fromY);

        private static bool IsWithin(float far, float x, float y) => x * x + y * y <= far * far;
    }
}
