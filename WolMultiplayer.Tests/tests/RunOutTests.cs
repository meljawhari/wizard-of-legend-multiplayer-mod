using System.IO;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunOutTests
    {
        private static readonly CastId Cast = new CastId { Skill = 2, Press = 65000, Number = 2 };

        [Test]
        private static void ATouchThatIsOverRunsOutOfTheCastAllTheSame()
        {
            var told = new RunOut { Cast = Cast, Way = new Vector2(0f, 1f) };
            var still = new Vector2(0f, 0f);
            T.Equal(1f, told.Stick(still, Cast, 0.6f, 0.6f).y, "as far as the game lets one run");
            T.Equal(0f, told.Stick(still, Cast, 0.59f, 0.6f).y, "not before: the cast is not cut sooner");
            T.Equal(0f, told.Stick(still, new CastId { Skill = 2, Press = 65000, Number = 3 }, 1f, 0.6f).y, "the next shot of the same press");
            T.Equal(0f, told.Stick(still, new CastId { Skill = 1, Press = 65000, Number = 2 }, 1f, 0.6f).y, "another arcana");
            T.Equal(1f, told.Stick(new Vector2(1f, 0f), Cast, 1f, 0.6f).x, "a stick that is moved now counts");
            T.Equal(0f, default(RunOut).Stick(still, default(CastId), 1f, 0f).x, "nothing told");
        }

        [Test]
        private static void ARunOutGoesWithTheInput()
        {
            var sent = new InputState { Slot = 1, Seq = 7, Ran = new RunOut { Cast = Cast, Way = new Vector2(-0.7071f, 0.7071f) } };
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes)) sent.Write(w, ushort.MaxValue);
            var got = InputState.Read(new BinaryReader(new MemoryStream(bytes.ToArray()))).Ran;
            T.Check(got.Cast.Equals(Cast), "which cast");
            T.Check(System.Math.Abs(got.Way.x + 0.7071f) < 0.01f && System.Math.Abs(got.Way.y - 0.7071f) < 0.01f, "which way");
            var none = new MemoryStream();
            using (var w = new BinaryWriter(none)) new InputState().Write(w, ushort.MaxValue);
            var read = new BinaryReader(new MemoryStream(none.ToArray()));
            T.Equal(0, InputState.Read(read).Ran.Cast.Press, "none");
            T.Equal(read.BaseStream.Length, read.BaseStream.Position, "all of it read");
        }
    }
}
