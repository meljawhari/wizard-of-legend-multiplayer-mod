using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Arcana that fly until they touch somebody and then stay on that one. Every screen decided the touch by itself.
    //   Chaos Eraser shrinks an ordinary enemy to nothing and holds it where it is, and sends a second one on. In the sweep of
    //     2026-12-27 a grazing one touched only on the guest: that enemy was gone there for the rest of the run.
    //   Aqua Prison closes around its target. In spells-water 14-34-58 only the host's met a knight, so the guest saw no bubble.
    //   Ball Lightning stays on its target and strikes it again and again. Not seen apart; it works the same way.
    // So the host decides. A guest's stops where it touches and waits there for the host's word; without it, it flies on.
    // The last boss's erasers are AttackTouchSync's. Swords that stick (SwordTouchSync) are told apart by their number, stick at
    // once, and to walls too.
    [ModFeature]
    internal static class TargetCaughtSync
    {
        private const float Reach = 2f;      // how far the guest's may fly beside the place of the host's
        private const float WaitSec = 1f;    // the news can be here before the guest's has come so far
        private const int MostWaiting = 32;
        internal const string Wizard = "Player";

        private sealed class Kind
        {
            public readonly System.Type Type;
            public readonly System.Reflection.MethodInfo Catch;
            public readonly System.Func<Projectile, bool> HasCaught;
            public readonly System.Func<Projectile, Entity?, bool> MayTouch; // now, as far as the game goes
            public readonly SharedSearch<Object> Flying;

            public Kind(System.Type type, System.Func<Projectile, bool> hasCaught, System.Func<Projectile, Entity?, bool> mayTouch)
            {
                Type = type;
                Catch = AccessTools.DeclaredMethod(type, "OnTargetHit");
                HasCaught = hasCaught;
                MayTouch = mayTouch;
                Flying = new SharedSearch<Object>(() => Object.FindObjectsOfType(type));
            }
        }

        private struct Waiting
        {
            public TargetCaught Touch;
            public Entity? Target; // as the news came: an enemy that this very hit kills has no id any more a moment later
        }

        private struct Held
        {
            public Projectile Flying;
            public Entity Target;
            public float Until;
            public bool LetGo; // the host said nothing: it does not stop for this target again
#if DEBUG
            public bool Longer;
#endif
        }

        private static readonly EarlyNews<Waiting> _waiting = new EarlyNews<Waiting>(WaitSec, MostWaiting);
        private static readonly List<Held> _held = new List<Held>();
        private static readonly AccessTools.FieldRef<ChaosEraser, bool> Erases = AccessTools.FieldRefAccess<ChaosEraser, bool>("targetHit");
        private static readonly AccessTools.FieldRef<ChaosEraser, bool> Ends = AccessTools.FieldRefAccess<ChaosEraser, bool>("resetQueued");
        private static readonly AccessTools.FieldRef<ChaosEraser, Entity> Ignored = AccessTools.FieldRefAccess<ChaosEraser, Entity>("ignoreEntity");
        private static readonly AccessTools.FieldRef<AquaPrisonProjectile, bool> Imprisons = AccessTools.FieldRefAccess<AquaPrisonProjectile, bool>("targetHit");
        private static readonly AccessTools.FieldRef<BallLightning, bool> Strikes = AccessTools.FieldRefAccess<BallLightning, bool>("targetHit");
        private static readonly AccessTools.FieldRef<BallLightning, bool> Small = AccessTools.FieldRefAccess<BallLightning, bool>("isSecondary");

        // By Catcher. The rock is GripSync's.
        private static readonly Kind[] Kinds =
        {
            new Kind(typeof(ChaosEraser), p => Erases((ChaosEraser)p),
                (p, target) => !Ends((ChaosEraser)p) && (target == null || Ignored((ChaosEraser)p) != target)),
            new Kind(typeof(AquaPrisonProjectile), p => Imprisons((AquaPrisonProjectile)p), (p, target) => true),
            // Not while it is charged. The small ones that the big one calls to its target come from all sides at once: each screen's own.
            new Kind(typeof(BallLightning), p => Strikes((BallLightning)p), (p, target) => ((BallLightning)p).released && !Small((BallLightning)p)),
        };
        private static bool _applying;

        // A guest's eraser that has just ended without touching anybody. The host's may have done so at the very end of its flight.
        private struct Ended
        {
            public ChaosEraser Eraser;
            public Vector2 Way;
            public float Until;
        }
        private static readonly List<Ended> _ended = new List<Ended>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.TargetCaught, (from, data) =>
            {
                var touch = TargetCaughtWire.Read(data);
                if (touch.By == Catcher.Leap)
                {
                    LeapPlaces.Hear(touch);
                    return;
                }
                if (touch.By == Catcher.RogueStrikes || touch.By == Catcher.RogueStrikesAgain)
                {
                    RogueTurns.Hear(touch);
                    return;
                }
                if (touch.By == Catcher.Vacuum)
                {
                    VacuumLanes.Hear(touch);
                    return;
                }
                if (touch.By > Catcher.Rock)
                {
                    ArcanaMeets.Hear(touch);
                    return;
                }
                if (touch.By > Catcher.Ball)
                {
                    GripSync.Hear(touch);
                    return;
                }
#if DEBUG
                if (NewsAfterDeath && DeathIsToCome(touch))
                {
                    _heldBack.Add(touch);
                    return;
                }
#endif
                Hear(touch);
            });
            Pump.Add(651, "caught targets", Tick); // the news is delivered at 650
        }

        private static void Hear(TargetCaught touch)
        {
#if DEBUG
            if (touch.Target == TargetCaught.Enemy && !DeathIsToCome(touch)) AfterDeath++;
#endif
            _waiting.Add(new Waiting { Touch = touch, Target = TargetOf(touch) }, Time.time);
            Kinds[(int)touch.By].Flying.Soon();
        }

