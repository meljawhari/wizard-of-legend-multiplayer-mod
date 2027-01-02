using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Crates, pots, barrels, plants, windows, chests: everything the game calls a Destructible. They
    // stand at the same places on every instance, and the host decides which are broken. It says so
    // once for each (MsgType.PropBroken), and the guest lets the game break its own copy, with the
    // game's effect, sound and remains. Loot is the host's anyway, see FloorLootSync.
    //
    // A guest breaks what its own wizard hits or runs into at once and reports it; the host then
    // breaks its copy too, unless its own copy of the wizard already did or does within CopySec. Hits by anybody else can
    // break nothing on a guest and show nothing by themselves: the host tells of each, with the word that it broke or by StruckSync.
    //
    // A shot that ends at the first thing it touches (Projectile.disableOnHit) can come to a guest's prop after the host's word
    // broke it, and flew on. So the word names the shot that ended on it, and this screen's copy ends at the same place.
    // Those that go through what they touch, like fire arcs, end only at a tree: that has a wall inside.
    // The same with a wizard: a bolt of a thunder archer hit three on the host, and on the guests, who had all three half a unit further
    // on by then, it flew past them to the wall (playthrough-air 2026-12-27_20-28-28, 593.8 s).
    //
    // An explosive barrel moves: every blow pushes it, and it slides on until it explodes. Each screen pushed its own copy, so a second blow,
    // or the explosion, came up to 6 units beside the host's (playthrough-air 2026-12-27_20-28-28, 536.1 s; -loop 20-30-31, 822.8 s).
    // So the host tells where each comes to rest and a guest's copy goes there (RestingPlace), only the host lets one fall into a pit,
    // and one that a guest broke breaks on all screens where it stood on that guest's.
    //
    // Left out: the rock walls of the earth boss, which are part of his attack. Candles, which only go out,
    // and the blows on an elemental chest are StruckSync's.
    [ModFeature]
    internal static class PropSync
    {
        private const float SamePlace = 0.3f;
        private const float FreshSec = 0.5f;  // what waited longer is broken without effect and sound
        private const float RetrySec = 0.25f; // the prop is not there yet, for example a held chest
        private const float GiveUpSec = 8f;   // from when the guest's floor is ready
        private const float ReportRange = 30f; // from the wizard to what its spell broke

        private const float FarthestBarrel = 6f; // so far from the host's own may a guest say that the barrel it broke stood
        private const float SameBreak = 0.3f, SamePush = 1f; // closer than that nobody sees it

        private const float ShotSec = 1f;     // how long the host's word waits for this screen's copy of the shot

        private static readonly AccessTools.FieldRef<Arrow, bool> TouchedSomething = AccessTools.FieldRefAccess<Arrow, bool>("collided");
        private static readonly FieldInfo AllyContact = AccessTools.Field(typeof(Destructible), "allyContact");

        private sealed class News
        {
            public PropBroken Prop;
            public bool Earlier;
            public float Received;       // unscaled time
            public float LookedSince = -1f;
        }

        private sealed class ShotToEnd
        {
            public int Id;
            public Vector2 At;
            public ShotEnd Place = null!;
            public float Until;
            public Projectile? It;
            public int Wizard = -1; // whom it hit, -1: a prop or an enemy
            public int Enemy; // its number, 0: not said
            public int By = -1; // host: the guest who says so of its own shot
            public bool AtWall;
        }

        // both, for the scene that is loaded here
        private static readonly List<Destructible> _placed = new List<Destructible>(); // no home yet
        private static readonly Dictionary<int, Vector2> _homes = new Dictionary<int, Vector2>();
        private static readonly HashSet<int> _known = new HashSet<int>(); // broken, by instance id
        private static readonly List<PropBroken> _broken = new List<PropBroken>(); // the same; many are gone by now
        private static readonly BrokenProps _counts = new BrokenProps(); // also what breaks with the next update
        private static readonly Dictionary<int, float> _hits = new Dictionary<int, float>(); // when this screen last showed one, unscaled time
        private static Destructible? _touched; // somebody is running into it
        private static Vector2 _knock; // where that one stands: there the game shows the spark, up to 2 units beside the middle of the prop
        private static ushort _blow; // how the other side's blow looked that breaks one here just now
        private static Vector2 _push; // and how it pushes that one
        private static readonly Dictionary<ExplosiveBarrel, RestingPlace> _barrels = new Dictionary<ExplosiveBarrel, RestingPlace>();
        private sealed class Sliding
        {
            public ExplosiveBarrel Barrel = null!;
            public float Since;
            public readonly BarrelSlide Way = new BarrelSlide();
        }
        private static readonly List<Sliding> _sliding = new List<Sliding>(); // broken, and not exploded yet
        private static bool _scanned;

        // host
        private static readonly List<PropBroken> _toSend = new List<PropBroken>();
        private static readonly EndsOnProps _endedOn = new EndsOnProps();
        private static readonly List<Reported>[] _reports = NewReports(); // by slot, until the next search
        private const int MostReports = 100; // of one guest between two searches; no spell breaks that many
        private struct Reported
        {
            public PropBroken What;
            public float Due; // unscaled time
        }

        // A guest's word can be here before the host's copy of its shot is at the prop. Broken at once, the copy met nothing and flew on, without the burst that a fire arc
        // makes at each thing it strikes (relics-5 2026-12-28_23-19-48, 18.5 s). The copy breaks it itself within this time, or it did not hit.
        private const float CopySec = 0.15f;
        private const float SearchSec = 0.1f; // looking for the props is slow, and a guest can report what is not there

        // guest
        private static readonly List<PropBroken> _toReport = new List<PropBroken>(); // sent with this frame: the shot is noted only after its blow
        private static readonly List<int> _toReportOf = new List<int>(); // the same, by instance id
        private static readonly List<OwnEnd> _ownEnds = new List<OwnEnd>();
        private const float OwnEndSec = 1f;

        private struct OwnEnd
        {
            public int Prop; // instance id
            public EndsOnProps.End Shot;
        }
        private static readonly List<News> _news = new List<News>(); // only the host's NewFloor empties it
        private static readonly List<News> _slides = new List<News>(); // the host's words of those that slide
        private static readonly List<ShotToEnd> _shotsToEnd = new List<ShotToEnd>(); // the host's too: what guests say of their own
        private static Projectile? _endedHere; // the last one that the host's word ended
        private static readonly HashSet<int> _reported = new HashSet<int>(); // to the host, or by it
        private static float _nextLook; // also the host's next search
        private static bool _quiet;
        private static BoolVarStatMod _survive = null!;
        private static readonly HashSet<Health> _spared = new HashSet<Health>(); // those that have it just now

#if DEBUG
        internal static int StatShown, StatOwn, StatMissing, StatShotsEnded, StatCarried, StatSlid;

        /// <summary>Host: a guest's word that waits for this screen's copy of the blow.</summary>
        internal static bool HasReports => Array.Exists(_reports, r => r.Count > 0);

        // The props that nobody has broken yet. Without chests, which ChestProof looks at itself.
        internal static List<Destructible> Standing()
        {
            var props = new List<Destructible>(All());
            props.RemoveAll(p => p is TreasureChest || !IsSynced(p) || p.destroyed || _known.Contains(p.GetInstanceID()));
            return props;
        }
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;
        private static bool Hosting => NetManager.IsHost && NetManager.HostsSession;

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.PropBroken, (from, data) =>
            {
                if (NetManager.IsHost) HostReported(from, PropBrokenWire.ReadReport(data));
                else GuestReceive(PropBrokenWire.Read(data));
            });
            WorldReplay.Served += (connId, slot) => SendAllTo(slot);
            Pump.Add(657, "broken props", () => Tick());
            Pump.Add(658, "bursts of arcs", BurstsThatAreOwed);
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(PropSync), name);
            yield return () =>
            {
                _survive = new BoolVarStatMod("WolMpHostBreaksProps", true, 0);
                h.Patch(AccessTools.Method(typeof(Destructible), "Start"), postfix: Own(nameof(StartPostfix)));
            };
            yield return () =>
            {
                // The barrel explodes first, and chests never call the base method.
                foreach (var type in new[] { typeof(Destructible), typeof(ExplosiveBarrel), typeof(TreasureChest),
                                             typeof(TreasureChestElemental), typeof(TreasureChestParty) })
                    h.Patch(AccessTools.Method(type, "Break"), prefix: Own(nameof(BreakPrefix)));
            };
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(Fall), "TransitionToFall"), prefix: Own(nameof(MayFall)), postfix: Own(nameof(FallPostfix)));
                h.Patch(AccessTools.Method(typeof(Destructible), "OnTriggerEnter2D"),
                    prefix: Own(nameof(TouchPrefix)), finalizer: Own(nameof(TouchFinalizer)));
                h.Patch(AccessTools.Method(typeof(Health), "TakeDamage"),
                    prefix: Own(nameof(HitPrefix)), finalizer: Own(nameof(HitFinalizer)));
                h.Patch(AccessTools.Method(typeof(Attack), "ExecuteAttack"), postfix: Own(nameof(HasTouched)));
                // The particle effects of the game all go through these two.
                h.Patch(AccessTools.Method(typeof(ParticleEffect), "Emit"), prefix: Own(nameof(UnlessQuiet)));
            };
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(IceLance), "GrabTargetOnContact"), prefix: Own(nameof(LanceWaits)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(IceLance), "Update"), prefix: Own(nameof(SnowBegins)), finalizer: Own(nameof(SnowBegan)));
            yield return () =>
            {
                h.Patch(AccessTools.Method(typeof(ParticleEffect), "Play"), prefix: Own(nameof(UnlessQuiet)));
                h.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: Own(nameof(UnlessQuiet)));
                h.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), prefix: Own(nameof(UnlessQuiet)));
                h.Patch(AccessTools.Method(typeof(CameraController), "ShakeCamera"), prefix: Own(nameof(UnlessQuiet)));
                _scanned = false; // the host may have played on alone before
            };
        }

        private static void OnSceneLoaded(string scene)
        {
            // A scene loaded on top of the current one leaves the floor as it is.
            if (SceneManager.GetActiveScene().name == scene) NewFloor();
        }

        // The rooms are thrown away and built anew: a guest looked for what broke in the first ones (chest-sync 2026-12-30_20-19-09).
        private static void OnLayoutAgain() => NewFloor();

        private static void NewFloor()
        {
            ForgetFloor();
            if (Hosting) NetManager.SendMsg(MsgType.PropBroken, PropBrokenWire.Write(new PropBrokenMessage { NewFloor = true }));
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            _heldLances.ForgetOld(Time.time);
            if (_endedHere == null) _endedHere = null; // Unity's null: one that is gone
        }

        private static void OnSessionEnd()
        {
            ForgetFloor();
            _news.Clear();
            _scanned = false;
            _knock = Vector2.zero;
            _blownOn = null;
            LookAgain();
#if DEBUG
            LancesWaited = EndsTold = 0;
#endif
        }

        private static void ForgetFloor()
        {
            _owedBursts.Clear();
            _placed.Clear();
            _laidAt.Clear();
            _homes.Clear();
            _barrels.Clear();
            _sliding.Clear();
            _slides.Clear();
            _known.Clear();
            _broken.Clear();
            _counts.Clear();
            _hits.Clear();
            _dying.Clear();
            _toSend.Clear();
            _reported.Clear();
            _bodies.Clear();
            _endedOn.Clear();
            _shotsToEnd.Clear();
            _toReport.Clear();
            _toReportOf.Clear();
            _ownEnds.Clear();
            _sisters.Clear();
            _endedHere = null;
            _heldLances.Clear();
            LancesUnsaid.Clear();
            foreach (var reports in _reports) reports.Clear();
        }

        private static List<Reported>[] NewReports()
        {
            var all = new List<Reported>[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new List<Reported>();
            return all;
        }

        private static void Tick()
        {
            if (!Hosting) LancesUnsaid.Tick();
            if (Hosting)
            {
                LookAgain();
                if (LoadingScreen.loading || SpawnSync.HostGenActive) return;
                NoteHomes();
                TellBarrels();
                TellSlides();
                TakeReports();
                EndShots();
                Send(_toSend, false, false, message => NetManager.SendMsg(MsgType.PropBroken, message));
                _toSend.Clear();
            }
            else if (IsGuest)
            {
                LookAgain();
                SendReports();
                if (!FloorLootSync.GuestFloorReady) return;
                NoteHomes();
                GuestTick();
                CarryBarrels();
                CarrySlides();
                EndShots();
            }
        }

        // ---- what a prop is known by ----

        private static bool IsSynced(Destructible prop) => !(prop is KnockbackWall) && !(prop is Candle);

        private static void StartPostfix(Destructible __instance)
        {
            if (!NetManager.SessionActive) return;
            _placed.Add(__instance);
            if (__instance is ExplosiveBarrel) _laidAt[__instance] = __instance.transform.localPosition;
        }

        // Where a barrel was laid, seen from its room. The game's physics runs as soon as it is there, long before the floor is ready, and barrels that touch push each other apart, on each
        // screen by as much as it had time for. Known by the place of that moment, a barrel was 0.36 units off for the guest, which then took nothing the host said about it for its own:
        // not where it lay, nor that it broke (rooms-lightning-1 2026-12-31_14-41-38, floor-3).
        private static readonly Dictionary<Destructible, Vector3> _laidAt = new Dictionary<Destructible, Vector3>();

        private static Vector2 HomeNow(Destructible prop)
        {
            if (!_laidAt.TryGetValue(prop, out var at)) return prop.transform.position;
            var room = prop.transform.parent;
            return room != null ? room.TransformPoint(at) : at;
        }

#if DEBUG
        /// <summary>For crate-shot: a barrel is pushed before its place is noted.</summary>
        internal static Action<Destructible>? BeforeItsHome;
#endif

        // Rooms can still move while the floor is generated, and a barrel can be pushed at any time.
        private static void NoteHomes()
        {
            if (!_scanned)
            {
                _scanned = true;
                foreach (var prop in All())
                {
                    _placed.Add(prop);
                    if (Hosting && prop.destroyed && IsSynced(prop) && !IsOpenByDesign(prop)) Note(prop, EndOf(prop));
                }
            }
            foreach (var prop in _placed)
            {
                if (prop == null) continue;
#if DEBUG
                BeforeItsHome?.Invoke(prop);
#endif
                Vector2 home = HomeNow(prop);
                _homes[prop.GetInstanceID()] = home;
                if (prop is ExplosiveBarrel barrel) _barrels[barrel] = new RestingPlace(home.x, home.y, Time.time);
            }
            _placed.Clear();
        }

        private static bool IsOpenByDesign(Destructible prop) => prop is TreasureChest chest && chest.opened;

        internal static Vector2 HomeOf(Destructible prop) =>
            _homes.TryGetValue(prop.GetInstanceID(), out var home) ? home : (Vector2)prop.transform.position;

        private static PropBroken Describe(Destructible prop, PropEnd end)
        {
            Vector2 home = HomeOf(prop), at = prop.transform.position;
            var blow = prop is ExplosiveBarrel && prop.health != null ? prop.health.lastAttack : null;
            // Of one that broke by the other side's word only that knows the blow: without it the third screen's barrel stayed behind.
            Vector2 push = blow == null ? _push : blow.canHitStun ? blow.knockbackVector : Vector2.zero;
            ushort type = PropBrokenWire.TypeOf(prop.GetType().Name);
            var last = end == PropEnd.Killed && prop.health != null ? prop.health.lastAttack : null;
            var shot = Hosting && end == PropEnd.Killed ? _endedOn.LastOn(prop.GetInstanceID()) : default(EndsOnProps.End);
            ushort look = LookOf(prop);
            byte count = _counts.Add(prop.GetInstanceID(), type, home.x, home.y, look, out byte ofLook);
            return new PropBroken
            {
                Shot = shot.Id, AtWall = shot.Id != 0 && shot.AtWall, ShotX = end == PropEnd.Touched ? _knock.x : shot.X, ShotY = end == PropEnd.Touched ? _knock.y : shot.Y,
                Blow = last == null ? _blow : Hosting && _dying.TryTake(prop.GetInstanceID(), Time.unscaledTime, out ushort first) ? first : last.showDamageEffect ? HitLooks.LookOf(prop.health!, last).Bits : (ushort)0,
                End = end, Type = type, Count = count, Look = look, OfLook = ofLook,
                HomeX = home.x, HomeY = home.y, X = at.x, Y = at.y, PushX = push.x, PushY = push.y
            };
        }

        private static Destructible[] All() => UnityEngine.Object.FindObjectsOfType<Destructible>(); // slow

        // One look a picture for all that a fire sets alight in it.
        private static readonly SharedSearch<Destructible> _standing = new SharedSearch<Destructible>(() => UnityEngine.Object.FindObjectsOfType<Destructible>());

        private static float Away(PropBroken one, Vector2 home) => Vector2.Distance(new Vector2(one.HomeX, one.HomeY), home);

        internal static bool BrokeAt(Vector2 home) => _broken.Exists(one => Away(one, home) < SamePlace);

        /// <summary>The prop that first stood there and stands still, or null. Not another one close by, if the one meant has broken here already: the burn of a broken icicle went to the
        /// one beside it (crate-shot 2026-12-29_19-51-04, 80.4 s, 0.3 units apart).</summary>
        internal static Destructible? StandingAt(Vector2 home)
        {
            Destructible? best = null;
            float nearest = Closest.Reach(SamePlace, _broken.ConvertAll(one => Away(one, home)));
            foreach (var prop in _standing.LookNow())
            {
                if (prop == null) continue;
                float distance = Vector2.Distance(HomeOf(prop), home);
                if (prop.destroyed || distance >= nearest) continue;
                nearest = distance;
                best = prop;
            }
            return best;
        }

        // Which of the props of its kind at one place: two rooms, or a room and a hallway, each put a plant on the same spot, one wide and one tall. The host broke the wide one and the
        // guest the tall one, for only kind and place were told (rooms-earth-2 2026-12-29_22-52-42, 243.2 s). A copy has the prefab's name on every screen; what comes after it
        // ("(Clone)" and the game's mark of what it generated) does not count.
        internal static ushort LookOf(Destructible prop)
        {
            var room = prop.GetComponentInParent<Room>();
            return PropBrokenWire.TypeOf(BareName(prop.name) + "/" + (room == null ? "" : BareName(room.name)));
        }

        private static string BareName(string name)
        {
            int end = name.IndexOf("(Clone)", StringComparison.Ordinal);
            return end < 0 ? name : name.Substring(0, end);
        }

        private static bool Includes(PropBroken news, Destructible[] props) =>
            _counts.Includes(news, Find(news, props) is Destructible next && LookOf(next) == news.Look);

        // The nearest with that look, else the nearest.
        private static Destructible? Find(PropBroken wanted, Destructible[] props)
        {
            Destructible? best = null;
            float nearest = SamePlace;
            bool looksSo = false;
            var home = new Vector2(wanted.HomeX, wanted.HomeY);
            foreach (var prop in props)
            {
                if (prop == null || _known.Contains(prop.GetInstanceID()) || _counts.Has(prop.GetInstanceID()) || !IsSynced(prop)
                    || PropBrokenWire.TypeOf(prop.GetType().Name) != wanted.Type) continue;
                float distance = Vector2.Distance(HomeOf(prop), home);
                if (distance >= SamePlace) continue;
                bool looks = LookOf(prop) == wanted.Look;
                if (looks == looksSo ? distance >= nearest : looksSo) continue;
                nearest = distance;
                looksSo = looks;
                best = prop;
            }
            return best;
        }

        // ---- the game breaks something ----

        private static void BreakPrefix(Destructible __instance) => Ends(__instance, EndOf(__instance));

        // A guest's copy falls by the host's word only. One that slid another way here fell alone, and never exploded.
        private static bool MayFall(Fall __instance) => !IsGuest || !Falls(__instance, out var prop) || !IsSynced(prop);

        private static void FallPostfix(Fall __instance)
        {
            if (!IsGuest && Falls(__instance, out var prop)) Ends(prop, PropEnd.Fell);
        }

        private static bool Falls(Fall fall, out Destructible prop)
        {
            prop = (fall.entityScript as Destructible)!;
            return prop != null && prop.fsm != null && prop.fsm.HasState("Fall");
        }

        private static PropEnd EndOf(Destructible prop) =>
            ReferenceEquals(prop, _touched) ? PropEnd.Touched
            : prop.fsm != null && prop.fsm.currentState != null && prop.fsm.currentStateName == "Dead" ? PropEnd.Killed
            : PropEnd.Broken;

        private static void Ends(Destructible prop, PropEnd end)
        {
            if (!NetManager.SessionActive || !IsSynced(prop) || !Note(prop, end)) return;
#if DEBUG
            // The blow itself is not recorded: a prop that outlasts it is told to nobody.
            if (Hosting && end == PropEnd.Killed && IsHeavy(_broken[_broken.Count - 1])) Diagnostics.SoundRecorder.HeavyBlow(prop.health != null ? HitLooks.PlaceOf(prop.health) : prop.transform.position);
#endif
            if (IsGuest && end == PropEnd.Touched) Report(prop, end);
        }

        private static bool Note(Destructible prop, PropEnd end)
        {
            if (!_known.Add(prop.GetInstanceID())) return false;
            var news = Describe(prop, end);
            _broken.Add(news);
            WaveGaps.HasBroken(prop);
            if (prop is ExplosiveBarrel barrel && end != PropEnd.Fell) _sliding.Add(new Sliding { Barrel = barrel, Since = Time.time });
            if (Hosting) _toSend.Add(news);
            if (Hosting && end != PropEnd.Killed) TellBlowBefore(prop);
            return true;
        }

        // Host: a blow was shown on it in this very picture, and before the game let it die of that, a wizard ran into it. The word says "touched" and no blow:
        // the guests heard nothing of the air of a dash (smooth 2027-01-02_00-28-27, 20.3 s).
        private static void TellBlowBefore(Destructible prop)
        {
            if (!_dying.TryTake(prop.GetInstanceID(), Time.unscaledTime, out ushort bits, out int slot) || prop.health == null) return;
            var look = HitLook.Of(bits);
            if (look.Critical) StruckSync.TellHeavy(prop.health);
            StruckSync.TellBlow(prop.health, look, slot);
        }

        // Guest: it was broken before this screen saw it, and is taken away.
        internal static void IsGone(Destructible prop) => Note(prop, PropEnd.Broken);

        // Breaks it the way it was broken on the other side.
        private static void Break(Destructible prop, PropBroken news)
        {
            _blow = news.Blow;
            _push = new Vector2(news.PushX, news.PushY);
            _knock = new Vector2(news.ShotX, news.ShotY);
            try { Break(prop, news.End); }
            finally
            {
                _blow = 0;
                _push = Vector2.zero;
            }
        }

        private static void Break(Destructible prop, PropEnd end)
        {
            if (prop.health != null) prop.health.lastAttack = null;
            if ((end == PropEnd.Killed || end == PropEnd.Fell) && prop.fsm != null)
            {
                string state = end == PropEnd.Killed ? "Dead" : "Fall";
                if (prop.fsm.HasState(state))
                {
                    Note(prop, end); // falling does not break it
                    if (end == PropEnd.Killed && !_quiet) ShowHit(prop);
                    // A hit that this screen has just shown waits to be carried out ("Hurt"). It would bring the barrel back to life:
                    // the next blast pushed it away once more.
                    prop.fsm.QueueChangeState(string.Empty, false);
                    prop.fsm.ChangeState(state, false);
                    return;
                }
            }
            if (end != PropEnd.Touched) { prop.Break(); return; }

            // As in Destructible.OnTriggerEnter2D.
            Vector3 at = new Vector3(_knock.x, _knock.y, prop.transform.position.z);
            if (!_quiet)
            {
                PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)0, at, at, null, null, 0f);
                SoundManager.PlayAudioWithDistance("ImpactPhysicalLight", (Vector2)at, null, 24f, -1f, SoundManager.StandardPitchRange, false);
            }
            var outer = _touched;
            _touched = prop;
            try { prop.Break(); }
            finally { _touched = outer; }
        }

        // The hit that broke it, unless this screen's copy of the attack has hit it too. As in
        // Health.TakeDamage: a water shot that comes after this meets nothing any more, and its splash was missing.
        private static void ShowHit(Destructible prop)
        {
            if (_hits.TryGetValue(prop.GetInstanceID(), out float shown) && Time.unscaledTime - shown < FreshSec)
            {
                if (prop.health != null && _blow != 0 && HitLook.Of(_blow).Critical) HitLooks.PlayCritical(prop.health); // left out then
                return;
            }
            // None: the blow was one that the game does not show, as when a boss tears down a tree. That had a knock of its own here
            // (fault-jitter-50 2026-12-28_01-59-27, 71.1 s).
            if (_blow == 0 || prop.health == null) return;
            var look = HitLook.Of(_blow);
            HitLooks.Show(prop.health, look, prop.health.flashRedOnHit);
            // Not at a barrel: it stays until it explodes, so the arc that is on its way still touches it and bursts by itself. One more came from another arc that had
            // passed it, 1.5 units beside it (roles 2027-01-01_03-37-02, 35.7 s).
            if (look.Element == (byte)ElementType.Fire && !look.Shielded && !(prop is ExplosiveBarrel)) BurstOfAnArc(prop);
            if (look.Element == (byte)ElementType.Water && !look.Shielded && !(prop is ExplosiveBarrel)) DragonFlights.WaterBroke(HitLooks.PlaceOf(prop.health)); // the body, as for an arc
        }

        // These two burst at each thing that they strike and fly on. The word broke it a moment before this screen's was there, which then met nothing, and the burst was missing
        // (relics-5 2026-12-28_23-19-48, 18.5 s; playthrough-rush 2026-12-28_23-57-28, 311.5 s).
        // One look a picture for all that broke: a look for each took 14 ms on a full computer, and nine icicles after a stutter 125 ms (no-aim 2026-12-30_14-22-01, 18.8 s).
        private static readonly SharedSearch<FireArc> _arcs = new SharedSearch<FireArc>(() => UnityEngine.Object.FindObjectsOfType<FireArc>());
        private static readonly SharedSearch<FlameReturner> _returners = new SharedSearch<FlameReturner>(() => UnityEngine.Object.FindObjectsOfType<FlameReturner>());
        private static readonly MethodInfo ArcBursts = AccessTools.DeclaredMethod(typeof(FireArc), "OnTargetHit");
        private static readonly MethodInfo ReturnerBursts = AccessTools.DeclaredMethod(typeof(FlameReturner), "OnTargetHit");

        private static void LookAgain()
        {
            _arcs.Changed();
            _returners.Changed();
            _standing.Changed();
        }

        // As wide as an arc and a crate. From the body, not from the foot: an icicle's body is 0.75 units above it, and a fire orb that broke one at the far side of it was 2.03 units from the foot
        // and 1.43 from the body. That icicle fell on a guest without the fire (ward-blows 2026-12-31_05-35-16, 30.0 s).
        private const float ArcReach = 2f;

        private static readonly OwedBursts _owedBursts = new OwedBursts();

        private static void BurstOfAnArc(Destructible prop)
        {
            Vector2 at = HitLooks.PlaceOf(prop.health);
            if (BurstOfTheArcAt(at, ArcReach)) return;
            _owedBursts.Owe(at.x, at.y, NearestArc(at, OwedBursts.ComesFrom, out _, out _), Time.time);
        }

        // Behind the news of this picture.
        private static void BurstsThatAreOwed()
        {
            if (_owedBursts.Any)
                _owedBursts.Look(Time.time, (x, y) => NearestArc(new Vector2(x, y), OwedBursts.ComesFrom, out _, out _), (x, y) => BurstOfTheArcAt(new Vector2(x, y), OwedBursts.Passes));
        }

        private static bool BurstOfTheArcAt(Vector2 at, float reach)
        {
            NearestArc(at, reach, out var arc, out var burst);
            if (arc != null) burst!.Invoke(arc, new object?[] { null }); // it does not look at what it struck
            return arc != null;
        }

        // How far off it is; none: further than the reach.
        private static float NearestArc(Vector2 at, float reach, out Projectile? arc, out MethodInfo? itsBurst)
        {
            Projectile? nearest = null;
            MethodInfo? burst = null;
            float least = reach;
            void Look(Projectile[] shots, MethodInfo bursts)
            {
                foreach (var shot in shots)
                {
                    if (shot == null) continue; // the burst of the one before was its end
                    float away = Vector2.Distance(shot.transform.position, at);
                    if (away > least || shot.forcedReturn || !shot.enabled) continue;
                    least = away;
                    nearest = shot;
                    burst = bursts;
                }
            }
            Look(_arcs.LookNow(), ArcBursts);
            Look(_returners.LookNow(), ReturnerBursts);
            arc = nearest;
            itsBurst = burst;
            return nearest == null ? float.MaxValue : least;
        }

        // The second sound of a critical blow. Each screen rolled that for itself, so a crate broke with it here and without it on the host. Now
        // it comes with the host's word of the blow that broke the prop, also for the one that the own wizard broke at once.
        // Of one that the prop outlasts, as an elemental chest does, StruckSync tells.
        internal static bool HostTellsHowHeavy(Health target) => IsGuest && target.entityScript is Destructible prop && IsSynced(prop);

        // Host: every blow on these is told. Not on the rock walls of the earth boss, which are no part of the room.
        private static bool IsTold(Destructible prop) => !(prop is KnockbackWall);

        private static Health? _blownOn; // host: the prop whose blow has just been shown
        private static HitLook _blowLook;
        private static readonly DyingBlows _dying = new DyingBlows();

        internal static void BlowShown(Health target, AttackInfo blow)
        {
            if (!Hosting || !(target.entityScript is Destructible prop) || !IsTold(prop)) return;
            _blownOn = target;
            _blowLook = HitLooks.LookOf(target, blow);
        }

        private static Health? _heavy; // host: the prop whose critical blow has just been heard

        internal static void HeavyHeard(Health target)
        {
            if (Hosting && target.entityScript is Destructible prop && IsSynced(prop)) _heavy = target;
        }

        private static bool IsHeavy(PropBroken news) => news.End == PropEnd.Killed && news.Blow != 0 && HitLook.Of(news.Blow).Critical;

        // ---- who may break it ----

        private static bool IsOwn(Player? wizard) => wizard != null && wizard.playerID == NetManager.OwnSlot;

        private static bool TouchPrefix(Destructible __instance, Collider2D __0, out Destructible? __state)
        {
            __state = _touched;
            if (IsGuest && IsSynced(__instance) && !IsOwn(PickupSyncPatch.CollectorFromCollider(__0))) return false;
            _touched = __instance;
            // Not once the session is over, which has emptied it: the host walks on through its hub (host-leaves 2026-12-29_07-46-20).
            if (IsGuest || Hosting) _knock = __0.transform.position;
            return true;
        }

        private static void TouchFinalizer(Destructible? __state) => _touched = __state;

        private static bool HitCounts(Destructible prop) => IsSynced(prop) && !(prop is TreasureChestElemental);

        private struct Spared
        {
            public bool Is, Raised, Muted;
            public float Most;
            public Player? By;
        }

        // By the game's own way it would stay as it is: BaseValue changes nothing by itself, and neither goes below minMaxVal, which is 1.
        internal static void SetMost(NumVarStat health, float most)
        {
            float least = health.minMaxVal;
            health.minMaxVal = 0f;
            health.ModifiedValue = most;
            health.minMaxVal = least;
            health.CurrentValue = Mathf.Min(health.CurrentValue, most);
        }

        // Guest: somebody else's hit leaves the prop standing, and is neither heard nor seen until the host says so (ShowHit, StruckSync.ShowBlow). The air of the host's
        // dash brushed an icicle on the guest's screen only: a knock and a spark, and nothing came of it (relics-9 2026-12-29_19-56-40, 51.0 s). Of two arcana that
        // came to one in the same moment each screen heard another (step-ways 03-31-33, 225.4 s). The game then sets its health to 1,
        // but never above the most it can have, and that is 0 for the shields on walls (ShieldAndSwords, AirShield): they broke all the
        // same. So for the length of the blow such a one can have 1.
        private static void HitPrefix(Health __instance, AttackInfo givenAttackInfo, Entity attackEntity,
                                      Destructible ___destructibleEntity, out Spared __state)
        {
            // Before the blow: TakeDamage writes to that argument.
            __state = new Spared { By = (attackEntity != null ? attackEntity : givenAttackInfo?.entity) as Player };
            if (!IsGuest || (object)___destructibleEntity == null || givenAttackInfo == null || !IsTold(___destructibleEntity)) return;
            bool shows = givenAttackInfo.showDamageEffect;
            if (IsOwn(__state.By))
            {
                if (shows) StruckSync.OwnBlow(HitLooks.PlaceOf(__instance));
                return;
            }
            __state.Muted = shows;
            givenAttackInfo.showDamageEffect = false; // the attack's own again after the blow
            if (!HitCounts(___destructibleEntity)) return;
            // The own wizard has broken it already, which shows with the next update. Spared now, it stood here for good and nowhere else: a barrel did,
            // that two wizards' fire met in one frame (playthrough-air 2026-12-28_08-49-00, 233.4 s).
            if (_reported.Contains(___destructibleEntity.GetInstanceID())) return;
            if (!_spared.Add(__instance)) return; // a blow within a blow: the outer one takes the protection away again
            __instance.deathProof.AddMod(_survive);
            __state.Is = true;
            if (__instance.healthStat.ModifiedValue >= 1f) return;
            __state.Raised = true;
            __state.Most = __instance.healthStat.ModifiedValue;
            SetMost(__instance.healthStat, 1f);
        }

        private static void HitFinalizer(Health __instance, AttackInfo givenAttackInfo, Destructible? ___destructibleEntity, bool __result, Spared __state)
        {
            if (__state.Muted) givenAttackInfo!.showDamageEffect = true;
            else if (NetManager.SessionActive && (object?)___destructibleEntity != null && givenAttackInfo != null && givenAttackInfo.showDamageEffect) // one that shows nothing was not shown
                _hits[___destructibleEntity.GetInstanceID()] = Time.unscaledTime;
            bool shown = (object?)_blownOn != null && ReferenceEquals(_blownOn, __instance);
            int slot = __state.By != null ? __state.By.playerID : -1;
            // If it breaks, that word says it, unless it speaks of another blow of this frame, or was said before: a wizard that runs into it breaks it at once,
            // and the blow that comes in the same step of the physics is shown all the same.
            bool bySelf = !__result || shown && (object?)___destructibleEntity != null &&
                (_known.Contains(___destructibleEntity.GetInstanceID()) || _dying.IsFurther(___destructibleEntity.GetInstanceID(), _blowLook.Bits, Time.unscaledTime, slot));
            if ((object?)_heavy != null && ReferenceEquals(_heavy, __instance))
            {
                _heavy = null;
                if (bySelf) StruckSync.TellHeavy(__instance);
            }
            if (shown)
            {
                _blownOn = null;
                if (bySelf) StruckSync.TellBlow(__instance, _blowLook, slot);
            }
            if (__state.Is)
            {
                _spared.Remove(__instance);
                __instance.deathProof.RemoveMod(_survive.ID);
                if (__state.Raised) SetMost(__instance.healthStat, __state.Most);
                if (__result) Mend(__instance, ___destructibleEntity!);
            }
            // True: it breaks with the next update.
            else if (__result && IsGuest && (object?)___destructibleEntity != null && HitCounts(___destructibleEntity))
                Report(___destructibleEntity, PropEnd.Killed);
        }

        // For what HitPrefix does not know of. None is known: all that runs had named here were shields on walls.
        private static void Mend(Health health, Destructible prop)
        {
            health.CurrentHealthValue = 1;
            if (prop.fsm != null) prop.fsm.QueueChangeState(string.Empty, false);
            ThrottledLog.Warn("prop-mended", $"[Props] {prop.name} at {HomeOf(prop)} would have broken here by a blow that is not the own wizard's (most health {health.healthStat.ModifiedValue}).");
        }

        // Host: after a touch. The game has just marked the shot if that ends it, and breaks the prop with the next update.
        private static void HasTouched(Attack __instance, Health? ___targetHealth)
        {
            if (IsGuest)
            {
                NoteOwnShot(__instance, ___targetHealth);
                NoteSister(__instance, ___targetHealth);
            }
            if (!Hosting || ___targetHealth == null) return;
            if (___targetHealth.entityScript is Player wizard)
            {
                var its = __instance.GetComponentInParent<Projectile>();
                // The signature's Wind Falcon calls five others where it touches somebody, and ends. The word of ArcanaMeets does both on a guest, in the frame after it has found the falcon. The word of its end
                // was done in the same frame, and the falcon was gone before it had called them: five that nobody saw struck the guest's wizard 15 times (spells-versus-air-host 2027-01-01_13-28-30, 183.1 s).
                if (!(its is WindFalcon) && (!(its is ShockSpear bolt) || BoltLines.HasStruck(bolt, wizard.playerID))) TellEnd(its, (byte)wizard.playerID);
                ShotPlaceSync.NoteTouched(its, wizard.playerID);
            }
            else if (NamedOf(___targetHealth.entityScript) is EnemyNetId named) TellEndAtEnemy(__instance.GetComponentInParent<Projectile>(), named.Id);
            if (!(___targetHealth.entityScript is Destructible prop) || !IsSynced(prop)) return;
            var shot = __instance.GetComponentInParent<Projectile>();
            if (shot != null && (shot.flagForReset && !FliesOn(shot) || Catches(shot))) NoteShot(prop, shot);
        }

        // Guest: which shot of its own wizard ended on a prop goes with the report of that prop. The report is as fast as the press was, so the host's
        // copy of the shot often found the prop gone and flew on, to whatever stood behind it; the signature's ball lightning made its eight strikes on
        // its owner's screen only (refused-sweep-lightning 2026-12-29_00-57-40, 48.9 s).
        private static void NoteOwnShot(Attack attack, Health? touched)
        {
            if (touched == null || !(touched.entityScript is Destructible prop) || !IsSynced(prop)) return;
            var shot = attack.GetComponentInParent<Projectile>();
            if (shot != null && IsOwn(shot.parentEntity as Player) && (shot.flagForReset && !FliesOn(shot) || Catches(shot))) NoteShot(prop, shot);
        }

        // -- Two alike of one cast that come to an enemy together, see SisterShots. Of a Frost Wing Dash another shard broke at the knight on the guest than on the host, and the
        // ends of the others lay 7.1 and 9.5 units apart (spells-water 2026-12-29_02-57-16, 173.2 s, and 03-05-22, 172.0 s).
        // Two came to a wizard together just so (spells-versus-water-guest 2026-12-29_19-01-23, 37.9 s, 5.2 units). Only the own wizard's: a friend's wait for the word (FriendShots).
        private static readonly SisterShots _sisters = new SisterShots();

        private static void NoteSister(Attack attack, Health? touched)
        {
            if (touched == null) return;
            var wizard = touched.entityScript as Player;
            if (wizard == null && NamedOf(touched.entityScript) == null) return;
            var shot = attack.GetComponentInParent<Projectile>();
            if (shot == null || !shot.flagForReset || !IsOwn(shot.parentEntity as Player) || !TellsEndOf(shot) || StaysThere(shot)) return;
            Vector2 at = shot.transform.position, way = shot.moveVector.normalized;
            _sisters.Ended(new SisterShots.Met
            {
                Id = AttackDice.SeedOf(shot), Kind = shot.GetType().Name, Wizard = wizard != null ? wizard.playerID : -1, X = at.x, Y = at.y, WayX = way.x, WayY = way.y, Speed = shot.moveSpeed,
                Turned = shot.transform.eulerAngles.z, At = Time.time
            });
        }

        // The host's one ended at an enemy or a wizard, and this copy of it is past that place. True: it is seen to, or will be with the next frames.
        private static bool TakesASistersPlace(Projectile shot, ShotToEnd end, out bool isDone)
        {
            isDone = false;
            Vector2 at = shot.transform.position, way = shot.moveVector.normalized;
            if (end.By >= 0 || end.AtWall || !IsOwn(shot.parentEntity as Player) || !end.Place.IsBehind(at.x, at.y, way.x, way.y)) return false;
            if (!(_sisters.InsteadOf(end.Id, shot.GetType().Name, end.Wizard, end.At.x, end.At.y, at.x, at.y, shot.moveSpeed, Time.time, out bool isTime) is { } its)) return false;
            if (!isTime) return true;
            isDone = true;
            _sisters.Taken(its.Id);
            Vector2 from = new Vector2(its.X, its.Y), on = new Vector2(its.WayX, its.WayY);
            Vector2 to = Globals.GetLinecastVector(from, from + on * its.Speed * (Time.time - its.At), ChaosCollisions.layerAllWallAndObst);
            if (shot.rigidbody2D != null)
            {
                shot.rigidbody2D.position = to;
                shot.rigidbody2D.velocity = on * its.Speed;
            }
            shot.transform.position = new Vector3(to.x, to.y, shot.transform.position.z);
            shot.transform.rotation = Quaternion.Euler(0f, 0f, its.Turned);
            shot.moveVector = on;
            shot.moveSpeed = its.Speed;
            AttackDice.Renumber(shot, its.Id); // the host's words about that one are about this one now
            ThrottledLog.Info("sister-shot", $"[Props] {shot.name}: the host's other one hit {(end.Wizard < 0 ? "the enemy" : "the wizard")}, the two change places at ({to.x:F1}, {to.y:F1})", burst: 5);
            return true;
        }

        // The air boss's ball of wind is marked too when it touches somebody, but goes on until its arrow comes or its time is up (WindArrowBall.ResetProjectile).
        // Told as over, the guests' balls stood still where the host's had touched a wizard, and burst into their arrows there, up to 5.5 units from the
        // host's (playthrough-earth 2026-12-28_09-12-12, 946.4 s).
        private static bool FliesOn(Projectile shot) => shot is WindArrowBall;

        // The game ends these later than it marks them: strikes of a Lightning X-Strike fly to their next corner and burst there, an Aero Ripple glides on as it fades. Stopped at the
        // host's word, a guest's strike stood still and burst 2.5 units aside (soak-coop-3p 2026-12-30_08-35-52, 802.8 s).
        private static bool GoesOnAsItEnds(Projectile shot) => shot is LightningXStrike || shot is AeroRipple;

        // A ball lightning does not end on what it touches: it stays there, and the signature's calls its eight strikes there.
        private static bool Catches(Projectile shot) => shot is BallLightning ball && BallCaught(ball) && !BallSmall(ball);

        private static readonly AccessTools.FieldRef<BallLightning, bool> BallCaught = AccessTools.FieldRefAccess<BallLightning, bool>("targetHit");
        private static readonly AccessTools.FieldRef<BallLightning, bool> BallSmall = AccessTools.FieldRefAccess<BallLightning, bool>("isSecondary");
        private static readonly AccessTools.FieldRef<BallLightning, bool> BallSignature = AccessTools.FieldRefAccess<BallLightning, bool>("isUltimate");
        private static readonly MethodInfo BallStrikes = AccessTools.DeclaredMethod(typeof(BallLightning), "CreateSecondaryBallLightnings");

        // The other screen's ball caught a prop that its word has broken here before this ball came to it. It does here what
        // BallLightning.OnTargetHit does. Without this the other guest saw none of the signature's strikes (refused-sweep-lightning 2026-12-28_08-19-37, 48.2 s).
        // The prop is gone there too, and the ball stays all the same until its strikes are over: ended at once, a guest's was gone after 0.08 s and the host's hung there for 0.94
        // (at-rest-1 2026-12-31_01-36-10, 48.6 s, and two more). With nobody to strike, BallLightning.Update only counts, and its touch is off: it hurts nobody.
        private static void CatchAt(BallLightning ball, Vector2 at)
        {
            ball.transform.position = new Vector3(at.x, at.y, ball.transform.position.z);
            BallCaught(ball) = true;
            if (BallSignature(ball)) BallStrikes.Invoke(ball, new object?[] { null }); // null: where the ball is
            Velocity(ball) = false;
            var body = ball.GetComponent<Rigidbody2D>();
            body.velocity = Vector2.zero;
            body.position = at;
            int left = --BallCharge(ball);
            BallClock(ball) = ChaosStopwatch.Begin(BallDelay(ball), true, BallDelay(ball), left, 0);
            BallTouches.Invoke(ball, new object[] { false });
        }

        private static readonly AccessTools.FieldRef<Projectile, bool> Velocity = AccessTools.FieldRefAccess<Projectile, bool>("updateVelocity");
        private static readonly AccessTools.FieldRef<BallLightning, int> BallCharge = AccessTools.FieldRefAccess<BallLightning, int>("currentCharge");
        private static readonly AccessTools.FieldRef<BallLightning, int> BallClock = AccessTools.FieldRefAccess<BallLightning, int>("hitStopwatchID");
        private static readonly AccessTools.FieldRef<BallLightning, float> BallDelay = AccessTools.FieldRefAccess<BallLightning, float>("hitDelay");
        private static readonly MethodInfo BallTouches = AccessTools.DeclaredMethod(typeof(BallLightning), "EnableColliders");

        // A wizard's fireball that touched an enemy on the host only flew on to the wall on the guests. Read in the game's code, not seen in a run: the same as
        // with a wizard. What does more at an enemy than end has a word of its own.
        // An enemy or a helper of a wizard (minion, turret, seeker), by the name that all screens know it by. In versus the shots of the others end at helpers, in co-op those of enemies.
        // A rock ended at a minion on the three guests' screens and flew on for 4.5 units on the host's (soak-versus-4p 2026-12-29_22-02-09, 229.1 s): nobody told of ends at these.
        private static EnemyNetId? NamedOf(Entity? touched)
        {
            if (!(touched is Enemy) && (touched == null || !WizardHelpers.IsOne(touched))) return null;
            var id = touched!.GetComponent<EnemyNetId>();
            return id != null ? id : null; // Unity's null
        }

        private static void TellEndAtEnemy(Projectile? shot, int enemy)
        {
            if (shot != null && !_ownWord.Contains(shot.GetType()) && !ReboundSync.Tells(shot) && !ArcanaMeets.Tells(shot)) TellEnd(shot, Rebound.Enemy, (ushort)enemy);
        }

        private static readonly HashSet<Type> _ownWord = new HashSet<Type>
        {
            typeof(AquaPrisonProjectile), typeof(BallLightning), typeof(ChaosEraser), typeof(ChaosSwordProjectile), typeof(EarthDrillProjectile)
        };

        // An ice lance carries along whom it meets and breaks at one that it cannot carry. That is over within the touch, and the mark with it, so it was not told:
        // at a boss the guests' lance flew on to the wall. Read in the game's code, not seen in a run.
        internal static bool HasBroken(IceLance lance) => LanceBroke(lance);
        private static bool BreaksThere(Projectile shot) => shot is IceLance lance && LanceBroke(lance);

        private static readonly AccessTools.FieldRef<IceLance, bool> LanceBroke = AccessTools.FieldRefAccess<IceLance, bool>("hitWall");

        // Guest: a lance that is not the own wizard's breaks at one that it cannot carry by the host's word alone, which is here as early as the copy is so
        // far. At its own touch it was gone where the host's still flew on, up to 16 units. The own one breaks at once: at 40 units a second it would
        // fly 4 units through every boss before the word is here.
        private static bool LanceWaits(IceLance __instance, Entity __0)
        {
            if (!IsGuest || __0 == null || __0.health == null || !(__0.health.ignoreGrab || __0.health.IgnoreKnockback)) return true;
            if (!(__0 is Player) && __0.GetComponent<EnemyNetId>() == null) return true; // nobody tells of that one
            if (__instance.parentEntity is Player wizard && wizard.playerID == NetManager.OwnSlot || AttackDice.SeedOf(__instance) == 0) return true;
#if DEBUG
            LancesWaited++;
#endif
            if (LancesUnsaid.BreaksNow(__instance, __0)) return true;
            _heldLances.Met(__instance, Time.unscaledTime);
            return false;
        }

        private static readonly HeldLances _heldLances = new HeldLances();

        // In Update "thrown" only asks whether it may have its snow, and the first icicles with it.
        private static void SnowBegins(IceLance __instance, ref bool ___thrown, out bool __state)
        {
            __state = ___thrown && _heldLances.Waits(__instance, Time.unscaledTime);
            if (__state) ___thrown = false;
        }

        private static void SnowBegan(ref bool ___thrown, bool __state)
        {
            if (__state) ___thrown = true;
        }

