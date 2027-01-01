using System.Collections.Generic;
using System.Linq;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A seeker goes off when it touches whom it hunts, a summoner's a wizard and a wizard's an enemy: a burst of fire, wind or ice, or a lightning strike. Each
    // screen found that by its own touch, a few frames apart. A guest whose seeker had not touched yet when the
    // host's death arrived showed no burst, and one that touched first and went on touching could show two. So only
    // the host's touch counts; the message of the death tells it (EnemyStateSync.Struck).
    // An earth seeker leaps at its target instead and goes off where it lands. Seen in helpers 14-48-40: on the guest one of a
    // pair was told of its death before it had landed, and there was no burst.
    // A wizard's upgraded flame seeker goes off twice: at the first touch it bursts and leaps back, at the second it ends. Only the
    // end was told, so a guest never saw the first burst nor the leap (spells-fire 15-15-28, 16-10-44, 17-07-09: 10 on the host, 8 on
    // the guest). On the host it begins its "Idle" anew as it leaps; that state now says so (StateMemory), and the copy does the same.
    // A flame seeker bursts half a unit behind the way it flies, and an upgraded ice seeker sends its wave that way. A guest's copy
    // that had flown past its target flew the other way: a burst stood up to a unit beside the host's (spells-fire 17-07-09). So the
    // host says where each one was and which way it flew.
    // An upgraded thunder seeker leaps from the enemy that it touched to the next, and lightning runs between them. The leap and the end
    // come in the same moment, and the word of the end was here before the guest's copy had got to the second enemy: it vanished with
    // no lightning (helpers 21-22-05: 6 leaps on the host, 1 on the guest). So the host tells each leap, and the lightning is shown by that.
    // In versus a wizard's seekers hunt the other wizards too, and whatever fights for those. The list of enemies is empty there: a guest
    // saw the other wizard lose health and no strike of a thunder seeker (spells-versus-lightning-guest 2026-12-27_23-35-45, 228.9 s).
    // A seeker begins to roll, and to sound its steps, only as its state turns it to another side than it faces. A guest's copy went by its own
    // wizard, targets and place: an earth seeker whose host's leapt as it landed rolled on the guest, fifteen steps that the host never heard
    // (spells-earth on combined-424, 162.2 s). The stream carries the side the host's faces, so the copy turns and rolls by that alone.
    // As a seeker sees whom it hunts, its pictures go four times as fast, and in the same step it rolls. A guest's copy sees that before the word of the
    // side is here: until then it stood there for one to four frames with a hectic picture (helpers 2026-12-28_05-20-47, 257.0 s). So the pace waits too.
    // And it is the host's from the beginning to the end: a copy hunts by its own targets and place. One whose host's saw its target, touched it and leapt back in one step rolled
    // at a quarter of the pace for 1.6 s (helpers-4 2026-12-29_19-30-09, 166.4 s), one that saw somebody whom the host's did not rolled four times too fast for
    // 4 s (moments-random-fight 2026-12-29_07-06-55, 352.6 s). So the stream says whether the host's hurries (EnemyStateEntry.Ultimate).
    [ModFeature]
    internal static class SeekerSync
    {
        private static bool _goesOff; // guest: the host's touch is shown

        private static void Patch(Harmony h)
        {
            foreach (var type in new[] { typeof(Seeker), typeof(FlameSeeker), typeof(IceSeeker), typeof(ThunderSeeker), typeof(WindSeeker) })
                h.Patch(AccessTools.DeclaredMethod(type, "HandleCollision"), prefix: new HarmonyMethod(typeof(SeekerSync), nameof(TouchPrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Seeker.SeekerIdleState), "HandleMovement"), prefix: new HarmonyMethod(typeof(SeekerSync), nameof(MovePrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EarthSeeker.EarthSeekerIdleState), "HandleMovement"), postfix: new HarmonyMethod(typeof(SeekerSync), nameof(LeapsAtIt)));
            h.Patch(Landing, prefix: new HarmonyMethod(typeof(SeekerSync), nameof(LandingPrefix)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderSeeker), "CreateLightningStream"), postfix: new HarmonyMethod(typeof(SeekerSync), nameof(Leapt)));
        }

        // As the game's, without the turn and the picture that go with it (Turn). An earth seeker's own leap is apart and stays.
        private static bool MovePrefix(Seeker.SeekerIdleState __instance, Seeker ___parent, Transform __0)
        {
            if (!NetManager.SessionActive || NetManager.IsHost) return true; // also one that waits for its id: it is the host's too
            // The game has just let it hurry if its own look found somebody.
            if (EnemyStateSync.PuppetOf(___parent) is EnemyNetId puppet) ShowPace(__instance, ___parent, puppet.Hurries);
            else if (Hunts(__instance) && !HasTurned(___parent)) Hurry(__instance, ___parent, false);
            if (__0 != null) ___parent.movement.MoveToTarget(__0, 0f, 0f);
            return false;
        }

        private static readonly AccessTools.FieldRef<Seeker.SeekerIdleState, bool> Hunts = AccessTools.FieldRefAccess<Seeker.SeekerIdleState, bool>("homing");
        private static readonly AccessTools.FieldRef<Seeker.SeekerIdleState, NumVarStatMod> Pace = AccessTools.FieldRefAccess<Seeker.SeekerIdleState, NumVarStatMod>("animSpeedMod");
        private static readonly AccessTools.FieldRef<EarthSeeker.EarthSeekerIdleState, bool> HasJumped =
            AccessTools.FieldRefAccess<EarthSeeker.EarthSeekerIdleState, bool>("jumpCompleted");

        private static bool HasTurned(Seeker seeker) => (int)seeker.facingDirection <= 3; // 4: not yet

        // The game's own call as it begins to hunt. Twice the same changes nothing.
        private static void Hurry(Seeker.SeekerIdleState state, Seeker seeker, bool on) => seeker.animSpeedHandler.Modify(Pace(state), on);

        /// <summary>Its pictures go four times as fast: it has seen whom it hunts. That stays when it begins anew after its first burst.</summary>
        internal static bool Hurries(Seeker seeker) => seeker.animSpeedHandler != null && seeker.fsm?.GetState("Idle") is Seeker.SeekerIdleState state
            && seeker.animSpeedHandler.animSpeedStat.GetModIndex(Pace(state).ID) >= 0;

        // Guest. One that has leapt at its target hurries as the host's does by then, also if that is not said yet.
        private static void ShowPace(Seeker.SeekerIdleState state, Seeker seeker, bool hurries)
        {
            if (state is EarthSeeker.EarthSeekerIdleState earth && HasJumped(earth)) return;
            bool on = hurries && HasTurned(seeker);
            if (on != Hurries(seeker)) Hurry(state, seeker, on);
        }

        /// <summary>Guest, in every frame: the side the host's faces, and whether it hurries.</summary>
        internal static void Go(Seeker seeker, FacingDirection side, bool hurries)
        {
            Turn(seeker, side);
            if (seeker.fsm?.currentState is Seeker.SeekerIdleState state) ShowPace(state, seeker, hurries);
        }

        // One that is close enough leaps without having rolled, and the host's always hurries by then.
        private static void LeapsAtIt(EarthSeeker.EarthSeekerIdleState __instance, EarthSeeker ___parent)
        {
            if (NetManager.SessionActive && !NetManager.IsHost && HasJumped(__instance) && !Hurries(___parent)) Hurry(__instance, ___parent, true);
        }

        private static void Turn(Seeker seeker, FacingDirection side)
        {
            if ((int)side > 3 || seeker.facingDirection == side || seeker.fsm == null || seeker.fsm.currentStateName != "Idle") return; // 4: it has not turned yet
            seeker.anim.PlayDirectional("Roll" + side, -1, 0f);
            seeker.facingDirection = side;
        }

        private static readonly System.Reflection.MethodInfo Landing = AccessTools.DeclaredMethod(typeof(EarthSeeker.EarthSeekerIdleState), "CreateBurst");

        // The others all end in Seeker's own. An earth seeker that touches somebody before it leaps just ends.
        private static bool TouchPrefix(Seeker __instance) => __instance is EarthSeeker
            ? NetManager.IsHost || EnemyStateSync.PuppetOf(__instance) == null : Counts(__instance);

        private static bool LandingPrefix(EarthSeeker ___parent) => Counts(___parent);

        private static bool Counts(Seeker seeker)
        {
            if (NetManager.IsHost)
            {
                var netId = seeker.GetComponent<EnemyNetId>();
                if (netId != null && !LeapsNext(seeker)) netId.Struck = true;
                return true;
            }
            return _goesOff || EnemyStateSync.PuppetOf(seeker) == null;
        }

        // The seeker of the upgraded arcana leaps from one enemy to the next and ends at the last, without a strike of its own. The
        // ordinary one strikes once. Until package ONLYONE the two were mixed up: the ordinary one could strike twice on a guest
        // (helpers 2026-12-27_18-56-20, 112.1 s).
        private static bool Chains(Seeker seeker) => seeker is ThunderSeeker && seeker.isEmpowered;

        private static void Leapt(Vector2 __0, Vector2 __1)
        {
            if (!NetManager.SessionActive || !NetManager.IsHost) return;
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
            {
                What = ShotEvent.SeekerLeaps, By = ShotPlace.Boss, X = __0.x, Y = __0.y, DirX = __1.x, DirY = __1.y
            }));
        }

        /// <summary>Guest: what ThunderSeeker.CreateLightningStream makes. It needs no seeker, and this one is about to end.</summary>
        internal static void ShowLeap(Vector2 from, Vector2 to)
        {
            var stream = Globals.ChaosInst<LightningStream>(LightningStream.Prefab, null, from);
            stream.targetLocation = to;
        }

        private static readonly AccessTools.FieldRef<FlameSeeker, bool> Primary = AccessTools.FieldRefAccess<FlameSeeker, bool>("primaryFinished");

        /// <summary>A flame seeker that has gone off once and leapt back.</summary>
        internal static bool HasLeapt(Seeker seeker) => seeker is FlameSeeker flame && Primary(flame);

        /// <summary>Its next touch is not its last.</summary>
        internal static bool LeapsNext(Seeker seeker) => seeker is FlameSeeker flame && flame.isEmpowered && !Primary(flame);

        /// <summary>Guest: the host's has touched for the first time. This also begins its state anew.</summary>
        internal static void Leap(Seeker seeker)
        {
            _goesOff = true;
            try { seeker.HandleCollision(null); } // a flame seeker does not ask whom it touched
            finally { _goesOff = false; }
        }

        /// <summary>Which way it flies. Its burst and its wave go by that.</summary>
        internal static byte WayOf(Seeker seeker) => Heading.Of(seeker.movement.moveVector.x, seeker.movement.moveVector.y);

        /// <summary>Guest: before it goes off, it is where the host's was and flies as that one did.</summary>
        internal static void StandAsOnHost(Seeker seeker, Vector2 place, byte way)
        {
            seeker.transform.position = new Vector3(place.x, place.y, seeker.transform.position.z);
            if (seeker.rigidbody2D != null) seeker.rigidbody2D.position = place;
            Heading.Read(way, out float x, out float y);
            seeker.movement.moveVector = new Vector2(x, y);
        }

        private static readonly AccessTools.FieldRef<Seeker, GameObject> Summoner = AccessTools.FieldRefAccess<Seeker, GameObject>("parentObject");

        internal static void GoOff(Seeker seeker)
        {
            if (Chains(seeker)) return; // its leaps were told, and its end is the same as if its time were up
            if (seeker is EarthSeeker)
            {
                _goesOff = true;
                try { Landing.Invoke(seeker.fsm.GetState("Idle"), new object[] { (Vector2)seeker.transform.position }); }
                finally { _goesOff = false; }
                return;
            }
            if (seeker is FlameSeeker flame) Primary(flame) = true; // this is the end, also if the news of the leap was lost
            Entity? nearest = null; // where lightning strikes
            foreach (var target in WhomItHunts(seeker))
                if (target != null && (nearest == null || Distance(seeker, target) < Distance(seeker, nearest))) nearest = target;
            if (nearest == null && seeker is ThunderSeeker) return; // the others do not ask whom they touched, and that one may be gone here
            _goesOff = true;
            try { seeker.HandleCollision(nearest!); }
            finally { _goesOff = false; }
        }

        // As Entity.GetClosestTarget chooses, but with the fallen wizards: this strike may have been the last.
        private static IEnumerable<Entity> WhomItHunts(Seeker seeker)
        {
            var summoner = Summoner(seeker);
            var wizard = summoner != null ? summoner.GetComponent<Player>() : null;
            var all = Enumerable.Empty<Entity>();
            if (!seeker.isEnemy) all = GameController.enemies.Where(e => e != null).Select(e => e.GetComponent<Entity>());
            if (seeker.isEnemy || GameController.pvpOn)
                all = all.Concat(GameController.playerScripts.Cast<Entity>())
                    .Concat(GameController.allies.Where(a => a != null).Select(a => a.GetComponent<Entity>()).Where(a => a != null && WizardHelpers.IsOne(a)));
            return all.Where(e => e != null && e.gameObject != summoner && (wizard == null || !wizard.playerSummonsList.Contains(e.gameObject)));
        }

        private static float Distance(Entity a, Entity b) => Vector2.Distance(a.transform.position, b.transform.position);
    }
}
