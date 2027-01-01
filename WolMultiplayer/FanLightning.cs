using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The bolts of the enhanced Thunder Fan send lightning back to their wizard, which hurts, if they end within 16 units of it with a free way between. Each screen asked that for its own
    // copy of the wizard, and beside a corner of a wall 0.2 units decide: four of seven bolts did on the host and two on its player's own screen (soak-versus-4p 2026-12-30_08-25-10, 420.1 s).
    // So the host says of each of its bolts that did, and a guest's does it too, at the word if it has ended already. Where it is in doubt a guest's does nothing by itself.
    // The ball of the signature does the same with its own bolts: FanShots.
    [ModFeature]
    internal static class FanLightning
    {
        private sealed class Fan
        {
            public Player.UseThunderFan Arcana = null!;
            public int Caster;
            public ushort Cast;
            public FanCount Count = null!; // for the host's word only
            public readonly ThunderFanProjectile?[] Bolts = new ThunderFanProjectile?[FanCount.Most];
        }

        private static readonly List<Fan> _fans = new List<Fan>(); // oldest first
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(1f);
        private static Fan? _throwing;
        private static int _next;

        private static readonly AccessTools.FieldRef<Player.UseThunderFan, bool> IsFirst = AccessTools.FieldRefAccess<Player.UseThunderFan, bool>("isFirstFan");
        private static readonly AccessTools.FieldRef<Player.UseThunderFan, ThunderFanProjectile> Bolt = AccessTools.FieldRefAccess<Player.UseThunderFan, ThunderFanProjectile>("currentFP");

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(FanLightning), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThunderFan), "ThrowFan"), prefix: Own(nameof(Throws)), finalizer: Own(nameof(HasThrown)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseThunderFan), "ThrowFanProjectile"), postfix: Own(nameof(Thrown)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderFanProjectile), "ResetProjectile"), prefix: Own(nameof(BoltEnds)), postfix: Own(nameof(BoltHasEnded)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _fans.Clear();
            _early.Clear();
            _throwing = null;
            _next = 0;
        }

        // Also called where wizards are made anew without a scene: an arena does so each round.
        private static void ForgetGone()
        {
            _fans.RemoveAll(f => GoneThings.IsGone(f.Arcana));
            if (_throwing != null && GoneThings.IsGone(_throwing.Arcana)) _throwing = null;
        }

        private static void Throws(Player.UseThunderFan __instance)
        {
            _throwing = null;
            _fans.RemoveAll(f => f.Count.IsForgotten(Time.time) || GoneThings.IsGone(f.Arcana));
            if (!NetManager.IsConnected || !__instance.IsEmpowered || __instance.parent == null) return;
            int caster = __instance.parent.playerID;
            if (caster < 0 || caster >= NetManager.MaxSlots) return;
            ushort cast = AttackDice.CastNumber(__instance);
            // Another cast that has the same number, as every one has that no button made: what the host said of the bolts before is not for these.
            if (IsFirst(__instance)) _fans.RemoveAll(f => f.Caster == caster && f.Cast == cast && !ReferenceEquals(f.Bolts[0], null));
            _throwing = _fans.Find(f => f.Caster == caster && f.Cast == cast);
            if (_throwing == null)
            {
                _throwing = new Fan { Arcana = __instance, Caster = caster, Cast = cast, Count = new FanCount(caster, cast) };
                _fans.Add(_throwing);
            }
            _throwing.Count.Ends(Time.time); // it is kept for a while from here
            _next = FanCount.FirstOf(IsFirst(__instance));
        }

        private static void Thrown(Player.UseThunderFan __instance)
        {
            if (NetManager.IsConnected && _throwing != null && _next < FanCount.Most) _throwing.Bolts[_next++] = Bolt(__instance);
        }

        private static void HasThrown()
        {
            if (_throwing == null) return;
            _throwing = null;
            _early.Show(Time.time, Take);
        }

        private static bool Find(ThunderFanProjectile bolt, out Fan fan, out int index)
        {
            for (int i = _fans.Count - 1; i >= 0; i--)
            {
                fan = _fans[i];
                index = System.Array.FindIndex(fan.Bolts, one => ReferenceEquals(one, bolt));
                if (index >= 0) return true;
            }
            fan = null!;
            index = -1;
            return false;
        }

        private static void BoltEnds(ThunderFanProjectile __instance)
        {
            if (_fans.Count == 0 || NetManager.IsHost || !NetManager.IsConnected || !__instance.isEmpowered || __instance.empTrans == null || !Find(__instance, out var fan, out int index)) return;
            if (!fan.Count.HostStreamed(index) && IsInDoubt(__instance.transform.position, __instance.empTrans.position)) __instance.empTrans = null; // as if there were no wizard any more
        }

        private static void BoltHasEnded(ThunderFanProjectile __instance)
        {
            if (_fans.Count == 0 || !NetManager.IsConnected || !__instance.isEmpowered || !Find(__instance, out var fan, out int index)) return;
            bool streamed = FanShots.HasStreamed(__instance);
            if (!NetManager.IsHost)
            {
                if (!streamed && fan.Count.HostStreamed(index)) Late(fan, __instance);
            }
            else if (streamed)
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                    { Caster = (byte)fan.Caster, Kind = ShotTarget.FanBack, Cast = fan.Cast, Index = (byte)index, Target = (byte)fan.Caster }));
        }

        // The wizard can be a little further to any side on the other screen.
        private static bool IsInDoubt(Vector2 from, Vector2 to)
        {
            const float aside = FanCount.GuestAside;
            bool Free(Vector2 off) => Entity.HasLineOfSight(from, to + aside * off, FanCount.Reach, ChaosCollisions.layerUpperWallAndObst, false);
            float distance = Vector2.Distance(from, to);
            bool free = Free(Vector2.zero);
            return FanCount.IsInDoubt(distance, aside, free, Free(Vector2.left), Free(Vector2.right)) || FanCount.IsInDoubt(distance, aside, free, Free(Vector2.up), Free(Vector2.down));
        }

        /// <summary>Guest: a bolt of the host's has sent lightning back to its wizard.</summary>
        internal static void HostsBoltStreamed(ShotTarget word)
        {
            if (!Take(word)) _early.Add(word, Time.time);
        }

        private static bool Take(ShotTarget word)
        {
            var count = FanCount.Meant(_fans.ConvertAll(f => f.Count), word.Caster, word.Cast, Time.time);
            if (count == null) return false;
            count.HostStreams(word.Index);
            var fan = _fans.Find(f => f.Count == count);
            // One that still flies, or is yet to be thrown, does it as it ends.
            if (!LoadingScreen.loading && word.Index < fan.Bolts.Length && fan.Bolts[word.Index] is ThunderFanProjectile bolt && bolt.isEmpowered && !FanShots.HasStreamed(bolt)
                && (bolt == null || !bolt.gameObject.activeInHierarchy)) Late(fan, bolt!);
            return true;
        }

        private static void Late(Fan fan, ThunderFanProjectile bolt)
        {
            if (fan.Arcana.parent == null || fan.Arcana.parent.attackOriginTrans == null) return;
            FanShots.StreamLate(bolt, fan.Arcana.parent.attackOriginTrans.position);
            ThrottledLog.Info("fan-lightning", $"[Shots] P{fan.Caster}: a bolt of Thunder Fan sends lightning back, as the host's did", burst: 5);
        }
    }
}
