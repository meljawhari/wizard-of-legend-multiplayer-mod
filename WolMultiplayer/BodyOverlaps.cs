using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Two solid bodies in the same place are pushed apart, and to which side is a matter of a tenth of a unit: a wizard that
    // lands on a knight, or a mage that stands where the wizards are put. A guest's wizard went to the other side than the host's,
    // and then the enemy, which the host moves, pushed it on: 2.3 and 2.6 units away, and it jumped back
    // (fault-lossy-5 37.5 s and spells-fire 76.9 s, 2026-12-27). On a guest the own wizard and an enemy that are deep in each other
    // pass through each other until they are apart. The host's wizard is pushed, and the own one follows it as after
    // any small difference (OwnActionPrediction.Correct).
    // The same for the copies of friends: in playthroughs wizards and enemies come through a door onto one spot, and the copy of one that cast went to the other
    // side and up to 2.8 units off while the host's stood (playthrough-hard 2026-12-28_07-15-55, 535.8 and 913.5 s; -fire 07-20-45, 92.1 s).
    // The same while the own wizard is led back because a body held it on one screen only (LedBack).
    // And while a friend's is brought back (WizardCopies): one had stepped a little further than the host's, stood in the way of a knight that a blow had flung,
    // and was taken along two units, as in every step the knight was put on its way again and pushed it off (versus-match-chaos 2026-12-28_07-10-44, 72.0 s).
    // Two wizards do so as well while one of them is brought back: the guest's own wizard ran past the host's on the host, but on its own screen the copy
    // stood 0.3 units further to that side, and it ran into it and took it along, 1.6 units off in 0.3 s (smooth with lossy-5 2026-12-28_13-00-53, 76.1 s).
    // And while a wizard, the own one or a friend's, is stunned, held or shoved on the host and so has no place but the host's: a blow flung it and the knight beside it the same way, the knight's copy
    // was 0.2 units deep in it, less than Deep, and the physics pushed it out of there after every news that had put it back. It shook with 14 steps back in a second
    // (versus-match-chaos 2027-01-02_05-46-41 at 120 pictures, 121.4 s).
    // The same with the body of a dead enemy that lies there, which is as solid as a living one and is no puppet any more: blows drove the own wizard over a ghoul that had died half a second before,
    // and it shook with 9 steps back (versus-match-chaos 2027-01-02_08-05-10 at 120 pictures, 35.9 s).
    // The same with every solid thing that has a body of its own and moves, whatever it is: a super coffin's block came down on the own wizard in the corner of two walls. There was no room for both, the host's wizard
    // stayed where it was, and here the block pushed it 0.14 units into the lower wall after every news, until the stun was over (enemies-super-1 2027-01-02_08-31-20 at 120 pictures, 56.1 s).
    // No list of them: coverage/solids.tsv says what the game has. What has no body that moves is the level, which holds the host's wizard at the very same place, and stays solid. So does a barrel,
    // which a wizard pushes along: here it would stand there until the host says where it came to rest.
    // The body of a dead enemy that glides to where the host's lies pushes no wizard at all, from its first step on: the host's was past
    // them or never came there. A lancer that died in its leap took the guest's own wizard along for three units, five times
    // of five (leap-strike 2026-12-27_21-55-51): in the leap it is not solid, but a death ends the leap's state and makes it so again.
    // So does a living one that a blow or ice stopped in a leap or a dash, until it is where the host's was stopped (EnemyStateSync.BehindItsBlow).
    [ModFeature]
    internal static class BodyOverlaps
    {
        private const float Near = 6f; // no body is larger

        private struct Pair
        {
            public Collider2D Wizard, Enemy;
            public Player Who;
            public EnemyNetId? Puppet;
            public Player? Other; // instead of an enemy
            public bool IsThing;  // the same
        }

        private static readonly List<Pair> _passing = new List<Pair>();
        private static readonly Collider2D[] _near = new Collider2D[32]; // only within LookAtThings

#if DEBUG
        /// <summary>For the tests: how often a wizard and an enemy began to pass through each other.</summary>
        internal static int Count { get; private set; }
        internal static int WizardCount { get; private set; } // two wizards
        internal static int ThingCount { get; private set; }
        internal static int LungesStopped { get; private set; } // physics steps
#endif

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_passing, IsGone);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.FixedUpdate)), prefix: new HarmonyMethod(typeof(BodyOverlaps), nameof(BeforeStep)),
                postfix: new HarmonyMethod(typeof(BodyOverlaps), nameof(StopsLunges)));
        }

        // After the game has set the speed for this step. A dash is on a layer of its own and goes through enemies on the host too; a dead enemy stops nobody.
        // A friend's that is being brought back is judged from where the host's is: it can be on the other side of the enemy. The own one that is led back goes to the host's place anyway.
        private static void StopsLunges(Player __instance)
        {
            if (_passing.Count == 0 || __instance.floorContact == null || __instance.rigidbody2D == null) return;
            if (__instance.playerID == NetManager.OwnSlot && OwnActionPrediction.GoesWithHosts) return;
            foreach (var pair in _passing)
            {
                if (pair.IsThing && ReferenceEquals(pair.Who, __instance) && !IsGone(pair)) WalksAgainst(__instance, pair);
                if (!ReferenceEquals(pair.Who, __instance) || pair.IsThing || pair.Other != null || IsGone(pair) || pair.Puppet != null && pair.Puppet.Glides
                    || Physics2D.GetIgnoreLayerCollision(pair.Wizard.gameObject.layer, pair.Enemy.gameObject.layer)) continue;
                Vector2 between = pair.Enemy.bounds.center - pair.Wizard.bounds.center, to = between - WizardCopies.StillOff(__instance.playerID);
                Vector2 speed = __instance.rigidbody2D.velocity;
                // How far the host's is from that body: as this one, and by how much more it is from its middle.
                float least = Overlap.StopsFrom(__instance.fsm?.currentState is Player.SkillState || __instance.fsm?.currentStateName == "Run", Apart(pair.Wizard, pair.Enemy) + to.magnitude - between.magnitude);
                if (__instance.fsm?.currentState is Player.SkillState) to += WizardCopies.HostWentInCast(__instance.playerID); // from where it was thrown, not from where it has slid to
                if (!Overlap.Stops(ref speed.x, ref speed.y, to.x, to.y, pair.Enemy.bounds.extents.x + pair.Wizard.bounds.extents.x, least)) continue;
                __instance.rigidbody2D.velocity = speed;
#if DEBUG
                LungesStopped++;
#endif
                ThrottledLog.Info("lunge-stopped", $"[Overlap] Wizard {__instance.playerID} is thrown against an enemy in the same place, at {(Vector2)__instance.transform.position}: stopped as the host's");
            }
        }

        // It may still be in the thing as the stun ends, and walks by itself from then on. The host's is held up at the edge: seen from where that one is, as at the pillars.
        private static void WalksAgainst(Player wizard, Pair pair)
        {
            if (Physics2D.GetIgnoreLayerCollision(pair.Wizard.gameObject.layer, pair.Enemy.gameObject.layer)) return;
            Vector2 at = (Vector2)pair.Wizard.bounds.center + (wizard.playerID == NetManager.OwnSlot ? OwnActionPrediction.StillOff : WizardCopies.StillOff(wizard.playerID));
            Vector2 speed = wizard.rigidbody2D.velocity;
            Bounds thing = pair.Enemy.bounds;
            if (Overlap.StopsAtBox(ref speed.x, ref speed.y, at.x, at.y, thing.min.x, thing.min.y, thing.max.x, thing.max.y, pair.Wizard.bounds.extents.x)) wizard.rigidbody2D.velocity = speed;
        }

        private static void OnSceneLoaded(string scene) => _passing.RemoveAll(IsGone);

        private static void OnSessionEnd()
        {
            foreach (var pair in _passing)
                if (!IsGone(pair)) Physics2D.IgnoreCollision(pair.Wizard, pair.Enemy, false);
            _passing.Clear();
            System.Array.Clear(_near, 0, _near.Length);
#if DEBUG
            Count = WizardCount = ThingCount = LungesStopped = 0;
#endif
        }

        private static bool IsGone(Pair pair) => pair.Wizard == null || pair.Enemy == null;

        private static void BeforeStep(Player __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || __instance.floorContact == null) return;
            Collider2D? feet = null;
            foreach (var one in EnemyStateSync.Gliding)
                if (one.NetId is EnemyNetId dead && dead != null) Look(__instance, ref feet, dead);
            bool isOwn = __instance.playerID == NetManager.OwnSlot;
            for (int i = _passing.Count - 1; i >= 0; i--)
            {
                var pair = _passing[i];
                if (!IsGone(pair))
                {
                    if (!ReferenceEquals(pair.Who, __instance)) continue; // in the step of that one
                    float apart = Apart(pair.Wizard, pair.Enemy);
                    bool passes = pair.IsThing ? Overlap.PassesThing(true, apart, IsLed(__instance)) : pair.Other is { } other ? Overlap.WizardsPass(true, apart, IsLed(__instance) || IsLed(other))
                        : Overlap.Passes(true, apart, pair.Puppet != null && pair.Puppet.Glides, IsLed(__instance));
                    if (passes && AreThere(pair.Wizard, pair.Enemy)) continue;
                    Physics2D.IgnoreCollision(pair.Wizard, pair.Enemy, false);
                }
                _passing.RemoveAt(i);
            }

            Vector2 at = __instance.transform.position;
            foreach (var puppet in EnemyStateSync.Puppets)
                if (puppet != null && ((Vector2)puppet.transform.position - at).sqrMagnitude <= Near * Near) Look(__instance, ref feet, puppet);
            if (IsLed(__instance)) // whoever walks by itself is held up by one that lies there, as on the host
                foreach (var dead in EnemyStateSync.Fallen)
                    if (dead != null && !dead.Glides && ((Vector2)dead.transform.position - at).sqrMagnitude <= Near * Near) Look(__instance, ref feet, dead);
            foreach (var other in GameController.playerScripts)
                if (other != null && other.playerID < __instance.playerID && ((Vector2)other.transform.position - at).sqrMagnitude <= Near * Near)
                    LookAtFriend(__instance, ref feet, other);
            if (IsLed(__instance)) LookAtThings(__instance, ref feet);
        }

        private static void LookAtThings(Player wizard, ref Collider2D? own)
        {
            if (own == null) own = wizard.floorContact.GetComponent<Collider2D>();
            if (own == null || !own.enabled || own.isTrigger) return;
            int meets = 0;
            for (int layer = 0; layer < 32; layer++)
                if (!Physics2D.GetIgnoreLayerCollision(own.gameObject.layer, layer)) meets |= 1 << layer;
            var solid = new ContactFilter2D { useTriggers = false };
            solid.SetLayerMask(meets);
            int count = Physics2D.OverlapCircle(own.bounds.center, own.bounds.extents.x + Overlap.Touches, solid, _near);
            for (int i = 0; i < count; i++)
            {
                var body = _near[i];
                _near[i] = null!;
                if (!IsThing(body) || !AreThere(own, body) || !Overlap.PassesThing(false, Apart(own, body), true) || IsPassing(own, body)) continue;
                Physics2D.IgnoreCollision(own, body, true);
                _passing.Add(new Pair { Wizard = own, Who = wizard, Enemy = body, IsThing = true });
#if DEBUG
                ThingCount++;
#endif
                ThrottledLog.Info("thing-overlap", $"[Overlap] Wizard {wizard.playerID} and {body.attachedRigidbody.name} stand in each other's way, at {(Vector2)wizard.transform.position}: they pass");
            }
        }

        // Wizards and enemies have their lines above, pillars theirs in RisingPillars.cs.
        private static bool IsThing(Collider2D solid)
        {
            var body = solid.attachedRigidbody;
            if (body == null || body.bodyType == RigidbodyType2D.Static || body.GetComponent<Player>() != null || body.GetComponent<EarthPillar>() != null
                || body.GetComponent<ExplosiveBarrel>() != null) return false;
            var enemy = body.GetComponent<Enemy>();
            return enemy == null || enemy.floorContact != null && enemy.floorContact.layer != solid.gameObject.layer; // the box with which the ice boss pushes everybody aside
        }

        private static void LookAtFriend(Player wizard, ref Collider2D? own, Player other)
        {
            if (!IsLed(wizard) && !IsLed(other) || other.floorContact == null) return;
            if (own == null) own = wizard.floorContact.GetComponent<Collider2D>();
            var body = other.floorContact.GetComponent<Collider2D>();
            if (own == null || body == null || !AreThere(own, body) || !Overlap.WizardsPass(false, Apart(own, body), true) || IsPassing(own, body)) return;
            Physics2D.IgnoreCollision(own, body, true);
            _passing.Add(new Pair { Wizard = own, Who = wizard, Enemy = body, Other = other });
#if DEBUG
            WizardCount++;
#endif
            ThrottledLog.Info("wizards-overlap", $"[Overlap] Wizards {wizard.playerID} and {other.playerID} stand in each other's way, at {(Vector2)wizard.transform.position}: they pass");
        }

        private static bool IsLed(Player wizard) => wizard.playerID == NetManager.OwnSlot ? OwnActionPrediction.GoesWithHosts : WizardCopies.GoesWithHosts(wizard.playerID);

        private static void Look(Player wizard, ref Collider2D? own, EnemyNetId puppet)
        {
            if (puppet.Entity == null || puppet.Entity.floorContact == null || HoldsNobody(puppet.Entity)) return;
            foreach (var body in BodiesOf(puppet)) Look(wizard, ref own, puppet, body);
            if (LastBossPuppet.BodyOfBarrier(puppet.Entity) is Collider2D barrier) Look(wizard, ref own, puppet, barrier);
        }

        private static void Look(Player wizard, ref Collider2D? own, EnemyNetId puppet, Collider2D body)
        {
            if (own == null) own = wizard.floorContact.GetComponent<Collider2D>();
            if (own == null || body == null || !AreThere(own, body) || !Overlap.Passes(false, puppet.Glides ? 0f : Apart(own, body), puppet.Glides,
                    IsLed(wizard))
                || IsPassing(own, body)) return;
            Physics2D.IgnoreCollision(own, body, true);
            _passing.Add(new Pair { Wizard = own, Who = wizard, Enemy = body, Puppet = puppet });
#if DEBUG
            Count++;
#endif
            ThrottledLog.Info("body-overlap", $"[Overlap] Wizard {wizard.playerID} and {puppet.Entity.GetType().Name} {puppet.Id} "
                + $"{(puppet.Glides ? puppet.HostDead ? "that died" : "that was stopped" : IsLed(wizard) ? "stand in each other's way" : "are in the same place")}, at {(Vector2)wizard.transform.position}: they pass");
        }

        /// <summary>The body of an enemy is so near one of these two places of the own wizard that it can have held or pushed it there.</summary>
        internal static bool IsBodyNear(Player own, Vector2 here, Vector2 there)
        {
            if (own.floorContact == null) return false;
            Vector2 toFeet = own.floorContact.transform.position - own.transform.position;
            foreach (var puppet in EnemyStateSync.Puppets)
            {
                if (puppet == null || puppet.Entity == null || puppet.Entity.floorContact == null || HoldsNobody(puppet.Entity)) continue;
                foreach (var body in BodiesOf(puppet))
                    if (IsNear(body, here + toFeet, there + toFeet)) return true;
                if (IsNear(LastBossPuppet.BodyOfBarrier(puppet.Entity), here + toFeet, there + toFeet)) return true;
            }
            return false;
        }

        private static bool IsNear(Collider2D? body, Vector2 here, Vector2 there)
        {
            if (body == null || !body.enabled || body.isTrigger || !body.gameObject.activeInHierarchy) return false;
            var bounds = body.bounds;
            return IsNear(bounds, here) || IsNear(bounds, there);
        }

        // Wizards walk through practice dummies (TrainingDummies.cs), so one near by is never why a wizard is somewhere else.
        private static bool HoldsNobody(Entity body) => body is TrainingDummy || WizardHelpers.IsOne(body);

        // Most enemies have one body. The lightning boss has a second one that stays solid when an attack takes the first away. The last boss's is off while his barrier
        // is up, which has a body of its own: a wizard that a spin had led into it was pushed out at the top on its own screen and at the bottom on the host, and
        // the barrier held it there for 0.7 s, until it broke (playthrough-rush 2026-12-29_03-58-37, 422.9 s). Read in the prefabs.
        private static Collider2D[] BodiesOf(EnemyNetId puppet)
        {
            if (puppet.Bodies != null) return puppet.Bodies;
            var feet = puppet.Entity.floorContact;
            return puppet.Bodies = System.Array.FindAll(puppet.Entity.GetComponentsInChildren<Collider2D>(true), c => !c.isTrigger && c.gameObject.layer == feet.layer);
        }

        private static bool IsNear(Bounds body, Vector2 place) =>
            body.SqrDistance(new Vector3(place.x, place.y, body.center.z)) <= LedBack.Reach * LedBack.Reach;

        // Without a lambda, which would make garbage in every step of every wizard.
        private static bool IsPassing(Collider2D own, Collider2D body)
        {
            foreach (var pair in _passing)
                if (pair.Wizard == own && pair.Enemy == body) return true;
            return false;
        }

        private static bool AreThere(Collider2D one, Collider2D other) =>
            one.enabled && other.enabled && !one.isTrigger && !other.isTrigger && one.gameObject.activeInHierarchy && other.gameObject.activeInHierarchy;

        private static float Apart(Collider2D one, Collider2D other)
        {
            var distance = one.Distance(other);
            return distance.isValid ? distance.distance : float.MaxValue;
        }
    }
}