#if DEBUG
        private static bool DeathIsToCome(TargetCaught touch) => touch.Target == TargetCaught.Enemy && EnemyStateSync.EntityOf(touch.EnemyId) != null;
#endif

        private static void Patch(Harmony h)
        {
            foreach (var kind in Kinds)
            {
                h.Patch(kind.Catch,
                    prefix: new HarmonyMethod(typeof(TargetCaughtSync), nameof(MayCatch)),
                    postfix: new HarmonyMethod(typeof(TargetCaughtSync), nameof(Caught)));
                h.Patch(AccessTools.DeclaredMethod(kind.Type, "ResetProjectile"),
                    prefix: new HarmonyMethod(typeof(TargetCaughtSync), nameof(MayEnd)));
            }
        }

        private static void OnSceneLoaded(string scene) => Clear();

        private static void OnSessionEnd()
        {
            foreach (var held in _held) FlyOn(held);
            Clear();
#if DEBUG
            AfterDeath = 0;
            StoodLonger = 0;
#endif
        }

        private static void Clear()
        {
            _waiting.Clear();
            _held.Clear();
            _ended.Clear();
#if DEBUG
            _heldBack.Clear();
#endif
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static int KindOf(Projectile flying) => System.Array.FindIndex(Kinds, kind => kind.Type == flying.GetType());

        /// <summary>An eraser or prison that has caught somebody, and works there from then on. A ball lightning: PropSync.Catches, which knows the small ones.</summary>
        internal static bool HasCaught(Projectile shot) => shot is ChaosEraser eraser && Erases(eraser) || shot is AquaPrisonProjectile prison && Imprisons(prison);

        // The number of the wizard who cast it, or -1.
        internal static int CasterOf(Projectile flying)
        {
            string? category = flying.attackBox != null ? flying.attackBox.atkInfo?.skillCategory : null;
            return category != null && category.StartsWith(Wizard, System.StringComparison.Ordinal)
                && int.TryParse(category.Substring(Wizard.Length), out int slot) ? slot : -1;
        }

        private static bool MayCatch(Projectile __instance, Entity __0, out bool __state)
        {
            var kind = Kinds[KindOf(__instance)];
            __state = __0 != null && !kind.HasCaught(__instance) && kind.MayTouch(__instance, __0); // it can catch now
            if (!IsGuest || _applying || !__state) return true;
            // A dummy that only this screen has is its own.
            if (!(__0 is Player) && __0!.GetComponent<EnemyNetId>() == null) return true;
            if (CasterOf(__instance) < 0) return true;
            // Just before this the touch may have marked it as used up (Projectile.HandleCollision): it is not, yet.
            __instance.flagForReset = false;
            Hold(__instance, __0!);
            return false;
        }

        // In the game only one that has caught somebody outlives its touch. Here one that waits for the host's word does too.
        private static bool MayEnd(Projectile __instance)
        {
            if (!IsGuest) return true;
            if (ShotTakeBack.IsEnding(__instance)) return true;
            if (Waits(__instance)) return false;
            if (__instance is ChaosEraser eraser && !Erases(eraser) && !Ends(eraser))
            {
                _ended.RemoveAll(e => e.Eraser == null || HostsWord.IsPast(e.Until));
                _ended.Add(new Ended { Eraser = eraser, Way = eraser.moveVector, Until = Time.time + HostsWord.PatienceSec });
            }
            return true;
        }

        /// <summary>Guest: the host's word ends this one, so it no longer waits for whom it caught. Else MayEnd kept it, and it flew on after its patience.</summary>
        internal static void Release(Projectile flying)
        {
            if (_held.RemoveAll(h => ReferenceEquals(h.Flying, flying)) > 0) flying.updateVelocity = true;
        }

        private static bool Waits(Projectile flying) => _held.Exists(h => ReferenceEquals(h.Flying, flying) && !h.LetGo);

        private static void Caught(Projectile __instance, Entity __0, bool __state)
        {
            if (!__state || !NetManager.IsHost) return;
            int by = KindOf(__instance);
            if (!Kinds[by].HasCaught(__instance)) return;
            int caster = CasterOf(__instance);
            var enemy = __0.GetComponent<EnemyNetId>();
            var wizard = __0 as Player;
            if (caster < 0 || (wizard == null && enemy == null)) return;
            Vector2 at = __instance.transform.position;
            NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(new TargetCaught
            {
                Caster = (byte)caster, By = (Catcher)by, Target = wizard != null ? (byte)wizard.playerID : TargetCaught.Enemy,
                EnemyId = wizard != null ? (ushort)0 : (ushort)enemy.Id, X = at.x, Y = at.y, Thing = SeedNumber(__instance)
            }));
        }

        private static void Hold(Projectile flying, Entity target)
        {
#if DEBUG
            TouchedHere++;
#endif
            if (_held.Exists(h => ReferenceEquals(h.Flying, flying) && (!h.LetGo || h.Target == target))) return;
            float patience = HostsWord.PatienceSec;
            _held.Add(new Held { Flying = flying, Target = target, Until = Time.time + patience });
            HostsWord.StandStill(flying, patience);
            Kinds[KindOf(flying)].Flying.Soon(); // the news may be here already
        }

        private static void FlyOn(Held held)
        {
            if (held.Flying == null) return;
            held.Flying.updateVelocity = true;
            held.Flying.flagForReset = false; // the touch that did not count can also mark it after MayCatch
        }

        private static void Tick()
        {
#if DEBUG
            for (int i = 0; i < _heldBack.Count;)
            {
                if (DeathIsToCome(_heldBack[i])) { i++; continue; }
                Hear(_heldBack[i]);
                _heldBack.RemoveAt(i);
            }
            if (!NewsWaits)
#endif
            ShowNews();
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                var held = _held[i];
                if (held.Flying == null) { _held.RemoveAt(i); continue; }
                if (held.LetGo || Time.time < held.Until) continue;
                if (Time.time > held.Until && !HostsWord.IsPast(held.Until)) // it stands on. GoesOnNow gives it the time back
                {
#if DEBUG
                    if (!held.Longer) StoodLonger++;
                    held.Longer = true;
                    _held[i] = held;
#endif
                    continue;
                }
                FlyOn(held);
                HostsWord.GoesOnNow(held.Flying, held.Until);
                held.LetGo = true;
                _held[i] = held;
            }
        }

        private static void ShowNews()
        {
            if (_waiting.Count > 0) foreach (var kind in Kinds) kind.Flying.Frame(Time.time);
            // In the order of the host: the second eraser exists only once the first has caught somebody.
            _waiting.Show(Time.time, next => Show(next.Touch, next.Target != null ? next.Target : TargetOf(next.Touch)), next =>
                ThrottledLog.Info("caught", $"[Caught] No {next.Touch.By} of P{next.Touch.Caster} near ({next.Touch.X:F1}, {next.Touch.Y:F1}): {Those(next.Touch)}", burst: 5));
        }

        // For the log: why none of them was taken.
        private static string Those(TargetCaught touch)
        {
            var kind = Kinds[(int)touch.By];
            var target = TargetOf(touch);
            var words = new List<string> { target == null ? "its target is unknown here" : $"its target is at {(Vector2)target.transform.position}" };
            foreach (Projectile flying in kind.Flying.LookNow())
                words.Add($"one of P{CasterOf(flying)} at {(Vector2)flying.transform.position}" + (kind.HasCaught(flying) ? ", has caught" : "")
                    + (kind.MayTouch(flying, target) ? "" : ", cannot catch this target") + (Waits(flying) ? ", waits" : ""));
            return string.Join("; ", words.ToArray());
        }

        // Also one that this touch killed: the news of a death goes out at once, and that of the touch right after it.
        internal static Entity? TargetOf(TargetCaught touch) =>
