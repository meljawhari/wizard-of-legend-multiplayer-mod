using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // Relics that make something appear by chance, at a moment that no input names: every screen rolled
    // for itself, while only the host's meteor hurts and only the host's explosion clears the room. The
    // host decides alone and says which relic, where, and on whom (LootEvent kind 15); guests show it.
    //   - RandomDisasters: meteors, boulders, a blizzard, a pressure wave or lightning, every few
    //     seconds. The host sends a seed; kind, number and places follow from it (AttackDice).
    //     The game strikes around the camera. Here every player has one, so it is around the wizard that
    //     carries the relic, or around the nearest living one if that wizard is dead.
    //   - ExplosionOnKillChance (also ExplosionOnKill), FreezeOnKillChance: where an enemy died.
    //   - FireBombChance, FireBombChanceOnBasic: a bomb on whoever was hit.
    //   - MindControlOnHurt: the enemy that hurt the wizard fights for the wizards for a while.
    //   - AoEStatusEffects: a burst around whoever began to burn, freeze and so on. Only the host's enemies do that
    //     in the game's own code, so guests saw no burst at all.
    //   - FrostAura, LightningAura, PoisonAura, WindAuraItem: the field around the wizard strikes somebody in it now and then.
    //   - RootShield rolls nothing: its pillars rise around the wizard that was hit, but not where something stands. Each screen had the
    //     wizard a little elsewhere just after a dash, so others rose there (relics-duel-2 2026-12-27_14-05-49, 154 s). Each pillar is told.
    [ModFeature]
    internal static class RelicStrikes
    {
        private const int NoTarget = -1; // below: -2 - slot of a wizard; from 0 on an enemy's id
        private const int MaxName = 64;

        private static bool _showing;     // guest: what the host said
        private static Vector2 _centre;   // of the disaster that starts now
        private static Item? _bombRelic;  // host: its roll for a bomb runs

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(RelicStrikes), name);
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(RandomDisasters), "SpawnDisaster"),
                    prefix: Own(nameof(DisasterPrefix)), transpiler: Own(nameof(UseCentre)));
                h.Patch(AccessTools.Method(typeof(ExplosionOnKillChance), "CreateExplosion"), prefix: Own(nameof(ExplosionPrefix)));
                h.Patch(AccessTools.Method(typeof(FreezeOnKillChance), "FreezeEntity"), prefix: Own(nameof(FreezePrefix)));
                foreach (var relic in new[] { typeof(FireBombChance), typeof(FireBombChanceOnBasic) })
                    h.Patch(AccessTools.Method(relic, "OnTakeDamage"),
                        prefix: Own(nameof(BombRollPrefix)), finalizer: Own(nameof(BombRollFinalizer)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(FireBomb), "SpawnFireBomb"), prefix: Own(nameof(BombPrefix)));
                h.Patch(AccessTools.Method(typeof(MindControlOnHurt), "OnTakeDamageActual"),
                    prefix: Own(nameof(CharmPrefix)), transpiler: Own(nameof(UseDecidedRoll)));
                h.Patch(AccessTools.Method(typeof(AoEStatusEffects), "OnDoTEvent"),
                    prefix: Own(nameof(BurstPrefix)), transpiler: Own(nameof(UseDecidedRoll)));
                h.Patch(AccessTools.Method(typeof(RootShield), "CreateVineTrap"),
                    prefix: Own(nameof(PillarPrefix)), postfix: Own(nameof(PillarPostfix)), transpiler: Own(nameof(HostFoundRoom)));
                h.Patch(AccessTools.Method(typeof(FrostField), "Update"), prefix: Own(nameof(FieldPrefix)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(FrostField), "FreezeLocation"), prefix: Own(nameof(FrostPrefix)));
                h.Patch(AccessTools.Method(typeof(LightningStorm), "Update"), prefix: Own(nameof(FieldPrefix)));
                h.Patch(AccessTools.Method(typeof(LightningStorm), "StrikeLocation"), prefix: Own(nameof(LightningPrefix)));
                foreach (var field in new[] { typeof(PoisonField), typeof(WindField) })
                    h.Patch(AccessTools.Method(field, "Update"), prefix: Own(nameof(FieldPrefix)), postfix: Own(nameof(FieldPostfix)));
            };
        }

        // -- Host -------------------------------------------------------------------------------

        [HarmonyPriority(Priority.First)] // before AttackDice asks for the seed
        private static bool DisasterPrefix(RandomDisasters __instance)
        {
            if (!NetManager.SessionActive || _showing) return true;
            if (IsGuest) return false;
            var wizard = __instance.parentEntity as Player;
            if (wizard == null) return true;
            _centre = CentreFor(wizard);
            int seed = Random.Range(int.MinValue, int.MaxValue);
            AttackDice.Give(__instance, seed);
            Tell(__instance, wizard, "", seed, _centre, NoTarget);
            return true;
        }

        private static Vector2 CentreFor(Player carrier)
        {
            Vector2 at = carrier.transform.position;
            if (!carrier.IsDead) return at;
            Player? nearest = null;
            foreach (var other in GameController.playerScripts)
                if (other != null && !other.IsDead && (nearest == null || Distance(other) < Distance(nearest))) nearest = other;
            return nearest != null ? (Vector2)nearest.transform.position : at;

            float Distance(Player other) => Vector2.Distance(at, other.transform.position);
        }

        private static IEnumerable<CodeInstruction> UseCentre(IEnumerable<CodeInstruction> code)
        {
            var camera = AccessTools.PropertyGetter(typeof(CameraController), "V2Position");
            foreach (var instruction in code)
            {
                if (instruction.Calls(camera)) instruction.operand = AccessTools.Method(typeof(RelicStrikes), nameof(Centre));
                yield return instruction;
            }
        }

        private static Vector2 Centre() => NetManager.SessionActive ? _centre : CameraController.V2Position;

        private static bool ExplosionPrefix(Item __instance, string __0, Vector2 __1) => Decide(__instance, __0, __1);

        private static bool FreezePrefix(Item __instance, Vector2 __0) => Decide(__instance, "", __0);

        private static bool Decide(Item relic, string skill, Vector2 at)
        {
            if (_showing) return true;
            if (IsGuest) return false;
            Tell(relic, relic.parentEntity as Player, skill, 0, at, NoTarget);
            return true;
        }

        private static readonly AccessTools.FieldRef<RootShield, VineTrap> LastPillar = AccessTools.FieldRefAccess<RootShield, VineTrap>("currentVT");

        private static bool PillarPrefix(RootShield __instance, out VineTrap? __state)
        {
            __state = LastPillar(__instance);
            return !IsGuest || _showing;
        }

        private static void PillarPostfix(RootShield __instance, Vector2 __0, VineTrap? __state)
        {
            if (LastPillar(__instance) != __state) Tell(__instance, __instance.parentEntity as Player, "", 0, __0, NoTarget);
        }

        private static IEnumerable<CodeInstruction> HostFoundRoom(IEnumerable<CodeInstruction> code)
        {
            var check = AccessTools.Method(typeof(Globals), "CheckCircle", new[] { typeof(Vector3), typeof(float), typeof(LayerMask) });
            foreach (var instruction in code)
            {
                if (instruction.Calls(check)) instruction.operand = AccessTools.Method(typeof(RelicStrikes), nameof(HasRoom));
                yield return instruction;
            }
        }

        private static bool HasRoom(Vector3 at, float radius, LayerMask layers) => _showing || Globals.CheckCircle(at, radius, layers);

        private static bool BombRollPrefix(Item __instance)
        {
            if (IsGuest) return false;
            _bombRelic = __instance;
            return true;
        }

        private static void BombRollFinalizer() => _bombRelic = null;

        // Also called by arcana, which every screen casts itself.
        private static void BombPrefix(Vector3 __0, string __2, Entity __3)
        {
            if (_bombRelic == null || __3 == null) return;
            int target = NumberOf(__3);
            if (target != NoTarget) Tell(_bombRelic, _bombRelic.parentEntity as Player, __2, 0, __0, target);
        }

        private static int NumberOf(Entity target)
        {
            if (target is Player wizard) return -2 - wizard.playerID;
            var netId = target.GetComponent<EnemyNetId>();
            return netId != null ? netId.Id : NoTarget;
        }

        private static readonly FieldInfo CharmChance = AccessTools.Field(typeof(MindControlOnHurt), "charmChance");

        // __1: whoever hurt the wizard. The game charms only ordinary enemies.
        private static bool CharmPrefix(MindControlOnHurt __instance, Entity __1)
        {
            if (!NetManager.SessionActive || _showing) return true;
            if (IsGuest || Random.value > (float)CharmChance.GetValue(null)) return false;
            var netId = __1 is Enemy && !(__1 is Boss) && !(__1 is MiniBoss) ? __1.GetComponent<EnemyNetId>() : null;
            if (netId != null) Tell(__instance, __instance.parentEntity as Player, "", 0, __1.transform.position, netId.Id);
            return true;
        }

        private static IEnumerable<CodeInstruction> UseDecidedRoll(IEnumerable<CodeInstruction> code)
        {
            var roll = AccessTools.PropertyGetter(typeof(Random), "value");
            foreach (var instruction in code)
            {
                if (instruction.Calls(roll)) instruction.operand = AccessTools.Method(typeof(RelicStrikes), nameof(DecidedRoll));
                yield return instruction;
            }
        }

        private static readonly FieldInfo BurstChance = AccessTools.Field(typeof(AoEStatusEffects), "activationChance");
        private static readonly FieldInfo BurstPause = AccessTools.Field(typeof(AoEStatusEffects), "cdStopwatch");

        // The game's own conditions, before its roll. __1: what began, __3: on whom.
        private static bool BurstPrefix(AoEStatusEffects __instance, AttackInfo __0, ElementType __1, Entity __3)
        {
            if (!NetManager.SessionActive || _showing) return true;
            if (IsGuest || ((ChaosQuickStopwatch)BurstPause.GetValue(__instance)).IsRunning) return false;
            var carrier = __instance.parentEntity as Player;
            if (carrier == null || __3 == null || __3.dotManager == null || __0.isStatusEffect || __0.skillCategory != carrier.skillCategory
                || __0.skillID.StartsWith(__instance.ID) || Random.value > (float)BurstChance.GetValue(null)) return false;
            // The game makes no burst around somebody who is frozen already.
            if (__1 != ElementType.Water || !__3.fsm.currentStateName.Contains("Frozen"))
                Tell(__instance, carrier, "", (int)__1, __3.hurtBoxTransform.position, NumberOf(__3));
            return true;
        }

        // In a session it is decided before the game's method runs.
        private static float DecidedRoll() => NetManager.SessionActive ? 0f : Random.value;

        // The fields around a wizard. Poison and wind note where they strike in atkPosition, which the game uses for nothing else.
        private static bool FieldPrefix(MonoBehaviour __instance)
        {
            if (IsGuest) return false;
            if (NetManager.SessionActive && (__instance is PoisonField || __instance is WindField)) StruckAt(__instance).SetValue(__instance, Nowhere);
            return true;
        }

        private static readonly Vector2 Nowhere = new Vector2(1e6f, 1e6f);

        private static FieldInfo StruckAt(MonoBehaviour field) => AccessTools.Field(field.GetType(), "atkPosition");

        private static void FieldPostfix(MonoBehaviour __instance)
        {
            if (!NetManager.IsHost || !NetManager.SessionActive) return; // nor once the session is over: its count begins anew with the next one
            var at = (Vector2)StruckAt(__instance).GetValue(__instance);
            if (at == Nowhere) return;
            string relic = __instance is PoisonField ? PoisonAura.staticID : WindAuraItem.staticID;
            int way = 0;
            if (__instance is WindField)
            {
                var blows = (Vector2)GustWay.GetValue(__instance);
                way = Heading.Of(blows.x, blows.y);
                // Its channel asks the walls how far it reaches when it starts, and the host's answer goes by this number (WallReach.cs).
                int count = ++_gusts;
                if (Gust.GetValue(__instance) is AirChannel channel && channel != null) AttackDice.Give(channel, GustSeed(count));
                way |= count << 8;
            }
            Tell(relic, __instance.GetComponentInParent<Player>(), "", way, at, NoTarget);
        }

        // In versus the game's field also picks the wizard that carries it. From its place to its place there is no way, and the gust stays there. A guest has
        // that wizard a hair elsewhere, found a way in that, and its gust flew off (relics-duel-4 2026-12-28_15-20-18, 34.6 s). So the host tells the way.
        private static readonly FieldInfo GustWay = AccessTools.Field(typeof(WindField), "attackVector");

        private static readonly FieldInfo Gust = AccessTools.Field(typeof(WindField), "currentAC");
        private static int _gusts; // on the host, of this session

        private static void OnSessionEnd()
        {
            _gusts = 0;
#if DEBUG
            Strikes.Clear();
#endif
        }

        private static int GustSeed(int count) => AttackRolls.OfThing(count, 0).Seed;

        private static void FrostPrefix(FrostField __instance, Vector2 __0)
        {
            if (!_showing) Tell(FrostAura.staticID, __instance.GetComponentInParent<Player>(), "", 0, __0, NoTarget);
        }

        private static void LightningPrefix(LightningStorm __instance, Vector2 __0)
        {
            if (!_showing) Tell(LightningAura.staticID, __instance.GetComponentInParent<Player>(), "", 0, __0, NoTarget);
        }

        private static void Tell(Item relic, Player? carrier, string skill, int seed, Vector2 at, int target) =>
            Tell(relic.ID, carrier, skill, seed, at, target);

        private static void Tell(string relic, Player? carrier, string skill, int seed, Vector2 at, int target)
        {
            if (!NetManager.IsHost || carrier == null) return;
            Struck(carrier, relic, at);
            RunRestore.TellIfNew(carrier.playerID, relic);
            PickupSyncPatch.SendEvent(PickupSyncPatch.KindStrike, (byte)carrier.playerID, w =>
            {
                w.Write(relic);
                w.Write(skill);
                w.Write(seed);
                w.Write(at.x);
                w.Write(at.y);
                w.Write(target);
            });
        }

        private static void Struck(Player carrier, string relic, Vector2 at)
        {
            ThrottledLog.Info("relic-strike", $"[Relic] P{carrier.playerID} {relic} strikes at {at}");
#if DEBUG
            string key = $"P{carrier.playerID}.strikes|{relic}";
            Strikes.TryGetValue(key, out int before);
            Strikes[key] = before + 1;
#endif
        }

