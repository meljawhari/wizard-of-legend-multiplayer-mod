namespace WolMultiplayer.Network
{
    // Somebody spoke to the wardrobe and it opened in the next frame. Both words can be here in one frame, and then the opening waits until
    // the greeting was drawn once: a pose that is replaced before that is neither seen nor heard. Uses no Unity type.
    internal struct GreetingFirst
    {
        internal const int MostFrames = 3; // nobody draws what is out of sight: then it opens all the same

        private int _frame;
        private bool _waits;

        internal void Begins(int frame)
        {
            _frame = frame;
            _waits = true;
        }

        // shown: the greeting is the pose that was drawn last.
        internal bool IsDue(int frame, bool shown)
        {
            if (_waits && (frame - _frame >= MostFrames || shown && frame != _frame)) _waits = false;
            return _waits;
        }
    }
}