#if DEBUG
        internal static int LancesWaited;
        internal static int EndsTold; // for caught: the host's words that a shot ended at somebody
#endif

        /// <summary>Whether the host tells where this shot ends at somebody.</summary>
        internal static bool TellsEndOf(Projectile shot) => AttackDice.SeedOf(shot) != 0 && !FliesOn(shot) && !PoolUses.ToldElsewhere(shot) && !(shot is WindShuriken)
            && !_ownWord.Contains(shot.GetType()) && !ReboundSync.Tells(shot) && !ArcanaMeets.Tells(shot);

        /// <summary>Guest: the host has said that this shot ended, and where.</summary>
        internal static bool IsToEnd(Projectile shot, out Vector2 at)
        {
            int id = AttackDice.SeedOf(shot);
            int nth = _shotsToEnd.FindIndex(end => end.Id == id);
            at = nth < 0 ? Vector2.zero : _shotsToEnd[nth].At;
            return nth >= 0;
        }

        // The game marks these as used up too, but they stay at whom they touched and go on there: they have not ended, and their own word says whom they
        // touched. Told as ended, a guest's eraser was gone before that word was shown (caught 2026-12-28_22-16-05, guest-ends-*-wizard-host). At an enemy _ownWord
        // leaves them out. Of the game's 72 kinds of shot that do something of their own at the end, no other goes on after its touch and is not told elsewhere.
        private static bool StaysThere(Projectile shot) =>
            Catches(shot) || TargetCaughtSync.HasCaught(shot) || DrillSync.Bores(shot) || SwordTouchSync.IsStuck(shot);

        private static void TellEnd(Projectile? shot, byte whom, ushort enemy = 0)
        {
            if (shot == null || !shot.flagForReset && !BreaksThere(shot) || FliesOn(shot) || PoolUses.ToldElsewhere(shot) || shot is WindShuriken) return; // a shuriken: WindShurikens
#if DEBUG
            // "Meets nobody" in arcana-meets means its cast is not told of it; the arrow itself still ends there. In the game the two go together.
            if (ArcanaMeets.Blind >= 0 && shot is CupidArrow) return;
#endif
            if (StaysThere(shot)) return;
            int id = AttackDice.SeedOf(shot);
            if (id == 0) return;
#if DEBUG
            EndsTold++;
#endif
            Vector2 at = shot.transform.position;
            NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = id, Target = whom, EnemyId = enemy, X = at.x, Y = at.y }));
        }

        /// <summary>Guest: the host's shot hit that wizard or an enemy there and ended.</summary>
        internal static void EndsAt(Rebound word)
        {
            if (!IsGuest) return;
            if (word.Target != Rebound.Enemy) BoltLines.Told(word.Flight, word.Target);
            _sisters.Told(word.Flight, Time.time);
            _shotsToEnd.Add(new ShotToEnd
            {
                Id = word.Flight, At = new Vector2(word.X, word.Y), Place = new ShotEnd(word.X, word.Y), Until = Time.time + ShotSec, Wizard = word.Target == Rebound.Enemy ? -1 : word.Target, Enemy = word.EnemyId, AtWall = word.Way == Rebound.Wall
            });
        }

        // At the wall inside a tree.
        internal static void EndedAt(Collider2D wall, Projectile shot)
        {
#if DEBUG
            // An earth shot ended at a wall in the middle of the arena, where none stands, on one screen only (soak-versus-4p 2026-12-29_22-02-09, 546.2 s). Each wall is named once in a while.
            ThrottledLog.Info("wall-" + wall.name, $"[Shots] {shot.name} ended at the wall {wall.name} of {wall.transform.root.name}, at ({shot.transform.position.x:F1}, {shot.transform.position.y:F1})", burst: 1);
#endif
            var prop = Hosting || IsGuest && IsOwn(shot.parentEntity as Player) ? wall.GetComponentInParent<Destructible>() : null;
            if (prop != null && IsSynced(prop)) NoteShot(prop, shot, true);
        }

