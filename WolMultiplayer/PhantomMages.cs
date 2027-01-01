using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The dash of the Phantom Mage leaves two mages where it begins, and a quarter of a second later they shoot two dozen fireballs. A wizard that runs as its
    // player dashes is up to 0.8 units elsewhere on another screen, and so were its mages: the balls struck and burst at other things, 3.4 units apart
    // (spells-chaos 2026-12-28_23-11-29, 23.9 s). So the host says where each mage stands and which way it shoots. A guest's goes there before it shoots;
    // one that has shot already stays.
    [ModFeature]
    internal static class PhantomMages
    {
        private const float WordSec = 1f; // the host's word for one that this screen has not made yet waits this long

        private sealed class Mage
        {
            public PhantomMage It = null!;
            public byte Caster, Index;
            public ushort Cast;
        }

        private static readonly List<Mage> _all = new List<Mage>();
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(WordSec, 32);
        private static Player.PhantomMageDash? _now; // the dash that begins right now
        private static byte _index;

        private static readonly AccessTools.FieldRef<PhantomMage, Vector2> Way = AccessTools.FieldRefAccess<PhantomMage, Vector2>("atkVec");
        private static readonly AccessTools.FieldRef<PhantomMage, bool> Shot = AccessTools.FieldRefAccess<PhantomMage, bool>("atkStarted");

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(PhantomMages), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.PhantomMageDash), "OnEnter"), prefix: Own(nameof(Begins)), finalizer: Own(nameof(HasBegun)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomMage), "Create"), postfix: Own(nameof(Made)));
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            _all.RemoveAll(m => m.It == null);
        }

        private static void OnSessionEnd()
        {
            _all.Clear();
            _early.Clear();
            _now = null;
            _index = 0;
        }

        private static void Begins(Player.PhantomMageDash __instance)
        {
            _now = __instance;
            _index = 0;
        }

        private static void HasBegun() => _now = null;

        private static void Made(PhantomMage __result)
        {
            if (_now == null || !NetManager.SessionActive) return;
            int caster = _now.parent.playerID;
            if (caster < 0 || caster >= NetManager.MaxSlots) return;
            _all.RemoveAll(m => m.It == null);
            // The number of the cast is known only now: the dash has begun it by itself.
            var mage = new Mage { It = __result, Caster = (byte)caster, Cast = AttackDice.CastNumber(_now), Index = _index++ };
            AttackDice.GiveFrom(_now, __result, mage.Index); // the host's fireballs end by their number (PropSync)
            if (NetManager.IsHost)
            {
                Vector2 at = __result.transform.position, way = Way(__result);
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                    { Caster = mage.Caster, Kind = ShotTarget.Mage, Index = mage.Index, Cast = mage.Cast, Target = mage.Caster, X = at.x, Y = at.y, Way = SharedRun.Way(way.x, way.y) }));
                return;
            }
            _all.Add(mage);
            if (_early.TryTake(Time.time, word => word.IsAbout(mage.Caster, mage.Cast, mage.Index), out var told)) Put(mage, told);
        }

        internal static void Show(ShotTarget word)
        {
            var mage = _all.FindLast(m => m.It != null && word.IsAbout(m.Caster, m.Cast, m.Index));
            if (mage == null) _early.AddForgettingOldest(word, Time.time);
            else Put(mage, word);
        }

        private static void Put(Mage mage, ShotTarget word)
        {
            var it = mage.It;
            if (Shot(it)) return;
            it.transform.position = new Vector3(word.X, word.Y, it.transform.position.z);
            if (it.rigidbody2D != null) it.rigidbody2D.position = new Vector2(word.X, word.Y);
            // The way is the player's own aim, the same everywhere but for its rounding here: only a way that is really another one is taken.
            Vector2 way = Way(it);
            float angle = word.Way * Mathf.PI / 128f;
            var hosts = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            if (Vector2.Angle(way, hosts) > 2f) Way(it) = hosts;
        }
    }
}
