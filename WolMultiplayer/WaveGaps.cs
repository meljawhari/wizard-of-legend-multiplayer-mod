using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A wave looks at each of its pieces whether something stands there. Churning Earth, a wall of fire and a Vortex leave that piece out, a Combustion Wave blasts before it. Walls are
    // the same on every screen, but a crate breaks a little earlier or later on each: an Exploding Boulder broke three metal things in the way of a Churning Earth, on one guest 26 ms after
    // the cast instead of 45 ms before it, and there two of its vines never came up (playthrough-earth 2026-12-30_14-49-56, 858.1 s).
    // So where a breakable thing stands near a piece, or broke there a moment ago, the host says whether the piece had room, with the words of WallGaps. A guest goes by the word if it
    // is there as its own piece is due. If it comes later, the piece is made up for or taken back, and a wave that ended there goes on, or ends.
    // Not made good if the word comes after a guest's piece: a Combustion Wave that has blasted already does not run on, and the dragon of a Dragon Stomp has stopped or not. Whom they
    // strike is the host's.
    // The waves are known by their numbers (WavesMeet).
    [ModFeature]
    internal static class WaveGaps
    {
        private const float WordSec = 2f;  // as long as ThrowLanding keeps a word
        private const float FreshSec = 1f; // host: so long after a thing broke here it can still stand on a guest's screen
        private const float Near = 1f;     // so far a wave may be aside on two screens
        private const float ThingsSize = 1f; // from the middle of a thing to its edge, at most
        private const int LooksAhead = 1000;  // added to the number of a piece that is looked at before it is due

        private struct Asked
        {
            public Wave Wave;
            public int Seed, Piece;
            public bool Free, Ahead;
            public Vector2 At;
            public float Since;
        }

        private struct Broken
        {
            public Vector2 At;
            public float When;
        }

        private static readonly List<Asked> _open = new List<Asked>(); // guest: of these the host's word can still come
        private static readonly List<Broken> _broken = new List<Broken>(); // host
        private static Wave? _making; // the piece that comes up by the host's word

        private static readonly AccessTools.FieldRef<Wave, int> Up = AccessTools.FieldRefAccess<Wave, int>("wavesElapsed");
        private static readonly AccessTools.FieldRef<Wave, int> Index = AccessTools.FieldRefAccess<Wave, int>("waveCount");
        private static readonly AccessTools.FieldRef<Wave, Transform[]> Pool = AccessTools.FieldRefAccess<Wave, Transform[]>("wavePoolTrans");
        private static readonly AccessTools.FieldRef<Wave, Vector2> Last = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<Wave, Vector2> At = AccessTools.FieldRefAccess<Wave, Vector2>("activationPosition");
        private static readonly AccessTools.FieldRef<Wave, float> Step = AccessTools.FieldRefAccess<Wave, float>("calculatedSpacing");
        private static readonly AccessTools.FieldRef<Wave, bool> Stopped = AccessTools.FieldRefAccess<Wave, bool>("stopSpawning");
        private static readonly AccessTools.FieldRef<Wave, bool> StoppedByThing = AccessTools.FieldRefAccess<Wave, bool>("hitStopLayerMask");
        private static readonly AccessTools.FieldRef<Wave, bool> Ends = AccessTools.FieldRefAccess<Wave, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<Wave, bool> Homes = AccessTools.FieldRefAccess<Wave, bool>("homing");
        private static readonly AccessTools.FieldRef<Wave, bool> LeavesOut = AccessTools.FieldRefAccess<Wave, bool>("spawnWaveThroughStopLayermask");
        private static readonly AccessTools.FieldRef<Wave, Transform?> GoesWith = AccessTools.FieldRefAccess<Wave, Transform?>("spawnTransform");
        private static readonly AccessTools.FieldRef<Wave, GameObject?> Head = AccessTools.FieldRefAccess<Wave, GameObject?>("waveColliderDetector");
        private static readonly AccessTools.FieldRef<ChurningEarth, ParticleEffect[]?> Vines = AccessTools.FieldRefAccess<ChurningEarth, ParticleEffect[]?>("vineEffects");
        private static readonly AccessTools.FieldRef<ChurningEarth, BoxCollider2D> Reach = AccessTools.FieldRefAccess<ChurningEarth, BoxCollider2D>("attackCollider");

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(654, "pieces of waves", Tick); // the news is delivered at 650

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Wave), "ActivateWave"), transpiler: new HarmonyMethod(typeof(WaveGaps), nameof(AsksUs)));
            foreach (var type in new[] { typeof(CombustionWave), typeof(DragonStomp) })
                yield return () => h.Patch(AccessTools.DeclaredMethod(type, "ActivateWave"), transpiler: new HarmonyMethod(typeof(WaveGaps), nameof(AsksUsAhead)));
        }

        private static IEnumerable<CodeInstruction> AsksUs(IEnumerable<CodeInstruction> code) => Asks(code, nameof(HasRoom));
        private static IEnumerable<CodeInstruction> AsksUsAhead(IEnumerable<CodeInstruction> code) => Asks(code, nameof(HasRoomAhead));

        private static IEnumerable<CodeInstruction> Asks(IEnumerable<CodeInstruction> code, string us)
        {
            var check = AccessTools.Method(typeof(Globals), "CheckCircle", new[] { typeof(Vector3), typeof(float), typeof(LayerMask) });
            var all = code.ToList();
            int found = all.Count(one => one.opcode == OpCodes.Call && Equals(one.operand, check));
            if (found != 1) throw new InvalidOperationException($"it looks for a wall {found} times, not once");
            int at = all.FindIndex(one => one.opcode == OpCodes.Call && Equals(one.operand, check));
            all[at].operand = AccessTools.Method(typeof(WaveGaps), us);
            all.Insert(at, new CodeInstruction(OpCodes.Ldarg_0));
            return all;
        }

        private static void OnSceneLoaded(string scene) => Forget();
        private static void OnSessionEnd() => Forget();
        private static void ForgetGone() => _open.RemoveAll(one => one.Wave == null);

        private static void Forget()
        {
            _open.Clear();
            _broken.Clear();
            _making = null;
        }

        /// <summary>From PropSync: this thing breaks now on this screen.</summary>
        internal static void HasBroken(Destructible thing)
        {
            if (!NetManager.IsHost) return;
            _broken.RemoveAll(one => Time.time - one.When > FreshSec);
            _broken.Add(new Broken { At = thing.transform.position, When = Time.time });
        }

        // In place of Globals.CheckCircle. True: nothing stands there.
        private static bool HasRoom(Vector3 at, float radius, LayerMask layers, Wave wave) => Has(at, radius, layers, wave, false);
        private static bool HasRoomAhead(Vector3 at, float radius, LayerMask layers, Wave wave) => Has(at, radius, layers, wave, true);

        private static bool Has(Vector3 at, float radius, LayerMask layers, Wave wave, bool ahead)
        {
            if (ReferenceEquals(_making, wave)) return true;
            bool free = Globals.CheckCircle(at, radius, layers);
            if (!NetManager.SessionActive) return free;
            int obstacles = 1 << LayerMask.NameToLayer("Obstacle"); // the layer of what can break, among others
            if ((layers & obstacles) == 0) return free;
            int number = WavesMeet.Number(wave);
            if (number == 0) return free;
            int piece = Up(wave) + (ahead ? 1 : 0);
            int seed = AttackRolls.OfThing(number, piece + (ahead ? LooksAhead : 0)).Seed;
            if (NetManager.IsHost)
            {
                if (IsInDoubt(at, radius, obstacles)) Tell(seed, free, at);
                return free;
            }
            if (ThrowLanding.IsNotThrown(seed)) return false;
            if (ThrowLanding.TakePlace(seed) != null) return true;
            _open.Add(new Asked { Wave = wave, Seed = seed, Piece = piece, Free = free, Ahead = ahead, At = at, Since = Time.time });
            return free;
        }

        private static bool IsInDoubt(Vector2 at, float radius, int obstacles)
        {
            foreach (var one in _broken)
                if (Time.time - one.When <= FreshSec && Vector2.Distance(one.At, at) <= radius + Near + ThingsSize) return true;
            foreach (var body in Physics2D.OverlapCircleAll(at, radius + Near, obstacles))
                if (body.GetComponentInParent<Destructible>() != null) return true;
            return false;
        }

        private static void Tell(int seed, bool free, Vector2 at)
        {
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = seed, Target = Rebound.Nobody, EnemyId = free ? Rebound.Stop : Rebound.NotThrown, X = at.x, Y = at.y }));
        }

        private static void Tick()
        {
            if (_open.Count == 0) return;
            if (!IsGuest)
            {
                _open.Clear();
                return;
            }
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                var one = _open[i];
                bool gone = one.Wave == null || Time.time - one.Since > WordSec;
                if (!gone && ThrowLanding.IsNotThrown(one.Seed))
                {
                    gone = true;
                    if (one.Free) TakeOut(one);
                }
                else if (!gone && ThrowLanding.TakePlace(one.Seed) is Vector2 place)
                {
                    gone = true;
                    if (!one.Free && !one.Ahead) PutIn(one, place);
                }
                if (gone) _open.Remove(one); // a piece that is made here asks nothing, but one of its things may
            }
        }

        // The host's found something there.
        private static void TakeOut(Asked one)
        {
            var wave = one.Wave;
            if (one.Ahead)
            {
                if (!(wave is CombustionWave) || Stopped(wave)) return;
                // It blasts at the piece before that one, as the host's did.
                WavePieces.HideBeyond(wave, one.Piece - 1);
                Last(wave) = one.At - wave.moveVector * Step(wave);
                wave.moveVector = Vector2.zero;
                Up(wave) = wave.maxWaveCount;
                wave.ActivateWave();
            }
            else if (LeavesOut(wave))
            {
                WavePieces.HideOne(wave, one.Piece);
                if (wave is ChurningEarth earth && Vines(earth) is ParticleEffect[] vines && vines[one.Piece % vines.Length] is ParticleEffect vine && vine != null) vine.Stop();
            }
            else
            {
                if (!Stopped(wave)) wave.StopWave(true);
                WavePieces.HideBeyond(wave, one.Piece - 1);
            }
            ThrottledLog.Info("wave-gap", $"[WaveGaps] {wave.name}: piece {one.Piece} is taken back, something stood there on the host", burst: 5);
        }

        // The host's had room there.
        private static void PutIn(Asked one, Vector2 place)
        {
            var wave = one.Wave;
            if (!LeavesOut(wave) && StoppedByThing(wave) && !Ends(wave)) Stopped(wave) = StoppedByThing(wave) = false; // it goes on from there
            if (Up(wave) - one.Piece >= Pool(wave).Length) return; // that part shows a later piece by now
            int up = Up(wave), index = Index(wave);
            Vector2 last = Last(wave), at = At(wave), way = wave.moveVector;
            bool stopped = Stopped(wave), ends = Ends(wave), homes = Homes(wave), byThing = StoppedByThing(wave);
            var with = GoesWith(wave);
            var reach = wave is ChurningEarth earth ? Reach(earth) : null;
            Vector2 size = reach != null ? reach.size : Vector2.zero, offset = reach != null ? reach.offset : Vector2.zero;
            var head = Head(wave);
            Vector3 headAt = head != null ? head.transform.position : Vector3.zero;
            Up(wave) = one.Piece - 1;
            Index(wave) = (one.Piece - 1) % Pool(wave).Length;
            Last(wave) = place - way * Step(wave);
            Stopped(wave) = Ends(wave) = Homes(wave) = false;
            GoesWith(wave) = null;
            _making = wave;
            try { wave.ActivateWave(); }
            finally
            {
                _making = null;
                Up(wave) = up;
                Index(wave) = index;
                At(wave) = at;
                Last(wave) = last;
                wave.moveVector = way;
                Stopped(wave) = stopped;
                Ends(wave) = ends;
                Homes(wave) = homes;
                StoppedByThing(wave) = byThing;
                GoesWith(wave) = with;
                if (up > one.Piece && reach != null)
                {
                    reach.size = size;
                    reach.offset = offset;
                }
                if (up > one.Piece && head != null) head.transform.position = headAt;
            }
            ThrottledLog.Info("wave-gap", $"[WaveGaps] {wave.name}: piece {one.Piece} comes up at {place} too, as on the host", burst: 5);
        }
    }
}