#if DEBUG
        private static readonly HashSet<string> _unnumbered = new HashSet<string>(); // each named once in a run
#endif
        private static void NoteShot(Destructible prop, Projectile shot, bool atWall = false)
        {
            if (PoolUses.ToldElsewhere(shot)) return;
            int id = AttackDice.SeedOf(shot);
#if DEBUG
            if (id == 0 && !shot.destroyOnDisable && _unnumbered.Add(shot.name))
                Plugin.Log.LogInfo($"[Props] a shot of a pool without a number ended at a prop: {shot.name}");
#endif
            // A ball that stays on the prop goes on to where its blows land (BallLightning.LateUpdate), and calls its strikes from there.
            Vector2 at = Catches(shot) && prop.hurtBoxTransform != null ? (Vector2)prop.hurtBoxTransform.position : (Vector2)shot.transform.position;
            if (id == 0) return;
            var end = new EndsOnProps.End { Id = id, X = at.x, Y = at.y, At = Time.time, AtWall = atWall };
            if (!Hosting)
            {
                _ownEnds.Add(new OwnEnd { Prop = prop.GetInstanceID(), Shot = end });
                return;
            }
            var alone = _endedOn.Note(prop.GetInstanceID(), end, _known.Contains(prop.GetInstanceID()));
            if (alone.Id != 0) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = alone.Id, Target = Rebound.Enemy, X = alone.X, Y = alone.Y, Way = alone.AtWall ? Rebound.Wall : (byte)0 }));
        }

        private static bool UnlessQuiet() => !_quiet;

        /// <summary>The same for a method of the game that only a patch can surround.</summary>
        internal static bool IsQuiet { get => _quiet; set => _quiet = value; }

        // Without the game's particle effects, sounds and shaking.
        internal static void Quietly(Action act)
        {
            _quiet = true;
            try { act(); }
            finally { _quiet = false; }
        }

        // ---- host ----

        private static void Send(List<PropBroken> props, bool newFloor, bool earlier, Action<byte[]> send)
        {
            for (int first = 0; first < props.Count || newFloor; first += PropBrokenWire.MaxProps)
            {
                var message = new PropBrokenMessage { NewFloor = newFloor, Earlier = earlier };
                message.Props.AddRange(props.GetRange(first, Math.Min(PropBrokenWire.MaxProps, props.Count - first)));
                send(PropBrokenWire.Write(message));
                newFloor = false;
            }
        }

        private static void SendAllTo(int slot)
        {
            Send(_broken, true, true, message => NetManager.SendToSlot(slot, MsgType.PropBroken, message));
            var moved = new List<PropBroken>();
            foreach (var pair in _barrels)
                if (Stands(pair.Key) && Vector2.Distance(HomeOf(pair.Key), new Vector2(pair.Value.X, pair.Value.Y)) > RestingPlace.SamePlace)
                    moved.Add(MovedTo(pair.Key, pair.Value));
            Send(moved, false, true, message => NetManager.SendToSlot(slot, MsgType.PropBroken, message));
            Plugin.Log.LogInfo($"[Props] {_broken.Count} broken props sent to slot {slot}.");
        }

        private static void HostReported(int slot, PropBroken report)
        {
            if (LoadingScreen.loading || slot < 0 || slot >= _reports.Length || _reports[slot].Count >= MostReports) return;
            _reports[slot].Add(new Reported { What = report, Due = Time.unscaledTime + (WaitsForTheCopy(report) ? CopySec : 0f) });
            // At once: the search for the prop comes up to SearchSec later, and the shot is right there. What this screen has broken before stays the host's word.
            if (report.Shot == 0 || _shotsToEnd.Count >= MostReports || _counts.Includes(report, true)) return;
            var at = new Vector2(report.ShotX, report.ShotY);
            var wizard = TargetCaughtSync.WizardAt(slot);
            if (wizard == null || Vector2.Distance(at, wizard.transform.position) > ReportRange) return;
            _shotsToEnd.Add(new ShotToEnd { Id = report.Shot, At = at, Place = new ShotEnd(at.x, at.y), Until = Time.time + ShotSec, By = slot, AtWall = report.AtWall });
        }

        // Not for a barrel, which slides and explodes by the guest's word, nor for what a wizard ran into: the host's copy may stand elsewhere for good.
        private static bool WaitsForTheCopy(PropBroken report) => report.End == PropEnd.Killed && report.Type != PropBrokenWire.TypeOf(nameof(ExplosiveBarrel));

        private static void TakeReports()
        {
            if (Time.unscaledTime < _nextLook || !Array.Exists(_reports, r => r.Exists(one => Time.unscaledTime >= one.Due))) return;
            _nextLook = Time.unscaledTime + SearchSec;
            var props = All();
            for (int slot = 0; slot < _reports.Length; slot++)
            {
                foreach (var report in _reports[slot])
                    if (Time.unscaledTime >= report.Due) BreakReported(slot, report.What, props);
                _reports[slot].RemoveAll(report => Time.unscaledTime >= report.Due);
            }
        }

        private static void BreakReported(int slot, PropBroken report, Destructible[] props)
        {
            var wizards = GameController.playerScripts;
            if (wizards == null || slot >= wizards.Length || wizards[slot] == null) return;
            if (Includes(report, props)) return; // the usual case
            var prop = Find(report, props);
            if (prop == null || Vector2.Distance(prop.transform.position, wizards[slot].transform.position) > ReportRange)
            {
                ThrottledLog.Warn("prop-report", $"[Props] Slot {slot} broke something at ({report.HomeX:F1}, {report.HomeY:F1}) that " +
                                                 (prop == null ? "does not stand here." : "is too far from its wizard."));
                return;
            }
            ThrottledLog.Info("prop-reported", $"[Props] {prop.GetType().Name} at ({report.HomeX:F1}, {report.HomeY:F1}) broken for slot {slot} ({report.End}).");
            // A wizard did it, so it may drop loot. Not a barrel that a blow set off: the game forgets that blow before it looks who did it, and drops something only
            // if a wizard has bumped into it (ExplosiveBarrel.Break). That this screen's own copy was bumped into, it knows by itself.
            if (!(prop is ExplosiveBarrel) || report.End == PropEnd.Touched) AllyContact.SetValue(prop, true);
            var there = new Vector2(report.X, report.Y);
            if (prop is ExplosiveBarrel && Vector2.Distance(prop.transform.position, there) <= FarthestBarrel) PutAt(prop, there);
            Break(prop, report);
            Push(prop, report);
        }

        // The game does this by the last blow, which this side does not have.
        private static void Push(Destructible prop, PropBroken news) =>
            prop.ApplyKnockback(new AttackInfo { canHitStun = true, knockbackVector = new Vector2(news.PushX, news.PushY) });

        // ---- barrels ----

        private static bool Stands(ExplosiveBarrel barrel) => barrel != null && !barrel.destroyed && !_known.Contains(barrel.GetInstanceID());

        private static void PutAt(Destructible prop, Vector2 at)
        {
            prop.transform.position = new Vector3(at.x, at.y, prop.transform.position.z);
            if (prop.rigidbody2D != null) prop.rigidbody2D.position = at;
        }

        private static PropBroken MovedTo(ExplosiveBarrel barrel, RestingPlace place)
        {
            Vector2 home = HomeOf(barrel);
            return new PropBroken
            {
                End = PropEnd.Moved, Type = PropBrokenWire.TypeOf(nameof(ExplosiveBarrel)), Count = 1, Look = LookOf(barrel), HomeX = home.x, HomeY = home.y, X = place.X, Y = place.Y
            };
        }

        private static void TellBarrels()
        {
            foreach (var pair in _barrels)
            {
                if (!Stands(pair.Key)) continue;
                Vector2 at = pair.Key.transform.position;
                if (pair.Value.ToTell(at.x, at.y, Time.time)) _toSend.Add(MovedTo(pair.Key, pair.Value));
            }
        }

        private static void CarryBarrels()
        {
            foreach (var pair in _barrels)
            {
                if (!Stands(pair.Key)) continue;
                Vector2 at = pair.Key.transform.position;
                float x = at.x, y = at.y;
                if (!pair.Value.Goes(ref x, ref y, Time.time, Time.deltaTime)) continue;
                PutAt(pair.Key, new Vector2(x, y));
                if (pair.Key.rigidbody2D != null) pair.Key.rigidbody2D.velocity = Vector2.zero;
                ThrottledLog.Info("barrel-carried", $"[Props] The barrel of {HomeOf(pair.Key)} goes from {at} to the host's place ({pair.Value.X:F1}, {pair.Value.Y:F1}).");
#if DEBUG
                StatCarried++;
#endif
            }
        }

        // Four barrels that stood side by side broke in one frame on all screens and at the same places. Two blasts that came a frame apart pushed them against each
        // other, and on their way the screens' physics went apart: a guest saw them explode up to 1.6 units beside where the host's hurt
        // (playthrough 2026-12-28_18-04-39, 374.2 s). So the host also tells where they are on that way.
        private static void TellSlides()
        {
            _sliding.RemoveAll(HasExploded);
            foreach (var one in _sliding)
            {
                float age = Time.time - one.Since;
                if (one.Barrel.rigidbody2D == null || !one.Way.ToTell(age)) continue;
                Vector2 home = HomeOf(one.Barrel), at = one.Barrel.transform.position, speed = one.Barrel.rigidbody2D.velocity;
                _toSend.Add(new PropBroken
                {
                    End = PropEnd.Slides, Type = PropBrokenWire.TypeOf(nameof(ExplosiveBarrel)), Count = 1, HomeX = home.x, HomeY = home.y,
                    X = at.x, Y = at.y, PushX = speed.x, PushY = speed.y, ShotX = age
                });
            }
        }

        private static bool HasExploded(Sliding one) => one.Barrel == null || one.Barrel.destroyed || Time.time - one.Since > BarrelSlide.LongestSec;

        private static void CarrySlides()
        {
            _sliding.RemoveAll(HasExploded);
            _slides.RemoveAll(word => Time.unscaledTime - word.Received > FreshSec);
            foreach (var one in _sliding)
            {
                var body = one.Barrel.rigidbody2D;
                if (body == null) continue;
                Vector2 home = HomeOf(one.Barrel), at = one.Barrel.transform.position;
                for (int i = 0; i < _slides.Count; i++)
                {
                    var word = _slides[i].Prop;
                    if (Vector2.Distance(home, new Vector2(word.HomeX, word.HomeY)) >= SamePlace) continue;
                    one.Way.Told(word.ShotX, word.X, word.Y, word.PushX, word.PushY);
                    _slides.RemoveAt(i--);
                }
                one.Way.Was(Time.time - one.Since, at.x, at.y, body.velocity.x, body.velocity.y);
                if (!one.Way.Shifts(out float x, out float y, out float speedX, out float speedY)) continue;
                PutAt(one.Barrel, at + new Vector2(x, y));
                body.velocity += new Vector2(speedX, speedY);
                ThrottledLog.Info("barrel-slid", $"[Props] The broken barrel of {home} goes ({x:F1}, {y:F1}) further, to where the host's slides.");
#if DEBUG
                StatSlid++;
#endif
            }
        }

        // Guest: this screen broke it too, but it stood elsewhere or another blow pushed it. It has not exploded yet.
        private static void BreaksWhereTheHostsDoes(PropBroken news)
        {
            var barrelType = PropBrokenWire.TypeOf(nameof(ExplosiveBarrel));
            if (news.Type != barrelType || news.End != PropEnd.Killed) return;
            var home = new Vector2(news.HomeX, news.HomeY);
            var own = _broken.Find(b => b.Type == barrelType && Vector2.Distance(new Vector2(b.HomeX, b.HomeY), home) < SamePlace);
            if (own.Type != barrelType) return; // only reported so far: it breaks with the next update
            foreach (var barrel in _barrels.Keys)
            {
                if (barrel == null || barrel.destroyed || Vector2.Distance(HomeOf(barrel), home) >= SamePlace) continue;
                var off = new Vector2(news.X - own.X, news.Y - own.Y);
                bool otherPush = new Vector2(news.PushX - own.PushX, news.PushY - own.PushY).magnitude > SamePush;
                if (off.magnitude <= SameBreak && !otherPush) return;
                _sliding.Find(one => ReferenceEquals(one.Barrel, barrel))?.Way.PutElsewhere();
                PutAt(barrel, otherPush ? new Vector2(news.X, news.Y) : (Vector2)barrel.transform.position + off);
                if (otherPush)
                {
                    if (barrel.rigidbody2D != null) barrel.rigidbody2D.velocity = Vector2.zero;
                    Push(barrel, news);
                }
                ThrottledLog.Info("barrel-put", $"[Props] The barrel of {home} broke {off.magnitude:F1} units from the host's here, it explodes where that does.");
                return;
            }
        }

        // ---- guest ----

        // Guest: what the own wizard broke, by its home, and where the blow on it was shown. The word that this one was critical comes when it is gone, and names its home, which is
        // its foot: the second sound of the blow came from up to 2 units beside the first (282 times on one guest's screens in the runs of 2026-12-29, 256 of them at icicles;
        // playthrough-air 05-41-06, 216.9 s).
        private static readonly List<KeyValuePair<Vector2, Vector2>> _bodies = new List<KeyValuePair<Vector2, Vector2>>();

        private static Vector2 BodyOf(Vector2 home)
        {
            int own = _bodies.FindLastIndex(body => Vector2.Distance(body.Key, home) < SamePlace);
            return own >= 0 ? _bodies[own].Value : home;
        }

        private static void Report(Destructible prop, PropEnd end)
        {
            // Already reported, or the host's news came first.
            if (!_reported.Add(prop.GetInstanceID())) return;
            _toReport.Add(Describe(prop, end));
            _toReportOf.Add(prop.GetInstanceID());
            if (prop.health != null) _bodies.Add(new KeyValuePair<Vector2, Vector2>(HomeOf(prop), HitLooks.PlaceOf(prop.health)));
            ThrottledLog.Info("prop-own", $"[Props] {prop.GetType().Name} broken by the own wizard ({end}); {_broken.Count} broken on this floor.");
#if DEBUG
            StatOwn++;
#endif
        }

        private static void SendReports()
        {
            for (int i = 0; i < _toReport.Count; i++)
            {
                var report = _toReport[i];
                bool sent = false;
                // Two rocks can end at one icicle: the report has room for one, so it goes out once for each.
                foreach (var one in _ownEnds)
                {
                    if (report.End != PropEnd.Killed || one.Prop != _toReportOf[i]) continue;
                    report.Shot = one.Shot.Id;
                    report.ShotX = one.Shot.X;
                    report.ShotY = one.Shot.Y;
                    report.AtWall = one.Shot.AtWall;
                    SendReport(report);
                    sent = true;
                }
                if (!sent) SendReport(report);
            }
            _toReport.Clear();
            _toReportOf.Clear();
            _ownEnds.RemoveAll(one => Time.time - one.Shot.At > OwnEndSec);
        }

        private static void SendReport(PropBroken report)
        {
            var message = new PropBrokenMessage();
            message.Props.Add(report);
            NetManager.SendMsg(MsgType.PropBroken, PropBrokenWire.Write(message));
        }

        private static void GuestReceive(PropBrokenMessage message)
        {
            if (message.NewFloor) _news.Clear();
            foreach (var prop in message.Props)
            {
                if (prop.End == PropEnd.Slides)
                {
                    _slides.Add(new News { Prop = prop, Received = Time.unscaledTime });
                    continue;
                }
                _news.Add(new News { Prop = prop, Earlier = message.Earlier, Received = Time.unscaledTime });
                if (prop.Shot != 0 && !message.Earlier)
                    _shotsToEnd.Add(new ShotToEnd { Id = prop.Shot, At = new Vector2(prop.ShotX, prop.ShotY), Place = new ShotEnd(prop.ShotX, prop.ShotY), Until = Time.time + ShotSec, AtWall = prop.AtWall });
            }
            _nextLook = 0f;
        }

        private static void GuestTick()
        {
            float now = Time.unscaledTime;
            if (_news.Count == 0 || now < _nextLook) return;
            _nextLook = now + RetrySec;
            var props = All();
            for (int i = 0; i < _news.Count; i++)
            {
                var news = _news[i];
                if (news.LookedSince < 0f) news.LookedSince = now;
                if (!Handled(news, props, now)) continue;
                _news.RemoveAt(i--);
            }
        }

        private static void EndShots()
        {
            // In the order in which they came: the bolt's lines go from one wizard to the next.
            for (int i = 0; i < _shotsToEnd.Count; i++)
                if (Time.time > _shotsToEnd[i].Until || IsOver(_shotsToEnd[i])) _shotsToEnd.RemoveAt(i--);
        }

        private static bool IsOver(ShotToEnd end)
        {
            if (end.It == null)
            {
                if (!AttackDice.TryFindShot(end.Id, out end.It)) return false; // it can still come
            }
            // The usual case: it ended on the prop here too. The frame of its own touch has destroyed it before this runs.
            if (end.It == null)
            {
                if (end.Wizard >= 0) BoltLines.StrikesAfterItsEnd(end.Id, end.Wizard);
                return true;
            }
            var shot = end.It;
            if (AttackDice.SeedOf(shot) != end.Id) return true; // a boss has taken it from its pool again
            if (end.By >= 0 && !(shot.parentEntity is Player his && his.playerID == end.By)) return true; // a guest speaks of its own only
            if (shot.flagForReset)
            {
                // It had hit more than one; or, a bolt of an enemy, another one here: BoltLines strikes each once.
                if (ReferenceEquals(shot, _endedHere) || !(shot.parentEntity is Player)) Strikes(shot, end.Wizard);
                return true;
            }
            if (FarBursts.HasBurst(shot)) return true; // its burst was here already, and it lies there a moment longer
            Vector2 at = shot.transform.position;
            if (IsHeld(shot))
            {
                end.Place.Rests(at.x, at.y);
                return false;
            }
            bool ownWaited = FriendShots.OwnEndsNow(shot, end.At);
            if (FriendShots.StrikeNow(shot, end.At)) // it touched somebody here too, and waited
            {
                _endedHere = shot;
                Strikes(shot, end.Wizard);
                return true;
            }
            var lightning = shot as BallLightning;
            if (lightning != null && BallCaught(lightning)) return true; // it came to the prop here too
            if (TakesASistersPlace(shot, end, out bool isDone)) return isDone;
            if (!ownWaited && !end.Place.Reached(at.x, at.y)) return false;
            if (lightning != null) CatchAt(lightning, end.At);
            else EndShot(shot, end.At, end.AtWall ? EndedBy.Wall : EndedBy.Touch);
            // A wizard that one ball of a mage has touched is touched by no other of them for a quarter of a second (Attack.attackHistory, sameTargetImmunityTime).
            // A shot that ends by the word has touched nobody here, so the ball next to it ended at that wizard too, and the host's flew on unseen
            // (playthrough-lightning 2026-12-29_05-59-31, 173.9 s, and seven more).
            // An enemy the same: the further shards of a friend's Frost Wing Dash stood in the air at it, see FriendShots.SistersFlyOn.
            if ((WizardOf(end) ?? EnemyOf(end)) is Entity struck)
            {
                TargetCaughtSync.NoteTouch(shot, struck);
                FriendShots.SistersFlyOn(shot, struck);
            }
            _endedHere = shot;
            Strikes(shot, end.Wizard);
            if (end.By >= 0 && !end.AtWall) ArcanaMeets.EndedForItsPlayer(shot);
            // The other guests' copies end there too.
            if (end.By >= 0) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = end.Id, Target = Rebound.Enemy, X = end.At.x, Y = end.At.y, Way = end.AtWall ? Rebound.Wall : (byte)0 }));
            ThrottledLog.Info("prop-shot", $"[Props] {shot.name} ended at ({at.x:F1}, {at.y:F1}), where {(end.By < 0 ? "the host's" : "P" + end.By + "'s own")} hit {(end.Wizard < 0 ? "an enemy or something that is gone here" : "a wizard")}.");
