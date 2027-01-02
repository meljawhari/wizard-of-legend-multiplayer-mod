using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // What the own wizard's blade or shield takes away or throws back on a guest is gone or turned at once, as its player expects. But a shot of an enemy is up to
    // 0.2 s further on the host, and the blade a little later: if the host's missed it, its shot flew on there and could still hurt, and this screen had none any
    // more (read in the code with O184: 83 of the 100 kinds of shots can be taken so).
    // So one that was taken away only goes out of sight here, with the blade's spark and sound, and rests. The host's word ends it. If there is none, it flies on where
    // the host's is by now. One that was thrown back flies back at once, and turns again if there is no word.
    // Its flight time stands still meanwhile. A fireball whose time was over on the host 0.1 s after the blade blew up here unseen, at the blade, and its picture was
    // then put nine units further (shots-meet 2026-12-29_20-54-52): it ends where that flight does. What ended it here meanwhile, a wall or another word of the host, holds.
    // One that was thrown back touched somebody or a wall on its way back before the wait was over: always the caster in shots-meet 2026-12-29_22-52-58 ("touched Player0"), and an enemy
    // that shoots from closer than 8 units would be reached just so. That end is no more certain than the throw: it waits there for the host's word (WaitThere).
    // Not here: boomerangs, which only turn and find their way by ReboundSync, and the arrows that have a number of ArrowEnds only.
    [ModFeature]
    internal static class OwnTakes
    {
        private sealed class Take
        {
            public Projectile Shot = null!;
            public bool Hidden, WasSimulated, Waits; // Waits: it was thrown back, and stands where it would end
            public Vector2 At, Way, Velocity;
            public HostsWord.Flight Flight;
            public float Since, Until, Strength, FlightLeft, Held;
            public Entity? Caster;
            public GameObject? Owner, BladesOwner;
            public string EndedBy = ""; // whom it touched meanwhile, for the log
            public string Category = "";
            public List<string> Targets = new List<string>();
            public readonly List<Renderer> Unseen = new List<Renderer>();
        }

        private static readonly List<Take> _takes = new List<Take>();
        private static Take? _now; // while the game's own method runs
        private static bool _gone; // it wants to take that one away

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "shots that only this screen's blade took", Tick); // the host's words are shown at 651

        private static void Patch(Harmony h)
        {
            // Each of these has a method of its own that never calls the one of Projectile, so the patch of that one alone did not run for it (Overridden.cs).
            foreach (var shot in new[] { typeof(Projectile), typeof(FireBoomerang) })
                h.Patch(AccessTools.DeclaredMethod(shot, nameof(FireBoomerang.ForceProjectileToReturn)), prefix: new HarmonyMethod(typeof(OwnTakes), nameof(MayGo)));
            foreach (var shot in new[] { typeof(Projectile), typeof(ShockDart), typeof(ThunderOrbProjectile), typeof(VoltSplinterProjectile), typeof(WaterBounceProjectile) })
                h.Patch(AccessTools.DeclaredMethod(shot, nameof(WaterBounceProjectile.HandleCollision)), postfix: new HarmonyMethod(typeof(OwnTakes), nameof(HasTouched)));
        }

        private static void HasTouched(Projectile __instance, Collider2D __0)
        {
            if (_takes.Count == 0 || !__instance.flagForReset || __0 == null) return;
            var take = _takes.Find(t => ReferenceEquals(t.Shot, __instance));
            if (take == null) return;
            if (take.EndedBy == "") take.EndedBy = __0.transform.parent != null ? $"{__0.transform.parent.name}/{__0.name}" : __0.name;
            if (take.Hidden) return;
            __instance.flagForReset = false;
            WaitThere(take);
        }

        /// <summary>Guest: a shot that the own shield threw back has come to a wall. True: it waits there for the host's word.</summary>
        internal static bool IsHeldAtWall(Projectile shot, Collider2D wall)
        {
            if (_takes.Count == 0 || shot.goThroughWalls) return false;
            var take = _takes.Find(t => ReferenceEquals(t.Shot, shot));
            if (take == null || take.Hidden) return false;
            if (take.EndedBy == "") take.EndedBy = wall != null ? wall.name : "a wall";
            WaitThere(take);
            return true;
        }

        private static void WaitThere(Take take)
        {
            if (take.Waits) return;
            take.Waits = true;
            HostsWord.StandStill(take.Shot);
            take.WasSimulated = take.Shot.rigidbody2D.simulated;
            take.Shot.rigidbody2D.simulated = false;
            ThrottledLog.Info("own-takes-waits", $"[ShotsMeet] {take.Shot.name}: thrown back here, touched {take.EndedBy} after {Time.time - take.Since:F2} s and waits there for the host's word", burst: 5);
        }

        private static bool MayGo(Projectile __instance)
        {
            if (!NetManager.IsConnected || _now == null || !ReferenceEquals(_now.Shot, __instance)) return true;
            _gone = true;
            return false;
        }

        /// <summary>Guest: the own blade touches this shot now, and takes it unless its dice say no.</summary>
        internal static void Begin(Projectile shot)
        {
            var info = shot.attackBox.atkInfo;
            var flight = HostsWord.FlightOf(shot);
            _gone = false;
            _now = new Take
            {
                Shot = shot, At = shot.transform.position, Way = shot.moveVector, Flight = flight, Velocity = flight.Steered ? shot.moveVector * shot.moveSpeed : flight.Velocity,
                Since = Time.time, Until = Time.time + HostsWord.PatienceSec, Strength = shot.attackBox.damageModifier, FlightLeft = HostsWord.FlightLeft(shot),
                Caster = shot.parentEntity, Owner = shot.parentObject, BladesOwner = shot.attackBox.parentObject, Category = info.skillCategory, Targets = new List<string>(info.targetNames)
            };
        }

        /// <summary>The game's own method is through.</summary>
        internal static void End(Projectile shot, GameObject? owner)
        {
            var take = _now;
            _now = null;
            if (take == null || !ReferenceEquals(take.Shot, shot) || !_gone && shot.parentObject == owner) return;
            _takes.RemoveAll(t => t.Shot == null || ReferenceEquals(t.Shot, shot));
            _takes.Add(take);
            take.Held = HostsWord.PatienceSec;
            HostsWord.Lengthen(shot, take.Held);
            if (!_gone) return;
            take.Hidden = true;
            HostsWord.StandStill(shot);
            take.WasSimulated = shot.rigidbody2D.simulated;
            shot.rigidbody2D.simulated = false; // it touches nothing meanwhile
            foreach (var part in shot.GetComponentsInChildren<Renderer>())
                if (part.enabled)
                {
                    part.enabled = false;
                    take.Unseen.Add(part);
                }
        }

        /// <summary>
        /// The host has said what became of its shot. True: that is what happened here too, and all is done. Else the blade's part is taken back, and the word is for a
        /// shot that flies on.
        /// </summary>
        internal static bool IsConfirmed(Projectile shot, ShotMet met, Entity? owner)
        {
            int nth = _takes.FindIndex(t => ReferenceEquals(t.Shot, shot));
            if (nth < 0 || met.Kind == ShotMetKind.Weaker) return false;
            var take = _takes[nth];
            _takes.RemoveAt(nth);
            if (HasEnded(take))
            {
                Show(take);
                return true;
            }
            if (take.Hidden && met.Kind == ShotMetKind.Negated)
            {
                Show(take);
                shot.transform.position = new Vector3(met.X, met.Y, shot.transform.position.z);
                shot.ForceProjectileToReturn(); // the game ends it with its next update
                return true;
            }
            if (!take.Hidden && met.Kind == ShotMetKind.Reflected && owner != null && shot.parentObject == owner.gameObject)
            {
                HostsWord.Lengthen(shot, -take.Held);
                if (!take.Waits) return false; // the way is put right there
                Show(take);
                shot.flagForReset = true; // so it ends where it came to, with the game's next update
                return true;
            }
            FlyOn(take);
            return false;
        }

        // Marked for its end, or at it: a fireball stands still while it blows up.
        private static bool HasEnded(Take take) => take.Shot.flagForReset || take.Way != Vector2.zero && take.Shot.moveVector == Vector2.zero;

        private static void Show(Take take)
        {
            foreach (var part in take.Unseen)
                if (part != null) part.enabled = true;
            if ((take.Hidden || take.Waits) && take.Shot.rigidbody2D != null) take.Shot.rigidbody2D.simulated = take.WasSimulated;
        }

        // From where the blade took it, as if nothing had been. A wall on its way ends it, as the host's.
        private static void FlyOn(Take take)
        {
            var shot = take.Shot;
            if (!take.Hidden)
            {
                shot.OnReflect(take.Way, take.Strength); // each kind turns its picture there
                shot.parentEntity = take.Caster;
                shot.parentObject = take.Owner;
                shot.attackBox.parentObject = take.BladesOwner;
                shot.attackBox.atkInfo.skillCategory = take.Category;
                shot.attackBox.atkInfo.targetNames.Clear();
                shot.attackBox.atkInfo.targetNames.AddRange(take.Targets);
                ShotsMeet.NotThrownBack(shot);
            }
            Show(take);
            Vector2 to = Globals.GetLinecastVector(take.At, take.At + ShotMet.FlownSec(HostsWord.Waited(take.Since), take.FlightLeft) * take.Velocity, ChaosCollisions.layerAllWallAndObst);
            shot.transform.position = new Vector3(to.x, to.y, shot.transform.position.z);
            HostsWord.GoOn(shot, take.Flight);
            HostsWord.Lengthen(shot, -take.Held); // if that is over, it ends there with its next update
        }

        private static void Tick()
        {
            for (int i = _takes.Count - 1; i >= 0; i--)
            {
                var take = _takes[i];
                bool over = take.Shot == null || !take.Shot.gameObject.activeInHierarchy;
                bool ended = !over && HasEnded(take);
                if (NetManager.IsConnected && !over && !ended && !HostsWord.IsPast(take.Until))
                {
                    // Still nothing from the host: its flight must not run out meanwhile.
                    float more = Time.time + HostsWord.PatienceSec - take.Since - take.Held;
                    if (Time.time < take.Until || more <= 0f) continue;
                    HostsWord.Lengthen(take.Shot!, more);
                    take.Held += more;
                    continue;
                }
                _takes.RemoveAt(i);
                if (take.Shot == null) continue;
                if (over || ended)
                {
                    Vector2 at = take.Shot.transform.position;
                    ThrottledLog.Info("own-takes-ended", $"[ShotsMeet] {take.Shot.name}: taken at ({take.At.x:F1}, {take.At.y:F1}), ended here at ({at.x:F2}, {at.y:F2}) {Time.time - take.Since:F2} s later, " +
                        $"before the host's word: {(take.EndedBy != "" ? "touched " + take.EndedBy : HostsWord.FlightLeft(take.Shot) <= 0f ? "its time was over" : "by a wall or another word of the host")}, {HostsWord.FlightLeft(take.Shot):F2} s left, {(take.Hidden ? "out of sight" : "thrown back")}", burst: 10);
                    Show(take); // one of a pool flies again; the end of the other is seen
                    continue;
                }
                FlyOn(take);
                ThrottledLog.Info("own-takes", $"[ShotsMeet] {take.Shot.name}: the host's blade or shield missed it at ({take.At.x:F1}, {take.At.y:F1}), so it flies on", burst: 5);
            }
        }

        internal static void Clear()
        {
            foreach (var take in _takes)
                if (take.Shot != null) Show(take);
            _takes.Clear();
            _now = null;
            _gone = false;
        }
    }
}
