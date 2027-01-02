using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer
{
    // Many arcana go on in another way once they have met somebody: Piercing Shock sends as many bolts after its dash as it met
    // enemies, Tele Strike strikes on four times, Babylon Scales speeds the wizards up and takes two seconds off their cooldowns.
    // Every screen decided the meeting by its own copy, so there were bolts that hurt and were not seen, and cooldowns that differed.
    // The host says whom each has met (TargetCaught 0x3D). A guest's acts at its own touch at once, also the own wizard's, and
    //   - what only the host's met, it meets when the word comes; a thing that flies goes to the host's place,
    //   - what only the guest's met is taken back where it lasts: a charm, speed and cooldowns, a series of strikes, a ball that goes off
    //     or slows down there, a bomb, a whirl or a pool that it leaves (TouchUndo).
    // The damage is the host's in any case. TargetCaughtSync holds a guest's until the word comes instead: right for what stays on its
    // target, but the own wizard would feel it here. Attacks of enemies and bosses are AttackTouchSync's.
    // A Chaos Lunge marks each one that it touches. A guest's touched a knight that the host's passed by half a unit further on, and its marks and
    // sparks were there for 0.8 s with no blow of the host's (spells-chaos 2026-12-28_07-10-15, 191.9 s).
    // Those that stop their wizard (Flame Punch, Blazing Combo, the lunges of the signature of Freezing Lunge) act at their own touch on every screen: at
    // up to 60 units a second a copy that waited for the word would run a unit too far each time. A vine has an eighth of a second before the leap,
    // so a friend's copy waits for the word and leaps to nobody else. What a guest's own wizard did alone: docs/PROGRESS.md, package TOUCH4.
    // So do all others whose touch nothing takes back and that do not stop their wizard, and two that stand there for a moment and then go on: what flies by itself loses nothing
    // by it, for the word is as late as the copy. A friend's Phantom Rogue touched somebody on one screen only, leapt on behind that one and struck once more; an arrow of an Air
    // Channel Dash stood and spun, and flew on. PatchCheck (MetOther) asks for it.
    // Not here: a ward puts its mark on anew with each pulse.
    // A Chaos Pillar counts its blows anew from its first touch on, and the last is a strong one: one that had met nobody on the guest
    // was out while the host's went on for 0.7 s (spells-chaos of 2026-12-27, 151.2 s). One that met somebody on the guest only goes back
    // to the blows that it had before (spells-versus-chaos-host of 2026-12-27, 44.6 s).
    // So do a Chaos Beam and a Chaos Circle (of a ward, a lancer, the signature of Mortal Coil): one of the seven beams of a signature touched the wizard on the host only,
    // just before its end, burnt on for 0.63 s and ended with its strong blow, with nothing to be seen of it on the guest (spells-versus-chaos-guest
    // 2026-12-28_15-16-01, 36.8 to 37.6 s). The last boss's are AttackTouchSync's.
    // A Lightning Sword calls four swords and more around whom it touches first. At the edge of its reach one screen's touched a knight and the
    // other's nobody: four strikes that hurt and were not seen (spells-lightning 2026-12-28_08-04-12, 308.4 s).
    // The last nine of the table were found by reading the game's code, not in a run (package SKIPPED; coverage/touch.tsv has all touches):
    //   Ion Spike     the upgraded one puts three more around each one it strikes, up to four; they strike a second later
    //   Flame Trap    lies for eight seconds and goes off at its first touch. It stands still, so the own wizard loses nothing if a guest's
    //                 waits for the word. Without that it went off at an enemy that the host's never had on it, and was gone
    //   Wind Falcon   dives at whom it met, again and again; the signature calls five there and is over
    //   Creeping Tendril  the next one grows from whom the last one met, and so on
    //   Dragon Stomp  goes on slower after each one that cannot be pushed, and stops after a few
    //   Earth Wheel   rolls faster and faster, up to 40 units a second, and stays at whom it meets first: ten strikes there
    //   Bolt Claymore goes off in its flight, with a strike of lightning and more after it. One that only the guest's met stays so
    //   Air trap      of the dash: as the Flame Trap
    //   Vine Wave     its vines stand 1.4 units apart, and the first that touches somebody closes and pulls him in. With two in reach another one closed on the guest than on the
    //                 host (spells-earth 2026-12-31_22-51-41, 120.9 s). As the Flame Trap; so do the pillars of the relic Root Shield, which are the same vines
    //   Sword Storm   each sword circles until its seventh strike. The host counts them, a guest's sword waits for the word
    [ModFeature]
    internal static class ArcanaMeets
    {
        private const float WaitSec = 1f;    // the word can be here before the guest's own is so far
        private const float Closer = 0.1f;   // so much closer past the host's place flew the one that has ended than the one that still flies: it is meant
        private const float Reach = 2f;      // how far a thing may fly beside the host's place
        private const float SamePlace = 1f;  // of those that stand. Pillars of two clusters stand closer at times (0.81 seen): then the number decides, or the nearest is meant, see Closest
        private const int ResumeMs = 250;    // with a longer round trip the host's strikes are over
        private const int MostWaiting = 64;

        // What to do when the word comes after the cast has given up here, or has ended (then see LateMeets, but for the last two).
        private enum Late { Nothing, GoOn, StillDo, Resume }

        private sealed class Kind
        {
            public Catcher By;
            public Type Type = null!;
            public MethodInfo Meet = null!;
            public FieldInfo? Met;     // the game's own mark: a flag, a count, a list, or a clock that stops
            public FieldInfo? Begun;   // before that there is nothing that could meet anybody. A flag, or what is made as it begins
            public FieldInfo? Over;    // after that it changes nothing
            public bool Each;          // it does something for each one
            public bool Ends;          // one that met nobody on the host is ended here too
            public Late Late;
            public SharedSearch<Object>? Flying;
            public float Beside = Reach; // how far a thing may be from the host's place
            public bool Stands;          // many of them at once, and each stays where it is
            public FieldInfo? Clock;     // its blows, which a touch starts anew. One that only the guest's met gets the old ones back
            public Func<object, int>? Mark; // in place of Met: more than before if it met somebody
            public bool Waits;           // a guest's does nothing by itself at one that everybody has
            public bool CopiesWait;      // the same, but only a friend's: the own wizard's acts at once
            public bool Moves;           // it carries its wizard until it meets somebody: the host also says that it met nobody
            public bool Slides;          // the same, and its wizard slides on then, where one that met somebody stays and strikes on
            public bool FliesOn;         // a ball that stops or slows down there. One that only the guest's met goes on as before
        }

        private static readonly List<Kind> _kinds = new List<Kind>();

        // It holds somebody, or withers at one that cannot be held.
        private static readonly AccessTools.FieldRef<VineTrap, Entity> HeldByVine = AccessTools.FieldRefAccess<VineTrap, Entity>("rootedEntity");
        private static readonly AccessTools.FieldRef<VineTrap, bool> Withers = AccessTools.FieldRefAccess<VineTrap, bool>("markedForDestroy");
        private static int VineHasClosed(object vine) => !ReferenceEquals(HeldByVine((VineTrap)vine), null) || Withers((VineTrap)vine) ? 1 : 0;

        private static void Cast(Catcher by, string state, string method, string? met, string? begun = null, bool each = false, Late late = Late.Nothing,
                                 string? over = null, bool copiesWait = false, bool ends = false, bool moves = false, bool slides = false)
        {
            var type = AccessTools.Inner(typeof(Player), state) ?? throw new MissingMemberException("Player", state);
            Add(new Kind { By = by, Type = type, Each = each, Late = late, Ends = ends, Moves = moves, Slides = slides, CopiesWait = copiesWait }, method, met, begun, over);
        }

        private static void Thing(Catcher by, Type type, string? met = "targetHit", bool each = false, string? begun = null, string? over = null, bool stands = false,
                                  string? clock = null, bool fliesOn = false, string method = "OnTargetHit", Func<object, int>? mark = null, bool waits = false, bool copiesWait = false) =>
            Add(new Kind { By = by, Type = type, FliesOn = fliesOn, Mark = mark, Waits = waits, CopiesWait = copiesWait, Each = each || met == null, Stands = stands, Clock = clock == null ? null : AccessTools.Field(type, clock)
                ?? throw new MissingFieldException(type.Name, clock), Beside = stands ? SamePlace : Reach,
                Flying = new SharedSearch<Object>(() => Object.FindObjectsOfType(type)) }, method, met, begun, over);

        private static void Add(Kind kind, string method, string? met, string? begun, string? over)
        {
            FieldInfo? Field(string? name) => name == null ? null
                : AccessTools.Field(kind.Type, name) ?? throw new MissingFieldException(kind.Type.Name, name);
            kind.Meet = AccessTools.DeclaredMethod(kind.Type, method) ?? throw new MissingMethodException(kind.Type.Name, method);
            kind.Met = Field(met);
            kind.Begun = Field(begun);
            kind.Over = Field(over);
            _kinds.Add(kind);
        }

        /// <summary>Whether the host says here whom such a thing met.</summary>
        internal static bool Tells(object thing) => _kinds.Exists(kind => kind.Type == thing.GetType());

        /// <summary>A shot that stays or slows down at whom it meets has met somebody: it has been let go, whatever its attack does now.</summary>
        internal static bool HasMetSomebody(Projectile shot) => _kinds.Find(kind => kind.FliesOn && kind.Type == shot.GetType()) is Kind it && Marked(it, shot) > 0;

        /// <summary>A guest's copy of a friend's does nothing at its own touch.</summary>

        private static void FillTable()
        {
            _kinds.Clear();
            Cast(Catcher.PiercingShock, "UsePiercingShock", "OnTargetHit", "targetHitCount", "createdPS", each: true, late: Late.GoOn, copiesWait: true);
            Cast(Catcher.TeleStrike, "TeleStrikeState", "OnTargetHit", "targetHit", "atkStarted", late: Late.Resume, ends: true, slides: true);
            Cast(Catcher.ShockWhip, "UseShockWhip", "OnTargetHit", "targetList", each: true, over: "groundAtkDone", moves: true);
            Cast(Catcher.EarthRebound, "UseEarthRebound", "OnTargetHit", "targetHit", late: Late.GoOn, moves: true);
            Cast(Catcher.FlameWolf, "UseFlameWolf", "OnTargetHit", "targetHit", moves: true);
            Cast(Catcher.TornadoKick, "UseTornadoKick", "OnTargetHit", "targetHit", "kickStarted");
            Cast(Catcher.ShieldCharge, "UseShieldCharge", "OnTargetHit", "targetHit", "dashStarted", over: "explodeStarted", moves: true);
            Cast(Catcher.ExplosiveCharge, "UseExplosiveCharge", "OnTargetHit", null, each: true, late: Late.StillDo);
            Cast(Catcher.EarthDrill, "UseEarthDrill", "OnTargetHit", "targetHit", "dashInitialized", over: "dashCompleted", ends: true);
            Cast(Catcher.FrostSurf, "UseFrostSurf", "OnTargetHit", "dashTimer", moves: true, copiesWait: true); // its player's own touch counts on the host: OwnTouchWire.Counts
            Cast(Catcher.BlazingBlitz, "UseBlazingBlitz", "SetHitTarget", "targetHit", over: "comboFinished", ends: true, slides: true);
            Cast(Catcher.HeroicLeap, "UseHeroicLeap", "SetHitTarget", "targetHit", over: "hasJumped", moves: true);
            Cast(Catcher.CupidArrow, "UseMindControlCloud", "OnTargetHit", null, each: true, late: Late.StillDo);
            Cast(Catcher.FlamePunch, "UseFlamePunch", "OnTargetHit", "movementStopped", "currentFP", over: "jumpStarted", moves: true); // only at an enemy that cannot be carried along
            Cast(Catcher.BlazingCombo, "UseBlazingCombo", "OnTargetHit", "targetStop", "delayStarted", over: "delayCompleted", moves: true); // as above, wizards too
            Cast(Catcher.FreezingLunge, "FreezingLungeState", "OnTargetHit", "movementStopped", "dashInitiated", over: "ultCompleted", moves: true); // the signature's only
            Thing(Catcher.ReboundRock, typeof(EarthRebound));
            Thing(Catcher.Boulder, typeof(ExplodingBoulder), fliesOn: true);
            Thing(Catcher.WindBall, typeof(WindBall), fliesOn: true, copiesWait: true); // it bursts as the flame does, and a burst that is taken back is seen twice
            Thing(Catcher.VacuumFlame, typeof(VacuumFlame), fliesOn: true, copiesWait: true);
            Thing(Catcher.Twister, typeof(Twister), "hitCount", each: true); // only those of enemies stay at whom they meet, for so many hits; a wizard's flies on
            Thing(Catcher.ChargedArrow, typeof(WindArcherChargedArrow), fliesOn: true, copiesWait: true);
            Thing(Catcher.WaterBall, typeof(WaterBallProjectile), fliesOn: true);
            Thing(Catcher.CurrentBurst, typeof(CurrentBurst), fliesOn: true);
            Thing(Catcher.ChaosBall, typeof(ChaosBall), begun: "subProjList", copiesWait: true); // the small balls around it are of the same type, have none and meet nobody in this way
            Thing(Catcher.Rogue, typeof(PhantomRogue), copiesWait: true);
            // The signature's drop a bomb on each one. A friend's copy waits for the word, which is as late as the copy itself: the host's flew past a wizard, and on that player's own screen the bolas
            // wound round him for 0.8 s with its crack (moments-random-versus 2026-12-30_19-09-33, 171.9 s).
            Thing(Catcher.Bolas, typeof(PoisonBolasProjectile), null, copiesWait: true);
            Thing(Catcher.Lunge, typeof(ChaosLunge), null, method: "OnTargetEntHit");
            Thing(Catcher.ChaosPillar, typeof(ChaosPillar), begun: "readyComplete", over: "attackComplete", stands: true, clock: "hitStopwatchID");
            Thing(Catcher.ChaosBeam, typeof(ChaosBeam), begun: "beamActive", stands: true, clock: "hitStopwatchID"); // active from its Start to its end
            Thing(Catcher.ChaosCircle, typeof(ChaosCircle), over: "attackComplete", stands: true, clock: "hitStopwatchID");
            // What it calls circles around the one that it met first. In versus it touches two wizards in the same step, and which one comes first is chance on every screen.
            Thing(Catcher.LightningSword, typeof(LightningSword), "targetTrans", method: "OnEntityHit", copiesWait: true);
            Thing(Catcher.IonSpike, typeof(IonSpike), "hitList", each: true, begun: "isEmpowered", stands: true);
            Thing(Catcher.FlameTrap, typeof(FlameTrap), stands: true, waits: true);
            Thing(Catcher.VineTrap, typeof(VineTrap), "markedForDestroy", stands: true, method: "EntityEventHandler", mark: VineHasClosed, waits: true);
            Thing(Catcher.Falcon, typeof(WindFalcon), fliesOn: true, mark: falcon => FalconMet((WindFalcon)falcon));
            Thing(Catcher.Tendril, typeof(CreepingTendril), "queueEndAttack", stands: true, method: "OnTargetColHit");
            Thing(Catcher.DragonStomp, typeof(DragonStomp), null, stands: true, mark: stomp => SlowedDown((DragonStomp)stomp));
            Thing(Catcher.EarthWheel, typeof(EarthWheel), "entityHit", method: "EntityHit", copiesWait: true);
            Thing(Catcher.Claymore, typeof(BoltClaymore), "detonated", method: "OnInitialImpact", copiesWait: true);
            Thing(Catcher.AirTrap, typeof(AirSlideTrap), "detonated", begun: "primed", stands: true, method: "Detonate", waits: true);
            Thing(Catcher.StormSword, typeof(SwordStorm), "hitCount", stands: true, method: "IncrementHitCounter", mark: sword => StrikesLeft(sword) > 0 ? 0 : 1);
            Thing(Catcher.Vine, typeof(VineJumpWhip), null, over: "atkCompleted", copiesWait: true); // each touch counts, the last one is leapt to
        }

        internal static readonly AccessTools.FieldRef<WindFalcon, bool> FalconDives = AccessTools.FieldRefAccess<WindFalcon, bool>("targetHit");
        internal static readonly AccessTools.FieldRef<WindFalcon, bool> CallsFive = AccessTools.FieldRefAccess<WindFalcon, bool>("isUltimate");

        // The signature's has called five as soon as it is no longer marked as one. Only the signature's ends at its first touch.
        internal static int FalconMet(WindFalcon falcon) => FalconDives(falcon) || falcon.disableOnHit && !CallsFive(falcon) ? 1 : 0;

        private static readonly FieldInfo Strikes = AccessTools.Field(typeof(SwordStorm), "hitCount");
        internal static readonly FieldInfo MostStrikes = AccessTools.Field(typeof(SwordStorm), "maxHitCount"); // static

        // The swords of the enhanced Sword Storm are let go when their time is over or after their last strike, and fly on for a quarter of a second. The game ends one that is let go once more.
        internal static readonly AccessTools.FieldRef<SwordStorm, bool> IsLetGo = AccessTools.FieldRefAccess<SwordStorm, bool>("isReleased");

        private static int StrikesLeft(object sword) => (int)MostStrikes.GetValue(null) - (int)Strikes.GetValue(sword);

        // The first Creeping Tendril goes along with its wizard; those that grow from whom it met stand.
        private static readonly AccessTools.FieldRef<CreepingTendril, bool> GoesAlong = AccessTools.FieldRefAccess<CreepingTendril, bool>("initialAttackMode");

        // Which of the three lunges of the signature this is, from 1.
        private static readonly AccessTools.FieldRef<Player.FreezingLungeState, int> LungesDone = AccessTools.FieldRefAccess<Player.FreezingLungeState, int>("ultCounter");

        // Its way for each step begins at one unit.
        private static int SlowedDown(DragonStomp stomp) => 1000 - Mathf.RoundToInt(Mathf.Min(1f, stomp.moveVector.magnitude) * 999f);

        private sealed class Waiting
        {
            public TargetCaught Word;
            public Component? Found; // the thing that it is about, as the last frame saw it
            public int FoundIn;
            public Entity? Target; // as the word came: one that this very hit kills has no id any more a moment later
            public float Until;
            public float Since; // when it was first looked for, 0 = not yet
            public bool SeenFlying; // LookAtOnce has seen it
            public bool IsFirst; // the host's first word about this bola: only at the first one it met does it stay
#if DEBUG
            public float From;
            public bool BesideTouched;
            public float TouchSeen; // 0: no touch of that cast has been seen here yet
#endif
        }

        private static readonly List<Waiting> _waiting = new List<Waiting>();
        private static readonly Queue<int> _bolas = new Queue<int>(); // guest: the numbers of the last ones of which the host has said whom they met
        private static readonly MeetingBook _book = new MeetingBook();
        private static bool _applying;
#if DEBUG
        internal static bool IsByWord => _applying; // the touch of this moment is the host's word
#endif
        private static Vector2 _wayBefore; // of the stomp that meets somebody right now
        private static TouchUndo.Roll? _rollBefore; // of the wheel
        private static int _clockBefore; // of the thing that meets somebody right now, before the game starts it anew
        private static TouchUndo.Flight? _flightBefore; // the same of a ball
        private static readonly HashSet<object> _onlyByWord = new HashSet<object>(); // what was taken back: it would touch the same one again at its next blow

        private static readonly MethodInfo Scale = AccessTools.DeclaredMethod(typeof(BabylonScales), "ApplyDoT");
        private static readonly AccessTools.FieldRef<BabylonScales, float> TimeOff = AccessTools.FieldRefAccess<BabylonScales, float>("cdrValue");
        private static readonly SharedSearch<BabylonScales> _scales = new SharedSearch<BabylonScales>(() => Object.FindObjectsOfType<BabylonScales>());
        private static readonly Dictionary<string, float>[] _rest = new Dictionary<string, float>[NetManager.MaxSlots]; // of each wizard's cooldowns before the last scales

        private static readonly MethodInfo Charm = AccessTools.DeclaredMethod(typeof(Player.UseMindControlCloud), "SetBuffStatus");
        private static readonly FieldInfo Charmed = AccessTools.Field(typeof(Player.UseMindControlCloud), "currentTarget");
        private static readonly MethodInfo Show = AccessTools.DeclaredMethod(typeof(Player.TeleStrikeState), "ToggleObjects");
        private static readonly FieldInfo BoltsMade = AccessTools.Field(typeof(Player.UsePiercingShock), "createdLS");
        private static readonly FieldInfo Jumps = AccessTools.Field(typeof(Player.UseEarthRebound), "comboCounter");
        private static readonly FieldInfo MostJumps = AccessTools.Field(typeof(Player.UseEarthRebound), "maxComboCount");

#if DEBUG
        internal struct Entry
        {
            public Catcher By;
            public int Caster, Target;
            public string How; // "touch", "word", "late" (its cast was over), "skip" (the word had done it), "back", "on" (a ball that flies on), "used" (it does not: it ends right there), "moved", "aimed", "waits" (it met somebody and does nothing yet); "known", "marked", "over", "missed": the word did nothing, see NoteDropped
            public int Marked; // the game's own mark afterwards; of "moved" and "on" how far, of "aimed" how many
            public Vector2 At; // of "touch" where it met somebody, of "moved" where that place of the guest's lies since
        }
        /// <summary>For the test: what happened on this screen, while it is not null.</summary>
        internal static List<Entry>? Log = null;
        /// <summary>For the test: arcana of this wizard meet nobody on this screen by themselves. -1 = no such wizard.</summary>
        internal static int Blind = -1;
        /// <summary>For the test: the host's word comes so much later.</summary>
        internal static float WordLate = 0f;
        /// <summary>For the test: a word that waits until something has happened on this screen.</summary>
        internal static Func<TargetCaught, bool>? HoldsWord = null;
        /// <summary>For the test: the wizard is busy with something else as that word comes, so its cast is not taken up again.</summary>
        internal static bool IsBusy;
        /// <summary>For the test: the host's word about a thing that flies is followed only once the guest's has ended.</summary>
        internal static bool WordAtEnd;
        /// <summary>For the test: before the host's word is followed, a pillar so far beside its place has met the same one here.</summary>
        internal static float TouchBeside = 0f;
        /// <summary>For the test: the same, but it is at that very place and has another number.</summary>
        internal static bool TouchThere;
        private const float LongestFlight = 2f;
        /// <summary>For the test: the host's word about a Shield Charge is followed only once its dash is over here, and its shield is about to burst.</summary>
        internal static bool WordAtBurst;
        // These steps ask what the word changes once this screen's own has met somebody. A friend's copy casts up to a tenth of a second later than the host's, and the word was
        // here first (arcana-meets-2 2026-12-29_13-43-32, guest-elsewhere-VacuumFlame-host, twice in a row).
        private static bool AfterTouch => WordBeside > 0f && !TouchDoesNothing || WordAtCaster || WordAtOther;
        /// <summary>For the test: the word is followed so long after this screen's own touch, while it holds on to that one. It was held back for so long after its arrival, and with a long
        /// frame of either game that was later than the patience: the touch had been struck off, no other came, and the step called it a fault of the mod (Poison Bolas, 2 of 6 laps, 30 Dec).</summary>
        internal static float TouchHeldSec;

        // Once seen it stays seen, whatever becomes of the touch meanwhile.
        private static bool HasHeld(Waiting waiting)
        {
            if (waiting.TouchSeen == 0f && _book.Has(waiting.Word)) waiting.TouchSeen = Time.time;
            if (NapsAtTheDead && Time.time <= NappedAt) return false; // the frame before the long one
            return waiting.TouchSeen > 0f && Time.time - waiting.TouchSeen >= TouchHeldSec;
        }
        /// <summary>For the test: this guest's game stands still while its Blitz waits at a dead one, until after the patience, and the word is read only in the frame after that.</summary>
        internal static bool NapsAtTheDead;
        internal static float NappedAt;
        /// <summary>For the test: the host's Blitz goes on at the living one, as one that met only that. Else it ends at the dead one, and so does every copy of it.</summary>
        internal static bool HostGoesOn;
        /// <summary>For the test: the host's things met their target so far beside the place where they did.</summary>
        internal static float WordBeside = 0f;
        /// <summary>For the test: the copy of this step waits for the word, so the word does not wait for its touch.</summary>
        internal static bool TouchDoesNothing;
        /// <summary>For the test: on this guest, the host's word names the caster as the one that was met.</summary>
        internal static bool WordAtCaster;
        /// <summary>For the test: on this guest, the host's word names another knight than the one that was met.</summary>
        internal static bool WordAtOther;
        /// <summary>No enemy that the host's word names is there any more, as one that has died.</summary>
        internal static bool TargetsAreGone;

        /// <summary>For the test: on this guest, touches of this wizard's arcana wait until the host's first word has been done.</summary>
        internal static int WordFirst = -1;
        private static readonly List<Action> _held = new List<Action>();
        private static bool _wordDone;

        /// <summary>For the test: begins a step in which the word comes first, or, with -1, ends it.</summary>
        internal static void LetWordBeFirst(int caster)
        {
            TouchAsWordComes = NamesCaster = TouchDoesNothing = false;
            WordFirst = caster;
            _wordDone = false;
            ForgetTouch();
            _held.Clear();
        }

        /// <summary>For the test: touches of the wizard of WordFirst come when the host's word is here and has not been followed yet. LetWordBeFirst ends this and the next one.</summary>
        internal static bool TouchAsWordComes;
        /// <summary>For the test: as WordAtCaster, but the word waits for no touch in the book.</summary>
        internal static bool NamesCaster;
        private static bool MayTouch => _wordDone || TouchAsWordComes && _waiting.Exists(waits => waits.Word.Caster == WordFirst);

        private static bool Holds(int caster, Action touch)
        {
            if (WordFirst < 0 || caster != WordFirst || MayTouch) return false;
            _held.Add(touch);
            return true;
        }

        private static void LetTouch()
        {
            if (!MayTouch || _held.Count == 0) return;
            var held = _held.ToArray();
            _held.Clear();
            foreach (var touch in held) touch();
        }

        // Versus: the host's blow throws the other wizard here too, one picture after the cast and before this screen's ring has grown to it. Thrown so early it
        // outruns the ring, and the touch of which the step tells never comes (arcana-meets-versus-1 2026-12-31_21-43-26, 3 of 5). Then the step brings it once
        // the ring is over, by the game's own answer to a touch, as it does with one that it held.
        private static BabylonScales? _scalesOfWord;
        private static Entity? _foeOfWord;
        private static bool _scalesTouched;
        private static int _helpedByWord; // a bit for each wizard
        private static readonly AccessTools.FieldRef<BabylonScales, bool> RingIsOver = AccessTools.FieldRefAccess<BabylonScales, bool>("attackCompleted");
        private static readonly MethodInfo ScalesTouch = AccessTools.DeclaredMethod(typeof(BabylonScales), "OnTargetHit");

        private static void ForgetTouch()
        {
            _scalesTouched = false;
            _helpedByWord = 0;
            _scalesOfWord = null;
            _foeOfWord = null;
        }

        private static bool HasWordOfEach()
        {
            foreach (var wizard in GameController.activePlayers)
                if (wizard != null && (_helpedByWord & 1 << wizard.playerID) == 0) return false;
            return true;
        }

        private static void BringTouch()
        {
            if (WordFirst < 0 || !_wordDone || _scalesTouched || _scalesOfWord == null || _foeOfWord == null || !RingIsOver(_scalesOfWord)) return;
            Note(Catcher.ScalesHelp, WordFirst, KeyOf(_foeOfWord), "brought", 0);
            ScalesTouch.Invoke(_scalesOfWord, new object[] { _foeOfWord });
        }

        // How long it still flies as it met somebody, in ms.
        private static void NoteFlight(Catcher by, int caster, int target, object who)
        {
            if (Log != null && who is Projectile ball && _kinds.Exists(k => k.By == by && k.FliesOn)) Note(by, caster, target, "left", Mathf.RoundToInt(HostsWord.FlightLeft(ball) * 1000f));
        }

        private static void Note(Catcher by, int caster, int target, string how, int marked, Vector2 at = default) =>
            Log?.Add(new Entry { By = by, Caster = caster, Target = target, How = how, Marked = marked, At = at });

        /// <summary>For the test: a friend's Cupid arrow stands still at whom it touched until the host's word is here (FriendShots), and its cast hears of nobody yet.</summary>
        internal static void NoteStands(Projectile shot, Entity target)
        {
            if (Log != null && shot is CupidArrow && CasterOf(shot) is int by && by >= 0) Note(Catcher.CupidArrow, by, KeyOf(target), "waits", 0);
        }
#endif

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            Pump.Add(651, "arcana that met somebody", Tick); // the news is delivered at 650
            NetManager.Handle(MsgType.OwnTouch, (from, data) =>
            {
                var word = OwnTouchWire.Read(data);
                if (NetManager.IsHost) _owners[word.Slot] = new OwnersWord { Word = word, Until = Time.time + OwnTouchWire.WaitSec };
            });
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            GoneThings.Sweep(_onlyByWord, GoneThings.IsGone);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ArcanaMeets), name);
            yield return FillTable;
            foreach (Catcher each in Enum.GetValues(typeof(Catcher)))
            {
                var by = each; // the table is not there yet
                yield return () =>
                {
                    foreach (var kind in _kinds)
                        if (kind.By == by)
                        {
                            h.Patch(kind.Meet, prefix: Own(nameof(Meets)), postfix: Own(nameof(HasMet)));
                            if (IsNoShot(kind)) h.Patch(AccessTools.DeclaredMethod(kind.Type, "Start") ?? throw new MissingMethodException(kind.Type.Name, "Start"), postfix: Own(nameof(ThingIsHere)));
                        }
                };
            }
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseBlazingBlitz), "Update"), prefix: Own(nameof(WaitsAtTheDead)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseBlazingBlitz), "FixedUpdate"), prefix: Own(nameof(StrikesNoDead)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileAttackState), "CreateProjectile"), postfix: Own(nameof(OneIsHere)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "CreateProjectile"), postfix: Own(nameof(OneIsHere)));
            yield return () => h.Patch(Scale, postfix: Own(nameof(Scaled)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "StartCooldownTimer"), postfix: Own(nameof(RestBegins)));
            yield return () => h.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: Own(nameof(CharmSounds)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseFlamePunch), "OnEnter"), prefix: Own(nameof(LeapsShortAgain)));
