#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // host-counts   numbers that every screen works out by itself, but where the host's counts
    //   orb-doubled, orb-plain         a healing orb is doubled on the guest's screen exactly if it was on the host's
    //   potion-each                    a potion: for each wizard as on the host
    //     The guest's own dice are set to the opposite. A bought potion and a picked orb are repeated by the same message.
    //   relic-plain, relic-doubled     what a relic heals, rolled on both screens, the other way round on the guest's: number and size as on the host's
    //   relic-only-here                a heal that only the guest's copy of a relic gives shows no number there
    //   health-less-here, health-more-here   the health of both wizards is another one on the guest's screen alone, and nothing happens any more: in a moment it is the host's
    //                                  Without the correction (PlayerStateSync: leave out "p.health.CurrentHealthValue = hp" after its comparison) it stays so
    //   host-counts-versus             these five and headgear-read-ahead only
    //   refused-dash-goes              a relic that counts dashes: the guest counts one that the host never had
    //   missed-dash-comes              and the host counts two that the guest never had
    //   refused-use-goes               the guest counts a use of the signature that the host never had
    //   missed-use-comes               the host counts two uses that the guest never had
    //   relic-counts-too-much, relic-counts-too-little   three relics that collect (health for each blow taken, armour for damage, health for each defeated enemy) and stand
    //                                  otherwise on the guest than on the host, and nothing happens any more: within some 15 s they are as on the host, and so are maximum health and armour
    //   relic-lost-here-only, relic-found-here-only   a relic that goes, or comes, on the guest's screen alone is back, or gone, within some 5 s
    //                                  Without the fix: in RunRestore.cs, KeepToTheList, begin with "return;"
    //   relics-one-by-one              ten relics come to two wizards at once: the guest puts them on in several pictures, and all are there
    //                                  Without the fix: in RunRestore.cs, set RelicShareMs to 1e9; ten in one picture then
    //   headgear-read-ahead            a relic for the head that nobody has worn yet: on the guest it is there at once, and all of them have been read
    //                                  Without the fix: in HeadgearAhead.cs, begin Tick with "return;"
    //   tile-sets-ahead                a relic that asks for the decorations of all kinds of floor, before any floor was built: on the guest it is put on within a moment
    //                                  Without the fix: in TileSetsAhead.cs, begin Tick with "return;"
    //   setting-reaches-guest          an option of the host changes in the session: it is in force on the guest, there and back
    // Without the fix for relics: in HitNumbers.cs, DisplayHeal, begin with "return true;".
    // There are no orbs, potions and relics in versus (relics-arena), so the mod sends no relics there and no dashes can be counted.
    // Wizards with relics fight each other in the duel after a boss: relics-duel-15 has this one.
    //
    // Without the fix for relics that collect: in RelicCounts.cs, Hear, begin with "return;".
    // Without the fixes: in HealRoll.cs, Repeat, leave out "_given = ..."; in SignatureBonusSync.cs, Hear, begin with "return;".
    // Expected then: every check fails.
    [Scenario("host-counts")]
    [Scenario("host-counts-versus")]
    internal sealed class HostCountsProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel"; // empty, always the same
        private const int Heal = 10, Hurt = 200, SignatureSlot = 3;
        private const float LimitSec = 10f, OneUse = 0.01f, OneDash = 0.05f;

        private static readonly List<string> _heals = new List<string>(); // on this screen, since the last order

        public HostCountsProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(OverheadNumber), "Activate"),
                postfix: new HarmonyMethod(typeof(HostCountsProof), nameof(NoteNumber)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Health), "RestoreHealth"),
                postfix: new HarmonyMethod(typeof(HostCountsProof), nameof(NoteHeal)));
        }

        private static void NoteHeal(Health __instance)
        {
            if (__instance.entityScript is Player wizard) _heals.Add($"P{wizard.playerID}{(HealRoll.LastWasDoubled(__instance) ? "x2" : "")}");
        }

        private static readonly List<string> _numbers = new List<string>(); // heals that this screen showed since the last order

        // __0 text, __2 color, __7 size, __8 with a star
        private static void NoteNumber(string __0, Color __2, float __7, bool __8)
        {
            if (__2 == Health.healColor) _numbers.Add($"{__0} size {__7:0}{(__8 ? " doubled" : "")}");
        }

        private static string Numbers => _numbers.Count == 0 ? "none" : string.Join(" + ", _numbers.ToArray());

        private static string Heals => _heals.Count == 0 ? "none" : string.Join(" ", _heals.ToArray());

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            yield return Heads();
            for (int slot = 0; slot <= Guest; slot++) Wizard(slot).health.CurrentHealthValue -= Hurt;
            yield return Relic("relic-plain", false);
            yield return Relic("relic-doubled", true);
            yield return Relic("relic-only-here", null);
            yield return HealthApart("health-less-here", -HealthOff);
            yield return HealthApart("health-more-here", HealthOff);
            if (Versus) yield break;
            yield return TileSets();
            yield return Dashes();
            yield return Collected();
            yield return OneByOne();
            yield return Orb("orb-doubled", true);
            yield return Orb("orb-plain", false);
            yield return Potion(true, false);
            yield return Potion(false, true);

            Wizard(Guest).inventory.AddItem(ODIncreaseOnUse.staticID, false, true); // the guest hears of it
            yield return Until("guest-has-the-relic", LimitSec, () => { Ask("bonus"); return GuestSays() == Text(0f); });
            Order("use");
            yield return Until("guest-counted-a-use", LimitSec, () => GuestSays() == "used");
            yield return Compare("refused-use-goes", 0f);
            for (int i = 0; i < 2; i++) Use();
            yield return Compare("missed-use-comes", 2f * OneUse);

            // Both have the same value of their own, so the first change can only come from the host.
            bool before = Settings.GetInt(GroupBalance.HealthId) == BalanceTable.ByGroup;
            string seen = "";
            foreach (bool value in new[] { !before, before })
            {
                SetHealth(value);
                Order("setting", value.ToString());
                yield return Within(LimitSec, () => GuestSays() == InForce(value));
                seen += $"host: {InForce(value)}; guest: {GuestSays()}. ";
                if (GuestSays() != InForce(value)) { SetHealth(before); break; }
            }
            Check("setting-reaches-guest", GuestSays() == InForce(before), seen);
        }

        private static void SetHealth(bool byGroup) => Settings.Set(GroupBalance.HealthId, byGroup ? BalanceTable.ByGroup : BalanceTable.Off);

        private static string InForce(bool value) => "enemy health by group " + (value ? 1 : 0);

        private string _asked = "";

        private void Ask(string what)
        {
            if (_asked == what) return;
            _asked = what;
            Order(what);
        }

        // doubled: on the host, null = it does not heal there.
        private IEnumerator Relic(string name, bool? doubled)
        {
            _numbers.Clear();
            Order("relic", doubled == false ? "doubled" : "plain");
            yield return Until("guest-healed", LimitSec, () => GuestSays() == "healed");
            if (doubled is bool roll) HealAsARelic(roll);
            yield return Wait(1f);
            Order("numbers");
            yield return Within(LimitSec, () => GuestSays() == Numbers);
            Check(name, GuestSays() == Numbers && _numbers.Count == (doubled == null ? 0 : 1), $"host: {Numbers}; guest: {GuestSays()}");
        }

        private const int HealthOff = 60;
        private const float BackSec = 0.5f; // the host says it about 30 times a second

        private static string HealthNow() => string.Join(" ", new[] { 0, Guest }.Select(slot => Wizard(slot).health.CurrentHealthValue.ToString()).ToArray());

        private IEnumerator HealthApart(string name, int by)
        {
            Order("health", by.ToString());
            yield return Within(LimitSec, () => GuestSays().StartsWith("back ", StringComparison.Ordinal));
            string[] said = GuestSays().Split('/'); // back, the health apart, the health now, after how many ms
            string host = HealthNow(), wrong = string.Join(" ", new[] { 0, Guest }.Select(slot => (Wizard(slot).health.CurrentHealthValue + by).ToString()).ToArray());
            Check(name, said.Length == 4 && said[1] == wrong && said[2] == host && int.Parse(said[3]) <= BackSec * 1000f, $"host: {host}; guest: {GuestSays()}; expected /{wrong}/{host}/ within {BackSec} s");
        }

        private string _healthWas = "", _healthApart = "", _healthBack = "";
        private float _healthSince;

        // Guest, in each frame until its own is as before.
        private string PartHealth(int by, bool isNew, float now)
        {
            if (isNew)
            {
                SyncRecorder.StepApart("the health of both wizards is set to another one");
                _healthWas = HealthNow();
                foreach (int slot in new[] { 0, Guest }) Wizard(slot).health.CurrentHealthValue += by;
                _healthApart = HealthNow();
                _healthBack = "";
                _healthSince = now;
            }
            else if (_healthBack == "" && HealthNow() == _healthWas) _healthBack = $"back /{_healthApart}/{_healthWas}/{(now - _healthSince) * 1000f:0}";
            return _healthBack == "" ? "apart /" + HealthNow() : _healthBack;
        }

        private static void HealAsARelic(bool doubled)
        {
            HealRoll.TestRoll = doubled ? HealRoll.Doubled : HealRoll.Plain;
            Wizard(Guest).health.RestoreHealth(Heal, true, true, false, true);
            HealRoll.TestRoll = null;
        }

        private IEnumerator Orb(string name, bool doubled)
        {
            yield return Dice(!doubled);
            HealBy(Wizard(Guest), doubled);
            PickupSyncPatch.RelayHeal(Wizard(Guest), Heal);
            yield return CompareHeals(name);
        }

        private IEnumerator Potion(bool host, bool guest)
        {
            // Wrong for one of the two, whatever the guest's screen rolls; the other way round in the other potion.
            yield return Dice(host);
            HealBy(Wizard(0), host);
            HealBy(Wizard(Guest), guest);
            HealStoreItem.healBuyCount++;
            NpcOwnershipPatch.RelayBuy(0, 0, 0, PickupSyncPatch.GrantHealAll, "");
            yield return CompareHeals("potion-each");
        }

        // What the guest's screen would roll by itself.
        private IEnumerator Dice(bool doubled)
        {
            _heals.Clear();
            Order("arm", doubled ? "doubled" : "plain");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
        }

        private static void HealBy(Player wizard, bool doubled)
        {
            HealRoll.TestRoll = doubled ? HealRoll.Doubled : HealRoll.Plain;
            wizard.health.RestoreHealth(Heal);
            HealRoll.TestRoll = null;
        }

        private IEnumerator CompareHeals(string name)
        {
            Order("heals");
            yield return Within(LimitSec, () => GuestSays() == Heals);
            Check(name, GuestSays() == Heals, $"host: {Heals}; guest: {GuestSays()}");
        }

        private IEnumerator Compare(string name, float wanted)
        {
            Order("bonus", name);
            yield return Within(LimitSec, () => GuestSays() == Text(wanted));
            string host = Bonus();
            Check(name, host == Text(wanted) && GuestSays() == host, $"host: {host}; guest: {GuestSays()}; expected {Text(wanted)}");
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        private IEnumerator Dashes()
        {
            Wizard(Guest).inventory.AddItem(DamageUpWithDash.staticID, false, true); // the guest hears of it
            Order("dashes");
            yield return Until("guest-has-the-dash-relic", LimitSec, () => GuestSays() == DashText(0));
            Order("dash");
            yield return Until("guest-counted-a-dash", LimitSec, () => GuestSays() == "counted");
            yield return CompareDashes("refused-dash-goes", 0);
            for (int i = 0; i < 2; i++) CountDash();
            yield return CompareDashes("missed-dash-comes", 2);
            Wizard(Guest).inventory.RemoveItem(DamageUpWithDash.staticID, true, false);
        }

        private IEnumerator CompareDashes(string name, int wanted)
        {
            Order("dashes", name);
            yield return Within(LimitSec, () => GuestSays() == DashText(wanted));
            string host = DashBonus();
            Check(name, host == DashText(wanted) && GuestSays() == host, $"host: {host}; guest: {GuestSays()}; expected {DashText(wanted)}");
        }

        private static readonly string[] Collect = { MaxHealthUpOnTakeDamage.staticID, PaperDefense.staticID, HalfGlass.staticID };
        private const float AgainSec = 20f; // the host says it every 10 s, a guest's own must have stood still for 3

        private IEnumerator Collected()
        {
            foreach (string relic in Collect) Wizard(Guest).inventory.AddItem(relic, false, true);
            Order("collected");
            yield return Until("guest-has-the-relics", LimitSec, () => GuestSays() == CollectedHere());
            yield return Wait(1f); // the host has said them once
            string before = CollectedHere();
            SyncRecorder.RelicsApart(Guest, "-", true);
            Order("collect");
            yield return Until("guest-collected", LimitSec, () => GuestSays().StartsWith("collected ", StringComparison.Ordinal));
            string apart = GuestSays().Substring("collected ".Length);
            yield return CompareCollected("relic-counts-too-much", before, apart);

            CountHere();
            apart = before;
            yield return CompareCollected("relic-counts-too-little", CollectedHere(), apart);
            SyncRecorder.RelicsApart(Guest, "-", false);
            foreach (string relic in new[] { PaperDefense.staticID, DamageUpWithDash.staticID })
            {
                bool lost = Wizard(Guest).inventory.ContainsItem(relic);
                string counted = lost ? "lost, there with " + RelicCounts.Of(Wizard(Guest), relic) : "found, gone";
                SyncRecorder.RelicsApart(Guest, relic, true);
                Order(lost ? "lose" : "find", relic);
                yield return Within(LimitSec, () => GuestSays() == counted);
                SyncRecorder.RelicsApart(Guest, relic, false);
                Check(lost ? "relic-lost-here-only" : "relic-found-here-only", GuestSays() == counted && Wizard(Guest).inventory.ContainsItem(relic) == lost,
                    $"on the host {(lost ? "there" : "not there")}; guest: {GuestSays()}; expected {counted}");
            }
            foreach (string relic in Collect) Wizard(Guest).inventory.RemoveItem(relic, true, false);
        }

        private static readonly string[] Five = { LightningDamageUp.staticID, IncreaseWaveSize.staticID, OverdriveDurationUp.staticID, ExplosionOnKillChance.staticID, SpeedBoostOnSurvivalClear.staticID };
        private const int SlowRelicMs = 15, MostAtOnce = 2; // after two of them the picture's share (20 ms) is used up

        private static int Worn() => new[] { 0, Guest }.Sum(slot => Five.Count(relic => Wizard(slot).inventory.ContainsItem(relic)));

        // The guest asks for a mask that nobody has worn yet, as the game does when a wizard puts it on.
        private IEnumerator Heads()
        {
            Order("heads");
            yield return Within(LimitSec, () => GuestSays().EndsWith(" ms", StringComparison.Ordinal));
            string[] said = GuestSays().Split(' '); // 16 of 16 read, there after 0 ms
            Check("headgear-read-ahead", said.Length == 8 && int.Parse(said[0]) >= FewestHeads && said[0] == said[2] && int.Parse(said[6]) <= MostHeadMs,
                $"guest: {GuestSays()}; expected all, at least {FewestHeads}, and at most {MostHeadMs} ms");
        }

        private const int FewestHeads = 10, MostHeadMs = 30; // without it none are read, and one takes about 90 ms
        private static string? _heads;

        private static string AskForAHead()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool there = UnicornMask.Prefab != null;
            return $"{HeadgearAhead.Reader.Kept} of {HeadgearAhead.Reader.Asked} read, {(there ? "there" : "none")} after {clock.ElapsedMilliseconds} ms";
        }

        // This scene is no built floor, so nobody else has asked for them.
        private IEnumerator TileSets()
        {
            string relic = NoRandomPits.staticID;
            Order("time-relics");
            yield return Until("guest-times-relics", RelicSec, () => GuestSays() == "timing");
            Wizard(0).inventory.AddItem(relic, false, true);
            Order("relic-time", relic);
            yield return Within(RelicSec, () => GuestSays().StartsWith("on ", StringComparison.Ordinal));
            string[] said = GuestSays().Split(' '); // on after 1 ms
            Check("tile-sets-ahead", said.Length == 4 && int.Parse(said[2]) <= MostRelicMs, $"guest: {GuestSays()}; expected at most {MostRelicMs} ms");
            Wizard(0).inventory.RemoveItem(relic, true, false);
        }

        private const int MostRelicMs = 30; // without it 67 to 88 ms
        private const float RelicSec = 5f;

        private IEnumerator OneByOne()
        {
            Order("slow-relics");
            yield return Until("guest-puts-on-slowly", LimitSec, () => GuestSays() == "slow");
            foreach (int slot in new[] { 0, Guest })
                foreach (string relic in Five) Wizard(slot).inventory.AddItem(relic, false, true);
            Order("worn");
            yield return Within(LimitSec, () => GuestSays().StartsWith("10 worn", StringComparison.Ordinal));
            string[] said = GuestSays().Split(' '); // 10 worn, at most n in a picture
            Check("relics-one-by-one", Worn() == 10 && said.Length == 8 && said[0] == "10" && int.Parse(said[4]) >= 1 && int.Parse(said[4]) <= MostAtOnce,
                $"host: {Worn()} worn; guest: {GuestSays()}; expected at most {MostAtOnce}");
            foreach (int slot in new[] { 0, Guest })
                foreach (string relic in Five) Wizard(slot).inventory.RemoveItem(relic, true, false);
            Order("gone");
            yield return Until("guest-has-none-of-them", LimitSec, () => GuestSays() == "0 worn");
        }

        // apart: what the guest had before
        private IEnumerator CompareCollected(string name, string wanted, string apart)
        {
            Order("collected", name);
            yield return Within(AgainSec, () => GuestSays() == wanted);
            Check(name, apart != wanted && CollectedHere() == wanted && GuestSays() == wanted, $"host: {CollectedHere()}; guest: {apart}, then {GuestSays()}");
        }

        private static string CollectedHere()
        {
            var wizard = Wizard(Guest);
            var health = wizard.health;
            return string.Join(" ", Collect.Select(relic => RelicCounts.Of(wizard, relic)).Select(memory => memory == "" ? "0" : memory.Replace(' ', '_')).ToArray())
                + $" max_{Mathf.RoundToInt(health.healthStat.ModifiedValue)} armour_{Mathf.RoundToInt(health.armorStat.ModifiedValue * 1000f)}";
        }

        // On this screen only, by the relics' own methods: two blows taken and two enemies defeated.
        private static void CountHere()
        {
            for (int i = 0; i < 2; i++)
            {
                Call(MaxHealthUpOnTakeDamage.staticID, "ApplyHealthMod", true, 1);
                Call(PaperDefense.staticID, "ApplyDefenseMod", true, 100);
                Call(HalfGlass.staticID, "HandleKillEvent", null, null);
            }
        }

        private static void Call(string id, string method, params object?[] with)
        {
            var relic = RelicStrikes.RelicOf(Wizard(Guest), id)!;
            AccessTools.Method(relic.GetType(), method).Invoke(relic, with);
        }

        private string? _collected;
        private bool _apart;
        private string? _backWith;

        private static string DashText(int dashes) => dashes + " dashes";

        private static string DashBonus()
        {
            var relic = SignatureBonusSync.RelicOf<DamageUpWithDash>(Wizard(Guest));
            return relic == null ? "no relic" : DashText(Mathf.RoundToInt(SignatureBonusSync.BonusOf(relic) / OneDash));
        }

        // On this screen only, as when a dash ends.
        private static void CountDash() => AccessTools.Method(typeof(DamageUpWithDash), "OnSkillExit")
            .Invoke(SignatureBonusSync.RelicOf<DamageUpWithDash>(Wizard(Guest)), new object[] { Wizard(Guest).GetDashSkill() });

        private string? _dashed;

        private static string Text(float bonus) => Mathf.RoundToInt(bonus / OneUse) + " uses";

        private static string Bonus()
        {
            var relic = SignatureBonusSync.RelicOf<ODIncreaseOnUse>(Wizard(Guest));
            return relic == null ? "no relic" : Text(SignatureBonusSync.BonusOf(relic));
        }

        // On this screen only, as a cast with a full meter counts.
        private static void Use()
        {
            var signature = Wizard(Guest).assignedSkills[SignatureSlot];
            bool before = signature.isUltimate;
            signature.isUltimate = true;
            try { AccessTools.Method(typeof(ODIncreaseOnUse), "OnSkillUse").Invoke(SignatureBonusSync.RelicOf<ODIncreaseOnUse>(Wizard(Guest)), new object[] { signature }); }
            finally { signature.isUltimate = before; }
        }

        private bool _used;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || Wizard(Guest) == null) return;
            switch (order[1])
            {
                case "arm":
                    if (isNew) _heals.Clear();
                    HealRoll.TestRoll = order[2] == "doubled" ? HealRoll.Doubled : HealRoll.Plain;
                    Answer(order, "ready");
                    break;
                case "relic":
                    if (isNew)
                    {
                        _numbers.Clear();
                        HealAsARelic(order[2] == "doubled");
                    }
                    Answer(order, "healed");
                    break;
                case "numbers": Answer(order, Numbers); break;
                case "health": Answer(order, PartHealth(int.Parse(order[2]), isNew, now)); break;
                case "heals": Answer(order, Heals); break;
                case "use":
                    Diagnostics.SyncRecorder.StepApart("a relic counts a use");
                    if (!_used) Use();
                    _used = true;
                    Answer(order, Bonus() == Text(OneUse) ? "used" : Bonus());
                    break;
                case "dash":
                    if (_dashed == null)
                    {
                        Diagnostics.SyncRecorder.StepApart("a relic counts a dash");
                        CountDash();
                        _dashed = DashBonus() == DashText(1) ? "counted" : DashBonus();
                    }
                    Answer(order, _dashed);
                    break;
                case "collect":
                    if (_collected == null)
                    {
                        CountHere();
                        _collected = CollectedHere();
                    }
                    Answer(order, "collected " + _collected);
                    break;
                case "lose":
                case "find":
                    var carried = Wizard(Guest).inventory;
                    if (isNew)
                    {
                        if (order[1] == "lose") carried.RemoveItem(order[2], true, false);
                        else carried.AddItem(order[2], false, true);
                        _apart = carried.ContainsItem(order[2]) == (order[1] == "find");
                        _backWith = null;
                    }
                    bool there = carried.ContainsItem(order[2]);
                    if (there) _backWith ??= RelicCounts.Of(Wizard(Guest), order[2]); // the first it had: ten seconds later the host's word puts any right
                    Answer(order, (_apart ? order[1] == "lose" ? "lost, " : "found, " : "did nothing, ") + (!there ? "gone" : order[1] == "lose" ? "there with " + _backWith : "there"));
                    break;
                case "heads": Answer(order, _heads ??= AskForAHead()); break;
                case "time-relics":
                    if (isNew)
                    {
                        GC.Collect(); // or it might come in the relic's time
                        RelicSteps.LongestMs = 0;
                    }
                    Answer(order, "timing");
                    break;
                case "relic-time": Answer(order, Wizard(0).inventory.ContainsItem(order[2]) ? $"on after {RelicSteps.LongestMs:F0} ms" : "off"); break;
                case "slow-relics":
                    if (isNew) RunRestore.MostRelicsInOnePicture = 0;
                    RunRestore.TestRelicMs = SlowRelicMs;
                    Answer(order, "slow");
                    break;
                case "worn": Answer(order, $"{Worn()} worn, at most {RunRestore.MostRelicsInOnePicture} in a picture"); break;
                case "gone":
                    RunRestore.TestRelicMs = 0;
                    Answer(order, Worn() + " worn");
                    break;
                case "collected": Answer(order, CollectedHere()); break;
                case "dashes": Answer(order, DashBonus()); break;
                case "bonus": Answer(order, Bonus()); break;
                case "setting": Answer(order, InForce(Settings.Effective(GroupBalance.HealthId) == BalanceTable.ByGroup)); break;
            }
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }

    // versus-tokens   the guest has won a round, loses its connection in the arena and comes back by itself
    //   score-of-a-newcomer  before that: it is not waited for, so who comes then is somebody new, and has no wins and tokens
    //   notes-of-a-newcomer  nor what the run noted of whoever had the place (served by the tailor, outfit and arcana in the museum); the others keep theirs
    //   notes-after-return   who comes back in time keeps its notes
    //   score-after-return   wins and tokens of both are those of the host
    //   score-after-next-round   and they still are after the next round, which the guest wins
    // The screens are compared from the return on, through that round and the beginning of the one after it.
    // Co-op has no such score.
    //
    // Without the fix: in VersusRound.cs, TellScore, begin with "return;".
    // Expected then: score-after-return fails, the guest has no token.
    // Without the fix for newcomers: in VersusRound.cs, PlaceFreed, "= false". Expected then: score-of-a-newcomer fails, it has a win.
    // Without the fix for the notes: in Departures.cs, OnPeerJoined, without "RunData.prdDict?.Remove(slot);". Expected then: notes-of-a-newcomer fails.
    [Scenario("versus-tokens")]
    internal sealed class VersusTokensProof : SweepSession, IAutoTestScenario
    {
        private const float LimitSec = 30f, NextRoundSec = 3f;
        private bool _left, _dropped;

        public VersusTokensProof(IScenarioHost test) : base(test, true) { }

        protected override bool MayLoseConnection => true;
        protected override bool ComesBack => true;

        protected override IEnumerator Play()
        {
            yield return Load(Arena.Scene);
            var arena = PvpMatchEnd.Controller!;
            ((int[])Wins.GetValue(arena))[Guest] = 1;
            PvpWinTokenWidenPatch.Hang(arena, Guest);
            NoteTheRun();
            Order("leave");
            yield return Until("guest-left", LimitSec, () => Departures.IsAway(Guest));
            Departures.EndWait(Guest);
            yield return Until("place-is-free", LimitSec, () => !Departures.IsAway(Guest));
            bool free = !NetManager.IsSlotConnected(Guest);
            Order("here", "new");
            yield return Until("newcomer-is-in", ComeBackLimitSec + 10f, () => GuestSays() == "here");
            Order("score-new");
            yield return Within(LimitSec, () => Arena.Wins()[Guest] == 0 && GuestSays() == Score());
            string first = $"host: {Score()}; guest: {GuestSays()}; its place was free before: {free}";
            if (free && Arena.Wins()[Guest] == 0 && GuestSays() == Score()) Test.Pass("score-of-a-newcomer", first);
            else Test.Fail("score-of-a-newcomer", first);
            if (free && Notes() == "0") Test.Pass("notes-of-a-newcomer", "the host has notes of slot 0 only");
            else Test.Fail("notes-of-a-newcomer", $"the host has notes of slots {Notes()}; its place was free before: {free}");
            yield return SaysWhoseScore("newcomer");
            NoteTheRun();

            yield return Bell();
            // Whoever leaves gives the round away. With the one from before this would be the host's second: the match would be over, and the rematch begins at zero for both.
            ((int[])Wins.GetValue(arena))[0] = 0;
            PvpWinTokenWidenPatch.TakeOff(arena, 0);
            ((int[])Wins.GetValue(arena))[Guest] = 1; // as after a round
            PvpWinTokenWidenPatch.Hang(arena, Guest);
            Order("drop");
            yield return Until("guest-left-again", LimitSec, () => Departures.IsAway(Guest));
            Order("here", "again"); // "came back" was true before
            yield return Until("guest-came-back", ComeBackLimitSec + 10f, () => GuestSays() == "here");
            Test.Note("sync-from", NetManager.LocalClockMs.ToString()); // read by scripts/compare-run.ps1
            Say.Settled = true;
            Order("score");
            // A round may end meanwhile, on the host first.
            yield return Within(LimitSec, () => GuestSays() == Score());
            string seen = $"host: {Score()}; guest: {GuestSays()}";
            if (GuestSays() == Score() && Arena.Wins()[Guest] > 0) Test.Pass("score-after-return", seen);
            else Test.Fail("score-after-return", seen);
            yield return SaysWhoseScore("return");
            if (Notes() == "0,1") Test.Pass("notes-after-return", "the host has notes of both");
            else Test.Fail("notes-after-return", $"the host has notes of slots {Notes()}");

            yield return Bell();
            int won = Arena.Wins()[Guest];
            Wizard(0).health.CurrentHealthValue = 0;
            Wizard(0).fsm.ChangeState("Dead");
            yield return Until("round-counted", LimitSec, () => Arena.Wins()[Guest] == won + 1);
            Order("score-again");
            yield return Within(LimitSec, () => GuestSays() == Score());
            seen = $"host: {Score()}; guest: {GuestSays()}";
            if (GuestSays() == Score()) Test.Pass("score-after-next-round", seen);
            else Test.Fail("score-after-next-round", seen);
            yield return SaysWhoseScore("next-round");
            yield return Bell();
            yield return Wait(NextRoundSec);
        }

        private static readonly System.Reflection.FieldInfo Wins = AccessTools.Field(typeof(PvpController), "playerWinCounts");

        // As at the beginning of a run, which this test did not have.
        private static void NoteTheRun()
        {
            RunData.prdDict.Clear();
            foreach (int slot in new[] { 0, Guest }) RunData.prdDict[slot] = new PlayerRunData(Wizard(slot)) { outFitEnhanced = true };
        }

        // Both screens say it, each of its own pictures.
        private IEnumerator SaysWhoseScore(string when)
        {
            yield return Within(LimitSec, () => Score().EndsWith("the same") && GuestSays().EndsWith("the same"));
            string name = "score-beside-its-bar-" + when, seen = $"host: {Score()}; guest: {GuestSays()}";
            if (Score().EndsWith("the same") && GuestSays().EndsWith("the same")) Test.Pass(name, seen);
            else Test.Fail(name, seen);
        }

        private static string Notes() => string.Join(",", RunData.prdDict.Keys.OrderBy(slot => slot).Select(slot => slot.ToString()).ToArray());

        private static string Score()
        {
            if (PvpMatchEnd.Controller == null) return "no arena";
            var rows = (Transform[])AccessTools.Field(typeof(PvpController), "winCountTransform").GetValue(PvpMatchEnd.Controller);
            var tokens = rows.Select(row => row.Cast<Transform>().Count(token => token.Find("CapeColor") != null).ToString());
            return $"wins {string.Join("-", Arena.Wins().Select(n => n.ToString()).ToArray())}, tokens {string.Join("-", tokens.ToArray())}, beside the bars {(ScoreCheck.Wrong(Arena.Wins()) is string wrong && wrong != "" ? "wrong, " + wrong : "the same")}";
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole) return;
            if (order[1] == "drop" && !_dropped || order[1] == "leave" && !_left)
            {
                _left = true;
                _dropped = order[1] == "drop";
                SyncRecorder.EndFile(forGood: false); // cut off, this screen cannot show what the host shows
                Test.Note("dropped", F4HardDrop.Execute());
            }
            else if (order[1] == "here" && !LoadingScreen.loading && NetManager.IsConnected && Wizard(Guest) != null) Answer(order, "here");
            else if (order[1] == "score" || order[1] == "score-new" || order[1] == "score-again") Answer(order, Score());
        }

        protected override void Judge(bool isHost) { } // the host asks the guest
    }
}
#endif
