#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // missile-cloud, missile-cloud-versus
    // The cloud of homing missiles of the guest's wizard. Just before it ends, the host makes three missiles more than the guest, or just after it the guest six
    // more than the host. In play a different frame rate makes one more or less; so the clouds differ whatever the frame rate and the way of the host's word add.
    // Not by a higher limit of those that circle: the first seven live 2.75 s, so at the end few circle, and only the clock counts.
    //   missing-one-comes    the host's has more: the guest makes them as well
    //   surplus-one-goes     the guest's has more: they go out
    //   late-ones-catch-up   the host's words of its missiles come more than half a second late, as after one that was lost: the guest's circle at the same place of
    //                        the ring as the host's all the same
    //   refused-cloud        the host's wizard was hit before its cloud began: all of the guest's go out and no more come
    //   only-the-hosts-come  two of those that circle leave the guest's circle a second after it began, and none on the host's: the guest does not replace them
    //   cloud-after-refused  the next cloud after that one is whole on the guest's screen again
    //   struck-flies-on      a missile has struck on the guest's screen before the host's word whom it goes for: it flies straight on, as the host's does
    //   past-a-blade-that-is-off   an own missile flies through a stone of a Boulder Shield. Its blade is switched off, so the missile strikes at once
    //   fallen-target-flies-on     the host's word where its missile struck is here, and whom the guest's hunts is gone: it flies on from there, as the host's
    //   called-early-touches (co-op) the host's word whom a missile goes for comes before the guest's own missile looks for somebody: it can touch all the same
    //
    // Without the fix: in ShotTargetSync.cs, Show, leave out "attackBox.collider.enabled = true". Expected then: called-early-touches fails with "then it touches nobody".
    // Without the fix: in ShotMetWire.cs, BladeMinds, leave out "begun &&". Expected then: past-a-blade-that-is-off fails with "waits for the host".
    // Without the fix: in MissilesPast.cs, begin Flies with "return;". Expected then: fallen-target-flies-on fails with "homes on".
    // Without the fix: in ShotTargetSync.cs, HasStruck returns false. Expected then: struck-flies-on fails with "homes again".
    // Without the fix: in ShotTargetSync.cs, Settle, HostsCloudMade and EndCloud, begin with "return;".
    // Expected then: every check fails.
    // Without the fix: in ShotTargetSync.cs, CatchUp, begin with "return;". Expected then: late-ones-catch-up fails with about 100 degrees.
    // Without the fix: in CloudGoesOn, leave out "Most(cloud.Arcana) = 0;". Expected then: only-the-hosts-come fails with some gone out.
    // Without the fix: in CloudGoesOn, leave out the part with _cloudStep. Expected then: cloud-after-refused fails with nothing made.
    [Scenario("missile-cloud")]
    [Scenario("missile-cloud-versus")]
    internal sealed partial class MissileCloudProof : SweepSession, IAutoTestScenario
    {
        private const string Arcana = "SummonHomingMissiles", Scene = "IceBossLevel";
        private const int Slot = 3;
        private const float LimitSec = 30f, MoreAfterSec = 2.7f, SettleSec = 5f; // the cloud lasts 3 s
        private const float RefusedAfterSec = 0.25f; // in play the news takes a round trip; the comparison excuses no long sight of what the host never had
        private const float LeaveAfterSec = 1f;
        private const int More = 3, MoreOnGuest = 6, Leave = 2, CirclePlaces = 6;

        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, int> Seed =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, int>("seedValue");

        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, List<HomingMissile>> Circling =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, List<HomingMissile>>("hmList");

        private static readonly AccessTools.FieldRef<Player.SummonHomingMissilesState, HomingMissile> Made =
            AccessTools.FieldRefAccess<Player.SummonHomingMissilesState, HomingMissile>("currentHM");
        private static readonly AccessTools.FieldRef<HomingMissile, TargetInfo?> Target = AccessTools.FieldRefAccess<HomingMissile, TargetInfo?>("closestTargetInfo");
        private static readonly AccessTools.FieldRef<HomingMissile, bool> Orbits = AccessTools.FieldRefAccess<HomingMissile, bool>("orbitMode");
        private const float StrikeAfterSec = 0.03f, WatchSec = 0.7f; // it flies for 0.5 s

        private const int OneOfTheTest = 88200;
        private const float LookAfterSec = 0.1f, SameLine = 0.3f;
        private static readonly Vector2 Aside = new Vector2(0.5f, 1.5f); // so far from the guest's the host's struck
        private Vector2? _aside;
        private static readonly System.Reflection.MethodInfo Negates = AccessTools.DeclaredMethod(typeof(NegateProjectiles), "OnTriggerEnter2D");
        private const float KeepBackSec = 0.6f, CircleAtSec = 4.3f, MostApart = 40f; // degrees; a missile goes round with 150 a second, and the measured clock may be off a little
        private readonly List<KeyValuePair<float, ShotTarget>> _keptBack = new List<KeyValuePair<float, ShotTarget>>();
        private float? _circle; // of the cloud's last missile, see ShotTargetSync.CircleOf
        private bool _circled;

        private HomingMissile? _one;
        private static readonly AccessTools.FieldRef<HomingMissile, ChaosQuickStopwatch> Clock = AccessTools.FieldRefAccess<HomingMissile, ChaosQuickStopwatch>("homingStopwatch");
        private bool _hasWord, _homesAgain, _struck, _calledEarly, _canTouch;
        private float _oneAt;

        private int _clouds; // on both screens so far
        private float _began = -1f;
        private bool _leave; // guest: still to leave the circle
        private bool _more, _refusedBegan, _refused; // _more: still to be made here
        private int _extra, _removedBefore; // _extra: made here by the test in this round

        public MissileCloudProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal)) { }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            if (EarlierSteps.Except(OneMissile).Any(Test.Wants)) yield return PlayClouds();
            foreach (string one in OneMissile.Where(Test.Wants).ToList()) yield return EachTime(() => one == Struck ? PlayStruck() : PlayCalled());
            yield return EachTime(() => PlayEnds(EndSteps.Where(Test.Wants).ToList()));
            if (LastSteps.Any(Test.Wants)) yield return EachTime(PlayAlone);
        }

        // Those before one another make as many missiles on both screens; the last two make one on the guest alone, and the host's word names one by its number in the cast.
        private static readonly string[] EarlierSteps = { "missing-one-comes", "surplus-one-goes", "only-the-hosts-come", "late-ones-come", "late-ones-catch-up", "refused-cloud", "cloud-after-refused", Struck, Called };
        private const string Struck = "struck-flies-on", Called = "called-early-touches";
        private static readonly string[] OneMissile = { Struck, Called };
        private static readonly string[] LastSteps = { "past-a-blade-that-is-off", "fallen-target-flies-on" };

        public override Func<IEnumerable<string>> StepNames => () => EarlierSteps.Concat(EndSteps).Concat(LastSteps).Where(name => !Versus || name != Called);

        private IEnumerator PlayClouds()
        {
            yield return Round("missing-one-comes", true);
            yield return Round("surplus-one-goes", false);
            yield return Round("only-the-hosts-come", false, "fewer");
            yield return Round("late-ones-come", false, "late");
            float? here = _circle;
            Order("circle");
            yield return Within(LimitSec, () => GuestSays() != "");
            float apart = here != null && float.TryParse(GuestSays(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float there)
                ? Mathf.Abs(Mathf.DeltaAngle(here.Value * Mathf.Rad2Deg, there)) : -1f;
            Check("late-ones-catch-up", apart >= 0f && apart <= MostApart, $"{apart:F0} degrees apart on their circle; guest {GuestSays()}, words kept back for {KeepBackSec} s");

            Order("arm");
            yield return Until("guest-is-armed", LimitSec, () => GuestSays() == "ready");
            Order("refused");
            yield return Within(LimitSec, () => GuestSays().Split(',').Length == 2);
            string[] said = GuestSays().Split(',');
            Check("refused-cloud", said.Length == 2 && said[0] == said[1] && said[0] != "0", GuestSays() + " (made, gone out)");
            yield return Round("cloud-after-refused", true);
        }

        private IEnumerator PlayStruck()
        {
            Order("arm");
            yield return Until("guest-is-armed", LimitSec, () => GuestSays() == "ready" && Cloud(Wizard(Guest)) != null); // each may be the first of its game
            Order("strike");
            yield return Within(LimitSec, () => GuestSays() != "");
            MakeOne();
            yield return null;
            yield return null;
            Strike();
            yield return Within(LimitSec, () => GuestSays().StartsWith("then ", StringComparison.Ordinal));
            Check(Struck, GuestSays() == "then it flies on", GuestSays());
        }

        private IEnumerator PlayCalled()
        {
            // Before the two below: they make a missile on the guest alone, and the host's word names one by its number in the cast (missile-cloud 2026-12-30_06-55-14).
            // In versus the host's touches nobody, see MakeOne, and the guest's would touch the host's wizard.
            if (!Versus)
            {
                Order("arm");
                yield return Until("guest-is-armed", LimitSec, () => GuestSays() == "ready" && Cloud(Wizard(Guest)) != null); // each may be the first of its game
                Order("called");
                yield return Within(LimitSec, () => GuestSays() != "");
                MakeOne();
                yield return null;
                yield return null;
                GoesFor();
                yield return Within(LimitSec, () => GuestSays().StartsWith("then ", StringComparison.Ordinal));
                Check(Called, GuestSays() == "then it can touch", GuestSays());
            }
        }

        private IEnumerator PlayAlone()
        {
            foreach (string one in new[] { "blade", "fallen" })
            {
                Order("arm");
                yield return Until("guest-is-armed", LimitSec, () => GuestSays() == "ready");
                Order(one);
                yield return Within(LimitSec, () => GuestSays().StartsWith("then ", StringComparison.Ordinal));
                Check(one == "blade" ? "past-a-blade-that-is-off" : "fallen-target-flies-on", GuestSays() == (one == "blade" ? "then it strikes" : "then it flies on as the host's"), GuestSays());
            }
        }

        private const string SetsOffHere = "a missile of this screen only sets off";

        // One missile that strikes at once. It goes for the host's wizard, so that no enemy is needed, and touches nobody: its collider is still off.
        // alone: the other screen makes none, and nobody tells it.
        private void MakeOne(bool alone = false)
        {
            var arcana = Cloud(Wizard(Guest))!;
            Vector2 at = arcana.parent.attackOriginTrans.position;
            Diagnostics.SyncRecorder.StepApart(alone ? "a missile of this screen only" : "a missile that the test makes");
            AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "CreateHomingMissile")
                .Invoke(arcana, new object[] { at, Globals.GetCirclePositionVector(CirclePlaces, 0), false });
            _one = Made(arcana);
            if (alone) Diagnostics.SyncRecorder.MadeHere(_one, "a missile of this screen only");
            _hasWord = _homesAgain = false;
        }

        private void Strike()
        {
            GoesFor();
            AccessTools.DeclaredMethod(typeof(HomingMissile), "OnTargetHit").Invoke(_one, new object[] { Wizard(0) });
        }

        private void GoesFor()
        {
            Target(_one!) = Entity.GetTargetInfoFromObject(Wizard(0).gameObject, 0f);
            Orbits(_one!) = false;
            AccessTools.DeclaredMethod(typeof(HomingMissile), "StartHoming").Invoke(_one, null); // the host's tells of it here
        }

        private IEnumerator Round(string name, bool moreHere, string there = "more")
        {
            Order("arm");
            yield return Until("guest-is-armed", LimitSec, () => GuestSays() == "ready" && Cloud(Wizard(Guest)) != null);
            Order("cast", moreHere ? "same" : there);
            yield return Until("guest-casts", LimitSec, () => GuestSays() == "casts");
            Begin(moreHere);
            float until = Time.unscaledTime + SettleSec;
            while (Time.unscaledTime < until)
            {
                Watch();
                yield return null;
            }
            int here = ShotTargetSync.MissilesOf(Guest);
            Order("count");
            yield return Within(LimitSec, () => GuestSays().Split(',').Length == 2);
            var said = GuestSays().Split(',').Select(n => int.TryParse(n, out int value) ? value : -1).ToArray();
            bool same = said.Length == 2 && said[0] - said[1] == here && here > 0;
            bool asMeant = same && (moreHere ? _extra == More && said[1] == 0 : there != "more" ? said[1] == 0 : said[1] > 0);
            Check(name, asMeant, $"{here} on the host, {_extra} of them by the test; guest {GuestSays()} (made, gone out)");
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        private static Player.SummonHomingMissilesState? Cloud(Player wizard) => wizard.assignedSkills[Slot] as Player.SummonHomingMissilesState;

        // As the arcana does it when it goes off as the ultimate; no meter is needed.
        private void Begin(bool more, bool onBoth = true)
        {
            var arcana = Cloud(Wizard(Guest))!;
            // No press of a player, so no dice of its own: the refused cloud is the guest's alone, and after it both circles stood at other angles
            // (missile-cloud-versus 2026-12-30_06-56-57, 42.6 s).
            if (onBoth) AttackDice.Give(arcana, OneOfTheTest - ++_clouds);
            bool before = arcana.isUltimate;
            arcana.isUltimate = true;
            try { AccessTools.Method(typeof(Player.SummonHomingMissilesState), "ExecuteSkill").Invoke(arcana, null); }
            finally { arcana.isUltimate = before; }
            _began = Time.time;
            _more = more;
            _extra = 0;
            _circle = null;
            _circled = false;
            _removedBefore = ShotTargetSync.Removed[Guest];
        }

        // The own wizard has the arcana and stands free.
        private static bool Arm()
        {
            if (Cloud(Own) == null)
            {
                if (!IsFree(Own)) return false;
                var arcana = Own.assignedSkills.Select(s => PlayerConfigSync.ArcanaOf(s)).ToArray();
                Wardrobe.Put(arcana, Slot, new RunArcana { Id = Arcana });
                PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
                PlayerConfigSync.Hurry();
            }
            return IsFree(Own);
        }

        private void Watch()
        {
            var arcana = Cloud(Wizard(Guest));
            PassOn();
            if (arcana != null && !_circled && Time.time - _began >= CircleAtSec)
            {
                _circled = true;
                _circle = ShotTargetSync.CircleOf(Made(arcana));
            }
            if (arcana != null && _leave && Time.time - _began >= LeaveAfterSec)
            {
                _leave = false;
                var circling = Circling(arcana);
                circling.RemoveRange(0, Math.Min(Leave, circling.Count)); // they fly on, but the game counts them no more
            }
            if (arcana == null || !_more || Time.time - _began < MoreAfterSec) return;
            // Before the cloud's end the guest's would take the numbers of the host's last ones, stand elsewhere and stay in their place: no play does that, as
            // a guest's cloud makes none by itself (missile-cloud-versus 2026-12-28_21-55-30, 24.3 s).
            // The word of the ninth was lost on the way and came 0.45 s later than usual: after a fixed time the same happened again (missile-cloud 2026-12-29_00-40-43,
            // 26.2 s). So they wait until the guest knows how many the host's had, and has them.
            if (!Test.IsHostRole && !ShotTargetSync.HasAllOfTheHosts(Guest)) return;
            _more = false;
            var make = AccessTools.DeclaredMethod(typeof(Player.SummonHomingMissilesState), "CreateHomingMissile");
            for (int i = 0; i < (Test.IsHostRole ? More : MoreOnGuest); i++)
            {
                _extra++;
                Vector2 at = arcana.parent.attackOriginTrans.position;
                make.Invoke(arcana, new object[] { at, Globals.GetCirclePositionVector(CirclePlaces, ++Seed(arcana)), true });
            }
        }

        private bool _passesOn;

        private bool KeepsBack(ShotTarget word)
        {
            if (_passesOn) return false;
            _keptBack.Add(new KeyValuePair<float, ShotTarget>(Time.time + KeepBackSec, word));
            return true;
        }

        // Guest: the words that were kept back, once their time is over, in their order.
        private void PassOn()
        {
            _passesOn = true;
            try
            {
                while (_keptBack.Count > 0 && Time.time >= _keptBack[0].Key)
                {
                    ShotTargetSync.HearCloud(_keptBack[0].Value);
                    _keptBack.RemoveAt(0);
                }
            }
            finally { _passesOn = false; }
        }

        private string Counted =>
            $"{ShotTargetSync.MissilesOf(Guest)},{ShotTargetSync.Removed[Guest] - _removedBefore}";

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || Wizard(Guest) == null) return;
            Watch();
            switch (order[1])
            {
                case "arm":
                    if (Arm() && (order[2] != "both" || Cloud(Wizard(0)) != null)) Answer(order, "ready");
                    break;
                case "end":
                    if (isNew)
                    {
                        BeginEnd(order[2], int.Parse(order[3]), int.Parse(order[4]));
                        Answer(order, "made");
                    }
                    WatchEnd();
                    if (_endLived >= 0f) Answer(order, EndText());
                    break;
                case "cast":
                    if (isNew)
                    {
                        Begin(order[2] == "more");
                        _leave = order[2] == "fewer";
                        ShotTargetSync.KeepsBack = order[2] == "late" ? KeepsBack : (Predicate<ShotTarget>?)null;
                    }
                    Answer(order, "casts");
                    break;
                case "count": Answer(order, Counted); break;
                case "circle": Answer(order, _circle is float circle ? (circle * Mathf.Rad2Deg).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "circles no more"); break;
                case "strike":
                    if (isNew)
                    {
                        MakeOne();
                        _struck = false;
                        _oneAt = Time.time;
                    }
                    if (!_struck && Time.time - _oneAt >= StrikeAfterSec)
                    {
                        Strike();
                        _struck = true;
                        Answer(order, "struck");
                    }
                    if (_struck && _one != null)
                    {
                        _hasWord |= ShotTargetSync.HasWord(_one);
                        _homesAgain |= ShotTargetSync.HomesNow(_one);
                    }
                    if (Time.time - _oneAt > WatchSec) Answer(order, _homesAgain ? "then it homes again" : _hasWord ? "then it flies on" : "then no word came while it flew");
                    break;
                case "blade":
                    if (!isNew) break;
                    MakeOne(alone: true);
                    AttackDice.Renumber(_one!, OneOfTheTest + int.Parse(order[0]));
                    var stone = UnityEngine.Object.Instantiate(BoulderShield.Prefab.transform.Find("NegateProjectiles").gameObject, _one!.transform.position, Quaternion.identity);
                    var blade = stone.GetComponent<NegateProjectiles>();
                    bool off = !blade.enabled;
                    Negates.Invoke(blade, new object[] { _one.GetComponentsInChildren<Collider2D>(true).First(c => c.transform.parent == _one.transform, "the missile's own collider") });
                    UnityEngine.Object.Destroy(stone);
                    Answer(order, !off ? "then its blade is on, so this shows nothing" : ShotsMeet.IsHeldBack(_one) ? "then it waits for the host" : "then it strikes");
                    break;
                case "fallen":
                    if (isNew)
                    {
                        MakeOne(alone: true);
                        AttackDice.Renumber(_one!, OneOfTheTest + int.Parse(order[0]));
                        _oneAt = Time.time;
                        _struck = false;
                    }
                    if (!_struck && Time.time - _oneAt >= StrikeAfterSec)
                    {
                        _struck = true;
                        // It sets off with its smoke and sound, and the word of the flight past somebody shows its blast: here only, as the missile itself (2027-01-01_19-03-54, 16.8 s).
                        Diagnostics.SyncRecorder.StepApart(SetsOffHere, more: "cos/SmokeEmitter,snd/HomingMissile,cos/FireExplosion");
                        GoesFor();
                        Vector2 there = (Vector2)_one!.transform.position + Aside;
                        bool about = MissilesPast.Show(new Rebound { Flight = OneOfTheTest + int.Parse(order[0]), Nth = 1, Target = Rebound.Nobody, X = there.x, Y = there.y, Way = Heading.Of(1f, 0f) });
                        Target(_one) = null;
                        _aside = about ? there : (Vector2?)null;
                        _oneAt = Time.time;
                        break;
                    }
                    if (!_struck || Time.time - _oneAt < LookAfterSec) break;
                    Diagnostics.SyncRecorder.StepOver(SetsOffHere);
                    if (_aside == null) Answer(order, "then the word is about nobody");
                    else if (_one == null || !_one.gameObject.activeInHierarchy) Answer(order, "then it is over too soon");
                    else if (ShotTargetSync.HomesNow(_one)) Answer(order, "then it homes on");
                    else Answer(order, Mathf.Abs(_one.transform.position.y - _aside.Value.y) < SameLine && _one.moveVector.x > 0.99f ? "then it flies on as the host's" : $"then it flies elsewhere, {(Vector2)_one.transform.position - _aside.Value} from there");
                    break;
                case "called":
                    if (isNew)
                    {
                        MakeOne();
                        _oneAt = Time.time;
                        _calledEarly = _canTouch = false;
                        Answer(order, "made");
                    }
                    if (_one != null && !_calledEarly)
                    {
                        _calledEarly = ShotTargetSync.HomesNow(_one);
                        if (_calledEarly) _canTouch = _one.attackBox.collider.enabled;
                        else Clock(_one).IsRunning = true; // begins again in each frame, so that the word is sooner
                    }
                    if (Time.time - _oneAt > WatchSec) Answer(order, !_calledEarly ? "then no word came before its own clock" : _canTouch ? "then it can touch" : "then it touches nobody");
                    break;
                case "refused":
                    if (isNew) _refused = _refusedBegan = false;
                    // The clouds of this test have no press, so all have one name, and a refused one takes along what still flies of the one before. The game bursts that as a cloud
                    // begins, but on guests a missile ends with the host's (MissilesPast), and the host has no cloud here: 7 made, 9 gone out (missile-cloud 2026-12-30_20-05-34, 37.0 s).
                    if (!_refusedBegan)
                    {
                        if (SceneThings.All<HomingMissile>().Any(one => one.gameObject.activeInHierarchy)) break;
                        _refusedBegan = true;
                        Begin(false, onBoth: false);
                    }
                    float since = Time.time - _began;
                    if (!_refused && since > RefusedAfterSec)
                    {
                        _refused = true;
                        ShotTargetSync.EndCloud(Guest, AttackDice.LastCast(Guest, Slot));
                    }
                    if (since > SettleSec) Answer(order, Counted);
                    break;
            }
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