#if DEBUG
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(BabylonScales), "OnTargetHit"), prefix: Own(nameof(ScalesMeet)));
#endif
        }

        // Guest: the host's word is often there before a friend's shot is, for one cast right at somebody. The look at its arrival finds none, and the next one came a tenth of a second later, by
        // the time of the game: in slow motion a Bolt Claymore stood 0.2 s beside whom it had struck already (spells-lightning 2026-12-31_23-56-45, 65.9 s). So a new one is looked for at once.
        private static void OneIsHere(Projectile __result)
        {
            if (_waiting.Count == 0 || __result == null || !IsGuest) return;
            foreach (var kind in _kinds)
                if (kind.Flying != null && kind.Type.IsInstanceOfType(__result)) kind.Flying.Soon();
            // It hums from its first picture on. The host's went off before that and never did.
            if (__result is BoltClaymore mine && WordIsHere(Catcher.Claymore, CasterOf(mine))) _nextHum.SetValue(mine, ChaosStopwatch.Begin(HumRestSec));
        }

        // Rocks, beams, pillars, swords: no CreateProjectile makes them, so OneIsHere never sees them. Rogues and vines are looked for in every frame already (FollowThing).
        private static bool IsNoShot(Kind kind) => kind.Flying != null && !typeof(Projectile).IsAssignableFrom(kind.Type) && kind.By != Catcher.Rogue && kind.By != Catcher.Vine;

        // Guest: the same for these. The host's blow had thrown the wizard before the third rock of the host's Earth Rebound was here, so that rock touched nobody by itself. The word was here, but the
        // next look came 0.1 s later: the copy leapt and landed that much too late, and its rocks burst 2 units further on, at the wizard whom the host's landing had thrown by then
        // (spells-versus-earth-host at 120 pictures 2027-01-02_08-07-01, 112.6 and 114.4 s).
        private static void ThingIsHere(Component __instance)
        {
            if (_waiting.Count == 0 || __instance == null || !IsGuest) return;
            foreach (var kind in _kinds)
                if (kind.Flying != null && kind.Type == __instance.GetType()) kind.Flying.Soon();
        }

#if DEBUG
        /// <summary>For guest-rocks-at-once: looks for things of this kind now, so the next look by the clock is a tenth of a second away.</summary>
        internal static void LooksNow(Catcher by)
        {
            if (!(_kinds.Find(k => k.By == by)?.Flying is SharedSearch<Object> all)) return;
            all.Soon();
            all.Frame(Time.time);
            all.Look(Time.time);
        }
