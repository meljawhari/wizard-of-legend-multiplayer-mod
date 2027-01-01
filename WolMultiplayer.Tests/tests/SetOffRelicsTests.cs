// Network/SetOffRelics.cs: which relics a blow set off on the host.
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SetOffRelicsTests
    {
        [Test]
        private static void EachHasABitOfItsOwn()
        {
            T.Equal(SetOffRelics.Names.Length, SetOffRelics.Names.Select(SetOffRelics.BitOf).Distinct().Count(), "bits");
            T.Equal((int)SetOffRelics.All, SetOffRelics.Names.Sum(name => SetOffRelics.BitOf(name)), "all of them");
        }

        [Test]
        private static void ABlowSaysWhichItSetOff()
        {
            byte stun = SetOffRelics.BitOf("StunShield"), shots = SetOffRelics.BitOf("DestroyEnemyProjectilesOnHit");
            var back = WizardHitWire.Read(WizardHitWire.Write(new WizardHit { SetOff = (byte)(stun | shots) }));
            T.Check(SetOffRelics.Has(back.SetOff, stun) && SetOffRelics.Has(back.SetOff, shots), "the two that went off");
            foreach (string name in SetOffRelics.Names.Where(name => name != "StunShield" && name != "DestroyEnemyProjectilesOnHit"))
                T.Check(!SetOffRelics.Has(back.SetOff, SetOffRelics.BitOf(name)), name + " did not");
        }

        [Test]
        private static void ABitOfNoRelicIsRefused()
        {
            T.Equal(SetOffRelics.All, WizardHitWire.Read(WizardHitWire.Write(new WizardHit { SetOff = SetOffRelics.All })).SetOff, "all of them");
            T.Throws<InvalidDataException>(() => WizardHitWire.Read(WizardHitWire.Write(new WizardHit { SetOff = SetOffRelics.All + 1 })), "one more");
        }
    }
}
