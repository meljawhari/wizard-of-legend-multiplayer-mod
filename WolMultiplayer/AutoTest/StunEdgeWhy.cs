#if DEBUG
using System.Globalization;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // For the steps of stun-edge that wait for a signature (StunEdgeDash.cs, StunEdgeShort.cs): why the host's wizard made none. The first trials said only "0 signatures" and
    // "not seen": there the step before had given it the relic that heals in place of a signature (stun-edge 2026-12-29_23-59-59).
    internal sealed partial class StunEdgeProof
    {
        private static string WhyNoSignature(Player wizard)
        {
            string why = wizard.inventory != null && wizard.inventory.ContainsItem(OverdriveToHealth.staticID) ? "it has the relic that heals in place of a signature, " : "";
            var arcana = wizard.assignedSkills[CutSlot];
            if (arcana == null || !PlayerConfigSync.ArcanaOf(arcana).Signature) why += "it wears no signature, ";
            return $"{why}its meter is at {wizard.OverdriveProgress.ToString("F0", CultureInfo.InvariantCulture)} and {(wizard.overdriveReady ? "ready" : "not ready")}, its state is {wizard.fsm.currentStateName}";
        }
    }
}
#endif