#endif

        private static readonly FieldInfo _nextHum = AccessTools.Field(typeof(BoltClaymore), "idleAudioStopwatchID");
        private const float HumRestSec = 0.25f; // the game's shortest pause between two of its hums

        // A word about one of these is here and has not found it yet.
        internal static bool WordIsHere(Catcher by, int caster) => _waiting.Exists(waits => waits.Word.By == by && waits.Word.Caster == caster);

        // Host: whose cast is over without having met anybody. A vine is a thing of its own; its wizard's state says when it is back.
        private static readonly CastEnds _ends = new CastEnds(NetManager.MaxSlots);

        private static void TellNobody()
        {
            var wizards = GameController.playerScripts;
            if (wizards == null) return;
            for (int slot = 0; slot < wizards.Length && slot < NetManager.MaxSlots; slot++)
            {
                var wizard = wizards[slot];
                var state = wizard == null || wizard.fsm == null ? null : wizard.fsm.currentState as Player.SkillState;
                var by = Catcher.Vine;
                bool can = false;
                if (state is Player.UseVineJump vine) can = !VineIsBack(vine);
                else if (state != null && _kinds.Find(k => (k.Moves || k.Slides) && k.Type == state.GetType()) is Kind kind)
                {
                    by = kind.By;
                    // A whip that met nobody has had its cast at once: told then, the word is there before the guests' slam. As the wizard ran on it was too late
                    // for the first of its three (soak-versus-4p 2026-12-29_22-02-09, 77.6 s).
                    // Earth Rebound decides in one frame whether it leaps back. Each frame that the word comes later the guests' wizard is 0.2 units further back.
                    can = !IsOn(kind.Over, state) && (by != Catcher.FreezingLunge || state.isUltimate) && !(by == Catcher.ShockWhip && WhipIsOver(state))
                        && !(by == Catcher.EarthRebound && HadItsCast(state) && !LeapsBack((Player.UseEarthRebound)state));
                }
                var cast = can ? AttackDice.LastCast(slot, Array.IndexOf(wizard!.assignedSkills, state)) : default(CastId);
                // At a pot too, of which nobody is told: then the guests' leaps by itself.
                if (can && cast.IsKnown && state is Player.UseEarthRebound rebound && ReboundMet(rebound)) _ends.Met(slot, by, cast, 0);
                if (_ends.Ended(slot, can && cast.IsKnown, by, cast, can && by == Catcher.FreezingLunge ? NumberOf(state!) : 0, out var nobody))
                {
                    Vector2 lands = LeapPlaces.LandsAt(wizard);
                    nobody.X = lands.x;
                    nobody.Y = lands.y;
                    NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(nobody));
                }
            }
        }

        // Guest: the host's is over and met nobody. What only the guest's met is taken back now, not after a quarter of a second and a round trip.
        private static void HearNobody(TargetCaught word)
        {
#if DEBUG
            if (word.Caster == WordFirst) _wordDone = true;
#endif
            LeapPlaces.Hear(word); // always: a friend's copy may touch somebody only after this
            if (word.By == Catcher.EarthRebound && word.Caster < _noLeap.Length)
            {
                _noLeap[word.Caster] = word.Cast;
                if (StaysThere(word.Caster, word.Cast) && word.Caster == NetManager.OwnSlot) OwnActionPrediction.IsElsewhere();
            }
            if (word.By == Catcher.HeroicLeap && word.Caster < _noLeap.Length)
            {
                _noLeap[word.Caster] = word.Cast;
                LeapsAlone(word.Caster, word.Cast);
            }
            if (!_book.HeardNobody(word, Time.time, meeting => SlidesOn(meeting) || TakeBack(meeting))) return;
            NoteDropped(word, "nobody", 1);
            if (word.Caster == NetManager.OwnSlot) OwnActionPrediction.IsElsewhere();
        }

        // The host's Heroic Leap takes nobody along. Here one was carried through the air for 0.6 s and thrown down, and on the host it stood where it was
        // (soak-versus-4p 2026-12-29_22-02-09, 474.2 s: met on the guests only; 1275.4 s: its shield came up on the host just before the touch, and on the guest just after it).
        // A copy that is a few hundredths behind touches somebody only after that word (trial of SLAMBEGIN, arcana-meets-1 2026-12-30_12-39-11: two times of three), and lets go in its touch (NoteMet).
        private static void LeapsAlone(int caster, CastId cast)
        {
            var wizard = TargetCaughtSync.WizardAt((byte)caster);
            if (wizard == null || wizard.fsm == null || !(wizard.fsm.currentState is Player.UseHeroicLeap leap) || !AttackDice.LastCast(caster, cast.Skill).Equals(cast)) return;
            var carried = HeldTarget.LetGo(leap);
            if (carried == null) return;
#if DEBUG
            Note(Catcher.HeroicLeap, caster, KeyOf(carried), "alone", 0);
#endif
            ThrottledLog.Info("arcana-back", $"[Meets] P{caster}'s HeroicLeap carried somebody here and not on the host: let go", burst: 5);
        }

        // Somebody was met just now, by a touch or by the host's word, and the word that the host's takes nobody along was here before.
        // That word came first and the touch went past (GoesPast), so only the word about the meeting is carried out: the copy took him along all the way (arcana-meets-3 2026-12-30_21-28-50, twice in a row).
        private static void StaysBehind(Kind kind, int caster, CastId cast)
        {
            if (kind.By == Catcher.HeroicLeap && caster < _noLeap.Length && cast.IsKnown && cast.Equals(_noLeap[caster])) LeapsAlone(caster, cast);
        }

        // Called between the frames' work: both are read in the touch that writes them.
        private static void ForgetGone()
        {
            _flightBefore = null;
            _rollBefore = null;
            _book.ForgetOld(Time.time);
#if DEBUG
            HeldTarget.ForgetGone();
            if (_laterMeans != null && GoneThings.IsGone(_laterMeans)) _laterMeans = null;
            if (_scalesOfWord == null || _foeOfWord == null) ForgetTouch(); // Unity's null: also one that is gone
#endif
        }

        // The last rock of Earth Rebound lets its wizard leap back four units if it meets somebody. An enemy that had died just before it on the host and just after it on both guests let him
        // leap there only: 0.37 s in which his player could do nothing, and then 4.4 units back in a tenth of a second (soak-coop-3p 2026-12-30_08-35-52, 372.9 s).
        private static readonly AccessTools.FieldRef<Player.UseEarthRebound, bool> ReboundMet = AccessTools.FieldRefAccess<Player.UseEarthRebound, bool>("targetHit");
        private static readonly AccessTools.FieldRef<Player.UseEarthRebound, bool> LeapsBack = AccessTools.FieldRefAccess<Player.UseEarthRebound, bool>("jumpStarted");
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, bool> HasLanded = AccessTools.FieldRefAccess<Player.BaseJumpState, bool>("hasLanded");
        private static readonly AccessTools.FieldRef<Player.BaseJumpState, Vector2> LeaptFrom = AccessTools.FieldRefAccess<Player.BaseJumpState, Vector2>("startPosition");
        private static readonly CastId[] _noLeap = new CastId[NetManager.MaxSlots]; // guest: each wizard's last cast that met nobody on the host, or takes nobody along. A friend's copy may touch somebody after the word

        // The host's does not leap. The leap here ends where it began, which is where the host's stands, and as on the host no rock bursts. False: it does not leap here, or has landed.
        private static bool StaysThere(int caster, CastId cast)
        {
            var wizard = TargetCaughtSync.WizardAt((byte)caster);
            if (wizard == null || wizard.fsm == null || !(wizard.fsm.currentState is Player.UseEarthRebound rebound) || HasLanded(rebound) && LeapsBack(rebound)
                || !AttackDice.LastCast(caster, cast.Skill).Equals(cast)) return false;
            ReboundMet(rebound) = false;
            if (!LeapsBack(rebound)) return false; // the game ends the cast by itself
            Vector2 at = LeaptFrom(rebound);
            float far = Vector2.Distance(at, wizard.transform.position);
            wizard.transform.position = new Vector3(at.x, at.y, wizard.transform.position.z);
            wizard.rigidbody2D.position = at;
            RefusedCasts.EndFlight(wizard, at);
            wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
            ThrottledLog.Info("rebound-stays", $"[Meets] P{caster}'s Earth Rebound met nobody on the host: its leap back ends after {far:F1} units", burst: 5);
            return true;
        }

        private static readonly FieldInfo SlideClock = AccessTools.Field(typeof(Player.SlideState), "slideStopwatch"), ClockId = AccessTools.Field(typeof(ChaosQuickStopwatch), "cswID");

        // A Blazing Blitz or Tele Strike that met nobody slides on. TakeBack waits until the host's wizard stands or walks, which is after its slide: until then the copy went on
        // striking at nobody, four blows of a Blitz in 0.25 s on both guests (soak-coop-3p 2026-12-29_07-31-13, 1452.2 s). False: this is none of them, or the host's has slid already.
        private static bool SlidesOn(MeetingBook.Meeting meeting)
        {
            if (_kinds.Find(k => k.By == meeting.By)?.Slides != true || PlayerStateSync.HostFree[meeting.Caster]) return false;
            var state = (Player.SkillState)meeting.Who!;
            var wizard = state.parent;
            if (wizard == null || !ReferenceEquals(wizard.fsm.currentState, state) || !AttackDice.LastCast(meeting.Caster, meeting.Cast.Skill).Equals(meeting.Cast)) return true;
            float left = MeetingBook.SlideLeft(meeting.Caster == NetManager.OwnSlot, NetManager.LastRttMs / 1000f);
            if (meeting.By == Catcher.TeleStrike) wizard.movement.dashVector = state.inputVector; // as the game does; Blazing Blitz slides on the way of its dash
            wizard.fsm.ChangeState(left > 0f ? Player.SlideState.staticID : wizard.fsm.defaultStateName);
            if (left > 0f && left < MeetingBook.SlideSec && wizard.fsm.currentState is Player.SlideState slide)
                ClockId.SetValue(SlideClock.GetValue(slide), ChaosStopwatch.Begin(left));
#if DEBUG
            Note(meeting.By, meeting.Caster, meeting.Target, "slid", wizard.fsm.currentState is Player.SlideState ? 1 : 0);
#endif
            ThrottledLog.Info("arcana-back", $"[Meets] P{meeting.Caster}'s {meeting.By} met somebody here and not on the host: it slides on", burst: 5);
            return true;
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _waiting.Clear();
            _bolas.Clear();
#if DEBUG
            _untilDeath.Clear();
            WordOfAnother = false;
            ForgetLater();
            ForgetTouch();
#endif
            _book.Clear();
            _timeOffs.Clear();
            Array.Clear(_restBegunBy, 0, _restBegunBy.Length);
            _ends.Clear();
            Array.Clear(_deathDue, 0, _deathDue.Length);
            Array.Clear(_owners, 0, _owners.Length);
            Array.Clear(_noLeap, 0, _noLeap.Length);
            _onlyByWord.Clear();
            _flightBefore = null;
            _rollBefore = null;
            _charmFrame = -1;
            _charmSilent = false;
#if DEBUG
            HeldTarget.Forget();
#endif
        }

        private static bool IsScales(Catcher by) => by == Catcher.ScalesHelp || by == Catcher.ScalesSlow;

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static float PatienceSec => HostsWord.PatienceSec;

        // A dummy that only this screen has is its own.
        /// <summary>The host says when an arcana has met this one.</summary>
        internal static bool IsTold(Entity? target) => target != null && IsShared(target);

        private static bool IsShared(Entity target) => target is Player || target.GetComponent<EnemyNetId>() != null;

        private static Kind? KindOf(MethodBase method) => _kinds.Find(k => k.Type == method.DeclaringType);

        private static int Marked(Kind kind, object who)
        {
            if (kind.Mark != null) return kind.Mark(who);
            object? mark = kind.Met?.GetValue(who);
            return mark is bool flag ? (flag ? 1 : 0) : mark is int count ? (kind.Each ? count : Math.Min(count, 1))
                : mark is ICollection list ? list.Count : mark is ChaosQuickStopwatch clock ? (clock.IsRunning ? 0 : 1)
                : mark is Transform ? 1 : 0; // whom it met, also one that is gone by now
        }

        private static bool IsOn(FieldInfo? field, object who) => field != null && (field.GetValue(who) is object value && (!(value is bool flag) || flag));

        // The game's own touch could come to this one now.
        private static bool CanMeet(Kind kind, Component one) => (kind.Begun == null || IsOn(kind.Begun, one)) && !IsOn(kind.Over, one) && !(one is Projectile shot && IsInHand(shot));

        /// <summary>
        /// A ball that its wizard still holds and charges. The host's can meet somebody in the frame in which it is let go, and its word was here before the guest's copy
        /// let go of its own: the Chaos Ball ended in the hand, and as only the release makes it a full one, without its pillar (spells-chaos 2026-12-29_03-37-59, 29.3 s).
        /// </summary>
        internal static bool IsInHand(Projectile shot)
        {
            int caster = TargetCaughtSync.CasterOf(shot);
            // An enemy winds up with its bolas, ball or arrow beside it, and lets go of it at the end: until then it touches nobody.
            if (caster < 0 && IsOfAnEnemy(shot) && !(shot is Twister))
                return shot.moveVector == Vector2.zero || shot.attackBox != null && shot.attackBox.collider != null && !(shot.attackBox.collider.enabled && shot.attackBox.gameObject.activeInHierarchy);
            var wizard = caster < 0 ? null : TargetCaughtSync.WizardAt(caster);
            return wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.ProjectileHoldAttackState cast && ReferenceEquals(cast.currentProjectile, shot)
                && shot.attackBox != null && shot.attackBox.collider != null && !shot.attackBox.collider.enabled;
        }

        // An earth knight's Poison Bolas touched a wizard on the host and glided to him. On both guests it waited for the host's word, as a friend's does, and there was none: it flew on past
        // him and burst 2.4 units further on (enemies-earth 2026-12-30_22-45-11, 38.1 s). The knight makes it without naming itself as its parent, so it is known by its attack.
        private static bool IsOfAnEnemy(Projectile shot) => shot is Twister
            || (shot is PoisonBolasProjectile || shot is WaterBallProjectile) && shot.attackBox?.atkInfo?.skillCategory is string whose && !whose.Contains(TargetCaughtSync.Wizard)
            || shot is WindArcherChargedArrow && shot.parentEntity is Enemy && !(shot.parentEntity is AirBoss); // his arrows have numbers of their own (AttackTouchSync)

        // The number of the wizard whose it is, or -1. TargetCaught.Enemy for what an enemy made (TargetCaught.ByEnemies).
        internal static int CasterOf(object who)
        {
            if (who is Player.SkillState state) return state.parent != null ? state.parent.playerID : -1;
            if (who is Projectile shot)
            {
                int wizardOf = TargetCaughtSync.CasterOf(shot);
                return wizardOf < 0 && IsOfAnEnemy(shot) ? TargetCaught.Enemy : wizardOf;
            }
            string? category;
            if (who is Wave wave) category = wave.waveSkillCategory;
            else
            {
                var attack = ((Component)who).GetComponentInChildren<Attack>(true);
                category = attack != null && attack.atkInfo != null ? attack.atkInfo.skillCategory : null;
            }
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && category != null && wizard.skillCategory == category) return wizard.playerID;
            return -1;
        }

        /// <summary>A cast begins under the name of one that never was.</summary>
        internal static void NamedAgain(int slot, CastId cast) => _book.NamedAgain(slot, cast);

        private static CastId CastOf(object who, int caster)
        {
            if (who is Player.SkillState state) return AttackDice.LastCast(caster, Array.IndexOf(state.parent.assignedSkills, state));
            // The vine is there only while its cast runs.
            var wizard = who is VineJumpWhip ? TargetCaughtSync.WizardAt((byte)caster) : null;
            return wizard == null ? default(CastId) : AttackDice.LastCast(caster, Array.FindIndex(wizard.assignedSkills, one => one is Player.UseVineJump));
        }

        // The game makes the leap back of a Flame Punch longer at the first touch and never short again, for as long as the wizard lives. So a touch that
        // one screen missed, or a friend who joined later, made every later leap end 1.5 units elsewhere. In a session each cast begins with the short one.
        private const float ShortLeap = 2.5f;

        private static void LeapsShortAgain(ref float ___jumpRange)
        {
            if (NetManager.IsConnected) ___jumpRange = ShortLeap;
        }

        /// <summary>A boss takes this from a pool: what was noted of its last use is over (PoolUses).</summary>
        internal static void UsedAgain(object thing) => _onlyByWord.Remove(thing);

        // The dice of what made it tell a pillar, a circle, a beam or a spike apart. None: of a cast begun before this guest joined.
        // Rogues and water balls too, of which one wizard has several in the air.
        private static int NumberOf(object who) => who is Player.FreezingLungeState lunge ? LungesDone(lunge) + 1
            : who is ChaosPillar || who is ChaosCircle || who is ChaosBeam || who is IonSpike || who is SwordStorm || who is PhantomRogue
            || who is WaterBallProjectile ? AttackDice.SeedOf((MonoBehaviour)who) : 0;

        // For the log: what only its place tells apart, a shot from a pool that was taken in a use without dice.
        private static void NoteUnnumbered(Catcher by, object who)
        {
            if (who is Projectile shot && !shot.destroyOnDisable && AttackDice.SeedOf(shot) == 0 && !TargetCaught.IsCast(by))
                ThrottledLog.Info("meets-pooled-" + by, $"[Meets] A {by} is one of a pool: it is told by its place only", burst: 1);
        }

        // Every shot, rock or blade that an arcana made has dice of its own too, so also the ones of a volley. The word carries that number,
        // and the live one that has it is the one meant. With another number, or with none, the place decides as before: what was noted of
        // one that is over, and what a guest met itself, goes on carrying only NumberOf. One of a pool has the number of its use (PoolUses).
        internal static int SeedNumber(object who) => NumberOf(who) is int own && own != 0 ? own
            : who is MonoBehaviour thing ? AttackDice.SeedOf(thing) : 0;

        private static float Between(Component one, TargetCaught word, float places) => (float)Closest.Between(NumberOf(one), word.Thing, places);

        // Of a pool, two screens can number the same one differently: there another number says nothing.
        private static bool IsNumbered(Catcher by, Component one) => MeetingBook.HasOwnNumber(by) || one is Projectile shot && shot.destroyOnDisable;

        private static Vector2 PlaceOf(object who) => who is Player.SkillState state ? state.parent.transform.position : ((Component)who).transform.position;

        // ---- every screen ----

        private static bool Meets(object __instance, object? __0, MethodBase __originalMethod, out int __state)
        {
            var kind = KindOf(__originalMethod);
            __state = kind != null && NetManager.IsConnected ? Marked(kind, __instance) : 0;
#if DEBUG
            // Nobody at all: the game's own call at the end of a flight.
            if (Blind >= 0 && !_applying && __0 != null && CasterOf(__instance) == Blind)
            {
                // Just before this the touch has marked a Vacuum Flame as used up. The host's opened there all the same, and its word that it had
                // ended at a wizard held the guest's up (arcana-meets-versus 2026-12-28_10-49-36, host-misses-VacuumFlame-host-signature).
                // The guest's falcon that calls five would end there without them.
                if (kind != null && kind.FliesOn && (NetManager.IsHost || kind.By == Catcher.Falcon)) ((Projectile)__instance).flagForReset = false;
                return false;
            }
#endif
            if (kind == null || _applying || !IsGuest || !IsTold(kind, CasterOf(__instance))) return true;
#if DEBUG
            if ((kind.Slides || kind.By == Catcher.HeroicLeap) && Holds(CasterOf(__instance), () => __originalMethod.Invoke(__instance, new[] { __0 })))
            {
                __state = Skipped;
                return false;
            }
#endif
            if (GoesPast(kind, __instance, __0))
            {
                __state = Skipped;
                return false;
            }
            // Dead on the host, and here it only finishes its attack: the host's cannot meet it any more, and if it had before that, its word does it here. A friend's Earth Drill stopped at such a
            // one, was taken back, and set out again 0.17 s late and 2.9 units from the host's (moments-random-fight 2026-12-31_14-36-58, 149.1 s).
            if (TouchedBy(__0) is Entity fallen && IsShared(fallen) && EnemyStateSync.IsDeadOnHost(fallen))
            {
#if DEBUG
                Note(kind.By, CasterOf(__instance), KeyOf(fallen), "fallen", 0);
#endif
                ThrottledLog.Info("arcana-fallen", $"[Meets] P{CasterOf(__instance)}'s {kind.By} goes past an enemy that is dead on the host", burst: 5);
                if (kind.FliesOn) ((Projectile)__instance).flagForReset = false; // the touch has marked it as used up just before this
                __state = Skipped;
                return false;
            }
            // An enemy's hurts whom the host's touches and goes out after so many touches, so a guest's waits for the word each time,
            // as all attacks of enemies do (AttackTouchSync).
            if (kind.By == Catcher.Twister) return false;
            // Pots and walls count too, so none is counted here.
            if (kind.By == Catcher.StormSword)
            {
#if DEBUG
                if (TouchedBy(__0) is Entity struck && IsShared(struck)) Note(kind.By, CasterOf(__instance), KeyOf(struck), "waits", __state);
#endif
                __state = Skipped;
                return false;
            }
            if (kind.Waits && TouchedBy(__0) is Entity one && IsShared(one))
            {
#if DEBUG
                if (CasterOf(__instance) is int by && by >= 0) Note(kind.By, by, KeyOf(one), "waits", __state);
#endif
                __state = Skipped;
                return false;
            }
            // Nobody, a wall or a pot: that is the game's own way to end a flight, and the same everywhere.
            if (_onlyByWord.Contains(__instance) && TouchedBy(__0) is Entity again && IsShared(again))
            {
                __state = Skipped;
                return false;
            }
            if (!kind.Each && kind.Flying != null && __state == 0 && TouchedBy(__0) is Entity first && IsShared(first) && CasterOf(__instance) is int from && from >= 0)
            {
#if DEBUG
                if (TouchAsWordComes && Holds(from, () => __originalMethod.Invoke(__instance, new[] { __0 })))
                {
                    __state = Skipped;
                    return false;
                }
#endif
                bool copyWaits = (kind.CopiesWait || from == TargetCaught.Enemy) && from != NetManager.OwnSlot;
                if (copyWaits || IsMeantForAnother(kind, from, __instance, KeyOf(first)))
                {
#if DEBUG
                    Note(kind.By, from, KeyOf(first), "waits", 0);
#endif
                    if (!copyWaits) ThrottledLog.Info("arcana-first", $"[Meets] P{from}'s {kind.By} touches somebody here, and the host's word that it met another one is here already", burst: 5);
                    if (kind.FliesOn) ((Projectile)__instance).flagForReset = false; // the touch has marked it as used up just before this
                    __state = Skipped;
                    return false;
                }
            }
            if (kind.Clock != null) _clockBefore = (int)kind.Clock.GetValue(__instance);
            if (__instance is DragonStomp stomp) _wayBefore = stomp.moveVector;
            if (__instance is EarthWheel wheel && __state == 0) _rollBefore = TouchUndo.Remember(wheel);
            // The signature's falcon ends there. What it has called is another's flight.
            if (kind.FliesOn) _flightBefore = __state == 0 && TouchedBy(__0) != null && !(__instance is WindFalcon falcon && falcon.disableOnHit) ? TouchUndo.Remember((Projectile)__instance) : null;
            // A board touches somebody again in each of its strikes, and each one waits.
            if (!kind.Each && kind.CopiesWait && CasterOf(__instance) != NetManager.OwnSlot && TouchedBy(__0) is Entity stops && IsShared(stops))
            {
#if DEBUG
                int whose = CasterOf(__instance), whom = KeyOf(stops);
                if (Log != null && !Log.Exists(e => e.By == kind.By && e.Caster == whose && e.Target == whom && e.How == "waits")) Note(kind.By, whose, whom, "waits", __state);
#endif
                __state = Skipped;
                return false;
            }
            if (!kind.Each || !(TouchedBy(__0) is Entity target)) return true;
            bool marked = __instance is ChaosLunge lunge && LungeMarks.HasMarked(lunge, target);
            if (!marked && !IsShared(target)) return true;
            int caster = CasterOf(__instance);
#if DEBUG
            if (Holds(caster, () => __originalMethod.Invoke(__instance, new[] { __0 })))
            {
                __state = Skipped;
                return false;
            }
#endif
            bool waits = kind.CopiesWait && caster != NetManager.OwnSlot && IsShared(target);
            if (!(IsShared(target) && DoneByWord(kind.By, caster, target, __instance)) && !marked && !waits)
            {
                _charmFrame = kind.By == Catcher.CupidArrow ? Time.frameCount : -1;
                return true;
            }
#if DEBUG
            if (waits) Note(kind.By, caster, KeyOf(target), "waits", __state);
#endif
            __state = Skipped;
            return false;
        }

        private const int Skipped = int.MaxValue;

        // Whether the host tells whom one of this owner's met. The host asks this before it tells, and a guest before it lets a copy wait: what nobody tells about must not wait. Since
        // TWOLEFTVERSUS an earth knight's bolas waited as a friend's does, for a word that never came. tools/PatchCheck/Named.cs sees to it that both ask.
        private static bool IsTold(Kind kind, int caster) => caster >= 0 && (kind.By != Catcher.Twister || caster == TargetCaught.Enemy); // a wizard's twister has no such touch

        // The word waits for a frame until a thing that has just been made can take it, and the physics come before that. The guest's Lightning Sword touched another wizard in between:
        // the four swords and the bursts came 3.3 units beside the host's (soak-versus-4p 2026-12-30_15-26-47, 1751.2 s).
        private static bool IsMeantForAnother(Kind kind, int caster, object who, int touched)
        {
#if DEBUG
            if (AfterTouch) return false; // the step holds the word back until this touch
#endif
            return _waiting.Exists(waits => IsHere(waits) && MeetingBook.IsForAnother(waits.Word, kind.By, caster, touched, ReferenceEquals(waits.Found, who) || Closest.Same(SeedNumber(who), waits.Word.Thing)
                || waits.Word.Thing == 0 && SeedNumber(who) == 0 && IsTheOnlyOne(kind, caster, who)));
        }

        // What has no number is told by its place. A Lightning Sword that this wizard has once needs neither.
        private static bool IsTheOnlyOne(Kind kind, int caster, object who)
        {
            foreach (Component one in kind.Flying!.Look(Time.time))
                if (one != null && !ReferenceEquals(one, who) && CasterOf(one) == caster && Marked(kind, one) == 0) return false;
            return true;
        }

        private static bool IsHere(Waiting word)
        {
#if DEBUG
            return Time.time >= word.From;
#else
            return true;
#endif
        }

        // The charm of a Cupid arrow sounds at the host's word, a round trip after the guest's own arrow has struck. One that only the guest's struck was taken back,
        // but its player had heard it (moments-random 2026-12-29_03-12-18, 336.7 s). The blow itself sounds at once, so the arrow does not feel late.
        private const string CharmSound = "Charm";
        private static int _charmFrame = -1; // the game does now what an own arrow's touch does
        private static bool _charmSilent;   // and its charm made no sound

        private static bool CharmSounds(string __0, ref AudioSource? __result)
        {
            if (_charmFrame != Time.frameCount || __0 != CharmSound) return true;
            _charmFrame = -1;
            _charmSilent = true;
            __result = null;
            return false;
        }

        private static void SoundCharm(Entity target) => SoundManager.PlayAudioWithDistance(CharmSound, (Vector2)target.transform.position, null, 24f, -1f, 1f, false); // as the game does it

        private static int KeyOf(Entity shared) =>
            shared is Player wizard ? wizard.playerID : MeetingBook.KeyOf(TargetCaught.Enemy, (ushort)shared.GetComponent<EnemyNetId>().Id);

        private static Entity? TouchedBy(object? what) =>
            what is Entity entity ? entity : what is Collider2D collider && collider != null ? collider.GetComponentInParent<Entity>() : null;

        // The word was here before the copy came so far, and has done it. The game would do it a second time.
        private static bool DoneByWord(Catcher by, int caster, Entity target, object who)
        {
            int key = KeyOf(target);
            if (!_book.WasDone(by, caster, CastOf(who, caster), key, who, Time.time)) return false;
#if DEBUG
            Note(by, caster, key, "skip", 0);
#endif
            return true;
        }

        // The host's word that this cast met nobody was here first.
        private static bool GoesPast(Kind kind, object who, object? what)
        {
            if (!kind.Moves && !kind.Slides && kind.By != Catcher.Vine || !(TouchedBy(what) is Entity target) || !IsShared(target)) return false;
            int caster = CasterOf(who);
            if (caster < 0) return false;
            var cast = CastOf(who, caster);
            if (!cast.IsKnown || !_book.GoesPast(new TargetCaught { By = kind.By, Caster = (byte)caster, Cast = cast, Thing = SeedNumber(who) }, Time.time)) return false;
#if DEBUG
            Note(kind.By, caster, KeyOf(target), "past", 0);
#endif
            ThrottledLog.Info("arcana-past", $"[Meets] P{caster}'s {kind.By} goes past somebody here, as the host's has", burst: 5);
            return true;
        }

        private static void HasMet(object __instance, object? __0, MethodBase __originalMethod, int __state)
        {
            bool silent = _charmSilent;
            _charmFrame = -1;
            _charmSilent = false;
            int before = _book.Count;
            NoteMet(__instance, __0, __originalMethod, __state);
            if (!silent) return;
            if (_book.Count > before) _book.Last.Silent = true;
            else if (TouchedBy(__0) is Entity charmed) SoundCharm(charmed); // no word will come
        }

        private static void NoteMet(object __instance, object? __0, MethodBase __originalMethod, int __state)
        {
            if (_applying || __state == Skipped || !NetManager.SessionActive && !IsGuest || !(KindOf(__originalMethod) is Kind kind)) return;
#if DEBUG
            if (Blind >= 0 && CasterOf(__instance) == Blind) return;
#endif
            if (kind.By == Catcher.EarthRebound && IsGuest && CasterOf(__instance) is int by && by >= 0 && _noLeap[by].IsKnown && CastOf(__instance, by).Equals(_noLeap[by]))
            {
                ReboundMet((Player.UseEarthRebound)__instance) = false;
                return;
            }
            var target = TouchedBy(__0) ?? StruckNobody(kind, __instance, __0);
            if (target == null || (kind.Met != null || kind.Mark != null) && Marked(kind, __instance) <= __state) return;
            int caster = CasterOf(__instance);
            if (!IsTold(kind, caster)) return;
            var cast = CastOf(__instance, caster);
            if (TargetCaught.IsCast(kind.By) && !cast.IsKnown) return;
            if (kind.By == Catcher.Lunge) _clockBefore = LungeMarks.Last;
            Tell(kind.By, caster, target, __instance, cast, Marked(kind, __instance));
            if (IsGuest) StaysBehind(kind, caster, cast);
        }

        // The stones of a Boulder Shield, a stone wall, a ward or high grass have health and are nobody, and a sword of Sword Storm counts its strikes at them too. On guests it counts
        // none and waits for the word of the last one. There was no word for a last strike at a stone: the host's six swords broke at the stones that somebody had just called, and
        // on all three guests they circled on for three seconds (soak-versus-4p 2026-12-30_08-25-10, 345.5 s). As with a pot, the word names their wizard.
        private static Entity? StruckNobody(Kind kind, object who, object? what) =>
            kind.By == Catcher.StormSword && what is Collider2D && CasterOf(who) is int caster && caster >= 0 ? TargetCaughtSync.WizardAt((byte)caster) : null;

        private static void Tell(Catcher by, int caster, Entity target, object who, CastId cast, int marked)
        {
            if (!IsShared(target))
            {
                if (!MeetsWhom.TellsOfPots(by) || !(TargetCaughtSync.WizardAt((byte)caster) is Player owner)) return;
                target = owner;
            }
            var wizard = target as Player;
            Vector2 at = PlaceOf(who);
            NoteUnnumbered(by, who);
            var word = new TargetCaught
            {
                Caster = (byte)caster, By = by, Target = wizard != null ? (byte)wizard.playerID : TargetCaught.Enemy,
                EnemyId = wizard != null ? (ushort)0 : (ushort)target.GetComponent<EnemyNetId>().Id, X = at.x, Y = at.y, Cast = cast, Thing = SeedNumber(who), Lashes = WhipLashes.Made(who)
            };
            if (by == Catcher.ScalesHelp && wizard != null && NetManager.IsHost) NameRests(wizard, ref word);
            int key = MeetingBook.KeyOf(word.Target, word.EnemyId);
#if DEBUG
            Note(by, caster, key, "touch", marked, at);
            NoteFlight(by, caster, key, who);
#endif
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(word));
                if (by == Catcher.Vine || _kinds.Find(k => k.By == by) is Kind told && (told.Moves || told.Slides)
                    && !(who is Player.UseHeroicLeap leap && !HeldTarget.TakesAlong(leap))) // then the guests hear "nobody" as well: whom it met is known, and that it stays behind
                    _ends.Met(caster, by, cast, word.Thing);
            }
            else
            {
                _book.Met(new MeetingBook.Meeting { By = by, Caster = (byte)caster, Cast = cast, Target = key, Who = who, Whom = target, At = Time.time, X = at.x, Y = at.y, WhomX = target.transform.position.x, WhomY = target.transform.position.y, Thing = NumberOf(who), Mark = SeedNumber(who), Clock = _clockBefore, Before = _flightBefore != null && ReferenceEquals(_flightBefore.Shot, who) ? _flightBefore : who is DragonStomp ? (object)_wayBefore : who is EarthWheel ? _rollBefore : null });
                TellOwnTouch(by, caster, word);
            }
        }

        /// <summary>
        /// Host: this shot has just been ended where its player's screen said that it ended (PropSync). The game opens a flame then without anybody that it met, and so nobody was told: that player's
        /// screen took its own meeting back, the flame flew on from there and opened a second time, 4.6 units away (clear-view-4p 2027-01-02_02-32-46, 67.7 s). As with a pot, the word names their wizard.
        /// </summary>
        internal static void EndedForItsPlayer(Projectile shot)
        {
            if (!(_kinds.Find(k => k.Type == shot.GetType()) is Kind kind) || !MeetsWhom.OpensAtItsEnd(kind.By)) return;
            int caster = CasterOf(shot);
            if (caster < 0 || !(TargetCaughtSync.WizardAt((byte)caster) is Player owner)) return;
#if DEBUG
            Note(kind.By, caster, KeyOf(owner), "ended", 1, PlaceOf(shot));
#endif
            Tell(kind.By, caster, owner, shot, CastOf(shot, caster), 1);
        }

        // ---- guest ----

