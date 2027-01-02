#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // slam-lands          in the wide room of the ice boss
    // slam-lands-versus   in the arena
    // Each wizard uses the signature of Wind Slam three times: five flights between two places, a slam at the end of each. The guest's game stands still for a
    // quarter of a second, and says so. Meanwhile the meter of the host's wizard becomes full and its player presses the button: the press comes to a copy whose
    // meter was never full, and the newest news says that it is spent.
    //   late-signature   the copy of the host's wizard uses the signature all the same, not the ordinary arcana.
    //                    Without either fix it makes three slams at the most: SpentMeter.MissedFull "return false;", or OwnActionPrediction.AfterSignature
    //                    without its last line.
    //                    Here the word that comes with the press (OwnActionPrediction.UseWithPress) is left out, as for a button that was down before.
    //   early-signature  the same without the nap, and the guest hears no news of the meter until the copy's first slam: the press comes first.
    //                    Without the fix (InputState.Signed: "=> casts;") it makes three slams at the most.
    //   lands-host, lands-guest   the guest sees every slam of that wizard where the host has it.
    //                    Without the fix (WizardFlights.Goes and Covers: "=> false;") slams lie one to four units beside the host's.
    //   flies-<id>-<caster>   then each wizard uses the other arcana that the game moves by the clock (coverage/moves.tsv) and comes down at the same place on
    //                    both screens. By the same fix.
    //   pushed-<id>-<caster>   as the cast begins the host's wizard is put 1.2 units aside, as by a blow that the guest has not heard of yet. The guest's comes down where
    //                    the host's does all the same. Without LeapPlaces.Tell (return at once) it lands 1.2 units beside it (soak-versus-4p 2026-12-29_22-02-09, 1429.2 s).
    //   rammed-<id>-host   as the cast begins something solid rushes into the host's wizard on the host only, as a boss that dashes does. The guest's copy, which goes by itself in a cast,
    //                    must go along at once. Without the fix (BodyShoves.Watches: leave out the host's own wizard) it stays behind (soak-coop-3p 2026-12-30_08-35-52, 1679.3 s).
    //   shoved-<id>-<caster>   as it comes down the host's wizard is put 0.9 units aside, as by the body that it lands on, which the guest's passes through (BodyOverlaps).
    //                    The guest's sets out for it within 0.45 s. Without the fix (WizardFlights.WasLast: "=> false;") it stands for 0.4 s (spells-water 2026-12-29_00-44-04, 292.3 s;
    //                    Chaos Drop: moments-random-fight 2026-12-31_02-18-57, 193.1 s).
    //   edge-falls-<caster>, edge-strikes-<caster>   an Earth Jump that comes down a quarter of a unit apart on the two screens, with the edge of a pit (the test's own) between the two
    //                    places: over it on the host, which falls at once and makes no blow, or beside it, where it strikes. The guest's does the same.
    //                    Without the fix (LeapGlide.Begin: "far < Least"): the guest's strikes where the host's fell, or falls where it struck
    //                    (moments-random-fight 2026-12-30_09-21-49, 248.1 s).
    [Scenario("slam-lands")]
    [Scenario("slam-lands-versus")]
    internal sealed class SlamLandsProof : SweepSession, IAutoTestScenario
    {
        private const string RoomScene = "IceBossLevel";
        private const int Slot = 2, Times = 3, Tries = 3, LeastSlams = 5; // of the signature: one at the start and at each landing, and those that it sends ahead
        private const int NapMs = 250;
        private const float FillAfterSec = 0.06f, ReadySec = 10f, CastSec = 6f, TapSec = 0.1f;
        private const float Lane = 8f, LaneRadius = 0.8f, NearEnough = 0.3f;
        private const float SamePlace = 0.5f; // the flight is six units long
        private const string Rammed = "UseFireBombard"; // it stands for its whole cast
        private const float RushSpeed = 25f, RushSec = 0.12f, RushFrom = 1.2f; // as in GrabProof
        private const float RammedAtLeast = 1.8f, Behind = 1f, BehindSec = 0.12f; // units, seconds. One that follows (CopyPath.FollowSec) is 0.75 units behind such a push; without the fix it was 1 to 2.1 for 0.3 s
        private Rigidbody2D? _ram;
        private float _ramUntil, _went, _behind, _longestBehind;
        private bool _isRammed;

        private static readonly RunArcana Wanted = new RunArcana { Id = "UseWindSlam", Upgraded = true, Signature = true };
        // One of each kind, the fast ones first. The button is the slot.
        private static readonly KeyValuePair<string, int>[] Flights = new[] { "TeleStrike", "UseThunderDrop", "UseChaosDrop", "UseHeroicLeap", "UseFlameLeap" }
            .Select(id => new KeyValuePair<string, int>(id, Slot)).Concat(new[] { new KeyValuePair<string, int>("ChaosDash", 1) }).ToArray();
        private static readonly string[] Pushed = { "UseWindSlam", "UseFlameLeap", "UseThunderDrop", "UseWaterSlam", "UseEarthJump" };
        private const float PushedBy = 1.2f; // more than twice SamePlace. The comparison lets 1.5 units pass: with 2.5 all that a cast leaves on its way was told, 166 rows in 30 casts (trial of LEAPLANDS2)
        private static readonly string[] Shoved = { "UseWaterSlam", "UseChaosDrop" }; // the cast goes on for half a second after the landing, the other's 0.7 s. Each has its own mark for the landing
        private const float ShovedBy = 0.9f, SetsOut = 0.12f, SetsOutSec = 0.45f; // as far as in the recording. 0.27 to 0.30 s were measured (rehearsal 2026-12-30_11-30-35): the look and the first step take 0.17 s beside Flight.LaterSec; with SameCastSec it is 0.3 s more
        private const string Leap = "UseEarthJump", Learns = "learns", Falls = "edge-falls", Strikes = "edge-strikes";
        private const float EdgeBy = 0.25f; // less than LeapGlide.Least, so that only the pit between them brings the two together
        private static SlamLandsProof? _running;
        private GameObject? _pit;
        private int _strikes;
        private bool _fell;
        private Vector2 _edge; // of the pit, for where a wizard stands

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("SlamLands", true, 0);
        private readonly List<Vector2> _slams = new List<Vector2>(); // of the present cast, on this screen; for another arcana: where each flight ended
        private RunArcana _arcana = Wanted;
        private int _button = Slot;
        private bool _flew;
        private BossRoomEventHandler? _room;
        private Vector2 _from, _way, _aside, _aim;
        private int _caster;
        private bool _isPushed, _wasPushed, _isShoved;
        private float _landedAt, _setOutAfter; // guest: real time; below 0: it did not
        private bool _early; // the press comes before any news of the meter
        private bool _watching, _pressed, _done, _looked, _wasReady, _together;
        private float _orderedAt, _releaseAt;

        public SlamLandsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            GuestClaims.BelieveAll = true; // the guest gives itself another arcana
            InputCapture.SetScriptedProvider(Poll);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseWindSlam), nameof(Player.UseWindSlam.CreateWindSlam)), postfix: new HarmonyMethod(typeof(SlamLandsProof), nameof(Slams)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthJump), nameof(Player.UseEarthJump.CreateEarthExplosion)), postfix: new HarmonyMethod(typeof(SlamLandsProof), nameof(Struck)));
            if (!test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.HandleOverdrive)),
                    prefix: new HarmonyMethod(typeof(SlamLandsProof), nameof(Looks)) { priority = Priority.First });
            if (test.IsHostRole) F4Patches.Harmony.Patch(AccessTools.Method(typeof(FSM), nameof(FSM.ChangeState)), prefix: new HarmonyMethod(typeof(SlamLandsProof), nameof(Enters)));
            if (test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OwnActionPrediction), nameof(OwnActionPrediction.ApplyCharge)), prefix: new HarmonyMethod(typeof(SlamLandsProof), nameof(HearsOfMeter)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OwnActionPrediction), nameof(OwnActionPrediction.UseWithPress)), prefix: new HarmonyMethod(typeof(SlamLandsProof), nameof(HearsOfPress)));
        }

        private static void Slams(Player.UseWindSlam __instance, Vector2 __0)
        {
            if (_running is { _watching: true, Slam: true } test && __instance.parent.playerID == test._caster) test._slams.Add(__0);
        }

        private static void Struck(Player.UseEarthJump __instance)
        {
            if (_running is { _watching: true } test && __instance.parent.playerID == test._caster) test._strikes++;
        }

        private static bool AtAnEdge(string part) => part == Learns || part == Falls || part == Strikes;
        private string _part = "";

        // Host: just before the cast takes its place.
        private static void Enters(FSM __instance, string __0)
        {
            if (!(_running is { _watching: true, _wasPushed: false } test) || !test._isPushed && !test._isRammed || __0 == null) return;
            var wizard = Wizard(test._caster);
            if (wizard == null || !ReferenceEquals(wizard.fsm, __instance) || !wizard.skillsDict.TryGetValue(__0, out var cast) || !ReferenceEquals(cast, wizard.assignedSkills[test._button])) return;
            if (test._isRammed)
            {
                test._wasPushed = true;
                test._ram = TestRam.Make((Vector2)wizard.transform.position - RushFrom * test._aim, RushSpeed * test._aim);
                test._ramUntil = Time.time + RushSec;
                return;
            }
            test._wasPushed = true;
            Diagnostics.SyncRecorder.StepApart("the host's wizard is put aside as it leaps");
            Vector2 to = AtAnEdge(test._part) ? test._from + (test._part == Falls ? EdgeBy : test._part == Strikes ? -EdgeBy : 0f) * test._aim
                : (Vector2)wizard.transform.position + PushedBy * test._aim;
            wizard.transform.position = to;
            wizard.rigidbody2D.position = to;
        }

        private static bool HearsOfMeter(int slot) => !(_running is { _watching: true, _caster: 0, _early: true } test) || slot != 0 || test._slams.Count > 0 || Withheld("the meter of the host's wizard");
        private bool Slam => _arcana.Signature;
        private static bool HearsOfPress(int slot) => !(_running is { _watching: true, _caster: 0, _early: false, Slam: true }) || slot != 0 || Withheld("the presses of the host's wizard");

        private static bool Withheld(string news)
        {
            Diagnostics.SyncRecorder.StepApart("not heard: " + news);
            return false;
        }

        // Guest: the copy of the host's wizard sees the button down for the first time, and its meter was never ready before.
        private static void Looks(Player __instance)
        {
            if (!(_running is { _watching: true, _caster: 0, _looked: false } test) || __instance.playerID != 0) return;
            test._wasReady |= __instance.overdriveReady;
            if (!__instance.inputDevice.GetButton(InputCapture.GameplayActions[Slot])) return;
            test._looked = true;
            test._together = !test._wasReady;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return Until("wizards-free", 30f, () => AllFree);
            if (!FindLane())
            {
                Test.Fail("lane", "no free ground for the flights");
                yield break;
            }
            foreach (string part in Test.OnlySome ? new string[0] : new[] { "late", "early", "guest" })
            {
                int caster = part == "guest" ? Guest : 0;
                string all = "";
                bool good = true, signature = true;
                for (int time = 0; time < Times; time++)
                {
                    string nothing = "";
                    for (int i = 0; i < Tries; i++)
                    {
                        yield return Cast(caster, part);
                        string[] there = GuestSays().Split(';');
                        nothing = _slams.Count < LeastSlams ? $"{_slams.Count} slams on the host" : there.Length < 2 ? "the guest said nothing"
                            : caster == 0 && there[0] != "together" ? "the copy's meter was ready before the press" : "";
                        if (nothing != "")
                        {
                            if (i < Tries - 1) Test.Moments.Forget();
                            continue;
                        }
                        var guest = there.Skip(1).Where(s => s != "" && s != "over").Select(Read).ToArray();
                        all += $"host {Show(_slams)}, guest {Show(guest)}; ";
                        signature &= guest.Length >= LeastSlams;
                        good &= guest.Length == _slams.Count && !guest.Where((at, n) => Vector2.Distance(at, _slams[n]) > SamePlace).Any();
                        break;
                    }
                    if (nothing == "") continue;
                    good = signature = false;
                    all += $"not tested: {nothing}; ";
                }
                if (caster == 0) Check(part + "-signature", signature && (part != "early" || good), all);
                if (part != "early") Check("lands-" + NameOf(caster), good, all);
            }
            foreach (var step in Steps())
            {
                var one = step;
                yield return Only(one.Name, () => AtAnEdge(one.Part) ? AtThePit(one) : Flight(one));
            }
            yield return Only(RammedStep, Ram);
        }

        private sealed class OneFlight
        {
            public string Name = "", Part = "", Id = "";
            public int Caster;
        }

        // The signature's three parts tell more than one check each, so they are not played alone.
        private static IEnumerable<OneFlight> Steps() =>
            Flights.Select(flight => new { Part = "flight", Word = "flies-", Id = flight.Key }).Concat(Pushed.Select(id => new { Part = "pushed", Word = "pushed-", Id = id }))
                .Concat(Shoved.Select(id => new { Part = "shoved", Word = "shoved-", Id = id }))
                .SelectMany(one => new[] { 0, Guest }.Select(caster => new OneFlight { Name = one.Word + one.Id + "-" + NameOf(caster), Part = one.Part, Id = one.Id, Caster = caster }))
                .Concat(new[] { Falls, Strikes }.SelectMany(part => new[] { 0, Guest }.Select(caster => new OneFlight { Name = part + "-" + NameOf(caster), Part = part, Id = Leap, Caster = caster })));

        public override Func<IEnumerable<string>> StepNames => () => Steps().Select(step => step.Name).Concat(new[] { RammedStep });

        private const string RammedStep = "rammed-" + Rammed + "-host";

        private IEnumerator Ram()
        {
            string said = "nothing";
            bool rammed = false, good = false;
            for (int i = 0; i < Tries && !rammed; i++)
            {
                Test.Moments.Forget();
                yield return Cast(0, "rammed", Rammed);
                string[] there = GuestSays().Split(';'); // how far the host's went, for how long the copy was behind, "over"
                if (there.Length != 3) continue;
                float went = float.Parse(there[0], CultureInfo.InvariantCulture), behind = float.Parse(there[1], CultureInfo.InvariantCulture);
                rammed = _wasPushed && went >= RammedAtLeast;
                good = behind <= BehindSec;
                said = $"the host's wizard went {went:F2} units, and the guest's copy was more than {Behind} behind it for {behind:F2} s";
            }
            Check(RammedStep, rammed && good, (rammed ? "" : "nothing was tested, it was not pushed far enough; ") + said);
        }

        // Guest.
        private void SeeRam(string[] order, float now)
        {
            Vector2 host = PlayerStateSync.LastStreamPos[0];
            _went = Mathf.Max(_went, Vector2.Distance(host, Read(order[3])));
            _behind = Vector2.Distance(host, Wizard(0).transform.position) > Behind ? _behind + Time.unscaledDeltaTime : 0f;
            _longestBehind = Mathf.Max(_longestBehind, _behind);
            if (now - _orderedAt > RamSec && IsFree(Wizard(0)))
                Answer(order, _went.ToString("F2", CultureInfo.InvariantCulture) + ";" + _longestBehind.ToString("F2", CultureInfo.InvariantCulture) + ";over");
        }

        private const float RamSec = 2f; // the cast is over by then

        private IEnumerator Flight(OneFlight step)
        {
            string said = "";
            bool same = false, flew = false, shoved = step.Part == "shoved";
            for (int i = 0; i < Tries && !flew; i++)
            {
                Test.Moments.Forget();
                yield return Cast(step.Caster, step.Part, step.Id);
                string[] there = GuestSays().Split(';');
                var guest = there.Skip(1).Where(s => s != "" && s != "over").Select(Read).ToArray();
                said += $"host {Show(_slams)}, guest {Show(guest)}; ";
                flew = _slams.Count > 0 && guest.Length > 0 && there[there.Length - 1] == "over" && (step.Part != "pushed" && !shoved || _wasPushed);
                if (!flew) continue;
                same = Vector2.Distance(guest[guest.Length - 1], _slams[_slams.Count - 1]) <= SamePlace;
                if (!shoved) continue;
                float after = float.Parse(there[0], CultureInfo.InvariantCulture);
                same &= after >= 0f && after <= SetsOutSec;
                said += after < 0f ? "it never set out; " : $"it set out after {after:F2} s; ";
            }
            Check(step.Name, same, (flew ? "" : "nothing was tested, it was not pushed or never flew on both screens; ") + said);
        }

        // The first leap shows where it comes down from this place, the second has the edge of the pit half way between there and where the host's comes down.
        private IEnumerator AtThePit(OneFlight step)
        {
            string said = "";
            bool same = false, tested = false;
            for (int i = 0; i < Tries && !tested; i++)
            {
                Test.Moments.Forget();
                yield return Cast(step.Caster, Learns, step.Id);
                if (_slams.Count == 0) { said += "the first leap did not fly; "; continue; }
                _edge = _slams[_slams.Count - 1] + (step.Part == Falls ? 0.5f : -0.5f) * EdgeBy * _way;
                yield return Cast(step.Caster, step.Part, step.Id, Text3(_edge));
                string here = $"{_strikes} {(_fell ? "fell" : "stood")}", there = GuestSays().Split(';')[0];
                said += $"host {here} {Show(_slams)}, guest {GuestSays()}; ";
                tested = _wasPushed && GuestSays().EndsWith(";over", StringComparison.Ordinal) && here == (step.Part == Falls ? "0 fell" : "1 stood");
                same = tested && here == there;
            }
            Check(step.Name, same, (tested ? "" : "nothing was tested, the host's did not come down as it should; ") + "blows, and whether it fell: " + said);
        }

        private static string Text3(Vector2 at) => at.x.ToString("0.###", CultureInfo.InvariantCulture) + "," + at.y.ToString("0.###", CultureInfo.InvariantCulture);

        // On both screens, across the way of the leap: from the edge on, as wide as the lane is not. Where its feet are over it, a wizard falls.
        private void PutPit(string edge)
        {
            if (_pit != null) UnityEngine.Object.Destroy(_pit);
            _pit = null;
            if (edge == "-") return;
            const float Long = 3f, Wide = 4f;
            _pit = new GameObject("PitOfTheTest") { layer = LayerMask.NameToLayer("Pit") };
            _pit.transform.position = Read(edge) + PitReturn.ToFeet + 0.5f * Long * _aim;
            _pit.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_aim.y, _aim.x) * Mathf.Rad2Deg);
            _pit.AddComponent<BoxCollider2D>().size = new Vector2(Long, Wide);
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }

        // All is said as it goes along.
        protected override void Judge(bool isHost)
        {
            _watching = false;
            PutPit("-");
        }

        private IEnumerator Cast(int caster, string part, string id = "UseWindSlam", string pit = "-")
        {
            yield return Until("wizards-free", 30f, () => AllFree);
            PlaceEverywhere(Wizard(caster), _from);
            PlaceEverywhere(Wizard(1 - caster), _aside);
            string[] what = { caster.ToString(), Text(_from), Text(_way), Say.Placed[Guest].ToString(), part, id, pit };
            Order("arm", what);
            yield return Within(ReadySec, () =>
            {
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).OverdriveProgress = 0f;
                return HostSays("ready") && GuestSays() == "ready";
            });
            Order("cast", what);
            if (part == "late") yield return Within(ReadySec, () => GuestSays() != "");
            else yield return Wait(FillAfterSec);
            bool signature = id == Wanted.Id && part != "pushed"; // the leap at a pit has another arcana
            if (signature) Wizard(caster).OverdriveProgress = 100f;
            if (part == "rammed")
            {
                yield return Within(CastSec, () => GuestSays().EndsWith(";over", StringComparison.Ordinal));
                yield break;
            }
            yield return Within(CastSec, () => _slams.Count >= (signature ? LeastSlams : 1) && IsFree(Wizard(caster)) && GuestSays().EndsWith(";over", StringComparison.Ordinal));
            yield return Wait(0.3f);
        }

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        // Free ground for the flights, and behind their beginning a place for the other wizard.
        private bool FindLane()
        {
            var arena = Versus ? PvpMatchEnd.Controller : null;
            Vector2 middle = arena != null ? 0.5f * (VersusPlaces.Of(arena, 0) + VersusPlaces.Of(arena, Guest))
                : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
            for (float away = 0f; away <= 9f; away += 1.5f)
                for (int from = 0; from < 360; from += 30)
                {
                    _from = middle + Turned(Vector2.right, from) * away;
                    if (!IsFreeWay(middle, _from, 0.1f)) continue;
                    for (int angle = 0; angle < 360; angle += 30)
                    {
                        _way = Turned(Vector2.right, angle);
                        if (!IsFreeWay(_from, _from + Lane * _way, LaneRadius)) continue;
                        for (int behind = 90; behind <= 270; behind += 30)
                        {
                            _aside = _from + 5f * Turned(_way, behind);
                            if (IsFreeWay(_from, _aside, 0.5f)) return true;
                        }
                    }
                }
            return false;
        }

        private static Vector2 Turned(Vector2 way, float degrees) => Quaternion.Euler(0f, 0f, degrees) * way;

        private static bool IsFreeWay(Vector2 from, Vector2 to, float radius) => Physics2D.CircleCast(from, radius, to - from, Vector2.Distance(from, to),
            ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        private static string Text(Vector2 at) => at.x.ToString("0.##", CultureInfo.InvariantCulture) + "," + at.y.ToString("0.##", CultureInfo.InvariantCulture);

        private static Vector2 Read(string text)
        {
            var n = text.Split(',').Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            return new Vector2(n[0], n[1]);
        }

        private static string Show(IEnumerable<Vector2> places) => "[" + string.Join(" ", places.Select(Text).ToArray()) + "]";

        // order: number, stage, slot of the caster, its place, its aim, how often the guest's wizard was placed, which part, which arcana, the edge of a pit or "-"
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            if (isNew)
            {
                _caster = int.Parse(order[2]);
                _aim = Read(order[4]);
                _early = order[6] == "early";
                _part = order[6];
                _isPushed = _part == "pushed" || AtAnEdge(_part);
                _isShoved = _part == "shoved";
                _from = Read(order[3]);
                if (order[1] == "arm") PutPit(order[8]);
                _strikes = 0;
                _fell = false;
                _wasPushed = false;
                _landedAt = _setOutAfter = -1f;
                _arcana = order[7] == Wanted.Id && !_isPushed ? Wanted : new RunArcana { Id = order[7] };
                _button = Flights.Where(f => f.Key == order[7]).Select(f => f.Value).DefaultIfEmpty(Slot).First("a button for the flight");
                _flew = false;
                _slams.Clear();
                _isRammed = order[6] == "rammed";
                _went = _behind = _longestBehind = 0f;
                _watching = order[1] == "cast";
                _pressed = _done = _looked = _wasReady = _together = false;
                _orderedAt = now;
            }
            var wizard = Wizard(_caster);
            if (order[1] == "arm")
            {
                if (isNew && _caster == InputCapture.LocalSlot && !PlayerConfigSync.Is(wizard.assignedSkills[_button], _arcana)) Equip();
                if (!Test.IsHostRole && PlacedHere.ToString() != order[5]) return;
                if (!AllFree || !PlayerConfigSync.Is(wizard.assignedSkills[_button], _arcana) || wizard.overdriveReady
                    || Vector2.Distance(wizard.transform.position, Read(order[3])) > NearEnough) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            if (_isRammed)
            {
                if (!Test.IsHostRole) SeeRam(order, now);
                return;
            }
            if (!Slam)
            {
                bool flies = WizardFlights.Goes(wizard);
                if (_flew && !flies)
                {
                    _slams.Add(wizard.transform.position);
                    _landedAt = now;
                    if (_isShoved && Test.IsHostRole && !_wasPushed) PutAside(wizard);
                }
                _flew = flies;
                if (_isShoved && _landedAt >= 0f && _setOutAfter < 0f && Vector2.Distance(wizard.transform.position, _slams[_slams.Count - 1]) >= SetsOut) _setOutAfter = now - _landedAt;
            }
            if (order[1] == "cast") _fell |= wizard.fsm.currentStateName == "Fall";
            if (Test.IsHostRole) return;
            if (isNew && order[6] == "late")
            {
                Answer(order, "asleep");
                LaneLink.Nap(NapMs);
            }
            bool over = _slams.Count > 0 && IsFree(wizard) && now - _orderedAt > 1f;
            Answer(order, (AtAnEdge(_part) ? $"{_strikes} {(_fell ? "fell" : "stood")};" : _isShoved ? _setOutAfter.ToString("0.###", CultureInfo.InvariantCulture) + ";" : _together ? "together;" : "apart;") + string.Join(";", _slams.Select(Text).ToArray()) + (over ? ";over" : ""));
        }

        private void PutAside(Player wizard)
        {
            _wasPushed = true;
            Diagnostics.SyncRecorder.StepApart("the host's wizard is put aside as it comes down");
            Vector2 to = (Vector2)wizard.transform.position + ShovedBy * _aim;
            wizard.transform.position = to;
            wizard.rigidbody2D.position = to;
        }

        private void Equip()
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            for (int i = 0; i < arcana.Length; i++) arcana[i].Signature = false; // there is one signature only
            Wardrobe.Put(arcana, _button, _arcana);
            PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        // Each player presses as soon as the own wizard's signature is ready.
        private InputState Poll()
        {
            var state = new InputState { AimVector = _aim };
            if (!_watching || _caster != InputCapture.LocalSlot || Own == null) return state;
            float now = Time.unscaledTime;
            string button = InputCapture.GameplayActions[_button];
            if (_pressed)
            {
                bool held = now < _releaseAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                _pressed = held;
                if (held && !Slam) state.MoveVector = _aim; // a dash goes where its player walks
            }
            else if (!_done && (Own.overdriveReady || !Slam))
            {
                if (!Slam) state.MoveVector = _aim;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _pressed = _done = true;
                _releaseAt = now + TapSec;
            }
            return state;
        }

        protected override void EachFrame()
        {
            if (_ram != null)
            {
                _ram.velocity = RushSpeed * _aim;
                if (Time.time >= _ramUntil) UnityEngine.Object.Destroy(_ram.gameObject);
            }
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }
    }
}
#endif
