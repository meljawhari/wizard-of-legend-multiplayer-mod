using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SignatureStartTests
    {
        [Test]
        private static void OnlyASignatureThatNoPressToldOfIsToldAnew()
        {
            var start = new SignatureStart();
            start.Begins(3, true, 0, 0);
            T.Equal(-1, start.Skill, "the button goes down in this frame: that press says it");
            start.Sent(10, 3);
            start.Begins(3, false, 10, 0);
            T.Equal(-1, start.Skill, "a scripted press was sent with the word before the wizard saw it");
            start.Begins(3, false, 10, 1);
            T.Equal(3, start.Skill, "a second one while it is still down");
            start.Over();
            T.Equal(-1, start.Skill, "sent");
            start.Begins(3, false, 14, 0);
            T.Equal(3, start.Skill, "that press was for the ordinary arcana, and the meter filled later");
            start.Sent(15, -1);
            start.Begins(3, false, 15, 0);
            T.Equal(3, start.Skill, "no word in it");
            start.Begins(2, false, 10, 0);
            T.Equal(2, start.Skill, "of another button");
            start.Begins(3, false, 0, 0);
            start.Clear();
            T.Equal(-1, start.Skill, "over with the session");
            start.Begins(3, false, 10, 0);
            T.Equal(3, start.Skill, "and forgotten");
        }
    }
}
