using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Which way a shot, a strike or a warning is turned, and how large it is: one short record ("turn") for each. When it is announced the game
    /// has often not turned it yet, so it is looked at at the end of the next frame and once more a frame later, or as soon as the game has gone a step on. What goes on turning or growing by
    /// itself between the two is another at every moment on every screen: that half is left out. Nothing is searched for and nothing kept longer, but for a shot that is still in the hand by then
    /// ("unsent"): it is looked at until it is thrown, and gets a second record then, with its way and the size of the first. The last record of a shot counts.
    /// </summary>
    internal static class TurnRecorder
    {
        internal const string Unsaid = "-";
        private const float StillPart = 0.02f;

        private struct Seen
        {
            public string Key;
            public Transform At;
            public Projectile? Shot;   // where it flies, not how its picture lies
            public TargetLine? Line;
            public LaunchWay Launch;
            public bool OnlySize, Looked;
            public int Frame;
            public float? SinceSec;    // in the game's time: the end of the frame in which it was announced
            public Enemy? Of;          // whose strike
            public IState? During;
            public float LookedAt;     // in the game's time of its steps: most things turn in those
            public float Size, TouchedAt; // how large, and as it first touched somebody, 0 = it has not
            public string? Told;       // its size, once it was written down as unsent
        }

        internal static readonly HarmonyLib.AccessTools.FieldRef<TargetLine, bool> IsShown = HarmonyLib.AccessTools.FieldRefAccess<TargetLine, bool>("lineVisible");

        private static readonly HarmonyLib.AccessTools.FieldRef<Enemy.LungeState, bool> Lunges = HarmonyLib.AccessTools.FieldRefAccess<Enemy.LungeState, bool>("lungeStarted");

        private static readonly List<Seen> _seen = new List<Seen>();

        internal static void LetGoOfGone()
        {
            GoneThings.Sweep(_thrown, (boom, _) => boom == null);
            GoneThings.Sweep(_rogues, one => one.Rogue == null);
            GoneThings.Sweep(_alone, rogue => rogue == null);
        }

        internal static void Clear()
        {
            _seen.Clear();
            _thrown.Clear();
            _rogues.Clear();
            _alone.Clear();
        }

        internal static void Shot(string number, Projectile shot)
        {
            _seen.RemoveAll(old => old.Told != null && ReferenceEquals(old.Shot, shot)); // of a pool: the one that was never thrown is over
            var one = new Seen { Key = "p" + number, At = shot.transform, Shot = shot };
            if (_thrown.TryGetValue(shot, out var way)) one.Launch.Thrown(way);
            _thrown.Remove(shot);
            Add(one);
        }

        internal static void Warning(string number, Component shown) =>
            // The turn of an area on the floor is rolled, and only decoration.
            Add(new Seen { Key = "w" + number, At = shown.transform, Line = shown as TargetLine, OnlySize = !(shown is TargetLine || shown is LightningWarning) });

        internal static void Strike(string number, Attack attack)
        {
            // Of a shot the record of the shot tells; what is thrown spins, and where it lands is compared.
            if (attack.GetComponentInParent<Projectile>() != null || attack.GetComponentInParent<ThrownItem>() != null) return;
            var strike = new Seen { Key = "a" + number, At = attack.transform, OnlySize = LiesAnyWay(attack), Of = attack.GetComponentInParent<Enemy>() };
            if (attack.GetComponentInParent<Beam>() != null) strike.Launch.Swings(); // each of them, also those that lie still: nothing changes for them
            Add(strike);
            var rogue = attack.GetComponentInParent<PhantomRogue>();
            if (rogue == null) return;
            _rogues.RemoveAll(one => one.Rogue == null || Time.time - one.Made > RemembersSec);
            _rogues.Add(new RogueStrike { Rogue = rogue, At = attack.transform, Key = "a" + number, Made = Time.time });
            _alone.RemoveAll(one => one == null);
            if (_alone.Contains(rogue)) SyncRecorder.StrikeOnlyHere("a" + number);
        }

        private struct RogueStrike
        {
            public PhantomRogue Rogue;
            public Transform At;
            public string Key;
            public float Made;
        }

#if DEBUG
        internal static int WordsWritten; // strikes of rogues whose record knows of the host's word
#endif
#if DEBUG
        internal static int WentOnTurning; // shots that had a way and were written down without one, for attack-meets
#endif
        private const float RemembersSec = 1f; // a rogue is over after 0.3 s
        private static readonly List<RogueStrike> _rogues = new List<RogueStrike>();
        private static readonly List<PhantomRogue> _alone = new List<PhantomRogue>(); // met somebody on this screen only

        /// <summary>
        /// The host's word gave this strike its way before it is to be seen (RogueTurns). That is no turning of its own: it is looked at anew from now on, also if both looks were over. The last way
        /// that is said of a strike counts. The word came between the two looks, and 17 strikes that went as the host's "went on turning" (soak-versus-4p 2026-12-30_15-26-47).
        /// </summary>
        /// <param name="firstTurn">When the rogue turned for the first of its two strikes; see RogueWays.IsItsRecord.</param>
        internal static void TurnedByTheWord(Transform strike, float firstTurn, bool again)
        {
            int which = _rogues.FindLastIndex(one => one.At == strike && RogueWays.IsItsRecord(one.Made, firstTurn, again));
            if (which < 0) return; // the first strike is not written down
#if DEBUG
            WordsWritten++;
#endif
            string key = _rogues[which].Key;
            _seen.RemoveAll(one => one.Key == key);
            Add(new Seen { Key = key, At = strike });
        }

        /// <summary>
        /// The host's word gave this shot its way after it had left here. It fell between the two looks, and an orb that flew as the host's "went on turning" (ground-aims 2027-01-01_08-38-15, 364.5 s:
        /// the host's game stood still for 106 ms, so its word came a picture after the guest's orb had left). Both looks begin anew. If they were over, the way before the word stays: that one was seen.
        /// </summary>
        internal static void TurnedByTheWord(Projectile shot)
        {
            for (int i = 0; i < _seen.Count; i++)
            {
                if (!ReferenceEquals(_seen[i].Shot, shot)) continue;
                var one = _seen[i];
                one.Launch.TurnedByTheWord();
                one.Looked = false;
                one.Frame = Time.frameCount;
                _seen[i] = one;
            }
        }

        /// <summary>The host's word came when this strike was to be seen already.</summary>
        internal static void WordTooLate(Transform strike, float firstTurn, bool again, Vector2 way)
        {
            int which = _rogues.FindLastIndex(one => one.At == strike && RogueWays.IsItsRecord(one.Made, firstTurn, again));
            if (which < 0) return;
#if DEBUG
            WordsWritten++;
#endif
            SyncRecorder.StrikeTooEarly(_rogues[which].Key, Mathf.RoundToInt(Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg));
        }

        /// <summary>The host's rogue met nobody, and nothing takes back what this one does.</summary>
        internal static void MetHereOnly(PhantomRogue rogue)
        {
            if (_alone.Contains(rogue)) return;
            _alone.Add(rogue);
            foreach (var one in _rogues)
                if (one.Rogue == rogue) SyncRecorder.StrikeOnlyHere(one.Key);
        }

        // The game rolls how these lie, and it makes no difference: round bursts of lightning.
        private static bool LiesAnyWay(Attack attack)
        {
            var parent = attack.transform.parent;
            return attack.GetComponentInParent<LightningFistBasic>() != null || attack.GetComponentInParent<RandomRotation>() != null
                || parent != null && parent.name.StartsWith("LightningBurst", System.StringComparison.Ordinal);
        }

        /// <summary>
        /// A shot that goes on from the one it touches is about to touch somebody, maybe before it was looked at. So is a ball of fire, which grows to one and
        /// a half as it bursts: that is not how large it was thrown (moments-random 2026-12-28_12-35-13, 114.0 s).
        /// </summary>
        internal static void Touches(Projectile shot)
        {
            for (int i = 0; i < _seen.Count; i++)
            {
                if (!ReferenceEquals(_seen[i].Shot, shot) || StillAims(shot)) continue;
                var one = _seen[i];
                one.Launch.Touches(WayOf(shot));
                if (one.TouchedAt == 0f) one.TouchedAt = one.At.TransformVector(Vector3.up).magnitude;
                _seen[i] = one;
            }
        }

        // What a shot does when it meets a wall, a shield, another shot or somebody. Each of these can give it another way, and that comes between the two looks on one screen and
        // before or after them on the other: an arrow that a shield threw back (attack-meets-2 2026-12-29_13-33-33, 165.5 s), vacuum shots at a wall, claymores and erasers that
        // struck. PatchCheck (Turning.cs) knows every method of the game that turns a shot, and fails for one that is neither here nor in coverage/turning.tsv.
        internal static readonly string[] Turning = { "HandleCollision", "HandleWallCollision", "HandleProjectileCollision", "OnTargetHit", "OnReflect", "PlayImpact", "Detonate" };

        internal static void AddTo(PatchQueue queue, Harmony harmony)
        {
            foreach (var each in AccessTools.GetTypesFromAssembly(typeof(Projectile).Assembly).Where(typeof(Projectile).IsAssignableFrom))
            {
                var turning = AccessTools.GetDeclaredMethods(each).Where(m => Array.IndexOf(Turning, m.Name) >= 0 && !m.IsStatic && !m.IsAbstract && !m.IsGenericMethod).ToList();
                if (turning.Count == 0) continue;
                queue.Add($"recorder: {each.Name} meets something", () =>
                {
                    foreach (var method in turning) harmony.Patch(method, prefix: new HarmonyMethod(typeof(TurnRecorder), nameof(Meets)), postfix: new HarmonyMethod(typeof(TurnRecorder), nameof(HasMet)));
                });
            }
            queue.Add("recorder: shots that a magnetic sphere bends", () => harmony.Patch(AccessTools.DeclaredMethod(typeof(MagSphere), "HandleBiasMoveVector"),
                prefix: new HarmonyMethod(typeof(TurnRecorder), nameof(Bends)), postfix: new HarmonyMethod(typeof(TurnRecorder), nameof(HasBent))));
            queue.Add("recorder: Sonic Booms, before they are steered", () =>
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseSonicBoom), "CreateSonicBoom"), postfix: new HarmonyMethod(typeof(TurnRecorder), nameof(BoomThrown))));
            queue.Add("recorder: small Chaos Balls, before they set off after somebody", () =>
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBall), "InitHoming"), postfix: new HarmonyMethod(typeof(TurnRecorder), nameof(SentOff))));
            queue.Add("recorder: a Fire Blast that is steered", () =>
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFireBlastState), "ConcludeSkill"), prefix: new HarmonyMethod(typeof(TurnRecorder), nameof(BlastSteered))));
        }

        private static void Meets(Projectile __instance, out Vector2 __state) => __state = WayOf(__instance);

        private static void Bends(Collider2D __0, out KeyValuePair<Projectile?, Vector2> __state)
        {
            var shot = __0 != null && __0.transform.parent != null ? __0.transform.parent.GetComponent<Projectile>() : null;
            __state = new KeyValuePair<Projectile?, Vector2>(shot, shot != null ? shot.moveVector : Vector2.zero);
        }

        private static void HasBent(KeyValuePair<Projectile?, Vector2> __state)
        {
            if (__state.Key != null) HasMet(__state.Key, __state.Value);
        }

        // Only if that turned it: many touches do nothing.
        private static void HasMet(Projectile __instance, Vector2 __state)
        {
            if (WayOf(__instance) == __state || StillAims(__instance)) return;
            for (int i = 0; i < _seen.Count; i++)
                if (ReferenceEquals(_seen[i].Shot, __instance))
                {
                    var one = _seen[i];
                    if (__state == Vector2.zero) one.Launch.SentByWhatItMet();
                    else one.Launch.Touches(__state);
                    _seen[i] = one;
                }
        }

        private static readonly AccessTools.FieldRef<Player.UseSonicBoom, Projectile> Newest = AccessTools.FieldRefAccess<Player.UseSonicBoom, Projectile>("currentSB");
        private static readonly Dictionary<Projectile, Vector2> _thrown = new Dictionary<Projectile, Vector2>(); // new ones, which the game announces only in the next frame
        private static readonly AccessTools.FieldRef<Player.UseFireBlastState, FireBlast> Blast = AccessTools.FieldRefAccess<Player.UseFireBlastState, FireBlast>("currentFB");

        private static void BoomThrown(Player.UseSonicBoom __instance)
        {
            var boom = Newest(__instance);
            if (boom == null || !SyncRecorder.On) return;
            for (int i = _seen.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_seen[i].Shot, boom)) continue;
                var one = _seen[i];
                one.Launch.Thrown(boom.moveVector);
                _seen[i] = one;
                return;
            }
            _thrown[boom] = boom.moveVector;
        }

        // Only the looks begin anew: of one that is written down already nothing is left here, and one that waited in the hand keeps its size (Told).
        private static void SentOff(Projectile __instance)
        {
            for (int i = 0; i < _seen.Count; i++)
            {
                if (!ReferenceEquals(_seen[i].Shot, __instance)) continue;
                var one = _seen[i];
                if (one.Launch.SentOff(__instance.moveVector)) one.Looked = false;
                _seen[i] = one;
            }
        }

        private static void BlastSteered(Player.UseFireBlastState __instance)
        {
            var blast = Blast(__instance);
            if (blast == null) return;
            for (int i = 0; i < _seen.Count; i++)
                if (_seen[i].Shot is null && _seen[i].At != null && _seen[i].At.IsChildOf(blast.transform)) Steer(i);
        }

        private static void Steer(int which)
        {
            var one = _seen[which];
            one.Launch.Steered();
            _seen[which] = one;
        }

        // The lances of the ice boss hang around him for a second and turn after the wizard in every frame. What counts is the way they fly in the end. The wizards
        // were moved between the look on the host and the one on the guest: 130 degrees apart, and all three flew the same way (ground-aims 2026-12-29_01-55-39,
        // 135.6 s). The other shots of enemies that hang first are given their way once, not turned in every frame.
        private static readonly AccessTools.FieldRef<ShockDragon, Vector2> AimOf = AccessTools.FieldRefAccess<ShockDragon, Vector2>("initMoveVector");
        private static readonly AccessTools.FieldRef<ShockDragon, bool> HasArrived = AccessTools.FieldRefAccess<ShockDragon, bool>("arcCompleted");

        // A Shock Dragon flies in arcs: only its first step bends the aim to the way that it flies, by some 40 degrees. One that the host's word sets at a wall before that step never takes one, so it has
        // no way at all, and what was written down was its aim: 40 degrees beside the host's, while both rose and struck at the same place (moments-random 2026-12-31_20-12-31, 80.1 s).
        private static Vector2 WayOf(Projectile shot) =>
            shot is ShockDragon dragon && HasArrived(dragon) && dragon.moveVector == AimOf(dragon) ? Vector2.zero : (Vector2)shot.moveVector;

        private static bool StillAims(Projectile shot) => shot is IceLance && shot.moveSpeed == 0f && shot.parentEntity is IceBoss;

        private static void Add(Seen one)
        {
            one.Frame = Time.frameCount;
            _seen.Add(one);
        }

        // A blow that ended it turned the body too: 140 degrees on one screen, 40 on the others, one the mirror image of the other (playthrough-loop
        // 2026-12-28_09-57-30, 1275.8 s). And a lunge is turned as it leaps off. As it winds up it still has the turn of the attack before, which nobody
        // sees (2026-12-28_10-42-21, 2009.4 s: 54 degrees).
        private static bool StillStrikes(ref Seen one)
        {
            var state = one.Of!.fsm?.currentState;
            if (one.During == null) one.During = state;
            if (state != null && state != one.During && EnemyTrack.Interrupts(state.name)) return false;
            if (state == one.During && state is Enemy.LungeState lunge && !Lunges(lunge))
            {
                one.Frame = Time.frameCount;
                one.SinceSec = null;
            }
            return true;
        }

        /// <summary>Once per frame, after the game.</summary>
        internal static void Tick()
        {
            int kept = 0;
            for (int i = 0; i < _seen.Count; i++)
            {
                var one = _seen[i];
                if (one.At == null || !one.At.gameObject.activeInHierarchy) continue; // over already
                // A line is only switched off. One that a blow ended in the frame in which it began has never been aimed, and still had the way of the attack before
                // (playthrough-earth 2026-12-28_08-22-17, 223.0 s, and -loop 07-58-39, 1260.9 s).
                if (one.Line != null && !IsShown(one.Line)) continue;
                if (one.Of != null && !StillStrikes(ref one)) continue;
                if (one.Shot != null && StillAims(one.Shot))
                {
                    one.Frame = Time.frameCount;
                    _seen[kept++] = one;
                    continue;
                }
                one.SinceSec ??= Time.time;
                bool settled = one.Shot != null || one.Line != null || Time.time - one.SinceSec >= LaunchWay.SettledAfterSec;
                if (one.Frame < Time.frameCount && settled && (!one.Looked || Time.fixedTime > one.LookedAt))
                {
                    Vector2 up = one.At.TransformVector(Vector3.up); // mirrored too, if the body is
                    Vector2 way = one.Shot != null ? WayOf(one.Shot) : one.Line != null ? one.Line.aimVector : up;
                    float size = one.TouchedAt > 0f ? one.TouchedAt : up.magnitude;
                    float sec = Time.fixedTime - one.LookedAt;
                    bool still = one.Launch.Look(ref way, sec);
                    if (one.Looked && !one.Launch.JustSent)
                    {
                        string turned = one.OnlySize || !still ? Unsaid
                            : RecordWriter.Int(Mathf.RoundToInt(Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg));
                        if (one.Told != null && one.Launch.Waits)
                        {
                            one.LookedAt = Time.fixedTime;
                            _seen[kept++] = one;
                            continue;
                        }
                        if (one.Told != null && one.Launch.Unsent) continue; // something sent it off
#if DEBUG
                        if (one.Shot != null && turned == Unsaid && !one.Launch.Unsent) WentOnTurning++;
#endif
                        string large = one.Told ?? (one.Line != null || Mathf.Abs(size - one.Size) > StillPart * LaunchWay.StillWithin(sec) * size ? Unsaid : RecordWriter.Num(size));
                        if (turned != Unsaid || large != Unsaid) SyncRecorder.Turned(one.Key, turned, large, one.Launch.Unsent ? "unsent" : one.Launch.Cut ? "cut" : null);
                        if (one.Shot == null || !one.Launch.Waits) continue;
                        one.Told = large;
                        one.LookedAt = Time.fixedTime;
                        _seen[kept++] = one;
                        continue;
                    }
                    one.Looked = true;
                    one.LookedAt = Time.fixedTime;
                    one.Size = size;
                    one.Frame = Time.frameCount;
                }
                _seen[kept++] = one;
            }
            _seen.RemoveRange(kept, _seen.Count - kept);
        }
    }
}
