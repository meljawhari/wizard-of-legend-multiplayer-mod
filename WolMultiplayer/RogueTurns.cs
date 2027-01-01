using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A phantom rogue keeps the first one that it touches, dashes on and strikes back at that one twice, 0.1 s apart. It aims anew each time, from where it stands then.
    // Between two wizards who stood close together a guest's touched the other one first and struck the opposite way (soak-versus-4p 2026-12-30_08-25-10, 978.5 s: 170
    // degrees). And it stands so near its target that a twentieth of a unit turned it by 40 degrees (1627.4 s). So a guest's goes for whom the host's met (HeldTarget), and
    // the host says the way of each strike. The blow comes 0.05 s after the turn: a word that comes later turns only what follows, not a slash that is to be seen already.
    // The word often comes too late for the first strike of the own wizard's rogue; its second one goes the way of the host's first then (RogueWays).
    [ModFeature]
    internal static class RogueTurns
    {
        private const float BlowSec = 0.045f; // from the turn to the slash, 0.049 to 0.052 in the recordings

        private struct Turned
        {
            public PhantomRogue Rogue;
            public float At, First; // First: the turn of its first strike
        }

        private static readonly RogueWays _ways = new RogueWays();
        private static readonly List<Turned> _turned = new List<Turned>(); // the last turn of each
        private static readonly AccessTools.FieldRef<PhantomRogue, Vector2> Aim = AccessTools.FieldRefAccess<PhantomRogue, Vector2>("atkVector");
        private static readonly AccessTools.FieldRef<PhantomRogue, Vector3> Turn = AccessTools.FieldRefAccess<PhantomRogue, Vector3>("roteVector");
        private static readonly AccessTools.FieldRef<PhantomRogue, Attack> Slash = AccessTools.FieldRefAccess<PhantomRogue, Attack>("atkBox");
#if DEBUG
        internal static bool Aside;  // a guest's turns to the wrong side by itself, as one does that met another one
        internal static int Asides;  // how often it did
        internal static readonly List<float> Struck = new List<float>(); // the way of each slash as it can be seen, in degrees
        private static readonly HashSet<int> _seen = new HashSet<int>();
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomRogue), "Update"),
                prefix: new HarmonyMethod(typeof(RogueTurns), nameof(Before)), postfix: new HarmonyMethod(typeof(RogueTurns), nameof(After)));
            GoneThings.Sweep(_turned, one => one.Rogue == null);
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _ways.Clear();
            _turned.Clear();
#if DEBUG
            Forget();
#endif
        }

        private static void Before(bool ___atkStarted, out bool __state) => __state = ___atkStarted;

        private static void After(PhantomRogue __instance, bool __state, bool ___atkStarted, bool ___atkCompleted, bool ___targetHit, bool ___destroyQueued, Entity ___targetEntity)
        {
            if (!NetManager.IsConnected || !___targetHit || ___destroyQueued) return;
            bool turns = !__state && ___atkStarted;
            if (turns)
            {
                int before = ___atkCompleted ? _turned.FindIndex(one => one.Rogue == __instance) : -1;
                float first = before < 0 ? Time.time : _turned[before].First;
                _turned.RemoveAll(one => one.Rogue == null || one.Rogue == __instance);
                _turned.Add(new Turned { Rogue = __instance, At = Time.time, First = first });
            }
            if (NetManager.IsHost)
            {
                if (turns && NetManager.SessionActive) Tell(__instance, ___atkCompleted, ___targetEntity);
            }
            else
            {
#if DEBUG
                if (turns && Aside)
                {
                    Asides++;
                    Face(__instance, Quaternion.Euler(0f, 0f, 120f) * Aim(__instance));
                }
#endif
                if (___atkStarted && !_ways.IsEmpty) Follow(__instance, ___atkCompleted);
            }
#if DEBUG
            if (___atkStarted) See(__instance, ___atkCompleted);
#endif
        }

        private static void Tell(PhantomRogue rogue, bool again, Entity target)
        {
            int caster = ArcanaMeets.CasterOf(rogue), number = ArcanaMeets.SeedNumber(rogue);
            if (caster < 0 || caster >= NetManager.MaxSlots || number == 0) return;
            var wizard = target as Player;
            var way = Aim(rogue);
            NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(new TargetCaught
            {
                Caster = (byte)caster, By = again ? Catcher.RogueStrikesAgain : Catcher.RogueStrikes, Target = wizard != null ? (byte)wizard.playerID : TargetCaught.Enemy,
                X = way.x, Y = way.y, Thing = number
            }));
        }

        /// <summary>Guest: the host's rogue strikes that way.</summary>
        internal static void Hear(TargetCaught word) => _ways.Hear(word.Caster, word.Thing, word.By == Catcher.RogueStrikesAgain, word.X, word.Y, Time.time);

        private static void Follow(PhantomRogue rogue, bool again)
        {
            int number = ArcanaMeets.SeedNumber(rogue), caster = ArcanaMeets.CasterOf(rogue);
            if (!_ways.TryTake(caster, number, again, Time.time, out float x, out float y)) return;
            var way = new Vector2(x, y);
            float off = Vector2.Angle(Aim(rogue), way);
            if (off < 1f) return;
            bool isSeen = SinceTurn(rogue) >= BlowSec;
            float first = _turned.Find(one => one.Rogue == rogue).First;
            if (isSeen)
            {
                Diagnostics.TurnRecorder.WordTooLate(Slash(rogue).transform, first, again, way);
                Aim(rogue) = way; // it jumps back from there
            }
            else
            {
                Face(rogue, way);
                Diagnostics.TurnRecorder.TurnedByTheWord(Slash(rogue).transform, first, again);
            }
            ThrottledLog.Info("rogue-turns", $"[Meets] P{caster}'s phantom rogue strikes {off:0} degrees another way on the host: {(isSeen ? "too late for its slash" : "turned")}", burst: 5);
        }

        private static float SinceTurn(PhantomRogue rogue) => Time.time - _turned.Find(one => one.Rogue == rogue).At;

        // As the game has it in PhantomRogue.Update.
        private static void Face(PhantomRogue rogue, Vector2 way)
        {
            Aim(rogue) = way;
            rogue.FaceTarget(rogue.transform.position + (Vector3)way, 2, false);
            rogue.SetXScale();
            var slash = Slash(rogue);
            slash.knockbackOverwriteVector = way;
            var turn = Globals.GetRotationVector(way);
            if (!rogue.isFacingRight) turn.z *= -1f;
            Turn(rogue) = turn;
            slash.transform.localEulerAngles = turn;
        }

#if DEBUG
        private static void See(PhantomRogue rogue, bool again)
        {
            if (SinceTurn(rogue) < BlowSec || !_seen.Add(rogue.GetInstanceID() * 2 + (again ? 1 : 0))) return;
            float turn = Slash(rogue).transform.localEulerAngles.z; // of the slash itself; it is mirrored with the rogue
            Struck.Add(Mathf.DeltaAngle(0f, rogue.isFacingRight ? turn : -turn));
        }

        internal static void Forget()
        {
            Aside = false;
            Asides = 0;
            Diagnostics.TurnRecorder.WordsWritten = 0;
            Struck.Clear();
            _seen.Clear();
        }
#endif
    }
}
