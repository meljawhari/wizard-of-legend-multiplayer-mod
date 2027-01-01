using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The ball of Thunder Fan's ultimate shoots a bolt every 0.125 s and ends after a fixed flight, just as the next one is
    // due: whether that still flew was a matter of a frame (spells-lightning of 2026-12-27, 138.2 s: 14 on the host, 13 on the guest).
    // Now it does. After a flight that a wall ends it can still differ, so the host says how many there were.
    // A guest's bolts too many go out, and those missing are shot, from where its ball ended if that is over already.
    // A bolt that meets a wall while the ball is still there sends lightning back to it, which hurts. That too was a matter of a frame: the
    // guest's ball was over 14 ms before such a bolt was, the host's in the same frame (spells-lightning 2026-12-28_08-04-12, 300.7 s). So the host says
    // which of them did, and a guest's that did not sends it too.
    // With the ball still there the lightning also needs a free line to it. A corner of the wall lay on that line: the host's bolt sent none, the guest's did, with the ball 0.06 units
    // further back (spells-lightning 2026-12-29_22-27-16, 136.8 s). Where that is in doubt (FanCount.IsInDoubt) a guest's sends none by itself, and the host says at once that its own did.
    // Not for the sixteen that the ball shoots at once as it begins and ends: they have no number.
    [ModFeature]
    internal static class FanShots
    {
        private sealed class Fan
        {
            public ThunderFanBall Ball = null!;
            public int Caster;
            public ushort Cast;
            public FanCount Count = null!;
            public readonly List<Projectile> Bolts = new List<Projectile>();
            public float LastAt;
            // Of the ball as it ended here, for bolts that are still missing.
            public Vector2 Place, Way;
            public int Index, Places;
            public Entity? Wizard;
            public GameObject? Object;
            public AttackInfo Info = null!;
            public int OverIn; // host: the frame
        }

        private const float WaitSec = 1f; // the host's ball can be over before the guest's exists: it met a wall at once
        private static readonly List<Fan> _fans = new List<Fan>(); // oldest first
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(WaitSec);

        private static readonly AccessTools.FieldRef<ThunderFanBall, int> Index = AccessTools.FieldRefAccess<ThunderFanBall, int>("shootIndex");
        private static readonly AccessTools.FieldRef<ThunderFanBall, int> Places = AccessTools.FieldRefAccess<ThunderFanBall, int>("shootPositions");
        private static readonly AccessTools.FieldRef<ThunderFanBall, ThunderFanProjectile> Bolt = AccessTools.FieldRefAccess<ThunderFanBall, ThunderFanProjectile>("currentFP");
        private static readonly AccessTools.FieldRef<ThunderFanBall, ChaosQuickStopwatch> Clock = AccessTools.FieldRefAccess<ThunderFanBall, ChaosQuickStopwatch>("shootStopwatch");
        private static readonly AccessTools.FieldRef<ThunderFanBall, AttackInfo> Info = AccessTools.FieldRefAccess<ThunderFanBall, AttackInfo>("shootAtkInfo");
        private static readonly AccessTools.FieldRef<ThunderFanProjectile, LightningStream?> Stream = AccessTools.FieldRefAccess<ThunderFanProjectile, LightningStream?>("currentLS");
        private static readonly AccessTools.FieldRef<ThunderFanProjectile, Transform> Back = AccessTools.FieldRefAccess<ThunderFanProjectile, Transform>("empTrans");
        private static readonly AccessTools.FieldRef<ThunderFanProjectile, Vector2> EndedAt = AccessTools.FieldRefAccess<ThunderFanProjectile, Vector2>("currentPosition");
        private const float StaysSec = 3f; // longer than any bolt flies on
        private const int StreamLevel = 2; // ThunderFanProjectile.ResetProjectile

        private static readonly System.Reflection.MethodInfo ShootOne = AccessTools.DeclaredMethod(typeof(ThunderFanBall), "ShootThunderFan");

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "balls of Thunder Fan", Tick);

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(FanShots), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanBall), "Start"), postfix: Own(nameof(Started)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanBall), "FixedUpdate"), prefix: Own(nameof(Before)), postfix: Own(nameof(After)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanBall), "ResetProjectile"), prefix: Own(nameof(Ends)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanProjectile), "ResetProjectile"), prefix: Own(nameof(BoltEnds)), postfix: Own(nameof(BoltHasEnded)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _fans.Clear();
            _early.Clear();
        }

        private static void Started(ThunderFanBall __instance)
        {
            int caster = NetManager.SessionActive ? TargetCaughtSync.CasterOf(__instance) : -1;
            if (caster < 0 || caster >= NetManager.MaxSlots) return;
            _fans.RemoveAll(f => f.Ball == null && !f.Count.Over || f.Count.IsForgotten(Time.time));
            _early.Show(Time.time, word => false); // those that waited too long go, this ball is not theirs
            var arcana = System.Array.Find(GameController.playerScripts[caster].assignedSkills, skill => skill is Player.UseThunderFan);
            ushort cast = arcana == null ? (ushort)0 : AttackDice.CastNumber(arcana);
            _fans.Add(new Fan { Ball = __instance, Caster = caster, Cast = cast, Count = new FanCount(caster, cast) });
            _early.Show(Time.time, Take);
        }

        private static Fan? Of(ThunderFanBall ball) => _fans.Find(f => ReferenceEquals(f.Ball, ball));

        private static void Before(ThunderFanBall __instance, out int __state) => __state = Index(__instance);

        private static void After(ThunderFanBall __instance, int __state)
        {
            // The last of all ends the ball in this same call, and Ends has counted it.
            if (Index(__instance) == __state || !(Of(__instance) is Fan fan) || fan.Count.Over) return;
            Note(fan);
        }

        private static void BoltEnds(ThunderFanProjectile __instance, out KeyValuePair<Fan, int>? __state)
        {
            __state = null;
            if (_fans.Count == 0 || Back(__instance) == null) return;
            var fan = _fans.Find(f => f.Ball != null && ReferenceEquals(Back(__instance), f.Ball.transform));
            int bolt = fan == null ? -1 : fan.Bolts.IndexOf(__instance);
            if (bolt < 0) return;
            bool told = !NetManager.IsHost && fan!.Count.HostStreamed(bolt);
            if (!told && !IsInDoubt(__instance.transform.position, fan!.Ball)) return;
            if (NetManager.IsHost || told) __state = new KeyValuePair<Fan, int>(fan!, bolt);
            else Back(__instance) = null!; // as if there were no ball any more
        }

        private static void BoltHasEnded(ThunderFanProjectile __instance, KeyValuePair<Fan, int>? __state)
        {
            if (__state == null) return;
            var fan = __state.Value.Key;
            if (!NetManager.IsHost)
            {
                if (!HasStreamed(__instance)) StreamLate(__instance, fan.Ball.transform.position);
                return;
            }
            if (!HasStreamed(__instance)) return;
            NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                { Caster = (byte)fan.Caster, Kind = ShotTarget.FanStream, Cast = fan.Cast, Index = (byte)__state.Value.Value, Target = (byte)fan.Caster }));
        }

        private static bool IsInDoubt(Vector2 from, ThunderFanBall ball)
        {
            float aside = NetManager.IsHost ? FanCount.HostAside : FanCount.GuestAside;
            Vector2 to = ball.transform.position, off = aside * ball.moveVector.normalized;
            bool Free(Vector2 there) => Entity.HasLineOfSight(from, there, FanCount.Reach, ChaosCollisions.layerUpperWallAndObst, false);
            return FanCount.IsInDoubt(Vector2.Distance(from, to), aside, Free(to), Free(to + off), Free(to - off));
        }

        /// <summary>Guest: a bolt of the host's, of which that was in doubt, has sent lightning back.</summary>
        internal static void HostsBoltStreamed(ShotTarget word)
        {
            if (!TakeStream(word)) _early.Add(word, Time.time);
        }

        private static bool TakeStream(ShotTarget word)
        {
            var count = FanCount.Meant(_fans.ConvertAll(f => f.Count), word.Caster, word.Cast, Time.time);
            if (count == null) return false;
            count.HostStreams(word.Index);
            var fan = _fans.Find(f => f.Count == count);
            // One that is still in the air sends it by itself. After the end of the ball SendBack looks once more.
            if (!LoadingScreen.loading && word.Index < fan.Bolts.Count && fan.Bolts[word.Index] is ThunderFanProjectile bolt && !HasStreamed(bolt) && (bolt == null || !bolt.gameObject.activeInHierarchy))
                StreamLate(bolt!, fan.Ball != null ? (Vector2)fan.Ball.transform.position : fan.Place);
            return true;
        }

        private static void Note(Fan fan)
        {
            fan.Count.Shoots();
            fan.Bolts.Add(Bolt(fan.Ball));
            fan.LastAt = Time.time;
        }

        private static void Ends(ThunderFanBall __instance)
        {
            if (LoadingScreen.loading || !(Of(__instance) is Fan fan) || fan.Count.Over) return;
            fan.Count.Ends(Time.time);
            if (Index(__instance) > fan.Count.Here) Note(fan);
            if (fan.Count.OneMore(Time.time - fan.LastAt, !NetManager.IsHost))
            {
                // As in ThunderFanBall.FixedUpdate.
                int index = ++Index(__instance);
                ShootOne.Invoke(__instance, new object[] { Globals.GetRotatedCircleVector(Places(__instance), index, -__instance.moveVector) });
                Note(fan);
            }
            fan.Place = __instance.transform.position;
            fan.Way = -__instance.moveVector;
            fan.Index = Index(__instance);
            fan.Places = Places(__instance);
            fan.Wizard = __instance.parentEntity;
            fan.Object = __instance.parentObject;
            fan.Info = Info(__instance);
            // The flight can end at the beginning of FixedUpdate, which would then shoot one more.
            Clock(__instance).IsRunning = true;
            fan.OverIn = Time.frameCount;
            if (!NetManager.IsHost && fan.Count.IsTold) Settle(fan);
        }

        // Host: a bolt that ends later in the same frame still finds the ball there.
        private static void Tick()
        {
            if (!NetManager.IsHost) return;
            for (int i = _fans.Count - 1; i >= 0; i--)
            {
                var fan = _fans[i];
                if (!fan.Count.Over || fan.OverIn == Time.frameCount) continue;
                _fans.RemoveAt(i);
                int streams = 0;
                for (int bolt = 0; bolt < fan.Bolts.Count; bolt++)
                    if (HasStreamed(fan.Bolts[bolt])) streams = FanCount.WithStream(streams, bolt);
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                    { Caster = (byte)fan.Caster, Kind = ShotTarget.FanOver, Cast = fan.Cast, Index = (byte)fan.Count.Here, Target = (byte)fan.Caster, Streams = streams }));
            }
        }

        // Also of one that is gone by now.
        internal static bool HasStreamed(Projectile bolt) => bolt is ThunderFanProjectile one && !ReferenceEquals(Stream(one), null);

        /// <summary>Guest: the host's ball has ended.</summary>
        internal static void HostsBallOver(ShotTarget word)
        {
            if (!Take(word)) _early.Add(word, Time.time);
        }

        private static bool Take(ShotTarget word)
        {
            if (word.Kind == ShotTarget.FanStream) return TakeStream(word);
            var count = FanCount.Meant(_fans.ConvertAll(f => f.Count), word.Caster, word.Cast, Time.time);
            if (count == null) return false;
            count.HostHad(word.Index, word.Streams);
            if (count.Over) Settle(_fans.Find(f => f.Count == count));
            return true;
        }

        // Both balls are over, and the host's word is here.
        private static void Settle(Fan fan)
        {
            _fans.Remove(fan);
            int missing = fan.Count.Missing, more = fan.Count.TooMany;
            if (missing > 0 && !LoadingScreen.loading && fan.Wizard != null)
            {
                for (int i = 0; i < missing; i++) ShootLate(fan);
                Plugin.Log.LogInfo($"[Shots] P{fan.Caster}: {missing} more bolt(s) of Thunder Fan, the host's ball shot more");
            }
            if (!LoadingScreen.loading) SendBack(fan, fan.Bolts.Count - more);
            if (more == 0) return;
            foreach (var bolt in fan.Bolts.GetRange(fan.Bolts.Count - more, more))
                HostsWord.GoOut(bolt, fan.Caster, Diagnostics.SyncRecorder.OnClock(Time.time - fan.LastAt));
            Plugin.Log.LogInfo($"[Shots] P{fan.Caster}: {more} bolt(s) of Thunder Fan go out, the host's ball shot fewer");
        }

        private static void SendBack(Fan fan, int bolts)
        {
            Transform? there = null;
            for (int i = 0; i < bolts; i++)
            {
                if (!fan.Count.HostStreamed(i) || !(fan.Bolts[i] is ThunderFanProjectile bolt) || HasStreamed(bolt)) continue;
                Plugin.Log.LogInfo($"[Shots] P{fan.Caster}: bolt {i + 1} of Thunder Fan sends lightning back to where its ball was, as the host's did");
                if (bolt == null || !bolt.gameObject.activeInHierarchy)
                {
                    StreamLate(bolt!, fan.Place);
                    continue;
                }
                // It has yet to end here. The game does it then, if there is something to send it to.
                if (there == null)
                {
                    there = new GameObject("WolMultiplayer.FanOver").transform;
                    there.position = fan.Place;
                    Object.Destroy(there.gameObject, StaysSec);
                }
                Back(bolt) = there;
            }
        }

        // As in ThunderFanProjectile.ResetProjectile. The bolt is gone, but what it was given can still be read.
        internal static void StreamLate(ThunderFanProjectile bolt, Vector2 to)
        {
            var info = bolt.attackBox.atkInfo;
            if (info == null) return;
            var stream = LightningStream.Create(EndedAt(bolt), to, info.skillCategory, info.skillID, StreamLevel, null, 1);
            stream.attack.SetAttackInfo(info.skillCategory, info.skillID, StreamLevel, info.isUltimate);
            Stream(bolt) = stream;
        }

        // As ThunderFanBall.ShootThunderFan does it, but the ball is gone.
        private static ThunderFanProjectile ShootLate(Fan fan)
        {
            Vector2 way = Globals.GetRotatedCircleVector(fan.Places, ++fan.Index, fan.Way);
            var bolt = Globals.ChaosInst<ThunderFanProjectile>(ThunderFanProjectile.Prefab, null, (Vector3)(fan.Place + way), null);
            bolt.parentEntity = fan.Wizard;
            bolt.parentObject = fan.Object;
            bolt.attackBox.SetAttackInfo(fan.Info, -1);
            bolt.moveVector = way;
            bolt.lerpSpeed = false;
            bolt.isEmpowered = true;
            return bolt;
        }
    }
}
