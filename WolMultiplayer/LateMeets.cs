using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Object = UnityEngine.Object;

namespace WolMultiplayer
{
    // Guest: the host's word that an arcana met somebody (ArcanaMeets) came after its cast was over here. The own wizard acts at once
    // and hears of the host a round trip later, and most of these casts end with the dash that met nobody. What follows still hurts,
    // so it is made without the cast, from the place where that ended: the wizard stays free, and there is no second cast.
    // Each part calls the game's own method of that state. Damage is the host's.
    [ModFeature]
    internal static class LateMeets
    {
        private sealed class Ended
        {
            public float At;
            public bool Ultimate, Empowered;
            public Vector2 Place;           // of the attack, as the cast ended
            public bool Landed;             // Earth Rebound: its rocks have burst
            public int Heard;               // words of the host about this cast
            public readonly List<Vector2> Rocks = new List<Vector2>();
            public readonly List<Transform?> RocksOn = new List<Transform?>();
            public readonly List<KeyValuePair<EarthRebound, Transform>> Crumbled = new List<KeyValuePair<EarthRebound, Transform>>(); // and whom these rocks met on the host that had crumbled here by then
            public readonly List<EarthRebound> Gone = new List<EarthRebound>(); // rocks that had crumbled before the landing, and no word about them was here
        }

        private static readonly Dictionary<Player.SkillState, Ended> _casts = new Dictionary<Player.SkillState, Ended>();
        private static readonly LaterList<Player.SkillState> _later = new LaterList<Player.SkillState>();
        private static readonly BoolVarStatMod Strong = new BoolVarStatMod("LateMeets", true, 10);
        private static Player.SkillState? _resumed; // goes on in the form that it had
        private static bool _lent;                  // the strength of that one is lent

        private const float SlamSec = 0.1f;    // Shock Whip: from the blow to the first shock (0.3 - 0.1 of a clip of half a second)
        private const float LeapSec = 0.35f;   // Earth Rebound: the rest of the kick and the leap, to the landing
        private const float BeatSec = 0.1f;
        private const float FirstStepSec = 0.05f; // two steps of the physics and some
        private const float DrillAhead = 0.75f, MegaDrillAhead = 2.25f;

        private static readonly Type[] Casts =
        {
            typeof(Player.UsePiercingShock), typeof(Player.TeleStrikeState), typeof(Player.UseShockWhip), typeof(Player.UseEarthRebound), typeof(Player.UseTornadoKick),
            typeof(Player.UseExplosiveCharge), typeof(Player.UseEarthDrill), typeof(Player.UseFrostSurf), typeof(Player.UseBlazingBlitz),
            typeof(Player.UseFlameWolf), typeof(Player.UseShieldCharge), typeof(Player.UseHeroicLeap),
            typeof(Player.UseFlamePunch), typeof(Player.UseBlazingCombo), typeof(Player.FreezingLungeState) // for JustBegan
        };

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(652, "what arcana still do", Tick); // the word is followed at 651

        // The game's own, all found as the mod starts: a wrong name shows then, and not only when a word comes late.
        private static readonly Type Row = AccessTools.Inner(typeof(Player.TeleStrikeState), "TSHVars");
        private static FieldInfo ReboundRocks = null!, RockHit = null!, RockGone = null!, BoltsMet = null!, LightningNow = null!, StrikeCount = null!, RowClock = null!, WhipTargets = null!, WhipStart = null!,
            KickTornado = null!, DrillNow = null!, DrillWay = null!, Signature = null!, ShieldNow = null!, ShieldGoesWith = null!;
        private static MethodInfo MakeStreams = null!, MakeStream = null!, EndSparks = null!, EndFlashes = null!, MakeStrike = null!, MakeShock = null!, MakeBlast = null!, MakeTornado = null!,
            MakeDrill = null!, MakeBurst = null!, MakePillar = null!;
        private static ConstructorInfo MakeRow = null!;