#if DEBUG
        /// <summary>A test made up a word about this thing and has seen what it wanted to see: it is not carried out any more.</summary>
        internal static void Unsay(int thing) => _waiting.RemoveAll(waits => waits.Word.Thing == thing);
#endif

        /// <summary>The host's word.</summary>
        internal static void Hear(TargetCaught word)
        {
            if (word.Target == TargetCaught.Nobody)
            {
                HearNobody(word);
                return;
            }
            if (_waiting.Count >= MostWaiting) return;
#if DEBUG
            if (WordAfterDeath && IsHereAlive(word))
            {
                _untilDeath.Add(new KeyValuePair<TargetCaught, float>(word, Time.time + WaitSec));
                return;
            }
#endif
            Take(word);
        }

#if DEBUG
        // For guest-trades-places: the first word about a bolt names another one of the nine, which has met nobody. Once the two have changed places, a second word names the number that the
        // first one had before: it means the one that flies on now, and that one has to meet the wizard who cast it.
        internal static bool WordOfAnother;
        private static TargetCaught? _laterWord;
        private static CurrentBurst? _laterMeans;
        private static int _tradedIn = -1;

        private static void NameAnother(ref TargetCaught word)
        {
            int its = word.Thing, caster = word.Caster;
            if (!WordOfAnother || word.By != Catcher.CurrentBurst || its == 0) return;
            var kind = _kinds.Find(k => k.By == Catcher.CurrentBurst);
            CurrentBurst? other = null;
            foreach (Component one in kind.Flying!.Look(Time.time))
                if (one is CurrentBurst bolt && bolt != null && bolt.gameObject.activeInHierarchy && CasterOf(bolt) == caster && Marked(kind, bolt) == 0 && SeedNumber(bolt) != 0 && SeedNumber(bolt) != its) other = bolt;
            if (other == null) return;
            WordOfAnother = false;
            var later = word;
            later.Target = word.Caster;
            later.EnemyId = 0;
            _laterWord = later;
            _laterMeans = other;
            word.Thing = SeedNumber(other);
        }

        private static void SayLater()
        {
            if (!_laterWord.HasValue || _tradedIn < 0 || Time.frameCount <= _tradedIn) return;
            var word = _laterWord.Value;
            if (_laterMeans != null)
            {
                word.X = _laterMeans.transform.position.x;
                word.Y = _laterMeans.transform.position.y;
            }
            ForgetLater();
            _waiting.Add(new Waiting { Word = word, Target = TargetCaughtSync.TargetOf(word), Until = Time.time + WaitSec });
            Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "traded", 0);
        }

        internal static void ForgetLater()
        {
            _laterWord = null;
            _laterMeans = null;
            _tradedIn = -1;
        }

        /// <summary>How many bolts of this wizard are springing back from somebody.</summary>
        internal static int BoltsThatMet(int caster) => System.Array.FindAll(AutoTest.SceneThings.All<CurrentBurst>(), one => one != null && one.gameObject.activeInHierarchy && CasterOf(one) == caster
            && (bool)AccessTools.Field(typeof(CurrentBurst), "targetHit").GetValue(one)).Length;
