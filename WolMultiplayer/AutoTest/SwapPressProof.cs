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
    // swap-press          in the hub
    // swap-press-versus   in the arena
    // A player swaps an arcana for the spare one, as the equipment panel does it, and presses its button at once. Each wizard does it six times.
    //   swapped-host, swapped-guest   both screens show the new arcana, once, and never the old one.
    //                    Without the fix (PlayerConfigSync.PutOn: begin with "return;") most of them are the old one on the other screen,
    //                    which learned of the swap up to a quarter of a second later.
    //   late-host, late-guest         the same, but the news of the swap comes 0.2 s late on the other screen, as when its message was lost, and so after the press.
    //                    Without the fix (NetManager.FlushRemoteInput: leave out the line with WaitsForLoadout) all of them are the old one there.
    //   held-host, held-guest         the arcana is swapped in the last part of its cast with the button still down: the new one goes off by the same press, and the button goes up at once.
    //                    On the other screen the first cast is a little behind, so that the button goes up there before the second one can begin. By itself that was so in one try of eight.
    //                    Without the fix (PlayerStateSync.ButtonOfCast: return CastingSlot(slot) at once) the other screen shows the second cast 0.4 s late: only the comparison is red
    //                    then (17 rows, 2026-12-31_18-38-32), not the step itself.
    //   struck-host, struck-guest     the arcana is swapped in the very frame in which its cast begins, before the press is sent: every screen shows the old one, once.
    //                    Without the fix (PlayerConfigSync.NumberForPress: "=> NumberNow();", and LoadoutTurn.Comes: "return true;") all of them are the new one on the other screen.
    //   let-go-host, let-go-guest     the arcana is swapped in the middle of its cast and the button goes up just before the cast could be cut short, while the copy's could be already:
    //                    nobody casts the new one. Without the fix (HeldCasts.IsOpen: "made > 0 ? false :") the copy does.
    //   through-host, through-guest   a Fireball's button stays down through that other cast and goes up just before its end in the same way: no second Fireball. Without the fix: as let-go.
    // And of the same casts, the slams of an ordinary Wind Slam and, in the hub, the ice of Frost Fan:
    //   slams-lie-alike  every slam of the four parts above lies on both screens at the same place.
    //                    Without the fix (WizardFlights.Goes and Covers: "=> false;") some lie two to five units apart.
    //   dummies-freeze   with each cast the same practice dummies freeze on both screens.
    //                    Without the fix (TrainingDummies.Shared = false) others do, for each screen has its own, and they lie elsewhere after the first blows.
    // Before them, in the hub:
    //   meter-waits      what the game asks when a blow has landed on something that takes it on every screen (a thing of a room; the practice dummy stands in) fills the signature meter at once on the host, and on the guest only when the host's number comes.
    //                    Without the fix (OwnActionPrediction.AfterFilling: "return;") the guest's fills too, and a nearly full one is ready there alone.
    //   dummies-lie-alike  a dummy that the host's wizard has thrown lies at the same place on both screens a second later, and all are in the same states.
    //   dummies-go-home    then it is at home again on both, and over it was the same number for all the damage. A dummy that a guest strikes takes nothing by the
    //                    guest's own word. Without the fix (TrainingDummies.Shared = false) the guest's never left its place and showed no number, or its own.
    //   dummies-jump-home  the host puts one 5 units aside, sends it home and hits it in the same frame, so that no message shows it at home: the guest's jumps there all the same.
    //                    Without the fix (DummyWay.IsHitThere: "=> false;") the guest's slides the whole way.
    // And in both:
    //   relics-wait      the same for the relics that change the meter at a heal, a blow taken, a parry and a stopped shot, each as the game calls it.
    //                    Without the fix (MeterFills.After: begin with "return;") all five change the guest's too.
    //   relics-arrive    a heal that such a relic answers on the host alone is in the guest's meter a moment later: by the host's number.
    [Scenario("swap-press")]
    [Scenario("swap-press-versus")]
    internal sealed class SwapPressProof : SweepSession, IAutoTestScenario
    {
        private const int Slot = 2, Times = 6;
        private const float PressAfterSec = 0.05f, TapSec = 0.1f, ReadySec = 10f, ShownSec = 1.2f, LateSec = 0.2f; // below PressQueue.LoadoutMs
        private static readonly RunArcana[] Both = { new RunArcana { Id = "UseWindSlam" }, new RunArcana { Id = "UseFrostFan" } };
        private static readonly RunArcana[] Held = { new RunArcana { Id = "UseChaosSwordStorm" }, new RunArcana { Id = "ShootFireball" } };
        private const string HoldArm = "hold-arm", HoldGo = "hold-go";
        private const int HeldTimes = 4;
        private const string EmptyRoom = "IceBossLevel";
        private const string AtItsCast = "2"; // order[4]
        private bool _swapsAtCast, _tooLate;
        private int _beganFrame;
        private const float HeldLongestSec = 1.5f, HeldShownSec = 2.5f;
        private bool _holding, _swapped, _behind;
        private const string LetGo = "3", Through = "4"; // order[4]
        private const int FireSlot = 3, LeastTested = 2;
        private const float SwapAt = 0.3f, LetGoAt = 0.42f; // of the storm's picture: it strikes at 0.2 and can be cut short from 0.55 on, 0.3 s after it began. The copy may wait 0.1 s
        private const string Asked = "asked", LetGoLate = "late";
        private string _early = "";   // LetGo or Through while such a lap goes on
        private bool _up, _upLate;    // the button that is held went up; not before the storm could be cut short
        private float _threshold; // of the storm in _cutShort
        private int _kept;
        private const float BehindSpeed = 0.8f; // the storm lets the next cast begin after 0.3 s: 0.07 s later there. The button is kept down for 0.25 s (PressQueue.OwedMs)
        private static SwapPressProof? _running;

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("SwapPress", true, 0);
        private readonly List<string> _casts = new List<string>(); // of these two since "arm", on this screen
        private const float SamePlace = 0.5f; // the flight is six units long
        private readonly List<Vector2> _slams = new List<Vector2>();
        private const string Meter = "meter", Relics = "relics", Arrive = "arrive";
        private string _changed = ""; // how much each of five relics changed this screen's own meter at once
        private string _filled = ""; // how much one blow put into this screen's own meter at once
        private const string Throw = "throw", Look = "look";
        private const float ThrownSec = 1f, HomeSec = 4f, LeastWay = 0.3f; // it goes home 2.5 s after the last blow
        private readonly List<string> _totals = new List<string>(); // the numbers over dummies that went home, on this screen
        private readonly List<string> _ice = new List<string>();    // the dummies frozen since "arm", on this screen, by their homes
        private int _caster, _old;
        private bool _going, _pressed, _done;
        private float _swappedAt, _releaseAt;
        private bool _armed, _late, _letIn; // the news of loadouts is held back
        private readonly List<KeyValuePair<float, byte[]>> _held = new List<KeyValuePair<float, byte[]>>();

        public SwapPressProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            GuestClaims.BelieveAll = true; // the guest gives itself other arcana
            InputCapture.SetScriptedProvider(Poll);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.BaseOnEnter)), postfix: new HarmonyMethod(typeof(SwapPressProof), nameof(Begins)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWindSlam), nameof(Player.UseWindSlam.CreateWindSlam)), postfix: new HarmonyMethod(typeof(SwapPressProof), nameof(Slams)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FrozenOverlay), nameof(FrozenOverlay.Freeze)), postfix: new HarmonyMethod(typeof(SwapPressProof), nameof(Freezes)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(OverheadNumberPool), nameof(OverheadNumberPool.DisplayOverheadNumber)), postfix: new HarmonyMethod(typeof(SwapPressProof), nameof(NumberShown)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(PlayerConfigSync), nameof(PlayerConfigSync.OnReceived)), prefix: new HarmonyMethod(typeof(SwapPressProof), nameof(HoldBack)));
        }

        private static bool HoldBack(byte[] data)
        {
            if (_running is not { _late: true, _letIn: false } test) return true;
            test._held.Add(new KeyValuePair<float, byte[]>(Time.unscaledTime + LateSec, data));
            return false;
        }

        private void LetIn(float now)
        {
            _letIn = true;
            try
            {
                while (_held.Count > 0 && (!_late || now >= _held[0].Key))
                {
                    var data = _held[0].Value;
                    _held.RemoveAt(0);
                    PlayerConfigSync.OnReceived(data);
                }
            }
            finally { _letIn = false; }
        }

        private static void Begins(Player.SkillState __instance)
        {
            if (_running is { } test && __instance.parent != null && __instance.parent.playerID == test._caster && (Both.Any(a => a.Id == __instance.skillID) || Held.Any(a => a.Id == __instance.skillID)))
            {
                test._casts.Add(__instance.skillID);
                test._beganFrame = Time.frameCount;
            }
        }

        private static void Slams(Player.UseWindSlam __instance, Vector2 __0)
        {
            if (_running is { } test && __instance.parent != null && __instance.parent.playerID == test._caster) test._slams.Add(__0);
        }

        private static void Freezes(Transform __0)
        {
            // Ice that is made only to break, because the host's breaks, is no freeze: the host never froze that dummy anew.
            if (EnemyRecovers.OnlyBreaking || _running is not { } test || __0 == null || !(__0.GetComponentInParent<TrainingDummy>() is TrainingDummy dummy)) return;
            string home = Text(new Vector2[] { dummy.myOrigin });
            if (!test._ice.Contains(home)) test._ice.Add(home);
        }

        // __5: over whom, __6: how large; only that of one that goes home is so large.
        private static void NumberShown(string __0, Transform __5, float __6)
        {
            if (_running is { } test && __6 == 2f && __5 != null && __5.GetComponent<TrainingDummy>() != null) test._totals.Add(__0);
        }

        private static List<TrainingDummy> Dummies =>
            SceneThings.All<TrainingDummy>().OrderBy(d => d.myOrigin.x).ThenBy(d => d.myOrigin.y).ToList();

        // Of each its home, its place and its state.
        private static string Lie => string.Join(";", Dummies.Select(d => Text(new Vector2[] { d.myOrigin, d.transform.position }) + " " + d.fsm.currentStateName).ToArray());

        private static bool LieAlike(string here, string there)
        {
            string[] ours = here.Split(';'), theirs = there.Split(';');
            return here != "" && ours.Length == theirs.Length && !ours.Where((one, n) =>
            {
                string[] a = one.Split(' '), b = theirs[n].Split(' ');
                return b.Length != 3 || a[0] != b[0] || a[2] != b[2] || Vector2.Distance(Read(a[1]), Read(b[1])) > DummyApart;
            }).Any();
        }

        private const float DummyApart = 0.1f;

        private static bool AllHome => Dummies.TrueForAll(d => Vector2.Distance(d.transform.position, d.myOrigin) <= DummyApart);

        private IEnumerator ThrowOne()
        {
            Order(Throw, "0", "0", "0");
            yield return Within(ReadySec, () => _thrown != null && GuestSays() != "");
            yield return Wait(ThrownSec);
            float way = _thrown == null ? 0f : Vector2.Distance(_thrown.transform.position, _thrown.myOrigin);
            foreach (string check in new[] { "dummies-lie-alike", "dummies-go-home" })
            {
                bool home = check == "dummies-go-home";
                if (home) yield return Wait(HomeSec);
                Order(Look, "0", "0", "0");
                yield return Within(ReadySec, () => GuestSays() != "");
                string[] there = GuestSays().Split('#'); // how all lie, the numbers of those that went home
                string here = Lie, totals = string.Join(" ", _totals.ToArray());
                bool alike = there.Length == 2 && LieAlike(here, there[0]) && there[1] == totals;
                Check(check, alike && way > LeastWay && (!home || AllHome && totals != ""),
                    $"thrown {way:F2} far; host: {here}, numbers [{totals}]; guest: {string.Join(", numbers ", there)}");
            }
        }

        private const string Watch = "watch", HitHome = "hit-home";
        private const float Aside = 5f, OneStep = 0.8f, SettledSec = 0.6f;
        private float _longest; // step of that dummy in one frame, on this screen
        private Vector2? _lay;

        private static TrainingDummy? First => Dummies.Find(d => !(d is BossDummy) && !TrainingDummies.IsOwn(d));

        private IEnumerator HitAsItGoesHome()
        {
            const string Name = "dummies-jump-home";
            var dummy = First;
            if (dummy == null) { Test.Fail(Name, "no practice dummy"); yield break; }
            EnemyPlaces.Put(dummy, (Vector2)dummy.myOrigin + Aside * Vector2.right);
            yield return Wait(SettledSec);
            Order(Watch, "0", "0", "0");
            yield return Within(ReadySec, () => GuestSays() != "");
            float way = Vector2.Distance(dummy.transform.position, dummy.myOrigin);
            dummy.Reset(true);
            ThrowNow(Own);
            // As far as such a blow throws it before the next message, whatever the frames are like.
            dummy.transform.position += Vector3.up;
            yield return Wait(SettledSec);
            Order(HitHome, "0", "0", "0");
            yield return Within(ReadySec, () => GuestSays() != "");
            bool said = float.TryParse(GuestSays(), NumberStyles.Float, CultureInfo.InvariantCulture, out float longest);
            Check(Name, said && way > OneStep * Aside && longest >= OneStep * way, $"it lay {way:F2} aside; the longest step of the guest's in one frame: {GuestSays()}");
            yield return Wait(HomeSec);
        }

        private void WatchIt()
        {
            if (!(First is TrainingDummy dummy)) return;
            Vector2 here = dummy.transform.position;
            if (_lay is Vector2 lay) _longest = Mathf.Max(_longest, Vector2.Distance(lay, here));
            _lay = here;
        }

        private TrainingDummy? _thrown; // host

        // Not the one for whom blows are counted: a boss is hardly thrown.
        private static TrainingDummy? ThrowNow(Player by)
        {
            var dummy = First;
            if (dummy == null) return null;
            dummy.health.TakeDamage(new AttackInfo
            {
                entity = by, skillCategory = by.skillCategory, skillID = Throw, attackInfoKey = Throw, damage = 40, canHitStun = true, knockbackMultiplier = 10f,
                knockbackVector = 10f * Vector2.up, attackerPosition = (Vector2)dummy.transform.position + Vector2.down,
            }, by);
            return dummy;
        }

        private static readonly string[] Kinds = { "swapped-", "late-", "struck-", "let-go-", "through-", "held-" };

        public override Func<IEnumerable<string>> StepNames => () => Kinds.SelectMany(kind => new[] { 0, Guest }.Select(caster => kind + NameOf(caster)));

        protected override IEnumerator Play()
        {
            string places = "", ices = "";
            int slams = 0, iceHere = 0;
            bool alike = true, iceAlike = true;
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            yield return Until("wizards-free", 30f, () => AllFree);
            if (!Test.OnlySome) yield return MeterAndDummies();
            foreach (int caster in new[] { 0, Guest }) yield return Only("swapped-" + NameOf(caster), () => Swapped(false, caster));
            foreach (int caster in new[] { 0, Guest }) yield return Only("late-" + NameOf(caster), () => Swapped(true, caster));
            foreach (int caster in new[] { 0, Guest }) yield return Only("struck-" + NameOf(caster), () => Struck(caster));
            foreach (int caster in new[] { 0, Guest }) yield return Only("let-go-" + NameOf(caster), () => LetGoEarly(LetGo, caster));
            foreach (int caster in new[] { 0, Guest }) yield return Only("through-" + NameOf(caster), () => LetGoEarly(Through, caster));
            // Not among the dummies: one that the storm of the try before had thrown came home into the way of the ball, and the ball that is behind on purpose was 1.6 units shorter
            // when it met it (2026-12-31_17-32-01, 45.9 s).
            if (!Versus && new[] { 0, Guest }.Any(caster => Test.Wants("held-" + NameOf(caster))))
            {
                yield return Load(EmptyRoom);
                yield return Until("wizards-free-again", 30f, () => AllFree);
            }
            foreach (int caster in new[] { 0, Guest }) yield return Only("held-" + NameOf(caster), () => HeldOn(caster));
            if (Test.OnlySome) yield break;
            Check("slams-lie-alike", slams > 0 && alike, "host and guest: " + places);
            if (!Versus) Check("dummies-freeze", iceHere > 0 && iceAlike, "host and guest: " + (ices == "" ? "none, proves nothing" : ices));

            IEnumerator Swapped(bool late, int caster)
            {
                string all = "";
                bool good = true;
                for (int time = 0; time < Times; time++)
                {
                    int old = time % 2;
                    string[] what = { caster.ToString(CultureInfo.InvariantCulture), old.ToString(CultureInfo.InvariantCulture), late ? "1" : "0" };
                    Order("arm", what);
                    yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
                    bool ready = HostSays("ready") && GuestSays() == "ready";
                    Order("go", what);
                    yield return Wait(ShownSec);
                    string[] there = GuestSays().Split(';'); // what it cast, its slams, dummies in ice
                    string host = Shown, guest = there[0], wanted = Both[1 - old].Id;
                    var slamsThere = there.Length < 3 || there[1] == "" ? new Vector2[0] : there[1].Split(' ').Select(Read).ToArray();
                    if (_slams.Count > 0 || slamsThere.Length > 0)
                    {
                        slams += _slams.Count;
                        alike &= slamsThere.Length == _slams.Count && !slamsThere.Where((at, n) => Vector2.Distance(at, _slams[n]) > SamePlace).Any();
                        places += $"{NameOf(caster)} [{Text(_slams)}] and [{Text(slamsThere)}]; ";
                    }
                    string ice = Ice, iceThere = there.Length < 3 ? "?" : there[2];
                    iceHere += _ice.Count;
                    iceAlike &= ice == iceThere;
                    if (ice != "" || iceThere != "") ices += $"[{ice}] and [{iceThere}]; ";
                    good &= ready && host == wanted && guest == wanted;
                    all += $"{(ready ? "" : "not ready, ")}{Both[old].Id} to {wanted}: host {host}, guest {guest}; ";
                }
                string check = (late ? "late-" : "swapped-") + NameOf(caster);
                Check(check, good, all);
            }

            IEnumerator Struck(int caster)
            {
                string all = "";
                bool good = true;
                for (int time = 0; time < Times; time++)
                {
                    int old = time % 2;
                    string[] what = { caster.ToString(CultureInfo.InvariantCulture), old.ToString(CultureInfo.InvariantCulture), AtItsCast };
                    Order("arm", what);
                    yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
                    bool ready = HostSays("ready") && GuestSays() == "ready";
                    Order("go", what);
                    yield return Wait(ShownSec);
                    string host = Shown, guest = GuestSays().Split(';')[0], wanted = Both[old].Id;
                    good &= ready && host == wanted && guest == wanted;
                    all += $"{(ready ? "" : "not ready, ")}{wanted}, swapped as it began: host {host}, guest {guest}; ";
                }
                Check("struck-" + NameOf(caster), good, all);
            }

            // A lap counts if the player let go in time and the copy asked for the button before it heard of that.
            IEnumerator LetGoEarly(string how, int caster)
            {
                string all = "", wanted = how == LetGo ? Held[0].Id : Held[1].Id + "+" + Held[0].Id;
                bool good = true;
                int tested = 0;
                for (int time = 0; time < 2 * HeldTimes && tested < HeldTimes; time++)
                {
                    string[] what = { caster.ToString(CultureInfo.InvariantCulture), "0", how };
                    Order(HoldArm, what);
                    yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
                    bool ready = HostSays("ready") && GuestSays() == "ready";
                    Order(HoldGo, what);
                    yield return Wait(HeldShownSec);
                    string[] there = GuestSays().Split(';'); // what it cast, and Asked or LetGoLate
                    string host = Shown, guest = there[0], hostNote = EarlyNote, guestNote = there.Length > 1 ? there[1] : "?";
                    string player = caster == 0 ? host : guest, copy = caster == 0 ? guest : host;
                    bool counts = ready && (caster == 0 ? hostNote : guestNote) != LetGoLate && player == wanted && ((caster == 0 ? guestNote : hostNote) == Asked || copy != wanted);
                    if (counts) tested++;
                    good &= !counts || copy == wanted;
                    all += $"{(ready ? "" : "not ready, ")}{(counts ? "" : "does not count: ")}host {host} {hostNote}, guest {guest} {guestNote}; ";
                }
                Check((how == LetGo ? "let-go-" : "through-") + NameOf(caster), good && tested >= LeastTested, (tested < LeastTested ? "nothing was tested: " : "") + all);
            }

            IEnumerator HeldOn(int caster)
            {
                string all = "", wanted = Held[0].Id + "+" + Held[1].Id;
                bool good = true;
                for (int time = 0; time < HeldTimes; time++)
                {
                    string[] what = { caster.ToString(CultureInfo.InvariantCulture), "0", "0" };
                    Order(HoldArm, what);
                    yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
                    bool ready = HostSays("ready") && GuestSays() == "ready";
                    Order(HoldGo, what);
                    yield return Wait(HeldShownSec);
                    string host = Shown, guest = GuestSays();
                    good &= ready && host == wanted && guest == wanted;
                    all += $"{(ready ? "" : "not ready, ")}host {host}, guest {guest}; ";
                }
                Check("held-" + NameOf(caster), good, all);
            }
        }

        private IEnumerator MeterAndDummies()
        {
            if (!Versus)
            {
                Order(Meter, "0", "0", "0");
                yield return Within(ReadySec, () => _filled != "" && GuestSays() != "");
                Check("meter-waits", _filled == "10" && GuestSays() == "0", $"filled by one blow in its own frame: host {_filled}, guest {GuestSays()}");
            }
            if (!Versus) yield return ThrowOne();
            // The word and the place come in one frame every third time or so, and the guest reads the places first (TrainingDummies.Show): both ways should come up.
            for (int i = 0; i < 4 && !Versus; i++) yield return HitAsItGoesHome();
            Order(Relics, "0", "0", "0");
            yield return Within(ReadySec, () => _changed != "" && GuestSays() != "");
            Check("relics-wait", _changed == AllFive && GuestSays() == NoneOfFive, $"heal, blow, blow that empties, parry, stopped shot: host {_changed}, guest {GuestSays()}");
            Order(Arrive, "0", "0", "0");
            yield return Within(ReadySec, () => Arrived());
            Check("relics-arrive", Arrived(), $"the guest's meter: host {Wizard(Guest).OverdriveProgress:F0}, guest {GuestSays()}");
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        private static string Text(IEnumerable<Vector2> places) =>
            string.Join(" ", places.Select(p => p.x.ToString("0.##", CultureInfo.InvariantCulture) + "," + p.y.ToString("0.##", CultureInfo.InvariantCulture)).ToArray());

        private static Vector2 Read(string place)
        {
            var n = place.Split(',').Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            return new Vector2(n[0], n[1]);
        }

        // All is said as it goes along.
        protected override void Judge(bool isHost) => _going = false;

        // "": there is no dummy yet, or the meter is too full to tell.
        private static string FilledByABlow(Player by)
        {
            const int Damage = 40; // a quarter of it goes into the meter
            var dummy = SceneThings.One<TrainingDummy>();
            float before = by.OverdriveProgress;
            if (dummy == null || by.overdriveReady || before > 100f - Damage) return "";
            // Not a blow: a guest's dummy takes none by the guest's word. Things of a room do, and this is what the game asks then.
            dummy.health.HandleOverdriveProgress(new AttackInfo
            {
                entity = by, skillCategory = by.skillCategory, skillID = Meter, attackInfoKey = Meter, damage = Damage, attackerPosition = by.transform.position, time = Time.time,
            });
            return Mathf.RoundToInt(by.OverdriveProgress - before).ToString(CultureInfo.InvariantCulture);
        }

        private const float Half = 50f, Heal = 20f, AsFull = 5f;
        private const string AllFive = "20 10 -10 25 15", NoneOfFive = "0 0 0 0 0";

        // "": the meter is ready or the wizard parries just now.
        private static string ChangedByRelics(Player by)
        {
            if (by.overdriveReady || !IsFree(by)) return "";
            var blow = new AttackInfo { damage = 10 };
            float before = by.OverdriveProgress;
            string[] changes =
            {
                Change<HealOverdriveItem>(by, relic => relic.OnHealEvent((int)Heal, 0)), Change<OverdriveOnTakeDamage>(by, relic => relic.OnTakeDamageActual(blow, null)),
                Change<OverdriveUpEmptyOnHurt>(by, relic => relic.OnTakeDamageActual(blow, null)), Change<ParrySidestep>(by, relic => relic.OnParry(blow, Vector2.zero)),
                Change<BuffOnProjectileNegate>(by, relic => relic.AddSignatureCharge(0)),
            };
            by.OverdriveProgress = before;
            return string.Join(" ", changes);
        }

        // The wizard never wears the relic: only its answer is called.
        private static string Change<T>(Player by, Action<T> answer) where T : Item, new()
        {
            by.OverdriveProgress = Half;
            answer(new T { parentEntity = by, parentPlayer = by });
            return Mathf.RoundToInt(by.OverdriveProgress - Half).ToString(CultureInfo.InvariantCulture);
        }

        private bool Arrived() =>
            float.TryParse(GuestSays(), NumberStyles.Float, CultureInfo.InvariantCulture, out float there)
            && there > Half && Mathf.Abs(there - Wizard(Guest).OverdriveProgress) <= AsFull;

        private string Ice => string.Join(" ", _ice.OrderBy(home => home, StringComparer.Ordinal).ToArray());

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        private string Shown => (_casts.Count == 0 ? "nothing" : string.Join("+", _casts.ToArray())) + (_tooLate ? " (swapped in a later frame, proves nothing)" : "");

        // order: number, stage, slot of the caster, which of the two it has at first, whether the news of the swap comes late
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            if (order[1] == Meter)
            {
                if (_filled == "") _filled = FilledByABlow(Own);
                if (_filled != "") Answer(order, _filled);
                return;
            }
            if (order[1] == Throw)
            {
                if (isNew && Test.IsHostRole) _thrown = ThrowNow(Own);
                Answer(order, "seen");
                return;
            }
            if (order[1] == Watch || order[1] == HitHome)
            {
                if (isNew && order[1] == Watch)
                {
                    _longest = 0f;
                    _lay = null;
                }
                WatchIt();
                if (isNew) Answer(order, order[1] == Watch ? "watches" : _longest.ToString("F2", CultureInfo.InvariantCulture));
                return;
            }
            if (order[1] == Look)
            {
                if (isNew) Answer(order, Lie + "#" + string.Join(" ", _totals.ToArray()));
                return;
            }
            if (order[1] == Relics)
            {
                if (_changed == "") _changed = ChangedByRelics(Own);
                if (_changed != "") Answer(order, _changed);
                return;
            }
            if (order[1] == Arrive)
            {
                if (isNew && Test.IsHostRole) Change<HealOverdriveItem>(Wizard(Guest), relic => relic.OnHealEvent((int)Heal, 0));
                Answer(order, Own.OverdriveProgress.ToString("F1", CultureInfo.InvariantCulture));
                return;
            }
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            _caster = int.Parse(order[2], CultureInfo.InvariantCulture);
            _old = int.Parse(order[3], CultureInfo.InvariantCulture);
            bool own = _caster == InputCapture.LocalSlot;
            if (isNew && order[1] == "arm") _armed = false;
            if (order[1] == HoldArm || order[1] == HoldGo)
            {
                _late = false;
                LetIn(now);
                if (order[4] == LetGo || order[4] == Through) HoldEarly(order, isNew, own, now);
                else Hold(order, isNew, own, now);
                return;
            }
            _late = order[4] == "1" && !own && (_armed || order[1] == "go"); // before "go": the news of the swap can be here first
            LetIn(now);
            var wizard = Wizard(_caster);
            if (order[1] == "arm")
            {
                _going = _swapsAtCast = _tooLate = false;
                if (isNew && own) Equip();
                _casts.Clear();
                _slams.Clear();
                _ice.Clear();
                if (!AllFree || !PlayerConfigSync.Is(wizard.assignedSkills[Slot], Both[_old]) || !PlayerConfigSync.Is(wizard.stockSkill, Both[1 - _old])) return;
                wizard.cooldownManager.ResetCooldowns();
                _armed = true;
                Answer(order, "ready");
                return;
            }
            if (isNew && own)
            {
                _swapsAtCast = order[4] == AtItsCast;
                if (!_swapsAtCast) Swap(wizard);
                _pressed = _done = false;
                _swappedAt = now;
                _going = true;
            }
            if (own && _swapsAtCast && _casts.Count > 0)
            {
                _swapsAtCast = false;
                _tooLate = Time.frameCount != _beganFrame;
                Swap(wizard);
            }
            Answer(order, $"{Shown};{Text(_slams)};{Ice}");
        }

        // As EquipMenu.HandleQuickSwap.
        private void Swap(Player wizard)
        {
            wizard.stockSkill = wizard.assignedSkills[Slot];
            wizard.AssignSkillSlot(Slot, Both[1 - _old].Id, false, false);
        }

        private string EarlyNote => _upLate ? LetGoLate : HeldCasts.Kept > _kept ? Asked : "";

        private void HoldEarly(string[] order, bool isNew, bool own, float now)
        {
            var wizard = Wizard(_caster);
            bool through = order[4] == Through;
            if (order[1] == HoldArm)
            {
                _going = _holding = false;
                _early = "";
                if (isNew && own) Equip(Held[0], through ? Both[0] : Held[1], through);
                _casts.Clear();
                if (!AllFree || !PlayerConfigSync.Is(wizard.assignedSkills[Slot], Held[0]) || !PlayerConfigSync.Is(through ? wizard.assignedSkills[FireSlot] : wizard.stockSkill, Held[1])) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (isNew)
            {
                _early = order[4];
                _pressed = _done = _swapped = _up = _upLate = false;
                _going = own;
                _swappedAt = now;
                _kept = HeldCasts.Kept;
            }
            var storm = wizard.fsm.currentState as Player.UseChaosSwordStorm;
            if (storm != null && !_up)
            {
                float at = Chaos.AnimatorExtensions.AnimationExtension.GetAnimTime(wizard.anim);
                if (!_swapped && storm.skillExecuted && at >= SwapAt && (own || through || PlayerConfigSync.Is(wizard.assignedSkills[Slot], Held[1])))
                {
                    _swapped = true;
                    if (through) wizard.cooldownManager.ResetCooldowns(); // the Fireball could go off again
                    else if (own)
                    {
                        wizard.stockSkill = wizard.assignedSkills[Slot];
                        wizard.AssignSkillSlot(Slot, Held[1].Id, false, false);
                        PlayerConfigSync.Hurry();
                    }
                    if (!own)
                    {
                        Diagnostics.SyncRecorder.StepApart("the storm of the copy can be cut short sooner, on this screen only");
                        _cutShort = storm;
                        _threshold = storm.cancelThreshold;
                        storm.cancelThreshold = 0f;
                    }
                }
                if (own && _swapped && at >= LetGoAt)
                {
                    _up = true;
                    _upLate = at >= storm.cancelThreshold;
                }
            }
            if (_cutShort != null && !ReferenceEquals(wizard.fsm.currentState, _cutShort))
            {
                _cutShort.cancelThreshold = _threshold;
                _cutShort = null;
            }
            Answer(order, Shown + ";" + EarlyNote);
        }

        private Player.UseChaosSwordStorm? _cutShort; // the copy's, which can be cut short from its strike on

        private void Hold(string[] order, bool isNew, bool own, float now)
        {
            _early = "";
            var wizard = Wizard(_caster);
            if (order[1] == HoldArm)
            {
                _going = _holding = false;
                if (isNew && own) Equip(Held[0], Held[1]);
                _casts.Clear();
                if (!AllFree || !PlayerConfigSync.Is(wizard.assignedSkills[Slot], Held[0]) || !PlayerConfigSync.Is(wizard.stockSkill, Held[1])) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (isNew && own)
            {
                _pressed = _done = _swapped = false;
                _holding = _going = true;
                _swappedAt = now;
            }
            if (!own) FallBehind(wizard);
            // In the part of the cast in which the game takes every button that is down.
            if (own && !_swapped && wizard.fsm.currentState is Player.UseChaosSwordStorm storm && Chaos.AnimatorExtensions.AnimationExtension.AnimPlayed(wizard.anim, storm.cancelThreshold))
            {
                _swapped = true;
                wizard.stockSkill = wizard.assignedSkills[Slot];
                wizard.AssignSkillSlot(Slot, Held[1].Id, false, false);
            }
            Answer(order, Shown);
        }

        // Until its first cast is over.
        private void FallBehind(Player wizard)
        {
            bool storms = wizard.fsm.currentState is Player.UseChaosSwordStorm;
            if (storms && !_behind) Diagnostics.SyncRecorder.StepApart("the first cast is behind on this screen");
            if (storms || _behind) wizard.anim.speed = storms ? BehindSpeed : 1f;
            _behind = storms;
        }

        private void Equip() => Equip(Both[_old], Both[1 - _old]);

        private void Equip(RunArcana first, RunArcana spare, bool fire = false)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++)
                if (Both.Concat(Held).Any(a => a.Id == arcana[i].Id)) arcana[i] = new RunArcana { Id = "" };
            arcana[Slot] = first;
            if (fire) arcana[FireSlot] = Held[1];
            PlayerConfigSync.GiveArcana(Own, arcana, spare);
            PlayerConfigSync.Hurry();
        }

        private static void Press(InputState state, string button, bool down, ref bool was)
        {
            if (down) state.HeldButtons.Add(button);
            if (down && !was) state.PressedButtons.Add(button);
            if (!down && was) state.ReleasedButtons.Add(button);
            was = down;
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            if (!_going || _caster != InputCapture.LocalSlot) return state;
            float now = Time.unscaledTime;
            string button = InputCapture.GameplayActions[_early == Through ? FireSlot : Slot];
            if (_early != "")
            {
                // The one that is held, and beside the Fireball a tap for the storm once the Fireball is on its way.
                bool down = !_up && now >= _swappedAt + PressAfterSec && now < _swappedAt + PressAfterSec + HeldLongestSec;
                Press(state, button, down, ref _pressed);
                if (_early == Through) Press(state, InputCapture.GameplayActions[Slot], down && _casts.Count == 1, ref _done);
                return state;
            }
            if (_pressed)
            {
                bool held = now < _releaseAt && !(_holding && _casts.Contains(Held[1].Id)); // up in the frame after the second cast began
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                _pressed = held;
            }
            else if (!_done && now >= _swappedAt + PressAfterSec)
            {
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _pressed = _done = true;
                _releaseAt = now + (_holding ? HeldLongestSec : TapSec);
            }
            return state;
        }
    }
}
#endif
