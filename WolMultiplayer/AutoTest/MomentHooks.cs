#if DEBUG
using UnityEngine;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// Host: lets something happen to a wizard in the frame of the call, as the game does it. For `moments`, and for whoever finds the moment itself.
    /// </summary>
    internal static class MomentHooks
    {
        internal const float FreezeSec = 0.6f;
        private const string Name = "Moment";
        private const int HealBy = 5;

        /// <summary>False: the game lets nothing touch this wizard now (in the air, in a dash, fallen, before the bell).</summary>
        internal static bool CanBeHit(int slot)
        {
            var wizard = GameController.playerScripts[slot];
            if (wizard == null || wizard.IsDead || wizard.health.invulnerable) return false;
            string state = wizard.fsm.currentStateName;
            return state != "Dead" && state != "Fall" && state != "TeleToLoc" && state != "Paused";
        }

        /// <summary>
        /// Blow (stuns), Scratch (hurts only), Poison, Freeze, Death, Fall, Grab, Push, Heal (after a blow, in the same frame). False: nothing was done, see <see cref="CanBeHit"/>, or a shield took it. The game puts a wizard into ice
        /// at the start of its next frame, and the lance of a grab arrives a few frames later (GrabSync.IsHeld says when).
        /// </summary>
        internal static bool Apply(MomentThing what, int slot)
        {
            if (!CanBeHit(slot)) return false;
            // The ghost of each death is the game's own garbage, as in play (O626). Booked to the test it was the most of what "autotest" made in moments-1.
            Pump.Garbage?.GamesWork(System.GC.GetTotalMemory(false));
            try { return Do(what, GameController.playerScripts[slot]); }
            finally { Pump.Garbage?.PutAside(GamesRow, System.GC.GetTotalMemory(false)); }
        }

        internal const string GamesRow = "the game at a test's blow";

        private static bool Do(MomentThing what, Player wizard)
        {
            switch (what)
            {
                case MomentThing.Blow: return Hit(wizard, new AttackInfo { canHitStun = true, hitStunDurationModifier = 1f });
                case MomentThing.Scratch: return Hit(wizard, new AttackInfo());
                case MomentThing.Freeze: return Hit(wizard, new AttackInfo { elementType = ElementType.Water, freezeChance = 1e6f, freezeDuration = FreezeSec });
                case MomentThing.Poison: return Hit(wizard, new AttackInfo { elementType = ElementType.Earth, poisonChance = 1e6f, poisonLevel = 1 });
                case MomentThing.Heal:
                    bool hurt = Hit(wizard, new AttackInfo { canHitStun = true, hitStunDurationModifier = 1f });
                    wizard.health.RestoreHealth(HealBy, true, true, false, true);
                    return hurt;
                case MomentThing.Push: Shove(wizard); return true;
                case MomentThing.Death:
                    HurtRelics.ForgetBlow(wizard); // the random players are dealt every relic
                    wizard.health.CurrentHealthValue = 0;
                    wizard.fsm.ChangeState("Dead");
                    return true;
                case MomentThing.Fall: wizard.fsm.ChangeState("Fall", true); return true;
                case MomentThing.Grab: ThrowLance(wizard); return true;
                default: return false;
            }
        }

        /// <summary>Host: a fallen wizard lives again where it lies, through a portal, as by souls or a potion in play. There the portal belongs to a teleport, and guests show it if the host has
        /// counted one (WizardMoves.CameByTeleport). A portal alone was on the host's screen only, ten times in one run (moments-random-fight 2026-12-30_20-48-26, 93.1 s).</summary>
        internal static void Rise(Player wizard)
        {
            wizard.ResetPlayer(false, true, true, true);
            Player.SpawnAllyPortal(wizard.transform.position, 1f, true);
            WizardMoves.Count(wizard.playerID);
        }

        /// <summary>A fallen wizard gets up where it lies, and every wizard is whole again. Ice and a pit let go by themselves; ask <see cref="IsBack"/>.
        /// In versus nobody gets up before the next round.</summary>
        internal static void BringBack(int slot)
        {
            var wizard = GameController.playerScripts[slot];
            if (wizard == null) return;
            if (wizard.IsDead)
            {
                if (Globals.IsPvPScene) return;
                Rise(wizard);
            }
            wizard.health.CurrentHealthValue = (int)wizard.health.healthStat.ModifiedValue;
        }

        internal static bool IsBack(int slot)
        {
            var wizard = GameController.playerScripts[slot];
            return wizard != null && !wizard.IsDead && (wizard.fsm.currentStateName == "Idle" || wizard.fsm.currentStateName == "Run");
        }

        /// <summary>A blow that throws nobody and stuns so many times as long as an ordinary one.</summary>
        internal static bool Stun(int slot, float times) =>
            CanBeHit(slot) && Hit(GameController.playerScripts[slot], new AttackInfo { canHitStun = true, hitStunDurationModifier = times });

        private static bool Hit(Player wizard, AttackInfo hit)
        {
            int before = wizard.health.CurrentHealthValue;
            var by = GameController.playerScripts[wizard.playerID == 0 ? 1 : 0];
            hit.entity = by;
            hit.skillID = Name;
            hit.skillCategory = by.skillCategory; // without it the game finds no numbers for its poison, and ends that in the next frame
            hit.damage = 1;
            hit.attackerPosition = by.transform.position;
            hit.targetPosition = wizard.transform.position; // else the spark of a parry is at the middle of nowhere (moments-random 2026-12-29_13-49-11, 319.6 s)
            wizard.health.TakeDamage(hit, by, hit.freezeChance > 0f || hit.poisonChance > 0f); // true: the chance is not lessened, as in ground-aims
            return wizard.health.CurrentHealthValue < before;
        }

        // As solid as an enemy's body, and half as fast as the air boss dashes (GrabProof). From the left: the enemy stands above.
        private static void Shove(Player wizard)
        {
            var ram = new GameObject("moment-shove") { layer = LayerMask.NameToLayer("EnemyFloorContact") };
            ram.transform.position = (Vector2)wizard.transform.position + 1.2f * Vector2.left;
            ram.AddComponent<CircleCollider2D>().radius = 0.5f;
            var body = ram.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.mass = 50f;
            body.freezeRotation = true;
            ram.AddComponent<Shover>();
            Object.Destroy(ram, 0.12f);
        }

        private sealed class Shover : MonoBehaviour
        {
            private void Update() => GetComponent<Rigidbody2D>().velocity = 25f * Vector2.right;
        }

        // As GrabProof does. Downwards: nobody stands there.
        private static void ThrowLance(Player wizard)
        {
            SyncRecorder.LanceThrown(wizard.playerID); // it is on this screen only
            Vector2 along = Vector2.down;
            Vector2 at = (Vector2)wizard.attackOriginTrans.position - along;
            var lance = ((GameObject)Object.Instantiate(IceLance.Prefab, at, Globals.GetRotationQuaternion(along))).GetComponent<IceLance>();
            lance.attackBox.SetAttackInfo(Enemy.globalEnemySkillCategory, "FrostLancerIceLance", 1, false);
            lance.attackBox.knockbackOverwriteVector = along;
            lance.moveVector = along;
            lance.moveSpeed = 20f;
            lance.flyTime = 0.25f;
            lance.anim.Play("Idle");
            lance.gameObject.AddComponent<PastShots>().Own = lance;
        }

        // It is there for the wizard. It met a fireball that had just been cast, and on the guests, who have no lance, that one hit the enemy
        // (moments-3 2026-12-28_13-36-38, 81.1 s).
        private sealed class PastShots : MonoBehaviour
        {
            internal Projectile Own = null!;

            private void LateUpdate() // before the next step of the bodies
            {
                var mine = GetComponentsInChildren<Collider2D>(true);
                foreach (var shot in SceneThings.All<Projectile>())
                {
                    if (shot == Own) continue;
                    foreach (var one in shot.GetComponentsInChildren<Collider2D>(true))
                        foreach (var own in mine) Physics2D.IgnoreCollision(own, one, true);
                }
            }
        }
    }
}
#endif