#if DEBUG
            touch.Target == TargetCaught.Enemy && ArcanaMeets.TargetsAreGone ? null :
#endif
            touch.Target == TargetCaught.Enemy ? EnemyStateSync.EntityOrFallen(touch.EnemyId) : WizardAt(touch.Target);

        internal static Player? WizardAt(int slot)
        {
            var wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        private static bool Show(TargetCaught touch, Entity? target)
        {
            if (target == null) return false;
            var at = new Vector2(touch.X, touch.Y);
            var kind = Kinds[(int)touch.By];
            Projectile? best = null;
            var its = new List<Projectile>();
            foreach (Projectile flying in kind.Flying.Look(Time.time))
                if (!kind.HasCaught(flying) && kind.MayTouch(flying, target) && CasterOf(flying) == touch.Caster) its.Add(flying);
            float least = Closest.Limit(its.Count, Reach);
            foreach (var flying in its)
            {
                // The one that waits at this very target is meant, wherever the target is shown.
                // Else the one with the host's number.
                float away = _held.Exists(h => ReferenceEquals(h.Flying, flying) && h.Target == target && !h.LetGo) ? -1f
                    : Closest.Same(SeedNumber(flying), touch.Thing) ? -0.5f : Away(flying, at);
                if (away >= least) continue;
                least = away;
                best = flying;
            }
            if (best == null && touch.By == Catcher.Eraser) best = GoesOn(touch, target, at);
            if (best == null) return false;

            _held.RemoveAll(h => ReferenceEquals(h.Flying, best));
            if (touch.By == Catcher.Eraser) NoteTouch(best, target);
            best.updateVelocity = true;
            best.transform.position = new Vector3(at.x, at.y, best.transform.position.z); // the second eraser starts from here
            _applying = true;
            try { kind.Catch.Invoke(best, new object[] { target }); }
            finally { _applying = false; }
            kind.Flying.Changed();
            return true;
        }

        // The second eraser starts within its target. The game lets no eraser touch the same target again for half a second, but it counts from
        // a touch, and here there may have been none, or an earlier one. Without this the second one was used up at once
        // (Projectile.HandleCollision): the guest saw it vanish, and it touched nobody else.
        internal static void NoteTouch(Projectile flying, Entity target)
        {
            if (flying.attackBox == null || flying.attackBox.atkInfo == null || target.hurtBoxTransform == null) return;
            var touch = new AttackInfo(flying.attackBox.atkInfo) { targetObjID = target.hurtBoxTransform.gameObject.GetInstanceID(), time = Time.time };
            EvadePushSync.NoteAttack.Invoke(flying.attackBox, new object[] { touch.attackInfoKey, touch });
        }

        // In spells-chaos 2026-12-27_17-09-53 (83.3 s) the host's touched a knight just before its flight was over; here it had ended,
        // so the guest saw neither that one take hold nor the next one fly. The game takes an ended one away only
        // after a second, and its ten blows last 0.8 s.
#if DEBUG
        internal static int WentOn; // for caught
        internal static int StoodLonger; // for crate-shot: they waited longer, for the host said nothing
        internal static int TouchedHere; // for caught: touches of a guest's that did not count, the rock's too
        internal static bool NewsWaits; // caught: the guest's flight has to end first
        internal static bool NewsAfterDeath; // caught: the news of whom it caught comes after that of his death
        internal static int AfterDeath; // for caught: news of whom it caught that was taken up when his death was known
        private static readonly List<TargetCaught> _heldBack = new List<TargetCaught>();
#endif

        // An eraser, prison or ball has the dice of its own on every screen; one of a boss's pool has those of its use.
        private static int SeedNumber(Projectile flying) => AttackDice.SeedOf(flying);

        private static ChaosEraser? GoesOn(TargetCaught touch, Entity target, Vector2 at)
        {
            // The nearest: more than one can have ended just now.
            System.Predicate<Ended> fits = e => e.Eraser != null && !HostsWord.IsPast(e.Until) && CasterOf(e.Eraser) == touch.Caster && Ignored(e.Eraser) != target;
            int found = _ended.FindIndex(e => fits(e) && Closest.Same(SeedNumber(e.Eraser), touch.Thing));
            if (found < 0) found = Closest.IndexOf(_ended, fits, e => Away(e.Eraser, e.Way, at), Closest.Limit(_ended.FindAll(fits).Count, Reach));
            if (found < 0) return null;
            var eraser = _ended[found].Eraser;
            Ends(eraser) = false;
            eraser.moveVector = _ended[found].Way;
            _ended.RemoveAt(found);
#if DEBUG
            WentOn++;
#endif
            ThrottledLog.Info("eraser-goes-on", $"[Caught] An eraser of P{touch.Caster} had ended here and goes on: the host's has caught somebody");
            return eraser;
        }

        private static float Away(Projectile flying, Vector2 at) => Away(flying, flying.moveVector, at);

        // One that has passed the place counts by how far beside it it flew.
        private static float Away(Projectile flying, Vector2 flies, Vector2 at)
        {
            Vector2 left = at - (Vector2)flying.transform.position, way = flies.normalized;
            float ahead = Vector2.Dot(left, way);
            return (ahead < 0f ? left - way * ahead : left).magnitude;
        }
    }
}