        private static void FindMembers()
        {
            FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);
            MethodInfo Method(Type type, string name) => AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name);
            ReboundRocks = Field(typeof(Player.UseEarthRebound), "erList");
            RockHit = Field(typeof(EarthRebound), "targetHit");
            RockGone = Field(typeof(EarthRebound), "destroyQueued");
            BoltsMet = Field(typeof(Player.UsePiercingShock), "targetHitCount");
            LightningNow = Field(typeof(Player.UsePiercingShock), "lsList");
            StrikeCount = Field(typeof(Player.TeleStrikeState), "hitCount");
            RowClock = Field(Row, "stopwatchID");
            WhipTargets = Field(typeof(Player.UseShockWhip), "targetList");
            WhipStart = Field(typeof(Player.UseShockWhip), "startPos");
            KickTornado = Field(typeof(Player.UseTornadoKick), "currentTK");
            DrillNow = Field(typeof(Player.UseEarthDrill), "currentED");
            DrillWay = Field(typeof(Player.UseEarthDrill), "drillVector");
            Signature = Field(typeof(Player), "overdriveSkillRef");
            ShieldNow = Field(typeof(Player.UseShieldCharge), "currentSC");
            ShieldGoesWith = Field(typeof(ShieldCharge), "followTrans");
            MakeStreams = Method(typeof(Player.UsePiercingShock), "HandleLightningStreams");
            MakeStream = Method(typeof(Player.UsePiercingShock), "CreateLightningStream");
            EndSparks = Method(typeof(Player.UsePiercingShock), "StopLightningEffects");
            EndFlashes = Method(typeof(Player.UsePiercingShock), "StopLightingStrikes");
            MakeStrike = Method(typeof(Player.TeleStrikeState), "SpawnNewTeleStrike");
            MakeShock = Method(typeof(Player.UseShockWhip), "CreateGroundShock");
            MakeBlast = Method(typeof(Player.UseShockWhip), "CreateThunderBlast");
            MakeTornado = Method(typeof(Player.UseTornadoKick), "CreateTornado");
            MakeDrill = Method(typeof(Player.UseEarthDrill), "CreateEarthDrill");
            MakeBurst = Method(typeof(Player.UseFrostSurf), "BurstAttack");
            MakePillar = Method(typeof(Player.UseBlazingBlitz), "CreateFlamePillar");
            MakeRow = AccessTools.Constructor(Row, new[] { typeof(Vector2), typeof(float), typeof(int), typeof(float) }) ?? throw new MissingMethodException(Row.Name, ".ctor");
        }

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            yield return FindMembers;
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), "OnLanding"), prefix: new HarmonyMethod(typeof(LateMeets), nameof(BeforeLanding)),
                postfix: new HarmonyMethod(typeof(LateMeets), nameof(Lands)));
            foreach (var each in Casts)
            {
                var cast = each;
                yield return () =>
                {
                    h.Patch(AccessTools.DeclaredMethod(cast, "OnEnter"), postfix: new HarmonyMethod(typeof(LateMeets), nameof(Begins)));
                    h.Patch(AccessTools.DeclaredMethod(cast, "OnExit"), prefix: new HarmonyMethod(typeof(LateMeets), nameof(Ends)));
                };
            }
        }

        private static void OnSceneLoaded(string scene) => Clear();
        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            GoneThings.LetGoOf(_casts);
            _later.Forget(GoneThings.IsGone);
            if (_resumed != null && GoneThings.IsGone(_resumed)) _resumed = null;
        }

        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            GiveFormBack();
            _casts.Clear();
            _later.Clear();
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Begins(Player.SkillState __instance)
        {
            if (IsGuest) _casts[__instance] = new Ended { At = Time.time, Ultimate = __instance.isUltimate, Empowered = __instance.IsEmpowered, Place = Origin(__instance) };
        }

        private static void Ends(Player.SkillState __instance)
        {
            if (IsGuest && _casts.TryGetValue(__instance, out var cast)) Remember(__instance, cast);
        }

        private static void Remember(Player.SkillState state, Ended cast)
        {
            cast.Place = Origin(state);
            if (!(state is Player.UseEarthRebound rebound)) return;
            cast.Rocks.Clear();
            cast.RocksOn.Clear();
            foreach (var rock in (List<EarthRebound>)ReboundRocks.GetValue(rebound))
            {
                if (rock == null) continue;
                cast.Rocks.Add(rock.transform.position);
                cast.RocksOn.Add((bool)RockHit.GetValue(rock) ? rock.followTrans : null);
            }
        }

        private static Vector2 Origin(Player.SkillState state) => state.parent.attackOriginTrans.position;

        private static void In(Player.SkillState state, float sec, Action what, bool ends = false) => _later.Add(Time.time + sec, state, what, ends);

        // The host's ends with its cast, so also when a blow throws its wizard out of it. Blows on wizards are the host's, and come after the word.
        private static bool IsCutShort(Player.SkillState state) => state.parent == null || state.parent.IsDead || PlayerStateSync.IsStunned(state.parent);

        private static void Tick()
        {
            if (_resumed != null && (_resumed.parent == null || !ReferenceEquals(_resumed.parent.fsm.currentState, _resumed))) GiveFormBack();
            _later.Tick(Time.time, IsCutShort);
        }

        // ---- the form of the cast ----

        // The game takes the signature's and a relic's strength away as the cast ends.
        private static bool TakeForm(Player.SkillState state, Ended cast)
        {
            state.isUltimate = cast.Ultimate;
            if (!cast.Empowered || state.IsEmpowered) return false;
            state.SetEmpowered(true, Strong);
            return true;
        }

        private static void InItsForm(Player.SkillState state, Ended cast, Action what)
        {
            if (state.parent == null) return;
            bool ultimate = state.isUltimate, lent = TakeForm(state, cast);
            try { what(); }
            finally
            {
                state.isUltimate = ultimate;
                if (lent) state.SetEmpowered(false, Strong);
            }
        }

        /// <summary>The state goes on (ArcanaMeets.Resume): in the form that it had.</summary>
        internal static void Resumes(Player.SkillState state)
        {
            GiveFormBack();
            if (!_casts.TryGetValue(state, out var cast)) return;
            _lent = TakeForm(state, cast);
            _resumed = state;
        }

        private static void GiveFormBack()
        {
            var state = _resumed;
            _resumed = null;
            if (state == null || state.parent == null) return;
            if (!ReferenceEquals(Signature.GetValue(state.parent), state)) state.isUltimate = false;
            if (_lent) state.SetEmpowered(false, Strong);
        }

        /// <summary>For what the handler itself does after the end: a bomb, a charm.</summary>
        internal static void InItsForm(Player.SkillState state, Action what)
        {
            if (_casts.TryGetValue(state, out var cast)) InItsForm(state, cast, what);
            else what();
        }

        // ---- what follows ----

        /// <summary>It has had no time for a touch of its own yet.</summary>
        internal static bool JustBegan(Player.SkillState state) => _casts.TryGetValue(state, out var cast) && Time.time - cast.At < FirstStepSec;

        /// <summary>A word about the last cast of this arcana.</summary>
        internal static void Heard(Player.SkillState state)
        {
            if (_casts.TryGetValue(state, out var cast)) cast.Heard++;
        }

        /// <summary>Makes what follows the meeting, now that the cast is over. False: nothing that hurts is missing, or it is not known here.</summary>
        internal static bool Show(Catcher by, Player.SkillState state, Entity target, Vector2 at)
        {
            if (!_casts.TryGetValue(state, out var cast) || target.hurtBoxTransform == null) return false;
            if (ReferenceEquals(state.parent.fsm.currentState, state)) Remember(state, cast);
            switch (by)
            {
                case Catcher.PiercingShock: InItsForm(state, cast, () => Bolts((Player.UsePiercingShock)state, cast)); return true;
                case Catcher.TeleStrike: Strikes((Player.TeleStrikeState)state, cast, target, at); return true;
                case Catcher.ShockWhip: Shocks((Player.UseShockWhip)state, cast, target); return true;
                case Catcher.EarthRebound:
                    // Ice, and every other end of the cast, lands a wizard that has never leapt yet: a second burst of all its rocks would follow.
                    if (cast.Landed) return false;
                    Rocks(state, cast, target);
                    return true;
                case Catcher.TornadoKick: InItsForm(state, cast, () => Tornado(state, target)); return true;
                case Catcher.EarthDrill: InItsForm(state, cast, () => Drill(state, cast)); return true;
                case Catcher.FrostSurf: MakeBurst.Invoke(state, new object[] { at }); return true;
                case Catcher.BlazingBlitz: Combo(state, cast, target); return true;
                case Catcher.FlameWolf: WolfBurst(state, at); return true;
                default: return false;
            }
        }

        // A wolf that runs to its end bursts there too, and then no word comes this far. But a blow can end it before it has touched anybody: the host's met a knight 9 ms after its cast and stood in ice
        // 1 ms later. Here the word of the meeting waited for the copy's own touch, the ice came after 8 ms, and the burst was missing (moments-4 2027-01-01_05-41-49, 329.9 s, one guest of two).
        // So this is what UseFlameWolf.OnTargetHit shows, without its steps for the wizard, which stands in ice now. at: where the host's wizard was.
        private static void WolfBurst(Player.SkillState state, Vector2 at)
        {
            Vector2 from = at + (Vector2)(state.parent.attackOriginTrans.position - state.parent.transform.position);
            Globals.ChaosInst<FlameWolfEffect>(FlameWolfEffect.Prefab, state.parent.transform.parent, from, Globals.GetRotationQuaternion(state.inputVector)).playHitEffect = true;
            FlameBurst.CreateBurst(from, string.Empty, string.Empty, 1, 0.5f, true);
            CameraController.ShakeCamera(0.3f, false);
        }

        /// <summary>
        /// The dash of a Shield Charge is over here and its shield bursts a tenth of a second later. The host's wizard was stopped by whom it met, so the burst comes there, and not
        /// where this one ran on to (1.1 units further, arcana-meets-versus-1 2026-12-29_13-43-38). The wizard itself is led back as ever. False: it has burst already.
        /// </summary>
        internal static bool BurstsThere(Player.SkillState state, Vector2 stopped)
        {
            var shield = ShieldNow.GetValue(state) as ShieldCharge;
            if (shield == null) return false;
            Vector2 off = shield.transform.position - state.parent.transform.position;
            ShieldGoesWith.SetValue(shield, null); // the next cast sets it anew
            shield.transform.position = new Vector3(stopped.x + off.x, stopped.y + off.y, shield.transform.position.z);
            return true;
        }

        // The stream has one blow for each one met, at most five. The game makes it once, at the end of the dash.
        private static void Bolts(Player.UsePiercingShock state, Ended cast)
        {
            if (cast.Heard > 1)
            {
                OneMoreBolt(state, cast.Heard, cast.Place + 0.5f * state.inputVector);
                return;
            }
            BoltsMet.SetValue(state, 1);
            var origin = state.parent.attackOriginTrans;
            Vector3 there = origin.localPosition;
            origin.position = new Vector3(cast.Place.x, cast.Place.y, origin.position.z);
            try { MakeStreams.Invoke(state, null); }
            finally { origin.localPosition = there; }
            In(state, (cast.Ultimate ? 8 : 5) * BeatSec, () =>
            {
                // The game puts these out as the cast ends.
                if (state.parent == null || ReferenceEquals(state.parent.fsm.currentState, state)) return;
                EndSparks.Invoke(state, null);
                EndFlashes.Invoke(state, null);
                var streams = (List<LightningStream>)LightningNow.GetValue(state);
                foreach (var stream in streams)
                    if (stream != null) stream.StopAttack();
                streams.Clear();
            }, ends: true);
        }

        /// <summary>The stream is there already. The signature's has eight blows, however many it met.</summary>
        internal static void OneMoreBolt(Player.UsePiercingShock state, int met, Vector2 from)
        {
            if (!MeetingBook.AddsBolt(met, state.IsEmpowered, state.isUltimate)) return;
            MakeStream.Invoke(state, new object?[] { from, 1, Enum.ToObject(typeof(LightningStreamType), 2), true, null });
        }

        // from: where the host's wizard stood as it met him. The streak and the sound of the first strike begin there. The dash here had gone on to its end: they began 3.6 units further on
        // (arcana-meets-versus-2 2026-12-30_21-27-08).
        private static void Strikes(Player.TeleStrikeState state, Ended cast, Entity target, Vector2 from)
        {
            int strikes = 0;
            var rows = new List<object>();
            InItsForm(state, cast, () =>
            {
                strikes = (int)StrikeCount.GetValue(state) - (cast.Ultimate ? 1 : 0);
                // Each row chooses the side of its first slash as the touch makes it, and each strike that of the next.
                AttackDice.AsInUse(state, "OnTargetHit", 0, () =>
                {
                    for (int i = 0; i < (cast.Ultimate ? 5 : 1); i++)
                    {
                        var row = MakeRow.Invoke(new object[] { from, BeatSec, 1, 0f });
                        ChaosStopwatch.Stop((int)RowClock.GetValue(row)); // the state would beat by it
                        rows.Add(row);
                    }
                });
            });
            for (int n = 0; n < strikes; n++)
            {
                int i = n;
                In(state, (i + 1) * BeatSec, () => InItsForm(state, cast, () =>
                {
                    if (target == null || target.hurtBoxTransform == null || InReach.AreStrikesOver(state)) return;
                    int level = state.currentLevel;
                    state.SetSkillLevel(cast.Ultimate ? 2 : 1);
                    for (int row = 0; row < rows.Count; row++)
                        InReach.AsStrikeOf(state, row, i, () => MakeStrike.Invoke(state, new object[] { rows[row], target.hurtBoxTransform.position }));
                    state.SetSkillLevel(level);
                }));
            }
        }

        /// <summary>One strike of a Tele Strike that found nobody more here and is over, while the host's went on. The row is the cast's own.</summary>
        internal static void LateStrike(Player.TeleStrikeState state, object row, Vector3 at) => InItsForm(state, () =>
        {
            int level = state.currentLevel;
            state.SetSkillLevel(state.isUltimate ? 2 : 1);
            MakeStrike.Invoke(state, new object[] { row, at });
            state.SetSkillLevel(level);
        });

        private const int Lashes = 3;

        // What is late for the host's first lash there comes with the others, one beat apart.
        private static void Shocks(Player.UseShockWhip state, Ended cast, Entity target)
        {
            int first = WhipLashes.First(state, target);
            for (int i = first; i < Lashes; i++)
            {
                int nth = i;
                In(state, SlamSec + (nth - first) * BeatSec, () => WhipLashes.Apart(state, target, nth, () => AtHimOnly(state, cast, target, MakeShock)));
            }
            if (cast.Empowered) In(state, SlamSec + Mathf.Max(0, Lashes - first) * BeatSec, () => AtHimOnly(state, cast, target, MakeBlast));
        }

        /// <summary>One lash of the whip at this one that came too early here, for the host had not said yet that its whip met him.</summary>
        internal static void Lash(Player.UseShockWhip state, Entity target, int nth)
        {
            _casts.TryGetValue(state, out var cast);
            bool isOver = state.parent == null || !ReferenceEquals(state.parent.fsm.currentState, state);
            void Make() => WhipLashes.Apart(state, target, nth, () => AtHimOnly(state, isOver ? cast : null, target, MakeShock));
            if (isOver) InItsForm(state, Make);
            else Make();
        }

        // ended: a cast that is over struck from there.
        private static void AtHimOnly(Player.UseShockWhip state, Ended? ended, Entity target, MethodInfo method)
        {
            if (target == null || state.parent == null) return;
            // A newer cast can be under way: it keeps its own.
            var all = (List<Transform>)WhipTargets.GetValue(state);
            var before = all.ToArray();
            var from = WhipStart.GetValue(state);
            all.Clear();
            all.Add(target.transform);
            if (ended != null) WhipStart.SetValue(state, (Vector3)ended.Place);
            try { method.Invoke(state, null); }
            finally
            {
                all.Clear();
                all.AddRange(before);
                WhipStart.SetValue(state, from);
            }
        }

        // A rock that has met nobody crumbles after a tenth of a second, and no touch makes anything of it any more: the wizard still leapt back at the host's word, but
        // the burst of that rock did not come as it landed (spells-earth 2026-12-28_23-32-27, 150.9 s: four of six blows). It comes at the landing now.
        internal static void MeetsAfterItsEnd(EarthRebound rock, Entity target)
        {
            if (!(bool)RockGone.GetValue(rock) || target.hurtBoxTransform == null) return;
            foreach (var one in _casts)
                if (one.Key is Player.UseEarthRebound && ((List<EarthRebound>)ReboundRocks.GetValue(one.Key)).Contains(rock)) one.Value.Crumbled.Add(new KeyValuePair<EarthRebound, Transform>(rock, target.hurtBoxTransform));
                // Ice lands the wizard at once, and the word about its last rock was here a frame or two after that: two of three rocks burst (moments-4 2027-01-01_03-00-23, 43.5 s).
                else if (one.Value.Gone.Remove(rock)) BurstsAfterwards((Player.UseEarthRebound)one.Key, rock, target.hurtBoxTransform);
        }

        private static void BurstsAfterwards(Player.UseEarthRebound rebound, EarthRebound rock, Transform on)
        {
            RockBursts(rebound, on.position - RockBefore * (Vector3)rebound.inputVector, rock);
            ThrottledLog.Info("rock-late", $"[Meets] P{rebound.parent.playerID}'s rock had met somebody on the host, and its wizard had landed here already; it bursts now");
        }

        private static void BeforeLanding(Player.UseEarthRebound __instance, bool ___hasLanded, out bool __state)
        {
            __state = ___hasLanded;
            if (___hasLanded || !IsGuest || !_casts.TryGetValue(__instance, out var cast)) return;
            cast.Gone.Clear();
            foreach (var rock in (List<EarthRebound>)ReboundRocks.GetValue(__instance)) // the landing empties it
                if (rock != null && (bool)RockGone.GetValue(rock)) cast.Gone.Add(rock);
        }

        private static void Lands(Player.UseEarthRebound __instance, bool ___hasLanded, bool __state)
        {
            if (__state || !___hasLanded || !IsGuest || !_casts.TryGetValue(__instance, out var cast)) return;
            cast.Landed = true;
            foreach (var met in cast.Crumbled)
                if (met.Value != null) RockBursts(__instance, met.Value.position - RockBefore * (Vector3)__instance.inputVector, met.Key);
            cast.Crumbled.Clear();
        }

        private const float RockBefore = 0.125f; // as EarthRebound.Detonate
