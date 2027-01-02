using System;

namespace WolMultiplayer.Network
{
    // How a thing of the game says of itself that it is over, while it still lies there. A burst shot of a fire minion is invisible and harmless for its last half second, and its flight
    // clock runs on. Somebody who came back was told of it; the copy began with the same mark, so nothing ended it, and its smoke stood at one spot until the next level (moments-rooms
    // 2027-01-01_12-52-22, 97.6 s). tools/PatchCheck/Ended.cs looks through the game for kinds that end in this way.
    internal static class EndSigns
    {
        /// <summary>"*.field": in every class; "Class.field": in this one, where the field is declared; "!" before the field: over while it is false; "-" before all: not there, though the name is one of these.</summary>
        internal static readonly string[] All =
        {
            "*.destroyQueued",
            "*.resetQueued",
            "*.queuedForDestroy",
            "*.queueDestroy",
            "*.markedForDestroy",
            "*.markForDestroy",
            "*.setToDestroy",
            "*.destroyCalled",
            "*.resetCalled",
            "-Wave.destroyQueued",           // no more columns; those that are there stand and strike for a while yet
            "-LightningXStrike.resetQueued", // flies on to the other half of its pair
            "-IceChakram.resetQueued",       // circles until its clock has run
            "AirChannel.atkComplete",
            "AirSlideTrap.detonated",
            "Arrow.waitingForReset",
            "BabylonScales.attackCompleted",
            "Beam.!beamActive",
            "BoltClaymore.detonated",        // its last two strikes come within a quarter of a second
            "ChainedDashOrb.atkComplete",
            "ChaosCircle.attackComplete",
            "ChaosPillar.attackComplete",
            "ChaosSwordSummon.atkCompleted",
            "ChargedArrow.waitingForReset",
            "CircleBurner.atkCompleted",
            "CreepingTendril.queueEndAttack",
            "FireAura.!enabled",
            "FireZone.durationCompleted",
            "Fireball.impactPlayed",
            "FlameLeap.atkCompleted",
            "GraspingEarth.durationComplete",
            "IceTrap.explodeCompleted",
            "IonSpike.attackCompleted",
            "LaserBeam.blastCalled",
            "SandBlast.attackEnded",
            "SlicingBarrageField.atkCompleted",
            "TumbleFist.attackCompleted",
            "UnstableGround.hitCompleted",
            "WindSlashProjectile.movementStopped",
        };

        /// <summary>The value with which this field says that the thing is over, or null: it says nothing of it.</summary>
        internal static bool? OverAt(string declaredIn, string field)
        {
            if (Array.IndexOf(All, "-" + declaredIn + "." + field) >= 0) return null;
            if (Array.IndexOf(All, declaredIn + ".!" + field) >= 0) return false;
            if (Array.IndexOf(All, declaredIn + "." + field) >= 0 || Array.IndexOf(All, "*." + field) >= 0) return true;
            return null;
        }
    }
}