#if DEBUG
        /// <summary>How often each relic struck here: told on the host, shown on a guest. For the relic sweep.</summary>
        internal static readonly SortedDictionary<string, int> Strikes = new SortedDictionary<string, int>();

        internal static int StrikesOf(int slot, string relic) => Strikes.TryGetValue($"P{slot}.strikes|{relic}", out int count) ? count : 0;
#endif

        // -- Guest ------------------------------------------------------------------------------

        // From PickupSyncPatch.
        internal static void Show(Player? carrier, BinaryReader r)
        {
            string id = WireRead.Name(r, MaxName), skill = WireRead.Name(r, MaxName);
            int seed = r.ReadInt32();
            var at = new Vector2(WireRead.Finite(r), WireRead.Finite(r));
            int target = r.ReadInt32();
            if (!IsGuest || carrier == null || LoadingScreen.loading || NetManager.PendingSceneName != null) return; // of another floor
            RunRestore.PutOnIfTold(carrier, id);
            _showing = true;
            try
            {
                if (ShowField(carrier, id, at, seed)) return;
                var relic = RelicOf(carrier, id);
                if (relic == null) return; // lost here a moment ago, and the list says so soon
                Struck(carrier, id, at);
                switch (relic)
                {
                    case RandomDisasters _:
                        _centre = at;
                        AttackDice.Give(relic, seed);
                        Call(relic, "SpawnDisaster");
                        break;
                    case ExplosionOnKillChance _: Call(relic, "CreateExplosion", skill, at); break;
                    case FreezeOnKillChance _: Call(relic, "FreezeEntity", at); break;
                    case FireBombChance _: Bomb(carrier, skill, target, 0.8f); break; // the fuses are the game's
                    case FireBombChanceOnBasic _: Bomb(carrier, skill, target, 0.5f); break;
                    case MindControlOnHurt _:
                        var charmed = target >= 0 ? EnemyStateSync.EntityOf(target) : null;
                        if (charmed != null) Call(relic, "OnTakeDamageActual", null, charmed);
                        break;
                    case RootShield _: Call(relic, "CreateVineTrap", at); break;
                    case AoEStatusEffects _: Burst(relic, carrier, (ElementType)seed, target); break;
                }
            }
            finally { _showing = false; }
        }

        private static void Call(Item relic, string method, params object?[] with) =>
            AccessTools.Method(relic.GetType(), method).Invoke(relic, with);

        private static void Bomb(Player carrier, string skill, int target, float fuse)
        {
            var on = EntityOf(target);
            if (on == null || on.hurtBoxTransform == null) return;
            FireBomb.SpawnFireBomb(on.hurtBoxTransform.position, carrier.skillCategory, skill, on, fuse, false, null);
        }

        // Also one that the blow killed at which the relic woke: the host's bomb hangs on it, or its burst comes there, all the same.
        private static Entity? EntityOf(int target)
        {
            var wizards = GameController.playerScripts;
            int slot = -2 - target;
            return target >= 0 ? EnemyStateSync.EntityOrFallen(target) : slot >= 0 && slot < wizards.Length ? wizards[slot] : null;
        }

        private static void Burst(Item relic, Player carrier, ElementType began, int target)
        {
            var on = EntityOf(target);
            if (on == null || on.hurtBoxTransform == null || on.dotManager == null || on.fsm == null) return;
            ((ChaosQuickStopwatch)BurstPause.GetValue(relic)).IsRunning = false; // the host's counts
            var cause = new AttackInfo { skillCategory = carrier.skillCategory, skillID = "", elementType = began, targetNames = new List<string>() };
            Call(relic, "OnDoTEvent", cause, began, carrier, on);
        }

        private static readonly FieldInfo FrostBox = AccessTools.Field(typeof(FrostField), "atkBox");

        // False: the relic is none of the fields. The field itself is on its way with the relic.
        private static bool ShowField(Player carrier, string id, Vector2 at, int seed)
        {
            if (id == FrostAura.staticID)
            {
                var frost = carrier.GetComponentInChildren<FrostField>();
                if (frost == null || (Attack)FrostBox.GetValue(frost) == null) return true; // its Start is still to come
                AccessTools.Method(typeof(FrostField), "FreezeLocation").Invoke(frost, new object[] { at });
            }
            else if (id == LightningAura.staticID)
            {
                var storm = carrier.GetComponentInChildren<LightningStorm>();
                if (storm == null) return true;
                AccessTools.Method(typeof(LightningStorm), "StrikeLocation").Invoke(storm, new object[] { at });
            }
            else if (id == PoisonAura.staticID)
                PoolManager.GetPoolItem<AttackGeneric>().CircleAttack(at, carrier.skillCategory, id, 1, false, 0.5f, 0f); // as the game's field
            else if (id == WindAuraItem.staticID)
            {
                Heading.Read((byte)seed, out float x, out float y);
                var way = new Vector2(x, y);
                var gust = Globals.ChaosInst<AirChannel>(AirChannel.Prefab, null, at - way, Globals.GetRotationQuaternion(way));
                gust.attack.SetAttackInfo(carrier.skillCategory, id, 1, false);
                gust.attack.knockbackOverwriteVector = way;
                gust.targetVector = way;
                gust.useShockwaveEffect = true;
                AttackDice.Give(gust, GustSeed(seed >> 8));
            }
            else return false;
            Struck(carrier, id, at);
            return true;
        }

        internal static Item? RelicOf(Player wizard, string id)
        {
            if (wizard.inventory == null) return null;
            if (wizard.inventory.itemDict.TryGetValue(id, out Item relic)) return relic;
            foreach (Item group in wizard.inventory.itemDict.Values)
                if (RunRestore.PartsOf(group) is Inventory parts && parts.itemDict.TryGetValue(id, out Item part)) return part;
            return null;
        }
    }
}