#if DEBUG
        internal static int RocksMadeUpFor; // for the test
#endif

        // A rock that is still there, crumbled, strikes with its own attack, as EarthRebound.Detonate does it.
        private static void RockBursts(Player.SkillState state, Vector3 place, EarthRebound? rock = null)
        {
            if (rock != null && rock.attack != null) EarthBurst.CreateBurst(place, rock.attack.ChangeAttackInfoLevel(2), 2.5f);
            else EarthBurst.CreateBurst(place, state.parent.skillCategory, state.skillID, 2, 2.5f);
            SoundManager.PlayAudioWithDistance("EarthExplosionShort", place, null, 24f, -1f, 0.9f, false);
#if DEBUG
            RocksMadeUpFor++;
#endif
        }

        private static void Rocks(Player.SkillState state, Ended cast, Entity target)
        {
            In(state, LeapSec, () =>
            {
                if (state.parent == null) return;
                for (int i = 0; i < cast.Rocks.Count; i++)
                {
                    // The last one is stuck to whom it met.
                    var on = i == cast.Rocks.Count - 1 && target != null ? target.hurtBoxTransform : cast.RocksOn[i];
                    Vector3 place = on != null ? on.position : (Vector3)cast.Rocks[i];
                    RockBursts(state, place);
                }
            });
        }

        private static void Tornado(Player.SkillState state, Entity target)
        {
            var before = KickTornado.GetValue(state);
            MakeTornado.Invoke(state, null);
            ((TornadoKickBase)KickTornado.GetValue(state)).SetHitTarget(target);
            KickTornado.SetValue(state, before);
        }

        private static void Drill(Player.SkillState state, Ended cast)
        {
            var before = DrillNow.GetValue(state);
            MakeDrill.Invoke(state, new object[] { cast.Empowered && cast.Heard == 1 }); // a second dash follows the first, and its drill is the plain one
            var drill = (EarthDrill)DrillNow.GetValue(state);
            DrillNow.SetValue(state, before);
            // It stays where the wizard was: that one walks on here.
            var place = new GameObject("LateDrill");
            place.transform.position = cast.Place;
            Vector2 way = (Vector2)DrillWay.GetValue(state);
            drill.transform.position = cast.Place + (cast.Ultimate ? MegaDrillAhead : DrillAhead) * way;
            Diagnostics.SyncRecorder.DrillMadeAgain(state.parent.playerID, drill.transform.position);
            drill.followTransform = place.transform;
            drill.attack.entityCollisionEventHandlers = null; // the state's own: it would slow the wizard
            drill.Activate();
            drill.StartInterval();
            In(state, (drill.hitCount + 1) * drill.hitInterval, () =>
            {
                if (drill != null) drill.Reset();
                Object.Destroy(place);
            }, ends: true);
        }

        private static void Combo(Player.SkillState state, Ended cast, Entity target)
        {
            int blows = cast.Ultimate ? 5 : cast.Empowered ? 10 : 6;
            float beat = cast.Ultimate ? 0.12f : cast.Empowered ? 0.08f : 0.1f, sec = 0f, last = cast.Ultimate ? 0.15f : cast.Empowered ? 0.1f : 0.12f;
            string category = state.parent.skillCategory;
            Vector3 place = cast.Place;
            void Burst(int level, float size)
            {
                if (target != null && target.hurtBoxTransform != null) place = target.hurtBoxTransform.position;
                FlameBurst.CreateBurst(place, category, state.skillID, level, size, true);
            }
            for (int i = 0; i < blows; i++)
            {
                sec += beat;
                In(state, sec, () => Burst(cast.Ultimate ? 3 : 1, cast.Ultimate ? 1.5f : 0.75f));
                if (cast.Ultimate) beat *= 0.8f; // they come faster and faster
            }
            In(state, sec + last, () =>
            {
                if (state.parent == null) return;
                Burst(cast.Ultimate ? 4 : 2, cast.Ultimate ? 1.75f : 2.5f);
                if (cast.Ultimate) InItsForm(state, cast, () => MakePillar.Invoke(state, new object[] { (Vector2)place, 3f }));
                else FireExplosion.SpawnExplosion(place, 1.25f, 1f, 50, 50);
            });
        }
    }
}
