#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // stood-clocks          in the hub
    // stood-clocks-versus   in the arena
    // Four arcana whose cooldown begins only when what they made is gone. The guest casts one, and while that thing is out a game stands still for StallMs: the host's, and the
    // next time the guest's; -at-the-end: the guest's, shortly before the thing goes, so that it should have ended meanwhile. Then the arcana must be ready again at the same time on both screens (cooldown-*). None of it is left to a draw, as it is in the moments.
    //          Without the fix: in LostTimeSync.cs let SetOnThings begin with "return;". Expected then: the cooldowns of the axe, the Void Shift and the orbitals fail, about 1.2 s apart.
    //          For -at-the-end alone: let Owe begin with "return;". Seekers end by the host's word, and the host says how long they rest.
    //          For that alone: in Network/LostTime.cs let WhatTheHostSays return Told.NotMet when the cooldown runs here. Expected then: cooldown-UseThunderSeekers fails, 1.3 s apart.
    // And one whose cooldown begins as its cast ends, while it is cast. Without the fix: in ArcanaRest.cs let Tick begin with "return;". Expected then: both of UseSonicBoom are 0.3 s apart, at the edge of what is allowed;
    //          with "return;" in LostTimeSync.OweCast as well cooldown-UseSonicBoom fails, 1.2 s apart.
    // And one that is cast as the signature (UseChaosCluster), whose cooldown begins with the cast: a game stands still in the cast, once its slow motion is over. Without the fix: in LostTimeSync.cs let Of(arcana) leave out the clock
    //          of the cooldown while arcana.isUltimate, and in ArcanaRest.cs let Rests return false then. Expected then: cooldown-UseChaosCluster-guest fails, 1.2 s apart.
    //          The other one passes then too: as the host's word comes the guest's cast is over, and its clock counts again. It guards only.
    // -told-early: no game stands still. What the guest's arcana made lasts LateSec longer on its own screen, and the host says how long the arcana rests while it is still out there,
    //          as after a standstill (2026-12-29_14-47-59: the word came in the one frame before the game began the whole cooldown of a Void Shift). Also a buff, whose cooldown begins as it ends.
    //          Seekers go by the host's word on every screen, so theirs cannot be late. Without the fix: in LateCooldowns.cs let IsOut return false. Expected then: all of -told-early fail, about 1 s apart.
    //          The one frame itself is left to LostTimeTests.TheWordMayComeInAnyFrame.
    // status-told-*: the host's word of a status is read in the frame in which a game stood still, after that. guest: the guest's; the word waits meanwhile. host: the host's, which
    //          tells of it as it goes on. Then the status must end at the same time on both screens (enemies and wizards have them alike). Without the fix: let LostTimeSync.Began begin
    //          with "return;". Expected then: about 0.8 s too short, and 1.5 s too long. For the host's alone: let SetBackWhatBeganLate begin with "return;". Expected
    //          then: status-told-host is 0.34 s too long on the guest's screen.
    // relic-told-host: the same with a relic that rests after a blow (Stun Shield), which the host's game got late in a long frame. The same change makes it fail, 0.33 s apart.
    // press-after-a-long-frame: the host has one frame of LongFrameMs just as the cast of the guest's Fire Arc ends, and the guest casts it again the moment it is ready
    //          (tap-edge-versus 2026-12-29_23-43-02, 156.6 s). Both casts must be on the host's screen. Without the fix: let GiveWay in LostTimeSync.cs begin with "return;".
    //          Expected then: it fails with fewer casts on the host's screen.
    // box-stood-guest, box-stood-host: a box of the lightning boss stands on both screens, without him, so it hurts nobody. While its posts go out that game stands still. Then the box must
    //          strike after the same time on both. Two clocks, one after the other: 1.2 s are more than the first had left. Without the fix: in LostTimeSync.cs let SetOnTheNext begin with
    //          "_next.Clear();". Expected then: box-stood-guest is over 1 s apart. For the host's: in Network/LostTime.cs let RanInAll return ranSec. Expected then: box-stood-host fails, about 1 s apart.
    // quick-look: after a standstill the mod looks at every script of the scene for its clocks. With MoreScripts scripts more, that must take hardly longer than to have the engine
    //          list them once. Both are measured in one frame, so a full computer slows both alike. Without the fix: in LostTimeSync.cs let SetOnStatuses and SetOnThings each ask
    //          LastingThings.Scripts themselves. Expected then: over 2 times on both. And all kinds of the game must have been looked at before. Without that: in LastingThings.cs let Patch
    //          begin with "return;". Expected then: 99.00 on both.
    [Scenario("stood-clocks")]
    [Scenario("stood-clocks-versus")]
    internal sealed class StoodClocksProof : SweepSession, IAutoTestScenario
    {
        private static readonly string[] Arcana = { "UseWhirlingAxe", "UseVoidShift", "UseVortexOrbital", Seekers, InItsCast, AsSignature, Buff };
        private const string InItsCast = "UseSonicBoom", AsSignature = "UseChaosCluster";
        private const string Seekers = "UseThunderSeekers";
        private const string Buff = "Berserk"; // the last: its glow would go on in the next step
        private const int Slot = 2;               // where CaughtProof.Equip puts it
        private const int StallMs = 1500;         // the engine counts 333 of it
        private const float IntoSec = 0.3f, EndSec = 0.5f; // after the thing is there; before it goes: the frame counts 0.33 of it
        private const float ArmSec = 20f, CastSec = 8f, LastSec = 15f, TapSec = 0.1f;
        private const float SameSec = 0.2f;       // what the host does not say is 0.24 to 0.31 s off (Sonic Boom, 2026-12-29_05-13-11); with its word the most was 0.12 s
        private const float LateSec = 1f;
        // The host's word goes out a frame after its cooldown began, and the test's own words go faster than the game's: asked at once, the guest had not heard it yet (2026-12-29_14-47-59).
        private const float WordSec = 0.5f;

        private int _tried; // host
        private bool _press, _down;
        private float _releaseAt;

        public StoodClocksProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            GuestClaims.BelieveAll = true;
            InputCapture.SetScriptedProvider(Poll);
            Pump.Add(640, "stood clocks", Watch); // they are read at 650
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            foreach (string id in Arcana)
                foreach (string when in Whens)
                    if (IsPlayed(id, when)) yield return Only(NameOfStep(id, when), () => Step(id, when));
            foreach (string whose in Whose) yield return Only(ToldOf(whose), () => Told(whose));
            foreach (string whose in Whose) yield return Only(BoxOf(whose), () => Box(whose));
            yield return Only(RelicTold, OfARelic);
            yield return Only(PressAfter, Pressed);
            yield return Only(QuickLook, Looked);
        }

        private const string OfGuest = "guest", OfHost = "host";
        private static readonly string[] Whose = { OfGuest, OfHost };
        private static string ToldOf(string whose) => "status-told-" + whose;
        private const float NapInSec = 0.2f, IntoTheNapSec = 0.8f, StatusSec = 8f, AwakeSec = 2f, StatusSame = 0.3f;
        private static readonly AccessTools.FieldRef<DoTEffect, int> ClockOf = AccessTools.FieldRefAccess<DoTEffect, int>("damageStopwatchID");
        private float _napAt = -1f;

        private void Watch()
        {
            WatchBox();
            WatchLooks();
            if (!Test.IsHostRole) NapBeforeTheWords();
        }

        private void NapBeforeTheWords()
        {
            if (_napAt < 0f || Time.unscaledTime < _napAt) return;
            _napAt = -1f;
            LaneLink.Nap(StallMs);
        }

        // Of the guest's wizard on this screen, 0 = it has none.
        private static float StatusLeft() => Wizard(Guest) is Player wizard && wizard.dotManager != null
            ? EnemyStatusSync.RunningOn(wizard.dotManager).Values.OfType<DamageTakenDotEffect>().Select(one => ChaosStopwatch.GetRemainingTime(ClockOf(one))).DefaultIfEmpty(0f).Max() : 0f;

        private IEnumerator Told(string whose)
        {
            yield return Within(ArmSec, () => StatusLeft() <= 0f && IsFree(Wizard(Guest)));
            Order("status-nap", whose);
            yield return Within(CastSec, () => GuestSays() == "ready");
            if (whose == OfHost) LaneLink.Nap(StallMs);
            else yield return Wait(NapInSec + IntoTheNapSec);
            Wizard(Guest).dotManager.AddDot(new DamageTakenDotEffect(Wizard(Guest), 0.1f, StatusSec));
            yield return Wait(AwakeSec);
            Order("status-left", whose);
            float asked = Time.time;
            yield return Within(CastSec, () => GuestSays() != "");
            float here = StatusLeft() + (Time.time - asked) / 2f, there = Number(GuestSays());
            string said = $"{here:F2} s left on the host, {there:F2} s on the guest's screen";
            _tried++;
            if (StatusLeft() > 0f && there > 0f && Mathf.Abs(here - there) <= StatusSame) Test.Pass(ToldOf(whose), said);
            else Test.Fail(ToldOf(whose), said);
        }

        private static string BoxOf(string whose) => "box-stood-" + whose;
        private const float PostsSec = 0.6f, LongPostsSec = 1.5f, StrikesSec = 2.2f, BoxRange = 3f, BoxAside = 6f; // the whole standstill is over before the box strikes. As the host's word comes, the pause has just begun here
        private static readonly AccessTools.FieldRef<ShockBox, bool> HasStruck = AccessTools.FieldRefAccess<ShockBox, bool>("destroyQueued");
        private static readonly System.Reflection.PropertyInfo BoxPrefab = AccessTools.Property(typeof(ShockBox), "Prefab");
        private ShockBox? _box;
        private float _boxAt, _boxLasted = -1f;

        private void MakeBox(string whose)
        {
            _boxLasted = -1f;
            _boxAt = Time.unscaledTime;
            _box = UnityEngine.Object.Instantiate((GameObject)BoxPrefab.GetValue(null, null), Wizard(0)!.transform.position + Vector3.up * BoxAside, Quaternion.identity).GetComponent<ShockBox>();
            float posts = whose == OfHost ? LongPostsSec : PostsSec;
            _box.Initialize(null, "", BoxRange, 1, posts, StrikesSec - posts);
        }

        private void WatchBox()
        {
            if (_box is null || _boxLasted >= 0f || _box != null && !HasStruck(_box)) return;
            _boxLasted = Time.unscaledTime - _boxAt;
        }

        private IEnumerator Box(string whose)
        {
            yield return Within(ArmSec, () => IsFree(Wizard(Guest)));
            Order("box", whose);
            MakeBox(whose);
            if (whose == OfHost)
            {
                yield return Wait(NapInSec);
                LaneLink.Nap(StallMs);
            }
            yield return Within(CastSec, () => _boxLasted >= 0f && GuestSays() != "");
            float there = Number(GuestSays());
            string said = $"struck after {_boxLasted:F2} s on the host, {there:F2} s on the guest's screen";
            _tried++;
            if (_boxLasted > 0f && there > 0f && Mathf.Abs(_boxLasted - there) <= StatusSame) Test.Pass(BoxOf(whose), said);
            else Test.Fail(BoxOf(whose), said);
        }

        private const string RelicTold = "relic-told-host", PressAfter = "press-after-a-long-frame", Arc = "ShootFireArc";
        private const int LongFrameMs = 200, Tries = 5;
        private const float BeforeTheEnd = 0.05f; // s
        private static readonly AccessTools.FieldRef<StunShield, ChaosQuickStopwatch> RestOf = AccessTools.FieldRefAccess<StunShield, ChaosQuickStopwatch>("cdStopwatch");

        // Of the guest's wizard on this screen, 0 = it does not rest.
        private static float RelicRests() => Wizard(Guest) is Player wizard && SignatureBonusSync.RelicOf<StunShield>(wizard) is StunShield relic && RestOf(relic).IsRunning
            ? ChaosStopwatch.GetRemainingTime(RestOf(relic).ID) : 0f;

        private IEnumerator OfARelic()
        {
            Order("relic-on");
            yield return Within(ArmSec, () => GuestSays() == "ready" && HostSays("ready") && IsFree(Wizard(Guest)));
            LaneLink.Nap(StallMs);
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "StoodClocks", damage = 1 + 2 * wizard.health.CurrentShieldValue, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
            yield return Wait(AwakeSec);
            Order("relic-left");
            float asked = Time.time;
            yield return Within(CastSec, () => GuestSays() != "");
            float here = RelicRests() + (Time.time - asked) / 2f, there = Number(GuestSays());
            string said = $"{here:F2} s left on the host, {there:F2} s on the guest's screen";
            _tried++;
            if (RelicRests() > 0f && there > 0f && Mathf.Abs(here - there) <= SameSec) Test.Pass(RelicTold, said);
            else Test.Fail(RelicTold, said);
            Order("relic-off");
            yield return Within(CastSec, () => GuestSays() == "ready" && HostSays("ready"));
        }

        private int _casts; // of the guest's Fire Arc on this screen, since it was ordered
        private bool _twice;
        private Player? _watched;

        private static bool IsInArc() => Wizard(Guest) is Player wizard && ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Slot]);

        // Of a wizard who stands still: one that walks or casts could leave it at two thirds or at the half (Player.SkillState.ExitToSkillOrRunOrIdle).
        private static float UntilItsEnd()
        {
            var shown = Wizard(Guest).anim.GetCurrentAnimatorStateInfo(0);
            var cast = (Player.SkillState)Wizard(Guest).fsm.currentState;
            return !cast.skillExecuted ? 1f : (cast.exitThreshold - shown.normalizedTime) * shown.length; // before that the picture is perhaps still the one before it
        }

        private IEnumerator Pressed()
        {
            bool met = false;
            string said = "";
            int here = 0, there = 0;
            for (int nth = 1; nth <= Tries && !met; nth++)
            {
                string number = nth.ToString(CultureInfo.InvariantCulture);
                Order("arm", Arc, number);
                yield return Until("armed", ArmSec, () => HostSays("ready") && GuestSays() == "ready");
                Order("twice", Arc, number);
                yield return Within(CastSec, () => IsInArc() && UntilItsEnd() <= BeforeTheEnd);
                bool before = IsInArc();
                LaneLink.Nap(LongFrameMs);
                yield return null;
                yield return null;
                met = before && !IsInArc(); // its end fell into that frame
                yield return Within(CastSec, () => Number(GuestSays()) >= 2f);
                yield return Wait(WordSec);
                here = _casts;
                there = (int)Number(GuestSays());
                said = $"{there} casts on the guest's screen, {here} on the host's{(met ? "" : ", and the long frame was not at the end of the first")}, try {number}";
            }
            _tried++;
            if (met && there == 2 && here == there) Test.Pass(PressAfter, said);
            else Test.Fail(PressAfter, said);
        }

        private const string QuickLook = "quick-look";
        private const int MoreScripts = 3000, Looks = 9;
        private const float MostTimes = 2f; // the engine's own list is 1
        private const double NewKind = 99; // said in place of the times: some kinds of the game were not known

        // How many times as long the look for clocks takes as the engine's list of all scripts: the middle one of some pairs, as another program can take the processor in any of them.
        // One pair in a frame, and few scripts on an object: 3000 on one took 2 to 3 s to put on and to take off, a standstill of the test's own (stood-clocks 2026-12-31_00-49-29).
        private sealed class ManyLooks
        {
            private const int OnOne = 20;
            private readonly GameObject _holder = new GameObject("scripts of a large room");
            private readonly List<double> _times = new List<double>();
            internal int New { get; private set; }
            private int _scripts, _pairs;
            private double _list, _look;

            /// <summary>Once a frame. Null = not done yet.</summary>
            internal string? Next()
            {
                if (_scripts < MoreScripts)
                {
                    for (int i = 0; i < MoreScripts / 20; i += OnOne)
                    {
                        var one = new GameObject("some of them");
                        one.transform.parent = _holder.transform;
                        for (int k = 0; k < OnOne; k++) one.AddComponent<EmptyScript>();
                        _scripts += OnOne;
                    }
                    return null;
                }
                if (_pairs <= Looks)
                {
                    TimesOfALook();
                    if (_pairs++ > 0) _times.Add(_look / Math.Max(0.01, _list)); // the first makes the code
                    return null;
                }
                UnityEngine.Object.Destroy(_holder);
                _times.Sort();
                Plugin.Log.LogInfo($"[AUTOTEST] quick-look: with {_scripts} scripts more the last list took {_list:F2} ms, the last look {_look:F2} ms");
                return (New > 0 ? NewKind : _times[Looks / 2]).ToString("F2", CultureInfo.InvariantCulture);
            }

            private void TimesOfALook()
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
                _list = watch.Elapsed.TotalMilliseconds;
                // The first look at a kind takes longest. All kinds of the game are to be known before any game stands still.
                if (_pairs == 0) New = AccessTools.GetTypesFromAssembly(typeof(Player).Assembly).Count(kind => kind != null && !kind.IsAbstract && !kind.ContainsGenericParameters
                    && typeof(MonoBehaviour).IsAssignableFrom(kind) && !LastingThings.Knows(kind));
                watch.Reset();
                watch.Start();
                LostTimeSync.SetOnAllAround(0f); // changes nothing
                _look = watch.Elapsed.TotalMilliseconds;
            }
        }

        private ManyLooks? _looks;
        private string _looked = "";

        private void BeginToLook()
        {
            _looked = "";
            _looks = new ManyLooks();
        }

        private void WatchLooks()
        {
            if (_looks?.Next() is not string said) return;
            _looked = said;
            _looks = null;
        }

        private sealed class EmptyScript : MonoBehaviour { }

        private IEnumerator Looked()
        {
            Order("look", "all");
            BeginToLook();
            yield return Within(CastSec, () => _looked != "" && GuestSays() != "");
            float here = Number(_looked), there = Number(GuestSays());
            string said = $"{here:F2} times as long as the engine's list on the host, {there:F2} on the guest's screen (most {MostTimes:F1})";
            _tried++;
            if (here > 0f && there > 0f && here <= MostTimes && there <= MostTimes) Test.Pass(QuickLook, said);
            else Test.Fail(QuickLook, said);
        }

        private static string NameOfStep(string id, string when) => "cooldown-" + id + when;
        private static IEnumerable<string> AllSteps() => Arcana.SelectMany(id => Whens.Where(when => IsPlayed(id, when)).Select(when => NameOfStep(id, when))).Concat(Whose.Select(ToldOf)).Concat(Whose.Select(BoxOf)).Concat(new[] { RelicTold, PressAfter, QuickLook });
        public override Func<IEnumerable<string>> StepNames => AllSteps;

        private IEnumerator Step(string id, string when)
        {
            bool hosts = when == "";
            Order("arm", id);
            yield return Until("armed", ArmSec, () => HostSays("ready") && GuestSays() == "ready");
            Order("cast", id);
            yield return Within(CastSec, () => IsOut(id));
            if (when != AtTheEnd && id != InItsCast && id != AsSignature) yield return Wait(IntoSec);
            bool met = IsOut(id);
            if (hosts) LaneLink.Nap(StallMs);
            else if (when == ToldEarly)
            {
                Order("late", id);
                yield return Within(CastSec, () => GuestSays() == "out");
                yield return Within(LastSec, () => Rest() > 0f);
                met &= Rest() > 0f && GuestSays() == "out"; // here it is gone, there not
                ArcanaRest.Tell(Guest);
            }
            else
            {
                Order("nap", id, when);
                yield return Within(CastSec, () => GuestSays() != "");
                met &= GuestSays() == "met";
            }
            Order("rest", id, "often"); // until it is gone on both screens
            yield return Within(LastSec, () => Rest() > 0f && Number(GuestSays()) > 0f);
            yield return Wait(WordSec);
            Order("rest", id, "once");
            float asked = Time.time;
            yield return Within(CastSec, () => GuestSays() != "");
            float here = Rest() + (Time.time - asked) / 2f, there = Number(GuestSays()); // the guest looked about half way
            string said = $"{(met ? "" : "not met: ")}{here:F2} s left on the host, {there:F2} s on the guest's screen";
            _tried++;
            if (met && Rest() > 0f && there > 0f && Mathf.Abs(here - there) <= SameSec) Test.Pass(NameOfStep(id, when), said);
            else Test.Fail(NameOfStep(id, when), said);
        }

        private const string AtTheEnd = "-at-the-end", ToldEarly = "-told-early";
        private static readonly string[] Whens = { "", "-guest", AtTheEnd, ToldEarly };

        // No clock of the guest's ends seekers, and of a Sonic Boom nothing is out. A buff in a standstill goes by its own clock, as the moments show.
        private static bool IsPlayed(string id, string when) => id == Buff ? when == ToldEarly : when != AtTheEnd && when != ToldEarly || id != Seekers && id != InItsCast && id != AsSignature;

        private static float Number(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : -1f;

        // Of the cooldown; 0 also while what it made is still out.
        private static float Rest() => Wizard(Guest)?.assignedSkills[Slot] is Player.SkillState arcana && arcana.cooldownRef is Cooldown cooldown && !cooldown.Ready && !LateCooldowns.IsOut(arcana)
            ? ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID) : 0f;

        private static bool IsOut(string id) => Wizard(Guest)?.assignedSkills[Slot] is Player.SkillState arcana && arcana.skillID == id
            && (id == InItsCast ? ReferenceEquals(Wizard(Guest)!.fsm.currentState, arcana) && arcana.cooldownRef.Ready : id == AsSignature ? IsPastTheSlowMotion(arcana) : id == Buff ? LateCooldowns.IsOut(arcana) : arcana is Player.UseWhirlingAxe ? OldAxes.Of(arcana).Any() : SpellSweepProof.CooldownIsToCome(Wizard(Guest)));

        // The signature's cast goes on, its cooldown runs, and its slow motion is over. In the first moment of the cast the time stands almost still, and a standstill there counts as none
        // (LostTime.Of): that is another fault, and hid this one (stood-clocks 2027-01-01_03-30-08: 1.19 s apart with the repair and without it).
        private static bool IsPastTheSlowMotion(Player.SkillState arcana) =>
            arcana.isUltimate && ReferenceEquals(arcana.parent.fsm.currentState, arcana) && !arcana.cooldownRef.Ready && Time.timeScale >= 1f;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            bool guests = !Test.IsHostRole;
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill => { if (skill.skillID == Arc) _casts++; };
            }
            switch (order[1])
            {
                case "arm":
                    if (isNew)
                    {
                        _armed = false;
                        Diagnostics.SyncRecorder.EndFile(); // the standstills would be all that is compared
                        if (guests) CaughtProof.Equip(order[2], signature: order[2] == AsSignature);
                    }
                    if (!guests && !_armed) wizard.OverdriveProgress = order[2] == AsSignature ? 100f : 0f; // the meter is the host's
                    if (_armed || !IsFree(wizard) || wizard.assignedSkills[Slot]?.skillID != order[2] || SpellSweepProof.CooldownIsToCome(wizard)) return;
                    if (order[2] == AsSignature && !(wizard.overdriveReady && wizard.assignedSkills[Slot].isSignature)) return; // isUltimate comes with the cast itself (Player.HandleOverdrive)
                    _armed = true;
                    wizard.cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "cast":
                    if (isNew) _press = guests;
                    break;
                case "nap":
                    if (isNew) _napped = false;
                    if (_napped || order[3] == AtTheEnd && IsOut(order[2]) && !(LastingThings.CooldownComesIn(wizard.assignedSkills[Slot]) <= EndSec)) break;
                    _napped = true;
                    Answer(order, IsOut(order[2]) ? "met" : "late");
                    if (guests) LaneLink.Nap(StallMs);
                    break;
                case "relic-on":
                    if (isNew)
                    {
                        Diagnostics.SyncRecorder.EndFile();
                        wizard.inventory.AddItem(StunShield.staticID, false, true);
                    }
                    if (SignatureBonusSync.RelicOf<StunShield>(wizard) != null && RelicRests() <= 0f) Answer(order, "ready");
                    break;
                case "relic-left":
                    if (isNew) Answer(order, RelicRests().ToString("F3", CultureInfo.InvariantCulture));
                    break;
                case "relic-off":
                    if (isNew) wizard.inventory.RemoveItem(StunShield.staticID, true, false);
                    Answer(order, "ready");
                    break;
                case "twice":
                    if (isNew)
                    {
                        _casts = 0;
                        _press = _twice = guests;
                    }
                    if (guests && _twice && _casts == 1 && IsFree(wizard) && !wizard.assignedSkills[Slot].cooldownRef.Ready) _twice = !(_again = true); // it rests now
                    Answer(order, _casts.ToString(CultureInfo.InvariantCulture));
                    break;
                case "status-nap":
                    if (isNew)
                    {
                        Diagnostics.SyncRecorder.EndFile();
                        if (guests && order[2] == OfGuest) _napAt = now + NapInSec;
                    }
                    Answer(order, "ready");
                    break;
                case "box":
                    if (isNew)
                    {
                        Diagnostics.SyncRecorder.EndFile();
                        if (guests)
                        {
                            MakeBox(order[2]);
                            if (order[2] == OfGuest) _napAt = now + NapInSec;
                        }
                    }
                    if (guests && _boxLasted >= 0f) Answer(order, _boxLasted.ToString("F3", CultureInfo.InvariantCulture));
                    break;
                case "look":
                    if (isNew) BeginToLook();
                    if (_looked != "") Answer(order, _looked);
                    break;
                case "status-left":
                    if (isNew) Answer(order, StatusLeft().ToString("F3", CultureInfo.InvariantCulture));
                    break;
                case "late":
                    if (isNew && guests) MakeLate(wizard.assignedSkills[Slot]);
                    Answer(order, IsOut(order[2]) ? "out" : "gone");
                    break;
                case "rest":
                    if (isNew || order[3] == "often") Answer(order, Rest().ToString("F3", CultureInfo.InvariantCulture));
                    break;
            }
        }

        private bool _armed, _napped, _again;

        private static void MakeLate(Player.SkillState arcana)
        {
            Diagnostics.SyncRecorder.StepApart("what the arcana made lasts a second longer on this screen");
            foreach (var one in LastingThings.Clocks(LastingThings.Scripts()))
                foreach (var clock in one.Clocks) clock.endTime += LateSec;
            if (RefusedCasts.BuffClock(arcana) is int buff && ChaosStopwatch.entries.TryGetValue(buff, out var its)) its.endTime += LateSec;
        }

        private InputState Poll()
        {
            var state = new InputState();
            string button = InputCapture.GameplayActions[Slot];
            float now = Time.unscaledTime;
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
                return state;
            }
            if (_again && Own != null && IsFree(Own) && Own.assignedSkills[Slot].cooldownRef.Ready)
            {
                _again = false;
                _press = true;
            }
            if (!_press || Own == null || Wizard(0) == null || !IsFree(Own)) return state;
            _press = false;
            state.AimVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right; // not at the host
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = true;
            _releaseAt = now + TapSec;
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            int all = Test.Times * AllSteps().Count(Test.Wants);
            if (_tried < all) Test.Fail("every-arcana-tried", $"{_tried} of {all}");
        }
    }
}
#endif