#endif

        private static void Take(TargetCaught word)
        {
#if DEBUG
            NameAnother(ref word);
            word.X += WordBeside;
            if (WordAtCaster || NamesCaster)
            {
                word.Target = word.Caster;
                word.EnemyId = 0;
            }
            if (WordAtOther && word.Target == TargetCaught.Enemy)
                foreach (var one in EnemyStateSync.SnapshotIds())
                    if (one.Value is Knight && one.Value.GetComponent<EnemyNetId>().Id is var id && id != word.EnemyId)
                    {
                        word.EnemyId = (ushort)id;
                        break;
                    }
#endif
#if DEBUG
            if (word.Target == TargetCaught.Enemy && EnemyStateSync.EntityOf(word.EnemyId) == null) Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "fell", 0);
#endif
            var waiting = new Waiting { Word = word, Target = TargetCaughtSync.TargetOf(word), Until = Time.time + WaitSec };
#if DEBUG
            waiting.From = Time.time + WordLate;
            waiting.Until += WordLate + (WordAtEnd ? LongestFlight : 0f);
#endif
            waiting.IsFirst = word.By == Catcher.Bolas && word.Thing != 0 && !_bolas.Contains(word.Thing);
            if (waiting.IsFirst) _bolas.Enqueue(word.Thing);
            if (_bolas.Count > MostWaiting) _bolas.Dequeue();
            _waiting.Add(waiting);
            if (IsScales(word.By)) _scales.Soon();
            else _kinds.Find(k => k.By == word.By)?.Flying?.Soon();
        }

#if DEBUG
        // For target-dies: the word is handed over only when the guest's target has died, whichever news came first. After WaitSec without a death it goes to the living one, and
        // the step says so.
        internal static bool WordAfterDeath;
        private static readonly List<KeyValuePair<TargetCaught, float>> _untilDeath = new List<KeyValuePair<TargetCaught, float>>(); // until when

        private static bool IsHereAlive(TargetCaught word) => word.Target == TargetCaught.Enemy && EnemyStateSync.EntityOf(word.EnemyId) != null;

        private static void HandOverAfterDeath()
        {
            for (int i = 0; i < _untilDeath.Count;)
            {
                var next = _untilDeath[i];
                if (IsHereAlive(next.Key) && Time.time < next.Value) { i++; continue; }
                _untilDeath.RemoveAt(i);
                Take(next.Key);
            }
        }
#endif

        // ---- host: the touch of the player whose cast it is ----

        private struct OwnersWord
        {
            public OwnTouch Word;
            public float Until; // 0: none
        }

        private static readonly OwnersWord[] _owners = new OwnersWord[NetManager.MaxSlots];

        // A Frost Surf ends with a burst at the first one that its board cannot carry along. At the edge of its reach the guest's own board touched a coffin and the host's did not: on the
        // guest the ride was over, on the host the wizard rode on for 1.8 seconds, and whatever its player did meanwhile was lost, two strikes of a sword and the burst itself
        // (playthrough-earth 2026-12-30_14-49-56, 250.6 s). The player saw what they did, so that touch counts, if it can have been: see OwnTouchWire.Judge.
        private static void HearOwners()
        {
            for (int slot = 0; slot < _owners.Length; slot++)
            {
                if (_owners[slot].Until == 0f) continue;
                var word = _owners[slot].Word;
                var kind = _kinds.Find(k => k.By == word.By);
                var wizard = TargetCaughtSync.WizardAt(slot);
                var state = kind == null || wizard == null || wizard.fsm == null ? null : wizard.assignedSkills[word.Cast.Skill] as Player.SkillState;
                var target = TargetCaughtSync.TargetOf(new TargetCaught { By = word.By, Target = word.Target, EnemyId = word.EnemyId });
                bool isIt = state != null && state.GetType() == kind!.Type;
                bool began = isIt && AttackDice.LastCast(slot, word.Cast.Skill).Equals(word.Cast);
                var answer = OwnTouchWire.Judge(isIt, began, began && ReferenceEquals(wizard!.fsm!.currentState, state), began && Rides(state!), began && Marked(kind!, state!) > 0,
                    target != null && word.Target != slot && CanStop(target), began && target != null ? Gap(state!, target) : float.MaxValue, Time.time >= _owners[slot].Until);
                if (answer == OwnTouchWire.Answer.Wait) continue;
                _owners[slot].Until = 0f;
                int before = isIt ? Marked(kind!, state!) : 0;
                if (answer == OwnTouchWire.Answer.Take)
                {
                    Do(kind!, state!, target!);
                    if (Marked(kind!, state!) <= before) answer = OwnTouchWire.Answer.No;
                }
                bool takes = answer == OwnTouchWire.Answer.Take;
#if DEBUG
                Note(word.By, slot, MeetingBook.KeyOf(word.Target, word.EnemyId), takes ? "owner" : "refused", before);
#endif
                if (takes) Tell(word.By, slot, target!, state!, word.Cast, Marked(kind!, state!)); // to everybody, as one of its own
                ThrottledLog.Info("arcana-owner", takes ? $"[Meets] P{slot}'s {word.By} met somebody on its player's screen first: it counts here" : $"[Meets] P{slot}'s {word.By} met somebody on its player's screen, and that does not count here", burst: 5);
            }
        }

        // Before its jump has landed the board meets nobody.
        internal static bool Rides(Player.SkillState state) => state is Player.UseFrostSurf surf && HasLanded(surf);

        // As the game asks. In co-op no wizard is touched.
        private static bool CanStop(Entity target) => target.health != null && target.health.ignoreGrab && target.health.CurrentHealthValue > 0 && (!(target is Player) || GameController.pvpOn)
            && target.hurtBoxCollider != null && target.hurtBoxCollider.enabled && target.hurtBoxCollider.gameObject.activeInHierarchy;

        private static readonly AccessTools.FieldRef<Player.UseFrostSurf, Surfboard?> BoardOf = AccessTools.FieldRefAccess<Player.UseFrostSurf, Surfboard?>("curSurfboard");

        // How far the target's body is from the farthest that the board reaches, on this screen. The box of its attack is on for some moments only and has no bounds in between.
        private static float Gap(Player.SkillState state, Entity target)
        {
            var board = state is Player.UseFrostSurf surf ? BoardOf(surf) : null;
            if (board == null || board.attack == null || board.attack.collider == null) return float.MaxValue;
            var box = board.attack.collider;
            Vector2 half = box is BoxCollider2D square ? 0.5f * square.size : box is CircleCollider2D circle ? new Vector2(circle.radius, 0f) : box is CapsuleCollider2D capsule ? 0.5f * capsule.size : Vector2.zero;
            Vector2 size = box.transform.lossyScale;
            float reach = Mathf.Max(Mathf.Abs(half.x * size.x), Mathf.Abs(half.y * size.y));
            Vector2 middle = box.transform.TransformPoint(box.offset);
            var body = target.hurtBoxCollider.bounds;
            return Mathf.Max(0f, Mathf.Sqrt(body.SqrDistance(new Vector3(middle.x, middle.y, body.center.z))) - reach);
        }

#if DEBUG
        /// <summary>For the test: this guest says that its own wizard's cast met this one, whether it did or not.</summary>
        internal static void SayOwnTouch(Player.SkillState cast, byte target, ushort enemyId)
        {
            int slot = NetManager.OwnSlot;
            TellOwnTouch(Catcher.FrostSurf, slot, new TargetCaught { Target = target, EnemyId = enemyId, Cast = CastOf(cast, slot) });
        }
#endif

        private static void TellOwnTouch(Catcher by, int caster, TargetCaught word)
        {
            if (caster == NetManager.OwnSlot && OwnTouchWire.Counts(by))
                NetManager.SendMsg(MsgType.OwnTouch, OwnTouchWire.Write(new OwnTouch { Slot = (byte)caster, By = by, Target = word.Target, EnemyId = word.EnemyId, Cast = word.Cast }));
        }

        private static void Tick()
        {
            if (NetManager.IsHost && NetManager.SessionActive)
            {
                HearOwners(); // before it says that the cast met nobody
                TellNobody();
            }
            if (!IsGuest) return;
            PayTimeOffs();
#if DEBUG
            HandOverAfterDeath();
            if (TouchAsWordComes) LetTouch();
            SayLater();
#endif
            if (_waiting.Count > 0)
            {
                LookAtOnce();
                foreach (var kind in _kinds) kind.Flying?.Frame(Time.time);
                _scales.Frame(Time.time);
            }
            for (int i = 0; i < _waiting.Count;)
            {
                var next = _waiting[i];
#if DEBUG
                if (IsHeldBack(next)) { i++; continue; }
#endif
                // One that throws is not tried again: it would hold up all others, frame after frame.
                _waiting.RemoveAt(i);
                var target = next.Target != null ? next.Target : TargetCaughtSync.TargetOf(next.Word);
                if (target == null && MeetsWhom.AsksNobody(next.Word.By)) target = TargetCaughtSync.WizardAt(next.Word.Caster);
                bool done = target != null ? Follow(next, target) : _book.HeardOfGone(next.Word);
                if (!done && Time.time < next.Until) _waiting.Insert(i++, next);
                else if (!done) Missed(next.Word, target == null ? "its target is unknown here" : "there is none here");
            }
            if (_book.Count > 0) _book.Unsaid(Time.time, PatienceSec + HostsWord.Longer(PatienceSec), TakeBack); // a host that stands still says nothing, so nothing is refused by that
#if DEBUG
            LetTouch();
            BringTouch();
#endif
        }

        // The word can be here while the shot that it means is still on the bow or in the hand, or not made yet. It was looked for as the word came, and then every 0.1 s: a wind archer's
        // arrow that had 60 to 110 ms to the wall was over before the next look, and the wizard was hurt three times with no whirl of air to be seen (fault-bandwidth-256k at 120 pictures
        // 2027-01-02_07-49-38, 56.5 s, on both guests). Its number says which one it is, so that costs no search.
        private static void LookAtOnce()
        {
            foreach (var next in _waiting)
            {
                if (next.SeenFlying || next.Word.Thing == 0 || !AttackDice.TryFindShot(next.Word.Thing, out var shot) || shot == null || !shot.gameObject.activeInHierarchy) continue;
                foreach (var kind in _kinds)
                {
                    if (kind.By != next.Word.By || kind.Flying == null || !kind.Type.IsInstanceOfType(shot) || !CanMeet(kind, shot)) continue;
                    next.SeenFlying = true;
                    kind.Flying.Soon();
                }
            }
        }

#if DEBUG
        /// <summary>For the test: the scene was searched for things of this kind a moment ago.</summary>
        internal static void HasLooked(Catcher by) => _kinds.Find(k => k.By == by)?.Flying?.HasLooked(Time.time);
#endif

        /// <summary>
        /// Guest: the host's wizard had done its work with this cast before a blow or a fall cut it, and the copy here is about to be made to. Some decide by whom they have met what that work is: Earth
        /// Rebound leaps back only then. The word of the meeting was here and waited for the third rock, which is thrown in that very call. Done a moment later, it found the leap left out, and the wizard
        /// stood in ice without the sound and the dust of its take-off (moments-4 2027-01-01_03-00-23, 43.5 s).
        /// </summary>
        internal static void HearNow(Player.SkillState state)
        {
            int slot = state.parent.playerID;
            for (int i = 0; i < _waiting.Count; i++)
            {
                var next = _waiting[i];
                if (next.Word.Caster != slot || _kinds.Find(k => k.By == next.Word.By)?.Late != Late.GoOn || _kinds.Find(k => k.By == next.Word.By)!.Type != state.GetType()) continue;
#if DEBUG
                if (IsHeldBack(next)) continue;
#endif
                var target = next.Target != null ? next.Target : TargetCaughtSync.TargetOf(next.Word);
                if (target == null) continue;
                _waiting.RemoveAt(i--); // as in the loop over them: one that throws is not tried again
                if (!Follow(next, target)) _waiting.Insert(++i, next);
            }
        }