#if DEBUG
            StatShotsEnded++;
#endif
            return true;
        }

        private static Entity? EnemyOf(ShotToEnd end)
        {
            var enemy = end.Enemy != 0 ? EnemyStateSync.EntityOf(end.Enemy) : null;
            return enemy != null ? enemy : null; // Unity's null
        }

        private static Entity? WizardOf(ShotToEnd end)
        {
            var wizards = GameController.playerScripts;
            return end.Wizard >= 0 && wizards != null && end.Wizard < wizards.Length && wizards[end.Wizard] != null ? wizards[end.Wizard] : null;
        }

        /// <summary>
        /// Made and not let go: the game switches its attack on only then. A wizard right in front of an archer is hit where the arrow lies on
        /// the bow, and the host's word of that can be here before the copy lets go. Ended there, the arrow was gone from the bow and none flew.
        /// The rock of an earth mage and the balls of all mages stand still until then, with the collider alone switched off
        /// (rooms-earth-1 2026-12-28_01-13-14_L1, 93.4 and 323.3 s: the rock broke before it was thrown).
        /// The shards of a Frost Wing Dash have their way and speed from the beginning and only hang on their wizard, see FrostWings. And the lances of the great Throw Ice Lance wait
        /// round their wizard, with their attack on; the game moves each to its hand without asking whether it is there (read in the game's code, not seen).
        /// tools/PatchCheck/Hanging.cs has every state of the game that keeps a shot so.
        /// </summary>
        /// <remarks>A shot that strikes several times has its attack off between two strikes. It is no longer held then: the word that a blade had taken the host's arrow of an Air
        /// Channel waited for the next strike, and one arrow struck to its end first, 1.2 units further on (soak-versus-4p 2026-12-30_08-25-10, 730.7 s).
        /// A ball of the basic chaos arcana stands still and shrinks with its attack off before it goes off again. The word that another shot had ended the host's meanwhile waited until then: on
        /// three screens it went off all the same (soak-versus-4p 2026-12-30_15-26-47, 1101.3 s).
        /// tools/PatchCheck/StrikesInTurn.cs has every shot of the game that switches its attack off on its way.</remarks>
        internal static bool IsHeld(Projectile shot) => shot is FrostWingProjectile shard && FrostWings.HangsOn(shard)
            || shot is IceLance lance && lance.parentEntity is Player && !lance.thrown
            || shot.attackBox != null && !shot.boomerangReturning && !(shot is VacuumShot) && !(shot is ChaosBasic ball && RoomForStroke.StandsStill(ball)) && !ArcanaMeets.HasMetSomebody(shot) && (!shot.attackBox.gameObject.activeSelf || shot.attackBox.collider != null && !shot.attackBox.collider.enabled && shot.moveSpeed * shot.moveVector == Vector2.zero);

        // As the game ends it on the host, see EndedBy. At a touch it is Projectile.HandleCollision, which this copy did not come to: the sound, and it ends with its next update.
        // At a wall it is Projectile.HandleWallCollision, and that shows a spark: the guests had none (crate-shot 2026-12-29_02-02-22, tree-co-op and tree-versus).
        internal static void EndShot(Projectile shot, Vector2 at, EndedBy by)
        {
            if (shot is Arrow arrow && ShotEnding.HasStruck(by)) TouchedSomething(arrow) = true; // or it breaks as one that touched nothing
            shot.flagForReset = true;
            if (ShotEnding.IsForced(by)) shot.forcedReturn = true;
            if (!GoesOnAsItEnds(shot)) StoredShots.Stop(shot);
            shot.transform.position = new Vector3(at.x, at.y, shot.transform.position.z);
            if (ShotEnding.Sparks(by))
            {
                Vector3 wall = (shot.wallCollider != null ? shot.wallCollider.transform : shot.transform).position;
                PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle(HitSparkType.Small, wall, wall, null, null, 0f);
            }
            if (ShotEnding.HasStruck(by) && !string.IsNullOrEmpty(shot.impactAudioID)) SoundManager.PlayAudioWithDistance(shot.impactAudioID, at, null, 24f, -1f, 1f, false);
            // A Fire Bounce is moved by its ThrownItem, which puts it back on its own way in the next physics step: it burst up to 1.8 units past the host's, and began one more bounce
            // (far-ends 2026-12-30_13-00-19, host-met-FireBounceBasic-co-op-guest). So it ends at once, as it does in the game at a touch.
            if (shot is FireBounce) shot.ResetProjectile();
        }

        // A thunder archer's bolt draws a line from each that it hits to the next, once to each (BoltLines).
        private static void Strikes(Projectile shot, int slot)
        {
            var wizards = GameController.playerScripts;
            if (shot is ShockSpear bolt && slot >= 0 && slot < wizards.Length && wizards[slot] != null) bolt.HandleEntityCollision(wizards[slot]);
        }

        private static bool Handled(News news, Destructible[] props, float now)
        {
            bool moved = news.Prop.End == PropEnd.Moved;
            if (Includes(news.Prop, props))
            {
                if (!moved && !news.Earlier) BreaksWhereTheHostsDoes(news.Prop);
                if (!news.Earlier && now - news.Received <= FreshSec && IsHeavy(news.Prop))
                    HitLooks.PlayCritical(BodyOf(new Vector2(news.Prop.X, news.Prop.Y)));
                return true;
            }
            var prop = Find(news.Prop, props);
            if (prop is ExplosiveBarrel barrel && moved)
            {
                if (news.Earlier) PutAt(prop, new Vector2(news.Prop.X, news.Prop.Y));
                if (_barrels.TryGetValue(barrel, out var place)) place.Told(news.Prop.X, news.Prop.Y);
                return true;
            }
            if (prop != null)
            {
                Show(prop, news.Prop, news.Earlier || now - news.Received > FreshSec, news.Earlier);
                return true;
            }
            if (now - news.LookedSince < GiveUpSec) return false;
            ThrottledLog.Warn("prop-missing", $"[Props] Nothing stands at ({news.Prop.HomeX:F1}, {news.Prop.HomeY:F1}) that the host broke ({news.Prop.End}).");
#if DEBUG
            if (!news.Earlier) StatMissing++;
#endif
            return true;
        }

        // earlier: before this player came, or came back. Who broke a painting, lost the line and returned had it counted twice.
        private static void Show(Destructible prop, PropBroken news, bool quiet, bool earlier)
        {
            prop.transform.position = new Vector3(news.X, news.Y, prop.transform.position.z);
            // Later the host's is gone, or has nothing left that shows.
            bool gone = quiet && (prop is ExplosiveBarrel || news.End == PropEnd.Fell ||
                                  news.End == PropEnd.Killed && prop.autoDestroyOnDeath);
            _reported.Add(prop.GetInstanceID());
            if (!quiet)
            {
                Break(prop, news);
                Push(prop, news);
            }
            else if (prop is ExplosiveBarrel || news.End == PropEnd.Fell) Note(prop, news.End);
            else if (earlier) SessionLoadout.Uncounted(() => Quietly(() => Break(prop, news.End))); // the paintings of the own save
            else Quietly(() => Break(prop, news.End));
            if (gone) prop.gameObject.SetActive(false);
            ThrottledLog.Info("prop-shown", $"[Props] {prop.GetType().Name} broken by the host's word ({news.End}{(quiet ? ", quietly" : "")}); {_broken.Count} broken on this floor.");
#if DEBUG
            StatShown++;
#endif
        }
    }
}
