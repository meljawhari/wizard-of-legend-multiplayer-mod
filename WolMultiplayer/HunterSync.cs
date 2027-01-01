using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The bomb that Magma Bomb Dash leaves behind flies to the nearest enemy, and so do the dragons of Aqua Dragon and Dragon Grade. Each
    // screen chose by its own picture: with two enemies about equally near, the guest's bomb burst at one and the host's at the other, or it
    // stayed where it was. So the host says whom each goes for. A guest's own ones start at once with their own choice and turn when the
    // host's is another. The damage is the host's in any case.
    // The host also says where a bomb bursts. A guest's burst when it reached somebody by itself, a few hundredths of a second later or sooner than the host's. If the
    // host's blow came first, its target was flung away and the guest's bomb flew after it: 0.44 s later and 2.9 units further on
    // (shots-apart-versus 2026-12-29_15-42-13, 149.0 s). One that is still under way now bursts at the host's word, there. One that was sooner had burst by itself: a friend's, 0.3 s before
    // the host's and 3.5 units away, as a blow had thrown the target on (playthrough-earth 2026-12-29_20-50-34, 120.4 s). It now stays with its target until the word is here. Found by coverage/nearest.tsv, which lists every such choice of the game.
    [ModFeature]
    internal static class HunterSync
    {
        private sealed class Hunter
        {
            public Component It = null!;
            public byte Caster, Kind, Number;
            public ushort Cast;
            public Entity? Host; // the host: whom it has named; a guest: whom the host has named
            public Vector2? Bursts; // guest: there the host's has burst
            public float ThereSince = -1f; // guest: it reached whom it goes for, and waits for the word
            public bool None;    // the host: it has said that it found nobody; a guest: the host's found nobody
        }

        private static readonly List<Hunter> _all = new List<Hunter>(); // oldest first
        private static readonly EarlyNews<ShotTarget> _words = new EarlyNews<ShotTarget>(); // one that is not made here yet
        private static readonly HunterNumbers[] _bombs = NewNumbers(), _dragons = NewNumbers();
        private static Player.SkillState? _maker; // the arcana that makes some right now

        private static readonly AccessTools.FieldRef<MagmaBomb, Entity?> BombsTarget = AccessTools.FieldRefAccess<MagmaBomb, Entity?>("currentEntity");
        private static readonly AccessTools.FieldRef<MagmaBomb, SpriteRenderer> Circle = AccessTools.FieldRefAccess<MagmaBomb, SpriteRenderer>("circleSprite");
        private static readonly AccessTools.FieldRef<MagmaBomb, ChaosQuickStopwatch> Looks = AccessTools.FieldRefAccess<MagmaBomb, ChaosQuickStopwatch>("targetStopwatch");
        private static readonly AccessTools.FieldRef<MagmaBomb, Movement> Moves = AccessTools.FieldRefAccess<MagmaBomb, Movement>("movement");
        private static readonly AccessTools.FieldRef<MagmaBomb, ChaosQuickStopwatch> Speeds = AccessTools.FieldRefAccess<MagmaBomb, ChaosQuickStopwatch>("moveStopwatch");
        private static readonly AccessTools.FieldRef<MagmaBomb, bool> AtFullSpeed = AccessTools.FieldRefAccess<MagmaBomb, bool>("moveCompleted");
        private static readonly AccessTools.FieldRef<MagmaBomb, bool> HasFormed = AccessTools.FieldRefAccess<MagmaBomb, bool>("primed");
        private static readonly AccessTools.FieldRef<MagmaBomb, int> FormsIn = AccessTools.FieldRefAccess<MagmaBomb, int>("primeStopwatchID");
        private static readonly MethodInfo Bursting = AccessTools.DeclaredMethod(typeof(MagmaBomb), "Detonate");
        private static readonly AccessTools.FieldRef<float> SlowSpeed = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(MagmaBomb), "minSpeed"));
        private static readonly AccessTools.FieldRef<AquaDragon, TargetInfo?> DragonsTarget = AccessTools.FieldRefAccess<AquaDragon, TargetInfo?>("closestTargetInfo");
        private static readonly AccessTools.FieldRef<AquaDragon, FSM?> DragonsStates = AccessTools.FieldRefAccess<AquaDragon, FSM?>("fsm");
        private static readonly AccessTools.FieldRef<AquaDragon.IdleState, ChaosQuickStopwatch> DragonLooks = AccessTools.FieldRefAccess<AquaDragon.IdleState, ChaosQuickStopwatch>("targetStopwatch");

        private static HunterNumbers[] NewNumbers()
        {
            var all = new HunterNumbers[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new HunterNumbers();
            return all;
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HunterSync), name);
            GoneThings.Sweep(_all, hunter => hunter.It == null);
            foreach (var maker in new[]
                     {
                         AccessTools.DeclaredMethod(typeof(Player.MagmaBombDash), "OnEnter"),
                         AccessTools.DeclaredMethod(typeof(Player.UseAquaDragon), "CreateAquaDragon"),
                         AccessTools.DeclaredMethod(typeof(Player.UseDragonGrade), "CreateSurge")
                     })
                h.Patch(maker, prefix: Own(nameof(Makes)), finalizer: Own(nameof(HasMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MagmaBomb), "Initialize"), postfix: Own(nameof(Made)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AquaDragon), "Initialize"), postfix: Own(nameof(Made)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MagmaBomb), "Update"), prefix: Own(nameof(BombLooks)), postfix: Own(nameof(BombLooked)));
            h.Patch(Bursting, prefix: Own(nameof(BombMayBurst)), postfix: Own(nameof(BombBurst)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AquaDragon), "UpdateTargetInfo"), postfix: Own(nameof(DragonLooked)));
        }

        private static void OnSessionEnd()
        {
            _all.Clear();
            _words.Clear();
            _maker = null;
            foreach (var numbers in _bombs) numbers.Forget();
            foreach (var numbers in _dragons) numbers.Forget();
        }

        /// <summary>A cast begins under the name of one that never was: its first one is the first again.</summary>
        internal static void NamedAgain(int slot)
        {
            _bombs[slot].Forget();
            _dragons[slot].Forget();
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Makes(Player.SkillState __instance) => _maker = __instance;
        private static void HasMade() => _maker = null;

        private static void Made(Component __instance)
        {
            if (!NetManager.SessionActive || _maker == null) return;
            int slot = _maker.parent.playerID;
            if (slot < 0 || slot >= NetManager.MaxSlots) return;
            Follow(__instance, slot, AttackDice.CastNumber(_maker));
        }

        /// <summary>From now on it goes for whom the host's does. The test calls it for one that no arcana made.</summary>
        internal static void Follow(Component it, int slot, ushort cast)
        {
            _all.RemoveAll(h => h.It == null);
            bool bomb = it is MagmaBomb;
            byte number = (bomb ? _bombs : _dragons)[slot].Next(cast);
            _all.Add(new Hunter { It = it, Caster = (byte)slot, Kind = bomb ? ShotTarget.Bomb : ShotTarget.Dragon, Cast = cast, Number = number });
            if (it is AquaDragon dragon) DragonFlights.Follow(dragon, (byte)slot, cast, number);
            _words.Show(Time.time, Heard);
        }

        /// <summary>Guest: whom the host's goes for.</summary>
        internal static void Show(ShotTarget word)
        {
            _words.Add(word, Time.time);
            _words.Show(Time.time, Heard);
        }

        private static bool Heard(ShotTarget word)
        {
            var hunter = _all.FindLast(h => h.It != null && h.Caster == word.Caster && h.Kind == (word.Kind == ShotTarget.BombBursts ? ShotTarget.Bomb : word.Kind) && h.Cast == word.Cast && h.Number == word.Round);
            if (word.Kind == ShotTarget.BombBursts)
            {
                if (hunter == null) return false;
                hunter.Bursts = new Vector2(word.X, word.Y); // in its next Update, once it knows whom the host's went for
                return true;
            }
            if (hunter != null && word.Target == ShotTarget.Nobody)
            {
                hunter.None = true;
                hunter.Host = null;
                FindsNone(hunter.It);
                return true;
            }
            var target = hunter == null ? null : ShotTargetSync.TargetOf(word);
            if (target == null) return false;
            hunter!.Host = target;
            hunter.None = false;
            // It looks for another one only when its own is gone.
            if (hunter.It is AquaDragon dragon)
            {
                if (DragonsTarget(dragon) != null) TurnTo(dragon, target);
                // One that circles looks every quarter of a second. It flew on for as long after the host's had set out, and cried at nobody that it touched meanwhile: it does so only once it attacks.
                else if (DragonsStates(dragon)?.currentState is AquaDragon.IdleState circles)
                {
#if DEBUG
                    if (HasJustLooked) DragonLooks(circles).IsRunning = true;
#endif
                    DragonLooks(circles).IsRunning = false;
                }
            }
            return true;
        }

#if DEBUG
        /// <summary>Guest, for shots-apart: a dragon that circles has looked for somebody just before the host's word comes.</summary>
        internal static bool HasJustLooked;
#endif

        private static Hunter? Of(Component it) => _all.Find(h => ReferenceEquals(h.It, it));

        private static Entity? HostsTargetOf(Component it) =>
            IsGuest && Of(it)?.Host is Entity target && target != null && target.gameObject.activeInHierarchy && target.hurtBoxTransform != null
            && target.health != null && target.health.CurrentHealthValue > 0 ? target : null;

        private static void Tell(Component it, Entity? target)
        {
            if (!NetManager.IsHost || !(Of(it) is Hunter hunter)) return;
            if (target == null)
            {
                if (hunter.None) return;
                hunter.None = true;
                hunter.Host = null;
                ShotTargetSync.TellNobody(hunter.Caster, hunter.Kind, 0, hunter.Number, hunter.Cast);
                return;
            }
            hunter.None = false;
            if (ReferenceEquals(hunter.Host, target)) return;
            hunter.Host = target;
            ShotTargetSync.Tell(hunter.Caster, hunter.Kind, 0, hunter.Number, target, hunter.Cast);
        }

        private static void BombLooks(MagmaBomb __instance)
        {
            GoesForTheHosts(__instance);
            if (!IsGuest || !(Of(__instance)?.Bursts is Vector2 there)) return;
            __instance.transform.position = new Vector3(there.x, there.y, __instance.transform.position.z);
            // Half a second after the dash its orb forms, with smoke and a sound, and one that lies beside its target bursts in the next frame. A copy began up to 45 ms later, and the word was
            // here first: it burst without having formed, unseen and unheard on all guests (soak-versus-4p 2026-12-30_15-26-47, 1039.4 s). Now it forms at the word and bursts a frame later.
            if (!HasFormed(__instance))
            {
                ChaosStopwatch.Stop(FormsIn(__instance)); // the game asks it right after this
                return;
            }
            Bursting.Invoke(__instance, null); // its Update does nothing any more then
        }

        // The game asks again in the next step for as long as the bomb is there, or its time is over.
        private static bool BombMayBurst(MagmaBomb __instance)
        {
            if (!IsGuest || !(Of(__instance) is Hunter hunter)) return true;
            if (hunter.ThereSince < 0f) hunter.ThereSince = Time.time;
            bool may = HunterNumbers.Bursts(hunter.Caster == NetManager.OwnSlot, hunter.Bursts != null, HostsWord.Waited(hunter.ThereSince));
#if DEBUG
            if (may) BurstByWord = hunter.Bursts != null;
#endif
            return may;
        }

#if DEBUG
        internal static bool BurstByWord; // the last one, for shots-apart
#endif

        // Host. The word goes out before the blow's: that one comes when the burst meets somebody.
        private static void BombBurst(MagmaBomb __instance)
        {
            if (!NetManager.IsHost || !NetManager.SessionActive || !(Of(__instance) is Hunter hunter)) return;
            _all.Remove(hunter);
            Vector2 at = __instance.transform.position;
            NetManager.SendMsg(MsgType.ShotTarget, ShotTargetWire.Write(new ShotTarget
                { Caster = hunter.Caster, Kind = ShotTarget.BombBursts, Cast = hunter.Cast, Round = hunter.Number, Target = hunter.Caster, X = at.x, Y = at.y }));
        }

        private static void GoesForTheHosts(MagmaBomb __instance)
        {
            if (!(HostsTargetOf(__instance) is Entity target) || ReferenceEquals(BombsTarget(__instance), target)) return;
            bool lay = BombsTarget(__instance) == null;
            BombsTarget(__instance) = target;
            if (!lay) return;
            // As the game does it when the bomb has found somebody.
            Circle(__instance).enabled = false;
            Moves(__instance).moveSpeedStat.CurrentValue = SlowSpeed();
            Speeds(__instance).IsRunning = true;
            AtFullSpeed(__instance) = false;
        }

        // Guest: the host's found nobody, so this one gives up whom it has found.
        private static void FindsNone(Component it)
        {
            if (it is AquaDragon dragon) DragonsTarget(dragon) = null;
            else if (it is MagmaBomb bomb && BombsTarget(bomb) != null)
            {
                BombsTarget(bomb) = null;
                Circle(bomb).enabled = true; // as the game leaves one that found nobody
                Moves(bomb).EndMovement();
            }
        }

        private static void BombLooked(MagmaBomb __instance)
        {
            if (IsGuest && Of(__instance) is Hunter hunter && hunter.None) FindsNone(__instance);
            // Not before it has looked.
            else if (BombsTarget(__instance) != null || Looks(__instance).IsRunning) Tell(__instance, BombsTarget(__instance));
        }

        // What it found is also what it gives back.
        private static void DragonLooked(AquaDragon __instance, ref TargetInfo? __result)
        {
            if (IsGuest && Of(__instance) is Hunter hunter && hunter.None)
            {
                FindsNone(__instance);
                __result = null;
                return;
            }
            if (HostsTargetOf(__instance) is Entity target && TurnTo(__instance, target)) __result = DragonsTarget(__instance);
            Tell(__instance, __result?.entity);
        }

        private static bool TurnTo(AquaDragon dragon, Entity target)
        {
            if (ReferenceEquals(DragonsTarget(dragon)?.entity, target)) return true;
            var info = Entity.GetTargetInfoFromObject(target.gameObject, 0f);
            if (info == null) return false;
            DragonsTarget(dragon) = info;
            return true;
        }
    }
}