#if DEBUG
        private static bool IsHeldBack(Waiting next) =>
            Time.time < next.From || Time.time < next.Until && (WordAtEnd && !HasEnded(next.Word) || WordAtBurst && !BurstsNext(next.Word) || HoldsWord != null && HoldsWord(next.Word) || AfterTouch && !HasHeld(next));

        // As FollowSpent asks: the one that the word means, by its place and number.
        private static bool HasEnded(TargetCaught word) =>
            _kinds.Find(k => k.By == word.By) is Kind kind && LateBursts.HasEnded(word.By, word.Caster, new Vector2(word.X, word.Y), kind.Beside, WordLate, word.Thing);
#endif

#if DEBUG
        private static bool BurstsNext(TargetCaught word) => TargetCaughtSync.WizardAt(word.Caster) is Player wizard && wizard.fsm != null && _kinds.Find(k => k.By == word.By) is Kind kind
            && wizard.fsm.currentState is Player.SkillState state && state.GetType() == kind.Type && AttackDice.LastCast(word.Caster, word.Cast.Skill).Equals(word.Cast) && IsOn(kind.Over, state);
#endif

        private static void Missed(TargetCaught word, string why)
        {
            NoteDropped(word, "missed", 0);
            ThrottledLog.Info("arcana-meets", $"[Meets] P{word.Caster}'s {word.By} met somebody on the host only, and nothing is to be seen of it here: {why}", burst: 5);
        }

        // Why the word of the host changed nothing here, in a Debug build. The lines in the log are throttled, so a failed step said nothing
        // (arcana-meets-versus 2026-12-28_14-28-45, guest-misses-ShieldCharge-guest).
        [System.Diagnostics.Conditional("DEBUG")]
        private static void NoteDropped(TargetCaught word, string how, int marked)
        {
#if DEBUG
            Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), how, marked);
#endif
        }

        // False: not yet.
        private static bool Follow(Waiting waiting, Entity target)
        {
            var word = waiting.Word;
            if (IsScales(word.By)) return FollowScales(word, target);
            var kind = _kinds.Find(k => k.By == word.By);
            if (kind == null) return true;
            if (kind.Flying == null) return FollowCast(kind, word, target);
            if (!FollowThing(kind, waiting, target)) return false;
            // It drops a bomb at each one it touches, so the word about another one is no news about whom it stays at. A Poison Bolas glides to the first one that it met, and strikes there.
            if (waiting.IsFirst)
                foreach (Component one in kind.Flying.Look(Time.time))
                    if (one != null && Closest.Same(SeedNumber(one), word.Thing) && CasterOf(one) == word.Caster && !GoesOver(kind, word, one, target))
                        NoteDropped(word, HeldTarget.HasBurst(one) ? "burst" : "stays", 0);
            return true;
        }

        private static bool FollowCast(Kind kind, TargetCaught word, Entity target)
        {
            var wizard = TargetCaughtSync.WizardAt(word.Caster);
            if (wizard == null || wizard.fsm == null || !(wizard.assignedSkills[word.Cast.Skill] is Player.SkillState state) || state.GetType() != kind.Type) return false;
            if (!AttackDice.LastCast(word.Caster, word.Cast.Skill).Equals(word.Cast)) return false; // it has yet to begin here
            bool isLunge = kind.By == Catcher.FreezingLunge && ReferenceEquals(wizard.fsm.currentState, state);
            if (isLunge && word.Thing > NumberOf(state)) return false; // the same for this lunge
            if (kind.By == Catcher.ShockWhip) WhipLashes.Hear(state, target, word.Lashes);
            var answer = _book.Hear(word, kind.Each, out var here);
            if (answer != MeetingBook.Answer.New)
            {
                if (kind.By == Catcher.ShockWhip) WhipLashes.MakeUp(state, target);
                if (here != null && here.Silent) SoundCharm(target);
                LateMeets.Heard(state);
#if DEBUG
                if (answer == MeetingBook.Answer.OtherHere) NoteDead(word, here);
#endif
                if (answer == MeetingBook.Answer.OtherHere && GoesOver(kind, word, state, target)) return true;
                NoteDropped(word, "known", Marked(kind, state));
                return true;
            }
            if (kind.Moves && word.Caster == NetManager.OwnSlot) OwnActionPrediction.IsElsewhere(); // it ran on here, or stops later than the host's
            if (isLunge && word.Thing < NumberOf(state))
            {
                NoteDropped(word, "over", 1); // the next one has begun, and may go on
                return true;
            }
            bool runs = ReferenceEquals(wizard.fsm.currentState, state);
            if (!kind.Each && Marked(kind, state) > 0)
            {
                // A clock that stands: it may not have begun yet. The upgraded drill bores a second time in the same cast.
                if (runs && (kind.By == Catcher.FrostSurf || kind.By == Catcher.EarthDrill)) return false;
                // The wolf bursts at the end of its dash too.
                if (kind.By != Catcher.FrostSurf && kind.By != Catcher.EarthDrill)
                {
                    NoteDropped(word, "marked", Marked(kind, state));
                    return true;
                }
            }
            if (runs && (kind.Begun != null && !IsOn(kind.Begun, state) || kind.By == Catcher.EarthRebound && (int)Jumps.GetValue(state) < (int)MostJumps.GetValue(state)))
                return false;
            // A friend's copy can hear of it before the first step of its dash. Its own touch comes first then, with all that it shows.
            if (runs && LateMeets.JustBegan(state)) return false;
            LateMeets.Heard(state);
            if (runs && kind.By == Catcher.ShieldCharge && IsOn(kind.Over, state) && LateMeets.BurstsThere(state, new Vector2(word.X, word.Y)))
            {
                kind.Met!.SetValue(state, true);
                Shown(kind, word, state);
                return true;
            }
            if (runs ? IsOn(kind.Over, state) : kind.Late != Late.StillDo && (kind.Late != Late.Resume || !Resume(wizard, state)))
            {
                // Shield Charge and Heroic Leap have burst or leapt all the same.
                if (LateMeets.Show(kind.By, state, target, new Vector2(word.X, word.Y))) Shown(kind, word, state, late: true);
                else NoteDropped(word, "over", runs ? 1 : 0);
                return true;
            }
            if (!runs && kind.Late == Late.StillDo)
            {
                LateMeets.InItsForm(state, () => Do(kind, state, target));
                Shown(kind, word, state, late: true);
                return true;
            }
            bool boltsThere = kind.By == Catcher.PiercingShock && Marked(kind, state) > 0 && (bool)BoltsMade.GetValue(state);
            if (runs && kind.Late == Late.GoOn && !boltsThere)
            {
                // It has seen that it met nobody and waits for the end of its pose. The game looks once more.
                state.skillExecuted = false;
                if (kind.By == Catcher.PiercingShock) BoltsMade.SetValue(state, false);
            }
            if (kind.By == Catcher.TeleStrike) StrikeFrom(wizard, new Vector2(word.X, word.Y));
            Do(kind, state, target);
            // The news of a blow is no slower than this word. If it was here first, the cast has done its work as one that met nobody, and the blow ends it before its next frame: so it is done once more now.
            if (runs && kind.Late == Late.GoOn && !boltsThere && WizardHitSync.HadWorked(word.Caster, word.Cast)) WizardHitSync.DoItsWork(state);
            StaysBehind(kind, word.Caster, word.Cast);
            if (kind.By == Catcher.ShockWhip) WhipLashes.MakeUp(state, target);
            // The game counts one more for the upgraded form as it makes the stream.
            if (boltsThere) LateMeets.OneMoreBolt((Player.UsePiercingShock)state, Marked(kind, state) - (state.IsEmpowered ? 1 : 0), state.parent.attackOriginTrans.position + 0.5f * (Vector3)state.inputVector);
            Shown(kind, word, state);
            return true;
        }

        // Tele Strike dashes 48 units a second until it meets somebody, and strikes around the place where its wizard was then. The host's met one in its first step. A guest's dashed on
        // until the word came: it struck 2.4 units further on, and the wizard crept back for 0.8 s (soak-versus-4p 2026-12-30_08-25-10, 457.1 s). Nobody sees it now, so it goes there at once.
        private static void StrikeFrom(Player wizard, Vector2 at)
        {
            PlayerStateSync.Place(wizard, at);
            WizardMoves.PutHere(wizard.playerID);
            if (wizard.playerID == NetManager.OwnSlot) OwnActionPrediction.ForgetPath();
        }

        // A Blazing Blitz ends for good in the frame after its target is dead, and a body can still be touched. On both guests it caught the body of a blob that had died 0.12 s before, the
        // host's went past that and struck a small one that had come out of it, for a second: the word about that one was here a few frames later, and there was nothing left to go over
        // (playthrough-earth 2026-12-30_17-08-13, 781.8 s). The patience is over once the news has been read after it, not in a long frame before that (see AwaitWord). So the end waits until the host's word is here, or its patience is over. The player can dash out meanwhile, as in the strikes.
        private static bool Waits(Player.UseBlazingBlitz blitz) => IsGuest && _book.Count > 0 && _book.IsAsked(blitz, HostsWord.ReadAt, PatienceSec) && HeldTarget.HoldsTheDead(blitz);

        private static bool WaitsAtTheDead(Player.UseBlazingBlitz __instance)
        {
#if DEBUG
            if (HostGoesOn && NetManager.IsHost && HeldTarget.HoldsTheDead(__instance))
                foreach (var knight in AutoTest.SceneThings.All<Knight>())
                    if (knight != null && knight.gameObject.activeInHierarchy && !HeldTarget.IsDead(knight)) { HeldTarget.GoOver(Catcher.BlazingBlitz, __instance, knight); break; }
#endif
            if (!Waits(__instance)) return true;
            HeldTarget.MayDashOut(__instance);
            return false;
        }

        private static bool StrikesNoDead(Player.UseBlazingBlitz __instance) => !Waits(__instance) && !AwaitsTheDeath(__instance);

        // The host says at once that an enemy has no health left, and that it is dead in the next frame or, on a busy computer, 50 to 170 ms later. The game's Blitz goes to its last blow at a
        // target with less than 25 health and leaves that blow out at a dead one: on both guests the friend's struck it, on the host it did not (playthrough-earth 2026-12-30_17-08-13, 927.5 s).
        // So it strikes no more until the death is here. Some do get up again: then it goes on after the usual patience.
        private static readonly float[] _deathDue = new float[NetManager.MaxSlots];

        private static bool AwaitsTheDeath(Player.UseBlazingBlitz blitz)
        {
            if (!IsGuest) return false;
            int slot = blitz.parent.playerID;
            if (HeldTarget.StrikesTheDying(blitz)) return HostsWord.IsAwaited(ref _deathDue[slot], holdsWizard: true);
            _deathDue[slot] = 0f;
            return false;
        }

#if DEBUG
        // For guest-held-dies: whether the one that it held here was dead as the word about another one came.
        private static void NoteDead(TargetCaught word, MeetingBook.Meeting? here)
        {
            if (here != null && HeldTarget.IsDead(here.Whom as Entity)) Note(word.By, word.Caster, here.Target, Time.time - here.At >= PatienceSec ? "dead-late" : "dead", 0);
        }
#endif

        // It met somebody else here, and holds on to that one. False: it does not, or no longer.
        private static bool GoesOver(Kind kind, TargetCaught word, object who, Entity target)
        {
            if (!HeldTarget.Holds(kind.By) || !HeldTarget.GoOver(kind.By, who, target)) return false;
            NoteDropped(word, "aimed", 1);
            ThrottledLog.Info("arcana-other", $"[Meets] P{word.Caster}'s {word.By} holds somebody else on the host: it goes over to that one", burst: 5);
            return true;
        }

        // The strikes of Tele Strike take the wizard away for half a second. Its dash is so short that the own one is over when the word
        // comes. OnEnter would begin a new cast, with its dice and its cost, so the state is only taken up again.
        private static bool Resume(Player wizard, Player.SkillState state)
        {
            if (wizard.IsDead || wizard.playerID == NetManager.OwnSlot && NetManager.LastRttMs > ResumeMs) return false;
            if (!(wizard.fsm.currentState is Player.SlideState) && !PlayerStateSync.IsFree(wizard)) return false;
#if DEBUG
            if (IsBusy) return false;
#endif
            TakeUp(wizard, state);
            Show.Invoke(state, new object[] { false });
            LateMeets.Resumes(state);
            return true;
        }

        private static void TakeUp(Player wizard, Player.SkillState state)
        {
            wizard.fsm.currentState.OnExit();
            wizard.fsm.previousState = wizard.fsm.currentState;
            wizard.fsm.currentState = state;
            wizard.movement.EndMovement();
        }

        private static readonly AccessTools.FieldRef<Player.UseVineJump, Vector2> LeapsTo = AccessTools.FieldRefAccess<Player.UseVineJump, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<Player.UseVineJump, bool> VineIsBack = AccessTools.FieldRefAccess<Player.UseVineJump, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<Player.UseVineJump, bool> HasLeapt = AccessTools.FieldRefAccess<Player.UseVineJump, bool>("jumpStarted");

        // The vine is back an eighth of a second after it was out. With a longer round trip the own wizard has come to rest where it was by then: it met nobody
        // here. The host's leaps, so this one still does; else it would stand there for half a second and then be drawn there.
        // False: not yet.
        private static bool LeapsLate(TargetCaught word, Entity target)
        {
            var wizard = TargetCaughtSync.WizardAt(word.Caster);
            if (wizard == null || wizard.fsm == null || target.hurtBoxTransform == null || !(wizard.assignedSkills[word.Cast.Skill] is Player.UseVineJump state)
                || !AttackDice.LastCast(word.Caster, word.Cast.Skill).Equals(word.Cast)) return false; // it has yet to begin here
            bool runs = ReferenceEquals(wizard.fsm.currentState, state);
            if (runs && !(VineIsBack(state) && HasLeapt(state))) return false; // its vine is not to be seen yet, or its leap begins in the next frame
            bool isFree = runs || wizard.fsm.currentState is Player.SlideState || PlayerStateSync.IsFree(wizard);
            if (LeapsTo(state) != Vector2.zero || wizard.IsDead || !isFree || wizard.playerID == NetManager.OwnSlot && NetManager.LastRttMs > ResumeMs)
            {
                if (wizard.playerID == NetManager.OwnSlot) OwnActionPrediction.IsElsewhere();
                NoteDropped(word, "over", runs ? 1 : 0); // it leapt to somebody here, or does something else by now
                return true;
            }
            TakeUp(wizard, state);
            LeapsTo(state) = target.hurtBoxTransform.position;
            // Its cast has been announced once already: relics count that.
            var relics = wizard.skillExecEventHandlers;
            wizard.skillExecEventHandlers = null;
            try { state.ExecuteSkill(); }
            finally { wizard.skillExecEventHandlers = relics; }
#if DEBUG
            Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "late", 1);
#endif
            ThrottledLog.Info("arcana-meets", $"[Meets] P{word.Caster}'s {word.By} met somebody on the host only; the wizard still leaps there", burst: 5);
            return true;
        }

        // It met somebody at the end of its flight, and the one here is over.
        private static bool FollowSpent(TargetCaught word, Vector2 at, Entity target, float beside)
        {
            float late = 0f;
#if DEBUG
            late = WordLate;
#endif
            int shown = LateBursts.Show(word.By, word.Caster, at, beside, late, target, word.Thing);
            if (shown < 0) return false;
#if DEBUG
            Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "late", shown);
