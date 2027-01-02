using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A shot of Chaos Basic flies for 0.1 s, stands still and shrinks for 0.35 s, and then strikes once more on its way, if no wall is in reach of the place where it stands.
    // Each screen asked that for its own place. The host's stood 0.07 to 0.14 units nearer to the wall than those of two guests and was over; theirs struck, with sound and dust
    // (soak-versus-4p 2026-12-30_08-25-10, 378.8 s; the player's own at 1332.9 s).
    // So the host answers as its shot comes to a stand, and every screen goes by that answer. It is 0.35 s ahead of the question, which is enough for the own shot of a guest too, unless
    // its round trip is longer. Then one that would be over here waits for the word, no longer than HostsWord.PatienceSec: once over it cannot strike any more, and the host's could
    // hurt somebody who sees none. One that has room here strikes at once, and is ended if the word then says otherwise.
    [ModFeature]
    internal static class RoomForStroke
    {
        private static readonly BallAtWall _balls = new BallAtWall();
        private static readonly AccessTools.FieldRef<ChaosBasic, float> Reach = AccessTools.FieldRefAccess<ChaosBasic, float>("shrinkAtkRadius");
        private static readonly AccessTools.FieldRef<ChaosBasic, bool> NeverStrikes = AccessTools.FieldRefAccess<ChaosBasic, bool>("resetOnShrink");
        private static readonly AccessTools.FieldRef<ChaosBasic, bool> Stopped = AccessTools.FieldRefAccess<ChaosBasic, bool>("moveStopped"), Shrunk = AccessTools.FieldRefAccess<ChaosBasic, bool>("shrinkCompleted");
        private static readonly AccessTools.FieldRef<ChaosBasic, ChaosQuickStopwatch> Shrinks = AccessTools.FieldRefAccess<ChaosBasic, ChaosQuickStopwatch>("shrinkStopwatch");

#if DEBUG
        internal static bool Lies; // this screen takes a wall for room and room for a wall, as if its shot stood a little elsewhere: for stopped-ball
        internal static readonly int[] Corrected = new int[NetManager.MaxSlots];
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBasic), "Shrink"), postfix: new HarmonyMethod(typeof(RoomForStroke), nameof(Stands)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosBasic), "FixedUpdate"), prefix: new HarmonyMethod(typeof(RoomForStroke), nameof(MayAsk)),
                transpiler: new HarmonyMethod(typeof(RoomForStroke), nameof(AskTheHost)));
        }

        /// <summary>It was let go long ago and shrinks where it stopped, or has gone off since.</summary>
        internal static bool StandsStill(ChaosBasic ball) => Stopped(ball);

        private static void OnSceneLoaded(string scene) => _balls.Clear();

        private static void OnSessionEnd()
        {
            _balls.Clear();
#if DEBUG
            System.Array.Clear(Corrected, 0, Corrected.Length);
#endif
        }

        internal static void Hear(Rebound word)
        {
            _balls.Hear(word.Flight, word.HadRoom, word.X, word.Y, Time.time);
            if (NetManager.IsHost || word.HadRoom || !AttackDice.TryFindShot(word.Flight, out var shot) || !(shot is ChaosBasic ball) || ball == null || !Shrunk(ball) || ball.flagForReset) return;
            Note(ball, "is over after all", word); // it has struck here, and the host's has not
            if (SyncRecorder.On && ball.parentEntity is Player owner) SyncRecorder.StrokeEndedByTheWord(owner.playerID, "UseChaosBasic", new Vector2(word.X, word.Y));
            PropSync.EndShot(ball, ball.transform.position, EndedBy.Nothing); // the game only puts the host's away
        }

        private static bool RoomHere(ChaosBasic shot)
        {
            bool here = Globals.CheckCircle(shot.transform.position, Reach(shot), ChaosCollisions.layerUpperWall);
#if DEBUG
            if (Lies) here = !here;
#endif
            return here;
        }

        private static void Stands(ChaosBasic __instance)
        {
            if (!NetManager.IsHost || !NetManager.SessionActive || NeverStrikes(__instance)) return;
            int id = AttackDice.SeedOf(__instance);
            if (id == 0) return;
            Vector2 at = __instance.transform.position;
            var word = Rebound.Stands(id, RoomHere(__instance), at.x, at.y);
            Hear(word); // the host's goes by it too: nothing that changes until then parts the screens
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(word));
        }

        // Guest: one that would be over here lies as it is until the word has come.
        private static bool MayAsk(ChaosBasic __instance)
        {
            if (!NetManager.SessionActive || NetManager.IsHost || !Stopped(__instance) || Shrunk(__instance) || NeverStrikes(__instance) || Shrinks(__instance).TimePercentage < 1f) return true;
            int id = AttackDice.SeedOf(__instance);
            return id == 0 || _balls.Asks(id, RoomHere(__instance), Time.time, HostsWord.PatienceSec, HostsWord.ReadAt, HostsWord.WhileSilent) != BallAtWall.Doing.Waits;
        }

        private static IEnumerable<CodeInstruction> AskTheHost(IEnumerable<CodeInstruction> code)
        {
            var check = AccessTools.Method(typeof(Globals), "CheckCircle", new[] { typeof(Vector3), typeof(float), typeof(LayerMask) });
            foreach (var instruction in code)
            {
                if (instruction.Calls(check))
                {
                    var self = new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                    self.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return self;
                    instruction.operand = AccessTools.Method(typeof(RoomForStroke), nameof(HasRoom));
                }
                yield return instruction;
            }
        }

        private static bool HasRoom(Vector3 at, float radius, LayerMask layers, ChaosBasic shot)
        {
            if (!NetManager.SessionActive) return Globals.CheckCircle(at, radius, layers);
            bool here = RoomHere(shot);
            int id = AttackDice.SeedOf(shot);
            if (id == 0 || !_balls.TryTold(id, out var word) || word.IsFree == here) return here;
            // From here it would be in the wall at once, or burst beside it.
            shot.transform.position = new Vector3(word.X, word.Y, shot.transform.position.z);
            Note(shot, word.IsFree ? "strikes" : "is over", Rebound.Stands(id, word.IsFree, word.X, word.Y));
            return word.IsFree;
        }

        private static void Note(ChaosBasic shot, string what, Rebound word)
        {
#if DEBUG
            if (shot.parentEntity is Player wizard && wizard.playerID >= 0 && wizard.playerID < Corrected.Length) Corrected[wizard.playerID]++;
            AutoTest.CoverageProbe.Hit("feature.RoomForStroke");
#endif
            Vector2 at = shot.transform.position;
            ThrottledLog.Info("room-for-stroke", $"[Shots] a chaos shot {what} at ({at.x:F2}, {at.y:F2}) as the host's at ({word.X:F2}, {word.Y:F2}), unlike what this screen's walls say", burst: 5);
        }
    }
}
