using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The two clones of the Chaos Clone Dash dash three times: to where their wizard is just then, or along with it, to a place 2.5 units in front of it. Close to that place a
    // step is another way altogether: one stood under two units from it and 0.4 units elsewhere than the host's, and went 24 degrees beside, 3.9 units at the
    // portal in which it vanishes (spells-chaos 2026-12-29_01-36-17, 20.1 s). So the host says of each dash where it began and which way it goes, and a guest's goes on from there. The damage is the host's.
    [ModFeature]
    internal static class CloneDashes
    {
        private const float WordSec = 1f;     // the host's word for a dash that has not begun here yet waits this long
        private const float BesideWall = 0.6f;
        private const float AtTheCoin = 2f;   // it is told of up to a tenth of a second later

        private sealed class Clone
        {
            public ChaosClone It = null!;
            public byte Caster, Index;
            public ushort Cast;
            public Vector2 From; // where its last dash began
        }

        private static readonly List<Clone> _all = new List<Clone>();
        private static readonly EarlyNews<ShotTarget> _early = new EarlyNews<ShotTarget>(WordSec, 32);
        private static Player.ChaosCloneDash? _now; // the arcana that makes one right now
        private static readonly HunterNumbers[] _numbers = NewNumbers();

        private static readonly AccessTools.FieldRef<ChaosClone, int> Dashes = AccessTools.FieldRefAccess<ChaosClone, int>("dashCounter");
        private static readonly AccessTools.FieldRef<ChaosClone, Vector2> Way = AccessTools.FieldRefAccess<ChaosClone, Vector2>("moveVector");
        private static readonly AccessTools.FieldRef<ChaosClone, Movement> Moves = AccessTools.FieldRefAccess<ChaosClone, Movement>("movement");

        private static HunterNumbers[] NewNumbers()
        {
            var all = new HunterNumbers[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new HunterNumbers();
            return all;
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(CloneDashes), name);
            GoneThings.Sweep(_all, clone => clone.It == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ChaosCloneDash), "CreateClone"), prefix: Own(nameof(Makes)), finalizer: Own(nameof(HasMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone), "Initialize"), postfix: Own(nameof(Made)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosClone.CloneDashState), "OnEnter"), postfix: Own(nameof(Begins)));
        }

        /// <summary>A cast begins under the name of one that never was: its first one is the first again.</summary>
        internal static void NamedAgain(int slot) => _numbers[slot].Forget();

        private static void OnSessionEnd()
        {
            _all.Clear();
            _early.Clear();
            _now = null;
            foreach (var numbers in _numbers) numbers.Forget();
        }

        private static void Makes(Player.ChaosCloneDash __instance) => _now = __instance;
        private static void HasMade() => _now = null;

        private static void Made(ChaosClone __instance)
        {
            if (_now == null || !NetManager.SessionActive) return;
            int caster = _now.parent.playerID;
            if (caster < 0 || caster >= NetManager.MaxSlots) return;
            _all.RemoveAll(c => c.It == null);
            ushort cast = AttackDice.CastNumber(_now);
            _all.Add(new Clone { It = __instance, Caster = (byte)caster, Cast = cast, Index = _numbers[caster].Next(cast) });
        }

        private static void Begins(ChaosClone.CloneDashState __instance)
        {
            if (_all.Count == 0 || !NetManager.SessionActive) return;
            var it = __instance.parent;
            var clone = _all.Find(c => ReferenceEquals(c.It, it));
            if (clone == null) return;
            clone.From = it.transform.position;
            byte round = (byte)Dashes(it);
            if (NetManager.IsHost)
            {
                Vector2 way = Way(it);
                NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                {
                    Caster = clone.Caster, Kind = ShotTarget.Clone, Index = clone.Index, Cast = clone.Cast, Round = round, Target = clone.Caster,
                    X = clone.From.x, Y = clone.From.y, Way = SharedRun.Way(way.x, way.y)
                }));
                return;
            }
            if (_early.TryTake(Time.time, word => word.Round == round && word.IsAbout(clone.Caster, clone.Cast, clone.Index), out var told)) Follow(clone, told);
        }

        /// <summary>Guest: a dash of the host's clone.</summary>
        internal static void Show(ShotTarget word)
        {
            var clone = _all.FindLast(c => c.It != null && word.IsAbout(c.Caster, c.Cast, c.Index));
            int due = clone == null ? 1 : ShotTargetWire.Due(Dashes(clone.It), word.Round);
            if (due > 0) _early.AddForgettingOldest(word, Time.time);
            else if (due == 0) Follow(clone!, word);
        }

        /// <summary>Guest: where a coin goes that this wizard takes: to its clone, if one is there and the wizard is not.</summary>
        internal static Vector3 TakesAt(Player wizard, Vector3 item)
        {
            Vector3 at = wizard.transform.position;
            float best = Mathf.Min(AtTheCoin, Vector2.Distance(at, item));
            foreach (var clone in _all)
            {
                if (clone.It == null || clone.Caster != wizard.playerID) continue;
                float far = Vector2.Distance(clone.It.transform.position, item);
                if (far >= best) continue;
                best = far;
                at = clone.It.transform.position;
            }
            return at;
        }

        /// <summary>This place is at a clone of that wizard rather than at itself.</summary>
        internal static bool IsAtClone(Player wizard, Vector2 at)
        {
            float own = Vector2.Distance(wizard.transform.position, at);
            return _all.Exists(clone => clone.It != null && clone.Caster == wizard.playerID && Vector2.Distance(clone.It.transform.position, at) < own);
        }

        // What it has flown since then stays: it is a way of 7 units in a seventh of a second.
        private static void Follow(Clone clone, ShotTarget word)
        {
            var it = clone.It;
            Vector2 at = it.transform.position, way = Way(it), from = new Vector2(word.X, word.Y);
            if (way == Vector2.zero) return;
            ShotTargetWire.Follow(word, clone.From.x, clone.From.y, ref at.x, ref at.y, ref way.x, ref way.y);
            clone.From = from;
            // It has flown past a wall that stops the host's.
            var wall = Physics2D.Linecast(from, at, ChaosCollisions.layerAllWall);
            if (wall.collider != null) at = Vector2.MoveTowards(wall.point, from, BesideWall);
            it.transform.position = new Vector3(at.x, at.y, it.transform.position.z);
            var body = it.GetComponent<Rigidbody2D>();
            if (body != null) body.position = at;
            Way(it) = way;
            var movement = Moves(it);
            if (movement.moveVector != Vector2.zero) movement.moveVector = way;
        }
    }
}