#endif
            ThrottledLog.Info("arcana-meets", $"[Meets] P{word.Caster}'s {word.By} met somebody on the host only; what follows comes here too, after its flight: {shown}", burst: 5);
            return true;
        }

        // Also those that are over: the game leaves them there for a second.
        private static IEnumerable<float> DistancesOf(Kind kind, TargetCaught word, Vector2 at)
        {
            foreach (Component one in kind.Flying!.Look(Time.time))
                if (one != null && CasterOf(one) == word.Caster) yield return Between(one, word, Vector2.Distance(one.transform.position, at));
        }

        private static bool FollowThing(Kind kind, Waiting waiting, Entity target)
        {
            var word = waiting.Word;
            var at = new Vector2(word.X, word.Y);
            if (waiting.Since == 0f) waiting.Since = Time.time;
#if DEBUG
            if (AtPart && kind.By == Catcher.ChaosBall) at = PartsPlace(kind, word.Caster, at);
#endif
            // Only when all of them can be seen.
            if (kind.Stands && !kind.Flying!.Looks) return false;
#if DEBUG
            if ((TouchBeside > 0f || TouchThere) && kind.Stands && !waiting.BesideTouched)
            {
                waiting.BesideTouched = true;
                _book.Met(new MeetingBook.Meeting { By = word.By, Caster = word.Caster, Cast = word.Cast, Target = MeetingBook.KeyOf(word.Target, word.EnemyId), At = Time.time, X = word.X + TouchBeside, Y = word.Y, Thing = TouchThere ? word.Thing ^ 1 : 0 });
            }
#endif
            // A pillar that had met nobody was over as the word came, and one 0.81 units away took it: that one was not taken back and burned on,
            // and the right one did not (spells-chaos 2026-12-28_06-33-36, 64.8 s).
            float beside = kind.Stands ? Closest.Reach(kind.Beside, DistancesOf(kind, word, at)) : kind.Beside;
            var answer = _book.Hear(word, kind.Each, out var here, kind.Stands ? beside : float.MaxValue, itself: MeetingBook.HasOwnNumber(kind.By));
            Component? best = answer != MeetingBook.Answer.New ? (Component?)here!.Who : null;
            if (answer == MeetingBook.Answer.New)
            {
                float least = beside;
                bool bestFree = false;
                if (!kind.Stands) // one that flies, of a friend who stands a few units off here, flies so far beside
                {
                    int its = 0;
                    foreach (Component one in kind.Flying!.Look(Time.time))
                        if (one != null && CasterOf(one) == word.Caster && (!(kind.Each || Marked(kind, one) == 0) || CanMeet(kind, one))) its++;
                    float ago = 0f;
#if DEBUG
                    ago = WordLate;
#endif
                    least = beside = Closest.Limit(its + LateBursts.Ended(word.By, word.Caster, ago), beside);
                }
                foreach (Component one in kind.Flying!.Look(Time.time))
                {
                    if (one == null || CasterOf(one) != word.Caster) continue;
                    // One that is held in the hand yet meets nobody. A wall stops it too, and then only its place is wrong.
                    bool free = kind.Each || Marked(kind, one) == 0;
                    if (free && !CanMeet(kind, one)) continue;
                    // The word about the third falcon of a cast was here before that one, and the second, which dived already, took it: the third
                    // touched its knight without a word, was taken back and flew to the wall (spells-air 2026-12-29_04-18-39 and 05-09-21, 254.7 s).
                    if (IsNumbered(kind.By, one) && !MeetingBook.MayBeMeant(SeedNumber(one), word.Thing, free, Time.time - waiting.Since)) continue;
                    // Without a number (a cast begun before this guest joined) one of the cast before could be meant: it lies at the same place for a second and more after its end.
                    if (!free && (one is ChaosBeam || one is ChaosCircle) && !CanMeet(kind, one)) continue;
                    float away = Between(one, word, free ? Away(one, at) : Vector2.Distance(one.transform.position, at));
                    // A tendril that still goes along with its wizard is not told by its place. The guest's cast is ahead of the host's by the way there
                    // and back, and the cast carries the wizard on: in versus 2.5 units in 0.17 s, and the guest's tendril was too far from where the
                    // host's had touched, so nothing grew from that one here (arcana-meets-versus 2026-12-28_14-28-45, guest-misses-Tendril-guest).
                    if (free && one is CreepingTendril tendril && GoesAlong(tendril)) away = 0f;
                    if (one is VineJumpWhip) away = 0f; // a wizard has one at a time
                    if (Closest.Same(SeedNumber(one), word.Thing)) away = 0f;
                    if (away >= beside || bestFree && !free || (free == bestFree && away >= least)) continue;
                    least = away;
                    best = one;
                    bestFree = free;
                }
                // The one that has the next tendril already is not meant: that next one is, and it is yet to come here.
                if (kind.By == Catcher.Tendril && !bestFree) best = null;
                // Air Channel shoots three arrows, one after the other and side by side. The word about the first can come when that one has just
                // ended here and the others still fly: one of those took it, and at the last word there was none left to show anything.
                float late = 0f;
#if DEBUG
                late = WordLate;
#endif
                // A Water Ball that a wall has stopped bursts on there, and has the number that the word names. It was put where the host's had met somebody and
                // stayed there for the two bursts it had left, while the host's flew on for twelve units with six or seven (arcana-meets-1 2026-12-29_00-20-55).
                if (best != null && !bestFree && !kind.Stands && LateBursts.IsOver(word.By, word.Caster, word.Thing, late))
                    return FollowSpent(word, at, target, beside);
                if (best != null && !kind.Stands && LateBursts.Nearest(word.By, word.Caster, at, beside, late) + Closer < least)
                    return FollowSpent(word, at, target, beside);
                if (best == null)
                {
                    // It can touch somebody in the frame in which it appears, so the word is here before it, and it is past soon.
                    if (kind.By == Catcher.Rogue || kind.By == Catcher.Vine) kind.Flying.Soon();
                    if (kind.By == Catcher.Vine) return LeapsLate(word, target);
                    return FollowSpent(word, at, target, beside);
                }
                // One that a cast has made in this very frame has not had its Start yet: it takes no touch, and would begin anew after it.
                if (bestFree && (waiting.Found != best || waiting.FoundIn == Time.frameCount))
                {
                    if (waiting.Found != best) waiting.FoundIn = Time.frameCount;
                    waiting.Found = best;
                    kind.Flying.Soon();
                    return false;
                }
                if (bestFree && kind.FliesOn && best is Projectile ball && !(best is WindFalcon)) FliesAsLong(ball, at);
                if (!kind.Stands) Move(best, at);
                if (bestFree && best is EarthRebound rock) LateMeets.MeetsAfterItsEnd(rock, target);
                if (bestFree) Do(kind, best, target);
#if DEBUG
                if (bestFree) NoteFlight(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), best);
#endif
                if (bestFree && best is CreepingTendril grown) TurnNext(grown, at, target);
                kind.Flying.Changed();
                Shown(kind, word, best);
                return true;
            }
            // It has touched the same ones here, and perhaps in another order.
            if (kind.By == Catcher.Vine)
            {
                if (best is VineJumpWhip vine && vine != null && CanMeet(kind, vine)) Do(kind, vine, target);
                return true;
            }
            if (answer == MeetingBook.Answer.OtherHere && kind.By == Catcher.LightningSword)
            {
                int aimed = TouchUndo.SwordsGoFor(here!.Whom as Entity, target, TargetCaughtSync.WizardAt(word.Caster)?.skillCategory, Time.time - here.At);
#if DEBUG
                Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "aimed", aimed);
#endif
                ThrottledLog.Info("arcana-meets", $"[Meets] P{word.Caster}'s {word.By} met somebody else on the host: {aimed} swords go for that one", burst: 5);
                return true;
            }
#if DEBUG
            if (answer == MeetingBook.Answer.OtherHere) NoteDead(word, here);
#endif
            if (answer == MeetingBook.Answer.OtherHere && GoesOver(kind, word, here!.Who!, target) && kind.By != Catcher.Rogue && kind.By != Catcher.CurrentBurst) return true; // those two are also put to the host's place, below
            if (answer == MeetingBook.Answer.OtherHere && kind.By == Catcher.Falcon)
            {
                TouchUndo.FalconsGoFor((WindFalcon)here!.Who!, here.Whom as Entity, target);
                return true;
            }
            if (answer == MeetingBook.Answer.OtherHere && kind.By == Catcher.Tendril)
            {
                if (TouchUndo.PutOut(here!, here!.Whom as Entity, null, Time.time - here.At) && TouchUndo.GrowsAgain((CreepingTendril)here.Who!)) Do(kind, here.Who!, target);
                TurnNext((CreepingTendril)here.Who!, at, target);
                return true;
            }
            if (kind.By == Catcher.Tendril) TurnNext((CreepingTendril)here!.Who!, at, target);
            if (TradesPlaces(kind, here!, word, at)) return true;
            // Here it met somebody else, or at another place. It has gone on since then, so it is moved by the difference. One that does
            // something for each one it meets flies on, and would be moved again at the next.
            if (best != null && best.gameObject.activeInHierarchy && !kind.Each && !kind.Stands && MeetingBook.MetElsewhere(here!, word, out float dx, out float dy))
            {
                Vector2 was = best.transform.position;
                Move(best, was + new Vector2(dx, dy));
#if DEBUG
                Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "moved", Mathf.RoundToInt(Vector2.Distance(was, best.transform.position)),
                    new Vector2(here!.X, here.Y) + ((Vector2)best.transform.position - was));
#endif
            }
            return true;
        }

        // Current Burst sends nine bolts at once, and two can reach somebody in the same step; which of them meets them is chance. That one turns back and the other flies on:
        // the host's to the right and the guest's upwards, 3 units apart at the wall (spells-versus-lightning-host 2026-12-28_22-10-05, 76.7 s). All nine are alike,
        // so the two take each other's way.
        private static bool TradesPlaces(Kind kind, MeetingBook.Meeting here, TargetCaught word, Vector2 at)
        {
            if (!MeetingBook.IsAnother(here, word)) return false;
            ThrottledLog.Info("arcana-meets-other", $"[Meets] another one of P{word.Caster}'s {word.By} met somebody on the host than here", burst: 5);
            if (!(here.Who is CurrentBurst met) || met == null || !met.gameObject.activeInHierarchy) return false;
            CurrentBurst? other = null;
            foreach (Component one in kind.Flying!.Look(Time.time))
                if (one is CurrentBurst bolt && bolt != null && bolt.gameObject.activeInHierarchy && CasterOf(bolt) == word.Caster && Marked(kind, bolt) == 0 && Closest.Same(SeedNumber(bolt), word.Thing)) other = bolt;
            if (other == null) return false;
            Vector2 on = met.moveVector, back = other.moveVector, touched = new Vector2(here.X, here.Y);
            float ago = Time.time - here.At, slowly = -met.moveSpeed * LateBursts.BackSpeed;
            Quaternion turned = met.transform.rotation, turnedOther = other.transform.rotation;
            var flown = new Vector2(MeetingBook.GoneOn(touched.x, on.x, other.moveSpeed, ago), MeetingBook.GoneOn(touched.y, on.y, other.moveSpeed, ago));
            var sprungBack = new Vector2(MeetingBook.GoneOn(at.x, back.x, slowly, ago), MeetingBook.GoneOn(at.y, back.y, slowly, ago));
            SendOn(other, Globals.GetLinecastVector(touched, flown, ChaosCollisions.layerAllWallAndObst), on, on * other.moveSpeed, turned);
            SendOn(met, sprungBack, back, back * slowly, turnedOther);
            // Their numbers too. The next word named the one that had met somebody before, which was put twelve units aside with its lightning, and the one that it meant met nobody here
            // (spells-lightning 2026-12-30_15-50-32, 100.0 s).
            int number = SeedNumber(met);
            AttackDice.Renumber(met, word.Thing);
            AttackDice.Renumber(other, number);
#if DEBUG
            if (_laterWord.HasValue && ReferenceEquals(other, _laterMeans)) _tradedIn = Time.frameCount;
#endif
            ThrottledLog.Info("arcana-meets", $"[Meets] another bolt of P{word.Caster}'s {word.By} met somebody on the host: the two change places", burst: 5);
            return true;
        }

        private static void SendOn(CurrentBurst bolt, Vector2 from, Vector2 way, Vector2 speed, Quaternion turned)
        {
            Move(bolt, from);
            bolt.moveVector = way;
            bolt.rigidbody2D.velocity = speed;
            bolt.transform.rotation = turned;
        }

#if DEBUG
        /// <summary>For the test: the host's word names a place where the guest has one of the small balls around the Chaos Ball.</summary>
        internal static bool AtPart;
        internal static int PartsNamed;

        private static Vector2 PartsPlace(Kind kind, int caster, Vector2 at)
        {
            foreach (Component one in kind.Flying!.Look(Time.time))
            {
                if (one == null || CasterOf(one) != caster || CanMeet(kind, one)) continue;
                PartsNamed++;
                return one.transform.position;
            }
            return at;
        }
#endif

        // Before it is put there: from the touch on it flies as long as the host's.
        private static void FliesAsLong(Projectile ball, Vector2 at)
        {
            Vector2 on = at - (Vector2)ball.transform.position;
            HostsWord.Lengthen(ball, -MeetingBook.SkippedSec(on.x, on.y, ball.moveVector.x, ball.moveVector.y, ball.moveSpeed));
        }

        private static void Move(Component thing, Vector2 to)
        {
            // The rebound follows whom it met; the lunge flies on along its wizard's way; what the sword calls comes around whom it met; a falcon
            // turns towards its target by itself, but the signature's calls its five where it is; the claymore has gone off where it was.
            if (thing is BoltClaymore mine && (bool)AccessTools.Field(typeof(BoltClaymore), "detonated").GetValue(mine)) return;
            if (thing is EarthRebound || thing is ChaosLunge || thing is LightningSword || thing is WindFalcon falcon && !CallsFive(falcon) || thing is VineJumpWhip) return;
            var body = thing.GetComponent<Rigidbody2D>();
            if (body != null) body.position = to;
            thing.transform.position = new Vector3(to.x, to.y, thing.transform.position.z);
        }

        private static readonly AccessTools.FieldRef<PhantomRogue, Vector2> DashWay = AccessTools.FieldRefAccess<PhantomRogue, Vector2>("initDashVec");

        // One that has flown past the place counts by how far beside it it flew.
        private static float Away(Component thing, Vector2 at)
        {
            Vector2 left = at - (Vector2)thing.transform.position;
            Vector2 way = thing is Projectile shot ? shot.moveVector.normalized : thing is PhantomRogue rogue ? DashWay(rogue).normalized
                : thing is EarthWheel wheel ? wheel.targetVector.normalized : Vector2.zero;
            if (way == Vector2.zero) return left.magnitude;
            float ahead = Vector2.Dot(left, way);
            return (ahead < 0f ? left - way * ahead : left).magnitude;
        }

        private static readonly AccessTools.FieldRef<CreepingTendril, CreepingTendril?> NextOf = AccessTools.FieldRefAccess<CreepingTendril, CreepingTendril?>("currentCT");
        private static readonly AccessTools.FieldRef<CreepingTendril, Vector2> BeganTo = AccessTools.FieldRefAccess<CreepingTendril, Vector2>("initialRotationVec");
        private static readonly AccessTools.FieldRef<CreepingTendril, bool> GrowsBack = AccessTools.FieldRefAccess<CreepingTendril, bool>("isEmpowered");
        private static readonly AccessTools.FieldRef<CreepingTendril, Transform> Picture = AccessTools.FieldRefAccess<CreepingTendril, Transform>("spriteTrans");
        private static readonly AccessTools.FieldRef<CreepingTendril, Transform> Blow = AccessTools.FieldRefAccess<CreepingTendril, Transform>("attackTrans");

        // The next tendril begins the way from the last one to whom that met, and swings on from there. Half a unit between the two copies of a wizard who stands right
        // before an enemy turned that by 33 degrees, and its end was 1.7 units elsewhere all the time (moved-aside 2026-12-28_21-56-38, 104.8 s).
        // at: where the host's stood.
        private static void TurnNext(CreepingTendril first, Vector2 at, Entity target)
        {
            if (first == null || target.hurtBoxCollider == null || !(NextOf(first) is CreepingTendril next) || next == null) return;
            Vector2 way = (Vector2)target.hurtBoxCollider.transform.position - at, was = BeganTo(next);
            if (GrowsBack(first)) way = -way;
            if (way.sqrMagnitude < 1e-4f || was == Vector2.zero) return;
            float turn = Mathf.DeltaAngle(Mathf.Atan2(was.y, was.x) * Mathf.Rad2Deg, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            BeganTo(next) = way.normalized;
            Picture(next).Rotate(0f, 0f, turn);
            Blow(next).Rotate(0f, 0f, turn);
        }

        private static void Do(Kind kind, object who, Entity target)
        {
            // Of those that take a collider only the tendril looks at it; the game itself gives the balls none at the end of the flight.
            object? given = kind.By == Catcher.Tendril ? target.hurtBoxCollider : kind.Meet.GetParameters()[0].ParameterType == typeof(Collider2D) ? null : (object)target;
            // A Water Ball flies on more slowly from one that cannot be moved. A pot does not slow it, but the wizard that stands for the pot could.
            if (who is WaterBallProjectile && target is Player named && MeetsWhom.MeansPot(named.playerID, CasterOf(who))) given = null;
            if (who is SwordStorm sword)
            {
                // The time of this one was over here just before the word about the host's last strike came: it flies already, and would shatter in the middle of its
                // way, 6 units short of the host's (spells-water 2026-12-29_17-54-17, 231.4 s).
                if (IsLetGo(sword)) return;
                Strikes.SetValue(who, (int)MostStrikes.GetValue(null) - 1); // this is its last
            }
            _applying = true;
            try { kind.Meet.Invoke(who, new[] { given }); }
            finally { _applying = false; }
#if DEBUG
            if (NamesCaster) HeldTarget.MetByWord(kind.By, who);
#endif
            // It has called its five. The game ends it by the touch itself, which this one never had.
            if (who is WindFalcon falcon && falcon.disableOnHit) falcon.ResetProjectile();
        }

        /// <summary>Guest: the game's own answer to a touch, for one that was over here.</summary>
        internal static void MeetsByWord(Catcher by, object who, Entity target)
        {
            if (_kinds.Find(k => k.By == by) is Kind kind) Do(kind, who, target);
        }

        private static void Shown(Kind kind, TargetCaught word, object who, bool late = false)
        {
            if (kind.Each && !late) _book.Done(word, who, Time.time);
#if DEBUG
            _wordDone = true;
            Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), late ? "late" : "word", Marked(kind, who), who is Component thing && thing != null ? (Vector2)thing.transform.position : default);
