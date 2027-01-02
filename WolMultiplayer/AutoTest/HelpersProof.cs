#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // helpers (2 or 4 instances): everything that fights for a wizard by itself (WizardHelpers), once for the host's wizard and
    // once for the guest's, beside a knight that cannot die: the minions and the seekers by casting their
    // arcana, the familiars by picking up their relic. The list is what the game offers a player: on 2026-12-27 neither the
    // turret nor the snowman was in it, so no scenario has seen those two.
    //   helper-<arcana or relic>-<owner>   both screens show the same ones under the same ids and close to each other;
    //                                      each that strikes on the host's strikes on the guest's as often, one more or
    //                                      fewer allowed; at the end none is left on either. The bursts of earth seekers,
    //                                      which go off where they land, and the strikes of thunder seekers are as many on both
    // A guest's seeker is turned, and with that rolls and steps, by the side the host's faces alone: each copy is once told to go
    // the other way, and must face as before. Without SeekerSync.MovePrefix it turns, and the guest reports one that the host has not.
    // An ordinary chaos minion stands while its laser grows and strikes its pose only as that goes off. Also after another attack: the host's stands for a single
    // frame between the two, of which no message tells. Without EnemyTrack.StoodBetween (false) the guest reports one in its pose.
    //   strong-UseThunderSeekers-<owner>   beside two knights: the upgraded seekers leap from one to the other on both screens, as often
    //                                      and with the lightning between the same places. Without the call of SeekerSync.ShowLeap
    //                                      (ShotPlaceSync) a guest sees none
    //   killed-UseThunderSeekers-<owner>   the host strikes one of them down, and the guest hears of the blow a tenth of a second after the death, when its
    //                                      seeker is gone: the number, the spark and the sound of the blow still come. Without
    //                                      EnemyStateSync.FellJustNow (false) neither does
    //   strong-UseFlameSeekers-<owner>     the upgraded flame seekers burst, leap back and burst again: as many bursts on both, and
    //                                      more than there are seekers. Without SeekerSync.HasLeapt (false) a guest's burst once each
    //   strong-SummonIceSeekers-<owner>    each upgraded ice seeker sends a wave where it goes off
    //   In all steps with flame, upgraded ice, wind and earth seekers, each burst or wave of the same seeker is at the same place on both screens,
    //   and a wave goes the same way. With SeekerSync.StandAsOnHost returning at once a flame seeker's is up to a unit away
    //   shots-<arcana>-<owner>             the lasers of the big chaos minion and the clusters of the chaos ward, with three
    //                                      knights around: the same ones in the same order on both screens. Wind Falcon as the
    //                                      signature: each of the five falcons that it calls dives to the same sides of its
    //                                      target. Without "OnTargetHit" in its line of AttackDice they do not. A guest's are put 2 units aside at each dive,
    //                                      and turn at the host's places all the same. Without FalconTurns.Show (false) they do not
    //   last-UseFireMinion-<owner>         the host's minion is over in the step in which an attack begins, the third or a later
    //                                      one, so it never fires in that: as many shots on every screen. Without the fix
    //                                      (WizardHelpers.CountsShots false) a guest's fires once more. Only an attack that
    //                                      a message tells of can do that, so it is one that begins in the frame of a
    //                                      message, and the case counts only if each guest took a shot back. In the first try the
    //                                      copy ends before its shot, as AttackBeats tells it how far the host's was. From the second
    //                                      on the guest hears of the death a tenth of a second late, as after a lost packet, and has fired. Since MinionStrikes.cs a copy waits for the
    //                                      word of the strike first, longer than that tenth: so in these tries it goes as if that wait were over (WaitedInVain)
    //                                      Of such a shot nothing is left in the next frame: no picture, no smoke, nothing that hits
    //   last-UseWaterMinion-<owner>        the same for a water minion that is over in the frame in which it would have shot: AttackBeats
    //                                      keeps the copy from it, and a volley too many is taken back
    //   late-shot-UseWaterMinion-guest     the guest's copy winds up LateBySec longer, as in slow motion, so that the host's has shot before and was thrown back by it: the copy
    //                                      must shoot from where the host's did, each shot. Without the row of WaterMinionAttackState in OwnKicks.Next it does so over 1 unit off
    //   late-shot-UseLightningMinion-guest the same for a lightning minion, from the moment in which it has come close enough. Without the row of LightningMinionAttackState in OwnKicks.Next: likewise
    //   late-shot-UseWindMinion-guest      the same for the spin of a wind minion, in co-op and (-versus) at the other wizard. Its body counts, and not where the spin is seen: MinionStrikes puts that right by
    //                                      itself. Without the row of WindMinionAttackState in OwnKicks.Next the body is some units off
    //   last-UseLightningMinion-<owner>    the host's minion is over in the frame in which it would have struck, after two strikes or more, as when
    //                                      its time is up: as many strikes on every screen, twice. Without the fix (AttackBeats.IsMinions: false)
    //                                      a guest's strikes once more in most tries
    //   last-enemy-<relic>-<owner>         the only enemy falls in the frame in which the familiar's charge at it begins: the guests, who hear of the death first, see that
    //                                      charge too, in the same direction. Without the line with EnemyStateSync.Fell in WizardHelpers.InfoOf: one charge fewer
    //   pushed-<arcana>-<caster>             on the host each minion is carried 3 units aside right before it strikes (PushedStep.cs): it strikes from there on the guests too.
    //                                      Without the prefixes of MinionStrikes.cs it strikes from beside that place. Judged once none of them is there any more: a fire minion strikes every
    //                                      0.43 s, and the guest's fourth was not told yet as the host had made its own (helpers-1 2026-12-29_19-34-44)
    //   sets-off-UseFireMinion-<co-op|versus>  the first that the guest hears of a fire minion is its first attack: it flares up before that attack as the host's does, and not before the next (SetsOffStep.cs):
    //                                      without the repair its flares come before every other attack than the host's. Take out: EnemyTrack.WalkedToItsFirst
    //   late-word-<arcana>-<co-op|versus>  the guest's water or fire minion shoots 30 degrees beside the host's way, and the host's word about the strike comes a frame later (LateWordStep.cs):
    //                                      its shots fly on as the host's do. Without MinionStrikes.PutRight they keep the way that they had: 30 degrees off
    //   cut-short-UseWindMinion-<caster>     the host ends the wind minion in the step in which its second spin begins, as a new cast can: the guest sees that spin too. Without the row of
    //                                      WindMinionAttackState in AttackBeats.InFixedUpdate it sees one fewer
    //   not-yet-named-<UseChaosMinion-guest|UseWindMinion-host>, -versus   the same, and no message has told of the minion at all: summoned, attacked and over between two. Without
    //                              EnemyTrack.BeginWithTheLast in ClientKill: 0 on the guest.
    //   unheard-<UseWindMinion|UseChaosMinion>-<caster>, -versus   the minion begins its attack right after a message and is over in the next frame (UnheardStep.cs): the guest hears the spin
    //                                      and sees the sparks all the same. Without the minions in EnemyStateSync.ShowsAtOnce: 0 on the guest
    //   ends-<UseEarthMinion|UseWindMinion>-<caster>, -versus   the last landing of an earth minion that ends right after it, and a way home at once that an attack follows before the next
    //                                      message (HelperEndsStep.cs): the guest has both all the same. What fails without the repairs: there
    //   bursts-<UseWaterMinion|UseFireMinion>-<caster>, -versus   its wizard ends a minion that its own shot throws back, or that is carried along as fast (BurstStep.cs): it bursts on the guest where
    //                                      the host's does. Without DeathPictures (water) or the place before WizardHelpers.End in EnemyStateSync.Die (fire): about a unit beside
    //   pace-UseFlameSeekers-<owner>       the guest's seekers see nobody themselves: they hurry all the same as soon as the host's do, and one that hurries by itself does so no longer.
    //                                      Without SeekerSync.ShowPace (return at once) as many hurry on the host as are called, and none on the guest
    //   set-down-<arcana>-<co-op|versus>   the guest casts what sets something down (SetDownStep.cs), and on its own screen it stands 1.2 units aside in that call: its thing goes to where the
    //                                      host's stands. Without the call of SetDowns.Hear (ShotPlaceSync) it stays 1.2 units away. Vortex Orbitals are put aside as they fly off, and
    //                                      looked at when they have come to rest. Without OrbitalFlights nothing is said about them, and the step fails
    //   hunts-only-<host|guest>-<co-op|versus>   the guest's flame seekers see nobody on one of the two screens (HuntStep.cs). All the same a copy rolls four times as fast exactly
    //                                      while the host's hunts. Without SeekerSync.ShowPace (return at once) the guest's go by what they see themselves
    //   sentry-at-nameless-<co-op|versus>  the guest's Air Sentry shoots at things that no message can name (SentryAimStep.cs): each arrow flies at the same one on both screens. With the first
    //                                      of them in place of Nameless.Find in SentryShots.TargetOf all arrows of the guest's fly at one
    //   at-gone-<arcana or relic>-<owner>  as helper-*, but it goes for something that no message can name and that is only on the host's screen, as an ice decoy that burst a moment before the
    //                                      guest shows the attack. Without the fix (WizardHelpers.TargetId returns StrikeWord.Wizard for it, and Aim returns false when it finds nobody)
    //                                      no guest's strikes. -versus: there a guest's finds a wizard instead, and flies the host's way all the same
    //   earth-minion-above-ground          at the end, on every screen for itself: the rock of an earth minion was never under the ground in any of its leaps. Without
    //                                      MinionFall (return at once) it is, for the first step of each fall
    //   familiars-next-floor               with a familiar on each wizard another level is loaded: all are there again,
    //                                      once each, under an id of that level
    // In the steps with a relic the familiar charges at its target exactly as often on every screen: the first time in the frame in which it is made, before it has
    // an id (without FamiliarCharge.HostNamed one charge fewer on the first guest's). That of the first guest does so there by the host's
    // word alone, as its own measure never says that it is close enough: with FamiliarCharge.MayCharge returning at once "charges" has 0 there. And none has its
    // blow left while it flies beside its wizard: without FamiliarCharge.FliesBack "blow-left-on" is there, on guests only.
    // Each guest's own measure says that the target is on the other side, as after a teleport. All the same it charges the way the host's does, "charge#..." in
    // the detail: without FamiliarCharge.TurnAsOnHost they are 2 apart. And as far as the host's, which comes from a place closer to the camera and is shorter by
    // that: without the length in Turn they are 0.1 to 0.4 apart.
    // With four players each guest's screen is held against the host's, but only one arcana of each kind and one relic is
    // used, by guests. Who joins or comes back while a familiar is there: run-restore.
    // Three parts, as the whole table took 12 minutes: each row of HelpersPlan.Rows is in one of them. With more than two wizards the table is short and stays whole.
    [Scenario("helpers-1", 1)]
    [Scenario("helpers-2", 2)]
    [Scenario("helpers-3", 3)]
    [Scenario("helpers-4", 4)]
    [Scenario("helpers-5", 5)]
    internal sealed class HelpersProof : SweepSession, IAutoTestScenario
    {
        private sealed class Seen
        {
            public Entity? Helper;
            public string Name = "";
            public int Strikes;
            public byte State; // number of the attack counted last
            public bool Striking, Gone;
            public Vector2 At;
        }

        private const string Slain = HelpersPlan.Slain;
        private const float NumbersLate = 0.1f;
        private const string RoomScene = "IceBossLevel", NextScene = "FireBossLevel"; // wide, empty rooms
        private const string Skill = "Skill2";
        private const string DashButton = "Skill1";
        private const int ArcanaSlot = 2, DashSlot = 1;
        private const string LastEnemy = HelpersPlan.LastEnemy;
        private readonly int _part;
        private bool _asksForRock; // an earth minion was called for in this part
        private const float SettledSec = 2f, ShownSec = 2.5f; // before the last enemy may fall, and after it
        private const float ReadySec = 10f, AppearSec = 6f, OrbitalSec = 9f, FightSec = 10f, GoneSec = 40f, AnswerSec = 0.1f;
        private const float MostApart = 2f, ApartSec = 0.7f; // the guest shows them a tenth of a second late, and a familiar charges
        private const float TapSec = 0.1f, RetrySec = 1f;
        private const string BigMinion = HelpersPlan.BigMinion, Fire = HelpersPlan.Fire, Bolt = HelpersPlan.Bolt, Water = HelpersPlan.Water, Last = HelpersPlan.Last, Ward = HelpersPlan.Ward, Falcon = HelpersPlan.Falcon;
        private const string Flame = HelpersPlan.Flame, Ice = HelpersPlan.Ice, Strong = HelpersPlan.Strong;
        private const float SameBurst = 0.1f;
        private const float Height = 3f, Shorter = 0.95f; // a familiar flies at most 6 units, so a charge is a tenth shorter or more
        private const float SameShot = 0.05f;
        private const float PushedSec = 12f;
        private const int LeastShots = 2, LastTries = 4, BoltTries = 2;
        private const float DeathLate = 0.1f;
        private const string TookBackMark = "back:", LeftMark = "left:"; // in a guest's answer, after its shots

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Helpers", true, 0);
        private readonly Dictionary<int, Seen> _seen = new Dictionary<int, Seen>(); // both copies, of this step
        private BossRoomEventHandler? _room;
        private bool _cast, _held;
        private float _releaseAt, _pressAt, _answerAt;
        private int _done;
        private const string Bursts = "bursts", Leaps = "leaps", Thunder = HelpersPlan.Thunder;
        private static int _leaps; // of upgraded thunder seekers, as _bursts
        private static int _bursts; // of earth, of the upgraded flame seekers, or lightning strikes of seekers, on this screen in this step
        private static readonly Dictionary<string, Vector2> _places = new Dictionary<string, Vector2>(); // of those of seekers: "id#how manieth"
        private static Seeker? _touching;          // it goes off right now
        private static bool _endThem;              // the host ends the minions early
        private static bool _ended;                // host: it did, in this step
        private string _tried = "";                // of the last step
        private int _tryOf;
        private static int _tookBack;              // guest: so many, in this step
        private static string _left = "";          // guest: what was still there of those
        private static readonly Dictionary<FireMinionProjectile, int> _goneIn = new Dictionary<FireMinionProjectile, int>(); // frame
        private static readonly AccessTools.FieldRef<FireMinionProjectile, ParticleEffect> Smoke =
            AccessTools.FieldRefAccess<FireMinionProjectile, ParticleEffect>("smokeEmitter");
        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Smokes = AccessTools.FieldRefAccess<ParticleEffect, bool>("playing");
        private static readonly Dictionary<FireMinion, int> _attacks = new Dictionary<FireMinion, int>();
        private static readonly List<Projectile> _flying = new List<Projectile>(); // of the fire minions
        private static List<Vector2>? _shots; // this screen's, of this step: directions of lasers, targets of clusters

        public HelpersProof(IScenarioHost test, int part) : base(test, false)
        {
            _part = part;
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true; // the guest gives itself the signature that calls the big minion
        }

        protected override string? CannotRun => null;
        private IEnumerable<int> Everyone => Enumerable.Range(0, Guests + 1);
        private IEnumerable<int> EachGuest => Enumerable.Range(Guest, Guests);
        private bool AllFree => Everyone.All(slot => IsFree(Wizard(slot)));
        private bool GuestsSay(string what) => EachGuest.All(guest => GuestSays(guest) == what);

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => AllFree);
            var arcana = Callers();
            var relics = Familiars();
            Test.Note("list", string.Join(", ", arcana.Concat(relics).ToArray()));
            if (relics.Count <= Guests) { Abort("list", "no familiars"); yield break; }
            var all = HelpersPlan.Rows(arcana, relics, SetDownStep.Arcana().Select(a => a.skillID).ToList(), Guests, NameOf);
            if (Guests == 1 && !all.Any(row => row.Id == HelpersPlan.EarthMinion)) Test.Fail("earth-minion-above-ground", "no step calls an earth minion");
            foreach (var row in Test.OnlySome ? all : HelpersPlan.Of(all, _part, Guests))
            {
                if (row.Versus != GameController.pvpOn) yield return SwitchVersus(row.Versus);
                int before = _done;
                if (row.Kind == HelpersPlan.Floor) yield return Begins(row, relics); // it leaves the room, so it is played once
                else yield return EachTime(() => Begins(row, relics));
                if (_done == before && Test.Wants(row.Name)) Test.Fail(row.Name, "was not played");
            }
            if (GameController.pvpOn) yield return SwitchVersus(false);
        }

        private List<string> Callers() => Own.skillsDict.Values.Where(s => (s is Player.UseBaseMinion || s is Player.UseSeekers || s is Player.SummonTurretState
            || s is Player.SummonSnowman) && SpellSweepProof.IsOffered(s.skillID)).OrderBy(s => s.skillID, StringComparer.Ordinal)
            .GroupBy(s => Guests == 1 ? s.skillID : KindOf(s)).Select(kind => kind.First("an arcana of this kind").skillID).ToList();

        private static List<string> Familiars() => LootManager.completeItemDict.Values.OfType<ChargeFamiliarItem>().Select(r => r.ID).OrderBy(id => id, StringComparer.Ordinal).ToList();

        public override Func<IEnumerable<string>> StepNames => () => HelpersPlan.Rows(Callers(), Familiars(), SetDownStep.Arcana().Select(a => a.skillID).ToList(), Guests, NameOf).Select(row => row.Name);

        private static IEnumerator SwitchVersus(bool on)
        {
            GameController.TogglePvpMode(on); // the guest follows
            yield return Wait(1f);
        }

        // Wind minions live on after their step, and a step whose caster waits until no helper is there never cast: pushed-UseWindMinion-host before helper-UseEarthSeekers-guest (helpers-4 2026-12-30_22-51-35).
        private IEnumerator Begins(HelpersPlan.Row row, List<string> relics)
        {
            if (!Test.Wants(row.Name)) yield break;
            SaysWhatIsLeft(row.Name);
            yield return NoWindMinion();
            yield return StepOf(row, relics);
        }

        private IEnumerator StepOf(HelpersPlan.Row row, List<string> relics)
        {
            switch (row.Kind)
            {
                case HelpersPlan.Slain: return Killed(row.Id, row.Slot);
                case HelpersPlan.Volleys: case HelpersPlan.Last: case HelpersPlan.LateShot: return Shots(row.Id, row.Slot, row.Kind, row.Versus);
                case HelpersPlan.Pushed: case HelpersPlan.LateWord: case HelpersPlan.SetsOff: return Pushes(row);
                case HelpersPlan.CutShort: return CutsShort(row.Id, row.Slot);
                case HelpersPlan.Unheard: return EndsUnheard(row);
                case HelpersPlan.Ends: return EndsFirst(row);
                case HelpersPlan.Bursts: return BurstsThere(row);
                case HelpersPlan.SetsDown: return SetDown(row.Id, row.Versus);
                case SentryAimStep.Kind: return AtNameless(row.Versus);
                case HelpersPlan.OnlyHostHunts: case HelpersPlan.OnlyGuestHunts: return Hunt(row.Kind, row.Id, row.Versus);
                case HelpersPlan.Floor: return NextFloor(relics);
                default: return Step(row.Kind, row.Id, row.Slot, row.Falls, row.Nameless ? row.Name : null);
            }
        }

        private IEnumerator SetDown(string id, bool versus)
        {
            string name = $"set-down-{id}-{(versus ? "versus" : "co-op")}";
            if (!Test.Wants(name)) yield break;
            PlaceWizards(Guest);
            yield return Wait(0.3f);
            Order("arm", SetDownStep.Kind, id, Guest.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestsSay("ready"));
            Order("go", SetDownStep.Kind, id, Guest.ToString());
            yield return Within(id == HelpersPlan.Orbitals ? OrbitalSec : AppearSec, () => _setDown.IsSaid && GuestSays(Guest).StartsWith(SetDownStep.Mark, StringComparison.Ordinal));
            string here = _setDown.Said, there = GuestSays(Guest);
            var problems = SetDownStep.Judge(here, there);
            if (versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (versus ? "on" : "off"));
            string detail = $"on the host {here}, on the guest {there}";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            yield return Wait(1f);
        }

        private IEnumerator AtNameless(bool versus)
        {
            const string kind = SentryAimStep.Kind;
            string name = $"{kind}-{(versus ? "versus" : "co-op")}", how = versus ? "versus" : "co-op";
            if (!Test.Wants(name)) yield break;
            Vector2 middle = PlaceWizards(Guest);
            PlaceEverywhere(Wizard(0), middle + 4f * Vector2.up); // beside the way of the sentry, which flies to the right
            yield return Wait(0.3f);
            Order("arm", kind, how, Guest.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestsSay("ready"));
            Order(SentryAimStep.Stand, kind, how, Guest.ToString());
            yield return Within(AppearSec, () => HostSays(SentryAimStep.Stand) && GuestsSay(SentryAimStep.Stand));
            Order("go", kind, how, Guest.ToString());
            yield return Within(AppearSec, () => _aims.IsOver);
            yield return Wait(0.5f); // the last answer
            string here = _aims.Text(), there = GuestSays(Guest);
            var problems = SentryAimStep.Judge(here, there);
            if (versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (versus ? "on" : "off"));
            string detail = $"degrees: on the host {here}, on the guest {there}";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            Order("free", kind, how, Guest.ToString());
            yield return Wait(1f);
        }

        private readonly SentryAimStep _aims = new SentryAimStep();

        private IEnumerator Hunt(string kind, string id, bool versus)
        {
            string name = $"{kind}-{(versus ? "versus" : "co-op")}";
            if (!Test.Wants(name)) yield break;
            Vector2 middle = PlaceWizards(Guest), prey = middle + 6f * Vector2.right; // nearer, a seeker is there before a guest can hear that it hurries (helpers-1 2026-12-30_00-14-20)
            Enemy? knight = null;
            if (versus) PlaceEverywhere(Wizard(0), prey); // there they hunt the other wizards
            else HarmlessEnemy.Make(knight = Knight(prey));
            yield return Wait(0.3f);
            Order("arm", kind, id, Guest.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && GuestsSay("ready"));
            Order("go", kind, id, Guest.ToString());
            yield return Within(AppearSec, () => _hunt.IsOver);
            yield return Wait(0.5f); // the last answer
            string here = _hunt.Text(), there = GuestSays(Guest);
            var problems = HuntStep.Judge(kind, here, there);
            if (versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (versus ? "on" : "off"));
            string detail = $"s at the pace of the hunt, at the ordinary one, and pictures in which one saw somebody: on the host {here}, on the guest {there}";
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;
            Order("free", kind, id, Guest.ToString());
            yield return Within(GoneSec, () => !Seekers().Any());
            if (knight != null) Kill(knight);
            yield return Wait(1f);
        }

        private static IEnumerable<Seeker> Seekers() => Known().Select(puppet => puppet.Entity).OfType<Seeker>();

        private readonly HuntStep _hunt = new HuntStep();
        private readonly SetDownStep _setDown = new SetDownStep();
        private bool _isDash;

        private static string KindOf(Player.SkillState arcana) =>
            arcana is Player.UseBaseMinion ? "minion" : arcana is Player.UseSeekers ? "seeker" : arcana.skillID;

        // The owner in the middle of the room, the others out of the way.
        private Vector2 PlaceWizards(int owner)
        {
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            foreach (int slot in Everyone)
                PlaceEverywhere(Wizard(slot), slot == owner ? middle + Vector2.left : middle + 6f * Vector2.left + 1.5f * slot * Vector2.up);
            return middle;
        }

        private Enemy Knight(Vector2 at)
        {
            var knight = Enemy.Spawn("Knight", at, Level.levelContainer, false, true, false, true, false);
            knight.health.deathProof.AddMod(_survive);
            return knight;
        }

        private void Kill(Enemy knight)
        {
            if (knight == null) return; // deathProof holds against blows, not against a pit: it fell, and its body is gone (helpers-2 2027-01-02_00-27-24)
            knight.health.deathProof.RemoveMod(_survive);
            knight.health.TakeDamage(new AttackInfo { skillID = "HelpersTest", damage = 99999 });
        }

        private IEnumerator Shots(string id, int slot, string kind = "shots", bool versus = false)
        {
            string name = $"{kind}-{id}-{NameOf(slot)}{(versus ? "-versus" : "")}";
            if (!Test.Wants(name)) yield break;
            var problems = new List<string>();
            Vector2 middle = PlaceWizards(slot);
            // A fire minion has 50 health. Two knights that it does not shoot at kill it before its second attack
            // (2026-12-27_18-56-20_L3); the one that it does shoot at never gets to hit it.
            var from = kind == Last ? new[] { 2f * Vector2.right } : new[] { 2f * Vector2.right, 2.5f * Vector2.up, 2.5f * Vector2.down };
            var knights = versus ? new List<Enemy>() : from.Select(f => Knight(middle + f)).ToList(); // in versus the other wizard is there to strike at
            if (kind == Last || kind == HelpersPlan.LateShot) knights.ForEach(knight => HarmlessEnemy.Make(knight)); // as in Pushes
            var toForce = kind == Last ? EachGuest.ToList() : new List<int>(); // guests whose copy has not fired once too often yet
            int tries = 0;
            do
            {
                tries++;
                problems.Clear(); // of a try in which the host's shot too little
                if (id == HelpersPlan.Wind) yield return NoWindMinion();
                // One that the try before struck into a pit is gone, or lies dead: the minions would have too few to strike at.
                for (int i = 0; tries > 1 && i < knights.Count; i++)
                {
                    if (knights[i] != null && knights[i].health.CurrentHealthValue > 0) continue;
                    knights[i] = Knight(middle + from[i]);
                    if (kind == Last || kind == HelpersPlan.LateShot) HarmlessEnemy.Make(knights[i]);
                }
                if (versus) PlaceEverywhere(Wizard(0), middle + 2f * Vector2.right);
                if (versus) foreach (int one in new[] { 0, slot }) Wizard(one).health.CurrentHealthValue = (int)Wizard(one).health.healthStat.ModifiedValue;
                if (versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (versus ? "on" : "off"));
                yield return Volley(id, slot, kind, problems);
                if (_ended) toForce.RemoveAll(guest => id != Fire || TookBack(GuestSays(guest)) > 0); // a strike is never taken back
                foreach (int guest in EachGuest)
                    if (Left(GuestSays(guest)) is var left && left != "") problems.Add($"{NameOf(guest)} took a shot back and has left of it: {left}");
            }
            while (_shots!.Count < LeastShots && tries < LastTries || problems.Count == 0 && (toForce.Count > 0 && tries < LastTries || id != Fire && kind == Last && tries < BoltTries));
            if (problems.Count == 0 && toForce.Count > 0)
                problems.Add(id != Fire ? $"proves nothing: in {tries} tries none was over right before it struck" : $"proves nothing: in {tries} tries no copy of {string.Join(", ", toForce.Select(NameOf).ToArray())} began an attack that the host's never fired in");
            string mine = WrittenShots();
            if (problems.Count == 0) Test.Pass(name, $"{_shots!.Count} the same{(kind == Last ? $" in try {tries}" : "")}: {mine}");
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} (host {mine})");
            _done++;
            foreach (var knight in knights) Kill(knight);
            yield return Wait(1f);
        }

        // Wind minions of the try before went on, and the next cast ended one 2 ms after its spin had begun here: no guest saw that spin (helpers-1 2026-12-30_00-14-20, 100.6 s).
        private IEnumerator NoWindMinion()
        {
            foreach (var one in SceneThings.All<WindMinion>().Where(m => !m.isEnemy).ToList()) one.DestroyMinion();
            yield return Within(GoneSec, () => !SceneThings.All<WindMinion>().Any(m => !m.isEnemy));
        }

        private IEnumerator Pushes(HelpersPlan.Row row)
        {
            string name = row.Name, kind = row.Kind, id = row.Id;
            int slot = row.Slot, least = kind == HelpersPlan.SetsOff ? SetsOffStep.Least : kind == HelpersPlan.LateWord ? LateWordStep.Least : PushedStep.Least;
            if (!Test.Wants(name)) yield break;
            for (int tries = 1; ; tries++)
            {
                Vector2 middle = PlaceWizards(slot);
                var knights = new[] { 2f * Vector2.right, 2.5f * Vector2.up, 2.5f * Vector2.down }.Select(f => Knight(middle + f)).ToList();
                // They struck the water minion down within two seconds, before it had struck twice, in three of six tries (helpers-1 2026-12-29_20-35-49).
                knights.ForEach(knight => HarmlessEnemy.Make(knight));
                yield return NothingLeft();
                yield return NoWindMinion();
                Order("arm", kind, id, slot.ToString());
                yield return Within(ReadySec, () =>
                {
                    Wizard(slot).OverdriveProgress = 0f;
                    return HostSays("ready") && Ready(kind, id, slot) && GuestsSay("ready");
                });
                Order("go", kind, id, slot.ToString());
                yield return Within(PushedSec, () => StrikesOf(kind) >= least, "the minion may strike less often, then it is called again");
                foreach (var knight in knights) Kill(knight); // nobody to strike at any more
                yield return Within(GoneSec, () => !Shoots());
                yield return Wait(1f); // the last answer
                if (StrikesOf(kind) >= least || tries >= LastTries) break;
                Test.Note(name, $"only {StrikesOf(kind)} strikes on the host's screen in try {tries}: once more");
            }
            var problems = EachGuest.Select(guest => (kind == HelpersPlan.SetsOff ? SetsOffStep.Wrong(GuestSays(guest)) : kind == HelpersPlan.LateWord ? LateWordStep.Wrong(GuestSays(guest)) : PushedStep.Wrong(GuestSays(guest))) is string wrong ? $"{NameOf(guest)}: {wrong}" : "").Where(wrong => wrong != "").ToList();
            if (row.Versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (row.Versus ? "on" : "off"));
            if (problems.Count == 0) Test.Pass(name, $"{StrikesOf(kind)} the same: {(kind == HelpersPlan.SetsOff ? SetsOffStep.Text() : kind == HelpersPlan.LateWord ? LateWordStep.Text() : PushedStep.Text())}");
            else Test.Fail(name, string.Join("; ", problems.ToArray()));
            _done++;
            Order(Enough, kind, id, slot.ToString()); // the host's own wizard calls while no strike is counted, and now they are forgotten
            PushedStep.Arm(false);
            LateWordStep.Arm(false);
            SetsOffStep.Arm(false);
        }

        private static int StrikesOf(string kind) => kind == HelpersPlan.SetsOff ? SetsOffStep.Count : kind == HelpersPlan.LateWord ? LateWordStep.Count : PushedStep.Count;

        private IEnumerator CutsShort(string id, int slot)
        {
            string name = HelpersPlan.Named(HelpersPlan.CutShort, id, NameOf(slot));
            if (!Test.Wants(name)) yield break;
            for (int tries = 1; ; tries++)
            {
                Vector2 middle = PlaceWizards(slot);
                var knights = new[] { 2f * Vector2.right, 2.5f * Vector2.up, 2.5f * Vector2.down }.Select(f => Knight(middle + f)).ToList();
                knights.ForEach(knight => HarmlessEnemy.Make(knight));
                yield return NothingLeft();
                // One of the step before would be ended by the new cast.
                foreach (var one in SceneThings.All<WindMinion>().Where(m => !m.isEnemy).ToList()) one.DestroyMinion();
                yield return Within(GoneSec, () => !SceneThings.All<WindMinion>().Any(m => !m.isEnemy));
                PushedStep.CutsShort = true; // only the host does something else than in pushed-*
                Order("arm", HelpersPlan.Pushed, id, slot.ToString());
                yield return Within(ReadySec, () =>
                {
                    Wizard(slot).OverdriveProgress = 0f;
                    return HostSays("ready") && Ready(HelpersPlan.Pushed, id, slot) && GuestsSay("ready");
                });
                Order("go", HelpersPlan.Pushed, id, slot.ToString());
                yield return Within(PushedSec, () => PushedStep.Count >= PushedStep.Least, "the minion may spin less often, then it is called again");
                yield return Wait(1f); // the last answer
                knights.ForEach(knight => Kill(knight));
                if (PushedStep.Count >= PushedStep.Least || tries >= LastTries) break;
                Test.Note(name, $"only {PushedStep.Count} spins on the host's screen in try {tries}: once more");
            }
            var problems = EachGuest.Select(guest => PushedStep.Wrong(GuestSays(guest)) is string wrong ? $"{NameOf(guest)}: {wrong}" : "").Where(wrong => wrong != "").ToList();
            if (PushedStep.Count >= PushedStep.Least && problems.Count == 0) Test.Pass(name, $"{PushedStep.Count} the same, the last cut short: {PushedStep.Text()}");
            else Test.Fail(name, string.Join("; ", problems.ToArray()));
            _done++;
            PushedStep.CutsShort = false;
            Order(Enough, HelpersPlan.Pushed, id, slot.ToString());
            PushedStep.Arm(false);
        }

        // In versus the other wizard is there to strike at.
        private IEnumerator EndsUnheard(HelpersPlan.Row row)
        {
            string name = row.Name, id = row.Id;
            int slot = row.Slot;
            if (!Test.Wants(name)) yield break;
            for (int tries = 1; ; tries++)
            {
                Vector2 middle = PlaceWizards(slot);
                var knights = new List<Enemy>();
                if (row.Versus) PlaceEverywhere(Wizard(slot == 0 ? Guest : 0), middle + 2f * Vector2.right);
                else knights.Add(Knight(middle + 2f * Vector2.right));
                knights.ForEach(knight => HarmlessEnemy.Make(knight));
                yield return NothingLeft();
                yield return NoneOfThem();
                UnheardStep.BeforeItsName = row.Unnamed;
                Order("arm", HelpersPlan.Unheard, id, slot.ToString());
                yield return Within(ReadySec, () =>
                {
                    Wizard(slot).OverdriveProgress = 0f;
                    return HostSays("ready") && Ready(HelpersPlan.Unheard, id, slot) && GuestsSay("ready");
                });
                Order("go", HelpersPlan.Unheard, id, slot.ToString());
                yield return Within(PushedSec, () => UnheardStep.Untold >= UnheardStep.Least, "a message may fall into an attack, then the minions are called again");
                yield return NoMoreOfThem(HelpersPlan.Unheard, id, slot);
                yield return Wait(1f); // the last answer
                knights.ForEach(knight => Kill(knight));
                if (UnheardStep.Untold >= UnheardStep.Least || tries >= LastTries) break;
                Test.Note(name, $"only {UnheardStep.Untold} attacks were over before a message in try {tries}: once more");
            }
            var problems = EachGuest.Select(guest => UnheardStep.Wrong(GuestSays(guest)) is string wrong ? $"{NameOf(guest)}: {wrong}" : "").Where(wrong => wrong != "").ToList();
            if (row.Versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (row.Versus ? "on" : "off"));
            if (problems.Count == 0) Test.Pass(name, $"{UnheardStep.Count} attacks on every screen, {UnheardStep.Untold} of them over before a message told of them");
            else Test.Fail(name, string.Join("; ", problems.ToArray()));
            _done++;
            UnheardStep.Arm(false);
            UnheardStep.BeforeItsName = false;
        }

        // In versus the other wizard is there to strike at.
        private IEnumerator EndsFirst(HelpersPlan.Row row)
        {
            string name = row.Name, id = row.Id;
            int slot = row.Slot;
            if (!Test.Wants(name)) yield break;
            for (int tries = 1; ; tries++)
            {
                Vector2 middle = PlaceWizards(slot);
                var knights = new List<Enemy>();
                if (row.Versus) PlaceEverywhere(Wizard(slot == 0 ? Guest : 0), middle + 2f * Vector2.right);
                else knights.Add(Knight(middle + 2f * Vector2.right));
                knights.ForEach(knight => HarmlessEnemy.Make(knight));
                yield return NothingLeft();
                yield return NoneOfThem();
                Order("arm", HelpersPlan.Ends, id, slot.ToString());
                yield return Within(ReadySec, () =>
                {
                    Wizard(slot).OverdriveProgress = 0f;
                    return HostSays("ready") && Ready(HelpersPlan.Ends, id, slot) && GuestsSay("ready");
                });
                Order("go", HelpersPlan.Ends, id, slot.ToString());
                yield return Within(PushedSec, () => HelperEndsStep.IsProven, "a message may fall between the two, then it is done again");
                yield return Wait(0.5f); // the guest's copy comes to it before the helpers are taken away
                yield return NoMoreOfThem(HelpersPlan.Ends, id, slot);
                yield return Wait(1f); // the last answer
                knights.ForEach(knight => Kill(knight));
                if (HelperEndsStep.IsProven || tries >= LastTries) break;
                Test.Note(name, $"{HelperEndsStep.Wrong("")} in try {tries}: once more");
            }
            var problems = EachGuest.Select(guest => HelperEndsStep.Wrong(GuestSays(guest)) is string wrong ? $"{NameOf(guest)}: {wrong}" : "").Where(wrong => wrong != "").ToList();
            if (row.Versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (row.Versus ? "on" : "off"));
            if (problems.Count == 0) Test.Pass(name, $"{HelperEndsStep.Count} {HelperEndsStep.What} on every screen");
            else Test.Fail(name, string.Join("; ", problems.ToArray()));
            _done++;
            HelperEndsStep.Arm(false, false);
        }

        private IEnumerator BurstsThere(HelpersPlan.Row row)
        {
            string name = row.Name, id = row.Id;
            int slot = row.Slot;
            if (!Test.Wants(name)) yield break;
            var problems = new List<string>();
            for (int tries = 1; ; tries++)
            {
                Vector2 middle = PlaceWizards(slot);
                var knights = new List<Enemy>();
                if (row.Versus) PlaceEverywhere(Wizard(slot == 0 ? Guest : 0), middle + 2f * Vector2.right);
                else knights.Add(Knight(middle + 2f * Vector2.right));
                knights.ForEach(knight => HarmlessEnemy.Make(knight));
                yield return NothingLeft();
                yield return NoneOfThem();
                BurstStep.EndAll();
                yield return Within(GoneSec, () => !BurstStep.HasMinions);
                Order("arm", HelpersPlan.Bursts, id, slot.ToString());
                yield return Within(ReadySec, () =>
                {
                    Wizard(slot).OverdriveProgress = 0f;
                    return HostSays("ready") && Ready(HelpersPlan.Bursts, id, slot) && GuestsSay("ready");
                });
                Order("go", HelpersPlan.Bursts, id, slot.ToString());
                yield return Within(PushedSec, () => BurstStep.IsProven, "a minion may have nobody to strike at, then it is called again");
                yield return Wait(1f); // the last answer
                problems = EachGuest.Select(guest => BurstStep.Wrong(GuestSays(guest)) is string wrong ? $"{NameOf(guest)}: {wrong}" : "").Where(wrong => wrong != "").ToList();
                yield return NoMoreOfThem(HelpersPlan.Bursts, id, slot);
                BurstStep.EndAll();
                yield return Within(GoneSec, () => !BurstStep.HasMinions);
                knights.ForEach(knight => Kill(knight));
                if (problems.All(wrong => !wrong.Contains("proves nothing")) || tries >= LastTries) break;
                Test.Note(name, $"{string.Join("; ", problems.ToArray())} in try {tries}: once more");
            }
            if (row.Versus != GameController.pvpOn) problems.Add("proves nothing: hits between wizards are not " + (row.Versus ? "on" : "off"));
            if (problems.Count == 0) Test.Pass(name, $"where the host's did: {BurstStep.Text()}");
            else Test.Fail(name, string.Join("; ", problems.ToArray()));
            _done++;
            BurstStep.Arm(false);
        }

        // First the caster stops: it calls the next ones as soon as none is there, until another order comes. After ends-UseWindMinion-guest it went on calling through the load of the next
        // floor, and familiars-next-floor found two wind minions beside its familiars (helpers-2 2027-01-01_04-48-00).
        private IEnumerator NoMoreOfThem(string kind, string id, int slot)
        {
            Order(Enough, kind, id, slot.ToString());
            yield return Within(ReadySec, () => EachGuest.All(guest => GuestSays(guest) != "")); // it obeys before it answers
            yield return Within(ReadySec, () => AllFree); // a cast that had begun still sets its minions down
            yield return NoneOfThem();
        }

        private const string Enough = "enough";

        private IEnumerator NoneOfThem()
        {
            List<BasicMinion> Left() => SceneThings.All<WindMinion>().Cast<BasicMinion>().Concat(SceneThings.All<ChaosMinion>().Cast<BasicMinion>())
                .Concat(SceneThings.All<EarthMinion>().Cast<BasicMinion>()).Where(m => !m.isEnemy).ToList();
            Left().ForEach(one => one.DestroyMinion());
            yield return Within(GoneSec, () => Left().Count == 0);
        }

        // Once cast, until all is over.
        private IEnumerator Volley(string id, int slot, string kind, List<string> problems)
        {
            _ended = false;
            _endThem = kind == Last;
            // The ward of the last set-down step still threw clusters at the new knights. They counted as shots, so the minion was never called (2026-12-29_19-09-34, 242.4 s).
            yield return NothingLeft();
            Order("arm", kind, id, slot.ToString());
            yield return Within(ReadySec, () =>
            {
                Wizard(slot).OverdriveProgress = IsSignature(id) ? 100f : 0f; // the host's to give
                return HostSays("ready") && Ready(kind, id, slot) && GuestsSay("ready");
            });
            if (!GuestsSay("ready")) problems.Add("a guest is not ready");
            Order("go", kind, id, slot.ToString());
            yield return Within(AppearSec, Shoots);
            yield return Within(GoneSec, () => !Shoots());
            yield return Wait(1.5f); // the last one, and the last answer

            _endThem = false;
            if (_shots!.Count < LeastShots) problems.Add($"only {_shots.Count} on the host's screen");
            if (kind == HelpersPlan.LateShot)
            {
                foreach (int guest in EachGuest)
                {
                    if (LateShotStep.Wrong(GuestSays(guest), LeastShots) is string wrong) problems.Add($"{NameOf(guest)}: {wrong}");
                }
                yield break;
            }
            foreach (int guest in EachGuest)
                if (!SameShots(_shots, ReadShots(GuestSays(guest)))) problems.Add($"{NameOf(guest)} saw {GuestSays(guest)}");
        }

        private static int TookBack(string answer)
        {
            int at = answer.IndexOf(TookBackMark, StringComparison.Ordinal);
            return at < 0 ? 0 : int.Parse(answer.Substring(at + TookBackMark.Length).Split(' ')[0], CultureInfo.InvariantCulture);
        }

        private static string Left(string answer)
        {
            int at = answer.IndexOf(LeftMark, StringComparison.Ordinal);
            return at < 0 ? "" : answer.Substring(at + LeftMark.Length);
        }

        private static bool SameShots(List<Vector2> host, List<Vector2> guest)
        {
            if (host.Count != guest.Count) return false;
            for (int i = 0; i < host.Count; i++)
                if (Vector2.Distance(host[i], guest[i]) > SameShot) return false;
            return true;
        }

        private static string WrittenShots() => string.Join(" ", _shots!.Select(s =>
            s.x.ToString("F3", CultureInfo.InvariantCulture) + "," + s.y.ToString("F3", CultureInfo.InvariantCulture)).ToArray());

        private static List<Vector2> ReadShots(string text) => text.Split(' ').Select(s => s.Split(',')).Where(p => p.Length == 2)
            .Select(p => new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture))).ToList();

        private IEnumerator Step(string kind, string id, int slot, bool falls = false, string? atGone = null)
        {
            string name = atGone ?? HelpersPlan.Named(kind, id, NameOf(slot), falls);
            if (!Test.Wants(name)) yield break;
            var problems = new List<string>();
            Vector2 middle = PlaceWizards(slot);
            // At two units a flame seeker was there 0.04 s after it had begun to hurry, sooner than a guest can hear of it: 0 of 8 steps pace-* counted (helpers-1 2026-12-30_00-14-20).
            var knight = atGone == null ? Knight(middle + (kind == HelpersPlan.Pace ? FarOff : 2f) * Vector2.right) : null;
            var standIn = atGone != null ? new GameObject("HelpersProof-nameless") : null; // on this screen only, as a decoy that burst a moment earlier on the others
            if (standIn != null)
            {
                standIn.transform.position = middle + 2f * Vector2.right;
                GameController.enemies.Add(standIn);
            }
            var second = kind == Strong && id == Thunder ? Knight(middle + 2f * Vector2.right + 3f * Vector2.up) : null;
            if (kind == "relic")
            {
                // A copy glides to where its wizard was put. The relic came three frames after that, and the familiar appeared 1.8 units aside on the guest (helpers-4 2026-12-30_22-51-35, 238.8 s).
                yield return Within(ReadySec, () => EveryGuest(guest => guest.World.Wizards.TryGetValue(slot, out var body)
                    && Vector2.Distance(new Vector2(body.X, body.Y), Wizard(slot).transform.position) <= StandsThere));
                yield return Give(id, slot);
            }
            // It would break one before its second burst. And its first swing met all three wind seekers one frame before they had touched it, so none
            // went off (helpers 2026-12-28_06-17-01, 447.9 s). Seekers that an enemy strikes down are the steps killed-*.
            if (kind == Strong || Own.skillsDict.TryGetValue(id, out var cast) && cast is Player.UseSeekers) HarmlessEnemy.Make(knight!);

            Order("arm", kind, id, slot.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && Ready(kind, id, slot) && GuestsSay("ready"));
            if (!GuestsSay("ready")) problems.Add("a guest is not ready");
            Order("go", kind, id, slot.ToString());
            yield return Within(AppearSec, () => _seen.Count > 0 && EachGuest.All(guest => GuestSees(guest).Count > 0));

            float until = Time.unscaledTime + FightSec, apartSince = -1f, longestApart = 0f, fallsFrom = Time.unscaledTime + SettledSec;
            int charged = 0;
            yield return Until("helpers-fight", FightSec + 5f, () =>
            {
                if (falls && charged >= 0)
                {
                    if (Time.unscaledTime < fallsFrom || charged == 0) charged = FamiliarCharge.Charges;
                    else if (FamiliarCharge.Charges > charged)
                    {
                        Kill(knight!); // in the frame in which the next charge begins
                        charged = -1;
                        until = Time.unscaledTime + ShownSec;
                    }
                }
                bool apart = EachGuest.SelectMany(GuestSees).Any(g => _seen.TryGetValue(g.Key, out var own) && !own.Gone && !g.Value.Gone && Vector2.Distance(own.At, g.Value.At) > MostApart);
                apartSince = !apart ? -1f : apartSince < 0f ? Time.unscaledTime : apartSince;
                if (apart) longestApart = Mathf.Max(longestApart, Time.unscaledTime - apartSince);
                return Time.unscaledTime >= until;
            });
            if (longestApart > ApartSec) problems.Add($"more than {MostApart} units apart for {longestApart:F1} s");

            if (kind == "relic") Order("take", kind, id, slot.ToString());
            yield return Within(GoneSec, () => _seen.Values.All(s => s.Gone) && EachGuest.All(guest => GuestSees(guest).Values.All(s => s.Gone)));
            yield return Wait(0.5f); // the last answer
            if (_seen.Count == 0) problems.Add("none on the host's screen");
            if (falls && charged >= 0) problems.Add("proves nothing: no charge began after the first");
            if (_seen.Values.Where(s => s.Name != Charges).Sum(s => s.Strikes) == 0) problems.Add("none struck");
            if (_seen.Values.Any(s => s.Name != Charges && typeof(ChargeFamiliar).IsAssignableFrom(typeof(ChargeFamiliar).Assembly.GetType(s.Name))) && !_seen.Values.Any(s => s.Name == Charges))
                problems.Add("proves nothing: the familiar never charged on the host's screen");
            if (kind == Strong && id == Flame && _bursts <= _seen.Values.Count(s => s.Name != Bursts)) problems.Add($"proves nothing: {_bursts} bursts, so none went off twice");
            if (kind == HelpersPlan.Pace && !_seen.Values.Any(s => s.Name == Hurry)) problems.Add("proves nothing: no seeker hurried on the host's screen");
            if (Places(kind, id) && _places.Count == 0) problems.Add("proves nothing: no seeker went off on the host's screen");
            if (kind == "relic" && _places.Count == 0) problems.Add("proves nothing: no charge flew on the host's screen");
            float furthest = 0f;
            foreach (int guest in EachGuest)
            {
                Judge(problems, NameOf(guest), GuestSees(guest));
                furthest = Mathf.Max(furthest, JudgePlaces(problems, NameOf(guest), GuestPlaces(guest)));
            }
            if (kind == Strong && id == Thunder && !_seen.Values.Any(s => s.Name == Leaps)) problems.Add("proves nothing: no seeker leapt on the host's screen");
            if (kind == "relic" && !_places.Any(p => p.Key.StartsWith("charge#", StringComparison.Ordinal) && p.Value.magnitude < Shorter))
                problems.Add("proves nothing: no charge on the host's screen was shorter than its reach");
            string detail = Everybody() + (Places(kind, id) ? $"; {_places.Count} went off, at most {furthest:F2} units apart" : kind == "relic" ? $"; {_places.Count} charges, their ways at most {furthest:F2} apart" : "");
            if (problems.Count == 0) Test.Pass(name, detail);
            else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
            _done++;

            if (charged >= 0 && knight != null) Kill(knight);
            if (standIn != null)
            {
                GameController.enemies.Remove(standIn);
                UnityEngine.Object.Destroy(standIn);
            }
            if (second != null) Kill(second);
            yield return Wait(1f);
        }

        // Nobody to hunt is there: they stay around their wizard.
        private IEnumerator Killed(string id, int slot)
        {
            if (!Test.Wants($"{Slain}-{id}-{NameOf(slot)}")) yield break;
            var problems = new List<string>();
            PlaceWizards(slot);
            Order("arm", Slain, id, slot.ToString());
            yield return Within(ReadySec, () => HostSays("ready") && Ready(Slain, id, slot) && GuestsSay("ready"));
            if (!GuestsSay("ready")) problems.Add("a guest is not ready");
            Order("go", Slain, id, slot.ToString());
            yield return Within(AppearSec, () => _seen.Count > 0 && EachGuest.All(guest => GuestSays(guest).StartsWith("there", StringComparison.Ordinal)));
            yield return Wait(1f);
            var seeker = _seen.Values.FirstOrDefault(s => !s.Gone && s.Helper is Seeker)?.Helper;
            if (seeker == null) problems.Add("proves nothing: no seeker to strike down");
            else seeker.health.TakeDamage(new AttackInfo { skillID = "HelpersTest", damage = 99999 });
            yield return Wait(1f);
            foreach (int guest in EachGuest)
                if (GuestSays(guest) != SlainAnswer(1, 1)) problems.Add($"{NameOf(guest)}: {GuestSays(guest)}");
            string name = $"{Slain}-{id}-{NameOf(slot)}";
            if (problems.Count == 0) Test.Pass(name, "the number and the look of the blow came after its death");
            else Test.Fail(name, string.Join("; ", problems.ToArray()));
            _done++;
            yield return Within(GoneSec, () => _seen.Values.All(s => s.Gone));
            yield return Wait(1f);
        }

        private static string SlainAnswer(int numbers, int looks) => $"there: {numbers} numbers, {looks} looks after the death";

        private string Everybody() => $"host {Describe(_seen)}; "
            + string.Join("; ", EachGuest.Select(guest => $"{NameOf(guest)} {Describe(GuestSees(guest))}").ToArray());

        private void Judge(List<string> problems, string who, Dictionary<int, Seen> guest)
        {
            foreach (var pair in _seen)
            {
                if (!pair.Value.Gone) problems.Add($"{pair.Key} is still on the host's screen");
                if (!guest.TryGetValue(pair.Key, out var there)) { problems.Add($"{pair.Key} never on {who}'s screen"); continue; }
                if (there.Name != pair.Value.Name) problems.Add($"{pair.Key} is {there.Name} on {who}'s screen");
                if (!there.Gone) problems.Add($"{pair.Key} is still on {who}'s screen");
                if (pair.Value.Name == Hurry ? there.Strikes < pair.Value.Strikes : Math.Abs(there.Strikes - pair.Value.Strikes) > (pair.Value.Name == Bursts || pair.Value.Name == Leaps || pair.Value.Name == Charges ? 0 : 1) || (pair.Value.Strikes > 0 && there.Strikes == 0))
                    problems.Add($"{pair.Key} struck {pair.Value.Strikes} times on the host's screen, {there.Strikes} on {who}'s");
            }
            foreach (int more in guest.Keys.Where(id => !_seen.ContainsKey(id))) problems.Add($"{more} only on {who}'s screen");
        }

        // Those whose burst or wave is where the seeker is, and the leaps of thunder seekers. An ordinary one strikes where its target is.
        private static bool Places(string kind, string id) => id == Flame || (id == Ice || id == Thunder) && kind == Strong || id == "UseWindSeekers" || id == "UseEarthSeekers";

        private static float JudgePlaces(List<string> problems, string who, Dictionary<string, Vector2> guest)
        {
            float furthest = 0f;
            foreach (var pair in _places)
            {
                if (!guest.TryGetValue(pair.Key, out var there) && pair.Key == "charge#" + _places.Count && _places.Count > 1) continue; // its relic was taken away as it began
                if (!guest.TryGetValue(pair.Key, out there)) { problems.Add($"{pair.Key} did not go off on {who}'s screen"); continue; }
                float apart = Vector2.Distance(pair.Value, there);
                furthest = Mathf.Max(furthest, apart);
                if (apart > SameBurst) problems.Add($"{pair.Key} went off {apart:F2} units away on {who}'s screen");
            }
            foreach (string more in guest.Keys.Where(k => !_places.ContainsKey(k) && k != "charge#" + (_places.Count + 1))) problems.Add($"{more} went off only on {who}'s screen");
            return furthest;
        }

        private IEnumerator NextFloor(List<string> relics)
        {
            if (!Test.Wants("familiars-next-floor")) yield break;
            foreach (int slot in Everyone) yield return Give(relics[slot], slot);
            yield return Wait(2f);
            yield return Load(NextScene);
            Order("arm", "relic", relics[0], "0");
            yield return Within(ReadySec, () => HostSays("ready") && GuestsSay("ready"));
            Order("go", "relic", relics[0], "0");
            int wanted = Guests + 1;
            yield return Within(AppearSec, () => _seen.Count == wanted && EachGuest.All(guest => GuestSees(guest).Count == wanted));
            yield return Wait(1f);
            bool same = _seen.Count == wanted && EachGuest.Select(GuestSees).All(guest => guest.Count == wanted
                && _seen.All(s => guest.TryGetValue(s.Key, out var there) && there.Name == s.Value.Name));
            string detail = Everybody();
            _done++;
            if (same) Test.Pass("familiars-next-floor", detail);
            else Test.Fail("familiars-next-floor", detail);
        }

        private const float StandsThere = 0.3f;

        private static IEnumerator Give(string relic, int slot)
        {
            LootManager.DropItem(Wizard(slot).transform.position, 1, relic, false, 0f);
            var drop = SceneThings.All<ItemDrop>().FirstOrDefault(d => d.itemID == relic);
            yield return Wait(0.05f);
            if (drop != null) drop.OnInteract(Wizard(slot));
        }

        private static string Describe(Dictionary<int, Seen> all) =>
            string.Join(" ", all.Select(s => $"{s.Key}={s.Value.Name}x{s.Value.Strikes}{(s.Value.Gone ? "" : "+")}").ToArray());

        // -- Both copies -------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            string scene = SceneManager.GetActiveScene().name;
            if (_room == null && (scene == RoomScene || scene == NextScene)) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private bool Ready(string kind, string id, int slot) => AllFree
            && (kind == "relic" ? Wizard(slot).inventory.ContainsItem(id) : PlayerConfigSync.Is(Wizard(slot).assignedSkills[ArcanaSlot], Arcana(kind, id)))
            && (kind != "shots" || Wizard(slot).overdriveReady == IsSignature(id))
            && (!(kind == "shots" || kind == Last || kind == HelpersPlan.LateShot || kind == HelpersPlan.Pushed || kind == HelpersPlan.LateWord || kind == HelpersPlan.SetsOff) || !Shoots());

        // The big minion is what the signature calls, and the falcon calls others only as one.
        private static bool IsSignature(string id) => id == BigMinion || id == Falcon;

        private static RunArcana Arcana(string kind, string id)
        {
            bool signature = kind == "shots" && IsSignature(id);
            return new RunArcana { Id = id, Upgraded = signature || kind == Strong || kind == HelpersPlan.Ends && id == HelpersPlan.EarthMinion, Signature = signature };
        }

        // Of the steps before.
        private IEnumerator NothingLeft()
        {
            yield return Within(GoneSec, () => !Shoots());
            yield return Within(FightSec, () => !_setDown.Stands, "what is set down and does not count as shooting may last longer");
        }

        // Something is there whose shots count.
        private static bool Shoots() => SceneThings.One<ChaosWard>() != null || SceneThings.One<WindFalcon>() != null
            || SceneThings.All<ChaosMinion>().Any(m => m.isUltimate)
            || SceneThings.All<FireMinion>().Any(m => !m.isEnemy) || SceneThings.All<LightningMinion>().Any(m => !m.isEnemy)
            || SceneThings.All<WaterMinion>().Any(m => !m.isEnemy)
            || LateShotStep.IsOn && SceneThings.All<WindMinion>().Any(m => !m.isEnemy);

        private static void ListenForShots()
        {
            if (_shots != null) return;
            _shots = new List<Vector2>();
            var harmony = new Harmony("wol.autotest.helpers");
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), "CreateBurst", new[] { typeof(Vector3), typeof(AttackInfo), typeof(float) }),
                postfix: new HarmonyMethod(typeof(HelpersProof), nameof(EarthBurstMade)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosMinion), "CreateLaserBeam"), postfix: new HarmonyMethod(typeof(HelpersProof), nameof(Laser)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosWard), "CreateChaosCluster"), postfix: new HarmonyMethod(typeof(HelpersProof), nameof(Cluster)));
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HelpersProof), name);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderSeeker), "HandleCollision"), postfix: Own(nameof(ThunderSeekerStrikes)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderSeeker), "CreateLightningStream"), postfix: Own(nameof(ThunderSeekerLeaps)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SeekerSync), "ShowLeap"), postfix: Own(nameof(Leapt)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FlameBurst), "CreateBurst", new[] { typeof(Vector3), typeof(AttackInfo), typeof(float), typeof(bool) }),
                postfix: Own(nameof(FlameBurstMade)));
            foreach (var type in new[] { typeof(FlameSeeker), typeof(IceSeeker), typeof(WindSeeker) })
                harmony.Patch(AccessTools.DeclaredMethod(type, "HandleCollision"), prefix: Own(nameof(Touches)), postfix: Own(nameof(Touched)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthSeeker.EarthSeekerIdleState), "CreateBurst"), prefix: Own(nameof(Lands)), postfix: Own(nameof(Touched)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindBurst), "CreateBurst", new[] { typeof(Vector3), typeof(AttackInfo), typeof(float) }),
                postfix: Own(nameof(WindBurstMade)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(IceSeeker), "CreateIceWave"), postfix: Own(nameof(IceWaveMade)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindFalcon), "Dive"), prefix: Own(nameof(DiveBegins)), postfix: Own(nameof(Dived)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindFalcon), "Reposition"), postfix: Own(nameof(FalconTurned)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FireMinion.FireMinionAttackState), "OnEnter"), postfix: Own(nameof(AttackBegins)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FireMinion.FireMinionAttackState), "FireProjectile"), postfix: Own(nameof(Fired)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningMinion.LightningMinionAttackState), "FireLightningStream"), postfix: Own(nameof(Struck)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterMinion.WaterMinionAttackState), "ShootProjectiles"), postfix: Own(nameof(VolleyShot)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterMinion.WaterMinionAttackState), "OnEnter"), postfix: Own(nameof(WaterWindsUp)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindMinion.WindMinionAttackState), "OnEnter"), postfix: Own(nameof(WindWindsUp)));
            var beforeItIsSet = Own(nameof(WindSpins));
            beforeItIsSet.priority = Priority.First; // MinionStrikes puts it to the host's place for this one call
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WindMinion.WindMinionAttackState), "FixedUpdate"), prefix: beforeItIsSet, postfix: Own(nameof(WindSpun)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LightningMinion.LightningMinionAttackState), "FixedUpdate"), prefix: Own(nameof(Comes)), postfix: Own(nameof(HasCome)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BasicMinion), "Update"), prefix: Own(nameof(WouldStrike)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "FixedUpdate"), postfix: Own(nameof(RockMoves)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ShotTakeBack), "GoOut"), prefix: Own(nameof(TakesBack)));
        }

        // Every screen for itself: how far under the ground the rock of an earth minion was in its leaps.
        private static int _rockSteps;
        private static float _rockUnder;
        private static readonly AccessTools.FieldRef<ThrownItem, Transform?> RockOf = AccessTools.FieldRefAccess<ThrownItem, Transform?>("spriteTrans");
        private static readonly AccessTools.FieldRef<ThrownItem, float> GroundOf = AccessTools.FieldRefAccess<ThrownItem, float>("landedHeight");

        private static void RockMoves(ThrownItem __instance)
        {
            if (!__instance.throwInitiated || __instance.throwComplete || !(RockOf(__instance) is Transform rock) || __instance.GetComponent<EarthMinion>() == null) return;
            _rockSteps++;
            _rockUnder = Mathf.Max(_rockUnder, GroundOf(__instance) - rock.localPosition.y);
        }

        // As when its time is up: "Dead" is queued, and the game changes the state instead of running the attack. That is in
        // the next frame, and messages go out 20 times a second at the end of a frame: most such attacks no guest hears of.
        // So it is one that begins in a frame with a message.
        private static void AttackBegins(FireMinion ___parent)
        {
            if (!_endThem || !NetManager.IsHost || ___parent.isEnemy) return;
            _attacks.TryGetValue(___parent, out int before);
            _attacks[___parent] = before + 1;
            if (before < LeastShots || _ended || !EnemyTrack.IsDue(EnemyStateSync.SinceSend, Time.unscaledDeltaTime)) return;
            _ended = true;
            ___parent.DestroyMinion();
        }

        private static readonly AccessTools.FieldRef<LightningMinion.LightningMinionAttackState, bool>
            Arrived = AccessTools.FieldRefAccess<LightningMinion.LightningMinionAttackState, bool>("moveCompleted"),
            HasStruck = AccessTools.FieldRefAccess<LightningMinion.LightningMinionAttackState, bool>("attackCompleted");
        private static readonly AccessTools.FieldRef<LightningMinion.LightningMinionAttackState, int> WindupOf =
            AccessTools.FieldRefAccess<LightningMinion.LightningMinionAttackState, int>("delayStopwatchID");

        private static readonly AccessTools.FieldRef<WaterMinion.WaterMinionAttackState, bool> HasShot =
            AccessTools.FieldRefAccess<WaterMinion.WaterMinionAttackState, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<WaterMinion.WaterMinionAttackState, int> WaterWindup =
            AccessTools.FieldRefAccess<WaterMinion.WaterMinionAttackState, int>("delayStopwatchID");

        // Here the game looks whether its time is up, right before its state runs.
        private static void WouldStrike(BasicMinion __instance)
        {
            if (!_endThem || _ended || !NetManager.IsHost || __instance.isEnemy || _shots!.Count < LeastShots) return;
            var state = __instance.fsm?.currentState;
            if (state is LightningMinion.LightningMinionAttackState attack)
            {
                if (!Arrived(attack) || HasStruck(attack) || !ChaosStopwatch.Check(WindupOf(attack))) return;
            }
            else if (!(state is WaterMinion.WaterMinionAttackState volley) || HasShot(volley) || !ChaosStopwatch.Check(WaterWindup(volley))) return;
            _ended = true;
            __instance.DestroyMinion();
        }

        private static void Struck(LightningMinion ___parent)
        {
            if (!___parent.isEnemy) _shots!.Add(new Vector2(_shots.Count + 1, 0f)); // only how many
            LateShotStep.LetsOff(___parent);
        }

        // One of the volley stands for all of it.
        private static void VolleyShot(WaterMinion ___parent, Projectile ___currentWP)
        {
            if (___parent.isEnemy) return;
            _flying.Add(___currentWP);
            _shots!.Add(new Vector2(_flying.Count, 0f)); // only how many
            LateShotStep.LetsOff(___parent);
        }

        private const float LateBySec = 0.15f;

        // It winds up from the step in which it is close enough.
        private static void Comes(LightningMinion.LightningMinionAttackState __instance, out bool __state) => __state = Arrived(__instance);

        private static void HasCome(LightningMinion.LightningMinionAttackState __instance, LightningMinion ___parent, bool __state)
        {
            if (!__state && Arrived(__instance)) WindsUp(___parent, WindupOf(__instance));
        }

        private static void WaterWindsUp(WaterMinion.WaterMinionAttackState __instance, WaterMinion ___parent) => WindsUp(___parent, WaterWindup(__instance));

        private static void WindWindsUp(WindMinion ___parent, int ___windupStopwatchID) => WindsUp(___parent, ___windupStopwatchID);

        // Where its body is as its spin begins, or null.
        private static void WindSpins(WindMinion ___parent, bool ___windupComplete, out Vector2? __state) => __state = ___windupComplete ? (Vector2?)null : (Vector2)___parent.transform.position;

        private static void WindSpun(WindMinion ___parent, bool ___windupComplete, Vector2? __state)
        {
            if (!LateShotStep.IsOn || ___parent.isEnemy || !___windupComplete || __state == null) return;
            _shots!.Add(new Vector2(_shots.Count + 1, 0f)); // only how many
            LateShotStep.LetsOff(___parent, __state);
        }

        private static void WindsUp(BasicMinion minion, int clock)
        {
            if (!LateShotStep.IsOn || minion.isEnemy || NetManager.IsHost || !ChaosStopwatch.entries.TryGetValue(clock, out var windup)) return;
            // The spin of a wind minion touches once more here: first the host's blow comes, and then this one, held up (helpers-1 2026-12-30_09-47-29, 50.9 s).
            Diagnostics.SyncRecorder.StepApart(LateShotStep.Said, more: minion is WindMinion ? "snd/ImpactAir,cos/HitSparkEmitter" : "");
            windup.endTime += LateBySec;
        }

        private static void Fired(FireMinion ___parent, Projectile ___currentProj)
        {
            if (___parent.isEnemy) return;
            _flying.Add(___currentProj);
            _shots!.Add(new Vector2(_flying.Count, 0f)); // only how many
        }

        private static void TakesBack(Projectile shot)
        {
            if (!_flying.Remove(shot)) return;
            _shots!.RemoveAt(_shots.Count - 1);
            _tookBack++;
            if (shot is FireMinionProjectile fire) _goneIn[fire] = Time.frameCount;
        }

        // In the next frame. The game removes the object itself half a second later.
        private static void LookForWhatIsLeft()
        {
            foreach (var shot in _goneIn.Where(g => Time.frameCount > g.Value).Select(g => g.Key).ToList())
            {
                _goneIn.Remove(shot);
                if (shot == null || !shot.gameObject.activeInHierarchy) continue;
                var smoke = Smoke(shot);
                if (shot.projectileSpriteRenderer.enabled) _left += "picture+";
                if (shot.attackBox.gameObject.activeInHierarchy) _left += "blow+";
                if (smoke != null && Smokes(smoke)) _left += "smoke+";
                if (shot.rigidbody2D.velocity != Vector2.zero) _left += "flight+";
            }
        }

        private static void Touches(Seeker __instance) => _touching = __instance;

        private static void Lands(EarthSeeker ___parent) => _touching = ___parent;

        private static void Touched() => _touching = null;

        private static void WentOff(Vector2 at)
        {
            var netId = _touching != null ? _touching.GetComponent<EnemyNetId>() : null; // a guest's is off the list as it goes off
            _touching = null; // one touch, one burst
            if (netId == null) return;
            int id = netId.Id;
            _places[$"{id}#{_places.Keys.Count(k => k.StartsWith(id + "#", StringComparison.Ordinal)) + 1}"] = at;
        }

        private static void EarthBurstMade(Vector3 __0)
        {
            _bursts++;
            WentOff(__0);
        }

        private static void WindBurstMade(Vector3 __0) => WentOff(__0);

        // A unit along its way, so that a wave that goes another way is somewhere else.
        private static void IceWaveMade(IceWaveBase ___currentIW) => WentOff((Vector2)___currentIW.transform.position + ___currentIW.moveVector);

        private static void ThunderSeekerLeaps(ThunderSeeker __instance, Vector2 __0, Vector2 __1)
        {
            if (!__instance.isEnemy) Leapt(__0, __1);
        }

        // The host's by the game, a guest's by the host's word: the words come in the same order.
        private static void Leapt(Vector2 __0, Vector2 __1)
        {
            _leaps++;
            _places[$"leap#{_leaps}"] = __0;
            _places[$"leap#{_leaps}-end"] = __1;
        }

        // Without the fix (SeekerSync.Chains with "!seeker.isEmpowered") a guest's can strike twice, at its own touch and at the host's.
        private static void ThunderSeekerStrikes(ThunderSeeker __instance, Entity __0, bool __runOriginal)
        {
            if (__runOriginal && __0 != null && !__instance.isEnemy && !__instance.isEmpowered) _bursts++;
        }

        private static void FlameBurstMade(Vector3 __0, AttackInfo __1)
        {
            WentOff(__0);
            if (__1 != null && __1.skillID == Flame) _bursts++;
        }

        // It rolls to which side of its target it dives. The five of a signature do so in any order. The last dive is only there if the
        // one before touched nobody, which every screen finds for itself.
        private static void DiveBegins(int ___hitCount, out int __state) => __state = ___hitCount;

        private static void Dived(WindFalcon __instance, int ___hitCount, int ___maxHits, int ___distIndex, int __state)
        {
            if (___hitCount == __state || ___hitCount >= ___maxHits) return;
            // What tells it apart, cut to what a float holds exactly; 0: nothing does.
            FalconDid(__instance, 10f * ___hitCount + ___distIndex);
            if (NetManager.IsHost) return;
            Diagnostics.SyncRecorder.StepApart("the falcon dived elsewhere");
            __instance.transform.position += Aside * Vector3.up; // as if its target had been elsewhere here
        }

        // The last but one is left out: a touch on the way there can end it, which every screen finds for itself.
        private static void FalconTurned(WindFalcon __instance, bool ___repositioning, int ___hitCount, int ___maxHits)
        {
            if (___repositioning || ___hitCount >= ___maxHits - 1) return;
            Vector2 at = __instance.transform.position;
            FalconDid(__instance, 2000f * ___hitCount + at.x);
            FalconDid(__instance, 2000f * ___hitCount + 1000f + at.y);
        }

        private const float Aside = 2f;

        private static void FalconDid(WindFalcon falcon, float what)
        {
            _shots!.Add(new Vector2(WolMultiplayer.AttackDice.SeedOf(falcon) & 0xFFFF, what));
            _shots.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        }

        private static void Laser(ChaosMinion __instance, Vector2 __1)
        {
            if (__instance.isUltimate) _shots!.Add(__1);
        }

        private static void Cluster(Vector2 __1) => _shots!.Add(__1);

        // order: number, stage, kind, id, slot of the owner
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Everyone.Any(i => Wizard(i) == null)) return;
            foreach (int i in Everyone) Wizard(i).health.invulnerable = true;
            if (!Test.IsHostRole && SceneManager.GetActiveScene().name == RoomScene)
                KeepKnightsAlive(_survive, true);
            ListenForShots();
            string kind = order[2], id = order[3];
            int slot = int.Parse(order[4]);
            if (kind == SetDownStep.Kind)
            {
                bool mine = slot == InputCapture.LocalSlot;
                if (order[1] == "arm")
                {
                    if (isNew)
                    {
                        _cast = false;
                        _isDash = Own.skillsDict[id].isDash;
                        _setDown.Arm(id);
                        if (mine) Equip(Arcana(kind, id), _isDash ? DashSlot : ArcanaSlot);
                    }
                    if (!AllFree || !PlayerConfigSync.Is(Wizard(slot).assignedSkills[_isDash ? DashSlot : ArcanaSlot], Arcana(kind, id))) return;
                    Wizard(slot).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    return;
                }
                if (isNew) _setDown.Go(!Test.IsHostRole && mine ? Wizard(slot) : null);
                _setDown.Look();
                _cast = mine && !_setDown.HasBegun;
                if (_setDown.IsSaid) Answer(order, _setDown.Said);
                return;
            }
            _isDash = false;
            if (kind == SentryAimStep.Kind)
            {
                bool mine = slot == InputCapture.LocalSlot, versus = id == "versus", shields = versus && Test.IsHostRole;
                if (isNew) _cast = false;
                if (order[1] == "arm")
                {
                    if (isNew)
                    {
                        _aims.Arm();
                        if (mine) Equip(Arcana(kind, SentryAimStep.Sentry));
                        else if (shields) Equip(Arcana(kind, SentryAimStep.Shield));
                    }
                    if (!Ready(kind, SentryAimStep.Sentry, slot) || versus && !Ready(kind, SentryAimStep.Shield, 0)) return;
                    foreach (int i in Everyone) Wizard(i).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                }
                else if (order[1] == SentryAimStep.Stand)
                {
                    _aims.Put(versus, Wizard(0).transform.position);
                    _cast = shields && !_aims.IsOut;
                    if (_aims.Stands) Answer(order, SentryAimStep.Stand);
                }
                else if (order[1] == "free")
                {
                    if (isNew) _aims.Free();
                }
                else
                {
                    _aims.Look();
                    _cast = mine && !_aims.HasBegun;
                    if (now < _answerAt) return;
                    _answerAt = now + AnswerSec;
                    Answer(order, _aims.Text());
                }
                return;
            }
            if (HuntStep.Is(kind))
            {
                bool mine = slot == InputCapture.LocalSlot;
                if (order[1] == "arm")
                {
                    if (isNew)
                    {
                        _cast = false;
                        _hunt.Arm(kind, Test.IsHostRole);
                        if (mine) Equip(Arcana(kind, id));
                    }
                    if (!Ready(kind, id, slot)) return;
                    Wizard(slot).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    return;
                }
                if (order[1] == "free")
                {
                    _cast = false;
                    if (isNew) _hunt.Free();
                    return;
                }
                _hunt.Look(Seekers());
                _cast = mine && !_hunt.HasBegun;
                if (now < _answerAt) return;
                _answerAt = now + AnswerSec;
                Answer(order, _hunt.Text());
                return;
            }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = false;
                    _asksForRock |= id == HelpersPlan.EarthMinion;
                    string what = $"{kind}|{id}|{slot}";
                    _tryOf = what == _tried ? _tryOf + 1 : 1;
                    _tried = what;
                    bool late = !Test.IsHostRole && kind == Last && id == Fire && _tryOf > 1;
                    if (late != EnemyStateSync.DeathLate > 0f) Diagnostics.SyncRecorder.DeathsLate(DeathLate, late);
                    EnemyStateSync.DeathLate = late ? DeathLate : 0f;
                    MinionStrikes.WaitedInVain = late || !Test.IsHostRole && kind == HelpersPlan.LateWord;
                    LateWordStep.Arm(kind == HelpersPlan.LateWord);
                    SetsOffStep.Arm(kind == HelpersPlan.SetsOff);
                    _hurried.Clear();
                    _hurrySince.Clear();
                    _blind.Clear();
                    _hurriesAlone = 0;
                    HitNumbers.LateFor = !Test.IsHostRole && kind == Slain ? NumbersLate : 0f;
                    HitNumbers.OverNobody = HitLooks.OverNobody = 0;
                    _seen.Clear();
                    _bursts = _leaps = _turnedAlone = _posed = 0;
                    _growing.Clear();
                    _told.Clear();
                    _places.Clear();
                    _touching = null;
                    _shots!.Clear();
                    PushedStep.Arm(kind == HelpersPlan.Pushed);
                    LateShotStep.Arm(kind == HelpersPlan.LateShot);
                    UnheardStep.Arm(kind == HelpersPlan.Unheard);
                    HelperEndsStep.Arm(kind == HelpersPlan.Ends, id == HelpersPlan.EarthMinion);
                    BurstStep.Arm(kind == HelpersPlan.Bursts);
                    if (!LateShotStep.IsOn) Diagnostics.SyncRecorder.StepOver(LateShotStep.Said);
                    _flying.Clear();
                    _attacks.Clear();
                    _tookBack = 0;
                    _left = "";
                    _goneIn.Clear();
                    _blowLeft = 0;
                    FamiliarCharge.Charges = 0;
                    FamiliarCharge.Ways.Clear();
                    FamiliarCharge.Mirrored = !Test.IsHostRole && kind == "relic";
                    FamiliarCharge.Raised = Test.IsHostRole && kind == "relic" ? Height : 0f;
                    FamiliarCharge.Blind = !Test.IsHostRole && kind == "relic" && slot == Guest;
                    if (kind != "relic" && slot == InputCapture.LocalSlot) Equip(Arcana(kind, id));
                }
                if (!Ready(kind, id, slot)) return;
                Wizard(slot).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            // The guest's had come back since "arm", as the host's word: its press was a cast on the host's screen only (rehearsal 2026-12-31_14-33-24, 73.7 s).
            if (isNew && order[1] == "go" && kind == HelpersPlan.Unheard) Wizard(slot).cooldownManager.ResetCooldowns();
            if (isNew && order[1] == "take") Wizard(slot).inventory.RemoveItem(id, true, false);
            Watch();
            LateWordStep.Look();
            UnheardStep.Look();
            HelperEndsStep.Look();
            BurstStep.Look();
            if (!Test.IsHostRole) TellToTurn();
            if (_goneIn.Count > 0) LookForWhatIsLeft();
            if ((id == "UseEarthSeekers" || id == Thunder || kind == Strong && id == Flame) && _bursts > 0) _seen[-1] = new Seen { Name = Bursts, Strikes = _bursts, Gone = true };
            if (_leaps > 0) _seen[-2] = new Seen { Name = Leaps, Strikes = _leaps, Gone = true };
            if (kind == "relic" && FamiliarCharge.Charges > 0) _seen[-4] = new Seen { Name = Charges, Strikes = FamiliarCharge.Charges, Gone = true };
            for (int i = 0; kind == "relic" && i < FamiliarCharge.Ways.Count; i++) _places[$"charge#{i + 1}"] = FamiliarCharge.Ways[i];
            if (_blowLeft > 0) _seen[-5] = new Seen { Name = "blow-left-on", Strikes = _blowLeft, Gone = true };
            if (_turnedAlone > 0) _seen[-3] = new Seen { Name = "turned-by-itself", Strikes = _turnedAlone, Gone = true };
            if (kind == HelpersPlan.Pace) LookAtPace();
            if (_hurried.Count > 0) _seen[-7] = new Seen { Name = Hurry, Strikes = _hurried.Count, Gone = true };
            if (_hurriesAlone > 0) _seen[-8] = new Seen { Name = "hurries-by-itself", Strikes = _hurriesAlone, Gone = true };
            LookAtPoses();
            if (_posed > 0) _seen[-6] = new Seen { Name = "in-its-pose-too-early", Strikes = _posed, Gone = true };
            _cast = order[1] == "go" && kind != "relic" && slot == InputCapture.LocalSlot
                && (kind == "shots" || kind == Last || kind == HelpersPlan.LateShot ? _shots!.Count == 0 && !Shoots() : _seen.Count == 0);
            if (kind == HelpersPlan.Pushed || kind == HelpersPlan.LateWord || kind == HelpersPlan.SetsOff) _cast = slot == InputCapture.LocalSlot && StrikesOf(kind) == 0;
            if (kind == HelpersPlan.Unheard) _cast = slot == InputCapture.LocalSlot && !HasMinions();
            if (kind == HelpersPlan.Ends)
            {
                _cast = order[1] == "go" && slot == InputCapture.LocalSlot && !HasMinions() && !HelperEndsStep.IsDone;
                if (!HasMinions()) Wizard(slot).cooldownManager.ResetCooldowns(); // it calls the next one at once
            }
            if (kind == HelpersPlan.Bursts)
            {
                _cast = order[1] == "go" && slot == InputCapture.LocalSlot && !BurstStep.HasMinions && !BurstStep.IsProven;
                if (!BurstStep.HasMinions) Wizard(slot).cooldownManager.ResetCooldowns(); // it calls the next one at once
            }
            if (order[1] == Enough) _cast = false;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, kind == HelpersPlan.Unheard ? UnheardStep.Count.ToString() : kind == HelpersPlan.Ends ? HelperEndsStep.Count.ToString() : kind == HelpersPlan.Bursts ? BurstStep.Text() : kind == HelpersPlan.Pushed ? PushedStep.Text() : kind == HelpersPlan.SetsOff ? SetsOffStep.Text() : kind == HelpersPlan.LateWord ? LateWordStep.Text() : kind == HelpersPlan.LateShot ? LateShotStep.Text() : kind == Slain ? _seen.Count == 0 ? "" : SlainAnswer(HitNumbers.OverNobody, HitLooks.OverNobody) : kind == Last ? $"{WrittenShots()} {TookBackMark}{_tookBack} {LeftMark}{_left}" : kind == "shots" || kind == HelpersPlan.LateShot ? WrittenShots() : Written());
        }

        private static bool HasMinions() => SceneThings.All<WindMinion>().Any(m => !m.isEnemy) || SceneThings.All<ChaosMinion>().Any(m => !m.isEnemy)
            || SceneThings.All<EarthMinion>().Any(m => !m.isEnemy);

        private static readonly System.Reflection.MethodInfo Move = AccessTools.DeclaredMethod(typeof(Seeker.SeekerIdleState), "HandleMovement");
        private readonly HashSet<Seeker> _told = new HashSet<Seeker>();
        private const string Charges = "charges", Hurry = "hurry";
        private const float SeesNobody = 0.01f; // units
        private readonly HashSet<int> _hurried = new HashSet<int>(); // seekers that did, on this screen in this step
        private readonly Dictionary<int, float> _hurrySince = new Dictionary<int, float>(); // host
        private const float FarOff = 6f; // units: with that way a seeker hurries for longer than ToldSec, and it still sees its target (10)
        private const float ToldSec = 0.1f; // two messages: one that goes off sooner can be gone before a guest hears that it hurries. A guest may have more than the host counts
        private readonly HashSet<int> _blind = new HashSet<int>();
        private int _hurriesAlone;

        private void LookAtPace()
        {
            foreach (var puppet in Known())
            {
                if (!(puppet.Entity is Seeker seeker) || seeker.fsm?.currentStateName != "Idle") continue;
                if (!Test.IsHostRole && _blind.Add(puppet.Id))
                {
                    Diagnostics.SyncRecorder.StepApart("the guest's seeker sees nobody");
                    seeker.homingRadius = SeesNobody;
                    // As if its own look had found somebody: over in the same call, so that no picture shows it.
                    if (!puppet.Hurries && Pace.GetValue(seeker.fsm.currentState) is NumVarStatMod pace)
                    {
                        seeker.animSpeedHandler.Modify(pace, true);
                        SeekerSync.Go(seeker, seeker.facingDirection, puppet.Hurries);
                        if (SeekerSync.Hurries(seeker)) _hurriesAlone++;
                        seeker.animSpeedHandler.Modify(pace, false);
                    }
                }
                if (!SeekerSync.Hurries(seeker)) continue;
                if (!_hurrySince.TryGetValue(puppet.Id, out float since)) _hurrySince[puppet.Id] = since = Time.time;
                if (!Test.IsHostRole || Time.time - since >= ToldSec) _hurried.Add(puppet.Id);
            }
        }

        private static readonly System.Reflection.FieldInfo Pace = AccessTools.Field(typeof(Seeker.SeekerIdleState), "animSpeedMod");
        private int _turnedAlone, _blowLeft; // _blowLeft: frames in which a familiar beside its wizard could strike

        // Guest: farther than an earth seeker leaps from.
        private void TellToTurn()
        {
            foreach (var puppet in Known().ToList())
            {
                if (!(puppet.Entity is Seeker seeker) || seeker.fsm == null || seeker.fsm.currentStateName != "Idle" || EnemyStateSync.PuppetOf(seeker) == null || !_told.Add(seeker)) continue;
                var before = seeker.facingDirection;
                var there = new GameObject("turn-there");
                there.transform.position = seeker.transform.position + 8f * (before == FacingDirection.Left ? Vector3.right : Vector3.left);
                Diagnostics.SyncRecorder.StepApart("the seeker turns by itself");
                Move.Invoke(seeker.fsm.GetState("Idle"), new object[] { there.transform });
                if (seeker.facingDirection != before) _turnedAlone++;
                UnityEngine.Object.Destroy(there);
            }
        }

        private static readonly AccessTools.FieldRef<ChaosMinion.ChaosMinionAttackState, bool> LaserIsOff =
            AccessTools.FieldRefAccess<ChaosMinion.ChaosMinionAttackState, bool>("blastCompleted");
        private const int PosedFrames = 3; // the picture follows the state a frame later
        private readonly Dictionary<ChaosMinion, int> _growing = new Dictionary<ChaosMinion, int>(); // frames in this attack until now
        private int _posed;

        private void LookAtPoses()
        {
            foreach (var puppet in Known())
            {
                if (!(puppet.Entity is ChaosMinion minion)) continue;
                if (minion.isEnemy || minion.isUltimate || !(minion.fsm?.currentState is ChaosMinion.ChaosMinionAttackState attack) || LaserIsOff(attack))
                {
                    _growing.Remove(minion);
                    continue;
                }
                _growing.TryGetValue(minion, out int frames);
                _growing[minion] = ++frames;
                if (frames == PosedFrames && minion.anim.GetCurrentAnimatorStateInfo(0).IsName("Attack")) _posed++;
            }
        }

        private static void Equip(RunArcana wanted, int at = ArcanaSlot)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, at, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        // Each frame goes over those that have an id. To look through every object of the level for them three times a frame took a third of
        // the time that the computer had for the test, and left the game under 40 fps when it was busy (2026-12-28_09-55-30, 534.9 s).
        private static IEnumerable<EnemyNetId> Known()
        {
            foreach (var puppet in EnemyStateSync.Puppets)
                if (puppet != null && puppet.Entity != null && puppet.gameObject.activeInHierarchy) yield return puppet;
        }

        private void Watch()
        {
            foreach (var puppet in Known())
            {
                var helper = puppet.Entity;
                if (!WizardHelpers.IsOne(helper)) continue;
                int id = puppet.Id;
                if (helper is ChargeFamiliar && !Test.IsHostRole && helper.fsm?.currentState is ChargeFamiliar.FollowState && helper.attack.collider.enabled) _blowLeft++;
                if (!_seen.TryGetValue(id, out var seen)) _seen[id] = seen = new Seen { Helper = helper, Name = helper.GetType().Name };
                // A snowman spins all its life and that counts as one; a seeker goes off once, as it goes.
                // Two attacks can have less than a frame of walking between them, so the number of the state tells them apart.
                byte state = 0;
                bool strikes = helper is Snowman ? helper.attack.collider.enabled || seen.Strikes > 0
                    : helper.fsm?.currentStateName == WizardHelpers.AttackState && EnemyStateSync.StateNumber(helper.fsm, out _, out state);
                if (strikes && (!seen.Striking || state != seen.State)) seen.Strikes++;
                seen.State = state;
                seen.Striking = strikes;
                seen.At = helper.transform.position;
            }
            foreach (var seen in _seen.Values)
            {
                if (seen.Gone || (seen.Helper != null && seen.Helper.fsm?.currentStateName != "Dead")) continue;
                seen.Gone = true;
                if (typeof(Seeker).IsAssignableFrom(typeof(Seeker).Assembly.GetType(seen.Name))) seen.Strikes++;
            }
        }

        private string Written() => string.Join(";", _seen.Select(s => string.Join(",", new[]
        {
            s.Key.ToString(), s.Value.Name, s.Value.Strikes.ToString(), s.Value.Gone ? "1" : "0",
            s.Value.At.x.ToString("F2", CultureInfo.InvariantCulture), s.Value.At.y.ToString("F2", CultureInfo.InvariantCulture),
        })).Concat(_places.Select(p => string.Join(",", new[]
        {
            p.Key, p.Value.x.ToString("F3", CultureInfo.InvariantCulture), p.Value.y.ToString("F3", CultureInfo.InvariantCulture),
        }))).ToArray());

        // Host: where the seekers went off on this guest's screen.
        private Dictionary<string, Vector2> GuestPlaces(int guest) => GuestSays(guest).Split(';').Select(one => one.Split(',')).Where(p => p.Length == 3)
            .ToDictionary(p => p[0], p => new Vector2(float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture)));

        // Host: what this guest answered last, "ready" and nothing count as none.
        private Dictionary<int, Seen> GuestSees(int guest)
        {
            var all = new Dictionary<int, Seen>();
            foreach (string one in GuestSays(guest).Split(';'))
            {
                string[] p = one.Split(',');
                if (p.Length != 6) continue;
                all[int.Parse(p[0])] = new Seen
                {
                    Name = p[1], Strikes = int.Parse(p[2]), Gone = p[3] == "1",
                    At = new Vector2(float.Parse(p[4], CultureInfo.InvariantCulture), float.Parse(p[5], CultureInfo.InvariantCulture)),
                };
            }
            return all;
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            string button = _isDash ? DashButton : Skill;
            if (_isDash && (_cast || _held)) state.MoveVector = Vector2.right;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(button);
            }
            else if (_held) state.HeldButtons.Add(button);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + TapSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            const float MostUnder = 0.25f;
            string rock = $"at most {_rockUnder:F2} units under the ground in {_rockSteps} steps";
            if (_rockUnder > MostUnder || _rockSteps == 0 && Guests == 1 && _asksForRock) Test.Fail("earth-minion-above-ground", rock);
            else if (_rockSteps > 0) Test.Pass("earth-minion-above-ground", rock);
            if (!isHost) return; // the host asks the guests
            if (_done > 0) Test.Pass("all-helpers", $"{_done} steps");
            else Test.Fail("all-helpers", "no step was done");
        }
    }
}
#endif
