// How far the thing that the host means can be from the host's place, and which of several it is (Network/Closest.cs, SpentShots, DecoyChoice).
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class AloneTests
    {
        [Test]
        private static void TheOnlyOneOfAnOwnerMayBeFarOff()
        {
            T.Equal(Closest.Alone, Closest.Limit(1, 2f), "a friend who stands a few units off");
            T.Equal(2f, Closest.Limit(2, 2f), "two: the other would be taken for it");
            T.Equal(2f, Closest.Limit(0, 2f), "none");
        }

        [Test]
        private static void ThoseThatHaveEndedAreCounted()
        {
            var spent = new SpentShots<string>();
            spent.Add(1, 0f, 0f, 1f, 0f, 10f, "first");
            spent.Add(2, 0f, 0f, 1f, 0f, 10f, "another wizard's");
            spent.Add(1, 0f, -9f, 1f, 0f, 8f, "long ago");
            T.Equal(1, spent.CountOf(1, 10f, 1f), "of this wizard, a moment ago");
        }

        private static DecoyChoice.One Decoy(float x, int number, byte owner = 1) => new DecoyChoice.One { Owner = owner, X = x, Number = number };

        [Test]
        private static void LikenessesOfIceAreToldApartByNumber()
        {
            var two = new List<DecoyChoice.One> { Decoy(0f, 11), Decoy(1f, 12) };
            DecoyFell Fell(float x, int number) => new DecoyFell { Owner = 1, X = x, Number = number };
            T.Equal(1, DecoyChoice.Find(two, Fell(0f, 12)), "the second, though the first stands at the place");
            T.Equal(-1, DecoyChoice.Find(two, Fell(0f, 13)), "one that is not here: no other for it");
            T.Equal(0, DecoyChoice.Find(two, Fell(20f, 11)), "wherever it stands here");
            T.Equal(1, DecoyChoice.Find(two, Fell(1.2f, 0)), "without a number by the place");
            T.Equal(0, DecoyChoice.Find(new List<DecoyChoice.One> { Decoy(0f, 0), Decoy(0f, 0, 2) }, Fell(5f, 0)), "the only one of its owner");
        }

        [Test]
        private static void TheWordsCarryTheNumbers()
        {
            var fell = new DecoyFell { Owner = 2, X = 1f, Y = 2f, Number = -7 };
            T.Equal(-7, DecoyFellWire.Read(DecoyFellWire.Write(fell)).Number, "likeness");
            var traps = new SprungMessage();
            traps.Traps.Add(new Sprung { Kind = SprungKind.IceTrap, X = 1f, Y = 2f, Number = 1234567 });
            T.Equal(1234567, TrapSprungWire.Read(TrapSprungWire.Write(traps)).Traps[0].Number, "ice trap");
            var taken = SkillTaken.Read(new SkillTaken { Slot = 1, Skill = "Dash", FromFloor = true, X = 3f, Y = -4f }.Write());
            T.Check(taken.FromFloor && taken.X == 3f && taken.Y == -4f, "the place of the drop");
            T.Check(!SkillTaken.Read(new SkillTaken { Skill = "Dash" }.Write()).FromFloor, "not from the floor");
            var rogue = new TargetCaught { Caster = 1, By = Catcher.Rogue, Thing = 99 };
            T.Equal(99, TargetCaughtWire.Read(TargetCaughtWire.Write(rogue)).Thing, "a rogue");
            T.Check(TargetCaught.HasNumber(Catcher.WindBall) && TargetCaught.HasNumber(Catcher.Eraser), "one of a volley, an eraser");
            T.Check(Closest.Same(5, 5), "the same");
            T.Check(!Closest.Same(5, 6) && !Closest.Same(0, 0) && !Closest.Same(0, 5), "another one, or none");
        }
    }
}