#endif
            ThrottledLog.Info("arcana-meets", $"[Meets] P{word.Caster}'s {word.By} met somebody on the host only; done here too{(late ? ", after its cast" : "")}", burst: 5);
        }

        private static readonly FieldInfo SlamBegun = AccessTools.Field(typeof(Player.UseShockWhip), "groundAtkStarted");
        private static readonly AccessTools.FieldRef<Player.SkillState, bool> HadItsCast = AccessTools.FieldRefAccess<Player.SkillState, bool>("skillExecuted");

        private static bool WhipIsOver(Player.SkillState whip) => HadItsCast(whip);

        // False: not yet.
        private static bool TakeBack(MeetingBook.Meeting meeting)
        {
            var target = meeting.Whom as Entity;
            int marked = 0;
            if (meeting.By == Catcher.CupidArrow)
            {
                if (target != null) Charm.Invoke(meeting.Who, new object[] { target, false });
                if (ReferenceEquals(Charmed.GetValue(meeting.Who), target)) Charmed.SetValue(meeting.Who, null);
            }
            else if (IsScales(meeting.By))
            {
                if (target == null) return true;
                EndScales(target);
                if (meeting.By == Catcher.ScalesHelp && target is Player helped) GiveTimeBack(helped, meeting.Who is BabylonScales scales && !ReferenceEquals(scales, null) ? TimeOff(scales) : 0f);
            }
            else if (_kinds.Find(k => k.By == meeting.By)?.Ends == true)
            {
                var state = (Player.SkillState)meeting.Who!;
                var wizard = state.parent;
                if (wizard == null || !ReferenceEquals(wizard.fsm.currentState, state) || !AttackDice.LastCast(meeting.Caster, meeting.Cast.Skill).Equals(meeting.Cast))
                    return true;
                // The host's wizard is through with it: it met nobody, and no word is under way.
                if (!PlayerStateSync.HostFree[meeting.Caster]) return false;
                wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
            }
            else if (_kinds.Find(k => k.By == meeting.By) is Kind kind && kind.Clock != null)
            {
                if ((Component)meeting.Who! == null || IsOn(kind.Over, meeting.Who!)) return true;
                // The old clock has run on. The blows that were due since are not made up for.
                while (ChaosStopwatch.GetRemainingCharges(meeting.Clock) > 0) ChaosStopwatch.CheckInterval(meeting.Clock, true);
                kind.Clock.SetValue(meeting.Who, meeting.Clock);
                kind.Met!.SetValue(meeting.Who, false);
                OnlyByWord(meeting.Who!);
                marked = Marked(kind, meeting.Who!);
            }
            else if (meeting.By == Catcher.ShockWhip)
            {
                // The slam strikes three times at each one that the whip met. With nobody left the game ends the cast by itself.
                var whip = (Player.SkillState)meeting.Who!;
                var slam = _kinds.Find(k => k.By == meeting.By);
                if (slam == null || target == null || whip.parent == null || !ReferenceEquals(whip.parent.fsm.currentState, whip) || IsOn(slam.Over, whip)
                    || !AttackDice.LastCast(meeting.Caster, meeting.Cast.Skill).Equals(meeting.Cast)) return true;
                var met = (List<Transform>)slam.Met!.GetValue(whip);
                met.Remove(target.transform);
                if (met.Count == 0 && IsOn(SlamBegun, whip)) slam.Over!.SetValue(whip, true); // else the ground shakes once more
                marked = met.Count;
            }
            else if (meeting.By == Catcher.EarthRebound) StaysThere(meeting.Caster, meeting.Cast);
            else if (meeting.By == Catcher.BlazingCombo)
            {
                // Its next fists fly again. Where the wizard stands is put right by its place.
                var combo = (Player.SkillState)meeting.Who!;
                var stopped = _kinds.Find(k => k.By == meeting.By);
                if (stopped == null || combo.parent == null || !ReferenceEquals(combo.parent.fsm.currentState, combo) || IsOn(stopped.Over, combo)
                    || !AttackDice.LastCast(meeting.Caster, meeting.Cast.Skill).Equals(meeting.Cast)) return true;
                stopped.Met!.SetValue(combo, false);
            }
            else if (meeting.Before is TouchUndo.Flight flight && _kinds.Find(k => k.By == meeting.By) is Kind ball)
            {
                OnlyByWord(meeting.Who!); // first: it may touch somebody as it is put back
                float far = TouchUndo.GoOn(flight, ball.Met!, Time.time - meeting.At);
                if (far < 0f) return true;
                marked = Marked(ball, meeting.Who!);
#if DEBUG
                Note(meeting.By, meeting.Caster, meeting.Target, "on", Mathf.RoundToInt(far));
                if (flight.Shot.flagForReset) Note(meeting.By, meeting.Caster, meeting.Target, "used", 0);
#endif
            }
            else if (meeting.Before is TouchUndo.Roll roll)
            {
                OnlyByWord(meeting.Who!); // first, as above
                if (!TouchUndo.RollsOn(roll, Time.time - meeting.At)) return true;
            }
            else if (meeting.Who is DragonStomp stomp && meeting.By == Catcher.DragonStomp)
            {
                if (!TouchUndo.SpeedsUp(stomp, meeting.Before is Vector2 way ? way : Vector2.zero)) return true;
            }
            else if (!TouchUndo.PutOut(meeting, target, TargetCaughtSync.WizardAt(meeting.Caster)?.skillCategory, Time.time - meeting.At)) return true;
#if DEBUG
            Note(meeting.By, meeting.Caster, meeting.Target, "back", marked);
#endif
            ThrottledLog.Info("arcana-back", $"[Meets] P{meeting.Caster}'s {meeting.By} met somebody here and not on the host: taken back", burst: 5);
            return true;
        }

        private static void OnlyByWord(object thing)
        {
            _onlyByWord.RemoveWhere(one => (Component)one == null);
            _onlyByWord.Add(thing);
        }

        // ---- Babylon Scales ----

#if DEBUG
        private static bool ScalesMeet(BabylonScales __instance, Entity __0, MethodBase __originalMethod)
        {
            int caster = Blind < 0 && WordFirst < 0 ? -1 : CasterOf(__instance);
            if (caster >= 0 && caster == WordFirst) _scalesTouched = true;
            return caster < 0 || caster != Blind && !(IsGuest && Holds(caster, () => __originalMethod.Invoke(__instance, new object[] { __0 })));
        }
#endif

        // help: a wizard who stands in them as they meet somebody. The game takes the time off its cooldowns right after this.
        private static void Scaled(BabylonScales __instance, Entity __0, bool __1)
        {
            if (_applying || __0 == null || !NetManager.SessionActive && !IsGuest) return;
            int caster = CasterOf(__instance);
            if (caster < 0) return;
            if (IsGuest && IsShared(__0) && DoneByWord(__1 ? Catcher.ScalesHelp : Catcher.ScalesSlow, caster, __0, __instance))
            {
                // The word took the time off already, and the game takes it off again right after this.
                if (__1 && __0 is Player had)
                    foreach (var cooldown in had.cooldownManager.cooldowns.Values)
                        if (cooldown.RemainingTime > 0f) cooldown.ReduceRemainingTime(-TimeOff(__instance));
                return;
            }
            bool here = __1 && __0 is Player && !NetManager.IsHost;
            if (here) _rest[((Player)__0).playerID] = RestOf((Player)__0);
            int before = _book.Count;
            Tell(__1 ? Catcher.ScalesHelp : Catcher.ScalesSlow, caster, __0, __instance, default(CastId), 1);
            if (here && _book.Count > before) _book.Last.Before = TakenHere((Player)__0);
        }

        private static Dictionary<string, float> RestOf(Player wizard)
        {
            var rest = new Dictionary<string, float>();
            foreach (var pair in wizard.cooldownManager.cooldowns)
                if (pair.Value.RemainingTime > 0f) rest[pair.Key] = pair.Value.RemainingTime;
            return rest;
        }

        private static bool FollowScales(TargetCaught word, Entity target)
        {
            if (_book.Hear(word, true, out var met) != MeetingBook.Answer.New)
            {
                if (word.By == Catcher.ScalesHelp && target is Player had && met?.Before is Taken taken && !ReferenceEquals(met.Who, null)) SettleRests(had, word, TimeOff((BabylonScales)met.Who), taken);
                return true;
            }
            foreach (var scales in _scales.Look(Time.time))
            {
                if (scales == null || CasterOf(scales) != word.Caster) continue;
                bool help = word.By == Catcher.ScalesHelp;
                _applying = true;
                try { Scale.Invoke(scales, new object[] { target, help }); }
                finally { _applying = false; }
                if (help && target is Player wizard) TakeTimeOff(wizard, word, TimeOff(scales));
                _book.Done(word, scales, Time.time);
#if DEBUG
                if (help && target is Player one) _helpedByWord |= 1 << one.playerID;
                // Each wizard has a word of its own, and the next one can come a picture later. Let go at the first, the guest's own touch was before the second word
                // (arcana-meets-1 2026-12-31_22-58-25, 1 of 5).
                if (HasWordOfEach()) _wordDone = true;
                if (!help && word.Caster == WordFirst)
                {
                    _scalesOfWord = scales;
                    _foeOfWord = target;
                }
                Note(word.By, word.Caster, MeetingBook.KeyOf(word.Target, word.EnemyId), "word", 1);
#endif
                return true;
            }
            return false;
        }

        // As CooldownManager.LowerAllCoolDownTimers, but of the arcana only those that the host's took it off.
        private static void TakeTimeOff(Player wizard, TargetCaught word, float sec)
        {
            foreach (var cooldown in wizard.cooldownManager.cooldowns.Values)
                if (cooldown.RemainingTime > 0f && !IsOfAnArcana(wizard, cooldown)) cooldown.ReduceRemainingTime(sec);
            SettleRests(wizard, word, sec, null);
            if (wizard.hud != null) wizard.hud.MiscPing("HourglassUI");
        }

        private static readonly TimeOffs _timeOffs = new TimeOffs();
        private static readonly ushort[,] _restBegunBy = new ushort[NetManager.MaxSlots, InputState.Skills]; // the cast that began each cooldown. Not always the last cast: a signature goes off while its arcana rests

        private static void RestBegins(Player.SkillState __instance)
        {
            var wizard = __instance.parent;
            if (wizard == null || !NetManager.SessionActive && !IsGuest || __instance.cooldownRef == null || __instance.cooldownRef.RemainingTime <= 0f) return;
            int slot = wizard.playerID, skill = PlayerStateSync.SlotOf(wizard, __instance);
            if (slot >= 0 && slot < NetManager.MaxSlots && skill >= 0 && skill < InputState.Skills) _restBegunBy[slot, skill] = AttackDice.CastNumber(__instance);
        }

        private static bool IsOfAnArcana(Player wizard, Cooldown cooldown)
        {
            foreach (var arcana in PlayerStateSync.ArcanaOf(wizard))
                if (arcana != null && ReferenceEquals(arcana.cooldownRef, cooldown)) return true;
            return false;
        }

        private static float RestAt(Player wizard, int skill)
        {
            var cooldown = PlayerStateSync.ArcanaAt(wizard, skill)?.cooldownRef;
            return cooldown != null ? Mathf.Max(0f, cooldown.RemainingTime) : 0f;
        }

        // Host, just before the game shortens them.
        private static void NameRests(Player wizard, ref TargetCaught word)
        {
            word.RestOf = new ushort[InputState.Skills];
            for (int i = 0; i < InputState.Skills; i++)
            {
                if (RestAt(wizard, i) <= 0f) continue;
                word.Rests |= (byte)(1 << i);
                word.RestOf[i] = _restBegunBy[wizard.playerID, i];
            }
        }

        private sealed class Taken
        {
            public readonly int[] By = new int[InputState.Skills];     // the cast whose cooldown it was, None = it did not run
            public readonly float[] Left = new float[InputState.Skills]; // no more than this can have been taken off
        }

        // Guest, just before the game shortens them.
        private static Taken TakenHere(Player wizard)
        {
            var taken = new Taken();
            for (int i = 0; i < InputState.Skills; i++)
            {
                taken.By[i] = RunningOf(wizard, i);
                taken.Left[i] = RestAt(wizard, i);
            }
            return taken;
        }

        // The cast whose cooldown runs here now.
        private static int RunningOf(Player wizard, int skill) => RestAt(wizard, skill) > 0f ? _restBegunBy[wizard.playerID, skill] : TimeOffs.None;

        // taken: what this screen's own touch shortened, null = it has not.
        private static void SettleRests(Player wizard, TargetCaught word, float sec, Taken? taken)
        {
            for (int i = 0; i < InputState.Skills; i++)
            {
                if (!(PlayerStateSync.ArcanaAt(wizard, i) is Player.SkillState arcana) || arcana.cooldownRef == null) continue;
                int onHost = (word.Rests & 1 << i) == 0 ? TimeOffs.None : word.RestOf != null ? word.RestOf[i] : 0;
                var step = TimeOffs.Next(onHost, taken != null ? taken.By[i] : TimeOffs.None, RunningOf(wizard, i), arcana.isChargeSkill);
                if ((step & TimeOffs.Step.Take) != 0) arcana.cooldownRef.ReduceRemainingTime(sec);
                if ((step & TimeOffs.Step.GiveBack) != 0)
                {
                    arcana.cooldownRef.ReduceRemainingTime(-Mathf.Min(sec, taken!.Left[i]));
                    ThrottledLog.Info("time-given-back", $"[Meets] P{wizard.playerID} {arcana.skillID}: the host's scales did not shorten this cooldown", burst: 5);
                }
                if ((step & TimeOffs.Step.Wait) != 0) _timeOffs.Wait(new TimeOffs.Owed { Slot = wizard.playerID, Skill = i, Cast = (ushort)onHost, Sec = sec, Until = Time.time + TimeOffs.WaitSec });
            }
        }

        private static void PayTimeOffs()
        {
            if (_timeOffs.Count == 0) return;
            Player.SkillState? Of(TimeOffs.Owed one) => TargetCaughtSync.WizardAt((byte)one.Slot) is Player wizard ? PlayerStateSync.ArcanaAt(wizard, one.Skill) : null;
            _timeOffs.Tick(Time.time, one => Of(one) is Player.SkillState arcana && arcana.cooldownRef != null && arcana.cooldownRef.RemainingTime > 0f && TimeOffs.IsSame(one.Cast, _restBegunBy[one.Slot, one.Skill], arcana.isChargeSkill),
                one => Of(one)!.cooldownRef.ReduceRemainingTime(one.Sec));
        }

        private static void GiveTimeBack(Player wizard, float sec)
        {
            var before = _rest[wizard.playerID];
            if (before == null) return;
            foreach (var pair in wizard.cooldownManager.cooldowns)
                if (before.TryGetValue(pair.Key, out float rest) && pair.Value.RemainingTime > 0f) pair.Value.ReduceRemainingTime(-Mathf.Min(sec, rest));
        }

        private static void EndScales(Entity target)
        {
            if (target.dotManager == null) return;
            string? id = null;
            foreach (var pair in target.dotManager.dotDict)
                if (pair.Value is BabylonScalesDotEffect) id = pair.Key;
            if (id != null) target.dotManager.RemoveDot(id);
        }
    }
}
